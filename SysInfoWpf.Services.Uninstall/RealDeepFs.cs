using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace SysInfoWpf.Services.Uninstall;

internal sealed class RealDeepFs : IDeepFs, IDisposable
{
	private object _shell;

	public bool DirExists(string p)
	{
		try
		{
			return Directory.Exists(p);
		}
		catch (Exception)
		{
			return false;
		}
	}

	public bool FileExists(string p)
	{
		try
		{
			return File.Exists(p);
		}
		catch (Exception)
		{
			return false;
		}
	}

	public IEnumerable<string> Dirs(string p)
	{
		try
		{
			return Directory.Exists(p) ? Directory.GetDirectories(p) : Array.Empty<string>();
		}
		catch (Exception ex)
		{
			Diag.Silent("DeepFs.Dirs", ex);
			return Array.Empty<string>();
		}
	}

	public IEnumerable<string> Files(string p, bool recursive)
	{
		List<string> list = new List<string>();
		if (DirExists(p))
		{
			Walk(p, 0);
		}
		return list;
		void Walk(string d, int depth)
		{
			try
			{
				list.AddRange(Directory.GetFiles(d));
				if (recursive && depth <= 6)
				{
					string[] directories = Directory.GetDirectories(d);
					foreach (string text in directories)
					{
						if ((new DirectoryInfo(text).Attributes & FileAttributes.ReparsePoint) == 0)
						{
							Walk(text, depth + 1);
						}
					}
				}
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
			}
		}
	}

	public string ShortcutTarget(string lnk)
	{
		try
		{
			if (_shell == null)
			{
				_shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: false) ?? throw new InvalidOperationException("WScript.Shell"));
			}
			dynamic shell = _shell;
			dynamic val = shell.CreateShortcut(lnk);
			string result = (val.TargetPath as string) ?? "";
			Marshal.FinalReleaseComObject(val);
			return result;
		}
		catch (Exception ex)
		{
			Diag.Silent("DeepFs.Shortcut", ex);
			return "";
		}
	}

	public void Dispose()
	{
		try
		{
			if (_shell != null)
			{
				Marshal.FinalReleaseComObject(_shell);
			}
		}
		catch (Exception)
		{
		}
		_shell = null;
	}
}
