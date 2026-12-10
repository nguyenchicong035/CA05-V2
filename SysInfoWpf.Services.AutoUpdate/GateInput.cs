namespace SysInfoWpf.Services.AutoUpdate;

public sealed class GateInput
{
	public bool ManualSessionRunning;

	public bool PendingReboot;

	public bool OnBattery;

	public int? BatteryPercent;

	public bool Metered;

	public bool AllowOnBattery;
}
