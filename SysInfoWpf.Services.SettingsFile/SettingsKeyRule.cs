namespace SysInfoWpf.Services.SettingsFile;

public sealed class SettingsKeyRule
{
	public string Key { get; }

	public string Group { get; }

	public SettingClass Class { get; }

	public string Reason { get; }

	public SettingsKeyRule(string key, string group, SettingClass cls, string reason = "")
	{
		Key = key;
		Group = group;
		Class = cls;
		Reason = reason ?? "";
	}
}
