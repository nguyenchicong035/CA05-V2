namespace SysInfoWpf.Services;

public sealed class GpuNvmlSnapshot
{
	public bool HasNvidia;

	public bool Fresh;

	public string Name = "";

	public double? HotspotC;

	public double? InstantW;

	public double? AverageW;

	public double? LimitW;

	public double? MaxLimitW;

	public ulong? Throttle;
}
