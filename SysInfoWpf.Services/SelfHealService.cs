using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SysInfoWpf.Models;

namespace SysInfoWpf.Services;

public static class SelfHealService
{
	public sealed class HealItem
	{
		public DateTime Time = DateTime.Now;

		public string Area = "";

		public string Problem = "";

		public string Action = "";

		public bool Fixed;
	}

	private static readonly ConcurrentDictionary<string, byte> Tried = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);

	private static readonly ConcurrentQueue<HealItem> History = new ConcurrentQueue<HealItem>();

	private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);

	private static readonly Stopwatch Uptime = Stopwatch.StartNew();

	private static int _wmiErrors;

	public static IReadOnlyList<HealItem> Recent => History.ToArray();

	public static Func<string, string, Task<bool>> AskConsent { get; set; }

	private static string WinmgmtExe => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "wbem", "winmgmt.exe");

	public static event Action<HealItem> Healed;

	public static void NoteWmiError()
	{
		Interlocked.Increment(ref _wmiErrors);
	}

	private static bool TryOnce(string key)
	{
		return Tried.TryAdd(key, 0);
	}

	public static void Record(string area, string problem, string action, bool fixedOk)
	{
		HealItem healItem = new HealItem
		{
			Area = (area ?? "other"),
			Problem = (problem ?? ""),
			Action = (action ?? ""),
			Fixed = fixedOk
		};
		History.Enqueue(healItem);
		while (History.Count > 50)
		{
			History.TryDequeue(out var _);
		}
		try
		{
			Diag.RecordEvent("heal-" + healItem.Area + "-" + Math.Abs((problem ?? "").GetHashCode()), "Tự sửa lỗi", (fixedOk ? "Đã tự sửa: " : "Tự sửa chưa thành công: ") + problem + (string.IsNullOrEmpty(action) ? "" : (" - " + action)));
			Diag.Log("SelfHeal", fixedOk ? "Info" : "Warn", problem + " -> " + action + (fixedOk ? " (OK)" : " (chưa được)"));
		}
		catch (Exception ex)
		{
			Diag.Silent("SelfHeal.Record", ex);
		}
		try
		{
			AppTelemetryService.ReportHeal(healItem.Area, healItem.Problem, healItem.Action, healItem.Fixed);
		}
		catch (Exception ex2)
		{
			Diag.Silent("SelfHeal.Report", ex2);
		}
		try
		{
			Healed?.Invoke(healItem);
		}
		catch (Exception ex3)
		{
			Diag.Silent("SelfHeal.Event", ex3);
		}
	}

	public static async Task RunChecksAsync(IReadOnlyList<DiskDriveInfo> drives, Func<Task<IReadOnlyList<DiskDriveInfo>>> rescanStorage)
	{
		if (!(await Gate.WaitAsync(0).ConfigureAwait(continueOnCapturedContext: false)))
		{
			return;
		}
		try
		{
			bool admin = false;
			try
			{
				admin = Native.IsAdmin();
			}
			catch (Exception ex)
			{
				Diag.Silent("SelfHealService.Catch", ex);
			}
			SensorService sensors = App.Sensors;
			try
			{
				if (((sensors != null) & admin) && DriverBootstrap.NeedsAutoFix(sensors) && Uptime.Elapsed.TotalSeconds > 25.0 && TryOnce("sensor-cpu"))
				{
					(bool, string) tuple = await DriverBootstrap.AutoFixAndReloadSensorsAsync().ConfigureAwait(continueOnCapturedContext: false);
					bool item = tuple.Item1;
					string item2 = tuple.Item2;
					bool fixedOk = item && sensors.HasCpuTemperatureSensor;
					Record("sensor", "Không đọc được nhiệt độ CPU (driver cảm biến chưa hoạt động)", "Khởi động lại driver PawnIO + nạp lại bộ đọc cảm biến" + (string.IsNullOrWhiteSpace(item2) ? "" : (": " + Short(item2))), fixedOk);
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("SelfHeal.Sensor", ex2);
			}
			try
			{
				if (sensors != null && !sensors.EngineReady && Uptime.Elapsed.TotalSeconds > 60.0 && TryOnce("sensor-engine"))
				{
					await sensors.ReloadSensorsAsync().ConfigureAwait(continueOnCapturedContext: false);
					Record("sensor", "Bộ đọc cảm biến (LibreHardwareMonitor) không khởi động sau 60 giây", "Nạp lại bộ đọc cảm biến", sensors.EngineReady);
				}
			}
			catch (Exception ex3)
			{
				Diag.Silent("SelfHeal.Engine", ex3);
			}
			try
			{
				int werr = Volatile.Read(in _wmiErrors);
				if (werr >= 6 && TryOnce("wmi"))
				{
					var (fixedOk2, action) = await RepairWmiAsync(admin).ConfigureAwait(continueOnCapturedContext: false);
					Record("wmi", werr + " lỗi khi đọc thông tin Windows (WMI)", action, fixedOk2);
					Interlocked.Exchange(ref _wmiErrors, 0);
				}
			}
			catch (Exception ex4)
			{
				Diag.Silent("SelfHeal.Wmi", ex4);
			}
			try
			{
				List<DiskDriveInfo> bad = BadDrives(drives);
				if (bad.Count <= 0 || rescanStorage == null || !TryOnce("storage"))
				{
					return;
				}
				string names = string.Join(", ", bad.Select((DiskDriveInfo d) => d.Model).Take(3));
				if (!admin)
				{
					Record("storage", "Không đọc được S.M.A.R.T / nhiệt độ: " + names, "App không chạy bằng quyền Administrator - bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng (ElevationService)", fixedOk: false);
					return;
				}
				await Task.Delay(5000).ConfigureAwait(continueOnCapturedContext: false);
				List<DiskDriveInfo> list = BadDrives(await rescanStorage().ConfigureAwait(continueOnCapturedContext: false));
				Record("storage", "Không đọc được S.M.A.R.T / nhiệt độ: " + names, "Chờ 5 giây rồi quét lại riêng mục Ổ cứng (đủ 4 tầng: NVMe / Intel RST / SMART IOCTL / Windows)" + ((list.Count > 0) ? ("; còn " + list.Count + " ổ: " + string.Join(", ", (from d in list
					select d.SmartUnavailableReason into r
					where !string.IsNullOrEmpty(r)
					select r).Distinct().Take(2))) : ""), list.Count < bad.Count);
			}
			catch (Exception ex5)
			{
				Diag.Silent("SelfHeal.Storage", ex5);
			}
		}
		finally
		{
			Gate.Release();
		}
	}

	private static List<DiskDriveInfo> BadDrives(IReadOnlyList<DiskDriveInfo> drives)
	{
		List<DiskDriveInfo> list = new List<DiskDriveInfo>();
		if (drives == null)
		{
			return list;
		}
		foreach (DiskDriveInfo drife in drives)
		{
			if (drife != null && (drife.InterfaceKind == DiskInterfaceKind.NVMe || drife.InterfaceKind == DiskInterfaceKind.SATA) && (drife.BusType ?? "").IndexOf("USB", StringComparison.OrdinalIgnoreCase) < 0 && drife.AtaAttributes.Count == 0 && drife.NvmeAttributes.Count == 0 && !drife.TemperatureC.HasValue && !drife.HealthPercent.HasValue)
			{
				list.Add(drife);
			}
		}
		return list;
	}

	private static async Task<(bool Ok, string Action)> RepairWmiAsync(bool admin)
	{
		string text = await Task.Run(() => RunTool(WinmgmtExe, "/verifyrepository", 60000)).ConfigureAwait(continueOnCapturedContext: false);
		bool inconsistent = text.IndexOf("inconsistent", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("không nhất quán", StringComparison.OrdinalIgnoreCase) >= 0;
		string text2;
		if (text.Length != 0)
		{
			text2 = (inconsistent ? "kho bị lỗi" : "kho bình thường");
		}
		else
		{
			text2 = "không chạy được";
		}
		string action = "Kiểm tra kho WMI (winmgmt /verifyrepository): " + text2;
		if (inconsistent & admin)
		{
			bool yes = false;
			Func<string, string, Task<bool>> askConsent = AskConsent;
			if (askConsent != null)
			{
				try
				{
					yes = await askConsent("Sửa bộ đọc thông tin Windows", "Kho WMI của Windows (nơi app đọc thông tin phần cứng) đang bị lỗi nên một số thông số không đọc được.\n\nCho phép app chạy công cụ sửa có sẵn của Windows (winmgmt /salvagerepository)?\nCông cụ này dựng lại kho từ dữ liệu còn tốt, không xóa dữ liệu cá nhân, mất khoảng 1 - 2 phút.").ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (Exception ex)
				{
					Diag.Silent("SelfHeal.AskConsent", ex);
				}
			}
			if (!yes)
			{
				action += "; người dùng chưa cho phép sửa kho";
				return (Ok: false, Action: action);
			}
			string text3 = await Task.Run(() => RunTool(WinmgmtExe, "/salvagerepository", 180000)).ConfigureAwait(continueOnCapturedContext: false);
			action = action + "; người dùng đồng ý -> đã chạy sửa kho (winmgmt /salvagerepository)" + ((text3.Length > 0) ? (": " + Short(text3)) : "");
		}
		else if (inconsistent)
		{
			action += "; cần quyền Administrator để sửa kho";
		}
		bool flag;
		try
		{
			flag = Wmi.First("Win32_OperatingSystem", "root\\cimv2", null, "SelfHeal", "Caption") != null;
		}
		catch (Exception)
		{
			flag = false;
		}
		return (Ok: flag && (!inconsistent | admin), Action: action);
	}

	private static string RunTool(string exe, string args, int timeoutMs)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(exe, args)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			if (process == null)
			{
				return "";
			}
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			Task<string> task2 = process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(timeoutMs))
			{
				try
				{
					process.Kill();
				}
				catch (Exception ex)
				{
					Diag.Silent("SelfHealService.Catch", ex);
				}
				return "quá thời gian";
			}
			return (task.Result + " " + task2.Result).Trim();
		}
		catch (Exception ex2)
		{
			Diag.Silent("SelfHeal.RunTool " + exe, ex2);
			return "";
		}
	}

	private static string Short(string s)
	{
		s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
		if (s.Length <= 160)
		{
			return s;
		}
		return s.Substring(0, 160) + "…";
	}
}
