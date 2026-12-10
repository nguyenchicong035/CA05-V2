namespace SysInfoWpf.Services;

public sealed class NvDie
{
	public string Codename;

	public int MaxSm;

	public double TransistorsMillion;

	public int ProcessNm;

	public NvDie(string codename, int maxSm, double transistorsMillion, int processNm)
	{
		Codename = codename;
		MaxSm = maxSm;
		TransistorsMillion = transistorsMillion;
		ProcessNm = processNm;
	}
}
