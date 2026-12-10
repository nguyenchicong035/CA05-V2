using System;
using System.CodeDom.Compiler;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using SysInfo.Services;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Views.Controls;

namespace SysInfoWpf.Views;

public partial class BatteryTestView : UserControl, IComponentConnector, IStyleConnector
{
	private struct SYSTEM_POWER_STATUS
	{
		public byte ACLineStatus;

		public byte BatteryFlag;

		public byte BatteryLifePercent;

		public byte SystemStatusFlag;

		public int BatteryLifeTime;

		public int BatteryFullLifeTime;
	}

	private class SamplePoint
	{
		public int T { get; set; }

		public int P { get; set; }
	}

	private class SessionRecord
	{
		public DateTime Start { get; set; }

		public DateTime End { get; set; }

		public int StartPct { get; set; }

		public int EndPct { get; set; }

		public int StopLevel { get; set; }

		public double DurationSec { get; set; }

		public string EndReason { get; set; } = "";

		public bool CpuLoadEnabled { get; set; }

		public int CpuLoadPercent { get; set; }

		public bool KeepAwake { get; set; }

		public bool IsCharging { get; set; }

		public bool Mixed { get; set; }

		public List<SamplePoint> Points { get; set; } = new List<SamplePoint>();
	}

	private enum DlgResult
	{
		Primary,
		Secondary,
		Expired
	}

	private struct RatePoint
	{
		public DateTime Utc;

		public int Pct;
	}

	private DispatcherTimer _xTimer;

	private DispatcherTimer _xCpuTimer;

	private bool _xBusy;

	private BatteryTestProfile _xProfile;

	private string _xWatts = "--";

	private int _xBrightnessBackup = -1;

	private bool _xBrightnessBusy;

	private IDisposable _xSensorFast;

	private bool _xMetricPending;

	private string _gpuLayoutKey = "";

	private TextBlock _gpuLabelTb;

	private TextBlock _gpuValueTb;

	private TextBlock _gpuNameTb;

	private readonly List<TextBlock> _gpuLines = new List<TextBlock>();

	private const uint ES_CONTINUOUS = 2147483648u;

	private const uint ES_SYSTEM_REQUIRED = 1u;

	private const uint ES_DISPLAY_REQUIRED = 2u;

	private const int SampleIntervalSec = 5;

	private readonly BatteryTestEngine _engine = new BatteryTestEngine();

	private bool _starting;

	private string _alertText;

	private DateTime _alertUtc = DateTime.MinValue;

	private readonly List<SamplePoint> _samples = new List<SamplePoint>();

	private bool _loading = true;

	private bool _recoveryChecked;

	private bool _running;

	private DateTime _sessionStartUtc;

	private DateTime _resumeUtc;

	private double _baseElapsed;

	private int _startPct;

	private int _lastSampleT = -5;

	private int _stopLevel = 20;

	private int _lastPct = -1;

	private string _sessionId = Guid.NewGuid().ToString("N");

	private bool _lastAc;

	private int _lastPersistPct = -1;

	private bool _sawCharge;

	private bool _sawDischarge;

	private const string ModeMixedLabel = "HỖN HỢP";

	private const int RateWindowMax = 5;

	private const int RateWindowMin = 3;

	private readonly List<RatePoint> _rateWin = new List<RatePoint>();

	private bool _rateWinAc;

	private DateTime _rateLastUtc = DateTime.MinValue;

	private int _rateLastPct = -1;

	private double _secDischarge;

	private double _secCharge;

	private int _pctDischarge;

	private int _pctCharge;

	private const int AlarmSecondsShutdown = 10;

	private const int AlarmSecondsNotify = 5;

	private CancellationTokenSource _alarmCts;

	private static readonly Dictionary<string, string[]> BtPalette = new Dictionary<string, string[]>
	{
		["BtCardBg"] = new string[2] { "#FFFFFF", "#161F30" },
		["BtCardBorder"] = new string[2] { "#E3E3E3", "#2D3748" },
		["BtPanelBg"] = new string[2] { "#F8FAFC", "#1E293B" },
		["BtPanelBorder"] = new string[2] { "#E2E8F0", "#2D3748" },
		["BtText"] = new string[2] { "#1B1B1B", "#F8FAFC" },
		["BtTitle"] = new string[2] { "#334155", "#F8FAFC" },
		["BtSub"] = new string[2] { "#6B6B6B", "#94A3B8" },
		["BtInputBg"] = new string[2] { "#FFFFFF", "#0F172A" },
		["BtInputBorder"] = new string[2] { "#CBD5E1", "#334155" },
		["BtPillBg"] = new string[2] { "#FFFFFF", "#1E293B" },
		["BtPillBorder"] = new string[2] { "#CBD5E1", "#334155" },
		["BtPillText"] = new string[2] { "#334155", "#FFFFFF" },
		["BtPillActiveBg"] = new string[2] { "#EFF6FF", "#1E3A5F" },
		["BtPillActiveBorder"] = new string[2] { "#3B82F6", "#3B82F6" },
		["BtPillActiveText"] = new string[2] { "#1D4ED8", "#BFDBFE" },
		["BtAccent"] = new string[2] { "#0F6CBD", "#38BDF8" },
		["BtBtnBg"] = new string[2] { "#F3F3F3", "#1E293B" },
		["BtBtnBorder"] = new string[2] { "#D6D6D6", "#334155" },
		["BtBtnText"] = new string[2] { "#1B1B1B", "#F8FAFC" },
		["BtDangerBg"] = new string[2] { "#FDE7E9", "#3B1620" },
		["BtDangerFg"] = new string[2] { "#C42B1C", "#FCA5A5" },
		["BtDangerBorder"] = new string[2] { "#F6C7CB", "#7F1D1D" },
		["BtAccentBg"] = new string[2] { "#EAF3FC", "#172A46" },
		["BtAccentFg"] = new string[2] { "#0F6CBD", "#7DD3FC" },
		["BtAccentBorder"] = new string[2] { "#C7E0F4", "#1E40AF" },
		["BtSep"] = new string[2] { "#EEEEEE", "#2D3748" },
		["BtHover"] = new string[2] { "#F1F5F9", "#263248" },
		["BtBadgeGoldBg"] = new string[2] { "#FEF3C7", "#3A2E0B" },
		["BtBadgeRedBg"] = new string[2] { "#FEE2E2", "#3F1519" },
		["BtChartGrid"] = new string[2] { "#E5E7EB", "#334155" },
		["BtChartAxis"] = new string[2] { "#94A3B8", "#475569" },
		["BtChartLabel"] = new string[2] { "#64748B", "#94A3B8" },
		["BtChartLine"] = new string[2] { "#0F6CBD", "#38BDF8" }
	};

	private static readonly Dictionary<string, string> BtFromTheme = new Dictionary<string, string>
	{
		["BtCardBg"] = "SurfaceBrush",
		["BtCardBorder"] = "LineBrush",
		["BtPanelBg"] = "Surface2Brush",
		["BtPanelBorder"] = "LineBrush",
		["BtText"] = "TextBrush",
		["BtTitle"] = "TextBrush",
		["BtSub"] = "TextMutedBrush",
		["BtInputBg"] = "InputBgBrush",
		["BtInputBorder"] = "LineStrongBrush",
		["BtPillBg"] = "Surface2Brush",
		["BtPillBorder"] = "LineBrush",
		["BtPillText"] = "TextBrush",
		["BtPillActiveBg"] = "AccentSoftBrush",
		["BtPillActiveBorder"] = "AccentBrush",
		["BtPillActiveText"] = "AccentDarkBrush",
		["BtAccent"] = "AccentBrush",
		["BtBtnBg"] = "ButtonBgBrush",
		["BtBtnBorder"] = "LineBrush",
		["BtBtnText"] = "TextBrush",
		["BtAccentBg"] = "AccentSoftBrush",
		["BtAccentFg"] = "AccentDarkBrush",
		["BtAccentBorder"] = "AccentBrush",
		["BtSep"] = "LineBrush",
		["BtHover"] = "HoverBrush",
		["BtChartGrid"] = "GridLineBrush",
		["BtChartAxis"] = "LineStrongBrush",
		["BtChartLabel"] = "TextMutedBrush",
		["BtChartLine"] = "AccentBrush"
	};

	private static readonly string[] StateKeys = new string[8] { "bt.state.idle", "bt.state.running", "bt.state.stopped", "bt.state.done", "bt.state.recovered", "bt.state.saved", "bt.state.charging", "bt.state.discharging" };

	private DispatcherTimer _stopLiveTimer;

	private const int AlarmIntervalMs = 1500;

	private static byte[] _dingDongWav;

	private static ControlTemplate _modernButtonTemplate;

	private static readonly double[] ChartStepsMin = new double[9] { 3.0, 6.0, 15.0, 30.0, 60.0, 120.0, 180.0, 360.0, 720.0 };

	private const double SettingsCardWidth = 560.0;

	private DateTime _settingsClosedUtc = DateTime.MinValue;

	private bool _winReportBusy;

	public BatteryTestProfile SelectedProfile => _xProfile;

	private static UserPrefs Prefs => UserPrefs.Current;

	private static string SessionPath => BatteryStorage.Combine("battery_recovery.csv");

	private static string WinReportPath => BatteryStorage.Combine("Windows_Battery_Report.html");

	public bool IsTestRunning => _engine.IsRunning;

	private static bool IsDark => ThemeManager.IsDark;

	private void InitHistoryPanel()
	{
		IsVisibleChanged += (object s, DependencyPropertyChangedEventArgs e) =>
		{
			if (IsVisible)
			{
				RefreshHistory();
			}
		};
	}

	private void ApplyHistoryLanguage()
	{
		if (gridHistory != null)
		{
			txtHistTitle.Text = LanguageManager.T("bh.title");
			txtHistEmpty.Text = LanguageManager.T("bh.empty");
			SetHistHeader(colHistDate, "bh.col.datetime");
			SetHistHeader(colHistDuration, "bh.col.duration");
			SetHistHeader(colHistDrop, "bh.col.drop");
			SetHistHeader(colHistRate, "bh.col.rate");
			SetHistHeader(colHistDesign, "bh.col.design");
			SetHistHeader(colHistFull, "bh.col.full");
			SetHistHeader(colHistWear, "bh.col.wear");
			SetHistHeader(colHistHealth, "bh.col.health");
			SetHistHeader(colHistActions, "bh.col.actions");
			RefreshHistory();
		}
	}

	private static void SetHistHeader(DataGridColumn col, string key)
	{
		col.Header = new TextBlock
		{
			Text = LanguageManager.T(key),
			TextWrapping = TextWrapping.Wrap
		};
	}

	private void RefreshHistory()
	{
		if (gridHistory == null)
		{
			return;
		}
		try
		{
			List<BatteryHistoryRow> list = (from x in BatteryReportService.LoadHistory()
				select BuildHistoryRow(x)).ToList();
			gridHistory.ItemsSource = list;
			bool flag = list.Count == 0;
			gridHistory.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
			txtHistEmpty.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		}
		catch (Exception ex)
		{
			Diag.Log("BatteryTest", "Warn", "Nạp lịch sử test pin lỗi: " + Diag.Reason(ex), ex);
		}
	}

	private static BatteryHistoryRow BuildHistoryRow(BatterySession s)
	{
		string text = LanguageManager.T("bh.na");
		CultureInfo culture = LanguageManager.Culture;
		TimeSpan timeSpan = TimeSpan.FromSeconds(Math.Max(0.0, s.ElapsedSec));
		string durationText = $"{(int)timeSpan.TotalHours:00}:{timeSpan.Minutes:00}:{timeSpan.Seconds:00}";
		string dropText = s.DropPercent + "% / " + (s.DropMWh.HasValue ? (LanguageManager.FormatNumber(s.DropMWh.Value) + " mWh") : text);
		string rateText = (s.AvgRateMW.HasValue ? (LanguageManager.FormatNumber(s.AvgRateMW.Value) + " mW") : text);
		string designText = ((s.DesignCapacityMWh > 0) ? (LanguageManager.FormatNumber(s.DesignCapacityMWh) + " mWh") : text);
		string fullText = ((s.FullChargeCapacityMWh > 0) ? (LanguageManager.FormatNumber(s.FullChargeCapacityMWh) + " mWh") : text);
		string wearText = (s.WearPercent.HasValue ? (s.WearPercent.Value.ToString("0.#", culture) + "%") : text);
		return new BatteryHistoryRow
		{
			Session = s,
			StartText = LanguageManager.FormatDateTime(s.StartTime),
			DurationText = durationText,
			DropText = dropText,
			RateText = rateText,
			DesignText = designText,
			FullText = fullText,
			WearText = wearText,
			HealthText = LanguageManager.T("bh.health." + s.HealthCode),
			ViewText = LanguageManager.T("bh.act.view"),
			DeleteText = LanguageManager.T("bh.act.delete"),
			CanDelete = (s.Status != BatterySessionStatus.Running)
		};
	}

	private static BatteryHistoryRow RowOf(object sender)
	{
		return (sender as FrameworkElement)?.Tag as BatteryHistoryRow;
	}

	private void HistView_Click(object sender, RoutedEventArgs e)
	{
		BatteryHistoryRow batteryHistoryRow = RowOf(sender);
		if (batteryHistoryRow != null)
		{
			ShowHistoryDetail(batteryHistoryRow);
		}
	}

	private void HistDelete_Click(object sender, RoutedEventArgs e)
	{
		BatteryHistoryRow batteryHistoryRow = RowOf(sender);
		if (batteryHistoryRow != null)
		{
			Window window = Window.GetWindow(this);
			if (batteryHistoryRow.Session.Status == BatterySessionStatus.Running)
			{
				AppDialog.Show(window, LanguageManager.T("bh.err.running"), LanguageManager.T("bh.err.title"), MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
			else if (AppDialog.Show(window, LanguageManager.T("bh.confirm.delete", LanguageManager.FormatDateTime(batteryHistoryRow.Session.StartTime)), LanguageManager.T("bh.confirm.title"), MessageBoxButton.YesNo, MessageBoxImage.Exclamation, MessageBoxResult.No) == MessageBoxResult.Yes)
			{
				BatteryReportService.DeleteSession(batteryHistoryRow.Session.Id);
				RefreshHistory();
			}
		}
	}

	private void GridHistory_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (!e.Handled)
		{
			e.Handled = true;
			MouseWheelEventArgs e2 = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
			{
				RoutedEvent = UIElement.MouseWheelEvent,
				Source = sender
			};
			scrollRoot.RaiseEvent(e2);
		}
	}

	private void ShowHistoryDetail(BatteryHistoryRow row)
	{
		BatterySession session = row.Session;
		string text = LanguageManager.T("bh.na");
		string value = text;
		if (session.Profile.HasValue)
		{
			value = LanguageManager.T(BatteryProfiles.Get(session.Profile.Value).NameKey);
		}
		else if (!string.IsNullOrWhiteSpace(session.ProfileDisplayName))
		{
			value = session.ProfileDisplayName;
		}
		List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>
		{
			new KeyValuePair<string, string>(LanguageManager.T("bh.detail.device"), string.IsNullOrWhiteSpace(session.DeviceName) ? text : session.DeviceName),
			new KeyValuePair<string, string>(LanguageManager.T("bh.detail.start"), LanguageManager.FormatDateTime(session.StartTime)),
			new KeyValuePair<string, string>(LanguageManager.T("bh.detail.end"), session.EndTime.HasValue ? LanguageManager.FormatDateTime(session.EndTime.Value) : text),
			new KeyValuePair<string, string>(LanguageManager.T("bh.col.duration"), row.DurationText),
			new KeyValuePair<string, string>(LanguageManager.T("bh.detail.levels"), session.StartPercent + "% → " + session.EndPercent + "%"),
			new KeyValuePair<string, string>(LanguageManager.T("bh.detail.stop"), session.TargetPercent + "%"),
			new KeyValuePair<string, string>(LanguageManager.T("bh.detail.profile"), value),
			new KeyValuePair<string, string>(LanguageManager.T("bh.col.drop"), row.DropText),
			new KeyValuePair<string, string>(LanguageManager.T("bh.col.rate"), row.RateText),
			new KeyValuePair<string, string>(LanguageManager.T("bh.col.design"), row.DesignText),
			new KeyValuePair<string, string>(LanguageManager.T("bh.col.full"), row.FullText),
			new KeyValuePair<string, string>(LanguageManager.T("bh.col.wear"), row.WearText),
			new KeyValuePair<string, string>(LanguageManager.T("bh.col.health"), row.HealthText),
			new KeyValuePair<string, string>(LanguageManager.T("bh.detail.steps"), session.Steps.Count.ToString(LanguageManager.Culture)),
			new KeyValuePair<string, string>(LanguageManager.T("bh.detail.warnings"), session.WarningCount.ToString(LanguageManager.Culture)),
			new KeyValuePair<string, string>(LanguageManager.T("bh.detail.status"), LanguageManager.T("bh.status." + session.Status))
		};
		if (!string.IsNullOrWhiteSpace(session.StopReason))
		{
			list.Add(new KeyValuePair<string, string>(LanguageManager.T("bh.detail.reason"), session.StopReason));
		}
		Brush background = Res("BtCardBg");
		Brush foreground = Res("BtText");
		Brush foreground2 = Res("BtSub");
		Grid grid = new Grid
		{
			Margin = new Thickness(16.0, 14.0, 16.0, 8.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(190.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		for (int i = 0; i < list.Count; i++)
		{
			grid.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
			TextBlock element = new TextBlock
			{
				Text = list[i].Key,
				Foreground = foreground2,
				Margin = new Thickness(0.0, 4.0, 10.0, 4.0),
				TextWrapping = TextWrapping.Wrap
			};
			TextBlock element2 = new TextBlock
			{
				Text = list[i].Value,
				Foreground = foreground,
				FontWeight = FontWeights.SemiBold,
				Margin = new Thickness(0.0, 4.0, 0.0, 4.0),
				TextWrapping = TextWrapping.Wrap
			};
			Grid.SetRow(element, i);
			Grid.SetColumn(element, 0);
			Grid.SetRow(element2, i);
			Grid.SetColumn(element2, 1);
			grid.Children.Add(element);
			grid.Children.Add(element2);
		}
		Button button = new Button
		{
			Content = LanguageManager.T("bh.detail.close"),
			Padding = new Thickness(18.0, 5.0, 18.0, 5.0),
			Margin = new Thickness(16.0, 4.0, 16.0, 14.0),
			HorizontalAlignment = HorizontalAlignment.Right,
			IsCancel = true,
			IsDefault = true
		};
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			MaxHeight = 520.0,
			Content = grid
		});
		stackPanel.Children.Add(button);
		Window window = Window.GetWindow(this);
		Window win = new Window
		{
			Title = LanguageManager.T("bh.detail.title"),
			Width = 540.0,
			SizeToContent = SizeToContent.Height,
			ResizeMode = ResizeMode.NoResize,
			ShowInTaskbar = false,
			Background = background,
			FontFamily = FontFamily,
			FontSize = 13.0,
			Content = stackPanel
		};
		DialogSizing.ClampMaxSize(win);
		if (window != null)
		{
			win.Owner = window;
			win.WindowStartupLocation = WindowStartupLocation.CenterOwner;
		}
		else
		{
			win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
		}
		button.Click += (object s2, RoutedEventArgs e2) =>
		{
			win.Close();
		};
		win.ShowDialog();
	}

	private void SetSensorFast(bool on)
	{
		if (on)
		{
			if (_xSensorFast == null && App.Sensors != null)
			{
				_xSensorFast = App.Sensors.AcquireFast();
			}
		}
		else
		{
			_xSensorFast?.Dispose();
			_xSensorFast = null;
		}
	}

	private void ExtraUi_Loaded(object sender, RoutedEventArgs e)
	{
		if (_xTimer != null)
		{
			return;
		}
		LanguageManager.LanguageChanged += OnExtraLanguageChanged;
		txtStop.TextChanged -= XStopChanged;
		txtStop.TextChanged += XStopChanged;
		SettingsPopup.Closed -= XSettingsClosed;
		SettingsPopup.Closed += XSettingsClosed;
		IsVisibleChanged -= XVisibleChanged;
		IsVisibleChanged += XVisibleChanged;
		SystemMetricService.Updated -= OnMetricsUpdated;
		SystemMetricService.Updated += OnMetricsUpdated;
		SystemMetricService.StartMonitoring();
		ShowPercentFallback();
		_xTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(2L)
		};
		_xTimer.Tick += async (object? s, EventArgs a) =>
		{
			if (IsVisible)
			{
				await RefreshLiveAsync();
			}
		};
		_xTimer.Start();
		_xCpuTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1L)
		};
		_xCpuTimer.Tick += (object? s, EventArgs a) =>
		{
			UpdateCpuCard();
		};
		_xCpuTimer.Start();
		LocalizeExtra();
		RefreshBadge();
		UpdateCpuCard();
		RefreshLiveAsync();
	}

	private void ExtraUi_Unloaded(object sender, RoutedEventArgs e)
	{
		LanguageManager.LanguageChanged -= OnExtraLanguageChanged;
		txtStop.TextChanged -= XStopChanged;
		SettingsPopup.Closed -= XSettingsClosed;
		IsVisibleChanged -= XVisibleChanged;
		SystemMetricService.Updated -= OnMetricsUpdated;
		SystemMetricService.SetActive(active: false);
		SetSensorFast(on: false);
		_xTimer?.Stop();
		_xTimer = null;
		_xCpuTimer?.Stop();
		_xCpuTimer = null;
	}

	private void XStopChanged(object sender, TextChangedEventArgs e)
	{
		RefreshBadge();
	}

	private void XSettingsClosed(object sender, EventArgs e)
	{
		RefreshBadge();
	}

	private void OnMetricsUpdated()
	{
		if (!_xMetricPending)
		{
			_xMetricPending = true;
			Dispatcher.BeginInvoke((Action)(() =>
			{
				_xMetricPending = false;
				UpdateCpuCard();
			}), DispatcherPriority.Normal);
		}
	}

	private void XVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
	{
		if (IsVisible)
		{
			ShowPercentFallback();
			RefreshLiveAsync();
			UpdateCpuCard();
		}
		else
		{
			SystemMetricService.SetActive(active: false);
			SetSensorFast(on: false);
		}
	}

	private void OnExtraLanguageChanged()
	{
		if (!Dispatcher.CheckAccess())
		{
			Dispatcher.BeginInvoke(new Action(OnExtraLanguageChanged));
			return;
		}
		LocalizeExtra();
		RefreshBadge();
		UpdateCpuCard();
	}

	private void LocalizeExtra()
	{
		LocalizeTree(this);
		btnRecoverLog.Content = LanguageManager.T("bt.logfolder");
	}

	private static void LocalizeTree(DependencyObject d)
	{
		if (d is TextBlock { Tag: string tag } textBlock && tag.StartsWith("L:", StringComparison.Ordinal))
		{
			textBlock.Text = LanguageManager.T(tag.Substring(2));
		}
		foreach (object child in LogicalTreeHelper.GetChildren(d))
		{
			if (child is DependencyObject d2)
			{
				LocalizeTree(d2);
			}
		}
	}

	private void Profile_Checked(object sender, RoutedEventArgs e)
	{
		if (sender is RadioButton { Tag: string tag } && Enum.TryParse<BatteryTestProfile>(tag, out var result))
		{
			_xProfile = result;
		}
		if (IsLoaded)
		{
			RefreshBadge();
		}
	}

	private void RefreshBadge()
	{
		if (txtBadge != null && txtStop != null)
		{
			int num = ParseStopLevel();
			txtBadge.Text = BatteryProfiles.Get(_xProfile).Name + " • " + LanguageManager.T("bt.badge.stop", (num >= 0) ? (num + "%") : "--%") + " • " + LanguageManager.T("bt.badge.rate", _xWatts);
		}
	}

	private async Task RefreshLiveAsync()
	{
		if (_xBusy)
		{
			return;
		}
		_xBusy = true;
		try
		{
			BatterySnapshot batterySnapshot = await Task.Run(() => BatteryService.Read());
			if (batterySnapshot != null && batterySnapshot.HasBattery)
			{
				ApplyLive(batterySnapshot);
			}
			else
			{
				ShowPercentFallback();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTest.UiLive", ex);
			ShowPercentFallback();
		}
		finally
		{
			_xBusy = false;
		}
	}

	private void ShowPercentFallback()
	{
		if (_running || txtPercent == null)
		{
			return;
		}
		try
		{
			if (ReadPower(out var pct, out var ac, out var _))
			{
				txtPercent.Text = pct + "%";
				SetLevelIcon(pct, ac);
			}
			else
			{
				txtPercent.Text = LanguageManager.T("bt.card.nobattery");
				SetLevelIcon(-1, charging: false);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTest.PercentFallback", ex);
		}
	}

	private void SetLevelIcon(int pct, bool charging)
	{
		if (icoLevel != null)
		{
			if (pct < 0)
			{
				icoLevel.Visibility = Visibility.Collapsed;
				return;
			}
			icoLevel.Percentage = pct;
			icoLevel.IsCharging = charging;
			icoLevel.Visibility = Visibility.Visible;
		}
	}

	private void ApplyLive(BatterySnapshot s)
	{
		bool flag = s.OnAc || s.Charging;
		double num = (s.RateKnown ? ((double)s.RateMW / 1000.0) : double.NaN);
		if (double.IsNaN(num))
		{
			_xWatts = "N/A";
		}
		else
		{
			_xWatts = (flag ? "+" : "") + MeasuredText.UiNum(num, "0.0") + " W";
		}
		if (!_running)
		{
			if (s.Percent >= 0)
			{
				txtPercent.Text = s.Percent + "%";
				SetLevelIcon(s.Percent, flag);
			}
			else
			{
				ShowPercentFallback();
			}
		}
		if (s.DesignedMWh > 0 && s.FullChargedMWh > 0)
		{
			double v = Math.Max(0.0, 100.0 - 100.0 * (double)s.FullChargedMWh / (double)s.DesignedMWh);
			txtWear.Text = LanguageManager.T("bt.card.wear", MeasuredText.UiNum(v, "0.#"));
		}
		else
		{
			txtWear.Text = LanguageManager.T("bt.card.wear.na");
		}
		bool flag2 = s.DesignedMWh > 0 && (double)s.FullChargedMWh > (double)s.DesignedMWh * 1.1;
		txtFakeWarn.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
		if (flag2)
		{
			txtFakeWarn.Text = LanguageManager.T("bt.card.fake");
		}
		RefreshBadge();
	}

	private void UpdateCpuCard()
	{
		if (TxtCpuLoad == null || TxtCpuClock == null || pnlGpu == null)
		{
			return;
		}
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		try
		{
			if (!IsVisible)
			{
				SystemMetricService.SetActive(active: false);
				SetSensorFast(on: false);
				return;
			}
			SystemMetricService.SetActive(active: true);
			SensorService sensors = App.Sensors;
			if (sensors != null && sensors.EngineReady)
			{
				SetSensorFast(on: true);
			}
			SystemMetricsSnapshot snapshot = SystemMetricService.GetSnapshot();
			if (snapshot.CpuReady)
			{
				TxtCpuLoad.Text = snapshot.CpuLoadPercent.ToString("0", invariantCulture) + "%";
				TxtCpuClock.Text = LanguageManager.T("ClockSpeed") + ": " + ((snapshot.CpuClockGhz > 0.0) ? MeasuredText.UiNum(snapshot.CpuClockGhz, "0.00") : "--") + " GHz";
			}
			else
			{
				TxtCpuLoad.Text = "--%";
				TxtCpuClock.Text = LanguageManager.T("ClockSpeed") + ": -- GHz";
			}
			RenderGpu(snapshot);
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTest.CpuCard", ex);
		}
	}

	private void RenderGpu(SystemMetricsSnapshot m)
	{
		GpuLoadInfo[] array = (m.Gpus ?? new GpuLoadInfo[0]).OrderBy((GpuLoadInfo x) => (!x.Integrated) ? 1 : 0).ToArray();
		if (((array.Length <= 1) ? "single" : ("multi" + array.Length)) != _gpuLayoutKey)
		{
			BuildGpuPanel(array.Length);
		}
		_gpuLabelTb.Text = LanguageManager.T("bt.gpu.label");
		if (array.Length <= 1)
		{
			GpuLoadInfo gpuLoadInfo = ((array.Length == 1) ? array[0] : null);
			bool flag = m.GpuReady && gpuLoadInfo != null;
			TextBlock gpuValueTb = _gpuValueTb;
			string text;
			if (gpuLoadInfo != null)
			{
				text = (flag ? (gpuLoadInfo.LoadPercent.ToString("0", CultureInfo.InvariantCulture) + "%") : "--%");
			}
			else
			{
				text = (m.GpuReady ? LanguageManager.T("bt.gpu.na") : "--%");
			}
			gpuValueTb.Text = text;
			_gpuNameTb.Text = gpuLoadInfo?.Name ?? "";
			_gpuNameTb.ToolTip = gpuLoadInfo?.Name;
			return;
		}
		for (int num = 0; num < array.Length && num < _gpuLines.Count; num++)
		{
			GpuLoadInfo gpuLoadInfo2 = array[num];
			string text2;
			if (gpuLoadInfo2.Integrated)
			{
				text2 = LanguageManager.T("bt.gpu.igpu");
			}
			else
			{
				text2 = ((gpuLoadInfo2.Discrete && array.Count((GpuLoadInfo y) => y.Discrete) == 1) ? LanguageManager.T("bt.gpu.dgpu") : ("GPU " + (num + 1)));
			}
			string text3 = ((!m.GpuReady) ? "--%" : (gpuLoadInfo2.LoadPercent.ToString("0", CultureInfo.InvariantCulture) + "%"));
			if (m.GpuReady && gpuLoadInfo2.Discrete && gpuLoadInfo2.LoadPercent < 0.5)
			{
				text3 = "0% (" + LanguageManager.T("bt.gpu.idle") + ")";
			}
			_gpuLines[num].Text = text2 + ": " + text3;
			_gpuLines[num].ToolTip = gpuLoadInfo2.Name;
		}
	}

	private void BuildGpuPanel(int count)
	{
		pnlGpu.Children.Clear();
		_gpuLines.Clear();
		_gpuLayoutKey = ((count <= 1) ? "single" : ("multi" + count));
		_gpuLabelTb = new TextBlock
		{
			Style = (Style)FindResource("CardCaption"),
			Margin = new Thickness(0.0)
		};
		pnlGpu.Children.Add(_gpuLabelTb);
		if (count <= 1)
		{
			_gpuValueTb = new TextBlock
			{
				Style = (Style)FindResource("StatValue")
			};
			_gpuNameTb = new TextBlock
			{
				Style = (Style)FindResource("CardCaption"),
				TextWrapping = TextWrapping.Wrap,
				TextTrimming = TextTrimming.CharacterEllipsis,
				MaxHeight = 34.0
			};
			pnlGpu.Children.Add(_gpuValueTb);
			pnlGpu.Children.Add(_gpuNameTb);
			return;
		}
		for (int i = 0; i < count; i++)
		{
			TextBlock textBlock = new TextBlock
			{
				FontSize = 15.0,
				FontWeight = FontWeights.SemiBold,
				Margin = new Thickness(0.0, (i == 0) ? 2 : 3, 0.0, 0.0),
				TextTrimming = TextTrimming.CharacterEllipsis
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "BtText");
			_gpuLines.Add(textBlock);
			pnlGpu.Children.Add(textBlock);
		}
	}

	private void BtnBatSaver_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			BatterySaverWindow.Open(Window.GetWindow(this));
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTest.OpenSaver", ex);
		}
	}

	private void BtnRecoverLog_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			string dir = BatteryStorage.Dir;
			Directory.CreateDirectory(dir);
			FileInfo fileInfo = (from x in new DirectoryInfo(dir).GetFiles("*.csv")
				orderby x.LastWriteTimeUtc descending
				select x).FirstOrDefault();
			if (fileInfo != null)
			{
				ShellLaunch.SelectInExplorer(fileInfo.FullName);
			}
			else
			{
				ShellLaunch.OpenFolder(dir);
			}
		}
		catch (Exception ex)
		{
			Diag.Log("BatteryTest", "Warn", "Mở thư mục log lỗi: " + Diag.Reason(ex), ex);
		}
	}

	private void Brightness_Changed(object sender, RoutedEventArgs e)
	{
		if (_xBrightnessBusy)
		{
			return;
		}
		bool on = chkLockBrightness.IsChecked == true;
		_xBrightnessBusy = true;
		Task.Run(() =>
		{
			try
			{
				if (on)
				{
					_xBrightnessBackup = ReadBrightness();
					SetBrightness(50);
				}
				else if (_xBrightnessBackup >= 0)
				{
					SetBrightness(_xBrightnessBackup);
					_xBrightnessBackup = -1;
				}
			}
			catch (Exception ex)
			{
				Diag.Log("BatteryTest", "Warn", "Đổi độ sáng lỗi (màn hình không hỗ trợ WMI?): " + Diag.Reason(ex), ex);
			}
			finally
			{
				_xBrightnessBusy = false;
			}
		});
	}

	private static int ReadBrightness()
	{
		using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("root\\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
		{
			using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
			using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection.GetEnumerator();
			if (managementObjectEnumerator.MoveNext())
			{
				ManagementObject managementObject = (ManagementObject)managementObjectEnumerator.Current;
				using (managementObject)
				{
					return Convert.ToInt32(managementObject["CurrentBrightness"], CultureInfo.InvariantCulture);
				}
			}
		}
		return -1;
	}

	private static void SetBrightness(int percent)
	{
		using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("root\\wmi", "SELECT * FROM WmiMonitorBrightnessMethods");
		using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
		foreach (ManagementObject item in managementObjectCollection)
		{
			using (item)
			{
				item.InvokeMethod("WmiSetBrightness", new object[2]
				{
					1u,
					(byte)percent
				});
			}
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

	[DllImport("kernel32.dll")]
	private static extern uint SetThreadExecutionState(uint esFlags);

	public BatteryTestView()
	{
		InitializeComponent();
		ApplyTheme();
		ThemeManager.Changed += OnThemeChanged;
		LanguageManager.LanguageChanged += OnLanguageChanged;
		DataObject.AddPastingHandler(txtStop, TxtStop_Pasting);
		rdoPassive.Checked += ProfileCard_Checked;
		rdoOffice.Checked += ProfileCard_Checked;
		rdoMedia.Checked += ProfileCard_Checked;
		rdoGraphics.Checked += ProfileCard_Checked;
		rdoGaming.Checked += ProfileCard_Checked;
		_engine.Tick += OnEngineTick;
		_engine.StepCompleted += OnEngineStep;
		_engine.Alert += OnEngineAlert;
		_engine.OnAutoStopped += OnEngineAutoStopped;
		_engine.Stopped += OnEngineStopped;
		LoadConfig();
		_loading = false;
		InitHistoryPanel();
		ApplyLanguage();
		Loaded += BatteryTestView_Loaded;
	}

	private static SolidColorBrush T(string light, string dark)
	{
		return B(IsDark ? dark : light);
	}

	private void ApplyTheme()
	{
		int isDark = (IsDark ? 1 : 0);
		foreach (KeyValuePair<string, string[]> item in BtPalette)
		{
			SolidColorBrush solidColorBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(item.Value[isDark]));
			solidColorBrush.Freeze();
			Resources[item.Key] = solidColorBrush;
		}
		string currentId = ThemeManager.CurrentId;
		if (!(currentId != "light") || !(currentId != "dark") || Application.Current == null)
		{
			return;
		}
		foreach (KeyValuePair<string, string> item2 in BtFromTheme)
		{
			if (Application.Current.TryFindResource(item2.Value) is SolidColorBrush value)
			{
				Resources[item2.Key] = value;
			}
		}
	}

	private SolidColorBrush Res(string key)
	{
		return (Resources[key] as SolidColorBrush) ?? Brushes.Gray;
	}

	private void OnThemeChanged()
	{
		if (!Dispatcher.CheckAccess())
		{
			Dispatcher.BeginInvoke(new Action(OnThemeChanged));
			return;
		}
		ApplyTheme();
		UpdateStopWarning();
		HighlightPills();
		DrawChart();
	}

	private static string Tr(string key)
	{
		return LanguageManager.T(key);
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private void OnLanguageChanged()
	{
		if (!Dispatcher.CheckAccess())
		{
			Dispatcher.BeginInvoke(new Action(OnLanguageChanged));
		}
		else
		{
			ApplyLanguage();
		}
	}

	private void ApplyLanguage()
	{
		btnStart.Content = Tr("bt.start");
		btnStop.Content = Tr("bt.stop");
		btnSettings.Content = Tr("bt.settings");
		lblSettingsTitle.Text = Tr("bt.settings.title");
		lblStopLevel.Text = Tr("bt.stoplevel");
		foreach (object child in pnlPills.Children)
		{
			if (child is Button button)
			{
				switch (button.Tag as string)
				{
				case "20":
					button.Content = Tr("bt.pill20");
					break;
				case "0":
					button.Content = Tr("bt.pill0");
					break;
				}
			}
		}
		lblAction.Text = Tr("bt.action");
		txtActNone.Text = Tr("bt.action.none");
		txtActShutdown.Text = Tr("bt.action.shutdown");
		lblHw.Text = (LanguageManager.IsEnglish ? "Safety options:" : "Tùy chọn an toàn:");
		chkKeepAwake.Content = Tr("bt.keepawake");
		btnSettingsDone.Content = Tr("bt.done");
		lblCardLevel.Text = Tr("bt.card.level");
		SyncBatteryHero();
		lblCardState.Text = Tr("bt.card.state");
		lblCardElapsed.Text = Tr("bt.card.elapsed");
		string text = txtState.Text;
		string[] stateKeys = StateKeys;
		foreach (string key in stateKeys)
		{
			if (text == LanguageManager.Get(key, "vi") || text == LanguageManager.Get(key, "en"))
			{
				txtState.Text = Tr(key);
				break;
			}
		}
		UpdateStopWarning();
		HighlightPills();
		UpdateActionHelper();
		UpdateConfigSummary();
		if (_running)
		{
			try
			{
				UpdateRateCard(_lastAc);
			}
			catch (Exception ex)
			{
				Diag.Log("BatteryTest", "Warn", "Cập nhật thẻ dự kiến lỗi: " + Diag.Reason(ex), ex);
			}
		}
		DrawChart();
		ApplyHistoryLanguage();
	}

	private void LoadConfig()
	{
		DeleteLegacyConfigNextToExe();
		int stopLevel = (int)Math.Max(0L, Math.Min(99L, Prefs.Get("battest.stop_at_percent", 20L)));
		txtStop.Text = stopLevel.ToString(CultureInfo.InvariantCulture);
		SelectActionByKey(Prefs.Get("battest.post_action", "None"));
		chkKeepAwake.IsChecked = Prefs.Get("battest.keep_awake", fallback: true);
		_stopLevel = stopLevel;
		SelectProfileCard(BatteryTestProfile.PassiveDefault);
	}

	private void SelectProfileCard(BatteryTestProfile p)
	{
		_xProfile = p;
		switch (p)
		{
		case BatteryTestProfile.PassiveDefault:
			rdoPassive.IsChecked = true;
			break;
		case BatteryTestProfile.MediaVideo:
			rdoMedia.IsChecked = true;
			break;
		case BatteryTestProfile.GraphicsCreative:
			rdoGraphics.IsChecked = true;
			break;
		case BatteryTestProfile.GamingMaxLoad:
			rdoGaming.IsChecked = true;
			break;
		case BatteryTestProfile.OfficeWeb:
			rdoOffice.IsChecked = true;
			break;
		default:
			rdoPassive.IsChecked = true;
			break;
		}
	}

	private void ProfileCard_Checked(object sender, RoutedEventArgs e)
	{
		if (!_loading)
		{
			SaveConfig();
			UpdateConfigSummary();
			if (_running)
			{
				_engine.SwitchProfileLive(_xProfile);
			}
			RefreshBadge();
		}
	}

	private static void DeleteLegacyConfigNextToExe()
	{
		try
		{
			string text = Process.GetCurrentProcess().MainModule?.FileName;
			string text2 = (string.IsNullOrEmpty(text) ? null : System.IO.Path.GetDirectoryName(text));
			if (!string.IsNullOrEmpty(text2))
			{
				string path = System.IO.Path.Combine(text2, "battery_test_config.json");
				if (File.Exists(path))
				{
					File.Delete(path);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTestView.Catch", ex);
		}
	}

	private void SaveConfig()
	{
		if (_loading)
		{
			return;
		}
		try
		{
			int num = ParseStopLevel();
			Prefs.Set("battest.stop_at_percent", (long)((num >= 0) ? num : _stopLevel));
			Prefs.Set("battest.profile", _xProfile.ToString());
			Prefs.Set("battest.post_action", (GetActionKey() == "Shutdown") ? "Shutdown" : "None");
			Prefs.Set("battest.keep_awake", chkKeepAwake.IsChecked == true);
		}
		catch (Exception ex)
		{
			Diag.Log("BatteryTest", "Warn", "Ghi cấu hình lỗi: " + Diag.Reason(ex), ex);
		}
	}

	private int ParseStopLevel()
	{
		if (int.TryParse((txtStop.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return Math.Max(0, Math.Min(99, result));
		}
		return -1;
	}

	private void TxtStop_PreviewTextInput(object sender, TextCompositionEventArgs e)
	{
		e.Handled = string.IsNullOrEmpty(e.Text) || !e.Text.All(char.IsDigit);
	}

	private void TxtStop_PreviewKeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Space)
		{
			e.Handled = true;
		}
	}

	private void TxtStop_Pasting(object sender, DataObjectPastingEventArgs e)
	{
		if (e.DataObject.GetDataPresent(typeof(string)))
		{
			string text = (string)e.DataObject.GetData(typeof(string));
			if (string.IsNullOrEmpty(text) || !text.All(char.IsDigit) || text.Length > 2)
			{
				e.CancelCommand();
			}
		}
		else
		{
			e.CancelCommand();
		}
	}

	private void TxtStop_GotFocus(object sender, KeyboardFocusChangedEventArgs e)
	{
		bdStop.SetResourceReference(Border.BorderBrushProperty, "BtAccent");
		bdStop.BorderThickness = new Thickness(2.0);
		Dispatcher.BeginInvoke((Action)(() =>
		{
			txtStop.SelectAll();
		}), DispatcherPriority.Input);
	}

	private void TxtStop_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
	{
		bdStop.SetResourceReference(Border.BorderBrushProperty, "BtInputBorder");
		bdStop.BorderThickness = new Thickness(1.0);
	}

	private void TxtStop_TextChanged(object sender, TextChangedEventArgs e)
	{
		if (!_loading)
		{
			UpdateStopWarning();
			HighlightPills();
			SaveConfig();
			RefreshBadge();
			if (_running)
			{
				ScheduleStopLive(700);
			}
			else
			{
				DrawChart();
			}
		}
	}

	private void ScheduleStopLive(int delayMs)
	{
		if (delayMs <= 0)
		{
			ApplyStopLive();
			return;
		}
		if (_stopLiveTimer == null)
		{
			_stopLiveTimer = new DispatcherTimer();
			_stopLiveTimer.Tick += (object? s, EventArgs a) =>
			{
				_stopLiveTimer.Stop();
				ApplyStopLive();
			};
		}
		_stopLiveTimer.Stop();
		_stopLiveTimer.Interval = TimeSpan.FromMilliseconds(delayMs);
		_stopLiveTimer.Start();
	}

	private void ApplyStopLive()
	{
		if (_running)
		{
			int num = ParseStopLevel();
			if (num >= 0 && (_lastPct < 0 || _lastAc || num < _lastPct))
			{
				_stopLevel = num;
				_engine.UpdateTargetPercentLive(num);
				SaveConfig();
				UpdateConfigSummary();
				RefreshBadge();
				DrawChart();
			}
		}
	}

	private void Pill_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: string tag })
		{
			txtStop.Text = tag;
			txtStop.CaretIndex = txtStop.Text.Length;
			UpdateStopWarning();
			HighlightPills();
			SaveConfig();
			RefreshBadge();
			if (_running)
			{
				ScheduleStopLive(0);
			}
			else
			{
				DrawChart();
			}
		}
	}

	private void HighlightPills()
	{
		if (pnlPills == null)
		{
			return;
		}
		int num = ParseStopLevel();
		foreach (object child in pnlPills.Children)
		{
			if (child is Button button)
			{
				bool flag = button.Tag is string s && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) && result == num;
				button.SetResourceReference(Control.BackgroundProperty, flag ? "BtPillActiveBg" : "BtPillBg");
				button.SetResourceReference(Control.BorderBrushProperty, flag ? "BtPillActiveBorder" : "BtPillBorder");
				button.SetResourceReference(Control.ForegroundProperty, flag ? "BtPillActiveText" : "BtPillText");
			}
		}
	}

	private void UpdateStopWarning()
	{
		UpdateConfigSummary();
		if (!_running)
		{
			try
			{
				UpdateRateCard(_lastAc);
			}
			catch (Exception ex)
			{
				Diag.Log("BatteryTest", "Warn", "Cập nhật thẻ dự kiến lỗi: " + Diag.Reason(ex), ex);
			}
		}
		if (txtStopWarn != null && bdStopWarn != null)
		{
			int num = ParseStopLevel();
			bool isDark = IsDark;
			string text;
			string text2;
			string hex;
			string hex2;
			string hex3;
			if (num < 0)
			{
				text = "ℹ\ufe0f";
				text2 = Tr("bt.warn.invalid");
				hex = (isDark ? "#1E293B" : "#F1F5F9");
				hex2 = (isDark ? "#334155" : "#E2E8F0");
				hex3 = (isDark ? "#CBD5E1" : "#475569");
			}
			else if (num >= 20)
			{
				text = "✅";
				text2 = Tr("bt.warn.safe");
				hex = (isDark ? "#0F2A25" : "#F0FDF4");
				hex2 = (isDark ? "#14532D" : "#BBF7D0");
				hex3 = (isDark ? "#86EFAC" : "#166534");
			}
			else if (num >= 10)
			{
				text = "⚠\ufe0f";
				text2 = Tr("bt.warn.deep");
				hex = (isDark ? "#32260B" : "#FEF3C7");
				hex2 = (isDark ? "#78350F" : "#FDE68A");
				hex3 = (isDark ? "#FCD34D" : "#92400E");
			}
			else if (num >= 1)
			{
				text = "\ud83d\udea8";
				text2 = Tr("bt.warn.danger");
				hex = (isDark ? "#33151A" : "#FEE2E2");
				hex2 = (isDark ? "#7F1D1D" : "#FECACA");
				hex3 = (isDark ? "#FCA5A5" : "#991B1B");
			}
			else
			{
				text = "⛔";
				text2 = Tr("bt.warn.zero");
				hex = (isDark ? "#33151A" : "#FEE2E2");
				hex2 = (isDark ? "#7F1D1D" : "#FECACA");
				hex3 = (isDark ? "#FCA5A5" : "#991B1B");
			}
			bdStopWarn.Background = B(hex);
			bdStopWarn.BorderBrush = B(hex2);
			txtStopWarnIcon.Text = text;
			txtStopWarn.Text = text2;
			txtStopWarn.Foreground = B(hex3);
		}
	}

	private string GetActionKey()
	{
		if (cboAction != null && cboAction.SelectedItem is ComboBoxItem { Tag: string tag } && !string.IsNullOrEmpty(tag))
		{
			return tag;
		}
		return "None";
	}

	private void SelectActionByKey(string key)
	{
		foreach (object item in (IEnumerable)cboAction.Items)
		{
			if (item is ComboBoxItem comboBoxItem && string.Equals(comboBoxItem.Tag as string, key, StringComparison.OrdinalIgnoreCase))
			{
				cboAction.SelectedItem = comboBoxItem;
				return;
			}
		}
		cboAction.SelectedIndex = 0;
	}

	private void CboAction_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (cboAction != null && txtActionHelper != null)
		{
			UpdateActionHelper();
			UpdateConfigSummary();
			SaveConfig();
		}
	}

	private void UpdateActionHelper()
	{
		if (txtActionHelper != null)
		{
			if (GetActionKey() == "Shutdown")
			{
				txtActionHelper.Text = Tr("bt.action.help.shutdown");
			}
			else
			{
				txtActionHelper.Text = Tr("bt.action.help.none");
			}
		}
	}

	private void KeepAwake_Changed(object sender, RoutedEventArgs e)
	{
		if (!_loading)
		{
			SaveConfig();
			if (_running)
			{
				_engine.KeepAwake = chkKeepAwake.IsChecked == true;
			}
		}
	}

	private void ReleaseKeepAwake()
	{
		SetThreadExecutionState(2147483648u);
	}

	private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
	{
		try
		{
			if (!ShellLaunch.Open(e.Uri.AbsoluteUri))
			{
				Diag.Log("BatteryTest", "Warn", "Mở liên kết lỗi: " + e.Uri.AbsoluteUri);
			}
		}
		catch (Exception ex)
		{
			Diag.Log("BatteryTest", "Warn", "Mở liên kết lỗi: " + Diag.Reason(ex), ex);
		}
		e.Handled = true;
	}

	private bool ReadPower(out int pct, out bool ac, out bool noBattery)
	{
		pct = -1;
		ac = false;
		noBattery = false;
		if (!GetSystemPowerStatus(out var status))
		{
			return false;
		}
		ac = status.ACLineStatus == 1;
		noBattery = (status.BatteryFlag & 0x80) != 0;
		if (status.BatteryLifePercent <= 100)
		{
			pct = status.BatteryLifePercent;
		}
		return pct >= 0;
	}

	public void Shutdown()
	{
		try
		{
			ThemeManager.Changed -= OnThemeChanged;
			SaveConfig();
			StopAlarm();
			LanguageManager.LanguageChanged -= OnLanguageChanged;
			_engine.Tick -= OnEngineTick;
			_engine.StepCompleted -= OnEngineStep;
			_engine.Alert -= OnEngineAlert;
			_engine.OnAutoStopped -= OnEngineAutoStopped;
			_engine.Stopped -= OnEngineStopped;
			_engine.Dispose();
			ReleaseKeepAwake();
			_running = false;
		}
		catch (Exception ex)
		{
			Diag.Log("BatteryTest", "Warn", "Dọn tài nguyên khi thoát lỗi: " + Diag.Reason(ex), ex);
		}
	}

	private static string TrOr(string key, string fallback)
	{
		string text = LanguageManager.T(key);
		if (!(text == key))
		{
			return text;
		}
		return fallback;
	}

	private async void BtnStart_Click(object sender, RoutedEventArgs e)
	{
		if (_running || _starting || !ShopLicenseUi.EnsureAllowed(Window.GetWindow(this), "battery.test"))
		{
			return;
		}
		int stop = ParseStopLevel();
		if (stop < 0)
		{
			ShowModernDialog("⚠\ufe0f", "#FEF3C7", "#D97706", "MỐC DỪNG KHÔNG HỢP LỆ", "Hãy nhập số % từ 0 đến 99 (ví dụ 15).", "Đã hiểu");
			return;
		}
		if (!ReadPower(out var pct, out var ac, out var noBattery) | noBattery)
		{
			ShowModernDialog("\ud83d\udd0b", "#FEE2E2", "#DC2626", "KHÔNG ĐỌC ĐƯỢC PIN", "Không phát hiện pin hoặc không đọc được thông tin pin.", "Đóng");
			return;
		}
		if (ac && pct >= 100)
		{
			StartAlarm(5);
			try
			{
				ShowModernDialog("\ud83d\udfe2", "#DCFCE7", "#16A34A", "PIN ĐÃ SẠC ĐẦY 100%", "Pin hiện đã đạt 100%, không thể test nạp thêm.\nVui lòng rút adapter sạc nếu bạn muốn thực hiện bài test xả pin có kiểm soát.", "Đóng", null, 0, null, plainBody: true);
				return;
			}
			finally
			{
				StopAlarm();
			}
		}
		if (ac)
		{
			ShowModernDialog("\ud83d\udd0c", "#FEF3C7", "#D97706", TrOr("bt.unplug.title", "HÃY RÚT SẠC TRƯỚC KHI TEST"), TrOr("bt.unplug.body", "Bài test xả pin phải chạy bằng pin.\nVui lòng rút adapter sạc rồi bấm Bắt đầu Test lại.") + "\n• " + TrOr("bt.unplug.level", "Mức pin hiện tại") + ": " + pct + "%", "Đã hiểu");
			return;
		}
		if (pct <= stop)
		{
			ShowModernDialog("\ud83c\udfaf", "#DBEAFE", "#2563EB", "PIN ĐÃ Ở DƯỚI MỐC DỪNG", "Không thể bắt đầu bài test.\n• Mức pin hiện tại: " + pct + "%\n• Mốc dừng đã chọn: " + stop + "%", "Đóng");
			return;
		}
		_starting = true;
		btnStart.IsEnabled = false;
		try
		{
			_stopLevel = stop;
			SaveConfig();
			if (await StartEngineAsync(stop))
			{
				_samples.Clear();
				_sessionId = _engine.SessionId ?? Guid.NewGuid().ToString("N");
				_sessionStartUtc = DateTime.UtcNow;
				_resumeUtc = _sessionStartUtc;
				_baseElapsed = 0.0;
				_startPct = pct;
				_lastSampleT = -5;
				_lastPersistPct = -1;
				_sawCharge = false;
				_sawDischarge = false;
				_alertText = null;
				try
				{
					File.WriteAllText(SessionPath, "BT1;" + _sessionStartUtc.Ticks.ToString(CultureInfo.InvariantCulture) + ";" + stop + Environment.NewLine, Encoding.UTF8);
				}
				catch (Exception ex)
				{
					Diag.Log("BatteryTest", "Warn", "Tạo file khôi phục lỗi: " + Diag.Reason(ex), ex);
				}
				BeginRunning();
				AddSample(0, pct);
			}
		}
		finally
		{
			_starting = false;
			if (!_running)
			{
				btnStart.IsEnabled = true;
			}
		}
	}

	private async Task<bool> StartEngineAsync(int stop)
	{
		BatteryTestOptions opt = new BatteryTestOptions
		{
			Profile = _xProfile,
			StopAtPercent = stop,
			CpuLoadEnabled = false,
			KeepAwake = (chkKeepAwake.IsChecked == true),
			PlayChimeOnComplete = false
		};
		_engine.PostAction = PostTestAction.None;
		string text;
		try
		{
			text = await _engine.StartAsync(opt);
		}
		catch (Exception ex)
		{
			text = Diag.Reason(ex);
		}
		if (!string.IsNullOrEmpty(text))
		{
			Diag.Log("BatteryTest", "Warn", "Không khởi động được engine: " + text);
			ShowModernDialog("⚠\ufe0f", "#FEF3C7", "#D97706", "KHÔNG THỂ BẮT ĐẦU TEST", text, "Đóng");
			return false;
		}
		return true;
	}

	private void BeginRunning()
	{
		_running = true;
		AppTelemetryService.TrackEvent("battery_test");
		btnStart.IsEnabled = false;
		btnStop.IsEnabled = true;
		txtStop.IsEnabled = true;
		pnlPills.IsEnabled = true;
		cboAction.IsEnabled = true;
		txtState.Text = Tr("bt.state.running");
		ResetRateTracking();
		DrawChart();
	}

	private void EndRunningUi()
	{
		_running = false;
		ReleaseKeepAwake();
		btnStart.IsEnabled = true;
		btnStop.IsEnabled = false;
		txtStop.IsEnabled = true;
		pnlPills.IsEnabled = true;
		cboAction.IsEnabled = true;
		SyncBatteryHero();
	}

	private async void BtnStop_Click(object sender, RoutedEventArgs e)
	{
		if (_running)
		{
			btnStop.IsEnabled = false;
			try
			{
				await _engine.StopAsync();
			}
			catch (Exception ex)
			{
				Diag.Log("BatteryTest", "Warn", "Dừng engine lỗi: " + Diag.Reason(ex), ex);
			}
			if (_running)
			{
				FinishSession("Dừng thủ công", BatterySessionStatus.Stopped);
				txtState.Text = Tr("bt.state.stopped");
				SyncBatteryHero();
			}
		}
	}

	private void OnEngineTick(BatteryTickInfo t)
	{
		if (!Dispatcher.CheckAccess())
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				OnEngineTick(t);
			}));
		}
		else
		{
			if (!_running || t == null || t.Percent < 0)
			{
				return;
			}
			int percent = t.Percent;
			bool flag = t.OnAc || t.Charging || t.IsCharging;
			_lastPct = percent;
			_lastAc = flag;
			if (flag)
			{
				_sawCharge = true;
			}
			else
			{
				_sawDischarge = true;
			}
			double num = _baseElapsed + (DateTime.UtcNow - _resumeUtc).TotalSeconds;
			int num2 = (int)num;
			txtPercent.Text = percent + "%";
			SetLevelIcon(percent, flag);
			txtElapsed.Text = FormatTime(TimeSpan.FromSeconds(num));
			TextBlock textBlock = txtState;
			string text;
			if (IsMixedMode())
			{
				text = (flag ? LanguageManager.T("bt.state.mixed.charging", Tr("bt.mixed")) : LanguageManager.T("bt.state.mixed.discharging", Tr("bt.mixed")));
			}
			else
			{
				text = (flag ? Tr("bt.state.charging") : Tr("bt.state.discharging"));
			}
			textBlock.Text = text;
			if (_alertText != null && (DateTime.UtcNow - _alertUtc).TotalSeconds < 60.0)
			{
				txtState.Text += "  ⚠";
				txtState.ToolTip = _alertText;
			}
			else
			{
				txtState.ClearValue(FrameworkElement.ToolTipProperty);
			}
			UpdateRateTracking(percent, flag);
			UpdateRateCard(flag);
			SyncBatteryHero();
			if (!flag && t.FinishTime != DateTime.MinValue)
			{
				double totalMinutes = (t.FinishTime - DateTime.Now).TotalMinutes;
				if (totalMinutes > 0.0)
				{
					txtRate.Text = FormatEta(totalMinutes);
				}
			}
			if (num2 - _lastSampleT >= 5)
			{
				AddSample(num2, percent);
			}
		}
	}

	private void OnEngineStep(BatteryStepInfo step)
	{
		if (!Dispatcher.CheckAccess())
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				OnEngineStep(step);
			}));
		}
		else if (_running && step != null)
		{
			int num = (int)(_baseElapsed + (DateTime.UtcNow - _resumeUtc).TotalSeconds);
			if (num > _lastSampleT)
			{
				AddSample(num, step.ToPercent);
			}
		}
	}

	private void OnEngineAlert(BatteryAlertInfo a)
	{
		if (!Dispatcher.CheckAccess())
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				OnEngineAlert(a);
			}));
		}
		else if (a != null)
		{
			_alertText = a.Message;
			_alertUtc = DateTime.UtcNow;
			Diag.Log("BatteryTest", "Warn", "Cảnh báo engine: " + a.Kind.ToString() + " - " + a.Message);
		}
	}

	private void OnEngineAutoStopped(string message, PostTestAction action)
	{
		if (!Dispatcher.CheckAccess())
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				OnEngineAutoStopped(message, action);
			}));
		}
		else if (_running)
		{
			int t = (int)(_baseElapsed + (DateTime.UtcNow - _resumeUtc).TotalSeconds);
			bool charged = _lastAc && _lastPct >= 100;
			if (_lastPct >= 0)
			{
				AddSample(t, _lastPct);
			}
			OnSessionComplete(charged);
		}
	}

	private void OnEngineStopped(BatteryStopReason reason, string detail)
	{
		if (reason != BatteryStopReason.Error)
		{
			return;
		}
		if (!Dispatcher.CheckAccess())
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				OnEngineStopped(reason, detail);
			}));
		}
		else if (_running)
		{
			FinishSession("Lỗi engine: " + detail, BatterySessionStatus.Interrupted);
			txtState.Text = Tr("bt.state.stopped");
			ShowModernDialog("⚠\ufe0f", "#FEE2E2", "#DC2626", "BÀI TEST BỊ DỪNG DO LỖI", detail ?? "", "Đóng");
		}
	}

	private void ResetRateTracking()
	{
		_rateLastUtc = DateTime.MinValue;
		_rateLastPct = -1;
		_secDischarge = 0.0;
		_secCharge = 0.0;
		_pctDischarge = 0;
		_pctCharge = 0;
		_rateWin.Clear();
	}

	private bool IsMixedMode()
	{
		if (_sawCharge)
		{
			return _sawDischarge;
		}
		return false;
	}

	private bool SessionIsMixed()
	{
		if (IsMixedMode())
		{
			return true;
		}
		bool flag = _sawCharge;
		bool flag2 = _sawDischarge;
		int num = _startPct;
		foreach (SamplePoint sample in _samples)
		{
			if (sample.P > num)
			{
				flag = true;
			}
			else if (sample.P < num)
			{
				flag2 = true;
			}
			num = sample.P;
		}
		return flag & flag2;
	}

	private void SyncBatteryHero()
	{
		try
		{
			if (HeroBattery != null)
			{
				HeroBattery.Title = Tr("hero.battery.title");
				HeroBattery.Subtitle = Tr("hero.battery.sub");
				HeroBattery.IsBusy = false;
				HeroBattery.ShowProgress = false;
				HeroBattery.Percent = MeasuredText.BatteryRingPercent(_lastPct);
				HeroBanner heroBattery = HeroBattery;
				HeroKind kind;
				if (_running)
				{
					kind = HeroKind.Busy;
				}
				else
				{
					kind = ((_lastPct >= 0 && _lastPct < 20) ? HeroKind.Error : ((_lastPct >= 0) ? HeroKind.Open : HeroKind.Idle));
				}
				heroBattery.Kind = kind;
				HeroBattery.LiveText = Tr(_running ? "hero.battery.live.running" : "hero.battery.live.idle");
				HeroBattery.StatusLine = ((txtState != null) ? txtState.Text : "");
			}
		}
		catch (Exception ex)
		{
			Diag.Log("BatteryTest", "Warn", "SyncBatteryHero lỗi: " + Diag.Reason(ex), ex);
		}
	}

	private void UpdateRateTracking(int pct, bool ac)
	{
		DateTime utcNow = DateTime.UtcNow;
		if (_rateLastPct >= 0 && _rateLastUtc != DateTime.MinValue)
		{
			double num = (utcNow - _rateLastUtc).TotalSeconds;
			if (num < 0.0)
			{
				num = 0.0;
			}
			if (num > 5.0)
			{
				num = 5.0;
				_rateWin.Clear();
			}
			if (ac)
			{
				_secCharge += num;
			}
			else
			{
				_secDischarge += num;
			}
			if (!ac && pct < _rateLastPct)
			{
				_pctDischarge += _rateLastPct - pct;
			}
			else if (ac && pct > _rateLastPct)
			{
				_pctCharge += pct - _rateLastPct;
			}
			if (_rateWinAc != ac)
			{
				_rateWin.Clear();
				_rateWinAc = ac;
			}
			if (pct != _rateLastPct)
			{
				if (ac ? (pct > _rateLastPct) : (pct < _rateLastPct))
				{
					_rateWin.Add(new RatePoint
					{
						Utc = utcNow,
						Pct = pct
					});
					while (_rateWin.Count > 5)
					{
						_rateWin.RemoveAt(0);
					}
				}
				else
				{
					_rateWin.Clear();
				}
			}
		}
		else
		{
			_rateWinAc = ac;
		}
		_rateLastPct = pct;
		_rateLastUtc = utcNow;
	}

	private static string FormatEta(double minutes)
	{
		int num = (int)Math.Round(minutes);
		if (minutes > 0.0 && num < 1)
		{
			num = 1;
		}
		if (num < 60)
		{
			return LanguageManager.T("bt.eta.min", num);
		}
		return LanguageManager.T("bt.eta.hm", num / 60, num % 60);
	}

	private void UpdateRateCard(bool ac)
	{
		if (txtRateTitle == null || txtRate == null || txtRateSub == null)
		{
			return;
		}
		int num = _stopLevel;
		if (!_running)
		{
			int num2 = ParseStopLevel();
			if (num2 >= 0)
			{
				num = num2;
			}
		}
		int num3 = _lastPct;
		if (num3 < 0 && ReadPower(out var pct, out var _, out var _))
		{
			num3 = pct;
		}
		txtRateTitle.Text = (ac ? Tr("bt.card.eta.charge") : LanguageManager.T("bt.card.eta.target", num));
		txtRateSub.Text = (ac ? Tr("bt.card.eta.sub.charge") : Tr("bt.card.eta.sub.discharge"));
		double num4 = (ac ? _secCharge : _secDischarge);
		int num5 = (ac ? _pctCharge : _pctDischarge);
		if (!_running || num5 < 1 || num4 <= 0.0 || num3 < 0)
		{
			txtRate.Text = Tr("bt.card.calc");
			return;
		}
		double num6 = num4 / 60.0 / (double)num5;
		if (_rateWinAc == ac && _rateWin.Count >= 3)
		{
			RatePoint ratePoint = _rateWin[0];
			RatePoint ratePoint2 = _rateWin[_rateWin.Count - 1];
			double totalSeconds = (ratePoint2.Utc - ratePoint.Utc).TotalSeconds;
			int num7 = Math.Abs(ratePoint2.Pct - ratePoint.Pct);
			if (totalSeconds > 0.0 && num7 >= 1)
			{
				num6 = totalSeconds / 60.0 / (double)num7;
			}
		}
		int num8 = (ac ? (100 - num3) : (num3 - num));
		if (num8 < 0)
		{
			num8 = 0;
		}
		txtRate.Text = FormatEta((double)num8 * num6);
	}

	private void AddSample(int t, int pct)
	{
		_lastSampleT = t;
		_samples.Add(new SamplePoint
		{
			T = t,
			P = pct
		});
		PersistSampleIfChanged(t, pct);
		DrawChart();
	}

	private void PersistSampleIfChanged(int t, int pct)
	{
		if (pct == _lastPersistPct)
		{
			return;
		}
		try
		{
			byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(t.ToString(CultureInfo.InvariantCulture) + ";" + pct.ToString(CultureInfo.InvariantCulture) + Environment.NewLine);
			using (FileStream fileStream = new FileStream(SessionPath, FileMode.Append, FileAccess.Write, FileShare.Read))
			{
				fileStream.Write(bytes, 0, bytes.Length);
			}
			_lastPersistPct = pct;
		}
		catch (Exception ex)
		{
			Diag.Log("BatteryTest", "Warn", "Ghi file khôi phục lỗi: " + Diag.Reason(ex), ex);
		}
	}

	private static string FormatTime(TimeSpan ts)
	{
		return ((int)ts.TotalHours).ToString("00") + ":" + ts.Minutes.ToString("00") + ":" + ts.Seconds.ToString("00");
	}

	private void OnSessionComplete(bool charged)
	{
		string actionKey = GetActionKey();
		SessionRecord sessionRecord = FinishSession(charged ? "Pin đầy 100%" : ("Chạm mốc " + _stopLevel + "%"));
		txtState.Text = Tr("bt.state.done");
		string text = FormatTime(TimeSpan.FromSeconds(sessionRecord.DurationSec));
		int endPct = sessionRecord.EndPct;
		string text2 = (sessionRecord.Mixed ? "\n• Chế độ: HỖN HỢP (có cả sạc và xả)" : "");
		string icon;
		string iconBgHex;
		string accentHex;
		string title;
		string body;
		if (charged)
		{
			icon = "⚡";
			iconBgHex = "#DCFCE7";
			accentHex = "#16A34A";
			title = "PIN ĐÃ SẠC ĐẦY 100%";
			body = "Pin đã được nạp đầy hoàn toàn.\n• Mức pin: 100%\n• Tổng thời gian sạc: " + text + text2;
		}
		else
		{
			icon = "\ud83c\udfaf";
			iconBgHex = "#DBEAFE";
			accentHex = "#2563EB";
			title = "ĐÃ ĐẠT MỐC XẢ PIN";
			body = "Bài test đã hoàn tất thành công.\n• Mức pin kết thúc: " + endPct + "%\n• Thời gian chạy: " + text + text2;
		}
		StartAlarm((actionKey == "Shutdown") ? 10 : 5);
		SetThreadExecutionState(2147483651u);
		try
		{
			if (actionKey != "Shutdown")
			{
				ShowModernDialog(icon, iconBgHex, accentHex, title, body, "Đóng");
				return;
			}
			DlgResult dlgResult = ShowModernDialog(icon, iconBgHex, accentHex, title, body, "Hủy đếm (Giữ máy bật)", null, 10, (int n) => "Hệ thống sẽ Tắt máy sau " + n + " giây để bảo vệ pin.");
			StopAlarm();
			if (dlgResult == DlgResult.Expired)
			{
				ReleaseKeepAwake();
				DoShutdown();
			}
		}
		finally
		{
			StopAlarm();
			ReleaseKeepAwake();
		}
	}

	private static byte[] BuildDingDongWav()
	{
		int num = 22050;
		using MemoryStream memoryStream = new MemoryStream();
		using BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		binaryWriter.Write(Encoding.ASCII.GetBytes("RIFF"));
		binaryWriter.Write(36 + num * 2);
		binaryWriter.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
		binaryWriter.Write(16);
		binaryWriter.Write((short)1);
		binaryWriter.Write((short)1);
		binaryWriter.Write(44100);
		binaryWriter.Write(88200);
		binaryWriter.Write((short)2);
		binaryWriter.Write((short)16);
		binaryWriter.Write(Encoding.ASCII.GetBytes("data"));
		binaryWriter.Write(num * 2);
		for (int i = 0; i < num; i++)
		{
			double num2 = (double)i / 44100.0;
			bool flag = num2 < 0.15;
			double num3 = (flag ? num2 : (num2 - 0.15));
			double num4 = (flag ? 587.33 : 880.0);
			double num5 = (flag ? 0.15 : 0.35);
			double num6 = (flag ? 0.03 : 0.12);
			double num7 = Math.Exp(-4.0 * num3) * Math.Min(1.0, num3 / 0.008);
			double num8 = num5 - num3;
			if (num8 < num6)
			{
				num7 *= Math.Max(0.0, num8 / num6);
			}
			short value = (short)(Math.Sin(Math.PI * 2.0 * num4 * num3) * 12000.0 * num7);
			binaryWriter.Write(value);
		}
		binaryWriter.Flush();
		return memoryStream.ToArray();
	}

	private static void PlayPleasantDingDong(CancellationToken token)
	{
		try
		{
			if (token.IsCancellationRequested)
			{
				return;
			}
			if (_dingDongWav == null)
			{
				_dingDongWav = BuildDingDongWav();
			}
			using MemoryStream stream = new MemoryStream(_dingDongWav);
			SoundPlayer player = new SoundPlayer(stream);
			try
			{
				using (token.Register(() =>
				{
					try
					{
						player.Stop();
					}
					catch (Exception ex2)
					{
						Diag.Log("BatteryTest", "Warn", "Dừng chuông lỗi: " + Diag.Reason(ex2), ex2);
					}
				}))
				{
					player.Load();
					if (!token.IsCancellationRequested)
					{
						player.PlaySync();
					}
				}
			}
			finally
			{
				if (player != null)
				{
					((IDisposable)player).Dispose();
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("BatteryTest", "Warn", "Phát chuông lỗi (có thể Windows PE không có thiết bị âm thanh): " + Diag.Reason(ex), ex);
		}
	}

	private void StartAlarm(int seconds)
	{
		StopAlarm();
		CancellationToken token = (_alarmCts = new CancellationTokenSource()).Token;
		Task.Run(async () =>
		{
			try
			{
				Stopwatch sw = Stopwatch.StartNew();
				while (!token.IsCancellationRequested && sw.ElapsedMilliseconds < (long)seconds * 1000L)
				{
					long elapsedMilliseconds = sw.ElapsedMilliseconds;
					PlayPleasantDingDong(token);
					int num = 1500 - (int)(sw.ElapsedMilliseconds - elapsedMilliseconds);
					if (num > 0)
					{
						await Task.Delay(num, token).ConfigureAwait(continueOnCapturedContext: false);
					}
				}
			}
			catch (OperationCanceledException ex)
			{
				Diag.Silent("BatteryTestView.Catch", ex);
			}
			catch (Exception ex2)
			{
				Diag.Log("BatteryTest", "Warn", "Vòng lặp chuông lỗi: " + Diag.Reason(ex2), ex2);
			}
		}, token);
	}

	private void StopAlarm()
	{
		CancellationTokenSource alarmCts = _alarmCts;
		_alarmCts = null;
		if (alarmCts == null)
		{
			return;
		}
		try
		{
			alarmCts.Cancel();
		}
		catch (Exception ex)
		{
			Diag.Log("BatteryTest", "Warn", "Hủy chuông lỗi: " + Diag.Reason(ex), ex);
		}
		try
		{
			alarmCts.Dispose();
		}
		catch (Exception ex2)
		{
			Diag.Log("BatteryTest", "Warn", "Dispose token chuông lỗi: " + Diag.Reason(ex2), ex2);
		}
	}

	private void DoShutdown()
	{
		try
		{
			Process.Start(new ProcessStartInfo("shutdown.exe", "/s /t 0 /f")
			{
				CreateNoWindow = true,
				UseShellExecute = false
			});
		}
		catch (Exception ex)
		{
			Diag.Log("BatteryTest", "Error", "Không chạy được shutdown.exe: " + Diag.Reason(ex), ex);
			ShowModernDialog("⚠\ufe0f", "#FEF3C7", "#D97706", "KHÔNG THỂ TẮT MÁY", L("Lỗi: ", "Error: ") + Diag.UserReason(ex), "Đóng");
		}
	}

	private static SolidColorBrush B(string hex)
	{
		return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
	}

	private static ControlTemplate GetModernButtonTemplate()
	{
		if (_modernButtonTemplate != null)
		{
			return _modernButtonTemplate;
		}
		_modernButtonTemplate = (ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'><Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='10' Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='bd' Storyboard.TargetProperty='Opacity' To='0.85' Duration='0:0:0.15'/></Storyboard></BeginStoryboard></Trigger.EnterActions><Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='bd' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:0.15'/></Storyboard></BeginStoryboard></Trigger.ExitActions></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='bd' Property='Opacity' Value='0.7'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
		return _modernButtonTemplate;
	}

	private Button MakeModernButton(string text, string bgHex, string fgHex)
	{
		return new Button
		{
			Content = text,
			Height = 42.0,
			MinWidth = 130.0,
			Padding = new Thickness(22.0, 0.0, 22.0, 0.0),
			Margin = new Thickness(6.0, 0.0, 6.0, 0.0),
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold,
			Background = B(bgHex),
			Foreground = B(fgHex),
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand,
			Template = GetModernButtonTemplate()
		};
	}

	private DlgResult ShowModernDialog(string icon, string iconBgHex, string accentHex, string title, string body, string primaryText, string secondaryText = null, int countdownSec = 0, Func<int, string> countdownText = null, bool plainBody = false)
	{
		DlgResult result = DlgResult.Primary;
		Window win = new Window
		{
			Title = title,
			WindowStyle = WindowStyle.None,
			AllowsTransparency = true,
			Background = Brushes.Transparent,
			ShowInTaskbar = false,
			ResizeMode = ResizeMode.NoResize,
			SizeToContent = SizeToContent.WidthAndHeight,
			Topmost = true,
			FontFamily = new FontFamily("Segoe UI, Tahoma, Arial")
		};
		DialogSizing.ClampMaxSize(win);
		Window window = Window.GetWindow(this) ?? Application.Current?.MainWindow;
		if (window != null && window.IsVisible && window != win)
		{
			win.Owner = window;
			win.WindowStartupLocation = WindowStartupLocation.CenterOwner;
		}
		else
		{
			win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
		}
		Border border = new Border
		{
			Width = 440.0,
			Margin = new Thickness(24.0),
			CornerRadius = new CornerRadius(8.0),
			Background = T("#FFFFFF", "#161F30"),
			BorderBrush = T("#E2E8F0", "#2D3748"),
			BorderThickness = new Thickness(1.0),
			Effect = new DropShadowEffect
			{
				BlurRadius = 25.0,
				ShadowDepth = 4.0,
				Opacity = 0.15,
				Color = Colors.Black
			}
		};
		border.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			if ((e.OriginalSource is FrameworkElement frameworkElement && frameworkElement.TemplatedParent is Button) || e.OriginalSource is Button)
			{
				return;
			}
			try
			{
				win.DragMove();
			}
			catch (Exception ex)
			{
				Diag.Log("BatteryTest", "Info", "DragMove bỏ qua: " + ex.Message, ex);
			}
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(28.0, 28.0, 28.0, 24.0)
		};
		Border border2 = new Border
		{
			Width = 48.0,
			Height = 48.0,
			CornerRadius = new CornerRadius(24.0),
			Background = B(iconBgHex),
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		border2.Child = new TextBlock
		{
			Text = icon,
			FontSize = 24.0,
			FontFamily = new FontFamily("Segoe UI Emoji"),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(border2);
		stackPanel.Children.Add(new TextBlock
		{
			Text = title,
			FontSize = 18.0,
			FontWeight = FontWeights.Bold,
			Foreground = T("#0F172A", "#F8FAFC"),
			HorizontalAlignment = HorizontalAlignment.Center,
			TextAlignment = TextAlignment.Center,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		});
		string[] array = (body ?? "").Replace("\r", "").Split('\n');
		if (plainBody)
		{
			string[] array2 = array;
			foreach (string text in array2)
			{
				if (!string.IsNullOrWhiteSpace(text))
				{
					stackPanel.Children.Add(new TextBlock
					{
						Text = text,
						FontSize = 14.0,
						Foreground = T("#475569", "#CBD5E1"),
						HorizontalAlignment = HorizontalAlignment.Center,
						TextAlignment = TextAlignment.Center,
						TextWrapping = TextWrapping.Wrap,
						Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
					});
				}
			}
			array = new string[0];
		}
		if (array.Length != 0 && array[0].Length > 0)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = array[0],
				FontSize = 14.0,
				Foreground = T("#475569", "#94A3B8"),
				HorizontalAlignment = HorizontalAlignment.Center,
				TextAlignment = TextAlignment.Center,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 0.0, 0.0, (array.Length > 1) ? 12 : 0)
			});
		}
		if (array.Length > 1)
		{
			StackPanel stackPanel2 = new StackPanel();
			for (int num2 = 1; num2 < array.Length; num2++)
			{
				if (!string.IsNullOrWhiteSpace(array[num2]))
				{
					stackPanel2.Children.Add(new TextBlock
					{
						Text = array[num2],
						FontSize = 16.0,
						FontWeight = FontWeights.SemiBold,
						Foreground = T("#0F172A", "#F8FAFC"),
						TextWrapping = TextWrapping.Wrap,
						Margin = new Thickness(0.0, 3.0, 0.0, 3.0)
					});
				}
			}
			stackPanel.Children.Add(new Border
			{
				Background = T("#F8FAFC", "#1E293B"),
				BorderBrush = T("#E2E8F0", "#2D3748"),
				BorderThickness = new Thickness(1.0),
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(16.0, 8.0, 16.0, 8.0),
				Child = stackPanel2
			});
		}
		TextBlock countdownBlock = null;
		int remaining = countdownSec;
		DispatcherTimer cd = null;
		if (countdownSec > 0 && countdownText != null)
		{
			countdownBlock = new TextBlock
			{
				Text = countdownText(remaining),
				FontSize = 15.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = T("#B45309", "#FBBF24"),
				HorizontalAlignment = HorizontalAlignment.Center,
				TextAlignment = TextAlignment.Center,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
			};
			stackPanel.Children.Add(countdownBlock);
		}
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 20.0, 0.0, 0.0)
		};
		if (!string.IsNullOrEmpty(secondaryText))
		{
			Button button = MakeModernButton(secondaryText, IsDark ? "#334155" : "#F1F5F9", IsDark ? "#F8FAFC" : "#334155");
			button.Click += (object s, RoutedEventArgs e) =>
			{
				result = DlgResult.Secondary;
				StopAlarm();
				if (cd != null)
				{
					cd.Stop();
				}
				win.Close();
			};
			stackPanel3.Children.Add(button);
		}
		Button button2 = MakeModernButton(primaryText, accentHex, "#FFFFFF");
		button2.IsDefault = true;
		button2.Click += (object s, RoutedEventArgs e) =>
		{
			result = DlgResult.Primary;
			StopAlarm();
			if (cd != null)
			{
				cd.Stop();
			}
			win.Close();
		};
		stackPanel3.Children.Add(button2);
		stackPanel.Children.Add(stackPanel3);
		border.Child = stackPanel;
		win.Content = border;
		if (countdownSec > 0 && countdownText != null)
		{
			cd = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(1L)
			};
			cd.Tick += (object? s, EventArgs e) =>
			{
				remaining--;
				if (remaining < 0)
				{
					remaining = 0;
				}
				countdownBlock.Text = countdownText(remaining);
				if (remaining <= 0)
				{
					cd.Stop();
					result = DlgResult.Expired;
					win.Close();
				}
			};
			win.Closed += (object? s, EventArgs e) =>
			{
				cd.Stop();
			};
			cd.Start();
		}
		else if (string.IsNullOrEmpty(secondaryText))
		{
			win.KeyDown += (object s, KeyEventArgs e) =>
			{
				if (e.Key == Key.Escape || e.Key == Key.Return)
				{
					result = DlgResult.Primary;
					win.Close();
				}
			};
		}
		win.Closed += (object? s, EventArgs e) =>
		{
			StopAlarm();
		};
		win.ShowDialog();
		return result;
	}

	private SessionRecord BuildCurrentRecord(string reason)
	{
		double durationSec = _baseElapsed + (DateTime.UtcNow - _resumeUtc).TotalSeconds;
		int endPct;
		if (_lastPct >= 0)
		{
			endPct = _lastPct;
		}
		else
		{
			endPct = ((_samples.Count > 0) ? _samples.Last().P : _startPct);
		}
		return new SessionRecord
		{
			Start = _sessionStartUtc.ToLocalTime(),
			End = DateTime.Now,
			StartPct = _startPct,
			EndPct = endPct,
			StopLevel = _stopLevel,
			DurationSec = durationSec,
			EndReason = reason,
			CpuLoadEnabled = (_xProfile != BatteryTestProfile.PassiveDefault),
			CpuLoadPercent = (BatteryProfiles.Get(_xProfile).MinCpuPercent + BatteryProfiles.Get(_xProfile).MaxCpuPercent) / 2,
			KeepAwake = (chkKeepAwake.IsChecked == true),
			IsCharging = _lastAc,
			Mixed = SessionIsMixed(),
			Points = _samples.Select((SamplePoint p) => new SamplePoint
			{
				T = p.T,
				P = p.P
			}).ToList()
		};
	}

	private SessionRecord FinishSession(string reason, BatterySessionStatus status = BatterySessionStatus.Completed)
	{
		SessionRecord sessionRecord = BuildCurrentRecord(reason);
		EndRunningUi();
		try
		{
			BatteryReportService.SaveSession(ToReportSession(sessionRecord, status), out var _);
		}
		catch (Exception ex)
		{
			Diag.Log("BatteryTest", "Error", "Lưu phiên vào lịch sử/báo cáo lỗi: " + Diag.Reason(ex), ex);
		}
		Dispatcher.BeginInvoke(new Action(RefreshHistory));
		try
		{
			if (File.Exists(SessionPath))
			{
				File.Delete(SessionPath);
			}
		}
		catch (Exception ex2)
		{
			Diag.Log("BatteryTest", "Warn", "Xóa file khôi phục lỗi: " + Diag.Reason(ex2), ex2);
		}
		_lastPersistPct = -1;
		return sessionRecord;
	}

	private BatterySession ToReportSession(SessionRecord rec, BatterySessionStatus status)
	{
		BatterySession batterySession = new BatterySession
		{
			Id = _sessionId,
			DeviceName = BatteryReportService.GetDeviceName(),
			StartTime = rec.Start,
			EndTime = ((status == BatterySessionStatus.Running) ? ((DateTime?)null) : new DateTime?(rec.End)),
			LastUpdate = DateTime.Now,
			Status = status,
			StopReason = ((status == BatterySessionStatus.Running) ? null : (rec.Mixed ? (rec.EndReason + " • Chế độ phiên: HỖN HỢP (sạc + xả)") : rec.EndReason)),
			ElapsedSec = rec.DurationSec,
			StartPercent = rec.StartPct,
			EndPercent = rec.EndPct,
			IsCharging = rec.IsCharging,
			CpuLoadEnabled = rec.CpuLoadEnabled,
			CpuLoadPercent = rec.CpuLoadPercent,
			KeepAwake = rec.KeepAwake,
			Profile = _xProfile,
			ProfileDisplayName = BatteryProfiles.DisplayName(_xProfile),
			ProfileDetails = BatteryProfiles.DetailsText(_xProfile),
			TargetPercent = rec.StopLevel
		};
		try
		{
			BatterySnapshot latest = BatteryService.Latest;
			if (latest != null)
			{
				batterySession.DesignCapacityMWh = Math.Max(0L, latest.DesignedMWh);
				batterySession.FullChargeCapacityMWh = Math.Max(0L, latest.FullChargedMWh);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatteryTest.Capacity", ex);
		}
		if (rec.Mixed)
		{
			batterySession.Events.Add("Chế độ phiên: HỖN HỢP - có cả giai đoạn sạc và xả pin");
		}
		int num = rec.StartPct;
		int num2 = 0;
		bool flag = true;
		int num3 = 0;
		int num4 = 0;
		foreach (SamplePoint point in rec.Points)
		{
			if (point.P != num)
			{
				int num5 = Math.Abs(point.P - num);
				bool flag2 = point.P > num;
				double num6 = Math.Max(0, point.T - num2);
				bool flag3 = !flag2 && !flag && num5 >= 2;
				batterySession.Steps.Add(new BatterySessionStep
				{
					FromPercent = num,
					ToPercent = point.P,
					StartTime = rec.Start.AddSeconds(num2),
					EndTime = rec.Start.AddSeconds(point.T),
					DurationSec = num6,
					ElapsedSec = point.T,
					IsCharge = flag2,
					IsPartial = flag,
					IsWarning = flag3,
					Note = (flag ? "Nấc đầu (chưa đủ trọn nấc)" : (flag3 ? ("[CẢNH BÁO SỤT PIN] Tụt " + num5 + "% trong " + (int)num6 + " giây") : (flag2 ? "Đang sạc" : "")))
				});
				if (flag2)
				{
					num4 += num5;
				}
				else
				{
					num3 += num5;
				}
				num = point.P;
				num2 = point.T;
				flag = false;
			}
		}
		batterySession.DropPercent = num3;
		batterySession.ChargedPercent = num4;
		return batterySession;
	}

	private void BatteryTestView_Loaded(object sender, RoutedEventArgs e)
	{
		if (_recoveryChecked)
		{
			return;
		}
		_recoveryChecked = true;
		try
		{
			if (ReadPower(out var _, out var ac, out var _))
			{
				_lastAc = ac;
				UpdateRateCard(ac);
			}
		}
		catch (Exception ex)
		{
			Diag.Log("BatteryTest", "Warn", "Đọc pin lúc khởi động lỗi: " + Diag.Reason(ex), ex);
		}
		try
		{
			if (!File.Exists(SessionPath))
			{
				DrawChart();
				return;
			}
			string[] array = File.ReadAllLines(SessionPath, Encoding.UTF8);
			if (array.Length < 2 || !array[0].StartsWith("BT1;"))
			{
				DrawChart();
				return;
			}
			string[] array2 = array[0].Split(';');
			if (array2.Length < 3 || !long.TryParse(array2[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) || !int.TryParse(array2[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2))
			{
				DrawChart();
				return;
			}
			List<SamplePoint> list = new List<SamplePoint>();
			for (int i = 1; i < array.Length; i++)
			{
				string[] array3 = array[i].Split(';');
				if (array3.Length == 2 && int.TryParse(array3[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result3) && int.TryParse(array3[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result4))
				{
					list.Add(new SamplePoint
					{
						T = result3,
						P = result4
					});
				}
			}
			if (list.Count == 0)
			{
				DrawChart();
				return;
			}
			result2 = Math.Max(0, Math.Min(99, result2));
			_samples.Clear();
			_samples.AddRange(list);
			_sessionStartUtc = new DateTime(result, DateTimeKind.Utc);
			_stopLevel = result2;
			_startPct = list.First().P;
			_lastPct = list.Last().P;
			_baseElapsed = list.Last().T;
			_lastSampleT = list.Last().T;
			_lastPersistPct = list.Last().P;
			_sawCharge = false;
			_sawDischarge = false;
			for (int j = 1; j < list.Count; j++)
			{
				if (list[j].P > list[j - 1].P)
				{
					_sawCharge = true;
				}
				else if (list[j].P < list[j - 1].P)
				{
					_sawDischarge = true;
				}
			}
			txtPercent.Text = _lastPct + "%";
			SetLevelIcon(_lastPct, _lastAc);
			txtElapsed.Text = FormatTime(TimeSpan.FromSeconds(_baseElapsed));
			txtState.Text = Tr("bt.state.recovered");
			_loading = true;
			txtStop.Text = result2.ToString(CultureInfo.InvariantCulture);
			_loading = false;
			UpdateStopWarning();
			HighlightPills();
			DrawChart();
			string recoveredPct = _lastPct + "%";
			string recoveredTime = FormatTime(TimeSpan.FromSeconds(_baseElapsed));
			int lastPct = _lastPct;
			bool weakBattery = !_sawCharge && lastPct - result2 >= 10;
			Dispatcher.BeginInvoke((Action)(async () =>
			{
				DlgResult dlgResult = ShowModernDialog("♻\ufe0f", "#DBEAFE", "#2563EB", "PHÁT HIỆN PHIÊN TEST BỊ GIÁN ĐOẠN", "Có thể do sập nguồn hoặc hết pin. Đồ thị đã được phục hồi.\n• Mức pin lúc gián đoạn: " + recoveredPct + "\n• Thời gian đã chạy: " + recoveredTime + (weakBattery ? L($"\n\n⚠ Máy tắt đột ngột khi pin còn {lastPct}%: pin bị sụt áp, không giữ được điện khi có tải (pin chai / hỏng cell). Nên thay pin.", $"\n\n⚠ The laptop shut down suddenly at {lastPct}%: the battery voltage collapses under load (worn battery / bad cell). Replace the battery.") : ""), "Tiếp tục test", "Lưu & kết thúc");
				_resumeUtc = DateTime.UtcNow;
				bool flag = dlgResult == DlgResult.Primary;
				if (flag)
				{
					flag = await StartEngineAsync(_stopLevel);
				}
				if (flag)
				{
					_resumeUtc = DateTime.UtcNow;
					BeginRunning();
				}
				else
				{
					_running = true;
					FinishSession("Gián đoạn (sập nguồn)", BatterySessionStatus.Interrupted);
					txtState.Text = Tr("bt.state.saved");
				}
			}), DispatcherPriority.ApplicationIdle);
		}
		catch (Exception ex2)
		{
			Diag.Log("BatteryTest", "Warn", "Phục hồi phiên test lỗi: " + Diag.Reason(ex2), ex2);
			DrawChart();
		}
	}

	private void ScrollRoot_SizeChanged(object sender, SizeChangedEventArgs e)
	{
		if (rootGrid != null && scrollRoot != null)
		{
			rootGrid.MinHeight = Math.Max(0.0, scrollRoot.ActualHeight);
			if (BarGrid != null && BarLeft != null && BarRight != null)
			{
				bool flag = BarLeft.DesiredSize.Width + BarRight.DesiredSize.Width + 140.0 > BarGrid.ActualWidth;
				Grid.SetRow(BarRight, flag ? 1 : 0);
				Grid.SetColumn(BarRight, (!flag) ? 2 : 0);
				Grid.SetColumnSpan(BarRight, (!flag) ? 1 : 3);
				BarRight.Margin = new Thickness(0.0, flag ? 6 : 0, 0.0, 0.0);
			}
		}
	}

	private void ChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
	{
		DrawChart();
	}

	private void DrawChart()
	{
		if (chartCanvas == null)
		{
			return;
		}
		chartCanvas.Children.Clear();
		bool lastAc = _lastAc;
		if (txtChartTitle != null)
		{
			bool flag = _running && IsMixedMode();
			txtChartTitle.Text = (flag ? LanguageManager.T("bt.chart.t.mixed", Tr("bt.mixed")) : Tr(lastAc ? "bt.chart.t.charge" : "bt.chart.t.discharge"));
		}
		double actualWidth = chartCanvas.ActualWidth;
		double actualHeight = chartCanvas.ActualHeight;
		if (double.IsNaN(actualWidth) || double.IsNaN(actualHeight) || actualWidth < 140.0 || actualHeight < 100.0)
		{
			return;
		}
		double num = actualWidth - 46.0 - 20.0;
		double num2 = actualHeight - 30.0 - 12.0;
		if (num < 40.0 || num2 < 40.0)
		{
			return;
		}
		SolidColorBrush stroke = Res("BtChartGrid");
		SolidColorBrush stroke2 = Res("BtChartAxis");
		SolidColorBrush foreground = Res("BtChartLabel");
		SolidColorBrush solidColorBrush = Res("BtChartLine");
		Color color = solidColorBrush.Color;
		double num3 = ((_samples.Count > 0) ? _samples[_samples.Count - 1].T : 0);
		if (_running)
		{
			num3 = Math.Max(num3, _baseElapsed + (DateTime.UtcNow - _resumeUtc).TotalSeconds);
		}
		double num4 = Math.Max(10.0, num3 / 60.0 * 1.05);
		int num5 = Math.Max(2, (int)(num / 70.0));
		double num6 = ChartStepsMin[ChartStepsMin.Length - 1];
		double[] chartStepsMin = ChartStepsMin;
		foreach (double num7 in chartStepsMin)
		{
			if (Math.Ceiling(num4 / num7) <= (double)num5)
			{
				num6 = num7;
				break;
			}
		}
		double num8 = Math.Ceiling(num4 / num6) * num6;
		for (int j = 0; j <= 100; j += 20)
		{
			double num9 = 30.0 + num2 - num2 * (double)j / 100.0;
			chartCanvas.Children.Add(new Line
			{
				X1 = 46.0,
				X2 = 46.0 + num,
				Y1 = num9,
				Y2 = num9,
				Stroke = stroke,
				StrokeThickness = 1.0
			});
			TextBlock element = new TextBlock
			{
				Text = j + "%",
				FontSize = 11.0,
				Foreground = foreground,
				Width = 38.0,
				TextAlignment = TextAlignment.Right
			};
			Canvas.SetLeft(element, 0.0);
			Canvas.SetTop(element, num9 - 8.0);
			chartCanvas.Children.Add(element);
		}
		int num10 = 0;
		while (true)
		{
			double num11 = (double)num10 * num6;
			if (num11 > num8 + 1E-06)
			{
				break;
			}
			double num12 = 46.0 + num * num11 / num8;
			chartCanvas.Children.Add(new Line
			{
				X1 = num12,
				X2 = num12,
				Y1 = 30.0,
				Y2 = 30.0 + num2,
				Stroke = stroke,
				StrokeThickness = 1.0
			});
			TextBlock textBlock = new TextBlock
			{
				Text = ((num10 == 0) ? Tr("bt.chart.min0") : num11.ToString("0", CultureInfo.InvariantCulture)),
				FontSize = 11.0,
				Foreground = foreground
			};
			textBlock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
			double length = Math.Max(0.0, Math.Min(num12 - textBlock.DesiredSize.Width / 2.0, actualWidth - textBlock.DesiredSize.Width));
			Canvas.SetLeft(textBlock, length);
			Canvas.SetTop(textBlock, 30.0 - textBlock.DesiredSize.Height - 6.0);
			chartCanvas.Children.Add(textBlock);
			num10++;
		}
		chartCanvas.Children.Add(new Line
		{
			X1 = 46.0,
			X2 = 46.0 + num,
			Y1 = 30.0,
			Y2 = 30.0,
			Stroke = stroke2,
			StrokeThickness = 1.0
		});
		int num13 = (_running ? _stopLevel : ParseStopLevel());
		if (num13 < 0)
		{
			num13 = _stopLevel;
		}
		if (num13 >= 0 && num13 <= 100)
		{
			double num14 = 30.0 + num2 - num2 * (double)num13 / 100.0;
			SolidColorBrush solidColorBrush2 = B(IsDark ? "#FB923C" : "#E8590C");
			chartCanvas.Children.Add(new Line
			{
				X1 = 46.0,
				X2 = 46.0 + num,
				Y1 = num14,
				Y2 = num14,
				Stroke = solidColorBrush2,
				StrokeThickness = 1.5,
				StrokeDashArray = new DoubleCollection { 4.0, 3.0 }
			});
			TextBlock textBlock2 = new TextBlock();
			textBlock2.Text = LanguageManager.T("bt.chart.stopmark", num13);
			textBlock2.FontSize = 11.0;
			textBlock2.FontWeight = FontWeights.SemiBold;
			textBlock2.Foreground = solidColorBrush2;
			textBlock2.Background = new SolidColorBrush(Color.FromArgb(204, Res("BtCardBg").Color.R, Res("BtCardBg").Color.G, Res("BtCardBg").Color.B));
			textBlock2.Padding = new Thickness(3.0, 0.0, 3.0, 0.0);
			TextBlock textBlock3 = textBlock2;
			textBlock3.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
			double num15 = num14 - textBlock3.DesiredSize.Height - 2.0;
			if (num15 < 31.0)
			{
				num15 = num14 + 2.0;
			}
			Canvas.SetLeft(textBlock3, 46.0 + num - textBlock3.DesiredSize.Width - 4.0);
			Canvas.SetTop(textBlock3, num15);
			chartCanvas.Children.Add(textBlock3);
		}
		if (_samples.Count < 1)
		{
			return;
		}
		List<Point> list = new List<Point>();
		foreach (SamplePoint sample in _samples)
		{
			double x = 46.0 + num * Math.Min(1.0, (double)sample.T / 60.0 / num8);
			double y = 30.0 + num2 - num2 * (double)Math.Max(0, Math.Min(100, sample.P)) / 100.0;
			list.Add(new Point(x, y));
		}
		List<double> list2 = new List<double>(list.Count);
		List<double> list3 = new List<double>(list.Count);
		foreach (Point item in list)
		{
			list2.Add(item.X);
			list3.Add(item.Y);
		}
		List<SplineMath.Seg> list4 = SplineMath.Segments(list2, list3, 30.0, 30.0 + num2);
		if (list.Count >= 2)
		{
			StreamGeometry streamGeometry = new StreamGeometry();
			using (StreamGeometryContext streamGeometryContext = streamGeometry.Open())
			{
				streamGeometryContext.BeginFigure(new Point(list[0].X, 30.0 + num2), isFilled: true, isClosed: true);
				streamGeometryContext.LineTo(list[0], isStroked: false, isSmoothJoin: false);
				foreach (SplineMath.Seg item2 in list4)
				{
					streamGeometryContext.BezierTo(new Point(item2.C1X, item2.C1Y), new Point(item2.C2X, item2.C2Y), new Point(item2.X, item2.Y), isStroked: false, isSmoothJoin: true);
				}
				streamGeometryContext.LineTo(new Point(list[list.Count - 1].X, 30.0 + num2), isStroked: false, isSmoothJoin: false);
			}
			streamGeometry.Freeze();
			LinearGradientBrush linearGradientBrush = new LinearGradientBrush
			{
				StartPoint = new Point(0.0, 0.0),
				EndPoint = new Point(0.0, 1.0)
			};
			linearGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(85, color.R, color.G, color.B), 0.0));
			linearGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(6, color.R, color.G, color.B), 1.0));
			linearGradientBrush.Freeze();
			chartCanvas.Children.Add(new System.Windows.Shapes.Path
			{
				Data = streamGeometry,
				Fill = linearGradientBrush
			});
		}
		StreamGeometry streamGeometry2 = new StreamGeometry();
		using (StreamGeometryContext streamGeometryContext2 = streamGeometry2.Open())
		{
			streamGeometryContext2.BeginFigure(list[0], isFilled: false, isClosed: false);
			foreach (SplineMath.Seg item3 in list4)
			{
				streamGeometryContext2.BezierTo(new Point(item3.C1X, item3.C1Y), new Point(item3.C2X, item3.C2Y), new Point(item3.X, item3.Y), isStroked: true, isSmoothJoin: true);
			}
		}
		streamGeometry2.Freeze();
		chartCanvas.Children.Add(new System.Windows.Shapes.Path
		{
			Data = streamGeometry2,
			Stroke = solidColorBrush,
			StrokeThickness = 2.5,
			StrokeLineJoin = PenLineJoin.Round,
			StrokeStartLineCap = PenLineCap.Round,
			StrokeEndLineCap = PenLineCap.Round
		});
		Point point = list[list.Count - 1];
		Ellipse element2 = new Ellipse
		{
			Width = 10.0,
			Height = 10.0,
			Fill = new SolidColorBrush(Color.FromRgb(234, 88, 12)),
			Stroke = Res("BtCardBg"),
			StrokeThickness = 1.5
		};
		Canvas.SetLeft(element2, point.X - 5.0);
		Canvas.SetTop(element2, point.Y - 5.0);
		chartCanvas.Children.Add(element2);
	}

	private void BtnSettings_Click(object sender, RoutedEventArgs e)
	{
		if (SettingsPopup.IsOpen)
		{
			SettingsPopup.IsOpen = false;
		}
		else if (!((DateTime.UtcNow - _settingsClosedUtc).TotalMilliseconds < 250.0))
		{
			SettingsPopup.HorizontalOffset = btnSettings.ActualWidth - 570.0;
			UpdateStopWarning();
			HighlightPills();
			UpdateActionHelper();
			SettingsPopup.IsOpen = true;
		}
	}

	private void SettingsPopup_Closed(object sender, EventArgs e)
	{
		_settingsClosedUtc = DateTime.UtcNow;
		UpdateConfigSummary();
	}

	private void BtnSettingsDone_Click(object sender, RoutedEventArgs e)
	{
		SettingsPopup.IsOpen = false;
	}

	private void UpdateConfigSummary()
	{
		if (txtConfigSummary != null && txtStop != null && cboAction != null)
		{
			int num = ParseStopLevel();
			string text = ((num >= 0) ? (num + "%") : "--%");
			string text2 = ((GetActionKey() == "Shutdown") ? Tr("bt.sum.shutdown") : Tr("bt.sum.none"));
			txtConfigSummary.Text = BatteryProfiles.Get(_xProfile).Name + " • " + LanguageManager.T("bt.badge.stop", text) + " • " + text2;
		}
	}

	public async Task OpenWindowsReportAsync()
	{
		if (_winReportBusy)
		{
			return;
		}
		_winReportBusy = true;
		try
		{
			string path = WinReportPath;
			if (await Task.Run(() =>
			{
				try
				{
					string text = System.IO.Path.Combine(Environment.SystemDirectory, "powercfg.exe");
					string text2 = path;
					if (!File.Exists(text))
					{
						Diag.Log("BatteryTest", "Warn", "Không thấy powercfg.exe trong System32: " + text);
						return false;
					}
					using (Process process = Process.Start(new ProcessStartInfo
					{
						FileName = text,
						Arguments = "/batteryreport /output \"" + text2 + "\"",
						UseShellExecute = false,
						CreateNoWindow = true,
						WindowStyle = ProcessWindowStyle.Hidden,
						RedirectStandardOutput = true,
						RedirectStandardError = true
					}))
					{
						if (process == null)
						{
							return false;
						}
						ProcUtil.Read(process, 30000, out var _);
						if (!process.HasExited || process.ExitCode != 0 || !File.Exists(text2))
						{
							return false;
						}
					}
					if (!LanguageManager.IsEnglish)
					{
						try
						{
							string html = File.ReadAllText(text2);
							File.WriteAllText(text2, WinBatteryReportI18n.ToVietnamese(html), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
						}
						catch (Exception ex)
						{
							Diag.Log("BatteryTest", "Warn", "Dịch báo cáo pin Windows lỗi: " + Diag.Reason(ex), ex);
						}
					}
					return true;
				}
				catch (Exception ex2)
				{
					Diag.Log("BatteryTest", "Warn", "powercfg /batteryreport lỗi: " + Diag.Reason(ex2), ex2);
					return false;
				}
			}))
			{
				if (!ShellLaunch.Open(path))
				{
					ShowModernDialog("\ud83d\udcc4", "#FEF3C7", "#D97706", "KHÔNG MỞ ĐƯỢC BÁO CÁO WINDOWS", "Đã tạo báo cáo nhưng không mở được: " + path, "Đóng");
				}
			}
			else
			{
				ShowModernDialog("\ud83d\udcc4", "#FEF3C7", "#D97706", "KHÔNG TẠO ĐƯỢC BÁO CÁO WINDOWS", "Máy có thể không có pin hoặc cần quyền quản trị.", "Đóng");
			}
		}
		finally
		{
			_winReportBusy = false;
		}
	}

}
