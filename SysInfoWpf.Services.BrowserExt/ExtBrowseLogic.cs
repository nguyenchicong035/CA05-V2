using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.BrowserExt;

public static class ExtBrowseLogic
{
	public const string StoreHost = "chromewebstore.google.com";

	public const string CategoryBase = "https://chromewebstore.google.com/category/extensions";

	public const int MaxShown = 400;

	public const string Featured = "";

	public static readonly IReadOnlyList<ExtStoreCategory> Categories = new ExtStoreCategory[19]
	{
		new ExtStoreCategory("", "Nổi bật", "Featured"),
		new ExtStoreCategory("productivity/tools", "Công cụ", "Tools"),
		new ExtStoreCategory("productivity/workflow", "Quy trình và lập kế hoạch", "Workflow & Planning"),
		new ExtStoreCategory("productivity/communication", "Giao tiếp", "Communication"),
		new ExtStoreCategory("productivity/education", "Giáo dục", "Education"),
		new ExtStoreCategory("productivity/developer", "Công cụ cho nhà phát triển", "Developer Tools"),
		new ExtStoreCategory("lifestyle/shopping", "Mua sắm", "Shopping"),
		new ExtStoreCategory("lifestyle/social", "Mạng xã hội", "Social"),
		new ExtStoreCategory("lifestyle/entertainment", "Giải trí", "Entertainment"),
		new ExtStoreCategory("lifestyle/news", "Tin tức và thời tiết", "News & Weather"),
		new ExtStoreCategory("lifestyle/games", "Trò chơi", "Games"),
		new ExtStoreCategory("lifestyle/art", "Nghệ thuật và thiết kế", "Art & Design"),
		new ExtStoreCategory("lifestyle/well_being", "Sức khỏe", "Well-being"),
		new ExtStoreCategory("lifestyle/travel", "Du lịch", "Travel"),
		new ExtStoreCategory("lifestyle/household", "Gia đình", "Household"),
		new ExtStoreCategory("lifestyle/fun", "Vui nhộn", "Fun"),
		new ExtStoreCategory("make_chrome_yours/accessibility", "Hỗ trợ tiếp cận", "Accessibility"),
		new ExtStoreCategory("make_chrome_yours/functionality", "Chức năng và giao diện", "Functionality & UI"),
		new ExtStoreCategory("make_chrome_yours/privacy", "Quyền riêng tư và bảo mật", "Privacy & Security")
	};

	public static readonly IReadOnlyList<string> Views = new string[6] { "", "sortBy=highestRated", "filterBy=establishedPublishers", "filterBy=featured", "filterBy=establishedPublishers&sortBy=highestRated", "filterBy=featured&sortBy=highestRated" };

	private static readonly Regex SlugRx = new Regex("^[a-z_]{2,40}/[a-z_]{2,40}$", RegexOptions.CultureInvariant);

	public static bool IsSlug(string slug)
	{
		if (!(slug == ""))
		{
			if (slug != null)
			{
				return SlugRx.IsMatch(slug);
			}
			return false;
		}
		return true;
	}

	public static ExtStoreCategory Find(string slug)
	{
		return Categories.FirstOrDefault((ExtStoreCategory c) => c.Slug == slug);
	}

	public static int ViewCount(string slug)
	{
		if (!(slug == ""))
		{
			return Views.Count;
		}
		return 1;
	}

	public static string CategoryUrl(string slug, int view, bool english)
	{
		if (!IsSlug(slug) || view < 0 || view >= ViewCount(slug))
		{
			return "";
		}
		string text = "https://chromewebstore.google.com/category/extensions" + ((slug.Length > 0) ? ("/" + slug) : "") + "?hl=" + (english ? "en" : "vi");
		if (Views[view].Length > 0)
		{
			text = text + "&" + Views[view];
		}
		if (!IsStoreUrl(text))
		{
			return "";
		}
		return text;
	}

	public static bool IsStoreUrl(string url)
	{
		if (url != null && url.Length <= 300 && Uri.TryCreate(url, UriKind.Absolute, out Uri result) && result.Scheme == Uri.UriSchemeHttps && string.Equals(result.Host, "chromewebstore.google.com", StringComparison.OrdinalIgnoreCase) && result.IsDefaultPort)
		{
			return string.IsNullOrEmpty(result.UserInfo);
		}
		return false;
	}

	public static bool Available(BrowserExtSearchConfig cfg)
	{
		if (cfg != null)
		{
			return cfg.Mode == ExtSearchMode.Client;
		}
		return false;
	}

	public static string CacheKey(string slug, int view)
	{
		return "\u0001cat:" + slug + "#" + view;
	}

	public static int Merge(List<ExtWebItem> into, IEnumerable<ExtWebItem> page)
	{
		if (into == null)
		{
			return 0;
		}
		HashSet<string> hashSet = new HashSet<string>(into.Select((ExtWebItem x) => x.Id), StringComparer.Ordinal);
		int num = 0;
		foreach (ExtWebItem item in page ?? Enumerable.Empty<ExtWebItem>())
		{
			if (into.Count >= 400)
			{
				break;
			}
			if (item != null && BrowserExtensionParser.IsExtensionId(item.Id) && hashSet.Add(item.Id))
			{
				into.Add(item);
				num++;
			}
		}
		return num;
	}

	public static string Intro(int curated, bool english)
	{
		if (english)
		{
			return $"CA05's reviewed catalog has {curated} extensions. The Chrome Web Store has tens of thousands — browse by category or type to search.";
		}
		return $"Danh mục CA05 đã duyệt có {curated} tiện ích. Chrome Web Store có hàng chục nghìn tiện ích — duyệt theo danh mục hoặc gõ để tìm.";
	}

	public static string CountLine(int shown, string categoryName, bool english)
	{
		if (!english)
		{
			return $"Đang hiện {shown} tiện ích · {categoryName}";
		}
		if (shown != 1)
		{
			return $"Showing {shown} extensions · {categoryName}";
		}
		return "Showing 1 extension · " + categoryName;
	}
}
