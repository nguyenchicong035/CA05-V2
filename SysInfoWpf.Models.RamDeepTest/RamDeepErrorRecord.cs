using System;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Models.RamDeepTest;

public sealed class RamDeepErrorRecord
{
	[JsonPropertyName("session_id")]
	public string SessionId { get; set; } = "";

	[JsonPropertyName("run_id")]
	public string RunId { get; set; } = "";

	[JsonPropertyName("utc_timestamp")]
	public DateTime UtcTimestamp { get; set; }

	[JsonPropertyName("elapsed_ms")]
	public long ElapsedMs { get; set; }

	[JsonPropertyName("engine_version")]
	public string EngineVersion { get; set; } = "";

	[JsonPropertyName("algorithm")]
	public string Algorithm { get; set; } = "";

	[JsonPropertyName("algorithm_version")]
	public string AlgorithmVersion { get; set; } = "";

	[JsonPropertyName("phase")]
	public string Phase { get; set; } = "";

	[JsonPropertyName("pass")]
	public int Pass { get; set; }

	[JsonPropertyName("seed")]
	public ulong Seed { get; set; }

	[JsonPropertyName("worker")]
	public int Worker { get; set; }

	[JsonPropertyName("processor")]
	public int Processor { get; set; }

	[JsonPropertyName("numa_node")]
	public int NumaNode { get; set; } = -1;

	[JsonPropertyName("allocation_id")]
	public string AllocationId { get; set; } = "";

	[JsonPropertyName("byte_offset")]
	public long ByteOffset { get; set; }

	[JsonPropertyName("virtual_address")]
	public string VirtualAddress { get; set; } = "";

	[JsonPropertyName("physical_address")]
	public long? PhysicalAddress { get; set; }

	[JsonPropertyName("expected")]
	public ulong Expected { get; set; }

	[JsonPropertyName("actual")]
	public ulong Actual { get; set; }

	[JsonPropertyName("xor_mask")]
	public ulong XorMask { get; set; }

	[JsonPropertyName("popcount")]
	public int Popcount { get; set; }

	[JsonPropertyName("word_width_bits")]
	public int WordWidthBits { get; set; } = 64;

	[JsonPropertyName("bit_indices")]
	public int[] BitIndices { get; set; } = new int[0];

	[JsonPropertyName("cache_policy")]
	public string CachePolicy { get; set; } = "";

	[JsonPropertyName("is_reread")]
	public bool IsReread { get; set; }

	[JsonPropertyName("confirms_record_index")]
	public int ConfirmsRecordIndex { get; set; } = -1;

	[JsonPropertyName("note")]
	public string Note { get; set; } = "";
}
