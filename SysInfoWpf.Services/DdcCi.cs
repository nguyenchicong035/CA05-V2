using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

public static class DdcCi
{
	private struct RECT
	{
		public int L;

		public int T;

		public int R;

		public int B;
	}

	private delegate bool MonitorEnumProc(nint hMonitor, nint hdc, ref RECT rect, nint data);

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct MONITORINFOEX
	{
		public int cbSize;

		public RECT rcMonitor;

		public RECT rcWork;

		public uint dwFlags;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string szDevice;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct PHYSICAL_MONITOR
	{
		public nint hPhysicalMonitor;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string szPhysicalMonitorDescription;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct DISPLAY_DEVICE
	{
		public int cb;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string DeviceName;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string DeviceString;

		public int StateFlags;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string DeviceID;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string DeviceKey;
	}

	private const int TimeoutMs = 4000;

	public static List<DdcInfo> ReadAll()
	{
		try
		{
			Task<List<DdcInfo>> task = Task.Run((Func<List<DdcInfo>>)ReadAllCore);
			return task.Wait(4000) ? task.Result : new List<DdcInfo>();
		}
		catch (Exception ex)
		{
			Diag.Silent("DdcCi.ReadAll", ex);
			return new List<DdcInfo>();
		}
	}

	public static DdcInfo Match(IEnumerable<DdcInfo> all, string wmiInstance)
	{
		string text = NormPath(wmiInstance);
		if (text.Length == 0)
		{
			return null;
		}
		foreach (DdcInfo item in all)
		{
			if (item.DevicePath.Length > 0 && NormPath(item.DevicePath) == text)
			{
				return item;
			}
		}
		return null;
	}

	public static string NormPath(string s)
	{
		s = (s ?? "").Trim();
		if (s.StartsWith("\\\\?\\", StringComparison.Ordinal))
		{
			s = s.Substring(4);
		}
		int num = s.IndexOf("#{", StringComparison.Ordinal);
		if (num >= 0)
		{
			s = s.Substring(0, num);
		}
		s = s.Replace('#', '\\');
		s = Regex.Replace(s, "_\\d+$", "");
		return s.ToUpperInvariant();
	}

	public static void ParseCaps(string caps, DdcInfo d)
	{
		if (caps == null)
		{
			caps = "";
		}
		d.Model = Field(caps, "model");
		d.MccsVersion = Field(caps, "mccs_ver");
		d.Type = Field(caps, "type");
	}

	private static string Field(string caps, string name)
	{
		Match match = Regex.Match(caps, "(?i)(?<![a-z_])" + Regex.Escape(name) + "\\(([^()]*)\\)");
		if (!match.Success)
		{
			return "";
		}
		return match.Groups[1].Value.Trim();
	}

	private static List<DdcInfo> ReadAllCore()
	{
		List<DdcInfo> list = new List<DdcInfo>();
		EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(nint hMon, nint hdc, ref RECT r, nint data)
		{
			try
			{
				ReadMonitor(hMon, list);
			}
			catch (Exception ex)
			{
				Diag.Silent("DdcCi.Monitor", ex);
			}
			return true;
		}, IntPtr.Zero);
		return list;
	}

	private static void ReadMonitor(nint hMon, List<DdcInfo> list)
	{
		MONITORINFOEX mi = new MONITORINFOEX
		{
			cbSize = Marshal.SizeOf<MONITORINFOEX>()
		};
		if (!GetMonitorInfo(hMon, ref mi))
		{
			return;
		}
		string devicePath = DevicePathOf(mi.szDevice);
		if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out var count) || count == 0)
		{
			return;
		}
		PHYSICAL_MONITOR[] array = new PHYSICAL_MONITOR[count];
		if (!GetPhysicalMonitorsFromHMONITOR(hMon, count, array))
		{
			return;
		}
		try
		{
			PHYSICAL_MONITOR[] array2 = array;
			for (int i = 0; i < array2.Length; i++)
			{
				PHYSICAL_MONITOR pHYSICAL_MONITOR = array2[i];
				DdcInfo ddcInfo = new DdcInfo
				{
					DevicePath = devicePath
				};
				if (GetCapabilitiesStringLength(pHYSICAL_MONITOR.hPhysicalMonitor, out var len) && len > 1 && len < 16384)
				{
					StringBuilder stringBuilder = new StringBuilder((int)len);
					if (CapabilitiesRequestAndCapabilitiesReply(pHYSICAL_MONITOR.hPhysicalMonitor, stringBuilder, len))
					{
						ParseCaps(stringBuilder.ToString(), ddcInfo);
					}
				}
				if (GetVCPFeatureAndVCPFeatureReply(pHYSICAL_MONITOR.hPhysicalMonitor, 16, IntPtr.Zero, out var cur, out var max) && max != 0 && cur <= max)
				{
					ddcInfo.Brightness = (int)cur;
					ddcInfo.BrightnessMax = (int)max;
				}
				if (ddcInfo.Model.Length > 0 || ddcInfo.MccsVersion.Length > 0 || ddcInfo.Brightness >= 0)
				{
					list.Add(ddcInfo);
				}
			}
		}
		finally
		{
			DestroyPhysicalMonitors(count, array);
		}
	}

	private static string DevicePathOf(string adapterDevice)
	{
		DISPLAY_DEVICE dd = new DISPLAY_DEVICE
		{
			cb = Marshal.SizeOf<DISPLAY_DEVICE>()
		};
		for (uint num = 0u; EnumDisplayDevices(adapterDevice, num, ref dd, 1u); num++)
		{
			if ((dd.StateFlags & 1) != 0 && dd.DeviceID.Length > 0)
			{
				return dd.DeviceID;
			}
			dd.cb = Marshal.SizeOf<DISPLAY_DEVICE>();
		}
		return "";
	}

	[DllImport("user32.dll")]
	private static extern bool EnumDisplayMonitors(nint hdc, nint clip, MonitorEnumProc proc, nint data);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFOEX mi);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool EnumDisplayDevices(string device, uint devNum, ref DISPLAY_DEVICE dd, uint flags);

	[DllImport("dxva2.dll", SetLastError = true)]
	private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint hMonitor, out uint count);

	[DllImport("dxva2.dll", SetLastError = true)]
	private static extern bool GetPhysicalMonitorsFromHMONITOR(nint hMonitor, uint count, [Out] PHYSICAL_MONITOR[] arr);

	[DllImport("dxva2.dll", SetLastError = true)]
	private static extern bool DestroyPhysicalMonitors(uint count, PHYSICAL_MONITOR[] arr);

	[DllImport("dxva2.dll", SetLastError = true)]
	private static extern bool GetCapabilitiesStringLength(nint hMonitor, out uint len);

	[DllImport("dxva2.dll", CharSet = CharSet.Ansi, SetLastError = true)]
	private static extern bool CapabilitiesRequestAndCapabilitiesReply(nint hMonitor, StringBuilder caps, uint len);

	[DllImport("dxva2.dll", SetLastError = true)]
	private static extern bool GetVCPFeatureAndVCPFeatureReply(nint hMonitor, byte code, nint type, out uint cur, out uint max);
}
