using System;
using System.IO;
using Microsoft.Win32;

namespace SysInfoWpf.Services.BrowserExt;

public sealed class Win32ExtRegistry : IExtRegistry
{
	private static RegistryKey Base()
	{
		return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32);
	}

	public bool KeyExists(string path)
	{
		using RegistryKey registryKey = Base();
		using RegistryKey registryKey2 = registryKey.OpenSubKey(path, writable: false);
		return registryKey2 != null;
	}

	public string GetString(string path, string name)
	{
		using RegistryKey registryKey = Base();
		using RegistryKey registryKey2 = registryKey.OpenSubKey(path, writable: false);
		return registryKey2?.GetValue(name) as string;
	}

	public void SetString(string path, string name, string value)
	{
		using RegistryKey registryKey = Base();
		using RegistryKey registryKey2 = registryKey.CreateSubKey(path, writable: true) ?? throw new IOException("CreateSubKey failed: " + path);
		registryKey2.SetValue(name, value, RegistryValueKind.String);
	}

	public void DeleteKey(string path)
	{
		using RegistryKey registryKey = Base();
		registryKey.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
	}
}
