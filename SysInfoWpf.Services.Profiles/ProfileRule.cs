using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.Profiles;

public sealed class ProfileRule
{
	[JsonPropertyName("after")]
	public string After { get; set; } = "";

	[JsonPropertyName("when")]
	public string When { get; set; } = "success";

	[JsonPropertyName("action")]
	public string Action { get; set; } = "run";

	[JsonPropertyName("target")]
	public string Target { get; set; } = "";
}
