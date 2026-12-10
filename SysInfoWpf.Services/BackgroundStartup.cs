using System;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class BackgroundStartup
{
	private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

	private const string ValueName = "CA05 Tray";

	public static bool TrayEnabled
	{
		get
		{
			try
			{
				using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
				return registryKey?.GetValue("CA05 Tray") is string text && text.Length > 0;
			}
			catch (Exception ex)
			{
				Diag.Silent("BackgroundStartup.Get", ex);
				return false;
			}
		}
	}

	public static bool SetTray(bool on)
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
			if (on)
			{
				string processPath = Environment.ProcessPath;
				if (string.IsNullOrEmpty(processPath))
				{
					return false;
				}
				registryKey.SetValue("CA05 Tray", "\"" + processPath + "\" --tray-only");
			}
			else
			{
				registryKey.DeleteValue("CA05 Tray", throwOnMissingValue: false);
			}
			return TrayEnabled == on;
		}
		catch (Exception ex)
		{
			Diag.Silent("BackgroundStartup.Set", ex);
			return false;
		}
	}
}
