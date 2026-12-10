namespace SysInfoWpf.Services;

public sealed record CpuSpecInfo(CpuVendor Vendor, string Model, double MaxTurbo, double? PCoreTurbo, double? ECoreTurbo, int? BasePower, int? TurboPower, int? TjMax)
{
	public bool IsHybrid
	{
		get
		{
			if (PCoreTurbo.HasValue)
			{
				return ECoreTurbo.HasValue;
			}
			return false;
		}
	}
}
