using System;
using System.Globalization;

namespace SysInfoWpf.Services;

public static class GpuNvmlFormat
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public const string Dash = "—";

	public static double? FieldMilliwattsToWatts(int nvmlReturn, int valueType, ulong raw)
	{
		if (nvmlReturn != 0)
		{
			return null;
		}
		double num;
		switch (valueType)
		{
		case 0:
			num = BitConverter.Int64BitsToDouble((long)raw);
			break;
		case 1:
		case 2:
			num = (uint)(raw & 0xFFFFFFFFu);
			break;
		case 3:
			num = raw;
			break;
		case 4:
			num = (long)raw;
			break;
		case 5:
			num = (int)(raw & 0xFFFFFFFFu);
			break;
		default:
			return null;
		}
		if (double.IsNaN(num) || double.IsInfinity(num) || num < 0.0)
		{
			return null;
		}
		return num / 1000.0;
	}

	public static double? PickInstant(double? fieldInstant, double? powerUsage, double tgpW, string gpuName)
	{
		if (fieldInstant.HasValue && SensorSanity.PlausibleGpuPower(fieldInstant.Value, tgpW, gpuName))
		{
			return fieldInstant;
		}
		if (powerUsage.HasValue && SensorSanity.PlausibleGpuPower(powerUsage.Value, tgpW, gpuName))
		{
			return powerUsage;
		}
		return null;
	}

	public static double? PickAverage(double? fieldAverage, double tgpW, string gpuName)
	{
		if (!fieldAverage.HasValue || !(fieldAverage.Value > 0.0) || !SensorSanity.PlausibleGpuPower(fieldAverage.Value, tgpW, gpuName))
		{
			return null;
		}
		return fieldAverage;
	}

	private static bool Ok(double? v)
	{
		if (v.HasValue && !double.IsNaN(v.Value))
		{
			return !double.IsInfinity(v.Value);
		}
		return false;
	}

	public static string Watts(double? w)
	{
		if (!Ok(w) || !(w.Value >= 0.0))
		{
			return "—";
		}
		return w.Value.ToString("0.0", Inv) + " W";
	}

	public static string Celsius(double? c)
	{
		if (!Ok(c) || !(c.Value > 0.0) || !(c.Value < 150.0))
		{
			return "—";
		}
		return c.Value.ToString("0.0", Inv) + " °C";
	}

	public static string Limit(double? cur, double? max)
	{
		bool flag = Ok(cur) && cur.Value > 0.0;
		bool flag2 = Ok(max) && max.Value > 0.0;
		if (!flag && !flag2)
		{
			return "—";
		}
		return (flag ? cur.Value.ToString("0.#", Inv) : "—") + " / " + (flag2 ? max.Value.ToString("0.#", Inv) : "—") + " W";
	}

	public static string Throttle(ulong? bits, bool en)
	{
		if (!bits.HasValue)
		{
			return "—";
		}
		return GpuBurnInCore.DescribeThrottle(bits, en);
	}

	public static string Summary(GpuNvmlSnapshot s, bool en)
	{
		if (s == null || !s.HasNvidia)
		{
			if (!en)
			{
				return "— (không có GPU NVIDIA / NVML)";
			}
			return "— (no NVIDIA GPU / NVML)";
		}
		string value = Celsius(s.HotspotC);
		string value2 = Watts(s.InstantW);
		string value3 = Watts(s.AverageW);
		string value4 = Limit(s.LimitW, s.MaxLimitW);
		string value5 = Throttle(s.Throttle, en);
		string text = (en ? $"Hotspot {value} (NVAPI) · Power {value2} (NVML) · Average {value3} (NVML) · Limit {value4} · Throttle: {value5}" : $"Điểm nóng {value} (NVAPI) · Công suất {value2} (NVML) · Trung bình {value3} (NVML) · Giới hạn {value4} · Hạ xung: {value5}");
		if (!s.Fresh)
		{
			text = (en ? "GPU asleep or NVML has no new reading · " : "GPU đang ngủ hoặc NVML chưa có số mới · ") + text;
		}
		return text;
	}
}
