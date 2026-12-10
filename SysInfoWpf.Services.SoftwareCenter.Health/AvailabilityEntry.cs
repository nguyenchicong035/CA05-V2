using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

public sealed class AvailabilityEntry
{
	[JsonPropertyName("winget_id")]
	public string WingetId { get; set; } = "";

	[JsonPropertyName("slug")]
	public string Slug { get; set; } = "";

	[JsonPropertyName("version")]
	public string Version { get; set; } = "";

	[JsonPropertyName("sha256")]
	public string Sha256 { get; set; } = "";

	[JsonPropertyName("reason")]
	public string Reason { get; set; } = "";

	[JsonPropertyName("since")]
	public long Since { get; set; }

	[JsonPropertyName("note")]
	public string Note { get; set; } = "";
}
