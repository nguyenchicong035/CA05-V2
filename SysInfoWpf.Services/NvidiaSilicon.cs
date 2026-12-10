using System;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class NvidiaSilicon
{
	private static readonly Regex NoTensorRx = new Regex("\\bGTX\\b|\\bMX\\s?\\d{3}\\b|\\bT[1-9]\\d{2,3}\\b|\\bGT\\s?\\d{3}\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly NvDie[] Pascal = new NvDie[5]
	{
		new NvDie("GP108", 3, 1850.0, 14),
		new NvDie("GP107", 6, 3300.0, 14),
		new NvDie("GP106", 10, 4400.0, 16),
		new NvDie("GP104", 20, 7200.0, 16),
		new NvDie("GP102", 30, 11800.0, 16)
	};

	private static readonly NvDie[] Turing = new NvDie[5]
	{
		new NvDie("TU117", 16, 4700.0, 12),
		new NvDie("TU116", 24, 6600.0, 12),
		new NvDie("TU106", 36, 10800.0, 12),
		new NvDie("TU104", 48, 13600.0, 12),
		new NvDie("TU102", 72, 18600.0, 12)
	};

	private static readonly NvDie[] Ampere = new NvDie[5]
	{
		new NvDie("GA107", 20, 8700.0, 8),
		new NvDie("GA106", 30, 12000.0, 8),
		new NvDie("GA104", 48, 17400.0, 8),
		new NvDie("GA103", 60, 22000.0, 8),
		new NvDie("GA102", 84, 28300.0, 8)
	};

	private static readonly NvDie[] Ada = new NvDie[5]
	{
		new NvDie("AD107", 24, 18900.0, 4),
		new NvDie("AD106", 36, 22900.0, 4),
		new NvDie("AD104", 60, 35800.0, 4),
		new NvDie("AD103", 80, 45900.0, 4),
		new NvDie("AD102", 144, 76300.0, 4)
	};

	private static readonly NvDie[] Blackwell = new NvDie[5]
	{
		new NvDie("GB207", 20, 16900.0, 4),
		new NvDie("GB206", 36, 21900.0, 4),
		new NvDie("GB205", 50, 31100.0, 4),
		new NvDie("GB203", 84, 45600.0, 4),
		new NvDie("GB202", 192, 92200.0, 4)
	};

	public static NvSilicon FromComputeCapability(int major, int minor, string gpuName)
	{
		string text = gpuName ?? string.Empty;
		switch (major)
		{
		case 5:
			return new NvSilicon
			{
				Architecture = "Maxwell",
				CoresPerSm = 128,
				TmuPerSm = 8,
				ProcessNm = 28
			};
		case 6:
			if (minor == 0)
			{
				return new NvSilicon
				{
					Architecture = "Pascal",
					CoresPerSm = 64,
					TmuPerSm = 4,
					ProcessNm = 16
				};
			}
			return new NvSilicon
			{
				Architecture = "Pascal",
				CoresPerSm = 128,
				TmuPerSm = 8,
				ProcessNm = 16
			};
		case 7:
		{
			if (minor == 0)
			{
				return new NvSilicon
				{
					Architecture = "Volta",
					CoresPerSm = 64,
					TensorPerSm = 8,
					TensorGen = 1,
					TmuPerSm = 4,
					ProcessNm = 12
				};
			}
			bool flag = NoTensorRx.IsMatch(text) && text.IndexOf("RTX", StringComparison.OrdinalIgnoreCase) < 0;
			return new NvSilicon
			{
				Architecture = "Turing",
				CoresPerSm = 64,
				TmuPerSm = 4,
				ProcessNm = 12,
				TensorPerSm = ((!flag) ? 8 : 0),
				TensorGen = ((!flag) ? 2 : 0),
				RtPerSm = ((!flag) ? 1 : 0)
			};
		}
		case 8:
			return minor switch
			{
				0 => new NvSilicon
				{
					Architecture = "Ampere",
					CoresPerSm = 64,
					TensorPerSm = 4,
					TensorGen = 3,
					TmuPerSm = 4,
					ProcessNm = 7,
					Memo = "GA100"
				}, 
				9 => new NvSilicon
				{
					Architecture = "Ada Lovelace",
					CoresPerSm = 128,
					TensorPerSm = 4,
					TensorGen = 4,
					RtPerSm = 1,
					TmuPerSm = 4,
					ProcessNm = 4
				}, 
				_ => new NvSilicon
				{
					Architecture = "Ampere",
					CoresPerSm = 128,
					TensorPerSm = 4,
					TensorGen = 3,
					RtPerSm = 1,
					TmuPerSm = 4,
					ProcessNm = 8
				}, 
			};
		case 9:
			return new NvSilicon
			{
				Architecture = "Hopper",
				CoresPerSm = 128,
				TensorPerSm = 4,
				TensorGen = 4,
				TmuPerSm = 4,
				ProcessNm = 4
			};
		case 10:
		case 12:
			return new NvSilicon
			{
				Architecture = "Blackwell",
				CoresPerSm = 128,
				TensorPerSm = 4,
				TensorGen = 5,
				RtPerSm = 1,
				TmuPerSm = 4,
				ProcessNm = 4
			};
		default:
			return null;
		}
	}

	public static NvDie FindDie(string architecture, int sm)
	{
		if (sm <= 0 || string.IsNullOrEmpty(architecture))
		{
			return null;
		}
		NvDie[] array = null;
		switch (architecture)
		{
		case "Pascal":
			array = Pascal;
			break;
		case "Turing":
			array = Turing;
			break;
		case "Ampere":
			array = Ampere;
			break;
		case "Ada Lovelace":
			array = Ada;
			break;
		case "Blackwell":
			array = Blackwell;
			break;
		}
		if (array == null)
		{
			return null;
		}
		NvDie[] array2 = array;
		foreach (NvDie nvDie in array2)
		{
			if (sm <= nvDie.MaxSm)
			{
				return nvDie;
			}
		}
		return null;
	}

	public static string ComputeCapabilityForArchitecture(string architecture)
	{
		string text = (architecture ?? string.Empty).ToUpperInvariant();
		if (text.Contains("BLACKWELL"))
		{
			return "12.0";
		}
		if (text.Contains("HOPPER"))
		{
			return "9.0";
		}
		if (text.Contains("ADA"))
		{
			return "8.9";
		}
		if (text.Contains("AMPERE"))
		{
			return "8.6";
		}
		if (text.Contains("TURING"))
		{
			return "7.5";
		}
		if (text.Contains("VOLTA"))
		{
			return "7.0";
		}
		if (text.Contains("PASCAL"))
		{
			return "6.1";
		}
		if (text.Contains("MAXWELL"))
		{
			return "5.2";
		}
		return null;
	}

	public static int RtCoreGeneration(string architecture)
	{
		string text = (architecture ?? string.Empty).ToUpperInvariant();
		if (text.Contains("BLACKWELL"))
		{
			return 4;
		}
		if (text.Contains("ADA"))
		{
			return 3;
		}
		if (text.Contains("AMPERE"))
		{
			return 2;
		}
		if (text.Contains("TURING"))
		{
			return 1;
		}
		return 0;
	}

	public static int TensorCoreGeneration(string architecture)
	{
		string text = (architecture ?? string.Empty).ToUpperInvariant();
		if (text.Contains("BLACKWELL"))
		{
			return 5;
		}
		if (text.Contains("ADA") || text.Contains("HOPPER"))
		{
			return 4;
		}
		if (text.Contains("AMPERE"))
		{
			return 3;
		}
		if (text.Contains("TURING"))
		{
			return 2;
		}
		if (text.Contains("VOLTA"))
		{
			return 1;
		}
		return 0;
	}

	public static string GuessMemoryType(string architecture, double effectiveGbps)
	{
		if (effectiveGbps <= 0.0 || string.IsNullOrEmpty(architecture))
		{
			return null;
		}
		switch (architecture)
		{
		case "Pascal":
			if (!(effectiveGbps >= 9.5))
			{
				return "GDDR5";
			}
			return "GDDR5X";
		case "Turing":
			if (!(effectiveGbps <= 8.5))
			{
				return "GDDR6";
			}
			return "GDDR5";
		case "Ampere":
		case "Ada Lovelace":
			if (!(effectiveGbps >= 18.5))
			{
				return "GDDR6";
			}
			return "GDDR6X";
		case "Blackwell":
			if (!(effectiveGbps >= 24.0))
			{
				return "GDDR6";
			}
			return "GDDR7";
		default:
			return null;
		}
	}
}
