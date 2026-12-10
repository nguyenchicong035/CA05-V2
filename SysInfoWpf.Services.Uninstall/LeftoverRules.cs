using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.Uninstall;

internal static class LeftoverRules
{
	public static readonly HashSet<string> Blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"Microsoft", "Windows", "Classes", "Policies", "Wow6432Node", "Clients", "RegisteredApplications", "Common Files", "Programs", "Packages",
		"Temp", "Intel", "AMD", "NVIDIA", "NVIDIA Corporation", "Realtek", "Google", "Mozilla", "Apple", "Adobe",
		"Oracle", "Package Cache", "Installer", "Microsoft Office", "Windows NT", "Users", "Public", "Default", "System", "System32",
		"SysWOW64", "Program Files", "Program Files (x86)", "ProgramData", "AppData", "Local", "Roaming", "LocalLow", "Start Menu", "Startup",
		"Desktop", "Documents", "Downloads", "x64", "x86", "bin", "Run", "RunOnce", "Services", "CurrentVersion",
		"Uninstall", "Software"
	};

	private static readonly Regex CacheName = new Regex("cache|crash|^(logs?|temp|tmp)$|\\blogs?\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly HashSet<string> PersonalMarkers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"User Data", "Profiles", "tdata", "ZaloData", "Local Storage", "IndexedDB", "Session Storage", "Saved Games", "Saved", "Saves",
		"SaveGames", "SaveData", "Save"
	};

	public static bool OkName(string n)
	{
		if (!string.IsNullOrWhiteSpace(n) && n.Trim().Length >= 3 && !Blocked.Contains(n.Trim()))
		{
			return n.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
		}
		return false;
	}

	public static bool Inside(string path, string dir)
	{
		if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(dir))
		{
			return false;
		}
		string text = dir.TrimEnd('\\') + "\\";
		if (path.StartsWith(text, StringComparison.OrdinalIgnoreCase))
		{
			return path.Length > text.Length;
		}
		return false;
	}

	public static bool IsSafeFolder(string full, IEnumerable<string> roots, string windowsDir, string profile)
	{
		if (string.IsNullOrWhiteSpace(full))
		{
			return false;
		}
		full = full.TrimEnd('\\');
		if (full.Length < 8)
		{
			return false;
		}
		if (!string.IsNullOrEmpty(windowsDir) && (string.Equals(full, windowsDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || Inside(full, windowsDir)))
		{
			return false;
		}
		if (!string.IsNullOrEmpty(profile) && string.Equals(full, profile.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		if (!OkName(Path.GetFileName(full)))
		{
			return false;
		}
		return roots.Any((string r) => Inside(full, r));
	}

	public static bool IsSure(bool installDir, bool uninstallKey, bool underPublisher, bool inProgramFiles, bool prefixMatch, bool shortcut)
	{
		if (!prefixMatch)
		{
			return installDir | uninstallKey | underPublisher | inProgramFiles | shortcut;
		}
		return false;
	}

	public static bool PreTick(bool sure, LeftoverCategory category)
	{
		if (sure)
		{
			return category != LeftoverCategory.Personal;
		}
		return false;
	}

	public static LeftoverCategory Classify(string path, IEnumerable<string> childNames = null)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return LeftoverCategory.Program;
		}
		string[] segs = path.Replace('/', '\\').TrimEnd('\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
		if (segs.Length == 0)
		{
			return LeftoverCategory.Program;
		}
		if (CacheName.IsMatch(segs[^1]))
		{
			return LeftoverCategory.Cache;
		}
		int num = Idx(new string[2] { "AppData", "Roaming" });
		int num2 = Idx(new string[3] { "AppData", "Local", "Programs" });
		int num3 = Idx(new string[2] { "AppData", "Local" });
		int num4 = Idx(new string[2] { "AppData", "LocalLow" });
		int num5 = Math.Max(Idx(new string[1] { "Documents" }), Idx(new string[1] { "Saved Games" }));
		int val = new int[5] { num, num2, num3, num4, num5 }.Max();
		if (segs.Skip(Math.Max(val, 1)).Any(PersonalMarkers.Contains))
		{
			return LeftoverCategory.Personal;
		}
		if (childNames != null && childNames.Any((string c) => c != null && PersonalMarkers.Contains(c.Trim())))
		{
			return LeftoverCategory.Personal;
		}
		if (num5 > 0 && num5 < segs.Length)
		{
			return LeftoverCategory.Personal;
		}
		if (num4 > 0 && num4 < segs.Length)
		{
			return LeftoverCategory.Personal;
		}
		if (num2 > 0 && num2 < segs.Length)
		{
			return LeftoverCategory.Program;
		}
		if (num > 0 && num < segs.Length)
		{
			return LeftoverCategory.Personal;
		}
		return LeftoverCategory.Program;
		int Idx(params string[] seq)
		{
			int i;
			for (i = 0; i + seq.Length <= segs.Length; i++)
			{
				if (seq.Select((string s, int k) => string.Equals(segs[i + k], s, StringComparison.OrdinalIgnoreCase)).All((bool b) => b))
				{
					return i + seq.Length;
				}
			}
			return -1;
		}
	}

	public static bool ForceNameOk(string cleanName)
	{
		if (OkName(cleanName))
		{
			return cleanName.Trim().Length >= 4;
		}
		return false;
	}
}
