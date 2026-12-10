using System.IO;

namespace SysInfoWpf.Services.Prefs;

public sealed class LegacySources
{
	public string SettingsIni;

	public string ThemeTxt;

	public string LanguageTxt;

	public string BatteryConfigJson;

	public string TechnicianJson;

	public string AdStateJson;

	public static LegacySources Default()
	{
		string dir = PrefsFile.Dir;
		return new LegacySources
		{
			SettingsIni = Path.Combine(dir, "settings.ini"),
			ThemeTxt = Path.Combine(dir, "theme.txt"),
			LanguageTxt = Path.Combine(dir, "language.txt"),
			BatteryConfigJson = Path.Combine(AppPaths.Temp, "battery_test_config.json"),
			TechnicianJson = Path.Combine(AppPaths.Local, "technician.json"),
			AdStateJson = Path.Combine(AppPaths.Local, "ad_state.json")
		};
	}
}
