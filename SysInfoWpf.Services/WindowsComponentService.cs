using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public static class WindowsComponentService
{
	public enum FeatureState
	{
		Unknown,
		Enabled,
		Disabled,
		EnablePending,
		DisablePending,
		Absent
	}

	private static readonly ConcurrentDictionary<string, (FeatureState State, DateTime At)> _cache = new ConcurrentDictionary<string, (FeatureState, DateTime)>(StringComparer.OrdinalIgnoreCase);

	private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5L);

	public const int QueryTimeoutMs = 120000;

	public const int SetTimeoutMs = 1200000;

	private const string ServicesKey = "SYSTEM\\CurrentControlSet\\Services\\";

	public const int DismFeatureUnknown = -2146498548;

	public static bool TryCached(string name, out FeatureState s)
	{
		if (_cache.TryGetValue(name, out (FeatureState, DateTime) value) && DateTime.UtcNow - value.Item2 < CacheTtl && value.Item1 != FeatureState.Unknown)
		{
			(s, _) = value;
			return true;
		}
		s = FeatureState.Unknown;
		return false;
	}

	public static void Forget(string name)
	{
		_cache.TryRemove(name, out (FeatureState, DateTime) _);
	}

	public static void WarmFeatures(IEnumerable<string> names)
	{
		List<string> list = (names ?? Enumerable.Empty<string>()).Where(ValidName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		if (list.Count == 0)
		{
			return;
		}
		Dictionary<string, FeatureState> dictionary;
		try
		{
			dictionary = (ElevationService.IsElevated ? QueryDism(list) : QueryWmi(list));
		}
		catch (Exception ex)
		{
			Diag.Silent("Components.Warm", ex);
			return;
		}
		DateTime utcNow = DateTime.UtcNow;
		foreach (string item in list)
		{
			if (dictionary.TryGetValue(item, out var value) && value != FeatureState.Unknown)
			{
				_cache[item] = (value, utcNow);
			}
		}
	}

	public static FeatureState ReadFeature(string name)
	{
		if (TryCached(name, out var s))
		{
			return s;
		}
		WarmFeatures(new string[1] { name });
		if (TryCached(name, out s))
		{
			return s;
		}
		throw new InvalidOperationException(L("không đọc được tính năng Windows " + name, "could not read Windows feature " + name));
	}

	public static void SetFeature(string name, bool enable)
	{
		Forget(name);
		var (num, output, flag) = RunDism(DismSetArgs(name, enable), 1200000);
		Forget(name);
		string value = DismTail(output);
		Diag.Log("Components", "Info", $"{(enable ? "Enable" : "Disable")} {name} -> {num}: {value}");
		if (flag)
		{
			throw new TimeoutException(L("DISM quá thời gian chờ", "DISM timed out"));
		}
		if (!DismSetOk(num))
		{
			throw new InvalidOperationException($"DISM 0x{num:X8}: {value}");
		}
	}

	private static Dictionary<string, FeatureState> QueryDism(List<string> names)
	{
		Dictionary<string, FeatureState> dictionary = new Dictionary<string, FeatureState>(StringComparer.OrdinalIgnoreCase);
		foreach (string name in names)
		{
			(int Code, string Output, bool TimedOut) tuple = RunDism(DismQueryArgs(name), 120000);
			var (exitCode, output, _) = tuple;
			if (tuple.TimedOut)
			{
				throw new TimeoutException("dism /Get-FeatureInfo");
			}
			dictionary[name] = ParseDismFeatureInfo(exitCode, output);
		}
		return dictionary;
	}

	private static Dictionary<string, FeatureState> QueryWmi(List<string> names)
	{
		Dictionary<string, FeatureState> dictionary = new Dictionary<string, FeatureState>(StringComparer.OrdinalIgnoreCase);
		string text = string.Join(" OR ", names.Select((string n) => "Name='" + n + "'"));
		using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("root\\CIMV2", "SELECT Name, InstallState FROM Win32_OptionalFeature WHERE " + text);
		foreach (ManagementObject item in managementObjectSearcher.Get())
		{
			using (item)
			{
				dictionary[(string)item["Name"]] = ParseState(Convert.ToString(item["InstallState"], CultureInfo.InvariantCulture));
			}
		}
		foreach (string name in names)
		{
			if (!dictionary.ContainsKey(name))
			{
				dictionary[name] = FeatureState.Absent;
			}
		}
		return dictionary;
	}

	private static (int Code, string Output, bool TimedOut) RunDism(string args, int timeoutMs)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "dism.exe"), args)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = ProcUtil.OemEncoding()
			});
			if (process == null)
			{
				return (Code: -2, Output: "", TimedOut: false);
			}
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			Task<string> task2 = process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(timeoutMs))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch (Exception ex)
				{
					Diag.Silent("Components.Dism.kill", ex);
				}
				return (Code: -1, Output: "", TimedOut: true);
			}
			string text = (task.Wait(3000) ? (task.Result ?? "") : "");
			string text2 = (task2.Wait(1000) ? (task2.Result ?? "") : "");
			return (Code: process.ExitCode, Output: text + (string.IsNullOrWhiteSpace(text2) ? "" : ("\n" + text2)), TimedOut: false);
		}
		catch (Exception ex2)
		{
			Diag.Silent("Components.Dism", ex2);
			return (Code: -2, Output: ex2.Message, TimedOut: false);
		}
	}

	public static string ReadServiceStart(string name)
	{
		if (!ValidName(name))
		{
			return null;
		}
		using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
		using RegistryKey registryKey2 = registryKey.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\" + name, writable: false);
		if (registryKey2?.GetValue("Start") is int num)
		{
			uint num2 = (uint)num;
			return num2.ToString(CultureInfo.InvariantCulture);
		}
		return null;
	}

	public static void SetServiceStart(string name, string start)
	{
		string text = ScStartWord(start);
		if (!ValidName(name) || text == null)
		{
			throw new ArgumentException(L("kiểu khởi động không hỗ trợ", "unsupported start type"));
		}
		var (num, text2) = RunSc("config \"" + name + "\" start= " + text);
		if (num != 0)
		{
			throw new InvalidOperationException($"sc.exe config {name}: {num} {text2.Trim()}");
		}
		if (start == "4")
		{
			RunSc("stop \"" + name + "\"");
		}
	}

	private static (int Code, string Output) RunSc(string args)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "sc.exe"), args)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			if (process == null)
			{
				return (Code: -2, Output: "");
			}
			string text = ProcUtil.Read(process, 30000, out var stderr);
			if (!process.HasExited)
			{
				return (Code: -1, Output: text);
			}
			return (Code: process.ExitCode, Output: text + stderr);
		}
		catch (Exception ex)
		{
			Diag.Silent("Components.Sc", ex);
			return (Code: -2, Output: ex.Message);
		}
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static FeatureState ParseState(string s)
	{
		s = (s ?? "").Trim();
		if (s.Length == 0 || s.Equals("Absent", StringComparison.OrdinalIgnoreCase) || s == "3")
		{
			return FeatureState.Absent;
		}
		if (s.Equals("Enabled", StringComparison.OrdinalIgnoreCase) || s == "1")
		{
			return FeatureState.Enabled;
		}
		if (s.Equals("EnablePending", StringComparison.OrdinalIgnoreCase))
		{
			return FeatureState.EnablePending;
		}
		if (s.Equals("DisablePending", StringComparison.OrdinalIgnoreCase))
		{
			return FeatureState.DisablePending;
		}
		if (s.StartsWith("Disabled", StringComparison.OrdinalIgnoreCase) || s == "2")
		{
			return FeatureState.Disabled;
		}
		return FeatureState.Unknown;
	}

	public static string ToValue(FeatureState s)
	{
		switch (s)
		{
		case FeatureState.Enabled:
		case FeatureState.EnablePending:
			return "1";
		case FeatureState.Disabled:
		case FeatureState.DisablePending:
			return "0";
		default:
			return null;
		}
	}

	public static Dictionary<string, FeatureState> ParseQueryOutput(string output)
	{
		Dictionary<string, FeatureState> dictionary = new Dictionary<string, FeatureState>(StringComparer.OrdinalIgnoreCase);
		string[] array = (output ?? "").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].Trim();
			int num = text.IndexOf('=');
			if (num > 0)
			{
				string key = text.Substring(0, num).Trim();
				string text2 = text.Substring(num + 1).Trim();
				dictionary[key] = ((!text2.StartsWith("Error", StringComparison.OrdinalIgnoreCase)) ? ParseState(text2) : FeatureState.Unknown);
			}
		}
		return dictionary;
	}

	public static bool ValidName(string name)
	{
		if (!string.IsNullOrEmpty(name) && name.Length <= 128)
		{
			return name.All((char c) =>
			{
				bool flag = char.IsLetterOrDigit(c);
				if (!flag)
				{
					bool flag2 = ((c == '-' || c == '.' || c == '_') ? true : false);
					flag = flag2;
				}
				return flag;
			});
		}
		return false;
	}

	public static string DismSetArgs(string name, bool enable)
	{
		if (!ValidName(name))
		{
			throw new ArgumentException("feature name", "name");
		}
		return "/Online /English /NoRestart /" + (enable ? "Enable" : "Disable") + "-Feature /FeatureName:" + name;
	}

	public static string DismQueryArgs(string name)
	{
		if (!ValidName(name))
		{
			throw new ArgumentException("feature name", "name");
		}
		return "/Online /English /Get-FeatureInfo /FeatureName:" + name;
	}

	public static bool DismSetOk(int exitCode)
	{
		if (exitCode != 0)
		{
			return exitCode == 3010;
		}
		return true;
	}

	public static FeatureState ParseDismFeatureInfo(int exitCode, string output)
	{
		switch (exitCode)
		{
		case -2146498548:
			return FeatureState.Absent;
		default:
			return FeatureState.Unknown;
		case 0:
		{
			string[] array = (output ?? "").Split('\n');
			for (int i = 0; i < array.Length; i++)
			{
				string text = array[i].Trim();
				if (!text.StartsWith("State", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				int num = text.IndexOf(':');
				if (num >= 0 && text.Substring(0, num).Trim().Length == 5)
				{
					string text2 = text.Substring(num + 1).Replace(" ", "");
					FeatureState featureState = ParseState(text2);
					if (featureState != FeatureState.Absent || text2.Length != 0)
					{
						return featureState;
					}
					return FeatureState.Unknown;
				}
			}
			return FeatureState.Unknown;
		}
		}
	}

	public static string DismTail(string output)
	{
		List<string> list = (from l in (output ?? "").Split('\n')
			select l.Trim() into l
			where l.Length > 0 && !l.StartsWith("[", StringComparison.Ordinal)
			select l).ToList();
		string text = string.Join(" ", list.Skip(Math.Max(0, list.Count - 3)));
		if (text.Length <= 300)
		{
			return text;
		}
		return text.Substring(text.Length - 300);
	}

	public static string ScStartWord(string start)
	{
		return start switch
		{
			"2" => "auto", 
			"3" => "demand", 
			"4" => "disabled", 
			_ => null, 
		};
	}
}
