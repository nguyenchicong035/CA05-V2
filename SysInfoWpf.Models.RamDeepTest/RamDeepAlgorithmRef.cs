using System.Text.Json.Serialization;

namespace SysInfoWpf.Models.RamDeepTest;

public sealed class RamDeepAlgorithmRef
{
	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("version")]
	public string Version { get; set; } = "";
}
