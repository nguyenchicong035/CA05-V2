using System.Globalization;

namespace SysInfoWpf.Services;

internal sealed class CpuTempResult
{
	public bool Available;

	public double Celsius;

	public int Tier;

	public string Source = "";

	public string Detail = "";

	public int SensorCount;

	public bool Probing;

	public string SourceTag => "(" + Source + ")";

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
			return Celsius.ToString("0", CultureInfo.InvariantCulture) + " °C";
		}
	}

	public string StatusDetail
	{
		get
		{
			if (Tier != 1)
			{
				return "Chế độ ACPI / Windows Native";
			}
			return SensorCount + " cảm biến (LHM)";
		}
	}
}
