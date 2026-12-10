using System;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public static class DownloadRetry
{
	public const int MaxRetries = 3;

	public static bool ShouldRetry(int attempt, bool networkDrop, bool progressed)
	{
		if ((networkDrop & progressed) && attempt >= 0)
		{
			return attempt < 3;
		}
		return false;
	}

	public static TimeSpan Delay(int attempt)
	{
		return TimeSpan.FromSeconds(2 << Math.Clamp(attempt, 0, 4));
	}
}
