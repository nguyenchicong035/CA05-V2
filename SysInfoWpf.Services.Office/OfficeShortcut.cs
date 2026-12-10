namespace SysInfoWpf.Services.Office;

public sealed class OfficeShortcut
{
	public string Name = "";

	public string ExePath = "";

	public string LinkFileName => Name + ".lnk";
}
