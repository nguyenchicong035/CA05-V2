using System.Collections.Generic;

namespace SysInfoWpf.Services.Prefs;

public sealed class FirstLoginResult
{
	public bool ServerWon;

	public PrefsDoc Backup;

	public List<string> Changed = new List<string>();
}
