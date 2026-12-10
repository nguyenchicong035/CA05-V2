using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

internal static class AvailabilityFetchPolicy
{
	public const int FreshSec = 300;

	public const int FirstRetrySec = 60;

	public const int MaxBackoffSec = 3600;

	public static int WaitSec(int fails, int retryAfterSec, int jitterSec)
	{
		return ((fails <= 0) ? 300 : Math.Max(Math.Min(retryAfterSec, 3600), Math.Min(3600, 60 << Math.Min(fails - 1, 6)))) + Math.Max(0, jitterSec);
	}

	public static bool Due(long now, long at, int waitSec)
	{
		if (at > 0 && now >= at)
		{
			return now - at >= Math.Clamp(waitSec, 0, 3660);
		}
		return true;
	}

	public static string FormatMeta(string etag, long at, int waitSec, int fails)
	{
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		InlineArray4<string> buffer = default;
		buffer[0] = (etag ?? "").Replace("\n", "").Replace("\r", "");
		buffer[1] = at.ToString(invariantCulture);
		buffer[2] = waitSec.ToString(invariantCulture);
		buffer[3] = fails.ToString(invariantCulture);
		return string.Join("\n", (ReadOnlySpan<string?>)buffer);
	}

	public static (string Etag, long At, int WaitSec, int Fails) ParseMeta(string text)
	{
		string[] array = (text ?? "").Split('\n');
		long result;
		int result2;
		int result3;
		return (Etag: (array[0].Trim().Length < 200) ? array[0].Trim() : "", At: (array.Length > 1 && long.TryParse(array[1].Trim(), out result)) ? result : 0, WaitSec: (array.Length > 2 && int.TryParse(array[2].Trim(), out result2)) ? result2 : 0, Fails: (array.Length > 3 && int.TryParse(array[3].Trim(), out result3)) ? Math.Clamp(result3, 0, 1000) : 0);
	}
}
