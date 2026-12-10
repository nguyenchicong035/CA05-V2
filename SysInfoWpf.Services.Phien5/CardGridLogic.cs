using System;

namespace SysInfoWpf.Services.Phien5;

internal static class CardGridLogic
{
	public enum CardSize
	{
		Large,
		Dense
	}

	public const double MinCell = 212.0;

	public const double Gap = 12.0;

	public const int MaxCols = 6;

	public const double HeroRatio = 0.3125;

	public const double HeroRatioCompact = 0.25;

	public const double DenseEnter = 620.0;

	public const double DenseLeave = 700.0;

	public const string PrefKey = "hub.view";

	public const string GridValue = "grid";

	public const string ListValue = "list";

	public static CardSize SizeFor(double viewportHeight, CardSize current)
	{
		if (double.IsNaN(viewportHeight) || double.IsInfinity(viewportHeight) || viewportHeight <= 0.0)
		{
			return current;
		}
		if (viewportHeight < 620.0)
		{
			return CardSize.Dense;
		}
		if (viewportHeight >= 700.0)
		{
			return CardSize.Large;
		}
		return current;
	}

	public static double CardHeight(CardSize size, double cardWidth, bool compact = false)
	{
		if (size != CardSize.Dense)
		{
			return HeroHeight(cardWidth, compact) + (double)(compact ? 110 : 140);
		}
		return compact ? 104 : 140;
	}

	public static double CellFor(double width, double gap)
	{
		if (!double.IsNaN(width) && !double.IsInfinity(width) && !(width <= 0.0))
		{
			return Math.Max(212.0 + gap, Math.Ceiling(width / 6.0) + 0.5);
		}
		return 212.0 + gap;
	}

	public static bool IsGrid(string pref)
	{
		return !string.Equals((pref ?? "").Trim(), "list", StringComparison.OrdinalIgnoreCase);
	}

	public static string PrefOf(bool grid)
	{
		if (!grid)
		{
			return "list";
		}
		return "grid";
	}

	public static (int Cols, double CardWidth) Columns(double width, double minCell = 212.0, double gap = 12.0, int maxCols = 6)
	{
		if (double.IsNaN(width) || double.IsInfinity(width) || width <= 0.0)
		{
			return (Cols: 1, CardWidth: 0.0);
		}
		int val = (int)Math.Floor((width + gap) / Math.Max(1.0, minCell + gap));
		val = Math.Max(1, Math.Min(Math.Max(1, maxCols), val));
		double val2 = Math.Floor((width - gap * (double)(val - 1)) / (double)val);
		return (Cols: val, CardWidth: Math.Max(0.0, val2));
	}

	public static double HeroHeight(double cardWidth, bool compact = false)
	{
		if (!(cardWidth <= 0.0) && !double.IsNaN(cardWidth) && !double.IsInfinity(cardWidth))
		{
			return Math.Round(cardWidth * (compact ? 0.25 : 0.3125));
		}
		return 0.0;
	}

	public static int Chunk(double viewportHeight, double cardHeight, int cols, int bufferRows = 2)
	{
		cols = Math.Max(1, cols);
		int val = (((viewportHeight > 0.0 && cardHeight > 0.0 && !double.IsInfinity(viewportHeight)) ? ((int)Math.Ceiling(viewportHeight / cardHeight)) : 3) + Math.Max(0, bufferRows)) * cols;
		return Math.Max(cols, Math.Min(48, val));
	}

	public static (byte R, byte G, byte B)? Dominant(byte[] bgra)
	{
		if (bgra == null || bgra.Length < 4)
		{
			return null;
		}
		double[] array = new double[12];
		double[] array2 = new double[12];
		double[] array3 = new double[12];
		double[] array4 = new double[12];
		int num = 0;
		for (int i = 0; i + 3 < bgra.Length; i += 4)
		{
			double num2 = (double)(int)bgra[i + 3] / 255.0;
			if (!(num2 < 0.5))
			{
				byte b = bgra[i];
				byte b2 = bgra[i + 1];
				byte b3 = bgra[i + 2];
				var (num3, num4, num5) = ToHsl(b3, b2, b);
				if (!(num4 < 0.22) && !(num5 < 0.12) && !(num5 > 0.92))
				{
					int num6 = Math.Min(11, (int)(num3 / 360.0 * 12.0));
					double num7 = num4 * num2 * (1.0 - Math.Abs(num5 - 0.5));
					array[num6] += num7;
					array2[num6] += (double)(int)b3 * num7;
					array3[num6] += (double)(int)b2 * num7;
					array4[num6] += (double)(int)b * num7;
					num++;
				}
			}
		}
		if (num == 0)
		{
			return null;
		}
		int num8 = 0;
		for (int j = 1; j < 12; j++)
		{
			if (array[j] > array[num8])
			{
				num8 = j;
			}
		}
		if (array[num8] <= 0.0)
		{
			return null;
		}
		return ((byte)Math.Round(array2[num8] / array[num8]), (byte)Math.Round(array3[num8] / array[num8]), (byte)Math.Round(array4[num8] / array[num8]));
	}

	public static (byte R, byte G, byte B) HeroTint(byte r, byte g, byte b, bool dark)
	{
		var (h, val, _) = ToHsl(r, g, b);
		var (c, c2, c3) = FromHsl(h, Math.Min(0.85, Math.Max(0.35, val)), 0.5);
		double keep;
		double bas;
		double bas2;
		double bas3;
		if (!dark)
		{
			double num = 255.0;
			double num2 = 255.0;
			double num3 = 0.84;
			keep = num3;
			bas = num2;
			bas2 = num;
			bas3 = 255.0;
		}
		else
		{
			double num3 = 42.0;
			double num2 = 48.0;
			double num = 0.78;
			keep = num;
			bas = num2;
			bas2 = num3;
			bas3 = 38.0;
		}
		return (R: Mix(c, bas3), G: Mix(c2, bas2), B: Mix(c3, bas));
		byte Mix(byte b2, double num4)
		{
			return (byte)Math.Round(num4 * keep + (double)(int)b2 * (1.0 - keep));
		}
	}

	public static (byte R, byte G, byte B) KeyColor(string key)
	{
		uint num = 2166136261u;
		string text = (key ?? "").ToLowerInvariant();
		foreach (char c in text)
		{
			num ^= c;
			num *= 16777619;
		}
		return FromHsl((double)(num % 12) * 30.0 + 12.0, 0.6, 0.5);
	}

	public static (double H, double S, double L) ToHsl(byte r, byte g, byte b)
	{
		double num = (double)(int)r / 255.0;
		double num2 = (double)(int)g / 255.0;
		double num3 = (double)(int)b / 255.0;
		double num4 = Math.Max(num, Math.Max(num2, num3));
		double num5 = Math.Min(num, Math.Min(num2, num3));
		double num6 = (num4 + num5) / 2.0;
		double num7 = num4 - num5;
		if (num7 < 1E-09)
		{
			return (H: 0.0, S: 0.0, L: num6);
		}
		double item = ((num6 > 0.5) ? (num7 / (2.0 - num4 - num5)) : (num7 / (num4 + num5)));
		return (H: ((num4 == num) ? ((num2 - num3) / num7 + (double)((num2 < num3) ? 6 : 0)) : ((num4 == num2) ? ((num3 - num) / num7 + 2.0) : ((num - num2) / num7 + 4.0))) * 60.0, S: item, L: num6);
	}

	public static (byte R, byte G, byte B) FromHsl(double h, double s, double l)
	{
		h = (h % 360.0 + 360.0) % 360.0 / 360.0;
		if (s <= 0.0)
		{
			byte b = (byte)Math.Round(l * 255.0);
			byte b2 = b;
			return (R: b, G: b2, B: b2);
		}
		double num = ((l < 0.5) ? (l * (1.0 + s)) : (l + s - l * s));
		double p = 2.0 * l - num;
		return (R: (byte)Math.Round(T(p, num, h + 1.0 / 3.0) * 255.0), G: (byte)Math.Round(T(p, num, h) * 255.0), B: (byte)Math.Round(T(p, num, h - 1.0 / 3.0) * 255.0));
		static double T(double num2, double q, double t)
		{
			if (t < 0.0)
			{
				t++;
			}
			if (t > 1.0)
			{
				t--;
			}
			if (!(t < 1.0 / 6.0))
			{
				if (!(t < 0.5))
				{
					if (!(t < 2.0 / 3.0))
					{
						return num2;
					}
					return num2 + (q - num2) * (2.0 / 3.0 - t) * 6.0;
				}
				return q;
			}
			return num2 + (q - num2) * 6.0 * t;
		}
	}
}
