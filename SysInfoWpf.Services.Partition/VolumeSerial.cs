using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services.Partition;

public static class VolumeSerial
{
	public static string Read(byte[] boot, string fs)
	{
		uint num = ((fs == "FAT32") ? BitConverter.ToUInt32(boot, 67) : BitConverter.ToUInt32(boot, 72));
		return (num >> 16).ToString("X4") + "-" + (num & 0xFFFF).ToString("X4");
	}

	public static uint Parse(string s)
	{
		string text = (s ?? "").Replace("-", "").Trim();
		if (text.Length != 8 || !uint.TryParse(text, NumberStyles.HexNumber, null, out var result))
		{
			throw new FormatException("Số serial phải gồm 8 chữ số hex, VD 1A2B-3C4D.");
		}
		return result;
	}

	public static void Patch(byte[] boot, string fs, uint serial)
	{
		if (boot == null || boot.Length < 512 || boot[510] != 85 || boot[511] != 170)
		{
			throw new InvalidDataException("Boot sector không hợp lệ.");
		}
		if (fs == "NTFS")
		{
			if (Encoding.ASCII.GetString(boot, 3, 8) != "NTFS    ")
			{
				throw new InvalidDataException("Không phải boot sector NTFS.");
			}
			BitConverter.GetBytes(serial).CopyTo(boot, 72);
			return;
		}
		if (fs == "FAT32")
		{
			if (Encoding.ASCII.GetString(boot, 82, 8) != "FAT32   ")
			{
				throw new InvalidDataException("Không phải boot sector FAT32.");
			}
			BitConverter.GetBytes(serial).CopyTo(boot, 67);
			return;
		}
		throw new NotSupportedException("Chỉ hỗ trợ NTFS / FAT32.");
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sa, uint disp, uint flags, nint tmpl);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle h, uint code, nint inBuf, int inSize, nint outBuf, int outSize, out int ret, nint ov);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetFilePointerEx(SafeFileHandle h, long dist, out long newPos, uint method);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool ReadFile(SafeFileHandle h, byte[] buf, int n, out int read, nint ov);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool WriteFile(SafeFileHandle h, byte[] buf, int n, out int written, nint ov);

	private static byte[] ReadAt(SafeFileHandle h, long off, int n)
	{
		byte[] array = new byte[n];
		if (!SetFilePointerEx(h, off, out var _, 0u) || !ReadFile(h, array, n, out var read, IntPtr.Zero) || read != n)
		{
			throw new IOException("Không đọc được sector tại " + off);
		}
		return array;
	}

	private static void WriteAt(SafeFileHandle h, long off, byte[] b)
	{
		if (!SetFilePointerEx(h, off, out var _, 0u) || !WriteFile(h, b, b.Length, out var written, IntPtr.Zero) || written != b.Length)
		{
			throw new IOException("Không ghi được sector tại " + off + " (mã " + Marshal.GetLastWin32Error() + ")");
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool FlushFileBuffers(SafeFileHandle h);

	public static string Apply(char letter, string fs, uint serial)
	{
		using SafeFileHandle safeFileHandle = CreateFile("\\\\.\\" + letter + ":", 3221225472u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
		if (safeFileHandle.IsInvalid)
		{
			throw new IOException("Không mở được ổ " + letter + ":");
		}
		DeviceIoControl(safeFileHandle, 589955u, IntPtr.Zero, 0, IntPtr.Zero, 0, out var ret, IntPtr.Zero);
		if (!DeviceIoControl(safeFileHandle, 589848u, IntPtr.Zero, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero))
		{
			throw new IOException("Ổ " + letter + ": đang được dùng - không khóa được. Chưa thay đổi gì.");
		}
		DeviceIoControl(safeFileHandle, 589856u, IntPtr.Zero, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero);
		byte[] array = ReadAt(safeFileHandle, 0L, 4096);
		int num = BitConverter.ToUInt16(array, 11);
		if (num < 512 || num > 4096)
		{
			throw new InvalidDataException("Cỡ sector trong boot sector không hợp lệ.");
		}
		string result = Read(array, fs);
		BootFsKind bootFsKind = ((fs == "NTFS") ? BootFsKind.Ntfs : ((fs == "FAT32") ? BootFsKind.Fat32 : BootFsKind.Unknown));
		long num2 = BootGeometry.BackupOffset(array, bootFsKind);
		byte[] array2 = ReadAt(safeFileHandle, 0L, num);
		Patch(array2, fs, serial);
		byte[] array3 = null;
		if (num2 > 0)
		{
			try
			{
				array3 = ReadAt(safeFileHandle, num2, num);
			}
			catch (IOException)
			{
				array3 = null;
			}
			if (array3 != null && BootGeometry.Detect(array3) == bootFsKind)
			{
				Patch(array3, fs, serial);
			}
			else
			{
				array3 = null;
			}
		}
		WriteAt(safeFileHandle, 0L, array2);
		if (array3 != null)
		{
			WriteAt(safeFileHandle, num2, array3);
		}
		if (!FlushFileBuffers(safeFileHandle))
		{
			throw new IOException("Không đẩy được boot sector xuống đĩa (FlushFileBuffers mã " + Marshal.GetLastWin32Error() + ").");
		}
		if (Read(ReadAt(safeFileHandle, 0L, num), fs) != Read(array2, fs))
		{
			throw new IOException("Đọc lại boot sector không khớp.");
		}
		return result;
	}
}
