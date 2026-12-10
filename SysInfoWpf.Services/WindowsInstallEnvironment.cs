using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services;

public sealed class WindowsInstallEnvironment : IInstallEnvironment
{
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct PROCESSENTRY32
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

	public bool MsiBusy()
	{
		if (!Mutex.TryOpenExisting("Global\\_MSIExecute", out Mutex result))
		{
			return false;
		}
		result.Dispose();
		return true;
	}

	public bool RebootPending()
	{
		return RebootPendingNow();
	}

	public static bool RebootPendingNow()
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using (RegistryKey registryKey2 = registryKey.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager"))
			{
				if (registryKey2?.GetValue("PendingFileRenameOperations") is string[] array && array.Length != 0)
				{
					return true;
				}
			}
			using (RegistryKey registryKey3 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Component Based Servicing\\RebootPending"))
			{
				if (registryKey3 != null)
				{
					return true;
				}
			}
			using RegistryKey registryKey4 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\WindowsUpdate\\Auto Update\\RebootRequired");
			if (registryKey4 != null)
			{
				return true;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallEnv.reboot", ex);
		}
		return false;
	}

	public long LogBytes(string logPath)
	{
		try
		{
			string directoryName = Path.GetDirectoryName(logPath);
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(logPath);
			if (directoryName == null || !Directory.Exists(directoryName))
			{
				return 0L;
			}
			long num = 0L;
			foreach (FileInfo item in new DirectoryInfo(directoryName).EnumerateFiles(fileNameWithoutExtension + "*"))
			{
				num += LiveLength(item);
			}
			return num;
		}
		catch (Exception)
		{
			return 0L;
		}
	}

	private static long LiveLength(FileInfo f)
	{
		try
		{
			using FileStream fileStream = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			return fileStream.Length;
		}
		catch (Exception)
		{
			try
			{
				f.Refresh();
				return f.Exists ? f.Length : 0;
			}
			catch (Exception)
			{
				return 0L;
			}
		}
	}

	public string LogTail(string logPath)
	{
		try
		{
			string directoryName = Path.GetDirectoryName(logPath);
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(logPath);
			if (directoryName == null || !Directory.Exists(directoryName))
			{
				return "";
			}
			FileInfo fileInfo = null;
			foreach (FileInfo item in new DirectoryInfo(directoryName).EnumerateFiles(fileNameWithoutExtension + "*"))
			{
				item.Refresh();
				if (fileInfo == null || item.LastWriteTimeUtc > fileInfo.LastWriteTimeUtc)
				{
					fileInfo = item;
				}
			}
			if (fileInfo == null || LiveLength(fileInfo) == 0L)
			{
				return "";
			}
			using FileStream fileStream = new FileStream(fileInfo.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			long num = Math.Min(fileStream.Length, 8192L);
			fileStream.Seek(-num, SeekOrigin.End);
			byte[] array = new byte[num];
			int i;
			int num2;
			for (i = 0; i < num; i += num2)
			{
				num2 = fileStream.Read(array, i, (int)num - i);
				if (num2 <= 0)
				{
					break;
				}
			}
			return (i > 8 && array[1] == 0 && array[3] == 0) ? Encoding.Unicode.GetString(array, 0, i) : Encoding.UTF8.GetString(array, 0, i);
		}
		catch (Exception)
		{
			return "";
		}
	}

	public long ChildSignature(int pid)
	{
		nint num = CreateToolhelp32Snapshot(2u, 0u);
		if (num == IntPtr.Zero || num == new IntPtr(-1))
		{
			return 0L;
		}
		try
		{
			List<(int, int)> list = new List<(int, int)>();
			PROCESSENTRY32 e = new PROCESSENTRY32
			{
				dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>()
			};
			if (!Process32First(num, ref e))
			{
				return 0L;
			}
			do
			{
				list.Add(((int)e.th32ProcessID, (int)e.th32ParentProcessID));
			}
			while (Process32Next(num, ref e));
			HashSet<int> hashSet = new HashSet<int> { pid };
			bool flag = true;
			long num2 = pid;
			while (flag)
			{
				flag = false;
				foreach (var (num3, item) in list)
				{
					if (hashSet.Contains(item) && hashSet.Add(num3))
					{
						num2 += num3;
						flag = true;
					}
				}
			}
			return num2;
		}
		catch (Exception)
		{
			return 0L;
		}
		finally
		{
			CloseHandle(num);
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint CreateToolhelp32Snapshot(uint flags, uint pid);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")]
	private static extern bool Process32First(nint snap, ref PROCESSENTRY32 e);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")]
	private static extern bool Process32Next(nint snap, ref PROCESSENTRY32 e);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint h);
}
