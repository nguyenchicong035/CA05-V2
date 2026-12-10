namespace SysInfoWpf.Services;

public sealed record CpuSpec(CpuVendor Vendor, string ModelPattern, double MaxTurboGhz, double? PCoreTurboGhz = null, double? ECoreTurboGhz = null, int? BaseTdp = null, int? MaxTdp = null)
{
	public bool IsHybrid => ECoreTurboGhz.HasValue;
}
