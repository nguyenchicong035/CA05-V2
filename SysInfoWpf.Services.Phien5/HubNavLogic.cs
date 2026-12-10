using System;

namespace SysInfoWpf.Services.Phien5;

internal static class HubNavLogic
{
	public static bool AppsOpen(bool userOpen, string navKey)
	{
		if (!userOpen)
		{
			return IsChild(navKey);
		}
		return true;
	}

	public static bool IsChild(string navKey)
	{
		if (!(navKey == "*popular"))
		{
			return (navKey ?? "").StartsWith("cat:", StringComparison.Ordinal);
		}
		return true;
	}

	public static string StartKey(bool userOpen, string savedChip, bool savedChipValid, bool hasPopular)
	{
		if (!userOpen)
		{
			return "";
		}
		if ((savedChip != null) & savedChipValid)
		{
			return savedChip;
		}
		if (!hasPopular)
		{
			return "";
		}
		return "*popular";
	}
}
