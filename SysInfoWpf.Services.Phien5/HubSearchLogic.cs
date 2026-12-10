using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace SysInfoWpf.Services.Phien5;

internal static class HubSearchLogic
{
	public const int DebounceMs = 250;

	private static readonly string[][] Filler = new string[11][]
	{
		new string[2] { "phan", "mem" },
		new string[2] { "ung", "dung" },
		new string[2] { "chuong", "trinh" },
		new string[2] { "tai", "ve" },
		new string[2] { "cai", "dat" },
		new string[1] { "app" },
		new string[1] { "apps" },
		new string[1] { "software" },
		new string[1] { "program" },
		new string[1] { "programs" },
		new string[1] { "download" }
	};

	public static bool Matches(string query, string id, string displayName, CatalogApp c, string publisher = null, string description = null)
	{
		string[] array = QueryWords(query);
		if (array.Length == 0)
		{
			return true;
		}
		InlineArray9<string> buffer = default;
		buffer[0] = displayName;
		buffer[1] = c?.Name;
		buffer[2] = c?.NameVi;
		buffer[3] = c?.CategoryVi;
		buffer[4] = c?.CategoryEn;
		buffer[5] = id;
		buffer[6] = Publisher(id, c);
		buffer[7] = publisher;
		buffer[8] = SiteHost(c?.Site);
		string hay = ToolsSearchCore.Normalize(string.Join(" ", (ReadOnlySpan<string?>)buffer));
		if (array.All((string w) => hay.Contains(w, StringComparison.Ordinal)))
		{
			return true;
		}
		if (!string.IsNullOrWhiteSpace(description))
		{
			return HubSearchRank.WordStart(ToolsSearchCore.Normalize(description), string.Join(" ", array));
		}
		return false;
	}

	public static string[] QueryWords(string query)
	{
		string[] w = ToolsSearchCore.Normalize((query ?? "").Trim()).Split(' ', StringSplitOptions.RemoveEmptyEntries);
		List<string> list = new List<string>();
		int i;
		for (i = 0; i < w.Length; i++)
		{
			string[] array = Filler.FirstOrDefault((string[] p) => i + p.Length <= w.Length && p.Select((string x, int k) => w[i + k] == x).All((bool b) => b));
			if (array != null)
			{
				i += array.Length - 1;
			}
			else
			{
				list.Add(w[i]);
			}
		}
		if (list.Count <= 0)
		{
			return w;
		}
		return list.ToArray();
	}

	public static string Publisher(string id, CatalogApp c)
	{
		string text = c?.DirectPackage?.Publisher ?? "";
		if (text.Length > 0)
		{
			return text;
		}
		int num = (id ?? "").IndexOf('.');
		if (num <= 0)
		{
			return "";
		}
		return id.Substring(0, num);
	}

	private static string SiteHost(string site)
	{
		if (!Uri.TryCreate(site ?? "", UriKind.Absolute, out Uri result))
		{
			return "";
		}
		return result.Host.Replace("www.", "");
	}
}
