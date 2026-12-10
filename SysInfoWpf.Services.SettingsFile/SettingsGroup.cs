namespace SysInfoWpf.Services.SettingsFile;

public sealed class SettingsGroup
{
	public string Id { get; }

	public string Vi { get; }

	public string En { get; }

	public string Label
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return Vi;
			}
			return En;
		}
	}

	public SettingsGroup(string id, string vi, string en)
	{
		Id = id;
		Vi = vi;
		En = en;
	}
}
