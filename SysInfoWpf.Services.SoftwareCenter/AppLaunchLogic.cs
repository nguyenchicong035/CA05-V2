using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SysInfoWpf.Services.Uninstall;

namespace SysInfoWpf.Services.SoftwareCenter;

public static class AppLaunchLogic
{
	public static string Pick(string name, string alt, IEnumerable<string> shortcuts, IEnumerable<(string Name, string DisplayIcon, string Location)> entries, Func<string, bool> exists, Func<string, IEnumerable<string>> exesIn)
	{
		HashSet<string> hashSet = new HashSet<string>(shortcuts ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		foreach (string item in new string[2] { name, alt }.Where((string n) => Tokens(n).Count > 0))
		{
			string text = DesktopShortcutLogic.Pick(hashSet, hashSet, item, "").FirstOrDefault();
			if (text != null)
			{
				return text;
			}
		}
		foreach (var item2 in (entries ?? Enumerable.Empty<(string, string, string)>()).Where(((string Name, string DisplayIcon, string Location) e) => Matches(e.Name, name) || Matches(e.Name, alt)))
		{
			string text2 = UninstallLogic.ExeFromIcon(item2.DisplayIcon);
			if (text2.Length > 0 && exists(text2))
			{
				return text2;
			}
			string text3 = (item2.Location ?? "").Trim().Trim('"');
			if (text3.Length != 0)
			{
				List<string> list = (exesIn(text3) ?? Enumerable.Empty<string>()).Where((string x) => UninstallLogic.ExeFromIcon(x).Length > 0).ToList();
				string text4 = list.FirstOrDefault((string x) => ExeMatches(Path.GetFileNameWithoutExtension(x), name) || ExeMatches(Path.GetFileNameWithoutExtension(x), alt)) ?? ((list.Count == 1) ? list[0] : null);
				if (text4 != null)
				{
					return text4;
				}
			}
		}
		return null;
	}

	private static bool Matches(string text, string appName)
	{
		List<string> list = Tokens(appName);
		if (list.Count > 0)
		{
			return list.All((string w) => DesktopShortcutLogic.HasWord(text, w));
		}
		return false;
	}

	private static List<string> Tokens(string s)
	{
		return DesktopShortcutLogic.Tokens(s).ToList();
	}

	private static bool ExeMatches(string exeName, string appName)
	{
		List<string> list = Tokens(appName);
		string text = (exeName ?? "").ToLowerInvariant();
		if (list.Count > 0)
		{
			return list.All(text.Contains);
		}
		return false;
	}
}
