using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services;

internal static class PortableSetup
{
	public sealed class Env
	{
		public string ProgramFiles = "";

		public string DesktopDir = "";

		public string StartMenuDir = "";

		public Action<string, string> CreateShortcut = (string lnk, string exe) =>
		{
		};

		public Action<ArpEntry> WriteArp = (ArpEntry _) =>
		{
		};

		public string System32 = Environment.SystemDirectory;

		public bool Is64BitOs = Environment.Is64BitOperatingSystem;
	}

	public sealed class ArpEntry
	{
		public string KeyName = "";

		public string DisplayName = "";

		public string DisplayVersion = "";

		public string Publisher = "";

		public string InstallLocation = "";

		public string DisplayIcon = "";

		public string UninstallString = "";
	}

	public readonly record struct Outcome(bool Ok, string Vi, string En, string Dir);

	public sealed record OwnUninstall(string Dir, string[] Links, string KeyName, bool Reg64);

	public const string UninstallRoot = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall";

	private static readonly Regex OwnUninstallArgs = new Regex("^/d /c rd /s /q \"(?<dir>[^\"]+)\"(?: & del /f /q \"(?<lnk>[^\"]+\\.lnk)\")* & \"(?<reg>[^\"]+)\" delete \"HKLM\\\\" + Regex.Escape("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall") + "\\\\(?<key>CA05\\.Portable\\.[A-Za-z0-9._-]+)\" /f(?<r64> /reg:64)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static Env RealEnv(Action<string, string> createShortcut)
	{
		return new Env
		{
			ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
			DesktopDir = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
			StartMenuDir = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
			CreateShortcut = createShortcut,
			WriteArp = WriteArpReal
		};
	}

	public static SoftwareVersion PickVersion(SoftwarePackage pkg, CpuArch arch)
	{
		List<SoftwareVersion> list = pkg?.Versions;
		if (list == null || list.Count == 0)
		{
			return null;
		}
		return list.Find((SoftwareVersion v) => v != null && v.Invalid.Length == 0 && v.Arch == arch) ?? list.Find((SoftwareVersion v) => v != null && v.Invalid.Length == 0 && (v.Arch == CpuArch.Neutral || v.Arch == CpuArch.Unknown)) ?? list.Find((SoftwareVersion v) => v != null);
	}

	public static ArpEntry BuildArp(SoftwarePackage pkg, SoftwareVersion ver, string programFiles, string dest, string exe, string lnk, string fallbackVersion, string system32, bool is64BitOs, string startLnk = null)
	{
		string text = new string((((pkg?.Slug ?? "").Length > 0) ? pkg.Slug : (Path.GetFileName(dest) ?? "app")).Select((char c) => (!char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_' && c != '.') ? '_' : c).ToArray());
		string text2 = (ver?.Detect?.DisplayName ?? "").Trim();
		string text3 = (ver?.Detect?.Publisher ?? "").Trim();
		string displayName;
		if (text2.Length > 0)
		{
			displayName = text2;
		}
		else if (string.IsNullOrWhiteSpace(pkg?.NameEn))
		{
			displayName = ((!string.IsNullOrWhiteSpace(pkg?.NameVi)) ? pkg.NameVi.Trim() : Path.GetFileName(dest));
		}
		else
		{
			displayName = pkg.NameEn.Trim();
		}
		string text4 = (ver?.Version ?? "").Trim();
		if (!SoftwareDetectLogic.CompareVersions(text4, text4).HasValue)
		{
			text4 = (fallbackVersion ?? "").Trim();
		}
		ArpEntry arpEntry = new ArpEntry
		{
			KeyName = "CA05.Portable." + text,
			DisplayName = displayName,
			DisplayVersion = text4,
			Publisher = ((text3.Length > 0) ? text3 : (pkg?.Publisher ?? "").Trim()),
			InstallLocation = dest,
			DisplayIcon = (exe ?? "")
		};
		if (SafeUninstallTarget(programFiles, dest) && !HasCmdSpecial(dest) && (lnk == null || !HasCmdSpecial(lnk)) && (startLnk == null || !HasCmdSpecial(startLnk)) && !string.IsNullOrEmpty(system32))
		{
			string value = Path.Combine(system32, "cmd.exe");
			string value2 = Path.Combine(system32, "reg.exe");
			arpEntry.UninstallString = $"\"{value}\" /d /c rd /s /q \"{dest}\"" + ((lnk != null) ? (" & del /f /q \"" + lnk + "\"") : "") + ((startLnk != null) ? (" & del /f /q \"" + startLnk + "\"") : "") + $" & \"{value2}\" delete \"HKLM\\{"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall"}\\{arpEntry.KeyName}\" /f" + (is64BitOs ? " /reg:64" : "");
		}
		return arpEntry;
	}

	private static bool HasCmdSpecial(string s)
	{
		return s.IndexOfAny(new char[8] { '%', '"', '^', '&', '|', '<', '>', '!' }) >= 0;
	}

	public static OwnUninstall ParseOwnUninstall(string exe, string args, string system32, params string[] programFilesRoots)
	{
		if (string.IsNullOrEmpty(exe) || string.IsNullOrEmpty(args) || string.IsNullOrEmpty(system32))
		{
			return null;
		}
		if (!string.Equals(exe, Path.Combine(system32, "cmd.exe"), StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		Match match = OwnUninstallArgs.Match(args.Trim());
		if (!match.Success)
		{
			return null;
		}
		if (!string.Equals(match.Groups["reg"].Value, Path.Combine(system32, "reg.exe"), StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		string dir = match.Groups["dir"].Value;
		if (!(programFilesRoots ?? Array.Empty<string>()).Any((string pf) => SafeUninstallTarget(pf, dir)))
		{
			return null;
		}
		string[] array = match.Groups["lnk"].Captures.Select((Capture c) => c.Value).ToArray();
		if (array.Any((string l) => !Path.IsPathFullyQualified(l)))
		{
			return null;
		}
		return new OwnUninstall(dir, array, match.Groups["key"].Value, match.Groups["r64"].Success);
	}

	public static string[] ProgramFilesRoots()
	{
		return new string[3]
		{
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
			Environment.GetEnvironmentVariable("ProgramW6432") ?? ""
		}.Where((string s) => !string.IsNullOrEmpty(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
	}

	public static int RunOwnUninstall(OwnUninstall u)
	{
		if (u == null)
		{
			return 1;
		}
		try
		{
			if (Directory.Exists(u.Dir))
			{
				Directory.Delete(u.Dir, recursive: true);
			}
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			Diag.Silent("Portable.Uninstall.dir", ex);
		}
		string[] links = u.Links;
		int i;
		for (i = 0; i < links.Length; i++)
		{
			string path = links[i];
			try
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
			}
			catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException)
			{
				Diag.Silent("Portable.Uninstall.lnk", ex2);
			}
		}
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, u.Reg64 ? RegistryView.Registry64 : RegistryView.Default);
			using (RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + u.KeyName))
			{
				if (registryKey2 != null)
				{
					goto end_IL_00f2;
				}
				i = 1;
				goto end_IL_00d9;
				end_IL_00f2:;
			}
			registryKey.DeleteSubKeyTree("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + u.KeyName, throwOnMissingSubKey: false);
			i = 0;
			end_IL_00d9:;
		}
		catch (Exception ex3) when (ex3 is IOException || ex3 is UnauthorizedAccessException || ex3 is SecurityException || ex3 is ArgumentException)
		{
			Diag.Silent("Portable.Uninstall.reg", ex3);
			i = 1;
		}
		return i;
	}

	private static bool SafeUninstallTarget(string programFiles, string dest)
	{
		if (string.IsNullOrEmpty(programFiles) || string.IsNullOrEmpty(dest))
		{
			return false;
		}
		try
		{
			string b = Path.GetFullPath(programFiles).TrimEnd('\\');
			string path = Path.GetFullPath(dest).TrimEnd('\\');
			string fileName = Path.GetFileName(path);
			return fileName.Length > 0 && fileName != "." && fileName != ".." && string.Equals(Path.GetDirectoryName(path)?.TrimEnd('\\'), b, StringComparison.OrdinalIgnoreCase);
		}
		catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
		{
			return false;
		}
	}

	private static void WriteArpReal(ArpEntry e)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
			using RegistryKey registryKey2 = registryKey.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + e.KeyName);
			registryKey2.SetValue("DisplayName", e.DisplayName);
			if (e.DisplayVersion.Length > 0)
			{
				registryKey2.SetValue("DisplayVersion", e.DisplayVersion);
			}
			if (e.Publisher.Length > 0)
			{
				registryKey2.SetValue("Publisher", e.Publisher);
			}
			registryKey2.SetValue("InstallLocation", e.InstallLocation);
			if (e.DisplayIcon.Length > 0)
			{
				registryKey2.SetValue("DisplayIcon", e.DisplayIcon);
			}
			if (e.UninstallString.Length > 0)
			{
				registryKey2.SetValue("UninstallString", e.UninstallString);
				registryKey2.SetValue("QuietUninstallString", e.UninstallString);
			}
			registryKey2.SetValue("NoModify", 1, RegistryValueKind.DWord);
			registryKey2.SetValue("NoRepair", 1, RegistryValueKind.DWord);
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException)
		{
			Diag.Silent("Portable.Arp", ex);
		}
	}

	private static string ExeVersion(string exe)
	{
		if (string.IsNullOrEmpty(exe))
		{
			return "";
		}
		try
		{
			FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(exe);
			return (versionInfo.ProductVersion ?? versionInfo.FileVersion ?? "").Trim();
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
		{
			return "";
		}
	}

	public static Outcome Install(string staged, SoftwarePackage pkg, CpuArch arch, Env env, SoftwareVersion version = null)
	{
		string text = PortableDetect.FolderName(pkg?.NameEn, pkg?.NameVi, pkg?.Slug ?? "app");
		string text2 = Path.Combine(env.ProgramFiles, text);
		try
		{
			if (string.IsNullOrEmpty(env.ProgramFiles) || !Directory.Exists(staged))
			{
				return new Outcome(Ok: false, "Không tìm thấy bản đã giải nén.", "The extracted copy was not found.", "");
			}
			Directory.CreateDirectory(text2);
			if ((File.GetAttributes(text2) & FileAttributes.ReparsePoint) != 0)
			{
				return new Outcome(Ok: false, "Thư mục " + text2 + " là liên kết — không ghi vào đó.", "The folder " + text2 + " is a link — not writing into it.", "");
			}
			string text3 = staged;
			if (Directory.GetFiles(text3).Length == 0)
			{
				string[] directories = Directory.GetDirectories(text3);
				if (directories != null && directories.Length == 1)
				{
					text3 = directories[0];
				}
			}
			string[] files = Directory.GetFiles(text3, "*", SearchOption.AllDirectories);
			foreach (string text4 in files)
			{
				string text5 = Path.Combine(text2, Path.GetRelativePath(text3, text4));
				Directory.CreateDirectory(Path.GetDirectoryName(text5));
				if (text4.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || text4.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || !File.Exists(text5) || !IsUserConfig(text5))
				{
					File.Copy(text4, text5, overwrite: true);
				}
			}
			try
			{
				Directory.Delete(staged, recursive: true);
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
				Diag.Silent("Portable.Staging", ex);
			}
			string text6 = PortableDetect.MainExe(text2, pkg?.NameEn, pkg?.Slug, arch);
			string text7 = ((text6 != null && env.DesktopDir.Length > 0) ? Path.Combine(env.DesktopDir, text + ".lnk") : null);
			string text8 = ((text7 != null && !string.IsNullOrEmpty(env.StartMenuDir)) ? Path.Combine(env.StartMenuDir, text + ".lnk") : null);
			try
			{
				env.WriteArp?.Invoke(BuildArp(pkg, version ?? PickVersion(pkg, arch), env.ProgramFiles, text2, text6, text7, ExeVersion(text6), env.System32, env.Is64BitOs, text8));
			}
			catch (Exception ex2)
			{
				Diag.Silent("Portable.Arp", ex2);
			}
			if (text7 != null)
			{
				env.CreateShortcut(text7, text6);
				bool flag = false;
				if (text8 != null)
				{
					try
					{
						env.CreateShortcut(text8, text6);
						flag = true;
					}
					catch (Exception ex3)
					{
						Diag.Silent("Portable.StartMenu", ex3);
					}
				}
				return flag ? new Outcome(Ok: true, "Đã đưa vào " + text2 + " · đã tạo lối tắt trên Desktop và Start", "Placed in " + text2 + " · Desktop and Start shortcuts created", text2) : new Outcome(Ok: true, "Đã đưa vào " + text2 + " · đã tạo lối tắt trên Desktop", "Placed in " + text2 + " · desktop shortcut created", text2);
			}
			return new Outcome(Ok: true, "Đã đưa vào " + text2 + " · không rõ tệp chạy chính nên chưa tạo lối tắt", "Placed in " + text2 + " · main program unclear, no shortcut created", text2);
		}
		catch (Exception ex4) when (ex4 is IOException || ex4 is UnauthorizedAccessException)
		{
			Diag.Log("Portable", "Warn", "install " + text, ex4);
			return new Outcome(Ok: false, "Không ghi được vào " + text2 + " (tệp đang mở?). Đóng ứng dụng rồi thử lại.", "Could not write to " + text2 + " (file in use?). Close the app and try again.", "");
		}
	}

	private static bool IsUserConfig(string path)
	{
		switch (Path.GetExtension(path).ToLowerInvariant())
		{
		case ".ini":
		case ".txt":
		case ".xml":
		case ".cfg":
		case ".dat":
		case ".conf":
		case ".json":
		case ".tree":
		case ".config":
		case ".sqlite":
		case ".db":
			return true;
		default:
			return false;
		}
	}
}
