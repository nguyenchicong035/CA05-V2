using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.BrowserExt;

public static class ExtEnableLogic
{
	public static List<(BrowserExtension E, IReadOnlyList<BrowserKind> Browsers)> Merge(IEnumerable<(BrowserExtension E, IReadOnlyList<BrowserKind> Browsers)> have, IEnumerable<(BrowserExtension E, IReadOnlyList<BrowserKind> Browsers)> added)
	{
		List<string> list = new List<string>();
		Dictionary<string, (BrowserExtension E, HashSet<BrowserKind> B)> map = new Dictionary<string, (BrowserExtension, HashSet<BrowserKind>)>(StringComparer.Ordinal);
		foreach (var item in (have ?? Enumerable.Empty<(BrowserExtension, IReadOnlyList<BrowserKind>)>()).Concat(added ?? Enumerable.Empty<(BrowserExtension, IReadOnlyList<BrowserKind>)>()))
		{
			if (item.E != null && item.Browsers != null && item.Browsers.Count != 0)
			{
				string text = item.E.Id ?? "";
				if (!map.TryGetValue(text, out (BrowserExtension, HashSet<BrowserKind>) value))
				{
					list.Add(text);
					value = (item.E, new HashSet<BrowserKind>());
				}
				(value.Item1, _) = item;
				value.Item2.UnionWith(item.Browsers);
				map[text] = value;
			}
		}
		return list.Select((string id) => ((BrowserExtension E, IReadOnlyList<BrowserKind>))(E: map[id].E, Ordered(map[id].B))).ToList();
	}

	public static List<(BrowserExtension E, IReadOnlyList<BrowserKind> Browsers)> Prune(IEnumerable<(BrowserExtension E, IReadOnlyList<BrowserKind> Browsers)> items, Func<BrowserKind, BrowserExtension, bool> isOn)
	{
		List<(BrowserExtension, IReadOnlyList<BrowserKind>)> list = new List<(BrowserExtension, IReadOnlyList<BrowserKind>)>();
		foreach (var x in items ?? Enumerable.Empty<(BrowserExtension, IReadOnlyList<BrowserKind>)>())
		{
			if (x.E != null && x.Browsers != null)
			{
				List<BrowserKind> list2 = x.Browsers.Where((BrowserKind b) => isOn == null || !isOn(b, x.E)).Distinct().ToList();
				if (list2.Count > 0)
				{
					list.Add((x.E, list2));
				}
			}
		}
		return list;
	}

	public static List<(BrowserExtension E, IReadOnlyList<BrowserKind> Browsers)> Remove(IEnumerable<(BrowserExtension E, IReadOnlyList<BrowserKind> Browsers)> items, IEnumerable<(BrowserKind Browser, string Id)> removed)
	{
		List<(BrowserKind Browser, string Id)> gone = (removed ?? Enumerable.Empty<(BrowserKind, string)>()).Where(((BrowserKind Browser, string Id) r) => !string.IsNullOrEmpty(r.Id)).ToList();
		return Prune(items, Gone);
		bool Gone(BrowserKind b, BrowserExtension e)
		{
			return gone.Any(((BrowserKind Browser, string Id) r) => r.Browser == b && (string.Equals(r.Id, e.IdFor(b), StringComparison.Ordinal) || string.Equals(r.Id, e.Id, StringComparison.Ordinal)));
		}
	}

	public static int PendingCount(IEnumerable<(BrowserExtension E, IReadOnlyList<BrowserKind> Browsers)> items, Func<BrowserKind, BrowserExtension, bool> isOn)
	{
		return (items ?? Enumerable.Empty<(BrowserExtension, IReadOnlyList<BrowserKind>)>()).Count(((BrowserExtension E, IReadOnlyList<BrowserKind> Browsers) x) => x.E != null && x.Browsers != null && x.Browsers.Any((BrowserKind b) => isOn == null || !isOn(b, x.E)));
	}

	private static List<BrowserKind> Ordered(IEnumerable<BrowserKind> set)
	{
		HashSet<BrowserKind> hashSet = new HashSet<BrowserKind>(set);
		List<BrowserKind> known = BrowserExtSnapshot.Browsers.Where(hashSet.Contains).ToList();
		known.AddRange(from b in hashSet
			where !known.Contains(b)
			orderby b
			select b);
		return known;
	}
}
