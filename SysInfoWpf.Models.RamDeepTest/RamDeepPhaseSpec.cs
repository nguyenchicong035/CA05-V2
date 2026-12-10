using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Models.RamDeepTest;

public sealed class RamDeepPhaseSpec
{
	[JsonPropertyName("algorithm_id")]
	public string AlgorithmId { get; set; } = "";

	[JsonPropertyName("name_vi")]
	public string NameVi { get; set; } = "";

	[JsonPropertyName("fault_model")]
	public string FaultModel { get; set; } = "";

	[JsonPropertyName("byte_widths")]
	public List<int> ByteWidths { get; set; } = new List<int> { 8 };

	[JsonPropertyName("pattern_count")]
	public int PatternCount { get; set; } = 1;

	[JsonPropertyName("ordering")]
	public string Ordering { get; set; } = "sequential";

	[JsonPropertyName("cache_policy")]
	public RamDeepCachePolicy CachePolicy { get; set; }

	[JsonPropertyName("thread_partition")]
	public string ThreadPartition { get; set; } = "single";

	[JsonPropertyName("sweep_kind")]
	public RamDeepSweepKind SweepKind { get; set; }

	[JsonPropertyName("dwell_minutes")]
	public int DwellMinutes { get; set; }
}
