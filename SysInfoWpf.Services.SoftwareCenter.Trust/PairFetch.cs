namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public sealed class PairFetch
{
	public int Status;

	public string Catalog;

	public string Freshness;

	public string Etag = "";

	public string Error = "";

	public int RetryAfterSec;
}
