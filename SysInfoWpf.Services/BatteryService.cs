using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services;

public static class BatteryService
{
	private struct SYSTEM_POWER_STATUS
	{
		public byte ACLineStatus;

		public byte BatteryFlag;

		public byte BatteryLifePercent;

		public byte SystemStatusFlag;

		public uint BatteryLifeTime;

		public uint BatteryFullLifeTime;
	}

	private struct SP_DEVICE_INTERFACE_DATA
	{
		public int cbSize;

		public Guid InterfaceClassGuid;

		public int Flags;

		public nint Reserved;
	}

	private static readonly object Gate = new object();

	private static volatile BatterySnapshot _latest;

	private static string[] _paths;

	private static DateTime _pathsAt = DateTime.MinValue;

	private static readonly Dictionary<string, BatteryStaticInfo> _static = new Dictionary<string, BatteryStaticInfo>();

	private static volatile bool _cacheDirty;

	private const int StaticTtlSeconds = 60;

	private const int NoBatteryRescanSeconds = 10;

	private const int BrokenPathRescanSeconds = 5;

	private static readonly Guid GuidDeviceBattery = new Guid("72631e54-78a4-11d0-bcf7-00aa00b7b32a");

	private const uint GENERIC_READ = 2147483648u;

	private const uint GENERIC_WRITE = 1073741824u;

	private const uint FILE_SHARE_READ = 1u;

	private const uint FILE_SHARE_WRITE = 2u;

	private const uint OPEN_EXISTING = 3u;

	private const uint FILE_ATTRIBUTE_NORMAL = 128u;

	private const uint DIGCF_PRESENT = 2u;

	private const uint DIGCF_DEVICEINTERFACE = 16u;

	private const uint IOCTL_BATTERY_QUERY_TAG = 2703424u;

	private const uint IOCTL_BATTERY_QUERY_INFORMATION = 2703428u;

	private const uint IOCTL_BATTERY_QUERY_STATUS = 2703436u;

	private const int BatteryInformation = 0;

	private const int BatteryDeviceName = 4;

	private const int BatteryManufactureName = 6;

	private const int BatteryUniqueID = 7;

	private const int BatterySerialNumber = 8;

	private const uint BATTERY_CAPACITY_RELATIVE = 1073741824u;

	private const uint BATTERY_UNKNOWN = uint.MaxValue;

	private const int BATTERY_UNKNOWN_RATE = int.MinValue;

	private static readonly object PlanLock = new object();

	private static Guid _planGuid = Guid.Empty;

	private static string _planName = "";

	private static readonly Guid GuidAcDcPowerSource = new Guid("5d3e9a59-e9d5-4b00-a6bd-ff34ff516548");

	private static readonly Guid GuidBatteryPercentageRemaining = new Guid("a7ad8041-b45a-4cae-87a3-eecbb468a9e1");

	public static BatterySnapshot Latest => _latest;

	public static void InvalidateCache()
	{
		_cacheDirty = true;
	}

	public static BatterySnapshot Read(bool refreshStatic = false)
	{
		lock (Gate)
		{
			if (_cacheDirty)
			{
				_cacheDirty = false;
				_paths = null;
				_static.Clear();
			}
			BatterySnapshot batterySnapshot = new BatterySnapshot
			{
				TakenUtc = DateTime.UtcNow
			};
			try
			{
				ReadWin32(batterySnapshot);
			}
			catch (Exception ex)
			{
				Diag.Silent("GetSystemPowerStatus", ex);
			}
			try
			{
				ReadIoctl(batterySnapshot, refreshStatic);
			}
			catch (Exception ex2)
			{
				Diag.Silent("Battery IOCTL", ex2);
			}
			try
			{
				batterySnapshot.PowerPlan = ActivePowerPlan();
			}
			catch (Exception ex3)
			{
				Diag.Silent("PowerGetActiveScheme", ex3);
			}
			batterySnapshot.Finish();
			_latest = batterySnapshot;
			return batterySnapshot;
		}
	}

	public static Task<BatterySnapshot> ReadAsync(bool refreshStatic = false)
	{
		return Task.Run(() => Read(refreshStatic));
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

	private static void ReadWin32(BatterySnapshot s)
	{
		if (GetSystemPowerStatus(out var status))
		{
			s.HavePowerStatus = true;
			s.AcLine = ((status.ACLineStatus == 0 || status.ACLineStatus == 1) ? status.ACLineStatus : byte.MaxValue);
			s.BatteryFlag = status.BatteryFlag;
			s.Percent = ((status.BatteryLifePercent <= 100) ? status.BatteryLifePercent : (-1));
			s.LifeSeconds = ((status.BatteryLifeTime == uint.MaxValue) ? (-1) : ((int)Math.Min(status.BatteryLifeTime, 2147483647u)));
		}
	}

	[DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint SetupDiGetClassDevs(ref Guid classGuid, string enumerator, nint hwndParent, uint flags);

	[DllImport("setupapi.dll", SetLastError = true)]
	private static extern bool SetupDiEnumDeviceInterfaces(nint devInfo, nint devInfoData, ref Guid interfaceClassGuid, uint index, ref SP_DEVICE_INTERFACE_DATA data);

	[DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool SetupDiGetDeviceInterfaceDetail(nint devInfo, ref SP_DEVICE_INTERFACE_DATA data, nint detail, uint detailSize, out uint requiredSize, nint devInfoData);

	[DllImport("setupapi.dll", SetLastError = true)]
	private static extern bool SetupDiDestroyDeviceInfoList(nint devInfo);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string fileName, uint access, uint share, nint security, uint disposition, uint flags, nint template);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int returned, nint overlapped);

	private static string[] EnumPaths()
	{
		List<string> list = new List<string>();
		Guid classGuid = GuidDeviceBattery;
		nint num = SetupDiGetClassDevs(ref classGuid, null, IntPtr.Zero, 18u);
		if (num == IntPtr.Zero || num == new IntPtr(-1))
		{
			return new string[0];
		}
		try
		{
			for (uint num2 = 0u; num2 < 16; num2++)
			{
				SP_DEVICE_INTERFACE_DATA data = new SP_DEVICE_INTERFACE_DATA
				{
					cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>()
				};
				if (!SetupDiEnumDeviceInterfaces(num, IntPtr.Zero, ref classGuid, num2, ref data))
				{
					break;
				}
				SetupDiGetDeviceInterfaceDetail(num, ref data, IntPtr.Zero, 0u, out var requiredSize, IntPtr.Zero);
				if (requiredSize == 0)
				{
					continue;
				}
				nint num3 = Marshal.AllocHGlobal((int)requiredSize);
				try
				{
					Marshal.WriteInt32(num3, (IntPtr.Size == 8) ? 8 : 6);
					if (SetupDiGetDeviceInterfaceDetail(num, ref data, num3, requiredSize, out var _, IntPtr.Zero))
					{
						string text = Marshal.PtrToStringUni(IntPtr.Add(num3, 4));
						if (!string.IsNullOrEmpty(text))
						{
							list.Add(text);
						}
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
		return list.ToArray();
	}

	private static byte[] Ioctl(SafeFileHandle h, uint code, byte[] input, int outSize, out int got)
	{
		byte[] array = new byte[outSize];
		if (!DeviceIoControl(h, code, input, input?.Length ?? 0, array, outSize, out got, IntPtr.Zero))
		{
			return null;
		}
		return array;
	}

	private static byte[] QueryInput(uint tag, int level)
	{
		byte[] array = new byte[12];
		BitConverter.GetBytes(tag).CopyTo(array, 0);
		BitConverter.GetBytes(level).CopyTo(array, 4);
		return array;
	}

	private static byte[] WaitInput(uint tag)
	{
		byte[] array = new byte[20];
		BitConverter.GetBytes(tag).CopyTo(array, 0);
		return array;
	}

	private static string QueryString(SafeFileHandle h, uint tag, int level)
	{
		byte[] array = Ioctl(h, 2703428u, QueryInput(tag, level), 512, out var got);
		if (array == null || got < 2)
		{
			return "";
		}
		return Encoding.Unicode.GetString(array, 0, got & -2).Replace("\0", "").Trim();
	}

	private static BatteryStaticInfo ReadStaticInfo(SafeFileHandle h, uint tag)
	{
		BatteryStaticInfo batteryStaticInfo = new BatteryStaticInfo
		{
			Tag = tag
		};
		byte[] array = Ioctl(h, 2703428u, QueryInput(tag, 0), 36, out var got);
		if (array != null && got >= 36)
		{
			uint num = BitConverter.ToUInt32(array, 0);
			batteryStaticInfo.Relative = (num & 0x40000000) != 0;
			batteryStaticInfo.Chemistry = Encoding.ASCII.GetString(array, 8, 4).Replace("\0", "").Trim();
			uint num2 = BitConverter.ToUInt32(array, 12);
			uint num3 = BitConverter.ToUInt32(array, 16);
			batteryStaticInfo.Designed = ((num2 <= 1000000) ? num2 : 0);
			batteryStaticInfo.FullCharged = ((num3 <= 1000000) ? num3 : 0);
			uint num4 = BitConverter.ToUInt32(array, 32);
			batteryStaticInfo.Cycle = ((num4 <= 100000) ? num4 : 0);
		}
		batteryStaticInfo.DeviceName = QueryString(h, tag, 4);
		batteryStaticInfo.Manufacturer = QueryString(h, tag, 6);
		batteryStaticInfo.Serial = QueryString(h, tag, 8);
		batteryStaticInfo.UniqueId = QueryString(h, tag, 7);
		return batteryStaticInfo;
	}

	private static BatteryReading Compose(BatteryStaticInfo si)
	{
		return new BatteryReading
		{
			Tag = si.Tag,
			DeviceName = si.DeviceName,
			Manufacturer = si.Manufacturer,
			Serial = si.Serial,
			UniqueId = si.UniqueId,
			Chemistry = si.Chemistry,
			Designed = si.Designed,
			FullCharged = si.FullCharged,
			Cycle = si.Cycle,
			Relative = si.Relative
		};
	}

	private static BatteryReading QueryStatus(SafeFileHandle h, BatteryStaticInfo si)
	{
		byte[] array = Ioctl(h, 2703436u, WaitInput(si.Tag), 16, out var got);
		if (array == null || got < 16)
		{
			return null;
		}
		BatteryReading batteryReading = Compose(si);
		batteryReading.PowerState = BitConverter.ToUInt32(array, 0);
		uint num = BitConverter.ToUInt32(array, 4);
		uint num2 = BitConverter.ToUInt32(array, 8);
		int num3 = BitConverter.ToInt32(array, 12);
		batteryReading.Capacity = ((num == uint.MaxValue) ? (-1L) : ((long)num));
		batteryReading.VoltageMV = ((num2 == uint.MaxValue || num2 == 0 || num2 > 100000) ? (-1) : ((int)num2));
		batteryReading.RateKnown = num3 != int.MinValue;
		batteryReading.RateMW = (batteryReading.RateKnown ? num3 : 0);
		if (batteryReading.RateKnown && (batteryReading.PowerState & 6) == 0)
		{
			batteryReading.PowerState |= (uint)((num3 < 0) ? 2 : ((num3 > 0) ? 4 : 0));
		}
		return batteryReading;
	}

	private static BatteryReading ReadOne(string path, bool refreshStatic)
	{
		using SafeFileHandle safeFileHandle = CreateFile(path, 3221225472u, 3u, IntPtr.Zero, 3u, 128u, IntPtr.Zero);
		if (safeFileHandle == null || safeFileHandle.IsInvalid)
		{
			_static.Remove(path);
			return null;
		}
		_static.TryGetValue(path, out var value);
		if (!((value == null) | refreshStatic) && !((DateTime.UtcNow - value.At).TotalSeconds > 60.0))
		{
			BatteryReading batteryReading = QueryStatus(safeFileHandle, value);
			if (batteryReading != null)
			{
				return batteryReading;
			}
		}
		byte[] array = Ioctl(safeFileHandle, 2703424u, BitConverter.GetBytes(0u), 4, out var _);
		uint num = ((array != null) ? BitConverter.ToUInt32(array, 0) : 0u);
		if (num == 0)
		{
			_static.Remove(path);
			return null;
		}
		value = ReadStaticInfo(safeFileHandle, num);
		_static[path] = value;
		return QueryStatus(safeFileHandle, value) ?? Compose(value);
	}

	private static List<BatteryReading> ReadAll(string[] paths, bool refreshStatic)
	{
		List<BatteryReading> list = new List<BatteryReading>();
		foreach (string text in paths)
		{
			try
			{
				BatteryReading batteryReading = ReadOne(text, refreshStatic);
				if (batteryReading != null)
				{
					list.Add(batteryReading);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("Battery IOCTL " + text, ex);
			}
		}
		return list;
	}

	private static void ReadIoctl(BatterySnapshot s, bool refreshStatic)
	{
		DateTime utcNow = DateTime.UtcNow;
		if (_paths == null || (_paths.Length == 0 && (utcNow - _pathsAt).TotalSeconds > 10.0))
		{
			_paths = EnumPaths();
			_pathsAt = utcNow;
			_static.Clear();
		}
		List<BatteryReading> list = ReadAll(_paths, refreshStatic);
		if (list.Count == 0 && _paths.Length != 0 && (utcNow - _pathsAt).TotalSeconds > 5.0)
		{
			_paths = EnumPaths();
			_pathsAt = utcNow;
			_static.Clear();
			list = ReadAll(_paths, refreshStatic: true);
		}
		if (list.Count != 0)
		{
			AggregateReadings(s, list, _paths.Length);
		}
	}

	internal static void AggregateReadings(BatterySnapshot s, List<BatteryReading> list, int expectedCount = -1)
	{
		if (list.Count == 0)
		{
			return;
		}
		bool flag = (expectedCount < 0 || list.Count == expectedCount) && list.All((BatteryReading x) => !x.Relative);
		s.IoctlOk = true;
		s.BatteryCount = list.Count;
		s.DeviceName = Join((BatteryReading x) => x.DeviceName, " + ");
		s.Manufacturer = Join((BatteryReading x) => x.Manufacturer, " + ");
		s.Serial = Join((BatteryReading x) => x.Serial, " / ");
		s.UniqueId = Join((BatteryReading x) => x.UniqueId, " / ");
		s.ChemistryCode = list.Select((BatteryReading x) => x.Chemistry).FirstOrDefault((string x) => x.Length > 0) ?? "";
		s.CapacityRelative = list.Any((BatteryReading x) => x.Relative);
		s.DesignedMWh = ((flag && list.All((BatteryReading x) => x.Designed > 0)) ? list.Sum((BatteryReading x) => x.Designed) : 0);
		s.FullChargedMWh = ((flag && list.All((BatteryReading x) => x.FullCharged > 0)) ? list.Sum((BatteryReading x) => x.FullCharged) : 0);
		List<BatteryReading> list2 = list.Where((BatteryReading x) => !x.Relative && x.Capacity >= 0).ToList();
		s.CapacityMWh = ((flag && list2.Count == list.Count) ? list2.Sum((BatteryReading x) => x.Capacity) : (-1));
		s.CycleCount = list.Max((BatteryReading x) => x.Cycle);
		s.VoltageMV = list.Select((BatteryReading x) => x.VoltageMV).FirstOrDefault((int v) => v > 0);
		if (s.VoltageMV == 0)
		{
			s.VoltageMV = -1;
		}
		s.RateKnown = flag && list.All((BatteryReading x) => x.RateKnown);
		long num = (s.RateKnown ? list.Sum((BatteryReading x) => ((x.PowerState & 2) == 0) ? (((x.PowerState & 4) == 0) ? x.RateMW : Math.Abs(x.RateMW)) : (-Math.Abs(x.RateMW))) : 0);
		s.RateMW = Math.Abs(num);
		foreach (BatteryReading item in list)
		{
			s.IoctlPowerState |= item.PowerState;
		}
		if (s.RateKnown)
		{
			s.IoctlPowerState = (s.IoctlPowerState & 0xFFFFFFF9u) | (uint)((num < 0) ? 2 : ((num > 0) ? 4 : 0));
		}
		string Join(Func<BatteryReading, string> f, string sep)
		{
			return string.Join(sep, (from x in list.Select(f)
				where x.Length > 0
				select x).Distinct());
		}
	}

	public static string ChemistryName(string code)
	{
		if (string.IsNullOrWhiteSpace(code))
		{
			return "";
		}
		string text = code.Trim();
		string text2 = text.ToUpperInvariant();
		if (text2 != null)
		{
			int length = text2.Length;
			string text3;
			if (length != 3)
			{
				if (length != 4)
				{
					goto IL_012c;
				}
				char c = text2[2];
				if ((uint)c <= 67u)
				{
					if (c != 'A')
					{
						if (c != 'C' || !(text2 == "NICD"))
						{
							goto IL_012c;
						}
						text3 = "Nickel-Cadmium";
					}
					else
					{
						if (!(text2 == "PBAC"))
						{
							goto IL_012c;
						}
						text3 = "Lead Acid";
					}
				}
				else if (c != 'M')
				{
					if (c != 'O')
					{
						if (c != 'Z' || !(text2 == "NIZN"))
						{
							goto IL_012c;
						}
						text3 = "Nickel-Zinc";
					}
					else
					{
						if (!(text2 == "LION"))
						{
							goto IL_012c;
						}
						text3 = "Lithium-ion";
					}
				}
				else
				{
					if (!(text2 == "NIMH"))
					{
						goto IL_012c;
					}
					text3 = "Nickel-Metal Hydride";
				}
			}
			else
			{
				char c = text2[0];
				if (c != 'L')
				{
					if (c != 'R' || !(text2 == "RAM"))
					{
						goto IL_012c;
					}
					text3 = "Rechargeable Alkaline-Manganese";
				}
				else
				{
					if (!(text2 == "LIP"))
					{
						goto IL_012c;
					}
					text3 = "Lithium-ion Polymer";
				}
			}
			return text + " / " + text3;
		}
		goto IL_012c;
		IL_012c:
		return text;
	}

	[DllImport("powrprof.dll")]
	private static extern uint PowerGetActiveScheme(nint userRootPowerKey, out nint activePolicyGuid);

	[DllImport("powrprof.dll")]
	private static extern uint PowerReadFriendlyName(nint rootPowerKey, ref Guid schemeGuid, nint subGroupGuid, nint settingGuid, nint buffer, ref uint bufferSize);

	[DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
	private static extern int SHLoadIndirectString(string source, StringBuilder outBuf, uint outBufSize, nint reserved);

	[DllImport("kernel32.dll")]
	private static extern nint LocalFree(nint mem);

	public static string LocalizePlanName(string name)
	{
		string text = (name ?? "").Trim();
		if (LanguageManager.IsEnglish || text.Length == 0)
		{
			return text;
		}
		return text.ToLowerInvariant() switch
		{
			"balanced" => "Cân bằng", 
			"high performance" => "Hiệu suất cao", 
			"power saver" => "Tiết kiệm điện", 
			"ultimate performance" => "Hiệu suất tối đa", 
			_ => text, 
		};
	}

	public static string ActivePowerPlan()
	{
		nint activePolicyGuid = IntPtr.Zero;
		try
		{
			if (PowerGetActiveScheme(IntPtr.Zero, out activePolicyGuid) != 0 || activePolicyGuid == IntPtr.Zero)
			{
				return "";
			}
			Guid schemeGuid = Marshal.PtrToStructure<Guid>(activePolicyGuid);
			lock (PlanLock)
			{
				if (schemeGuid == _planGuid && _planName.Length > 0)
				{
					return _planName;
				}
			}
			uint bufferSize = 0u;
			PowerReadFriendlyName(IntPtr.Zero, ref schemeGuid, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ref bufferSize);
			if (bufferSize == 0 || bufferSize > 4096)
			{
				return "";
			}
			nint num = Marshal.AllocHGlobal((int)bufferSize);
			try
			{
				if (PowerReadFriendlyName(IntPtr.Zero, ref schemeGuid, IntPtr.Zero, IntPtr.Zero, num, ref bufferSize) != 0)
				{
					return "";
				}
				string text = (Marshal.PtrToStringUni(num) ?? "").Trim();
				if (text.StartsWith("@", StringComparison.Ordinal))
				{
					StringBuilder stringBuilder = new StringBuilder(256);
					if (SHLoadIndirectString(text, stringBuilder, (uint)stringBuilder.Capacity, IntPtr.Zero) == 0)
					{
						text = stringBuilder.ToString().Trim();
					}
				}
				text = LocalizePlanName(text);
				if (text.Length > 0)
				{
					lock (PlanLock)
					{
						_planGuid = schemeGuid;
						_planName = text;
					}
				}
				return text;
			}
			finally
			{
				Marshal.FreeHGlobal(num);
			}
		}
		finally
		{
			if (activePolicyGuid != IntPtr.Zero)
			{
				LocalFree(activePolicyGuid);
			}
		}
	}

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint RegisterPowerSettingNotification(nint recipient, ref Guid powerSettingGuid, int flags);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool UnregisterPowerSettingNotification(nint handle);

	public static bool IsAcDcSetting(nint lParam)
	{
		try
		{
			return lParam != IntPtr.Zero && Marshal.PtrToStructure<Guid>(lParam) == GuidAcDcPowerSource;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static nint[] RegisterPowerNotifications(nint hwnd)
	{
		List<nint> list = new List<nint>();
		Guid[] array = new Guid[2] { GuidAcDcPowerSource, GuidBatteryPercentageRemaining };
		foreach (Guid guid in array)
		{
			try
			{
				Guid powerSettingGuid = guid;
				nint num = RegisterPowerSettingNotification(hwnd, ref powerSettingGuid, 0);
				if (num != IntPtr.Zero)
				{
					list.Add(num);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("RegisterPowerSettingNotification", ex);
			}
		}
		return list.ToArray();
	}

	public static void UnregisterPowerNotifications(nint[] handles)
	{
		if (handles == null)
		{
			return;
		}
		foreach (nint num in handles)
		{
			try
			{
				if (num != IntPtr.Zero)
				{
					UnregisterPowerSettingNotification(num);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("UnregisterPowerSettingNotification", ex);
			}
		}
	}
}
