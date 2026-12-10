using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Models.RamDeepTest;

public sealed class RamDeepCoverage
{
	[JsonPropertyName("installed_bytes")]
	public long InstalledBytes { get; set; }

	[JsonPropertyName("usable_bytes")]
	public long UsableBytes { get; set; }

	[JsonPropertyName("allocated_bytes")]
	public long AllocatedBytes { get; set; }

	[JsonPropertyName("verified_bytes")]
	public long VerifiedBytes { get; set; }

	[JsonPropertyName("excluded_bytes")]
	public long ExcludedBytes { get; set; }

	[JsonPropertyName("excluded_reasons")]
	public List<string> ExcludedReasons { get; set; } = new List<string>();

	[JsonPropertyName("pattern_coverage")]
	public List<string> PatternCoverage { get; set; } = new List<string>();

	[JsonPropertyName("sweep_kind")]
	public string SweepKind { get; set; } = "";

	public double VerifiedOfAllocated
	{
		get
		{
			if (AllocatedBytes <= 0)
			{
				return 0.0;
			}
			return (double)VerifiedBytes / (double)AllocatedBytes;
		}
	}

	public double VerifiedOfInstalled
	{
		get
		{
			if (InstalledBytes <= 0)
			{
				return 0.0;
			}
			return (double)VerifiedBytes / (double)InstalledBytes;
		}
	}
}
