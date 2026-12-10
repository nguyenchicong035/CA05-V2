using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services;

internal sealed class InstallerProcessTree : IDisposable
{
	private sealed class SafeJobHandle : SafeHandleZeroOrMinusOneIsInvalid
	{
		public SafeJobHandle()
			: base(ownsHandle: true)
		{
		}

		protected override bool ReleaseHandle()
		{
			return CloseHandle(handle);
		}
	}

	private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
	{
		public long PerProcessUserTimeLimit;

		public long PerJobUserTimeLimit;

		public uint LimitFlags;

		public nuint MinimumWorkingSetSize;

		public nuint MaximumWorkingSetSize;

		public uint ActiveProcessLimit;

		public nuint Affinity;

		public uint PriorityClass;

		public uint SchedulingClass;
	}

	private struct IO_COUNTERS
	{
		public ulong ReadOperationCount;

		public ulong WriteOperationCount;

		public ulong OtherOperationCount;

		public ulong ReadTransferCount;

		public ulong WriteTransferCount;

		public ulong OtherTransferCount;
	}

	private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
	{
		public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;

		public IO_COUNTERS IoInfo;

		public nuint ProcessMemoryLimit;

		public nuint JobMemoryLimit;

		public nuint PeakProcessMemoryUsed;

		public nuint PeakJobMemoryUsed;
	}

	private readonly SafeJobHandle _job;

	private const int JobObjectBasicProcessIdList = 3;

	private const int JobObjectExtendedLimitInformation = 9;

	private const uint JOB_OBJECT_LIMIT_BREAKAWAY_OK = 2048u;

	private InstallerProcessTree(SafeJobHandle job)
	{
		_job = job;
	}

	public static InstallerProcessTree TryCreate()
	{
		try
		{
			SafeJobHandle safeJobHandle = CreateJobObjectW(IntPtr.Zero, null);
			if (safeJobHandle == null || safeJobHandle.IsInvalid)
			{
				safeJobHandle?.Dispose();
				return null;
			}
			JOBOBJECT_EXTENDED_LIMIT_INFORMATION structure = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION
			{
				BasicLimitInformation = 
				{
					LimitFlags = 2048u
				}
			};
			int num = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
			nint num2 = Marshal.AllocHGlobal(num);
			try
			{
				Marshal.StructureToPtr(structure, num2, fDeleteOld: false);
				SetInformationJobObject(safeJobHandle, 9, num2, (uint)num);
			}
			finally
			{
				Marshal.FreeHGlobal(num2);
			}
			return new InstallerProcessTree(safeJobHandle);
		}
		catch (Exception ex) when ((ex is DllNotFoundException || ex is EntryPointNotFoundException) ? true : false)
		{
			return null;
		}
	}

	public bool Assign(nint hProcess)
	{
		if (_job.IsClosed || _job.IsInvalid || hProcess == IntPtr.Zero)
		{
			return false;
		}
		return AssignProcessToJobObject(_job, hProcess);
	}

	public IReadOnlyList<string> Alive()
	{
		List<string> list = new List<string>();
		if (_job.IsClosed || _job.IsInvalid)
		{
			return list;
		}
		int num = 8 + IntPtr.Size * 1024;
		nint num2 = Marshal.AllocHGlobal(num);
		try
		{
			if (!QueryInformationJobObject(_job, 3, num2, (uint)num, IntPtr.Zero))
			{
				return list;
			}
			int num3 = Math.Min(1024, Marshal.ReadInt32(num2, 4));
			for (int i = 0; i < num3; i++)
			{
				int processId = (int)Marshal.ReadIntPtr(num2, 8 + i * IntPtr.Size);
				string text;
				try
				{
					using Process process = Process.GetProcessById(processId);
					if (process.HasExited)
					{
						continue;
					}
					text = process.ProcessName;
					goto IL_00c4;
				}
				catch (ArgumentException)
				{
				}
				catch (Exception)
				{
					text = "pid " + processId;
					goto IL_00c4;
				}
				continue;
				IL_00c4:
				if (!string.Equals(text, "conhost", StringComparison.OrdinalIgnoreCase))
				{
					list.Add(text);
				}
			}
		}
		catch (Exception ex3)
		{
			Diag.Silent("InstallerProcessTree.Alive", ex3);
		}
		finally
		{
			Marshal.FreeHGlobal(num2);
		}
		return list;
	}

	public int AliveCount()
	{
		return Alive().Count;
	}

	public void Dispose()
	{
		_job.Dispose();
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeJobHandle CreateJobObjectW(nint lpJobAttributes, string lpName);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetInformationJobObject(SafeJobHandle hJob, int infoClass, nint info, uint len);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool AssignProcessToJobObject(SafeJobHandle hJob, nint hProcess);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool QueryInformationJobObject(SafeJobHandle hJob, int infoClass, nint info, uint len, nint retLen);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint h);
}
