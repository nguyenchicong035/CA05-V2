using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.NewPc;

public static class NewPcCatalogSearch
{
	public const int MaxSuggestions = 24;

	public static List<NewPcFound> Suggestions(IEnumerable<NewPcFound> found, IEnumerable<NewPcTask> tasks, int max = 24)
	{
		List<NewPcFound> list = new List<NewPcFound>();
		List<NewPcTask> tasks2 = (tasks ?? Enumerable.Empty<NewPcTask>()).ToList();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (NewPcFound item in found ?? Enumerable.Empty<NewPcFound>())
		{
			if (!(item == null) && !string.IsNullOrEmpty(item.Id) && hashSet.Add(item.Id) && NewPcPlan.FindByPackage(tasks2, item.Id) == null)
			{
				if (list.Count >= Math.Max(0, max))
				{
					break;
				}
				list.Add(item);
			}
		}
		return list;
	}

	public static Dictionary<string, (NewPcFound Found, int Rank)> ByPackage(IEnumerable<NewPcFound> found)
	{
		Dictionary<string, (NewPcFound, int)> dictionary = new Dictionary<string, (NewPcFound, int)>(StringComparer.OrdinalIgnoreCase);
		int num = 0;
		foreach (NewPcFound item in found ?? Enumerable.Empty<NewPcFound>())
		{
			if (!(item == null) && !string.IsNullOrEmpty(item.Id))
			{
				if (!dictionary.ContainsKey(item.Id))
				{
					dictionary[item.Id] = (item, num);
				}
				num++;
			}
		}
		return dictionary;
	}

	public static string PackageOf(NewPcTask t)
	{
		if (t == null || t.IsGroup)
		{
			return null;
		}
		if (t.Options.TryGetValue("wingetId", out var value) && !string.IsNullOrEmpty(value))
		{
			return value;
		}
		if (!t.Id.StartsWith("app:", StringComparison.OrdinalIgnoreCase) || t.Id.Length <= 4)
		{
			return null;
		}
		return t.Id.Substring(4);
	}

	public static (string Id, string CategoryVi, string CategoryEn) Entry(NewPcFound f)
	{
		return (Id: f.Id, CategoryVi: f.CategoryVi ?? "", CategoryEn: f.CategoryEn ?? "");
	}

	public static string Signature(IEnumerable<NewPcFound> found)
	{
		return string.Join("|", from f in found ?? Enumerable.Empty<NewPcFound>()
			where f != null
			select f.Id + (f.AiOnly ? "*" : ""));
	}
}
