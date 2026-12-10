using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace SysInfoWpf.Services.Uninstall;

internal sealed class RealDeepReg : IDeepReg, IDisposable
{
	private readonly Dictionary<string, RegistryKey> _bases = new Dictionary<string, RegistryKey>();

	public static (RegistryHive Hive, RegistryView View) Map(string root)
	{
		if (!(root == "HKLM32"))
		{
			if (root == "HKCU")
			{
				return (Hive: RegistryHive.CurrentUser, View: RegistryView.Registry64);
			}
			return (Hive: RegistryHive.LocalMachine, View: RegistryView.Registry64);
		}
		return (Hive: RegistryHive.LocalMachine, View: RegistryView.Registry32);
	}

	public static string RootOf(RegistryHive hive, RegistryView view)
	{
		if (hive != RegistryHive.CurrentUser)
		{
			if (view != RegistryView.Registry32)
			{
				return "HKLM64";
			}
			return "HKLM32";
		}
		return "HKCU";
	}

	private RegistryKey Base(string root)
	{
		if (_bases.TryGetValue(root, out var value))
		{
			return value;
		}
		var (hKey, view) = Map(root);
		return _bases[root] = RegistryKey.OpenBaseKey(hKey, view);
	}

	private RegistryKey Open(string root, string path)
	{
		try
		{
			return Base(root).OpenSubKey(path, writable: false);
		}
		catch (Exception)
		{
			return null;
		}
	}

	public bool Exists(string root, string path)
	{
		using RegistryKey registryKey = Open(root, path);
		return registryKey != null;
	}

	public IEnumerable<string> SubKeys(string root, string path)
	{
		using RegistryKey registryKey = Open(root, path);
		try
		{
			return registryKey?.GetSubKeyNames() ?? Array.Empty<string>();
		}
		catch (Exception)
		{
			return Array.Empty<string>();
		}
	}

	public IEnumerable<string> Values(string root, string path)
	{
		using RegistryKey registryKey = Open(root, path);
		try
		{
			return registryKey?.GetValueNames() ?? Array.Empty<string>();
		}
		catch (Exception)
		{
			return Array.Empty<string>();
		}
	}

	public string Str(string root, string path, string name)
	{
		using RegistryKey registryKey = Open(root, path);
		try
		{
			object obj = registryKey?.GetValue(name ?? "");
			string? result;
			if (obj is string text)
			{
				result = text;
			}
			else
			{
				result = ((obj is string[] value) ? string.Join(" ", value) : obj?.ToString());
			}
			return result;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public void Dispose()
	{
		foreach (RegistryKey value in _bases.Values)
		{
			value.Dispose();
		}
		_bases.Clear();
	}
}
