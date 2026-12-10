using System;
using System.Collections.Generic;
using System.Text;

namespace SysInfoWpf.Services.Partition;

public static class LayoutPatcher
{
	public const int HeaderSize = 48;

	public const int EntrySize = 144;

	public static int Count(byte[] layout)
	{
		return BitConverter.ToInt32(layout, 4);
	}

	public static int FindByOffset(byte[] layout, long offset, long length)
	{
		int num = Count(layout);
		for (int i = 0; i < num; i++)
		{
			int num2 = 48 + i * 144;
			if (BitConverter.ToInt64(layout, num2 + 8) == offset && BitConverter.ToInt64(layout, num2 + 16) == length)
			{
				return i;
			}
		}
		return -1;
	}

	public static int FindByNumber(byte[] layout, int partNumber)
	{
		int num = Count(layout);
		for (int i = 0; i < num; i++)
		{
			int num2 = 48 + i * 144;
			if (BitConverter.ToInt64(layout, num2 + 16) > 0 && BitConverter.ToInt32(layout, num2 + 24) == partNumber)
			{
				return i;
			}
		}
		return -1;
	}

	public static void SetStart(byte[] layout, int i, long newOffset)
	{
		int num = Count(layout);
		if (i < 0 || i >= num)
		{
			throw new ArgumentOutOfRangeException("i");
		}
		BitConverter.GetBytes(newOffset).CopyTo(layout, 48 + i * 144 + 8);
		for (int j = 0; j < num; j++)
		{
			layout[48 + j * 144 + 28] = 1;
		}
	}

	public static void SetLength(byte[] layout, int i, long newLength)
	{
		int num = Count(layout);
		if (i < 0 || i >= num)
		{
			throw new ArgumentOutOfRangeException("i");
		}
		if (newLength <= 0)
		{
			throw new ArgumentOutOfRangeException("newLength");
		}
		BitConverter.GetBytes(newLength).CopyTo(layout, 48 + i * 144 + 16);
		for (int j = 0; j < num; j++)
		{
			layout[48 + j * 144 + 28] = 1;
		}
	}

	public static string CheckNewGeometry(byte[] layout, int i, long newOffset, long newLength, long diskSize)
	{
		int num = Count(layout);
		if (i < 0 || i >= num)
		{
			return "Mục phân vùng không hợp lệ.";
		}
		int selfNumber = BitConverter.ToInt32(layout, 48 + i * 144 + 24);
		bool flag = MbrChain.IsLogical(layout, i);
		List<(long, long, int)> list = new List<(long, long, int)>();
		for (int j = 0; j < num; j++)
		{
			if (j == i || Length(layout, j) <= 0 || (flag && ((j >= 4) ? (!MbrChain.IsLogical(layout, j)) : MbrChain.IsContainerType(layout[48 + j * 144 + 32]))))
			{
				continue;
			}
			if (!flag && j < 4 && MbrChain.ContainerIndex(layout) == j)
			{
				long num2 = long.MaxValue;
				for (int k = 4; k < num; k++)
				{
					if (Length(layout, k) > 0 && MbrChain.IsLogical(layout, k))
					{
						num2 = Math.Min(num2, Start(layout, k));
					}
				}
				if (num2 != long.MaxValue)
				{
					long num3 = Math.Max(Start(layout, j), num2 - MbrChain.SectorOf(layout));
					list.Add((num3, Start(layout, j) + Length(layout, j) - num3, -1 - j));
				}
			}
			else
			{
				list.Add((Start(layout, j), Length(layout, j), -1 - j));
			}
		}
		string text = OperationPlanner.CheckDestination(list, diskSize, newOffset, newLength, selfNumber);
		if (text.Length > 0 || (!flag && MbrChain.ContainerIndex(layout) < 0))
		{
			return text;
		}
		byte[] array = (byte[])layout.Clone();
		BitConverter.GetBytes(newOffset).CopyTo(array, 48 + i * 144 + 8);
		BitConverter.GetBytes(newLength).CopyTo(array, 48 + i * 144 + 16);
		return MbrChain.Check(array, diskSize, MbrChain.SectorOf(layout));
	}

	public static byte[] AddPartition(byte[] layout, long offset, long length, int sector, string fs, out string why, bool exact = false, long diskSize = 0L, int mbrKind = 0)
	{
		why = "";
		int num = BitConverter.ToInt32(layout, 0);
		int num2 = Count(layout);
		if ((!exact && offset % 1048576 != 0L) || offset % sector != 0L || length <= 0 || length % sector != 0L)
		{
			why = "vị trí / cỡ không căn";
			return null;
		}
		if (offset < (exact ? sector : 1048576))
		{
			why = "chạm vùng bảng phân vùng";
			return null;
		}
		for (int i = 0; i < num2; i++)
		{
			long num3 = Start(layout, i);
			long num4 = Length(layout, i);
			if ((num != 0 || !MbrChain.IsContainerType(layout[48 + i * 144 + 32])) && num4 > 0 && offset < num3 + num4 && num3 < offset + length)
			{
				why = "chồng phân vùng khác";
				return null;
			}
		}
		switch (num)
		{
		case 1:
		{
			long num12 = BitConverter.ToInt64(layout, 24);
			long num13 = BitConverter.ToInt64(layout, 32);
			int num14 = BitConverter.ToInt32(layout, 40);
			if (offset < num12 || offset + length > num12 + num13)
			{
				why = "ngoài vùng dùng được của GPT";
				return null;
			}
			if (num14 > 0 && num2 + 1 > num14)
			{
				why = "bảng GPT đã đủ " + num14 + " mục";
				return null;
			}
			byte[] array3 = new byte[48 + (num2 + 1) * 144];
			Array.Copy(layout, array3, Math.Min(layout.Length, 48 + num2 * 144));
			BitConverter.GetBytes(num2 + 1).CopyTo(array3, 4);
			int num15 = 48 + num2 * 144;
			BitConverter.GetBytes(1).CopyTo(array3, num15);
			BitConverter.GetBytes(offset).CopyTo(array3, num15 + 8);
			BitConverter.GetBytes(length).CopyTo(array3, num15 + 16);
			new Guid("ebd0a0a2-b9e5-4433-87c0-68b6b72699c7").ToByteArray().CopyTo(array3, num15 + 32);
			Guid.NewGuid().ToByteArray().CopyTo(array3, num15 + 48);
			Encoding.Unicode.GetBytes("Basic data partition").CopyTo(array3, num15 + 72);
			for (int num16 = 0; num16 <= num2; num16++)
			{
				array3[48 + num16 * 144 + 28] = 1;
			}
			return array3;
		}
		case 0:
		{
			if (offset + length > 2199023255552L)
			{
				why = "MBR quá 2 TB";
				return null;
			}
			byte type = (byte)((fs == "FAT32") ? 12u : 7u);
			(long Start, long Length) tuple = MbrChain.Container(layout);
			long item = tuple.Start;
			long item2 = tuple.Length;
			int num5 = 0;
			for (int j = 0; j < Math.Min(4, num2); j++)
			{
				if (Length(layout, j) == 0L && layout[48 + j * 144 + 32] == 0)
				{
					num5++;
				}
			}
			bool flag = item2 > 0 && offset >= item && offset + length <= item + item2;
			bool flag2 = flag || (item2 > 0 && num5 == 0) || (item2 == 0L && num5 == 1 && num2 >= 4);
			if (mbrKind == 2)
			{
				flag2 = true;
			}
			if (mbrKind == 1 && !flag)
			{
				if (num5 == 0)
				{
					why = "ổ MBR đã dùng hết 4 khe chính - chọn tạo dạng Logic";
					return null;
				}
				flag2 = false;
			}
			if ((mbrKind == 1) & flag)
			{
				why = "vùng trống nằm trong vùng mở rộng - chỉ tạo được phân vùng Logic";
				return null;
			}
			if (flag2)
			{
				byte[] array = layout;
				if (item2 == 0L)
				{
					long num6 = sector;
					long num7 = Math.Min((diskSize > 0) ? diskSize : 2199023255552L, 2199023255552L);
					for (int k = 0; k < num2; k++)
					{
						long num8 = Start(layout, k);
						long num9 = Length(layout, k);
						if (num9 > 0)
						{
							if (num8 + num9 <= offset)
							{
								num6 = Math.Max(num6, num8 + num9);
							}
							if (num8 >= offset + length)
							{
								num7 = Math.Min(num7, num8);
							}
						}
					}
					long num10 = ((PartFmt.AlignUp(num6) < offset) ? PartFmt.AlignUp(num6) : num6);
					if (num10 >= offset)
					{
						why = "không còn chỗ cho EBR trước phân vùng logical";
						return null;
					}
					array = MbrChain.AddContainer(layout, num10, (PartFmt.AlignDown(num7) > offset + length) ? (PartFmt.AlignDown(num7) - num10) : (offset + length - num10), out why);
					if (array == null)
					{
						return null;
					}
				}
				byte[] l = MbrChain.AppendLogical(array, offset, length, type, sector);
				try
				{
					return MbrChain.Normalize(l, (diskSize > 0) ? diskSize : 2199023255552L, sector);
				}
				catch (InvalidOperationException ex)
				{
					why = ex.Message;
					return null;
				}
			}
			if (item2 > 0 && offset < item + item2 && item < offset + length)
			{
				why = "chồng vùng mở rộng (logical)";
				return null;
			}
			for (int m = 0; m < Math.Min(4, num2); m++)
			{
				int num11 = 48 + m * 144;
				if (Length(layout, m) == 0L && layout[num11 + 32] == 0)
				{
					byte[] array2 = (byte[])layout.Clone();
					BitConverter.GetBytes(0).CopyTo(array2, num11);
					BitConverter.GetBytes(offset).CopyTo(array2, num11 + 8);
					BitConverter.GetBytes(length).CopyTo(array2, num11 + 16);
					array2[num11 + 32] = (byte)((fs == "FAT32") ? 12u : 7u);
					array2[num11 + 33] = 0;
					array2[num11 + 34] = 1;
					BitConverter.GetBytes((uint)(offset / sector)).CopyTo(array2, num11 + 36);
					for (int n = 0; n < num2; n++)
					{
						array2[48 + n * 144 + 28] = 1;
					}
					return array2;
				}
			}
			why = "ổ MBR đã đủ 4 phân vùng chính";
			return null;
		}
		default:
			why = "ổ chưa khởi tạo";
			return null;
		}
	}

	public static byte[] RemovePartition(byte[] layout, int partNumber, out long removedOffset, out long removedLength, out string why)
	{
		why = "";
		removedOffset = 0L;
		removedLength = 0L;
		if (layout == null || layout.Length < 48)
		{
			why = "bảng phân vùng không hợp lệ";
			return null;
		}
		int num = BitConverter.ToInt32(layout, 0);
		int num2 = Count(layout);
		int num3 = FindByNumber(layout, partNumber);
		if (num3 < 0)
		{
			why = "không tìm thấy phân vùng " + partNumber + " trong bảng";
			return null;
		}
		removedOffset = Start(layout, num3);
		removedLength = Length(layout, num3);
		switch (num)
		{
		case 1:
		{
			int num5 = num2 - 1;
			byte[] array2 = new byte[48 + Math.Max(1, num5) * 144];
			Array.Copy(layout, 0, array2, 0, 48);
			BitConverter.GetBytes(num5).CopyTo(array2, 4);
			int num6 = 0;
			for (int k = 0; k < num2; k++)
			{
				if (k != num3)
				{
					int sourceIndex = 48 + k * 144;
					int num7 = 48 + num6 * 144;
					Array.Copy(layout, sourceIndex, array2, num7, 144);
					array2[num7 + 28] = 1;
					num6++;
				}
			}
			return array2;
		}
		case 0:
		{
			byte[] array = (byte[])layout.Clone();
			int num4 = 48 + num3 * 144;
			for (int i = 8; i < 144; i++)
			{
				array[num4 + i] = 0;
			}
			for (int j = 0; j < num2; j++)
			{
				array[48 + j * 144 + 28] = 1;
			}
			if (num3 >= 4 || MbrChain.HasChain(layout))
			{
				try
				{
					array = MbrChain.Normalize(array, 2199023255552L, MbrChain.SectorOf(layout));
				}
				catch (InvalidOperationException ex)
				{
					why = ex.Message;
					return null;
				}
			}
			return array;
		}
		default:
			why = "kiểu bảng không hỗ trợ";
			return null;
		}
	}

	public static byte[] SetHidden(byte[] layout, int partNumber, bool hide, int newMbrType, out string why)
	{
		why = "";
		if (layout == null || layout.Length < 48)
		{
			why = "bảng không hợp lệ";
			return null;
		}
		int num = BitConverter.ToInt32(layout, 0);
		int num2 = Count(layout);
		int num3 = FindByNumber(layout, partNumber);
		if (num3 < 0)
		{
			why = "không thấy phân vùng " + partNumber;
			return null;
		}
		byte[] array = (byte[])layout.Clone();
		int num4 = 48 + num3 * 144;
		switch (num)
		{
		case 1:
		{
			ulong num5 = BitConverter.ToUInt64(array, num4 + 64);
			num5 = ((!hide) ? (num5 & 0xBFFFFFFFFFFFFFFFuL) : (num5 | 0x4000000000000000L));
			BitConverter.GetBytes(num5).CopyTo(array, num4 + 64);
			break;
		}
		case 0:
			if (newMbrType <= 0)
			{
				why = "mã MBR không hợp lệ";
				return null;
			}
			array[num4 + 32] = (byte)newMbrType;
			break;
		default:
			why = "kiểu bảng không hỗ trợ";
			return null;
		}
		for (int i = 0; i < num2; i++)
		{
			array[48 + i * 144 + 28] = 1;
		}
		return array;
	}

	public static byte[] SetActive(byte[] layout, int partNumber, bool active, out string why)
	{
		why = "";
		if (layout == null || layout.Length < 48 || BitConverter.ToInt32(layout, 0) != 0)
		{
			why = "chỉ hỗ trợ ổ MBR";
			return null;
		}
		int num = Count(layout);
		int num2 = FindByNumber(layout, partNumber);
		if (num2 < 0)
		{
			why = "không thấy phân vùng " + partNumber;
			return null;
		}
		if (active && num2 >= 4)
		{
			why = "phân vùng logical không đặt Active được (BIOS chỉ khởi động từ phân vùng chính)";
			return null;
		}
		byte[] array = (byte[])layout.Clone();
		for (int i = 0; i < num; i++)
		{
			int num3 = 48 + i * 144;
			if (active)
			{
				array[num3 + 33] = ((i == num2) ? ((byte)1) : ((byte)0));
			}
			else if (i == num2)
			{
				array[num3 + 33] = 0;
			}
			array[num3 + 28] = 1;
		}
		return array;
	}

	public static byte[] GetTypeBytes(byte[] layout, int i)
	{
		byte[] array = new byte[16];
		int num = 48 + i * 144;
		if (BitConverter.ToInt32(layout, 0) == 1)
		{
			Array.Copy(layout, num + 32, array, 0, 16);
		}
		else
		{
			array[0] = layout[num + 32];
		}
		return array;
	}

	public static void SetTypeBytes(byte[] layout, int i, byte[] t16)
	{
		int num = Count(layout);
		int num2 = 48 + i * 144;
		if (BitConverter.ToInt32(layout, 0) == 1)
		{
			Array.Copy(t16, 0, layout, num2 + 32, 16);
		}
		else
		{
			layout[num2 + 32] = t16[0];
		}
		for (int j = 0; j < num; j++)
		{
			layout[48 + j * 144 + 28] = 1;
		}
	}

	public static byte[] DiskIdBytes(byte[] layout)
	{
		byte[] array = new byte[16];
		Array.Copy(layout, 8, array, 0, (BitConverter.ToInt32(layout, 0) == 1) ? 16 : 4);
		return array;
	}

	public static long Start(byte[] layout, int i)
	{
		return BitConverter.ToInt64(layout, 48 + i * 144 + 8);
	}

	public static long Length(byte[] layout, int i)
	{
		return BitConverter.ToInt64(layout, 48 + i * 144 + 16);
	}
}
