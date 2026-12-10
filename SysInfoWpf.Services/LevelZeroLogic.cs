using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SysInfoWpf.Services;

public static class LevelZeroLogic
{
	public const string CheckTitle = "Đo NPU qua Intel Level Zero (driver gốc)";

	public const string LatencyTitle = "Hàng lệnh NPU qua Level Zero (độ trễ điều phối)";

	public const string MemoryTitle = "Bộ nhớ NPU qua Level Zero (cấp phát & sao chép DMA)";

	public const string D3D12Title = "Mở thiết bị DirectX 12 trên NPU";

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public static bool AppliesTo(int pciVendor)
	{
		return pciVendor == 32902;
	}

	public static double ClockMhz(uint raw)
	{
		if (raw < 100000)
		{
			return raw;
		}
		return (double)raw / 1000000.0;
	}

	public static NpuCheckState? D3D12StateAfterLevelZero(bool? d3d12UmdRegistered, bool levelZeroOk)
	{
		if (!((d3d12UmdRegistered == false) & levelZeroOk))
		{
			return null;
		}
		return NpuCheckState.Info;
	}

	public static string D3D12ByDesignText(string driverVersion, string infSection, int hr, double latencyMedianUs, double copyGbs)
	{
		string text = "0x" + hr.ToString("X8", Inv) + ((hr == -2005270524) ? " DXGI_ERROR_UNSUPPORTED" : "");
		return "Driver Intel NPU" + (string.IsNullOrEmpty(driverVersion) ? "" : (" " + driverVersion)) + (string.IsNullOrEmpty(infSection) ? "" : (" (mục cài đặt " + infSection + ")")) + " dùng Level Zero thay cho DirectX 12 — không đăng ký trình điều khiển DirectX 12 cho NPU nên " + ((hr == 0) ? "DirectX 12 không mở được NPU" : ("D3D12CreateDevice trả " + text)) + " đúng như thiết kế (không phải lỗi phần cứng / driver). Đã đo trực tiếp qua Level Zero: " + string.Format(Inv, "độ trễ điều phối trung vị {0:0.0} µs", latencyMedianUs) + ((copyGbs > 0.0) ? string.Format(Inv, " · sao chép bộ nhớ {0:0.0} GB/s", copyGbs) : "") + ". DirectML trên NPU không áp dụng với driver này; phần mềm AI dùng NPU Intel qua OpenVINO / Windows ML (Level Zero).";
	}

	public static (HelpLevel Level, string Title, string Text) Summarize(IReadOnlyList<NpuCheck> checks)
	{
		(HelpLevel, string, string) result = NpuCatalog.Summarize(checks);
		if (result.Item1 != HelpLevel.Ok || checks == null)
		{
			return result;
		}
		bool flag = checks.Any((NpuCheck c) => c.Title == "Đo NPU qua Intel Level Zero (driver gốc)" && c.State == NpuCheckState.Pass);
		bool flag2 = checks.Any((NpuCheck c) => c.Title == "Mở thiết bị DirectX 12 trên NPU" && c.State == NpuCheckState.Pass);
		if (!flag | flag2)
		{
			return result;
		}
		int num = Enumerable.Count(checks, (NpuCheck c) => c.State == NpuCheckState.Pass);
		int num2 = Enumerable.Count(checks, (NpuCheck c) => c.State != NpuCheckState.Skip && c.State != NpuCheckState.Info);
		return (Level: result.Item1, Title: result.Item2, Text: num + "/" + num2 + " bước đạt: driver, Windows, Level Zero (đường driver gốc của Intel), hàng lệnh và bộ nhớ NPU đều nhận và thực thi lệnh thật ổn định - phần mềm AI dùng NPU Intel (OpenVINO / Windows ML) chạy được ngay. DirectX 12 / DirectML không áp dụng vì driver NPU dùng Level Zero thay thế.");
	}
}
