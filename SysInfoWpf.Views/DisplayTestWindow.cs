using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class DisplayTestWindow : Window
{
	private struct RECT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private struct POINT
	{
		public int X;

		public int Y;
	}

	private struct MONITORINFO
	{
		public int cbSize;

		public RECT rcMonitor;

		public RECT rcWork;

		public uint dwFlags;
	}

	public static readonly (string Name, Color Color)[] Palette = new (string, Color)[7]
	{
		("1. Đen", Colors.Black),
		("2. Trắng", Colors.White),
		("3. Đỏ", Color.FromRgb(byte.MaxValue, 0, 0)),
		("4. Xanh lá", Color.FromRgb(0, byte.MaxValue, 0)),
		("5. Xanh dương", Color.FromRgb(0, 0, byte.MaxValue)),
		("6. Vàng", Color.FromRgb(byte.MaxValue, byte.MaxValue, 0)),
		("7. Xám 50%", Color.FromRgb(128, 128, 128))
	};

	private const int Bleed = 3;

	private readonly Border _surface;

	private readonly DispatcherTimer _cursorTimer;

	private readonly DispatcherTimer _settleTimer;

	private int _index;

	private Point _lastMousePt;

	private nint _hwnd = IntPtr.Zero;

	private nint _monitor = IntPtr.Zero;

	private bool _fitting;

	private int _settleTicks;

	private int _refitBudget = 40;

	private RECT _target;

	private const int WM_NCCALCSIZE = 131;

	private const int WM_DISPLAYCHANGE = 126;

	private const int WM_DPICHANGED = 736;

	private const int GWL_STYLE = -16;

	private const int GWL_EXSTYLE = -20;

	private const uint WS_POPUP = 2147483648u;

	private const int WS_CAPTION = 12582912;

	private const int WS_BORDER = 8388608;

	private const int WS_DLGFRAME = 4194304;

	private const int WS_SYSMENU = 524288;

	private const int WS_THICKFRAME = 262144;

	private const int WS_MINIMIZEBOX = 131072;

	private const int WS_MAXIMIZEBOX = 65536;

	private const int WS_EX_DLGMODALFRAME = 1;

	private const int WS_EX_WINDOWEDGE = 256;

	private const int WS_EX_CLIENTEDGE = 512;

	private const int WS_EX_STATICEDGE = 131072;

	private const uint SWP_NOSIZE = 1u;

	private const uint SWP_NOMOVE = 2u;

	private const uint SWP_NOACTIVATE = 16u;

	private const uint SWP_FRAMECHANGED = 32u;

	private static readonly nint HWND_TOPMOST = new IntPtr(-1);

	private const uint MONITOR_DEFAULTTONEAREST = 2u;

	private const int SM_XVIRTUALSCREEN = 76;

	private const int SM_YVIRTUALSCREEN = 77;

	private const int SM_CXVIRTUALSCREEN = 78;

	private const int SM_CYVIRTUALSCREEN = 79;

	private const int DWMWA_NCRENDERING_POLICY = 2;

	private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

	private const int DWMWA_BORDER_COLOR = 34;

	public int VisitedColorsCount { get; private set; }

	public DisplayTestWindow(int startIndex = 0)
	{
		Title = (LanguageManager.IsEnglish ? "CA05 — Full-screen display test (Esc to exit)" : "CA05 — Test màn hình toàn màn hình (Esc để thoát)");
		Width = 1020.0;
		Height = 680.0;
		WindowStartupLocation = WindowStartupLocation.Manual;
		WindowStyle = WindowStyle.None;
		ResizeMode = ResizeMode.NoResize;
		WindowState = WindowState.Normal;
		AllowsTransparency = false;
		ShowInTaskbar = false;
		SnapsToDevicePixels = true;
		UseLayoutRounding = true;
		BorderThickness = new Thickness(0.0);
		Padding = new Thickness(0.0);
		Topmost = true;
		Focusable = true;
		Background = Brushes.Black;
		Cursor = Cursors.None;
		_index = (startIndex % Palette.Length + Palette.Length) % Palette.Length;
		VisitedColorsCount = 1;
		SolidColorBrush solidColorBrush = new SolidColorBrush(Palette[_index].Color);
		solidColorBrush.Freeze();
		Background = solidColorBrush;
		_surface = new Border
		{
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Stretch,
			Margin = new Thickness(0.0),
			BorderThickness = new Thickness(0.0),
			SnapsToDevicePixels = true,
			Background = solidColorBrush
		};
		Content = _surface;
		_cursorTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(1400L)
		};
		_cursorTimer.Tick += (object? s, EventArgs e) =>
		{
			_cursorTimer.Stop();
			Cursor = Cursors.None;
		};
		_settleTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(120L)
		};
		_settleTimer.Tick += (object? s, EventArgs e) =>
		{
			FitToMonitor();
			if (++_settleTicks >= 6)
			{
				_settleTimer.Stop();
			}
		};
		PreviewMouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			NextColor();
			e.Handled = true;
		};
		PreviewMouseRightButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			PrevColor();
			e.Handled = true;
		};
		PreviewMouseDown += (object s, MouseButtonEventArgs e) =>
		{
			if (e.ChangedButton == MouseButton.Middle)
			{
				Close();
				e.Handled = true;
			}
		};
		PreviewMouseWheel += (object s, MouseWheelEventArgs e) =>
		{
			if (e.Delta < 0)
			{
				NextColor();
			}
			else if (e.Delta > 0)
			{
				PrevColor();
			}
			e.Handled = true;
		};
		MouseMove += (object s, MouseEventArgs e) =>
		{
			Point position = e.GetPosition(this);
			if (Math.Abs(position.X - _lastMousePt.X) > 2.0 || Math.Abs(position.Y - _lastMousePt.Y) > 2.0)
			{
				_lastMousePt = position;
				Cursor = Cursors.Arrow;
				_cursorTimer.Stop();
				_cursorTimer.Start();
			}
		};
		PreviewKeyDown += OnKeyDown;
		SourceInitialized += OnSourceInitialized;
		Loaded += (object s, RoutedEventArgs e) =>
		{
			double minWidth = (MinHeight = 0.0);
			MinWidth = minWidth;
			minWidth = (MaxHeight = double.PositiveInfinity);
			MaxWidth = minWidth;
			FitToMonitor();
			Activate();
			Focus();
			Keyboard.Focus(this);
			ApplyColor();
		};
		ContentRendered += (object? s, EventArgs e) =>
		{
			FitToMonitor();
			_settleTicks = 0;
			_settleTimer.Start();
		};
		SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			EnsureFitted();
		};
		LocationChanged += (object? s, EventArgs e) =>
		{
			EnsureFitted();
		};
		Deactivated += (object? s, EventArgs e) =>
		{
			KeepTopmost();
		};
		Activated += (object? s, EventArgs e) =>
		{
			EnsureFitted();
		};
		Closed += (object? s, EventArgs e) =>
		{
			_cursorTimer.Stop();
			_settleTimer.Stop();
		};
	}

	private void OnSourceInitialized(object sender, EventArgs e)
	{
		_hwnd = new WindowInteropHelper(this).Handle;
		if (_hwnd != IntPtr.Zero)
		{
			HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
			StripFrame();
			DisableDwmDecorations();
			FitToMonitor();
		}
	}

	private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
	{
		switch (msg)
		{
		case 131:
			if (wParam != IntPtr.Zero)
			{
				handled = true;
				return IntPtr.Zero;
			}
			break;
		case 126:
			_monitor = IntPtr.Zero;
			ScheduleRefit();
			break;
		case 736:
			ScheduleRefit();
			break;
		}
		return IntPtr.Zero;
	}

	private void StripFrame()
	{
		try
		{
			int windowLong = GetWindowLong(_hwnd, -16);
			windowLong &= -13565953;
			windowLong |= int.MinValue;
			SetWindowLong(_hwnd, -16, windowLong);
			int windowLong2 = GetWindowLong(_hwnd, -20);
			windowLong2 &= -131842;
			SetWindowLong(_hwnd, -20, windowLong2);
		}
		catch
		{
		}
	}

	private void DisableDwmDecorations()
	{
		try
		{
			int attrValue = -2;
			DwmSetWindowAttribute(_hwnd, 34, ref attrValue, 4);
		}
		catch
		{
		}
		try
		{
			int attrValue2 = 1;
			DwmSetWindowAttribute(_hwnd, 33, ref attrValue2, 4);
		}
		catch
		{
		}
		try
		{
			int attrValue3 = 1;
			DwmSetWindowAttribute(_hwnd, 2, ref attrValue3, 4);
		}
		catch
		{
		}
	}

	private nint ResolveMonitor()
	{
		if (_monitor != IntPtr.Zero)
		{
			return _monitor;
		}
		nint num = IntPtr.Zero;
		try
		{
			if (Owner != null)
			{
				nint handle = new WindowInteropHelper(Owner).Handle;
				if (handle != IntPtr.Zero)
				{
					num = MonitorFromWindow(handle, 2u);
				}
			}
			if (num == IntPtr.Zero && GetCursorPos(out var lpPoint))
			{
				num = MonitorFromPoint(lpPoint, 2u);
			}
			if (num == IntPtr.Zero)
			{
				num = MonitorFromWindow(_hwnd, 2u);
			}
		}
		catch
		{
		}
		_monitor = num;
		return num;
	}

	private void FitToMonitor()
	{
		if (_hwnd == IntPtr.Zero || _fitting)
		{
			return;
		}
		_fitting = true;
		try
		{
			nint num = ResolveMonitor();
			MONITORINFO lpmi = new MONITORINFO
			{
				cbSize = Marshal.SizeOf<MONITORINFO>()
			};
			if (num != IntPtr.Zero && GetMonitorInfo(num, ref lpmi))
			{
				RECT rcMonitor = lpmi.rcMonitor;
				int systemMetrics = GetSystemMetrics(76);
				int systemMetrics2 = GetSystemMetrics(77);
				int num2 = systemMetrics + GetSystemMetrics(78);
				int num3 = systemMetrics2 + GetSystemMetrics(79);
				if (rcMonitor.Left <= systemMetrics)
				{
					rcMonitor.Left -= 3;
				}
				if (rcMonitor.Top <= systemMetrics2)
				{
					rcMonitor.Top -= 3;
				}
				if (rcMonitor.Right >= num2)
				{
					rcMonitor.Right += 3;
				}
				if (rcMonitor.Bottom >= num3)
				{
					rcMonitor.Bottom += 3;
				}
				_target = rcMonitor;
				SetWindowPos(_hwnd, HWND_TOPMOST, rcMonitor.Left, rcMonitor.Top, rcMonitor.Right - rcMonitor.Left, rcMonitor.Bottom - rcMonitor.Top, 48u);
				Diag(lpmi.rcMonitor);
			}
		}
		catch
		{
		}
		finally
		{
			_fitting = false;
		}
	}

	private void Diag(RECT mon)
	{
		try
		{
			GetWindowRect(_hwnd, out var lpRect);
			GetClientRect(_hwnd, out var lpRect2);
			uint value = 0u;
			try
			{
				value = GetDpiForWindow(_hwnd);
			}
			catch
			{
			}
			string text = Path.Combine(Path.GetTempPath(), "CA05_display_fit.log");
			if (File.Exists(text) && new FileInfo(text).Length > 12000)
			{
				File.Delete(text);
			}
			File.AppendAllText(text, $"{DateTime.Now:HH:mm:ss.fff} dpi={value} monitor=({mon.Left},{mon.Top},{mon.Right},{mon.Bottom}) target=({_target.Left},{_target.Top},{_target.Right},{_target.Bottom}) window=({lpRect.Left},{lpRect.Top},{lpRect.Right},{lpRect.Bottom}) client={lpRect2.Right - lpRect2.Left}x{lpRect2.Bottom - lpRect2.Top}{Environment.NewLine}");
		}
		catch
		{
		}
	}

	private void EnsureFitted()
	{
		if (_hwnd == IntPtr.Zero || _fitting || _refitBudget <= 0)
		{
			return;
		}
		try
		{
			if (GetWindowRect(_hwnd, out var lpRect) && (lpRect.Left != _target.Left || lpRect.Top != _target.Top || lpRect.Right != _target.Right || lpRect.Bottom != _target.Bottom))
			{
				_refitBudget--;
				ScheduleRefit();
			}
		}
		catch
		{
		}
	}

	private void ScheduleRefit()
	{
		Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(FitToMonitor));
	}

	private void KeepTopmost()
	{
		if (_hwnd == IntPtr.Zero)
		{
			return;
		}
		try
		{
			SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, 19u);
		}
		catch
		{
		}
	}

	private void OnKeyDown(object sender, KeyEventArgs e)
	{
		switch ((e.Key == Key.System) ? e.SystemKey : e.Key)
		{
		case Key.Escape:
		case Key.Q:
			Close();
			e.Handled = true;
			break;
		case Key.D1:
		case Key.NumPad1:
			SetColorIndex(0);
			e.Handled = true;
			break;
		case Key.D2:
		case Key.NumPad2:
			SetColorIndex(1);
			e.Handled = true;
			break;
		case Key.D3:
		case Key.NumPad3:
			SetColorIndex(2);
			e.Handled = true;
			break;
		case Key.D4:
		case Key.NumPad4:
			SetColorIndex(3);
			e.Handled = true;
			break;
		case Key.D5:
		case Key.NumPad5:
			SetColorIndex(4);
			e.Handled = true;
			break;
		case Key.D6:
		case Key.NumPad6:
			SetColorIndex(5);
			e.Handled = true;
			break;
		case Key.D7:
		case Key.NumPad7:
			SetColorIndex(6);
			e.Handled = true;
			break;
		case Key.Return:
		case Key.Space:
		case Key.Next:
		case Key.Right:
		case Key.Down:
			NextColor();
			e.Handled = true;
			break;
		case Key.Back:
		case Key.Prior:
		case Key.Left:
		case Key.Up:
			PrevColor();
			e.Handled = true;
			break;
		}
	}

	private void SetColorIndex(int idx)
	{
		_index = (idx % Palette.Length + Palette.Length) % Palette.Length;
		VisitedColorsCount++;
		ApplyColor();
	}

	private void NextColor()
	{
		_index = (_index + 1) % Palette.Length;
		VisitedColorsCount++;
		ApplyColor();
	}

	private void PrevColor()
	{
		_index = (_index - 1 + Palette.Length) % Palette.Length;
		VisitedColorsCount++;
		ApplyColor();
	}

	private void ApplyColor()
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(Palette[_index].Color);
		solidColorBrush.Freeze();
		_surface.Background = solidColorBrush;
		Background = solidColorBrush;
	}

	[DllImport("user32.dll")]
	private static extern int GetWindowLong(nint hWnd, int nIndex);

	[DllImport("user32.dll")]
	private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

	[DllImport("user32.dll")]
	private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

	[DllImport("user32.dll")]
	private static extern bool GetClientRect(nint hWnd, out RECT lpRect);

	[DllImport("user32.dll")]
	private static extern uint GetDpiForWindow(nint hWnd);

	[DllImport("user32.dll")]
	private static extern nint MonitorFromWindow(nint hwnd, uint dwFlags);

	[DllImport("user32.dll")]
	private static extern nint MonitorFromPoint(POINT pt, uint dwFlags);

	[DllImport("user32.dll")]
	private static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFO lpmi);

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out POINT lpPoint);

	[DllImport("user32.dll")]
	private static extern int GetSystemMetrics(int nIndex);

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);
}
