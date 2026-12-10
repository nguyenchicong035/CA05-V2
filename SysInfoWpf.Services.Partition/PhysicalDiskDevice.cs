using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services.Partition;

public sealed class PhysicalDiskDevice : IBlockDevice, IDisposable, IParallelReadable
{
	private sealed class BootPlan
	{
		public BootFsKind Fs;

		public byte[] Primary;

		public byte[] Backup;

		public long BackupOff = -1L;

		public bool PrimaryDirty;

		public bool BackupDirty;

		public bool NeedsExtend;
	}

	private const uint IOCTL_DISK_GET_DRIVE_LAYOUT_EX = 458832u;

	private const uint IOCTL_DISK_SET_DRIVE_LAYOUT_EX = 507988u;

	private const uint IOCTL_DISK_UPDATE_PROPERTIES = 459072u;

	private readonly SafeFileHandle _h;

	private readonly int _sector;

	private readonly int _disk = -1;

	private unsafe byte* _buf;

	private int _cap;

	private readonly string _path;

	private readonly object _gate = new object();

	private const long ExtendSlack = 1048576L;

	public long Length { get; }

	public bool WriteThrough => true;

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sa, uint disp, uint flags, nint tmpl);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetFilePointerEx(SafeFileHandle h, long dist, out long newPos, uint method);

	[DllImport("kernel32.dll", SetLastError = true)]
	private unsafe static extern bool ReadFile(SafeFileHandle h, byte* buf, int n, out int read, nint ov);

	[DllImport("kernel32.dll", SetLastError = true)]
	private unsafe static extern bool WriteFile(SafeFileHandle h, byte* buf, int n, out int written, nint ov);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool FlushFileBuffers(SafeFileHandle h);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int ret, nint ov);

	public PhysicalDiskDevice(string devicePath, int sector, bool write)
	{
		_sector = Math.Max(512, sector);
		_path = (write ? null : devicePath);
		_h = CreateFile(devicePath, write ? 3221225472u : 2147483648u, 3u, IntPtr.Zero, 3u, (uint)(0x20000000 | (write ? int.MinValue : 0)), IntPtr.Zero);
		if (_h.IsInvalid)
		{
			throw new IOException("Không mở được " + devicePath + " (mã " + Marshal.GetLastWin32Error() + ")");
		}
		byte[] array = new byte[8];
		Length = ((DeviceIoControl(_h, 475228u, null, 0, array, 8, out var ret, IntPtr.Zero) && ret >= 8) ? BitConverter.ToInt64(array, 0) : long.MaxValue);
	}

	public PhysicalDiskDevice(int disk, long length, int sector)
	{
		_sector = Math.Max(512, sector);
		Length = length;
		_disk = disk;
		_h = CreateFile("\\\\.\\PhysicalDrive" + disk, 3221225472u, 3u, IntPtr.Zero, 3u, 2684354560u, IntPtr.Zero);
		if (_h.IsInvalid)
		{
			throw new IOException("Không mở được ổ vật lý " + disk + " để ghi (mã " + Marshal.GetLastWin32Error() + ")");
		}
	}

	public IBlockDevice CloneReadOnly()
	{
		if (_path == null)
		{
			return null;
		}
		try
		{
			return new PhysicalDiskDevice(_path, _sector, write: false);
		}
		catch (Exception)
		{
			return null;
		}
	}

	private unsafe void Ensure(int n)
	{
		if (n > _cap)
		{
			if (_buf != null)
			{
				NativeMemory.AlignedFree(_buf);
			}
			_cap = (n + 4095) / 4096 * 4096;
			_buf = (byte*)NativeMemory.AlignedAlloc((nuint)_cap, 4096u);
		}
	}

	private int Round(int n)
	{
		return (n + _sector - 1) / _sector * _sector;
	}

	public void Read(long o, byte[] b, int n)
	{
		lock (_gate)
		{
			ReadCore(o, b, n);
		}
	}

	public void Write(long o, byte[] b, int n)
	{
		lock (_gate)
		{
			WriteCore(o, b, n);
		}
	}

	private unsafe void ReadCore(long o, byte[] b, int n)
	{
		int n2 = Round(n);
		Ensure(n2);
		if (o % _sector != 0L)
		{
			throw new IOException("Vị trí đọc không căn sector");
		}
		if (!SetFilePointerEx(_h, o, out var _, 0u) || !ReadFile(_h, _buf, n2, out var read, IntPtr.Zero) || read < n)
		{
			throw new IOException("Lỗi đọc tại byte " + o + " (mã " + Marshal.GetLastWin32Error() + ")");
		}
		Marshal.Copy((nint)_buf, b, 0, n);
	}

	private unsafe void WriteCore(long o, byte[] b, int n)
	{
		if (o % _sector != 0L || n % _sector != 0)
		{
			throw new IOException("Ghi không căn sector");
		}
		Ensure(n);
		Marshal.Copy(b, 0, (nint)_buf, n);
		if (!SetFilePointerEx(_h, o, out var _, 0u) || !WriteFile(_h, _buf, n, out var written, IntPtr.Zero) || written != n)
		{
			throw new IOException("Lỗi ghi tại byte " + o + " (mã " + Marshal.GetLastWin32Error() + ")");
		}
	}

	public void Flush()
	{
		if (!FlushFileBuffers(_h))
		{
			throw new IOException("Lỗi đẩy dữ liệu xuống ổ (mã " + Marshal.GetLastWin32Error() + ")");
		}
	}

	public byte[] GetLayout()
	{
		byte[] array = new byte[65536];
		if (!DeviceIoControl(_h, 458832u, null, 0, array, array.Length, out var ret, IntPtr.Zero))
		{
			throw new IOException("Không đọc được bảng phân vùng (mã " + Marshal.GetLastWin32Error() + ")");
		}
		byte[] array2 = new byte[ret];
		Array.Copy(array, array2, ret);
		return array2;
	}

	public void CreateDisk(string style)
	{
		byte[] array = new byte[24];
		if (style == "GPT")
		{
			BitConverter.GetBytes(1).CopyTo(array, 0);
			Guid.NewGuid().ToByteArray().CopyTo(array, 4);
			BitConverter.GetBytes(128).CopyTo(array, 20);
		}
		else
		{
			BitConverter.GetBytes(0).CopyTo(array, 0);
			BitConverter.GetBytes((uint)new Random().Next(1, int.MaxValue)).CopyTo(array, 4);
		}
		if (!DeviceIoControl(_h, 507992u, array, array.Length, null, 0, out var ret, IntPtr.Zero))
		{
			throw new IOException("Không tạo được bảng phân vùng " + style + " (mã " + Marshal.GetLastWin32Error() + ")");
		}
		DeviceIoControl(_h, 459072u, null, 0, null, 0, out ret, IntPtr.Zero);
	}

	public bool GrowPartition(int partitionNumber, long bytesToGrow)
	{
		byte[] array = new byte[16];
		BitConverter.GetBytes(partitionNumber).CopyTo(array, 0);
		BitConverter.GetBytes(bytesToGrow).CopyTo(array, 8);
		if (!DeviceIoControl(_h, 508112u, array, array.Length, null, 0, out var ret, IntPtr.Zero))
		{
			return false;
		}
		DeviceIoControl(_h, 459072u, null, 0, null, 0, out ret, IntPtr.Zero);
		return true;
	}

	public void SetLayout(byte[] layout)
	{
		layout = MbrChain.PrepareForWrite(layout, (Length > 0 && Length != long.MaxValue) ? Length : 0);
		if (!DeviceIoControl(_h, 507988u, layout, layout.Length, null, 0, out var ret, IntPtr.Zero))
		{
			throw new IOException("Không ghi được bảng phân vùng (mã " + Marshal.GetLastWin32Error() + ")");
		}
		DeviceIoControl(_h, 459072u, null, 0, null, 0, out ret, IntPtr.Zero);
	}

	public GeometryUpdateResult UpdatePartitionGeometryFast(long startLba, long sectorCount, string expectedDiskId, string volumePath = null, bool callerHoldsLock = false)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		if (_disk < 0)
		{
			throw new InvalidOperationException("Cần mở ổ vật lý theo số (hàm tạo PhysicalDiskDevice(disk, length, sector)).");
		}
		DiskIdentity.Require(expectedDiskId, DiskPartitionManagerService.DiskIdFor(_disk, expectedDiskId), _disk);
		if (startLba <= 0)
		{
			throw new ArgumentOutOfRangeException("startLba", "Phân vùng không thể bắt đầu tại LBA 0.");
		}
		if (sectorCount <= 0)
		{
			throw new ArgumentOutOfRangeException("sectorCount");
		}
		long num;
		long num2;
		GeometryUpdateResult geometryUpdateResult;
		byte[] layout;
		int num3;
		int num4;
		checked
		{
			try
			{
				num = startLba * _sector;
				num2 = sectorCount * _sector;
			}
			catch (OverflowException)
			{
				throw new ArgumentOutOfRangeException("sectorCount", "Vị trí / kích thước vượt giới hạn.");
			}
			geometryUpdateResult = new GeometryUpdateResult();
			layout = GetLayout();
			num3 = -1;
			num4 = LayoutPatcher.Count(layout);
		}
		for (int i = 0; i < num4; i++)
		{
			if (LayoutPatcher.Length(layout, i) > 0 && LayoutPatcher.Start(layout, i) == num)
			{
				num3 = i;
				break;
			}
		}
		if (num3 < 0)
		{
			throw new InvalidOperationException("Không có phân vùng nào bắt đầu tại LBA " + startLba + " trong bảng phân vùng ổ " + _disk + ".");
		}
		bool flag = LayoutPatcher.Length(layout, num3) != num2;
		if (flag)
		{
			CheckLayoutBounds(layout, num3, num, num2);
		}
		BootPlan bootPlan = PlanBoot(num, startLba, num2);
		geometryUpdateResult.FileSystem = ((bootPlan.Fs == BootFsKind.Unknown) ? "" : bootPlan.Fs.ToString());
		geometryUpdateResult.NeedsFsExtend = bootPlan.NeedsExtend;
		if (!flag && !bootPlan.PrimaryDirty && !bootPlan.BackupDirty)
		{
			geometryUpdateResult.Note = "Hình học đã khớp - không ghi gì, không khóa ổ.";
			geometryUpdateResult.TotalMs = stopwatch.ElapsedMilliseconds;
			return geometryUpdateResult;
		}
		uint num5 = BitConverter.ToUInt32(layout, 48 + num3 * 144 + 24);
		string path = ((!string.IsNullOrEmpty(volumePath)) ? volumePath : ("\\\\?\\GLOBALROOT\\Device\\Harddisk" + _disk + "\\Partition" + num5));
		using (QuickVolumeLock quickVolumeLock = (callerHoldsLock ? null : QuickVolumeLock.Acquire(path)))
		{
			geometryUpdateResult.LockMs = quickVolumeLock?.AcquireMs ?? 0;
			bootPlan = PlanBoot(num, startLba, num2);
			if (bootPlan.PrimaryDirty)
			{
				WriteVerify(num, bootPlan.Primary);
				geometryUpdateResult.BootChanged = true;
			}
			if (bootPlan.BackupDirty)
			{
				WriteVerify(bootPlan.BackupOff, bootPlan.Backup);
				geometryUpdateResult.BackupBootChanged = true;
			}
			if (geometryUpdateResult.BootChanged || geometryUpdateResult.BackupBootChanged)
			{
				Flush();
			}
			if (flag)
			{
				BitConverter.GetBytes(num2).CopyTo(layout, 48 + num3 * 144 + 16);
				for (int j = 0; j < num4; j++)
				{
					layout[48 + j * 144 + 28] = 1;
				}
				SetLayout(layout);
				geometryUpdateResult.LayoutChanged = true;
			}
		}
		geometryUpdateResult.NeedsFsExtend = bootPlan.NeedsExtend;
		geometryUpdateResult.TotalMs = stopwatch.ElapsedMilliseconds;
		geometryUpdateResult.Note = ((geometryUpdateResult.BootChanged || geometryUpdateResult.BackupBootChanged) ? "đã sửa boot sector" : "boot sector đã khớp") + (geometryUpdateResult.LayoutChanged ? " + độ dài trong bảng phân vùng" : "") + (geometryUpdateResult.NeedsFsExtend ? " · hệ thống tệp NHỎ HƠN vùng → cần mở rộng FS (Resize-Partition / FSCTL_EXTEND_VOLUME)" : "");
		return geometryUpdateResult;
	}

	private BootPlan PlanBoot(long start, long startLba, long len)
	{
		BootPlan bootPlan = new BootPlan();
		byte[] array = new byte[_sector];
		Read(start, array, _sector);
		bootPlan.Fs = BootGeometry.Detect(array);
		if (bootPlan.Fs == BootFsKind.Unknown || bootPlan.Fs == BootFsKind.ExFat)
		{
			return bootPlan;
		}
		startLba = start / BootGeometry.BytesPerSector(array);
		long num = BootGeometry.FsBytes(array, bootPlan.Fs);
		if (num <= 0)
		{
			throw new InvalidDataException("Tổng sector trong boot sector " + bootPlan.Fs.ToString() + " không hợp lệ.");
		}
		if (num > len)
		{
			throw new InvalidOperationException("Hệ thống tệp " + bootPlan.Fs.ToString() + " (" + num + " B) lớn hơn vùng mới (" + len + " B) - cắt sẽ mất dữ liệu. Thu nhỏ FS trước. Chưa thay đổi gì.");
		}
		bootPlan.NeedsExtend = len - num > 1048576;
		bootPlan.Primary = array;
		bootPlan.PrimaryDirty = BootGeometry.SetHidden(array, startLba);
		long num2 = BootGeometry.BackupOffset(array, bootPlan.Fs);
		if (num2 > 0 && num2 + _sector <= len && (start + num2) % _sector == 0L)
		{
			byte[] array2 = new byte[_sector];
			try
			{
				Read(start + num2, array2, _sector);
			}
			catch (IOException)
			{
				return bootPlan;
			}
			if (BootGeometry.Detect(array2) == bootPlan.Fs)
			{
				bootPlan.Backup = array2;
				bootPlan.BackupOff = start + num2;
				bootPlan.BackupDirty = BootGeometry.SetHidden(array2, startLba);
			}
		}
		return bootPlan;
	}

	private void CheckLayoutBounds(byte[] lay, int k, long start, long len)
	{
		long num = Length - ((BitConverter.ToInt32(lay, 0) == 1) ? (33L * (long)_sector) : 0);
		if (start + len > num)
		{
			throw new InvalidOperationException("Vùng mới vượt quá vùng dùng được của ổ " + _disk + ". Chưa thay đổi gì.");
		}
		int num2 = LayoutPatcher.Count(lay);
		for (int i = 0; i < num2; i++)
		{
			if (i != k && LayoutPatcher.Length(lay, i) > 0)
			{
				long num3 = LayoutPatcher.Start(lay, i);
				long num4 = num3 + LayoutPatcher.Length(lay, i);
				if (start < num4 && num3 < start + len)
				{
					throw new InvalidOperationException("Vùng mới chồng lên phân vùng khác (bắt đầu tại " + num3 + "). Chưa thay đổi gì.");
				}
			}
		}
	}

	private void WriteVerify(long off, byte[] sec)
	{
		Write(off, sec, _sector);
		byte[] array = new byte[_sector];
		Read(off, array, _sector);
		if (!((ReadOnlySpan<byte>)array.AsSpan(0, _sector)).SequenceEqual((ReadOnlySpan<byte>)sec.AsSpan(0, _sector)))
		{
			throw new IOException("Đọc lại sector tại byte " + off + " không khớp sau khi ghi.");
		}
	}

	public unsafe void Dispose()
	{
		_h?.Dispose();
		if (_buf != null)
		{
			NativeMemory.AlignedFree(_buf);
			_buf = null;
		}
	}
}
