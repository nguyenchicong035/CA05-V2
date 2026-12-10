using System;

namespace SysInfoWpf.Services.Partition;

public static class Lznt1
{
	public static int Decompress(byte[] src, int srcLen, byte[] dst, int dstLen)
	{
		int num = 0;
		int num2 = 0;
		while (num + 2 <= srcLen && num2 < dstLen)
		{
			int num3 = src[num] | (src[num + 1] << 8);
			if (num3 == 0)
			{
				break;
			}
			int num4 = (num3 & 0xFFF) + 1;
			num += 2;
			int num5 = Math.Min(srcLen, num + num4);
			int num6 = num2;
			int num7 = Math.Min(dstLen, num2 + 4096);
			if ((num3 & 0x8000) == 0)
			{
				int num8 = Math.Min(num5 - num, num7 - num2);
				Buffer.BlockCopy(src, num, dst, num2, num8);
				num2 += num8;
			}
			else
			{
				while (num < num5 && num2 < num7)
				{
					byte b = src[num++];
					for (int i = 0; i < 8; i++)
					{
						if (num >= num5)
						{
							break;
						}
						if (num2 >= num7)
						{
							break;
						}
						if ((b & (1 << i)) == 0)
						{
							dst[num2++] = src[num++];
							continue;
						}
						if (num + 2 > num5)
						{
							return num2;
						}
						int num9 = src[num] | (src[num + 1] << 8);
						num += 2;
						int num10 = num2 - num6;
						int num11 = 12;
						for (int num12 = num10 - 1; num12 >= 16; num12 >>= 1)
						{
							num11--;
						}
						int num13 = (num9 & ((1 << num11) - 1)) + 3;
						int num14 = (num9 >> num11) + 1;
						if (num14 > num10)
						{
							return num2;
						}
						int num15 = 0;
						while (num15 < num13 && num2 < num7)
						{
							dst[num2] = dst[num2 - num14];
							num15++;
							num2++;
						}
					}
				}
			}
			num = num5;
			if (num2 < num7 && num + 2 <= srcLen && (src[num] | (src[num + 1] << 8)) != 0)
			{
				Array.Clear(dst, num2, num7 - num2);
				num2 = num7;
			}
		}
		return num2;
	}
}
