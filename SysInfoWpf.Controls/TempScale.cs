using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows.Media;
using SysInfoWpf.Services;

namespace SysInfoWpf.Controls;

public static class TempScale
{
	public const double CoolBelow = 50.0;

	public const double WarnFrom = 95.0;

	public const double HotFrom = 95.0;

	[CompilerGenerated]
	private static Color Cool__BackingField;

	[CompilerGenerated]
	private static Color Normal__BackingField;

	[CompilerGenerated]
	private static Color Warm__BackingField;

	[CompilerGenerated]
	private static Color Hot__BackingField;

	private static Brush BCool;

	private static Brush BNormal;

	private static Brush BWarm;

	private static Brush BHot;

	private static readonly Regex Rx;

	public static Color Cool
	{
		[CompilerGenerated]
		get
		{
			return Cool__BackingField;
		}
		[CompilerGenerated]
		private set
		{
			Cool__BackingField = value;
		}
	}

	public static Color Normal
	{
		[CompilerGenerated]
		get
		{
			return Normal__BackingField;
		}
		[CompilerGenerated]
		private set
		{
			Normal__BackingField = value;
		}
	}

	public static Color Warm
	{
		[CompilerGenerated]
		get
		{
			return Warm__BackingField;
		}
		[CompilerGenerated]
		private set
		{
			Warm__BackingField = value;
		}
	}

	public static Color Hot
	{
		[CompilerGenerated]
		get
		{
			return Hot__BackingField;
		}
		[CompilerGenerated]
		private set
		{
			Hot__BackingField = value;
		}
	}

	public static bool IsThresholdName(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}
		string[] array = new string[7] { "Distance", "Critical", "Limit", "Threshold", "TjMax", "Warning", "Resolution" };
		foreach (string value in array)
		{
			if (name.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return true;
			}
		}
		return false;
	}

	private static Brush Fz(Color c)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(c);
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	static TempScale()
	{
		Cool__BackingField = Color.FromRgb(5, 150, 105);
		Normal__BackingField = Color.FromRgb(8, 145, 178);
		Warm__BackingField = Color.FromRgb(217, 119, 6);
		Hot__BackingField = Color.FromRgb(220, 38, 38);
		Rx = new Regex("^\\s*(-?\\d+(?:[.,]\\d+)?)\\s*°\\s*C\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
		Rebuild();
		ThemeManager.Changed += Rebuild;
	}

	private static void Rebuild()
	{
		Cool = ThemeManager.ColorOf("TempCoolBrush", Cool);
		Normal = ThemeManager.ColorOf("TempNormalBrush", Normal);
		Warm = ThemeManager.ColorOf("TempWarnBrush", Warm);
		Hot = ThemeManager.ColorOf("TempHotBrush", Hot);
		BCool = Fz(Cool);
		BNormal = Fz(Normal);
		BWarm = Fz(Warm);
		BHot = Fz(Hot);
	}

	public static string Level(double c)
	{
		if (!(c >= 95.0))
		{
			if (!(c >= 95.0))
			{
				if (!(c >= 50.0))
				{
					return "Cool";
				}
				return "Norm";
			}
			return "Warn";
		}
		return "Hot";
	}

	public static Color ColorOf(double c)
	{
		if (!(c >= 95.0))
		{
			if (!(c >= 95.0))
			{
				if (!(c >= 50.0))
				{
					return Cool;
				}
				return Normal;
			}
			return Warm;
		}
		return Hot;
	}

	public static Brush BrushOf(double c)
	{
		if (!(c >= 95.0))
		{
			if (!(c >= 95.0))
			{
				if (!(c >= 50.0))
				{
					return BCool;
				}
				return BNormal;
			}
			return BWarm;
		}
		return BHot;
	}

	public static bool TryParse(string s, out double celsius)
	{
		celsius = 0.0;
		if (string.IsNullOrEmpty(s))
		{
			return false;
		}
		Match match = Rx.Match(s);
		if (match.Success)
		{
			return double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out celsius);
		}
		return false;
	}
}
