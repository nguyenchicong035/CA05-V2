using System.Collections.Generic;

namespace SysInfoWpf;

public sealed class NvmlTelemetryData
{
	public double? TemperatureC { get; set; }

	public double? GraphicsClockMhz { get; set; }

	public double? MemoryClockMhz { get; set; }

	public double? CurrentPowerWatts { get; set; }

	public double? PowerLimitWatts { get; set; }

	public double? PowerInstantWatts { get; set; }

	public double? PowerAverageWatts { get; set; }

	public double? PowerMaxLimitWatts { get; set; }

	public ulong? ThrottleReasons { get; set; }

	public double? GpuUtilPercent { get; set; }

	public ulong? MemoryUsedBytes { get; set; }

	public ulong? MemoryTotalBytes { get; set; }

	public Dictionary<string, int> ErrorCodes { get; } = new Dictionary<string, int>();

	public string Error { get; set; }

	public bool HasAnyData
	{
		get
		{
			if (!TemperatureC.HasValue && !GraphicsClockMhz.HasValue && !MemoryClockMhz.HasValue && !CurrentPowerWatts.HasValue)
			{
				return PowerLimitWatts.HasValue;
			}
			return true;
		}
	}

	public static string DescribeThrottle(ulong r)
	{
		List<string> list = new List<string>();
		if ((r & 4) != 0L)
		{
			list.Add("Power (chạm giới hạn công suất)");
		}
		if ((r & 0x20) != 0L || (r & 0x40) != 0L)
		{
			list.Add("Thermal (quá nhiệt)");
		}
		if ((r & 8) != 0L)
		{
			list.Add("HW Slowdown (phần cứng hạ xung)");
		}
		if ((r & 0x80) != 0L)
		{
			list.Add("Power Brake (nguồn ngoài yêu cầu hạ)");
		}
		if ((r & 0x100) != 0L)
		{
			list.Add("Display clock");
		}
		if ((r & 2) != 0L)
		{
			list.Add("Application clocks");
		}
		if (list.Count == 0 && (r & 1) != 0L)
		{
			list.Add("Idle (đang nghỉ)");
		}
		return string.Join(", ", list);
	}
}
