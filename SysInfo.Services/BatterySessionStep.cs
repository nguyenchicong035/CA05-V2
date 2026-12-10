using System;
using System.Text.Json.Serialization;

namespace SysInfo.Services;

public sealed class BatterySessionStep
{
	public int FromPercent { get; set; }

	public int ToPercent { get; set; }

	public DateTime StartTime { get; set; }

	public DateTime EndTime { get; set; }

	public double DurationSec { get; set; }

	public double ElapsedSec { get; set; }

	public int VoltageMV { get; set; }

	public long RateMW { get; set; }

	public bool RateKnown { get; set; }

	public bool IsWarning { get; set; }

	public bool IsPartial { get; set; }

	public bool IsCharge { get; set; }

	public string Note { get; set; }

	[JsonIgnore]
	public int DeltaPercent => Math.Abs(FromPercent - ToPercent);
}
