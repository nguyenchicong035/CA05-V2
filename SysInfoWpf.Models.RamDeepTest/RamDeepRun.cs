using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Models.RamDeepTest;

public sealed class RamDeepRun
{
	[JsonPropertyName("session_uuid")]
	public string SessionUuid { get; set; } = "";

	[JsonPropertyName("state")]
	public RamDeepSessionState State { get; set; }

	[JsonPropertyName("result")]
	public RamDeepResultState? Result { get; set; }

	[JsonPropertyName("preset")]
	public string Preset { get; set; } = "";

	[JsonPropertyName("seed")]
	public ulong Seed { get; set; }

	[JsonPropertyName("created_utc")]
	public DateTime CreatedUtc { get; set; }

	[JsonPropertyName("updated_utc")]
	public DateTime UpdatedUtc { get; set; }

	[JsonPropertyName("manifest_path")]
	public string ManifestPath { get; set; } = "";

	[JsonPropertyName("report_path")]
	public string ReportPath { get; set; } = "";

	[JsonPropertyName("error_count")]
	public long ErrorCount { get; set; }

	[JsonPropertyName("dropped_error_count")]
	public long DroppedErrorCount { get; set; }

	[JsonPropertyName("coverage")]
	public RamDeepCoverage Coverage { get; set; } = new RamDeepCoverage();

	[JsonPropertyName("is_truncated")]
	public bool IsTruncated { get; set; }

	[JsonPropertyName("is_partial")]
	public bool IsPartial { get; set; }

	[JsonPropertyName("notes")]
	public List<string> Notes { get; set; } = new List<string>();

	[JsonPropertyName("errors")]
	public List<RamDeepErrorRecord> Errors { get; set; } = new List<RamDeepErrorRecord>();
}
