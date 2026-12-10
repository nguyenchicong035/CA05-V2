using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Views.Controls;

namespace SysInfoWpf.Views;

public partial class SensorsView : UserControl, IComponentConnector, IStyleConnector
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private readonly ObservableCollection<SensorRowVm> _rows = new ObservableCollection<SensorRowVm>();

	private readonly Dictionary<string, SensorRowVm> _byKey = new Dictionary<string, SensorRowVm>(StringComparer.Ordinal);

	private readonly DispatcherTimer _timer = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(1L)
	};

	private readonly ListCollectionView _view;

	private SensorKind? _filter;

	private int _lastCount = -1;

	private IDisposable _fastLease;

	public int SensorCount => _rows.Count;

	private static bool En => LanguageManager.IsEnglish;

	public static string NeedsAdminText => L("Cần quyền Admin", "Requires Admin");

	public static string NeedsAdminTip => L("Công suất CPU (RAPL) được đọc qua driver MSR, driver này chỉ nạp được khi CA05 chạy với quyền Quản trị. Đang chạy quyền thường nên cảm biến trả 0 W, không phải số đo thật.\nBấm để khởi động lại CA05 với quyền Admin.", "CPU power (RAPL) is read through the MSR driver, which only loads when CA05 runs as Administrator. CA05 is running without admin rights, so the sensor returns 0 W, which is not a real reading.\nClick to restart CA05 as Administrator.");

	public event Action<int> CountChanged;

	private static string L(string vi, string en)
	{
		if (!En)
		{
			return vi;
		}
		return en;
	}

	public SensorsView()
	{
		InitializeComponent();
		_view = new ListCollectionView(_rows);
		_view.GroupDescriptions.Add(new PropertyGroupDescription("Group"));
		_view.SortDescriptions.Add(new SortDescription("Order", ListSortDirection.Ascending));
		_view.Filter = (object o) => !_filter.HasValue || ((SensorRowVm)o).Kind == _filter.Value;
		SensorGrid.ItemsSource = _view;
		_timer.Tick += (object? s, EventArgs e) =>
		{
			Refresh();
		};
		ApplyLanguage();
		LanguageManager.LanguageChanged += () =>
		{
			Dispatcher.BeginInvoke(new Action(ApplyLanguage));
		};
		SensorGrid.SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			if (e.WidthChanged)
			{
				FitColumns();
			}
		};
		SensorGrid.IsVisibleChanged += (object s, DependencyPropertyChangedEventArgs e) =>
		{
			if (SensorGrid.IsVisible)
			{
				Dispatcher.BeginInvoke(new Action(FitColumns), DispatcherPriority.Loaded);
			}
		};
	}

	private void FitColumns()
	{
		try
		{
			double actualWidth = SensorGrid.ActualWidth;
			if (!(actualWidth <= 0.0) && !double.IsNaN(actualWidth))
			{
				double num = (double.IsNaN(SensorGrid.RowHeaderActualWidth) ? 0.0 : SensorGrid.RowHeaderActualWidth);
				double num2 = actualWidth - SensorGrid.BorderThickness.Left - SensorGrid.BorderThickness.Right - SystemParameters.VerticalScrollBarWidth - num - 24.0;
				double num3 = Math.Max(ColName.MinWidth, Math.Min(420.0, num2 * 0.32));
				double num4 = Math.Max(ColKind.MinWidth, Math.Min(150.0, num2 * 0.11));
				double val = Math.Floor((num2 - num3 - num4) / 4.0);
				ColName.Width = new DataGridLength(num3);
				ColKind.Width = new DataGridLength(num4);
				ColCur.Width = new DataGridLength(Math.Max(ColCur.MinWidth, val));
				ColMin.Width = new DataGridLength(Math.Max(ColMin.MinWidth, val));
				ColMax.Width = new DataGridLength(Math.Max(ColMax.MinWidth, val));
				ColAvg.Width = new DataGridLength(Math.Max(ColAvg.MinWidth, val));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SensorsView.FitColumns", ex);
		}
	}

	public void Start()
	{
		if (_fastLease == null)
		{
			_fastLease = App.Sensors.AcquireFast();
		}
		Refresh();
		_timer.Start();
	}

	public void Stop()
	{
		_timer.Stop();
		_fastLease?.Dispose();
		_fastLease = null;
	}

	public void ApplyLanguage()
	{
		ColName.Header = L("Cảm biến", "Sensor");
		ColKind.Header = L("Loại", "Type");
		ColCur.Header = L("Hiện tại", "Current");
		ColMin.Header = L("Thấp nhất", "Min");
		ColMax.Header = L("Cao nhất", "Max");
		ColAvg.Header = L("Trung bình", "Average");
		BtnReset.Content = L("↺ Đặt lại Min / Max", "↺ Reset Min / Max");
		if (HeroSensors != null)
		{
			HeroSensors.Title = L("Cảm biến phần cứng", "Hardware Sensors");
		}
		TxtHint.Text = L("Số đo thật từ cảm biến phần cứng; Thấp nhất / Cao nhất / Trung bình tính từ lúc mở app hoặc lần đặt lại gần nhất.", "Real readings from hardware sensors; Min / Max / Average since the app started or the last reset.");
		int selectedIndex = CboFilter.SelectedIndex;
		CboFilter.Items.Clear();
		CboFilter.Items.Add(L("Tất cả loại", "All types"));
		foreach (SensorKind value in Enum.GetValues(typeof(SensorKind)))
		{
			CboFilter.Items.Add(KindName(value));
		}
		CboFilter.SelectedIndex = ((selectedIndex >= 0) ? selectedIndex : 0);
		foreach (SensorRowVm row in _rows)
		{
			row.KindText = KindName(row.Kind);
		}
		SensorGrid.Items.Refresh();
	}

	private void Refresh()
	{
		try
		{
			SensorReading[] array = App.Sensors.Latest ?? new SensorReading[0];
			string text = App.Sensors.LhmState ?? "";
			string lastResult = DriverBootstrap.LastResult;
			if (array.Length == 0 && _rows.Count == 0)
			{
				TxtEngine.Text = L("Đang dò cảm biến...  ", "Detecting sensors...  ") + text;
				if (HeroSensors != null)
				{
					HeroSensors.Kind = HeroKind.Idle;
					HeroSensors.Subtitle = TxtEngine.Text;
					HeroSensors.StatusLine = L("Chưa có dữ liệu cảm biến.", "No sensor data yet.");
					HeroSensors.Percent = 100.0;
				}
				return;
			}
			TxtGpuNvml.Text = L("GPU NVIDIA: ", "NVIDIA GPU: ") + GpuNvmlFormat.Summary(App.Sensors.GetGpuNvmlSnapshot(), En);
			UpdateDcmPanel(array);
			HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
			bool flag = false;
			SensorReading[] array2 = array;
			foreach (SensorReading sensorReading in array2)
			{
				if (sensorReading != null && !string.IsNullOrEmpty(sensorReading.Key) && !double.IsNaN(sensorReading.Value))
				{
					hashSet.Add(sensorReading.Key);
					if (!_byKey.TryGetValue(sensorReading.Key, out var value))
					{
						value = new SensorRowVm
						{
							Key = sensorReading.Key,
							Name = (sensorReading.Name ?? ""),
							Kind = sensorReading.Kind,
							KindText = KindName(sensorReading.Kind),
							Group = GroupName(sensorReading),
							Order = GroupRank(sensorReading.HardwareType) * 100000 + (int)sensorReading.Kind * 1000 + _rows.Count
						};
						_byKey[sensorReading.Key] = value;
						_rows.Add(value);
						flag = true;
					}
					value.NeedsAdmin = sensorReading.NeedsAdmin;
					if (sensorReading.NeedsAdmin)
					{
						value.Cur = NeedsAdminText;
						SensorRowVm sensorRowVm = value;
						SensorRowVm sensorRowVm2 = value;
						string text2 = (value.Avg = "—");
						string min = (sensorRowVm2.Max = text2);
						sensorRowVm.Min = min;
					}
					else
					{
						value.Cur = Fmt(sensorReading.Kind, sensorReading.Value);
						value.Min = Fmt(sensorReading.Kind, sensorReading.Min);
						value.Max = Fmt(sensorReading.Kind, sensorReading.Max);
						value.Avg = Fmt(sensorReading.Kind, sensorReading.Avg);
					}
				}
			}
			foreach (SensorRowVm row in _rows)
			{
				if (!hashSet.Contains(row.Key))
				{
					row.Cur = "—";
				}
			}
			if (flag)
			{
				_view.Refresh();
			}
			TxtEngine.Text = L("Nguồn cảm biến: ", "Sensor engine: ") + text + ((lastResult.Length > 0 && !App.Sensors.LhmOk) ? ("   ·   " + lastResult) : "") + "   ·   " + L($"{_rows.Count} cảm biến", $"{_rows.Count} sensors");
			if (HeroSensors != null)
			{
				double num = double.NaN;
				string text5 = "";
				array2 = array;
				foreach (SensorReading sensorReading2 in array2)
				{
					if (sensorReading2 != null && sensorReading2.Kind == SensorKind.Temperature && !double.IsNaN(sensorReading2.Value) && !double.IsInfinity(sensorReading2.Value) && !TempScale.IsThresholdName(sensorReading2.Name) && (double.IsNaN(num) || sensorReading2.Value > num))
					{
						num = sensorReading2.Value;
						text5 = sensorReading2.Name ?? "";
					}
				}
				HeroSensors.Kind = HeroKitHelper.KindFromMaxTemp(num);
				HeroSensors.Subtitle = TxtEngine.Text;
				HeroSensors.StatusLine = (double.IsNaN(num) ? L("Chưa có cảm biến nhiệt độ.", "No temperature sensor.") : (L("Nóng nhất: ", "Hottest: ") + text5 + " · " + num.ToString("0.0", LanguageManager.Culture) + " °C"));
				HeroSensors.LiveText = L("TRỰC TIẾP · ", "LIVE · ") + DateTime.Now.ToString("HH:mm:ss");
				HeroSensors.Percent = 100.0;
			}
			if (_rows.Count != _lastCount)
			{
				_lastCount = _rows.Count;
				CountChanged?.Invoke(_lastCount);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SensorsView.Refresh", ex);
		}
	}

	private void NeedsAdminCell_Click(object sender, MouseButtonEventArgs e)
	{
		try
		{
			if (!((sender as FrameworkElement)?.DataContext is SensorRowVm { NeedsAdmin: not false }) || ElevationService.IsElevated)
			{
				return;
			}
			e.Handled = true;
			if (AppDialog.Show(Window.GetWindow(this), L("Khởi động lại CA05 với quyền Admin để đọc công suất CPU?", "Restart CA05 as Administrator to read CPU power?"), L("Cảm biến", "Sensors"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes || !ElevationService.RestartElevated())
			{
				return;
			}
			try
			{
				Application.Current.Shutdown();
			}
			catch (Exception)
			{
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("SensorsView.NeedsAdminRestart", ex2);
		}
	}

	private static string GroupName(SensorReading s)
	{
		string text = s.HardwareType ?? "";
		string text2 = (s.Hardware ?? "").Trim();
		return ((text2.Length > 0) ? text2 : text) + ((text.Length > 0 && text2.IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) ? ("   [" + text + "]") : "");
	}

	private static int GroupRank(string type)
	{
		string text = (type ?? "").ToLowerInvariant();
		if (text.Contains("motherboard") || text.Contains("superio") || text.Contains("embedded"))
		{
			return 0;
		}
		if (text.Contains("cpu"))
		{
			return 1;
		}
		if (text.Contains("memory"))
		{
			return 2;
		}
		if (text.Contains("gpu"))
		{
			return 3;
		}
		if (text.Contains("storage"))
		{
			return 4;
		}
		if (text.Contains("battery"))
		{
			return 5;
		}
		if (text.Contains("network"))
		{
			return 6;
		}
		if (text.Contains("fan"))
		{
			return 7;
		}
		return 8;
	}

	private static string KindName(SensorKind k)
	{
		switch (k)
		{
		case SensorKind.Temperature:
			return L("Nhiệt độ", "Temperature");
		case SensorKind.Fan:
			return L("Quạt", "Fan");
		case SensorKind.Voltage:
			return L("Điện áp", "Voltage");
		case SensorKind.Power:
			return L("Công suất", "Power");
		case SensorKind.Clock:
			return L("Xung nhịp", "Clock");
		case SensorKind.Load:
			return L("Tải", "Load");
		case SensorKind.Current:
			return L("Dòng điện", "Current");
		case SensorKind.Data:
		case SensorKind.SmallData:
			return L("Dữ liệu", "Data");
		case SensorKind.Throughput:
			return L("Tốc độ truyền", "Throughput");
		case SensorKind.Energy:
			return L("Năng lượng", "Energy");
		case SensorKind.Frequency:
			return L("Tần số", "Frequency");
		default:
			return k.ToString();
		}
	}

	public static string Fmt(SensorKind k, double v)
	{
		return Fmt(k, v, LanguageManager.Culture);
	}

	public static string Fmt(SensorKind k, double v, CultureInfo culture)
	{
		if (double.IsNaN(v) || double.IsInfinity(v) || v == double.MaxValue || v == double.MinValue)
		{
			return "—";
		}
		CultureInfo cultureInfo = culture ?? Inv;
		switch (k)
		{
		case SensorKind.Temperature:
			return v.ToString("0.0", cultureInfo) + " °C";
		case SensorKind.Fan:
			return v.ToString("0", cultureInfo) + " RPM";
		case SensorKind.Voltage:
			return v.ToString("0.000", cultureInfo) + " V";
		case SensorKind.Power:
			return v.ToString("0.0", cultureInfo) + " W";
		case SensorKind.Clock:
			return v.ToString("0", cultureInfo) + " MHz";
		case SensorKind.Load:
			return v.ToString("0.0", cultureInfo) + " %";
		case SensorKind.Current:
			return v.ToString("0.000", cultureInfo) + " A";
		case SensorKind.Data:
			return v.ToString("0.00", cultureInfo) + " GB";
		case SensorKind.SmallData:
			return v.ToString("0", cultureInfo) + " MB";
		case SensorKind.Throughput:
			if (!(v >= 1048576.0))
			{
				return (v / 1024.0).ToString("0.0", cultureInfo) + " KB/s";
			}
			return (v / 1048576.0).ToString("0.0", cultureInfo) + " MB/s";
		case SensorKind.Energy:
			return v.ToString("0", cultureInfo) + " mWh";
		case SensorKind.Frequency:
			return v.ToString("0.0", cultureInfo) + " Hz";
		default:
			return v.ToString("0.##", cultureInfo);
		}
	}

	private void UpdateDcmPanel(SensorReading[] snap)
	{
		bool flag = DellCommandMonitorService.ShouldOffer(DellCommandMonitorService.HasFanFromOtherSource(snap)) || DellCommandMonitorService.Installing || TxtDcmStatus.Visibility == Visibility.Visible;
		if (!flag && LaptopFanService.GigabyteNoticeNeeded(snap))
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
		await DcmInstallUi.RunAsync(Window.GetWindow(this), BtnDcmInstall, TxtDcmStatus);
	}

	private void BtnReset_Click(object sender, RoutedEventArgs e)
	{
		App.Sensors.ResetStats();
		foreach (SensorRowVm row in _rows)
		{
			string text = (row.Avg = "—");
			string min = (row.Max = text);
			row.Min = min;
		}
	}

	private void CboFilter_Changed(object sender, SelectionChangedEventArgs e)
	{
		int selectedIndex = CboFilter.SelectedIndex;
		SensorKind[] array = (SensorKind[])Enum.GetValues(typeof(SensorKind));
		_filter = ((selectedIndex >= 1 && selectedIndex <= array.Length) ? new SensorKind?(array[selectedIndex - 1]) : ((SensorKind?)null));
		_view?.Refresh();
	}

}
