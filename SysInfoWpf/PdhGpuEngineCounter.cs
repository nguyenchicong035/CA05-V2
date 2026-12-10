using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using SysInfoWpf.Services;

namespace SysInfoWpf;

public sealed class PdhGpuEngineCounter : IDisposable
{
	private sealed class EngineAccumulator
	{
		public long Luid;

		public string EngineType;

		public double Sum;
	}

	private const string EnginePath = "\\GPU Engine(*)\\Utilization Percentage";

	private const int MinSampleIntervalMs = 500;

	private static readonly Regex PhysRegex = new Regex("_phys_(?<n>\\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex EngRegex = new Regex("_eng_(?<n>\\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex EngTypeRegex = new Regex("_engtype_(?<t>.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private readonly object _sync = new object();

	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private nint _query = IntPtr.Zero;

	private nint _counter = IntPtr.Zero;

	private bool _initialized;

	private bool _disposed;

	private int _collectCount;

	private long _lastCollectMs = -1L;

	private Dictionary<long, GpuEngineLoad> _last = new Dictionary<long, GpuEngineLoad>();

	public bool IsAvailable
	{
		get
		{
			if (_initialized)
			{
				return !_disposed;
			}
			return false;
		}
	}

	public bool IsPrimed => _collectCount >= 2;

	public bool Initialize()
	{
		lock (_sync)
		{
			if (_disposed)
			{
				return false;
			}
			if (_initialized)
			{
				return true;
			}
			try
			{
				if (PdhNative.PdhOpenQueryW(null, IntPtr.Zero, out _query) != 0)
				{
					_query = IntPtr.Zero;
					return false;
				}
				if (PdhNative.PdhAddEnglishCounterW(_query, "\\GPU Engine(*)\\Utilization Percentage", IntPtr.Zero, out _counter) != 0)
				{
					_counter = IntPtr.Zero;
					PdhNative.PdhCloseQuery(_query);
					_query = IntPtr.Zero;
					return false;
				}
				PdhNative.PdhCollectQueryData(_query);
				_collectCount = 1;
				_lastCollectMs = _clock.ElapsedMilliseconds;
				_initialized = true;
				return true;
			}
			catch
			{
				return false;
			}
		}
	}

	public IReadOnlyDictionary<long, GpuEngineLoad> Sample()
	{
		lock (_sync)
		{
			if (!_initialized || _disposed)
			{
				return _last;
			}
			long elapsedMilliseconds = _clock.ElapsedMilliseconds;
			if (_lastCollectMs >= 0 && elapsedMilliseconds - _lastCollectMs < 500)
			{
				return _last;
			}
			try
			{
				uint num = PdhNative.PdhCollectQueryData(_query);
				_lastCollectMs = elapsedMilliseconds;
				_collectCount++;
				if (num != 0)
				{
					return _last;
				}
				if (_collectCount < 2)
				{
					return _last;
				}
				List<PdhItem> list = PdhNative.ReadCounterArray(_counter, 33280u, out var _);
				if (list == null)
				{
					return _last;
				}
				_last = Aggregate(list);
				return _last;
			}
			catch
			{
				return _last;
			}
		}
	}

	public bool TryGetLoad(long adapterLuid, out GpuEngineLoad load)
	{
		return Sample().TryGetValue(adapterLuid, out load);
	}

	public void Apply(IEnumerable<GpuInfo> gpus)
	{
		if (gpus == null)
		{
			return;
		}
		IReadOnlyDictionary<long, GpuEngineLoad> readOnlyDictionary = Sample();
		if (!IsPrimed)
		{
			return;
		}
		foreach (GpuInfo gpu in gpus)
		{
			if (gpu != null)
			{
				if (readOnlyDictionary.TryGetValue(gpu.AdapterLuid, out var value))
				{
					gpu.GpuLoadPercentage = Math.Round(value.TotalLoadPercent, 1);
				}
				else
				{
					gpu.GpuLoadPercentage = 0.0;
				}
				gpu.GpuLoadPercentageSource = DataSource.DriverReport;
			}
		}
	}

	private static Dictionary<long, GpuEngineLoad> Aggregate(List<PdhItem> items)
	{
		Dictionary<string, EngineAccumulator> dictionary = new Dictionary<string, EngineAccumulator>(StringComparer.OrdinalIgnoreCase);
		foreach (PdhItem item in items)
		{
			if (item.Status != 0)
			{
				continue;
			}
			double num = item.Double;
			if (!double.IsNaN(num) && !double.IsInfinity(num) && !(num < 0.0) && PdhLuid.TryParse(item.Name, out var luid))
			{
				int num2 = ParseInt(PhysRegex, item.Name, "n");
				int num3 = ParseInt(EngRegex, item.Name, "n");
				string text = ParseEngType(item.Name);
				string key = luid + "|" + num2 + "|" + num3 + "|" + text;
				if (!dictionary.TryGetValue(key, out var value))
				{
					value = (dictionary[key] = new EngineAccumulator
					{
						Luid = luid,
						EngineType = text
					});
				}
				value.Sum += num;
			}
		}
		Dictionary<long, GpuEngineLoad> dictionary2 = new Dictionary<long, GpuEngineLoad>();
		Dictionary<long, Dictionary<string, double>> dictionary3 = new Dictionary<long, Dictionary<string, double>>();
		foreach (EngineAccumulator value4 in dictionary.Values)
		{
			double num4 = ((value4.Sum > 100.0) ? 100.0 : value4.Sum);
			Dictionary<string, double> dictionary4;
			if (!dictionary2.TryGetValue(value4.Luid, out var value2))
			{
				dictionary4 = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
				dictionary3[value4.Luid] = dictionary4;
				value2 = new GpuEngineLoad
				{
					AdapterLuid = value4.Luid,
					TotalLoadPercent = 0.0,
					ActiveEngineCount = 0,
					LoadByEngineType = dictionary4
				};
				dictionary2[value4.Luid] = value2;
			}
			else
			{
				dictionary4 = dictionary3[value4.Luid];
			}
			if (!dictionary4.TryGetValue(value4.EngineType, out var value3) || num4 > value3)
			{
				dictionary4[value4.EngineType] = num4;
			}
			if (num4 > value2.TotalLoadPercent)
			{
				value2.TotalLoadPercent = num4;
			}
			if (num4 > 0.0)
			{
				value2.ActiveEngineCount++;
			}
		}
		return dictionary2;
	}

	private static int ParseInt(Regex regex, string text, string group)
	{
		Match match = regex.Match(text);
		if (match.Success && int.TryParse(match.Groups[group].Value, out var result))
		{
			return result;
		}
		return -1;
	}

	private static string ParseEngType(string text)
	{
		Match match = EngTypeRegex.Match(text);
		if (match.Success)
		{
			string text2 = match.Groups["t"].Value.Trim();
			if (text2.Length > 0)
			{
				return text2;
			}
		}
		return "Unknown";
	}

	public void Dispose()
	{
		lock (_sync)
		{
			if (_disposed)
			{
				return;
			}
			_disposed = true;
			_initialized = false;
			if (_query != IntPtr.Zero)
			{
				try
				{
					PdhNative.PdhCloseQuery(_query);
				}
				catch (Exception ex)
				{
					Diag.Silent("PdhGpuEngineCounter.Catch", ex);
				}
				_query = IntPtr.Zero;
			}
			_counter = IntPtr.Zero;
		}
	}
}
