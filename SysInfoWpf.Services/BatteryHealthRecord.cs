using System;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services;

public sealed class BatteryHealthRecord
{
	public DateTimeOffset CapturedAt { get; set; }

	public long DesignedMWh { get; set; }

	public long FullChargedMWh { get; set; }

	public long CycleCount { get; set; }

	[JsonIgnore]
	public double HealthPercent
	{
		get
		{
			if (DesignedMWh <= 0)
			{
				return 0.0;
			}
			return Math.Clamp(Math.Round(100.0 * (double)FullChargedMWh / (double)DesignedMWh, 1), 0.0, 100.0);
		}
	}
}
