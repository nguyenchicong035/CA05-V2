using System;

namespace SysInfoWpf.Services.Phien5;

internal sealed class HubInstalledWatch
{
	public static readonly TimeSpan MinGap = TimeSpan.FromSeconds(4L);

	public static readonly TimeSpan TickEvery = TimeSpan.FromSeconds(15L);

	private string _baseline = "";

	private DateTime _lastProbe = DateTime.MinValue;

	public string Baseline => _baseline;

	public static bool ShouldProbe(DateTime nowUtc, DateTime lastProbeUtc, TimeSpan minGap, bool busy, bool loading, bool visible, bool force)
	{
		if ((busy | loading) || !visible)
		{
			return false;
		}
		if (force || lastProbeUtc == DateTime.MinValue)
		{
			return true;
		}
		TimeSpan timeSpan = nowUtc - lastProbeUtc;
		if (!(timeSpan < TimeSpan.Zero))
		{
			return timeSpan >= minGap;
		}
		return true;
	}

	public bool TryBeginProbe(DateTime nowUtc, bool busy, bool loading, bool visible, bool force = false)
	{
		if (!ShouldProbe(nowUtc, _lastProbe, MinGap, busy, loading, visible, force))
		{
			return false;
		}
		_lastProbe = nowUtc;
		return true;
	}

	public static bool Changed(string baseline, string current)
	{
		if (!string.IsNullOrEmpty(baseline) && !string.IsNullOrEmpty(current))
		{
			return !string.Equals(baseline, current, StringComparison.Ordinal);
		}
		return false;
	}

	public bool Observe(string current)
	{
		if (string.IsNullOrEmpty(current))
		{
			return false;
		}
		if (_baseline.Length == 0)
		{
			_baseline = current;
			return false;
		}
		if (!Changed(_baseline, current))
		{
			return false;
		}
		_baseline = current;
		return true;
	}

	public void Accept(string current)
	{
		if (!string.IsNullOrEmpty(current))
		{
			_baseline = current;
		}
	}
}
