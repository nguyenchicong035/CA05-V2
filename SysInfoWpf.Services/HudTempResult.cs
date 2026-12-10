using System.Globalization;

namespace SysInfoWpf.Services;

internal sealed class HudTempResult
{
	public bool Available;

	public double Celsius;

	public string Kind = "";

	public string SourceLine = "";

	public string DetailLine = "";

	public string Tooltip = "";

	public bool Probing;

	public bool Estimated;

	public CpuTempResult Cpu;

	public string TempText
	{
		get
		{
			if (!Available)
			{
				if (!Probing)
				{
					return "N/A";
				}
				return "Đang dò...";
			}
			return (Estimated ? "~" : "") + Celsius.ToString("0", CultureInfo.InvariantCulture) + " °C";
		}
	}
}
