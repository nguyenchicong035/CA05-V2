using System;
using System.Collections.Generic;
using System.Globalization;

namespace SysInfoWpf.Services;

public static class ThermalZoneGuard
{
	public sealed class Track
	{
		public double Last = double.NaN;

		public int Same;

		public int Low;

		public bool LoadSeen;

		public bool Frozen;

		public string Why = "";
	}

	public const double AmbientFloorC = 25.5;

	public const int FrozenSamePolls = 30;

	public const int LowPollsToFlag = 3;

	public const double LoadForFrozenCheck = 50.0;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public static bool Accept(Dictionary<string, Track> map, string key, double c, double cpuLoad)
	{
		if (map == null || key == null)
		{
			return false;
		}
		if (!map.TryGetValue(key, out var value))
		{
			value = (map[key] = new Track());
		}
		bool num = !double.IsNaN(value.Last) && Math.Abs(c - value.Last) < 0.05;
		bool flag = !double.IsNaN(value.Last) && Math.Abs(c - value.Last) >= 0.5;
		value.Last = c;
		value.Low = ((c <= 25.5) ? (value.Low + 1) : 0);
		if (num)
		{
			value.Same++;
			if (cpuLoad >= 50.0)
			{
				value.LoadSeen = true;
			}
		}
		else
		{
			value.Same = 0;
			value.LoadSeen = cpuLoad >= 50.0;
		}
		if ((value.Frozen & flag) && c > 25.5)
		{
			value.Frozen = false;
			value.Why = "";
		}
		if (!value.Frozen)
		{
			if (value.Low >= 3)
			{
				value.Frozen = true;
				value.Why = "cố định " + c.ToString("0", Inv) + " °C (bằng nhiệt độ phòng - BIOS không cập nhật)";
			}
			else if (value.Same >= 30 && value.LoadSeen)
			{
				value.Frozen = true;
				value.Why = "đứng im ở " + c.ToString("0", Inv) + " °C dù CPU đang tải - BIOS không cập nhật";
			}
		}
		if (!value.Frozen)
		{
			return c > 25.5;
		}
		return false;
	}
}
