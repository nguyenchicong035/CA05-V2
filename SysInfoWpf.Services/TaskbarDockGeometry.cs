using System;

namespace SysInfoWpf.Services;

public static class TaskbarDockGeometry
{
	public const double MaxDockWidthDip = 320.0;

	public const double MinDockWidthDip = 80.0;

	public static int GapPx(double scale)
	{
		int val = (int)Math.Round(2.0 * scale, MidpointRounding.AwayFromZero);
		return Math.Max(2, Math.Min(4, val));
	}

	public static bool Place(int tbLeft, int tbTop, int tbRight, int tbBottom, bool horiz, int trayEdge, int w, int h, double scale, out int x, out int y)
	{
		int num = GapPx(scale);
		if (horiz)
		{
			x = Math.Max(tbLeft, trayEdge - w - num);
			y = tbTop + (tbBottom - tbTop - h) / 2;
			if (x + w + num > trayEdge)
			{
				return false;
			}
		}
		else
		{
			x = tbLeft + (tbRight - tbLeft - w) / 2;
			y = Math.Max(tbTop, trayEdge - h - num);
			if (y + h + num > trayEdge)
			{
				return false;
			}
		}
		return true;
	}

	public static bool PlaceLeft(int leftBound, int tbTop, int tbBottom, int clusterLeft, int w, int h, double scale, int reservePx, out int x, out int y)
	{
		int num = Math.Max(GapPx(scale), (int)Math.Round(8.0 * scale));
		int num2 = Math.Max(GapPx(scale), (int)Math.Round(10.0 * scale));
		x = leftBound + num;
		y = tbTop + (tbBottom - tbTop - h) / 2;
		if (w > 0 && clusterLeft > leftBound)
		{
			return x + w + num2 + Math.Max(0, reservePx) <= clusterLeft;
		}
		return false;
	}

	public static int MaxFittingWidthPx(int tbLeft, int trayEdge, double scale)
	{
		return trayEdge - tbLeft - GapPx(scale);
	}

	public static int MaxFittingHeightPx(int tbTop, int trayEdge, double scale)
	{
		return trayEdge - tbTop - GapPx(scale);
	}

	public static double CapWidthDip(double desiredDip, double availableDip)
	{
		return Math.Max(0.0, Math.Min(desiredDip, Math.Min(320.0, availableDip)));
	}
}
