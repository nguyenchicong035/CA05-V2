using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class NetSpeedHistory
{
	private long _rx = -1L;

	private long _tx = -1L;

	private DateTime _at;

	private readonly List<(double down, double up)> _hist = new List<(double, double)>();

	public IReadOnlyList<(double down, double up)> History => _hist;

	public (double down, double up)? Sample(long rx, long tx, DateTime now)
	{
		double totalSeconds = (now - _at).TotalSeconds;
		if (_rx >= 0 && totalSeconds < 0.5 && totalSeconds >= 0.0)
		{
			return null;
		}
		(double, double)? result = null;
		if (_rx >= 0 && totalSeconds > 0.0 && totalSeconds <= 15.0 && rx >= _rx && tx >= _tx)
		{
			result = ((double)(rx - _rx) / totalSeconds, (double)(tx - _tx) / totalSeconds);
			_hist.Add(result.Value);
			if (_hist.Count > 60)
			{
				_hist.RemoveAt(0);
			}
		}
		_rx = rx;
		_tx = tx;
		_at = now;
		return result;
	}
}
