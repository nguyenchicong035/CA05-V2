using System.Text.Json.Nodes;

namespace SysInfoWpf.Services.Prefs;

public sealed class PushItem
{
	public string K;

	public JsonNode V;

	public long T;

	public long Base;
}
