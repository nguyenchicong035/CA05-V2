using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Phien5;

internal sealed record HubNavCounts(int All, int Popular, IReadOnlyList<KeyValuePair<string, int>> Categories)
{
	public string Signature => All + "|" + Popular + "|" + string.Join(";", Categories.Select((KeyValuePair<string, int> c) => c.Key + "=" + c.Value));

	public int Of(string category)
	{
		return Categories.FirstOrDefault((KeyValuePair<string, int> c) => c.Key == (category ?? "")).Value;
	}
}
