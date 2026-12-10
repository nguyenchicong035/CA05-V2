using System;
using System.Collections.Concurrent;
using System.IO;

namespace SysInfoWpf.Services;

internal static class AdminBackupStore
{
	public const string Uninstall = "Uninstall";

	public const string Printers = "Printers";

	private static readonly ConcurrentDictionary<string, bool> Ready = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

	public static string Root => Path.Combine(AppPaths.Common, "UndoBackup");

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static Exception Unsafe(string dir)
	{
		return new UnauthorizedAccessException(L("Thư mục sao lưu không an toàn (không khoá được quyền chỉ Admin): " + dir, "Unsafe backup folder (could not lock it to admins only): " + dir));
	}

	public static string Ensure(string group)
	{
		string text = Path.Combine(Root, group);
		if (Ready.ContainsKey(text))
		{
			return text;
		}
		string common = AppPaths.Common;
		Directory.CreateDirectory(common);
		if (!UpdateService.IsTrustedContainer(common))
		{
			throw Unsafe(common);
		}
		Lock(Root);
		Lock(text);
		Ready[text] = true;
		return text;
	}

	private static void Lock(string dir)
	{
		DirectoryInfo directoryInfo = new DirectoryInfo(dir);
		if (directoryInfo.Exists)
		{
			if ((directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
			{
				throw Unsafe(dir);
			}
			if (!UpdateService.IsTrustedContainer(dir))
			{
				directoryInfo.SetAccessControl(UpdateService.AdminOnlySecurity());
			}
		}
		else
		{
			UpdateService.AdminOnlySecurity().CreateDirectory(dir);
		}
		if (!UpdateService.IsTrustedContainer(dir))
		{
			throw Unsafe(dir);
		}
	}

	public static bool IsTrustedChild(string group, string dir)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(dir))
			{
				return false;
			}
			string text = Path.GetFullPath(dir).TrimEnd('\\');
			return InGroup(group, text) && UpdateService.IsTrustedContainer(text);
		}
		catch (Exception ex)
		{
			Diag.Silent("AdminBackupStore.IsTrustedChild", ex);
			return false;
		}
	}

	public static bool IsTrustedFile(string group, string file)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(file))
			{
				return false;
			}
			FileInfo fileInfo = new FileInfo(Path.GetFullPath(file));
			return fileInfo.Exists && (fileInfo.Attributes & FileAttributes.ReparsePoint) == 0 && InGroup(group, fileInfo.FullName);
		}
		catch (Exception ex)
		{
			Diag.Silent("AdminBackupStore.IsTrustedFile", ex);
			return false;
		}
	}

	private static bool InGroup(string group, string full)
	{
		string fullPath = Path.GetFullPath(Path.Combine(Root, group));
		if (string.Equals(Path.GetDirectoryName(full), fullPath, StringComparison.OrdinalIgnoreCase) && UpdateService.IsTrustedContainer(AppPaths.Common) && UpdateService.IsTrustedContainer(Root))
		{
			return UpdateService.IsTrustedContainer(fullPath);
		}
		return false;
	}
}
