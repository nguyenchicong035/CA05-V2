using System;
using System.IO;
using System.Numerics;
using System.Text;

namespace SysInfoWpf.Services.Partition;

public static class FatClusterMap
{
	public sealed class Result
	{
		public string Kind = "";

		public byte[] Bitmap;

		public long Clusters;

		public int ClusterSize;

		public long UsedClusters;

		public long UsedDataBytes;
	}

	private const long MaxMapBytes = 1073741824L;

	public static Result Read(IBlockDevice dev)
	{
		byte[] array = new byte[512];
		ReadAt(dev, 0L, array, 512);
		if (array[510] != 85 || array[511] != 170)
		{
			throw new InvalidDataException("Không có chữ ký boot sector.");
		}
		if (Encoding.ASCII.GetString(array, 3, 8) == "EXFAT   ")
		{
			return ExFat(dev, array);
		}
		if (Encoding.ASCII.GetString(array, 82, 8) == "FAT32   ")
		{
			return Fat32(dev, array);
		}
		throw new InvalidDataException("Không phải FAT32 / exFAT.");
	}

	private static Result Fat32(IBlockDevice dev, byte[] b)
	{
		int num = BitConverter.ToUInt16(b, 11);
		int num2 = b[13];
		int num3 = BitConverter.ToUInt16(b, 14);
		int num4 = b[16];
		if ((num != 512 && num != 1024 && num != 2048 && num != 4096) || num2 == 0 || (num2 & (num2 - 1)) != 0 || num3 == 0 || num4 == 0)
		{
			throw new InvalidDataException("Tham số FAT32 không hợp lệ.");
		}
		long num5 = BitConverter.ToUInt16(b, 19);
		if (num5 == 0L)
		{
			num5 = BitConverter.ToUInt32(b, 32);
		}
		long num6 = BitConverter.ToUInt16(b, 22);
		if (num6 == 0L)
		{
			num6 = BitConverter.ToUInt32(b, 36);
		}
		long num7 = num3 + num4 * num6;
		long num8 = (num5 - num7) / num2;
		if (num8 < 65525 && BitConverter.ToUInt16(b, 22) != 0)
		{
			throw new InvalidDataException("FAT12/16 - không hỗ trợ.");
		}
		if (num8 <= 0 || (num8 + 2) * 4 > num6 * num)
		{
			throw new InvalidDataException("Bảng FAT nhỏ hơn số cluster.");
		}
		int cs = num * num2;
		byte[] fat = new byte[(num8 + 2) * 4];
		ReadAt(dev, (long)num3 * (long)num, fat, fat.Length);
		return Build("FAT32", num7 * num, cs, num8, num5 * num, (long i) => (BitConverter.ToUInt32(fat, (int)((i + 2) * 4)) & 0xFFFFFFF) != 0);
	}

	private static Result ExFat(IBlockDevice dev, byte[] b)
	{
		byte[] bm = ExFatBitmap(dev, b, out var clusters);
		int num = b[108];
		int num2 = b[109];
		int cs = (int)(1L << num << num2);
		long num3 = BitConverter.ToInt64(b, 72);
		long num4 = BitConverter.ToUInt32(b, 88);
		return Build("exFAT", num4 << num, cs, clusters, num3 << num, (long i) => (bm[i >> 3] & (1 << (int)(i & 7))) != 0);
	}

	internal static byte[] ExFatBitmap(IBlockDevice dev, byte[] b, out long clusters)
	{
		int num = b[108];
		int num2 = b[109];
		if (num < 9 || num > 12 || num2 > 25 - num)
		{
			throw new InvalidDataException("Tham số exFAT không hợp lệ.");
		}
		int num3 = (int)(1L << num << num2);
		long num4 = BitConverter.ToUInt32(b, 80);
		long num5 = BitConverter.ToUInt32(b, 88);
		clusters = BitConverter.ToUInt32(b, 92);
		long num6 = BitConverter.ToUInt32(b, 96);
		if (clusters <= 0 || num6 < 2 || num6 >= clusters + 2)
		{
			throw new InvalidDataException("exFAT: thư mục gốc không hợp lệ.");
		}
		long num7 = -1L;
		long num8 = -1L;
		long num9 = num6;
		byte[] array = new byte[num3];
		for (int i = 0; i < 64; i++)
		{
			if (num7 >= 0)
			{
				break;
			}
			if (num9 < 2)
			{
				break;
			}
			if (num9 >= clusters + 2)
			{
				break;
			}
			ReadAt(dev, (num5 << num) + (num9 - 2) * num3, array, num3);
			for (int j = 0; j + 32 <= num3; j += 32)
			{
				switch (array[j])
				{
				case 0:
					i = 64;
					break;
				case 129:
					if ((array[j + 1] & 1) != 0)
					{
						continue;
					}
					num7 = BitConverter.ToUInt32(array, j + 20);
					num8 = BitConverter.ToInt64(array, j + 24);
					break;
				default:
					continue;
				}
				break;
			}
			if (num7 >= 0)
			{
				break;
			}
			byte[] array2 = new byte[4];
			ReadAt(dev, (num4 << num) + num9 * 4, array2, 4);
			num9 = BitConverter.ToUInt32(array2, 0);
		}
		if (num7 < 2 || num8 < (clusters + 7) / 8)
		{
			throw new InvalidDataException("exFAT: không tìm thấy bảng bit cấp phát.");
		}
		byte[] array3 = new byte[(clusters + 7) / 8];
		ReadAt(dev, (num5 << num) + (num7 - 2) * num3, array3, array3.Length);
		return array3;
	}

	private static long Gcd(long a, long b)
	{
		while (b != 0L)
		{
			long num = a % b;
			a = b;
			b = num;
		}
		return a;
	}

	private static Result Build(string kind, long heap, int cs, long clusters, long volBytes, Func<long, bool> used)
	{
		long unit = Gcd(heap, cs);
		if (unit < 512)
		{
			throw new InvalidDataException("Cluster heap không căn 512 byte.");
		}
		long num = Math.Max(volBytes, heap + clusters * cs);
		long units = (num + unit - 1) / unit;
		if ((units + 7) / 8 > 1073741824)
		{
			throw new InvalidDataException("Bản đồ quá lớn.");
		}
		byte[] map = new byte[(units + 7) / 8];
		Mark(0L, heap);
		long num2 = cs / unit;
		long num3 = 0L;
		for (long num4 = 0L; num4 < clusters; num4++)
		{
			if (used(num4))
			{
				num3 += cs;
				long num5 = (heap + num4 * cs) / unit;
				for (long num6 = num5; num6 < num5 + num2; num6++)
				{
					map[num6 >> 3] |= (byte)(1 << (int)(num6 & 7));
				}
			}
		}
		Mark(heap + clusters * cs, num);
		long num7 = 0L;
		byte[] array = map;
		foreach (byte value in array)
		{
			num7 += BitOperations.PopCount(value);
		}
		int num8 = (int)(units & 7);
		if (num8 != 0)
		{
			map[map.Length - 1] &= (byte)((1 << num8) - 1);
		}
		return new Result
		{
			Kind = kind,
			Bitmap = map,
			Clusters = units,
			ClusterSize = (int)unit,
			UsedClusters = num7,
			UsedDataBytes = num3
		};
		void Mark(long a, long b)
		{
			for (long num9 = a / unit; num9 < (b + unit - 1) / unit && num9 < units; num9++)
			{
				map[num9 >> 3] |= (byte)(1 << (int)(num9 & 7));
			}
		}
	}

	private static void ReadAt(IBlockDevice dev, long off, byte[] dst, int len)
	{
		int num3;
		for (int i = 0; i < len; i += num3)
		{
			long num = (off + i) / 4096 * 4096;
			int num2 = (int)(off + i - num);
			num3 = Math.Min(len - i, 4194304 - num2);
			int num4 = (num2 + num3 + 4096 - 1) / 4096 * 4096;
			byte[] array = new byte[num4];
			dev.Read(num, array, num4);
			Array.Copy(array, num2, dst, i, num3);
		}
	}
}
