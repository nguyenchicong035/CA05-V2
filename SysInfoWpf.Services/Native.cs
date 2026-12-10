using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class Native
{
	public struct MEMORYSTATUSEX
	{
		public uint dwLength;

		public uint dwMemoryLoad;

		public ulong ullTotalPhys;

		public ulong ullAvailPhys;

		public ulong ullTotalPageFile;

		public ulong ullAvailPageFile;

		public ulong ullTotalVirtual;

		public ulong ullAvailVirtual;

		public ulong ullAvailExtendedVirtual;
	}

	public struct PERFORMANCE_INFORMATION
	{
		public uint cb;

		public nuint CommitTotal;

		public nuint CommitLimit;

		public nuint CommitPeak;

		public nuint PhysicalTotal;

		public nuint PhysicalAvailable;

		public nuint SystemCache;

		public nuint KernelTotal;

		public nuint KernelPaged;

		public nuint KernelNonpaged;

		public nuint PageSize;

		public uint HandleCount;

		public uint ProcessCount;

		public uint ThreadCount;
	}

	[DllImport("kernel32.dll")]
	public static extern bool IsProcessorFeaturePresent(uint feature);

	[DllImport("kernel32.dll", SetLastError = true)]
	public static extern bool GetSystemCpuSetInformation(nint info, uint bufferLength, out uint returnedLength, nint process, uint flags);

	[DllImport("kernel32.dll")]
	public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

	[DllImport("kernel32.dll", SetLastError = true)]
	public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

	[DllImport("psapi.dll", SetLastError = true)]
	public static extern bool GetPerformanceInfo(ref PERFORMANCE_INFORMATION pi, uint cb);

	public static bool IsAdmin()
	{
		return ElevationService.IsElevated;
	}

	public static bool IsPawnIoInstalled()
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using (RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\PawnIO"))
			{
				if (registryKey2 != null)
				{
					return true;
				}
			}
			using RegistryKey registryKey3 = registryKey.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\PawnIO");
			if (registryKey3 != null)
			{
				return true;
			}
		}
		catch (Exception ex)
		{
			Diag.Log("App", "Warn", "Không kiểm tra được driver cảm biến: " + ex.Message, ex);
		}
		return false;
	}

	public static bool IsMemoryIntegrityOn()
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\DeviceGuard\\Scenarios\\HypervisorEnforcedCodeIntegrity");
			return registryKey2 != null && Convert.ToInt32(registryKey2.GetValue("Enabled", 0)) == 1;
		}
		catch (Exception ex)
		{
			Diag.Log("App", "Warn", "Không kiểm tra được Memory Integrity: " + ex.Message, ex);
			return false;
		}
	}

	public static bool Feature(uint id)
	{
		try
		{
			return IsProcessorFeaturePresent(id);
		}
		catch (Exception ex)
		{
			Diag.Log("CPU", "Warn", $"IsProcessorFeaturePresent({id}) lỗi", ex);
			return false;
		}
	}

	public static int[] GetCoreEfficiencyClasses(int logical)
	{
		try
		{
			GetSystemCpuSetInformation(IntPtr.Zero, 0u, out var returnedLength, IntPtr.Zero, 0u);
			if (returnedLength == 0)
			{
				return null;
			}
			nint num = Marshal.AllocHGlobal((int)returnedLength);
			try
			{
				if (!GetSystemCpuSetInformation(num, returnedLength, out var returnedLength2, IntPtr.Zero, 0u))
				{
					return null;
				}
				int i = 0;
				int num2 = 0;
				List<int> list = new List<int>();
				int num3;
				for (; i < returnedLength2; i += num3)
				{
					num3 = Marshal.ReadInt32(num, i);
					if (num3 <= 0 || i + num3 > returnedLength2)
					{
						break;
					}
					if (Marshal.ReadInt32(num, i + 4) == 0)
					{
						byte b = Marshal.ReadByte(num, i + 14);
						int item = Marshal.ReadByte(num, i + 18);
						if (b != num2)
						{
							return null;
						}
						list.Add(item);
						num2++;
					}
				}
				if (list.Count == 0)
				{
					return null;
				}
				if (logical > 0 && list.Count != logical)
				{
					return null;
				}
				return list.ToArray();
			}
			finally
			{
				Marshal.FreeHGlobal(num);
			}
		}
		catch (Exception ex)
		{
			Diag.Log("CPU", "Warn", "GetSystemCpuSetInformation lỗi: " + Diag.Reason(ex), ex);
			return null;
		}
	}
}
