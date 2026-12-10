using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services.SoftwareCenter.Inventory;

[SupportedOSPlatform("windows")]
public static class UninstallFingerprint
{
	private const string Uninstall = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall";

	private const string AppxRepo = "Software\\Classes\\Local Settings\\Software\\Microsoft\\Windows\\CurrentVersion\\AppModel\\Repository\\Packages";

	public static string Compute()
	{
		try
		{
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append(Part(RegistryHive.LocalMachine, RegistryView.Registry64, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", deep: true)).Append('|').Append(Part(RegistryHive.LocalMachine, RegistryView.Registry32, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", deep: true))
				.Append('|')
				.Append(Part(RegistryHive.CurrentUser, RegistryView.Registry64, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", deep: true))
				.Append('|')
				.Append(Part(RegistryHive.CurrentUser, RegistryView.Registry64, "Software\\Classes\\Local Settings\\Software\\Microsoft\\Windows\\CurrentVersion\\AppModel\\Repository\\Packages", deep: false));
			return stringBuilder.ToString();
		}
		catch (Exception)
		{
			return "";
		}
	}

	private static string Part(RegistryHive hive, RegistryView view, string path, bool deep)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(hive, view);
			using RegistryKey registryKey2 = registryKey.OpenSubKey(path, writable: false);
			if (registryKey2 == null)
			{
				return "-";
			}
			if (!Info(registryKey2.Handle, out var subKeys, out var lastWrite))
			{
				return "x";
			}
			long num = 0L;
			if (deep)
			{
				string[] subKeyNames = registryKey2.GetSubKeyNames();
				foreach (string name in subKeyNames)
				{
					try
					{
						using RegistryKey registryKey3 = registryKey2.OpenSubKey(name, writable: false);
						if (registryKey3 != null && Info(registryKey3.Handle, out var _, out var lastWrite2) && lastWrite2 > num)
						{
							num = lastWrite2;
						}
					}
					catch (Exception)
					{
					}
				}
			}
			return subKeys + ":" + lastWrite + ":" + num;
		}
		catch (Exception)
		{
			return "x";
		}
	}

	private static bool Info(SafeRegistryHandle h, out uint subKeys, out long lastWrite)
	{
		return RegQueryInfoKeyW(h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out subKeys, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out lastWrite) == 0;
	}

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
	private static extern int RegQueryInfoKeyW(SafeRegistryHandle hKey, nint lpClass, nint lpcchClass, nint lpReserved, out uint lpcSubKeys, nint lpcbMaxSubKeyLen, nint lpcbMaxClassLen, nint lpcValues, nint lpcbMaxValueNameLen, nint lpcbMaxValueLen, nint lpcbSecurityDescriptor, out long lpftLastWriteTime);
}
