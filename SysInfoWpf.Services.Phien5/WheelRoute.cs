using System;

namespace SysInfoWpf.Services.Phien5;

internal static class WheelRoute
{
	public static int Notches(int delta)
	{
		if (delta != 0)
		{
			return Math.Max(1, (int)Math.Round((double)Math.Abs(delta) / 120.0));
		}
		return 0;
	}

	public static bool CanScroll(bool verticalDisabled, double scrollable, double offset, int delta)
	{
		if (!verticalDisabled && delta != 0 && scrollable > 0.5)
		{
			if (delta <= 0)
			{
				return offset < scrollable - 0.01;
			}
			return offset > 0.01;
		}
		return false;
	}
}
