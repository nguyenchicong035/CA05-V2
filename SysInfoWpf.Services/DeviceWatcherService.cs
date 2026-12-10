using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class DeviceWatcherService
{
	public const int WM_DEVICECHANGE = 537;

	public const int DBT_DEVNODES_CHANGED = 7;

	public const int DBT_DEVICEARRIVAL = 32768;

	public const int DBT_DEVICEREMOVECOMPLETE = 32772;

	public const int DebounceMs = 800;

	public const int GpuDebounceMs = 1500;

	private static readonly object Lock = new object();

	private static Timer _timer;

	private static Timer _gpuTimer;

	private static bool _stopped;

	private static string _lastGpuSignature;

	private static Timer _volTimer;

	private static int _volBusy;

	private static string _lastVolPart;

	public const int VolumePollMs = 1000;

	private const uint SEM_FAILCRITICALERRORS = 1u;

	private const uint SEM_NOOPENFILEERRORBOX = 32768u;

	private const string PnpEnumPciKey = "SYSTEM\\CurrentControlSet\\Enum\\PCI";

	private const string DisplayClassGuid = "{4d36e968-e325-11ce-bfc1-08002be10318}";

	private const int CrSuccess = 0;

	private const int CrNoSuchDevNode = 13;

	private const uint DnHasProblem = 1024u;

	private static readonly uint[] TargetGpuVendors = new uint[5] { 4318u, 4098u, 32902u, 20803u, 4203u };

	private static readonly Regex VenRx = new Regex("VEN_([0-9A-F]{4})", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex DisplayClassCodeRx = new Regex("CC_03(?:00|01|02|80)", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	internal static Func<string> CustomGpuSignatureProvider { get; set; }

	public static event Action OnStorageDevicesChanged;

	public static event Action OnGpuDevicesChanged;

	public static event Action OnStorageLayoutChanged;

	public static string PrimeGpuSignature()
	{
		string text = ComputeGpuSignature();
		lock (Lock)
		{
			_lastGpuSignature = text;
			return text;
		}
	}

	public static void TriggerStorageChange()
	{
		lock (Lock)
		{
			if (_stopped)
			{
				return;
			}
			if (_timer == null)
			{
				_timer = new Timer((object? _) =>
				{
					Fire();
				}, null, 800, -1);
			}
			else
			{
				_timer.Change(800, -1);
			}
		}
	}

	public static void TriggerGpuChange(int customDebounceMs = 1500)
	{
		lock (Lock)
		{
			if (_stopped)
			{
				return;
			}
			int dueTime = ((customDebounceMs > 0) ? customDebounceMs : 1500);
			if (_gpuTimer == null)
			{
				_gpuTimer = new Timer((object? _) =>
				{
					FireGpu();
				}, null, dueTime, -1);
			}
			else
			{
				_gpuTimer.Change(dueTime, -1);
			}
		}
	}

	public static void Stop()
	{
		lock (Lock)
		{
			_stopped = true;
			_timer?.Dispose();
			_timer = null;
			_volTimer?.Dispose();
			_volTimer = null;
			_gpuTimer?.Dispose();
			_gpuTimer = null;
			_lastGpuSignature = null;
		}
		OnStorageDevicesChanged = null;
		OnGpuDevicesChanged = null;
		OnStorageLayoutChanged = null;
	}

	internal static void ResetForTests()
	{
		lock (Lock)
		{
			_stopped = false;
			_timer?.Dispose();
			_timer = null;
			_gpuTimer?.Dispose();
			_gpuTimer = null;
			_lastGpuSignature = null;
			CustomGpuSignatureProvider = null;
		}
		OnStorageDevicesChanged = null;
		OnGpuDevicesChanged = null;
	}

	private static void Fire()
	{
		try
		{
			OnStorageDevicesChanged?.Invoke();
		}
		catch (Exception ex)
		{
			Diag.Log("Storage", "Warn", "Xử lý sự kiện cắm/rút thiết bị lỗi: " + Diag.Reason(ex), ex);
		}
	}

	private static void FireGpu()
	{
		try
		{
			string text = ComputeGpuSignature();
			bool flag;
			lock (Lock)
			{
				flag = GpuHotPlugLogic.HasSignatureChanged(_lastGpuSignature, text);
				_lastGpuSignature = text;
			}
			if (!flag)
			{
				Diag.Silent("DeviceWatcher.FireGpu: chữ ký GPU không đổi (bỏ qua WM_DEVICECHANGE của thiết bị ngoại vi)");
			}
			else
			{
				OnGpuDevicesChanged?.Invoke();
			}
		}
		catch (Exception ex)
		{
			Diag.Log("GPU", "Warn", "Xử lý sự kiện cắm/rút card đồ họa lỗi: " + Diag.Reason(ex), ex);
		}
	}

	public static string ComputeStorageSignature()
	{
		try
		{
			List<StorageSignature.Disk> disks = (from x in Wmi.Query("Win32_DiskDrive", "root\\cimv2", null, "Storage", "Index,PNPDeviceID,Size,SerialNumber", quiet: true)
				select new StorageSignature.Disk
				{
					Index = x.S("Index"),
					PnpId = x.S("PNPDeviceID"),
					Size = x.L("Size"),
					Serial = x.S("SerialNumber")
				}).ToList();
			List<StorageSignature.Partition> list = new List<StorageSignature.Partition>();
			try
			{
				foreach (WmiObj item in Wmi.Query("MSFT_Partition", "root\\Microsoft\\Windows\\Storage", null, "Storage", "DiskNumber,PartitionNumber,Offset,Size,DriveLetter", quiet: true))
				{
					list.Add(new StorageSignature.Partition
					{
						Disk = (int)item.L("DiskNumber"),
						Number = (int)item.L("PartitionNumber"),
						Offset = item.L("Offset"),
						Size = item.L("Size"),
						Letter = LetterOf(item.S("DriveLetter"))
					});
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("DeviceWatcher.Partitions", ex);
			}
			return StorageSignature.Build(disks, list, ReadVolumes());
		}
		catch (Exception ex2)
		{
			Diag.Silent("DeviceWatcher.ComputeStorageSignature", ex2);
			return Guid.NewGuid().ToString("N");
		}
	}

	internal static string LetterOf(string raw)
	{
		string text = (raw ?? "").Trim(new char[2] { '\0', ' ' });
		if (text.Length == 0)
		{
			return "";
		}
		if (int.TryParse(text, out var result))
		{
			if (result <= 32 || result >= 128)
			{
				return "";
			}
			return ((char)result).ToString();
		}
		return text.Substring(0, 1).ToUpperInvariant();
	}

	public static void StartVolumePoll()
	{
		lock (Lock)
		{
			if (!_stopped && _volTimer == null)
			{
				_lastVolPart = null;
				_volTimer = new Timer((object? _) =>
				{
					PollVolumes();
				}, null, 1000, 1000);
			}
		}
	}

	private static void PollVolumes()
	{
		if (Interlocked.Exchange(ref _volBusy, 1) == 1)
		{
			return;
		}
		try
		{
			string text = StorageSignature.VolumePart(ReadVolumes());
			string lastVolPart = _lastVolPart;
			_lastVolPart = text;
			if (lastVolPart != null && !string.Equals(lastVolPart, text, StringComparison.Ordinal))
			{
				TriggerStorageChange();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DeviceWatcher.PollVolumes", ex);
		}
		finally
		{
			Interlocked.Exchange(ref _volBusy, 0);
		}
	}

	public static List<StorageSignature.Volume> ReadVolumes()
	{
		List<StorageSignature.Volume> list = new List<StorageSignature.Volume>();
		uint old = 0u;
		bool flag = false;
		try
		{
			flag = SetThreadErrorMode(32769u, out old);
		}
		catch
		{
		}
		uint flags;
		try
		{
			uint logicalDrives = GetLogicalDrives();
			for (int i = 0; i < 26; i++)
			{
				if ((logicalDrives & (uint)(1 << i)) == 0)
				{
					continue;
				}
				string root = (char)(65 + i) + ":\\";
				int driveTypeW = (int)GetDriveTypeW(root);
				if (driveTypeW == 2 || driveTypeW == 3 || driveTypeW == 6)
				{
					StorageSignature.Volume item = new StorageSignature.Volume
					{
						Root = root,
						DriveType = driveTypeW,
						Label = "",
						FileSystem = ""
					};
					StringBuilder stringBuilder = new StringBuilder(261);
					StringBuilder stringBuilder2 = new StringBuilder(261);
					if (GetVolumeInformationW(root, stringBuilder, stringBuilder.Capacity, out var serial, out var _, out flags, stringBuilder2, stringBuilder2.Capacity))
					{
						item.Label = stringBuilder.ToString();
						item.FileSystem = stringBuilder2.ToString();
						item.Serial = serial;
					}
					if (GetDiskFreeSpaceExW(root, out var _, out var total, out var _))
					{
						item.TotalBytes = (long)total;
					}
					list.Add(item);
				}
			}
			return list;
		}
		finally
		{
			if (flag)
			{
				try
				{
					SetThreadErrorMode(old, out flags);
				}
				catch
				{
				}
			}
		}
	}

	public static void RaiseStorageLayoutChanged()
	{
		try
		{
			OnStorageLayoutChanged?.Invoke();
		}
		catch (Exception ex)
		{
			Diag.Silent("DeviceWatcher.LayoutChanged", ex);
		}
	}

	[DllImport("kernel32.dll")]
	private static extern uint GetLogicalDrives();

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern uint GetDriveTypeW(string root);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool GetVolumeInformationW(string root, StringBuilder name, int nameSize, out uint serial, out uint maxComp, out uint flags, StringBuilder fs, int fsSize);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool GetDiskFreeSpaceExW(string root, out ulong freeToCaller, out ulong total, out ulong totalFree);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetThreadErrorMode(uint mode, out uint old);

	[DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
	private static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

	[DllImport("cfgmgr32.dll", ExactSpelling = true)]
	private static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint devInst, uint flags);

	public static string ComputeGpuSignature()
	{
		Func<string> customGpuSignatureProvider = CustomGpuSignatureProvider;
		if (customGpuSignatureProvider != null)
		{
			try
			{
				return customGpuSignatureProvider() ?? string.Empty;
			}
			catch (Exception ex)
			{
				Diag.Silent("DeviceWatcher.CustomGpuSignature", ex);
				return Guid.NewGuid().ToString("N");
			}
		}
		try
		{
			List<string> list = new List<string>();
			using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum\\PCI", writable: false))
			{
				if (registryKey != null)
				{
					string[] subKeyNames = registryKey.GetSubKeyNames();
					foreach (string text in subKeyNames)
					{
						if (!text.StartsWith("VEN_", StringComparison.OrdinalIgnoreCase))
						{
							continue;
						}
						Match match = VenRx.Match(text);
						if (!match.Success || !uint.TryParse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result) || Array.IndexOf(TargetGpuVendors, result) < 0)
						{
							continue;
						}
						using RegistryKey registryKey2 = registryKey.OpenSubKey(text, writable: false);
						if (registryKey2 == null)
						{
							continue;
						}
						string[] subKeyNames2 = registryKey2.GetSubKeyNames();
						foreach (string text2 in subKeyNames2)
						{
							using RegistryKey registryKey3 = registryKey2.OpenSubKey(text2, writable: false);
							if (registryKey3 == null)
							{
								continue;
							}
							string a = (registryKey3.GetValue("Class") as string) ?? string.Empty;
							string a2 = (registryKey3.GetValue("ClassGUID") as string) ?? string.Empty;
							bool flag = string.Equals(a, "Display", StringComparison.OrdinalIgnoreCase) || string.Equals(a2, "{4d36e968-e325-11ce-bfc1-08002be10318}", StringComparison.OrdinalIgnoreCase);
							if (!flag && registryKey3.GetValue("HardwareID") is string[] array)
							{
								for (int k = 0; k < array.Length; k++)
								{
									if (DisplayClassCodeRx.IsMatch(array[k] ?? string.Empty))
									{
										flag = true;
										break;
									}
								}
							}
							if (flag)
							{
								string text3 = "PCI\\" + text + "\\" + text2;
								if (TryQueryDevNode(text3, out var status, out var problem))
								{
									string value = ((registryKey3.GetValue("Service") as string) ?? string.Empty).Trim();
									string value2 = ((registryKey3.GetValue("Driver") as string) ?? string.Empty).Trim();
									uint value3 = status & 0x400;
									list.Add($"{text3}|S={value3:X}|P={problem}|SVC={value}|DRV={value2}");
								}
							}
						}
					}
				}
			}
			if (list.Count > 0)
			{
				return GpuHotPlugLogic.BuildDisplaySignature(list);
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("DeviceWatcher.ComputeGpuSignature", ex2);
		}
		return "none";
	}

	private static bool TryQueryDevNode(string instanceId, out uint status, out uint problem)
	{
		status = 0u;
		problem = 0u;
		try
		{
			if (CM_Locate_DevNodeW(out var devInst, instanceId, 0u) == 13)
			{
				return false;
			}
			if (CM_Get_DevNode_Status(out var status2, out var problem2, devInst, 0u) == 0)
			{
				status = status2;
				problem = (((status2 & 0x400) != 0) ? problem2 : 0u);
			}
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("DeviceWatcher.CfgMgr32", ex);
			return true;
		}
	}
}
