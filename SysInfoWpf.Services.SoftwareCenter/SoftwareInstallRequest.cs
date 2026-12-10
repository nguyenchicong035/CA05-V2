namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class SoftwareInstallRequest
{
	public bool PrefetchOnly;

	public SoftwarePackage Package;

	public SoftwareVersion Version;

	public string WorkDir = "";

	public string PortableRoot = "";

	public bool UserConsented;

	public bool AcceptedTermsInApp;
}
