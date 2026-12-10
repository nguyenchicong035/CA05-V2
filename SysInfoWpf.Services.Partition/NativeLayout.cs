using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services.Partition;

public static class NativeLayout
{
	private sealed class DevInfo
	{
		public string Vendor = "";

		public string Product = "";

		public string Serial = "";

		public string BusName = "";

		public string Page83 = "";

		public bool Removable;
	}

	private struct SP_DEVICE_INTERFACE_DATA
	{
		public int cbSize;

		public Guid InterfaceClassGuid;

		public int Flags;

		public nint Reserved;
	}

	private sealed class Vol
	{
		public int Disk;

		public long Offset;

		public long Length;

		public string Path = "";

		public string Fs = "";

		public string Label = "";

		public char Letter;

		public long Total = -1L;

		public long Free = -1L;
	}

	private const uint IOCTL_STORAGE_QUERY_PROPERTY = 2954240u;

	private const uint IOCTL_DISK_GET_DRIVE_GEOMETRY_EX = 458912u;

	private const uint IOCTL_DISK_GET_DRIVE_LAYOUT_EX = 458832u;

	private const uint IOCTL_DISK_GET_DISK_ATTRIBUTES = 458992u;

	private const uint IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS = 5636096u;

	private const int MaxDisks = 64;

	private static readonly string[] Bus = new string[20]
	{
		"Unknown", "SCSI", "ATAPI", "ATA", "1394", "SSA", "Fibre Channel", "USB", "RAID", "iSCSI",
		"SAS", "SATA", "SD", "MMC", "Virtual", "File Backed Virtual", "Spaces", "NVMe", "SCM", "UFS"
	};

	private static Guid DiskInterface = new Guid("53f56307-b6bf-11d0-94f2-00a0c91efb8b");

	private const uint IOCTL_STORAGE_GET_DEVICE_NUMBER = 2953344u;

	private static Dictionary<int, string> _paths;

	private static DateTime _pathsAt;

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string n, uint a, uint s, nint sa, uint d, uint f, nint t);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle h, uint c, byte[] i, int il, byte[] o, int ol, out int r, nint ov);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint FindFirstVolumeW(StringBuilder name, int len);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool FindNextVolumeW(nint h, StringBuilder name, int len);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool FindVolumeClose(nint h);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool GetVolumePathNamesForVolumeNameW(string vol, char[] buf, int len, out int ret);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool GetVolumeInformationW(string root, StringBuilder label, int ll, out uint serial, out uint maxc, out uint flags, StringBuilder fs, int fl);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool GetDiskFreeSpaceExW(string root, out ulong avail, out ulong total, out ulong free);

	[DllImport("kernel32.dll")]
	private static extern uint SetErrorMode(uint mode);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetFirmwareType(ref uint firmwareType);

	private static SafeFileHandle Q(string path)
	{
		return CreateFile(path, 0u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool ReadFile(SafeFileHandle h, byte[] b, int n, out int read, nint ov);

	private static bool HasMbrSignature(SafeFileHandle h, int sector)
	{
		try
		{
			byte[] array = new byte[Math.Max(512, sector)];
			if (!ReadFile(h, array, array.Length, out var read, IntPtr.Zero) || read < 512)
			{
				return true;
			}
			return array[510] == 85 && array[511] == 170;
		}
		catch (Exception)
		{
			return true;
		}
	}

	private static SafeFileHandle QR(string path)
	{
		SafeFileHandle safeFileHandle = CreateFile(path, 2147483648u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
		if (!safeFileHandle.IsInvalid)
		{
			return safeFileHandle;
		}
		safeFileHandle.Dispose();
		return Q(path);
	}

	private static bool IsUefi()
	{
		if (!OperatingSystem.IsWindows())
		{
			return true;
		}
		try
		{
			using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control"))
			{
				if (registryKey?.GetValue("PEFirmwareType") is int num)
				{
					return num == 2;
				}
			}
			uint firmwareType = 0u;
			if (GetFirmwareType(ref firmwareType) && (firmwareType == 1 || firmwareType == 2))
			{
				return firmwareType == 2;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NativeLayout.Catch", ex);
		}
		return true;
	}

	private static string CStr(byte[] b, int off, int lim)
	{
		if (off <= 0 || off >= lim)
		{
			return "";
		}
		int i;
		for (i = off; i < lim && b[i] != 0; i++)
		{
		}
		return Encoding.ASCII.GetString(b, off, i - off).Trim();
	}

	private static DevInfo Device(SafeFileHandle h)
	{
		DevInfo devInfo = new DevInfo();
		byte[] array = new byte[12];
		byte[] array2 = new byte[4096];
		if (DeviceIoControl(h, 2954240u, array, array.Length, array2, array2.Length, out var r, IntPtr.Zero) && r >= 32)
		{
			devInfo.Removable = array2[10] != 0;
			devInfo.Vendor = CStr(array2, BitConverter.ToInt32(array2, 12), r);
			devInfo.Product = CStr(array2, BitConverter.ToInt32(array2, 16), r);
			devInfo.Serial = CStr(array2, BitConverter.ToInt32(array2, 24), r);
			int num = BitConverter.ToInt32(array2, 28);
			devInfo.BusName = ((num >= 0 && num < Bus.Length) ? Bus[num] : num.ToString());
		}
		BitConverter.GetBytes(2).CopyTo(array, 0);
		if (DeviceIoControl(h, 2954240u, array, array.Length, array2, array2.Length, out r, IntPtr.Zero) && r >= 16)
		{
			int num2 = BitConverter.ToInt32(array2, 8);
			int num3 = 12;
			StringBuilder stringBuilder = new StringBuilder();
			for (int i = 0; i < num2 && i < 8; i++)
			{
				if (num3 + 16 > r)
				{
					break;
				}
				int num4 = BitConverter.ToInt32(array2, num3 + 4);
				int num5 = BitConverter.ToUInt16(array2, num3 + 8);
				int num6 = BitConverter.ToUInt16(array2, num3 + 10);
				if (BitConverter.ToInt32(array2, num3 + 12) == 0 && num5 > 0 && num3 + 16 + num5 <= r && (num4 == 2 || num4 == 3 || num4 == 8))
				{
					stringBuilder.Append(Convert.ToHexString(array2, num3 + 16, num5)).Append('.');
				}
				if (num6 <= 0)
				{
					break;
				}
				num3 += num6;
			}
			devInfo.Page83 = stringBuilder.ToString().TrimEnd('.');
		}
		return devInfo;
	}

	public static string Identity(int disk)
	{
		return Fingerprint(disk)?.ToString();
	}

	public static DiskFingerprint Fingerprint(int disk)
	{
		using SafeFileHandle safeFileHandle = QR("\\\\.\\PhysicalDrive" + disk);
		if (safeFileHandle.IsInvalid)
		{
			return null;
		}
		DevInfo di = Device(safeFileHandle);
		(long, int)? g = Geometry(safeFileHandle);
		byte[] array = new byte[65536];
		string layoutSig = ((DeviceIoControl(safeFileHandle, 458832u, null, 0, array, array.Length, out var r, IntPtr.Zero) && r >= 24) ? SignatureOf(array) : "");
		string value = "";
		try
		{
			DevicePaths().TryGetValue(disk, out value);
		}
		catch (Exception ex)
		{
			Diag.Silent("NativeLayout.Catch", ex);
		}
		return Fp(di, g, layoutSig, value ?? "");
	}

	private static DiskFingerprint Fp(DevInfo di, (long Size, int Sector)? g, string layoutSig, string path)
	{
		return new DiskFingerprint
		{
			Serial = di.Serial,
			Page83 = di.Page83,
			Model = (di.Vendor + " " + di.Product).Trim(),
			Bus = di.BusName,
			SectorSize = (g?.Sector ?? 0),
			Sectors = ((g.HasValue && g.Value.Sector > 0) ? (g.Value.Size / g.Value.Sector) : 0),
			LayoutId = layoutSig,
			DevicePath = path
		};
	}

	private static string SignatureOf(byte[] lay)
	{
		switch (BitConverter.ToInt32(lay, 0))
		{
		case 0:
			return "MBR:" + BitConverter.ToUInt32(lay, 8).ToString("X8");
		case 1:
		{
			byte[] array = new byte[16];
			Array.Copy(lay, 8, array, 0, 16);
			return "GPT:" + new Guid(array).ToString("B").ToUpperInvariant();
		}
		default:
			return "";
		}
	}

	[DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint SetupDiGetClassDevsW(ref Guid g, nint enumerator, nint hwnd, uint flags);

	[DllImport("setupapi.dll", SetLastError = true)]
	private static extern bool SetupDiEnumDeviceInterfaces(nint set, nint devInfo, ref Guid g, uint index, ref SP_DEVICE_INTERFACE_DATA d);

	[DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool SetupDiGetDeviceInterfaceDetailW(nint set, ref SP_DEVICE_INTERFACE_DATA d, nint detail, int size, out int required, nint devInfo);

	[DllImport("setupapi.dll")]
	private static extern bool SetupDiDestroyDeviceInfoList(nint set);

	private static Dictionary<int, string> DevicePaths()
	{
		if (_paths != null && DateTime.UtcNow - _pathsAt < TimeSpan.FromSeconds(3L))
		{
			return _paths;
		}
		Dictionary<int, string> dictionary = new Dictionary<int, string>();
		if (!OperatingSystem.IsWindows())
		{
			return dictionary;
		}
		nint num = SetupDiGetClassDevsW(ref DiskInterface, IntPtr.Zero, IntPtr.Zero, 18u);
		if (num == IntPtr.Zero || num == new IntPtr(-1))
		{
			return dictionary;
		}
		try
		{
			for (uint num2 = 0u; num2 < 128; num2++)
			{
				SP_DEVICE_INTERFACE_DATA d = new SP_DEVICE_INTERFACE_DATA
				{
					cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>()
				};
				if (!SetupDiEnumDeviceInterfaces(num, IntPtr.Zero, ref DiskInterface, num2, ref d))
				{
					break;
				}
				SetupDiGetDeviceInterfaceDetailW(num, ref d, IntPtr.Zero, 0, out var required, IntPtr.Zero);
				if (required <= 6 || required > 4096)
				{
					continue;
				}
				nint num3 = Marshal.AllocHGlobal(required);
				try
				{
					Marshal.WriteInt32(num3, (IntPtr.Size == 8) ? 8 : 6);
					if (!SetupDiGetDeviceInterfaceDetailW(num, ref d, num3, required, out var _, IntPtr.Zero))
					{
						continue;
					}
					string text = Marshal.PtrToStringUni(num3 + 4) ?? "";
					using SafeFileHandle safeFileHandle = Q(text);
					byte[] array = new byte[12];
					if (!safeFileHandle.IsInvalid && DeviceIoControl(safeFileHandle, 2953344u, null, 0, array, array.Length, out var r, IntPtr.Zero) && r >= 8 && BitConverter.ToInt32(array, 0) == 7)
					{
						dictionary[BitConverter.ToInt32(array, 4)] = text;
					}
				}
				finally
				{
					Marshal.FreeHGlobal(num3);
				}
			}
		}
		finally
		{
			SetupDiDestroyDeviceInfoList(num);
		}
		_paths = dictionary;
		_pathsAt = DateTime.UtcNow;
		return dictionary;
	}

	private static (long Size, int Sector)? Geometry(SafeFileHandle h)
	{
		byte[] array = new byte[256];
		if (!DeviceIoControl(h, 458912u, null, 0, array, array.Length, out var r, IntPtr.Zero) || r < 32)
		{
			return null;
		}
		return (BitConverter.ToInt64(array, 24), Math.Max(512, BitConverter.ToInt32(array, 20)));
	}

	private static List<Vol> Volumes()
	{
		List<Vol> list = new List<Vol>();
		StringBuilder stringBuilder = new StringBuilder(260);
		nint num = FindFirstVolumeW(stringBuilder, stringBuilder.Capacity);
		if (num == new IntPtr(-1))
		{
			return list;
		}
		try
		{
			do
			{
				string text = stringBuilder.ToString();
				Vol vol = new Vol
				{
					Path = text
				};
				using (SafeFileHandle safeFileHandle = Q(text.TrimEnd('\\')))
				{
					if (!safeFileHandle.IsInvalid)
					{
						byte[] array = new byte[1024];
						if (DeviceIoControl(safeFileHandle, 5636096u, null, 0, array, array.Length, out var r, IntPtr.Zero) && r >= 32 && BitConverter.ToInt32(array, 0) == 1)
						{
							vol.Disk = BitConverter.ToInt32(array, 8);
							vol.Offset = BitConverter.ToInt64(array, 16);
							vol.Length = BitConverter.ToInt64(array, 24);
							goto IL_00dd;
						}
					}
				}
				continue;
				IL_00dd:
				char[] array2 = new char[1024];
				if (GetVolumePathNamesForVolumeNameW(text, array2, array2.Length, out var i))
				{
					string[] array3 = new string(array2).Split('\0');
					for (i = 0; i < array3.Length; i++)
					{
						string text2 = array3[i];
						if (text2.Length == 3 && text2[1] == ':' && char.IsLetter(text2[0]))
						{
							vol.Letter = char.ToUpperInvariant(text2[0]);
							break;
						}
					}
				}
				StringBuilder stringBuilder2 = new StringBuilder(261);
				StringBuilder stringBuilder3 = new StringBuilder(261);
				if (GetVolumeInformationW(text, stringBuilder2, stringBuilder2.Capacity, out var _, out var _, out var _, stringBuilder3, stringBuilder3.Capacity))
				{
					vol.Fs = stringBuilder3.ToString();
					vol.Label = stringBuilder2.ToString();
				}
				if (GetDiskFreeSpaceExW(text, out var _, out var total, out var free))
				{
					vol.Total = (long)total;
					vol.Free = (long)free;
				}
				list.Add(vol);
			}
			while (FindNextVolumeW(num, stringBuilder, stringBuilder.Capacity));
			return list;
		}
		finally
		{
			FindVolumeClose(num);
		}
	}

	public static string VolumeAt(int disk, long offset)
	{
		uint errorMode = SetErrorMode(32769u);
		try
		{
			List<Vol> source = (from v in Volumes()
				where v.Disk == disk
				select v).ToList();
			Vol vol = source.FirstOrDefault((Vol v) => v.Offset == offset);
			if (vol != null)
			{
				return vol.Path;
			}
			return source.FirstOrDefault((Vol v) => Math.Abs(v.Offset - offset) <= 1048576)?.Path;
		}
		catch (Exception)
		{
			return null;
		}
		finally
		{
			SetErrorMode(errorMode);
		}
	}

	public static List<char> LettersOnDisk(int disk)
	{
		uint errorMode = SetErrorMode(32769u);
		try
		{
			return (from v in Volumes()
				where v.Disk == disk && v.Letter != '\0'
				select v.Letter).Distinct().ToList();
		}
		catch (Exception)
		{
			return new List<char>();
		}
		finally
		{
			SetErrorMode(errorMode);
		}
	}

	public static int DiskOfLetter(char letter)
	{
		uint errorMode = SetErrorMode(32769u);
		try
		{
			char u = char.ToUpperInvariant(letter);
			return Volumes().FirstOrDefault((Vol x) => char.ToUpperInvariant(x.Letter) == u)?.Disk ?? (-1);
		}
		catch (Exception)
		{
			return -1;
		}
		finally
		{
			SetErrorMode(errorMode);
		}
	}

	private static void ProbeUnknown(List<DiskLayout> disks)
	{
		foreach (DiskLayout disk in disks)
		{
			List<PartInfo> list = disk.Parts.Where((PartInfo p) => p.Kind == PartKind.Data && p.Size > 0 && (string.IsNullOrEmpty(p.FileSystem) || p.FileSystem.Equals("RAW", StringComparison.OrdinalIgnoreCase))).ToList();
			if (list.Count == 0)
			{
				continue;
			}
			try
			{
				using SafeFileHandle safeFileHandle = CreateFile("\\\\.\\PhysicalDrive" + disk.Number, 2147483648u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
				if (safeFileHandle.IsInvalid)
				{
					continue;
				}
				using FileStream fileStream = new FileStream(safeFileHandle, FileAccess.Read, 1);
				foreach (PartInfo item in list)
				{
					try
					{
						int num = (int)Math.Min(262144L, item.Size) / 4096 * 4096;
						if (num < 4096)
						{
							continue;
						}
						byte[] array = new byte[num];
						fileStream.Position = item.Offset;
						int num2;
						int num3;
						for (num2 = 0; num2 < num; num2 += num3)
						{
							num3 = fileStream.Read(array, num2, num - num2);
							if (num3 <= 0)
							{
								break;
							}
						}
						if (num2 >= 4096)
						{
							if (num2 < num)
							{
								Array.Resize(ref array, num2 / 4096 * 4096);
							}
							string text = PartitionLabels.Probe(array);
							if (text.Length > 0)
							{
								item.FileSystem = text;
							}
						}
					}
					catch (Exception ex)
					{
						Diag.Silent("NativeLayout.Catch", ex);
					}
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("NativeLayout.Catch", ex2);
			}
		}
	}

	public static List<DiskLayout> Read()
	{
		uint errorMode = SetErrorMode(32769u);
		try
		{
			List<Vol> source = Volumes();
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
			char bootLetter = ((folderPath.Length > 1 && folderPath[1] == ':') ? char.ToUpperInvariant(folderPath[0]) : '\0');
			List<DiskLayout> list = new List<DiskLayout>();
			bool flag = IsUefi();
			int n;
			for (n = 0; n < 64; n++)
			{
				using SafeFileHandle safeFileHandle = QR("\\\\.\\PhysicalDrive" + n);
				if (safeFileHandle.IsInvalid)
				{
					continue;
				}
				(long, int)? g = Geometry(safeFileHandle);
				if (!g.HasValue || g.Value.Item1 <= 0)
				{
					continue;
				}
				DevInfo devInfo = Device(safeFileHandle);
				string value = "";
				try
				{
					DevicePaths().TryGetValue(n, out value);
				}
				catch (Exception ex)
				{
					Diag.Silent("NativeLayout.Catch", ex);
				}
				DiskLayout diskLayout = new DiskLayout
				{
					Number = n,
					Model = ((devInfo.Vendor.Length > 0 && !devInfo.Product.StartsWith(devInfo.Vendor, StringComparison.OrdinalIgnoreCase)) ? (devInfo.Vendor + " " + devInfo.Product) : devInfo.Product).Trim(),
					Size = g.Value.Item1,
					SectorSize = g.Value.Item2,
					BusType = devInfo.BusName,
					UniqueId = Fp(devInfo, g, "", value ?? "").ToString()
				};
				if (diskLayout.Model.Length == 0)
				{
					diskLayout.Model = "Disk " + n;
				}
				byte[] array = new byte[40];
				if (DeviceIoControl(safeFileHandle, 458992u, null, 0, array, array.Length, out var r, IntPtr.Zero) && r >= 16)
				{
					long num = BitConverter.ToInt64(array, 8);
					diskLayout.IsOffline = (num & 1) != 0;
					diskLayout.IsReadOnly = (num & 2) != 0;
				}
				byte[] array2 = new byte[65536];
				if (!DeviceIoControl(safeFileHandle, 458832u, null, 0, array2, array2.Length, out var r2, IntPtr.Zero) || r2 < 48)
				{
					if (source.Any((Vol x) => x.Disk == n && x.Letter == bootLetter && bootLetter != '\0'))
					{
						throw new InvalidOperationException("ổ khởi động " + n + " không đọc được bảng phân vùng (mã " + Marshal.GetLastWin32Error() + ")");
					}
					diskLayout.Style = (diskLayout.IsOffline ? "?" : "RAW");
					list.Add(diskLayout);
					continue;
				}
				int num2 = BitConverter.ToInt32(array2, 0);
				if (num2 == 0 && r2 >= 12 && BitConverter.ToUInt32(array2, 8) == 0 && !HasMbrSignature(safeFileHandle, g.Value.Item2))
				{
					num2 = 2;
				}
				diskLayout.Style = num2 switch
				{
					1 => "GPT", 
					0 => "MBR", 
					_ => "RAW", 
				};
				if (r2 >= 24)
				{
					diskLayout.Signature = SignatureOf(array2);
					diskLayout.UniqueId = Fp(devInfo, g, diskLayout.Signature, value ?? "").ToString();
				}
				int num3 = BitConverter.ToInt32(array2, 4);
				for (int num4 = 0; num4 < num3; num4++)
				{
					int num5 = 48 + num4 * 144;
					if (num5 + 144 > r2)
					{
						break;
					}
					long off = BitConverter.ToInt64(array2, num5 + 8);
					long num6 = BitConverter.ToInt64(array2, num5 + 16);
					int num7 = BitConverter.ToInt32(array2, num5 + 24);
					if (num2 == 0 && num4 < 4 && num6 > 0 && MbrChain.IsContainerType(array2[num5 + 32]))
					{
						diskLayout.ExtOffset = off;
						diskLayout.ExtSize = num6;
					}
					else if (num6 > 0 && num7 > 0)
					{
						PartInfo partInfo = new PartInfo
						{
							DiskNumber = n,
							PartitionNumber = num7,
							Offset = off,
							Size = num6,
							IsLogical = (num2 == 0 && num4 >= 4)
						};
						if (num2 == 1)
						{
							byte[] array3 = new byte[16];
							Array.Copy(array2, num5 + 32, array3, 0, 16);
							partInfo.GptType = "{" + new Guid(array3).ToString().ToLowerInvariant() + "}";
							ulong num8 = BitConverter.ToUInt64(array2, num5 + 64);
							partInfo.IsHidden = (num8 & 0x4000000000000000L) != 0;
							partInfo.IsSystem = partInfo.GptType == "{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}";
						}
						else
						{
							partInfo.MbrType = array2[num5 + 32];
							partInfo.IsActive = array2[num5 + 33] != 0;
							partInfo.IsHidden = partInfo.MbrType == 39 || partInfo.MbrType == 23 || partInfo.MbrType == 27 || partInfo.MbrType == 28 || partInfo.MbrType == 30;
						}
						Vol vol = source.FirstOrDefault((Vol x) => x.Disk == n && x.Offset == off) ?? source.FirstOrDefault((Vol x) => x.Disk == n && Math.Abs(x.Offset - off) <= 1048576);
						if (vol != null)
						{
							partInfo.Letter = vol.Letter;
							partInfo.VolumePath = vol.Path;
							partInfo.FileSystem = vol.Fs;
							partInfo.Label = vol.Label;
							partInfo.VolumeSize = ((vol.Total >= 0) ? vol.Total : (-1));
							partInfo.FreeBytes = vol.Free;
						}
						partInfo.IsBoot = partInfo.Letter != '\0' && partInfo.Letter == bootLetter;
						diskLayout.Parts.Add(partInfo);
					}
				}
				if (diskLayout.Parts.Count == 0)
				{
					Vol vol2 = source.FirstOrDefault((Vol x) => x.Disk == n && x.Offset == 0L && x.Length > 0);
					if (vol2 != null)
					{
						PartInfo item = new PartInfo
						{
							DiskNumber = n,
							PartitionNumber = 1,
							Offset = 0L,
							Size = vol2.Length,
							Letter = vol2.Letter,
							VolumePath = vol2.Path,
							FileSystem = vol2.Fs,
							Label = vol2.Label,
							VolumeSize = ((vol2.Total >= 0) ? vol2.Total : (-1)),
							FreeBytes = vol2.Free
						};
						diskLayout.Parts.Add(item);
					}
				}
				diskLayout.IsBoot = diskLayout.Parts.Any((PartInfo x) => x.IsBoot);
				if (num2 == 0)
				{
					foreach (PartInfo part in diskLayout.Parts)
					{
						part.IsSystem = part.IsActive && diskLayout.IsBoot && !flag;
					}
				}
				diskLayout.IsSystem = diskLayout.Parts.Any((PartInfo x) => x.IsSystem);
				list.Add(diskLayout);
			}
			if (list.Count == 0)
			{
				throw new InvalidOperationException("Không mở được ổ vật lý nào (cần quyền Quản trị).");
			}
			if (bootLetter != '\0' && source.Any((Vol v) => v.Letter == bootLetter) && !list.SelectMany((DiskLayout d) => d.Parts).Any((PartInfo p) => p.Letter == bootLetter))
			{
				throw new InvalidOperationException("IOCTL chưa ghép được phân vùng khởi động " + bootLetter + ":");
			}
			foreach (DiskLayout item2 in list)
			{
				foreach (PartInfo part2 in item2.Parts)
				{
					part2.Kind = DiskPartitionManagerService.ClassifyPart(part2);
				}
				item2.Parts = item2.Parts.OrderBy((PartInfo x) => x.Offset).ToList();
				item2.Unsupported = DiskPartitionManagerService.UnsupportedReason(item2);
				DiskPartitionManagerService.AddGaps(item2);
			}
			ProbeUnknown(list);
			return list;
		}
		finally
		{
			SetErrorMode(errorMode);
		}
	}
}
