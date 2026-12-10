using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.AiSearch;

public sealed class SemanticItem
{
	public string Key { get; }

	public string Text
	{
		get
		{
			if (Texts.Length == 0)
			{
				return "";
			}
			return Texts[0];
		}
	}

	public string[] Texts { get; }

	public SemanticItem(string key, params string[] texts)
	{
		Key = key ?? "";
		Texts = (texts ?? Array.Empty<string>()).Where((string t) => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.Ordinal).ToArray();
	}

	public static List<SemanticItem> Expand(IEnumerable<SemanticItem> items)
	{
		List<SemanticItem> list = new List<SemanticItem>();
		foreach (SemanticItem item in items ?? Enumerable.Empty<SemanticItem>())
		{
			if (item == null || item.Texts.Length == 0)
			{
				continue;
			}
			if (item.Texts.Length == 1)
			{
				list.Add(item);
				continue;
			}
			for (int i = 0; i < item.Texts.Length; i++)
			{
				list.Add(new SemanticItem(SemanticRank.SubKey(item.Key, i), item.Texts[i]));
			}
		}
		return list;
	}
}
