using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.SoftwareCenter;

public static class DesktopShortcutLogic
{
	private static readonly Regex Junk = new Regex("unins|uninstall|remove|gỡ|help|trợ giúp|readme|read me|manual|guide|website|web site|homepage|license|licence|eula|changelog|change log|release notes|what'?s new|documentation|docs|support|feedback|update|repair|safe mode|debug|console|command prompt|sdk|tutorial", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static HashSet<string> Snapshot(IEnumerable<string> startMenuDirs, IEnumerable<string> desktopDirs = null)
	{
		HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		Add(startMenuDirs, SearchOption.AllDirectories);
		Add(desktopDirs, SearchOption.TopDirectoryOnly);
		return set;
		void Add(IEnumerable<string> dirs, SearchOption opt)
		{
			foreach (string item in dirs ?? Enumerable.Empty<string>())
			{
				try
				{
					if (!string.IsNullOrEmpty(item) && Directory.Exists(item))
					{
						set.UnionWith(Directory.EnumerateFiles(item, "*.lnk", opt));
					}
				}
				catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
				{
				}
			}
		}
	}

	public static List<string> Pick(ISet<string> before, IEnumerable<string> startMenuNow, string appName, string altName)
	{
		List<string> tokens = Tokens(appName).Concat(Tokens(altName)).Distinct().ToList();
		List<string> source = startMenuNow.Where((string l) => !Junk.IsMatch(Path.GetFileNameWithoutExtension(l))).ToList();
		List<string> list = source.Where((string l) => !before.Contains(l)).ToList();
		List<string> list2 = list.Where(Matches).ToList();
		if (list2.Count == 0)
		{
			int count = list.Count;
			if (count > 0 && count <= 2)
			{
				list2 = list;
			}
		}
		if (list2.Count == 0)
		{
			list2 = source.Where((string l) => tokens.Count > 0 && tokens.All((string t) => HasWord(Path.GetFileNameWithoutExtension(l), t))).ToList();
		}
		return list2.OrderBy((string l) => Path.GetFileName(l).Length).Take(2).ToList();
		bool Matches(string l)
		{
			string n = Path.GetFileNameWithoutExtension(l);
			if (tokens.Count > 0)
			{
				return tokens.Any((string t) => HasWord(n, t));
			}
			return false;
		}
	}

	public static bool DesktopHas(ISet<string> before, IEnumerable<string> desktopNow, string lnkName)
	{
		return desktopNow.Any((string d) => !before.Contains(d) || string.Equals(Path.GetFileName(d), lnkName, StringComparison.OrdinalIgnoreCase));
	}

	public static IEnumerable<string> Tokens(string s)
	{
		return Words(s).Where((string t) =>
		{
			bool flag = t.Length >= 2;
			if (flag)
			{
				bool flag2;
				switch (t)
				{
				case "the":
				case "for":
				case "and":
				case "app":
				case "microsoft":
				case "free":
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = !flag2;
			}
			return flag;
		}).Distinct();
	}

	private static IEnumerable<string> Words(string s)
	{
		return from w in Regex.Split((s ?? "").ToLowerInvariant(), "[^\\p{L}\\p{N}+]+")
			where w.Length > 0
			select w;
	}

	public static bool HasWord(string name, string token)
	{
		return Words(name).Any((string w) => w == token || (token.Length >= 4 && w.StartsWith(token, StringComparison.Ordinal)));
	}
}
