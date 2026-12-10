using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;

namespace SysInfoWpf.Services;

public static class Diag
{
	private static readonly object L = new object();

	private static readonly List<DiagEntry> Items = new List<DiagEntry>();

	private static readonly HashSet<string> Seen = new HashSet<string>();

	private static readonly List<DiagEntry> SilentItems = new List<DiagEntry>();

	private static readonly HashSet<string> SilentSeen = new HashSet<string>();

	private const int MaxSilentItems = 250;

	public static readonly string LogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SysInfo", "logs", "sysinfo.log");

	private static readonly Dictionary<string, long> WarnLast = new Dictionary<string, long>();

	private const int MaxEvents = 500;

	private const string EventLevel = "Record";

	private static readonly List<DiagEntry> Events = new List<DiagEntry>();

	private static readonly Dictionary<string, DiagEntry> OpenEvents = new Dictionary<string, DiagEntry>();

	public static int Count
	{
		get
		{
			lock (L)
			{
				return Items.Count;
			}
		}
	}

	public static int EventCount
	{
		get
		{
			lock (L)
			{
				return Events.Count;
			}
		}
	}

	public static void Log(string area, string level, string message, Exception ex = null)
	{
		message = SecretRedactor.Scrub(message);
		if (IsProbeNoise(area, level, ex))
		{
			Silent(area + ": " + message, ex);
			return;
		}
		lock (L)
		{
			if (!Seen.Add(area + "|" + level + "|" + message) || Items.Count >= 400)
			{
				return;
			}
			DiagEntry diagEntry = new DiagEntry
			{
				Time = DateTime.Now,
				Area = area,
				Level = level,
				Message = message,
				Detail = ((ex == null) ? "" : SecretRedactor.Scrub(ex.GetType().Name + ": " + ex.Message))
			};
			Items.Add(diagEntry);
			WriteFile(diagEntry);
		}
		if (level == "Error" && ex != null && area != "App")
		{
			CrashReporter.Capture(ex, "Diag:" + area, fatal: false);
		}
	}

	private static bool IsProbeNoise(string area, string level, Exception ex)
	{
		if (level == "Error")
		{
			return false;
		}
		if (ex is ManagementException || ex is COMException)
		{
			return true;
		}
		if (level == "Info" && (area == "Fan" || area == "Battery"))
		{
			return true;
		}
		return false;
	}

	public static void Silent(string what, Exception ex = null)
	{
		try
		{
			what = SecretRedactor.Scrub(what);
			string detail = ((ex == null) ? "" : SecretRedactor.Scrub(ex.GetType().Name + ": " + ex.Message));
			string item = what + "|" + ex?.GetType().Name;
			lock (L)
			{
				if (SilentSeen.Add(item))
				{
					if (SilentItems.Count >= 250)
					{
						SilentItems.RemoveAt(0);
					}
					DiagEntry diagEntry = new DiagEntry
					{
						Time = DateTime.Now,
						Area = "Silent",
						Level = "Trace",
						Message = (what ?? ""),
						Detail = detail
					};
					SilentItems.Add(diagEntry);
					if (ShouldPersistSilentToLog(what, ex))
					{
						WriteFile(diagEntry);
					}
				}
			}
		}
		catch (Exception)
		{
		}
	}

	public static void WarnThrottled(string area, string message, Exception ex = null)
	{
		long tickCount = Environment.TickCount64;
		lock (WarnLast)
		{
			if (WarnLast.TryGetValue(area, out var value) && tickCount - value < 1800000)
			{
				Silent(area + ": " + message, ex);
				return;
			}
			WarnLast[area] = tickCount;
		}
		Log(area, "Warn", message, ex);
	}

	private static bool ShouldPersistSilentToLog(string what, Exception ex)
	{
		if (string.IsNullOrEmpty(what))
		{
			return false;
		}
		if (ex is ManagementException)
		{
			return false;
		}
		if (Environment.GetEnvironmentVariable("SYSINFO_VERBOSE_LOG") == "1")
		{
			return true;
		}
		if (!what.StartsWith("GPU", StringComparison.OrdinalIgnoreCase) && !what.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase) && !what.StartsWith("Nvml", StringComparison.OrdinalIgnoreCase) && !what.StartsWith("NvApi", StringComparison.OrdinalIgnoreCase) && !what.StartsWith("DeviceWatcher", StringComparison.OrdinalIgnoreCase) && !what.StartsWith("Telemetry", StringComparison.OrdinalIgnoreCase) && !what.StartsWith("HwDb", StringComparison.OrdinalIgnoreCase) && !what.StartsWith("Panel", StringComparison.OrdinalIgnoreCase) && !what.StartsWith("BatteryPower", StringComparison.OrdinalIgnoreCase) && !what.StartsWith("MainWindow.OnGpu", StringComparison.OrdinalIgnoreCase) && !what.StartsWith("MainWindow.OnStorage", StringComparison.OrdinalIgnoreCase))
		{
			return what.StartsWith("BitLocker", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static void WriteFile(DiagEntry e)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
			FileInfo fileInfo = new FileInfo(LogPath);
			if (fileInfo.Exists && fileInfo.Length > 1000000)
			{
				File.Move(LogPath, LogPath + ".old", overwrite: true);
			}
			File.AppendAllText(LogPath, $"{e.Time:yyyy-MM-dd HH:mm:ss} [{e.Level}] {e.Area}: {e.Message}" + (string.IsNullOrEmpty(e.Detail) ? "" : (" | " + e.Detail)) + Environment.NewLine);
		}
		catch (Exception)
		{
		}
	}

	public static List<DiagEntry> Snapshot()
	{
		lock (L)
		{
			return new List<DiagEntry>(Items);
		}
	}

	public static void RecordEvent(string key, string area, string message)
	{
		lock (L)
		{
			if (OpenEvents.TryGetValue(key, out var value))
			{
				value.Message = message;
				return;
			}
			if (Events.Count >= 500)
			{
				Events.RemoveAt(0);
			}
			DiagEntry diagEntry = new DiagEntry
			{
				Time = DateTime.Now,
				Area = area,
				Level = "Record",
				Message = message,
				Detail = ""
			};
			Events.Add(diagEntry);
			OpenEvents[key] = diagEntry;
			WriteFile(diagEntry);
		}
	}

	public static void EndEvent(string key)
	{
		lock (L)
		{
			OpenEvents.Remove(key);
		}
	}

	public static List<DiagEntry> EventSnapshot()
	{
		lock (L)
		{
			return (from a in Events
				select new DiagEntry
				{
					Time = a.Time,
					Area = a.Area,
					Level = "Record",
					Message = a.Message,
					Detail = a.Detail
				} into a
				orderby a.Time
				select a).ToList();
		}
	}

	public static string UserReason(Exception ex)
	{
		if (ex != null)
		{
			Log("UI", "Warn", Reason(ex), ex);
		}
		if (ex is ManagementException { ErrorCode: ManagementStatus.AccessDenied })
		{
			return UserErrorText.WmiAccessDenied(LanguageManager.IsEnglish);
		}
		return UserErrorText.Describe(ex, LanguageManager.IsEnglish);
	}

	public static (string Vi, string En) UserReasonBoth(Exception ex)
	{
		if (ex != null)
		{
			Log("UI", "Warn", Reason(ex), ex);
		}
		if (ex is ManagementException { ErrorCode: ManagementStatus.AccessDenied })
		{
			return (Vi: UserErrorText.WmiAccessDenied(en: false), En: UserErrorText.WmiAccessDenied(en: true));
		}
		return (Vi: UserErrorText.Describe(ex, en: false), En: UserErrorText.Describe(ex, en: true));
	}

	public static string Reason(Exception ex)
	{
		if (ex == null)
		{
			return "";
		}
		if (ex is UnauthorizedAccessException)
		{
			return "Access denied (cần chạy bằng quyền Administrator)";
		}
		if (ex is ManagementException { ErrorCode: var errorCode } ex2)
		{
			switch (errorCode)
			{
			case ManagementStatus.AccessDenied:
				return "WMI: Access denied (cần Administrator)";
			case ManagementStatus.NotFound:
			case ManagementStatus.InvalidNamespace:
			case ManagementStatus.InvalidClass:
				return "WMI: máy này không hỗ trợ lớp/namespace này";
			default:
				return "WMI: " + ex2.ErrorCode.ToString() + " - " + ex2.Message;
			}
		}
		if (ex is FileNotFoundException || ex is FileLoadException)
		{
			return "Thiếu/không nạp được thư viện phụ thuộc: " + ex.Message;
		}
		if (ex is BadImageFormatException)
		{
			return "Sai kiến trúc DLL (x86/x64)";
		}
		return ex.Message;
	}
}
