using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SysInfoWpf.Services.Partition;

public static class GptRecovery
{
	private static uint[] _tab;

	public static uint Crc32(byte[] b, int len)
	{
		if (_tab == null)
		{
			uint[] array = new uint[256];
			for (uint num = 0u; num < 256; num++)
			{
				uint num2 = num;
				for (int i = 0; i < 8; i++)
				{
					num2 = (((num2 & 1) != 0) ? (0xEDB88320u ^ (num2 >> 1)) : (num2 >> 1));
				}
				array[num] = num2;
			}
			_tab = array;
		}
		uint num3 = uint.MaxValue;
		for (int j = 0; j < len; j++)
		{
			num3 = _tab[(num3 ^ b[j]) & 0xFF] ^ (num3 >> 8);
		}
		return num3 ^ 0xFFFFFFFFu;
	}

	public static GptTableInfo Read(IBlockDevice dev, int sector)
	{
		sector = Math.Max(512, sector);
		GptTableInfo gptTableInfo = new GptTableInfo();
		long num = dev.Length / sector - 1;
		if (TryHeader(dev, 1L, sector, out var entries))
		{
			gptTableInfo.PrimaryValid = true;
			gptTableInfo.Primary = entries;
		}
		if (num > 1 && TryHeader(dev, num, sector, out entries))
		{
			gptTableInfo.BackupValid = true;
			gptTableInfo.Backup = entries;
		}
		return gptTableInfo;
	}

	private static bool TryHeader(IBlockDevice dev, long lba, int sector, out List<GptEntry> entries)
	{
		entries = null;
		byte[] array = new byte[sector];
		try
		{
			dev.Read(lba * sector, array, sector);
		}
		catch (Exception)
		{
			return false;
		}
		if (Encoding.ASCII.GetString(array, 0, 8) != "EFI PART")
		{
			return false;
		}
		int num = BitConverter.ToInt32(array, 12);
		if (num < 92 || num > sector)
		{
			return false;
		}
		uint num2 = BitConverter.ToUInt32(array, 16);
		byte[] array2 = new byte[num];
		Array.Copy(array, array2, num);
		array2[16] = 0;
		array2[17] = 0;
		array2[18] = 0;
		array2[19] = 0;
		if (Crc32(array2, num) != num2)
		{
			return false;
		}
		long num3 = BitConverter.ToInt64(array, 72);
		int num4 = BitConverter.ToInt32(array, 80);
		int num5 = BitConverter.ToInt32(array, 84);
		uint num6 = BitConverter.ToUInt32(array, 88);
		if (num4 <= 0 || num4 > 1024 || num5 < 128 || num5 > 1024 || num3 < 2)
		{
			return false;
		}
		long num7 = (long)num4 * (long)num5;
		int num8 = (int)((num7 + sector - 1) / sector * sector);
		byte[] array3 = new byte[num8];
		try
		{
			dev.Read(num3 * sector, array3, num8);
		}
		catch (Exception)
		{
			return false;
		}
		if (Crc32(array3, (int)num7) != num6)
		{
			return false;
		}
		List<GptEntry> list = new List<GptEntry>();
		for (int i = 0; i < num4; i++)
		{
			int num9 = i * num5;
			byte[] array4 = new byte[16];
			Array.Copy(array3, num9, array4, 0, 16);
			Guid guid = new Guid(array4);
			if (!(guid == Guid.Empty))
			{
				byte[] array5 = new byte[16];
				Array.Copy(array3, num9 + 16, array5, 0, 16);
				long num10 = BitConverter.ToInt64(array3, num9 + 32);
				long num11 = BitConverter.ToInt64(array3, num9 + 40);
				if (num10 > 0 && num11 >= num10)
				{
					list.Add(new GptEntry
					{
						TypeGuid = guid,
						UniqueGuid = new Guid(array5),
						FirstLba = num10,
						LastLba = num11,
						Name = Encoding.Unicode.GetString(array3, num9 + 56, 72).TrimEnd('\0')
					});
				}
			}
		}
		entries = list;
		return true;
	}

	public static List<GptEntry> Missing(GptTableInfo info, int sector, IEnumerable<(long Offset, long Size)> current)
	{
		List<(long, long)> source = current.ToList();
		List<GptEntry> list = new List<GptEntry>();
		foreach (GptEntry item in info.Best)
		{
			long o = item.Offset(sector);
			if (!source.Any(((long Offset, long Size) c) => Math.Abs(c.Offset - o) < 1048576))
			{
				list.Add(item);
			}
		}
		return list;
	}
}
