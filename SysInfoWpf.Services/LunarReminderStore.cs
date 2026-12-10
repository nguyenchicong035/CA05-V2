using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SysInfoWpf.Services;

public static class LunarReminderStore
{
	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		Converters = { (JsonConverter)new JsonStringEnumConverter() }
	};

	private static LunarReminderData _cache;

	private static DateTime _cacheStamp = DateTime.MinValue;

	public static string FilePath => Path.Combine(AppPaths.Local, "lunar_reminders.json");

	private static string FiredPath => Path.Combine(AppPaths.Local, "lunar_reminders_fired.json");

	private static string SnoozePath => Path.Combine(AppPaths.Local, "lunar_reminders_snooze.json");

	public static event Action Changed;

	public static List<ReminderSnooze> LoadSnoozes()
	{
		try
		{
			if (File.Exists(SnoozePath))
			{
				return JsonSerializer.Deserialize<List<ReminderSnooze>>(File.ReadAllText(SnoozePath)) ?? new List<ReminderSnooze>();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarReminders.LoadSnoozes", ex);
		}
		return new List<ReminderSnooze>();
	}

	public static void SaveSnoozes(List<ReminderSnooze> list)
	{
		try
		{
			Directory.CreateDirectory(AppPaths.Local);
			string text = SnoozePath + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(list));
			File.Move(text, SnoozePath, overwrite: true);
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarReminders.SaveSnoozes", ex);
		}
	}

	public static void AddSnooze(ReminderSnooze s)
	{
		List<ReminderSnooze> list = LoadSnoozes();
		list.Add(s);
		SaveSnoozes(list);
	}

	public static LunarReminderData Load()
	{
		try
		{
			if (File.Exists(FilePath))
			{
				return JsonSerializer.Deserialize<LunarReminderData>(File.ReadAllText(FilePath), Json) ?? new LunarReminderData();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarReminders.Load", ex);
		}
		return new LunarReminderData();
	}

	public static void Save(LunarReminderData data)
	{
		try
		{
			Directory.CreateDirectory(AppPaths.Local);
			string text = FilePath + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(data, Json));
			File.Move(text, FilePath, overwrite: true);
			Changed?.Invoke();
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarReminders.Save", ex);
		}
	}

	public static LunarReminderData Cached()
	{
		DateTime dateTime = LastWrite();
		if (_cache == null || dateTime != _cacheStamp)
		{
			_cache = Load();
			_cacheStamp = dateTime;
		}
		return _cache;
	}

	public static DateTime LastWrite()
	{
		try
		{
			return File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;
		}
		catch (Exception)
		{
			return DateTime.MinValue;
		}
	}

	public static HashSet<string> LoadFired()
	{
		try
		{
			if (File.Exists(FiredPath))
			{
				return new HashSet<string>(JsonSerializer.Deserialize<List<string>>(File.ReadAllText(FiredPath)) ?? new List<string>());
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarReminders.LoadFired", ex);
		}
		return new HashSet<string>();
	}

	public static void SaveFired(HashSet<string> fired, DateTime today)
	{
		try
		{
			List<string> value = fired.Where((string k) =>
			{
				string[] array = k.Split('|');
				foreach (string text in array)
				{
					if (text.Length == 8 && DateTime.TryParseExact(text, "yyyyMMdd", null, DateTimeStyles.None, out var result))
					{
						return result >= today.AddDays(-7.0);
					}
				}
				return true;
			}).ToList();
			Directory.CreateDirectory(AppPaths.Local);
			File.WriteAllText(FiredPath, JsonSerializer.Serialize(value));
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarReminders.SaveFired", ex);
		}
	}
}
