using System;
using System.Collections.Generic;
using System.IO;

namespace SysInfoWpf.Services;

internal static class AdminWorkDir
{
	public static string Under(string name)
	{
		return Path.Combine(AppPaths.Common, name);
	}

	public static bool Ensure(string dir)
	{
		try
		{
			string fullPath = Path.GetFullPath(dir);
			if (!ElevationService.IsElevated)
			{
				Directory.CreateDirectory(fullPath);
				return true;
			}
			string value = Path.GetFullPath(AppPaths.Common).TrimEnd('\\') + "\\";
			List<string> list = new List<string>();
			for (string text = fullPath; text != null; text = Path.GetDirectoryName(text))
			{
				list.Add(text);
			}
			list.Reverse();
			foreach (string item in list)
			{
				DirectoryInfo directoryInfo = new DirectoryInfo(item);
				if (!directoryInfo.Exists)
				{
					UpdateService.AdminOnlySecurity().CreateDirectory(item);
					continue;
				}
				if ((directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
				{
					return false;
				}
				if (item.StartsWith(value, StringComparison.OrdinalIgnoreCase) && !UpdateService.IsTrustedContainer(item, noCreate: true))
				{
					directoryInfo.SetAccessControl(UpdateService.AdminOnlySecurity());
				}
			}
			return TrustedChain(fullPath);
		}
		catch (Exception ex)
		{
			Diag.Silent("AdminWorkDir.Ensure", ex);
			return false;
		}
	}

	public static bool TrustedChain(string dir)
	{
		try
		{
			for (string text = Path.GetFullPath(dir); text != null; text = Path.GetDirectoryName(text))
			{
				if (!UpdateService.IsTrustedContainer(text))
				{
					return false;
				}
			}
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("AdminWorkDir.Chain", ex);
			return false;
		}
	}

	public static bool CreateFresh(string dir)
	{
		try
		{
			if (Directory.Exists(dir) || File.Exists(dir))
			{
				return false;
			}
			if (!ElevationService.IsElevated)
			{
				Directory.CreateDirectory(dir);
				return true;
			}
			UpdateService.AdminOnlySecurity().CreateDirectory(dir);
			return UpdateService.IsTrustedContainer(dir);
		}
		catch (Exception ex)
		{
			Diag.Silent("AdminWorkDir.Fresh", ex);
			return false;
		}
	}
}
