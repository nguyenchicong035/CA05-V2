using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class LunarWeatherData
{
	public DateTime FetchedAt { get; set; }

	public string Place { get; set; }

	public double Temp { get; set; } = double.NaN;

	public double Feels { get; set; } = double.NaN;

	public int Humidity { get; set; } = -1;

	public double Wind { get; set; } = double.NaN;

	public double Uv { get; set; } = double.NaN;

	public int Code { get; set; } = -1;

	public int Aqi { get; set; } = -1;

	public double Pm25 { get; set; } = double.NaN;

	public double Pm10 { get; set; } = double.NaN;

	public string AqiSource { get; set; } = "";

	public string AqiStation { get; set; } = "";

	public bool AqiCity { get; set; }

	public List<LunarAirStation> AqiNear { get; set; } = new List<LunarAirStation>();

	public string AqiMain { get; set; } = "";

	public int AqiLocal { get; set; }

	public double Pressure { get; set; } = double.NaN;

	public string WxSource { get; set; } = "";

	public List<LunarWeatherDay> Days { get; set; } = new List<LunarWeatherDay>();
}
