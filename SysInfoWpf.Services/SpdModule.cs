using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public sealed class SpdModule
{
	public string Name = "";

	public string Identifier = "";

	public int Index;

	public Dictionary<string, double> Ns = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

	public double? TemperatureC;

	public double CapacityBytes;

	public string PartNumber
	{
		get
		{
			Match match = Regex.Match(Name ?? "", "^(?<v>.+?)\\s+-\\s+(?<p>.+?)\\s*\\(#\\d+\\)\\s*$");
			if (!match.Success)
			{
				return "";
			}
			return match.Groups["p"].Value.Trim();
		}
	}

	public string Manufacturer
	{
		get
		{
			Match match = Regex.Match(Name ?? "", "^(?<v>.+?)\\s+-\\s+");
			if (!match.Success)
			{
				return "";
			}
			return match.Groups["v"].Value.Trim();
		}
	}

	public static double CapacityBytesFromLhmGb(double gb)
	{
		if (!(gb > 0.0) || !(gb < 1000000.0))
		{
			return 0.0;
		}
		return gb * 1073741824.0;
	}
}
