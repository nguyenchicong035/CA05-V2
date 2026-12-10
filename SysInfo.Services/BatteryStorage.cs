using System;
using System.IO;
using SysInfoWpf.Services;

namespace SysInfo.Services;

public static class BatteryStorage
{
	public const string FolderName = "CA05";

	private static string _dir;

	private static readonly object Lock = new object();

	public static string Dir
	{
		get
		{
			if (_dir != null)
			{
				return _dir;
			}
			lock (Lock)
			{
				if (_dir == null)
				{
					_dir = Resolve();
				}
				return _dir;
			}
		}
	}

	public static string Combine(string fileName)
	{
		return Path.Combine(Dir, fileName);
	}

	private static string Resolve()
	{
		try
		{
			string text = Path.Combine(Path.GetTempPath(), "CA05");
			Directory.CreateDirectory(text);
			return text;
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryReportService.Catch", ex);
		}
		string text2 = AppPaths.Local;
		try
		{
			Directory.CreateDirectory(text2);
		}
		catch (Exception)
		{
			text2 = Path.GetTempPath();
		}
		return text2;
	}
}
