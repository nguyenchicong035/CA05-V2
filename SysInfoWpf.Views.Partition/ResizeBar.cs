using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class ResizeBar : FrameworkElement
{
	private enum Hit
	{
		None,
		Left,
		Right,
		Body
	}

	public long Range = 1L;

	public long Before;

	public long Size;

	public long Min;

	public long Max = long.MaxValue;

	public long Used;

	public long FreeEnd = -1L;

	public string BorrowLabel = "";

	public bool Split;

	public bool Busy;

	public bool LeftLocked;

	public bool SizeLocked;

	public bool NewMode;

	private Hit _drag;

	private double _grabX;

	private long _startBefore;

	private long _startSize;

	private static readonly Brush TrackL = Fz(243, 244, 246);

	private static readonly Brush TrackD = Fz(31, 41, 55);

	private static readonly Brush PartL = Fz(219, 234, 254);

	private static readonly Brush PartD = Fz(30, 58, 95);

	private static readonly Brush NewL = Fz(209, 250, 229);

	private static readonly Brush NewD = Fz(20, 83, 45);

	private static readonly Brush TextL = Fz(31, 41, 55);

	private static readonly Brush TextD = Fz(229, 231, 235);

	private static readonly Brush FreeL = Fz(191, 219, 254);

	private static readonly Brush FreeD = Fz(51, 77, 117);

	private static readonly Brush Hatch = MakeHatch();

	private static readonly Brush UsedBar = Fz(37, 99, 235);

	private static readonly Brush Locked = Fz(209, 213, 219);

	private static readonly Brush HandleBr = Fz(byte.MaxValue, byte.MaxValue, byte.MaxValue);

	private static readonly Brush HandleHot = Fz(147, 197, 253);

	private static readonly Brush GripBr = Fz(100, 116, 139);

	private static readonly Brush BorrowBr = Fz(22, 163, 74, 34);

	private static readonly Pen Edge = new Pen(Fz(96, 165, 250), 1.0);

	private static readonly Pen NewEdge = new Pen(Fz(52, 211, 153), 1.0);

	private static readonly Pen HandlePen = new Pen(Fz(59, 130, 246), 1.2);

	private static readonly Pen MinPen = new Pen(Fz(239, 68, 68, 128), 1.0)
	{
		DashStyle = DashStyles.Dash
	};

	private Hit _hover;

	public long Borrowed
	{
		get
		{
			if (FreeEnd < 0)
			{
				return 0L;
			}
			return Math.Max(0L, Before + Size - FreeEnd);
		}
	}

	public long After => Math.Max(0L, ((FreeEnd >= 0) ? FreeEnd : Range) - Before - Size);

	private static bool Dk => ThemeManager.IsDark;

	private static Brush Track
	{
		get
		{
			if (!Dk)
			{
				return TrackL;
			}
			return TrackD;
		}
	}

	private static Brush PartBg
	{
		get
		{
			if (!Dk)
			{
				return PartL;
			}
			return PartD;
		}
	}

	private static Brush NewBg
	{
		get
		{
			if (!Dk)
			{
				return NewL;
			}
			return NewD;
		}
	}

	private static Brush TextBr
	{
		get
		{
			if (!Dk)
			{
				return TextL;
			}
			return TextD;
		}
	}

	private static Brush FreeBar
	{
		get
		{
			if (!Dk)
			{
				return FreeL;
			}
			return FreeD;
		}
	}

	public event Action<long> ValueChanged;

	private static Brush Fz(byte r, byte g, byte b, byte a = byte.MaxValue)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	private static Brush MakeHatch()
	{
		LinearGradientBrush linearGradientBrush = new LinearGradientBrush();
		linearGradientBrush.MappingMode = BrushMappingMode.Absolute;
		linearGradientBrush.StartPoint = new Point(0.0, 0.0);
		linearGradientBrush.EndPoint = new Point(8.0, 8.0);
		linearGradientBrush.SpreadMethod = GradientSpreadMethod.Repeat;
		linearGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(80, 128, 128, 128), 0.0));
		linearGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(80, 128, 128, 128), 0.5));
		linearGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(24, 128, 128, 128), 0.5));
		linearGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(24, 128, 128, 128), 1.0));
		linearGradientBrush.Freeze();
		return linearGradientBrush;
	}

	public ResizeBar()
	{
		Height = 62.0;
		Focusable = true;
		Effect = new DropShadowEffect
		{
			BlurRadius = 8.0,
			ShadowDepth = 1.0,
			Opacity = 0.1,
			Direction = 270.0
		};
	}

	private double X(long bytes)
	{
		return Math.Max(0.0, Math.Min(ActualWidth, ActualWidth * (double)bytes / (double)Math.Max(1L, Range)));
	}

	private long B(double px)
	{
		return (long)((double)Range * px / Math.Max(1.0, ActualWidth));
	}

	private static long A(long v)
	{
		return PartFmt.AlignDown(v);
	}

	public void Set(long before, long size, bool raise)
	{
		if (SizeLocked)
		{
			size = Size;
		}
		size = Math.Max(Min, Math.Min(Math.Min(Max, Range), size));
		if (LeftLocked)
		{
			before = Before;
		}
		before = Math.Max(0L, Math.Min(Range - size, before));
		if (before == Before && size == Size)
		{
			InvalidateVisual();
			return;
		}
		Before = before;
		Size = size;
		InvalidateVisual();
		if (raise)
		{
			ValueChanged?.Invoke(size);
		}
	}

	public void SetValue(long v, bool raise)
	{
		Set(Before, (v >= Max) ? Max : A(v), raise);
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	protected override void OnRender(DrawingContext dc)
	{
		double actualWidth = ActualWidth;
		double actualHeight = ActualHeight;
		dc.DrawRoundedRectangle(Track, null, new Rect(0.0, 0.0, actualWidth, actualHeight), 6.0, 6.0);
		if (Busy)
		{
			Txt(dc, L("Đang tính giới hạn Windows cho phép...", "Calculating the limits Windows allows..."), 8.0, actualHeight / 2.0 - 8.0);
			return;
		}
		if (Split)
		{
			double num = X(Size);
			dc.DrawRoundedRectangle(PartBg, Edge, new Rect(0.5, 0.5, Math.Max(1.0, num - 1.0), Math.Max(0.0, actualHeight - 1.0)), 6.0, 6.0);
			dc.DrawRoundedRectangle(NewBg, NewEdge, new Rect(num + 0.5, 0.5, Math.Max(1.0, actualWidth - num - 1.0), Math.Max(0.0, actualHeight - 1.0)), 6.0, 6.0);
			UsedStrip(dc, 0.0, num);
			Txt(dc, L(PartFmt.Size(Size) + " (đã dùng " + PartFmt.Size(Used) + ")", PartFmt.Size(Size) + " (used " + PartFmt.Size(Used) + ")"), 8.0, actualHeight - 24.0);
			Txt(dc, L("Ổ mới: ", "New: ") + PartFmt.Size(Range - Size), num + 8.0, actualHeight - 24.0);
			Grip(dc, num, actualHeight, locked: false, _hover != Hit.None || _drag != Hit.None);
			return;
		}
		double num2 = X(Before);
		double num3 = X(Before + Size);
		dc.DrawRoundedRectangle(Hatch, null, new Rect(0.0, 0.0, Math.Max(0.0, num2), actualHeight), 6.0, 6.0);
		dc.DrawRoundedRectangle(Hatch, null, new Rect(num3, 0.0, Math.Max(0.0, actualWidth - num3), actualHeight), 6.0, 6.0);
		if (FreeEnd >= 0 && FreeEnd < Range)
		{
			double num4 = X(FreeEnd);
			dc.DrawRoundedRectangle(BorrowBr, null, new Rect(num4, 0.0, Math.Max(0.0, actualWidth - num4), actualHeight), 6.0, 6.0);
			dc.DrawLine(new Pen(Fz(22, 163, 74), 1.0)
			{
				DashStyle = DashStyles.Dash
			}, new Point(num4, 0.0), new Point(num4, actualHeight));
			if (actualWidth - Math.Max(num4, num3) > 90.0)
			{
				Txt(dc, L("lấy từ " + BorrowLabel, "from " + BorrowLabel), Math.Max(num4, num3) + 6.0, actualHeight - 24.0);
			}
		}
		dc.DrawRoundedRectangle(PartBg, Edge, new Rect(num2 + 0.5, 0.5, Math.Max(2.0, num3 - num2 - 1.0), Math.Max(0.0, actualHeight - 1.0)), 6.0, 6.0);
		UsedStrip(dc, num2, num3);
		Txt(dc, NewMode ? (L("Phân vùng mới: ", "New partition: ") + PartFmt.Size(Size)) : L(PartFmt.Size(Size) + " (đã dùng " + PartFmt.Size(Used) + ")", PartFmt.Size(Size) + " (used " + PartFmt.Size(Used) + ")"), num2 + 10.0, actualHeight - 24.0);
		if (Before > 1048576)
		{
			Txt(dc, PartFmt.Size(Before), 4.0, 6.0);
		}
		if (After > 1048576)
		{
			Txt(dc, PartFmt.Size(After), num3 + 4.0, 6.0);
		}
		if (Borrowed > 1048576)
		{
			Txt(dc, "+" + PartFmt.Size(Borrowed) + L(" mượn", " borrowed"), Math.Max(num2 + 10.0, num3 - 110.0), 6.0);
		}
		Grip(dc, num2, actualHeight, LeftLocked || SizeLocked, _hover == Hit.Left || _drag == Hit.Left);
		Grip(dc, num3, actualHeight, SizeLocked, _hover == Hit.Right || _drag == Hit.Right);
		double x = X(Before + Size - Min);
		double x2 = X(Before + Min);
		if (!NewMode)
		{
			if (!LeftLocked)
			{
				dc.DrawLine(MinPen, new Point(x, 0.0), new Point(x, actualHeight));
			}
			dc.DrawLine(MinPen, new Point(x2, 0.0), new Point(x2, actualHeight));
		}
	}

	private void UsedStrip(DrawingContext dc, double a, double b)
	{
		double num = Math.Max(0.0, b - a - 12.0);
		double val = ((Size > 0) ? (num * Math.Min(1.0, (double)Used / (double)Size)) : 0.0);
		dc.DrawRoundedRectangle(FreeBar, null, new Rect(a + 8.0, 8.0, Math.Max(0.0, num - 4.0), 10.0), 3.0, 3.0);
		dc.DrawRoundedRectangle(UsedBar, null, new Rect(a + 8.0, 8.0, Math.Max(0.0, Math.Min(val, num - 4.0)), 10.0), 3.0, 3.0);
	}

	private void Grip(DrawingContext dc, double x, double h, bool locked, bool hot)
	{
		dc.DrawRoundedRectangle(rectangle: new Rect(x - 6.0, h / 2.0 - 16.0, 12.0, 32.0), brush: locked ? Locked : (hot ? HandleHot : HandleBr), pen: locked ? null : HandlePen, radiusX: 6.0, radiusY: 6.0);
		Pen pen = new Pen(locked ? Locked : GripBr, 1.2);
		dc.DrawLine(pen, new Point(x - 1.8, h / 2.0 - 7.0), new Point(x - 1.8, h / 2.0 + 7.0));
		dc.DrawLine(pen, new Point(x + 1.8, h / 2.0 - 7.0), new Point(x + 1.8, h / 2.0 + 7.0));
	}

	private void Txt(DrawingContext dc, string s, double x, double y)
	{
		dc.DrawText(new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12.0, TextBr, VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(x, y));
	}

	private Hit HitTest(double x)
	{
		if (Split)
		{
			return Hit.Right;
		}
		double num = X(Before);
		double num2 = X(Before + Size);
		if (Math.Abs(x - num2) <= 8.0)
		{
			if (!SizeLocked)
			{
				return Hit.Right;
			}
			return Hit.None;
		}
		if (Math.Abs(x - num) <= 8.0)
		{
			if (!LeftLocked && !SizeLocked)
			{
				return Hit.Left;
			}
			return Hit.None;
		}
		if (x > num && x < num2)
		{
			if (!LeftLocked)
			{
				return Hit.Body;
			}
			return Hit.None;
		}
		return Hit.None;
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		double x = e.GetPosition(this).X;
		if (_drag == Hit.None)
		{
			Hit hit = ((!Busy) ? HitTest(x) : Hit.None);
			Cursor = hit switch
			{
				Hit.None => Cursors.Arrow, 
				Hit.Body => Cursors.SizeAll, 
				_ => Cursors.SizeWE, 
			};
			if (hit != _hover)
			{
				_hover = hit;
				InvalidateVisual();
			}
			return;
		}
		if (e.LeftButton != MouseButtonState.Pressed)
		{
			_drag = Hit.None;
			return;
		}
		long num = B(x - _grabX);
		if (Split)
		{
			SetValue(A(B(x)), raise: true);
			return;
		}
		switch (_drag)
		{
		case Hit.Left:
		{
			long num2 = _startBefore + _startSize;
			long val = A(_startBefore + num);
			val = Math.Min(val, num2 - Min);
			Set(val, num2 - Math.Max(0L, val), raise: true);
			break;
		}
		case Hit.Right:
			Set(_startBefore, A(_startSize + num), raise: true);
			break;
		case Hit.Body:
			Set(A(_startBefore + num), _startSize, raise: true);
			break;
		}
	}

	protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
	{
		if (Busy)
		{
			return;
		}
		_grabX = e.GetPosition(this).X;
		_startBefore = Before;
		_startSize = Size;
		_drag = HitTest(_grabX);
		if (_drag != Hit.None)
		{
			CaptureMouse();
			Focus();
			if (Split)
			{
				SetValue(A(B(_grabX)), raise: true);
			}
		}
		e.Handled = true;
	}

	protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
	{
		_drag = Hit.None;
		ReleaseMouseCapture();
		InvalidateVisual();
	}

	protected override void OnMouseLeave(MouseEventArgs e)
	{
		if (_hover != Hit.None)
		{
			_hover = Hit.None;
			InvalidateVisual();
		}
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
		long num = (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10737418240L : 1073741824);
		bool flag = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
		if (e.Key == Key.Left)
		{
			if (flag)
			{
				Set(Before - num, Size, raise: true);
			}
			else
			{
				SetValue(Size - num, raise: true);
			}
			e.Handled = true;
		}
		else if (e.Key == Key.Right)
		{
			if (flag)
			{
				Set(Before + num, Size, raise: true);
			}
			else
			{
				SetValue(Size + num, raise: true);
			}
			e.Handled = true;
		}
	}
}
