using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SysInfoWpf.Services.Uninstall;

internal static class DeepScanner
{
	public const string UninstallKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall";

	public const string AppPathsKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\App Paths";

	public const string FileExtsKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FileExts";

	private static readonly string[] Roots = new string[3] { "HKLM64", "HKLM32", "HKCU" };

	private static readonly string[] RunKeys = new string[2] { "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce" };

	private static readonly string[] ShellexClasses = new string[7] { "*", "Directory", "Directory\\Background", "Folder", "AllFilesystemObjects", "Drive", "lnkfile" };

	public static List<OtherApp> OtherApps(DeepTarget t, IDeepFs fs, IDeepReg reg, IEnumerable<string> removedDirs, DeepEnv env)
	{
		List<OtherApp> list = new List<OtherApp>();
		string[] roots = Roots;
		foreach (string text in roots)
		{
			foreach (string item in reg.SubKeys(text, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall"))
			{
				if (string.Equals(item, t.KeyName, StringComparison.OrdinalIgnoreCase) && (t.KeyRoot.Length == 0 || t.KeyRoot == text))
				{
					continue;
				}
				string text2 = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + item;
				string text3 = reg.Str(text, text2, "DisplayName") ?? "";
				if (text3.Trim().Length != 0)
				{
					List<string> list2 = EntryPaths(reg, text, text2, env);
					if (list2.Count <= 0 || !list2.All((string p) => DeepMatch.InAny(p, removedDirs) && !fs.FileExists(p) && !fs.DirExists(p)))
					{
						list.Add(new OtherApp(text3, reg.Str(text, text2, "Publisher") ?? "", list2));
					}
				}
			}
		}
		return list;
	}

	private static List<string> EntryPaths(IDeepReg reg, string root, string kp, DeepEnv env)
	{
		List<string> list = new List<string>();
		string text = (reg.Str(root, kp, "InstallLocation") ?? "").Trim().Trim('"');
		if (text.Length > 3 && Path.IsPathFullyQualified(text))
		{
			list.Add(text.TrimEnd('\\'));
		}
		string[] array = new string[2]
		{
			reg.Str(root, kp, "UninstallString"),
			UninstallLogic.ExeFromIcon(reg.Str(root, kp, "DisplayIcon"))
		};
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = UninstallLogic.ExePart(array[i] ?? "");
			if (text2.Length > 3 && Path.IsPathFullyQualified(text2) && !DeepMatch.InAny(text2, new string[1] { env.WindowsDir }))
			{
				list.Add(text2);
			}
		}
		return list;
	}

	public static List<DeepItem> Scan(DeepTarget t, LeftoverLevel level, DeepEnv env, IDeepFs fs, IDeepReg reg, DeepSystemView sys)
	{
		if (sys == null)
		{
			sys = new DeepSystemView();
		}
		List<DeepItem> items = new List<DeepItem>();
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<string> list = (from d in t.Dirs ?? new List<string>()
			where !string.IsNullOrWhiteSpace(d)
			select d.Trim().Trim('"').TrimEnd('\\') into d
			where DeepGuard.FolderAllowed(d, env, installDir: true)
			select d).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		List<OtherApp> others = OtherApps(t, fs, reg, list, env);
		List<string> removed = list.Where((string d) => DeepGuard.FolderSharedWith(d, others).Length == 0).ToList();
		DeepNames names = DeepMatch.Names(t.Name, t.Publisher, list, t.MainExe);
		bool flag = level != LeftoverLevel.Safe && names.Distinctive;
		string text = (string.IsNullOrEmpty(t.MainExe) ? "" : Path.GetFileName(t.MainExe));
		foreach (string item in list)
		{
			if (fs.DirExists(item))
			{
				Add(Folder(item, DeepWhy.InstallDir, sure: true));
			}
		}
		string[] array;
		if (t.KeyName.Length > 0)
		{
			array = ((t.KeyRoot.Length <= 0) ? Roots : new string[1] { t.KeyRoot });
			foreach (string root in array)
			{
				if (reg.Exists(root, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + t.KeyName))
				{
					Add(new DeepItem
					{
						Kind = DeepKind.Registry,
						Root = root,
						Path = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + t.KeyName,
						Why = DeepWhy.OwnUninstallKey,
						Sure = true
					});
				}
			}
		}
		foreach (DeepService service in sys.Services)
		{
			if (Points(service.Image))
			{
				Add(new DeepItem
				{
					Kind = (service.Driver ? DeepKind.Driver : DeepKind.Service),
					Name = service.Name,
					Target = DeepMatch.ImageOf(service.Image, env.WindowsDir),
					Why = DeepWhy.PointsInto,
					Sure = true
				});
			}
		}
		foreach (DeepService s in t.Services ?? new List<DeepService>())
		{
			string text2 = DeepMatch.ImageOf(s.Image, env.WindowsDir);
			if (sys.Services.Any((DeepService x) => string.Equals(x.Name, s.Name, StringComparison.OrdinalIgnoreCase)) && text2.Length > 0 && !fs.FileExists(text2) && !DeepMatch.InAny(text2, new string[1] { env.WindowsDir }))
			{
				Add(new DeepItem
				{
					Kind = (s.Driver ? DeepKind.Driver : DeepKind.Service),
					Name = s.Name,
					Target = text2,
					Why = DeepWhy.MissingTarget,
					Sure = true
				});
			}
		}
		foreach (DeepTask task in sys.Tasks)
		{
			string text3 = DeepMatch.ImageOf(task.Command, env.WindowsDir);
			if (Points(task.Command))
			{
				Add(new DeepItem
				{
					Kind = DeepKind.Task,
					Name = task.Name,
					Target = text3,
					Why = DeepWhy.PointsInto,
					Sure = true
				});
			}
			else if (flag && text3.Length != 0 && !fs.FileExists(text3))
			{
				NameHit nameHit = DeepMatch.Classify(Path.GetFileName(task.Name.TrimEnd('\\')), names);
				if (nameHit == NameHit.Exact)
				{
					Add(new DeepItem
					{
						Kind = DeepKind.Task,
						Name = task.Name,
						Target = text3,
						Why = DeepWhy.MissingTarget,
						Sure = true
					});
				}
				else if (nameHit == NameHit.AllWords || (nameHit == NameHit.OneWord && level == LeftoverLevel.Advanced))
				{
					Add(new DeepItem
					{
						Kind = DeepKind.Task,
						Name = task.Name,
						Target = text3,
						Why = ((nameHit == NameHit.AllWords) ? DeepWhy.AllWords : DeepWhy.OneWord)
					});
				}
			}
		}
		foreach (DeepFirewallRule item2 in sys.Firewall)
		{
			if (!string.IsNullOrWhiteSpace(item2.App) && Points(Environment.ExpandEnvironmentVariables(item2.App)))
			{
				Add(new DeepItem
				{
					Kind = DeepKind.Firewall,
					Name = item2.Name,
					Target = item2.App,
					Why = DeepWhy.PointsInto,
					Sure = true
				});
			}
		}
		array = Roots;
		foreach (string root2 in array)
		{
			string[] runKeys = RunKeys;
			foreach (string path in runKeys)
			{
				foreach (string item3 in reg.Values(root2, path))
				{
					if (item3.Length != 0)
					{
						string text4 = reg.Str(root2, path, item3) ?? "";
						string text5 = DeepMatch.ImageOf(text4, env.WindowsDir);
						if (Points(text4))
						{
							Add(new DeepItem
							{
								Kind = DeepKind.Startup,
								Root = root2,
								Path = path,
								Value = item3,
								Target = text5,
								Why = DeepWhy.PointsInto,
								Sure = true
							});
						}
						else if (flag && text5.Length > 0 && !fs.FileExists(text5) && DeepMatch.Classify(item3, names) == NameHit.Exact)
						{
							Add(new DeepItem
							{
								Kind = DeepKind.Startup,
								Root = root2,
								Path = path,
								Value = item3,
								Target = text5,
								Why = DeepWhy.MissingTarget,
								Sure = true
							});
						}
					}
				}
			}
		}
		foreach (string shortcutRoot in env.ShortcutRoots)
		{
			foreach (string item4 in fs.Files(shortcutRoot, recursive: true))
			{
				if (Path.GetExtension(item4).ToLowerInvariant() != ".lnk")
				{
					continue;
				}
				string text6 = fs.ShortcutTarget(item4) ?? "";
				if (text6.Length > 0 && DeepMatch.InAny(text6, removed))
				{
					Add(new DeepItem
					{
						Kind = DeepKind.Shortcut,
						Path = item4,
						Target = text6,
						Why = DeepWhy.PointsInto,
						Sure = true
					});
				}
				else if (flag && text6.Length > 0 && !fs.FileExists(text6) && !fs.DirExists(text6))
				{
					switch (DeepMatch.Classify(Path.GetFileNameWithoutExtension(item4), names))
					{
					case NameHit.Exact:
						Add(new DeepItem
						{
							Kind = DeepKind.Shortcut,
							Path = item4,
							Target = text6,
							Why = DeepWhy.MissingTarget,
							Sure = true
						});
						break;
					case NameHit.AllWords:
						Add(new DeepItem
						{
							Kind = DeepKind.Shortcut,
							Path = item4,
							Target = text6,
							Why = DeepWhy.AllWords
						});
						break;
					}
				}
			}
		}
		array = Roots;
		foreach (string root3 in array)
		{
			foreach (string item5 in reg.SubKeys(root3, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\App Paths"))
			{
				string path2 = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\App Paths\\" + item5;
				string text7 = reg.Str(root3, path2, "") ?? "";
				string text8 = reg.Str(root3, path2, "Path") ?? "";
				bool flag2 = Points(text7) || (text8.Length > 0 && DeepMatch.InAny(text8.TrimEnd(';'), removed));
				bool flag3 = text.Length > 0 && string.Equals(item5, text, StringComparison.OrdinalIgnoreCase) && text7.Length > 0 && !fs.FileExists(DeepMatch.ImageOf(text7, env.WindowsDir));
				if (flag2 | flag3)
				{
					Add(new DeepItem
					{
						Kind = DeepKind.Registry,
						Root = root3,
						Path = path2,
						Target = DeepMatch.ImageOf(text7, env.WindowsDir),
						Why = (flag2 ? DeepWhy.PointsInto : DeepWhy.MissingTarget),
						Sure = true
					});
				}
			}
		}
		if (level != LeftoverLevel.Safe && removed.Count > 0)
		{
			array = Roots;
			foreach (string root4 in array)
			{
				foreach (string item6 in reg.SubKeys(root4, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall"))
				{
					string text9 = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + item6;
					if (!string.Equals(item6, t.KeyName, StringComparison.OrdinalIgnoreCase))
					{
						List<string> list2 = EntryPaths(reg, root4, text9, env);
						if (list2.Count > 0 && list2.All((string p) => DeepMatch.InAny(p, removed) && !fs.FileExists(p) && !fs.DirExists(p)))
						{
							Add(new DeepItem
							{
								Kind = DeepKind.Registry,
								Root = root4,
								Path = text9,
								Target = list2[0],
								Why = DeepWhy.OrphanUninstallKey,
								Sure = true
							});
						}
					}
				}
			}
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (level != LeftoverLevel.Safe && removed.Count > 0)
		{
			array = Roots;
			foreach (string root5 in array)
			{
				string text10 = "SOFTWARE\\Classes";
				foreach (string item7 in reg.SubKeys(root5, text10 + "\\CLSID"))
				{
					string text11 = text10 + "\\CLSID\\" + item7;
					string text12 = reg.Str(root5, text11 + "\\InprocServer32", "") ?? reg.Str(root5, text11 + "\\LocalServer32", "") ?? "";
					if (text12.Length == 0)
					{
						text12 = reg.Str(root5, text11 + "\\LocalServer32", "") ?? "";
					}
					if (text12.Length > 0 && Points(text12))
					{
						hashSet.Add(item7);
						Add(new DeepItem
						{
							Kind = DeepKind.Registry,
							Root = root5,
							Path = text11,
							Target = DeepMatch.ImageOf(text12, env.WindowsDir),
							Why = DeepWhy.PointsInto,
							Sure = true
						});
					}
				}
				foreach (string item8 in reg.SubKeys(root5, text10))
				{
					if (!item8.StartsWith(".") && !(item8 == "*") && !string.Equals(item8, "CLSID", StringComparison.OrdinalIgnoreCase))
					{
						string text13 = reg.Str(root5, text10 + "\\" + item8 + "\\shell\\open\\command", "") ?? "";
						if (text13.Length != 0 && Points(text13) && !string.Equals(item8, "Applications", StringComparison.OrdinalIgnoreCase))
						{
							hashSet2.Add(item8);
							Add(new DeepItem
							{
								Kind = DeepKind.Registry,
								Root = root5,
								Path = text10 + "\\" + item8,
								Target = DeepMatch.ImageOf(text13, env.WindowsDir),
								Why = DeepWhy.PointsInto,
								Sure = true
							});
						}
					}
				}
				foreach (string item9 in reg.SubKeys(root5, text10 + "\\Applications"))
				{
					string text14 = reg.Str(root5, text10 + "\\Applications\\" + item9 + "\\shell\\open\\command", "") ?? "";
					if ((text14.Length > 0 && Points(text14)) || (text.Length > 0 && string.Equals(item9, text, StringComparison.OrdinalIgnoreCase) && text14.Length > 0 && !fs.FileExists(DeepMatch.ImageOf(text14, env.WindowsDir))))
					{
						Add(new DeepItem
						{
							Kind = DeepKind.Registry,
							Root = root5,
							Path = text10 + "\\Applications\\" + item9,
							Target = DeepMatch.ImageOf(text14, env.WindowsDir),
							Why = DeepWhy.PointsInto,
							Sure = true
						});
					}
				}
			}
			array = Roots;
			foreach (string root6 in array)
			{
				string[] runKeys = ShellexClasses;
				foreach (string text15 in runKeys)
				{
					string text16 = "SOFTWARE\\Classes\\" + text15 + "\\shellex\\ContextMenuHandlers";
					foreach (string item10 in reg.SubKeys(root6, text16))
					{
						string text17 = (reg.Str(root6, text16 + "\\" + item10, "") ?? "").Trim();
						string text18;
						if (text17.StartsWith("{"))
						{
							text18 = text17;
						}
						else
						{
							text18 = (item10.StartsWith("{") ? item10 : "");
						}
						if (text18.Length > 0 && hashSet.Contains(text18))
						{
							Add(new DeepItem
							{
								Kind = DeepKind.Registry,
								Root = root6,
								Path = text16 + "\\" + item10,
								Target = text18,
								Why = DeepWhy.PointsInto,
								Sure = true
							});
						}
						else if (flag && DeepMatch.Classify(item10, names) == NameHit.Exact && (text18.Length == 0 || !reg.Exists(root6, "SOFTWARE\\Classes\\CLSID\\" + text18)))
						{
							Add(new DeepItem
							{
								Kind = DeepKind.Registry,
								Root = root6,
								Path = text16 + "\\" + item10,
								Target = text18,
								Why = DeepWhy.ExactName
							});
						}
					}
				}
			}
			foreach (string item11 in reg.SubKeys("HKCU", "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FileExts"))
			{
				string path3 = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FileExts\\" + item11 + "\\OpenWithProgids";
				foreach (string item12 in reg.Values("HKCU", path3))
				{
					if (hashSet2.Contains(item12))
					{
						Add(new DeepItem
						{
							Kind = DeepKind.RegValue,
							Root = "HKCU",
							Path = path3,
							Value = item12,
							Why = DeepWhy.PointsInto,
							Sure = true
						});
					}
				}
				string path4 = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FileExts\\" + item11 + "\\OpenWithList";
				if (text.Length <= 0)
				{
					continue;
				}
				foreach (string item13 in reg.Values("HKCU", path4))
				{
					if (string.Equals(reg.Str("HKCU", path4, item13), text, StringComparison.OrdinalIgnoreCase))
					{
						Add(new DeepItem
						{
							Kind = DeepKind.RegValue,
							Root = "HKCU",
							Path = path4,
							Value = item13,
							Target = text,
							Why = DeepWhy.PointsInto,
							Sure = true
						});
					}
				}
			}
			if (hashSet2.Count > 0)
			{
				array = Roots;
				foreach (string root7 in array)
				{
					foreach (string item14 in from x in reg.SubKeys(root7, "SOFTWARE\\Classes")
						where x.StartsWith(".")
						select x)
					{
						string path5 = "SOFTWARE\\Classes\\" + item14 + "\\OpenWithProgids";
						foreach (string item15 in reg.Values(root7, path5))
						{
							if (hashSet2.Contains(item15))
							{
								Add(new DeepItem
								{
									Kind = DeepKind.RegValue,
									Root = root7,
									Path = path5,
									Value = item15,
									Why = DeepWhy.PointsInto,
									Sure = true
								});
							}
						}
					}
				}
			}
		}
		if (flag)
		{
			foreach (string folderRoot in env.FolderRoots)
			{
				bool flag4 = string.Equals(folderRoot, env.Temp, StringComparison.OrdinalIgnoreCase);
				foreach (string item16 in fs.Dirs(folderRoot))
				{
					NameHit nameHit2 = DeepMatch.Classify(Path.GetFileName(item16), names);
					switch (nameHit2)
					{
					case NameHit.Exact:
						Add(Folder(item16, DeepWhy.ExactName, sure: true));
						continue;
					case NameHit.AllWords:
						Add(Folder(item16, DeepWhy.AllWords, sure: false));
						continue;
					case NameHit.OneWord:
						if (level == LeftoverLevel.Advanced)
						{
							Add(Folder(item16, DeepWhy.OneWord, sure: false));
							continue;
						}
						break;
					}
					if (nameHit2 != NameHit.Publisher)
					{
						continue;
					}
					_ = items.Count;
					foreach (string item17 in fs.Dirs(item16))
					{
						NameHit nameHit3 = DeepMatch.Classify(Path.GetFileName(item17), names);
						if (nameHit3 == NameHit.Exact)
						{
							Add(Folder(item17, DeepWhy.UnderPublisher, sure: true));
						}
						else if (nameHit3 == NameHit.AllWords || (nameHit3 == NameHit.OneWord && level == LeftoverLevel.Advanced))
						{
							Add(Folder(item17, (nameHit3 == NameHit.AllWords) ? DeepWhy.AllWords : DeepWhy.OneWord, sure: false));
						}
					}
					if (level == LeftoverLevel.Advanced && !others.Any((OtherApp o) => DeepMatch.Norm(DeepMatch.CleanPublisher(o.Publisher)) == DeepMatch.Norm(names.Publisher)))
					{
						Add(Folder(item16, DeepWhy.PublisherFolder, sure: false));
					}
				}
				if (!flag4)
				{
					continue;
				}
				foreach (string item18 in fs.Files(folderRoot, recursive: false))
				{
					NameHit nameHit4 = DeepMatch.Classify(Path.GetFileNameWithoutExtension(item18), names);
					if (nameHit4 == NameHit.Exact || nameHit4 == NameHit.AllWords)
					{
						Add(new DeepItem
						{
							Kind = DeepKind.File,
							Path = item18,
							Why = ((nameHit4 == NameHit.Exact) ? DeepWhy.ExactName : DeepWhy.AllWords),
							Sure = (nameHit4 == NameHit.Exact)
						});
					}
				}
			}
			array = Roots;
			foreach (string root8 in array)
			{
				foreach (string item19 in reg.SubKeys(root8, "SOFTWARE"))
				{
					if ((LeftoverRules.Blocked.Contains(item19) && !string.Equals(item19, names.Publisher, StringComparison.OrdinalIgnoreCase)) || string.Equals(item19, "Microsoft", StringComparison.OrdinalIgnoreCase) || string.Equals(item19, "Classes", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					NameHit nameHit5 = DeepMatch.Classify(item19, names);
					string text19 = "SOFTWARE\\" + item19;
					switch (nameHit5)
					{
					case NameHit.Exact:
						Add(Key(text19, DeepWhy.ExactName, sure: true));
						continue;
					case NameHit.AllWords:
						Add(Key(text19, DeepWhy.AllWords, sure: false));
						continue;
					case NameHit.OneWord:
						if (level == LeftoverLevel.Advanced)
						{
							Add(Key(text19, DeepWhy.OneWord, sure: false));
							continue;
						}
						break;
					}
					if (nameHit5 != NameHit.Publisher && !LeftoverRules.Blocked.Contains(item19))
					{
						continue;
					}
					foreach (string item20 in reg.SubKeys(root8, text19))
					{
						switch (DeepMatch.Classify(item20, names))
						{
						case NameHit.Exact:
							Add(Key(text19 + "\\" + item20, DeepWhy.UnderPublisher, sure: true));
							break;
						case NameHit.AllWords:
							Add(Key(text19 + "\\" + item20, DeepWhy.AllWords, sure: false));
							break;
						}
					}
					if (nameHit5 == NameHit.Publisher && level == LeftoverLevel.Advanced)
					{
						Add(Key(text19, DeepWhy.PublisherFolder, sure: false));
					}
				}
				DeepItem Key(string p, DeepWhy w, bool sure)
				{
					return new DeepItem
					{
						Kind = DeepKind.Registry,
						Root = root8,
						Path = p,
						Why = w,
						Sure = sure
					};
				}
			}
		}
		if (!string.IsNullOrWhiteSpace(t.StoreFamily) && env.Packages.Length > 0)
		{
			string text20 = Path.Combine(env.Packages, t.StoreFamily.Trim());
			if (fs.DirExists(text20))
			{
				Add(Folder(text20, DeepWhy.StorePackageData, sure: true));
			}
		}
		return Finish(items, env, others, removed);
		void Add(DeepItem it)
		{
			if (it != null && seen.Add(it.Key))
			{
				items.Add(it);
			}
		}
		static DeepItem Folder(string p, DeepWhy why, bool sure)
		{
			return new DeepItem
			{
				Kind = DeepKind.Folder,
				Path = p.TrimEnd('\\'),
				Why = why,
				Sure = sure
			};
		}
		bool Points(string cmdOrPath)
		{
			string text21 = DeepMatch.ImageOf(cmdOrPath, env.WindowsDir);
			if (text21.Length > 0)
			{
				return DeepMatch.InAny(text21, removed);
			}
			return false;
		}
	}

	private static List<DeepItem> Finish(List<DeepItem> items, DeepEnv env, List<OtherApp> others, List<string> removed)
	{
		HashSet<string> own = new HashSet<string>(from i in items.Where((DeepItem i) =>
			{
				DeepKind kind = i.Kind;
				return (kind == DeepKind.Service || kind == DeepKind.Driver) ? true : false;
			})
			select i.Name, StringComparer.OrdinalIgnoreCase);
		List<DeepItem> source = items.Where((DeepItem i) => DeepGuard.Allowed(i, env, own)).ToList();
		List<string> folders = (from i in source
			where i.Kind == DeepKind.Folder && i.Sure
			select i.Path).ToList();
		source = source.Where((DeepItem i) =>
		{
			DeepKind kind = i.Kind;
			return (kind != DeepKind.Folder && kind != DeepKind.Shortcut && kind != DeepKind.File) || 1 == 0 || !folders.Any((string f) => LeftoverRules.Inside(i.Path, f));
		}).ToList();
		foreach (DeepItem item in source)
		{
			if (item.Kind == DeepKind.Folder)
			{
				item.SharedWith = DeepGuard.FolderSharedWith(item.Path, others);
				LeftoverCategory leftoverCategory = LeftoverRules.Classify(item.Path);
				item.Personal = leftoverCategory == LeftoverCategory.Personal && item.Why != DeepWhy.StorePackageData;
			}
			else
			{
				bool flag = item.Kind == DeepKind.Registry;
				if (flag)
				{
					DeepWhy why = item.Why;
					bool flag2 = ((why == DeepWhy.PointsInto || (uint)(why - 7) <= 1u) ? true : false);
					flag = !flag2;
				}
				if (flag)
				{
					item.SharedWith = DeepGuard.KeySharedWith(item.Path, others);
				}
			}
			if (item.SharedWith.Length > 0)
			{
				item.Sure = false;
			}
			item.Checked = item.Sure && !item.Personal && item.SharedWith.Length == 0;
		}
		return source.OrderBy((DeepItem i) => i.Kind).ThenBy((DeepItem i) => i.Display, StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static DeepTarget ForcedTarget(string pickedPath, bool isFile, string productName, string company, DeepEnv env)
	{
		string text = (pickedPath ?? "").Trim().Trim('"').TrimEnd('\\');
		string text2 = (isFile ? (Path.GetDirectoryName(text) ?? "") : text);
		if (isFile && LeftoverRules.Blocked.Contains(Path.GetFileName(text2)))
		{
			text2 = Path.GetDirectoryName(text2) ?? text2;
		}
		string name = ((!string.IsNullOrWhiteSpace(productName)) ? productName.Trim() : Path.GetFileName(text2));
		return new DeepTarget
		{
			Name = name,
			Publisher = (company ?? ""),
			MainExe = (isFile ? text : ""),
			Forced = true,
			Dirs = (DeepGuard.FolderAllowed(text2, env, installDir: true) ? new List<string> { text2 } : new List<string>())
		};
	}

	public static List<DeepItem> NotIn(IEnumerable<DeepItem> deep, IEnumerable<(DeepKind Kind, string Path)> existing)
	{
		List<(DeepKind, string)> source = (existing ?? Enumerable.Empty<(DeepKind, string)>()).ToList();
		List<string> folders = source.Where(((DeepKind Kind, string Path) e) => e.Kind == DeepKind.Folder).Select(((DeepKind Kind, string Path) e) => e.Path.TrimEnd('\\')).ToList();
		HashSet<string> set = new HashSet<string>(source.Select(((DeepKind Kind, string Path) e) => e.Kind.ToString() + "|" + e.Path.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
		return deep.Where((DeepItem d) =>
		{
			string text;
			switch (d.Kind)
			{
			case DeepKind.Registry:
				text = d.Root + "|" + d.Path;
				break;
			case DeepKind.Service:
			case DeepKind.Driver:
				text = d.Name;
				break;
			case DeepKind.Task:
				text = d.Name;
				break;
			default:
				text = d.Path;
				break;
			}
			string text2 = text;
			DeepKind deepKind = ((d.Kind == DeepKind.Driver) ? DeepKind.Service : d.Kind);
			if (set.Contains(deepKind.ToString() + "|" + text2.TrimEnd('\\')))
			{
				return false;
			}
			DeepKind kind = d.Kind;
			bool flag = ((kind == DeepKind.Folder || kind == DeepKind.Shortcut || kind == DeepKind.File) ? true : false);
			return (!flag || !folders.Any((string f) => string.Equals(f, d.Path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || LeftoverRules.Inside(d.Path, f))) ? true : false;
		}).ToList();
	}
}
