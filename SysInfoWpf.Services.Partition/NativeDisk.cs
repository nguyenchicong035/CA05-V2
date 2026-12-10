using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services.Partition;

public static class NativeDisk
{
	[return: MarshalAs(UnmanagedType.U1)]
	private delegate bool FmifsCallback(int command, int subAction, nint actionInfo);

	public sealed class ShrinkAnalysis
	{
		public long InstantMin;

		public long HardMin = -1L;

		public long SoftMin = -1L;

		public string HardBlocker = "";

		public string SoftBlocker = "";

		public long UsedBytes;

		public long VolumeBytes;

		public long Ms;
	}

	private const uint IOCTL_DISK_GET_DRIVE_GEOMETRY_EX = 458912u;

	private const uint IOCTL_DISK_GET_DRIVE_LAYOUT_EX = 458832u;

	private const uint IOCTL_DISK_SET_DRIVE_LAYOUT_EX = 507988u;

	private const uint IOCTL_DISK_GROW_PARTITION = 508112u;

	private const uint IOCTL_DISK_UPDATE_PROPERTIES = 459072u;

	private const uint FSCTL_GET_VOLUME_BITMAP = 589935u;

	private const uint FSCTL_GET_RETRIEVAL_POINTERS = 589939u;

	private const uint FSCTL_MOVE_FILE = 589940u;

	private const uint FSCTL_EXTEND_VOLUME = 590064u;

	private const uint FSCTL_SHRINK_VOLUME = 590256u;

	private const uint FSCTL_LOOKUP_STREAM_FROM_CLUSTER = 590332u;

	private const uint FSCTL_GET_NTFS_VOLUME_DATA = 589924u;

	private const int ERROR_MORE_DATA = 234;

	[ThreadStatic]
	public static bool LastFormatInUse;

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sa, uint disp, uint flags, nint tmpl);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int ret, nint ov);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool SetVolumeLabelW(string lpRootPathName, string lpVolumeName);

	private static SafeFileHandle Open(string path, bool write)
	{
		return CreateFile(path, write ? 3221225472u : 2147483648u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
	}

	private static SafeFileHandle OpenQuery(string path)
	{
		return CreateFile(path, 0u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
	}

	public static bool PagefileOn(char letter)
	{
		if (OperatingSystem.IsWindows())
		{
			try
			{
				using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management");
				string[] array = (registryKey?.GetValue("ExistingPageFiles") as string[]) ?? new string[0];
				for (int i = 0; i < array.Length; i++)
				{
					string text = array[i].Replace("\\??\\", "").Trim();
					if (text.Length > 1 && char.ToUpperInvariant(text[0]) == char.ToUpperInvariant(letter) && text[1] == ':')
					{
						return true;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("NativeDisk.Catch", ex);
			}
		}
		try
		{
			return File.Exists(letter + ":\\pagefile.sys") || File.Exists(letter + ":\\swapfile.sys");
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static (long Size, int Sector)? Geometry(int disk)
	{
		using SafeFileHandle safeFileHandle = OpenQuery("\\\\.\\PhysicalDrive" + disk);
		if (safeFileHandle.IsInvalid)
		{
			return null;
		}
		byte[] array = new byte[256];
		if (!DeviceIoControl(safeFileHandle, 458912u, null, 0, array, array.Length, out var ret, IntPtr.Zero) || ret < 32)
		{
			return null;
		}
		int num = BitConverter.ToInt32(array, 20);
		long num2 = BitConverter.ToInt64(array, 24);
		return (num2 > 0 && num >= 512) ? new (long, int)?((num2, num)) : (((long, int)?)null);
	}

	public static byte[] Layout(int disk)
	{
		using SafeFileHandle safeFileHandle = OpenQuery("\\\\.\\PhysicalDrive" + disk);
		if (safeFileHandle.IsInvalid)
		{
			return null;
		}
		byte[] array = new byte[65536];
		if (!DeviceIoControl(safeFileHandle, 458832u, null, 0, array, array.Length, out var ret, IntPtr.Zero) || ret < 48)
		{
			return null;
		}
		byte[] array2 = new byte[ret];
		Array.Copy(array, array2, ret);
		return array2;
	}

	public static (long Offset, long Size)? Partition(int disk, int part)
	{
		byte[] array = Layout(disk);
		if (array == null)
		{
			return null;
		}
		for (int i = 0; i < LayoutPatcher.Count(array); i++)
		{
			if (LayoutPatcher.Length(array, i) > 0 && BitConverter.ToInt32(array, 48 + i * 144 + 24) == part)
			{
				return (LayoutPatcher.Start(array, i), LayoutPatcher.Length(array, i));
			}
		}
		return null;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool SetVolumeMountPointW(string mountPoint, string volumeName);

	[DllImport("fmifs.dll", CharSet = CharSet.Unicode)]
	private static extern void FormatEx(string driveRoot, int mediaFlag, string format, string label, bool quickFormat, int clusterSize, FmifsCallback callback);

	public static long LogicalEbrShift(int disk, long offset, long length, string fs, int mbrKind = 0)
	{
		try
		{
			(long, int)? tuple = Geometry(disk);
			byte[] array = Layout(disk);
			if (!tuple.HasValue || array == null || BitConverter.ToInt32(array, 0) != 0 || length <= 2097152)
			{
				return 0L;
			}
			if (LayoutPatcher.AddPartition(array, offset, length, tuple.Value.Item2, fs, out var why, exact: false, tuple.Value.Item1, mbrKind) != null)
			{
				return 0L;
			}
			if (why.IndexOf("EBR", StringComparison.Ordinal) < 0)
			{
				return 0L;
			}
			string why2;
			return (LayoutPatcher.AddPartition(array, offset + 1048576, length - 1048576, tuple.Value.Item2, fs, out why2, exact: false, tuple.Value.Item1, mbrKind) != null) ? 1048576 : 0;
		}
		catch (Exception ex)
		{
			Diag.Silent("NativeDisk.LogicalEbrShift", ex);
			return 0L;
		}
	}

	public static int CreatePartition(int disk, long offset, long length, string fs, out string why, bool exact = false, int mbrKind = 0)
	{
		why = "";
		(long, int)? tuple = Geometry(disk);
		byte[] array = Layout(disk);
		if (!tuple.HasValue || array == null)
		{
			why = "không đọc được ổ";
			return 0;
		}
		byte[] array2 = LayoutPatcher.AddPartition(array, offset, length, tuple.Value.Item2, fs, out why, exact, tuple.Value.Item1, mbrKind);
		if (array2 == null)
		{
			return 0;
		}
		bool flag = MbrChain.HasChain(array2);
		List<(long, long, int)> list = new List<(long, long, int)>();
		for (int i = 0; i < LayoutPatcher.Count(array); i++)
		{
			int num = BitConverter.ToInt32(array, 48 + i * 144 + 24);
			if (LayoutPatcher.Length(array, i) > 0 && (!flag || num > 0))
			{
				list.Add((LayoutPatcher.Start(array, i), LayoutPatcher.Length(array, i), flag ? (-1) : num));
			}
		}
		int result;
		using (SafeFileHandle safeFileHandle = Open("\\\\.\\PhysicalDrive" + disk, write: true))
		{
			int ret;
			if (safeFileHandle.IsInvalid)
			{
				result = Marshal.GetLastWin32Error();
				why = "không mở được ổ để ghi (mã " + result + ")";
				result = 0;
			}
			else if (!DeviceIoControl(safeFileHandle, 507988u, array2, array2.Length, null, 0, out ret, IntPtr.Zero))
			{
				why = "SET_DRIVE_LAYOUT_EX mã " + Marshal.GetLastWin32Error();
				result = 0;
			}
			else
			{
				DeviceIoControl(safeFileHandle, 459072u, null, 0, null, 0, out ret, IntPtr.Zero);
				byte[] array3 = Layout(disk);
				bool flag2 = array3 != null;
				int num2 = 0;
				if (flag2)
				{
					foreach (var item4 in list)
					{
						long item = item4.Item1;
						long item2 = item4.Item2;
						int item3 = item4.Item3;
						bool flag3 = false;
						for (int j = 0; j < LayoutPatcher.Count(array3); j++)
						{
							if (LayoutPatcher.Start(array3, j) == item && LayoutPatcher.Length(array3, j) == item2 && (item3 < 0 || BitConverter.ToInt32(array3, 48 + j * 144 + 24) == item3))
							{
								flag3 = true;
								break;
							}
						}
						if (!flag3)
						{
							flag2 = false;
							break;
						}
					}
					for (int k = 0; (k < LayoutPatcher.Count(array3)) & flag2; k++)
					{
						if (LayoutPatcher.Start(array3, k) == offset && LayoutPatcher.Length(array3, k) == length)
						{
							num2 = BitConverter.ToInt32(array3, 48 + k * 144 + 24);
						}
					}
				}
				if (!flag2 || num2 <= 0)
				{
					byte[] array4 = (byte[])array.Clone();
					for (int l = 0; l < LayoutPatcher.Count(array4); l++)
					{
						array4[48 + l * 144 + 28] = 1;
					}
					DeviceIoControl(safeFileHandle, 507988u, array4, array4.Length, null, 0, out ret, IntPtr.Zero);
					DeviceIoControl(safeFileHandle, 459072u, null, 0, null, 0, out ret, IntPtr.Zero);
					throw new InvalidOperationException("Bảng phân vùng sau khi tạo không như mong đợi - đã ghi lại bảng gốc. Chưa có thay đổi.");
				}
				result = num2;
			}
		}
		return result;
	}

	public static bool DeletePartition(int disk, int part, out string why)
	{
		why = "";
		byte[] array = Layout(disk);
		if (array == null)
		{
			why = "không đọc được bảng phân vùng";
			return false;
		}
		byte[] array2 = LayoutPatcher.RemovePartition(array, part, out var removedOffset, out var removedLength, out why);
		if (array2 == null)
		{
			return false;
		}
		List<(long, long)> list = new List<(long, long)>();
		for (int i = 0; i < LayoutPatcher.Count(array); i++)
		{
			long item = LayoutPatcher.Start(array, i);
			long num = LayoutPatcher.Length(array, i);
			int num2 = BitConverter.ToInt32(array, 48 + i * 144 + 24);
			if (num > 0 && num2 > 0 && num2 != part)
			{
				list.Add((item, num));
			}
		}
		using SafeFileHandle safeFileHandle = Open("\\\\.\\PhysicalDrive" + disk, write: true);
		if (safeFileHandle.IsInvalid)
		{
			why = "không mở được ổ để ghi (mã " + Marshal.GetLastWin32Error() + ")";
			return false;
		}
		if (!DeviceIoControl(safeFileHandle, 507988u, array2, array2.Length, null, 0, out var ret, IntPtr.Zero))
		{
			why = "SET_DRIVE_LAYOUT_EX mã " + Marshal.GetLastWin32Error();
			return false;
		}
		DeviceIoControl(safeFileHandle, 459072u, null, 0, null, 0, out ret, IntPtr.Zero);
		byte[] array3 = Layout(disk);
		bool flag = array3 != null;
		if (flag)
		{
			for (int j = 0; j < LayoutPatcher.Count(array3); j++)
			{
				if (LayoutPatcher.Length(array3, j) > 0 && LayoutPatcher.Start(array3, j) == removedOffset && LayoutPatcher.Length(array3, j) == removedLength)
				{
					flag = false;
					break;
				}
			}
			foreach (var item4 in list)
			{
				long item2 = item4.Item1;
				long item3 = item4.Item2;
				bool flag2 = false;
				for (int k = 0; k < LayoutPatcher.Count(array3); k++)
				{
					if (LayoutPatcher.Start(array3, k) == item2 && LayoutPatcher.Length(array3, k) == item3)
					{
						flag2 = true;
						break;
					}
				}
				if (!flag2)
				{
					flag = false;
					break;
				}
			}
		}
		if (!flag)
		{
			byte[] array4 = (byte[])array.Clone();
			for (int l = 0; l < LayoutPatcher.Count(array4); l++)
			{
				array4[48 + l * 144 + 28] = 1;
			}
			DeviceIoControl(safeFileHandle, 507988u, array4, array4.Length, null, 0, out ret, IntPtr.Zero);
			DeviceIoControl(safeFileHandle, 459072u, null, 0, null, 0, out ret, IntPtr.Zero);
			why = "bảng sau khi xóa không khớp đối chiếu";
			return false;
		}
		return true;
	}

	public static bool TryReadMbrType(int disk, int part, out bool mbr, out int type)
	{
		mbr = false;
		type = 0;
		try
		{
			byte[] array = Layout(disk);
			if (array == null || array.Length < 48)
			{
				return false;
			}
			mbr = BitConverter.ToInt32(array, 0) == 0;
			if (!mbr)
			{
				return true;
			}
			int num = BitConverter.ToInt32(array, 4);
			for (int i = 0; i < num; i++)
			{
				int num2 = 48 + i * 144;
				if (num2 + 144 <= array.Length)
				{
					if (BitConverter.ToInt32(array, num2 + 24) == part && BitConverter.ToInt64(array, num2 + 16) > 0)
					{
						type = array[num2 + 32];
						return true;
					}
					continue;
				}
				break;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NativeDisk.TryReadMbrType", ex);
		}
		return false;
	}

	public static bool TrySetHidden(int disk, int part, bool hide, int newMbrType)
	{
		try
		{
			byte[] array = Layout(disk);
			if (array == null)
			{
				return false;
			}
			byte[] array2 = LayoutPatcher.SetHidden(array, part, hide, newMbrType, out var _);
			if (array2 == null)
			{
				return false;
			}
			using SafeFileHandle safeFileHandle = Open("\\\\.\\PhysicalDrive" + disk, write: true);
			if (safeFileHandle.IsInvalid)
			{
				return false;
			}
			if (!DeviceIoControl(safeFileHandle, 507988u, array2, array2.Length, null, 0, out var ret, IntPtr.Zero))
			{
				return false;
			}
			DeviceIoControl(safeFileHandle, 459072u, null, 0, null, 0, out ret, IntPtr.Zero);
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static bool TrySetActive(int disk, int part, bool active)
	{
		try
		{
			byte[] array = Layout(disk);
			if (array == null)
			{
				return false;
			}
			byte[] array2 = LayoutPatcher.SetActive(array, part, active, out var _);
			if (array2 == null)
			{
				return false;
			}
			using SafeFileHandle safeFileHandle = Open("\\\\.\\PhysicalDrive" + disk, write: true);
			if (safeFileHandle.IsInvalid)
			{
				return false;
			}
			if (!DeviceIoControl(safeFileHandle, 507988u, array2, array2.Length, null, 0, out var ret, IntPtr.Zero))
			{
				return false;
			}
			DeviceIoControl(safeFileHandle, 459072u, null, 0, null, 0, out ret, IntPtr.Zero);
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static string WaitVolume(int disk, long offset, int timeoutMs = 10000)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		while (stopwatch.ElapsedMilliseconds < timeoutMs)
		{
			string text = NativeLayout.VolumeAt(disk, offset);
			if (text != null)
			{
				return text;
			}
			Thread.Sleep(60);
		}
		return null;
	}

	public static string QuickFormat(string volumeRoot, string fs, string label, int cluster)
	{
		bool done = false;
		bool ok = false;
		int problem = -1;
		LastFormatInUse = false;
		FmifsCallback fmifsCallback = (int cmd, int sub, nint info) =>
		{
			switch (cmd)
			{
			case 11:
				done = true;
				ok = info != IntPtr.Zero && Marshal.ReadByte(info) != 0;
				break;
			case 6:
			case 7:
			case 8:
			case 16:
			case 17:
				problem = cmd;
				break;
			}
			return true;
		};
		try
		{
			FormatEx(volumeRoot.EndsWith("\\") ? volumeRoot : (volumeRoot + "\\"), 12, (fs == "exFAT") ? "EXFAT" : fs, label ?? "", quickFormat: true, cluster, fmifsCallback);
			GC.KeepAlive(fmifsCallback);
		}
		catch (Exception ex)
		{
			return "FormatEx lỗi: " + ex.Message;
		}
		if (!done)
		{
			return "FormatEx không báo hoàn tất";
		}
		LastFormatInUse = !ok && problem == 8;
		if (!ok)
		{
			string text = ((problem == 8) ? " (ổ đang được dùng)" : ((problem == 6) ? " (thiếu quyền)" : ((problem == 7) ? (" (không hỗ trợ " + fs + ")") : ((problem >= 16) ? " (cỡ cluster không hợp lệ)" : ""))));
			return "FormatEx báo không thành công" + text;
		}
		return "";
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool DeleteVolumeMountPointW(string mountPoint);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool GetVolumePathNamesForVolumeNameW(string vol, char[] buf, int len, out int ret);

	public static bool OnlineVolume(string volumePath)
	{
		if (string.IsNullOrEmpty(volumePath))
		{
			return false;
		}
		using SafeFileHandle safeFileHandle = Open(volumePath.TrimEnd('\\'), write: true);
		if (safeFileHandle.IsInvalid)
		{
			return false;
		}
		int ret;
		return DeviceIoControl(safeFileHandle, 5685256u, null, 0, null, 0, out ret, IntPtr.Zero);
	}

	public static List<char> LettersOf(string volumePath)
	{
		if (string.IsNullOrEmpty(volumePath))
		{
			return null;
		}
		string vol = (volumePath.EndsWith("\\") ? volumePath : (volumePath + "\\"));
		char[] array = new char[1024];
		if (!GetVolumePathNamesForVolumeNameW(vol, array, array.Length, out var _))
		{
			return null;
		}
		List<char> list = new List<char>();
		string[] array2 = new string(array).Split('\0');
		foreach (string text in array2)
		{
			if (text.Length == 3 && text[1] == ':')
			{
				list.Add(char.ToUpperInvariant(text[0]));
			}
		}
		return list;
	}

	public static int UnmountLetters(string volumePath)
	{
		if (string.IsNullOrEmpty(volumePath))
		{
			return 0;
		}
		string vol = (volumePath.EndsWith("\\") ? volumePath : (volumePath + "\\"));
		char[] array = new char[1024];
		int num = 0;
		if (!GetVolumePathNamesForVolumeNameW(vol, array, array.Length, out var _))
		{
			return 0;
		}
		string[] array2 = new string(array).Split('\0');
		foreach (string text in array2)
		{
			if (text.Length == 3 && text[1] == ':' && DeleteVolumeMountPointW(text))
			{
				num++;
			}
		}
		return num;
	}

	public static bool UnmountLetter(char letter)
	{
		if (letter == '\0')
		{
			return false;
		}
		return DeleteVolumeMountPointW(char.ToUpperInvariant(letter) + ":\\");
	}

	public static bool MountLetter(string volumePath, char letter)
	{
		if (letter == '\0' || string.IsNullOrEmpty(volumePath))
		{
			return false;
		}
		string volumeName = (volumePath.EndsWith("\\") ? volumePath : (volumePath + "\\"));
		return SetVolumeMountPointW(char.ToUpperInvariant(letter) + ":\\", volumeName);
	}

	public static bool TrySetLabel(char letter, string label)
	{
		if (letter == '\0')
		{
			return false;
		}
		return SetVolumeLabelW(char.ToUpperInvariant(letter) + ":\\", label ?? "");
	}

	public static bool TryExtend(int disk, int part, char letter, long newSize, Action<string> log)
	{
		try
		{
			if (letter == '\0')
			{
				return false;
			}
			(long, long)? tuple = Partition(disk, part);
			if (!tuple.HasValue || newSize <= tuple.Value.Item2)
			{
				return false;
			}
			int ret;
			using (SafeFileHandle safeFileHandle = Open("\\\\.\\" + letter + ":", write: false))
			{
				if (safeFileHandle.IsInvalid)
				{
					ret = Marshal.GetLastWin32Error();
					log("  ⓘ Mở rộng IOCTL: không mở được volume (mã " + ret + ") → Resize-Partition");
					return false;
				}
				byte[] array = new byte[128];
				if (!DeviceIoControl(safeFileHandle, 589924u, null, 0, array, array.Length, out var ret2, IntPtr.Zero) || ret2 < 48)
				{
					return false;
				}
			}
			Stopwatch stopwatch = Stopwatch.StartNew();
			using (SafeFileHandle safeFileHandle2 = Open("\\\\.\\PhysicalDrive" + disk, write: true))
			{
				if (safeFileHandle2.IsInvalid)
				{
					return false;
				}
				byte[] array2 = Layout(disk);
				int num = ((array2 == null) ? (-1) : LayoutPatcher.FindByNumber(array2, part));
				if (num >= 4 && MbrChain.IsLogical(array2, num))
				{
					(long Start, long Length) tuple2 = MbrChain.Container(array2);
					long item = tuple2.Start;
					long item2 = tuple2.Length;
					long num2 = tuple.Value.Item1 + newSize;
					if (num2 > item + item2)
					{
						byte[] array3 = (byte[])array2.Clone();
						int num3 = MbrChain.ContainerIndex(array3);
						BitConverter.GetBytes(num2 - item).CopyTo(array3, 48 + num3 * 144 + 16);
						byte[] array4 = MbrChain.PrepareForWrite(array3, Geometry(disk)?.Size ?? 0);
						var (num4, num5) = MbrChain.Container(array4);
						if (num4 + num5 < num2)
						{
							log("  ⓘ Không nới được vùng mở rộng tới cuối phân vùng mới (vướng phân vùng chính / cuối ổ)");
							return false;
						}
						if (!DeviceIoControl(safeFileHandle2, 507988u, array4, array4.Length, null, 0, out ret, IntPtr.Zero))
						{
							ret = Marshal.GetLastWin32Error();
							log("  ⓘ Nới vùng mở rộng: SET_DRIVE_LAYOUT_EX mã " + ret);
							return false;
						}
						DeviceIoControl(safeFileHandle2, 459072u, null, 0, null, 0, out ret, IntPtr.Zero);
						log("  ✓ Đã nới vùng mở rộng (logical) tới " + (num4 + num5) / 1048576 + " MB");
					}
				}
				else if (num >= 0 && num < 4 && array2 != null && MbrChain.ContainerIndex(array2) >= 0)
				{
					(long Start, long Length) tuple4 = MbrChain.Container(array2);
					long item3 = tuple4.Start;
					long item4 = tuple4.Length;
					long num6 = tuple.Value.Item1 + newSize;
					if (item3 >= tuple.Value.Item1 + tuple.Value.Item2 && num6 > item3)
					{
						long num7 = long.MaxValue;
						for (int i = 4; i < LayoutPatcher.Count(array2); i++)
						{
							if (MbrChain.IsLogical(array2, i))
							{
								num7 = Math.Min(num7, BitConverter.ToInt64(array2, 48 + i * 144 + 8));
							}
						}
						int num8 = Geometry(disk)?.Sector ?? 512;
						long num9;
						if (num7 == long.MaxValue)
						{
							num9 = -1L;
						}
						else
						{
							num9 = ((num7 - 1048576 >= num6) ? (num7 - 1048576) : ((num6 + num8 - 1) / num8 * num8));
						}
						if (num9 < num6 || num9 >= num7)
						{
							log("  ⓘ Không lùi được đầu vùng mở rộng (logical đầu tiên quá sát) → phân vùng chính không nới vào được");
							return false;
						}
						byte[] array5 = (byte[])array2.Clone();
						int num10 = MbrChain.ContainerIndex(array5);
						int num11 = 48 + num10 * 144;
						BitConverter.GetBytes(num9).CopyTo(array5, num11 + 8);
						BitConverter.GetBytes(item3 + item4 - num9).CopyTo(array5, num11 + 16);
						byte[] array6 = MbrChain.PrepareForWrite(array5, Geometry(disk)?.Size ?? 0);
						long item5 = MbrChain.Container(array6).Start;
						if (item5 < num6)
						{
							log("  ⓘ Vùng mở rộng vẫn chồng phần cần nới → không nới được");
							return false;
						}
						if (!DeviceIoControl(safeFileHandle2, 507988u, array6, array6.Length, null, 0, out ret, IntPtr.Zero))
						{
							ret = Marshal.GetLastWin32Error();
							log("  ⓘ Lùi đầu vùng mở rộng: SET_DRIVE_LAYOUT_EX mã " + ret);
							return false;
						}
						DeviceIoControl(safeFileHandle2, 459072u, null, 0, null, 0, out ret, IntPtr.Zero);
						log("  ✓ Đã lùi đầu vùng mở rộng tới " + item5 / 1048576 + " MB để phân vùng chính nới vào");
					}
				}
				byte[] array7 = new byte[16];
				BitConverter.GetBytes(part).CopyTo(array7, 0);
				BitConverter.GetBytes(newSize - tuple.Value.Item2).CopyTo(array7, 8);
				if (!DeviceIoControl(safeFileHandle2, 508112u, array7, array7.Length, null, 0, out ret, IntPtr.Zero))
				{
					ret = Marshal.GetLastWin32Error();
					log("  ⓘ GROW_PARTITION mã " + ret + " → dùng Resize-Partition");
					return false;
				}
				DeviceIoControl(safeFileHandle2, 459072u, null, 0, null, 0, out ret, IntPtr.Zero);
			}
			(long, long)? tuple5 = Partition(disk, part);
			if (!tuple5.HasValue || tuple5.Value.Item2 != newSize || tuple5.Value.Item1 != tuple.Value.Item1)
			{
				log("  ⚠ Bảng sau GROW_PARTITION không như mong đợi → Resize-Partition hoàn tất");
				return false;
			}
			int num12 = Geometry(disk)?.Sector ?? 512;
			using (SafeFileHandle safeFileHandle3 = Open("\\\\.\\" + letter + ":", write: true))
			{
				if (safeFileHandle3.IsInvalid)
				{
					return false;
				}
				byte[] bytes = BitConverter.GetBytes(newSize / num12);
				if (!DeviceIoControl(safeFileHandle3, 590064u, bytes, 8, null, 0, out ret, IntPtr.Zero))
				{
					log("  ⓘ FSCTL_EXTEND_VOLUME mã " + Marshal.GetLastWin32Error() + " → Resize-Partition mở rộng hệ thống tệp");
					return false;
				}
			}
			if (new DriveInfo(letter + ":").TotalSize < newSize - 67108864)
			{
				log("  ⚠ Hệ thống tệp chưa lớn như phân vùng → Resize-Partition hoàn tất");
				return false;
			}
			log("  ⏱ Mở rộng bằng IOCTL (GROW_PARTITION + FSCTL_EXTEND_VOLUME): " + stopwatch.ElapsedMilliseconds + " ms");
			return true;
		}
		catch (Exception ex)
		{
			log("  ⓘ Mở rộng IOCTL lỗi (" + ex.Message + ") → Resize-Partition");
			return false;
		}
	}

	public static bool TryShrink(int disk, int part, char letter, long newSize, Action<string> log)
	{
		if (letter == '\0')
		{
			return false;
		}
		(long, long)? tuple = Partition(disk, part);
		if (!tuple.HasValue || newSize >= tuple.Value.Item2 || newSize < 16777216)
		{
			return false;
		}
		int num = Geometry(disk)?.Sector ?? 512;
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			int ret2;
			using (SafeFileHandle safeFileHandle = Open("\\\\.\\" + letter + ":", write: true))
			{
				if (safeFileHandle.IsInvalid)
				{
					return false;
				}
				byte[] array = new byte[128];
				if (!DeviceIoControl(safeFileHandle, 589924u, null, 0, array, array.Length, out var ret, IntPtr.Zero) || ret < 48)
				{
					return false;
				}
				byte[] array2 = new byte[24];
				BitConverter.GetBytes(1).CopyTo(array2, 0);
				BitConverter.GetBytes((ulong)(newSize / num)).CopyTo(array2, 16);
				if (!DeviceIoControl(safeFileHandle, 590256u, array2, array2.Length, null, 0, out ret2, IntPtr.Zero))
				{
					return false;
				}
				byte[] array3 = new byte[24];
				BitConverter.GetBytes(2).CopyTo(array3, 0);
				if (!DeviceIoControl(safeFileHandle, 590256u, array3, array3.Length, null, 0, out ret2, IntPtr.Zero))
				{
					byte[] array4 = new byte[24];
					BitConverter.GetBytes(3).CopyTo(array4, 0);
					DeviceIoControl(safeFileHandle, 590256u, array4, array4.Length, null, 0, out ret2, IntPtr.Zero);
					return false;
				}
			}
			using (SafeFileHandle safeFileHandle2 = Open("\\\\.\\PhysicalDrive" + disk, write: true))
			{
				if (safeFileHandle2.IsInvalid)
				{
					return false;
				}
				byte[] array5 = new byte[16];
				BitConverter.GetBytes(part).CopyTo(array5, 0);
				BitConverter.GetBytes(newSize - tuple.Value.Item2).CopyTo(array5, 8);
				if (!DeviceIoControl(safeFileHandle2, 508112u, array5, array5.Length, null, 0, out ret2, IntPtr.Zero))
				{
					return false;
				}
				DeviceIoControl(safeFileHandle2, 459072u, null, 0, null, 0, out ret2, IntPtr.Zero);
			}
			(long, long)? tuple2 = Partition(disk, part);
			if (!tuple2.HasValue || Math.Abs(tuple2.Value.Item2 - newSize) > 1048576)
			{
				return false;
			}
			log?.Invoke("  ⏱ Thu nhỏ trực tiếp bằng IOCTL (FSCTL_SHRINK_VOLUME + GROW_PARTITION): " + stopwatch.ElapsedMilliseconds + " ms");
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static (byte[] Bits, long Clusters, int ClusterSize)? VolumeBitmap(SafeFileHandle vh)
	{
		byte[] array = new byte[128];
		if (!DeviceIoControl(vh, 589924u, null, 0, array, array.Length, out var ret, IntPtr.Zero) || ret < 48)
		{
			return null;
		}
		long num = BitConverter.ToInt64(array, 16);
		int item = BitConverter.ToInt32(array, 44);
		byte[] array2 = new byte[16 + (int)((num + 7) / 8) + 4096];
		if (!DeviceIoControl(vh, 589935u, new byte[8], 8, array2, array2.Length, out var ret2, IntPtr.Zero) || ret2 <= 16)
		{
			return null;
		}
		long item2 = Math.Min(BitConverter.ToInt64(array2, 8), (long)(ret2 - 16) * 8L);
		byte[] array3 = new byte[ret2 - 16];
		Array.Copy(array2, 16, array3, 0, array3.Length);
		return (array3, item2, item);
	}

	private static bool Used(byte[] b, long c)
	{
		return (b[c >> 3] & (1 << (int)(c & 7))) != 0;
	}

	private static void Set(byte[] b, long c, bool v)
	{
		if (v)
		{
			b[c >> 3] |= (byte)(1 << (int)(c & 7));
		}
		else
		{
			b[c >> 3] &= (byte)(~(1 << (int)(c & 7)));
		}
	}

	public static bool PlaceFileAt(char letter, string relPath, double fraction)
	{
		using SafeFileHandle safeFileHandle = Open("\\\\.\\" + letter + ":", write: true);
		if (safeFileHandle.IsInvalid)
		{
			return false;
		}
		(byte[], long, int)? tuple = VolumeBitmap(safeFileHandle);
		if (!tuple.HasValue)
		{
			return false;
		}
		byte[] item = tuple.Value.Item1;
		long item2 = tuple.Value.Item2;
		using SafeFileHandle safeFileHandle2 = CreateFile("\\\\?\\" + letter + ":\\" + relPath.TrimStart('\\'), 1048704u, 7u, IntPtr.Zero, 3u, 33554432u, IntPtr.Zero);
		if (safeFileHandle2.IsInvalid)
		{
			return false;
		}
		List<(long, long, long)> list = (from x in Extents(safeFileHandle2)
			where x.Lcn >= 0
			select x).ToList();
		long num = list.Sum(((long Vcn, long Lcn, long Len) x) => x.Len);
		if (num <= 0)
		{
			return false;
		}
		long num2 = Math.Max(0L, Math.Min(item2 - num - 1, (long)((double)item2 * fraction)));
		long num3 = -1L;
		for (; num2 + num < item2; num2++)
		{
			if (!Used(item, num2))
			{
				long num4;
				for (num4 = num2; num4 < item2 && num4 - num2 < num && !Used(item, num4); num4++)
				{
				}
				if (num4 - num2 >= num)
				{
					num3 = num2;
					break;
				}
				num2 = num4;
			}
		}
		if (num3 < 0)
		{
			return false;
		}
		long num5 = num3;
		foreach (var (vcn, _, num6) in list)
		{
			if (!MoveFile(safeFileHandle, safeFileHandle2, vcn, num5, (int)num6))
			{
				return false;
			}
			num5 += num6;
		}
		return true;
	}

	private static bool IsSoftBlocker(string name)
	{
		if (name.IndexOf("hiberfil.sys", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return name.IndexOf("System Volume Information", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	private static long SizeFor(long clusters, int cs)
	{
		return PartFmt.AlignUp(clusters * cs + 1048576);
	}

	public static ShrinkAnalysis AnalyzeShrink(char letter, int budgetMs = 1500)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			using SafeFileHandle safeFileHandle = Open("\\\\.\\" + letter + ":", write: false);
			if (safeFileHandle.IsInvalid)
			{
				return null;
			}
			(byte[], long, int)? tuple = VolumeBitmap(safeFileHandle);
			if (!tuple.HasValue)
			{
				return null;
			}
			byte[] item = tuple.Value.Item1;
			long item2 = tuple.Value.Item2;
			int item3 = tuple.Value.Item3;
			long num = 0L;
			long num2 = -1L;
			for (long num3 = 0L; num3 < item2; num3++)
			{
				if (Used(item, num3))
				{
					num++;
					num2 = num3;
				}
			}
			ShrinkAnalysis shrinkAnalysis = new ShrinkAnalysis
			{
				UsedBytes = num * item3,
				VolumeBytes = item2 * item3,
				InstantMin = SizeFor(num2 + 1, item3)
			};
			bool flag = false;
			long num4 = num2;
			while (num4 >= 0)
			{
				if (stopwatch.ElapsedMilliseconds > budgetMs)
				{
					shrinkAnalysis.Ms = stopwatch.ElapsedMilliseconds;
					return shrinkAnalysis;
				}
				long num5 = num4;
				while (num4 >= 0 && Used(item, num4))
				{
					num4--;
				}
				long num6 = num4 + 1;
				long[] array = ((num6 != num5) ? new long[2] { num5, num6 } : new long[1] { num5 });
				foreach (long cluster in array)
				{
					var (text, num7) = Lookup(safeFileHandle, cluster);
					if (text != null)
					{
						if ((num7 & 7) != 0)
						{
							shrinkAnalysis.HardMin = SizeFor(num5 + 1, item3);
							shrinkAnalysis.HardBlocker = (((num7 & 1) != 0) ? "pagefile (tệp hoán trang)" : text.TrimStart('\\'));
							shrinkAnalysis.Ms = stopwatch.ElapsedMilliseconds;
							return shrinkAnalysis;
						}
						if (!flag && IsSoftBlocker(text))
						{
							flag = true;
							shrinkAnalysis.SoftMin = SizeFor(num5 + 1, item3);
							shrinkAnalysis.SoftBlocker = ((text.IndexOf("hiberfil", StringComparison.OrdinalIgnoreCase) >= 0) ? "hiberfil.sys (ngủ đông)" : "điểm khôi phục (System Volume Information)");
						}
					}
				}
				while (num4 >= 0 && !Used(item, num4))
				{
					num4--;
				}
			}
			shrinkAnalysis.HardMin = SizeFor(0L, item3);
			shrinkAnalysis.Ms = stopwatch.ElapsedMilliseconds;
			return shrinkAnalysis;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static long Boundary(long newSize, int clusterSize)
	{
		return Math.Max(0L, (newSize - 1048576) / clusterSize);
	}

	public static long UsedBeyondBytes(char letter, long newSize)
	{
		try
		{
			using SafeFileHandle safeFileHandle = Open("\\\\.\\" + letter + ":", write: false);
			if (safeFileHandle.IsInvalid)
			{
				return -1L;
			}
			(byte[], long, int)? tuple = VolumeBitmap(safeFileHandle);
			if (!tuple.HasValue)
			{
				return -1L;
			}
			long num = Boundary(newSize, tuple.Value.Item3);
			long num2 = 0L;
			for (long num3 = num; num3 < tuple.Value.Item2; num3++)
			{
				if (Used(tuple.Value.Item1, num3))
				{
					num2++;
				}
			}
			return num2 * tuple.Value.Item3;
		}
		catch (Exception)
		{
			return -1L;
		}
	}

	public static long UsedBeyond(char letter, long newSize)
	{
		try
		{
			using SafeFileHandle safeFileHandle = Open("\\\\.\\" + letter + ":", write: false);
			if (safeFileHandle.IsInvalid)
			{
				return -1L;
			}
			(byte[], long, int)? tuple = VolumeBitmap(safeFileHandle);
			if (!tuple.HasValue)
			{
				return -1L;
			}
			long num = Boundary(newSize, tuple.Value.Item3);
			long num2 = 0L;
			for (long num3 = num; num3 < tuple.Value.Item2; num3++)
			{
				if (Used(tuple.Value.Item1, num3))
				{
					num2++;
				}
			}
			return num2;
		}
		catch (Exception)
		{
			return -1L;
		}
	}

	public static (bool? Has, string Name) HardBlockerBeyond(char letter, long newSize, int budgetMs = 5000)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			using SafeFileHandle safeFileHandle = Open("\\\\.\\" + letter + ":", write: false);
			if (safeFileHandle.IsInvalid)
			{
				return (Has: null, Name: "");
			}
			(byte[], long, int)? tuple = VolumeBitmap(safeFileHandle);
			if (!tuple.HasValue)
			{
				return (Has: null, Name: "");
			}
			byte[] item = tuple.Value.Item1;
			long item2 = tuple.Value.Item2;
			int item3 = tuple.Value.Item3;
			for (long num = Boundary(newSize, item3); num < item2; num++)
			{
				if (!Used(item, num))
				{
					continue;
				}
				if (stopwatch.ElapsedMilliseconds > budgetMs)
				{
					return (Has: null, Name: "");
				}
				var (text, num2) = Lookup(safeFileHandle, num);
				if (text == null)
				{
					return (Has: null, Name: "");
				}
				if ((num2 & 7) != 0)
				{
					return (Has: true, Name: ((num2 & 1) != 0) ? "pagefile (tệp hoán trang)" : text.TrimStart('\\'));
				}
				using (SafeFileHandle safeFileHandle2 = CreateFile("\\\\?\\" + letter + ":" + text, 1048704u, 7u, IntPtr.Zero, 3u, 35651584u, IntPtr.Zero))
				{
					if (safeFileHandle2.IsInvalid)
					{
						return (Has: true, Name: text.TrimStart('\\'));
					}
					foreach (var item6 in Extents(safeFileHandle2))
					{
						long item4 = item6.Lcn;
						long item5 = item6.Len;
						if (item4 >= 0)
						{
							for (long num3 = item4; num3 < item4 + item5 && num3 < item2; num3++)
							{
								Set(item, num3, v: false);
							}
						}
					}
				}
				Set(item, num, v: false);
			}
			return (Has: false, Name: "");
		}
		catch (Exception ex)
		{
			Diag.Silent("NativeDisk.HardBlockerBeyond", ex);
			return (Has: null, Name: "");
		}
	}

	public static string Relocate(char letter, long newSize, Action<string> log)
	{
		return Relocate(letter, newSize, log, null);
	}

	public static string Relocate(char letter, long newSize, Action<string> log, List<string> blockers)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			using SafeFileHandle safeFileHandle = Open("\\\\.\\" + letter + ":", write: true);
			if (safeFileHandle.IsInvalid)
			{
				return "không mở được ổ (mã " + Marshal.GetLastWin32Error() + ")";
			}
			(byte[], long, int)? tuple = VolumeBitmap(safeFileHandle);
			if (!tuple.HasValue)
			{
				return "không đọc được bitmap (không phải NTFS?)";
			}
			byte[] bits = tuple.Value.Item1;
			long clusters = tuple.Value.Item2;
			int item = tuple.Value.Item3;
			long num = Boundary(newSize, item);
			long num2 = 0L;
			long num3 = 0L;
			for (long num4 = 0L; num4 < clusters; num4++)
			{
				bool flag = Used(bits, num4);
				if (num4 >= num)
				{
					if (flag)
					{
						num2++;
					}
				}
				else if (!flag)
				{
					num3++;
				}
			}
			if (num2 == 0L)
			{
				return "";
			}
			if (num3 < num2 + 1024)
			{
				return "không đủ chỗ trống phía trước mốc (" + PartFmt.Size(num3 * item) + " < " + PartFmt.Size(num2 * item) + ")";
			}
			log("  … Dời có mục tiêu " + PartFmt.Size(num2 * item) + " dữ liệu nằm sau mốc " + PartFmt.Size(newSize) + " (thay cho defrag /X cả ổ)");
			long cursor = 0L;
			long num5 = 0L;
			int num6 = 0;
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			long c;
			for (c = num; c < clusters; c++)
			{
				if (!Used(bits, c))
				{
					continue;
				}
				var (text, num7) = Lookup(safeFileHandle, c);
				if (text == null)
				{
					if (Skip("(không xác định tệp ở cluster " + c + ")") != null)
					{
						return "không xác định được tệp chứa cluster " + c;
					}
					continue;
				}
				if ((num7 & 7) != 0)
				{
					if (Skip(text) != null)
					{
						return "tệp hệ thống / pagefile / cấm dời nằm sau mốc: " + text;
					}
					continue;
				}
				if (!hashSet.Add(text))
				{
					if (Skip(text) != null)
					{
						return "không dời hết được tệp " + text;
					}
					continue;
				}
				using (SafeFileHandle safeFileHandle2 = CreateFile("\\\\?\\" + letter + ":" + text, 1048704u, 7u, IntPtr.Zero, 3u, 35651584u, IntPtr.Zero))
				{
					if (safeFileHandle2.IsInvalid)
					{
						if (Skip(text) != null)
						{
							return "không mở được " + text + " (mã " + Marshal.GetLastWin32Error() + ")";
						}
						continue;
					}
					foreach (var (num8, num9, num10) in Extents(safeFileHandle2))
					{
						if (num9 < 0)
						{
							continue;
						}
						long num11 = Math.Max(num9, num);
						long num12 = num9 + num10;
						if (num12 <= num)
						{
							continue;
						}
						long num13 = num8 + (num11 - num9);
						long num14 = num12 - num11;
						while (num14 > 0)
						{
							var (num15, num16) = FreeRun(bits, ref cursor, num, num14);
							if (num15 < 0)
							{
								return "hết vùng trống liền mạch phía trước mốc";
							}
							if (!MoveFile(safeFileHandle, safeFileHandle2, num13, num15, (int)Math.Min(num16, 2147483647L)))
							{
								if (blockers == null)
								{
									return "FSCTL_MOVE_FILE từ chối " + text + " (mã " + Marshal.GetLastWin32Error() + ")";
								}
								if (!blockers.Contains(text))
								{
									blockers.Add(text);
								}
								num14 = 0L;
								break;
							}
							long num17 = num9 + (num13 - num8);
							for (long num18 = 0L; num18 < num16; num18++)
							{
								Set(bits, num15 + num18, v: true);
								Set(bits, num17 + num18, v: false);
							}
							num13 += num16;
							num14 -= num16;
							num5 += num16;
						}
					}
				}
				num6++;
				c--;
			}
			(byte[], long, int)? tuple5 = VolumeBitmap(safeFileHandle);
			long num19 = 0L;
			if (tuple5.HasValue)
			{
				for (long num20 = num; num20 < tuple5.Value.Item2; num20++)
				{
					if (Used(tuple5.Value.Item1, num20))
					{
						num19++;
					}
				}
			}
			log("  ⏱ Dời có mục tiêu: " + num6 + " tệp, " + PartFmt.Size(num5 * item) + " trong " + ((double)stopwatch.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s · còn sau mốc: " + num19 + " cluster");
			if (num19 == 0L)
			{
				return "";
			}
			return (blockers != null && blockers.Count > 0) ? ("còn " + PartFmt.Size(num19 * item) + " sau mốc thuộc tệp không dời được: " + string.Join(", ", blockers.Take(6))) : ("Windows vừa ghi thêm dữ liệu sau mốc (" + num19 + " cluster)");
			string Skip(string why)
			{
				if (blockers == null)
				{
					return why;
				}
				if (!blockers.Contains(why))
				{
					blockers.Add(why);
				}
				long num21;
				for (num21 = c; num21 < clusters && Used(bits, num21); num21++)
				{
					Set(bits, num21, v: false);
				}
				c = num21 - 1;
				return null;
			}
		}
		catch (Exception ex)
		{
			return "lỗi: " + ex.Message;
		}
	}

	private static (long Dst, long Run) FreeRun(byte[] bits, ref long cursor, long limit, long want)
	{
		for (long num = cursor; num < limit; num++)
		{
			if (!Used(bits, num))
			{
				long num2;
				for (num2 = num; num2 < limit && num2 - num < want && !Used(bits, num2); num2++)
				{
				}
				cursor = num;
				return (Dst: num, Run: num2 - num);
			}
		}
		return (Dst: -1L, Run: 0L);
	}

	private static (string Name, uint Flags) Lookup(SafeFileHandle vh, long cluster)
	{
		byte[] array = new byte[16];
		BitConverter.GetBytes(1).CopyTo(array, 4);
		BitConverter.GetBytes(cluster).CopyTo(array, 8);
		byte[] array2 = new byte[65536];
		if (!DeviceIoControl(vh, 590332u, array, array.Length, array2, array2.Length, out var ret, IntPtr.Zero) || ret < 12)
		{
			return (Name: null, Flags: 0u);
		}
		int num = BitConverter.ToInt32(array2, 0);
		if (BitConverter.ToInt32(array2, 4) < 1 || num < 12 || num + 24 > ret)
		{
			return (Name: null, Flags: 0u);
		}
		uint item = BitConverter.ToUInt32(array2, num + 4);
		int num2 = BitConverter.ToInt32(array2, num);
		int num3 = ((num2 > 0) ? (num + num2) : ret);
		string text = Encoding.Unicode.GetString(array2, num + 24, Math.Max(0, num3 - num - 24)).TrimEnd('\0');
		if (text.EndsWith("::$DATA", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring(0, text.Length - 7);
		}
		return (Name: text, Flags: item);
	}

	private static IEnumerable<(long Vcn, long Lcn, long Len)> Extents(SafeFileHandle fh)
	{
		List<(long, long, long)> list = new List<(long, long, long)>();
		long value = 0L;
		byte[] array = new byte[65536];
		while (true)
		{
			bool flag = DeviceIoControl(fh, 589939u, BitConverter.GetBytes(value), 8, array, array.Length, out var _, IntPtr.Zero);
			int num = ((!flag) ? Marshal.GetLastWin32Error() : 0);
			if (!flag && num != 234)
			{
				break;
			}
			int num2 = BitConverter.ToInt32(array, 0);
			long num3 = BitConverter.ToInt64(array, 8);
			for (int i = 0; i < num2; i++)
			{
				long num4 = BitConverter.ToInt64(array, 16 + i * 16);
				long item = BitConverter.ToInt64(array, 24 + i * 16);
				list.Add((num3, item, num4 - num3));
				num3 = num4;
			}
			if (flag || num2 == 0)
			{
				break;
			}
			value = num3;
		}
		return list;
	}

	private static bool MoveFile(SafeFileHandle vh, SafeFileHandle fh, long vcn, long lcn, int count)
	{
		byte[] array = new byte[32];
		BitConverter.GetBytes(((IntPtr)fh.DangerousGetHandle()).ToInt64()).CopyTo(array, 0);
		BitConverter.GetBytes(vcn).CopyTo(array, 8);
		BitConverter.GetBytes(lcn).CopyTo(array, 16);
		BitConverter.GetBytes(count).CopyTo(array, 24);
		int ret;
		return DeviceIoControl(vh, 589940u, array, array.Length, null, 0, out ret, IntPtr.Zero);
	}
}
