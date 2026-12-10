using System;
using System.Collections.Generic;
using SysInfoWpf.Services;

namespace SysInfoWpf;

public sealed class PdhGpuMemoryCounter : IDisposable
{
	private const string DedicatedPath = "\\GPU Adapter Memory(*)\\Dedicated Usage";

	private const string SharedPath = "\\GPU Adapter Memory(*)\\Shared Usage";

	private readonly object _sync = new object();

	private nint _query = IntPtr.Zero;

	private nint _dedicatedCounter = IntPtr.Zero;

	private nint _sharedCounter = IntPtr.Zero;

	private bool _initialized;

	private bool _disposed;

	private Dictionary<long, GpuMemoryUsage> _last = new Dictionary<long, GpuMemoryUsage>();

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
				if (PdhNative.PdhAddEnglishCounterW(_query, "\\GPU Adapter Memory(*)\\Dedicated Usage", IntPtr.Zero, out _dedicatedCounter) != 0)
				{
					_dedicatedCounter = IntPtr.Zero;
				}
				if (PdhNative.PdhAddEnglishCounterW(_query, "\\GPU Adapter Memory(*)\\Shared Usage", IntPtr.Zero, out _sharedCounter) != 0)
				{
					_sharedCounter = IntPtr.Zero;
				}
				if (_dedicatedCounter == IntPtr.Zero && _sharedCounter == IntPtr.Zero)
				{
					PdhNative.PdhCloseQuery(_query);
					_query = IntPtr.Zero;
					return false;
				}
				PdhNative.PdhCollectQueryData(_query);
				_initialized = true;
				return true;
			}
			catch (DllNotFoundException)
			{
				return false;
			}
			catch (EntryPointNotFoundException)
			{
				return false;
			}
			catch
			{
				return false;
			}
		}
	}

	public IReadOnlyDictionary<long, GpuMemoryUsage> Sample()
	{
		lock (_sync)
		{
			if (!_initialized || _disposed)
			{
				return _last;
			}
			try
			{
				uint num = PdhNative.PdhCollectQueryData(_query);
				if (num != 0 && num != 2147485653u)
				{
					return _last;
				}
				Dictionary<long, GpuMemoryUsage> dictionary = new Dictionary<long, GpuMemoryUsage>();
				bool flag = false;
				if (_dedicatedCounter != IntPtr.Zero)
				{
					flag |= Accumulate(_dedicatedCounter, dictionary, dedicated: true);
				}
				if (_sharedCounter != IntPtr.Zero)
				{
					flag |= Accumulate(_sharedCounter, dictionary, dedicated: false);
				}
				if (flag)
				{
					_last = dictionary;
				}
				return _last;
			}
			catch
			{
				return _last;
			}
		}
	}

	public void Apply(IEnumerable<GpuInfo> gpus)
	{
		if (gpus == null)
		{
			return;
		}
		IReadOnlyDictionary<long, GpuMemoryUsage> readOnlyDictionary = Sample();
		foreach (GpuInfo gpu in gpus)
		{
			if (gpu != null && readOnlyDictionary.TryGetValue(gpu.AdapterLuid, out var value))
			{
				gpu.DedicatedMemoryUsedBytes = value.DedicatedUsedBytes;
				gpu.DedicatedMemoryUsedBytesSource = DataSource.DriverReport;
				gpu.SharedMemoryUsedBytes = value.SharedUsedBytes;
				gpu.SharedMemoryUsedBytesSource = DataSource.DriverReport;
			}
		}
	}

	private static bool Accumulate(nint counter, Dictionary<long, GpuMemoryUsage> map, bool dedicated)
	{
		List<PdhItem> list = PdhNative.ReadCounterArray(counter, 1024u, out var _);
		if (list == null)
		{
			return false;
		}
		bool result = false;
		foreach (PdhItem item in list)
		{
			if (item.Status == 0 && item.Large >= 0 && PdhLuid.TryParse(item.Name, out var luid))
			{
				if (!map.TryGetValue(luid, out var value))
				{
					value = new GpuMemoryUsage
					{
						AdapterLuid = luid
					};
				}
				if (dedicated)
				{
					value.DedicatedUsedBytes += (ulong)item.Large;
				}
				else
				{
					value.SharedUsedBytes += (ulong)item.Large;
				}
				map[luid] = value;
				result = true;
			}
		}
		return result;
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
					Diag.Silent("PdhGpuMemoryCounter.Catch", ex);
				}
				_query = IntPtr.Zero;
			}
			_dedicatedCounter = IntPtr.Zero;
			_sharedCounter = IntPtr.Zero;
		}
	}
}
