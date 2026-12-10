using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Win32;

namespace SysInfoWpf.Services.Uninstall;

internal static class DeepSystem
{
	private static string Sf(Environment.SpecialFolder f)
	{
		try
		{
			return Environment.GetFolderPath(f);
		}
		catch (Exception)
		{
			return "";
		}
	}

	public static DeepEnv Env()
	{
		string text = Sf(Environment.SpecialFolder.UserProfile);
		return new DeepEnv
		{
			WindowsDir = Sf(Environment.SpecialFolder.Windows),
			ProgramFiles = Sf(Environment.SpecialFolder.ProgramFiles),
			ProgramFilesX86 = Sf(Environment.SpecialFolder.ProgramFilesX86),
			ProgramData = Sf(Environment.SpecialFolder.CommonApplicationData),
			AppData = Sf(Environment.SpecialFolder.ApplicationData),
			LocalAppData = Sf(Environment.SpecialFolder.LocalApplicationData),
			LocalLow = ((text.Length > 0) ? Path.Combine(text, "AppData", "LocalLow") : ""),
			StartMenu = Sf(Environment.SpecialFolder.StartMenu),
			CommonStartMenu = Sf(Environment.SpecialFolder.CommonStartMenu),
			Desktop = Sf(Environment.SpecialFolder.DesktopDirectory),
			CommonDesktop = Sf(Environment.SpecialFolder.CommonDesktopDirectory),
			Temp = Path.GetTempPath().TrimEnd('\\'),
			UserProfile = text,
			SelfDir = AppContext.BaseDirectory.TrimEnd('\\'),
			CommonFiles = Sf(Environment.SpecialFolder.CommonProgramFiles),
			CommonFilesX86 = Sf(Environment.SpecialFolder.CommonProgramFilesX86)
		};
	}

	public static DeepSystemView ReadSystem(bool firewall = true)
	{
		DeepSystemView deepSystemView = new DeepSystemView();
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SYSTEM\\CurrentControlSet\\Services", writable: false);
			string[] array = registryKey2?.GetSubKeyNames() ?? Array.Empty<string>();
			foreach (string name in array)
			{
				try
				{
					using RegistryKey registryKey3 = registryKey2.OpenSubKey(name, writable: false);
					if (registryKey3?.GetValue("ImagePath", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string name2)
					{
						int num = ((registryKey3.GetValue("Type") is int num2) ? num2 : 0);
						deepSystemView.Services.Add(new DeepService(name, Environment.ExpandEnvironmentVariables(name2), (num & 3) != 0, (registryKey3.GetValue("DisplayName") as string) ?? ""));
					}
				}
				catch (Exception)
				{
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("DeepSystem.Services", ex2);
		}
		try
		{
			string text = Path.Combine(Environment.SystemDirectory, "Tasks");
			foreach (string item in Directory.EnumerateFiles(text, "*", SearchOption.AllDirectories))
			{
				try
				{
					string text2 = XDocument.Load(item).Descendants().FirstOrDefault((XElement x) => x.Name.LocalName == "Command")?.Value;
					if (!string.IsNullOrWhiteSpace(text2))
					{
						deepSystemView.Tasks.Add(new DeepTask(item.Substring(text.Length), Environment.ExpandEnvironmentVariables(text2.Trim())));
					}
				}
				catch (Exception)
				{
				}
			}
		}
		catch (Exception ex4)
		{
			Diag.Silent("DeepSystem.Tasks", ex4);
		}
		if (firewall)
		{
			try
			{
				Type typeFromProgID = Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: false);
				if (typeFromProgID != null)
				{
					dynamic val = Activator.CreateInstance(typeFromProgID);
					foreach (dynamic item2 in val.Rules)
					{
						try
						{
							string text3 = (item2.ApplicationName as string) ?? "";
							if (text3.Length > 0)
							{
								deepSystemView.Firewall.Add(new DeepFirewallRule((item2.Name as string) ?? "", text3));
							}
						}
						catch (Exception)
						{
						}
					}
				}
			}
			catch (Exception ex6)
			{
				Diag.Silent("DeepSystem.Firewall", ex6);
			}
		}
		return deepSystemView;
	}

	public static DeepTarget Snapshot(UninstallEntry e, bool sharedUninstaller, DeepSystemView sys = null)
	{
		DeepEnv env = Env();
		List<string> list = DeepSnapshotLogic.InstallDirs(e.Location, e.DisplayIcon, e.Uninstall, sharedUninstaller, (string d) => DeepGuard.FolderAllowed(d, env, installDir: true));
		if (sys == null)
		{
			sys = ReadSystem(firewall: false);
		}
		var (list2, list3) = DeepSnapshotLogic.Related(list, sys, env.WindowsDir);
		Diag.Log("Uninstall", "Info", $"snapshot {e.Name}: {list.Count} thu muc, {list2.Count} dich vu, {list3.Count} tac vu");
		return new DeepTarget
		{
			Name = e.Name,
			Publisher = e.Publisher,
			KeyName = e.KeyName,
			KeyRoot = RealDeepReg.RootOf(e.Hive, e.View),
			MainExe = UninstallLogic.ExeFromIcon(e.DisplayIcon),
			Dirs = list,
			Services = list2,
			Tasks = list3
		};
	}

	public static List<DeepItem> Scan(DeepTarget t, LeftoverLevel level)
	{
		using RealDeepFs fs = new RealDeepFs();
		using RealDeepReg reg = new RealDeepReg();
		try
		{
			return DeepScanner.Scan(t, level, Env(), fs, reg, ReadSystem());
		}
		catch (Exception ex)
		{
			Diag.Log("Uninstall", "Warn", "deep scan " + t?.Name, ex);
			return new List<DeepItem>();
		}
	}

	public static Leftover ToLeftover(DeepItem d)
	{
		var (hive, view) = RealDeepReg.Map((d.Root.Length > 0) ? d.Root : "HKLM64");
		LeftoverKind result;
		return new Leftover
		{
			Kind = (Enum.TryParse<LeftoverKind>(d.Kind.ToString(), out result) ? result : LeftoverKind.Folder),
			Path = d.Path,
			Name = d.Name,
			Hive = hive,
			View = view,
			Sure = d.Sure,
			Checked = d.Checked,
			Category = (d.Personal ? LeftoverCategory.Personal : LeftoverCategory.Program),
			Deep = d
		};
	}

	public static IEnumerable<(DeepKind, string)> Keys(IEnumerable<Leftover> old)
	{
		foreach (Leftover item2 in old ?? Enumerable.Empty<Leftover>())
		{
			if (item2.Deep is DeepItem { Kind: var kind } deepItem)
			{
				string item;
				if (deepItem.Kind == DeepKind.Registry)
				{
					item = deepItem.Root + "|" + deepItem.Path;
				}
				else
				{
					DeepKind kind2 = deepItem.Kind;
					bool flag = (((uint)(kind2 - 3) <= 1u || kind2 == DeepKind.Driver) ? true : false);
					item = (flag ? deepItem.Name : deepItem.Path);
				}
				yield return (kind, item);
				continue;
			}
			switch (item2.Kind)
			{
			case LeftoverKind.Folder:
				yield return (DeepKind.Folder, item2.Path);
				break;
			case LeftoverKind.Shortcut:
				yield return (DeepKind.Shortcut, item2.Path);
				break;
			case LeftoverKind.Registry:
				yield return (DeepKind.Registry, RealDeepReg.RootOf(item2.Hive, item2.View) + "|" + item2.Path);
				break;
			case LeftoverKind.Service:
				yield return (DeepKind.Service, item2.Name);
				break;
			case LeftoverKind.Task:
				yield return (DeepKind.Task, item2.Name);
				break;
			}
		}
	}

	public static List<Leftover> Merge(List<Leftover> old, IEnumerable<DeepItem> deep)
	{
		List<Leftover> list = old ?? new List<Leftover>();
		HashSet<string> hashSet = new HashSet<string>(from l in list
			where l.Kind == LeftoverKind.Startup
			select l.Name.Substring(l.Name.IndexOf('|') + 1), StringComparer.OrdinalIgnoreCase);
		foreach (DeepItem item in DeepScanner.NotIn(deep ?? Enumerable.Empty<DeepItem>(), Keys(list)))
		{
			if (item.Kind != DeepKind.Startup || !hashSet.Contains(item.Value))
			{
				list.Add(ToLeftover(item));
			}
		}
		return list;
	}
}
