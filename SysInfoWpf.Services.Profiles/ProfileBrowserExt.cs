using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.Profiles;

public sealed class ProfileBrowserExt
{
	[JsonPropertyName("chrome_id")]
	public string ChromeId { get; set; } = "";

	[JsonPropertyName("name")]
	public string Name { get; set; } = "";

	[JsonPropertyName("icon")]
	public string Icon { get; set; } = "";

	[JsonPropertyName("unreviewed")]
	public bool Unreviewed { get; set; } = true;
}
