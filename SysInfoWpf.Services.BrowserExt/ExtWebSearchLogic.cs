using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace SysInfoWpf.Services.BrowserExt;

public static class ExtWebSearchLogic
{
	public const string Endpoint = "https://hoangngocquanganh.com/qa98/api/v1/software/ext_search.php";

	public const string IconPrefix = "https://lh3.googleusercontent.com/";

	public const int MinQuery = 2;

	public const int MaxQuery = 60;

	public const int MaxItems = 30;

	public const int MaxRaw = 100;

	public const int MaxName = 120;

	public const int MaxDesc = 300;

	public const int MaxPermissions = 60;

	public const long MaxResponseBytes = 1048576L;

	private const string InitMarker = "AF_initDataCallback(";

	public const long MaxHtmlBytes = 6291456L;

	public static string NormalizeQuery(string q)
	{
		if (q == null)
		{
			return null;
		}
		StringBuilder stringBuilder = new StringBuilder(q.Length);
		bool flag = false;
		foreach (char c in q)
		{
			if (char.IsWhiteSpace(c) || char.IsControl(c))
			{
				flag = stringBuilder.Length > 0;
				continue;
			}
			if (flag)
			{
				stringBuilder.Append(' ');
				flag = false;
			}
			stringBuilder.Append(c);
		}
		string text = stringBuilder.ToString();
		if (text.Length < 2 || text.Length > 60)
		{
			return null;
		}
		return text;
	}

	public static string Expand(string template, string normalizedQuery, bool english)
	{
		return (template ?? "").Replace("{q}", Uri.EscapeDataString(normalizedQuery ?? ""), StringComparison.Ordinal).Replace("{hl}", english ? "en" : "vi", StringComparison.Ordinal);
	}

	public static List<(string Url, bool Store)> Sources(BrowserExtSearchConfig cfg, string normalizedQuery, bool english)
	{
		List<(string, bool)> list = new List<(string, bool)>();
		if (cfg == null || normalizedQuery == null || cfg.Mode == ExtSearchMode.Off)
		{
			return list;
		}
		if (cfg.Mode == ExtSearchMode.Client && BrowserExtensionParser.IsSearchTemplate(cfg.StoreSearchUrl, store: true))
		{
			list.Add((Expand(cfg.StoreSearchUrl, normalizedQuery, english), true));
		}
		if (BrowserExtensionParser.IsSearchTemplate(cfg.ServerUrl, store: false))
		{
			list.Add((Expand(cfg.ServerUrl, normalizedQuery, english), false));
		}
		return list;
	}

	public static ExtWebError ErrorOf(int status)
	{
		if (status < 300)
		{
			if (status >= 200)
			{
				return ExtWebError.None;
			}
		}
		else
		{
			if (status >= 500)
			{
				return ExtWebError.Busy;
			}
			switch (status)
			{
			case 400:
				return ExtWebError.BadQuery;
			case 429:
				return ExtWebError.RateLimited;
			}
		}
		return ExtWebError.Network;
	}

	public static string ErrorText(ExtWebError e, bool english)
	{
		return e switch
		{
			ExtWebError.BadQuery => english ? "This search can't be used on the Chrome Web Store — try other words." : "Từ khoá này không tìm được trên Chrome Web Store — thử từ khác.", 
			ExtWebError.RateLimited => english ? "Searching too fast — wait a moment, then try again." : "Tìm quá nhanh — đợi một chút rồi thử lại.", 
			ExtWebError.Busy => english ? "The Chrome Web Store search is busy — try again later." : "Tìm trên Chrome Web Store đang bận — thử lại sau.", 
			ExtWebError.Network => english ? "Could not reach the search server — check the internet connection." : "Không kết nối được máy chủ tìm kiếm — kiểm tra mạng.", 
			_ => "", 
		};
	}

	public static bool IsStoreIcon(string url)
	{
		if (url != null && url.StartsWith("https://lh3.googleusercontent.com/", StringComparison.Ordinal) && url.Length <= 400 && url.IndexOfAny(new char[9] { '"', '\'', '<', '>', ' ', '\\', '\r', '\n', '\0' }) < 0 && Uri.TryCreate(url, UriKind.Absolute, out Uri result) && result.Host == "lh3.googleusercontent.com" && result.IsDefaultPort)
		{
			return string.IsNullOrEmpty(result.UserInfo);
		}
		return false;
	}

	public static string StoreUrl(string id)
	{
		if (!BrowserExtensionParser.IsExtensionId(id))
		{
			return "";
		}
		return "https://chromewebstore.google.com/detail/" + id;
	}

	public static List<ExtWebItem> Parse(string json, IEnumerable<string> excludeChromeIds = null, int max = 100)
	{
		List<ExtWebItem> list = new List<ExtWebItem>();
		if (string.IsNullOrWhiteSpace(json) || (long)json.Length > 1048576L)
		{
			return list;
		}
		HashSet<string> hashSet = new HashSet<string>(excludeChromeIds ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json, new JsonDocumentOptions
			{
				MaxDepth = 16
			});
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object || !rootElement.TryGetProperty("ok", out var value) || value.ValueKind != JsonValueKind.True)
			{
				return list;
			}
			if (!rootElement.TryGetProperty("items", out var value2) || value2.ValueKind != JsonValueKind.Array)
			{
				return list;
			}
			foreach (JsonElement item in value2.EnumerateArray())
			{
				if (list.Count < max)
				{
					ExtWebItem extWebItem = One(item);
					if (extWebItem != null && hashSet.Add(extWebItem.Id))
					{
						list.Add(extWebItem);
					}
					continue;
				}
				break;
			}
		}
		catch (JsonException)
		{
			list.Clear();
		}
		return list;
	}

	private static ExtWebItem One(JsonElement e)
	{
		if (e.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		string id = Str(e, "id");
		if (!BrowserExtensionParser.IsExtensionId(id))
		{
			return null;
		}
		ExtWebItem extWebItem = new ExtWebItem
		{
			Id = id,
			Name = Cap(Str(e, "name"), 120),
			Description = Cap(Str(e, "desc"), 300),
			Version = Cap(Str(e, "version"), 40),
			IconUrl = Str(e, "icon"),
			HeroUrl = Str(e, "hero"),
			Site = Str(e, "site"),
			Rating = Num(e, "rating"),
			Ratings = (long)Num(e, "ratings"),
			Users = (long)Num(e, "users"),
			Curated = (e.TryGetProperty("curated", out var value) && value.ValueKind == JsonValueKind.True)
		};
		if (extWebItem.Name.Length == 0)
		{
			return null;
		}
		if (!IsStoreIcon(extWebItem.IconUrl))
		{
			extWebItem.IconUrl = "";
		}
		if (!IsStoreIcon(extWebItem.HeroUrl) || extWebItem.HeroUrl == extWebItem.IconUrl)
		{
			extWebItem.HeroUrl = "";
		}
		if (extWebItem.Site.Length > 200 || !Uri.TryCreate(extWebItem.Site, UriKind.Absolute, out Uri result) || (result.Scheme != Uri.UriSchemeHttps && result.Scheme != Uri.UriSchemeHttp))
		{
			extWebItem.Site = "";
		}
		double rating = extWebItem.Rating;
		bool flag = ((rating < 0.0 || rating > 5.0) ? true : false);
		if (flag || double.IsNaN(extWebItem.Rating))
		{
			extWebItem.Rating = 0.0;
		}
		if (e.TryGetProperty("permissions", out var value2) && value2.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value2.EnumerateArray())
			{
				if (extWebItem.Permissions.Count >= 60)
				{
					break;
				}
				if (item.ValueKind == JsonValueKind.String)
				{
					string text = Cap((item.GetString() ?? "").Trim(), 100);
					if (text.Length > 0 && !extWebItem.Permissions.Contains(text, StringComparer.Ordinal))
					{
						extWebItem.Permissions.Add(text);
					}
				}
			}
		}
		return extWebItem;
	}

	public static List<ExtWebItem> ParseStoreHtml(string html, int max = 100)
	{
		List<ExtWebItem> list = new List<ExtWebItem>();
		if (string.IsNullOrEmpty(html) || (long)html.Length > 6291456L)
		{
			return list;
		}
		HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
		int startIndex = 0;
		int num = 0;
		while (list.Count < max && num < 40 && (startIndex = html.IndexOf("AF_initDataCallback(", startIndex, StringComparison.Ordinal)) >= 0)
		{
			num++;
			startIndex += "AF_initDataCallback(".Length;
			int num2 = html.IndexOf("</script>", startIndex, StringComparison.OrdinalIgnoreCase);
			if (num2 < 0)
			{
				num2 = html.Length;
			}
			int num3 = html.IndexOf("data:", startIndex, StringComparison.Ordinal);
			if (num3 < 0 || num3 > num2)
			{
				continue;
			}
			int num4 = html.IndexOf('[', num3);
			if (num4 < 0 || num4 > num2)
			{
				continue;
			}
			int num5 = MatchBracket(html, num4, num2);
			if (num5 < 0)
			{
				continue;
			}
			try
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(html.AsMemory(num4, num5 - num4 + 1), new JsonDocumentOptions
				{
					MaxDepth = 256
				});
				Walk(jsonDocument.RootElement, 0, list, seen, max);
			}
			catch (JsonException)
			{
			}
			startIndex = num5;
		}
		return list;
	}

	private static int MatchBracket(string s, int start, int limit)
	{
		int num = 0;
		bool flag = false;
		for (int i = start; i < limit; i++)
		{
			char c = s[i];
			if (flag)
			{
				switch (c)
				{
				case '\\':
					i++;
					break;
				case '"':
					flag = false;
					break;
				}
				continue;
			}
			switch (c)
			{
			case '"':
				flag = true;
				break;
			case '[':
			case '{':
				num++;
				break;
			case ']':
			case '}':
				if (--num == 0)
				{
					if (c != ']')
					{
						return -1;
					}
					return i;
				}
				break;
			}
		}
		return -1;
	}

	private static void Walk(JsonElement e, int depth, List<ExtWebItem> list, HashSet<string> seen, int max)
	{
		if (e.ValueKind != JsonValueKind.Array || depth > 64 || list.Count >= max)
		{
			return;
		}
		int arrayLength = e.GetArrayLength();
		if (arrayLength >= 8 && e[0].ValueKind == JsonValueKind.String && BrowserExtensionParser.IsExtensionId(e[0].GetString()))
		{
			ExtWebItem extWebItem = StoreItem(e, arrayLength);
			if (extWebItem != null && seen.Add(extWebItem.Id))
			{
				list.Add(extWebItem);
			}
			return;
		}
		foreach (JsonElement item in e.EnumerateArray())
		{
			if (list.Count >= max)
			{
				break;
			}
			if (item.ValueKind == JsonValueKind.Array)
			{
				Walk(item, depth + 1, list, seen, max);
			}
		}
	}

	private static ExtWebItem StoreItem(JsonElement a, int n)
	{
		ExtWebItem extWebItem = new ExtWebItem
		{
			Id = S(0),
			IconUrl = S(1),
			Name = Cap(S(2), 120),
			Description = Cap(S(6), 300),
			Site = S(7),
			Rating = D(3),
			Ratings = (long)D(4)
		};
		int[] array = new int[4] { 14, 13, 15, 12 };
		foreach (int num in array)
		{
			if (num < n && a[num].ValueKind == JsonValueKind.Number && a[num].TryGetInt64(out var value) && value > 1)
			{
				extWebItem.Users = value;
				break;
			}
		}
		if (extWebItem.Name.Length == 0)
		{
			return null;
		}
		if (!IsStoreIcon(extWebItem.IconUrl))
		{
			extWebItem.IconUrl = "";
		}
		extWebItem.HeroUrl = StoreHero(a, n, extWebItem.IconUrl);
		if (extWebItem.Site.Length > 200 || !Uri.TryCreate(extWebItem.Site, UriKind.Absolute, out Uri result) || (result.Scheme != Uri.UriSchemeHttps && result.Scheme != Uri.UriSchemeHttp))
		{
			extWebItem.Site = "";
		}
		if (extWebItem.Rating > 5.0)
		{
			extWebItem.Rating = 0.0;
		}
		foreach (JsonElement item in a.EnumerateArray())
		{
			if (item.ValueKind == JsonValueKind.String)
			{
				string text = item.GetString() ?? "";
				if (text.Length <= 524288 && text.Contains("manifest_version", StringComparison.Ordinal))
				{
					ReadManifest(text, extWebItem);
					break;
				}
			}
		}
		return extWebItem;
		double D(int num2)
		{
			if (num2 >= n || a[num2].ValueKind != JsonValueKind.Number || !a[num2].TryGetDouble(out var value2) || double.IsNaN(value2) || double.IsInfinity(value2))
			{
				return 0.0;
			}
			return Math.Max(0.0, Math.Min(value2, 1000000000000.0));
		}
		string S(int num2)
		{
			if (num2 >= n || a[num2].ValueKind != JsonValueKind.String)
			{
				return "";
			}
			return (a[num2].GetString() ?? "").Trim();
		}
	}

	public static string StoreHero(JsonElement a, int n, string icon)
	{
		if (a.ValueKind != JsonValueKind.Array)
		{
			return "";
		}
		if (n > 5 && Ok(a[5], out var s))
		{
			return s;
		}
		for (int i = 2; i < n && i < 40; i++)
		{
			if (i != 5 && Ok(a[i], out var s2))
			{
				return s2;
			}
		}
		for (int j = 2; j < n && j < 40; j++)
		{
			if (a[j].ValueKind != JsonValueKind.Array)
			{
				continue;
			}
			int num = 0;
			foreach (JsonElement item in a[j].EnumerateArray())
			{
				if (++num > 20)
				{
					break;
				}
				if (Ok(item, out var s3))
				{
					return s3;
				}
				if (item.ValueKind == JsonValueKind.Array && item.GetArrayLength() > 0 && Ok(item[0], out var s4))
				{
					return s4;
				}
			}
		}
		return "";
		bool Ok(JsonElement v, out string reference)
		{
			reference = ((v.ValueKind == JsonValueKind.String) ? (v.GetString() ?? "").Trim() : "");
			if (reference.Length > 0 && reference != icon)
			{
				return IsStoreIcon(reference);
			}
			return false;
		}
	}

	private static void ReadManifest(string json, ExtWebItem x)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json, new JsonDocumentOptions
			{
				CommentHandling = JsonCommentHandling.Skip,
				AllowTrailingCommas = true,
				MaxDepth = 32
			});
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object)
			{
				return;
			}
			if (x.Version.Length == 0)
			{
				x.Version = Cap(Str(rootElement, "version"), 40);
			}
			string[] array = new string[2] { "permissions", "host_permissions" };
			foreach (string propertyName in array)
			{
				if (!rootElement.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.Array)
				{
					continue;
				}
				foreach (JsonElement item in value.EnumerateArray())
				{
					if (x.Permissions.Count >= 60)
					{
						return;
					}
					if (item.ValueKind == JsonValueKind.String)
					{
						string text = Cap((item.GetString() ?? "").Trim(), 100);
						if (text.Length > 0 && !x.Permissions.Contains(text, StringComparer.Ordinal))
						{
							x.Permissions.Add(text);
						}
					}
				}
			}
		}
		catch (JsonException)
		{
		}
	}

	public static List<ExtWebItem> Filter(IEnumerable<ExtWebItem> items, BrowserExtSearchConfig cfg, IEnumerable<string> catalogChromeIds, int max = 30)
	{
		int belowThreshold;
		return Filter(items, cfg, catalogChromeIds, out belowThreshold, max);
	}

	public static List<ExtWebItem> Filter(IEnumerable<ExtWebItem> items, BrowserExtSearchConfig cfg, IEnumerable<string> catalogChromeIds, out int belowThreshold, int max = 30)
	{
		belowThreshold = 0;
		if (cfg == null)
		{
			cfg = BrowserExtSearchConfig.Off;
		}
		HashSet<string> hashSet = new HashSet<string>(catalogChromeIds ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.Ordinal);
		List<ExtWebItem> list = new List<ExtWebItem>();
		foreach (ExtWebItem item in items ?? Enumerable.Empty<ExtWebItem>())
		{
			if (list.Count >= max)
			{
				break;
			}
			if (item == null || !BrowserExtensionParser.IsExtensionId(item.Id) || !hashSet2.Add(item.Id) || cfg.BlockIds.Contains(item.Id))
			{
				continue;
			}
			string text = (item.Name + " " + item.Description).ToLowerInvariant();
			if (!cfg.BlockWords.Any((string w) => text.Contains(w, StringComparison.Ordinal)))
			{
				bool flag = hashSet.Contains(item.Id);
				if (!flag && (item.Rating * 10.0 + 1E-09 < (double)cfg.MinRatingX10 || item.Users < cfg.MinUsers))
				{
					belowThreshold++;
					continue;
				}
				item.Curated = flag;
				list.Add(item);
			}
		}
		return list;
	}

	public static int ParseTotal(string json)
	{
		if (string.IsNullOrWhiteSpace(json) || (long)json.Length > 1048576L)
		{
			return 0;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json, new JsonDocumentOptions
			{
				MaxDepth = 16
			});
			JsonElement rootElement = jsonDocument.RootElement;
			JsonElement value;
			int value2;
			return (rootElement.ValueKind == JsonValueKind.Object && rootElement.TryGetProperty("total", out value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out value2)) ? Math.Clamp(value2, 0, 100000) : 0;
		}
		catch (JsonException)
		{
			return 0;
		}
	}

	public static int HiddenCount(int filterBelow, int serverTotal, int serverItems)
	{
		if (serverItems != 0 || serverTotal <= 0)
		{
			return Math.Max(0, filterBelow);
		}
		return Math.Max(filterBelow, serverTotal);
	}

	public static string ThresholdText(int hidden, BrowserExtSearchConfig cfg, bool english)
	{
		if (cfg == null)
		{
			cfg = BrowserExtSearchConfig.Off;
		}
		CultureInfo cultureInfo = CultureInfo.GetCultureInfo(english ? "en-US" : "vi-VN");
		string value = ((double)cfg.MinRatingX10 / 10.0).ToString("0.#", cultureInfo);
		string value2 = cfg.MinUsers.ToString("N0", cultureInfo);
		if (english)
		{
			return $"{hidden} results hidden below the safety threshold (≥ {value}★, ≥ {value2} users)";
		}
		return $"Ẩn {hidden} kết quả dưới ngưỡng an toàn (≥ {value}★, ≥ {value2} người dùng)";
	}

	private static string Str(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return (value.GetString() ?? "").Trim();
	}

	private static double Num(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var value2) || double.IsNaN(value2) || double.IsInfinity(value2))
		{
			return 0.0;
		}
		return Math.Max(0.0, Math.Min(value2, 1000000000000.0));
	}

	private static string Cap(string s, int max)
	{
		s = new string((s ?? "").Where((char ch) => !char.IsControl(ch)).ToArray()).Trim();
		if (s.Length <= max)
		{
			return s;
		}
		int num = max;
		if (char.IsHighSurrogate(s[num - 1]))
		{
			num--;
		}
		return s.Substring(0, num).TrimEnd() + "…";
	}

	public static string Stats(double rating, long users, bool english)
	{
		CultureInfo cultureInfo = (english ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo("vi-VN"));
		List<string> list = new List<string>();
		if (rating > 0.0)
		{
			list.Add("★ " + Math.Round(rating, 1).ToString("0.0", cultureInfo));
		}
		if (users > 0)
		{
			list.Add(Users(users, english, cultureInfo));
		}
		return string.Join(" · ", list);
	}

	private static string Users(long n, bool english, CultureInfo ci)
	{
		if (n >= 1000000000)
		{
			string text = Short((double)n / 1000000000.0);
			if (!english)
			{
				return text + " tỷ người dùng";
			}
			return text + "B users";
		}
		if (n >= 1000000)
		{
			string text2 = Short((double)n / 1000000.0);
			if (!english)
			{
				return text2 + " triệu người dùng";
			}
			return text2 + "M users";
		}
		if (n >= 1000)
		{
			string text3 = Short((double)n / 1000.0);
			if (!english)
			{
				return text3 + " nghìn người dùng";
			}
			return text3 + "K users";
		}
		if (!english)
		{
			return $"{n} người dùng";
		}
		if (n != 1)
		{
			return $"{n} users";
		}
		return "1 user";
		string Short(double v)
		{
			return ((v >= 100.0) ? Math.Round(v) : Math.Round(v, 1)).ToString("0.#", ci);
		}
	}

	private static string RiskyText(string perm, bool english)
	{
		return perm switch
		{
			"tabs" => english ? "See your open tabs and the addresses of pages you visit" : "Xem các thẻ đang mở và địa chỉ trang bạn xem", 
			"history" => english ? "Read and change your browsing history" : "Đọc và thay đổi lịch sử duyệt web", 
			"cookies" => english ? "Read and change cookies (may include sign-in sessions)" : "Đọc và thay đổi cookie (có thể gồm phiên đăng nhập)", 
			"webRequest" => english ? "Observe the browser's network traffic" : "Theo dõi lưu lượng mạng của trình duyệt", 
			"webRequestBlocking" => english ? "Block or modify the browser's network traffic" : "Chặn hoặc sửa lưu lượng mạng của trình duyệt", 
			"declarativeNetRequest" => english ? "Block or redirect network requests" : "Chặn hoặc chuyển hướng yêu cầu mạng", 
			"declarativeNetRequestWithHostAccess" => english ? "Block or redirect network requests" : "Chặn hoặc chuyển hướng yêu cầu mạng", 
			"downloads" => english ? "Manage your downloads" : "Quản lý tệp tải xuống", 
			"clipboardRead" => english ? "Read data you copy to the clipboard" : "Đọc dữ liệu bạn sao chép (bộ nhớ tạm)", 
			"nativeMessaging" => english ? "Communicate with programs installed on this PC" : "Trao đổi dữ liệu với chương trình cài trên máy", 
			"management" => english ? "Manage your other extensions (turn on, turn off, remove)" : "Quản lý tiện ích khác (bật, tắt, gỡ)", 
			"proxy" => english ? "Change proxy settings — can route all web traffic" : "Đổi proxy — có thể chuyển hướng mọi lưu lượng web", 
			"debugger" => english ? "Debugger access: read and control all page content" : "Quyền gỡ lỗi: đọc và điều khiển mọi nội dung trang", 
			"scripting" => english ? "Inject code into web pages" : "Chèn mã vào trang web", 
			"bookmarks" => english ? "Read and change your bookmarks" : "Đọc và thay đổi dấu trang", 
			"geolocation" => english ? "Know your location" : "Biết vị trí của bạn", 
			"privacy" => english ? "Change privacy settings" : "Đổi cài đặt quyền riêng tư", 
			"contentSettings" => english ? "Change site settings (camera, microphone, cookies…)" : "Đổi cài đặt trang web (camera, micro, cookie…)", 
			"desktopCapture" => english ? "Capture your screen" : "Ghi lại màn hình", 
			"tabCapture" => english ? "Capture tab content" : "Ghi lại nội dung thẻ", 
			"webNavigation" => english ? "Track the pages you visit" : "Theo dõi các trang bạn truy cập", 
			"topSites" => english ? "See your most visited sites" : "Xem các trang hay truy cập", 
			"browsingData" => english ? "Delete browsing data" : "Xoá dữ liệu duyệt web", 
			"history.read" => english ? "Read your browsing history" : "Đọc lịch sử duyệt web", 
			_ => null, 
		};
	}

	public static bool IsAllSitesPattern(string p)
	{
		if (p == "<all_urls>")
		{
			return true;
		}
		int num = p.IndexOf("://", StringComparison.Ordinal);
		if (num <= 0)
		{
			return false;
		}
		string text = p.Substring(0, num);
		string text2 = p.Substring(num + 3);
		bool flag;
		switch (text)
		{
		case "*":
		case "http":
		case "https":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			return false;
		}
		int num2 = text2.IndexOf('/');
		return ((num2 < 0) ? text2 : text2.Substring(0, num2)) == "*";
	}

	private static bool IsHostPattern(string p)
	{
		return p.Contains("://", StringComparison.Ordinal);
	}

	public static (string Text, bool Risky) Permission(string perm, bool english)
	{
		perm = (perm ?? "").Trim();
		if (IsAllSitesPattern(perm))
		{
			return (Text: english ? "Read and change all your data on all websites" : "Đọc và thay đổi mọi dữ liệu trên mọi trang web", Risky: true);
		}
		if (IsHostPattern(perm))
		{
			int startIndex = perm.IndexOf("://", StringComparison.Ordinal) + 3;
			string text = perm.Substring(startIndex);
			int num = text.IndexOf('/');
			string text2 = ((num < 0) ? text : text.Substring(0, num)).Replace("*.", "");
			return (Text: english ? ("Read and change your data on " + text2) : ("Đọc và thay đổi dữ liệu trên " + text2), Risky: true);
		}
		string text3 = RiskyText(perm, english);
		if (text3 == null)
		{
			return (Text: perm, Risky: false);
		}
		return (Text: text3, Risky: true);
	}

	public static string ConfirmMessage(ExtWebItem it, bool english)
	{
		return ConfirmMessage(it, english, "Chrome");
	}

	public static string ConfirmMessage(ExtWebItem it, bool english, string browsers)
	{
		browsers = (string.IsNullOrEmpty(browsers) ? "Chrome" : browsers);
		List<string> list = new List<string>();
		List<string> list2 = new List<string>();
		foreach (string item2 in it?.Permissions ?? new List<string>())
		{
			(string Text, bool Risky) tuple = Permission(item2, english);
			string item = tuple.Text;
			List<string> list3 = (tuple.Risky ? list : list2);
			if (!list3.Contains(item))
			{
				list3.Add(item);
			}
		}
		string text = it?.Name ?? "";
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append(english ? (text + " has not been reviewed by CA05. It comes straight from the Chrome Web Store.") : (text + " chưa qua CA05 duyệt. Tiện ích lấy thẳng từ Chrome Web Store."));
		stringBuilder.Append("\n\n");
		if (list.Count == 0 && list2.Count == 0)
		{
			stringBuilder.Append(english ? "It asks for no special permissions." : "Tiện ích không xin quyền đặc biệt nào.");
		}
		else
		{
			stringBuilder.Append(english ? "It asks to:" : "Tiện ích xin các quyền:");
			foreach (string item3 in list)
			{
				stringBuilder.Append("\n• ").Append(item3);
			}
			if (list2.Count > 0)
			{
				stringBuilder.Append("\n").Append(english ? "Other permissions: " : "Quyền khác: ").Append(string.Join(", ", list2));
			}
		}
		stringBuilder.Append("\n\n").Append(english ? ("Only install it if you trust the developer. Install to " + browsers + "?") : ("Chỉ cài nếu bạn tin nhà phát triển. Cài vào " + browsers + "?"));
		return stringBuilder.ToString();
	}

	public static BrowserExtension ToExtension(ExtWebItem it)
	{
		if (it == null || !BrowserExtensionParser.IsExtensionId(it.Id))
		{
			return null;
		}
		return new BrowserExtension
		{
			Id = "cws-" + it.Id,
			Name = it.Name,
			NameEn = it.Name,
			ChromeId = it.Id,
			ChromeUpdateUrl = "https://clients2.google.com/service/update2/crx",
			ChromeStoreUrl = StoreUrl(it.Id),
			EdgeId = it.Id,
			EdgeUpdateUrl = "https://clients2.google.com/service/update2/crx",
			EdgeStoreUrl = StoreUrl(it.Id)
		};
	}
}
