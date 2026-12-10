using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;

namespace SysInfoWpf.Services.Prefs;

public sealed class UserPrefs : IDisposable
{
	private static readonly Lazy<UserPrefs> _current = new Lazy<UserPrefs>(() => Open(PrefsFile.DefaultPath, LegacySources.Default(), watch: true));

	private readonly object _gate = new object();

	private readonly Func<long> _clock;

	private readonly Timer _saveTimer;

	private PrefsDoc _doc;

	private bool _pending;

	private bool _headerDirty;

	private bool _disposed;

	private FileSystemWatcher _watcher;

	private Timer _reloadTimer;

	public static UserPrefs Current => _current.Value;

	public string FilePath { get; }

	public bool Rehomed { get; private set; }

	public int SaveDelayMs { get; set; } = 500;

	public event Action<string> Changed;

	public static long DefaultClock()
	{
		return ApiSigner.UnixNow() * 1000 + DateTime.UtcNow.Millisecond;
	}

	private UserPrefs(string path, Func<long> clock)
	{
		FilePath = path;
		_clock = clock ?? new Func<long>(DefaultClock);
		_saveTimer = new Timer((object? _) =>
		{
			SaveSafe();
		}, null, -1, -1);
	}

	public static UserPrefs Open(string path, LegacySources legacy = null, bool watch = false, Func<long> clock = null, string machine = null)
	{
		UserPrefs userPrefs = new UserPrefs(path, clock);
		userPrefs._doc = ReadRetry(path) ?? new PrefsDoc();
		if (machine == null)
		{
			machine = AppPaths.MachineTag;
		}
		bool flag = userPrefs._doc.Device != machine;
		if (flag)
		{
			bool flag2 = userPrefs._doc.Device.Length > 0;
			if (flag2)
			{
				PrefsMerge.Rehome(userPrefs._doc);
			}
			userPrefs._doc.Device = machine;
			if (flag2)
			{
				try
				{
					PrefsFile.Write(path, userPrefs._doc);
					userPrefs.Rehomed = true;
				}
				catch (Exception ex)
				{
					Diag.Silent("Prefs.rehome", ex);
				}
			}
		}
		if (PrefsMigrations.Migrate(userPrefs._doc, legacy, userPrefs._clock()) | flag)
		{
			userPrefs._pending = true;
			userPrefs.SaveSafe();
		}
		if (watch)
		{
			userPrefs.StartWatch();
		}
		return userPrefs;
	}

	private static PrefsDoc ReadRetry(string path)
	{
		int num = 0;
		while (true)
		{
			try
			{
				return PrefsFile.Read(path);
			}
			catch (IOException ex) when (num < 3)
			{
				Diag.Silent("Prefs.open", ex);
				Thread.Sleep(50);
			}
			catch (Exception ex2)
			{
				Diag.Silent("Prefs.open", ex2);
				return null;
			}
			num++;
		}
	}

	public bool Has(string key)
	{
		lock (_gate)
		{
			PrefItem value;
			return _doc.Items.TryGetValue(key ?? "", out value) && value.V != null;
		}
	}

	public T Get<T>(string key, T fallback = default(T))
	{
		PrefDef prefDef = PrefCatalog.Find(key);
		if (prefDef == null)
		{
			return fallback;
		}
		JsonNode jsonNode;
		lock (_gate)
		{
			jsonNode = ((!_doc.Items.TryGetValue(key, out var value)) ? null : value.V?.DeepClone());
		}
		if (jsonNode == null)
		{
			jsonNode = prefDef.DefaultNode();
		}
		if (jsonNode == null)
		{
			return fallback;
		}
		try
		{
			return jsonNode.Deserialize<T>();
		}
		catch (Exception ex)
		{
			Diag.Silent("Prefs.get " + key, ex);
			return fallback;
		}
	}

	public bool Set<T>(string key, T value)
	{
		PrefDef prefDef = PrefCatalog.Find(key);
		if (prefDef == null)
		{
			return false;
		}
		JsonNode jsonNode;
		try
		{
			jsonNode = ((value == null) ? null : JsonNode.Parse(JsonSerializer.Serialize(value)));
		}
		catch (Exception ex)
		{
			Diag.Silent("Prefs.set " + key, ex);
			return false;
		}
		if (!prefDef.Accepts(jsonNode))
		{
			return false;
		}
		lock (_gate)
		{
			_doc.Items.TryGetValue(key, out var value2);
			if ((value2 != null) ? JsonNode.DeepEquals(value2.V, jsonNode) : (jsonNode == null))
			{
				return true;
			}
			_doc.Items[key] = new PrefItem
			{
				V = jsonNode,
				T = Math.Max(_clock(), (value2?.T ?? 0) + 1),
				Rev = (value2?.Rev ?? 0),
				Dirty = (prefDef.Scope == PrefScope.Sync)
			};
			ScheduleSave();
		}
		Fire(key);
		return true;
	}

	public bool Reset(string key)
	{
		return Set<object>(key, null);
	}

	public List<string> Mutate(Func<PrefsDoc, IEnumerable<string>> apply)
	{
		List<string> list;
		lock (_gate)
		{
			list = (apply(_doc) ?? Enumerable.Empty<string>()).Distinct(StringComparer.Ordinal).ToList();
			_headerDirty = true;
			_pending = true;
		}
		SaveSafe();
		foreach (string item in list)
		{
			Fire(item);
		}
		return list;
	}

	public PrefsDoc Snapshot()
	{
		lock (_gate)
		{
			return _doc.Clone();
		}
	}

	private void ScheduleSave()
	{
		_pending = true;
		if (!_disposed)
		{
			_saveTimer.Change(SaveDelayMs, -1);
		}
	}

	public void Flush()
	{
		SaveSafe();
	}

	private void SaveSafe()
	{
		List<string> list = null;
		lock (_gate)
		{
			if (!_pending)
			{
				return;
			}
			try
			{
				PrefsDoc disk = PrefsFile.Read(FilePath);
				list = PrefsMerge.MergeDisk(_doc, disk, !_headerDirty);
				PrefsFile.Write(FilePath, _doc);
				_pending = false;
				_headerDirty = false;
			}
			catch (Exception ex)
			{
				Diag.Silent("Prefs.save", ex);
				if (!_disposed)
				{
					_saveTimer.Change(Math.Max(SaveDelayMs, 1000), -1);
				}
			}
		}
		if (list == null)
		{
			return;
		}
		foreach (string item in list)
		{
			Fire(item);
		}
	}

	public void ReloadFromDisk()
	{
		List<string> list;
		lock (_gate)
		{
			PrefsDoc disk;
			try
			{
				disk = PrefsFile.Read(FilePath);
			}
			catch (Exception ex)
			{
				Diag.Silent("Prefs.reload", ex);
				return;
			}
			list = PrefsMerge.MergeDisk(_doc, disk, !_headerDirty);
		}
		foreach (string item in list)
		{
			Fire(item);
		}
	}

	private void StartWatch()
	{
		try
		{
			string directoryName = Path.GetDirectoryName(FilePath);
			Directory.CreateDirectory(directoryName);
			_reloadTimer = new Timer((object? _) =>
			{
				ReloadFromDisk();
			}, null, -1, -1);
			_watcher = new FileSystemWatcher(directoryName, Path.GetFileName(FilePath))
			{
				NotifyFilter = (NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite)
			};
			FileSystemEventHandler value = (object _, FileSystemEventArgs __) =>
			{
				if (!_disposed)
				{
					_reloadTimer.Change(200, -1);
				}
			};
			_watcher.Changed += value;
			_watcher.Created += value;
			_watcher.Renamed += (object _, RenamedEventArgs __) =>
			{
				if (!_disposed)
				{
					_reloadTimer.Change(200, -1);
				}
			};
			_watcher.EnableRaisingEvents = true;
		}
		catch (Exception ex)
		{
			Diag.Silent("Prefs.watch", ex);
		}
	}

	private void Fire(string key)
	{
		try
		{
			Changed?.Invoke(key);
		}
		catch (Exception ex)
		{
			Diag.Silent("Prefs.changed " + key, ex);
		}
	}

	public void Dispose()
	{
		Flush();
		_disposed = true;
		_watcher?.Dispose();
		_reloadTimer?.Dispose();
		_saveTimer.Dispose();
	}
}
