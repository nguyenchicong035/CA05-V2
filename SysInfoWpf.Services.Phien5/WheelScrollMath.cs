using System;

namespace SysInfoWpf.Services.Phien5;

internal static class WheelScrollMath
{
	public static double NextOffset(double offset, double scrollable, double viewport, int delta, int wheelLines)
	{
		if (delta == 0)
		{
			return offset;
		}
		double num = Math.Max(1.0, (double)Math.Abs(delta) / 120.0);
		double num2 = ((wheelLines < 0) ? Math.Max(16.0, viewport) : ((double)((wheelLines == 0) ? 3 : wheelLines) * 16.0));
		double val = offset + (double)((delta <= 0) ? 1 : (-1)) * num * num2;
		return Math.Max(0.0, Math.Min(Math.Max(0.0, scrollable), val));
	}
}
