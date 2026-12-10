using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace SysInfoWpf.Services.AutoUpdate;

public sealed class AutoUpdateStore
{
	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		Converters = { (JsonConverter)new JsonStringEnumConverter() }
	};

	public const string MutexName = "Local\\CA05.HNQA.AutoUpdateStore";

	public static string DefaultPath => Path.Combine(AppPaths.Local, "auto_update.json");

	public int Version { get; set; } = 1;

	public AutoUpdateSettings Settings { get; set; } = new AutoUpdateSettings();

	public Dictionary<string, AppPolicy> Policies { get; set; } = new Dictionary<string, AppPolicy>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, PinKind> OwnedPins { get; set; } = new Dictionary<string, PinKind>(StringComparer.OrdinalIgnoreCase);

	public List<PendingUpdate> Pending { get; set; } = new List<PendingUpdate>();

	public SessionSummary LastRun { get; set; }

	public string ToJson()
	{
		return JsonSerializer.Serialize(this, Json);
	}

	public static AutoUpdateStore FromJson(string json)
	{
		try
		{
			AutoUpdateStore autoUpdateStore = JsonSerializer.Deserialize<AutoUpdateStore>(json ?? "", Json);
			if (autoUpdateStore == null || autoUpdateStore.Version != 1)
			{
				return null;
			}
			AutoUpdateStore autoUpdateStore2 = autoUpdateStore;
			if (autoUpdateStore2.Settings == null)
			{
				AutoUpdateSettings autoUpdateSettings = (autoUpdateStore2.Settings = new AutoUpdateSettings());
			}
			autoUpdateStore.Policies = new Dictionary<string, AppPolicy>(autoUpdateStore.Policies ?? new Dictionary<string, AppPolicy>(), StringComparer.OrdinalIgnoreCase);
			autoUpdateStore.OwnedPins = new Dictionary<string, PinKind>(autoUpdateStore.OwnedPins ?? new Dictionary<string, PinKind>(), StringComparer.OrdinalIgnoreCase);
			autoUpdateStore2 = autoUpdateStore;
			if (autoUpdateStore2.Pending == null)
			{
				List<PendingUpdate> list = (autoUpdateStore2.Pending = new List<PendingUpdate>());
			}
			autoUpdateStore.Pending.RemoveAll((PendingUpdate p) => p == null || string.IsNullOrWhiteSpace(p.Key));
			autoUpdateStore.Settings.DailyMinutes = Math.Clamp(autoUpdateStore.Settings.DailyMinutes, 0, 1439);
			return autoUpdateStore;
		}
		catch (Exception ex)
		{
			Diag.Silent("AutoUpdateStore.parse", ex);
			return null;
		}
	}

	public static AutoUpdateStore Load(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return new AutoUpdateStore();
			}
			AutoUpdateStore autoUpdateStore = FromJson(File.ReadAllText(path));
			if (autoUpdateStore != null)
			{
				return autoUpdateStore;
			}
			try
			{
				File.Move(path, path + ".bad", overwrite: true);
			}
			catch (Exception ex)
			{
				Diag.Silent("AutoUpdateStore.bad", ex);
			}
			Diag.Log("AutoUpdate", "Warn", "auto_update.json hong => doi ten .bad, mo trong");
		}
		catch (Exception ex2)
		{
			Diag.Silent("AutoUpdateStore.load", ex2);
		}
		return new AutoUpdateStore();
	}

	public bool Save(string path)
	{
		string text = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllText(text, ToJson());
			File.Move(text, path, overwrite: true);
			return true;
		}
		catch (Exception ex)
		{
			Diag.Log("AutoUpdate", "Warn", "auto_update.json: khong ghi duoc", ex);
			try
			{
				File.Delete(text);
			}
			catch (Exception)
			{
			}
			return false;
		}
	}

	private static string ReadShared(string path)
	{
		int num = 0;
		while (true)
		{
			try
			{
				return File.ReadAllText(path);
			}
			catch (IOException) when (num < 4)
			{
				Thread.Sleep(50 * (num + 1));
			}
			num++;
		}
	}

	public static (bool Ok, AutoUpdateStore Store) Update(string path, Action<AutoUpdateStore> change, string mutexName, TimeSpan wait)
	{
		using Mutex mutex = new Mutex(initiallyOwned: false, mutexName);
		bool flag;
		try
		{
			flag = mutex.WaitOne(wait);
		}
		catch (AbandonedMutexException)
		{
			flag = true;
		}
		if (!flag)
		{
			Diag.Log("AutoUpdate", "Warn", "auto_update.json: lock not acquired, update skipped");
			AutoUpdateStore autoUpdateStore = null;
			try
			{
				if (File.Exists(path))
				{
					autoUpdateStore = FromJson(ReadShared(path));
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("AutoUpdateStore.nolock-read", ex2);
			}
			if (autoUpdateStore == null)
			{
				autoUpdateStore = new AutoUpdateStore();
			}
			change(autoUpdateStore);
			return (Ok: false, Store: autoUpdateStore);
		}
		try
		{
			AutoUpdateStore autoUpdateStore2;
			try
			{
				autoUpdateStore2 = ((!File.Exists(path)) ? new AutoUpdateStore() : FromJson(ReadShared(path)));
			}
			catch (Exception ex3)
			{
				Diag.Log("AutoUpdate", "Warn", "auto_update.json: doc loi, khong ghi", ex3);
				AutoUpdateStore autoUpdateStore3 = new AutoUpdateStore();
				change(autoUpdateStore3);
				return (Ok: false, Store: autoUpdateStore3);
			}
			if (autoUpdateStore2 == null)
			{
				autoUpdateStore2 = Load(path);
			}
			change(autoUpdateStore2);
			return (Ok: autoUpdateStore2.Save(path), Store: autoUpdateStore2);
		}
		finally
		{
			mutex.ReleaseMutex();
		}
	}

	public void AddPending(PendingUpdate p)
	{
		PendingUpdate pendingUpdate = Pending.FirstOrDefault((PendingUpdate x) => string.Equals(x.Key, p.Key, StringComparison.OrdinalIgnoreCase));
		if (pendingUpdate == null)
		{
			Pending.Add(p);
			return;
		}
		pendingUpdate.Name = p.Name;
		pendingUpdate.NameVi = p.NameVi;
		pendingUpdate.NameEn = p.NameEn;
		pendingUpdate.FromVersion = p.FromVersion;
		pendingUpdate.ToVersion = p.ToVersion;
	}

	public void RemovePending(string key)
	{
		Pending.RemoveAll((PendingUpdate x) => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
	}
}
