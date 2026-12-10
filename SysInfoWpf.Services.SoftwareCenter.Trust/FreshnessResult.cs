namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public sealed class FreshnessResult
{
	public CatalogTrustError Error;

	public string Detail = "";

	public FreshnessDoc Doc;

	public bool Ok => Error == CatalogTrustError.None;
}
