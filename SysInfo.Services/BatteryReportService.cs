using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;
using SysInfoWpf.Services;

namespace SysInfo.Services;

public static class BatteryReportService
{
	public const int MaxSessions = 10;

	public const string HistoryFileName = "battery_history.json";

	public const string RecoveryFileName = "CA05_Battery_CrashRecovery.json";

	private static readonly object RecGate = new object();

	private static readonly object Gate = new object();

	private static List<BatterySession> _cache;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		Converters = { (JsonConverter)new JsonStringEnumConverter() }
	};

	public static string HistoryPath => BatteryStorage.Combine("battery_history.json");

	public static string RecoveryPath => BatteryStorage.Combine("CA05_Battery_CrashRecovery.json");

	public static bool SaveRecovery(BatteryCrashRecovery rec)
	{
		if (rec == null)
		{
			return false;
		}
		lock (RecGate)
		{
			try
			{
				byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(JsonSerializer.Serialize(rec, Json));
				AtomicWrite(RecoveryPath, bytes, hidden: false);
				return true;
			}
			catch (Exception ex)
			{
				Diag.Log("BatteryReport", "Warn", "Ghi CrashRecovery lỗi: " + Diag.Reason(ex), ex);
				return false;
			}
		}
	}

	public static BatteryCrashRecovery LoadRecovery()
	{
		lock (RecGate)
		{
			string recoveryPath = RecoveryPath;
			try
			{
				if (!File.Exists(recoveryPath))
				{
					return null;
				}
				BatteryCrashRecovery batteryCrashRecovery = JsonSerializer.Deserialize<BatteryCrashRecovery>(File.ReadAllText(recoveryPath, Encoding.UTF8), Json);
				if (batteryCrashRecovery != null)
				{
					BatteryCrashRecovery batteryCrashRecovery2 = batteryCrashRecovery;
					if (batteryCrashRecovery2.Points == null)
					{
						List<CrashRecoveryPoint> list = (batteryCrashRecovery2.Points = new List<CrashRecoveryPoint>());
					}
				}
				return batteryCrashRecovery;
			}
			catch (Exception ex)
			{
				Diag.Log("BatteryReport", "Warn", "CrashRecovery hỏng: " + Diag.Reason(ex), ex);
				try
				{
					File.Move(recoveryPath, recoveryPath + ".bad", overwrite: true);
				}
				catch (Exception ex2)
				{
					Diag.Silent("BatteryReportService.Catch", ex2);
				}
				return null;
			}
		}
	}

	public static void DeleteRecovery()
	{
		lock (RecGate)
		{
			try
			{
				File.Delete(RecoveryPath);
				File.Delete(RecoveryPath + ".tmp");
			}
			catch (Exception ex)
			{
				Diag.Silent("BatteryReportService.Catch", ex);
			}
		}
	}

	internal static BatterySession MergeSession(BatterySession old, BatterySession neu)
	{
		if (old == null)
		{
			return neu;
		}
		if (old.Steps != null && neu.Steps != null && Enumerable.Count(old.Steps, (BatterySessionStep x) => x.RateKnown) > Enumerable.Count(neu.Steps, (BatterySessionStep x) => x.RateKnown) && old.Steps.Count >= neu.Steps.Count)
		{
			neu.Steps = old.Steps;
		}
		PropertyInfo[] properties = typeof(BatterySession).GetProperties();
		foreach (PropertyInfo propertyInfo in properties)
		{
			if (!propertyInfo.CanRead || !propertyInfo.CanWrite || propertyInfo.GetIndexParameters().Length != 0)
			{
				continue;
			}
			Type type = Nullable.GetUnderlyingType(propertyInfo.PropertyType) ?? propertyInfo.PropertyType;
			if (!(type == typeof(bool)) && !type.IsEnum && !(propertyInfo.Name == "EndPercent"))
			{
				object value = propertyInfo.GetValue(neu);
				object value2 = propertyInfo.GetValue(old);
				if (value2 != null && (value == null || value is string { Length: 0 } || value is ICollection { Count: 0 } || (value is double num2 && (num2 == 0.0 || double.IsNaN(num2))) || (value is int && (int)value == 0) || (value is long num3 && num3 == 0)))
				{
					propertyInfo.SetValue(neu, value2);
				}
			}
		}
		return neu;
	}

	public static bool SaveSession(BatterySession session, out string error)
	{
		error = null;
		if (session == null)
		{
			error = "Phiên test rỗng.";
			return false;
		}
		lock (Gate)
		{
			try
			{
				List<BatterySession> list = LoadCacheLocked();
				session.LastUpdate = DateTime.Now;
				int num = list.FindIndex((BatterySession x) => x.Id == session.Id);
				if (num >= 0)
				{
					list[num] = MergeSession(list[num], session);
				}
				else
				{
					list.Insert(0, session);
				}
				list.Sort((BatterySession a, BatterySession b) => b.StartTime.CompareTo(a.StartTime));
				if (list.Count > 10)
				{
					list.RemoveRange(10, list.Count - 10);
				}
			}
			catch (Exception ex)
			{
				error = "Không xử lý được lịch sử test: " + ex.Message;
				Diag.Log("BatteryReport", "Warn", error, ex);
				return false;
			}
			try
			{
				BatteryHistoryFile value = new BatteryHistoryFile
				{
					Sessions = _cache
				};
				byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(JsonSerializer.Serialize(value, Json));
				AtomicWrite(HistoryPath, bytes, hidden: true);
			}
			catch (Exception ex2)
			{
				error = "Ghi lịch sử test lỗi: " + ex2.Message;
				Diag.Log("BatteryReport", "Warn", "Ghi battery_history.json lỗi: " + Diag.Reason(ex2), ex2);
				return false;
			}
			return true;
		}
	}

	public static string GetDeviceName()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("HARDWARE\\DESCRIPTION\\System\\BIOS");
			string text = ((registryKey?.GetValue("SystemManufacturer") as string) ?? "").Trim();
			string text2 = ((registryKey?.GetValue("SystemProductName") as string) ?? "").Trim();
			string text3 = (text + " " + text2).Trim();
			if (text3.Length > 0)
			{
				return text3;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryReportService.Catch", ex);
		}
		return Environment.MachineName;
	}

	public static bool DeleteSession(string id)
	{
		if (string.IsNullOrEmpty(id))
		{
			return false;
		}
		lock (Gate)
		{
			try
			{
				List<BatterySession> list = LoadCacheLocked();
				if (list.RemoveAll((BatterySession x) => x.Id == id) == 0)
				{
					return false;
				}
				BatteryHistoryFile value = new BatteryHistoryFile
				{
					Sessions = list
				};
				AtomicWrite(HistoryPath, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(JsonSerializer.Serialize(value, Json)), hidden: true);
				return true;
			}
			catch (Exception ex)
			{
				Diag.Log("BatteryReport", "Warn", "Xóa phiên khỏi lịch sử lỗi: " + Diag.Reason(ex), ex);
				return false;
			}
		}
	}

	public static IReadOnlyList<BatterySession> LoadHistory()
	{
		lock (Gate)
		{
			return LoadCacheLocked().ToList();
		}
	}

	private static List<BatterySession> LoadCacheLocked()
	{
		if (_cache != null)
		{
			return _cache;
		}
		List<BatterySession> list = new List<BatterySession>();
		string historyPath = HistoryPath;
		try
		{
			if (File.Exists(historyPath))
			{
				BatteryHistoryFile batteryHistoryFile = JsonSerializer.Deserialize<BatteryHistoryFile>(File.ReadAllText(historyPath, Encoding.UTF8), Json);
				if (batteryHistoryFile?.Sessions != null)
				{
					list.AddRange(batteryHistoryFile.Sessions.Where((BatterySession s) => s != null));
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("BatteryReport", "Warn", "battery_history.json hỏng, bắt đầu lịch sử mới: " + Diag.Reason(ex), ex);
			try
			{
				File.SetAttributes(historyPath, FileAttributes.Normal);
				File.Move(historyPath, historyPath + ".bad", overwrite: true);
			}
			catch (Exception ex2)
			{
				Diag.Silent("BatteryReportService.Catch", ex2);
			}
			list.Clear();
		}
		foreach (BatterySession item in list)
		{
			BatterySession batterySession = item;
			if (batterySession.Steps == null)
			{
				List<BatterySessionStep> list2 = (batterySession.Steps = new List<BatterySessionStep>());
			}
			batterySession = item;
			if (batterySession.Events == null)
			{
				List<string> list4 = (batterySession.Events = new List<string>());
			}
			if (item.Status == BatterySessionStatus.Running)
			{
				item.Status = BatterySessionStatus.Interrupted;
				batterySession = item;
				DateTime? endTime = batterySession.EndTime;
				DateTime valueOrDefault = endTime.GetValueOrDefault();
				if (!endTime.HasValue)
				{
					valueOrDefault = ((item.LastUpdate != default(DateTime)) ? item.LastUpdate : item.StartTime.AddSeconds(item.ElapsedSec));
					DateTime? dateTime = (batterySession.EndTime = valueOrDefault);
				}
				batterySession = item;
				if (batterySession.StopReason == null)
				{
					string text = (batterySession.StopReason = "Ứng dụng bị đóng / máy tắt đột ngột trong lúc test");
				}
			}
		}
		list.Sort((BatterySession a, BatterySession b) => b.StartTime.CompareTo(a.StartTime));
		if (list.Count > 10)
		{
			list.RemoveRange(10, list.Count - 10);
		}
		_cache = list;
		return _cache;
	}

	private static void AtomicWrite(string path, byte[] bytes, bool hidden)
	{
		string text = path + ".tmp";
		using (FileStream fileStream = new FileStream(text, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
		{
			fileStream.Write(bytes, 0, bytes.Length);
			fileStream.Flush(flushToDisk: true);
		}
		try
		{
			if (File.Exists(path))
			{
				File.SetAttributes(path, FileAttributes.Normal);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryReportService.Catch", ex);
		}
		try
		{
			File.Move(text, path, overwrite: true);
		}
		catch (IOException)
		{
			File.WriteAllBytes(path, bytes);
			try
			{
				File.Delete(text);
			}
			catch (Exception ex3)
			{
				Diag.Silent("BatteryReportService.Catch", ex3);
			}
		}
		if (hidden)
		{
			try
			{
				File.SetAttributes(path, FileAttributes.Hidden);
			}
			catch (Exception ex4)
			{
				Diag.Silent("BatteryReportService.Catch", ex4);
			}
		}
	}
}
