using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;

namespace SysInfoWpf.Services.Partition;

public static class NtfsRawBitmap
{
	public sealed class Result
	{
		public byte[] Bitmap;

		public long Clusters;

		public int ClusterSize;

		public int BytesPerSector;

		public int RecordSize;

		public long UsedClusters;

		public long MftLcn;

		public long MftMirrLcn;

		public List<(long Lcn, long Count)> MftRuns = new List<(long, long)>();

		public List<(long Lcn, long Count)> BitmapRuns = new List<(long, long)>();

		public bool IsUsed(long c)
		{
			if (c >= 0 && c < Clusters)
			{
				return (Bitmap[c >> 3] & (1 << (int)(c & 7))) != 0;
			}
			return false;
		}
	}

	private struct DataAttr
	{
		public bool NonResident;

		public long Size;

		public byte[] Resident;

		public List<(long Lcn, long Count)> Runs;
	}

	private const long MaxBitmapBytes = 1073741824L;

	public static Result Read(IBlockDevice dev)
	{
		byte[] array = ReadAt(dev, 0L, 512, 512);
		if (Encoding.ASCII.GetString(array, 3, 8) != "NTFS    " || array[510] != 85 || array[511] != 170)
		{
			throw new InvalidDataException("Boot sector không phải NTFS.");
		}
		int num = BitConverter.ToUInt16(array, 11);
		if (num != 512 && num != 1024 && num != 2048 && num != 4096)
		{
			throw new InvalidDataException("Cỡ sector trong boot sector không hợp lệ: " + num);
		}
		int num2 = array[13];
		long num3 = ((num2 <= 128) ? num2 : (1L << 256 - num2));
		if (num3 <= 0 || num3 * num > 2097152)
		{
			throw new InvalidDataException("Cỡ cluster không hợp lệ.");
		}
		int num4 = (int)(num3 * num);
		long num5 = BitConverter.ToInt64(array, 40);
		if (num5 <= 0)
		{
			throw new InvalidDataException("Tổng sector không hợp lệ.");
		}
		long num6 = num5 / num3;
		long num7 = BitConverter.ToInt64(array, 48);
		long num8 = BitConverter.ToInt64(array, 56);
		if (num7 <= 0 || num7 >= num6 || num8 <= 0 || num8 >= num6)
		{
			throw new InvalidDataException("Vị trí $MFT / $MFTMirr nằm ngoài volume.");
		}
		sbyte b = (sbyte)array[64];
		int num9 = ((b > 0) ? (b * num4) : (1 << -b));
		if (num9 < 256 || num9 > 65536)
		{
			throw new InvalidDataException("Cỡ bản ghi MFT không hợp lệ: " + num9);
		}
		Result result = new Result
		{
			Clusters = num6,
			ClusterSize = num4,
			BytesPerSector = num,
			RecordSize = num9,
			MftLcn = num7,
			MftMirrLcn = num8
		};
		byte[] rec = ReadAt(dev, num7 * num4, num9, num);
		CheckRecord(rec, num, 0L, "$MFT");
		DataAttr dataAttr = FindData(rec);
		if (!dataAttr.NonResident || dataAttr.Runs.Count == 0 || dataAttr.Runs[0].Lcn != num7)
		{
			throw new InvalidDataException("Run list $MFT không khớp vị trí trong boot sector.");
		}
		result.MftRuns = dataAttr.Runs;
		long off = MapVcnByte(dataAttr.Runs, 6L * (long)num9, num4);
		byte[] rec2 = ReadAt(dev, off, num9, num);
		CheckRecord(rec2, num, 6L, "$Bitmap");
		DataAttr dataAttr2 = FindData(rec2);
		long num10 = (num6 + 7) / 8;
		if (num10 > 1073741824)
		{
			throw new InvalidDataException("$Bitmap quá lớn để đọc an toàn.");
		}
		if (dataAttr2.Size < num10)
		{
			throw new InvalidDataException("$Bitmap (" + dataAttr2.Size + " B) nhỏ hơn số cluster của volume (" + num10 + " B).");
		}
		byte[] array2 = new byte[num10];
		if (!dataAttr2.NonResident)
		{
			Array.Copy(dataAttr2.Resident, array2, num10);
		}
		else
		{
			result.BitmapRuns = dataAttr2.Runs;
			long num11 = 0L;
			foreach (var (num12, num13) in dataAttr2.Runs)
			{
				if (num11 >= num10)
				{
					break;
				}
				if (num12 < 0)
				{
					throw new InvalidDataException("$Bitmap có vùng thưa - không hợp lệ.");
				}
				if (num12 + num13 > num6)
				{
					throw new InvalidDataException("Run của $Bitmap nằm ngoài volume.");
				}
				long num14 = Math.Min(num13 * num4, num10 - num11);
				int num16;
				for (long num15 = 0L; num15 < num14; num15 += num16)
				{
					num16 = (int)Math.Min(4194304L, num14 - num15);
					Array.Copy(ReadAt(dev, num12 * num4 + num15, num16, num), 0L, array2, num11 + num15, num16);
				}
				num11 += num14;
			}
			if (num11 < num10)
			{
				throw new InvalidDataException("Run list $Bitmap ngắn hơn kích thước dữ liệu.");
			}
		}
		int num17 = (int)(num6 & 7);
		if (num17 != 0)
		{
			array2[num10 - 1] &= (byte)((1 << num17) - 1);
		}
		result.Bitmap = array2;
		long num18 = 0L;
		byte[] array3 = array2;
		foreach (byte value in array3)
		{
			num18 += BitOperations.PopCount(value);
		}
		result.UsedClusters = num18;
		return result;
	}

	public static string CrossCheck(Result r, long windowsUsedBytes)
	{
		if (r == null || r.Bitmap == null)
		{
			return "không có bitmap";
		}
		if (windowsUsedBytes < 0)
		{
			return "không có số dung lượng đang dùng của Windows để đối chiếu";
		}
		if (!r.IsUsed(0L))
		{
			return "cluster 0 ($Boot) không được đánh dấu đang dùng";
		}
		if (!r.IsUsed(r.MftMirrLcn))
		{
			return "$MFTMirr không được đánh dấu đang dùng";
		}
		foreach (var (num, count) in r.MftRuns)
		{
			if (num >= 0 && !AllUsed(r, num, count))
			{
				return "cluster của $MFT (LCN " + num + ") không được đánh dấu đang dùng";
			}
		}
		foreach (var (num2, count2) in r.BitmapRuns)
		{
			if (num2 >= 0 && !AllUsed(r, num2, count2))
			{
				return "cluster của $Bitmap (LCN " + num2 + ") không được đánh dấu đang dùng";
			}
		}
		long num3 = r.UsedClusters * r.ClusterSize;
		long num4 = Math.Max(67108864L, windowsUsedBytes / 100);
		if (num3 + num4 < windowsUsedBytes)
		{
			return "bitmap báo dùng " + PartFmt.Size(num3) + " < Windows báo " + PartFmt.Size(windowsUsedBytes) + " (vượt dung sai)";
		}
		return "";
	}

	private static bool AllUsed(Result r, long lcn, long count)
	{
		for (long num = lcn; num < lcn + count; num++)
		{
			if (!r.IsUsed(num))
			{
				return false;
			}
		}
		return true;
	}

	private static void CheckRecord(byte[] rec, int bps, long number, string name)
	{
		if (!NtfsUndelete.ApplyFixups(rec, 512))
		{
			throw new InvalidDataException("Bản ghi MFT " + number + " (" + name + ") hỏng (chữ ký / fixup).");
		}
		if ((BitConverter.ToUInt16(rec, 22) & 1) == 0)
		{
			throw new InvalidDataException("Bản ghi MFT " + number + " (" + name + ") không ở trạng thái đang dùng.");
		}
		if (BitConverter.ToUInt16(rec, 4) >= 48 && BitConverter.ToUInt32(rec, 44) != number)
		{
			throw new InvalidDataException("Bản ghi MFT tại vị trí " + number + " mang số " + BitConverter.ToUInt32(rec, 44) + ".");
		}
		string text = FileName(rec);
		if (text != name)
		{
			throw new InvalidDataException("Bản ghi MFT " + number + " tên '" + text + "' (mong đợi " + name + ").");
		}
	}

	private static string FileName(byte[] rec)
	{
		int num2;
		for (int i = BitConverter.ToUInt16(rec, 20); i + 16 <= rec.Length; i += num2)
		{
			uint num = BitConverter.ToUInt32(rec, i);
			num2 = BitConverter.ToInt32(rec, i + 4);
			if (num == uint.MaxValue || num2 <= 0 || i + num2 > rec.Length)
			{
				break;
			}
			if (num != 48 || rec[i + 8] != 0)
			{
				continue;
			}
			int num3 = i + BitConverter.ToUInt16(rec, i + 20);
			if (num3 + 66 <= rec.Length)
			{
				int num4 = rec[num3 + 64];
				if (num3 + 66 + num4 * 2 <= rec.Length)
				{
					return Encoding.Unicode.GetString(rec, num3 + 66, num4 * 2);
				}
			}
		}
		return "";
	}

	private static DataAttr FindData(byte[] rec)
	{
		int i = BitConverter.ToUInt16(rec, 20);
		bool flag = false;
		int num2;
		for (; i + 16 <= rec.Length; i += num2)
		{
			uint num = BitConverter.ToUInt32(rec, i);
			num2 = BitConverter.ToInt32(rec, i + 4);
			if (num == uint.MaxValue || num2 <= 0 || i + num2 > rec.Length)
			{
				break;
			}
			if (num == 32)
			{
				flag = true;
			}
			if (num != 128 || rec[i + 9] != 0)
			{
				continue;
			}
			if (rec[i + 8] == 0)
			{
				int num3 = BitConverter.ToInt32(rec, i + 16);
				int num4 = i + BitConverter.ToUInt16(rec, i + 20);
				if (num3 < 0 || num4 + num3 > rec.Length)
				{
					throw new InvalidDataException("Thuộc tính $DATA thường trú hỏng.");
				}
				byte[] array = new byte[num3];
				Array.Copy(rec, num4, array, 0, num3);
				return new DataAttr
				{
					NonResident = false,
					Size = num3,
					Resident = array
				};
			}
			if (BitConverter.ToInt64(rec, i + 16) != 0L)
			{
				throw new InvalidDataException("$DATA bắt đầu từ VCN khác 0 (nằm rải nhiều bản ghi) - không hỗ trợ.");
			}
			long size = BitConverter.ToInt64(rec, i + 48);
			List<(long, long)> runs = NtfsUndelete.ParseRuns(rec, i + BitConverter.ToUInt16(rec, i + 32), i + num2);
			return new DataAttr
			{
				NonResident = true,
				Size = size,
				Runs = runs
			};
		}
		throw new InvalidDataException(flag ? "$DATA nằm trong danh sách thuộc tính (attribute list) - không hỗ trợ." : "Không có thuộc tính $DATA.");
	}

	private static long MapVcnByte(List<(long Lcn, long Count)> runs, long vcnByte, int cs)
	{
		long num = vcnByte / cs;
		long num2 = vcnByte % cs;
		long num3 = 0L;
		foreach (var (num4, num5) in runs)
		{
			if (num < num3 + num5)
			{
				if (num4 < 0)
				{
					throw new InvalidDataException("Bản ghi MFT nằm trong vùng thưa.");
				}
				return (num4 + (num - num3)) * cs + num2;
			}
			num3 += num5;
		}
		throw new InvalidDataException("Bản ghi MFT nằm ngoài run list $MFT.");
	}

	private static byte[] ReadAt(IBlockDevice dev, long off, int len, int align)
	{
		long num = off / align * align;
		int num2 = (int)(off - num);
		int num3 = (num2 + len + align - 1) / align * align;
		byte[] array = new byte[num3];
		dev.Read(num, array, num3);
		if (num2 == 0 && num3 == len)
		{
			return array;
		}
		byte[] array2 = new byte[len];
		Array.Copy(array, num2, array2, 0, len);
		return array2;
	}
}
