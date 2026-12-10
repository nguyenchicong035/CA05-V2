using System.Collections.Generic;

namespace SysInfoWpf.Services.Prefs;

public sealed class PushResult
{
	public long Rev;

	public List<(string K, long Rev)> Accepted = new List<(string, long)>();

	public List<ServerItem> Rejected = new List<ServerItem>();

	public List<(string K, string Code)> Errors = new List<(string, string)>();
}
