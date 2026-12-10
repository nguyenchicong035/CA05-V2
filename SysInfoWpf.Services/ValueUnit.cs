using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class ValueUnit
{
	private static readonly Regex UnitRx = new Regex("^[+-]?[\\d.,]+\\s*(°C|°F|%|GHz|MHz|kHz|Hz|TB|GB|MB|KB|Gbps|Mbps|Kbps|MT/s|GT/s|mWh|Wh|mW|W|mV|V|RPM|ms|giờ|phút|ngày|chu kỳ)(?![\\p{L}])", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static string ColumnUnit(string value, string shown)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return "";
		}
		string text = value.Trim();
		Match match = UnitRx.Match(text);
		if (!match.Success)
		{
			return "";
		}
		string value2 = match.Groups[1].Value;
		string text2 = text.Substring(match.Length);
		for (int i = 0; i < text2.Length; i++)
		{
			if (char.IsLetter(text2[i]))
			{
				return "";
			}
		}
		if (!string.IsNullOrEmpty(shown) && Regex.IsMatch(shown, "(?<![\\p{L}])" + Regex.Escape(value2) + "(?![\\p{L}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
		{
			return "";
		}
		return value2;
	}
}
