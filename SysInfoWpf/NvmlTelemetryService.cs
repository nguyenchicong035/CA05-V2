using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using SysInfoWpf.Services;

namespace SysInfoWpf;

public sealed class NvmlTelemetryService : IDisposable
{
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlInitV2Delegate();

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlShutdownDelegate();

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlDeviceGetHandleByPciBusIdV2Delegate([MarshalAs(UnmanagedType.LPStr)] string pciBusId, out nint device);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlDeviceGetTemperatureDelegate(nint device, int sensorType, out uint temp);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlDeviceGetClockInfoDelegate(nint device, int clockType, out uint clockMhz);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlDeviceGetPowerUsageDelegate(nint device, out uint milliwatts);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlDeviceGetThrottleReasonsDelegate(nint device, out ulong reasons);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlDeviceGetEnforcedPowerLimitDelegate(nint device, out uint milliwatts);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlGetUIntDelegate(nint device, out uint value);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlGetMaxClockDelegate(nint device, int clockType, out uint clockMhz);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlGetCcDelegate(nint device, out int major, out int minor);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlGetPowerConstraintsDelegate(nint device, out uint minMw, out uint maxMw);

	private struct NvmlMemory
	{
		public ulong Total;

		public ulong Free;

		public ulong Used;
	}

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlGetMemoryInfoDelegate(nint device, out NvmlMemory memory);

	private struct NvmlFieldValue
	{
		public uint FieldId;

		public uint ScopeId;

		public long Timestamp;

		public long LatencyUsec;

		public int ValueType;

		public int NvmlReturn;

		public ulong Value;
	}

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlGetFieldValuesDelegate(nint device, int valuesCount, [In][Out] NvmlFieldValue[] values);

	private struct NvmlUtil
	{
		public uint Gpu;

		public uint Memory;
	}

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlGetUtilDelegate(nint device, out NvmlUtil util);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlGetStringDelegate(nint device, [Out] byte[] buffer, uint length);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlSystemGetStringDelegate([Out] byte[] buffer, uint length);

	public enum FanReadResult
	{
		Unavailable,
		Asleep,
		NoFan,
		Ok
	}

	private sealed class RecentEntry
	{
		public NvmlTelemetryData Data;

		public long Tick;

		public double? LimitW;
	}

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlGetCountDelegate(out uint count);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int NvmlGetHandleByIndexDelegate(uint index, out nint device);

	private const int NVML_SUCCESS = 0;

	private const int NVML_ERROR_UNINITIALIZED = 1;

	private const int NVML_ERROR_INVALID_ARGUMENT = 2;

	private const int NVML_ERROR_NOT_SUPPORTED = 3;

	private const int NVML_ERROR_NO_PERMISSION = 4;

	private const int NVML_ERROR_ALREADY_INITIALIZED = 5;

	private const int NVML_ERROR_NOT_FOUND = 6;

	private const int NVML_ERROR_INSUFFICIENT_SIZE = 7;

	private const int NVML_ERROR_INSUFFICIENT_POWER = 8;

	private const int NVML_ERROR_DRIVER_NOT_LOADED = 9;

	private const int NVML_ERROR_TIMEOUT = 10;

	private const int NVML_ERROR_IRQ_ISSUE = 11;

	private const int NVML_ERROR_LIBRARY_NOT_FOUND = 12;

	private const int NVML_ERROR_FUNCTION_NOT_FOUND = 13;

	private const int NVML_ERROR_CORRUPTED_INFOROM = 14;

	private const int NVML_ERROR_GPU_IS_LOST = 15;

	private const int NVML_ERROR_RESET_REQUIRED = 16;

	private const int NVML_ERROR_OPERATING_SYSTEM = 17;

	private const int NVML_ERROR_UNKNOWN = 999;

	private const int NVML_TEMPERATURE_GPU = 0;

	private const int NVML_CLOCK_GRAPHICS = 0;

	private const int NVML_CLOCK_MEM = 2;

	private const uint LOAD_WITH_ALTERED_SEARCH_PATH = 8u;

	private const uint NVML_FI_DEV_POWER_AVERAGE = 185u;

	private const uint NVML_FI_DEV_POWER_INSTANT = 186u;

	private readonly object _sync = new object();

	private readonly Dictionary<string, nint> _handleCache = new Dictionary<string, nint>(StringComparer.OrdinalIgnoreCase);

	private nint _hModule = IntPtr.Zero;

	private bool _nvmlInitialized;

	private bool _disposed;

	private static volatile NvmlTelemetryService s_active;

	private static volatile bool s_fanUnsupported;

	private const int FanAwakeWindowMs = 2500;

	private nint _lastReadHandle = IntPtr.Zero;

	private long _lastReadTick = -4611686018427387904L;

	private string _lastReadName;

	private NvmlGetUIntDelegate _getFanSpeed;

	private bool _fanFnLooked;

	private NvmlInitV2Delegate _nvmlInit;

	private NvmlShutdownDelegate _nvmlShutdown;

	private NvmlDeviceGetHandleByPciBusIdV2Delegate _getHandleByPciBusId;

	private NvmlDeviceGetTemperatureDelegate _getTemperature;

	private NvmlDeviceGetClockInfoDelegate _getClockInfo;

	private NvmlDeviceGetPowerUsageDelegate _getPowerUsage;

	private NvmlDeviceGetThrottleReasonsDelegate _getThrottle;

	private NvmlDeviceGetEnforcedPowerLimitDelegate _getEnforcedPowerLimit;

	private static readonly Regex PciFullRegex = new Regex("^(?:(?<dom>[0-9A-Fa-f]{1,8}):)?(?<bus>[0-9A-Fa-f]{1,2}):(?<dev>[0-9A-Fa-f]{1,2})\\.(?<fn>[0-7])$", RegexOptions.Compiled);

	private static readonly Regex PciLocationRegex = new Regex("bus\\s*(?<bus>\\d+)\\D+device\\s*(?<dev>\\d+)\\D+function\\s*(?<fn>\\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex PciTripleRegex = new Regex("^(?<bus>\\d+)\\s*:\\s*(?<dev>\\d+)\\s*:\\s*(?<fn>\\d+)$", RegexOptions.Compiled);

	private static readonly object s_recentLock = new object();

	private static readonly Dictionary<string, RecentEntry> s_recent = new Dictionary<string, RecentEntry>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<nint, string> _nameByHandle = new Dictionary<nint, string>();

	public const int RecentWindowMs = 3000;

	private NvmlGetUtilDelegate _getUtil;

	private bool _utilFnLooked;

	private NvmlGetMemoryInfoDelegate _getMemInfoLive;

	private bool _memFnLooked;

	private NvmlGetFieldValuesDelegate _getFieldValues;

	private bool _fieldFnLooked;

	private bool _fieldUnsupported;

	private NvmlGetPowerConstraintsDelegate _getConstraints;

	private bool _constraintFnLooked;

	private readonly Dictionary<nint, double?> _maxLimitByHandle = new Dictionary<nint, double?>();

	private const int NVML_CLOCK_SM = 1;

	public bool IsAvailable
	{
		get
		{
			lock (_sync)
			{
				return !_disposed && _hModule != IntPtr.Zero && _nvmlInitialized;
			}
		}
	}

	public string LoadedPath { get; private set; }

	public string InitializeError { get; private set; }

	public static bool SessionActive => s_active != null;

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "LoadLibraryExW", SetLastError = true)]
	private static extern nint LoadLibraryEx(string lpFileName, nint hFile, uint dwFlags);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "LoadLibraryW", SetLastError = true)]
	private static extern nint LoadLibrary(string lpFileName);

	[DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
	private static extern nint GetProcAddress(nint hModule, string lpProcName);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool FreeLibrary(nint hModule);

	public bool Initialize()
	{
		lock (_sync)
		{
			try
			{
				if (_disposed)
				{
					InitializeError = "Service đã được Dispose.";
					return false;
				}
				if (_hModule != IntPtr.Zero && _nvmlInitialized)
				{
					return true;
				}
				ReleaseNative();
				nint num = IntPtr.Zero;
				string loadedPath = null;
				foreach (string item in EnumerateCandidatePaths())
				{
					try
					{
						if (!File.Exists(item))
						{
							continue;
						}
						if (!UpdateSignature.IsSignedBy(item, "O=NVIDIA Corporation"))
						{
							Diag.Log("NVML", "Warn", "Bỏ qua " + item + ": không có chữ ký NVIDIA hợp lệ.");
							continue;
						}
						num = LoadLibraryEx(item, IntPtr.Zero, 8u);
						if (num == IntPtr.Zero)
						{
							num = LoadLibrary(item);
						}
						if (num == IntPtr.Zero)
						{
							continue;
						}
						loadedPath = item;
						break;
					}
					catch
					{
						num = IntPtr.Zero;
					}
				}
				if (num == IntPtr.Zero)
				{
					InitializeError = "Không tìm thấy hoặc không nạp được nvml.dll (máy có thể không có card NVIDIA).";
					return false;
				}
				_hModule = num;
				LoadedPath = loadedPath;
				_nvmlInit = GetExport<NvmlInitV2Delegate>("nvmlInit_v2");
				_nvmlShutdown = GetExport<NvmlShutdownDelegate>("nvmlShutdown");
				_getHandleByPciBusId = GetExport<NvmlDeviceGetHandleByPciBusIdV2Delegate>("nvmlDeviceGetHandleByPciBusId_v2");
				_getTemperature = GetExport<NvmlDeviceGetTemperatureDelegate>("nvmlDeviceGetTemperature");
				_getClockInfo = GetExport<NvmlDeviceGetClockInfoDelegate>("nvmlDeviceGetClockInfo");
				_getPowerUsage = GetExport<NvmlDeviceGetPowerUsageDelegate>("nvmlDeviceGetPowerUsage");
				_getThrottle = GetExport<NvmlDeviceGetThrottleReasonsDelegate>("nvmlDeviceGetCurrentClocksEventReasons") ?? GetExport<NvmlDeviceGetThrottleReasonsDelegate>("nvmlDeviceGetCurrentClocksThrottleReasons");
				_getEnforcedPowerLimit = GetExport<NvmlDeviceGetEnforcedPowerLimitDelegate>("nvmlDeviceGetEnforcedPowerLimit");
				if (_nvmlInit == null || _getHandleByPciBusId == null)
				{
					InitializeError = "nvml.dll thiếu hàm bắt buộc (nvmlInit_v2 / nvmlDeviceGetHandleByPciBusId_v2).";
					ReleaseNative();
					return false;
				}
				int num2 = SafeInvokeInit();
				if (num2 != 0 && num2 != 5)
				{
					InitializeError = "nvmlInit_v2 thất bại: " + NvmlErrorToString(num2) + " (" + num2.ToString(CultureInfo.InvariantCulture) + ").";
					ReleaseNative();
					return false;
				}
				_nvmlInitialized = true;
				InitializeError = null;
				s_active = this;
				return true;
			}
			catch (Exception ex)
			{
				InitializeError = "Lỗi không mong đợi khi khởi tạo NVML: " + ex.Message;
				try
				{
					ReleaseNative();
				}
				catch (Exception ex2)
				{
					Diag.Silent("NvmlTelemetryService.Catch", ex2);
				}
				return false;
			}
		}
	}

	public NvmlTelemetryData Read(string pciBusId)
	{
		NvmlTelemetryData nvmlTelemetryData = new NvmlTelemetryData();
		try
		{
			lock (_sync)
			{
				if (_disposed)
				{
					nvmlTelemetryData.Error = "Service đã được Dispose.";
					return nvmlTelemetryData;
				}
				if (!_nvmlInitialized || _hModule == IntPtr.Zero)
				{
					nvmlTelemetryData.Error = InitializeError ?? "NVML chưa được khởi tạo.";
					return nvmlTelemetryData;
				}
				string text = NormalizePciBusId(pciBusId);
				if (string.IsNullOrEmpty(text))
				{
					nvmlTelemetryData.Error = "pciBusId rỗng hoặc không hợp lệ.";
					return nvmlTelemetryData;
				}
				if (!TryGetHandle(text, out var handle, out var returnCode))
				{
					nvmlTelemetryData.Error = "Không lấy được handle GPU cho '" + text + "': " + NvmlErrorToString(returnCode) + " (" + returnCode.ToString(CultureInfo.InvariantCulture) + ").";
					return nvmlTelemetryData;
				}
				_lastReadHandle = handle;
				_lastReadTick = Environment.TickCount64;
				ReadTemperature(handle, nvmlTelemetryData);
				ReadGraphicsClock(handle, nvmlTelemetryData);
				ReadMemoryClock(handle, nvmlTelemetryData);
				ReadPowerUsage(handle, nvmlTelemetryData);
				ReadPowerLimit(handle, nvmlTelemetryData);
				ReadPowerFields(handle, nvmlTelemetryData);
				ReadPowerMaxLimit(handle, nvmlTelemetryData);
				try
				{
					if (_getThrottle != null && _getThrottle(handle, out var reasons) == 0)
					{
						nvmlTelemetryData.ThrottleReasons = reasons;
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("NvmlTelemetryService.Catch", ex);
				}
				ReadMemoryUsage(handle, nvmlTelemetryData);
				ReadUtilization(handle, nvmlTelemetryData);
				RememberRecent(handle, nvmlTelemetryData);
				foreach (KeyValuePair<string, int> errorCode in nvmlTelemetryData.ErrorCodes)
				{
					if (errorCode.Value == 15 || errorCode.Value == 1 || errorCode.Value == 16)
					{
						_handleCache.Remove(text);
						_lastReadHandle = IntPtr.Zero;
						break;
					}
				}
			}
		}
		catch (Exception ex2)
		{
			nvmlTelemetryData.Error = "Lỗi không mong đợi khi đọc NVML: " + ex2.Message;
		}
		return nvmlTelemetryData;
	}

	public static FanReadResult TryReadActiveFan(out double percent, out string name)
	{
		percent = double.NaN;
		name = null;
		if (s_fanUnsupported)
		{
			return FanReadResult.NoFan;
		}
		NvmlTelemetryService nvmlTelemetryService = s_active;
		if (nvmlTelemetryService == null)
		{
			return FanReadResult.Unavailable;
		}
		try
		{
			return nvmlTelemetryService.ReadFanCore(out percent, out name);
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.Fan", ex);
			return FanReadResult.Asleep;
		}
	}

	private FanReadResult ReadFanCore(out double percent, out string name)
	{
		percent = double.NaN;
		name = null;
		lock (_sync)
		{
			if (_disposed || !_nvmlInitialized || _hModule == IntPtr.Zero)
			{
				return FanReadResult.Unavailable;
			}
			if (_lastReadHandle == IntPtr.Zero || Environment.TickCount64 - _lastReadTick > 2500)
			{
				return FanReadResult.Asleep;
			}
			if (!_fanFnLooked)
			{
				_fanFnLooked = true;
				_getFanSpeed = GetExport<NvmlGetUIntDelegate>("nvmlDeviceGetFanSpeed");
			}
			if (_getFanSpeed == null)
			{
				s_fanUnsupported = true;
				return FanReadResult.NoFan;
			}
			uint value;
			switch (_getFanSpeed(_lastReadHandle, out value))
			{
			case 3:
			case 13:
				s_fanUnsupported = true;
				return FanReadResult.NoFan;
			default:
				return FanReadResult.Asleep;
			case 0:
				if (_lastReadName == null)
				{
					_lastReadName = ReadDeviceString("nvmlDeviceGetName", _lastReadHandle) ?? "NVIDIA GPU";
				}
				percent = Math.Min(100u, value);
				name = _lastReadName;
				return FanReadResult.Ok;
			}
		}
	}

	private void RememberRecent(nint handle, NvmlTelemetryData data)
	{
		try
		{
			if (!data.HasAnyData)
			{
				return;
			}
			if (!_nameByHandle.TryGetValue(handle, out var value))
			{
				value = ReadDeviceString("nvmlDeviceGetName", handle) ?? "";
				_nameByHandle[handle] = value;
			}
			if (value.Length == 0)
			{
				return;
			}
			lock (s_recentLock)
			{
				if (!s_recent.TryGetValue(value, out var value2))
				{
					value2 = (s_recent[value] = new RecentEntry());
				}
				value2.Data = data;
				value2.Tick = Environment.TickCount64;
				if (data.PowerLimitWatts.HasValue && data.PowerLimitWatts.Value > 1.0)
				{
					value2.LimitW = data.PowerLimitWatts.Value;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.RememberRecent", ex);
		}
	}

	private static RecentEntry FindRecent(string hardwareName)
	{
		if (s_recent.Count == 0)
		{
			return null;
		}
		if (!string.IsNullOrWhiteSpace(hardwareName))
		{
			if (s_recent.TryGetValue(hardwareName.Trim(), out var value))
			{
				return value;
			}
			foreach (KeyValuePair<string, RecentEntry> item in s_recent)
			{
				if (item.Key.IndexOf(hardwareName.Trim(), StringComparison.OrdinalIgnoreCase) >= 0 || hardwareName.IndexOf(item.Key, StringComparison.OrdinalIgnoreCase) >= 0)
				{
					return item.Value;
				}
			}
		}
		if (s_recent.Count == 1)
		{
			using Dictionary<string, RecentEntry>.Enumerator enumerator = s_recent.GetEnumerator();
			if (enumerator.MoveNext())
			{
				return enumerator.Current.Value;
			}
		}
		return null;
	}

	public static bool TryGetRecent(string hardwareName, out NvmlTelemetryData data)
	{
		data = null;
		try
		{
			lock (s_recentLock)
			{
				RecentEntry recentEntry = FindRecent(hardwareName);
				if (recentEntry == null || recentEntry.Data == null || Environment.TickCount64 - recentEntry.Tick > 3000)
				{
					return false;
				}
				data = recentEntry.Data;
				return true;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.TryGetRecent", ex);
			return false;
		}
	}

	public static double? KnownPowerLimitWatts(string hardwareName)
	{
		try
		{
			lock (s_recentLock)
			{
				return FindRecent(hardwareName)?.LimitW;
			}
		}
		catch
		{
			return null;
		}
	}

	private void ReadUtilization(nint handle, NvmlTelemetryData data)
	{
		try
		{
			if (!_utilFnLooked)
			{
				_utilFnLooked = true;
				_getUtil = GetExport<NvmlGetUtilDelegate>("nvmlDeviceGetUtilizationRates");
			}
			if (_getUtil != null && _getUtil(handle, out var util) == 0 && util.Gpu <= 100)
			{
				data.GpuUtilPercent = util.Gpu;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.Util", ex);
		}
	}

	private void ReadMemoryUsage(nint handle, NvmlTelemetryData data)
	{
		try
		{
			if (!_memFnLooked)
			{
				_memFnLooked = true;
				_getMemInfoLive = GetExport<NvmlGetMemoryInfoDelegate>("nvmlDeviceGetMemoryInfo");
			}
			if (_getMemInfoLive != null && _getMemInfoLive(handle, out var memory) == 0 && memory.Total != 0 && memory.Used <= memory.Total)
			{
				data.MemoryUsedBytes = memory.Used;
				data.MemoryTotalBytes = memory.Total;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.Memory", ex);
		}
	}

	private void ReadTemperature(nint handle, NvmlTelemetryData data)
	{
		try
		{
			NvmlDeviceGetTemperatureDelegate getTemperature = _getTemperature;
			if (getTemperature == null)
			{
				data.ErrorCodes["TemperatureC"] = 13;
				return;
			}
			int num = getTemperature(handle, 0, out var temp);
			if (num == 0)
			{
				data.TemperatureC = temp;
			}
			else
			{
				data.ErrorCodes["TemperatureC"] = num;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.Catch", ex);
			data.ErrorCodes["TemperatureC"] = 999;
		}
	}

	private void ReadGraphicsClock(nint handle, NvmlTelemetryData data)
	{
		try
		{
			NvmlDeviceGetClockInfoDelegate getClockInfo = _getClockInfo;
			if (getClockInfo == null)
			{
				data.ErrorCodes["GraphicsClockMhz"] = 13;
				return;
			}
			int num = getClockInfo(handle, 0, out var clockMhz);
			if (num == 0)
			{
				data.GraphicsClockMhz = clockMhz;
			}
			else
			{
				data.ErrorCodes["GraphicsClockMhz"] = num;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.Catch", ex);
			data.ErrorCodes["GraphicsClockMhz"] = 999;
		}
	}

	private void ReadMemoryClock(nint handle, NvmlTelemetryData data)
	{
		try
		{
			NvmlDeviceGetClockInfoDelegate getClockInfo = _getClockInfo;
			if (getClockInfo == null)
			{
				data.ErrorCodes["MemoryClockMhz"] = 13;
				return;
			}
			int num = getClockInfo(handle, 2, out var clockMhz);
			if (num == 0)
			{
				data.MemoryClockMhz = clockMhz;
			}
			else
			{
				data.ErrorCodes["MemoryClockMhz"] = num;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.Catch", ex);
			data.ErrorCodes["MemoryClockMhz"] = 999;
		}
	}

	private void ReadPowerUsage(nint handle, NvmlTelemetryData data)
	{
		try
		{
			NvmlDeviceGetPowerUsageDelegate getPowerUsage = _getPowerUsage;
			if (getPowerUsage == null)
			{
				data.ErrorCodes["CurrentPowerWatts"] = 13;
				return;
			}
			int num = getPowerUsage(handle, out var milliwatts);
			if (num == 0)
			{
				data.CurrentPowerWatts = (double)milliwatts / 1000.0;
			}
			else
			{
				data.ErrorCodes["CurrentPowerWatts"] = num;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.Catch", ex);
			data.ErrorCodes["CurrentPowerWatts"] = 999;
		}
	}

	private void ReadPowerFields(nint handle, NvmlTelemetryData data)
	{
		try
		{
			if (_fieldUnsupported)
			{
				return;
			}
			if (!_fieldFnLooked)
			{
				_fieldFnLooked = true;
				_getFieldValues = GetExport<NvmlGetFieldValuesDelegate>("nvmlDeviceGetFieldValues");
			}
			if (_getFieldValues == null)
			{
				return;
			}
			NvmlFieldValue[] array = new NvmlFieldValue[2];
			array[0].FieldId = 186u;
			array[1].FieldId = 185u;
			switch (_getFieldValues(handle, 2, array))
			{
			case 3:
			case 13:
				_fieldUnsupported = true;
				break;
			case 0:
			{
				double? powerInstantWatts = FieldMilliwattsToWatts(array[0].NvmlReturn, array[0].ValueType, array[0].Value);
				double? powerAverageWatts = FieldMilliwattsToWatts(array[1].NvmlReturn, array[1].ValueType, array[1].Value);
				if (powerInstantWatts.HasValue)
				{
					data.PowerInstantWatts = powerInstantWatts;
				}
				else
				{
					data.ErrorCodes["PowerInstantWatts"] = array[0].NvmlReturn;
				}
				if (powerAverageWatts.HasValue)
				{
					data.PowerAverageWatts = powerAverageWatts;
				}
				else
				{
					data.ErrorCodes["PowerAverageWatts"] = array[1].NvmlReturn;
				}
				break;
			}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.PowerFields", ex);
		}
	}

	private static double? FieldMilliwattsToWatts(int nvmlReturn, int valueType, ulong raw)
	{
		return GpuNvmlFormat.FieldMilliwattsToWatts(nvmlReturn, valueType, raw);
	}

	private void ReadPowerMaxLimit(nint handle, NvmlTelemetryData data)
	{
		try
		{
			if (!_maxLimitByHandle.TryGetValue(handle, out var value))
			{
				if (!_constraintFnLooked)
				{
					_constraintFnLooked = true;
					_getConstraints = GetExport<NvmlGetPowerConstraintsDelegate>("nvmlDeviceGetPowerManagementLimitConstraints");
				}
				value = null;
				if (_getConstraints != null && _getConstraints(handle, out var _, out var maxMw) == 0 && maxMw != 0)
				{
					value = (double)maxMw / 1000.0;
				}
				_maxLimitByHandle[handle] = value;
			}
			data.PowerMaxLimitWatts = value;
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.PowerMaxLimit", ex);
		}
	}

	private void ReadPowerLimit(nint handle, NvmlTelemetryData data)
	{
		try
		{
			NvmlDeviceGetEnforcedPowerLimitDelegate getEnforcedPowerLimit = _getEnforcedPowerLimit;
			if (getEnforcedPowerLimit == null)
			{
				data.ErrorCodes["PowerLimitWatts"] = 13;
				return;
			}
			int num = getEnforcedPowerLimit(handle, out var milliwatts);
			if (num == 0)
			{
				data.PowerLimitWatts = (double)milliwatts / 1000.0;
			}
			else
			{
				data.ErrorCodes["PowerLimitWatts"] = num;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.Catch", ex);
			data.ErrorCodes["PowerLimitWatts"] = 999;
		}
	}

	private bool TryGetOnlyDeviceHandle(out nint handle)
	{
		handle = IntPtr.Zero;
		try
		{
			uint count = 0u;
			NvmlGetCountDelegate export = GetExport<NvmlGetCountDelegate>("nvmlDeviceGetCount_v2");
			NvmlGetHandleByIndexDelegate export2 = GetExport<NvmlGetHandleByIndexDelegate>("nvmlDeviceGetHandleByIndex_v2");
			if (export == null || export2 == null || export(out count) != 0 || count != 1)
			{
				return false;
			}
			if (export2(0u, out var device) != 0 || device == IntPtr.Zero)
			{
				return false;
			}
			handle = device;
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.Catch", ex);
			return false;
		}
	}

	private uint? ReadUInt(string export, nint handle)
	{
		try
		{
			NvmlGetUIntDelegate export2 = GetExport<NvmlGetUIntDelegate>(export);
			if (export2 == null)
			{
				return null;
			}
			uint value;
			return (export2(handle, out value) == 0) ? new uint?(value) : ((uint?)null);
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.Catch", ex);
			return null;
		}
	}

	private uint? ReadMaxClock(nint handle, int clockType)
	{
		try
		{
			NvmlGetMaxClockDelegate export = GetExport<NvmlGetMaxClockDelegate>("nvmlDeviceGetMaxClockInfo");
			if (export == null)
			{
				return null;
			}
			uint clockMhz;
			return (export(handle, clockType, out clockMhz) == 0 && clockMhz != 0) ? new uint?(clockMhz) : ((uint?)null);
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.Catch", ex);
			return null;
		}
	}

	private static string BytesToString(byte[] buf)
	{
		int num = Array.IndexOf(buf, (byte)0);
		if (num < 0)
		{
			num = buf.Length;
		}
		string text = Encoding.ASCII.GetString(buf, 0, num).Trim();
		if (text.Length != 0)
		{
			return text;
		}
		return null;
	}

	private string ReadDeviceString(string export, nint handle)
	{
		try
		{
			NvmlGetStringDelegate export2 = GetExport<NvmlGetStringDelegate>(export);
			if (export2 == null)
			{
				return null;
			}
			byte[] array = new byte[96];
			return (export2(handle, array, (uint)array.Length) == 0) ? BytesToString(array) : null;
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.Catch", ex);
			return null;
		}
	}

	public NvmlStaticData ReadStatic(string pciBusId)
	{
		NvmlStaticData nvmlStaticData = new NvmlStaticData();
		try
		{
			lock (_sync)
			{
				if (_disposed)
				{
					nvmlStaticData.Error = "Service đã được Dispose.";
					return nvmlStaticData;
				}
				if (!_nvmlInitialized || _hModule == IntPtr.Zero)
				{
					nvmlStaticData.Error = InitializeError ?? "NVML chưa được khởi tạo.";
					return nvmlStaticData;
				}
				string text = NormalizePciBusId(pciBusId);
				if (string.IsNullOrEmpty(text))
				{
					nvmlStaticData.Error = "pciBusId rỗng hoặc không hợp lệ.";
					return nvmlStaticData;
				}
				if (!TryGetHandle(text, out var handle, out var returnCode) && !TryGetOnlyDeviceHandle(out handle))
				{
					nvmlStaticData.Error = "Không lấy được handle GPU cho '" + text + "': " + NvmlErrorToString(returnCode);
					return nvmlStaticData;
				}
				nvmlStaticData.Name = ReadDeviceString("nvmlDeviceGetName", handle);
				nvmlStaticData.Vbios = ReadDeviceString("nvmlDeviceGetVbiosVersion", handle);
				try
				{
					NvmlSystemGetStringDelegate export = GetExport<NvmlSystemGetStringDelegate>("nvmlSystemGetDriverVersion");
					if (export != null)
					{
						byte[] array = new byte[96];
						if (export(array, (uint)array.Length) == 0)
						{
							nvmlStaticData.DriverVersion = BytesToString(array);
						}
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("NvmlTelemetryService.Catch", ex);
				}
				nvmlStaticData.CudaCores = ReadUInt("nvmlDeviceGetNumGpuCores", handle);
				nvmlStaticData.ArchCode = ReadUInt("nvmlDeviceGetArchitecture", handle);
				nvmlStaticData.BusWidthBits = ReadUInt("nvmlDeviceGetMemoryBusWidth", handle);
				try
				{
					NvmlGetCcDelegate export2 = GetExport<NvmlGetCcDelegate>("nvmlDeviceGetCudaComputeCapability");
					if (export2 != null && export2(handle, out var major, out var minor) == 0 && major > 0)
					{
						nvmlStaticData.CcMajor = major;
						nvmlStaticData.CcMinor = minor;
					}
				}
				catch (Exception ex2)
				{
					Diag.Silent("NvmlTelemetryService.Catch", ex2);
				}
				nvmlStaticData.MaxGraphicsMhz = ReadMaxClock(handle, 0);
				if (!nvmlStaticData.MaxGraphicsMhz.HasValue)
				{
					nvmlStaticData.MaxGraphicsMhz = ReadMaxClock(handle, 1);
				}
				nvmlStaticData.MaxMemoryMhz = ReadMaxClock(handle, 2);
				try
				{
					NvmlGetMemoryInfoDelegate export3 = GetExport<NvmlGetMemoryInfoDelegate>("nvmlDeviceGetMemoryInfo");
					if (export3 != null && export3(handle, out var memory) == 0 && memory.Total != 0)
					{
						nvmlStaticData.MemoryTotalBytes = memory.Total;
					}
				}
				catch (Exception ex3)
				{
					Diag.Silent("NvmlTelemetryService.Catch", ex3);
				}
				nvmlStaticData.PcieMaxGen = ReadUInt("nvmlDeviceGetMaxPcieLinkGeneration", handle);
				nvmlStaticData.PcieMaxWidth = ReadUInt("nvmlDeviceGetMaxPcieLinkWidth", handle);
				nvmlStaticData.PcieCurGen = ReadUInt("nvmlDeviceGetCurrPcieLinkGeneration", handle);
				nvmlStaticData.PcieCurWidth = ReadUInt("nvmlDeviceGetCurrPcieLinkWidth", handle);
				uint? num = ReadUInt("nvmlDeviceGetPowerManagementDefaultLimit", handle);
				if (num.HasValue && num.Value != 0)
				{
					nvmlStaticData.PowerDefaultWatts = (double)num.Value / 1000.0;
				}
				try
				{
					NvmlGetPowerConstraintsDelegate export4 = GetExport<NvmlGetPowerConstraintsDelegate>("nvmlDeviceGetPowerManagementLimitConstraints");
					if (export4 != null && export4(handle, out var minMw, out var maxMw) == 0)
					{
						if (minMw != 0)
						{
							nvmlStaticData.PowerMinWatts = (double)minMw / 1000.0;
						}
						if (maxMw != 0)
						{
							nvmlStaticData.PowerMaxWatts = (double)maxMw / 1000.0;
						}
					}
				}
				catch (Exception ex4)
				{
					Diag.Silent("NvmlTelemetryService.Catch", ex4);
				}
			}
		}
		catch (Exception ex5)
		{
			nvmlStaticData.Error = "Lỗi không mong đợi khi đọc thông số tĩnh NVML: " + ex5.Message;
		}
		return nvmlStaticData;
	}

	private bool TryGetHandle(string normalizedPciBusId, out nint handle, out int returnCode)
	{
		handle = IntPtr.Zero;
		returnCode = 999;
		try
		{
			if (_handleCache.TryGetValue(normalizedPciBusId, out handle) && handle != IntPtr.Zero)
			{
				returnCode = 0;
				return true;
			}
			NvmlDeviceGetHandleByPciBusIdV2Delegate getHandleByPciBusId = _getHandleByPciBusId;
			if (getHandleByPciBusId == null)
			{
				returnCode = 13;
				return false;
			}
			if ((returnCode = getHandleByPciBusId(normalizedPciBusId, out var device)) == 0 && device != IntPtr.Zero)
			{
				_handleCache[normalizedPciBusId] = device;
				handle = device;
				return true;
			}
			handle = IntPtr.Zero;
			return false;
		}
		catch
		{
			handle = IntPtr.Zero;
			returnCode = 999;
			return false;
		}
	}

	private static IEnumerable<string> EnumerateCandidatePaths()
	{
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		try
		{
			AddPath(list, seen, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation\\NVSMI\\nvml.dll");
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.Catch", ex);
		}
		try
		{
			AddPath(list, seen, Environment.GetFolderPath(Environment.SpecialFolder.System), "nvml.dll");
		}
		catch (Exception ex2)
		{
			Diag.Silent("NvmlTelemetryService.Catch", ex2);
		}
		return list;
	}

	private static void AddPath(List<string> list, HashSet<string> seen, string baseDir, string relative)
	{
		try
		{
			if (!string.IsNullOrWhiteSpace(baseDir))
			{
				string item = Path.Combine(baseDir, relative);
				if (seen.Add(item))
				{
					list.Add(item);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.Catch", ex);
		}
	}

	private T GetExport<T>(string name) where T : class
	{
		try
		{
			if (_hModule == IntPtr.Zero)
			{
				return null;
			}
			nint procAddress = GetProcAddress(_hModule, name);
			if (procAddress == IntPtr.Zero)
			{
				return null;
			}
			return Marshal.GetDelegateForFunctionPointer(procAddress, typeof(T)) as T;
		}
		catch
		{
			return null;
		}
	}

	private int SafeInvokeInit()
	{
		try
		{
			return _nvmlInit();
		}
		catch
		{
			return 999;
		}
	}

	public static string NormalizePciBusId(string raw)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(raw))
			{
				return null;
			}
			string text = raw.Trim();
			Match match = PciFullRegex.Match(text);
			if (match.Success)
			{
				uint result = 0u;
				if (match.Groups["dom"].Success)
				{
					uint.TryParse(match.Groups["dom"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out result);
				}
				uint bus = uint.Parse(match.Groups["bus"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
				uint device = uint.Parse(match.Groups["dev"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
				uint function = uint.Parse(match.Groups["fn"].Value, CultureInfo.InvariantCulture);
				return FormatPci(result, bus, device, function);
			}
			match = PciLocationRegex.Match(text);
			if (!match.Success)
			{
				match = PciTripleRegex.Match(text);
			}
			if (match.Success && uint.TryParse(match.Groups["bus"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var result2) && uint.TryParse(match.Groups["dev"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var result3) && uint.TryParse(match.Groups["fn"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var result4))
			{
				return FormatPci(0u, result2, result3, result4);
			}
			return text;
		}
		catch
		{
			return null;
		}
	}

	private static string FormatPci(uint domain, uint bus, uint device, uint function)
	{
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		InlineArray4<object> buffer = default;
		buffer[0] = domain;
		buffer[1] = bus;
		buffer[2] = device;
		buffer[3] = function;
		return string.Format((IFormatProvider?)invariantCulture, "{0:X8}:{1:X2}:{2:X2}.{3}", (ReadOnlySpan<object?>)buffer);
	}

	public static string NvmlErrorToString(int code)
	{
		return code switch
		{
			0 => "SUCCESS", 
			1 => "UNINITIALIZED", 
			2 => "INVALID_ARGUMENT", 
			3 => "NOT_SUPPORTED", 
			4 => "NO_PERMISSION", 
			5 => "ALREADY_INITIALIZED", 
			6 => "NOT_FOUND", 
			7 => "INSUFFICIENT_SIZE", 
			8 => "INSUFFICIENT_POWER", 
			9 => "DRIVER_NOT_LOADED", 
			10 => "TIMEOUT", 
			11 => "IRQ_ISSUE", 
			12 => "LIBRARY_NOT_FOUND", 
			13 => "FUNCTION_NOT_FOUND", 
			14 => "CORRUPTED_INFOROM", 
			15 => "GPU_IS_LOST", 
			16 => "RESET_REQUIRED", 
			17 => "OPERATING_SYSTEM", 
			_ => "UNKNOWN", 
		};
	}

	private void ReleaseNative()
	{
		_handleCache.Clear();
		if (s_active == this)
		{
			s_active = null;
		}
		_lastReadHandle = IntPtr.Zero;
		_lastReadName = null;
		_getFanSpeed = null;
		_fanFnLooked = false;
		_getMemInfoLive = null;
		_memFnLooked = false;
		if (_nvmlInitialized)
		{
			try
			{
				if (_nvmlShutdown != null)
				{
					_nvmlShutdown();
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("NvmlTelemetryService.Catch", ex);
			}
			_nvmlInitialized = false;
		}
		_nvmlInit = null;
		_nvmlShutdown = null;
		_getHandleByPciBusId = null;
		_getTemperature = null;
		_getClockInfo = null;
		_getPowerUsage = null;
		_getThrottle = null;
		_getEnforcedPowerLimit = null;
		_getFieldValues = null;
		_fieldFnLooked = false;
		_fieldUnsupported = false;
		_getConstraints = null;
		_constraintFnLooked = false;
		_maxLimitByHandle.Clear();
		if (_hModule != IntPtr.Zero)
		{
			try
			{
				FreeLibrary(_hModule);
			}
			catch (Exception ex2)
			{
				Diag.Silent("NvmlTelemetryService.Catch", ex2);
			}
			_hModule = IntPtr.Zero;
		}
		LoadedPath = null;
	}

	public void Dispose()
	{
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	private void Dispose(bool disposing)
	{
		lock (_sync)
		{
			if (_disposed)
			{
				return;
			}
			_disposed = true;
			try
			{
				ReleaseNative();
			}
			catch (Exception ex)
			{
				Diag.Silent("NvmlTelemetryService.Catch", ex);
			}
		}
	}

	~NvmlTelemetryService()
	{
		try
		{
			Dispose(disposing: false);
		}
		catch (Exception ex)
		{
			Diag.Silent("NvmlTelemetryService.Catch", ex);
		}
	}
}
