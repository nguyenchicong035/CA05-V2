using System;
using System.Runtime.InteropServices;

namespace SysInfoWpf.Services;

internal static class HealthEnv
{
	private struct LASTINPUTINFO
	{
		public uint cbSize;

		public uint dwTime;
	}

	[DllImport("user32.dll")]
	private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

	[DllImport("shell32.dll")]
	private static extern int SHQueryUserNotificationState(out int state);

	public static double IdleSeconds()
	{
		try
		{
			LASTINPUTINFO plii = new LASTINPUTINFO
			{
				cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>()
			};
			if (!GetLastInputInfo(ref plii))
			{
				return 0.0;
			}
			return (double)((uint)Environment.TickCount - plii.dwTime) / 1000.0;
		}
		catch (Exception)
		{
			return 0.0;
		}
	}

	public static bool Busy()
	{
		try
		{
			if (SHQueryUserNotificationState(out var state) != 0)
			{
				return false;
			}
			return state == 1 || state == 2 || state == 3 || state == 4 || state == 6;
		}
		catch (Exception)
		{
			return false;
		}
	}
}
