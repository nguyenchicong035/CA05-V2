using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services.Uninstall;

internal sealed class RegNode
{
	private static readonly JsonSerializerOptions Opt = new JsonSerializerOptions
	{
		WriteIndented = false,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	public string Name { get; set; } = "";

	public List<RegVal> Values { get; set; } = new List<RegVal>();

	public List<RegNode> Keys { get; set; } = new List<RegNode>();

	public int Count => 1 + Keys.Sum((RegNode k) => k.Count);

	public string ToJson()
	{
		return JsonSerializer.Serialize(this, Opt);
	}

	public static RegNode FromJson(string json)
	{
		try
		{
			return JsonSerializer.Deserialize<RegNode>(json ?? "");
		}
		catch (JsonException)
		{
			return null;
		}
	}
}
