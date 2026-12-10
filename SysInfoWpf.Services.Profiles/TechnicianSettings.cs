using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using SysInfoWpf.Services.Prefs;

namespace SysInfoWpf.Services.Profiles;

public sealed class TechnicianSettings
{
	public static string DefaultPath => Path.Combine(AppPaths.Local, "technician.json");

	[JsonPropertyName("shared_cache_dir")]
	public string SharedCacheDir { get; set; } = "";

	[JsonPropertyName("shared_cache_write")]
	public bool SharedCacheWrite { get; set; }

	[JsonPropertyName("shared_cache_gb")]
	public int SharedCacheGb { get; set; } = 50;

	[JsonIgnore]
	public long SharedCacheLimitBytes => (long)Math.Max(0, SharedCacheGb) * 1024L * 1024 * 1024;

	public string SharedRootOrNull()
	{
		try
		{
			return (!string.IsNullOrWhiteSpace(SharedCacheDir) && Path.IsPathFullyQualified(SharedCacheDir) && Directory.Exists(SharedCacheDir)) ? SharedCacheDir : null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	private void FromPrefs()
	{
		try
		{
			UserPrefs current = UserPrefs.Current;
			if (current.Has("tech.shared_cache_dir"))
			{
				SharedCacheDir = current.Get("tech.shared_cache_dir", SharedCacheDir) ?? "";
			}
			if (current.Has("tech.shared_cache_write"))
			{
				SharedCacheWrite = current.Get("tech.shared_cache_write", SharedCacheWrite);
			}
			if (current.Has("tech.shared_cache_gb"))
			{
				SharedCacheGb = (int)current.Get("tech.shared_cache_gb", (long)SharedCacheGb);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Technician.prefs", ex);
		}
	}

	private void ToPrefs()
	{
		try
		{
			UserPrefs current = UserPrefs.Current;
			current.Set("tech.shared_cache_dir", SharedCacheDir ?? "");
			current.Set("tech.shared_cache_write", SharedCacheWrite);
			current.Set("tech.shared_cache_gb", (long)SharedCacheGb);
		}
		catch (Exception ex)
		{
			Diag.Silent("Technician.prefs", ex);
		}
	}

	public static TechnicianSettings Load(string path = null)
	{
		try
		{
			bool flag = path == null;
			if (path == null)
			{
				path = DefaultPath;
			}
			TechnicianSettings technicianSettings = (File.Exists(path) ? (JsonSerializer.Deserialize<TechnicianSettings>(File.ReadAllText(path)) ?? new TechnicianSettings()) : new TechnicianSettings());
			TechnicianSettings technicianSettings2 = technicianSettings;
			if (technicianSettings2.SharedCacheDir == null)
			{
				string text = (technicianSettings2.SharedCacheDir = "");
			}
			if (flag)
			{
				technicianSettings.FromPrefs();
			}
			return technicianSettings;
		}
		catch (Exception ex)
		{
			Diag.Silent("Technician.load", ex);
			return new TechnicianSettings();
		}
	}

	public void Save(string path = null)
	{
		try
		{
			if (path == null)
			{
				ToPrefs();
			}
			if (path == null)
			{
				path = DefaultPath;
			}
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			string text = path + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(this, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
			File.Move(text, path, overwrite: true);
		}
		catch (Exception ex)
		{
			Diag.Silent("Technician.save", ex);
		}
	}
}
