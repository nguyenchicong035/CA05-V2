using System;
using System.Runtime.InteropServices;

namespace SysInfoWpf.Services;

internal struct WindowsBatteryLevels
{
	public int Critical;

	public int Low;

	public int Saver;

	public static readonly WindowsBatteryLevels Defaults = new WindowsBatteryLevels
	{
		Critical = 5,
		Low = 10,
		Saver = 20
	};

	private static readonly object Gate = new object();

	private static WindowsBatteryLevels _cache = Defaults;

	private static long _cacheTick = -1L;

	private static readonly Guid SubBattery = new Guid("e73a048d-bf27-4f12-9731-8b2076e8891f");

	private static readonly Guid BattLow = new Guid("8183ba9a-e910-48da-8769-14ae6dc1170a");

	private static readonly Guid BattCritical = new Guid("9a66d8d7-4ff7-4ef9-b5a2-5a326ca2a469");

	private static readonly Guid SubEnergySaver = new Guid("de830923-a562-41af-a086-e3a2c6bad2da");

	private static readonly Guid EsBattThreshold = new Guid("e69653ca-cf7f-4f05-aa73-cb833fa90ad4");

	public static void InvalidateCache()
	{
		lock (Gate)
		{
			_cacheTick = -1L;
		}
	}

	[DllImport("powrprof.dll")]
	private static extern uint PowerGetActiveScheme(nint userRootPowerKey, out nint activePolicyGuid);

	[DllImport("powrprof.dll")]
	private static extern uint PowerReadDCValueIndex(nint rootPowerKey, ref Guid schemeGuid, ref Guid subGroupGuid, ref Guid settingGuid, out uint dcValueIndex);

	[DllImport("kernel32.dll")]
	private static extern nint LocalFree(nint hMem);

	public static WindowsBatteryLevels Get()
	{
		lock (Gate)
		{
			long tickCount = Environment.TickCount64;
			if (_cacheTick >= 0 && tickCount - _cacheTick < 60000)
			{
				return _cache;
			}
			_cache = Read();
			_cacheTick = tickCount;
			return _cache;
		}
	}

	private static WindowsBatteryLevels Read()
	{
		WindowsBatteryLevels defaults = Defaults;
		nint activePolicyGuid = IntPtr.Zero;
		try
		{
			if (PowerGetActiveScheme(IntPtr.Zero, out activePolicyGuid) != 0 || activePolicyGuid == IntPtr.Zero)
			{
				return defaults;
			}
			Guid schemeGuid = (Guid)Marshal.PtrToStructure(activePolicyGuid, typeof(Guid));
			Guid subGroupGuid = SubBattery;
			Guid subGroupGuid2 = SubEnergySaver;
			Guid settingGuid = BattLow;
			Guid settingGuid2 = BattCritical;
			Guid settingGuid3 = EsBattThreshold;
			if (PowerReadDCValueIndex(IntPtr.Zero, ref schemeGuid, ref subGroupGuid, ref settingGuid2, out var dcValueIndex) == 0 && dcValueIndex <= 100)
			{
				defaults.Critical = (int)dcValueIndex;
			}
			if (PowerReadDCValueIndex(IntPtr.Zero, ref schemeGuid, ref subGroupGuid, ref settingGuid, out dcValueIndex) == 0 && dcValueIndex <= 100)
			{
				defaults.Low = (int)dcValueIndex;
			}
			if (PowerReadDCValueIndex(IntPtr.Zero, ref schemeGuid, ref subGroupGuid2, ref settingGuid3, out dcValueIndex) == 0 && dcValueIndex <= 100)
			{
				defaults.Saver = (int)dcValueIndex;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("WindowsBatteryLevels.Read", ex);
			return Defaults;
		}
		finally
		{
			if (activePolicyGuid != IntPtr.Zero)
			{
				LocalFree(activePolicyGuid);
			}
		}
		if (defaults.Low < defaults.Critical)
		{
			defaults.Low = defaults.Critical;
		}
		if (defaults.Saver < defaults.Low)
		{
			defaults.Saver = defaults.Low;
		}
		if (defaults.Saver > 40)
		{
			defaults.Saver = 40;
		}
		return defaults;
	}
}
