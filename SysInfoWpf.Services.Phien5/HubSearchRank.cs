using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Phien5;

internal static class HubSearchRank
{
	public const int Exact = 0;

	public const int NamePrefix = 1;

	public const int NameWordPrefix = 2;

	public const int NameContains = 3;

	public const int NameAllWords = 4;

	public const int IdOrPublisher = 5;

	public const int DescriptionLead = 6;

	public const int Description = 7;

	public const int OtherWordPrefix = 8;

	public const int Other = 9;

	public static int Rank(string query, IEnumerable<string> names, string idPublisher, string other, string description = null)
	{
		string text = ToolsSearchCore.Normalize((query ?? "").Trim());
		if (text.Length == 0)
		{
			return 0;
		}
		string[] array = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		int num = int.MaxValue;
		foreach (string item in names ?? Enumerable.Empty<string>())
		{
			string n = ToolsSearchCore.Normalize(item ?? "");
			if (n.Length != 0)
			{
				int num2 = ((!(n == text)) ? (n.StartsWith(text, StringComparison.Ordinal) ? 1 : (WordStart(n, text) ? 2 : (CamelStart(item, text) ? 3 : ((array.Length > 1 && array.All((string w) => n.Contains(w, StringComparison.Ordinal))) ? 4 : (n.Contains(text, StringComparison.Ordinal) ? 9 : int.MaxValue))))) : 0);
				if (num2 < num)
				{
					num = num2;
				}
			}
		}
		if (num != int.MaxValue)
		{
			return num;
		}
		string ip = ToolsSearchCore.Normalize(idPublisher ?? "");
		if (array.All((string w) => WordStart(ip, w)))
		{
			return 5;
		}
		if (!string.IsNullOrWhiteSpace(description))
		{
			string phrase = string.Join(" ", HubSearchLogic.QueryWords(query));
			if (phrase.Length > 0 && description.Split(" · ").Any((string p) => ToolsSearchCore.Normalize(p).StartsWith(phrase, StringComparison.Ordinal)))
			{
				return 6;
			}
			if (WordStart(ToolsSearchCore.Normalize(description), phrase))
			{
				return 7;
			}
		}
		string o = ToolsSearchCore.Normalize(other ?? "");
		if (array.All((string w) => WordStart(o, w) || WordStart(ip, w)))
		{
			return 8;
		}
		return 9;
	}

	public static bool CamelStart(string raw, string needle)
	{
		if (string.IsNullOrEmpty(raw) || string.IsNullOrEmpty(needle))
		{
			return false;
		}
		string text = ToolsSearchCore.Normalize(raw);
		if (text.Length != raw.Length)
		{
			return false;
		}
		for (int num = text.IndexOf(needle, StringComparison.Ordinal); num >= 0; num = text.IndexOf(needle, num + 1, StringComparison.Ordinal))
		{
			if (num > 0 && char.IsUpper(raw[num]) && char.IsLower(raw[num - 1]))
			{
				return true;
			}
		}
		return false;
	}

	public static bool WordStart(string hay, string needle)
	{
		if (string.IsNullOrEmpty(hay) || string.IsNullOrEmpty(needle))
		{
			return false;
		}
		for (int num = hay.IndexOf(needle, StringComparison.Ordinal); num >= 0; num = hay.IndexOf(needle, num + 1, StringComparison.Ordinal))
		{
			if (num == 0 || !char.IsLetterOrDigit(hay[num - 1]))
			{
				return true;
			}
		}
		return false;
	}

	public static List<T> Order<T>(IEnumerable<T> items, string query, Func<T, IEnumerable<string>> names, Func<T, string> idPublisher, Func<T, string> other, Func<T, string> sortName)
	{
		List<T> list = (items ?? Enumerable.Empty<T>()).ToList();
		if ((query ?? "").Trim().Length == 0)
		{
			return list;
		}
		return (from p in (from x in list
				select (x: x, r: Rank(query, names(x), idPublisher?.Invoke(x), other?.Invoke(x))) into p
				orderby p.r
				select p).ThenBy(((T x, int r) p) => sortName?.Invoke(p.x) ?? "", StringComparer.CurrentCultureIgnoreCase)
			select p.x).ToList();
	}
}
