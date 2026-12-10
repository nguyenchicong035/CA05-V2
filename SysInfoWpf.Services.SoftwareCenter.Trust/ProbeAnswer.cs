namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public sealed class ProbeAnswer
{
	public bool ReadOk = true;

	public bool Found;

	public string Version = "";

	public bool PerUser;

	public string Name = "";

	public static ProbeAnswer NotFound => new ProbeAnswer();

	public static ProbeAnswer Unreadable => new ProbeAnswer
	{
		ReadOk = false
	};

	public static ProbeAnswer At(string version)
	{
		return new ProbeAnswer
		{
			Found = true,
			Version = (version ?? "")
		};
	}
}
