using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public static class SplineMath
{
	public struct Seg
	{
		public double C1X;

		public double C1Y;

		public double C2X;

		public double C2Y;

		public double X;

		public double Y;
	}

	public static List<Seg> Segments(IReadOnlyList<double> xs, IReadOnlyList<double> ys, double minY, double maxY, double tension = 1.0)
	{
		List<Seg> list = new List<Seg>();
		int num = Math.Min(xs?.Count ?? 0, ys?.Count ?? 0);
		if (num < 2)
		{
			return list;
		}
		double num2 = Math.Max(0.0, Math.Min(1.0, tension)) / 6.0;
		double a = Math.Min(minY, maxY);
		double b = Math.Max(minY, maxY);
		for (int i = 0; i < num - 1; i++)
		{
			int index = Math.Max(i - 1, 0);
			int index2 = Math.Min(i + 2, num - 1);
			double num3 = xs[i];
			double num4 = ys[i];
			double num5 = xs[i + 1];
			double num6 = ys[i + 1];
			double v = num3 + (num5 - xs[index]) * num2;
			double v2 = num4 + (num6 - ys[index]) * num2;
			double v3 = num5 - (xs[index2] - num3) * num2;
			double v4 = num6 - (ys[index2] - num4) * num2;
			v = Clamp(v, Math.Min(num3, num5), Math.Max(num3, num5));
			v3 = Clamp(v3, Math.Min(num3, num5), Math.Max(num3, num5));
			v2 = Clamp(v2, a, b);
			v4 = Clamp(v4, a, b);
			list.Add(new Seg
			{
				C1X = v,
				C1Y = v2,
				C2X = v3,
				C2Y = v4,
				X = num5,
				Y = num6
			});
		}
		return list;
	}

	private static double Clamp(double v, double a, double b)
	{
		if (!(v < a))
		{
			if (!(v > b))
			{
				return v;
			}
			return b;
		}
		return a;
	}
}
