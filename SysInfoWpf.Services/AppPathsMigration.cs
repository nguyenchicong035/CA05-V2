using System;
using System.IO;

namespace SysInfoWpf.Services;

public static class AppPathsMigration
{
	private const string OldFilePrefix = "HNQA_LapTest_";

	public static void Run()
	{
		string tempPath = Path.GetTempPath();
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
		string folderPath2 = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		Move(Path.Combine(tempPath, "HNQA_LapTest"), AppPaths.Temp);
		Move(Path.Combine(folderPath, "HNQA", "LapTest"), AppPaths.Common);
		Move(Path.Combine(folderPath, "HNQA", "LapCheck"), AppPaths.Common);
		Move(Path.Combine(folderPath, "HNQA LapTest"), AppPaths.Common);
		Move(Path.Combine(folderPath2, "HNQA", "LapTest"), AppPaths.Local);
		Move(Path.Combine(folderPath2, "HNQA", "LapCheck"), AppPaths.Local);
		Move(Path.Combine(folderPath2, "HNQALapTest"), AppPaths.Local);
		DeleteIfEmpty(Path.Combine(folderPath, "HNQA"));
		DeleteIfEmpty(Path.Combine(folderPath2, "HNQA"));
	}

	public static void Move(string from, string to)
	{
		try
		{
			if (!Directory.Exists(from))
			{
				return;
			}
			Directory.CreateDirectory(to);
			string[] files = Directory.GetFiles(from);
			foreach (string text in files)
			{
				string text2 = Path.GetFileName(text);
				if (text2.StartsWith("HNQA_LapTest_", StringComparison.OrdinalIgnoreCase))
				{
					text2 = "CA05_" + text2.Substring("HNQA_LapTest_".Length);
				}
				string text3 = Path.Combine(to, text2);
				try
				{
					if (File.Exists(text3))
					{
						File.Delete(text);
					}
					else
					{
						File.Move(text, text3);
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("AppPathsMigration.File", ex);
				}
			}
			files = Directory.GetDirectories(from);
			foreach (string text4 in files)
			{
				Move(text4, Path.Combine(to, Path.GetFileName(text4)));
			}
			DeleteIfEmpty(from);
		}
		catch (Exception ex2)
		{
			Diag.Silent("AppPathsMigration", ex2);
		}
	}

	private static void DeleteIfEmpty(string dir)
	{
		try
		{
			if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0)
			{
				Directory.Delete(dir);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AppPathsMigration.Delete", ex);
		}
	}
}
