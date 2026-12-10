using System;
using System.Runtime.InteropServices;

namespace SysInfoWpf.Services.Uninstall;

internal static class RestorePointNative
{
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
	private struct RESTOREPOINTINFOW
	{
		public int dwEventType;

		public int dwRestorePtType;

		public long llSequenceNumber;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
		public string szDescription;
	}

	[StructLayout(LayoutKind.Sequential, Pack = 1)]
	private struct STATEMGRSTATUS
	{
		public int nStatus;

		public long llSequenceNumber;
	}

	public enum Result
	{
		Created,
		Disabled,
		Failed
	}

	private const int BEGIN_SYSTEM_CHANGE = 100;

	private const int END_SYSTEM_CHANGE = 101;

	private const int APPLICATION_UNINSTALL = 1;

	[DllImport("srclient.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool SRSetRestorePointW(ref RESTOREPOINTINFOW info, out STATEMGRSTATUS status);

	public static Result Create(string description)
	{
		try
		{
			RESTOREPOINTINFOW info = new RESTOREPOINTINFOW
			{
				dwEventType = 100,
				dwRestorePtType = 1,
				szDescription = Trim(description)
			};
			if (!SRSetRestorePointW(ref info, out var status))
			{
				Diag.Log("Uninstall", "Warn", "SRSetRestorePoint tra " + status.nStatus);
				return (status.nStatus == 1058) ? Result.Disabled : Result.Failed;
			}
			RESTOREPOINTINFOW info2 = new RESTOREPOINTINFOW
			{
				dwEventType = 101,
				dwRestorePtType = 1,
				llSequenceNumber = status.llSequenceNumber,
				szDescription = ""
			};
			SRSetRestorePointW(ref info2, out var _);
			return Result.Created;
		}
		catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
		{
			return Result.Disabled;
		}
		catch (Exception ex2)
		{
			Diag.Log("Uninstall", "Warn", "SRSetRestorePoint", ex2);
			return Result.Failed;
		}
	}

	private static string Trim(string s)
	{
		if (s == null)
		{
			s = "CA05";
		}
		if (s.Length <= 250)
		{
			return s;
		}
		return s.Substring(0, 250);
	}
}
