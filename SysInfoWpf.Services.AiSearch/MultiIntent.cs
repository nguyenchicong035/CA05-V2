using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.AiSearch;

public static class MultiIntent
{
	public const char Sep = '\u001e';

	private static readonly char[] Punct = new char[7] { ',', ';', '/', '+', '&', '|', '\n' };

	private static readonly HashSet<string> Joins = new HashSet<string>(StringComparer.Ordinal) { "va", "hoac", "and", "or", "plus" };

	private static readonly HashSet<string> Verbs = new HashSet<string>(StringComparer.Ordinal)
	{
		"xem", "nghe", "soan", "choi", "chinh", "hoc", "goi", "nhan", "quay", "chup",
		"doc", "nen", "luot", "duyet", "dich", "hop", "diet", "quet", "watch", "listen",
		"edit", "play", "write", "read", "browse", "call", "record", "draw", "compress", "scan",
		"translate", "stream", "chat"
	};

	public static List<string> Clauses(string query)
	{
		List<string> list = new List<string>();
		string[] array = (query ?? "").Split(Punct, StringSplitOptions.RemoveEmptyEntries);
		foreach (string obj in array)
		{
			List<string> list2 = new List<string>();
			string[] array2 = obj.Split(new char[2] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
			foreach (string text in array2)
			{
				if (Joins.Contains(ToolsSearchCore.Normalize(text)))
				{
					Flush(list, list2);
				}
				else
				{
					list2.Add(text);
				}
			}
			Flush(list, list2);
		}
		List<string> list3 = new List<string>();
		foreach (string item in list)
		{
			list3.AddRange(SplitVerbs(item));
		}
		list3 = list3.Where((string s) => SemanticRank.WorthAsking(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		if (list3.Count < 2)
		{
			return new List<string>();
		}
		return list3;
	}

	private static void Flush(List<string> parts, List<string> cur)
	{
		if (cur.Count > 0)
		{
			parts.Add(string.Join(" ", cur));
		}
		cur.Clear();
	}

	private static IEnumerable<string> SplitVerbs(string clause)
	{
		string[] array = clause.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		List<int> list = new List<int> { 0 };
		for (int i = 1; i < array.Length; i++)
		{
			if (Verbs.Contains(ToolsSearchCore.Normalize(array[i])))
			{
				list.Add(i);
			}
		}
		if (list.Count < 2)
		{
			return new string[1] { clause };
		}
		List<string> list2 = new List<string>();
		for (int j = 0; j < list.Count; j++)
		{
			int num = list[j];
			int num2 = ((j + 1 < list.Count) ? list[j + 1] : array.Length);
			if (num2 - num < 2)
			{
				return new string[1] { clause };
			}
			list2.Add(string.Join(" ", array, num, num2 - num));
		}
		return list2;
	}

	public static List<string> Queries(string query)
	{
		string text = (query ?? "").Trim();
		List<string> list = new List<string>();
		if (text.Length == 0)
		{
			return list;
		}
		list.Add(text);
		foreach (string item in Clauses(text))
		{
			if (!list.Contains(item, StringComparer.OrdinalIgnoreCase))
			{
				list.Add(item);
			}
		}
		return list;
	}

	public static AiResult Merge(IReadOnlyList<AiResult> parts, int max = 12)
	{
		List<AiResult> list = (parts ?? Array.Empty<AiResult>()).Where((AiResult p) => p != null).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		if (list.Count == 1)
		{
			return list[0];
		}
		Dictionary<string, float> dictionary = new Dictionary<string, float>(StringComparer.Ordinal);
		foreach (AiResult item in list)
		{
			foreach (KeyValuePair<string, float> score in item.Scores)
			{
				if (!dictionary.TryGetValue(score.Key, out var value) || score.Value > value)
				{
					dictionary[score.Key] = score.Value;
				}
			}
		}
		List<string> list2 = new List<string>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		int num = list.Max((AiResult p) => p.Hits.Count);
		for (int num2 = 0; num2 < num; num2++)
		{
			if (list2.Count >= max)
			{
				break;
			}
			foreach (AiResult item2 in list)
			{
				if (num2 < item2.Hits.Count && hashSet.Add(item2.Hits[num2]) && list2.Count < max)
				{
					list2.Add(item2.Hits[num2]);
				}
			}
		}
		return new AiResult(list2, dictionary);
	}
}
