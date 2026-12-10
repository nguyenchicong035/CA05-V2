using System;

namespace SysInfoWpf.Services;

public sealed class PanelCacheEntry
{
	public string Fingerprint { get; set; } = "";

	public string CompositeId { get; set; } = "";

	public bool Found { get; set; }

	public bool Verified { get; set; }

	public int? Nits { get; set; }

	public string PanelType { get; set; } = "";

	public string Contrast { get; set; } = "";

	public string Gamut { get; set; } = "";

	public int? RefreshHz { get; set; }

	public string SourceUrl { get; set; } = "";

	public string Note { get; set; } = "";

	public string Etag { get; set; } = "";

	public DateTime FetchedUtc { get; set; }

	public DateTime ExpiresUtc { get; set; }

	public string FieldsJson { get; set; } = "";

	public string Hint { get; set; } = "";

	public DateTime CheckedUtc { get; set; }

	public bool IsUnknown => !Found;

	public PanelCacheEntry MemberwiseCloneEntry()
	{
		return (PanelCacheEntry)MemberwiseClone();
	}
}
