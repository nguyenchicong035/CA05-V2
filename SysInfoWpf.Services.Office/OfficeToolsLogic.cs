using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace SysInfoWpf.Services.Office;

internal static class OfficeToolsLogic
{
	public enum ChannelStep
	{
		Done,
		BadChannel,
		SettingFailed,
		SettingTimedOut,
		UpdateNotStarted
	}

	public readonly record struct ChannelResult(ChannelStep Step, int? ExitCode = null);

	public enum ToolConfirm
	{
		Never,
		IfOfficeOpen,
		Always
	}

	public static readonly IReadOnlyList<string> Channels = new string[5] { "Current", "MonthlyEnterprise", "SemiAnnual", "CurrentPreview", "SemiAnnualPreview" };

	public const string UpdateArgs = "/update user displaylevel=True forceappshutdown=True";

	private static readonly Regex PerpetualRetailId = new Regex("^[A-Za-z]+20(19|21|24)Retail$|^(HomeStudent|HomeBusiness|Professional|Personal)Retail$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public const int ChangeSettingTimeoutMs = 60000;

	public const string C2RConfigKey = "SOFTWARE\\Microsoft\\Office\\ClickToRun\\Configuration";

	public const string UpdatesValue = "UpdatesEnabled";

	public const string UpdatePolicyKey = "SOFTWARE\\Policies\\Microsoft\\office\\16.0\\common\\officeupdate";

	public const string UpdatePolicyValue = "enableautomaticupdates";

	public static readonly IReadOnlyList<string> Languages = new string[15]
	{
		"vi-vn", "en-us", "en-gb", "fr-fr", "de-de", "es-es", "it-it", "pt-br", "ru-ru", "ja-jp",
		"ko-kr", "zh-cn", "zh-tw", "th-th", "id-id"
	};

	public const string IdentityKey = "Software\\Microsoft\\Office\\16.0\\Common\\Identity";

	public static readonly IReadOnlyList<string> TeamsProcs = new string[2] { "ms-teams", "Teams" };

	private static readonly HashSet<string> LockExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		".doc", ".docx", ".docm", ".dot", ".dotx", ".dotm", ".rtf", ".xls", ".xlsx", ".xlsm",
		".xlsb", ".xltx", ".ppt", ".pptx", ".pptm", ".potx", ".vsdx", ".mpp"
	};

	public static readonly IReadOnlyList<string> AddinApps = new string[4] { "Word", "Excel", "PowerPoint", "Outlook" };

	public static readonly IReadOnlyList<string> OutlookSwitches = new string[4] { "/profiles", "/resetnavpane", "/cleanviews", "/safe" };

	public static string ClickToRunDir()
	{
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), "Microsoft Shared", "ClickToRun");
	}

	public static string RepairArgs(string platform, string culture, bool full)
	{
		string value = ((platform == "x86") ? "x86" : "x64");
		string value2 = ((culture != null && Regex.IsMatch(culture, "^[a-z]{2,3}-[a-z]{2,4}$", RegexOptions.IgnoreCase)) ? culture.ToLowerInvariant() : "en-us");
		return $"scenario=Repair platform={value} culture={value2} RepairType={(full ? "FullRepair" : "QuickRepair")} forceappshutdown=True DisplayLevel=True";
	}

	public static string ChangeChannelArgs(string channel)
	{
		foreach (string channel2 in Channels)
		{
			if (string.Equals(channel2, channel, StringComparison.Ordinal))
			{
				return "/changesetting Channel=" + channel2;
			}
		}
		return null;
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static bool CanChangeChannel(InstalledOffice o)
	{
		if (o != null && !(o.Channel ?? "").StartsWith("PerpetualVL", StringComparison.OrdinalIgnoreCase))
		{
			return !o.ProductReleaseIds.Any((string p) => (p ?? "").EndsWith("Volume", StringComparison.OrdinalIgnoreCase) || IsPerpetualRetail(p));
		}
		return false;
	}

	public static bool IsPerpetualRetail(string productReleaseId)
	{
		if (productReleaseId != null)
		{
			return PerpetualRetailId.IsMatch(productReleaseId.Trim());
		}
		return false;
	}

	public static string ChannelBlockedText()
	{
		return L("Office trên máy là bản Volume / LTSC hoặc bản mua một lần (2016 / 2019 / 2021 / 2024): bản này chỉ nhận cập nhật từ kênh riêng của nó, không đổi kênh được.", "The installed Office is a Volume / LTSC or one-time purchase (2016 / 2019 / 2021 / 2024) edition: it only updates from its own channel, so the channel cannot be changed.");
	}

	public static ChannelResult ChangeChannel(string channel, Func<string, bool, int?> run)
	{
		string text = ChangeChannelArgs(channel);
		if (text == null)
		{
			return new ChannelResult(ChannelStep.BadChannel);
		}
		int? num = run(text, arg2: true);
		if (!num.HasValue)
		{
			return new ChannelResult(ChannelStep.SettingTimedOut);
		}
		if (num != 0)
		{
			return new ChannelResult(ChannelStep.SettingFailed, num);
		}
		if (run("/update user displaylevel=True forceappshutdown=True", arg2: false).HasValue)
		{
			return new ChannelResult(ChannelStep.Done, num);
		}
		return new ChannelResult(ChannelStep.UpdateNotStarted, num);
	}

	public static string ChannelText(ChannelResult r, string channel)
	{
		return r.Step switch
		{
			ChannelStep.Done => L("Đã đặt kênh " + channel + ". Office đang tải bản của kênh mới.", "Channel set to " + channel + ". Office is downloading the new channel's build."), 
			ChannelStep.SettingFailed => L($"Không đổi được kênh cập nhật (mã {r.ExitCode}); chưa chạy cập nhật.", $"Could not change the update channel (code {r.ExitCode}); the update was not started."), 
			ChannelStep.SettingTimedOut => L($"Lệnh đổi kênh chưa xong sau {60} giây; chưa chạy cập nhật. Thử lại sau.", $"The channel change did not finish within {60} seconds; the update was not started. Try again later."), 
			ChannelStep.UpdateNotStarted => L("Đã đặt kênh " + channel + " nhưng chưa mở được trình cập nhật Office. Bấm Cập nhật ngay để tải bản của kênh mới.", "Channel set to " + channel + ", but the Office updater could not be opened. Press Update Now to download the new channel's build."), 
			_ => L("Kênh cập nhật không hợp lệ.", "Invalid update channel."), 
		};
	}

	public static int? RunC2RClient(string args, bool wait)
	{
		string text = Path.Combine(ClickToRunDir(), "OfficeC2RClient.exe");
		if (!File.Exists(text))
		{
			throw new FileNotFoundException(text);
		}
		using Process process = Process.Start(new ProcessStartInfo(text, args)
		{
			UseShellExecute = true,
			Verb = "runas"
		});
		if (process == null)
		{
			return null;
		}
		if (!wait)
		{
			return 0;
		}
		return process.WaitForExit(60000) ? new int?(process.ExitCode) : ((int?)null);
	}

	public static bool IsBuild(string v)
	{
		if (v != null)
		{
			return Regex.IsMatch(v.Trim(), "^16\\.0\\.\\d{4,5}\\.\\d{4,6}$");
		}
		return false;
	}

	public static string RollbackArgs(string version)
	{
		if (!IsBuild(version))
		{
			return null;
		}
		return "/update user updatetoversion=" + version.Trim() + " displaylevel=True forceappshutdown=True";
	}

	public static bool UpdatesOn(object value)
	{
		return !string.Equals((value as string)?.Trim(), "False", StringComparison.OrdinalIgnoreCase);
	}

	public static string UpdatesText(bool on)
	{
		if (!on)
		{
			return "False";
		}
		return "True";
	}

	public static bool? PolicyUpdates(object value)
	{
		if (!(value is int num))
		{
			return null;
		}
		return num != 0;
	}

	public static bool IsLanguage(string lang)
	{
		if (lang != null)
		{
			return Languages.Contains(lang.Trim().ToLowerInvariant());
		}
		return false;
	}

	private static bool Has(IReadOnlyList<string> installed, string lang)
	{
		return installed?.Any((string i) => string.Equals(i?.Trim(), lang?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? false;
	}

	public static bool CanAddLanguage(IReadOnlyList<string> installed, string lang)
	{
		if (IsLanguage(lang))
		{
			return !Has(installed, lang);
		}
		return false;
	}

	public static bool CanRemoveLanguage(IReadOnlyList<string> installed, string lang)
	{
		if (IsLanguage(lang) && Has(installed, lang))
		{
			return installed.Count > 1;
		}
		return false;
	}

	public static string ErrorText(Exception ex, bool english)
	{
		string text;
		if (!(ex is OfficeException ex2))
		{
			text = ex?.Message;
			if (text == null)
			{
				return "";
			}
		}
		else
		{
			if (!english)
			{
				return ex2.MessageVi;
			}
			text = ex2.MessageEn;
		}
		return text;
	}

	public static string LanguageConfigXml(string lang, bool add)
	{
		if (!IsLanguage(lang))
		{
			return null;
		}
		XElement xElement = new XElement("Product", new XAttribute("ID", "LanguagePack"), new XElement("Language", new XAttribute("ID", lang.Trim().ToLowerInvariant())));
		XElement xElement2 = (add ? new XElement("Add", new XAttribute("Version", "MatchInstalled"), xElement) : new XElement("Remove", xElement));
		return new XElement("Configuration", xElement2, new XElement("Display", new XAttribute("Level", "Full"))).ToString();
	}

	public static IReadOnlyList<string> ResetKeys(string app)
	{
		return app switch
		{
			"Word" => (IReadOnlyList<string>)new string[2] { "Software\\Microsoft\\Office\\16.0\\Word\\Data", "Software\\Microsoft\\Office\\16.0\\Word\\Options" }, 
			"Excel" => new string[1] { "Software\\Microsoft\\Office\\16.0\\Excel\\Options" }, 
			"PowerPoint" => new string[1] { "Software\\Microsoft\\Office\\16.0\\PowerPoint\\Options" }, 
			_ => Array.Empty<string>(), 
		};
	}

	public static string RegExportArgs(string subKey, string file)
	{
		if ((!new string[3] { "Word", "Excel", "PowerPoint" }.Any((string a) => ResetKeys(a).Contains(subKey)) && !(subKey == "Software\\Microsoft\\Office\\16.0\\Common\\Identity")) || string.IsNullOrWhiteSpace(file) || file.Contains('"'))
		{
			return null;
		}
		return $"export \"HKCU\\{subKey}\" \"{file}\" /y";
	}

	public static ToolConfirm ConfirmFor(string id)
	{
		switch (id)
		{
		case "quick":
		case "full":
			return ToolConfirm.IfOfficeOpen;
		case "cache":
		case "ol-navpane":
		case "reset-word":
		case "autoupd-off":
		case "reset-excel":
		case "normal":
		case "ol-ost":
		case "remove":
		case "reset-ppt":
		case "signout":
		case "ol-views":
			return ToolConfirm.Always;
		default:
			return ToolConfirm.Never;
		}
	}

	public static bool NeedsConfirm(string id, bool officeOpen)
	{
		return ConfirmFor(id) switch
		{
			ToolConfirm.Always => true, 
			ToolConfirm.IfOfficeOpen => officeOpen, 
			_ => false, 
		};
	}

	public static IReadOnlyList<string> IdentityDirs(string localAppData)
	{
		return new string[2]
		{
			Path.Combine(localAppData, "Microsoft", "IdentityCache"),
			Path.Combine(localAppData, "Microsoft", "OneAuth")
		};
	}

	public static IReadOnlyList<string> TeamsCacheDirs(string localAppData, string roamingAppData)
	{
		string[] array = new string[2];
		InlineArray6<string> buffer = default;
		buffer[0] = localAppData;
		buffer[1] = "Packages";
		buffer[2] = "MSTeams_8wekyb3d8bbwe";
		buffer[3] = "LocalCache";
		buffer[4] = "Microsoft";
		buffer[5] = "MSTeams";
		array[0] = Path.Combine(buffer);
		array[1] = Path.Combine(roamingAppData, "Microsoft", "Teams");
		return array;
	}

	public static bool IsLockFile(string name, long size)
	{
		if (name != null && name.StartsWith("~$", StringComparison.Ordinal) && size >= 0 && size <= 4096)
		{
			return LockExts.Contains(Path.GetExtension(name));
		}
		return false;
	}

	public static List<string> FindLockFiles(IEnumerable<string> roots, int maxDepth = 5)
	{
		List<string> found = new List<string>();
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in roots ?? Enumerable.Empty<string>())
		{
			if (!string.IsNullOrWhiteSpace(item) && Directory.Exists(item))
			{
				Walk(new DirectoryInfo(item), 0);
			}
		}
		return found;
		void Walk(DirectoryInfo d, int depth)
		{
			if (depth > maxDepth || !seen.Add(d.FullName))
			{
				return;
			}
			try
			{
				foreach (FileInfo item2 in d.EnumerateFiles("~$*"))
				{
					if (IsLockFile(item2.Name, item2.Length))
					{
						found.Add(item2.FullName);
					}
				}
				foreach (DirectoryInfo item3 in d.EnumerateDirectories())
				{
					if ((item3.Attributes & (FileAttributes.System | FileAttributes.ReparsePoint)) == 0)
					{
						Walk(item3, depth + 1);
					}
				}
			}
			catch (UnauthorizedAccessException)
			{
			}
			catch (IOException)
			{
			}
		}
	}

	public static string OstBackupName(string path, DateTime now)
	{
		return path + ".bak-" + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
	}

	public static IReadOnlyList<string> RecoveryDirs(string localAppData, string roamingAppData)
	{
		return new string[4]
		{
			Path.Combine(localAppData, "Microsoft", "Office", "UnsavedFiles"),
			Path.Combine(roamingAppData, "Microsoft", "Word"),
			Path.Combine(roamingAppData, "Microsoft", "Excel"),
			Path.Combine(roamingAppData, "Microsoft", "PowerPoint")
		};
	}

	public static string AddinRoot(string app)
	{
		return "Software\\Microsoft\\Office\\" + app + "\\Addins";
	}

	public static bool AddinOn(int loadBehavior)
	{
		return (loadBehavior & 1) == 1;
	}

	public static int AddinSet(int loadBehavior, bool on)
	{
		if (!on)
		{
			return loadBehavior & -2;
		}
		return loadBehavior | 1;
	}

	public static bool OutlookMustBeClosed(string act)
	{
		return act != "scanpst";
	}

	public static string OutlookArgs(string sw)
	{
		if (sw == null || !OutlookSwitches.Contains(sw))
		{
			return null;
		}
		return sw;
	}
}
