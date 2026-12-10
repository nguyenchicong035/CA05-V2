using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.Power;

public static class AutoBrightnessLogic
{
	private static readonly Regex Hex = new Regex(":\\s*0x([0-9a-fA-F]+)\\s*$", RegexOptions.Multiline);

	private static readonly Regex Guid = new Regex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");

	public static readonly Guid SubVideo = new Guid("7516b95f-f776-4464-8c53-06167f40cc99");

	public static readonly Guid AdaptBright = new Guid("fbd9aa66-9553-4097-ba44-ed6e9d65eab8");

	public static (int? Ac, int? Dc) ParseIndices(string powercfgQ)
	{
		List<int> list = (from x in Hex.Matches((powercfgQ ?? "").Replace("\r", ""))
			select Convert.ToInt32(x.Groups[1].Value, 16)).ToList();
		if (list.Count < 2)
		{
			return (Ac: null, Dc: null);
		}
		return (Ac: list[list.Count - 2], Dc: list[list.Count - 1]);
	}

	public static string QueryArgs(Guid? activeScheme)
	{
		return "/q " + ((!activeScheme.HasValue) ? "SCHEME_CURRENT" : activeScheme.GetValueOrDefault().ToString("D")) + " SUB_VIDEO ADAPTBRIGHT";
	}

	public static (int? Ac, int? Dc) FromApi(uint rcAc, uint ac, uint rcDc, uint dc)
	{
		return (Ac: (rcAc == 0) ? new int?((int)ac) : ((int?)null), Dc: (rcDc == 0) ? new int?((int)dc) : ((int?)null));
	}

	public static (int? Ac, int? Dc) Pick((int? Ac, int? Dc) shown, (int? Ac, int? Dc) api)
	{
		if (!shown.Ac.HasValue && !shown.Dc.HasValue)
		{
			return (Ac: null, Dc: null);
		}
		if (api.Ac.HasValue || api.Dc.HasValue)
		{
			return api;
		}
		return shown;
	}

	public static IReadOnlyList<Guid> WriteTargets(IEnumerable<string> schemes, Guid? active)
	{
		List<Guid> list = new List<Guid>();
		foreach (string item in schemes ?? Enumerable.Empty<string>())
		{
			if (System.Guid.TryParse(item, out var result) && !list.Contains(result))
			{
				list.Add(result);
			}
		}
		if (active.HasValue)
		{
			Guid valueOrDefault = active.GetValueOrDefault();
			if (valueOrDefault != System.Guid.Empty && !list.Contains(valueOrDefault))
			{
				list.Add(valueOrDefault);
			}
		}
		return list;
	}

	public static bool? IsOn((int? Ac, int? Dc) i)
	{
		if (i.Ac.HasValue || i.Dc.HasValue)
		{
			return i.Ac > 0 || i.Dc > 0;
		}
		return null;
	}

	public static IReadOnlyList<string> SchemeGuids(string powercfgList)
	{
		return (from x in Guid.Matches(powercfgList ?? "")
			select x.Value.ToLowerInvariant()).Distinct().ToList();
	}

	public static IReadOnlyList<string> Commands(bool on, IEnumerable<string> schemes)
	{
		int value = (on ? 1 : 0);
		List<string> list = new List<string>();
		foreach (string item in (schemes ?? Enumerable.Empty<string>()).Append("SCHEME_CURRENT").Distinct(StringComparer.OrdinalIgnoreCase))
		{
			list.Add($"/setacvalueindex {item} SUB_VIDEO ADAPTBRIGHT {value}");
			list.Add($"/setdcvalueindex {item} SUB_VIDEO ADAPTBRIGHT {value}");
		}
		list.Add("/setactive SCHEME_CURRENT");
		return list;
	}
}
