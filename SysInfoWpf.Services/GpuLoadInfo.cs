namespace SysInfoWpf.Services;

public sealed class GpuLoadInfo
{
	public string Name = "";

	public bool Integrated;

	public bool Discrete;

	public double LoadPercent;
}
