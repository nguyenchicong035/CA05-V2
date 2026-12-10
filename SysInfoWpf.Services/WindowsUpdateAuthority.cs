using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace SysInfoWpf.Services;

internal static class WindowsUpdateAuthority
{
	public enum Plan
	{
		Healthy,
		NeedAdmin,
		ReapplyBlock,
		FinishBlock,
		ForceOpen
	}

	public sealed class Advice
	{
		public Plan Plan { get; set; }

		public bool AllowStore { get; set; }

		public string Title { get; set; }

		public string Detail { get; set; }

		public string ActionLabel { get; set; }

		public bool NeedsAction
		{
			get
			{
				if (Plan != Plan.Healthy)
				{
					return Plan != Plan.NeedAdmin;
				}
				return false;
			}
		}
	}

	private static readonly string[] LongKeys = new string[12]
	{
		"stopupdates", "greatis", "windowsupdateblocker", "wumgr", "sordum", "updatesdisabler", "winupdatesdisabler", "oosu10", "shutup10", "updateblocker",
		"su10guard", "stopupdates10"
	};

	private static readonly string[] SafeKeys = new string[6] { "microsoft", "qa98", "hnqa", "lapcheck", "windows defender", "windowsdefender" };

	private static readonly string[] ShortExact = new string[5] { "wub", "wubx64", "wubexe", "wubx64exe", "wubx86" };

	public static readonly IReadOnlyList<string> ExtraServices = new string[1] { "PushToInstall" };

	public static readonly IReadOnlyList<string> DefaultDisabledTasks = new string[1] { "\\Microsoft\\Windows\\WaaSMedic\\PerformRemediation" };

	public const int DefaultServiceStart = 3;

	public static readonly IReadOnlyList<string> IfeoTargets = new string[10] { "wuauclt.exe", "usoclient.exe", "MoUsoCoreWorker.exe", "WaaSMedicAgent.exe", "SIHClient.exe", "UpdateAssistant.exe", "upfc.exe", "Windows10UpgraderApp.exe", "Windows10Upgrade.exe", "WindowsUpdateAssistant.exe" };

	public static readonly IReadOnlyList<string> ForeignPolicyValuesWu = new string[19]
	{
		"DisableOSUpgrade", "DoNotConnectToWindowsUpdateInternetLocations", "DisableWindowsUpdateAccess", "SetDisableUXWUAccess", "ExcludeWUDriversInQualityUpdate", "SetPolicyDrivenUpdateSourceForFeatureUpdates", "SetPolicyDrivenUpdateSourceForQualityUpdates", "ManagePreviewBuildsPolicyValue", "WUServer", "WUStatusServer",
		"UpdateServiceUrlAlternate", "DeferFeatureUpdates", "DeferQualityUpdates", "DeferFeatureUpdatesPeriodInDays", "DeferQualityUpdatesPeriodInDays", "BranchReadinessLevel", "PauseFeatureUpdatesStartTime", "PauseQualityUpdatesStartTime", "PauseUpdatesStartTime"
	};

	public static readonly IReadOnlyList<string> ForeignPolicyValuesAu = new string[6] { "NoAutoUpdate", "AUOptions", "UseWUServer", "NoAutoRebootWithLoggedOnUsers", "ScheduledInstallDay", "ScheduledInstallTime" };

	public static string Normalize(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return "";
		}
		return new string(text.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
	}

	public static bool IsForeignBlockerName(string name)
	{
		string text = (name ?? "").ToLowerInvariant();
		if (text.Length == 0)
		{
			return false;
		}
		string[] safeKeys = SafeKeys;
		foreach (string value in safeKeys)
		{
			if (text.Contains(value))
			{
				return false;
			}
		}
		string text2 = Normalize(text);
		if (text2.Length == 0)
		{
			return false;
		}
		if (ShortExact.Contains(text2))
		{
			return true;
		}
		safeKeys = LongKeys;
		foreach (string value2 in safeKeys)
		{
			if (text2.Contains(value2))
			{
				return true;
			}
		}
		return false;
	}

	public static bool IsUpdateHostsBlockLine(string line)
	{
		if (string.IsNullOrWhiteSpace(line))
		{
			return false;
		}
		string text = line.Trim();
		if (text.StartsWith("#"))
		{
			return false;
		}
		string low = text.ToLowerInvariant();
		if (!new string[5] { "update.microsoft.com", "windowsupdate.com", "windowsupdate.microsoft.com", "delivery.mp.microsoft.com", "download.windowsupdate.com" }.Any((string h) => low.Contains(h)))
		{
			return false;
		}
		if (!low.StartsWith("0.0.0.0") && !low.StartsWith("127.") && !low.StartsWith("::1"))
		{
			return low.StartsWith("::");
		}
		return true;
	}

	public static Advice Recommend(bool isAdmin, bool blocked, bool partial, bool guardEnabled, bool qa98WantsBlock, bool? allowStoreSaved, bool storePolicyBlocked, bool doNotConnect, bool wuauservDisabled, bool softPaused, int foreignCount)
	{
		if (!isAdmin)
		{
			return new Advice
			{
				Plan = Plan.NeedAdmin,
				Title = "Cần quyền Administrator",
				Detail = "Mở lại CA05 bằng Run as administrator để CA05 có thể nắm quyền điều khiển Windows Update.",
				ActionLabel = ""
			};
		}
		bool flag = allowStoreSaved ?? (!(storePolicyBlocked | doNotConnect));
		if (partial)
		{
			List<string> list = new List<string>();
			if (!wuauservDisabled && !flag)
			{
				list.Add("wuauserv chưa bị khóa");
			}
			if (!doNotConnect && !flag)
			{
				list.Add("thiếu DoNotConnect");
			}
			if (storePolicyBlocked & flag)
			{
				list.Add("còn cờ WU Access chặn Store");
			}
			if (!guardEnabled)
			{
				list.Add("chưa có Guard");
			}
			string text = ((list.Count > 0) ? string.Join(", ", list) : "các lớp chặn không khớp nhau");
			string text2 = ((foreignCount > 0) ? (" Có " + foreignCount + " dấu vết phần mềm chặn khác — có thể chính chúng đã ghi đè.") : "");
			Advice advice = new Advice();
			advice.Plan = Plan.FinishBlock;
			advice.AllowStore = flag;
			advice.Title = "Đang ở trạng thái lai (dở dang)";
			advice.Detail = "Các lớp chặn không đồng bộ (" + text + ")." + text2 + " CA05 sẽ vô hiệu hóa phần mềm ngoài, chốt lại chế độ " + (flag ? "chặn nhưng cho Microsoft Store" : "chặn cứng") + " rồi tự kiểm tra lại.";
			advice.ActionLabel = "Hoàn tất chặn";
			return advice;
		}
		if (blocked)
		{
			if (foreignCount > 0)
			{
				return new Advice
				{
					Plan = Plan.ReapplyBlock,
					AllowStore = flag,
					Title = "Đã chặn, nhưng còn phần mềm chặn khác",
					Detail = "Phát hiện " + foreignCount + " dấu vết công cụ ngoài. Chúng có thể giành quyền và đổi cấu hình lúc khác. CA05 sẽ vô hiệu hóa chúng rồi giữ chặn.",
					ActionLabel = "Dọn & giữ chặn"
				};
			}
			if (!guardEnabled)
			{
				return new Advice
				{
					Plan = Plan.ReapplyBlock,
					AllowStore = flag,
					Title = "Đã chặn, nhưng chưa có Guard",
					Detail = "Nếu Windows tự bật lại dịch vụ, không có gì áp lại chặn. CA05 sẽ tạo lại Guard.",
					ActionLabel = "Bật Guard"
				};
			}
			return new Advice
			{
				Plan = Plan.Healthy,
				Title = "Chặn ổn định",
				Detail = "Chính sách, dịch vụ, tác vụ và Guard đều khớp. Không phát hiện phần mềm chặn khác.",
				ActionLabel = ""
			};
		}
		if ((foreignCount > 0) | softPaused)
		{
			return new Advice
			{
				Plan = Plan.ForceOpen,
				Title = ((foreignCount > 0) ? "Đang mở, nhưng có phần mềm chặn khác" : "Đang mở, nhưng còn Pause kiểu cũ"),
				Detail = ((foreignCount > 0) ? ("Phát hiện " + foreignCount + " dấu vết công cụ ngoài; chúng có thể chặn cập nhật ngầm. CA05 sẽ vô hiệu hóa chúng và mở Windows Update thật.") : "Windows Update còn bị Pause tới năm 2099. CA05 sẽ gỡ Pause và mở thật."),
				ActionLabel = "Dọn & mở thật"
			};
		}
		return new Advice
		{
			Plan = Plan.Healthy,
			Title = "Windows Update đang mở bình thường",
			Detail = "Không có chặn, Pause hay phần mềm chặn khác.",
			ActionLabel = ""
		};
	}

	public static bool IsTrulyOpen(bool autoPolicyOff, bool disableOsUpgrade, bool doNotConnect, bool wuAccessBlocked, bool wuauservDisabled, bool usoDisabled, bool medicDisabled, bool softPaused, bool hardBackup)
	{
		if (!autoPolicyOff && !disableOsUpgrade && !doNotConnect && !wuAccessBlocked && !wuauservDisabled && !usoDisabled && !medicDisabled && !softPaused)
		{
			return !hardBackup;
		}
		return false;
	}

	public static bool HasLockTrace(bool autoPolicyOff, bool disableOsUpgrade, bool doNotConnect, bool wuAccessBlocked, bool wuauservDisabled, bool usoDisabled, bool medicDisabled, bool softPaused, bool hardBackup, int tasksDisabled, int blockingForeignCount)
	{
		if (!(autoPolicyOff | disableOsUpgrade | doNotConnect | wuAccessBlocked | wuauservDisabled | usoDisabled | medicDisabled | softPaused | hardBackup) && tasksDisabled <= 0)
		{
			return blockingForeignCount > 0;
		}
		return true;
	}

	public static bool? ParseTaskEnabled(string xml)
	{
		if (string.IsNullOrWhiteSpace(xml))
		{
			return null;
		}
		try
		{
			XElement root = XDocument.Parse(xml.Trim()).Root;
			if (root == null || root.Name.LocalName != "Task")
			{
				return null;
			}
			XElement xElement = root.Elements().FirstOrDefault((XElement e) => e.Name.LocalName == "Settings")?.Elements().FirstOrDefault((XElement e) => e.Name.LocalName == "Enabled");
			if (xElement == null)
			{
				return true;
			}
			return !string.Equals(xElement.Value.Trim(), "false", StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			int num = xml.IndexOf("<Settings", StringComparison.OrdinalIgnoreCase);
			if (num < 0)
			{
				return (xml.IndexOf("<Task", StringComparison.OrdinalIgnoreCase) >= 0) ? new bool?(true) : ((bool?)null);
			}
			int num2 = xml.IndexOf("</Settings>", num, StringComparison.OrdinalIgnoreCase);
			return ((num2 > num) ? xml.Substring(num, num2 - num) : xml.Substring(num)).IndexOf("<Enabled>false</Enabled>", StringComparison.OrdinalIgnoreCase) < 0;
		}
	}

	public static bool CountsAsTaskLockTrace(string taskPath, bool qa98HardBackup)
	{
		if (qa98HardBackup)
		{
			return true;
		}
		return !DefaultDisabledTasks.Any((string t) => string.Equals(t, (taskPath ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
	}
}
