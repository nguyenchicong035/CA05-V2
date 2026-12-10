using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.Profiles;

public sealed class ProfileIntegrity
{
	[JsonPropertyName("sha256")]
	public string Sha256 { get; set; } = "";

	[JsonPropertyName("items")]
	public SortedDictionary<string, string> Items { get; set; } = new SortedDictionary<string, string>(StringComparer.Ordinal);
}
