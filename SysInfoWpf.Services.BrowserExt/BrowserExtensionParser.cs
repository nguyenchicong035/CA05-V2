using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using SysInfoWpf.Services.SoftwareCenter;

namespace SysInfoWpf.Services.BrowserExt;

public static class BrowserExtensionParser
{
	public const int MaxItems = 1000;

	public const string ChromeStoreUpdateUrl = "https://clients2.google.com/service/update2/crx";

	public const string EdgeStoreUpdateUrl = "https://edge.microsoft.com/extensionwebstorebase/v1/crx";

	private static readonly Regex ExtIdRe = new Regex("^[a-p]{32}$", RegexOptions.CultureInvariant);

	private static readonly Regex SlugRe = new Regex("^[a-z0-9][a-z0-9._-]{0,63}$", RegexOptions.CultureInvariant);

	private static readonly string[] ChromeUpdateHosts = new string[1] { "clients2.google.com" };

	private static readonly string[] EdgeUpdateHosts = new string[1] { "edge.microsoft.com" };

	private static readonly string[] ChromeStoreHosts = new string[2] { "chromewebstore.google.com", "chrome.google.com" };

	private static readonly string[] EdgeStoreHosts = new string[1] { "microsoftedge.microsoft.com" };

	private static readonly string[] ZipHosts = new string[1] { "dl.hoangngocquanganh.com" };

	public const long MaxZipBytes = 104857600L;

	private static readonly string[] StoreSearchHosts = new string[1] { "chromewebstore.google.com" };

	private static readonly string[] SearchServerHosts = new string[1] { "hoangngocquanganh.com" };

	public static bool IsExtensionId(string id)
	{
		if (id != null)
		{
			return ExtIdRe.IsMatch(id);
		}
		return false;
	}

	public static bool IsUpdateUrl(BrowserKind b, string url)
	{
		return HostIn(url, (b == BrowserKind.Chrome) ? ChromeUpdateHosts : EdgeUpdateHosts);
	}

	public static bool IsStoreUrl(BrowserKind b, string url)
	{
		return HostIn(url, (b == BrowserKind.Chrome) ? ChromeStoreHosts : EdgeStoreHosts);
	}

	private static bool HostIn(string url, string[] hosts)
	{
		if (SoftwareCatalogParser.IsHttps(url) && SoftwareCatalogParser.HostAllowed(url, hosts))
		{
			return url.IndexOfAny(new char[5] { '"', '\0', '\r', '\n', ' ' }) < 0;
		}
		return false;
	}

	public static List<BrowserExtensionGroup> ParseGroups(JsonElement body, List<string> warnings = null)
	{
		List<BrowserExtensionGroup> list = new List<BrowserExtensionGroup>();
		if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("browser_extension_groups", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return list;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (JsonElement item in value.EnumerateArray())
		{
			if (item.ValueKind == JsonValueKind.Object)
			{
				BrowserExtensionGroup browserExtensionGroup = new BrowserExtensionGroup
				{
					Id = Str(item, "id"),
					NameVi = Cap(Str(item, "name_vi"), 80),
					NameEn = Cap(Str(item, "name_en"), 80)
				};
				if (browserExtensionGroup.NameVi.Length == 0)
				{
					browserExtensionGroup.NameVi = browserExtensionGroup.NameEn;
				}
				if (browserExtensionGroup.NameEn.Length == 0)
				{
					browserExtensionGroup.NameEn = browserExtensionGroup.NameVi;
				}
				if (!SlugRe.IsMatch(browserExtensionGroup.Id) || browserExtensionGroup.NameVi.Length == 0 || !hashSet.Add(browserExtensionGroup.Id))
				{
					warnings?.Add("browser_extension_groups: bad group");
				}
				else
				{
					list.Add(browserExtensionGroup);
				}
			}
		}
		return list;
	}

	public static List<BrowserExtension> ParseExtensions(JsonElement body, List<string> warnings = null)
	{
		List<BrowserExtension> list = new List<BrowserExtension>();
		if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("browser_extensions", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return list;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.Ordinal);
		foreach (JsonElement item in value.EnumerateArray())
		{
			if (list.Count >= 1000)
			{
				warnings?.Add("browser_extensions: too many items");
				break;
			}
			BrowserExtension browserExtension = ParseOne(item, out var why);
			if (browserExtension == null)
			{
				warnings?.Add("browser_extensions: " + why);
				continue;
			}
			if (!hashSet.Add(browserExtension.Id))
			{
				warnings?.Add("browser_extensions: duplicate id " + browserExtension.Id);
				continue;
			}
			if (browserExtension.ChromeId.Length > 0 && !hashSet2.Add("c:" + browserExtension.ChromeId))
			{
				browserExtension.ChromeId = (browserExtension.ChromeUpdateUrl = (browserExtension.ChromeStoreUrl = ""));
			}
			if (browserExtension.EdgeId.Length > 0 && !hashSet2.Add("e:" + browserExtension.EdgeId))
			{
				browserExtension.EdgeId = (browserExtension.EdgeUpdateUrl = (browserExtension.EdgeStoreUrl = ""));
			}
			if (browserExtension.ChromeId.Length == 0 && browserExtension.EdgeId.Length == 0 && !browserExtension.HasZip)
			{
				warnings?.Add("browser_extensions: " + browserExtension.Id + " duplicate store id");
			}
			else
			{
				list.Add(browserExtension);
			}
		}
		return list;
	}

	public static bool IsSearchTemplate(string tpl, bool store)
	{
		if (string.IsNullOrEmpty(tpl) || tpl.Length > 300 || !tpl.Contains("{q}", StringComparison.Ordinal))
		{
			return false;
		}
		string text = tpl.Replace("{q}", "test", StringComparison.Ordinal).Replace("{hl}", "en", StringComparison.Ordinal);
		if (text.IndexOfAny(new char[2] { '{', '}' }) >= 0)
		{
			return false;
		}
		if (HostIn(text, store ? StoreSearchHosts : SearchServerHosts) && Uri.TryCreate(text, UriKind.Absolute, out Uri result))
		{
			return result.IsDefaultPort;
		}
		return false;
	}

	public static BrowserExtSearchConfig ParseSearch(JsonElement body, List<string> warnings = null)
	{
		BrowserExtSearchConfig browserExtSearchConfig = new BrowserExtSearchConfig();
		if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("browser_extension_search", out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return browserExtSearchConfig;
		}
		string text = Str(value, "mode").ToLowerInvariant();
		browserExtSearchConfig.StoreSearchUrl = Str(value, "store_search_url");
		browserExtSearchConfig.ServerUrl = Str(value, "server_url");
		if (!IsSearchTemplate(browserExtSearchConfig.StoreSearchUrl, store: true))
		{
			if (browserExtSearchConfig.StoreSearchUrl.Length > 0)
			{
				warnings?.Add("browser_extension_search: bad store_search_url");
			}
			browserExtSearchConfig.StoreSearchUrl = "";
		}
		if (!IsSearchTemplate(browserExtSearchConfig.ServerUrl, store: false))
		{
			if (browserExtSearchConfig.ServerUrl.Length > 0)
			{
				warnings?.Add("browser_extension_search: bad server_url");
			}
			browserExtSearchConfig.ServerUrl = "";
		}
		if (value.TryGetProperty("min_rating_x10", out var value2) && value2.ValueKind == JsonValueKind.Number && value2.TryGetInt32(out var value3))
		{
			browserExtSearchConfig.MinRatingX10 = Math.Clamp(value3, 0, 50);
		}
		if (value.TryGetProperty("min_users", out var value4) && value4.ValueKind == JsonValueKind.Number && value4.TryGetInt64(out var value5))
		{
			browserExtSearchConfig.MinUsers = Math.Max(0L, value5);
		}
		if (value.TryGetProperty("block_ids", out var value6) && value6.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value6.EnumerateArray())
			{
				if (browserExtSearchConfig.BlockIds.Count < 10000 && item.ValueKind == JsonValueKind.String && IsExtensionId(item.GetString()))
				{
					browserExtSearchConfig.BlockIds.Add(item.GetString());
				}
			}
		}
		if (value.TryGetProperty("block_words", out var value7) && value7.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item2 in value7.EnumerateArray())
			{
				if (browserExtSearchConfig.BlockWords.Count < 1000 && item2.ValueKind == JsonValueKind.String)
				{
					string text2 = Cap((item2.GetString() ?? "").Trim(), 60).ToLowerInvariant();
					if (text2.Length > 0 && !browserExtSearchConfig.BlockWords.Contains(text2))
					{
						browserExtSearchConfig.BlockWords.Add(text2);
					}
				}
			}
		}
		BrowserExtSearchConfig browserExtSearchConfig2 = browserExtSearchConfig;
		string text3 = text;
		ExtSearchMode mode;
		if (!(text3 == "client"))
		{
			if (!(text3 == "server"))
			{
				goto IL_02c4;
			}
		}
		else if (browserExtSearchConfig.StoreSearchUrl.Length > 0)
		{
			mode = ExtSearchMode.Client;
			goto IL_02c7;
		}
		if (browserExtSearchConfig.ServerUrl.Length <= 0)
		{
			goto IL_02c4;
		}
		mode = ExtSearchMode.Server;
		goto IL_02c7;
		IL_02c7:
		browserExtSearchConfig2.Mode = mode;
		return browserExtSearchConfig;
		IL_02c4:
		mode = ExtSearchMode.Off;
		goto IL_02c7;
	}

	private static BrowserExtension ParseOne(JsonElement e, out string why)
	{
		why = "";
		if (e.ValueKind != JsonValueKind.Object)
		{
			why = "item is not an object";
			return null;
		}
		foreach (JsonProperty item in e.EnumerateObject())
		{
			if (SoftwareCatalogParser.IsForbiddenName(item.Name))
			{
				why = "forbidden field '" + item.Name + "'";
				return null;
			}
		}
		BrowserExtension browserExtension = new BrowserExtension
		{
			Id = Str(e, "id"),
			Name = Cap(Str(e, "name"), 120),
			NameEn = Cap(Str(e, "name_en"), 120),
			Publisher = Cap(Str(e, "publisher"), 120),
			Group = Str(e, "group"),
			DescriptionVi = Cap(Str(e, "description_vi"), 600),
			DescriptionEn = Cap(Str(e, "description_en"), 600),
			NewPcDefault = (e.TryGetProperty("newpc_default", out var value) && value.ValueKind == JsonValueKind.True),
			IconUrl = Str(e, "icon_url")
		};
		if (!SlugRe.IsMatch(browserExtension.Id))
		{
			why = "bad id";
			return null;
		}
		if (browserExtension.Name.Length == 0)
		{
			why = browserExtension.Id + ": missing name";
			return null;
		}
		if (!SlugRe.IsMatch(browserExtension.Group))
		{
			browserExtension.Group = "";
		}
		if (!SoftwareCatalogParser.IsCatalogIconUrl(browserExtension.IconUrl))
		{
			browserExtension.IconUrl = "";
		}
		if (browserExtension.DescriptionVi.Length == 0)
		{
			browserExtension.DescriptionVi = browserExtension.DescriptionEn;
		}
		if (browserExtension.DescriptionEn.Length == 0)
		{
			browserExtension.DescriptionEn = browserExtension.DescriptionVi;
		}
		(browserExtension.ChromeId, browserExtension.ChromeUpdateUrl, browserExtension.ChromeStoreUrl) = Side(e, BrowserKind.Chrome, "chrome");
		(browserExtension.EdgeId, browserExtension.EdgeUpdateUrl, browserExtension.EdgeStoreUrl) = Side(e, BrowserKind.Edge, "edge");
		(browserExtension.ZipUrl, browserExtension.ZipSha256, browserExtension.ZipSize, browserExtension.ZipVersion) = Zip(e, browserExtension.Id);
		if (browserExtension.ChromeId.Length == 0 && browserExtension.EdgeId.Length == 0 && !browserExtension.HasZip)
		{
			why = browserExtension.Id + ": no valid chrome_id / edge_id / zip";
			return null;
		}
		return browserExtension;
	}

	private static (string Id, string Update, string Store) Side(JsonElement e, BrowserKind b, string prefix)
	{
		string text = Str(e, prefix + "_id");
		string text2 = Str(e, prefix + "_update_url");
		string text3 = Str(e, prefix + "_store_url");
		if (!IsExtensionId(text))
		{
			return (Id: "", Update: "", Store: "");
		}
		if (text2.Length == 0)
		{
			text2 = ((b == BrowserKind.Chrome) ? "https://clients2.google.com/service/update2/crx" : "https://edge.microsoft.com/extensionwebstorebase/v1/crx");
		}
		if (!IsUpdateUrl(b, text2))
		{
			return (Id: "", Update: "", Store: "");
		}
		if (!IsStoreUrl(b, text3))
		{
			text3 = "";
		}
		return (Id: text, Update: text2, Store: text3);
	}

	private static (string Url, string Sha, long Size, string Ver) Zip(JsonElement e, string slug)
	{
		string text = Str(e, "zip_url");
		string text2 = Str(e, "zip_sha256").ToLowerInvariant();
		string text3 = Str(e, "zip_version");
		long num = ((e.TryGetProperty("zip_size", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var value2)) ? value2 : 0);
		if (text.Length == 0 || !HostIn(text, ZipHosts) || !Uri.TryCreate(text, UriKind.Absolute, out Uri result))
		{
			return (Url: "", Sha: "", Size: 0L, Ver: "");
		}
		if (!Regex.IsMatch(result.AbsolutePath, "^/ext-" + Regex.Escape(slug) + "/[0-9][0-9.]{0,30}/" + Regex.Escape(slug) + "\\.zip\\z", RegexOptions.CultureInvariant) || result.Query.Length > 0)
		{
			return (Url: "", Sha: "", Size: 0L, Ver: "");
		}
		if (!Regex.IsMatch(text2, "^[0-9a-f]{64}\\z") || num <= 0 || num > 104857600 || !Regex.IsMatch(text3, "^\\d{1,9}(\\.\\d{1,9}){0,3}\\z"))
		{
			return (Url: "", Sha: "", Size: 0L, Ver: "");
		}
		return (Url: text, Sha: text2, Size: num, Ver: text3);
	}

	private static string Str(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return (value.GetString() ?? "").Trim();
	}

	private static string Cap(string s, int max)
	{
		s = new string((s ?? "").Where((char c) => !char.IsControl(c)).ToArray());
		if (s.Length <= max)
		{
			return s;
		}
		return s.Substring(0, max).TrimEnd();
	}
}
