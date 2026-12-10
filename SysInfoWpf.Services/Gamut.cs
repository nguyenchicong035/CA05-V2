using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class Gamut
{
	public static readonly (double X, double Y)[] SRgb = new (double, double)[3]
	{
		(0.64, 0.33),
		(0.3, 0.6),
		(0.15, 0.06)
	};

	public static readonly (double X, double Y)[] P3 = new (double, double)[3]
	{
		(0.68, 0.32),
		(0.265, 0.69),
		(0.15, 0.06)
	};

	public static readonly (double X, double Y)[] AdobeRgb = new (double, double)[3]
	{
		(0.64, 0.33),
		(0.21, 0.71),
		(0.15, 0.06)
	};

	public static readonly (double X, double Y)[] Ntsc = new (double, double)[3]
	{
		(0.67, 0.33),
		(0.21, 0.71),
		(0.14, 0.08)
	};

	public static bool Conflicts(string dbText, int edidSrgb, int edidNtsc, int tol = 15)
	{
		int? num = PercentOf(dbText, "sRGB");
		if (num.HasValue)
		{
			return Math.Abs(num.Value - edidSrgb) > tol;
		}
		num = PercentOf(dbText, "NTSC");
		if (num.HasValue)
		{
			return Math.Abs(num.Value - edidNtsc) > tol;
		}
		return false;
	}

	public static int? PercentOf(string text, string space)
	{
		Match match = Regex.Match(text ?? "", "(\\d{1,3}(?:[.,]\\d+)?)\\s*%\\s*" + space, RegexOptions.IgnoreCase);
		if (!match.Success || !double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return (int)Math.Round(result);
	}

	private static double SignedArea(IList<(double X, double Y)> p)
	{
		double num = 0.0;
		for (int i = 0; i < p.Count; i++)
		{
			int index = (i + 1) % p.Count;
			num += p[i].X * p[index].Y - p[index].X * p[i].Y;
		}
		return num / 2.0;
	}

	private static List<(double X, double Y)> Ccw(IEnumerable<(double X, double Y)> src)
	{
		List<(double, double)> list = new List<(double, double)>(src);
		if (SignedArea(list) < 0.0)
		{
			list.Reverse();
		}
		return list;
	}

	private static double Side((double X, double Y) a, (double X, double Y) b, (double X, double Y) p)
	{
		return (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
	}

	private static (double X, double Y) Inter((double X, double Y) a, (double X, double Y) b, (double X, double Y) p, (double X, double Y) q)
	{
		double num = (p.X - q.X) * (a.Y - b.Y) - (p.Y - q.Y) * (a.X - b.X);
		if (Math.Abs(num) < 1E-12)
		{
			return q;
		}
		double num2 = ((p.X - a.X) * (a.Y - b.Y) - (p.Y - a.Y) * (a.X - b.X)) / num;
		return (X: p.X + num2 * (q.X - p.X), Y: p.Y + num2 * (q.Y - p.Y));
	}

	private static List<(double X, double Y)> Clip(List<(double X, double Y)> subj, List<(double X, double Y)> clip)
	{
		List<(double, double)> list = new List<(double, double)>(subj);
		for (int i = 0; i < clip.Count; i++)
		{
			(double, double) a = clip[i];
			(double, double) b = clip[(i + 1) % clip.Count];
			List<(double, double)> list2 = list;
			list = new List<(double, double)>();
			if (list2.Count == 0)
			{
				break;
			}
			for (int j = 0; j < list2.Count; j++)
			{
				(double, double) tuple = list2[j];
				(double, double) tuple2 = list2[(j + 1) % list2.Count];
				double num = Side(a, b, tuple);
				double num2 = Side(a, b, tuple2);
				if (num >= 0.0)
				{
					list.Add(tuple);
				}
				if ((num >= 0.0 && num2 < 0.0) || (num < 0.0 && num2 >= 0.0))
				{
					list.Add(Inter(a, b, tuple, tuple2));
				}
			}
		}
		return list;
	}

	public static int Cover((double X, double Y)[] tri, (double X, double Y)[] reference)
	{
		List<(double X, double Y)> subj = Ccw(tri);
		List<(double, double)> list = Ccw(reference);
		List<(double, double)> list2 = Clip(subj, list);
		if (list2.Count < 3)
		{
			return 0;
		}
		double num = Math.Abs(SignedArea(list));
		if (num <= 0.0)
		{
			return 0;
		}
		return (int)Math.Round(Math.Abs(SignedArea(list2)) * 100.0 / num);
	}
}
