using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace SysInfoWpf.Services;

public static class SystemMetricService
{
	private sealed class Counters : IDisposable
	{
		public PerformanceCounter Utility;

		public PerformanceCounter Perf;

		public long PrevIdle;

		public long PrevKernel;

		public long PrevUser;

		public bool HaveBaseline;

		public double LastLoad;

		public void Dispose()
		{
			try
			{
				Utility?.Dispose();
			}
			catch (Exception ex)
			{
				Diag.Silent("SystemMetricService.Catch", ex);
			}
			try
			{
				Perf?.Dispose();
			}
			catch (Exception ex2)
			{
				Diag.Silent("SystemMetricService.Catch", ex2);
			}
		}
	}

	private const int PeriodMs = 1000;

	private static volatile bool _powerSaving;

	private static readonly object _gate = new object();

	private static CancellationTokenSource _cts;

	private static volatile bool _active = true;

	private static volatile bool _pinned;

	private static volatile SystemMetricsSnapshot _snap = SystemMetricsSnapshot.Empty;

	private static double _baseClockGhz;

	private static bool _baseFromCaller;

	private static volatile bool _shutdown;

	public static double CurrentCpuLoad => _snap.CpuLoadPercent;

	public static double CurrentCpuClockGhz => _snap.CpuClockGhz;

	public static bool IsDualGpu => _snap.Gpus.Length >= 2;

	public static string Gpu1Name
	{
		get
		{
			if (_snap.Gpus.Length == 0)
			{
				return "";
			}
			return _snap.Gpus[0].Name;
		}
	}

	public static double Gpu1Load
	{
		get
		{
			if (_snap.Gpus.Length == 0)
			{
				return 0.0;
			}
			return _snap.Gpus[0].LoadPercent;
		}
	}

	public static string Gpu2Name
	{
		get
		{
			if (_snap.Gpus.Length <= 1)
			{
				return "";
			}
			return _snap.Gpus[1].Name;
		}
	}

	public static double Gpu2Load
	{
		get
		{
			if (_snap.Gpus.Length <= 1)
			{
				return 0.0;
			}
			return _snap.Gpus[1].LoadPercent;
		}
	}

	public static bool Gpu2IsAsleep
	{
		get
		{
			if (_snap.Gpus.Length > 1)
			{
				return _snap.Gpus[1].LoadPercent < 0.5;
			}
			return false;
		}
	}

	public static event Action Updated;

	public static void SetPowerSaving(bool enabled)
	{
		_powerSaving = enabled;
	}

	public static void Start(double baseClockGhz = 0.0)
	{
		StartMonitoring(baseClockGhz);
	}

	public static void Initialize(double baseClockGhz = 0.0)
	{
		StartMonitoring(baseClockGhz);
	}

	public static void Shutdown()
	{
		_shutdown = true;
		StopMonitoring();
	}

	public static void StartMonitoring(double baseClockGhz = 0.0)
	{
		lock (_gate)
		{
			if (_cts == null && !_shutdown)
			{
				if (baseClockGhz > 0.0)
				{
					_baseClockGhz = baseClockGhz;
					_baseFromCaller = true;
				}
				_cts = new CancellationTokenSource();
				CancellationToken token = _cts.Token;
				Thread thread = new Thread(() =>
				{
					Worker(token);
				});
				thread.IsBackground = true;
				thread.Name = "SystemMetric";
				thread.Priority = ThreadPriority.AboveNormal;
				thread.Start();
			}
		}
	}

	public static void StopMonitoring()
	{
		lock (_gate)
		{
			_cts?.Cancel();
			_cts = null;
		}
	}

	public static void Pin()
	{
		_pinned = true;
		_active = true;
		StartMonitoring();
	}

	public static void SetActive(bool active)
	{
		_active = active || _pinned;
		if (_active)
		{
			StartMonitoring();
		}
	}

	public static SystemMetricsSnapshot GetSnapshot()
	{
		StartMonitoring();
		return _snap;
	}

	public static SystemMetricsSnapshot PeekSnapshot()
	{
		return _snap;
	}

	public static double GetGpuUtilization(string gpuIdentifier = "")
	{
		GpuLoadInfo[] gpus = GetSnapshot().Gpus;
		if (gpus.Length == 0)
		{
			return 0.0;
		}
		if (!string.IsNullOrWhiteSpace(gpuIdentifier))
		{
			GpuLoadInfo gpuLoadInfo = gpus.FirstOrDefault((GpuLoadInfo x) => x.Name.IndexOf(gpuIdentifier, StringComparison.OrdinalIgnoreCase) >= 0);
			if (gpuLoadInfo != null)
			{
				return Math.Round(gpuLoadInfo.LoadPercent, 0);
			}
		}
		return Math.Round(gpus.Max((GpuLoadInfo x) => x.LoadPercent), 0);
	}

	public static string ShortGpuName(string name)
	{
		string input = Regex.Replace(name ?? "", "\\((R|TM|tm|r)\\)|\\bNVIDIA\\b|\\bGeForce\\b|\\bGraphics\\b|\\bLaptop GPU\\b|\\bwith Max-Q Design\\b|\\bAMD\\b|\\bSeries\\b", " ", RegexOptions.IgnoreCase);
		input = Regex.Replace(input, "\\s+", " ").Trim();
		if (Regex.IsMatch(name ?? "", "Intel", RegexOptions.IgnoreCase) && !input.StartsWith("Intel", StringComparison.OrdinalIgnoreCase))
		{
			input = "Intel " + input;
		}
		string text;
		if (input.Length <= 0)
		{
			text = name;
			if (text == null)
			{
				return "";
			}
		}
		else
		{
			text = input;
		}
		return text;
	}

	private static void Worker(CancellationToken ct)
	{
		using Counters counters = new Counters();
		try
		{
			Init(counters);
		}
		catch (Exception ex)
		{
			Diag.Log("CPU", "Warn", "Khởi tạo bộ đếm CPU lỗi: " + Diag.Reason(ex), ex);
		}
		counters.HaveBaseline = Native.GetSystemTimes(out counters.PrevIdle, out counters.PrevKernel, out counters.PrevUser);
		try
		{
			using PeriodicTimer periodicTimer = new PeriodicTimer(TimeSpan.FromMilliseconds(1000L));
			int num = 0;
			while (!ct.IsCancellationRequested && periodicTimer.WaitForNextTickAsync(ct).AsTask().GetAwaiter()
				.GetResult())
			{
				if (_powerSaving && ++num % 3 != 0)
				{
					continue;
				}
				if (!_powerSaving)
				{
					num = 0;
				}
				if (!_active)
				{
					counters.HaveBaseline = false;
					continue;
				}
				try
				{
					Sample(counters);
				}
				catch (Exception ex2)
				{
					Diag.Silent("SystemMetric.Sample", ex2);
				}
				try
				{
					Updated?.Invoke();
				}
				catch (Exception ex3)
				{
					Diag.Silent("SystemMetric.Updated", ex3);
				}
			}
		}
		catch (OperationCanceledException ex4)
		{
			Diag.Silent("SystemMetricService.Catch", ex4);
		}
		catch (Exception ex5)
		{
			Diag.Silent("SystemMetric.Loop", ex5);
		}
	}

	private static void Init(Counters c)
	{
		try
		{
			c.Utility = new PerformanceCounter("Processor Information", "% Processor Utility", "_Total");
			c.Utility.NextValue();
		}
		catch (Exception ex)
		{
			c.Utility = null;
			Diag.Silent("SystemMetric.UtilityCounter", ex);
		}
		c.Perf = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total");
		c.Perf.NextValue();
		if (_baseFromCaller)
		{
			return;
		}
		double num = 0.0;
		try
		{
			using PerformanceCounter performanceCounter = new PerformanceCounter("Processor Information", "Processor Frequency", "_Total");
			num = performanceCounter.NextValue();
		}
		catch (Exception ex2)
		{
			Diag.Silent("SystemMetricService.Catch", ex2);
		}
		if (num < 400.0 || num > 9000.0)
		{
			try
			{
				num = Wmi.First("Win32_Processor", "root\\cimv2", null, "Sensor", "MaxClockSpeed")?.D("MaxClockSpeed") ?? 0.0;
			}
			catch (Exception ex3)
			{
				Diag.Silent("SystemMetric.BaseClock", ex3);
			}
		}
		if (num >= 400.0 && num <= 9000.0)
		{
			_baseClockGhz = num / 1000.0;
		}
	}

	private static void Sample(Counters c)
	{
		SystemMetricsSnapshot systemMetricsSnapshot = new SystemMetricsSnapshot();
		bool flag = false;
		if (c.Utility != null)
		{
			try
			{
				c.LastLoad = Math.Min(100.0, Math.Max(0.0, c.Utility.NextValue()));
				flag = true;
			}
			catch (Exception ex)
			{
				c.Utility = null;
				Diag.Silent("SystemMetric.Utility", ex);
			}
		}
		if (Native.GetSystemTimes(out var idle, out var kernel, out var user))
		{
			if (!flag && c.HaveBaseline)
			{
				long num = idle - c.PrevIdle;
				long num2 = kernel - c.PrevKernel + (user - c.PrevUser);
				if (num2 > 0)
				{
					c.LastLoad = Math.Min(100.0, Math.Max(0.0, (double)(num2 - num) * 100.0 / (double)num2));
					flag = true;
				}
			}
			c.PrevIdle = idle;
			c.PrevKernel = kernel;
			c.PrevUser = user;
			c.HaveBaseline = true;
		}
		systemMetricsSnapshot.CpuLoadPercent = c.LastLoad;
		systemMetricsSnapshot.CpuReady = flag;
		if (c.Perf != null)
		{
			try
			{
				double num3 = c.Perf.NextValue();
				if (_baseClockGhz > 0.0)
				{
					systemMetricsSnapshot.CpuClockGhz = Math.Round(_baseClockGhz * (num3 / 100.0), 2);
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("SystemMetric.Clock", ex2);
			}
		}
		ReadGpus(systemMetricsSnapshot);
		systemMetricsSnapshot.TakenAtMs = Environment.TickCount64;
		_snap = systemMetricsSnapshot;
	}

	private static void ReadGpus(SystemMetricsSnapshot snap)
	{
		SensorService sensors = App.Sensors;
		if (sensors == null || !sensors.EngineReady)
		{
			return;
		}
		SensorReading[] latest = sensors.Latest;
		if (latest == null || latest.Length == 0)
		{
			return;
		}
		Dictionary<string, List<SensorReading>> dictionary = new Dictionary<string, List<SensorReading>>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		SensorReading[] array = latest;
		foreach (SensorReading sensorReading in array)
		{
			if (sensorReading.HardwareType != null && sensorReading.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase))
			{
				string key = (string.IsNullOrWhiteSpace(sensorReading.Hardware) ? sensorReading.HardwareType : sensorReading.Hardware);
				if (!dictionary.TryGetValue(key, out var value))
				{
					value = (dictionary[key] = new List<SensorReading>());
					dictionary2[key] = sensorReading.HardwareType;
				}
				if (sensorReading.Kind == SensorKind.Load)
				{
					value.Add(sensorReading);
				}
			}
		}
		List<GpuLoadInfo> list2 = new List<GpuLoadInfo>();
		foreach (KeyValuePair<string, List<SensorReading>> item in dictionary)
		{
			double val = (item.Value.FirstOrDefault((SensorReading r) => string.Equals(r.Name, "GPU Core", StringComparison.OrdinalIgnoreCase)) ?? item.Value.FirstOrDefault((SensorReading r) => string.Equals(r.Name, "D3D 3D", StringComparison.OrdinalIgnoreCase)))?.Value ?? ((item.Value.Count > 0) ? item.Value.Max((SensorReading r) => r.Value) : 0.0);
			bool flag = dictionary2[item.Key].IndexOf("Nvidia", StringComparison.OrdinalIgnoreCase) < 0 && LooksIntegrated(item.Key);
			list2.Add(new GpuLoadInfo
			{
				Name = item.Key.Trim(),
				Integrated = flag,
				Discrete = !flag,
				LoadPercent = Math.Min(100.0, Math.Max(0.0, val))
			});
		}
		if (list2.Count == 2 && list2[0].Integrated == list2[1].Integrated)
		{
			int num = ((!LooksIntegrated(list2[0].Name) && LooksIntegrated(list2[1].Name)) ? 1 : 0);
			for (int num2 = 0; num2 < 2; num2++)
			{
				list2[num2].Integrated = num2 == num;
				list2[num2].Discrete = num2 != num;
			}
		}
		snap.Gpus = list2.OrderBy((GpuLoadInfo x) => (!x.Integrated) ? 1 : 0).ThenBy((GpuLoadInfo x) => x.Name, StringComparer.OrdinalIgnoreCase).ToArray();
		snap.GpuReady = true;
	}

	private static bool LooksIntegrated(string name)
	{
		string text = (name ?? "").ToLowerInvariant();
		if (text.Contains("nvidia") || text.Contains("geforce") || text.Contains("quadro") || text.Contains("rtx") || text.Contains("gtx") || text.Contains("tesla"))
		{
			return false;
		}
		if (text.Contains("intel"))
		{
			return !Regex.IsMatch(text, "arc\\W*(\\(tm\\)\\W*)?(pro\\W*)?[ab]\\d{2,3}");
		}
		if (text.Contains("radeon") || text.Contains("amd"))
		{
			if (Regex.IsMatch(text, "\\brx\\b|\\bpro\\b|\\bwx\\b|\\bfirepro\\b"))
			{
				return false;
			}
			return Regex.IsMatch(text, "\\d{3}m\\b|graphics|vega|\\bhd\\b");
		}
		return false;
	}
}
