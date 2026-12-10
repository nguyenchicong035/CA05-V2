using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public static class EcFanLogic
{
	public sealed class FanReg
	{
		public string Name;

		public byte Lo;

		public byte? Hi;

		public double Scale = 1.0;
	}

	public sealed class Plan
	{
		public string Family;

		public List<FanReg> Fans = new List<FanReg>();
	}

	public const double MinRpm = 300.0;

	public const double MaxRpm = 9000.0;

	private static readonly Dictionary<string, byte> YogaTable = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase)
	{
		["82N7"] = 6,
		["81TD"] = 6,
		["82KU"] = 6,
		["80V2"] = 6,
		["81C3"] = 6,
		["82A2"] = 6,
		["82A3"] = 6,
		["81YM"] = 6,
		["82FG"] = 6,
		["83AK"] = 6,
		["81X1"] = 6,
		["83E2"] = 254
	};

	public static byte? YogaRegister(string model)
	{
		string text = (model ?? "").Trim();
		if (text.Length < 4)
		{
			return null;
		}
		if (!YogaTable.TryGetValue(text.Substring(0, 4), out var value))
		{
			return null;
		}
		return value;
	}

	public static Plan PlanFor(string manufacturer, string model, string family)
	{
		string text = FanVendorLogic.Vendor(manufacturer);
		string text2 = (model ?? "").Trim();
		string text3 = (family ?? "").Trim();
		if (text == "lenovo")
		{
			if (text2.IndexOf("ThinkPad", StringComparison.OrdinalIgnoreCase) >= 0 || text3.IndexOf("ThinkPad", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return new Plan
				{
					Family = "thinkpad",
					Fans = 
					{
						new FanReg
						{
							Name = "Fan",
							Lo = 132,
							Hi = (byte)133
						}
					}
				};
			}
			byte? b = YogaRegister(text2);
			if (b.HasValue)
			{
				return new Plan
				{
					Family = "yoga",
					Fans = 
					{
						new FanReg
						{
							Name = "Fan",
							Lo = b.Value,
							Scale = 100.0
						}
					}
				};
			}
			return null;
		}
		if (text == "hp")
		{
			string text4 = text2 + " " + text3;
			if (text4.IndexOf("OMEN", StringComparison.OrdinalIgnoreCase) >= 0 || text4.IndexOf("Victus", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return new Plan
				{
					Family = "omen",
					Fans = 
					{
						new FanReg
						{
							Name = "CPU Fan",
							Lo = 176,
							Hi = (byte)177
						},
						new FanReg
						{
							Name = "GPU Fan",
							Lo = 178,
							Hi = (byte)179
						}
					}
				};
			}
		}
		return null;
	}

	public static double? Decode(FanReg reg, byte lo, byte? hi)
	{
		if (reg == null)
		{
			return null;
		}
		double num = (reg.Hi.HasValue ? ((double)(hi.HasValue ? ((hi.Value << 8) | lo) : (-1))) : ((double)(int)lo * reg.Scale));
		if (!(num >= 300.0) || !(num <= 9000.0))
		{
			return null;
		}
		return num;
	}
}
