using System;
using System.Collections.Generic;
using System.Globalization;

namespace SysInfoWpf.Services;

public static class PciIdsDb
{
	private static volatile Dictionary<uint, string> _dev;

	private static Dictionary<uint, string> _ven;

	private static string _source;

	public static string Source
	{
		get
		{
			_ = Dev;
			return _source ?? "";
		}
	}

	private static Dictionary<uint, string> Dev
	{
		get
		{
			Dictionary<uint, string> dev = _dev;
			if (dev != null)
			{
				return dev;
			}
			Dictionary<uint, string> dictionary = new Dictionary<uint, string>();
			Dictionary<uint, string> dictionary2 = new Dictionary<uint, string>();
			string source = "";
			try
			{
				byte[] array = HwDbCache.TryReadVerified("pciids", out var version);
				if (array != null)
				{
					(string[] Cols, List<string[]> Rows) tuple = HwDbCache.ParseTsvGz(array);
					string[] item = tuple.Cols;
					List<string[]> item2 = tuple.Rows;
					int num = Array.IndexOf(item, "Vendor");
					int num2 = Array.IndexOf(item, "Device");
					int num3 = Array.IndexOf(item, "VendorName");
					int num4 = Array.IndexOf(item, "DeviceName");
					if (num >= 0 && num2 >= 0 && num4 >= 0)
					{
						int num5 = Math.Max(Math.Max(num, num2), Math.Max(num4, num3));
						foreach (string[] item3 in item2)
						{
							if (item3.Length > num5 && uint.TryParse(item3[num], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result) && uint.TryParse(item3[num2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result2))
							{
								dictionary[(result << 16) | result2] = item3[num4].Trim();
								if (num3 >= 0 && !dictionary2.ContainsKey(result))
								{
									dictionary2[result] = item3[num3].Trim();
								}
							}
						}
						source = "PCI ID Repository - máy chủ CA05 (bộ PCI ID v" + version.ToString(CultureInfo.InvariantCulture) + ")";
					}
				}
			}
			catch (Exception)
			{
				dictionary.Clear();
				dictionary2.Clear();
			}
			_ven = dictionary2;
			_source = source;
			_dev = dictionary;
			return dictionary;
		}
	}

	public static void Reload()
	{
		_dev = null;
	}

	public static string DeviceName(uint vendorId, uint deviceId)
	{
		if (vendorId == 0 || deviceId == 0)
		{
			return null;
		}
		if (!Dev.TryGetValue((vendorId << 16) | (deviceId & 0xFFFF), out var value))
		{
			return null;
		}
		return value;
	}

	public static string VendorName(uint vendorId)
	{
		_ = Dev;
		Dictionary<uint, string> ven = _ven;
		if (ven == null || !ven.TryGetValue(vendorId, out var value))
		{
			return null;
		}
		return value;
	}
}
