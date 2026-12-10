using System;

namespace SysInfoWpf.Services;

public static class NetSchedule
{
	public static readonly TimeSpan IdleAfter = TimeSpan.FromMinutes(10L);

	public static bool ShouldPause(bool online, bool essential, long hiddenForMs)
	{
		if (online)
		{
			if (!essential)
			{
				return hiddenForMs >= (long)IdleAfter.TotalMilliseconds;
			}
			return false;
		}
		return true;
	}
}
