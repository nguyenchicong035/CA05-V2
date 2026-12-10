namespace SysInfoWpf.Services;

public sealed class BatteryProfileInfo
{
	public BatteryTestProfile Profile { get; set; }

	public string Key { get; set; }

	public int MinCpuPercent { get; set; }

	public int MaxCpuPercent { get; set; }

	public int MinWatts { get; set; }

	public int MaxWatts { get; set; }

	public bool WattsOpenEnded { get; set; }

	public int DgpuPercent { get; set; }

	public bool UsesDgpu => DgpuPercent > 0;

	public string NameKey => "bt.profile." + Key;

	public string LoadKey => "bt.profile." + Key + ".load";

	public string PartsKey => "bt.profile." + Key + ".parts";

	public string Name => LanguageManager.T(NameKey);

	public string LoadDescription => LanguageManager.T(LoadKey);

	public string Components => LanguageManager.T(PartsKey);

	public string PowerText => "~" + MinWatts + "W - " + MaxWatts + (WattsOpenEnded ? "W+" : "W");
}
