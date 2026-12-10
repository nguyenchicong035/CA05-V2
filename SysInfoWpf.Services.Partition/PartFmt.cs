using System.Globalization;

namespace SysInfoWpf.Services.Partition;

public static class PartFmt
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public const long MiB = 1048576L;

	public const long GiB = 1073741824L;

	public static string Size(long b)
	{
		if (b < 0)
		{
			return "—";
		}
		if (b >= 1099511627776L)
		{
			return ((double)b / 1099511627776.0).ToString("0.00", Inv) + " TB";
		}
		if (b >= 1073741824)
		{
			return ((double)b / 1073741824.0).ToString("0.0", Inv) + " GB";
		}
		return ((double)b / 1048576.0).ToString("0", Inv) + " MB";
	}

	public static long AlignUp(long v)
	{
		return (v + 1048576 - 1) / 1048576 * 1048576;
	}

	public static long AlignDown(long v)
	{
		return v / 1048576 * 1048576;
	}
}
