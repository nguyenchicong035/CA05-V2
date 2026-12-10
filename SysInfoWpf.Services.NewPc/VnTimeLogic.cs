using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SysInfoWpf.Services.NewPc;

public static class VnTimeLogic
{
	public const string VnTimeZoneId = "SE Asia Standard Time";

	public const double FixDriftSeconds = 2.0;

	public const double MetDriftSeconds = 60.0;

	public const double AgreeSeconds = 120.0;

	public static bool Plausible(DateTime utc)
	{
		if (utc.Year >= 2024)
		{
			return utc.Year <= 2100;
		}
		return false;
	}

	public static double? Consensus(IEnumerable<double> offsets, double tol = 120.0)
	{
		List<double> list = (from x in offsets ?? Array.Empty<double>()
			where !double.IsNaN(x) && !double.IsInfinity(x)
			orderby x
			select x).ToList();
		int index = 0;
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		for (; num2 < list.Count; num2++)
		{
			if (num3 < num2)
			{
				num3 = num2;
			}
			for (; num3 + 1 < list.Count && list[num3 + 1] - list[num2] <= tol; num3++)
			{
			}
			if (num3 - num2 + 1 > num)
			{
				num = num3 - num2 + 1;
				index = num2;
			}
		}
		if (num < 2)
		{
			return null;
		}
		List<double> range = list.GetRange(index, num);
		return (range.Count % 2 == 1) ? range[range.Count / 2] : ((range[range.Count / 2 - 1] + range[range.Count / 2]) / 2.0);
	}

	public static bool IsMet(string liveTz, bool autoTzOn, double? driftSeconds)
	{
		if (liveTz == "SE Asia Standard Time" && !autoTzOn)
		{
			if (driftSeconds.HasValue)
			{
				return Math.Abs(driftSeconds.Value) <= 60.0;
			}
			return true;
		}
		return false;
	}

	public static VnTimeOutcome Run(IVnTimeEnv env)
	{
		if (env == null)
		{
			throw new ArgumentNullException("env");
		}
		if (!env.IsAdmin)
		{
			return new VnTimeOutcome(NewPcState.NeedsAction, "Cần quyền quản trị: mở CA05 bằng quyền quản trị", "Needs administrator rights: run CA05 as administrator", TimeZoneOk: false, "", null, null, "");
		}
		env.DisableAutoTimeZone();
		string text = "";
		bool flag = false;
		bool flag2 = env.LiveTimeZoneId() == "SE Asia Standard Time";
		if (flag2)
		{
			text = "already";
		}
		else if (Try(() => env.SetTimeZoneApi("SE Asia Standard Time")) && env.LiveTimeZoneId() == "SE Asia Standard Time")
		{
			flag2 = true;
			text = "api";
		}
		else if (Try(() => env.SetTimeZoneTzutil("SE Asia Standard Time")) && env.LiveTimeZoneId() == "SE Asia Standard Time")
		{
			flag2 = true;
			text = "tzutil";
		}
		else if (Try(() => env.SetTimeZoneRegistry("SE Asia Standard Time")) && env.RegistryTimeZoneId() == "SE Asia Standard Time")
		{
			flag2 = true;
			text = "registry";
			flag = env.LiveTimeZoneId() != "SE Asia Standard Time";
		}
		(DateTime, string)? tuple = SafeNet(env);
		double? num = (tuple.HasValue ? new double?((env.UtcNow - tuple.Value.Item1).TotalSeconds) : ((double?)null));
		try
		{
			env.EnsureTimeService();
		}
		catch
		{
		}
		(DateTime, string)? tuple2 = SafeNet(env) ?? tuple;
		double? num2 = null;
		double? driftAfter = null;
		string text2 = tuple2?.Item2 ?? "";
		bool flag3 = false;
		bool flag4 = false;
		if (tuple2.HasValue)
		{
			num2 = (env.UtcNow - tuple2.Value.Item1).TotalSeconds;
			if (Math.Abs(num2.Value) <= 2.0)
			{
				flag3 = true;
				driftAfter = num2;
				if (num.HasValue)
				{
					double valueOrDefault = num.GetValueOrDefault();
					if (Math.Abs(valueOrDefault) > 2.0)
					{
						num2 = valueOrDefault;
					}
				}
			}
			else
			{
				_ = env.UtcNow;
				DateTime target = tuple2.Value.Item1;
				if (Try(() => env.SetSystemUtc(target)))
				{
					(DateTime, string)? tuple3 = SafeNet(env);
					driftAfter = (tuple3.HasValue ? new double?((env.UtcNow - tuple3.Value.Item1).TotalSeconds) : ((double?)null));
					flag3 = driftAfter.HasValue && Math.Abs(driftAfter.Value) <= 6.0;
					flag4 = !flag3;
				}
				else
				{
					flag4 = true;
				}
			}
		}
		string text3 = TzText(text, vi: true);
		string text4 = TzText(text, vi: false);
		if (!flag2)
		{
			return new VnTimeOutcome(NewPcState.Failed, "Không đổi được múi giờ: Windows từ chối cả 3 cách (API, tzutil, registry) — có thể bị chính sách quản lý chặn" + ClockTail(flag3, tuple2, num2, vi: true), "Could not change the time zone: Windows refused all 3 methods (API, tzutil, registry) — possibly blocked by a management policy" + ClockTail(flag3, tuple2, num2, vi: false), TimeZoneOk: false, text, num2, driftAfter, text2);
		}
		if (!tuple2.HasValue)
		{
			return new VnTimeOutcome(NewPcState.Failed, text3 + " · không lấy được giờ chuẩn từ mạng (NTP, HTTP, HTTPS đều lỗi) — kiểm tra mạng rồi bấm Thử lại", text4 + " · could not get the correct time from the network (NTP, HTTP, HTTPS all failed) — check the network, then Retry", TimeZoneOk: true, text, null, null, "");
		}
		if (flag4)
		{
			return new VnTimeOutcome(NewPcState.Failed, text3 + " · đồng hồ lệch " + Fmt(num2) + " giây, không đặt lại được giờ máy", text4 + " · the clock is " + Fmt(num2) + " s off and could not be corrected", TimeZoneOk: true, text, num2, driftAfter, text2);
		}
		string text5 = ((Math.Abs(num2.Value) <= 2.0) ? $"giờ đã chuẩn (lệch {Fmt(num2)} giây so với {text2})" : ("đã chỉnh đồng hồ lệch " + Fmt(num2) + " giây theo " + text2));
		string text6 = ((Math.Abs(num2.Value) <= 2.0) ? $"clock already correct ({Fmt(num2)} s off vs {text2})" : ("corrected a " + Fmt(num2) + " s clock error from " + text2));
		if (flag)
		{
			return new VnTimeOutcome(NewPcState.NeedsReboot, text3 + " · " + text5 + " — khởi động lại để múi giờ có hiệu lực", text4 + " · " + text6 + " — restart for the time zone to take effect", TimeZoneOk: true, text, num2, driftAfter, text2);
		}
		return new VnTimeOutcome(NewPcState.Success, text3 + " · " + text5, text4 + " · " + text6, TimeZoneOk: true, text, num2, driftAfter, text2);
	}

	private static string TzText(string method, bool vi)
	{
		if (!(method == "already"))
		{
			if (method == "registry")
			{
				return vi ? "Đã ghi múi giờ UTC+07:00 vào registry (Windows chặn đổi trực tiếp)" : "Wrote the UTC+07:00 time zone to the registry (Windows blocked a direct change)";
			}
			return vi ? "Đã đặt múi giờ UTC+07:00 (Hà Nội)" : "Set the time zone to UTC+07:00 (Hanoi)";
		}
		return vi ? "Múi giờ đã là UTC+07:00" : "Time zone already UTC+07:00";
	}

	private static string ClockTail(bool clockOk, (DateTime Utc, string Source)? net, double? before, bool vi)
	{
		if (net.HasValue)
		{
			if (!clockOk)
			{
				if (!vi)
				{
					return " · clock " + Fmt(before) + " s off";
				}
				return " · đồng hồ lệch " + Fmt(before) + " giây";
			}
			if (!vi)
			{
				return " · UTC clock is correct";
			}
			return " · giờ UTC đã chuẩn";
		}
		return "";
	}

	private static string Fmt(double? s)
	{
		if (s.HasValue)
		{
			return Math.Abs(s.Value).ToString((Math.Abs(s.Value) >= 100.0) ? "0" : "0.#", CultureInfo.InvariantCulture);
		}
		return "?";
	}

	private static (DateTime Utc, string Source)? SafeNet(IVnTimeEnv env)
	{
		try
		{
			(DateTime, string)? tuple = env.NetworkUtc();
			return (tuple.HasValue && Plausible(tuple.Value.Item1)) ? tuple : (((DateTime, string)?)null);
		}
		catch
		{
			return null;
		}
	}

	private static bool Try(Func<bool> f)
	{
		try
		{
			return f();
		}
		catch
		{
			return false;
		}
	}
}
