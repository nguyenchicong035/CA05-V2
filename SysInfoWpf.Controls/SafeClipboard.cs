using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using SysInfoWpf.Services;

namespace SysInfoWpf.Controls;

public static class SafeClipboard
{
	public const int MaxAttempts = 6;

	public const int DelayMs = 40;

	private const uint CF_UNICODETEXT = 13u;

	private const uint GMEM_MOVEABLE = 2u;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool OpenClipboard(nint hWndNewOwner);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool CloseClipboard();

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool EmptyClipboard();

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint SetClipboardData(uint uFormat, nint hMem);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint GlobalAlloc(uint uFlags, nuint dwBytes);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint GlobalLock(nint hMem);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GlobalUnlock(nint hMem);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint GlobalFree(nint hMem);

	public static async Task<bool> TrySetTextAsync(string text)
	{
		string data = text ?? "";
		nint owner = IntPtr.Zero;
		try
		{
			Window window = Application.Current?.MainWindow;
			if (window != null)
			{
				owner = new WindowInteropHelper(window).Handle;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Ui.Catch", ex);
		}
		string error = null;
		for (int i = 0; i < 6; i++)
		{
			if (TryOnce(data, owner, out error))
			{
				return true;
			}
			if (i < 5)
			{
				await Task.Delay(40);
			}
		}
		Diag.Log("Clipboard", "Warn", $"Không ghi được clipboard sau {6} lần thử: {error}");
		return false;
	}

	private static bool TryOnce(string text, nint owner, out string error)
	{
		error = null;
		if (!OpenClipboard(owner))
		{
			error = "OpenClipboard lỗi Win32 " + Marshal.GetLastWin32Error();
			return false;
		}
		nint num = IntPtr.Zero;
		try
		{
			if (!EmptyClipboard())
			{
				error = "EmptyClipboard lỗi Win32 " + Marshal.GetLastWin32Error();
				return false;
			}
			int value = (text.Length + 1) * 2;
			num = GlobalAlloc(2u, new UIntPtr((uint)value));
			if (num == IntPtr.Zero)
			{
				error = "GlobalAlloc lỗi Win32 " + Marshal.GetLastWin32Error();
				return false;
			}
			nint num2 = GlobalLock(num);
			if (num2 == IntPtr.Zero)
			{
				error = "GlobalLock lỗi Win32 " + Marshal.GetLastWin32Error();
				return false;
			}
			try
			{
				if (text.Length > 0)
				{
					Marshal.Copy(text.ToCharArray(), 0, num2, text.Length);
				}
				Marshal.WriteInt16(num2, text.Length * 2, 0);
			}
			finally
			{
				GlobalUnlock(num);
			}
			if (SetClipboardData(13u, num) == IntPtr.Zero)
			{
				error = "SetClipboardData lỗi Win32 " + Marshal.GetLastWin32Error();
				return false;
			}
			num = IntPtr.Zero;
			return true;
		}
		finally
		{
			if (num != IntPtr.Zero)
			{
				GlobalFree(num);
			}
			CloseClipboard();
		}
	}
}
