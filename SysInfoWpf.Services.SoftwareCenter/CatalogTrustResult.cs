using System.Collections.Generic;

namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class CatalogTrustResult
{
	public CatalogTrustError Error;

	public string Detail = "";

	public SoftwareCatalog Catalog;

	public List<string> Warnings = new List<string>();

	public string PayloadSha256 = "";

	public bool Ok => Error == CatalogTrustError.None;
}
