using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.Profiles;

public sealed class ProfileOffice
{
	[JsonPropertyName("product")]
	public string Product { get; set; } = "";

	[JsonPropertyName("apps")]
	public List<string> Apps { get; set; } = new List<string>();

	[JsonPropertyName("languages")]
	public List<string> Languages { get; set; } = new List<string>();

	[JsonPropertyName("arch")]
	public string Arch { get; set; } = "Auto";

	[JsonPropertyName("channel")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string Channel { get; set; }

	[JsonPropertyName("addons")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string> AddOns { get; set; }

	[JsonPropertyName("keep_cache")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public bool? KeepCache { get; set; }

	[JsonPropertyName("desktop_shortcuts")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public bool? DesktopShortcuts { get; set; }
}
