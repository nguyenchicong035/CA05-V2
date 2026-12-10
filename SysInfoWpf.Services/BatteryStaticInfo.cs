using System;

namespace SysInfoWpf.Services;

internal sealed class BatteryStaticInfo
{
	public uint Tag;

	public DateTime At = DateTime.UtcNow;

	public bool Relative;

	public string Chemistry = "";

	public string DeviceName = "";

	public string Manufacturer = "";

	public string Serial = "";

	public string UniqueId = "";

	public long Designed;

	public long FullCharged;

	public long Cycle;
}
