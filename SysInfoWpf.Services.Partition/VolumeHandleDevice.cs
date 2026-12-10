using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services.Partition;

internal sealed class VolumeHandleDevice : IBlockDevice, IDisposable
{
	private readonly SafeFileHandle _h;

	public long Length => long.MaxValue;

	public bool WriteThrough => true;

	public VolumeHandleDevice(SafeFileHandle h)
	{
		_h = h;
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetFilePointerEx(SafeFileHandle h, long dist, out long np, uint m);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool ReadFile(SafeFileHandle h, byte[] b, int n, out int r, nint ov);

	public void Read(long o, byte[] b, int n)
	{
		long num = o / 4096 * 4096;
		int num2 = (int)(o - num);
		int num3 = (num2 + n + 4096 - 1) / 4096 * 4096;
		byte[] array = new byte[num3];
		if (!SetFilePointerEx(_h, num, out var _, 0u) || !ReadFile(_h, array, num3, out var r, IntPtr.Zero) || r < num2 + n)
		{
			throw new IOException("Đọc ổ đã khóa lỗi tại " + o + " (mã " + Marshal.GetLastWin32Error() + ")");
		}
		Array.Copy(array, num2, b, 0, n);
	}

	public void Write(long o, byte[] b, int n)
	{
		throw new NotSupportedException("Chỉ đọc.");
	}

	public void Flush()
	{
	}

	public void Dispose()
	{
	}
}
