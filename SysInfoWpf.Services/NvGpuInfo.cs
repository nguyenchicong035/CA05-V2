namespace SysInfoWpf.Services;

public sealed class NvGpuInfo
{
	public string Name;

	public string Driver;

	public string Vbios;

	public string PciBusId;

	public string PcieGenMax;

	public string PcieWidthMax;

	public double VramMiB = double.NaN;

	public double MaxGraphicsMhz = double.NaN;

	public double MaxMemoryMhz = double.NaN;
}
