using System;
using System.Linq;

namespace SysInfoWpf.Services;

internal static class AppIconMap
{
	public const string AppDefault = "apps";

	public const string ExtensionDefault = "puzzle";

	public const string StoreKey = "g:E719:#0078D4";

	public const string RuntimeKey = "g:E7B8:#7C3AED";

	public const string DriverKey = "driver";

	public const string SystemKey = "os";

	public const string AiKey = "ai";

	public static string Glyph(string hex, string color)
	{
		return "g:" + hex + ":" + color;
	}

	private static string[] Tokens(string s)
	{
		return (s ?? "").ToLowerInvariant().Split(new char[9] { ' ', '-', '_', '/', '&', ',', '.', '(', ')' }, StringSplitOptions.RemoveEmptyEntries);
	}

	private static bool Has(string all, params string[] keys)
	{
		return keys.Any((string k) => all.Contains(k, StringComparison.Ordinal));
	}

	public static string Category(string slug, string nameEn = "")
	{
		string[] array = Tokens(slug + " " + nameEn);
		string all = string.Join(" ", array);
		if (array.Contains("ai") || array.Contains("llm") || Has(all, "artificial", "chatbot", "copilot"))
		{
			return "ai";
		}
		if (Has(all, "archive", "zip", "compress"))
		{
			return "folder";
		}
		if (Has(all, "browser"))
		{
			return "globe";
		}
		if (Has(all, "office", "pdf", "document", "productiv", "note"))
		{
			return Glyph("E8A5", "#D83B01");
		}
		if (Has(all, "music", "audio"))
		{
			return Glyph("E8D6", "#DB2777");
		}
		if (Has(all, "photo", "image", "graphic", "design", "draw"))
		{
			return Glyph("E790", "#C026D3");
		}
		if (Has(all, "media", "video", "player", "movie", "stream"))
		{
			return Glyph("E714", "#E11D48");
		}
		if (array.Contains("ide") || Has(all, "dev", "code", "program"))
		{
			return Glyph("E943", "#512BD4");
		}
		if (Has(all, "social"))
		{
			return Glyph("E716", "#2563EB");
		}
		if (Has(all, "chat", "messag", "comm", "mail"))
		{
			return Glyph("E8BD", "#0891B2");
		}
		if (Has(all, "remote", "network", "vpn"))
		{
			return "net";
		}
		if (Has(all, "secur", "antivirus", "privacy"))
		{
			return "sec";
		}
		if (Has(all, "backup", "cloud", "sync"))
		{
			return Glyph("E753", "#0284C7");
		}
		if (Has(all, "download", "torrent"))
		{
			return Glyph("E896", "#0284C7");
		}
		if (Has(all, "runtime", "framework", "redist", "librar"))
		{
			return "g:E7B8:#7C3AED";
		}
		if (Has(all, "driver", "hardware"))
		{
			return "driver";
		}
		if (Has(all, "input", "keyboard", "language", "font"))
		{
			return "key";
		}
		if (Has(all, "game"))
		{
			return Glyph("E7FC", "#107C41");
		}
		if (Has(all, "educat", "learn", "school", "dictionar"))
		{
			return Glyph("E7BE", "#CA8A04");
		}
		if (Has(all, "system", "util", "tool", "maint", "clean"))
		{
			return "tools";
		}
		return "apps";
	}

	public static string ExtGroup(string id, string nameEn = "")
	{
		string[] array = Tokens(id + " " + nameEn);
		string all = string.Join(" ", array);
		if (array.Contains("ai") || Has(all, "artificial", "chatbot"))
		{
			return "ai";
		}
		if (array.Contains("ads") || array.Contains("ad") || Has(all, "quang cao", "adblock"))
		{
			return "sec";
		}
		if (Has(all, "mat khau", "password"))
		{
			return Glyph("E72E", "#0D9488");
		}
		if (Has(all, "bao mat", "rieng tu", "privacy", "secur"))
		{
			return "sec";
		}
		if (Has(all, "dich", "translat", "ngon ngu", "language"))
		{
			return "globe";
		}
		if (array.Contains("hoc") || Has(all, "educat", "learn"))
		{
			return Glyph("E7BE", "#CA8A04");
		}
		if (Has(all, "tai xuong", "download"))
		{
			return Glyph("E896", "#0284C7");
		}
		if (array.Contains("anh") || Has(all, "chup", "screenshot", "image", "photo"))
		{
			return Glyph("E722", "#C026D3");
		}
		if (Has(all, "video", "media", "youtube", "nhac", "music"))
		{
			return Glyph("E714", "#E11D48");
		}
		if (Has(all, "mua sam", "shopping", "coupon"))
		{
			return Glyph("E719", "#EA580C");
		}
		if (Has(all, "ghi chu", "note", "nang suat", "productiv", "cong viec", "work"))
		{
			return Glyph("E8A5", "#D83B01");
		}
		if (Has(all, "tab", "quan ly", "manage"))
		{
			return "dash";
		}
		if (Has(all, "mang xa hoi", "social"))
		{
			return Glyph("E716", "#0891B2");
		}
		if (array.Contains("dev") || Has(all, "lap trinh", "developer", "code"))
		{
			return Glyph("E943", "#512BD4");
		}
		return "puzzle";
	}

	public static string Installed(bool store, bool runtime, bool systemComp, string name, string publisher = "")
	{
		string all = (name ?? "").ToLowerInvariant();
		if (store)
		{
			return "g:E719:#0078D4";
		}
		if (runtime || Has(all, "redistributable", "runtime", ".net ", "directx", "framework"))
		{
			return "g:E7B8:#7C3AED";
		}
		if (Has(all, "driver", "chipset", "firmware"))
		{
			return "driver";
		}
		if (systemComp || Has(all, "update for", "security update", "hotfix"))
		{
			return "os";
		}
		return "apps";
	}
}
