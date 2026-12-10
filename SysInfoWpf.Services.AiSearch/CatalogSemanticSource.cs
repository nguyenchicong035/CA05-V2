using System.Collections.Generic;
using System.Linq;
using SysInfoWpf.Services.SoftwareCenter;

namespace SysInfoWpf.Services.AiSearch;

public static class CatalogSemanticSource
{
	public static List<SemanticItem> Items(SoftwareCatalog cat)
	{
		if (cat == null)
		{
			return new List<SemanticItem>();
		}
		Dictionary<string, SoftwareCategory> cats = (from c in cat.Categories
			group c by c.Slug).ToDictionary((IGrouping<string, SoftwareCategory> g) => g.Key, (IGrouping<string, SoftwareCategory> g) => g.First());
		return cat.Packages.Select((SoftwarePackage p) =>
		{
			cats.TryGetValue(p.Category ?? "", out var value);
			return SemanticSources.CatalogItem(p.Slug, p.NameVi, p.NameEn, p.DescriptionVi, p.DescriptionEn, p.Publisher, value?.NameVi, value?.NameEn, null);
		}).ToList();
	}
}
