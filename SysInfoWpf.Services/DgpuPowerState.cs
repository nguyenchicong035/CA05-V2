namespace SysInfoWpf.Services;

public static class DgpuPowerState
{
	public const string SleepLabel = "\ud83d\udca4 Đang ngủ (Tiết kiệm pin)";

	public const string SleepDetail = "Ngắt điện (D3 Cold) • tự bật khi cần";

	public const double IdleLoadPercent = 0.5;

	public const double BusyLoadPercent = 5.0;

	public const double IdlePowerWatts = 0.5;

	public static bool IsAsleep(bool telemetrySuspended, bool hybridLaptop, bool loadKnown, double loadPercent, double? powerWatts)
	{
		if (telemetrySuspended)
		{
			return true;
		}
		if (!hybridLaptop)
		{
			return false;
		}
		if (powerWatts.HasValue && !double.IsNaN(powerWatts.Value))
		{
			bool flag = loadKnown && !double.IsNaN(loadPercent) && loadPercent >= 5.0;
			if (powerWatts.Value <= 0.5)
			{
				return !flag;
			}
			return false;
		}
		if (!loadKnown)
		{
			return false;
		}
		if (!double.IsNaN(loadPercent))
		{
			return loadPercent < 0.5;
		}
		return true;
	}
}
