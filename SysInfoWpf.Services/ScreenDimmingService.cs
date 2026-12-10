using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Win32;
using SysInfoWpf.Services.Power;

namespace SysInfoWpf.Services;

public static class ScreenDimmingService
{
	private static string BackupPath => Path.Combine(AppPaths.Local, "screen_dimming_backup.json");

	public static bool HasBackup => File.Exists(BackupPath);

	public static bool RestartPending
	{
		get
		{
			try
			{
				if (!File.Exists(BackupPath))
				{
					return false;
				}
				ScreenDimmingLogic.Backup backup = JsonSerializer.Deserialize<ScreenDimmingLogic.Backup>(File.ReadAllText(BackupPath));
				DateTime dateTime = DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);
				return backup?.Writes != null && ScreenDimmingLogic.NeedsRestart(backup.Writes) && File.GetLastWriteTimeUtc(BackupPath) > dateTime;
			}
			catch (Exception ex)
			{
				Diag.Silent("ScreenDimming.Pending", ex);
				return false;
			}
		}
	}

	private static int? Dword(RegistryKey k, string name)
	{
		object obj = k?.GetValue(name);
		if (!(obj is int))
		{
			return null;
		}
		return (int)obj;
	}

	public static int? ReadCabc()
	{
		try
		{
			using RegistryKey k = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers");
			return Dword(k, "CABCOption");
		}
		catch (Exception ex)
		{
			Diag.Silent("ScreenDimming.Cabc", ex);
			return null;
		}
	}

	public static List<ScreenDimmingLogic.Adapter> ReadAdapters()
	{
		List<ScreenDimmingLogic.Adapter> list = new List<ScreenDimmingLogic.Adapter>();
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}");
			if (registryKey == null)
			{
				return list;
			}
			foreach (string item in from n in registryKey.GetSubKeyNames()
				where n.Length == 4 && n.All(char.IsDigit)
				select n)
			{
				try
				{
					using RegistryKey registryKey2 = registryKey.OpenSubKey(item);
					if (registryKey2 != null)
					{
						list.Add(new ScreenDimmingLogic.Adapter(item, registryKey2.GetValue("ProviderName") as string, registryKey2.GetValue("DriverDesc") as string, Dword(registryKey2, "FeatureTestControl"), Dword(registryKey2, "PP_VariBrightFeatureEnable")));
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("ScreenDimming.Adapter." + item, ex);
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("ScreenDimming.Adapters", ex2);
		}
		return list;
	}

	private static int? ReadValue(string key, string name)
	{
		using RegistryKey k = Registry.LocalMachine.OpenSubKey(key);
		return Dword(k, name);
	}

	public static List<(string Vi, string En, bool Off, bool Present)> Status()
	{
		return ScreenDimmingLogic.Status(ReadCabc(), ReadAdapters(), AutoBrightnessService.Read(), BatteryPowerService.ReadSaverDimsScreen());
	}

	public static bool AllOff()
	{
		return Status().All(((string Vi, string En, bool Off, bool Present) r) => r.Off);
	}

	public static (string Error, bool Restart) TurnAllOff()
	{
		bool? adapt = AutoBrightnessService.Read();
		bool? saverDim = BatteryPowerService.ReadSaverDimsScreen();
		List<ScreenDimmingLogic.Write> list = ScreenDimmingLogic.PlanOff(ReadCabc(), ReadAdapters());
		if (list.Count == 0 && adapt != true && saverDim != true)
		{
			return (Error: null, Restart: false);
		}
		string text = SaveBackup(adapt, saverDim, list);
		if (text != null)
		{
			return (Error: text, Restart: false);
		}
		if (adapt == true)
		{
			try
			{
				AutoBrightnessService.Set(on: false);
			}
			catch (Exception ex)
			{
				text = ex.Message;
				Diag.Silent("ScreenDimming.Adapt", ex);
			}
		}
		if (saverDim == true)
		{
			try
			{
				BatteryPowerService.SetSaverDimsScreen(lower: false);
			}
			catch (Exception ex2)
			{
				if (text == null)
				{
					text = ex2.Message;
				}
				Diag.Silent("ScreenDimming.SaverDim", ex2);
			}
		}
		if (text == null)
		{
			text = Apply(list);
		}
		return (Error: text, Restart: ScreenDimmingLogic.NeedsRestart(list));
	}

	public static (string Error, bool Restart) TurnOn()
	{
		bool flag;
		string text;
		(text, flag) = Restore();
		if (text != null)
		{
			return (Error: text, Restart: flag);
		}
		int? cabc = ReadCabc();
		List<ScreenDimmingLogic.Adapter> adapters = ReadAdapters();
		if (!ScreenDimmingLogic.AllOff(cabc, adapters))
		{
			return (Error: null, Restart: flag);
		}
		List<ScreenDimmingLogic.Write> list = ScreenDimmingLogic.PlanOn(cabc, adapters);
		text = Apply(list);
		if (AutoBrightnessService.Read() == false)
		{
			try
			{
				AutoBrightnessService.Set(on: true);
			}
			catch (Exception ex)
			{
				if (text == null)
				{
					text = ex.Message;
				}
				Diag.Silent("ScreenDimming.AdaptOn", ex);
			}
		}
		return (Error: text, Restart: flag || ScreenDimmingLogic.NeedsRestart(list));
	}

	private static string Apply(List<ScreenDimmingLogic.Write> plan)
	{
		string text = null;
		foreach (ScreenDimmingLogic.Write item in plan)
		{
			try
			{
				using RegistryKey registryKey = Registry.LocalMachine.CreateSubKey(item.Key, writable: true);
				registryKey.SetValue(item.Name, item.New, RegistryValueKind.DWord);
			}
			catch (Exception ex)
			{
				if (text == null)
				{
					text = ex.Message;
				}
				Diag.Silent("ScreenDimming.Write", ex);
			}
		}
		return text;
	}

	public static (string Error, bool Restart) Restore()
	{
		if (!File.Exists(BackupPath))
		{
			return (Error: null, Restart: false);
		}
		ScreenDimmingLogic.Backup backup;
		try
		{
			backup = JsonSerializer.Deserialize<ScreenDimmingLogic.Backup>(File.ReadAllText(BackupPath));
		}
		catch (Exception ex)
		{
			Diag.Silent("ScreenDimming.LoadBackup", ex);
			backup = null;
		}
		if (backup == null)
		{
			return (Error: LanguageManager.IsEnglish ? "the backup file cannot be read" : "không đọc được tệp sao lưu", Restart: false);
		}
		string text = null;
		List<ScreenDimmingLogic.Write> list = new List<ScreenDimmingLogic.Write>();
		foreach (ScreenDimmingLogic.Write item in backup.Writes ?? new List<ScreenDimmingLogic.Write>())
		{
			try
			{
				if (!ScreenDimmingLogic.ShouldRestore(ReadValue(item.Key, item.Name), item))
				{
					continue;
				}
				using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey(item.Key, writable: true);
				if (registryKey != null)
				{
					int? old = item.Old;
					if (old.HasValue)
					{
						int valueOrDefault = old.GetValueOrDefault();
						registryKey.SetValue(item.Name, valueOrDefault, RegistryValueKind.DWord);
					}
					else
					{
						registryKey.DeleteValue(item.Name, throwOnMissingValue: false);
					}
					list.Add(item);
				}
			}
			catch (Exception ex2)
			{
				if (text == null)
				{
					text = ex2.Message;
				}
				Diag.Silent("ScreenDimming.Restore", ex2);
			}
		}
		if (backup.Adapt == true)
		{
			try
			{
				AutoBrightnessService.Set(on: true);
			}
			catch (Exception ex3)
			{
				if (text == null)
				{
					text = ex3.Message;
				}
				Diag.Silent("ScreenDimming.AdaptOn", ex3);
			}
		}
		if (backup.SaverDim == true)
		{
			try
			{
				BatteryPowerService.SetSaverDimsScreen(lower: true);
			}
			catch (Exception ex4)
			{
				if (text == null)
				{
					text = ex4.Message;
				}
				Diag.Silent("ScreenDimming.SaverDimOn", ex4);
			}
		}
		if (text == null)
		{
			try
			{
				File.Delete(BackupPath);
			}
			catch (Exception ex5)
			{
				Diag.Silent("ScreenDimming.DelBackup", ex5);
			}
		}
		return (Error: text, Restart: ScreenDimmingLogic.NeedsRestart(list));
	}

	private static string SaveBackup(bool? adapt, bool? saverDim, List<ScreenDimmingLogic.Write> plan)
	{
		try
		{
			ScreenDimmingLogic.Backup backup = new ScreenDimmingLogic.Backup
			{
				Adapt = adapt,
				SaverDim = saverDim
			};
			if (File.Exists(BackupPath))
			{
				ScreenDimmingLogic.Backup backup2 = null;
				try
				{
					backup2 = JsonSerializer.Deserialize<ScreenDimmingLogic.Backup>(File.ReadAllText(BackupPath));
				}
				catch (Exception ex)
				{
					Diag.Silent("ScreenDimming.OldBackup", ex);
					File.Move(BackupPath, BackupPath + ".bad", overwrite: true);
				}
				if (backup2 != null)
				{
					backup.Adapt = backup2.Adapt == true || adapt == true;
					backup.SaverDim = backup2.SaverDim == true || saverDim == true;
					backup.Writes = backup2.Writes ?? backup.Writes;
				}
			}
			foreach (ScreenDimmingLogic.Write w in plan)
			{
				if (!backup.Writes.Any((ScreenDimmingLogic.Write x) => x.Key == w.Key && x.Name == w.Name))
				{
					backup.Writes.Add(w);
				}
			}
			Directory.CreateDirectory(AppPaths.Local);
			string text = BackupPath + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(backup));
			File.Move(text, BackupPath, overwrite: true);
			return null;
		}
		catch (Exception ex2)
		{
			Diag.Silent("ScreenDimming.SaveBackup", ex2);
			return LanguageManager.IsEnglish ? ("could not save the backup, nothing was changed (" + ex2.Message + ")") : ("không lưu được bản sao lưu nên chưa đổi gì (" + ex2.Message + ")");
		}
	}
}
