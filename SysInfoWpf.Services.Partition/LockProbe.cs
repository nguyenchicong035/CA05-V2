using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services.Partition;

public static class LockProbe
{
	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string n, uint a, uint s, nint sa, uint d, uint f, nint t);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle h, uint c, nint i, int il, nint o, int ol, out int r, nint ov);

	public static string Test(char letter)
	{
		using SafeFileHandle safeFileHandle = CreateFile("\\\\.\\" + letter + ":", 3221225472u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
		if (safeFileHandle.IsInvalid)
		{
			return "không mở được ổ (mã " + Marshal.GetLastWin32Error() + ")";
		}
		if (!DeviceIoControl(safeFileHandle, 589848u, IntPtr.Zero, 0, IntPtr.Zero, 0, out var r, IntPtr.Zero))
		{
			return "đang có chương trình / Windows dùng (mã " + Marshal.GetLastWin32Error() + ")";
		}
		DeviceIoControl(safeFileHandle, 589852u, IntPtr.Zero, 0, IntPtr.Zero, 0, out r, IntPtr.Zero);
		return "";
	}
}
