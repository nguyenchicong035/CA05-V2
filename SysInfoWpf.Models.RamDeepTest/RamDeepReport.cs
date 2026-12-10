using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Models.RamDeepTest;

public sealed class RamDeepReport
{
	[JsonPropertyName("schema_version")]
	public int SchemaVersion { get; set; } = 1;

	[JsonPropertyName("session_uuid")]
	public string SessionUuid { get; set; } = "";

	[JsonPropertyName("engine_version")]
	public string EngineVersion { get; set; } = "";

	[JsonPropertyName("preset")]
	public string Preset { get; set; } = "";

	[JsonPropertyName("seed")]
	public ulong Seed { get; set; }

	[JsonPropertyName("result")]
	public RamDeepResultState Result { get; set; } = RamDeepResultState.Incomplete;

	[JsonPropertyName("started_utc")]
	public DateTime StartedUtc { get; set; }

	[JsonPropertyName("finished_utc")]
	public DateTime? FinishedUtc { get; set; }

	[JsonPropertyName("elapsed_seconds")]
	public double ElapsedSeconds { get; set; }

	[JsonPropertyName("hardware")]
	public Dictionary<string, string> Hardware { get; set; } = new Dictionary<string, string>();

	[JsonPropertyName("capabilities")]
	public List<RamDeepCapability> Capabilities { get; set; } = new List<RamDeepCapability>();

	[JsonPropertyName("coverage")]
	public RamDeepCoverage Coverage { get; set; } = new RamDeepCoverage();

	[JsonPropertyName("timeline")]
	public List<string> Timeline { get; set; } = new List<string>();

	[JsonPropertyName("errors")]
	public List<RamDeepErrorRecord> Errors { get; set; } = new List<RamDeepErrorRecord>();

	[JsonPropertyName("dropped_error_count")]
	public long DroppedErrorCount { get; set; }

	[JsonPropertyName("is_truncated")]
	public bool IsTruncated { get; set; }

	[JsonPropertyName("is_partial")]
	public bool IsPartial { get; set; }

	[JsonPropertyName("is_simulated")]
	public bool IsSimulated { get; set; }

	[JsonPropertyName("limitations")]
	public List<string> Limitations { get; set; } = new List<string>();

	[JsonPropertyName("verification_steps")]
	public List<string> VerificationSteps { get; set; } = new List<string>();
}
