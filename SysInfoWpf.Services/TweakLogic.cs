using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services;

public static class TweakLogic
{
	public enum Hive
	{
		HKCU,
		HKLM,
		Service,
		Feature
	}

	public enum Kind
	{
		DWord,
		String,
		Other
	}

	public enum Group
	{
		General,
		Taskbar,
		Game,
		Settings,
		BrowserAi,
		Region,
		Features
	}

	public enum Outcome
	{
		Success,
		Partial,
		Failed,
		Managed,
		Unsupported,
		Unknown
	}

	public sealed record RegRef(Hive Hive, string Path, string Name)
	{
		public override string ToString()
		{
			return Hive switch
			{
				Hive.Service => "HKLM\\SYSTEM\\CurrentControlSet\\Services\\" + Path + "\\Start", 
				Hive.Feature => "DISM " + Path, 
				_ => $"{Hive}\\{Path}\\{Name}", 
			};
		}
	}

	public sealed record RegOp(RegRef Ref, Kind Kind, string Target);

	public sealed record Snapshot(bool Exists, Kind Kind, string Value)
	{
		public static readonly Snapshot Missing = new Snapshot(Exists: false, Kind.Other, null);

		public bool Matches(Kind k, string v)
		{
			if (Exists && Kind == k)
			{
				return string.Equals(Value, v, StringComparison.Ordinal);
			}
			return false;
		}
	}

	public interface IReg
	{
		Snapshot Read(RegRef r);

		void Write(RegRef r, Kind k, string v);

		void Delete(RegRef r);
	}

	public sealed class Tweak
	{
		public string Id { get; init; }

		public Group Group { get; init; }

		public string Vi { get; init; }

		public string En { get; init; }

		public string NoteVi { get; init; } = "";

		public string NoteEn { get; init; } = "";

		public List<RegOp> Ops { get; init; } = new List<RegOp>();

		public RegRef ManagedBy { get; init; }

		public bool Recommended { get; init; }

		public int MinBuild { get; init; }

		public int MaxBuild { get; init; }

		public bool NeedsAdmin => Ops.Any((RegOp o) => o.Ref.Hive != Hive.HKCU);

		public bool Slow => Ops.Any((RegOp o) => o.Ref.Hive == Hive.Feature);
	}

	public sealed class BackupEntry
	{
		public Hive Hive { get; set; }

		public string Path { get; set; }

		public string Name { get; set; }

		public bool Existed { get; set; }

		public Kind Kind { get; set; }

		public string Value { get; set; }

		public Kind WrittenKind { get; set; }

		public string Written { get; set; }

		[JsonIgnore]
		public RegRef Ref => new RegRef(Hive, Path, Name);
	}

	public sealed class Store : Dictionary<string, List<BackupEntry>>
	{
		public Store()
			: base((IEqualityComparer<string>?)StringComparer.Ordinal)
		{
		}
	}

	public enum LocalePlanKind
	{
		Unknown,
		AlreadyDefault,
		Write
	}

	private const string Adv = "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced";

	private const string Cdm = "Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager";

	private const string Personalize = "Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize";

	private const string Upe = "Software\\Microsoft\\Windows\\CurrentVersion\\UserProfileEngagement";

	private const string OneDrivePol = "SOFTWARE\\Policies\\Microsoft\\OneDrive";

	private const string AutoplayHandlers = "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\AutoplayHandlers";

	private const string ExplorerPolLm = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer";

	private const string SystemPolLm = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System";

	private const string LocationPol = "SOFTWARE\\Policies\\Microsoft\\Windows\\LocationAndSensors";

	private const string InputPol = "Software\\Policies\\Microsoft\\InputPersonalization";

	private const string EdgePol = "SOFTWARE\\Policies\\Microsoft\\Edge";

	private const string ChromePol = "SOFTWARE\\Policies\\Google\\Chrome";

	private const string FirefoxAi = "SOFTWARE\\Policies\\Mozilla\\Firefox\\GenerativeAI";

	private const string BrowserNoteVi = "Cần Administrator. Đặt chính sách máy; trình duyệt sẽ hiện \"do tổ chức quản lý\". Mở lại trình duyệt để áp dụng.";

	private const string BrowserNoteEn = "Needs Administrator. Sets a machine policy; the browser will show \"managed by your organization\". Reopen the browser to apply.";

	public const string Intl = "Control Panel\\International";

	public static readonly IReadOnlyList<Tweak> Catalog = new List<Tweak>
	{
		new Tweak
		{
			Id = "show_ext",
			Group = Group.General,
			Recommended = true,
			Vi = "Hiện đuôi tệp (.exe, .pdf…) trong File Explorer",
			En = "Show file extensions (.exe, .pdf…) in File Explorer",
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "HideFileExt", "0") }
		},
		new Tweak
		{
			Id = "show_hidden",
			Group = Group.General,
			Vi = "Hiện tệp và thư mục ẩn",
			En = "Show hidden files and folders",
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "Hidden", "1") }
		},
		new Tweak
		{
			Id = "explorer_thispc",
			Group = Group.General,
			Vi = "File Explorer mở vào This PC",
			En = "Open File Explorer to This PC",
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "LaunchTo", "1") }
		},
		new Tweak
		{
			Id = "explorer_full_path",
			Group = Group.General,
			Vi = "Hiện đường dẫn đầy đủ trên thanh tiêu đề File Explorer",
			En = "Show the full path in the File Explorer title bar",
			MaxBuild = 21999,
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CabinetState", "FullPath", "1") }
		},
		new Tweak
		{
			Id = "explorer_compact",
			Group = Group.General,
			Vi = "File Explorer dạng gọn (giảm khoảng cách giữa các mục)",
			En = "Compact view in File Explorer (less space between items)",
			MinBuild = 22000,
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "UseCompactMode", "1") }
		},
		new Tweak
		{
			Id = "no_web_search",
			Group = Group.General,
			Recommended = true,
			Vi = "Tắt kết quả web (Bing) trong ô tìm kiếm Start",
			En = "Turn off web (Bing) results in Start search",
			NoteVi = "Có hiệu lực sau khi đăng xuất hoặc khởi động lại Explorer.",
			NoteEn = "Takes effect after signing out or restarting Explorer.",
			MinBuild = 19041,
			Ops = { Cu("Software\\Policies\\Microsoft\\Windows\\Explorer", "DisableSearchBoxSuggestions", "1") },
			ManagedBy = new RegRef(Hive.HKLM, "SOFTWARE\\Policies\\Microsoft\\Windows\\Explorer", "DisableSearchBoxSuggestions")
		},
		new Tweak
		{
			Id = "long_paths",
			Group = Group.General,
			Vi = "Cho phép đường dẫn dài hơn 260 ký tự (Long Paths)",
			En = "Allow paths longer than 260 characters (Long Paths)",
			NoteVi = "Cần Administrator; chỉ có tác dụng với ứng dụng hỗ trợ đường dẫn dài.",
			NoteEn = "Needs Administrator; only works with apps that support long paths.",
			Ops = 
			{
				new RegOp(new RegRef(Hive.HKLM, "SYSTEM\\CurrentControlSet\\Control\\FileSystem", "LongPathsEnabled"), Kind.DWord, "1")
			}
		},
		new Tweak
		{
			Id = "numlock_logon",
			Group = Group.General,
			Vi = "Bật NumLock sau khi đăng nhập",
			En = "Turn on NumLock after signing in",
			NoteVi = "Có hiệu lực từ lần đăng nhập sau. Laptop không có cụm phím số riêng không nên bật vì một số phím chữ có thể gõ ra số.",
			NoteEn = "Takes effect at the next sign-in. Avoid on laptops without a separate number pad, where some letter keys may type numbers.",
			Ops = { Cu("Control Panel\\Keyboard", "InitialKeyboardIndicators", "2", Kind.String) }
		},
		new Tweak
		{
			Id = "dark_mode",
			Group = Group.General,
			Vi = "Chế độ tối cho Windows và ứng dụng",
			En = "Dark mode for Windows and apps",
			NoteVi = "Chỉ tài khoản này; đổi ngay, ứng dụng đang mở có thể cần mở lại.",
			NoteEn = "This account only; applies at once, open apps may need reopening.",
			Ops = 
			{
				Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "AppsUseLightTheme", "0"),
				Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "SystemUsesLightTheme", "0")
			}
		},
		new Tweak
		{
			Id = "transparency_off",
			Group = Group.General,
			Vi = "Tắt hiệu ứng trong suốt",
			En = "Turn off transparency effects",
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "EnableTransparency", "0") }
		},
		new Tweak
		{
			Id = "storage_sense",
			Group = Group.General,
			Vi = "Bật Storage Sense (tự dọn tệp tạm khi ổ sắp đầy)",
			En = "Turn on Storage Sense (cleans temp files when the drive gets full)",
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\StorageSense\\Parameters\\StoragePolicy", "01", "1") }
		},
		new Tweak
		{
			Id = "sticky_keys_off",
			Group = Group.General,
			Vi = "Tắt hộp hỏi Sticky Keys khi nhấn Shift 5 lần",
			En = "Turn off the Sticky Keys prompt after pressing Shift 5 times",
			Ops = { Cu("Control Panel\\Accessibility\\StickyKeys", "Flags", "506", Kind.String) }
		},
		new Tweak
		{
			Id = "edge_background_off",
			Group = Group.General,
			Vi = "Edge: không chạy sẵn lúc khởi động và không chạy nền sau khi đóng",
			En = "Edge: no Startup boost and no running in the background after closing",
			NoteVi = "Bớt tiến trình Edge chiếm RAM / CPU khi không dùng; Edge mở lần đầu chậm hơn một chút. Cần Administrator. Đặt chính sách máy; trình duyệt sẽ hiện \"do tổ chức quản lý\". Mở lại trình duyệt để áp dụng.",
			NoteEn = "Fewer idle Edge processes using RAM / CPU; Edge opens slightly slower the first time. Needs Administrator. Sets a machine policy; the browser will show \"managed by your organization\". Reopen the browser to apply.",
			Ops = 
			{
				Lm("SOFTWARE\\Policies\\Microsoft\\Edge", "StartupBoostEnabled", "0"),
				Lm("SOFTWARE\\Policies\\Microsoft\\Edge", "BackgroundModeEnabled", "0")
			}
		},
		new Tweak
		{
			Id = "taskbar_left",
			Group = Group.Taskbar,
			Vi = "Căn biểu tượng thanh tác vụ sang trái",
			En = "Align taskbar icons to the left",
			MinBuild = 22000,
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "TaskbarAl", "0") }
		},
		new Tweak
		{
			Id = "taskbar_no_taskview",
			Group = Group.Taskbar,
			Vi = "Ẩn nút Task View trên thanh tác vụ",
			En = "Hide the Task View button on the taskbar",
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "ShowTaskViewButton", "0") }
		},
		new Tweak
		{
			Id = "taskbar_search_icon",
			Group = Group.Taskbar,
			Vi = "Ô tìm kiếm trên thanh tác vụ chỉ hiện biểu tượng",
			En = "Show only the search icon on the taskbar",
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Search", "SearchboxTaskbarMode", "1") }
		},
		new Tweak
		{
			Id = "snap_assist_off",
			Group = Group.Taskbar,
			Vi = "Tắt gợi ý cửa sổ ghép kèm khi Snap (Snap Assist)",
			En = "Turn off Snap Assist suggestions after snapping a window",
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "SnapAssist", "0") }
		},
		new Tweak
		{
			Id = "snap_layouts_hover_off",
			Group = Group.Taskbar,
			Vi = "Tắt bảng bố cục Snap khi rê chuột vào nút phóng to",
			En = "Turn off Snap layouts when hovering over the maximize button",
			MinBuild = 22000,
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "EnableSnapAssistFlyout", "0") }
		},
		new Tweak
		{
			Id = "taskbar_end_task",
			Group = Group.Taskbar,
			Vi = "Thêm End Task vào menu chuột phải trên thanh tác vụ",
			En = "Add End Task to the taskbar right-click menu",
			NoteVi = "Có thể cần khởi động lại Explorer.",
			NoteEn = "May need an Explorer restart.",
			MinBuild = 22631,
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced\\TaskbarDeveloperSettings", "TaskbarEndTask", "1") }
		},
		new Tweak
		{
			Id = "widgets_off",
			Group = Group.Taskbar,
			Vi = "Tắt Widgets bằng chính sách Windows",
			En = "Turn off Widgets with a Windows policy",
			NoteVi = "Cần Administrator; có hiệu lực sau khi đăng xuất.",
			NoteEn = "Needs Administrator; takes effect after signing out.",
			MinBuild = 22000,
			Ops = 
			{
				new RegOp(new RegRef(Hive.HKLM, "SOFTWARE\\Policies\\Microsoft\\Dsh", "AllowNewsAndInterests"), Kind.DWord, "0")
			}
		},
		new Tweak
		{
			Id = "game_mode",
			Group = Group.Game,
			Recommended = true,
			Vi = "Bật Game Mode",
			En = "Turn on Game Mode",
			Ops = { Cu("Software\\Microsoft\\GameBar", "AutoGameModeEnabled", "1") }
		},
		new Tweak
		{
			Id = "mouse_accel_off",
			Group = Group.Game,
			Vi = "Tắt tăng tốc chuột (Enhance pointer precision)",
			En = "Turn off mouse acceleration (Enhance pointer precision)",
			NoteVi = "Có hiệu lực sau khi đăng xuất.",
			NoteEn = "Takes effect after signing out.",
			Ops = 
			{
				Cu("Control Panel\\Mouse", "MouseSpeed", "0", Kind.String),
				Cu("Control Panel\\Mouse", "MouseThreshold1", "0", Kind.String),
				Cu("Control Panel\\Mouse", "MouseThreshold2", "0", Kind.String)
			}
		},
		new Tweak
		{
			Id = "hags_on",
			Group = Group.Game,
			Vi = "Bật lập lịch GPU tăng tốc phần cứng (HAGS)",
			En = "Turn on hardware-accelerated GPU scheduling (HAGS)",
			NoteVi = "Cần Administrator và khởi động lại; chỉ có tác dụng với GPU/driver hỗ trợ.",
			NoteEn = "Needs Administrator and a restart; only works with supported GPUs/drivers.",
			MinBuild = 19041,
			Ops = 
			{
				new RegOp(new RegRef(Hive.HKLM, "SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers", "HwSchMode"), Kind.DWord, "2")
			}
		},
		new Tweak
		{
			Id = "ad_id_off",
			Group = Group.Settings,
			Recommended = true,
			Vi = "Tắt mã quảng cáo (Advertising ID)",
			En = "Turn off the advertising ID",
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\AdvertisingInfo", "Enabled", "0") },
			ManagedBy = new RegRef(Hive.HKLM, "SOFTWARE\\Policies\\Microsoft\\Windows\\AdvertisingInfo", "DisabledByGroupPolicy")
		},
		new Tweak
		{
			Id = "start_suggestions_off",
			Group = Group.Settings,
			Recommended = true,
			Vi = "Tắt ứng dụng gợi ý trong Start",
			En = "Turn off suggested apps in Start",
			Ops = 
			{
				Cu("Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", "0"),
				Cu("Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-338388Enabled", "0"),
				Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "Start_IrisRecommendations", "0")
			}
		},
		new Tweak
		{
			Id = "lockscreen_tips_off",
			Group = Group.Settings,
			Recommended = true,
			Vi = "Tắt mẹo và quảng cáo trên màn hình khóa",
			En = "Turn off tips and ads on the lock screen",
			Ops = 
			{
				Cu("Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "RotatingLockScreenOverlayEnabled", "0"),
				Cu("Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-338387Enabled", "0")
			}
		},
		new Tweak
		{
			Id = "tips_off",
			Group = Group.Settings,
			Recommended = true,
			Vi = "Tắt thông báo mẹo và gợi ý của Windows",
			En = "Turn off Windows tips and suggestions notifications",
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-338389Enabled", "0") }
		},
		new Tweak
		{
			Id = "tailored_off",
			Group = Group.Settings,
			Recommended = true,
			Vi = "Tắt trải nghiệm cá nhân hóa theo dữ liệu chẩn đoán",
			En = "Turn off tailored experiences from diagnostic data",
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", "0") }
		},
		new Tweak
		{
			Id = "copilot_off",
			Group = Group.Settings,
			Vi = "Tắt Copilot tích hợp trong Windows bằng chính sách",
			En = "Turn off the built-in Windows Copilot with a policy",
			NoteVi = "Không gỡ ứng dụng Copilot riêng; ứng dụng đó gỡ ở trang Gỡ Bloatware.",
			NoteEn = "Does not remove the separate Copilot app; remove that on the Bloatware page.",
			MinBuild = 22621,
			MaxBuild = 26099,
			Ops = { Cu("Software\\Policies\\Microsoft\\Windows\\WindowsCopilot", "TurnOffWindowsCopilot", "1") },
			ManagedBy = new RegRef(Hive.HKLM, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsCopilot", "TurnOffWindowsCopilot")
		},
		new Tweak
		{
			Id = "recall_off",
			Group = Group.Settings,
			Vi = "Không lưu ảnh chụp màn hình cho Recall",
			En = "Do not save screen snapshots for Recall",
			NoteVi = "Chỉ có tác dụng trên máy có Recall (Copilot+ PC).",
			NoteEn = "Only affects PCs with Recall (Copilot+ PCs).",
			MinBuild = 26100,
			Ops = { Cu("Software\\Policies\\Microsoft\\Windows\\WindowsAI", "DisableAIDataAnalysis", "1") },
			ManagedBy = new RegRef(Hive.HKLM, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsAI", "DisableAIDataAnalysis")
		},
		new Tweak
		{
			Id = "click_to_do_off",
			Group = Group.Settings,
			Vi = "Tắt Click to Do (phân tích nội dung màn hình bằng AI) bằng chính sách",
			En = "Turn off Click to Do (AI analysis of on-screen content) with a policy",
			NoteVi = "Chỉ có tác dụng trên máy có Click to Do (Copilot+ PC). Có hiệu lực sau khi đăng xuất.",
			NoteEn = "Only affects PCs with Click to Do (Copilot+ PCs). Takes effect after signing out.",
			MinBuild = 26100,
			Ops = { Cu("Software\\Policies\\Microsoft\\Windows\\WindowsAI", "DisableClickToDo", "1") },
			ManagedBy = new RegRef(Hive.HKLM, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsAI", "DisableClickToDo")
		},
		new Tweak
		{
			Id = "ink_typing_off",
			Group = Group.Settings,
			Vi = "Tắt tự học chữ viết tay và gõ phím (từ điển cá nhân)",
			En = "Turn off automatic learning of handwriting and typing (personal dictionary)",
			NoteVi = "Windows không thu thập từ đã gõ / viết tay để làm từ điển riêng; gõ phím và bút vẫn dùng bình thường. Có hiệu lực sau khi đăng xuất.",
			NoteEn = "Windows stops collecting typed / handwritten words for a personal dictionary; typing and pen keep working. Takes effect after signing out.",
			Ops = 
			{
				Cu("Software\\Policies\\Microsoft\\InputPersonalization", "RestrictImplicitInkCollection", "1"),
				Cu("Software\\Policies\\Microsoft\\InputPersonalization", "RestrictImplicitTextCollection", "1")
			},
			ManagedBy = new RegRef(Hive.HKLM, "SOFTWARE\\Policies\\Microsoft\\InputPersonalization", "RestrictImplicitTextCollection")
		},
		new Tweak
		{
			Id = "search_highlights_off",
			Group = Group.Settings,
			Vi = "Tắt điểm nổi bật tìm kiếm (hình minh họa, tin trong ô tìm kiếm)",
			En = "Turn off search highlights (illustrations and news in the search box)",
			NoteVi = "Chỉ tài khoản này. Có thể cần khởi động lại Explorer.",
			NoteEn = "This account only. May need an Explorer restart.",
			MinBuild = 19041,
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\SearchSettings", "IsDynamicSearchBoxEnabled", "0") },
			ManagedBy = new RegRef(Hive.HKLM, "SOFTWARE\\Policies\\Microsoft\\Windows\\Windows Search", "EnableDynamicContentInWSB")
		},
		new Tweak
		{
			Id = "start_account_notif_off",
			Group = Group.Settings,
			Vi = "Tắt thông báo liên quan tài khoản trong Start (nhắc OneDrive, Microsoft 365)",
			En = "Turn off account-related notifications in Start (OneDrive, Microsoft 365 prompts)",
			MinBuild = 22621,
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "Start_AccountNotifications", "0") }
		},
		new Tweak
		{
			Id = "background_apps_off",
			Group = Group.Settings,
			Vi = "Không cho ứng dụng Store chạy nền (chính sách toàn máy)",
			En = "Do not let Store apps run in the background (machine policy)",
			NoteVi = "Chú ý: ứng dụng Store (Phone Link, WhatsApp…) không nhận thông báo / đồng bộ khi đang đóng. Bớt tiến trình chạy ngầm, đỡ tốn pin. Không ảnh hưởng phần mềm cài thường và Windows Security. Cần Administrator; Cài đặt Windows sẽ báo \"do tổ chức quản lý\".",
			NoteEn = "Warning: Store apps (Phone Link, WhatsApp…) get no notifications / sync while closed. Fewer background processes, better battery. Does not affect regular desktop programs or Windows Security. Needs Administrator; Windows Settings will show \"managed by your organization\".",
			Ops = { Lm("SOFTWARE\\Policies\\Microsoft\\Windows\\AppPrivacy", "LetAppsRunInBackground", "2") }
		},
		new Tweak
		{
			Id = "settings_ads_off",
			Group = Group.Settings,
			Vi = "Tắt nội dung gợi ý trong ứng dụng Cài đặt",
			En = "Turn off suggested content in the Settings app",
			Ops = 
			{
				Cu("Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-338393Enabled", "0"),
				Cu("Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-353694Enabled", "0"),
				Cu("Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-353696Enabled", "0")
			}
		},
		new Tweak
		{
			Id = "start_recent_off",
			Group = Group.Settings,
			Vi = "Không hiện tệp mở gần đây trong Start và Jump List",
			En = "Do not show recently opened files in Start and Jump Lists",
			Ops = { Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "Start_TrackDocs", "0") }
		},
		new Tweak
		{
			Id = "activity_off",
			Group = Group.Settings,
			Vi = "Tắt lịch sử hoạt động (Activity History)",
			En = "Turn off Activity History",
			NoteVi = "Cần Administrator.",
			NoteEn = "Needs Administrator.",
			Ops = 
			{
				Lm("SOFTWARE\\Policies\\Microsoft\\Windows\\System", "PublishUserActivities", "0"),
				Lm("SOFTWARE\\Policies\\Microsoft\\Windows\\System", "UploadUserActivities", "0")
			}
		},
		new Tweak
		{
			Id = "delivery_lan_off",
			Group = Group.Settings,
			Vi = "Không chia sẻ bản cập nhật với máy khác (Delivery Optimization)",
			En = "Do not share updates with other PCs (Delivery Optimization)",
			NoteVi = "Cần Administrator. Windows chỉ tải bản cập nhật từ Microsoft.",
			NoteEn = "Needs Administrator. Windows downloads updates from Microsoft only.",
			Ops = { Lm("SOFTWARE\\Policies\\Microsoft\\Windows\\DeliveryOptimization", "DODownloadMode", "0") }
		},
		new Tweak
		{
			Id = "autoplay_off",
			Group = Group.Settings,
			Recommended = true,
			Vi = "Tắt AutoPlay / AutoRun khi cắm USB, thẻ nhớ, đĩa",
			En = "Turn off AutoPlay / AutoRun for USB drives, memory cards and discs",
			NoteVi = "Cắm USB, thẻ nhớ hay đĩa không tự mở hoặc tự chạy gì, giảm nguy cơ virus lây qua USB; vẫn mở ổ bằng File Explorer như thường. Cần Administrator (chặn AutoRun cho mọi loại ổ); đầy đủ sau khi đăng xuất.",
			NoteEn = "Plugging in a USB drive, card or disc no longer opens or runs anything, lowering the risk of USB-borne malware; drives still open in File Explorer as usual. Needs Administrator (blocks AutoRun for every drive type); fully applies after signing out.",
			Ops = 
			{
				Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\AutoplayHandlers", "DisableAutoplay", "1"),
				Lm("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", "NoDriveTypeAutoRun", "255")
			}
		},
		new Tweak
		{
			Id = "first_logon_anim_off",
			Group = Group.Settings,
			Vi = "Tắt hoạt ảnh \"Hi / Chúng tôi đang chuẩn bị\" ở lần đăng nhập đầu tiên",
			En = "Turn off the \"Hi / We're getting things ready\" first sign-in animation",
			NoteVi = "Tài khoản mới đăng nhập lần đầu chỉ thấy màn hình chờ đơn giản thay vì hoạt ảnh. Cần Administrator; không đổi gì với tài khoản đã đăng nhập trước đó.",
			NoteEn = "A new account's first sign-in shows a plain wait screen instead of the animation. Needs Administrator; nothing changes for accounts that already signed in.",
			Ops = { Lm("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System", "EnableFirstLogonAnimation", "0") }
		},
		new Tweak
		{
			Id = "location_off",
			Group = Group.Settings,
			Vi = "Tắt dịch vụ vị trí cho toàn máy",
			En = "Turn off the location service for the whole PC",
			NoteVi = "Chú ý: tự đặt múi giờ, Bản đồ, thời tiết theo vị trí và Tìm thiết bị (Find my device) sẽ không hoạt động. Chính sách máy, cần Administrator; Cài đặt Windows sẽ báo \"do tổ chức quản lý\".",
			NoteEn = "Warning: automatic time zone, Maps, location-based weather and Find my device stop working. Machine policy, needs Administrator; Windows Settings will show \"managed by your organization\".",
			Ops = { Lm("SOFTWARE\\Policies\\Microsoft\\Windows\\LocationAndSensors", "DisableLocation", "1") }
		},
		new Tweak
		{
			Id = "smb1_off",
			Group = Group.Features,
			Vi = "Gỡ giao thức chia sẻ tệp cũ SMB1",
			En = "Remove the legacy SMB1 file sharing protocol",
			NoteVi = "Chú ý: máy in, ổ mạng NAS hoặc máy rất cũ chỉ dùng SMB1 có thể không truy cập được nữa. SMB1 kém an toàn (từng bị WannaCry khai thác); chia sẻ tệp SMB2 / SMB3 hiện nay vẫn dùng bình thường. Cần Administrator và khởi động lại máy; bật lại được ở đây.",
			NoteEn = "Warning: very old printers, NAS drives or PCs that only speak SMB1 may stop working. SMB1 is insecure (exploited by WannaCry); modern SMB2 / SMB3 file sharing keeps working. Needs Administrator and a restart; can be turned back on here.",
			Ops = { FeatOff("SMB1Protocol") }
		},
		new Tweak
		{
			Id = "ps2_off",
			Group = Group.Features,
			Vi = "Gỡ Windows PowerShell 2.0 (bản cũ)",
			En = "Remove Windows PowerShell 2.0 (legacy)",
			NoteVi = "PowerShell 2.0 cũ có thể bị dùng để né cơ chế ghi nhật ký và bảo vệ của PowerShell mới; PowerShell 5.1 vẫn giữ nguyên. Rất ít phần mềm cũ còn cần bản 2.0. Cần Administrator và khởi động lại máy; bản Windows mới đã bỏ sẵn tính năng này.",
			NoteEn = "The old PowerShell 2.0 can be abused to bypass the logging and protections of newer PowerShell; PowerShell 5.1 stays. Very few old programs still need 2.0. Needs Administrator and a restart; newer Windows versions no longer include it.",
			Ops = 
			{
				FeatOff("MicrosoftWindowsPowerShellV2"),
				FeatOff("MicrosoftWindowsPowerShellV2Root")
			}
		},
		new Tweak
		{
			Id = "media_sharing_off",
			Group = Group.Features,
			Vi = "Tắt dịch vụ chia sẻ thư viện media qua mạng (WMPNetworkSvc)",
			En = "Turn off the network media library sharing service (WMPNetworkSvc)",
			NoteVi = "Dịch vụ của Windows Media Player cũ chia sẻ nhạc, ảnh, video cho TV / máy khác trong mạng (DLNA); hầu hết máy không dùng. Đặt dịch vụ về Tắt và dừng ngay; hoàn tác trả đúng kiểu khởi động cũ. Cần Administrator.",
			NoteEn = "The legacy Windows Media Player service that shares music, pictures and videos with TVs / other PCs on the network (DLNA); most PCs never use it. Sets the service to Disabled and stops it; undo restores the previous startup type. Needs Administrator.",
			Ops = { Svc("WMPNetworkSvc", "4") }
		},
		new Tweak
		{
			Id = "edge_copilot_icon_off",
			Group = Group.BrowserAi,
			Vi = "Edge: ẩn biểu tượng Copilot trên thanh công cụ",
			En = "Edge: hide the Copilot icon on the toolbar",
			NoteVi = "Theo Microsoft, chỉ áp dụng cho hồ sơ Edge công việc/trường học (Entra ID). Cần Administrator. Đặt chính sách máy; trình duyệt sẽ hiện \"do tổ chức quản lý\". Mở lại trình duyệt để áp dụng.",
			NoteEn = "Per Microsoft, only applies to work/school (Entra ID) Edge profiles. Needs Administrator. Sets a machine policy; the browser will show \"managed by your organization\". Reopen the browser to apply.",
			Ops = { Lm("SOFTWARE\\Policies\\Microsoft\\Edge", "Microsoft365CopilotChatIconEnabled", "0") }
		},
		new Tweak
		{
			Id = "edge_ai_features_off",
			Group = Group.BrowserAi,
			Vi = "Edge: tắt tìm kiếm lịch sử bằng AI và tạo chủ đề bằng AI",
			En = "Edge: turn off AI history search and AI-generated themes",
			NoteVi = "Cần Administrator. Đặt chính sách máy; trình duyệt sẽ hiện \"do tổ chức quản lý\". Mở lại trình duyệt để áp dụng.",
			NoteEn = "Needs Administrator. Sets a machine policy; the browser will show \"managed by your organization\". Reopen the browser to apply.",
			Ops = 
			{
				Lm("SOFTWARE\\Policies\\Microsoft\\Edge", "EdgeHistoryAISearchEnabled", "0"),
				Lm("SOFTWARE\\Policies\\Microsoft\\Edge", "AIGenThemesEnabled", "0")
			}
		},
		new Tweak
		{
			Id = "edge_local_model_off",
			Group = Group.BrowserAi,
			Vi = "Edge: không tải mô hình AI chạy trên máy",
			En = "Edge: do not download the on-device AI model",
			NoteVi = "Mô hình đã tải sẽ bị Edge xóa. Cần Administrator. Đặt chính sách máy; trình duyệt sẽ hiện \"do tổ chức quản lý\". Mở lại trình duyệt để áp dụng.",
			NoteEn = "Edge deletes an already downloaded model. Needs Administrator. Sets a machine policy; the browser will show \"managed by your organization\". Reopen the browser to apply.",
			Ops = { Lm("SOFTWARE\\Policies\\Microsoft\\Edge", "GenAILocalFoundationalModelSettings", "1") }
		},
		new Tweak
		{
			Id = "chrome_genai_off",
			Group = Group.BrowserAi,
			Vi = "Chrome: tắt các tính năng AI tạo sinh và Gemini trong Chrome",
			En = "Chrome: turn off generative AI features and Gemini in Chrome",
			NoteVi = "Cần Administrator. Đặt chính sách máy; trình duyệt sẽ hiện \"do tổ chức quản lý\". Mở lại trình duyệt để áp dụng.",
			NoteEn = "Needs Administrator. Sets a machine policy; the browser will show \"managed by your organization\". Reopen the browser to apply.",
			Ops = 
			{
				Lm("SOFTWARE\\Policies\\Google\\Chrome", "GenAiDefaultSettings", "2"),
				Lm("SOFTWARE\\Policies\\Google\\Chrome", "GeminiSettings", "1")
			}
		},
		new Tweak
		{
			Id = "chrome_ai_writing_off",
			Group = Group.BrowserAi,
			Vi = "Chrome: tắt \"Help me write\" và tạo chủ đề bằng AI",
			En = "Chrome: turn off \"Help me write\" and AI-generated themes",
			NoteVi = "Cần Administrator. Đặt chính sách máy; trình duyệt sẽ hiện \"do tổ chức quản lý\". Mở lại trình duyệt để áp dụng.",
			NoteEn = "Needs Administrator. Sets a machine policy; the browser will show \"managed by your organization\". Reopen the browser to apply.",
			Ops = 
			{
				Lm("SOFTWARE\\Policies\\Google\\Chrome", "HelpMeWriteSettings", "2"),
				Lm("SOFTWARE\\Policies\\Google\\Chrome", "CreateThemesSettings", "2")
			}
		},
		new Tweak
		{
			Id = "chrome_local_model_off",
			Group = Group.BrowserAi,
			Vi = "Chrome: không tải mô hình AI chạy trên máy",
			En = "Chrome: do not download the on-device AI model",
			NoteVi = "Cần Administrator. Đặt chính sách máy; trình duyệt sẽ hiện \"do tổ chức quản lý\". Mở lại trình duyệt để áp dụng.",
			NoteEn = "Needs Administrator. Sets a machine policy; the browser will show \"managed by your organization\". Reopen the browser to apply.",
			Ops = { Lm("SOFTWARE\\Policies\\Google\\Chrome", "GenAILocalFoundationalModelSettings", "1") }
		},
		new Tweak
		{
			Id = "firefox_genai_off",
			Group = Group.BrowserAi,
			Vi = "Firefox: tắt AI tạo sinh (chatbot thanh bên, xem trước liên kết, gợi ý nhóm thẻ)",
			En = "Firefox: turn off generative AI (sidebar chatbot, link previews, tab group suggestions)",
			NoteVi = "Cần Firefox 144 / ESR 140.4 trở lên. Cần Administrator. Đặt chính sách máy; trình duyệt sẽ hiện \"do tổ chức quản lý\". Mở lại trình duyệt để áp dụng.",
			NoteEn = "Needs Firefox 144 / ESR 140.4 or later. Needs Administrator. Sets a machine policy; the browser will show \"managed by your organization\". Reopen the browser to apply.",
			Ops = 
			{
				Lm("SOFTWARE\\Policies\\Mozilla\\Firefox\\GenerativeAI", "Enabled", "0"),
				Lm("SOFTWARE\\Policies\\Mozilla\\Firefox\\GenerativeAI", "Chatbot", "0"),
				Lm("SOFTWARE\\Policies\\Mozilla\\Firefox\\GenerativeAI", "LinkPreviews", "0"),
				Lm("SOFTWARE\\Policies\\Mozilla\\Firefox\\GenerativeAI", "TabGroups", "0")
			}
		},
		Region("region_date_vn", "Ngày dạng Việt Nam: 31/01/2026 (dd/MM/yyyy)", "Vietnamese date format: 31/01/2026 (dd/MM/yyyy)", "Chỉ tài khoản này, không cần Administrator. Không đổi ngôn ngữ hiển thị và bàn phím. Ứng dụng đang mở cần mở lại để thấy định dạng mới.", "This account only, no Administrator needed. Display language and keyboard are not changed. Reopen running apps to see the new format.", Sz("sShortDate", "dd/MM/yyyy")),
		Region("region_time_24h", "Giờ dạng 24 giờ: 14:05 (HH:mm)", "24-hour clock: 14:05 (HH:mm)", "Chỉ tài khoản này, không cần Administrator. Không đổi ngôn ngữ hiển thị và bàn phím. Ứng dụng đang mở cần mở lại để thấy định dạng mới.", "This account only, no Administrator needed. Display language and keyboard are not changed. Reopen running apps to see the new format.", Sz("sShortTime", "HH:mm"), Sz("sTimeFormat", "HH:mm:ss"), Sz("iTime", "1")),
		Region("region_number_vn", "Số dạng Việt Nam: 1.234.567,89 (dấu phẩy thập phân, dấu chấm hàng nghìn, phân cách danh sách ;)", "Vietnamese number format: 1.234.567,89 (comma decimal, dot thousands, list separator ;)", "Excel dùng \";\" giữa các đối số công thức sau khi đổi. Chỉ tài khoản này, không cần Administrator. Không đổi ngôn ngữ hiển thị và bàn phím. Ứng dụng đang mở cần mở lại để thấy định dạng mới.", "Excel uses \";\" between formula arguments after the change. This account only, no Administrator needed. Display language and keyboard are not changed. Reopen running apps to see the new format.", Sz("sDecimal", ","), Sz("sThousand", "."), Sz("sList", ";"))
	};

	public static readonly IReadOnlyList<Tweak> Retired = new List<Tweak>
	{
		new Tweak
		{
			Id = "backup_nag_off",
			Group = Group.Settings,
			Vi = "Tắt màn hình nhắc sao lưu máy của Windows (OneDrive / Microsoft 365)",
			En = "Turn off the Windows backup reminder screen (OneDrive / Microsoft 365)",
			Ops = 
			{
				Cu("Software\\Microsoft\\Windows\\CurrentVersion\\UserProfileEngagement", "ScoobeSystemSettingEnabled", "0"),
				Cu("Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-310093Enabled", "0"),
				Lm("SOFTWARE\\Policies\\Microsoft\\OneDrive", "KFMBlockOptIn", "1")
			}
		}
	};

	private static readonly Dictionary<RegRef, string> WindowsDefaults = BuildWindowsDefaults();

	public const string OffBackupPrefix = "off:";

	private static readonly string[] SecurityNames = new string[22]
	{
		"EnableLUA", "ConsentPromptBehaviorAdmin", "ConsentPromptBehaviorUser", "PromptOnSecureDesktop", "FilterAdministratorToken", "DisableAntiSpyware", "DisableAntiVirus", "DisableRealtimeMonitoring", "DisableBehaviorMonitoring", "DisableIOAVProtection",
		"EnableSmartScreen", "SmartScreenEnabled", "EnableFirewall", "EnableVirtualizationBasedSecurity", "HypervisorEnforcedCodeIntegrity", "RunAsPPL", "LsaCfgFlags", "NoAutoUpdate", "AUOptions", "DisableWindowsUpdateAccess",
		"DEPOff", "NoDataExecutionPrevention"
	};

	private static readonly string[] SecurityPaths = new string[13]
	{
		"Windows Defender", "Microsoft Defender", "WindowsFirewall", "SharedAccess", "DeviceGuard", "SmartScreen", "Control\\Lsa", "Policies\\System", "WindowsUpdate", "Windows Security Health",
		"SecurityHealth", "wscsvc", "WinDefend"
	};

	private static readonly RegRef[] SecurityExempt = new RegRef[1]
	{
		new RegRef(Hive.HKLM, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System", "EnableFirstLogonAnimation")
	};

	public static int OsBuild { get; set; } = Environment.OSVersion.Version.Build;

	public static Func<string, string> LocaleDefault { get; set; } = TweakLocale.Default;

	public static Func<string> LocaleName { get; set; } = TweakLocale.Name;

	public static bool IsComponent(Hive h)
	{
		if ((uint)(h - 2) <= 1u)
		{
			return true;
		}
		return false;
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static bool BuildOk(Tweak t)
	{
		if (t.MinBuild <= 0 || OsBuild >= t.MinBuild)
		{
			if (t.MaxBuild > 0)
			{
				return OsBuild <= t.MaxBuild;
			}
			return true;
		}
		return false;
	}

	public static string BuildReason(Tweak t)
	{
		if (t.MaxBuild <= 0 || OsBuild <= t.MaxBuild)
		{
			return L($"Cần Windows build {t.MinBuild} trở lên (máy đang là {OsBuild})", $"Needs Windows build {t.MinBuild} or later (this PC is {OsBuild})");
		}
		if (t.MaxBuild >= 22000)
		{
			return L($"Không còn tác dụng trên bản Windows này (chỉ build {t.MaxBuild} trở xuống); máy đang là {OsBuild}", $"No longer works on this Windows version (build {t.MaxBuild} or earlier only); this PC is {OsBuild}");
		}
		return L($"Chỉ có tác dụng trên Windows 10 (build {t.MaxBuild} trở xuống); máy đang là {OsBuild}", $"Only works on Windows 10 (build {t.MaxBuild} or earlier); this PC is {OsBuild}");
	}

	public static string Name(Tweak t)
	{
		return L(t.Vi, t.En);
	}

	public static string Note(Tweak t)
	{
		return L(t.NoteVi, t.NoteEn);
	}

	public static string GroupName(Group g)
	{
		return g switch
		{
			Group.General => L("Chung", "General"), 
			Group.Taskbar => L("Thanh tác vụ & Snap", "Taskbar & Snap"), 
			Group.Game => L("Chơi game", "Gaming"), 
			Group.BrowserAi => L("Tính năng AI trong trình duyệt", "AI features in browsers"), 
			Group.Region => L("Ngày giờ và khu vực", "Date, time & region"), 
			Group.Features => L("Tính năng và dịch vụ cũ của Windows", "Legacy Windows features & services"), 
			_ => L("Cài đặt & quyền riêng tư", "Settings & privacy"), 
		};
	}

	private static RegOp Cu(string path, string name, string v, Kind k = Kind.DWord)
	{
		return new RegOp(new RegRef(Hive.HKCU, path, name), k, v);
	}

	private static RegOp Lm(string path, string name, string v)
	{
		return new RegOp(new RegRef(Hive.HKLM, path, name), Kind.DWord, v);
	}

	private static RegOp Svc(string service, string start)
	{
		return new RegOp(new RegRef(Hive.Service, service, service), Kind.DWord, start);
	}

	private static RegOp FeatOff(string feature)
	{
		return new RegOp(new RegRef(Hive.Feature, feature, feature), Kind.DWord, "0");
	}

	private static RegOp Sz(string name, string v)
	{
		return Cu("Control Panel\\International", name, v, Kind.String);
	}

	private static Tweak Region(string id, string vi, string en, string noteVi, string noteEn, params RegOp[] ops)
	{
		Tweak tweak = new Tweak
		{
			Id = id,
			Group = Group.Region,
			Vi = vi,
			En = en,
			NoteVi = noteVi,
			NoteEn = noteEn
		};
		tweak.Ops.AddRange(ops);
		return tweak;
	}

	private static Dictionary<RegRef, string> BuildWindowsDefaults()
	{
		Dictionary<RegRef, string> d = new Dictionary<RegRef, string>();
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "HideFileExt", "1");
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "Hidden", "2");
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "LaunchTo", null);
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CabinetState", "FullPath", null);
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "UseCompactMode", "0");
		Cu("Software\\Policies\\Microsoft\\Windows\\Explorer", "DisableSearchBoxSuggestions", null);
		Lm("SYSTEM\\CurrentControlSet\\Control\\FileSystem", "LongPathsEnabled", "0");
		Cu("Control Panel\\Keyboard", "InitialKeyboardIndicators", "2147483648");
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "AppsUseLightTheme", "1");
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "SystemUsesLightTheme", "1");
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "EnableTransparency", "1");
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\StorageSense\\Parameters\\StoragePolicy", "01", "0");
		Cu("Control Panel\\Accessibility\\StickyKeys", "Flags", "510");
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "TaskbarAl", "1");
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "ShowTaskViewButton", "1");
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Search", "SearchboxTaskbarMode", "2");
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "SnapAssist", "1");
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "EnableSnapAssistFlyout", "1");
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced\\TaskbarDeveloperSettings", "TaskbarEndTask", null);
		Lm("SOFTWARE\\Policies\\Microsoft\\Dsh", "AllowNewsAndInterests", null);
		Cu("Control Panel\\Mouse", "MouseSpeed", "1");
		Cu("Control Panel\\Mouse", "MouseThreshold1", "6");
		Cu("Control Panel\\Mouse", "MouseThreshold2", "10");
		string[] array = new string[8] { "SystemPaneSuggestionsEnabled", "SubscribedContent-338388Enabled", "RotatingLockScreenOverlayEnabled", "SubscribedContent-338387Enabled", "SubscribedContent-338389Enabled", "SubscribedContent-338393Enabled", "SubscribedContent-353694Enabled", "SubscribedContent-353696Enabled" };
		foreach (string name in array)
		{
			Cu("Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", name, "1");
		}
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\AdvertisingInfo", "Enabled", "1");
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", "1");
		Cu("Software\\Policies\\Microsoft\\Windows\\WindowsCopilot", "TurnOffWindowsCopilot", null);
		Cu("Software\\Policies\\Microsoft\\Windows\\WindowsAI", "DisableAIDataAnalysis", null);
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "Start_TrackDocs", "1");
		Lm("SOFTWARE\\Policies\\Microsoft\\Windows\\System", "PublishUserActivities", null);
		Lm("SOFTWARE\\Policies\\Microsoft\\Windows\\System", "UploadUserActivities", null);
		Lm("SOFTWARE\\Policies\\Microsoft\\Windows\\DeliveryOptimization", "DODownloadMode", null);
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\UserProfileEngagement", "ScoobeSystemSettingEnabled", null);
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-310093Enabled", null);
		Lm("SOFTWARE\\Policies\\Microsoft\\OneDrive", "KFMBlockOptIn", null);
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\AutoplayHandlers", "DisableAutoplay", "0");
		Lm("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", "NoDriveTypeAutoRun", null);
		Lm("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System", "EnableFirstLogonAnimation", null);
		Lm("SOFTWARE\\Policies\\Microsoft\\Windows\\LocationAndSensors", "DisableLocation", null);
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "Start_IrisRecommendations", null);
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "Start_AccountNotifications", null);
		Cu("Software\\Policies\\Microsoft\\Windows\\WindowsAI", "DisableClickToDo", null);
		Cu("Software\\Policies\\Microsoft\\InputPersonalization", "RestrictImplicitInkCollection", null);
		Cu("Software\\Policies\\Microsoft\\InputPersonalization", "RestrictImplicitTextCollection", null);
		Cu("Software\\Microsoft\\Windows\\CurrentVersion\\SearchSettings", "IsDynamicSearchBoxEnabled", "1");
		Lm("SOFTWARE\\Policies\\Microsoft\\Windows\\AppPrivacy", "LetAppsRunInBackground", null);
		Lm("SOFTWARE\\Policies\\Microsoft\\Edge", "StartupBoostEnabled", null);
		Lm("SOFTWARE\\Policies\\Microsoft\\Edge", "BackgroundModeEnabled", null);
		d[new RegRef(Hive.Service, "WMPNetworkSvc", "WMPNetworkSvc")] = "3";
		foreach (RegOp item in Catalog.Where((Tweak t) => t.Group == Group.BrowserAi).SelectMany((Tweak t) => t.Ops))
		{
			d[item.Ref] = null;
		}
		return d;
		void Cu(string path, string name2, string v)
		{
			d[new RegRef(Hive.HKCU, path, name2)] = v;
		}
		void Lm(string path, string name2, string v)
		{
			d[new RegRef(Hive.HKLM, path, name2)] = v;
		}
	}

	public static bool HasWindowsDefault(Tweak t)
	{
		if (t != null && t.Ops.Count > 0)
		{
			return t.Ops.All((RegOp o) => WindowsDefaults.ContainsKey(o.Ref));
		}
		return false;
	}

	public static bool TryWindowsDefault(RegRef r, out string value)
	{
		return WindowsDefaults.TryGetValue(r, out value);
	}

	public static (Outcome Outcome, string Detail) RestoreWindowsDefault(Tweak t, IReg reg, bool isAdmin)
	{
		if (TouchesSecurity(t))
		{
			return (Outcome: Outcome.Unsupported, Detail: L("bị chặn: đụng tới thiết lập bảo mật", "blocked: touches a security setting"));
		}
		if (!HasWindowsDefault(t))
		{
			return (Outcome: Outcome.Unknown, Detail: L("không có bản sao lưu (chưa áp dụng bằng CA05)", "no backup (not applied by CA05)"));
		}
		if (IsManaged(t, reg))
		{
			return (Outcome: Outcome.Managed, Detail: L("bị chính sách quản lý, không ghi", "managed by policy, nothing written"));
		}
		if (IsUnavailable(t, reg))
		{
			return (Outcome: Outcome.Unsupported, Detail: L("không có trên bản Windows này", "not available on this Windows"));
		}
		if (t.NeedsAdmin && !isAdmin)
		{
			return (Outcome: Outcome.Unsupported, Detail: L("cần quyền Administrator", "needs Administrator"));
		}
		int num = 0;
		List<string> list = new List<string>();
		foreach (RegOp o in t.Ops)
		{
			Snapshot snapshot = ReadStrict(reg, o.Ref, out var error);
			if (snapshot == null)
			{
				list.Add(error);
				continue;
			}
			if (!snapshot.Matches(o.Kind, o.Target))
			{
				num++;
				continue;
			}
			string text = WindowsDefaults[o.Ref];
			try
			{
				if (text == null)
				{
					reg.Delete(o.Ref);
				}
				else
				{
					reg.Write(o.Ref, o.Kind, text);
				}
			}
			catch (Exception ex)
			{
				list.Add(o.Ref.Name + ": " + ex.Message);
				continue;
			}
			Snapshot snapshot2 = Safe(() => reg.Read(o.Ref));
			if ((text == null) ? (!snapshot2.Exists) : snapshot2.Matches(o.Kind, text))
			{
				num++;
			}
			else
			{
				list.Add(o.Ref.Name + ": " + L("đọc lại không khớp", "read-back mismatch"));
			}
		}
		return (Outcome: (num != t.Ops.Count) ? ((num > 0) ? Outcome.Partial : Outcome.Failed) : Outcome.Success, Detail: string.Join("; ", list));
	}

	public static bool IsLocaleFormat(Tweak t)
	{
		if (t != null && t.Ops.Count > 0)
		{
			return t.Ops.All((RegOp o) => o.Ref.Hive == Hive.HKCU && o.Ref.Path == "Control Panel\\International" && o.Kind == Kind.String);
		}
		return false;
	}

	public static (LocalePlanKind Kind, List<(RegOp Op, string Default)> Writes) LocaleRestorePlan(Tweak t, Func<RegRef, Snapshot> read, Func<string, string> localeDefault)
	{
		List<(RegOp, string)> list = new List<(RegOp, string)>();
		if (!IsLocaleFormat(t) || localeDefault == null)
		{
			return (Kind: LocalePlanKind.Unknown, Writes: list);
		}
		List<(RegOp, string)> list2 = t.Ops.Select((RegOp o) => (Op: o, Def: SafeDefault(localeDefault, o.Ref.Name))).ToList();
		if (list2.Any(((RegOp Op, string Def) x) => string.IsNullOrEmpty(x.Def)))
		{
			return (Kind: LocalePlanKind.Unknown, Writes: list);
		}
		if (list2.All(((RegOp Op, string Def) x) => string.Equals(x.Def, x.Op.Target, StringComparison.Ordinal)))
		{
			return (Kind: LocalePlanKind.AlreadyDefault, Writes: list);
		}
		foreach (var (regOp, text) in list2)
		{
			if (!string.Equals(text, regOp.Target, StringComparison.Ordinal))
			{
				Snapshot snapshot;
				try
				{
					snapshot = read(regOp.Ref) ?? Snapshot.Missing;
				}
				catch
				{
					snapshot = Snapshot.Missing;
				}
				if (snapshot.Matches(regOp.Kind, regOp.Target))
				{
					list.Add((regOp, text));
				}
			}
		}
		return (Kind: LocalePlanKind.Write, Writes: list);
	}

	private static string SafeDefault(Func<string, string> f, string name)
	{
		try
		{
			return f(name);
		}
		catch
		{
			return null;
		}
	}

	private static string SafeName()
	{
		try
		{
			return LocaleName?.Invoke();
		}
		catch
		{
			return null;
		}
	}

	public static (Outcome Outcome, string Detail) RestoreLocaleDefault(Tweak t, IReg reg, Store store, Func<string, string> localeDefault, string locale, Action<Store> persist = null)
	{
		string text = (string.IsNullOrWhiteSpace(locale) ? "?" : locale);
		var (localePlanKind, list) = LocaleRestorePlan(t, (RegRef r) => reg.Read(r), localeDefault);
		switch (localePlanKind)
		{
		case LocalePlanKind.Unknown:
			return (Outcome: Outcome.Unknown, Detail: L("không có bản sao lưu (chưa áp dụng bằng CA05)", "no backup (not applied by CA05)"));
		case LocalePlanKind.AlreadyDefault:
			return (Outcome: Outcome.Success, Detail: L("Định dạng này là mặc định của vùng " + text + "; không có gì để tắt", "This format is the default for the " + text + " region; nothing to turn off"));
		default:
		{
			string key = "off:" + t.Id;
			if (!store.TryGetValue(key, out var value))
			{
				value = new List<BackupEntry>();
			}
			List<string> list2 = new List<string>();
			int num = 0;
			foreach (var item3 in list)
			{
				RegOp op = item3.Item1;
				string item = item3.Item2;
				Snapshot snapshot = ReadStrict(reg, op.Ref, out var error);
				if (snapshot == null)
				{
					list2.Add(error);
					continue;
				}
				if (!value.Any((BackupEntry b) => b.Ref == op.Ref))
				{
					BackupEntry item2 = new BackupEntry
					{
						Hive = op.Ref.Hive,
						Path = op.Ref.Path,
						Name = op.Ref.Name,
						Existed = snapshot.Exists,
						Kind = snapshot.Kind,
						Value = snapshot.Value,
						WrittenKind = op.Kind,
						Written = item
					};
					value.Add(item2);
					store[key] = value;
					try
					{
						persist?.Invoke(store);
					}
					catch (Exception ex)
					{
						value.Remove(item2);
						if (value.Count == 0)
						{
							store.Remove(key);
						}
						list2.Add(L("không lưu được bản sao lưu, dừng (không ghi tiếp)", "could not save the backup, stopped (nothing more written)") + ": " + ex.Message);
						break;
					}
				}
				try
				{
					reg.Write(op.Ref, op.Kind, item);
				}
				catch (Exception ex2)
				{
					list2.Add(op.Ref.Name + ": " + ex2.Message);
					continue;
				}
				if (Safe(() => reg.Read(op.Ref)).Matches(op.Kind, item))
				{
					num++;
				}
				else
				{
					list2.Add(op.Ref.Name + ": " + L("đọc lại không khớp", "read-back mismatch"));
				}
			}
			if (list2.Count > 0)
			{
				return (Outcome: (num > 0) ? Outcome.Partial : Outcome.Failed, Detail: string.Join("; ", list2));
			}
			return (Outcome: Outcome.Success, Detail: L("Đã đặt về định dạng mặc định của vùng " + text, "Set to the default format of the " + text + " region"));
		}
		}
	}

	public static bool TouchesSecurity(Tweak t)
	{
		return t.Ops.Any((RegOp o) => !SecurityExempt.Contains(o.Ref) && (SecurityNames.Any((string n) => string.Equals(n, o.Ref.Name, StringComparison.OrdinalIgnoreCase)) || SecurityPaths.Any((string p) => o.Ref.Path.Contains(p, StringComparison.OrdinalIgnoreCase))));
	}

	public static IEnumerable<Tweak> RecommendedSet()
	{
		return Catalog.Where((Tweak t) => t.Recommended && !TouchesSecurity(t));
	}

	public static bool IsManaged(Tweak t, IReg reg)
	{
		if (t.ManagedBy != null)
		{
			return Safe(() => reg.Read(t.ManagedBy)).Exists;
		}
		return false;
	}

	public static bool IsApplied(Tweak t, IReg reg)
	{
		bool result = false;
		foreach (RegOp o in t.Ops)
		{
			if (!IsComponent(o.Ref.Hive))
			{
				if (!Safe(() => reg.Read(o.Ref)).Matches(o.Kind, o.Target))
				{
					return false;
				}
				result = true;
				continue;
			}
			Snapshot snapshot;
			try
			{
				snapshot = reg.Read(o.Ref) ?? Snapshot.Missing;
			}
			catch
			{
				return false;
			}
			if (snapshot.Exists)
			{
				if (!snapshot.Matches(o.Kind, o.Target))
				{
					return false;
				}
				result = true;
			}
		}
		return result;
	}

	public static bool IsUnavailable(Tweak t, IReg reg)
	{
		List<RegOp> list = t.Ops.Where((RegOp o) => IsComponent(o.Ref.Hive)).ToList();
		if (list.Count == 0)
		{
			return false;
		}
		foreach (RegOp item in list)
		{
			try
			{
				if ((reg.Read(item.Ref) ?? Snapshot.Missing).Exists)
				{
					return false;
				}
			}
			catch
			{
				return false;
			}
		}
		return true;
	}

	public static List<RegOp> ApplyPlan(Tweak t, IReg reg)
	{
		return t.Ops.Where((RegOp o) => !IsComponent(o.Ref.Hive) || Safe(() => reg.Read(o.Ref)).Exists).ToList();
	}

	public static IEnumerable<BackupEntry> UndoOrder(Tweak t, IEnumerable<BackupEntry> backup)
	{
		if (!t.Slow)
		{
			return backup;
		}
		return backup.Reverse();
	}

	public static string ShowValue(RegRef r, string v)
	{
		return r.Hive switch
		{
			Hive.Feature => (v == "1") ? L("Bật", "Enabled") : ((v == "0") ? L("Tắt", "Disabled") : v), 
			Hive.Service => v switch
			{
				"2" => L("Tự động", "Automatic"), 
				"3" => L("Thủ công", "Manual"), 
				"4" => L("Tắt", "Disabled"), 
				_ => v, 
			}, 
			_ => v, 
		};
	}

	private static Snapshot Safe(Func<Snapshot> f)
	{
		try
		{
			return f() ?? Snapshot.Missing;
		}
		catch
		{
			return Snapshot.Missing;
		}
	}

	private static Snapshot ReadStrict(IReg reg, RegRef r, out string error)
	{
		error = null;
		try
		{
			return reg.Read(r) ?? throw new InvalidOperationException("null");
		}
		catch (Exception ex)
		{
			error = r.Name + ": " + L("không đọc được giá trị hiện tại, không ghi", "could not read the current value, nothing written") + " (" + ex.Message + ")";
			return null;
		}
	}

	private static string Show(Snapshot s)
	{
		if (s.Exists)
		{
			if (s.Kind != Kind.Other)
			{
				return s.Value;
			}
			return L("(kiểu khác)", "(other type)");
		}
		return L("(chưa có)", "(not set)");
	}

	public static string PreviewText(IEnumerable<Tweak> tweaks, IReg reg, bool isAdmin)
	{
		StringBuilder stringBuilder = new StringBuilder();
		foreach (Tweak tweak in tweaks)
		{
			stringBuilder.Append("• ").AppendLine(Name(tweak));
			if (TouchesSecurity(tweak))
			{
				stringBuilder.AppendLine("   " + L("Bị chặn: đụng tới thiết lập bảo mật.", "Blocked: touches a security setting."));
				continue;
			}
			if (!BuildOk(tweak))
			{
				stringBuilder.AppendLine("   " + BuildReason(tweak) + L(" — sẽ bỏ qua.", " — will be skipped."));
				continue;
			}
			if (IsManaged(tweak, reg))
			{
				stringBuilder.AppendLine("   " + L("Bị chính sách quản lý (Group Policy/MDM) — sẽ bỏ qua.", "Managed by policy (Group Policy/MDM) — will be skipped."));
				continue;
			}
			if (IsUnavailable(tweak, reg))
			{
				stringBuilder.AppendLine("   " + L("Không có trên bản Windows này — sẽ bỏ qua.", "Not available on this Windows — will be skipped."));
				continue;
			}
			if (tweak.NeedsAdmin && !isAdmin)
			{
				stringBuilder.AppendLine("   " + L("Cần chạy CA05 bằng Administrator — sẽ bỏ qua.", "Needs CA05 running as Administrator — will be skipped."));
			}
			foreach (RegOp o in tweak.Ops)
			{
				Snapshot snapshot = Safe(() => reg.Read(o.Ref));
				if (!IsComponent(o.Ref.Hive) || snapshot.Exists)
				{
					string value = (snapshot.Matches(o.Kind, o.Target) ? L("   (đã đúng)", "   (already set)") : "");
					string value2 = ((snapshot.Exists && snapshot.Kind != Kind.Other) ? ShowValue(o.Ref, snapshot.Value) : Show(snapshot));
					StringBuilder stringBuilder2 = stringBuilder;
					StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(8, 4, stringBuilder2);
					handler.AppendLiteral("   ");
					handler.AppendFormatted(o.Ref);
					handler.AppendLiteral(": ");
					handler.AppendFormatted(value2);
					handler.AppendLiteral(" → ");
					handler.AppendFormatted(ShowValue(o.Ref, o.Target));
					handler.AppendFormatted(value);
					stringBuilder2.AppendLine(ref handler);
				}
			}
			if (tweak.Slow)
			{
				stringBuilder.AppendLine("   " + L("Dùng DISM, có thể mất vài phút.", "Uses DISM; may take a few minutes."));
			}
			if (Note(tweak).Length > 0)
			{
				stringBuilder.AppendLine("   " + Note(tweak));
			}
		}
		return stringBuilder.ToString().TrimEnd();
	}

	public static (Outcome Outcome, string Detail) Apply(Tweak t, IReg reg, Store store, bool isAdmin, Action<Store> persist = null)
	{
		if (TouchesSecurity(t))
		{
			return (Outcome: Outcome.Unsupported, Detail: L("bị chặn: đụng tới thiết lập bảo mật", "blocked: touches a security setting"));
		}
		if (!BuildOk(t))
		{
			return (Outcome: Outcome.Unsupported, Detail: BuildReason(t));
		}
		if (IsManaged(t, reg))
		{
			return (Outcome: Outcome.Managed, Detail: L("bị chính sách quản lý, không ghi", "managed by policy, nothing written"));
		}
		if (IsUnavailable(t, reg))
		{
			return (Outcome: Outcome.Unsupported, Detail: L("không có trên bản Windows này", "not available on this Windows"));
		}
		if (t.NeedsAdmin && !isAdmin)
		{
			return (Outcome: Outcome.Unsupported, Detail: L("cần quyền Administrator", "needs Administrator"));
		}
		if (!store.TryGetValue(t.Id, out var value))
		{
			value = new List<BackupEntry>();
		}
		int num = 0;
		List<string> list = new List<string>();
		foreach (RegOp o in t.Ops)
		{
			Snapshot snapshot = ReadStrict(reg, o.Ref, out var error);
			if (snapshot == null)
			{
				list.Add(error);
				continue;
			}
			if (snapshot.Matches(o.Kind, o.Target))
			{
				num++;
				continue;
			}
			if (IsComponent(o.Ref.Hive) && !snapshot.Exists)
			{
				num++;
				continue;
			}
			if (snapshot.Exists && snapshot.Kind == Kind.Other)
			{
				list.Add(o.Ref.Name + ": " + L("kiểu dữ liệu lạ, không ghi đè", "unexpected data type, not overwritten"));
				continue;
			}
			if (!value.Any((BackupEntry b) => b.Ref == o.Ref))
			{
				BackupEntry item = new BackupEntry
				{
					Hive = o.Ref.Hive,
					Path = o.Ref.Path,
					Name = o.Ref.Name,
					Existed = snapshot.Exists,
					Kind = snapshot.Kind,
					Value = snapshot.Value,
					WrittenKind = o.Kind,
					Written = o.Target
				};
				value.Add(item);
				store[t.Id] = value;
				try
				{
					persist?.Invoke(store);
				}
				catch (Exception ex)
				{
					value.Remove(item);
					if (value.Count == 0)
					{
						store.Remove(t.Id);
					}
					list.Add(L("không lưu được bản sao lưu giá trị gốc, dừng (không ghi tiếp)", "could not save the original-value backup, stopped (nothing more written)") + ": " + ex.Message);
					break;
				}
			}
			try
			{
				reg.Write(o.Ref, o.Kind, o.Target);
			}
			catch (Exception ex2)
			{
				list.Add(o.Ref.Name + ": " + ex2.Message);
				continue;
			}
			if (Safe(() => reg.Read(o.Ref)).Matches(o.Kind, o.Target))
			{
				num++;
			}
			else
			{
				list.Add(o.Ref.Name + ": " + L("đọc lại không khớp", "read-back mismatch"));
			}
		}
		if (value.Count > 0)
		{
			store[t.Id] = value;
		}
		return (Outcome: (num != t.Ops.Count) ? ((num > 0) ? Outcome.Partial : Outcome.Failed) : Outcome.Success, Detail: string.Join("; ", list));
	}

	public static (Outcome Outcome, string Detail) Undo(Tweak t, IReg reg, Store store, bool isAdmin, bool windowsDefaultIfNoBackup = false, Action<Store> persist = null)
	{
		if (!store.TryGetValue(t.Id, out var value) || value.Count == 0)
		{
			if (windowsDefaultIfNoBackup)
			{
				if (!HasWindowsDefault(t))
				{
					if (!IsLocaleFormat(t))
					{
						return (Outcome: Outcome.Unknown, Detail: L("không có bản sao lưu (chưa áp dụng bằng CA05)", "no backup (not applied by CA05)"));
					}
					return RestoreLocaleDefault(t, reg, store, LocaleDefault, SafeName(), persist);
				}
				return RestoreWindowsDefault(t, reg, isAdmin);
			}
			return (Outcome: Outcome.Unknown, Detail: L("không có bản sao lưu (chưa áp dụng bằng CA05)", "no backup (not applied by CA05)"));
		}
		if (t.NeedsAdmin && !isAdmin)
		{
			return (Outcome: Outcome.Unsupported, Detail: L("cần quyền Administrator", "needs Administrator"));
		}
		int num = 0;
		int num2 = 0;
		List<string> list = new List<string>();
		List<BackupEntry> list2 = new List<BackupEntry>();
		foreach (BackupEntry b in UndoOrder(t, value).ToList())
		{
			if (t.Ops.FirstOrDefault((RegOp o) => o.Ref == b.Ref) == null)
			{
				continue;
			}
			num2++;
			Snapshot snapshot = ReadStrict(reg, b.Ref, out var error);
			if (snapshot == null)
			{
				list.Add(error);
				list2.Add(b);
				continue;
			}
			if (b.Existed ? snapshot.Matches(b.Kind, b.Value) : (!snapshot.Exists))
			{
				num++;
				continue;
			}
			if (!snapshot.Matches(b.WrittenKind, b.Written))
			{
				list.Add(b.Name + ": " + L("đã bị thay đổi sau khi áp dụng, không ghi đè", "changed after applying, not overwritten"));
				list2.Add(b);
				continue;
			}
			if (!b.Existed && IsComponent(b.Ref.Hive))
			{
				list.Add(b.Name + ": " + L("bản sao lưu không hợp lệ", "invalid backup"));
				list2.Add(b);
				continue;
			}
			try
			{
				if (b.Existed)
				{
					reg.Write(b.Ref, b.Kind, b.Value);
				}
				else
				{
					reg.Delete(b.Ref);
				}
			}
			catch (Exception ex)
			{
				list.Add(b.Name + ": " + ex.Message);
				list2.Add(b);
				continue;
			}
			Snapshot snapshot2 = Safe(() => reg.Read(b.Ref));
			if (b.Existed ? snapshot2.Matches(b.Kind, b.Value) : (!snapshot2.Exists))
			{
				num++;
				continue;
			}
			list.Add(b.Name + ": " + L("đọc lại không khớp", "read-back mismatch"));
			list2.Add(b);
		}
		if (list2.Count > 0)
		{
			store[t.Id] = list2;
		}
		else
		{
			store.Remove(t.Id);
		}
		if (num2 == 0)
		{
			return (Outcome: Outcome.Unknown, Detail: L("bản sao lưu không khớp danh mục", "backup does not match the catalog"));
		}
		return (Outcome: (num != num2) ? ((num > 0) ? Outcome.Partial : Outcome.Failed) : Outcome.Success, Detail: string.Join("; ", list));
	}

	public static string OutcomeLabel(Outcome o)
	{
		return o switch
		{
			Outcome.Success => L("Thành công", "Success"), 
			Outcome.Partial => L("Một phần", "Partial"), 
			Outcome.Failed => L("Thất bại", "Failed"), 
			Outcome.Managed => L("Bị chính sách quản lý", "Managed"), 
			Outcome.Unsupported => L("Không hỗ trợ", "Unsupported"), 
			_ => L("Không rõ", "Unknown"), 
		};
	}
}
