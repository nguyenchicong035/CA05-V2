namespace SysInfoWpf.Services;

public sealed class CpuMsrSpec
{
	public int PTurboMhz;

	public int ETurboMhz;

	public int TdpW;

	public int Pl1W;

	public int Pl2W;

	public bool BclkAssumed;

	public bool Any
	{
		get
		{
			if (PTurboMhz <= 0 && TdpW <= 0 && Pl1W <= 0)
			{
				return Pl2W > 0;
			}
			return true;
		}
	}
}
