using System;
using System.IO;
using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;
using SysInfoWpf.Services.SoftwareCenter.Inventory;

namespace SysInfoWpf.Services.SoftwareCenter;

[SupportedOSPlatform("windows")]
public static class SoftwareInventoryReader
{
	private const string UninstallPath = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall";

	private const string VcPath = "SOFTWARE\\Microsoft\\VisualStudio\\14.0\\VC\\Runtimes\\";

	public static SoftwareInventory Read()
	{
		SoftwareInventory softwareInventory = new SoftwareInventory();
		try
		{
			int num = 0;
			num += ReadUninstall(softwareInventory, RegistryHive.LocalMachine, RegistryView.Registry64, "HKLM64");
			num += ReadUninstall(softwareInventory, RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM32");
			num += ReadUninstall(softwareInventory, RegistryHive.CurrentUser, RegistryView.Registry64, "HKCU");
			softwareInventory.Uninstall = InventoryMerge.Dedup(softwareInventory.Uninstall);
			RegistryView[] array = new RegistryView[2]
			{
				RegistryView.Registry64,
				RegistryView.Registry32
			};
			foreach (RegistryView view in array)
			{
				CpuArch[] array2 = new CpuArch[3]
				{
					CpuArch.X64,
					CpuArch.X86,
					CpuArch.Arm64
				};
				foreach (CpuArch arch in array2)
				{
					ReadVc(softwareInventory, view, arch);
				}
			}
			softwareInventory.ReadOk = num > 0;
			if (!softwareInventory.ReadOk)
			{
				softwareInventory.ReadError = "no uninstall key readable";
			}
			else if (softwareInventory.Partial && softwareInventory.ReadError.Length == 0)
			{
				softwareInventory.ReadError = "some uninstall keys unreadable";
			}
		}
		catch (Exception ex)
		{
			softwareInventory.ReadOk = false;
			softwareInventory.ReadError = ex.GetType().Name + ": " + ex.Message;
		}
		return softwareInventory;
	}

	private static int ReadUninstall(SoftwareInventory inv, RegistryHive hive, RegistryView view, string source)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(hive, view);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", writable: false);
			if (registryKey2 == null)
			{
				return 0;
			}
			string[] subKeyNames = registryKey2.GetSubKeyNames();
			foreach (string text in subKeyNames)
			{
				try
				{
					using RegistryKey registryKey3 = registryKey2.OpenSubKey(text, writable: false);
					if (registryKey3 == null)
					{
						inv.Partial = true;
						continue;
					}
					inv.Uninstall.Add(new UninstallEntry
					{
						KeyName = text,
						DisplayName = Str(registryKey3, "DisplayName"),
						DisplayVersion = Str(registryKey3, "DisplayVersion"),
						Publisher = Str(registryKey3, "Publisher"),
						SystemComponent = (Int(registryKey3, "SystemComponent") == 1),
						Source = source
					});
				}
				catch (Exception ex) when (IsAccessError(ex) || ex is IOException)
				{
					inv.Partial = true;
				}
				catch
				{
					inv.Partial = true;
				}
			}
			return 1;
		}
		catch (Exception ex2)
		{
			inv.Partial = true;
			inv.ReadError = source + ": " + ex2.GetType().Name;
			return 0;
		}
	}

	private static void ReadVc(SoftwareInventory inv, RegistryView view, CpuArch arch)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\VisualStudio\\14.0\\VC\\Runtimes\\" + arch.ToString().ToLowerInvariant(), writable: false);
			if (registryKey2 != null)
			{
				string text = Str(registryKey2, "Version");
				if (text.Length == 0 && registryKey2.GetValue("Major") != null)
				{
					text = $"{Int(registryKey2, "Major")}.{Int(registryKey2, "Minor")}.{Int(registryKey2, "Bld")}.{Int(registryKey2, "Rbld")}";
				}
				inv.VcRuntimes.Add(new VcRuntimeEntry
				{
					Arch = arch,
					Installed = (Int(registryKey2, "Installed") == 1),
					Version = text,
					Source = ((view == RegistryView.Registry32) ? "HKLM32" : "HKLM64")
				});
			}
		}
		catch (Exception ex) when (IsAccessError(ex))
		{
			inv.Partial = true;
		}
		catch
		{
		}
	}

	private static bool IsAccessError(Exception ex)
	{
		if (!(ex is SecurityException))
		{
			return ex is UnauthorizedAccessException;
		}
		return true;
	}

	private static string Str(RegistryKey k, string n)
	{
		if (!(k.GetValue(n) is string text))
		{
			return "";
		}
		return text.Trim();
	}

	private static long Int(RegistryKey k, string n)
	{
		object value = k.GetValue(n);
		if (!(value is int num))
		{
			if (!(value is long result))
			{
				if (value is string s && long.TryParse(s, out var result2))
				{
					return result2;
				}
				return 0L;
			}
			return result;
		}
		return num;
	}
}
