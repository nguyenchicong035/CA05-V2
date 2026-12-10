using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Threading;

namespace SysInfoWpf.Services;

public static class Wmi
{
	[ThreadStatic]
	private static Dictionary<string, ManagementScope> _scopes;

	private static readonly ConcurrentDictionary<string, long[]> _stats = new ConcurrentDictionary<string, long[]>();

	private static ManagementScope GetScope(string ns)
	{
		if (_scopes == null)
		{
			_scopes = new Dictionary<string, ManagementScope>(StringComparer.OrdinalIgnoreCase);
		}
		if (!_scopes.TryGetValue(ns, out var value))
		{
			value = new ManagementScope(ns);
			value.Connect();
			_scopes[ns] = value;
		}
		return value;
	}

	public static Dictionary<string, long[]> TakeStats()
	{
		Dictionary<string, long[]> dictionary = new Dictionary<string, long[]>();
		foreach (string key in _stats.Keys)
		{
			if (_stats.TryRemove(key, out var value))
			{
				dictionary[key] = value;
			}
		}
		return dictionary;
	}

	private static void Note(string cls, long ms)
	{
		long[] orAdd = _stats.GetOrAdd(cls, (string _) => new long[2]);
		Interlocked.Increment(ref orAdd[0]);
		Interlocked.Add(ref orAdd[1], ms);
	}

	public static List<WmiObj> Query(string cls, string ns = "root\\cimv2", string where = null, string area = "WMI", string props = "*", bool quiet = false, int timeoutSec = 30)
	{
		List<WmiObj> list = new List<WmiObj>();
		long timestamp = Stopwatch.GetTimestamp();
		try
		{
			string query = "SELECT " + props + " FROM " + cls + (string.IsNullOrEmpty(where) ? "" : (" WHERE " + where));
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(GetScope(ns), new ObjectQuery(query));
			managementObjectSearcher.Options.Timeout = TimeSpan.FromSeconds(Math.Max(1, timeoutSec));
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			foreach (ManagementBaseObject item in managementObjectCollection)
			{
				using (item)
				{
					Dictionary<string, object> dictionary = new Dictionary<string, object>();
					foreach (PropertyData property in item.Properties)
					{
						object obj = property.Value;
						if (obj == null)
						{
							continue;
						}
						if (property.Type == CimType.DateTime && obj is string { Length: >=14 } text)
						{
							try
							{
								obj = ManagementDateTimeConverter.ToDateTime(text);
							}
							catch (Exception ex)
							{
								Diag.Silent("Wmi.Catch", ex);
							}
						}
						dictionary[property.Name] = obj;
					}
					list.Add(new WmiObj(dictionary));
				}
			}
		}
		catch (Exception ex2)
		{
			_scopes?.Remove(ns);
			if (!quiet)
			{
				Diag.Log(area, "Warn", $"WMI {ns}:{cls} lỗi - {Diag.Reason(ex2)}", ex2);
			}
			if (!quiet && IsRepositoryFault(ex2))
			{
				SelfHealService.NoteWmiError();
			}
		}
		Note(cls, (long)Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
		return list;
	}

	public static List<WmiObj> Wql(string wql, string ns = "root\\cimv2", string area = "WMI", bool quiet = false)
	{
		List<WmiObj> list = new List<WmiObj>();
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(GetScope(ns), new ObjectQuery(wql));
			managementObjectSearcher.Options.Timeout = TimeSpan.FromSeconds(30L);
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			foreach (ManagementBaseObject item in managementObjectCollection)
			{
				using (item)
				{
					Dictionary<string, object> dictionary = new Dictionary<string, object>();
					foreach (PropertyData property in item.Properties)
					{
						object obj = property.Value;
						if (obj == null)
						{
							continue;
						}
						if (property.Type == CimType.DateTime && obj is string { Length: >=14 } text)
						{
							try
							{
								obj = ManagementDateTimeConverter.ToDateTime(text);
							}
							catch (Exception ex)
							{
								Diag.Silent("Wmi.Catch", ex);
							}
						}
						dictionary[property.Name] = obj;
					}
					list.Add(new WmiObj(dictionary));
				}
			}
		}
		catch (Exception ex2)
		{
			_scopes?.Remove(ns);
			if (!quiet)
			{
				Diag.Log(area, "Warn", $"WMI {ns}: \"{wql}\" lỗi - {Diag.Reason(ex2)}", ex2);
			}
			if (!quiet && IsRepositoryFault(ex2))
			{
				SelfHealService.NoteWmiError();
			}
		}
		return list;
	}

	public static ManagementObjectSearcher Searcher(string wql, int timeoutSec = 30)
	{
		return new ManagementObjectSearcher(wql)
		{
			Options = 
			{
				Timeout = TimeSpan.FromSeconds(timeoutSec)
			}
		};
	}

	public static string EscapeKey(string v)
	{
		return (v ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
	}

	public static WmiObj First(string cls, string ns = "root\\cimv2", string where = null, string area = "WMI", string props = "*")
	{
		List<WmiObj> list = Query(cls, ns, where, area, props);
		if (list.Count <= 0)
		{
			return null;
		}
		return list[0];
	}

	private static bool IsRepositoryFault(Exception ex)
	{
		if (ex is ManagementException { ErrorCode: var errorCode })
		{
			switch (errorCode)
			{
			case ManagementStatus.NotFound:
			case ManagementStatus.AccessDenied:
			case ManagementStatus.NotSupported:
			case ManagementStatus.InvalidNamespace:
			case ManagementStatus.InvalidClass:
			case ManagementStatus.ProviderNotFound:
			case ManagementStatus.InvalidQuery:
			case ManagementStatus.InvalidQueryType:
			case ManagementStatus.InvalidProperty:
			case ManagementStatus.Timedout:
				return false;
			}
		}
		if (!(ex is UnauthorizedAccessException))
		{
			return !(ex is TimeoutException);
		}
		return false;
	}
}
