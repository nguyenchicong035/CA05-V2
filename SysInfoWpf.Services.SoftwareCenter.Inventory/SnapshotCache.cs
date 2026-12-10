using System;

namespace SysInfoWpf.Services.SoftwareCenter.Inventory;

public sealed class SnapshotCache<T> where T : class
{
	private readonly Func<T> _load;

	private readonly Func<DateTime> _now;

	private readonly Func<T, bool> _keep;

	private readonly object _state = new object();

	private readonly object _loadGate = new object();

	private T _snap;

	private DateTime _at;

	private long _gen;

	public TimeSpan Ttl { get; }

	public SnapshotCache(Func<T> load, TimeSpan ttl, Func<DateTime> now = null, Func<T, bool> keep = null)
	{
		_load = load ?? throw new ArgumentNullException("load");
		Ttl = ttl;
		_now = now ?? ((Func<DateTime>)(() => DateTime.UtcNow));
		_keep = keep;
	}

	public T Get()
	{
		lock (_state)
		{
			if (Fresh())
			{
				return _snap;
			}
		}
		lock (_loadGate)
		{
			long gen;
			lock (_state)
			{
				if (Fresh())
				{
					return _snap;
				}
				gen = _gen;
			}
			T val = _load();
			lock (_state)
			{
				if (gen == _gen && val != null && (_keep == null || _keep(val)))
				{
					_snap = val;
					_at = _now();
				}
			}
			return val;
		}
	}

	public void Invalidate()
	{
		lock (_state)
		{
			_snap = null;
			_gen++;
		}
	}

	private bool Fresh()
	{
		if (_snap == null)
		{
			return false;
		}
		TimeSpan timeSpan = _now() - _at;
		if (timeSpan >= TimeSpan.Zero)
		{
			return timeSpan < Ttl;
		}
		return false;
	}
}
