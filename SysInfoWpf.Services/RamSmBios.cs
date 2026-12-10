using System;
using System.Collections.Generic;
using System.Text;

namespace SysInfoWpf.Services;

public static class RamSmBios
{
	public sealed class RamModuleInfo
	{
		public string Slot = "";

		public long CapacityBytes;

		public string Type = "";

		public int SpeedMTs;

		public string FormFactor = "";

		public string Manufacturer = "";

		public string PartNumber = "";

		public string BankLocator = "";

		public string Source = "";

		public string Line()
		{
			string text = ((CapacityBytes > 0) ? (((double)CapacityBytes / 1073741824.0).ToString("0.#") + " GB") : "không rõ dung lượng");
			string text2 = ((SpeedMTs > 0) ? (SpeedMTs + " MT/s") : "tốc độ không rõ");
			string text3 = ((Manufacturer.Length > 0) ? Manufacturer : "hãng không rõ");
			string text4 = ((PartNumber.Length > 0) ? (" · " + PartNumber) : "");
			return ((Slot.Length > 0) ? Slot : "Khe không rõ") + ": " + text + " " + Type + " " + text2 + " · " + FormFactor + " · " + text3 + text4;
		}
	}

	public sealed class RamSystemInfo
	{
		public List<RamModuleInfo> Modules = new List<RamModuleInfo>();

		public long TotalBytes;

		public int? ChannelCount;

		public string EccKind = "";

		public bool EccPresent;

		public string Source = "";

		public string Error = "";

		public string ChannelText()
		{
			if (!ChannelCount.HasValue)
			{
				return "không xác định";
			}
			if (ChannelCount == 1)
			{
				return "single-channel";
			}
			if (ChannelCount == 2)
			{
				return "dual-channel";
			}
			if (ChannelCount == 4)
			{
				return "quad-channel";
			}
			int? channelCount = ChannelCount;
			return channelCount + "-channel (interleave)";
		}

		public string MainType()
		{
			foreach (RamModuleInfo module in Modules)
			{
				string text = (module.Type ?? "").Trim();
				if (text.Length != 0 && !text.Equals("Unknown", StringComparison.OrdinalIgnoreCase) && !text.Equals("Other", StringComparison.OrdinalIgnoreCase))
				{
					return text;
				}
			}
			return "";
		}

		public bool IsDdr5Family()
		{
			string text = MainType();
			if (!(text == "DDR5") && !(text == "LPDDR5"))
			{
				return text == "LPDDR5X";
			}
			return true;
		}

		public string FormClass()
		{
			if (MainType().ToUpperInvariant().StartsWith("LPDDR"))
			{
				return "Liền main (hàn thẳng)";
			}
			foreach (RamModuleInfo module in Modules)
			{
				string text = (module.FormFactor ?? "").ToUpperInvariant();
				if (text.Length != 0 && !(text == "UNKNOWN") && !(text == "OTHER"))
				{
					if (text.Contains("CAMM"))
					{
						return "CAMM (rời, chuẩn mới)";
					}
					if (text.Contains("SODIMM") || text.Contains("SO-DIMM"))
					{
						return "SODIMM (rời, laptop)";
					}
					if (text.Contains("ROW OF CHIPS") || text.Contains("DIE"))
					{
						return "Liền main (dãy chip)";
					}
					if (text.Contains("DIMM"))
					{
						return "DIMM (rời, desktop)";
					}
					return module.FormFactor;
				}
			}
			return "";
		}

		public string TypeDisplay()
		{
			return MainType();
		}
	}

	public static string MapSmbiosMemoryType(int code)
	{
		return code switch
		{
			1 => "Other", 
			2 => "Unknown", 
			3 => "DRAM", 
			4 => "EDRAM", 
			5 => "VRAM", 
			6 => "SRAM", 
			7 => "RAM", 
			8 => "ROM", 
			9 => "FLASH", 
			10 => "EEPROM", 
			11 => "FEPROM", 
			12 => "EPROM", 
			13 => "CDRAM", 
			14 => "3DRAM", 
			15 => "SDRAM", 
			16 => "SGRAM", 
			17 => "RDRAM", 
			18 => "DDR", 
			19 => "DDR2", 
			20 => "DDR2 FB-DIMM", 
			24 => "DDR3", 
			25 => "FBD2", 
			26 => "DDR4", 
			27 => "LPDDR", 
			28 => "LPDDR2", 
			29 => "LPDDR3", 
			30 => "LPDDR4", 
			31 => "Non-volatile (logic)", 
			32 => "HBM", 
			33 => "HBM2", 
			34 => "DDR5", 
			35 => "LPDDR5", 
			36 => "LPDDR5X", 
			_ => "Không rõ (type 0x" + code.ToString("X2") + ")", 
		};
	}

	public static string MapCimMemoryType(long code)
	{
		long num = code;
		if ((ulong)num <= 36uL)
		{
			switch ((int)num)
			{
			case 0:
				return "Unknown";
			case 1:
				return "Other";
			case 2:
				return "DRAM";
			case 3:
				return "SDRAM";
			case 4:
				return "SRAM";
			case 5:
				return "VRAM";
			case 6:
				return "EDO";
			case 7:
				return "EDRAM";
			case 8:
				return "BEDO";
			case 9:
				return "FPM";
			case 20:
				return "DDR";
			case 21:
				return "DDR2";
			case 22:
				return "DDR2 FB-DIMM";
			case 24:
				return "DDR3";
			case 25:
				return "FBD2";
			case 26:
				return "DDR4";
			case 27:
				return "LPDDR";
			case 28:
				return "LPDDR2";
			case 29:
				return "LPDDR3";
			case 30:
				return "LPDDR4";
			case 31:
				return "Non-volatile (logic)";
			case 32:
				return "HBM";
			case 33:
				return "HBM2";
			case 34:
				return "DDR5";
			case 35:
				return "LPDDR5";
			case 36:
				return "LPDDR5X";
			}
		}
		return "Không rõ (type " + code + ")";
	}

	public static string MapSmbiosFormFactor(int code)
	{
		return code switch
		{
			1 => "Other", 
			2 => "Unknown", 
			3 => "SIMM", 
			4 => "SIP", 
			5 => "Chip", 
			6 => "DIP", 
			7 => "ZIP", 
			8 => "Proprietary Card", 
			9 => "DIMM", 
			10 => "TSOP", 
			11 => "Row of chips", 
			12 => "RIMM", 
			13 => "SODIMM", 
			14 => "SRIMM", 
			15 => "FB-DIMM", 
			16 => "Die", 
			17 => "CAMM", 
			18 => "CUDIMM", 
			19 => "CSODIMM", 
			_ => "", 
		};
	}

	public static string MapCimFormFactor(long code)
	{
		if ((ulong)code <= 24uL)
		{
			switch ((int)code)
			{
			case 0:
				return "Unknown";
			case 1:
				return "Other";
			case 2:
				return "SIP";
			case 3:
				return "DIP";
			case 4:
				return "ZIP";
			case 5:
				return "SOJ";
			case 6:
				return "Proprietary";
			case 7:
				return "SIMM";
			case 8:
				return "DIMM";
			case 9:
				return "TSOP";
			case 10:
				return "PGA";
			case 11:
				return "RIMM";
			case 12:
				return "SODIMM";
			case 13:
				return "SRIMM";
			case 14:
				return "SMD";
			case 15:
				return "SSMP";
			case 16:
				return "QFP";
			case 17:
				return "TQFP";
			case 18:
				return "SOIC";
			case 19:
				return "LCC";
			case 20:
				return "PLCC";
			case 21:
				return "BGA";
			case 22:
				return "FPBGA";
			case 23:
				return "LGA";
			case 24:
				return "FB-DIMM";
			}
		}
		return "";
	}

	public static string MapEccKind(int code, out bool present)
	{
		present = false;
		switch (code)
		{
		case 3:
			return "Không ECC";
		case 4:
			present = true;
			return "Parity";
		case 5:
			present = true;
			return "ECC 1 bit";
		case 6:
			present = true;
			return "ECC đa bit";
		case 7:
			present = true;
			return "CRC";
		case 1:
			return "ECC (loại khác)";
		default:
			return "";
		}
	}

	public static RamSystemInfo ParseSmbiosTable(byte[] raw)
	{
		RamSystemInfo ramSystemInfo = new RamSystemInfo
		{
			Source = "SMBIOS"
		};
		if (raw == null || raw.Length < 4)
		{
			ramSystemInfo.Error = "Bảng SMBIOS rỗng.";
			return ramSystemInfo;
		}
		int num = 0;
		if (raw.Length >= 12 && raw[0] == 82 && raw[1] == 83 && raw[2] == 77 && raw[3] == 66)
		{
			num = 12;
		}
		int? num2 = null;
		bool flag = false;
		while (num + 4 <= raw.Length)
		{
			int num3 = raw[num];
			int num4 = raw[num + 1];
			if (num3 == 127 || num4 < 4 || num + num4 > raw.Length)
			{
				break;
			}
			try
			{
				switch (num3)
				{
				case 16:
					ParseType16(raw, num, num4, ramSystemInfo);
					break;
				case 17:
					ParseType17(raw, num, num4, ramSystemInfo);
					break;
				case 20:
					flag = true;
					if (num4 >= 19)
					{
						int num5 = raw[num + 17];
						if (num5 != 255 && (!num2.HasValue || num5 > num2.Value))
						{
							num2 = num5;
						}
					}
					break;
				}
			}
			catch
			{
			}
			int i;
			for (i = num + num4; i + 1 < raw.Length; i++)
			{
				if (raw[i] == 0 && raw[i + 1] == 0)
				{
					i += 2;
					break;
				}
			}
			num = i;
		}
		foreach (RamModuleInfo module in ramSystemInfo.Modules)
		{
			ramSystemInfo.TotalBytes += module.CapacityBytes;
		}
		if (flag && num2.HasValue)
		{
			ramSystemInfo.ChannelCount = ((num2.Value <= 0) ? 1 : num2.Value);
		}
		else
		{
			ramSystemInfo.ChannelCount = null;
		}
		return ramSystemInfo;
	}

	private static void ParseType16(byte[] raw, int p, int len, RamSystemInfo info)
	{
		if (len >= 7)
		{
			string text = MapEccKind(raw[p + 6], out var present);
			if (text.Length > 0)
			{
				info.EccKind = text;
				info.EccPresent = present;
			}
		}
	}

	private static void ParseType17(byte[] raw, int p, int len, RamSystemInfo info)
	{
		RamModuleInfo ramModuleInfo = new RamModuleInfo
		{
			Source = "SMBIOS"
		};
		if (len >= 14)
		{
			int num = raw[p + 12] | (raw[p + 13] << 8);
			if (num == 0 || num == 65535)
			{
				ramModuleInfo.CapacityBytes = 0L;
			}
			else if (num == 32767 && len >= 32)
			{
				long num2 = (long)((raw[p + 28] | ((ulong)raw[p + 29] << 8) | ((ulong)raw[p + 30] << 16) | ((ulong)raw[p + 31] << 24)) & 0x7FFFFFFF);
				ramModuleInfo.CapacityBytes = num2 * 1024 * 1024;
			}
			else if ((num & 0x8000) != 0)
			{
				ramModuleInfo.CapacityBytes = (long)(num & 0x7FFF) * 1024L;
			}
			else
			{
				ramModuleInfo.CapacityBytes = (long)num * 1024L * 1024;
			}
		}
		if (len >= 15)
		{
			ramModuleInfo.FormFactor = MapSmbiosFormFactor(raw[p + 14]);
		}
		if (len >= 17)
		{
			ramModuleInfo.Slot = GetString(raw, p + len, raw[p + 16]);
		}
		if (len >= 18)
		{
			ramModuleInfo.BankLocator = GetString(raw, p + len, raw[p + 17]);
		}
		if (len >= 19)
		{
			ramModuleInfo.Type = MapSmbiosMemoryType(raw[p + 18]);
		}
		if (len >= 23)
		{
			int num3 = raw[p + 21] | (raw[p + 22] << 8);
			if (num3 == 65535 && len >= 88)
			{
				num3 = (raw[p + 84] | (raw[p + 85] << 8) | (raw[p + 86] << 16) | (raw[p + 87] << 24)) & 0x7FFFFFFF;
			}
			if (num3 > 0 && num3 != 65535 && num3 < 1000000)
			{
				ramModuleInfo.SpeedMTs = num3;
			}
		}
		if (len >= 24)
		{
			ramModuleInfo.Manufacturer = Clean(GetString(raw, p + len, raw[p + 23]));
		}
		if (len >= 27)
		{
			ramModuleInfo.PartNumber = Clean(GetString(raw, p + len, raw[p + 26]));
		}
		if (ramModuleInfo.CapacityBytes > 0)
		{
			info.Modules.Add(ramModuleInfo);
		}
	}

	private static string GetString(byte[] raw, int stringsStart, int index)
	{
		if (index == 0)
		{
			return "";
		}
		int num = 1;
		int i;
		for (i = stringsStart; i < raw.Length; i++)
		{
			if (num >= index)
			{
				break;
			}
			if (raw[i] == 0)
			{
				num++;
			}
		}
		if (i >= raw.Length || num != index)
		{
			return "";
		}
		int j;
		for (j = i; j < raw.Length && raw[j] != 0; j++)
		{
		}
		try
		{
			return Encoding.ASCII.GetString(raw, i, j - i);
		}
		catch
		{
			return "";
		}
	}

	private static string Clean(string s)
	{
		return (s ?? "").Trim().Replace("\0", "");
	}
}
