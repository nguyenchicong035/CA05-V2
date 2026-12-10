using System;

namespace SysInfoWpf.Services.SoftwareCenter.Queue;

public static class DockQueueText
{
	public static (string Vi, string En) Elapsed(TimeSpan t)
	{
		if (t < TimeSpan.Zero)
		{
			t = TimeSpan.Zero;
		}
		if (t.TotalHours >= 1.0)
		{
			return (Vi: $"Đã chạy {(int)t.TotalHours} giờ {t.Minutes:00} phút", En: $"Running for {(int)t.TotalHours} h {t.Minutes:00} min");
		}
		if (t.TotalMinutes >= 1.0)
		{
			return (Vi: $"Đã chạy {(int)t.TotalMinutes} phút {t.Seconds:00} giây", En: $"Running for {(int)t.TotalMinutes} min {t.Seconds:00} s");
		}
		return (Vi: $"Đã chạy {t.Seconds} giây", En: $"Running for {t.Seconds} s");
	}

	public static bool KeepWhenCollapsed(bool current, bool failed, bool unverified)
	{
		return current | failed | unverified;
	}
}
