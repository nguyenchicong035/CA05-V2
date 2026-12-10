using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using SysInfoWpf.Services.SoftwareCenter;

namespace SysInfoWpf.Services;

internal static class PostInstallSetup
{
	public enum Outcome
	{
		Applied,
		KeptExisting,
		NotFound,
		Failed
	}

	private static readonly EnumerationOptions Walk = new EnumerationOptions
	{
		RecurseSubdirectories = true,
		MaxRecursionDepth = 4,
		IgnoreInaccessible = true,
		AttributesToSkip = (FileAttributes.System | FileAttributes.ReparsePoint)
	};

	private static IEnumerable<string> PackageRoots()
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		if (folderPath.Length > 0)
		{
			yield return Path.Combine(folderPath, "Microsoft", "WinGet", "Packages");
		}
		string[] array = new string[2]
		{
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
		};
		foreach (string text in array)
		{
			if (text.Length > 0)
			{
				yield return Path.Combine(text, "WinGet", "Packages");
			}
		}
	}

	private static bool IsLink(string path)
	{
		try
		{
			return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			return true;
		}
	}

	internal static bool IsUnder(string root, string path)
	{
		string value = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		return Path.GetFullPath(path).StartsWith(value, StringComparison.OrdinalIgnoreCase);
	}

	internal static string Single(IReadOnlyList<string> hits)
	{
		if (hits.Count != 1)
		{
			return "";
		}
		return hits[0];
	}

	public static string FindExe(string wingetId, PostInstallSpec spec)
	{
		if (!SoftwareCatalogParser.IsSafeWingetId(wingetId))
		{
			return "";
		}
		string text = ((RuntimeInformation.OSArchitecture == Architecture.X86 && spec.ExeX86.Length > 0) ? spec.ExeX86 : spec.Exe);
		if (!PostInstallSpec.SafeFileName(text))
		{
			return "";
		}
		List<string> list = new List<string>();
		foreach (string root in PackageRoots().Where(Directory.Exists))
		{
			if (IsLink(root))
			{
				continue;
			}
			try
			{
				list.AddRange(from d in Directory.GetDirectories(root, wingetId + "_*")
					where !IsLink(d) && IsUnder(root, d)
					select d);
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
				Diag.Silent("PostInstall.Find", ex);
			}
		}
		string dir = list.OrderByDescending(Directory.GetLastWriteTimeUtc).FirstOrDefault();
		if (dir == null)
		{
			return "";
		}
		try
		{
			return Single((from f in Directory.GetFiles(dir, text, Walk)
				where IsUnder(dir, f) && !IsLink(f)
				select f).Take(2).ToList());
		}
		catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException)
		{
			Diag.Silent("PostInstall.Find", ex2);
			return "";
		}
	}

	public static Outcome Apply(string wingetId, PostInstallSpec spec)
	{
		Outcome result = Outcome.KeptExisting;
		try
		{
			string text = FindExe(wingetId, spec);
			if (text.Length == 0)
			{
				return Outcome.NotFound;
			}
			string directoryName = Path.GetDirectoryName(text);
			foreach (KeyValuePair<string, byte[]> file in spec.Files)
			{
				if (!PostInstallSpec.SafeFileName(file.Key))
				{
					return Outcome.Failed;
				}
				string path = Path.Combine(directoryName, file.Key);
				if (!IsUnder(directoryName, path) || IsLink(directoryName))
				{
					return Outcome.Failed;
				}
				if (File.Exists(path))
				{
					if (!spec.Overwrite)
					{
						continue;
					}
					if (IsLink(path))
					{
						return Outcome.Failed;
					}
				}
				File.WriteAllBytes(path, file.Value);
				result = Outcome.Applied;
			}
			Process[] processesByName = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(text));
			bool flag = processesByName.Length != 0;
			Process[] array = processesByName;
			for (int i = 0; i < array.Length; i++)
			{
				array[i].Dispose();
			}
			if (spec.Launch && !flag && File.Exists(text) && !IsLink(text) && !IsLink(directoryName))
			{
				ShellLaunch.Open(text);
			}
			return result;
		}
		catch (Exception ex)
		{
			Diag.Log("PostInstall", "Warn", "apply " + wingetId, ex);
			return Outcome.Failed;
		}
	}
}
