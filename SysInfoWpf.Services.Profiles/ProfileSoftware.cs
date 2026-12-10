using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.Profiles;

public sealed class ProfileSoftware
{
	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("version")]
	public string Version { get; set; } = "latest";

	[JsonPropertyName("arch")]
	public string Arch { get; set; } = "";

	[JsonPropertyName("scope")]
	public string Scope { get; set; } = "";

	[JsonPropertyName("update_policy")]
	public string UpdatePolicy { get; set; } = "";
}
