using System;
using SysInfoWpf.Services.Prefs;

namespace SysInfoWpf.Services.Uninstall;

internal readonly record struct UninstallView(UninstallFilter Filter, UninstallSort Sort, bool ShowSystem)
{
	public static UninstallView Load(UserPrefs p)
	{
		if (p == null)
		{
			return default;
		}
		UninstallFilter filter = ((Enum.TryParse<UninstallFilter>(p.Get("uninstall.chip", ""), out var result) && Enum.IsDefined(result)) ? result : UninstallFilter.All);
		UninstallSort uninstallSort = (UninstallSort)p.Get("uninstall.sort", 0);
		return new UninstallView(filter, Enum.IsDefined(uninstallSort) ? uninstallSort : UninstallSort.Name, p.Get("uninstall.show_system", fallback: false));
	}

	public void Save(UserPrefs p)
	{
		if (p != null)
		{
			p.Set("uninstall.chip", Filter.ToString());
			p.Set("uninstall.sort", (int)Sort);
			p.Set("uninstall.show_system", ShowSystem);
		}
	}
}
