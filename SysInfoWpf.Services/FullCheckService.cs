namespace SysInfoWpf.Services;

public static class FullCheckService
{
	public static FullCheckSession CreateSession()
	{
		FullCheckSession s = new FullCheckSession();
		Add("config", "Cấu hình và nhận diện", "Hệ thống", "Đối chiếu model, CPU, GPU, RAM, ổ lưu trữ với cấu hình thực tế. Kiểm tra trong các trang thông số CA05.");
		Add("cpu", "CPU và nhiệt độ", "Hiệu năng", "Theo dõi nhiệt độ, xung và tải khi nhàn rỗi. Nếu cần stress test, thực hiện có giám sát và dừng khi có cảnh báo nhiệt.");
		Add("memory", "Bộ nhớ RAM", "Hiệu năng", "Kiểm tra dung lượng, số khe RAM. Khi cần, chạy bài kiểm tra bộ nhớ có giới hạn an toàn.");
		Add("storage", "SSD / HDD và SMART", "Lưu trữ", "Đọc trạng thái SMART/NVMe, giờ hoạt động và cảnh báo. Sao lưu trước khi tiếp tục nếu có lỗi ổ đĩa.");
		Add("battery", "Pin và bộ sạc", "Nguồn", "Đối chiếu dung lượng thiết kế/thực tế, chu kỳ sạc, trạng thái cắm sạc và tốc độ nạp/xả nếu có dữ liệu.");
		Add("display", "Màn hình và điểm chết", "Ngoại vi", "Hiển thị toàn màn hình các nền trắng, đen, đỏ, xanh lá, xanh dương; kiểm tra bằng mắt điểm chết, hở sáng, sọc và nhấp nháy.");
		Add("keyboard", "Bàn phím", "Ngoại vi", "Nhấn lần lượt các phím để kiểm tra phản hồi. Phím chức năng có thể cần kiểm tra trực tiếp trong Windows.");
		Add("touchpad", "Touchpad / chuột", "Ngoại vi", "Kiểm tra rê chuột, hai nút, cuộn, nhấp đúp và thao tác đa điểm nếu thiết bị hỗ trợ.");
		Add("audio", "Loa trái / phải", "Âm thanh", "Phát thử âm thanh, kiểm tra riêng kênh trái/phải bằng tai. Không kết luận đạt chỉ vì driver âm thanh hiện diện.");
		Add("microphone", "Microphone", "Âm thanh", "Thử thu âm và nghe lại, đánh giá độ méo hoặc nhiễu. Có thể dùng công cụ web từ CA05 khi chủ động cho phép.");
		Add("webcam", "Webcam", "Ngoại vi", "Mở ứng dụng Camera của Windows và kiểm tra hình ảnh, độ nét và công tắc riêng tư.");
		Add("network", "Wi-Fi / Bluetooth", "Kết nối", "Kết nối mạng Wi-Fi, kiểm tra tín hiệu và truyền dữ liệu. Ghép nối Bluetooth nếu thiết bị hỗ trợ.");
		Add("ports", "USB và các cổng", "Kết nối", "Cắm thiết bị thử vào từng cổng USB, HDMI, âm thanh, Ethernet và sạc nếu có. Tránh rút thiết bị lưu trữ đang ghi.");
		Add("physical", "Ngoại hình và bàn lề", "Ngoại hình", "Kiểm tra ốc, vỏ, bàn lề, đèn trạng thái, phím nguồn và dấu hiệu phồng pin. Nếu nghi pin phồng, ngừng sử dụng và xử lý an toàn.");
		return s;
		void Add(string id, string title, string category, string detail)
		{
			s.Steps.Add(new FullCheckStep
			{
				Id = id,
				Title = title,
				Category = category,
				Guidance = detail
			});
		}
	}

	public static string RecommendationFor(string id)
	{
		return RecommendationFor(id, LanguageManager.IsEnglish);
	}

	public static string RecommendationFor(string id, bool en)
	{
		switch (id)
		{
		case "storage":
			if (!en)
			{
				return "Sao lưu dữ liệu trước. Kiểm tra SMART/NVMe và nhật ký Windows; không chạy sửa phân vùng khi ổ có lỗi chưa xử lý.";
			}
			return "Back up your data first. Check SMART/NVMe and the Windows logs; do not run partition repairs while the drive has unresolved errors.";
		case "battery":
			if (!en)
			{
				return "Đối chiếu dung lượng, số chu kỳ và công suất sạc. Nếu có dấu hiệu phồng pin hoặc nóng bất thường, dừng sạc và chuyển kỹ thuật viên.";
			}
			return "Compare capacity, cycle count and charge power. If the battery looks swollen or runs abnormally hot, stop charging and hand it to a technician.";
		case "cpu":
			if (!en)
			{
				return "Kiểm tra nhiệt độ, bụi và tản nhiệt; thử tải có giám sát, tránh kéo dài khi nhiệt vượt mức an toàn của nhà sản xuất.";
			}
			return "Check temperature, dust and cooling; run a supervised load test and stop before the temperature exceeds the manufacturer's safe limit.";
		case "memory":
			if (!en)
			{
				return "Kiểm tra từng thanh/khe nếu có thể, dùng công cụ chẩn đoán bộ nhớ rồi kiểm chứng lỗi trước khi thay linh kiện.";
			}
			return "Test each module/slot where possible, use a memory diagnostic, then confirm the error before replacing parts.";
		case "display":
			if (!en)
			{
				return "Phân biệt điểm chết và hở sáng; chụp ảnh đối chiếu trên nhiều nền màu trước khi quyết định bảo hành.";
			}
			return "Tell dead pixels from backlight bleed; take comparison photos on several background colors before deciding on a warranty claim.";
		case "network":
			if (!en)
			{
				return "Thử lại với mạng hoặc thiết bị khác; kiểm tra driver và trạng thái vô tuyến trước khi quy lỗi phần cứng.";
			}
			return "Retry with another network or device; check the driver and radio state before blaming the hardware.";
		case "audio":
		case "microphone":
			if (!en)
			{
				return "Kiểm tra thiết bị âm thanh mặc định, quyền truy cập, mức âm lượng và driver; thử lại bằng ứng dụng khác.";
			}
			return "Check the default audio device, access permission, volume level and driver; retry with another app.";
		case "webcam":
			if (!en)
			{
				return "Kiểm tra công tắc che camera, quyền riêng tư ứng dụng và trình điều khiển.";
			}
			return "Check the camera privacy shutter, app privacy permissions and the driver.";
		default:
			if (!en)
			{
				return "Ghi lại dấu hiệu và cách tái hiện lỗi; kiểm tra lại độc lập trước khi kết luận cần thay linh kiện.";
			}
			return "Record the symptom and how to reproduce it; verify independently before concluding a part needs replacement.";
		}
	}
}
