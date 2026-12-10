namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public static class CatalogRootKeys
{
	public static readonly string[] PinnedRootPems = new string[0];

	public static readonly string[] BundledRootChain = new string[0];

	public static bool Provisioned => PinnedRootPems.Length != 0;
}
