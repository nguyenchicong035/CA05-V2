using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace SysInfoWpf.Services;

public sealed class GpuEngineUtil : IDisposable
{
	private readonly PerformanceCounterCategory _cat;

	private Dictionary<string, CounterSample> _prev;

	private bool _available = true;

	public const int WindowMs = 1000;

	private long _prevTick;

	private double _last = double.NaN;

	private long _lastLuid;

	private List<(string, double)> _lastSamples;

	public bool Available => _available;

	public GpuEngineUtil()
	{
		try
		{
			_available = PerformanceCounterCategory.Exists("GPU Engine");
			if (_available)
			{
				_cat = new PerformanceCounterCategory("GPU Engine");
			}
		}
		catch
		{
			_available = false;
		}
	}

	public double Read3D()
	{
		return Read3D(0L);
	}

	public double Read3D(long adapterLuid)
	{
		if (!_available)
		{
			return double.NaN;
		}
		try
		{
			long tickCount = Environment.TickCount64;
			if (_prev != null && tickCount - _prevTick < 1000)
			{
				if (adapterLuid == _lastLuid)
				{
					return _last;
				}
				if (_lastSamples == null)
				{
					return double.NaN;
				}
				bool flag = adapterLuid != 0L && GpuEngineMath.HasLuid(_prev.Keys, adapterLuid);
				double result;
				if (_lastSamples.Count != 0)
				{
					result = GpuEngineMath.TaskManagerUtil(_lastSamples, adapterLuid, flag);
				}
				else
				{
					result = (flag ? 0.0 : double.NaN);
				}
				return result;
			}
			InstanceDataCollection instanceDataCollection = _cat.ReadCategory()["Utilization Percentage"];
			if (instanceDataCollection == null)
			{
				return double.NaN;
			}
			Dictionary<string, CounterSample> dictionary = new Dictionary<string, CounterSample>(StringComparer.OrdinalIgnoreCase);
			List<(string, double)> list = new List<(string, double)>();
			bool flag2 = false;
			foreach (InstanceData value2 in instanceDataCollection.Values)
			{
				string instanceName = value2.InstanceName;
				dictionary[instanceName] = value2.Sample;
				if (_prev != null && _prev.TryGetValue(instanceName, out var value))
				{
					double item;
					try
					{
						item = CounterSample.Calculate(value, value2.Sample);
					}
					catch
					{
						continue;
					}
					list.Add((instanceName, item));
					flag2 = true;
				}
			}
			bool flag3 = adapterLuid != 0L && GpuEngineMath.HasLuid(dictionary.Keys, adapterLuid);
			_prev = dictionary;
			_prevTick = tickCount;
			_lastSamples = list;
			_lastLuid = adapterLuid;
			if (!flag2)
			{
				_lastSamples = null;
				return _last = (flag3 ? 0.0 : double.NaN);
			}
			_last = GpuEngineMath.TaskManagerUtil(list, adapterLuid, flag3);
			return _last;
		}
		catch
		{
			return double.NaN;
		}
	}

	public void Dispose()
	{
		_prev = null;
	}
}
