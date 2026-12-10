using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SysInfoWpf.Services.SoftwareCenter;

namespace SysInfoWpf.Services.Uninstall;

internal static class DeepMatch
{
	public static readonly HashSet<string> Generic = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"microsoft", "windows", "update", "updater", "updates", "common", "files", "file", "program", "programs",
		"software", "the", "for", "and", "app", "apps", "application", "free", "inc", "llc",
		"ltd", "corp", "corporation", "company", "co", "gmbh", "sa", "bv", "ag", "limited",
		"x64", "x86", "64", "32", "bit", "version", "edition", "setup", "installer", "install",
		"data", "system", "systems", "tools", "tool", "service", "services", "helper", "client", "desktop",
		"runtime", "driver", "drivers", "package", "packages", "component", "components", "plugin", "plugins", "pro",
		"professional", "home", "standard", "user", "local", "temp", "cache", "logs", "log", "config",
		"settings", "support", "manager", "center", "centre", "security", "technologies", "technology", "international", "group",
		"studio", "developer", "development", "games", "game", "online", "web", "net", "en", "us",
		"vn", "and", "of", "by"
	};

	public static string Norm(string s)
	{
		return Regex.Replace(ToolsSearchCore.Normalize(s ?? ""), "[^\\p{L}\\p{N}+]+", "");
	}

	public static string Clean(string name)
	{
		return Regex.Replace(Regex.Replace(Regex.Replace(name ?? "", "\\s*[\\(\\[].*?[\\)\\]]", ""), "\\s+v?\\d+(\\.\\d+)+.*$", "", RegexOptions.IgnoreCase), "\\s+(x64|x86|64-bit|32-bit)$", "", RegexOptions.IgnoreCase).Trim();
	}

	public static string CleanPublisher(string p)
	{
		return Regex.Replace(Regex.Replace(Clean(p).Replace(",", " "), "\\b(inc|llc|ltd|limited|corp|corporation|gmbh|co|s\\.?\\s*r\\.?\\s*o|spol|a\\.?s|ag|bv|sa|pte|plc)\\b\\.?", " ", RegexOptions.IgnoreCase), "\\s+", " ").Trim(new char[3] { ' ', '.', '-' });
	}

	public static List<string> Tokens(string s)
	{
		return (from t in DesktopShortcutLogic.Tokens(s)
			where !Generic.Contains(t)
			select t).ToList();
	}

	public static DeepNames Names(string name, string publisher, IEnumerable<string> dirs, string mainExe)
	{
		DeepNames deepNames = new DeepNames
		{
			Product = Clean(name),
			Publisher = CleanPublisher(publisher),
			Folder = ((dirs ?? Enumerable.Empty<string>()).Select((string d) => Path.GetFileName((d ?? "").TrimEnd('\\'))).FirstOrDefault((string f) => !string.IsNullOrEmpty(f) && LeftoverRules.OkName(f)) ?? ""),
			Exe = (string.IsNullOrEmpty(mainExe) ? "" : Path.GetFileNameWithoutExtension(mainExe))
		};
		deepNames.Tokens = Tokens(deepNames.Product);
		return deepNames;
	}

	public static NameHit Classify(string candidate, DeepNames n)
	{
		if (n == null || string.IsNullOrWhiteSpace(candidate))
		{
			return NameHit.None;
		}
		string c = Norm(Clean(candidate));
		string raw = Norm(candidate);
		if (c.Length < 3)
		{
			return NameHit.None;
		}
		if (Generic.Contains(c))
		{
			return NameHit.None;
		}
		if (Eq(n.Product) || Eq(n.Folder) || (Norm(n.Exe).Length >= 4 && Eq(n.Exe)) || (n.Publisher.Length > 0 && Eq(n.Publisher + " " + n.Product)))
		{
			return NameHit.Exact;
		}
		if (n.Publisher.Length > 0 && Eq(n.Publisher) && !Generic.Contains(Norm(n.Publisher)))
		{
			return NameHit.Publisher;
		}
		List<string> tokens = n.Tokens;
		if (tokens.Count == 0)
		{
			return NameHit.None;
		}
		if ((tokens.Count >= 2 || tokens[0].Length >= 4) && tokens.All((string t) => DesktopShortcutLogic.HasWord(candidate, t)))
		{
			return NameHit.AllWords;
		}
		if (tokens.Any((string t) => t.Length >= 4 && DesktopShortcutLogic.HasWord(candidate, t)))
		{
			return NameHit.OneWord;
		}
		return NameHit.None;
		bool Eq(string x)
		{
			string text = Norm(x);
			if (text.Length >= 3)
			{
				if (!(text == c))
				{
					return text == raw;
				}
				return true;
			}
			return false;
		}
	}

	public static bool InAny(string path, IEnumerable<string> dirs)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return false;
		}
		string p = path.Trim().Trim('"').TrimEnd('\\');
		return (dirs ?? Enumerable.Empty<string>()).Any((string d) => !string.IsNullOrWhiteSpace(d) && (string.Equals(p, d.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || LeftoverRules.Inside(p, d)));
	}

	public static string ImageOf(string cmd, string windowsDir)
	{
		string text = (cmd ?? "").Trim();
		if (text.StartsWith("\\??\\"))
		{
			text = text.Substring(4);
		}
		if (text.StartsWith("\\SystemRoot\\", StringComparison.OrdinalIgnoreCase))
		{
			text = Path.Combine(windowsDir ?? "", text.Substring(12));
		}
		else if (text.StartsWith("system32\\", StringComparison.OrdinalIgnoreCase) || text.StartsWith("SysWOW64\\", StringComparison.OrdinalIgnoreCase))
		{
			text = Path.Combine(windowsDir ?? "", text);
		}
		string text2 = UninstallLogic.ExePart(text);
		if (text2.Length == 0)
		{
			return "";
		}
		if (!text2.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
		{
			int num = text.IndexOf(".sys", StringComparison.OrdinalIgnoreCase);
			int num2 = text.IndexOf(".dll", StringComparison.OrdinalIgnoreCase);
			int num3 = new int[2] { num, num2 }.Where((int i) => i > 0).DefaultIfEmpty(-1).Min();
			if (num3 > 0 && !text.StartsWith("\""))
			{
				text2 = text.Substring(0, num3 + 4);
			}
		}
		return text2.Trim('"');
	}
}
