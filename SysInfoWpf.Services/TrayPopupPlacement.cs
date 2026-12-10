using System;

namespace SysInfoWpf.Services;

public static class TrayPopupPlacement
{
	public static TaskbarEdge EdgeOf(Box taskbar, Box monitor)
	{
		if (taskbar.Width >= taskbar.Height)
		{
			if (!(taskbar.Top + taskbar.Height / 2.0 < monitor.Top + monitor.Height / 2.0))
			{
				return TaskbarEdge.Bottom;
			}
			return TaskbarEdge.Top;
		}
		if (!(taskbar.Left + taskbar.Width / 2.0 < monitor.Left + monitor.Width / 2.0))
		{
			return TaskbarEdge.Right;
		}
		return TaskbarEdge.Left;
	}

	public static TaskbarEdge EdgeFromAnchor(Box anchor, Box work)
	{
		double num = anchor.Left + anchor.Width / 2.0;
		double num2 = anchor.Top + anchor.Height / 2.0;
		if (num2 >= work.Bottom)
		{
			return TaskbarEdge.Bottom;
		}
		if (num2 <= work.Top)
		{
			return TaskbarEdge.Top;
		}
		if (num <= work.Left)
		{
			return TaskbarEdge.Left;
		}
		if (num >= work.Right)
		{
			return TaskbarEdge.Right;
		}
		if (!(num2 < work.Top + work.Height / 2.0))
		{
			return TaskbarEdge.Bottom;
		}
		return TaskbarEdge.Top;
	}

	public static (double X, double Y) Place(Box anchor, Box work, double width, double height, TaskbarEdge edge, double gap, double margin, bool alignRight = false)
	{
		double v;
		double v2;
		switch (edge)
		{
		case TaskbarEdge.Top:
			v = (alignRight ? (anchor.Right - width) : (anchor.Left + (anchor.Width - width) / 2.0));
			v2 = anchor.Bottom + gap;
			break;
		case TaskbarEdge.Left:
			v = anchor.Right + gap;
			v2 = anchor.Bottom - height;
			break;
		case TaskbarEdge.Right:
			v = anchor.Left - gap - width;
			v2 = anchor.Bottom - height;
			break;
		default:
			v = (alignRight ? (anchor.Right - width) : (anchor.Left + (anchor.Width - width) / 2.0));
			v2 = anchor.Top - gap - height;
			break;
		}
		return (X: Clamp(v, work.Left + margin, work.Right - margin - width), Y: Clamp(v2, work.Top + margin, work.Bottom - margin - height));
	}

	public static double Clamp(double v, double min, double max)
	{
		return Math.Max(min, Math.Min(v, max));
	}

	public static int TrayIconPx(double dpiScale)
	{
		if (!(dpiScale > 0.0))
		{
			dpiScale = 1.0;
		}
		return Math.Max(16, Math.Min(64, (int)Math.Round(16.0 * dpiScale, MidpointRounding.AwayFromZero)));
	}
}
