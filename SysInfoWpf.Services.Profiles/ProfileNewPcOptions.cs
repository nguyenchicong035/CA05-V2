using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.Profiles;

public sealed class ProfileNewPcOptions
{
	[JsonPropertyName("bext_target")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string BextTarget { get; set; }
}
