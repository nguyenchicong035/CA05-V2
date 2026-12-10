namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public sealed class CatalogSource
{
	public string Name = "";

	public string CatalogUrl = "";

	public string FreshnessUrl = "";

	public bool TrustedClock => Name == "cpanel";
}
