namespace SysInfoWpf.Services.SettingsFile;

public sealed class SettingsStoreRule
{
	public string Name { get; }

	public SettingClass Class { get; }

	public string Note { get; }

	public SettingsStoreRule(string name, SettingClass cls, string note)
	{
		Name = name;
		Class = cls;
		Note = note ?? "";
	}
}
