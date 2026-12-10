using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

internal static class WindowsUpdateControlService
{
	internal sealed class ConflictFinding
	{
		public string Kind { get; set; }

		public string Name { get; set; }

		public string Detail { get; set; }

		public int ProcessId { get; set; }

		public override string ToString()
		{
			return Kind + ": " + Name + (string.IsNullOrEmpty(Detail) ? "" : (" (" + Detail + ")"));
		}
	}

	internal sealed class ConflictReport
	{
		public List<ConflictFinding> Findings { get; } = new List<ConflictFinding>();

		public int Count => Findings.Count;

		public int BlockingCount => Enumerable.Count(Findings, (ConflictFinding f) => f.Kind == "Ifeo" || f.Kind == "Hosts");

		public string Summary
		{
			get
			{
				if (Count != 0)
				{
					return string.Join("\n", Findings.Select((ConflictFinding f) => "• " + f));
				}
				return "Không thấy phần mềm chặn Windows Update khác.";
			}
		}
	}

	public sealed class TakeControlResult
	{
		public Snapshot Final { get; set; }

		public bool Success { get; set; }

		public int Passes { get; set; }

		public int ForeignHandled { get; set; }

		public bool Partial { get; set; }

		public bool Stopped { get; set; }

		public List<string> Log { get; } = new List<string>();

		public string Text => string.Join("\n", Log);
	}

	private struct LUID
	{
		public uint LowPart;

		public int HighPart;
	}

	private struct TOKEN_PRIVILEGES
	{
		public uint PrivilegeCount;

		public LUID Luid;

		public uint Attributes;
	}

	internal sealed class FeatureVerifyReport
	{
		public bool IsRealLocked { get; set; }

		public string SummaryTitle { get; set; }

		public string SummaryDetail { get; set; }

		public List<(string Title, bool Passed, string Detail)> Checks { get; } = new List<(string, bool, string)>();

		public string RawRegOutput { get; set; }

		public string CommandLine { get; set; }
	}

	internal sealed class Snapshot
	{
		public string Product { get; set; }

		public string Edition { get; set; }

		public string DisplayVersion { get; set; }

		public string Build { get; set; }

		public bool IsAdmin { get; set; }

		public bool AutoPolicyOff { get; set; }

		public bool ServiceDisabled { get; set; }

		public string ServiceState { get; set; }

		public bool ServiceStopped { get; set; }

		public string UsoState { get; set; }

		public string MedicState { get; set; }

		public string BitsState { get; set; }

		public string DoState { get; set; }

		public bool AutoBackup { get; set; }

		public bool FeatureBackup { get; set; }

		public bool FeatureLocked { get; set; }

		public bool FeatureMdmSynced { get; set; }

		public string FeatureTarget { get; set; }

		public string FeatureProduct { get; set; }

		public bool HardBlocked { get; set; }

		public bool HardPartial { get; set; }

		public bool SoftPaused { get; set; }

		public string SoftPauseEnd { get; set; }

		public bool UsoDisabled { get; set; }

		public bool MedicDisabled { get; set; }

		public bool MedicProtectedByOs { get; set; }

		public bool BitsDisabled { get; set; }

		public bool DoDisabled { get; set; }

		public bool UhssvcDisabled { get; set; }

		public int TasksDisabled { get; set; }

		public int TasksChecked { get; set; }

		public bool GuardEnabled { get; set; }

		public bool HardBackup { get; set; }

		public bool RebootPending { get; set; }

		public bool SoftBackup { get; set; }

		public bool StoreBlocked { get; set; }

		public bool StoreFriendlyBlocked { get; set; }

		public bool DisableOsUpgrade { get; set; }

		public bool DoNotConnect { get; set; }

		public bool? AllowStoreSaved { get; set; }

		public bool Blocked
		{
			get
			{
				if (!HardBlocked)
				{
					return StoreFriendlyBlocked;
				}
				return true;
			}
		}

		public WindowsUpdatePolicy.BlockState State => WindowsUpdatePolicy.Classify(HardBlocked, StoreFriendlyBlocked, HardPartial);

		public bool FullyBlocked => HardBlocked;

		public bool StoreAllowed
		{
			get
			{
				if (!StoreBlocked)
				{
					return !HardBlocked;
				}
				return false;
			}
		}
	}

	private const string RunKeyPath = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run";

	private const string IfeoPath = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options";

	private const string TaskTreeBase = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Schedule\\TaskCache\\Tree";

	private const int MaxTakeControlPasses = 3;

	private static readonly HashSet<string> KeepOnForceOpen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "WUServer", "WUStatusServer", "UpdateServiceUrlAlternate", "UseWUServer" };

	private static readonly AsyncLocal<Action<int, string>> StageSink = new AsyncLocal<Action<int, string>>();

	public const string GuardArg = "--guard-update";

	private const string GuardTaskName = "CA05UpdateGuard";

	private const string SysApplyTaskName = "CA05UpdateSysApply";

	private const string WU = "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate";

	private const string AU = "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU";

	private const string OSUpgradeKey = "SOFTWARE\\Policies\\Microsoft\\Windows\\OSUpgrade";

	private const string MaintenanceKey = "SOFTWARE\\Policies\\Microsoft\\Windows\\Schedule\\Maintenance";

	private const string StoreKey = "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsStore";

	private const string PauseKey = "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings";

	private const string MdmUpdateKey = "SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update";

	private const string MdmDefaultUpdateKey = "SOFTWARE\\Microsoft\\PolicyManager\\default\\Update\\TargetReleaseVersion";

	private const string BackupRoot = "SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup";

	private const string ServiceBase = "SYSTEM\\CurrentControlSet\\Services\\";

	private static readonly nint HKEY_LOCAL_MACHINE = new IntPtr(-2147483646);

	private const int REG_OPTION_BACKUP_RESTORE = 4;

	private const int KEY_QUERY_VALUE = 1;

	private const int KEY_SET_VALUE = 2;

	private const int KEY_WOW64_64KEY = 256;

	private const int REG_BINARY = 3;

	private const int REG_DWORD = 4;

	private const uint TOKEN_ADJUST_PRIVILEGES = 32u;

	private const uint TOKEN_QUERY = 8u;

	private const uint SE_PRIVILEGE_ENABLED = 2u;

	private const int GuardIntervalMinutes = 30;

	private const string GuardStampFile = "qa98guard.stamp";

	private static readonly string[] GuardFileExts = new string[7] { ".dll", ".json", ".pri", ".cert", ".config", ".ico", ".winmd" };

	private static readonly string[] GuardExtraDirs = new string[2] { "Drivers", "runtimes" };

	private static IReadOnlyList<string> HardServices => WindowsUpdatePolicy.HardServices;

	private static IReadOnlyList<string> SoftKeepServices => WindowsUpdatePolicy.SoftKeepServices;

	private static IReadOnlyList<string> KeyTasks => WindowsUpdatePolicy.KeyTasks;

	private static IReadOnlyList<string> AllUpdateTasks => WindowsUpdatePolicy.AllUpdateTasks;

	private static DateTime SoftPauseEnd => WindowsUpdatePolicy.SoftPauseEndUtc;

	internal static void Stage(int percent, string text)
	{
		try
		{
			StageSink.Value?.Invoke(Math.Max(0, Math.Min(100, percent)), text);
		}
		catch
		{
		}
	}

	public static ConflictReport DetectConflicts()
	{
		ConflictReport conflictReport = new ConflictReport();
		if (!OperatingSystem.IsWindows())
		{
			return conflictReport;
		}
		int id = Process.GetCurrentProcess().Id;
		try
		{
			Process[] processes = Process.GetProcesses();
			foreach (Process process in processes)
			{
				try
				{
					if (process.Id != id)
					{
						string text = "";
						try
						{
							text = process.MainWindowTitle ?? "";
						}
						catch
						{
						}
						if ((text.IndexOf("Stop Updates", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("Windows", StringComparison.OrdinalIgnoreCase) >= 0) || WindowsUpdateAuthority.IsForeignBlockerName(process.ProcessName))
						{
							conflictReport.Findings.Add(new ConflictFinding
							{
								Kind = "Process",
								Name = process.ProcessName + ".exe",
								Detail = "PID " + process.Id,
								ProcessId = process.Id
							});
						}
					}
				}
				catch
				{
				}
				finally
				{
					process.Dispose();
				}
			}
		}
		catch
		{
		}
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT Name, DisplayName, State, PathName, ProcessId FROM Win32_Service");
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			foreach (ManagementObject item in managementObjectCollection)
			{
				using (item)
				{
					string name = String(item["Name"]);
					string name2 = String(item["DisplayName"]);
					string text2 = String(item["PathName"]);
					if (WindowsUpdateAuthority.IsForeignBlockerName(name) || WindowsUpdateAuthority.IsForeignBlockerName(name2) || WindowsUpdateAuthority.IsForeignBlockerName(Path.GetFileName(text2.Trim('"'))))
					{
						conflictReport.Findings.Add(new ConflictFinding
						{
							Kind = "Service",
							Name = name,
							Detail = String(item["State"]),
							ProcessId = Number(item["ProcessId"])
						});
					}
				}
			}
		}
		catch
		{
		}
		foreach (string item2 in ListForeignTasks())
		{
			conflictReport.Findings.Add(new ConflictFinding
			{
				Kind = "Task",
				Name = item2
			});
		}
		foreach (var (registryKey, detail) in RunKeyHives())
		{
			try
			{
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", writable: false);
				if (registryKey2 == null)
				{
					continue;
				}
				string[] valueNames = registryKey2.GetValueNames();
				foreach (string name3 in valueNames)
				{
					string text3 = String(registryKey2.GetValue(name3));
					if (WindowsUpdateAuthority.IsForeignBlockerName(name3) || WindowsUpdateAuthority.IsForeignBlockerName(Path.GetFileName(text3.Trim('"').Split(' ')[0])))
					{
						conflictReport.Findings.Add(new ConflictFinding
						{
							Kind = "RunKey",
							Name = name3,
							Detail = detail
						});
					}
				}
			}
			catch
			{
			}
		}
		try
		{
			using RegistryKey registryKey3 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			foreach (string ifeoTarget in WindowsUpdateAuthority.IfeoTargets)
			{
				using RegistryKey registryKey4 = registryKey3.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options\\" + ifeoTarget, writable: false);
				string text4 = String(registryKey4?.GetValue("Debugger"));
				if (text4.Length > 0)
				{
					conflictReport.Findings.Add(new ConflictFinding
					{
						Kind = "Ifeo",
						Name = ifeoTarget,
						Detail = "Debugger=" + text4
					});
				}
			}
		}
		catch
		{
		}
		try
		{
			string path = HostsPath();
			if (File.Exists(path))
			{
				int num = File.ReadAllLines(path).Count(WindowsUpdateAuthority.IsUpdateHostsBlockLine);
				if (num > 0)
				{
					conflictReport.Findings.Add(new ConflictFinding
					{
						Kind = "Hosts",
						Name = "hosts",
						Detail = num + " dòng chặn máy chủ cập nhật"
					});
				}
			}
		}
		catch
		{
		}
		return conflictReport;
	}

	private static string HostsPath()
	{
		return Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts");
	}

	private static IEnumerable<(RegistryKey Hive, string Label)> RunKeyHives()
	{
		RegistryKey registryKey = null;
		RegistryKey hkcu = null;
		try
		{
			registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
		}
		catch
		{
		}
		try
		{
			hkcu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
		}
		catch
		{
		}
		if (registryKey != null)
		{
			yield return (Hive: registryKey, Label: "HKLM");
		}
		if (hkcu != null)
		{
			yield return (Hive: hkcu, Label: "HKCU");
		}
	}

	private static List<string> ListForeignTasks()
	{
		List<string> list = new List<string>();
		try
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo
			{
				FileName = Path.Combine(Environment.SystemDirectory, "schtasks.exe"),
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true
			};
			processStartInfo.ArgumentList.Add("/Query");
			processStartInfo.ArgumentList.Add("/FO");
			processStartInfo.ArgumentList.Add("CSV");
			processStartInfo.ArgumentList.Add("/NH");
			using Process process = new Process
			{
				StartInfo = processStartInfo
			};
			if (!process.Start())
			{
				return list;
			}
			process.StandardError.ReadToEndAsync();
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			if (!process.WaitForExit(15000))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				return list;
			}
			string[] array = (task.Wait(3000) ? (task.Result ?? "") : "").Split('\n');
			for (int i = 0; i < array.Length; i++)
			{
				string text = array[i].Trim();
				if (text.StartsWith("\""))
				{
					int num = text.IndexOf("\",\"", StringComparison.Ordinal);
					string text2 = ((num > 1) ? text.Substring(1, num - 1) : text.Trim('"')).Trim();
					if (!text2.StartsWith("\\Microsoft\\", StringComparison.OrdinalIgnoreCase) && WindowsUpdateAuthority.IsForeignBlockerName(text2) && !list.Contains(text2))
					{
						list.Add(text2);
					}
				}
			}
		}
		catch
		{
		}
		return list;
	}

	public static async Task<int> NeutralizeForeignAsync(ConflictReport report, List<string> log)
	{
		RequireAdmin();
		EnableBackupRestorePrivileges();
		report = report ?? DetectConflicts();
		int handled = 0;
		List<string> sysKill = new List<string>();
		foreach (ConflictFinding f in report.Findings.Where((ConflictFinding x) => x.Kind == "Service"))
		{
			TrySetServiceStartPrivilegedSafe(f.Name, 4);
			try
			{
				await ScAsync(f.Name, "config", "disabled").ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
			try
			{
				await RunExeAsync(Path.Combine(Environment.SystemDirectory, "sc.exe"), new string[6] { "failure", f.Name, "reset=", "0", "actions=", "" }).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
			try
			{
				await ScAsync(f.Name, "stop").ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
			if (f.ProcessId > 0 && f.ProcessId != Process.GetCurrentProcess().Id)
			{
				try
				{
					using Process process = Process.GetProcessById(f.ProcessId);
					process.Kill(entireProcessTree: true);
					process.WaitForExit(3000);
				}
				catch
				{
					sysKill.Add($"taskkill /F /PID {f.ProcessId} >nul 2>&1");
				}
			}
			L("Đã tắt dịch vụ ngoài: " + f.Name);
			handled++;
		}
		foreach (ConflictFinding f in report.Findings.Where((ConflictFinding x) => x.Kind == "Task"))
		{
			try
			{
				await SchtasksAsync(new string[4] { "/Change", "/TN", f.Name, "/Disable" }).ConfigureAwait(continueOnCapturedContext: false);
				L("Đã tắt task ngoài: " + f.Name);
				handled++;
			}
			catch (Exception ex)
			{
				L("Không tắt được task " + f.Name + ": " + ex.Message);
			}
		}
		foreach (ConflictFinding item in report.Findings.Where((ConflictFinding x) => x.Kind == "RunKey"))
		{
			try
			{
				using RegistryKey registryKey = RegistryKey.OpenBaseKey((item.Detail == "HKLM") ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true);
				if (registryKey2 != null)
				{
					registryKey2.DeleteValue(item.Name, throwOnMissingValue: false);
					L("Đã bỏ khởi động cùng Windows: " + item.Name);
					handled++;
				}
			}
			catch (Exception ex2)
			{
				L("Không bỏ được Run " + item.Name + ": " + ex2.Message);
			}
		}
		foreach (ConflictFinding item2 in report.Findings.Where((ConflictFinding x) => x.Kind == "Ifeo"))
		{
			try
			{
				using RegistryKey registryKey3 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
				using RegistryKey registryKey4 = registryKey3.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options\\" + item2.Name, writable: true);
				registryKey4?.DeleteValue("Debugger", throwOnMissingValue: false);
				L("Đã gỡ IFEO Debugger của " + item2.Name);
				handled++;
			}
			catch (Exception ex3)
			{
				sysKill.Add($"reg delete \"HKLM\\{"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options"}\\{item2.Name}\" /v Debugger /f /reg:64 >nul 2>&1");
				L("IFEO " + item2.Name + " bị khóa quyền, chuyển sang xóa bằng SYSTEM (" + ex3.Message + ")");
			}
		}
		if (report.Findings.Any((ConflictFinding x) => x.Kind == "Hosts"))
		{
			try
			{
				string text = HostsPath();
				string[] array = File.ReadAllLines(text);
				string text2 = text + ".qa98.bak";
				if (!File.Exists(text2))
				{
					File.Copy(text, text2, overwrite: false);
				}
				string[] array2 = array.Where((string l) => !WindowsUpdateAuthority.IsUpdateHostsBlockLine(l)).ToArray();
				File.WriteAllLines(text, array2);
				L("Đã dọn " + (array.Length - array2.Length) + " dòng chặn trong hosts (bản gốc: hosts.qa98.bak)");
				handled++;
			}
			catch (Exception ex4)
			{
				L("Không sửa được hosts: " + ex4.Message);
			}
		}
		if (sysKill.Count > 0)
		{
			try
			{
				await RunAsSystemBatchAsync(sysKill).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
		}
		foreach (ConflictFinding item3 in report.Findings.Where((ConflictFinding x) => x.Kind == "Process"))
		{
			try
			{
				using Process process2 = Process.GetProcessById(item3.ProcessId);
				string processName = process2.ProcessName;
				process2.Kill(entireProcessTree: true);
				process2.WaitForExit(3000);
				L("Đã dừng tiến trình ngoài: " + processName + " (PID " + item3.ProcessId + ")");
				handled++;
			}
			catch (ArgumentException)
			{
			}
			catch (Exception ex6)
			{
				L("Không dừng được " + item3.Name + ": " + ex6.Message);
			}
		}
		return handled;
		void L(string s)
		{
			lock (log)
			{
				log.Add(s);
			}
		}
	}

	private static bool TrySetServiceStartPrivilegedSafe(string svc, int start)
	{
		using (RegistryKey registryKey = MachineRead("SYSTEM\\CurrentControlSet\\Services\\" + svc))
		{
			if (registryKey == null)
			{
				return false;
			}
		}
		return TrySetServiceStartPrivileged(svc, start);
	}

	private static string Tr(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static async Task<WindowsUpdatePolicy.ForceOpenMode> ForceOpenAsync(List<string> log, WuOpenPlanner.Intent intent)
	{
		if (intent == WuOpenPlanner.Intent.UndoQa98)
		{
			WuOpenPlanner.Action a = WuOpenPlanner.Plan(intent, ReadQa98BackupState(), confirmed: false, WuOpenPlanner.Management.NotManaged);
			if (WuOpenPlanner.IsStop(a))
			{
				throw new InvalidOperationException(WuOpenPlanner.StopMessage(a));
			}
		}
		Stage(32, "Sao lưu chính sách hiện tại");
		bool flag;
		using (RegistryKey registryKey = MachineRead("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate"))
		{
			flag = registryKey != null;
		}
		if (flag)
		{
			try
			{
				string text = Path.Combine(AppPaths.Common, "Backup");
				Directory.CreateDirectory(text);
				string file = Path.Combine(text, "WindowsUpdatePolicy_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".reg");
				await RunExeAsync(Path.Combine(Environment.SystemDirectory, "reg.exe"), new string[5] { "export", "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", file, "/y", "/reg:64" }, 10).ConfigureAwait(continueOnCapturedContext: false);
				if (!File.Exists(file))
				{
					throw new InvalidOperationException("reg export không tạo được file " + file);
				}
				L("Đã sao lưu chính sách hiện tại: " + file);
			}
			catch (Exception ex)
			{
				L("Không sao lưu được chính sách hiện tại — dừng, không thay đổi gì: " + ex.Message);
				throw new InvalidOperationException("Không sao lưu được chính sách Windows Update hiện tại nên CA05 dừng Mở thật (chưa thay đổi gì). " + ex.Message, ex);
			}
		}
		else
		{
			L("Không có khóa chính sách WindowsUpdate — không cần sao lưu.");
		}
		Stage(40, "Tắt Guard giữ khóa");
		try
		{
			await DisableGuardAsync().ConfigureAwait(continueOnCapturedContext: false);
			L("Đã tắt Guard để không áp lại chặn.");
		}
		catch
		{
		}
		Stage(48, "Khôi phục cấu hình gốc của CA05");
		bool hadHard = false;
		Dictionary<string, (int Start, int Delayed)> origStart = new Dictionary<string, (int, int)>(StringComparer.OrdinalIgnoreCase);
		using (RegistryKey registryKey2 = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Hard"))
		{
			hadHard = Number(registryKey2?.GetValue("Captured")) == 1;
			if (registryKey2 != null)
			{
				foreach (string item in HardServices.Concat(WindowsUpdateAuthority.ExtraServices))
				{
					if (Number(registryKey2.GetValue("svc_" + item + ".Exists")) == 1)
					{
						origStart[item] = (Number(registryKey2.GetValue("svc_" + item + ".Start"), 3), Number(registryKey2.GetValue("svc_" + item + ".Delayed")));
					}
				}
			}
		}
		bool? softOk = null;
		bool? hardOk = null;
		bool flag2;
		using (RegistryKey registryKey3 = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Soft"))
		{
			flag2 = Number(registryKey3?.GetValue("Captured")) == 1;
		}
		if (flag2)
		{
			try
			{
				await UnblockSoftAsync(retainBackup: true).ConfigureAwait(continueOnCapturedContext: false);
				softOk = true;
				L(Tr("Đã gỡ Pause kiểu cũ của CA05.", "Removed CA05's legacy Pause."));
			}
			catch (Exception ex2)
			{
				softOk = false;
				L(Tr("Khôi phục bản sao Pause (Soft) lỗi: ", "Restoring the Pause (Soft) backup failed: ") + ex2.Message);
			}
		}
		if (hadHard && softOk != false)
		{
			try
			{
				await UnblockHardAsync(retainBackup: true).ConfigureAwait(continueOnCapturedContext: false);
				hardOk = true;
				L(Tr("Đã khôi phục theo bản sao Hard của CA05.", "Restored from CA05's Hard backup."));
			}
			catch (Exception ex3)
			{
				hardOk = false;
				L(Tr("Khôi phục bản sao Hard lỗi: ", "Restoring the Hard backup failed: ") + ex3.Message);
			}
		}
		WindowsUpdatePolicy.ForceOpenMode mode = WindowsUpdatePolicy.PlanForceOpen(hadHard ? new bool?(hardOk == true) : ((bool?)null), softOk);
		switch (mode)
		{
		case WindowsUpdatePolicy.ForceOpenMode.Stop:
			throw new InvalidOperationException(Tr("Khôi phục bản sao của CA05 chưa thành công — đã GIỮ bản sao và dừng, không ghi thêm bước nào.", "CA05's backup could not be restored — the backup was KEPT and nothing further was written."));
		case WindowsUpdatePolicy.ForceOpenMode.UndoOnly:
		{
			L(Tr("Chỉ hoàn tác phần CA05 đã thay đổi — giữ nguyên chính sách, dịch vụ, tác vụ và quyền do tổ chức/công cụ khác đặt.", "Undid only what CA05 changed — policies, services, tasks and permissions set by the organization/other tools were left as they are."));
			Stage(86, "Đánh thức dịch vụ Windows Update");
			string[] array = new string[2] { "wuauserv", "UsoSvc" };
			foreach (string service2 in array)
			{
				try
				{
					await ScAsync(service2, "start").ConfigureAwait(continueOnCapturedContext: false);
				}
				catch
				{
				}
			}
			return mode;
		}
		default:
		{
			if (!hadHard && intent == WuOpenPlanner.Intent.UndoQa98)
			{
				throw new InvalidOperationException(WuOpenPlanner.StopMessage(WuOpenPlanner.Action.StopNoBackup));
			}
			if (!hadHard)
			{
				Stage(60, "Gỡ chính sách chặn trong Registry");
				await ClearHardPoliciesAsync().ConfigureAwait(continueOnCapturedContext: false);
				bool flag3 = KeepDriverExclude();
				bool flag4 = IsLoopbackWsus();
				foreach (string item2 in WindowsUpdateAuthority.ForeignPolicyValuesWu)
				{
					if ((flag4 || !KeepOnForceOpen.Contains(item2)) && (!flag3 || !(item2 == "ExcludeWUDriversInQualityUpdate")))
					{
						DeleteValue("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", item2);
					}
				}
				foreach (string item3 in WindowsUpdateAuthority.ForeignPolicyValuesAu)
				{
					if (flag4 || !KeepOnForceOpen.Contains(item3))
					{
						DeleteValue("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", item3);
					}
				}
				L("Đã gỡ chính sách chặn trong Registry (GPO + MDM + Pause).");
			}
			else
			{
				L("Đã khôi phục theo bản sao của CA05 — không xóa thêm chính sách (giữ nguyên giá trị gốc, kể cả do tổ chức đặt).");
			}
			Stage(68, "Đưa dịch vụ về Manual & mở quyền TaskCache");
			List<string> sys = new List<string>();
			List<string> allSvcs = HardServices.Concat(WindowsUpdateAuthority.ExtraServices).ToList();
			string aclIni = null;
			try
			{
				StringBuilder stringBuilder = new StringBuilder();
				foreach (string item4 in allSvcs)
				{
					using (RegistryKey registryKey4 = MachineRead("SYSTEM\\CurrentControlSet\\Services\\" + item4))
					{
						if (registryKey4 == null)
						{
							continue;
						}
					}
					stringBuilder.AppendLine("HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\" + item4 + " [1 5 8 17]");
				}
				foreach (string allUpdateTask in AllUpdateTasks)
				{
					string text2 = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Schedule\\TaskCache\\Tree" + allUpdateTask;
					using (RegistryKey registryKey5 = MachineRead(text2))
					{
						if (registryKey5 == null)
						{
							continue;
						}
					}
					stringBuilder.AppendLine("HKEY_LOCAL_MACHINE\\" + text2 + " [1 5 8 17]");
				}
				if (stringBuilder.Length > 0)
				{
					aclIni = Path.Combine(SecureSystemDir(), "qa98_acl_" + Guid.NewGuid().ToString("N") + ".ini");
					File.WriteAllText(aclIni, stringBuilder.ToString(), Encoding.ASCII);
					sys.Add("regini \"" + aclIni + "\" >nul 2>&1");
					L("Trả quyền ghi mặc định cho khóa dịch vụ và TaskCache của Windows Update.");
				}
			}
			catch
			{
			}
			foreach (string file in allSvcs)
			{
				int num;
				using (RegistryKey registryKey6 = MachineRead("SYSTEM\\CurrentControlSet\\Services\\" + file))
				{
					if (registryKey6 == null)
					{
						continue;
					}
					num = Number(registryKey6.GetValue("Start"), 3);
					goto IL_0b10;
				}
				IL_0b10:
				if (num != 4 && (!origStart.TryGetValue(file, out (int, int) value) || value.Item1 == num || value.Item1 == 4))
				{
					continue;
				}
				int num2;
				int delayed;
				if (origStart.TryGetValue(file, out (int, int) value2) && value2.Item1 != 4)
				{
					(num2, delayed) = value2;
				}
				else
				{
					(num2, delayed) = WindowsDefaultStart(file);
				}
				L($"{file}: Start {num} → {num2}{((num2 == 2 && delayed == 1) ? " (trễ)" : "")} ({(origStart.ContainsKey(file) ? "theo bản sao lúc khóa" : "mặc định Windows")}).");
				Diag.Log("WindowsUpdate", "Info", $"ForceOpen {file}: Start {num} -> {num2}/{delayed} ({(origStart.ContainsKey(file) ? "backup" : "default")})");
				TrySetServiceStartPrivileged(file, num2, delayed);
				string text3 = num2 switch
				{
					3 => "demand", 
					2 => (delayed == 1) ? "delayed-auto" : "auto", 
					_ => null, 
				};
				if (text3 != null)
				{
					try
					{
						await ScAsync(file, "config", text3).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch
					{
					}
				}
				sys.Add($"reg add \"HKLM\\SYSTEM\\CurrentControlSet\\Services\\{file}\" /v Start /t REG_DWORD /d {num2} /f >nul 2>&1");
				if (num2 == 2)
				{
					sys.Add($"reg add \"HKLM\\SYSTEM\\CurrentControlSet\\Services\\{file}\" /v DelayedAutoStart /t REG_DWORD /d {delayed} /f >nul 2>&1");
				}
			}
			Stage(78, "Bật lại toàn bộ tác vụ nền");
			foreach (string allUpdateTask2 in AllUpdateTasks)
			{
				sys.Add($"schtasks /Change /TN \"{allUpdateTask2}\" /Enable >nul 2>&1 || (reg delete \"HKLM\\{"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Schedule\\TaskCache\\Tree"}{allUpdateTask2}\" /v SD /f /reg:64 >nul 2>&1 & schtasks /Change /TN \"{allUpdateTask2}\" /Enable >nul 2>&1)");
			}
			try
			{
				await RunAsSystemBatchAsync(sys).ConfigureAwait(continueOnCapturedContext: false);
			}
			finally
			{
				try
				{
					if (aclIni != null && File.Exists(aclIni))
					{
						File.Delete(aclIni);
					}
				}
				catch
				{
				}
			}
			foreach (string item5 in allSvcs)
			{
				ResetKeyAclToInherited("SYSTEM\\CurrentControlSet\\Services\\" + item5);
			}
			foreach (string allUpdateTask3 in AllUpdateTasks)
			{
				ResetKeyAclToInherited("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Schedule\\TaskCache\\Tree" + allUpdateTask3);
			}
			foreach (string allUpdateTask4 in AllUpdateTasks)
			{
				try
				{
					await SchtasksAsync(new string[4] { "/Change", "/TN", allUpdateTask4, "/Enable" }).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch
				{
				}
			}
			L("Đã đưa dịch vụ về Manual và bật lại toàn bộ 8 tác vụ nền.");
			try
			{
				using RegistryKey registryKey7 = MachineWrite("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup");
				registryKey7?.SetValue("LastForceOpenUtc", DateTime.UtcNow.Ticks, RegistryValueKind.QWord);
			}
			catch
			{
			}
			Stage(86, "Đánh thức dịch vụ Windows Update");
			string[] array = new string[2] { "wuauserv", "UsoSvc" };
			foreach (string service in array)
			{
				try
				{
					await ScAsync(service, "start").ConfigureAwait(continueOnCapturedContext: false);
				}
				catch
				{
				}
			}
			return mode;
		}
		}
		void L(string s)
		{
			lock (log)
			{
				log.Add(s);
			}
		}
	}

	private static (int Start, int Delayed) WindowsDefaultStart(string svc)
	{
		string text = (svc ?? "").ToLowerInvariant();
		if (!(text == "dosvc"))
		{
			if (text == "usosvc")
			{
				return (Start: 2, Delayed: 1);
			}
			return (Start: 3, Delayed: 0);
		}
		return (Start: 2, Delayed: 1);
	}

	private static void ResetKeyAclToInherited(string subPath)
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey(subPath.TrimStart('\\'), RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.ReadPermissions | RegistryRights.ChangePermissions);
			if (registryKey != null)
			{
				RegistrySecurity registrySecurity = new RegistrySecurity();
				registrySecurity.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
				registryKey.SetAccessControl(registrySecurity);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("WU.ResetAcl " + subPath, ex);
		}
	}

	private static bool IsLoopbackWsus()
	{
		try
		{
			using RegistryKey registryKey = MachineRead("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate");
			string text = String(registryKey?.GetValue("WUServer")).Trim().ToLowerInvariant();
			if (text.Length == 0)
			{
				return false;
			}
			string text2 = text;
			int num = text2.IndexOf("://", StringComparison.Ordinal);
			if (num >= 0)
			{
				text2 = text2.Substring(num + 3);
			}
			if (text2.StartsWith("[", StringComparison.Ordinal))
			{
				text2 = text2.Substring(1, Math.Max(0, text2.IndexOf(']') - 1));
			}
			else
			{
				int num2 = text2.IndexOfAny(new char[2] { ':', '/' });
				if (num2 >= 0)
				{
					text2 = text2.Substring(0, num2);
				}
			}
			return text2 == "localhost" || text2.StartsWith("127.", StringComparison.Ordinal) || text2 == "0.0.0.0" || text2 == "::1";
		}
		catch
		{
			return false;
		}
	}

	private static WuOpenPlanner.BackupState ReadBackupState(string category)
	{
		try
		{
			using RegistryKey registryKey = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\" + category);
			return WuOpenPlanner.ClassifyBackup(registryKey != null, Number(registryKey?.GetValue("Captured")) == 1, readError: false);
		}
		catch
		{
			return WuOpenPlanner.ClassifyBackup(keyExists: true, captured: false, readError: true);
		}
	}

	public static WuOpenPlanner.BackupState ReadQa98BackupState()
	{
		return WuOpenPlanner.Combine(ReadBackupState("Hard"), ReadBackupState("Soft"));
	}

	[DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
	private static extern int NetGetJoinInformation(string server, out nint name, out int status);

	[DllImport("netapi32.dll")]
	private static extern int NetApiBufferFree(nint buffer);

	private static bool? IsDomainJoined()
	{
		try
		{
			if (NetGetJoinInformation(null, out var name, out var status) != 0)
			{
				return null;
			}
			if (name != IntPtr.Zero)
			{
				NetApiBufferFree(name);
			}
			return status == 3;
		}
		catch
		{
			return null;
		}
	}

	private static bool? IsMdmEnrolled()
	{
		try
		{
			using RegistryKey registryKey = MachineRead("SOFTWARE\\Microsoft\\Enrollments");
			if (registryKey == null)
			{
				return false;
			}
			string[] subKeyNames = registryKey.GetSubKeyNames();
			foreach (string name in subKeyNames)
			{
				using RegistryKey registryKey2 = registryKey.OpenSubKey(name, writable: false);
				if (registryKey2 != null && WuOpenPlanner.IsActiveMdmEnrollment(registryKey2.GetValue("EnrollmentState"), registryKey2.GetValue("ProviderID")))
				{
					return true;
				}
			}
			return false;
		}
		catch
		{
			return null;
		}
	}

	private static bool? HasRealWsus()
	{
		try
		{
			using RegistryKey registryKey = MachineRead("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate");
			return String(registryKey?.GetValue("WUServer")).Trim().Length > 0 && !IsLoopbackWsus();
		}
		catch
		{
			return null;
		}
	}

	public static WuOpenPlanner.Management DetectManagement()
	{
		return WuOpenPlanner.ClassifyManagement(IsDomainJoined(), IsMdmEnrolled(), HasRealWsus());
	}

	private static bool OpenOk(Snapshot s, bool ignoreBackup = false)
	{
		if (WindowsUpdateAuthority.IsTrulyOpen(s.AutoPolicyOff, s.DisableOsUpgrade, s.DoNotConnect, s.StoreBlocked, s.ServiceDisabled, s.UsoDisabled, s.MedicDisabled, s.SoftPaused, !ignoreBackup && s.HardBackup))
		{
			return s.TasksDisabled == 0;
		}
		return false;
	}

	public static async Task<TakeControlResult> TakeControlAsync(bool wantBlock, bool allowStore, Action<string> progress = null, Action<int, string> stage = null, WuOpenPlanner.Intent intent = WuOpenPlanner.Intent.UndoQa98, bool repairConfirmed = false)
	{
		StageSink.Value = stage;
		Stage(3, "Kiểm tra quyền Administrator");
		RequireAdmin();
		EnableBackupRestorePrivileges();
		TakeControlResult res = new TakeControlResult();
		if (!wantBlock)
		{
			Stage(5, Tr("Kiểm tra bản sao CA05 và chính sách tổ chức", "Checking CA05 backup and organization policy"));
			WuOpenPlanner.BackupState backup = ReadQa98BackupState();
			WuOpenPlanner.Management management = ((intent == WuOpenPlanner.Intent.RepairWindowsUpdate) ? DetectManagement() : WuOpenPlanner.Management.NotManaged);
			WuOpenPlanner.Action action = WuOpenPlanner.Plan(intent, backup, repairConfirmed, management);
			if (WuOpenPlanner.IsStop(action))
			{
				res.Stopped = true;
				L(WuOpenPlanner.StopMessage(action));
				TakeControlResult takeControlResult = res;
				takeControlResult.Final = await Task.Run((Func<Snapshot>)Read).ConfigureAwait(continueOnCapturedContext: false);
				return res;
			}
			L((action == WuOpenPlanner.Action.Undo) ? Tr("Chế độ: Hoàn tác CA05 — chỉ trả lại phần CA05 đã ghi.", "Mode: Undo CA05 — restores only what CA05 wrote.") : Tr("Chế độ: Sửa Windows Update — không có bản sao CA05, máy không do tổ chức quản lý, bạn đã đồng ý.", "Mode: Repair Windows Update — no CA05 backup, PC not managed by an organization, you agreed."));
		}
		WindowsUpdatePolicy.ForceOpenMode lastOpenMode = WindowsUpdatePolicy.ForceOpenMode.BroadFix;
		for (int pass = 1; pass <= 3; pass++)
		{
			res.Passes = pass;
			L("— Lượt " + pass + "/" + 3 + " —");
			Stage((pass == 1) ? 8 : Math.Min(97, 90 + pass), (pass == 1) ? "Quét phần mềm chặn/bật khác" : ("Lượt " + pass + ": chưa khớp, quét và áp lại"));
			ConflictReport conflictReport = await Task.Run((Func<ConflictReport>)DetectConflicts).ConfigureAwait(continueOnCapturedContext: false);
			Stage((pass == 1) ? 20 : Math.Min(97, 91 + pass), (conflictReport.Count > 0) ? ("Phát hiện " + conflictReport.Count + " thành phần phần mềm ngoài") : "Không có phần mềm chặn khác");
			if (!wantBlock && intent == WuOpenPlanner.Intent.UndoQa98 && conflictReport.Count > 0)
			{
				L(Tr($"Có {conflictReport.Count} thành phần chặn bên ngoài — lượt hoàn tác này KHÔNG đụng tới chúng.", $"{conflictReport.Count} external blocking components found — this undo pass does NOT touch them."));
			}
			else if (conflictReport.Count > 0)
			{
				L("Phát hiện " + conflictReport.Count + " thành phần phần mềm ngoài:");
				foreach (ConflictFinding finding in conflictReport.Findings)
				{
					L("  • " + finding);
				}
				Stage(24, "Vô hiệu hóa phần mềm ngoài");
				TakeControlResult takeControlResult2 = res;
				TakeControlResult takeControlResult = takeControlResult2;
				int foreignHandled = takeControlResult2.ForeignHandled;
				takeControlResult.ForeignHandled = foreignHandled + await NeutralizeForeignAsync(conflictReport, res.Log).ConfigureAwait(continueOnCapturedContext: false);
				Stage(30, "Đã vô hiệu hóa phần mềm ngoài");
			}
			else
			{
				L("Không có phần mềm chặn khác.");
			}
			if (wantBlock)
			{
				L("Đang áp chế độ " + (allowStore ? "chặn (giữ Microsoft Store)" : "chặn cứng") + "...");
				await BlockAsync(allowStore).ConfigureAwait(continueOnCapturedContext: false);
				IEnumerable<string> enumerable;
				if (!allowStore)
				{
					IEnumerable<string> extraServices = WindowsUpdateAuthority.ExtraServices;
					enumerable = extraServices;
				}
				else
				{
					enumerable = Enumerable.Empty<string>();
				}
				foreach (string item in enumerable)
				{
					using (RegistryKey registryKey = MachineRead("SYSTEM\\CurrentControlSet\\Services\\" + item))
					{
						if (registryKey == null)
						{
							continue;
						}
					}
					TrySetServiceStartPrivileged(item, 4);
					try
					{
						await ScAsync(item, "config", "disabled").ConfigureAwait(continueOnCapturedContext: false);
					}
					catch
					{
					}
				}
			}
			else
			{
				L("Đang mở Windows Update thật...");
				lastOpenMode = await ForceOpenAsync(res.Log, intent).ConfigureAwait(continueOnCapturedContext: false);
			}
			Stage(90, "Chờ dịch vụ Windows ổn định");
			await Task.Delay(1200).ConfigureAwait(continueOnCapturedContext: false);
			Stage(93, "Đọc lại trạng thái thật để xác minh");
			Snapshot s = await Task.Run((Func<Snapshot>)Read).ConfigureAwait(continueOnCapturedContext: false);
			res.Final = s;
			if ((!wantBlock) ? OpenOk(s, ignoreBackup: true) : ((allowStore ? s.StoreFriendlyBlocked : s.HardBlocked) && WindowsUpdatePolicy.AllUpdateTasksDisabled(s.TasksDisabled, s.TasksChecked)))
			{
				if (!wantBlock)
				{
					VerifyRestoredBackup("Hard");
					VerifyRestoredBackup("Soft");
					Discard("Hard");
					Discard("Soft");
					TakeControlResult takeControlResult = res;
					takeControlResult.Final = await Task.Run((Func<Snapshot>)Read).ConfigureAwait(continueOnCapturedContext: false);
				}
				res.Success = true;
				Stage(96, "Đã xác minh");
				L("✓ Đã xác minh: " + (wantBlock ? ("đang chặn đúng chế độ (" + s.TasksDisabled + "/" + s.TasksChecked + " tác vụ đã tắt).") : "Windows Update đã mở thật hoàn toàn."));
				break;
			}
			if (!wantBlock && lastOpenMode == WindowsUpdatePolicy.ForceOpenMode.UndoOnly)
			{
				try
				{
					VerifyRestoredBackup("Hard");
					VerifyRestoredBackup("Soft");
					Discard("Hard");
					Discard("Soft");
				}
				catch (Exception ex)
				{
					L(Tr("Chưa xác minh được bản sao — đã giữ lại: ", "Backup not verified — kept: ") + ex.Message);
				}
				res.Partial = true;
				L(Tr("Một phần: đã hoàn tác phần CA05 thay đổi, nhưng Windows Update vẫn bị chính sách tổ chức hoặc công cụ khác chặn. Bấm Mở thật lần nữa nếu muốn gỡ cả phần đó.", "Partial: CA05's changes were undone, but Windows Update is still blocked by an organization policy or another tool. Run Force open again to remove that too."));
				break;
			}
			if (wantBlock && (allowStore ? s.StoreFriendlyBlocked : s.HardBlocked) && !WindowsUpdatePolicy.AllUpdateTasksDisabled(s.TasksDisabled, s.TasksChecked))
			{
				L("Chính sách & dịch vụ đã khóa nhưng mới " + s.TasksDisabled + "/" + s.TasksChecked + " tác vụ cập nhật bị tắt — chưa báo chặn thành công.");
			}
			L("Chưa khớp sau lượt " + pass + ((pass < 3) ? " — CA05 quét lại và áp tiếp." : "."));
		}
		if (!res.Success && !res.Partial && !res.Stopped)
		{
			L("CA05 đã thử hết khả năng. Nếu vẫn không khớp, máy có thể do tổ chức quản lý (GPO/MDM/Intune) hoặc có phần mềm bảo mật chặn can thiệp.");
		}
		return res;
		void L(string text)
		{
			res.Log.Add(text);
			try
			{
				progress?.Invoke(text);
			}
			catch
			{
			}
		}
	}

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool OpenProcessToken(nint ProcessHandle, uint DesiredAccess, out nint TokenHandle);

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool LookupPrivilegeValueW(string lpSystemName, string lpName, out LUID lpLuid);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool AdjustTokenPrivileges(nint TokenHandle, bool DisableAllPrivileges, ref TOKEN_PRIVILEGES NewState, uint BufferLength, nint PreviousState, nint ReturnLength);

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentProcess();

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool CloseHandle(nint hObject);

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
	private static extern int RegOpenKeyExW(nint hKey, string lpSubKey, int ulOptions, int samDesired, out nint phkResult);

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
	private static extern int RegSetValueExW(nint hKey, string lpValueName, int Reserved, int dwType, ref int lpData, int cbData);

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegSetValueExW")]
	private static extern int RegSetValueExBytes(nint hKey, string lpValueName, int Reserved, int dwType, byte[] lpData, int cbData);

	[DllImport("advapi32.dll")]
	private static extern int RegCloseKey(nint hKey);

	private static void EnableBackupRestorePrivileges()
	{
		try
		{
			if (!OpenProcessToken(GetCurrentProcess(), 40u, out var TokenHandle))
			{
				return;
			}
			try
			{
				string[] array = new string[3] { "SeRestorePrivilege", "SeBackupPrivilege", "SeTakeOwnershipPrivilege" };
				foreach (string lpName in array)
				{
					if (LookupPrivilegeValueW(null, lpName, out var lpLuid))
					{
						TOKEN_PRIVILEGES NewState = new TOKEN_PRIVILEGES
						{
							PrivilegeCount = 1u,
							Luid = lpLuid,
							Attributes = 2u
						};
						AdjustTokenPrivileges(TokenHandle, DisableAllPrivileges: false, ref NewState, 0u, IntPtr.Zero, IntPtr.Zero);
					}
				}
			}
			finally
			{
				CloseHandle(TokenHandle);
			}
		}
		catch
		{
		}
	}

	private static bool TrySetServiceStartPrivileged(string serviceName, int startValue, int? delayedAutoStart = null, bool neutralizeFailureActions = false)
	{
		bool flag = false;
		try
		{
			EnableBackupRestorePrivileges();
			string lpSubKey = "SYSTEM\\CurrentControlSet\\Services\\" + serviceName;
			if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, lpSubKey, 4, 259, out var phkResult) == 0 && phkResult != IntPtr.Zero)
			{
				try
				{
					int lpData = startValue;
					if (RegSetValueExW(phkResult, "Start", 0, 4, ref lpData, 4) == 0)
					{
						flag = true;
					}
					if (delayedAutoStart.HasValue)
					{
						int lpData2 = delayedAutoStart.Value;
						RegSetValueExW(phkResult, "DelayedAutoStart", 0, 4, ref lpData2, 4);
					}
					if (neutralizeFailureActions)
					{
						byte[] array = new byte[44];
						RegSetValueExBytes(phkResult, "FailureActions", 0, 3, array, array.Length);
					}
				}
				finally
				{
					RegCloseKey(phkResult);
				}
			}
		}
		catch
		{
		}
		if (!flag)
		{
			try
			{
				using RegistryKey registryKey = MachineWrite("SYSTEM\\CurrentControlSet\\Services\\" + serviceName);
				if (registryKey != null)
				{
					registryKey.SetValue("Start", startValue, RegistryValueKind.DWord);
					if (delayedAutoStart.HasValue)
					{
						registryKey.SetValue("DelayedAutoStart", delayedAutoStart.Value, RegistryValueKind.DWord);
					}
					flag = true;
				}
			}
			catch
			{
			}
		}
		return flag;
	}

	private static RegistryKey MachineRead(string path)
	{
		using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
		return registryKey.OpenSubKey(path, writable: false);
	}

	private static RegistryKey MachineWrite(string path)
	{
		using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
		return registryKey.CreateSubKey(path, writable: true);
	}

	private static int Number(object value, int fallback = 0)
	{
		try
		{
			return (value == null) ? fallback : Convert.ToInt32(value);
		}
		catch
		{
			return fallback;
		}
	}

	private static string String(object value)
	{
		return value?.ToString() ?? "";
	}

	private static bool Admin()
	{
		using WindowsIdentity ntIdentity = WindowsIdentity.GetCurrent();
		return new WindowsPrincipal(ntIdentity).IsInRole(WindowsBuiltInRole.Administrator);
	}

	private static Dictionary<string, (int Start, string State)> ReadServices()
	{
		Dictionary<string, (int, string)> dictionary = new Dictionary<string, (int, string)>(StringComparer.OrdinalIgnoreCase);
		foreach (string hardService in HardServices)
		{
			dictionary[hardService] = (-1, "Stopped");
		}
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			foreach (string hardService2 in HardServices)
			{
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\" + hardService2, writable: false);
				if (registryKey2 != null)
				{
					dictionary[hardService2] = (Number(registryKey2.GetValue("Start"), -1), dictionary[hardService2].Item2);
				}
			}
		}
		catch
		{
		}
		try
		{
			string text = string.Join(" OR ", HardServices.Select((string n) => "Name='" + n + "'"));
			using ManagementObjectSearcher managementObjectSearcher = Wmi.Searcher("SELECT Name, State FROM Win32_Service WHERE " + text);
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			foreach (ManagementObject item in managementObjectCollection)
			{
				using (item)
				{
					string key = String(item["Name"]);
					string text2 = String(item["State"]);
					if (dictionary.ContainsKey(key) && text2.Length > 0)
					{
						dictionary[key] = (dictionary[key].Item1, text2);
					}
				}
			}
		}
		catch
		{
		}
		return dictionary;
	}

	private static (bool Exists, bool Disabled, bool Known) QueryTaskState(string taskPath)
	{
		try
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo
			{
				FileName = Path.Combine(Environment.SystemDirectory, "schtasks.exe"),
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true,
				StandardOutputEncoding = Encoding.UTF8,
				StandardErrorEncoding = Encoding.UTF8
			};
			processStartInfo.ArgumentList.Add("/Query");
			processStartInfo.ArgumentList.Add("/TN");
			processStartInfo.ArgumentList.Add(taskPath);
			processStartInfo.ArgumentList.Add("/XML");
			using Process process = new Process
			{
				StartInfo = processStartInfo
			};
			if (!process.Start())
			{
				return (Exists: false, Disabled: false, Known: false);
			}
			Stopwatch stopwatch = Stopwatch.StartNew();
			string xml = ProcUtil.Read(process, 6000, out var _);
			if (!process.HasExited || stopwatch.ElapsedMilliseconds >= 6000)
			{
				return (Exists: false, Disabled: false, Known: false);
			}
			if (process.ExitCode != 0)
			{
				return (Exists: false, Disabled: false, Known: true);
			}
			bool? flag = WindowsUpdateAuthority.ParseTaskEnabled(xml);
			if (flag.HasValue)
			{
				return (Exists: true, Disabled: !flag.Value, Known: true);
			}
		}
		catch
		{
		}
		return (Exists: false, Disabled: false, Known: false);
	}

	private static bool IsTaskDisabled(string taskPath)
	{
		return QueryTaskState(taskPath).Disabled;
	}

	public static Snapshot Read()
	{
		if (!OperatingSystem.IsWindows())
		{
			throw new PlatformNotSupportedException("Chỉ dùng trên Windows.");
		}
		Snapshot snapshot = new Snapshot
		{
			IsAdmin = Admin(),
			ServiceState = "Stopped"
		};
		using (RegistryKey registryKey = MachineRead("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion"))
		{
			snapshot.Build = String(registryKey?.GetValue("CurrentBuildNumber", registryKey?.GetValue("CurrentBuild")));
			snapshot.Product = ((Number(snapshot.Build) >= 22000) ? "Windows 11" : "Windows 10");
			snapshot.Edition = String(registryKey?.GetValue("EditionID"));
			snapshot.DisplayVersion = String(registryKey?.GetValue("DisplayVersion"));
			if (snapshot.DisplayVersion.Length == 0 && Number(snapshot.Build) < 19042)
			{
				snapshot.DisplayVersion = String(registryKey?.GetValue("ReleaseId"));
			}
			if (snapshot.DisplayVersion.Length == 0)
			{
				snapshot.DisplayVersion = String(registryKey?.GetValue("ReleaseId"));
			}
		}
		using (RegistryKey registryKey2 = MachineRead("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\WindowsUpdate\\Auto Update\\RebootRequired"))
		{
			snapshot.RebootPending = registryKey2 != null;
		}
		using (RegistryKey registryKey3 = MachineRead("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU"))
		{
			snapshot.AutoPolicyOff = Number(registryKey3?.GetValue("NoAutoUpdate")) == 1;
		}
		Dictionary<string, (int, string)> dictionary = ReadServices();
		snapshot.ServiceDisabled = dictionary["wuauserv"].Item1 == 4;
		snapshot.ServiceState = dictionary["wuauserv"].Item2;
		snapshot.ServiceStopped = !string.Equals(snapshot.ServiceState, "Running", StringComparison.OrdinalIgnoreCase);
		snapshot.UsoDisabled = dictionary["UsoSvc"].Item1 == 4;
		snapshot.UsoState = dictionary["UsoSvc"].Item2;
		snapshot.MedicState = dictionary["WaaSMedicSvc"].Item2;
		snapshot.BitsState = dictionary["BITS"].Item2;
		snapshot.DoState = dictionary["DoSvc"].Item2;
		bool flag = dictionary["WaaSMedicSvc"].Item1 == 4;
		snapshot.BitsDisabled = dictionary["BITS"].Item1 == 4;
		snapshot.DoDisabled = dictionary["DoSvc"].Item1 == 4;
		snapshot.UhssvcDisabled = dictionary["uhssvc"].Item1 == 4 || dictionary["uhssvc"].Item1 == -1;
		using (RegistryKey registryKey4 = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Automatic"))
		{
			snapshot.AutoBackup = Number(registryKey4?.GetValue("Captured")) == 1;
		}
		bool flag2 = false;
		using (RegistryKey registryKey5 = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Hard"))
		{
			snapshot.HardBackup = Number(registryKey5?.GetValue("Captured")) == 1;
			if (snapshot.HardBackup)
			{
				flag2 = true;
				if (registryKey5 != null && registryKey5.GetValue("AllowStore") != null)
				{
					snapshot.AllowStoreSaved = Number(registryKey5.GetValue("AllowStore")) == 1;
				}
			}
		}
		using (RegistryKey registryKey6 = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Soft"))
		{
			snapshot.SoftBackup = Number(registryKey6?.GetValue("Captured")) == 1;
		}
		using (RegistryKey registryKey7 = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Feature"))
		{
			snapshot.FeatureBackup = Number(registryKey7?.GetValue("Captured")) == 1;
		}
		bool flag3 = !string.Equals(snapshot.MedicState, "Running", StringComparison.OrdinalIgnoreCase);
		snapshot.MedicProtectedByOs = (!flag && (flag2 || (snapshot.UsoDisabled && snapshot.AutoPolicyOff)) && snapshot.UsoDisabled && snapshot.AutoPolicyOff) & flag3;
		snapshot.MedicDisabled = flag || snapshot.MedicProtectedByOs;
		using (RegistryKey registryKey8 = MachineRead("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate"))
		{
			snapshot.FeatureProduct = String(registryKey8?.GetValue("ProductVersion"));
			snapshot.FeatureTarget = String(registryKey8?.GetValue("TargetReleaseVersionInfo"));
			snapshot.FeatureLocked = Number(registryKey8?.GetValue("TargetReleaseVersion")) == 1 && snapshot.FeatureTarget.Length > 0 && snapshot.FeatureProduct.Length > 0;
			snapshot.DisableOsUpgrade = Number(registryKey8?.GetValue("DisableOSUpgrade")) == 1;
			snapshot.DoNotConnect = Number(registryKey8?.GetValue("DoNotConnectToWindowsUpdateInternetLocations")) == 1;
			snapshot.StoreBlocked = Number(registryKey8?.GetValue("DisableWindowsUpdateAccess")) == 1;
			snapshot.HardBlocked = WindowsUpdatePolicy.IsHardBlocked(snapshot.AutoPolicyOff, snapshot.DisableOsUpgrade, snapshot.DoNotConnect, snapshot.ServiceDisabled, snapshot.UsoDisabled, snapshot.MedicDisabled);
			snapshot.StoreFriendlyBlocked = WindowsUpdatePolicy.IsStoreFriendlyBlocked(snapshot.AutoPolicyOff, snapshot.DisableOsUpgrade, snapshot.DoNotConnect, snapshot.StoreBlocked, snapshot.ServiceDisabled, snapshot.UsoDisabled, snapshot.MedicDisabled);
			bool flag4 = snapshot.AutoPolicyOff && snapshot.DisableOsUpgrade && snapshot.DoNotConnect;
			snapshot.HardPartial = ((flag4 || snapshot.ServiceDisabled || snapshot.UsoDisabled) | flag) && !snapshot.HardBlocked && !snapshot.StoreFriendlyBlocked;
		}
		using (RegistryKey registryKey9 = MachineRead("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update"))
		{
			string a = String(registryKey9?.GetValue("TargetReleaseVersion"));
			snapshot.FeatureMdmSynced = snapshot.FeatureLocked && string.Equals(a, snapshot.FeatureTarget, StringComparison.OrdinalIgnoreCase);
		}
		using (RegistryKey registryKey10 = MachineRead("SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings"))
		{
			string text = String(registryKey10?.GetValue("PauseQualityUpdatesEndTime"));
			string text2 = String(registryKey10?.GetValue("PauseFeatureUpdatesEndTime"));
			snapshot.SoftPauseEnd = ((text.Length > 0) ? text : text2);
			snapshot.SoftPaused = WindowsUpdatePolicy.IsSoftPaused(snapshot.SoftPauseEnd, snapshot.HardBlocked || snapshot.StoreFriendlyBlocked);
		}
		int num = 0;
		(string, (bool, bool, bool))[] array = (from t in AllUpdateTasks.AsParallel()
			select (Task: t, State: QueryTaskState(t))).ToArray();
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		(string, (bool, bool, bool))[] array2 = array;
		for (int num5 = 0; num5 < array2.Length; num5++)
		{
			(string, (bool, bool, bool)) tuple = array2[num5];
			if (tuple.Item2.Item3)
			{
				num4++;
			}
			if (tuple.Item2.Item1)
			{
				num2++;
			}
			if (tuple.Item2.Item1 && tuple.Item2.Item2 && WindowsUpdateAuthority.CountsAsTaskLockTrace(tuple.Item1, flag2))
			{
				num++;
				if (tuple.Item1.IndexOf("WaaSMedic", StringComparison.OrdinalIgnoreCase) < 0)
				{
					num3++;
				}
			}
		}
		if (num2 == 0 && num4 == array.Length)
		{
			num2 = AllUpdateTasks.Count;
		}
		if (!flag2 && !snapshot.Blocked && !snapshot.HardPartial && !snapshot.SoftPaused && !snapshot.AutoPolicyOff && !snapshot.DisableOsUpgrade && !snapshot.DoNotConnect && !snapshot.StoreBlocked && !snapshot.ServiceDisabled && !snapshot.UsoDisabled && !snapshot.MedicDisabled)
		{
			if (num3 == 0)
			{
				num = 0;
			}
			else
			{
				using RegistryKey registryKey11 = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup");
				if (registryKey11 != null && registryKey11.GetValue("LastForceOpenUtc") != null)
				{
					num = 0;
				}
			}
		}
		snapshot.TasksDisabled = num;
		snapshot.TasksChecked = num2;
		snapshot.GuardEnabled = IsGuardEnabled();
		return snapshot;
	}

	private static void SaveValue(RegistryKey backup, string path, string name)
	{
		using RegistryKey registryKey = MachineRead(path);
		object obj = registryKey?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
		string text = path.Replace("\\", "_");
		backup.SetValue(text + "__" + name + ".Exists", (obj != null) ? 1 : 0, RegistryValueKind.DWord);
		if (obj != null)
		{
			RegistryValueKind valueKind = registryKey.GetValueKind(name);
			if (valueKind != RegistryValueKind.String && valueKind != RegistryValueKind.DWord)
			{
				throw new InvalidOperationException("Kiểu Registry chưa hỗ trợ: " + path + "\\" + name);
			}
			backup.SetValue(text + "__" + name + ".Kind", (int)valueKind, RegistryValueKind.DWord);
			backup.SetValue(text + "__" + name + ".Value", obj, valueKind);
		}
	}

	private static void RestoreValue(RegistryKey backup, string path, string name)
	{
		string text = path.Replace("\\", "_");
		if (Number(backup.GetValue(text + "__" + name + ".Exists")) == 0)
		{
			using (RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
			{
				using RegistryKey registryKey2 = registryKey.OpenSubKey(path, writable: true);
				registryKey2?.DeleteValue(name, throwOnMissingValue: false);
				return;
			}
		}
		RegistryValueKind valueKind = (RegistryValueKind)Number(backup.GetValue(text + "__" + name + ".Kind"));
		object value = backup.GetValue(text + "__" + name + ".Value");
		if (value == null)
		{
			throw new InvalidOperationException("Bản sao Registry không hợp lệ: " + name);
		}
		using RegistryKey registryKey3 = MachineWrite(path);
		registryKey3.SetValue(name, value, valueKind);
	}

	private static void SaveService(RegistryKey backup, string svc)
	{
		using RegistryKey registryKey = MachineRead("SYSTEM\\CurrentControlSet\\Services\\" + svc);
		backup.SetValue("svc_" + svc + ".Exists", (registryKey != null) ? 1 : 0, RegistryValueKind.DWord);
		if (registryKey == null)
		{
			return;
		}
		backup.SetValue("svc_" + svc + ".Start", Number(registryKey.GetValue("Start"), 3), RegistryValueKind.DWord);
		backup.SetValue("svc_" + svc + ".Delayed", Number(registryKey.GetValue("DelayedAutoStart")), RegistryValueKind.DWord);
		try
		{
			if (registryKey.GetValue("FailureActions") is byte[] array && array.Length != 0)
			{
				backup.SetValue("svc_" + svc + ".FailureActions", array, RegistryValueKind.Binary);
			}
		}
		catch
		{
		}
	}

	private static string TaskStateKey(string taskPath)
	{
		return "task_" + taskPath.Replace("\\", "_").Replace(" ", "_");
	}

	private static void SaveTaskState(RegistryKey backup, string taskPath, bool disabled)
	{
		backup.SetValue(TaskStateKey(taskPath), disabled ? 1 : 0, RegistryValueKind.DWord);
	}

	private static bool WasTaskDisabledBefore(RegistryKey backup, string taskPath)
	{
		if (backup != null)
		{
			return Number(backup.GetValue(TaskStateKey(taskPath))) == 1;
		}
		return false;
	}

	private static void Capture(string category, Action<RegistryKey> save)
	{
		using RegistryKey registryKey = MachineWrite("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\" + category);
		if (Number(registryKey.GetValue("Captured")) != 1)
		{
			save(registryKey);
			registryKey.SetValue("Captured", 1, RegistryValueKind.DWord);
		}
	}

	private static void VerifyRestoredBackup(string category)
	{
		using (RegistryKey registryKey = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\" + category))
		{
			if (Number(registryKey?.GetValue("Captured")) != 1)
			{
				return;
			}
			string[] array = new string[7] { "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "SOFTWARE\\Policies\\Microsoft\\Windows\\OSUpgrade", "SOFTWARE\\Policies\\Microsoft\\Windows\\Schedule\\Maintenance", "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsStore", "SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings" };
			foreach (string text in array)
			{
				string prefix = text.Replace("\\", "_") + "__";
				foreach (string item in from n in registryKey.GetValueNames()
					where n.StartsWith(prefix, StringComparison.Ordinal) && n.EndsWith(".Exists", StringComparison.Ordinal)
					select n)
				{
					string text2 = item.Substring(prefix.Length, item.Length - prefix.Length - 7);
					if (KeepDriverExclude() && text2 == "ExcludeWUDriversInQualityUpdate")
					{
						continue;
					}
					using RegistryKey registryKey2 = MachineRead(text);
					object obj = registryKey2?.GetValue(text2, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
					if (Number(registryKey.GetValue(item)) == 0)
					{
						Require(obj == null);
						continue;
					}
					string text3 = item.Substring(0, item.Length - 7);
					object value = registryKey.GetValue(text3 + ".Value");
					Require(value != null && object.Equals(value, obj));
					Require(registryKey2 != null && registryKey2.GetValueKind(text2) == (RegistryValueKind)Number(registryKey.GetValue(text3 + ".Kind")));
				}
			}
			foreach (string hardService in HardServices)
			{
				if (Number(registryKey.GetValue("svc_" + hardService + ".Exists")) != 1)
				{
					continue;
				}
				using RegistryKey registryKey3 = MachineRead("SYSTEM\\CurrentControlSet\\Services\\" + hardService);
				Require(registryKey3 != null && Number(registryKey3.GetValue("Start"), -1) == Number(registryKey.GetValue("svc_" + hardService + ".Start"), -2));
				if (Number(registryKey.GetValue("svc_" + hardService + ".Start"), -2) == 2)
				{
					Require(Number(registryKey3.GetValue("DelayedAutoStart")) == Number(registryKey.GetValue("svc_" + hardService + ".Delayed")));
				}
				if (registryKey.GetValue("svc_" + hardService + ".FailureActions") is byte[] array2)
				{
					Require(registryKey3.GetValue("FailureActions") is byte[] array3 && array2.SequenceEqual(array3));
				}
			}
			foreach (string allUpdateTask in AllUpdateTasks)
			{
				if (registryKey.GetValue(TaskStateKey(allUpdateTask)) != null)
				{
					(bool, bool, bool) tuple = QueryTaskState(allUpdateTask);
					if (!tuple.Item3 || tuple.Item1 || WasTaskDisabledBefore(registryKey, allUpdateTask))
					{
						Require(tuple.Item3 && tuple.Item1 && tuple.Item2 == WasTaskDisabledBefore(registryKey, allUpdateTask));
					}
				}
			}
		}
		static void Require(bool ok)
		{
			if (!ok)
			{
				throw new InvalidOperationException(LanguageManager.IsEnglish ? "Windows Update restore could not be verified; backup retained." : "Không xác nhận được khôi phục Windows Update; đã giữ bản sao.");
			}
		}
	}

	private static void Discard(string category)
	{
		using RegistryKey registryKey = MachineWrite("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup");
		registryKey.DeleteSubKeyTree(category, throwOnMissingSubKey: false);
	}

	private static void RequireAdmin()
	{
		if (!Admin())
		{
			throw new UnauthorizedAccessException("Cần mở CA05 bằng quyền Administrator để thay đổi chính sách Windows Update.");
		}
	}

	private static async Task<string> RunExeAsync(string exe, string[] args, int timeoutSec = 15)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo
		{
			FileName = exe,
			UseShellExecute = false,
			RedirectStandardError = true,
			RedirectStandardOutput = true,
			CreateNoWindow = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8
		};
		foreach (string item in args)
		{
			processStartInfo.ArgumentList.Add(item);
		}
		using Process process = new Process
		{
			StartInfo = processStartInfo
		};
		if (!process.Start())
		{
			throw new InvalidOperationException("Không khởi động được " + exe);
		}
		Task<string> stdout = process.StandardOutput.ReadToEndAsync();
		Task<string> stderr = process.StandardError.ReadToEndAsync();
		using (CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSec)))
		{
			try
			{
				await process.WaitForExitAsync(timeout.Token).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException)
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				throw new TimeoutException("Hết thời gian: " + exe + " " + string.Join(" ", args));
			}
		}
		string text = await stdout.ConfigureAwait(continueOnCapturedContext: false) + " " + await stderr.ConfigureAwait(continueOnCapturedContext: false);
		if (process.ExitCode != 0)
		{
			throw new InvalidOperationException(exe + " thất bại (mã " + process.ExitCode + "): " + text.Trim());
		}
		return text;
	}

	private static Task<string> ScAsync(string service, string action, string start = null)
	{
		List<string> list = new List<string> { action, service };
		if (start != null)
		{
			list.Add("start=");
			list.Add(start);
		}
		return RunExeAsync(Path.Combine(Environment.SystemDirectory, "sc.exe"), list.ToArray());
	}

	private static Task<string> SchtasksAsync(string[] args)
	{
		return RunExeAsync(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args, 20);
	}

	private static string SecureSystemDir()
	{
		string text = Path.Combine(AppPaths.Common, "sys");
		string? directoryName = Path.GetDirectoryName(text);
		Directory.CreateDirectory(directoryName);
		if (!UpdateService.IsTrustedContainer(directoryName))
		{
			throw new UnauthorizedAccessException(LanguageManager.IsEnglish ? "Unsafe SYSTEM script directory." : "Thư mục script SYSTEM không an toàn.");
		}
		DirectoryInfo directoryInfo = new DirectoryInfo(text);
		if (directoryInfo.Exists)
		{
			if ((directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
			{
				throw new UnauthorizedAccessException(LanguageManager.IsEnglish ? "SYSTEM script directory is a link." : "Thư mục script SYSTEM là liên kết.");
			}
			directoryInfo.SetAccessControl(UpdateService.AdminOnlySecurity());
		}
		else
		{
			UpdateService.AdminOnlySecurity().CreateDirectory(text);
		}
		if (!UpdateService.IsTrustedContainer(text))
		{
			throw new UnauthorizedAccessException(LanguageManager.IsEnglish ? "SYSTEM script directory ACL verification failed." : "Không xác nhận được quyền an toàn của thư mục script SYSTEM.");
		}
		return text;
	}

	private static async Task RunAsSystemBatchAsync(IEnumerable<string> commands)
	{
		string tempCmd = Path.Combine(SecureSystemDir(), "qa98_wu_" + Guid.NewGuid().ToString("N") + ".cmd");
		string doneMark = tempCmd + ".done";
		string task = "\\CA05UpdateSysApply_" + Guid.NewGuid().ToString("N").Substring(0, 12);
		try
		{
			_ = 3;
			try
			{
				StringBuilder stringBuilder = new StringBuilder();
				stringBuilder.AppendLine("@echo off");
				foreach (string command in commands)
				{
					stringBuilder.AppendLine(command);
				}
				stringBuilder.AppendLine("echo ok>\"" + doneMark + "\"");
				await File.WriteAllTextAsync(tempCmd, stringBuilder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)).ConfigureAwait(continueOnCapturedContext: false);
				await SchtasksAsync(new string[14]
				{
					"/Create",
					"/TN",
					task,
					"/TR",
					"cmd.exe /c \"" + tempCmd + "\"",
					"/SC",
					"ONCE",
					"/ST",
					"00:00",
					"/RL",
					"HIGHEST",
					"/RU",
					"SYSTEM",
					"/F"
				}).ConfigureAwait(continueOnCapturedContext: false);
				await SchtasksAsync(new string[3] { "/Run", "/TN", task }).ConfigureAwait(continueOnCapturedContext: false);
				Stopwatch sw = Stopwatch.StartNew();
				while (!File.Exists(doneMark) && sw.ElapsedMilliseconds < 90000)
				{
					await Task.Delay(300).ConfigureAwait(continueOnCapturedContext: false);
				}
				if (!File.Exists(doneMark))
				{
					throw new TimeoutException(LanguageManager.IsEnglish ? "SYSTEM commands timed out." : "Lệnh quyền SYSTEM đã hết thời gian chờ.");
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("WindowsUpdate.SystemBatch", ex);
				throw;
			}
		}
		finally
		{
			try
			{
				await SchtasksAsync(new string[4] { "/Delete", "/TN", task, "/F" }).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
			try
			{
				if (File.Exists(tempCmd))
				{
					File.Delete(tempCmd);
				}
			}
			catch
			{
			}
			try
			{
				if (File.Exists(doneMark))
				{
					File.Delete(doneMark);
				}
			}
			catch
			{
			}
		}
	}

	private static void SetDword(string path, string name, int value)
	{
		using RegistryKey registryKey = MachineWrite(path);
		registryKey.SetValue(name, value, RegistryValueKind.DWord);
	}

	private static void SetString(string path, string name, string value)
	{
		using RegistryKey registryKey = MachineWrite(path);
		registryKey.SetValue(name, value, RegistryValueKind.String);
	}

	private static void DeleteValue(string path, string name)
	{
		using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
		using RegistryKey registryKey2 = registryKey.OpenSubKey(path, writable: true);
		registryKey2?.DeleteValue(name, throwOnMissingValue: false);
	}

	public static Task<Snapshot> BlockHardAsync()
	{
		return BlockAsync(allowStore: false);
	}

	public static Task<Snapshot> BlockSoftAsync()
	{
		return BlockAsync(allowStore: true);
	}

	public static async Task<Snapshot> BlockAsync(bool allowStore)
	{
		RequireAdmin();
		EnableBackupRestorePrivileges();
		Stage(34, "Sao lưu cấu hình gốc");
		try
		{
			DeleteValue("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup", "LastForceOpenUtc");
		}
		catch
		{
		}
		if (Read().SoftPaused)
		{
			await UnblockSoftAsync().ConfigureAwait(continueOnCapturedContext: false);
		}
		Capture("Hard", (RegistryKey backup) =>
		{
			foreach (string item in HardServices.Concat(WindowsUpdateAuthority.ExtraServices))
			{
				SaveService(backup, item);
			}
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "NoAutoUpdate");
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "AUOptions");
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "DisableOSUpgrade");
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "DoNotConnectToWindowsUpdateInternetLocations");
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "DisableWindowsUpdateAccess");
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "SetDisableUXWUAccess");
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ExcludeWUDriversInQualityUpdate");
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "SetPolicyDrivenUpdateSourceForFeatureUpdates");
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "SetPolicyDrivenUpdateSourceForQualityUpdates");
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ManagePreviewBuildsPolicyValue");
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\OSUpgrade", "AllowOSUpgrade");
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\Schedule\\Maintenance", "MaintenanceDisabled");
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsStore", "AutoDownload");
			SaveValue(backup, "SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "AllowAutoUpdate");
			SaveValue(backup, "SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "ExcludeWUDriversInQualityUpdate");
			SaveValue(backup, "SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "DisableOSUpgrade");
			SaveValue(backup, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "FlightSettingsMaxPauseDays");
			SaveValue(backup, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseFeatureUpdatesStartTime");
			SaveValue(backup, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseFeatureUpdatesEndTime");
			SaveValue(backup, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseQualityUpdatesStartTime");
			SaveValue(backup, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseQualityUpdatesEndTime");
			SaveValue(backup, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseUpdatesExpiryTime");
			foreach (string allUpdateTask in AllUpdateTasks)
			{
				(bool, bool, bool) tuple = QueryTaskState(allUpdateTask);
				if (!tuple.Item3 || tuple.Item1)
				{
					SaveTaskState(backup, allUpdateTask, tuple.Item3 ? tuple.Item2 : IsTaskDisabled(allUpdateTask));
				}
			}
		});
		Stage(44, "Ghi chính sách khóa (GPO + MDM)");
		SetDword("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "NoAutoUpdate", 1);
		SetDword("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "AUOptions", 1);
		SetDword("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "DisableOSUpgrade", 1);
		SetDword("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1);
		SetDword("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "SetPolicyDrivenUpdateSourceForFeatureUpdates", 1);
		SetDword("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "SetPolicyDrivenUpdateSourceForQualityUpdates", 1);
		SetDword("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ManagePreviewBuildsPolicyValue", 1);
		SetDword("SOFTWARE\\Policies\\Microsoft\\Windows\\OSUpgrade", "AllowOSUpgrade", 0);
		try
		{
			SetDword("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "AllowAutoUpdate", 5);
			SetDword("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "ExcludeWUDriversInQualityUpdate", 1);
			SetDword("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "DisableOSUpgrade", 1);
		}
		catch
		{
		}
		string[] array = new string[5] { "PauseFeatureUpdatesStartTime", "PauseFeatureUpdatesEndTime", "PauseQualityUpdatesStartTime", "PauseQualityUpdatesEndTime", "PauseUpdatesExpiryTime" };
		if (!allowStore)
		{
			SetDword("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "DoNotConnectToWindowsUpdateInternetLocations", 1);
			SetDword("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "DisableWindowsUpdateAccess", 1);
			SetDword("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "SetDisableUXWUAccess", 1);
			SetDword("SOFTWARE\\Policies\\Microsoft\\Windows\\Schedule\\Maintenance", "MaintenanceDisabled", 1);
			SetDword("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsStore", "AutoDownload", 2);
			string[] array2 = array;
			foreach (string name in array2)
			{
				DeleteValue("SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", name);
			}
		}
		else
		{
			using (RegistryKey registryKey = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Hard"))
			{
				if (registryKey != null)
				{
					foreach (string hardOnlyWuValue in WindowsUpdatePolicy.HardOnlyWuValues)
					{
						DeleteValue("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", hardOnlyWuValue);
					}
					DeleteValue("SOFTWARE\\Policies\\Microsoft\\Windows\\Schedule\\Maintenance", "MaintenanceDisabled");
					DeleteValue("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsStore", "AutoDownload");
				}
			}
			string value = WindowsUpdatePolicy.FormatPauseTime(DateTime.UtcNow);
			string value2 = WindowsUpdatePolicy.FormatPauseTime(SoftPauseEnd);
			SetDword("SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "FlightSettingsMaxPauseDays", 36500);
			SetString("SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseFeatureUpdatesStartTime", value);
			SetString("SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseFeatureUpdatesEndTime", value2);
			SetString("SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseQualityUpdatesStartTime", value);
			SetString("SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseQualityUpdatesEndTime", value2);
			SetString("SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseUpdatesExpiryTime", value2);
		}
		IReadOnlyList<string> toDisable = (allowStore ? WindowsUpdatePolicy.StoreFriendlyDisabledServices : HardServices);
		Stage(54, "Khóa dịch vụ cập nhật");
		List<string> sysCommands = new List<string>();
		foreach (string svc in toDisable)
		{
			TrySetServiceStartPrivileged(svc, 4, null, neutralizeFailureActions: true);
			try
			{
				await ScAsync(svc, "config", "disabled").ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
			try
			{
				await ScAsync(svc, "stop").ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
			sysCommands.Add("reg add \"HKLM\\SYSTEM\\CurrentControlSet\\Services\\" + svc + "\" /v Start /t REG_DWORD /d 4 /f >nul 2>&1");
			sysCommands.Add("sc failure " + svc + " reset= 0 actions= \"\" >nul 2>&1");
			sysCommands.Add("sc config " + svc + " start= disabled >nul 2>&1");
			sysCommands.Add("sc stop " + svc + " >nul 2>&1");
		}
		if (allowStore)
		{
			foreach (string svc in WindowsUpdatePolicy.StoreFriendlyKeepServices)
			{
				try
				{
					using RegistryKey k = MachineRead("SYSTEM\\CurrentControlSet\\Services\\" + svc);
					if (k != null && Number(k.GetValue("Start"), 3) == 4)
					{
						TrySetServiceStartPrivileged(svc, 3);
						try
						{
							await ScAsync(svc, "config", "demand").ConfigureAwait(continueOnCapturedContext: false);
						}
						catch
						{
						}
						sysCommands.Add("reg add \"HKLM\\SYSTEM\\CurrentControlSet\\Services\\" + svc + "\" /v Start /t REG_DWORD /d 3 /f >nul 2>&1");
						sysCommands.Add("sc config " + svc + " start= demand >nul 2>&1");
					}
				}
				catch
				{
				}
			}
		}
		Stage(70, "Tắt tác vụ nền của Windows Update");
		foreach (string svc in AllUpdateTasks)
		{
			try
			{
				await SchtasksAsync(new string[4] { "/Change", "/TN", svc, "/Disable" }).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
			sysCommands.Add("schtasks /Change /TN \"" + svc + "\" /Disable >nul 2>&1");
		}
		Stage(80, "Áp lệnh quyền SYSTEM");
		await RunAsSystemBatchAsync(sysCommands).ConfigureAwait(continueOnCapturedContext: false);
		foreach (string item2 in toDisable)
		{
			TrySetServiceStartPrivileged(item2, 4, null, neutralizeFailureActions: true);
		}
		try
		{
			using RegistryKey registryKey2 = MachineWrite("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Hard");
			registryKey2.SetValue("AllowStore", allowStore ? 1 : 0, RegistryValueKind.DWord);
			registryKey2.SetValue("TasksHandled", 1, RegistryValueKind.DWord);
		}
		catch
		{
		}
		Stage(86, "Bật Guard giữ khóa");
		try
		{
			await EnableGuardAsync().ConfigureAwait(continueOnCapturedContext: false);
		}
		catch
		{
		}
		return await Task.Run((Func<Snapshot>)Read).ConfigureAwait(continueOnCapturedContext: false);
	}

	public static async Task<Snapshot> UnblockHardAsync(bool retainBackup = false)
	{
		RequireAdmin();
		EnableBackupRestorePrivileges();
		using (RegistryKey existing = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Hard"))
		{
			if (Number(existing?.GetValue("Captured")) != 1)
			{
				WuOpenPlanner.Action a = WuOpenPlanner.Plan(WuOpenPlanner.Intent.RepairWindowsUpdate, ReadQa98BackupState(), confirmed: true, DetectManagement());
				if (WuOpenPlanner.IsStop(a))
				{
					throw new InvalidOperationException(WuOpenPlanner.StopMessage(a));
				}
				Capture("ExternalHard", (RegistryKey backup) =>
				{
					foreach (string hardService in HardServices)
					{
						SaveService(backup, hardService);
					}
					SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "NoAutoUpdate");
					SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "AUOptions");
					SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "DisableOSUpgrade");
					SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "DoNotConnectToWindowsUpdateInternetLocations");
					SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "DisableWindowsUpdateAccess");
					SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "SetDisableUXWUAccess");
					SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ExcludeWUDriversInQualityUpdate");
					SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsStore", "AutoDownload");
				});
				await ClearHardPoliciesAsync().ConfigureAwait(continueOnCapturedContext: false);
				await RestoreServicesFromBackupAsync("ExternalHard").ConfigureAwait(continueOnCapturedContext: false);
				await EnableAllTasksAsync().ConfigureAwait(continueOnCapturedContext: false);
				try
				{
					using RegistryKey registryKey = MachineWrite("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup");
					registryKey?.SetValue("LastForceOpenUtc", DateTime.UtcNow.Ticks, RegistryValueKind.QWord);
				}
				catch
				{
				}
				return await Task.Run((Func<Snapshot>)Read).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		List<string> sysCommands = new List<string>();
		using (RegistryKey existing = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Hard"))
		{
			if (Number(existing?.GetValue("Captured")) != 1)
			{
				throw new InvalidOperationException("CA05 chưa có bản sao Hard Block. Không tự ghi đè chính sách do tổ chức/phần mềm khác đặt.");
			}
			RestoreValue(existing, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "NoAutoUpdate");
			RestoreValue(existing, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "AUOptions");
			RestoreValue(existing, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "DisableOSUpgrade");
			RestoreValue(existing, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "DoNotConnectToWindowsUpdateInternetLocations");
			RestoreValue(existing, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "DisableWindowsUpdateAccess");
			RestoreValue(existing, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "SetDisableUXWUAccess");
			bool flag = KeepDriverExclude();
			if (!flag)
			{
				RestoreValue(existing, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ExcludeWUDriversInQualityUpdate");
			}
			RestoreValue(existing, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "SetPolicyDrivenUpdateSourceForFeatureUpdates");
			RestoreValue(existing, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "SetPolicyDrivenUpdateSourceForQualityUpdates");
			RestoreValue(existing, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ManagePreviewBuildsPolicyValue");
			RestoreValue(existing, "SOFTWARE\\Policies\\Microsoft\\Windows\\OSUpgrade", "AllowOSUpgrade");
			RestoreValue(existing, "SOFTWARE\\Policies\\Microsoft\\Windows\\Schedule\\Maintenance", "MaintenanceDisabled");
			RestoreValue(existing, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsStore", "AutoDownload");
			try
			{
				RestoreValue(existing, "SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "AllowAutoUpdate");
				if (!flag)
				{
					RestoreValue(existing, "SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "ExcludeWUDriversInQualityUpdate");
				}
				RestoreValue(existing, "SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "DisableOSUpgrade");
				RestoreValue(existing, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "FlightSettingsMaxPauseDays");
			}
			catch
			{
			}
			RestoreValue(existing, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseFeatureUpdatesStartTime");
			RestoreValue(existing, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseFeatureUpdatesEndTime");
			RestoreValue(existing, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseQualityUpdatesStartTime");
			RestoreValue(existing, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseQualityUpdatesEndTime");
			RestoreValue(existing, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseUpdatesExpiryTime");
			foreach (string svc in HardServices.Concat(WindowsUpdateAuthority.ExtraServices))
			{
				if (Number(existing.GetValue("svc_" + svc + ".Exists")) == 0)
				{
					continue;
				}
				int start = Number(existing.GetValue("svc_" + svc + ".Start"), 3);
				int num = Number(existing.GetValue("svc_" + svc + ".Delayed"));
				TrySetServiceStartPrivileged(svc, start, num);
				try
				{
					if (existing.GetValue("svc_" + svc + ".FailureActions") is byte[] array && array.Length != 0 && RegOpenKeyExW(HKEY_LOCAL_MACHINE, "SYSTEM\\CurrentControlSet\\Services\\" + svc, 4, 258, out var phkResult) == 0 && phkResult != IntPtr.Zero)
					{
						try
						{
							RegSetValueExBytes(phkResult, "FailureActions", 0, 3, array, array.Length);
						}
						finally
						{
							RegCloseKey(phkResult);
						}
					}
				}
				catch
				{
				}
				string mode = start switch
				{
					4 => "disabled", 
					3 => "demand", 
					2 => (num == 1) ? "delayed-auto" : "auto", 
					_ => "demand", 
				};
				try
				{
					await ScAsync(svc, "config", mode).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch
				{
				}
				sysCommands.Add($"reg add \"HKLM\\SYSTEM\\CurrentControlSet\\Services\\{svc}\" /v Start /t REG_DWORD /d {start} /f >nul 2>&1");
				sysCommands.Add($"sc config {svc} start= {mode} >nul 2>&1");
			}
			foreach (string svc in AllUpdateTasks)
			{
				if (!WasTaskDisabledBefore(existing, svc))
				{
					try
					{
						await SchtasksAsync(new string[4] { "/Change", "/TN", svc, "/Enable" }).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch
					{
					}
					sysCommands.Add("schtasks /Change /TN \"" + svc + "\" /Enable >nul 2>&1");
				}
			}
		}
		if (sysCommands.Count > 0)
		{
			await RunAsSystemBatchAsync(sysCommands).ConfigureAwait(continueOnCapturedContext: false);
		}
		VerifyRestoredBackup("Hard");
		if (!retainBackup)
		{
			Discard("Hard");
		}
		try
		{
			using RegistryKey registryKey2 = MachineWrite("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup");
			registryKey2?.SetValue("LastForceOpenUtc", DateTime.UtcNow.Ticks, RegistryValueKind.QWord);
		}
		catch
		{
		}
		return await Task.Run((Func<Snapshot>)Read).ConfigureAwait(continueOnCapturedContext: false);
	}

	public static bool HasHardBackup()
	{
		try
		{
			using RegistryKey registryKey = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Hard");
			return registryKey != null && Number(registryKey.GetValue("Captured")) == 1;
		}
		catch
		{
			return false;
		}
	}

	public static bool TryGetHardBackupOriginal(string path, string name, out object value, out RegistryValueKind kind)
	{
		value = null;
		kind = RegistryValueKind.DWord;
		try
		{
			using RegistryKey registryKey = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Hard");
			if (registryKey == null || Number(registryKey.GetValue("Captured")) != 1)
			{
				return false;
			}
			string text = path.Replace("\\", "_") + "__" + name;
			object value2 = registryKey.GetValue(text + ".Exists");
			if (value2 == null)
			{
				return false;
			}
			if (Number(value2) == 1)
			{
				value = registryKey.GetValue(text + ".Value");
				kind = (RegistryValueKind)Number(registryKey.GetValue(text + ".Kind"), 4);
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static bool KeepDriverExclude()
	{
		try
		{
			return DriverBlockService.IsQa98GlobalBlockActive();
		}
		catch
		{
			return false;
		}
	}

	private static async Task ClearHardPoliciesAsync()
	{
		bool flag = KeepDriverExclude();
		(string, string)[] array = new (string, string)[16]
		{
			("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "NoAutoUpdate"),
			("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "AUOptions"),
			("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "DisableOSUpgrade"),
			("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "DoNotConnectToWindowsUpdateInternetLocations"),
			("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "DisableWindowsUpdateAccess"),
			("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "SetDisableUXWUAccess"),
			("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ExcludeWUDriversInQualityUpdate"),
			("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "SetPolicyDrivenUpdateSourceForFeatureUpdates"),
			("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "SetPolicyDrivenUpdateSourceForQualityUpdates"),
			("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ManagePreviewBuildsPolicyValue"),
			("SOFTWARE\\Policies\\Microsoft\\Windows\\OSUpgrade", "AllowOSUpgrade"),
			("SOFTWARE\\Policies\\Microsoft\\Windows\\Schedule\\Maintenance", "MaintenanceDisabled"),
			("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsStore", "AutoDownload"),
			("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "AllowAutoUpdate"),
			("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "ExcludeWUDriversInQualityUpdate"),
			("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "DisableOSUpgrade")
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (path, text) = array[i];
			if (!flag || !(text == "ExcludeWUDriversInQualityUpdate"))
			{
				DeleteValue(path, text);
			}
		}
		string[] array2 = new string[6] { "FlightSettingsMaxPauseDays", "PauseFeatureUpdatesStartTime", "PauseFeatureUpdatesEndTime", "PauseQualityUpdatesStartTime", "PauseQualityUpdatesEndTime", "PauseUpdatesExpiryTime" };
		foreach (string name in array2)
		{
			DeleteValue("SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", name);
		}
		await Task.CompletedTask;
	}

	private static async Task RestoreServicesFromBackupAsync(string category)
	{
		using RegistryKey backup = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\" + category);
		if (backup == null)
		{
			return;
		}
		foreach (string hardService in HardServices)
		{
			if (Number(backup.GetValue("svc_" + hardService + ".Exists")) != 0)
			{
				int num = Number(backup.GetValue("svc_" + hardService + ".Start"), 3);
				if (num == 4)
				{
					num = 3;
				}
				int num2 = Number(backup.GetValue("svc_" + hardService + ".Delayed"));
				TrySetServiceStartPrivileged(hardService, num, num2);
				string start;
				if (num != 2)
				{
					start = "demand";
				}
				else
				{
					start = ((num2 == 1) ? "delayed-auto" : "auto");
				}
				try
				{
					await ScAsync(hardService, "config", start).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch
				{
				}
			}
		}
	}

	private static async Task EnableAllTasksAsync()
	{
		List<string> cmds = new List<string>();
		foreach (string t in AllUpdateTasks)
		{
			try
			{
				await SchtasksAsync(new string[4] { "/Change", "/TN", t, "/Enable" }).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
			cmds.Add("schtasks /Change /TN \"" + t + "\" /Enable >nul 2>&1");
		}
		await RunAsSystemBatchAsync(cmds).ConfigureAwait(continueOnCapturedContext: false);
	}

	public static async Task<Snapshot> UnblockSoftAsync(bool retainBackup = false)
	{
		RequireAdmin();
		using (RegistryKey existing = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Soft"))
		{
			if (Number(existing?.GetValue("Captured")) != 1)
			{
				Capture("ExternalSoft", (RegistryKey backup2) =>
				{
					SaveValue(backup2, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseFeatureUpdatesStartTime");
					SaveValue(backup2, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseFeatureUpdatesEndTime");
					SaveValue(backup2, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseQualityUpdatesStartTime");
					SaveValue(backup2, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseQualityUpdatesEndTime");
					SaveValue(backup2, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseUpdatesExpiryTime");
				});
				string[] array = new string[5] { "PauseFeatureUpdatesStartTime", "PauseFeatureUpdatesEndTime", "PauseQualityUpdatesStartTime", "PauseQualityUpdatesEndTime", "PauseUpdatesExpiryTime" };
				foreach (string name in array)
				{
					DeleteValue("SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", name);
				}
				return await Task.Run((Func<Snapshot>)Read).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		using (RegistryKey backup = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Soft"))
		{
			RestoreValue(backup, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseFeatureUpdatesStartTime");
			RestoreValue(backup, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseFeatureUpdatesEndTime");
			RestoreValue(backup, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseQualityUpdatesStartTime");
			RestoreValue(backup, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseQualityUpdatesEndTime");
			RestoreValue(backup, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "PauseUpdatesExpiryTime");
			RestoreValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsStore", "AutoDownload");
		}
		VerifyRestoredBackup("Soft");
		if (!retainBackup)
		{
			Discard("Soft");
		}
		return await Task.Run((Func<Snapshot>)Read).ConfigureAwait(continueOnCapturedContext: false);
	}

	public static bool IsGuardEnabled()
	{
		try
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo
			{
				FileName = Path.Combine(Environment.SystemDirectory, "schtasks.exe"),
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true
			};
			processStartInfo.ArgumentList.Add("/Query");
			processStartInfo.ArgumentList.Add("/TN");
			processStartInfo.ArgumentList.Add("\\CA05UpdateGuard");
			processStartInfo.ArgumentList.Add("/FO");
			processStartInfo.ArgumentList.Add("LIST");
			using Process process = new Process
			{
				StartInfo = processStartInfo
			};
			if (!process.Start())
			{
				return false;
			}
			string text = ProcUtil.Read(process, 8000, out var _);
			return process.HasExited && process.ExitCode == 0 && text.IndexOf("CA05UpdateGuard", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		catch
		{
			return false;
		}
	}

	private static bool GuardDllAllowed(string path, string depsJson)
	{
		string fileName = Path.GetFileName(path);
		if (depsJson.IndexOf("\"" + fileName + "\"", StringComparison.OrdinalIgnoreCase) >= 0 || depsJson.IndexOf("/" + fileName + "\"", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return true;
		}
		try
		{
			return UpdateSignature.IsTrustedFile(path);
		}
		catch (Exception ex)
		{
			Diag.Silent("WindowsUpdate.GuardDllSig", ex);
			return false;
		}
	}

	private static string PrepareGuardExe(string exe)
	{
		string directoryName = Path.GetDirectoryName(Path.GetFullPath(exe));
		string text = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
		if (string.IsNullOrEmpty(text))
		{
			text = Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetEnvironmentVariable("ProgramFiles") ?? "";
		}
		if (text.Length == 0)
		{
			throw new InvalidOperationException("Không xác định được thư mục Program Files để cài Guard.");
		}
		string text2 = Path.Combine(text, "CA05", "Guard");
		string text3 = Path.Combine(text2, Path.GetFileName(exe));
		if (string.Equals(directoryName.TrimEnd('\\'), Path.GetFullPath(text2).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
		{
			return text3;
		}
		FileInfo fileInfo = new FileInfo(exe);
		string text4 = "";
		try
		{
			text4 = FileVersionInfo.GetVersionInfo(exe).FileVersion ?? "";
		}
		catch
		{
		}
		string text5 = text4 + "|" + fileInfo.Length + "|" + fileInfo.LastWriteTimeUtc.Ticks;
		string path = Path.Combine(text2, "qa98guard.stamp");
		try
		{
			if (File.Exists(text3) && File.Exists(path) && File.ReadAllText(path).Trim() == text5)
			{
				return text3;
			}
		}
		catch
		{
		}
		try
		{
			if (Directory.Exists(text2))
			{
				Directory.Delete(text2, recursive: true);
			}
		}
		catch
		{
		}
		try
		{
			Directory.CreateDirectory(text2);
			try
			{
				File.Delete(path);
			}
			catch
			{
			}
			File.Copy(exe, text3, overwrite: true);
			string depsJson = "";
			try
			{
				depsJson = File.ReadAllText(Path.ChangeExtension(exe, ".deps.json"));
			}
			catch (Exception ex)
			{
				Diag.Silent("WindowsUpdate.GuardDeps", ex);
			}
			string[] files = Directory.GetFiles(directoryName);
			foreach (string text6 in files)
			{
				if (GuardFileExts.Contains(Path.GetExtension(text6), StringComparer.OrdinalIgnoreCase))
				{
					if (string.Equals(Path.GetExtension(text6), ".dll", StringComparison.OrdinalIgnoreCase) && !GuardDllAllowed(text6, depsJson))
					{
						Diag.Log("WindowsUpdate", "Warn", "Guard: bỏ qua tệp .dll lạ (không có trong deps.json, không có chữ ký): " + text6);
					}
					else
					{
						File.Copy(text6, Path.Combine(text2, Path.GetFileName(text6)), overwrite: true);
					}
				}
			}
			files = Directory.GetDirectories(directoryName);
			foreach (string text7 in files)
			{
				string fileName = Path.GetFileName(text7);
				if (GuardExtraDirs.Contains(fileName, StringComparer.OrdinalIgnoreCase) || IsCultureDirName(fileName))
				{
					CopyGuardDir(text7, Path.Combine(text2, fileName));
				}
			}
			File.WriteAllText(path, text5);
		}
		catch (Exception ex2)
		{
			Diag.Silent("WindowsUpdate.GuardCopy", ex2);
			if (!File.Exists(text3))
			{
				throw new InvalidOperationException("Không chép được CA05 vào " + text2 + ": " + ex2.Message, ex2);
			}
		}
		return text3;
	}

	private static bool IsCultureDirName(string name)
	{
		if (string.IsNullOrEmpty(name) || name.Length > 16)
		{
			return false;
		}
		try
		{
			return CultureInfo.GetCultures(CultureTypes.AllCultures).Any((CultureInfo c) => c.Name.Length > 0 && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
		}
		catch
		{
			return false;
		}
	}

	private static void CopyGuardDir(string src, string dst)
	{
		try
		{
			if ((File.GetAttributes(src) & FileAttributes.ReparsePoint) != 0)
			{
				return;
			}
		}
		catch
		{
			return;
		}
		Directory.CreateDirectory(dst);
		string[] files = Directory.GetFiles(src);
		foreach (string text in files)
		{
			File.Copy(text, Path.Combine(dst, Path.GetFileName(text)), overwrite: true);
		}
		files = Directory.GetDirectories(src);
		foreach (string text2 in files)
		{
			CopyGuardDir(text2, Path.Combine(dst, Path.GetFileName(text2)));
		}
	}

	public static async Task EnableGuardAsync()
	{
		RequireAdmin();
		string exe = Process.GetCurrentProcess().MainModule?.FileName ?? "";
		if (exe.Length == 0)
		{
			throw new InvalidOperationException("Không xác định được đường dẫn CA05.exe để tạo Guard.");
		}
		try
		{
			await SchtasksAsync(new string[4] { "/Delete", "/TN", "\\CA05UpdateGuard", "/F" }).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch
		{
		}
		exe = await Task.Run(() => PrepareGuardExe(exe)).ConfigureAwait(continueOnCapturedContext: false);
		string mo = 30.ToString(CultureInfo.InvariantCulture);
		try
		{
			await SchtasksAsync(new string[14]
			{
				"/Create",
				"/TN",
				"\\CA05UpdateGuard",
				"/TR",
				"\"" + exe + "\" --guard-update",
				"/SC",
				"MINUTE",
				"/MO",
				mo,
				"/RL",
				"HIGHEST",
				"/F",
				"/RU",
				"SYSTEM"
			}).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch
		{
			await SchtasksAsync(new string[15]
			{
				"/Create",
				"/TN",
				"\\CA05UpdateGuard",
				"/TR",
				"\"" + exe + "\" --guard-update",
				"/SC",
				"MINUTE",
				"/MO",
				mo,
				"/RL",
				"HIGHEST",
				"/F",
				"/RU",
				"SYSTEM",
				"/NP"
			}).ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	public static async Task DisableGuardAsync()
	{
		RequireAdmin();
		try
		{
			await SchtasksAsync(new string[4] { "/Delete", "/TN", "\\CA05UpdateGuard", "/F" }).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch
		{
		}
	}

	public static async Task<int> GuardReapplyAsync()
	{
		_ = 2;
		try
		{
			if (!Admin())
			{
				return 2;
			}
			using (RegistryKey registryKey = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Hard"))
			{
				if (Number(registryKey?.GetValue("Captured")) != 1)
				{
					return 0;
				}
			}
			try
			{
				await NeutralizeForeignAsync(null, new List<string>()).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
			Snapshot snapshot = await Task.Run((Func<Snapshot>)Read).ConfigureAwait(continueOnCapturedContext: false);
			bool valueOrDefault = snapshot.AllowStoreSaved == true;
			if (valueOrDefault ? snapshot.StoreFriendlyBlocked : snapshot.HardBlocked)
			{
				return 0;
			}
			await BlockAsync(valueOrDefault).ConfigureAwait(continueOnCapturedContext: false);
			return 0;
		}
		catch
		{
			return 1;
		}
	}

	public static Snapshot LockFeatureVersion()
	{
		return LockFeatureVersionWithTarget(null);
	}

	public static Snapshot LockFeatureVersionWithTarget(string customTarget)
	{
		RequireAdmin();
		Snapshot snapshot = Read();
		string text = (string.IsNullOrWhiteSpace(customTarget) ? snapshot.DisplayVersion : customTarget.Trim());
		if (snapshot.DisplayVersion.Length == 0 || snapshot.Build.Length == 0 || snapshot.Product.Length == 0)
		{
			throw new InvalidOperationException("Không đọc được phiên bản Windows hiện tại. Không thể khóa an toàn.");
		}
		if (WindowsUpdatePolicy.IsTargetBelowCurrent(text, snapshot.DisplayVersion))
		{
			throw new InvalidOperationException($"Máy đang chạy {snapshot.DisplayVersion}: không thể chốt về {text} vì Windows không hạ cấp phiên bản. Hãy chọn {snapshot.DisplayVersion} hoặc bản mới hơn.");
		}
		Capture("Feature", (RegistryKey backup) =>
		{
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ProductVersion");
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "TargetReleaseVersion");
			SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "TargetReleaseVersionInfo");
			try
			{
				SaveValue(backup, "SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "ProductVersion");
				SaveValue(backup, "SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "TargetReleaseVersion");
				SaveValue(backup, "SOFTWARE\\Microsoft\\PolicyManager\\default\\Update\\TargetReleaseVersion", "Value");
			}
			catch
			{
			}
		});
		using (RegistryKey registryKey = MachineWrite("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate"))
		{
			registryKey.SetValue("ProductVersion", snapshot.Product, RegistryValueKind.String);
			registryKey.SetValue("TargetReleaseVersion", 1, RegistryValueKind.DWord);
			if (string.IsNullOrWhiteSpace(customTarget))
			{
				registryKey.SetValue("TargetReleaseVersionInfo", snapshot.DisplayVersion, RegistryValueKind.String);
			}
			else
			{
				registryKey.SetValue("TargetReleaseVersionInfo", text, RegistryValueKind.String);
			}
		}
		try
		{
			using (RegistryKey registryKey2 = MachineWrite("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update"))
			{
				registryKey2.SetValue("ProductVersion", snapshot.Product, RegistryValueKind.String);
				registryKey2.SetValue("TargetReleaseVersion", text, RegistryValueKind.String);
			}
			using RegistryKey registryKey3 = MachineWrite("SOFTWARE\\Microsoft\\PolicyManager\\default\\Update\\TargetReleaseVersion");
			registryKey3.SetValue("Value", text, RegistryValueKind.String);
		}
		catch
		{
		}
		return Read();
	}

	public static bool HasQa98FeatureBackup()
	{
		try
		{
			using RegistryKey registryKey = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Feature");
			return Number(registryKey?.GetValue("Captured")) == 1;
		}
		catch
		{
			return false;
		}
	}

	public static Snapshot UnlockFeatureVersion()
	{
		RequireAdmin();
		using (RegistryKey registryKey = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Feature"))
		{
			if (Number(registryKey?.GetValue("Captured")) != 1)
			{
				Capture("ExternalFeature", (RegistryKey backup) =>
				{
					SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ProductVersion");
					SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "TargetReleaseVersion");
					SaveValue(backup, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "TargetReleaseVersionInfo");
					try
					{
						SaveValue(backup, "SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "ProductVersion");
						SaveValue(backup, "SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "TargetReleaseVersion");
						SaveValue(backup, "SOFTWARE\\Microsoft\\PolicyManager\\default\\Update\\TargetReleaseVersion", "Value");
					}
					catch
					{
					}
				});
				using (RegistryKey registryKey2 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
				{
					using (RegistryKey registryKey3 = registryKey2.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", writable: true))
					{
						registryKey3?.DeleteValue("ProductVersion", throwOnMissingValue: false);
						registryKey3?.DeleteValue("TargetReleaseVersion", throwOnMissingValue: false);
						registryKey3?.DeleteValue("TargetReleaseVersionInfo", throwOnMissingValue: false);
					}
					using (RegistryKey registryKey4 = registryKey2.OpenSubKey("SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", writable: true))
					{
						registryKey4?.DeleteValue("ProductVersion", throwOnMissingValue: false);
						registryKey4?.DeleteValue("TargetReleaseVersion", throwOnMissingValue: false);
					}
					using RegistryKey registryKey5 = registryKey2.OpenSubKey("SOFTWARE\\Microsoft\\PolicyManager\\default\\Update\\TargetReleaseVersion", writable: true);
					registryKey5?.DeleteValue("Value", throwOnMissingValue: false);
				}
				return Read();
			}
		}
		using (RegistryKey registryKey6 = MachineRead("SOFTWARE\\HNQA\\LapCheck\\WindowsUpdateBackup\\Feature"))
		{
			if (Number(registryKey6?.GetValue("Captured")) != 1)
			{
				throw new InvalidOperationException("CA05 chưa lưu chính sách gốc. Không tự xóa chính sách do tổ chức hoặc phần mềm khác quản lý.");
			}
			RestoreValue(registryKey6, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ProductVersion");
			RestoreValue(registryKey6, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "TargetReleaseVersion");
			RestoreValue(registryKey6, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "TargetReleaseVersionInfo");
			try
			{
				RestoreValue(registryKey6, "SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "ProductVersion");
				RestoreValue(registryKey6, "SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "TargetReleaseVersion");
				RestoreValue(registryKey6, "SOFTWARE\\Microsoft\\PolicyManager\\default\\Update\\TargetReleaseVersion", "Value");
			}
			catch
			{
			}
		}
		Discard("Feature");
		return Read();
	}

	private static string Lv(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static async Task<FeatureVerifyReport> VerifyFeatureLockDeepAsync(bool runGpUpdate = false)
	{
		Func<string, string, string> L = Lv;
		FeatureVerifyReport rep = new FeatureVerifyReport
		{
			CommandLine = "reg query \"HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\" & reg query \"HKLM\\SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update\""
		};
		StringBuilder sbRaw = new StringBuilder();
		string regExe = Path.Combine(Environment.SystemDirectory, "reg.exe");
		if (runGpUpdate && Admin())
		{
			try
			{
				await RunExeAsync(Path.Combine(Environment.SystemDirectory, "gpupdate.exe"), new string[2] { "/target:computer", "/force" }, 60).ConfigureAwait(continueOnCapturedContext: false);
				sbRaw.AppendLine(L("[gpupdate /target:computer /force] => Đã nạp lại chính sách hệ thống thành công.", "[gpupdate /target:computer /force] => System policy reloaded successfully."));
			}
			catch (Exception ex)
			{
				sbRaw.AppendLine("[gpupdate] => " + ex.Message);
			}
		}
		string gpoOut = "";
		bool gpoQueryOk = false;
		try
		{
			gpoOut = await RunExeAsync(regExe, new string[3] { "query", "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "/reg:64" }, 8).ConfigureAwait(continueOnCapturedContext: false);
			gpoQueryOk = true;
			sbRaw.AppendLine(L("=== KẾT QUẢ LỆNH REG.EXE (NHÁNH GROUP POLICY 64-BIT) ===", "=== REG.EXE OUTPUT (GROUP POLICY 64-BIT BRANCH) ==="));
			sbRaw.AppendLine(gpoOut.Trim());
		}
		catch (Exception ex2)
		{
			sbRaw.AppendLine(L("=== NHÁNH GROUP POLICY ===", "=== GROUP POLICY BRANCH ==="));
			sbRaw.AppendLine(L("Chưa có khóa hoặc lỗi truy vấn: " + ex2.Message, "Key not present or query error: " + ex2.Message));
		}
		string mdmOut = "";
		bool mdmQueryOk = false;
		try
		{
			mdmOut = await RunExeAsync(regExe, new string[3] { "query", "HKLM\\SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "/reg:64" }, 8).ConfigureAwait(continueOnCapturedContext: false);
			mdmQueryOk = true;
			sbRaw.AppendLine();
			sbRaw.AppendLine(L("=== KẾT QUẢ LỆNH REG.EXE (NHÁNH MDM POLICYMANAGER - CHỐNG CHẶN ẢO) ===", "=== REG.EXE OUTPUT (MDM POLICYMANAGER BRANCH - ANTI FAKE BLOCK) ==="));
			sbRaw.AppendLine(mdmOut.Trim());
		}
		catch
		{
			sbRaw.AppendLine();
			sbRaw.AppendLine(L("=== NHÁNH MDM POLICYMANAGER ===", "=== MDM POLICYMANAGER BRANCH ==="));
			sbRaw.AppendLine(L("(Chưa ghi nhánh PolicyManager\\current\\device\\Update)", "(PolicyManager\\current\\device\\Update branch not written)"));
		}
		Snapshot snapshot = Read();
		bool flag = gpoQueryOk && Regex.IsMatch(gpoOut, "TargetReleaseVersion\\s+REG_DWORD\\s+0x1\\b", RegexOptions.IgnoreCase) && gpoOut.IndexOf("TargetReleaseVersionInfo", StringComparison.OrdinalIgnoreCase) >= 0 && gpoOut.IndexOf("ProductVersion", StringComparison.OrdinalIgnoreCase) >= 0;
		rep.Checks.Add((L("1. Truy vấn độc lập bằng reg.exe (Group Policy 64-bit)", "1. Independent query via reg.exe (Group Policy 64-bit)"), flag, flag ? L($"ĐẠT — reg.exe xác nhận TargetReleaseVersion = 0x1, ProductVersion = \"{snapshot.FeatureProduct}\", TargetReleaseVersionInfo = \"{snapshot.FeatureTarget}\".", $"PASS — reg.exe confirms TargetReleaseVersion = 0x1, ProductVersion = \"{snapshot.FeatureProduct}\", TargetReleaseVersionInfo = \"{snapshot.FeatureTarget}\".") : L("CHƯA ĐẠT — Lệnh reg.exe không tìm thấy đủ 3 khóa khóa phiên bản trong HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate.", "FAIL — reg.exe did not find all 3 version-lock values in HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate.")));
		bool flag2 = (snapshot.Edition ?? "").IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 || (snapshot.Edition ?? "").IndexOf("Home", StringComparison.OrdinalIgnoreCase) >= 0;
		bool flag3 = mdmQueryOk && mdmOut.IndexOf("TargetReleaseVersion", StringComparison.OrdinalIgnoreCase) >= 0 && snapshot.FeatureTarget.Length > 0 && mdmOut.IndexOf(snapshot.FeatureTarget, StringComparison.OrdinalIgnoreCase) >= 0;
		List<(string Title, bool Passed, string Detail)> checks = rep.Checks;
		string item = L("2. Cầu nối MDM PolicyManager (Chống chặn ảo trên bản Home / Single Language)", "2. MDM PolicyManager bridge (prevents fake block on Home / Single Language)");
		bool item2 = flag3 || (!flag2 & flag);
		string item3;
		if (flag3)
		{
			item3 = L($"ĐẠT — Đã đồng bộ TargetReleaseVersion = \"{snapshot.FeatureTarget}\" vào PolicyManager\\current\\device\\Update (có hiệu lực trên mọi bản Windows: {snapshot.Edition}).", $"PASS — TargetReleaseVersion = \"{snapshot.FeatureTarget}\" synced to PolicyManager\\current\\device\\Update (effective on every Windows edition: {snapshot.Edition}).");
		}
		else
		{
			item3 = (flag2 ? L("CẢNH BÁO CHẶN ẢO — Máy đang chạy bản " + snapshot.Edition + " (Home/Core). Nếu thiếu khóa MDM PolicyManager, Windows Update có thể bỏ qua Group Policy! Hãy tắt rồi bật lại công tắc Khóa phiên bản để CA05 ghi bổ sung.", "FAKE BLOCK WARNING — This PC runs " + snapshot.Edition + " (Home/Core). Without the MDM PolicyManager key, Windows Update may ignore Group Policy! Turn the Version lock switch off and on again so CA05 writes it.") : L("ĐẠT (Bản " + snapshot.Edition + ") — Phiên bản Pro/Enterprise hỗ trợ trực tiếp Group Policy (bật lại công tắc nếu muốn ghi thêm cầu nối MDM).", "PASS (" + snapshot.Edition + ") — Pro/Enterprise editions support Group Policy directly (toggle the switch again to also write the MDM bridge)."));
		}
		checks.Add((item, item2, item3));
		bool flag4 = snapshot.FeatureLocked && string.Equals(snapshot.FeatureProduct, snapshot.Product, StringComparison.OrdinalIgnoreCase);
		List<(string Title, bool Passed, string Detail)> checks2 = rep.Checks;
		string item4 = L("3. Đối chiếu nhánh hệ điều hành & mã phát hành", "3. OS product & release check");
		bool item5 = flag4;
		string item6;
		if (flag4)
		{
			item6 = L($"ĐẠT — Khớp đúng dòng hệ điều hành đang chạy ({snapshot.Product}, Build {snapshot.Build} -> khóa tại {snapshot.FeatureTarget}).", $"PASS — Matches the running OS ({snapshot.Product}, Build {snapshot.Build} -> locked at {snapshot.FeatureTarget}).");
		}
		else
		{
			item6 = (snapshot.FeatureLocked ? L($"SAI LỆCH — Đang chạy {snapshot.Product} nhưng khóa lại ghi \"{snapshot.FeatureProduct}\" (khóa sẽ bị Windows bỏ qua / chặn ảo!).", $"MISMATCH — Running {snapshot.Product} but the lock says \"{snapshot.FeatureProduct}\" (Windows will ignore the lock / fake block!).") : L("CHƯA ĐẠT — Chưa bật khóa phiên bản.", "FAIL — Version lock is not on."));
		}
		checks2.Add((item4, item5, item6));
		bool featureBackup = snapshot.FeatureBackup;
		List<(string Title, bool Passed, string Detail)> checks3 = rep.Checks;
		string item7 = L("4. Bản sao lưu hoàn tác an toàn của CA05", "4. CA05 safe undo backup");
		bool item8 = featureBackup || !snapshot.FeatureLocked;
		string item9;
		if (featureBackup)
		{
			item9 = L("ĐẠT — CA05 đã lưu trạng thái gốc trong Registry, có thể mở khóa về nguyên trạng bất cứ lúc nào.", "PASS — CA05 saved the original state in the Registry; you can unlock back to it at any time.");
		}
		else
		{
			item9 = (snapshot.FeatureLocked ? L("LƯU Ý — Khóa này được tạo từ trước hoặc bởi công cụ khác (vẫn có hiệu lực, khi tắt CA05 sẽ gỡ 3 khóa này).", "NOTE — This lock was created earlier or by another tool (still effective; turning it off in CA05 removes these 3 values).") : L("TRUNG TÍNH — Đang ở trạng thái mở (chưa khóa).", "NEUTRAL — Currently unlocked."));
		}
		checks3.Add((item7, item8, item9));
		rep.IsRealLocked = (flag && (flag3 || !flag2)) & flag4;
		if (!snapshot.FeatureLocked && !flag)
		{
			rep.SummaryTitle = L("TRẠNG THÁI THỰC TẾ: ĐANG MỞ (CHƯA KHÓA PHIÊN BẢN)", "ACTUAL STATE: UNLOCKED (NO VERSION LOCK)");
			rep.SummaryDetail = L("Lệnh reg.exe xác nhận không có khóa chặn nâng cấp phiên bản trong Registry. Windows có thể nâng lên bản phát hành mới.", "reg.exe confirms there is no version upgrade lock in the Registry. Windows may upgrade to a newer release.");
		}
		else if (rep.IsRealLocked)
		{
			string text = snapshot.FeatureProduct.ToUpperInvariant();
			string text2 = snapshot.FeatureTarget.ToUpperInvariant();
			rep.SummaryTitle = L("✓ ĐÃ XÁC MINH KHÓA THẬT 100% — GIỮ TẠI " + text + " " + text2, "✓ REAL LOCK 100% VERIFIED — PINNED AT " + text + " " + text2);
			rep.SummaryDetail = L("Cả lệnh reg.exe độc lập, nhánh Group Policy 64-bit và cầu nối MDM PolicyManager đều khớp hoàn toàn (không phải chặn ảo).", "The independent reg.exe query, the Group Policy 64-bit branch and the MDM PolicyManager bridge all match (not a fake block).");
		}
		else
		{
			rep.SummaryTitle = L("⚠ CẢNH BÁO: PHÁT HIỆN KHÓA CHƯA ĐẦY ĐỦ / NGUY CƠ CHẶN ẢO!", "⚠ WARNING: INCOMPLETE LOCK / RISK OF FAKE BLOCK!");
			rep.SummaryDetail = L("Một số lớp kiểm tra chưa đạt. Hãy bấm [Khóa bản hiện tại] để CA05 ghi đồng bộ đầy đủ cả GPO lẫn MDM.", "Some checks failed. Click [Lock current version] so CA05 writes both GPO and MDM in full.");
		}
		rep.RawRegOutput = sbRaw.ToString().Trim();
		return rep;
	}
}
