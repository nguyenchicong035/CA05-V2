using System;
using System.CodeDom.Compiler;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using SysInfoWpf.Services.Licensing;

namespace SysInfoWpf.Services;

internal sealed partial class CustomTrayDockWindow : Window, IComponentConnector
{
	private struct MONITORINFO
	{
		public int cbSize;

		public TaskbarDock.RECT rcMonitor;

		public TaskbarDock.RECT rcWork;

		public int dwFlags;
	}

	private struct POINT
	{
		public int X;

		public int Y;
	}

	private delegate void WinEventProc(nint hook, uint ev, nint hwnd, int idObj, int idChild, uint tid, uint time);

	private struct WINDOWPOS
	{
		public nint hwnd;

		public nint hwndInsertAfter;

		public int x;

		public int y;

		public int cx;

		public int cy;

		public uint flags;
	}

	private const int WM_NCDESTROY = 130;

	private const int GWL_EXSTYLE = -20;

	private const int WS_EX_TOPMOST = 8;

	private const int WS_EX_TOOLWINDOW = 128;

	private const int WS_EX_NOACTIVATE = 134217728;

	private const int WM_SETTINGCHANGE = 26;

	private const int WM_DISPLAYCHANGE = 126;

	private const int WM_DPICHANGED = 736;

	private const int WM_MOUSEACTIVATE = 33;

	private const int WM_WINDOWPOSCHANGING = 70;

	private const int MA_NOACTIVATE = 3;

	private const uint GW_HWNDPREV = 3u;

	private const uint EVENT_SYSTEM_FOREGROUND = 3u;

	private const uint WINEVENT_OUTOFCONTEXT = 0u;

	private static readonly nint HWND_TOPMOST = new IntPtr(-1);

	private const uint SWP_NOSIZE = 1u;

	private const uint SWP_NOMOVE = 2u;

	private const uint SWP_NOZORDER = 4u;

	private const uint SWP_NOACTIVATE = 16u;

	private const uint SWP_SHOWWINDOW = 64u;

	private const uint SWP_HIDEWINDOW = 128u;

	private const uint SWP_NOOWNERZORDER = 512u;

	private readonly Action _onOpen;

	private readonly Action _onMenu;

	private readonly Action _onSettings;

	private readonly DispatcherTimer _timer;

	private readonly NetSpeedMeter _meter = new NetSpeedMeter();

	private readonly ContextMenu _batCtx = new ContextMenu();

	private readonly ContextMenu _netCtx = new ContextMenu();

	private nint _hwnd = IntPtr.Zero;

	private HwndSource _src;

	private uint _taskbarCreatedMsg;

	private bool _batWanted;

	private bool _netWanted;

	private bool _hiddenByFullscreen;

	private bool _hiddenByTaskbar;

	private bool _disposed;

	private bool _shown;

	private bool _owned;

	private readonly bool _childMode;

	private nint _parent = IntPtr.Zero;

	private int _attachTries;

	private bool _dead;

	private bool _wpfShown;

	private int _fullCount;

	private int _noTaskbarCount;

	private const int HideDebounceTicks = 3;

	private nint _fgHook = IntPtr.Zero;

	private WinEventProc _fgProc;

	private DispatcherTimer _burst;

	private long _burstUntil;

	private long _netAt;

	private long _lightAt;

	private bool _light = true;

	private int _pct = -1;

	private bool _charging;

	private double _batHeight = 14.0;

	private string _upText = "↑: 0 B/s";

	private string _downText = "↓: 0 B/s";

	private bool _menuOpen;

	private DispatcherTimer _menuWatch;

	private readonly Dictionary<string, TrayMetricBadge> _metricBadges = new Dictionary<string, TrayMetricBadge>();

	private readonly Dictionary<string, (string Value, int Level)> _metricVals = new Dictionary<string, (string, int)>();

	private List<string> _metricKeys = new List<string>();

	private readonly TrayMetricReader _reader = new TrayMetricReader();

	private long _metricAt;

	private string _orderTrayDock;

	private bool _orderBat;

	private bool _orderNet;

	private bool _orderApplied;

	private int _drop;

	private int _orderDrop;

	private List<FrameworkElement> _wanted = new List<FrameworkElement>();

	private readonly Dictionary<FrameworkElement, double> _itemDip = new Dictionary<FrameworkElement, double>();

	private int _metricVer;

	private int _orderMetricVer;

	private string _netTipUp;

	private string _netTipDown;

	private string _netTipAdapters;

	private string _netTipDbg;

	private bool _netTipEn;

	private readonly Dictionary<string, (string Tip, bool En, string Dbg)> _metricTipKeys = new Dictionary<string, (string, bool, string)>();

	private DateTime _lunarDay = DateTime.MinValue;

	private bool _lunarEn;

	private LunarTrayFormat _lunarFmt;

	private (DateTime At, bool En, bool On) _wxKey;

	private DateTime _wxPoke = DateTime.MinValue;

	private int _wxAqi = -1;

	private static readonly string NL = "\n";

	private Popup _lunarCard;

	private DispatcherTimer _lunarHover;

	private int _lunarAway;

	private bool _onLeft;

	private int _edgePosted;

	private long _slowLogAt;

	private long _rpSum;

	private string _rpLast = "";

	private int _netBusy;

	private static bool En => LanguageManager.IsEnglish;

	public bool IsDead => _dead;

	public bool HasActiveItems
	{
		get
		{
			if (!_batWanted && !_netWanted)
			{
				return _metricKeys.Count > 0;
			}
			return true;
		}
	}

	public bool IsShown
	{
		get
		{
			if (HasActiveItems && !_hiddenByFullscreen && !_hiddenByTaskbar)
			{
				return _shown;
			}
			return false;
		}
	}

	public string DebugInfo => TaskbarDock.LastDebug;

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetWindowRect(nint hWnd, out TaskbarDock.RECT rect);

	[DllImport("user32.dll")]
	private static extern int GetWindowLong(nint hWnd, int index);

	[DllImport("user32.dll")]
	private static extern int SetWindowLong(nint hWnd, int index, int value);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern uint RegisterWindowMessage(string name);

	[DllImport("shell32.dll")]
	private static extern int SHQueryUserNotificationState(out int state);

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern nint MonitorFromWindow(nint hwnd, uint flags);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetMonitorInfo(nint hMon, ref MONITORINFO mi);

	[DllImport("user32.dll")]
	private static extern nint GetWindow(nint hWnd, uint cmd);

	[DllImport("user32.dll")]
	private static extern nint SetWinEventHook(uint evMin, uint evMax, nint hmod, WinEventProc proc, uint pid, uint tid, uint flags);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool UnhookWinEvent(nint hook);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern nint FindWindow(string cls, string name);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint SetParent(nint child, nint newParent);

	[DllImport("user32.dll")]
	private static extern nint GetParent(nint hWnd);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool ClientToScreen(nint hWnd, ref POINT pt);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsWindow(nint hWnd);

	private void OnMenuOpened(ContextMenu cm)
	{
		_menuOpen = true;
		foreach (FrameworkElement item in AllBadges())
		{
			if (item.ToolTip is ToolTip toolTip)
			{
				toolTip.IsOpen = false;
			}
		}
		try
		{
			WatchOutsideClick(cm);
		}
		catch (Exception ex)
		{
			Diag.Silent("CustomTrayDockWindow.MenuWatch", ex);
		}
	}

	private void WatchOutsideClick(ContextMenu cm)
	{
		_menuWatch?.Stop();
		bool wasDown = AnyMouseDown();
		DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Input)
		{
			Interval = TimeSpan.FromMilliseconds(40L)
		};
		t.Tick += (object? s, EventArgs e) =>
		{
			if (!cm.IsOpen || _disposed)
			{
				t.Stop();
			}
			else
			{
				bool flag = AnyMouseDown();
				if (flag && !wasDown && !CursorOverOwnWindow())
				{
					cm.IsOpen = false;
				}
				wasDown = flag;
			}
		};
		_menuWatch = t;
		t.Start();
	}

	private static bool AnyMouseDown()
	{
		if ((GetAsyncKeyState(1) & 0x8000) == 0 && (GetAsyncKeyState(2) & 0x8000) == 0)
		{
			return (GetAsyncKeyState(4) & 0x8000) != 0;
		}
		return true;
	}

	private static bool CursorOverOwnWindow()
	{
		if (!GetCursorPos(out var p))
		{
			return true;
		}
		nint num = WindowFromPoint(p);
		if (num == IntPtr.Zero)
		{
			return false;
		}
		GetWindowThreadProcessId(num, out var pid);
		return pid == (uint)Environment.ProcessId;
	}

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int vKey);

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out POINT p);

	[DllImport("user32.dll")]
	private static extern nint WindowFromPoint(POINT p);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);

	private static void MenuAbove(FrameworkElement owner)
	{
		SetMenuSide(owner);
		owner.ContextMenuOpening += (object s, ContextMenuEventArgs e) =>
		{
			SetMenuSide(owner);
		};
	}

	private static PlacementMode InwardPlacement()
	{
		return TaskbarDock.GetEdge() switch
		{
			TaskbarEdge.Top => PlacementMode.Bottom, 
			TaskbarEdge.Left => PlacementMode.Right, 
			TaskbarEdge.Right => PlacementMode.Left, 
			_ => PlacementMode.Top, 
		};
	}

	private static void SetMenuSide(FrameworkElement owner)
	{
		PlacementMode placementMode = InwardPlacement();
		ContextMenuService.SetPlacement(owner, placementMode);
		bool flag = placementMode == PlacementMode.Top || placementMode == PlacementMode.Bottom;
		ContextMenuService.SetVerticalOffset(owner, (placementMode == PlacementMode.Top) ? (-8) : (flag ? 8 : 0));
		ContextMenuService.SetHorizontalOffset(owner, (placementMode == PlacementMode.Left) ? (-8) : ((!flag) ? 8 : 0));
	}

	public void ExternalMenu(bool open)
	{
		_menuOpen = open;
		if (!open)
		{
			return;
		}
		foreach (FrameworkElement item in AllBadges())
		{
			if (item.ToolTip is ToolTip toolTip)
			{
				toolTip.IsOpen = false;
			}
		}
		CloseLunarCard();
	}

	private IEnumerable<FrameworkElement> AllBadges()
	{
		yield return BatBadge;
		yield return NetBadge;
		foreach (TrayMetricBadge value in _metricBadges.Values)
		{
			yield return value;
		}
	}

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint hwnd);

	private static string T(string vi, string en)
	{
		if (!En)
		{
			return vi;
		}
		return en;
	}

	public CustomTrayDockWindow(Action onOpen, Action onMenu, Action onSettings)
	{
		_onOpen = onOpen;
		_onMenu = onMenu;
		_onSettings = onSettings;
		InitializeComponent();
		BatBadge.ContextMenu = _batCtx;
		MenuAbove(BatBadge);
		MenuAbove(NetBadge);
		BatBadge.ContextMenuOpening += (object s, ContextMenuEventArgs e) =>
		{
			CloseLunarCard();
			BuildBatteryMenu();
		};
		NetBadge.ContextMenu = _netCtx;
		NetBadge.ContextMenuOpening += (object s, ContextMenuEventArgs e) =>
		{
			CloseLunarCard();
			BuildNetMenu();
		};
		BatBadge.ToolTipOpening += (object s, ToolTipEventArgs e) =>
		{
			if (_menuOpen)
			{
				e.Handled = true;
			}
		};
		NetBadge.ToolTipOpening += (object s, ToolTipEventArgs e) =>
		{
			if (_menuOpen)
			{
				e.Handled = true;
			}
		};
		ContextMenu[] array = new ContextMenu[2] { _batCtx, _netCtx };
		foreach (ContextMenu obj in array)
		{
			obj.Opened += (object s, RoutedEventArgs e) =>
			{
				OnMenuOpened((ContextMenu)s);
			};
			obj.Closed += (object s, RoutedEventArgs e) =>
			{
				_menuOpen = false;
			};
		}
		BatBadge.MouseWheel += (object s, MouseWheelEventArgs e) =>
		{
			AppSettings.BatteryWidgetSize += ((e.Delta > 0) ? 2 : (-2));
			e.Handled = true;
		};
		NetBadge.MouseWheel += (object s, MouseWheelEventArgs e) =>
		{
			AppSettings.NetWidgetSize += ((e.Delta > 0) ? 1 : (-1));
			e.Handled = true;
		};
		Root.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			if (e.ClickCount >= 2)
			{
				try
				{
					_onOpen?.Invoke();
				}
				catch (Exception ex)
				{
					Diag.Silent("CustomTrayDockWindow.Catch", ex);
				}
				e.Handled = true;
			}
		};
		_timer = new DispatcherTimer(DispatcherPriority.Normal)
		{
			Interval = TimeSpan.FromMilliseconds(300L)
		};
		_timer.Tick += (object? s, EventArgs e) =>
		{
			Tick();
		};
		TaskbarDock.AppEdgeChanged += OnAppEdgeChanged;
		SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			if (_disposed)
			{
				return;
			}
			try
			{
				Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Reposition));
			}
			catch (Exception ex)
			{
				Diag.Silent("CustomTrayDockWindow.Catch", ex);
			}
		};
	}

	public void UpdateBattery(int percent, bool charging, bool lightTaskbar, double heightDip, string tip)
	{
		if (!_disposed)
		{
			_pct = percent;
			_charging = charging;
			_light = lightTaskbar;
			_batHeight = heightDip;
			_batWanted = true;
			SetBatteryTip(tip);
			EnsureHandle();
			StartTimer();
			Reposition();
		}
	}

	public void SetBatteryTip(string tip)
	{
		string toolTip = (string.IsNullOrEmpty(tip) ? null : (tip + DebugSuffix()));
		BatBadge.ToolTip = toolTip;
	}

	private static string DebugSuffix()
	{
		return "";
	}

	public void HideBattery()
	{
		if (_batWanted)
		{
			_batWanted = false;
			AfterToggle();
		}
	}

	public void ShowNet()
	{
		if (!_disposed)
		{
			if (!_netWanted)
			{
				_netWanted = true;
				_meter.Sample();
				_netAt = 0L;
			}
			EnsureHandle();
			StartTimer();
			Tick();
		}
	}

	public void HideNet()
	{
		if (_netWanted)
		{
			_netWanted = false;
			AfterToggle();
		}
	}

	private static string DebugKey()
	{
		return null;
	}

	private static (string Label, string Widest, bool Temp) MetricInfo(string key)
	{
		return key switch
		{
			"CpuTemp" => (Label: "CPU", Widest: "100°C", Temp: true), 
			"DiskTemp" => (Label: LanguageManager.IsEnglish ? "DISK" : "Ổ CỨNG", Widest: "100°C", Temp: true), 
			"GpuTemp" => (Label: "GPU", Widest: "100°C", Temp: true), 
			"CpuLoad" => (Label: "CPU", Widest: "100%", Temp: false), 
			"RamUsage" => (Label: "RAM", Widest: "100%", Temp: false), 
			"LunarDate" => (Label: LanguageManager.IsEnglish ? "Lunar" : "Âm lịch", Widest: "30/12", Temp: false), 
			"Weather" => (Label: "AQI 500", Widest: "-10°C", Temp: false), 
			_ => (Label: key, Widest: "100", Temp: false), 
		};
	}

	public void SetMetrics(IEnumerable<string> keys)
	{
		if (_disposed)
		{
			return;
		}
		List<string> list = (keys ?? Enumerable.Empty<string>()).Distinct().ToList();
		bool flag = !list.SequenceEqual(_metricKeys);
		_metricKeys = list;
		if (flag)
		{
			_metricVer++;
		}
		foreach (string item in list)
		{
			if (_metricBadges.ContainsKey(item))
			{
				continue;
			}
			(string, string, bool) tuple = MetricInfo(item);
			TrayMetricBadge b = new TrayMetricBadge(tuple.Item1, tuple.Item2)
			{
				VerticalAlignment = VerticalAlignment.Center,
				Visibility = Visibility.Collapsed,
				ContextMenu = _netCtx
			};
			ToolTipService.SetPlacement(b, PlacementMode.Top);
			MenuAbove(b);
			ToolTipService.SetInitialShowDelay(b, 200);
			ToolTipService.SetShowDuration(b, 30000);
			b.ContextMenuOpening += (object s, ContextMenuEventArgs e) =>
			{
				CloseLunarCard();
				BuildNetMenu();
			};
			b.ToolTipOpening += (object s, ToolTipEventArgs e) =>
			{
				if (_menuOpen)
				{
					e.Handled = true;
				}
			};
			b.MouseWheel += (object s, MouseWheelEventArgs e) =>
			{
				AppSettings.NetWidgetSize += ((e.Delta > 0) ? 1 : (-1));
				e.Handled = true;
			};
			if (item == "LunarDate" || item == "Weather")
			{
				b.Cursor = Cursors.Hand;
				LunarCalendarWindow.PrewarmSoon();
				b.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
				{
					try
					{
						LunarCalendarWindow.Toggle(b);
					}
					catch (Exception ex)
					{
						Diag.Silent("CustomTrayDockWindow.Lunar", ex);
					}
					e.Handled = true;
				};
			}
			_metricBadges[item] = b;
			Stack.Children.Add(b);
		}
		if (list.Count == 0)
		{
			if (flag)
			{
				AfterToggle();
			}
			return;
		}
		if (flag)
		{
			_metricAt = 0L;
		}
		EnsureHandle();
		StartTimer();
		Tick();
	}

	private void SampleMetrics()
	{
		foreach (string metricKey in _metricKeys)
		{
			try
			{
				if (!Enum.TryParse<TrayMetric>(metricKey, out var result))
				{
					continue;
				}
				TrayMetricValue trayMetricValue;
				switch (result)
				{
				case TrayMetric.LunarDate:
					SampleLunar();
					continue;
				case TrayMetric.Weather:
					SampleWeather();
					continue;
				default:
					trayMetricValue = _reader.Read(result);
					break;
				case TrayMetric.GpuTemp:
					trayMetricValue = TrayMetricReader.ReadGpuTemp();
					break;
				}
				TrayMetricValue trayMetricValue2 = trayMetricValue;
				(string, string, bool) tuple = MetricInfo(metricKey);
				string item = ((trayMetricValue2 == null || double.IsNaN(trayMetricValue2.Raw)) ? "--" : (Math.Round(trayMetricValue2.Raw).ToString("0", CultureInfo.InvariantCulture) + (tuple.Item3 ? "°C" : "%")));
				if (result == TrayMetric.GpuTemp && trayMetricValue2 != null && trayMetricValue2.Short == "zz")
				{
					item = T("Ngủ", "Sleep");
				}
				_metricVals[metricKey] = (item, trayMetricValue2?.Level ?? (-1));
				(string, bool, string) tuple2 = (trayMetricValue2?.Tip ?? metricKey, En, DebugKey());
				if (_metricBadges.TryGetValue(metricKey, out var value))
				{
					if (!_metricTipKeys.TryGetValue(metricKey, out (string, bool, string) value2))
					{
						goto IL_0189;
					}
					(string, bool, string) tuple3 = value2;
					(string, bool, string) tuple4 = tuple2;
					if (!(tuple3.Item1 == tuple4.Item1) || tuple3.Item2 != tuple4.Item2 || !(tuple3.Item3 == tuple4.Item3))
					{
						goto IL_0189;
					}
				}
				continue;
				IL_0189:
				_metricTipKeys[metricKey] = tuple2;
				value.ToolTip = (trayMetricValue2?.Tip ?? metricKey) + "\n" + T("Nhấp đúp: mở app · chuột phải: menu · lăn chuột: to / nhỏ", "Double-click: open app · right-click: menu · wheel: size") + DebugSuffix();
			}
			catch (Exception ex)
			{
				Diag.Silent("CustomTrayDockWindow.Metric." + metricKey, ex);
			}
		}
	}

	private void SampleLunar()
	{
		DateTime today = DateTime.Today;
		bool en = En;
		LunarTrayFormat trayLunarFormat = AppSettings.TrayLunarFormat;
		if (!(today == _lunarDay) || en != _lunarEn || trayLunarFormat != _lunarFmt || !_metricVals.ContainsKey("LunarDate"))
		{
			_lunarDay = today;
			_lunarEn = en;
			_lunarFmt = trayLunarFormat;
			LunarDate l = VietLunarCalendar.ToLunar(today);
			bool flag = VietLunarCalendar.IsNewOrFullMoonDay(l) || VietLunarCalendar.Holidays(today, l).Count > 0;
			(string, string) tuple = VietLunarCalendar.TrayLines(l, trayLunarFormat, en);
			_metricVals["LunarDate"] = (tuple.Item1 + "\n" + tuple.Item2, flag ? 1 : (-1));
			if (_metricBadges.TryGetValue("LunarDate", out var value))
			{
				LunarCardFor(value).Child = LunarCalendarWindow.DayCard(today, T("Bấm: xem lịch tháng · nhấp đúp: mở app · chuột phải: menu", "Click: month calendar · double-click: open app · right-click: menu"));
			}
			LunarCalendarWindow.DayChanged();
		}
	}

	private void SampleWeather()
	{
		LunarWeatherFile state = LunarWeatherService.State;
		DateTime now = DateTime.Now;
		if (state.Enabled && now - _wxPoke > TimeSpan.FromMinutes(5L))
		{
			_wxPoke = now;
			LunarWeatherService.RefreshAsync();
		}
		LunarWeatherData lunarWeatherData = (state.Enabled ? state.Cache : null);
		bool en = En;
		(DateTime, bool, bool) tuple = (lunarWeatherData?.FetchedAt ?? DateTime.MinValue, en, state.Enabled);
		(DateTime, bool, bool) tuple2 = tuple;
		(DateTime, bool, bool) wxKey = _wxKey;
		if (tuple2.Item1 == wxKey.Item1 && tuple2.Item2 == wxKey.Item2 && tuple2.Item3 == wxKey.Item3 && _metricVals.ContainsKey("Weather"))
		{
			return;
		}
		_wxKey = tuple;
		bool num = lunarWeatherData != null && !double.IsNaN(lunarWeatherData.Temp);
		bool flag = lunarWeatherData != null && lunarWeatherData.Aqi >= 0;
		string text = (num ? Math.Round(lunarWeatherData.Temp).ToString("0", CultureInfo.InvariantCulture) : "--");
		string text2 = (flag ? lunarWeatherData.Aqi.ToString(CultureInfo.InvariantCulture) : "--");
		_wxAqi = (flag ? lunarWeatherData.Aqi : (-1));
		_metricVals["Weather"] = (text + "°C" + NL + "AQI " + text2, -1);
		if (!_metricBadges.TryGetValue("Weather", out var value))
		{
			return;
		}
		string text3;
		if (!state.Enabled)
		{
			text3 = T("Thời tiết đang tắt (bật lại trong lịch âm: bấm vào ô)", "Weather is off (turn it on in the lunar calendar: click the cell)");
		}
		else if (lunarWeatherData == null)
		{
			text3 = T("Đang tải thời tiết…", "Loading weather…");
		}
		else
		{
			string item = LunarWeatherLogic.Describe(lunarWeatherData.Code, en).Text;
			string text4 = LunarWeatherLogic.AqiLevel(lunarWeatherData.Aqi, en);
			string text5;
			if (!LunarWeatherService.UsingGps || string.IsNullOrEmpty(state.GpsPlace))
			{
				LunarWeatherLogic.Province current = LunarWeatherService.Current;
				if ((object)current == null)
				{
					text5 = "";
				}
				else
				{
					text5 = (en ? current.En : current.Vi);
				}
			}
			else
			{
				text5 = state.GpsPlace;
			}
			string text6 = text5;
			string text7 = lunarWeatherData.FetchedAt.ToString("HH:mm", CultureInfo.InvariantCulture);
			text3 = text6 + NL + text + "°C · " + item + NL + T("Chất lượng không khí: AQI " + text2 + " " + text4, "Air quality: AQI " + text2 + " " + text4) + NL + T("Cập nhật " + text7, "Updated " + text7);
		}
		value.ToolTip = text3 + NL + T("Bấm: xem thời tiết, lịch tháng · nhấp đúp: mở app · chuột phải: menu", "Click: weather, month calendar · double-click: open app · right-click: menu") + DebugSuffix();
	}

	private Popup LunarCardFor(FrameworkElement badge)
	{
		if (_lunarCard != null)
		{
			return _lunarCard;
		}
		_lunarCard = new Popup
		{
			PlacementTarget = badge,
			Placement = PlacementMode.Top,
			VerticalOffset = -2.0,
			AllowsTransparency = true,
			StaysOpen = true,
			PopupAnimation = PopupAnimation.Fade
		};
		_lunarHover = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(120L)
		};
		int waited = 0;
		_lunarHover.Tick += (object? s, EventArgs e) =>
		{
			bool isMouseOver = badge.IsMouseOver;
			bool flag = _lunarCard.Child is FrameworkElement frameworkElement && frameworkElement.IsMouseOver;
			if (!_lunarCard.IsOpen)
			{
				if (!isMouseOver || _menuOpen || LunarCalendarWindow.IsOpen)
				{
					waited = 0;
					_lunarHover.Stop();
				}
				else if (++waited >= 3)
				{
					PlacementMode placementMode = InwardPlacement();
					_lunarCard.Placement = placementMode;
					_lunarCard.VerticalOffset = placementMode switch
					{
						PlacementMode.Bottom => 2, 
						PlacementMode.Top => -2, 
						_ => 0, 
					};
					_lunarCard.HorizontalOffset = placementMode switch
					{
						PlacementMode.Right => 2, 
						PlacementMode.Left => -2, 
						_ => 0, 
					};
					_lunarCard.IsOpen = true;
					_lunarAway = 0;
				}
			}
			else if (isMouseOver | flag)
			{
				_lunarAway = 0;
			}
			else if (++_lunarAway >= 3)
			{
				CloseLunarCard();
			}
		};
		badge.MouseEnter += (object s, MouseEventArgs e) =>
		{
			waited = 0;
			_lunarHover.Start();
		};
		badge.PreviewMouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			CloseLunarCard();
		};
		badge.PreviewMouseRightButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			CloseLunarCard();
		};
		return _lunarCard;
	}

	private void CloseLunarCard()
	{
		if (_lunarCard != null)
		{
			_lunarCard.IsOpen = false;
		}
		_lunarHover?.Stop();
	}

	private void ApplyOrder()
	{
		string trayDock = AppSettings.TrayDock;
		if (_orderApplied && trayDock == _orderTrayDock && _batWanted == _orderBat && _netWanted == _orderNet && _metricVer == _orderMetricVer && _drop == _orderDrop)
		{
			return;
		}
		_orderApplied = true;
		_orderTrayDock = trayDock;
		_orderBat = _batWanted;
		_orderNet = _netWanted;
		_orderMetricVer = _metricVer;
		_orderDrop = _drop;
		List<FrameworkElement> list = new List<FrameworkElement>();
		foreach (string item in TrayDockLayout.LeftToRight(trayDock))
		{
			TrayMetricBadge value;
			if (item == "BatteryPercent")
			{
				if (_batWanted)
				{
					list.Add(BatBadge);
				}
			}
			else if (item == "NetTotal")
			{
				if (_netWanted)
				{
					list.Add(NetBadge);
				}
			}
			else if (_metricKeys.Contains(item) && _metricBadges.TryGetValue(item, out value))
			{
				list.Add(value);
			}
		}
		if (_netWanted && !list.Contains(NetBadge))
		{
			list.Add(NetBadge);
		}
		if (_batWanted && !list.Contains(BatBadge))
		{
			list.Add(BatBadge);
		}
		_wanted = list.ToList();
		list = Kept(Math.Min(_drop, Math.Max(0, list.Count - 1)));
		foreach (UIElement child in Stack.Children)
		{
			child.Visibility = ((!list.Contains(child as FrameworkElement)) ? Visibility.Collapsed : Visibility.Visible);
		}
		Spacer.Visibility = Visibility.Collapsed;
		for (int i = 0; i < list.Count; i++)
		{
			list[i].Margin = new Thickness((i != 0) ? 6 : 0, 0.0, 0.0, 0.0);
		}
		bool flag = true;
		for (int j = 0; (j < list.Count) & flag; j++)
		{
			flag = j < Stack.Children.Count && Stack.Children[j] == list[j];
		}
		if (flag)
		{
			return;
		}
		List<UIElement> list2 = Stack.Children.Cast<UIElement>().ToList();
		Stack.Children.Clear();
		foreach (FrameworkElement item2 in list)
		{
			Stack.Children.Add(item2);
		}
		foreach (UIElement item3 in list2)
		{
			if (!Stack.Children.Contains(item3))
			{
				Stack.Children.Add(item3);
			}
		}
	}

	public void Redock()
	{
		TaskbarDock.Invalidate();
		Reposition();
	}

	private int FitDrop(TaskbarDock.PlaceOutcome place, double chrome, double scale)
	{
		int count = _wanted.Count;
		if (count <= 1)
		{
			return 0;
		}
		int num = Math.Min(TaskbarDockGeometry.MaxFittingWidthPx(place.TaskbarLeft, place.TrayEdge, place.Scale), (int)Math.Floor(320.0 * scale));
		for (int i = 0; i < count; i++)
		{
			int num2 = WidthPxFor(i, chrome, scale);
			if (i < _drop)
			{
				num2 += (int)Math.Ceiling(8.0 * scale);
			}
			if (num2 <= num)
			{
				return i;
			}
		}
		return count - 1;
	}

	private double MeasureItems(double shownDip)
	{
		double num = 0.0;
		int num2 = 0;
		foreach (FrameworkElement item in _wanted)
		{
			if (item.Visibility == Visibility.Visible)
			{
				_itemDip[item] = item.DesiredSize.Width;
				num += item.DesiredSize.Width;
				num2++;
			}
		}
		return Math.Max(0.0, shownDip - num - (double)(6 * Math.Max(0, num2 - 1)));
	}

	private int WidthPxFor(int d, double chrome, double scale)
	{
		double num = chrome;
		List<FrameworkElement> list = Kept(d);
		for (int i = 0; i < list.Count; i++)
		{
			num += (_itemDip.TryGetValue(list[i], out var value) ? value : 60.0) + (double)((i > 0) ? 6 : 0);
		}
		return PxCeil(num * scale);
	}

	private int DropRank(FrameworkElement b)
	{
		if (b != BatBadge)
		{
			if (!_metricBadges.TryGetValue("LunarDate", out var value) || b != value)
			{
				return 0;
			}
			return 1;
		}
		return 2;
	}

	private List<FrameworkElement> Kept(int d)
	{
		if (d <= 0)
		{
			return _wanted.ToList();
		}
		HashSet<FrameworkElement> dropped = (from t in (from t in _wanted.Select((FrameworkElement b, int i) => (b: b, i: i))
				orderby DropRank(t.b), t.i
				select t).Take(d)
			select t.b).ToHashSet();
		return _wanted.Where((FrameworkElement b) => !dropped.Contains(b)).ToList();
	}

	private void OnAppEdgeChanged()
	{
		if (_disposed || Interlocked.Exchange(ref _edgePosted, 1) == 1)
		{
			return;
		}
		try
		{
			Dispatcher.BeginInvoke(DispatcherPriority.Normal, (Action)(() =>
			{
				Interlocked.Exchange(ref _edgePosted, 0);
				if (!_disposed && _timer.IsEnabled)
				{
					Reposition();
				}
			}));
		}
		catch (Exception ex)
		{
			Interlocked.Exchange(ref _edgePosted, 0);
			Diag.Silent("CustomTrayDockWindow.AppEdge", ex);
		}
	}

	public void Shutdown()
	{
		_disposed = true;
		TaskbarDock.AppEdgeChanged -= OnAppEdgeChanged;
		_batWanted = (_netWanted = false);
		_metricKeys = new List<string>();
		try
		{
			_reader.Dispose();
		}
		catch (Exception ex)
		{
			Diag.Silent("CustomTrayDockWindow.Reader", ex);
		}
		try
		{
			_timer.Stop();
		}
		catch (Exception ex2)
		{
			Diag.Silent("CustomTrayDockWindow.Catch", ex2);
		}
		try
		{
			if (_burst != null)
			{
				_burst.Stop();
			}
		}
		catch (Exception ex3)
		{
			Diag.Silent("CustomTrayDockWindow.Catch", ex3);
		}
		try
		{
			if (_fgHook != IntPtr.Zero)
			{
				UnhookWinEvent(_fgHook);
			}
		}
		catch (Exception ex4)
		{
			Diag.Silent("CustomTrayDockWindow.Catch", ex4);
		}
		_fgHook = IntPtr.Zero;
		try
		{
			if (_src != null)
			{
				_src.RemoveHook(WndProc);
			}
		}
		catch (Exception ex5)
		{
			Diag.Silent("CustomTrayDockWindow.Catch", ex5);
		}
		_src = null;
		try
		{
			Close();
		}
		catch (Exception ex6)
		{
			Diag.Silent("CustomTrayDockWindow.Catch", ex6);
		}
	}

	private void AfterToggle()
	{
		if (!HasActiveItems)
		{
			try
			{
				_timer.Stop();
			}
			catch (Exception ex)
			{
				Diag.Silent("CustomTrayDockWindow.Catch", ex);
			}
			NativeHide();
		}
		else
		{
			Reposition();
		}
	}

	private void StartTimer()
	{
		if (!_timer.IsEnabled)
		{
			_timer.Start();
		}
	}

	private void EnsureHandle()
	{
		if (_hwnd != IntPtr.Zero)
		{
			return;
		}
		try
		{
			_hwnd = new WindowInteropHelper(this).EnsureHandle();
			ApplyNativeStyles();
		}
		catch (Exception ex)
		{
			Diag.Silent("CustomTrayDockWindow.EnsureHandle", ex);
		}
	}

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		try
		{
			if (_hwnd == IntPtr.Zero)
			{
				_hwnd = new WindowInteropHelper(this).Handle;
			}
			ApplyNativeStyles();
		}
		catch (Exception ex)
		{
			Diag.Silent("CustomTrayDockWindow.OnSourceInitialized", ex);
		}
	}

	private void ApplyNativeStyles()
	{
		if (_hwnd == IntPtr.Zero)
		{
			return;
		}
		int windowLong = GetWindowLong(_hwnd, -20);
		int num = windowLong | 0x80 | 0x8000000 | 8;
		if (num != windowLong)
		{
			SetWindowLong(_hwnd, -20, num);
		}
		if (_src == null)
		{
			_taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
			_src = HwndSource.FromHwnd(_hwnd);
			if (_src != null)
			{
				_src.AddHook(WndProc);
			}
		}
		if (_fgHook == IntPtr.Zero)
		{
			_fgProc = OnForegroundChanged;
			_fgHook = SetWinEventHook(3u, 3u, IntPtr.Zero, _fgProc, 0u, 0u, 0u);
		}
	}

	private bool TryAttachToTaskbar()
	{
		if (_owned)
		{
			return true;
		}
		if (_hwnd == IntPtr.Zero || _attachTries >= 5)
		{
			return false;
		}
		try
		{
			nint num = FindWindow("Shell_TrayWnd", null);
			if (num == IntPtr.Zero)
			{
				return false;
			}
			_attachTries++;
			_parent = num;
			_owned = true;
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("CustomTrayDockWindow.TryAttachToTaskbar", ex);
			return false;
		}
	}

	private void OnForegroundChanged(nint hook, uint ev, nint hwnd, int idObj, int idChild, uint tid, uint time)
	{
		if (_disposed)
		{
			return;
		}
		try
		{
			EnsureOnTop();
			TaskbarDock.Nudge();
			_burstUntil = Environment.TickCount64 + 1500;
			if (_burst == null)
			{
				_burst = new DispatcherTimer(DispatcherPriority.Send)
				{
					Interval = TimeSpan.FromMilliseconds(40L)
				};
				_burst.Tick += (object? s, EventArgs e) =>
				{
					if (_disposed || Environment.TickCount64 > _burstUntil)
					{
						_burst.Stop();
					}
					else
					{
						EnsureOnTop();
					}
				};
			}
			if (!_burst.IsEnabled)
			{
				_burst.Start();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("CustomTrayDockWindow.OnForegroundChanged", ex);
		}
	}

	private void EnsureOnTop()
	{
		if (!_disposed && _shown && _hwnd != IntPtr.Zero && GetWindow(_hwnd, 3u) != IntPtr.Zero)
		{
			SetWindowPos(_hwnd, _childMode ? IntPtr.Zero : HWND_TOPMOST, 0, 0, 0, 0, 595u);
		}
	}

	private void NativeHide()
	{
		if (_hwnd != IntPtr.Zero && _shown)
		{
			SetWindowPos(_hwnd, IntPtr.Zero, 0, 0, 0, 0, 663u);
			_shown = false;
		}
	}

	private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
	{
		switch (msg)
		{
		case 33:
			handled = true;
			return new IntPtr(3);
		case 130:
			if (!_disposed)
			{
				_dead = true;
				return IntPtr.Zero;
			}
			break;
		}
		if (msg == 70 && !_disposed && !_childMode)
		{
			try
			{
				WINDOWPOS structure = (WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(WINDOWPOS));
				if ((structure.flags & 4) == 0 && structure.hwndInsertAfter != HWND_TOPMOST)
				{
					structure.hwndInsertAfter = HWND_TOPMOST;
					Marshal.StructureToPtr(structure, lParam, fDeleteOld: false);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("CustomTrayDockWindow.Catch", ex);
			}
			return IntPtr.Zero;
		}
		if (msg == 126 || msg == 26 || msg == 736 || (_taskbarCreatedMsg != 0 && msg == (int)_taskbarCreatedMsg))
		{
			TaskbarDock.Invalidate();
			try
			{
				Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Reposition));
			}
			catch (Exception ex2)
			{
				Diag.Silent("CustomTrayDockWindow.Catch", ex2);
			}
		}
		return IntPtr.Zero;
	}

	protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
	{
		base.OnDpiChanged(oldDpi, newDpi);
		BatBadge.DpiChanged();
		NetBadge.DpiChanged();
		foreach (TrayMetricBadge value in _metricBadges.Values)
		{
			value.DpiChanged();
		}
		TaskbarDock.Invalidate();
		try
		{
			Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(Reposition));
		}
		catch (Exception ex)
		{
			Diag.Silent("CustomTrayDockWindow.Catch", ex);
		}
	}

	private void Tick()
	{
		if (_disposed || _dead || !HasActiveItems)
		{
			return;
		}
		try
		{
			long tickCount = Environment.TickCount64;
			Stopwatch stopwatch = Stopwatch.StartNew();
			long num = 0L;
			long num2 = 0L;
			long num3 = 0L;
			if (_netWanted && tickCount - _netAt >= 1000)
			{
				_netAt = tickCount;
				SampleNetAsync();
				num = stopwatch.ElapsedMilliseconds;
			}
			if (_metricKeys.Count > 0 && tickCount - _metricAt >= 1000)
			{
				_metricAt = tickCount;
				SampleMetrics();
				num2 = stopwatch.ElapsedMilliseconds - num;
			}
			if (tickCount - _lightAt >= 2000)
			{
				_lightAt = tickCount;
				long elapsedMilliseconds = stopwatch.ElapsedMilliseconds;
				try
				{
					_light = TrayIconRenderer.IsTaskbarLight();
				}
				catch (Exception ex)
				{
					Diag.Silent("CustomTrayDockWindow.Catch", ex);
				}
				num3 = stopwatch.ElapsedMilliseconds - elapsedMilliseconds;
			}
			long elapsedMilliseconds2 = stopwatch.ElapsedMilliseconds;
			Reposition();
			long elapsedMilliseconds3 = stopwatch.ElapsedMilliseconds;
			if (elapsedMilliseconds3 >= 120 && tickCount - _slowLogAt > 30000)
			{
				_slowLogAt = tickCount;
				Diag.Log("Perf", "Info", "Khung khay: nhịp " + elapsedMilliseconds3 + " ms (mạng " + num + " · chỉ số " + num2 + " · màu thanh tác vụ " + num3 + " · đặt vị trí " + (elapsedMilliseconds3 - elapsedMilliseconds2) + ((_rpLast.Length > 0) ? (": " + _rpLast + " · còn lại (SetWindowPos / nâng lớp) " + (elapsedMilliseconds3 - elapsedMilliseconds2 - _rpSum)) : "") + ")");
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("CustomTrayDockWindow.Tick", ex2);
		}
	}

	private void SampleNetAsync()
	{
		if (Interlocked.Exchange(ref _netBusy, 1) == 1)
		{
			return;
		}
		Task.Run(() =>
		{
			try
			{
				_meter.Sample();
			}
			catch (Exception ex)
			{
				Diag.Silent("CustomTrayDockWindow.NetSample", ex);
			}
			finally
			{
				try
				{
					Dispatcher.BeginInvoke((Action)(() =>
					{
						Interlocked.Exchange(ref _netBusy, 0);
						if (!_disposed)
						{
							try
							{
								SampleNet();
							}
							catch (Exception ex3)
							{
								Diag.Silent("CustomTrayDockWindow.NetApply", ex3);
							}
						}
					}));
				}
				catch (Exception)
				{
					Interlocked.Exchange(ref _netBusy, 0);
				}
			}
		});
	}

	private void SampleNet()
	{
		bool traySpeedBits = AppSettings.TraySpeedBits;
		string text = NetSpeedMeter.Format(_meter.UpBps, traySpeedBits);
		string text2 = NetSpeedMeter.Format(_meter.DownBps, traySpeedBits);
		_upText = "↑: " + text;
		_downText = "↓: " + text2;
		string adapters = _meter.Adapters;
		string text3 = DebugKey();
		if (!(text == _netTipUp) || !(text2 == _netTipDown) || !(adapters == _netTipAdapters) || En != _netTipEn || !(text3 == _netTipDbg))
		{
			_netTipUp = text;
			_netTipDown = text2;
			_netTipAdapters = adapters;
			_netTipEn = En;
			_netTipDbg = text3;
			NetBadge.ToolTip = T("Tải lên ", "Upload ") + text + "\n" + T("Tải xuống ", "Download ") + text2 + ((_meter.Adapters.Length > 0) ? ("\n" + T("Card mạng: ", "Adapters: ") + _meter.Adapters) : "") + "\n" + T("Lăn chuột: to / nhỏ · nhấp đúp: mở app · chuột phải: menu", "Wheel: size · double-click: open app · right-click: menu") + DebugSuffix();
		}
	}

	private void Reposition()
	{
		if (_disposed || _dead || !HasActiveItems || _hwnd == IntPtr.Zero)
		{
			return;
		}
		try
		{
			Stopwatch stopwatch = Stopwatch.StartNew();
			_rpLast = "";
			if (!_owned)
			{
				TryAttachToTaskbar();
			}
			else if (!IsWindow(_parent) || FindWindow("Shell_TrayWnd", null) != _parent)
			{
				_dead = true;
				return;
			}
			long elapsedMilliseconds = stopwatch.ElapsedMilliseconds;
			bool flag = IsFullscreenBusy();
			long elapsedMilliseconds2 = stopwatch.ElapsedMilliseconds;
			_fullCount = (flag ? (_fullCount + 1) : 0);
			_hiddenByFullscreen = _fullCount >= 3;
			if (_hiddenByFullscreen)
			{
				NativeHide();
			}
			else
			{
				if (flag)
				{
					return;
				}
				ApplyOrder();
				if (_batWanted)
				{
					BatBadge.SetData(_pct, _charging, _light, ClampBatteryHeight(_batHeight));
				}
				if (_netWanted)
				{
					NetBadge.SetData(_upText, _downText, _light, ClampFont(AppSettings.NetWidgetSize));
				}
				foreach (string metricKey in _metricKeys)
				{
					if (_metricBadges.TryGetValue(metricKey, out var value))
					{
						_metricVals.TryGetValue(metricKey, out (string, int) value2);
						int num = (((metricKey == "LunarDate" || metricKey == "Weather") && value2.Item1 != null) ? value2.Item1.IndexOf('\n') : (-1));
						Color? bottomInk = ((metricKey == "Weather" && _wxAqi >= 0) ? new Color?(LunarCalendarWindow.AqiColor(_wxAqi, _light)) : ((Color?)null));
						if (num >= 0)
						{
							value.SetLines(value2.Item1.Substring(0, num), value2.Item1.Substring(num + 1), value2.Item2, _light, ClampFont(AppSettings.NetWidgetSize), bottomInk);
						}
						else
						{
							value.SetData(value2.Item1, value2.Item2, _light, ClampFont(AppSettings.NetWidgetSize));
						}
					}
				}
				Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
				Size desiredSize = Root.DesiredSize;
				double num2 = (TaskbarDock.TryGetScale(out var scale) ? scale : VisualTreeHelper.GetDpi(this).DpiScaleX);
				int num3 = PxCeil(Math.Min(desiredSize.Width, 320.0) * num2);
				int num4 = PxCeil(desiredSize.Height * num2);
				if (num3 <= 0 || num4 <= 0)
				{
					return;
				}
				long elapsedMilliseconds3 = stopwatch.ElapsedMilliseconds;
				TaskbarDock.PlaceOutcome place = TaskbarDock.TryPlaceEx(num3, num4);
				if (place.EdgeKnown && place.TaskbarFound && place.Horizontal)
				{
					double chrome = MeasureItems(desiredSize.Width);
					int num5 = WidthPxFor(0, chrome, num2);
					int num6 = (_onLeft ? ((int)Math.Ceiling(8.0 * num2)) : 0);
					TaskbarDock.PlaceOutcome placeOutcome = TaskbarDock.TryPlaceEx(num5 + num6, num4);
					bool flag2 = false;
					int num7 = 0;
					if (AppSettings.TrayDockLeft && TaskbarDock.TryPlaceLeft(num5, num4).Placed)
					{
						flag2 = true;
					}
					else if (!placeOutcome.Placed)
					{
						if (TaskbarDock.TryPlaceLeft(num5, num4).Placed)
						{
							flag2 = true;
						}
						else
						{
							num7 = FitDrop(place, chrome, num2);
						}
					}
					_onLeft = flag2;
					if (num7 != _drop)
					{
						_drop = num7;
						ApplyOrder();
						Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
						desiredSize = Root.DesiredSize;
						num3 = PxCeil(Math.Min(desiredSize.Width, 320.0) * num2);
						num4 = PxCeil(desiredSize.Height * num2);
						if (num3 <= 0 || num4 <= 0)
						{
							return;
						}
					}
					place = (flag2 ? TaskbarDock.TryPlaceLeft(num3, num4) : TaskbarDock.TryPlaceEx(num3, num4));
				}
				else if (!place.Placed && place.EdgeKnown && place.TaskbarFound)
				{
					int num8 = (int)Math.Ceiling(80.0 * place.Scale);
					int num9 = TaskbarDockGeometry.MaxFittingHeightPx(place.TaskbarTop, place.TrayEdge, place.Scale);
					if (num9 >= num8 && num9 < num4)
					{
						num4 = num9;
						place = TaskbarDock.TryPlaceEx(num3, num4);
					}
				}
				if (!place.Placed)
				{
					_noTaskbarCount++;
					if (_noTaskbarCount >= 3)
					{
						_hiddenByTaskbar = true;
						NativeHide();
					}
					return;
				}
				_noTaskbarCount = 0;
				_hiddenByTaskbar = false;
				int x = place.X;
				int y = place.Y;
				long elapsedMilliseconds4 = stopwatch.ElapsedMilliseconds;
				_rpLast = "gắn thanh tác vụ " + elapsedMilliseconds + " · toàn màn hình " + (elapsedMilliseconds2 - elapsedMilliseconds) + " · đo nội dung " + (elapsedMilliseconds3 - elapsedMilliseconds2) + " · tìm chỗ " + (elapsedMilliseconds4 - elapsedMilliseconds3);
				_rpSum = elapsedMilliseconds4;
				if (SizeToContent != SizeToContent.Manual)
				{
					SizeToContent = SizeToContent.Manual;
				}
				Width = (double)num3 / num2;
				Height = (double)num4 / num2;
				if (!_wpfShown)
				{
					Left = (double)x / num2;
					Top = (double)y / num2;
					_wpfShown = true;
					Show();
					_shown = true;
				}
				bool num10 = !GetWindowRect(_hwnd, out var rect) || rect.Left != x || rect.Top != y || rect.Width != num3 || rect.Height != num4;
				_ = Environment.TickCount64;
				if (num10 || !_shown)
				{
					int x2 = x;
					int y2 = y;
					if (_childMode)
					{
						POINT pt = default;
						ClientToScreen(_parent, ref pt);
						x2 = x - pt.X;
						y2 = y - pt.Y;
					}
					Stopwatch stopwatch2 = Stopwatch.StartNew();
					TaskbarDock.ApplyPosition(_hwnd, _childMode, x2, y2, num3, num4);
					_rpLast = _rpLast + " · SetWindowPos đặt chỗ " + stopwatch2.ElapsedMilliseconds + ((rect.Width != num3 || rect.Height != num4) ? " (đổi cỡ)" : "");
					_shown = true;
				}
				else
				{
					Stopwatch stopwatch3 = Stopwatch.StartNew();
					EnsureOnTop();
					_rpLast = _rpLast + " · nâng lớp " + stopwatch3.ElapsedMilliseconds;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("CustomTrayDockWindow.Reposition", ex);
		}
	}

	private static int PxCeil(double v)
	{
		return (int)Math.Ceiling(v - 0.001);
	}

	private static bool IsFullscreenBusy()
	{
		try
		{
			if (SHQueryUserNotificationState(out var state) != 0)
			{
				return false;
			}
			switch (state)
			{
			case 3:
			case 4:
				return true;
			default:
				return false;
			case 2:
			{
				nint foregroundWindow = GetForegroundWindow();
				if (foregroundWindow == IntPtr.Zero || !GetWindowRect(foregroundWindow, out var rect))
				{
					return false;
				}
				MONITORINFO mi = new MONITORINFO
				{
					cbSize = Marshal.SizeOf<MONITORINFO>()
				};
				if (!GetMonitorInfo(MonitorFromWindow(foregroundWindow, 2u), ref mi))
				{
					return false;
				}
				return rect.Left <= mi.rcMonitor.Left && rect.Top <= mi.rcMonitor.Top && rect.Right >= mi.rcMonitor.Right && rect.Bottom >= mi.rcMonitor.Bottom;
			}
			}
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static double ClampBatteryHeight(double heightDip)
	{
		if (TaskbarDock.TryGetThicknessDip(out var dip) && dip > 20.0)
		{
			return Math.Max(12.0, Math.Min(heightDip, dip - 14.0));
		}
		return heightDip;
	}

	private static double ClampFont(int size)
	{
		if (TaskbarDock.TryGetThicknessDip(out var dip) && dip > 20.0)
		{
			return Math.Max(8.0, Math.Min(size, (dip - 4.0) / 2.7));
		}
		return size;
	}

	private void BuildBatteryMenu()
	{
		_batCtx.Items.Clear();
		MenuItem menuItem = new MenuItem
		{
			Header = T("Mở CA05", "Open CA05"),
			FontWeight = FontWeights.SemiBold
		};
		menuItem.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				_onOpen?.Invoke();
			}
			catch (Exception ex)
			{
				Diag.Silent("CustomTrayDockWindow.Open", ex);
			}
		};
		_batCtx.Items.Add(menuItem);
		MenuItem menuItem2 = new MenuItem
		{
			Header = T("⚡ Tiết kiệm pin & Bảo vệ pin...", "⚡ Battery Saver & Protection..."),
			FontWeight = FontWeights.SemiBold
		};
		menuItem2.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				SystemTrayService.Instance?.OpenBatterySaver();
			}
			catch (Exception ex)
			{
				Diag.Silent("CustomTrayDockWindow.BatterySaver", ex);
			}
		};
		_batCtx.Items.Add(menuItem2);
		_batCtx.Items.Add(new Separator());
		int batteryWidgetSize = AppSettings.BatteryWidgetSize;
		MenuItem menuItem3 = new MenuItem
		{
			Header = T("Phóng to icon pin  (+)", "Bigger icon  (+)")
		};
		menuItem3.Click += (object s, RoutedEventArgs e) =>
		{
			AppSettings.BatteryWidgetSize += 2;
		};
		MenuItem menuItem4 = new MenuItem
		{
			Header = T("Thu nhỏ icon pin  (−)", "Smaller icon  (−)")
		};
		menuItem4.Click += (object s, RoutedEventArgs e) =>
		{
			AppSettings.BatteryWidgetSize -= 2;
		};
		_batCtx.Items.Add(menuItem3);
		_batCtx.Items.Add(menuItem4);
		int[] array = new int[8] { 12, 14, 16, 18, 20, 24, 28, 32 };
		foreach (int num2 in array)
		{
			int v = num2;
			MenuItem menuItem5 = new MenuItem
			{
				Header = T("Cỡ ", "Size ") + v + ((v == 14) ? T("  (mặc định)", "  (default)") : ""),
				IsCheckable = true,
				IsChecked = (batteryWidgetSize == v)
			};
			menuItem5.Click += (object s, RoutedEventArgs e) =>
			{
				AppSettings.BatteryWidgetSize = v;
			};
			_batCtx.Items.Add(menuItem5);
		}
		MenuItem menuItem6 = new MenuItem
		{
			Header = T("Tắt pin trên thanh tác vụ", "Hide battery on taskbar")
		};
		menuItem6.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				for (int i = 0; i < 6; i++)
				{
					TrayIconSlot trayIcon = AppSettings.GetTrayIcon(i);
					if (trayIcon.Kind == TrayIconKind.Battery && trayIcon.Enabled)
					{
						trayIcon.Enabled = false;
						AppSettings.SetTrayIcon(i, trayIcon);
						break;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("CustomTrayDockWindow.BatteryOff", ex);
			}
		};
		_batCtx.Items.Add(menuItem6);
		_batCtx.Items.Add(new Separator());
		AddCommonItems(_batCtx);
		MenuItem menuItem7 = new MenuItem
		{
			Header = T("Menu khay đầy đủ", "Full tray menu")
		};
		menuItem7.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				_onMenu?.Invoke();
			}
			catch (Exception ex)
			{
				Diag.Silent("CustomTrayDockWindow.Catch", ex);
			}
		};
		_batCtx.Items.Add(menuItem7);
	}

	private void BuildNetMenu()
	{
		_netCtx.Items.Clear();
		MenuItem menuItem = new MenuItem
		{
			Header = T("Mở CA05", "Open CA05"),
			FontWeight = FontWeights.SemiBold
		};
		menuItem.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				_onOpen?.Invoke();
			}
			catch (Exception ex)
			{
				Diag.Silent("CustomTrayDockWindow.Catch", ex);
			}
		};
		_netCtx.Items.Add(menuItem);
		_netCtx.Items.Add(new Separator());
		MenuItem menuItem2 = new MenuItem
		{
			Header = T("Đơn vị bit (Mb/s) thay vì byte (MB/s)", "Bits (Mb/s) instead of bytes (MB/s)"),
			IsCheckable = true,
			IsChecked = AppSettings.TraySpeedBits
		};
		menuItem2.Click += (object s, RoutedEventArgs e) =>
		{
			AppSettings.TraySpeedBits = !AppSettings.TraySpeedBits;
		};
		_netCtx.Items.Add(menuItem2);
		MenuItem menuItem3 = new MenuItem
		{
			Header = T("Chữ to hơn  (+)", "Bigger text  (+)")
		};
		menuItem3.Click += (object s, RoutedEventArgs e) =>
		{
			AppSettings.NetWidgetSize++;
		};
		MenuItem menuItem4 = new MenuItem
		{
			Header = T("Chữ nhỏ hơn  (−)", "Smaller text  (−)")
		};
		menuItem4.Click += (object s, RoutedEventArgs e) =>
		{
			AppSettings.NetWidgetSize--;
		};
		_netCtx.Items.Add(menuItem3);
		_netCtx.Items.Add(menuItem4);
		_netCtx.Items.Add(new Separator());
		MenuItem menuItem5 = new MenuItem
		{
			Header = T("Tắt tốc độ mạng trên thanh tác vụ", "Hide network speed on taskbar")
		};
		menuItem5.Click += (object s, RoutedEventArgs e) =>
		{
			AppSettings.NetWidgetEnabled = false;
		};
		_netCtx.Items.Add(menuItem5);
		AddCommonItems(_netCtx);
	}

	private void AddCommonItems(ContextMenu m)
	{
		m.Items.Add(new Separator());
		MenuItem head = new MenuItem
		{
			Header = T("Hiện trên thanh tác vụ:", "Show on taskbar:"),
			IsEnabled = false
		};
		m.Items.Add(head);
		List<(MenuItem Item, TrayMetric Metric)> toggles = new List<(MenuItem, TrayMetric)>();
		(TrayMetric, string, string)[] array = new (TrayMetric, string, string)[6]
		{
			(TrayMetric.NetTotal, "Tốc độ mạng ↑ ↓", "Network speed ↑ ↓"),
			(TrayMetric.CpuTemp, "Nhiệt độ CPU", "CPU temperature"),
			(TrayMetric.GpuTemp, "Nhiệt độ GPU (card rời / onboard)", "GPU temperature"),
			(TrayMetric.BatteryPercent, "Pin và % pin", "Battery and %"),
			(TrayMetric.LunarDate, "Lịch âm", "Lunar calendar"),
			(TrayMetric.Weather, "Thời tiết và chất lượng không khí", "Weather and air quality")
		};
		for (int i = 0; i < array.Length; i++)
		{
			(TrayMetric, string, string) tuple = array[i];
			TrayMetric item = tuple.Item1;
			string item2 = tuple.Item2;
			string item3 = tuple.Item3;
			MenuItem menuItem = new MenuItem
			{
				Header = T(item2, item3),
				IsCheckable = true
			};
			TrayMetric mm = item;
			menuItem.Click += (object s, RoutedEventArgs e) =>
			{
				try
				{
					bool isChecked = ((MenuItem)s).IsChecked;
					AppSettings.SetTrayItemShown(mm, isChecked);
					if (isChecked && mm == TrayMetric.GpuTemp)
					{
						AppSettings.MoveTrayItem(TrayMetric.GpuTemp, 1);
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("CustomTrayDockWindow.Toggle", ex);
				}
			};
			toggles.Add((menuItem, item));
			m.Items.Add(menuItem);
		}
		m.Opened += (object s, RoutedEventArgs e) =>
		{
			bool flag = true;
			try
			{
				flag = ShopLicenseService.Instance.IsAllowed("tools.page.tray", out var _);
			}
			catch (Exception)
			{
			}
			head.Header = (flag ? T("Hiện trên thanh tác vụ:", "Show on taskbar:") : T("Hiện trên thanh tác vụ (cần bản quyền):", "Show on taskbar (license required):"));
			foreach (var item4 in toggles)
			{
				try
				{
					item4.Item.IsChecked = AppSettings.IsTrayItemShown(item4.Metric);
				}
				catch (Exception)
				{
				}
				item4.Item.IsEnabled = flag;
			}
		};
		m.Items.Add(new Separator());
		MenuItem menuItem2 = new MenuItem
		{
			Header = T("Gắn lại sát nút ^ (khay hệ thống)", "Re-dock next to the ^ tray button")
		};
		menuItem2.Click += (object s, RoutedEventArgs e) =>
		{
			Redock();
		};
		m.Items.Add(menuItem2);
		MenuItem tempMenu = new MenuItem
		{
			Header = T("Ngưỡng ĐỎ nhiệt độ CPU", "CPU temp RED threshold")
		};
		int[] array2 = new int[5] { 80, 85, 90, 95, 100 };
		for (int i = 0; i < array2.Length; i++)
		{
			int num = array2[i];
			int val = num;
			MenuItem menuItem3 = new MenuItem
			{
				Header = num + "°C",
				IsCheckable = true
			};
			menuItem3.Click += (object s, RoutedEventArgs e) =>
			{
				try
				{
					AppSettings.CpuTempRed = val;
				}
				catch (Exception ex)
				{
					Diag.Silent("CustomTrayDockWindow.CpuRed", ex);
				}
			};
			tempMenu.Items.Add(menuItem3);
		}
		tempMenu.SubmenuOpened += (object s, RoutedEventArgs e) =>
		{
			foreach (object item5 in (IEnumerable)tempMenu.Items)
			{
				if (item5 is MenuItem { Header: string header } menuItem5)
				{
					menuItem5.IsChecked = header == AppSettings.CpuTempRed + "°C";
				}
			}
		};
		m.Items.Add(tempMenu);
		MenuItem menuItem4 = new MenuItem
		{
			Header = T("Cài đặt khay hệ thống...", "Tray settings...")
		};
		menuItem4.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				_onSettings?.Invoke();
			}
			catch (Exception ex)
			{
				Diag.Silent("CustomTrayDockWindow.Catch", ex);
			}
		};
		m.Items.Add(menuItem4);
	}

}
