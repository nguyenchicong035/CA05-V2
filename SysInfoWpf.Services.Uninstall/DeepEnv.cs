using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SysInfoWpf.Services.Uninstall;

internal sealed class DeepEnv
{
	public string WindowsDir = "";

	public string ProgramFiles = "";

	public string ProgramFilesX86 = "";

	public string ProgramData = "";

	public string AppData = "";

	public string LocalAppData = "";

	public string LocalLow = "";

	public string StartMenu = "";

	public string CommonStartMenu = "";

	public string Desktop = "";

	public string CommonDesktop = "";

	public string Temp = "";

	public string UserProfile = "";

	public string SelfDir = "";

	public string CommonFiles = "";

	public string CommonFilesX86 = "";

	public string LocalPrograms => Join(LocalAppData, "Programs");

	public string Packages => Join(LocalAppData, "Packages");

	public IEnumerable<string> FolderRoots => new string[10]
	{
		ProgramFiles,
		ProgramFilesX86,
		ProgramData,
		AppData,
		LocalAppData,
		LocalPrograms,
		LocalLow,
		Temp,
		Join(StartMenu, "Programs"),
		Join(CommonStartMenu, "Programs")
	}.Where((string x) => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase);

	public IEnumerable<string> ShortcutRoots => new string[4] { StartMenu, CommonStartMenu, Desktop, CommonDesktop }.Where((string x) => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase);

	public IEnumerable<string> AllowedRoots => (from x in FolderRoots.Concat(ShortcutRoots).Concat(new string[1] { Packages })
		where !string.IsNullOrEmpty(x)
		select x).Distinct(StringComparer.OrdinalIgnoreCase);

	private static string Join(string a, string b)
	{
		if (!string.IsNullOrEmpty(a))
		{
			return Path.Combine(a, b);
		}
		return "";
	}
}
