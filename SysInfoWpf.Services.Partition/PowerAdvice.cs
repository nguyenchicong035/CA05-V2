namespace SysInfoWpf.Services.Partition;

public static class PowerAdvice
{
	public const int LowBatteryPercent = 30;

	public static string For(bool hasBattery, bool known, int percent, bool ac)
	{
		if (!hasBattery)
		{
			return "";
		}
		if (!known || percent < 0 || percent > 100)
		{
			return "Không đọc được mức pin hiện tại - nếu máy đang chạy pin, nên cắm sạc trước khi thay đổi phân vùng.";
		}
		if (percent <= 30 && !ac)
		{
			return "Pin còn " + percent + "%. Khuyến nghị cắm sạc để hạn chế nguy cơ máy tắt giữa quá trình thay đổi phân vùng.";
		}
		return "";
	}
}
