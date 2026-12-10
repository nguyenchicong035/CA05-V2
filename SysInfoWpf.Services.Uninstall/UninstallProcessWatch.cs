using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace SysInfoWpf.Services.Uninstall;

internal sealed class UninstallProcessWatch
{
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct PROCESSENTRY32W
	{
		public uint dwSize;

		public uint cntUsage;

		public uint th32ProcessID;

		public nint th32DefaultHeapID;

		public uint th32ModuleID;

		public uint cntThreads;

		public uint th32ParentProcessID;

		public int pcPriClassBase;

		public uint dwFlags;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
		public string szExeFile;
	}

	private readonly HashSet<int> _baseline;

	private readonly HashSet<int> _tracked = new HashSet<int>();

	private readonly string[] _temp;

	private readonly int _self = Environment.ProcessId;

	private UninstallProcessWatch(HashSet<int> baseline, string[] temp)
	{
		_baseline = baseline;
		_temp = temp;
	}

	public static UninstallProcessWatch TryCreate()
	{
		try
		{
			List<ProcInfo> list = Snapshot(fullPath: false);
			if (list.Count == 0)
			{
				return null;
			}
			string[] temp = (from t in new string[2]
				{
					Path.GetTempPath(),
					Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp")
				}
				select t.TrimEnd('\\') into t
				where t.Length > 3
				select t).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
			return new UninstallProcessWatch(new HashSet<int>(list.Select((ProcInfo p) => p.Pid)), temp);
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallProcessWatch.Create", ex);
			return null;
		}
	}

	public void Root(int pid)
	{
		lock (_tracked)
		{
			_tracked.Add(pid);
		}
	}

	public void Poll()
	{
		try
		{
			List<ProcInfo> procs = Snapshot(fullPath: false);
			lock (_tracked)
			{
				ProcessWatchLogic.Grow(procs, _tracked);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallProcessWatch.Poll", ex);
		}
	}

	public bool AnyRunning()
	{
		try
		{
			List<ProcInfo> procs = Snapshot(fullPath: true, _baseline);
			lock (_tracked)
			{
				return ProcessWatchLogic.AnyWaitable(procs, _tracked, _baseline, _temp, _self);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallProcessWatch.Any", ex);
			return false;
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint CreateToolhelp32Snapshot(uint flags, uint pid);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool Process32FirstW(nint snap, ref PROCESSENTRY32W e);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool Process32NextW(nint snap, ref PROCESSENTRY32W e);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool CloseHandle(nint h);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint OpenProcess(uint access, bool inherit, int pid);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool QueryFullProcessImageNameW(nint h, int flags, StringBuilder buf, ref int size);

	private static List<ProcInfo> Snapshot(bool fullPath, ISet<int> baseline = null)
	{
		List<ProcInfo> list = new List<ProcInfo>();
		nint num = CreateToolhelp32Snapshot(2u, 0u);
		if (num == IntPtr.Zero || num == new IntPtr(-1))
		{
			return list;
		}
		try
		{
			PROCESSENTRY32W e = new PROCESSENTRY32W
			{
				dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>()
			};
			if (!Process32FirstW(num, ref e))
			{
				return list;
			}
			do
			{
				int th32ProcessID = (int)e.th32ProcessID;
				string text = e.szExeFile ?? "";
				if (fullPath && (baseline == null || !baseline.Contains(th32ProcessID)))
				{
					string text2 = ImagePath(th32ProcessID);
					text = ((text2 != null && text2.Length > 0) ? text2 : text);
				}
				list.Add(new ProcInfo(th32ProcessID, (int)e.th32ParentProcessID, text));
			}
			while (Process32NextW(num, ref e));
			return list;
		}
		finally
		{
			CloseHandle(num);
		}
	}

	private static string ImagePath(int pid)
	{
		nint num = OpenProcess(4096u, inherit: false, pid);
		if (num == IntPtr.Zero)
		{
			return "";
		}
		try
		{
			StringBuilder stringBuilder = new StringBuilder(1024);
			int size = stringBuilder.Capacity;
			return QueryFullProcessImageNameW(num, 0, stringBuilder, ref size) ? stringBuilder.ToString() : "";
		}
		finally
		{
			CloseHandle(num);
		}
	}
}
