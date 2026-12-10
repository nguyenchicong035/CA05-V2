using System;

namespace SysInfoWpf.Services.Phien5;

internal sealed class WingetRow
{
	public string Name { get; set; } = "";

	public string Id { get; set; } = "";

	public string Version { get; set; } = "";

	public string Available { get; set; } = "";

	public string Match { get; set; } = "";

	public string Source { get; set; } = "";

	public bool Truncated { get; set; }

	public bool IdUsable
	{
		get
		{
			if (Id.Length > 0)
			{
				return !Id.EndsWith("…", StringComparison.Ordinal);
			}
			return false;
		}
	}
}
