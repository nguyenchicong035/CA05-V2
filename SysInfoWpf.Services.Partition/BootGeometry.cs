using System;
using System.IO;

namespace SysInfoWpf.Services.Partition;

public static class BootGeometry
{
	private static bool Eq(byte[] b, int off, string s)
	{
		for (int i = 0; i < s.Length; i++)
		{
			if (b[off + i] != (byte)s[i])
			{
				return false;
			}
		}
		return true;
	}

	private static bool ValidBps(int bps)
	{
		if (bps != 512 && bps != 1024 && bps != 2048)
		{
			return bps == 4096;
		}
		return true;
	}

	public static BootFsKind Detect(byte[] b)
	{
		if (b == null || b.Length < 512 || b[510] != 85 || b[511] != 170)
		{
			return BootFsKind.Unknown;
		}
		if (Eq(b, 3, "EXFAT   "))
		{
			return BootFsKind.ExFat;
		}
		if (!ValidBps(BitConverter.ToUInt16(b, 11)) || b[13] == 0)
		{
			return BootFsKind.Unknown;
		}
		if (Eq(b, 3, "NTFS    "))
		{
			return BootFsKind.Ntfs;
		}
		if (b.Length >= 90 && Eq(b, 82, "FAT32   "))
		{
			return BootFsKind.Fat32;
		}
		return BootFsKind.Unknown;
	}

	public static int BytesPerSector(byte[] b)
	{
		return BitConverter.ToUInt16(b, 11);
	}

	public static uint HiddenSectors(byte[] b)
	{
		return BitConverter.ToUInt32(b, 28);
	}

	public static long FsBytes(byte[] b, BootFsKind fs)
	{
		long num = BytesPerSector(b);
		switch (fs)
		{
		case BootFsKind.Ntfs:
		{
			long num3 = BitConverter.ToInt64(b, 40);
			if (num3 > 0 && num3 <= 1125899906842622L)
			{
				return (num3 + 1) * num;
			}
			return 0L;
		}
		case BootFsKind.Fat32:
		{
			long num2 = BitConverter.ToUInt16(b, 19);
			if (num2 == 0L)
			{
				num2 = BitConverter.ToUInt32(b, 32);
			}
			return num2 * num;
		}
		default:
			return 0L;
		}
	}

	public static long BackupOffset(byte[] b, BootFsKind fs)
	{
		long num = BytesPerSector(b);
		switch (fs)
		{
		case BootFsKind.Ntfs:
		{
			long num3 = BitConverter.ToInt64(b, 40);
			if (num3 > 0)
			{
				return num3 * num;
			}
			return -1L;
		}
		case BootFsKind.Fat32:
		{
			int num2 = BitConverter.ToUInt16(b, 50);
			if (num2 != 0 && num2 != 65535)
			{
				return num2 * num;
			}
			return -1L;
		}
		default:
			return -1L;
		}
	}

	public static uint WantedHidden(long startLba)
	{
		if (startLba <= uint.MaxValue)
		{
			return (uint)startLba;
		}
		return uint.MaxValue;
	}

	public static bool SetHidden(byte[] b, long startLba)
	{
		uint num = WantedHidden(startLba);
		if (HiddenSectors(b) == num)
		{
			return false;
		}
		BitConverter.GetBytes(num).CopyTo(b, 28);
		return true;
	}

	public static string PatchHiddenAt(IBlockDevice dev, long partOffset, long partLen, int devSector)
	{
		int num = Math.Max(512, devSector);
		byte[] array = new byte[num];
		dev.Read(partOffset, array, num);
		BootFsKind bootFsKind = Detect(array);
		if (bootFsKind != BootFsKind.Ntfs && bootFsKind != BootFsKind.Fat32)
		{
			return "boot sector: không sửa (" + ((bootFsKind == BootFsKind.Unknown) ? "không nhận dạng / BitLocker" : bootFsKind.ToString()) + ")";
		}
		int num2 = BytesPerSector(array);
		long startLba = partOffset / num2;
		int num3 = 0;
		byte[] array2 = new byte[num2];
		Array.Copy(array, array2, num2);
		if (SetHidden(array, startLba))
		{
			WriteVerify(dev, partOffset, array);
			num3++;
		}
		long num4 = BackupOffset(array2, bootFsKind);
		if (num4 > 0 && num4 + num2 <= partLen)
		{
			long num5 = partOffset + num4;
			long num6 = num5 / num * num;
			int num7 = (int)(num5 - num6);
			if (num7 + num2 <= num)
			{
				byte[] array3 = new byte[num];
				dev.Read(num6, array3, num);
				byte[] array4 = new byte[num2];
				Array.Copy(array3, num7, array4, 0, num2);
				if (Detect(array4) == bootFsKind && SetHidden(array4, startLba))
				{
					Array.Copy(array4, 0, array3, num7, num2);
					WriteVerify(dev, num6, array3);
					num3++;
				}
			}
		}
		return "boot sector " + bootFsKind.ToString() + ": HiddenSectors = " + WantedHidden(startLba) + ((num3 > 0) ? (" (đã sửa " + num3 + " sector, đọc lại khớp)") : " (đã khớp)");
	}

	private static void WriteVerify(IBlockDevice dev, long off, byte[] b)
	{
		dev.Write(off, b, b.Length);
		dev.Flush();
		byte[] array = new byte[b.Length];
		dev.Read(off, array, b.Length);
		if (!((ReadOnlySpan<byte>)array.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)b))
		{
			throw new IOException("Đọc lại boot sector tại byte " + off + " không khớp sau khi ghi.");
		}
	}

	public static string BlankSignature(IBlockDevice dev, long off, long len, int sector)
	{
		int num = Math.Max(512, sector);
		int num2 = Math.Max(4096, num);
		int num3 = Math.Max(262144, num) / num * num;
		if (len < 2L * (long)num3)
		{
			return "phân vùng quá nhỏ để kiểm tra";
		}
		byte[] array = new byte[num3];
		dev.Read(off, array, num3);
		string text = PartitionLabels.Probe(array);
		if (text.Length > 0)
		{
			return text;
		}
		if (Detect(array) != BootFsKind.Unknown)
		{
			return Detect(array).ToString();
		}
		byte[] array2 = new byte[num2];
		dev.Read(off + len - num2, array2, num2);
		for (int i = 0; i + 512 <= num2; i += 512)
		{
			byte[] array3 = new byte[512];
			Array.Copy(array2, i, array3, 0, 512);
			BootFsKind bootFsKind = Detect(array3);
			if (bootFsKind != BootFsKind.Unknown)
			{
				return bootFsKind.ToString() + " (bản sao boot ở cuối phân vùng)";
			}
			if (PartitionLabels.Probe(array3) == "BitLocker")
			{
				return "BitLocker";
			}
		}
		long[] array4 = new long[2]
		{
			(len & -65536) - 65536,
			((len / 512 - 16) & -8) * 512
		};
		foreach (long num4 in array4)
		{
			if (num4 >= 0 && num4 + num2 <= len && num4 % num == 0L)
			{
				byte[] array5 = new byte[num2];
				dev.Read(off + num4, array5, num2);
				if (PartitionLabels.IsMdMagic(array5, 0))
				{
					return "Linux RAID (md, siêu khối ở cuối phân vùng)";
				}
			}
		}
		long num5 = len / 262144 * 262144;
		array4 = new long[2]
		{
			num5 - 524288,
			num5 - 262144
		};
		foreach (long num6 in array4)
		{
			if (num6 >= 0)
			{
				byte[] array6 = new byte[131072];
				dev.Read(off + num6 + 131072, array6, array6.Length);
				if (PartitionLabels.HasZfsUberblock(array6, 0, array6.Length))
				{
					return "ZFS (nhãn ở cuối phân vùng)";
				}
			}
		}
		return "";
	}
}
