using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using SysInfoWpf.Models;

namespace SysInfoWpf.Services;

public static class QuickSpecs
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private const string Sep = " | ";

	private static readonly Regex RxMfr = new Regex("(?i)\\b(Inc\\.?|Corporation|Corp\\.?|Co\\.?,?\\s*Ltd\\.?|Ltd\\.?|Computer\\s+Inc\\.?|COMPUTER\\s+INC\\.?|International|Technology|Technologies|GmbH)\\b", RegexOptions.CultureInvariant);

	private static readonly Regex RxJunk = new Regex("(?i)O\\.E\\.M|Default\\s*string|To be filled|System Product Name|System Version|Not\\s*(Specified|Applicable)|^None$|^N/A$|^\\s*$", RegexOptions.CultureInvariant);

	private const int SM_DIGITIZER = 94;

	private const int SM_MAXIMUMTOUCHES = 95;

	private const int NID_INTEGRATED_TOUCH = 1;

	private const int NID_EXTERNAL_TOUCH = 2;

	private const int NID_READY = 128;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static string Format(QuickSpecInfo q, IEnumerable<DiskDriveInfo> disks, bool includeServiceTag = true)
	{
		if (q == null)
		{
			return "";
		}
		List<string> list = new List<string>();
		if (!string.IsNullOrWhiteSpace(q.ModelName))
		{
			list.Add(q.ModelName.Trim());
		}
		if (includeServiceTag && !string.IsNullOrWhiteSpace(q.ServiceTag))
		{
			list.Add("Service Tag: " + q.ServiceTag.Trim());
		}
		if (!string.IsNullOrWhiteSpace(q.Cpu))
		{
			List<string> list2 = new List<string>();
			if (q.Cores > 0 && q.Threads > 0)
			{
				list2.Add(L($"{q.Cores} nhân / {q.Threads} luồng", $"{q.Cores} cores / {q.Threads} threads"));
			}
			else if (q.Cores > 0)
			{
				list2.Add(L($"{q.Cores} nhân", $"{q.Cores} cores"));
			}
			string text = ((q.TurboGhz.HasValue && q.TurboGhz.Value > 0.5) ? ("Turbo " + q.TurboGhz.Value.ToString("0.0#", Inv) + " GHz") : "");
			string text2 = string.Join(" - ", new string[2]
			{
				string.Join("", list2),
				text
			}.Where((string x) => x.Length > 0));
			list.Add("CPU: " + q.Cpu.Trim() + ((text2.Length > 0) ? (" (" + text2 + ")") : ""));
		}
		if (q.RamGB > 0.0)
		{
			string text3 = "RAM: " + q.RamGB.ToString("0.#", Inv) + "GB";
			if (!string.IsNullOrWhiteSpace(q.RamType) && !q.RamType.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
			{
				text3 = text3 + " " + q.RamType.Trim();
			}
			if (q.RamMts > 0)
			{
				text3 = text3 + " " + q.RamMts.ToString(Inv) + " MT/s";
			}
			string text4 = (q.RamOnboard ? "Onboard" : RamSticksText(q.RamStickBytes));
			if (text4.Length > 0)
			{
				text3 = text3 + " (" + text4 + ")";
			}
			list.Add(text3);
		}
		List<string> list3 = (from x in (disks ?? Enumerable.Empty<DiskDriveInfo>()).Where((DiskDriveInfo d) => d != null && !IsExternal(d)).Select(DiskText)
			where x.Length > 0
			select x).ToList();
		if (list3.Count > 0)
		{
			list.Add(L("Ổ cứng: ", "Storage: ") + string.Join(" + ", list3));
		}
		List<QuickGpu> source = (q.Gpus ?? new List<QuickGpu>()).Where((QuickGpu x) => x != null && !string.IsNullOrWhiteSpace(x.Name)).ToList();
		List<string> list4 = (from x in source
			where !x.Discrete
			select x.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		List<string> list5 = (from x in source
			where x.Discrete
			select x.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		if (list4.Count > 0)
		{
			list.Add(L("Card đồ họa onboard: ", "Integrated graphics: ") + string.Join(" + ", list4));
		}
		if (list5.Count > 0)
		{
			list.Add(L("Card đồ họa rời: ", "Discrete graphics: ") + string.Join(" + ", list5));
		}
		string text5 = DisplayText(q);
		if (text5.Length > 0)
		{
			list.Add(L("Màn hình: ", "Display: ") + text5);
		}
		return string.Join(" | ", list);
	}

	private static bool IsExternal(DiskDriveInfo d)
	{
		if (!string.Equals(d.BusType, "USB", StringComparison.OrdinalIgnoreCase))
		{
			return (d.DisplayName ?? "").IndexOf("(qua ", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	public static string DiskText(DiskDriveInfo d)
	{
		if (d == null)
		{
			return "";
		}
		string text = DiskViewModel.FormatNominalCapacity(d.CapacityBytes).Replace(" ", "");
		if (text.Length == 0)
		{
			return "";
		}
		bool flag = d.InterfaceKind == DiskInterfaceKind.NVMe;
		string text2;
		if (flag || string.Equals(d.MediaType, "SSD", StringComparison.OrdinalIgnoreCase))
		{
			text2 = "SSD";
		}
		else
		{
			text2 = (string.Equals(d.MediaType, "HDD", StringComparison.OrdinalIgnoreCase) ? "HDD" : "");
		}
		string text3 = d.FormFactor ?? "";
		List<string> list = new List<string>();
		if (text2.Length > 0)
		{
			list.Add(text2);
		}
		list.Add(text);
		if (flag)
		{
			if (text3.StartsWith("M.2", StringComparison.OrdinalIgnoreCase))
			{
				list.Add("M.2");
			}
			int? num = d.PcieMaxGen ?? d.PcieCurrentGen;
			list.Add((num.HasValue && num.Value > 0) ? ("PCIe Gen" + num.Value.ToString(Inv) + " NVMe") : "PCIe NVMe");
		}
		else if (d.InterfaceKind == DiskInterfaceKind.SATA)
		{
			if (text3.StartsWith("M.2", StringComparison.OrdinalIgnoreCase))
			{
				list.Add("M.2");
			}
			else if (text3.Equals("mSATA", StringComparison.OrdinalIgnoreCase))
			{
				list.Add("mSATA");
			}
			list.Add("SATA");
			if (text3.StartsWith("2.5", StringComparison.Ordinal))
			{
				list.Add("2.5\"");
			}
		}
		return string.Join(" ", list);
	}

	public static string DisplayText(QuickSpecInfo q)
	{
		List<string> list = new List<string>();
		if (q.PanelInches > 0.0)
		{
			list.Add(q.PanelInches.ToString("0.0", Inv) + "\"");
		}
		string text = SalesResolution(q.ResW, q.ResH);
		if (text.Length > 0 && !char.IsDigit(text[0]))
		{
			list.Add(text);
		}
		string text2 = NormalizePanelType(q.PanelType);
		bool num = q.ResW > 0 && q.ResH > 0;
		if (text2.Length > 0)
		{
			list.Add(q.PanelTypeGuess ? (text2 + L(" (phỏng đoán)", " (estimated)")) : text2);
		}
		if (num)
		{
			list.Add(Math.Max(q.ResW, q.ResH).ToString(Inv) + "x" + Math.Min(q.ResW, q.ResH).ToString(Inv));
		}
		if (q.RefreshHz > 61)
		{
			list.Add(q.RefreshHz.ToString(Inv) + "Hz");
		}
		if (list.Count == 0)
		{
			return "";
		}
		if (q.Touch)
		{
			list.Add("TOUCH");
		}
		return string.Join(" ", list);
	}

	public static string NormalizePanelType(string t)
	{
		string text = (t ?? "").Trim();
		if (text.Length == 0)
		{
			return "";
		}
		string text2 = text.ToUpperInvariant();
		if (text2.Contains("OLED"))
		{
			return "OLED";
		}
		if (Regex.IsMatch(text2, "\\bWVA\\b"))
		{
			return "WVA";
		}
		if (Regex.IsMatch(text2, "\\bIPS\\b"))
		{
			return "IPS";
		}
		if (Regex.IsMatch(text2, "\\b(AHVA|ADS|PLS|AAS|FFS)\\b"))
		{
			return Regex.Match(text2, "\\b(AHVA|ADS|PLS|AAS|FFS)\\b").Value + " (IPS)";
		}
		if (Regex.IsMatch(text2, "\\bTN\\b"))
		{
			return "TN";
		}
		if (Regex.IsMatch(text2, "\\b(MVA|PVA|VA)\\b"))
		{
			return "VA";
		}
		if (text.Length <= 20)
		{
			return text;
		}
		return text.Substring(0, 20).Trim();
	}

	public static string RamSticksText(IEnumerable<long> sticks)
	{
		List<double> list = (from b in sticks ?? Enumerable.Empty<long>()
			where b > 0
			select Math.Round((double)b / 1073741824.0) into g
			where g > 0.0
			select g).ToList();
		if (list.Count == 0)
		{
			return "";
		}
		return string.Join(" + ", from g in list
			group g by g into g
			orderby g.Key descending
			select g.Count().ToString(Inv) + " x " + g.Key.ToString("0", Inv) + "GB");
	}

	public static bool IsDiscreteGpu(string name)
	{
		string input = name ?? "";
		if (Regex.IsMatch(input, "(?i)\\b(NVIDIA|GeForce|Quadro|Tesla|RTX|GTX|TITAN)\\b"))
		{
			return true;
		}
		if (Regex.IsMatch(input, "(?i)\\bRX\\s+Vega\\s*\\d{1,2}\\s+Graphics\\b"))
		{
			return false;
		}
		if (Regex.IsMatch(input, "(?i)Radeon\\s*(\\(TM\\)\\s*)?(RX|Pro|R[5-9]\\b|HD\\s*\\d)|FirePro"))
		{
			return true;
		}
		if (Regex.IsMatch(input, "(?i)\\bArc\\b.*\\b[AB]\\d{3}"))
		{
			return true;
		}
		return false;
	}

	public static string SalesResolution(int w, int h)
	{
		if (w <= 0 || h <= 0)
		{
			return "";
		}
		if (w < h)
		{
			int num = w;
			w = h;
			h = num;
		}
		switch (w * 10000 + h)
		{
		case 12800720:
		case 13660768:
			return "HD";
		case 16000900:
			return "HD+";
		case 19201080:
			return "FHD";
		case 19201200:
			return "FHD+";
		case 21601440:
		case 22561504:
			return "2K";
		case 25601440:
			return "QHD";
		case 25601600:
			return "QHD+";
		case 28801620:
		case 28801800:
			return "3K";
		case 30002000:
			return "3K";
		case 32001800:
			return "QHD+ (3200x1800)";
		case 34562160:
			return "3.5K";
		case 38402160:
			return "4K UHD";
		case 38402400:
			return "4K UHD+";
		default:
			return w.ToString(Inv) + "x" + h.ToString(Inv);
		}
	}

	public static string ModelName(string manufacturer, string model, string productVersion)
	{
		string text = NormalizeMaker(manufacturer);
		string text2 = (model ?? "").Trim();
		string text3 = (productVersion ?? "").Trim();
		if (RxJunk.IsMatch(text2))
		{
			text2 = "";
		}
		if (RxJunk.IsMatch(text3))
		{
			text3 = "";
		}
		if (text.Equals("Lenovo", StringComparison.OrdinalIgnoreCase) && text3.Length > 0 && (Regex.IsMatch(text2, "^[0-9A-Z]{4,10}$") || text2.Length == 0))
		{
			text2 = text3;
		}
		else if (text2.Length == 0 && text3.Length > 0 && Regex.IsMatch(text3, "[A-Za-z]{3,}"))
		{
			text2 = text3;
		}
		if (text2.Length == 0)
		{
			return text;
		}
		if (text.Length == 0 || text2.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return text2;
		}
		if (text == "HP" && text2.StartsWith("HP", StringComparison.OrdinalIgnoreCase))
		{
			return text2;
		}
		return text + " " + text2;
	}

	public static string NormalizeMaker(string manufacturer)
	{
		string text = (manufacturer ?? "").Trim();
		if (text.Length == 0 || RxJunk.IsMatch(text))
		{
			return "";
		}
		string text2 = text.ToUpperInvariant();
		if (text2.StartsWith("DELL"))
		{
			return "Dell";
		}
		if (text2.StartsWith("LENOVO"))
		{
			return "Lenovo";
		}
		if (text2.StartsWith("ASUS"))
		{
			return "ASUS";
		}
		if (text2.StartsWith("HP") || text2.StartsWith("HEWLETT"))
		{
			return "HP";
		}
		if (text2.StartsWith("MICRO-STAR") || text2 == "MSI")
		{
			return "MSI";
		}
		if (text2.StartsWith("ACER"))
		{
			return "Acer";
		}
		if (text2.StartsWith("SAMSUNG"))
		{
			return "Samsung";
		}
		if (text2.StartsWith("MICROSOFT"))
		{
			return "Microsoft";
		}
		if (text2.StartsWith("APPLE"))
		{
			return "Apple";
		}
		if (text2.StartsWith("GIGABYTE"))
		{
			return "Gigabyte";
		}
		if (text2.StartsWith("RAZER"))
		{
			return "Razer";
		}
		if (text2.StartsWith("TOSHIBA") || text2.StartsWith("DYNABOOK"))
		{
			if (!text2.StartsWith("DYNABOOK"))
			{
				return "Toshiba";
			}
			return "Dynabook";
		}
		if (text2.StartsWith("LG "))
		{
			return "LG";
		}
		if (text2.StartsWith("HUAWEI"))
		{
			return "Huawei";
		}
		if (text2.StartsWith("XIAOMI"))
		{
			return "Xiaomi";
		}
		if (text2.StartsWith("FUJITSU"))
		{
			return "Fujitsu";
		}
		if (text2.StartsWith("PANASONIC"))
		{
			return "Panasonic";
		}
		return RxMfr.Replace(text, "").Trim().TrimEnd(new char[2] { ',', '.' })
			.Trim();
	}

	public static string ShortCpu(string name)
	{
		string text = (name ?? "").Trim();
		if (text.Length == 0)
		{
			return "";
		}
		text = Regex.Replace(text, "\\((R|TM|tm|r)\\)|®|™", "");
		text = Regex.Replace(text, "(?i)\\s*@\\s*[\\d.]+\\s*GHz.*$", "");
		text = Regex.Replace(text, "(?i)\\b(\\d+(st|nd|rd|th)\\s+Gen(eration)?)\\b", "");
		text = Regex.Replace(text, "(?i)\\s+(with|w/)\\s+Radeon.*$", "");
		text = Regex.Replace(text, "(?i)\\s+\\d+-Core\\s+Processor$", "");
		text = Regex.Replace(text, "(?i)\\b(CPU|Processor|Mobile)\\b", "");
		text = Regex.Replace(text, "(?i)^\\s*(Intel|AMD)\\s+", "");
		text = Regex.Replace(text, "\\s{2,}", " ").Trim();
		Match match = Regex.Match(text, "(?i)^Core\\s+(i[3579]-\\S+)$");
		if (match.Success)
		{
			return match.Groups[1].Value;
		}
		return text;
	}

	public static bool IsVirtualGpu(string name)
	{
		return Regex.IsMatch(name ?? "", "(?i)Basic (Display|Render)|Remote Display|Virtual|VMware|VirtualBox|Parsec|Hyper-V|Citrix|TeamViewer|Meta Virtual|DisplayLink|Spacedesk|Idd");
	}

	public static string CleanGpu(string name)
	{
		return Regex.Replace(Regex.Replace(name ?? "", "\\((R|TM|tm|r)\\)|®|™", ""), "\\s{2,}", " ").Trim();
	}

	[DllImport("user32.dll")]
	private static extern int GetSystemMetrics(int index);

	public static int MaxTouchPoints()
	{
		try
		{
			return Math.Max(0, GetSystemMetrics(95));
		}
		catch (Exception)
		{
			return 0;
		}
	}

	public static bool DetectTouch()
	{
		try
		{
			int systemMetrics = GetSystemMetrics(94);
			return GetSystemMetrics(95) > 0 && (systemMetrics & 3) != 0 && (systemMetrics & 0x80) != 0;
		}
		catch (Exception)
		{
			return false;
		}
	}
}
