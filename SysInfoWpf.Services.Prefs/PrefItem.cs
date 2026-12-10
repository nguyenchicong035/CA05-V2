using System.Text.Json.Nodes;

namespace SysInfoWpf.Services.Prefs;

public sealed class PrefItem
{
	public JsonNode V;

	public long T;

	public long Rev;

	public bool Dirty;

	public bool Blocked;

	public PrefItem Clone()
	{
		return new PrefItem
		{
			V = V?.DeepClone(),
			T = T,
			Rev = Rev,
			Dirty = Dirty,
			Blocked = Blocked
		};
	}
}
