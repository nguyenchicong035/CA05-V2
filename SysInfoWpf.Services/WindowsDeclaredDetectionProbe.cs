using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Trust;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace SysInfoWpf.Services;

internal sealed class WindowsDeclaredDetectionProbe : IDeclaredDetectionProbe
{
	private const string UninstallPath = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall";

	private static readonly (RegistryHive Hive, RegistryView View)[] Views = new (RegistryHive, RegistryView)[3]
	{
		(RegistryHive.LocalMachine, RegistryView.Registry64),
		(RegistryHive.LocalMachine, RegistryView.Registry32),
		(RegistryHive.CurrentUser, RegistryView.Registry64)
	};

	public ProbeAnswer Arp(string displayName, string publisher, string keyName)
	{
		bool flag = false;
		(RegistryHive, RegistryView)[] views = Views;
		for (int i = 0; i < views.Length; i++)
		{
			var (registryHive, view) = views[i];
			try
			{
				using RegistryKey registryKey = RegistryKey.OpenBaseKey(registryHive, view);
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall");
				if (registryKey2 == null)
				{
					continue;
				}
				flag = true;
				string[] array = ((keyName.Length <= 0) ? registryKey2.GetSubKeyNames() : new string[1] { keyName });
				foreach (string name in array)
				{
					using RegistryKey registryKey3 = registryKey2.OpenSubKey(name);
					if (registryKey3 != null)
					{
						string text = (registryKey3.GetValue("DisplayName") as string) ?? "";
						string text2 = (registryKey3.GetValue("Publisher") as string) ?? "";
						if (text.Length != 0 && DeclaredDetection.ArpNameMatches(text, displayName) && (publisher.Length <= 0 || text2.IndexOf(publisher, StringComparison.OrdinalIgnoreCase) >= 0))
						{
							ProbeAnswer probeAnswer = ProbeAnswer.At(((registryKey3.GetValue("DisplayVersion") as string) ?? "").Trim());
							probeAnswer.PerUser = registryHive == RegistryHive.CurrentUser;
							probeAnswer.Name = text;
							return probeAnswer;
						}
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("DeclaredDetection.Arp", ex);
			}
		}
		if (!flag)
		{
			return ProbeAnswer.Unreadable;
		}
		return ProbeAnswer.NotFound;
	}

	public ProbeAnswer InnoUninstall(string appId)
	{
		return Arp("", "", appId + "_is1");
	}

	[DllImport("msi.dll", CharSet = CharSet.Unicode)]
	private static extern uint MsiEnumRelatedProducts(string upgradeCode, uint reserved, uint index, StringBuilder productCode);

	[DllImport("msi.dll", CharSet = CharSet.Unicode)]
	private static extern uint MsiGetProductInfo(string product, string property, StringBuilder value, ref uint len);

	public ProbeAnswer MsiUpgradeCode(string upgradeCode)
	{
		try
		{
			string text = null;
			for (uint num = 0u; num < 64; num++)
			{
				StringBuilder stringBuilder = new StringBuilder(39);
				switch (MsiEnumRelatedProducts(upgradeCode, 0u, num, stringBuilder))
				{
				default:
					return (text != null) ? ProbeAnswer.At(text) : ProbeAnswer.Unreadable;
				case 0u:
				{
					uint len = 64u;
					StringBuilder stringBuilder2 = new StringBuilder((int)len);
					string text2 = ((MsiGetProductInfo(stringBuilder.ToString(), "VersionString", stringBuilder2, ref len) == 0) ? stringBuilder2.ToString() : "");
					if (text == null || SoftwareCenterPlanner.CompareVersion(text2, text) > 0)
					{
						text = text2;
					}
					continue;
				}
				case 259u:
					break;
				}
				break;
			}
			return (text != null) ? ProbeAnswer.At(text) : ProbeAnswer.NotFound;
		}
		catch (Exception ex)
		{
			Diag.Silent("DeclaredDetection.Msi", ex);
			return ProbeAnswer.Unreadable;
		}
	}

	public ProbeAnswer Squirrel(string folder)
	{
		try
		{
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), folder);
			if (!Directory.Exists(text))
			{
				return ProbeAnswer.NotFound;
			}
			if (!System.IO.File.Exists(Path.Combine(text, "Update.exe")))
			{
				return ProbeAnswer.NotFound;
			}
			return ProbeAnswer.At((from d in Directory.GetDirectories(text, "app-*")
				select Path.GetFileName(d).Substring(4)).OrderByDescending((string x) => x, Comparer<string>.Create(SoftwareCenterPlanner.CompareVersion)).FirstOrDefault() ?? "");
		}
		catch (Exception ex)
		{
			Diag.Silent("DeclaredDetection.Squirrel", ex);
			return ProbeAnswer.Unreadable;
		}
	}

	public ProbeAnswer File(string root, string relativePath)
	{
		try
		{
			Environment.SpecialFolder? specialFolder = root switch
			{
				"programfiles" => (Environment.SpecialFolder?)Environment.SpecialFolder.ProgramFiles, 
				"programfilesx86" => Environment.SpecialFolder.ProgramFilesX86, 
				"localappdata" => Environment.SpecialFolder.LocalApplicationData, 
				"programdata" => Environment.SpecialFolder.CommonApplicationData, 
				_ => null, 
			};
			if (!specialFolder.HasValue)
			{
				return ProbeAnswer.Unreadable;
			}
			string folderPath = Environment.GetFolderPath(specialFolder.Value);
			string fullPath = Path.GetFullPath(Path.Combine(folderPath, relativePath));
			if (!fullPath.StartsWith(folderPath.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
			{
				return ProbeAnswer.Unreadable;
			}
			if (!System.IO.File.Exists(fullPath))
			{
				return ProbeAnswer.NotFound;
			}
			FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(fullPath);
			return ProbeAnswer.At(versionInfo.ProductVersion ?? versionInfo.FileVersion ?? "");
		}
		catch (Exception ex)
		{
			Diag.Silent("DeclaredDetection.File", ex);
			return ProbeAnswer.Unreadable;
		}
	}

	public ProbeAnswer Appx(string packageName)
	{
		PackageManager pm;
		try
		{
			pm = new PackageManager();
		}
		catch (Exception ex)
		{
			Diag.Silent("DeclaredDetection.Appx", ex);
			return ProbeAnswer.Unreadable;
		}
		if (ElevationService.IsElevated && Scan(() => pm.FindPackages(), out var list))
		{
			return DeclaredDetection.PickAppx(list, packageName);
		}
		if (!Scan(() => pm.FindPackagesForUser(string.Empty), out var list2))
		{
			return ProbeAnswer.Unreadable;
		}
		return DeclaredDetection.PickAppx(list2, packageName);
		bool Scan(Func<IEnumerable<Package>> find, out List<(string, string)> reference)
		{
			reference = new List<(string, string)>();
			try
			{
				foreach (Package item in find())
				{
					try
					{
						PackageId id = item.Id;
						if (string.Equals(id.Name, packageName, StringComparison.OrdinalIgnoreCase))
						{
							PackageVersion version = id.Version;
							reference.Add((id.Name, $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}"));
						}
					}
					catch (Exception ex2)
					{
						Diag.Silent("DeclaredDetection.Appx.pkg", ex2);
					}
				}
				return true;
			}
			catch (Exception ex3)
			{
				Diag.Silent("DeclaredDetection.Appx", ex3);
				return false;
			}
		}
	}
}
