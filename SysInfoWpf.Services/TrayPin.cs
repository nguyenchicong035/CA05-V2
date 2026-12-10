using System;
using System.IO;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

internal static class TrayPin
{
	private const string RootKey = "Control Panel\\NotifyIconSettings";

	private static readonly (string Guid, Environment.SpecialFolder Folder)[] KnownFolders = new (string, Environment.SpecialFolder)[4]
	{
		("{6D809377-6AF0-444B-8957-A3773F02200E}", Environment.SpecialFolder.ProgramFiles),
		("{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}", Environment.SpecialFolder.ProgramFilesX86),
		("{F38BF404-1D43-42F2-9305-67DE0B28FC23}", Environment.SpecialFolder.Windows),
		("{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}", Environment.SpecialFolder.System)
	};

	public static bool Supported
	{
		get
		{
			try
			{
				using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Control Panel\\NotifyIconSettings");
				return registryKey != null;
			}
			catch (Exception)
			{
				return false;
			}
		}
	}

	private static string Expand(string p)
	{
		if (string.IsNullOrEmpty(p))
		{
			return "";
		}
		(string, Environment.SpecialFolder)[] knownFolders = KnownFolders;
		for (int i = 0; i < knownFolders.Length; i++)
		{
			(string, Environment.SpecialFolder) tuple = knownFolders[i];
			if (p.StartsWith(tuple.Item1, StringComparison.OrdinalIgnoreCase))
			{
				return Environment.GetFolderPath(tuple.Item2) + p.Substring(tuple.Item1.Length);
			}
		}
		return p;
	}

	public static int PromoteOwnIcons(bool force)
	{
		int num = 0;
		try
		{
			string text = Environment.ProcessPath ?? "";
			if (text.Length == 0)
			{
				return 0;
			}
			string fileName = Path.GetFileName(text);
			string fileName2 = Path.GetFileName(Path.GetDirectoryName(text) ?? "");
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Control Panel\\NotifyIconSettings", writable: true);
			if (registryKey == null)
			{
				return 0;
			}
			string[] subKeyNames = registryKey.GetSubKeyNames();
			foreach (string name in subKeyNames)
			{
				try
				{
					using RegistryKey registryKey2 = registryKey.OpenSubKey(name, writable: true);
					if (registryKey2 == null)
					{
						continue;
					}
					string text2 = Expand(registryKey2.GetValue("ExecutablePath") as string);
					if (string.Equals(text2, text, StringComparison.OrdinalIgnoreCase) || (string.Equals(Path.GetFileName(text2), fileName, StringComparison.OrdinalIgnoreCase) && string.Equals(Path.GetFileName(Path.GetDirectoryName(text2) ?? ""), fileName2, StringComparison.OrdinalIgnoreCase)))
					{
						object value = registryKey2.GetValue("IsPromoted");
						if (value == null || (force && (!(value is int num2) || num2 != 1)))
						{
							registryKey2.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
							num++;
						}
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("SystemTrayService.Catch", ex);
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("TrayPin.Promote", ex2);
		}
		return num;
	}
}
