namespace SysInfoWpf.Services;

public sealed class LunarWeatherFile
{
	public bool Enabled { get; set; } = true;

	public string Province { get; set; } = "";

	public LunarWeatherData Cache { get; set; }

	public string GpsPlace { get; set; } = "";

	public string GpsPlaceKey { get; set; } = "";
}
