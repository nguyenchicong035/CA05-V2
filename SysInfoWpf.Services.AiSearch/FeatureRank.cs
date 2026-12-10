using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace SysInfoWpf.Services.AiSearch;

public static class FeatureRank
{
	private sealed class Prepared
	{
		public string[][] Fields;

		public double[] FieldW;

		public HashSet<string>[] Sets;

		public string NormTitleVi;

		public string NormTitleEn;
	}

	public const double TextAccept = 0.45;

	public const double Strong = 0.55;

	private static readonly HashSet<string> Generic = new HashSet<string>(StringComparer.Ordinal)
	{
		"kiem", "tra", "test", "thu", "phan", "mem", "may", "tinh", "sua", "loi",
		"cach", "lam", "sao", "the", "nao", "bi", "cua", "va", "cho", "toi",
		"minh", "xem", "mo", "tim", "o", "trong", "tren", "duoc", "khong", "co",
		"la", "gi", "nhu", "de", "voi", "cai", "dat", "app", "ung", "dung",
		"windows", "win", "pc", "computer", "laptop", "check", "fix", "how", "my", "of",
		"for", "is", "not", "and", "software", "program", "tool", "tools", "cong", "cu",
		"chuc", "nang", "mot", "nhung", "cac", "hay", "bang", "giup", "quan", "ly"
	};

	private static readonly ConditionalWeakTable<FeatureEntry, Prepared> Cache = new ConditionalWeakTable<FeatureEntry, Prepared>();

	public const double ExternalMin = 0.6;

	public static float Threshold(string source)
	{
		return source switch
		{
			"app.features" => 0.52f, 
			"hub.browserext" => 0.56f, 
			"hub.catalog" => 0.52f, 
			_ => 0.5f, 
		};
	}

	public static double AiNorm(float cos, string source)
	{
		if (float.IsNaN(cos))
		{
			return 0.0;
		}
		float num = Threshold(source);
		if (cos < num)
		{
			return 0.0;
		}
		return Math.Min(1.0, 0.1 + 0.9 * (double)(cos - num) / 0.22);
	}

	public static double Combine(double text, double ai)
	{
		return 1.0 - (1.0 - Math.Min(1.0, Math.Max(0.0, text))) * (1.0 - Math.Min(1.0, Math.Max(0.0, ai))) + ((text > 1.0) ? (text - 1.0) : 0.0);
	}

	public static bool IsGeneric(string normToken)
	{
		return Generic.Contains(normToken);
	}

	public static string[] Tokens(string s)
	{
		string text = ToolsSearchCore.Normalize(s ?? "");
		List<string> list = new List<string>();
		int i = 0;
		while (i < text.Length)
		{
			for (; i < text.Length && !char.IsLetterOrDigit(text[i]); i++)
			{
			}
			int num;
			for (num = i; i < text.Length && (char.IsLetterOrDigit(text[i]) || ((text[i] == '.' || text[i] == '+') && i + 1 < text.Length && char.IsLetterOrDigit(text[i + 1]) && i > num)); i++)
			{
			}
			if (i > num)
			{
				list.Add(text.Substring(num, i - num));
			}
		}
		return list.ToArray();
	}

	private static double Weight(string t)
	{
		if (!Generic.Contains(t))
		{
			if (t.Length != 1)
			{
				return 1.0;
			}
			return 0.45;
		}
		return 0.12;
	}

	public static bool GenericOnly(string query)
	{
		string[] array = Tokens(query);
		if (array.Length != 0)
		{
			return array.All((string t) => Generic.Contains(t));
		}
		return false;
	}

	private static double Field(string[] q, double[] w, double total, string[] f, HashSet<string> fset)
	{
		if (f.Length == 0)
		{
			return 0.0;
		}
		double num = 0.0;
		double num2 = 0.0;
		bool[] array = new bool[q.Length];
		for (int i = 0; i < q.Length; i++)
		{
			string t = q[i];
			bool flag = fset.Contains(t);
			double num3 = 1.0;
			if (!flag && i == q.Length - 1 && t.Length >= 3)
			{
				flag = f.Any((string x) => x.Length > t.Length && x.StartsWith(t, StringComparison.Ordinal));
				num3 = 0.8;
			}
			if (flag)
			{
				array[i] = true;
				num += w[i] * num3;
				if (!Generic.Contains(t))
				{
					num2 += w[i] * num3;
				}
			}
		}
		if (num2 <= 0.0)
		{
			return 0.0;
		}
		double num4 = num / total;
		if (q.Length == 1)
		{
			return num4;
		}
		int num5 = 0;
		int num6 = 0;
		for (int num7 = 0; num7 + 1 < q.Length; num7++)
		{
			if (Generic.Contains(q[num7]) && Generic.Contains(q[num7 + 1]))
			{
				continue;
			}
			num5++;
			if (!array[num7] || !array[num7 + 1])
			{
				continue;
			}
			for (int num8 = 0; num8 + 1 < f.Length; num8++)
			{
				if (f[num8] == q[num7] && (f[num8 + 1] == q[num7 + 1] || (num7 + 1 == q.Length - 1 && f[num8 + 1].StartsWith(q[num7 + 1], StringComparison.Ordinal))))
				{
					num6++;
					break;
				}
			}
		}
		double num9 = ((num5 == 0) ? 1.0 : ((double)num6 / (double)num5));
		return num4 * (0.55 + 0.45 * num9);
	}

	private static Prepared Prep(FeatureEntry e)
	{
		return Cache.GetValue(e, (FeatureEntry x) =>
		{
			List<(string[], double)> list = new List<(string[], double)>
			{
				(Tokens(x.TitleVi), 1.0),
				(Tokens(x.TitleEn), 1.0)
			};
			foreach (string item in x.SynVi.Concat(x.SynEn))
			{
				list.Add((Tokens(item), 0.97));
			}
			string[] array = x.Keywords ?? Array.Empty<string>();
			foreach (string s in array)
			{
				list.Add((Tokens(s), 0.9));
			}
			list.Add((Tokens(x.DescVi), 0.8));
			list.Add((Tokens(x.DescEn), 0.8));
			list.Add((Tokens(string.Join(" | ", new string[4] { x.TitleVi, x.TitleEn, x.DescVi, x.DescEn }.Concat(x.SynVi).Concat(x.SynEn))), 0.7));
			List<(string[], double)> source = list.Where(((string[] T, double W) f) => f.T.Length != 0).ToList();
			return new Prepared
			{
				Fields = source.Select(((string[] T, double W) f) => f.T).ToArray(),
				FieldW = source.Select(((string[] T, double W) f) => f.W).ToArray(),
				Sets = source.Select(((string[] T, double W) f) => new HashSet<string>(f.T, StringComparer.Ordinal)).ToArray(),
				NormTitleVi = string.Join(" ", Tokens(x.TitleVi)),
				NormTitleEn = string.Join(" ", Tokens(x.TitleEn))
			};
		});
	}

	public static double TextScore(string query, FeatureEntry e)
	{
		string[] array = Tokens(query);
		if (array.Length == 0 || e == null)
		{
			return 0.0;
		}
		Prepared prepared = Prep(e);
		string text = string.Join(" ", array);
		if (text == prepared.NormTitleVi || text == prepared.NormTitleEn)
		{
			return 1.2;
		}
		bool genericOnly = array.All((string t) => Generic.Contains(t));
		double[] array2 = array.Select((string t) => (!genericOnly) ? Weight(t) : 1.0).ToArray();
		double total = array2.Sum();
		double num = 0.0;
		for (int num2 = 0; num2 < prepared.Fields.Length; num2++)
		{
			double num3 = (genericOnly ? FieldPlain(array, prepared.Fields[num2], prepared.Sets[num2]) : Field(array, array2, total, prepared.Fields[num2], prepared.Sets[num2]));
			num = Math.Max(num, num3 * prepared.FieldW[num2]);
		}
		if (!genericOnly)
		{
			return num;
		}
		return Math.Min(num, 0.4);
	}

	public static double TextScore(string query, string name, string description)
	{
		return TextScore(query, new FeatureEntry
		{
			TitleVi = (name ?? ""),
			DescVi = (description ?? "")
		});
	}

	private static double FieldPlain(string[] q, string[] f, HashSet<string> set)
	{
		return (double)q.Count((string t) => set.Contains(t)) / (double)q.Length;
	}

	public static List<FeatureHit> Rank(string query, IEnumerable<FeatureEntry> entries, IReadOnlyDictionary<string, float> cos, Func<FeatureEntry, bool> filter = null, int max = 12)
	{
		List<FeatureHit> list = new List<FeatureHit>();
		if (string.IsNullOrWhiteSpace(query))
		{
			return list;
		}
		foreach (FeatureEntry item in entries ?? Enumerable.Empty<FeatureEntry>())
		{
			if (filter != null && !filter(item))
			{
				continue;
			}
			double num = TextScore(query, item);
			float cos2 = ((cos != null && cos.TryGetValue(item.Key, out var value)) ? value : float.NaN);
			double num2 = AiNorm(cos2, "app.features");
			if (!(num < 0.45) || !(num2 <= 0.0))
			{
				double num3 = Combine(num, num2);
				if (num < 0.45)
				{
					num3 *= 0.85;
				}
				list.Add(new FeatureHit(item, num, cos2, num3));
			}
		}
		if (list.Count == 0)
		{
			return list;
		}
		double top = list.Max((FeatureHit h) => h.Score);
		return (from h in list
			where !h.AiOnly || h.Score >= top - 0.35
			orderby h.Score descending, (int)h.Entry.Kind, h.Entry.TitleVi.Length
			select h).Take(Math.Max(1, max)).ToList();
	}

	public static double ExternalScore(string query, string name, string description, float cos, string source)
	{
		return Combine(Math.Max(TextScore(query, name, null), 0.85 * TextScore(query, "", description)), AiNorm(cos, source));
	}

	public static bool ExternalAccept(double score)
	{
		return score >= 0.6;
	}

	public static List<FeatureHit> KeepBeside(List<FeatureHit> features, double bestExternal)
	{
		return features.Where((FeatureHit h) => !h.AiOnly || h.Score >= bestExternal).ToList();
	}

	public static List<(T Item, double Score)> RankExternal<T>(string query, IEnumerable<T> items, Func<T, string> key, Func<T, string> name, Func<T, string> description, IReadOnlyDictionary<string, float> cos, string source, int max)
	{
		List<(T, double)> list = new List<(T, double)>();
		if (string.IsNullOrWhiteSpace(query) || items == null)
		{
			return list;
		}
		foreach (T item in items)
		{
			float cos2 = ((cos != null && cos.TryGetValue(key(item) ?? "", out var value)) ? value : float.NaN);
			double num = ExternalScore(query, name(item), description(item), cos2, source);
			if (ExternalAccept(num))
			{
				list.Add((item, num));
			}
		}
		return list.OrderByDescending(((T, double) p) => p.Item2).Take(Math.Max(0, max)).ToList();
	}
}
