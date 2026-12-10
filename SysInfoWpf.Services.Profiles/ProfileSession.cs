using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.Profiles;

public sealed class ProfileSession
{
	[JsonPropertyName("restore_point")]
	public bool RestorePoint { get; set; }

	[JsonPropertyName("auto_restart")]
	public bool AutoRestart { get; set; }
}
