using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class LunarWeatherDay
{
	public DateTime Date { get; set; }

	public int Code { get; set; } = -1;

	public double Max { get; set; } = double.NaN;

	public double Min { get; set; } = double.NaN;

	public int Rain { get; set; } = -1;

	public double RainMm { get; set; } = double.NaN;

	public double WindMax { get; set; } = double.NaN;

	public double UvMax { get; set; } = double.NaN;

	public double FeelsMax { get; set; } = double.NaN;

	public double FeelsMin { get; set; } = double.NaN;

	public string Sunrise { get; set; } = "";

	public string Sunset { get; set; } = "";

	public List<LunarWeatherHour> Hours { get; set; } = new List<LunarWeatherHour>();
}
