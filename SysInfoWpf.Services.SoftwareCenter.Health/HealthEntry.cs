using System;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

public sealed class HealthEntry
{
	[JsonPropertyName("winget_id")]
	public string WingetId { get; set; } = "";

	[JsonPropertyName("slug")]
	public string Slug { get; set; } = "";

	[JsonPropertyName("version")]
	public string Version { get; set; } = "";

	[JsonPropertyName("reason")]
	public string Reason { get; set; } = "";

	[JsonPropertyName("since")]
	public DateTime SinceUtc { get; set; }

	[JsonPropertyName("fails")]
	public int Fails { get; set; }

	[JsonPropertyName("note")]
	public string Note { get; set; } = "";
}
