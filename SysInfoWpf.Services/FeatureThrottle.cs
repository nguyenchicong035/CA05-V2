using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class FeatureThrottle
{
	private readonly Dictionary<string, long> _last = new Dictionary<string, long>(StringComparer.Ordinal);

	private readonly long _windowMs;

	public FeatureThrottle(long windowMs)
	{
		_windowMs = windowMs;
	}

	public bool ShouldSend(string name, long nowMs)
	{
		lock (_last)
		{
			if (_last.TryGetValue(name, out var value) && nowMs - value < _windowMs)
			{
				return false;
			}
			if (_last.Count >= 256)
			{
				List<string> list = new List<string>();
				foreach (KeyValuePair<string, long> item in _last)
				{
					if (nowMs - item.Value >= _windowMs)
					{
						list.Add(item.Key);
					}
				}
				foreach (string item2 in list)
				{
					_last.Remove(item2);
				}
			}
			_last[name] = nowMs;
			return true;
		}
	}
}
