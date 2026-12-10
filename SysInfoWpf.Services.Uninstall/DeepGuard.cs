using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.Uninstall;

internal static class DeepGuard
{
	private static readonly HashSet<string> DenyLeaf = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"WindowsApps", "ModifiableWindowsApps", "Windows Defender", "Windows Defender Advanced Threat Protection", "Windows Security", "Windows NT", "Windows Mail", "Windows Media Player", "Windows Photo Viewer", "Windows Sidebar",
		"WindowsPowerShell", "Internet Explorer", "Common Files", "dotnet", "MSBuild", "Reference Assemblies", "Microsoft Shared", "Package Cache", "Packages", "Programs",
		"Microsoft", "Windows", "Temp", "Uninstall Information", "Application Data", "Start Menu", "Desktop", "Documents", "Downloads", "Pictures",
		"Music", "Videos", "OneDrive", "Default", "Public", "All Users", "SystemApps", "Crashpad", "D3DSCache", "History",
		"INetCache", "PackageManagement", "Comms", "ConnectedDevicesPlatform", "Publishers"
	};

	private static readonly HashSet<string> ProtectedServices = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"WinDefend", "WdNisSvc", "WdNisDrv", "WdFilter", "WdBoot", "Sense", "SecurityHealthService", "wscsvc", "mpssvc", "BFE",
		"EventLog", "RpcSs", "RpcEptMapper", "DcomLaunch", "LSM", "Schedule", "Winmgmt", "TrustedInstaller", "msiserver", "wuauserv",
		"BITS", "CryptSvc", "Dhcp", "Dnscache", "nsi", "Tcpip", "AFD", "Netlogon", "SamSs", "PlugPlay",
		"Power", "ProfSvc", "Themes", "AudioSrv", "AudioEndpointBuilder", "W32Time", "WSearch", "Spooler", "LanmanServer", "LanmanWorkstation",
		"VaultSvc", "KeyIso", "gpsvc", "UserManager", "CoreMessagingRegistrar", "StateRepository", "AppXSvc", "ClipSVC", "wlidsvc"
	};

	private static readonly Regex GuidKey = new Regex("^\\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\\}$", RegexOptions.CultureInvariant);

	private static readonly HashSet<string> ProtectedClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"*", "CLSID", "Interface", "TypeLib", "AppID", "Directory", "Folder", "Drive", "AllFilesystemObjects", "exefile",
		"lnkfile", "batfile", "cmdfile", "comfile", "dllfile", "txtfile", "htmlfile", "http", "https", "ftp",
		"mailto", "Unknown", "SystemFileAssociations", "Applications", "Installer", "Local Settings", "MIME", "PROTOCOLS", "Wow6432Node", "WOW6432Node",
		"regedit", "Msi.Package", "Msi.Patch", "inffile", "jsfile", "vbsfile", "Paint.Picture", "giffile", "jpegfile", "pngfile",
		"InternetShortcut", "ShellEx", "DesktopBackground", "Network", "Printers", "CompressedFolder", "SearchFolder", "Microsoft.PowerShellScript.1"
	};

	private static string T(string p)
	{
		return (p ?? "").Trim().Trim('"').TrimEnd('\\');
	}

	private static bool Same(string a, string b)
	{
		if (!string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b))
		{
			return string.Equals(T(a), T(b), StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static bool InOrSame(string p, string dir)
	{
		if (!string.IsNullOrEmpty(dir))
		{
			if (!Same(p, dir))
			{
				return LeftoverRules.Inside(T(p), T(dir));
			}
			return true;
		}
		return false;
	}

	public static bool Forbidden(string path, DeepEnv env)
	{
		string p = T(path);
		if (p.Length < 4 || !Path.IsPathFullyQualified(p))
		{
			return true;
		}
		if (Same(p, Path.GetPathRoot(p)))
		{
			return true;
		}
		if (InOrSame(p, env.WindowsDir))
		{
			return true;
		}
		string[] array = new string[2] { env.CommonFiles, env.CommonFilesX86 };
		foreach (string text in array)
		{
			if (!string.IsNullOrEmpty(text) && (Same(p, text) || InOrSame(p, Path.Combine(text, "Microsoft Shared")) || InOrSame(p, Path.Combine(text, "microsoft shared"))))
			{
				return true;
			}
		}
		if (!string.IsNullOrEmpty(env.SelfDir) && (InOrSame(p, env.SelfDir) || LeftoverRules.Inside(T(env.SelfDir), p)))
		{
			return true;
		}
		if (!string.IsNullOrEmpty(env.UserProfile) && (Same(p, env.UserProfile) || Same(p, Path.GetDirectoryName(T(env.UserProfile)))))
		{
			return true;
		}
		foreach (string item in env.AllowedRoots.Concat(new string[7] { env.ProgramFiles, env.ProgramFilesX86, env.ProgramData, env.AppData, env.LocalAppData, env.StartMenu, env.CommonStartMenu }))
		{
			if (Same(p, item))
			{
				return true;
			}
		}
		if (!string.IsNullOrEmpty(env.UserProfile) && LeftoverRules.Inside(T(env.UserProfile), p))
		{
			return true;
		}
		if (env.AllowedRoots.Any((string r) => LeftoverRules.Inside(T(r), p)))
		{
			return true;
		}
		return false;
	}

	public static bool FolderAllowed(string path, DeepEnv env, bool installDir = false)
	{
		string p = T(path);
		if (Forbidden(p, env))
		{
			return false;
		}
		string text = (from r in env.AllowedRoots
			where LeftoverRules.Inside(p, T(r))
			orderby r.Length descending
			select r).FirstOrDefault();
		if (text == null)
		{
			return false;
		}
		string fileName = Path.GetFileName(p);
		if (fileName.Length == 0 || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
		{
			return false;
		}
		bool flag = string.Equals(Path.GetDirectoryName(p)?.TrimEnd('\\'), T(text), StringComparison.OrdinalIgnoreCase);
		if (Same(text, env.Packages))
		{
			if (flag && fileName.Contains('_'))
			{
				return !fileName.StartsWith("Microsoft.Windows", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
		if (DenyLeaf.Contains(fileName))
		{
			return false;
		}
		if (flag && !installDir)
		{
			if (LeftoverRules.Blocked.Contains(fileName))
			{
				return false;
			}
			if (fileName.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) || fileName.StartsWith("Windows", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
		}
		return true;
	}

	public static bool FileAllowed(string path, DeepEnv env)
	{
		string p = T(path);
		if (Forbidden(p, env))
		{
			return false;
		}
		if (!env.AllowedRoots.Any((string r) => LeftoverRules.Inside(p, T(r))))
		{
			return false;
		}
		string text = Path.GetExtension(p).ToLowerInvariant();
		bool flag = env.ShortcutRoots.Any((string r) => LeftoverRules.Inside(p, T(r)));
		if (flag)
		{
			bool flag2 = ((text == ".lnk" || text == ".url") ? true : false);
			flag = !flag2;
		}
		if (flag)
		{
			return false;
		}
		return !(text == ".sys");
	}

	public static bool ServiceAllowed(string name)
	{
		if (!string.IsNullOrWhiteSpace(name) && name.IndexOfAny(new char[2] { '\\', '/' }) < 0)
		{
			return !ProtectedServices.Contains(name.Trim());
		}
		return false;
	}

	public static bool TaskAllowed(string name)
	{
		string text = (name ?? "").Trim();
		if (text.Length > 1 && !text.StartsWith("\\Microsoft\\", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("Microsoft\\", StringComparison.OrdinalIgnoreCase))
		{
			return !text.Contains("..");
		}
		return false;
	}

	private static string[] Segs(string path)
	{
		return (path ?? "").Replace('/', '\\').Trim('\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
	}

	private static bool Eq(string a, string b)
	{
		return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
	}

	private static bool ProgIdOk(string id)
	{
		if (LeftoverRules.OkName(id.Replace(".", "x").Replace("+", "x")) && !id.StartsWith(".") && !ProtectedClasses.Contains(id) && !id.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase) && !id.StartsWith("Windows.", StringComparison.OrdinalIgnoreCase))
		{
			return !id.StartsWith("ms-", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static bool RegKeyAllowed(string root, string path, ICollection<string> ownServices = null)
	{
		bool flag;
		switch (root)
		{
		case "HKLM64":
		case "HKLM32":
		case "HKCU":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			return false;
		}
		string[] s = Segs(path);
		if (s.Length < 2 || s.Any((string x) => Eq(x, "WOW6432Node") || x == "." || x == ".."))
		{
			return false;
		}
		if (Eq(s[0], "SYSTEM"))
		{
			if (root != "HKCU" && s.Length == 4 && Eq(s[1], "CurrentControlSet") && Eq(s[2], "Services") && ServiceAllowed(s[3]) && ownServices != null)
			{
				return ownServices.Any((string o) => Eq(o, s[3]));
			}
			return false;
		}
		if (!Eq(s[0], "SOFTWARE"))
		{
			return false;
		}
		if (Eq(s[1], "Microsoft"))
		{
			if (s.Length == 6 && Eq(s[2], "Windows") && Eq(s[3], "CurrentVersion"))
			{
				if (Eq(s[4], "Uninstall"))
				{
					return s[5].Trim().Length > 0;
				}
				if (Eq(s[4], "App Paths"))
				{
					if (s[5].EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
					{
						return s[5].Length > 4;
					}
					return false;
				}
			}
			return false;
		}
		if (Eq(s[1], "Classes"))
		{
			if (s.Length == 4 && Eq(s[2], "CLSID"))
			{
				return GuidKey.IsMatch(s[3]);
			}
			if (s.Length == 4 && Eq(s[2], "Applications"))
			{
				if (s[3].EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
				{
					return s[3].Length > 4;
				}
				return false;
			}
			if (s.Length >= 6 && Eq(s[^2], "ContextMenuHandlers") && Eq(s[^3], "shellex"))
			{
				return s[^1].Trim().Length > 0;
			}
			if (s.Length == 3)
			{
				return ProgIdOk(s[2]);
			}
			return false;
		}
		if (LeftoverRules.Blocked.Contains(s[1]) && s.Length == 2)
		{
			return false;
		}
		if (Eq(s[1], "Policies") || Eq(s[1], "Classes") || Eq(s[1], "Clients") || Eq(s[1], "RegisteredApplications") || Eq(s[1], "Wow6432Node"))
		{
			return false;
		}
		if (s.Length > 3)
		{
			return false;
		}
		return s.Skip(1).All((string x) => x.Trim().Length >= 2 && x.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
	}

	public static bool RegValueAllowed(string root, string path, string value)
	{
		bool flag;
		switch (root)
		{
		case "HKLM64":
		case "HKLM32":
		case "HKCU":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag || string.IsNullOrEmpty(value) || Eq(value, "MRUList"))
		{
			return false;
		}
		string[] array = Segs(path);
		if (array.Length == 5 && Eq(array[0], "SOFTWARE") && Eq(array[1], "Microsoft") && Eq(array[2], "Windows") && Eq(array[3], "CurrentVersion") && (Eq(array[4], "Run") || Eq(array[4], "RunOnce")))
		{
			return true;
		}
		if (array.Length == 8 && Eq(array[0], "SOFTWARE") && Eq(array[1], "Microsoft") && Eq(array[2], "Windows") && Eq(array[3], "CurrentVersion") && Eq(array[4], "Explorer") && Eq(array[5], "FileExts") && array[6].StartsWith(".") && (Eq(array[7], "OpenWithProgids") || Eq(array[7], "OpenWithList")))
		{
			return true;
		}
		if (array.Length == 4 && Eq(array[0], "SOFTWARE") && Eq(array[1], "Classes") && array[2].StartsWith(".") && Eq(array[3], "OpenWithProgids"))
		{
			return true;
		}
		return false;
	}

	public static bool Allowed(DeepItem it, DeepEnv env, ICollection<string> ownServices = null)
	{
		if (it == null)
		{
			return false;
		}
		switch (it.Kind)
		{
		case DeepKind.Folder:
			return FolderAllowed(it.Path, env, it.Why == DeepWhy.InstallDir);
		case DeepKind.Shortcut:
		case DeepKind.File:
			return FileAllowed(it.Path, env);
		case DeepKind.Registry:
			return RegKeyAllowed(it.Root, it.Path, ownServices);
		case DeepKind.Startup:
		case DeepKind.RegValue:
			return RegValueAllowed(it.Root, it.Path, it.Value);
		case DeepKind.Service:
		case DeepKind.Driver:
			return ServiceAllowed(it.Name) && (it.Why == DeepWhy.MissingTarget || !InOrSame(it.Target, env.WindowsDir));
		case DeepKind.Task:
			return TaskAllowed(it.Name);
		case DeepKind.Firewall:
			return !string.IsNullOrWhiteSpace(it.Name) && !string.IsNullOrWhiteSpace(it.Target) && !InOrSame(it.Target, env.WindowsDir);
		default:
			return false;
		}
	}

	public static string FolderSharedWith(string path, IEnumerable<OtherApp> others)
	{
		string text = T(path);
		foreach (OtherApp item in others ?? Enumerable.Empty<OtherApp>())
		{
			foreach (string item2 in item.Paths ?? Array.Empty<string>())
			{
				string text2 = T(item2);
				if (text2.Length >= 4 && (Same(text, text2) || LeftoverRules.Inside(text2, text) || LeftoverRules.Inside(text, text2)))
				{
					return item.Name;
				}
			}
		}
		return "";
	}

	public static string KeySharedWith(string path, IEnumerable<OtherApp> others)
	{
		string[] array = Segs(path);
		if (array.Length < 2 || !Eq(array[0], "SOFTWARE") || Eq(array[1], "Microsoft") || Eq(array[1], "Classes"))
		{
			return "";
		}
		foreach (OtherApp item in others ?? Enumerable.Empty<OtherApp>())
		{
			string text = DeepMatch.Norm(DeepMatch.CleanPublisher(item.Publisher));
			string text2 = DeepMatch.Norm(DeepMatch.Clean(item.Name));
			if (array.Length == 2 && text.Length >= 3 && DeepMatch.Norm(array[1]) == text)
			{
				return item.Name;
			}
			if (array.Length == 2 && text2.Length >= 3 && DeepMatch.Norm(array[1]) == text2)
			{
				return item.Name;
			}
			if (array.Length == 3 && text2.Length >= 3 && DeepMatch.Norm(array[2]) == text2)
			{
				return item.Name;
			}
		}
		return "";
	}
}
