using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

public static class HealthFilter
{
	public static bool Matches(HealthEntry e, string wingetId, string slug, string version)
	{
		if ((e.WingetId.Length > 0 && string.Equals(e.WingetId, wingetId ?? "", StringComparison.OrdinalIgnoreCase)) || (e.Slug.Length > 0 && string.Equals(e.Slug, slug ?? "", StringComparison.OrdinalIgnoreCase)))
		{
			if (e.Version.Length != 0)
			{
				return string.Equals(e.Version, version ?? "", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}

	public static List<T> Hidden<T>(IReadOnlyCollection<T> apps, HealthList list, Func<T, (string WingetId, string Slug, string Version)> key, out bool ignored)
	{
		ignored = false;
		if (list == null || list.Hidden.Count == 0 || apps == null || apps.Count == 0)
		{
			return new List<T>();
		}
		List<T> list2 = apps.Where((T a) =>
		{
			(string WingetId, string Slug, string Version) k = key(a);
			return list.Hidden.Any((HealthEntry e) => Matches(e, k.WingetId, k.Slug, k.Version));
		}).ToList();
		if ((double)list2.Count > (double)apps.Count * 0.25)
		{
			ignored = true;
			return new List<T>();
		}
		return list2;
	}
}
