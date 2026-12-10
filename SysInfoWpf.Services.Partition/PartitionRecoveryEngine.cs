using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace SysInfoWpf.Services.Partition;

public static class PartitionRecoveryEngine
{
	private const int Chunk = 8388608;

	public static List<LostPartition> ScanFull(IBlockDevice dev, IEnumerable<(long Offset, long Length)> regions, int sector, Action<double> progress, CancellationToken ct)
	{
		sector = Math.Max(512, sector);
		List<LostPartition> list = new List<LostPartition>();
		List<(long, long)> list2 = regions.ToList();
		long num = 0L;
		foreach (var item3 in list2)
		{
			num += item3.Item2;
		}
		long num2 = 0L;
		byte[] array = new byte[8388608];
		foreach (var item4 in list2)
		{
			long item = item4.Item1;
			long item2 = item4.Item2;
			long num3 = Math.Min(item + item2, dev.Length);
			long num4 = (item + sector - 1) / sector * sector;
			while (num4 + sector <= num3)
			{
				ct.ThrowIfCancellationRequested();
				int num5 = (int)Math.Min(8388608L, num3 - num4);
				num5 -= num5 % sector;
				if (num5 < sector)
				{
					break;
				}
				try
				{
					dev.Read(num4, array, num5);
				}
				catch (Exception)
				{
					num4 += num5;
					num2 += num5;
					continue;
				}
				long num6 = -1L;
				for (int i = 0; i + sector <= num5; i += sector)
				{
					if (array[i + 510] == 85 && array[i + 511] == 170 && LooksLikeBoot(array, i))
					{
						long num7 = num4 + i;
						LostPartition c = ProbeFull(dev, num7, sector, item);
						if (c != null && c.Size > 0 && c.Offset + c.Size <= num3 + 1048576 && !list.Any((LostPartition x) => x.Offset < c.Offset + c.Size && c.Offset < x.Offset + x.Size))
						{
							list.Add(c);
							num6 = ((c.Offset >= num7) ? ((c.Offset + c.Size + sector - 1) / sector * sector) : (num7 + sector));
							break;
						}
					}
				}
				if (num6 > num4)
				{
					num2 += num6 - num4;
					num4 = num6;
				}
				else
				{
					num4 += num5;
					num2 += num5;
				}
				progress?.Invoke(Math.Min(1.0, (double)num2 / (double)Math.Max(1L, num)));
			}
		}
		return list;
	}

	public static List<LostPartition> ScanQuick(IBlockDevice dev, IEnumerable<(long Offset, long Length)> regions, int sector, Action<double> progress, CancellationToken ct)
	{
		return PartitionScanner.Scan(dev, regions, sector, progress, ct);
	}

	private static bool LooksLikeBoot(byte[] b, int s)
	{
		if ((b[s + 3] != 78 || b[s + 4] != 84 || b[s + 5] != 70 || b[s + 6] != 83) && (b[s + 3] != 69 || b[s + 4] != 88 || b[s + 5] != 70 || b[s + 6] != 65 || b[s + 7] != 84))
		{
			if (b[s + 82] == 70 && b[s + 83] == 65 && b[s + 84] == 84 && b[s + 85] == 51)
			{
				return b[s + 86] == 50;
			}
			return false;
		}
		return true;
	}

	public static LostPartition ProbeFull(IBlockDevice dev, long off, int sector, long regionStart)
	{
		LostPartition lostPartition = PartitionScanner.Probe(dev, off, sector);
		if (lostPartition == null)
		{
			return null;
		}
		lostPartition.Source = "Boot sector";
		if (lostPartition.Strong)
		{
			return lostPartition;
		}
		byte[] array = new byte[Math.Max(512, sector)];
		try
		{
			dev.Read(off, array, array.Length);
		}
		catch (Exception)
		{
			return null;
		}
		if (!BpbSane(array, lostPartition.FileSystem, lostPartition.Size))
		{
			return null;
		}
		int num = ((lostPartition.FileSystem == "exFAT") ? (1 << (int)array[108]) : BitConverter.ToUInt16(array, 11));
		long num2;
		if (lostPartition.FileSystem == "NTFS")
		{
			num2 = lostPartition.Size - num;
		}
		else if (lostPartition.FileSystem == "FAT32")
		{
			int num3 = BitConverter.ToUInt16(array, 50);
			num2 = ((num3 > 0 && num3 < 64) ? ((long)num3 * (long)num) : 0);
		}
		else
		{
			num2 = 12L * (long)num;
		}
		long num4 = off - num2;
		if (num2 > 0 && num4 >= regionStart && num4 % sector == 0L && num4 < off && PartitionScanner.Probe(dev, num4, sector) == null)
		{
			return new LostPartition
			{
				Offset = num4,
				Size = lostPartition.Size,
				FileSystem = lostPartition.FileSystem,
				Strong = false,
				Source = "Bản sao boot sector",
				Evidence = "tìm thấy BẢN SAO boot sector " + lostPartition.FileSystem + " - boot sector ĐẦU vùng đã hỏng / bị ghi đè; vị trí đầu suy ra từ bản sao"
			};
		}
		return lostPartition;
	}

	private static bool IsPow2(int v)
	{
		if (v > 0)
		{
			return (v & (v - 1)) == 0;
		}
		return false;
	}

	public static bool BpbSane(byte[] b, string fs, long size)
	{
		if (size < 1048576)
		{
			return false;
		}
		switch (fs)
		{
		case "NTFS":
		{
			int num = BitConverter.ToUInt16(b, 11);
			int num2 = b[13];
			if (num < 512 || num > 4096 || !IsPow2(num))
			{
				return false;
			}
			if ((!IsPow2(num2) || num2 > 128) && num2 < 240)
			{
				return false;
			}
			long num3 = BitConverter.ToInt64(b, 48);
			int num4 = ((num2 <= 128) ? (num2 * num) : (1 << 256 - num2));
			if (num3 > 0)
			{
				return num3 * num4 < size;
			}
			return false;
		}
		case "FAT32":
		{
			int num5 = BitConverter.ToUInt16(b, 11);
			int num6 = b[13];
			int num7 = BitConverter.ToUInt16(b, 14);
			int num8 = b[16];
			if (num5 < 512 || num5 > 4096 || !IsPow2(num5) || !IsPow2(num6) || num6 > 128)
			{
				return false;
			}
			if (num7 > 0 && num8 >= 1 && num8 <= 2 && BitConverter.ToUInt32(b, 44) >= 2)
			{
				return BitConverter.ToUInt32(b, 36) != 0;
			}
			return false;
		}
		case "exFAT":
			if (b[108] >= 9 && b[108] <= 12 && b[109] <= 25 - b[108])
			{
				return BitConverter.ToUInt32(b, 96) >= 2;
			}
			return false;
		default:
			return false;
		}
	}

	public static List<LostPartition> Classify(IEnumerable<LostPartition> found, IEnumerable<(long Offset, long Size, string Title)> existing)
	{
		List<(long, long, string)> source = existing.ToList();
		List<LostPartition> list = new List<LostPartition>();
		foreach (LostPartition c in found)
		{
			if (!source.Any(((long Offset, long Size, string Title) e) => Math.Abs(e.Offset - c.Offset) < 1048576 && c.Size <= e.Size + 1048576))
			{
				(long, long, string) tuple = source.FirstOrDefault(((long Offset, long Size, string Title) e) => e.Offset < c.Offset + c.Size && c.Offset < e.Offset + e.Size);
				c.OverlapWith = tuple.Item3 ?? "";
				list.Add(c);
			}
		}
		return list;
	}
}
