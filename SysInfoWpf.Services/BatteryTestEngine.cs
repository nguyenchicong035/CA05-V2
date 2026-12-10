using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using SysInfo.Services;

namespace SysInfoWpf.Services;

public sealed class BatteryTestEngine : IDisposable
{
	public const int WarnDropPercent = 2;

	public const int WarnFastSeconds = 15;

	public const string WarnTag = "[CẢNH BÁO SỤT PIN]";

	private const int MeasureIntervalMs = 500;

	private const int CycleMs = 100;

	private const uint ES_CONTINUOUS = 2147483648u;

	private const uint ES_SYSTEM_REQUIRED = 1u;

	private const uint ES_DISPLAY_REQUIRED = 2u;

	private readonly object _sync = new object();

	private volatile bool _running;

	private volatile bool _loadRun;

	private volatile bool _loadEnabled;

	private volatile int _load = 40;

	private volatile string _etaString = "Đang tính...";

	private volatile string _drainString = "";

	private volatile string _statusText = "Sẵn sàng";

	private volatile bool _wasOnAc;

	private volatile bool _keepAwake;

	private volatile bool _chime = true;

	private volatile int _stopAt = 20;

	private volatile string _progressString = "";

	private int _chargeFirstIndex;

	public const string ChargingText = "[Đang sạc: đo tốc độ nạp]";

	public const string FullChargedText = "Đã sạc đầy 100%";

	private double _measured = -1.0;

	private double _sink;

	private const double CpuOverheatC = 95.0;

	private const double BatteryOverheatC = 55.0;

	private const double VoltageSagRatio = 0.08;

	private const double LowCellVolt = 3.2;

	private const int MaxLogPoints = 100000;

	private volatile int _profile = -1;

	private volatile int _profileTarget = -1;

	private volatile int _cycleMs = 100;

	private bool _loadByProfile;

	private Stopwatch _profClock = new Stopwatch();

	private Thread _profileThread;

	private IDisposable _gpuHandle;

	private int _gpuPct;

	private long _gpuGen;

	private bool _gpuWarned;

	private readonly List<BatteryLogPoint> _log = new List<BatteryLogPoint>();

	private StreamWriter _logWriter;

	private int _logUnflushed;

	private readonly Dictionary<BatteryAlertKind, DateTime> _alertAt = new Dictionary<BatteryAlertKind, DateTime>();

	private readonly Queue<KeyValuePair<DateTime, int>> _voltWin = new Queue<KeyValuePair<DateTime, int>>();

	private readonly Queue<double> _rateWin = new Queue<double>();

	private readonly List<DateTime> _warnTimes = new List<DateTime>();

	private int _peakVoltMV;

	private CancellationTokenSource _cts;

	private Stopwatch _clock;

	private Thread[] _workers;

	private Thread _ctlThread;

	private CancellationTokenSource _loadCts;

	private Thread _awakeThread;

	private ManualResetEventSlim _awakeStop;

	private bool _timerRaised;

	private int _lastPercent;

	private int _dropTotal;

	private int _lastVoltMV;

	private DateTime _stepStart;

	private DateTime _startTime;

	private bool _firstStep;

	private readonly List<BatteryStepInfo> _steps = new List<BatteryStepInfo>();

	private readonly List<string> _events = new List<string>();

	private string _sessionId = Guid.NewGuid().ToString("N");

	private readonly List<CrashRecoveryPoint> _recPoints = new List<CrashRecoveryPoint>();

	public const int RampSeconds = 60;

	private readonly Stopwatch _rampClock = new Stopwatch();

	private static readonly string[] ProfileIcons = new string[5] { "☕", "\ud83d\udcbc", "\ud83c\udfac", "\ud83c\udfa8", "\ud83c\udfae" };

	public string SessionId => _sessionId;

	public bool IsRunning => _running;

	public BatteryTestProfile? ActiveProfile
	{
		get
		{
			if (_profile < 0)
			{
				return null;
			}
			return (BatteryTestProfile)_profile;
		}
	}

	public string LogFilePath { get; private set; }

	public Func<int, IDisposable> GpuLoadStarter { get; set; }

	public string EstimatedFinishString => _etaString;

	public string DrainRateString => _drainString;

	public string StatusText => _statusText;

	public bool IsCharging { get; private set; }

	public int StartChargePercent { get; private set; } = -1;

	public int RemainingPercent { get; private set; }

	public DateTime FinishTime { get; private set; }

	public string EstimatedFinishLabel
	{
		get
		{
			if (!IsCharging)
			{
				return $"Dự kiến chạm mốc {_stopAt}%: ";
			}
			return "Dự kiến sạc đầy (100%): ";
		}
	}

	public string BatteryProgressString => _progressString;

	public PostTestAction PostAction { get; set; }

	public int TargetPercent
	{
		get
		{
			return _stopAt;
		}
		set
		{
			int num = Math.Max(0, Math.Min(99, value));
			lock (_sync)
			{
				if (_stopAt == num)
				{
					return;
				}
				_stopAt = num;
				if (_running)
				{
					_events.Add($"{DateTime.Now:HH:mm:ss} - Đổi mốc dừng thành {num}%.");
					if (!_wasOnAc && _lastPercent >= 0)
					{
						RefreshEta(new BatteryTickInfo(), _lastPercent);
					}
				}
			}
		}
	}

	public bool IsCpuStressEnabled
	{
		get
		{
			return _loadEnabled;
		}
		set
		{
			SetCpuLoadEnabledAsync(value);
		}
	}

	public bool KeepAwake
	{
		get
		{
			return _keepAwake;
		}
		set
		{
			SetKeepAwakeAsync(value);
		}
	}

	public bool PlayChimeOnComplete
	{
		get
		{
			return _chime;
		}
		set
		{
			_chime = value;
		}
	}

	public bool CpuLoadEnabled => _loadEnabled;

	public string DeviceName { get; private set; } = "";

	public int StartPercent { get; private set; } = -1;

	public TimeSpan Elapsed => _clock?.Elapsed ?? TimeSpan.Zero;

	public double MeasuredCpuPercent => _measured;

	public int CpuLoadPercent
	{
		get
		{
			return _load;
		}
		set
		{
			_load = Math.Max(10, Math.Min(100, value));
		}
	}

	public event Action<BatteryTickInfo> Tick;

	public event Action<BatteryStepInfo> StepCompleted;

	public event Action<BatteryStopReason, string> Stopped;

	public event Action<string> Notice;

	public event Action<string, PostTestAction> OnAutoStopped;

	public event Action<BatteryAlertInfo> Alert;

	public event Action<BatteryLogPoint> LogPointRecorded;

	[DllImport("kernel32.dll")]
	private static extern uint SetThreadExecutionState(uint esFlags);

	[DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
	public static extern uint TimeBeginPeriod(uint uMilliseconds);

	[DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
	public static extern uint TimeEndPeriod(uint uMilliseconds);

	public BatteryTestEngine()
	{
		GpuLoadStarter = (int pct) => NativeGpuLoad.Start(pct, (_profile >= 0) ? new BatteryTestProfile?((BatteryTestProfile)_profile) : ((BatteryTestProfile?)null));
	}

	private int EffectiveTarget()
	{
		if (_profileTarget < 0)
		{
			return _load;
		}
		return _profileTarget;
	}

	public Task<string> StartAsync(BatteryTestOptions opt)
	{
		return Task.Run(() =>
		{
			if (opt == null)
			{
				opt = new BatteryTestOptions();
			}
			lock (_sync)
			{
				if (_running)
				{
					return "Phiên test đang chạy.";
				}
				BatterySnapshot batterySnapshot;
				try
				{
					batterySnapshot = BatteryService.Read(refreshStatic: true);
				}
				catch (Exception ex)
				{
					return "Không đọc được pin: " + Diag.Reason(ex);
				}
				if (!batterySnapshot.HasBattery)
				{
					return "Không phát hiện pin trên máy này.";
				}
				if (batterySnapshot.Percent < 0)
				{
					return "Pin không báo mức %, không thể đo theo từng nấc.";
				}
				bool flag = batterySnapshot.OnAc || batterySnapshot.Charging;
				if (!flag && batterySnapshot.Percent <= opt.StopAtPercent)
				{
					return "Mức pin hiện tại (" + batterySnapshot.Percent + "%) đã bằng hoặc thấp hơn mốc dừng (" + opt.StopAtPercent + "%).";
				}
				_load = Math.Max(10, Math.Min(100, opt.CpuLoadPercent));
				_stopAt = Math.Max(0, Math.Min(99, opt.StopAtPercent));
				_keepAwake = opt.KeepAwake;
				_chime = opt.PlayChimeOnComplete;
				_etaString = "Đang tính...";
				_drainString = "";
				_statusText = (flag ? "[Đang sạc: đo tốc độ nạp]" : "Đang chạy");
				_profile = (int)(opt.Profile.HasValue ? opt.Profile.Value : ((BatteryTestProfile)(-1)));
				_profileTarget = -1;
				_cycleMs = 100;
				_loadByProfile = _profile > 0 && !opt.CpuLoadEnabled;
				_profClock.Restart();
				_loadEnabled = opt.CpuLoadEnabled || _profile > 0;
				_log.Clear();
				_alertAt.Clear();
				_voltWin.Clear();
				_rateWin.Clear();
				_warnTimes.Clear();
				_peakVoltMV = 0;
				_gpuWarned = false;
				DeviceName = ReadDeviceName();
				StartPercent = batterySnapshot.Percent;
				_lastPercent = batterySnapshot.Percent;
				_lastVoltMV = batterySnapshot.VoltageMV;
				_startTime = DateTime.Now;
				_stepStart = _startTime;
				_firstStep = true;
				_wasOnAc = flag;
				IsCharging = flag;
				StartChargePercent = (flag ? batterySnapshot.Percent : (-1));
				_chargeFirstIndex = 0;
				RemainingPercent = (flag ? Math.Max(0, 100 - batterySnapshot.Percent) : Math.Max(0, batterySnapshot.Percent - _stopAt));
				FinishTime = DateTime.MinValue;
				_progressString = (flag ? "Đã nạp: +0%" : "Đã xả: 0%");
				_dropTotal = 0;
				_steps.Clear();
				_events.Clear();
				_sessionId = Guid.NewGuid().ToString("N");
				_recPoints.Clear();
				_recPoints.Add(new CrashRecoveryPoint
				{
					ElapsedSec = 0.0,
					Percent = batterySnapshot.Percent
				});
				_measured = -1.0;
				_clock = Stopwatch.StartNew();
				_cts = new CancellationTokenSource();
				OpenLog();
				if (_profile >= 0)
				{
					_events.Add($"{DateTime.Now:HH:mm:ss} - Chạy profile: {LanguageManager.Get(BatteryProfiles.Get((BatteryTestProfile)_profile).NameKey, "vi")}.");
				}
				_running = true;
				if (_loadEnabled)
				{
					StartLoad();
				}
				if (opt.KeepAwake)
				{
					StartKeepAwake();
				}
				CancellationToken token = _cts.Token;
				Task.Run(() => MonitorAsync(token));
			}
			return (string)null;
		});
	}

	public Task SetCpuLoadEnabledAsync(bool on)
	{
		return Task.Run(() =>
		{
			lock (_sync)
			{
				_loadEnabled = on;
				if (_running)
				{
					DateTime now = DateTime.Now;
					if (on && !_loadRun)
					{
						StartLoad();
						_events.Add($"{now:HH:mm:ss} - Bật tải CPU (mục tiêu {_load}%).");
					}
					else if (!on && _loadRun)
					{
						StopLoad();
						_measured = -1.0;
						_events.Add($"{now:HH:mm:ss} - Tắt tải CPU.");
					}
				}
			}
		});
	}

	public Task SetProfileAsync(BatteryTestProfile? p)
	{
		return Task.Run(() =>
		{
			lock (_sync)
			{
				_profile = (int)(p.HasValue ? p.Value : ((BatteryTestProfile)(-1)));
				_profClock.Restart();
				if (_running)
				{
					if (p.HasValue && p.Value != BatteryTestProfile.PassiveDefault)
					{
						if (!_loadEnabled)
						{
							_loadByProfile = true;
							_loadEnabled = true;
						}
						if (!_loadRun)
						{
							StartLoad();
						}
						_events.Add($"{DateTime.Now:HH:mm:ss} - Đổi profile: {LanguageManager.Get(BatteryProfiles.Get(p.Value).NameKey, "vi")}.");
					}
					else
					{
						_profileTarget = -1;
						_cycleMs = 100;
						if (_loadByProfile)
						{
							_loadByProfile = false;
							_loadEnabled = false;
							if (_loadRun)
							{
								StopLoad();
								_measured = -1.0;
							}
						}
						_events.Add($"{DateTime.Now:HH:mm:ss} - " + (p.HasValue ? ("Đổi profile: " + LanguageManager.Get(BatteryProfiles.Get(p.Value).NameKey, "vi") + ".") : "Tắt profile tải."));
					}
					WriteCrashRecovery();
				}
			}
		});
	}

	public Task SwitchProfileLive(BatteryTestProfile newProfile)
	{
		return SetProfileAsync(newProfile);
	}

	public void UpdateTargetPercentLive(int newTargetPercent)
	{
		TargetPercent = newTargetPercent;
		lock (_sync)
		{
			if (_running)
			{
				WriteCrashRecovery();
			}
		}
	}

	public Task SetKeepAwakeAsync(bool on)
	{
		return Task.Run(() =>
		{
			lock (_sync)
			{
				_keepAwake = on;
				if (_running)
				{
					if (on && _awakeThread == null)
					{
						StartKeepAwake();
					}
					else if (!on)
					{
						StopKeepAwake();
					}
					_events.Add($"{DateTime.Now:HH:mm:ss} - {(on ? "Bật" : "Tắt")} chống ngủ máy.");
				}
			}
		});
	}

	public Task StopAsync()
	{
		return Task.Run(() =>
		{
			StopInternal(BatteryStopReason.User, null);
		});
	}

	public void Dispose()
	{
		StopInternal(BatteryStopReason.User, null);
	}

	private void StopInternal(BatteryStopReason reason, string detail)
	{
		string arg = null;
		lock (_sync)
		{
			if (!_running)
			{
				return;
			}
			_running = false;
			try
			{
				_cts?.Cancel();
			}
			catch (Exception ex)
			{
				Diag.Silent("BatteryTestEngine.Catch", ex);
			}
			_clock?.Stop();
			bool isCharging = IsCharging;
			_wasOnAc = false;
			IsCharging = false;
			bool flag = (reason == BatteryStopReason.TargetReached) & isCharging;
			_statusText = (flag ? "Đã sạc đầy 100%" : "Đã dừng");
			StopLoad();
			StopKeepAwake();
			string why;
			if (reason != BatteryStopReason.User)
			{
				if (flag)
				{
					why = "Đã sạc đầy 100%";
				}
				else
				{
					why = ((reason == BatteryStopReason.TargetReached) ? ("Đạt mốc dừng " + _stopAt + "%") : ("Lỗi: " + detail));
				}
			}
			else
			{
				why = "Người dùng bấm Dừng Test";
			}
			if (reason == BatteryStopReason.TargetReached)
			{
				arg = (isCharging ? "Pin đã sạc đầy 100%!" : $"Đã đạt mốc dừng xả pin ({_stopAt}%)!");
			}
			CloseLog();
			FinalizeSession(reason, why, isCharging);
		}
		Stopped?.Invoke(reason, detail);
		if (reason != BatteryStopReason.TargetReached)
		{
			return;
		}
		if (_chime)
		{
			try
			{
				SoundNotifier.PlayCompletionChimeAsync();
			}
			catch (Exception ex2)
			{
				Diag.Silent("BatteryTest.Chime", ex2);
			}
		}
		try
		{
			OnAutoStopped?.Invoke(arg, PostAction);
		}
		catch (Exception ex3)
		{
			Diag.Silent("BatteryTest.OnAutoStopped", ex3);
		}
	}

	private async Task MonitorAsync(CancellationToken ct)
	{
		try
		{
			using PeriodicTimer timer = new PeriodicTimer(TimeSpan.FromSeconds(1L));
			while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(continueOnCapturedContext: false))
			{
				try
				{
					Step();
				}
				catch (Exception ex)
				{
					Diag.Log("BatteryTest", "Warn", "Lỗi một nhịp đo (bỏ qua, test vẫn chạy): " + Diag.Reason(ex), ex);
				}
			}
		}
		catch (OperationCanceledException ex2)
		{
			Diag.Silent("BatteryTestEngine.Catch", ex2);
		}
		catch (Exception ex3)
		{
			Diag.Log("BatteryTest", "Error", "Vòng đo dừng bất thường: " + Diag.Reason(ex3), ex3);
			StopInternal(BatteryStopReason.Error, Diag.Reason(ex3));
		}
	}

	private void Step()
	{
		BatterySnapshot batterySnapshot = BatteryService.Read();
		double num = ReadCpuTemp();
		double num2 = ReadBatteryTemp();
		List<BatteryAlertInfo> list = new List<BatteryAlertInfo>();
		BatteryStepInfo batteryStepInfo = null;
		string text = null;
		bool flag = false;
		bool flag2 = false;
		BatteryLogPoint batteryLogPoint = null;
		BatteryTickInfo batteryTickInfo;
		lock (_sync)
		{
			if (!_running)
			{
				return;
			}
			int percent = batterySnapshot.Percent;
			if (batterySnapshot.VoltageMV > 0)
			{
				_lastVoltMV = batterySnapshot.VoltageMV;
			}
			batteryTickInfo = new BatteryTickInfo
			{
				Elapsed = _clock.Elapsed,
				StartPercent = StartPercent,
				Percent = percent,
				VoltageMV = batterySnapshot.VoltageMV,
				RateMW = batterySnapshot.RateMW,
				RateKnown = batterySnapshot.RateKnown,
				OnAc = batterySnapshot.OnAc,
				Charging = batterySnapshot.Charging,
				HasBattery = batterySnapshot.HasBattery,
				CpuActualPercent = ((_loadEnabled && !_wasOnAc) ? _measured : (-1.0)),
				CpuTargetPercent = EffectiveTarget(),
				CpuLoadEnabled = _loadEnabled
			};
			if (batterySnapshot.HasBattery && percent >= 0)
			{
				DateTime now = DateTime.Now;
				bool flag3 = batterySnapshot.OnAc || batterySnapshot.Charging;
				if (flag3 && !_wasOnAc)
				{
					_wasOnAc = true;
					IsCharging = true;
					StartChargePercent = percent;
					_chargeFirstIndex = _steps.Count;
					_statusText = "[Đang sạc: đo tốc độ nạp]";
					_lastPercent = percent;
					_stepStart = now;
					_firstStep = true;
					text = $"{now:HH:mm:ss}  Phát hiện nguồn AC: chuyển sang TEST SẠC PIN (đích 100%, tải CPU tự ngắt).";
					_events.Add($"{now:HH:mm:ss} - Cắm nguồn AC: chuyển sang chế độ sạc từ {percent}% (đích 100%, tải CPU tự ngắt).");
					AddAlert(list, BatteryAlertKind.AcPlugged, "bt.alert.ac");
				}
				else if (!flag3 && _wasOnAc)
				{
					_wasOnAc = false;
					IsCharging = false;
					_statusText = "Đang chạy";
					_lastPercent = percent;
					_stepStart = now;
					_firstStep = true;
					text = $"{now:HH:mm:ss}  Đã rút nguồn AC: quay lại chế độ xả, đo từ {percent}%.";
					_events.Add($"{now:HH:mm:ss} - Rút nguồn AC: quay lại chế độ xả từ {percent}%.");
				}
				if (flag3)
				{
					if (percent > _lastPercent)
					{
						batteryStepInfo = BuildChargeStep(_lastPercent, percent, _stepStart, now, batterySnapshot);
						_steps.Add(batteryStepInfo);
						_lastPercent = percent;
						_stepStart = now;
						_firstStep = false;
					}
					else if (percent < _lastPercent)
					{
						_lastPercent = percent;
						_stepStart = now;
						_firstStep = true;
					}
					if (percent >= 100)
					{
						flag2 = true;
					}
				}
				else
				{
					if (percent > _lastPercent)
					{
						_lastPercent = percent;
						_stepStart = now;
						_firstStep = true;
					}
					else if (percent < _lastPercent)
					{
						batteryStepInfo = BuildStep(_lastPercent, percent, _stepStart, now, batterySnapshot);
						_dropTotal += batteryStepInfo.DeltaPercent;
						_steps.Add(batteryStepInfo);
						_lastPercent = percent;
						_stepStart = now;
						_firstStep = false;
						flag = percent <= _stopAt;
					}
					if (!flag && percent <= _stopAt)
					{
						flag = true;
					}
				}
			}
			batteryTickInfo.IsPaused = false;
			batteryTickInfo.IsCharging = IsCharging;
			batteryTickInfo.StatusText = _statusText;
			if (batterySnapshot.HasBattery && percent >= 0)
			{
				if (IsCharging)
				{
					RefreshChargeEta(batteryTickInfo, percent);
				}
				else
				{
					RefreshEta(batteryTickInfo, percent);
				}
				batteryTickInfo.EstimatedFinishLabel = EstimatedFinishLabel;
				batteryTickInfo.EstimatedFinishString = _etaString;
				batteryTickInfo.RemainingPercent = RemainingPercent;
				batteryTickInfo.FinishTime = FinishTime;
				batteryTickInfo.BatteryProgressString = _progressString;
			}
			else
			{
				batteryTickInfo.EtaString = "Đang tính...";
				_etaString = batteryTickInfo.EtaString;
				batteryTickInfo.DrainRateString = _drainString;
				batteryTickInfo.EstimatedFinishLabel = EstimatedFinishLabel;
				batteryTickInfo.EstimatedFinishString = _etaString;
			}
			if (batteryStepInfo != null)
			{
				_recPoints.Add(new CrashRecoveryPoint
				{
					ElapsedSec = batteryStepInfo.Elapsed.TotalSeconds,
					Percent = batteryStepInfo.ToPercent,
					IsWarning = batteryStepInfo.IsWarning
				});
				if (!flag && !flag2)
				{
					WriteCrashRecovery();
				}
			}
			batteryTickInfo.Profile = ActiveProfile;
			batteryTickInfo.CpuTempC = num;
			batteryTickInfo.BatteryTempC = num2;
			if (batterySnapshot.HasBattery && batterySnapshot.Percent >= 0)
			{
				bool flag4 = batterySnapshot.OnAc || batterySnapshot.Charging;
				double num3 = (batterySnapshot.RateKnown ? ((double)batterySnapshot.RateMW / 1000.0) : 0.0);
				BatteryLogPoint batteryLogPoint2 = new BatteryLogPoint
				{
					Timestamp = DateTime.Now,
					Percent = batterySnapshot.Percent,
					VoltageVolts = ((batterySnapshot.VoltageMV > 0) ? ((double)batterySnapshot.VoltageMV / 1000.0) : 0.0),
					DischargeRateWatts = (flag4 ? (0.0 - num3) : num3),
					BatteryTempC = num2,
					CpuTempC = num
				};
				RecordLog(batteryLogPoint2);
				batteryTickInfo.DischargeRateWatts = batteryLogPoint2.DischargeRateWatts;
				if (!flag4 && num3 > 0.0)
				{
					_rateWin.Enqueue(num3);
					while (_rateWin.Count > 60)
					{
						_rateWin.Dequeue();
					}
				}
				batteryTickInfo.EstimatedRuntime = (flag4 ? TimeSpan.Zero : EstimateRuntime(batterySnapshot));
				EvaluateAlerts(batterySnapshot, flag4, batteryStepInfo, num, num2, list);
				batteryLogPoint = batteryLogPoint2;
			}
		}
		if (batteryLogPoint != null)
		{
			try
			{
				LogPointRecorded?.Invoke(batteryLogPoint);
			}
			catch (Exception ex)
			{
				Diag.Silent("BatteryTest.LogPoint", ex);
			}
		}
		foreach (BatteryAlertInfo item in list)
		{
			try
			{
				Alert?.Invoke(item);
			}
			catch (Exception ex2)
			{
				Diag.Silent("BatteryTest.Alert", ex2);
			}
		}
		Tick?.Invoke(batteryTickInfo);
		if (text != null)
		{
			Notice?.Invoke(text);
		}
		if (batteryStepInfo != null)
		{
			StepCompleted?.Invoke(batteryStepInfo);
		}
		if (flag2 | flag)
		{
			StopInternal(BatteryStopReason.TargetReached, null);
		}
	}

	private void OpenLog()
	{
		try
		{
			LogFilePath = BatteryStorage.Combine($"CA05_Battery_Log_{_startTime:yyyyMMdd_HHmmss}.csv");
			_logWriter = new StreamWriter(new FileStream(LogFilePath, FileMode.Create, FileAccess.Write, FileShare.Read), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
			_logWriter.WriteLine("# SessionId: " + _sessionId + " | Profile: " + ProfileDisplayName() + " | TargetPercent: " + _stopAt + "% | StartTime: " + _startTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " | Load: " + ProfileDetails());
			_logWriter.WriteLine("Timestamp,Percent,VoltageV,PowerW,BatteryTempC,CpuTempC,Profile,TestProfile,TargetPercent");
			_logWriter.Flush();
			_logUnflushed = 0;
		}
		catch (Exception ex)
		{
			_logWriter = null;
			LogFilePath = null;
			Diag.Log("BatteryTest", "Warn", "Không tạo được file log điểm đo: " + Diag.Reason(ex), ex);
		}
	}

	private void RecordLog(BatteryLogPoint p)
	{
		_log.Add(p);
		if (_log.Count > 100000)
		{
			_log.RemoveRange(0, 10000);
		}
		StreamWriter logWriter = _logWriter;
		if (logWriter == null)
		{
			return;
		}
		try
		{
			CultureInfo invariantCulture = CultureInfo.InvariantCulture;
			string text = ((_profile >= 0) ? BatteryProfiles.Get((BatteryTestProfile)_profile).Key : "");
			string text2 = ProfileDisplayName().Replace("\"", "\"\"");
			logWriter.WriteLine(p.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", invariantCulture) + "," + p.Percent + "," + p.VoltageVolts.ToString("0.000", invariantCulture) + "," + p.DischargeRateWatts.ToString("0.00", invariantCulture) + "," + (double.IsNaN(p.BatteryTempC) ? "" : p.BatteryTempC.ToString("0.0", invariantCulture)) + "," + (double.IsNaN(p.CpuTempC) ? "" : p.CpuTempC.ToString("0.0", invariantCulture)) + "," + text + ",\"" + text2 + "\"," + _stopAt);
			if (++_logUnflushed >= 10)
			{
				logWriter.Flush();
				_logUnflushed = 0;
			}
		}
		catch (Exception ex)
		{
			Diag.Log("BatteryTest", "Warn", "Ghi log điểm đo lỗi (tắt ghi log, test vẫn chạy): " + Diag.Reason(ex), ex);
			try
			{
				logWriter.Dispose();
			}
			catch (Exception ex2)
			{
				Diag.Silent("BatteryTestEngine.Catch", ex2);
			}
			_logWriter = null;
		}
	}

	private void CloseLog()
	{
		StreamWriter logWriter = _logWriter;
		_logWriter = null;
		if (logWriter == null)
		{
			return;
		}
		try
		{
			logWriter.Flush();
			logWriter.Dispose();
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTest.CloseLog", ex);
		}
	}

	private static double ReadCpuTemp()
	{
		try
		{
			SensorService sensors = App.Sensors;
			if (sensors != null && sensors.TryGetCpuTemperature(out var celsius, out var _))
			{
				return celsius;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTest.CpuTemp", ex);
		}
		return double.NaN;
	}

	private static double ReadBatteryTemp()
	{
		try
		{
			SensorReading[] array = App.Sensors?.Latest;
			if (array == null)
			{
				return double.NaN;
			}
			SensorReading[] array2 = array;
			foreach (SensorReading sensorReading in array2)
			{
				if (sensorReading.Kind == SensorKind.Temperature && !(sensorReading.Value <= 0.0) && !(sensorReading.Value > 120.0) && (string.Equals(sensorReading.HardwareType, "Battery", StringComparison.OrdinalIgnoreCase) || (sensorReading.Name != null && sensorReading.Name.IndexOf("Battery", StringComparison.OrdinalIgnoreCase) >= 0)))
				{
					return sensorReading.Value;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTest.BatTemp", ex);
		}
		return double.NaN;
	}

	private TimeSpan EstimateRuntime(BatterySnapshot s)
	{
		if (_rateWin.Count < 5 || s.CapacityRelative || s.CapacityMWh < 0 || s.FullChargedMWh <= 0)
		{
			return TimeSpan.Zero;
		}
		double num = 0.0;
		foreach (double item in _rateWin)
		{
			num += item;
		}
		double num2 = num / (double)_rateWin.Count;
		if (num2 <= 0.5)
		{
			return TimeSpan.Zero;
		}
		double num3 = Math.Max(0.0, (double)s.CapacityMWh - (double)(s.FullChargedMWh * _stopAt) / 100.0) / 1000.0 / num2;
		if (!(num3 > 0.0) || !(num3 < 200.0))
		{
			return TimeSpan.Zero;
		}
		return TimeSpan.FromHours(num3);
	}

	private void AddAlert(List<BatteryAlertInfo> list, BatteryAlertKind kind, string key, params object[] args)
	{
		DateTime now = DateTime.Now;
		if (kind == BatteryAlertKind.AcPlugged || !_alertAt.TryGetValue(kind, out var value) || !((now - value).TotalSeconds < (double)((kind == BatteryAlertKind.FakeBattery) ? 120 : 60)))
		{
			_alertAt[kind] = now;
			list.Add(new BatteryAlertInfo
			{
				Kind = kind,
				MessageKey = key,
				Args = (args ?? new object[0]),
				Time = now
			});
			_events.Add(now.ToString("HH:mm:ss") + " - " + LanguageManager.Get(key, "vi").Replace("{0}", (args != null && args.Length != 0) ? Convert.ToString(args[0], CultureInfo.InvariantCulture) : "").Replace("{1}", (args != null && args.Length > 1) ? Convert.ToString(args[1], CultureInfo.InvariantCulture) : ""));
		}
	}

	private void EvaluateAlerts(BatterySnapshot s, bool onAc, BatteryStepInfo step, double cpuT, double batT, List<BatteryAlertInfo> alerts)
	{
		DateTime now = DateTime.Now;
		if (!double.IsNaN(cpuT) && cpuT >= 95.0)
		{
			AddAlert(alerts, BatteryAlertKind.Overheat, "bt.alert.overheat", "CPU", cpuT.ToString("0", CultureInfo.InvariantCulture));
		}
		else if (!double.IsNaN(batT) && batT >= 55.0)
		{
			AddAlert(alerts, BatteryAlertKind.Overheat, "bt.alert.overheat", "Pin", batT.ToString("0", CultureInfo.InvariantCulture));
		}
		if (onAc || s.VoltageMV <= 0)
		{
			_voltWin.Clear();
			return;
		}
		_voltWin.Enqueue(new KeyValuePair<DateTime, int>(now, s.VoltageMV));
		while (_voltWin.Count > 0 && (now - _voltWin.Peek().Key).TotalSeconds > 10.0)
		{
			_voltWin.Dequeue();
		}
		int num = 0;
		foreach (KeyValuePair<DateTime, int> item in _voltWin)
		{
			if (item.Value > num)
			{
				num = item.Value;
			}
		}
		int num2;
		if (num > 0)
		{
			num2 = (((double)(num - s.VoltageMV) >= (double)num * 0.08) ? 1 : 0);
			if (num2 != 0)
			{
				AddAlert(alerts, BatteryAlertKind.VoltageSag, "bt.alert.sag");
			}
		}
		else
		{
			num2 = 0;
		}
		if (step != null && step.IsWarning && !step.IsCharge)
		{
			_warnTimes.Add(now);
			_warnTimes.RemoveAll((DateTime t) => (now - t).TotalMinutes > 10.0);
		}
		if (s.VoltageMV > _peakVoltMV)
		{
			_peakVoltMV = s.VoltageMV;
		}
		int num3 = EstimateSeriesCells(_peakVoltMV, s.VoltageMV);
		bool flag = s.Percent >= 15 && (double)s.VoltageMV / 1000.0 / (double)num3 < 3.2;
		if (((num2 != 0 && step != null && step.IsWarning) || _warnTimes.Count >= 2) | flag)
		{
			AddAlert(alerts, BatteryAlertKind.FakeBattery, "bt.alert.fake");
		}
	}

	private void RefreshEta(BatteryTickInfo tick, int cur)
	{
		RemainingPercent = Math.Max(0, cur - _stopAt);
		_progressString = "Đã xả: " + Math.Max(0, StartPercent - cur) + "%";
		if (cur <= _stopAt)
		{
			tick.EtaKnown = true;
			tick.EtaString = "Đã chạm mốc dừng";
			_etaString = tick.EtaString;
			tick.DrainRateString = _drainString;
			return;
		}
		DateTime now = DateTime.Now;
		if (TryEstimateFinish(cur, now, out var finish, out var left, out var avgSecPerPercent))
		{
			FinishTime = finish;
			tick.EtaKnown = true;
			tick.EtaClock = FormatFinishClock(finish, now);
			tick.EtaRemaining = FormatRemaining(left);
			tick.EtaString = "Xong lúc " + tick.EtaClock + " (còn " + tick.EtaRemaining + ")";
			int value = Math.Max(1, (int)Math.Round(left.TotalMinutes));
			_etaString = $"{finish:HH:mm} (còn ~{value}p)";
			double value2 = avgSecPerPercent / 60.0;
			_drainString = $" | Tốc độ: ~{value2:F1}p/1%";
		}
		else
		{
			tick.EtaString = "Đang tính...";
			_etaString = tick.EtaString;
			_drainString = "";
			FinishTime = DateTime.MinValue;
		}
		tick.DrainRateString = _drainString;
	}

	private void RefreshChargeEta(BatteryTickInfo tick, int cur)
	{
		RemainingPercent = Math.Max(0, 100 - cur);
		int value = ((StartChargePercent >= 0) ? Math.Max(0, cur - StartChargePercent) : 0);
		_progressString = $"Đã nạp: +{value}%";
		if (cur >= 100)
		{
			tick.EtaKnown = true;
			tick.EtaString = "Đã sạc đầy 100%";
			_etaString = "Đã sạc đầy 100%";
			FinishTime = DateTime.Now;
			tick.DrainRateString = _drainString;
			return;
		}
		DateTime now = DateTime.Now;
		if (TryEstimateCharge(out var avgSecPerPercent))
		{
			double value2 = (double)RemainingPercent * avgSecPerPercent;
			DateTime dateTime = now.AddSeconds(value2);
			TimeSpan d = TimeSpan.FromSeconds(value2);
			FinishTime = dateTime;
			tick.EtaKnown = true;
			tick.EtaClock = FormatFinishClock(dateTime, now);
			tick.EtaRemaining = FormatRemaining(d);
			tick.EtaString = "Sạc đầy lúc " + tick.EtaClock + " (còn " + tick.EtaRemaining + ")";
			int value3 = Math.Max(1, (int)Math.Round(d.TotalMinutes));
			_etaString = $"{dateTime:HH:mm} (còn ~{value3}p)";
			double value4 = avgSecPerPercent / 60.0;
			_drainString = $" | Tốc độ nạp: ~{value4:F1}p/+1%";
		}
		else
		{
			tick.EtaString = "Đang tính...";
			_etaString = tick.EtaString;
			_drainString = "";
			FinishTime = DateTime.MinValue;
		}
		tick.DrainRateString = _drainString;
	}

	private bool TryEstimateCharge(out double avgSecPerPercent)
	{
		avgSecPerPercent = 0.0;
		double num = 0.0;
		int num2 = 0;
		for (int i = Math.Max(0, _chargeFirstIndex); i < _steps.Count; i++)
		{
			BatteryStepInfo batteryStepInfo = _steps[i];
			if (batteryStepInfo.IsCharge && !batteryStepInfo.IsPartial && batteryStepInfo.DeltaPercent > 0)
			{
				num += batteryStepInfo.Duration.TotalSeconds;
				num2 += batteryStepInfo.DeltaPercent;
			}
		}
		if (num2 <= 0 || num <= 0.0)
		{
			return false;
		}
		avgSecPerPercent = num / (double)num2;
		return true;
	}

	private bool TryEstimateFinish(int currentPercent, DateTime now, out DateTime finish, out TimeSpan left, out double avgSecPerPercent)
	{
		finish = now;
		left = TimeSpan.Zero;
		avgSecPerPercent = 0.0;
		double num = 0.0;
		int num2 = 0;
		foreach (BatteryStepInfo step in _steps)
		{
			if (!step.IsCharge && !step.IsPartial && step.DeltaPercent > 0)
			{
				num += step.Duration.TotalSeconds;
				num2 += step.DeltaPercent;
			}
		}
		if (num2 <= 0 || num <= 0.0)
		{
			return false;
		}
		avgSecPerPercent = num / (double)num2;
		double value = (double)Math.Max(0, currentPercent - _stopAt) * avgSecPerPercent;
		left = TimeSpan.FromSeconds(value);
		finish = now.AddSeconds(value);
		return true;
	}

	private static string FormatFinishClock(DateTime finish, DateTime now)
	{
		return finish.ToString("HH:mm", CultureInfo.InvariantCulture) + ((finish.Date > now.Date) ? " ngày mai" : "");
	}

	public static string FormatRemaining(TimeSpan d)
	{
		int num = (int)Math.Round(d.TotalMinutes);
		if (num < 1)
		{
			num = 1;
		}
		if (num < 60)
		{
			return "~" + num + " phút";
		}
		return "~" + num / 60 + "g " + (num % 60).ToString("00") + "p";
	}

	private BatteryStepInfo BuildStep(int from, int to, DateTime start, DateTime end, BatterySnapshot s)
	{
		TimeSpan duration = end - start;
		int num = from - to;
		bool firstStep = _firstStep;
		bool isWarning = false;
		string note;
		if (num >= 2)
		{
			isWarning = true;
			note = $"{"[CẢNH BÁO SỤT PIN]"} Tụt {num}% trong một nhịp đo";
		}
		else if (!firstStep && duration.TotalSeconds < 15.0)
		{
			isWarning = true;
			note = $"{"[CẢNH BÁO SỤT PIN]"} {num}% chỉ trong {(int)duration.TotalSeconds} giây";
		}
		else
		{
			note = (firstStep ? "Nấc đầu (chưa đủ trọn nấc)" : "Bình thường");
		}
		return new BatteryStepInfo
		{
			FromPercent = from,
			ToPercent = to,
			StartTime = start,
			EndTime = end,
			Duration = duration,
			Elapsed = _clock.Elapsed,
			VoltageMV = s.VoltageMV,
			RateMW = s.RateMW,
			RateKnown = s.RateKnown,
			IsWarning = isWarning,
			IsPartial = firstStep,
			Note = note
		};
	}

	private BatteryStepInfo BuildChargeStep(int from, int to, DateTime start, DateTime end, BatterySnapshot s)
	{
		bool firstStep = _firstStep;
		return new BatteryStepInfo
		{
			FromPercent = from,
			ToPercent = to,
			StartTime = start,
			EndTime = end,
			Duration = end - start,
			Elapsed = _clock.Elapsed,
			VoltageMV = s.VoltageMV,
			RateMW = s.RateMW,
			RateKnown = s.RateKnown,
			IsWarning = false,
			IsPartial = firstStep,
			IsCharge = true,
			Note = (firstStep ? "Nấc đầu (chưa đủ trọn nấc)" : "Đang sạc")
		};
	}

	private void StartLoad()
	{
		if (_loadRun)
		{
			return;
		}
		try
		{
			_timerRaised = TimeBeginPeriod(1u) == 0;
		}
		catch (Exception)
		{
			_timerRaised = false;
		}
		_loadRun = true;
		CancellationToken token = (_loadCts = new CancellationTokenSource()).Token;
		int n = Math.Max(1, Environment.ProcessorCount);
		_workers = new Thread[n];
		_rampClock.Restart();
		for (int i = 0; i < n; i++)
		{
			int slot = i;
			Thread thread = new Thread(() =>
			{
				LoadWorker(token, slot, n);
			})
			{
				IsBackground = true,
				Priority = ThreadPriority.Lowest,
				Name = "BatteryTest-Load-" + i
			};
			_workers[i] = thread;
			thread.Start();
		}
		_ctlThread = new Thread(() =>
		{
			MeasureLoop(token);
		})
		{
			IsBackground = true,
			Priority = ThreadPriority.Normal,
			Name = "BatteryTest-Measure"
		};
		_ctlThread.Start();
		_profClock.Restart();
		_profileThread = new Thread(() =>
		{
			ProfileLoop(token);
		})
		{
			IsBackground = true,
			Priority = ThreadPriority.BelowNormal,
			Name = "BatteryTest-Profile"
		};
		_profileThread.Start();
	}

	private void StopLoad()
	{
		_loadRun = false;
		CancellationTokenSource loadCts = _loadCts;
		_loadCts = null;
		Thread[] workers = _workers;
		_workers = null;
		Thread ctlThread = _ctlThread;
		_ctlThread = null;
		Thread profileThread = _profileThread;
		_profileThread = null;
		try
		{
			loadCts?.Cancel();
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTestEngine.Catch", ex);
		}
		_profileTarget = -1;
		_cycleMs = 100;
		if (_timerRaised)
		{
			try
			{
				TimeEndPeriod(1u);
			}
			catch (Exception ex2)
			{
				Diag.Silent("BatteryTestEngine.Catch", ex2);
			}
			_timerRaised = false;
		}
		if (workers != null)
		{
			Thread[] array = workers;
			foreach (Thread thread in array)
			{
				try
				{
					thread?.Join(500);
				}
				catch (Exception ex3)
				{
					Diag.Silent("BatteryTestEngine.Catch", ex3);
				}
			}
		}
		try
		{
			ctlThread?.Join(1000);
		}
		catch (Exception ex4)
		{
			Diag.Silent("BatteryTestEngine.Catch", ex4);
		}
		try
		{
			profileThread?.Join(1000);
		}
		catch (Exception ex5)
		{
			Diag.Silent("BatteryTestEngine.Catch", ex5);
		}
		Interlocked.Increment(ref _gpuGen);
		IDisposable disposable = Interlocked.Exchange(ref _gpuHandle, null);
		_gpuPct = 0;
		try
		{
			disposable?.Dispose();
		}
		catch (Exception ex6)
		{
			Diag.Silent("BatteryTest.GpuStop", ex6);
		}
		try
		{
			loadCts?.Dispose();
		}
		catch (Exception ex7)
		{
			Diag.Silent("BatteryTestEngine.Catch", ex7);
		}
	}

	private void ProfileLoop(CancellationToken token)
	{
		while (_loadRun && !token.IsCancellationRequested)
		{
			try
			{
				int profile = _profile;
				if (profile <= 0)
				{
					_profileTarget = -1;
					_cycleMs = 100;
					ApplyGpuLoad(0);
				}
				else
				{
					BatteryProfileInfo batteryProfileInfo = BatteryProfiles.Get((BatteryTestProfile)profile);
					double totalSeconds = _profClock.Elapsed.TotalSeconds;
					int cycleMs = 100;
					int val;
					switch (batteryProfileInfo.Profile)
					{
					case BatteryTestProfile.OfficeWeb:
						val = ((totalSeconds % 7.0 < 2.0) ? new Random((int)(totalSeconds / 7.0) * 7919 + 13).Next(batteryProfileInfo.MinCpuPercent, batteryProfileInfo.MaxCpuPercent + 1) : 0);
						break;
					case BatteryTestProfile.MediaVideo:
						val = 5 + (int)Math.Round(2.5 * (1.0 + Math.Sin(totalSeconds / 3.0)));
						cycleMs = 16;
						break;
					case BatteryTestProfile.GraphicsCreative:
						val = ((totalSeconds % 20.0 < 10.0) ? 60 : 80) + (int)Math.Round(3.0 * Math.Sin(totalSeconds));
						val = Math.Max(batteryProfileInfo.MinCpuPercent, Math.Min(batteryProfileInfo.MaxCpuPercent, val));
						break;
					default:
						val = 85 + (int)Math.Round(7.5 * (1.0 + Math.Sin(totalSeconds / 2.0)));
						val = Math.Min(100, val);
						break;
					}
					_cycleMs = cycleMs;
					_profileTarget = ((!_wasOnAc) ? val : 0);
					ApplyGpuLoad((!_wasOnAc && !(RampFactor() < 1.0)) ? batteryProfileInfo.DgpuPercent : 0);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("BatteryTest.ProfileLoop", ex);
			}
			try
			{
				if (token.WaitHandle.WaitOne(250))
				{
					break;
				}
			}
			catch (ObjectDisposedException)
			{
				break;
			}
		}
	}

	private void ApplyGpuLoad(int pct)
	{
		if (pct == _gpuPct)
		{
			return;
		}
		long num = Interlocked.Read(in _gpuGen);
		IDisposable disposable = Interlocked.Exchange(ref _gpuHandle, null);
		_gpuPct = 0;
		try
		{
			disposable?.Dispose();
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTest.GpuStop", ex);
		}
		if (pct <= 0)
		{
			return;
		}
		Func<int, IDisposable> gpuLoadStarter = GpuLoadStarter;
		if (gpuLoadStarter == null)
		{
			if (!_gpuWarned)
			{
				_gpuWarned = true;
				try
				{
					Notice?.Invoke(LanguageManager.T("bt.alert.nodgpu"));
				}
				catch (Exception ex2)
				{
					Diag.Silent("BatteryTestEngine.Catch", ex2);
				}
			}
			_gpuPct = pct;
			return;
		}
		try
		{
			IDisposable disposable2 = gpuLoadStarter(pct);
			if (!_loadRun || num != Interlocked.Read(in _gpuGen))
			{
				try
				{
					disposable2?.Dispose();
					return;
				}
				catch (Exception ex3)
				{
					Diag.Silent("BatteryTest.GpuStop", ex3);
					return;
				}
			}
			_gpuHandle = disposable2;
			_gpuPct = pct;
		}
		catch (Exception ex4)
		{
			_gpuPct = pct;
			Diag.Log("BatteryTest", "Warn", "Không bật được tải GPU rời: " + Diag.Reason(ex4), ex4);
			try
			{
				Notice?.Invoke(LanguageManager.T("bt.alert.nodgpu") + " (" + Diag.Reason(ex4) + ")");
			}
			catch (Exception ex5)
			{
				Diag.Silent("BatteryTestEngine.Catch", ex5);
			}
		}
	}

	private void MeasureLoop(CancellationToken token)
	{
		if (!Native.GetSystemTimes(out var idle, out var kernel, out var user))
		{
			return;
		}
		while (!token.IsCancellationRequested && _loadRun)
		{
			try
			{
				if (token.WaitHandle.WaitOne(500))
				{
					break;
				}
			}
			catch (ObjectDisposedException)
			{
				break;
			}
			if (!Native.GetSystemTimes(out var idle2, out var kernel2, out var user2))
			{
				continue;
			}
			long num = idle2 - idle;
			long num2 = kernel2 - kernel + (user2 - user);
			idle = idle2;
			kernel = kernel2;
			user = user2;
			if (num2 > 0)
			{
				double num3 = 100.0 * (double)(num2 - num) / (double)num2;
				if (num3 < 0.0)
				{
					num3 = 0.0;
				}
				else if (num3 > 100.0)
				{
					num3 = 100.0;
				}
				_measured = (_wasOnAc ? (-1.0) : num3);
			}
		}
	}

	private double RampFactor()
	{
		return Math.Min(1.0, _rampClock.Elapsed.TotalSeconds / 60.0);
	}

	private void LoadWorker(CancellationToken token, int slot, int n)
	{
		long frequency = Stopwatch.Frequency;
		double num = 1.0001;
		while (_loadRun && !token.IsCancellationRequested)
		{
			int profileTarget = _profileTarget;
			int value = ((!_wasOnAc) ? ((profileTarget >= 0) ? profileTarget : _load) : 0);
			int num2 = Math.Max(1, _cycleMs);
			double num3 = (double)(num2 * Math.Clamp(value, 0, 100)) / 100.0 * RampFactor();
			double num4 = BatteryLoadMath.CyclePos(_rampClock.Elapsed.TotalMilliseconds, slot, n, num2);
			if (num3 > 0.0 && num4 < num3)
			{
				long num5 = Stopwatch.GetTimestamp() + (long)((num3 - num4) * (double)frequency / 1000.0);
				while (!token.IsCancellationRequested && Stopwatch.GetTimestamp() < num5)
				{
					for (int i = 0; i < 200; i++)
					{
						num = Math.Sqrt(num * 1.0000001 + 1.0);
					}
				}
				Volatile.Write(ref _sink, num);
			}
			else
			{
				int num6 = (int)Math.Ceiling((double)num2 - num4);
				if (num6 > 0 && !token.IsCancellationRequested)
				{
					Thread.Sleep(num6);
				}
			}
		}
	}

	private void StartKeepAwake()
	{
		_awakeStop = new ManualResetEventSlim(initialState: false);
		ManualResetEventSlim stop = _awakeStop;
		_awakeThread = new Thread(() =>
		{
			SetThreadExecutionState(2147483651u);
			stop.Wait();
			SetThreadExecutionState(2147483648u);
		})
		{
			IsBackground = true,
			Name = "BatteryTest-KeepAwake"
		};
		_awakeThread.Start();
	}

	private void StopKeepAwake()
	{
		ManualResetEventSlim awakeStop = _awakeStop;
		Thread awakeThread = _awakeThread;
		_awakeStop = null;
		_awakeThread = null;
		if (awakeStop == null)
		{
			return;
		}
		try
		{
			awakeStop.Set();
			awakeThread?.Join(1000);
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTestEngine.Catch", ex);
		}
		try
		{
			awakeStop.Dispose();
		}
		catch (Exception ex2)
		{
			Diag.Silent("BatteryTestEngine.Catch", ex2);
		}
	}

	private string ProfileDisplayName()
	{
		if (_profile >= 0 && _profile < ProfileIcons.Length)
		{
			return ProfileIcons[_profile] + " " + LanguageManager.Get(BatteryProfiles.Get((BatteryTestProfile)_profile).NameKey, "vi");
		}
		if (!_loadEnabled)
		{
			return "☕ Mặc định (Theo dõi tự nhiên)";
		}
		return "Tải CPU thủ công " + _load + "%";
	}

	private string ProfileDetails()
	{
		if (_profile >= 0 && _profile < ProfileIcons.Length)
		{
			string text = LanguageManager.Get(BatteryProfiles.Get((BatteryTestProfile)_profile).LoadKey, "vi") ?? "";
			int num = text.IndexOf(':');
			return ((num >= 0) ? text.Substring(num + 1) : text).Trim();
		}
		if (!_loadEnabled)
		{
			return "Không ép tải, đo xả pin tự nhiên theo tác vụ thật của máy";
		}
		return "Bộ sinh tải CPU " + _load + "%";
	}

	private static int EstimateSeriesCells(int peakVoltMV, int instVoltMV)
	{
		int num = ((peakVoltMV > 0) ? peakVoltMV : instVoltMV);
		return Math.Max(1, (int)Math.Round((double)num / 4000.0));
	}

	private BatterySession BuildSession(BatterySessionStatus status, string why, bool finished, bool charging)
	{
		BatterySession batterySession = new BatterySession
		{
			Id = _sessionId,
			DeviceName = DeviceName,
			StartTime = _startTime,
			EndTime = (finished ? new DateTime?(DateTime.Now) : ((DateTime?)null)),
			Status = status,
			StopReason = why,
			ElapsedSec = (_clock?.Elapsed.TotalSeconds ?? 0.0),
			StartPercent = StartPercent,
			EndPercent = _lastPercent,
			DropPercent = _dropTotal,
			EndVoltageMV = _lastVoltMV,
			IsCharging = charging,
			CpuLoadEnabled = _loadEnabled,
			CpuLoadPercent = _load,
			KeepAwake = _keepAwake,
			Events = new List<string>(_events)
		};
		batterySession.Profile = ((_profile >= 0) ? new BatteryTestProfile?((BatteryTestProfile)_profile) : ((BatteryTestProfile?)null));
		batterySession.ProfileDisplayName = ProfileDisplayName();
		batterySession.TargetPercent = _stopAt;
		batterySession.ProfileDetails = ProfileDetails();
		int num = 0;
		foreach (BatteryStepInfo step in _steps)
		{
			if (step.IsCharge)
			{
				num += step.DeltaPercent;
			}
			batterySession.Steps.Add(new BatterySessionStep
			{
				FromPercent = step.FromPercent,
				ToPercent = step.ToPercent,
				StartTime = step.StartTime,
				EndTime = step.EndTime,
				DurationSec = step.Duration.TotalSeconds,
				ElapsedSec = step.Elapsed.TotalSeconds,
				VoltageMV = step.VoltageMV,
				RateMW = step.RateMW,
				RateKnown = step.RateKnown,
				IsWarning = step.IsWarning,
				IsPartial = step.IsPartial,
				IsCharge = step.IsCharge,
				Note = step.Note
			});
		}
		batterySession.ChargedPercent = num;
		return batterySession;
	}

	private void WriteCrashRecovery()
	{
		try
		{
			BatteryReportService.SaveRecovery(new BatteryCrashRecovery
			{
				StartTime = _startTime,
				StartPercent = StartPercent,
				CurrentPercent = _lastPercent,
				ElapsedSeconds = _clock.Elapsed.TotalSeconds,
				IsCharging = IsCharging,
				Status = "Running",
				Points = new List<CrashRecoveryPoint>(_recPoints),
				Session = BuildSession(BatterySessionStatus.Running, null, finished: false, IsCharging)
			});
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTest.CrashRecovery", ex);
		}
	}

	private void FinalizeSession(BatteryStopReason reason, string why, bool wasCharging)
	{
		try
		{
			if (!BatteryReportService.SaveSession(BuildSession(reason switch
			{
				BatteryStopReason.TargetReached => BatterySessionStatus.Completed, 
				BatteryStopReason.User => BatterySessionStatus.Stopped, 
				_ => BatterySessionStatus.Error, 
			}, why, finished: true, wasCharging), out var error))
			{
				Diag.Log("BatteryTest", "Warn", "Lưu lịch sử phiên lỗi: " + error);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTest.FinalizeSession", ex);
		}
		finally
		{
			BatteryReportService.DeleteRecovery();
		}
	}

	public static string FormatDuration(TimeSpan d)
	{
		if (d < TimeSpan.Zero)
		{
			d = TimeSpan.Zero;
		}
		return (int)d.TotalMinutes + " phút " + d.Seconds.ToString("00") + " giây";
	}

	public static string FormatClock(TimeSpan d)
	{
		if (d < TimeSpan.Zero)
		{
			d = TimeSpan.Zero;
		}
		return ((int)d.TotalHours).ToString("00") + ":" + d.Minutes.ToString("00") + ":" + d.Seconds.ToString("00");
	}

	private static string ReadDeviceName()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("HARDWARE\\DESCRIPTION\\System\\BIOS");
			string text = ((registryKey?.GetValue("SystemManufacturer") as string) ?? "").Trim();
			string text2 = ((registryKey?.GetValue("SystemProductName") as string) ?? "").Trim();
			string text3 = (text + " " + text2).Trim();
			if (text3.Length > 0)
			{
				return text3;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTest.DeviceName", ex);
		}
		return Environment.MachineName;
	}
}
