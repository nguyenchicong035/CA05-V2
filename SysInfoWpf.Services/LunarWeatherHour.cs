namespace SysInfoWpf.Services;

public sealed class LunarWeatherHour
{
	public int Hour { get; set; }

	public int Code { get; set; } = -1;

	public double Temp { get; set; } = double.NaN;

	public int Rain { get; set; } = -1;
}
