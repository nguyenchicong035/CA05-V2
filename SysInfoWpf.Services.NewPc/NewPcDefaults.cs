using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.NewPc;

public static class NewPcDefaults
{
	public const int Version = 6;

	public const string VersionKey = "newpc.defaults_v";

	public const string AutoBrightId = "win:autobright";

	public static readonly IReadOnlyDictionary<string, string> SystemWants = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["battery:recommended"] = "on",
		["win:sleeps3"] = "on",
		["bitlocker:os"] = "off",
		["tweak:ads"] = "off",
		["tweak:no_web_search"] = "off",
		["tweak:activity_off"] = "off",
		["tweak:autoplay_off"] = "off",
		["win:telemetry"] = "off",
		["win:autobright"] = "off",
		["win:vntime"] = "on",
		["tweak:region_date_vn"] = "on",
		["tweak:region_time_24h"] = "on"
	};

	public static bool Recommended(NewPcTask t)
	{
		if (t != null)
		{
			if (!t.SystemTask)
			{
				if (t.DefaultSelected)
				{
					return !t.HwMismatch;
				}
				return false;
			}
			return SystemWants.ContainsKey(t.Id);
		}
		return false;
	}

	public static bool ResetRemembered(int stored)
	{
		return stored < 6;
	}
}
