using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public static class FanVendorLogic
{
	public const string Dell = "dell";

	public const string Hp = "hp";

	public const string Lenovo = "lenovo";

	public const string Asus = "asus";

	public const string Msi = "msi";

	public const string Gigabyte = "gigabyte";

	public const uint AsusIoctl = 2237452u;

	public const uint AsusDsts = 1398035268u;

	public const uint AsusCpuFan = 1114131u;

	public const uint AsusGpuFan = 1114132u;

	public const uint AsusMidFan = 1114161u;

	public static string Vendor(string manufacturer)
	{
		string text = (manufacturer ?? "").Trim().ToLowerInvariant();
		if (text.Length == 0)
		{
			return "";
		}
		if (text.Contains("dell") || text.Contains("alienware"))
		{
			return "dell";
		}
		if (text.Contains("hewlett") || text == "hp" || text.StartsWith("hp ", StringComparison.Ordinal) || text.Contains("hp inc"))
		{
			return "hp";
		}
		if (text.Contains("lenovo"))
		{
			return "lenovo";
		}
		if (text.Contains("asus"))
		{
			return "asus";
		}
		if (text.Contains("micro-star") || text == "msi" || text.StartsWith("msi ", StringComparison.Ordinal))
		{
			return "msi";
		}
		if (text.Contains("gigabyte") || text.Contains("aorus"))
		{
			return "gigabyte";
		}
		return "";
	}

	public static IReadOnlyList<string> ProbesFor(string manufacturer)
	{
		return Vendor(manufacturer) switch
		{
			"dell" => (IReadOnlyList<string>)new string[1] { "dell" }, 
			"hp" => new string[2] { "hp-bios", "hp" }, 
			"lenovo" => new string[2] { "lenovo-legion", "lenovo" }, 
			"asus" => new string[2] { "asus-acpi", "asus" }, 
			"msi" => new string[1] { "msi" }, 
			"gigabyte" => new string[0], 
			_ => new string[4] { "asus", "lenovo", "hp", "dell" }, 
		};
	}

	public static bool Plausible(double rpm, double cpuLoadPercent)
	{
		if (double.IsNaN(rpm) || double.IsInfinity(rpm) || rpm <= 0.0 || rpm > 10000.0)
		{
			return false;
		}
		if (rpm < 100.0 && cpuLoadPercent >= 50.0)
		{
			return false;
		}
		return true;
	}

	public static bool IsHpFanRow(long baseUnits, string name)
	{
		if (baseUnits != 19)
		{
			return (name ?? "").IndexOf("fan", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	public static double HpRpm(double currentReading, double unitModifier)
	{
		return currentReading * Math.Pow(10.0, unitModifier);
	}

	public static List<double?> MsiParseFans(byte[] output)
	{
		List<double?> list = new List<double?>();
		if (output == null || output.Length < 3 || output[0] == 0)
		{
			return list;
		}
		for (int i = 0; i < 4; i++)
		{
			int num = 1 + i * 2;
			if (num + 1 >= output.Length)
			{
				break;
			}
			int num2 = (output[num] << 8) | output[num + 1];
			list.Add((num2 == 0) ? ((double?)null) : new double?(480000.0 / (double)num2));
		}
		return list;
	}

	public static byte[] MsiGetFanInput()
	{
		return new byte[32];
	}

	public static byte[] AsusDstsInput(uint deviceId)
	{
		byte[] array = new byte[16];
		BitConverter.GetBytes(1398035268u).CopyTo(array, 0);
		BitConverter.GetBytes(8u).CopyTo(array, 4);
		BitConverter.GetBytes(deviceId).CopyTo(array, 8);
		return array;
	}

	public static double? AsusDecodeRpm(int dstsResult)
	{
		int num = (dstsResult - 65536) & 0xFFFF;
		if (num <= 0 || num > 120)
		{
			return null;
		}
		return (double)num * 100.0;
	}

	public static bool GigabyteNoticeNeeded(string manufacturer, bool hasFan)
	{
		if (Vendor(manufacturer) == "gigabyte")
		{
			return !hasFan;
		}
		return false;
	}
}
