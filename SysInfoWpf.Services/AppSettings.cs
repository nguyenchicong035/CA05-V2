using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using SysInfoWpf.Services.AutoUpdate;

namespace SysInfoWpf.Services;

public static class AppSettings
{
	private const string TaskName = "CA05 Autostart";

	private const string LegacyTaskName = "HNQA LapTest Autostart";

	public const int TrayIconCount = 6;

	private static readonly object Gate = new object();

	private static readonly object SaveGate = new object();

	private static bool _loaded;

	private static bool _autoCheck = true;

	private static string _shareArea = "";

	private static string _telemetryConsent = "";

	private static bool _telemetrySeedTried;

	private static long _areaSentAt;

	private static bool _areaOffSent = true;

	private static bool _minToTray;

	private static int _uiScale = 100;

	private static bool _trayEnabled = true;

	private static bool _trayUserOff;

	private static bool _trayAutoPin = true;

	private static bool _traySingleClick;

	private static bool _trayDockLeft;

	private static bool _trayTooltipAll = true;

	private static bool _trayShowUnits = true;

	private static bool _traySpeedBits = true;

	private static TrayColorMode _trayColor = TrayColorMode.Threshold;

	private static TrayFixedColor _trayFixed = TrayFixedColor.Auto;

	private static TrayFont _trayFont = TrayFont.Tahoma;

	private static TrayTextSize _traySize = TrayTextSize.Max;

	private static TrayBatteryStyle _trayBatStyle = TrayBatteryStyle.Windows;

	private static int _batWidgetSize = 14;

	private static bool _useMica = true;

	private static string _trayDock = TrayDockLayout.Default;

	private static bool _netWidget = true;

	private static int _netWidgetSize = 12;

	private static string _trayDockRaw;

	private static LunarTrayFormat _trayLunarFormat;

	private static int _netWidgetX = int.MinValue;

	private static int _netWidgetY = int.MinValue;

	private static int _batWidgetX = int.MinValue;

	private static int _batWidgetY = int.MinValue;

	private static int _stressCpuLines = 2;

	private static bool _stressExtraTiles;

	private const int TrayDefaultsVersion = 16;

	private static int _trayRefreshMs = 1000;

	private static int _cpuTempWarn = 80;

	private static int _cpuTempRed = 90;

	private static readonly TrayIconSlot[] _trayIcons = TrayIconSlot.Defaults();

	private static string _toolsRecent = "";

	private static string _toolsLastPage = "";

	private static string _tempScanPrefs = "";

	private static string _gpuTestRes = "";

	private static string _driverBlockApplied = "";

	private static int _installCacheGb = 10;

	private static bool _installParallel = true;

	private static int _installKBps;

	private static readonly string[] MigratedTrayKeys = new string[10] { "TrayEnabled", "TrayUserOff", "TrayDock", "NetWidget", "TrayIcon1", "TrayIcon2", "TrayIcon3", "TrayIcon4", "TrayIcon5", "TrayIcon6" };

	private static readonly HashSet<string> _migratedKeys = new HashSet<string>(StringComparer.Ordinal);

	private static bool? _startupCache;

	private static string FilePath
	{
		get
		{
			string sandboxDir = AppPaths.SandboxDir;
			return Path.Combine((sandboxDir != null && sandboxDir.Length > 0) ? Path.Combine(sandboxDir, "Roaming") : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SysInfo", "settings.ini");
		}
	}

	public static bool AutoCheckUpdates
	{
		get
		{
			EnsureLoaded();
			return _autoCheck;
		}
		set
		{
			EnsureLoaded();
			lock (Gate)
			{
				_autoCheck = value;
			}
			Save();
			Changed?.Invoke();
		}
	}

	public static string TelemetryConsent
	{
		get
		{
			EnsureLoaded();
			if (_telemetryConsent == "" && !_telemetrySeedTried)
			{
				_telemetrySeedTried = true;
				string text = "";
				try
				{
					string path = Path.Combine(AppContext.BaseDirectory, "telemetry.seed");
					if (File.Exists(path))
					{
						text = ParseConsentSeed(File.ReadAllText(path));
					}
				}
				catch
				{
				}
				if (text != "")
				{
					TelemetryConsent = text;
				}
			}
			return _telemetryConsent;
		}
		set
		{
			EnsureLoaded();
			string telemetryConsent;
			if (value == "1")
			{
				telemetryConsent = "1";
			}
			else
			{
				telemetryConsent = ((value == "0") ? "0" : "");
			}
			lock (Gate)
			{
				_telemetryConsent = telemetryConsent;
			}
			Save();
			Changed?.Invoke();
		}
	}

	public static string ShareArea
	{
		get
		{
			EnsureLoaded();
			return _shareArea;
		}
		set
		{
			EnsureLoaded();
			string text;
			if (value == "1")
			{
				text = "1";
			}
			else
			{
				text = ((value == "0") ? "0" : "");
			}
			lock (Gate)
			{
				if (_shareArea == "1" && text == "0")
				{
					_areaOffSent = false;
				}
				if (text == "1")
				{
					_areaSentAt = 0L;
				}
				_shareArea = text;
			}
			Save();
			Changed?.Invoke();
		}
	}

	public static long AreaSentAt
	{
		get
		{
			EnsureLoaded();
			return _areaSentAt;
		}
		set
		{
			EnsureLoaded();
			lock (Gate)
			{
				_areaSentAt = value;
			}
			Save();
		}
	}

	public static bool AreaOffSent
	{
		get
		{
			EnsureLoaded();
			return _areaOffSent;
		}
		set
		{
			EnsureLoaded();
			lock (Gate)
			{
				_areaOffSent = value;
			}
			Save();
		}
	}

	public static bool MinimizeToTray
	{
		get
		{
			EnsureLoaded();
			return _minToTray;
		}
		set
		{
			Set(ref _minToTray, value);
		}
	}

	public static int UiScale
	{
		get
		{
			EnsureLoaded();
			return _uiScale;
		}
		set
		{
			if (value != 100 && value != 110 && value != 125)
			{
				throw new ArgumentOutOfRangeException("value");
			}
			Set(ref _uiScale, value);
		}
	}

	public static string ToolsRecent
	{
		get
		{
			EnsureLoaded();
			return _toolsRecent;
		}
		set
		{
			EnsureLoaded();
			lock (Gate)
			{
				_toolsRecent = (((value ?? "").Length > 4000) ? value.Substring(0, 4000) : (value ?? ""));
			}
			Save();
		}
	}

	public static string ToolsLastPage
	{
		get
		{
			EnsureLoaded();
			return _toolsLastPage;
		}
		set
		{
			EnsureLoaded();
			lock (Gate)
			{
				_toolsLastPage = (((value ?? "").Length > 64) ? value.Substring(0, 64) : (value ?? ""));
			}
			Save();
		}
	}

	public static string TempScanPrefs
	{
		get
		{
			EnsureLoaded();
			return _tempScanPrefs;
		}
		set
		{
			string text = (value ?? "").Replace("\r", "").Replace("\n", "");
			EnsureLoaded();
			lock (Gate)
			{
				if (text == _tempScanPrefs)
				{
					return;
				}
				_tempScanPrefs = ((text.Length > 600) ? "" : text);
			}
			Save();
		}
	}

	public static string GpuTestRes
	{
		get
		{
			EnsureLoaded();
			return _gpuTestRes;
		}
		set
		{
			EnsureLoaded();
			lock (Gate)
			{
				_gpuTestRes = (((value ?? "").Length > 16) ? "" : (value ?? ""));
			}
			Save();
		}
	}

	public static int InstallCacheGb
	{
		get
		{
			EnsureLoaded();
			return _installCacheGb;
		}
		set
		{
			Set(ref _installCacheGb, Math.Clamp(value, 1, 100));
		}
	}

	public static long InstallCacheLimitBytes => (long)InstallCacheGb * 1024L * 1024 * 1024;

	public static bool InstallParallelDownload
	{
		get
		{
			EnsureLoaded();
			return _installParallel;
		}
		set
		{
			Set(ref _installParallel, value);
		}
	}

	public static int InstallBandwidthKBps
	{
		get
		{
			EnsureLoaded();
			return _installKBps;
		}
		set
		{
			Set(ref _installKBps, Math.Clamp(value, 0, 1000000));
		}
	}

	public static string DriverBlockApplied
	{
		get
		{
			EnsureLoaded();
			return _driverBlockApplied;
		}
		set
		{
			EnsureLoaded();
			lock (Gate)
			{
				_driverBlockApplied = (((value ?? "").Length > 20000) ? value.Substring(0, 20000) : (value ?? ""));
			}
			Save();
		}
	}

	public static bool TrayEnabled
	{
		get
		{
			EnsureLoaded();
			return _trayEnabled;
		}
		set
		{
			EnsureLoaded();
			lock (Gate)
			{
				if (_trayEnabled != value)
				{
					_trayUserOff = !value;
				}
			}
			Set(ref _trayEnabled, value);
		}
	}

	public static bool TrayAutoPin
	{
		get
		{
			EnsureLoaded();
			return _trayAutoPin;
		}
		set
		{
			Set(ref _trayAutoPin, value);
		}
	}

	public static bool TraySingleClick
	{
		get
		{
			EnsureLoaded();
			return _traySingleClick;
		}
		set
		{
			Set(ref _traySingleClick, value);
		}
	}

	public static bool TrayDockLeft
	{
		get
		{
			EnsureLoaded();
			return _trayDockLeft;
		}
		set
		{
			Set(ref _trayDockLeft, value);
		}
	}

	public static bool TrayTooltipAll
	{
		get
		{
			EnsureLoaded();
			return _trayTooltipAll;
		}
		set
		{
			Set(ref _trayTooltipAll, value);
		}
	}

	public static bool TrayShowUnits
	{
		get
		{
			EnsureLoaded();
			return _trayShowUnits;
		}
		set
		{
			Set(ref _trayShowUnits, value);
		}
	}

	public static bool TraySpeedBits
	{
		get
		{
			EnsureLoaded();
			return _traySpeedBits;
		}
		set
		{
			Set(ref _traySpeedBits, value);
		}
	}

	public static TrayColorMode TrayColorMode
	{
		get
		{
			EnsureLoaded();
			return _trayColor;
		}
		set
		{
			if (Enum.IsDefined(typeof(TrayColorMode), value))
			{
				Set(ref _trayColor, value);
			}
		}
	}

	public static TrayFixedColor TrayFixedColor
	{
		get
		{
			EnsureLoaded();
			return _trayFixed;
		}
		set
		{
			if (Enum.IsDefined(typeof(TrayFixedColor), value))
			{
				Set(ref _trayFixed, value);
			}
		}
	}

	public static TrayFont TrayFont
	{
		get
		{
			EnsureLoaded();
			return _trayFont;
		}
		set
		{
			if (Enum.IsDefined(typeof(TrayFont), value))
			{
				Set(ref _trayFont, value);
			}
		}
	}

	public static int StressCpuLines
	{
		get
		{
			EnsureLoaded();
			return _stressCpuLines;
		}
		set
		{
			Set(ref _stressCpuLines, Math.Max(1, Math.Min(4, value)));
		}
	}

	public static bool StressExtraTiles
	{
		get
		{
			EnsureLoaded();
			return _stressExtraTiles;
		}
		set
		{
			Set(ref _stressExtraTiles, value);
		}
	}

	public static TrayBatteryStyle TrayBatteryStyle
	{
		get
		{
			EnsureLoaded();
			return _trayBatStyle;
		}
		set
		{
			if (Enum.IsDefined(typeof(TrayBatteryStyle), value))
			{
				Set(ref _trayBatStyle, value);
			}
		}
	}

	public static bool UseMica
	{
		get
		{
			EnsureLoaded();
			return _useMica;
		}
		set
		{
			Set(ref _useMica, value);
		}
	}

	public static bool NetWidgetEnabled
	{
		get
		{
			EnsureLoaded();
			return _netWidget;
		}
		set
		{
			Set(ref _netWidget, value);
		}
	}

	public static int NetWidgetSize
	{
		get
		{
			EnsureLoaded();
			return _netWidgetSize;
		}
		set
		{
			Set(ref _netWidgetSize, Math.Max(8, Math.Min(20, value)));
		}
	}

	public static LunarTrayFormat TrayLunarFormat
	{
		get
		{
			EnsureLoaded();
			return _trayLunarFormat;
		}
		set
		{
			if (Enum.IsDefined(typeof(LunarTrayFormat), value))
			{
				Set(ref _trayLunarFormat, value);
			}
		}
	}

	public static int NetWidgetX
	{
		get
		{
			EnsureLoaded();
			return _netWidgetX;
		}
	}

	public static int NetWidgetY
	{
		get
		{
			EnsureLoaded();
			return _netWidgetY;
		}
	}

	public static int BatteryWidgetSize
	{
		get
		{
			EnsureLoaded();
			return _batWidgetSize;
		}
		set
		{
			Set(ref _batWidgetSize, Math.Max(12, Math.Min(40, value)));
		}
	}

	public static int BatteryWidgetX
	{
		get
		{
			EnsureLoaded();
			return _batWidgetX;
		}
	}

	public static int BatteryWidgetY
	{
		get
		{
			EnsureLoaded();
			return _batWidgetY;
		}
	}

	public static TrayTextSize TrayTextSize
	{
		get
		{
			EnsureLoaded();
			return _traySize;
		}
		set
		{
			if (Enum.IsDefined(typeof(TrayTextSize), value))
			{
				Set(ref _traySize, value);
			}
		}
	}

	public static int TrayRefreshMs
	{
		get
		{
			EnsureLoaded();
			return _trayRefreshMs;
		}
		set
		{
			Set(ref _trayRefreshMs, NormalizeRefreshMs(value));
		}
	}

	public static int CpuTempWarn
	{
		get
		{
			EnsureLoaded();
			return _cpuTempWarn;
		}
		set
		{
			Set(ref _cpuTempWarn, Math.Max(50, Math.Min(110, value)));
		}
	}

	public static int CpuTempRed
	{
		get
		{
			EnsureLoaded();
			return _cpuTempRed;
		}
		set
		{
			Set(ref _cpuTempRed, Math.Max(50, Math.Min(120, value)));
		}
	}

	public static string TrayDock
	{
		get
		{
			EnsureLoaded();
			lock (Gate)
			{
				return _trayDock;
			}
		}
	}

	public static bool StartWithWindows
	{
		get
		{
			bool flag = RunSchtasks("/Query /TN \"CA05 Autostart\"", out var output) == 0;
			if (flag && RunSchtasks("/Query /TN \"CA05 Autostart\" /XML", out var output2) == 0)
			{
				AutoUpdateTaskXml.TaskInfo taskInfo = AutoUpdateTaskXml.Parse(output2);
				if (taskInfo != null && !AutoUpdateService.ExeInTrustedFolder(taskInfo.Command))
				{
					Diag.Log("AppSettings", "Warn", "Gỡ tác vụ khởi động HIGHEST cũ: thư mục exe không an toàn.");
					flag = RunSchtasks("/Delete /TN \"CA05 Autostart\" /F", out output) != 0;
				}
			}
			if (!flag && RunSchtasks("/Query /TN \"HNQA LapTest Autostart\"", out output) == 0)
			{
				string processPath = Environment.ProcessPath;
				if (AutoUpdateService.ExeInTrustedFolder(processPath))
				{
					flag = RunSchtasks("/Create /TN \"CA05 Autostart\" /TR \"\\\"" + processPath + "\\\"\" /SC ONLOGON /RL HIGHEST /F", out output) == 0;
				}
				if (flag)
				{
					RunSchtasks("/Delete /TN \"HNQA LapTest Autostart\" /F", out output);
				}
			}
			_startupCache = flag;
			return flag;
		}
	}

	public static bool? StartWithWindowsCached => _startupCache;

	public static string StartWithWindowsRefusal { get; private set; }

	public static event Action Changed;

	public static event Action Saved;

	internal static string ParseConsentSeed(string? text)
	{
		string text2 = (text ?? "").Trim().TrimStart('\ufeff').Trim();
		if (!(text2 == "1") && !(text2 == "0"))
		{
			return "";
		}
		return text2;
	}

	private static void EnsureLoaded()
	{
		if (_loaded)
		{
			return;
		}
		lock (Gate)
		{
			if (_loaded)
			{
				return;
			}
			bool flag = false;
			try
			{
				if (File.Exists(FilePath))
				{
					int result = 0;
					string text = "";
					string[] array = File.ReadAllLines(FilePath, Encoding.UTF8);
					foreach (string text2 in array)
					{
						int num = text2.IndexOf('=');
						if (num <= 0)
						{
							continue;
						}
						string text3 = text2.Substring(0, num).Trim();
						string text4 = text2.Substring(num + 1).Trim();
						switch (text3)
						{
						case "AutoCheckUpdates":
							_autoCheck = !string.Equals(text4, "0", StringComparison.Ordinal);
							continue;
						case "ShareArea":
						{
							string shareArea;
							if (text4 == "1")
							{
								shareArea = "1";
							}
							else
							{
								shareArea = ((text4 == "0") ? "0" : "");
							}
							_shareArea = shareArea;
							continue;
						}
						case "TelemetryConsent":
						{
							string telemetryConsent;
							if (text4 == "1")
							{
								telemetryConsent = "1";
							}
							else
							{
								telemetryConsent = ((text4 == "0") ? "0" : "");
							}
							_telemetryConsent = telemetryConsent;
							continue;
						}
						case "AreaSentAt":
							long.TryParse(text4, out _areaSentAt);
							continue;
						case "AreaOffSent":
							_areaOffSent = text4 != "0";
							continue;
						case "CloseKeepsTray":
							_minToTray = text4 == "1";
							continue;
						case "UiScale":
						{
							if (int.TryParse(text4, out var result2))
							{
								_uiScale = ((result2 == 110 || result2 == 125) ? result2 : 100);
								continue;
							}
							break;
						}
						}
						switch (text3)
						{
						case "TrayDefaultsV":
							int.TryParse(text4, out result);
							continue;
						case "Device":
							text = text4;
							continue;
						case "ToolsRecent":
							_toolsRecent = ((text4.Length > 4000) ? text4.Substring(0, 4000) : text4);
							continue;
						case "ToolsLastPage":
							_toolsLastPage = ((text4.Length > 64) ? text4.Substring(0, 64) : text4);
							continue;
						case "TempScanPrefs":
							_tempScanPrefs = ((text4.Length > 600) ? "" : text4);
							continue;
						case "GpuTestRes":
							_gpuTestRes = ((text4.Length > 16) ? "" : text4);
							continue;
						case "DriverBlockApplied":
							_driverBlockApplied = ((text4.Length > 20000) ? text4.Substring(0, 20000) : text4);
							continue;
						case "InstallCacheGb":
						{
							if (int.TryParse(text4, out var result3))
							{
								_installCacheGb = Math.Clamp(result3, 1, 100);
								continue;
							}
							break;
						}
						}
						int result4;
						if (text3 == "InstallParallel")
						{
							_installParallel = text4 != "0";
						}
						else if (text3 == "InstallKBps" && int.TryParse(text4, out result4))
						{
							_installKBps = Math.Clamp(result4, 0, 1000000);
						}
						else
						{
							ApplyTrayKey(text3, text4);
						}
					}
					if (text != AppPaths.MachineTag)
					{
						if (text.Length > 0)
						{
							_shareArea = "";
							_telemetryConsent = "";
							_areaSentAt = 0L;
							_areaOffSent = true;
							_driverBlockApplied = "";
							_netWidgetX = (_netWidgetY = (_batWidgetX = (_batWidgetY = int.MinValue)));
						}
						flag = true;
					}
					if (result < 3)
					{
						_trayFont = TrayFont.Tahoma;
						_traySize = TrayTextSize.Max;
						TrayIconSlot[] array2 = TrayIconSlot.Defaults();
						for (int j = 0; j < _trayIcons.Length; j++)
						{
							_trayIcons[j] = array2[j];
						}
					}
					if (result < 4)
					{
						_traySpeedBits = true;
						_trayRefreshMs = 1000;
						MigrateText2Slots();
					}
					if (result < 5 && _batWidgetSize == 18)
					{
						_batWidgetSize = 14;
					}
					if (result < 6)
					{
						_trayEnabled = true;
						_netWidget = true;
						TrayIconSlot[] array3 = TrayIconSlot.Defaults();
						for (int k = 0; k < _trayIcons.Length; k++)
						{
							_trayIcons[k] = array3[k];
						}
					}
					if (result < 7)
					{
						string text5 = TrayDockLayout.Default;
						TrayIconSlot[] trayIcons = _trayIcons;
						foreach (TrayIconSlot trayIconSlot in trayIcons)
						{
							if (trayIconSlot.Enabled && trayIconSlot.Kind != TrayIconKind.Battery && IsDockMetric(trayIconSlot.Metric1))
							{
								if (trayIconSlot.Metric1 != TrayMetric.CpuTemp)
								{
									text5 = TrayDockLayout.SetOn(text5, trayIconSlot.Metric1.ToString(), on: true);
								}
								trayIconSlot.Enabled = false;
							}
						}
						_trayDock = text5;
					}
					if (result < 8)
					{
						_trayEnabled = true;
						_trayIcons[0] = TrayIconSlot.Defaults()[0];
						_trayDock = TrayDockLayout.Move(TrayDockLayout.SetOn(_trayDock, TrayMetric.CpuTemp.ToString(), on: true), TrayMetric.CpuTemp.ToString(), 0);
						flag = true;
					}
					if (result < 9)
					{
						_trayDock = TrayDockLayout.Move(_trayDock, TrayMetric.BatteryPercent.ToString(), 0);
						_trayDock = TrayDockLayout.Move(_trayDock, TrayMetric.CpuTemp.ToString(), 1);
						_trayDock = TrayDockLayout.Move(_trayDock, TrayMetric.NetTotal.ToString(), 2);
						flag = true;
					}
					if (result < 10)
					{
						if (_trayIcons.Length != 0 && _trayIcons[0] != null && _trayIcons[0].Metric1 == TrayMetric.CpuTemp && _trayIcons[0].Kind != TrayIconKind.Battery)
						{
							_trayIcons[0].Enabled = false;
						}
						flag = true;
					}
					if (result < 11)
					{
						_trayDock = TrayDockLayout.SetOn(_trayDock, TrayMetric.CpuTemp.ToString(), on: false);
						flag = true;
					}
					if (result < 13)
					{
						_trayEnabled = false;
						_minToTray = false;
						flag = true;
					}
					if (result < 12)
					{
						_trayDock = TrayDockLayout.SetOn(_trayDock, TrayMetric.CpuTemp.ToString(), on: false);
						flag = true;
					}
					if (result < 13)
					{
						_trayEnabled = false;
						_minToTray = false;
						flag = true;
					}
					if (result < 14)
					{
						_trayDock = TrayDockLayout.UpgradeLunar(_trayDockRaw, _trayDock);
						flag = true;
					}
					if (result < 15)
					{
						flag = true;
					}
					if (result < 16)
					{
						if (TrayDockLayout.StarterAfterUpgrade(_trayEnabled, _trayUserOff))
						{
							TurnOnTrayStarterSet();
						}
						_trayEnabled = TrayDockLayout.MasterAfterUpgrade(_trayEnabled, _trayUserOff);
						flag = true;
					}
					if (result < 16)
					{
						array = MigratedTrayKeys;
						foreach (string item in array)
						{
							_migratedKeys.Add(item);
						}
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("AppSettings.Load", ex);
			}
			_loaded = true;
			if (flag)
			{
				Save();
			}
		}
	}

	public static bool MigratedKey(string iniKey)
	{
		EnsureLoaded();
		lock (Gate)
		{
			return iniKey != null && _migratedKeys.Contains(iniKey);
		}
	}

	private static void TurnOnTrayStarterSet()
	{
		_netWidget = true;
		_trayDock = TrayDockLayout.StarterDock(_trayDock);
		int num = Array.FindIndex(_trayIcons, (TrayIconSlot s0) => s0 != null && s0.Kind == TrayIconKind.Battery);
		if (num < 0)
		{
			num = Array.FindIndex(_trayIcons, (TrayIconSlot s0) => s0 == null || !s0.Enabled);
		}
		if (num >= 0)
		{
			if (_trayIcons[num] != null && _trayIcons[num].Kind == TrayIconKind.Battery)
			{
				_trayIcons[num].Enabled = true;
				return;
			}
			_trayIcons[num] = new TrayIconSlot
			{
				Enabled = true,
				Kind = TrayIconKind.Battery,
				Metric1 = TrayMetric.BatteryPercent
			};
		}
	}

	public static TrayIconSlot GetTrayIcon(int index)
	{
		EnsureLoaded();
		if (index < 0 || index >= 6)
		{
			return new TrayIconSlot();
		}
		lock (Gate)
		{
			return _trayIcons[index].Clone();
		}
	}

	public static void SetTrayIcon(int index, TrayIconSlot slot)
	{
		EnsureLoaded();
		if (slot == null || index < 0 || index >= 6)
		{
			return;
		}
		TrayIconSlot trayIconSlot = slot.Clone();
		trayIconSlot.Normalize();
		lock (Gate)
		{
			if (_trayIcons[index].SameAs(trayIconSlot))
			{
				return;
			}
			_trayIcons[index] = trayIconSlot;
		}
		Save();
		Changed?.Invoke();
	}

	public static void ResetTrayToFactory()
	{
		EnsureLoaded();
		lock (Gate)
		{
			_trayEnabled = true;
			TrayIconSlot[] array = TrayIconSlot.Defaults();
			for (int i = 0; i < _trayIcons.Length; i++)
			{
				_trayIcons[i] = array[i];
			}
			_netWidget = true;
			_trayDock = TrayDockLayout.Default;
			_trayBatStyle = TrayBatteryStyle.Windows;
			_trayFont = TrayFont.Tahoma;
			_traySize = TrayTextSize.Max;
			_trayColor = TrayColorMode.Threshold;
			_trayFixed = TrayFixedColor.Auto;
			_trayShowUnits = true;
			_traySpeedBits = true;
			_trayRefreshMs = 1000;
			_trayTooltipAll = true;
			_traySingleClick = false;
			_trayDockLeft = false;
			_batWidgetSize = 14;
			_netWidgetSize = 12;
			_trayLunarFormat = LunarTrayFormat.DayMonthYearName;
			_trayUserOff = false;
			_cpuTempWarn = 80;
			_cpuTempRed = 90;
			_batWidgetX = (_batWidgetY = int.MinValue);
			_netWidgetX = (_netWidgetY = int.MinValue);
		}
		Save();
		Changed?.Invoke();
	}

	public static bool IsDockMetric(TrayMetric m)
	{
		if (m != TrayMetric.CpuTemp && m != TrayMetric.DiskTemp && m != TrayMetric.CpuLoad && m != TrayMetric.RamUsage && m != TrayMetric.GpuTemp && m != TrayMetric.LunarDate)
		{
			return m == TrayMetric.Weather;
		}
		return true;
	}

	public static void MoveTrayItem(TrayMetric m, int newIndex)
	{
		EnsureLoaded();
		lock (Gate)
		{
			_trayDock = TrayDockLayout.Move(_trayDock, m.ToString(), newIndex);
		}
		Save();
		Changed?.Invoke();
	}

	public static bool IsTrayItemShown(TrayMetric m)
	{
		EnsureLoaded();
		lock (Gate)
		{
			if (!_trayEnabled)
			{
				return false;
			}
			if (m == TrayMetric.NetTotal)
			{
				return _netWidget;
			}
			if (IsDockMetric(m))
			{
				return TrayDockLayout.IsOn(_trayDock, m.ToString());
			}
			TrayIconSlot[] trayIcons = _trayIcons;
			foreach (TrayIconSlot trayIconSlot in trayIcons)
			{
				if (!trayIconSlot.Enabled)
				{
					continue;
				}
				bool num;
				if (m != TrayMetric.BatteryPercent)
				{
					if (trayIconSlot.Kind == TrayIconKind.Battery)
					{
						continue;
					}
					num = trayIconSlot.Uses(m);
				}
				else
				{
					if (trayIconSlot.Kind == TrayIconKind.Battery)
					{
						goto IL_009f;
					}
					num = trayIconSlot.Uses(m);
				}
				if (!num)
				{
					continue;
				}
				goto IL_009f;
				IL_009f:
				return true;
			}
			return false;
		}
	}

	public static bool SetTrayItemShown(TrayMetric m, bool on)
	{
		EnsureLoaded();
		bool result = true;
		lock (Gate)
		{
			if (on)
			{
				_trayEnabled = true;
				_trayUserOff = false;
			}
			_trayDock = TrayDockLayout.SetOn(_trayDock, m.ToString(), on);
			if (m == TrayMetric.NetTotal)
			{
				_netWidget = on;
			}
			else if (IsDockMetric(m))
			{
				TrayIconSlot[] trayIcons = _trayIcons;
				foreach (TrayIconSlot trayIconSlot in trayIcons)
				{
					if (trayIconSlot.Kind != TrayIconKind.Battery && trayIconSlot.Uses(m))
					{
						trayIconSlot.Enabled = (m == TrayMetric.CpuTemp) & on;
					}
				}
			}
			else
			{
				bool isBat = m == TrayMetric.BatteryPercent;
				Func<TrayIconSlot, bool> func = (TrayIconSlot s0) =>
				{
					if (!isBat)
					{
						if (s0.Kind != TrayIconKind.Battery)
						{
							return s0.Uses(m);
						}
						return false;
					}
					return s0.Kind == TrayIconKind.Battery || s0.Uses(m);
				};
				if (!on)
				{
					TrayIconSlot[] trayIcons = _trayIcons;
					foreach (TrayIconSlot trayIconSlot2 in trayIcons)
					{
						if (func(trayIconSlot2))
						{
							trayIconSlot2.Enabled = false;
						}
					}
				}
				else
				{
					int num = -1;
					for (int num2 = 0; num2 < _trayIcons.Length; num2++)
					{
						if (num >= 0)
						{
							break;
						}
						if (func(_trayIcons[num2]))
						{
							num = num2;
						}
					}
					for (int num3 = 0; num3 < _trayIcons.Length; num3++)
					{
						if (num >= 0)
						{
							break;
						}
						if (!_trayIcons[num3].Enabled)
						{
							num = num3;
						}
					}
					if (num < 0)
					{
						result = false;
					}
					else if (func(_trayIcons[num]))
					{
						_trayIcons[num].Enabled = true;
					}
					else
					{
						_trayIcons[num] = (isBat ? new TrayIconSlot
						{
							Enabled = true,
							Kind = TrayIconKind.Battery,
							Metric1 = TrayMetric.BatteryPercent
						} : new TrayIconSlot
						{
							Enabled = true,
							Kind = ((m == TrayMetric.CpuTemp || m == TrayMetric.GpuTemp || m == TrayMetric.DiskTemp) ? TrayIconKind.Tile : TrayIconKind.Bar),
							Metric1 = m
						});
					}
				}
			}
		}
		Save();
		Changed?.Invoke();
		return result;
	}

	public static void EnsureStartupTrayIcons(bool forceOn = false)
	{
		EnsureLoaded();
		bool flag = false;
		lock (Gate)
		{
			bool flag2 = _netWidget;
			TrayIconSlot[] trayIcons = _trayIcons;
			foreach (TrayIconSlot trayIconSlot in trayIcons)
			{
				flag2 |= trayIconSlot.Enabled;
			}
			TrayMetric[] array = new TrayMetric[7]
			{
				TrayMetric.CpuTemp,
				TrayMetric.DiskTemp,
				TrayMetric.CpuLoad,
				TrayMetric.RamUsage,
				TrayMetric.GpuTemp,
				TrayMetric.LunarDate,
				TrayMetric.Weather
			};
			for (int i = 0; i < array.Length; i++)
			{
				TrayMetric trayMetric = array[i];
				flag2 |= TrayDockLayout.IsOn(_trayDock, trayMetric.ToString());
			}
			if (!_trayEnabled & forceOn)
			{
				_trayEnabled = true;
				flag = true;
			}
			if (!_trayEnabled)
			{
				return;
			}
			if (!flag2)
			{
				TrayIconSlot[] array2 = TrayIconSlot.Defaults();
				for (int j = 0; j < _trayIcons.Length; j++)
				{
					_trayIcons[j] = array2[j];
				}
				_netWidget = true;
				flag = true;
			}
		}
		if (flag)
		{
			Save();
			Changed?.Invoke();
		}
	}

	private static void Set<T>(ref T field, T value)
	{
		EnsureLoaded();
		lock (Gate)
		{
			if (EqualityComparer<T>.Default.Equals(field, value))
			{
				return;
			}
			field = value;
		}
		Save();
		Changed?.Invoke();
	}

	private static int NormalizeRefreshMs(int ms)
	{
		if (ms > 750)
		{
			if (ms > 1500)
			{
				if (ms > 2500)
				{
					if (ms > 4000)
					{
						return 5000;
					}
					return 3000;
				}
				return 2000;
			}
			return 1000;
		}
		return 500;
	}

	private static bool ApplyTrayKey(string k, string v)
	{
		switch (k)
		{
		case "TrayEnabled":
			_trayEnabled = v != "0";
			return true;
		case "TrayUserOff":
			_trayUserOff = v.Trim() == "1";
			return true;
		case "TrayDock":
			_trayDockRaw = v;
			_trayDock = TrayDockLayout.Serialize(TrayDockLayout.Parse(v));
			return true;
		case "TrayAutoPin":
			_trayAutoPin = v != "0";
			return true;
		case "TraySingleClick":
			_traySingleClick = v == "1";
			return true;
		case "TrayDockLeft":
			_trayDockLeft = v == "1";
			return true;
		case "TrayTooltipAll":
			_trayTooltipAll = v != "0";
			return true;
		case "TrayShowUnits":
			_trayShowUnits = v != "0";
			return true;
		case "TraySpeedBits":
			_traySpeedBits = v != "0";
			return true;
		case "TrayColorMode":
			_trayColor = ParseEnum(v, TrayColorMode.Threshold);
			return true;
		case "TrayFixedColor":
			_trayFixed = ParseEnum(v, TrayFixedColor.Auto);
			return true;
		case "TrayFont":
			_trayFont = ParseEnum(v, TrayFont.Tahoma);
			return true;
		case "TrayTextSize":
			_traySize = ParseEnum(v, TrayTextSize.Max);
			return true;
		case "TrayBatteryStyle":
			_trayBatStyle = ParseEnum(v, TrayBatteryStyle.Windows);
			return true;
		case "UseMica":
			_useMica = v.Trim() == "1";
			return true;
		case "NetWidget":
			_netWidget = v.Trim() != "0" && !v.Trim().Equals("false", StringComparison.OrdinalIgnoreCase);
			return true;
		case "TrayLunarFormat":
			_trayLunarFormat = ParseEnum(v, LunarTrayFormat.DayMonthYearName);
			return true;
		case "TrayLunarMonth":
			return true;
		case "NetWidgetSize":
		{
			if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result8))
			{
				_netWidgetSize = Math.Max(8, Math.Min(20, result8));
			}
			return true;
		}
		case "NetWidgetX":
		{
			if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result6))
			{
				_netWidgetX = result6;
			}
			return true;
		}
		case "NetWidgetY":
		{
			if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result3))
			{
				_netWidgetY = result3;
			}
			return true;
		}
		case "BatteryWidgetSize":
		{
			if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2))
			{
				_batWidgetSize = Math.Max(12, Math.Min(40, result2));
			}
			return true;
		}
		case "BatteryWidgetX":
		{
			if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result4))
			{
				_batWidgetX = result4;
			}
			return true;
		}
		case "BatteryWidgetY":
		{
			if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result12))
			{
				_batWidgetY = result12;
			}
			return true;
		}
		case "StressCpuLines":
		{
			if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result11))
			{
				_stressCpuLines = Math.Max(1, Math.Min(4, result11));
			}
			return true;
		}
		case "CpuTempWarn":
		{
			if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result10))
			{
				_cpuTempWarn = Math.Max(50, Math.Min(110, result10));
			}
			return true;
		}
		case "CpuTempRed":
		{
			if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result9))
			{
				_cpuTempRed = Math.Max(50, Math.Min(120, result9));
			}
			return true;
		}
		case "StressExtraTiles":
			_stressExtraTiles = v.Trim() == "1" || v.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
			return true;
		case "TrayRefreshMs":
		{
			if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result7))
			{
				_trayRefreshMs = NormalizeRefreshMs(result7);
			}
			return true;
		}
		case "TrayRefreshSec":
		{
			if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result5))
			{
				_trayRefreshMs = NormalizeRefreshMs(result5 * 1000);
			}
			return true;
		}
		default:
		{
			if (k.StartsWith("TrayIcon", StringComparison.Ordinal) && k.Length == 9 && int.TryParse(k.Substring(8), out var result) && result >= 1 && result <= 6)
			{
				TrayIconSlot trayIconSlot = TrayIconSlot.Parse(v);
				if (trayIconSlot != null)
				{
					_trayIcons[result - 1] = trayIconSlot;
				}
				return true;
			}
			return false;
		}
		}
	}

	private static void MigrateText2Slots()
	{
		bool[] array = new bool[_trayIcons.Length];
		for (int i = 0; i < _trayIcons.Length; i++)
		{
			array[i] = _trayIcons[i].Enabled || _trayIcons[i].Kind == TrayIconKind.Text2;
		}
		bool[] array2 = new bool[2] { true, false };
		foreach (bool flag in array2)
		{
			for (int k = 0; k < _trayIcons.Length; k++)
			{
				TrayIconSlot trayIconSlot = _trayIcons[k];
				if (trayIconSlot.Kind != TrayIconKind.Text2 || trayIconSlot.Enabled != flag)
				{
					continue;
				}
				TrayMetric metric = trayIconSlot.Metric1;
				TrayMetric metric2 = trayIconSlot.Metric2;
				int num = -1;
				if (metric2 != TrayMetric.None)
				{
					for (int l = 0; l < _trayIcons.Length; l++)
					{
						if (num >= 0)
						{
							break;
						}
						if (!array[l])
						{
							num = l;
						}
					}
				}
				if (metric2 != TrayMetric.None && num < 0)
				{
					trayIconSlot.Kind = TrayIconKind.Alternate;
					continue;
				}
				trayIconSlot.Kind = TrayIconSlot.BestKindFor(metric);
				trayIconSlot.Metric2 = TrayMetric.None;
				if (num >= 0)
				{
					_trayIcons[num] = new TrayIconSlot
					{
						Enabled = trayIconSlot.Enabled,
						Kind = TrayIconSlot.BestKindFor(metric2),
						Metric1 = metric2,
						Metric2 = TrayMetric.None
					};
					array[num] = true;
				}
			}
		}
	}

	public static void ApplyTrayPreset(TrayPreset preset)
	{
		EnsureLoaded();
		TrayIconSlot[] array = TrayIconSlot.Preset(preset);
		lock (Gate)
		{
			_trayEnabled = true;
			_trayUserOff = false;
			for (int i = 0; i < _trayIcons.Length; i++)
			{
				_trayIcons[i] = ((i < array.Length) ? array[i] : new TrayIconSlot
				{
					Enabled = false,
					Kind = TrayIconKind.Tile,
					Metric1 = TrayMetric.CpuLoad,
					Metric2 = TrayMetric.None
				});
			}
		}
		Save();
		Changed?.Invoke();
	}

	public static Dictionary<string, string> ExportTrayKeys()
	{
		EnsureLoaded();
		Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
		lock (Gate)
		{
			AppendTrayKeys((string k, string v) =>
			{
				d[k] = v;
			});
		}
		return d;
	}

	public static int ImportTrayKeys(IDictionary<string, string> keys)
	{
		EnsureLoaded();
		if (keys == null)
		{
			return 0;
		}
		int num = 0;
		lock (Gate)
		{
			foreach (KeyValuePair<string, string> key in keys)
			{
				if (!string.IsNullOrEmpty(key.Key) && key.Value != null && key.Value.Length <= 512 && key.Key.StartsWith("Tray", StringComparison.Ordinal) && !(key.Key == "TrayDefaultsV") && ApplyTrayKey(key.Key, key.Value.Trim()))
				{
					num++;
				}
			}
		}
		if (num > 0)
		{
			Save();
			Changed?.Invoke();
		}
		return num;
	}

	public static Dictionary<string, string> ExportSyncKeys()
	{
		EnsureLoaded();
		lock (Gate)
		{
			return new Dictionary<string, string>(StringComparer.Ordinal)
			{
				["AutoCheckUpdates"] = (_autoCheck ? "1" : "0"),
				["CloseKeepsTray"] = (_minToTray ? "1" : "0"),
				["ToolsRecent"] = _toolsRecent,
				["ToolsLastPage"] = _toolsLastPage,
				["TempScanPrefs"] = _tempScanPrefs,
				["UiScale"] = _uiScale.ToString(CultureInfo.InvariantCulture),
				["GpuTestRes"] = _gpuTestRes,
				["InstallCacheGb"] = _installCacheGb.ToString(CultureInfo.InvariantCulture),
				["InstallParallel"] = (_installParallel ? "1" : "0"),
				["InstallKBps"] = _installKBps.ToString(CultureInfo.InvariantCulture)
			};
		}
	}

	public static int ImportSyncKeys(IDictionary<string, string> keys)
	{
		EnsureLoaded();
		if (keys == null)
		{
			return 0;
		}
		int num = 0;
		lock (Gate)
		{
			foreach (KeyValuePair<string, string> key2 in keys)
			{
				if (string.IsNullOrEmpty(key2.Key) || key2.Value == null || key2.Value.Length > 4000)
				{
					continue;
				}
				string key = key2.Key;
				string text = key2.Value.Trim();
				if (key.StartsWith("Tray", StringComparison.Ordinal) || key.EndsWith("WidgetX", StringComparison.Ordinal) || key.EndsWith("WidgetY", StringComparison.Ordinal))
				{
					continue;
				}
				switch (key)
				{
				case "AutoCheckUpdates":
					_autoCheck = text != "0";
					num++;
					break;
				case "CloseKeepsTray":
					_minToTray = text == "1";
					num++;
					break;
				case "ToolsRecent":
					_toolsRecent = text;
					num++;
					break;
				case "ToolsLastPage":
					_toolsLastPage = ((text.Length > 64) ? text.Substring(0, 64) : text);
					num++;
					break;
				case "TempScanPrefs":
					_tempScanPrefs = ((text.Length > 600) ? "" : text);
					num++;
					break;
				case "UiScale":
				{
					bool flag = int.TryParse(text, out var result3);
					if (flag)
					{
						bool flag2 = ((result3 == 100 || result3 == 110 || result3 == 125) ? true : false);
						flag = flag2;
					}
					if (flag)
					{
						_uiScale = result3;
						num++;
					}
					break;
				}
				case "GpuTestRes":
					if (text.Length <= 16)
					{
						_gpuTestRes = text;
						num++;
					}
					break;
				case "InstallCacheGb":
				{
					if (int.TryParse(text, out var result2))
					{
						_installCacheGb = Math.Clamp(result2, 1, 100);
						num++;
					}
					break;
				}
				case "InstallParallel":
					_installParallel = text != "0";
					num++;
					break;
				case "InstallKBps":
				{
					if (int.TryParse(text, out var result))
					{
						_installKBps = Math.Clamp(result, 0, 1000000);
						num++;
					}
					break;
				}
				default:
					if (ApplyTrayKey(key, text))
					{
						num++;
					}
					break;
				}
			}
		}
		if (num > 0)
		{
			Save();
			Changed?.Invoke();
		}
		return num;
	}

	private static void AppendTrayKeys(Action<string, string> put)
	{
		put("TrayEnabled", _trayEnabled ? "1" : "0");
		put("TrayUserOff", _trayUserOff ? "1" : "0");
		put("TrayDock", _trayDock);
		put("TrayAutoPin", _trayAutoPin ? "1" : "0");
		put("TraySingleClick", _traySingleClick ? "1" : "0");
		put("TrayDockLeft", _trayDockLeft ? "1" : "0");
		put("TrayTooltipAll", _trayTooltipAll ? "1" : "0");
		put("TrayShowUnits", _trayShowUnits ? "1" : "0");
		put("TraySpeedBits", _traySpeedBits ? "1" : "0");
		put("TrayColorMode", _trayColor.ToString());
		put("TrayFixedColor", _trayFixed.ToString());
		put("TrayFont", _trayFont.ToString());
		put("TrayTextSize", _traySize.ToString());
		put("TrayBatteryStyle", _trayBatStyle.ToString());
		put("UseMica", _useMica ? "1" : "0");
		put("NetWidget", _netWidget ? "1" : "0");
		put("NetWidgetSize", _netWidgetSize.ToString(CultureInfo.InvariantCulture));
		put("TrayLunarFormat", _trayLunarFormat.ToString());
		put("NetWidgetX", _netWidgetX.ToString(CultureInfo.InvariantCulture));
		put("NetWidgetY", _netWidgetY.ToString(CultureInfo.InvariantCulture));
		put("BatteryWidgetSize", _batWidgetSize.ToString(CultureInfo.InvariantCulture));
		put("BatteryWidgetX", _batWidgetX.ToString(CultureInfo.InvariantCulture));
		put("BatteryWidgetY", _batWidgetY.ToString(CultureInfo.InvariantCulture));
		put("StressCpuLines", _stressCpuLines.ToString(CultureInfo.InvariantCulture));
		put("CpuTempWarn", _cpuTempWarn.ToString(CultureInfo.InvariantCulture));
		put("CpuTempRed", _cpuTempRed.ToString(CultureInfo.InvariantCulture));
		put("StressExtraTiles", _stressExtraTiles ? "1" : "0");
		put("TrayRefreshMs", _trayRefreshMs.ToString(CultureInfo.InvariantCulture));
		for (int i = 0; i < 6; i++)
		{
			put("TrayIcon" + (i + 1).ToString(CultureInfo.InvariantCulture), _trayIcons[i].Serialize());
		}
	}

	internal static T ParseEnum<T>(string v, T fallback) where T : struct, Enum
	{
		if (Enum.TryParse<T>(v, ignoreCase: true, out var result) && Enum.IsDefined(typeof(T), result))
		{
			return result;
		}
		return fallback;
	}

	private static void Save()
	{
		lock (SaveGate)
		{
			try
			{
				StringBuilder sb = new StringBuilder();
				lock (Gate)
				{
					sb.Append("AutoCheckUpdates=").Append(_autoCheck ? "1" : "0").AppendLine();
					sb.Append("ShareArea=").Append(_shareArea).AppendLine();
					sb.Append("TelemetryConsent=").Append(_telemetryConsent).AppendLine();
					sb.Append("AreaSentAt=").Append(_areaSentAt.ToString(CultureInfo.InvariantCulture)).AppendLine();
					sb.Append("AreaOffSent=").Append(_areaOffSent ? "1" : "0").AppendLine();
					sb.Append("CloseKeepsTray=").Append(_minToTray ? "1" : "0").AppendLine();
					sb.Append("UiScale=").Append(_uiScale.ToString(CultureInfo.InvariantCulture)).AppendLine();
					sb.Append("ToolsRecent=").Append(_toolsRecent).AppendLine();
					sb.Append("ToolsLastPage=").Append(_toolsLastPage).AppendLine();
					sb.Append("GpuTestRes=").Append(_gpuTestRes).AppendLine();
					sb.Append("TempScanPrefs=").Append(_tempScanPrefs).AppendLine();
					sb.Append("DriverBlockApplied=").Append(_driverBlockApplied).AppendLine();
					sb.Append("InstallCacheGb=").Append(_installCacheGb.ToString(CultureInfo.InvariantCulture)).AppendLine();
					sb.Append("InstallParallel=").Append(_installParallel ? "1" : "0").AppendLine();
					sb.Append("InstallKBps=").Append(_installKBps.ToString(CultureInfo.InvariantCulture)).AppendLine();
					sb.Append("Device=").Append(AppPaths.MachineTag).AppendLine();
					sb.Append("TrayDefaultsV=").Append(16.ToString(CultureInfo.InvariantCulture)).AppendLine();
					AppendTrayKeys((string k, string v) =>
					{
						sb.Append(k).Append('=').Append(v)
							.AppendLine();
					});
				}
				Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
				string text = FilePath + ".tmp";
				File.WriteAllText(text, sb.ToString(), Encoding.UTF8);
				File.Move(text, FilePath, overwrite: true);
			}
			catch (Exception ex)
			{
				Diag.Silent("AppSettings.Save", ex);
				return;
			}
		}
		try
		{
			Saved?.Invoke();
		}
		catch (Exception ex2)
		{
			Diag.Silent("AppSettings.Saved", ex2);
		}
	}

	private static int RunSchtasks(string args, out string output)
	{
		output = "";
		try
		{
			using Process process = Process.Start(new ProcessStartInfo("schtasks.exe", args)
			{
				CreateNoWindow = true,
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8
			});
			if (process == null)
			{
				return -1;
			}
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			Task<string> task2 = process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(8000))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch (Exception ex)
				{
					Diag.Silent("AppSettings.Catch", ex);
				}
				return -2;
			}
			Task.WaitAll(new Task[2] { task, task2 }, 3000);
			output = (task.IsCompletedSuccessfully ? task.Result : "") + (task2.IsCompletedSuccessfully ? task2.Result : "");
			return process.ExitCode;
		}
		catch (Exception ex2)
		{
			Diag.Silent("AppSettings.Schtasks", ex2);
			return -3;
		}
	}

	public static Task<bool> QueryStartWithWindowsAsync()
	{
		return Task.Run(() => StartWithWindows);
	}

	public static bool SetStartWithWindows(bool enable)
	{
		StartWithWindowsRefusal = null;
		try
		{
			string output;
			if (enable)
			{
				string processPath = Environment.ProcessPath;
				if (string.IsNullOrEmpty(processPath) || !File.Exists(processPath))
				{
					return false;
				}
				if (!AutoUpdateService.ExeInTrustedFolder(processPath))
				{
					StartWithWindowsRefusal = (LanguageManager.IsEnglish ? "CA05 is running from a folder that standard users can change (for example a Portable copy in Downloads), so it cannot start with Windows with administrator rights. Install CA05 to Program Files and try again." : "CA05 đang chạy từ thư mục mà tài khoản thường sửa được (VD bản Portable trong Downloads) nên không thể khởi động cùng Windows bằng quyền Admin. Hãy cài CA05 vào Program Files rồi thử lại.");
					Diag.Log("AppSettings", "Warn", "Từ chối tác vụ khởi động HIGHEST: thư mục exe không an toàn.");
					return false;
				}
				StartWithWindowsRefusal = null;
				RunSchtasks("/Create /TN \"CA05 Autostart\" /TR \"\\\"" + processPath + "\\\"\" /SC ONLOGON /RL HIGHEST /F", out output);
			}
			else
			{
				RunSchtasks("/Delete /TN \"CA05 Autostart\" /F", out output);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AppSettings.Autostart", ex);
		}
		return StartWithWindows == enable;
	}
}
