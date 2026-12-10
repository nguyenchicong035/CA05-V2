using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Resources;
using System.Windows.Threading;
using Microsoft.Win32;
using SysInfoWpf.Views;

namespace SysInfoWpf.Services;

public sealed class SystemTrayService : IDisposable
{
	private sealed class Host
	{
		public NotifyIcon Ni;

		public NotifyIcon NiNum;

		public nint HicoNum = IntPtr.Zero;

		public string KeyNum = "";

		public nint Hico = IntPtr.Zero;

		public string Key = "";

		public TrayIconSlot Slot;

		public string OwnTip = "";
	}

	private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

	private const int DWMWCP_ROUND = 2;

	public static volatile bool ExitRequested;

	private readonly Window _main;

	private readonly Dispatcher _ui;

	private readonly Host[] _hosts = new Host[6];

	private NotifyIcon _appNi;

	private CustomTrayDockWindow _dock;

	private ContextMenuStrip _menu;

	private ToolStripMenuItem _miOpen;

	private ToolStripMenuItem _miMaster;

	private ToolStripMenuItem _miCustomize;

	private ToolStripMenuItem _miPin;

	private ToolStripMenuItem _miMin;

	private ToolStripMenuItem _miExit;

	private ToolStripMenuItem _miPresets;

	private ToolStripMenuItem _miSpeed;

	private ToolStripMenuItem _miRefresh;

	private ToolStripMenuItem _miSize;

	private ToolStripMenuItem _miBatStyle;

	private ToolStripMenuItem _miBatSaver;

	private ToolStripMenuItem _miBatReset;

	private ToolStripMenuItem _miNet;

	private readonly ToolStripMenuItem[] _miIcons = new ToolStripMenuItem[6];

	private Font _menuFont;

	private Icon _appIcon;

	private bool _appIconOwned;

	private DispatcherTimer _timer;

	private string _styleSig = "";

	private bool _busy;

	private bool _disposed;

	private bool _pinScheduled;

	private int _batGen;

	private WindowsBatteryLevels _levels = WindowsBatteryLevels.Defaults;

	private readonly TrayMetricReader _metrics = new TrayMetricReader();

	private const int HistoryLength = 30;

	private readonly Dictionary<TrayMetric, List<double>> _hist = new Dictionary<TrayMetric, List<double>>();

	private int _appIconPx;

	private Win11MenuRenderer _menuRenderer;

	public static SystemTrayService Instance { get; private set; }

	private bool AnyMetricVisible
	{
		get
		{
			if (!_hosts.Any((Host h) => h != null && h.Ni != null && h.Ni.Visible))
			{
				if (_dock != null)
				{
					return _dock.HasActiveItems;
				}
				return false;
			}
			return true;
		}
	}

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool DestroyIcon(nint hIcon);

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static void Start(Window mainWindow)
	{
		if (Instance != null || mainWindow == null)
		{
			return;
		}
		try
		{
			AppSettings.EnsureStartupTrayIcons();
			Instance = new SystemTrayService(mainWindow, mainWindow.Dispatcher);
			Instance.Init();
		}
		catch (Exception ex)
		{
			Diag.Log("Tray", "Warn", "Khởi tạo System Tray lỗi: " + ex.Message, ex);
		}
	}

	public static void StartTrayOnly(Dispatcher ui)
	{
		if (Instance != null)
		{
			return;
		}
		try
		{
			AppSettings.EnsureStartupTrayIcons(forceOn: true);
			Instance = new SystemTrayService(null, ui);
			Instance.Init();
		}
		catch (Exception ex)
		{
			Diag.Log("Tray", "Warn", "Khởi tạo khay riêng lỗi: " + ex.Message, ex);
		}
	}

	public static void NotifyPowerChanged()
	{
		try
		{
			Instance?.RequestBatteryRefresh();
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.NotifyPowerChanged", ex);
		}
	}

	public static int PinNow()
	{
		int num = TrayPin.PromoteOwnIcons(force: true);
		SystemTrayService instance = Instance;
		if (num > 0)
		{
			instance?._ui.BeginInvoke(new Action(instance.ReAddVisibleIcons));
		}
		return num;
	}

	private SystemTrayService(Window main, Dispatcher ui)
	{
		_main = main;
		_ui = ui;
	}

	private void Init()
	{
		_menuFont = new Font(TrayIconRenderer.MenuFontName, 9.5f, System.Drawing.FontStyle.Regular, GraphicsUnit.Point);
		BuildMenu();
		for (int i = 0; i < _hosts.Length; i++)
		{
			_hosts[i] = new Host
			{
				Ni = CreateNotifyIcon(),
				NiNum = CreateNotifyIcon()
			};
		}
		_appNi = CreateNotifyIcon();
		_appNi.Text = AppTelemetryService.DefaultAppName;
		LoadAppIcon();
		_timer = new DispatcherTimer(DispatcherPriority.Background, _ui)
		{
			Interval = TimeSpan.FromMilliseconds(AppSettings.TrayRefreshMs)
		};
		_timer.Tick += async (object? s, EventArgs e) =>
		{
			await UpdateAllAsync();
		};
		AppSettings.Changed += OnSettingsChanged;
		SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
		if (_main != null)
		{
			_main.Closed += OnMainClosed;
		}
		_ui.ShutdownStarted += OnDispatcherShutdown;
		try
		{
			System.Windows.Application.Current.SessionEnding += OnSessionEnding;
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.Catch", ex);
		}
		Apply();
	}

	private NotifyIcon CreateNotifyIcon()
	{
		NotifyIcon notifyIcon = new NotifyIcon();
		notifyIcon.ContextMenuStrip = _menu;
		notifyIcon.Visible = false;
		notifyIcon.MouseClick += (object? s, MouseEventArgs e) =>
		{
			if (e.Button == MouseButtons.Left && AppSettings.TraySingleClick)
			{
				RestoreMainWindow();
			}
		};
		notifyIcon.MouseDoubleClick += (object? s, MouseEventArgs e) =>
		{
			if (e.Button == MouseButtons.Left)
			{
				RestoreMainWindow();
			}
		};
		return notifyIcon;
	}

	private void LoadAppIcon()
	{
		int iconPx = TrayIconRenderer.IconPx;
		Icon icon = (_appIconOwned ? _appIcon : null);
		_appIcon = null;
		_appIconOwned = false;
		try
		{
			StreamResourceInfo resourceStream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/app.ico"));
			if (resourceStream != null)
			{
				using Stream stream = resourceStream.Stream;
				_appIcon = new Icon(stream, iconPx, iconPx);
				_appIconOwned = true;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.LoadAppIcon.Res", ex);
		}
		if (_appIcon == null)
		{
			try
			{
				string processPath = Environment.ProcessPath;
				if (!string.IsNullOrEmpty(processPath))
				{
					_appIcon = Icon.ExtractAssociatedIcon(processPath);
					_appIconOwned = _appIcon != null;
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("SystemTrayService.LoadAppIcon", ex2);
			}
		}
		if (_appIcon == null)
		{
			_appIcon = SystemIcons.Application;
			_appIconOwned = false;
		}
		_appIconPx = iconPx;
		if (_appNi != null)
		{
			_appNi.Icon = _appIcon;
		}
		try
		{
			icon?.Dispose();
		}
		catch (Exception ex3)
		{
			Diag.Silent("SystemTrayService.LoadAppIcon.Old", ex3);
		}
	}

	private void OnMainClosed(object sender, EventArgs e)
	{
		Dispose();
	}

	private void OnDispatcherShutdown(object sender, EventArgs e)
	{
		ExitRequested = true;
		Dispose();
	}

	private void OnSessionEnding(object sender, SessionEndingCancelEventArgs e)
	{
		ExitRequested = true;
	}

	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}
		_disposed = true;
		ExitRequested = true;
		try
		{
			AppSettings.Changed -= OnSettingsChanged;
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.Catch", ex);
		}
		try
		{
			SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
		}
		catch (Exception ex2)
		{
			Diag.Silent("SystemTrayService.Catch", ex2);
		}
		try
		{
			if (_main != null)
			{
				_main.Closed -= OnMainClosed;
			}
		}
		catch (Exception ex3)
		{
			Diag.Silent("SystemTrayService.Catch", ex3);
		}
		try
		{
			_ui.ShutdownStarted -= OnDispatcherShutdown;
		}
		catch (Exception ex4)
		{
			Diag.Silent("SystemTrayService.Catch", ex4);
		}
		try
		{
			System.Windows.Application.Current.SessionEnding -= OnSessionEnding;
		}
		catch (Exception ex5)
		{
			Diag.Silent("SystemTrayService.Catch", ex5);
		}
		try
		{
			_timer?.Stop();
		}
		catch (Exception ex6)
		{
			Diag.Silent("SystemTrayService.Catch", ex6);
		}
		try
		{
			_dock?.Shutdown();
		}
		catch (Exception ex7)
		{
			Diag.Silent("SystemTrayService.Catch", ex7);
		}
		_dock = null;
		Host[] hosts = _hosts;
		foreach (Host host in hosts)
		{
			if (host != null)
			{
				ReleaseIcon(host);
				try
				{
					host.Ni?.Dispose();
				}
				catch (Exception ex8)
				{
					Diag.Silent("SystemTrayService.Catch", ex8);
				}
				try
				{
					host.NiNum?.Dispose();
				}
				catch (Exception ex9)
				{
					Diag.Silent("SystemTrayService.Catch", ex9);
				}
			}
		}
		try
		{
			if (_appNi != null)
			{
				_appNi.Visible = false;
				_appNi.Icon = null;
				_appNi.Dispose();
			}
		}
		catch (Exception ex10)
		{
			Diag.Silent("SystemTrayService.Catch", ex10);
		}
		try
		{
			_menu?.Dispose();
		}
		catch (Exception ex11)
		{
			Diag.Silent("SystemTrayService.Catch", ex11);
		}
		try
		{
			_menuFont?.Dispose();
		}
		catch (Exception ex12)
		{
			Diag.Silent("SystemTrayService.Catch", ex12);
		}
		try
		{
			if (_appIconOwned)
			{
				_appIcon?.Dispose();
			}
		}
		catch (Exception ex13)
		{
			Diag.Silent("SystemTrayService.Catch", ex13);
		}
		try
		{
			_metrics.Dispose();
		}
		catch (Exception ex14)
		{
			Diag.Silent("SystemTrayService.Catch", ex14);
		}
		TrayIconRenderer.DisposeShared();
		TrayDesignStore.DisposeCache();
		if (Instance == this)
		{
			Instance = null;
		}
	}

	private static void ReleaseIcon(Host h)
	{
		try
		{
			if (h.Ni != null)
			{
				h.Ni.Visible = false;
				h.Ni.Icon = null;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.Catch", ex);
		}
		if (h.Hico != IntPtr.Zero)
		{
			DestroyIcon(h.Hico);
			h.Hico = IntPtr.Zero;
		}
		h.Key = "";
		h.OwnTip = "";
		ReleaseNumIcon(h);
	}

	private static void ReleaseNumIcon(Host h)
	{
		try
		{
			if (h.NiNum != null)
			{
				h.NiNum.Visible = false;
				h.NiNum.Icon = null;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.Catch", ex);
		}
		if (h.HicoNum != IntPtr.Zero)
		{
			DestroyIcon(h.HicoNum);
			h.HicoNum = IntPtr.Zero;
		}
		h.KeyNum = "";
	}

	private void OnSettingsChanged()
	{
		if (!_disposed)
		{
			if (_ui.CheckAccess())
			{
				Apply();
			}
			else
			{
				_ui.BeginInvoke(new Action(Apply));
			}
		}
	}

	private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
	{
		if (_disposed || (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color && e.Category != UserPreferenceCategory.VisualStyle))
		{
			return;
		}
		_ui.BeginInvoke((Action)(() =>
		{
			if (!_disposed)
			{
				Host[] hosts = _hosts;
				foreach (Host obj in hosts)
				{
					obj.Key = "";
					obj.KeyNum = "";
				}
				UpdateAllAsync();
			}
		}));
	}

	private void Apply()
	{
		if (_disposed)
		{
			return;
		}
		try
		{
			bool trayEnabled = AppSettings.TrayEnabled;
			bool flag = false;
			for (int i = 0; i < _hosts.Length; i++)
			{
				TrayIconSlot trayIcon = AppSettings.GetTrayIcon(i);
				Host host = _hosts[i];
				if (trayEnabled && trayIcon.Enabled)
				{
					if (host.Slot == null || !host.Slot.SameAs(trayIcon))
					{
						host.Key = "";
					}
					host.Slot = trayIcon;
					flag = true;
				}
				else if (host.Slot != null)
				{
					host.Slot = null;
					ReleaseIcon(host);
				}
			}
			if (!trayEnabled || !_hosts.Any((Host x) => x != null && x.Slot != null && x.Slot.Kind == TrayIconKind.Battery) || AppSettings.TrayBatteryStyle == TrayBatteryStyle.Block)
			{
				HideBatteryWidget();
			}
			if (trayEnabled && AppSettings.NetWidgetEnabled)
			{
				EnsureDock().ShowNet();
			}
			else
			{
				try
				{
					_dock?.HideNet();
				}
				catch (Exception ex)
				{
					Diag.Silent("SystemTrayService.Catch", ex);
				}
			}
			List<string> list = (trayEnabled ? (from item in TrayDockLayout.Parse(AppSettings.TrayDock)
				where item.On && Enum.TryParse<TrayMetric>(item.Key, out var result) && AppSettings.IsDockMetric(result)
				select item.Key).ToList() : new List<string>());
			if (list.Count > 0)
			{
				EnsureDock().SetMetrics(list);
			}
			else
			{
				try
				{
					_dock?.SetMetrics(list);
				}
				catch (Exception ex2)
				{
					Diag.Silent("SystemTrayService.Catch", ex2);
				}
			}
			InlineArray6<object> buffer = default;
			buffer[0] = AppSettings.TrayFont;
			buffer[1] = AppSettings.TrayTextSize;
			buffer[2] = AppSettings.TrayShowUnits;
			buffer[3] = AppSettings.TraySpeedBits;
			buffer[4] = AppSettings.TrayColorMode;
			buffer[5] = AppSettings.TrayFixedColor;
			string text = string.Join("|", (ReadOnlySpan<object?>)buffer);
			if (!string.Equals(text, _styleSig, StringComparison.Ordinal))
			{
				_styleSig = text;
				_hist.Clear();
				Host[] hosts = _hosts;
				foreach (Host obj in hosts)
				{
					obj.Key = "";
					obj.KeyNum = "";
				}
			}
			TimeSpan timeSpan = TimeSpan.FromMilliseconds(AppSettings.TrayRefreshMs);
			if (_timer.Interval != timeSpan)
			{
				_timer.Interval = timeSpan;
			}
			if (flag)
			{
				if (!_timer.IsEnabled)
				{
					_timer.Start();
				}
				UpdateAllAsync();
			}
			else
			{
				_timer.Stop();
			}
			RefreshAppIconVisibility();
		}
		catch (Exception ex3)
		{
			Diag.Silent("SystemTrayService.Apply", ex3);
		}
	}

	private void RefreshAppIconVisibility()
	{
		if (!_disposed)
		{
			bool flag = (_main == null || AppSettings.MinimizeToTray) && !AnyMetricVisible;
			if (flag && _appIconPx != TrayIconRenderer.IconPx)
			{
				LoadAppIcon();
			}
			if (_appNi.Visible != flag)
			{
				_appNi.Visible = flag;
			}
		}
	}

	public void RequestBatteryRefresh()
	{
		if (_disposed)
		{
			return;
		}
		if (!_ui.CheckAccess())
		{
			_ui.BeginInvoke(new Action(RequestBatteryRefresh));
			return;
		}
		_metrics.InvalidateBattery();
		UpdateAllAsync();
		int gen = ++_batGen;
		Task.Delay(1800).ContinueWith((Task t) =>
		{
			if (gen == _batGen && !_disposed)
			{
				_ui.BeginInvoke((Action)(() =>
				{
					_metrics.InvalidateBattery();
					UpdateAllAsync();
				}));
			}
		});
	}

	private async Task UpdateAllAsync()
	{
		if (_disposed || _busy)
		{
			return;
		}
		List<Host> active = _hosts.Where((Host h) => h.Slot != null).ToList();
		if (active.Count == 0)
		{
			return;
		}
		_busy = true;
		try
		{
			HashSet<TrayMetric> need = new HashSet<TrayMetric>();
			bool needBattery = false;
			foreach (Host item in active)
			{
				if (item.Slot.Kind == TrayIconKind.Battery)
				{
					needBattery = true;
					continue;
				}
				need.Add(item.Slot.Metric1);
				if (item.Slot.HasMetric2 && item.Slot.Metric2 != TrayMetric.None)
				{
					need.Add(item.Slot.Metric2);
				}
			}
			TrayMetricValue gpuTemp = (need.Contains(TrayMetric.GpuTemp) ? TrayMetricReader.ReadGpuTemp() : null);
			Dictionary<TrayMetric, TrayMetricValue> values = new Dictionary<TrayMetric, TrayMetricValue>();
			BatterySnapshot bat = null;
			WindowsBatteryLevels lv = _levels;
			await Task.Run(() =>
			{
				foreach (TrayMetric item2 in need)
				{
					values[item2] = ((item2 == TrayMetric.GpuTemp) ? gpuTemp : _metrics.Read(item2));
				}
				if (needBattery)
				{
					bat = _metrics.BatterySnap();
					lv = WindowsBatteryLevels.Get();
				}
			});
			if (_disposed)
			{
				return;
			}
			_levels = lv;
			foreach (KeyValuePair<TrayMetric, TrayMetricValue> item3 in values)
			{
				if (item3.Value != null && !double.IsNaN(item3.Value.Raw))
				{
					if (!_hist.TryGetValue(item3.Key, out var value))
					{
						value = (_hist[item3.Key] = new List<double>(31));
					}
					value.Add(item3.Value.Raw);
					if (value.Count > 30)
					{
						value.RemoveAt(0);
					}
				}
			}
			foreach (KeyValuePair<TrayMetric, TrayMetricValue> item4 in values)
			{
				if (item4.Value != null)
				{
					item4.Value.Frac = TrayIconRenderer.Fraction(item4.Value, _hist.TryGetValue(item4.Key, out var value2) ? value2 : null);
				}
			}
			bool light = TrayIconRenderer.IsTaskbarLight();
			foreach (Host item5 in active)
			{
				if (item5.Slot != null)
				{
					try
					{
						ApplyHost(item5, values, bat, light);
					}
					catch (Exception ex)
					{
						Diag.Silent("SystemTrayService.ApplyHost", ex);
					}
				}
			}
			string text = string.Join("\n", (from h in active
				where h.Slot != null && h.OwnTip.Length > 0
				select h.OwnTip).Distinct());
			foreach (Host item6 in active)
			{
				if (item6.Slot != null && item6.Ni.Visible)
				{
					string text2 = ((AppSettings.TrayTooltipAll && text.Length > 0) ? text : item6.OwnTip);
					SetTip(item6.Ni, text2);
					if (item6.NiNum != null && item6.NiNum.Visible)
					{
						SetTip(item6.NiNum, text2);
					}
				}
			}
			if (_dock != null && _dock.HasActiveItems)
			{
				Host host = active.FirstOrDefault((Host x) => x.Slot != null && x.Slot.Kind == TrayIconKind.Battery);
				if (host != null)
				{
					_dock.SetBatteryTip((AppSettings.TrayTooltipAll && text.Length > 0) ? text : host.OwnTip);
				}
			}
			RefreshAppIconVisibility();
			SchedulePin();
		}
		catch (Exception ex2)
		{
			Diag.Silent("SystemTrayService.UpdateAll", ex2);
		}
		finally
		{
			_busy = false;
		}
	}

	private void ApplyHost(Host h, Dictionary<TrayMetric, TrayMetricValue> values, BatterySnapshot bat, bool light)
	{
		TrayIconSlot slot = h.Slot;
		int iconPx = TrayIconRenderer.IconPx;
		string text;
		Func<Bitmap> func;
		if (slot.Kind == TrayIconKind.Battery)
		{
			if (bat == null || !bat.HasBattery || bat.Percent < 0)
			{
				if (h.Ni.Visible)
				{
					ReleaseIcon(h);
				}
				HideBatteryWidget();
				return;
			}
			int pct = Math.Max(0, Math.Min(100, bat.Percent));
			bool charging = bat.Charging || bat.OnAc;
			Color level = TrayIconRenderer.BatteryLevelColor(pct, charging, _levels);
			text = "B" + pct.ToString(CultureInfo.InvariantCulture) + (charging ? "c" : "") + (light ? "L" : "D") + level.ToArgb().ToString(CultureInfo.InvariantCulture) + "|" + iconPx + _styleSig;
			func = () => TrayIconRenderer.DrawBattery(pct, charging, light, level);
			bool flag = AppSettings.TrayBatteryStyle != TrayBatteryStyle.Block;
			string text2;
			if (bat.Charging)
			{
				text2 = LanguageManager.T("tray.st.charging");
			}
			else if (bat.Full && bat.OnAc)
			{
				text2 = LanguageManager.T("tray.st.ac") + " - " + LanguageManager.T("tray.st.full");
			}
			else if (bat.Full)
			{
				text2 = LanguageManager.T("tray.st.full");
			}
			else if (bat.Discharging)
			{
				text2 = LanguageManager.T("tray.st.discharging");
			}
			else
			{
				text2 = (bat.OnAc ? LanguageManager.T("tray.st.ac") : "");
			}
			string text3 = ((bat.RateKnown && bat.RateMW > 0) ? ("  ·  " + ((double)bat.RateMW / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " W") : "");
			string text4 = LanguageManager.T("tray.tip.bat", pct) + ((text2.Length > 0) ? (" - " + text2) : "") + text3 + FullBatteryInfo(bat);
			if (flag)
			{
				if (h.Ni.Visible || h.Hico != IntPtr.Zero || h.NiNum.Visible || h.HicoNum != IntPtr.Zero)
				{
					ReleaseIcon(h);
				}
				h.OwnTip = text4;
				ShowBatteryWidget(pct, charging, light, text4);
				return;
			}
			HideBatteryWidget();
			if (h.NiNum.Visible || h.HicoNum != IntPtr.Zero)
			{
				ReleaseNumIcon(h);
			}
			h.OwnTip = text4;
		}
		else
		{
			TrayMetricValue trayMetricValue = Get(values, slot.Metric1);
			TrayMetricValue trayMetricValue2 = (slot.HasMetric2 ? Get(values, slot.Metric2) : null);
			float[] hist = ((slot.Kind == TrayIconKind.Graph) ? TrayIconRenderer.NormalizeHistory(trayMetricValue, _hist.TryGetValue(slot.Metric1, out var value) ? value : null) : null);
			TrayFace trayFace = TrayIconRenderer.Face(slot, trayMetricValue, trayMetricValue2, hist, light, Environment.TickCount64);
			text = trayFace.Key + "|" + iconPx + _styleSig;
			func = trayFace.Draw;
			h.OwnTip = ((trayMetricValue2 != null) ? (trayMetricValue.Tip + "\n" + trayMetricValue2.Tip) : trayMetricValue.Tip);
		}
		if (text != h.Key)
		{
			using (Bitmap bmp = func())
			{
				SetTrayIcon(h.Ni, ref h.Hico, bmp);
			}
			h.Key = text;
		}
		if (!h.Ni.Visible)
		{
			h.Ni.Visible = true;
			_pinScheduled = false;
		}
		if (slot.Kind == TrayIconKind.Battery && h.KeyNum.Length > 0 && !h.NiNum.Visible)
		{
			h.NiNum.Visible = true;
			_pinScheduled = false;
		}
		if (slot.Kind != TrayIconKind.Battery && (h.NiNum.Visible || h.HicoNum != IntPtr.Zero))
		{
			ReleaseNumIcon(h);
		}
	}

	private static TrayMetricValue Get(Dictionary<TrayMetric, TrayMetricValue> values, TrayMetric m)
	{
		if (m == TrayMetric.None)
		{
			return null;
		}
		if (!values.TryGetValue(m, out var value) || value == null)
		{
			return TrayMetricValue.Missing(m);
		}
		return value;
	}

	private void ReAddVisibleIcons()
	{
		if (_disposed)
		{
			return;
		}
		try
		{
			Host[] hosts = _hosts;
			foreach (Host host in hosts)
			{
				if (host == null)
				{
					continue;
				}
				NotifyIcon[] array = new NotifyIcon[2] { host.Ni, host.NiNum };
				foreach (NotifyIcon notifyIcon in array)
				{
					if (notifyIcon != null && notifyIcon.Visible)
					{
						notifyIcon.Visible = false;
						notifyIcon.Visible = true;
					}
				}
			}
			if (_appNi != null && _appNi.Visible)
			{
				_appNi.Visible = false;
				_appNi.Visible = true;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.ReAdd", ex);
		}
	}

	private void SchedulePin()
	{
		if (_pinScheduled || !AppSettings.TrayAutoPin)
		{
			return;
		}
		_pinScheduled = true;
		Task.Run(async () =>
		{
			_ = 1;
			try
			{
				await Task.Delay(1500).ConfigureAwait(continueOnCapturedContext: false);
				int n = TrayPin.PromoteOwnIcons(force: false);
				await Task.Delay(4500).ConfigureAwait(continueOnCapturedContext: false);
				n += TrayPin.PromoteOwnIcons(force: false);
				if (n > 0)
				{
					_ui.BeginInvoke(new Action(ReAddVisibleIcons));
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("SystemTrayService.Pin", ex);
			}
		});
	}

	private static void SetTrayIcon(NotifyIcon ni, ref nint hico, Bitmap bmp)
	{
		nint hicon = bmp.GetHicon();
		nint num = hico;
		try
		{
			ni.Icon = Icon.FromHandle(hicon);
			hico = hicon;
		}
		catch
		{
			DestroyIcon(hicon);
			throw;
		}
		if (num != IntPtr.Zero)
		{
			DestroyIcon(num);
		}
	}

	private static double WidgetHeightDip()
	{
		double num = AppSettings.BatteryWidgetSize;
		if (TaskbarDock.TryGetThicknessDip(out var dip) && dip > 20.0)
		{
			num = Math.Max(10.0, Math.Min(num, dip * 0.45));
		}
		return num;
	}

	private CustomTrayDockWindow EnsureDock()
	{
		if (_dock != null && _dock.IsDead)
		{
			try
			{
				_dock.Shutdown();
			}
			catch (Exception ex)
			{
				Diag.Silent("SystemTrayService.Catch", ex);
			}
			_dock = null;
			_ui.BeginInvoke(new Action(Apply));
		}
		if (_dock == null)
		{
			_dock = new CustomTrayDockWindow(RestoreMainWindow, ShowMenuAtCursor, OpenTraySettings);
		}
		return _dock;
	}

	private void ShowBatteryWidget(int pct, bool charging, bool light, string tip)
	{
		if (!_disposed)
		{
			EnsureDock().UpdateBattery(pct, charging, light, WidgetHeightDip(), tip);
		}
	}

	private void HideBatteryWidget()
	{
		try
		{
			_dock?.HideBattery();
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.HideWidget", ex);
		}
	}

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint hwnd);

	private void ShowMenuAtCursor()
	{
		try
		{
			if (!_disposed)
			{
				_dock?.ExternalMenu(open: true);
				ToolStripDropDownClosedEventHandler done = null;
				done = (object? s, ToolStripDropDownClosedEventArgs e) =>
				{
					_menu.Closed -= done;
					_dock?.ExternalMenu(open: false);
				};
				_menu.Closed += done;
				_menu.Show(Cursor.Position);
				SetForegroundWindow(_menu.Handle);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.ShowMenuAtCursor", ex);
		}
	}

	private static string FullBatteryInfo(BatterySnapshot b)
	{
		StringBuilder stringBuilder = new StringBuilder();
		try
		{
			CultureInfo invariantCulture = CultureInfo.InvariantCulture;
			if (b.LifeSeconds > 0 && b.Discharging)
			{
				TimeSpan timeSpan = TimeSpan.FromSeconds(b.LifeSeconds);
				stringBuilder.Append('\n').Append(L("Còn lại: ", "Time left: ")).Append((int)timeSpan.TotalHours)
					.Append(L(" giờ ", " h "))
					.Append(timeSpan.Minutes)
					.Append(L(" phút", " min"));
			}
			if (b.RateKnown && b.RateMW > 0)
			{
				stringBuilder.Append('\n').Append(b.Charging ? L("Công suất sạc: ", "Charge rate: ") : L("Công suất xả: ", "Discharge rate: ")).Append(((double)b.RateMW / 1000.0).ToString("0.0", invariantCulture))
					.Append(" W");
			}
			if (b.VoltageMV > 0)
			{
				stringBuilder.Append('\n').Append(L("Điện áp: ", "Voltage: ")).Append(((double)b.VoltageMV / 1000.0).ToString("0.00", invariantCulture))
					.Append(" V");
			}
			if (!b.CapacityRelative && b.DesignedMWh > 0 && b.FullChargedMWh > 0)
			{
				double num = 100.0 * (double)b.FullChargedMWh / (double)b.DesignedMWh;
				stringBuilder.Append('\n').Append(L("Sức khỏe pin: ", "Battery health: ")).Append(num.ToString("0", invariantCulture))
					.Append(" %  (")
					.Append(((double)b.FullChargedMWh / 1000.0).ToString("0.0", invariantCulture))
					.Append(" / ")
					.Append(((double)b.DesignedMWh / 1000.0).ToString("0.0", invariantCulture))
					.Append(" Wh)");
			}
			if (b.CycleCount > 0)
			{
				stringBuilder.Append('\n').Append(L("Số lần sạc: ", "Cycle count: ")).Append(b.CycleCount.ToString(invariantCulture));
			}
			if (!string.IsNullOrWhiteSpace(b.ChemistryText))
			{
				stringBuilder.Append('\n').Append(L("Loại pin: ", "Chemistry: ")).Append(b.ChemistryText);
			}
			if (!string.IsNullOrWhiteSpace(b.DeviceName))
			{
				stringBuilder.Append('\n').Append(b.DeviceName.Trim());
			}
			stringBuilder.Append('\n').Append(L("Chuột phải: cài đặt · lăn chuột: đổi cỡ · nhấp đúp: mở app", "Right-click: settings · wheel: resize · double-click: open app"));
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.Catch", ex);
		}
		return stringBuilder.ToString();
	}

	private static void SetTip(NotifyIcon ni, string text)
	{
		if (text == null)
		{
			text = "";
		}
		if (text.Length > 120)
		{
			text = text.Substring(0, 117) + "...";
		}
		if (ni.Text != text)
		{
			ni.Text = text;
		}
	}

	public void RestoreMainWindow()
	{
		if (_disposed)
		{
			return;
		}
		if (!_ui.CheckAccess())
		{
			_ui.BeginInvoke(new Action(RestoreMainWindow));
			return;
		}
		if (_main == null)
		{
			App.OpenFullAppFromTray();
			return;
		}
		try
		{
			if (!_main.IsVisible)
			{
				_main.Show();
			}
			if (_main.WindowState == WindowState.Minimized)
			{
				_main.WindowState = WindowState.Normal;
			}
			_main.Activate();
			bool topmost = _main.Topmost;
			_main.Topmost = true;
			_main.Topmost = topmost;
			_main.Focus();
			RefreshAppIconVisibility();
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.Restore", ex);
		}
	}

	internal void OpenBatterySaver()
	{
		if (_disposed)
		{
			return;
		}
		if (_main == null)
		{
			App.OpenFullAppFromTray("--open-battery-saver");
			return;
		}
		try
		{
			_ui.BeginInvoke((Action)(() =>
			{
				try
				{
					BatterySaverWindow.Open(_main);
				}
				catch (Exception ex2)
				{
					Diag.Silent("SystemTrayService.OpenBatterySaver", ex2);
				}
			}));
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.OpenBatterySaverInvoke", ex);
		}
	}

	private void OpenTraySettings()
	{
		if (_disposed)
		{
			return;
		}
		if (_main == null)
		{
			App.OpenFullAppFromTray("--open-tray-settings");
			return;
		}
		_ui.BeginInvoke((Action)(() =>
		{
			try
			{
				RestoreMainWindow();
				ToolsWindow.ShowSingle(_main, "Tray");
			}
			catch (Exception ex)
			{
				Diag.Silent("SystemTrayService.OpenSettings", ex);
			}
		}));
	}

	private void ExitApplication()
	{
		ExitRequested = true;
		if (_main == null)
		{
			System.Windows.Application.Current.Shutdown();
			return;
		}
		try
		{
			_main.Close();
		}
		catch (Exception)
		{
			try
			{
				System.Windows.Application.Current.Shutdown();
			}
			catch (Exception ex2)
			{
				Diag.Silent("SystemTrayService.Catch", ex2);
			}
		}
	}

	private void BuildMenu()
	{
		_menu = new ContextMenuStrip
		{
			Font = _menuFont,
			ShowImageMargin = false,
			ShowCheckMargin = true,
			Padding = new Padding(0, 4, 0, 4),
			AutoClose = true
		};
		_miOpen = NewItem();
		_miMaster = NewItem();
		_miCustomize = NewItem();
		_miPin = NewItem();
		_miMin = NewItem();
		_miExit = NewItem();
		_miPresets = NewItem();
		_miSpeed = NewItem();
		_miRefresh = NewItem();
		_miSize = NewItem();
		_miBatStyle = NewItem();
		_miBatSaver = NewItem();
		_miBatReset = NewItem();
		_miNet = NewItem();
		for (int i = 0; i < _miIcons.Length; i++)
		{
			_miIcons[i] = NewItem();
			_miIcons[i].DropDownItems.Add(new ToolStripMenuItem("..."));
			int idx = i;
			_miIcons[i].DropDownOpening += (object? s, EventArgs e) =>
			{
				FillIconMenu(idx);
			};
		}
		ToolStripMenuItem[] array = new ToolStripMenuItem[5] { _miPresets, _miSpeed, _miRefresh, _miSize, _miBatStyle };
		for (int num = 0; num < array.Length; num++)
		{
			array[num].DropDownItems.Add(new ToolStripMenuItem("..."));
		}
		_miPresets.DropDownOpening += (object? s, EventArgs e) =>
		{
			FillPresetMenu();
		};
		_miSpeed.DropDownOpening += (object? s, EventArgs e) =>
		{
			FillChoiceMenu(_miSpeed, AppSettings.TraySpeedBits, (bool v) =>
			{
				AppSettings.TraySpeedBits = v;
			}, (true, L("Mbps - megabit/giây (mặc định, như nhà mạng)", "Mbps - megabits/s (default, like ISPs)")), (false, L("MB/s - megabyte/giây (như trình duyệt tải về)", "MB/s - megabytes/s (like download managers)")));
		};
		_miRefresh.DropDownOpening += (object? s, EventArgs e) =>
		{
			FillChoiceMenu(_miRefresh, AppSettings.TrayRefreshMs, (int v) =>
			{
				AppSettings.TrayRefreshMs = v;
			}, (500, L("0,5 giây - thời gian thực", "0.5 s - real time")), (1000, L("1 giây (mặc định)", "1 s (default)")), (2000, L("2 giây", "2 s")), (3000, L("3 giây", "3 s")), (5000, L("5 giây - tiết kiệm pin", "5 s - saves battery")));
		};
		_miSize.DropDownOpening += (object? s, EventArgs e) =>
		{
			FillChoiceMenu(_miSize, AppSettings.TrayTextSize, (TrayTextSize v) =>
			{
				AppSettings.TrayTextSize = v;
			}, (TrayTextSize.Max, L("Rất lớn (mặc định)", "Maximum (default)")), (TrayTextSize.Large, L("Lớn", "Large")), (TrayTextSize.Normal, L("Thường", "Normal")));
		};
		_miBatStyle.DropDownOpening += (object? s, EventArgs e) =>
		{
			FillChoiceMenu(_miBatStyle, AppSettings.TrayBatteryStyle, (TrayBatteryStyle v) =>
			{
				AppSettings.TrayBatteryStyle = v;
			}, (TrayBatteryStyle.Windows, L("Pin kiểu Windows + số % LÀ MỘT KHỐI, dính sát nút ^ (mặc định)", "Windows-style battery + % as ONE unit, docked next to the ^ button (default)")), (TrayBatteryStyle.Block, L("Khối màu số to (kiểu cũ)", "Colour block, big number (classic)")));
		};
		_miOpen.Click += (object? s, EventArgs e) =>
		{
			RestoreMainWindow();
		};
		_miMaster.Click += (object? s, EventArgs e) =>
		{
			AppSettings.TrayEnabled = !AppSettings.TrayEnabled;
		};
		_miCustomize.Click += (object? s, EventArgs e) =>
		{
			OpenTraySettings();
		};
		_miPin.Click += (object? s, EventArgs e) =>
		{
			Task.Run(() => PinNow());
		};
		_miMin.Click += (object? s, EventArgs e) =>
		{
			AppSettings.MinimizeToTray = !AppSettings.MinimizeToTray;
		};
		_miBatSaver.Click += (object? s, EventArgs e) =>
		{
			OpenBatterySaver();
		};
		_miBatReset.Click += (object? s, EventArgs e) =>
		{
			_dock?.Redock();
		};
		_miNet.Click += (object? s, EventArgs e) =>
		{
			AppSettings.NetWidgetEnabled = !AppSettings.NetWidgetEnabled;
		};
		_miExit.Click += (object? s, EventArgs e) =>
		{
			ExitApplication();
		};
		_menu.Items.Add(_miOpen);
		_menu.Items.Add(new ToolStripSeparator());
		_menu.Items.Add(_miMaster);
		array = _miIcons;
		foreach (ToolStripMenuItem value in array)
		{
			_menu.Items.Add(value);
		}
		_menu.Items.Add(new ToolStripSeparator());
		_menu.Items.Add(_miPresets);
		_menu.Items.Add(_miSpeed);
		_menu.Items.Add(_miRefresh);
		_menu.Items.Add(_miSize);
		_menu.Items.Add(_miBatStyle);
		_menu.Items.Add(_miBatSaver);
		_menu.Items.Add(_miBatReset);
		_menu.Items.Add(_miNet);
		_menu.Items.Add(new ToolStripSeparator());
		_menu.Items.Add(_miCustomize);
		_menu.Items.Add(_miPin);
		_menu.Items.Add(_miMin);
		_menu.Items.Add(new ToolStripSeparator());
		_menu.Items.Add(_miExit);
		_menu.Opening += (object? s, CancelEventArgs e) =>
		{
			try
			{
				_menuRenderer = new Win11MenuRenderer(ThemeManager.IsDark);
				_miOpen.Text = LanguageManager.T("tray.open");
				_miMaster.Text = L("Hiện biểu tượng ở khay hệ thống", "Show tray icons");
				_miMaster.Checked = AppSettings.TrayEnabled;
				for (int j = 0; j < _miIcons.Length; j++)
				{
					TrayIconSlot trayIcon = AppSettings.GetTrayIcon(j);
					_miIcons[j].Text = "Icon " + (j + 1).ToString(CultureInfo.InvariantCulture) + ":  " + TrayMetricReader.KindLabel(trayIcon.Kind) + " · " + TrayMetricReader.Describe(trayIcon);
					_miIcons[j].Checked = trayIcon.Enabled;
					_miIcons[j].Enabled = AppSettings.TrayEnabled;
				}
				_miPresets.Text = L("Mẫu hiển thị có sẵn", "Display presets");
				_miSpeed.Text = L("Đơn vị tốc độ mạng: ", "Network speed unit: ") + (AppSettings.TraySpeedBits ? "Mbps" : "MB/s");
				_miRefresh.Text = L("Cập nhật mỗi: ", "Refresh every: ") + RefreshLabel(AppSettings.TrayRefreshMs);
				_miSize.Text = L("Cỡ số trên biểu tượng", "Icon number size");
				_miBatStyle.Text = L("Kiểu biểu tượng pin", "Battery icon style");
				_miBatSaver.Text = L("⚡ Tiết kiệm pin & Bảo vệ pin (Tắt Turbo Boost, Báo pin yếu)...", "⚡ Battery Saver & Protection (Disable Turbo Boost, Low-battery alert)...");
				_miBatReset.Text = L("Gắn lại khung pin / mạng sát nút ^ (khay hệ thống)", "Re-dock battery / network block next to the ^ tray button");
				_miBatReset.Visible = _dock != null && _dock.HasActiveItems;
				_miNet.Text = L("Hiện tốc độ mạng ↑ / ↓ trên thanh tác vụ", "Show network speed ↑ / ↓ on the taskbar");
				_miNet.Checked = AppSettings.NetWidgetEnabled;
				_miCustomize.Text = L("Tùy biến khay hệ thống (ảnh riêng, xuất / nhập thiết kế)...", "Customize tray (own images, export / import design)...");
				_miPin.Text = L("Ghim biểu tượng ra thanh tác vụ (Windows 11)", "Pin icons to the taskbar (Windows 11)");
				_miPin.Visible = TrayPin.Supported;
				_miMin.Text = LanguageManager.T("set.tray.min");
				_miMin.Checked = AppSettings.MinimizeToTray;
				_miExit.Text = LanguageManager.T("tray.exit");
				_miOpen.Font = new Font(_menuFont, System.Drawing.FontStyle.Bold);
				_menu.Renderer = _menuRenderer;
			}
			catch (Exception ex)
			{
				Diag.Silent("SystemTrayService.MenuOpening", ex);
			}
		};
		_menu.Opened += (object? s, EventArgs e) =>
		{
			RoundCorners(_menu);
		};
		_menu.Closed += (object? s, ToolStripDropDownClosedEventArgs e) =>
		{
			try
			{
				Font font = _miOpen.Font;
				_miOpen.Font = _menuFont;
				if (font != _menuFont)
				{
					font.Dispose();
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("SystemTrayService.Catch", ex);
			}
		};
	}

	private static string RefreshLabel(int ms)
	{
		if (ms >= 1000)
		{
			return (ms / 1000).ToString(CultureInfo.InvariantCulture) + L(" giây", " s");
		}
		return L("0,5 giây", "0.5 s");
	}

	private static void RoundCorners(ToolStripDropDown dd)
	{
		try
		{
			int value = 2;
			DwmSetWindowAttribute(dd.Handle, 33, ref value, 4);
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.Catch", ex);
		}
	}

	private void PrepareSub(ToolStripMenuItem parent)
	{
		List<ToolStripItem> list = parent.DropDownItems.Cast<ToolStripItem>().ToList();
		parent.DropDownItems.Clear();
		foreach (ToolStripItem item in list)
		{
			try
			{
				item.Dispose();
			}
			catch (Exception ex)
			{
				Diag.Silent("SystemTrayService.Catch", ex);
			}
		}
		ToolStripDropDownMenu dd = parent.DropDown as ToolStripDropDownMenu;
		if (dd == null)
		{
			return;
		}
		dd.ShowImageMargin = false;
		dd.ShowCheckMargin = true;
		dd.Font = _menuFont;
		if (_menuRenderer != null)
		{
			dd.Renderer = _menuRenderer;
		}
		if (dd.Tag == null)
		{
			dd.Tag = "r";
			dd.Opened += (object? s, EventArgs e) =>
			{
				RoundCorners(dd);
			};
		}
	}

	private ToolStripMenuItem SubItem(string text, bool check, Action onClick)
	{
		ToolStripMenuItem toolStripMenuItem = new ToolStripMenuItem(text)
		{
			Checked = check,
			Padding = new Padding(2, 4, 2, 4)
		};
		if (onClick != null)
		{
			toolStripMenuItem.Click += (object? s, EventArgs e) =>
			{
				try
				{
					onClick();
				}
				catch (Exception ex)
				{
					Diag.Silent("SystemTrayService.MenuClick", ex);
				}
			};
		}
		return toolStripMenuItem;
	}

	private void FillChoiceMenu<T>(ToolStripMenuItem parent, T current, Action<T> set, params (T Value, string Text)[] items)
	{
		try
		{
			PrepareSub(parent);
			for (int i = 0; i < items.Length; i++)
			{
				(T, string) tuple = items[i];
				var (v, _) = tuple;
				parent.DropDownItems.Add(SubItem(tuple.Item2, object.Equals(v, current), () =>
				{
					set(v);
				}));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.FillChoice", ex);
		}
	}

	private void FillPresetMenu()
	{
		try
		{
			PrepareSub(_miPresets);
			TrayPreset[] array = (TrayPreset[])Enum.GetValues(typeof(TrayPreset));
			foreach (TrayPreset trayPreset in array)
			{
				TrayPreset pp = trayPreset;
				_miPresets.DropDownItems.Add(SubItem(TrayMetricReader.PresetLabel(trayPreset), check: false, () =>
				{
					AppSettings.ApplyTrayPreset(pp);
				}));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.FillPresets", ex);
		}
	}

	private void FillIconMenu(int idx)
	{
		try
		{
			ToolStripMenuItem toolStripMenuItem = _miIcons[idx];
			PrepareSub(toolStripMenuItem);
			TrayIconSlot trayIcon = AppSettings.GetTrayIcon(idx);
			toolStripMenuItem.DropDownItems.Add(SubItem(L("Hiện biểu tượng này", "Show this icon"), trayIcon.Enabled, () =>
			{
				TrayIconSlot trayIcon2 = AppSettings.GetTrayIcon(idx);
				trayIcon2.Enabled = !trayIcon2.Enabled;
				if (trayIcon2.Enabled && !AppSettings.TrayEnabled)
				{
					AppSettings.TrayEnabled = true;
				}
				AppSettings.SetTrayIcon(idx, trayIcon2);
			}));
			toolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
			ToolStripMenuItem toolStripMenuItem2 = SubItem(L("Kiểu: ", "Style: ") + TrayMetricReader.KindLabel(trayIcon.Kind), check: false, null);
			PrepareSub(toolStripMenuItem2);
			TrayIconKind[] kindOrder = TrayMetricReader.KindOrder;
			foreach (TrayIconKind trayIconKind in kindOrder)
			{
				TrayIconKind kk = trayIconKind;
				toolStripMenuItem2.DropDownItems.Add(SubItem(TrayMetricReader.KindLabel(trayIconKind), trayIconKind == trayIcon.Kind, () =>
				{
					if (kk == TrayIconKind.Custom && string.IsNullOrEmpty(AppSettings.GetTrayIcon(idx).CustomImage))
					{
						OpenTraySettings();
					}
					else
					{
						TrayIconSlot trayIcon2 = AppSettings.GetTrayIcon(idx);
						trayIcon2.Kind = kk;
						trayIcon2.Enabled = true;
						if (kk == TrayIconKind.Battery)
						{
							trayIcon2.Metric1 = TrayMetric.BatteryPercent;
						}
						if (trayIcon2.HasMetric2 && (trayIcon2.Metric2 == TrayMetric.None || trayIcon2.Metric2 == trayIcon2.Metric1))
						{
							trayIcon2.Metric2 = TrayMetricReader.DefaultPartner(trayIcon2.Metric1);
						}
						AppSettings.SetTrayIcon(idx, trayIcon2);
					}
				}));
			}
			toolStripMenuItem.DropDownItems.Add(toolStripMenuItem2);
			if (trayIcon.Kind != TrayIconKind.Battery)
			{
				toolStripMenuItem.DropDownItems.Add(MetricMenu(idx, second: false, trayIcon));
				if (trayIcon.HasMetric2)
				{
					toolStripMenuItem.DropDownItems.Add(MetricMenu(idx, second: true, trayIcon));
				}
			}
			else
			{
				toolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
				toolStripMenuItem.DropDownItems.Add(SubItem(L("⚡ Tiết kiệm pin & Bảo vệ pin...", "⚡ Battery Saver & Protection..."), check: false, () =>
				{
					OpenBatterySaver();
				}));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SystemTrayService.FillIconMenu", ex);
		}
	}

	private ToolStripMenuItem MetricMenu(int idx, bool second, TrayIconSlot slot)
	{
		TrayMetric trayMetric = (second ? slot.Metric2 : slot.Metric1);
		string text;
		if (second)
		{
			text = L("Thông số 2: ", "Value 2: ");
		}
		else
		{
			text = (slot.HasMetric2 ? L("Thông số 1: ", "Value 1: ") : L("Thông số: ", "Value: "));
		}
		ToolStripMenuItem toolStripMenuItem = SubItem(text + TrayMetricReader.Label(trayMetric), check: false, null);
		PrepareSub(toolStripMenuItem);
		TrayMetric[] metricOrder = TrayMetricReader.MetricOrder;
		foreach (TrayMetric trayMetric2 in metricOrder)
		{
			TrayMetric mm = trayMetric2;
			toolStripMenuItem.DropDownItems.Add(SubItem(TrayMetricReader.Label(trayMetric2), trayMetric2 == trayMetric, () =>
			{
				TrayIconSlot trayIcon = AppSettings.GetTrayIcon(idx);
				if (second)
				{
					trayIcon.Metric2 = mm;
				}
				else
				{
					trayIcon.Metric1 = mm;
				}
				trayIcon.Enabled = true;
				AppSettings.SetTrayIcon(idx, trayIcon);
			}));
		}
		return toolStripMenuItem;
	}

	private static ToolStripMenuItem NewItem()
	{
		return new ToolStripMenuItem
		{
			Padding = new Padding(2, 5, 2, 5)
		};
	}
}
