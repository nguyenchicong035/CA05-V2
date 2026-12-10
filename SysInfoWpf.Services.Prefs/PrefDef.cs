using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SysInfoWpf.Services.Prefs;

public sealed class PrefDef
{
	public string Key { get; }

	public PrefScope Scope { get; }

	public PrefKind Kind { get; }

	public int MaxBytes { get; }

	public object Default { get; }

	public Func<JsonNode, bool> Validate { get; }

	public bool IsPrefix => Key.EndsWith(".*", StringComparison.Ordinal);

	public string Prefix
	{
		get
		{
			if (!IsPrefix)
			{
				return Key;
			}
			return Key.Substring(0, Key.Length - 1);
		}
	}

	public PrefDef(string key, PrefScope scope, PrefKind kind, int maxBytes, object @default = null, Func<JsonNode, bool> validate = null)
	{
		Key = key;
		Scope = scope;
		Kind = kind;
		MaxBytes = maxBytes;
		Default = @default;
		Validate = validate;
	}

	public JsonNode DefaultNode()
	{
		if (Default != null)
		{
			return JsonSerializer.SerializeToNode(Default);
		}
		return null;
	}

	public bool Accepts(JsonNode v)
	{
		if (v == null)
		{
			return true;
		}
		try
		{
			string text = v.ToJsonString();
			v = JsonNode.Parse(text);
			if (v == null || !KindMatches(v))
			{
				return false;
			}
			if (Encoding.UTF8.GetByteCount(text) > MaxBytes)
			{
				return false;
			}
			if (Depth(v) > 6)
			{
				return false;
			}
			if (Scope == PrefScope.Sync && Strings(v).Any(PrefCatalog.LooksLikePath))
			{
				return false;
			}
			return Validate == null || Validate(v);
		}
		catch (Exception)
		{
			return false;
		}
	}

	private bool KindMatches(JsonNode v)
	{
		switch (Kind)
		{
		case PrefKind.Bool:
		{
			JsonValue jsonValue3 = v as JsonValue;
			bool flag = jsonValue3 != null;
			if (flag)
			{
				JsonValueKind valueKind = jsonValue3.GetValueKind();
				bool flag2 = valueKind - 5 <= JsonValueKind.Object;
				flag = flag2;
			}
			return flag;
		}
		case PrefKind.Int:
		{
			long value;
			if (v is JsonValue jsonValue && jsonValue.GetValueKind() == JsonValueKind.Number)
			{
				return jsonValue.TryGetValue<long>(out value);
			}
			return false;
		}
		case PrefKind.Text:
			if (v is JsonValue jsonValue2)
			{
				return jsonValue2.GetValueKind() == JsonValueKind.String;
			}
			return false;
		case PrefKind.TextSet:
			if (v is JsonArray jsonArray && jsonArray.All((JsonNode x) => x is JsonValue jsonValue4 && jsonValue4.GetValueKind() == JsonValueKind.String))
			{
				return jsonArray.Select((JsonNode x) => x.GetValue<string>()).Distinct(StringComparer.Ordinal).Count() == jsonArray.Count;
			}
			return false;
		default:
			return true;
		}
	}

	private static int Depth(JsonNode n)
	{
		if (!(n is JsonObject jsonObject))
		{
			if (n is JsonArray jsonArray)
			{
				return 1 + ((jsonArray.Count != 0) ? jsonArray.Max((JsonNode x) => (x != null) ? Depth(x) : 0) : 0);
			}
			return 0;
		}
		return 1 + ((jsonObject.Count != 0) ? jsonObject.Max((KeyValuePair<string, JsonNode> p) => (p.Value != null) ? Depth(p.Value) : 0) : 0);
	}

	internal static IEnumerable<string> Strings(JsonNode n)
	{
		if (!(n is JsonObject jsonObject))
		{
			if (!(n is JsonArray jsonArray))
			{
				if (n is JsonValue jsonValue && jsonValue.GetValueKind() == JsonValueKind.String)
				{
					yield return jsonValue.GetValue<string>();
				}
				yield break;
			}
			foreach (JsonNode item in jsonArray)
			{
				if (item == null)
				{
					continue;
				}
				foreach (string item2 in Strings(item))
				{
					yield return item2;
				}
			}
			yield break;
		}
		foreach (KeyValuePair<string, JsonNode> p in jsonObject)
		{
			yield return p.Key;
			if (p.Value == null)
			{
				continue;
			}
			foreach (string item3 in Strings(p.Value))
			{
				yield return item3;
			}
		}
	}
}
