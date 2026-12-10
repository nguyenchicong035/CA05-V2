using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using SysInfoWpf.Services.SoftwareCenter.Install;
using SysInfoWpf.Services.Uninstall;

namespace SysInfoWpf.Services;

internal static class UninstallEngine
{
	private const string UninstallKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall";

	private static readonly (RegistryHive, RegistryView)[] Views = new (RegistryHive, RegistryView)[4]
	{
		(RegistryHive.LocalMachine, RegistryView.Registry64),
		(RegistryHive.LocalMachine, RegistryView.Registry32),
		(RegistryHive.CurrentUser, RegistryView.Registry64),
		(RegistryHive.CurrentUser, RegistryView.Registry32)
	};

	private const int MOVEFILE_DELAY_UNTIL_REBOOT = 4;

	private static readonly (RegistryHive Hive, RegistryView View, string Key)[] RunKeys = new (RegistryHive, RegistryView, string)[5]
	{
		(RegistryHive.LocalMachine, RegistryView.Registry64, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run"),
		(RegistryHive.LocalMachine, RegistryView.Registry64, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce"),
		(RegistryHive.LocalMachine, RegistryView.Registry64, "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run"),
		(RegistryHive.CurrentUser, RegistryView.Registry64, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run"),
		(RegistryHive.CurrentUser, RegistryView.Registry64, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce")
	};

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static string NormalizeName(string s)
	{
		return Regex.Replace((s ?? "").Trim(), "\\s+", " ");
	}

	private static UninstallEntry Read(RegistryKey k, string key, RegistryHive hive, RegistryView view, string dn)
	{
		return new UninstallEntry
		{
			Name = dn,
			KeyName = key,
			Hive = hive,
			View = view,
			Publisher = ((k.GetValue("Publisher") as string) ?? "").Trim(),
			Version = ((k.GetValue("DisplayVersion") as string) ?? ""),
			Location = ((k.GetValue("InstallLocation") as string) ?? "").Trim().Trim('"'),
			Uninstall = UninstallLogic.MsiFallback(k.GetValue("UninstallString") as string, k.GetValue("WindowsInstaller") is int num && num == 1, key),
			Quiet = ((k.GetValue("QuietUninstallString") as string) ?? ""),
			DisplayIcon = ((k.GetValue("DisplayIcon") as string) ?? ""),
			InstallDate = ((k.GetValue("InstallDate") as string) ?? ""),
			ParentKey = ((k.GetValue("ParentKeyName") as string) ?? ""),
			ReleaseType = ((k.GetValue("ReleaseType") as string) ?? ""),
			SizeKb = (uint)((k.GetValue("EstimatedSize") is int num2) ? num2 : 0),
			SystemComponent = ((k.GetValue("SystemComponent") is int num3) ? num3 : 0),
			NoRemove = (k.GetValue("NoRemove") is int num4 && num4 == 1),
			KeyWritten = (string.IsNullOrWhiteSpace(k.GetValue("InstallDate") as string) ? ReadKeyWritten(k) : ((DateTime?)null))
		};
	}

	public static UninstallEntry Find(string displayName, string alternateName = null)
	{
		List<string> list = new string[2] { displayName, alternateName }.Where((string n) => !string.IsNullOrWhiteSpace(n)).Select(NormalizeName).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		(RegistryHive, RegistryView)[] views = Views;
		for (int num = 0; num < views.Length; num++)
		{
			var (registryHive, view) = views[num];
			try
			{
				using RegistryKey registryKey = RegistryKey.OpenBaseKey(registryHive, view);
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", writable: false);
				if (registryKey2 == null)
				{
					continue;
				}
				string[] subKeyNames = registryKey2.GetSubKeyNames();
				foreach (string text in subKeyNames)
				{
					using RegistryKey registryKey3 = registryKey2.OpenSubKey(text, writable: false);
					string dn = NormalizeName(registryKey3?.GetValue("DisplayName") as string);
					if (dn.Length == 0 || !list.Any((string n) => string.Equals(n, dn, StringComparison.OrdinalIgnoreCase)))
					{
						continue;
					}
					return Read(registryKey3, text, registryHive, view, dn);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("UninstallEngine.Find", ex);
			}
		}
		return null;
	}

	public static List<UninstallEntry> ListAll()
	{
		List<UninstallEntry> list = new List<UninstallEntry>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		(RegistryHive, RegistryView)[] views = Views;
		for (int i = 0; i < views.Length; i++)
		{
			var (registryHive, view) = views[i];
			try
			{
				using RegistryKey registryKey = RegistryKey.OpenBaseKey(registryHive, view);
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", writable: false);
				if (registryKey2 == null)
				{
					continue;
				}
				string[] subKeyNames = registryKey2.GetSubKeyNames();
				foreach (string text in subKeyNames)
				{
					try
					{
						using RegistryKey registryKey3 = registryKey2.OpenSubKey(text, writable: false);
						string text2 = NormalizeName(registryKey3?.GetValue("DisplayName") as string);
						if (text2.Length != 0)
						{
							UninstallEntry uninstallEntry = Read(registryKey3, text, registryHive, view, text2);
							if (hashSet.Add(text2 + "|" + uninstallEntry.Version))
							{
								list.Add(uninstallEntry);
							}
						}
					}
					catch (Exception ex)
					{
						Diag.Silent("UninstallEngine.ListAll.key", ex);
					}
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("UninstallEngine.ListAll", ex2);
			}
		}
		return list;
	}

	public static Dictionary<string, DateTime> PrefetchIndex()
	{
		try
		{
			string[] files = Directory.GetFiles(Path.Combine(Sf(Environment.SpecialFolder.Windows), "Prefetch"), "*.pf");
			if (files.Length == 0)
			{
				return null;
			}
			Dictionary<string, DateTime> dictionary = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
			string[] array = files;
			foreach (string path in array)
			{
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(path);
				int num = fileNameWithoutExtension.LastIndexOf('-');
				if (num > 0)
				{
					string key = fileNameWithoutExtension.Substring(0, num).ToUpperInvariant();
					DateTime lastWriteTime = File.GetLastWriteTime(path);
					if (!dictionary.TryGetValue(key, out var value) || lastWriteTime > value)
					{
						dictionary[key] = lastWriteTime;
					}
				}
			}
			return dictionary;
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallEngine.Prefetch", ex);
			return null;
		}
	}

	public static bool StillThere(UninstallEntry e)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(e.Hive, e.View);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + e.KeyName, writable: false);
			return registryKey2 != null;
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallEngine.StillThere", ex);
			return true;
		}
	}

	public static (string Exe, string Args)? SilentCommand(UninstallEntry e)
	{
		BloatwareService.SplitCommand(e.Quiet, out var exe, out var args);
		BloatwareService.SplitCommand(e.Uninstall, out var exe2, out var args2);
		return UninstallLogic.SilentFor(e.MsiGuid, e.Uninstall, exe, args, exe2, args2, Valid, (string f) => SoftwareInstallEngine.DetectExeKind(f) switch
		{
			SoftwareInstallEngine.ExeKind.Nsis => "nsis", 
			SoftwareInstallEngine.ExeKind.Inno => "inno", 
			SoftwareInstallEngine.ExeKind.Burn => "burn", 
			_ => "", 
		}, Environment.SystemDirectory, UninstallLogic.IsInnoKey(e.KeyName));
	}

	public static bool IsMsi(UninstallEntry e)
	{
		if (e != null)
		{
			return UninstallLogic.IsMsi(e.MsiGuid, e.Uninstall);
		}
		return false;
	}

	public static DateTime? FolderCreated(UninstallEntry e)
	{
		if (e == null)
		{
			return null;
		}
		try
		{
			string dir = Sf(Environment.SpecialFolder.Windows);
			string[] array = new string[3]
			{
				e.Location,
				Path.GetDirectoryName(UninstallLogic.ExePart(e.Uninstall)) ?? "",
				Path.GetDirectoryName(UninstallLogic.ExeFromIcon(e.DisplayIcon)) ?? ""
			};
			foreach (string text in array)
			{
				string d = (text ?? "").Trim().Trim('"');
				if (d.Length >= 4 && Path.IsPathFullyQualified(d) && !LeftoverRules.Inside(d, dir) && Directory.Exists(d))
				{
					string pathRoot = Path.GetPathRoot(d);
					if (!string.Equals(d.TrimEnd('\\'), (pathRoot ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && !Roots().Any((string r) => string.Equals(r.TrimEnd('\\'), d.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
					{
						return Directory.GetCreationTime(d);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallEngine.FolderCreated", ex);
		}
		return null;
	}

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
	private static extern int RegQueryInfoKey(SafeRegistryHandle hKey, nint cls, nint clsLen, nint reserved, nint subKeys, nint maxSubKeyLen, nint maxClassLen, nint values, nint maxValueNameLen, nint maxValueLen, nint securityDescriptor, out long lastWriteTime);

	private static DateTime? ReadKeyWritten(RegistryKey k)
	{
		try
		{
			if (k == null)
			{
				return null;
			}
			if (RegQueryInfoKey(k.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var lastWriteTime) != 0 || lastWriteTime <= 0)
			{
				return null;
			}
			return DateTime.FromFileTime(lastWriteTime);
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallEngine.KeyWritten", ex);
			return null;
		}
	}

	public static (string Exe, string Args)? InteractiveCommand(UninstallEntry e)
	{
		BloatwareService.SplitCommand(e.Uninstall, out var exe, out var args);
		return UninstallLogic.InteractiveFor(e.MsiGuid, e.Uninstall, exe, args, Valid, Environment.SystemDirectory);
	}

	private static bool Valid(string exe)
	{
		if (!string.IsNullOrWhiteSpace(exe) && Path.IsPathFullyQualified(exe))
		{
			return File.Exists(exe);
		}
		return false;
	}

	public static string Run(string exe, string args, int maxSeconds = 1800)
	{
		var (vi, en) = UninstallFlow.StopText(Run(exe, args, default, maxSeconds));
		return L(vi, en);
	}

	public static RunResult Run(string exe, string args, CancellationToken ct, int maxSeconds = 1800, CancellationToken skip = default(CancellationToken), Func<bool> doneEarly = null, bool asUser = false)
	{
		if (ct.IsCancellationRequested)
		{
			return new RunResult(RunStop.Cancelled, 0);
		}
		if (!asUser)
		{
			PortableSetup.OwnUninstall ownUninstall = PortableSetup.ParseOwnUninstall(exe, args, Environment.SystemDirectory, PortableSetup.ProgramFilesRoots());
			if ((object)ownUninstall != null)
			{
				return new RunResult(RunStop.None, PortableSetup.RunOwnUninstall(ownUninstall));
			}
		}
		if (!asUser && EvKeySetup.IsOwnUninstall(exe, args, Environment.SystemDirectory))
		{
			return new RunResult(RunStop.None, (!EvKeySetup.Uninstall(EvKeySetup.RealEnv())) ? 1 : 0);
		}
		string directoryName = Path.GetDirectoryName(exe);
		ProcessStartInfo processStartInfo = new ProcessStartInfo(exe, args ?? "")
		{
			UseShellExecute = true,
			WorkingDirectory = (string.IsNullOrEmpty(directoryName) ? Environment.SystemDirectory : directoryName)
		};
		int exitCode = 0;
		string text = UninstallLogic.WaitName(exe, Sf(Environment.SpecialFolder.Windows));
		HashSet<int> hashSet = new HashSet<int>();
		if (text.Length > 0)
		{
			Process[] processesByName = Process.GetProcessesByName(text);
			foreach (Process process in processesByName)
			{
				hashSet.Add(process.Id);
				process.Dispose();
			}
		}
		UninstallProcessWatch uninstallProcessWatch = UninstallProcessWatch.TryCreate();
		try
		{
			int error = 0;
			using Process process2 = ((asUser && ElevationService.IsElevated) ? UserProcess.Start(exe, args, processStartInfo.WorkingDirectory, out error) : Process.Start(processStartInfo));
			if (process2 == null && error != 0)
			{
				return new RunResult(RunStop.StartFailed, 0, UserProcess.Reason(error, L));
			}
			if (process2 != null)
			{
				uninstallProcessWatch?.Root(process2.Id);
			}
			Stopwatch stopwatch = Stopwatch.StartNew();
			bool flag = false;
			long num = 0L;
			while (process2 != null && !process2.WaitForExit(500))
			{
				uninstallProcessWatch?.Poll();
				if (!flag)
				{
					flag = BringToFront(process2);
				}
				if (skip.IsCancellationRequested)
				{
					KillUninstallers(process2, text, hashSet);
					return new RunResult(RunStop.Skipped, 0);
				}
				if (ct.IsCancellationRequested)
				{
					return new RunResult(RunStop.Cancelled, 0);
				}
				if (stopwatch.Elapsed.TotalSeconds > (double)maxSeconds)
				{
					return new RunResult(RunStop.Timeout, 0);
				}
				if (doneEarly == null || stopwatch.ElapsedMilliseconds - num < 2000 || (num = stopwatch.ElapsedMilliseconds) < 0 || !SafeDone(doneEarly))
				{
					continue;
				}
				try
				{
					if (!process2.HasExited)
					{
						process2.Kill(entireProcessTree: true);
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("UninstallEngine.KillDone", ex);
				}
				Diag.Log("Uninstall", "Info", "done-early: da go xong, dong tien trinh treo " + Path.GetFileName(exe));
				return new RunResult(RunStop.None, 0);
			}
			try
			{
				if (process2 != null)
				{
					exitCode = process2.ExitCode;
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("UninstallEngine.ExitCode", ex2);
			}
		}
		catch (Win32Exception ex3) when (ex3.NativeErrorCode == 1223)
		{
			return new RunResult(RunStop.UacDeclined, 0);
		}
		catch (Exception ex4)
		{
			return new RunResult(RunStop.StartFailed, 0, Diag.UserReason(ex4));
		}
		using (CancellationTokenSource cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct, skip))
		{
			if (!WaitUninstallers(text, maxSeconds, cancellationTokenSource.Token, hashSet, uninstallProcessWatch))
			{
				if (skip.IsCancellationRequested)
				{
					KillUninstallers(null, text, hashSet);
					return new RunResult(RunStop.Skipped, exitCode);
				}
				return new RunResult(ct.IsCancellationRequested ? RunStop.Cancelled : RunStop.Timeout, exitCode);
			}
		}
		return new RunResult(RunStop.None, exitCode);
	}

	private static bool SafeDone(Func<bool> f)
	{
		try
		{
			return f();
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallEngine.DoneEarly", ex);
			return false;
		}
	}

	private static bool IsUninstallerProc(string n, int pid, string selfName, ICollection<int> ignore)
	{
		if (!n.StartsWith("Au_", StringComparison.OrdinalIgnoreCase) && !n.StartsWith("Un_", StringComparison.OrdinalIgnoreCase) && !n.StartsWith("_iu", StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(n, "^unins\\d+$", RegexOptions.IgnoreCase))
		{
			if (!string.IsNullOrEmpty(selfName) && string.Equals(n, selfName, StringComparison.OrdinalIgnoreCase))
			{
				if (ignore == null)
				{
					return true;
				}
				return !ignore.Contains(pid);
			}
			return false;
		}
		return true;
	}

	private static void KillUninstallers(Process p, string selfName, ICollection<int> ignore)
	{
		try
		{
			if (p != null && !p.HasExited)
			{
				p.Kill(entireProcessTree: true);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallEngine.Kill", ex);
		}
		Process[] processes = Process.GetProcesses();
		foreach (Process process in processes)
		{
			try
			{
				if (IsUninstallerProc(process.ProcessName, process.Id, selfName, ignore))
				{
					process.Kill(entireProcessTree: true);
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("UninstallEngine.KillCopy", ex2);
			}
			finally
			{
				process.Dispose();
			}
		}
		Diag.Log("Uninstall", "Info", "skip: da ket thuc trinh go " + selfName);
	}

	public static bool WaitUninstallers(string selfName = null, int maxSeconds = 1800, CancellationToken ct = default(CancellationToken), ICollection<int> ignore = null, UninstallProcessWatch watch = null)
	{
		int num = 0;
		HashSet<int> hashSet = new HashSet<int>();
		for (int i = 0; i < maxSeconds; i++)
		{
			if (num >= 3)
			{
				break;
			}
			if (ct.IsCancellationRequested)
			{
				break;
			}
			bool flag = false;
			Process[] processes = Process.GetProcesses();
			foreach (Process process in processes)
			{
				try
				{
					if (IsUninstallerProc(process.ProcessName, process.Id, selfName, ignore))
					{
						flag = true;
						if (!hashSet.Contains(process.Id) && BringToFront(process))
						{
							hashSet.Add(process.Id);
						}
					}
				}
				catch
				{
				}
				finally
				{
					process.Dispose();
				}
			}
			if (!flag && watch != null)
			{
				flag = watch.AnyRunning();
			}
			num = ((!flag) ? (num + 1) : 0);
			Thread.Sleep(1000);
		}
		return num >= 3;
	}

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint hWnd);

	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(nint hWnd);

	[DllImport("user32.dll")]
	private static extern bool IsIconic(nint hWnd);

	[DllImport("user32.dll")]
	private static extern bool ShowWindow(nint hWnd, int cmd);

	private static bool BringToFront(Process p)
	{
		try
		{
			p.Refresh();
			nint mainWindowHandle = p.MainWindowHandle;
			if (mainWindowHandle == IntPtr.Zero || !IsWindowVisible(mainWindowHandle))
			{
				return false;
			}
			if (IsIconic(mainWindowHandle))
			{
				ShowWindow(mainWindowHandle, 9);
			}
			SetForegroundWindow(mainWindowHandle);
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallEngine.BringToFront", ex);
			return false;
		}
	}

	internal static string CleanName(string name)
	{
		return Regex.Replace(Regex.Replace(Regex.Replace(name ?? "", "\\s*[\\(\\[].*?[\\)\\]]", ""), "\\s+v?\\d+(\\.\\d+)+.*$", "", RegexOptions.IgnoreCase), "\\s+(x64|x86|64-bit|32-bit)$", "", RegexOptions.IgnoreCase).Trim();
	}

	private static bool OkName(string n)
	{
		return LeftoverRules.OkName(n);
	}

	private static string Sf(Environment.SpecialFolder f)
	{
		try
		{
			return Environment.GetFolderPath(f);
		}
		catch
		{
			return "";
		}
	}

	private static string[] Roots()
	{
		string text = Sf(Environment.SpecialFolder.LocalApplicationData);
		return new string[8]
		{
			Sf(Environment.SpecialFolder.ProgramFiles),
			Sf(Environment.SpecialFolder.ProgramFilesX86),
			Sf(Environment.SpecialFolder.CommonApplicationData),
			Sf(Environment.SpecialFolder.ApplicationData),
			text,
			(text.Length > 0) ? Path.Combine(text, "Programs") : "",
			Sf(Environment.SpecialFolder.CommonPrograms),
			Sf(Environment.SpecialFolder.Programs)
		}.Where((string r) => r.Length > 0 && Directory.Exists(r)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
	}

	internal static bool SafeFolder(string path)
	{
		try
		{
			return LeftoverRules.IsSafeFolder(Path.GetFullPath(path), Roots(), Sf(Environment.SpecialFolder.Windows), Sf(Environment.SpecialFolder.UserProfile));
		}
		catch
		{
			return false;
		}
	}

	public static string GuessInstallDir(UninstallEntry e, bool sharedUninstaller = false)
	{
		BloatwareService.SplitCommand(e.Uninstall, out var exe, out var _);
		return UninstallLogic.GuessInstallDir(e.Location, sharedUninstaller ? "" : exe, SafeFolder);
	}

	public static List<Leftover> Scan(UninstallEntry e, string installDir, LeftoverLevel level = LeftoverLevel.Moderate, IEnumerable<RelatedTarget> related = null)
	{
		List<Leftover> list = new List<Leftover>();
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string pf = Sf(Environment.SpecialFolder.ProgramFiles);
		string pf86 = Sf(Environment.SpecialFolder.ProgramFilesX86);
		string local = Sf(Environment.SpecialFolder.LocalApplicationData);
		string text = CleanName(e.Name);
		string text2 = CleanName(e.Publisher).Replace(",", "").Replace(" Inc.", "").Replace(" Inc", "")
			.Replace(" LLC", "")
			.Replace(" Ltd.", "")
			.Replace(" Corporation", "")
			.Trim();
		List<string> list2 = new string[2]
		{
			text,
			(installDir.Length > 0) ? Path.GetFileName(installDir.TrimEnd('\\')) : ""
		}.Where(OkName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		if (installDir.Length > 0)
		{
			AddFolder(installDir, isInstall: true);
		}
		if (level != LeftoverLevel.Safe)
		{
			string[] array = Roots();
			foreach (string path in array)
			{
				foreach (string item3 in list2)
				{
					AddFolder(Path.Combine(path, item3));
					if (OkName(text2) && !string.Equals(text2, item3, StringComparison.OrdinalIgnoreCase))
					{
						AddFolder(Path.Combine(path, text2, item3), isInstall: false, underPub: true);
					}
				}
			}
		}
		if (level == LeftoverLevel.Advanced)
		{
			string[] array = Roots();
			foreach (string path2 in array)
			{
				foreach (string item4 in list2.Where((string x) => x.Length >= 4))
				{
					try
					{
						string[] directories = Directory.GetDirectories(path2, item4 + "*", System.IO.SearchOption.TopDirectoryOnly);
						for (int num = 0; num < directories.Length; num++)
						{
							AddFolder(directories[num], isInstall: false, underPub: false, prefix: true);
						}
					}
					catch (Exception ex)
					{
						Diag.Silent("UninstallEngine.ScanPrefix", ex);
					}
				}
			}
		}
		(RegistryHive, RegistryView)[] array2 = new (RegistryHive, RegistryView)[3]
		{
			(RegistryHive.LocalMachine, RegistryView.Registry64),
			(RegistryHive.LocalMachine, RegistryView.Registry32),
			(RegistryHive.CurrentUser, RegistryView.Registry64)
		};
		for (int i = 0; i < array2.Length; i++)
		{
			(RegistryHive, RegistryView) tuple = array2[i];
			RegistryHive item = tuple.Item1;
			RegistryView item2 = tuple.Item2;
			List<(string, bool)> list3 = new List<(string, bool)>();
			if (level != LeftoverLevel.Safe)
			{
				foreach (string item5 in list2)
				{
					list3.Add(("SOFTWARE\\" + item5, false));
					if (OkName(text2) && !string.Equals(text2, item5, StringComparison.OrdinalIgnoreCase))
					{
						list3.Add(("SOFTWARE\\" + text2 + "\\" + item5, true));
					}
				}
			}
			if (item == e.Hive && item2 == e.View && e.KeyName.Length > 0)
			{
				list3.Add(("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + e.KeyName, true));
			}
			if (level == LeftoverLevel.Advanced)
			{
				try
				{
					using RegistryKey registryKey = RegistryKey.OpenBaseKey(item, item2);
					using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE", writable: false);
					string[] array = registryKey2?.GetSubKeyNames() ?? Array.Empty<string>();
					foreach (string sub in array)
					{
						if (OkName(sub) && list2.Any((string n) => n.Length >= 4 && sub.StartsWith(n, StringComparison.OrdinalIgnoreCase)))
						{
							list3.Add(("SOFTWARE\\" + sub, false));
						}
					}
				}
				catch (Exception ex2)
				{
					Diag.Silent("UninstallEngine.ScanRegPrefix", ex2);
				}
			}
			foreach (var (text3, flag) in list3.DistinctBy(((string Key, bool Sure) x) => x.Key, StringComparer.OrdinalIgnoreCase))
			{
				try
				{
					using RegistryKey registryKey3 = RegistryKey.OpenBaseKey(item, item2);
					using RegistryKey registryKey4 = registryKey3.OpenSubKey(text3, writable: false);
					if (registryKey4 != null)
					{
						Leftover leftover = new Leftover
						{
							Kind = LeftoverKind.Registry,
							Path = text3,
							Hive = item,
							View = item2,
							Sure = flag,
							Checked = flag
						};
						if (seen.Add(leftover.Display))
						{
							list.Add(leftover);
						}
					}
				}
				catch (Exception ex3)
				{
					Diag.Silent("UninstallEngine.ScanReg", ex3);
				}
			}
		}
		if (level != LeftoverLevel.Safe)
		{
			foreach (string item6 in new string[4]
			{
				Sf(Environment.SpecialFolder.DesktopDirectory),
				Sf(Environment.SpecialFolder.CommonDesktopDirectory),
				Sf(Environment.SpecialFolder.Startup),
				Sf(Environment.SpecialFolder.CommonStartup)
			}.Where(Directory.Exists))
			{
				foreach (string item7 in list2)
				{
					string text4 = Path.Combine(item6, item7 + ".lnk");
					if (File.Exists(text4) && seen.Add(text4))
					{
						list.Add(new Leftover
						{
							Kind = LeftoverKind.Shortcut,
							Path = text4
						});
					}
				}
			}
		}
		foreach (RelatedTarget item8 in related ?? Enumerable.Empty<RelatedTarget>())
		{
			Leftover leftover2 = item8.Kind switch
			{
				RelatedKind.Service => new Leftover
				{
					Kind = LeftoverKind.Service,
					Name = item8.Name,
					Path = item8.Path
				}, 
				RelatedKind.Task => new Leftover
				{
					Kind = LeftoverKind.Task,
					Name = item8.Name,
					Path = item8.Path
				}, 
				RelatedKind.Startup => new Leftover
				{
					Kind = LeftoverKind.Startup,
					Name = item8.Name.Substring(item8.Name.IndexOf('\\') + 1),
					Path = item8.Path,
					Hive = (item8.Name.StartsWith("HKLM", StringComparison.Ordinal) ? RegistryHive.LocalMachine : RegistryHive.CurrentUser)
				}, 
				_ => null, 
			};
			if (leftover2 != null && seen.Add(leftover2.Kind.ToString() + ":" + item8.Name))
			{
				list.Add(leftover2);
			}
		}
		return list;
		void AddFolder(string p, bool isInstall = false, bool underPub = false, bool prefix = false)
		{
			if (Directory.Exists(p) && SafeFolder(p))
			{
				string text5 = Path.GetFullPath(p).TrimEnd('\\');
				if (seen.Add(text5))
				{
					bool sure = LeftoverRules.IsSure(isInstall, uninstallKey: false, underPub, InPf(text5), prefix, shortcut: false);
					string[] childNames;
					try
					{
						childNames = Directory.GetDirectories(text5).Select(Path.GetFileName).ToArray();
					}
					catch (Exception ex4)
					{
						Diag.Silent("UninstallEngine.ScanKids", ex4);
						childNames = Array.Empty<string>();
					}
					LeftoverCategory category = LeftoverRules.Classify(text5, childNames);
					list.Add(new Leftover
					{
						Kind = LeftoverKind.Folder,
						Path = text5,
						Sure = sure,
						Category = category,
						Checked = LeftoverRules.PreTick(sure, category)
					});
				}
			}
		}
		bool InPf(string p)
		{
			if (!LeftoverRules.Inside(p, pf) && !LeftoverRules.Inside(p, pf86))
			{
				if (local.Length > 0)
				{
					return LeftoverRules.Inside(p, Path.Combine(local, "Programs"));
				}
				return false;
			}
			return true;
		}
	}

	public static (int Ok, List<string> Failed, string BackupDir) Clean(IEnumerable<Leftover> items, string appName)
	{
		bool reboot;
		return Clean(items, appName, out reboot);
	}

	public static (int Ok, List<string> Failed, string BackupDir) Clean(IEnumerable<Leftover> items, string appName, out bool reboot)
	{
		reboot = false;
		int ok = 0;
		List<string> list = new List<string>();
		string backupDir = Path.Combine(AdminBackupStore.Root, "Uninstall", DateTime.Now.ToString("yyyyMMdd-HHmmss") + "_" + Regex.Replace(appName ?? "app", "[^A-Za-z0-9._-]", "_"));
		string reg = Path.Combine(Environment.SystemDirectory, "reg.exe");
		foreach (Leftover item2 in items.Where((Leftover i) => i.Checked && i.Deep == null).OrderBy((Leftover i) =>
		{
			LeftoverKind kind = i.Kind;
			bool flag = (uint)(kind - 3) <= 2u;
			return (!flag) ? 1 : 0;
		}))
		{
			try
			{
				switch (item2.Kind)
				{
				case LeftoverKind.Folder:
					if (!SafeFolder(item2.Path))
					{
						throw new InvalidOperationException("blocked");
					}
					try
					{
						FileSystem.DeleteDirectory(item2.Path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
					}
					catch (Exception ex) when (Directory.Exists(item2.Path))
					{
						Diag.Silent("UninstallEngine.CleanFolder", ex);
					}
					if (Directory.Exists(item2.Path))
					{
						if (!DeleteOnReboot(item2.Path))
						{
							throw new IOException(L("thư mục đang được dùng, chưa xoá được", "the folder is in use and was not deleted"));
						}
						reboot = true;
					}
					break;
				case LeftoverKind.Shortcut:
					FileSystem.DeleteFile(item2.Path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
					break;
				case LeftoverKind.Service:
					if (!OkName(item2.Name))
					{
						throw new InvalidOperationException("blocked");
					}
					Export("HKLM\\SYSTEM\\CurrentControlSet\\Services\\" + item2.Name, "svc_" + item2.Name);
					Tool("sc.exe", "stop \"" + item2.Name + "\"", 30000);
					if (Tool("sc.exe", "delete \"" + item2.Name + "\"", 30000) != 0)
					{
						throw new InvalidOperationException("sc delete");
					}
					break;
				case LeftoverKind.Task:
				{
					string text = Path.Combine(Environment.SystemDirectory, "Tasks", item2.Name.TrimStart('\\'));
					if (File.Exists(text))
					{
						MkBackup();
						string text2 = Path.Combine(backupDir, ok + "_task_" + Regex.Replace(item2.Name, "[^A-Za-z0-9._-]", "_") + ".xml");
						File.Copy(text, text2, overwrite: true);
						File.WriteAllText(text2 + ".name", item2.Name);
					}
					if (Tool("schtasks.exe", "/Delete /TN \"" + item2.Name + "\" /F", 30000) != 0)
					{
						throw new InvalidOperationException("schtasks delete");
					}
					break;
				}
				case LeftoverKind.Startup:
				{
					int num = item2.Name.IndexOf('|');
					if (num <= 0)
					{
						throw new InvalidOperationException("blocked");
					}
					string text3 = item2.Name.Substring(0, num);
					string text4 = item2.Name.Substring(num + 1);
					using (RegistryKey registryKey2 = RegistryKey.OpenBaseKey(item2.Hive, RegistryView.Registry64))
					{
						using RegistryKey registryKey3 = registryKey2.OpenSubKey(text3, writable: true);
						if (registryKey3?.GetValue(text4, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string data)
						{
							MkBackup();
							File.WriteAllText(Path.Combine(backupDir, ok + "_run_" + Regex.Replace(text4, "[^A-Za-z0-9._-]", "_") + ".reg"), UninstallLogic.RegValueFile(((item2.Hive == RegistryHive.LocalMachine) ? "HKEY_LOCAL_MACHINE\\" : "HKEY_CURRENT_USER\\") + text3, text4, data, registryKey3.GetValueKind(text4) == RegistryValueKind.ExpandString), Encoding.Unicode);
						}
						registryKey3?.DeleteValue(text4, throwOnMissingValue: false);
					}
					break;
				}
				default:
				{
					string[] array = item2.Path.Split('\\');
					if (!item2.Path.StartsWith("SOFTWARE\\", StringComparison.OrdinalIgnoreCase) || array.Length < 2 || !OkName(array[^1]))
					{
						throw new InvalidOperationException("blocked");
					}
					Export(item2.Display, array[^1]);
					using (RegistryKey registryKey = RegistryKey.OpenBaseKey(item2.Hive, item2.View))
					{
						registryKey.DeleteSubKeyTree(item2.Path, throwOnMissingSubKey: false);
					}
					break;
				}
				}
				ok++;
			}
			catch (Exception ex2)
			{
				list.Add(item2.Display + ": " + ex2.Message);
				Diag.Log("Uninstall", "Warn", "clean " + item2.Display, ex2);
			}
		}
		UninstallUndoStore.Add(backupDir, appName);
		return (Ok: ok, Failed: list, BackupDir: backupDir);
		void Export(string keyDisplay, string file)
		{
			MkBackup();
			ProcessStartInfo processStartInfo = new ProcessStartInfo(reg)
			{
				UseShellExecute = false,
				CreateNoWindow = true
			};
			string[] array2 = new string[4]
			{
				"export",
				keyDisplay,
				Path.Combine(backupDir, ok + "_" + Regex.Replace(file, "[^A-Za-z0-9._-]", "_") + ".reg"),
				"/y"
			};
			foreach (string item in array2)
			{
				processStartInfo.ArgumentList.Add(item);
			}
			using Process process = Process.Start(processStartInfo);
			process?.WaitForExit(15000);
			if (process == null || process.ExitCode != 0)
			{
				throw new InvalidOperationException(L("không sao lưu được nên không xoá", "backup failed, not deleted"));
			}
		}
		void MkBackup()
		{
			AdminBackupStore.Ensure("Uninstall");
			Directory.CreateDirectory(backupDir);
		}
	}

	public static List<string> PendingUndoBackups()
	{
		return (from e in UninstallUndoStore.List()
			select e.Dir into d
			where AdminBackupStore.IsTrustedChild("Uninstall", d)
			select d).ToList();
	}

	public static (int Ok, int Failed) RestoreBackup(string backupDir)
	{
		int num = 0;
		int num2 = 0;
		if (string.IsNullOrEmpty(backupDir) || !Directory.Exists(backupDir))
		{
			return (Ok: 0, Failed: 0);
		}
		if (!AdminBackupStore.IsTrustedChild("Uninstall", backupDir))
		{
			Diag.Log("Uninstall", "Warn", "undo: bo qua thu muc sao luu khong an toan " + backupDir);
			return (Ok: 0, Failed: 1);
		}
		string[] files = Directory.GetFiles(backupDir, "*.reg");
		foreach (string text in files)
		{
			if (Tool("reg.exe", "import \"" + text + "\"", 30000) == 0)
			{
				num++;
			}
			else
			{
				num2++;
			}
		}
		files = Directory.GetFiles(backupDir, "*_task_*.xml");
		foreach (string text2 in files)
		{
			string value = (File.Exists(text2 + ".name") ? File.ReadAllText(text2 + ".name").Trim() : ("\\" + Regex.Replace(Path.GetFileNameWithoutExtension(text2), "^\\d+_task_", "")));
			if (Tool("schtasks.exe", $"/Create /TN \"{value}\" /XML \"{text2}\" /F", 30000) == 0)
			{
				num++;
			}
			else
			{
				num2++;
			}
		}
		if (num2 == 0)
		{
			UninstallUndoStore.Remove(backupDir);
		}
		return (Ok: num, Failed: num2);
	}

	private static int Tool(string exe, string args, int ms)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), args)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			if (process == null)
			{
				return -1;
			}
			ProcUtil.Read(process, ms, out var _);
			return process.HasExited ? process.ExitCode : (-1);
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallEngine.Tool " + exe, ex);
			return -1;
		}
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool MoveFileEx(string existing, string newName, int flags);

	private static bool DeleteOnReboot(string dir)
	{
		if (!SafeFolder(dir))
		{
			return false;
		}
		bool flag = false;
		try
		{
			foreach (string item in Directory.EnumerateFiles(dir, "*", System.IO.SearchOption.AllDirectories))
			{
				if (File.Exists(item))
				{
					try
					{
						File.Delete(item);
					}
					catch
					{
						flag |= MoveFileEx(item, null, 4);
					}
				}
			}
			foreach (string item2 in (from x in Directory.EnumerateDirectories(dir, "*", System.IO.SearchOption.AllDirectories)
				orderby x.Length descending
				select x).Append(dir))
			{
				flag |= MoveFileEx(item2, null, 4);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallEngine.DeleteOnReboot", ex);
		}
		return flag;
	}

	public static List<RelatedTarget> FindRelated(string installDir)
	{
		if (string.IsNullOrWhiteSpace(installDir))
		{
			return new List<RelatedTarget>();
		}
		List<(int, string, string)> list = new List<(int, string, string)>();
		Process[] processes = Process.GetProcesses();
		foreach (Process process in processes)
		{
			try
			{
				string text = process.MainModule?.FileName ?? "";
				if (text.Length > 0)
				{
					list.Add((process.Id, process.ProcessName, text));
				}
			}
			catch
			{
			}
			finally
			{
				process.Dispose();
			}
		}
		List<(string, string)> list2 = new List<(string, string)>();
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SYSTEM\\CurrentControlSet\\Services", writable: false);
			string[] array = registryKey2?.GetSubKeyNames() ?? Array.Empty<string>();
			foreach (string text2 in array)
			{
				try
				{
					using RegistryKey registryKey3 = registryKey2.OpenSubKey(text2, writable: false);
					if (registryKey3?.GetValue("ImagePath") is string text3)
					{
						list2.Add((text2, text3.StartsWith("\\??\\") ? text3.Substring(4) : text3));
					}
				}
				catch
				{
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("UninstallEngine.Services", ex);
		}
		List<(string, string)> list3 = new List<(string, string)>();
		try
		{
			string text4 = Path.Combine(Environment.SystemDirectory, "Tasks");
			foreach (string item2 in Directory.EnumerateFiles(text4, "*", System.IO.SearchOption.AllDirectories))
			{
				try
				{
					string text5 = XDocument.Load(item2).Descendants().FirstOrDefault((XElement x) => x.Name.LocalName == "Command")?.Value;
					if (!string.IsNullOrWhiteSpace(text5))
					{
						list3.Add((item2.Substring(text4.Length), text5.Trim()));
					}
				}
				catch
				{
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("UninstallEngine.Tasks", ex2);
		}
		List<(string, string)> list4 = new List<(string, string)>();
		(RegistryHive, RegistryView, string)[] runKeys = RunKeys;
		for (int i = 0; i < runKeys.Length; i++)
		{
			var (registryHive, view, text6) = runKeys[i];
			try
			{
				using RegistryKey registryKey4 = RegistryKey.OpenBaseKey(registryHive, view);
				using RegistryKey registryKey5 = registryKey4.OpenSubKey(text6, writable: false);
				string[] array = registryKey5?.GetValueNames() ?? Array.Empty<string>();
				foreach (string text7 in array)
				{
					if (registryKey5.GetValue(text7) is string item)
					{
						list4.Add((((registryHive == RegistryHive.LocalMachine) ? "HKLM\\" : "HKCU\\") + text6 + "|" + text7, item));
					}
				}
			}
			catch (Exception ex3)
			{
				Diag.Silent("UninstallEngine.Run", ex3);
			}
		}
		return RelatedTargets.Pick(installDir, SafeFolder(installDir), Sf(Environment.SpecialFolder.Windows), Environment.ProcessPath ?? "", list, list2, list3, list4);
	}

	public static int StopRelated(IEnumerable<RelatedTarget> targets)
	{
		int num = 0;
		foreach (RelatedTarget target in targets)
		{
			try
			{
				switch (target.Kind)
				{
				case RelatedKind.Process:
				{
					using (Process process = Process.GetProcessById(target.Pid))
					{
						if (string.Equals(process.MainModule?.FileName, target.Path, StringComparison.OrdinalIgnoreCase))
						{
							process.Kill(entireProcessTree: true);
							process.WaitForExit(10000);
						}
					}
					break;
				}
				case RelatedKind.Service:
					Tool("sc.exe", "stop \"" + target.Name + "\"", 30000);
					if (Tool("sc.exe", "config \"" + target.Name + "\" start= disabled", 30000) != 0)
					{
						num++;
					}
					break;
				case RelatedKind.Task:
					if (Tool("schtasks.exe", "/Change /TN \"" + target.Name + "\" /Disable", 30000) != 0)
					{
						num++;
					}
					break;
				}
			}
			catch (ArgumentException)
			{
			}
			catch (Exception ex2)
			{
				num++;
				Diag.Log("Uninstall", "Warn", "stop " + target.Kind.ToString() + " " + target.Name, ex2);
			}
		}
		return num;
	}
}
