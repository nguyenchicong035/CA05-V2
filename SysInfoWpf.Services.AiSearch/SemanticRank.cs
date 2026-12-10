using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace SysInfoWpf.Services.AiSearch;

public static class SemanticRank
{
	public const float DefaultThreshold = 0.5f;

	public const float DefaultBand = 0.1f;

	public const int MaxAiHits = 12;

	public const char SubSep = '\u001f';

	public static float[] Normalize(float[] v)
	{
		if (v == null)
		{
			return null;
		}
		double num = 0.0;
		for (int i = 0; i < v.Length; i++)
		{
			num += (double)v[i] * (double)v[i];
		}
		if (num <= 0.0)
		{
			return v;
		}
		float num2 = (float)(1.0 / Math.Sqrt(num));
		for (int j = 0; j < v.Length; j++)
		{
			v[j] *= num2;
		}
		return v;
	}

	public static float Dot(float[] a, float[] b)
	{
		if (a == null || b == null)
		{
			return 0f;
		}
		int num = Math.Min(a.Length, b.Length);
		float num2 = 0f;
		Vector<float> left = default;
		int count = Vector<float>.Count;
		int i;
		for (i = 0; i <= num - count; i += count)
		{
			left += new Vector<float>(a, i) * new Vector<float>(b, i);
		}
		num2 = Vector.Dot(left, Vector<float>.One);
		for (; i < num; i++)
		{
			num2 += a[i] * b[i];
		}
		return num2;
	}

	public static string SubKey(string key, int n)
	{
		return key + "\u001f" + n;
	}

	public static string BaseKey(string key)
	{
		int num = (key ?? "").IndexOf('\u001f');
		if (num >= 0)
		{
			return key.Substring(0, num);
		}
		return key;
	}

	public static Dictionary<string, float> Scores(float[] query, IEnumerable<KeyValuePair<string, float[]>> index)
	{
		Dictionary<string, float> dictionary = new Dictionary<string, float>(StringComparer.Ordinal);
		if (query == null || index == null)
		{
			return dictionary;
		}
		foreach (KeyValuePair<string, float[]> item in index)
		{
			if (item.Value != null)
			{
				string key = BaseKey(item.Key);
				float num = Dot(query, item.Value);
				if (!dictionary.TryGetValue(key, out var value) || num > value)
				{
					dictionary[key] = num;
				}
			}
		}
		return dictionary;
	}

	public static List<string> Hits(IReadOnlyDictionary<string, float> scores, float threshold = 0.5f, float band = 0.1f, int max = 12)
	{
		if (scores == null || scores.Count == 0)
		{
			return new List<string>();
		}
		float num = scores.Values.Max();
		float floor = Math.Max(threshold, num - band);
		return (from kv in (from kv in scores
				where kv.Value >= floor
				orderby kv.Value descending
				select kv).ThenBy((KeyValuePair<string, float> kv) => kv.Key, StringComparer.Ordinal).Take(Math.Max(0, max))
			select kv.Key).ToList();
	}

	public static List<T> Merge<T>(IEnumerable<T> textOrdered, IEnumerable<T> all, Func<T, string> key, IReadOnlyList<string> aiHits)
	{
		List<T> list = (textOrdered ?? Enumerable.Empty<T>()).ToList();
		if (aiHits == null || aiHits.Count == 0 || all == null || key == null)
		{
			return list;
		}
		HashSet<string> hashSet = new HashSet<string>(list.Select(key), StringComparer.Ordinal);
		Dictionary<string, T> dictionary = new Dictionary<string, T>(StringComparer.Ordinal);
		foreach (T item in all)
		{
			string text = key(item);
			if (text != null && !dictionary.ContainsKey(text))
			{
				dictionary[text] = item;
			}
		}
		foreach (string aiHit in aiHits)
		{
			if (hashSet.Add(aiHit) && dictionary.TryGetValue(aiHit, out var value))
			{
				list.Add(value);
			}
		}
		return list;
	}

	public static List<T> OrderByRelevance<T>(IEnumerable<T> textMatched, Func<T, int> tier, Func<T, string> key, IReadOnlyDictionary<string, float> scores)
	{
		List<(T, int, int)> source = (textMatched ?? Enumerable.Empty<T>()).Select((T x, int i) => (x: x, i: i, t: tier(x))).ToList();
		return ((scores == null || scores.Count == 0) ? source.OrderBy(((T x, int i, int t) p) => p.t).ThenBy(((T x, int i, int t) p) => p.i) : source.OrderBy(((T x, int i, int t) p) => p.t).ThenByDescending(((T x, int i, int t) p) => S(p.x)).ThenBy(((T x, int i, int t) p) => p.i)).Select(((T x, int i, int t) p) => p.x).ToList();
		float S(T x)
		{
			if (scores != null && key != null)
			{
				string text = key(x);
				if (text != null && scores.TryGetValue(text, out var value))
				{
					return value;
				}
			}
			return float.NegativeInfinity;
		}
	}

	public static List<T> Blend<T>(IEnumerable<T> items, Func<T, bool> textMatch, Func<T, int> tier, Func<T, float> score, Func<T, bool> aiHit, bool aiOn)
	{
		List<(T, int, bool)> source = (items ?? Enumerable.Empty<T>()).Select((T x, int i) => (x: x, i: i, text: textMatch(x))).ToList();
		IEnumerable<(T, int, int)> source2 = source.Where(((T x, int i, bool text) p) => p.text).Select(((T x, int i, bool text) p) => (x: p.x, i: p.i, t: tier(p.x)));
		IOrderedEnumerable<(T, int, int)> source3 = (aiOn ? source2.OrderBy(((T x, int i, int t) p) => p.t).ThenByDescending(((T x, int i, int t) p) => S(p.x)).ThenBy(((T x, int i, int t) p) => p.i) : source2.OrderBy(((T x, int i, int t) p) => p.t).ThenBy(((T x, int i, int t) p) => p.i));
		return Enumerable.Concat(second: aiOn ? source.Where(((T x, int i, bool text) p) => !p.text && aiHit != null && aiHit(p.x)).OrderByDescending(((T x, int i, bool text) p) => S(p.x)).ThenBy(((T x, int i, bool text) p) => p.i)
			.Select(((T x, int i, bool text) p) => p.x) : Enumerable.Empty<T>(), first: source3.Select(((T x, int i, int t) p) => p.x)).ToList();
		float S(T x)
		{
			float num = score?.Invoke(x) ?? float.NaN;
			if (!float.IsNaN(num))
			{
				return num;
			}
			return float.NegativeInfinity;
		}
	}

	public static int AiOrder(IReadOnlyList<string> aiHits, string key)
	{
		if (aiHits == null || key == null)
		{
			return int.MaxValue;
		}
		for (int i = 0; i < aiHits.Count; i++)
		{
			if (string.Equals(aiHits[i], key, StringComparison.Ordinal))
			{
				return i;
			}
		}
		return int.MaxValue;
	}

	public static string Text(params string[] parts)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		string[] array = parts ?? Array.Empty<string>();
		for (int i = 0; i < array.Length; i++)
		{
			string text = (array[i] ?? "").Replace('\n', ' ').Replace('\r', ' ').Trim();
			if (text.Length > 0 && hashSet.Add(text))
			{
				list.Add(text);
			}
		}
		return string.Join(" · ", list);
	}

	public static bool WorthAsking(string query)
	{
		return (query ?? "").Count(char.IsLetterOrDigit) >= 2;
	}
}
