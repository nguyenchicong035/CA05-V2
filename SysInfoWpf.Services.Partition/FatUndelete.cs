using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace SysInfoWpf.Services.Partition;

public static class FatUndelete
{
	private sealed class FatTable
	{
		private readonly IBlockDevice _d;

		private readonly long _off;

		private readonly int _bps;

		private long _idx = -1L;

		private byte[] _sec;

		public FatTable(IBlockDevice d, long off, int bps)
		{
			_d = d;
			_off = off;
			_bps = bps;
			_sec = new byte[bps];
		}

		public uint Next(long cluster)
		{
			long num = cluster * 4;
			long num2 = num / _bps;
			int startIndex = (int)(num % _bps);
			if (num2 != _idx)
			{
				_d.Read(_off + num2 * _bps, _sec, _bps);
				_idx = num2;
			}
			return BitConverter.ToUInt32(_sec, startIndex) & 0xFFFFFFF;
		}
	}

	private const string RootText = "\\Thư mục gốc (Root)";

	private const int MaxDepth = 128;

	public static List<DeletedFile> Scan(IBlockDevice dev, Action<double> progress, CancellationToken ct, int max = 25000, bool includeLive = false)
	{
		byte[] array = new byte[512];
		dev.Read(0L, array, 512);
		if (array[510] != 85 || array[511] != 170)
		{
			throw new InvalidDataException("Không có chữ ký boot sector FAT32 / exFAT.");
		}
		if (Encoding.ASCII.GetString(array, 3, 8) == "EXFAT   ")
		{
			return ScanExFat(dev, array, progress, ct, max, includeLive);
		}
		if (Encoding.ASCII.GetString(array, 82, 8) == "FAT32   ")
		{
			return ScanFat32(dev, array, progress, ct, max, includeLive);
		}
		throw new InvalidDataException("Không phải FAT32 / exFAT.");
	}

	private static (List<(long Off, long Len)> Runs, bool Complete) Chain(FatTable fat, long first, long size, long cs, long dataOff, long maxCluster)
	{
		List<(long, long)> list = new List<(long, long)>();
		long num = (size + cs - 1) / cs;
		long num2 = first;
		long num3 = 0L;
		while (num3 < num)
		{
			if (num2 < 2 || num2 > maxCluster)
			{
				return (Runs: list, Complete: false);
			}
			long num4 = dataOff + (num2 - 2) * cs;
			if (list.Count > 0 && list[list.Count - 1].Item1 + list[list.Count - 1].Item2 == num4)
			{
				list[list.Count - 1] = (list[list.Count - 1].Item1, list[list.Count - 1].Item2 + cs);
			}
			else
			{
				list.Add((num4, cs));
			}
			if (++num3 >= num)
			{
				break;
			}
			uint num5 = fat.Next(num2);
			if (num5 < 2 || num5 >= 268435448 || num5 == num2)
			{
				return (Runs: list, Complete: false);
			}
			num2 = num5;
		}
		return (Runs: list, Complete: true);
	}

	private static ushort U16(byte[] b, int o)
	{
		return BitConverter.ToUInt16(b, o);
	}

	private static uint U32(byte[] b, int o)
	{
		return BitConverter.ToUInt32(b, o);
	}

	private static List<DeletedFile> ScanFat32(IBlockDevice dev, byte[] boot, Action<double> progress, CancellationToken ct, int max, bool includeLive)
	{
		int num = U16(boot, 11);
		int num2 = boot[13];
		int num3 = U16(boot, 14);
		int num4 = boot[16];
		long num5 = U32(boot, 36);
		long num6 = U32(boot, 44);
		ulong num7 = U32(boot, 32);
		if (num < 512 || num > 4096 || num2 == 0 || (num2 & (num2 - 1)) != 0 || num4 < 1 || num5 <= 0 || num6 < 2)
		{
			throw new InvalidDataException("BPB FAT32 không hợp lệ.");
		}
		int num8 = num * num2;
		long off = (long)num3 * (long)num;
		long num9 = (num3 + num4 * num5) * num;
		long num10 = ((long)num7 - (long)num3 - num4 * num5) / num2;
		if (num10 < 1)
		{
			throw new InvalidDataException("BPB FAT32 không hợp lệ.");
		}
		long num11 = num10 + 1;
		FatTable fatTable = new FatTable(dev, off, num);
		List<DeletedFile> list = new List<DeletedFile>();
		HashSet<long> hashSet = new HashSet<long>();
		Stack<(long, string, int, bool)> stack = new Stack<(long, string, int, bool)>();
		stack.Push((num6, "", 0, false));
		hashSet.Add(num6);
		int num12 = 0;
		byte[] array = new byte[num8];
		while (stack.Count > 0 && list.Count < max)
		{
			ct.ThrowIfCancellationRequested();
			var (num13, text, num14, flag) = stack.Pop();
			progress?.Invoke(Math.Min(0.99, (double)(++num12) / (double)(num12 + stack.Count + 1)));
			List<byte[]> list2 = new List<byte[]>();
			long num15 = num13;
			int num16 = 0;
			bool flag2 = false;
			while (!flag2 && num15 >= 2 && num15 <= num11 && num16++ < 65536)
			{
				try
				{
					dev.Read(num9 + (num15 - 2) * num8, array, num8);
				}
				catch (Exception)
				{
					break;
				}
				for (int i = 0; i + 32 <= num8; i += 32)
				{
					byte b = array[i];
					if (b == 0)
					{
						flag2 = true;
						break;
					}
					byte b2 = array[i + 11];
					if (b2 == 15)
					{
						byte[] array2 = new byte[32];
						Array.Copy(array, i, array2, 0, 32);
						list2.Add(array2);
						continue;
					}
					if ((b2 & 8) != 0 || b == 46)
					{
						list2.Clear();
						continue;
					}
					bool flag3 = b == 229;
					bool flag4 = flag3 | flag;
					string text2 = ((list2.Count > 0) ? LfnName(list2) : "");
					if (text2.Length == 0)
					{
						text2 = ShortName(array, i, flag3);
					}
					list2.Clear();
					long num17 = (long)(((ulong)U16(array, i + 20) << 16) | U16(array, i + 26));
					long num18 = U32(array, i + 28);
					if ((b2 & 0x10) != 0)
					{
						if (num17 >= 2 && num17 <= num11 && num14 < 128 && hashSet.Add(num17))
						{
							stack.Push((num17, text + "\\" + text2, num14 + 1, flag4));
						}
					}
					else if (flag4 && num18 > 0 && num17 >= 2 && num17 <= num11)
					{
						long num19 = (num18 + num8 - 1) / num8;
						if (num17 - 2 + num19 > num10)
						{
							continue;
						}
						DeletedFile deletedFile = MakeFile(list.Count, text2, text, num18, DosTime(U16(array, i + 24), U16(array, i + 22)), num9 + (num17 - 2) * num8);
						long num20 = 0L;
						for (long num21 = num17; num21 < num17 + num19 && num21 <= num11; num21++)
						{
							if (fatTable.Next(num21) != 0)
							{
								num20++;
							}
						}
						if (num20 > 0)
						{
							deletedFile.Overwritten = (double)num20 / (double)num19;
							deletedFile.Integrity = ((num20 >= num19) ? "Đã bị ghi đè hoàn toàn" : ("Bị ghi đè " + Math.Max(1, (int)Math.Round(100.0 * (double)num20 / (double)num19)) + " %"));
						}
						list.Add(deletedFile);
						if (list.Count >= max)
						{
							break;
						}
					}
					else if ((!flag4 & includeLive) && num18 > 0 && num17 >= 2 && num17 <= num11)
					{
						(List<(long, long)>, bool) tuple2 = Chain(fatTable, num17, num18, num8, num9, num11);
						DeletedFile deletedFile2 = MakeFile(list.Count, text2, text, num18, DosTime(U16(array, i + 24), U16(array, i + 22)), num9 + (num17 - 2) * num8);
						deletedFile2.Deleted = false;
						deletedFile2.ByteRuns = tuple2.Item1;
						deletedFile2.Partial = !tuple2.Item2;
						deletedFile2.Integrity = (tuple2.Item2 ? "Đang tồn tại (chưa xóa)" : "Chuỗi cụm FAT hỏng - chỉ cứu được phần đầu");
						list.Add(deletedFile2);
						if (list.Count >= max)
						{
							break;
						}
					}
				}
				if (list.Count >= max)
				{
					break;
				}
				uint num22 = fatTable.Next(num15);
				if (((num22 == 0) & flag) && num16 < 16)
				{
					num15++;
					continue;
				}
				if (num22 < 2 || num22 >= 268435448)
				{
					break;
				}
				num15 = num22;
			}
		}
		progress?.Invoke(1.0);
		return list;
	}

	private static string ShortName(byte[] b, int o, bool deleted)
	{
		byte[] array = new byte[8];
		Array.Copy(b, o, array, 0, 8);
		if (deleted)
		{
			array[0] = 95;
		}
		else if (array[0] == 5)
		{
			array[0] = 229;
		}
		string text = Encoding.Latin1.GetString(array).TrimEnd(' ');
		string text2 = Encoding.Latin1.GetString(b, o + 8, 3).TrimEnd(' ');
		byte b2 = b[o + 12];
		if ((b2 & 8) != 0)
		{
			text = ((deleted && text.Length > 0) ? (text.Substring(0, 1) + text.Substring(1).ToLowerInvariant()) : text.ToLowerInvariant());
		}
		if ((b2 & 0x10) != 0)
		{
			text2 = text2.ToLowerInvariant();
		}
		if (text2.Length <= 0)
		{
			return text;
		}
		return text + "." + text2;
	}

	private static string LfnName(List<byte[]> parts)
	{
		StringBuilder stringBuilder = new StringBuilder();
		for (int num = parts.Count - 1; num >= 0; num--)
		{
			byte[] value = parts[num];
			int[] array = new int[6] { 1, 5, 14, 6, 28, 2 };
			for (int i = 0; i < array.Length; i += 2)
			{
				for (int j = 0; j < array[i + 1]; j++)
				{
					ushort num2 = BitConverter.ToUInt16(value, array[i] + j * 2);
					switch (num2)
					{
					default:
						stringBuilder.Append((char)num2);
						continue;
					case ushort.MaxValue:
						continue;
					case 0:
						break;
					}
					goto end_IL_0072;
				}
				continue;
				end_IL_0072:
				break;
			}
		}
		return stringBuilder.ToString();
	}

	private static DateTime DosTime(ushort date, ushort time)
	{
		try
		{
			return new DateTime(1980 + (date >> 9), Math.Max(1, (date >> 5) & 0xF), Math.Max(1, date & 0x1F), (time >> 11) & 0x1F, (time >> 5) & 0x3F, Math.Min(59, (time & 0x1F) * 2), DateTimeKind.Local).ToUniversalTime();
		}
		catch (Exception)
		{
			return DateTime.MinValue;
		}
	}

	private static DeletedFile MakeFile(int idx, string name, string path, long size, DateTime mod, long rawOffset)
	{
		return new DeletedFile
		{
			Record = 2000000 + idx,
			Name = name,
			FolderPath = ((path.Length == 0) ? "\\Thư mục gốc (Root)" : path),
			Size = size,
			ModifiedUtc = mod,
			Category = NtfsUndelete.ClassifyExtension(name),
			Integrity = "Tốt (FAT/exFAT: giả định tệp liền khối)",
			IsRawCarved = true,
			RawOffset = rawOffset
		};
	}

	private static List<DeletedFile> ScanExFat(IBlockDevice dev, byte[] boot, Action<double> progress, CancellationToken ct, int max, bool includeLive)
	{
		int num = boot[108];
		int num2 = boot[109];
		if (num < 9 || num > 12 || num2 > 25 - num)
		{
			throw new InvalidDataException("BPB exFAT không hợp lệ.");
		}
		int num3 = 1 << num;
		long num4 = (long)num3 << num2;
		long off = U32(boot, 80) * num3;
		long num5 = U32(boot, 88) * num3;
		long num6 = U32(boot, 92);
		long num7 = U32(boot, 96);
		if (num6 < 1 || num7 < 2)
		{
			throw new InvalidDataException("BPB exFAT không hợp lệ.");
		}
		long num8 = num6 + 1;
		FatTable fat = new FatTable(dev, off, num3);
		byte[] array = null;
		long clusters = 0L;
		try
		{
			array = FatClusterMap.ExFatBitmap(dev, boot, out clusters);
		}
		catch (Exception ex)
		{
			Diag.Silent("FatUndelete.ExFatBitmap", ex);
		}
		List<DeletedFile> list = new List<DeletedFile>();
		HashSet<long> hashSet = new HashSet<long>();
		Stack<(long, bool, long, string, int, bool)> stack = new Stack<(long, bool, long, string, int, bool)>();
		stack.Push((num7, false, -1L, "", 0, false));
		hashSet.Add(num7);
		int num9 = 0;
		while (stack.Count > 0 && list.Count < max)
		{
			ct.ThrowIfCancellationRequested();
			var (first, noChain, len, text, num10, flag) = stack.Pop();
			progress?.Invoke(Math.Min(0.99, (double)(++num9) / (double)(num9 + stack.Count + 1)));
			byte[] array2 = ReadExDir(dev, fat, first, noChain, len, num4, num5, num8);
			for (int i = 0; i + 32 <= array2.Length; i += 32)
			{
				byte b = array2[i];
				switch (b)
				{
				case 5:
				case 133:
				{
					bool flag2 = b == 5;
					bool flag3 = flag2 | flag;
					int num11 = array2[i + 1];
					if (num11 < 2 || i + 32 * (num11 + 1) > array2.Length)
					{
						continue;
					}
					int num12 = i + 32;
					if (array2[num12] != (flag2 ? 64 : 192))
					{
						continue;
					}
					ushort num13 = U16(array2, i + 4);
					uint t = U32(array2, i + 12);
					bool flag4 = (array2[num12 + 1] & 2) != 0;
					int num14 = array2[num12 + 3];
					long num15 = BitConverter.ToInt64(array2, num12 + 24);
					long num16 = U32(array2, num12 + 20);
					StringBuilder stringBuilder = new StringBuilder();
					for (int j = 2; j <= num11; j++)
					{
						if (stringBuilder.Length >= num14)
						{
							break;
						}
						int num17 = i + 32 * j;
						if (array2[num17] != (flag2 ? 65 : 193))
						{
							break;
						}
						for (int k = 0; k < 15; k++)
						{
							if (stringBuilder.Length >= num14)
							{
								break;
							}
							stringBuilder.Append((char)U16(array2, num17 + 2 + k * 2));
						}
					}
					string text2 = ((stringBuilder.Length > 0) ? stringBuilder.ToString() : "_");
					i += 32 * num11;
					if ((num13 & 0x10) != 0)
					{
						if (num16 >= 2 && num16 <= num8 && num10 < 128 && hashSet.Add(num16))
						{
							stack.Push((num16, flag4, num15, text + "\\" + text2, num10 + 1, flag3));
						}
						continue;
					}
					if (flag3 && num15 > 0 && num16 >= 2 && num16 <= num8)
					{
						long num18 = (num15 + num4 - 1) / num4;
						if (num16 - 2 + num18 > num6)
						{
							continue;
						}
						DeletedFile deletedFile = MakeFile(list.Count, text2, text, num15, ExTime(t), num5 + (num16 - 2) * num4);
						if (!flag4)
						{
							deletedFile.Integrity = "Khá (exFAT: tệp có chuỗi cụm - giả định liền khối, hãy mở thử)";
						}
						if (array != null)
						{
							long num19 = 0L;
							for (long num20 = num16 - 2; num20 < num16 - 2 + num18 && num20 < clusters; num20++)
							{
								if ((array[num20 >> 3] & (1 << (int)(num20 & 7))) != 0)
								{
									num19++;
								}
							}
							if (num19 > 0)
							{
								deletedFile.Overwritten = (double)num19 / (double)num18;
								deletedFile.Integrity = ((num19 >= num18) ? "Đã bị ghi đè hoàn toàn" : ("Bị ghi đè " + Math.Max(1, (int)Math.Round(100.0 * (double)num19 / (double)num18)) + " %"));
							}
						}
						list.Add(deletedFile);
						if (list.Count < max)
						{
							continue;
						}
					}
					else
					{
						if (!(!flag3 & includeLive) || num15 <= 0 || num16 < 2 || num16 > num8)
						{
							continue;
						}
						DeletedFile deletedFile2 = MakeFile(list.Count, text2, text, num15, ExTime(t), num5 + (num16 - 2) * num4);
						deletedFile2.Deleted = false;
						(List<(long, long)>, bool) tuple2 = (flag4 ? (new List<(long, long)> { (num5 + (num16 - 2) * num4, (num15 + num4 - 1) / num4 * num4) }, true) : Chain(fat, num16, num15, num4, num5, num8));
						deletedFile2.ByteRuns = tuple2.Item1;
						deletedFile2.Partial = !tuple2.Item2;
						deletedFile2.Integrity = (tuple2.Item2 ? "Đang tồn tại (chưa xóa)" : "Chuỗi cụm exFAT hỏng - chỉ cứu được phần đầu");
						list.Add(deletedFile2);
						if (list.Count < max)
						{
							continue;
						}
					}
					break;
				}
				default:
					continue;
				case 0:
					break;
				}
				break;
			}
		}
		progress?.Invoke(1.0);
		return list;
	}

	private static byte[] ReadExDir(IBlockDevice dev, FatTable fat, long first, bool noChain, long len, long cs, long dataOff, long maxCluster)
	{
		MemoryStream memoryStream = new MemoryStream();
		byte[] array = new byte[cs];
		long num = first;
		int num2 = 0;
		long num3 = ((noChain && len > 0) ? ((len + cs - 1) / cs) : long.MaxValue);
		long num4 = 0L;
		while (num >= 2 && num <= maxCluster && num4 < num3 && num2++ < 65536 && memoryStream.Length < 33554432)
		{
			try
			{
				dev.Read(dataOff + (num - 2) * cs, array, (int)cs);
			}
			catch (Exception)
			{
				break;
			}
			memoryStream.Write(array, 0, (int)cs);
			num4++;
			if (noChain)
			{
				num++;
				continue;
			}
			uint num5 = fat.Next(num);
			if (num5 < 2 || num5 >= 268435448)
			{
				break;
			}
			num = num5;
		}
		return memoryStream.ToArray();
	}

	private static DateTime ExTime(uint t)
	{
		try
		{
			return new DateTime((int)(1980 + (t >> 25)), Math.Max(1, (int)((t >> 21) & 0xF)), Math.Max(1, (int)((t >> 16) & 0x1F)), (int)((t >> 11) & 0x1F), (int)((t >> 5) & 0x3F), Math.Min(59, (int)((t & 0x1F) * 2)), DateTimeKind.Local).ToUniversalTime();
		}
		catch (Exception)
		{
			return DateTime.MinValue;
		}
	}
}
