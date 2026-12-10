using System;

namespace SysInfoWpf.Services;

public class BatteryLogPoint
{
	public DateTime Timestamp { get; set; }

	public int Percent { get; set; }

	public double VoltageVolts { get; set; }

	public double DischargeRateWatts { get; set; }

	public double BatteryTempC { get; set; } = double.NaN;

	public double CpuTempC { get; set; } = double.NaN;
}
