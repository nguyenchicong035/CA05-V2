using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using SysInfoWpf.Services;

namespace SysInfoWpf.Controls;

public sealed class AidaChart : FrameworkElement
{
	private static readonly Color[] PaletteDark;

	private static readonly Color[] PaletteLight;

	private readonly List<ChartSeries> _series = new List<ChartSeries>();

	private bool _alert;

	private bool _blinkOn = true;

	private DispatcherTimer _blink;

	private static Color Bg;

	private static Brush BgBrush;

	private static Brush TextBrush;

	private static Brush TextDim;

	private static Brush DarkText;

	private static Brush HotZone;

	private static Pen GridPen;

	private static Pen GridMajorPen;

	private static Pen FramePen;

	private static Pen FrameAlertPen;

	private static readonly Pen WhitePen;

	private static readonly DashStyle Dash;

	private static readonly Pen WarnPen;

	private static readonly Pen HotPen;

	private static readonly Typeface UiFace;

	private static readonly Typeface UiBold;

	private static readonly Typeface Mono;

	private static readonly Typeface MonoBold;

	private const int Cols = 20;

	private const int Rows = 8;

	private StreamGeometry _gridGeo;

	private StreamGeometry _gridMajorGeo;

	private Rect _gridRect;

	private static readonly List<WeakReference<AidaChart>> Live;

	private static bool _hooked;

	private readonly List<bool> _marks = new List<bool>();

	private static readonly ConcurrentDictionary<string, string> EnCache;

	public static Color[] Palette
	{
		get
		{
			if (!ThemeManager.IsDark)
			{
				return PaletteLight;
			}
			return PaletteDark;
		}
	}

	public IReadOnlyList<ChartSeries> Series => _series;

	public double YMin { get; set; }

	public double YMax { get; set; } = 100.0;

	public string Unit { get; set; } = "";

	public bool AutoMax { get; set; }

	public int MaxPoints { get; set; } = 240;

	public int HistoryPoints { get; set; } = 7200;

	public bool ShowAll { get; set; }

	public bool ColorBands { get; set; }

	public double WarmFrom { get; set; } = 70.0;

	public double HotFrom { get; set; } = 85.0;

	public string MarkLabel { get; set; } = "";

	public string ValueFormat { get; set; } = "F0";

	public double SecondsPerPoint { get; set; } = 0.5;

	public double WarnLine { get; set; } = double.NaN;

	public double HotLine { get; set; } = double.NaN;

	public string AlertText { get; set; } = "CPU quá nhiệt - đang hạ xung";

	public bool AlertActive
	{
		get
		{
			return _alert;
		}
		set
		{
			if (_alert != value)
			{
				_alert = value;
				SyncBlink();
				InvalidateVisual();
			}
		}
	}

	private static Brush Fz(Color c)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(c);
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	private static Pen MakePen(Brush b, double t, DashStyle dash = null)
	{
		Pen pen = new Pen(b, t);
		if (dash != null)
		{
			pen.DashStyle = dash;
		}
		pen.StartLineCap = PenLineCap.Round;
		pen.EndLineCap = PenLineCap.Round;
		pen.LineJoin = PenLineJoin.Round;
		pen.Freeze();
		return pen;
	}

	private static void BuildTheme()
	{
		bool isDark = ThemeManager.IsDark;
		Bg = (isDark ? Color.FromRgb(12, 13, 18) : Color.FromRgb(byte.MaxValue, byte.MaxValue, byte.MaxValue));
		BgBrush = Fz(Bg);
		TextBrush = Fz(isDark ? Color.FromRgb(148, 163, 184) : Color.FromRgb(71, 85, 105));
		TextDim = Fz(isDark ? Color.FromRgb(100, 116, 139) : Color.FromRgb(100, 116, 139));
		DarkText = Fz(isDark ? Color.FromRgb(12, 13, 18) : Colors.White);
		HotZone = Fz(Color.FromArgb((byte)(isDark ? 22 : 20), 239, 68, 68));
		GridPen = MakePen(Fz(isDark ? Color.FromRgb(30, 34, 48) : Color.FromRgb(236, 239, 245)), 1.0);
		GridMajorPen = MakePen(Fz(isDark ? Color.FromRgb(39, 44, 64) : Color.FromRgb(217, 223, 234)), 1.0);
		FramePen = MakePen(Fz(isDark ? Color.FromRgb(42, 47, 66) : Color.FromRgb(195, 203, 219)), 1.0);
		FrameAlertPen = MakePen(Fz(Color.FromRgb(239, 68, 68)), 1.5);
	}

	static AidaChart()
	{
		PaletteDark = new Color[10]
		{
			Color.FromRgb(56, 189, 248),
			Color.FromRgb(16, 185, 129),
			Color.FromRgb(245, 158, 11),
			Color.FromRgb(244, 114, 182),
			Color.FromRgb(168, 85, 247),
			Color.FromRgb(34, 211, 238),
			Color.FromRgb(251, 146, 60),
			Color.FromRgb(163, 230, 53),
			Color.FromRgb(129, 140, 248),
			Color.FromRgb(148, 163, 184)
		};
		PaletteLight = new Color[10]
		{
			Color.FromRgb(2, 132, 199),
			Color.FromRgb(5, 150, 105),
			Color.FromRgb(217, 119, 6),
			Color.FromRgb(219, 39, 119),
			Color.FromRgb(147, 51, 234),
			Color.FromRgb(8, 145, 178),
			Color.FromRgb(234, 88, 12),
			Color.FromRgb(101, 163, 13),
			Color.FromRgb(79, 70, 229),
			Color.FromRgb(100, 116, 139)
		};
		WhitePen = MakePen(Brushes.White, 1.6);
		Dash = new DashStyle(new double[2] { 4.0, 3.0 }, 0.0);
		WarnPen = MakePen(Fz(Color.FromArgb(170, 245, 158, 11)), 1.0, Dash);
		HotPen = MakePen(Fz(Color.FromArgb(192, 239, 68, 68)), 1.0, Dash);
		UiFace = new Typeface(new FontFamily("Segoe UI, Tahoma, Arial"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
		UiBold = new Typeface(new FontFamily("Segoe UI, Tahoma, Arial"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
		Mono = new Typeface(new FontFamily("Segoe UI, Tahoma, Arial"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
		MonoBold = new Typeface(new FontFamily("Segoe UI, Tahoma, Arial"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
		Live = new List<WeakReference<AidaChart>>();
		EnCache = new ConcurrentDictionary<string, string>();
		BuildTheme();
	}

	private static void OnThemeChanged()
	{
		Color[] array = (ThemeManager.IsDark ? PaletteLight : PaletteDark);
		Color[] palette = Palette;
		BuildTheme();
		for (int num = Live.Count - 1; num >= 0; num--)
		{
			if (!Live[num].TryGetTarget(out var target))
			{
				Live.RemoveAt(num);
			}
			else
			{
				foreach (ChartSeries item in target._series)
				{
					int num2 = Array.IndexOf(array, item.Color);
					if (num2 >= 0)
					{
						item.Color = palette[num2];
					}
				}
				target.InvalidateVisual();
			}
		}
	}

	public AidaChart()
	{
		if (!_hooked)
		{
			_hooked = true;
			ThemeManager.Changed += OnThemeChanged;
		}
		Live.Add(new WeakReference<AidaChart>(this));
		ClipToBounds = true;
		SnapsToDevicePixels = true;
		Loaded += (object s, RoutedEventArgs e) =>
		{
			SyncBlink();
		};
		Unloaded += (object s, RoutedEventArgs e) =>
		{
			_blink?.Stop();
		};
	}

	private void SyncBlink()
	{
		if (_alert && IsLoaded)
		{
			if (_blink == null)
			{
				_blink = new DispatcherTimer
				{
					Interval = TimeSpan.FromMilliseconds(500L)
				};
				_blink.Tick += (object? s, EventArgs e) =>
				{
					_blinkOn = !_blinkOn;
					InvalidateVisual();
				};
			}
			_blink.Start();
		}
		else
		{
			_blink?.Stop();
			_blinkOn = true;
		}
	}

	public ChartSeries GetOrAdd(string name, out bool created)
	{
		ChartSeries chartSeries = _series.FirstOrDefault((ChartSeries x) => x.Name == name);
		created = false;
		if (chartSeries != null)
		{
			return chartSeries;
		}
		chartSeries = new ChartSeries
		{
			Name = name,
			Color = Palette[_series.Count % Palette.Length]
		};
		_series.Add(chartSeries);
		created = true;
		return chartSeries;
	}

	public void Add(string name, double v, out bool created)
	{
		ChartSeries orAdd = GetOrAdd(name, out created);
		orAdd.Values.Add(v);
		int num = Math.Max(MaxPoints, HistoryPoints);
		if (orAdd.Values.Count > num)
		{
			orAdd.Values.RemoveRange(0, orAdd.Values.Count - num);
		}
	}

	public void AddMark(bool on)
	{
		_marks.Add(on);
		int num = Math.Max(MaxPoints, HistoryPoints);
		if (_marks.Count > num)
		{
			_marks.RemoveRange(0, _marks.Count - num);
		}
	}

	public void ClearHistory()
	{
		foreach (ChartSeries item in _series)
		{
			item.Values.Clear();
		}
		_marks.Clear();
		InvalidateVisual();
	}

	public void Clear()
	{
		_series.Clear();
		_marks.Clear();
		InvalidateVisual();
	}

	private int WindowPoints()
	{
		if (!ShowAll)
		{
			return Math.Max(2, MaxPoints);
		}
		int val = _series.Select((ChartSeries x) => x.Values.Count).DefaultIfEmpty(0).Max();
		return Math.Max(Math.Max(2, MaxPoints), Math.Max(val, _marks.Count));
	}

	private static string FmtSpan(int sec)
	{
		if (sec < 3600)
		{
			return sec / 60 + ":" + (sec % 60).ToString("00");
		}
		return sec / 3600 + ":" + (sec % 3600 / 60).ToString("00") + ":" + (sec % 60).ToString("00");
	}

	protected override Size MeasureOverride(Size a)
	{
		return new Size(double.IsInfinity(a.Width) ? 300.0 : a.Width, double.IsInfinity(a.Height) ? 150.0 : a.Height);
	}

	private static string Tr(string t)
	{
		if (string.IsNullOrEmpty(t) || !LanguageManager.IsEnglish)
		{
			return t ?? "";
		}
		if (!LanguageManager.HasVietnamese(t))
		{
			return t;
		}
		if (EnCache.Count > 2000)
		{
			EnCache.Clear();
		}
		return EnCache.GetOrAdd(t, (string s) => LanguageManager.Translate(s, toEnglish: true));
	}

	private string AxisLabel(double v)
	{
		string text = Unit ?? "";
		string text2 = ((text.Length > 0 && char.IsLetter(text[0])) ? " " : "");
		return v.ToString("F0", CultureInfo.InvariantCulture) + text2 + text;
	}

	private FormattedText Txt(string t, Brush b, double size = 11.0, Typeface face = null)
	{
		return new FormattedText(Tr(t), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face ?? Mono, size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
	}

	private static double Px(double v)
	{
		return Math.Floor(v) + 0.5;
	}

	private void AddSegments(StreamGeometryContext ctx, Point[] p, bool smooth, Rect plot, bool stroked)
	{
		int num = p.Length;
		if (!smooth)
		{
			for (int i = 1; i < num; i++)
			{
				ctx.LineTo(new Point(p[i].X, p[i - 1].Y), stroked, isSmoothJoin: false);
				ctx.LineTo(p[i], stroked, isSmoothJoin: false);
			}
			return;
		}
		for (int j = 0; j < num - 1; j++)
		{
			Point point = p[Math.Max(j - 1, 0)];
			Point point2 = p[j];
			Point point3 = p[j + 1];
			Point point4 = p[Math.Min(j + 2, num - 1)];
			double y = Math.Max(plot.Top, Math.Min(plot.Bottom, point2.Y + (point3.Y - point.Y) / 6.0));
			double y2 = Math.Max(plot.Top, Math.Min(plot.Bottom, point3.Y - (point4.Y - point2.Y) / 6.0));
			ctx.BezierTo(new Point(point2.X + (point3.X - point.X) / 6.0, y), new Point(point3.X - (point4.X - point2.X) / 6.0, y2), point3, stroked, isSmoothJoin: true);
		}
	}

	protected override void OnRender(DrawingContext dc)
	{
		double actualWidth = ActualWidth;
		double actualHeight = ActualHeight;
		dc.DrawRectangle(BgBrush, null, new Rect(0.0, 0.0, actualWidth, actualHeight));
		double ymax = YMax;
		if (AutoMax)
		{
			double num = (from s in _series
				where s.Visible && s.Values.Count > 0
				select s.Values.Max()).DefaultIfEmpty(YMax).Max();
			if (num > ymax)
			{
				ymax = Math.Ceiling(num / 20.0) * 20.0;
			}
		}
		double num2 = Math.Max(46.0, Txt(AxisLabel(ymax), TextBrush, 10.5).Width + 10.0);
		Rect plot = new Rect(num2, 8.0, Math.Max(10.0, actualWidth - num2 - 68.0), Math.Max(10.0, actualHeight - 8.0 - 20.0));
		double range = Math.Max(1E-09, ymax - YMin);
		if (_gridGeo == null || _gridRect != plot)
		{
			StreamGeometry streamGeometry = new StreamGeometry();
			StreamGeometry streamGeometry2 = new StreamGeometry();
			using (StreamGeometryContext streamGeometryContext = streamGeometry.Open())
			{
				using StreamGeometryContext streamGeometryContext2 = streamGeometry2.Open();
				for (int num3 = 1; num3 < 20; num3++)
				{
					double x = Px(plot.Left + plot.Width * (double)num3 / 20.0);
					StreamGeometryContext streamGeometryContext3 = ((num3 % 5 == 0) ? streamGeometryContext2 : streamGeometryContext);
					streamGeometryContext3.BeginFigure(new Point(x, plot.Top), isFilled: false, isClosed: false);
					streamGeometryContext3.LineTo(new Point(x, plot.Bottom), isStroked: true, isSmoothJoin: false);
				}
				for (int num4 = 1; num4 < 8; num4++)
				{
					double y = Px(plot.Top + plot.Height * (double)num4 / 8.0);
					StreamGeometryContext streamGeometryContext4 = ((num4 % 2 == 0) ? streamGeometryContext2 : streamGeometryContext);
					streamGeometryContext4.BeginFigure(new Point(plot.Left, y), isFilled: false, isClosed: false);
					streamGeometryContext4.LineTo(new Point(plot.Right, y), isStroked: true, isSmoothJoin: false);
				}
			}
			streamGeometry.Freeze();
			streamGeometry2.Freeze();
			_gridGeo = streamGeometry;
			_gridMajorGeo = streamGeometry2;
			_gridRect = plot;
		}
		if (ColorBands)
		{
			byte b = (byte)(ThemeManager.IsDark ? 28 : 22);
			double num5 = YOf(WarmFrom);
			double num6 = YOf(HotFrom);
			dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(b, 16, 185, 129)), null, new Rect(plot.Left, num5, plot.Width, Math.Max(0.0, plot.Bottom - num5)));
			dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(b, 245, 158, 11)), null, new Rect(plot.Left, num6, plot.Width, Math.Max(0.0, num5 - num6)));
			dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(b + 6), 239, 68, 68)), null, new Rect(plot.Left, plot.Top, plot.Width, Math.Max(0.0, num6 - plot.Top)));
		}
		else if (!double.IsNaN(HotLine) && HotLine < ymax && HotLine > YMin)
		{
			dc.DrawRectangle(HotZone, null, new Rect(plot.Left, plot.Top, plot.Width, Math.Max(0.0, YOf(HotLine) - plot.Top)));
		}
		dc.DrawGeometry(null, GridPen, _gridGeo);
		dc.DrawGeometry(null, GridMajorPen, _gridMajorGeo);
		if (!double.IsNaN(WarnLine) && WarnLine < ymax && WarnLine > YMin)
		{
			double y2 = Px(YOf(WarnLine));
			dc.DrawLine(WarnPen, new Point(plot.Left, y2), new Point(plot.Right, y2));
		}
		if (!double.IsNaN(HotLine) && HotLine < ymax && HotLine > YMin)
		{
			double y3 = Px(YOf(HotLine));
			dc.DrawLine(HotPen, new Point(plot.Left, y3), new Point(plot.Right, y3));
		}
		dc.DrawRectangle(null, _alert ? FrameAlertPen : FramePen, new Rect(Px(plot.Left), Px(plot.Top), Math.Floor(plot.Width), Math.Floor(plot.Height)));
		for (int num7 = 0; num7 <= 4; num7++)
		{
			double v = ymax - (ymax - YMin) * (double)num7 / 4.0;
			FormattedText formattedText = Txt(AxisLabel(v), TextBrush, 10.5);
			double val = plot.Top + plot.Height * (double)num7 / 4.0 - formattedText.Height / 2.0;
			val = Math.Max(0.0, Math.Min(actualHeight - 20.0 - formattedText.Height + 4.0, val));
			dc.DrawText(formattedText, new Point(num2 - formattedText.Width - 6.0, val));
		}
		int num8 = WindowPoints();
		double num9 = (double)num8 * SecondsPerPoint;
		for (int num10 = 0; num10 <= 4; num10++)
		{
			string t;
			if (num10 == 4)
			{
				t = "now";
			}
			else
			{
				int sec = (int)Math.Round(num9 * (double)(4 - num10) / 4.0);
				t = "-" + FmtSpan(sec);
			}
			FormattedText formattedText2 = Txt(t, TextDim, 10.0);
			double val2 = plot.Left + plot.Width * (double)num10 / 4.0 - formattedText2.Width / 2.0;
			val2 = Math.Max(plot.Left - 8.0, Math.Min(plot.Right - formattedText2.Width + 8.0, val2));
			dc.DrawText(formattedText2, new Point(val2, plot.Bottom + 4.0));
		}
		double num11 = plot.Width / (double)Math.Max(1, num8 - 1);
		if (_marks.Count > 0)
		{
			SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(48, 239, 68, 68));
			SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromArgb(224, 239, 68, 68));
			int count = _marks.Count;
			int num12 = Math.Max(0, count - num8);
			bool flag = false;
			int num13 = -1;
			for (int num14 = num12; num14 <= count; num14++)
			{
				int num15;
				if (num14 < count)
				{
					num15 = (_marks[num14] ? 1 : 0);
					if (num15 != 0 && num13 < 0)
					{
						num13 = num14;
					}
				}
				else
				{
					num15 = 0;
				}
				if (num15 == 0 && num13 >= 0)
				{
					double num16 = Math.Max(plot.Left, plot.Right - (double)(count - 1 - num13) * num11 - num11 / 2.0);
					double num17 = Math.Min(plot.Right, plot.Right - (double)(count - num14) * num11 + num11 / 2.0);
					if (num17 - num16 < 2.0)
					{
						num17 = num16 + 2.0;
					}
					dc.DrawRectangle(brush, null, new Rect(num16, plot.Top, num17 - num16, plot.Height));
					dc.DrawRectangle(solidColorBrush, null, new Rect(num16, plot.Bottom - 4.0, num17 - num16, 4.0));
					flag = true;
					num13 = -1;
				}
			}
			if (flag && MarkLabel.Length > 0)
			{
				FormattedText formattedText3 = Txt("▮ " + MarkLabel, solidColorBrush, 10.5, UiBold);
				dc.DrawText(formattedText3, new Point(plot.Left + 6.0, plot.Bottom - formattedText3.Height - 6.0));
			}
		}
		List<(double, string, Color)> list = new List<(double, string, Color)>();
		bool flag2 = false;
		foreach (ChartSeries item in _series)
		{
			if (!item.Visible || item.Values.Count == 0)
			{
				continue;
			}
			flag2 = true;
			if (item.PenCache == null)
			{
				item.BrushCache = Fz(item.Color);
				item.PenCache = MakePen(item.BrushCache, 1.7);
				LinearGradientBrush linearGradientBrush = new LinearGradientBrush(Color.FromArgb(85, item.Color.R, item.Color.G, item.Color.B), Color.FromArgb(0, item.Color.R, item.Color.G, item.Color.B), 90.0);
				linearGradientBrush.Freeze();
				item.FillCache = linearGradientBrush;
			}
			int count2 = item.Values.Count;
			int num18 = Math.Max(0, count2 - num8);
			int num19 = Math.Max(1, (int)Math.Ceiling((double)(count2 - num18) / Math.Max(1.0, plot.Width)));
			List<Point> list2 = new List<Point>((count2 - num18) / num19 + 2);
			double v2 = item.Values[count2 - 1];
			for (int num20 = count2; num20 > num18; num20 -= num19)
			{
				int num21 = Math.Max(num18, num20 - num19);
				double num22 = double.MinValue;
				for (int num23 = num21; num23 < num20; num23++)
				{
					if (item.Values[num23] > num22)
					{
						num22 = item.Values[num23];
					}
				}
				list2.Add(new Point(plot.Right - (double)(count2 - num20) * num11, YOf(num22)));
			}
			list2.Reverse();
			Point[] array = list2.ToArray();
			int num24 = array.Length;
			if (num24 >= 2)
			{
				if (item.Fill)
				{
					StreamGeometry streamGeometry3 = new StreamGeometry();
					using (StreamGeometryContext streamGeometryContext5 = streamGeometry3.Open())
					{
						streamGeometryContext5.BeginFigure(new Point(array[0].X, plot.Bottom), isFilled: true, isClosed: true);
						streamGeometryContext5.LineTo(array[0], isStroked: false, isSmoothJoin: false);
						AddSegments(streamGeometryContext5, array, item.Smooth, plot, stroked: false);
						streamGeometryContext5.LineTo(new Point(array[num24 - 1].X, plot.Bottom), isStroked: false, isSmoothJoin: false);
					}
					streamGeometry3.Freeze();
					dc.DrawGeometry(item.FillCache, null, streamGeometry3);
				}
				StreamGeometry streamGeometry4 = new StreamGeometry();
				using (StreamGeometryContext streamGeometryContext6 = streamGeometry4.Open())
				{
					streamGeometryContext6.BeginFigure(array[0], isFilled: false, isClosed: false);
					AddSegments(streamGeometryContext6, array, item.Smooth, plot, stroked: true);
				}
				streamGeometry4.Freeze();
				dc.DrawGeometry(null, item.PenCache, streamGeometry4);
			}
			dc.DrawEllipse(item.BrushCache, null, new Point(array[num24 - 1].X, YOf(v2)), 2.8, 2.8);
			list.Add((YOf(v2), v2.ToString(ValueFormat, CultureInfo.InvariantCulture), item.Color));
		}
		if (!flag2)
		{
			FormattedText formattedText4 = Txt("Đang chờ dữ liệu cảm biến...", TextDim, 12.0, UiFace);
			dc.DrawText(formattedText4, new Point(plot.Left + (plot.Width - formattedText4.Width) / 2.0, plot.Top + (plot.Height - formattedText4.Height) / 2.0));
		}
		if (list.Count > 0)
		{
			int count3 = Math.Max(1, (int)((plot.Height - 16.0) / 16.0));
			List<(double, string, Color)> list3 = list.OrderBy(((double y, string text, Color color) l) => l.y).Take(count3).ToList();
			double[] array2 = list3.Select(((double y, string text, Color color) l) => l.y).ToArray();
			for (int num25 = 1; num25 < array2.Length; num25++)
			{
				if (array2[num25] - array2[num25 - 1] < 16.0)
				{
					array2[num25] = array2[num25 - 1] + 16.0;
				}
			}
			double num26 = array2[^1] - (plot.Bottom - 8.0);
			if (num26 > 0.0)
			{
				for (int num27 = 0; num27 < array2.Length; num27++)
				{
					array2[num27] -= num26;
				}
			}
			double num28 = plot.Top + 8.0 - array2[0];
			if (num28 > 0.0)
			{
				for (int num29 = 0; num29 < array2.Length; num29++)
				{
					array2[num29] += num28;
				}
			}
			for (int num30 = 0; num30 < array2.Length; num30++)
			{
				FormattedText formattedText5 = Txt(list3[num30].Item2, DarkText, 11.0, MonoBold);
				Rect rectangle = new Rect(plot.Right + 6.0, array2[num30] - 8.0, Math.Min(60.0, formattedText5.Width + 10.0), 16.0);
				dc.DrawRoundedRectangle(Fz(list3[num30].Item3), null, rectangle, 3.0, 3.0);
				dc.DrawText(formattedText5, new Point(rectangle.Left + (rectangle.Width - formattedText5.Width) / 2.0, rectangle.Top + (rectangle.Height - formattedText5.Height) / 2.0));
			}
		}
		if (_alert)
		{
			Rect rectangle2 = new Rect(plot.Left + 1.0, plot.Top + 1.0, Math.Max(0.0, plot.Width - 2.0), 24.0);
			byte a = (byte)(_blinkOn ? 230 : 102);
			dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(a, 239, 68, 68)), null, rectangle2);
			FormattedText formattedText6 = Txt(AlertText, Brushes.White, 12.0, UiBold);
			double num31 = rectangle2.Left + (rectangle2.Width - formattedText6.Width) / 2.0 + 10.0;
			double num32 = rectangle2.Top + rectangle2.Height / 2.0;
			dc.DrawText(formattedText6, new Point(num31, num32 - formattedText6.Height / 2.0));
			double num33 = num31 - 20.0;
			StreamGeometry streamGeometry5 = new StreamGeometry();
			using (StreamGeometryContext streamGeometryContext7 = streamGeometry5.Open())
			{
				streamGeometryContext7.BeginFigure(new Point(num33 + 7.0, num32 - 7.0), isFilled: false, isClosed: true);
				streamGeometryContext7.LineTo(new Point(num33 + 14.0, num32 + 6.0), isStroked: true, isSmoothJoin: false);
				streamGeometryContext7.LineTo(new Point(num33, num32 + 6.0), isStroked: true, isSmoothJoin: false);
				streamGeometryContext7.BeginFigure(new Point(num33 + 7.0, num32 - 2.5), isFilled: false, isClosed: false);
				streamGeometryContext7.LineTo(new Point(num33 + 7.0, num32 + 1.5), isStroked: true, isSmoothJoin: false);
			}
			streamGeometry5.Freeze();
			dc.DrawGeometry(null, WhitePen, streamGeometry5);
			dc.DrawEllipse(Brushes.White, null, new Point(num33 + 7.0, num32 + 3.8), 0.9, 0.9);
		}
		double YOf(double val3)
		{
			return plot.Bottom - (Math.Max(YMin, Math.Min(ymax, val3)) - YMin) / range * plot.Height;
		}
	}
}
