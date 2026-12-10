namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class SoftwareDetectResult
{
	public SoftwareInstallState State;

	public string InstalledVersion = "";

	public string MatchedBy = "";

	public string TechLine = "";

	public bool PerUser;

	public string MatchedName = "";
}
