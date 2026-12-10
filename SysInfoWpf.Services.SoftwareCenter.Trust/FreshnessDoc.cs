using System.Collections.Generic;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public sealed class FreshnessDoc
{
	public long CatalogRevision;

	public long IssuedAt;

	public long ExpiresAt;

	public string CatalogSha256 = "";

	public List<FreshnessBlock> Blocked = new List<FreshnessBlock>();
}
