using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SysInfoWpf.Services;

public static class ToolsSearchCore
{
	public enum ToolsSearchGroup
	{
		All,
		Cleanup,
		Security,
		System,
		Repair
	}

	public sealed class SearchEntry
	{
		public string PageTag;

		public string SubTab;

		public string Title;

		public string[] Keywords;

		public ToolsSearchGroup Group;

		public string ScrollTarget;

		public string Action;
	}

	public sealed class SearchResult
	{
		public SearchEntry Entry;

		public int Score;

		public int HlStart = -1;

		public int HlLength;
	}

	private static readonly SearchEntry[] Catalog = new SearchEntry[45]
	{
		E("Device", "", "Test thiết bị", new string[17]
		{
			"test thiet bi", "thiet bi", "man hinh", "ban phim", "loa", "mic", "microphone", "micro", "cam", "camera",
			"chuot", "touchpad", "screen", "keyboard", "speaker", "mouse", "kiem tra thiet bi"
		}, ToolsSearchGroup.System, null),
		E("Disk", "", "Dung lượng ổ", new string[9] { "dung luong", "dung luong o", "disk", "sniffer", "o dia", "o cung", "storage", "ban do khoi", "o day" }, ToolsSearchGroup.System, null),
		E("Clean", "", "Dọn rác & Zalo", new string[8] { "don rac", "don dep", "rac", "zalo", "temp", "cache", "don rac zalo", "quet rac" }, ToolsSearchGroup.Cleanup, null),
		E("Update", "", "Windows Update", new string[8] { "update", "cap nhat", "cap nhat windows", "windows update", "wuauserv", "chan update", "chan cap nhat", "tam dung update" }, ToolsSearchGroup.System, null),
		E("Version", "", "Khóa phiên bản", new string[11]
		{
			"khoa phien ban", "khoa", "version", "phien ban", "22h2", "23h2", "24h2", "25h2", "26h2", "targetreleaseversion",
			"khoa nang cap"
		}, ToolsSearchGroup.Security, null),
		E("DriverBlock", "", "Chặn Driver Update", new string[9] { "driver", "chan driver", "block driver", "driverblock", "thiet bi", "picker", "device manager", "khoa driver", "chan cap nhat driver" }, ToolsSearchGroup.Security, null),
		E("Startup", "", "Ứng dụng khởi động", new string[7] { "startup", "khoi dong", "khoi dong cung windows", "autostart", "ung dung khoi dong", "tat khoi dong", "toc do khoi dong" }, ToolsSearchGroup.System, null),
		E("Bloatware", "Restore", "Cài lại ứng dụng đã gỡ", new string[15]
		{
			"cai lai", "khoi phuc ung dung", "lo tay xoa", "mat app", "calculator", "may tinh", "photos", "anh", "store", "microsoft store",
			"snipping", "notepad", "camera", "paint", "reinstall"
		}, ToolsSearchGroup.System, "PnlAppRestore"),
		E("Bloatware", "", "Gỡ Bloatware", new string[7] { "bloatware", "go", "go cai dat", "app rac", "mcafee", "go bloatware", "phan mem rac" }, ToolsSearchGroup.Security, null),
		E("Firewall", "", "Chặn ứng dụng (Firewall)", new string[14]
		{
			"firewall", "tuong lua", "chan ung dung", "chan internet", "chan mang", "block app", "app blocker", "firewall app blocker", "chan phan mem vao mang", "whitelist",
			"danh sach trang", "outbound", "inbound", "wf.msc"
		}, ToolsSearchGroup.Security, null),
		E("Saver", "", "Tiết kiệm pin", new string[11]
		{
			"pin", "saver", "battery", "tiet kiem pin", "hibernate", "ngu dong", "fast startup", "ultimate", "performance", "hieu nang",
			"che do pin"
		}, ToolsSearchGroup.System, null),
		E("Lunar", "", "Lịch vạn niên", new string[15]
		{
			"lich van nien", "o lich am", "icon lich am", "lich am", "am lich", "lunar", "lunar calendar", "lich van nien", "dong ho", "dong ho thanh tac vu",
			"clock", "can chi", "ngay le", "tiet khi", "lich am duong"
		}, ToolsSearchGroup.System, null),
		E("Tray", "", "Khay hệ thống", new string[19]
		{
			"khay he thong", "khay", "tray", "system tray", "icon khay", "icon khay he thong", "taskbar", "thanh tac vu", "nhiet do cpu tren thanh tac vu", "nhiet do cpu",
			"toc do mang", "toc do mang tren thanh tac vu", "net speed", "pin %", "phan tram pin", "pin tren thanh tac vu", "ghim icon", "mau nhanh khay", "qa98tray"
		}, ToolsSearchGroup.System, null),
		E("Tweaks", "", "Tinh chỉnh Windows", new string[21]
		{
			"tinh chinh", "tinh chinh windows", "tweak", "tweaks", "toi uu", "explorer", "duoi file", "file explorer", "thanh tac vu", "taskbar",
			"snap", "game mode", "che do choi game", "copilot", "recall", "dinh dang ngay", "dinh dang so", "gio 24h", "bo cau hinh", "hoan tac",
			"cai dat windows"
		}, ToolsSearchGroup.System, null),
		E("Repair", "", "Mạng & Sửa lỗi Win", new string[6] { "sua loi", "mang", "repair", "cuu ho", "sua", "khac phuc" }, ToolsSearchGroup.Repair, null),
		E("Clean", "", "Dọn rác Temp", new string[7] { "don rac temp", "temp", "tep tam", "bo nho dem", "cache trinh duyet", "quet rac", "xoa rac" }, ToolsSearchGroup.Cleanup, "BtnCleanTemp"),
		E("Clean", "", "Quản lý Zalo", new string[5] { "zalo", "quan ly zalo", "zalo received files", "tep zalo", "dung luong zalo" }, ToolsSearchGroup.Cleanup, "BtnRecycleZalo"),
		E("Clean", "Dup", "Tìm tệp trùng lặp", new string[7] { "duplicate", "dup", "trung lap", "tep trung", "tep trung lap", "trung", "tim tep trung" }, ToolsSearchGroup.Cleanup, "BtnDupScan"),
		E("Clean", "Stale", "Tệp lớn lâu không dùng", new string[6] { "stale", "tep lon", "tep lon lau khong dung", "lau khong dung", "lon", "tep cu" }, ToolsSearchGroup.Cleanup, "BtnStaleScan"),
		E("Clean", "", "Làm trống Thùng rác", new string[6] { "thung rac", "recycle bin", "recycle", "thung", "lam trong thung rac", "xoa thung rac" }, ToolsSearchGroup.Cleanup, "BtnCleanTemp"),
		E("Clean", "", "Dọn file cập nhật cũ", new string[8] { "don file cap nhat cu", "dism", "cap nhat cu", "startcomponentcleanup", "windows.old", "windows old", "don dism", "file cap nhat" }, ToolsSearchGroup.Cleanup, "BtnCleanupWindowsUpdate"),
		E("Repair", "", "Đổi DNS 1 chạm", new string[10] { "dns", "doi dns", "cloudflare", "google dns", "adguard", "mang cham", "vao web bi chan", "dns bi treo", "1.1.1.1", "8.8.8.8" }, ToolsSearchGroup.Repair, "TxtRepairDnsStatus"),
		E("Repair", "", "Làm mới mạng & Wi-Fi", new string[9] { "wifi", "mat khau wifi", "flush dns", "winsock", "reset mang", "mat mang", "cham than vang", "lam moi mang", "reset tcp/ip" }, ToolsSearchGroup.Repair, "BtnRepairScanWifi"),
		E("Repair", "", "Dò đường mạng (traceroute)", new string[7] { "traceroute", "tracert", "do duong", "do duong mang", "chang mang", "router", "tuyen mang" }, ToolsSearchGroup.Repair, "BtnRepairNetTrace"),
		E("Repair", "", "Bản quyền Windows & BIOS Key", new string[7] { "ban quyen", "windows", "bios key", "slmgr", "activation", "kich hoat", "product key" }, ToolsSearchGroup.Security, "TxtRepairLicenseStatus"),
		E("BitLocker", "", "BitLocker — tắt hết / bật lại mọi ổ", new string[11]
		{
			"bitlocker", "btlk", "tat het bitlocker", "tat bitlocker tat ca o", "o bi khoa", "mo khoa o", "unlock", "khoa 48 so", "ma khoi phuc", "recovery key",
			"bdesvc"
		}, ToolsSearchGroup.Security, "LstBitLockerDrives"),
		E("BitLocker", "", "Tắt BitLocker vĩnh viễn (giải mã)", new string[10] { "tat bitlocker", "tat vinh vien", "giai ma", "tat ma hoa", "decrypt", "manage-bde", "bitlocker off", "giai ma o dia", "chan tu ma hoa", "device encryption" }, ToolsSearchGroup.Security, "TxtRepairBitLockerStatus"),
		E("BitLocker", "", "Bật BitLocker (mã hóa ổ)", new string[7] { "bat bitlocker", "bat lai bitlocker", "ma hoa", "ma hoa o dia", "encrypt", "bitlocker on", "bat ma hoa" }, ToolsSearchGroup.Security, "TxtRepairBitLockerStatus"),
		E("BitLocker", "", "Tạm dừng / Bật lại bảo vệ BitLocker", new string[6] { "tam dung bitlocker", "tam dung bao ve", "suspend", "bat lai bao ve", "protectors", "bao ve bitlocker" }, ToolsSearchGroup.Security, "TxtRepairBitLockerStatus"),
		E("Defender", "", "Windows Defender — ép bật lại", new string[17]
		{
			"defender", "windows defender", "bat defender", "bat lai defender", "ep bat defender", "diet virus", "antivirus", "bao mat windows", "windows security", "real-time protection",
			"bao ve thoi gian thuc", "tamper protection", "dcontrol", "defender control", "defender remover", "msmpeng", "windefend"
		}, ToolsSearchGroup.Security, "PnlDefenderChecks"),
		E("Repair", "", "Trạng thái TPM 2.0", new string[7] { "tpm", "tpm 2.0", "tpm 2", "trusted platform", "windows 11", "san sang windows 11", "kiem tra tpm" }, ToolsSearchGroup.Security, "TxtRepairTpmStatus"),
		E("Repair", "", "Tinh chỉnh 1 chạm", new string[10] { "tinh chinh", "menu chuot phai", "dual boot", "vbs", "game dvr", "dong bo gio", "fps", "tinh chinh 1 cham", "chuot phai win 10", "gio viet nam" }, ToolsSearchGroup.Repair, "BtnRepairToggleClassicMenu"),
		E("Repair", "", "RAM, BSOD & tệp hệ thống", new string[11]
		{
			"ram", "bsod", "man hinh xanh", "minidump", "sfc", "dism", "telemetry", "giai phong ram", "tep he thong", "checkhealth",
			"scanhealth"
		}, ToolsSearchGroup.Repair, "BtnRepairRam"),
		E("Repair", "", "Menu chuột phải", new string[6] { "context menu", "menu chuot phai", "chuot phai", "shell extension", "chuot phai bi treo", "xoay tron" }, ToolsSearchGroup.Repair, "BtnRepairScanContextMenu"),
		E("Repair", "", "Công cụ hệ thống", new string[14]
		{
			"cong cu he thong", "device manager", "disk management", "services", "task manager", "event viewer", "registry editor", "quan ly thiet bi", "quan ly o dia", "dich vu",
			"nhat ky su kien", "regedit", "devmgmt", "diskmgmt"
		}, ToolsSearchGroup.System, "BtnSysToolsDeviceManager"),
		E("Repair", "", "Khởi động lại vào BIOS/UEFI", new string[8] { "bios", "uefi", "vao bios", "vao uefi", "khoi dong lai bios", "firmware", "cai dat bios", "restart to bios" }, ToolsSearchGroup.System, "BtnRestartFirmware"),
		E("Repair", "", "Sao lưu / Khôi phục Driver", new string[9] { "sao luu driver", "khoi phuc driver", "backup driver", "restore driver", "pnputil", "export driver", "driver", "cai lai windows", "luu driver" }, ToolsSearchGroup.System, "BtnDriverBackup"),
		E("Repair", "", "Điểm khôi phục hệ thống", new string[7] { "diem khoi phuc", "restore point", "khoi phuc he thong", "system restore", "checkpoint", "tao diem khoi phuc", "hoan tac" }, ToolsSearchGroup.System, "BtnCreateRestorePoint"),
		E("Printer", "", "Sửa máy in", new string[5] { "may in", "printer", "sua may in", "khong in duoc", "in khong duoc" }, ToolsSearchGroup.Repair, null),
		E("Printer", "", "Sửa lỗi máy in chia sẻ LAN", new string[12]
		{
			"0x0000011b", "11b", "0x709", "709", "0x7c", "chia se may in", "may in lan", "in qua mang", "may in mang lan", "share printer",
			"khong ket noi may in", "rpc"
		}, ToolsSearchGroup.Repair, "PnlPrinterResult"),
		E("Printer", "", "Sửa máy in theo mã lỗi", new string[11]
		{
			"ma loi may in", "0x", "6d9", "7e", "771", "3eb", "bcb", "6ba", "0x00000005", "loi may in",
			"error code printer"
		}, ToolsSearchGroup.Repair, "TxtPrinterErrorCode"),
		E("Printer", "", "Chia sẻ máy in LAN / thêm máy in chia sẻ", new string[9] { "chia se may in", "share printer", "them may in chia se", "ket noi may in mang", "may in lan", "tai khoan may chu in", "mat khau may in", "cmdkey", "credential" }, ToolsSearchGroup.Repair, "PnlPrinterResult"),
		E("Printer", "", "Tự tìm & cài máy in trong mạng", new string[17]
		{
			"tim may in", "cai may in", "tu cai may in", "tu tim may in", "quet may in", "cai may in mang", "tim may in trong mang", "cai tat ca may in", "add printer", "network printer",
			"scan printer", "install printer", "jetdirect", "9100", "ipp", "lpr", "may in wifi"
		}, ToolsSearchGroup.Repair, "PnlNetPrinterScan"),
		E("Printer", "", "Gỡ máy in trùng (Copy 1)", new string[4] { "copy 1", "may in trung", "ban sao may in", "duplicate printer" }, ToolsSearchGroup.Repair, "PnlPrinterResult"),
		E("Printer", "", "Sửa lỗi máy in", new string[31]
		{
			"may in", "printer", "sua loi may in", "spooler", "ket giay", "het muc", "het giay", "wsd", "snmp", "trang test",
			"in trang test", "hang doi in", "may in mat", "muc", "giay", "offline", "may in offline", "spooler tu tat", "spooler sap", "spooler crash",
			"thu muc spool", "spool folder", "may in ma", "ghost printer", "nhat ky in", "printnotify", "print processor", "0x6ba", "0x52e", "0x57",
			"0x5b3"
		}, ToolsSearchGroup.Repair, "PnlPrinterResult")
	};

	private static readonly string[] PopularKeywords = new string[16]
	{
		"dns", "pin", "driver", "zalo", "update", "bitlocker", "wifi", "duplicate", "stale", "sfc",
		"tpm", "khoi dong", "bloatware", "temp", "ban quyen", "diem khoi phuc"
	};

	public static IReadOnlyList<SearchEntry> AllEntries => Catalog;

	public static string GroupLabel(ToolsSearchGroup g)
	{
		return g switch
		{
			ToolsSearchGroup.Cleanup => "Dọn dẹp", 
			ToolsSearchGroup.Security => "Bảo mật", 
			ToolsSearchGroup.System => "Hệ thống", 
			ToolsSearchGroup.Repair => "Sửa lỗi", 
			_ => "Tất cả", 
		};
	}

	public static string PageLabel(string tag)
	{
		return tag switch
		{
			"Device" => "Test thiết bị", 
			"Disk" => "Dung lượng ổ", 
			"Clean" => "Dọn rác & Zalo", 
			"Duplicate" => "Dọn rác & Zalo", 
			"Update" => "Windows Update", 
			"Version" => "Khóa phiên bản", 
			"DriverBlock" => "Chặn Driver Update", 
			"Startup" => "Ứng dụng khởi động", 
			"Bloatware" => "Gỡ Bloatware", 
			"Firewall" => "Chặn ứng dụng (Firewall)", 
			"Saver" => "Tiết kiệm pin", 
			"Tray" => "Khay hệ thống", 
			"Lunar" => "Lịch vạn niên", 
			"Repair" => "Mạng & Sửa lỗi Win", 
			"Printer" => "Sửa máy in", 
			"BitLocker" => "BitLocker", 
			"Defender" => "Windows Defender", 
			"Tweaks" => "Tinh chỉnh Windows", 
			_ => tag ?? "", 
		};
	}

	public static Tuple<string, int[]> NormalizeWithMap(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return Tuple.Create("", new int[0]);
		}
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		List<int> list = new List<int>(s.Length);
		for (int i = 0; i < s.Length; i++)
		{
			char c = s[i];
			switch (c)
			{
			case 'đ':
				stringBuilder.Append('d');
				list.Add(i);
				continue;
			case 'Đ':
				stringBuilder.Append('d');
				list.Add(i);
				continue;
			}
			if (char.IsSurrogate(c))
			{
				stringBuilder.Append(c);
				list.Add(i);
				continue;
			}
			string text = c.ToString().Normalize(NormalizationForm.FormD);
			foreach (char c2 in text)
			{
				if (CharUnicodeInfo.GetUnicodeCategory(c2) != UnicodeCategory.NonSpacingMark)
				{
					stringBuilder.Append(char.ToLowerInvariant(c2));
					list.Add(i);
				}
			}
		}
		string text2 = stringBuilder.ToString();
		StringBuilder stringBuilder2 = new StringBuilder(text2.Length);
		List<int> list2 = new List<int>(text2.Length);
		bool flag = true;
		for (int k = 0; k < text2.Length; k++)
		{
			if (char.IsWhiteSpace(text2[k]))
			{
				if (!flag)
				{
					stringBuilder2.Append(' ');
					list2.Add(list[k]);
					flag = true;
				}
			}
			else
			{
				stringBuilder2.Append(text2[k]);
				list2.Add(list[k]);
				flag = false;
			}
		}
		while (stringBuilder2.Length > 0 && stringBuilder2[stringBuilder2.Length - 1] == ' ')
		{
			stringBuilder2.Length--;
			list2.RemoveAt(list2.Count - 1);
		}
		return Tuple.Create(stringBuilder2.ToString(), list2.ToArray());
	}

	public static string Normalize(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		return NormalizeWithMap(s).Item1;
	}

	private static Tuple<int, int, int> ScoreField(string normQuery, string normField)
	{
		if (string.IsNullOrEmpty(normQuery) || string.IsNullOrEmpty(normField))
		{
			return Tuple.Create(0, -1, 0);
		}
		if (normField == normQuery)
		{
			return Tuple.Create(1000, 0, normField.Length);
		}
		if (normField.StartsWith(normQuery, StringComparison.Ordinal))
		{
			return Tuple.Create(800, 0, normQuery.Length);
		}
		int num = normField.IndexOf(normQuery, StringComparison.Ordinal);
		if (num >= 0)
		{
			return Tuple.Create(600, num, normQuery.Length);
		}
		if (normQuery.IndexOf(' ') >= 0)
		{
			string[] array = normQuery.Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
			bool flag = true;
			int num2 = int.MaxValue;
			string[] array2 = array;
			foreach (string value in array2)
			{
				int num3 = normField.IndexOf(value, StringComparison.Ordinal);
				if (num3 < 0)
				{
					flag = false;
					break;
				}
				if (num3 < num2)
				{
					num2 = num3;
				}
			}
			if (flag)
			{
				return Tuple.Create(550, num2, normQuery.Length);
			}
		}
		int num4 = 0;
		int num5 = -1;
		int num6 = -1;
		for (int j = 0; j < normField.Length; j++)
		{
			if (num4 >= normQuery.Length)
			{
				break;
			}
			if (normField[j] == normQuery[num4])
			{
				if (num5 < 0)
				{
					num5 = j;
				}
				num6 = j;
				num4++;
			}
		}
		if (num4 == normQuery.Length)
		{
			return Tuple.Create(300, num5, num6 - num5 + 1);
		}
		return Tuple.Create(0, -1, 0);
	}

	public static Tuple<int, int> FindHighlight(string text, string query)
	{
		if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(query))
		{
			return Tuple.Create(-1, 0);
		}
		string text2 = Normalize(query);
		if (text2.Length == 0)
		{
			return Tuple.Create(-1, 0);
		}
		Tuple<string, int[]> tuple = NormalizeWithMap(text);
		Tuple<int, int, int> tuple2 = ScoreField(text2, tuple.Item1);
		if (tuple2.Item1 <= 0 || tuple2.Item2 < 0)
		{
			return Tuple.Create(-1, 0);
		}
		int[] item = tuple.Item2;
		int num = item[tuple2.Item2];
		int num2 = item[Math.Min(tuple2.Item2 + tuple2.Item3 - 1, item.Length - 1)] + 1;
		return Tuple.Create(num, num2 - num);
	}

	public static bool ContainsNormalized(string text, string normalizedQuery)
	{
		if (string.IsNullOrEmpty(normalizedQuery))
		{
			return true;
		}
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		return Normalize(text).IndexOf(normalizedQuery, StringComparison.Ordinal) >= 0;
	}

	private static SearchEntry E(string page, string sub, string title, string[] kw, ToolsSearchGroup g, string scroll, string action = null)
	{
		return new SearchEntry
		{
			PageTag = page,
			SubTab = (sub ?? ""),
			Title = title,
			Keywords = kw,
			Group = g,
			ScrollTarget = scroll,
			Action = action
		};
	}

	public static List<SearchResult> Search(string query, ToolsSearchGroup groupFilter)
	{
		List<SearchResult> list = new List<SearchResult>();
		string text = Normalize(query);
		if (text.Length == 0)
		{
			return list;
		}
		for (int i = 0; i < Catalog.Length; i++)
		{
			SearchEntry searchEntry = Catalog[i];
			if (groupFilter != ToolsSearchGroup.All && searchEntry.Group != groupFilter)
			{
				continue;
			}
			int num = 0;
			int hlStart = -1;
			int hlLength = 0;
			Tuple<string, int[]> tuple = NormalizeWithMap(searchEntry.Title);
			Tuple<int, int, int> tuple2 = ScoreField(text, tuple.Item1);
			if (tuple2.Item1 > num)
			{
				num = tuple2.Item1;
				if (tuple2.Item2 >= 0)
				{
					int[] item = tuple.Item2;
					int num2 = item[tuple2.Item2];
					int num3 = item[Math.Min(tuple2.Item2 + tuple2.Item3 - 1, item.Length - 1)] + 1;
					hlStart = num2;
					hlLength = num3 - num2;
				}
			}
			if (searchEntry.Keywords != null)
			{
				string[] keywords = searchEntry.Keywords;
				foreach (string s in keywords)
				{
					Tuple<int, int, int> tuple3 = ScoreField(text, Normalize(s));
					if (tuple3.Item1 > num)
					{
						num = tuple3.Item1;
						hlStart = -1;
						hlLength = 0;
					}
				}
			}
			if (num == 0 && text.IndexOf(' ') > 0)
			{
				string all = tuple.Item1 + " | " + ((searchEntry.Keywords == null) ? "" : string.Join(" | ", searchEntry.Keywords.Select(Normalize)));
				string[] array = text.Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
				int num4 = array.Count((string t) => all.IndexOf(t, StringComparison.Ordinal) >= 0);
				if (num4 == array.Length)
				{
					num = 450;
				}
				else if (array.Length >= 3 && num4 == array.Length - 1)
				{
					num = 380;
				}
			}
			if (num > 0)
			{
				list.Add(new SearchResult
				{
					Entry = searchEntry,
					Score = num,
					HlStart = hlStart,
					HlLength = hlLength
				});
			}
		}
		list.Sort((SearchResult a, SearchResult b) =>
		{
			int num5 = b.Score.CompareTo(a.Score);
			if (num5 != 0)
			{
				return num5;
			}
			num5 = Normalize(a.Entry.Title).Length.CompareTo(Normalize(b.Entry.Title).Length);
			return (num5 != 0) ? num5 : string.CompareOrdinal(a.Entry.Title, b.Entry.Title);
		});
		return list;
	}

	public static List<string> Suggest(string query, int max = 3)
	{
		string text = Normalize(query);
		List<Tuple<int, string>> list = new List<Tuple<int, string>>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		string[] popularKeywords = PopularKeywords;
		foreach (string text2 in popularKeywords)
		{
			if (!hashSet.Add(text2))
			{
				continue;
			}
			int num = 0;
			if (text2.StartsWith(text, StringComparison.Ordinal) || text.StartsWith(text2, StringComparison.Ordinal))
			{
				num = 100;
			}
			else
			{
				int num2 = 0;
				for (int j = 0; j < Math.Min(text2.Length, text.Length) && text2[j] == text[j]; j++)
				{
					num2++;
				}
				if (num2 >= 2)
				{
					num = 40 + num2;
				}
				else
				{
					int num3 = 0;
					for (int k = 0; k < text2.Length; k++)
					{
						if (num3 >= text.Length)
						{
							break;
						}
						if (text2[k] == text[num3])
						{
							num3++;
						}
					}
					if (num3 == text.Length)
					{
						num = 20;
					}
				}
			}
			if (num > 0)
			{
				list.Add(Tuple.Create(num, text2));
			}
		}
		list.Sort((Tuple<int, string> a, Tuple<int, string> b) =>
		{
			int num4 = b.Item1.CompareTo(a.Item1);
			return (num4 == 0) ? string.CompareOrdinal(a.Item2, b.Item2) : num4;
		});
		List<string> list2 = new List<string>();
		foreach (Tuple<int, string> item in list)
		{
			if (list2.Count >= max)
			{
				break;
			}
			list2.Add(item.Item2);
		}
		if (list2.Count == 0)
		{
			list2.AddRange(new string[3] { "dns", "pin", "driver" });
		}
		return list2;
	}
}
