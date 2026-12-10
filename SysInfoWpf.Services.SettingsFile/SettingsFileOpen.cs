namespace SysInfoWpf.Services.SettingsFile;

public sealed class SettingsFileOpen
{
	public SettingsOpenStatus Status;

	public SettingsFileKind Kind;

	public string ReasonVi = "";

	public string ReasonEn = "";

	public SettingsFileModel Model;

	public string Reason
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return ReasonVi;
			}
			return ReasonEn;
		}
	}
}
