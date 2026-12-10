using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using SysInfoWpf.Services.AiSearch;

namespace SysInfoWpf.Services.BrowserExt;

public static class BrowserExtLogic
{
	public const string UpdateUrlValue = "update_url";

	private const string ChromeKey = "Software\\Google\\Chrome\\Extensions";

	private const string ChromeKeyWow = "Software\\WOW6432Node\\Google\\Chrome\\Extensions";

	private const string EdgeKey = "Software\\Microsoft\\Edge\\Extensions";

	private const string EdgeKeyWow = "Software\\WOW6432Node\\Microsoft\\Edge\\Extensions";

	public static IReadOnlyList<string> KeyPaths(BrowserKind b, string extId, bool is64)
	{
		if (!BrowserExtensionParser.IsExtensionId(extId))
		{
			return Array.Empty<string>();
		}
		string text = ((b == BrowserKind.Chrome) ? "Software\\Google\\Chrome\\Extensions" : "Software\\Microsoft\\Edge\\Extensions");
		string text2 = ((b == BrowserKind.Chrome) ? "Software\\WOW6432Node\\Google\\Chrome\\Extensions" : "Software\\WOW6432Node\\Microsoft\\Edge\\Extensions");
		if (is64)
		{
			return new string[2]
			{
				text + "\\" + extId,
				text2 + "\\" + extId
			};
		}
		return new string[1] { text + "\\" + extId };
	}

	public static List<ExtRegWrite> InstallWrites(BrowserExtension e, IEnumerable<BrowserKind> present, bool is64)
	{
		List<ExtRegWrite> list = new List<ExtRegWrite>();
		if (e == null)
		{
			return list;
		}
		foreach (BrowserKind item in (present ?? Enumerable.Empty<BrowserKind>()).Distinct())
		{
			if (!e.Supports(item) || (!BrowserExtensionParser.IsUpdateUrl(item, e.UpdateUrlFor(item)) && !EdgeFromChromeStore(e, item)))
			{
				continue;
			}
			foreach (string item2 in KeyPaths(item, e.IdFor(item), is64))
			{
				list.Add(new ExtRegWrite(item2, "update_url", e.UpdateUrlFor(item)));
			}
		}
		return list;
	}

	public static bool EdgeFromChromeStore(BrowserExtension e, BrowserKind b)
	{
		if (b == BrowserKind.Edge && e != null && BrowserExtensionParser.IsExtensionId(e.EdgeId) && e.EdgeId == e.ChromeId)
		{
			return e.EdgeUpdateUrl == "https://clients2.google.com/service/update2/crx";
		}
		return false;
	}

	public static List<BrowserKind> Targets(BrowserExtension e, IEnumerable<BrowserKind> present)
	{
		return (from b in (present ?? Enumerable.Empty<BrowserKind>()).Distinct()
			where e != null && e.Supports(b)
			select b).ToList();
	}

	public static bool HasRegistryInstall(IExtRegistry reg, BrowserKind b, string extId, bool is64)
	{
		if (reg != null)
		{
			return KeyPaths(b, extId, is64).Any((string p) => reg.KeyExists(p) && (reg.GetString(p, "update_url") ?? "").Length > 0);
		}
		return false;
	}

	public static void Apply(IExtRegistry reg, IEnumerable<ExtRegWrite> writes)
	{
		foreach (ExtRegWrite write in writes)
		{
			reg.SetString(write.Path, write.Name, write.Value);
		}
	}

	public static int RemoveRegistry(IExtRegistry reg, BrowserKind b, string extId, bool is64)
	{
		int num = 0;
		foreach (string item in KeyPaths(b, extId, is64))
		{
			if (reg.KeyExists(item) && (reg.GetString(item, "update_url") ?? "").Length > 0)
			{
				reg.DeleteKey(item);
				num++;
			}
		}
		return num;
	}

	public static ExtBrowserState StateFor(BrowserExtension e, BrowserKind b, bool browserPresent, bool regKey, bool inProfile)
	{
		if (e == null || !e.Supports(b))
		{
			return ExtBrowserState.NotSupported;
		}
		if (inProfile)
		{
			if (!regKey)
			{
				return ExtBrowserState.Installed;
			}
			return ExtBrowserState.InstalledByQa;
		}
		if (!browserPresent)
		{
			return ExtBrowserState.BrowserMissing;
		}
		if (!regKey)
		{
			return ExtBrowserState.NotInstalled;
		}
		return ExtBrowserState.Pending;
	}

	public static ExtRemoveAction RemoveAction(bool regKey, bool inProfile)
	{
		if (!regKey)
		{
			if (!inProfile)
			{
				return ExtRemoveAction.None;
			}
			return ExtRemoveAction.OpenExtensionsPage;
		}
		return ExtRemoveAction.DeleteRegistry;
	}

	public static ExtRemoveAction RemoveAction(ExtBrowserState s)
	{
		switch (s)
		{
		case ExtBrowserState.Pending:
		case ExtBrowserState.InstalledByQa:
			return ExtRemoveAction.DeleteRegistry;
		case ExtBrowserState.Installed:
			return ExtRemoveAction.OpenExtensionsPage;
		default:
			return ExtRemoveAction.None;
		}
	}

	public static string ExtensionsPageUrl(BrowserKind b, string extId)
	{
		if (!BrowserExtensionParser.IsExtensionId(extId))
		{
			return "";
		}
		return ((b == BrowserKind.Chrome) ? "chrome" : "edge") + "://extensions/?id=" + extId;
	}

	public static string ExtensionsPageUrl(BrowserKind b)
	{
		return ((b == BrowserKind.Chrome) ? "chrome" : "edge") + "://extensions";
	}

	public static bool Installable(IReadOnlyDictionary<BrowserKind, ExtBrowserState> states)
	{
		return states?.Values.Any((ExtBrowserState s) => s == ExtBrowserState.NotInstalled) ?? false;
	}

	public static bool Removable(IReadOnlyDictionary<BrowserKind, ExtBrowserState> states)
	{
		return states?.Values.Any((ExtBrowserState s) => RemoveAction(s) != ExtRemoveAction.None) ?? false;
	}

	public static bool PresentEverywhere(IReadOnlyDictionary<BrowserKind, ExtBrowserState> states)
	{
		if (states == null)
		{
			return false;
		}
		List<ExtBrowserState> list = states.Values.Where((ExtBrowserState s) =>
		{
			bool flag = (uint)s <= 1u;
			return !flag;
		}).ToList();
		if (list.Count > 0)
		{
			return list.All((ExtBrowserState s) => s != ExtBrowserState.NotInstalled);
		}
		return false;
	}

	public static string GroupName(IEnumerable<BrowserExtensionGroup> groups, string id, bool english)
	{
		BrowserExtensionGroup browserExtensionGroup = groups?.FirstOrDefault((BrowserExtensionGroup x) => x.Id == id);
		if (browserExtensionGroup != null)
		{
			if (!english)
			{
				return browserExtensionGroup.NameVi;
			}
			return browserExtensionGroup.NameEn;
		}
		if (!english)
		{
			return "Khác";
		}
		return "Other";
	}

	public static string Description(BrowserExtension e, bool english)
	{
		if (e != null)
		{
			if (!english)
			{
				return e.DescriptionVi;
			}
			return e.DescriptionEn;
		}
		return "";
	}

	public static IReadOnlyList<ExtSearchEntry> SearchEntries(IEnumerable<BrowserExtension> list, IEnumerable<BrowserExtensionGroup> groups, bool english)
	{
		return (list ?? Enumerable.Empty<BrowserExtension>()).Select((BrowserExtension e) => new ExtSearchEntry(e.Id, string.Join("\n", new string[5]
		{
			e.NameFor(english),
			e.Publisher,
			Description(e, english),
			GroupName(groups, e.Group, english),
			(e.NameFor(!english) == e.NameFor(english)) ? "" : e.NameFor(!english)
		}.Where((string s) => !string.IsNullOrEmpty(s))))).ToList();
	}

	public static List<SemanticItem> SemanticItems(IEnumerable<BrowserExtension> list, IEnumerable<BrowserExtensionGroup> groups)
	{
		return (list ?? Enumerable.Empty<BrowserExtension>()).Select((BrowserExtension e) => SemanticSources.CatalogItem(e.Id, e.Name, e.NameFor(english: true), e.DescriptionVi, e.DescriptionEn, e.Publisher, GroupName(groups, e.Group, english: false), GroupName(groups, e.Group, english: true), null)).ToList();
	}

	public static List<string> LocalSearch(IReadOnlyList<ExtSearchEntry> entries, string query)
	{
		string[] words = Fold(query).Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		if (entries == null)
		{
			return new List<string>();
		}
		if (words.Length == 0)
		{
			return entries.Select((ExtSearchEntry x) => x.Key).ToList();
		}
		return (from r in entries.Select((ExtSearchEntry x, int i) => (x: x, i: i, t: Fold(x.Text), n: Fold(x.Text.Split('\n')[0])))
			where words.All((string w) => r.t.Contains(w, StringComparison.Ordinal))
			orderby (!words.All((string w) => r.n.Contains(w, StringComparison.Ordinal))) ? 1 : 0, r.i
			select r.x.Key).ToList();
	}

	public static string Fold(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		string text = s.Normalize(NormalizationForm.FormD);
		foreach (char c in text)
		{
			if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
			{
				char c2 = char.ToLowerInvariant(c);
				StringBuilder stringBuilder2 = stringBuilder;
				char value;
				if (c2 == 'đ')
				{
					value = 'd';
				}
				else
				{
					value = (char.IsLetterOrDigit(c2) ? c2 : ' ');
				}
				stringBuilder2.Append(value);
			}
		}
		return stringBuilder.ToString();
	}
}
