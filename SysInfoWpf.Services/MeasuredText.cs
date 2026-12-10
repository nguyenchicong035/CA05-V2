using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class MeasuredText
{
	public const string Dash = "—";

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static readonly Regex RxInvDecimal = new Regex("(?<![\\d.,])(\\d+)\\.(\\d+)(?![\\d.,])", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static string UiNum(double v, string format)
	{
		return UiNum(v, format, LanguageManager.Culture);
	}

	public static string UiNum(double v, string format, CultureInfo culture)
	{
		return v.ToString(format, culture ?? Inv);
	}

	public static string UiDecimals(string s)
	{
		return UiDecimals(s, LanguageManager.Culture);
	}

	public static string UiDecimals(string s, CultureInfo culture)
	{
		if (string.IsNullOrEmpty(s))
		{
			return s ?? "";
		}
		string dec = (culture ?? Inv).NumberFormat.NumberDecimalSeparator;
		if (dec == ".")
		{
			return s;
		}
		return RxInvDecimal.Replace(s, (Match m) => m.Groups[1].Value + dec + m.Groups[2].Value);
	}

	public static string HudPercent(double v)
	{
		if (!double.IsNaN(v) && !double.IsInfinity(v) && !(v < 0.0))
		{
			return Math.Round(Math.Min(100.0, v)).ToString("0", Inv) + "%";
		}
		return "—";
	}

	public static string SmartHealthLabel(double? pct, bool en)
	{
		if (!pct.HasValue)
		{
			if (!en)
			{
				return "Chỉ số S.M.A.R.T. ghi nhận";
			}
			return "SMART Status";
		}
		if (en)
		{
			return $"SMART Status ({pct.Value:0}%)";
		}
		return $"Chỉ số S.M.A.R.T. ghi nhận ({pct.Value:0}%)";
	}

	public static bool IsEstimate(string val)
	{
		if (string.IsNullOrWhiteSpace(val))
		{
			return false;
		}
		if (!val.TrimStart().StartsWith("~", StringComparison.Ordinal) && val.IndexOf("Phỏng đoán", StringComparison.OrdinalIgnoreCase) < 0 && val.IndexOf("ước tính", StringComparison.OrdinalIgnoreCase) < 0 && val.IndexOf("Estimate", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return val.IndexOf("Guess", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	public static bool IsEstimateMarker(string val)
	{
		if (string.IsNullOrWhiteSpace(val))
		{
			return false;
		}
		string text = val.TrimStart();
		if (text[0] == '≈' || text[0] == '~')
		{
			return true;
		}
		if (val.IndexOf("phỏng đoán", StringComparison.OrdinalIgnoreCase) < 0 && val.IndexOf("giả định", StringComparison.OrdinalIgnoreCase) < 0 && val.IndexOf("ước tính", StringComparison.OrdinalIgnoreCase) < 0 && val.IndexOf("ước lượng", StringComparison.OrdinalIgnoreCase) < 0 && val.IndexOf("estimate", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return val.IndexOf("assumed", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	public static string NitsVerdictLabel(string val, double? nits)
	{
		if (!nits.HasValue)
		{
			return "Độ sáng tối đa";
		}
		string text = ((nits.Value >= 400.0) ? $"Độ sáng cao ({nits.Value:0} nits)" : $"Độ sáng tiêu chuẩn ({nits.Value:0} nits)");
		if (!IsEstimate(val))
		{
			return text;
		}
		return "Phỏng đoán: " + text;
	}

	public static string IgpuClockText(double? boostMhz)
	{
		return IgpuClockText(boostMhz, LanguageManager.Culture);
	}

	public static string IgpuClockText(double? boostMhz, CultureInfo culture)
	{
		if (!boostMhz.HasValue || !(boostMhz.Value > 0.0))
		{
			return "Không đọc được";
		}
		return "Tối đa " + boostMhz.Value.ToString("N0", culture ?? Inv) + " MHz";
	}

	public static bool BclkMeasured(int? busMhz)
	{
		if (busMhz.HasValue && busMhz.Value >= 90)
		{
			return busMhz.Value <= 110;
		}
		return false;
	}

	public static string MsrTurboSourceText(bool bclkMeasured)
	{
		if (!bclkMeasured)
		{
			return "đọc từ MSR 0x1AD x BCLK 100 MHz (giả định)";
		}
		return "đọc từ MSR 0x1AD x BCLK";
	}

	public static string TjMaxText(int tjMax, bool measured)
	{
		if (!measured)
		{
			return "TjMax ~" + tjMax.ToString(Inv) + " °C (mặc định)";
		}
		return "TjMax " + tjMax.ToString(Inv) + " °C";
	}

	public static string KbToGbOrNa(double? kb)
	{
		if (!kb.HasValue || !(kb.Value > 0.0))
		{
			return "N/A";
		}
		return (kb.Value / 1048576.0).ToString("N1", Inv) + " GB";
	}

	public static string RamTypeSpeed(string type, long speedMts)
	{
		string text = (type ?? "").Trim();
		if (speedMts <= 0)
		{
			return text;
		}
		if (text.Length <= 0)
		{
			return speedMts.ToString(Inv) + " MT/s";
		}
		return text + "-" + speedMts.ToString(Inv);
	}

	public static string CpuTempSourceLine(int tier, string source, string detail)
	{
		if (tier == 3 && string.Equals(source, "Dell WMI", StringComparison.Ordinal))
		{
			return "CPU Core (Dell Sensor)";
		}
		if (tier == 3 && string.Equals(source, "ACPI Zone", StringComparison.Ordinal))
		{
			return "CPU • ACPI Thermal Zone";
		}
		if (tier == 1)
		{
			return "CPU Core";
		}
		return "CPU • " + detail;
	}

	public static double BatteryRingPercent(int lastPct)
	{
		return (lastPct >= 0) ? Math.Min(100, lastPct) : 0;
	}
}
