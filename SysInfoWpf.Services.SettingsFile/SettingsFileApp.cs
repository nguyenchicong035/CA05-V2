using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SysInfoWpf.Services.AutoUpdate;
using SysInfoWpf.Services.Prefs;

namespace SysInfoWpf.Services.SettingsFile;

public static class SettingsFileApp
{
	public const string ApplyArg = "--apply-settings";

	public const string NoSeedVar = "CA05_NO_SEED";

	private static readonly object Gate = new object();

	public static SettingsFileService Service
	{
		get
		{
			lock (Gate)
			{
				if (SettingsFileService.Current != null)
				{
					return SettingsFileService.Current;
				}
				return SettingsFileService.Current = new SettingsFileService(UserPrefs.Current, AppPaths.MachineTag, Path.Combine(PrefsFile.Dir, "SettingsBackups"))
				{
					TrayImageDir = TrayDesignStore.Folder,
					LibraryDir = ProfileService.LibraryDir,
					AppVersion = SafeVersion(),
					SeedPath = SeedPath,
					TrayIcons = () => (from kv in AppSettings.ExportTrayKeys()
						where kv.Key.StartsWith("TrayIcon", StringComparison.Ordinal) && kv.Key.Length == 9
						select kv).ToDictionary((KeyValuePair<string, string> kv) => "tray.icon" + kv.Key.Substring(8), (KeyValuePair<string, string> kv) => kv.Value, StringComparer.Ordinal),
					ApplyTrayIcons = (IDictionary<string, string> d) =>
					{
						AppSettings.ImportTrayKeys(d.ToDictionary((KeyValuePair<string, string> kv) => "TrayIcon" + kv.Key.Substring("tray.icon".Length), (KeyValuePair<string, string> kv) => kv.Value, StringComparer.Ordinal));
						TrayDesignStore.CleanupUnused();
					},
					NormalizeImage = TrayDesignStore.NormalizePng,
					ApplyExternal = ApplyExternal
				};
			}
		}
	}

	public static string SeedPath => Path.Combine(AppContext.BaseDirectory, "CA05.qa98settings");

	private static string SafeVersion()
	{
		try
		{
			return AppTelemetryService.AppVersion();
		}
		catch (Exception)
		{
			return "";
		}
	}

	private static bool ApplyExternal(string key, bool on)
	{
		if (!(key == "ui.start_with_windows"))
		{
			if (key == "autoupd.enabled")
			{
				if (!on)
				{
					AutoUpdateService.Update((AutoUpdateStore x) =>
					{
						x.Settings.Enabled = false;
					});
					if (ElevationService.IsElevated)
					{
						AutoUpdateService.Unregister();
					}
					return true;
				}
				if (!ElevationService.IsElevated || !AutoUpdateService.LoadStore().Settings.ConsentUtc.HasValue)
				{
					return false;
				}
				return AutoUpdateService.Register(AutoUpdateService.Update((AutoUpdateStore x) =>
				{
					x.Settings.Enabled = true;
				}).Settings).Ok;
			}
			return true;
		}
		if (!ElevationService.IsElevated)
		{
			return false;
		}
		return AppSettings.SetStartWithWindows(on);
	}

	public static void RunEarly(string[] args)
	{
		try
		{
			if (!(Environment.GetEnvironmentVariable("CA05_NO_SEED") == "1"))
			{
				string text = ArgPath(args);
				SettingsFileService service = Service;
				string text2 = UserPrefs.Current.Get<string>("ui.language");
				if (text != null)
				{
					service.ApplySeed(text, force: true);
				}
				else
				{
					service.ApplySeed(SeedPath);
				}
				string text3 = UserPrefs.Current.Get<string>("ui.language");
				bool flag = ((text3 == "vi" || text3 == "en") ? true : false);
				if (flag && text3 != text2)
				{
					LanguageManager.SaveForNextStart(text3);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsFile.early", ex);
		}
	}

	private static string ArgPath(string[] args)
	{
		if (args == null)
		{
			return null;
		}
		for (int i = 0; i + 1 < args.Length; i++)
		{
			if (!string.Equals(args[i], "--apply-settings", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text = args[i + 1];
			try
			{
				if (!Path.IsPathFullyQualified(text) || !text.EndsWith(".qa98settings", StringComparison.OrdinalIgnoreCase) || !File.Exists(text))
				{
					return null;
				}
				return Path.GetFullPath(text);
			}
			catch (Exception)
			{
				return null;
			}
		}
		return null;
	}

	public static void BackupBeforeUpdate()
	{
		try
		{
			Service.Backup();
		}
		catch (Exception ex)
		{
			Diag.Silent("SettingsFile.preUpdate", ex);
		}
	}
}
