using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services;

public static class TrayDockLayout
{
	public sealed class Item
	{
		public string Key;

		public bool On;
	}

	public static readonly IReadOnlyList<string> AllKeys = new string[9] { "BatteryPercent", "NetTotal", "CpuTemp", "DiskTemp", "CpuLoad", "RamUsage", "GpuTemp", "LunarDate", "Weather" };

	public static string Default => "BatteryPercent:1,CpuTemp:0,NetTotal:1,DiskTemp:0,CpuLoad:0,RamUsage:0,GpuTemp:0,LunarDate:1,Weather:0";

	public static bool MasterAfterUpgrade(bool current, bool userTurnedOff)
	{
		if (!userTurnedOff)
		{
			return true;
		}
		return current;
	}

	public static bool StarterAfterUpgrade(bool currentMaster, bool userTurnedOff)
	{
		if (!userTurnedOff)
		{
			return !currentMaster;
		}
		return false;
	}

	public static string StarterDock(string current)
	{
		return SetOn(SetOn(SetOn(current, "LunarDate", on: true), "BatteryPercent", on: true), "NetTotal", on: true);
	}

	public static string UpgradeLunar(string savedRaw, string current)
	{
		bool flag = false;
		string[] array = (savedRaw ?? "").Split(',');
		for (int i = 0; i < array.Length; i++)
		{
			if (array[i].Split(':')[0].Trim() == "LunarDate")
			{
				flag = true;
				break;
			}
		}
		if (!flag)
		{
			return SetOn(current, "LunarDate", on: true);
		}
		return Serialize(Parse(current));
	}

	public static List<Item> Parse(string raw)
	{
		List<Item> list = new List<Item>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		string[] array = (string.IsNullOrWhiteSpace(raw) ? Default : raw).Split(',');
		for (int i = 0; i < array.Length; i++)
		{
			string[] array2 = array[i].Split(':');
			string text = array2[0].Trim();
			if (AllKeys.Contains(text) && hashSet.Add(text))
			{
				list.Add(new Item
				{
					Key = text,
					On = (array2.Length > 1 && array2[1].Trim() == "1")
				});
			}
		}
		if (list.Count == 0)
		{
			return Parse(Default);
		}
		foreach (string allKey in AllKeys)
		{
			if (hashSet.Add(allKey))
			{
				list.Add(new Item
				{
					Key = allKey,
					On = false
				});
			}
		}
		return list;
	}

	public static string Serialize(IEnumerable<Item> items)
	{
		return string.Join(",", (items ?? Enumerable.Empty<Item>()).Select((Item i) => i.Key + ":" + (i.On ? "1" : "0")));
	}

	public static bool IsOn(string raw, string key)
	{
		return Parse(raw).Any((Item i) => i.Key == key && i.On);
	}

	public static string SetOn(string raw, string key, bool on)
	{
		List<Item> list = Parse(raw);
		foreach (Item item in list)
		{
			if (item.Key == key)
			{
				item.On = on;
			}
		}
		return Serialize(list);
	}

	public static string Move(string raw, string key, int newIndex)
	{
		List<Item> list = Parse(raw);
		int num = list.FindIndex((Item i) => i.Key == key);
		if (num < 0)
		{
			return Serialize(list);
		}
		Item item = list[num];
		list.RemoveAt(num);
		newIndex = Math.Max(0, Math.Min(list.Count, newIndex));
		list.Insert(newIndex, item);
		return Serialize(list);
	}

	public static List<string> LeftToRight(string raw)
	{
		List<string> list = (from i in Parse(raw)
			where i.On
			select i.Key).ToList();
		list.Reverse();
		return list;
	}
}
