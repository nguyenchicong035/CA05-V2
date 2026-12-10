using System;

namespace SysInfoWpf.Services.Office;

public sealed class OfficeDownloadMeter
{
	public const double ImplausibleFactor = 2.5;

	private long _base;

	private long _last;

	private double _lastAt;

	private double? _bps;

	private bool _started;

	private long _srcBase = -1L;

	private long _srcDone;

	private double? _srcBps;

	private bool _done;

	public bool Finished => _done;

	public long Bytes
	{
		get
		{
			if (_srcBase < 0)
			{
				if (_started)
				{
					return Math.Max(0L, _last - _base);
				}
				return 0L;
			}
			return Math.Max(0L, _srcDone - _srcBase);
		}
	}

	public void Start(long counter, double atSeconds)
	{
		_base = (_last = Math.Max(0L, counter));
		_lastAt = atSeconds;
		_bps = null;
		_started = true;
		_done = false;
		_srcBase = -1L;
		_srcDone = 0L;
		_srcBps = null;
	}

	public void Sample(long counter, double atSeconds)
	{
		if (_done || !_started)
		{
			return;
		}
		counter = Math.Max(0L, counter);
		if (counter < _last)
		{
			_base -= _last - counter;
			_last = counter;
			_lastAt = atSeconds;
			return;
		}
		double? num = OfficeDeployLogic.Speed(_last, counter, atSeconds - _lastAt);
		if (num.HasValue)
		{
			_bps = ((!_bps.HasValue) ? num : (_bps * 0.6 + num * 0.4));
			_last = counter;
			_lastAt = atSeconds;
		}
	}

	public void Report(long bytesDone, double? bytesPerSecond)
	{
		if (!_done && bytesDone >= 0)
		{
			if (_srcBase < 0)
			{
				_srcBase = bytesDone;
			}
			_srcDone = Math.Max(_srcDone, bytesDone);
			_srcBps = ((bytesPerSecond.HasValue && bytesPerSecond.GetValueOrDefault() > 0.0) ? bytesPerSecond : ((double?)null));
		}
	}

	public void Finish()
	{
		_done = true;
	}

	public (long? Bytes, double? Bps) Shown(long estimateBytes)
	{
		long bytes = Bytes;
		if (estimateBytes > 0 && (double)bytes > (double)estimateBytes * 2.5)
		{
			return (Bytes: null, Bps: null);
		}
		double? item;
		if (_done)
		{
			item = null;
		}
		else
		{
			item = ((_srcBase >= 0) ? _srcBps : _bps);
		}
		if (item.HasValue && item.GetValueOrDefault() <= 0.0)
		{
			item = null;
		}
		return (Bytes: (bytes > 0) ? new long?(bytes) : ((long?)null), Bps: item);
	}
}
