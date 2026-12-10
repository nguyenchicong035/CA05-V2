using System.Collections.Generic;

namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class FallbackSource
{
	public string Url = "";

	public List<string> AllowedHosts = new List<string>();

	public SourceStatus Status;
}
