using System;
using System.Collections.Generic;
using System.Linq;
using SysInfoWpf.Services.AiSearch;

namespace SysInfoWpf.Services.BrowserExt;

public static class ExtIntentLogic
{
	private static readonly (string[] Vi, string[] En)[] Intents = new (string[], string[])[23]
	{
		(new string[8] { "chan quang cao", "an quang cao", "diet quang cao", "loc quang cao", "tat quang cao", "bo quang cao", "quang cao", "chan ads" }, new string[4] { "ad blocker", "block ads", "adblock", "ads" }),
		(new string[8] { "dich trang", "dich web", "dich van ban", "dich tieng anh", "dich tu", "dich cau", "phien dich", "dich thuat" }, new string[3] { "translate", "translation", "translator" }),
		(new string[5] { "tai video", "luu video", "tai clip", "tai phim", "download video" }, new string[3] { "video downloader", "download videos", "download video" }),
		(new string[3] { "tai nhac", "tai mp3", "tai am thanh" }, new string[1] { "music downloader" }),
		(new string[5] { "che do toi", "nen toi", "giao dien toi", "mau toi", "che do dem" }, new string[2] { "dark mode", "dark theme" }),
		(new string[4] { "quan ly mat khau", "luu mat khau", "nho mat khau", "mat khau" }, new string[2] { "password manager", "passwords" }),
		(new string[4] { "chup man hinh", "chup anh man hinh", "chup trang web", "chup anh trang" }, new string[2] { "screenshot", "screen capture" }),
		(new string[2] { "quay man hinh", "quay video man hinh" }, new string[1] { "screen recorder" }),
		(new string[3] { "kiem tra chinh ta", "chinh ta", "ngu phap" }, new string[3] { "grammar checker", "grammar", "spell checker" }),
		(new string[4] { "doi ip", "an ip", "fake ip", "vuot chan" }, new string[1] { "vpn" }),
		(new string[4] { "chan theo doi", "chong theo doi", "bao ve rieng tu", "rieng tu" }, new string[3] { "privacy tracker blocker", "tracker blocker", "privacy" }),
		(new string[6] { "tiet kiem ram", "giam ram", "quan ly tab", "ngu tab", "treo tab", "nhieu tab" }, new string[1] { "tab manager" }),
		(new string[3] { "go tieng viet", "bo go tieng viet", "bo go" }, new string[1] { "vietnamese keyboard" }),
		(new string[3] { "tang toc video", "toc do video", "tua nhanh video" }, new string[1] { "video speed controller" }),
		(new string[1] { "ghi chu" }, new string[1] { "notes" }),
		(new string[2] { "tu dien", "tra tu" }, new string[1] { "dictionary" }),
		(new string[3] { "doc pdf", "sua pdf", "chuyen pdf" }, new string[1] { "pdf" }),
		(new string[4] { "ma giam gia", "san sale", "so sanh gia", "san ma" }, new string[1] { "coupon" }),
		(new string[3] { "chan trang web", "chan web", "tap trung lam viec" }, new string[3] { "website blocker", "block websites", "block sites" }),
		(new string[3] { "lay mau", "bang mau", "chon mau" }, new string[1] { "color picker" }),
		(new string[4] { "doc van ban", "doc trang", "doc thanh tieng", "doc to" }, new string[1] { "text to speech" }),
		(new string[3] { "tai anh", "luu anh", "tai hinh" }, new string[1] { "image downloader" }),
		(new string[2] { "luu trang", "doc sau" }, new string[1] { "read later" })
	};

	private static readonly (string Phrase, string[] En)[] Flat = (from x in Intents.SelectMany(((string[] Vi, string[] En) i) => i.Vi.Select((string v) => (v: v, En: i.En)))
		orderby x.v.Length descending
		select x).ToArray();

	public static IReadOnlyList<string> EnglishTerms(string q)
	{
		string text = BrowserExtLogic.Fold(q ?? "");
		string text2 = " " + string.Join(" ", text.Split(' ', StringSplitOptions.RemoveEmptyEntries)) + " ";
		if (text2.Trim().Length < 2)
		{
			return Array.Empty<string>();
		}
		(string, string[])[] flat = Flat;
		for (int i = 0; i < flat.Length; i++)
		{
			var (text3, array) = flat[i];
			if (text2.Contains(" " + text3 + " ", StringComparison.Ordinal))
			{
				if (!string.Equals(text2.Trim(), array[0], StringComparison.Ordinal))
				{
					return array;
				}
				return Array.Empty<string>();
			}
		}
		return Array.Empty<string>();
	}

	public static bool TermHit(string text, string term)
	{
		string text2 = string.Join(" ", BrowserExtLogic.Fold(term).Split(' ', StringSplitOptions.RemoveEmptyEntries));
		if (text2.Length == 0)
		{
			return false;
		}
		return (" " + string.Join(" ", BrowserExtLogic.Fold(text).Split(' ', StringSplitOptions.RemoveEmptyEntries)) + " ").Contains(" " + text2 + " ", StringComparison.Ordinal);
	}

	public static bool IntentHit(string text, string q)
	{
		return EnglishTerms(q).Any((string t) => TermHit(text, t));
	}

	public static string EnglishQuery(string q)
	{
		IReadOnlyList<string> readOnlyList = EnglishTerms(q);
		if (readOnlyList == null || readOnlyList.Count <= 0)
		{
			return null;
		}
		return readOnlyList[0];
	}

	public static List<string> StoreQueries(string q)
	{
		List<string> list = new List<string>();
		string text = ExtWebSearchLogic.NormalizeQuery(q);
		if (text == null)
		{
			return list;
		}
		string text2 = EnglishQuery(text);
		if (text2 != null)
		{
			string text3 = ExtWebSearchLogic.NormalizeQuery(text2);
			if (text3 != null)
			{
				list.Add(text3);
			}
		}
		if (!list.Contains(text, StringComparer.OrdinalIgnoreCase))
		{
			list.Add(text);
		}
		return list;
	}

	public static List<ExtWebItem> Merge(IEnumerable<IEnumerable<ExtWebItem>> lists, int max = 100)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		List<ExtWebItem> list = new List<ExtWebItem>();
		foreach (IEnumerable<ExtWebItem> item in lists ?? Enumerable.Empty<IEnumerable<ExtWebItem>>())
		{
			foreach (ExtWebItem item2 in item ?? Enumerable.Empty<ExtWebItem>())
			{
				if (item2 != null && !string.IsNullOrEmpty(item2.Id) && hashSet.Add(item2.Id))
				{
					list.Add(item2);
					if (list.Count >= max)
					{
						return list;
					}
				}
			}
		}
		return list;
	}

	private static string NameText(BrowserExtension e)
	{
		if (e.NameEn.Length <= 0 || !(e.NameEn != e.Name))
		{
			return e.Name;
		}
		return e.Name + " · " + e.NameEn;
	}

	public static double Score(BrowserExtension e, string q, float cos = float.NaN, string groupText = "")
	{
		if (e == null || string.IsNullOrWhiteSpace(q))
		{
			return 0.0;
		}
		string description = e.DescriptionVi + " · " + e.DescriptionEn + " · " + e.Publisher + " · " + groupText;
		double num = FeatureRank.ExternalScore(q, NameText(e), description, cos, "hub.browserext");
		foreach (string item in EnglishTerms(q))
		{
			num = Math.Max(num, FeatureRank.ExternalScore(item, NameText(e), description, cos, "hub.browserext"));
		}
		return num;
	}

	public static bool Accept(BrowserExtension e, string q, float cos = float.NaN, string groupText = "")
	{
		return FeatureRank.ExternalAccept(Score(e, q, cos, groupText));
	}

	public static List<BrowserExtension> RankApproved(IEnumerable<BrowserExtension> catalog, string q, IReadOnlyDictionary<string, float> cos = null, Func<BrowserExtension, string> groupText = null, int max = 30)
	{
		if (catalog == null || string.IsNullOrWhiteSpace(q))
		{
			return new List<BrowserExtension>();
		}
		return (from x in (from x in catalog.Where((BrowserExtension e) => e != null).Select((BrowserExtension e, int i) => (e: e, i: i, s: Score(e, q, (cos != null && cos.TryGetValue(e.Id, out var value)) ? value : float.NaN, groupText?.Invoke(e) ?? "")))
				where FeatureRank.ExternalAccept(x.s)
				orderby x.s descending, x.i
				select x).Take(Math.Max(0, max))
			select x.e).ToList();
	}
}
