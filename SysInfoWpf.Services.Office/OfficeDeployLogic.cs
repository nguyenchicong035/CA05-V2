using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.Office;

public static class OfficeDeployLogic
{
	public const string OdtDetailsPageUrl = "https://www.microsoft.com/en-us/download/details.aspx?id=49117";

	public const string OfficeCdnProbeUrl = "https://officecdn.microsoft.com/";

	public const string MarkerFileName = "qa98-office-inprogress.marker";

	public const string CacheDirName = "OfficeCache";

	private const long GB = 1073741824L;

	private static readonly Regex OdtLink = new Regex("https://download\\.microsoft\\.com/download/[A-Za-z0-9/\\-]+/officedeploymenttool_(\\d+)-(\\d+)\\.exe", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public const long InstallBytes = 4294967296L;

	public static readonly TimeSpan StaleOdtAge = TimeSpan.FromHours(6);

	public const string BusyTechMarker = "CA05-OFFICE-BUSY";

	private static readonly Regex PidKey = new Regex("PIDKEY\\s*=\\s*\"[^\"]*\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly string[] VirtualNicWords = new string[24]
	{
		"virtual", "hyper-v", "vethernet", "vmware", "virtualbox", "vbox", "tap-", "tap adapter", "wireguard", "vpn",
		"npcap", "loopback", "miniport", "teredo", "isatap", "6to4", "docker", "wsl", "zerotier", "tailscale",
		"openvpn", "fortinet", "cisco anyconnect", "bluetooth"
	};

	public static (string Vi, string En) BusyText => (Vi: "Đang có một lần cài Office hoặc thao tác Office khác chạy trong CA05. Chờ xong rồi thử lại.", En: "Another Office installation or Office operation is running in CA05. Wait until it finishes, then try again.");

	public static bool IsMicrosoftHttps(string url)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result) || result.Scheme != Uri.UriSchemeHttps)
		{
			return false;
		}
		if (!result.IsDefaultPort || !string.IsNullOrEmpty(result.UserInfo))
		{
			return false;
		}
		string text = result.Host.ToLowerInvariant();
		if (!(text == "microsoft.com"))
		{
			return text.EndsWith(".microsoft.com", StringComparison.Ordinal);
		}
		return true;
	}

	public static string FindOdtUrl(string html)
	{
		if (string.IsNullOrEmpty(html))
		{
			return null;
		}
		string input = html.Replace("\\/", "/").Replace("\\u002f", "/").Replace("\\u002F", "/")
			.Replace("&#x2F;", "/")
			.Replace("&#47;", "/");
		string text = null;
		(long, long) other = (-1L, -1L);
		foreach (Match item in OdtLink.Matches(input))
		{
			if (long.TryParse(item.Groups[1].Value, out var result) && long.TryParse(item.Groups[2].Value, out var result2) && !item.Value.Contains("..") && (result, result2).CompareTo(other) > 0)
			{
				other = (result, result2);
				text = item.Value;
			}
		}
		if (text == null || !IsOdtDownloadUrl(text))
		{
			return null;
		}
		return text;
	}

	public static bool IsOdtDownloadUrl(string url)
	{
		if (Uri.TryCreate(url, UriKind.Absolute, out Uri result) && result.Scheme == Uri.UriSchemeHttps && result.IsDefaultPort && string.Equals(result.Host, "download.microsoft.com", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(result.Query))
		{
			return Regex.IsMatch(Path.GetFileName(result.AbsolutePath), "^officedeploymenttool_\\d+-\\d+\\.exe$", RegexOptions.IgnoreCase);
		}
		return false;
	}

	public static bool IsSupportedWindows(Version os)
	{
		if (os != null)
		{
			return os.Major >= 10;
		}
		return false;
	}

	public static long CacheBytes(int languageCount)
	{
		return 4294967296L + (long)Math.Max(0, languageCount - 1) * 1073741824L;
	}

	public static bool TryNormalizeWorkDir(string dir, out string full)
	{
		full = null;
		if (string.IsNullOrWhiteSpace(dir))
		{
			return false;
		}
		string text = dir.Trim();
		if (text.StartsWith("\\\\") || text.StartsWith("//") || text.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
		{
			return false;
		}
		if (!Regex.IsMatch(text, "^[A-Za-z]:[\\\\/]"))
		{
			return false;
		}
		try
		{
			full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(text));
		}
		catch
		{
			full = null;
			return false;
		}
		if (full.Length <= 3)
		{
			full = null;
			return false;
		}
		return true;
	}

	public static bool IsInside(string root, string path)
	{
		try
		{
			string text = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
			string fullPath = Path.GetFullPath(path);
			return fullPath.StartsWith(text, StringComparison.OrdinalIgnoreCase) && fullPath.Length > text.Length;
		}
		catch
		{
			return false;
		}
	}

	public static OfficeErrorCode Preflight(OfficePreflightFacts f, out string vi, out string en)
	{
		(OfficeErrorCode, string, string) tuple = Check(f);
		OfficeErrorCode item = tuple.Item1;
		string item2 = tuple.Item2;
		string item3 = tuple.Item3;
		vi = item2;
		en = item3;
		return item;
	}

	private static (OfficeErrorCode, string, string) R(OfficeErrorCode code, string vi, string en)
	{
		return (code, vi, en);
	}

	private static (OfficeErrorCode, string, string) Check(OfficePreflightFacts f)
	{
		if (!IsSupportedWindows(f.OsVersion))
		{
			return R(OfficeErrorCode.UnsupportedWindows, $"Windows {f.OsVersion} không còn được Microsoft 365 / Office hỗ trợ (cần Windows 10 hoặc 11).", $"Windows {f.OsVersion} is no longer supported by Microsoft 365 / Office (Windows 10 or 11 required).");
		}
		bool flag = !f.DownloadOnly;
		if (flag && !f.IsAdmin)
		{
			return R(OfficeErrorCode.NotAdmin, "Cần quyền Administrator để cài Office.", "Administrator rights are required to install Office.");
		}
		long num = ((f.UsesCache || f.DownloadOnly) ? CacheBytes(f.LanguageCount) : 0);
		long num2 = (flag ? 4294967296L : 0);
		long num3 = (f.SameDrive ? (num + num2) : num);
		if (num > 0)
		{
			long? freeBytesWorkDrive = f.FreeBytesWorkDrive;
			if (freeBytesWorkDrive.HasValue)
			{
				long valueOrDefault = freeBytesWorkDrive.GetValueOrDefault();
				if (valueOrDefault < num3)
				{
					return R(OfficeErrorCode.LowDiskSpace, $"Ổ chứa bộ cài còn {Gb(valueOrDefault)} GB, cần khoảng {Gb(num3)} GB.", $"The installer drive has {Gb(valueOrDefault)} GB free, about {Gb(num3)} GB needed.");
				}
			}
		}
		long? num4 = ((!f.SameDrive) ? f.FreeBytesSystemDrive : (f.FreeBytesWorkDrive ?? f.FreeBytesSystemDrive));
		if (num2 > 0 && (num == 0L || !f.SameDrive) && num4.HasValue)
		{
			long valueOrDefault2 = num4.GetValueOrDefault();
			if (valueOrDefault2 < num2)
			{
				return R(OfficeErrorCode.LowDiskSpace, $"Ổ hệ thống còn {Gb(valueOrDefault2)} GB, Microsoft yêu cầu {Gb(4294967296L)} GB.", $"The system drive has {Gb(valueOrDefault2)} GB free, Microsoft requires {Gb(4294967296L)} GB.");
			}
		}
		if (!f.NetworkUp)
		{
			return R(OfficeErrorCode.NoInternet, "Máy chưa kết nối mạng.", "This PC is not connected to a network.");
		}
		if (!f.MicrosoftReachable)
		{
			return R(OfficeErrorCode.MicrosoftUnreachable, "Không truy cập được máy chủ Microsoft.", "Microsoft servers cannot be reached.");
		}
		InstalledOffice installedOffice = (flag ? f.Existing : null);
		if (installedOffice != null && installedOffice.RunningApps.Count > 0)
		{
			return R(OfficeErrorCode.OfficeAppsRunning, "Đang mở: " + string.Join(", ", installedOffice.RunningApps) + ". Hãy lưu và đóng trước khi cài.", "Running: " + string.Join(", ", installedOffice.RunningApps) + ". Save and close them before installing.");
		}
		if (installedOffice != null && (installedOffice.Kind == OfficeInstallKind.Msi || installedOffice.Kind == OfficeInstallKind.Both))
		{
			return R(OfficeErrorCode.ConflictingOffice, "Máy có Office bản MSI cũ. Hãy tự gỡ trong Cài đặt → Ứng dụng rồi chạy lại.", "An older MSI-based Office is installed. Uninstall it in Settings → Apps, then try again.");
		}
		return (OfficeErrorCode.None, "", "");
	}

	public static bool ArchConflict(InstalledOffice existing, string resolvedArch)
	{
		if (existing == null || (existing.Kind != OfficeInstallKind.ClickToRun && existing.Kind != OfficeInstallKind.Both))
		{
			return false;
		}
		string text;
		if (string.Equals(existing.Platform, "x64", StringComparison.OrdinalIgnoreCase))
		{
			text = "64";
		}
		else
		{
			text = (string.Equals(existing.Platform, "x86", StringComparison.OrdinalIgnoreCase) ? "32" : "");
		}
		if (text.Length > 0 && (resolvedArch == "64" || resolvedArch == "32"))
		{
			return text != resolvedArch;
		}
		return false;
	}

	public static bool IsStaleOdtDir(string dir, DateTime lastWriteUtc, DateTime nowUtc, IEnumerable<string> inUse)
	{
		if (string.IsNullOrWhiteSpace(dir))
		{
			return false;
		}
		if (!Path.GetFileName(Path.TrimEndingDirectorySeparator(dir)).StartsWith("odt-", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		string full;
		try
		{
			full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
		}
		catch
		{
			return false;
		}
		if (inUse != null && inUse.Any((string u) => !string.IsNullOrEmpty(u) && string.Equals(SafeFull(u), full, StringComparison.OrdinalIgnoreCase)))
		{
			return false;
		}
		return nowUtc - lastWriteUtc >= StaleOdtAge;
	}

	public static bool IsBusyRefusal(OfficeRunResult r)
	{
		if (r != null)
		{
			return (r.TechLog ?? "").StartsWith("CA05-OFFICE-BUSY", StringComparison.Ordinal);
		}
		return false;
	}

	private static string SafeFull(string p)
	{
		try
		{
			return Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
		}
		catch
		{
			return p;
		}
	}

	private static string Gb(long bytes)
	{
		return ((double)bytes / 1073741824.0).ToString("0.#", CultureInfo.InvariantCulture);
	}

	public static OfficeErrorCode MapExitCode(int code, bool configurePhase, out bool reboot)
	{
		reboot = code == 3010 || code == 1641;
		switch (code)
		{
		case 0:
		case 1641:
		case 3010:
			return OfficeErrorCode.None;
		case 1223:
			return OfficeErrorCode.Cancelled;
		case -2147024784:
		case 112:
			return OfficeErrorCode.LowDiskSpace;
		case -2147024891:
		case 5:
			return OfficeErrorCode.BlockedBySecuritySoftware;
		default:
			if (!configurePhase)
			{
				return OfficeErrorCode.DownloadInterrupted;
			}
			return OfficeErrorCode.InstallFailedAfterDownload;
		}
	}

	public static OfficeErrorCode DirectConfigureError(OfficeErrorCode mapped, bool networkUp, bool microsoftReachable)
	{
		if (mapped == OfficeErrorCode.InstallFailedAfterDownload)
		{
			if (!(networkUp & microsoftReachable))
			{
				return OfficeErrorCode.DownloadInterrupted;
			}
			return OfficeErrorCode.OdtFailed;
		}
		return mapped;
	}

	public static string AppExe(OfficeApp app)
	{
		return app switch
		{
			OfficeApp.Word => "WINWORD.EXE", 
			OfficeApp.Excel => "EXCEL.EXE", 
			OfficeApp.PowerPoint => "POWERPNT.EXE", 
			OfficeApp.Outlook => "OUTLOOK.EXE", 
			OfficeApp.OneNote => "ONENOTE.EXE", 
			OfficeApp.Access => "MSACCESS.EXE", 
			OfficeApp.Publisher => "MSPUB.EXE", 
			_ => null, 
		};
	}

	public static IReadOnlyList<OfficeApp> MissingApps(IReadOnlyList<OfficeApp> wanted, Func<string, bool> exePresent)
	{
		return (wanted ?? Array.Empty<OfficeApp>()).Distinct().Where((OfficeApp a) =>
		{
			string text = AppExe(a);
			return text != null && !exePresent(text);
		}).ToList();
	}

	public static bool AppsVerified(InstalledOffice after, string productId, IReadOnlyList<OfficeApp> missing)
	{
		if (after != null && (after.Kind == OfficeInstallKind.ClickToRun || after.Kind == OfficeInstallKind.Both) && after.ProductReleaseIds.Any((string p) => OfficeDetectLogic.SameProduct(p, productId)))
		{
			return missing.Count == 0;
		}
		return false;
	}

	public static string ScrubLog(string line)
	{
		return SecretRedactor.Scrub(PidKey.Replace(line ?? "", "PIDKEY=\"(hidden)\""));
	}

	public static double? Speed(long prevBytes, long nowBytes, double seconds)
	{
		if (!(seconds > 0.2) || nowBytes < prevBytes)
		{
			return null;
		}
		return (double)(nowBytes - prevBytes) / seconds;
	}

	public static bool CountsForDownload(bool up, NetworkInterfaceType type, string name, string description)
	{
		if (!up)
		{
			return false;
		}
		bool flag;
		switch (type)
		{
		case NetworkInterfaceType.Ethernet:
		case NetworkInterfaceType.Ethernet3Megabit:
		case NetworkInterfaceType.FastEthernetT:
		case NetworkInterfaceType.FastEthernetFx:
		case NetworkInterfaceType.Wireless80211:
		case NetworkInterfaceType.GigabitEthernet:
		case NetworkInterfaceType.Wwanpp:
		case NetworkInterfaceType.Wwanpp2:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			return false;
		}
		string s = (name + " " + description).ToLowerInvariant();
		return !VirtualNicWords.Any((string w) => s.Contains(w));
	}
}
