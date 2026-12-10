using System;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

internal static class PendingRebootReader
{
	public static bool Read()
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using (RegistryKey registryKey2 = registryKey.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager", writable: false))
			{
				if (registryKey2?.GetValue("PendingFileRenameOperations") is string[] array && Array.Exists(array, (string o) => !string.IsNullOrWhiteSpace(o)))
				{
					return true;
				}
			}
			using RegistryKey registryKey3 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\WindowsUpdate\\Auto Update\\RebootRequired", writable: false);
			return registryKey3 != null;
		}
		catch (Exception ex)
		{
			Diag.Silent("PendingReboot.read", ex);
			return false;
		}
	}
}
