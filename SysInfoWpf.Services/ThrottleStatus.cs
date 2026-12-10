using System.Globalization;

namespace SysInfoWpf.Services;

internal sealed class ThrottleStatus
{
	public bool Ready;

	public bool Active;

	public int TjMax = 95;

	public bool TjMaxMeasured;

	public double CoreMax = double.NaN;

	public string Trigger = "";

	public bool HardwareFlag;

	public string ReadyText => "Sẵn sàng giám sát (Ngưỡng MSR/TjMax: " + TjMax.ToString(CultureInfo.InvariantCulture) + "°C)";
}
