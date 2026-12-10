using System;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services;

public sealed class LunarAirStation
{
	public string Name { get; set; } = "";

	public int Aqi { get; set; } = -1;

	public double Lat { get; set; } = double.NaN;

	public double Lon { get; set; } = double.NaN;

	public double Km { get; set; } = double.NaN;

	public DateTime Ts { get; set; }

	[JsonIgnore]
	public string Main { get; set; } = "";

	[JsonIgnore]
	public LunarWeatherLogic.IqAirWeather Wx { get; set; }
}
