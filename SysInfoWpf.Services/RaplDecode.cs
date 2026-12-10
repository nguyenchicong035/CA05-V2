using System;

namespace SysInfoWpf.Services;

public static class RaplDecode
{
	public static double PowerUnitW(uint eax606)
	{
		return 1.0 / (double)(1 << (int)(eax606 & 0xF));
	}

	public static int Watts(uint field15, double unitW)
	{
		double num = (double)(field15 & 0x7FFF) * unitW;
		if (!(num >= 3.0) || !(num <= 500.0))
		{
			return 0;
		}
		return (int)Math.Round(num);
	}

	public static (int Pl1, int Pl2) DecodePowerLimit(uint eax, uint edx, double unitW)
	{
		return (Pl1: Watts(eax, unitW), Pl2: Watts(edx, unitW));
	}

	public static int AmdPstateMhz(ulong v, int family)
	{
		if (v >> 63 == 0L || family < 23)
		{
			return 0;
		}
		int num;
		if (family >= 26)
		{
			num = (int)(v & 0xFFF) * 5;
		}
		else
		{
			int num2 = (int)(v & 0xFF);
			int num3 = (int)((v >> 8) & 0x3F);
			if (num3 == 0)
			{
				return 0;
			}
			num = num2 * 200 / num3;
		}
		if (num < 400 || num > 7000)
		{
			return 0;
		}
		return num;
	}
}
