using System;

namespace SysInfoWpf.Services;

public sealed class BatteryTickInfo
{
	public TimeSpan Elapsed { get; set; }

	public int StartPercent { get; set; }

	public int Percent { get; set; }

	public int VoltageMV { get; set; }

	public long RateMW { get; set; }

	public bool RateKnown { get; set; }

	public bool OnAc { get; set; }

	public bool Charging { get; set; }

	public bool HasBattery { get; set; }

	public double CpuActualPercent { get; set; }

	public int CpuTargetPercent { get; set; }

	public bool CpuLoadEnabled { get; set; }

	public bool EtaKnown { get; set; }

	public string EtaClock { get; set; } = "";

	public string EtaRemaining { get; set; } = "";

	public string EtaString { get; set; } = "Đang tính...";

	public string DrainRateString { get; set; } = "";

	public bool IsPaused { get; set; }

	public string StatusText { get; set; } = "";

	public bool IsCharging { get; set; }

	public string EstimatedFinishLabel { get; set; } = "";

	public string EstimatedFinishString { get; set; } = "Đang tính...";

	public int RemainingPercent { get; set; }

	public DateTime FinishTime { get; set; }

	public string BatteryProgressString { get; set; } = "";

	public double DischargeRateWatts { get; set; }

	public double CpuTempC { get; set; } = double.NaN;

	public double BatteryTempC { get; set; } = double.NaN;

	public TimeSpan EstimatedRuntime { get; set; }

	public BatteryTestProfile? Profile { get; set; }
}
