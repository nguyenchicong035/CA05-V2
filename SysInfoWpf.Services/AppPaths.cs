using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class AppPaths
{
	public const string Name = "CA05";

	public const string SandboxVar = "CA05_SANDBOX_DIR";

	private static string _machineTag;

	public const string PortableMarker = "CA05.portable";

	public const string PortableDataName = "CA05Data";

	private static string _portable;

	private static string Sandbox => SandboxDir;

	public static string SandboxDir
	{
		get
		{
			if (!SandboxAllowed(Assembly.GetEntryAssembly()?.GetName().Name))
			{
				return null;
			}
			return Environment.GetEnvironmentVariable("CA05_SANDBOX_DIR");
		}
	}

	public static string Temp => Path.Combine(Path.GetTempPath(), "CA05");

	public static string Common
	{
		get
		{
			string sandbox = Sandbox;
			return Path.Combine((sandbox != null && sandbox.Length > 0) ? Path.Combine(sandbox, "ProgramData") : Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CA05");
		}
	}

	public static string MachineTag => _machineTag ?? (_machineTag = ComputeMachineTag());

	public static string PortableData
	{
		get
		{
			if (_portable == null)
			{
				string sandbox = Sandbox;
				_portable = ((sandbox != null && sandbox.Length > 0) ? "" : ComputePortable(AppContext.BaseDirectory));
			}
			if (_portable.Length <= 0)
			{
				return null;
			}
			return _portable;
		}
	}

	public static string Local
	{
		get
		{
			string sandbox = Sandbox;
			return Path.Combine((sandbox != null && sandbox.Length > 0) ? Path.Combine(sandbox, "LocalAppData") : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CA05");
		}
	}

	internal static bool SandboxAllowed(string entryAssemblyName)
	{
		if (entryAssemblyName != null)
		{
			return !string.Equals(entryAssemblyName, "CA05", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static string ComputeMachineTag()
	{
		string text = "";
		if (OperatingSystem.IsWindows())
		{
			try
			{
				using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Cryptography");
				text = (registryKey2?.GetValue("MachineGuid") as string) ?? "";
			}
			catch (Exception)
			{
			}
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("CA05|" + text + "|" + Environment.MachineName)), 0, 8).ToLowerInvariant();
	}

	public static string ComputePortable(string baseDir)
	{
		try
		{
			if (string.IsNullOrEmpty(baseDir) || !File.Exists(Path.Combine(baseDir, "CA05.portable")))
			{
				return "";
			}
			string text = Path.Combine(baseDir, "CA05Data");
			Directory.CreateDirectory(text);
			string path = Path.Combine(text, ".probe-" + Guid.NewGuid().ToString("N"));
			File.WriteAllText(path, "");
			File.Delete(path);
			return text;
		}
		catch (Exception)
		{
			return "";
		}
	}
}
