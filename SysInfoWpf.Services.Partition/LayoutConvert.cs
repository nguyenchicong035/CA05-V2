using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SysInfoWpf.Services.Partition;

public static class LayoutConvert
{
	public const int Header = 48;

	public const int Entry = 144;

	public static string CheckToMbr(DiskLayout d)
	{
		if (d.Style != "GPT")
		{
			return "Ổ không phải GPT.";
		}
		if (d.IsBoot || d.IsSystem || d.Parts.Any((PartInfo p) => p.Kind == PartKind.Os || p.Kind == PartKind.Esp))
		{
			return "Ổ chứa Windows / EFI - không chuyển sang MBR khi đang chạy (máy UEFI cần GPT để khởi động).";
		}
		List<PartInfo> list = d.Parts.Where((PartInfo p) => p.Kind != PartKind.Unallocated && p.Kind != PartKind.Msr).ToList();
		if (list.Count > 4)
		{
			List<PartInfo> list2 = list.OrderBy((PartInfo p) => p.Offset).ToList();
			int num = Math.Max(512, d.SectorSize);
			for (int num2 = 3; num2 < list2.Count; num2++)
			{
				if (list2[num2].Offset - list2[num2 - 1].End < num)
				{
					return "MBR chỉ có 4 khe chính; " + (list2.Count - 3) + " phân vùng cuối phải thành logical nhưng phân vùng " + ((list2[num2].Letter != '\0') ? (list2[num2].Letter + ": ") : "") + "nằm sát phân vùng trước (không có chỗ cho EBR). Dời phân vùng chừa 1 MB rồi thử lại.";
				}
			}
		}
		if (list.Any((PartInfo p) => p.End > 2199023255552L))
		{
			return "Có phân vùng vượt mốc 2 TB - MBR không quản lý được.";
		}
		if (list.Any((PartInfo p) => p.Kind == PartKind.OtherSystem))
		{
			return "Có phân vùng hệ thống lạ - không chuyển.";
		}
		return "";
	}

	public static string CheckToGpt(DiskLayout d)
	{
		if (d.Style != "MBR")
		{
			return "Ổ không phải MBR.";
		}
		if (d.IsBoot || d.IsSystem || d.Parts.Any((PartInfo p) => p.Kind == PartKind.Os))
		{
			return "Ổ Windows: dùng mục Chuyển MBR sang GPT (ổ Windows, mbr2gpt).";
		}
		List<PartInfo> source = d.Parts.Where((PartInfo p) => p.Kind != PartKind.Unallocated).ToList();
		int sec = Math.Max(512, d.SectorSize);
		if (source.Any((PartInfo p) => p.Offset < 34L * (long)sec))
		{
			return "Phân vùng đầu nằm quá sát đầu ổ - không đủ chỗ cho bảng GPT.";
		}
		if (source.Any((PartInfo p) => p.End > d.Size - 33L * (long)sec))
		{
			return "Phân vùng cuối nằm quá sát cuối ổ - không đủ chỗ cho bảng GPT dự phòng.";
		}
		return "";
	}

	public static byte MbrTypeFor(PartInfo p)
	{
		if (p.Kind != PartKind.Recovery)
		{
			if (!(p.FileSystem == "FAT32"))
			{
				return 7;
			}
			return 12;
		}
		return 39;
	}

	public static byte[] BuildMbr(uint signature, IList<LayoutEntry> parts, int sectorSize = 512, long diskSize = 0L)
	{
		int num = ((sectorSize >= 512) ? sectorSize : 512);
		if (parts.Count > 4)
		{
			List<LayoutEntry> list = parts.OrderBy((LayoutEntry p) => p.Offset).ToList();
			byte[] l = BuildMbr(signature, list.Take(3).ToList(), num, 0L);
			long num2 = Math.Max(list[2].Offset + list[2].Length, list[3].Offset - 1048576);
			if (num2 >= list[3].Offset)
			{
				num2 = list[3].Offset - num;
			}
			long num3 = list[list.Count - 1].Offset + list[list.Count - 1].Length;
			byte[] array = MbrChain.AddContainer(l, num2, num3 - num2, out var why) ?? throw new ArgumentException(why);
			for (int num4 = 3; num4 < list.Count; num4++)
			{
				array = MbrChain.AppendLogical(array, list[num4].Offset, list[num4].Length, list[num4].MbrType, num);
				int num5 = 48 + (LayoutPatcher.Count(array) - 4) * 144;
				MbrPartitionId(signature, list[num4].Offset).ToByteArray().CopyTo(array, num5 + 40);
			}
			return MbrChain.Normalize(array, (diskSize > 0) ? diskSize : 2199023255552L, num);
		}
		byte[] array2 = new byte[624];
		BitConverter.GetBytes(0).CopyTo(array2, 0);
		BitConverter.GetBytes(4).CopyTo(array2, 4);
		BitConverter.GetBytes(signature).CopyTo(array2, 8);
		for (int num6 = 0; num6 < 4; num6++)
		{
			int num7 = 48 + num6 * 144;
			BitConverter.GetBytes(0).CopyTo(array2, num7);
			array2[num7 + 28] = 1;
			if (num6 < parts.Count)
			{
				LayoutEntry layoutEntry = parts[num6];
				BitConverter.GetBytes(layoutEntry.Offset).CopyTo(array2, num7 + 8);
				BitConverter.GetBytes(layoutEntry.Length).CopyTo(array2, num7 + 16);
				BitConverter.GetBytes(num6 + 1).CopyTo(array2, num7 + 24);
				array2[num7 + 32] = layoutEntry.MbrType;
				array2[num7 + 33] = 0;
				array2[num7 + 34] = 1;
				BitConverter.GetBytes((uint)(layoutEntry.Offset / num)).CopyTo(array2, num7 + 36);
				MbrPartitionId(signature, layoutEntry.Offset).ToByteArray().CopyTo(array2, num7 + 40);
			}
		}
		return array2;
	}

	public static Guid MbrPartitionId(uint signature, long offset)
	{
		byte[] array = new byte[16];
		BitConverter.GetBytes(signature).CopyTo(array, 0);
		BitConverter.GetBytes(offset).CopyTo(array, 8);
		return new Guid(array);
	}

	public static byte[] BuildGpt(byte[] headerFromGet, IList<LayoutEntry> parts)
	{
		byte[] array = new byte[48 + Math.Max(1, parts.Count) * 144];
		Array.Copy(headerFromGet, 0, array, 0, 48);
		BitConverter.GetBytes(1).CopyTo(array, 0);
		BitConverter.GetBytes(parts.Count).CopyTo(array, 4);
		for (int i = 0; i < parts.Count; i++)
		{
			int num = 48 + i * 144;
			LayoutEntry layoutEntry = parts[i];
			BitConverter.GetBytes(1).CopyTo(array, num);
			BitConverter.GetBytes(layoutEntry.Offset).CopyTo(array, num + 8);
			BitConverter.GetBytes(layoutEntry.Length).CopyTo(array, num + 16);
			BitConverter.GetBytes(i + 1).CopyTo(array, num + 24);
			array[num + 28] = 1;
			layoutEntry.GptType.ToByteArray().CopyTo(array, num + 32);
			layoutEntry.GptId.ToByteArray().CopyTo(array, num + 48);
			BitConverter.GetBytes(layoutEntry.Attributes).CopyTo(array, num + 64);
			byte[] bytes = Encoding.Unicode.GetBytes(((layoutEntry.Name ?? "").Length > 35) ? layoutEntry.Name.Substring(0, 35) : (layoutEntry.Name ?? ""));
			Array.Copy(bytes, 0, array, num + 72, Math.Min(bytes.Length, 72));
		}
		return array;
	}

	public static string Encode(IEnumerable<LayoutEntry> e)
	{
		return string.Join(";", e.Select((LayoutEntry x) => x.Offset + "," + x.Length + "," + x.MbrType.ToString("X2") + "," + x.GptType.ToString("D") + "," + x.GptId.ToString("D") + "," + x.Attributes.ToString("X") + "," + Convert.ToBase64String(Encoding.Unicode.GetBytes(x.Name ?? ""))));
	}

	public static List<LayoutEntry> Decode(string s)
	{
		List<LayoutEntry> list = new List<LayoutEntry>();
		string[] array = (s ?? "").Split(new char[1] { ';' }, StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < array.Length; i++)
		{
			string[] array2 = array[i].Split(',');
			LayoutEntry layoutEntry = new LayoutEntry
			{
				Offset = long.Parse(array2[0]),
				Length = long.Parse(array2[1]),
				MbrType = Convert.ToByte(array2[2], 16),
				GptType = Guid.Parse(array2[3])
			};
			if (array2.Length >= 7)
			{
				layoutEntry.GptId = Guid.Parse(array2[4]);
				layoutEntry.Attributes = Convert.ToUInt64(array2[5], 16);
				try
				{
					layoutEntry.Name = Encoding.Unicode.GetString(Convert.FromBase64String(array2[6]));
				}
				catch (Exception)
				{
				}
			}
			list.Add(layoutEntry);
		}
		return list;
	}

	public static List<LayoutEntry> Plan(DiskLayout d, string to)
	{
		return (from p in d.Parts
			where p.Kind != PartKind.Unallocated && (!(to == "MBR") || p.Kind != PartKind.Msr)
			orderby p.Offset
			select new LayoutEntry
			{
				Offset = p.Offset,
				Length = p.Size,
				MbrType = MbrTypeFor(p),
				GptType = ((p.Kind == PartKind.Recovery) ? LayoutEntry.Recovery : LayoutEntry.BasicData),
				Attributes = ((p.Kind == PartKind.Recovery) ? 9223372036854775809uL : 0)
			}).ToList();
	}

	public static string TableDigest(byte[] layout, bool dropMsr)
	{
		int num = BitConverter.ToInt32(layout, 0);
		int num2 = BitConverter.ToInt32(layout, 4);
		List<(long, long)> list = new List<(long, long)>();
		for (int i = 0; i < num2 && 48 + (i + 1) * 144 <= layout.Length; i++)
		{
			int num3 = 48 + i * 144;
			long item = BitConverter.ToInt64(layout, num3 + 8);
			long num4 = BitConverter.ToInt64(layout, num3 + 16);
			if (num4 <= 0 || (num == 0 && MbrChain.IsContainerType(layout[num3 + 32])))
			{
				continue;
			}
			if (dropMsr && num == 1)
			{
				byte[] array = new byte[16];
				Array.Copy(layout, num3 + 32, array, 0, 16);
				if (string.Equals(new Guid(array).ToString("B"), "{e3c9e316-0b5c-4db8-817d-f92df00215ae}", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
			}
			list.Add((item, num4));
		}
		return Digest(list);
	}

	public static string TableDigest(IEnumerable<LayoutEntry> plan)
	{
		return Digest(from p in plan
			where p.Length > 0
			select (Offset: p.Offset, Length: p.Length));
	}

	private static string Digest(IEnumerable<(long Offset, long Length)> entries)
	{
		StringBuilder stringBuilder = new StringBuilder();
		foreach (var (value, value2) in from x in entries
			orderby x.Offset, x.Length
			select x)
		{
			stringBuilder.Append(value).Append(':').Append(value2)
				.Append(';');
		}
		return stringBuilder.ToString();
	}

	public static List<(long Offset, long Length)> Entries(byte[] layout)
	{
		int num = BitConverter.ToInt32(layout, 4);
		List<(long, long)> list = new List<(long, long)>();
		for (int i = 0; i < num && 48 + (i + 1) * 144 <= layout.Length; i++)
		{
			int num2 = 48 + i * 144;
			long item = BitConverter.ToInt64(layout, num2 + 8);
			long num3 = BitConverter.ToInt64(layout, num2 + 16);
			if ((BitConverter.ToInt32(layout, 0) != 0 || !MbrChain.IsContainerType(layout[num2 + 32])) && num3 > 0)
			{
				list.Add((item, num3));
			}
		}
		return list.OrderBy(((long, long) x) => x.Item1).ToList();
	}
}
