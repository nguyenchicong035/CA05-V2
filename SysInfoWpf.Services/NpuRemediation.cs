using System;
using System.Diagnostics;

namespace SysInfoWpf.Services;

public static class NpuRemediation
{
	private const string GoogleBase = "https://www.google.com/search?q=";

	public static string GoogleSearchUrl(string query)
	{
		return SpecSearch.Url(query) ?? "https://www.google.com/search?q=";
	}

	public static bool OpenGoogleSearch(string query)
	{
		try
		{
			Process.Start(new ProcessStartInfo
			{
				FileName = GoogleSearchUrl(query),
				UseShellExecute = true
			})?.Dispose();
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static Remediation For(NpuCheck c)
	{
		if (c == null)
		{
			return null;
		}
		if (c.Remediation != null)
		{
			return c.Remediation;
		}
		return c.Remediation = For(c.Title, c.State, c.Detail);
	}

	public static Remediation For(string title, NpuCheckState state, string detail)
	{
		if (state != NpuCheckState.Fail && state != NpuCheckState.Warn)
		{
			return null;
		}
		string text = title ?? "";
		string text2 = detail ?? "";
		switch (text)
		{
		case "Thiết bị NPU trong Windows":
		{
			Remediation remediation;
			if (!text2.StartsWith("Không thấy NPU", StringComparison.Ordinal))
			{
				remediation = new Remediation();
				remediation.Title = text;
				remediation.Cause = "NPU có trong Device Manager nhưng báo lỗi — thường do driver lỗi/thiếu hoặc xung đột.";
				remediation.Steps = new string[3] { "Mở Device Manager → tìm thiết bị NPU → xem mã lỗi cụ thể.", "Gỡ driver NPU rồi cài lại bản mới nhất từ trang hỗ trợ của hãng máy.", "Chạy Windows Update + khởi động lại máy, rồi chạy lại kiểm tra trong CA05." };
				remediation.SearchQuery = "NPU Device Manager mã lỗi cài lại driver";
				return remediation;
			}
			remediation = new Remediation();
			remediation.Title = text;
			remediation.Cause = "Windows không thấy thiết bị NPU nào (chip không có NPU, NPU tắt trong BIOS, hoặc chưa cài driver).";
			remediation.Steps = new string[3] { "Vào BIOS/UEFI kiểm tra mục NPU / AI Accelerator đã bật chưa (tên mục khác nhau theo hãng máy).", "Kiểm tra lại model máy trên trang hỗ trợ của hãng xem chip có NPU không.", "Cài driver NPU từ trang hỗ trợ của hãng máy rồi chạy lại kiểm tra trong CA05." };
			remediation.SearchQuery = "laptop không nhận NPU bật NPU trong BIOS";
			return remediation;
		}
		case "Driver NPU của hãng":
		{
			Remediation remediation;
			if (text2.IndexOf("Chưa có driver", StringComparison.Ordinal) < 0)
			{
				remediation = new Remediation();
				remediation.Title = text;
				remediation.Cause = "Driver NPU đã hơn 18 tháng — bản mới thường nhanh hơn và hỗ trợ thêm mô hình AI.";
				remediation.Steps = new string[2] { "Tải driver NPU mới nhất từ trang hỗ trợ của hãng máy hoặc Intel Download Center.", "Cài đặt driver, khởi động lại máy, rồi chạy lại kiểm tra." };
				remediation.UpdateHint = "Ưu tiên driver trên trang hỗ trợ của hãng máy (đúng model) trước.";
				remediation.SearchQuery = "cập nhật driver NPU mới nhất";
				return remediation;
			}
			remediation = new Remediation();
			remediation.Title = text;
			remediation.Cause = "Chưa có driver NPU của hãng nên Windows chưa dùng được NPU.";
			remediation.Steps = new string[3] { "Tải driver NPU đúng model máy từ trang hỗ trợ của hãng máy (Intel AI Boost / AMD Ryzen AI / Qualcomm Hexagon tùy chip).", "Cài đặt driver, khởi động lại máy.", "Chạy lại bài kiểm tra trong CA05." };
			remediation.SearchQuery = "tải driver NPU Intel AI Boost AMD Ryzen AI Qualcomm Hexagon";
			return remediation;
		}
		case "Windows ML / DXCore nhìn thấy NPU":
		{
			Remediation remediation = new Remediation();
			remediation.Title = text;
			remediation.Cause = "CA05 chưa ghép được NPU với adapter DXCore nào — có thể do NPU tắt trong BIOS, driver đăng ký kiểu khác, hoặc DXCore không liệt kê adapter này.";
			remediation.Steps = new string[4] { "Xem dòng “Chẩn đoán DXCore” bên dưới để biết DXCore thực tế thấy những adapter nào.", "Kiểm tra NPU đã bật trong BIOS/UEFI chưa (mục NPU / AI Accelerator).", "Cài lại sạch driver NPU bằng Intel DSA (Intel Driver & Support Assistant) hoặc gói driver trên trang hỗ trợ của hãng máy — gỡ bản cũ trước khi cài lại.", "Chạy Windows Update + khởi động lại máy, rồi chạy lại bài kiểm tra trong CA05." };
			remediation.UpdateHint = "Đừng vội kết luận driver cũ — xem chẩn đoán DXCore trước; nếu DXCore thấy adapter nhưng không ghép được, gửi dòng chẩn đoán đó cho hãng máy.";
			remediation.SearchQuery = "Intel AI Boost NPU driver chưa đăng ký DXCore Windows 11";
			return remediation;
		}
		case "Mở thiết bị DirectX 12 trên NPU":
		{
			Remediation remediation = new Remediation();
			remediation.Title = text;
			remediation.Cause = "Driver NPU chưa hỗ trợ DirectX 12 / MCDM nên CA05 không mở được thiết bị D3D12 trên NPU.";
			remediation.Steps = new string[3] { "Cập nhật driver NPU mới nhất từ trang hỗ trợ của hãng máy.", "Chạy Windows Update (cần Windows 11 24H2 trở lên cho NPU chỉ-ML).", "Khởi động lại máy và chạy lại kiểm tra." };
			remediation.SearchQuery = "NPU D3D12CreateDevice driver MCDM Windows 11 24H2";
			return remediation;
		}
		case "Hàng lệnh tính toán (Compute Queue)":
		{
			Remediation remediation = new Remediation();
			remediation.Title = text;
			remediation.Cause = "Không tạo được hàng lệnh Compute trên NPU — một số phần mềm AI có thể không gửi việc được cho NPU.";
			remediation.Steps = new string[3] { "Cập nhật driver NPU mới nhất từ trang hỗ trợ của hãng máy.", "Chạy Windows Update + khởi động lại máy.", "Chạy lại kiểm tra; nếu vẫn lỗi, kiểm tra driver trên trang hỗ trợ của hãng máy." };
			remediation.SearchQuery = "NPU Compute Queue không tạo được driver";
			return remediation;
		}
		case "Bộ đếm tải NPU (Task Manager)":
		{
			Remediation remediation = new Remediation();
			remediation.Title = text;
			remediation.Cause = "Windows chưa công bố tải NPU qua bộ đếm Task Manager.";
			remediation.Steps = new string[3] { "Nâng cấp lên Windows 11 24H2 trở lên.", "Cập nhật driver NPU mới nhất từ trang hỗ trợ của hãng máy.", "Khởi động lại máy và chạy lại kiểm tra." };
			remediation.SearchQuery = "Task Manager không hiện cột NPU Windows 11 24H2";
			return remediation;
		}
		case "Phiên bản Windows":
		{
			Remediation remediation = new Remediation();
			remediation.Title = text;
			remediation.Cause = "Máy đang chạy Windows 10 — NPU chỉ dùng được qua phần mềm riêng của hãng, thiếu nhiều tính năng AI của Windows 11.";
			remediation.Steps = new string[3] { "Kiểm tra máy đủ điều kiện lên Windows 11 (PC Health Check trên trang Microsoft).", "Nâng cấp lên Windows 11 24H2 qua Windows Update.", "Cài driver NPU mới nhất rồi chạy lại kiểm tra." };
			remediation.SearchQuery = "nâng cấp Windows 10 lên Windows 11 24H2 NPU";
			return remediation;
		}
		case "Card đồ họa (GPU) cho AI":
		{
			Remediation remediation = new Remediation();
			remediation.Title = text;
			remediation.Cause = "Không tìm thấy card đồ họa phần cứng hỗ trợ DirectX Compute.";
			remediation.Steps = new string[3] { "Mở Device Manager → Display adapters: kiểm tra card có bị tắt / báo lỗi không.", "Cài driver GPU mới nhất từ NVIDIA / AMD / Intel hoặc trang hỗ trợ của hãng máy.", "Khởi động lại máy và chạy lại kiểm tra." };
			remediation.SearchQuery = "GPU không nhận Device Manager cài driver NVIDIA AMD Intel";
			return remediation;
		}
		case "Kiểm tra GPU có hỗ trợ AI phần cứng không":
		{
			Remediation remediation;
			if (state != NpuCheckState.Fail)
			{
				remediation = new Remediation();
				remediation.Title = text;
				remediation.Cause = "GPU không có nhân AI chuyên dụng (Tensor / XMX) — AI chạy nhờ trên nhân đồ họa, chậm hơn và tốn điện hơn.";
				remediation.Steps = new string[3] { "Dùng mô hình AI nhỏ / bản lượng tử hóa (INT8) để chạy vừa GPU này.", "Đóng ứng dụng nặng khác khi chạy AI.", "Muốn chạy mô hình lớn nhanh hơn, cân nhắc GPU có nhân Tensor / XMX hoặc máy có NPU." };
				remediation.UpdateHint = "Đây là giới hạn phần cứng, không phải lỗi — không cần sửa driver.";
				remediation.SearchQuery = "GPU không có Tensor Core chạy AI mô hình nhỏ INT8";
				return remediation;
			}
			remediation = new Remediation();
			remediation.Title = text;
			remediation.Cause = "GPU không mở được thiết bị phần cứng để kiểm tra DirectX 12 / DirectML, hoặc không hỗ trợ DirectX 12 Compute.";
			remediation.Steps = new string[3] { "Cập nhật driver GPU mới nhất từ trang hãng card / hãng máy.", "Chạy Windows Update + khởi động lại máy.", "Chạy lại kiểm tra; GPU quá cũ có thể không hỗ trợ DirectX 12 Compute." };
			remediation.SearchQuery = "GPU không hỗ trợ DirectX 12 Compute DirectML driver";
			return remediation;
		}
		case "DirectML / Windows ML trên GPU":
		{
			Remediation remediation = new Remediation();
			remediation.Title = text;
			remediation.Cause = "DirectML trên GPU chưa mở được — phần mềm AI có thể phải dùng bản DirectML đi kèm riêng.";
			remediation.Steps = new string[3] { "Chạy Windows Update để nhận DirectML mới nhất.", "Cập nhật driver GPU từ trang hãng card / hãng máy.", "Chạy lại kiểm tra." };
			remediation.SearchQuery = "DirectML GPU không mở được Windows Update driver";
			return remediation;
		}
		case "Bộ nhớ phục vụ mô hình AI (VRAM / Shared RAM)":
		{
			Remediation remediation = new Remediation();
			remediation.Title = text;
			remediation.Cause = "VRAM riêng hạn chế cho mô hình AI lớn.";
			remediation.Steps = new string[3] { "Đóng ứng dụng đang chiếm VRAM (game, trình duyệt nhiều tab, phần mềm render).", "Chọn mô hình AI nhỏ hơn / bản lượng tử hóa (INT8 / INT4).", "Trên laptop iGPU, tăng RAM hệ thống giúp phần RAM chia sẻ lớn hơn (không thay thế được VRAM thật)." };
			remediation.SearchQuery = "VRAM thấp chạy mô hình AI nhỏ INT8";
			return remediation;
		}
		case "Đo thông lượng AI Shader thực tế trên GPU":
		{
			Remediation remediation = new Remediation();
			remediation.Title = text;
			remediation.Cause = "Bài đo Compute Shader trên GPU không chạy xong — thường do driver, VRAM đầy, hoặc ứng dụng khác đang giữ GPU.";
			remediation.Steps = new string[3] { "Đóng game / phần mềm render / ứng dụng đang dùng GPU.", "Cập nhật driver GPU mới nhất.", "Khởi động lại máy và chạy lại bài đo." };
			remediation.SearchQuery = "đo hiệu năng GPU Compute Shader lỗi driver VRAM";
			return remediation;
		}
		case "Khả năng vận hành mô hình AI thực tế":
		{
			Remediation remediation = new Remediation();
			remediation.Title = text;
			remediation.Cause = "GPU chưa chạy được mô hình AI thực tế trong bài kiểm tra.";
			remediation.Steps = new string[3] { "Cập nhật driver GPU + Windows Update, khởi động lại máy.", "Thử mô hình nhỏ hơn nếu VRAM hạn chế.", "Chạy lại kiểm tra." };
			remediation.SearchQuery = "GPU không chạy được mô hình AI DirectML";
			return remediation;
		}
		case "Kiểm tra DirectX 12 & DirectML trên GPU":
		{
			Remediation remediation = new Remediation();
			remediation.Title = text;
			remediation.Cause = "Chưa kiểm tra trọn vẹn D3D12 / DirectML trên GPU.";
			remediation.Steps = new string[3] { "Cập nhật driver GPU mới nhất.", "Chạy Windows Update + khởi động lại máy.", "Chạy lại kiểm tra." };
			remediation.SearchQuery = "GPU DirectX 12 DirectML kiểm tra không trọn vẹn driver";
			return remediation;
		}
		default:
		{
			Remediation remediation = new Remediation();
			remediation.Title = text;
			remediation.Cause = ((text2.Length > 0) ? text2 : "Bước kiểm tra này báo lỗi / cần xem.");
			remediation.Steps = new string[3] { "Cập nhật driver của thiết bị liên quan từ trang hỗ trợ của hãng máy (không dùng driver lạ).", "Chạy Windows Update + khởi động lại máy.", "Chạy lại bài kiểm tra trong CA05; nếu lỗi còn, tra cứu từ khóa bên dưới." };
			remediation.SearchQuery = text;
			return remediation;
		}
		}
	}
}
