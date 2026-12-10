using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.NewPc;

public static class NewPcSystemLogic
{
	public readonly record struct TogglePart(string Vi, string En, bool On, bool CanOn = true);

	public const string BitLockerId = "bitlocker:os";

	public const string WuId = "wu:block";

	public const string BatteryId = "battery:recommended";

	public const string BatteryPrefix = "battery:";

	public const string TweakPrefix = "tweak:";

	private static readonly Dictionary<string, (string Vi, string En)> FeatureNames;

	public const string SemKey = "sem";

	public const string SemFeature = "x";

	public const string AllowStoreKey = "allowStore";

	public static readonly IReadOnlyDictionary<string, string[]> MergedTweaks;

	private static IReadOnlyList<(string Id, IReadOnlyList<TweakLogic.Tweak> Members)> _tweakCards;

	private static readonly string[] Forbidden;

	public static (string Vi, string En) BatteryRestoreBrief => Bi("Trả thiết lập nguồn về như Windows gốc: Turbo CPU mặc định khi dùng pin và khi cắm sạc, Tiết kiệm pin bật ở 20% kèm giảm độ sáng, bỏ mốc báo pin yếu / ngủ đông của CA05, bật lại Power Throttling, thanh Power mode về mặc định (có bản gốc thì trả đúng giá trị gốc).", "Puts power settings back to stock Windows: default CPU Turbo on battery and plugged in, Energy Saver at 20% with screen dimming, removes the CA05 low-battery / hibernate levels, turns Power Throttling back on, resets the Power mode slider (restores the saved originals when available).");

	private static void F(string id, string vi, string en)
	{
		FeatureNames[id] = (vi, en);
	}

	static NewPcSystemLogic()
	{
		FeatureNames = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
		MergedTweaks = new Dictionary<string, string[]>(StringComparer.Ordinal)
		{
			["ads"] = new string[6] { "ad_id_off", "start_suggestions_off", "lockscreen_tips_off", "tips_off", "tailored_off", "settings_ads_off" },
			["snap"] = new string[2] { "snap_assist_off", "snap_layouts_hover_off" },
			["browser_ai"] = new string[7] { "edge_copilot_icon_off", "edge_ai_features_off", "edge_local_model_off", "chrome_genai_off", "chrome_ai_writing_off", "chrome_local_model_off", "firefox_genai_off" }
		};
		Forbidden = new string[10] { "defender", "smartscreen", "uac", "enablelua", "consentprompt", "firewall", "vbs", "deviceguard", "hypervisor", "windowsupdate" };
		F("no_web_search", "Kết quả web (Bing) trong tìm kiếm Start", "Web (Bing) results in Start search");
		F("taskbar_no_taskview", "Nút Task View trên thanh tác vụ", "Task View button on the taskbar");
		F("snap_assist_off", "Gợi ý cửa sổ ghép kèm khi Snap (Snap Assist)", "Snap Assist suggestions");
		F("snap_layouts_hover_off", "Bảng bố cục Snap khi rê chuột vào nút phóng to", "Snap layouts when hovering over maximize");
		F("widgets_off", "Widgets (tin tức, thời tiết)", "Widgets (news, weather)");
		F("mouse_accel_off", "Tăng tốc chuột (Enhance pointer precision)", "Mouse acceleration (Enhance pointer precision)");
		F("ad_id_off", "Mã quảng cáo (Advertising ID)", "Advertising ID");
		F("start_suggestions_off", "Quảng cáo và ứng dụng gợi ý trong Start", "Ads and suggested apps in Start");
		F("lockscreen_tips_off", "Mẹo và quảng cáo trên màn hình khóa", "Tips and ads on the lock screen");
		F("tips_off", "Thông báo mẹo và gợi ý của Windows", "Windows tips and suggestions notifications");
		F("tailored_off", "Trải nghiệm cá nhân hóa theo dữ liệu chẩn đoán", "Tailored experiences from diagnostic data");
		F("copilot_off", "Copilot tích hợp trong Windows", "Built-in Windows Copilot");
		F("recall_off", "Lưu ảnh chụp màn hình cho Recall", "Recall screen snapshots");
		F("click_to_do_off", "Click to Do (AI phân tích nội dung màn hình)", "Click to Do (AI analysis of on-screen content)");
		F("ink_typing_off", "Tự học chữ viết tay và gõ phím", "Automatic learning of handwriting and typing");
		F("search_highlights_off", "Điểm nổi bật tìm kiếm", "Search highlights");
		F("start_account_notif_off", "Thông báo liên quan tài khoản trong Start", "Account-related notifications in Start");
		F("background_apps_off", "Ứng dụng Store chạy nền", "Store apps running in the background");
		F("edge_background_off", "Edge chạy sẵn và chạy nền (Startup boost)", "Edge Startup boost and background running");
		F("settings_ads_off", "Nội dung gợi ý trong ứng dụng Cài đặt", "Suggested content in the Settings app");
		F("start_recent_off", "Tệp mở gần đây trong Start và Jump List", "Recent files in Start and Jump Lists");
		F("activity_off", "Lịch sử hoạt động (Activity History)", "Activity History");
		F("delivery_lan_off", "Chia sẻ bản cập nhật với máy khác (Delivery Optimization)", "Sharing updates with other PCs (Delivery Optimization)");
		F("autoplay_off", "AutoPlay / AutoRun khi cắm USB, thẻ nhớ, đĩa", "AutoPlay / AutoRun for USB drives, cards and discs");
		F("first_logon_anim_off", "Hoạt ảnh ở lần đăng nhập đầu tiên", "First sign-in animation");
		F("location_off", "Dịch vụ vị trí", "Location service");
		F("smb1_off", "Giao thức chia sẻ tệp cũ SMB1", "Legacy SMB1 file sharing");
		F("ps2_off", "Windows PowerShell 2.0 (bản cũ)", "Windows PowerShell 2.0 (legacy)");
		F("media_sharing_off", "Chia sẻ thư viện media qua mạng (WMPNetworkSvc)", "Network media library sharing (WMPNetworkSvc)");
		F("transparency_off", "Hiệu ứng trong suốt", "Transparency effects");
		F("sticky_keys_off", "Hộp hỏi Sticky Keys khi nhấn Shift 5 lần", "Sticky Keys prompt after pressing Shift 5 times");
		F("edge_copilot_icon_off", "Edge: biểu tượng Copilot trên thanh công cụ", "Edge: Copilot icon on the toolbar");
		F("edge_ai_features_off", "Edge: tìm lịch sử bằng AI và tạo chủ đề bằng AI", "Edge: AI history search and AI-generated themes");
		F("edge_local_model_off", "Edge: tải mô hình AI chạy trên máy", "Edge: on-device AI model download");
		F("chrome_genai_off", "Chrome: AI tạo sinh và Gemini", "Chrome: generative AI and Gemini");
		F("chrome_ai_writing_off", "Chrome: \"Help me write\" và tạo chủ đề bằng AI", "Chrome: \"Help me write\" and AI-generated themes");
		F("chrome_local_model_off", "Chrome: tải mô hình AI chạy trên máy", "Chrome: on-device AI model download");
		F("firefox_genai_off", "Firefox: AI tạo sinh (chatbot thanh bên, xem trước liên kết, gợi ý nhóm thẻ)", "Firefox: generative AI (sidebar chatbot, link previews, tab group suggestions)");
		F("ads", "Quảng cáo và gợi ý của Windows", "Windows ads and suggestions");
		F("snap", "Gợi ý và bảng bố cục khi ghép cửa sổ (Snap)", "Snap suggestions and layouts");
		F("browser_ai", "Tính năng AI trong trình duyệt (Edge, Chrome, Firefox)", "AI features in browsers (Edge, Chrome, Firefox)");
	}

	public static bool FeatureOff(string taskId)
	{
		if (taskId != null && taskId.StartsWith("tweak:", StringComparison.Ordinal))
		{
			return FeatureNames.ContainsKey(taskId.Substring("tweak:".Length));
		}
		return false;
	}

	public static (string Vi, string En) FeatureName(TweakLogic.Tweak t)
	{
		if (!FeatureNames.TryGetValue(t.Id, out (string, string) value))
		{
			return (Vi: t.Vi, En: t.En);
		}
		return value;
	}

	public static (string Vi, string En) CardName(string id, IReadOnlyList<TweakLogic.Tweak> members)
	{
		if (members.Count != 1 || !("tweak:" + members[0].Id == id))
		{
			return FeatureNames[id.Substring("tweak:".Length)];
		}
		return FeatureName(members[0]);
	}

	public static void MigrateWant(string taskId, IDictionary<string, string> opt)
	{
		if (opt == null || !FeatureOff(taskId) || opt.ContainsKey("sem"))
		{
			return;
		}
		if (opt.TryGetValue("want", out var value))
		{
			if (value == "on")
			{
				opt["want"] = "off";
			}
			else
			{
				if (!(value == "off"))
				{
					return;
				}
				opt["want"] = "on";
			}
		}
		opt["sem"] = "x";
	}

	public static bool PersistOption(string key)
	{
		if (!string.Equals(key, "wingetId", StringComparison.OrdinalIgnoreCase))
		{
			return !string.Equals(key, "alreadyMet", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static string MergedId(string id)
	{
		bool flag;
		switch (id)
		{
		case "bl:autoencrypt":
		case "bl:usb":
		case "bl:menu":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return "bitlocker:os";
		}
		if (id != null && id.StartsWith("tweak:", StringComparison.Ordinal))
		{
			string value = id.Substring("tweak:".Length);
			foreach (KeyValuePair<string, string[]> mergedTweak in MergedTweaks)
			{
				if (Array.IndexOf(mergedTweak.Value, value) >= 0)
				{
					return "tweak:" + mergedTweak.Key;
				}
			}
		}
		return id;
	}

	public static IReadOnlyList<(string Id, IReadOnlyList<TweakLogic.Tweak> Members)> TweakCards()
	{
		return _tweakCards ?? (_tweakCards = BuildTweakCards());
	}

	private static IReadOnlyList<(string Id, IReadOnlyList<TweakLogic.Tweak> Members)> BuildTweakCards()
	{
		List<(string, IReadOnlyList<TweakLogic.Tweak>)> list = new List<(string, IReadOnlyList<TweakLogic.Tweak>)>();
		IReadOnlyList<TweakLogic.Tweak> readOnlyList = AllowedTweaks();
		foreach (TweakLogic.Tweak item3 in readOnlyList)
		{
			string id = MergedId("tweak:" + item3.Id);
			if (list.Any(((string, IReadOnlyList<TweakLogic.Tweak>) x) => x.Item1 == id))
			{
				continue;
			}
			string item = id;
			IReadOnlyList<TweakLogic.Tweak> item2;
			if (!(id == "tweak:" + item3.Id))
			{
				IReadOnlyList<TweakLogic.Tweak> readOnlyList2 = readOnlyList.Where((TweakLogic.Tweak x) => MergedId("tweak:" + x.Id) == id).ToList();
				item2 = readOnlyList2;
			}
			else
			{
				IReadOnlyList<TweakLogic.Tweak> readOnlyList2 = new TweakLogic.Tweak[1] { item3 };
				item2 = readOnlyList2;
			}
			list.Add((item, item2));
		}
		return list;
	}

	public static IReadOnlyList<TweakLogic.Tweak> TweaksOf(NewPcTask t)
	{
		IReadOnlyList<TweakLogic.Tweak> readOnlyList;
		if (t != null)
		{
			readOnlyList = TweakCards().FirstOrDefault(((string Id, IReadOnlyList<TweakLogic.Tweak> Members) c) => c.Id == t.Id).Members;
			if (readOnlyList == null)
			{
				return Array.Empty<TweakLogic.Tweak>();
			}
		}
		else
		{
			IReadOnlyList<TweakLogic.Tweak> readOnlyList2 = Array.Empty<TweakLogic.Tweak>();
			readOnlyList = readOnlyList2;
		}
		return readOnlyList;
	}

	public static string MergedWant(string cardId, IEnumerable<string> savedIds, Func<string, IDictionary<string, string>> oldOptions)
	{
		string text = null;
		foreach (string item in (savedIds ?? Enumerable.Empty<string>()).Where((string x) => !string.Equals(x, cardId, StringComparison.OrdinalIgnoreCase) && MergedId(x) == cardId))
		{
			Dictionary<string, string> dictionary = new Dictionary<string, string>(oldOptions?.Invoke(item) ?? new Dictionary<string, string>());
			MigrateWant(item, dictionary);
			string text2;
			if (dictionary.TryGetValue("want", out var value))
			{
				text2 = value;
			}
			else
			{
				text2 = (FeatureOff(item) ? "off" : "on");
			}
			if ((text2 == "on" || text2 == "off") ? true : false)
			{
				text = ((text == "off") ? "off" : text2);
			}
		}
		return text;
	}

	public static NewPcResult CombineParts(IReadOnlyList<(string Vi, string En, NewPcResult R)> parts)
	{
		if (parts == null || parts.Count == 0)
		{
			return new NewPcResult(NewPcState.Unsupported, "Máy này không có mục này", "Not available on this PC");
		}
		if (parts.Count == 1)
		{
			return parts[0].R;
		}
		NewPcState[] source = new NewPcState[7]
		{
			NewPcState.Failed,
			NewPcState.NeedsAction,
			NewPcState.Waiting,
			NewPcState.NeedsReboot,
			NewPcState.Success,
			NewPcState.Present,
			NewPcState.Unsupported
		};
		NewPcState worst = source.FirstOrDefault((NewPcState s) => parts.Any(((string Vi, string En, NewPcResult R) p) => p.R.State == s), parts[0].R.State);
		List<(string Vi, string En, NewPcResult R)> hit = parts.Where(((string Vi, string En, NewPcResult R) p) => p.R.State == worst).ToList();
		if (worst == NewPcState.Success)
		{
			return new NewPcResult(worst, $"Đã đổi {hit.Count} mục, đọc lại khớp", $"Changed {hit.Count} items, read-back matches");
		}
		if (worst == NewPcState.Present)
		{
			return new NewPcResult(worst, "Đã đúng sẵn", "Already as chosen");
		}
		return new NewPcResult(worst, Join(((string Vi, string En, NewPcResult R) p) => (p.R.ReasonVi.Length <= 0) ? p.Vi : (p.Vi + ": " + p.R.ReasonVi)), Join(((string Vi, string En, NewPcResult R) p) => (p.R.ReasonEn.Length <= 0) ? p.En : (p.En + ": " + p.R.ReasonEn)));
		string Join(Func<(string Vi, string En, NewPcResult R), string> f)
		{
			return string.Join("; ", hit.Select(f));
		}
	}

	public static bool PartsSatisfied(IReadOnlyList<TogglePart> parts, bool wantOn)
	{
		if (!wantOn)
		{
			return parts.All((TogglePart p) => !p.On);
		}
		return parts.Where((TogglePart p) => p.CanOn).All((TogglePart p) => p.On);
	}

	public static bool? PartsNow(IReadOnlyList<TogglePart> parts)
	{
		if (!parts.All((TogglePart p) => p.On))
		{
			if (!parts.All((TogglePart p) => !p.On))
			{
				return null;
			}
			return false;
		}
		return true;
	}

	public static (string Vi, string En) PartsLine(IReadOnlyList<TogglePart> parts)
	{
		bool? flag = PartsNow(parts);
		if (flag == true)
		{
			return Bi("Hiện tại: Đang bật", "Now: On");
		}
		if (flag == false)
		{
			return Bi("Hiện tại: Đang tắt", "Now: Off");
		}
		List<TogglePart> list = parts.Where((TogglePart p) => p.On).ToList();
		string value = string.Join(", ", list.Select((TogglePart p) => p.Vi));
		string value2 = string.Join(", ", list.Select((TogglePart p) => p.En));
		return (Vi: $"Hiện tại: Bật một phần ({list.Count}/{parts.Count}) — đang bật: {value}", En: $"Now: Partly on ({list.Count}/{parts.Count}) — on: {value2}");
	}

	public static BlVolume OsVolume(IEnumerable<BlVolume> volumes, string systemDrive)
	{
		List<BlVolume> source = (volumes ?? Enumerable.Empty<BlVolume>()).Where((BlVolume v) => v != null && !string.IsNullOrEmpty(v.Drive)).ToList();
		string sd = (systemDrive ?? "").Trim().TrimEnd('\\');
		return source.FirstOrDefault((BlVolume v) => v.VolumeType == 0 && string.Equals(v.Drive.TrimEnd('\\'), sd, StringComparison.OrdinalIgnoreCase)) ?? source.FirstOrDefault((BlVolume v) => v.VolumeType == 0);
	}

	public static int DecryptedPercent(BlVolume v)
	{
		if (v != null && !(v.Percent < 0.0))
		{
			return (int)Math.Round(100.0 - Math.Max(0.0, Math.Min(100.0, v.Percent)));
		}
		return -1;
	}

	private static (string Vi, string En) DriveStateName(BitLockerLogic.DriveState s)
	{
		return s switch
		{
			BitLockerLogic.DriveState.Off => Bi("đã giải mã", "decrypted"), 
			BitLockerLogic.DriveState.Encrypted => Bi("đã mã hóa", "encrypted"), 
			BitLockerLogic.DriveState.Encrypting => Bi("đang mã hóa", "encrypting"), 
			BitLockerLogic.DriveState.Decrypting => Bi("đang giải mã", "decrypting"), 
			BitLockerLogic.DriveState.EncryptPaused => Bi("mã hóa đang tạm dừng", "encryption paused"), 
			BitLockerLogic.DriveState.DecryptPaused => Bi("giải mã đang tạm dừng", "decryption paused"), 
			BitLockerLogic.DriveState.Locked => Bi("đang khóa", "locked"), 
			_ => Bi("không rõ", "unknown"), 
		};
	}

	private static NewPcResult Decrypting(BlVolume os)
	{
		int num = DecryptedPercent(os);
		if (num < 0)
		{
			return new NewPcResult(NewPcState.Waiting, "Đang giải mã ổ " + os.Drive, "Decrypting drive " + os.Drive);
		}
		return new NewPcResult(NewPcState.Waiting, $"Đang giải mã ổ {os.Drive} ({num} %)", $"Decrypting drive {os.Drive} ({num} %)");
	}

	public static NewPcResult BitLockerPrecheck(bool admin, bool scanOk, bool managed, BlVolume os)
	{
		if (!admin)
		{
			return new NewPcResult(NewPcState.Unsupported, "Cần chạy CA05 bằng quyền quản trị để đọc / tắt BitLocker", "Run CA05 as Administrator to read or turn off BitLocker");
		}
		if (!scanOk)
		{
			return new NewPcResult(NewPcState.Unsupported, "Không đọc được BitLocker (Windows Home hoặc dịch vụ BitLocker không có)", "Could not read BitLocker (Windows Home or the BitLocker service is unavailable)");
		}
		if (os == null)
		{
			return new NewPcResult(NewPcState.Unsupported, "Không thấy ổ Windows trong danh sách BitLocker", "The Windows drive is not in the BitLocker list");
		}
		BitLockerLogic.DriveState driveState = BitLockerLogic.StateOf(os);
		if (driveState == BitLockerLogic.DriveState.Off)
		{
			return new NewPcResult(NewPcState.Present, "ổ " + os.Drive + " đã giải mã", "drive " + os.Drive + " is decrypted");
		}
		NewPcResult? newPcResult = BitLockerUserProtected(os);
		if (newPcResult.HasValue)
		{
			return newPcResult.GetValueOrDefault();
		}
		if (managed)
		{
			return new NewPcResult(NewPcState.Unsupported, "Máy do tổ chức quản lý (domain / MDM): giữ BitLocker theo chính sách", "This PC is managed by an organization (domain / MDM): BitLocker is left to policy");
		}
		return driveState switch
		{
			BitLockerLogic.DriveState.Decrypting => Decrypting(os), 
			BitLockerLogic.DriveState.Locked => new NewPcResult(NewPcState.NeedsAction, "Ổ " + os.Drive + " đang khóa: mở khóa ở trang BitLocker trước", "Drive " + os.Drive + " is locked: unlock it on the BitLocker page first"), 
			BitLockerLogic.DriveState.Unknown => new NewPcResult(NewPcState.NeedsAction, "Không rõ trạng thái BitLocker ổ " + os.Drive + ": kiểm tra ở trang BitLocker", "BitLocker status of drive " + os.Drive + " is unknown: check the BitLocker page"), 
			_ => new NewPcResult(NewPcState.Pending), 
		};
	}

	public static NewPcResult? BitLockerUserProtected(BlVolume os)
	{
		if (os == null || BitLockerLogic.IsFullyOff(os))
		{
			return null;
		}
		(string, string)? tuple = BitLockerProtectors.NewPcKeepReason(os.Drive, os.Protectors);
		if (tuple.HasValue)
		{
			(string, string) valueOrDefault = tuple.GetValueOrDefault();
			return new NewPcResult(NewPcState.Present, valueOrDefault.Item1, valueOrDefault.Item2);
		}
		return null;
	}

	public static NewPcResult? BitLockerPowerGate(bool hasBattery, bool onAc)
	{
		if (!hasBattery || onAc)
		{
			return null;
		}
		return new NewPcResult(NewPcState.NeedsAction, "Máy đang chạy pin: cắm sạc rồi bấm thử lại", "Running on battery: plug in the charger, then retry");
	}

	public static NewPcResult BitLockerAfterStart(BlVolume osAfter, bool commandOk, string commandMessage)
	{
		string text = (commandMessage ?? "").Trim();
		if (osAfter == null)
		{
			return new NewPcResult(NewPcState.Failed, "Không đọc lại được trạng thái BitLocker ổ Windows", "Could not read back the BitLocker status of the Windows drive");
		}
		BitLockerLogic.DriveState driveState = BitLockerLogic.StateOf(osAfter);
		switch (driveState)
		{
		case BitLockerLogic.DriveState.Off:
			return new NewPcResult(NewPcState.Success, "Ổ " + osAfter.Drive + " đã giải mã xong", "Drive " + osAfter.Drive + " is fully decrypted");
		case BitLockerLogic.DriveState.Decrypting:
			return Decrypting(osAfter);
		default:
		{
			if (!commandOk)
			{
				return new NewPcResult(NewPcState.Failed, "Windows không bắt đầu giải mã: " + text, "Windows did not start decryption: " + text);
			}
			(string, string) tuple = DriveStateName(driveState);
			return new NewPcResult(NewPcState.Failed, $"Đọc lại chưa thấy Windows giải mã ổ {osAfter.Drive} (đang {tuple.Item1})", $"Read-back does not show drive {osAfter.Drive} decrypting (currently {tuple.Item2})");
		}
		}
	}

	public static (string Vi, string En) BitLockerDetail(BlVolume os, bool managed, bool hasBattery, bool onAc, bool dataAutoUnlock)
	{
		string text = os?.Drive ?? "?";
		(string, string) tuple = DriveStateName(BitLockerLogic.StateOf(os));
		(string, string) tuple2 = os?.Protection switch
		{
			1 => Bi("bảo vệ bật", "protection on"), 
			0 => Bi("bảo vệ tắt", "protection off"), 
			_ => Bi("bảo vệ không rõ", "protection unknown"), 
		};
		long num = ((os != null && os.Percent >= 0.0) ? ((long)Math.Round(os.Percent)) : (-1));
		(string, string) tuple3 = ((num >= 0) ? Bi($" · đã mã hóa {num} %", $" · {num} % encrypted") : Bi("", ""));
		(string, string) tuple4 = (managed ? Bi("do tổ chức quản lý", "managed by an organization") : Bi("không do tổ chức quản lý", "not managed by an organization"));
		(string, string) tuple5;
		if (hasBattery)
		{
			tuple5 = (onAc ? Bi("đang cắm sạc", "plugged in") : Bi("đang chạy pin, cần cắm sạc", "on battery, plug in the charger"));
		}
		else
		{
			tuple5 = Bi("dùng nguồn trực tiếp", "on mains power");
		}
		(string, string) tuple6 = Bi("Tác động: giải mã toàn bộ ổ " + text + " chạy nền (có thể vài giờ, máy vẫn dùng được), giữ máy cắm sạc. Không đụng ổ dữ liệu. Bật lại BitLocker phải mã hóa lại và có khóa khôi phục mới theo Windows, không hoàn tác tức thì.", "Impact: fully decrypts drive " + text + " in the background (may take hours, the PC stays usable); keep it plugged in. Data drives are not touched. Turning BitLocker back on means re-encrypting with a new Windows recovery key; there is no instant undo.");
		(string, string) tuple7 = (dataAutoUnlock ? Bi(" Ổ dữ liệu đang tự mở khóa bằng ổ Windows sẽ phải mở khóa thủ công.", " Data drives that auto-unlock with the Windows drive will need a manual unlock.") : Bi("", ""));
		(string, string) tuple8 = Bi("Ổ Windows " + text, "Windows drive " + text);
		return (Vi: $"{tuple8.Item1} · {tuple2.Item1} · {tuple.Item1}{tuple3.Item1} · {tuple4.Item1} · {tuple5.Item1}\n{tuple6.Item1}{tuple7.Item1}", En: $"{tuple8.Item2} · {tuple2.Item2} · {tuple.Item2}{tuple3.Item2} · {tuple4.Item2} · {tuple5.Item2}\n{tuple6.Item2}{tuple7.Item2}");
	}

	private static (string Vi, string En) Bi(string vi, string en)
	{
		return (Vi: vi, En: en);
	}

	public static bool AllowStore(NewPcTask t)
	{
		if (t != null && t.Options.TryGetValue("allowStore", out var value))
		{
			return value != "0";
		}
		return true;
	}

	public static (string Vi, string En) WuImpact(bool allowStore)
	{
		if (!allowStore)
		{
			return Bi("Chế độ chặn cứng (không phải tạm dừng có thời hạn): dừng cả Windows Update lẫn Microsoft Store — không tải / cập nhật ứng dụng Store được đến khi bạn bật lại ở Công cụ → Windows Update.", "Hard block mode (not a timed pause): stops both Windows Update and Microsoft Store — Store apps cannot be downloaded or updated until you turn it back on in Tools → Windows Update.");
		}
		return Bi("Chế độ chặn (không phải tạm dừng có thời hạn): máy không tự nhận bản vá bảo mật và driver qua Windows Update đến khi bạn bật lại ở Công cụ → Windows Update. Microsoft Store vẫn tải và cập nhật ứng dụng.", "Block mode (not a timed pause): the PC stops getting security patches and drivers from Windows Update until you turn it back on in Tools → Windows Update. Microsoft Store can still download and update apps.");
	}

	public static NewPcResult WuPrecheck(bool admin, bool managed, bool allowStore, bool hardBlocked, bool storeFriendlyBlocked)
	{
		if (!admin)
		{
			return new NewPcResult(NewPcState.Unsupported, "Cần chạy CA05 bằng quyền quản trị để chặn Windows Update", "Run CA05 as Administrator to block Windows Update");
		}
		if (managed)
		{
			return new NewPcResult(NewPcState.Unsupported, "Máy do tổ chức quản lý (domain / MDM / WSUS): giữ Windows Update theo chính sách", "This PC is managed by an organization (domain / MDM / WSUS): Windows Update is left to policy");
		}
		if (allowStore ? storeFriendlyBlocked : hardBlocked)
		{
			if (!allowStore)
			{
				return new NewPcResult(NewPcState.Present, "chặn cứng cả Microsoft Store", "Microsoft Store is hard-blocked too");
			}
			return new NewPcResult(NewPcState.Present, "Microsoft Store vẫn dùng được", "Microsoft Store still works");
		}
		return new NewPcResult(NewPcState.Pending);
	}

	public static (string Vi, string En) WuStateLine(bool known, bool hardBlocked, bool storeFriendlyBlocked, bool selected, bool allowStore)
	{
		(string, string) tuple;
		if (known)
		{
			if (hardBlocked)
			{
				tuple = Bi("Hiện tại trên máy: đã chặn cứng cả Microsoft Store", "On this PC now: hard-blocked, including Microsoft Store");
			}
			else
			{
				tuple = (storeFriendlyBlocked ? Bi("Hiện tại trên máy: đã chặn, Microsoft Store vẫn dùng được", "On this PC now: blocked, Microsoft Store still works") : Bi("Hiện tại trên máy: Windows Update đang bật", "On this PC now: Windows Update is on"));
			}
		}
		else
		{
			tuple = Bi("Hiện tại trên máy: chưa đọc được (cần quyền quản trị)", "On this PC now: not read yet (needs Administrator)");
		}
		bool flag = (allowStore ? storeFriendlyBlocked : hardBlocked);
		(string, string) tuple2;
		if (selected)
		{
			if (known & flag)
			{
				tuple2 = Bi("Kế hoạch: giữ nguyên, máy đã đúng chế độ đã chọn", "Plan: keep it, the PC is already in the chosen mode");
			}
			else
			{
				tuple2 = (allowStore ? Bi("Kế hoạch: chặn Windows Update, giữ Microsoft Store (sau cùng)", "Plan: block Windows Update, keep Microsoft Store (last)") : Bi("Kế hoạch: chặn cứng cả Microsoft Store (sau cùng)", "Plan: hard-block, including Microsoft Store (last)"));
			}
		}
		else
		{
			tuple2 = Bi("Kế hoạch: không đổi Windows Update", "Plan: leave Windows Update as it is");
		}
		return (Vi: tuple.Item1 + " · " + tuple2.Item1, En: tuple.Item2 + " · " + tuple2.Item2);
	}

	public static (string Vi, string En) WuGuardLine(bool known, bool guardOn, bool selected)
	{
		if (!known)
		{
			return (Vi: "", En: "");
		}
		if (guardOn)
		{
			return Bi("Guard (tự giữ chặn) đang bật từ Công cụ: CA05 tự áp lại chặn mỗi 30 phút", "Guard (keeps the block) is on from Tools: CA05 re-applies the block every 30 minutes");
		}
		if (!selected)
		{
			return (Vi: "", En: "");
		}
		return Bi("Thiết lập máy mới không bật Guard: Windows có thể tự mở lại Update sau bản cập nhật lớn. Muốn giữ chặn lâu dài, bật trong Công cụ → Windows Update", "New PC Setup does not turn on Guard: Windows may turn Update back on after a major update. To keep the block long-term, turn it on in Tools → Windows Update");
	}

	public static NewPcResult WuVerify(bool allowStore, bool hardBlocked, bool storeFriendlyBlocked, bool hardPartial)
	{
		if (allowStore & storeFriendlyBlocked)
		{
			return new NewPcResult(NewPcState.Success, "Đã xác minh: chặn Windows Update, Microsoft Store vẫn dùng được", "Verified: Windows Update blocked, Microsoft Store still works");
		}
		if (!allowStore & hardBlocked)
		{
			return new NewPcResult(NewPcState.Success, "Đã xác minh: chặn cứng cả Windows Update và Microsoft Store", "Verified: Windows Update and Microsoft Store hard-blocked");
		}
		if (hardBlocked)
		{
			return new NewPcResult(NewPcState.Failed, "Đọc lại: đang chặn cứng cả Microsoft Store, khác chế độ đã chọn", "Read-back: Microsoft Store is hard-blocked too, not the chosen mode");
		}
		if (storeFriendlyBlocked)
		{
			return new NewPcResult(NewPcState.Failed, "Đọc lại: Microsoft Store vẫn mở, chưa đạt chặn cứng đã chọn", "Read-back: Microsoft Store is still open, the chosen hard block was not reached");
		}
		if (hardPartial)
		{
			return new NewPcResult(NewPcState.Failed, "Đọc lại: chỉ chặn được một phần (có thể bị chính sách hoặc phần mềm khác ghi đè)", "Read-back: only partly blocked (a policy or other software may override it)");
		}
		return new NewPcResult(NewPcState.Failed, "Đọc lại: Windows Update chưa bị chặn", "Read-back: Windows Update is not blocked");
	}

	public static NewPcResult? PostInstallGate(IEnumerable<NewPcTask> tasks, bool rebootBlocks = true)
	{
		List<NewPcTask> list = (tasks ?? Enumerable.Empty<NewPcTask>()).Where((NewPcTask t) =>
		{
			bool flag = t != null && t.Selected && !t.IsGroup;
			if (flag)
			{
				NewPcStage stage = t.Stage;
				bool flag2 = (uint)(stage - 1) <= 1u;
				flag = flag2;
			}
			bool flag3 = flag;
			if (flag3)
			{
				NewPcState state = t.State;
				bool flag2 = ((state == NewPcState.Running || state == NewPcState.Waiting) ? true : false);
				flag3 = flag2 || (rebootBlocks && t.State == NewPcState.NeedsReboot);
			}
			return flag3;
		}).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		int count = list.Count;
		return list.Any((NewPcTask t) => t.State == NewPcState.NeedsReboot) ? new NewPcResult(NewPcState.Waiting, $"Chờ khởi động lại để hoàn tất phần cài ({count} mục)", $"Waiting for a restart to finish installing ({count} items)") : new NewPcResult(NewPcState.Waiting, $"Chờ phần cài phần mềm chạy xong ({count} mục)", $"Waiting for software installs to finish ({count} items)");
	}

	public static NewPcResult BatteryPrecheck(bool hasBattery, bool alreadyApplied)
	{
		if (!hasBattery)
		{
			return new NewPcResult(NewPcState.Unsupported, "Máy không có pin", "This PC has no battery");
		}
		if (alreadyApplied)
		{
			return new NewPcResult(NewPcState.Present, "Đang dùng đúng Chế độ 1: Tối ưu toàn diện", "Mode 1: Full optimization is already in effect");
		}
		return new NewPcResult(NewPcState.Pending);
	}

	public static bool BatteryRecommendedApplied(bool turboOffOnBattery, bool aggressivePluggedIn, int energySaverThresholdDc, bool lowBatteryOptimized)
	{
		return ((turboOffOnBattery & aggressivePluggedIn) && energySaverThresholdDc >= 100) & lowBatteryOptimized;
	}

	public static (string Vi, string En) BatteryImpact(string currentSummary, string boostPluggedIn, bool hibernateOff = false)
	{
		(string, string) tuple = BatteryCriticalText(20, hibernateOff);
		(string, string) result = Bi("Sau khi áp — Khi dùng pin: tắt Turbo Boost, Tiết kiệm pin luôn bật, báo pin yếu 25 % / dự trữ 24 % / " + tuple.Item1 + ". Khi cắm sạc: Turbo Boost Aggressive.\nHoàn tác: Công cụ → Nguồn & Pin → Khôi phục mặc định.", "After applying — On battery: Turbo Boost off, Energy Saver always on, low battery 25 % / reserve 24 % / " + tuple.Item2 + ". Plugged in: Turbo Boost Aggressive.\nUndo: Tools → Power & Battery → Restore defaults.");
		if (string.IsNullOrWhiteSpace(currentSummary))
		{
			return result;
		}
		(string, string) tuple2 = Bi("Hiện tại — " + currentSummary + " · Turbo khi cắm sạc: " + boostPluggedIn, "Now — " + currentSummary + " · Turbo plugged in: " + boostPluggedIn);
		return (Vi: tuple2.Item1 + "\n" + result.Item1, En: tuple2.Item2 + "\n" + result.Item2);
	}

	public static (string Vi, string En) BatteryCriticalText(int percent, bool hibernateOff)
	{
		if (!hibernateOff)
		{
			return Bi($"ngủ đông {percent} %", $"hibernate {percent} %");
		}
		return Bi($"tắt máy {percent} % (Ngủ đông đang để Tắt nên không bật lại)", $"shut down {percent} % (Hibernate is set to Off, so it is not turned back on)");
	}

	public static NewPcResult BatteryVerify(bool allStepsOk, bool appliedAfter, string failedSteps)
	{
		if (allStepsOk & appliedAfter)
		{
			return new NewPcResult(NewPcState.Success, "Đã xác minh thông số nguồn sau khi áp", "Power settings verified after applying");
		}
		if (appliedAfter)
		{
			return new NewPcResult(NewPcState.Success, "Đã xác minh thông số nguồn khớp Chế độ 1 (có bước báo lỗi nhưng đọc lại đã đúng)", "Power settings verified to match Mode 1 (a step reported an error, but the read-back is correct)");
		}
		if (allStepsOk)
		{
			return new NewPcResult(NewPcState.Failed, "Đọc lại thông số nguồn chưa khớp Chế độ 1", "Read-back power settings do not match Mode 1");
		}
		string text = (failedSteps ?? "").Trim();
		return new NewPcResult(NewPcState.Failed, "Có hạng mục lỗi: " + text, "Some steps failed: " + text);
	}

	public static NewPcResult BatteryVerify(bool allStepsOk, bool appliedAfter, (string Vi, string En) failedSteps)
	{
		NewPcResult result = BatteryVerify(allStepsOk, appliedAfter, "");
		if ((result.State != NewPcState.Failed) | allStepsOk)
		{
			return result;
		}
		string text = (failedSteps.Vi ?? "").Trim();
		string text2 = (failedSteps.En ?? "").Trim();
		return new NewPcResult(NewPcState.Failed, (text.Length > 0) ? ("Có hạng mục lỗi: " + text) : "Có hạng mục lỗi", (text2.Length > 0) ? ("Some steps failed: " + text2) : "Some steps failed");
	}

	public static bool BatteryCardUsable(IEnumerable<NewPcTask> modes)
	{
		return modes?.Any((NewPcTask m) =>
		{
			bool flag = m != null;
			if (flag)
			{
				bool flag2 = m.Plannable || m.Selected;
				if (!flag2)
				{
					NewPcState state = m.State;
					bool flag3 = ((state == NewPcState.Present || state == NewPcState.Success) ? true : false);
					flag2 = flag3;
				}
				flag = flag2;
			}
			return flag;
		}) ?? false;
	}

	public static string BatteryModeId(BatteryMode m)
	{
		return "battery:" + m switch
		{
			BatteryMode.EcoMax => "ecomax", 
			BatteryMode.Balanced => "balanced", 
			_ => "maxperf", 
		};
	}

	public static BatteryMode? BatteryModeOf(NewPcTask t)
	{
		foreach (BatteryMode value in Enum.GetValues(typeof(BatteryMode)))
		{
			if (t != null && t.Id == BatteryModeId(value))
			{
				return value;
			}
		}
		return null;
	}

	public static (string Vi, string En) BatteryModeName(BatteryMode m)
	{
		return m switch
		{
			BatteryMode.EcoMax => Bi("Chế độ 2: Siêu tiết kiệm & cực mát", "Mode 2: Eco Max (coolest, longest battery)"), 
			BatteryMode.Balanced => Bi("Chế độ 3: Cân bằng thông minh", "Mode 3: Smart balanced"), 
			_ => Bi("Chế độ 4: Hiệu năng tối đa", "Mode 4: Maximum performance"), 
		};
	}

	public static (string Vi, string En) BatteryModeBrief(BatteryMode? m)
	{
		return m switch
		{
			null => Bi("Dùng pin: êm, tự tiết kiệm pin. Cắm sạc: chạy hết tốc độ. Hợp với đa số người dùng.", "On battery: quiet, saves battery. Plugged in: full speed. Best for most people."), 
			BatteryMode.EcoMax => Bi("Cắm sạc cũng không tăng tốc: mát nhất, pin lâu nhất, chậm hơn khi làm việc nặng.", "No speed boost even when plugged in: coolest, longest battery, slower under heavy work."), 
			BatteryMode.Balanced => Bi("Dùng pin: chạy vừa phải, còn 30% thì tự tiết kiệm pin. Hợp văn phòng, học tập.", "On battery: moderate speed, saves battery from 30%. Good for office and study."), 
			_ => Bi("Luôn chạy hết tốc độ: nhanh nhất nhưng nóng, hao pin. Nên cắm sạc.", "Always full speed: fastest, but hotter and drains faster. Keep it plugged in."), 
		};
	}

	public static (string Vi, string En) BatteryModeTech(BatteryMode? m, bool hibernateOff = false)
	{
		BatteryPowerService.BatteryModePreset batteryModePreset;
		if (m.HasValue)
		{
			BatteryMode valueOrDefault = m.GetValueOrDefault();
			batteryModePreset = BatteryPowerService.PreviewMode(valueOrDefault);
		}
		else
		{
			batteryModePreset = new BatteryPowerService.BatteryModePreset(ProcessorBoostMode.Disabled, ProcessorBoostMode.Aggressive, 100, LowerBrightness: true, 25, 24, 20, UltimatePerformance: false);
		}
		BatteryPowerService.BatteryModePreset batteryModePreset2 = batteryModePreset;
		(string Vi, string En) tuple = BatteryPowerService.BoostLabel(batteryModePreset2.BoostDc);
		string item = tuple.Vi;
		string item2 = tuple.En;
		(string Vi, string En) tuple2 = BatteryPowerService.BoostLabel(batteryModePreset2.BoostAc);
		string item3 = tuple2.Vi;
		string item4 = tuple2.En;
		int energySaverDc = batteryModePreset2.EnergySaverDc;
		(string, string) tuple3;
		if (energySaverDc >= 100)
		{
			tuple3 = Bi("luôn bật", "always on");
		}
		else
		{
			tuple3 = ((energySaverDc <= 0) ? Bi("tắt", "off") : Bi($"bật khi còn {energySaverDc}%", $"on at {energySaverDc}%"));
		}
		if (batteryModePreset2.LowerBrightness && energySaverDc > 0)
		{
			tuple3 = Bi(tuple3.Item1 + ", giảm độ sáng", tuple3.Item2 + ", dims the screen");
		}
		(string, string) tuple4 = (hibernateOff ? Bi($"{batteryModePreset2.CriticalPercent}% tự tắt máy (Ngủ đông đang để Tắt)", $"{batteryModePreset2.CriticalPercent}% shut down (Hibernate is set to Off)") : Bi($"{batteryModePreset2.CriticalPercent}% tự ngủ đông (Hibernate)", $"{batteryModePreset2.CriticalPercent}% hibernate"));
		(string, string) result = Bi($"Chi tiết kỹ thuật\nTurbo CPU khi dùng pin: {item}\nTurbo CPU khi cắm sạc: {item3}\nTiết kiệm pin (Energy Saver): {tuple3.Item1}\nBáo pin yếu {batteryModePreset2.LowPercent}% · dự trữ {batteryModePreset2.ReservePercent}% · {tuple4.Item1}", $"Technical details\nCPU Turbo on battery: {item2}\nCPU Turbo plugged in: {item4}\nEnergy Saver: {tuple3.Item2}\nLow battery {batteryModePreset2.LowPercent}% · reserve {batteryModePreset2.ReservePercent}% · {tuple4.Item2}");
		if (batteryModePreset2.UltimatePerformance)
		{
			result = Bi(result.Item1 + "\nBật gói nguồn Ultimate Performance", result.Item2 + "\nTurns on the Ultimate Performance power plan");
		}
		return result;
	}

	public static (string Vi, string En) BatteryModeSpec(BatteryMode? m, bool hibernateOff = false)
	{
		(string, string) tuple = BatteryModeTech(m, hibernateOff);
		return (Vi: Line(tuple.Item1), En: Line(tuple.Item2));
		static string Line(string s)
		{
			return string.Join(" · ", s.Split('\n').Skip(1));
		}
	}

	public static string BatteryHelpKey(BatteryMode? m)
	{
		return m switch
		{
			null => "tools.saver.rec", 
			BatteryMode.EcoMax => "tools.saver.eco", 
			BatteryMode.Balanced => "tools.saver.bal", 
			_ => "tools.saver.perf", 
		};
	}

	public static (string Vi, string En) BatteryModeDetail(BatteryMode? m)
	{
		HelpEntry helpEntry = HelpCatalog.Get(BatteryHelpKey(m));
		string text = helpEntry?.Tech.Vi ?? "";
		string text2 = helpEntry?.Tech.En ?? "";
		text += "\nHoàn tác: Công cụ → Nguồn & Pin → Khôi phục mặc định.";
		text2 += "\nUndo: Tools → Power & Battery → Restore defaults.";
		return (Vi: text, En: text2);
	}

	public static string ShortNote(string note)
	{
		string[] array = (note ?? "").Split(new string[1] { ". " }, StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].Trim().TrimEnd('.');
			if (text.Length != 0 && text.IndexOf("Administrator", StringComparison.OrdinalIgnoreCase) < 0)
			{
				return text + ".";
			}
		}
		return "";
	}

	public static bool DropUnchanged(NewPcTask t)
	{
		if (t == null || !t.Selected || t.State != NewPcState.Present)
		{
			return false;
		}
		t.Selected = false;
		return true;
	}

	public static List<string> ForgetAfterRun(IEnumerable<NewPcTask> job)
	{
		return (from t in job
			where t.Id.StartsWith("battery:", StringComparison.Ordinal) && !t.WantOn && t.State == NewPcState.Success
			select t.Id).ToList();
	}

	public static List<NewPcTask> BatteryExclusive(IEnumerable<NewPcTask> tasks, NewPcTask picked)
	{
		List<NewPcTask> list = new List<NewPcTask>();
		if (picked == null || !picked.Selected || !picked.Id.StartsWith("battery:", StringComparison.Ordinal))
		{
			return list;
		}
		foreach (NewPcTask item in tasks ?? Enumerable.Empty<NewPcTask>())
		{
			if (item != picked && item.Selected && item.Id.StartsWith("battery:", StringComparison.Ordinal))
			{
				item.Selected = false;
				list.Add(item);
			}
		}
		return list;
	}

	public static (string Vi, string En) BatteryModeImpact(BatteryMode m, string currentSummary, bool hibernateOff = false)
	{
		BatteryPowerService.BatteryModePreset batteryModePreset = BatteryPowerService.PreviewMode(m);
		(string, string) tuple = BatteryPowerService.BoostLabel(batteryModePreset.BoostDc);
		(string, string) tuple2 = BatteryPowerService.BoostLabel(batteryModePreset.BoostAc);
		(string, string) tuple3;
		if (batteryModePreset.EnergySaverDc >= 100)
		{
			tuple3 = Bi("Tiết kiệm pin luôn bật", "Energy Saver always on");
		}
		else
		{
			tuple3 = ((batteryModePreset.EnergySaverDc <= 0) ? Bi("Tiết kiệm pin tắt", "Energy Saver off") : Bi($"Tiết kiệm pin tự bật ở {batteryModePreset.EnergySaverDc} %", $"Energy Saver turns on at {batteryModePreset.EnergySaverDc} %"));
		}
		(string, string) tuple4 = BatteryCriticalText(batteryModePreset.CriticalPercent, hibernateOff);
		(string, string) tuple5 = Bi($"Sau khi áp — Khi dùng pin (DC): Turbo {tuple.Item1}, {tuple3.Item1}, báo pin yếu {batteryModePreset.LowPercent} % / dự trữ {batteryModePreset.ReservePercent} % / {tuple4.Item1}. Khi cắm sạc (AC): Turbo {tuple2.Item1}.", $"After applying — On battery (DC): Turbo {tuple.Item2}, {tuple3.Item2}, low battery {batteryModePreset.LowPercent} % / reserve {batteryModePreset.ReservePercent} % / {tuple4.Item2}. Plugged in (AC): Turbo {tuple2.Item2}.");
		(string, string) tuple6 = (batteryModePreset.UltimatePerformance ? Bi("\nBật gói nguồn Ultimate Performance, CPU 100 %, tắt Power Throttling (và công cụ của hãng nếu có). Máy nóng hơn, quạt ồn hơn, hao pin nhanh hơn: nên cắm sạc. Hiệu năng khi rút sạc tùy từng máy.", "\nTurns on the Ultimate Performance plan, CPU 100 %, Power Throttling off (and the vendor tool if present). The PC runs hotter, louder and drains the battery faster: keep it plugged in. Performance on battery depends on the PC.") : Bi("", ""));
		(string, string) tuple7 = Bi("\nHoàn tác: Công cụ → Nguồn & Pin → Khôi phục mặc định.", "\nUndo: Tools → Power & Battery → Restore defaults.");
		string text = "";
		string text2 = "";
		if (!string.IsNullOrWhiteSpace(currentSummary))
		{
			(text, text2) = Bi("Hiện tại — " + currentSummary + "\n", "Now — " + currentSummary + "\n");
		}
		return (Vi: text + tuple5.Item1 + tuple6.Item1 + tuple7.Item1, En: text2 + tuple5.Item2 + tuple6.Item2 + tuple7.Item2);
	}

	public static NewPcResult BatteryModePrecheck(BatteryMode m, bool hasBattery, bool alreadyApplied)
	{
		if (!hasBattery)
		{
			return BatteryPrecheck(hasBattery: false, alreadyApplied: false);
		}
		(string, string) tuple = BatteryModeName(m);
		if (alreadyApplied)
		{
			return new NewPcResult(NewPcState.Present, "Đang dùng đúng " + tuple.Item1, tuple.Item2 + " is already in effect");
		}
		return new NewPcResult(NewPcState.Pending);
	}

	public static NewPcResult BatteryModeVerify(BatteryMode m, bool ok, bool appliedAfter, string error)
	{
		(string, string) tuple = BatteryModeName(m);
		string text = (error ?? "").Trim();
		if (ok & appliedAfter)
		{
			return new NewPcResult(NewPcState.Success, "Đã xác minh thông số nguồn sau khi áp", "Power settings verified after applying");
		}
		if (appliedAfter)
		{
			return new NewPcResult(NewPcState.Success, "Đã xác minh thông số nguồn khớp " + tuple.Item1 + " (có bước báo lỗi nhưng đọc lại đã đúng)", "Power settings verified to match " + tuple.Item2 + " (a step reported an error, but the read-back is correct)");
		}
		if (ok)
		{
			return new NewPcResult(NewPcState.Failed, "Đọc lại thông số nguồn chưa khớp " + tuple.Item1, "Read-back power settings do not match " + tuple.Item2);
		}
		if (text.Length <= 0)
		{
			return new NewPcResult(NewPcState.Failed, "Có mục chưa ghi được (cần quyền quản trị?)", "Some settings were not written (Administrator needed?)");
		}
		return new NewPcResult(NewPcState.Failed, "Có mục chưa ghi được (cần quyền quản trị?): " + text, "Some settings were not written (Administrator needed?): " + text);
	}

	public static NewPcResult BatteryModeVerify(BatteryMode m, bool ok, bool appliedAfter, (string Vi, string En) error)
	{
		NewPcResult result = BatteryModeVerify(m, ok, appliedAfter, null);
		if (ok | appliedAfter)
		{
			return result;
		}
		string text = (error.Vi ?? "").Trim();
		string text2 = (error.En ?? "").Trim();
		return new NewPcResult(NewPcState.Failed, (text.Length > 0) ? ("Có mục chưa ghi được (cần quyền quản trị?): " + text) : result.ReasonVi, (text2.Length > 0) ? ("Some settings were not written (Administrator needed?): " + text2) : result.ReasonEn);
	}

	public static bool TweakAllowed(TweakLogic.Tweak t)
	{
		if (t == null || TweakLogic.TouchesSecurity(t))
		{
			return false;
		}
		if (!Hit(t.Id))
		{
			return !t.Ops.Any((TweakLogic.RegOp o) => Hit(o.Ref.Path) || Hit(o.Ref.Name));
		}
		return false;
		static bool Hit(string s)
		{
			if (!string.IsNullOrEmpty(s))
			{
				return Forbidden.Any((string f) => s.Contains(f, StringComparison.OrdinalIgnoreCase));
			}
			return false;
		}
	}

	public static IReadOnlyList<TweakLogic.Tweak> AllowedTweaks()
	{
		return TweakLogic.Catalog.Where(TweakAllowed).ToList();
	}

	public static TweakLogic.Tweak TweakOf(NewPcTask t)
	{
		if (t != null && t.Id.StartsWith("tweak:", StringComparison.Ordinal))
		{
			return TweakLogic.Catalog.FirstOrDefault((TweakLogic.Tweak x) => string.Equals("tweak:" + x.Id, t.Id, StringComparison.Ordinal) && TweakAllowed(x));
		}
		return null;
	}

	public static NewPcResult TweakPrecheck(TweakLogic.Tweak t, TweakLogic.IReg reg, bool admin)
	{
		if (t == null || !TweakAllowed(t))
		{
			return new NewPcResult(NewPcState.Unsupported, "Không có trong danh mục tinh chỉnh được phép", "Not in the allowed tweak catalog");
		}
		if (!TweakLogic.BuildOk(t))
		{
			return new NewPcResult(NewPcState.Unsupported, LanguageManager.Both(() => TweakLogic.BuildReason(t)).Vi, LanguageManager.Both(() => TweakLogic.BuildReason(t)).En);
		}
		if (TweakLogic.IsManaged(t, reg))
		{
			return new NewPcResult(NewPcState.Unsupported, "Bị chính sách quản lý (Group Policy / MDM)", "Managed by policy (Group Policy / MDM)");
		}
		if (TweakLogic.IsUnavailable(t, reg))
		{
			return new NewPcResult(NewPcState.Unsupported, "Không có trên bản Windows này", "Not available on this Windows");
		}
		if (t.NeedsAdmin && !admin)
		{
			return new NewPcResult(NewPcState.Unsupported, "Cần chạy CA05 bằng quyền quản trị", "Run CA05 as Administrator");
		}
		if (TweakLogic.IsApplied(t, reg))
		{
			return new NewPcResult(NewPcState.Present);
		}
		return new NewPcResult(NewPcState.Pending);
	}

	public static (string Vi, string En) TweakImpact(TweakLogic.Tweak t)
	{
		if (t == null || !t.NeedsAdmin)
		{
			return Bi("Đổi thiết lập của người dùng hiện tại. CA05 lưu giá trị gốc, hoàn tác được ở Công cụ → Tinh chỉnh.", "Changes a setting for the current user. CA05 saves the original value; undo in Tools → Tweaks.");
		}
		return Bi("Đổi thiết lập toàn máy (cần quyền quản trị). CA05 lưu giá trị gốc, hoàn tác được ở Công cụ → Tinh chỉnh.", "Changes a machine-wide setting (needs Administrator). CA05 saves the original value; undo in Tools → Tweaks.");
	}

	public static NewPcResult TweakVerify(TweakLogic.Outcome outcome, string detail, bool appliedAfter)
	{
		string text = (detail ?? "").Trim();
		switch (outcome)
		{
		case TweakLogic.Outcome.Success:
			if (appliedAfter)
			{
				return new NewPcResult(NewPcState.Success, "Đã đọc lại: đúng giá trị mới", "Read back: new value confirmed");
			}
			return new NewPcResult(NewPcState.Failed, "Đọc lại không khớp giá trị mới", "Read-back does not match the new value");
		case TweakLogic.Outcome.Managed:
			return new NewPcResult(NewPcState.Unsupported, "Bị chính sách quản lý, không ghi", "Managed by policy, nothing written");
		case TweakLogic.Outcome.Unsupported:
			return new NewPcResult(NewPcState.Unsupported, "Không hỗ trợ: " + text, "Not supported: " + text);
		case TweakLogic.Outcome.Partial:
			return new NewPcResult(NewPcState.Failed, "Chỉ áp được một phần: " + text, "Only partly applied: " + text);
		default:
			return new NewPcResult(NewPcState.Failed, "Không áp được: " + text, "Could not apply: " + text);
		}
	}

	public static NewPcResult TweakUndoResult(TweakLogic.Outcome outcome, string detail, bool offAfter, bool hadBackup, bool? switchOn = null)
	{
		string text = (detail ?? "").Trim();
		if (offAfter && switchOn.HasValue)
		{
			if (switchOn != true)
			{
				return new NewPcResult(NewPcState.Success, "Đã tắt, đọc lại khớp", "Turned off, read-back matches");
			}
			return new NewPcResult(NewPcState.Success, "Đã bật, đọc lại khớp", "Turned on, read-back matches");
		}
		if (offAfter)
		{
			if (!hadBackup)
			{
				return new NewPcResult(NewPcState.Success, "Đã đặt về mặc định của Windows, đọc lại khớp", "Set to the Windows default, read-back matches");
			}
			return new NewPcResult(NewPcState.Success, "Đã hoàn tác về giá trị gốc, đọc lại khớp", "Restored the original values, read-back matches");
		}
		switch (outcome)
		{
		case TweakLogic.Outcome.Success:
			if (!hadBackup && text.Length > 0)
			{
				return new NewPcResult(NewPcState.Present, text, text);
			}
			break;
		case TweakLogic.Outcome.Unknown:
			if (!hadBackup)
			{
				return new NewPcResult(NewPcState.NeedsAction, "Không có bản sao lưu của CA05 (áp dụng ngoài CA05): hoàn tác ở Công cụ → Tinh chỉnh", "No CA05 backup (applied outside CA05): undo it in Tools → Tweaks");
			}
			break;
		case TweakLogic.Outcome.Managed:
			return new NewPcResult(NewPcState.Unsupported, "Bị chính sách quản lý, không ghi", "Managed by policy, nothing written");
		case TweakLogic.Outcome.Unsupported:
			return new NewPcResult(NewPcState.Unsupported, "Không hỗ trợ: " + text, "Not supported: " + text);
		}
		return new NewPcResult(NewPcState.Failed, "Hoàn tác chưa xong: " + text, "Undo did not finish: " + text);
	}
}
