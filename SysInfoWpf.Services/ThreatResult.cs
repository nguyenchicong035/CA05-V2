using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class ThreatResult
{
	public ThreatLevel Level;

	public readonly List<string> Reasons = new List<string>();

	public string Tag = "";

	private void Add(ThreatLevel l, string tag, string why)
	{
		Reasons.Add(why);
		if (l > Level || (Tag.Length == 0 && l == Level))
		{
			Level = ((l > Level) ? l : Level);
			Tag = tag;
		}
	}

	internal void Hit(ThreatLevel l, string tag, string why)
	{
		Add(l, tag, why);
	}
}
