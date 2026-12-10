using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Phien5;

internal static class HubCountLogic
{
	public static bool Listed(bool paused, bool installed, bool searching)
	{
		return !paused | installed | searching;
	}

	public static bool Listed(HubCountRow r, bool searching)
	{
		return Listed(r.Paused, r.Installed, searching);
	}

	public static HubNavCounts Nav(IEnumerable<HubCountRow> rows, bool searching)
	{
		List<HubCountRow> list = (rows ?? Enumerable.Empty<HubCountRow>()).Where((HubCountRow r) => Listed(r, searching)).ToList();
		List<KeyValuePair<string, int>> list2 = new List<KeyValuePair<string, int>>();
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (HubCountRow item in list)
		{
			string key = item.CategoryKey ?? "";
			if (dictionary.TryGetValue(key, out var value))
			{
				list2[value] = new KeyValuePair<string, int>(key, list2[value].Value + 1);
				continue;
			}
			dictionary[key] = list2.Count;
			list2.Add(new KeyValuePair<string, int>(key, 1));
		}
		return new HubNavCounts(list.Count, Enumerable.Count(list, (HubCountRow r) => r.Popular), list2);
	}

	public static HubChipCounts Chips(IEnumerable<HubCountRow> shown, bool inventoryKnown)
	{
		List<HubCountRow> list = (shown ?? Enumerable.Empty<HubCountRow>()).ToList();
		if (!inventoryKnown)
		{
			return new HubChipCounts(list.Count, -1, -1, -1);
		}
		int num = Enumerable.Count(list, (HubCountRow r) => r.Installed);
		return new HubChipCounts(list.Count, list.Count - num, num, Enumerable.Count(list, (HubCountRow r) => r.Update));
	}

	public static bool InventoryKnown(bool available, bool loading, bool installStale)
	{
		if (available && !loading)
		{
			return !installStale;
		}
		return false;
	}
}
