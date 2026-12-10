using System.Text.Json.Nodes;

namespace SysInfoWpf.Services.Prefs;

public sealed class ServerItem
{
	public string K;

	public JsonNode V;

	public long T;

	public long Rev;

	public bool Del;
}
