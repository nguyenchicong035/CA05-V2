using System.Collections.Generic;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class CatalogLoadResult
{
	public CatalogTrustResult Trust;

	public bool FromCache;

	public string OnlineError = "";

	public CatalogTrustError OnlineTrustError;

	public FreshnessState Freshness;

	public string FreshnessDetail = "";

	public List<FreshnessBlock> Blocked = new List<FreshnessBlock>();

	public bool Committed;
}
