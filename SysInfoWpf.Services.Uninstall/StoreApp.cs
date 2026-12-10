using System;

namespace SysInfoWpf.Services.Uninstall;

internal sealed class StoreApp
{
	public string Name = "";

	public string DisplayName = "";

	public string Publisher = "";

	public string Version = "";

	public string FullName = "";

	public string FamilyName = "";

	public string InstallLocation = "";

	public DateTime? Installed;
}
