using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.AutoUpdate;

public sealed class SessionItem
{
	public string Key { get; set; } = "";

	public string Name { get; set; } = "";

	public string NameVi { get; set; } = "";

	public string NameEn { get; set; } = "";

	[JsonIgnore]
	public string DisplayName => AutoUpdateNames.Pick(LanguageManager.IsEnglish, NameVi, NameEn, Name);

	public string ToVersion { get; set; } = "";

	public ItemOutcome Outcome { get; set; }

	public string MessageVi { get; set; } = "";

	public string MessageEn { get; set; } = "";
}
