using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace SysInfoWpf.Services;

public sealed class NetMonitorStore
{
	public sealed class BlockEntry
	{
		public string Time { get; set; } = "";

		public string Note { get; set; } = "";

		public string Until { get; set; } = "";
	}

	public Dictionary<string, string> IpNotes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> RangeNotes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> DescCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public HashSet<string> Known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public HashSet<string> Trusted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public List<NetHistoryEntry> History = new List<NetHistoryEntry>();

	public Dictionary<string, BlockEntry> Blocked = new Dictionary<string, BlockEntry>(StringComparer.OrdinalIgnoreCase);

	public bool FirstRun;

	public bool BlockListExists;

	private readonly string _dir;

	public NetMonitorStore(string dir = null)
	{
		_dir = dir ?? Path.Combine(AppPaths.Local, "NetMonitor");
	}

	private string F(string name)
	{
		return Path.Combine(_dir, name);
	}

	public static NetMonitorStore Load(string dir = null)
	{
		NetMonitorStore netMonitorStore = new NetMonitorStore(dir);
		netMonitorStore.IpNotes = netMonitorStore.ReadMap("notes.json");
		netMonitorStore.RangeNotes = netMonitorStore.ReadMap("range_notes.json");
		netMonitorStore.DescCache = netMonitorStore.ReadMap("desc_cache.json");
		netMonitorStore.FirstRun = !File.Exists(netMonitorStore.F("known_procs.json"));
		netMonitorStore.Known = new HashSet<string>(netMonitorStore.Read<List<string>>("known_procs.json") ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
		netMonitorStore.Trusted = new HashSet<string>(netMonitorStore.Read<List<string>>("trusted.json") ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
		netMonitorStore.History = NetHistory.Prune(netMonitorStore.Read<List<NetHistoryEntry>>("history.json"), DateTime.Now);
		netMonitorStore.BlockListExists = File.Exists(netMonitorStore.F("blocked_list.json"));
		Dictionary<string, BlockEntry> dictionary = netMonitorStore.Read<Dictionary<string, BlockEntry>>("blocked_list.json");
		if (dictionary != null)
		{
			foreach (KeyValuePair<string, BlockEntry> item in dictionary)
			{
				string text = NetMonitorLogic.ParseTarget(item.Key)?.Key;
				if (text != null)
				{
					netMonitorStore.Blocked[text] = item.Value ?? new BlockEntry();
				}
			}
		}
		return netMonitorStore;
	}

	private Dictionary<string, string> ReadMap(string name)
	{
		return new Dictionary<string, string>(Read<Dictionary<string, string>>(name) ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
	}

	private T Read<T>(string name) where T : class
	{
		try
		{
			string path = F(name);
			return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) : null;
		}
		catch (Exception ex)
		{
			Diag.Log("NetMonitor", "Warn", "Đọc " + name + " lỗi: " + Diag.Reason(ex), ex);
			return null;
		}
	}

	private void Write(string name, object obj)
	{
		try
		{
			Directory.CreateDirectory(_dir);
			string text = F(name);
			string text2 = text + ".tmp";
			File.WriteAllText(text2, JsonSerializer.Serialize(obj, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
			File.Move(text2, text, overwrite: true);
		}
		catch (Exception ex)
		{
			Diag.Log("NetMonitor", "Warn", "Ghi " + name + " lỗi: " + Diag.Reason(ex), ex);
		}
	}

	public void SaveNotes()
	{
		Write("notes.json", IpNotes);
		Write("range_notes.json", RangeNotes);
	}

	public void SaveHistory(IEnumerable<NetRecord> records)
	{
		Write("history.json", NetHistory.ToSave(records, DateTime.Now));
	}

	public void SaveDesc()
	{
		Write("desc_cache.json", DescCache);
	}

	public void SaveTrusted()
	{
		Write("trusted.json", new List<string>(Trusted));
	}

	public void SaveKnown()
	{
		Write("known_procs.json", new List<string>(Known));
	}

	public void SaveBlocked()
	{
		Write("blocked_list.json", Blocked);
		BlockListExists = true;
	}

	public void AddBlocked(string key, string note)
	{
		if (!Blocked.ContainsKey(key))
		{
			Blocked[key] = new BlockEntry
			{
				Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
				Note = (note ?? "")
			};
		}
		SaveBlocked();
	}

	public void RemoveBlocked(string key)
	{
		if (Blocked.Remove(key))
		{
			SaveBlocked();
		}
	}
}
