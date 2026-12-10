using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;
using SysInfoWpf.Controls;

namespace SysInfoWpf.Services;

public static class StartupAppsService
{
	public sealed class DeletedStartupBackup
	{
		public DateTime DeletedAt { get; set; }

		public string Hive { get; set; }

		public string SubKey { get; set; }

		public string ValueName { get; set; }

		public string ValueKind { get; set; }

		public string Command { get; set; }

		public string FilePath { get; set; }

		public string BackupCopy { get; set; }

		public string ApprovedKey { get; set; }

		public string ApprovedName { get; set; }

		public byte[] ApprovedData { get; set; }

		public bool WasDisabled => StartupRestoreLogic.IsDisabledData(ApprovedData);
	}

	public enum RestoreOutcome
	{
		Restored,
		RestoredStateLost,
		AlreadyExists,
		Conflict,
		NeedAdmin,
		InRecycleBin,
		Failed
	}

	private const string RunKeyPath = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run";

	private const string WowRunKeyPath = "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run";

	private const string ApprovedRunKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run";

	private const string ApprovedRun32Key = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run32";

	private const string ApprovedFolderKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\StartupFolder";

	private static readonly byte[] EnabledBytes = new byte[12]
	{
		2, 0, 0, 0, 0, 0, 0, 0, 0, 0,
		0, 0
	};

	private static readonly byte[] DisabledBytes = new byte[12]
	{
		3, 0, 0, 0, 0, 0, 0, 0, 0, 0,
		0, 0
	};

	private static readonly Dictionary<string, ImageSource> IconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

	private static readonly string[] KeepList = new string[68]
	{
		"defender", "securityhealth", "windows security", "kaspersky", "eset", "bitdefender", "norton", "mcafee", "avast", "avg",
		"avira", "sophos", "malwarebytes", "trend micro", "webroot", "bkav", "f-secure", "comodo", "crowdstrike", "sentinelone",
		"vpn", "openvpn", "wireguard", "forticlient", "globalprotect", "anyconnect", "cisco secure client", "zscaler", "tailscale", "onedrive",
		"google drive", "googledrivefs", "dropbox", "backup", "acronis", "veeam", "macrium", "bitwarden", "1password", "keepass",
		"keepassxc", "lastpass", "dashlane", "realtek", "intel", "nvidia", "amd", "radeon", "synaptics", "elan",
		"dell", "hp", "hewlett", "lenovo", "unikey", "evkey", "gotiengviet", "gõ tiếng việt", "vietkey", "openkey",
		"wintel", "hotkey", "keyboard", "print", "máy in", "epson", "canon", "brother"
	};

	private static string BackupFilesDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SysInfo", "startup_deleted_files");

	public static string DeletedBackupPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SysInfo", "startup_deleted.json");

	public static List<StartupAppItem> GetAllStartupApps()
	{
		List<StartupAppItem> list = new List<StartupAppItem>();
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		using (RegistryKey rootHive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
		{
			ReadRunKey(rootHive, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run", StartupSource.RegistryUser, list, seen);
		}
		using (RegistryKey rootHive2 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
		{
			ReadRunKey(rootHive2, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run", StartupSource.RegistryMachine, list, seen);
			ReadRunKey(rootHive2, "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run", "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run32", StartupSource.RegistryMachine, list, seen);
		}
		ReadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), StartupSource.StartupFolderUser, list, seen);
		ReadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), StartupSource.StartupFolderMachine, list, seen);
		return (from x in list
			orderby x.IsEnabled descending, x.Impact descending, x.Name
			select x).ToList();
	}

	public static void SetStartupItemEnabled(StartupAppItem item, bool enabled)
	{
		if (item == null)
		{
			throw new ArgumentNullException("item");
		}
		if (string.IsNullOrWhiteSpace(item.ApprovedKeyPath) || string.IsNullOrWhiteSpace(item.ApprovedValueName))
		{
			throw new InvalidOperationException("Mục khởi động này không có thông tin StartupApproved.");
		}
		byte[] value = (enabled ? EnabledBytes : DisabledBytes);
		bool flag = false;
		bool flag2 = IsMachineEntry(item);
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(flag2 ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.CreateSubKey(item.ApprovedKeyPath, writable: true);
			registryKey2?.SetValue(item.ApprovedValueName, value, RegistryValueKind.Binary);
			flag = registryKey2 != null;
		}
		catch
		{
		}
		if (!flag)
		{
			throw new UnauthorizedAccessException("Không ghi được cấu hình khởi động (StartupApproved).");
		}
	}

	public static int OptimizeRecommendedStartupApps(IEnumerable<StartupAppItem> items, out List<StartupAppItem> failed)
	{
		failed = new List<StartupAppItem>();
		if (items == null)
		{
			return 0;
		}
		int num = 0;
		foreach (StartupAppItem item in items)
		{
			if (ShouldOptimize(item))
			{
				try
				{
					SetStartupItemEnabled(item, enabled: false);
					item.IsEnabled = false;
					num++;
				}
				catch
				{
					failed.Add(item);
				}
			}
		}
		return num;
	}

	public static bool ShouldOptimize(StartupAppItem x)
	{
		if (x != null && x.IsEnabled && x.IsRecommendedDisable)
		{
			return !x.IsSystemCritical;
		}
		return false;
	}

	public static bool IsMachineEntry(StartupAppItem x)
	{
		if (x != null)
		{
			if (x.Source != StartupSource.RegistryMachine)
			{
				return x.Source == StartupSource.StartupFolderMachine;
			}
			return true;
		}
		return false;
	}

	public static void AddStartupApp(string name, string exePath, string arguments = "")
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			throw new ArgumentException("Tên ứng dụng không được để trống.");
		}
		if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
		{
			throw new FileNotFoundException("Không tìm thấy tệp thực thi (.exe).", exePath);
		}
		string value = "\"" + exePath.Trim('"') + "\"" + (string.IsNullOrWhiteSpace(arguments) ? "" : (" " + arguments.Trim()));
		using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
		using (RegistryKey registryKey2 = registryKey.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true))
		{
			registryKey2?.SetValue(name.Trim(), value, RegistryValueKind.String);
		}
		using RegistryKey registryKey3 = registryKey.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run", writable: true);
		registryKey3?.SetValue(name.Trim(), EnabledBytes, RegistryValueKind.Binary);
	}

	private static bool IsDisabledData(byte[] d)
	{
		return StartupRestoreLogic.IsDisabledData(d);
	}

	private static bool IsAllowedApprovedKey(string key)
	{
		return StartupRestoreLogic.IsAllowedApprovedKey(key);
	}

	private static bool IsDirectlyInFolder(string path, string folder)
	{
		return StartupRestoreLogic.IsDirectlyInFolder(path, folder);
	}

	private static StartupRestoreLogic.RestoreDecision DecideRestore(string existing, string backup)
	{
		return StartupRestoreLogic.DecideRestore(existing, backup);
	}

	private static StartupRestoreLogic.ApprovedDecision DecideApproved(byte[] data, bool wasDisabled, byte[] existing)
	{
		return StartupRestoreLogic.DecideApproved(data, wasDisabled, existing);
	}

	private static byte[] ReadApprovedData(string sub, string name, bool machine)
	{
		if (string.IsNullOrWhiteSpace(sub) || string.IsNullOrWhiteSpace(name))
		{
			return null;
		}
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey(sub, writable: false);
			return registryKey2?.GetValue(name) as byte[];
		}
		catch
		{
			return null;
		}
	}

	private static bool? PrepareApproved(DeletedStartupBackup b, bool machine)
	{
		if (b.ApprovedData == null || b.ApprovedData.Length == 0)
		{
			return true;
		}
		if (!IsAllowedApprovedKey(b.ApprovedKey) || string.IsNullOrWhiteSpace(b.ApprovedName))
		{
			return false;
		}
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.CreateSubKey(b.ApprovedKey, writable: true);
			if (registryKey2 == null)
			{
				return false;
			}
			switch (DecideApproved(b.ApprovedData, b.WasDisabled, registryKey2.GetValue(b.ApprovedName) as byte[]))
			{
			case StartupRestoreLogic.ApprovedDecision.Conflict:
				return null;
			case StartupRestoreLogic.ApprovedDecision.Write:
				registryKey2.SetValue(b.ApprovedName, b.ApprovedData, RegistryValueKind.Binary);
				break;
			}
			return registryKey2.GetValue(b.ApprovedName) is byte[] d && IsDisabledData(d) == b.WasDisabled;
		}
		catch
		{
			return false;
		}
	}

	private static bool ApprovedStillMatches(DeletedStartupBackup b, bool machine)
	{
		if (b.ApprovedData == null || b.ApprovedData.Length == 0)
		{
			return true;
		}
		byte[] array = ReadApprovedData(b.ApprovedKey, b.ApprovedName, machine);
		if (array != null)
		{
			return IsDisabledData(array) == b.WasDisabled;
		}
		return false;
	}

	private static void AppendDeletedBackup(DeletedStartupBackup b)
	{
		List<DeletedStartupBackup> list = new List<DeletedStartupBackup>();
		if (File.Exists(DeletedBackupPath))
		{
			try
			{
				list = JsonSerializer.Deserialize<List<DeletedStartupBackup>>(File.ReadAllText(DeletedBackupPath, Encoding.UTF8)) ?? list;
			}
			catch
			{
				list = new List<DeletedStartupBackup>();
			}
		}
		list.Insert(0, b);
		Directory.CreateDirectory(Path.GetDirectoryName(DeletedBackupPath));
		File.WriteAllText(DeletedBackupPath, JsonSerializer.Serialize(list, new JsonSerializerOptions
		{
			WriteIndented = true
		}), Encoding.UTF8);
	}

	public static List<DeletedStartupBackup> LoadDeletedBackups()
	{
		try
		{
			if (!File.Exists(DeletedBackupPath))
			{
				return new List<DeletedStartupBackup>();
			}
			return JsonSerializer.Deserialize<List<DeletedStartupBackup>>(File.ReadAllText(DeletedBackupPath, Encoding.UTF8)) ?? new List<DeletedStartupBackup>();
		}
		catch
		{
			return new List<DeletedStartupBackup>();
		}
	}

	public static RestoreOutcome RestoreDeleted(DeletedStartupBackup b)
	{
		if (b == null)
		{
			return RestoreOutcome.Failed;
		}
		bool flag = string.Equals(b.Hive, "HKLM", StringComparison.OrdinalIgnoreCase);
		if (!string.IsNullOrWhiteSpace(b.FilePath))
		{
			if (File.Exists(b.FilePath))
			{
				return RestoreOutcome.AlreadyExists;
			}
			if (string.IsNullOrWhiteSpace(b.BackupCopy) || !File.Exists(b.BackupCopy) || !IsDirectlyInFolder(b.BackupCopy, BackupFilesDir))
			{
				return RestoreOutcome.InRecycleBin;
			}
			string folderPath = Environment.GetFolderPath(flag ? Environment.SpecialFolder.CommonStartup : Environment.SpecialFolder.Startup);
			if (!IsDirectlyInFolder(b.FilePath, folderPath))
			{
				return RestoreOutcome.Failed;
			}
			if (flag && !ElevationService.IsElevated)
			{
				return RestoreOutcome.NeedAdmin;
			}
			bool? flag2 = PrepareApproved(b, flag);
			if (!flag2.HasValue)
			{
				return RestoreOutcome.Conflict;
			}
			if (flag2 == false)
			{
				return RestoreOutcome.Failed;
			}
			try
			{
				File.Copy(b.BackupCopy, b.FilePath, overwrite: false);
				if (ApprovedStillMatches(b, flag))
				{
					return RestoreOutcome.Restored;
				}
				try
				{
					File.Delete(b.FilePath);
				}
				catch (Exception ex)
				{
					Diag.Silent("Startup.RollbackFile", ex);
				}
				return File.Exists(b.FilePath) ? RestoreOutcome.RestoredStateLost : RestoreOutcome.Failed;
			}
			catch (IOException) when (File.Exists(b.FilePath))
			{
				return RestoreOutcome.AlreadyExists;
			}
			catch (Exception ex3)
			{
				Diag.Log("Startup", "Warn", "Khôi phục tệp khởi động lỗi: " + Diag.Reason(ex3), ex3);
				return RestoreOutcome.Failed;
			}
		}
		if (string.IsNullOrWhiteSpace(b.ValueName) || string.IsNullOrWhiteSpace(b.Command))
		{
			return RestoreOutcome.Failed;
		}
		if (flag && !ElevationService.IsElevated)
		{
			return RestoreOutcome.NeedAdmin;
		}
		string subkey = (string.Equals(b.SubKey, "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run", StringComparison.OrdinalIgnoreCase) ? "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run" : "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run");
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(flag ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.CreateSubKey(subkey, writable: true);
			if (registryKey2 == null)
			{
				return RestoreOutcome.Failed;
			}
			switch (DecideRestore((registryKey2.GetValue(b.ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string) ?? ((registryKey2.GetValue(b.ValueName) == null) ? null : ""), b.Command))
			{
			case StartupRestoreLogic.RestoreDecision.Same:
				return RestoreOutcome.AlreadyExists;
			case StartupRestoreLogic.RestoreDecision.Conflict:
				return RestoreOutcome.Conflict;
			default:
			{
				bool? flag3 = PrepareApproved(b, flag);
				if (!flag3.HasValue)
				{
					return RestoreOutcome.Conflict;
				}
				if (flag3 == false)
				{
					return RestoreOutcome.Failed;
				}
				registryKey2.SetValue(b.ValueName, b.Command, (!string.Equals(b.ValueKind, "ExpandString", StringComparison.OrdinalIgnoreCase)) ? RegistryValueKind.String : RegistryValueKind.ExpandString);
				if (registryKey2.GetValue(b.ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string existing && DecideRestore(existing, b.Command) == StartupRestoreLogic.RestoreDecision.Same && ApprovedStillMatches(b, flag))
				{
					return RestoreOutcome.Restored;
				}
				try
				{
					registryKey2.DeleteValue(b.ValueName, throwOnMissingValue: false);
				}
				catch (Exception ex4)
				{
					Diag.Silent("Startup.RollbackRun", ex4);
				}
				return (registryKey2.GetValue(b.ValueName) != null) ? RestoreOutcome.RestoredStateLost : RestoreOutcome.Failed;
			}
			}
		}
		catch (Exception ex5)
		{
			Diag.Log("Startup", "Warn", "Khôi phục mục khởi động '" + b.ValueName + "' lỗi: " + Diag.Reason(ex5), ex5);
			return RestoreOutcome.Failed;
		}
	}

	public static void RemoveDeletedBackups(IEnumerable<DeletedStartupBackup> done)
	{
		try
		{
			HashSet<string> gone = new HashSet<string>(done.Select(Key));
			List<DeletedStartupBackup> list = LoadDeletedBackups();
			foreach (DeletedStartupBackup item in list.Where((DeletedStartupBackup x) => gone.Contains(Key(x)) && IsDirectlyInFolder(x.BackupCopy, BackupFilesDir)))
			{
				try
				{
					File.Delete(item.BackupCopy);
				}
				catch
				{
				}
			}
			list.RemoveAll((DeletedStartupBackup x) => gone.Contains(Key(x)));
			File.WriteAllText(DeletedBackupPath, JsonSerializer.Serialize(list, new JsonSerializerOptions
			{
				WriteIndented = true
			}), Encoding.UTF8);
		}
		catch
		{
		}
		static string Key(DeletedStartupBackup x)
		{
			return x.DeletedAt.Ticks + "\n" + x.Hive + "\n" + x.ValueName + "\n" + x.FilePath + "\n" + x.Command;
		}
	}

	public static bool DeleteStartupEntry(StartupAppItem item)
	{
		if (item == null)
		{
			return false;
		}
		bool flag = IsMachineEntry(item);
		try
		{
			if (!string.IsNullOrWhiteSpace(item.FilePath) && File.Exists(item.FilePath))
			{
				DateTime now = DateTime.Now;
				Directory.CreateDirectory(BackupFilesDir);
				string text = Path.Combine(BackupFilesDir, now.Ticks + "_" + Path.GetFileName(item.FilePath));
				File.Copy(item.FilePath, text, overwrite: false);
				AppendDeletedBackup(new DeletedStartupBackup
				{
					DeletedAt = now,
					FilePath = item.FilePath,
					Command = item.Command,
					BackupCopy = text,
					Hive = (flag ? "HKLM" : "HKCU"),
					ApprovedKey = item.ApprovedKeyPath,
					ApprovedName = item.ApprovedValueName,
					ApprovedData = ReadApprovedData(item.ApprovedKeyPath, item.ApprovedValueName, flag)
				});
				FileSystem.DeleteFile(item.FilePath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
				DeleteApprovedValue(item, flag);
				return !File.Exists(item.FilePath);
			}
			if (!string.IsNullOrWhiteSpace(item.ValueName))
			{
				RegistryHive registryHive = ((item.Source == StartupSource.RegistryMachine) ? RegistryHive.LocalMachine : RegistryHive.CurrentUser);
				string text2 = ((item.RegistryPath ?? "").Contains("WOW6432Node") ? "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run" : "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run");
				using (RegistryKey registryKey = RegistryKey.OpenBaseKey(registryHive, RegistryView.Registry64))
				{
					using RegistryKey registryKey2 = registryKey.OpenSubKey(text2, writable: true);
					if (registryKey2 == null)
					{
						return false;
					}
					if (!(registryKey2.GetValue(item.ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string command))
					{
						return false;
					}
					AppendDeletedBackup(new DeletedStartupBackup
					{
						DeletedAt = DateTime.Now,
						Hive = ((registryHive == RegistryHive.LocalMachine) ? "HKLM" : "HKCU"),
						SubKey = text2,
						ValueName = item.ValueName,
						ValueKind = registryKey2.GetValueKind(item.ValueName).ToString(),
						Command = command,
						ApprovedKey = item.ApprovedKeyPath,
						ApprovedName = item.ApprovedValueName,
						ApprovedData = ReadApprovedData(item.ApprovedKeyPath, item.ApprovedValueName, flag)
					});
					registryKey2.DeleteValue(item.ValueName, throwOnMissingValue: false);
				}
				DeleteApprovedValue(item, flag);
				return true;
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Startup", "Warn", "Xóa mục khởi động '" + item.Name + "' lỗi: " + Diag.Reason(ex), ex);
		}
		return false;
	}

	private static void DeleteApprovedValue(StartupAppItem item, bool machine)
	{
		if (string.IsNullOrWhiteSpace(item.ApprovedKeyPath) || string.IsNullOrWhiteSpace(item.ApprovedValueName))
		{
			return;
		}
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey(item.ApprovedKeyPath, writable: true);
			registryKey2?.DeleteValue(item.ApprovedValueName, throwOnMissingValue: false);
		}
		catch
		{
		}
	}

	public static void OpenFileLocation(StartupAppItem item)
	{
		if (item == null)
		{
			return;
		}
		string text;
		if (!string.IsNullOrWhiteSpace(item.ExePath) && File.Exists(item.ExePath))
		{
			text = item.ExePath;
		}
		else
		{
			text = ((!string.IsNullOrWhiteSpace(item.FilePath) && File.Exists(item.FilePath)) ? item.FilePath : "");
		}
		if (string.IsNullOrWhiteSpace(text))
		{
			return;
		}
		try
		{
			ShellLaunch.SelectInExplorer(text);
		}
		catch
		{
		}
	}

	private static void ReadRunKey(RegistryKey rootHive, string subPath, string approvedSubPath, StartupSource source, List<StartupAppItem> output, HashSet<string> seen)
	{
		try
		{
			using RegistryKey registryKey = rootHive.OpenSubKey(subPath, writable: false);
			if (registryKey == null)
			{
				return;
			}
			string[] valueNames = registryKey.GetValueNames();
			foreach (string text in valueNames)
			{
				try
				{
					string text2 = registryKey.GetValue(text) as string;
					if (string.IsNullOrWhiteSpace(text2) || !seen.Add("run\n" + source.ToString() + "\n" + subPath + "\n" + text + "\n" + text2))
					{
						continue;
					}
					string text3 = ResolveExecutablePath(text2);
					bool flag = !string.IsNullOrEmpty(text3) && File.Exists(text3);
					string publisher = (flag ? TryGetPublisher(text3, out var _) : "");
					string text4 = ((!string.IsNullOrWhiteSpace(text)) ? text : Path.GetFileNameWithoutExtension(text3));
					if (flag)
					{
						try
						{
							FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(text3);
							if (!string.IsNullOrWhiteSpace(versionInfo.FileDescription) && (text4.Length <= 3 || text4.Equals(Path.GetFileNameWithoutExtension(text3), StringComparison.OrdinalIgnoreCase)))
							{
								text4 = versionInfo.FileDescription.Trim();
							}
						}
						catch
						{
						}
					}
					StartupImpact impact = EstimateImpact(text2, text4, publisher, flag, out var isSystemCritical, out var isRecommendedDisable);
					bool isEnabled = IsApproved(approvedSubPath, text, source == StartupSource.RegistryMachine);
					output.Add(new StartupAppItem
					{
						Name = text4,
						Command = text2,
						ExePath = text3,
						ExistsOnDisk = (flag || IsSpecialWindowsCommand(text2)),
						Publisher = publisher,
						Impact = impact,
						IsSystemCritical = isSystemCritical,
						IsRecommendedDisable = isRecommendedDisable,
						IsEnabled = isEnabled,
						Source = source,
						AppIcon = ExtractAppIcon(text3, isSystemCritical),
						ApprovedKeyPath = approvedSubPath,
						ApprovedValueName = text,
						RegistryPath = ((source == StartupSource.RegistryMachine) ? "HKLM\\" : "HKCU\\") + subPath,
						ValueName = text
					});
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
	}

	private static void ReadStartupFolder(string folder, StartupSource source, List<StartupAppItem> output, HashSet<string> seen)
	{
		if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
		{
			return;
		}
		string[] files;
		try
		{
			files = Directory.GetFiles(folder);
		}
		catch
		{
			return;
		}
		string[] array = files;
		foreach (string text in array)
		{
			try
			{
				string a = Path.GetExtension(text) ?? "";
				if (!string.Equals(Path.GetFileName(text), "desktop.ini", StringComparison.OrdinalIgnoreCase) && (string.Equals(a, ".lnk", StringComparison.OrdinalIgnoreCase) || string.Equals(a, ".url", StringComparison.OrdinalIgnoreCase) || string.Equals(a, ".exe", StringComparison.OrdinalIgnoreCase) || string.Equals(a, ".bat", StringComparison.OrdinalIgnoreCase) || string.Equals(a, ".cmd", StringComparison.OrdinalIgnoreCase)) && seen.Add("folder\n" + text))
				{
					string fileName = Path.GetFileName(text);
					string text2 = (string.Equals(a, ".lnk", StringComparison.OrdinalIgnoreCase) ? ResolveShortcutTarget(text) : text);
					if (string.IsNullOrWhiteSpace(text2) || !File.Exists(text2))
					{
						text2 = text;
					}
					bool flag = File.Exists(text2);
					string publisher = (flag ? TryGetPublisher(text2, out var _) : "");
					string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(text);
					StartupImpact impact = EstimateImpact(text2, fileNameWithoutExtension, publisher, flag, out var isSystemCritical, out var isRecommendedDisable);
					bool isEnabled = IsApproved("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\StartupFolder", fileName, source == StartupSource.StartupFolderMachine);
					output.Add(new StartupAppItem
					{
						Name = fileNameWithoutExtension,
						Command = text2,
						ExePath = text2,
						ExistsOnDisk = flag,
						Publisher = publisher,
						Impact = impact,
						IsSystemCritical = isSystemCritical,
						IsRecommendedDisable = isRecommendedDisable,
						IsEnabled = isEnabled,
						Source = source,
						AppIcon = ExtractAppIcon(File.Exists(text2) ? text2 : text, isSystemCritical),
						ApprovedKeyPath = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\StartupFolder",
						ApprovedValueName = fileName,
						FilePath = text
					});
				}
			}
			catch
			{
			}
		}
	}

	private static bool IsApproved(string approvedSubPath, string valueName, bool machine)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey(approvedSubPath, writable: false);
			if (registryKey2?.GetValue(valueName) is byte[] array && array.Length != 0)
			{
				return array[0] != 3 && array[0] != 1;
			}
		}
		catch
		{
		}
		return true;
	}

	private static string TryGetPublisher(string exePath, out string fileDesc)
	{
		fileDesc = "";
		try
		{
			if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
			{
				return "";
			}
			FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(exePath);
			fileDesc = versionInfo.FileDescription ?? "";
			return versionInfo.CompanyName ?? "";
		}
		catch
		{
			return "";
		}
	}

	private static bool IsSpecialWindowsCommand(string cmd)
	{
		string text = (cmd ?? "").ToLowerInvariant();
		if (!text.Contains("rundll32") && !text.Contains("regsvr32") && !text.Contains("cmd.exe"))
		{
			return text.Contains("powershell");
		}
		return true;
	}

	private static string ResolveExecutablePath(string command)
	{
		if (string.IsNullOrWhiteSpace(command))
		{
			return "";
		}
		string text = Environment.ExpandEnvironmentVariables(command.Trim());
		if (text.StartsWith("\"", StringComparison.Ordinal))
		{
			int num = text.IndexOf('"', 1);
			if (num > 0)
			{
				return TryResolveOnPath(text.Substring(1, num - 1).Trim());
			}
		}
		int num2 = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
		if (num2 >= 0)
		{
			return TryResolveOnPath(text.Substring(0, num2 + 4).Trim(new char[2] { '"', ' ' }));
		}
		int num3 = text.IndexOf(' ');
		return TryResolveOnPath(((num3 > 0) ? text.Substring(0, num3) : text).Trim('"'));
	}

	private static string TryResolveOnPath(string fileOrPath)
	{
		if (string.IsNullOrWhiteSpace(fileOrPath))
		{
			return "";
		}
		if (File.Exists(fileOrPath))
		{
			return fileOrPath;
		}
		try
		{
			string text = Path.Combine(Environment.SystemDirectory, fileOrPath);
			if (File.Exists(text))
			{
				return text;
			}
			string text2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), fileOrPath);
			if (File.Exists(text2))
			{
				return text2;
			}
		}
		catch
		{
		}
		return fileOrPath;
	}

	private static string ResolveShortcutTarget(string lnkPath)
	{
		try
		{
			byte[] bytes = File.ReadAllBytes(lnkPath);
			foreach (Match item in Regex.Matches(Encoding.Default.GetString(bytes), "[A-Za-z]:\\\\[^\\x00-\\x1F\"<>|\\?\\*]+\\.exe", RegexOptions.IgnoreCase))
			{
				if (File.Exists(item.Value))
				{
					return item.Value;
				}
			}
			foreach (Match item2 in Regex.Matches(Encoding.Unicode.GetString(bytes), "[A-Za-z]:\\\\[^\\x00-\\x1F\"<>|\\?\\*]+\\.exe", RegexOptions.IgnoreCase))
			{
				if (File.Exists(item2.Value))
				{
					return item2.Value;
				}
			}
		}
		catch
		{
		}
		return lnkPath;
	}

	private static ImageSource ExtractAppIcon(string filePath, bool isSystem)
	{
		try
		{
			if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
			{
				if (IconCache.TryGetValue(filePath, out var value))
				{
					return value;
				}
				using Icon icon = Icon.ExtractAssociatedIcon(filePath);
				if (icon != null)
				{
					using (Bitmap bitmap = icon.ToBitmap())
					{
						using MemoryStream memoryStream = new MemoryStream();
						bitmap.Save(memoryStream, ImageFormat.Png);
						memoryStream.Position = 0L;
						BitmapImage bitmapImage = new BitmapImage();
						bitmapImage.BeginInit();
						bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
						bitmapImage.StreamSource = memoryStream;
						bitmapImage.EndInit();
						bitmapImage.Freeze();
						IconCache[filePath] = bitmapImage;
						return bitmapImage;
					}
				}
			}
		}
		catch
		{
		}
		return Icons.Get(isSystem ? "os" : "startup");
	}

	private static bool ContainsWord(string hay, string word)
	{
		int startIndex = 0;
		while ((startIndex = hay.IndexOf(word, startIndex, StringComparison.Ordinal)) >= 0)
		{
			bool num = startIndex == 0 || !char.IsLetterOrDigit(hay[startIndex - 1]);
			int num2 = startIndex + word.Length;
			bool flag = num2 >= hay.Length || !char.IsLetterOrDigit(hay[num2]);
			if (num & flag)
			{
				return true;
			}
			startIndex = num2;
		}
		return false;
	}

	private static StartupImpact EstimateImpact(string command, string name, string publisher, bool exists, out bool isSystemCritical, out bool isRecommendedDisable)
	{
		string hay = (name + " " + command + " " + publisher).ToLowerInvariant();
		string[] source = new string[20]
		{
			"securityhealth", "windows defender", "windows security", "ctfmon", "realtek", "igfx", "intel", "nvidia", "amd ", "radeon",
			"synaptics", "elan", "dolby", "waves maxxaudio", "nahimic", "bluetooth", "touchpad", "audio", "hkcmd", "persistence"
		};
		isSystemCritical = source.Any((string k) => hay.Contains(k));
		bool flag = new string[37]
		{
			"steam", "spotify", "discord", "adobe", "creative cloud", "autodesk", "itunes", "dropbox", "onedrive", "telegram",
			"zalo", "epic games", "riot", "vanguard", "battle.net", "ubisoft", "ea app", "origin", "skype", "teams",
			"zoom", "slack", "viber", "messenger", "whatsapp", "edge", "chrome", "brave", "coccoc", "opera",
			"utorrent", "bittorrent", "idm", "internet download manager", "overwolf", "cortana", "copilot"
		}.Any((string k) => hay.Contains(k));
		isRecommendedDisable = !isSystemCritical && (flag || !exists);
		if (exists && KeepList.Any((string k) => ContainsWord(hay, k)))
		{
			isRecommendedDisable = false;
		}
		if (!exists)
		{
			return StartupImpact.Low;
		}
		if (flag)
		{
			return StartupImpact.High;
		}
		if (isSystemCritical)
		{
			return StartupImpact.Low;
		}
		return StartupImpact.Medium;
	}
}
