using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class RamSlotMath
{
	private static readonly Regex RxChannel = new Regex("CHANNEL\\s*[-_]?\\s*([A-H])(?![A-Z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RxDimmLetter = new Regex("DIMM\\s*[-_]?\\s*([A-H])(?![A-Z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RxShort = new Regex("^\\s*([A-H])\\s*[-_]?\\s*\\d\\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RxCh = new Regex("\\bCH\\s*[-_]?\\s*([A-H])\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RxController = new Regex("(?<![A-Z])(?:CONTROLLER|CTRL|MC)\\s*[-_]?\\s*(\\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RxCap = new Regex("^\\s*([\\d.,]+)\\s*(MB|GB|TB)\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static string ChannelOf(string locator, string bank = "")
	{
		string[] array = new string[2]
		{
			locator ?? "",
			bank ?? ""
		};
		foreach (string text in array)
		{
			if (text.Length != 0)
			{
				Match match = RxChannel.Match(text);
				if (match.Success)
				{
					return match.Groups[1].Value.ToUpperInvariant();
				}
				match = RxCh.Match(text);
				if (match.Success)
				{
					return match.Groups[1].Value.ToUpperInvariant();
				}
				match = RxDimmLetter.Match(text);
				if (match.Success)
				{
					return match.Groups[1].Value.ToUpperInvariant();
				}
				match = RxShort.Match(text);
				if (match.Success)
				{
					return match.Groups[1].Value.ToUpperInvariant();
				}
			}
		}
		return "";
	}

	public static string ChannelKeyOf(string locator, string bank = "")
	{
		string text = ChannelOf(locator, bank);
		if (text.Length == 0)
		{
			return "";
		}
		string[] array = new string[2]
		{
			locator ?? "",
			bank ?? ""
		};
		foreach (string input in array)
		{
			Match match = RxController.Match(input);
			if (match.Success)
			{
				return match.Groups[1].Value + "-" + text;
			}
		}
		return text;
	}

	public static string ChannelMode(IEnumerable<string> populatedChannels)
	{
		int num = (populatedChannels ?? Enumerable.Empty<string>()).Where((string c) => !string.IsNullOrEmpty(c)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
		if (num <= 0)
		{
			return "";
		}
		return num switch
		{
			1 => "Kênh đơn (Single Channel)", 
			2 => "Kênh đôi (Dual Channel)", 
			_ => num + " kênh (Multi Channel)", 
		};
	}

	public static bool IsLpddrType(int smbiosMemoryType)
	{
		if (smbiosMemoryType != 27 && smbiosMemoryType != 28 && smbiosMemoryType != 29 && smbiosMemoryType != 30 && smbiosMemoryType != 35)
		{
			return smbiosMemoryType == 36;
		}
		return true;
	}

	public static bool IsOnboardDevice(int smbiosMemoryType, int cimFormFactor, string smbiosFormFactor = null, string smbiosTypeName = null)
	{
		if (IsLpddrType(smbiosMemoryType))
		{
			return true;
		}
		if (cimFormFactor == 14 || cimFormFactor == 21 || cimFormFactor == 22)
		{
			return true;
		}
		if ((smbiosTypeName ?? "").Trim().StartsWith("LPDDR", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		string text = (smbiosFormFactor ?? "").Trim();
		if (!text.Equals("Row of chips", StringComparison.OrdinalIgnoreCase) && !text.Equals("Die", StringComparison.OrdinalIgnoreCase))
		{
			return text.Equals("Chip", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static bool AllNonRemovable(IEnumerable<(bool? Removable, int CimFormFactor)> devices)
	{
		int num = 0;
		bool flag;
		foreach (var item2 in devices ?? Enumerable.Empty<(bool?, int)>())
		{
			num++;
			bool? item = item2.Removable;
			flag = false;
			if (item != flag)
			{
				flag = false;
			}
			else
			{
				if (item2.CimFormFactor != 8 && item2.CimFormFactor != 12 && item2.CimFormFactor != 13)
				{
					continue;
				}
				flag = false;
			}
			goto IL_0081;
		}
		return num > 0;
		IL_0081:
		return flag;
	}

	internal static bool TryParseGb(string cap, out double gb)
	{
		gb = 0.0;
		Match match = RxCap.Match(cap ?? "");
		if (!match.Success)
		{
			return false;
		}
		if (!double.TryParse(match.Groups[1].Value.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || result <= 0.0)
		{
			return false;
		}
		string text = match.Groups[2].Value.ToUpperInvariant();
		ref double reference = ref gb;
		double num;
		if (text == "MB")
		{
			num = result / 1024.0;
		}
		else
		{
			num = ((text == "TB") ? (result * 1024.0) : result);
		}
		reference = num;
		return true;
	}

	public static List<RamSlotCell> Layout(IReadOnlyList<(string Locator, string Capacity, string Detail, bool Onboard)> mods, int totalSlots, bool soldered)
	{
		List<RamSlotCell> list = new List<RamSlotCell>();
		RamSlotCell ramSlotCell = null;
		double num = 0.0;
		bool flag = true;
		if (mods != null)
		{
			for (int i = 0; i < mods.Count; i++)
			{
				(string, string, string, bool) tuple = mods[i];
				if (tuple.Item4 | soldered)
				{
					if (TryParseGb(tuple.Item2, out var gb))
					{
						num += gb;
					}
					else
					{
						flag = false;
					}
					if (ramSlotCell == null)
					{
						ramSlotCell = new RamSlotCell
						{
							Occupied = true,
							Onboard = true,
							ModuleIndex = i,
							Detail = (tuple.Item3 ?? ""),
							Capacity = (tuple.Item2 ?? "")
						};
					}
					ramSlotCell.OnboardCount++;
				}
				else
				{
					list.Add(new RamSlotCell
					{
						Locator = (tuple.Item1 ?? "").Trim(),
						Channel = ChannelOf(tuple.Item1),
						ChannelKey = ChannelKeyOf(tuple.Item1),
						Capacity = (tuple.Item2 ?? ""),
						Detail = (tuple.Item3 ?? ""),
						Occupied = true,
						Onboard = false,
						ModuleIndex = i
					});
				}
			}
		}
		list = list.OrderBy((RamSlotCell c) => (c.Channel.Length != 0) ? c.Channel : "~", StringComparer.Ordinal).ThenBy((RamSlotCell c) => c.Locator, StringComparer.OrdinalIgnoreCase).ToList();
		if (ramSlotCell != null)
		{
			if (ramSlotCell.OnboardCount > 1)
			{
				ramSlotCell.Capacity = ((flag && num > 0.0) ? FormatGb(num) : "");
			}
			list.Insert(0, ramSlotCell);
		}
		int val = ((!soldered && totalSlots > 0) ? Math.Max(0, totalSlots - (mods?.Count ?? 0)) : 0);
		for (int num2 = 0; num2 < Math.Min(val, 8); num2++)
		{
			list.Add(new RamSlotCell
			{
				Occupied = false,
				Locator = "Khe trống"
			});
		}
		return list;
	}

	public static string FormatGb(double gb, IFormatProvider culture = null)
	{
		double num = Math.Round(gb);
		if (!(Math.Abs(gb - num) < 0.05))
		{
			return gb.ToString("0.0", culture ?? CultureInfo.InvariantCulture) + " GB";
		}
		return num.ToString("0", CultureInfo.InvariantCulture) + " GB";
	}
}
