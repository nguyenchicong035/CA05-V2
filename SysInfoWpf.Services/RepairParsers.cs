using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class RepairParsers
{
	public enum SfcState
	{
		Clean,
		Corrupt,
		Unknown
	}

	public enum GameDvrUndo
	{
		Delete,
		ClearFlagOnly,
		Foreign,
		NotOwnedPresent,
		Nothing
	}

	public enum HiberFile
	{
		None,
		Reduced,
		Full,
		Unknown
	}

	public enum RestorePointError
	{
		InsufficientStorage,
		Disabled,
		PolicyBlocked,
		Throttled,
		ServiceUnavailable,
		Other
	}

	public enum ScannowState
	{
		Clean,
		Repaired,
		Unrepaired,
		RebootPending,
		Failed,
		Unknown
	}

	public enum RepairOutcome
	{
		Success,
		RebootRequired,
		Partial,
		Failed
	}

	public enum WinLicenseState
	{
		Unknown = -1,
		Unlicensed,
		Licensed,
		OobGrace,
		OotGrace,
		NonGenuineGrace,
		Notification,
		ExtendedGrace
	}

	public const string UltimateTemplateGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";

	private static readonly Regex GuidRx = new Regex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");

	public const string BalancedSchemeGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";

	public static uint? MinidumpBugCheck(byte[] header)
	{
		if (header == null || header.Length < 64)
		{
			return null;
		}
		if (header[0] != 80 || header[1] != 65 || header[2] != 71 || header[3] != 69)
		{
			return null;
		}
		if (header[4] == 68 && header[5] == 85 && header[6] == 54 && header[7] == 52)
		{
			return BitConverter.ToUInt32(header, 56);
		}
		if (header[4] == 68 && header[5] == 85 && header[6] == 77 && header[7] == 80)
		{
			return BitConverter.ToUInt32(header, 32);
		}
		return null;
	}

	public static string BugCheckName(uint code)
	{
		return code switch
		{
			10u => "IRQL_NOT_LESS_OR_EQUAL — thường do driver lỗi / RAM", 
			26u => "MEMORY_MANAGEMENT — nghi RAM lỗi, chạy kiểm tra RAM", 
			30u => "KMODE_EXCEPTION_NOT_HANDLED — driver lỗi", 
			59u => "SYSTEM_SERVICE_EXCEPTION — driver / phần mềm diệt virus", 
			80u => "PAGE_FAULT_IN_NONPAGED_AREA — RAM / driver / ổ cứng", 
			126u => "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED — driver lỗi", 
			127u => "UNEXPECTED_KERNEL_MODE_TRAP — phần cứng / ép xung", 
			159u => "DRIVER_POWER_STATE_FAILURE — driver lỗi khi ngủ / thức", 
			194u => "BAD_POOL_CALLER — driver lỗi", 
			209u => "DRIVER_IRQL_NOT_LESS_OR_EQUAL — driver lỗi (hay gặp Wi-Fi / LAN)", 
			239u => "CRITICAL_PROCESS_DIED — tệp hệ thống / ổ cứng lỗi", 
			257u => "CLOCK_WATCHDOG_TIMEOUT — CPU / BIOS / ép xung", 
			278u => "VIDEO_TDR_FAILURE — driver / card màn hình", 
			279u => "VIDEO_TDR_TIMEOUT_DETECTED — driver / card màn hình", 
			281u => "VIDEO_SCHEDULER_INTERNAL_ERROR — driver card màn hình", 
			292u => "WHEA_UNCORRECTABLE_ERROR — lỗi phần cứng (CPU / RAM / nhiệt / nguồn)", 
			307u => "DPC_WATCHDOG_VIOLATION — driver ổ SSD / chipset", 
			313u => "KERNEL_SECURITY_CHECK_FAILURE — driver / RAM", 
			340u => "UNEXPECTED_STORE_EXCEPTION — ổ cứng / SSD", 
			456u => "MANUALLY_INITIATED_POWER_BUTTON_HOLD — giữ nút nguồn tắt máy", 
			_ => "", 
		};
	}

	public static string FormatBugCheck(uint code)
	{
		return "0x" + code.ToString("X8");
	}

	public static SfcState ClassifySfc(string output, int exitCode, bool timedOut)
	{
		if (timedOut)
		{
			return SfcState.Unknown;
		}
		string text = (output ?? "").Replace("\0", "").ToLowerInvariant().Trim();
		if (text.Length == 0)
		{
			return SfcState.Unknown;
		}
		if (text.Contains("did not find any integrity violation") || text.Contains("no integrity violation") || (text.Contains("không tìm thấy") && text.Contains("vi phạm")) || (text.Contains("khong tim thay") && text.Contains("vi pham")))
		{
			if (exitCode != 0)
			{
				return SfcState.Unknown;
			}
			return SfcState.Clean;
		}
		if (!text.Contains("found corrupt") && !text.Contains("integrity violation") && !text.Contains("unable to fix") && !text.Contains("could not perform") && (!text.Contains("tìm thấy") || !text.Contains("hỏng")) && !text.Contains("vi phạm toàn vẹn") && !text.Contains("tệp hỏng") && !text.Contains("tep hong"))
		{
			return SfcState.Unknown;
		}
		return SfcState.Corrupt;
	}

	public static GameDvrUndo DecideGameDvrUndo(bool qa98Owns, object currentValue)
	{
		if (currentValue == null)
		{
			if (!qa98Owns)
			{
				return GameDvrUndo.Nothing;
			}
			return GameDvrUndo.ClearFlagOnly;
		}
		if (!qa98Owns)
		{
			return GameDvrUndo.NotOwnedPresent;
		}
		if (!(currentValue is int) || (int)currentValue != 0)
		{
			return GameDvrUndo.Foreign;
		}
		return GameDvrUndo.Delete;
	}

	public static HiberFile ClassifyHiberFile(bool hibernateEnabled, object hiberFileType)
	{
		if (!hibernateEnabled)
		{
			return HiberFile.None;
		}
		if (hiberFileType is int num)
		{
			return num switch
			{
				2 => HiberFile.Full, 
				1 => HiberFile.Reduced, 
				_ => HiberFile.Unknown, 
			};
		}
		return HiberFile.Unknown;
	}

	public static bool FastStartupEffective(object hiberbootEnabled, bool hibernateEnabled)
	{
		if (hibernateEnabled && hiberbootEnabled is int num)
		{
			return num == 1;
		}
		return false;
	}

	public static RestorePointError ClassifyRestorePointError(string output, bool policyDisabled)
	{
		string s = output ?? "";
		if (policyDisabled)
		{
			return RestorePointError.PolicyBlocked;
		}
		if (Has("0x8004231F") || Has("insufficient storage") || Has("not enough storage"))
		{
			return RestorePointError.InsufficientStorage;
		}
		if (Has("1440 minutes") || Has("already been created within the past"))
		{
			return RestorePointError.Throttled;
		}
		if (Has("System Restore is disabled") || Has("System Restore is not enabled"))
		{
			return RestorePointError.Disabled;
		}
		if (Has("service cannot be started") || Has("0x80070422"))
		{
			return RestorePointError.ServiceUnavailable;
		}
		return RestorePointError.Other;
		bool Has(string t)
		{
			return s.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0;
		}
	}

	public static ScannowState ClassifyScannow(string output, bool timedOut)
	{
		if (timedOut)
		{
			return ScannowState.Unknown;
		}
		string s = (output ?? "").Replace("\0", "").ToLowerInvariant();
		if (s.Trim().Length == 0)
		{
			return ScannowState.Unknown;
		}
		if (Has(new string[4] { "system repair pending", "requires reboot", "cần khởi động lại", "đang chờ sửa chữa" }))
		{
			return ScannowState.RebootPending;
		}
		if (Has(new string[3] { "unable to fix", "không thể sửa", "không sửa được" }))
		{
			return ScannowState.Unrepaired;
		}
		if (Has(new string[4] { "successfully repaired", "đã sửa chúng thành công", "đã sửa thành công", "sửa chữa thành công" }))
		{
			return ScannowState.Repaired;
		}
		if (Has(new string[2] { "did not find any integrity violation", "no integrity violation" }) || (s.Contains("không tìm thấy") && s.Contains("vi phạm")))
		{
			return ScannowState.Clean;
		}
		if (Has(new string[2] { "could not perform", "không thể thực hiện" }))
		{
			return ScannowState.Failed;
		}
		return ScannowState.Unknown;
		bool Has(params string[] k)
		{
			return k.Any((string x) => s.Contains(x));
		}
	}

	public static RepairOutcome CombineRepair(bool dismOk, bool dismRestart, ScannowState sfc, string recheck)
	{
		bool flag = string.Equals(recheck, "Healthy", StringComparison.OrdinalIgnoreCase);
		bool flag2 = sfc == ScannowState.Clean || sfc == ScannowState.Repaired;
		if (!dismOk && !flag2)
		{
			return RepairOutcome.Failed;
		}
		if (dismRestart || sfc == ScannowState.RebootPending)
		{
			if (!dismOk)
			{
				return RepairOutcome.Partial;
			}
			return RepairOutcome.RebootRequired;
		}
		if (!(dismOk & flag2 & flag))
		{
			return RepairOutcome.Partial;
		}
		return RepairOutcome.Success;
	}

	public static string FindUltimateScheme(string powercfgList)
	{
		if (string.IsNullOrEmpty(powercfgList))
		{
			return null;
		}
		string[] array = powercfgList.Split('\n');
		foreach (string text in array)
		{
			Match match = GuidRx.Match(text);
			if (match.Success && (match.Value.Equals("e9a42b02-d5df-448d-aa00-03f14749eb61", StringComparison.OrdinalIgnoreCase) || text.IndexOf("Ultimate", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Hiệu năng tột đỉnh", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Hiệu suất cao nhất", StringComparison.OrdinalIgnoreCase) >= 0))
			{
				return match.Value.ToLowerInvariant();
			}
		}
		return null;
	}

	public static string PickUltimateRestoreScheme(string powercfgList, string savedGuid, string ultimateGuid)
	{
		List<string> all = new List<string>();
		foreach (Match item in GuidRx.Matches(powercfgList ?? ""))
		{
			all.Add(item.Value.ToLowerInvariant());
		}
		if (Usable(savedGuid))
		{
			return savedGuid.ToLowerInvariant();
		}
		if (Usable("381b4222-f694-41f0-9685-ff5bb260df2e"))
		{
			return "381b4222-f694-41f0-9685-ff5bb260df2e";
		}
		return all.FirstOrDefault(Usable);
		bool Usable(string g)
		{
			if (!string.IsNullOrEmpty(g) && all.Contains(g.ToLowerInvariant()) && !g.Equals(ultimateGuid, StringComparison.OrdinalIgnoreCase))
			{
				return !g.Equals("e9a42b02-d5df-448d-aa00-03f14749eb61", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
	}

	public static string FirstGuid(string output)
	{
		Match match = GuidRx.Match(output ?? "");
		if (!match.Success)
		{
			return null;
		}
		return match.Value.ToLowerInvariant();
	}

	public static string ActivationText(uint licenseStatus, uint graceMinutes, string description)
	{
		string text = description ?? "";
		bool flag = text.IndexOf("VOLUME_KMS", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("KMS", StringComparison.OrdinalIgnoreCase) >= 0;
		switch (licenseStatus)
		{
		case 1u:
			if (graceMinutes == 0)
			{
				return "✓ Đã kích hoạt vĩnh viễn (" + ChannelOf(text) + ")";
			}
			return (flag ? "⚠ Kích hoạt KMS có hạn: còn " : "⚠ Bản quyền có hạn: còn ") + Math.Max(1u, graceMinutes / 1440) + " ngày";
		case 0u:
			return "✕ Chưa kích hoạt bản quyền";
		case 5u:
			return "✕ Chưa kích hoạt — Windows đang ở chế độ nhắc kích hoạt";
		case 2u:
		case 3u:
		case 6u:
			return "⚠ Đang trong thời gian dùng thử: còn " + Math.Max(0u, graceMinutes / 1440) + " ngày";
		case 4u:
			return "✕ Bản quyền không hợp lệ (Non-genuine)";
		default:
			return "Không xác định (mã " + licenseStatus + ")";
		}
	}

	public static WinLicenseState LicenseStateOf(uint code)
	{
		if (code > 6)
		{
			return WinLicenseState.Unknown;
		}
		return (WinLicenseState)code;
	}

	public static int PickLicenseIndex(IReadOnlyList<uint> statuses)
	{
		if (statuses == null || statuses.Count == 0)
		{
			return -1;
		}
		int num = 0;
		for (int i = 1; i < statuses.Count; i++)
		{
			if (Rank(statuses[i]) < Rank(statuses[num]))
			{
				num = i;
			}
		}
		return num;
		static int Rank(uint s)
		{
			switch (s)
			{
			case 1u:
				return 0;
			case 2u:
			case 3u:
			case 4u:
			case 6u:
				return 1;
			case 5u:
				return 2;
			case 0u:
				return 3;
			default:
				return 4;
			}
		}
	}

	public static string LicenseStatusLabel(uint code)
	{
		return LicenseStateOf(code) switch
		{
			WinLicenseState.Unlicensed => "Chưa cấp phép", 
			WinLicenseState.Licensed => "Đã kích hoạt", 
			WinLicenseState.OobGrace => "Ân hạn sau cài đặt (OOB)", 
			WinLicenseState.OotGrace => "Ân hạn do thay đổi phần cứng (OOT)", 
			WinLicenseState.NonGenuineGrace => "Ân hạn — bản không chính hãng", 
			WinLicenseState.Notification => "Chế độ thông báo — chưa kích hoạt", 
			WinLicenseState.ExtendedGrace => "Ân hạn mở rộng", 
			_ => "Không xác định", 
		};
	}

	public static (WinLicenseState State, bool Permanent, string Text) ParseXpr(string output)
	{
		string s = (output ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
		if (s.Length == 0)
		{
			return (State: WinLicenseState.Unknown, Permanent: false, Text: "Không xác định (không đọc được kết quả slmgr)");
		}
		if (Has(new string[6] { "not activated", "notification", "chưa được kích hoạt", "chưa kích hoạt", "error:", "lỗi:" }))
		{
			return (State: WinLicenseState.Notification, Permanent: false, Text: "✕ Chưa kích hoạt bản quyền");
		}
		if (Has(new string[2] { "will expire", "sẽ hết hạn" }))
		{
			return (State: WinLicenseState.Licensed, Permanent: false, Text: "⚠ Bản quyền có hạn (KMS / Doanh nghiệp)");
		}
		if (Has(new string[2] { "permanently", "vĩnh viễn" }))
		{
			return (State: WinLicenseState.Licensed, Permanent: true, Text: "✓ Đã kích hoạt vĩnh viễn (Digital License / OEM vĩnh viễn)");
		}
		return (State: WinLicenseState.Unknown, Permanent: false, Text: "Không xác định (không đọc được kết quả slmgr)");
		bool Has(params string[] keys)
		{
			return keys.Any((string k) => s.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0);
		}
	}

	public static string ChannelOf(string description)
	{
		string text = description ?? "";
		if (text.IndexOf("OEM_DM", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("OEM", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "OEM — key gắn trong BIOS";
		}
		if (text.IndexOf("VOLUME_KMS", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "Volume KMS";
		}
		if (text.IndexOf("VOLUME_MAK", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "Volume MAK";
		}
		if (text.IndexOf("RETAIL", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "Retail / Digital License";
		}
		return "Digital License";
	}
}
