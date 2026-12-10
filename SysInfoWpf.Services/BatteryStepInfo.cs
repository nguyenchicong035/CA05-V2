using System;
using System.Globalization;

namespace SysInfoWpf.Services;

public sealed class BatteryStepInfo
{
	public int FromPercent { get; set; }

	public int ToPercent { get; set; }

	public DateTime StartTime { get; set; }

	public DateTime EndTime { get; set; }

	public TimeSpan Duration { get; set; }

	public TimeSpan Elapsed { get; set; }

	public int VoltageMV { get; set; }

	public long RateMW { get; set; }

	public bool RateKnown { get; set; }

	public bool IsWarning { get; set; }

	public bool IsPartial { get; set; }

	public bool IsCharge { get; set; }

	public string Note { get; set; }

	public int DeltaPercent
	{
		get
		{
			if (!IsCharge)
			{
				return FromPercent - ToPercent;
			}
			return ToPercent - FromPercent;
		}
	}

	public string StepText => FromPercent + "% → " + ToPercent + "%";

	public string TimeText => StartTime.ToString("HH:mm:ss") + " → " + EndTime.ToString("HH:mm:ss");

	public string DurationText => BatteryTestEngine.FormatDuration(Duration);

	public string VoltageText
	{
		get
		{
			if (VoltageMV <= 0)
			{
				return "N/A";
			}
			return ((double)VoltageMV / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " V";
		}
	}

	public string RateText
	{
		get
		{
			if (!RateKnown)
			{
				return "N/A";
			}
			return ((double)RateMW / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " W";
		}
	}
}
