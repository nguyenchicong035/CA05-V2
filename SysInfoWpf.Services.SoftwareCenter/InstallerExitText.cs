namespace SysInfoWpf.Services.SoftwareCenter;

public static class InstallerExitText
{
	public static string Describe(int code, bool english)
	{
		string value;
		string value2;
		switch (code)
		{
		case 0:
			value = "Cài xong";
			value2 = "Installed successfully";
			break;
		case 1602:
			value = "Người dùng đã hủy cài đặt";
			value2 = "Setup was cancelled by the user";
			break;
		case 1223:
			value = "Đã hủy (từ chối quyền quản trị hoặc bấm Hủy)";
			value2 = "Cancelled (administrator permission declined or Cancel pressed)";
			break;
		case 1603:
			value = "Lỗi nghiêm trọng trong lúc cài. Khởi động lại máy rồi thử lại; vẫn lỗi thì gỡ bản cũ (nếu có) rồi cài lại";
			value2 = "A fatal error occurred during installation. Restart the PC and try again; if it still fails, uninstall the old version (if any) and reinstall";
			break;
		case 5:
			value = "Bị từ chối quyền truy cập. Đóng phần mềm đang mở hoặc tạm tắt phần mềm diệt virus rồi thử lại";
			value2 = "Access was denied. Close the running app or pause your antivirus, then try again";
			break;
		case 1605:
			value = "Phần mềm không có trên máy (có thể đã được gỡ trước đó)";
			value2 = "The app is not installed on this PC (it may have been removed already)";
			break;
		case 1612:
			value = "Không tìm thấy nguồn cài của bản đang có trên máy. Gỡ bản cũ trong Cài đặt > Ứng dụng rồi cài lại";
			value2 = "The installation source of the existing copy is missing. Uninstall it in Settings > Apps, then reinstall";
			break;
		case 1618:
			value = "Đang có một trình cài khác chạy; đợi nó xong rồi thử lại";
			value2 = "Another installation is in progress; wait for it to finish and try again";
			break;
		case 1638:
			value = "Máy đã có phiên bản khác (mới hơn) của phần mềm này";
			value2 = "Another (newer) version of this app is already installed";
			break;
		case 1641:
			value = "Đã cài; trình cài đang khởi động lại máy";
			value2 = "Installed; the installer is restarting the PC";
			break;
		case 3010:
			value = "Đã cài; cần khởi động lại máy để hoàn tất";
			value2 = "Installed; restart the PC to finish";
			break;
		case 1619:
			value = "Không mở được gói cài (tệp thiếu hoặc hỏng)";
			value2 = "The installation package could not be opened (missing or damaged)";
			break;
		case 1620:
			value = "Gói cài không hợp lệ (tệp hỏng)";
			value2 = "The installation package is invalid (damaged file)";
			break;
		case 1639:
			value = "Tham số dòng lệnh của trình cài không hợp lệ";
			value2 = "Invalid installer command line";
			break;
		case 1706:
			value = "Không tìm thấy nguồn cài hợp lệ";
			value2 = "No valid installation source was found";
			break;
		case 1601:
			value = "Không truy cập được dịch vụ Windows Installer";
			value2 = "The Windows Installer service could not be accessed";
			break;
		case 1625:
			value = "Chính sách hệ thống chặn cài đặt này";
			value2 = "This installation is blocked by system policy";
			break;
		case 1633:
			value = "Gói cài không hỗ trợ nền tảng / kiến trúc của máy";
			value2 = "This package is not supported on this platform / architecture";
			break;
		default:
			value = "Trình cài báo lỗi";
			value2 = "The installer failed";
			break;
		}
		if (english)
		{
			return $"{value2} (exit code {code}).";
		}
		return $"{value} (mã thoát {code}).";
	}
}
