namespace SysInfoWpf.Services;

internal sealed class BatteryReading
{
	public uint Tag;

	public string DeviceName = "";

	public string Manufacturer = "";

	public string Serial = "";

	public string UniqueId = "";

	public string Chemistry = "";

	public long Designed;

	public long FullCharged;

	public long Cycle;

	public long Capacity = -1L;

	public int VoltageMV = -1;

	public long RateMW;

	public bool RateKnown;

	public bool Relative;

	public uint PowerState;
}
