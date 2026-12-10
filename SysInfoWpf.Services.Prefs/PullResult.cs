using System.Collections.Generic;

namespace SysInfoWpf.Services.Prefs;

public sealed class PullResult
{
	public long Rev;

	public List<ServerItem> Items = new List<ServerItem>();
}
