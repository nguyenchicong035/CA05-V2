using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SysInfoWpf.Services;

public static class DriverBlockVerify
{
	public enum CheckStatus
	{
		Pass,
		Fail,
		Unknown
	}

	public sealed class PolicyReading
	{
		public bool Available;

		public HashSet<string> UnknownKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		public bool DenyDeviceIdsKnown = true;

		public string Error;

		public Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		public List<string> DenyDeviceIds = new List<string>();

		public Dictionary<string, string> EffectivePolicies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		public List<string> AppliedGpos = new List<string>();
	}

	public sealed class ExpectedState
	{
		public bool HasAppliedRecord;

		public bool GlobalBlockOn;

		public List<string> BlockedHardwareIds = new List<string>();
	}

	public sealed class CheckItem
	{
		public string Label;

		public string Key;

		public string Expected;

		public string Actual;

		public CheckStatus Status;

		public string Note;
	}

	public sealed class Report
	{
		public List<CheckItem> Items = new List<CheckItem>();

		public bool AllPassed;

		public bool ChangedVsApplied;

		public bool HasUnknown;

		public int SourcesUsed;

		public string Summary;
	}

	public sealed class RegExeKeyResult
	{
		public Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		public List<string> DenyIds = new List<string>();
	}

	public sealed class GpresultResult
	{
		public Dictionary<string, string> EffectivePolicies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		public List<string> AppliedGpos = new List<string>();
	}

	public const string WuExcludeKey = "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\ExcludeWUDriversInQualityUpdate";

	public const string MdmExcludeKey = "HKLM\\SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update\\ExcludeWUDriversInQualityUpdate";

	public const string DsSearchKey = "HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\DriverSearching\\SearchOrderConfig";

	public const string PolDsSearchKey = "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching\\SearchOrderConfig";

	public const string PolDsDontKey = "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching\\DontSearchWindowsUpdate";

	public const string RestrDenyKey = "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions\\DenyDeviceIDs";

	public const string RestrRetroKey = "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions\\DenyDeviceIDsRetroactive";

	private static readonly string[] HotPlugIdPrefixes = new string[18]
	{
		"USBSTOR\\", "SWD\\", "ROOT\\", "BTHENUM\\", "BTHLE\\", "BTHLEDEVICE\\", "STORAGE\\", "SCSI\\", "UMB\\", "WSDPRINT\\",
		"PRINTENUM\\", "MONITOR\\", "DISPLAY\\", "HID\\VID_", "MMDEVAPI\\", "WPDBUSENUM\\", "USBPRINT\\", "HTREE\\"
	};

	private static readonly HashSet<string> HotPlugClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"AudioEndpoint", "DiskDrive", "Volume", "VolumeSnapshot", "WPD", "PrintQueue", "Printer", "Keyboard", "Mouse", "Monitor",
		"USB", "SoftwareDevice", "SmartCardReader", "AndroidUsbDeviceClass"
	};

	private static readonly HashSet<string> BlockAllClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Display", "Media", "Net", "Bluetooth", "Camera", "Image", "Biometric" };

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static bool ShouldHardLockOnBlockAll(string pnpClass, string hardwareId)
	{
		string text = (hardwareId ?? "").Trim();
		if (text.Length == 0)
		{
			return false;
		}
		if (HotPlugClasses.Contains((pnpClass ?? "").Trim()))
		{
			return false;
		}
		if (!BlockAllClasses.Contains((pnpClass ?? "").Trim()))
		{
			return false;
		}
		string[] hotPlugIdPrefixes = HotPlugIdPrefixes;
		foreach (string value in hotPlugIdPrefixes)
		{
			if (text.StartsWith(value, StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
		}
		if (text.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase))
		{
			string text2 = (pnpClass ?? "").Trim();
			if (text2.Equals("HIDClass", StringComparison.OrdinalIgnoreCase) || text2.Equals("Image", StringComparison.OrdinalIgnoreCase) || text2.Equals("Camera", StringComparison.OrdinalIgnoreCase) || (text2.Equals("Media", StringComparison.OrdinalIgnoreCase) && text.IndexOf("&MI_", StringComparison.OrdinalIgnoreCase) >= 0))
			{
				return false;
			}
		}
		return true;
	}

	public static (List<string> Ids, HashSet<string> Owned, List<string> NameIds) PlanAdd(IEnumerable<string> current, IEnumerable<string> owned, IEnumerable<string> toAdd)
	{
		List<string> list = new List<string>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in current ?? Enumerable.Empty<string>())
		{
			string text = (item ?? "").Trim();
			if (text.Length > 0 && hashSet.Add(text))
			{
				list.Add(text);
			}
		}
		HashSet<string> hashSet2 = new HashSet<string>(owned ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		List<string> list2 = new List<string>();
		foreach (string item2 in toAdd ?? Enumerable.Empty<string>())
		{
			string text2 = (item2 ?? "").Trim();
			if (text2.Length != 0)
			{
				if (hashSet.Add(text2))
				{
					list.Add(text2);
					hashSet2.Add(text2);
					list2.Add(text2);
				}
				else if (hashSet2.Contains(text2) && !list2.Contains(text2, StringComparer.OrdinalIgnoreCase))
				{
					list2.Add(text2);
				}
			}
		}
		return (Ids: list, Owned: hashSet2, NameIds: list2);
	}

	public static int RetroactiveToWrite(object existing)
	{
		if (existing is int)
		{
			return (int)existing;
		}
		return 0;
	}

	public static List<string> SurvivorsAfterUnblock(IEnumerable<string> orderedIds, Func<string, bool> isOwned)
	{
		List<string> list = new List<string>();
		if (orderedIds == null)
		{
			return list;
		}
		foreach (string orderedId in orderedIds)
		{
			string text = (orderedId ?? "").Trim();
			if (text.Length != 0 && (isOwned == null || !isOwned(text)))
			{
				list.Add(text);
			}
		}
		return list;
	}

	public static Report Verify(ExpectedState expected, PolicyReading registry, PolicyReading regExe, PolicyReading gpresult)
	{
		if (expected == null)
		{
			expected = new ExpectedState();
		}
		if (expected.BlockedHardwareIds == null)
		{
			expected.BlockedHardwareIds = new List<string>();
		}
		Tuple<string, PolicyReading>[] array = new Tuple<string, PolicyReading>[3]
		{
			Tuple.Create("Registry API", registry),
			Tuple.Create("reg.exe", regExe),
			Tuple.Create("gpresult", gpresult)
		};
		int sourcesUsed = array.Count((Tuple<string, PolicyReading> r) => r.Item2 != null && r.Item2.Available);
		List<CheckItem> list = new List<CheckItem>();
		bool on = expected.GlobalBlockOn;
		bool anyBlocked = expected.BlockedHardwareIds.Count > 0;
		string text = L("không = 1 (đã mở)", "not 1 (unblocked)");
		string text2 = L("không có (đã dọn sạch)", "absent (cleaned up)");
		AddValue(list, array, L("Chặn tải driver — Group Policy (WindowsUpdate)", "Block driver downloads — Group Policy (WindowsUpdate)"), "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\ExcludeWUDriversInQualityUpdate", on ? "1" : text, (string v) => (!on) ? (v != "1") : (v == "1"));
		AddValue(list, array, L("Chặn tải driver — MDM PolicyManager", "Block driver downloads — MDM PolicyManager"), "HKLM\\SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update\\ExcludeWUDriversInQualityUpdate", on ? "1" : text, (string v) => (!on) ? (v != "1") : (v == "1"));
		AddValue(list, array, L("Tìm kiếm driver (CurrentVersion\\DriverSearching)", "Driver search (CurrentVersion\\DriverSearching)"), "HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\DriverSearching\\SearchOrderConfig", on ? "0" : L("1 (mặc định)", "1 (default)"), (string v) => (!on) ? (v == null || v == "1") : (v == "0"));
		AddValue(list, array, L("Tìm kiếm driver (Policy\\DriverSearching)", "Driver search (Policy\\DriverSearching)"), "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching\\SearchOrderConfig", on ? "2" : text2, (string v) => (!on) ? (v == null) : (v == "2"));
		AddValue(list, array, L("Không tìm driver qua Windows Update (Policy)", "Don't search Windows Update for drivers (Policy)"), "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DriverSearching\\DontSearchWindowsUpdate", on ? "1" : text2, (string v) => (!on) ? (v == null) : (v == "1"));
		AddValue(list, array, L("Cờ chặn cài theo thiết bị (DenyDeviceIDs)", "Per-device install block flag (DenyDeviceIDs)"), "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions\\DenyDeviceIDs", anyBlocked ? "1" : text, (string v) => (!anyBlocked) ? (v != "1") : (v == "1"));
		AddValue(list, array, L("Không vô hiệu hóa thiết bị đang chạy (Retroactive = 0)", "Don't disable running devices (Retroactive = 0)"), "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions\\DenyDeviceIDsRetroactive", anyBlocked ? "0" : text2, (string v) => (!anyBlocked) ? (v == null) : (v == "0"));
		if (anyBlocked)
		{
			foreach (string blockedHardwareId in expected.BlockedHardwareIds)
			{
				if (!string.IsNullOrWhiteSpace(blockedHardwareId))
				{
					list.Add(DeviceCheck(array, blockedHardwareId));
				}
			}
		}
		else
		{
			List<Tuple<string, PolicyReading>> list2 = array.Where((Tuple<string, PolicyReading> r) => r.Item2 != null && r.Item2.Available && r.Item2.DenyDeviceIdsKnown && r.Item1 != "gpresult").ToList();
			List<string> list3 = new List<string>();
			foreach (Tuple<string, PolicyReading> item in list2)
			{
				foreach (string id in item.Item2.DenyDeviceIds)
				{
					if (!list3.Any((string x) => string.Equals(x, id, StringComparison.OrdinalIgnoreCase)))
					{
						list3.Add(id);
					}
				}
			}
			list.Add(new CheckItem
			{
				Label = L("Danh sách chặn cài (DenyDeviceIDs)", "Install block list (DenyDeviceIDs)"),
				Key = "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions\\DenyDeviceIDs\\DenyDeviceIDs (subkey)",
				Expected = L("trống", "empty"),
				Actual = ((list2.Count == 0) ? L("không đọc được qua nguồn nào", "not readable from any source") : ((list3.Count == 0) ? L("trống", "empty") : L("còn " + list3.Count + " mã: " + string.Join(", ", list3), list3.Count + " ID(s) remain: " + string.Join(", ", list3)))),
				Status = ((list2.Count == 0) ? CheckStatus.Unknown : ((list3.Count != 0) ? CheckStatus.Fail : CheckStatus.Pass)),
				Note = ((list3.Count > 0) ? L("Có mã không nằm trong bản ghi lần áp — có thể do công cụ khác/GPO ghi, hoặc đã bị thay đổi bên ngoài.", "Some IDs are not in the last applied record — written by another tool/GPO, or changed externally.") : "")
			});
		}
		list.Add(GpresultCheck(gpresult, on));
		Report report = new Report
		{
			Items = list,
			SourcesUsed = sourcesUsed
		};
		report.AllPassed = list.Count > 0 && list.All((CheckItem i) => i.Status == CheckStatus.Pass);
		report.HasUnknown = list.Any((CheckItem i) => i.Status == CheckStatus.Unknown);
		report.ChangedVsApplied = expected.HasAppliedRecord && list.Any((CheckItem i) => i.Status == CheckStatus.Fail);
		report.Summary = BuildSummary(expected, report);
		return report;
	}

	private static void AddValue(List<CheckItem> items, Tuple<string, PolicyReading>[] readings, string label, string key, string expectedText, Func<string, bool> judge)
	{
		List<string> list = new List<string>();
		bool flag = false;
		bool flag2 = false;
		bool flag3 = false;
		foreach (Tuple<string, PolicyReading> tuple in readings)
		{
			if (tuple.Item1 == "gpresult")
			{
				list.Add("gpresult: —");
				continue;
			}
			PolicyReading item = tuple.Item2;
			if (item == null || !item.Available)
			{
				list.Add(tuple.Item1 + ": —");
				continue;
			}
			if (item.UnknownKeys.Contains(key))
			{
				flag2 = true;
				list.Add(tuple.Item1 + ": ?");
				continue;
			}
			flag = true;
			bool flag4 = item.Values.TryGetValue(key, out var value);
			list.Add(tuple.Item1 + ": " + (flag4 ? value : L("(không có)", "(absent)")));
			if (!judge(flag4 ? value : null))
			{
				flag3 = true;
			}
		}
		items.Add(new CheckItem
		{
			Label = label,
			Key = key,
			Expected = expectedText,
			Actual = string.Join(" · ", list),
			Status = (flag3 ? CheckStatus.Fail : ((!flag | flag2) ? CheckStatus.Unknown : CheckStatus.Pass)),
			Note = ((!flag) ? L("Không đọc được qua nguồn nào.", "Not readable from any source.") : "")
		});
	}

	private static CheckItem DeviceCheck(Tuple<string, PolicyReading>[] readings, string id)
	{
		List<string> list = new List<string>();
		bool flag = false;
		bool flag2 = false;
		foreach (Tuple<string, PolicyReading> tuple in readings)
		{
			if (tuple.Item1 == "gpresult")
			{
				list.Add("gpresult: —");
				continue;
			}
			PolicyReading item = tuple.Item2;
			if (item == null || !item.Available || !item.DenyDeviceIdsKnown)
			{
				list.Add(tuple.Item1 + ": —");
				continue;
			}
			flag = true;
			bool flag3 = item.DenyDeviceIds.Any((string x) => string.Equals(x, id, StringComparison.OrdinalIgnoreCase));
			list.Add(tuple.Item1 + ": " + (flag3 ? L("CÓ", "PRESENT") : L("THIẾU", "MISSING")));
			if (!flag3)
			{
				flag2 = true;
			}
		}
		return new CheckItem
		{
			Label = L("Thiết bị chặn cài: " + id, "Install-blocked device: " + id),
			Key = "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions\\DenyDeviceIDs\\DenyDeviceIDs (subkey)",
			Expected = L("có đúng Hardware ID này trong DenyDeviceIDs", "this exact Hardware ID is in DenyDeviceIDs"),
			Actual = string.Join(" · ", list),
			Status = ((!flag) ? CheckStatus.Unknown : (flag2 ? CheckStatus.Fail : CheckStatus.Pass)),
			Note = (flag2 ? L("Hardware ID này thiếu ở ít nhất 1 nguồn — thiết bị có thể không được chặn cài thật.", "This Hardware ID is missing from at least 1 source — the device may not actually be install-blocked.") : "")
		};
	}

	private static CheckItem GpresultCheck(PolicyReading gpresult, bool on)
	{
		CheckItem checkItem = new CheckItem
		{
			Label = L("Chính sách hiệu lực (gpresult /z)", "Effective policy (gpresult /z)"),
			Key = "gpresult /z /scope:computer — Do not include drivers with Windows Updates",
			Expected = (on ? L("Enabled (chính sách hiệu lực đang chặn)", "Enabled (effective policy is blocking)") : L("không Enabled (đã mở — GPO cấp cao hơn không đè chặn)", "not Enabled (unblocked — no higher-level GPO overriding)"))
		};
		if (gpresult == null || !gpresult.Available)
		{
			string text = (string.IsNullOrWhiteSpace(gpresult?.Error) ? "" : (": " + gpresult.Error));
			checkItem.Actual = L("không chạy được gpresult" + text, "gpresult could not run" + text);
			checkItem.Status = CheckStatus.Unknown;
			checkItem.Note = L("Không kết luận được chính sách hiệu lực — nếu máy thuộc domain, GPO cấp cao hơn vẫn có thể đè lên.", "Cannot determine the effective policy — on a domain PC, a higher-level GPO may still override it.");
			return checkItem;
		}
		string text2 = null;
		string text3 = null;
		foreach (KeyValuePair<string, string> effectivePolicy in gpresult.EffectivePolicies)
		{
			string text4 = effectivePolicy.Key.ToLowerInvariant();
			if (text4.Contains("include drivers") || text4.Contains("bao gồm trình điều khiển") || text4.Contains("excludewudrivers"))
			{
				text2 = effectivePolicy.Key;
				text3 = effectivePolicy.Value;
				break;
			}
		}
		string text5 = string.Join(", ", gpresult.AppliedGpos);
		string text6 = ((gpresult.AppliedGpos.Count == 0) ? L("không liệt kê GPO", "no GPOs listed") : L("GPO đã áp: " + text5, "Applied GPOs: " + text5));
		if (text2 == null)
		{
			checkItem.Actual = L("gpresult không liệt kê chính sách này. " + text6, "gpresult does not list this policy. " + text6);
			checkItem.Status = CheckStatus.Unknown;
			checkItem.Note = L("Không kết luận được chính sách hiệu lực (có thể chưa gpupdate / GPO không áp chính sách này).", "Cannot determine the effective policy (gpupdate may not have run / no GPO applies this policy).");
			return checkItem;
		}
		string text7 = (text3 ?? "").ToLowerInvariant();
		bool flag = text7.Contains("enabled") || text7.Contains("đã bật") || text7.Contains("da bat") || text7 == "enable";
		bool flag2 = text7.Contains("disabled") || text7.Contains("đã tắt") || text7.Contains("da tat") || text7.Contains("not configured") || text7.Contains("chưa cấu hình") || text7.Contains("chua cau hinh");
		checkItem.Actual = "“" + text2 + "” = " + text3 + ". " + text6;
		if (on)
		{
			checkItem.Status = ((!flag) ? (flag2 ? CheckStatus.Fail : CheckStatus.Unknown) : CheckStatus.Pass);
			if (checkItem.Status == CheckStatus.Fail)
			{
				checkItem.Note = L("XUNG ĐỘT: Registry ghi chặn nhưng chính sách hiệu lực KHÔNG chặn — GPO cấp cao hơn/domain GPO có thể đang đè lên. Hãy chạy gpupdate /force rồi kiểm tra lại.", "CONFLICT: Registry says blocked but the effective policy is NOT blocking — a higher-level/domain GPO may be overriding it. Run gpupdate /force and check again.");
			}
		}
		else
		{
			checkItem.Status = (flag ? CheckStatus.Fail : ((!flag2) ? CheckStatus.Unknown : CheckStatus.Pass));
			if (checkItem.Status == CheckStatus.Fail)
			{
				checkItem.Note = L("XUNG ĐỘT: CA05 đã mở chặn nhưng chính sách hiệu lực VẪN chặn — GPO cấp cao hơn/domain GPO đang đè lên. Cần xử lý ở cấp GPO/domain.", "CONFLICT: CA05 unblocked but the effective policy is STILL blocking — a higher-level/domain GPO is overriding it. Fix it at the GPO/domain level.");
			}
		}
		return checkItem;
	}

	private static string BuildSummary(ExpectedState expected, Report report)
	{
		StringBuilder stringBuilder = new StringBuilder();
		if (!expected.HasAppliedRecord)
		{
			stringBuilder.Append(L("Chưa có bản ghi lần áp nào — các mục dưới đây chỉ mô tả trạng thái hiện tại (không kết luận bị thay đổi). ", "No applied record yet — the items below only describe the current state (no change verdict). "));
		}
		else if (report.ChangedVsApplied)
		{
			stringBuilder.Append(L("✗ ĐÃ BỊ THAY ĐỔI so với lần áp gần nhất: có mục không khớp — bấm “Áp lại” để khôi phục. ", "✗ CHANGED since the last apply: some items don't match — click “Re-apply” to restore. "));
		}
		else if (report.AllPassed)
		{
			stringBuilder.Append(L("✓ Đã xác minh chính sách chặn qua " + report.SourcesUsed + " nguồn độc lập — trạng thái khớp với lần áp gần nhất. ", "✓ Block policy verified via " + report.SourcesUsed + " independent sources — state matches the last apply. "));
		}
		if (report.HasUnknown)
		{
			stringBuilder.Append(L("Có mục chưa kiểm tra được (nguồn đọc lỗi / gpresult không liệt kê) — không kết luận được cho các mục đó. ", "Some items could not be checked (source read error / not listed by gpresult) — no verdict for those items. "));
		}
		stringBuilder.Append(L("Lưu ý trung thực: xác minh này chỉ chứng minh TRẠNG THÁI CHÍNH SÁCH tại thời điểm kiểm tra, không đảm bảo Windows sẽ không bao giờ cài driver trong tương lai. ", "Note: this check only proves the POLICY STATE at the time of checking; it does not guarantee Windows will never install drivers in the future. "));
		stringBuilder.Append(L("DenyDeviceIDs chặn việc CÀI ĐẶT driver vào thiết bị — nó không chặn việc chạy file exe.", "DenyDeviceIDs blocks driver INSTALLATION on devices — it does not block running exe files."));
		return stringBuilder.ToString();
	}

	public static string RenderReport(Report report)
	{
		if (report == null)
		{
			return L("Chưa có kết quả xác minh.", "No verification result yet.");
		}
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine(L("=== XÁC MINH CHÉO CHẶN DRIVER (" + report.SourcesUsed + " nguồn độc lập: Registry API · reg.exe · gpresult) ===", "=== DRIVER BLOCK CROSS-CHECK (" + report.SourcesUsed + " independent sources: Registry API · reg.exe · gpresult) ==="));
		string value = L(" — kỳ vọng: ", " — expected: ");
		string value2 = L(" | thực tế: ", " | actual: ");
		foreach (CheckItem item in report.Items)
		{
			string value3;
			if (item.Status != CheckStatus.Pass)
			{
				value3 = ((item.Status == CheckStatus.Fail) ? "✗" : "?");
			}
			else
			{
				value3 = "✓";
			}
			stringBuilder.Append(value3).Append(' ').Append(item.Label)
				.Append(value)
				.Append(item.Expected)
				.Append(value2)
				.Append(item.Actual);
			if (!string.IsNullOrWhiteSpace(item.Note))
			{
				stringBuilder.Append(" — ").Append(item.Note);
			}
			stringBuilder.AppendLine();
		}
		stringBuilder.Append("=> ").Append(report.Summary);
		return stringBuilder.ToString();
	}

	public static RegExeKeyResult ParseRegExeOutput(string output, bool isDenySubkey)
	{
		RegExeKeyResult regExeKeyResult = new RegExeKeyResult();
		if (string.IsNullOrWhiteSpace(output))
		{
			return regExeKeyResult;
		}
		string[] array = output.Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
		for (int i = 1; i < array.Length; i++)
		{
			string text = array[i].Trim();
			if (text.Length == 0 || text.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string[] array2 = text.Split(new char[2] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
			if (array2.Length < 3)
			{
				continue;
			}
			string text2 = array2[1].ToUpperInvariant();
			if (text2 != "REG_DWORD" && text2 != "REG_SZ" && text2 != "REG_BINARY" && text2 != "REG_QWORD" && text2 != "REG_EXPAND_SZ" && text2 != "REG_MULTI_SZ")
			{
				continue;
			}
			string text3 = array2[0];
			string data = string.Join(" ", array2, 2, array2.Length - 2);
			if (text2 == "REG_DWORD")
			{
				data = NormalizeRegValue(data);
			}
			if (isDenySubkey && IsAllDigits(text3))
			{
				if (!regExeKeyResult.DenyIds.Any((string x) => string.Equals(x, data, StringComparison.OrdinalIgnoreCase)))
				{
					regExeKeyResult.DenyIds.Add(data);
				}
			}
			else
			{
				regExeKeyResult.Values[text3] = data;
			}
		}
		return regExeKeyResult;
	}

	public static string NormalizeRegValue(string raw)
	{
		if (string.IsNullOrWhiteSpace(raw))
		{
			return raw;
		}
		string text = raw.Trim();
		if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && long.TryParse(text.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
		{
			return result.ToString(CultureInfo.InvariantCulture);
		}
		return text;
	}

	private static bool IsAllDigits(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return false;
		}
		foreach (char c in s)
		{
			if (c < '0' || c > '9')
			{
				return false;
			}
		}
		return true;
	}

	public static GpresultResult ParseGpresultOutput(string output)
	{
		GpresultResult gpresultResult = new GpresultResult();
		if (string.IsNullOrWhiteSpace(output))
		{
			return gpresultResult;
		}
		string[] array = output.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].ToLowerInvariant();
			if (!text.Contains("applied group policy objects") && !text.Contains("chính sách nhóm đã áp dụng") && !text.Contains("chinh sach nhom da ap dung"))
			{
				continue;
			}
			for (int j = i + 1; j < array.Length; j++)
			{
				string text2 = array[j];
				if (string.IsNullOrWhiteSpace(text2))
				{
					break;
				}
				if (!text2.TrimStart().StartsWith("-", StringComparison.Ordinal))
				{
					if (!char.IsWhiteSpace(text2, 0))
					{
						break;
					}
					string text3 = text2.Trim();
					if (text3.Length == 0 || text3.Contains(":"))
					{
						break;
					}
					if (!gpresultResult.AppliedGpos.Contains(text3))
					{
						gpresultResult.AppliedGpos.Add(text3);
					}
				}
			}
			break;
		}
		for (int k = 0; k < array.Length; k++)
		{
			string text4 = array[k].ToLowerInvariant();
			if (!text4.Contains("do not include drivers") && !text4.Contains("không bao gồm trình điều khiển") && !text4.Contains("khong bao gom trinh dieu khien") && !text4.Contains("excludewudrivers"))
			{
				continue;
			}
			string text5 = array[k].Trim();
			string value = "";
			for (int l = k + 1; l < array.Length; l++)
			{
				string text6 = array[l].Trim();
				if (text6.Length != 0)
				{
					value = text6;
					break;
				}
			}
			if (text5.Length > 0 && !gpresultResult.EffectivePolicies.ContainsKey(text5))
			{
				gpresultResult.EffectivePolicies[text5] = value;
			}
		}
		return gpresultResult;
	}
}
