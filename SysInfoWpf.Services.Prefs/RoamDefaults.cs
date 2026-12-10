using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace SysInfoWpf.Services.Prefs;

public static class RoamDefaults
{
	public const string Key = "ui.roam_defaults";

	public static readonly IReadOnlyList<string> Keys = new string[7] { "ui.scale", "hub.cache_gb", "hub.parallel", "hub.kbps", "hub.keep_installers", "gpu.test_res", "tech.shared_cache_gb" };

	public static bool IsRoamed(string key)
	{
		return Keys.Contains(key, StringComparer.Ordinal);
	}

	public static JsonObject Build(PrefsDoc doc)
	{
		JsonObject jsonObject = new JsonObject();
		foreach (string key in Keys)
		{
			if (doc.Items.TryGetValue(key, out var value) && value.V != null)
			{
				jsonObject[key] = value.V.DeepClone();
			}
		}
		if (jsonObject.Count != 0)
		{
			return jsonObject;
		}
		return null;
	}

	public static List<string> ApplyInitial(PrefsDoc doc, JsonNode roam, long nowMs)
	{
		List<string> list = new List<string>();
		if (!(roam is JsonObject jsonObject))
		{
			return list;
		}
		foreach (KeyValuePair<string, JsonNode> item in jsonObject)
		{
			if (!IsRoamed(item.Key))
			{
				continue;
			}
			PrefDef prefDef = PrefCatalog.Find(item.Key);
			if (prefDef != null && item.Value != null && prefDef.Accepts(item.Value))
			{
				doc.Items.TryGetValue(item.Key, out var value);
				if (value == null || !JsonNode.DeepEquals(value.V, item.Value))
				{
					doc.Items[item.Key] = new PrefItem
					{
						V = item.Value.DeepClone(),
						T = Math.Max(nowMs, (value?.T ?? 0) + 1)
					};
					list.Add(item.Key);
				}
			}
		}
		return list;
	}
}
