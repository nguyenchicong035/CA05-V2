using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Partition;

public static class MbrChain
{
	private const int H = 48;

	private const int E = 144;

	public const long MaxMbrBytes = 2199023255552L;

	public static bool IsContainerType(byte t)
	{
		if (t != 5 && t != 15)
		{
			return t == 133;
		}
		return true;
	}

	private static int Style(byte[] l)
	{
		return BitConverter.ToInt32(l, 0);
	}

	private static long St(byte[] l, int i)
	{
		return BitConverter.ToInt64(l, 48 + i * 144 + 8);
	}

	private static long Ln(byte[] l, int i)
	{
		return BitConverter.ToInt64(l, 48 + i * 144 + 16);
	}

	private static byte Ty(byte[] l, int i)
	{
		return l[48 + i * 144 + 32];
	}

	public static bool HasChain(byte[] l)
	{
		if (l == null || l.Length < 48 || Style(l) != 0)
		{
			return false;
		}
		int num = LayoutPatcher.Count(l);
		for (int i = 0; i < Math.Min(4, num); i++)
		{
			if (Ln(l, i) > 0 && IsContainerType(Ty(l, i)))
			{
				return true;
			}
		}
		for (int j = 4; j < num; j++)
		{
			if (Ln(l, j) > 0 && !IsContainerType(Ty(l, j)))
			{
				return true;
			}
		}
		return false;
	}

	public static bool IsLogical(byte[] l, int i)
	{
		if (l != null && Style(l) == 0 && i >= 4 && i < LayoutPatcher.Count(l) && Ln(l, i) > 0)
		{
			return !IsContainerType(Ty(l, i));
		}
		return false;
	}

	public static int ContainerIndex(byte[] l)
	{
		if (l == null || Style(l) != 0)
		{
			return -1;
		}
		for (int i = 0; i < Math.Min(4, LayoutPatcher.Count(l)); i++)
		{
			if (Ln(l, i) > 0 && IsContainerType(Ty(l, i)))
			{
				return i;
			}
		}
		return -1;
	}

	public static (long Start, long Length) Container(byte[] l)
	{
		int num = ContainerIndex(l);
		if (num >= 0)
		{
			return (Start: St(l, num), Length: Ln(l, num));
		}
		return (Start: 0L, Length: 0L);
	}

	public static byte[] AppendLogical(byte[] l, long start, long length, byte type, int sector)
	{
		int num = LayoutPatcher.Count(l);
		if (num < 4)
		{
			throw new InvalidOperationException("Bảng MBR không hợp lệ.");
		}
		int num2 = (num - 4 + 3) / 4;
		byte[] array = new byte[48 + (4 + (num2 + 1) * 4) * 144];
		Array.Copy(l, array, Math.Min(l.Length, 48 + num * 144));
		int num3 = 48 + (4 + num2 * 4) * 144;
		BitConverter.GetBytes(start).CopyTo(array, num3 + 8);
		BitConverter.GetBytes(length).CopyTo(array, num3 + 16);
		array[num3 + 32] = type;
		array[num3 + 34] = 1;
		BitConverter.GetBytes(4 + (num2 + 1) * 4).CopyTo(array, 4);
		return array;
	}

	public static byte[] AddContainer(byte[] l, long start, long length, out string why)
	{
		why = "";
		if (ContainerIndex(l) >= 0)
		{
			why = "đã có vùng mở rộng";
			return null;
		}
		for (int i = 0; i < Math.Min(4, LayoutPatcher.Count(l)); i++)
		{
			int num = 48 + i * 144;
			if (Ln(l, i) == 0L && l[num + 32] == 0)
			{
				byte[] array = (byte[])l.Clone();
				BitConverter.GetBytes(start).CopyTo(array, num + 8);
				BitConverter.GetBytes(length).CopyTo(array, num + 16);
				BitConverter.GetBytes(0).CopyTo(array, num + 24);
				array[num + 32] = 15;
				array[num + 33] = 0;
				array[num + 34] = 0;
				return array;
			}
		}
		why = "ổ MBR đã đủ 4 khe chính";
		return null;
	}

	public static byte[] Normalize(byte[] l, long diskSize, int sector)
	{
		if (l == null || l.Length < 48 || Style(l) != 0)
		{
			return l;
		}
		int num = LayoutPatcher.Count(l);
		if (num < 4)
		{
			return l;
		}
		if (sector < 512)
		{
			sector = 512;
		}
		int ci = ContainerIndex(l);
		List<byte[]> list = new List<byte[]>();
		for (int i = 4; i < num; i++)
		{
			if (Ln(l, i) > 0 && !IsContainerType(Ty(l, i)))
			{
				byte[] array = new byte[144];
				Array.Copy(l, 48 + i * 144, array, 0, 144);
				list.Add(array);
			}
		}
		if (ci < 0 && list.Count == 0)
		{
			return l;
		}
		if (ci < 0)
		{
			throw new InvalidOperationException("Có phân vùng logical nhưng không có vùng mở rộng.");
		}
		byte[][] array2 = new byte[4][];
		for (int j = 0; j < 4; j++)
		{
			array2[j] = new byte[144];
			Array.Copy(l, 48 + j * 144, array2[j], 0, 144);
		}
		long num2 = St(l, ci);
		long val = num2 + Ln(l, ci);
		if (list.Count == 0)
		{
			Array.Clear(array2[ci], 8, 136);
			return Build(l, array2, new List<byte[]>(), new List<long>(), 0L, 0, -1);
		}
		list = list.OrderBy(S).ToList();
		foreach (byte[] item3 in list)
		{
			if (S(item3) % sector != 0L || L(item3) % sector != 0L || L(item3) <= 0)
			{
				throw new InvalidOperationException("Phân vùng logical không căn sector.");
			}
		}
		for (int k = 1; k < list.Count; k++)
		{
			if (S(list[k]) < S(list[k - 1]) + L(list[k - 1]))
			{
				throw new InvalidOperationException("Hai phân vùng logical chồng nhau.");
			}
		}
		List<(long, long)> list2 = (from i2 in Enumerable.Range(0, 4)
			where i2 != ci && Ln(l, i2) > 0
			select (St(l, i2), St(l, i2) + Ln(l, i2))).ToList();
		long num3 = S(list[0]);
		List<byte[]> list3 = list;
		long num4 = S(list3[list3.Count - 1]);
		List<byte[]> list4 = list;
		long num5 = num4 + L(list4[list4.Count - 1]);
		foreach (var (num6, num7) in list2)
		{
			foreach (byte[] item4 in list)
			{
				if (S(item4) < num7 && num6 < S(item4) + L(item4))
				{
					throw new InvalidOperationException("Phân vùng logical chồng lên phân vùng chính.");
				}
			}
		}
		long num8 = sector;
		foreach (var item5 in list2)
		{
			long item = item5.Item2;
			if (item <= num3)
			{
				num8 = Math.Max(num8, item);
			}
		}
		long num9 = Math.Min(diskSize, 2199023255552L);
		foreach (var item6 in list2)
		{
			long item2 = item6.Item1;
			if (item2 >= num5)
			{
				num9 = Math.Min(num9, item2);
			}
		}
		long num10 = ((num2 < num3 && num2 >= num8) ? num2 : EbrFor(num3, num8));
		long num11 = Math.Max(val, num5);
		if (num11 > num9)
		{
			num11 = Math.Max(num5, num9);
		}
		if (num11 > num9 || num5 > num9)
		{
			throw new InvalidOperationException("Vùng mở rộng chạm phân vùng chính phía sau / vượt cuối ổ (hoặc mốc 2 TB của MBR).");
		}
		foreach (var (num12, num13) in list2)
		{
			if (num12 < num11 && num10 < num13)
			{
				num11 = Math.Min(num11, num12);
			}
		}
		if (num11 < num5)
		{
			throw new InvalidOperationException("Vùng mở rộng chạm phân vùng chính.");
		}
		List<long> list5 = new List<long> { num10 };
		for (int num14 = 1; num14 < list.Count; num14++)
		{
			list5.Add(EbrFor(S(list[num14]), S(list[num14 - 1]) + L(list[num14 - 1])));
		}
		BitConverter.GetBytes(num10).CopyTo(array2[ci], 8);
		BitConverter.GetBytes(num11 - num10).CopyTo(array2[ci], 16);
		BitConverter.GetBytes((uint)(num10 / sector)).CopyTo(array2[ci], 36);
		return Build(l, array2, list, list5, num10, sector, ci);
		long EbrFor(long start, long lowBound)
		{
			long num15 = start - 1048576;
			if (num15 >= lowBound)
			{
				return num15;
			}
			long num16 = (lowBound + sector - 1) / sector * sector;
			if (num16 < start)
			{
				return num16;
			}
			throw new InvalidOperationException("Không còn chỗ cho EBR trước phân vùng logical ở " + start / 1048576 + " MB (cần ≥ 1 sector trống phía trước).");
		}
		static long L(byte[] e)
		{
			return BitConverter.ToInt64(e, 16);
		}
		static long S(byte[] e)
		{
			return BitConverter.ToInt64(e, 8);
		}
	}

	private static byte[] Build(byte[] src, byte[][] prim, List<byte[]> logs, List<long> ebr, long ncs, int sector, int ci)
	{
		int num = 4 + logs.Count * 4;
		byte[] array = new byte[48 + num * 144];
		Array.Copy(src, array, 48);
		BitConverter.GetBytes(num).CopyTo(array, 4);
		for (int i = 0; i < 4; i++)
		{
			Array.Copy(prim[i], 0, array, 48 + i * 144, 144);
		}
		for (int j = 0; j < logs.Count; j++)
		{
			int num2 = 48 + (4 + j * 4) * 144;
			Array.Copy(logs[j], 0, array, num2, 144);
			array[num2 + 33] = 0;
			BitConverter.GetBytes((uint)((BitConverter.ToInt64(logs[j], 8) - ebr[j]) / sector)).CopyTo(array, num2 + 36);
			if (j + 1 < logs.Count)
			{
				int num3 = num2 + 144;
				long num4 = BitConverter.ToInt64(logs[j + 1], 8);
				long num5 = BitConverter.ToInt64(logs[j + 1], 16);
				BitConverter.GetBytes(ebr[j + 1]).CopyTo(array, num3 + 8);
				BitConverter.GetBytes(num4 + num5 - ebr[j + 1]).CopyTo(array, num3 + 16);
				array[num3 + 32] = 5;
				BitConverter.GetBytes((uint)((ebr[j + 1] - ncs) / sector)).CopyTo(array, num3 + 36);
			}
		}
		for (int k = 0; k < num; k++)
		{
			array[48 + k * 144 + 28] = 1;
		}
		return array;
	}

	public static byte[] SetKind(byte[] l, long start, long length, bool toLogical, long diskSize, int sector, out string why)
	{
		why = "";
		if (l == null || Style(l) != 0)
		{
			why = "chỉ ổ MBR";
			return null;
		}
		int num = LayoutPatcher.Count(l);
		int idx = LayoutPatcher.FindByOffset(l, start, length);
		if (idx < 0)
		{
			why = "không thấy phân vùng trong bảng";
			return null;
		}
		if (sector < 512)
		{
			sector = 512;
		}
		byte[] array = new byte[144];
		Array.Copy(l, 48 + idx * 144, array, 0, 144);
		byte b = array[32];
		try
		{
			if (toLogical)
			{
				if (idx >= 4 || IsContainerType(b))
				{
					why = "đã là phân vùng logical";
					return null;
				}
				long num2 = sector;
				for (int i = 0; i < num; i++)
				{
					long num3 = St(l, i) + Ln(l, i);
					if (i != idx && Ln(l, i) > 0 && !IsContainerType(Ty(l, i)) && num3 <= start)
					{
						num2 = Math.Max(num2, num3);
					}
				}
				if (start - num2 < sector)
				{
					why = "không có chỗ cho EBR ngay trước phân vùng (cần ≥ 1 MB trống phía trước) - dời phân vùng sang phải 1 MB trước";
					return null;
				}
				byte[] array2 = (byte[])l.Clone();
				Array.Clear(array2, 48 + idx * 144 + 8, 136);
				if (ContainerIndex(array2) < 0)
				{
					long num4 = ((start - 1048576 >= num2) ? (start - 1048576) : num2);
					array2 = AddContainer(array2, num4, start + length - num4, out why);
					if (array2 == null)
					{
						return null;
					}
				}
				array2 = AppendLogical(array2, start, length, b, sector);
				return Normalize(array2, diskSize, sector);
			}
			if (!IsLogical(l, idx))
			{
				why = "đã là phân vùng chính";
				return null;
			}
			List<int> list = (from k in Enumerable.Range(4, num - 4)
				where IsLogical(l, k)
				orderby St(l, k)
				select k).ToList();
			bool flag = list[0] == idx;
			bool flag2 = list[list.Count - 1] == idx;
			if (!flag && !flag2)
			{
				why = "chỉ đổi được phân vùng logical ĐẦU hoặc CUỐI vùng mở rộng (phân vùng ở giữa sẽ chia đôi vùng mở rộng)";
				return null;
			}
			int num5 = ContainerIndex(l);
			byte[] array3 = (byte[])l.Clone();
			Array.Clear(array3, 48 + idx * 144 + 8, 136);
			List<int> list2 = list.Where((int k) => k != idx).ToList();
			if (list2.Count > 0)
			{
				long num6 = St(l, num5);
				long num7 = num6 + Ln(l, num5);
				if (flag)
				{
					long num8 = St(l, list2[0]);
					num6 = ((num8 - 1048576 >= start + length) ? (num8 - 1048576) : (start + length));
				}
				if (flag2)
				{
					num7 = St(l, list2[list2.Count - 1]) + Ln(l, list2[list2.Count - 1]);
				}
				if (num6 >= num7)
				{
					why = "không co được vùng mở rộng";
					return null;
				}
				BitConverter.GetBytes(num6).CopyTo(array3, 48 + num5 * 144 + 8);
				BitConverter.GetBytes(num7 - num6).CopyTo(array3, 48 + num5 * 144 + 16);
			}
			array3 = Normalize(array3, diskSize, sector);
			int num9 = -1;
			for (int num10 = 0; num10 < 4; num10++)
			{
				if (Ln(array3, num10) == 0L && array3[48 + num10 * 144 + 32] == 0)
				{
					num9 = num10;
					break;
				}
			}
			if (num9 < 0)
			{
				why = "ổ MBR đã dùng hết 4 khe chính";
				return null;
			}
			int num11 = 48 + num9 * 144;
			BitConverter.GetBytes(start).CopyTo(array3, num11 + 8);
			BitConverter.GetBytes(length).CopyTo(array3, num11 + 16);
			array3[num11 + 32] = b;
			array3[num11 + 33] = 0;
			array3[num11 + 34] = 1;
			BitConverter.GetBytes((uint)(start / sector)).CopyTo(array3, num11 + 36);
			Array.Copy(array, 40, array3, num11 + 40, 16);
			for (int num12 = 0; num12 < LayoutPatcher.Count(array3); num12++)
			{
				array3[48 + num12 * 144 + 28] = 1;
			}
			return Normalize(array3, diskSize, sector);
		}
		catch (InvalidOperationException ex)
		{
			why = ex.Message;
			return null;
		}
	}

	public static int SectorOf(byte[] l)
	{
		if (l == null || Style(l) != 0)
		{
			return 512;
		}
		for (int i = 0; i < Math.Min(4, LayoutPatcher.Count(l)); i++)
		{
			long num = St(l, i);
			uint num2 = BitConverter.ToUInt32(l, 48 + i * 144 + 36);
			if (Ln(l, i) > 0 && num2 != 0 && num % num2 == 0L)
			{
				long num3 = num / num2;
				if (num3 == 512 || num3 == 1024 || num3 == 2048 || num3 == 4096)
				{
					return (int)num3;
				}
			}
		}
		return 512;
	}

	public static byte[] PrepareForWrite(byte[] l, long diskSize)
	{
		if (!HasChain(l))
		{
			return l;
		}
		return Normalize(l, (diskSize > 0) ? diskSize : 2199023255552L, SectorOf(l));
	}

	public static string Check(byte[] l, long diskSize, int sector)
	{
		try
		{
			Normalize(l, diskSize, sector);
			return "";
		}
		catch (InvalidOperationException ex)
		{
			return ex.Message;
		}
	}
}
