using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using SysInfoWpf.Services.AutoUpdate;
using SysInfoWpf.Services.Phien5;
using Windows.Networking.Connectivity;

namespace SysInfoWpf.Services;

internal static class AutoUpdateService
{
	public sealed class TaskStatus
	{
		public bool Registered;

		public string Xml = "";

		public DateTime? LastRun;

		public DateTime? NextRun;

		public int? LastResult;

		public bool Enabled;

		public bool QueryFailed;
	}

	public static string StorePath => AutoUpdateStore.DefaultPath;

	private static string Schtasks => Path.Combine(Environment.SystemDirectory, "schtasks.exe");

	private static string WingetExe => WingetLocator.Find();

	private static (string Vi, string En) Bi(string vi, string en)
	{
		return (Vi: vi, En: en);
	}

	private static (bool Ok, string Vi, string En) R(bool ok, (string Vi, string En) t)
	{
		return (Ok: ok, Vi: t.Vi, En: t.En);
	}

	public static AutoUpdateStore LoadStore()
	{
		return AutoUpdateStore.Load(StorePath);
	}

	public static (bool Ok, AutoUpdateStore Store) TryUpdate(Action<AutoUpdateStore> change)
	{
		return AutoUpdateStore.Update(StorePath, change, "Local\\CA05.HNQA.AutoUpdateStore", TimeSpan.FromSeconds(5L));
	}

	public static AutoUpdateStore Update(Action<AutoUpdateStore> change)
	{
		return TryUpdate(change).Store;
	}

	public static TaskStatus QueryTask()
	{
		TaskStatus taskStatus = new TaskStatus();
		object obj = null;
		dynamic val = null;
		object obj2 = null;
		try
		{
			Type typeFromProgID = Type.GetTypeFromProgID("Schedule.Service");
			if (typeFromProgID == null)
			{
				return taskStatus;
			}
			obj = Activator.CreateInstance(typeFromProgID);
			dynamic val2 = obj;
			val2.Connect();
			val = val2.GetFolder("\\");
			obj2 = val.GetTask("CA05 Auto Update");
			dynamic val3 = obj2;
			taskStatus.Registered = true;
			taskStatus.Xml = ((string)val3.Xml) ?? "";
			taskStatus.Enabled = (bool)val3.Enabled;
			DateTime value = val3.LastRunTime;
			DateTime value2 = val3.NextRunTime;
			int value3 = val3.LastTaskResult;
			if (value.Year >= 2000)
			{
				taskStatus.LastRun = value;
				taskStatus.LastResult = value3;
			}
			if (value2.Year >= 2000)
			{
				taskStatus.NextRun = value2;
			}
		}
		catch (Exception ex) when (AutoUpdateSession.IsTaskNotFound(ex.HResult))
		{
			taskStatus.Registered = false;
		}
		catch (Exception ex2)
		{
			taskStatus.Registered = false;
			taskStatus.QueryFailed = true;
			Diag.Log("AutoUpdate", "Warn", "doc task loi 0x" + ex2.HResult.ToString("X8"), ex2);
		}
		finally
		{
			object[] array = new object[3] { obj2, val, obj };
			foreach (object obj3 in array)
			{
				if (obj3 != null && Marshal.IsComObject(obj3))
				{
					try
					{
						Marshal.FinalReleaseComObject(obj3);
					}
					catch
					{
					}
				}
			}
		}
		return taskStatus;
	}

	public static (bool Ok, string Vi, string En) Register(AutoUpdateSettings s)
	{
		if (!ElevationService.IsElevated)
		{
			return R(ok: false, Bi("Cần mở CA05 bằng quyền Admin để bật tự cập nhật nền.", "Run CA05 as administrator to turn on background updates."));
		}
		string text = Environment.ProcessPath ?? "";
		if (!ExeInTrustedFolder(text))
		{
			return R(ok: false, Bi("CA05 đang chạy từ thư mục mà tài khoản thường sửa được (VD bản Portable trong Downloads) - không đăng ký tác vụ quyền cao nhất. Hãy cài CA05 vào Program Files rồi bật lại.", "CA05 is running from a folder that standard users can change (for example a Portable copy in Downloads) - the highest-privilege task was not registered. Install CA05 to Program Files and turn it on again."));
		}
		try
		{
			string name = WindowsIdentity.GetCurrent().Name;
			string xml = AutoUpdateTaskXml.Build(text, name, s.DailyMinutes, s.AllowOnBattery, DateTime.Today);
			ProcResult procResult = SecureTaskXmlFile.Use("autoupdate-task-", xml, (string file) => AppCenterService.Runner.Run(Schtasks, new string[6] { "/Create", "/TN", "CA05 Auto Update", "/XML", file, "/F" }, 30000));
			Diag.Log("AutoUpdate", procResult.Ok ? "Info" : "Warn", "schtasks /Create exit " + procResult.ExitCode + " " + (procResult.Out + procResult.Err).Trim());
			return procResult.Ok ? R(ok: true, Bi("Đã đăng ký tác vụ tự cập nhật.", "The update task is registered.")) : R(ok: false, Bi($"Không đăng ký được tác vụ (mã {procResult.ExitCode}).", $"Could not register the task (code {procResult.ExitCode})."));
		}
		catch (Exception ex)
		{
			Diag.Log("AutoUpdate", "Warn", "dang ky task", ex);
			return R(ok: false, Bi("Không đăng ký được tác vụ (chi tiết trong nhật ký chẩn đoán).", "Could not register the task (details in the diagnostic log)."));
		}
	}

	internal static bool ExeInTrustedFolder(string exe)
	{
		if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
		{
			return UpdateService.IsTrustedContainer(Path.GetDirectoryName(exe));
		}
		return false;
	}

	public static bool Unregister()
	{
		TaskStatus taskStatus = QueryTask();
		if (!taskStatus.Registered && !taskStatus.QueryFailed)
		{
			return true;
		}
		ProcResult procResult = AppCenterService.Runner.Run(Schtasks, new string[4] { "/Delete", "/TN", "CA05 Auto Update", "/F" }, 30000);
		Diag.Log("AutoUpdate", procResult.Ok ? "Info" : "Warn", "schtasks /Delete exit " + procResult.ExitCode);
		return procResult.Ok;
	}

	public static void EnsureRegisteredIfEnabled()
	{
		try
		{
			AutoUpdateSettings settings = LoadStore().Settings;
			TaskStatus taskStatus = QueryTask();
			if (taskStatus.QueryFailed)
			{
				Diag.Log("AutoUpdate", "Warn", "khong doc duoc task => khong dang ky / go lai");
				return;
			}
			if (!settings.Enabled)
			{
				if (taskStatus.Registered && ElevationService.IsElevated)
				{
					Unregister();
				}
				return;
			}
			AutoUpdateTaskXml.TaskInfo taskInfo = AutoUpdateTaskXml.Parse(taskStatus.Xml);
			if (taskStatus.Registered && taskInfo != null && File.Exists(taskInfo.Command) && !ExeInTrustedFolder(taskInfo.Command) && ElevationService.IsElevated)
			{
				Diag.Log("AutoUpdate", "Warn", "task tro vao exe o thu muc khong an toan => go");
				Unregister();
				taskInfo = null;
			}
			if (!AutoUpdateTaskXml.Matches(taskInfo, Environment.ProcessPath ?? "", settings.DailyMinutes, settings.AllowOnBattery))
			{
				if (!ElevationService.IsElevated)
				{
					Diag.Log("AutoUpdate", "Warn", "task thieu / sai nhung chua co quyen Admin => chua dang ky lai");
					return;
				}
				(bool, string, string) tuple = Register(settings);
				Diag.Log("AutoUpdate", "Info", (taskStatus.Registered ? "dang ky lai task (sai cau hinh)" : "dang ky lai task (bi xoa)") + " ok=" + tuple.Item1);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AutoUpdate.Ensure", ex);
		}
	}

	public static bool SystemProtectionOn()
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using (RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Windows NT\\SystemRestore", writable: false))
			{
				if (registryKey2?.GetValue("DisableSR") is int num && num == 1)
				{
					return false;
				}
			}
			string sys = (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\');
			using RegistryKey registryKey3 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\SPP\\Clients", writable: false);
			if (registryKey3?.GetValue("{09F7EDC5-294E-4180-AF6A-FB0E6A0E9513}") is string[] source)
			{
				return source.Any((string v) => v.IndexOf("(" + sys.Replace(":", "%3A") + ")", StringComparison.OrdinalIgnoreCase) >= 0);
			}
			return false;
		}
		catch (Exception ex)
		{
			Diag.Silent("AutoUpdate.SystemProtection", ex);
			return false;
		}
	}

	public static List<RestorePointInfo> ListRestorePoints()
	{
		List<RestorePointInfo> list = new List<RestorePointInfo>();
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("root\\default", "SELECT SequenceNumber, CreationTime, Description FROM SystemRestore");
			foreach (ManagementObject item in managementObjectSearcher.Get())
			{
				using (item)
				{
					RestorePointInfo restorePointInfo = new RestorePointInfo
					{
						Sequence = Convert.ToInt64(item["SequenceNumber"]),
						Description = ((item["Description"] as string) ?? "")
					};
					if (item["CreationTime"] is string { Length: >0 } text)
					{
						restorePointInfo.CreatedUtc = ManagementDateTimeConverter.ToDateTime(text).ToUniversalTime();
					}
					list.Add(restorePointInfo);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AutoUpdate.ListRestorePoints", ex);
		}
		return list;
	}

	public static bool CreateRestorePoint(string description)
	{
		try
		{
			using ManagementClass managementClass = new ManagementClass(new ManagementScope("\\\\.\\root\\default"), new ManagementPath("SystemRestore"), null);
			using ManagementBaseObject managementBaseObject = managementClass.GetMethodParameters("CreateRestorePoint");
			managementBaseObject["Description"] = description;
			managementBaseObject["RestorePointType"] = 0u;
			managementBaseObject["EventType"] = 100u;
			using ManagementBaseObject managementBaseObject2 = managementClass.InvokeMethod("CreateRestorePoint", managementBaseObject, null);
			uint num = Convert.ToUInt32(managementBaseObject2?["ReturnValue"] ?? ((object)1u));
			Diag.Log("AutoUpdate", (num == 0) ? "Info" : "Warn", "CreateRestorePoint tra " + num);
			return num == 0;
		}
		catch (Exception ex)
		{
			Diag.Log("AutoUpdate", "Warn", "CreateRestorePoint", ex);
			return false;
		}
	}

	public static (List<WingetPin> Pins, bool Ok) PinList()
	{
		ProcResult procResult = AppCenterService.Runner.Run(WingetExe, AutoUpdatePolicy.PinListArgs(), 60000);
		return (Pins: AutoUpdatePolicy.ParsePinList(procResult.Out), Ok: procResult.Started && !procResult.TimedOut);
	}

	public static (bool Ok, bool KeptExternal) SyncPin(string wingetId, AppPolicy desired)
	{
		if (!WingetLogic.IsSafeId(wingetId))
		{
			return (Ok: false, KeptExternal: false);
		}
		(List<WingetPin> Pins, bool Ok) tuple = PinList();
		var (pins, _) = tuple;
		if (!tuple.Ok)
		{
			return (Ok: false, KeptExternal: false);
		}
		PinKind pinKind = (AutoUpdatePolicy.IndexPins(pins).TryGetValue(wingetId, out var value) ? value.Kind : PinKind.None);
		bool ownedByQa = LoadStore().OwnedPins.TryGetValue(wingetId, out var value2) && value2 == pinKind;
		List<PinStep> list = AutoUpdatePolicy.PinPlan(desired, pinKind, ownedByQa);
		if (list.Contains(PinStep.KeepExternal))
		{
			return (Ok: true, KeptExternal: true);
		}
		bool all = true;
		foreach (PinStep item in list)
		{
			string[] array = item switch
			{
				PinStep.Remove => AutoUpdatePolicy.PinRemoveArgs(wingetId), 
				PinStep.AddBlocking => AutoUpdatePolicy.PinAddArgs(wingetId, blocking: true), 
				PinStep.AddPinning => AutoUpdatePolicy.PinAddArgs(wingetId, blocking: false), 
				_ => null, 
			};
			if (array != null)
			{
				ProcResult procResult = AppCenterService.Runner.Run(WingetExe, array, 60000);
				Diag.Log("AutoUpdate", procResult.Ok ? "Info" : "Warn", "winget pin " + item.ToString() + " " + wingetId + " exit " + procResult.ExitCode);
				all &= procResult.Ok;
				if (!procResult.Ok)
				{
					break;
				}
			}
		}
		PinKind now = AutoUpdatePolicy.PinFor(desired);
		Update((AutoUpdateStore s) =>
		{
			if (all && now != PinKind.None)
			{
				s.OwnedPins[wingetId] = now;
			}
			else if (all)
			{
				s.OwnedPins.Remove(wingetId);
			}
		});
		return (Ok: all, KeptExternal: false);
	}

	public static (bool OnBattery, int? Percent) ReadBattery()
	{
		try
		{
			PowerStatus powerStatus = SystemInformation.PowerStatus;
			if (powerStatus.BatteryChargeStatus.HasFlag(BatteryChargeStatus.NoSystemBattery))
			{
				return (OnBattery: false, Percent: null);
			}
			float batteryLifePercent = powerStatus.BatteryLifePercent;
			int? item = ((batteryLifePercent >= 0f && batteryLifePercent <= 1f) ? new int?((int)Math.Round(powerStatus.BatteryLifePercent * 100f)) : ((int?)null));
			return (OnBattery: powerStatus.PowerLineStatus == PowerLineStatus.Offline, Percent: item);
		}
		catch (Exception ex)
		{
			Diag.Silent("AutoUpdate.Battery", ex);
			return (OnBattery: false, Percent: null);
		}
	}

	public static bool IsMetered()
	{
		try
		{
			ConnectionProfile internetConnectionProfile = NetworkInformation.GetInternetConnectionProfile();
			if (internetConnectionProfile == null)
			{
				return false;
			}
			ConnectionCost connectionCost = internetConnectionProfile.GetConnectionCost();
			NetworkCostType networkCostType = connectionCost.NetworkCostType;
			bool flag = (uint)(networkCostType - 2) <= 1u;
			return flag || connectionCost.Roaming || connectionCost.OverDataLimit;
		}
		catch (Exception ex)
		{
			Diag.Silent("AutoUpdate.Metered", ex);
			return false;
		}
	}

	public static List<string> RunningProcessPaths()
	{
		List<string> list = new List<string>();
		Process[] processes = Process.GetProcesses();
		foreach (Process process in processes)
		{
			using (process)
			{
				try
				{
					string text = process.MainModule?.FileName;
					if (!string.IsNullOrEmpty(text))
					{
						list.Add(text);
					}
				}
				catch
				{
				}
			}
		}
		return list;
	}

	public static List<string> InstallDirs(string displayName, string publisher)
	{
		List<string> list = new List<string>();
		if (string.IsNullOrWhiteSpace(displayName))
		{
			return list;
		}
		(RegistryHive, RegistryView)[] array = new (RegistryHive, RegistryView)[3]
		{
			(RegistryHive.LocalMachine, RegistryView.Registry64),
			(RegistryHive.LocalMachine, RegistryView.Registry32),
			(RegistryHive.CurrentUser, RegistryView.Registry64)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (hKey, view) = array[i];
			try
			{
				using RegistryKey registryKey = RegistryKey.OpenBaseKey(hKey, view);
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", writable: false);
				if (registryKey2 == null)
				{
					continue;
				}
				string[] subKeyNames = registryKey2.GetSubKeyNames();
				foreach (string name in subKeyNames)
				{
					try
					{
						using RegistryKey registryKey3 = registryKey2.OpenSubKey(name, writable: false);
						if (!((registryKey3?.GetValue("DisplayName") as string) ?? "").StartsWith(displayName.Trim(), StringComparison.OrdinalIgnoreCase) || (!string.IsNullOrWhiteSpace(publisher) && ((registryKey3.GetValue("Publisher") as string) ?? "").IndexOf(publisher, StringComparison.OrdinalIgnoreCase) < 0))
						{
							continue;
						}
						if (registryKey3.GetValue("InstallLocation") is string text && text.Trim().Length > 0)
						{
							list.Add(text.Trim().Trim('"'));
						}
						if (!(registryKey3.GetValue("DisplayIcon") is string text2) || text2.Trim().Length <= 0)
						{
							continue;
						}
						string text3 = text2.Trim().Trim('"');
						int num = text3.LastIndexOf(',');
						if (num > 2)
						{
							text3 = text3.Substring(0, num).Trim('"');
						}
						try
						{
							string directoryName = Path.GetDirectoryName(text3);
							if (!string.IsNullOrEmpty(directoryName))
							{
								list.Add(directoryName);
							}
						}
						catch
						{
						}
					}
					catch
					{
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("AutoUpdate.InstallDirs", ex);
			}
		}
		return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static void ShowToast(string title, string body)
	{
		Thread thread = new Thread(() =>
		{
			try
			{
				Icon icon = null;
				try
				{
					icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? "");
				}
				catch
				{
				}
				using NotifyIcon notifyIcon = new NotifyIcon
				{
					Icon = (icon ?? SystemIcons.Information),
					Text = "CA05",
					Visible = true
				};
				notifyIcon.ShowBalloonTip(10000, title, body, ToolTipIcon.Info);
				DateTime dateTime = DateTime.UtcNow.AddSeconds(8.0);
				while (DateTime.UtcNow < dateTime)
				{
					Application.DoEvents();
					Thread.Sleep(100);
				}
				notifyIcon.Visible = false;
				icon?.Dispose();
			}
			catch (Exception ex)
			{
				Diag.Silent("AutoUpdate.Toast", ex);
			}
		});
		thread.IsBackground = false;
		thread.Name = "CA05.AutoUpdate.Toast";
		thread.SetApartmentState(ApartmentState.STA);
		thread.Start();
		thread.Join(TimeSpan.FromSeconds(15L));
	}
}
