using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.BrowserExt;

public sealed class ExtWebCache
{
	public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10L);

	public const int MaxEntries = 64;

	private readonly Func<DateTime> _now;

	private readonly Dictionary<string, (DateTime At, List<ExtWebItem> Items)> _map = new Dictionary<string, (DateTime, List<ExtWebItem>)>(StringComparer.Ordinal);

	public int Count
	{
		get
		{
			lock (_map)
			{
				return _map.Count;
			}
		}
	}

	public ExtWebCache(Func<DateTime> now = null)
	{
		_now = now ?? ((Func<DateTime>)(() => DateTime.UtcNow));
	}

	private static string Key(string q, bool english)
	{
		return (english ? "en|" : "vi|") + (q ?? "").ToLowerInvariant();
	}

	public bool TryGet(string q, bool english, out List<ExtWebItem> items)
	{
		items = null;
		lock (_map)
		{
			if (!_map.TryGetValue(Key(q, english), out (DateTime, List<ExtWebItem>) value))
			{
				return false;
			}
			if (_now() - value.Item1 > Ttl)
			{
				_map.Remove(Key(q, english));
				return false;
			}
			items = value.Item2;
			return true;
		}
	}

	public void Put(string q, bool english, List<ExtWebItem> items)
	{
		lock (_map)
		{
			DateTime now = _now();
			foreach (string item in (from p in _map
				where now - p.Value.At > Ttl
				select p.Key).ToList())
			{
				_map.Remove(item);
			}
			while (_map.Count >= 64)
			{
				_map.Remove(_map.OrderBy((KeyValuePair<string, (DateTime At, List<ExtWebItem> Items)> p) => p.Value.At).First().Key);
			}
			_map[Key(q, english)] = (now, items ?? new List<ExtWebItem>());
		}
	}
}
