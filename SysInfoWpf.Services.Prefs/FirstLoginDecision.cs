using System.Collections.Generic;

namespace SysInfoWpf.Services.Prefs;

public sealed class FirstLoginDecision
{
	public FirstLoginChoice Choice;

	public ISet<string> KeepLocalKeys;
}
