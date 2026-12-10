using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using SysInfoWpf.Controls;
using SysInfoWpf.Models;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Views;

namespace SysInfoWpf;

public partial class StressTestWindow : Window, IComponentConnector
{
	private sealed class FanStat
	{
		public double Min = double.MaxValue;

		public double Max;

		public double Sum;

		public long N;

		public TextBlock Value;

		public TextBlock Stats;

		public Border Bar;

		public Border Card;

		public Grid BarHost;
	}

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private const string NotExposed = "Unsupported — Not exposed by firmware";

	private const string EngineDown = "Unavailable — sensor engine not running";

	private readonly SensorService _sensors = App.Sensors;

	private readonly DispatcherTimer _timer = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(500L)
	};

	private readonly Stopwatch _sw = new Stopwatch();

	private readonly Dictionary<string, SensorRow> _rows = new Dictionary<string, SensorRow>();

	private readonly Dictionary<SensorKind, ObservableCollection<SensorRow>> _lists = new Dictionary<SensorKind, ObservableCollection<SensorRow>>();

	private readonly Dictionary<SensorKind, TextBlock> _notes = new Dictionary<SensorKind, TextBlock>();

	private readonly ObservableCollection<SensorRow> _stats = new ObservableCollection<SensorRow>();

	private readonly ObservableCollection<string> _log = new ObservableCollection<string>();

	private readonly Dictionary<string, CheckBox> _legend = new Dictionary<string, CheckBox>();

	private int _tempMode;

	private const int ModeAuto = 0;

	private const int ModeSimple = 1;

	private const int ModeAll = 2;

	private const int ModeCustom = 3;

	private bool _customSeries;

	private readonly Dictionary<string, string> _seriesGroup = new Dictionary<string, string>();

	private readonly Dictionary<string, Panel> _groupPanels = new Dictionary<string, Panel>();

	private readonly Dictionary<string, TextBlock> _groupCount = new Dictionary<string, TextBlock>();

	private readonly Dictionary<string, Ellipse> _dots = new Dictionary<string, Ellipse>();

	private TabControl _advTabs;

	private readonly StressSession _session = new StressSession();

	private StressResult _lastResult;

	private string _stopReason;

	private long _lastHotAlert = -100000L;

	private long _lastGpuAlert = -100000L;

	private int _diagShown;

	private int _hotTicks;

	private bool _stopping;

	private bool _closed;

	private string _autoStopMsg;

	private bool _suppress;

	private bool _gpuSeries;

	private readonly bool _isAdmin = Native.IsAdmin();

	private const string FixBtnText = "⚡ Tự động sửa lỗi & Nạp cảm biến ngay";

	private const string FixBtnBusyText = "⏳ Đang cài đặt & kích hoạt driver...";

	private bool _fixRunning;

	private string _fixOkMsg;

	private readonly MetricTile _tCpuTemp = new MetricTile("CPU nhiệt độ", "temp", "cpu.temp");

	private readonly MetricTile _tCpuLoad = new MetricTile("CPU tải", "cpu");

	private readonly MetricTile _tCpuClk = new MetricTile("CPU xung (cao nhất)", "clock", "stress.clock");

	private readonly MetricTile _tCpuPwr = new MetricTile("CPU công suất", "power", "stress.power");

	private readonly MetricTile _tGpuTemp = new MetricTile("GPU nhiệt độ", "gpu", "gpu.temp");

	private readonly MetricTile _tGpuLoad = new MetricTile("GPU tải", "gpu");

	private readonly MetricTile _tGpuFps = new MetricTile("GPU khung tải / giây", "gpu", "stress.gpufps");

	private readonly MetricTile _tFan = new MetricTile("Quạt (cao nhất)", "fan");

	private readonly MetricTile _tElapsed = new MetricTile("Thời gian chạy", "stats");

	private readonly MetricTile _tNpu = new MetricTile("NPU (AI) tải", "cpu", "ai.npuload");

	private readonly ObservableCollection<MetricTile> _tiles = new ObservableCollection<MetricTile>();

	private long _npuLuid = -1L;

	private readonly StatusItem _sEngine = new StatusItem("Bộ đọc cảm biến");

	private readonly StatusItem _sAdmin = new StatusItem("Quyền Administrator");

	private readonly StatusItem _sCpuTemp = new StatusItem("Nhiệt độ CPU");

	private readonly StatusItem _sCpuPwr = new StatusItem("Công suất CPU");

	private readonly StatusItem _sGpu = new StatusItem("Cảm biến GPU");

	private readonly StatusItem _sGpuNv = new StatusItem("Điểm nóng / công suất GPU");

	private readonly StatusItem _sFan = new StatusItem("Quạt tản nhiệt");

	private readonly StatusItem _sVolt = new StatusItem("Điện áp");

	private readonly StatusItem _sThr = new StatusItem("Throttling");

	private readonly StatusItem _sAuto = new StatusItem("Tự dừng theo nhiệt");

	private readonly StatusItem _sMem = new StatusItem("Stress RAM");

	private readonly StatusItem _sGpuLoad = new StatusItem("Stress GPU");

	private readonly StatusItem _sPwr = new StatusItem("Nguồn điện");

	private readonly StressPowerMonitor _pwr = new StressPowerMonitor();

	private readonly ObservableCollection<CoreTempItem> _coreTemps = new ObservableCollection<CoreTempItem>();

	private string _lastFrozenNote = "";

	private long _lastMemErr;

	private bool _gpuRequested;

	private bool _loggedGpuLoad;

	private bool _loggedCpuReal;

	private bool _loggedGpuReal;

	private const string SerCpuLoad = "CPU Load";

	private const string SerGpuLoad = "GPU Load";

	private readonly Dictionary<string, FanStat> _fanStats = new Dictionary<string, FanStat>(StringComparer.OrdinalIgnoreCase);

	private WrapPanel _fanCards;

	private WrapPanel _fanLegend;

	private AidaChart _fanChart;

	private DockPanel _fanDcmPanel;

	private TextBlock _fanDcmNote;

	private TextBlock _fanDcmStatus;

	private Button _fanDcmBtn;

	private static readonly Regex RxCoreSeries = new Regex("^(?:CPU\\s+)?(?:(?<pe>[PE])-)?Core\\s*#\\s*(?<n>\\d+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RxCcdSeries = new Regex("^(?:CPU\\s+)?CCD\\s*(?<n>\\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private const string GrpCpuMain = "CPU - tổng quát";

	private const string GrpCpuCores = "CPU - từng nhân";

	private const string GrpGpuT = "Card đồ họa";

	private const string GrpDiskT = "Ổ cứng";

	private const string GrpBoard = "Bo mạch / BIOS";

	private static readonly string[] GroupOrderT = new string[5] { "CPU - tổng quát", "CPU - từng nhân", "Card đồ họa", "Ổ cứng", "Bo mạch / BIOS" };

	private static readonly string[] PresetNames = new string[4] { "Theo đối tượng tải", "Đơn giản", "Tất cả cảm biến", "Tự chọn" };

	private static readonly Regex RxCoreNo = new Regex("^(?:CPU\\s+)?(?:(?<pe>[PE])-)?Core\\s*#\\s*(?<n>\\d+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RxCcd = new Regex("^CCD\\s*(?<n>\\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private bool _gigabyteNotice;

	private bool _cpuRequested;

	private bool _cpuChecked;

	private bool _gpuRetried;

	private bool _cpuHealed;

	private StressOptions _runOpts;

	private double _cpuLoadSum;

	private int _cpuLoadN;

	private readonly HashSet<string> _gpuLabelsTick = new HashSet<string>();

	private string _gpuErrLogged;

	private bool _gpuSlowLogged;

	private double _gpuRate;

	private long _gpuRateBatches;

	private DateTime _gpuRateAt = DateTime.UtcNow;

	private DateTime _gpuLogAt = DateTime.UtcNow;

	public static readonly DependencyProperty TileColumnsProperty = DependencyProperty.Register("TileColumns", typeof(int), typeof(StressTestWindow), new PropertyMetadata(4));

	private bool? _chartsStacked;

	private static UserPrefs Prefs => UserPrefs.Current;

	private string Src
	{
		get
		{
			if (!_sensors.IsNativeFallbackMode)
			{
				return "LHM";
			}
			return "Windows";
		}
	}

	public int TileColumns
	{
		get
		{
			return (int)GetValue(TileColumnsProperty);
		}
		set
		{
			SetValue(TileColumnsProperty, value);
		}
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static string T(string s)
	{
		return LanguageManager.Translate(s ?? "");
	}

	private void RebuildTiles()
	{
		List<MetricTile> list = new List<MetricTile> { _tCpuTemp, _tCpuLoad, _tCpuClk, _tCpuPwr, _tGpuTemp, _tGpuLoad };
		if (GpuStress.Active)
		{
			list.Add(_tGpuFps);
		}
		if (Interlocked.Read(in _npuLuid) > 0)
		{
			list.Add(_tNpu);
		}
		if (AppSettings.StressExtraTiles)
		{
			list.Add(_tFan);
			list.Add(_tElapsed);
		}
		if (_tiles.SequenceEqual(list))
		{
			return;
		}
		_tiles.Clear();
		foreach (MetricTile item in list)
		{
			_tiles.Add(item);
		}
	}

	private void BtnGpuBurnIn_Click(object sender, RoutedEventArgs e)
	{
		GpuBurnInWindow.ShowFor(this);
	}

	private (CheckBox Box, string Key)[] LoadBoxes()
	{
		return new (CheckBox, string)[6]
		{
			(ChkCpu, "cpu"),
			(ChkFpu, "fpu"),
			(ChkCache, "cache"),
			(ChkMem, "mem"),
			(ChkDisk, "disk"),
			(ChkGpu, "gpu")
		};
	}

	private void LoadRunPrefs()
	{
		try
		{
			string[] array = Prefs.Get<string[]>("stress.loads");
			if (array != null)
			{
				(CheckBox, string)[] array2 = LoadBoxes();
				for (int i = 0; i < array2.Length; i++)
				{
					(CheckBox, string) tuple = array2[i];
					CheckBox item = tuple.Item1;
					string item2 = tuple.Item2;
					item.IsChecked = Array.IndexOf(array, item2) >= 0;
				}
			}
			long num = Prefs.Get("stress.mem_pct", 0L);
			long num2 = Prefs.Get("stress.max_temp", 0L);
			if (num > 0)
			{
				TxtMemPct.Text = num.ToString(Inv);
			}
			if (num2 > 0)
			{
				TxtMaxTemp.Text = num2.ToString(Inv);
			}
			bool? flag = Prefs.Get<bool?>("stress.low_pri");
			if (flag.HasValue)
			{
				ChkLowPri.IsChecked = flag.Value;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Stress.LoadRunPrefs", ex);
		}
		PrefBind.ComboTag(CboDuration, "stress.duration");
		PrefBind.Check(ChkAutoStop, "stress.auto_stop");
		PrefBind.Check(ChkSound, "stress.sound");
	}

	private void SaveRunPrefs(StressOptions o)
	{
		Prefs.Set("stress.loads", (from t in LoadBoxes()
			where t.Box.IsChecked == true
			select t.Key).ToArray());
		Prefs.Set("stress.low_pri", o.LowPriority);
		if (o.Mem)
		{
			Prefs.Set("stress.mem_pct", (long)o.MemTargetPercent);
		}
		if (int.TryParse(TxtMaxTemp.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) && result >= 40 && result <= 120)
		{
			Prefs.Set("stress.max_temp", (long)result);
		}
	}

	private void ChkExtraTiles_Click(object sender, RoutedEventArgs e)
	{
		AppSettings.StressExtraTiles = ChkExtraTiles.IsChecked == true;
		RebuildTiles();
	}

	public StressTestWindow()
	{
		InitializeComponent();
		BtnBigView.Content = L("Xem to", "Big view");
		FluentShell.Apply(this, "\ue945", null, "CPU · GPU · RAM · NPU chạy hết công suất, theo dõi nhiệt độ / xung / công suất theo thời gian thực", resizable: true, backdrop: false);
		Ui.FitToWorkArea(this);
		TxtThreads.Text = Environment.ProcessorCount.ToString();
		TxtBattery.Text = "Pin: đang đọc...";
		TileList.ItemsSource = _tiles;
		ChkExtraTiles.IsChecked = AppSettings.StressExtraTiles;
		_suppress = true;
		try
		{
			CboCpuLines.SelectedIndex = AppSettings.StressCpuLines - 1;
		}
		finally
		{
			_suppress = false;
		}
		RebuildTiles();
		Task.Run(() =>
		{
			long value = AiHardware.PrimaryNpuLuid();
			Interlocked.Exchange(ref _npuLuid, value);
			Dispatcher.BeginInvoke(new Action(RebuildTiles));
		});
		StatusList.ItemsSource = new StatusItem[13]
		{
			_sEngine, _sAdmin, _sCpuTemp, _sCpuPwr, _sGpu, _sGpuNv, _sFan, _sVolt, _sThr, _sPwr,
			_sAuto, _sMem, _sGpuLoad
		};
		CoreTempList.ItemsSource = _coreTemps;
		LoadRunPrefs();
		_suppress = true;
		try
		{
			RdoPreset0.IsChecked = true;
		}
		finally
		{
			_suppress = false;
		}
		RebuildActiveLegend();
		CheckBox[] array = new CheckBox[6] { ChkCpu, ChkFpu, ChkCache, ChkMem, ChkDisk, ChkGpu };
		foreach (CheckBox obj in array)
		{
			obj.Checked += LoadTarget_Changed;
			obj.Unchecked += LoadTarget_Changed;
		}
		_tElapsed.Set("00:00:00", "Chưa chạy", available: true);
		AddSensorTab("Quạt", SensorKind.Fan, "fan", Tabs);
		AddSensorTab("Công suất", SensorKind.Power, "power", Tabs);
		AddSensorTab("Xung nhịp", SensorKind.Clock, "clock", Tabs);
		AddLogTab();
		_advTabs = new TabControl
		{
			Margin = new Thickness(6.0)
		};
		TabItem tabItem = new TabItem
		{
			Header = "Nâng cao",
			Content = _advTabs,
			Tag = "adv"
		};
		Ui.SetIcon(tabItem, "tools");
		Tabs.Items.Add(tabItem);
		AddSensorTab("Điện áp", SensorKind.Voltage, "volt", _advTabs);
		AddStatsTab(_advTabs);
		UsageChart.ValueFormat = "F0";
		UpdatePickerText();
		ChartSeries orAdd = UsageChart.GetOrAdd("CPU Load", out var _);
		orAdd.Color = ThemeManager.ColorOf("LoadBrush", Colors.DodgerBlue);
		orAdd.Fill = true;
		AddLegend(UsageLegend, UsageChart, "CPU Load");
		ThemeManager.Changed += OnThemeChanged;
		Closed += (object? a, EventArgs b) =>
		{
			ThemeManager.Changed -= OnThemeChanged;
		};
		_sensors.PropertyChanged += OnSensorsChanged;
		Closed += (object? a, EventArgs b) =>
		{
			_sensors.PropertyChanged -= OnSensorsChanged;
		};
		SetState("Sẵn sàng", "Na");
		_sensors.Start();
		_sensors.SetActive(active: true);
		_timer.Tick += OnTick;
		_timer.Start();
		AddLog("Đã mở Stress Test. " + _sensors.LhmState);
	}

	private Brush Res(string key)
	{
		return (Brush)FindResource(key);
	}

	private void OnSensorsChanged(object sender, PropertyChangedEventArgs e)
	{
		try
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				try
				{
					if (IsLoaded)
					{
						if (_sensors.HasCpuTemperatureSensor && !_loggedCpuReal)
						{
							_loggedCpuReal = true;
							CpuTempResult temperature = CpuThermal.GetTemperature();
							AddLog("\ud83d\udfe2 Đã nạp cảm biến nhiệt độ CPU thật" + (temperature.Available ? (" (" + temperature.Detail + ")") : "") + " - thôi dùng số ước tính.");
						}
						if (_sensors.HasGpuTemperatureSensor && !_loggedGpuReal)
						{
							_loggedGpuReal = true;
							GpuTileResult gpuTileTemperature = _sensors.GetGpuTileTemperature();
							AddLog("\ud83d\udfe2 Đã liên kết cảm biến nhiệt độ GPU" + ((gpuTileTemperature.Detail.Length > 0) ? (" (" + gpuTileTemperature.Detail + ")") : "") + ".");
						}
						SensorReading[] snap = _sensors.Latest ?? new SensorReading[0];
						UpdateTiles(snap);
						UpdateStatus(snap, CpuThermal.Current);
					}
				}
				catch (Exception ex2)
				{
					Diag.Silent("StressTestWindow.OnSensorsChanged.UI", ex2);
				}
			}), DispatcherPriority.Background);
		}
		catch (Exception ex)
		{
			Diag.Silent("StressTestWindow.OnSensorsChanged", ex);
		}
	}

	private void OnThemeChanged()
	{
		ChartSeries orAdd = UsageChart.GetOrAdd("CPU Load", out var _);
		orAdd.Color = ThemeManager.ColorOf("LoadBrush", orAdd.Color);
		Recolor(UsageLegend.Children.OfType<CheckBox>(), UsageChart);
		RecolorCores();
		foreach (ChartSeries item in TempChart.Series)
		{
			if (_dots.TryGetValue(item.Name, out var value))
			{
				value.Fill = new SolidColorBrush(item.Color);
			}
		}
		RebuildActiveLegend();
		UsageChart.InvalidateVisual();
		TempChart.InvalidateVisual();
		static void Recolor(IEnumerable<CheckBox> boxes, AidaChart chart)
		{
			foreach (CheckBox cb in boxes)
			{
				ChartSeries chartSeries = chart.Series.FirstOrDefault((ChartSeries x) => x.Name == ((cb.Tag as string) ?? (cb.Content as string)));
				if (chartSeries != null)
				{
					cb.Foreground = new SolidColorBrush(chartSeries.Color);
				}
			}
		}
	}

	private void SetState(string text, string kind)
	{
		TxtState.Text = text;
		StatePill.Background = Res(kind + "BgBrush");
		TxtState.Foreground = ((kind == "Na") ? Res("TextMutedBrush") : Res(kind + "Brush"));
	}

	private DataGrid MakeGrid(IEnumerable<SensorRow> src, bool withKind)
	{
		DataGrid g = new DataGrid
		{
			ItemsSource = src,
			BorderThickness = new Thickness(0.0)
		};
		Col("Cảm biến", "Name", new DataGridLength(1.0, DataGridLengthUnitType.Star));
		if (withKind)
		{
			Col("Loại", "KindText", new DataGridLength(90.0));
		}
		Col("Thiết bị", "Hardware", new DataGridLength(200.0));
		Col("Hiện tại", "Value", new DataGridLength(110.0));
		Col("Thấp nhất", "Min", new DataGridLength(110.0));
		Col("Cao nhất", "Max", new DataGridLength(110.0));
		Col("Trung bình", "Avg", new DataGridLength(110.0));
		return g;
		void Col(string h, string path, DataGridLength w)
		{
			g.Columns.Add(new DataGridTextColumn
			{
				Header = h,
				Binding = new Binding(path),
				Width = w
			});
		}
	}

	private void AddSensorTab(string header, SensorKind kind, string icon, TabControl target)
	{
		ObservableCollection<SensorRow> observableCollection = new ObservableCollection<SensorRow>();
		_lists[kind] = observableCollection;
		TextBlock textBlock = new TextBlock
		{
			Foreground = Res("TextMutedBrush"),
			Background = Res("Surface2Brush"),
			TextWrapping = TextWrapping.Wrap,
			Padding = new Thickness(12.0, 9.0, 12.0, 9.0),
			Margin = new Thickness(8.0),
			Visibility = Visibility.Visible
		};
		_notes[kind] = textBlock;
		DockPanel dockPanel = new DockPanel
		{
			Background = Brushes.Transparent
		};
		DockPanel.SetDock(textBlock, Dock.Top);
		dockPanel.Children.Add(textBlock);
		if (kind == SensorKind.Fan)
		{
			BuildFanView(dockPanel, observableCollection);
		}
		else
		{
			dockPanel.Children.Add(MakeGrid(observableCollection, withKind: false));
		}
		TabItem tabItem = new TabItem
		{
			Header = header,
			Content = dockPanel,
			Tag = kind
		};
		Ui.SetIcon(tabItem, icon);
		target.Items.Add(tabItem);
	}

	private void AddStatsTab(TabControl target)
	{
		TabItem tabItem = new TabItem
		{
			Header = "Thống kê",
			Content = MakeGrid(_stats, withKind: true),
			Tag = "stats"
		};
		Ui.SetIcon(tabItem, "stats");
		target.Items.Add(tabItem);
	}

	private object CurrentTableTag()
	{
		object obj = (Tabs.SelectedItem as TabItem)?.Tag;
		if (obj as string == "adv")
		{
			obj = (_advTabs?.SelectedItem as TabItem)?.Tag;
		}
		return obj;
	}

	private void AddLogTab()
	{
		ListBox content = new ListBox
		{
			ItemsSource = _log,
			FontFamily = new FontFamily("Consolas"),
			BorderThickness = new Thickness(0.0)
		};
		TabItem tabItem = new TabItem
		{
			Header = "Nhật ký",
			Content = content,
			Tag = "log"
		};
		Ui.SetIcon(tabItem, "log");
		Tabs.Items.Add(tabItem);
	}

	private void AddLog(string s)
	{
		_log.Add($"[{DateTime.Now:HH:mm:ss}] {s}");
	}

	private void BuildFanView(DockPanel panel, ObservableCollection<SensorRow> list)
	{
		_fanDcmPanel = new DockPanel
		{
			Margin = new Thickness(8.0, 8.0, 8.0, 0.0),
			LastChildFill = true,
			Visibility = Visibility.Collapsed
		};
		_fanDcmBtn = new Button
		{
			Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		DockPanel.SetDock(_fanDcmBtn, Dock.Right);
		_fanDcmBtn.Click += async (object s, RoutedEventArgs e) =>
		{
			await DcmInstallUi.RunAsync(this, _fanDcmBtn, _fanDcmStatus);
		};
		_fanDcmNote = new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			Foreground = Res("WarnBrush")
		};
		_fanDcmStatus = new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.0,
			Visibility = Visibility.Collapsed,
			Foreground = Res("TextMutedBrush")
		};
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(_fanDcmNote);
		stackPanel.Children.Add(_fanDcmStatus);
		_fanDcmPanel.Children.Add(_fanDcmBtn);
		_fanDcmPanel.Children.Add(stackPanel);
		DockPanel.SetDock(_fanDcmPanel, Dock.Top);
		panel.Children.Add(_fanDcmPanel);
		_fanCards = new WrapPanel
		{
			Margin = new Thickness(8.0, 8.0, 8.0, 0.0)
		};
		DockPanel.SetDock(_fanCards, Dock.Top);
		panel.Children.Add(_fanCards);
		Border border = new Border
		{
			BorderBrush = Res("LineBrush"),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Margin = new Thickness(8.0),
			Padding = new Thickness(10.0, 8.0, 10.0, 6.0),
			Background = Res("SurfaceBrush")
		};
		DockPanel dockPanel = new DockPanel();
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		TextBlock element = new TextBlock
		{
			Text = L("Tốc độ quạt theo thời gian (vòng / phút)", "Fan speed over time (RPM)"),
			FontWeight = FontWeights.SemiBold,
			Foreground = Res("TextBrush"),
			VerticalAlignment = VerticalAlignment.Center
		};
		_fanLegend = new WrapPanel
		{
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Center
		};
		DockPanel.SetDock(_fanLegend, Dock.Right);
		dockPanel2.Children.Add(_fanLegend);
		dockPanel2.Children.Add(element);
		DockPanel.SetDock(dockPanel2, Dock.Top);
		dockPanel.Children.Add(dockPanel2);
		_fanChart = new AidaChart
		{
			MinHeight = 190.0,
			Unit = "RPM",
			YMin = 0.0,
			YMax = 3000.0,
			AutoMax = true,
			SecondsPerPoint = 0.5,
			ValueFormat = "F0"
		};
		AutomationProperties.SetName(_fanChart, L("Biểu đồ tốc độ quạt theo thời gian", "Fan speed over time chart"));
		dockPanel.Children.Add(_fanChart);
		border.Child = dockPanel;
		DockPanel.SetDock(border, Dock.Top);
		panel.Children.Add(border);
		panel.Children.Add(MakeGrid(list, withKind: false));
	}

	private void UpdateFan(SensorReading r)
	{
		if (_fanChart != null)
		{
			string text = r.Name ?? "Fan";
			_fanChart.Add(text, r.Value, out var created);
			bool created2;
			if (created)
			{
				ChartSeries orAdd = _fanChart.GetOrAdd(text, out created2);
				orAdd.Smooth = true;
				orAdd.Fill = _fanStats.Count == 0;
				AddLegend(_fanLegend, _fanChart, text);
			}
			if (!_fanStats.TryGetValue(text, out var value))
			{
				value = NewFanCard(text, created ? _fanChart.GetOrAdd(text, out created2).Color : Colors.SteelBlue);
				_fanStats[text] = value;
			}
			double value2 = r.Value;
			value.Min = Math.Min(value.Min, value2);
			value.Max = Math.Max(value.Max, value2);
			value.Sum += value2;
			value.N++;
			value.Value.Text = value2.ToString("N0", CultureInfo.InvariantCulture) + " RPM";
			value.Stats.Text = L($"Min {value.Min:N0} · TB {value.Sum / (double)value.N:N0} · Max {value.Max:N0}", $"Min {value.Min:N0} · Avg {value.Sum / (double)value.N:N0} · Max {value.Max:N0}");
			double num = ((value.Max > 0.0) ? Math.Max(0.0, Math.Min(1.0, value2 / value.Max)) : 0.0);
			value.Bar.Width = Math.Max(0.0, ((value.BarHost.ActualWidth > 0.0) ? value.BarHost.ActualWidth : 200.0) * num);
			AutomationProperties.SetName(value.Card, L($"{text}: {value2:N0} vòng / phút", $"{text}: {value2:N0} RPM"));
		}
	}

	private FanStat NewFanCard(string name, Color color)
	{
		FanStat fanStat = new FanStat();
		StackPanel stackPanel = new StackPanel();
		DockPanel dockPanel = new DockPanel();
		Border element = new Border
		{
			Width = 10.0,
			Height = 10.0,
			CornerRadius = new CornerRadius(5.0),
			Background = new SolidColorBrush(color),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		dockPanel.Children.Add(element);
		dockPanel.Children.Add(new TextBlock
		{
			Text = name,
			FontWeight = FontWeights.SemiBold,
			Foreground = Res("TextBrush"),
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		stackPanel.Children.Add(dockPanel);
		fanStat.Value = new TextBlock
		{
			FontSize = 26.0,
			FontWeight = FontWeights.Bold,
			Foreground = Res("TextBrush"),
			Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
		};
		stackPanel.Children.Add(fanStat.Value);
		fanStat.BarHost = new Grid
		{
			Height = 6.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 2.0)
		};
		fanStat.BarHost.Children.Add(new Border
		{
			Background = Res("LineBrush"),
			CornerRadius = new CornerRadius(3.0)
		});
		fanStat.Bar = new Border
		{
			Background = new SolidColorBrush(color),
			CornerRadius = new CornerRadius(3.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			Width = 0.0
		};
		fanStat.BarHost.Children.Add(fanStat.Bar);
		stackPanel.Children.Add(fanStat.BarHost);
		stackPanel.Children.Add(new TextBlock
		{
			Text = L("so với mức cao nhất đã đo trong phiên", "vs. highest speed measured this session"),
			FontSize = 11.0,
			Foreground = Res("TextMutedBrush"),
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		});
		fanStat.Stats = new TextBlock
		{
			FontSize = 12.0,
			Foreground = Res("TextMutedBrush")
		};
		stackPanel.Children.Add(fanStat.Stats);
		fanStat.Card = new Border
		{
			Child = stackPanel,
			Width = 260.0,
			Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			BorderBrush = Res("LineBrush"),
			Background = Res("SurfaceBrush")
		};
		_fanCards.Children.Add(fanStat.Card);
		return fanStat;
	}

	private void AddLegend(WrapPanel panel, AidaChart chart, string name)
	{
		ChartSeries s = chart.GetOrAdd(name, out var _);
		CheckBox checkBox = new CheckBox
		{
			Content = name,
			Tag = name,
			IsChecked = s.Visible,
			Margin = new Thickness(0.0, 0.0, 14.0, 3.0),
			Foreground = new SolidColorBrush(s.Color),
			FontWeight = FontWeights.SemiBold
		};
		checkBox.Checked += (object a, RoutedEventArgs b) =>
		{
			if (!_suppress)
			{
				s.Visible = true;
				chart.InvalidateVisual();
			}
		};
		checkBox.Unchecked += (object a, RoutedEventArgs b) =>
		{
			if (!_suppress)
			{
				s.Visible = false;
				chart.InvalidateVisual();
			}
		};
		panel.Children.Add(checkBox);
	}

	private static string ChartLabel(SensorReading r)
	{
		if (r.Kind != SensorKind.Temperature)
		{
			return null;
		}
		if (TempScale.IsThresholdName(r.Name))
		{
			return null;
		}
		string text = (r.Name ?? "").Trim();
		if (r.HardwareType == "Cpu")
		{
			if (Has(r, "Distance") || Has(r, "TjMax"))
			{
				return null;
			}
			if (Has(r, "Package"))
			{
				return "CPU cả chip (Package)";
			}
			if (text.EndsWith("Core Max", StringComparison.OrdinalIgnoreCase))
			{
				return "CPU nhân nóng nhất (Core Max)";
			}
			if (text.EndsWith("Core Average", StringComparison.OrdinalIgnoreCase))
			{
				return "CPU trung bình các nhân";
			}
			if (Has(r, "Tctl") || Has(r, "Tdie"))
			{
				return "CPU cả chip (" + text + ")";
			}
			Match match = RxCoreSeries.Match(text);
			if (match.Success)
			{
				return "CPU nhân " + ((match.Groups["pe"].Success && match.Groups["pe"].Value.Length > 0) ? match.Groups["pe"].Value.ToUpperInvariant() : "") + match.Groups["n"].Value;
			}
			Match match2 = RxCcdSeries.Match(text);
			if (match2.Success)
			{
				return "CPU cụm nhân CCD" + match2.Groups["n"].Value;
			}
			return "CPU " + Regex.Replace(text, "^CPU\\s+", "");
		}
		if (r.HardwareType == "Storage")
		{
			string text2 = DiskViewModel.ShortModel(r.Hardware ?? "Ổ cứng");
			if (text == "Temperature" || text == "Composite Temperature")
			{
				return "Ổ cứng " + text2;
			}
			return "Ổ cứng " + text2 + " (" + text.Replace("Temperature", "cảm biến").Trim() + ")";
		}
		if (r.HardwareType == "Acpi")
		{
			return "Bo mạch / BIOS: " + text;
		}
		if (r.HardwareType != null && r.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase))
		{
			string text3 = (QuickSpecs.IsDiscreteGpu(r.Hardware) ? "Card đồ họa rời" : "Card đồ họa onboard");
			string text4;
			if (text.Equals("GPU Core", StringComparison.OrdinalIgnoreCase) || text.Equals("GPU", StringComparison.OrdinalIgnoreCase))
			{
				text4 = "lõi";
			}
			else if (Has(r, "Hot Spot"))
			{
				text4 = "điểm nóng nhất (Hot Spot)";
			}
			else
			{
				text4 = (Has(r, "Memory") ? "bộ nhớ VRAM" : Regex.Replace(text, "^GPU\\s+", ""));
			}
			return text3 + " - " + text4;
		}
		return null;
	}

	private static string SeriesHelp(string label)
	{
		if (label.StartsWith("CPU cả chip"))
		{
			return "Nhiệt độ của cả con chip CPU - con số quan trọng nhất. Trên 90 °C khi test là nóng.";
		}
		if (label.StartsWith("CPU nhân nóng nhất"))
		{
			return "Nhân đang nóng nhất trong các nhân CPU tại từng thời điểm.";
		}
		if (label.StartsWith("CPU trung bình"))
		{
			return "Trung bình nhiệt độ của tất cả các nhân CPU.";
		}
		if (label.StartsWith("CPU nhân") || label.StartsWith("CPU cụm"))
		{
			return "Nhiệt độ của riêng nhân này. P = nhân hiệu năng cao, E = nhân tiết kiệm điện (CPU Intel đời 12 trở lên).";
		}
		if (label.StartsWith("Card đồ họa"))
		{
			return "Nhiệt độ card đồ họa (GPU). Lõi trên 85 - 90 °C khi test là nóng.";
		}
		if (label.StartsWith("Ổ cứng"))
		{
			return "Nhiệt độ ổ cứng. SSD trên 70 °C dễ tự giảm tốc độ.";
		}
		if (label.StartsWith("Bo mạch"))
		{
			return "Cảm biến nhiệt chung do BIOS công bố (không phải nhiệt từng linh kiện).";
		}
		return label;
	}

	private static string GroupOfLabel(string label)
	{
		if (label.StartsWith("CPU nhân ") || label.StartsWith("CPU cụm"))
		{
			return "CPU - từng nhân";
		}
		if (label.StartsWith("CPU"))
		{
			return "CPU - tổng quát";
		}
		if (label.StartsWith("Card đồ họa"))
		{
			return "Card đồ họa";
		}
		if (label.StartsWith("Ổ cứng"))
		{
			return "Ổ cứng";
		}
		return "Bo mạch / BIOS";
	}

	private static int CoreOrder(string label)
	{
		Match match = Regex.Match(label ?? "", "^CPU (?:nhân (?<pe>[PE]?)(?<n>\\d+)|cụm nhân CCD(?<c>\\d+))");
		if (!match.Success)
		{
			return 100000;
		}
		if (match.Groups["c"].Success && match.Groups["c"].Value.Length > 0)
		{
			return 5000 + int.Parse(match.Groups["c"].Value, Inv);
		}
		int num = int.Parse(match.Groups["n"].Value, Inv);
		string value = match.Groups["pe"].Value;
		return ((!(value == "P")) ? ((value == "E") ? 1000 : 2000) : 0) + num;
	}

	private static string ShortSeriesText(string name, string group)
	{
		if (group == "CPU - từng nhân" && name.StartsWith("CPU "))
		{
			string text = name.Substring(4);
			return char.ToUpper(text[0]) + text.Substring(1);
		}
		return name;
	}

	private void AddTempSeries(string name, string group)
	{
		ChartSeries s = TempChart.GetOrAdd(name, out var _);
		_seriesGroup[name] = group;
		if (!_groupPanels.TryGetValue(group, out var value))
		{
			value = ((group == "CPU - từng nhân") ? ((Panel)new UniformGrid
			{
				Columns = 5
			}) : ((Panel)new WrapPanel()));
			_groupPanels[group] = value;
			Border border = new Border
			{
				CornerRadius = new CornerRadius(10.0),
				BorderThickness = new Thickness(1.0),
				Padding = new Thickness(14.0, 10.0, 14.0, 8.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				Tag = group
			};
			border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
			border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
			StackPanel stackPanel = new StackPanel();
			DockPanel dockPanel = new DockPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
			};
			Button button = new Button
			{
				Content = "Tắt cả nhóm",
				Padding = new Thickness(10.0, 2.0, 10.0, 2.0),
				FontSize = 11.5,
				Margin = new Thickness(6.0, 0.0, 0.0, 0.0)
			};
			Button button2 = new Button
			{
				Content = "Bật cả nhóm",
				Padding = new Thickness(10.0, 2.0, 10.0, 2.0),
				FontSize = 11.5
			};
			button2.Click += (object a, RoutedEventArgs b) =>
			{
				SetGroupVisible(group, on: true);
			};
			button.Click += (object a, RoutedEventArgs b) =>
			{
				SetGroupVisible(group, on: false);
			};
			DockPanel.SetDock(button, Dock.Right);
			DockPanel.SetDock(button2, Dock.Right);
			dockPanel.Children.Add(button);
			dockPanel.Children.Add(button2);
			TextBlock element = new TextBlock
			{
				Text = group,
				FontWeight = FontWeights.Bold,
				FontSize = 13.0,
				VerticalAlignment = VerticalAlignment.Center
			};
			TextBlock textBlock = new TextBlock
			{
				FontSize = 12.0,
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			_groupCount[group] = textBlock;
			StackPanel stackPanel2 = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel2.Children.Add(element);
			stackPanel2.Children.Add(textBlock);
			dockPanel.Children.Add(stackPanel2);
			stackPanel.Children.Add(dockPanel);
			stackPanel.Children.Add(value);
			border.Child = stackPanel;
			int num = Array.IndexOf(GroupOrderT, group);
			int num2;
			for (num2 = 0; num2 < SeriesGroups.Children.Count && (!(SeriesGroups.Children[num2] is Border { Tag: string tag }) || Array.IndexOf(GroupOrderT, tag) <= num); num2++)
			{
			}
			SeriesGroups.Children.Insert(num2, border);
		}
		Ellipse ellipse = new Ellipse
		{
			Width = 10.0,
			Height = 10.0,
			Fill = new SolidColorBrush(s.Color),
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		_dots[name] = ellipse;
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel3.Children.Add(ellipse);
		stackPanel3.Children.Add(new TextBlock
		{
			Text = ShortSeriesText(name, group),
			VerticalAlignment = VerticalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		CheckBox checkBox = new CheckBox
		{
			Content = stackPanel3,
			Tag = name,
			IsChecked = s.Visible,
			Margin = new Thickness(0.0, 0.0, 14.0, 6.0),
			MinWidth = ((!(group == "CPU - từng nhân")) ? 200 : 0),
			ToolTip = name + "\n" + SeriesHelp(name),
			VerticalContentAlignment = VerticalAlignment.Center
		};
		checkBox.Checked += (object a, RoutedEventArgs b) =>
		{
			if (!_suppress)
			{
				s.Visible = true;
				SetCustomMode();
			}
		};
		checkBox.Unchecked += (object a, RoutedEventArgs b) =>
		{
			if (!_suppress)
			{
				s.Visible = false;
				SetCustomMode();
			}
		};
		int num3 = value.Children.Count;
		if (group == "CPU - từng nhân")
		{
			int num4 = CoreOrder(name);
			for (num3 = 0; num3 < value.Children.Count && value.Children[num3] is CheckBox checkBox2; num3++)
			{
				if (CoreOrder(checkBox2.Tag as string) > num4)
				{
					break;
				}
			}
		}
		value.Children.Insert(num3, checkBox);
		_legend[name] = checkBox;
		if (group == "CPU - từng nhân")
		{
			RecolorCores();
		}
	}

	private void RecolorCores()
	{
		List<ChartSeries> list = (from x in TempChart.Series
			where _seriesGroup.TryGetValue(x.Name, out var value2) && value2 == "CPU - từng nhân"
			orderby CoreOrder(x.Name)
			select x).ToList();
		int count = list.Count;
		if (count == 0)
		{
			return;
		}
		bool isDark = ThemeManager.IsDark;
		for (int num = 0; num < count; num++)
		{
			double h = ((double)num * 360.0 / (double)count + 200.0) % 360.0;
			double l;
			if (isDark)
			{
				l = ((num % 2 == 0) ? 0.62 : 0.7);
			}
			else
			{
				l = ((num % 2 == 0) ? 0.42 : 0.5);
			}
			Color color = Hsl(h, 0.78, l);
			list[num].Color = color;
			if (_dots.TryGetValue(list[num].Name, out var value))
			{
				value.Fill = new SolidColorBrush(color);
			}
		}
		RebuildActiveLegend();
		TempChart.InvalidateVisual();
	}

	private static Color Hsl(double h, double s, double l)
	{
		double num = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
		double num2 = num * (1.0 - Math.Abs(h / 60.0 % 2.0 - 1.0));
		double m = l - num / 2.0;
		double v;
		double v2;
		double v3;
		if (h < 60.0)
		{
			v = num;
			v2 = num2;
			v3 = 0.0;
		}
		else if (h < 120.0)
		{
			v = num2;
			v2 = num;
			v3 = 0.0;
		}
		else if (h < 180.0)
		{
			v = 0.0;
			v2 = num;
			v3 = num2;
		}
		else if (h < 240.0)
		{
			v = 0.0;
			v2 = num2;
			v3 = num;
		}
		else if (h < 300.0)
		{
			v = num2;
			v2 = 0.0;
			v3 = num;
		}
		else
		{
			v = num;
			v2 = 0.0;
			v3 = num2;
		}
		return Color.FromRgb(B(v), B(v2), B(v3));
		byte B(double num3)
		{
			return (byte)Math.Max(0.0, Math.Min(255.0, Math.Round((num3 + m) * 255.0)));
		}
	}

	private void SetGroupVisible(string group, bool on)
	{
		_suppress = true;
		try
		{
			foreach (ChartSeries item in TempChart.Series)
			{
				if (_seriesGroup.TryGetValue(item.Name, out var value) && !(value != group))
				{
					item.Visible = on;
					if (_legend.TryGetValue(item.Name, out var value2))
					{
						value2.IsChecked = on;
					}
				}
			}
		}
		finally
		{
			_suppress = false;
		}
		SetCustomMode();
	}

	private void SetCustomMode()
	{
		_tempMode = 3;
		_customSeries = true;
		_suppress = true;
		try
		{
			RdoPreset3.IsChecked = true;
		}
		finally
		{
			_suppress = false;
		}
		OnSeriesVisibilityChanged();
	}

	private void OnSeriesVisibilityChanged()
	{
		RebuildActiveLegend();
		UpdatePickerText();
		TempChart.InvalidateVisual();
	}

	private void UpdatePickerText()
	{
		int num = Enumerable.Count(TempChart.Series, (ChartSeries x) => x.Visible);
		string text = ((_tempMode >= 0 && _tempMode < PresetNames.Length) ? PresetNames[_tempMode] : "Tự chọn");
		BtnSeriesPicker.Content = "\ud83d\udcc8  Đồ thị nhiệt: " + text + " · " + num + " đường  ▾";
		TxtSeriesCount.Text = "Đang hiện " + num + " / " + TempChart.Series.Count + " đường trên đồ thị";
		foreach (KeyValuePair<string, TextBlock> item in _groupCount)
		{
			int num2 = 0;
			int num3 = 0;
			foreach (ChartSeries item2 in TempChart.Series)
			{
				if (_seriesGroup.TryGetValue(item2.Name, out var value) && value == item.Key)
				{
					num2++;
					if (item2.Visible)
					{
						num3++;
					}
				}
			}
			item.Value.Text = num3 + " / " + num2 + " đang bật";
		}
		TxtAutoDesc.Text = "Đang chọn: " + LoadTargetText() + ".\nCPU → cả chip + từng nhân · GPU → card đồ họa · Đĩa → ổ cứng.";
	}

	private string LoadTargetText()
	{
		List<string> list = new List<string>();
		if (ChkCpu.IsChecked == true || ChkFpu.IsChecked == true || ChkCache.IsChecked == true)
		{
			list.Add("CPU");
		}
		if (ChkMem.IsChecked == true)
		{
			list.Add("RAM");
		}
		if (ChkDisk.IsChecked == true)
		{
			list.Add("Đĩa");
		}
		if (ChkGpu.IsChecked == true)
		{
			list.Add("GPU");
		}
		if (list.Count != 0)
		{
			return string.Join(" + ", list);
		}
		return "chưa chọn đối tượng tải";
	}

	private void RebuildActiveLegend()
	{
		TempLegend.Children.Clear();
		List<ChartSeries> list = TempChart.Series.Where((ChartSeries x) => x.Visible).ToList();
		List<ChartSeries> list2 = list.Where((ChartSeries x) => _seriesGroup.TryGetValue(x.Name, out var value) && value == "CPU - từng nhân").ToList();
		foreach (ChartSeries item in list)
		{
			if (list2.Count > 4 && list2.Contains(item))
			{
				if (item == list2[0])
				{
					Border border = MakeChip(null, "CPU từng nhân (" + list2.Count + " đường)", "Mỗi nhân 1 màu riêng - bấm \"Xem từng nhân\" để xem số cụ thể.\n(Bấm để ẩn các đường từng nhân)");
					border.MouseLeftButtonUp += (object a, MouseButtonEventArgs b) =>
					{
						SetGroupVisible("CPU - từng nhân", on: false);
					};
					TempLegend.Children.Add(border);
				}
				continue;
			}
			Border border2 = MakeChip(item.Color, item.Name, SeriesHelp(item.Name) + "\n(Bấm để ẩn đường này)");
			string nm = item.Name;
			border2.MouseLeftButtonUp += (object a, MouseButtonEventArgs b) =>
			{
				if (_legend.TryGetValue(nm, out var value))
				{
					value.IsChecked = false;
				}
			};
			TempLegend.Children.Add(border2);
		}
		if (TempLegend.Children.Count == 0)
		{
			TextBlock textBlock = new TextBlock
			{
				Text = ((TempChart.Series.Count == 0) ? "Đang chờ cảm biến nhiệt..." : "Chưa chọn đường nào - bấm nút bên trái để chọn"),
				FontSize = 11.5,
				FontStyle = FontStyles.Italic,
				Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
				TextWrapping = TextWrapping.Wrap
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			TempLegend.Children.Add(textBlock);
		}
	}

	private Border MakeChip(Color? color, string text, string tip)
	{
		Border border = new Border();
		border.CornerRadius = new CornerRadius(9.0);
		border.Padding = new Thickness(7.0, 1.0, 8.0, 1.0);
		border.Margin = new Thickness(0.0, 0.0, 6.0, 4.0);
		border.BorderThickness = new Thickness(1.0);
		border.Cursor = Cursors.Hand;
		border.ToolTip = tip;
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		if (color.HasValue)
		{
			stackPanel.Children.Add(new Ellipse
			{
				Width = 8.0,
				Height = 8.0,
				Fill = new SolidColorBrush(color.Value),
				Margin = new Thickness(0.0, 0.0, 5.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			});
		}
		else
		{
			LinearGradientBrush linearGradientBrush = new LinearGradientBrush
			{
				StartPoint = new Point(0.0, 0.0),
				EndPoint = new Point(1.0, 1.0)
			};
			linearGradientBrush.GradientStops.Add(new GradientStop(Hsl(200.0, 0.78, 0.55), 0.0));
			linearGradientBrush.GradientStops.Add(new GradientStop(Hsl(320.0, 0.78, 0.55), 0.5));
			linearGradientBrush.GradientStops.Add(new GradientStop(Hsl(60.0, 0.78, 0.55), 1.0));
			stackPanel.Children.Add(new Ellipse
			{
				Width = 8.0,
				Height = 8.0,
				Fill = linearGradientBrush,
				Margin = new Thickness(0.0, 0.0, 5.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			});
		}
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			FontSize = 11.5,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (color.HasValue)
		{
			textBlock.Foreground = new SolidColorBrush(color.Value);
		}
		else
		{
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		}
		stackPanel.Children.Add(textBlock);
		border.Child = stackPanel;
		return border;
	}

	private HashSet<string> PresetSet(int mode)
	{
		List<string> all = TempChart.Series.Select((ChartSeries x) => x.Name).ToList();
		HashSet<string> res = new HashSet<string>();
		switch (mode)
		{
		case 2:
			foreach (string item in all)
			{
				res.Add(item);
			}
			break;
		case 0:
			if (ChkCpu.IsChecked == true || ChkFpu.IsChecked == true || ChkCache.IsChecked == true || ChkMem.IsChecked == true)
			{
				foreach (string item2 in CpuLines(all, CpuMain(), AppSettings.StressCpuLines))
				{
					Add(item2);
				}
			}
			if (ChkGpu.IsChecked == true)
			{
				Add(GpuMain());
			}
			if (ChkDisk.IsChecked == true)
			{
				foreach (string item3 in all)
				{
					if (G(item3) == "Ổ cứng")
					{
						res.Add(item3);
					}
				}
			}
			if (res.Count == 0)
			{
				Add(CpuMain());
				Add(GpuMain());
			}
			break;
		default:
			Add(CpuMain());
			Add(GpuMain());
			break;
		}
		return res;
		void Add(string n)
		{
			if (n != null)
			{
				res.Add(n);
			}
		}
		string CpuMain()
		{
			return all.FirstOrDefault((string n) => n.StartsWith("CPU cả chip (Package)")) ?? all.FirstOrDefault((string n) => n.StartsWith("CPU cả chip")) ?? all.FirstOrDefault((string n) => n.StartsWith("CPU nhân nóng nhất")) ?? all.FirstOrDefault((string n) => G(n) == "CPU - tổng quát") ?? all.FirstOrDefault((string n) => G(n) == "Bo mạch / BIOS");
		}
		string G(string n)
		{
			if (!_seriesGroup.TryGetValue(n, out var value))
			{
				return GroupOfLabel(n);
			}
			return value;
		}
		string GpuMain()
		{
			return all.FirstOrDefault((string n) => n.StartsWith("Card đồ họa rời - lõi")) ?? all.FirstOrDefault((string n) => n.StartsWith("Card đồ họa rời")) ?? all.FirstOrDefault((string n) => n.StartsWith("Card đồ họa onboard - lõi")) ?? all.FirstOrDefault((string n) => G(n) == "Card đồ họa");
		}
	}

	private List<string> CpuLines(List<string> all, string main, int n)
	{
		List<string> order = new List<string>();
		Push(main);
		Push(all.FirstOrDefault((string x) => x.StartsWith("CPU nhân nóng nhất")));
		Push(all.FirstOrDefault((string x) => x.StartsWith("CPU trung bình các nhân")));
		foreach (string item in all.Where((string x) => G(x) == "CPU - từng nhân").OrderBy((string x) => x, StringComparer.Ordinal))
		{
			Push(item);
		}
		return order.Take(Math.Max(1, Math.Min(4, n))).ToList();
		string G(string x)
		{
			if (!_seriesGroup.TryGetValue(x, out var value))
			{
				return GroupOfLabel(x);
			}
			return value;
		}
		void Push(string x)
		{
			if (x != null && !order.Contains(x))
			{
				order.Add(x);
			}
		}
	}

	private void CboCpuLines_Changed(object sender, SelectionChangedEventArgs e)
	{
		if (_suppress || CboCpuLines.SelectedIndex < 0)
		{
			return;
		}
		AppSettings.StressCpuLines = CboCpuLines.SelectedIndex + 1;
		if (_tempMode != 0)
		{
			_tempMode = 0;
			_customSeries = false;
			_suppress = true;
			try
			{
				RdoPreset0.IsChecked = true;
			}
			finally
			{
				_suppress = false;
			}
		}
		ApplyTempMode();
	}

	private void ApplyTempMode()
	{
		if (_tempMode == 3)
		{
			OnSeriesVisibilityChanged();
			return;
		}
		HashSet<string> hashSet = PresetSet(_tempMode);
		_suppress = true;
		try
		{
			foreach (ChartSeries item in TempChart.Series)
			{
				bool value = (item.Visible = hashSet.Contains(item.Name));
				if (_legend.TryGetValue(item.Name, out var value2))
				{
					value2.IsChecked = value;
				}
			}
		}
		finally
		{
			_suppress = false;
		}
		OnSeriesVisibilityChanged();
	}

	private void RdoPreset_Checked(object sender, RoutedEventArgs e)
	{
		if (!_suppress && sender is RadioButton radioButton && int.TryParse(radioButton.Tag as string, out var result))
		{
			_tempMode = result;
			_customSeries = result == 3;
			ApplyTempMode();
		}
	}

	private void LoadTarget_Changed(object sender, RoutedEventArgs e)
	{
		if (_tempMode == 0)
		{
			ApplyTempMode();
		}
		else
		{
			UpdatePickerText();
		}
	}

	private void BtnClearSeries_Click(object sender, RoutedEventArgs e)
	{
		_suppress = true;
		try
		{
			foreach (ChartSeries item in TempChart.Series)
			{
				item.Visible = false;
				if (_legend.TryGetValue(item.Name, out var value))
				{
					value.IsChecked = false;
				}
			}
		}
		finally
		{
			_suppress = false;
		}
		SetCustomMode();
	}

	private void ShowOverlay(Grid overlay)
	{
		SeriesOverlay.Visibility = ((overlay != SeriesOverlay) ? Visibility.Collapsed : Visibility.Visible);
		CoreOverlay.Visibility = ((overlay != CoreOverlay) ? Visibility.Collapsed : Visibility.Visible);
		if (overlay != null)
		{
			overlay.Opacity = 0.0;
			overlay.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(140L)));
		}
	}

	private void BtnSeriesPicker_Click(object sender, RoutedEventArgs e)
	{
		UpdatePickerText();
		ShowOverlay(SeriesOverlay);
	}

	private void BtnCoreDetail_Click(object sender, RoutedEventArgs e)
	{
		ShowOverlay(CoreOverlay);
	}

	private void BtnCloseOverlay_Click(object sender, RoutedEventArgs e)
	{
		ShowOverlay(null);
	}

	private void Overlay_MouseDown(object sender, MouseButtonEventArgs e)
	{
		if (e.OriginalSource == sender)
		{
			ShowOverlay(null);
		}
	}

	private void Dialog_MouseDown(object sender, MouseButtonEventArgs e)
	{
		e.Handled = true;
	}

	private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Escape && (SeriesOverlay.Visibility == Visibility.Visible || CoreOverlay.Visibility == Visibility.Visible))
		{
			ShowOverlay(null);
			e.Handled = true;
		}
	}

	private void OnTick(object sender, EventArgs e)
	{
		bool flag = WindowState == WindowState.Minimized;
		int selectedIndex = Tabs.SelectedIndex;
		object obj = CurrentTableTag();
		SensorReading[] latest = _sensors.Latest;
		SensorReading[] array = latest;
		foreach (SensorReading sensorReading in array)
		{
			if (!_rows.TryGetValue(sensorReading.Key, out var value))
			{
				if (sensorReading.Kind == SensorKind.Voltage && Math.Abs(sensorReading.Value) < 0.001)
				{
					continue;
				}
				value = new SensorRow(sensorReading);
				_rows[sensorReading.Key] = value;
				if (_lists.TryGetValue(sensorReading.Kind, out var value2))
				{
					value2.Add(value);
				}
				_stats.Add(value);
				value.Update(sensorReading);
			}
			else if (!flag && (obj as string == "stats" || (obj is SensorKind sensorKind && sensorKind == sensorReading.Kind)))
			{
				value.Update(sensorReading);
			}
			if (sensorReading.Kind == SensorKind.Fan)
			{
				UpdateFan(sensorReading);
			}
			string label = ChartLabel(sensorReading);
			if (label == null)
			{
				continue;
			}
			if (label.StartsWith("Card đồ họa"))
			{
				_gpuLabelsTick.Add(label);
			}
			TempChart.Add(label, sensorReading.Value, out var created);
			if (created)
			{
				ChartSeries chartSeries = TempChart.Series.First((ChartSeries x) => x.Name == label);
				string text = GroupOfLabel(label);
				chartSeries.Visible = false;
				AddTempSeries(label, text);
				if (_customSeries)
				{
					chartSeries.Visible = false;
					OnSeriesVisibilityChanged();
				}
				else
				{
					ApplyTempMode();
				}
			}
		}
		AddGpuTileSeries();
		_gpuLabelsTick.Clear();
		UsageChart.Add("CPU Load", _sensors.CpuLoad, out var created2);
		ThrottleStatus current = CpuThermal.Current;
		bool active = current.Active;
		bool flag2 = (from x in latest
			where x.Kind == SensorKind.Temperature && x.HardwareType == "Cpu" && !TempScale.IsThresholdName(x.Name)
			select x.Value).DefaultIfEmpty(0.0).Max() >= 95.0;
		string text2 = ((current.Trigger.Length > 0) ? current.Trigger : "PROCHOT");
		UsageChart.AlertText = L("CPU đang hạ xung (throttling) - " + text2, "CPU is throttling - " + text2);
		UsageChart.AlertActive = active;
		TempChart.AlertText = (active ? L("CPU đang hạ xung (throttling) - " + current.Trigger, "CPU is throttling - " + current.Trigger) : L($"CPU quá nhiệt - chạm ngưỡng ≥ {95.0} °C", $"CPU overheating - reached ≥ {95.0} °C"));
		TempChart.AlertActive = flag2 | active;
		TempChart.AddMark(active && StressEngine.IsRunning);
		SensorReading sensorReading2 = PickGpuLoad(latest);
		if (sensorReading2 != null)
		{
			if (!_gpuSeries)
			{
				_gpuSeries = true;
				AddLegend(UsageLegend, UsageChart, "GPU Load");
			}
			UsageChart.Add("GPU Load", sensorReading2.Value, out created2);
		}
		if (selectedIndex == 0 && !flag)
		{
			TempChart.InvalidateVisual();
			UsageChart.InvalidateVisual();
		}
		if (!flag && obj is SensorKind sensorKind2 && sensorKind2 == SensorKind.Fan)
		{
			_fanChart?.InvalidateVisual();
		}
		CheckAutoStop(latest);
		SampleSession(latest, active);
		CheckDuration();
		UpdateTiles(latest);
		UpdateStatus(latest, current);
		foreach (KeyValuePair<SensorKind, TextBlock> note in _notes)
		{
			note.Value.Visibility = ((_lists[note.Key].Count != 0 || (note.Key == SensorKind.Fan && _fanDcmPanel != null && _fanDcmPanel.Visibility == Visibility.Visible)) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (_notes.Values.Any((TextBlock n) => n.Visibility == Visibility.Visible))
		{
			UpdateNotes();
		}
		TxtBattery.Text = _sensors.BatteryText;
		SystemMetricsSnapshot snapshot = SystemMetricService.GetSnapshot();
		double value3 = (snapshot.CpuReady ? snapshot.CpuLoadPercent : _sensors.CpuLoad);
		double num = ((snapshot.CpuReady && snapshot.CpuClockGhz > 0.0) ? snapshot.CpuClockGhz : 0.0);
		if (num <= 0.0)
		{
			double num2 = (from r in latest
				where r.Kind == SensorKind.Clock && r.HardwareType == "Cpu" && !Has(r, "Bus")
				select r.Value).DefaultIfEmpty(0.0).Max();
			if (num2 > 0.0)
			{
				num = num2 / 1000.0;
			}
		}
		TxtStressCpu.Text = ((num > 0.0) ? $"CPU: {value3:0}% · {num.ToString("0.00", Inv)} GHz" : $"CPU: {value3:0}%");
		TxtActive.Text = "Luồng đang chạy: " + StressEngine.ActiveThreads;
		if (_sw.IsRunning)
		{
			string text3 = _sw.Elapsed.ToString("hh\\:mm\\:ss");
			TxtElapsed.Text = L("Thời gian đã chạy: " + text3, "Elapsed: " + text3);
		}
		int count = Diag.Count;
		if (count == _diagShown)
		{
			return;
		}
		foreach (DiagEntry item in Diag.Snapshot().Skip(_diagShown))
		{
			AddLog($"[{item.Level}] {item.Area}: {item.Message}");
		}
		_diagShown = count;
	}

	private static bool IsGpu(SensorReading r)
	{
		if (r.HardwareType != null)
		{
			return r.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static bool Has(SensorReading r, string s)
	{
		return r.Name.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0;
	}

	private static SensorReading PickGpuLoad(SensorReading[] snap)
	{
		List<SensorReading> source = snap.Where((SensorReading r) => r.Kind == SensorKind.Load && IsGpu(r)).ToList();
		return source.FirstOrDefault((SensorReading r) => r.Name.Equals("GPU Core", StringComparison.OrdinalIgnoreCase)) ?? source.FirstOrDefault((SensorReading r) => r.Name.Equals("D3D 3D", StringComparison.OrdinalIgnoreCase));
	}

	private void UpdateTiles(SensorReading[] snap)
	{
		string text;
		if (_sensors.IsNativeFallbackMode)
		{
			text = "Sensor driver not loaded (PawnIO)";
		}
		else
		{
			text = (_sensors.EngineReady ? "Not exposed by firmware" : "Sensor engine unavailable");
		}
		CpuTempResult temperature = CpuThermal.GetTemperature();
		string text2 = (_session.CpuTemp.Has ? (" · cao nhất " + _session.CpuTemp.Max.ToString("F0", Inv) + " °C") : "");
		if (temperature.Available)
		{
			string text3 = _session.CpuTemp.Max.ToString("F0", Inv);
			_tCpuTemp.Set(temperature.TempText, (text2.Length > 0) ? L("Cao nhất " + text3 + " °C · " + temperature.Detail, "Peak " + text3 + " °C · " + T(temperature.Detail)) : L("CPU · " + temperature.Detail, "CPU · " + T(temperature.Detail)), available: true);
		}
		else if (temperature.Probing)
		{
			_tCpuTemp.Set("Đang dò...", "Đang dò cảm biến nhiệt CPU...", available: false);
		}
		else
		{
			_tCpuTemp.Set("N/A", CpuTempNaReason(), available: false);
		}
		_tCpuTemp.Level = (temperature.Available ? MetricTile.LevelOf(temperature.Celsius) : "");
		TextBlock txtBigCpu = TxtBigCpu;
		string text4;
		if (temperature.Available)
		{
			text4 = temperature.TempText;
		}
		else
		{
			text4 = (temperature.Probing ? "..." : "N/A");
		}
		txtBigCpu.Text = text4;
		TextBlock txtBigCpuSub = TxtBigCpuSub;
		string text5;
		if (temperature.Available)
		{
			text5 = temperature.Detail + text2;
		}
		else
		{
			text5 = (temperature.Probing ? "Đang dò cảm biến" : CpuTempNaReason());
		}
		txtBigCpuSub.Text = text5;
		_tCpuLoad.Set(_sensors.CpuLoad.ToString("F0", Inv) + " %", "Windows GetSystemTimes", available: true);
		List<SensorReading> list = snap.Where((SensorReading r) => r.Kind == SensorKind.Clock && r.HardwareType == "Cpu" && !Has(r, "Bus")).ToList();
		List<SensorReading> list2 = list.Where((SensorReading r) => !Has(r, "Effective")).ToList();
		if (list2.Count > 0)
		{
			list = list2;
		}
		if (list.Count > 0)
		{
			_tCpuClk.Set(list.Max((SensorReading r) => r.Value).ToString("F0", Inv) + " MHz", Src + " · " + list.Count + " nhân", available: true);
		}
		else
		{
			_tCpuClk.Set("N/A", text, available: false);
		}
		List<SensorReading> source = snap.Where((SensorReading r) => r.Kind == SensorKind.Power && r.HardwareType == "Cpu" && r.Value > 0.05).ToList();
		SensorReading sensorReading = source.FirstOrDefault((SensorReading r) => Has(r, "Package")) ?? source.FirstOrDefault();
		if (sensorReading != null)
		{
			_tCpuPwr.Set(sensorReading.Value.ToString("F1", Inv) + " W", "LHM · " + sensorReading.Name + " (MSR RAPL)", available: true);
		}
		else
		{
			_tCpuPwr.Set("N/A", _sensors.IsNativeFallbackMode ? "Cần driver PawnIO (MSR RAPL)" : text, available: false);
		}
		GpuTileResult gpuTileTemperature = _sensors.GetGpuTileTemperature();
		string text6 = _session.GpuTemp.Max.ToString("F0", Inv);
		string text7 = (_session.GpuTemp.Has ? L("Cao nhất " + text6 + " °C · ", "Peak " + text6 + " °C · ") : "");
		string text8 = (LanguageManager.IsEnglish ? T(gpuTileTemperature.Detail) : gpuTileTemperature.Detail);
		string value;
		if (gpuTileTemperature.Asleep)
		{
			value = ((gpuTileTemperature.Celsius > 0.0) ? ("\ud83d\udca4 " + Math.Round(gpuTileTemperature.Celsius).ToString("0", Inv) + " °C") : "\ud83d\udca4 Ngủ");
		}
		else
		{
			value = gpuTileTemperature.Text;
		}
		string sub = (gpuTileTemperature.Asleep ? (L("Card rời đang ngủ (tiết kiệm điện) · ", "Discrete GPU asleep (power saving) · ") + text7 + text8) : (text7 + text8));
		_tGpuTemp.Set(value, sub, gpuTileTemperature.Available || gpuTileTemperature.Asleep || gpuTileTemperature.Text != "Đang dò...");
		_tGpuTemp.Level = ((gpuTileTemperature.Available && !gpuTileTemperature.Asleep) ? MetricTile.LevelOf(gpuTileTemperature.Celsius) : "");
		TextBlock txtBigGpu = TxtBigGpu;
		string text9;
		if (gpuTileTemperature.Available || gpuTileTemperature.Asleep)
		{
			text9 = gpuTileTemperature.Text;
		}
		else
		{
			text9 = ((gpuTileTemperature.Text == "Đang dò...") ? "..." : gpuTileTemperature.Text);
		}
		txtBigGpu.Text = text9;
		TxtBigGpuSub.Text = text7 + text8;
		SensorReading sensorReading2 = PickGpuLoad(snap);
		string text10;
		if (!_gpuRequested || !StressEngine.IsRunning)
		{
			text10 = "";
		}
		else if (GpuStress.Error.Length > 0)
		{
			text10 = "Stress GPU lỗi - xem Nhật ký · ";
		}
		else
		{
			text10 = (GpuStress.Active ? L("Đang stress " + _gpuRate.ToString("F0", Inv) + " lô/s · ", "Stressing " + _gpuRate.ToString("F0", Inv) + " batches/s · ") : L("Đang khởi động stress · ", "Starting stress · "));
		}
		if (sensorReading2 != null)
		{
			_tGpuLoad.Set(sensorReading2.Value.ToString("F0", Inv) + " %", text10 + "LHM · " + sensorReading2.Name, available: true);
		}
		else if (GpuStress.Active)
		{
			_tGpuLoad.Set("Đang tải", "Compute shader · " + GpuStress.AdapterName, available: true);
		}
		else
		{
			_tGpuLoad.Set("N/A", text, available: false);
		}
		if (GpuStress.Active && GpuStress.FramesPerSecond > 0.0)
		{
			(double, double, double) fpsStats = GpuStress.FpsStats;
			string text11 = GpuStress.FramesPerSecond.ToString("N0", Inv);
			_tGpuFps.Set(L(text11 + " khung/s", text11 + " frames/s"), L($"{GpuStress.FrameTimeMs.ToString("0.00", Inv)} ms/khung · thấp {fpsStats.Item1.ToString("N0", Inv)} · cao {fpsStats.Item2.ToString("N0", Inv)} · TB {fpsStats.Item3.ToString("N0", Inv)}", $"{GpuStress.FrameTimeMs.ToString("0.00", Inv)} ms/frame · min {fpsStats.Item1.ToString("N0", Inv)} · max {fpsStats.Item2.ToString("N0", Inv)} · avg {fpsStats.Item3.ToString("N0", Inv)}"), available: true);
		}
		RebuildTiles();
		long num = Interlocked.Read(in _npuLuid);
		if (num < 0)
		{
			_tNpu.Set("Đang dò...", "Tìm NPU (Device Manager + DirectML)", available: false);
		}
		else if (num == 0L)
		{
			_tNpu.Set("Không có NPU", "Máy không có NPU hoạt động (hoặc chưa cài driver NPU)", available: false);
		}
		else
		{
			double? num2 = AiHardware.NpuLoad(num);
			if (num2.HasValue)
			{
				_tNpu.Set(num2.Value.ToString("F0", Inv) + " %", "Bộ đếm hiệu năng Windows · NPU", available: true);
			}
			else
			{
				_tNpu.Set("N/A", "Driver NPU chưa công bố số tải cho Windows", available: false);
			}
		}
		LaptopFanService.FanStatus fanStatus = LaptopFanService.Resolve(snap, _sensors.AuxSensors, _sensors.GpuFanFallback);
		bool flag = DellCommandMonitorService.ShouldOffer(DellCommandMonitorService.HasFanFromOtherSource(snap));
		_gigabyteNotice = LaptopFanService.GigabyteNoticeNeeded(snap);
		UpdateDcmPanel(flag);
		SyncFanDcm();
		if (fanStatus.Available && ((!flag && !_gigabyteNotice) || !fanStatus.IsGpu))
		{
			_tFan.Set(fanStatus.Display, fanStatus.Sub, available: true);
		}
		else if (flag)
		{
			_tFan.Set(L("Cần Dell Command | Monitor", "Needs Dell Command | Monitor"), DellCommandMonitorService.NoticeText, available: false);
		}
		else if (_gigabyteNotice)
		{
			_tFan.Set(L("Cần Gigabyte Control Center", "Needs Gigabyte Control Center"), LaptopFanService.GigabyteNoticeText, available: false);
		}
		else if (_sensors.EngineReady)
		{
			_tFan.SetAuto("Tự động (EC)", "Điều tốc phần cứng", "Hệ thống tản nhiệt được vi điều khiển nhúng (Embedded Controller) tự động điều tốc theo cảm biến nhiệt độ phần cứng; BIOS máy không cấp quyền đọc số vòng tua qua Windows.");
		}
		else
		{
			_tFan.Set("Chờ cảm biến", text, available: false);
		}
		int num3 = DurationMinutes();
		string sub2;
		if (StressEngine.IsRunning)
		{
			sub2 = ((num3 > 0) ? ("Còn " + TimeSpan.FromSeconds(Math.Max(0.0, (double)(num3 * 60) - _sw.Elapsed.TotalSeconds)).ToString("mm\\:ss") + " / " + num3 + " phút") : "Đang chạy (không giới hạn)");
		}
		else
		{
			sub2 = ((_lastResult != null) ? "Đã dừng" : "Chưa chạy");
		}
		_tElapsed.Set(_sw.Elapsed.ToString("hh\\:mm\\:ss"), sub2, available: true);
		UpdateCoreTemps(snap);
	}

	private string CpuTempNaReason()
	{
		string frozenNote = CpuThermal.FrozenNote;
		string text = (_sensors.IsNativeFallbackMode ? ShortDriverReason() : "Máy không công bố nhiệt độ CPU");
		if (frozenNote.Length <= 0)
		{
			return text;
		}
		return "ACPI đứng im (đã bỏ) · " + text;
	}

	private void UpdateCoreTemps(SensorReading[] snap)
	{
		List<SensorReading> list = snap.Where((SensorReading r) => r.Kind == SensorKind.Temperature && r.HardwareType == "Cpu" && r.Hardware != "Windows" && r.Name != null && r.Value > 0.0 && r.Value < 150.0 && !TempScale.IsThresholdName(r.Name) && !Has(r, "Distance") && !Has(r, "TjMax")).ToList();
		List<(string, string, int, SensorReading)> list2 = new List<(string, string, int, SensorReading)>();
		foreach (SensorReading item2 in list)
		{
			Match match = RxCoreNo.Match(item2.Name.Trim());
			if (match.Success)
			{
				int num = int.Parse(match.Groups["n"].Value, Inv);
				int item = (match.Groups["pe"].Value.Equals("E", StringComparison.OrdinalIgnoreCase) ? 1000 : 0) + num;
				list2.Add((item2.Key, item2.Name.Replace("CPU ", ""), item, item2));
				continue;
			}
			Match match2 = RxCcd.Match(item2.Name.Trim());
			if (match2.Success)
			{
				list2.Add((item2.Key, item2.Name, 500 + int.Parse(match2.Groups["n"].Value, Inv), item2));
			}
			else if (Has(item2, "Package") || Has(item2, "Tctl") || Has(item2, "Tdie"))
			{
				list2.Add((item2.Key, Has(item2, "Package") ? "Package" : item2.Name, -1, item2));
			}
		}
		if (!list2.Any(((string Key, string Name, int Order, SensorReading R) tuple4) => tuple4.Order == -1))
		{
			SensorReading sensorReading = list.FirstOrDefault((SensorReading r) => r.Name.EndsWith("Core Max", StringComparison.OrdinalIgnoreCase));
			if (sensorReading != null)
			{
				list2.Add((sensorReading.Key, "Core Max", -1, sensorReading));
			}
		}
		if (list2.Count == 0)
		{
			if (_coreTemps.Count > 0)
			{
				_coreTemps.Clear();
			}
			string text;
			if (_sensors.EngineReady)
			{
				text = (_sensors.IsNativeFallbackMode ? ("cần driver cảm biến PawnIO để đọc thanh ghi MSR từng nhân (IA32_THERM_STATUS). " + ShortDriverReason()) : "CPU / BIOS không công bố nhiệt độ từng nhân cho phần mềm.");
			}
			else
			{
				text = "đang khởi tạo bộ đọc cảm biến...";
			}
			TxtCoreTempNa.Text = "N/A - " + text;
			TxtCoreTempNa.Visibility = Visibility.Visible;
			TxtCoreSummary.Text = "";
			TxtCoreDialogSummary.Text = "N/A - " + text;
			BtnCoreDetail.Visibility = Visibility.Collapsed;
			return;
		}
		TxtCoreTempNa.Visibility = Visibility.Collapsed;
		BtnCoreDetail.Visibility = Visibility.Visible;
		(string, string, int, SensorReading) tuple = list2.FirstOrDefault(((string Key, string Name, int Order, SensorReading R) tuple4) => tuple4.Order == -1);
		List<(string, string, int, SensorReading)> list3 = list2.Where(((string Key, string Name, int Order, SensorReading R) tuple4) => tuple4.Order >= 0).ToList();
		List<string> list4 = new List<string>();
		if (tuple.Item4 != null)
		{
			list4.Add(tuple.Item2 + " " + tuple.Item4.Value.ToString("F0", Inv) + " °C");
		}
		if (list3.Count > 0)
		{
			(string, string, int, SensorReading) tuple2 = list3.OrderByDescending(((string Key, string Name, int Order, SensorReading R) tuple4) => tuple4.R.Value).First();
			(string, string, int, SensorReading) tuple3 = list3.OrderBy(((string Key, string Name, int Order, SensorReading R) tuple4) => tuple4.R.Value).First();
			string value = tuple2.Item4.Value.ToString("F0", Inv);
			string value2 = tuple3.Item4.Value.ToString("F0", Inv);
			list4.Add(L($"Nóng nhất {tuple2.Item2} {value} °C", $"Hottest {T(tuple2.Item2)} {value} °C"));
			if (list3.Count > 1)
			{
				list4.Add(L($"Mát nhất {tuple3.Item2} {value2} °C", $"Coolest {T(tuple3.Item2)} {value2} °C"));
			}
			list4.Add("TB " + list3.Average(((string Key, string Name, int Order, SensorReading R) tuple4) => tuple4.R.Value).ToString("F0", Inv) + " °C (" + list3.Count + " nhân)");
		}
		TxtCoreSummary.Text = string.Join("  ·  ", list4);
		TxtCoreDialogSummary.Text = TxtCoreSummary.Text;
		TxtCoreSummary.ToolTip = string.Join("\n", list2.OrderBy(((string Key, string Name, int Order, SensorReading R) tuple4) => tuple4.Order).Select(((string Key, string Name, int Order, SensorReading R) tuple4) => tuple4.Name + ": " + tuple4.R.Value.ToString("F0", Inv) + " °C"));
		double num2 = list2.Max(((string Key, string Name, int Order, SensorReading R) tuple4) => tuple4.R.Value);
		TxtCoreSummary.Foreground = ((Brush)new TempBrushConverter().Convert(num2.ToString("F0", Inv) + " °C", typeof(Brush), null, Inv)) ?? TxtCoreSummary.Foreground;
		HashSet<string> hashSet = new HashSet<string>(list2.Select(((string Key, string Name, int Order, SensorReading R) tuple4) => tuple4.Key));
		for (int num3 = _coreTemps.Count - 1; num3 >= 0; num3--)
		{
			if (!hashSet.Contains(_coreTemps[num3].Key))
			{
				_coreTemps.RemoveAt(num3);
			}
		}
		foreach (var w in list2.OrderBy(((string Key, string Name, int Order, SensorReading R) x) => x.Order))
		{
			CoreTempItem coreTempItem = _coreTemps.FirstOrDefault((CoreTempItem x) => x.Key == w.Item1);
			if (coreTempItem == null)
			{
				coreTempItem = new CoreTempItem(w.Item1, w.Item2, w.Item3);
				int num4;
				for (num4 = 0; num4 < _coreTemps.Count && _coreTemps[num4].Order <= w.Item3; num4++)
				{
				}
				_coreTemps.Insert(num4, coreTempItem);
			}
			coreTempItem.Value = w.Item4.Value.ToString("F0", Inv) + " °C";
			coreTempItem.Sub = "cao nhất " + w.Item4.Max.ToString("F0", Inv) + " °C";
			coreTempItem.Tip = w.Item4.Hardware + " · " + w.Item4.Name + "\nThấp nhất " + w.Item4.Min.ToString("F0", Inv) + " °C · Cao nhất " + w.Item4.Max.ToString("F0", Inv) + " °C · Trung bình " + w.Item4.Avg.ToString("F1", Inv) + " °C";
		}
	}

	private void UpdateStatus(SensorReading[] snap, ThrottleStatus thr)
	{
		bool engineReady = _sensors.EngineReady;
		string text = (engineReady ? "Unsupported — Not exposed by firmware" : "Unavailable — sensor engine not running");
		if (engineReady && _sensors.IsNativeFallbackMode)
		{
			_sEngine.Set("Warn", _sensors.LhmState + " - " + ShortDriverReason());
		}
		else
		{
			_sEngine.Set(engineReady ? "Ok" : "Info", engineReady ? _sensors.LhmState : "Đang khởi tạo...");
		}
		_sAdmin.Set(_isAdmin ? "Ok" : "Warn", _isAdmin ? "Đang chạy bằng Administrator" : "Không có quyền Admin: có thể thiếu nhiệt độ từng nhân, công suất, xung CPU.");
		CpuTempResult temperature = CpuThermal.GetTemperature();
		string frozenNote = CpuThermal.FrozenNote;
		if (temperature.Available)
		{
			_sCpuTemp.Set("Ok", L(temperature.StatusDetail + ((frozenNote.Length > 0) ? (" | Đã bỏ: " + frozenNote) : ""), T(temperature.StatusDetail) + ((frozenNote.Length > 0) ? (" | Discarded: " + T(frozenNote)) : "")));
		}
		else if (temperature.Probing)
		{
			_sCpuTemp.Set("Info", "Đang dò cảm biến nhiệt CPU...");
		}
		else
		{
			_sCpuTemp.Set("NA", L("N/A - " + ((frozenNote.Length > 0) ? ("Không hỗ trợ: " + frozenNote + ". ") : "") + (_sensors.IsNativeFallbackMode ? ShortDriverReason() : text), "N/A - " + ((frozenNote.Length > 0) ? ("Not supported: " + T(frozenNote) + ". ") : "") + T(_sensors.IsNativeFallbackMode ? ShortDriverReason() : text)));
		}
		if (frozenNote != _lastFrozenNote)
		{
			if (frozenNote.Length > 0)
			{
				AddLog("Cảm biến nhiệt bị loại (không hiển thị số giả): " + frozenNote + ".");
			}
			_lastFrozenNote = frozenNote;
		}
		UpdateFixPanel();
		int num = (temperature.Available ? Math.Max(1, temperature.SensorCount) : 0);
		int num2 = snap.Count((SensorReading r) => r.Kind == SensorKind.Power && r.HardwareType == "Cpu" && r.Value > 0.05);
		StatusItem sCpuPwr = _sCpuPwr;
		string state = ((num2 > 0) ? "Ok" : "NA");
		string detail;
		if (num2 > 0)
		{
			detail = num2 + " cảm biến (LHM · MSR RAPL)";
		}
		else
		{
			detail = (_sensors.IsNativeFallbackMode ? "N/A - cần driver PawnIO để đọc MSR RAPL (MSR_PKG_ENERGY_STATUS)" : text);
		}
		sCpuPwr.Set(state, detail);
		int num3 = snap.Count(IsGpu);
		GpuTileResult gpuTileTemperature = _sensors.GetGpuTileTemperature();
		string text2 = ((num3 > 0) ? (num3 + " cảm biến (LHM)") : "");
		if (gpuTileTemperature.Available && !gpuTileTemperature.Asleep)
		{
			_sGpu.Set("Ok", ((text2.Length > 0) ? (text2 + " • ") : "") + gpuTileTemperature.Detail);
		}
		else if (gpuTileTemperature.Asleep)
		{
			_sGpu.Set("Info", gpuTileTemperature.Detail);
		}
		else
		{
			StatusItem sGpu = _sGpu;
			string text3;
			if (num3 > 0)
			{
				text3 = "Ok";
			}
			else
			{
				text3 = (gpuTileTemperature.Discrete ? "Info" : "NA");
			}
			StatusItem statusItem = sGpu;
			string state2 = text3;
			string detail2;
			if (num3 > 0)
			{
				detail2 = text2;
			}
			else
			{
				detail2 = (gpuTileTemperature.Discrete ? gpuTileTemperature.Detail : text);
			}
			statusItem.Set(state2, detail2);
		}
		GpuNvmlSnapshot gpuNvmlSnapshot = _sensors.GetGpuNvmlSnapshot();
		bool flag = gpuNvmlSnapshot.Throttle.HasValue && GpuBurnInCore.DecodeThrottle(gpuNvmlSnapshot.Throttle.Value).Any((GpuBurnInCore.ThrottleReason r) => r != GpuBurnInCore.ThrottleReason.GpuIdle);
		StatusItem sGpuNv = _sGpuNv;
		string state3;
		if (gpuNvmlSnapshot.HasNvidia)
		{
			if (gpuNvmlSnapshot.Fresh)
			{
				state3 = (flag ? "Warn" : "Ok");
			}
			else
			{
				state3 = "Info";
			}
		}
		else
		{
			state3 = "NA";
		}
		sGpuNv.Set(state3, GpuNvmlFormat.Summary(gpuNvmlSnapshot, LanguageManager.IsEnglish));
		LaptopFanService.FanStatus fanStatus = LaptopFanService.Resolve(snap, _sensors.AuxSensors, _sensors.GpuFanFallback);
		if (fanStatus.Available)
		{
			_sFan.SetFull("Ok", (fanStatus.All.Length > 0) ? fanStatus.All : fanStatus.Display, null, null);
		}
		else if (engineReady)
		{
			_sFan.SetFull("Auto", "Tự động (EC) - Điều tốc phần cứng", "fan", "Hệ thống tản nhiệt được vi điều khiển nhúng (Embedded Controller) tự động điều tốc theo cảm biến nhiệt độ phần cứng; BIOS máy không cấp quyền đọc số vòng tua qua Windows.");
		}
		else
		{
			_sFan.SetFull("Info", "Bộ đọc cảm biến chưa chạy", null, null);
		}
		int num4 = snap.Count((SensorReading r) => r.Kind == SensorKind.Voltage);
		_sVolt.Set((num4 > 0) ? "Ok" : "NA", (num4 > 0) ? (num4 + " cảm biến (LHM)") : text);
		BatterySnapshot latest = BatteryService.Latest;
		if (latest != null && latest.HavePowerStatus)
		{
			string text4 = _pwr.Sample(latest.AcLine, latest.Percent, latest.HasBattery, _sw.Elapsed.TotalSeconds);
			if (text4.Length > 0)
			{
				AddLog(text4);
				if (text4.Contains("MẤT SẠC"))
				{
					Alert("⚠ MẤT SẠC trong lúc test - kiểm tra jack / dây sạc", power: true);
				}
			}
		}
		(string, string) tuple = _pwr.Status();
		_sPwr.Set(tuple.Item1, tuple.Item2);
		if (!thr.Ready)
		{
			_sThr.Set("NA", "Cần quyền Administrator");
		}
		else if (thr.Active)
		{
			_sThr.Set("Warn", L("Đang kích hoạt: " + thr.Trigger + " (Ngưỡng MSR/TjMax: " + thr.TjMax.ToString(Inv) + "°C" + (thr.TjMaxMeasured ? "" : " - mặc định, chưa đọc được từ CPU") + ") - " + _pwr.ThrottleCause(), "Active: " + T(thr.Trigger) + " (MSR/TjMax threshold: " + thr.TjMax.ToString(Inv) + "°C" + (thr.TjMaxMeasured ? "" : " - default, not read from CPU") + ") - " + T(_pwr.ThrottleCause())));
		}
		else
		{
			_sThr.Set("Ok", thr.ReadyText + (double.IsNaN(thr.CoreMax) ? "" : (" | Core Max: " + thr.CoreMax.ToString("F1", Inv) + "°C")));
		}
		UpdateMemStatus();
		UpdateGpuLoadStatus();
		CheckCpuLoad();
		double value = AutoStopLimit();
		if (ChkAutoStop.IsChecked != true)
		{
			_sAuto.Set("NA", "Đang tắt");
			return;
		}
		if (_autoStopMsg != null)
		{
			_sAuto.Set("Error", _autoStopMsg);
			return;
		}
		if (num == 0)
		{
			_sAuto.Set("Warn", "Không hoạt động: chưa có cảm biến nhiệt CPU");
			return;
		}
		_sAuto.Set("Ok", $"Sẵn sàng - ngưỡng {value:F0} °C");
	}

	private static string ShortDriverReason()
	{
		try
		{
			return Native.IsPawnIoInstalled() ? "Driver PawnIO đã cài nhưng chưa nạp được cảm biến CPU." : "Chưa có driver cảm biến PawnIO.";
		}
		catch (Exception ex)
		{
			Diag.Silent("StressTestWindow.ShortDriverReason", ex);
			return "Chưa nạp được cảm biến CPU.";
		}
	}

	private void UpdateDcmPanel(bool offer)
	{
		bool flag = offer || DellCommandMonitorService.Installing || TxtDcmStatus.Visibility == Visibility.Visible;
		if (!flag && _gigabyteNotice)
		{
			DcmPanel.Visibility = Visibility.Visible;
			TxtDcm.Text = LaptopFanService.GigabyteNoticeText;
			BtnDcmInstall.Visibility = Visibility.Collapsed;
			return;
		}
		DcmPanel.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (flag)
		{
			BtnDcmInstall.Visibility = Visibility.Visible;
			TxtDcm.Text = DellCommandMonitorService.NoticeText;
			BtnDcmInstall.Content = DellCommandMonitorService.InstallButtonText;
			BtnDcmInstall.IsEnabled = !DellCommandMonitorService.Installing;
		}
	}

	private async void BtnDcmInstall_Click(object sender, RoutedEventArgs e)
	{
		await DcmInstallUi.RunAsync(this, BtnDcmInstall, TxtDcmStatus);
	}

	private void SyncFanDcm()
	{
		if (_fanDcmPanel != null)
		{
			bool flag = DcmPanel.Visibility == Visibility.Visible;
			_fanDcmPanel.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			if (flag)
			{
				_fanDcmNote.Text = TxtDcm.Text;
				_fanDcmBtn.Visibility = BtnDcmInstall.Visibility;
				_fanDcmBtn.Content = BtnDcmInstall.Content;
				_fanDcmBtn.IsEnabled = BtnDcmInstall.IsEnabled;
			}
		}
	}

	private void UpdateFixPanel()
	{
		bool flag = DriverBootstrap.NeedsAutoFix(_sensors);
		if (((_fixOkMsg != null && !_fixRunning) & flag) && _fixOkMsg == "Đã nạp thành công cảm biến CPU (Nhiệt độ trực tiếp)")
		{
			_fixOkMsg = null;
		}
		if (_fixRunning)
		{
			FixPanel.Visibility = Visibility.Visible;
			BtnAutoFix.IsEnabled = false;
			BtnAutoFix.Content = "⏳ Đang cài đặt & kích hoạt driver...";
		}
		else if (_fixOkMsg != null)
		{
			FixPanel.Visibility = Visibility.Collapsed;
			_sCpuTemp.SetFull("Ok", "\ud83d\udfe2 " + _fixOkMsg, null, null);
		}
		else if (flag)
		{
			TxtFixWarn.Text = "⚠\ufe0f Thiếu cảm biến CPU gốc. " + ShortDriverReason();
			BtnAutoFix.Content = "⚡ Tự động sửa lỗi & Nạp cảm biến ngay";
			BtnAutoFix.IsEnabled = true;
			FixPanel.Visibility = Visibility.Visible;
		}
		else
		{
			FixPanel.Visibility = Visibility.Collapsed;
		}
	}

	private async void BtnAutoFix_Click(object sender, RoutedEventArgs e)
	{
		if (!_fixRunning)
		{
			_fixRunning = true;
			BtnAutoFix.IsEnabled = false;
			BtnAutoFix.Content = "⏳ Đang cài đặt & kích hoạt driver...";
			AddLog("Tự động sửa lỗi cảm biến: bắt đầu (khởi động lại dịch vụ PawnIO, nạp lại cảm biến)...");
			(bool, string) tuple;
			try
			{
				tuple = await DriverBootstrap.AutoFixAndReloadSensorsAsync();
			}
			catch (Exception ex)
			{
				tuple = (false, Diag.UserReason(ex));
			}
			_fixRunning = false;
			if (tuple.Item1)
			{
				_fixOkMsg = tuple.Item2;
				FixPanel.Visibility = Visibility.Collapsed;
				_sCpuTemp.SetFull("Ok", "\ud83d\udfe2 " + tuple.Item2, null, null);
				AddLog("Tự động sửa lỗi cảm biến: THÀNH CÔNG - " + tuple.Item2);
			}
			else
			{
				BtnAutoFix.Content = "⚡ Tự động sửa lỗi & Nạp cảm biến ngay";
				BtnAutoFix.IsEnabled = true;
				AddLog("Tự động sửa lỗi cảm biến: THẤT BẠI - " + tuple.Item2);
				ShowFixFailedDialog(tuple.Item2);
			}
		}
	}

	private void ShowFixFailedDialog(string reason)
	{
		bool flag = Native.IsMemoryIntegrityOn();
		string message = "Chưa nạp được cảm biến CPU.\n\n" + reason + "\n\n" + (flag ? "Máy đang bật Memory integrity (Core isolation) nên driver đọc MSR bị cô lập.\n1. Mở Windows Security > Device security > Core isolation details.\n2. Tắt Memory integrity (giảm một lớp bảo vệ của Windows - chỉ làm nếu bạn chấp nhận).\n3. Khởi động lại máy rồi bấm lại nút sửa lỗi." : "Hãy thử: khởi động lại máy một lần, tạm tắt diệt virus đang chặn driver, rồi bấm lại nút sửa lỗi.\nBạn cũng có thể xem mục Memory integrity trong Windows Security.") + "\n\nMở Windows Security ngay bây giờ?";
		if (AppDialog.Show(this, message, "Không nạp được cảm biến CPU", MessageBoxButton.YesNo, MessageBoxImage.Exclamation) != MessageBoxResult.Yes)
		{
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo("windowsdefender://coreisolation")
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			Diag.Silent("Mở Core isolation", ex);
			try
			{
				Process.Start(new ProcessStartInfo("windowsdefender://devicesecurity")
				{
					UseShellExecute = true
				});
			}
			catch (Exception ex2)
			{
				Diag.Silent("Mở Device security", ex2);
				AppDialog.Show(this, "Không mở được Windows Security. Hãy tự mở: Start > Windows Security > Device security > Core isolation.", "Mở Windows Security", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
		}
	}

	private void UpdateGpuLoadStatus()
	{
		string error = GpuStress.Error;
		if (error.Length > 0)
		{
			_sGpuLoad.Set("Error", error);
			if (_gpuErrLogged != error)
			{
				_gpuErrLogged = error;
				AddLog("❌ Stress GPU KHÔNG chạy được: " + error);
			}
			if (!StressEngine.IsRunning || !_gpuRequested || _gpuRetried || GpuStress.ErrorIsPermanent)
			{
				return;
			}
			_gpuRetried = true;
			string first = error;
			Dispatcher.InvokeAsync((Func<Task>)(async () =>
			{
				await Task.Delay(3000);
				if (StressEngine.IsRunning)
				{
					AddLog("\ud83d\udee0 Tự sửa: khởi tạo lại tải GPU...");
					StressEngine.RestartGpu();
					await Task.Delay(8000);
					bool flag = GpuStress.Active && GpuStress.Error.Length == 0;
					AddLog(flag ? "\ud83d\udfe2 Tự sửa thành công: GPU đã chạy tải." : ("⚠ Tự sửa chưa được: " + GpuStress.Error));
					SelfHealService.Record("stress", "Stress GPU khởi tạo lỗi: " + first, "Khởi tạo lại tải GPU (Direct3D 11) sau 3 giây", flag);
				}
			}));
			return;
		}
		if (!StressEngine.IsRunning || !_gpuRequested)
		{
			_sGpuLoad.Set("NA", StressEngine.IsRunning ? "Không chọn GPU trong lần chạy này" : "Chưa chạy");
			return;
		}
		if (!GpuStress.Active)
		{
			_sGpuLoad.Set("Info", GpuStress.Status);
			if (_sw.Elapsed.TotalSeconds > 6.0 && !_gpuSlowLogged)
			{
				_gpuSlowLogged = true;
				AddLog("⚠ Stress GPU chưa khởi động sau 6 giây: " + GpuStress.Status);
			}
			return;
		}
		long batches = GpuStress.Batches;
		double num = Math.Max(1.0, (DateTime.UtcNow - _gpuRateAt).TotalSeconds);
		if (num >= 2.0)
		{
			_gpuRate = (double)(batches - _gpuRateBatches) / num;
			_gpuRateBatches = batches;
			_gpuRateAt = DateTime.UtcNow;
		}
		_sGpuLoad.Set("Ok", GpuStress.Status + " | " + batches.ToString("N0") + " lô (" + _gpuRate.ToString("F1", Inv) + " lô/giây, " + GpuStress.DispatchPerBatch + " lệnh/lô)");
		if (!_loggedGpuLoad)
		{
			_loggedGpuLoad = true;
			AddLog("\ud83d\udfe2 Đang tạo tải GPU (compute shader Direct3D 11) trên " + GpuStress.AdapterName + ".");
		}
		if ((DateTime.UtcNow - _gpuLogAt).TotalSeconds >= 30.0)
		{
			_gpuLogAt = DateTime.UtcNow;
			SensorReading sensorReading = PickGpuLoad(_sensors.Latest ?? new SensorReading[0]);
			AddLog("Stress GPU: " + batches.ToString("N0") + " lô đã chạy, " + _gpuRate.ToString("F1", Inv) + " lô/giây, " + GpuStress.DispatchPerBatch + " lệnh/lô" + ((sensorReading != null) ? (", GPU tải " + sensorReading.Value.ToString("F0", Inv) + " %") : ""));
		}
	}

	private void CheckCpuLoad()
	{
		if (!StressEngine.IsRunning || !_cpuRequested || _cpuChecked)
		{
			return;
		}
		double totalSeconds = _sw.Elapsed.TotalSeconds;
		if (totalSeconds < 3.0)
		{
			return;
		}
		_cpuLoadSum += _sensors.CpuLoad;
		_cpuLoadN++;
		if (totalSeconds < 10.0)
		{
			return;
		}
		_cpuChecked = true;
		double num = ((_cpuLoadN > 0) ? (_cpuLoadSum / (double)_cpuLoadN) : 0.0);
		int activeThreads = StressEngine.ActiveThreads;
		if (num >= 70.0)
		{
			AddLog("\ud83d\udfe2 Tải CPU đã lên: trung bình " + num.ToString("F0", Inv) + " % với " + activeThreads + " luồng tải đang chạy.");
		}
		else if (_runOpts != null && _runOpts.LowPriority && !_cpuHealed && activeThreads > 0)
		{
			_cpuHealed = true;
			double before = num;
			AddLog("\ud83d\udee0 Tải CPU chỉ " + before.ToString("F0", Inv) + " % ở chế độ ưu tiên thấp - tự chạy lại ở ưu tiên thường...");
			_runOpts.LowPriority = false;
			ChkLowPri.IsChecked = false;
			StressOptions opts = _runOpts;
			long healSeq = StressEngine.StopSeq;
			Dispatcher.InvokeAsync((Func<Task>)(async () =>
			{
				if (!_stopping && !_closed && StressEngine.IsRunning && await Task.Run(() => StressEngine.StartIfNotStoppedSince(opts, healSeq)) && !_closed)
				{
					_cpuChecked = false;
					_cpuLoadSum = 0.0;
					_cpuLoadN = 0;
					await Task.Delay(12000);
					double cpuLoad = _sensors.CpuLoad;
					SelfHealService.Record("stress", "Tải CPU thấp (" + before.ToString("F0", Inv) + " %) khi stress ở ưu tiên thấp", "Chạy lại tải CPU ở ưu tiên thường - hiện " + cpuLoad.ToString("F0", Inv) + " %", cpuLoad >= 70.0);
				}
			}));
		}
		else
		{
			AddLog("⚠ Tải CPU chỉ " + num.ToString("F0", Inv) + " % (" + activeThreads + " luồng đang chạy / " + Environment.ProcessorCount + " luồng logic). " + ((activeThreads == 0) ? "Luồng tải không khởi động được - gửi Nhật ký này cho nhà phát triển." : "Có thể do: phần mềm diệt virus / quản lý máy giới hạn CPU, Windows ở chế độ tiết kiệm pin (Battery saver), hoặc số luồng tải nhỏ hơn số luồng CPU. Thử bỏ \"Ưu tiên thấp\" và cắm sạc."));
		}
	}

	private void AddGpuTileSeries()
	{
		GpuTileResult gpuTileTemperature;
		try
		{
			gpuTileTemperature = _sensors.GetGpuTileTemperature();
		}
		catch (Exception ex)
		{
			Diag.Silent("Stress.GpuTileSeries", ex);
			return;
		}
		if (gpuTileTemperature == null || !gpuTileTemperature.Available || gpuTileTemperature.Asleep || gpuTileTemperature.Celsius <= 0.0 || gpuTileTemperature.Celsius >= 150.0)
		{
			return;
		}
		bool flag = gpuTileTemperature.Detail.StartsWith("≈");
		string label;
		if (gpuTileTemperature.Discrete)
		{
			label = "Card đồ họa rời - lõi";
		}
		else
		{
			label = (flag ? "Card đồ họa onboard (≈ CPU cả chip, chung chip)" : "Card đồ họa onboard - lõi");
		}
		if (_gpuLabelsTick.Contains(label) || (flag && _gpuLabelsTick.Count > 0))
		{
			return;
		}
		TempChart.Add(label, gpuTileTemperature.Celsius, out var created);
		if (created)
		{
			TempChart.Series.First((ChartSeries x) => x.Name == label).Visible = false;
			AddTempSeries(label, "Card đồ họa");
			if (_customSeries)
			{
				OnSeriesVisibilityChanged();
			}
			else
			{
				ApplyTempMode();
			}
		}
	}

	private void UpdateMemStatus()
	{
		if (!StressEngine.MemActive)
		{
			StressEngine.MemThroughputGBps();
			if (StressEngine.MemErrors > 0)
			{
				_sMem.Set("Error", $"Lần chạy trước phát hiện {StressEngine.MemErrors} LỖI DỮ LIỆU RAM - {StressEngine.MemFirstError}");
			}
			else
			{
				_sMem.Set("NA", StressEngine.IsRunning ? "Không chọn RAM trong lần chạy này" : "Chưa chạy");
			}
			return;
		}
		string text = "";
		try
		{
			Native.MEMORYSTATUSEX m = new Native.MEMORYSTATUSEX
			{
				dwLength = (uint)Marshal.SizeOf<Native.MEMORYSTATUSEX>()
			};
			if (Native.GlobalMemoryStatusEx(ref m))
			{
				text = $" | RAM hệ thống {m.dwMemoryLoad} %";
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Stress", "Warn", "Không đọc được RAM hệ thống: " + ex.Message, ex);
		}
		long memErrors = StressEngine.MemErrors;
		double num = StressEngine.MemThroughputGBps();
		string memPhase = StressEngine.MemPhase;
		if (memErrors > 0)
		{
			_sMem.Set("Error", $"PHÁT HIỆN {memErrors} LỖI DỮ LIỆU RAM - {StressEngine.MemFirstError}");
			if (memErrors != _lastMemErr)
			{
				_lastMemErr = memErrors;
				AddLog($"LỖI RAM: {memErrors} qword đọc lại khác dữ liệu đã ghi. {StressEngine.MemFirstError}");
			}
		}
		else if (!StressEngine.IsRunning)
		{
			_sMem.Set("NA", memPhase);
		}
		else if (StressEngine.MemTargetMB <= 0)
		{
			_sMem.Set("Warn", memPhase + " - hãy đóng bớt ứng dụng rồi chạy lại");
		}
		else
		{
			_sMem.Set("Ok", $"{memPhase}: {StressEngine.MemAllocatedMB:N0} / {StressEngine.MemTargetMB:N0} MB | {StressEngine.MemPasses} vòng" + ((num > 0.05) ? $" | {num:F1} GB/s" : "") + " | 0 lỗi" + text);
		}
	}

	private static bool IsCpuTemp(SensorReading r)
	{
		if (r.Kind == SensorKind.Temperature && (r.HardwareType == "Cpu" || r.HardwareType == "Acpi"))
		{
			return !TempScale.IsThresholdName(r.Name);
		}
		return false;
	}

	private double AutoStopLimit()
	{
		if (!double.TryParse(TxtMaxTemp.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || result < 40.0 || result > 120.0)
		{
			return 95.0;
		}
		return result;
	}

	private void CheckAutoStop(SensorReading[] snap)
	{
		if (!StressEngine.IsRunning || _stopping || ChkAutoStop.IsChecked != true)
		{
			_hotTicks = 0;
			return;
		}
		double num = AutoStopLimit();
		double num2 = (from r in snap.Where(IsCpuTemp)
			select r.Value).DefaultIfEmpty(0.0).Max();
		try
		{
			CpuTempResult temperature = CpuThermal.GetTemperature();
			if (temperature.Available && temperature.Tier >= 1 && temperature.Tier <= 3 && temperature.Celsius > num2)
			{
				num2 = temperature.Celsius;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Stress.AutoStopTemp", ex);
		}
		if (num2 >= num)
		{
			if (++_hotTicks >= 2)
			{
				AddLog($"TỰ DỪNG: nhiệt CPU {num2:F1} °C >= ngưỡng {num:F0} °C");
				_autoStopMsg = $"Đã tự dừng vì nhiệt CPU đạt {num2:F1} °C (ngưỡng {num:F0} °C).";
				SystemSounds.Exclamation.Play();
				_hotTicks = 0;
				StopAsync();
			}
		}
		else
		{
			_hotTicks = 0;
		}
	}

	private void UpdateNotes()
	{
		foreach (KeyValuePair<SensorKind, TextBlock> note in _notes)
		{
			if (note.Value.Visibility == Visibility.Visible)
			{
				string text;
				if (note.Key == SensorKind.Fan)
				{
					text = "quạt";
				}
				else if (note.Key == SensorKind.Voltage)
				{
					text = "điện áp";
				}
				else
				{
					text = ((note.Key == SensorKind.Power) ? "công suất" : "xung nhịp");
				}
				if (_sensors.EngineReady && _sensors.IsNativeFallbackMode)
				{
					note.Value.Text = "Chưa đọc được " + text + ": " + DriverBootstrap.DescribeNativeReason();
				}
				else if (_sensors.EngineReady)
				{
					note.Value.Text = "Unsupported — Not exposed by firmware\nMáy này không công bố kênh " + text + " nào ra phần mềm (nhiều laptop, nhất là Dell, giữ trong BIOS/EC).";
				}
				else
				{
					note.Value.Text = "Unavailable — sensor engine not running\n" + _sensors.LhmState;
				}
			}
		}
	}

	private async void BtnStart_Click(object sender, RoutedEventArgs e)
	{
		if (StressEngine.IsRunning || _closed)
		{
			return;
		}
		BtnStart.IsEnabled = false;
		long stopSeq = StressEngine.StopSeq;
		try
		{
			StressOptions o = new StressOptions
			{
				Cpu = (ChkCpu.IsChecked == true),
				Fpu = (ChkFpu.IsChecked == true),
				Cache = (ChkCache.IsChecked == true),
				Mem = (ChkMem.IsChecked == true),
				Disk = (ChkDisk.IsChecked == true),
				Gpu = (ChkGpu.IsChecked == true),
				LowPriority = (ChkLowPri.IsChecked == true)
			};
			if (!o.Cpu && !o.Fpu && !o.Cache && !o.Mem && !o.Disk && !o.Gpu)
			{
				AppDialog.Show(this, "Hãy chọn ít nhất một loại tải.", "Stress Test", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
			else
			{
				if (o.Gpu && !ShopLicenseUi.EnsureAllowed(this, "stress.gpu"))
				{
					return;
				}
				if (!int.TryParse(TxtThreads.Text, out var result) || result < 1)
				{
					result = Environment.ProcessorCount;
				}
				o.Threads = Math.Min(result, Environment.ProcessorCount * 2);
				TxtThreads.Text = o.Threads.ToString();
				if (o.Mem)
				{
					if (!int.TryParse(TxtMemPct.Text, out var result2))
					{
						result2 = 85;
					}
					o.MemTargetPercent = Math.Max(50, Math.Min(92, result2));
					TxtMemPct.Text = o.MemTargetPercent.ToString();
					StressEngine.MemPlan memPlan = StressEngine.PlanMem(o.MemTargetPercent);
					o.MemMB = memPlan.BudgetMB;
					_lastMemErr = 0L;
					AddLog($"RAM: tổng {memPlan.TotalBytes >> 20:N0} MB, trống {memPlan.AvailBytes >> 20:N0} MB -> cấp phát ~{memPlan.BudgetMB:N0} MB (mục tiêu hệ thống {o.MemTargetPercent} %, chừa {memPlan.ReserveBytes >> 20:N0} MB)." + ((memPlan.Note.Length > 0) ? (" Lưu ý: " + memPlan.Note) : ""));
				}
				SaveRunPrefs(o);
				if (o.Disk)
				{
					StressOptions stressOptions = o;
					stressOptions.DiskPath = await Task.Run(() => StressEngine.PrepareDiskFile());
				}
				if (_closed)
				{
					return;
				}
				_autoStopMsg = null;
				_sensors.ResetStats();
				_hotTicks = 0;
				bool flag = _sensors.Latest.Any(IsCpuTemp);
				if (!flag)
				{
					try
					{
						CpuTempResult temperature = CpuThermal.GetTemperature();
						flag = temperature.Available && temperature.Tier >= 1 && temperature.Tier <= 3;
					}
					catch (Exception ex)
					{
						Diag.Silent("Stress.AutoStopProbe", ex);
					}
				}
				if (ChkAutoStop.IsChecked == true && !flag)
				{
					AddLog("CẢNH BÁO: chưa có cảm biến nhiệt CPU nên chức năng tự dừng sẽ KHÔNG hoạt động (thử chạy bằng Administrator).");
				}
				_gpuRequested = o.Gpu;
				_cpuRequested = o.Cpu || o.Fpu;
				_cpuChecked = false;
				_cpuLoadSum = 0.0;
				_cpuLoadN = 0;
				_gpuRetried = false;
				_cpuHealed = false;
				_runOpts = o;
				_loggedGpuLoad = false;
				_gpuErrLogged = null;
				_gpuSlowLogged = false;
				_gpuRate = 0.0;
				_gpuRateBatches = 0L;
				_gpuRateAt = DateTime.UtcNow;
				_gpuLogAt = DateTime.UtcNow;
				if (o.Gpu)
				{
					GpuStress.FineGrainedDispatch = true;
				}
				if (!(await Task.Run(() => StressEngine.StartIfNotStoppedSince(o, stopSeq))) || _closed)
				{
					if (_closed)
					{
						StressEngine.Stop();
					}
					return;
				}
				_sw.Restart();
				_pwr.Start();
				_session.Start();
				_stopReason = null;
				_lastResult = null;
				TempChart.ClearHistory();
				UsageChart.ClearHistory();
				int num = DurationMinutes();
				if (num > 0)
				{
					AddLog("Hẹn giờ: tự dừng sau " + num + " phút và hiện bảng kết quả.");
				}
				(string, string) tuple = _pwr.Status();
				if (tuple.Item1 != "Ok" && tuple.Item1 != "Info")
				{
					AddLog("NGUỒN lúc bắt đầu: " + tuple.Item2 + ". Nên cắm sạc chính hãng đủ công suất rồi chạy để kết quả đúng.");
				}
				TxtStart.Text = "Bắt đầu lúc: " + DateTime.Now.ToString("HH:mm:ss");
				AddLog($"Bắt đầu: {o.Threads} luồng, CPU={o.Cpu} FPU={o.Fpu} Cache={o.Cache} RAM={(o.Mem ? (o.MemMB + " MB") : "off")} Disk={o.Disk} GPU={o.Gpu}, ưu tiên thấp={o.LowPriority}");
				if (StressEngine.ThrottleNote.Length > 0)
				{
					AddLog(StressEngine.ThrottleNote + ".");
				}
				SetState("Đang chạy", "Ok");
				BtnStop.IsEnabled = true;
			}
		}
		catch (Exception ex2)
		{
			Diag.Log("Stress", "Error", "Không bắt đầu được: " + Diag.Reason(ex2), ex2);
			AppDialog.Show(this, L("Không bắt đầu được stress test:\n", "Could not start the stress test:\n") + Diag.UserReason(ex2), "Stress Test", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
		finally
		{
			BtnStart.IsEnabled = !StressEngine.IsRunning;
		}
	}

	private async void BtnStop_Click(object sender, RoutedEventArgs e)
	{
		await StopAsync();
	}

	private async Task StopAsync()
	{
		if (_stopping)
		{
			return;
		}
		_stopping = true;
		BtnStop.IsEnabled = false;
		try
		{
			await Task.Run(() =>
			{
				StressEngine.Stop();
			});
			StressEngine.DeleteDiskFile();
			_sw.Stop();
			_pwr.Stop();
			AddLog("Đã dừng" + ((_stopReason != null) ? (" (" + _stopReason + ")") : "") + ". Tổng thời gian: " + _sw.Elapsed.ToString("hh\\:mm\\:ss"));
			AddLog(_pwr.Summary());
			if (_session.Running)
			{
				bool chargerProblem = _pwr.Unplugs > 0 || _pwr.WeakCharger;
				bool onBattery = _pwr.Known && _pwr.HasBattery && !_pwr.OnAc;
				_lastResult = _session.Finish(_sw.Elapsed, chargerProblem, onBattery, _pwr.Status().Detail);
				string[] array = _lastResult.ToStatsText().Split('\n');
				foreach (string text in array)
				{
					AddLog(text.TrimEnd('\r'));
				}
			}
			if (_autoStopMsg != null)
			{
				SetState("Đã tự dừng (quá nhiệt)", "Err");
			}
			else if (_stopReason != null)
			{
				SetState("Xong - " + _stopReason, "Ok");
			}
			else
			{
				SetState("Đã dừng", "Na");
			}
		}
		finally
		{
			BtnStart.IsEnabled = true;
			_stopping = false;
		}
	}

	private int DurationMinutes()
	{
		if (!(CboDuration?.SelectedItem is ComboBoxItem comboBoxItem) || !int.TryParse(comboBoxItem.Tag as string, out var result))
		{
			return 0;
		}
		return result;
	}

	private void CheckDuration()
	{
		if (StressEngine.IsRunning && !_stopping)
		{
			int num = DurationMinutes();
			if (num > 0 && !(_sw.Elapsed.TotalSeconds < (double)(num * 60)))
			{
				_stopReason = "Hết thời gian " + num + " phút";
				AddLog("Hết thời gian test " + num + " phút - tự dừng.");
				StopAsync();
			}
		}
	}

	private void SampleSession(SensorReading[] snap, bool thr)
	{
		if (StressEngine.IsRunning && _session.Running)
		{
			CpuTempResult temperature = CpuThermal.GetTemperature();
			double? cpuTempC = (temperature.Available ? new double?(temperature.Celsius) : ((double?)null));
			GpuTileResult gpuTileTemperature = _sensors.GetGpuTileTemperature();
			double? gpuTempC = ((gpuTileTemperature.Available && !gpuTileTemperature.Asleep && !(gpuTileTemperature.Text ?? "").StartsWith("~", StringComparison.Ordinal)) ? new double?(gpuTileTemperature.Celsius) : ((double?)null));
			List<SensorReading> source = snap.Where((SensorReading r) => r.Kind == SensorKind.Power && r.HardwareType == "Cpu" && r.Value > 0.05).ToList();
			SensorReading sensorReading = source.FirstOrDefault((SensorReading r) => Has(r, "Package")) ?? source.FirstOrDefault();
			List<SensorReading> list = snap.Where((SensorReading r) => r.Kind == SensorKind.Clock && r.HardwareType == "Cpu" && !Has(r, "Bus") && !Has(r, "Effective")).ToList();
			double? maxClockMhz = ((list.Count > 0) ? new double?(list.Max((SensorReading r) => r.Value)) : ((double?)null));
			_session.Sample(_sw.Elapsed.TotalSeconds, cpuTempC, gpuTempC, sensorReading?.Value, maxClockMhz, _sensors.CpuLoad, thr);
			long tickCount = Environment.TickCount64;
			double num = Math.Max(85.0, AutoStopLimit() - 5.0);
			if (cpuTempC.HasValue && cpuTempC.Value >= num && tickCount - _lastHotAlert > 60000)
			{
				_lastHotAlert = tickCount;
				Alert("\ud83d\udd25 CPU nóng " + cpuTempC.Value.ToString("F0", Inv) + " °C (ngưỡng báo " + num.ToString("F0", Inv) + " °C)", power: false);
			}
			if (gpuTempC.HasValue && gpuTempC.Value >= 90.0 && tickCount - _lastGpuAlert > 60000)
			{
				_lastGpuAlert = tickCount;
				Alert("\ud83d\udd25 GPU nóng " + gpuTempC.Value.ToString("F0", Inv) + " °C", power: false);
			}
		}
	}

	private void Alert(string msg, bool power)
	{
		AddLog(msg);
		if (ChkSound.IsChecked == true)
		{
			(power ? SystemSounds.Hand : SystemSounds.Exclamation).Play();
		}
	}

	private void BtnBigView_Changed(object sender, RoutedEventArgs e)
	{
		bool valueOrDefault = BtnBigView.IsChecked == true;
		ColLeft.Width = (valueOrDefault ? new GridLength(0.0) : new GridLength(270.0));
		ColGap.Width = (valueOrDefault ? new GridLength(0.0) : new GridLength(10.0));
		LeftPane.Visibility = (valueOrDefault ? Visibility.Collapsed : Visibility.Visible);
		BigPanel.Visibility = ((!valueOrDefault) ? Visibility.Collapsed : Visibility.Visible);
		TileList.Visibility = (valueOrDefault ? Visibility.Collapsed : Visibility.Visible);
		CoreTempCard.Visibility = (valueOrDefault ? Visibility.Collapsed : Visibility.Visible);
		BtnBigView.Content = (valueOrDefault ? L("⛶ Thu nhỏ", "⛶ Smaller") : L("⛶ Xem to", "⛶ Big view"));
		Tabs.SelectedIndex = 0;
	}

	private void CboWindow_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (TempChart != null && UsageChart != null && CboWindow.SelectedItem is ComboBoxItem comboBoxItem && int.TryParse(comboBoxItem.Tag as string, out var result))
		{
			AidaChart[] array = new AidaChart[2] { TempChart, UsageChart };
			foreach (AidaChart obj in array)
			{
				obj.ShowAll = result <= 0;
				obj.MaxPoints = ((result > 0) ? result : 240);
				obj.InvalidateVisual();
			}
		}
	}

	private void BtnClose_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private void BtnOpenRamLab_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			RamDeepTestWindow.ShowFor(this);
		}
		catch (Exception ex)
		{
			AppDialog.Show(this, L("Không mở được RAM chuyên sâu: ", "Could not open the RAM deep test: ") + Diag.UserReason(ex), "Stress Test", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private void OverviewGrid_SizeChanged(object sender, SizeChangedEventArgs e)
	{
		double actualWidth = OverviewGrid.ActualWidth;
		double actualHeight = OverviewGrid.ActualHeight;
		int num;
		if (actualWidth >= 640.0)
		{
			num = 4;
		}
		else
		{
			num = ((actualWidth >= 470.0) ? 3 : 2);
		}
		if (TileColumns != num)
		{
			TileColumns = num;
		}
		bool flag = actualHeight >= 640.0 || actualWidth < 520.0;
		if (_chartsStacked != flag)
		{
			_chartsStacked = flag;
			if (flag)
			{
				ChartRowTop.Height = new GridLength(1.4, GridUnitType.Star);
				ChartRowGap.Height = new GridLength(8.0);
				ChartRowBottom.Height = new GridLength(1.0, GridUnitType.Star);
				Grid.SetColumnSpan(TempChartBox, 3);
				Grid.SetRow(UsageChartBox, 2);
				Grid.SetColumn(UsageChartBox, 0);
				Grid.SetColumnSpan(UsageChartBox, 3);
			}
			else
			{
				ChartRowTop.Height = new GridLength(1.0, GridUnitType.Star);
				ChartRowGap.Height = new GridLength(0.0);
				ChartRowBottom.Height = new GridLength(0.0);
				Grid.SetColumnSpan(TempChartBox, 1);
				Grid.SetRow(UsageChartBox, 0);
				Grid.SetColumn(UsageChartBox, 2);
				Grid.SetColumnSpan(UsageChartBox, 1);
			}
		}
	}

	private void Window_Closing(object sender, CancelEventArgs e)
	{
		_closed = true;
		_timer.Stop();
		Task.Run(async () =>
		{
			try
			{
				StressEngine.Stop();
			}
			catch (Exception ex)
			{
				Diag.Log("Stress", "Warn", "Dừng khi đóng cửa sổ lỗi: " + ex.Message, ex);
			}
			for (int i = 0; i < 10; i++)
			{
				try
				{
					StressEngine.DeleteDiskFile();
				}
				catch (Exception ex2)
				{
					Diag.Silent("Stress.DeleteDiskFile", ex2);
				}
				if (!File.Exists(StressEngine.DiskFilePath))
				{
					break;
				}
				await Task.Delay(500);
			}
		});
		_sensors.SetActive(active: false);
	}

}
