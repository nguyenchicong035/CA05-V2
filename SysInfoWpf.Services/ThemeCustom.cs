using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace SysInfoWpf.Services;

public static class ThemeCustom
{
	public static readonly string[] AccentPresets = new string[12]
	{
		"#2563EB", "#0EA5E9", "#14B8A6", "#22C55E", "#84CC16", "#F59E0B", "#F97316", "#EF4444", "#EC4899", "#A855F7",
		"#6366F1", "#64748B"
	};

	public static readonly string[] LightBg = new string[7] { "#F3F5F9", "#FFFFFF", "#F5F5F4", "#FDF6E3", "#EEF2FF", "#ECFDF5", "#FFF1F2" };

	public static readonly string[] DarkBg = new string[7] { "#0F172A", "#111111", "#1E1E1E", "#0B1020", "#1A1625", "#0D1117", "#1C1917" };

	public static readonly string[] LightSurface = new string[6] { "#FFFFFF", "#FAFAF9", "#F8FAFC", "#FFFBEB", "#F5F3FF", "#F0FDF4" };

	public static readonly string[] DarkSurface = new string[6] { "#1E293B", "#1F1F1F", "#252526", "#161B22", "#2A2438", "#292524" };

	public static readonly string[] LightText = new string[5] { "#0F172A", "#111827", "#1F2937", "#3F3F46", "#422006" };

	public static readonly string[] DarkText = new string[5] { "#E2E8F0", "#F5F5F5", "#E6EDF3", "#ECEFF4", "#FDE68A" };

	public static bool TryHex(string s, out string hex)
	{
		hex = null;
		if (string.IsNullOrWhiteSpace(s))
		{
			return false;
		}
		s = s.Trim().TrimStart('#');
		if (s.Length == 3)
		{
			InlineArray6<object> buffer = default;
			buffer[0] = s[0];
			buffer[1] = s[0];
			buffer[2] = s[1];
			buffer[3] = s[1];
			buffer[4] = s[2];
			buffer[5] = s[2];
			s = string.Concat((ReadOnlySpan<object?>)buffer);
		}
		if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var _))
		{
			return false;
		}
		hex = "#" + s.ToUpperInvariant();
		return true;
	}

	private static (int R, int G, int B) Rgb(string hex)
	{
		if (!TryHex(hex, out var hex2))
		{
			hex2 = "#808080";
		}
		int num = int.Parse(hex2.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		return (R: (num >> 16) & 0xFF, G: (num >> 8) & 0xFF, B: num & 0xFF);
	}

	public static string Mix(string a, string b, double t)
	{
		(int, int, int) tuple = Rgb(a);
		(int, int, int) tuple2 = Rgb(b);
		return $"#{M(tuple.Item1, tuple2.Item1):X2}{M(tuple.Item2, tuple2.Item2):X2}{M(tuple.Item3, tuple2.Item3):X2}";
		int M(int p, int q)
		{
			return (int)Math.Round((double)p + (double)(q - p) * Math.Clamp(t, 0.0, 1.0));
		}
	}

	public static double Luma(string hex)
	{
		(int, int, int) tuple = Rgb(hex);
		return (0.2126 * (double)tuple.Item1 + 0.7152 * (double)tuple.Item2 + 0.0722 * (double)tuple.Item3) / 255.0;
	}

	public static string[] Core(CustomColors c)
	{
		if (c == null)
		{
			c = new CustomColors();
		}
		CustomColors customColors = CustomColors.Defaults(c.Dark);
		string text = (TryHex(c.Background, out var hex) ? hex : customColors.Background);
		string text2 = (TryHex(c.Surface, out var hex2) ? hex2 : customColors.Surface);
		string text3 = (TryHex(c.Text, out var hex3) ? hex3 : customColors.Text);
		string text4 = (TryHex(c.Accent, out var hex4) ? hex4 : customColors.Accent);
		string text5 = (c.Dark ? Mix(text4, "#FFFFFF", 0.3) : Mix(text4, "#000000", 0.25));
		return new string[13]
		{
			text,
			text2,
			Mix(text2, text3, 0.04),
			Mix(text, text3, c.Dark ? 0.015 : 0.03),
			Mix(text2, text3, c.Dark ? 0.16 : 0.13),
			text3,
			Mix(text3, text, 0.38),
			Mix(text3, text, 0.6),
			text4,
			text5,
			Mix(text2, text4, c.Dark ? 0.24 : 0.12),
			Mix(text2, text3, 0.06),
			Mix(text2, text4, c.Dark ? 0.3 : 0.18)
		};
	}

	public static string Serialize(CustomColors c)
	{
		InlineArray5<string> buffer = default;
		buffer[0] = (c.Dark ? "dark" : "light");
		buffer[1] = c.Accent;
		buffer[2] = c.Background;
		buffer[3] = c.Surface;
		buffer[4] = c.Text;
		return string.Join("|", (ReadOnlySpan<string?>)buffer);
	}

	public static CustomColors Parse(string s)
	{
		string[] array = (s ?? "").Trim().Split('|');
		if (array.Length != 5)
		{
			return new CustomColors();
		}
		bool dark = array[0] == "dark";
		CustomColors customColors = CustomColors.Defaults(dark);
		string hex;
		string hex2;
		string hex3;
		string hex4;
		return new CustomColors
		{
			Dark = dark,
			Accent = (TryHex(array[1], out hex) ? hex : customColors.Accent),
			Background = (TryHex(array[2], out hex2) ? hex2 : customColors.Background),
			Surface = (TryHex(array[3], out hex3) ? hex3 : customColors.Surface),
			Text = (TryHex(array[4], out hex4) ? hex4 : customColors.Text)
		};
	}
}
