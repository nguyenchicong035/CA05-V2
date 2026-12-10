using System;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public sealed class InstallWatchdog
{
	public static readonly TimeSpan DefaultStall = TimeSpan.FromMinutes(4L);

	public static readonly TimeSpan LargeStall = TimeSpan.FromMinutes(10L);

	public static readonly TimeSpan DefaultGiveUp = TimeSpan.FromMinutes(20L);

	public const long LargeInstallerBytes = 1073741824L;

	private readonly object _lock = new object();

	private DateTime _lastProgress;

	private DateTime _snoozeUntil;

	private long _bytes = -1L;

	private long _child;

	public TimeSpan StallAfter { get; }

	public TimeSpan GiveUpAfter { get; }

	public InstallWatchdog(DateTime start, TimeSpan stallAfter, TimeSpan giveUpAfter)
	{
		StallAfter = stallAfter;
		GiveUpAfter = ((giveUpAfter < stallAfter) ? stallAfter : giveUpAfter);
		_lastProgress = start;
		_snoozeUntil = DateTime.MinValue;
	}

	public static TimeSpan StallFor(long installerBytes)
	{
		if (installerBytes < 1073741824)
		{
			return DefaultStall;
		}
		return LargeStall;
	}

	public WatchState Observe(DateTime now, long logBytes, long childSignature)
	{
		lock (_lock)
		{
			bool flag = (_bytes >= 0 && logBytes > _bytes) || (childSignature != 0L && childSignature != _child && _child != 0);
			if (_bytes < 0 && logBytes > 0)
			{
				flag = true;
			}
			if (logBytes > _bytes)
			{
				_bytes = logBytes;
			}
			if (childSignature != 0L)
			{
				_child = childSignature;
			}
			if (flag)
			{
				_lastProgress = now;
				_snoozeUntil = DateTime.MinValue;
			}
			TimeSpan timeSpan = now - _lastProgress;
			if (timeSpan >= GiveUpAfter)
			{
				return WatchState.GiveUp;
			}
			if (timeSpan >= StallAfter && now >= _snoozeUntil)
			{
				return WatchState.Stalled;
			}
			return WatchState.Active;
		}
	}

	public int IdleMinutes(DateTime now)
	{
		lock (_lock)
		{
			return (int)Math.Max(0.0, (now - _lastProgress).TotalMinutes);
		}
	}

	public void Snooze(DateTime now)
	{
		lock (_lock)
		{
			_snoozeUntil = now + StallAfter;
		}
	}

	public bool Snoozed(DateTime now)
	{
		lock (_lock)
		{
			return now < _snoozeUntil;
		}
	}
}
