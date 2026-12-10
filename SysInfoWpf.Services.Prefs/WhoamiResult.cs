using System.Collections.Generic;

namespace SysInfoWpf.Services.Prefs;

public sealed class WhoamiResult
{
	public string Account = "";

	public string EmailMask = "";

	public bool Enabled;

	public int MaxKeys;

	public int MaxKeyBytes;

	public int MaxTotalBytes;

	public long Rev;

	public List<string> Namespaces = new List<string>();
}
