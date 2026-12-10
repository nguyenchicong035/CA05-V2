using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.Uninstall;

internal static class UninstallLogic
{
	public const long LargeBytes = 524288000L;

	public const int RareDays = 60;

	private static readonly Regex Kb = new Regex("\\bKB\\d{6,8}\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex DriverRx = new Regex("\\bdriver\\b|windows driver package|chipset|\\bINF\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RuntimeRx = new Regex("visual c\\+\\+ .*(redistributable|runtime)|\\.net (core |desktop |asp\\.net core )?(runtime|framework|host|sdk)|windows desktop runtime|asp\\.net core|webview2 runtime|directx|vcredist|visual studio .*runtime|windows app runtime|windows sdk|universal crt", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex AnyDeskExe = new Regex("^AnyDesk[^\\\\/]*\\.exe$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex InnoFlags = new Regex("(?<=^|\\s)/(VERYSILENT|SILENT|SUPPRESSMSGBOXES|NORESTART)(?=\\s|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex GuidRx = new Regex("\\{[0-9A-Fa-f\\-]{36}\\}", RegexOptions.CultureInvariant);

	public static bool IsSystem(string name, int systemComponent, string parentKey, string releaseType)
	{
		if (systemComponent != 1 && string.IsNullOrWhiteSpace(parentKey) && !Regex.IsMatch(releaseType ?? "", "update|hotfix|service pack", RegexOptions.IgnoreCase) && !Kb.IsMatch(name ?? "") && !DriverRx.IsMatch(name ?? ""))
		{
			return IsRuntime(name);
		}
		return true;
	}

	public static bool IsRuntime(string name)
	{
		return RuntimeRx.IsMatch(name ?? "");
	}

	public static bool KnownSilent(string uninstall, string quiet, string keyName)
	{
		if (!string.IsNullOrWhiteSpace(quiet))
		{
			return true;
		}
		string text = uninstall ?? "";
		if (text.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0 && Regex.IsMatch(keyName + " " + text, "\\{[0-9A-Fa-f\\-]{36}\\}"))
		{
			return true;
		}
		string text2 = ExePart(text);
		string fileName = Path.GetFileName(text2);
		if (!Regex.IsMatch(fileName, "^unins\\d+\\.exe$", RegexOptions.IgnoreCase) && (!string.Equals(fileName, "Update.exe", StringComparison.OrdinalIgnoreCase) || !text.Contains("--uninstall")) && !IsChromiumSetup(fileName, text))
		{
			return VendorSilent(text2, text).HasValue;
		}
		return true;
	}

	public static bool IsChromiumSetup(string exeFile, string args)
	{
		if (string.Equals(Path.GetFileName(exeFile ?? ""), "setup.exe", StringComparison.OrdinalIgnoreCase))
		{
			return Regex.IsMatch(args ?? "", "(^|\\s)--uninstall(\\s|$)", RegexOptions.IgnoreCase);
		}
		return false;
	}

	public static (string Exe, string Args)? SilentFor(string msiGuid, string uninstall, string quietExe, string quietArgs, string exe, string args, Func<string, bool> valid, Func<string, string> kind, string systemDir, bool innoKey = false)
	{
		if (IsMsi(msiGuid, uninstall))
		{
			return MsiSilent(msiGuid, systemDir);
		}
		if (EvKeySetup.IsOwnUninstall(exe, args, systemDir))
		{
			return (exe, args ?? "");
		}
		if (EvKeySetup.IsOwnUninstall(quietExe, quietArgs, systemDir))
		{
			return (quietExe, quietArgs ?? "");
		}
		if (!string.IsNullOrEmpty(quietExe) && (valid(quietExe) || IsBareCommand(quietExe)))
		{
			return (IsInnoFile(quietExe) || (innoKey && SameFile(quietExe, exe))) ? (quietExe, InnoSilentArgs(quietArgs)) : (quietExe, quietArgs ?? "");
		}
		if (string.IsNullOrEmpty(exe) || !valid(exe))
		{
			return null;
		}
		if (args == null)
		{
			args = "";
		}
		string fileName = Path.GetFileName(exe);
		if (IsInnoFile(exe) | innoKey)
		{
			return (exe, InnoSilentArgs(args));
		}
		(string, string)? tuple = VendorSilent(exe, args);
		if (tuple.HasValue)
		{
			(string, string) valueOrDefault = tuple.GetValueOrDefault();
			var (text, _) = valueOrDefault;
			if (text != null)
			{
				string item = valueOrDefault.Item2;
				if (item != null)
				{
					return (text, item);
				}
			}
		}
		if (string.Equals(fileName, "Update.exe", StringComparison.OrdinalIgnoreCase) && args.Contains("--uninstall"))
		{
			return (exe, args + " -s");
		}
		if (IsChromiumSetup(fileName, args))
		{
			return (exe, (args.IndexOf("--force-uninstall", StringComparison.OrdinalIgnoreCase) >= 0) ? args.Trim() : (args + " --force-uninstall").Trim());
		}
		return kind(exe) switch
		{
			"nsis" => ((string Exe, string Args)?)(exe, (args + " /S").Trim()), 
			"inno" => (exe, InnoSilentArgs(args)), 
			"burn" => (exe, ((args.Contains("/uninstall") ? args : (args + " /uninstall")) + " /quiet /norestart").Trim()), 
			_ => null, 
		};
	}

	public static (string Exe, string Args)? VendorSilent(string exe, string args)
	{
		string fileName = Path.GetFileName(exe ?? "");
		if (args == null)
		{
			args = "";
		}
		if (AnyDeskExe.IsMatch(fileName) && Regex.IsMatch(args, "(^|\\s)--uninstall(\\s|$)", RegexOptions.IgnoreCase))
		{
			return (exe, Regex.Replace(args, "(^|\\s)--uninstall(?=\\s|$)", "$1--remove", RegexOptions.IgnoreCase).Trim());
		}
		if (string.Equals(fileName, "uninstall.exe", StringComparison.OrdinalIgnoreCase) && string.Equals(Path.GetFileName(Path.GetDirectoryName(exe ?? "") ?? ""), "TeamViewer", StringComparison.OrdinalIgnoreCase))
		{
			return (exe, Regex.IsMatch(args, "(^|\\s)/S(\\s|$)") ? args.Trim() : (args + " /S").Trim());
		}
		return null;
	}

	public static bool EndsWhenGone(string exe, string args)
	{
		if (AnyDeskExe.IsMatch(Path.GetFileName(exe ?? "")))
		{
			return Regex.IsMatch(args ?? "", "(^|\\s)--remove(\\s|$)", RegexOptions.IgnoreCase);
		}
		return false;
	}

	public static bool GoneNow(bool keyStillThere, bool exeExists)
	{
		if (!keyStillThere)
		{
			return !exeExists;
		}
		return false;
	}

	public static bool ShouldSearchAll(UninstallFilter current, string query, int inCurrent, int inAll)
	{
		if (current != UninstallFilter.All && !string.IsNullOrWhiteSpace(query) && inCurrent == 0)
		{
			return inAll > 0;
		}
		return false;
	}

	public static bool StoreIsBloat(bool scanSaysBloat, bool inCatalog, bool installedByQa98, DateTime? installed, DateTime? osInstalled, int graceDays = 3)
	{
		if (!scanSaysBloat | inCatalog | installedByQa98)
		{
			return false;
		}
		if (installed.HasValue)
		{
			DateTime valueOrDefault = installed.GetValueOrDefault();
			if (osInstalled.HasValue && valueOrDefault > osInstalled.GetValueOrDefault().AddDays(graceDays))
			{
				return false;
			}
		}
		return true;
	}

	public static bool IsMsi(string msiGuid, string uninstall)
	{
		if (!string.IsNullOrEmpty(msiGuid))
		{
			return (uninstall ?? "").IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return false;
	}

	public static (string Exe, string Args) MsiSilent(string msiGuid, string systemDir)
	{
		return (Exe: Path.Combine(systemDir ?? "", "msiexec.exe"), Args: "/x " + msiGuid + " /qn /norestart");
	}

	public static bool IsInnoFile(string exe)
	{
		return Regex.IsMatch(Path.GetFileName(exe ?? ""), "^unins\\d+\\.exe$", RegexOptions.IgnoreCase);
	}

	public static bool IsInnoKey(string keyName)
	{
		return (keyName ?? "").EndsWith("_is1", StringComparison.OrdinalIgnoreCase);
	}

	private static bool SameFile(string a, string b)
	{
		if (!string.IsNullOrEmpty(a))
		{
			return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static string InnoSilentArgs(string args)
	{
		return (Regex.Replace(InnoFlags.Replace(args ?? "", ""), "\\s+", " ").Trim() + " /VERYSILENT /SUPPRESSMSGBOXES /NORESTART").Trim();
	}

	public static bool ShowSilent(bool knownSilent, bool msi, bool machineWide, bool elevated)
	{
		if (knownSilent)
		{
			if (msi & machineWide)
			{
				return elevated;
			}
			return true;
		}
		return false;
	}

	public static (string Exe, string Args)? InteractiveFor(string msiGuid, string uninstall, string exe, string args, Func<string, bool> valid, string systemDir)
	{
		if (EvKeySetup.IsOwnUninstall(exe, args, systemDir))
		{
			return (exe, args ?? "");
		}
		if (IsMsi(msiGuid, uninstall))
		{
			return (Path.Combine(systemDir, "msiexec.exe"), "/x " + msiGuid);
		}
		if (string.IsNullOrWhiteSpace(exe) || (!valid(exe) && !IsBareCommand(exe)))
		{
			return null;
		}
		return (exe, args ?? "");
	}

	public static string UndoAppList(IEnumerable<string> apps, int max = 8)
	{
		List<string> list = (from n in apps ?? Enumerable.Empty<string>()
			where !string.IsNullOrWhiteSpace(n)
			select n.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		return string.Join(", ", list.Take(max)) + ((list.Count > max) ? $"… (+{list.Count - max})" : "");
	}

	public static string MsiGuidOf(string keyName, string uninstall)
	{
		Match match = GuidRx.Match(uninstall ?? "");
		if (!match.Success)
		{
			return GuidRx.Match(keyName ?? "").Value;
		}
		return match.Value;
	}

	public static string RegValueFile(string key, string name, string data, bool expand)
	{
		string text = (expand ? ("hex(2):" + string.Join(",", from b in Encoding.Unicode.GetBytes(data + "\0")
			select b.ToString("x2"))) : ("\"" + Esc(data) + "\""));
		return "Windows Registry Editor Version 5.00\r\n\r\n[" + key + "]\r\n\"" + Esc(name) + "\"=" + text + "\r\n";
		static string Esc(string x)
		{
			return (x ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
		}
	}

	public static string GuessInstallDir(string location, string uninstallExe, Func<string, bool> safe)
	{
		location = (location ?? "").Trim().Trim('"');
		if (location.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
		{
			location = Path.GetDirectoryName(location) ?? "";
		}
		if (location.Length > 0 && safe(location))
		{
			return location;
		}
		if (!string.IsNullOrWhiteSpace(uninstallExe) && Path.IsPathFullyQualified(uninstallExe))
		{
			string directoryName = Path.GetDirectoryName(uninstallExe);
			if (directoryName != null && Path.GetFileName(directoryName).Equals("uninstall", StringComparison.OrdinalIgnoreCase))
			{
				directoryName = Path.GetDirectoryName(directoryName);
			}
			if (directoryName != null && safe(directoryName))
			{
				return directoryName;
			}
		}
		return "";
	}

	public static HashSet<string> SharedUninstallers(IEnumerable<string> uninstallCommands)
	{
		return new HashSet<string>(from g in (from x in uninstallCommands.Select(ExePart)
				where x.Length > 0 && Path.IsPathFullyQualified(x)
				select x).GroupBy((string x) => x, StringComparer.OrdinalIgnoreCase)
			where g.Count() > 1
			select g.Key, StringComparer.OrdinalIgnoreCase);
	}

	public static string MsiFallback(string uninstall, bool windowsInstaller, string keyName)
	{
		string text;
		if (!(string.IsNullOrWhiteSpace(uninstall) & windowsInstaller) || !Regex.IsMatch(keyName ?? "", "^\\{[0-9A-Fa-f\\-]{36}\\}$"))
		{
			text = uninstall;
			if (text == null)
			{
				return "";
			}
		}
		else
		{
			text = "MsiExec.exe /X" + keyName;
		}
		return text;
	}

	public static bool IsBareCommand(string exe)
	{
		if (!string.IsNullOrWhiteSpace(exe))
		{
			return exe.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
		}
		return false;
	}

	public static string WaitName(string exe, string windowsDir)
	{
		if (!string.IsNullOrWhiteSpace(exe) && Path.IsPathFullyQualified(exe) && !LeftoverRules.Inside(exe, windowsDir))
		{
			return Path.GetFileNameWithoutExtension(exe);
		}
		return "";
	}

	public static RunOutcome AfterRun(bool msi, int exitCode, bool stillThere)
	{
		if (!stillThere)
		{
			return RunOutcome.Gone;
		}
		return (!msi) ? RunOutcome.TryNext : (exitCode switch
		{
			1605 => RunOutcome.Orphan, 
			1618 => RunOutcome.Busy, 
			_ => RunOutcome.TryNext, 
		});
	}

	public static bool IsBroken(string uninstall, Func<string, bool> fileExists, string systemDir = null)
	{
		string text = (uninstall ?? "").Trim();
		if (text.Length == 0)
		{
			return true;
		}
		if (EvKeySetup.IsOwnUninstall(text, systemDir ?? Environment.SystemDirectory))
		{
			return false;
		}
		if (text.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("rundll32", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return false;
		}
		string text2 = ExePart(text);
		if (text2.Length > 0 && Path.IsPathFullyQualified(text2))
		{
			return !fileExists(text2);
		}
		return false;
	}

	public static string ExePart(string cmd)
	{
		string text = Environment.ExpandEnvironmentVariables((cmd ?? "").Trim());
		if (text.StartsWith("\""))
		{
			int num = text.IndexOf('"', 1);
			if (num <= 0)
			{
				return text.Trim('"');
			}
			return text.Substring(1, num - 1);
		}
		int num2 = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
		if (num2 <= 0)
		{
			return text.Split(' ')[0];
		}
		return text.Substring(0, num2 + 4);
	}

	public static string ExeFromIcon(string displayIcon)
	{
		string text = (displayIcon ?? "").Trim().Trim('"');
		int num = text.LastIndexOf(',');
		if (num > 0 && !text.Substring(num + 1).Contains('\\'))
		{
			text = text.Substring(0, num).Trim().Trim('"');
		}
		string fileName = Path.GetFileName(text);
		if (!text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(fileName, "^(unins|uninst|uninstall|setup|update)", RegexOptions.IgnoreCase))
		{
			return "";
		}
		return text;
	}

	public static DateTime? ParseDate(string s)
	{
		if (!DateTime.TryParseExact((s ?? "").Trim(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var result) || result.Year <= 1990)
		{
			return null;
		}
		return result;
	}

	public static DateTime? InstallDateOf(string registryDate, DateTime? history, DateTime? folderCreated, DateTime? keyWritten, DateTime now)
	{
		DateTime? dateTime = ParseDate(registryDate);
		if (dateTime.HasValue)
		{
			return dateTime.GetValueOrDefault();
		}
		DateTime?[] array = new DateTime?[3] { history, folderCreated, keyWritten };
		for (int i = 0; i < array.Length; i++)
		{
			DateTime? dateTime2 = array[i];
			if (dateTime2.HasValue)
			{
				DateTime valueOrDefault = dateTime2.GetValueOrDefault();
				if (valueOrDefault.Year > 1990 && valueOrDefault <= now.AddDays(1.0))
				{
					return valueOrDefault;
				}
			}
		}
		return null;
	}

	public static DateTime? HistoryDate(string displayName, IEnumerable<(string Name, string WingetId, DateTime Utc)> installs, Func<string, string> clean = null)
	{
		string n = Norm(displayName);
		if (n.Length == 0 || installs == null)
		{
			return null;
		}
		DateTime? dateTime = null;
		foreach (var install in installs)
		{
			string item = install.Name;
			string item2 = install.WingetId;
			DateTime item3 = install.Utc;
			string cand = (string.IsNullOrEmpty(item2) ? "" : item2.Substring(item2.LastIndexOf('.') + 1));
			if (!Hit(item) && !Hit(cand))
			{
				continue;
			}
			DateTime dateTime2 = DateTime.SpecifyKind(item3, DateTimeKind.Utc).ToLocalTime();
			if (dateTime.HasValue)
			{
				DateTime value = dateTime2;
				DateTime? dateTime3 = dateTime;
				if (!(value > dateTime3))
				{
					continue;
				}
			}
			dateTime = dateTime2;
		}
		return dateTime;
		bool Hit(string s)
		{
			string text = Norm(s);
			if (text.Length == 0)
			{
				return false;
			}
			if (text == n)
			{
				return true;
			}
			if (Math.Min(text.Length, n.Length) < 4)
			{
				return false;
			}
			if (!n.StartsWith(text + " ", StringComparison.Ordinal))
			{
				return text.StartsWith(n + " ", StringComparison.Ordinal);
			}
			return true;
		}
		string Norm(string s)
		{
			return ToolsSearchCore.Normalize(((clean ?? ((Func<string, string>)((string x) => x)))(s ?? "") ?? "").Trim());
		}
	}

	public static DateTime? LastUsed(string exe, IReadOnlyDictionary<string, DateTime> index)
	{
		if (index == null || string.IsNullOrEmpty(exe))
		{
			return null;
		}
		if (!index.TryGetValue(Path.GetFileName(exe).ToUpperInvariant(), out var value))
		{
			return null;
		}
		return value;
	}

	public static bool IsRare(InstalledApp a, bool prefetchReadable, DateTime now)
	{
		DateTime? lastUsed = a.LastUsed;
		if (lastUsed.HasValue)
		{
			DateTime valueOrDefault = lastUsed.GetValueOrDefault();
			return (now - valueOrDefault).TotalDays > 60.0;
		}
		if (prefetchReadable && a.Exe.Length > 0)
		{
			lastUsed = a.InstallDate;
			if (lastUsed.HasValue)
			{
				DateTime valueOrDefault2 = lastUsed.GetValueOrDefault();
				return (now - valueOrDefault2).TotalDays > 60.0;
			}
		}
		return false;
	}

	public static bool Match(InstalledApp a, UninstallFilter f, DateTime now, bool prefetchReadable)
	{
		switch (f)
		{
		case UninstallFilter.Recent7:
		{
			DateTime? installDate = a.InstallDate;
			int result2;
			if (installDate.HasValue)
			{
				DateTime valueOrDefault2 = installDate.GetValueOrDefault();
				result2 = (((now.Date - valueOrDefault2.Date).TotalDays <= 7.0) ? 1 : 0);
			}
			else
			{
				result2 = 0;
			}
			return (byte)result2 != 0;
		}
		case UninstallFilter.Recent30:
		{
			DateTime? installDate = a.InstallDate;
			int result;
			if (installDate.HasValue)
			{
				DateTime valueOrDefault = installDate.GetValueOrDefault();
				result = (((now.Date - valueOrDefault.Date).TotalDays <= 30.0) ? 1 : 0);
			}
			else
			{
				result = 0;
			}
			return (byte)result != 0;
		}
		case UninstallFilter.Large:
			return a.SizeBytes >= 524288000;
		case UninstallFilter.Rare:
			return IsRare(a, prefetchReadable, now);
		case UninstallFilter.Bloat:
			return a.Bloat;
		case UninstallFilter.Store:
			return a.Store;
		case UninstallFilter.Silent:
			return a.Silent;
		case UninstallFilter.Broken:
			return a.Broken;
		default:
			return true;
		}
	}

	public static bool Search(InstalledApp a, string query)
	{
		string text = ToolsSearchCore.Normalize((query ?? "").Trim());
		if (text.Length == 0)
		{
			return true;
		}
		InlineArray4<string> buffer = default;
		buffer[0] = a.Name;
		buffer[1] = a.Publisher;
		buffer[2] = a.Version;
		buffer[3] = a.InstallDir;
		string hay = ToolsSearchCore.Normalize(string.Join(" ", (ReadOnlySpan<string?>)buffer));
		return text.Split(' ', StringSplitOptions.RemoveEmptyEntries).All((string w) => hay.Contains(w, StringComparison.Ordinal));
	}

	public static bool Shown(InstalledApp a, bool showSystem)
	{
		if (!showSystem && a.SystemComp)
		{
			return a.Selected;
		}
		return true;
	}

	public static List<InstalledApp> Apply(IEnumerable<InstalledApp> all, UninstallFilter f, string query, bool showSystem, UninstallSort sort, DateTime now, bool prefetchReadable)
	{
		IEnumerable<InstalledApp> source = all.Where((InstalledApp a) => Shown(a, showSystem) && Match(a, f, now, prefetchReadable) && Search(a, query));
		StringComparer currentCultureIgnoreCase = StringComparer.CurrentCultureIgnoreCase;
		return (sort switch
		{
			UninstallSort.Size => (IEnumerable<InstalledApp>)source.OrderByDescending((InstalledApp a) => a.SizeBytes).ThenBy((InstalledApp a) => a.Name, currentCultureIgnoreCase), 
			UninstallSort.Date => source.OrderByDescending((InstalledApp a) => a.InstallDate ?? DateTime.MinValue).ThenBy((InstalledApp a) => a.Name, currentCultureIgnoreCase), 
			UninstallSort.NameDesc => source.OrderByDescending((InstalledApp a) => a.Name, currentCultureIgnoreCase), 
			UninstallSort.SizeAsc => (from a in source
				orderby a.SizeBytes <= 0, a.SizeBytes
				select a).ThenBy((InstalledApp a) => a.Name, currentCultureIgnoreCase), 
			UninstallSort.DateAsc => (from a in source
				orderby !a.InstallDate.HasValue, a.InstallDate
				select a).ThenBy((InstalledApp a) => a.Name, currentCultureIgnoreCase), 
			UninstallSort.Publisher => source.OrderBy((InstalledApp a) => string.IsNullOrWhiteSpace(a.Publisher)).ThenBy((InstalledApp a) => a.Publisher, currentCultureIgnoreCase).ThenBy((InstalledApp a) => a.Name, currentCultureIgnoreCase), 
			_ => source.OrderBy((InstalledApp a) => a.Name, currentCultureIgnoreCase), 
		}).ToList();
	}

	public static int Count(IEnumerable<InstalledApp> all, UninstallFilter f, string query, bool showSystem, DateTime now, bool prefetchReadable)
	{
		return all.Count((InstalledApp a) => Shown(a, showSystem) && Match(a, f, now, prefetchReadable) && Search(a, query));
	}

	public static List<InstalledApp> Merge(IEnumerable<InstalledApp> win32, IEnumerable<InstalledApp> store)
	{
		List<InstalledApp> list = win32.ToList();
		HashSet<string> names = new HashSet<string>(list.Select((InstalledApp a) => ToolsSearchCore.Normalize(a.Name)), StringComparer.Ordinal);
		list.AddRange(store.Where((InstalledApp s) => names.Add(ToolsSearchCore.Normalize(s.Name))));
		return list;
	}
}
