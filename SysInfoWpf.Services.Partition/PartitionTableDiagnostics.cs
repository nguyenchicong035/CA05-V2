using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services.Partition;

public static class PartitionTableDiagnostics
{
	public sealed class GptHeader
	{
		public bool Valid;

		public uint HeaderCrc;

		public uint ComputedCrc;

		public uint EntriesCrc;

		public long Current;

		public long Backup;

		public long FirstUsable;

		public long LastUsable;

		public long EntriesLba;

		public int EntryCount;

		public int EntrySize;

		public Guid DiskGuid;
	}

	private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select((int n) =>
	{
		uint num = (uint)n;
		for (int i = 0; i < 8; i++)
		{
			num = (((num & 1) != 0) ? (0xEDB88320u ^ (num >> 1)) : (num >> 1));
		}
		return num;
	}).ToArray();

	public static uint Crc32(byte[] b, int off, int len)
	{
		uint num = uint.MaxValue;
		for (int i = off; i < off + len; i++)
		{
			num = CrcTable[(num ^ b[i]) & 0xFF] ^ (num >> 8);
		}
		return num ^ 0xFFFFFFFFu;
	}

	public static GptHeader ParseHeader(byte[] sector)
	{
		GptHeader gptHeader = new GptHeader();
		if (sector == null || sector.Length < 92 || Encoding.ASCII.GetString(sector, 0, 8) != "EFI PART")
		{
			return gptHeader;
		}
		int num = BitConverter.ToInt32(sector, 12);
		if (num < 92 || num > sector.Length)
		{
			return gptHeader;
		}
		gptHeader.HeaderCrc = BitConverter.ToUInt32(sector, 16);
		byte[] array = (byte[])sector.Clone();
		array[16] = (array[17] = (array[18] = (array[19] = 0)));
		gptHeader.ComputedCrc = Crc32(array, 0, num);
		gptHeader.Current = BitConverter.ToInt64(sector, 24);
		gptHeader.Backup = BitConverter.ToInt64(sector, 32);
		gptHeader.FirstUsable = BitConverter.ToInt64(sector, 40);
		gptHeader.LastUsable = BitConverter.ToInt64(sector, 48);
		byte[] array2 = new byte[16];
		Array.Copy(sector, 56, array2, 0, 16);
		gptHeader.DiskGuid = new Guid(array2);
		gptHeader.EntriesLba = BitConverter.ToInt64(sector, 72);
		gptHeader.EntryCount = BitConverter.ToInt32(sector, 80);
		gptHeader.EntrySize = BitConverter.ToInt32(sector, 84);
		gptHeader.EntriesCrc = BitConverter.ToUInt32(sector, 88);
		gptHeader.Valid = true;
		return gptHeader;
	}

	public static List<TableFinding> Analyze(byte[] mbr, byte[] primary, byte[] entries, byte[] backup, int sector, long totalSectors)
	{
		List<TableFinding> f = new List<TableFinding>();
		bool flag = mbr != null && mbr.Length >= 512 && mbr[510] == 85 && mbr[511] == 170 && mbr[450] == 238;
		GptHeader gptHeader = ParseHeader(primary);
		if (!gptHeader.Valid)
		{
			if (mbr != null && mbr.Length >= 512 && mbr[510] == 85 && mbr[511] == 170)
			{
				Ok("Ổ dùng bảng MBR (không phải GPT).", "chữ ký MBR 55AA");
			}
			else
			{
				Bad("Không thấy bảng phân vùng hợp lệ (không có MBR 55AA, không có GPT 'EFI PART').", "LBA 0 / LBA 1");
			}
			return f;
		}
		if (!flag)
		{
			Bad("MBR bảo vệ (protective MBR, loại EE) không đúng.", "LBA 0 mục 1");
		}
		if (gptHeader.HeaderCrc == gptHeader.ComputedCrc)
		{
			Ok("Tiêu đề GPT chính hợp lệ (CRC32 khớp).", "CRC " + gptHeader.HeaderCrc.ToString("X8"));
		}
		else
		{
			Bad("Tiêu đề GPT chính SAI CRC32 - tiêu đề bị hỏng.", "ghi " + gptHeader.HeaderCrc.ToString("X8") + " / tính " + gptHeader.ComputedCrc.ToString("X8"));
		}
		int num = gptHeader.EntryCount * gptHeader.EntrySize;
		if (entries != null && entries.Length >= num && num > 0)
		{
			uint num2 = Crc32(entries, 0, num);
			if (num2 == gptHeader.EntriesCrc)
			{
				Ok("Mảng mục phân vùng GPT hợp lệ (CRC32 khớp).", gptHeader.EntryCount + " mục × " + gptHeader.EntrySize + " byte");
			}
			else
			{
				Bad("Mảng mục phân vùng GPT SAI CRC32.", "ghi " + gptHeader.EntriesCrc.ToString("X8") + " / tính " + num2.ToString("X8"));
			}
			List<(long, long, int)> list = new List<(long, long, int)>();
			for (int i = 0; i < gptHeader.EntryCount; i++)
			{
				int num3 = i * gptHeader.EntrySize;
				bool flag2 = true;
				for (int j = 0; j < 16; j++)
				{
					if (entries[num3 + j] != 0)
					{
						flag2 = false;
						break;
					}
				}
				if (!flag2)
				{
					long num4 = BitConverter.ToInt64(entries, num3 + 32);
					long num5 = BitConverter.ToInt64(entries, num3 + 40);
					list.Add((num4, num5, i + 1));
					if (num4 < gptHeader.FirstUsable || num5 > gptHeader.LastUsable || num5 < num4)
					{
						Bad("Mục phân vùng " + (i + 1) + " nằm ngoài vùng dùng được / ranh giới sai.", "LBA " + num4 + " - " + num5);
					}
					if (num4 * sector % 1048576 != 0L)
					{
						Ok("Mục phân vùng " + (i + 1) + " không căn 1 MiB (ảnh hưởng hiệu năng SSD, không hỏng dữ liệu).", "bắt đầu LBA " + num4);
					}
				}
			}
			List<(long, long, int)> list2 = list.OrderBy(((long a, long b, int idx) x) => x.a).ToList();
			bool flag3 = false;
			for (int num6 = 1; num6 < list2.Count; num6++)
			{
				if (list2[num6].Item1 <= list2[num6 - 1].Item2)
				{
					flag3 = true;
					Bad("Phân vùng " + list2[num6 - 1].Item3 + " và " + list2[num6].Item3 + " CHỒNG LÊN nhau.", "LBA " + list2[num6 - 1].Item2 + " ≥ " + list2[num6].Item1);
				}
			}
			if (list2.Count > 0 && !flag3)
			{
				Ok(list2.Count + " phân vùng, không chồng lấn.");
			}
		}
		GptHeader gptHeader2 = ParseHeader(backup);
		if (!gptHeader2.Valid)
		{
			Bad("GPT DỰ PHÒNG (cuối ổ) không có hoặc hỏng.", "LBA " + (totalSectors - 1));
		}
		else
		{
			if (gptHeader2.HeaderCrc != gptHeader2.ComputedCrc)
			{
				Bad("Tiêu đề GPT dự phòng SAI CRC32.");
			}
			else if (gptHeader2.DiskGuid != gptHeader.DiskGuid || gptHeader2.EntriesCrc != gptHeader.EntriesCrc || gptHeader2.EntryCount != gptHeader.EntryCount)
			{
				Bad("GPT chính và GPT dự phòng KHÔNG khớp nhau (GUID ổ / mảng mục khác).", "CRC mục chính " + gptHeader.EntriesCrc.ToString("X8") + " / dự phòng " + gptHeader2.EntriesCrc.ToString("X8"));
			}
			else
			{
				Ok("GPT dự phòng khớp GPT chính.");
			}
			if (gptHeader.Backup != totalSectors - 1)
			{
				Bad("Tiêu đề GPT chỉ tới GPT dự phòng ở LBA " + gptHeader.Backup + " nhưng ổ kết thúc ở LBA " + (totalSectors - 1) + " (ổ đã đổi dung lượng / clone sang ổ khác cỡ?).");
			}
		}
		return f;
		void Bad(string t, string e = "")
		{
			f.Add(new TableFinding
			{
				Error = true,
				Text = t,
				Evidence = e
			});
		}
		void Ok(string t, string e = "")
		{
			f.Add(new TableFinding
			{
				Text = t,
				Evidence = e
			});
		}
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sa, uint disp, uint flags, nint tmpl);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetFilePointerEx(SafeFileHandle h, long dist, out long newPos, uint method);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool ReadFile(SafeFileHandle h, byte[] buf, int n, out int read, nint ov);

	private static byte[] Read(SafeFileHandle h, long off, int len)
	{
		byte[] array = new byte[len];
		if (!SetFilePointerEx(h, off, out var _, 0u) || !ReadFile(h, array, len, out var read, IntPtr.Zero) || read != len)
		{
			return null;
		}
		return array;
	}

	public static List<TableFinding> Check(DiskLayout d)
	{
		int num = ((d.SectorSize > 0) ? d.SectorSize : 512);
		using SafeFileHandle safeFileHandle = CreateFile("\\\\.\\PhysicalDrive" + d.Number, 2147483648u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
		if (safeFileHandle.IsInvalid)
		{
			throw new InvalidOperationException("Không mở được ổ (mã " + Marshal.GetLastWin32Error() + ") - cần quyền Quản trị.");
		}
		byte[] mbr = Read(safeFileHandle, 0L, num);
		byte[] array = Read(safeFileHandle, num, num);
		GptHeader gptHeader = ParseHeader(array);
		byte[] entries = null;
		if (gptHeader.Valid && gptHeader.EntryCount > 0 && gptHeader.EntryCount <= 4096 && gptHeader.EntrySize >= 128 && gptHeader.EntrySize <= 1024 && gptHeader.EntriesLba > 0)
		{
			entries = Read(len: (gptHeader.EntryCount * gptHeader.EntrySize + num - 1) / num * num, h: safeFileHandle, off: gptHeader.EntriesLba * num);
		}
		long num2 = d.Size / num;
		byte[] backup = Read(safeFileHandle, (num2 - 1) * num, num);
		return Analyze(mbr, array, entries, backup, num, num2);
	}
}
