using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class SensorSanity
{
	public const double GpuPowerCeilingW = 600.0;

	public const double LaptopGpuPowerCeilingW = 250.0;

	public static bool IsUnreportedRaplZero(SensorKind kind, string hardwareType, string name, double value)
	{
		if (kind == SensorKind.Power && value == 0.0 && string.Equals(hardwareType, "Cpu", StringComparison.OrdinalIgnoreCase))
		{
			if (!string.Equals(name, "CPU Memory", StringComparison.OrdinalIgnoreCase))
			{
				return string.Equals(name, "CPU DRAM", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}

	public static bool NeedsAdminForRaplZero(SensorKind kind, string hardwareType, string name, double value, bool isElevated)
	{
		if (!isElevated && kind == SensorKind.Power && value == 0.0 && string.Equals(hardwareType, "Cpu", StringComparison.OrdinalIgnoreCase))
		{
			return !IsUnreportedRaplZero(kind, hardwareType, name, value);
		}
		return false;
	}

	public static List<string> FanDisplayNames(IReadOnlyList<string> raw)
	{
		List<string> list = raw.Select((string n) => Regex.Replace((n ?? "").Trim(), "^(Fan Speed Sensor|Tachometer)\\s*:\\s*", "", RegexOptions.IgnoreCase).Trim()).ToList();
		Dictionary<string, int> dictionary = list.Where((string n) => n.Length > 0).GroupBy((string n) => n, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, string> g) => g.Key, (IGrouping<string, string> g) => g.Count(), StringComparer.OrdinalIgnoreCase);
		Dictionary<string, int> dictionary2 = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		List<string> list2 = new List<string>(list.Count);
		for (int num = 0; num < list.Count; num++)
		{
			string text = list[num];
			if (text.Length == 0)
			{
				list2.Add("Fan #" + (num + 1));
				continue;
			}
			if (dictionary[text] == 1)
			{
				list2.Add(text);
				continue;
			}
			dictionary2[text] = ((!dictionary2.TryGetValue(text, out var value)) ? 1 : (value + 1));
			list2.Add(text + " #" + dictionary2[text]);
		}
		return list2;
	}

	public static bool IsCpuCoreClockName(string name)
	{
		if (!string.IsNullOrEmpty(name))
		{
			return Regex.IsMatch(name, "^(LP\\s+)?([PE]-)?Core\\s*#\\d+", RegexOptions.IgnoreCase);
		}
		return false;
	}

	public static bool Plausible(SensorKind k, double v, string name)
	{
		if (k == SensorKind.Temperature && name != null && name.IndexOf("Distance", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			if (!double.IsNaN(v) && v >= 0.0)
			{
				return v < 150.0;
			}
			return false;
		}
		return Plausible(k, v);
	}

	public static bool Plausible(SensorKind k, double v)
	{
		if (double.IsNaN(v) || double.IsInfinity(v))
		{
			return false;
		}
		switch (k)
		{
		case SensorKind.Temperature:
			if (v > 0.0)
			{
				return v < 150.0;
			}
			return false;
		case SensorKind.Fan:
			if (v >= 0.0)
			{
				return v < 25000.0;
			}
			return false;
		case SensorKind.Voltage:
			if (v >= 0.0)
			{
				return v < 60.0;
			}
			return false;
		case SensorKind.Power:
			if (v >= 0.0)
			{
				return v < 2000.0;
			}
			return false;
		case SensorKind.Clock:
			if (v > 0.0)
			{
				return v < 10000.0;
			}
			return false;
		case SensorKind.Load:
			if (v >= 0.0)
			{
				return v <= 100.5;
			}
			return false;
		case SensorKind.Current:
			if (v >= 0.0)
			{
				return v < 500.0;
			}
			return false;
		case SensorKind.Data:
			if (v >= 0.0)
			{
				return v < 10000000.0;
			}
			return false;
		case SensorKind.SmallData:
			if (v >= 0.0)
			{
				return v < 10000000.0;
			}
			return false;
		case SensorKind.Throughput:
			if (v >= 0.0)
			{
				return v < 100000000000.0;
			}
			return false;
		case SensorKind.Energy:
			if (v >= 0.0)
			{
				return v < 10000000.0;
			}
			return false;
		case SensorKind.Frequency:
			if (v >= 0.0)
			{
				return v < 1000000.0;
			}
			return false;
		default:
			return true;
		}
	}

	public static bool PlausibleGpuPower(double w, double tgpW, string gpuName)
	{
		if (!Plausible(SensorKind.Power, w))
		{
			return false;
		}
		if (w > 600.0)
		{
			return false;
		}
		if (tgpW > 0.0 && w > 3.0 * tgpW)
		{
			return false;
		}
		if (IsLaptopGpuName(gpuName) && w > 250.0)
		{
			return false;
		}
		return true;
	}

	public static bool IsLaptopGpuName(string gpuName)
	{
		if (string.IsNullOrEmpty(gpuName))
		{
			return false;
		}
		if (gpuName.IndexOf("Laptop", StringComparison.OrdinalIgnoreCase) < 0 && gpuName.IndexOf("Mobile", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return gpuName.IndexOf("Max-Q", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	public static double Clamp(SensorKind k, double v)
	{
		if (k != SensorKind.Load)
		{
			return v;
		}
		return Math.Max(0.0, Math.Min(100.0, v));
	}

	public static double AvgWeightMs(long nowMs, long lastMs)
	{
		return (lastMs <= 0) ? 500 : Math.Max(1L, Math.Min(5000L, nowMs - lastMs));
	}
}
