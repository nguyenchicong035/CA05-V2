using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace SysInfoWpf.Services.Phien5;

internal sealed class HubStartTiming
{
	private sealed class Span : IDisposable
	{
		private readonly HubStartTiming _t;

		private readonly string _step;

		private readonly long _start;

		private bool _done;

		public Span(HubStartTiming t, string step, long start)
		{
			_t = t;
			_step = step;
			_start = start;
		}

		public void Dispose()
		{
			if (!_done)
			{
				_done = true;
				long num = _t._nowMs();
				_t.Add(_step, num - _t._t0, num - _start);
			}
		}
	}

	private readonly Func<long> _nowMs;

	private readonly long _t0;

	private readonly List<(string Step, long At, long Took)> _marks = new List<(string, long, long)>();

	private readonly object _gate = new object();

	public const int MaxMarks = 64;

	private static readonly Stopwatch Clock = Stopwatch.StartNew();

	public long Elapsed => _nowMs() - _t0;

	public IReadOnlyList<(string Step, long At, long Took)> Marks
	{
		get
		{
			lock (_gate)
			{
				return _marks.ToList();
			}
		}
	}

	public HubStartTiming()
		: this(StopwatchMs)
	{
	}

	public HubStartTiming(Func<long> nowMs)
	{
		_nowMs = nowMs ?? new Func<long>(StopwatchMs);
		_t0 = _nowMs();
	}

	private static long StopwatchMs()
	{
		return Clock.ElapsedMilliseconds;
	}

	public void Mark(string step)
	{
		Add(step, Elapsed, -1L);
	}

	public IDisposable Step(string step)
	{
		return new Span(this, step, _nowMs());
	}

	private void Add(string step, long at, long took)
	{
		lock (_gate)
		{
			if (_marks.Count < 64)
			{
				_marks.Add((step ?? "", at, took));
			}
		}
	}

	public long FirstAt(string step)
	{
		lock (_gate)
		{
			return (from m in _marks
				where m.Step == step
				select m.At).DefaultIfEmpty(-1L).First();
		}
	}

	public string Summary()
	{
		lock (_gate)
		{
			return string.Join("; ", _marks.Select(((string Step, long At, long Took) m) => (m.Took >= 0) ? $"{m.Step}={m.Took}@{m.At}" : $"{m.Step}@{m.At}"));
		}
	}
}
