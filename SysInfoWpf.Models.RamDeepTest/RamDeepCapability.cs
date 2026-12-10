using System.Text.Json.Serialization;

namespace SysInfoWpf.Models.RamDeepTest;

public sealed class RamDeepCapability
{
	[JsonPropertyName("key")]
	public string Key { get; set; } = "";

	[JsonPropertyName("name_vi")]
	public string NameVi { get; set; } = "";

	[JsonPropertyName("level")]
	public RamDeepCapabilityLevel Level { get; set; } = RamDeepCapabilityLevel.NotValidated;

	[JsonPropertyName("reason")]
	public string Reason { get; set; } = "";

	[JsonPropertyName("source")]
	public string Source { get; set; } = "";

	public static RamDeepCapability NotValidated(string key, string nameVi, string reason, string source)
	{
		return new RamDeepCapability
		{
			Key = key,
			NameVi = nameVi,
			Level = RamDeepCapabilityLevel.NotValidated,
			Reason = reason,
			Source = source
		};
	}
}
