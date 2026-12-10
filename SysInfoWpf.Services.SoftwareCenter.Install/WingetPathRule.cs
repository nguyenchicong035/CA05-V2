using System;
using System.IO;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public static class WingetPathRule
{
	public static bool IsInsideWindowsApps(string loc, string programFiles)
	{
		if (string.IsNullOrEmpty(loc) || string.IsNullOrEmpty(programFiles))
		{
			return false;
		}
		try
		{
			string r = Path.GetFullPath(Path.Combine(programFiles, "WindowsApps")).TrimEnd('\\') + "\\";
			string full = Path.GetFullPath(loc).TrimEnd('\\');
			string r2 = Path.Combine(Path.GetPathRoot(full) ?? "", "WindowsApps") + "\\";
			return (Under(r) || Under(r2)) && Path.GetFileName(full).EndsWith("__8wekyb3d8bbwe", StringComparison.OrdinalIgnoreCase);
			bool Under(string text)
			{
				if (full.Length > text.Length)
				{
					return full.StartsWith(text, StringComparison.OrdinalIgnoreCase);
				}
				return false;
			}
		}
		catch (Exception)
		{
			return false;
		}
	}
}
