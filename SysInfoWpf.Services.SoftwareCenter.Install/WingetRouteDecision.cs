namespace SysInfoWpf.Services.SoftwareCenter.Install;

public sealed class WingetRouteDecision
{
	public WingetRouteKind Kind;

	public string Code = "";

	public SoftwareVersion Pinned;

	public SoftwarePackage Package;

	public bool WingetAllowed;

	public string Vi = "";

	public string En = "";
}
