using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class FirewallBlockerService
{
	public sealed class AddResult
	{
		public int Added;

		public int Updated;

		public List<string> Failed = new List<string>();
	}

	public sealed class RunningApp
	{
		public string Name;

		public string ExePath;

		public string Folder;

		public bool System;

		public int Count;
	}

	private const string RegPath = "SOFTWARE\\HNQA\\LapCheck\\FirewallBlocker";

	private const string RegBackupPrefix = "OrigDefaultOutbound_";

	private const string RegWhitelistFlag = "WhitelistEnabled";

	private static long _svcOkAt = -5000L;

	public const string NetGrouping = "CA05 Net Blocker";

	private const string NetRulePrefix = "CA05 NetBlock - ";

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static object CreatePolicy()
	{
		Type? typeFromProgID = Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: false);
		if (typeFromProgID == null)
		{
			throw new FirewallBlockerException(L("Máy này không có Windows Firewall API (HNetCfg.FwPolicy2).", "This PC has no Windows Firewall API (HNetCfg.FwPolicy2)."));
		}
		return Activator.CreateInstance(typeFromProgID);
	}

	private static object CreateRuleObject()
	{
		Type? typeFromProgID = Type.GetTypeFromProgID("HNetCfg.FWRule", throwOnError: false);
		if (typeFromProgID == null)
		{
			throw new FirewallBlockerException(L("Máy này không có Windows Firewall API (HNetCfg.FWRule).", "This PC has no Windows Firewall API (HNetCfg.FWRule)."));
		}
		return Activator.CreateInstance(typeFromProgID);
	}

	private static object GetIndexed(object com, string prop, params object[] args)
	{
		return com.GetType().InvokeMember(prop, BindingFlags.GetProperty, null, com, args);
	}

	private static void SetIndexed(object com, string prop, params object[] args)
	{
		com.GetType().InvokeMember(prop, BindingFlags.SetProperty, null, com, args);
	}

	private static void Release(object com)
	{
		try
		{
			if (com != null && Marshal.IsComObject(com))
			{
				Marshal.FinalReleaseComObject(com);
			}
		}
		catch
		{
		}
	}

	private static FirewallBlockerLogic.RuleInfo Snapshot(dynamic r)
	{
		FirewallBlockerLogic.RuleInfo ruleInfo = new FirewallBlockerLogic.RuleInfo();
		try
		{
			ruleInfo.Name = Convert.ToString((object?)r.Name) ?? "";
		}
		catch
		{
			ruleInfo.Name = "";
		}
		try
		{
			ruleInfo.ApplicationName = Convert.ToString((object?)r.ApplicationName) ?? "";
		}
		catch
		{
			ruleInfo.ApplicationName = "";
		}
		try
		{
			ruleInfo.Direction = Convert.ToInt32((object?)r.Direction);
		}
		catch
		{
		}
		try
		{
			ruleInfo.Action = Convert.ToInt32((object?)r.Action);
		}
		catch
		{
		}
		try
		{
			ruleInfo.Enabled = Convert.ToBoolean((object?)r.Enabled);
		}
		catch
		{
		}
		try
		{
			ruleInfo.Grouping = Convert.ToString((object?)r.Grouping) ?? "";
		}
		catch
		{
			ruleInfo.Grouping = "";
		}
		try
		{
			ruleInfo.Description = Convert.ToString((object?)r.Description) ?? "";
		}
		catch
		{
			ruleInfo.Description = "";
		}
		return ruleInfo;
	}

	private static string ReadGrouping(dynamic r)
	{
		try
		{
			return Convert.ToString((object?)r.Grouping) ?? "";
		}
		catch
		{
			return "";
		}
	}

	private static void ForEachOwnRule(object policy, Action<object, FirewallBlockerLogic.RuleInfo> onRule)
	{
		object obj = ((dynamic)policy).Rules;
		try
		{
			foreach (object item in (IEnumerable)obj)
			{
				if (item != null && FirewallBlockerLogic.IsQa98Rule(ReadGrouping(item)))
				{
					onRule(item, Snapshot(item));
				}
			}
		}
		finally
		{
			Release(obj);
		}
	}

	public static bool IsServiceRunning(out string state)
	{
		state = "";
		try
		{
			using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("SELECT State FROM Win32_Service WHERE Name='MpsSvc'"))
			{
				using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
				using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection.GetEnumerator();
				if (managementObjectEnumerator.MoveNext())
				{
					ManagementBaseObject current = managementObjectEnumerator.Current;
					using (current)
					{
						state = Convert.ToString(current["State"]) ?? "";
						return string.Equals(state, "Running", StringComparison.OrdinalIgnoreCase);
					}
				}
			}
			state = "Không tìm thấy";
			return false;
		}
		catch (Exception ex)
		{
			Diag.Log("FirewallBlocker", "Warn", "Không đọc được trạng thái dịch vụ MpsSvc: " + Diag.Reason(ex), ex);
			state = "Không xác định";
			return true;
		}
	}

	public static void EnsureServiceRunning()
	{
		long tickCount = Environment.TickCount64;
		if (tickCount - Interlocked.Read(in _svcOkAt) >= 5000)
		{
			if (!IsServiceRunning(out var state))
			{
				throw new FirewallBlockerException(L("Dịch vụ Windows Defender Firewall (MpsSvc) đang không chạy (" + state + ").\nHãy mở services.msc → \"Windows Defender Firewall\" → Start (Kiểu khởi động: Automatic), hoặc kiểm tra phần mềm diệt virus khác có đang thay thế tường lửa của Windows không, rồi bấm Làm mới.", "The Windows Defender Firewall service (MpsSvc) is not running (" + state + ").\nOpen services.msc → \"Windows Defender Firewall\" → Start (Startup type: Automatic), or check whether another antivirus has replaced the Windows firewall, then click Refresh."));
			}
			Interlocked.Exchange(ref _svcOkAt, tickCount);
		}
	}

	public static List<FirewallBlockerLogic.RuleInfo> ReadOwnRules()
	{
		List<FirewallBlockerLogic.RuleInfo> list = new List<FirewallBlockerLogic.RuleInfo>();
		object obj = CreatePolicy();
		try
		{
			ForEachOwnRule(obj, (object o, FirewallBlockerLogic.RuleInfo info) =>
			{
				list.Add(info);
			});
		}
		finally
		{
			Release(obj);
		}
		return list;
	}

	public static HashSet<string> ExternalBlockedPaths()
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		object obj = null;
		try
		{
			obj = CreatePolicy();
			dynamic val = obj;
			object obj2 = val.Rules;
			try
			{
				foreach (object item in (IEnumerable)obj2)
				{
					if (item != null && !FirewallBlockerLogic.IsQa98Rule(ReadGrouping(item)))
					{
						FirewallBlockerLogic.RuleInfo ruleInfo = Snapshot(item);
						if (ruleInfo.Enabled && ruleInfo.Action == 0 && !string.IsNullOrWhiteSpace(ruleInfo.ApplicationName))
						{
							hashSet.Add(FirewallBlockerLogic.NormalizePath(ruleInfo.ApplicationName));
						}
					}
				}
			}
			finally
			{
				Release(obj2);
			}
		}
		catch (Exception ex)
		{
			Diag.Log("FirewallBlocker", "Warn", "Đọc rule chặn ngoài CA05 lỗi: " + Diag.Reason(ex), ex);
		}
		finally
		{
			Release(obj);
		}
		return hashSet;
	}

	public static FirewallStatusInfo ReadStatus()
	{
		FirewallStatusInfo firewallStatusInfo = new FirewallStatusInfo();
		firewallStatusInfo.ServiceRunning = IsServiceRunning(out firewallStatusInfo.ServiceState);
		firewallStatusInfo.BackupExists = ReadBackup().Values.Any((int? v) => v.HasValue);
		if (!firewallStatusInfo.ServiceRunning)
		{
			return firewallStatusInfo;
		}
		dynamic val = null;
		try
		{
			val = CreatePolicy();
			try
			{
				firewallStatusInfo.CurrentProfiles = Convert.ToInt32(val.CurrentProfileTypes);
			}
			catch
			{
			}
			int[] profileTypes = FirewallBlockerLogic.ProfileTypes;
			foreach (int num2 in profileTypes)
			{
				try
				{
					firewallStatusInfo.FirewallEnabled[num2] = Convert.ToBoolean(GetIndexed((object)val, "FirewallEnabled", num2));
				}
				catch
				{
				}
				try
				{
					firewallStatusInfo.DefaultOutbound[num2] = Convert.ToInt32(GetIndexed((object)val, "DefaultOutboundAction", num2));
				}
				catch
				{
				}
			}
			firewallStatusInfo.WhitelistActive = FirewallBlockerLogic.IsWhitelistActive(firewallStatusInfo.DefaultOutbound);
		}
		catch (Exception ex)
		{
			firewallStatusInfo.Error = Diag.Reason(ex);
			Diag.Log("FirewallBlocker", "Warn", "Đọc trạng thái Windows Firewall lỗi: " + firewallStatusInfo.Error, ex);
		}
		finally
		{
			Release((object)val);
		}
		return firewallStatusInfo;
	}

	public static AddResult AddApplications(IEnumerable<string> exePaths, int direction, int action)
	{
		EnsureServiceRunning();
		AddResult res = new AddResult();
		List<string> list = FirewallBlockerLogic.DistinctExePaths(exePaths);
		if (list.Count == 0)
		{
			return res;
		}
		object obj = CreatePolicy();
		try
		{
			HashSet<string> pending = new HashSet<string>(list, StringComparer.OrdinalIgnoreCase);
			ForEachOwnRule(obj, (object o, FirewallBlockerLogic.RuleInfo info) =>
			{
				if (info.Direction == direction)
				{
					string text = pending.FirstOrDefault((string p) => FirewallBlockerLogic.PathsEqual(p, info.ApplicationName));
					if (text != null)
					{
						try
						{
							if (info.Action != action)
							{
								((dynamic)o).Action = action;
								((dynamic)o).Name = FirewallBlockerLogic.RenameForAction(info.Name, action);
							}
							if (!info.Enabled)
							{
								((dynamic)o).Enabled = true;
							}
							pending.Remove(text);
							res.Updated++;
						}
						catch (Exception ex2)
						{
							pending.Remove(text);
							res.Failed.Add(text + " — " + Diag.Reason(ex2));
							Diag.Log("FirewallBlocker", "Warn", "Cập nhật rule '" + info.Name + "' lỗi: " + Diag.Reason(ex2), ex2);
						}
					}
				}
			});
			dynamic val = obj;
			foreach (string item in list.Where((string p) => pending.Contains(p)))
			{
				object obj2 = null;
				dynamic val2 = null;
				try
				{
					obj2 = CreateRuleObject();
					dynamic val3 = obj2;
					val3.Name = FirewallBlockerLogic.RuleName(item, action);
					val3.Description = "Tạo bởi CA05 Tools (Chặn ứng dụng qua Firewall).";
					val3.ApplicationName = item;
					val3.Protocol = 256;
					val3.Direction = direction;
					val3.Action = action;
					val3.Profiles = int.MaxValue;
					val3.Grouping = "CA05 App Blocker";
					val3.Enabled = true;
					val2 = val.Rules;
					val2.Add(obj2);
					res.Added++;
				}
				catch (Exception ex)
				{
					res.Failed.Add(item + " — " + Diag.Reason(ex));
					Diag.Log("FirewallBlocker", "Error", "Tạo rule cho '" + item + "' lỗi: " + Diag.Reason(ex), ex);
				}
				finally
				{
					Release((object)val2);
					Release(obj2);
				}
			}
		}
		finally
		{
			Release(obj);
		}
		return res;
	}

	private static int ApplyToTargets(IEnumerable<FirewallBlockerLogic.RuleInfo> targets, Action<dynamic, FirewallBlockerLogic.RuleInfo> change)
	{
		EnsureServiceRunning();
		HashSet<string> keys = new HashSet<string>((targets ?? Enumerable.Empty<FirewallBlockerLogic.RuleInfo>()).Select(FirewallBlockerLogic.RuleKey));
		if (keys.Count == 0)
		{
			return 0;
		}
		int n = 0;
		object obj = CreatePolicy();
		try
		{
			ForEachOwnRule(obj, (object o, FirewallBlockerLogic.RuleInfo info) =>
			{
				if (!keys.Contains(FirewallBlockerLogic.RuleKey(info)))
				{
					return;
				}
				try
				{
					change(o, info);
					n++;
				}
				catch (Exception ex)
				{
					Diag.Log("FirewallBlocker", "Warn", "Sửa rule '" + info.Name + "' lỗi: " + Diag.Reason(ex), ex);
				}
			});
		}
		finally
		{
			Release(obj);
		}
		return n;
	}

	public static int SetEnabled(IEnumerable<FirewallBlockerLogic.RuleInfo> targets, bool enabled)
	{
		return ApplyToTargets(targets, (dynamic r, FirewallBlockerLogic.RuleInfo info) =>
		{
			r.Enabled = enabled;
		});
	}

	public static int SetAction(IEnumerable<FirewallBlockerLogic.RuleInfo> targets, int action)
	{
		return ApplyToTargets(targets, (dynamic r, FirewallBlockerLogic.RuleInfo info) =>
		{
			r.Action = action;
			r.Name = FirewallBlockerLogic.RenameForAction(info.Name, action);
		});
	}

	public static int RemoveRules(IEnumerable<FirewallBlockerLogic.RuleInfo> targets)
	{
		List<KeyValuePair<string, string>> renamed = new List<KeyValuePair<string, string>>();
		ApplyToTargets(targets, (dynamic r, FirewallBlockerLogic.RuleInfo info) =>
		{
			string text = "CA05-remove-" + Guid.NewGuid().ToString("N");
			r.Name = text;
			renamed.Add(new KeyValuePair<string, string>(text, info.Name));
		});
		if (renamed.Count == 0)
		{
			return 0;
		}
		int num = 0;
		dynamic val = CreatePolicy();
		dynamic val2 = null;
		try
		{
			val2 = val.Rules;
			foreach (KeyValuePair<string, string> item in renamed)
			{
				try
				{
					val2.Remove(item.Key);
					num++;
				}
				catch (Exception ex)
				{
					Diag.Log("FirewallBlocker", "Warn", "Xóa rule lỗi: " + Diag.Reason(ex), ex);
					dynamic val3 = null;
					try
					{
						val3 = val2.Item(item.Key);
						val3.Name = item.Value;
					}
					catch (Exception ex2)
					{
						Diag.Log("FirewallBlocker", "Warn", "Trả lại tên rule '" + item.Value + "' lỗi: " + Diag.Reason(ex2), ex2);
					}
					finally
					{
						Release((object)val3);
					}
				}
			}
			return num;
		}
		finally
		{
			Release((object)val2);
			Release((object)val);
		}
	}

	public static bool IsQa98WhitelistMarked()
	{
		if (ReadBackup().Values.Any((int? v) => v.HasValue))
		{
			return true;
		}
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\HNQA\\LapCheck\\FirewallBlocker", writable: false);
			return registryKey?.GetValue("WhitelistEnabled") is int num && num == 1;
		}
		catch (Exception ex)
		{
			Diag.Log("FirewallBlocker", "Warn", "Đọc cờ danh sách trắng lỗi: " + Diag.Reason(ex), ex);
			return false;
		}
	}

	private static Dictionary<int, int?> ReadBackup()
	{
		Dictionary<int, int?> dictionary = new Dictionary<int, int?>();
		int[] profileTypes = FirewallBlockerLogic.ProfileTypes;
		foreach (int key in profileTypes)
		{
			dictionary[key] = null;
		}
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\HNQA\\LapCheck\\FirewallBlocker", writable: false);
			if (registryKey == null)
			{
				return dictionary;
			}
			profileTypes = FirewallBlockerLogic.ProfileTypes;
			foreach (int num in profileTypes)
			{
				if (registryKey.GetValue("OrigDefaultOutbound_" + FirewallBlockerLogic.ProfileKey(num)) is int value)
				{
					dictionary[num] = value;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("FirewallBlocker", "Warn", "Đọc bản sao lưu Firewall lỗi: " + Diag.Reason(ex), ex);
		}
		return dictionary;
	}

	public static void EnableWhitelist()
	{
		EnsureServiceRunning();
		object com = CreatePolicy();
		try
		{
			Dictionary<int, int> dictionary = new Dictionary<int, int>();
			int[] profileTypes = FirewallBlockerLogic.ProfileTypes;
			foreach (int num in profileTypes)
			{
				dictionary[num] = Convert.ToInt32(GetIndexed(com, "DefaultOutboundAction", num));
			}
			bool backupExists = ReadBackup().Values.Any((int? v) => v.HasValue);
			FirewallBlockerLogic.WhitelistPlan whitelistPlan = FirewallBlockerLogic.PlanEnableWhitelist(dictionary, backupExists);
			if (whitelistPlan.BackupToSave.Count > 0)
			{
				using RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SOFTWARE\\HNQA\\LapCheck\\FirewallBlocker", writable: true);
				foreach (KeyValuePair<int, int> item in whitelistPlan.BackupToSave)
				{
					registryKey.SetValue("OrigDefaultOutbound_" + FirewallBlockerLogic.ProfileKey(item.Key), item.Value, RegistryValueKind.DWord);
				}
				registryKey.SetValue("BackupTime", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), RegistryValueKind.String);
			}
			foreach (KeyValuePair<int, int> item2 in whitelistPlan.Target)
			{
				SetIndexed(com, "DefaultOutboundAction", item2.Key, item2.Value);
			}
			using RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey("SOFTWARE\\HNQA\\LapCheck\\FirewallBlocker", writable: true);
			registryKey2.SetValue("WhitelistEnabled", 1, RegistryValueKind.DWord);
		}
		finally
		{
			Release(com);
		}
	}

	public static void DisableWhitelist()
	{
		EnsureServiceRunning();
		FirewallBlockerLogic.WhitelistPlan whitelistPlan = FirewallBlockerLogic.PlanDisableWhitelist(ReadBackup());
		if (!whitelistPlan.ClearBackup || !IsQa98WhitelistMarked())
		{
			throw new InvalidOperationException(LanguageManager.IsEnglish ? "Firewall backup is missing or incomplete; outbound policy was preserved." : "Bản sao Firewall thiếu hoặc không đầy đủ; đã giữ nguyên chính sách kết nối ra.");
		}
		object com = CreatePolicy();
		try
		{
			foreach (KeyValuePair<int, int> item in whitelistPlan.Target)
			{
				SetIndexed(com, "DefaultOutboundAction", item.Key, item.Value);
			}
			foreach (KeyValuePair<int, int> item2 in whitelistPlan.Target)
			{
				if (Convert.ToInt32(GetIndexed(com, "DefaultOutboundAction", item2.Key)) != item2.Value)
				{
					throw new InvalidOperationException(LanguageManager.IsEnglish ? "Firewall restore verification failed; backup retained." : "Không xác nhận được khôi phục Firewall; đã giữ bản sao.");
				}
			}
		}
		finally
		{
			Release(com);
		}
		if (!whitelistPlan.ClearBackup)
		{
			return;
		}
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SOFTWARE\\HNQA\\LapCheck\\FirewallBlocker", writable: true);
			int[] profileTypes = FirewallBlockerLogic.ProfileTypes;
			foreach (int profile in profileTypes)
			{
				registryKey.DeleteValue("OrigDefaultOutbound_" + FirewallBlockerLogic.ProfileKey(profile), throwOnMissingValue: false);
			}
			registryKey.DeleteValue("BackupTime", throwOnMissingValue: false);
			registryKey.SetValue("WhitelistEnabled", 0, RegistryValueKind.DWord);
		}
		catch (Exception ex)
		{
			Diag.Log("FirewallBlocker", "Warn", "Xóa bản sao lưu Firewall lỗi: " + Diag.Reason(ex), ex);
		}
	}

	public static List<string> FindExeInFolder(string folder, bool recursive, int max = 2000)
	{
		List<string> list = new List<string>();
		if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
		{
			return list;
		}
		Stack<string> stack = new Stack<string>();
		stack.Push(folder);
		while (stack.Count > 0 && list.Count < max)
		{
			string path = stack.Pop();
			try
			{
				foreach (string item in Directory.EnumerateFiles(path, "*.exe"))
				{
					list.Add(item);
					if (list.Count >= max)
					{
						break;
					}
				}
			}
			catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException)
			{
			}
			if (!recursive)
			{
				continue;
			}
			try
			{
				foreach (string item2 in Directory.EnumerateDirectories(path))
				{
					try
					{
						if ((File.GetAttributes(item2) & FileAttributes.ReparsePoint) != 0)
						{
							continue;
						}
					}
					catch
					{
						continue;
					}
					stack.Push(item2);
				}
			}
			catch (Exception ex2) when (ex2 is UnauthorizedAccessException || ex2 is IOException)
			{
			}
		}
		return list;
	}

	public static List<string> ExpandDroppedPaths(IEnumerable<string> paths, bool recursive)
	{
		List<string> list = new List<string>();
		foreach (string item in paths ?? Enumerable.Empty<string>())
		{
			try
			{
				if (Directory.Exists(item))
				{
					list.AddRange(FindExeInFolder(item, recursive));
				}
				else
				{
					list.Add(item);
				}
			}
			catch
			{
			}
		}
		return FirewallBlockerLogic.DistinctExePaths(list);
	}

	public static List<RunningApp> RunningApps()
	{
		Dictionary<string, RunningApp> dictionary = new Dictionary<string, RunningApp>(StringComparer.OrdinalIgnoreCase);
		int num = 0;
		try
		{
			num = Process.GetCurrentProcess().Id;
		}
		catch
		{
		}
		string value = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
		if (string.IsNullOrEmpty(value))
		{
			value = "C:\\Windows";
		}
		Process[] processes = Process.GetProcesses();
		foreach (Process process in processes)
		{
			try
			{
				if (process.Id == num)
				{
					continue;
				}
				string text = null;
				try
				{
					text = process.MainModule?.FileName;
				}
				catch
				{
					text = null;
				}
				if (string.IsNullOrWhiteSpace(text) || !text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(text))
				{
					continue;
				}
				if (dictionary.TryGetValue(text, out var value2))
				{
					value2.Count++;
					continue;
				}
				string text2 = null;
				try
				{
					FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(text);
					text2 = (string.IsNullOrWhiteSpace(versionInfo.FileDescription) ? null : versionInfo.FileDescription.Trim());
				}
				catch
				{
				}
				if (string.IsNullOrWhiteSpace(text2))
				{
					text2 = Path.GetFileNameWithoutExtension(text);
				}
				bool system = text.StartsWith(value, StringComparison.OrdinalIgnoreCase);
				dictionary[text] = new RunningApp
				{
					Name = text2,
					ExePath = text,
					Folder = (Path.GetDirectoryName(text) ?? ""),
					System = system,
					Count = 1
				};
			}
			catch
			{
			}
			finally
			{
				try
				{
					process.Dispose();
				}
				catch
				{
				}
			}
		}
		return dictionary.Values.OrderBy((RunningApp a) => a.System ? 1 : 0).ThenBy((RunningApp a) => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
	}

	public static void OpenAdvancedFirewall()
	{
		Process.Start(new ProcessStartInfo("wf.msc")
		{
			UseShellExecute = true
		});
	}

	public static void BlockRemoteIp(string ip)
	{
		EnsureServiceRunning();
		string text = NetMonitorLogic.ParseTarget(ip)?.Key ?? "";
		if (text.Length == 0)
		{
			throw new FirewallBlockerException(LanguageManager.IsEnglish ? "Invalid IP." : "IP không hợp lệ.");
		}
		if (ListBlockedIps().Contains(text))
		{
			return;
		}
		object obj = CreatePolicy();
		try
		{
			dynamic val = obj;
			int[] array = new int[2] { 2, 1 };
			foreach (int num in array)
			{
				object obj2 = null;
				dynamic val2 = null;
				try
				{
					obj2 = CreateRuleObject();
					dynamic val3 = obj2;
					val3.Name = "CA05 NetBlock - " + text + ((num == 2) ? " (out)" : " (in)");
					val3.Description = (LanguageManager.IsEnglish ? "Block connections to this IP / range — CA05 Network monitor." : "Chặn kết nối tới IP / dải IP này — CA05 Giám sát mạng.");
					val3.Protocol = 256;
					val3.RemoteAddresses = text;
					val3.Direction = num;
					val3.Action = 0;
					val3.Profiles = int.MaxValue;
					val3.Grouping = "CA05 Net Blocker";
					val3.Enabled = true;
					val2 = val.Rules;
					val2.Add(obj2);
				}
				finally
				{
					Release((object)val2);
					Release(obj2);
				}
			}
		}
		finally
		{
			Release(obj);
		}
	}

	public static HashSet<string> ListBlockedIps()
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		dynamic val = null;
		try
		{
			val = CreatePolicy();
			object obj = val.Rules;
			try
			{
				foreach (dynamic item in (IEnumerable)obj)
				{
					if ((object)item == null || !string.Equals(ReadGrouping((object)item), "CA05 Net Blocker", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					string text = "";
					try
					{
						text = Convert.ToString((object?)item.RemoteAddresses) ?? "";
					}
					catch
					{
					}
					string[] array = text.Split(',');
					for (int i = 0; i < array.Length; i++)
					{
						string text2 = NetMonitorLogic.NormalizeRemote(array[i]);
						if (text2.Length > 0)
						{
							hashSet.Add(text2);
						}
					}
				}
			}
			finally
			{
				Release(obj);
			}
		}
		catch (Exception ex)
		{
			Diag.Log("FirewallBlocker", "Warn", "Đọc IP bị chặn lỗi: " + Diag.Reason(ex), ex);
		}
		finally
		{
			Release((object)val);
		}
		return hashSet;
	}

	public static void UnblockRemoteIp(string ip)
	{
		EnsureServiceRunning();
		string a = NetMonitorLogic.NormalizeRemote(ip);
		List<string> list = new List<string>();
		dynamic val = CreatePolicy();
		try
		{
			dynamic val2 = val.Rules;
			try
			{
				foreach (dynamic item in (IEnumerable)(object)val2)
				{
					if ((object)item == null || !string.Equals(ReadGrouping((object)item), "CA05 Net Blocker", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					string text = "";
					try
					{
						text = Convert.ToString((object?)item.RemoteAddresses) ?? "";
					}
					catch
					{
					}
					if (text.Split(',').Select(NetMonitorLogic.NormalizeRemote).Any((string t) => string.Equals(t, a, StringComparison.OrdinalIgnoreCase)))
					{
						try
						{
							string text2 = "CA05-remove-" + Guid.NewGuid().ToString("N");
							item.Name = text2;
							list.Add(text2);
						}
						catch (Exception ex)
						{
							Diag.Log("FirewallBlocker", "Warn", "Đổi tên rule IP lỗi: " + Diag.Reason(ex), ex);
						}
					}
				}
				foreach (string item2 in list)
				{
					try
					{
						val2.Remove(item2);
					}
					catch (Exception ex2)
					{
						Diag.Log("FirewallBlocker", "Warn", "Xóa rule IP lỗi: " + Diag.Reason(ex2), ex2);
					}
				}
			}
			finally
			{
				Release((object)val2);
			}
		}
		finally
		{
			Release((object)val);
		}
	}

	public static void OpenFileLocation(string path)
	{
		string text = FirewallBlockerLogic.NormalizePath(path);
		if (File.Exists(text))
		{
			if (!ShellLaunch.SelectInExplorer(text))
			{
				throw new FirewallBlockerException(L("Không mở được Explorer: " + text, "Could not open Explorer: " + text));
			}
			return;
		}
		string text2 = null;
		try
		{
			text2 = Path.GetDirectoryName(text);
		}
		catch
		{
		}
		if (string.IsNullOrEmpty(text2) || !Directory.Exists(text2))
		{
			throw new FirewallBlockerException(L("Không tìm thấy tệp hoặc thư mục: " + text, "File or folder not found: " + text));
		}
		if (!ShellLaunch.OpenFolder(text2))
		{
			throw new FirewallBlockerException(L("Không mở được Explorer: " + text2, "Could not open Explorer: " + text2));
		}
	}
}
