using System;
using System.Collections.Generic;
using System.Globalization;

namespace SysInfoWpf.Services;

public static class GpuEngineMath
{
	public static double BusiestEngine(IEnumerable<(string Instance, double Value)> samples)
	{
		return BusiestEngine(samples, 0L);
	}

	public static double BusiestEngine(IEnumerable<(string Instance, double Value)> samples, long luid)
	{
		List<(string, double)> list = new List<(string, double)>(samples);
		if (luid != 0L)
		{
			List<(string, double)> list2 = list.FindAll(((string Instance, double Value) x) => TryParseLuid(x.Instance, out var luid2) && luid2 == luid);
			if (list2.Count > 0)
			{
				list = list2;
			}
		}
		Dictionary<string, double> dictionary = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
		foreach (var item3 in list)
		{
			string item = item3.Item1;
			double item2 = item3.Item2;
			int num = item.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
			string key = ((num >= 0) ? item.Substring(num) : item);
			dictionary.TryGetValue(key, out var value);
			dictionary[key] = value + item2;
		}
		double num2 = 0.0;
		foreach (KeyValuePair<string, double> item4 in dictionary)
		{
			if (item4.Value > num2)
			{
				num2 = item4.Value;
			}
		}
		return Math.Max(0.0, Math.Min(100.0, num2));
	}

	public static double TaskManagerUtil(IEnumerable<(string Instance, double Value)> samples, long luid, bool strictLuid)
	{
		if (!strictLuid || luid == 0L)
		{
			return BusiestEngine(samples, luid);
		}
		List<(string, double)> list = new List<(string, double)>();
		foreach (var sample in samples)
		{
			if (TryParseLuid(sample.Instance, out var luid2) && luid2 == luid)
			{
				list.Add(sample);
			}
		}
		if (list.Count != 0)
		{
			return BusiestEngine(list, 0L);
		}
		return 0.0;
	}

	public static bool HasLuid(IEnumerable<string> instances, long luid)
	{
		foreach (string instance in instances)
		{
			if (TryParseLuid(instance, out var luid2) && luid2 == luid)
			{
				return true;
			}
		}
		return false;
	}

	public static bool TryParseLuid(string instance, out long luid)
	{
		luid = 0L;
		if (string.IsNullOrEmpty(instance))
		{
			return false;
		}
		int num = instance.IndexOf("luid_0x", StringComparison.OrdinalIgnoreCase);
		if (num < 0)
		{
			return false;
		}
		num += 7;
		int num2 = instance.IndexOf("_0x", num, StringComparison.OrdinalIgnoreCase);
		if (num2 < 0)
		{
			return false;
		}
		int num3 = instance.IndexOf('_', num2 + 3);
		if (num3 < 0)
		{
			num3 = instance.Length;
		}
		if (!uint.TryParse(instance.AsSpan(num, num2 - num), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
		{
			return false;
		}
		if (!uint.TryParse(instance.AsSpan(num2 + 3, num3 - num2 - 3), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result2))
		{
			return false;
		}
		luid = (long)(((ulong)result << 32) | result2);
		return true;
	}
}
