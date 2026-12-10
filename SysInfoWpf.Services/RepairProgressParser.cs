using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class RepairProgressParser
{
	private static readonly Regex NumThenPct = new Regex("(?<![\\d.,])(\\d{1,3}(?:[.,]\\d+)?)\\s*%", RegexOptions.CultureInvariant);

	private static readonly Regex PctThenNum = new Regex("%\\s*(\\d{1,3})(?![\\d.,])", RegexOptions.CultureInvariant);

	public static double? ParsePercent(string line)
	{
		if (string.IsNullOrEmpty(line))
		{
			return null;
		}
		string input = line.Replace("\0", "");
		Match match = NumThenPct.Match(input);
		if (!match.Success)
		{
			match = PctThenNum.Match(input);
		}
		if (!match.Success)
		{
			return null;
		}
		if (!double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		if (!(result >= 0.0) || !(result <= 100.0))
		{
			return null;
		}
		return result;
	}

	public static int MapToOverall(double stepPercent, int from, int to)
	{
		return from + (int)Math.Round((double)(to - from) * Math.Clamp(stepPercent, 0.0, 100.0) / 100.0);
	}
}
