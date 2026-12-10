using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SysInfoWpf.Services.LunarClock;

internal static class LunarClockHost
{
	public const string Arg = "--lunar-clock";

	public const string RunValue = "CA05 Lunar Clock";

	private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

	private const string MutexName = "Local\\CA05.LunarClock.Instance";

	private const string ExitEventName = "Local\\CA05.LunarClock.Exit";

	private static Mutex _mutex;

	private static EventWaitHandle _exit;

	private static LunarClockHook _hook;

	public static bool Takeover => LunarReminderStore.Load().ClockTakeover;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static string RunCommand(string exePath)
	{
		return LunarClockLogic.RunCommand(exePath);
	}

	private static bool IsRunCommand(string value)
	{
		return LunarClockLogic.IsRunCommand(value);
	}

	public static bool IsInstalled()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
			return IsRunCommand(registryKey?.GetValue("CA05 Lunar Clock") as string);
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarClock.IsInstalled", ex);
			return false;
		}
	}

	public static bool IsRunning()
	{
		try
		{
			if (!Mutex.TryOpenExisting("Local\\CA05.LunarClock.Instance", out Mutex result))
			{
				return false;
			}
			result.Dispose();
			return true;
		}
		catch (UnauthorizedAccessException)
		{
			return true;
		}
		catch (Exception ex2)
		{
			Diag.Silent("LunarClock.IsRunning", ex2);
			return false;
		}
	}

	public static bool Install(out string error)
	{
		error = "";
		string processPath = Environment.ProcessPath;
		if (string.IsNullOrEmpty(processPath))
		{
			error = L("Không xác định được đường dẫn CA05.exe.", "Could not determine the CA05.exe path.");
			return false;
		}
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
			registryKey.SetValue("CA05 Lunar Clock", RunCommand(processPath), RegistryValueKind.String);
		}
		catch (Exception ex)
		{
			error = L("Không ghi được mục chạy cùng Windows: " + ex.Message, "Could not add the startup entry: " + ex.Message);
			return false;
		}
		RegisterWatchdog(processPath);
		if (!IsRunning())
		{
			try
			{
				Process.Start(new ProcessStartInfo(processPath, "--lunar-clock")
				{
					UseShellExecute = false
				});
			}
			catch (Exception ex2)
			{
				error = L("Đã cài nhưng chưa chạy được ngay (sẽ chạy ở lần đăng nhập sau): " + ex2.Message, "Installed, but could not start now (it will start at next sign-in): " + ex2.Message);
				return false;
			}
		}
		Diag.Log("LunarClock", "Info", "Đã cài lịch âm cho đồng hồ thanh tác vụ: " + processPath);
		return true;
	}

	public static bool Uninstall(out string error)
	{
		error = "";
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true);
			if (registryKey != null && registryKey.GetValue("CA05 Lunar Clock") != null)
			{
				registryKey.DeleteValue("CA05 Lunar Clock", throwOnMissingValue: false);
			}
		}
		catch (Exception ex)
		{
			error = L("Không xoá được mục chạy cùng Windows: " + ex.Message, "Could not remove the startup entry: " + ex.Message);
			return false;
		}
		Schtasks("/Delete", "/TN", "CA05\\Lunar Clock", "/F");
		StopRunning();
		Diag.Log("LunarClock", "Info", "Đã gỡ lịch âm cho đồng hồ thanh tác vụ");
		return true;
	}

	public static bool EnsureRunningIfInstalled()
	{
		try
		{
			if (!IsInstalled())
			{
				return IsRunning();
			}
			if (IsRunning())
			{
				EnsureWatchdog();
				return true;
			}
			string error;
			return Install(out error) && IsRunning(5000);
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarClock.EnsureRunning", ex);
			return false;
		}
	}

	private static void RegisterWatchdog(string exe)
	{
		string text = Path.Combine(Path.GetTempPath(), "qa98-lunarclock-" + Guid.NewGuid().ToString("N") + ".xml");
		try
		{
			File.WriteAllText(text, LunarClockLogic.WatchdogXml(exe, DateTime.Now.AddMinutes(1.0)), Encoding.Unicode);
			if (!Schtasks("/Create", "/TN", "CA05\\Lunar Clock", "/XML", text, "/F"))
			{
				Diag.Log("LunarClock", "Warn", "Không tạo được tác vụ hồi sinh lịch âm (vẫn chạy cùng Windows qua khoá Run)");
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarClock.Watchdog", ex);
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch (Exception)
			{
			}
		}
	}

	private static void EnsureWatchdog()
	{
		string processPath = Environment.ProcessPath;
		if (!string.IsNullOrEmpty(processPath) && (!Schtasks(out var output, "/Query", "/TN", "CA05\\Lunar Clock", "/XML") || !output.Contains("HighestAvailable") || !output.Contains("LogonTrigger") || !output.Contains("RestartOnFailure") || !output.Contains(processPath, StringComparison.OrdinalIgnoreCase)))
		{
			RegisterWatchdog(processPath);
		}
	}

	private static bool Schtasks(params string[] args)
	{
		string output;
		return Schtasks(out output, args);
	}

	private static bool Schtasks(out string output, params string[] args)
	{
		output = "";
		try
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo("schtasks.exe")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			};
			foreach (string item in args)
			{
				processStartInfo.ArgumentList.Add(item);
			}
			using Process process = Process.Start(processStartInfo);
			if (process == null)
			{
				return false;
			}
			Task<string> task = process.StandardError.ReadToEndAsync();
			output = process.StandardOutput.ReadToEnd();
			task.Wait(15000);
			if (!process.WaitForExit(15000))
			{
				try
				{
					process.Kill();
				}
				catch (Exception)
				{
				}
				return false;
			}
			return process.ExitCode == 0;
		}
		catch (Exception ex2)
		{
			Diag.Silent("LunarClock.Schtasks", ex2);
			return false;
		}
	}

	private static bool IsRunning(int waitMs)
	{
		for (int i = 0; i < waitMs / 100; i++)
		{
			if (IsRunning())
			{
				break;
			}
			Thread.Sleep(100);
		}
		return IsRunning();
	}

	public static void RestartIfRunning()
	{
		try
		{
			if (!IsRunning())
			{
				return;
			}
			StopRunning();
			for (int i = 0; i < 30; i++)
			{
				if (!IsRunning())
				{
					break;
				}
				Thread.Sleep(100);
			}
			string processPath = Environment.ProcessPath;
			if (!string.IsNullOrEmpty(processPath) && !IsRunning())
			{
				Process.Start(new ProcessStartInfo(processPath, "--lunar-clock")
				{
					UseShellExecute = false
				});
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarClock.RestartLang", ex);
		}
	}

	private static void StopRunning()
	{
		try
		{
			if (EventWaitHandle.TryOpenExisting("Local\\CA05.LunarClock.Exit", out EventWaitHandle result))
			{
				using (result)
				{
					result.Set();
					return;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarClock.Signal", ex);
		}
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = '" + Process.GetCurrentProcess().ProcessName + ".exe'");
			foreach (ManagementObject item in managementObjectSearcher.Get().Cast<ManagementObject>())
			{
				if (!IsRunCommand((item["CommandLine"] as string) ?? ""))
				{
					continue;
				}
				try
				{
					using Process process = Process.GetProcessById(Convert.ToInt32(item["ProcessId"]));
					process.Kill();
				}
				catch (Exception)
				{
				}
			}
		}
		catch (Exception ex3)
		{
			Diag.Silent("LunarClock.Kill", ex3);
		}
	}

	public static bool Run(Application app)
	{
		_mutex = new Mutex(initiallyOwned: true, "Local\\CA05.LunarClock.Instance", out var createdNew);
		if (!createdNew)
		{
			return false;
		}
		_exit = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, "Local\\CA05.LunarClock.Exit");
		Dispatcher ui = app.Dispatcher;
		ThreadPool.RegisterWaitForSingleObject(_exit, (object? s, bool timedOut) =>
		{
			ui.BeginInvoke((Action)(() =>
			{
				try
				{
					_hook?.Dispose();
				}
				catch (Exception)
				{
				}
				app.Shutdown(0);
			}));
		}, null, -1, executeOnlyOnce: true);
		LunarReminderRunner.DataChanged = (LunarReminderData d) =>
		{
			ui.BeginInvoke((Action)(() =>
			{
				ApplyTakeover(d.ClockTakeover);
			}));
		};
		LunarReminderRunner.Start();
		ApplyTakeover(LunarReminderRunner.Data.ClockTakeover);
		Diag.Log("LunarClock", "Info", "Lịch âm cho đồng hồ thanh tác vụ đang chạy nền");
		DispatcherTimer once = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(10L)
		};
		LunarCalendarWindow.AfterPrewarm = TrimMemory;
		once.Tick += (object? s, EventArgs e) =>
		{
			once.Stop();
			LunarCalendarWindow.PrewarmSoon();
		};
		once.Start();
		return true;
	}

	private static void ApplyTakeover(bool on)
	{
		try
		{
			if (on && _hook == null)
			{
				LunarClockHook lunarClockHook = new LunarClockHook((Rect rect) => LunarCalendarWindow.ToggleAtClock(rect, activate: false), LunarCalendarWindow.CloseOpen, LunarCalendarWindow.ActivateOpen);
				if (lunarClockHook.Start())
				{
					_hook = lunarClockHook;
				}
				else
				{
					Diag.Log("LunarClock", "Warn", "Không gắn được hook đồng hồ thanh tác vụ");
				}
			}
			else if (!on && _hook != null)
			{
				_hook.Dispose();
				_hook = null;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarClock.Takeover", ex);
		}
	}

	public static void SetTakeover(bool on)
	{
		LunarReminderData lunarReminderData = LunarReminderStore.Load();
		if (lunarReminderData.ClockTakeover != on)
		{
			lunarReminderData.ClockTakeover = on;
			LunarReminderStore.Save(lunarReminderData);
		}
	}

	public static void EnsureForReminders()
	{
		try
		{
			if (!IsInstalled())
			{
				if (!IsRunning())
				{
					SetTakeover(on: false);
				}
				Install(out var _);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarClock.EnsureReminders", ex);
		}
	}

	private static void TrimMemory()
	{
		try
		{
			GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
			GC.WaitForPendingFinalizers();
			using Process process = Process.GetCurrentProcess();
			EmptyWorkingSet(process.Handle);
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarClock.Trim", ex);
		}
	}

	[DllImport("psapi.dll")]
	private static extern bool EmptyWorkingSet(nint process);
}
