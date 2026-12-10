using System;

namespace SysInfoWpf.Services;

public sealed class PollCadence
{
	public const int BaseMs = 30000;

	public const int MaxMs = 300000;

	public const int LpRepollMs = 2000;

	public const int FocusMinGapMs = 15000;

	public static readonly TimeSpan BusyNoLongPoll = TimeSpan.FromMinutes(10L);

	private int _delay = 30000;

	private int _quick;

	private int _same;

	private long _noLpUntil;

	private readonly Random _rng;

	public static bool FocusPollAllowed(long nowMs, long lastPollMs)
	{
		return nowMs - lastPollMs >= 15000;
	}

	public PollCadence(int seed = 0)
	{
		_rng = ((seed == 0) ? new Random() : new Random(seed));
	}

	public bool AllowLongPoll(long nowMs)
	{
		return nowMs >= _noLpUntil;
	}

	public int Next(PollOutcome o, bool longPoll, long tookMs, int retryAfterSec, long nowMs, bool jitter = true)
	{
		switch (o)
		{
		case PollOutcome.Busy:
			_noLpUntil = nowMs + (long)BusyNoLongPoll.TotalMilliseconds;
			_quick = 0;
			_same = 0;
			_delay = Math.Clamp(Math.Max(retryAfterSec * 1000, _delay * 2), 30000, 300000);
			return Jit(_delay, jitter);
		case PollOutcome.Failed:
			_quick = 0;
			_delay = Math.Min(300000, Math.Max(15000, _delay * 2));
			return Jit(_delay, jitter);
		default:
			if (longPoll)
			{
				_same = 0;
				_delay = 30000;
				_quick = ((tookMs < 2000) ? (_quick + 1) : 0);
				if (_quick < 3)
				{
					return 2000;
				}
				return Jit(30000, jitter);
			}
			_quick = 0;
			if (o == PollOutcome.Changed)
			{
				_same = 0;
				_delay = 30000;
			}
			else if (++_same >= 2)
			{
				_delay = Math.Min(300000, _delay * 2);
			}
			return Jit(_delay, jitter);
		}
	}

	private int Jit(int ms, bool on)
	{
		if (!on)
		{
			return ms;
		}
		return (int)((double)ms * (0.9 + 0.2 * _rng.NextDouble()));
	}
}
