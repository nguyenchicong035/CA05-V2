using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.AiSearch;

public static class SemanticSources
{
	public const string Catalog = "hub.catalog";

	public const string AppFeatures = "app.features";

	public const string Tweaks = "app.tweaks";

	public const string Symptoms = "app.symptoms";

	public const string NewPc = "app.newpc";

	public const string Installed = "pc.installed";

	public const string BrowserExt = "hub.browserext";

	public static SemanticItem CatalogItem(string key, string nameVi, string nameEn, string descVi, string descEn, string publisher, string catVi, string catEn, IEnumerable<string> tags)
	{
		string text = Join(tags, 12);
		return new SemanticItem(key, SemanticRank.Text(nameVi, descVi, catVi, publisher, text), SemanticRank.Text(nameEn, descEn, catEn, publisher, text));
	}

	public static SemanticItem FeatureItem(string key, string titleVi, string titleEn, string descVi, string descEn, IEnumerable<string> keywords = null)
	{
		return new SemanticItem(key, SemanticRank.Text(titleVi, descVi, Join(keywords, 24)), SemanticRank.Text(titleEn, descEn));
	}

	private static string Join(IEnumerable<string> parts, int max)
	{
		return string.Join(", ", (parts ?? Enumerable.Empty<string>()).Where((string t) => !string.IsNullOrWhiteSpace(t)).Take(max));
	}

	public static string ToolKey(string pageTag, string subTab, string title)
	{
		return "tool:" + pageTag + "|" + subTab + "|" + title;
	}

	public static string PageKey(string pageKey)
	{
		return "page:" + pageKey;
	}
}
