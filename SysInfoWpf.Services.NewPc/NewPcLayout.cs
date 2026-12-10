using System;

namespace SysInfoWpf.Services.NewPc;

public static class NewPcLayout
{
	public static double FlyoutShift(double anchorX, double width, double hostWidth)
	{
		double num = anchorX + width - (hostWidth - 8.0);
		if (!(num <= 0.0))
		{
			return 0.0 - Math.Min(num, Math.Max(0.0, anchorX));
		}
		return 0.0;
	}
}
