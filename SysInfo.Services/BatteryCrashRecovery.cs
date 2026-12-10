using System;
using System.Collections.Generic;

namespace SysInfo.Services;

public sealed class BatteryCrashRecovery
{
	public DateTime StartTime { get; set; }

	public int StartPercent { get; set; }

	public int CurrentPercent { get; set; }

	public double ElapsedSeconds { get; set; }

	public bool IsCharging { get; set; }

	public string Status { get; set; } = "Running";

	public List<CrashRecoveryPoint> Points { get; set; } = new List<CrashRecoveryPoint>();

	public BatterySession Session { get; set; }
}
