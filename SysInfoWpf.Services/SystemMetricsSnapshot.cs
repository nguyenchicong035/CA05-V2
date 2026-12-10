namespace SysInfoWpf.Services;

public sealed class SystemMetricsSnapshot
{
	public bool CpuReady;

	public bool GpuReady;

	public double CpuLoadPercent;

	public double CpuClockGhz;

	public GpuLoadInfo[] Gpus = new GpuLoadInfo[0];

	public long TakenAtMs;

	public static readonly SystemMetricsSnapshot Empty = new SystemMetricsSnapshot();
}
