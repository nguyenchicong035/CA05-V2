using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services.Partition;

internal sealed class QuickVolumeLock : IDisposable
{
	private const uint FSCTL_LOCK_VOLUME = 589848u;

	private const uint FSCTL_UNLOCK_VOLUME = 589852u;

	private const uint FSCTL_DISMOUNT_VOLUME = 589856u;

	private SafeFileHandle _h;

	private bool _locked;

	public long AcquireMs { get; private set; }

	public bool Dismounted { get; private set; }

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sa, uint disp, uint flags, nint tmpl);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle h, uint code, nint inBuf, int inSize, nint outBuf, int outSize, out int ret, nint ov);

	private QuickVolumeLock()
	{
	}

	public static QuickVolumeLock Acquire(string path, bool dismount = true, int attempts = 4, int delayMs = 60)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		SafeFileHandle safeFileHandle = CreateFile((path.Length == 1) ? ("\\\\.\\" + path + ":") : path.TrimEnd('\\'), 3221225472u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
		if (safeFileHandle.IsInvalid)
		{
			int lastWin32Error = Marshal.GetLastWin32Error();
			safeFileHandle.Dispose();
			throw new IOException("Không mở được ổ " + path + " (mã " + lastWin32Error + "). Chưa thay đổi gì.");
		}
		int num = 0;
		bool flag = false;
		int ret;
		for (int i = 0; i < Math.Max(1, attempts); i++)
		{
			if (flag)
			{
				break;
			}
			if (DeviceIoControl(safeFileHandle, 589848u, IntPtr.Zero, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero))
			{
				flag = true;
				continue;
			}
			num = Marshal.GetLastWin32Error();
			if (i + 1 < attempts)
			{
				Thread.Sleep(delayMs);
			}
		}
		if (!flag)
		{
			safeFileHandle.Dispose();
			throw new IOException("Ổ " + path + " đang được chương trình khác dùng - không khóa độc quyền được (mã " + num + "). Đóng các ứng dụng đang mở ổ này rồi thử lại. Chưa thay đổi gì.");
		}
		QuickVolumeLock quickVolumeLock = new QuickVolumeLock
		{
			_h = safeFileHandle,
			_locked = true
		};
		if (dismount)
		{
			quickVolumeLock.Dismounted = DeviceIoControl(safeFileHandle, 589856u, IntPtr.Zero, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero);
		}
		quickVolumeLock.AcquireMs = stopwatch.ElapsedMilliseconds;
		return quickVolumeLock;
	}

	public void Dispose()
	{
		SafeFileHandle h = _h;
		_h = null;
		if (h == null)
		{
			return;
		}
		if (_locked)
		{
			_locked = false;
			try
			{
				DeviceIoControl(h, 589852u, IntPtr.Zero, 0, IntPtr.Zero, 0, out var _, IntPtr.Zero);
			}
			catch (Exception ex)
			{
				Diag.Silent("WinDiskDevice.Catch", ex);
			}
		}
		h.Dispose();
	}
}
