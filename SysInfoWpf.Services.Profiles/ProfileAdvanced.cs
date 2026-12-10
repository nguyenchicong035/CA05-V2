using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.Profiles;

public sealed class ProfileAdvanced
{
	[JsonPropertyName("custom_order")]
	public bool CustomOrder { get; set; }

	[JsonPropertyName("order")]
	public List<string> Order { get; set; } = new List<string>();

	[JsonPropertyName("rules")]
	public List<ProfileRule> Rules { get; set; } = new List<ProfileRule>();
}
