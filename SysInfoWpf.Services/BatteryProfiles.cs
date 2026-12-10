using System.Collections.Generic;

namespace SysInfoWpf.Services;

public static class BatteryProfiles
{
	private static readonly BatteryProfileInfo[] All = new BatteryProfileInfo[5]
	{
		new BatteryProfileInfo
		{
			Profile = BatteryTestProfile.PassiveDefault,
			Key = "passive",
			MinCpuPercent = 0,
			MaxCpuPercent = 0,
			MinWatts = 5,
			MaxWatts = 12,
			DgpuPercent = 0
		},
		new BatteryProfileInfo
		{
			Profile = BatteryTestProfile.OfficeWeb,
			Key = "office",
			MinCpuPercent = 20,
			MaxCpuPercent = 35,
			MinWatts = 8,
			MaxWatts = 15,
			DgpuPercent = 0
		},
		new BatteryProfileInfo
		{
			Profile = BatteryTestProfile.MediaVideo,
			Key = "media",
			MinCpuPercent = 5,
			MaxCpuPercent = 10,
			MinWatts = 10,
			MaxWatts = 18,
			DgpuPercent = 20
		},
		new BatteryProfileInfo
		{
			Profile = BatteryTestProfile.GraphicsCreative,
			Key = "graphics",
			MinCpuPercent = 60,
			MaxCpuPercent = 80,
			MinWatts = 25,
			MaxWatts = 45,
			DgpuPercent = 60
		},
		new BatteryProfileInfo
		{
			Profile = BatteryTestProfile.GamingMaxLoad,
			Key = "gaming",
			MinCpuPercent = 85,
			MaxCpuPercent = 100,
			MinWatts = 50,
			MaxWatts = 100,
			WattsOpenEnded = true,
			DgpuPercent = 100
		}
	};

	private static readonly string[] Icons = new string[5] { "☕", "\ud83d\udcbc", "\ud83c\udfac", "\ud83c\udfa8", "\ud83c\udfae" };

	public static IReadOnlyList<BatteryProfileInfo> List => All;

	public static BatteryProfileInfo Get(BatteryTestProfile p)
	{
		return All[(int)p];
	}

	public static string DisplayName(BatteryTestProfile p)
	{
		return Icons[(int)p] + " " + LanguageManager.Get(Get(p).NameKey, "vi");
	}

	public static string DetailsText(BatteryTestProfile p)
	{
		string text = LanguageManager.Get(Get(p).LoadKey, "vi") ?? "";
		int num = text.IndexOf(':');
		return ((num >= 0) ? text.Substring(num + 1) : text).Trim();
	}
}
