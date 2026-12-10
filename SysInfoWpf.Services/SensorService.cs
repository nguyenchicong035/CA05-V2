using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DiskInfoToolkit;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;
using SysInfoWpf.Controls;

namespace SysInfoWpf.Services;

public sealed class SensorService : IDisposable, INotifyPropertyChanged
{
	private sealed class Acc
	{
		public double Min = double.MaxValue;

		public double Max = double.MinValue;

		public double Sum;

		public double Weight;

		public long N;

		public long LastMs;
	}

	private sealed class FastLease : IDisposable
	{
		private SensorService _owner;

		public FastLease(SensorService owner)
		{
			_owner = owner;
		}

		public void Dispose()
		{
			Interlocked.Exchange(ref _owner, null)?.ReleaseFast();
		}
	}

	private readonly object _l = new object();

	private readonly ManualResetEventSlim _stop = new ManualResetEventSlim(initialState: false);

	private readonly Dictionary<string, Acc> _acc = new Dictionary<string, Acc>();

	private readonly Dictionary<IHardware, int> _fail = new Dictionary<IHardware, int>();

	private readonly Dictionary<IHardware, long> _failAt = new Dictionary<IHardware, long>();

	private readonly Dictionary<IHardware, long> _lastUpd = new Dictionary<IHardware, long>();

	private Thread _th;

	private Computer _pc;

	private double _cpuLoad;

	private string _battery = "";

	private string _lhmState = "Đang khởi tạo...";

	private bool _lhmOk;

	private bool _throttle;

	private int _interval = 500;

	private volatile bool _resetReq;

	private string _throttleWhy = "";

	private SensorReading[] _latest = new SensorReading[0];

	private NvGpuFan _gpuFan;

	private AuxSensor[] _auxSensors = new AuxSensor[0];

	private List<AuxSensor> _auxBuild;

	private readonly TaskCompletionSource<bool> _initTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

	private volatile bool _reinitReq;

	private TaskCompletionSource<bool> _reloadTcs;

	private int _ticksSinceReload = -1;

	private StorageSmart[] _storage = new StorageSmart[0];

	private readonly ManualResetEventSlim _sampled = new ManualResetEventSlim(initialState: false);

	private bool _native;

	private List<SensorReading> _nativeTemps = new List<SensorReading>();

	private List<SensorReading> _nativeClock = new List<SensorReading>();

	private bool _perfClkGone;

	private int _baseMhz;

	private bool _nativeTickInit = true;

	public const string LabelLhm = "LibreHardwareMonitor hoạt động";

	public const string LabelNative = "Chế độ cảm biến gốc của Windows (chạy được ngoại tuyến)";

	private const string NativeHw = "Windows";

	private readonly object _leaseLock = new object();

	private int _fastLeases;

	private IDisposable _legacyLease;

	private bool _fCpu;

	private bool _fGpu;

	private bool _fNative;

	private bool _autoReloadTried;

	private double _lastDgpuC = double.NaN;

	private string _lastDgpuName = "";

	private string _lastDgpuFrom = "";

	private TaskCompletionSource<bool> _storageTcs;

	private readonly Dictionary<string, SpdModule> _spd = new Dictionary<string, SpdModule>(StringComparer.Ordinal);

	private volatile SpdModule[] _spdSnap = new SpdModule[0];

	private readonly HashSet<string> _gpuPowerWarned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private long _lastWmiFan = -100000L;

	private volatile List<SensorReading> _wmiFans = new List<SensorReading>();

	private Task _wmiFanTask;

	private volatile int _wmiFanRounds;

	private volatile bool _dcmGone;

	private bool _w32FanGone;

	private bool _fanNoted;

	private readonly NetAdapterAllowList _netFilter = new NetAdapterAllowList();

	private volatile string _lhmBatteryName;

	private static readonly Lazy<bool> _processElevated = new Lazy<bool>(() => ElevationService.IsElevated);

	public StorageSmart[] StorageSmartData
	{
		get
		{
			lock (_l)
			{
				return _storage;
			}
		}
	}

	public bool IsStarted => _th != null;

	public Task InitTask => _initTcs.Task;

	public bool IsNativeFallbackMode
	{
		get
		{
			lock (_l)
			{
				return _native;
			}
		}
	}

	public bool EngineReady
	{
		get
		{
			lock (_l)
			{
				return _lhmOk || _native;
			}
		}
	}

	public SensorReading[] Latest
	{
		get
		{
			lock (_l)
			{
				return _latest;
			}
		}
	}

	public AuxSensor[] AuxSensors
	{
		get
		{
			lock (_l)
			{
				return _auxSensors;
			}
		}
	}

	public double CpuLoad
	{
		get
		{
			lock (_l)
			{
				return _cpuLoad;
			}
		}
	}

	public string BatteryText
	{
		get
		{
			lock (_l)
			{
				return _battery;
			}
		}
	}

	public string LhmState
	{
		get
		{
			lock (_l)
			{
				return _lhmState;
			}
		}
	}

	public bool LhmOk
	{
		get
		{
			lock (_l)
			{
				return _lhmOk;
			}
		}
	}

	public bool Throttling
	{
		get
		{
			lock (_l)
			{
				return _throttle;
			}
		}
	}

	public string ThrottleReason
	{
		get
		{
			lock (_l)
			{
				return _throttleWhy;
			}
		}
	}

	public NvGpuFan GpuFanFallback
	{
		get
		{
			lock (_l)
			{
				return _gpuFan;
			}
		}
	}

	public bool HasLhmCpuTemperatureSensor => Latest.Any((SensorReading x) => x.Kind == SensorKind.Temperature && x.HardwareType == "Cpu" && x.Hardware != "Windows" && x.Value > 0.0 && x.Value < 150.0);

	public bool HasCpuTemperatureSensor
	{
		get
		{
			if (!HasLhmCpuTemperatureSensor)
			{
				return CpuThermal.HasDellCpuTemperature;
			}
			return true;
		}
	}

	public bool HasGpuTemperatureSensor
	{
		get
		{
			if (Latest.Any((SensorReading x) => x.Kind == SensorKind.Temperature && x.HardwareType != null && x.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase) && x.Value > 0.0 && x.Value < 150.0))
			{
				return true;
			}
			lock (_l)
			{
				return ValidTemp(_lastDgpuC);
			}
		}
	}

	public Func<GpuTempProbe[]> GpuProbeProvider { get; set; }

	public SpdModule[] SpdModules => _spdSnap;

	private static bool ProcessElevated => _processElevated.Value;

	public event PropertyChangedEventHandler PropertyChanged;

	public bool WaitForFirstSample(int timeoutMs)
	{
		if (_th != null)
		{
			return _sampled.Wait(timeoutMs);
		}
		return false;
	}

	public void ResetStats()
	{
		_resetReq = true;
	}

	public IDisposable AcquireFast()
	{
		lock (_leaseLock)
		{
			_fastLeases++;
			ApplyLeaseInterval();
		}
		return new FastLease(this);
	}

	private void ReleaseFast()
	{
		lock (_leaseLock)
		{
			if (_fastLeases > 0)
			{
				_fastLeases--;
			}
			ApplyLeaseInterval();
		}
	}

	private void ApplyLeaseInterval()
	{
		Volatile.Write(ref _interval, (_fastLeases > 0) ? 500 : 3000);
	}

	public void SetActive(bool active)
	{
		lock (_leaseLock)
		{
			if (active)
			{
				if (_legacyLease == null)
				{
					_legacyLease = AcquireFast();
				}
			}
			else
			{
				IDisposable legacyLease = _legacyLease;
				_legacyLease = null;
				legacyLease?.Dispose();
			}
		}
	}

	public void Start()
	{
		if (_th != null)
		{
			return;
		}
		_th = new Thread(Run)
		{
			IsBackground = true,
			Name = "SensorWorker",
			Priority = ThreadPriority.BelowNormal
		};
		_th.Start();
		try
		{
			SystemEvents.PowerModeChanged += (object s, PowerModeChangedEventArgs e) =>
			{
				if (e.Mode == PowerModes.Resume)
				{
					Diag.Log("Sensor", "Info", "Máy vừa thức dậy từ chế độ ngủ - nạp lại cảm biến.");
					_reinitReq = true;
				}
			};
		}
		catch (Exception ex)
		{
			Diag.Silent("Sensor.PowerMode", ex);
		}
	}

	private void Raise(string n)
	{
		try
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
		}
		catch (Exception ex)
		{
			Diag.Silent("SensorService.Raise", ex);
		}
	}

	public void NotifySensorStateChanged()
	{
		bool hasCpuTemperatureSensor = HasCpuTemperatureSensor;
		bool hasGpuTemperatureSensor = HasGpuTemperatureSensor;
		bool isNativeFallbackMode = IsNativeFallbackMode;
		bool flag;
		bool flag2;
		bool flag3;
		lock (_l)
		{
			flag = hasCpuTemperatureSensor != _fCpu;
			flag2 = hasGpuTemperatureSensor != _fGpu;
			flag3 = isNativeFallbackMode != _fNative;
			_fCpu = hasCpuTemperatureSensor;
			_fGpu = hasGpuTemperatureSensor;
			_fNative = isNativeFallbackMode;
		}
		if (flag)
		{
			Raise("HasCpuTemperatureSensor");
		}
		if (flag2)
		{
			Raise("HasGpuTemperatureSensor");
		}
		if (flag3)
		{
			Raise("IsNativeFallbackMode");
		}
		if (flag | flag2 | flag3)
		{
			Raise("Sensors");
		}
	}

	private void GetGpuProbes(out GpuTempProbe dgpu, out GpuTempProbe igpu)
	{
		dgpu = null;
		igpu = null;
		try
		{
			GpuTempProbe[] array = GpuProbeProvider?.Invoke();
			if (array != null)
			{
				if (array.Length != 0)
				{
					dgpu = array[0];
				}
				if (array.Length > 1)
				{
					igpu = array[1];
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SensorService.GetGpuProbes", ex);
		}
	}

	private void RememberDgpu(double c, string name, string from)
	{
		lock (_l)
		{
			_lastDgpuC = c;
			if (!string.IsNullOrEmpty(name))
			{
				_lastDgpuName = name;
			}
			_lastDgpuFrom = from ?? "";
		}
	}

	private static bool LhmHasDiscreteGpu(SensorReading[] snap)
	{
		return snap.Any((SensorReading x) => x.HardwareType == "GpuNvidia" || (x.HardwareType == "GpuAmd" && (x.Hardware == null || x.Hardware.IndexOf("Graphics", StringComparison.OrdinalIgnoreCase) < 0)));
	}

	public GpuTileResult GetGpuTileTemperature()
	{
		GpuTileResult gpuTileResult = new GpuTileResult();
		SensorReading[] array = Latest ?? new SensorReading[0];
		GetGpuProbes(out var dgpu, out var igpu);
		bool flag = LhmHasDiscreteGpu(array);
		if ((dgpu != null) | flag)
		{
			gpuTileResult.Discrete = true;
			string text = ((dgpu != null) ? (dgpu.Name ?? "") : "");
			string text2 = ((VendorOfGpu(text, (dgpu != null) ? dgpu.Vendor : "") == "NVIDIA") ? "NVML" : "driver");
			double num = 0.0;
			bool flag2 = false;
			string text3 = "";
			double c;
			string hw;
			if (dgpu != null && !dgpu.Asleep && dgpu.Celsius.HasValue && ValidTemp(dgpu.Celsius.Value))
			{
				num = dgpu.Celsius.Value;
				flag2 = true;
				text3 = text2;
			}
			else if ((dgpu == null || !dgpu.Asleep) && TryLhmDiscreteGpuTemp(array, out c, out hw))
			{
				num = c;
				flag2 = true;
				text3 = "LHM";
				if (text.Length == 0)
				{
					text = hw;
				}
			}
			if (flag2)
			{
				RememberDgpu(num, text, text3);
				gpuTileResult.Available = true;
				gpuTileResult.Celsius = num;
				gpuTileResult.Name = text;
				gpuTileResult.Text = Math.Round(num).ToString("0", CultureInfo.InvariantCulture) + " °C";
				gpuTileResult.Detail = "dGPU " + ((text.Length > 0) ? (text + " · ") : "") + text3;
				return gpuTileResult;
			}
			double lastDgpuC;
			string lastDgpuName;
			string lastDgpuFrom;
			lock (_l)
			{
				lastDgpuC = _lastDgpuC;
				lastDgpuName = _lastDgpuName;
				lastDgpuFrom = _lastDgpuFrom;
			}
			if (text.Length == 0)
			{
				text = lastDgpuName;
			}
			gpuTileResult.Name = text;
			bool flag3 = dgpu?.Asleep ?? false;
			if (ValidTemp(lastDgpuC))
			{
				gpuTileResult.Asleep = flag3;
				gpuTileResult.HasLastKnown = true;
				gpuTileResult.Celsius = lastDgpuC;
				gpuTileResult.Available = true;
				gpuTileResult.Text = "\ud83d\udca4 " + Math.Round(lastDgpuC).ToString("0", CultureInfo.InvariantCulture) + " °C (Card đang ngủ)";
				gpuTileResult.Detail = "dGPU " + ((text.Length > 0) ? (text + " · ") : "") + (flag3 ? ("D3 Cold - số đọc lần cuối (" + lastDgpuFrom + ")") : ("chưa có số mới - số đọc lần cuối (" + lastDgpuFrom + ")"));
				if (!flag3)
				{
					gpuTileResult.Text = Math.Round(lastDgpuC).ToString("0", CultureInfo.InvariantCulture) + " °C";
				}
				return gpuTileResult;
			}
			if (flag3)
			{
				gpuTileResult.Asleep = true;
				gpuTileResult.Text = "\ud83d\udca4 Card đang ngủ";
				gpuTileResult.Detail = "dGPU " + ((text.Length > 0) ? (text + " · ") : "") + "D3 Cold, chưa có số đọc nào trước đó - sẽ hiện số ngay khi card thức";
				return gpuTileResult;
			}
			gpuTileResult.Text = "Đang dò...";
			gpuTileResult.Detail = "dGPU " + ((text.Length > 0) ? (text + " · ") : "") + "đang chờ NVML / LHM";
			return gpuTileResult;
		}
		if (igpu != null && igpu.Celsius.HasValue && ValidTemp(igpu.Celsius.Value))
		{
			gpuTileResult.Available = true;
			gpuTileResult.Celsius = igpu.Celsius.Value;
			gpuTileResult.Name = igpu.Name ?? "";
			gpuTileResult.Text = Math.Round(gpuTileResult.Celsius).ToString("0", CultureInfo.InvariantCulture) + " °C";
			gpuTileResult.Detail = "iGPU " + gpuTileResult.Name + " · driver";
			return gpuTileResult;
		}
		List<SensorReading> list = array.Where((SensorReading x) => x.Kind == SensorKind.Temperature && x.HardwareType != null && x.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase) && ValidTemp(x.Value) && !TempScale.IsThresholdName(x.Name)).ToList();
		if (list.Count > 0)
		{
			SensorReading sensorReading = list.FirstOrDefault((SensorReading x) => x.Name != null && x.Name.Equals("GPU Core", StringComparison.OrdinalIgnoreCase)) ?? list.First();
			gpuTileResult.Available = true;
			gpuTileResult.Celsius = sensorReading.Value;
			gpuTileResult.Name = sensorReading.Hardware ?? "";
			gpuTileResult.Text = Math.Round(sensorReading.Value).ToString("0", CultureInfo.InvariantCulture) + " °C";
			gpuTileResult.Detail = "LHM · " + sensorReading.Hardware;
			return gpuTileResult;
		}
		CpuTempResult temperature = CpuThermal.GetTemperature();
		if (temperature.Available && temperature.Tier != 4 && ValidTemp(temperature.Celsius))
		{
			gpuTileResult.Available = true;
			gpuTileResult.Celsius = temperature.Celsius;
			gpuTileResult.Text = Math.Round(temperature.Celsius).ToString("0", CultureInfo.InvariantCulture) + " °C";
			gpuTileResult.Detail = (LanguageManager.IsEnglish ? "≈ CPU Package (iGPU shares the chip)" : "≈ CPU Package (iGPU chung chip)");
			return gpuTileResult;
		}
		gpuTileResult.Text = "Đang dò...";
		gpuTileResult.Detail = (array.Any((SensorReading x) => x.HardwareType == "GpuIntel") ? "Intel iGPU: chưa có số đo CPU Package để tham chiếu" : "Chưa thấy cảm biến GPU");
		return gpuTileResult;
	}

	public async Task<bool> ReloadSensorsAsync(int timeoutMs = 12000)
	{
		Start();
		TaskCompletionSource<bool> tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		lock (_l)
		{
			_reloadTcs = tcs;
		}
		_reinitReq = true;
		try
		{
			if (await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs)).ConfigureAwait(continueOnCapturedContext: false) != tcs.Task)
			{
				Diag.Log("Sensor", "Warn", "Hot-reload cảm biến quá " + timeoutMs / 1000 + " giây, dùng dữ liệu hiện có.");
			}
		}
		finally
		{
			lock (_l)
			{
				if (_reloadTcs == tcs)
				{
					_reloadTcs = null;
				}
			}
		}
		NotifySensorStateChanged();
		return HasLhmCpuTemperatureSensor;
	}

	public static void ReloadSensors()
	{
		try
		{
			App.Sensors.ReloadSensorsAsync().GetAwaiter().GetResult();
		}
		catch (Exception ex)
		{
			Diag.Log("Sensor", "Warn", "ReloadSensors lỗi: " + Diag.Reason(ex), ex);
		}
	}

	public void Dispose()
	{
		_stop.Set();
		try
		{
			_th?.Join(2500);
		}
		catch (Exception ex)
		{
			Diag.Silent("SensorService.Catch", ex);
		}
	}

	public static string VendorOfGpu(string name, string vendorHint)
	{
		string text = (vendorHint + " " + name).ToLowerInvariant();
		if (text.Contains("nvidia") || text.Contains("geforce") || text.Contains("quadro") || text.Contains("rtx") || text.Contains("gtx") || text.Contains("tesla"))
		{
			return "NVIDIA";
		}
		if (text.Contains("amd") || text.Contains("radeon") || text.Contains("ati "))
		{
			return "AMD";
		}
		if (text.Contains("intel") || text.Contains("arc ") || text.Contains("iris") || text.Contains("uhd"))
		{
			return "Intel";
		}
		return "";
	}

	private static bool ValidTemp(double c)
	{
		if (c > 0.0 && c < 150.0)
		{
			return !double.IsNaN(c);
		}
		return false;
	}

	private static bool TryLhmDiscreteGpuTemp(SensorReading[] snap, out double c, out string hw)
	{
		c = 0.0;
		hw = "";
		SensorReading sensorReading = null;
		foreach (SensorReading sensorReading2 in snap)
		{
			if (sensorReading2.Kind == SensorKind.Temperature && ValidTemp(sensorReading2.Value) && !TempScale.IsThresholdName(sensorReading2.Name) && (sensorReading2.HardwareType == "GpuNvidia" || (sensorReading2.HardwareType == "GpuAmd" && (sensorReading2.Hardware == null || sensorReading2.Hardware.IndexOf("Graphics", StringComparison.OrdinalIgnoreCase) < 0))))
			{
				bool flag = sensorReading2.Name != null && sensorReading2.Name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 && sensorReading2.Name.IndexOf("Hot", StringComparison.OrdinalIgnoreCase) < 0;
				bool flag2 = sensorReading != null && sensorReading.Name != null && sensorReading.Name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 && sensorReading.Name.IndexOf("Hot", StringComparison.OrdinalIgnoreCase) < 0;
				if (sensorReading == null || (flag && !flag2) || (flag == flag2 && sensorReading2.Value > sensorReading.Value))
				{
					sensorReading = sensorReading2;
				}
			}
		}
		if (sensorReading == null)
		{
			return false;
		}
		c = sensorReading.Value;
		hw = sensorReading.Hardware ?? "";
		return true;
	}

	private string FanText(SensorReading[] snap)
	{
		SensorReading sensorReading = LaptopFanService.PickCpuFan(snap);
		if (sensorReading != null)
		{
			return "Quạt " + Math.Round(sensorReading.Value).ToString("0", CultureInfo.InvariantCulture) + " RPM";
		}
		NvGpuFan gpuFanFallback = GpuFanFallback;
		if (gpuFanFallback != null && gpuFanFallback.Percent > 0.0)
		{
			return "Quạt GPU " + Math.Round(gpuFanFallback.Percent).ToString("0", CultureInfo.InvariantCulture) + "%";
		}
		return "";
	}

	private static string CpuSourceLine(CpuTempResult cpu)
	{
		return MeasuredText.CpuTempSourceLine(cpu.Tier, cpu.Source, cpu.Detail);
	}

	internal HudTempResult GetDisplayTemperature(GpuTempProbe dgpu, GpuTempProbe igpu, double cpuLoadPercent = -1.0, double cpuFreqGhz = 0.0)
	{
		if (dgpu == null && igpu == null)
		{
			GetGpuProbes(out dgpu, out igpu);
		}
		CpuTempResult temperature = CpuThermal.GetTemperature();
		SensorReading[] snap = Latest ?? new SensorReading[0];
		HudTempResult hudTempResult = new HudTempResult
		{
			Cpu = temperature,
			Probing = temperature.Probing
		};
		bool flag = temperature.Available && temperature.Tier != 4 && ValidTemp(temperature.Celsius);
		double num = 0.0;
		bool flag2 = false;
		string text = "";
		string text2 = "";
		string text3 = "";
		double c2;
		string hw2;
		if (dgpu != null)
		{
			text = dgpu.Name ?? "";
			text2 = VendorOfGpu(dgpu.Name, dgpu.Vendor);
			if (!dgpu.Asleep)
			{
				double c;
				string hw;
				if (dgpu.Celsius.HasValue && ValidTemp(dgpu.Celsius.Value))
				{
					num = dgpu.Celsius.Value;
					flag2 = true;
					text3 = ((text2 == "NVIDIA") ? "NVML" : "driver");
				}
				else if (TryLhmDiscreteGpuTemp(snap, out c, out hw))
				{
					num = c;
					flag2 = true;
					text3 = "LHM";
					if (text.Length == 0)
					{
						text = hw;
					}
				}
			}
		}
		else if (TryLhmDiscreteGpuTemp(snap, out c2, out hw2))
		{
			num = c2;
			flag2 = true;
			text3 = "LHM";
			text = hw2;
			text2 = VendorOfGpu(hw2, "");
		}
		if (text2.Length == 0)
		{
			text2 = "GPU";
		}
		if (flag2)
		{
			RememberDgpu(num, text, text3);
		}
		double celsius = 0.0;
		bool flag3 = false;
		string text4 = "";
		if (igpu != null && igpu.Celsius.HasValue && ValidTemp(igpu.Celsius.Value))
		{
			celsius = igpu.Celsius.Value;
			flag3 = true;
			text4 = igpu.Name ?? "";
		}
		else if (temperature.Available && temperature.Tier == 4 && ValidTemp(temperature.Celsius))
		{
			celsius = temperature.Celsius;
			flag3 = true;
			text4 = temperature.Detail;
		}
		string text5;
		if (temperature.Probing)
		{
			text5 = "đang dò CPU";
		}
		else
		{
			text5 = (CpuThermal.IsVbsHvciActive ? "CPU bảo mật OS" : "CPU không đọc được");
		}
		string text6 = FanText(snap);
		List<string> list = new List<string>();
		list.Add(flag ? ("CPU: " + temperature.Celsius.ToString("0", CultureInfo.InvariantCulture) + " °C (" + temperature.Detail + ")") : ("CPU: không có số đo" + (CpuThermal.IsVbsHvciActive ? " - Windows 11 đang bật VBS / HVCI (Core Isolation) chặn driver cảm biến Ring-0; Dell WMI / ACPI cũng chưa trả dữ liệu." : " (LHM, Windows Thermal Counter, Dell WMI, ACPI đều chưa trả dữ liệu).")));
		if (flag2)
		{
			list.Add("dGPU " + ((text.Length > 0) ? (text + ": ") : ": ") + num.ToString("0", CultureInfo.InvariantCulture) + " °C (" + text3 + ")");
		}
		else if (dgpu != null)
		{
			list.Add("dGPU " + text + ": " + (dgpu.Asleep ? "đang ngủ (D3 Cold), không có số đo" : "chưa đọc được nhiệt độ"));
		}
		if (flag3)
		{
			list.Add("iGPU / SoC " + ((text4.Length > 0) ? (text4 + ": ") : ": ") + celsius.ToString("0", CultureInfo.InvariantCulture) + " °C");
		}
		if (flag & flag2)
		{
			bool flag4 = temperature.Celsius >= num;
			hudTempResult.Available = true;
			if (flag4)
			{
				hudTempResult.Celsius = temperature.Celsius;
				hudTempResult.Kind = "cpu";
				hudTempResult.SourceLine = CpuSourceLine(temperature);
				hudTempResult.DetailLine = Join("dGPU " + Deg(num), text6);
			}
			else
			{
				hudTempResult.Celsius = num;
				hudTempResult.Kind = "dgpu";
				hudTempResult.SourceLine = "dGPU Core (" + text2 + ")";
				hudTempResult.DetailLine = Join("CPU " + Deg(temperature.Celsius), text6);
			}
			list.Add("Hiển thị: chip nóng hơn (" + (flag4 ? "CPU" : "dGPU") + ").");
		}
		else if (!flag & flag2)
		{
			hudTempResult.Available = true;
			hudTempResult.Celsius = num;
			hudTempResult.Kind = "dgpu";
			hudTempResult.SourceLine = "dGPU Core • " + (temperature.Probing ? "đang dò CPU" : "CPU bảo mật OS");
			hudTempResult.DetailLine = text6;
			list.Add("Hiển thị: nhiệt độ dGPU đại diện cho hệ thống vì CPU không đọc được.");
		}
		else if (!flag & flag3)
		{
			hudTempResult.Available = true;
			hudTempResult.Celsius = celsius;
			hudTempResult.Kind = "igpu";
			hudTempResult.SourceLine = "iGPU / SoC • " + text5;
			hudTempResult.DetailLine = text6;
			list.Add("Hiển thị: nhiệt độ iGPU / SoC đại diện cho hệ thống vì CPU không đọc được.");
		}
		else if (flag)
		{
			hudTempResult.Available = true;
			hudTempResult.Celsius = temperature.Celsius;
			hudTempResult.Kind = "cpu";
			hudTempResult.SourceLine = CpuSourceLine(temperature);
			hudTempResult.DetailLine = text6;
		}
		else if (temperature.Probing)
		{
			hudTempResult.Available = false;
			hudTempResult.Probing = true;
			hudTempResult.SourceLine = "Đang dò cảm biến (CPU • dGPU • iGPU)...";
		}
		else
		{
			hudTempResult.Available = false;
			hudTempResult.Estimated = false;
			hudTempResult.Kind = "cpu";
			hudTempResult.SourceLine = "N/A - không có cảm biến nhiệt CPU / GPU đọc được";
			list.Add("Không hiển thị số: CPU bị Windows khóa MSR (HVCI / Core Isolation), card rời đang ngủ và không có cảm biến ACPI / Windows Thermal Counter hợp lệ. Thử chạy bằng Administrator hoặc tắt Memory Integrity để đọc nhiệt độ thật.");
			hudTempResult.DetailLine = text6;
		}
		hudTempResult.Tooltip = string.Join("\n", list);
		return hudTempResult;
		static string Deg(double a)
		{
			return Math.Round(a).ToString("0", CultureInfo.InvariantCulture) + " °C";
		}
		static string Join(string a, string b)
		{
			if (a.Length != 0)
			{
				if (b.Length != 0)
				{
					return a + " • " + b;
				}
				return a;
			}
			return b;
		}
	}

	private void InitLhm()
	{
		try
		{
			Computer computer = null;
			try
			{
				computer = new Computer
				{
					IsCpuEnabled = true,
					IsGpuEnabled = true,
					IsMotherboardEnabled = true,
					IsControllerEnabled = true,
					IsMemoryEnabled = true,
					IsStorageEnabled = true,
					IsBatteryEnabled = true,
					IsNetworkEnabled = true
				};
				computer.Open();
			}
			catch (Exception ex)
			{
				try
				{
					computer?.Close();
				}
				catch (Exception ex2)
				{
					Diag.Silent("SensorService.Catch", ex2);
				}
				computer = null;
				Diag.Log("Sensor", "Info", "Mở đầy đủ không được, dùng cấu hình không cần driver Ring-0: " + Diag.Reason(ex), ex);
				Computer computer2 = new Computer
				{
					IsCpuEnabled = false,
					IsGpuEnabled = true,
					IsMemoryEnabled = true,
					IsMotherboardEnabled = false,
					IsStorageEnabled = true,
					IsControllerEnabled = false,
					IsBatteryEnabled = true,
					IsNetworkEnabled = true
				};
				try
				{
					computer2.Open();
					computer = computer2;
				}
				catch
				{
					try
					{
						computer2.Close();
					}
					catch (Exception ex3)
					{
						Diag.Silent("SensorService.Catch", ex3);
					}
					throw;
				}
			}
			_pc = computer;
			StopDiskHotplugListener();
			lock (_l)
			{
				_lhmOk = true;
				_lhmState = "LibreHardwareMonitor hoạt động";
			}
		}
		catch (Exception ex4)
		{
			_pc = null;
			lock (_l)
			{
				_lhmOk = false;
				_native = true;
				_lhmState = "Chế độ cảm biến gốc của Windows (chạy được ngoại tuyến)";
			}
			Diag.Log("Sensor", "Info", "Không khởi tạo được LibreHardwareMonitor, dùng kênh Windows Native: " + Diag.Reason(ex4), ex4);
		}
		finally
		{
			_initTcs.TrySetResult(result: true);
		}
	}

	public Task RefreshStorageAsync()
	{
		if (_pc == null)
		{
			return Task.CompletedTask;
		}
		TaskCompletionSource<bool> taskCompletionSource = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		Interlocked.Exchange(ref _storageTcs, taskCompletionSource)?.TrySetResult(result: true);
		return taskCompletionSource.Task;
	}

	private void DoStorageRefresh()
	{
		Computer pc = _pc;
		if (pc == null)
		{
			return;
		}
		try
		{
			pc.IsStorageEnabled = false;
			pc.IsStorageEnabled = true;
			_lastUpd.Clear();
			StopDiskHotplugListener();
			Diag.Log("LibreHardwareMonitor", "Info", "Đã nạp lại danh sách ổ đĩa sau khi cắm / rút ổ.");
		}
		catch (Exception ex)
		{
			Diag.Log("LibreHardwareMonitor", "Warn", "Nạp lại danh sách ổ đĩa lỗi: " + Diag.Reason(ex), ex);
		}
	}

	[DllImport("user32.dll")]
	private static extern bool PostMessage(nint hWnd, uint msg, nint wParam, nint lParam);

	private static void StopDiskHotplugListener()
	{
		try
		{
			Type? typeFromHandle = typeof(StorageManager);
			FieldInfo field = typeFromHandle.GetField("_HiddenWindowHwnd", BindingFlags.Static | BindingFlags.NonPublic);
			FieldInfo field2 = typeFromHandle.GetField("_MessageLoopThread", BindingFlags.Static | BindingFlags.NonPublic);
			if (field == null || field2 == null)
			{
				Diag.Log("LibreHardwareMonitor", "Warn", "DiskInfoToolkit đổi cấu trúc, không tắt được luồng dò cắm/rút ổ.");
				return;
			}
			Thread thread = field2.GetValue(null) as Thread;
			nint num = IntPtr.Zero;
			for (int i = 0; i < 60; i++)
			{
				if (thread == null)
				{
					break;
				}
				if (!thread.IsAlive)
				{
					break;
				}
				num = (nint)field.GetValue(null);
				if (num != IntPtr.Zero)
				{
					break;
				}
				Thread.Sleep(50);
			}
			if (thread != null && thread.IsAlive)
			{
				if (num == IntPtr.Zero || !PostMessage(num, 18u, IntPtr.Zero, IntPtr.Zero))
				{
					Diag.Log("LibreHardwareMonitor", "Warn", "Không tắt được luồng dò cắm/rút ổ của DiskInfoToolkit.");
					return;
				}
				bool flag = thread.Join(2000);
				Diag.Log("LibreHardwareMonitor", flag ? "Info" : "Warn", flag ? "Đã tắt luồng dò cắm/rút ổ của DiskInfoToolkit (tránh sập app khi cắm/rút thiết bị)." : "Đã gửi lệnh tắt luồng dò cắm/rút ổ của DiskInfoToolkit nhưng luồng chưa dừng.");
			}
		}
		catch (Exception ex)
		{
			Diag.Log("LibreHardwareMonitor", "Warn", "Tắt luồng dò cắm/rút ổ lỗi: " + Diag.Reason(ex), ex);
		}
	}

	public bool TryGetCpuTemperature(out double celsius, out string source)
	{
		celsius = 0.0;
		source = "";
		List<SensorReading> list = Latest.Where((SensorReading x) => x.Kind == SensorKind.Temperature && x.HardwareType == "Cpu" && x.Hardware != "Windows" && x.Name != null && x.Value > 0.0 && x.Value <= 150.0 && x.Name.IndexOf("Distance", StringComparison.OrdinalIgnoreCase) < 0 && x.Name.IndexOf("TjMax", StringComparison.OrdinalIgnoreCase) < 0).ToList();
		if (list.Count == 0)
		{
			return false;
		}
		SensorReading sensorReading;
		if ((sensorReading = list.FirstOrDefault((SensorReading x) => x.Name.IndexOf("Package", StringComparison.OrdinalIgnoreCase) >= 0)) != null)
		{
			celsius = sensorReading.Value;
			source = "LHM · CPU Package";
			return true;
		}
		if ((sensorReading = list.FirstOrDefault((SensorReading x) => x.Name.IndexOf("Core Max", StringComparison.OrdinalIgnoreCase) >= 0)) != null)
		{
			celsius = sensorReading.Value;
			source = "LHM · Core Max";
			return true;
		}
		if ((sensorReading = list.FirstOrDefault((SensorReading x) => x.Name.IndexOf("Core Average", StringComparison.OrdinalIgnoreCase) >= 0)) != null)
		{
			celsius = sensorReading.Value;
			source = "LHM · Core Average";
			return true;
		}
		if ((sensorReading = list.FirstOrDefault((SensorReading x) => x.Name.IndexOf("Tctl", StringComparison.OrdinalIgnoreCase) >= 0 || x.Name.IndexOf("Tdie", StringComparison.OrdinalIgnoreCase) >= 0)) != null)
		{
			celsius = sensorReading.Value;
			source = "LHM · " + sensorReading.Name;
			return true;
		}
		List<SensorReading> list2 = list.Where((SensorReading x) => x.Name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
		if (list2.Count > 0)
		{
			celsius = list2.Average((SensorReading x) => x.Value);
			source = "LHM · Core Average";
			return true;
		}
		return false;
	}

	private void EvaluateFallback(List<SensorReading> list, int tick)
	{
		bool flag;
		if (_pc == null)
		{
			flag = true;
		}
		else
		{
			if (tick < 2)
			{
				return;
			}
			flag = !list.Any((SensorReading x) => x.HardwareType == "Cpu" && x.Hardware != "Windows" && x.Kind == SensorKind.Temperature);
		}
		lock (_l)
		{
			if (_native == flag)
			{
				return;
			}
			_native = flag;
			_lhmState = (flag ? "Chế độ cảm biến gốc của Windows (chạy được ngoại tuyến)" : "LibreHardwareMonitor hoạt động");
		}
		Diag.Log("Sensor", flag ? "Warn" : "Info", flag ? ("Cảm biến CPU đọc qua Windows Native (ACPI/WMI/GetSystemTimes), không dùng driver Ring-0. " + DriverBootstrap.DescribeNativeReason()) : "Cảm biến CPU đọc qua LibreHardwareMonitor.");
	}

	private List<StorageSmart> CaptureStorage()
	{
		List<StorageSmart> list = new List<StorageSmart>();
		if (_pc == null)
		{
			return list;
		}
		foreach (IHardware item in _pc.Hardware)
		{
			if (item.HardwareType != HardwareType.Storage)
			{
				continue;
			}
			StorageSmart storageSmart = new StorageSmart
			{
				Name = (item.Name ?? ""),
				Id = (item.Identifier?.ToString() ?? "")
			};
			try
			{
				ISensor[] sensors = item.Sensors;
				foreach (ISensor sensor in sensors)
				{
					if (sensor.Value.HasValue)
					{
						float value = sensor.Value.Value;
						if (!float.IsNaN(value) && !float.IsInfinity(value))
						{
							storageSmart.Sensors.Add(new StorageSensor
							{
								Type = sensor.SensorType.ToString(),
								Name = (sensor.Name ?? ""),
								Value = value
							});
						}
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Log("LibreHardwareMonitor", "Warn", "Gom cảm biến ổ '" + item.Name + "' lỗi: " + Diag.Reason(ex), ex);
			}
			list.Add(storageSmart);
		}
		return list;
	}

	private static SensorKind? Map(SensorType t)
	{
		return t switch
		{
			SensorType.Temperature => (SensorKind?)SensorKind.Temperature, 
			SensorType.Fan => SensorKind.Fan, 
			SensorType.Voltage => SensorKind.Voltage, 
			SensorType.Power => SensorKind.Power, 
			SensorType.Clock => SensorKind.Clock, 
			SensorType.Load => SensorKind.Load, 
			SensorType.Current => SensorKind.Current, 
			SensorType.Data => SensorKind.Data, 
			SensorType.SmallData => SensorKind.SmallData, 
			SensorType.Throughput => SensorKind.Throughput, 
			SensorType.Energy => SensorKind.Energy, 
			SensorType.Frequency => SensorKind.Frequency, 
			_ => null, 
		};
	}

	private static int MinUpdateMs(string hwType)
	{
		switch (hwType)
		{
		case "Storage":
			return 15000;
		case "Motherboard":
		case "SuperIO":
		case "EmbeddedController":
			return 2000;
		case "Battery":
			return 5000;
		default:
			return 0;
		}
	}

	private void CaptureSpd(IHardware hw, ISensor s)
	{
		string text = hw.Identifier.ToString();
		if (!_spd.TryGetValue(text, out var value))
		{
			Match match = Regex.Match(text, "/dimm/(\\d+)");
			value = new SpdModule
			{
				Name = (hw.Name ?? ""),
				Identifier = text,
				Index = (match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : _spd.Count)
			};
			_spd[text] = value;
		}
		float value2 = s.Value.Value;
		if (float.IsNaN(value2) || float.IsInfinity(value2))
		{
			return;
		}
		if (s.SensorType == SensorType.Timing)
		{
			if (value2 > 0f)
			{
				value.Ns[SpdTimings.ShortName(s.Name)] = value2;
			}
		}
		else if (s.SensorType == SensorType.Data)
		{
			if (value2 > 0f && (s.Name ?? "").StartsWith("Capacity", StringComparison.OrdinalIgnoreCase))
			{
				value.CapacityBytes = SpdModule.CapacityBytesFromLhmGb(value2);
			}
		}
		else if (s.Name != null && s.Name.StartsWith("DIMM", StringComparison.OrdinalIgnoreCase) && SensorSanity.Plausible(SensorKind.Temperature, value2))
		{
			value.TemperatureC = value2;
		}
		_spdSnap = _spd.Values.ToArray();
	}

	private void ReadHw(IHardware hw, List<SensorReading> outList)
	{
		bool flag = hw.HardwareType == HardwareType.Network;
		if (flag && !_netFilter.Allows(hw.Identifier.ToString()))
		{
			return;
		}
		bool flag2 = hw.HardwareType == HardwareType.Battery;
		if (flag2)
		{
			_lhmBatteryName = hw.Name;
		}
		_fail.TryGetValue(hw, out var value);
		long num = ((hw.HardwareType == HardwareType.GpuNvidia || hw.HardwareType == HardwareType.GpuAmd || hw.HardwareType == HardwareType.GpuIntel) ? 10000 : 60000);
		if (value >= 3 && _failAt.TryGetValue(hw, out var value2) && Environment.TickCount64 - value2 >= num)
		{
			value = 2;
			_fail[hw] = 2;
		}
		if (value < 3)
		{
			try
			{
				long tickCount = Environment.TickCount64;
				int num2 = MinUpdateMs(hw.HardwareType.ToString());
				bool flag3 = true;
				if (num2 > 0 && _lastUpd.TryGetValue(hw, out var value3))
				{
					flag3 = tickCount - value3 >= num2;
				}
				if (flag3)
				{
					hw.Update();
					_lastUpd[hw] = tickCount;
				}
				bool flag4 = hw.HardwareType == HardwareType.Memory && hw.Identifier.ToString().IndexOf("/dimm/", StringComparison.OrdinalIgnoreCase) >= 0;
				ISensor[] sensors = hw.Sensors;
				foreach (ISensor sensor in sensors)
				{
					if (flag4 && sensor.Value.HasValue && (sensor.SensorType == SensorType.Timing || sensor.SensorType == SensorType.Temperature || sensor.SensorType == SensorType.Data))
					{
						CaptureSpd(hw, sensor);
					}
					if (flag4 && sensor.SensorType == SensorType.Temperature && !(sensor.Name ?? "").StartsWith("DIMM", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					if (_auxBuild != null && sensor.Value.HasValue && hw.HardwareType != HardwareType.Storage && (sensor.SensorType == SensorType.Factor || sensor.SensorType == SensorType.Level || sensor.SensorType == SensorType.Control))
					{
						float value4 = sensor.Value.Value;
						if (!float.IsNaN(value4) && !float.IsInfinity(value4))
						{
							_auxBuild.Add(new AuxSensor
							{
								Type = sensor.SensorType.ToString(),
								HardwareType = hw.HardwareType.ToString(),
								Hardware = hw.Name,
								Name = (sensor.Name ?? ""),
								Value = value4
							});
						}
					}
					SensorKind? sensorKind = Map(sensor.SensorType);
					if (sensorKind.HasValue && sensor.Value.HasValue && (!flag || sensorKind == SensorKind.Throughput) && (!flag2 || (sensorKind != SensorKind.Voltage && sensorKind != SensorKind.Current && sensorKind != SensorKind.Power)))
					{
						float value5 = sensor.Value.Value;
						if (SensorSanity.Plausible(sensorKind.Value, value5, sensor.Name) && !SensorSanity.IsUnreportedRaplZero(sensorKind.Value, hw.HardwareType.ToString(), sensor.Name, value5))
						{
							SensorReading sensorReading = new SensorReading
							{
								Kind = sensorKind.Value,
								Hardware = hw.Name,
								HardwareType = hw.HardwareType.ToString(),
								Name = sensor.Name,
								Value = SensorSanity.Clamp(sensorKind.Value, value5)
							};
							string[] array = new string[5];
							SensorKind? sensorKind2 = sensorKind;
							array[0] = sensorKind2.ToString();
							array[1] = "|";
							array[2] = hw.Identifier?.ToString();
							array[3] = "|";
							array[4] = sensor.Name;
							sensorReading.Key = string.Concat(array);
							sensorReading.NeedsAdmin = SensorSanity.NeedsAdminForRaplZero(sensorKind.Value, hw.HardwareType.ToString(), sensor.Name, value5, ProcessElevated);
							outList.Add(sensorReading);
						}
					}
				}
				_fail[hw] = 0;
			}
			catch (Exception ex)
			{
				_fail[hw] = value + 1;
				_failAt[hw] = Environment.TickCount64;
				Diag.Log("LibreHardwareMonitor", "Warn", $"Đọc '{hw.Name}' lỗi ({value + 1}/3): {Diag.Reason(ex)}", ex);
			}
		}
		IHardware[] subHardware = hw.SubHardware;
		foreach (IHardware hw2 in subHardware)
		{
			ReadHw(hw2, outList);
		}
	}

	private void ApplyGpuSanity(List<SensorReading> list)
	{
		try
		{
			foreach (string hwName in (from r in list
				where r != null && r.HardwareType != null && r.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase)
				select r.Hardware ?? "").Distinct(StringComparer.Ordinal).ToList())
			{
				List<SensorReading> list2 = list.Where((SensorReading r) => r != null && r.HardwareType != null && r.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase) && string.Equals(r.Hardware ?? "", hwName, StringComparison.Ordinal)).ToList();
				bool flag = list2.Any((SensorReading r) => r.HardwareType == "GpuNvidia");
				NvmlTelemetryData data = null;
				bool flag2 = flag && NvmlTelemetryService.TryGetRecent(hwName, out data) && data != null;
				double num = (flag ? NvmlTelemetryService.KnownPowerLimitWatts(hwName).GetValueOrDefault() : 0.0);
				string hardwareType = ((list2.Count > 0) ? list2[0].HardwareType : "GpuNvidia");
				List<SensorReading> list3 = list2.Where((SensorReading r) => r.Kind == SensorKind.Power).ToList();
				if (flag)
				{
					foreach (SensorReading item in list3)
					{
						list.Remove(item);
					}
					if (flag2)
					{
						double tgpW = data.PowerLimitWatts ?? num;
						double? num2 = GpuNvmlFormat.PickInstant(data.PowerInstantWatts, data.CurrentPowerWatts, tgpW, hwName);
						double? num3 = GpuNvmlFormat.PickAverage(data.PowerAverageWatts, tgpW, hwName);
						if (num2.HasValue)
						{
							list.Add(new SensorReading
							{
								Kind = SensorKind.Power,
								Hardware = hwName,
								HardwareType = hardwareType,
								Name = "GPU Power (NVML)",
								Value = num2.Value,
								Key = "Power|nvml|" + hwName
							});
						}
						if (num3.HasValue)
						{
							list.Add(new SensorReading
							{
								Kind = SensorKind.Power,
								Hardware = hwName,
								HardwareType = hardwareType,
								Name = "GPU Power Average (NVML)",
								Value = num3.Value,
								Key = "Power|nvml-avg|" + hwName
							});
						}
					}
				}
				else
				{
					foreach (SensorReading item2 in list3)
					{
						if (!SensorSanity.PlausibleGpuPower(item2.Value, num, hwName))
						{
							list.Remove(item2);
							if (_gpuPowerWarned.Add(hwName + "|" + item2.Name))
							{
								Diag.Log("Sensor", "Warn", "Bỏ số công suất GPU vô lý của LHM: " + hwName + " / " + item2.Name + " = " + item2.Value.ToString("0.0", CultureInfo.InvariantCulture) + " W (trần " + ((num > 0.0) ? ("3× TGP " + num.ToString("0", CultureInfo.InvariantCulture) + " W, ") : "") + (SensorSanity.IsLaptopGpuName(hwName) ? "GPU laptop 250 W" : "600 W") + ").");
							}
						}
					}
				}
				if (!flag)
				{
					continue;
				}
				SensorReading sensorReading = list2.FirstOrDefault((SensorReading r) => r.Kind == SensorKind.Clock && string.Equals(r.Name, "GPU Core", StringComparison.OrdinalIgnoreCase));
				if (flag2 && data.GraphicsClockMhz.HasValue && data.GraphicsClockMhz.Value > 0.0 && data.GraphicsClockMhz.Value < 10000.0)
				{
					if (sensorReading == null)
					{
						sensorReading = new SensorReading
						{
							Kind = SensorKind.Clock,
							Hardware = hwName,
							HardwareType = hardwareType,
							Name = "GPU Core",
							Key = "Clock|nvml|" + hwName
						};
						list.Add(sensorReading);
					}
					sensorReading.Value = data.GraphicsClockMhz.Value;
				}
				else if (sensorReading != null && NvmlTelemetryService.SessionActive)
				{
					list.Remove(sensorReading);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SensorService.ApplyGpuSanity", ex);
		}
	}

	private void ReadFallback(List<SensorReading> list, bool includeDisks)
	{
		CpuThermal.AppendNativeReadings(list);
		if (!includeDisks)
		{
			return;
		}
		foreach (WmiObj item in Wmi.Query("MSFT_StorageReliabilityCounter", "root\\microsoft\\windows\\storage", null, "Sensor"))
		{
			double num = item.D("Temperature");
			if (num > 0.0 && num < 150.0)
			{
				list.Add(new SensorReading
				{
					Kind = SensorKind.Temperature,
					Hardware = "Disk " + item.S("DeviceId"),
					HardwareType = "Storage",
					Name = "Temperature",
					Value = num,
					Key = "T|Disk|" + item.S("DeviceId")
				});
			}
		}
	}

	private List<SensorReading> ReadNativeClock()
	{
		List<SensorReading> list = new List<SensorReading>();
		double num = 0.0;
		SystemMetricsSnapshot systemMetricsSnapshot = SystemMetricService.PeekSnapshot();
		if (systemMetricsSnapshot.CpuClockGhz > 0.0 && Environment.TickCount64 - systemMetricsSnapshot.TakenAtMs <= 4000)
		{
			num = systemMetricsSnapshot.CpuClockGhz * 1000.0;
		}
		if (num <= 0.0 && !_perfClkGone)
		{
			List<WmiObj> list2 = Wmi.Query("Win32_PerfFormattedData_Counters_ProcessorInformation", "root\\cimv2", "Name='_Total'", "Sensor", "PercentProcessorPerformance,ProcessorFrequency");
			if (list2.Count == 0)
			{
				_perfClkGone = true;
			}
			else
			{
				double num2 = list2[0].D("PercentProcessorPerformance");
				double num3 = list2[0].D("ProcessorFrequency");
				if (num3 <= 0.0)
				{
					num3 = _baseMhz;
				}
				if (num2 > 0.0 && num3 > 0.0)
				{
					num = num3 * num2 / 100.0;
				}
			}
		}
		if (num <= 0.0)
		{
			num = Wmi.First("Win32_Processor", "root\\cimv2", null, "Sensor", "CurrentClockSpeed")?.D("CurrentClockSpeed") ?? 0.0;
		}
		if (num >= 200.0 && num <= 9000.0)
		{
			list.Add(new SensorReading
			{
				Kind = SensorKind.Clock,
				Hardware = "Windows",
				HardwareType = "Cpu",
				Name = "Core (Windows)",
				Value = num,
				Key = "C|Windows|Cpu"
			});
		}
		return list;
	}

	private void AddNative(List<SensorReading> list, int tick)
	{
		if (tick % 4 == 0 || _nativeTickInit)
		{
			List<SensorReading> list2 = new List<SensorReading>();
			ReadFallback(list2, _pc == null);
			_nativeTemps = list2;
		}
		if (tick % 2 == 0 || _nativeTickInit)
		{
			_nativeClock = ReadNativeClock();
		}
		_nativeTickInit = false;
		foreach (SensorReading nativeTemp in _nativeTemps)
		{
			list.Add(Clone(nativeTemp));
		}
		if (list.Any((SensorReading x) => x.Kind == SensorKind.Clock && x.HardwareType == "Cpu"))
		{
			return;
		}
		foreach (SensorReading item in _nativeClock)
		{
			list.Add(Clone(item));
		}
	}

	public void ResetDellFanProbe()
	{
		_dcmGone = false;
		LaptopFanService.ResetDellProbe();
		Interlocked.Exchange(ref _lastWmiFan, -100000L);
	}

	private List<SensorReading> ReadWmiFans()
	{
		List<SensorReading> list = new List<SensorReading>();
		int num = 0;
		if (!_dcmGone)
		{
			List<WmiObj> list2 = Wmi.Query("DCIM_NumericSensor", "root\\dcim\\sysman", null, "Fan");
			if (list2.Count == 0)
			{
				_dcmGone = true;
			}
			foreach (WmiObj item in list2)
			{
				string text = item.S("ElementName");
				if (item.L("SensorType") == 5 || text.IndexOf("fan", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					double num2 = item.D("CurrentReading") * Math.Pow(10.0, item.D("UnitModifier"));
					if (!(num2 <= 0.0) && !(num2 > 30000.0))
					{
						num++;
						list.Add(new SensorReading
						{
							Kind = SensorKind.Fan,
							Hardware = "Dell Command | Monitor",
							HardwareType = "Fan",
							Name = text,
							Value = num2,
							Key = "F|DCM|" + num
						});
					}
				}
			}
			List<string> list3 = SensorSanity.FanDisplayNames(list.Select((SensorReading x) => x.Name).ToList());
			for (int num3 = 0; num3 < list.Count; num3++)
			{
				list[num3].Name = list3[num3];
			}
			if (list.Count > 0)
			{
				return list;
			}
		}
		if (!_w32FanGone)
		{
			List<WmiObj> list4 = Wmi.Query("Win32_Fan", "root\\cimv2", null, "Fan");
			if (list4.Count == 0 || list4.All((WmiObj f) => f.D("DesiredSpeed") <= 0.0))
			{
				_w32FanGone = true;
			}
			foreach (WmiObj item2 in list4)
			{
				num++;
				if (item2.D("DesiredSpeed") > 0.0)
				{
					list.Add(new SensorReading
					{
						Kind = SensorKind.Fan,
						Hardware = "Win32_Fan",
						HardwareType = "Fan",
						Name = ((item2.S("Name").Length > 0) ? item2.S("Name") : ("Fan " + num)),
						Value = item2.D("DesiredSpeed"),
						Key = "F|Win32|" + num
					});
				}
			}
		}
		return list;
	}

	private static string MmfStr(UnmanagedMemoryAccessor v, long pos, int len)
	{
		byte[] array = new byte[len];
		v.ReadArray(pos, array, 0, len);
		int num = Array.IndexOf(array, (byte)0);
		if (num < 0)
		{
			num = len;
		}
		return Encoding.UTF8.GetString(array, 0, num).Trim();
	}

	private List<SensorReading> ReadHwInfoFans()
	{
		List<SensorReading> list = new List<SensorReading>();
		try
		{
			MemoryMappedFile memoryMappedFile;
			try
			{
				memoryMappedFile = MemoryMappedFile.OpenExisting("Global\\HWiNFO_SENS_SM2", MemoryMappedFileRights.Read);
			}
			catch (IOException)
			{
				return list;
			}
			catch (UnauthorizedAccessException)
			{
				return list;
			}
			using (memoryMappedFile)
			{
				using MemoryMappedViewAccessor memoryMappedViewAccessor = memoryMappedFile.CreateViewAccessor(0L, 0L, MemoryMappedFileAccess.Read);
				if (memoryMappedViewAccessor.ReadUInt32(0L) != 1399412552)
				{
					return list;
				}
				uint num = memoryMappedViewAccessor.ReadUInt32(32L);
				uint num2 = memoryMappedViewAccessor.ReadUInt32(36L);
				uint num3 = memoryMappedViewAccessor.ReadUInt32(40L);
				if (num2 < 292 || num3 == 0 || num3 > 5000)
				{
					return list;
				}
				int num4 = 0;
				for (uint num5 = 0u; num5 < num3; num5++)
				{
					long num6 = num + (long)num5 * (long)num2;
					if (num6 + num2 > memoryMappedViewAccessor.Capacity)
					{
						break;
					}
					if (memoryMappedViewAccessor.ReadUInt32(num6) != 3)
					{
						continue;
					}
					double num7 = memoryMappedViewAccessor.ReadDouble(num6 + 284);
					if (!double.IsNaN(num7) && !(num7 <= 0.0) && !(num7 > 30000.0))
					{
						string text = MmfStr(memoryMappedViewAccessor, num6 + 140, 128);
						if (text.Length == 0)
						{
							text = MmfStr(memoryMappedViewAccessor, num6 + 12, 128);
						}
						num4++;
						list.Add(new SensorReading
						{
							Kind = SensorKind.Fan,
							Hardware = "HWiNFO",
							HardwareType = "Fan",
							Name = ((text.Length > 0) ? text : ("Fan " + num4)),
							Value = num7,
							Key = "F|HWiNFO|" + num5
						});
					}
				}
			}
		}
		catch (Exception ex3)
		{
			Diag.Log("Fan", "Warn", "Đọc HWiNFO Shared Memory lỗi: " + Diag.Reason(ex3), ex3);
		}
		return list;
	}

	private void AddFallbackFans(List<SensorReading> list, int tick)
	{
		List<SensorReading> list2 = ReadHwInfoFans();
		if (list2.Count == 0)
		{
			long tickCount = Environment.TickCount64;
			if (tickCount - _lastWmiFan >= 2000 && (_wmiFanTask == null || _wmiFanTask.IsCompleted))
			{
				_lastWmiFan = tickCount;
				LaptopFanService.CpuLoadHint = CpuLoad;
				_wmiFanTask = Task.Run(() =>
				{
					try
					{
						List<SensorReading> list3 = LaptopFanService.ReadAll();
						List<SensorReading> list4 = ((list3.Count > 0) ? list3 : ReadWmiFans());
						if (list4.Count == 0)
						{
							list4 = EcFanReader.Read();
						}
						_wmiFans = list4;
					}
					catch (Exception ex)
					{
						Diag.Silent("SensorService.WmiFans", ex);
					}
					finally
					{
						_wmiFanRounds++;
					}
				});
			}
			list2 = _wmiFans;
		}
		foreach (SensorReading item in list2)
		{
			list.Add(Clone(item));
		}
		if (list2.Count == 0 && !_fanNoted && tick >= 4 && _wmiFanRounds > 0)
		{
			_fanNoted = true;
			Diag.Log("Fan", "Warn", "Không đọc được tốc độ quạt: EC/BIOS của máy không công bố cho LibreHardwareMonitor" + ((LaptopFanService.Vendor.Length > 0) ? (" và WMI hãng (" + LaptopFanService.Vendor.ToUpperInvariant() + ") cũng không có.") : " và WMI hãng cũng không có.") + " Cách xử lý: (1) laptop Dell - cài Dell Command | Monitor; (2) mọi hãng - mở HWiNFO64, bật Sensors-only > Settings > Shared Memory Support, app sẽ tự đọc quạt từ đó. Nếu máy có card NVIDIA và driver công bố, ô Quạt sẽ hiện quạt GPU (%) thay thế.");
		}
	}

	private void AppendBattery(List<SensorReading> list)
	{
		try
		{
			BatterySnapshot latest = BatteryService.Latest;
			if (latest == null || (DateTime.UtcNow - latest.TakenUtc).TotalSeconds > 10.0)
			{
				return;
			}
			string hardware;
			if (string.IsNullOrWhiteSpace(_lhmBatteryName))
			{
				hardware = (string.IsNullOrWhiteSpace(latest.DeviceName) ? "Battery" : latest.DeviceName.Trim());
			}
			else
			{
				hardware = _lhmBatteryName;
			}
			foreach (BatterySensorRows.Row item in BatterySensorRows.Build(latest))
			{
				list.Add(new SensorReading
				{
					Kind = item.Kind,
					Hardware = hardware,
					HardwareType = "Battery",
					Name = item.Name,
					Value = item.Value,
					Key = item.Key
				});
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SensorService.AppendBattery", ex);
		}
	}

	public GpuNvmlSnapshot GetGpuNvmlSnapshot()
	{
		GpuNvmlSnapshot gpuNvmlSnapshot = new GpuNvmlSnapshot();
		try
		{
			List<SensorReading> list = (Latest ?? new SensorReading[0]).Where((SensorReading r) => r != null && r.HardwareType == "GpuNvidia").ToList();
			string text = list.Select((SensorReading r) => r.Hardware).FirstOrDefault((string n) => !string.IsNullOrWhiteSpace(n)) ?? "";
			gpuNvmlSnapshot.HasNvidia = list.Count > 0 || NvmlTelemetryService.SessionActive;
			gpuNvmlSnapshot.Name = text;
			SensorReading sensorReading = list.FirstOrDefault((SensorReading r) => r.Kind == SensorKind.Temperature && r.Name != null && (r.Name.IndexOf("Hot Spot", StringComparison.OrdinalIgnoreCase) >= 0 || r.Name.IndexOf("Hotspot", StringComparison.OrdinalIgnoreCase) >= 0));
			if (sensorReading != null)
			{
				gpuNvmlSnapshot.HotspotC = sensorReading.Value;
			}
			if (gpuNvmlSnapshot.HasNvidia && NvmlTelemetryService.TryGetRecent(text, out var data) && data != null)
			{
				gpuNvmlSnapshot.Fresh = true;
				double tgpW = data.PowerLimitWatts ?? NvmlTelemetryService.KnownPowerLimitWatts(text).GetValueOrDefault();
				gpuNvmlSnapshot.InstantW = GpuNvmlFormat.PickInstant(data.PowerInstantWatts, data.CurrentPowerWatts, tgpW, text);
				gpuNvmlSnapshot.AverageW = GpuNvmlFormat.PickAverage(data.PowerAverageWatts, tgpW, text);
				gpuNvmlSnapshot.LimitW = data.PowerLimitWatts;
				gpuNvmlSnapshot.MaxLimitW = data.PowerMaxLimitWatts;
				gpuNvmlSnapshot.Throttle = data.ThrottleReasons;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SensorService.GetGpuNvmlSnapshot", ex);
		}
		return gpuNvmlSnapshot;
	}

	private void ReadBattery()
	{
		string footerText;
		try
		{
			footerText = BatteryService.Read().FooterText;
		}
		catch (Exception ex)
		{
			Diag.Silent("ReadBattery", ex);
			return;
		}
		lock (_l)
		{
			_battery = footerText;
		}
	}

	private void Run()
	{
		try
		{
			DriverBootstrap.EnsureInstalled();
		}
		catch (Exception ex)
		{
			Diag.Log("Driver", "Warn", "Cài driver cảm biến lỗi: " + Diag.Reason(ex), ex);
		}
		InitLhm();
		Native.GetSystemTimes(out var idle, out var kernel, out var user);
		long num = idle;
		long num2 = kernel;
		long num3 = user;
		int num4 = 0;
		int num5 = 0;
		int num6 = 0;
		int num7 = 0;
		try
		{
			num7 = (int)(Wmi.First("Win32_Processor", "root\\cimv2", null, "Sensor")?.L("MaxClockSpeed") ?? 0);
		}
		catch (Exception ex2)
		{
			Diag.Log("Sensor", "Warn", "Không đọc được xung cơ bản: " + ex2.Message, ex2);
		}
		_baseMhz = num7;
		while (!_stop.IsSet)
		{
			try
			{
				if (_reinitReq)
				{
					_reinitReq = false;
					try
					{
						_pc?.Close();
					}
					catch (Exception ex3)
					{
						Diag.Log("LibreHardwareMonitor", "Warn", "Close trước khi nạp lại lỗi: " + Diag.Reason(ex3), ex3);
					}
					_pc = null;
					_fail.Clear();
					_failAt.Clear();
					_lastUpd.Clear();
					num4 = 0;
					_nativeTemps = new List<SensorReading>();
					_nativeClock = new List<SensorReading>();
					_nativeTickInit = true;
					InitLhm();
					_ticksSinceReload = 0;
				}
				if (_resetReq)
				{
					_resetReq = false;
					_acc.Clear();
				}
				TaskCompletionSource<bool> taskCompletionSource = Interlocked.Exchange(ref _storageTcs, null);
				if (taskCompletionSource != null)
				{
					DoStorageRefresh();
					taskCompletionSource.TrySetResult(result: true);
				}
				List<SensorReading> list = new List<SensorReading>();
				_auxBuild = new List<AuxSensor>();
				if (_pc != null)
				{
					foreach (IHardware item in _pc.Hardware)
					{
						ReadHw(item, list);
					}
				}
				AppendBattery(list);
				ApplyGpuSanity(list);
				EvaluateFallback(list, num4);
				if (IsNativeFallbackMode)
				{
					AddNative(list, num4);
				}
				if (!list.Any((SensorReading x) => x.Kind == SensorKind.Fan && x.Value > 0.0))
				{
					AddFallbackFans(list, num4);
				}
				NvGpuFan gpuFan = ((LaptopFanService.PickCpuFan(list) == null) ? LaptopFanService.ReadGpuFanFallback() : null);
				list.RemoveAll((SensorReading r) => r == null || !SensorSanity.Plausible(r.Kind, r.Value, r.Name));
				long tickCount = Environment.TickCount64;
				foreach (SensorReading item2 in list)
				{
					if (item2.NeedsAdmin)
					{
						item2.Min = (item2.Max = (item2.Avg = double.NaN));
						continue;
					}
					if (!_acc.TryGetValue(item2.Key, out var value))
					{
						value = (_acc[item2.Key] = new Acc());
					}
					double num8 = SensorSanity.AvgWeightMs(tickCount, value.LastMs);
					value.LastMs = tickCount;
					value.N++;
					value.Sum += item2.Value * num8;
					value.Weight += num8;
					if (item2.Value < value.Min)
					{
						value.Min = item2.Value;
					}
					if (item2.Value > value.Max)
					{
						value.Max = item2.Value;
					}
					item2.Min = value.Min;
					item2.Max = value.Max;
					item2.Avg = ((value.Weight > 0.0) ? (value.Sum / value.Weight) : item2.Value);
				}
				Native.GetSystemTimes(out var idle2, out var kernel2, out var user2);
				long num9 = idle2 - num;
				long num10 = kernel2 - num2;
				long num11 = user2 - num3;
				num = idle2;
				num2 = kernel2;
				num3 = user2;
				double num12 = num10 + num11;
				double num13 = ((num12 > 0.0) ? Math.Max(0.0, Math.Min(100.0, (num12 - (double)num9) * 100.0 / num12)) : 0.0);
				bool flag = false;
				string throttleWhy = "";
				SensorReading sensorReading = list.FirstOrDefault((SensorReading x) => x.Kind == SensorKind.Temperature && x.HardwareType == "Cpu" && x.Name.IndexOf("Distance to TjMax", StringComparison.OrdinalIgnoreCase) >= 0 && x.Value <= 2.0);
				if (sensorReading != null)
				{
					flag = true;
					throttleWhy = sensorReading.Name + " = " + sensorReading.Value.ToString("F0") + " °C";
				}
				else
				{
					SensorReading sensorReading2 = list.Where((SensorReading x) => x.Kind == SensorKind.Temperature && x.HardwareType == "Cpu" && x.Name.IndexOf("Distance", StringComparison.OrdinalIgnoreCase) < 0 && x.Value >= 99.0).FirstOrDefault();
					if (sensorReading2 != null)
					{
						flag = true;
						throttleWhy = sensorReading2.Name + " = " + sensorReading2.Value.ToString("F0") + " °C";
					}
				}
				if (!flag && num7 > 0 && num13 >= 90.0)
				{
					double num14 = (from x in list
						where x.Kind == SensorKind.Clock && x.HardwareType == "Cpu" && SensorSanity.IsCpuCoreClockName(x.Name) && x.Name.IndexOf("Bus", StringComparison.OrdinalIgnoreCase) < 0
						select x.Value).DefaultIfEmpty(0.0).Max();
					if (num14 > 0.0 && num14 < (double)num7 * 0.85)
					{
						if (++num6 >= 3)
						{
							flag = true;
							throttleWhy = $"xung cao nhất {num14:F0} MHz < 85% xung cơ bản {num7} MHz (giới hạn công suất/nhiệt)";
						}
					}
					else
					{
						num6 = 0;
					}
				}
				else if (num13 < 90.0)
				{
					num6 = 0;
				}
				List<StorageSmart> list2 = CaptureStorage();
				lock (_l)
				{
					_latest = list.ToArray();
					_auxSensors = _auxBuild.ToArray();
					_cpuLoad = num13;
					_throttle = flag;
					_throttleWhy = throttleWhy;
					_gpuFan = gpuFan;
					_storage = list2.ToArray();
				}
				_sampled.Set();
				if (_ticksSinceReload >= 0 && ++_ticksSinceReload >= 3)
				{
					_ticksSinceReload = -1;
					TaskCompletionSource<bool> reloadTcs;
					lock (_l)
					{
						reloadTcs = _reloadTcs;
					}
					reloadTcs?.TrySetResult(result: true);
				}
				NotifySensorStateChanged();
				if (!_autoReloadTried && num4 == 8 && !HasLhmCpuTemperatureSensor && Native.IsAdmin())
				{
					_autoReloadTried = true;
					string text = DriverBootstrap.EnsureServiceRunning();
					if (DriverBootstrap.IsServiceRunning())
					{
						Diag.Log("Sensor", "Info", "Tự động nạp lại cảm biến (hot-reload) vì dịch vụ PawnIO đang chạy nhưng LHM chưa có nhiệt độ CPU. " + text);
						_reinitReq = true;
					}
				}
				if (num4 % 2 == 0)
				{
					ReadBattery();
				}
				num5 = 0;
			}
			catch (Exception ex4)
			{
				num5++;
				Diag.Log("SensorWorker", "Warn", "Vòng đọc lỗi: " + Diag.Reason(ex4), ex4);
				if (num5 >= 3)
				{
					_stop.Wait(3000);
					continue;
				}
			}
			num4++;
			_stop.Wait(Volatile.Read(in _interval));
		}
		try
		{
			_pc?.Close();
		}
		catch (Exception ex5)
		{
			Diag.Log("LibreHardwareMonitor", "Warn", "Close lỗi: " + Diag.Reason(ex5), ex5);
		}
	}

	private static SensorReading Clone(SensorReading x)
	{
		return new SensorReading
		{
			Key = x.Key,
			Kind = x.Kind,
			Hardware = x.Hardware,
			HardwareType = x.HardwareType,
			Name = x.Name,
			Value = x.Value,
			Min = x.Min,
			Max = x.Max,
			Avg = x.Avg,
			NeedsAdmin = x.NeedsAdmin
		};
	}
}
