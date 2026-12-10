using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.SoftwareCenter.Inventory;

public static class InventoryMerge
{
	public static List<UninstallEntry> Dedup(IEnumerable<UninstallEntry> entries)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<UninstallEntry> list = new List<UninstallEntry>();
		foreach (UninstallEntry item in entries ?? Array.Empty<UninstallEntry>())
		{
			if (item != null && hashSet.Add(item.KeyName + "\u0001" + item.DisplayName + "\u0001" + item.DisplayVersion))
			{
				list.Add(item);
			}
		}
		return list;
	}
}
