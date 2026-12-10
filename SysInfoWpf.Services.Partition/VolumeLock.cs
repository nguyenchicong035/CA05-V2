using System;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services.Partition;

public sealed class VolumeLock : IDisposable
{
	private readonly SafeFileHandle _h;

	public (byte[] Bitmap, long Clusters, int ClusterSize)? Bitmap { get; private set; }

	public string BitmapNote { get; private set; } = "";

	public string FsBefore { get; private set; } = "";

	public long UsedBefore { get; private set; } = -1L;

	public bool? ExtentMatches { get; private set; }

	public string ExtentNote { get; private set; } = "";

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sa, uint disp, uint flags, nint tmpl);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle h, uint code, nint inBuf, int inSize, nint outBuf, int outSize, out int ret, nint ov);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int ret, nint ov);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool GetDiskFreeSpace(string root, out uint secPerCluster, out uint bytesPerSector, out uint freeClusters, out uint totalClusters);

	public VolumeLock(string path, bool readBitmap)
		: this(path, readBitmap ? null : null, readBitmap, -1, 0L, 0L)
	{
	}

	public VolumeLock(string path, bool readBitmap, int expectDisk, long expectOffset, long expectLength)
		: this(path, null, readBitmap, expectDisk, expectOffset, expectLength)
	{
	}

	private static (bool? Ok, string Note) CheckExtent(SafeFileHandle h, int disk, long offset, long length)
	{
		byte[] array = new byte[104];
		if (!DeviceIoControl(h, 5636096u, null, 0, array, array.Length, out var ret, IntPtr.Zero))
		{
			int lastWin32Error = Marshal.GetLastWin32Error();
			if (lastWin32Error != 234)
			{
				return (Ok: null, Note: "không đọc được extent của volume (mã " + lastWin32Error + ")");
			}
			return (Ok: false, Note: "volume gồm nhiều extent (không phải 1 phân vùng cơ bản)");
		}
		if (ret < 32)
		{
			return (Ok: null, Note: "dữ liệu extent quá ngắn (" + ret + " byte)");
		}
		int num = BitConverter.ToInt32(array, 0);
		if (num != 1)
		{
			return (Ok: false, Note: "volume có " + num + " extent");
		}
		int num2 = BitConverter.ToInt32(array, 8);
		long num3 = BitConverter.ToInt64(array, 16);
		long num4 = BitConverter.ToInt64(array, 24);
		if (num2 != disk || num3 != offset || num4 != length)
		{
			return (Ok: false, Note: "volume khóa nằm ở ổ " + num2 + " byte " + num3 + " (" + num4 + " B), phân vùng đang dời ở ổ " + disk + " byte " + offset + " (" + length + " B)");
		}
		return (Ok: true, Note: "volume khóa đúng là phân vùng đang dời (ổ " + num2 + ", byte " + num3 + ", " + PartFmt.Size(num4) + ")");
	}

	private VolumeLock(string path, Action<SafeFileHandle> unused, bool readBitmap, int expectDisk = -1, long expectOffset = 0L, long expectLength = 0L)
	{
		string name = ((path.Length == 1) ? ("\\\\.\\" + path + ":") : path.TrimEnd('\\'));
		if (readBitmap && path.Length == 1)
		{
			try
			{
				DriveInfo driveInfo = new DriveInfo(path + ":");
				FsBefore = driveInfo.DriveFormat;
				UsedBefore = driveInfo.TotalSize - driveInfo.TotalFreeSpace;
			}
			catch (Exception ex)
			{
				FsBefore = "?(" + ex.GetType().Name + ")";
			}
		}
		_h = CreateFile(name, 3221225472u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
		if (_h.IsInvalid)
		{
			throw new IOException("Không mở được ổ " + path + " (mã " + Marshal.GetLastWin32Error() + ")");
		}
		if (!LockWithRetry(_h))
		{
			_h.Dispose();
			throw new IOException("Ổ " + path + " đang được chương trình khác dùng - không khóa độc quyền được. Đóng các ứng dụng đang mở ổ này rồi thử lại. Chưa thay đổi gì.");
		}
		if (expectDisk >= 0)
		{
			try
			{
				(bool? Ok, string Note) tuple = CheckExtent(_h, expectDisk, expectOffset, expectLength);
				bool? item = tuple.Ok;
				string item2 = tuple.Note;
				ExtentMatches = item;
				ExtentNote = item2;
			}
			catch (Exception ex2)
			{
				ExtentMatches = null;
				ExtentNote = "lỗi đọc extent: " + ex2.Message;
			}
			if (readBitmap && ExtentMatches != true)
			{
				readBitmap = false;
				BitmapNote = "không xác minh được volume khóa đúng là phân vùng đang dời (" + ExtentNote + ") → chép toàn bộ vùng";
			}
		}
		int i;
		if (readBitmap)
		{
			try
			{
				byte[] array = new byte[128];
				int num;
				int num2;
				if (DeviceIoControl(_h, 589924u, null, 0, array, array.Length, out var ret, IntPtr.Zero))
				{
					num = ((ret >= 48) ? 1 : 0);
					if (num != 0)
					{
						num2 = 0;
						goto IL_022b;
					}
				}
				else
				{
					num = 0;
				}
				num2 = Marshal.GetLastWin32Error();
				goto IL_022b;
				IL_022b:
				int num3 = num2;
				if (num == 0)
				{
					BitmapNote = "Windows không trả thông tin NTFS (mã " + num3 + ", hệ thống tệp trước khi khóa: " + FsBefore + ") → chép toàn bộ vùng";
				}
				else
				{
					long num4 = BitConverter.ToInt64(array, 16);
					int num5 = BitConverter.ToInt32(array, 44);
					byte[] inBuf = new byte[8];
					byte[] array2 = new byte[(int)Math.Min(2147483583L, 16 + (num4 + 7) / 8 + 4096)];
					if (DeviceIoControl(_h, 589935u, inBuf, 8, array2, array2.Length, out var ret2, IntPtr.Zero) && ret2 > 16)
					{
						long val = BitConverter.ToInt64(array2, 8);
						byte[] array3 = new byte[ret2 - 16];
						Array.Copy(array2, 16, array3, 0, array3.Length);
						Bitmap = (array3, Math.Min(val, (long)array3.Length * 8L), num5);
						long num6 = 0L;
						byte[] array4 = array3;
						for (i = 0; i < array4.Length; i++)
						{
							byte value = array4[i];
							num6 += BitOperations.PopCount(value);
						}
						BitmapNote = "bitmap NTFS: " + val + " cluster × " + num5 + " B, đang dùng " + PartFmt.Size(num6 * num5) + ((UsedBefore >= 0) ? (" (Windows báo đang dùng " + PartFmt.Size(UsedBefore) + ")") : "");
					}
					else
					{
						i = Marshal.GetLastWin32Error();
						BitmapNote = "không đọc được bitmap (mã " + i + ") → chép toàn bộ vùng";
					}
				}
			}
			catch (Exception ex3)
			{
				Bitmap = null;
				BitmapNote = "lỗi đọc bitmap: " + ex3.Message + " → chép toàn bộ vùng";
			}
		}
		else if (BitmapNote.Length == 0)
		{
			BitmapNote = "không dùng bitmap (chạy tiếp / BitLocker / không phải ổ có ký tự) → chép toàn bộ vùng";
		}
		if (_h.IsClosed || _h.IsInvalid)
		{
			throw new IOException("Mất handle khóa ổ " + path + ". Chưa thay đổi gì.");
		}
		DeviceIoControl(_h, 589856u, IntPtr.Zero, 0, IntPtr.Zero, 0, out i, IntPtr.Zero);
		if (!readBitmap || Bitmap.HasValue || path.Length != 1)
		{
			return;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			NtfsRawBitmap.Result result = NtfsRawBitmap.Read(new VolumeHandleDevice(_h));
			string text = NtfsRawBitmap.CrossCheck(result, UsedBefore);
			if (text.Length == 0)
			{
				Bitmap = (result.Bitmap, result.Clusters, result.ClusterSize);
				BitmapNote = BitmapNote + " | ĐỌC THÔ $Bitmap: " + result.Clusters + " cluster × " + result.ClusterSize + " B, đang dùng " + PartFmt.Size(result.UsedClusters * result.ClusterSize) + " (Windows báo " + PartFmt.Size(UsedBefore) + ") - ĐẠT kiểm tra chéo, " + stopwatch.ElapsedMilliseconds + " ms → chỉ chép khối có dữ liệu";
			}
			else
			{
				BitmapNote = BitmapNote + " | đọc thô $Bitmap KHÔNG ĐẠT kiểm tra chéo (" + text + ") → chép toàn bộ vùng";
			}
		}
		catch (Exception ex4)
		{
			BitmapNote = BitmapNote + " | đọc thô $Bitmap lỗi: " + ex4.Message + " → chép toàn bộ vùng";
		}
	}

	public VolumeLock(string path)
	{
		_h = CreateFile((path.Length == 1) ? ("\\\\.\\" + path + ":") : path.TrimEnd('\\'), 3221225472u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
		if (_h.IsInvalid)
		{
			throw new IOException("Không mở được ổ " + path + " (mã " + Marshal.GetLastWin32Error() + ")");
		}
		if (!LockWithRetry(_h))
		{
			_h.Dispose();
			throw new IOException("Ổ " + path + " đang được chương trình khác dùng - không khóa độc quyền được. Đóng các ứng dụng đang mở ổ này rồi thử lại. Chưa thay đổi gì.");
		}
		DeviceIoControl(_h, 589856u, IntPtr.Zero, 0, IntPtr.Zero, 0, out var _, IntPtr.Zero);
	}

	public void Dispose()
	{
		_h?.Dispose();
	}

	private static bool LockWithRetry(SafeFileHandle h)
	{
		for (int i = 0; i < 15; i++)
		{
			if (DeviceIoControl(h, 589848u, IntPtr.Zero, 0, IntPtr.Zero, 0, out var _, IntPtr.Zero))
			{
				return true;
			}
			Thread.Sleep(200);
		}
		return false;
	}
}
