using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.Profiles;

public sealed class ProfileSetting
{
	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("options")]
	public SortedDictionary<string, string> Options { get; set; } = new SortedDictionary<string, string>(StringComparer.Ordinal);
}
