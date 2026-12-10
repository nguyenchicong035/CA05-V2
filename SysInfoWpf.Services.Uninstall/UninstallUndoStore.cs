using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SysInfoWpf.Services.Uninstall;

internal static class UninstallUndoStore
{
	public const int MaxEntries = 20;

	public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

	private static readonly object Gate = new object();

	public const string AdminRootName = "UndoBackup";

	public static string DefaultPath => Path.Combine(AppPaths.Local, "uninstall_undo.json");

	public static List<UndoEntry> Prune(IEnumerable<UndoEntry> all, DateTime nowUtc, Func<string, bool> dirExists, out List<UndoEntry> dropped)
	{
		List<UndoEntry> list = (from g in (all ?? Enumerable.Empty<UndoEntry>()).Where((UndoEntry e) => e != null && !string.IsNullOrWhiteSpace(e.Dir) && dirExists(e.Dir)).GroupBy((UndoEntry e) => e.Dir, StringComparer.OrdinalIgnoreCase)
			select g.OrderByDescending((UndoEntry e) => e.WhenUtc).First() into e
			orderby e.WhenUtc descending
			select e).ToList();
		List<UndoEntry> list2 = list.Where((UndoEntry e) => nowUtc - e.WhenUtc <= MaxAge).Take(20).ToList();
		dropped = list.Except(list2).ToList();
		return list2;
	}

	public static List<UndoEntry> List(string path = null, DateTime? nowUtc = null)
	{
		if (path == null)
		{
			path = DefaultPath;
		}
		lock (Gate)
		{
			List<UndoEntry> list = Read(path);
			List<UndoEntry> list2 = Prune(list, nowUtc ?? DateTime.UtcNow, Directory.Exists, out var dropped);
			foreach (UndoEntry item in dropped)
			{
				DeleteBackupDir(path, item.Dir);
			}
			if (list2.Count != list.Count)
			{
				Write(path, list2);
			}
			return list2;
		}
	}

	public static void Add(string backupDir, string appName, string path = null, DateTime? nowUtc = null)
	{
		if (string.IsNullOrWhiteSpace(backupDir) || !Directory.Exists(backupDir))
		{
			return;
		}
		if (path == null)
		{
			path = DefaultPath;
		}
		lock (Gate)
		{
			List<UndoEntry> list = Read(path);
			list.Add(new UndoEntry
			{
				Dir = backupDir,
				App = (appName ?? ""),
				WhenUtc = (nowUtc ?? DateTime.UtcNow)
			});
			List<UndoEntry> items = Prune(list, nowUtc ?? DateTime.UtcNow, Directory.Exists, out var dropped);
			foreach (UndoEntry item in dropped)
			{
				DeleteBackupDir(path, item.Dir);
			}
			Write(path, items);
		}
	}

	public static void Remove(string backupDir, string path = null)
	{
		if (path == null)
		{
			path = DefaultPath;
		}
		lock (Gate)
		{
			List<UndoEntry> list = Read(path);
			if (list.RemoveAll((UndoEntry e) => string.Equals(e?.Dir, backupDir, StringComparison.OrdinalIgnoreCase)) > 0)
			{
				Write(path, list);
			}
		}
	}

	private static List<UndoEntry> Read(string path)
	{
		try
		{
			return File.Exists(path) ? (JsonSerializer.Deserialize<List<UndoEntry>>(File.ReadAllText(path)) ?? new List<UndoEntry>()) : new List<UndoEntry>();
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallUndoStore.read", ex);
			return new List<UndoEntry>();
		}
	}

	private static void Write(string path, List<UndoEntry> items)
	{
		string text = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllText(text, JsonSerializer.Serialize(items, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
			File.Move(text, path, overwrite: true);
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallUndoStore.write", ex);
			try
			{
				File.Delete(text);
			}
			catch (Exception)
			{
			}
		}
	}

	private static void DeleteBackupDir(string storePath, string dir)
	{
		try
		{
			string fullPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(storePath), "RegBackup"));
			string fullPath2 = Path.GetFullPath(Path.Combine(AppPaths.Common, "UndoBackup", "Uninstall"));
			string fullPath3 = Path.GetFullPath(dir);
			string directoryName = Path.GetDirectoryName(fullPath3);
			if ((string.Equals(directoryName, fullPath, StringComparison.OrdinalIgnoreCase) || string.Equals(directoryName, fullPath2, StringComparison.OrdinalIgnoreCase)) && (new DirectoryInfo(fullPath3).Attributes & FileAttributes.ReparsePoint) == 0)
			{
				Directory.Delete(fullPath3, recursive: true);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallUndoStore.delete", ex);
		}
	}
}
