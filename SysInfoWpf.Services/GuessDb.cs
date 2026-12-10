using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;

namespace SysInfoWpf.Services;

public static class GuessDb
{
	public const string Disk = "disk";

	public const string RamPart = "rampart";

	private static readonly ConcurrentDictionary<string, Dictionary<string, Dictionary<string, string>>> Sets = new ConcurrentDictionary<string, Dictionary<string, Dictionary<string, string>>>();

	public static string NormKey(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		string text = s.ToUpperInvariant();
		foreach (char c in text)
		{
			if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
			{
				stringBuilder.Append(c);
			}
		}
		if (stringBuilder.Length <= 80)
		{
			return stringBuilder.ToString();
		}
		return stringBuilder.ToString(0, 80);
	}

	public static void Reload(string dataset)
	{
		Sets.TryRemove(dataset ?? "", out var _);
	}

	public static int Validate(byte[] gz)
	{
		try
		{
			var (array, list) = HwDbCache.ParseTsvGz(gz);
			return (Array.IndexOf(array, "Key") >= 0) ? list.Count : 0;
		}
		catch (Exception)
		{
			return 0;
		}
	}

	public static IReadOnlyDictionary<string, string> Find(string dataset, string model)
	{
		string text = NormKey(model);
		if (text.Length < 6)
		{
			return null;
		}
		if (!Sets.GetOrAdd(dataset, Load).TryGetValue(text, out var value))
		{
			return null;
		}
		return value;
	}

	public static string Get(IReadOnlyDictionary<string, string> row, string col)
	{
		if (row == null || !row.TryGetValue(col, out var value))
		{
			return "";
		}
		return value ?? "";
	}

	private static Dictionary<string, Dictionary<string, string>> Load(string dataset)
	{
		Dictionary<string, Dictionary<string, string>> dictionary = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
		try
		{
			byte[] array = HwDbCache.TryReadVerified(dataset, out var _);
			if (array == null)
			{
				return dictionary;
			}
			(string[] Cols, List<string[]> Rows) tuple = HwDbCache.ParseTsvGz(array);
			string[] item = tuple.Cols;
			List<string[]> item2 = tuple.Rows;
			int num = Array.IndexOf(item, "Key");
			if (num < 0)
			{
				return dictionary;
			}
			foreach (string[] item3 in item2)
			{
				if (num >= item3.Length)
				{
					continue;
				}
				string text = NormKey(item3[num]);
				if (text.Length >= 6)
				{
					Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.Ordinal);
					for (int i = 0; i < item.Length && i < item3.Length; i++)
					{
						dictionary2[item[i]] = (item3[i] ?? "").Trim();
					}
					dictionary[text] = dictionary2;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("GuessDb.Catch", ex);
		}
		return dictionary;
	}

	public static string CheckUrl(IReadOnlyDictionary<string, string> row, string fallbackQuery)
	{
		if (Uri.TryCreate(Get(row, "Url"), UriKind.Absolute, out Uri result) && result.Scheme == Uri.UriSchemeHttps)
		{
			return result.AbsoluteUri;
		}
		return SpecSearch.Url(fallbackQuery) ?? "https://www.google.com/search?q=";
	}
}
