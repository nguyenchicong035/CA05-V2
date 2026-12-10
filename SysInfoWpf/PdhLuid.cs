using System.Globalization;
using System.Text.RegularExpressions;

namespace SysInfoWpf;

internal static class PdhLuid
{
	private static readonly Regex LuidRegex = new Regex("luid_0x(?<high>[0-9A-Fa-f]{1,8})_0x(?<low>[0-9A-Fa-f]{1,8})", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static bool TryParse(string instanceName, out long luid)
	{
		luid = 0L;
		if (string.IsNullOrEmpty(instanceName))
		{
			return false;
		}
		Match match = LuidRegex.Match(instanceName);
		if (!match.Success)
		{
			return false;
		}
		if (!uint.TryParse(match.Groups["high"].Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var result) || !uint.TryParse(match.Groups["low"].Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var result2))
		{
			return false;
		}
		luid = ((long)(int)result << 32) | result2;
		return true;
	}

	public static string Format(long luid)
	{
		uint num = (uint)(luid >> 32);
		uint num2 = (uint)(luid & 0xFFFFFFFFu);
		return string.Format(CultureInfo.InvariantCulture, "luid_0x{0:X8}_0x{1:X8}", num, num2);
	}
}
