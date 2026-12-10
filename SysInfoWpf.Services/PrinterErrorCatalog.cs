using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services;

public static class PrinterErrorCatalog
{
	public enum FixStep
	{
		RestartSpooler,
		ClearSpool,
		FirewallSharing,
		NetworkServices,
		CopyMscms,
		PrintFeatures,
		BringOnline,
		LegacyDefault,
		ShareRpcFix,
		OpenCredentials,
		SpoolFolder,
		DriverInstall,
		SpoolerCrash,
		GhostScan
	}

	public sealed class ErrorInfo
	{
		public string Code;

		public string Short;

		public string Cause;

		public string Where;

		public FixStep[] Steps;

		public string After;
	}

	public enum Side
	{
		Client,
		Server,
		Both
	}

	public static readonly IReadOnlyList<ErrorInfo> All = new ErrorInfo[23]
	{
		I("0x0000011b", "Không kết nối được máy in chia sẻ", "Cả 2 máy", "Bản vá PrintNightmare bắt mã hóa RPC; máy chủ in và máy khách lệch mức xác thực.", "Khởi động lại cả 2 máy rồi kết nối lại \\\\TênMáy\\TênMáyIn. Cách bền nhất: kết nối thẳng bằng IP máy in.", FixStep.ShareRpcFix, FixStep.RestartSpooler),
		I("0x0000007c", "Lỗi kết nối máy in chia sẻ (Windows 11)", "Máy khách", "Windows 11 22H2+ đổi RPC in sang TCP; máy chủ in cũ chỉ nghe named pipes.", "Kết nối lại máy in chia sẻ.", FixStep.ShareRpcFix, FixStep.RestartSpooler),
		I("0x00000bc4", "Không tìm thấy máy in trên mạng", "Máy khách", "Windows 11 22H2+: RPC over TCP bị chặn / máy chủ in không hỗ trợ.", "Kết nối lại bằng \\\\IP-máy-chủ\\TênMáyIn.", FixStep.ShareRpcFix, FixStep.FirewallSharing, FixStep.RestartSpooler),
		I("0x00000709", "Không đặt được máy in mặc định", "Máy khách", "Windows tự quản lý máy in mặc định, hoặc kết nối qua tên bí danh (CNAME).", "Đặt lại máy in mặc định; nếu là máy in chia sẻ hãy kết nối bằng tên máy thật.", FixStep.LegacyDefault, FixStep.ShareRpcFix, FixStep.RestartSpooler),
		I("0x000006d9", "Không bật được chia sẻ máy in", "Máy chủ in", "Dịch vụ Windows Firewall đang tắt — Windows không cho chia sẻ máy in khi tường lửa tắt.", "Chia sẻ lại máy in: Properties → Sharing → Share this printer.", FixStep.FirewallSharing, FixStep.RestartSpooler),
		I("0x00000040", "Mất kết nối tới máy chủ in", "Cả 2 máy", "Tường lửa chặn chia sẻ hoặc máy chủ in đã đổi IP / tắt.", "Ping thử máy chủ in; kết nối lại bằng IP.", FixStep.FirewallSharing, FixStep.NetworkServices),
		I("0x00000035", "Không tìm thấy đường dẫn mạng", "Cả 2 máy", "Dịch vụ chia sẻ (Workstation/Server) tắt hoặc Network Discovery bị chặn.", "Kết nối lại bằng \\\\IP-máy-chủ\\TênMáyIn.", FixStep.NetworkServices, FixStep.FirewallSharing),
		I("0x00000bcb", "Không truy cập được máy in chia sẻ", "Máy khách", "Dịch vụ Workstation/Server hoặc tìm thiết bị đang tắt.", "Thêm lại máy in chia sẻ.", FixStep.NetworkServices, FixStep.FirewallSharing, FixStep.RestartSpooler),
		I("0x000006ba", "Dịch vụ in (Spooler) không chạy", "Máy đang báo lỗi", "Dịch vụ Print Spooler dừng / bị crash do driver lỗi.", "Nếu Spooler tự dừng lại liên tục: bấm “Spooler hay tự tắt: tìm thủ phạm” để cô lập driver / thành phần của hãng gây lỗi.", FixStep.SpoolerCrash, FixStep.SpoolFolder, FixStep.ClearSpool, FixStep.RestartSpooler),
		I("0x0000052e", "Sai tài khoản / mật khẩu máy chủ in", "Máy khách", "Đăng nhập máy chủ in thất bại: tài khoản không tồn tại, sai mật khẩu, hoặc tài khoản không có mật khẩu.", "Lưu đúng tài khoản + mật khẩu của máy chủ in (tab Mật khẩu máy chủ in) rồi kết nối lại.", FixStep.OpenCredentials, FixStep.NetworkServices, FixStep.RestartSpooler),
		I("0x00000057", "Tham số không hợp lệ khi cài máy in", "Máy khách", "Driver cũ / hỏng còn sót, hoặc driver của máy chủ in không hợp với máy khách (32/64-bit, Type 3/4).", "Cài sẵn đúng driver 64-bit của hãng trên máy khách rồi thêm lại máy in.", FixStep.DriverInstall, FixStep.ClearSpool, FixStep.RestartSpooler),
		I("0x000005b3", "Không hoàn tất được thao tác máy in", "Máy khách", "Driver máy in chia sẻ cần cài kiểu tương tác / chính sách Point and Print chặn cài driver từ máy chủ in.", "Cài sẵn đúng driver trên máy khách rồi kết nối lại máy in chia sẻ.", FixStep.DriverInstall, FixStep.ShareRpcFix, FixStep.RestartSpooler),
		I("0x00000003", "Không tìm thấy đường dẫn thư mục in", "Máy đang báo lỗi", "Thư mục spool / thư mục driver in bị xóa hoặc đổi đường dẫn.", "In lại; vẫn lỗi thì gỡ máy in rồi thêm lại.", FixStep.SpoolFolder, FixStep.CopyMscms, FixStep.RestartSpooler),
		I("0x00000006", "Phiên in không hợp lệ", "Máy đang báo lỗi", "Spooler giữ kết nối cũ tới máy in / máy chủ in đã mất (hay gặp sau ngủ máy hoặc đổi mạng).", "In lại. Nếu là máy in chia sẻ đã gỡ, dọn máy in chia sẻ “ma”.", FixStep.GhostScan, FixStep.ClearSpool, FixStep.RestartSpooler),
		I("0x00000005", "Bị từ chối, đòi tài khoản", "Máy khách", "Máy chủ in yêu cầu tài khoản / mật khẩu, hoặc tài khoản đã lưu bị sai.", "Trong Credential Manager → Windows Credentials → Add: nhập tên máy chủ in + tài khoản của máy chủ in.", FixStep.OpenCredentials, FixStep.RestartSpooler),
		I("0x0000007e", "Thiếu file driver máy in", "Cả 2 máy", "Thiếu mscms.dll trong thư mục driver in (hay gặp sau cập nhật Windows) hoặc driver sai kiến trúc 32/64-bit.", "Thêm lại máy in; vẫn lỗi thì cài driver 64-bit đúng hãng.", FixStep.CopyMscms, FixStep.ClearSpool, FixStep.RestartSpooler),
		I("0x00000012", "Hàng đợi in bị hỏng", "Máy đang báo lỗi", "Tệp in kẹt hoặc thư mục spool hỏng.", "In lại tài liệu.", FixStep.ClearSpool, FixStep.CopyMscms, FixStep.RestartSpooler),
		I("0x000003eb", "Không cài được máy in", "Máy khách", "Thiếu thành phần in của Windows (Internet Printing / LPR) hoặc driver cũ còn sót.", "Thêm lại máy in. Có thể cần khởi động lại máy.", FixStep.PrintFeatures, FixStep.ClearSpool, FixStep.RestartSpooler),
		I("0x000003e3", "Lệnh in bị hủy giữa chừng", "Máy đang báo lỗi", "Spool hỏng / driver lệch / cổng lỗi.", "In lại; vẫn lỗi thì cài lại driver.", FixStep.ClearSpool, FixStep.RestartSpooler),
		I("0x00000771", "Máy in báo Offline", "Máy đang báo lỗi", "Windows đánh dấu \"Use Printer Offline\" hoặc SNMP báo sai trạng thái máy in mạng.", "Kiểm tra máy in đã bật + cùng mạng; in thử trang test.", FixStep.BringOnline, FixStep.ClearSpool, FixStep.RestartSpooler),
		I("0x00000002", "Không tìm thấy file driver", "Máy đang báo lỗi", "Hàng đợi hỏng hoặc thiếu file driver.", "Gỡ máy in rồi thêm lại.", FixStep.ClearSpool, FixStep.CopyMscms, FixStep.RestartSpooler),
		I("0x00004005", "Cần mật khẩu máy chủ in", "Máy khách", "Máy chủ in đòi tài khoản / mật khẩu, hoặc dịch vụ chia sẻ mạng đang tắt.", "Lưu tài khoản máy chủ in (tab Mật khẩu máy chủ in) rồi kết nối lại máy in chia sẻ.", FixStep.NetworkServices, FixStep.OpenCredentials, FixStep.RestartSpooler),
		I("Policy", "Chính sách chặn tải driver", "Máy khách", "Chính sách Point and Print chặn máy khách tự tải driver từ máy chủ in.", "Kết nối lại máy in chia sẻ; vẫn lỗi thì cài sẵn đúng driver máy in trên máy khách.", FixStep.ShareRpcFix, FixStep.RestartSpooler)
	};

	public const string PolicyCode = "Policy";

	private static ErrorInfo I(string code, string shortLabel, string where, string cause, string after, params FixStep[] steps)
	{
		return new ErrorInfo
		{
			Code = code,
			Short = shortLabel,
			Where = where,
			Cause = cause,
			After = after,
			Steps = steps
		};
	}

	public static Side SideOf(ErrorInfo e)
	{
		string text = (e?.Where ?? "").ToLowerInvariant();
		if (text == "máy khách")
		{
			return Side.Client;
		}
		if (text == "máy chủ in")
		{
			return Side.Server;
		}
		return Side.Both;
	}

	public static ErrorInfo Find(string code)
	{
		string c = NormalizeCode(code);
		if (c.Length == 0)
		{
			return null;
		}
		ErrorInfo errorInfo = All.FirstOrDefault((ErrorInfo e) => NormalizeCode(e.Code) == c);
		if (errorInfo == null && c.Length == 8 && c.StartsWith("8007", StringComparison.Ordinal))
		{
			string low = c.Substring(4).TrimStart('0');
			errorInfo = All.FirstOrDefault((ErrorInfo e) => NormalizeCode(e.Code) == low);
		}
		return errorInfo;
	}

	public static bool MatchesQuery(ErrorInfo e, string query)
	{
		string text = (query ?? "").Trim();
		if (text.Length == 0)
		{
			return true;
		}
		if (Find(text) == e)
		{
			return true;
		}
		string text2 = NormalizeCode(text);
		if (text2.Length > 0 && NormalizeCode(e.Code).Contains(text2))
		{
			return true;
		}
		return (e.Short ?? "").IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0;
	}

	public static string NormalizeCode(string code)
	{
		string text = (code ?? "").Trim().ToLowerInvariant();
		if (text.StartsWith("0x"))
		{
			text = text.Substring(2);
		}
		text = text.TrimStart('0');
		string text2 = text;
		for (int i = 0; i < text2.Length; i++)
		{
			if (!Uri.IsHexDigit(text2[i]))
			{
				return "";
			}
		}
		return text;
	}

	public static string StepLabel(FixStep s)
	{
		return s switch
		{
			FixStep.RestartSpooler => "Khởi động lại Print Spooler (tự chạy cùng Windows)", 
			FixStep.ClearSpool => "Xóa tài liệu in bị kẹt trong hàng đợi", 
			FixStep.FirewallSharing => "Bật Windows Firewall + mở luật Chia sẻ máy in / Tìm thiết bị mạng", 
			FixStep.NetworkServices => "Bật dịch vụ chia sẻ mạng (Workstation, Server) + dịch vụ tìm thiết bị", 
			FixStep.CopyMscms => "Bổ sung mscms.dll vào thư mục driver in (nếu thiếu)", 
			FixStep.PrintFeatures => "Bật thành phần Internet Printing Client + LPR Port Monitor", 
			FixStep.BringOnline => "Bỏ chế độ \"Use Printer Offline\" + tắt SNMP trên cổng mạng", 
			FixStep.LegacyDefault => "Tắt \"Windows tự quản lý máy in mặc định\"", 
			FixStep.ShareRpcFix => "Sửa RPC chia sẻ LAN (hỏi xác nhận, có hoàn tác)", 
			FixStep.OpenCredentials => "Mở Credential Manager để lưu tài khoản máy chủ in", 
			FixStep.SpoolFolder => "Kiểm tra + sửa thư mục spool (đường dẫn, quyền, ghi thử)", 
			FixStep.DriverInstall => "Sửa lỗi không cài được driver (thành phần in, mscms, gỡ driver cũ còn sót)", 
			FixStep.SpoolerCrash => "Đọc nhật ký sự cố: tìm thành phần làm Spooler sập", 
			FixStep.GhostScan => "Tìm máy in chia sẻ “ma” (chỉ liệt kê)", 
			_ => s.ToString(), 
		};
	}

	public static List<string> BrandTips(string printerName, string driverName)
	{
		string text = (printerName + " " + driverName).ToLowerInvariant();
		List<string> list = new List<string>();
		if (text.Contains("canon") && (text.Contains("lbp") || text.Contains("capt")))
		{
			list.Add("Canon LBP (driver CAPT): lỗi \"Communication error\" → Properties → Ports → BỎ tích \"Enable bidirectional support\", rút cáp USB 10 giây rồi cắm lại.");
			list.Add("CAPT không chia sẻ được qua WSD: máy khách nên thêm bằng \\\\TênMáy\\TênMáyIn và cài cùng driver CAPT 64-bit.");
		}
		else if (text.Contains("canon"))
		{
			list.Add("Canon in mạng: dùng cổng TCP/IP Standard thay cổng CNBJNP/WSD nếu máy in hay mất kết nối.");
		}
		if (text.Contains("hp ") || text.StartsWith("hp") || text.Contains("hewlett"))
		{
			list.Add("HP: chạy \"HP Print and Scan Doctor\" để sửa driver/cổng; máy in mạng nên đặt IP tĩnh trên router.");
		}
		if (text.Contains("epson"))
		{
			list.Add("Epson: lỗi kẹt hàng đợi thường do EPSON Status Monitor — tắt \"Status Monitor\" trong Printing Preferences → Maintenance.");
		}
		if (text.Contains("brother"))
		{
			list.Add("Brother: máy in mạng hay Offline khi đổi IP — đặt IP tĩnh, rồi dùng \"Chuyển sang cổng TCP/IP\".");
		}
		if (text.Contains("ricoh") || text.Contains("konica") || text.Contains("xerox") || text.Contains("kyocera") || text.Contains("sharp") || text.Contains("toshiba"))
		{
			list.Add("Máy photocopy văn phòng: dùng driver PCL6 + cổng TCP/IP 9100 (Raw); bật \"Enable SNMP\" thường gây báo Offline sai → tắt SNMP.");
		}
		if (text.Contains("xprinter") || text.Contains("pos-58") || text.Contains("pos-80") || text.Contains("pos58") || text.Contains("pos80") || text.Contains("thermal") || text.Contains("xp-"))
		{
			list.Add("Máy in nhiệt / hóa đơn (Xprinter, POS-58/80): chọn đúng cổng USB00x, khổ giấy 58/80 mm trong Printing Preferences; nếu in trắng hãy đổi sang driver \"Generic / Text Only\" để kiểm tra.");
		}
		if (text.Contains("pantum"))
		{
			list.Add("Pantum: cài lại driver bản mới nhất từ pantum.com; lỗi Offline qua Wi-Fi → dùng cổng TCP/IP với IP tĩnh.");
		}
		if (text.Contains("samsung"))
		{
			list.Add("Samsung (đã chuyển sang HP): tải \"Samsung Universal Print Driver\" từ trang HP.");
		}
		return list;
	}
}
