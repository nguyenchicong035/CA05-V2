using System.Collections.Generic;

namespace SysInfoWpf.Services.Office;

public static class OfficeErrorCatalog
{
	private static readonly Dictionary<OfficeErrorCode, (string, string, string, string, string, string, bool)> Map = new Dictionary<OfficeErrorCode, (string, string, string, string, string, string, bool)>
	{
		[OfficeErrorCode.None] = ("Không có lỗi", "No error", "Thao tác đã hoàn tất.", "The operation completed.", "Không cần làm gì thêm.", "No action needed.", false),
		[OfficeErrorCode.NoInternet] = ("Không có kết nối Internet", "No internet connection", "Máy chưa kết nối mạng hoặc mạng không ra được Internet.", "The PC is offline or the network has no internet access.", "Kết nối Wi-Fi hoặc cáp mạng, mở thử một trang web rồi thử lại.", "Connect to Wi-Fi or a network cable, open a website to check, then try again.", true),
		[OfficeErrorCode.MicrosoftUnreachable] = ("Không kết nối được máy chủ Microsoft", "Cannot reach Microsoft servers", "Tường lửa, proxy, DNS hoặc mạng công ty chặn máy chủ tải Office của Microsoft.", "A firewall, proxy, DNS or company network is blocking Microsoft's Office download servers.", "Thử mạng khác (VD điểm phát từ điện thoại), tắt VPN / proxy rồi thử lại.", "Try another network (for example a phone hotspot), turn off VPN / proxy, then try again.", true),
		[OfficeErrorCode.DownloadInterrupted] = ("Tải xuống bị gián đoạn", "Download interrupted", "Mạng chập chờn hoặc bị ngắt giữa chừng khi tải bộ cài.", "The network dropped or became unstable while downloading the installer.", "Giữ mạng ổn định rồi bấm thử lại. Phần đã tải sẽ được kiểm lại.", "Keep the network stable and retry. Already downloaded parts are checked again.", true),
		[OfficeErrorCode.BadFile] = ("Tệp tải về bị hỏng", "Downloaded file is corrupt", "Tệp tải về không đầy đủ hoặc không đọc được.", "The downloaded file is incomplete or unreadable.", "Xóa bộ cài đã tải trong thư mục làm việc rồi tải lại.", "Delete the downloaded installer in the working folder and download again.", true),
		[OfficeErrorCode.BadSignature] = ("Chữ ký số không hợp lệ", "Invalid digital signature", "Office Deployment Tool tải về không có chữ ký hợp lệ của Microsoft. Tệp có thể bị thay đổi trên đường truyền.", "The downloaded Office Deployment Tool has no valid Microsoft signature. The file may have been altered in transit.", "Không chạy tệp này. Kiểm tra mạng (proxy, phần mềm chặn quảng cáo) rồi tải lại.", "Do not run this file. Check the network (proxy, ad blocker) and download again.", true),
		[OfficeErrorCode.LowDiskSpace] = ("Ổ đĩa không đủ dung lượng", "Not enough disk space", "Ổ hệ thống hoặc ổ chứa thư mục làm việc còn quá ít chỗ trống để tải và cài Office.", "The system drive or the working folder's drive does not have enough free space to download and install Office.", "Giải phóng ít nhất 10 GB rồi thử lại, hoặc chọn thư mục làm việc ở ổ khác.", "Free up at least 10 GB and try again, or choose a working folder on another drive.", true),
		[OfficeErrorCode.NotAdmin] = ("Cần quyền quản trị", "Administrator rights required", "Cài Office cần quyền quản trị Windows.", "Installing Office requires Windows administrator rights.", "Đăng nhập tài khoản quản trị hoặc chạy CA05 với quyền quản trị.", "Sign in with an administrator account or run CA05 as administrator.", true),
		[OfficeErrorCode.UacDenied] = ("Đã từ chối hộp thoại UAC", "UAC prompt was declined", "Hộp thoại Kiểm soát tài khoản người dùng (UAC) bị từ chối hoặc đóng.", "The User Account Control (UAC) prompt was declined or closed.", "Bấm thử lại và chọn Có trong hộp thoại UAC.", "Retry and choose Yes in the UAC prompt.", true),
		[OfficeErrorCode.OfficeAppsRunning] = ("Ứng dụng Office đang mở", "Office apps are running", "Word, Excel, Outlook hoặc ứng dụng Office khác đang chạy nên không cài được.", "Word, Excel, Outlook or another Office app is running, so setup cannot continue.", "Lưu tài liệu, đóng hết ứng dụng Office rồi thử lại.", "Save your documents, close all Office apps, then try again.", true),
		[OfficeErrorCode.ConflictingOffice] = ("Có bản Office khác gây xung đột", "Conflicting Office version", "Máy đang có bản Office cài kiểu MSI hoặc khác kiến trúc / phiên bản, không cài chồng được.", "An MSI-based Office or an Office with a different architecture / version is installed and cannot be installed over.", "Gỡ bản Office cũ trong Cài đặt Windows > Ứng dụng (sao lưu dữ liệu trước), khởi động lại rồi thử lại.", "Uninstall the old Office in Windows Settings > Apps (back up your data first), restart, then try again.", true),
		[OfficeErrorCode.InvalidProductId] = ("Mã sản phẩm không hợp lệ", "Invalid product ID", "Sản phẩm đã chọn không có trong danh mục hoặc Microsoft không nhận mã sản phẩm này.", "The selected product is not in the catalog or Microsoft does not accept this product ID.", "Chọn lại sản phẩm trong danh sách. Nếu vẫn lỗi, cập nhật CA05.", "Select the product from the list again. If the error persists, update CA05.", false),
		[OfficeErrorCode.IncompatibleChannel] = ("Kênh cập nhật không tương thích", "Incompatible update channel", "Kênh cập nhật của Office đang có khác kênh của sản phẩm định cài.", "The installed Office uses a different update channel from the product being installed.", "Gỡ bản Office đang có hoặc chọn sản phẩm cùng kênh, rồi thử lại.", "Uninstall the existing Office or choose a product on the same channel, then try again.", false),
		[OfficeErrorCode.InvalidConfig] = ("Cấu hình không hợp lệ", "Invalid configuration", "Lựa chọn ứng dụng, ngôn ngữ hoặc sản phẩm không hợp lệ cho Office Deployment Tool.", "The selected apps, languages or product are not valid for the Office Deployment Tool.", "Kiểm tra lại lựa chọn: ít nhất 1 ứng dụng, ít nhất 1 ngôn ngữ.", "Review your choices: at least 1 app and at least 1 language.", false),
		[OfficeErrorCode.WrongArchitecture] = ("Sai kiến trúc 32/64-bit", "Wrong 32/64-bit architecture", "Windows 32-bit không cài được Office 64-bit, hoặc kiến trúc đã chọn khác Office đang có.", "64-bit Office cannot be installed on 32-bit Windows, or the selected architecture differs from the installed Office.", "Chọn Tự động để CA05 chọn kiến trúc phù hợp.", "Choose Automatic so CA05 picks the right architecture.", false),
		[OfficeErrorCode.UnsupportedWindows] = ("Windows không được hỗ trợ", "Unsupported Windows", "Phiên bản Windows này không đáp ứng yêu cầu hệ thống của sản phẩm Office đã chọn.", "This Windows version does not meet the system requirements of the selected Office product.", "Cập nhật lên Windows 10 / 11 còn được hỗ trợ rồi thử lại.", "Update to a supported Windows 10 / 11 version, then try again.", false),
		[OfficeErrorCode.BlockedBySecuritySoftware] = ("Phần mềm bảo mật chặn cài đặt", "Blocked by security software", "Phần mềm diệt virus hoặc chính sách bảo mật chặn trình cài Office.", "Antivirus software or a security policy blocked the Office installer.", "Kiểm tra lịch sử của phần mềm bảo mật, cho phép trình cài Microsoft rồi thử lại. Không tắt hẳn bảo vệ.", "Check your security software's history, allow the Microsoft installer, then try again. Do not turn protection off completely.", true),
		[OfficeErrorCode.InterruptedPreviously] = ("Lần cài trước bị gián đoạn", "Previous installation was interrupted", "Lần cài trước chưa xong (mất điện, tắt máy hoặc bị hủy).", "A previous installation did not finish (power loss, shutdown or cancel).", "Khởi động lại máy rồi chạy lại. Nếu vẫn lỗi, dùng công cụ Microsoft Support and Recovery Assistant.", "Restart the PC and run again. If it still fails, use the Microsoft Support and Recovery Assistant.", true),
		[OfficeErrorCode.OdtFailed] = ("Office Deployment Tool báo lỗi", "Office Deployment Tool failed", "Office Deployment Tool thoát với mã lỗi.", "The Office Deployment Tool exited with an error code.", "Xem nhật ký kỹ thuật, khởi động lại máy rồi thử lại.", "Check the technical log, restart the PC, then try again.", true),
		[OfficeErrorCode.RebootRequired] = ("Cần khởi động lại máy", "Restart required", "Windows hoặc Office cần khởi động lại để hoàn tất thay đổi.", "Windows or Office needs a restart to finish pending changes.", "Lưu công việc, khởi động lại máy rồi mở lại CA05.", "Save your work, restart the PC, then open CA05 again.", true),
		[OfficeErrorCode.InstallFailedAfterDownload] = ("Cài đặt thất bại sau khi tải", "Install failed after download", "Bộ cài đã tải xong nhưng bước cài không thành công.", "The installer downloaded, but the install step failed.", "Khởi động lại máy rồi thử lại. Bộ cài đã tải được dùng lại nếu còn giữ.", "Restart the PC and try again. The downloaded installer is reused if it was kept.", true),
		[OfficeErrorCode.AppsMissingAfterInstall] = ("Thiếu ứng dụng sau khi cài", "Apps missing after install", "Cài đặt báo xong nhưng không tìm thấy đủ các ứng dụng đã chọn.", "Setup reported success, but not all selected apps were found.", "Khởi động lại máy và kiểm tra lại. Nếu vẫn thiếu, chạy Sửa chữa Office trong Cài đặt Windows > Ứng dụng.", "Restart the PC and check again. If apps are still missing, run Office Repair in Windows Settings > Apps.", true),
		[OfficeErrorCode.NoLicense] = ("Chưa có giấy phép", "No license", "Office đã cài nhưng Microsoft chưa ghi nhận giấy phép nào cho máy hoặc tài khoản này.", "Office is installed, but Microsoft has not recorded a license for this PC or account.", "Mở Word, đăng nhập tài khoản Microsoft đã mua Office hoặc mua giấy phép từ Microsoft.", "Open Word and sign in with the Microsoft account that bought Office, or buy a license from Microsoft.", false),
		[OfficeErrorCode.AccountNotEntitled] = ("Tài khoản không có quyền dùng sản phẩm này", "Account not entitled to this product", "Tài khoản Microsoft đã đăng nhập không sở hữu sản phẩm Office đã cài.", "The signed-in Microsoft account does not own the installed Office product.", "Đăng nhập đúng tài khoản đã mua, hoặc kiểm tra gói tại trang tài khoản Microsoft.", "Sign in with the account that bought it, or check your plan on the Microsoft account page.", false),
		[OfficeErrorCode.OdtLinkNotFound] = ("Không tìm thấy liên kết tải ODT", "ODT download link not found", "Trang tải Office Deployment Tool của Microsoft đã đổi hoặc tạm thời không truy cập được.", "Microsoft's Office Deployment Tool download page has changed or is temporarily unavailable.", "Thử lại sau ít phút. Nếu vẫn lỗi, cập nhật CA05.", "Try again in a few minutes. If it still fails, update CA05.", true),
		[OfficeErrorCode.VolumeNotConfirmed] = ("Chưa xác nhận giấy phép Volume", "Volume License not confirmed", "Bản LTSC / Volume chỉ dành cho tổ chức có hợp đồng giấy phép Volume với Microsoft.", "LTSC / Volume editions are only for organizations with a Microsoft Volume License agreement.", "Chỉ xác nhận nếu tổ chức của bạn có giấy phép này. Khách cá nhân hãy chọn Office 2024 hoặc Microsoft 365.", "Confirm only if your organization has this license. Individuals should choose Office 2024 or Microsoft 365.", false),
		[OfficeErrorCode.ProductLocked] = ("Sản phẩm không được phép cài", "Product cannot be installed", "Sản phẩm đã hết hỗ trợ hoặc chưa xác minh được luồng cài chính thức.", "The product has reached end of support or its official install path is not verified.", "Chọn sản phẩm khác còn được Microsoft hỗ trợ.", "Choose another product that Microsoft still supports.", false),
		[OfficeErrorCode.Cancelled] = ("Đã hủy", "Cancelled", "Bạn đã hủy thao tác.", "You cancelled the operation.", "Bấm bắt đầu lại khi sẵn sàng.", "Start again when you are ready.", true),
		[OfficeErrorCode.Unknown] = ("Lỗi không xác định", "Unknown error", "Đã xảy ra lỗi chưa nhận diện được.", "An unrecognized error occurred.", "Xem nhật ký kỹ thuật, khởi động lại máy rồi thử lại.", "Check the technical log, restart the PC, then try again.", true)
	};

	public static OfficeErrorInfo Describe(OfficeErrorCode code)
	{
		if (!Map.TryGetValue(code, out var value))
		{
			value = Map[OfficeErrorCode.Unknown];
		}
		(string, string, string, string, string, string, bool) tuple = value;
		string item = tuple.Item1;
		string item2 = tuple.Item2;
		string item3 = tuple.Item3;
		string item4 = tuple.Item4;
		string item5 = tuple.Item5;
		string item6 = tuple.Item6;
		bool item7 = tuple.Item7;
		OfficeErrorInfo officeErrorInfo = new OfficeErrorInfo
		{
			Code = code
		};
		int num = (int)code;
		officeErrorInfo.Id = "OFF-" + num.ToString("000");
		officeErrorInfo.TitleVi = item;
		officeErrorInfo.TitleEn = item2;
		officeErrorInfo.CauseVi = item3;
		officeErrorInfo.CauseEn = item4;
		officeErrorInfo.FixVi = item5;
		officeErrorInfo.FixEn = item6;
		officeErrorInfo.CanRetry = item7;
		return officeErrorInfo;
	}
}
