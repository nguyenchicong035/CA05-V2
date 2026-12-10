using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services.Partition;

public static class DiskPartitionBackup
{
	private const uint IOCTL_DISK_GET_DRIVE_LAYOUT_EX = 458832u;

	public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SysInfo", "Backups", "PartitionTables");

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sa, uint disp, uint flags, nint tmpl);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle h, uint code, nint inBuf, int inSize, byte[] outBuf, int outSize, out int ret, nint ov);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetFilePointerEx(SafeFileHandle h, long dist, out long newPos, uint method);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool ReadFile(SafeFileHandle h, byte[] buf, int n, out int read, nint ov);

	public static string Backup(DiskLayout d)
	{
		if (OperatingSystem.IsWindows() && !string.IsNullOrEmpty(d.UniqueId))
		{
			int num = DiskPartitionManagerService.ResolveDisk(d.Number, d.UniqueId);
			DiskIdentity.Require(d.UniqueId, DiskPartitionManagerService.DiskIdFor(num, d.UniqueId), num);
			if (num != d.Number)
			{
				d = d.Clone();
				d.Number = num;
			}
		}
		Directory.CreateDirectory(Dir);
		string text = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
		string text2 = Path.Combine(Dir, "Disk_" + d.Number + "_" + text + ".bin");
		using (SafeFileHandle safeFileHandle = CreateFile("\\\\.\\PhysicalDrive" + d.Number, 2147483648u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero))
		{
			if (safeFileHandle.IsInvalid)
			{
				throw new InvalidOperationException("Không mở được ổ vật lý " + d.Number + " để sao lưu (mã " + Marshal.GetLastWin32Error() + ")");
			}
			byte[] array = new byte[65536];
			if (!DeviceIoControl(safeFileHandle, 458832u, IntPtr.Zero, 0, array, array.Length, out var ret, IntPtr.Zero))
			{
				throw new InvalidOperationException("Không đọc được cấu trúc phân vùng (IOCTL_DISK_GET_DRIVE_LAYOUT_EX, mã " + Marshal.GetLastWin32Error() + ")");
			}
			int num2 = ((d.SectorSize > 0) ? d.SectorSize : 512);
			byte[] array2 = ReadAt(safeFileHandle, 0L, 34 * num2);
			long num3 = (d.Size / num2 - 33) * num2;
			byte[] array3 = ((num3 > 0) ? ReadAt(safeFileHandle, num3, 33 * num2) : new byte[0]);
			using FileStream output = new FileStream(text2, FileMode.CreateNew, FileAccess.Write);
			using BinaryWriter binaryWriter = new BinaryWriter(output);
			binaryWriter.Write(Encoding.ASCII.GetBytes("CA05PTBK"));
			binaryWriter.Write(1);
			binaryWriter.Write(num2);
			binaryWriter.Write(d.Size);
			binaryWriter.Write(num3);
			binaryWriter.Write(ret);
			binaryWriter.Write(array, 0, ret);
			binaryWriter.Write(array2.Length);
			binaryWriter.Write(array2);
			binaryWriter.Write(array3.Length);
			binaryWriter.Write(array3);
		}
		File.WriteAllText(Path.ChangeExtension(text2, ".json"), JsonSerializer.Serialize(new
		{
			Number = d.Number,
			Model = d.Model,
			Size = d.Size,
			Style = d.Style,
			Partitions = from p in d.Parts
				where p.Kind != PartKind.Unallocated
				select new
				{
					PartitionNumber = p.PartitionNumber,
					Offset = p.Offset,
					Size = p.Size,
					Letter = p.LetterText,
					Label = p.Label,
					FileSystem = p.FileSystem,
					GptType = p.GptType,
					MbrType = p.MbrType,
					Kind = p.Kind.ToString()
				}
		}, new JsonSerializerOptions
		{
			WriteIndented = true
		}));
		return text2;
	}

	private static byte[] ReadAt(SafeFileHandle h, long off, int len)
	{
		byte[] array = new byte[len];
		if (!SetFilePointerEx(h, off, out var _, 0u))
		{
			throw new InvalidOperationException("Không đặt được vị trí đọc sector (mã " + Marshal.GetLastWin32Error() + ")");
		}
		if (!ReadFile(h, array, len, out var read, IntPtr.Zero) || read != len)
		{
			throw new InvalidOperationException("Không đọc được sector bảng phân vùng (mã " + Marshal.GetLastWin32Error() + ")");
		}
		return array;
	}
}
