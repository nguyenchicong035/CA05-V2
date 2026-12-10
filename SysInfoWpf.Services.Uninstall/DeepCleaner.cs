using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace SysInfoWpf.Services.Uninstall;

internal static class DeepCleaner
{
	public sealed class Result
	{
		public DeepTally Done;

		public List<DeepItem> Failed = new List<DeepItem>();

		public List<string> Errors = new List<string>();

		public string BackupDir = "";

		public bool Reboot;
	}

	private struct SERVICE_STATUS
	{
		public int dwServiceType;

		public int dwCurrentState;

		public int dwControlsAccepted;

		public int dwWin32ExitCode;

		public int dwServiceSpecificExitCode;

		public int dwCheckPoint;

		public int dwWaitHint;
	}

	public const string Manifest = "deep.json";

	private const string ServicesKey = "SYSTEM\\CurrentControlSet\\Services";

	private static readonly string[] FwProps = new string[16]
	{
		"Name", "Description", "ApplicationName", "serviceName", "Protocol", "LocalPorts", "RemotePorts", "LocalAddresses", "RemoteAddresses", "Direction",
		"Action", "Enabled", "Profiles", "Grouping", "InterfaceTypes", "EdgeTraversal"
	};

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static int Order(DeepKind k)
	{
		switch (k)
		{
		case DeepKind.Service:
		case DeepKind.Driver:
			return 0;
		case DeepKind.Task:
			return 1;
		case DeepKind.Firewall:
			return 2;
		case DeepKind.Startup:
		case DeepKind.RegValue:
			return 3;
		case DeepKind.Registry:
			return 4;
		case DeepKind.Shortcut:
		case DeepKind.File:
			return 5;
		default:
			return 6;
		}
	}

	public static bool IsDeepBackup(string dir)
	{
		try
		{
			return File.Exists(Path.Combine(dir ?? "", "deep.json"));
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static Result Clean(IEnumerable<DeepItem> items, string appName)
	{
		DeepEnv env = DeepSystem.Env();
		Result result = new Result();
		List<DeepItem> list = (from i in items ?? Enumerable.Empty<DeepItem>()
			where i.Checked
			orderby Order(i.Kind)
			select i).ToList();
		if (list.Count == 0)
		{
			return result;
		}
		string text;
		try
		{
			text = Path.Combine(AdminBackupStore.Ensure("Uninstall"), DateTime.Now.ToString("yyyyMMdd-HHmmss") + "_" + Regex.Replace(appName ?? "app", "[^A-Za-z0-9._-]", "_") + "_deep");
			Directory.CreateDirectory(text);
		}
		catch (Exception ex)
		{
			Diag.Log("Uninstall", "Warn", "deep backup dir", ex);
			result.Failed.AddRange(list);
			result.Errors.Add(L("Không tạo được thư mục sao lưu an toàn nên không xoá gì: ", "Could not create a safe backup folder, so nothing was removed: ") + Diag.UserReason(ex));
			return result;
		}
		result.BackupDir = text;
		List<DeepUndo> list2 = new List<DeepUndo>();
		HashSet<string> hashSet = new HashSet<string>(from i in list.Where((DeepItem i) =>
			{
				DeepKind kind = i.Kind;
				return (kind == DeepKind.Service || kind == DeepKind.Driver) ? true : false;
			})
			select i.Name, StringComparer.OrdinalIgnoreCase);
		List<DeepKind> list3 = new List<DeepKind>();
		int num = 0;
		foreach (DeepItem item in list)
		{
			try
			{
				if (!DeepGuard.Allowed(item, env, hashSet))
				{
					throw new InvalidOperationException(L("bị chặn bởi danh sách cấm", "blocked by the safety list"));
				}
				List<DeepUndo> list4;
				switch (item.Kind)
				{
				case DeepKind.Service:
				case DeepKind.Driver:
					list4 = DeleteService(item);
					break;
				case DeepKind.Task:
					list4 = DeleteTask(item, text, num);
					break;
				case DeepKind.Firewall:
					list4 = DeleteFirewall(item);
					break;
				case DeepKind.Startup:
				case DeepKind.RegValue:
					list4 = DeleteValue(item);
					break;
				case DeepKind.Registry:
					list4 = DeleteKey(item, hashSet);
					break;
				default:
					list4 = MoveAway(item, text, num, ref result.Reboot);
					break;
				}
				List<DeepUndo> list5 = list4;
				if (list5 != null)
				{
					list2.AddRange(list5);
				}
				list3.Add(item.Kind);
			}
			catch (Exception ex2)
			{
				result.Failed.Add(item);
				result.Errors.Add(item.Display + ": " + ex2.Message);
				Diag.Log("Uninstall", "Warn", "deep clean " + item.Display, ex2);
			}
			num++;
			Save(text, list2);
		}
		result.Done = DeepTally.Of(list3);
		if (list2.Count > 0)
		{
			UninstallUndoStore.Add(text, appName);
		}
		else
		{
			try
			{
				Directory.Delete(text, recursive: true);
				result.BackupDir = "";
			}
			catch (Exception)
			{
			}
		}
		return result;
	}

	private static void Save(string dir, List<DeepUndo> undo)
	{
		try
		{
			File.WriteAllText(Path.Combine(dir, "deep.json"), JsonSerializer.Serialize(undo, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
		}
		catch (Exception ex)
		{
			Diag.Silent("DeepCleaner.Save", ex);
		}
	}

	private static RegistryKey Base(string root)
	{
		var (hKey, view) = RealDeepReg.Map(root);
		return RegistryKey.OpenBaseKey(hKey, view);
	}

	private static RegNode Capture(RegistryKey k, string name, int depth = 0)
	{
		RegNode regNode = new RegNode
		{
			Name = name
		};
		string[] valueNames = k.GetValueNames();
		foreach (string vn in valueNames)
		{
			regNode.Values.Add(CaptureValue(k, vn));
		}
		if (depth < 32)
		{
			valueNames = k.GetSubKeyNames();
			foreach (string name2 in valueNames)
			{
				using RegistryKey registryKey = k.OpenSubKey(name2, writable: false);
				if (registryKey != null)
				{
					regNode.Keys.Add(Capture(registryKey, name2, depth + 1));
				}
			}
		}
		return regNode;
	}

	private static RegVal CaptureValue(RegistryKey k, string vn)
	{
		RegistryValueKind valueKind = k.GetValueKind(vn);
		object value = k.GetValue(vn, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
		RegVal regVal = new RegVal
		{
			Name = vn,
			Kind = valueKind.ToString()
		};
		switch (valueKind)
		{
		case RegistryValueKind.String:
		case RegistryValueKind.ExpandString:
			regVal.Text = (value as string) ?? "";
			break;
		case RegistryValueKind.MultiString:
			regVal.Multi = (value as string[]) ?? Array.Empty<string>();
			break;
		case RegistryValueKind.DWord:
			regVal.Num = ((value is int num2) ? num2 : 0);
			break;
		case RegistryValueKind.QWord:
			regVal.Num = ((value is long num) ? num : 0);
			break;
		default:
			regVal.B64 = ((value is byte[] inArray) ? Convert.ToBase64String(inArray) : "");
			regVal.Kind = ((valueKind == RegistryValueKind.Binary) ? "Binary" : "None");
			break;
		}
		return regVal;
	}

	private static void WriteValue(RegistryKey k, RegVal v)
	{
		switch (v.Kind)
		{
		case "String":
			k.SetValue(v.Name, v.Text ?? "", RegistryValueKind.String);
			break;
		case "ExpandString":
			k.SetValue(v.Name, v.Text ?? "", RegistryValueKind.ExpandString);
			break;
		case "MultiString":
			k.SetValue(v.Name, v.Multi ?? Array.Empty<string>(), RegistryValueKind.MultiString);
			break;
		case "DWord":
			k.SetValue(v.Name, (int)v.Num, RegistryValueKind.DWord);
			break;
		case "QWord":
			k.SetValue(v.Name, v.Num, RegistryValueKind.QWord);
			break;
		case "Binary":
			k.SetValue(v.Name, Convert.FromBase64String(v.B64 ?? ""), RegistryValueKind.Binary);
			break;
		default:
			k.SetValue(v.Name, Convert.FromBase64String(v.B64 ?? ""), RegistryValueKind.None);
			break;
		}
	}

	private static void Restore(RegistryKey parent, RegNode node, int depth = 0)
	{
		using RegistryKey registryKey = parent.CreateSubKey(node.Name, writable: true);
		foreach (RegVal value in node.Values)
		{
			WriteValue(registryKey, value);
		}
		if (depth >= 32)
		{
			return;
		}
		foreach (RegNode key in node.Keys)
		{
			Restore(registryKey, key, depth + 1);
		}
	}

	private static List<DeepUndo> DeleteKey(DeepItem it, ICollection<string> own)
	{
		using RegistryKey registryKey = Base(it.Root);
		using RegistryKey registryKey2 = registryKey.OpenSubKey(it.Path, writable: false);
		if (registryKey2 == null)
		{
			return null;
		}
		RegNode regNode = Capture(registryKey2, "");
		registryKey2.Dispose();
		registryKey.DeleteSubKeyTree(it.Path, throwOnMissingSubKey: false);
		return new List<DeepUndo>
		{
			new DeepUndo
			{
				Kind = "Registry",
				Root = it.Root,
				Path = it.Path,
				Data = regNode.ToJson(),
				Name = string.Join("|", own)
			}
		};
	}

	private static List<DeepUndo> DeleteValue(DeepItem it)
	{
		using RegistryKey registryKey = Base(it.Root);
		using RegistryKey registryKey2 = registryKey.OpenSubKey(it.Path, writable: true);
		if (registryKey2 == null || !registryKey2.GetValueNames().Contains(it.Value, StringComparer.OrdinalIgnoreCase))
		{
			return null;
		}
		RegVal value = CaptureValue(registryKey2, it.Value);
		registryKey2.DeleteValue(it.Value, throwOnMissingValue: false);
		return new List<DeepUndo>
		{
			new DeepUndo
			{
				Kind = "RegValue",
				Root = it.Root,
				Path = it.Path,
				Value = it.Value,
				Data = JsonSerializer.Serialize(value)
			}
		};
	}

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint OpenSCManagerW(string machine, string db, uint access);

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint OpenServiceW(nint scm, string name, uint access);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool DeleteService(nint svc);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool CloseServiceHandle(nint h);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool QueryServiceStatus(nint svc, out SERVICE_STATUS st);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool ControlService(nint svc, int control, out SERVICE_STATUS st);

	private static List<DeepUndo> DeleteService(DeepItem it)
	{
		using RegistryKey registryKey = Base("HKLM64");
		using RegistryKey registryKey2 = registryKey.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\" + it.Name, writable: false);
		if (registryKey2 == null)
		{
			return null;
		}
		if (!string.Equals(DeepMatch.ImageOf(Environment.ExpandEnvironmentVariables((registryKey2.GetValue("ImagePath", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string) ?? ""), Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\'), (it.Target ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException(L("dịch vụ đã đổi từ lúc quét, không xoá", "the service changed since the scan, not deleted"));
		}
		RegNode regNode = Capture(registryKey2, "");
		DeepUndo item = new DeepUndo
		{
			Kind = "Service",
			Root = "HKLM64",
			Path = "SYSTEM\\CurrentControlSet\\Services\\" + it.Name,
			Name = it.Name,
			Data = regNode.ToJson()
		};
		nint num = OpenSCManagerW(null, null, 1u);
		if (num == IntPtr.Zero)
		{
			throw new InvalidOperationException("OpenSCManager " + Marshal.GetLastWin32Error());
		}
		try
		{
			nint num2 = OpenServiceW(num, it.Name, 65572u);
			if (num2 == IntPtr.Zero)
			{
				throw new InvalidOperationException("OpenService " + Marshal.GetLastWin32Error());
			}
			try
			{
				try
				{
					if (QueryServiceStatus(num2, out var st) && st.dwCurrentState != 1)
					{
						ControlService(num2, 1, out var _);
						for (int i = 0; i < 40; i++)
						{
							if (!QueryServiceStatus(num2, out st))
							{
								break;
							}
							if (st.dwCurrentState == 1)
							{
								break;
							}
							Thread.Sleep(500);
						}
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("DeepCleaner.StopService " + it.Name, ex);
				}
				if (!DeleteService(num2) && Marshal.GetLastWin32Error() != 1072)
				{
					throw new InvalidOperationException("DeleteService " + Marshal.GetLastWin32Error());
				}
			}
			finally
			{
				CloseServiceHandle(num2);
			}
		}
		finally
		{
			CloseServiceHandle(num);
		}
		return new List<DeepUndo> { item };
	}

	private static dynamic Scheduler()
	{
		dynamic val = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: false) ?? throw new InvalidOperationException("Schedule.Service"));
		val.Connect();
		return val;
	}

	private static (string Folder, string Leaf) SplitTask(string name)
	{
		string text = "\\" + (name ?? "").Trim().TrimStart('\\');
		int num = text.LastIndexOf('\\');
		return (Folder: (num <= 0) ? "\\" : text.Substring(0, num), Leaf: text.Substring(num + 1));
	}

	private static List<DeepUndo> DeleteTask(DeepItem it, string dir, int n)
	{
		string path = Path.Combine(Environment.SystemDirectory, "Tasks", it.Name.TrimStart('\\'));
		string text = (File.Exists(path) ? File.ReadAllText(path) : "");
		(string Folder, string Leaf) tuple = SplitTask(it.Name);
		string item = tuple.Folder;
		string item2 = tuple.Leaf;
		dynamic val = Scheduler();
		dynamic folder = val.GetFolder(item);
		folder.DeleteTask(item2, 0);
		if (text.Length != 0)
		{
			return new List<DeepUndo>
			{
				new DeepUndo
				{
					Kind = "Task",
					Name = it.Name,
					Data = text
				}
			};
		}
		return null;
	}

	private static void RestoreTask(DeepUndo u)
	{
		(string Folder, string Leaf) tuple = SplitTask(u.Name);
		string item = tuple.Folder;
		string item2 = tuple.Leaf;
		dynamic val = Scheduler();
		dynamic folder = val.GetFolder("\\");
		dynamic val2;
		try
		{
			val2 = val.GetFolder(item);
		}
		catch (Exception)
		{
			val2 = folder.CreateFolder(item, Type.Missing);
		}
		int num = 3;
		string text = null;
		try
		{
			XDocument xDocument = XDocument.Parse(u.Data);
			string text2 = xDocument.Descendants().FirstOrDefault((XElement x) => x.Name.LocalName == "LogonType")?.Value ?? "";
			text = xDocument.Descendants().FirstOrDefault((XElement x) => x.Name.LocalName == "UserId")?.Value;
			num = text2 switch
			{
				"Password" => 1, 
				"S4U" => 2, 
				"InteractiveToken" => 3, 
				"Group" => 4, 
				"ServiceAccount" => 5, 
				"InteractiveTokenOrPassword" => 6, 
				_ => (text != null && text.StartsWith("S-1-5-", StringComparison.Ordinal)) ? 5 : 3, 
			};
		}
		catch (Exception)
		{
		}
		val2.RegisterTask(item2, u.Data, 6, string.IsNullOrEmpty(text) ? Type.Missing : text, Type.Missing, num, Type.Missing);
	}

	private static List<DeepUndo> DeleteFirewall(DeepItem it)
	{
		dynamic val = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: false) ?? throw new InvalidOperationException("HNetCfg.FwPolicy2"));
		List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
		bool flag = false;
		string b = Environment.ExpandEnvironmentVariables(it.Target ?? "");
		foreach (dynamic item in val.Rules)
		{
			if (!string.Equals((item.Name as string) ?? "", it.Name, StringComparison.Ordinal))
			{
				continue;
			}
			if (!string.Equals(Environment.ExpandEnvironmentVariables((item.ApplicationName as string) ?? ""), b, StringComparison.OrdinalIgnoreCase))
			{
				flag = true;
				continue;
			}
			Dictionary<string, object> dictionary = new Dictionary<string, object>();
			string[] fwProps = FwProps;
			foreach (string text in fwProps)
			{
				try
				{
					object obj = ((object)item).GetType().InvokeMember(text, BindingFlags.GetProperty, null, item, null);
					if (obj != null)
					{
						string key = text;
						bool flag2 = ((obj is string || obj is int || obj is bool) ? true : false);
						dictionary[key] = (flag2 ? obj : obj.ToString());
					}
				}
				catch (Exception)
				{
				}
			}
			list.Add(dictionary);
		}
		if (list.Count == 0)
		{
			return null;
		}
		if (flag)
		{
			throw new InvalidOperationException(L("có quy tắc cùng tên của chương trình khác, không xoá", "another program has a rule with the same name, not deleted"));
		}
		foreach (Dictionary<string, object> item2 in list)
		{
			_ = item2;
			val.Rules.Remove(it.Name);
		}
		return list.Select((Dictionary<string, object> d) => new DeepUndo
		{
			Kind = "Firewall",
			Name = it.Name,
			Data = JsonSerializer.Serialize(d)
		}).ToList();
	}

	private static void RestoreFirewall(DeepUndo u)
	{
		Dictionary<string, JsonElement> dictionary = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(u.Data);
		dynamic val = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule", throwOnError: true));
		string[] array = new string[16]
		{
			"Name", "Description", "ApplicationName", "serviceName", "Protocol", "LocalPorts", "RemotePorts", "LocalAddresses", "RemoteAddresses", "Direction",
			"Action", "Grouping", "Profiles", "InterfaceTypes", "EdgeTraversal", "Enabled"
		};
		foreach (string text in array)
		{
			if (dictionary.TryGetValue(text, out var value))
			{
				object obj = value.ValueKind switch
				{
					JsonValueKind.Number => (object)value.GetInt32(), 
					JsonValueKind.True => true, 
					JsonValueKind.False => false, 
					_ => value.GetString(), 
				};
				try
				{
					((object)val).GetType().InvokeMember(text, BindingFlags.SetProperty, null, val, new object[1] { obj });
				}
				catch (Exception ex)
				{
					Diag.Silent("DeepCleaner.FwProp " + text, ex);
				}
			}
		}
		dynamic val2 = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: true));
		val2.Rules.Add(val);
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool MoveFileEx(string existing, string newName, int flags);

	private static List<DeepUndo> MoveAway(DeepItem it, string dir, int n, ref bool reboot)
	{
		string text = it.Path.TrimEnd('\\');
		bool flag = it.Kind == DeepKind.Folder;
		if (flag ? (!Directory.Exists(text)) : (!File.Exists(text)))
		{
			return null;
		}
		if (flag && (new DirectoryInfo(text).Attributes & FileAttributes.ReparsePoint) != 0)
		{
			throw new InvalidOperationException(L("là liên kết thư mục, không xoá", "is a folder link, not deleted"));
		}
		if (string.Equals(Path.GetPathRoot(text), Path.GetPathRoot(dir), StringComparison.OrdinalIgnoreCase))
		{
			string text2 = Path.Combine(dir, "files", n.ToString(), Path.GetFileName(text));
			Directory.CreateDirectory(Path.GetDirectoryName(text2));
			try
			{
				if (flag)
				{
					Directory.Move(text, text2);
				}
				else
				{
					File.Move(text, text2);
				}
				return new List<DeepUndo>
				{
					new DeepUndo
					{
						Kind = (flag ? "Folder" : "File"),
						Original = text,
						Backup = text2
					}
				};
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
				Diag.Silent("DeepCleaner.Move " + text, ex);
			}
		}
		try
		{
			if (flag)
			{
				FileSystem.DeleteDirectory(text, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
			}
			else
			{
				FileSystem.DeleteFile(text, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("DeepCleaner.Recycle " + text, ex2);
		}
		if (flag ? Directory.Exists(text) : File.Exists(text))
		{
			bool flag2 = false;
			try
			{
				if (flag)
				{
					foreach (string item in Directory.EnumerateFiles(text, "*", System.IO.SearchOption.AllDirectories))
					{
						flag2 |= MoveFileEx(item, null, 4);
					}
					foreach (string item2 in (from x in Directory.EnumerateDirectories(text, "*", System.IO.SearchOption.AllDirectories)
						orderby x.Length descending
						select x).Append(text))
					{
						flag2 |= MoveFileEx(item2, null, 4);
					}
				}
				else
				{
					flag2 = MoveFileEx(text, null, 4);
				}
			}
			catch (Exception ex3)
			{
				Diag.Silent("DeepCleaner.OnReboot " + text, ex3);
			}
			if (!flag2)
			{
				throw new IOException(L("đang được dùng, chưa xoá được", "in use, not deleted"));
			}
			reboot = true;
		}
		return new List<DeepUndo>
		{
			new DeepUndo
			{
				Kind = (flag ? "Folder" : "File"),
				Original = text,
				Recycled = true
			}
		};
	}

	public static (int Ok, int Failed, int Recycled) Restore(string dir)
	{
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		if (!AdminBackupStore.IsTrustedChild("Uninstall", dir))
		{
			Diag.Log("Uninstall", "Warn", "deep undo: bo qua thu muc sao luu khong an toan " + dir);
			return (Ok: 0, Failed: 1, Recycled: 0);
		}
		List<DeepUndo> source;
		try
		{
			source = JsonSerializer.Deserialize<List<DeepUndo>>(File.ReadAllText(Path.Combine(dir, "deep.json"))) ?? new List<DeepUndo>();
		}
		catch (Exception ex)
		{
			Diag.Log("Uninstall", "Warn", "deep undo read", ex);
			return (Ok: 0, Failed: 1, Recycled: 0);
		}
		DeepEnv env = DeepSystem.Env();
		foreach (DeepUndo item in Enumerable.Reverse(source))
		{
			try
			{
				string kind = item.Kind;
				if (kind == null)
				{
					continue;
				}
				switch (kind.Length)
				{
				default:
					continue;
				case 4:
				{
					char c = kind[0];
					if (c != 'F')
					{
						if (c == 'T' && kind == "Task")
						{
							RestoreTask(item);
							break;
						}
					}
					else if (kind == "File")
					{
						goto IL_01b1;
					}
					continue;
				}
				case 8:
					switch (kind[3])
					{
					default:
						continue;
					case 'i':
					{
						if (!(kind == "Registry"))
						{
							continue;
						}
						string[] ownServices = (item.Name ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries);
						if (!DeepGuard.RegKeyAllowed(item.Root, item.Path, ownServices))
						{
							throw new InvalidOperationException("blocked");
						}
						WriteNode(item.Root, item.Path, RegNode.FromJson(item.Data));
						break;
					}
					case 'V':
					{
						if (!(kind == "RegValue"))
						{
							continue;
						}
						if (!DeepGuard.RegValueAllowed(item.Root, item.Path, item.Value))
						{
							throw new InvalidOperationException("blocked");
						}
						using (RegistryKey registryKey = Base(item.Root))
						{
							using RegistryKey k = registryKey.CreateSubKey(item.Path, writable: true);
							WriteValue(k, JsonSerializer.Deserialize<RegVal>(item.Data));
						}
						break;
					}
					case 'e':
						if (!(kind == "Firewall"))
						{
							continue;
						}
						RestoreFirewall(item);
						break;
					}
					break;
				case 6:
					if (kind == "Folder")
					{
						goto IL_01b1;
					}
					continue;
				case 7:
					if (!(kind == "Service"))
					{
						continue;
					}
					if (!DeepGuard.RegKeyAllowed("HKLM64", item.Path, new string[1] { item.Name }))
					{
						throw new InvalidOperationException("blocked");
					}
					WriteNode("HKLM64", item.Path, RegNode.FromJson(item.Data));
					break;
				case 5:
					continue;
					IL_01b1:
					if (item.Recycled)
					{
						num3++;
						continue;
					}
					if (!LeftoverRules.Inside(item.Backup, dir))
					{
						throw new InvalidOperationException("backup path");
					}
					if ((item.Kind == "Folder") ? Directory.Exists(item.Original) : File.Exists(item.Original))
					{
						throw new IOException("exists");
					}
					if ((item.Kind == "Folder") ? (!DeepGuard.FolderAllowed(item.Original, env, installDir: true)) : (!DeepGuard.FileAllowed(item.Original, env)))
					{
						throw new InvalidOperationException("blocked");
					}
					Directory.CreateDirectory(Path.GetDirectoryName(item.Original));
					if (item.Kind == "Folder")
					{
						Directory.Move(item.Backup, item.Original);
					}
					else
					{
						File.Move(item.Backup, item.Original);
					}
					break;
				}
				num++;
			}
			catch (Exception ex2)
			{
				num2++;
				Diag.Log("Uninstall", "Warn", "deep undo " + item.Kind + " " + ((item.Original.Length > 0) ? item.Original : (item.Path + item.Name)), ex2);
			}
		}
		if (num2 == 0)
		{
			UninstallUndoStore.Remove(dir);
		}
		return (Ok: num, Failed: num2, Recycled: num3);
	}

	private static void WriteNode(string root, string path, RegNode node)
	{
		if (node == null)
		{
			throw new InvalidOperationException("backup");
		}
		using RegistryKey registryKey = Base(root);
		int num = path.LastIndexOf('\\');
		using RegistryKey parent = registryKey.CreateSubKey(path.Substring(0, num), writable: true);
		node.Name = path.Substring(num + 1);
		Restore(parent, node);
	}
}
