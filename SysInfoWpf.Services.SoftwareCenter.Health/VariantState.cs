using System;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

public sealed class VariantState
{
	[JsonPropertyName("key")]
	public string Key { get; set; } = "";

	[JsonPropertyName("winget_id")]
	public string WingetId { get; set; } = "";

	[JsonPropertyName("slug")]
	public string Slug { get; set; } = "";

	[JsonPropertyName("version")]
	public string Version { get; set; } = "";

	[JsonPropertyName("hidden")]
	public bool Hidden { get; set; }

	[JsonPropertyName("fails")]
	public int ConsecutiveFails { get; set; }

	[JsonPropertyName("oks")]
	public int ConsecutiveOks { get; set; }

	[JsonPropertyName("first_fail")]
	public DateTime? FirstFailUtc { get; set; }

	[JsonPropertyName("last_ok")]
	public DateTime? LastOkUtc { get; set; }

	[JsonPropertyName("last_reason")]
	public string LastReason { get; set; } = "";

	[JsonPropertyName("last_note")]
	public string LastNote { get; set; } = "";

	[JsonPropertyName("fingerprint")]
	public string Fingerprint { get; set; } = "";

	[JsonPropertyName("hashed_at")]
	public DateTime? HashedUtc { get; set; }

	[JsonPropertyName("sha256")]
	public string Sha256 { get; set; } = "";

	[JsonPropertyName("last_fail")]
	public DateTime? LastFailUtc { get; set; }
}
