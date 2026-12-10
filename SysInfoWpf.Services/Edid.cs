using System;
using System.Collections.Generic;
using System.Text;

namespace SysInfoWpf.Services;

public sealed class Edid
{
	public string PnP;

	public string Product;

	public string Ver;

	public string Input;

	public string Depth;

	public string Iface;

	public string Name;

	public string Hdr;

	public int Week;

	public int Year;

	public int Wcm;

	public int Hcm;

	public int Wmm;

	public int Hmm;

	public int VMin;

	public int VMax;

	public int HMin;

	public int HMax;

	public int MaxLum;

	public double Gamma;

	public bool SRgbFlag;

	public bool BT2020;

	public double Rx;

	public double Ry;

	public double Gx;

	public double Gy;

	public double Bx;

	public double By;

	public double Wx;

	public double Wy;

	public List<EdidMode> Modes = new List<EdidMode>();

	private static readonly string[] Depths = new string[7] { "Không khai báo", "6 bit", "8 bit", "10 bit", "12 bit", "14 bit", "16 bit" };

	private static readonly string[] Ifaces = new string[6] { "Không khai báo", "DVI", "HDMI-a", "HDMI-b", "MDDI", "DisplayPort / eDP" };

	public static Edid Parse(byte[] e)
	{
		if (e == null || e.Length < 128)
		{
			return null;
		}
		Edid edid = new Edid();
		int num = (e[8] << 8) | e[9];
		edid.PnP = new string(new char[3]
		{
			(char)(64 + ((num >> 10) & 0x1F)),
			(char)(64 + ((num >> 5) & 0x1F)),
			(char)(64 + (num & 0x1F))
		});
		edid.Product = ((e[11] << 8) | e[10]).ToString("X4");
		edid.Week = e[16];
		edid.Year = 1990 + e[17];
		edid.Ver = e[18] + "." + e[19];
		int num2 = e[20];
		if ((num2 & 0x80) != 0)
		{
			edid.Input = "Digital";
			int num3 = (num2 >> 4) & 7;
			edid.Depth = ((num3 < Depths.Length) ? Depths[num3] : "");
			int num4 = num2 & 0xF;
			edid.Iface = ((num4 < Ifaces.Length) ? Ifaces[num4] : "");
		}
		else
		{
			edid.Input = "Analog (VGA)";
		}
		edid.Wcm = e[21];
		edid.Hcm = e[22];
		if (e[23] != byte.MaxValue)
		{
			edid.Gamma = Math.Round((double)(e[23] + 100) / 100.0, 2);
		}
		edid.SRgbFlag = (e[24] & 4) != 0;
		int num5 = e[25];
		int num6 = e[26];
		edid.Rx = (double)((e[27] << 2) | ((num5 >> 6) & 3)) / 1024.0;
		edid.Ry = (double)((e[28] << 2) | ((num5 >> 4) & 3)) / 1024.0;
		edid.Gx = (double)((e[29] << 2) | ((num5 >> 2) & 3)) / 1024.0;
		edid.Gy = (double)((e[30] << 2) | (num5 & 3)) / 1024.0;
		edid.Bx = (double)((e[31] << 2) | ((num6 >> 6) & 3)) / 1024.0;
		edid.By = (double)((e[32] << 2) | ((num6 >> 4) & 3)) / 1024.0;
		edid.Wx = (double)((e[33] << 2) | ((num6 >> 2) & 3)) / 1024.0;
		edid.Wy = (double)((e[34] << 2) | (num6 & 3)) / 1024.0;
		int[] array = new int[4] { 54, 72, 90, 108 };
		foreach (int num7 in array)
		{
			if (num7 + 17 >= e.Length)
			{
				break;
			}
			double num8 = (double)((e[num7 + 1] << 8) | e[num7]) * 10000.0;
			if (num8 > 0.0)
			{
				int num9 = e[num7 + 2] + (((e[num7 + 4] >> 4) & 0xF) << 8);
				int num10 = e[num7 + 3] + ((e[num7 + 4] & 0xF) << 8);
				int num11 = e[num7 + 5] + (((e[num7 + 7] >> 4) & 0xF) << 8);
				int num12 = e[num7 + 6] + ((e[num7 + 7] & 0xF) << 8);
				int num13 = num9 + num10;
				int num14 = num11 + num12;
				if (num13 > 0 && num14 > 0 && num9 > 0)
				{
					edid.Modes.Add(new EdidMode
					{
						W = num9,
						H = num11,
						Hz = Math.Round(num8 / ((double)num13 * (double)num14), 1)
					});
					if (edid.Wmm == 0 && e[num7 + 12] > 0)
					{
						edid.Wmm = e[num7 + 12] + (((e[num7 + 14] >> 4) & 0xF) << 8);
						edid.Hmm = e[num7 + 13] + ((e[num7 + 14] & 0xF) << 8);
					}
				}
			}
			else if (e[num7 + 3] == 253)
			{
				edid.VMin = e[num7 + 5];
				edid.VMax = e[num7 + 6];
				edid.HMin = e[num7 + 7];
				edid.HMax = e[num7 + 8];
			}
			else if (e[num7 + 3] == 252)
			{
				StringBuilder stringBuilder = new StringBuilder();
				for (int j = num7 + 5; j <= num7 + 17; j++)
				{
					stringBuilder.Append((char)e[j]);
				}
				edid.Name = stringBuilder.ToString().Split('\n')[0].Trim();
			}
		}
		if (e.Length >= 256 && e[126] >= 1)
		{
			for (int k = 128; k + 127 < e.Length; k += 128)
			{
				if (e[k] != 2)
				{
					continue;
				}
				int num15 = e[k + 2];
				int num17;
				for (int l = k + 4; l < k + num15 && l < e.Length; l += num17 + 1)
				{
					int num16 = e[l] >> 5;
					num17 = e[l] & 0x1F;
					if (num17 <= 0)
					{
						break;
					}
					if (num16 != 7 || l + 2 >= e.Length)
					{
						continue;
					}
					switch ((int)e[l + 1])
					{
					case 6:
					{
						byte b = e[l + 2];
						List<string> list = new List<string>();
						if ((b & 1) != 0)
						{
							list.Add("SDR");
						}
						if ((b & 2) != 0)
						{
							list.Add("HDR truyền thống");
						}
						if ((b & 4) != 0)
						{
							list.Add("HDR10 (PQ / ST2084)");
						}
						if ((b & 8) != 0)
						{
							list.Add("HLG");
						}
						edid.Hdr = string.Join(", ", list);
						if (num17 >= 4 && l + 4 < e.Length && e[l + 4] > 0)
						{
							edid.MaxLum = (int)Math.Round(50.0 * Math.Pow(2.0, (double)(int)e[l + 4] / 32.0));
						}
						break;
					}
					case 5:
						if ((e[l + 2] & 0xE0) != 0)
						{
							edid.BT2020 = true;
						}
						break;
					}
				}
			}
		}
		return edid;
	}
}
