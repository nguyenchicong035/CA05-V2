using System.Collections.Generic;

namespace SysInfoWpf.Services.BrowserExt;

public sealed class InstalledBrowserExtension
{
	public BrowserKind Browser;

	public string Id = "";

	public string Name = "";

	public string Version = "";

	public string IconPath = "";

	public List<string> Profiles = new List<string>();
}
