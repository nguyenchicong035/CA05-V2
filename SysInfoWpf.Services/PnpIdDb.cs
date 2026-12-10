using System;
using System.Collections.Generic;
using System.Globalization;

namespace SysInfoWpf.Services;

public static class PnpIdDb
{
	private static volatile Dictionary<string, string> _map;

	private static string _source;

	public static string Source
	{
		get
		{
			_ = Map;
			return _source ?? "";
		}
	}

	public static int Count => Map.Count;

	private static Dictionary<string, string> Map
	{
		get
		{
			Dictionary<string, string> map = _map;
			if (map != null)
			{
				return map;
			}
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			string source = "";
			try
			{
				byte[] array = HwDbCache.TryReadVerified("pnp", out var version);
				if (array != null)
				{
					(string[] Cols, List<string[]> Rows) tuple = HwDbCache.ParseTsvGz(array);
					string[] item = tuple.Cols;
					List<string[]> item2 = tuple.Rows;
					int num = Array.IndexOf(item, "Code");
					int num2 = Array.IndexOf(item, "Company");
					if (num >= 0 && num2 >= 0)
					{
						foreach (string[] item3 in item2)
						{
							if (item3.Length > Math.Max(num, num2) && item3[num].Length == 3 && item3[num2].Trim().Length > 0)
							{
								dictionary[item3[num]] = item3[num2].Trim();
							}
						}
						source = "UEFI PNP ID Registry - máy chủ CA05 (bộ PNP v" + version.ToString(CultureInfo.InvariantCulture) + ")";
					}
				}
			}
			catch (Exception)
			{
				dictionary.Clear();
			}
			_source = source;
			_map = dictionary;
			return dictionary;
		}
	}

	public static void Reload()
	{
		_map = null;
	}

	public static string Lookup(string code)
	{
		if (string.IsNullOrEmpty(code) || code.Length != 3)
		{
			return null;
		}
		if (!Map.TryGetValue(code, out var value))
		{
			return null;
		}
		return value;
	}
}
