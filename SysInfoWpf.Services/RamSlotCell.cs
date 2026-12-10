namespace SysInfoWpf.Services;

public sealed class RamSlotCell
{
	public string Locator = "";

	public string Channel = "";

	public string ChannelKey = "";

	public string Capacity = "";

	public string Detail = "";

	public bool Occupied;

	public bool Onboard;

	public int ModuleIndex = -1;

	public int OnboardCount;
}
