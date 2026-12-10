using System;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.AutoUpdate;

public sealed class PendingUpdate
{
	public string Key { get; set; } = "";

	public string Name { get; set; } = "";

	public string NameVi { get; set; } = "";

	public string NameEn { get; set; } = "";

	public string FromVersion { get; set; } = "";

	public string ToVersion { get; set; } = "";

	public DateTime FoundUtc { get; set; } = DateTime.UtcNow;

	[JsonIgnore]
	public string DisplayName => AutoUpdateNames.Pick(LanguageManager.IsEnglish, NameVi, NameEn, Name);
}
