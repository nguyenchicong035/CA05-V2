using System;
using System.Text;

namespace SysInfoWpf.Services.Partition;

public static class PartitionLabels
{
	public const int ProbeBytes = 262144;

	public static string Name(PartInfo p)
	{
		if (p.Kind == PartKind.Unallocated)
		{
			return "*: Chưa phân vùng";
		}
		return ((p.Letter != '\0') ? (p.Letter + ":") : "*:") + (p.Label ?? "").Trim();
	}

	public static string Status(PartInfo p)
	{
		if (p.Kind == PartKind.Unallocated)
		{
			return "";
		}
		if (p.IsSystem || p.Kind == PartKind.Esp)
		{
			return "Hoạt động & Hệ thống";
		}
		if (p.IsBoot || p.Kind == PartKind.Os)
		{
			return "Khởi động";
		}
		if (p.IsHidden)
		{
			if (!p.IsActive)
			{
				return "Ẩn";
			}
			return "Hoạt động & Ẩn";
		}
		if (p.IsActive)
		{
			return "Hoạt động";
		}
		return "Không";
	}

	public static string Type(string style, PartInfo p)
	{
		if (p.Kind == PartKind.Unallocated)
		{
			if (!(style == "GPT"))
			{
				return "Logic";
			}
			return "GPT";
		}
		if (style != "GPT" && p.IsLogical)
		{
			return "Logic";
		}
		if (style != "GPT")
		{
			if (p.Kind != PartKind.Recovery)
			{
				return "Chính";
			}
			return "Chính (Khôi phục)";
		}
		return p.Kind switch
		{
			PartKind.Esp => "GPT (Phân vùng hệ thống EFI)", 
			PartKind.Msr => "GPT (Phân vùng dành riêng)", 
			PartKind.Recovery => "GPT (Phân vùng khôi phục)", 
			PartKind.OtherSystem => "GPT (Khác)", 
			_ => "GPT (Phân vùng dữ liệu)", 
		};
	}

	public static string MergeFolderName(string s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder();
		string text = s.Trim();
		foreach (char c in text)
		{
			if (c >= ' ' && "\\/:*?\"<>|".IndexOf(c) < 0)
			{
				stringBuilder.Append(c);
			}
		}
		string text2 = stringBuilder.ToString().Trim().TrimEnd(new char[2] { '.', ' ' });
		if (text2.Length <= 100)
		{
			return text2;
		}
		return text2.Substring(0, 100);
	}

	public static string Probe(byte[] b)
	{
		if (b == null || b.Length < 512)
		{
			return "";
		}
		if (Eq(3, "-FVE-FS-"))
		{
			return "BitLocker";
		}
		if (Eq(3, "NTFS    "))
		{
			return "NTFS";
		}
		if (Eq(3, "EXFAT   "))
		{
			return "exFAT";
		}
		if (Eq(3, "ReFS"))
		{
			return "ReFS";
		}
		if (Eq(82, "FAT32   "))
		{
			return "FAT32";
		}
		if (Eq(54, "FAT16   ") || Eq(54, "FAT12   ") || Eq(54, "FAT     "))
		{
			return "FAT";
		}
		if (Eq(0, "LUKS") && b[4] == 186 && b[5] == 190)
		{
			return "LUKS";
		}
		if (Eq(0, "XFSB"))
		{
			return "XFS";
		}
		if (Eq(32, "NXSB"))
		{
			return "APFS";
		}
		if (b.Length >= 2048)
		{
			if (b[1080] == 83 && b[1081] == 239)
			{
				uint num = BitConverter.ToUInt32(b, 1116);
				if ((BitConverter.ToUInt32(b, 1120) & 0x2C0) != 0)
				{
					return "EXT4";
				}
				if ((num & 4) == 0)
				{
					return "EXT2";
				}
				return "EXT3";
			}
			if (Eq(1024, "H+") || Eq(1024, "HX"))
			{
				return "HFS+";
			}
		}
		for (int i = 0; i < 4; i++)
		{
			if (Eq(i * 512, "LABELONE"))
			{
				return "LVM2";
			}
		}
		int[] array = new int[4] { 4096, 8192, 16384, 65536 };
		foreach (int num2 in array)
		{
			if (Eq(num2 - 10, "SWAPSPACE2") || Eq(num2 - 10, "SWAP-SPACE"))
			{
				return "Linux swap";
			}
		}
		if (IsMdMagic(b, 0) || IsMdMagic(b, 4096))
		{
			return "Linux RAID (md)";
		}
		if (Eq(65600, "_BHRfS_M"))
		{
			return "btrfs";
		}
		if (HasZfsUberblock(b, 131072, 131072))
		{
			return "ZFS";
		}
		return "";
		bool Eq(int off, string s)
		{
			if (off < 0 || off + s.Length > b.Length)
			{
				return false;
			}
			for (int k = 0; k < s.Length; k++)
			{
				if (b[off + k] != (byte)s[k])
				{
					return false;
				}
			}
			return true;
		}
	}

	public static bool IsMdMagic(byte[] b, int off)
	{
		if (b != null && off >= 0 && off + 4 <= b.Length && b[off] == 252 && b[off + 1] == 78 && b[off + 2] == 43)
		{
			return b[off + 3] == 169;
		}
		return false;
	}

	public static bool HasZfsUberblock(byte[] b, int start, int len)
	{
		if (b == null || start < 0)
		{
			return false;
		}
		int num = (int)Math.Min((long)start + (long)len, b.Length);
		for (int i = start; i + 8 <= num; i += 1024)
		{
			ulong num2 = BitConverter.ToUInt64(b, i);
			if (num2 == 12235020 || num2 == 914716708495687680L)
			{
				return true;
			}
		}
		return false;
	}

	public static string FileSystem(PartInfo p)
	{
		if (p.Kind == PartKind.Unallocated)
		{
			return "Chưa phân vùng";
		}
		if (!string.IsNullOrEmpty(p.FileSystem))
		{
			return p.FileSystem;
		}
		return "Khác";
	}
}
