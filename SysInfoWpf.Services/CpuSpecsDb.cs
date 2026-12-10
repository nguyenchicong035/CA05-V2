using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class CpuSpecsDb
{
	private static readonly CpuSpec[] Specs = new CpuSpec[182]
	{
		IH("285K", 5.7, 4.6, 125, 250),
		IH("265K", 5.5, 4.6, 125, 250),
		IH("245K", 5.2, 4.6, 125, 159),
		IH("285HX", 5.5, 4.6, 55, 160),
		IH("185H", 5.1, 3.8, 45, 115),
		IH("165H", 5.0, 3.8, 28, 64),
		IH("155H", 4.8, 3.8, 28, 64),
		IH("135H", 4.6, 3.6, 28, 64),
		IH("125H", 4.5, 3.6, 28, 64),
		IH("165U", 4.9, 3.8, 15, 57),
		IH("155U", 4.8, 3.8, 15, 57),
		IH("135U", 4.4, 3.6, 15, 57),
		IH("125U", 4.3, 3.6, 15, 57),
		IHn("288V", 5.1, 17, 37),
		IHn("268V", 5.0, 17, 37),
		IHn("258V", 4.8, 17, 37),
		IH("14900KS", 6.2, 4.5, 150, 253),
		IH("14900K", 6.0, 4.4, 125, 253),
		IH("14700K", 5.6, 4.3, 125, 253),
		IH("14600K", 5.3, 4.0, 125, 181),
		IH("14900", 5.8, 4.3, 65, 219),
		IH("14700", 5.4, 4.2, 65, 219),
		IH("14900HX", 5.8, 4.1, 55, 157),
		IH("14700HX", 5.5, 3.9, 55, 157),
		IH("14650HX", 5.2, 3.7, 55, 157),
		IH("14500HX", 4.9, 3.7, 55, 157),
		IH("14450HX", 4.8, 3.6, 55, 157),
		IH("13980HX", 5.6, 4.0, 55, 157),
		IH("13950HX", 5.5, 4.0, 55, 157),
		IH("13900HX", 5.4, 3.9, 55, 157),
		IH("13850HX", 5.3, 3.8, 55, 157),
		IH("13700HX", 5.0, 3.7, 55, 157),
		IH("13650HX", 4.9, 3.6, 55, 157),
		IH("13600HX", 4.8, 3.6, 55, 157),
		IH("13500HX", 4.7, 3.5, 55, 157),
		IH("13450HX", 4.6, 3.4, 55, 157),
		IH("13900HK", 5.4, 4.1, 45, 115),
		IH("13900H", 5.4, 4.1, 45, 115),
		IH("13700H", 5.0, 3.7, 45, 115),
		IH("13620H", 4.9, 3.6, 45, 115),
		IH("13600H", 4.8, 3.5, 45, 95),
		IH("13500H", 4.7, 3.5, 45, 95),
		IH("13420H", 4.6, 3.4, 45, 95),
		IH("1370P", 5.2, 3.9, 28, 64),
		IH("1360P", 5.0, 3.7, 28, 64),
		IH("1350P", 4.7, 3.5, 28, 64),
		IH("1340P", 4.6, 3.4, 28, 64),
		IH("1365U", 5.2, 3.9, 15, 55),
		IH("1355U", 5.0, 3.7, 15, 55),
		IH("1345U", 4.7, 3.5, 15, 55),
		IH("1335U", 4.6, 3.4, 15, 55),
		IH("13900KS", 6.0, 4.3, 150, 253),
		IH("13900K", 5.8, 4.3, 125, 253),
		IH("13700K", 5.4, 4.2, 125, 253),
		IH("13600K", 5.1, 3.9, 125, 181),
		IH("13900", 5.6, 4.2, 65, 219),
		IH("13700", 5.2, 4.1, 65, 219),
		IH("12950HX", 5.0, 3.6, 55, 157),
		IH("12900HX", 5.0, 3.6, 55, 157),
		IH("12800HX", 4.8, 3.5, 55, 157),
		IH("12600HX", 4.6, 3.3, 55, 157),
		IH("12900HK", 5.0, 3.8, 45, 115),
		IH("12900H", 5.0, 3.8, 45, 115),
		IH("12800H", 4.8, 3.7, 45, 115),
		IH("12700H", 4.7, 3.5, 45, 115),
		IH("12650H", 4.7, 3.5, 45, 115),
		IH("12500H", 4.5, 3.3, 45, 95),
		IH("12450H", 4.4, 3.3, 45, 95),
		IH("1280P", 4.8, 3.6, 28, 64),
		IH("1270P", 4.8, 3.5, 28, 64),
		IH("1260P", 4.7, 3.4, 28, 64),
		IH("1250P", 4.4, 3.3, 28, 64),
		IH("1240P", 4.4, 3.3, 28, 64),
		IH("1265U", 4.8, 3.6, 15, 55),
		IH("1255U", 4.7, 3.5, 15, 55),
		IH("1245U", 4.4, 3.3, 15, 55),
		IH("1235U", 4.4, 3.3, 15, 55),
		IH("12900KS", 5.5, 4.0, 150, 241),
		IH("12900K", 5.2, 3.9, 125, 241),
		IH("12700K", 5.0, 3.8, 125, 190),
		IH("12600K", 4.9, 3.6, 125, 150),
		IH("12900", 5.1, 3.8, 65, 202),
		IH("12700", 4.9, 3.6, 65, 180),
		IN("11980HK", 5.0, 45),
		IN("11900H", 4.9, 45),
		IN("11850H", 4.8, 35),
		IN("11800H", 4.6, 45),
		IN("11400H", 4.5, 45),
		IN("11260H", 4.4, 45),
		IN("10980HK", 5.3, 45),
		IN("10875H", 5.1, 45),
		IN("10850H", 5.1, 45),
		IN("10870H", 5.0, 45),
		IN("10750H", 5.0, 45),
		IN("10300H", 4.5, 45),
		IN("10200H", 4.1, 45),
		IN("10900K", 5.3, 125, 250),
		IN("10700K", 5.1, 125, 229),
		IN("10600K", 4.8, 125, 182),
		IN("9980HK", 5.0, 45),
		IN("9880H", 4.8, 45),
		IN("9750H", 4.5, 45),
		IN("9300H", 4.1, 45),
		IN("9900K", 5.0, 95),
		IN("9700K", 4.9, 95),
		IN("9600K", 4.6, 95),
		IN("8850H", 4.3, 45),
		IN("8750H", 4.1, 45),
		IN("8300H", 4.0, 45),
		IN("8700K", 4.7, 95),
		IN("8086K", 5.0, 95),
		A("9950X3D", 5.7, 170, 230),
		A("9950X", 5.7, 170, 230),
		A("9900X", 5.6, 120, 162),
		A("9800X3D", 5.2, 120, 162),
		A("9700X", 5.5, 65, 88),
		A("9600X", 5.4, 65, 88),
		A("9955HX3D", 5.4, 55, 75),
		A("9955HX", 5.4, 55, 75),
		A("9850HX", 5.2, 55, 75),
		A("HX370", 5.1, 28, 54),
		A("365", 5.0, 28, 54),
		A("8945HS", 5.2, 35, 54),
		A("8845HS", 5.1, 35, 54),
		A("8645HS", 5.0, 35, 54),
		A("8840HS", 5.1, 35, 54),
		A("8640HS", 4.9, 35, 54),
		A("8840U", 5.1, 15, 30),
		A("8640U", 4.9, 15, 30),
		A("8700G", 5.1, 65, 88),
		A("8600G", 5.0, 65, 88),
		A("7945HX3D", 5.4, 55, 75),
		A("7945HX", 5.4, 55, 75),
		A("7845HX", 5.2, 45, 75),
		A("7745HX", 5.1, 45, 75),
		A("7645HX", 5.0, 45, 75),
		A("7940HS", 5.2, 35, 54),
		A("7840HS", 5.1, 35, 54),
		A("7640HS", 5.0, 35, 54),
		A("7735HS", 4.75, 35, 54),
		A("7435HS", 4.5, 35, 54),
		A("7840U", 5.1, 15, 30),
		A("7640U", 4.9, 15, 30),
		A("7540U", 4.9, 15, 30),
		A("7950X3D", 5.7, 120, 162),
		A("7900X3D", 5.6, 120, 162),
		A("7800X3D", 5.0, 120, 162),
		A("7950X", 5.7, 170, 230),
		A("7900X", 5.6, 170, 230),
		A("7700X", 5.4, 105, 142),
		A("7600X", 5.3, 105, 142),
		A("7900", 5.4, 65, 88),
		A("7700", 5.3, 65, 88),
		A("7600", 5.1, 65, 88),
		A("6980HX", 5.0, 45, 54),
		A("6900HX", 4.9, 45, 54),
		A("6800H", 4.7, 45, 54),
		A("6600H", 4.5, 45, 54),
		A("6980HS", 5.0, 35, 54),
		A("6900HS", 4.9, 35, 54),
		A("6800HS", 4.7, 35, 54),
		A("6600HS", 4.5, 35, 54),
		A("6800U", 4.7, 15, 28),
		A("6600U", 4.5, 15, 28),
		A("5980HX", 4.8, 45, 54),
		A("5900HX", 4.6, 45, 54),
		A("5800H", 4.4, 45, 54),
		A("5600H", 4.2, 45, 54),
		A("5980HS", 4.8, 35, 54),
		A("5900HS", 4.6, 35, 54),
		A("5800HS", 4.4, 35, 54),
		A("5800U", 4.4, 15, 25),
		A("5700U", 4.3, 15, 25),
		A("5600U", 4.2, 15, 25),
		A("5950X", 4.9, 105, 142),
		A("5900X", 4.8, 105, 142),
		A("5800X3D", 4.5, 105, 142),
		A("5800X", 4.7, 105, 142),
		A("5700X", 4.6, 65, 88),
		A("5600X", 4.6, 65, 88),
		A("5600G", 4.4, 65, 88),
		A("5600", 4.4, 65, 88)
	};

	private static readonly Dictionary<string, CpuSpec> Index = BuildIndex();

	private static readonly Regex RxUltra = new Regex("\\bUltra\\s*[3579]\\s+(?:PRO\\s+)?(\\d{3}[A-Z]{0,2})\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex RxCoreI = new Regex("\\bi[3579][\\s-]+(\\d{4,5}[A-Z]{0,2}\\d?)\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex RxRyzenAi = new Regex("\\bRyzen\\s+AI\\s+[3579]\\s+(?:PRO\\s+)?((?:HX\\s*)?\\d{3})\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex RxRyzen = new Regex("\\bRyzen\\s+[3579]\\s+(?:PRO\\s+)?(\\d{4}[A-Z0-9]{0,4})\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Dictionary<string, int> TjMaxByModel = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
	{
		[Key(CpuVendor.Intel, "11980HK")] = 100,
		[Key(CpuVendor.Intel, "11900H")] = 100,
		[Key(CpuVendor.Intel, "11800H")] = 100,
		[Key(CpuVendor.Intel, "11400H")] = 100,
		[Key(CpuVendor.Intel, "12900HK")] = 100,
		[Key(CpuVendor.Intel, "12900H")] = 100,
		[Key(CpuVendor.Intel, "12800H")] = 100,
		[Key(CpuVendor.Intel, "12700H")] = 100,
		[Key(CpuVendor.Intel, "13980HX")] = 100,
		[Key(CpuVendor.Intel, "13900HX")] = 100,
		[Key(CpuVendor.Intel, "13850HX")] = 100,
		[Key(CpuVendor.Intel, "13700HX")] = 100,
		[Key(CpuVendor.Intel, "14900HX")] = 100,
		[Key(CpuVendor.Intel, "14700HX")] = 100,
		[Key(CpuVendor.Intel, "185H")] = 110,
		[Key(CpuVendor.Intel, "165H")] = 110,
		[Key(CpuVendor.Intel, "155H")] = 110,
		[Key(CpuVendor.Amd, "7940HS")] = 100,
		[Key(CpuVendor.Amd, "7840HS")] = 100,
		[Key(CpuVendor.Amd, "6800H")] = 95,
		[Key(CpuVendor.Amd, "5800H")] = 105
	};

	private static readonly Dictionary<string, int> ArkIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["13850HX"] = 232161 };

	public static int EntryCount => Specs.Length;

	public static int UniqueCount => Index.Count;

	public static IReadOnlyList<CpuSpec> All => Specs;

	private static CpuSpec IH(string m, double max, double e, int pl1, int pl2)
	{
		return new CpuSpec(CpuVendor.Intel, m, max, max, e, pl1, pl2);
	}

	private static CpuSpec IHn(string m, double max, int pl1, int pl2)
	{
		return new CpuSpec(CpuVendor.Intel, m, max, null, null, pl1, pl2);
	}

	private static CpuSpec IN(string m, double max, int pl1, int? pl2 = null)
	{
		return new CpuSpec(CpuVendor.Intel, m, max, null, null, pl1, pl2);
	}

	private static CpuSpec A(string m, double max, int tdp, int? ctdpMax = null)
	{
		return new CpuSpec(CpuVendor.Amd, m, max, null, null, tdp, ctdpMax);
	}

	private static Dictionary<string, CpuSpec> BuildIndex()
	{
		Dictionary<string, CpuSpec> dictionary = new Dictionary<string, CpuSpec>(StringComparer.OrdinalIgnoreCase);
		CpuSpec[] specs = Specs;
		foreach (CpuSpec cpuSpec in specs)
		{
			dictionary[Key(cpuSpec.Vendor, cpuSpec.ModelPattern)] = cpuSpec;
		}
		return dictionary;
	}

	private static string Key(CpuVendor v, string model)
	{
		return ((v == CpuVendor.Intel) ? "I:" : "A:") + model;
	}

	public static bool TryNormalize(string cpuName, out CpuVendor vendor, out string model)
	{
		vendor = CpuVendor.Unknown;
		model = "";
		if (string.IsNullOrWhiteSpace(cpuName))
		{
			return false;
		}
		string input = Regex.Replace(cpuName, "\\((?:R|TM)\\)|®|™", " ", RegexOptions.IgnoreCase);
		input = Regex.Replace(input, "\\s+", " ").Trim();
		Match match = RxUltra.Match(input);
		if (match.Success)
		{
			vendor = CpuVendor.Intel;
			model = match.Groups[1].Value.ToUpperInvariant();
			return true;
		}
		match = RxCoreI.Match(input);
		if (match.Success)
		{
			vendor = CpuVendor.Intel;
			string text = match.Groups[1].Value.ToUpperInvariant();
			if (Regex.IsMatch(text, "^\\d{5}KF$"))
			{
				text = text.Substring(0, 6);
			}
			else if (Regex.IsMatch(text, "^\\d{5}F$"))
			{
				text = text.Substring(0, 5);
			}
			model = text;
			return true;
		}
		match = RxRyzenAi.Match(input);
		if (match.Success)
		{
			vendor = CpuVendor.Amd;
			model = Regex.Replace(match.Groups[1].Value.ToUpperInvariant(), "\\s+", "");
			return true;
		}
		match = RxRyzen.Match(input);
		if (match.Success)
		{
			vendor = CpuVendor.Amd;
			string text2 = match.Groups[1].Value.ToUpperInvariant();
			model = text2;
			return true;
		}
		return false;
	}

	public static bool TryGetSpecs(string cpuName, out CpuSpec spec)
	{
		spec = null;
		if (!TryNormalize(cpuName, out var vendor, out var model))
		{
			return false;
		}
		return Index.TryGetValue(Key(vendor, model), out spec);
	}

	public static CpuSpecInfo GetCpuSpecs(string cpuName)
	{
		CpuOfficialSpec off = CpuOfficialDb.Find(cpuName);
		if (off != null)
		{
			double? num = Official("TurboGHz") ?? Official("PTurboGHz");
			if (num.HasValue)
			{
				CpuVendor vendor = ((!off.IsAmd) ? CpuVendor.Intel : CpuVendor.Amd);
				double? num2 = Official("PTurboGHz");
				double? num3 = Official("ETurboGHz");
				int? basePower = (off.IsAi("BasePowerW") ? ((int?)null) : off.Int("BasePowerW"));
				int? turboPower;
				if (off.IsAmd)
				{
					turboPower = CtdpMax(off["cTDP"]);
				}
				else
				{
					turboPower = (off.IsAi("TurboPowerW") ? ((int?)null) : off.Int("TurboPowerW"));
				}
				return new CpuSpecInfo(vendor, off.Key, num.Value, num3.HasValue ? num2 : ((double?)null), num2.HasValue ? num3 : ((double?)null), basePower, turboPower, OfficialTjMax(off, cpuName));
			}
		}
		if (!TryNormalize(cpuName, out var vendor2, out var model))
		{
			return null;
		}
		if (!Index.TryGetValue(Key(vendor2, model), out var value))
		{
			return null;
		}
		int? tjMax = (TjMaxByModel.TryGetValue(Key(vendor2, model), out var value2) ? new int?(value2) : ((int?)null));
		return new CpuSpecInfo(value.Vendor, value.ModelPattern, value.MaxTurboGhz, value.PCoreTurboGhz, value.ECoreTurboGhz, value.BaseTdp, value.MaxTdp, tjMax);
		double? Official(string col)
		{
			if (!off.IsAi(col))
			{
				return off.Dbl(col);
			}
			return null;
		}
	}

	private static int? OfficialTjMax(CpuOfficialSpec off, string cpuName)
	{
		int? result = (off.IsAi("TjMaxC") ? ((int?)null) : off.Int("TjMaxC"));
		if (result.HasValue)
		{
			return result;
		}
		if (TryNormalize(cpuName, out var vendor, out var model) && TjMaxByModel.TryGetValue(Key(vendor, model), out var value))
		{
			return value;
		}
		if (off.IsIntel)
		{
			int? result2 = off.Int("MaxOpC");
			if (result2.HasValue && result2.Value >= 70 && result2.Value <= 125)
			{
				return result2;
			}
		}
		return null;
	}

	public static int? CtdpMax(string ctdp)
	{
		if (string.IsNullOrWhiteSpace(ctdp) || ctdp.Contains("?"))
		{
			return null;
		}
		int num = 0;
		foreach (Match item in Regex.Matches(ctdp, "\\d+"))
		{
			if (int.TryParse(item.Value, out var result) && result > num && result <= 1000)
			{
				num = result;
			}
		}
		if (num <= 0)
		{
			return null;
		}
		return num;
	}

	public static bool TryGetArkUrl(string cpuName, out string url)
	{
		url = null;
		CpuOfficialSpec cpuOfficialSpec = CpuOfficialDb.Find(cpuName);
		if (cpuOfficialSpec != null && cpuOfficialSpec.IsIntel && cpuOfficialSpec.DirectUrl != null)
		{
			url = cpuOfficialSpec.DirectUrl;
			return true;
		}
		if (!TryNormalize(cpuName, out var vendor, out var model) || vendor != CpuVendor.Intel)
		{
			return false;
		}
		if (!ArkIds.TryGetValue(model, out var value))
		{
			return false;
		}
		url = "https://ark.intel.com/content/www/us/en/ark/products/" + value + ".html";
		return true;
	}

	public static int DecodeMaxTurboRatio(uint eax, uint edx)
	{
		ulong num = ((ulong)edx << 32) | eax;
		int num2 = 0;
		for (int i = 0; i < 8; i++)
		{
			int num3 = (int)((num >> 8 * i) & 0xFF);
			if (num3 > num2)
			{
				num2 = num3;
			}
		}
		if (num2 < 8 || num2 > 80)
		{
			return 0;
		}
		return num2;
	}
}
