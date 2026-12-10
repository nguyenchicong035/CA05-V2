using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class GpuVramAutoMaxWindow : Window
{
	private sealed class SensorSnap
	{
		public double? Temp;

		public double? Power;

		public double? MemMhz;

		public double? Load;

		public GpuVendorTelemetry.Source LoadSrc;
	}

	private sealed class StatTile : Border
	{
		private readonly TextBlock _value = new TextBlock
		{
			FontSize = 19.0,
			FontWeight = FontWeights.Bold,
			TextTrimming = TextTrimming.CharacterEllipsis
		};

		private readonly TextBlock _sub = new TextBlock
		{
			FontSize = 11.5,
			TextTrimming = TextTrimming.CharacterEllipsis
		};

		public StatTile(string label)
		{
			CornerRadius = new CornerRadius(6.0);
			Padding = new Thickness(10.0, 8.0, 10.0, 8.0);
			Margin = new Thickness(4.0);
			BorderThickness = new Thickness(1.0);
			SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
			SetResourceReference(Border.BorderBrushProperty, "LineBrush");
			StackPanel stackPanel = new StackPanel();
			TextBlock textBlock = new TextBlock
			{
				Text = label,
				FontSize = 11.5,
				FontWeight = FontWeights.SemiBold,
				TextTrimming = TextTrimming.CharacterEllipsis
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			_value.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			_sub.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			stackPanel.Children.Add(textBlock);
			stackPanel.Children.Add(_value);
			stackPanel.Children.Add(_sub);
			Child = stackPanel;
			_value.Text = "—";
		}

		public void Set(string value, string sub)
		{
			if (_value.Text != value)
			{
				_value.Text = value;
			}
			if (_sub.Text != sub)
			{
				_sub.Text = sub;
			}
		}

		public void SetValueBrush(string key)
		{
			_value.SetResourceReference(TextBlock.ForegroundProperty, key);
		}
	}

	private sealed class VramRing : FrameworkElement
	{
		public double Progress;

		public bool Indeterminate = true;

		public bool Done;

		public bool Fail;

		public string Center = "";

		public string Caption = "";

		private double _spin;

		public void Tick()
		{
			_spin = (_spin + 9.0) % 360.0;
			InvalidateVisual();
		}

		protected override void OnRender(DrawingContext dc)
		{
			double actualWidth = ActualWidth;
			double actualHeight = ActualHeight;
			double num = Math.Min(actualWidth, actualHeight) / 2.0 - 10.0;
			if (num <= 4.0)
			{
				return;
			}
			Point point = new Point(actualWidth / 2.0, actualHeight / 2.0);
			Pen pen = new Pen(Res(this, "TrackBrush", Brushes.DimGray), 12.0);
			dc.DrawEllipse(null, pen, point, num, num);
			Pen pen2 = new Pen(Done ? Res(this, Fail ? "ErrBrush" : "OkBrush", Brushes.Green) : Res(this, "AccentBrush", Brushes.DodgerBlue), 12.0)
			{
				StartLineCap = PenLineCap.Round,
				EndLineCap = PenLineCap.Round
			};
			if (Done)
			{
				dc.DrawEllipse(null, pen2, point, num, num);
			}
			else if (Indeterminate)
			{
				DrawArc(dc, pen2, point, num, _spin, 90.0);
			}
			else if (Progress > 0.0)
			{
				if (Progress >= 0.999)
				{
					dc.DrawEllipse(null, pen2, point, num, num);
				}
				else
				{
					DrawArc(dc, pen2, point, num, -90.0, Progress * 360.0);
				}
			}
			Brush b = Res(this, "TextBrush", SystemColors.ControlTextBrush);
			Brush b2 = Res(this, "TextMutedBrush", Brushes.Gray);
			FormattedText formattedText = Text(this, Center, 34.0, b, bold: true);
			if (formattedText.Width > 2.0 * num - 34.0)
			{
				formattedText = Text(this, Center, Math.Max(12.0, 34.0 * (2.0 * num - 34.0) / formattedText.Width), b, bold: true);
			}
			FormattedText formattedText2 = Text(this, Caption, 12.5, b2);
			dc.DrawText(formattedText, new Point(point.X - formattedText.Width / 2.0, point.Y - formattedText.Height / 2.0 - 8.0));
			dc.DrawText(formattedText2, new Point(point.X - formattedText2.Width / 2.0, point.Y + formattedText.Height / 2.0 - 8.0));
		}

		private static void DrawArc(DrawingContext dc, Pen pen, Point c, double r, double startDeg, double sweepDeg)
		{
			double num = startDeg * Math.PI / 180.0;
			double num2 = (startDeg + sweepDeg) * Math.PI / 180.0;
			Point startPoint = new Point(c.X + r * Math.Cos(num), c.Y + r * Math.Sin(num));
			Point point = new Point(c.X + r * Math.Cos(num2), c.Y + r * Math.Sin(num2));
			StreamGeometry streamGeometry = new StreamGeometry();
			using (StreamGeometryContext streamGeometryContext = streamGeometry.Open())
			{
				streamGeometryContext.BeginFigure(startPoint, isFilled: false, isClosed: false);
				streamGeometryContext.ArcTo(point, new Size(r, r), 0.0, sweepDeg > 180.0, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
			}
			streamGeometry.Freeze();
			dc.DrawGeometry(null, pen, streamGeometry);
		}
	}

	private sealed class VramCellMap : FrameworkElement
	{
		public const string KeyFree = "TrackBrush";

		public const string KeyAllocated = "AccentSoftBrush";

		public const string KeyWriting = "AccentBrush";

		public const string KeyReading = "WarnBrush";

		public const string KeyOk = "OkBrush";

		public const string KeyBad = "ErrBrush";

		public GpuVramLive Live;

		public int TotalCells = 64;

		private const double Gap = 3.0;

		private const double MinCell = 14.0;

		private const double MaxCell = 26.0;

		private int Count
		{
			get
			{
				int totalCells = TotalCells;
				GpuVramLive live = Live;
				return Math.Max(1, Math.Max(totalCells, (live != null) ? live.BlockCount : 0));
			}
		}

		private void Geometry(double width, out int cols, out double cell)
		{
			int count = Count;
			if (width <= 0.0 || double.IsInfinity(width))
			{
				width = 800.0;
			}
			cell = 26.0;
			cols = Math.Max(1, (int)((width + 3.0) / (cell + 3.0)));
			while (Math.Ceiling((double)count / (double)cols) > 10.0 && cell > 14.0)
			{
				cell--;
				cols = Math.Max(1, (int)((width + 3.0) / (cell + 3.0)));
			}
		}

		protected override Size MeasureOverride(Size available)
		{
			Geometry(available.Width, out var cols, out var cell);
			int num = (int)Math.Ceiling((double)Count / (double)cols);
			return new Size(double.IsInfinity(available.Width) ? ((double)cols * (cell + 3.0)) : available.Width, (double)num * (cell + 3.0));
		}

		protected override void OnRender(DrawingContext dc)
		{
			Geometry(ActualWidth, out var cols, out var cell);
			int count = Count;
			Brush[] array = new Brush[6]
			{
				Res(this, "TrackBrush", Brushes.DimGray),
				Res(this, "AccentSoftBrush", Brushes.SteelBlue),
				Res(this, "AccentBrush", Brushes.DodgerBlue),
				Res(this, "WarnBrush", Brushes.Orange),
				Res(this, "OkBrush", Brushes.SeaGreen),
				Res(this, "ErrBrush", Brushes.Red)
			};
			GpuVramLive live = Live;
			int num = ((live != null) ? live.BlockCount : 0);
			double num2 = (double)Environment.TickCount64 / 1000.0;
			for (int num3 = 0; num3 < count; num3++)
			{
				byte b = (byte)((live != null && num3 < num && num3 < live.Cells.Length) ? live.Cells[num3] : 0);
				if (b > 5)
				{
					b = 0;
				}
				Rect rectangle = new Rect((double)(num3 % cols) * (cell + 3.0), (double)(num3 / cols) * (cell + 3.0), cell, cell);
				int num4;
				if (b != 2)
				{
					num4 = ((b == 3) ? 1 : 0);
					if (num4 == 0)
					{
						goto IL_016b;
					}
				}
				else
				{
					num4 = 1;
				}
				dc.PushOpacity(0.55 + 0.45 * Math.Abs(Math.Sin(num2 * 5.0 + (double)num3 * 0.35)));
				goto IL_016b;
				IL_016b:
				dc.DrawRoundedRectangle(array[b], null, rectangle, 3.0, 3.0);
				if (num4 != 0)
				{
					dc.Pop();
				}
			}
		}
	}

	private sealed class VramBandwidthChart : FrameworkElement
	{
		private readonly List<double> _v = new List<double>();

		private const int Max = 360;

		public void Clear()
		{
			_v.Clear();
			InvalidateVisual();
		}

		public void Add(double gbs)
		{
			if (double.IsNaN(gbs) || double.IsInfinity(gbs) || gbs < 0.0)
			{
				gbs = 0.0;
			}
			_v.Add(gbs);
			if (_v.Count > 360)
			{
				_v.RemoveAt(0);
			}
			InvalidateVisual();
		}

		protected override void OnRender(DrawingContext dc)
		{
			double actualWidth = ActualWidth;
			double actualHeight = ActualHeight;
			if (actualWidth <= 40.0 || actualHeight <= 20.0)
			{
				return;
			}
			Brush brush = Res(this, "ChartBgBrush", null);
			if (brush != null)
			{
				dc.DrawRoundedRectangle(brush, null, new Rect(0.0, 0.0, actualWidth, actualHeight), 6.0, 6.0);
			}
			Pen pen = new Pen(Res(this, "GridLineBrush", Brushes.DimGray), 1.0);
			Brush b = Res(this, "TextMutedBrush", Brushes.Gray);
			double num = 0.0;
			foreach (double item in _v)
			{
				num = Math.Max(num, item);
			}
			double top = Math.Max(50.0, Math.Ceiling(num * 1.15 / 50.0) * 50.0);
			double pw = actualWidth - 44.0 - 8.0;
			double ph = actualHeight - 16.0;
			for (int i = 0; i <= 4; i++)
			{
				double num2 = 8.0 + ph * (double)i / 4.0;
				dc.DrawLine(pen, new Point(44.0, num2), new Point(actualWidth - 8.0, num2));
				FormattedText formattedText = Text(this, (top * (double)(4 - i) / 4.0).ToString("0", CultureInfo.InvariantCulture), 10.5, b);
				dc.DrawText(formattedText, new Point(38.0 - formattedText.Width, num2 - formattedText.Height / 2.0));
			}
			if (_v.Count < 2)
			{
				FormattedText formattedText2 = Text(this, L("Đang chờ số đo đầu tiên…", "Waiting for the first measurement…"), 12.0, b);
				dc.DrawText(formattedText2, new Point(44.0 + (pw - formattedText2.Width) / 2.0, 8.0 + (ph - formattedText2.Height) / 2.0));
				return;
			}
			StreamGeometry streamGeometry = new StreamGeometry();
			StreamGeometry streamGeometry2 = new StreamGeometry();
			using (StreamGeometryContext streamGeometryContext = streamGeometry.Open())
			{
				streamGeometryContext.BeginFigure(new Point(X(0), Y(_v[0])), isFilled: false, isClosed: false);
				for (int j = 1; j < _v.Count; j++)
				{
					streamGeometryContext.LineTo(new Point(X(j), Y(_v[j])), isStroked: true, isSmoothJoin: true);
				}
			}
			using (StreamGeometryContext streamGeometryContext2 = streamGeometry2.Open())
			{
				streamGeometryContext2.BeginFigure(new Point(X(0), 8.0 + ph), isFilled: true, isClosed: true);
				for (int k = 0; k < _v.Count; k++)
				{
					streamGeometryContext2.LineTo(new Point(X(k), Y(_v[k])), isStroked: true, isSmoothJoin: true);
				}
				streamGeometryContext2.LineTo(new Point(X(_v.Count - 1), 8.0 + ph), isStroked: true, isSmoothJoin: true);
			}
			streamGeometry.Freeze();
			streamGeometry2.Freeze();
			dc.DrawGeometry(Res(this, "AccentSoftBrush", null), null, streamGeometry2);
			dc.DrawGeometry(null, new Pen(Res(this, "AccentBrush", Brushes.DodgerBlue), 2.0)
			{
				LineJoin = PenLineJoin.Round
			}, streamGeometry);
			FormattedText formattedText3 = Text(this, _v[_v.Count - 1].ToString("0", CultureInfo.InvariantCulture) + " GB/s", 12.0, Res(this, "TextBrush", SystemColors.ControlTextBrush), bold: true);
			dc.DrawText(formattedText3, new Point(actualWidth - 8.0 - formattedText3.Width - 4.0, 10.0));
			double X(int num3)
			{
				return 44.0 + pw * (double)num3 / 359.0;
			}
			double Y(double v)
			{
				return 8.0 + ph * (1.0 - Math.Min(1.0, v / top));
			}
		}
	}

	private static GpuVramAutoMaxWindow _open;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private long _luid;

	private string _gpuName = "";

	private GpuBurnInCore.GpuVendor _vendor;

	private long _gpuVram;

	private CancellationTokenSource _cts;

	private GpuVramLive _live;

	private GpuVramAutoMax.RunStats _final;

	private Thread _worker;

	private bool _running;

	private readonly DispatcherTimer _ui = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(100L)
	};

	private long _lastBytes;

	private long _lastTick;

	private long _lastChartTick;

	private volatile SensorSnap _sensor;

	private Thread _sensorThread;

	private volatile bool _sensorRun;

	private readonly TextBlock _title = new TextBlock
	{
		FontSize = 21.0,
		FontWeight = FontWeights.Bold
	};

	private readonly TextBlock _sub = new TextBlock
	{
		FontSize = 13.0,
		Margin = new Thickness(0.0, 2.0, 0.0, 0.0),
		TextWrapping = TextWrapping.Wrap
	};

	private readonly TextBlock _chip = new TextBlock
	{
		FontSize = 12.0,
		FontWeight = FontWeights.SemiBold
	};

	private readonly Border _chipBox = new Border
	{
		CornerRadius = new CornerRadius(999.0),
		Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
		BorderThickness = new Thickness(1.0),
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly VramRing _ring = new VramRing
	{
		Width = 190.0,
		Height = 190.0
	};

	private readonly TextBlock _phase = new TextBlock
	{
		TextWrapping = TextWrapping.Wrap,
		TextAlignment = TextAlignment.Center,
		Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
		FontSize = 12.5,
		MaxWidth = 230.0
	};

	private readonly VramCellMap _map = new VramCellMap
	{
		Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
	};

	private readonly VramBandwidthChart _chart = new VramBandwidthChart
	{
		Height = 150.0,
		Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
	};

	private readonly Border _verdictBox = new Border
	{
		CornerRadius = new CornerRadius(8.0),
		Padding = new Thickness(18.0, 14.0, 18.0, 14.0),
		BorderThickness = new Thickness(1.5),
		Margin = new Thickness(0.0, 0.0, 0.0, 14.0),
		Visibility = Visibility.Collapsed
	};

	private readonly TextBlock _verdict = new TextBlock
	{
		FontSize = 24.0,
		FontWeight = FontWeights.Bold
	};

	private readonly TextBlock _verdictSum = new TextBlock
	{
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
		FontSize = 13.5
	};

	private readonly TextBlock _verdictWhy = new TextBlock
	{
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
		FontSize = 12.5
	};

	private readonly Button _stop = new Button
	{
		Padding = new Thickness(18.0, 7.0, 18.0, 7.0),
		MinWidth = 120.0,
		Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
	};

	private readonly Button _close = new Button
	{
		Padding = new Thickness(18.0, 7.0, 18.0, 7.0),
		MinWidth = 100.0,
		Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
	};

	private readonly StatTile _tVram;

	private readonly StatTile _tRead;

	private readonly StatTile _tWrite;

	private readonly StatTile _tRounds;

	private readonly StatTile _tErr;

	private readonly StatTile _tTime;

	private readonly StatTile _tTemp;

	private readonly StatTile _tMem;

	private readonly StatTile _tPower;

	private readonly StatTile _tLoad;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static void Open(Window owner)
	{
		ConfirmAndRun(owner);
	}

	public static void ConfirmAndRun(Window owner)
	{
		if (AppDialog.Show(owner, L("\ud83d\udd34 NGUY HIỂM — VRAM Auto-Max chiếm GẦN HẾT bộ nhớ đồ họa (VRAM) và ép băng thông bộ nhớ GPU chạy tối đa. Đây là torture test, chỉ dành cho KỸ THUẬT, người dùng thông thường không cần chạy.\n\nTrước khi chạy:\n• Bắt buộc CẮM SẠC.\n• Đặt máy nơi THOÁNG KHÍ, không che quạt / khe tản nhiệt.\n• ĐÓNG game / ứng dụng 3D và LƯU công việc — màn hình có thể giật / đen thoáng qua (TDR, driver tự khởi động lại).\n\nChạy nóng kéo dài có thể làm GIẢM TUỔI THỌ linh kiện. Bấm Dừng để ngắt bất cứ lúc nào.\n\nBấm Đồng ý để chạy ngay.", "\ud83d\udd34 DANGER — VRAM Auto-Max takes NEARLY ALL graphics memory (VRAM) and drives GPU memory bandwidth to the maximum. This is a torture test for TECHNICIANS only; regular users do not need it.\n\nBefore running:\n• Plug in the CHARGER.\n• Place the machine somewhere WELL VENTILATED; do not block fans / vents.\n• CLOSE games / 3D apps and SAVE your work — the screen may briefly stutter / go black (TDR, the driver restarts itself).\n\nRunning hot for a long time can SHORTEN component life. Press Stop to abort at any time.\n\nPress Agree to start now."), L("Cảnh báo — VRAM Auto-Max (chỉ kỹ thuật)", "Warning — VRAM Auto-Max (technicians only)"), MessageBoxButton.YesNo, MessageBoxImage.Exclamation) != MessageBoxResult.Yes)
		{
			return;
		}
		if (_open != null)
		{
			_open.Activate();
			if (!_open._running)
			{
				_open.StartTest();
			}
			return;
		}
		GpuVramAutoMaxWindow w = new GpuVramAutoMaxWindow
		{
			Owner = owner
		};
		_open = w;
		w.Closed += (object? s, EventArgs e) =>
		{
			_open = null;
			w.Shutdown();
		};
		w.Loaded += (object s, RoutedEventArgs e) =>
		{
			w.StartTest();
		};
		w.Show();
	}

	private GpuVramAutoMaxWindow()
	{
		Title = L("CA05 — Kiểm tra VRAM (Auto-Max)", "CA05 — VRAM Test (Auto-Max)");
		Width = 1000.0;
		Height = 780.0;
		MinWidth = 760.0;
		MinHeight = 560.0;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		SetResourceReference(Control.ForegroundProperty, "TextBrush");
		if (TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		FontSize = 14.0;
		UseLayoutRounding = true;
		SnapsToDevicePixels = true;
		_tVram = new StatTile(L("VRAM đã chiếm", "VRAM allocated"));
		_tRead = new StatTile(L("Đọc", "Read"));
		_tWrite = new StatTile(L("Ghi", "Write"));
		_tRounds = new StatTile(L("Vòng · lượt", "Rounds · passes"));
		_tErr = new StatTile(L("Lỗi", "Errors"));
		_tTime = new StatTile(L("Thời gian", "Time"));
		_tTemp = new StatTile(L("Nhiệt GPU", "GPU temp"));
		_tMem = new StatTile(L("Xung bộ nhớ", "Memory clock"));
		_tPower = new StatTile(L("Điện năng", "Power"));
		_tLoad = new StatTile(L("Tải GPU", "GPU load"));
		Content = BuildLayout();
		_stop.Click += (object s, RoutedEventArgs e) =>
		{
			if (_running)
			{
				StopTest();
			}
			else
			{
				StartTest();
			}
		};
		_close.Click += (object s, RoutedEventArgs e) =>
		{
			Close();
		};
		_ui.Tick += (object? s, EventArgs e) =>
		{
			Tick();
		};
		PickGpu();
	}

	private UIElement BuildLayout()
	{
		DockPanel dockPanel = new DockPanel();
		Border border = new Border
		{
			Padding = new Thickness(22.0, 16.0, 22.0, 16.0),
			BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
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
		Border border2 = new Border
		{
			Width = 52.0,
			Height = 52.0,
			CornerRadius = new CornerRadius(8.0),
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
			Background = new SolidColorBrush(Color.FromRgb(118, 185, 0))
		};
		border2.Child = new TextBlock
		{
			Text = "▦",
			FontSize = 28.0,
			Foreground = Brushes.White,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		grid.Children.Add(border2);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		_title.Text = L("VRAM Auto-Max", "VRAM Auto-Max");
		_sub.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(_title);
		stackPanel.Children.Add(_sub);
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		_chipBox.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		_chipBox.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		_chip.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		_chipBox.Child = _chip;
		Grid.SetColumn(_chipBox, 2);
		grid.Children.Add(_chipBox);
		border.Child = grid;
		DockPanel.SetDock(border, Dock.Top);
		dockPanel.Children.Add(border);
		Border border3 = new Border
		{
			Padding = new Thickness(22.0, 10.0, 22.0, 12.0),
			BorderThickness = new Thickness(0.0, 1.0, 0.0, 0.0)
		};
		border3.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border3.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		Grid grid2 = new Grid();
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		TextBlock textBlock = new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.0,
			VerticalAlignment = VerticalAlignment.Center,
			Text = L("⚠ Torture test cho kỹ thuật: cắm sạc, để thoáng khí, đóng game / app 3D. Màn hình có thể giật thoáng qua. Dừng hoặc đóng cửa sổ là trả lại toàn bộ VRAM.", "⚠ Technician torture test: plug in the charger, keep vents clear, close games / 3D apps. The screen may stutter briefly. Stop or close the window to release all VRAM.")
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "WarnBrush");
		grid2.Children.Add(textBlock);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		_close.Content = L("Đóng", "Close");
		stackPanel2.Children.Add(_stop);
		stackPanel2.Children.Add(_close);
		Grid.SetColumn(stackPanel2, 1);
		grid2.Children.Add(stackPanel2);
		border3.Child = grid2;
		DockPanel.SetDock(border3, Dock.Bottom);
		dockPanel.Children.Add(border3);
		StackPanel stackPanel3 = new StackPanel
		{
			Margin = new Thickness(20.0, 16.0, 20.0, 8.0)
		};
		ScrollViewer element = new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Content = stackPanel3
		};
		dockPanel.Children.Add(element);
		StackPanel stackPanel4 = new StackPanel();
		stackPanel4.Children.Add(_verdict);
		stackPanel4.Children.Add(_verdictSum);
		stackPanel4.Children.Add(_verdictWhy);
		_verdictSum.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		_verdictWhy.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		_verdictBox.Child = stackPanel4;
		stackPanel3.Children.Add(_verdictBox);
		Grid grid3 = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(14.0)
		});
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		StackPanel stackPanel5 = new StackPanel
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Children = { (UIElement)_ring }
		};
		_phase.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel5.Children.Add(_phase);
		Border border4 = Card(stackPanel5);
		border4.Margin = new Thickness(0.0);
		border4.Width = 270.0;
		grid3.Children.Add(border4);
		UniformGrid uniformGrid = new UniformGrid
		{
			Columns = 5,
			Rows = 2
		};
		StatTile[] array = new StatTile[10] { _tVram, _tRead, _tWrite, _tRounds, _tErr, _tTime, _tTemp, _tMem, _tPower, _tLoad };
		foreach (StatTile element2 in array)
		{
			uniformGrid.Children.Add(element2);
		}
		Border border5 = Card(uniformGrid);
		border5.Margin = new Thickness(0.0);
		border5.Padding = new Thickness(10.0, 10.0, 10.0, 10.0);
		Grid.SetColumn(border5, 2);
		grid3.Children.Add(border5);
		stackPanel3.Children.Add(grid3);
		StackPanel stackPanel6 = new StackPanel();
		stackPanel6.Children.Add(Header(L("Bản đồ VRAM — mỗi ô là 1 khối 64 MB", "VRAM map — each cell is one 64 MB block")));
		stackPanel6.Children.Add(Legend());
		stackPanel6.Children.Add(_map);
		stackPanel3.Children.Add(Card(stackPanel6));
		StackPanel stackPanel7 = new StackPanel();
		stackPanel7.Children.Add(Header(L("Băng thông VRAM (GB/s) theo thời gian", "VRAM bandwidth (GB/s) over time")));
		stackPanel7.Children.Add(_chart);
		stackPanel3.Children.Add(Card(stackPanel7));
		TextBlock textBlock2 = new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.0,
			Margin = new Thickness(2.0, 0.0, 2.0, 10.0),
			Text = L("Cách kiểm: compute shader Direct3D 12 chạy NGAY TRÊN GPU — mỗi vòng: ghi mẫu theo địa chỉ → đọc-so rồi ghi đảo bit → đọc-so mẫu đảo; kiểu mẫu xoay vòng băm địa chỉ (seed theo vòng) / bàn cờ / bit chạy. Lỗi được GPU tự đếm, chỉ chép bộ đếm nhỏ về CPU. Mặc định 10 phút rồi tự kết thúc.", "Method: a Direct3D 12 compute shader runs ON THE GPU — each round: write address pattern → verify then write inverted → verify inverted; patterns rotate between address hash (per-round seed) / checkerboard / walking ones. The GPU counts errors itself; only a small counter buffer is copied back to the CPU. Runs 10 minutes by default, then finishes.")
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel3.Children.Add(textBlock2);
		return dockPanel;
	}

	private static Border Card(UIElement child)
	{
		Border border = new Border();
		border.CornerRadius = new CornerRadius(8.0);
		border.BorderThickness = new Thickness(1.0);
		border.Padding = new Thickness(18.0, 16.0, 18.0, 16.0);
		border.Margin = new Thickness(0.0, 0.0, 0.0, 14.0);
		border.Child = child;
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		return border;
	}

	private static TextBlock Header(string text)
	{
		TextBlock textBlock = new TextBlock();
		textBlock.Text = text;
		textBlock.FontSize = 15.0;
		textBlock.FontWeight = FontWeights.SemiBold;
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		return textBlock;
	}

	private static UIElement Legend()
	{
		WrapPanel wp = new WrapPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		Add("TrackBrush", L("Chưa chiếm", "Not allocated"));
		Add("AccentSoftBrush", L("Đã cấp phát", "Allocated"));
		Add("AccentBrush", L("Đang ghi", "Writing"));
		Add("WarnBrush", L("Đang đọc-so", "Verifying"));
		Add("OkBrush", L("OK", "OK"));
		Add("ErrBrush", L("Lỗi", "Error"));
		return wp;
		void Add(string key, string text)
		{
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Margin = new Thickness(0.0, 0.0, 16.0, 4.0)
			};
			Border border = new Border
			{
				Width = 12.0,
				Height = 12.0,
				CornerRadius = new CornerRadius(3.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			border.SetResourceReference(Border.BackgroundProperty, key);
			TextBlock textBlock = new TextBlock
			{
				Text = text,
				FontSize = 12.0
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			stackPanel.Children.Add(border);
			stackPanel.Children.Add(textBlock);
			wp.Children.Add(stackPanel);
		}
	}

	private void PickGpu()
	{
		try
		{
			List<GpuStress.AdapterDesc> list = GpuStress.ListAdapters();
			int num = GpuVendorTelemetry.PickVramAdapter(list);
			if (num >= 0)
			{
				GpuStress.AdapterDesc adapterDesc = list[num];
				_luid = adapterDesc.Luid;
				_gpuName = adapterDesc.Name ?? "";
				_gpuVram = adapterDesc.DedicatedVideoMemory;
				_vendor = GpuVendorTelemetry.VendorFromPciId(adapterDesc.VendorId);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuVramAutoMaxWindow.PickGpu", ex);
		}
		_map.TotalCells = (int)((_gpuVram > 0) ? Math.Min(4096L, (_gpuVram + 67108864 - 1) / 67108864) : 64);
		if (_luid == 0L)
		{
			_sub.Text = L("Không tìm thấy card đồ họa RỜI.", "No discrete GPU found.");
			_phase.Text = L("VRAM Auto-Max chỉ dùng cho GPU rời (có VRAM riêng) — iGPU không có VRAM riêng để nạp đầy.", "VRAM Auto-Max is only for discrete GPUs (with dedicated VRAM) — an iGPU has no dedicated VRAM to fill.");
			SetChip(L("Không có card rời", "No discrete GPU"), "ErrBrush");
			_stop.Content = L("Chạy lại", "Run again");
			_stop.IsEnabled = false;
		}
		else
		{
			_sub.Text = L(_gpuName + " — " + Gb(_gpuVram) + " VRAM riêng", _gpuName + " — " + Gb(_gpuVram) + " dedicated VRAM");
			SetChip(L("Sẵn sàng", "Ready"), "TextMutedBrush");
			_stop.Content = L("Chạy lại", "Run again");
		}
		RefreshStats();
	}

	private void SetChip(string text, string brushKey)
	{
		_chip.Text = text;
		_chip.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
	}

	private void StartTest()
	{
		if (_running || _luid == 0L || (_worker != null && _worker.IsAlive))
		{
			return;
		}
		_running = true;
		_cts = new CancellationTokenSource();
		_live = new GpuVramLive
		{
			AdapterName = _gpuName,
			TotalVramBytes = _gpuVram
		};
		_map.Live = _live;
		_ring.Done = false;
		_ring.Fail = false;
		_final = null;
		_chart.Clear();
		_lastBytes = 0L;
		_lastTick = Environment.TickCount64;
		_lastChartTick = _lastTick;
		_verdictBox.Visibility = Visibility.Collapsed;
		_stop.Content = L("Dừng", "Stop");
		_stop.IsEnabled = true;
		SetChip(L("Đang chạy", "Running"), "AccentBrush");
		CancellationToken ct = _cts.Token;
		GpuVramLive live = _live;
		long luid = _luid;
		_worker = new Thread(() =>
		{
			GpuVramAutoMax.RunStats st;
			try
			{
				st = GpuVramDevice.Run(luid, GpuVramAutoMax.DefaultDuration, ct, live);
			}
			catch (Exception ex)
			{
				Diag.Silent("GpuVramAutoMaxWindow.Run", ex);
				st = new GpuVramAutoMax.RunStats
				{
					Error = ex.Message
				};
			}
			try
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					Finish(st, live);
				}));
			}
			catch (Exception ex2)
			{
				Diag.Silent("GpuVramAutoMaxWindow.Finish", ex2);
			}
		})
		{
			IsBackground = true,
			Name = "GpuVramAutoMax"
		};
		_worker.Start();
		StartSensors();
		_ui.Start();
	}

	private void StopTest()
	{
		try
		{
			_cts?.Cancel();
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuVramAutoMaxWindow.Stop", ex);
		}
		_stop.IsEnabled = false;
		_stop.Content = L("Đang dừng…", "Stopping…");
	}

	private void Shutdown()
	{
		try
		{
			_cts?.Cancel();
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuVramAutoMaxWindow.Shutdown", ex);
		}
		_ui.Stop();
		_sensorRun = false;
	}

	private void Finish(GpuVramAutoMax.RunStats st, GpuVramLive live)
	{
		if (live == _live)
		{
			_running = false;
			_final = st;
			_ui.Stop();
			_sensorRun = false;
			Tick();
			GpuVramAutoMax.Verdict verdict = GpuVramAutoMax.Judge(st);
			string text = verdict switch
			{
				GpuVramAutoMax.Verdict.Fail => "ErrBrush", 
				GpuVramAutoMax.Verdict.Pass => "OkBrush", 
				_ => "WarnBrush", 
			};
			_verdict.Text = GpuVramAutoMax.VerdictText(verdict);
			_verdict.SetResourceReference(TextBlock.ForegroundProperty, text);
			_verdictBox.SetResourceReference(Border.BorderBrushProperty, text);
			_verdictBox.SetResourceReference(Border.BackgroundProperty, verdict switch
			{
				GpuVramAutoMax.Verdict.Fail => (object)"ErrBgBrush", 
				GpuVramAutoMax.Verdict.Pass => "OkBgBrush", 
				_ => "WarnBgBrush", 
			});
			_verdictSum.Text = GpuVramAutoMax.Summary(st);
			List<string> list = GpuVramAutoMax.Reasons(st);
			_verdictWhy.Text = string.Join("\n", list.Select((string x) => "• " + x));
			_verdictWhy.Visibility = ((list.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
			_verdictBox.Visibility = Visibility.Visible;
			_ring.Done = true;
			_ring.Fail = verdict == GpuVramAutoMax.Verdict.Fail;
			_ring.Indeterminate = false;
			_ring.Center = GpuVramAutoMax.VerdictText(verdict);
			_ring.Caption = (st.StoppedByUser ? L("đã dừng · " + Mmss(st.Elapsed), "stopped · " + Mmss(st.Elapsed)) : L("đã xong · " + Mmss(st.Elapsed), "finished · " + Mmss(st.Elapsed)));
			_ring.InvalidateVisual();
			SetChip(L("Đã xong — đã trả lại VRAM", "Finished — VRAM released"), text);
			_phase.Text = (st.StoppedByUser ? L("Đã dừng — đã trả lại toàn bộ VRAM.", "Stopped — all VRAM released.") : L("Đã xong — đã trả lại toàn bộ VRAM.", "Finished — all VRAM released."));
			_stop.Content = L("Chạy lại", "Run again");
			_stop.IsEnabled = true;
			try
			{
				_cts?.Dispose();
			}
			catch
			{
			}
			_cts = null;
		}
	}

	private void Tick()
	{
		GpuVramLive live = _live;
		if (live == null)
		{
			return;
		}
		long tickCount = Environment.TickCount64;
		long num = Interlocked.Read(in live.BytesMoved);
		if (tickCount - _lastChartTick >= 500)
		{
			double num2 = (double)(tickCount - _lastChartTick) / 1000.0;
			double gbs = (double)(num - _lastBytes) / num2 / 1000000000.0;
			if (live.Phase == GpuVramLive.Stage.Testing)
			{
				_chart.Add(gbs);
			}
			_lastBytes = num;
			_lastChartTick = tickCount;
		}
		switch (live.Phase)
		{
		case GpuVramLive.Stage.Starting:
			_ring.Indeterminate = true;
			_ring.Center = "…";
			_ring.Caption = L("khởi tạo", "starting");
			_phase.Text = L("Đang mở card + biên dịch shader…", "Opening the card + compiling shader…");
			break;
		case GpuVramLive.Stage.Allocating:
		{
			_ring.Indeterminate = true;
			long num3 = Interlocked.Read(in live.AllocatedBytes);
			double num4 = ((live.FreeBytesAtStart > 0) ? ((double)num3 * 100.0 / (double)live.FreeBytesAtStart) : 0.0);
			_ring.Center = num4.ToString("0", Inv) + "%";
			_ring.Caption = L("đang chiếm VRAM", "allocating");
			_phase.Text = L("Đang chiếm VRAM tới khi driver từ chối… " + Gb(num3), "Allocating VRAM until the driver refuses… " + Gb(num3));
			break;
		}
		case GpuVramLive.Stage.Testing:
		{
			_ring.Indeterminate = false;
			double num5 = Math.Min(1.0, live.Clock.Elapsed.TotalSeconds / Math.Max(1.0, live.Duration.TotalSeconds));
			_ring.Progress = num5;
			_ring.Center = (num5 * 100.0).ToString("0", Inv) + "%";
			TimeSpan timeSpan = live.Duration - live.Clock.Elapsed;
			if (timeSpan < TimeSpan.Zero)
			{
				timeSpan = TimeSpan.Zero;
			}
			_ring.Caption = L("còn " + Mmss(timeSpan), Mmss(timeSpan) + " left");
			GpuVramAutoMax.PassSpec pass = live.Pass;
			_phase.Text = L($"Vòng {live.Round + 1} · {GpuVramAutoMax.OpName(pass.Op)} · mẫu {GpuVramAutoMax.KindName(pass.Kind)}", $"Round {live.Round + 1} · {GpuVramAutoMax.OpName(pass.Op)} · {GpuVramAutoMax.KindName(pass.Kind)} pattern");
			break;
		}
		case GpuVramLive.Stage.Releasing:
			if (!_ring.Done)
			{
				_ring.Indeterminate = true;
				_ring.Caption = L("đang trả VRAM", "releasing");
				_phase.Text = L("Đang giải phóng VRAM…", "Releasing VRAM…");
			}
			break;
		}
		if (live.ErrorWords > 0)
		{
			SetChip(L("Có lỗi VRAM!", "VRAM errors!"), "ErrBrush");
		}
		RefreshStats();
		_ring.Tick();
		_map.InvalidateVisual();
	}

	private void RefreshStats()
	{
		GpuVramLive live = _live;
		long num;
		if (_final != null)
		{
			num = _final.AllocatedBytes;
		}
		else
		{
			num = ((live != null) ? Interlocked.Read(in live.AllocatedBytes) : 0);
		}
		long num2 = live?.FreeBytesAtStart ?? 0;
		string text = ((double)_gpuVram / 1073741824.0).ToString("0.0", Inv);
		_tVram.Set((live == null) ? "—" : Gb(num), (num2 > 0) ? L($"{(double)num * 100.0 / (double)num2:0.0} % trống", $"{(double)num * 100.0 / (double)num2:0.0} % of free") : L("/ " + text + " GB", "/ " + text + " GB"));
		_tRead.Set((live == null || double.IsNaN(live.ReadGBs)) ? "—" : (live.ReadGBs.ToString("0", Inv) + " GB/s"), L("lượt đọc-so", "verify passes"));
		_tWrite.Set((live == null || double.IsNaN(live.WriteGBs)) ? "—" : (live.WriteGBs.ToString("0", Inv) + " GB/s"), (live != null && !double.IsNaN(live.AvgGBs)) ? L($"TB {live.AvgGBs:0} GB/s", $"avg {live.AvgGBs:0} GB/s") : L("lượt ghi", "write passes"));
		_tRounds.Set((live == null) ? "—" : $"{live.RoundsDone} · {Interlocked.Read(in live.PassesDone)}", L("vòng trọn · lượt", "full rounds · passes"));
		long num3 = ((live != null) ? Interlocked.Read(in live.ErrorWords) : 0);
		_tErr.Set((live == null) ? "—" : num3.ToString("N0", Inv), (live != null && live.BitErrors > 0) ? L($"{live.BitErrors:N0} bit", $"{live.BitErrors:N0} bits") : L("word sai", "bad words"));
		StatTile tErr = _tErr;
		string valueBrush;
		if (num3 > 0)
		{
			valueBrush = "ErrBrush";
		}
		else
		{
			valueBrush = ((live != null && live.PassesDone > 0) ? "OkBrush" : "TextBrush");
		}
		tErr.SetValueBrush(valueBrush);
		_tTime.Set((live == null) ? "—" : Mmss(live.Clock.Elapsed), "/ " + Mmss(GpuVramAutoMax.DefaultDuration));
		SensorSnap sensor = _sensor;
		_tTemp.Set((sensor == null || !sensor.Temp.HasValue) ? "—" : (sensor.Temp.Value.ToString("0", Inv) + " °C"), "");
		_tMem.Set((sensor == null || !sensor.MemMhz.HasValue) ? "—" : (sensor.MemMhz.Value.ToString("0", Inv) + " MHz"), "");
		_tPower.Set((sensor == null || !sensor.Power.HasValue) ? "—" : (sensor.Power.Value.ToString("0.0", Inv) + " W"), "");
		_tLoad.Set((sensor == null || !sensor.Load.HasValue) ? "—" : (sensor.Load.Value.ToString("0", Inv) + " %"), (sensor == null) ? "" : GpuVendorTelemetry.SourceName(sensor.LoadSrc));
	}

	private static string Gb(long b)
	{
		return ((double)b / 1073741824.0).ToString("0.00", Inv) + " GB";
	}

	private static string Mmss(TimeSpan t)
	{
		return ((int)t.TotalMinutes).ToString("00", Inv) + ":" + t.Seconds.ToString("00", Inv);
	}

	private void StartSensors()
	{
		if (_sensorThread != null && _sensorThread.IsAlive)
		{
			_sensorRun = true;
			return;
		}
		_sensorRun = true;
		string name = _gpuName;
		GpuBurnInCore.GpuVendor vendor = _vendor;
		long luid = _luid;
		_sensorThread = new Thread(() =>
		{
			GpuEngineUtil gpuEngineUtil = null;
			try
			{
				while (_sensorRun)
				{
					SensorSnap sensorSnap = new SensorSnap();
					double? lhmLoad = null;
					try
					{
						GpuInfoService.GpuSensorSample gpuSample = GpuInfoService.GetGpuSample(name, vendor);
						sensorSnap.Temp = gpuSample.TemperatureC;
						sensorSnap.Power = gpuSample.PowerWatts;
						lhmLoad = gpuSample.LoadPercent;
					}
					catch (Exception ex)
					{
						Diag.Silent("GpuVramAutoMaxWindow.Sample", ex);
					}
					try
					{
						SensorReading[] array = App.Sensors?.Latest;
						if (array != null && !string.IsNullOrWhiteSpace(name))
						{
							SensorReading sensorReading = array.FirstOrDefault((SensorReading x) => x != null && x.Kind == SensorKind.Clock && (x.HardwareType ?? "").StartsWith("Gpu", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(x.Hardware) && (x.Hardware.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf(x.Hardware, StringComparison.OrdinalIgnoreCase) >= 0) && string.Equals(x.Name, "GPU Memory", StringComparison.OrdinalIgnoreCase));
							if (sensorReading != null && sensorReading.Value > 0.0 && sensorReading.Value < 40000.0)
							{
								sensorSnap.MemMhz = sensorReading.Value;
							}
						}
						if (!sensorSnap.MemMhz.HasValue && vendor == GpuBurnInCore.GpuVendor.Nvidia && NvmlTelemetryService.TryGetRecent(name, out var data) && data != null)
						{
							if (data.MemoryClockMhz.HasValue && data.MemoryClockMhz.Value > 0.0 && data.MemoryClockMhz.Value < 40000.0)
							{
								sensorSnap.MemMhz = data.MemoryClockMhz.Value;
							}
							if (!sensorSnap.Temp.HasValue && data.TemperatureC.HasValue && data.TemperatureC.Value > 0.0 && data.TemperatureC.Value < 150.0)
							{
								sensorSnap.Temp = data.TemperatureC.Value;
							}
							if (!sensorSnap.Power.HasValue && data.CurrentPowerWatts.HasValue && data.CurrentPowerWatts.Value > 0.0)
							{
								sensorSnap.Power = data.CurrentPowerWatts.Value;
							}
						}
					}
					catch (Exception ex2)
					{
						Diag.Silent("GpuVramAutoMaxWindow.Clock", ex2);
					}
					double? winLoad = null;
					try
					{
						if (gpuEngineUtil == null)
						{
							gpuEngineUtil = new GpuEngineUtil();
						}
						double num = gpuEngineUtil.Read3D(luid);
						if (!double.IsNaN(num))
						{
							winLoad = num;
						}
					}
					catch (Exception ex3)
					{
						Diag.Silent("GpuVramAutoMaxWindow.Load", ex3);
					}
					(double? Value, GpuVendorTelemetry.Source Src) tuple = GpuVendorTelemetry.ResolveVramLoad(vendor, lhmLoad, winLoad);
					double? item = tuple.Value;
					GpuVendorTelemetry.Source item2 = tuple.Src;
					sensorSnap.Load = item;
					sensorSnap.LoadSrc = item2;
					_sensor = sensorSnap;
					for (int num2 = 0; num2 < 10; num2++)
					{
						if (!_sensorRun)
						{
							break;
						}
						Thread.Sleep(100);
					}
				}
			}
			finally
			{
				try
				{
					gpuEngineUtil?.Dispose();
				}
				catch
				{
				}
			}
		})
		{
			IsBackground = true,
			Name = "GpuVramAutoMaxSensors"
		};
		_sensorThread.Start();
	}

	private static Brush Res(FrameworkElement fe, string key, Brush fallback)
	{
		return (fe.TryFindResource(key) as Brush) ?? fallback;
	}

	private static FormattedText Text(FrameworkElement fe, string s, double size, Brush b, bool bold = false)
	{
		FontFamily fontFamily = (fe.TryFindResource("UiFont") as FontFamily) ?? new FontFamily("Segoe UI");
		double pixelsPerDip = 1.0;
		try
		{
			pixelsPerDip = VisualTreeHelper.GetDpi(fe).PixelsPerDip;
		}
		catch
		{
		}
		return new FormattedText(s ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(fontFamily, FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), size, b, pixelsPerDip);
	}
}
