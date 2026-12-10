using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class SpdTimings
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static readonly int[] Ddr4Bins = new int[7] { 1600, 1866, 2133, 2400, 2666, 2933, 3200 };

	private static readonly int[] Ddr5Bins = new int[15]
	{
		3200, 3600, 4000, 4400, 4800, 5200, 5600, 6000, 6400, 6800,
		7200, 7600, 8000, 8400, 8800
	};

	public static string ShortName(string sensorName)
	{
		string text = (sensorName ?? "").Trim();
		int num = text.IndexOf(' ');
		if (num <= 0)
		{
			return text;
		}
		return text.Substring(0, num);
	}

	public static bool IsDdr5(SpdModule m)
	{
		if (m != null)
		{
			if (!m.Ns.ContainsKey("tRFCsb"))
			{
				return m.Ns.ContainsKey("tRFCsb_dlr");
			}
			return true;
		}
		return false;
	}

	public static int Cycles(double tNs, double tCkNs, bool ddr5)
	{
		if (!(tNs > 0.0) || !(tCkNs > 0.0))
		{
			return 0;
		}
		long num = (long)Math.Round(tNs * 1000.0);
		long num2 = (long)Math.Round(tCkNs * 1000.0);
		if (num2 <= 0)
		{
			return 0;
		}
		if (!ddr5)
		{
			return (int)((num * 1000 / num2 + 974) / 1000);
		}
		return (int)((num * 997 / num2 + 1000) / 1000);
	}

	public static int RatedMts(double tCkNs, bool ddr5)
	{
		if (!(tCkNs > 0.0))
		{
			return 0;
		}
		double num = 2000.0 / tCkNs;
		int[] array = (ddr5 ? Ddr5Bins : Ddr4Bins);
		foreach (int num2 in array)
		{
			if (Math.Abs(num - (double)num2) <= (double)num2 * 0.02)
			{
				return num2;
			}
		}
		return (int)(Math.Round(num / 2.0) * 2.0);
	}

	public static string Summary(SpdModule m)
	{
		if (m == null || !m.Ns.TryGetValue("tCKAVGmin", out var tck) || !(tck > 0.0))
		{
			return "";
		}
		bool d5 = IsDdr5(m);
		int num = RatedMts(tck, d5);
		int num2 = C("tAA");
		int num3 = C("tRCD");
		int num4 = C("tRP");
		int num5 = C("tRAS");
		List<string> list = new List<string> { (d5 ? "DDR5-" : "DDR4-") + num.ToString(Inv) + " JEDEC" };
		if (num2 > 0)
		{
			list.Add("CL" + num2 + "-" + num3 + "-" + num4 + "-" + num5);
		}
		string[] array = new string[3] { "tRC", "tWR", "tRFC1" };
		foreach (string text in array)
		{
			int num6 = C(text);
			if (num6 > 0)
			{
				list.Add(text + " " + num6);
			}
		}
		string text2 = (m.Ns.TryGetValue("tAA", out var value) ? ("   (tAA " + value.ToString("0.00", Inv) + " ns, tCK " + tck.ToString("0.000", Inv) + " ns)") : "");
		return string.Join("  ·  ", list) + text2;
		int C(string k)
		{
			if (!m.Ns.TryGetValue(k, out var value2))
			{
				return 0;
			}
			return Cycles(value2, tck, d5);
		}
	}

	public static SpdModule Match(IReadOnlyList<SpdModule> mods, string partNumber, int ordinal)
	{
		if (mods == null || mods.Count == 0)
		{
			return null;
		}
		string pn = N(partNumber);
		if (pn.Length >= 6)
		{
			SpdModule spdModule = mods.FirstOrDefault((SpdModule x) =>
			{
				string text = N(x.PartNumber);
				return text.Length >= 6 && (text.Contains(pn) || pn.Contains(text));
			});
			if (spdModule != null)
			{
				return spdModule;
			}
		}
		List<SpdModule> list = mods.OrderBy((SpdModule x) => x.Index).ToList();
		if (ordinal < 1 || ordinal > list.Count)
		{
			return null;
		}
		return list[ordinal - 1];
		static string N(string s)
		{
			return Regex.Replace((s ?? "").ToUpperInvariant(), "[^A-Z0-9]", "");
		}
	}
}
