using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Uninstall;

internal sealed class DeepNames
{
	public string Product = "";

	public string Publisher = "";

	public string Folder = "";

	public string Exe = "";

	public List<string> Tokens = new List<string>();

	public bool Distinctive
	{
		get
		{
			if (!Tokens.Any((string t) => t.Length >= 4) && Tokens.Count < 2)
			{
				return DeepMatch.Norm(Product).Length >= 4;
			}
			return true;
		}
	}
}
