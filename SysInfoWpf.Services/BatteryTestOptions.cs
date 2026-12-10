namespace SysInfoWpf.Services;

public sealed class BatteryTestOptions
{
	public bool CpuLoadEnabled { get; set; }

	public int CpuLoadPercent { get; set; } = 40;

	public bool KeepAwake { get; set; } = true;

	public int StopAtPercent { get; set; } = 20;

	public bool PlayChimeOnComplete { get; set; } = true;

	public BatteryTestProfile? Profile { get; set; }
}
