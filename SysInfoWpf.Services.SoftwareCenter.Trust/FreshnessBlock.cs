using System;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public sealed class FreshnessBlock
{
	public string Package = "";

	public string Version = "";

	public string MinVersion = "";

	public string MaxVersion = "";

	public string ReasonVi = "";

	public string ReasonEn = "";

	public bool Matches(string slug, string version)
	{
		if (!string.Equals(slug, Package, StringComparison.Ordinal))
		{
			return false;
		}
		if ((Version.Length == 0 && MinVersion.Length == 0 && MaxVersion.Length == 0) || Version == "*")
		{
			return true;
		}
		string text = version ?? "";
		if (Version.Length > 0)
		{
			if (!string.Equals(text, Version, StringComparison.OrdinalIgnoreCase))
			{
				if (text.Length > 0)
				{
					return SoftwareCenterPlanner.CompareVersion(text, Version) == 0;
				}
				return false;
			}
			return true;
		}
		if (text.Length == 0)
		{
			return true;
		}
		if (MinVersion.Length == 0 || SoftwareCenterPlanner.CompareVersion(text, MinVersion) >= 0)
		{
			if (MaxVersion.Length != 0)
			{
				return SoftwareCenterPlanner.CompareVersion(text, MaxVersion) <= 0;
			}
			return true;
		}
		return false;
	}
}
