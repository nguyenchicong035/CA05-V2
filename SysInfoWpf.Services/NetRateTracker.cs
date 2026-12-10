using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services;

public sealed class NetRateTracker
{
	public readonly struct Sample(string conn, string row, long inB, long outB, long segIn = -1L, long segOut = -1L)
	{
		public readonly string Conn = conn;

		public readonly string Row = row;

		public readonly long In = inB;

		public readonly long Out = outB;

		public readonly long SegIn = segIn;

		public readonly long SegOut = segOut;
	}

	public struct Totals
	{
		public long BytesIn;

		public long BytesOut;

		public long SegsIn;

		public long SegsOut;
	}

	private Dictionary<string, (long i, long o, long si, long so)> _last = new Dictionary<string, (long, long, long, long)>(StringComparer.Ordinal);

	private Dictionary<string, (double down, double up)> _rate = new Dictionary<string, (double, double)>(StringComparer.Ordinal);

	private readonly Dictionary<string, long> _used = new Dictionary<string, long>(StringComparer.Ordinal);

	private readonly Dictionary<string, Totals> _tot = new Dictionary<string, Totals>(StringComparer.Ordinal);

	private DateTime _at;

	public IReadOnlyCollection<string> Changed { get; private set; } = Array.Empty<string>();

	public void Update(IEnumerable<Sample> samples, DateTime now)
	{
		double totalSeconds = (now - _at).TotalSeconds;
		_at = now;
		bool flag = totalSeconds > 0.2 && totalSeconds <= 15.0;
		Dictionary<string, (long, long, long, long)> dictionary = new Dictionary<string, (long, long, long, long)>(StringComparer.Ordinal);
		Dictionary<string, (double, double)> dictionary2 = new Dictionary<string, (double, double)>(StringComparer.Ordinal);
		foreach (Sample sample in samples)
		{
			if (sample.In < 0 || sample.Out < 0)
			{
				continue;
			}
			dictionary[sample.Conn] = (sample.In, sample.Out, sample.SegIn, sample.SegOut);
			if (flag && _last.TryGetValue(sample.Conn, out (long, long, long, long) value) && sample.In >= value.Item1 && sample.Out >= value.Item2)
			{
				long num = sample.In - value.Item1;
				long num2 = sample.Out - value.Item2;
				dictionary2.TryGetValue(sample.Row, out var value2);
				dictionary2[sample.Row] = (value2.Item1 + (double)num / totalSeconds, value2.Item2 + (double)num2 / totalSeconds);
				_used[sample.Row] = (_used.TryGetValue(sample.Row, out var value3) ? value3 : 0) + num + num2;
				_tot.TryGetValue(sample.Row, out var value4);
				value4.BytesIn += num;
				value4.BytesOut += num2;
				if (value.Item3 >= 0 && sample.SegIn >= value.Item3)
				{
					value4.SegsIn += sample.SegIn - value.Item3;
				}
				if (value.Item4 >= 0 && sample.SegOut >= value.Item4)
				{
					value4.SegsOut += sample.SegOut - value.Item4;
				}
				_tot[sample.Row] = value4;
			}
		}
		Changed = (from kv in _rate.Concat(dictionary2)
			where kv.Value.Item1 + kv.Value.Item2 > 0.0
			select kv.Key).ToHashSet(StringComparer.Ordinal);
		_last = dictionary;
		_rate = dictionary2;
	}

	public (double down, double up) Rate(string row)
	{
		if (!_rate.TryGetValue(row, out (double, double) value))
		{
			return (down: 0.0, up: 0.0);
		}
		return value;
	}

	public long Used(string row)
	{
		if (!_used.TryGetValue(row, out var value))
		{
			return 0L;
		}
		return value;
	}

	public Totals Total(string row)
	{
		if (!_tot.TryGetValue(row, out var value))
		{
			return default;
		}
		return value;
	}
}
