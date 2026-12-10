using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class GpuBoardInfo
{
	private static readonly Dictionary<ushort, string> Vendors = new Dictionary<ushort, string>
	{
		[4136] = "Dell",
		[4156] = "HP",
		[6058] = "Lenovo",
		[4133] = "Acer",
		[4163] = "ASUS",
		[5218] = "MSI",
		[5197] = "Samsung",
		[5208] = "Gigabyte",
		[4473] = "Toshiba / Dynabook",
		[5421] = "Quanta",
		[5464] = "Clevo",
		[7429] = "Tongfang",
		[7538] = "Xiaomi",
		[6629] = "Huawei",
		[5140] = "Microsoft (Surface)",
		[4203] = "Apple",
		[32902] = "Intel",
		[4318] = "NVIDIA",
		[4098] = "AMD",
		[4130] = "AMD",
		[6217] = "ASRock",
		[5481] = "Palit",
		[6510] = "PNY",
		[6618] = "Zotac",
		[6988] = "Galax / KFA2",
		[14402] = "EVGA",
		[29559] = "Colorful",
		[7586] = "Sapphire",
		[5260] = "PowerColor",
		[5762] = "XFX",
		[5963] = "PC Partner",
		[4272] = "Gainward",
		[6860] = "Point of View",
		[6744] = "Razer",
		[5940] = "Fujitsu",
		[4303] = "Fujitsu",
		[5681] = "Packard Bell",
		[5385] = "First International (FIC)",
		[4209] = "Mitac"
	};

	public static ushort SubsystemVendorId(string pnp)
	{
		Match match = Regex.Match(pnp ?? "", "SUBSYS_([0-9A-F]{4})([0-9A-F]{4})", RegexOptions.IgnoreCase);
		if (!match.Success)
		{
			return 0;
		}
		return ushort.Parse(match.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
	}

	public static ushort SubsystemVendorId(uint subSysId)
	{
		return (ushort)(subSysId & 0xFFFF);
	}

	public static string BoardPartnerText(uint subSysId, uint chipVendorId)
	{
		if (subSysId == 0)
		{
			return "";
		}
		ushort num = SubsystemVendorId(subSysId);
		ushort num2 = (ushort)(subSysId >> 16);
		if (num == 0)
		{
			return "";
		}
		string text = string.Format(CultureInfo.InvariantCulture, "{0:X4}:{1:X4}", num, num2);
		if (!Vendors.TryGetValue(num, out var value))
		{
			return "Mã hãng " + text + " (chưa có trong bảng tên hãng - tra \"PCI subsystem " + num.ToString("X4", CultureInfo.InvariantCulture) + "\")";
		}
		string text2 = ((num == chipVendorId) ? "   - bản thiết kế gốc của hãng chip" : "");
		return value + "   (Subsystem " + text + ")" + text2;
	}

	public static string ReadVbios(string pnpInstanceId)
	{
		if (string.IsNullOrWhiteSpace(pnpInstanceId))
		{
			return "";
		}
		try
		{
			string text;
			using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum\\" + pnpInstanceId.Trim()))
			{
				text = registryKey?.GetValue("Driver") as string;
			}
			if (string.IsNullOrWhiteSpace(text))
			{
				return "";
			}
			using RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Class\\" + text.Trim());
			if (registryKey2 == null)
			{
				return "";
			}
			string[] array = new string[2] { "HardwareInformation.BiosString", "HardwareInformation.BiosVersion" };
			foreach (string name in array)
			{
				string text2 = AsText(registryKey2.GetValue(name));
				if (text2.Length > 0)
				{
					return text2;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuBoardInfo.Vbios", ex);
		}
		return "";
	}

	private static string AsText(object o)
	{
		string text = "";
		if (o is string text2)
		{
			text = text2;
		}
		else if (o is string[] value)
		{
			text = string.Join(" ", value);
		}
		else if (o is byte[] array && array.Length >= 2)
		{
			text = Encoding.Unicode.GetString(array);
		}
		text = text.Replace("\0", " ");
		text = Regex.Replace(text, "\\s+", " ").Trim();
		if (text.Length <= 120)
		{
			return text;
		}
		return text.Substring(0, 120);
	}
}
