using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class SpecSearch
{
	public const string Base = "https://www.google.com/search?q=";

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public static string CleanSearchText(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return "";
		}
		return Regex.Replace(Regex.Replace(text.Replace('(', ' ').Replace(')', ' ').Replace('[', ' ')
			.Replace(']', ' '), "(?<=[A-Za-z0-9])_(?=[A-Za-z0-9])", "-"), "\\s+", " ").Trim();
	}

	public static string EncodeQuery(string query, bool clean = true)
	{
		string text = (clean ? CleanSearchText(query) : Regex.Replace(query ?? "", "\\s+", " ").Trim());
		if (text.Length == 0)
		{
			return "";
		}
		return Uri.EscapeDataString(text).Replace("%20", "+");
	}

	public static string Url(string fullQuery, bool clean = true)
	{
		string text = EncodeQuery(fullQuery, clean);
		if (text.Length != 0)
		{
			return "https://www.google.com/search?q=" + text + "&oq=" + text + "&sclient=gws-wiz-serp";
		}
		return null;
	}

	public static string CleanDevice(string name)
	{
		return Regex.Replace(Regex.Replace(Regex.Replace(name ?? "", "\\((?:R|TM)\\)|®|™|\\bCPU\\b|\\bProcessor\\b|@.*$|\\bwith\\s+Radeon.*$", " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "\\b\\d+(?:st|nd|rd|th)\\s+Gen\\b", " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "\\s+", " ").Trim();
	}

	public static string Cpu(string cpuModel)
	{
		return SearchQueryService.Url(CleanDevice(cpuModel), "CPU");
	}

	public static string Gpu(string gpuModel)
	{
		return SearchQueryService.Url(CleanDevice(gpuModel), "GPU");
	}

	public static string Ram(string partNumber)
	{
		return SearchQueryService.Url(partNumber, "RAM");
	}

	public static string Disk(string diskModel, bool sata = false)
	{
		return SearchQueryService.Url(StripWinSuffix(diskModel), "Storage", sata ? "sata" : "default");
	}

	public static string DiskFormFactor(string diskModel)
	{
		return SearchQueryService.Url(StripWinSuffix(diskModel), "Storage", "form_factor");
	}

	public static string Battery(string batteryModelOrLaptop)
	{
		return SearchQueryService.Url(batteryModelOrLaptop, "Battery");
	}

	private static string StripWinSuffix(string m)
	{
		return Regex.Replace(m ?? "", "\\s+(SCSI\\s+Disk\\s+Device|ATA\\s+Device|USB\\s+Device|Disk\\s+Device|NVMe\\s+Device)$", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Trim();
	}

	public static string PanelSubject(string baseQuery, string laptopModel, double inches)
	{
		string text = SearchQueryService.Collapse(baseQuery);
		if (AlnumCount(text) >= 3)
		{
			return text;
		}
		string text2 = Regex.Replace(laptopModel ?? "", "\\s+", " ").Trim();
		if (Regex.IsMatch(text2, "(?i)^(O\\.?E\\.?M|Default|None|Not\\s*Specified|To be filled|System Product Name)"))
		{
			text2 = "";
		}
		string text3 = ((inches > 0.0) ? (inches.ToString("0.#", Inv) + " inch") : "");
		return (text2 + " " + text3).Trim();
	}

	public static string PanelBrightness(string panelBase)
	{
		return SearchQueryService.Url(panelBase, "Display", "brightness", clean: false);
	}

	public static string PanelContrast(string panelBase)
	{
		return SearchQueryService.Url(panelBase, "Display", "contrast", clean: false);
	}

	public static string PanelGamut(string panelBase)
	{
		return SearchQueryService.Url(panelBase, "Display", "gamut", clean: false);
	}

	public static string PanelRefresh(string panelBase)
	{
		return SearchQueryService.Url(panelBase, "Display", "refresh_hz", clean: false);
	}

	public static string PanelType(string panelBase)
	{
		return SearchQueryService.Url(panelBase, "Display", "panel_type", clean: false);
	}

	private static int AlnumCount(string s)
	{
		int num = 0;
		string text = s ?? "";
		for (int i = 0; i < text.Length; i++)
		{
			if (char.IsLetterOrDigit(text[i]))
			{
				num++;
			}
		}
		return num;
	}
}
