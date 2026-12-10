using SysInfoWpf.Services.Licensing;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public sealed class RootChainResult
{
	public string Error = "";

	public RootDoc Root;

	public LicenseKeyRing CatalogRing = new LicenseKeyRing();

	public bool Ok => Error.Length == 0;
}
