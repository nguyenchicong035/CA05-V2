using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SysInfoWpf.Services;

internal sealed class LunarCalendarWindow : Window
{
	private sealed class Palette
	{
		public Brush Bg;

		public Brush Border;

		public Brush Text;

		public Brush Muted;

		public Brush Accent;

		public Brush OnAccent;

		public Brush Holiday;

		public Brush Special;

		public Brush Sunday;

		public Brush Hover;

		public Brush Panel;

		public Brush Solar;

		public Brush Lunar;

		public Brush Good;

		public Brush GoodBg;

		public Brush ChipBg;

		public Brush ClockBg;

		public Brush ClockBorder;

		public Brush Mine;
	}

	private struct MonRect
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private struct MonInfo
	{
		public int cbSize;

		public MonRect rcMonitor;

		public MonRect rcWork;

		public int dwFlags;
	}

	private struct MonPoint
	{
		public int X;

		public int Y;
	}

	private sealed record RowHelp(string Today, string What, string How);

	private sealed class UniformGrid7 : Panel
	{
		protected override Size MeasureOverride(Size available)
		{
			double num = 54.0;
			double num2 = 0.0;
			foreach (UIElement internalChild in InternalChildren)
			{
				internalChild.Measure(new Size(num, double.PositiveInfinity));
				num2 = Math.Max(num2, internalChild.DesiredSize.Height);
			}
			int num3 = (InternalChildren.Count + 6) / 7;
			return new Size(num * 7.0, num2 * (double)num3);
		}

		protected override Size ArrangeOverride(Size final)
		{
			double num = 54.0;
			double num2 = 0.0;
			foreach (UIElement internalChild in InternalChildren)
			{
				num2 = Math.Max(num2, internalChild.DesiredSize.Height);
			}
			for (int i = 0; i < InternalChildren.Count; i++)
			{
				InternalChildren[i].Arrange(new Rect((double)(i % 7) * num, (double)(i / 7) * num2, num, num2));
			}
			return final;
		}
	}

	private static LunarCalendarWindow _open;

	private static DateTime _closedAt;

	private static LunarCalendarWindow _inst;

	private static bool _prewarmQueued;

	internal static Action AfterPrewarm;

	private bool _light;

	private bool _dispose;

	private bool _hiding;

	private DateTime _activatedAt;

	private TranslateTransform _slide;

	private const uint SWP_NOSIZE = 1u;

	private const uint SWP_NOZORDER = 4u;

	private const uint SWP_NOACTIVATE = 16u;

	private Rect _work;

	private bool _refitting;

	private bool _refitPending;

	private double _fitHeight;

	private readonly Palette _p;

	private readonly DispatcherTimer _timer;

	private DateTime _today;

	private DateTime _month;

	private DateTime _selected;

	private readonly TextBlock _title = new TextBlock();

	private readonly TextBlock _sub = new TextBlock();

	private readonly UniformGrid7 _grid = new UniformGrid7();

	private readonly Grid _detail = new Grid();

	private readonly TextBlock _clock = new TextBlock();

	private readonly TextBlock _clockDate = new TextBlock();

	private readonly TextBlock _clockSec = new TextBlock();

	private readonly TextBlock _hourName = new TextBlock();

	private readonly TextBlock _hourCanChi = new TextBlock();

	private readonly TextBlock _hourTag = new TextBlock();

	private readonly Border _hourTagBox = new Border();

	private readonly TextBlock _weather = new TextBlock();

	private int _clockHour = -1;

	private const double CellSize = 54.0;

	private readonly Grid _cols = new Grid();

	private readonly StackPanel _colA = new StackPanel();

	private readonly StackPanel _colB = new StackPanel();

	private readonly DockPanel _monthHead = new DockPanel();

	private bool _wide;

	private static readonly (string Vi, string En)[] WeekDays = new (string, string)[7]
	{
		("Chủ Nhật", "Sunday"),
		("Thứ Hai", "Monday"),
		("Thứ Ba", "Tuesday"),
		("Thứ Tư", "Wednesday"),
		("Thứ Năm", "Thursday"),
		("Thứ Sáu", "Friday"),
		("Thứ Bảy", "Saturday")
	};

	private DateTime? _hover;

	private static int _tab;

	private readonly StackPanel _colC = new StackPanel();

	private static readonly Brush WxSun = Frozen(new SolidColorBrush(Color.FromRgb(245, 158, 11)));

	private static readonly Brush WxCloud = Frozen(new SolidColorBrush(Color.FromRgb(226, 232, 240)));

	private static readonly Brush WxCloudEdge = Frozen(new SolidColorBrush(Color.FromRgb(148, 163, 184)));

	private static readonly Brush WxRain = Frozen(new SolidColorBrush(Color.FromRgb(59, 130, 246)));

	private static readonly Brush WxBolt = Frozen(new SolidColorBrush(Color.FromRgb(250, 204, 21)));

	private static readonly Brush WxSnow = Frozen(new SolidColorBrush(Color.FromRgb(147, 197, 253)));

	private static readonly Geometry WxCloudGeo = Frozen(Geometry.Parse("M7,19 H17.5 A4,4 0 0 0 17.5,11 A5.5,5.5 0 0 0 7,10.5 A4.25,4.25 0 0 0 7,19 Z"));

	private static readonly Geometry WxBoltGeo = Frozen(Geometry.Parse("M12.8,14 L9.6,18.6 H12 L10.6,22.6 L15.2,16.8 H12.6 L14.2,14 Z"));

	private static DateTime? _wxDay = DateTime.Today;

	private static bool _airNearOpen;

	private (DateTime Day, DateTime Write, bool En) _cdKey;

	private List<LunarCountdownCard> _cd;

	private static readonly Brush DayCardBrush = Frozen(new LinearGradientBrush(Color.FromRgb(198, 40, 40), Color.FromRgb(142, 22, 16), 35.0));

	private static readonly Brush GlassChip = Frozen(new SolidColorBrush(Color.FromArgb(51, byte.MaxValue, byte.MaxValue, byte.MaxValue)));

	private static readonly Brush GoodChip = Frozen(new SolidColorBrush(Color.FromRgb(217, 247, 230)));

	private static readonly Brush GoodInk = Frozen(new SolidColorBrush(Color.FromRgb(11, 107, 58)));

	private static readonly Brush DayInk = Frozen(new SolidColorBrush(Color.FromRgb(122, 16, 16)));

	private static readonly Brush BandBrush = Frozen(new LinearGradientBrush(Color.FromRgb(211, 47, 47), Color.FromRgb(163, 26, 20), 0.0));

	private static readonly Brush Gold = Frozen(new SolidColorBrush(Color.FromRgb(byte.MaxValue, 213, 79)));

	private static readonly Brush FlagRed = Frozen(new SolidColorBrush(Color.FromRgb(218, 37, 29)));

	private static readonly Brush FlagStar = Frozen(new SolidColorBrush(Color.FromRgb(byte.MaxValue, byte.MaxValue, 0)));

	private DateTime _nextFor = DateTime.MinValue;

	private (VietHoliday Holiday, DateTime Date)? _next;

	private static bool En => LanguageManager.IsEnglish;

	public static bool IsOpen => _open != null;

	private static string L(string vi, string en)
	{
		if (!En)
		{
			return vi;
		}
		return en;
	}

	private static SolidColorBrush B(byte r, byte g, byte b)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromRgb(r, g, b));
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	private static Palette MakePalette(bool light)
	{
		if (!light)
		{
			return new Palette
			{
				Bg = B(32, 32, 32),
				Border = B(58, 58, 58),
				Text = B(242, 242, 242),
				Muted = B(173, 173, 173),
				Accent = B(76, 194, byte.MaxValue),
				OnAccent = B(0, 26, 46),
				Holiday = B(byte.MaxValue, 107, 107),
				Special = B(251, 191, 36),
				Sunday = B(byte.MaxValue, 138, 128),
				Hover = B(45, 45, 45),
				Panel = B(41, 41, 41),
				Solar = B(74, 222, 128),
				Lunar = B(byte.MaxValue, 134, 122),
				Good = B(74, 222, 128),
				GoodBg = B(28, 58, 40),
				ChipBg = B(51, 51, 51),
				ClockBg = Frozen(new LinearGradientBrush(Color.FromRgb(46, 38, 25), Color.FromRgb(37, 30, 19), 90.0)),
				ClockBorder = B(74, 60, 36),
				Mine = B(byte.MaxValue, 160, 64)
			};
		}
		return new Palette
		{
			Bg = B(249, 249, 249),
			Border = B(221, 221, 221),
			Text = B(27, 27, 27),
			Muted = B(95, 95, 95),
			Accent = B(0, 95, 184),
			OnAccent = Brushes.White,
			Holiday = B(196, 43, 28),
			Special = B(180, 83, 9),
			Sunday = B(196, 43, 28),
			Hover = B(234, 234, 234),
			Panel = B(byte.MaxValue, byte.MaxValue, byte.MaxValue),
			Solar = B(11, 122, 75),
			Lunar = B(180, 35, 24),
			Good = B(22, 163, 74),
			GoodBg = B(226, 245, 233),
			ChipBg = B(238, 238, 238),
			ClockBg = Frozen(new LinearGradientBrush(Color.FromRgb(byte.MaxValue, 248, 232), Color.FromRgb(252, 235, 201), 90.0)),
			ClockBorder = B(238, 217, 174),
			Mine = B(224, 106, 0)
		};
	}

	public static void Toggle(FrameworkElement anchor)
	{
		if (_open != null)
		{
			_open.HideNow();
		}
		else if (!((DateTime.Now - _closedAt).TotalMilliseconds < 350.0))
		{
			Get().ShowNear(anchor);
		}
	}

	public static void ShowFor(Window owner)
	{
		if (_open != null)
		{
			_open.Activate();
			return;
		}
		LunarCalendarWindow lunarCalendarWindow = Get();
		lunarCalendarWindow.BeginShow();
		lunarCalendarWindow.Left = -20000.0;
		lunarCalendarWindow.Top = -20000.0;
		lunarCalendarWindow.Show();
		try
		{
			Point point = ((owner != null && owner.IsVisible && owner.WindowState != WindowState.Minimized && PresentationSource.FromVisual(owner) != null) ? owner.PointToScreen(new Point(owner.ActualWidth / 2.0, owner.ActualHeight / 2.0)) : CursorPx());
			Rect work = lunarCalendarWindow.OnMonitor(point, out var fromDevice);
			lunarCalendarWindow.FitTo(work);
			Point point2 = fromDevice.Transform(point);
			lunarCalendarWindow.Left = Math.Max(work.Left + 8.0, Math.Min(point2.X - lunarCalendarWindow.ActualWidth / 2.0, work.Right - lunarCalendarWindow.ActualWidth - 8.0));
			lunarCalendarWindow.Top = Math.Max(work.Top + 8.0, Math.Min(point2.Y - lunarCalendarWindow.ActualHeight / 2.0, work.Bottom - lunarCalendarWindow.ActualHeight - 8.0));
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarCalendarWindow.PlaceOwner", ex);
		}
		lunarCalendarWindow.EndShow();
		lunarCalendarWindow.Activate();
	}

	public static bool ToggleAtClock(Rect clockPx, bool activate = true)
	{
		if (_open != null)
		{
			_open.HideNow();
			return false;
		}
		if ((DateTime.Now - _closedAt).TotalMilliseconds < 350.0)
		{
			return false;
		}
		Get().ShowAtClockRect(clockPx, activate);
		return true;
	}

	public static void ActivateOpen()
	{
		LunarCalendarWindow open = _open;
		if (open == null || !open.IsVisible || open._hiding)
		{
			return;
		}
		try
		{
			nint handle = new WindowInteropHelper(open).Handle;
			uint windowThreadProcessId = GetWindowThreadProcessId(GetForegroundWindow(), out var _);
			uint currentThreadId = GetCurrentThreadId();
			bool flag = windowThreadProcessId != 0 && windowThreadProcessId != currentThreadId && AttachThreadInput(currentThreadId, windowThreadProcessId, attach: true);
			open._activatedAt = DateTime.Now;
			try
			{
				SetForegroundWindow(handle);
				open.Activate();
			}
			finally
			{
				if (flag)
				{
					AttachThreadInput(currentThreadId, windowThreadProcessId, attach: false);
				}
			}
			open.Focus();
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarCalendarWindow.ActivateOpen", ex);
		}
	}

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);

	[DllImport("user32.dll")]
	private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);

	[DllImport("kernel32.dll")]
	private static extern uint GetCurrentThreadId();

	private static LunarCalendarWindow Get()
	{
		bool flag = true;
		try
		{
			flag = TrayIconRenderer.IsTaskbarLight();
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarCalendarWindow.Theme", ex);
		}
		if (_inst != null && _inst._light != flag)
		{
			LunarCalendarWindow inst = _inst;
			_inst = null;
			inst._dispose = true;
			try
			{
				inst.Close();
			}
			catch (Exception ex2)
			{
				Diag.Silent("LunarCalendarWindow.Rebuild", ex2);
			}
		}
		return _inst ?? (_inst = new LunarCalendarWindow(flag));
	}

	public static void PrewarmSoon()
	{
		if (_prewarmQueued)
		{
			return;
		}
		_prewarmQueued = true;
		DispatcherTimer t = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(3L)
		};
		t.Tick += (object? s, EventArgs e) =>
		{
			t.Stop();
			try
			{
				if (_open == null)
				{
					LunarCalendarWindow w = Get();
					if (!w.IsVisible)
					{
						w.ShowActivated = false;
						w.Left = -20000.0;
						w.Top = -20000.0;
						w.Show();
						w.UpdateLayout();
						w.Dispatcher.BeginInvoke((Action)(() =>
						{
							w.ShowActivated = true;
							if (_open != w)
							{
								w._hiding = true;
								try
								{
									w.Hide();
								}
								finally
								{
									w._hiding = false;
								}
							}
							try
							{
								AfterPrewarm?.Invoke();
							}
							catch (Exception ex2)
							{
								Diag.Silent("LunarCalendarWindow.AfterPrewarm", ex2);
							}
						}), DispatcherPriority.ContextIdle);
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("LunarCalendarWindow.Prewarm", ex);
			}
		};
		t.Start();
	}

	[DllImport("user32.dll")]
	private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out MonPoint pt);

	private static Point CursorPx()
	{
		if (!GetCursorPos(out var pt))
		{
			return new Point(0.0, 0.0);
		}
		return new Point(pt.X, pt.Y);
	}

	private Rect OnMonitor(Point px, out Matrix fromDevice)
	{
		fromDevice = Matrix.Identity;
		MonInfo info = new MonInfo
		{
			cbSize = Marshal.SizeOf<MonInfo>()
		};
		nint num = MonitorFromPoint(new MonPoint
		{
			X = (int)px.X,
			Y = (int)px.Y
		}, 2u);
		int num2;
		if (num != IntPtr.Zero)
		{
			num2 = (GetMonitorInfo(num, ref info) ? 1 : 0);
			if (num2 != 0)
			{
				SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, info.rcWork.Left, info.rcWork.Top, 0, 0, 21u);
			}
		}
		else
		{
			num2 = 0;
		}
		UpdateLayout();
		PresentationSource presentationSource = PresentationSource.FromVisual(this);
		if (presentationSource?.CompositionTarget != null)
		{
			fromDevice = presentationSource.CompositionTarget.TransformFromDevice;
		}
		if (num2 == 0)
		{
			return SystemParameters.WorkArea;
		}
		return new Rect(fromDevice.Transform(new Point(info.rcWork.Left, info.rcWork.Top)), fromDevice.Transform(new Point(info.rcWork.Right, info.rcWork.Bottom)));
	}

	private static Box ToBox(Rect r)
	{
		return new Box(r.X, r.Y, r.Width, r.Height);
	}

	private void FitTo(Rect work)
	{
		_work = work;
		if (_refitting)
		{
			return;
		}
		object content = Content;
		FrameworkElement root = content as FrameworkElement;
		if (root == null)
		{
			return;
		}
		_refitting = true;
		try
		{
			root.LayoutTransform = Transform.Identity;
			TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
			double mw;
			double mh;
			if (!(work.Width <= 0.0) && !(work.Height <= 0.0))
			{
				Thickness margin = root.Margin;
				mw = margin.Left + margin.Right;
				mh = margin.Top + margin.Bottom;
				double num = ScaleFor(wide: true);
				if (num < 0.97)
				{
					double num2 = ScaleFor(wide: false);
					num = ((!(num2 > num + 0.03)) ? ScaleFor(wide: true) : num2);
				}
				UpdateLayout();
				if (!(num >= 0.995))
				{
					num = Math.Max(0.5, num);
					root.LayoutTransform = new ScaleTransform(num, num);
					TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
					UpdateLayout();
				}
			}
			double ScaleFor(bool wide)
			{
				SetWide(wide);
				root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
				double num3 = root.DesiredSize.Width - mw;
				double num4 = root.DesiredSize.Height - mh;
				if (num3 <= 0.0 || num4 <= 0.0)
				{
					return 1.0;
				}
				return Math.Min(1.0, Math.Min((work.Height - 16.0 - mh) / num4, (work.Width - 16.0 - mw) / num3));
			}
		}
		finally
		{
			_refitting = false;
			_fitHeight = ActualHeight;
		}
	}

	private bool Overflows()
	{
		if (!(Top < _work.Top - 6.0) && !(Top + ActualHeight > _work.Bottom + 12.0) && !(Left < _work.Left - 6.0))
		{
			return Left + ActualWidth > _work.Right + 12.0;
		}
		return true;
	}

	private void EnsureInWork(bool keepBottom)
	{
		if (!IsVisible || Top <= -10000.0 || _work.Height <= 0.0 || _refitting)
		{
			return;
		}
		try
		{
			double num = Math.Min(Top + ActualHeight, _work.Bottom + 10.0);
			if (ActualHeight > _work.Height + 12.0 || ActualWidth > _work.Width + 12.0)
			{
				FitTo(_work);
				if (keepBottom)
				{
					Top = num - ActualHeight;
				}
			}
			double num2 = Math.Max(_work.Top - 4.0, Math.Min(Top, _work.Bottom - ActualHeight + 10.0));
			double num3 = Math.Max(_work.Left - 4.0, Math.Min(Left, _work.Right - ActualWidth + 10.0));
			if (Math.Abs(num2 - Top) > 0.5)
			{
				Top = num2;
			}
			if (Math.Abs(num3 - Left) > 0.5)
			{
				Left = num3;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarCalendarWindow.EnsureInWork", ex);
		}
	}

	private void HideNow()
	{
		if (!_hiding && IsVisible)
		{
			_hiding = true;
			try
			{
				_timer.Stop();
				Hide();
			}
			finally
			{
				_hiding = false;
			}
			if (_open == this)
			{
				_open = null;
			}
			_closedAt = DateTime.Now;
		}
	}

	private void BeginShow()
	{
		DateTime dateTime = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
		if (_today != DateTime.Today || _selected != DateTime.Today || _month != dateTime)
		{
			_today = DateTime.Today;
			_selected = _today;
			_month = dateTime;
			Render();
		}
		_clockHour = -1;
		RenderClock();
		RenderWeather();
		if (_wxDay != DateTime.Today)
		{
			_wxDay = DateTime.Today;
			RenderSide();
		}
		LunarWeatherService.RefreshAsync();
		BeginAnimation(UIElement.OpacityProperty, null);
		_slide.BeginAnimation(TranslateTransform.YProperty, null);
		Opacity = 0.0;
		_slide.Y = 8.0;
	}

	private void EndShow()
	{
		_open = this;
		_timer.Start();
		Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, (Action)(() =>
		{
			EnsureInWork(keepBottom: true);
			Diag.Log("LunarCalendar", "Info", $"show work={_work} size={ActualWidth:0}x{ActualHeight:0} at={Left:0},{Top:0}");
		}));
		CubicEase easingFunction = new CubicEase
		{
			EasingMode = EasingMode.EaseOut
		};
		BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(150L))
		{
			EasingFunction = easingFunction
		});
		_slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(150L))
		{
			EasingFunction = easingFunction
		});
	}

	public static Border DayCard(DateTime day, string hint)
	{
		bool light = true;
		try
		{
			light = TrayIconRenderer.IsTaskbarLight();
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarCalendarWindow.TipTheme", ex);
		}
		Palette palette = MakePalette(light);
		bool en = En;
		LunarDate l = VietLunarCalendar.ToLunar(day);
		(string, bool) tuple = VietLunarCalendar.DayGod(day, l, en);
		string value = MonthLabel(l, en);
		string value2 = VietLunarCalendar.YearName(l.Year, en);
		string text = VietLunarCalendar.DayName(day, en);
		string text2 = VietLunarCalendar.MonthName(l.Month, l.Year, en);
		string text3 = VietLunarCalendar.SolarTerm(day, en);
		string text4 = VietLunarCalendar.DayElement(day, en);
		StackPanel sp = new StackPanel
		{
			MaxWidth = 400.0
		};
		TextElement.SetFontFamily(sp, new FontFamily("Segoe UI Variable Text, Segoe UI, Tahoma"));
		T(L($"Âm lịch {l.Day}/{value} năm {value2}", $"Lunar {l.Day}/{value}, {value2}"), 17.0, palette.Lunar, FontWeights.Bold, 0.0);
		T(L("Ngày " + text + " · tháng " + text2, "Day " + text + " · month " + text2), 14.5, palette.Text, FontWeights.Normal);
		T(tuple.Item2 ? L("● Ngày hoàng đạo · " + tuple.Item1, "● Auspicious day · " + tuple.Item1) : L("● Ngày hắc đạo · " + tuple.Item1, "● Inauspicious day · " + tuple.Item1), 14.5, tuple.Item2 ? palette.Good : palette.Muted, FontWeights.SemiBold, 3.0);
		T(L("Mệnh " + text4 + " · tiết " + text3, "Element " + text4 + " · term " + text3), 14.5, palette.Text, FontWeights.Normal);
		VietPhongThuy.Truc truc = VietPhongThuy.TrucOf(day, l, en);
		var (value3, value4) = VietPhongThuy.Directions(day, en);
		T(L($"Trực {truc.Name} · sao {VietPhongThuy.StarOf(day, en).Name} · Hỷ thần {value3} · Tài thần {value4}", $"{truc.Name} · star {VietPhongThuy.StarOf(day, en).Name} · Joy {value3} · Wealth {value4}"), 14.5, palette.Text, FontWeights.Normal);
		foreach (VietHoliday item in VietLunarCalendar.Holidays(day, l))
		{
			T("★ " + item.Label(en), 14.5, palette.Holiday, FontWeights.SemiBold, 3.0);
		}
		foreach (LunarReminder item2 in LunarReminderLogic.On(LunarReminderStore.Cached(), day))
		{
			string text5 = LunarReminderLogic.Ordinal(item2, day, en);
			sp.Children.Add(MineBox(KindIcon(item2.Kind), L("Hôm nay: " + item2.Title, "Today: " + item2.Title), LunarReminderLogic.KindName(item2.Kind, en) + ((text5.Length > 0) ? (" · " + text5) : ""), palette.Mine, palette.Text, 14.5));
		}
		(LunarReminder, DateTime)? tuple3 = LunarReminderLogic.Next(LunarReminderStore.Cached(), day.AddDays(1.0), 14);
		if (tuple3.HasValue)
		{
			int days = (tuple3.Value.Item2 - day).Days;
			string text6 = LunarReminderLogic.Ordinal(tuple3.Value.Item1, tuple3.Value.Item2, en);
			sp.Children.Add(MineBox("\ud83d\udd14", (days == 1) ? L("Ngày mai: " + tuple3.Value.Item1.Title, "Tomorrow: " + tuple3.Value.Item1.Title) : L($"Còn {days} ngày: {tuple3.Value.Item1.Title}", $"In {days} days: {tuple3.Value.Item1.Title}"), $"{tuple3.Value.Item2:dd/MM/yyyy}" + ((text6.Length > 0) ? (" · " + text6) : ""), palette.Mine, palette.Text, 13.5));
		}
		sp.Children.Add(new Border
		{
			Height = 1.0,
			Background = palette.Border,
			Margin = new Thickness(0.0, 8.0, 0.0, 5.0)
		});
		T(hint, 13.0, palette.Muted, FontWeights.Normal, 0.0);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		FrameworkElement frameworkElement = Flag(20.0);
		frameworkElement.VerticalAlignment = VerticalAlignment.Center;
		frameworkElement.Margin = new Thickness(0.0, 0.0, 7.0, 0.0);
		stackPanel.Children.Add(frameworkElement);
		stackPanel.Children.Add(new TextBlock
		{
			Text = L("Tác giả: Nguyễn Chí Công", "By Nguyễn Chí Công"),
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = palette.Text,
			VerticalAlignment = VerticalAlignment.Center
		});
		sp.Children.Add(stackPanel);
		TextBlock web = new TextBlock
		{
			Text = "hoangngocquanganh.com ↗",
			FontSize = 14.0,
			Foreground = palette.Lunar,
			Cursor = Cursors.Hand,
			Margin = new Thickness(27.0, 1.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Left
		};
		web.MouseEnter += (object s, MouseEventArgs e) =>
		{
			web.TextDecorations = TextDecorations.Underline;
		};
		web.MouseLeave += (object s, MouseEventArgs e) =>
		{
			web.TextDecorations = null;
		};
		web.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			try
			{
				Process.Start(new ProcessStartInfo("https://hoangngocquanganh.com/")
				{
					UseShellExecute = true
				});
			}
			catch (Exception ex2)
			{
				Diag.Silent("LunarCalendarWindow.CardLink", ex2);
			}
			e.Handled = true;
		};
		sp.Children.Add(web);
		return new Border
		{
			Child = sp,
			Background = palette.Bg,
			BorderBrush = palette.Border,
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(13.0, 9.0, 13.0, 10.0),
			CornerRadius = new CornerRadius(8.0),
			Margin = new Thickness(6.0),
			Effect = new DropShadowEffect
			{
				BlurRadius = 10.0,
				ShadowDepth = 1.0,
				Opacity = 0.3,
				Color = Colors.Black
			}
		};
		TextBlock T(string text7, double size, Brush fg, FontWeight w, double top = 1.0)
		{
			TextBlock textBlock = new TextBlock
			{
				Text = text7,
				FontSize = size,
				Foreground = fg,
				FontWeight = w,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, top, 0.0, 0.0)
			};
			sp.Children.Add(textBlock);
			return textBlock;
		}
	}

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint hwnd);

	[DllImport("user32.dll")]
	private static extern nint MonitorFromPoint(MonPoint pt, uint flags);

	[DllImport("user32.dll")]
	private static extern bool GetMonitorInfo(nint hMonitor, ref MonInfo info);

	private static Rect WorkAreaDip(Point px, Matrix fromDevice)
	{
		MonInfo info = new MonInfo
		{
			cbSize = Marshal.SizeOf<MonInfo>()
		};
		nint num = MonitorFromPoint(new MonPoint
		{
			X = (int)px.X,
			Y = (int)px.Y
		}, 2u);
		if (num == IntPtr.Zero || !GetMonitorInfo(num, ref info))
		{
			return SystemParameters.WorkArea;
		}
		return new Rect(fromDevice.Transform(new Point(info.rcWork.Left, info.rcWork.Top)), fromDevice.Transform(new Point(info.rcWork.Right, info.rcWork.Bottom)));
	}

	public static void CloseOpen()
	{
		try
		{
			_open?.HideNow();
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarCalendarWindow.CloseOpen", ex);
		}
	}

	public static void DayChanged()
	{
		try
		{
			_open?.CheckToday();
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarCalendarWindow.DayChanged", ex);
		}
	}

	private LunarCalendarWindow(bool light)
	{
		_light = light;
		_p = MakePalette(light);
		_today = DateTime.Today;
		_selected = _today;
		_month = new DateTime(_today.Year, _today.Month, 1);
		Title = L("Lịch âm", "Lunar calendar");
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		ResizeMode = ResizeMode.NoResize;
		ShowInTaskbar = false;
		Topmost = true;
		SizeToContent = SizeToContent.WidthAndHeight;
		SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			double num = e.NewSize.Height - e.PreviousSize.Height;
			if (!_refitting)
			{
				if (IsVisible && Top > -10000.0 && e.PreviousSize.Height > 0.0 && num > 0.0)
				{
					Top -= num;
				}
				if (!_refitPending && IsVisible && Top > -10000.0 && _work.Height > 0.0 && Overflows())
				{
					_refitPending = true;
					Dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)(() =>
					{
						_refitPending = false;
						EnsureInWork(keepBottom: true);
					}));
				}
			}
		};
		FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI, Tahoma");
		UseLayoutRounding = true;
		SnapsToDevicePixels = true;
		TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
		Content = BuildShell();
		Render();
		PreviewKeyDown += OnKey;
		Deactivated += (object? s, EventArgs e) =>
		{
			if (!((DateTime.Now - _activatedAt).TotalMilliseconds < 600.0))
			{
				HideNow();
			}
		};
		Closing += (object? s, CancelEventArgs e) =>
		{
			if (!_dispose && !Dispatcher.HasShutdownStarted)
			{
				e.Cancel = true;
				HideNow();
			}
		};
		Action onWeather = () =>
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				if (!IsVisible)
				{
					_wxDay = DateTime.MinValue;
				}
				else
				{
					RenderWeather();
					RenderSide();
				}
			}));
		};
		LunarWeatherService.Updated += onWeather;
		Closed += (object? s, EventArgs e) =>
		{
			LunarWeatherService.Updated -= onWeather;
			_timer.Stop();
			if (_open == this)
			{
				_open = null;
			}
			if (_inst == this)
			{
				_inst = null;
			}
		};
		_timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1L)
		};
		_timer.Tick += (object? s, EventArgs e) =>
		{
			CheckToday();
			RenderClock();
		};
		Opacity = 0.0;
		_slide = new TranslateTransform(0.0, 8.0);
		((FrameworkElement)Content).RenderTransform = _slide;
	}

	private void ShowNear(FrameworkElement anchor)
	{
		BeginShow();
		Left = -20000.0;
		Top = -20000.0;
		Show();
		try
		{
			int num;
			Point point;
			if (anchor != null)
			{
				num = ((PresentationSource.FromVisual(anchor) != null) ? 1 : 0);
				if (num != 0)
				{
					point = anchor.PointToScreen(new Point(0.0, 0.0));
					goto IL_0060;
				}
			}
			else
			{
				num = 0;
			}
			point = CursorPx();
			goto IL_0060;
			IL_0060:
			Point point2 = point;
			Point point3 = ((num != 0) ? anchor.PointToScreen(new Point(anchor.ActualWidth, anchor.ActualHeight)) : point2);
			Point px = new Point((point2.X + point3.X) / 2.0, (point2.Y + point3.Y) / 2.0);
			Rect rect = OnMonitor(px, out var fromDevice);
			FitTo(rect);
			Box anchor2 = ToBox(new Rect(fromDevice.Transform(point2), fromDevice.Transform(point3)));
			Box work = ToBox(rect);
			(Left, Top) = TrayPopupPlacement.Place(anchor2, work, ActualWidth, ActualHeight, TrayPopupPlacement.EdgeFromAnchor(anchor2, work), 12.0, 8.0);
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarCalendarWindow.Place", ex);
		}
		EndShow();
		Activate();
		try
		{
			SetForegroundWindow(new WindowInteropHelper(this).Handle);
		}
		catch (Exception)
		{
		}
		Focus();
	}

	private void ShowAtClockRect(Rect clockPx, bool activate = true)
	{
		BeginShow();
		Left = -20000.0;
		Top = -20000.0;
		ShowActivated = activate;
		Show();
		ShowActivated = true;
		try
		{
			int num;
			Point point;
			if (!clockPx.IsEmpty)
			{
				num = ((clockPx.Width > 0.0) ? 1 : 0);
				if (num != 0)
				{
					point = new Point(clockPx.X + clockPx.Width / 2.0, clockPx.Y + clockPx.Height / 2.0);
					goto IL_0097;
				}
			}
			else
			{
				num = 0;
			}
			point = CursorPx();
			goto IL_0097;
			IL_0097:
			Point px = point;
			Rect rect = OnMonitor(px, out var fromDevice);
			FitTo(rect);
			Box work = ToBox(rect);
			TaskbarEdge taskbarEdge = TaskbarDock.GetEdge();
			Rect r = new Rect((taskbarEdge == TaskbarEdge.Left) ? rect.Left : rect.Right, (taskbarEdge == TaskbarEdge.Top) ? rect.Top : rect.Bottom, 0.0, 0.0);
			if (num != 0)
			{
				r = new Rect(fromDevice.Transform(clockPx.TopLeft), fromDevice.Transform(clockPx.BottomRight));
				taskbarEdge = TrayPopupPlacement.EdgeFromAnchor(ToBox(r), work);
			}
			if (num != 0 && (taskbarEdge == TaskbarEdge.Bottom || taskbarEdge == TaskbarEdge.Top))
			{
				r.Offset(10.0, 0.0);
			}
			var (val, val2) = TrayPopupPlacement.Place(ToBox(r), work, ActualWidth, ActualHeight, taskbarEdge, -6.0, -10.0, alignRight: true);
			if (taskbarEdge == TaskbarEdge.Bottom || taskbarEdge == TaskbarEdge.Top)
			{
				val = rect.Right - ActualWidth + 10.0;
			}
			Left = Math.Max(rect.Left - 4.0, val);
			Top = Math.Max(rect.Top - 4.0, val2);
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarCalendarWindow.PlaceClock", ex);
		}
		EndShow();
		if (activate)
		{
			Activate();
			try
			{
				SetForegroundWindow(new WindowInteropHelper(this).Handle);
			}
			catch (Exception)
			{
			}
			Focus();
		}
	}

	private void CheckToday()
	{
		if (!(DateTime.Today == _today))
		{
			bool flag = _selected == _today;
			_today = DateTime.Today;
			if (flag)
			{
				_selected = _today;
				_month = new DateTime(_today.Year, _today.Month, 1);
			}
			Render();
		}
	}

	private UIElement BuildShell()
	{
		StackPanel colA = _colA;
		StackPanel colA2 = _colA;
		StackPanel colB = _colB;
		double num = (_colC.Width = 378.0);
		double width = (colB.Width = num);
		colA2.Width = width;
		_cols.Margin = new Thickness(14.0, 12.0, 14.0, 12.0);
		for (int i = 0; i < 3; i++)
		{
			_cols.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			_cols.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
		}
		_cols.Children.Add(_colA);
		_cols.Children.Add(_colB);
		_cols.Children.Add(_colC);
		SetWide(wide: false);
		FontFamily fontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
		_clock.FontSize = 40.0;
		_clock.FontWeight = FontWeights.SemiBold;
		_clock.Foreground = _p.Lunar;
		_clock.FontFamily = fontFamily;
		_clockSec.FontSize = 20.0;
		_clockSec.FontWeight = FontWeights.SemiBold;
		_clockSec.Foreground = _p.Lunar;
		_clockSec.Opacity = 0.6;
		_clockSec.FontFamily = fontFamily;
		_clockSec.Margin = new Thickness(2.0, 0.0, 0.0, 7.0);
		_clockSec.VerticalAlignment = VerticalAlignment.Bottom;
		Typography.SetNumeralAlignment(_clock, FontNumeralAlignment.Tabular);
		Typography.SetNumeralAlignment(_clockSec, FontNumeralAlignment.Tabular);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(_clock);
		stackPanel.Children.Add(_clockSec);
		_clockDate.FontSize = 12.5;
		_clockDate.Foreground = _p.Text;
		_clockDate.FontWeight = FontWeights.SemiBold;
		_clockDate.Margin = new Thickness(1.0, -2.0, 0.0, 0.0);
		_clockDate.TextTrimming = TextTrimming.CharacterEllipsis;
		_hourName.FontSize = 15.0;
		_hourName.FontWeight = FontWeights.Bold;
		_hourName.Foreground = _p.Lunar;
		_hourName.HorizontalAlignment = HorizontalAlignment.Right;
		_hourCanChi.FontSize = 11.5;
		_hourCanChi.Foreground = _p.Muted;
		_hourCanChi.HorizontalAlignment = HorizontalAlignment.Right;
		_hourTag.FontSize = 11.0;
		_hourTag.FontWeight = FontWeights.SemiBold;
		_hourTagBox.CornerRadius = new CornerRadius(8.0);
		_hourTagBox.Padding = new Thickness(7.0, 1.0, 7.0, 2.0);
		_hourTagBox.Margin = new Thickness(0.0, 3.0, 0.0, 0.0);
		_hourTagBox.HorizontalAlignment = HorizontalAlignment.Right;
		_hourTagBox.Child = _hourTag;
		StackPanel stackPanel2 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel2.Children.Add(_hourName);
		stackPanel2.Children.Add(_hourCanChi);
		stackPanel2.Children.Add(_hourTagBox);
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.Children.Add(stackPanel);
		_weather.FontSize = 12.0;
		_weather.Foreground = _p.Text;
		_weather.Margin = new Thickness(1.0, 3.0, 0.0, 0.0);
		_weather.TextTrimming = TextTrimming.CharacterEllipsis;
		_weather.Cursor = Cursors.Hand;
		ToolTipService.SetShowDuration(_weather, 60000);
		_weather.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
		};
		_weather.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
			ShowWeatherMenu();
		};
		Grid.SetRow(_weather, 2);
		Grid.SetColumnSpan(_weather, 2);
		grid.Children.Add(_weather);
		Grid.SetRow(_clockDate, 1);
		grid.Children.Add(_clockDate);
		Grid.SetColumn(stackPanel2, 1);
		Grid.SetRowSpan(stackPanel2, 2);
		grid.Children.Add(stackPanel2);
		Border border = new Border
		{
			Background = _p.ClockBg,
			BorderBrush = _p.ClockBorder,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(12.0, 4.0, 12.0, 9.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
			Child = grid,
			Cursor = Cursors.SizeAll,
			ToolTip = L("Giữ chuột để kéo lịch đi chỗ khác", "Hold and drag to move the calendar")
		};
		border.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			if (e.ButtonState != MouseButtonState.Pressed)
			{
				return;
			}
			e.Handled = true;
			try
			{
				DragMove();
			}
			catch (InvalidOperationException)
			{
			}
		};
		border.MouseRightButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
			ShowWeatherMenu();
		};
		colA.Children.Add(border);
		RenderClock();
		RenderWeather();
		_detail.Height = 400.0;
		_detail.ClipToBounds = true;
		_detail.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		_detail.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		colA.Children.Add(_detail);
		colA = _colB;
		DockPanel monthHead = _monthHead;
		monthHead.Margin = new Thickness(0.0, 12.0, 0.0, 0.0);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel3.Children.Add(MakeButton("‹", L("Tháng trước (PageUp)", "Previous month (PageUp)"), () =>
		{
			ShiftMonth(-1);
		}, 30.0));
		stackPanel3.Children.Add(MakeButton(L("Hôm nay", "Today"), L("Về hôm nay (Home)", "Back to today (Home)"), GoToday, 0.0));
		stackPanel3.Children.Add(MakeButton("›", L("Tháng sau (PageDown)", "Next month (PageDown)"), () =>
		{
			ShiftMonth(1);
		}, 30.0));
		DockPanel.SetDock(stackPanel3, Dock.Right);
		monthHead.Children.Add(stackPanel3);
		_title.FontSize = 16.0;
		_title.FontWeight = FontWeights.SemiBold;
		_title.Foreground = _p.Text;
		_title.VerticalAlignment = VerticalAlignment.Center;
		_title.TextTrimming = TextTrimming.CharacterEllipsis;
		monthHead.Children.Add(_title);
		colA.Children.Add(monthHead);
		_sub.FontSize = 12.0;
		_sub.Foreground = _p.Lunar;
		_sub.Margin = new Thickness(0.0, 1.0, 0.0, 8.0);
		_sub.TextTrimming = TextTrimming.CharacterEllipsis;
		colA.Children.Add(_sub);
		UniformGrid7 uniformGrid = new UniformGrid7();
		string[] array = new string[7] { "T2", "T3", "T4", "T5", "T6", "T7", "CN" };
		string[] array2 = new string[7] { "Mo", "Tu", "We", "Th", "Fr", "Sa", "Su" };
		for (int num4 = 0; num4 < 7; num4++)
		{
			uniformGrid.Children.Add(new TextBlock
			{
				Text = (En ? array2[num4] : array[num4]),
				FontSize = 12.0,
				FontWeight = FontWeights.SemiBold,
				TextAlignment = TextAlignment.Center,
				Foreground = ((num4 == 6) ? _p.Sunday : _p.Muted),
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
			});
		}
		colA.Children.Add(uniformGrid);
		_grid.MouseWheel += (object s, MouseWheelEventArgs e) =>
		{
			ShiftMonth((e.Delta <= 0) ? 1 : (-1));
			e.Handled = true;
		};
		_grid.MouseLeave += (object s, MouseEventArgs e) =>
		{
			ShowDetailFor(null);
		};
		colA.Children.Add(_grid);
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		wrapPanel.Children.Add(LegendItem(new Ellipse
		{
			Width = 6.0,
			Height = 6.0,
			Fill = _p.Good
		}, L("Ngày hoàng đạo", "Auspicious day")));
		wrapPanel.Children.Add(LegendItem(new TextBlock
		{
			Text = "1/10",
			FontSize = 10.0,
			Foreground = _p.Special,
			FontWeight = FontWeights.SemiBold
		}, L("Mùng 1, Rằm", "1st, 15th")));
		wrapPanel.Children.Add(LegendItem(new Border
		{
			Width = 10.0,
			Height = 10.0,
			CornerRadius = new CornerRadius(3.0),
			BorderBrush = _p.Holiday,
			BorderThickness = new Thickness(1.0)
		}, L("Ngày lễ", "Holiday")));
		wrapPanel.Children.Add(LegendItem(new Ellipse
		{
			Width = 6.0,
			Height = 6.0,
			Fill = _p.Mine
		}, L("Ngày nhắc", "Reminder")));
		colA.Children.Add(wrapPanel);
		WrapPanel tools = new WrapPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		ToolChip(L("\ud83d\udd14 Nhắc ngày giỗ, sinh nhật", "\ud83d\udd14 Reminders"), LunarToolsWindow.Tab.Reminders);
		ToolChip(L("\ud83d\udc9a Nhắc nhở, sức khỏe", "\ud83d\udc9a Health"), LunarToolsWindow.Tab.Health);
		ToolChip(L("⇄ Đổi ngày", "⇄ Convert"), LunarToolsWindow.Tab.Convert);
		ToolChip(L("☯ Xem tuổi", "☯ Age"), LunarToolsWindow.Tab.Age);
		ToolChip(L("★ Ngày tốt", "★ Good days"), LunarToolsWindow.Tab.GoodDays);
		colA.Children.Add(tools);
		string toolTip = L("Giờ Việt Nam UTC+7 (trước 1968: UTC+8) · tính ngay trên máy, không cần mạng", "Vietnam time UTC+7 (UTC+8 before 1968) · computed offline");
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			LastChildFill = false
		};
		TextBlock element = new TextBlock
		{
			Text = "UTC+7",
			FontSize = 11.0,
			Foreground = _p.Muted,
			VerticalAlignment = VerticalAlignment.Center,
			ToolTip = toolTip
		};
		DockPanel.SetDock(element, Dock.Right);
		dockPanel.Children.Add(element);
		TextBlock textBlock = MakeLink(L("Cài đặt ngày và giờ", "Date & time settings"), "ms-settings:dateandtime", 12.0);
		textBlock.ToolTip = toolTip;
		dockPanel.Children.Add(textBlock);
		colA.Children.Add(dockPanel);
		colA.Children.Add(AuthorCard());
		return new Border
		{
			Background = _p.Bg,
			BorderBrush = _p.Border,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			Margin = new Thickness(10.0),
			Child = _cols,
			Effect = new DropShadowEffect
			{
				BlurRadius = 14.0,
				ShadowDepth = 2.0,
				Opacity = 0.35,
				Color = Colors.Black
			}
		};
		void ToolChip(string text, LunarToolsWindow.Tab tab)
		{
			Brush idle = Tint(_p.Accent, 0.09);
			Brush hot = Tint(_p.Accent, 0.18);
			Border b = new Border
			{
				Background = idle,
				CornerRadius = new CornerRadius(8.0),
				Padding = new Thickness(9.0, 4.0, 9.0, 5.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 6.0),
				Cursor = Cursors.Hand,
				Child = new TextBlock
				{
					Text = text,
					FontSize = 12.5,
					FontWeight = FontWeights.SemiBold,
					Foreground = _p.Accent
				}
			};
			b.MouseEnter += (object s, MouseEventArgs e) =>
			{
				b.Background = hot;
			};
			b.MouseLeave += (object s, MouseEventArgs e) =>
			{
				b.Background = idle;
			};
			b.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				e.Handled = true;
				HideNow();
				LunarToolsWindow.Open(tab);
			};
			tools.Children.Add(b);
		}
	}

	private void SetWide(bool wide)
	{
		_wide = wide;
		Grid.SetRow(_colB, (!wide) ? 1 : 0);
		Grid.SetColumn(_colB, wide ? 1 : 0);
		_colB.Margin = new Thickness(wide ? 20 : 0, 0.0, 0.0, 0.0);
		Grid.SetRow(_colC, (!wide) ? 2 : 0);
		Grid.SetColumn(_colC, wide ? 2 : 0);
		_colC.Margin = new Thickness(wide ? 20 : 0, (!wide) ? 14 : 0, 0.0, 0.0);
		_monthHead.Margin = new Thickness(0.0, (!wide) ? 12 : 0, 0.0, 0.0);
		_cols.InvalidateMeasure();
		(_cols.Parent as UIElement)?.InvalidateMeasure();
	}

	private Border MakeButton(string text, string tip, Action act, double width)
	{
		Border b = new Border
		{
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness((!(width > 0.0)) ? 10 : 0, 3.0, (!(width > 0.0)) ? 10 : 0, 4.0),
			Margin = new Thickness(2.0, 0.0, 0.0, 0.0),
			Background = Brushes.Transparent,
			Cursor = Cursors.Hand,
			ToolTip = tip,
			MinWidth = width,
			Child = new TextBlock
			{
				Text = text,
				FontSize = ((width > 0.0) ? 17.0 : 12.5),
				Foreground = _p.Text,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			}
		};
		b.MouseEnter += (object s, MouseEventArgs e) =>
		{
			b.Background = _p.Hover;
		};
		b.MouseLeave += (object s, MouseEventArgs e) =>
		{
			b.Background = Brushes.Transparent;
		};
		b.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			try
			{
				act();
			}
			catch (Exception ex)
			{
				Diag.Silent("LunarCalendarWindow.Button", ex);
			}
			e.Handled = true;
		};
		return b;
	}

	private TextBlock MakeLink(string text, string target, double size)
	{
		TextBlock link = new TextBlock
		{
			Text = text,
			FontSize = size,
			Foreground = _p.Accent,
			Cursor = Cursors.Hand,
			VerticalAlignment = VerticalAlignment.Center
		};
		link.MouseEnter += (object s, MouseEventArgs e) =>
		{
			link.TextDecorations = TextDecorations.Underline;
		};
		link.MouseLeave += (object s, MouseEventArgs e) =>
		{
			link.TextDecorations = null;
		};
		link.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			try
			{
				Process.Start(new ProcessStartInfo(target)
				{
					UseShellExecute = true
				});
			}
			catch (Exception ex)
			{
				Diag.Silent("LunarCalendarWindow.Link", ex);
			}
			Close();
			e.Handled = true;
		};
		return link;
	}

	private UIElement AuthorCard()
	{
		Brush idle = Tint(_p.Accent, 0.07);
		Brush hover = Tint(_p.Accent, 0.15);
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		FrameworkElement frameworkElement = Flag(24.0);
		frameworkElement.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
		frameworkElement.ToolTip = null;
		grid.Children.Add(frameworkElement);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = L("Tác giả: Nguyễn Chí Công", "By Nguyễn Chí Công"),
			FontSize = 12.5,
			FontWeight = FontWeights.Bold,
			Foreground = _p.Text
		});
		TextBlock site = new TextBlock
		{
			Text = "hoangngocquanganh.com",
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = _p.Accent
		};
		stackPanel.Children.Add(site);
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		TextBlock element = new TextBlock
		{
			Text = "↗",
			FontSize = 16.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = _p.Accent,
			VerticalAlignment = VerticalAlignment.Center
		};
		Grid.SetColumn(element, 2);
		grid.Children.Add(element);
		Border card = new Border
		{
			Background = idle,
			BorderBrush = Tint(_p.Accent, 0.3),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(10.0, 6.0, 10.0, 7.0),
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Cursor = Cursors.Hand,
			Child = grid,
			ToolTip = L("Mở trang web tác giả", "Open the author's website")
		};
		card.MouseEnter += (object s, MouseEventArgs e) =>
		{
			card.Background = hover;
			site.TextDecorations = TextDecorations.Underline;
		};
		card.MouseLeave += (object s, MouseEventArgs e) =>
		{
			card.Background = idle;
			site.TextDecorations = null;
		};
		card.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			try
			{
				Process.Start(new ProcessStartInfo("https://hoangngocquanganh.com/")
				{
					UseShellExecute = true
				});
			}
			catch (Exception ex)
			{
				Diag.Silent("LunarCalendarWindow.Author", ex);
			}
			Close();
			e.Handled = true;
		};
		return card;
	}

	private UIElement LegendItem(UIElement mark, string text)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
		};
		if (mark is FrameworkElement frameworkElement)
		{
			frameworkElement.VerticalAlignment = VerticalAlignment.Center;
			frameworkElement.Margin = new Thickness(0.0, 0.0, 4.0, 0.0);
		}
		stackPanel.Children.Add(mark);
		stackPanel.Children.Add(new TextBlock
		{
			Text = text,
			FontSize = 11.0,
			Foreground = _p.Muted,
			VerticalAlignment = VerticalAlignment.Center
		});
		return stackPanel;
	}

	private void ShiftMonth(int d)
	{
		DateTime month = _month.AddMonths(d);
		if (month.Year >= 1900 && month.Year <= 2199)
		{
			_month = month;
			int day = Math.Min(_selected.Day, DateTime.DaysInMonth(month.Year, month.Month));
			_selected = new DateTime(month.Year, month.Month, day);
			Render();
		}
	}

	private void GoToday()
	{
		_today = DateTime.Today;
		_selected = _today;
		_month = new DateTime(_today.Year, _today.Month, 1);
		Render();
	}

	private void Select(DateTime d)
	{
		if (d.Year >= 1900 && d.Year <= 2199)
		{
			_selected = d;
			if (d.Year != _month.Year || d.Month != _month.Month)
			{
				_month = new DateTime(d.Year, d.Month, 1);
			}
			Render();
		}
	}

	private void OnKey(object sender, KeyEventArgs e)
	{
		switch (e.Key)
		{
		case Key.Escape:
			Close();
			break;
		case Key.K:
			if (Keyboard.Modifiers == ModifierKeys.Control)
			{
				HideNow();
				LunarToolsWindow.OpenSearch();
				break;
			}
			return;
		case Key.Prior:
			ShiftMonth(-1);
			break;
		case Key.Next:
			ShiftMonth(1);
			break;
		case Key.Home:
			GoToday();
			break;
		case Key.Left:
			Select(_selected.AddDays(-1.0));
			break;
		case Key.Right:
			Select(_selected.AddDays(1.0));
			break;
		case Key.Up:
			Select(_selected.AddDays(-7.0));
			break;
		case Key.Down:
			Select(_selected.AddDays(7.0));
			break;
		default:
			return;
		}
		e.Handled = true;
	}

	private void Render()
	{
		try
		{
			RenderHeader();
			RenderGrid();
			RenderDetail();
			RenderSide();
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarCalendarWindow.Render", ex);
		}
	}

	private void RenderClock()
	{
		try
		{
			DateTime now = DateTime.Now;
			_clock.Text = now.ToString("HH:mm", CultureInfo.InvariantCulture);
			_clockSec.Text = now.ToString(":ss", CultureInfo.InvariantCulture);
			(string, string) tuple = WeekDays[(int)now.DayOfWeek];
			int day = now.Day;
			int month = now.Month;
			int year = now.Year;
			_clockDate.Text = L($"{tuple.Item1}, {day:00}/{month:00}/{year}", $"{tuple.Item2}, {CultureInfo.GetCultureInfo("en-US").DateTimeFormat.GetAbbreviatedMonthName(month)} {day}, {year}");
			if (now.Hour != _clockHour)
			{
				_clockHour = now.Hour;
				(string, string, int) tuple2 = VietLunarCalendar.HourName(now, En);
				_hourName.Text = L("Giờ " + tuple2.Item2, tuple2.Item2 + " hour");
				_hourCanChi.Text = tuple2.Item1;
				bool flag = VietLunarCalendar.IsGoodHour(now);
				_hourTag.Text = (flag ? L("Giờ hoàng đạo", "Auspicious") : L("Giờ hắc đạo", "Inauspicious"));
				_hourTag.Foreground = (flag ? _p.Good : _p.Muted);
				_hourTagBox.Background = (flag ? _p.GoodBg : _p.ChipBg);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarCalendarWindow.Clock", ex);
		}
	}

	private void RenderHeader()
	{
		int month = _month.Month;
		int year = _month.Year;
		_title.Text = (En ? (CultureInfo.GetCultureInfo("en-US").DateTimeFormat.GetMonthName(month) + " " + year) : L($"Tháng {month} năm {year}", $"Month {month}, {year}"));
		LunarDate a = VietLunarCalendar.ToLunar(_month);
		LunarDate b = VietLunarCalendar.ToLunar(_month.AddMonths(1).AddDays(-1.0));
		_sub.Text = LunarSpan(a, b);
	}

	private static string MonthLabel(LunarDate l, bool en)
	{
		if (!en)
		{
			return VietLunarCalendar.MonthWord(l.Month) + (l.Leap ? " nhuận" : "");
		}
		return l.Month + (l.Leap ? " (leap)" : "");
	}

	private static string LunarSpan(LunarDate a, LunarDate b)
	{
		bool en = En;
		if (a.Year == b.Year)
		{
			string text = ((a.Month == b.Month && a.Leap == b.Leap) ? MonthLabel(a, en) : (MonthLabel(a, en) + " – " + MonthLabel(b, en)));
			if (!en)
			{
				return "Âm lịch: tháng " + text + " năm " + VietLunarCalendar.YearName(a.Year);
			}
			return "Lunar month " + text + ", Year of the " + VietLunarCalendar.YearAnimal(a.Year, en: true) + " (" + VietLunarCalendar.YearName(a.Year, en: true) + ")";
		}
		if (!en)
		{
			return "Âm lịch: tháng " + MonthLabel(a, en: false) + " " + VietLunarCalendar.YearName(a.Year) + " – tháng " + MonthLabel(b, en: false) + " " + VietLunarCalendar.YearName(b.Year);
		}
		return "Lunar month " + MonthLabel(a, en: true) + " " + VietLunarCalendar.YearName(a.Year, en: true) + " – month " + MonthLabel(b, en: true) + " " + VietLunarCalendar.YearName(b.Year, en: true);
	}

	private void RenderGrid()
	{
		_grid.Children.Clear();
		int num = (int)(_month.DayOfWeek + 6) % 7;
		DateTime dateTime = _month.AddDays(-num);
		bool en = En;
		for (int i = 0; i < 42; i++)
		{
			DateTime d = dateTime.AddDays(i);
			_grid.Children.Add(MakeCell(d, d.Month == _month.Month, en));
		}
	}

	private UIElement MakeCell(DateTime d, bool inMonth, bool en)
	{
		LunarDate l = VietLunarCalendar.ToLunar(d);
		List<VietHoliday> list = VietLunarCalendar.Holidays(d, l);
		bool flag = d == _today;
		bool flag2 = d == _selected;
		bool flag3 = list.Exists((VietHoliday h) => h.Lunar);
		bool flag4 = list.Exists((VietHoliday h) => !h.Lunar && h.Major);
		bool flag5 = VietLunarCalendar.IsNewOrFullMoonDay(l);
		Brush foreground;
		if (flag)
		{
			foreground = Brushes.White;
		}
		else
		{
			foreground = ((flag4 || d.DayOfWeek == DayOfWeek.Sunday) ? _p.Sunday : _p.Text);
		}
		Brush foreground2;
		if (flag)
		{
			foreground2 = Gold;
		}
		else if (flag3)
		{
			foreground2 = _p.Holiday;
		}
		else
		{
			foreground2 = (flag5 ? _p.Special : _p.Muted);
		}
		string text = ((l.Day == 1) ? ("1/" + l.Month + (l.Leap ? "n" : "")) : l.Day.ToString(CultureInfo.InvariantCulture));
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = d.Day.ToString(CultureInfo.InvariantCulture),
			FontSize = 15.0,
			TextAlignment = TextAlignment.Center,
			Foreground = foreground,
			FontWeight = ((flag || list.Count > 0) ? FontWeights.Bold : FontWeights.Normal)
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = text,
			FontSize = 10.5,
			TextAlignment = TextAlignment.Center,
			Foreground = foreground2,
			Margin = new Thickness(0.0, -1.0, 0.0, 0.0),
			FontWeight = ((flag5 | flag3) ? FontWeights.SemiBold : FontWeights.Normal)
		});
		Grid grid = new Grid();
		grid.Children.Add(stackPanel);
		bool flag6 = LunarReminderLogic.On(LunarReminderStore.Cached(), d).Count > 0;
		if (flag6)
		{
			grid.Children.Add(new Ellipse
			{
				Width = 6.0,
				Height = 6.0,
				Fill = (flag ? Brushes.White : _p.Mine),
				HorizontalAlignment = HorizontalAlignment.Left,
				VerticalAlignment = VerticalAlignment.Top,
				Margin = new Thickness(5.0, 5.0, 0.0, 0.0)
			});
		}
		if (VietLunarCalendar.DayGod(d, l).Good)
		{
			grid.Children.Add(new Ellipse
			{
				Width = 5.0,
				Height = 5.0,
				Fill = (flag ? Brushes.White : _p.Good),
				HorizontalAlignment = HorizontalAlignment.Right,
				VerticalAlignment = VerticalAlignment.Top,
				Margin = new Thickness(0.0, 5.0, 5.0, 0.0)
			});
		}
		int num = LunarMarks.Get(d);
		if (num >= 0)
		{
			uint item = LunarMarks.Colors[num].Rgb;
			SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromRgb((byte)(item >> 16), (byte)(item >> 8), (byte)item));
			solidColorBrush.Freeze();
			grid.Children.Add(new Border
			{
				Height = 4.0,
				CornerRadius = new CornerRadius(2.0),
				Background = solidColorBrush,
				Margin = new Thickness(9.0, 0.0, 9.0, 3.0),
				VerticalAlignment = VerticalAlignment.Bottom,
				HorizontalAlignment = HorizontalAlignment.Stretch
			});
		}
		Border cell = new Border
		{
			Width = 50.0,
			Height = 50.0,
			Margin = new Thickness(2.0),
			CornerRadius = new CornerRadius(7.0),
			Background = (flag ? DayCardBrush : _p.Panel),
			BorderBrush = (flag ? Brushes.Transparent : (flag2 ? _p.Accent : (flag6 ? _p.Mine : ((list.Count > 0) ? _p.Holiday : _p.Border)))),
			BorderThickness = new Thickness(flag ? 0.0 : ((flag2 | flag6) ? 1.6 : 1.0)),
			Opacity = (inMonth ? 1.0 : 0.38),
			Cursor = Cursors.Hand,
			Child = grid
		};
		if (!flag)
		{
			Color hover = ((SolidColorBrush)_p.Hover).Color;
			Color clear = ((SolidColorBrush)_p.Panel).Color;
			if (flag2)
			{
				Color color = ((SolidColorBrush)_p.Accent).Color;
				clear = Color.FromArgb(byte.MaxValue, (byte)((double)(int)clear.R + (double)(color.R - clear.R) * 0.14), (byte)((double)(int)clear.G + (double)(color.G - clear.G) * 0.14), (byte)((double)(int)clear.B + (double)(color.B - clear.B) * 0.14));
			}
			SolidColorBrush bg = new SolidColorBrush(clear);
			cell.Background = bg;
			cell.MouseEnter += (object s, MouseEventArgs e) =>
			{
				bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(hover, TimeSpan.FromMilliseconds(90L)));
			};
			cell.MouseLeave += (object s, MouseEventArgs e) =>
			{
				bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(clear, TimeSpan.FromMilliseconds(160L)));
			};
		}
		cell.MouseEnter += (object s, MouseEventArgs e) =>
		{
			ShowDetailFor(d);
		};
		cell.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			Select(d);
			e.Handled = true;
		};
		cell.MouseRightButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
			ShowDayMenu(cell, d);
		};
		if (num >= 0)
		{
			cell.ToolTip = L("Đã đánh dấu (" + LunarMarks.Colors[num].Vi + ") — chuột phải để đổi", "Marked (" + LunarMarks.Colors[num].En + ") — right-click to change");
		}
		return cell;
	}

	private void ShowDayMenu(FrameworkElement target, DateTime d)
	{
		try
		{
			bool en = En;
			ContextMenu contextMenu = new ContextMenu
			{
				PlacementTarget = target
			};
			int num = LunarMarks.Get(d);
			MenuItem menuItem = new MenuItem
			{
				Header = L($"Đánh dấu ngày {d:dd/MM}", "Mark " + d.ToString("MMM d", CultureInfo.GetCultureInfo("en-US")))
			};
			for (int i = 0; i < LunarMarks.Colors.Length; i++)
			{
				int k = i;
				(string, string, uint) tuple = LunarMarks.Colors[i];
				Border icon = new Border
				{
					Width = 12.0,
					Height = 12.0,
					CornerRadius = new CornerRadius(3.0),
					Background = new SolidColorBrush(Color.FromRgb((byte)(tuple.Item3 >> 16), (byte)(tuple.Item3 >> 8), (byte)tuple.Item3))
				};
				MenuItem menuItem2 = new MenuItem();
				string header;
				if (!en)
				{
					(header, _, _) = tuple;
				}
				else
				{
					header = tuple.Item2;
				}
				menuItem2.Header = header;
				menuItem2.Icon = icon;
				menuItem2.IsCheckable = true;
				menuItem2.IsChecked = num == i;
				MenuItem menuItem3 = menuItem2;
				menuItem3.Click += (object s, RoutedEventArgs e) =>
				{
					LunarMarks.Set(d, k);
					RenderGrid();
				};
				menuItem.Items.Add(menuItem3);
			}
			contextMenu.Items.Add(menuItem);
			if (num >= 0)
			{
				MenuItem menuItem4 = new MenuItem
				{
					Header = L("Bỏ đánh dấu", "Remove mark")
				};
				menuItem4.Click += (object s, RoutedEventArgs e) =>
				{
					LunarMarks.Set(d, -1);
					RenderGrid();
				};
				contextMenu.Items.Add(menuItem4);
			}
			contextMenu.Items.Add(new Separator());
			MenuItem menuItem5 = new MenuItem
			{
				Header = L("Thêm nhắc nhở (giỗ, sinh nhật…)", "Add a reminder (anniversary, birthday…)")
			};
			menuItem5.Click += (object s, RoutedEventArgs e) =>
			{
				HideNow();
				LunarToolsWindow.Open(LunarToolsWindow.Tab.Reminders);
			};
			contextMenu.Items.Add(menuItem5);
			MenuItem menuItem6 = new MenuItem
			{
				Header = L("Xem chi tiết ngày", "Day details")
			};
			menuItem6.Click += (object s, RoutedEventArgs e) =>
			{
				HideNow();
				LunarToolsWindow.OpenDay(d);
			};
			contextMenu.Items.Add(menuItem6);
			contextMenu.IsOpen = true;
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarCalendarWindow.DayMenu", ex);
		}
	}

	private void ShowDetailFor(DateTime? d)
	{
		if (_hover == d)
		{
			return;
		}
		_hover = d;
		try
		{
			RenderDetail();
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarCalendarWindow.Hover", ex);
		}
	}

	private void RenderDetail()
	{
		_detail.Children.Clear();
		DateTime dateTime = _hover ?? _selected;
		bool en = En;
		LunarDate l = VietLunarCalendar.ToLunar(dateTime);
		(string, string) tuple = WeekDays[(int)dateTime.DayOfWeek];
		(string, bool) tuple2 = VietLunarCalendar.DayGod(dateTime, l, en);
		SolidColorBrush white = Brushes.White;
		SolidColorBrush foreground = Frozen(new SolidColorBrush(Color.FromArgb(217, byte.MaxValue, byte.MaxValue, byte.MaxValue)));
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(14.0, 10.0, 14.0, 12.0)
		};
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		if (dateTime == _today)
		{
			wrapPanel.Children.Add(Chip(L("Hôm nay", "Today"), Gold, DayInk));
		}
		wrapPanel.Children.Add(tuple2.Item2 ? Chip(L("Ngày hoàng đạo (" + tuple2.Item1 + ")", "Auspicious day (" + tuple2.Item1 + ")"), GoodChip, GoodInk) : Chip(L("Ngày hắc đạo (" + tuple2.Item1 + ")", "Inauspicious day (" + tuple2.Item1 + ")"), GlassChip, white));
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true
		};
		Border border = DayBtn(L("‹ Trước", "‹ Prev"), -1);
		border.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		Border border2 = DayBtn(L("Sau ›", "Next ›"), 1);
		border2.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		DockPanel.SetDock(border, Dock.Left);
		DockPanel.SetDock(border2, Dock.Right);
		dockPanel.Children.Add(border);
		dockPanel.Children.Add(border2);
		wrapPanel.HorizontalAlignment = HorizontalAlignment.Center;
		dockPanel.Children.Add(wrapPanel);
		stackPanel.Children.Add(dockPanel);
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(0.85, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.15, GridUnitType.Star)
		});
		StackPanel stackPanel2 = new StackPanel
		{
			HorizontalAlignment = HorizontalAlignment.Center
		};
		string text = (en ? tuple.Item2.ToUpperInvariant() : tuple.Item1.ToUpper(CultureInfo.GetCultureInfo("vi-VN")));
		stackPanel2.Children.Add(new TextBlock
		{
			Text = text,
			FontSize = 12.0,
			FontWeight = FontWeights.Bold,
			Foreground = Gold,
			HorizontalAlignment = HorizontalAlignment.Center
		});
		TextBlock textBlock = Big(dateTime.Day, white);
		textBlock.FontSize = 54.0;
		textBlock.HorizontalAlignment = HorizontalAlignment.Center;
		stackPanel2.Children.Add(textBlock);
		stackPanel2.Children.Add(new TextBlock
		{
			Text = L($"Tháng {dateTime.Month} năm {dateTime.Year}", $"{CultureInfo.GetCultureInfo("en-US").DateTimeFormat.GetMonthName(dateTime.Month)} {dateTime.Year}"),
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = white,
			HorizontalAlignment = HorizontalAlignment.Center
		});
		int weekOfYear = ISOWeek.GetWeekOfYear(dateTime);
		int value = (DateTime.IsLeapYear(dateTime.Year) ? 366 : 365);
		stackPanel2.Children.Add(new TextBlock
		{
			Text = L($"Ngày {dateTime.DayOfYear}/{value} · Tuần {weekOfYear}", $"Day {dateTime.DayOfYear}/{value} · Week {weekOfYear}"),
			FontSize = 11.0,
			Foreground = foreground,
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		});
		int days = (new DateTime(dateTime.Year, 12, 31) - dateTime).Days;
		stackPanel2.Children.Add(new TextBlock
		{
			Text = ((days == 0) ? L("Ngày cuối năm", "Last day of the year") : L($"Còn {days} ngày hết năm", $"{days} days left this year")),
			FontSize = 11.0,
			Foreground = foreground,
			HorizontalAlignment = HorizontalAlignment.Center
		});
		grid.Children.Add(stackPanel2);
		Border element = new Border
		{
			Background = Frozen(new SolidColorBrush(Color.FromArgb(85, byte.MaxValue, byte.MaxValue, byte.MaxValue))),
			Margin = new Thickness(0.0, 6.0, 0.0, 6.0)
		};
		Grid.SetColumn(element, 1);
		grid.Children.Add(element);
		StackPanel stackPanel3 = new StackPanel
		{
			Margin = new Thickness(12.0, 0.0, 0.0, 0.0)
		};
		string value2 = MonthLabel(l, en);
		string value3 = VietLunarCalendar.YearName(l.Year, en);
		int num = VietLunarCalendar.MonthLength(dateTime);
		stackPanel3.Children.Add(new TextBlock
		{
			Text = ((num >= 30) ? L("ÂM LỊCH · THÁNG ĐỦ (30 NGÀY)", "LUNAR · LONG MONTH (30 DAYS)") : L("ÂM LỊCH · THÁNG THIẾU (29 NGÀY)", "LUNAR · SHORT MONTH (29 DAYS)")),
			FontSize = 10.5,
			FontWeight = FontWeights.Bold,
			Foreground = Gold,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		stackPanel3.Children.Add(new TextBlock
		{
			Text = L($"Ngày {l.Day} tháng {value2}", $"Day {l.Day}, month {value2}"),
			FontSize = 19.0,
			FontWeight = FontWeights.Bold,
			Foreground = white,
			TextWrapping = TextWrapping.Wrap,
			FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI")
		});
		string value4 = VietLunarCalendar.YearAnimal(l.Year, en);
		stackPanel3.Children.Add(new TextBlock
		{
			Text = L($"Năm {value3} (con {value4})", $"Year {value3} ({value4})"),
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = foreground,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		});
		string text2 = VietLunarCalendar.DayName(dateTime, en);
		string text3 = VietLunarCalendar.MonthName(l.Month, l.Year, en);
		string text4 = VietLunarCalendar.SolarTerm(dateTime, en);
		WrapPanel wrapPanel2 = new WrapPanel();
		string text5 = LunarExtras.Zodiac(dateTime, en);
		string[] array = new string[4]
		{
			L("Ngày " + text2, "Day " + text2),
			L("Tháng " + text3, "Month " + text3),
			L("Tiết " + text4, text4),
			L("Cung " + text5, text5)
		};
		foreach (string text6 in array)
		{
			Border border3 = Chip(text6, GlassChip, white);
			border3.Margin = new Thickness(0.0, 0.0, 5.0, 5.0);
			((TextBlock)border3.Child).FontSize = 11.0;
			wrapPanel2.Children.Add(border3);
		}
		stackPanel3.Children.Add(wrapPanel2);
		Grid.SetColumn(stackPanel3, 2);
		grid.Children.Add(stackPanel3);
		stackPanel.Children.Add(grid);
		_detail.Children.Add(new Border
		{
			Background = DayCardBrush,
			CornerRadius = new CornerRadius(12.0),
			Child = stackPanel,
			Effect = new DropShadowEffect
			{
				BlurRadius = 10.0,
				ShadowDepth = 2.0,
				Opacity = 0.22,
				Color = Color.FromRgb(122, 16, 16)
			}
		});
		StackPanel stackPanel4 = new StackPanel();
		stackPanel4.Children.Add(TabBar());
		double labelW = (en ? 96 : 112);
		if (_tab == 1)
		{
			FengShuiRows(stackPanel4, dateTime, l, en, labelW);
		}
		else
		{
			InfoRows(stackPanel4, dateTime, l, en, labelW);
		}
		_detail.Children.Add(new Border
		{
			Background = _p.Panel,
			BorderBrush = _p.Border,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			VerticalAlignment = VerticalAlignment.Stretch,
			Padding = new Thickness(10.0, 6.0, 10.0, 6.0),
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Child = stackPanel4
		});
		Grid.SetRow(_detail.Children[_detail.Children.Count - 1], 1);
		Dispatcher.BeginInvoke(new Action(FitDetail), DispatcherPriority.Loaded);
		Border DayBtn(string text7, int delta)
		{
			Border border4 = new Border();
			border4.Background = GlassChip;
			border4.CornerRadius = new CornerRadius(9.0);
			border4.Padding = new Thickness(8.0, 2.0, 8.0, 3.0);
			border4.Cursor = Cursors.Hand;
			border4.VerticalAlignment = VerticalAlignment.Top;
			border4.Child = new TextBlock
			{
				Text = text7,
				FontSize = 11.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = white
			};
			border4.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				e.Handled = true;
				Select(_selected.AddDays(delta));
			};
			return border4;
		}
	}

	private void FitDetail()
	{
		double actualWidth = _detail.ActualWidth;
		if (actualWidth <= 0.0)
		{
			return;
		}
		double num = 0.0;
		foreach (FrameworkElement child in _detail.Children)
		{
			child.Measure(new Size(actualWidth, double.PositiveInfinity));
			num += child.DesiredSize.Height;
		}
		if (num > _detail.Height + 0.5)
		{
			_detail.Height = Math.Ceiling(num);
		}
	}

	private FrameworkElement TabBar()
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 3.0)
		};
		for (int i = 0; i < 2; i++)
		{
			int fs = i;
			bool flag = fs == _tab;
			Border border = new Border
			{
				Background = (flag ? _p.Accent : Tint(_p.Accent, 0.1)),
				CornerRadius = new CornerRadius(9.0),
				Padding = new Thickness(10.0, 2.0, 10.0, 3.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
				Cursor = Cursors.Hand,
				Child = new TextBlock
				{
					Text = ((fs == 1) ? L("Phong thủy", "Feng shui") : L("Thông tin", "Details")),
					FontSize = 12.0,
					FontWeight = FontWeights.SemiBold,
					Foreground = (flag ? _p.OnAccent : _p.Accent)
				}
			};
			border.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				e.Handled = true;
				if (_tab == fs)
				{
					return;
				}
				_tab = fs;
				try
				{
					RenderDetail();
				}
				catch (Exception ex)
				{
					Diag.Silent("LunarCalendarWindow.Tab", ex);
				}
			};
			stackPanel.Children.Add(border);
		}
		return stackPanel;
	}

	private void FengShuiRows(StackPanel rows, DateTime d, LunarDate l, bool en, double labelW)
	{
		VietPhongThuy.Truc truc = VietPhongThuy.TrucOf(d, l, en);
		(string, bool) tuple = VietPhongThuy.StarOf(d, en);
		string value = LunarExplain.TrucMeaning(VietPhongThuy.TrucIndex(d, l), en);
		string value2 = Rate(tuple.Item2 ? 1 : (-1));
		LunarCalendarWindow lunarCalendarWindow = this;
		StackPanel rows2 = rows;
		Brush accent;
		if (truc.Rating > 0)
		{
			accent = _p.Good;
		}
		else
		{
			accent = ((truc.Rating < 0) ? _p.Holiday : _p.Muted);
		}
		lunarCalendarWindow.InfoRow(rows2, accent, L("Trực · Sao", "Officer · Star"), L($"Trực {truc.Name} ({Rate(truc.Rating)}) · sao {tuple.Item1} ({Rate(tuple.Item2 ? 1 : (-1))})", $"{truc.Name} ({Rate(truc.Rating)}) · star {tuple.Item1} ({Rate(tuple.Item2 ? 1 : (-1))})"), labelW, new RowHelp(L($"Trực {truc.Name}: {value}\nSao {tuple.Item1}: sao {value2}.", $"{truc.Name}: {value}\nStar {tuple.Item1}: a {value2} star."), L("Mỗi ngày ứng với 1 trong 12 \"Trực\" (Kiến, Trừ, Mãn, Bình, Định, Chấp, Phá, Nguy, Thành, Thu, Khai, Bế), xoay vòng theo tháng. Mỗi ngày cũng ứng với 1 trong 28 sao (Nhị thập bát tú), có sao tốt, sao xấu.", "Each day falls on one of 12 \"Officers\" that cycle through the month, and on one of the 28 lunar mansions (stars), some good and some bad."), L("Trực và sao cùng tốt → ngày đẹp cho việc lớn. Cùng xấu → nên dời việc quan trọng sang ngày khác.", "Both good → a fine day for big plans. Both bad → move important plans to another day.")));
		InfoRow(rows, _p.Good, L("Nên làm", "Good for"), truc.Good, labelW, new RowHelp(L("Hôm nay hợp: " + truc.Good + ".", "Today suits: " + truc.Good + "."), L("Những việc hợp với Trực của ngày theo sách lịch cổ.", "Activities that suit the day's Officer according to old almanacs."), L("Định làm việc lớn (khai trương, cưới hỏi, động thổ, chuyển nhà…) thì chọn ngày có việc đó trong mục \"Nên làm\".", "For a big event (opening, wedding, groundbreaking, moving house…), pick a day that lists it under \"Good for\".")));
		InfoRow(rows, _p.Holiday, L("Kiêng", "Avoid"), truc.Avoid, labelW, new RowHelp(L("Hôm nay nên tránh: " + truc.Avoid + ".", "Avoid today: " + truc.Avoid + "."), L("Những việc nên tránh theo Trực của ngày (quan niệm dân gian).", "Activities best avoided according to the day's Officer (folk belief)."), L("Việc không thể dời thì bắt đầu vào giờ hoàng đạo (xem thẻ Thông tin).", "If it cannot be moved, start it in an auspicious hour (see the Info tab).")));
		var (text, text2) = VietPhongThuy.Directions(d, en);
		InfoRow(rows, _p.Accent, L("Xuất hành", "Travel"), L("Hỷ thần " + text + " · Tài thần " + text2, "Joy " + text + " · Wealth " + text2), labelW, new RowHelp(L($"Đi cầu may: hướng {text}. Đi cầu tài lộc, làm ăn: hướng {text2}.", $"For luck: head {text}. For money and business: head {text2}."), L("Hướng nên đi khi ra khỏi nhà làm việc quan trọng. Hỷ thần mang lại niềm vui, may mắn; Tài thần mang lại tiền tài.", "The direction to head first when leaving home for something important. The Joy god brings happiness and luck; the Wealth god brings money."), L("Bước ra cửa, đi về hướng " + text2 + " một đoạn trước rồi mới rẽ đi tiếp.", "Step out and walk " + text2 + " a little before turning towards where you are going.")));
		(List<string> Match, string Clash) tuple3 = VietPhongThuy.Ages(d, en);
		List<string> item = tuple3.Match;
		string item2 = tuple3.Clash;
		string text3 = string.Join(", ", item);
		InfoRow(rows, _p.Special, L("Tuổi", "Zodiac ages"), L("Hợp " + text3 + " · Xung " + item2, "Match " + text3 + " · Clash " + item2), labelW, new RowHelp(L($"Người tuổi {text3}: hôm nay thuận lợi. Người tuổi {item2}: nên tránh việc lớn.", $"People born in a {text3} year: a good day. People born in a {item2} year: avoid big plans."), L("\"Tuổi\" là con giáp của năm sinh (Tý, Sửu, Dần…). Mỗi ngày hợp với vài tuổi và xung với 1 tuổi.", "Your zodiac age is the animal of your birth year (Rat, Ox, Tiger…). Each day matches some ages and clashes with one."), L("Không biết mình tuổi gì? Bấm nút \"Xem tuổi\" bên dưới lịch.", "Not sure of yours? Use the \"Age\" button below the calendar.")));
		IEnumerable<string> values = from x in VietPhongThuy.LyThuanPhong(l, en)
			where x.Good
			select x.Chi + " (" + x.Name + ")";
		string text4 = string.Join(", ", values);
		InfoRow(rows, _p.Good, L("Giờ xuất hành", "Departure hours"), text4, labelW, new RowHelp(L("Giờ tốt để ra khỏi nhà hôm nay: " + text4 + ".", "Good hours to set out today: " + text4 + "."), L("Cách chọn giờ đi theo Lý Thuần Phong (chỉ hiện giờ tốt): Đại an = rất yên ổn, mọi việc suôn sẻ; Tốc hỷ = tin vui đến nhanh; Tiểu cát = khá tốt, có lộc nhỏ.", "Departure hours by the Ly Thuan Phong method (good hours only): Great Peace = very smooth; Quick Joy = good news comes fast; Small Luck = fairly good, a small gain."), L("Giờ âm lịch: Tý 23–1 giờ · Sửu 1–3 · Dần 3–5 · Mão 5–7 · Thìn 7–9 · Tỵ 9–11 · Ngọ 11–13 · Mùi 13–15 · Thân 15–17 · Dậu 17–19 · Tuất 19–21 · Hợi 21–23.", "Lunar hours: Rat 23–1 · Ox 1–3 · Tiger 3–5 · Cat 5–7 · Dragon 7–9 · Snake 9–11 · Horse 11–13 · Goat 13–15 · Monkey 15–17 · Rooster 17–19 · Dog 19–21 · Pig 21–23.")));
		List<string> list = VietPhongThuy.BadDayNotes(d, l, en);
		if (list.Count > 0)
		{
			Note(rows, "⚠ " + L("Ngày kỵ: " + string.Join(", ", list) + " — tránh việc lớn", "Unlucky: " + string.Join(", ", list) + " — avoid big plans"), _p.Holiday);
		}
		static string Rate(int r)
		{
			if (r <= 0)
			{
				if (r >= 0)
				{
					return L("bình thường", "neutral");
				}
				return L("xấu", "bad");
			}
			return L("tốt", "good");
		}
	}

	private RowHelp ComingUpHelp(string value)
	{
		return new RowHelp(value, L("Ngày lễ hoặc ngày nhắc của bạn (giỗ, sinh nhật…) gần nhất kể từ ngày đang chọn.", "The nearest holiday or personal reminder (anniversary, birthday…) after the selected day."), L("Thêm ngày giỗ, sinh nhật ở nút \"Nhắc ngày giỗ, sinh nhật\" bên dưới lịch.", "Add anniversaries and birthdays with the \"Reminders\" button below the calendar."));
	}

	private void InfoRows(StackPanel rows, DateTime d, LunarDate l, bool en, double labelW)
	{
		string text = VietLunarCalendar.SolarTerm(d, en);
		int num = VietLunarCalendar.SolarTermIndex(d);
		int index = VietLunarCalendar.DayNapAmIndex(d);
		string value = VietLunarCalendar.DayElement(d, en);
		string value2 = LunarExplain.NapAmElement(index, en);
		InfoRow(rows, _p.Special, L("Mệnh ngày", "Day element"), value, labelW, new RowHelp(L($"{value} = {LunarExplain.NapAmMeaning(index, en: false)}. Ngày thuộc hành {value2}.", $"{value} = {LunarExplain.NapAmMeaning(index, en: true)}. The day's element is {value2}."), L("Mỗi ngày có một \"mệnh\" theo Ngũ hành (Kim, Mộc, Thủy, Hỏa, Thổ), tính từ Can Chi của ngày. Tên mệnh là một hình ảnh dễ nhớ; chữ cuối của tên là hành.", "Each day has an element in the Five Elements system (Metal, Wood, Water, Fire, Earth), worked out from its stem-branch pair. The name is an image that is easy to remember; it tells the element."), L("So với mệnh của bạn: hành ngày sinh ra mệnh bạn là tốt (Kim sinh Thủy, Thủy sinh Mộc, Mộc sinh Hỏa, Hỏa sinh Thổ, Thổ sinh Kim). Hành ngày khắc mệnh bạn thì cân nhắc việc lớn (Kim khắc Mộc, Mộc khắc Thổ, Thổ khắc Thủy, Thủy khắc Hỏa, Hỏa khắc Kim). Xem mệnh của bạn ở nút \"Xem tuổi\".", "Compare with your own element: a day element that feeds yours is good (Metal→Water→Wood→Fire→Earth→Metal). One that overcomes yours calls for care with big decisions (Metal beats Wood, Wood beats Earth, Earth beats Water, Water beats Fire, Fire beats Metal). Find your element with the \"Age\" button.")));
		bool flag = VietLunarCalendar.IsSolarTermStart(d);
		InfoRow(rows, _p.Accent, L("Tiết khí", "Solar term"), flag ? L(text + " (ngày giao tiết)", text + " (starts today)") : text, labelW, new RowHelp(L(text + ": " + LunarExplain.TermMeaning(num, en: false) + ".", text + ": " + LunarExplain.TermMeaning(num, en: true) + ".") + (flag ? L("\nHôm nay là ngày đầu tiên của tiết này.", "\nToday is the first day of this term.") : ""), L("Một năm chia thành 24 tiết khí theo vị trí Mặt Trời, mỗi tiết khoảng 15 ngày. Ông bà ta dùng tiết khí để biết thời tiết và canh mùa vụ.", "The year is split into 24 solar terms by the Sun's position, about 15 days each. People have long used them to read the weather and plan farm work."), L("Tiết khí đi theo Mặt Trời nên năm nào cũng rơi vào gần đúng ngày dương lịch cũ. Dòng \"Ăn uống\", \"Sinh hoạt\" bên dưới gợi ý cách giữ sức khỏe theo tiết này.", "Solar terms follow the Sun, so they land on nearly the same Gregorian dates every year. The \"Food\" and \"Daily life\" rows below give health tips for this term.")));
		string text2 = VietLunarCalendar.GoodHoursText(d, en);
		InfoRow(rows, _p.Good, L("Giờ hoàng đạo", "Good hours"), text2, labelW, new RowHelp(L("6 khung giờ tốt hôm nay: " + text2 + ".", "Today's 6 good time slots: " + text2 + "."), L("Theo âm lịch, một ngày có 12 giờ, mỗi giờ dài 2 tiếng đồng hồ và mang tên một con giáp. Giờ hoàng đạo là 6 giờ tốt trong ngày.", "In the lunar calendar a day has 12 double-hours of 2 clock hours each, named after the zodiac animals. The auspicious hours are the 6 good ones."), L("Muốn khai trương, xuất hành, ký kết, cưới hỏi thì bắt đầu trong các khung giờ này. Số trong ngoặc là giờ đồng hồ, VD Thìn (7-9) = từ 7 đến 9 giờ sáng.", "To open a business, set off, sign or marry, start within these slots. Numbers in brackets are clock hours, e.g. Dragon (7-9) = 7 to 9 a.m.")));
		(string Eat, string Live) tuple = LunarExtras.Seasonal24(num, en);
		string item = tuple.Eat;
		string item2 = tuple.Live;
		string how = L("Lời khuyên chung do CA05 soạn theo kinh nghiệm dân gian, chỉ để tham khảo, không thay lời khuyên của bác sĩ.", "General tips written by CA05 from folk wisdom, for reference only, not medical advice.");
		InfoRow(rows, Frozen(new SolidColorBrush(Color.FromRgb(22, 163, 74))), L("Ăn uống", "Food"), item, labelW, new RowHelp(item, L("Món ăn hợp với thời tiết của tiết " + text + " (trời lạnh nên ăn ấm, trời nóng nên ăn mát…).", "Food that suits the weather of " + text + " (warm food when cold, cooling food when hot…)."), how));
		InfoRow(rows, Frozen(new SolidColorBrush(Color.FromRgb(14, 159, 159))), L("Sinh hoạt", "Daily life"), item2, labelW, new RowHelp(item2, L("Thói quen hằng ngày (giữ ấm, ngủ nghỉ, vận động) hợp với tiết " + text + ".", "Everyday habits (keeping warm, sleep, exercise) that suit " + text + "."), how));
		(VietHoliday, DateTime)? tuple2 = NextHoliday(d);
		(LunarReminder, DateTime)? tuple3 = LunarReminderLogic.Next(LunarReminderStore.Cached(), d.AddDays(1.0), 400);
		if (tuple3.HasValue && (!tuple2.HasValue || tuple3.Value.Item2 < tuple2.Value.Item2))
		{
			int days = (tuple3.Value.Item2 - d).Days;
			string title = tuple3.Value.Item1.Title;
			string value3 = ((days == 1) ? L(title + " · ngày mai", title + " · tomorrow") : L($"{title} · còn {days} ngày", $"{title} · in {days} days"));
			InfoRow(rows, _p.Mine, L("Sắp tới", "Coming up"), value3, labelW, ComingUpHelp(value3));
		}
		else if (tuple2.HasValue)
		{
			int days2 = (tuple2.Value.Item2 - d).Days;
			string text3 = tuple2.Value.Item1.Label(en);
			string value4 = ((days2 == 1) ? L(text3 + " · ngày mai", text3 + " · tomorrow") : L($"{text3} · còn {days2} ngày", $"{text3} · in {days2} days"));
			InfoRow(rows, _p.Holiday, L("Sắp tới", "Coming up"), value4, labelW, ComingUpHelp(value4));
		}
		if (l.Day == 15)
		{
			Note(rows, "◐ " + L("Ngày Rằm", "Full moon day"), _p.Special);
		}
		else if (l.Day == 1)
		{
			Note(rows, "● " + L("Ngày mùng 1 (đầu tháng âm)", "First day of the lunar month"), _p.Special);
		}
		foreach (VietHoliday item3 in VietLunarCalendar.Holidays(d, l))
		{
			Note(rows, "★ " + item3.Label(en), _p.Holiday);
		}
		foreach (LunarReminder item4 in LunarReminderLogic.On(LunarReminderStore.Cached(), d))
		{
			string text4 = LunarReminderLogic.Ordinal(item4, d, en);
			string sub = LunarReminderLogic.KindName(item4.Kind, en) + ((text4.Length > 0) ? (" · " + text4) : "") + (string.IsNullOrWhiteSpace(item4.Note) ? "" : (" · " + item4.Note));
			rows.Children.Add(MineBox(KindIcon(item4.Kind), item4.Title, sub, _p.Mine, _p.Text, 13.0));
		}
	}

	private Border SideCard(Color hue, UIElement child, double bottom = 8.0)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(hue);
		solidColorBrush.Freeze();
		return new Border
		{
			Background = (_light ? Tint(solidColorBrush, 0.06) : Tint(solidColorBrush, 0.12)),
			BorderBrush = Tint(solidColorBrush, _light ? 0.28 : 0.4),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(11.0, 6.0, 11.0, 7.0),
			Margin = new Thickness(0.0, 0.0, 0.0, bottom),
			Child = child
		};
	}

	private TextBlock SideTitle(string text, Brush fg)
	{
		return new TextBlock
		{
			Text = text,
			FontSize = 13.0,
			FontWeight = FontWeights.Bold,
			Foreground = fg,
			VerticalAlignment = VerticalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
	}

	private Brush AqiBrush(int aqi)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(AqiColor(aqi, _light));
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	internal static Color AqiColor(int aqi, bool light)
	{
		Color result;
		if (aqi <= 50)
		{
			result = Color.FromRgb(22, 163, 74);
		}
		else if (aqi <= 100)
		{
			result = Color.FromRgb(202, 138, 4);
		}
		else if (aqi <= 150)
		{
			result = Color.FromRgb(234, 88, 12);
		}
		else if (aqi <= 200)
		{
			result = Color.FromRgb(220, 38, 38);
		}
		else
		{
			result = ((aqi <= 300) ? Color.FromRgb(147, 51, 234) : Color.FromRgb(127, 29, 29));
		}
		if (!light)
		{
			result = Color.FromRgb((byte)Math.Min(255, result.R + 60), (byte)Math.Min(255, result.G + 60), (byte)Math.Min(255, result.B + 60));
		}
		return result;
	}

	private void RenderSide()
	{
		try
		{
			_colC.Children.Clear();
			bool en = En;
			WeatherCards(en);
			CountdownCards(en);
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarCalendarWindow.Side", ex);
		}
	}

	private static T Frozen<T>(T f) where T : Freezable
	{
		f.Freeze();
		return f;
	}

	private static FrameworkElement WxIcon(int code, double size)
	{
		Canvas c = new Canvas
		{
			Width = 24.0,
			Height = 24.0
		};
		switch (LunarWeatherLogic.Kind(code))
		{
		case LunarWeatherLogic.WxKind.Sun:
			Sun(12.0, 12.0, 5.0);
			break;
		case LunarWeatherLogic.WxKind.SunCloud:
			Sun(9.0, 8.5, 3.6);
			Cloud(1.5);
			break;
		case LunarWeatherLogic.WxKind.Cloud:
			Cloud(0.0);
			break;
		case LunarWeatherLogic.WxKind.Fog:
			Cloud(-4.0);
			Line(5.0, 18.5, 19.0, 18.5, WxCloudEdge);
			Line(7.0, 21.5, 17.0, 21.5, WxCloudEdge);
			break;
		case LunarWeatherLogic.WxKind.Drizzle:
			Cloud(-4.0);
			Line(9.0, 17.5, 8.4, 19.5, WxRain, 1.6);
			Line(15.0, 17.5, 14.4, 19.5, WxRain, 1.6);
			Line(12.0, 20.0, 11.4, 22.0, WxRain, 1.6);
			break;
		case LunarWeatherLogic.WxKind.Rain:
			Cloud(-4.0);
			Line(8.0, 17.0, 6.8, 21.5, WxRain);
			Line(12.0, 17.0, 10.8, 21.5, WxRain);
			Line(16.0, 17.0, 14.8, 21.5, WxRain);
			break;
		case LunarWeatherLogic.WxKind.Thunder:
			Cloud(-4.0);
			c.Children.Add(new Path
			{
				Data = WxBoltGeo,
				Fill = WxBolt,
				Stroke = WxSun,
				StrokeThickness = 0.6,
				StrokeLineJoin = PenLineJoin.Round
			});
			Line(7.0, 17.0, 6.0, 20.5, WxRain, 1.5);
			Line(18.0, 17.0, 17.0, 20.5, WxRain, 1.5);
			break;
		case LunarWeatherLogic.WxKind.Snow:
		{
			Cloud(-4.0);
			(double, double)[] array = new (double, double)[3]
			{
				(8.0, 18.5),
				(12.0, 21.0),
				(16.0, 18.5)
			};
			for (int i = 0; i < array.Length; i++)
			{
				(double, double) tuple = array[i];
				double item = tuple.Item1;
				double item2 = tuple.Item2;
				Ellipse element = new Ellipse
				{
					Width = 2.6,
					Height = 2.6,
					Fill = WxSnow
				};
				Canvas.SetLeft(element, item - 1.3);
				Canvas.SetTop(element, item2 - 1.3);
				c.Children.Add(element);
			}
			break;
		}
		default:
			Cloud(0.0);
			break;
		}
		return new Viewbox
		{
			Width = size,
			Height = size,
			Child = c,
			Stretch = Stretch.Uniform
		};
		void Cloud(double dy)
		{
			c.Children.Add(new Path
			{
				Data = WxCloudGeo,
				Fill = WxCloud,
				Stroke = WxCloudEdge,
				StrokeThickness = 1.1,
				RenderTransform = ((dy == 0.0) ? null : new TranslateTransform(0.0, dy))
			});
		}
		void Line(double x1, double y1, double x2, double y2, Brush b, double w = 1.8)
		{
			c.Children.Add(new Line
			{
				X1 = x1,
				Y1 = y1,
				X2 = x2,
				Y2 = y2,
				Stroke = b,
				StrokeThickness = w,
				StrokeStartLineCap = PenLineCap.Round,
				StrokeEndLineCap = PenLineCap.Round
			});
		}
		void Sun(double cx, double cy, double r)
		{
			for (int j = 0; j < 8; j++)
			{
				double num = (double)j * Math.PI / 4.0;
				double num2 = Math.Cos(num);
				double num3 = Math.Sin(num);
				Line(cx + num2 * (r + 2.2), cy + num3 * (r + 2.2), cx + num2 * (r + 4.2), cy + num3 * (r + 4.2), WxSun, (r > 4.0) ? 1.8 : 1.4);
			}
			Ellipse element2 = new Ellipse
			{
				Width = r * 2.0,
				Height = r * 2.0,
				Fill = WxSun
			};
			Canvas.SetLeft(element2, cx - r);
			Canvas.SetTop(element2, cy - r);
			c.Children.Add(element2);
		}
	}

	private FrameworkElement WeatherDayDetail(LunarWeatherDay d, Color sky, bool en)
	{
		StackPanel stackPanel = new StackPanel();
		(string, string) tuple = WeekDays[(int)d.Date.DayOfWeek];
		string item = LunarWeatherLogic.Describe(d.Code, en).Text;
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true
		};
		TextBlock textBlock = new TextBlock
		{
			Text = "✕",
			FontSize = 12.0,
			Foreground = _p.Muted,
			Cursor = Cursors.Hand,
			ToolTip = L("Đóng", "Close"),
			VerticalAlignment = VerticalAlignment.Top,
			Padding = new Thickness(6.0, 0.0, 2.0, 0.0)
		};
		textBlock.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
			_wxDay = null;
			RenderSide();
		};
		DockPanel.SetDock(textBlock, Dock.Right);
		dockPanel.Children.Add(textBlock);
		string text = ((d.Date == DateTime.Today) ? L($"Hôm nay, {d.Date:dd/MM}", "Today, " + d.Date.ToString("MMM d", CultureInfo.GetCultureInfo("en-US"))) : L($"{tuple.Item1}, {d.Date:dd/MM}", tuple.Item2 + ", " + d.Date.ToString("MMM d", CultureInfo.GetCultureInfo("en-US"))));
		TextBlock textBlock2 = new TextBlock
		{
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Foreground = _p.Text
		};
		textBlock2.Inlines.Add(new Run(text)
		{
			FontWeight = FontWeights.Bold
		});
		textBlock2.Inlines.Add(new Run(" · " + item + (double.IsNaN(d.Max) ? "" : $" · {R(d.Max)}° / {R(d.Min)}°"))
		{
			FontWeight = FontWeights.SemiBold
		});
		dockPanel.Children.Add(textBlock2);
		stackPanel.Children.Add(dockPanel);
		List<string> list = new List<string>();
		if (!double.IsNaN(d.FeelsMax))
		{
			list.Add(L($"Cảm giác {R(d.FeelsMin)}–{R(d.FeelsMax)}°", $"Feels {R(d.FeelsMin)}–{R(d.FeelsMax)}°"));
		}
		if (d.Rain >= 0)
		{
			list.Add((double.IsNaN(d.RainMm) || d.RainMm < 0.05) ? L($"Mưa {d.Rain} %", $"Rain {d.Rain} %") : L($"Mưa {d.Rain} % · {d.RainMm.ToString("0.#", CultureInfo.InvariantCulture)} mm", $"Rain {d.Rain} % · {d.RainMm.ToString("0.#", CultureInfo.InvariantCulture)} mm"));
		}
		if (!double.IsNaN(d.WindMax))
		{
			list.Add(L("Gió tới " + R(d.WindMax) + " km/h", "Wind up to " + R(d.WindMax) + " km/h"));
		}
		if (!double.IsNaN(d.UvMax))
		{
			list.Add(L($"UV {d.UvMax.ToString("0.#", CultureInfo.InvariantCulture)} ({LunarWeatherLogic.UvLevel(d.UvMax, en: false)})", $"UV {d.UvMax.ToString("0.#", CultureInfo.InvariantCulture)} ({LunarWeatherLogic.UvLevel(d.UvMax, en: true)})"));
		}
		if (d.Sunrise.Length > 0)
		{
			list.Add(L("Mặt trời mọc " + d.Sunrise + " · lặn " + d.Sunset, "Sunrise " + d.Sunrise + " · sunset " + d.Sunset));
		}
		if (list.Count > 0)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = string.Join(" · ", list),
				FontSize = 11.5,
				Foreground = _p.Muted,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
			});
		}
		if (d.Hours.Count > 0)
		{
			UniformGrid uniformGrid = new UniformGrid
			{
				Columns = d.Hours.Count,
				Margin = new Thickness(0.0, 5.0, 0.0, 0.0)
			};
			foreach (LunarWeatherHour hour in d.Hours)
			{
				StackPanel stackPanel2 = new StackPanel
				{
					ToolTip = LunarWeatherLogic.Describe(hour.Code, en).Text + ((hour.Rain >= 0) ? L($" · mưa {hour.Rain} %", $" · rain {hour.Rain} %") : "")
				};
				stackPanel2.Children.Add(new TextBlock
				{
					Text = hour.Hour.ToString("00", CultureInfo.InvariantCulture) + "h",
					FontSize = 10.5,
					Foreground = _p.Muted,
					HorizontalAlignment = HorizontalAlignment.Center
				});
				FrameworkElement frameworkElement = WxIcon(hour.Code, 18.0);
				frameworkElement.HorizontalAlignment = HorizontalAlignment.Center;
				frameworkElement.Margin = new Thickness(0.0, 1.0, 0.0, 1.0);
				stackPanel2.Children.Add(frameworkElement);
				stackPanel2.Children.Add(new TextBlock
				{
					Text = (double.IsNaN(hour.Temp) ? "–" : (R(hour.Temp) + "°")),
					FontSize = 11.0,
					FontWeight = FontWeights.SemiBold,
					Foreground = _p.Text,
					HorizontalAlignment = HorizontalAlignment.Center
				});
				if (hour.Rain >= 20)
				{
					stackPanel2.Children.Add(new TextBlock
					{
						Text = hour.Rain + "%",
						FontSize = 9.5,
						Foreground = WxRain,
						HorizontalAlignment = HorizontalAlignment.Center
					});
				}
				uniformGrid.Children.Add(stackPanel2);
			}
			stackPanel.Children.Add(uniformGrid);
		}
		return new Border
		{
			Child = stackPanel,
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(9.0, 6.0, 7.0, 6.0),
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			Background = Tint(new SolidColorBrush(sky), _light ? 0.08 : 0.18)
		};
		static string R(double v)
		{
			return Math.Round(v).ToString("0", CultureInfo.InvariantCulture);
		}
	}

	private void WeatherCards(bool en)
	{
		Color color = Color.FromRgb(2, 132, 199);
		LunarWeatherFile state = LunarWeatherService.State;
		LunarWeatherLogic.Province current = LunarWeatherService.Current;
		LunarWeatherData cache = state.Cache;
		bool usingGps = LunarWeatherService.UsingGps;
		string text;
		if (current != null)
		{
			text = (en ? current.En : current.Vi);
		}
		else
		{
			text = ((usingGps && !LunarWeatherService.LocationDenied) ? L("Đang định vị…", "Locating…") : L("Chọn tỉnh / thành", "Pick a province"));
		}
		StackPanel stackPanel = new StackPanel();
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		};
		bool busy = LunarWeatherService.Busy;
		Border border = MakeButton("↻", busy ? L("Đang làm mới…", "Refreshing…") : L("Làm mới thời tiết", "Refresh weather"), () =>
		{
			LunarWeatherService.RefreshAsync(force: true);
		}, 28.0);
		if (busy)
		{
			border.Opacity = 0.45;
		}
		DockPanel.SetDock(border, Dock.Right);
		dockPanel.Children.Add(border);
		string text2;
		if (busy)
		{
			text2 = L("Đang làm mới…", "Refreshing…");
		}
		else if (LunarWeatherService.LastFailed)
		{
			text2 = L("Không tải được", "Couldn't load");
		}
		else
		{
			text2 = ((cache != null && cache.FetchedAt > DateTime.MinValue) ? cache.FetchedAt.ToString("HH:mm", CultureInfo.InvariantCulture) : "");
		}
		if (text2.Length > 0)
		{
			TextBlock element = new TextBlock
			{
				Text = text2,
				FontSize = 11.0,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(4.0, 0.0, 0.0, 0.0),
				Foreground = ((LunarWeatherService.LastFailed && !busy) ? _p.Holiday : _p.Muted)
			};
			DockPanel.SetDock(element, Dock.Right);
			dockPanel.Children.Add(element);
		}
		Border pick = new Border
		{
			Background = Tint(new SolidColorBrush(color), 0.12),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(8.0, 2.0, 8.0, 3.0),
			Cursor = Cursors.Hand,
			Margin = new Thickness(6.0, 0.0, 4.0, 0.0),
			MaxWidth = 170.0,
			ToolTip = L(text + " · đổi tỉnh / thành, bật / tắt thời tiết", text + " · change province, turn weather on / off"),
			Child = new TextBlock
			{
				Text = "\ud83d\udccd " + text + " ▾",
				FontSize = 12.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = _p.Accent,
				TextTrimming = TextTrimming.CharacterEllipsis
			}
		};
		pick.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
			ShowWeatherMenu(pick);
		};
		DockPanel.SetDock(pick, Dock.Right);
		dockPanel.Children.Add(pick);
		Border border2 = new Border
		{
			Background = Tint(new SolidColorBrush(color), usingGps ? 0.22 : 0.12),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(7.0, 2.0, 7.0, 3.0),
			Cursor = Cursors.Hand,
			ToolTip = L("Định vị chính xác nơi đang đứng (GPS / định vị Windows)", "Locate exactly where you are (GPS / Windows location)"),
			Child = new TextBlock
			{
				Text = "⌖",
				FontSize = 13.0,
				FontWeight = FontWeights.Bold,
				Foreground = _p.Accent
			}
		};
		border2.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
		};
		border2.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
			LunarWeatherService.SetProvince("");
			RenderWeather();
			RenderSide();
		};
		DockPanel.SetDock(border2, Dock.Right);
		dockPanel.Children.Add(border2);
		dockPanel.Children.Add(SideTitle(L("Thời tiết", "Weather"), _p.Text));
		stackPanel.Children.Add(dockPanel);
		if (!state.Enabled)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = L("Thời tiết đang tắt — bấm ô tỉnh để bật lại.", "Weather is off — click the province box to turn it on."),
				FontSize = 12.0,
				Foreground = _p.Muted,
				TextWrapping = TextWrapping.Wrap
			});
			_colC.Children.Add(SideCard(color, stackPanel));
			return;
		}
		if (current == null || cache == null || cache.Place != current.Id || double.IsNaN(cache.Temp))
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = ((current != null) ? L("Đang tải thời tiết… (cần mạng)", "Loading weather… (needs internet)") : ((usingGps && LunarWeatherService.LocationDenied) ? L("Định vị của Windows đang tắt. Bật ở Cài đặt › Quyền riêng tư › Vị trí để lấy đúng chỗ bạn đứng, hoặc bấm ô ở trên để chọn tỉnh.", "Windows location is off. Turn it on in Settings › Privacy › Location for your exact spot, or click the box above to pick a province.") : (usingGps ? L("Đang lấy vị trí chính xác của máy…", "Getting this PC's precise location…") : L("Bấm ô tỉnh ở trên để chọn nơi xem thời tiết.", "Click the province box above to choose a place.")))),
				FontSize = 12.0,
				Foreground = _p.Muted,
				TextWrapping = TextWrapping.Wrap
			});
			_colC.Children.Add(SideCard(color, stackPanel));
			return;
		}
		string item = LunarWeatherLogic.Describe(cache.Code, en).Text;
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		FrameworkElement frameworkElement = WxIcon(cache.Code, 40.0);
		frameworkElement.VerticalAlignment = VerticalAlignment.Center;
		frameworkElement.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
		grid.Children.Add(frameworkElement);
		StackPanel stackPanel2 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel3.Children.Add(new TextBlock
		{
			Text = R(cache.Temp) + "°C",
			FontSize = 26.0,
			FontWeight = FontWeights.Bold,
			Foreground = _p.Text
		});
		stackPanel3.Children.Add(new TextBlock
		{
			Text = item,
			FontSize = 13.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = _p.Text,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(8.0, 4.0, 0.0, 0.0)
		});
		stackPanel2.Children.Add(stackPanel3);
		List<string> list = new List<string>();
		if (!double.IsNaN(cache.Feels))
		{
			list.Add(L("Cảm giác " + R(cache.Feels) + "°C", "Feels " + R(cache.Feels) + "°C"));
		}
		if (cache.Humidity >= 0)
		{
			list.Add(L($"Ẩm {cache.Humidity} %", $"Humidity {cache.Humidity} %"));
		}
		if (!double.IsNaN(cache.Wind))
		{
			list.Add(L("Gió " + R(cache.Wind) + " km/h", "Wind " + R(cache.Wind) + " km/h"));
		}
		if (!double.IsNaN(cache.Pressure))
		{
			list.Add(L("Áp suất " + R(cache.Pressure) + " hPa", "Pressure " + R(cache.Pressure) + " hPa"));
		}
		stackPanel2.Children.Add(new TextBlock
		{
			Text = string.Join(" · ", list),
			FontSize = 11.5,
			Foreground = _p.Muted,
			TextWrapping = TextWrapping.Wrap
		});
		if (!double.IsNaN(cache.Uv))
		{
			string text3 = cache.Uv.ToString("0.#", CultureInfo.InvariantCulture);
			stackPanel2.Children.Add(new TextBlock
			{
				Text = L("Tia UV " + text3 + " — " + LunarWeatherLogic.UvLevel(cache.Uv, en: false), "UV index " + text3 + " — " + LunarWeatherLogic.UvLevel(cache.Uv, en: true)),
				FontSize = 11.5,
				Foreground = ((cache.Uv >= 8.0) ? _p.Holiday : ((cache.Uv >= 6.0) ? _p.Mine : _p.Muted))
			});
		}
		Grid.SetColumn(stackPanel2, 1);
		grid.Children.Add(stackPanel2);
		stackPanel.Children.Add(grid);
		UniformGrid uniformGrid = new UniformGrid
		{
			Columns = Math.Max(1, Math.Min(7, cache.Days.Count)),
			Margin = new Thickness(0.0, 5.0, 0.0, 0.0)
		};
		foreach (LunarWeatherDay item3 in cache.Days.Take(7))
		{
			(string, string) tuple = WeekDays[(int)item3.Date.DayOfWeek];
			string item2 = LunarWeatherLogic.Describe(item3.Code, en).Text;
			bool flag = _wxDay == item3.Date;
			StackPanel stackPanel4 = new StackPanel();
			Border cell = new Border
			{
				Child = stackPanel4,
				CornerRadius = new CornerRadius(8.0),
				Padding = new Thickness(0.0, 3.0, 0.0, 3.0),
				Margin = new Thickness(1.0, 0.0, 1.0, 0.0),
				Cursor = Cursors.Hand,
				Background = (flag ? Tint(new SolidColorBrush(color), _light ? 0.16 : 0.28) : Brushes.Transparent),
				ToolTip = item2 + ((item3.Rain >= 0) ? L($" · mưa {item3.Rain} %", $" · rain {item3.Rain} %") : "") + "\n" + L("Bấm để xem chi tiết ngày này", "Click for this day's details")
			};
			if (!flag)
			{
				cell.MouseEnter += (object s2, MouseEventArgs e2) =>
				{
					cell.Background = _p.Hover;
				};
				cell.MouseLeave += (object s2, MouseEventArgs e2) =>
				{
					cell.Background = Brushes.Transparent;
				};
			}
			DateTime dd = item3.Date;
			cell.MouseLeftButtonUp += (object s2, MouseButtonEventArgs e2) =>
			{
				e2.Handled = true;
				_wxDay = ((_wxDay == dd) ? ((DateTime?)null) : new DateTime?(dd));
				RenderSide();
			};
			string text4;
			if (item3.Date == DateTime.Today)
			{
				text4 = L("Nay", "Today");
			}
			else
			{
				text4 = (en ? tuple.Item2.Substring(0, 3) : ShortVi(item3.Date.DayOfWeek));
			}
			stackPanel4.Children.Add(new TextBlock
			{
				Text = text4,
				FontSize = 11.0,
				Foreground = _p.Muted,
				HorizontalAlignment = HorizontalAlignment.Center
			});
			FrameworkElement frameworkElement2 = WxIcon(item3.Code, 22.0);
			frameworkElement2.HorizontalAlignment = HorizontalAlignment.Center;
			frameworkElement2.Margin = new Thickness(0.0, 1.0, 0.0, 1.0);
			stackPanel4.Children.Add(frameworkElement2);
			if (!double.IsNaN(item3.Max))
			{
				TextBlock textBlock = new TextBlock
				{
					FontSize = 11.5,
					HorizontalAlignment = HorizontalAlignment.Center
				};
				textBlock.Inlines.Add(new Run(R(item3.Max) + "°")
				{
					FontWeight = FontWeights.SemiBold,
					Foreground = _p.Text
				});
				textBlock.Inlines.Add(new Run("/" + R(item3.Min) + "°")
				{
					Foreground = _p.Muted
				});
				stackPanel4.Children.Add(textBlock);
			}
			uniformGrid.Children.Add(cell);
		}
		stackPanel.Children.Add(uniformGrid);
		LunarWeatherDay lunarWeatherDay = ((!_wxDay.HasValue) ? null : cache.Days.Find((LunarWeatherDay x) => x.Date == _wxDay.Value));
		if (lunarWeatherDay != null)
		{
			stackPanel.Children.Add(WeatherDayDetail(lunarWeatherDay, color, en));
		}
		int value = (int)Math.Max(0.0, (DateTime.Now - cache.FetchedAt).TotalMinutes);
		dockPanel.ToolTip = ((cache.WxSource == "IQAir") ? L($"Hiện tại: IQAir · dự báo: Open-Meteo · cập nhật {value} phút trước", $"Now: IQAir · forecast: Open-Meteo · updated {value} min ago") : L($"Open-Meteo · cập nhật {value} phút trước", $"Open-Meteo · updated {value} min ago"));
		_colC.Children.Add(SideCard(color, stackPanel));
		if (cache.Aqi < 0)
		{
			return;
		}
		Brush brush = AqiBrush(cache.Aqi);
		StackPanel stackPanel5 = new StackPanel();
		stackPanel5.Children.Add(SideTitle(L("Chất lượng không khí · " + text, "Air quality · " + text), _p.Text));
		Grid grid2 = new Grid
		{
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		Border element2 = new Border
		{
			Background = brush,
			CornerRadius = new CornerRadius(9.0),
			Padding = new Thickness(10.0, 3.0, 10.0, 4.0),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Child = new StackPanel
			{
				Children = 
				{
					(UIElement)new TextBlock
					{
						Text = cache.Aqi.ToString(CultureInfo.InvariantCulture),
						FontSize = 22.0,
						FontWeight = FontWeights.Bold,
						Foreground = Brushes.White,
						HorizontalAlignment = HorizontalAlignment.Center
					},
					(UIElement)new TextBlock
					{
						Text = "AQI",
						FontSize = 10.0,
						FontWeight = FontWeights.SemiBold,
						Foreground = Brushes.White,
						HorizontalAlignment = HorizontalAlignment.Center,
						Margin = new Thickness(0.0, -3.0, 0.0, 0.0)
					}
				}
			}
		};
		grid2.Children.Add(element2);
		StackPanel stackPanel6 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel6.Children.Add(new TextBlock
		{
			Text = LunarWeatherLogic.AqiLevel(cache.Aqi, en),
			FontSize = 13.5,
			FontWeight = FontWeights.Bold,
			Foreground = brush,
			TextWrapping = TextWrapping.Wrap
		});
		List<string> list2 = new List<string>();
		if (!double.IsNaN(cache.Pm25))
		{
			list2.Add("PM2.5 " + R(cache.Pm25) + " µg/m³");
		}
		if (!double.IsNaN(cache.Pm10))
		{
			list2.Add("PM10 " + R(cache.Pm10) + " µg/m³");
		}
		if (list2.Count > 0)
		{
			stackPanel6.Children.Add(new TextBlock
			{
				Text = string.Join(" · ", list2),
				FontSize = 11.5,
				Foreground = _p.Muted
			});
		}
		string text5 = LunarWeatherLogic.PollutantName(cache.AqiMain);
		if (text5.Length > 0)
		{
			stackPanel6.Children.Add(new TextBlock
			{
				Text = L("Chất ô nhiễm chính: " + text5, "Main pollutant: " + text5),
				FontSize = 11.5,
				Foreground = _p.Muted
			});
		}
		Grid.SetColumn(stackPanel6, 1);
		grid2.Children.Add(stackPanel6);
		stackPanel5.Children.Add(grid2);
		stackPanel5.Children.Add(new TextBlock
		{
			Text = LunarWeatherLogic.AqiAdvice(cache.Aqi, en),
			FontSize = 11.5,
			Foreground = _p.Text,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		});
		bool flag2 = cache.AqiSource == "IQAir";
		string text6 = cache.AqiStation ?? "";
		stackPanel5.Children.Add(new TextBlock
		{
			Text = ((!flag2) ? L("Nguồn: Open-Meteo (mô hình CAMS)", "Source: Open-Meteo (CAMS model)") : ((cache.AqiLocal > 0) ? L($"Ước tính tại chỗ bạn từ {cache.AqiLocal} trạm IQAir gần nhất (gần nhất: {text6}) · bụi PM: Open-Meteo", $"Estimated at your spot from the {cache.AqiLocal} nearest IQAir stations (nearest: {text6}) · PM: Open-Meteo") : (cache.AqiCity ? L("Nguồn: IQAir (cả thành phố " + text6 + ") · bụi PM: Open-Meteo", "Source: IQAir (city-wide " + text6 + ") · PM: Open-Meteo") : L("Nguồn: IQAir (khu " + text6 + ") · bụi PM: Open-Meteo", "Source: IQAir (area " + text6 + ") · PM: Open-Meteo")))),
			FontSize = 10.5,
			Foreground = _p.Muted,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		});
		List<LunarAirStation> list3 = (flag2 ? cache.AqiNear : null);
		if (list3 != null && list3.Count > 0)
		{
			int count = list3.Count;
			TextBlock textBlock2 = new TextBlock
			{
				Text = (_airNearOpen ? L($"Ẩn trạm gần ({count}) ▴", $"Hide nearby stations ({count}) ▴") : L($"Xem trạm gần ({count}) ▾", $"Nearby stations ({count}) ▾")),
				FontSize = 11.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = _p.Accent,
				Cursor = Cursors.Hand,
				Margin = new Thickness(0.0, 5.0, 0.0, 0.0)
			};
			textBlock2.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				e.Handled = true;
				_airNearOpen = !_airNearOpen;
				RenderSide();
			};
			stackPanel5.Children.Add(textBlock2);
			if (_airNearOpen)
			{
				foreach (LunarAirStation item4 in list3)
				{
					Grid grid3 = new Grid
					{
						Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
					};
					grid3.ColumnDefinitions.Add(new ColumnDefinition
					{
						Width = GridLength.Auto
					});
					grid3.ColumnDefinitions.Add(new ColumnDefinition
					{
						Width = new GridLength(1.0, GridUnitType.Star)
					});
					grid3.Children.Add(new Border
					{
						Background = AqiBrush(item4.Aqi),
						CornerRadius = new CornerRadius(5.0),
						Padding = new Thickness(6.0, 1.0, 6.0, 1.0),
						Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
						MinWidth = 34.0,
						VerticalAlignment = VerticalAlignment.Center,
						Child = new TextBlock
						{
							Text = item4.Aqi.ToString(CultureInfo.InvariantCulture),
							FontSize = 11.5,
							FontWeight = FontWeights.Bold,
							Foreground = Brushes.White,
							HorizontalAlignment = HorizontalAlignment.Center
						}
					});
					string value2 = (double.IsNaN(item4.Km) ? "" : item4.Km.ToString("0.#", CultureInfo.InvariantCulture));
					string value3 = item4.Ts.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
					TextBlock element3 = new TextBlock
					{
						Text = L($"{item4.Name} · cách {value2} km · đo lúc {value3}", $"{item4.Name} · {value2} km away · measured {value3}"),
						FontSize = 11.0,
						Foreground = _p.Text,
						TextWrapping = TextWrapping.Wrap,
						VerticalAlignment = VerticalAlignment.Center
					};
					Grid.SetColumn(element3, 1);
					grid3.Children.Add(element3);
					stackPanel5.Children.Add(grid3);
				}
			}
		}
		_colC.Children.Add(SideCard(((SolidColorBrush)brush).Color, stackPanel5));
		static string R(double v)
		{
			return Math.Round(v).ToString("0", CultureInfo.InvariantCulture);
		}
	}

	private static string ShortVi(DayOfWeek d)
	{
		if (d != DayOfWeek.Sunday)
		{
			return "T" + ((int)(d + 1)).ToString(CultureInfo.InvariantCulture);
		}
		return "CN";
	}

	private void CountdownCards(bool en)
	{
		(DateTime, DateTime, bool) tuple = (_today, LunarReminderStore.LastWrite(), en);
		if (_cd != null)
		{
			(DateTime, DateTime, bool) cdKey = _cdKey;
			(DateTime, DateTime, bool) tuple2 = tuple;
			if (!(cdKey.Item1 != tuple2.Item1) && !(cdKey.Item2 != tuple2.Item2) && cdKey.Item3 == tuple2.Item3)
			{
				goto IL_007e;
			}
		}
		_cd = LunarExtras.Cards(_today, LunarReminderStore.Cached(), en);
		_cdKey = tuple;
		goto IL_007e;
		IL_007e:
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true,
			Margin = new Thickness(2.0, 0.0, 0.0, 5.0)
		};
		TextBlock textBlock = new TextBlock
		{
			Text = L("Nhắc nhở ›", "Reminders ›"),
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = _p.Accent,
			Cursor = Cursors.Hand,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
			HideNow();
			LunarToolsWindow.Open(LunarToolsWindow.Tab.Reminders);
		};
		DockPanel.SetDock(textBlock, Dock.Right);
		dockPanel.Children.Add(textBlock);
		dockPanel.Children.Add(SideTitle(L("Đếm ngược ngày sắp tới", "Countdown"), _p.Text));
		_colC.Children.Add(dockPanel);
		Color[] array = new Color[4]
		{
			Color.FromRgb(37, 99, 235),
			Color.FromRgb(220, 38, 38),
			Color.FromRgb(217, 119, 6),
			Color.FromRgb(124, 58, 237)
		};
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		CultureInfo cultureInfo = CultureInfo.GetCultureInfo("vi-VN");
		for (int num = 0; num < _cd.Count; num++)
		{
			LunarCountdownCard lunarCountdownCard = _cd[num];
			bool flag = num == _cd.Count - 1 && num % 2 == 0;
			Color color = (lunarCountdownCard.Mine ? Color.FromRgb(124, 58, 237) : array[Math.Min(num, array.Length - 1)]);
			if (!_light)
			{
				color = Color.FromRgb((byte)Math.Min(255, color.R + 80), (byte)Math.Min(255, color.G + 80), (byte)Math.Min(255, color.B + 80));
			}
			SolidColorBrush solidColorBrush = new SolidColorBrush(color);
			solidColorBrush.Freeze();
			LunarDate lunarDate = VietLunarCalendar.ToLunar(lunarCountdownCard.Date);
			StackPanel stackPanel = new StackPanel();
			stackPanel.Children.Add(new TextBlock
			{
				Text = (en ? lunarCountdownCard.Caption.ToUpperInvariant() : lunarCountdownCard.Caption.ToUpper(cultureInfo)),
				FontSize = 10.0,
				FontWeight = FontWeights.Bold,
				Foreground = solidColorBrush,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
			TextBlock textBlock2 = new TextBlock
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 1.0)
			};
			if (lunarCountdownCard.Days == 1)
			{
				textBlock2.Inlines.Add(new Run(L("Ngày mai", "Tomorrow"))
				{
					FontSize = 19.0,
					FontWeight = FontWeights.Bold,
					Foreground = _p.Text
				});
			}
			else
			{
				textBlock2.Inlines.Add(new Run(lunarCountdownCard.Days.ToString(CultureInfo.InvariantCulture))
				{
					FontSize = 24.0,
					FontWeight = FontWeights.Bold,
					Foreground = _p.Text,
					FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI")
				});
				textBlock2.Inlines.Add(new Run(" " + L("ngày", "days"))
				{
					FontSize = 12.5,
					FontWeight = FontWeights.SemiBold,
					Foreground = _p.Muted
				});
			}
			stackPanel.Children.Add(textBlock2);
			bool flag2 = !string.Equals(lunarCountdownCard.Title, lunarCountdownCard.Caption, StringComparison.OrdinalIgnoreCase);
			string text = L($"{lunarCountdownCard.Date:dd/MM/yyyy} · {lunarDate.Day}/{lunarDate.Month} ÂL", $"{lunarCountdownCard.Date.ToString("MMM d, yyyy", CultureInfo.GetCultureInfo("en-US"))} · lunar {lunarDate.Day}/{lunarDate.Month}");
			StackPanel stackPanel2 = new StackPanel();
			if (flag2)
			{
				stackPanel2.Children.Add(new TextBlock
				{
					Text = lunarCountdownCard.Title,
					FontSize = 12.0,
					FontWeight = FontWeights.SemiBold,
					Foreground = _p.Text,
					TextTrimming = TextTrimming.CharacterEllipsis
				});
			}
			stackPanel2.Children.Add(new TextBlock
			{
				Text = text,
				FontSize = 11.0,
				Foreground = _p.Muted,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
			if (flag)
			{
				stackPanel.Children.Remove(textBlock2);
				DockPanel dockPanel2 = new DockPanel
				{
					LastChildFill = true
				};
				textBlock2.VerticalAlignment = VerticalAlignment.Center;
				textBlock2.Margin = new Thickness(0.0, 0.0, 14.0, 0.0);
				DockPanel.SetDock(textBlock2, Dock.Left);
				stackPanel2.VerticalAlignment = VerticalAlignment.Center;
				dockPanel2.Children.Add(textBlock2);
				dockPanel2.Children.Add(stackPanel2);
				stackPanel.Children.Add(dockPanel2);
			}
			else
			{
				stackPanel.Children.Add(stackPanel2);
			}
			Grid grid2 = new Grid();
			grid2.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(4.0)
			});
			grid2.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid2.Children.Add(new Border
			{
				Background = solidColorBrush,
				CornerRadius = new CornerRadius(2.0),
				Margin = new Thickness(0.0, 2.0, 0.0, 2.0)
			});
			stackPanel.Margin = new Thickness(9.0, 0.0, 0.0, 0.0);
			Grid.SetColumn(stackPanel, 1);
			grid2.Children.Add(stackPanel);
			Border card = new Border
			{
				Background = (_light ? Tint(solidColorBrush, 0.07) : Tint(solidColorBrush, 0.14)),
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(8.0, 7.0, 8.0, 7.0),
				Margin = new Thickness((!flag && num % 2 != 0) ? 4 : 0, 0.0, (!flag && num % 2 != 1) ? 4 : 0, 8.0),
				Child = grid2,
				Cursor = Cursors.Hand,
				ToolTip = L("Bấm để xem ngày này trên lịch", "Click to show this day on the calendar")
			};
			Brush idle = card.Background;
			Brush hot = (_light ? Tint(solidColorBrush, 0.14) : Tint(solidColorBrush, 0.24));
			card.MouseEnter += (object s, MouseEventArgs e) =>
			{
				card.Background = hot;
			};
			card.MouseLeave += (object s, MouseEventArgs e) =>
			{
				card.Background = idle;
			};
			DateTime go = lunarCountdownCard.Date;
			card.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				e.Handled = true;
				Select(go);
			};
			if (grid.RowDefinitions.Count <= num / 2)
			{
				grid.RowDefinitions.Add(new RowDefinition
				{
					Height = GridLength.Auto
				});
			}
			Grid.SetRow(card, num / 2);
			Grid.SetColumn(card, num % 2);
			if (flag)
			{
				Grid.SetColumnSpan(card, 2);
			}
			grid.Children.Add(card);
		}
		_colC.Children.Add(grid);
	}

	private void RenderWeather()
	{
		try
		{
			bool en = En;
			LunarWeatherFile state = LunarWeatherService.State;
			LunarWeatherLogic.Province current = LunarWeatherService.Current;
			_weather.Visibility = ((!state.Enabled) ? Visibility.Collapsed : Visibility.Visible);
			if (!state.Enabled)
			{
				return;
			}
			LunarWeatherData cache = state.Cache;
			if (current == null)
			{
				_weather.Text = "\ud83d\udccd " + L("Chọn tỉnh / thành để xem thời tiết", "Pick a province to see the weather");
				_weather.Foreground = _p.Accent;
				_weather.ToolTip = null;
				return;
			}
			string text = (en ? current.En : current.Vi);
			if (cache == null || cache.Place != current.Id || double.IsNaN(cache.Temp))
			{
				_weather.Text = L("Đang tải thời tiết · " + text, "Loading weather · " + text);
				_weather.Foreground = _p.Muted;
				_weather.ToolTip = null;
				return;
			}
			string item = LunarWeatherLogic.Describe(cache.Code, en).Text;
			_weather.Foreground = _p.Text;
			string value = Math.Round(cache.Temp).ToString("0", CultureInfo.InvariantCulture);
			_weather.Inlines.Clear();
			FrameworkElement frameworkElement = WxIcon(cache.Code, 16.0);
			frameworkElement.Margin = new Thickness(0.0, 0.0, 5.0, -3.0);
			_weather.Inlines.Add(new InlineUIContainer(frameworkElement)
			{
				BaselineAlignment = BaselineAlignment.Center
			});
			_weather.Inlines.Add(new Run(L($"{value}°C · {item} · {text}", $"{value}°C · {item} · {text}")));
			_weather.ToolTip = WeatherTip(cache, text, en);
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarCalendarWindow.Weather", ex);
		}
	}

	private FrameworkElement WeatherTip(LunarWeatherData w, string place, bool en)
	{
		StackPanel sp = new StackPanel
		{
			MaxWidth = 360.0
		};
		string item = LunarWeatherLogic.Describe(w.Code, en).Text;
		sp.Children.Add(new TextBlock
		{
			Text = L(R(w.Temp) + "°C · " + item, R(w.Temp) + "°C · " + item),
			FontWeight = FontWeights.Bold,
			FontSize = 13.0
		});
		sp.Children.Add(new TextBlock
		{
			Text = place,
			FontSize = 11.5,
			Opacity = 0.8,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		});
		if (!double.IsNaN(w.Feels))
		{
			Line(L("Cảm giác như " + R(w.Feels) + "°C", "Feels like " + R(w.Feels) + "°C"));
		}
		if (w.Humidity >= 0)
		{
			Line(L($"Độ ẩm {w.Humidity} %", $"Humidity {w.Humidity} %"));
		}
		if (!double.IsNaN(w.Wind))
		{
			Line(L("Gió " + R(w.Wind) + " km/h", "Wind " + R(w.Wind) + " km/h"));
		}
		if (!double.IsNaN(w.Uv))
		{
			string value = w.Uv.ToString("0.#", CultureInfo.InvariantCulture);
			Line(L($"Tia UV {value} ({LunarWeatherLogic.UvLevel(w.Uv, en: false)})", $"UV index {value} ({LunarWeatherLogic.UvLevel(w.Uv, en: true)})"));
		}
		if (w.Aqi >= 0)
		{
			Line(L($"Không khí AQI {w.Aqi} ({LunarWeatherLogic.AqiLevel(w.Aqi, en: false)})", $"Air quality AQI {w.Aqi} ({LunarWeatherLogic.AqiLevel(w.Aqi, en: true)})"));
		}
		if (w.Days.Count > 0)
		{
			Grid grid = new Grid
			{
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			};
			for (int i = 0; i < 4; i++)
			{
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = GridLength.Auto
				});
			}
			int num = 0;
			foreach (LunarWeatherDay day in w.Days)
			{
				grid.RowDefinitions.Add(new RowDefinition
				{
					Height = GridLength.Auto
				});
				(string, string) tuple = WeekDays[(int)day.Date.DayOfWeek];
				string text = ((day.Date == DateTime.Today) ? L("Hôm nay", "Today") : L($"{tuple.Item1} {day.Date:dd/MM}", tuple.Item2.Substring(0, 3) + " " + day.Date.ToString("MMM d", CultureInfo.GetCultureInfo("en-US"))));
				string item2 = LunarWeatherLogic.Describe(day.Code, en).Text;
				string text2 = (double.IsNaN(day.Max) ? "" : (R(day.Min) + "–" + R(day.Max) + "°C"));
				string text3 = ((day.Rain >= 0) ? L($"mưa {day.Rain} %", $"rain {day.Rain} %") : "");
				string[] array = new string[4] { text, item2, text2, text3 };
				for (int j = 0; j < 4; j++)
				{
					TextBlock element = new TextBlock
					{
						Text = array[j],
						FontSize = 12.0,
						Margin = new Thickness(0.0, 1.0, 12.0, 1.0)
					};
					Grid.SetRow(element, num);
					Grid.SetColumn(element, j);
					grid.Children.Add(element);
				}
				num++;
			}
			sp.Children.Add(grid);
		}
		int value2 = (int)Math.Max(0.0, (DateTime.Now - w.FetchedAt).TotalMinutes);
		sp.Children.Add(new TextBlock
		{
			Text = ((w.WxSource == "IQAir") ? L($"Hiện tại: IQAir · dự báo: Open-Meteo · cập nhật {value2} phút trước · bấm để đổi tỉnh", $"Now: IQAir · forecast: Open-Meteo · updated {value2} min ago · click to change province") : L($"Open-Meteo · cập nhật {value2} phút trước · bấm để đổi tỉnh", $"Open-Meteo · updated {value2} min ago · click to change province")),
			FontSize = 11.0,
			Opacity = 0.7,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		});
		return sp;
		void Line(string s)
		{
			if (!string.IsNullOrEmpty(s))
			{
				sp.Children.Add(new TextBlock
				{
					Text = s,
					FontSize = 12.0,
					TextWrapping = TextWrapping.Wrap
				});
			}
		}
		static string R(double v)
		{
			return Math.Round(v).ToString("0", CultureInfo.InvariantCulture);
		}
	}

	private void ShowWeatherMenu(FrameworkElement target = null)
	{
		ContextMenu contextMenu = new ContextMenu
		{
			PlacementTarget = (target ?? (_weather.IsVisible ? _weather : _clockDate)),
			Placement = PlacementMode.Bottom
		};
		bool en = En;
		LunarWeatherFile state = LunarWeatherService.State;
		MenuItem menuItem = new MenuItem
		{
			Header = L("Làm mới thời tiết", "Refresh weather"),
			IsEnabled = (LunarWeatherService.Current != null)
		};
		menuItem.Click += (object s, RoutedEventArgs e) =>
		{
			LunarWeatherService.RefreshAsync(force: true);
		};
		contextMenu.Items.Add(menuItem);
		MenuItem menuItem2 = new MenuItem
		{
			Header = L("Vị trí chính xác (định vị GPS / Windows)", "Precise location (GPS / Windows location)"),
			IsCheckable = true,
			IsChecked = string.IsNullOrEmpty(state.Province)
		};
		menuItem2.Click += (object s, RoutedEventArgs e) =>
		{
			LunarWeatherService.SetProvince("");
			RenderWeather();
			RenderSide();
		};
		MenuItem menuItem3 = new MenuItem
		{
			Header = L("Mở cài đặt định vị của Windows…", "Open Windows location settings…")
		};
		menuItem3.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				Process.Start(new ProcessStartInfo("ms-settings:privacy-location")
				{
					UseShellExecute = true
				});
			}
			catch (Exception ex)
			{
				Diag.Silent("LunarCalendarWindow.Privacy", ex);
			}
		};
		contextMenu.Items.Add(menuItem2);
		contextMenu.Items.Add(menuItem3);
		MenuItem menuItem4 = new MenuItem
		{
			Header = L("Chọn tỉnh / thành", "Pick a province")
		};
		StringComparer comparer = StringComparer.Create(CultureInfo.GetCultureInfo(en ? "en-US" : "vi-VN"), ignoreCase: true);
		foreach (LunarWeatherLogic.Province item in LunarWeatherLogic.Provinces.OrderBy((LunarWeatherLogic.Province x) => (!en) ? x.Vi : x.En, comparer))
		{
			MenuItem menuItem5 = new MenuItem
			{
				Header = (en ? item.En : item.Vi),
				IsCheckable = true,
				IsChecked = (state.Province == item.Id)
			};
			string id = item.Id;
			menuItem5.Click += (object s, RoutedEventArgs e) =>
			{
				LunarWeatherService.SetProvince(id);
				RenderWeather();
				RenderSide();
			};
			menuItem4.Items.Add(menuItem5);
		}
		contextMenu.Items.Add(menuItem4);
		contextMenu.Items.Add(new Separator());
		bool on = state.Enabled;
		MenuItem menuItem6 = new MenuItem
		{
			Header = (on ? L("Tắt thời tiết", "Turn off weather") : L("Bật thời tiết", "Turn on weather"))
		};
		menuItem6.Click += (object s, RoutedEventArgs e) =>
		{
			LunarWeatherService.SetEnabled(!on);
			RenderWeather();
			RenderSide();
		};
		contextMenu.Items.Add(menuItem6);
		contextMenu.IsOpen = true;
	}

	private static Brush Frozen(Brush b)
	{
		b.Freeze();
		return b;
	}

	private static FrameworkElement Flag(double width)
	{
		double num = width * 2.0 / 3.0;
		double num2 = num * 0.32;
		double num3 = num2 * 0.382;
		double num4 = width / 2.0;
		double num5 = num / 2.0 + num2 * 0.06;
		Polygon polygon = new Polygon
		{
			Fill = FlagStar
		};
		for (int i = 0; i < 10; i++)
		{
			double num6 = -Math.PI / 2.0 + (double)i * Math.PI / 5.0;
			double num7 = ((i % 2 == 0) ? num2 : num3);
			polygon.Points.Add(new Point(num4 + num7 * Math.Cos(num6), num5 + num7 * Math.Sin(num6)));
		}
		Canvas canvas = new Canvas
		{
			Width = width,
			Height = num
		};
		canvas.Children.Add(polygon);
		return new Border
		{
			Width = width,
			Height = num,
			Background = FlagRed,
			CornerRadius = new CornerRadius(2.0),
			Child = canvas,
			BorderBrush = Frozen(new SolidColorBrush(Color.FromArgb(85, byte.MaxValue, byte.MaxValue, byte.MaxValue))),
			BorderThickness = new Thickness(0.6),
			VerticalAlignment = VerticalAlignment.Center,
			ToolTip = L("Việt Nam", "Vietnam")
		};
	}

	private (VietHoliday Holiday, DateTime Date)? NextHoliday(DateTime d)
	{
		if (_nextFor != d)
		{
			_next = VietLunarCalendar.NextMajorHoliday(d);
			_nextFor = d;
		}
		return _next;
	}

	private static SolidColorBrush Tint(Brush b, double opacity)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush((b is SolidColorBrush solidColorBrush2) ? solidColorBrush2.Color : Colors.Gray);
		solidColorBrush.Opacity = opacity;
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	private Border Chip(string text, Brush bg, Brush fg)
	{
		return new Border
		{
			Background = bg,
			CornerRadius = new CornerRadius(9.0),
			Padding = new Thickness(8.0, 2.0, 8.0, 3.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			Child = new TextBlock
			{
				Text = text,
				FontSize = 11.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = fg
			}
		};
	}

	private static TextBlock Caption(string text, Brush fg)
	{
		return new TextBlock
		{
			Text = text,
			FontSize = 10.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = fg,
			Opacity = 0.9
		};
	}

	private static TextBlock Big(int n, Brush fg)
	{
		return new TextBlock
		{
			Text = n.ToString(CultureInfo.InvariantCulture),
			FontSize = 44.0,
			FontWeight = FontWeights.Bold,
			Foreground = fg,
			Margin = new Thickness(0.0, -4.0, 0.0, -2.0),
			FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI")
		};
	}

	private static TextBlock TextLine(string text, Brush fg, FontWeight w)
	{
		return new TextBlock
		{
			Text = text,
			FontSize = 12.0,
			Foreground = fg,
			FontWeight = w,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
	}

	private void InfoRow(StackPanel rows, Brush accent, string label, string value, double labelW, RowHelp help = null)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 5.0, 0.0, 5.0),
			Background = Brushes.Transparent
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(11.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(labelW)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		Border element = new Border
		{
			Width = 3.0,
			CornerRadius = new CornerRadius(1.5),
			Background = accent,
			HorizontalAlignment = HorizontalAlignment.Left,
			MinHeight = 14.0
		};
		TextBlock textBlock = new TextBlock
		{
			Text = label,
			FontSize = 13.0,
			Foreground = _p.Muted,
			VerticalAlignment = VerticalAlignment.Top
		};
		TextBlock element2 = new TextBlock
		{
			Text = value,
			FontSize = 13.0,
			Foreground = _p.Text,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		};
		if (help != null)
		{
			textBlock.Inlines.Add(new Run(" ⓘ")
			{
				Foreground = _p.Accent,
				FontWeight = FontWeights.SemiBold
			});
			grid.Cursor = Cursors.Help;
			grid.ToolTip = HelpTip(label, accent, help);
			ToolTipService.SetInitialShowDelay(grid, 250);
			ToolTipService.SetShowDuration(grid, 60000);
		}
		Grid.SetColumn(textBlock, 1);
		Grid.SetColumn(element2, 2);
		grid.Children.Add(element);
		grid.Children.Add(textBlock);
		grid.Children.Add(element2);
		if (rows.Children.Count > 0)
		{
			rows.Children.Add(new Border
			{
				Height = 1.0,
				Background = _p.Border,
				Opacity = 0.7
			});
		}
		rows.Children.Add(grid);
	}

	private ToolTip HelpTip(string title, Brush accent, RowHelp h)
	{
		StackPanel sp = new StackPanel
		{
			Width = 400.0
		};
		sp.Children.Add(new TextBlock
		{
			Text = title,
			FontSize = 16.0,
			FontWeight = FontWeights.Bold,
			Foreground = accent,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		});
		if (!string.IsNullOrWhiteSpace(h.Today))
		{
			sp.Children.Add(new Border
			{
				Background = Tint(accent, _light ? 0.1 : 0.22),
				BorderBrush = accent,
				BorderThickness = new Thickness(3.0, 0.0, 0.0, 0.0),
				CornerRadius = new CornerRadius(4.0),
				Padding = new Thickness(10.0, 7.0, 10.0, 8.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
				Child = new StackPanel
				{
					Children = 
					{
						(UIElement)new TextBlock
						{
							Text = L("HÔM NAY", "TODAY"),
							FontSize = 11.0,
							FontWeight = FontWeights.Bold,
							Foreground = accent
						},
						(UIElement)new TextBlock
						{
							Text = h.Today,
							FontSize = 14.5,
							FontWeight = FontWeights.SemiBold,
							Foreground = _p.Text,
							TextWrapping = TextWrapping.Wrap,
							LineHeight = 21.0,
							Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
						}
					}
				}
			});
		}
		Section(L("Là gì?", "What is it?"), h.What);
		Section(L("Hiểu thế nào?", "How to use it"), h.How);
		return new ToolTip
		{
			Content = sp,
			Background = _p.Bg,
			Foreground = _p.Text,
			BorderBrush = _p.Border,
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(14.0, 11.0, 14.0, 10.0),
			HasDropShadow = true
		};
		void Section(string head, string text)
		{
			if (!string.IsNullOrWhiteSpace(text))
			{
				sp.Children.Add(new TextBlock
				{
					Text = head,
					FontSize = 12.5,
					FontWeight = FontWeights.Bold,
					Foreground = _p.Muted,
					Margin = new Thickness(0.0, 4.0, 0.0, 1.0)
				});
				sp.Children.Add(new TextBlock
				{
					Text = text,
					FontSize = 14.0,
					Foreground = _p.Text,
					TextWrapping = TextWrapping.Wrap,
					LineHeight = 20.0,
					Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
				});
			}
		}
	}

	private static string KindIcon(ReminderKind k)
	{
		return k switch
		{
			ReminderKind.Anniversary => "\ud83d\udc9e", 
			ReminderKind.Birthday => "\ud83c\udf82", 
			ReminderKind.DeathAnniversary => "\ud83d\udd6f", 
			_ => "\ud83d\udccc", 
		};
	}

	private static Border MineBox(string icon, string title, string sub, Brush fg, Brush text, double fs)
	{
		double num = fs * 2.2;
		Border element = new Border
		{
			Width = num,
			Height = num,
			CornerRadius = new CornerRadius(num * 0.28),
			BorderBrush = fg,
			BorderThickness = new Thickness(1.4),
			Background = Tint(fg, 0.16),
			VerticalAlignment = VerticalAlignment.Center,
			Child = new TextBlock
			{
				Text = icon,
				FontSize = fs * 1.05,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			}
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = title,
			FontSize = fs,
			FontWeight = FontWeights.Bold,
			Foreground = fg,
			TextWrapping = TextWrapping.Wrap
		});
		if (!string.IsNullOrEmpty(sub))
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = sub,
				FontSize = fs - 1.5,
				Foreground = text,
				TextWrapping = TextWrapping.Wrap
			});
		}
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(element);
		grid.Children.Add(stackPanel);
		return new Border
		{
			Child = grid,
			Background = Tint(fg, 0.1),
			BorderBrush = fg,
			BorderThickness = new Thickness(3.5, 1.0, 1.0, 1.0),
			CornerRadius = new CornerRadius(7.0),
			Padding = new Thickness(7.0, 5.0, 8.0, 5.0),
			Margin = new Thickness(0.0, 5.0, 0.0, 0.0)
		};
	}

	private void Note(StackPanel rows, string text, Brush fg)
	{
		rows.Children.Add(new Border
		{
			Background = Tint(fg, 0.12),
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness(8.0, 4.0, 8.0, 5.0),
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
			Child = new TextBlock
			{
				Text = text,
				FontSize = 12.5,
				Foreground = fg,
				FontWeight = FontWeights.SemiBold,
				TextWrapping = TextWrapping.Wrap
			}
		});
	}
}
