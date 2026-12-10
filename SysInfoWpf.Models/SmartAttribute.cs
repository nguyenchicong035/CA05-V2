using System.Globalization;

namespace SysInfoWpf.Models;

public sealed class SmartAttribute
{
	public string Id { get; set; }

	public string Name { get; set; }

	public ulong? Raw { get; set; }

	public string RawHex
	{
		get
		{
			if (!Raw.HasValue)
			{
				return "";
			}
			return Raw.Value.ToString("X12", CultureInfo.InvariantCulture);
		}
	}

	public string Display { get; set; }

	public int? Current { get; set; }

	public int? Worst { get; set; }

	public int? Threshold { get; set; }

	public string Source { get; set; }
}
