using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class HwLogic
{
	public sealed class CpuSig
	{
		public uint Eax;

		public string Edx;

		public int Stepping;

		public int BaseModel;

		public int BaseFamily;

		public int ExtModel;

		public int ExtFamily;

		public int Family;

		public int Model;
	}

	private static readonly Dictionary<int, string> IntelArch = new Dictionary<int, string>
	{
		[42] = "Sandy Bridge",
		[45] = "Sandy Bridge-E/EP (Server)",
		[58] = "Ivy Bridge",
		[62] = "Ivy Bridge-E/EP (Server)",
		[60] = "Haswell",
		[69] = "Haswell (ULT)",
		[70] = "Haswell (GT3e)",
		[63] = "Haswell-E/EP (Server)",
		[61] = "Broadwell",
		[71] = "Broadwell (GT3e)",
		[79] = "Broadwell-E/EP (Server)",
		[86] = "Broadwell-DE (Server)",
		[78] = "Skylake (mobile)",
		[94] = "Skylake (S / H)",
		[85] = "Skylake-X / Cascade Lake / Cooper Lake (Server/HEDT)",
		[142] = "Kaby Lake / Amber Lake / Whiskey Lake (mobile)",
		[158] = "Kaby Lake / Coffee Lake / Coffee Lake Refresh (S / H)",
		[165] = "Comet Lake (S / H)",
		[166] = "Comet Lake (mobile)",
		[102] = "Cannon Lake",
		[125] = "Ice Lake (desktop/mobile)",
		[126] = "Ice Lake (mobile)",
		[106] = "Ice Lake-SP (Server)",
		[108] = "Ice Lake-D (Server)",
		[140] = "Tiger Lake",
		[141] = "Tiger Lake-H",
		[167] = "Rocket Lake",
		[156] = "Jasper Lake / Elkhart Lake",
		[151] = "Alder Lake (S / HX)",
		[154] = "Alder Lake (mobile)",
		[190] = "Alder Lake-N",
		[183] = "Raptor Lake (S / HX)",
		[186] = "Raptor Lake (mobile)",
		[191] = "Raptor Lake Refresh",
		[170] = "Meteor Lake",
		[172] = "Meteor Lake-H/U",
		[173] = "Granite Rapids (Server)",
		[174] = "Granite Rapids-D (Server)"
	};

	private static readonly Dictionary<int, string> AmdArch = new Dictionary<int, string>
	{
		[23] = "Zen / Zen+ / Zen 2 (cần thêm model cụ thể để phân biệt)",
		[25] = "Zen 3 / Zen 4 (cần thêm model cụ thể để phân biệt)",
		[26] = "Zen 5 (cần thêm model cụ thể để phân biệt)"
	};

	public static CpuSig DecodeSignature(string procId)
	{
		string text = Regex.Replace(procId ?? "", "[^0-9A-Fa-f]", "");
		if (text.Length < 16)
		{
			return null;
		}
		uint num;
		try
		{
			num = Convert.ToUInt32(text.Substring(text.Length - 8, 8), 16);
		}
		catch (FormatException)
		{
			return null;
		}
		CpuSig cpuSig = new CpuSig
		{
			Eax = num,
			Edx = "0x" + text.Substring(0, text.Length - 8).ToUpperInvariant()
		};
		cpuSig.Stepping = (int)(num & 0xF);
		cpuSig.BaseModel = (int)((num >> 4) & 0xF);
		cpuSig.BaseFamily = (int)((num >> 8) & 0xF);
		cpuSig.ExtModel = (int)((num >> 16) & 0xF);
		cpuSig.ExtFamily = (int)((num >> 20) & 0xFF);
		cpuSig.Family = ((cpuSig.BaseFamily == 15) ? (cpuSig.BaseFamily + cpuSig.ExtFamily) : cpuSig.BaseFamily);
		cpuSig.Model = ((cpuSig.BaseFamily == 6 || cpuSig.BaseFamily == 15) ? ((cpuSig.ExtModel << 4) + cpuSig.BaseModel) : cpuSig.BaseModel);
		return cpuSig;
	}

	public static string MicroArch(string vendor, int family, int model)
	{
		if (Regex.IsMatch(vendor ?? "", "(?i)intel") && family == 6 && IntelArch.TryGetValue(model, out var value))
		{
			return value;
		}
		if (Regex.IsMatch(vendor ?? "", "(?i)amd") && AmdArch.TryGetValue(family, out var value2))
		{
			return value2;
		}
		return "";
	}

	public static string CpuGen(string name)
	{
		name = name ?? "";
		Match match = Regex.Match(name, "(?i)Core\\s*\\(?TM\\)?\\s*Ultra\\s*([579])");
		if (match.Success)
		{
			return "Intel Core Ultra " + match.Groups[1].Value + " (Meteor Lake / Lunar Lake trở lên)";
		}
		match = Regex.Match(name, "(?i)i([3579])[- ](\\d{4,5})");
		if (match.Success)
		{
			string value = match.Groups[2].Value;
			string text = ((value.Length == 5 || value.StartsWith("1")) ? value.Substring(0, 2) : value.Substring(0, 1));
			return "Intel Core i" + match.Groups[1].Value + " - thế hệ " + text;
		}
		match = Regex.Match(name, "(?i)Ryzen\\s*([3579])\\s*(\\d{4})");
		if (match.Success)
		{
			return $"AMD Ryzen {match.Groups[1].Value} - dòng {match.Groups[2].Value.Substring(0, 1)}000";
		}
		return "";
	}

	public static string CleanHex(string s)
	{
		return Regex.Replace(Regex.Replace(s ?? "", "^0x", "", RegexOptions.IgnoreCase), "[^0-9A-Fa-f]", "").ToUpperInvariant();
	}

	public static string JedecName(string hex)
	{
		if (!Jep106.TryDecode(hex, out var bank, out var id))
		{
			return "";
		}
		return Jep106.Friendly(Jep106.Lookup(bank, id));
	}

	public static string RamVendor(string manufacturer, string partNumber)
	{
		string text = (manufacturer ?? "").Trim();
		bool flag = text.Length == 0 || Regex.IsMatch(text, "^(?i)(unknown|undefined|none|to be filled.*|n/?a|0+|F+|manufacturer\\d*|not specified)$");
		bool flag2 = Regex.IsMatch(text, "^(0x)?[0-9A-Fa-f]+$") && (text.Length <= 4 || Regex.IsMatch(text, "\\d"));
		if (!flag && !flag2)
		{
			if (Regex.IsMatch(text, "(?i)hynix|hyundai"))
			{
				return "SK hynix";
			}
			if (Regex.IsMatch(text, "(?i)samsung"))
			{
				return "Samsung";
			}
			if (Regex.IsMatch(text, "(?i)crucial"))
			{
				return "Crucial";
			}
			if (Regex.IsMatch(text, "(?i)micron"))
			{
				return "Micron";
			}
			if (Regex.IsMatch(text, "(?i)kingston"))
			{
				return "Kingston";
			}
			return text;
		}
		if (!flag && Jep106.TryDecode(text, out var bank, out var id))
		{
			string value = Jep106.Friendly(Jep106.Lookup(bank, id));
			return $"{value}   (mã JEDEC {CleanHex(text)}: bank {bank + 1}, 0x{id:X2})";
		}
		if (!flag)
		{
			return "Không xác định (mã \"" + text + "\" không có trong bảng JEDEC JEP106)";
		}
		return "Không xác định (SMBIOS không khai báo)";
	}

	public static string RamTypeDetail(long td)
	{
		if (td == 0L)
		{
			return "";
		}
		List<string> list = new List<string>();
		if ((td & 0x2000) != 0L)
		{
			list.Add("Registered (Buffered)");
		}
		if ((td & 0x4000) != 0L)
		{
			list.Add("Unbuffered (Unregistered)");
		}
		if ((td & 0x8000) != 0L)
		{
			list.Add("LRDIMM");
		}
		if ((td & 0x80) != 0L)
		{
			list.Add("Synchronous");
		}
		return string.Join(", ", list);
	}
}
