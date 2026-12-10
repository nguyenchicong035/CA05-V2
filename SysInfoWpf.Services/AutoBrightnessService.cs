using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using SysInfoWpf.Services.Power;

namespace SysInfoWpf.Services;

public static class AutoBrightnessService
{
	[DllImport("powrprof.dll")]
	private static extern uint PowerGetActiveScheme(nint root, out nint scheme);

	[DllImport("powrprof.dll")]
	private static extern uint PowerSetActiveScheme(nint root, ref Guid scheme);

	[DllImport("powrprof.dll")]
	private static extern uint PowerReadACValueIndex(nint root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);

	[DllImport("powrprof.dll")]
	private static extern uint PowerReadDCValueIndex(nint root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);

	[DllImport("powrprof.dll")]
	private static extern uint PowerWriteACValueIndex(nint root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);

	[DllImport("powrprof.dll")]
	private static extern uint PowerWriteDCValueIndex(nint root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);

	[DllImport("kernel32.dll")]
	private static extern nint LocalFree(nint h);

	private static string Powercfg(string args)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo("powercfg.exe", args)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			if (process == null)
			{
				return null;
			}
			string text = ProcUtil.Read(process, 6000, out var _);
			if (!process.HasExited)
			{
				return null;
			}
			return (process.ExitCode == 0) ? text : null;
		}
		catch (Exception ex)
		{
			Diag.Silent("AutoBright.powercfg", ex);
			return null;
		}
	}

	private static Guid? ActiveScheme()
	{
		try
		{
			if (PowerGetActiveScheme(IntPtr.Zero, out var scheme) != 0 || scheme == IntPtr.Zero)
			{
				return null;
			}
			try
			{
				return Marshal.PtrToStructure<Guid>(scheme);
			}
			finally
			{
				LocalFree(scheme);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AutoBright.active", ex);
			return null;
		}
	}

	private static (int? Ac, int? Dc) ReadApi(Guid scheme)
	{
		Guid scheme2 = scheme;
		Guid sub = AutoBrightnessLogic.SubVideo;
		Guid setting = AutoBrightnessLogic.AdaptBright;
		uint value;
		uint value2;
		return AutoBrightnessLogic.FromApi(PowerReadACValueIndex(IntPtr.Zero, ref scheme2, ref sub, ref setting, out value), rcDc: PowerReadDCValueIndex(IntPtr.Zero, ref scheme2, ref sub, ref setting, out value2), ac: value, dc: value2);
	}

	public static bool? Read()
	{
		Guid? activeScheme = ActiveScheme();
		(int?, int?) shown = AutoBrightnessLogic.ParseIndices(Powercfg(AutoBrightnessLogic.QueryArgs(activeScheme)));
		(int?, int?) api = (null, null);
		if (activeScheme.HasValue)
		{
			Guid valueOrDefault = activeScheme.GetValueOrDefault();
			try
			{
				api = ReadApi(valueOrDefault);
			}
			catch (Exception ex)
			{
				Diag.Silent("AutoBright.readApi", ex);
			}
		}
		return AutoBrightnessLogic.IsOn(AutoBrightnessLogic.Pick(shown, api));
	}

	public static void Set(bool on)
	{
		Guid? guid = ActiveScheme();
		List<string> schemes = AutoBrightnessLogic.SchemeGuids(Powercfg("/l")).ToList();
		uint value = (on ? 1u : 0u);
		bool flag = guid.HasValue;
		foreach (Guid item in AutoBrightnessLogic.WriteTargets(schemes, guid))
		{
			Guid scheme;
			Guid guid2 = (scheme = item);
			Guid sub = AutoBrightnessLogic.SubVideo;
			Guid setting = AutoBrightnessLogic.AdaptBright;
			uint num = PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, value);
			uint num2 = PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, value);
			Guid? guid3 = guid;
			Guid guid4 = guid2;
			if (guid3.HasValue && guid3.GetValueOrDefault() == guid4 && (num != 0 || num2 != 0))
			{
				flag = false;
			}
		}
		Guid scheme2 = default;
		int num3;
		if (guid.HasValue)
		{
			scheme2 = guid.GetValueOrDefault();
			num3 = 1;
		}
		else
		{
			num3 = 0;
		}
		if (((uint)num3 & (flag ? 1u : 0u)) != 0 && PowerSetActiveScheme(IntPtr.Zero, ref scheme2) == 0 && AutoBrightnessLogic.IsOn(ReadApi(scheme2)) == on)
		{
			return;
		}
		foreach (string item2 in AutoBrightnessLogic.Commands(on, schemes))
		{
			if (Powercfg(item2) == null && item2.Contains("SCHEME_CURRENT"))
			{
				throw new InvalidOperationException("powercfg " + item2);
			}
		}
	}
}
