using System;

namespace SysInfoWpf.Services;

public static class WindowFit
{
	public readonly struct Result(double minW, double minH, double w, double h, double left, double top, bool resized)
	{
		public double MinWidth { get; } = minW;

		public double MinHeight { get; } = minH;

		public double Width { get; } = w;

		public double Height { get; } = h;

		public double Left { get; } = left;

		public double Top { get; } = top;

		public bool Resized { get; } = resized;
	}

	public const double PreferredMinWidth = 900.0;

	public const double PreferredMinHeight = 580.0;

	public const double Share = 0.95;

	public static Result Compute(double waLeft, double waTop, double waWidth, double waHeight, double width, double height, double left, double top, bool center, double prefMinW = 900.0, double prefMinH = 580.0, double share = 0.95)
	{
		if (!(share > 0.0) || !(share <= 1.0))
		{
			share = 0.95;
		}
		if (!(waWidth > 0.0) || !(waHeight > 0.0))
		{
			return new Result(prefMinW, prefMinH, width, height, left, top, resized: false);
		}
		double num = Math.Floor(Math.Min(prefMinW, waWidth * share));
		double num2 = Math.Floor(Math.Min(prefMinH, waHeight * share));
		double num3 = ((double.IsNaN(width) || width <= 0.0) ? (waWidth * share) : width);
		double num4 = ((double.IsNaN(height) || height <= 0.0) ? (waHeight * share) : height);
		bool num5 = num3 > waWidth * share || num4 > waHeight * share;
		if (num3 > waWidth * share)
		{
			num3 = Math.Floor(waWidth * share);
		}
		if (num4 > waHeight * share)
		{
			num4 = Math.Floor(waHeight * share);
		}
		num3 = Math.Max(num3, num);
		num4 = Math.Max(num4, num2);
		double num6 = left;
		double num7 = top;
		bool flag = double.IsNaN(num6) || double.IsNaN(num7) || num6 < waLeft || num7 < waTop || num6 + num3 > waLeft + waWidth || num7 + num4 > waTop + waHeight;
		if ((num5 & center) || double.IsNaN(num6) || double.IsNaN(num7))
		{
			num6 = waLeft + (waWidth - num3) / 2.0;
			num7 = waTop + (waHeight - num4) / 2.0;
		}
		else if (flag)
		{
			num6 = Math.Max(waLeft, Math.Min(num6, waLeft + waWidth - num3));
			num7 = Math.Max(waTop, Math.Min(num7, waTop + waHeight - num4));
		}
		bool resized = num5 || Math.Abs(num6 - left) > 0.5 || Math.Abs(num7 - top) > 0.5 || double.IsNaN(left) || double.IsNaN(top);
		return new Result(num, num2, Math.Round(num3), Math.Round(num4), Math.Round(num6), Math.Round(num7), resized);
	}
}
