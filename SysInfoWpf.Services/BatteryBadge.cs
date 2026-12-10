using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SysInfoWpf.Services;

internal sealed class BatteryBadge : FrameworkElement
{
	private sealed class Metrics
	{
		public double Dpi;

		public double BodyH;

		public double BodyW;

		public double NubW;

		public double NubH;

		public double Gap;

		public double VPad;

		public double T;

		public double GapIn;

		public double R;

		public double TextW;

		public double TotalW;

		public double TotalH;

		public Brush Fg;
	}

	private static readonly Color Green = Color.FromRgb(16, 137, 62);

	private static readonly Color Amber = Color.FromRgb(byte.MaxValue, 169, 0);

	private static readonly Color Red = Color.FromRgb(232, 17, 35);

	private static readonly Color ShellDark = Color.FromRgb(27, 27, 27);

	private static readonly Typeface Face = new Typeface(new FontFamily("Segoe UI, Tahoma, Arial"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

	private const double TextGap = 4.0;

	private const double TextEm = 1.15;

	private int _pct = -1;

	private bool _charging;

	private bool _light;

	private double _h = 24.0;

	public BatteryBadge()
	{
		SnapsToDevicePixels = true;
		UseLayoutRounding = true;
		TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
		TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
	}

	public void SetData(int pct, bool charging, bool light, double heightDip)
	{
		if (pct != _pct || charging != _charging || light != _light || !(Math.Abs(heightDip - _h) < 0.01))
		{
			_pct = pct;
			_charging = charging;
			_light = light;
			_h = heightDip;
			InvalidateMeasure();
			InvalidateVisual();
		}
	}

	public void DpiChanged()
	{
		InvalidateMeasure();
		InvalidateVisual();
	}

	private static double Snap(double v, double dpi)
	{
		return Math.Round(v * dpi) / dpi;
	}

	private static double SnapMin(double v, double dpi)
	{
		return Math.Max(1.0 / dpi, Snap(v, dpi));
	}

	private Metrics Layout()
	{
		Metrics metrics = new Metrics
		{
			Dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip
		};
		double dpi = metrics.Dpi;
		double num = (metrics.BodyH = Math.Max(10.0, Snap(_h, dpi)));
		metrics.BodyW = Snap(num * 2.0, dpi);
		metrics.NubW = SnapMin(num * 0.15, dpi);
		metrics.NubH = Snap(num * 0.42, dpi);
		metrics.Gap = Snap(Math.Max(4.0, num * 0.3), dpi);
		metrics.VPad = Snap(Math.Max(3.0, num * 0.24), dpi);
		metrics.T = SnapMin(num * 0.1, dpi);
		metrics.GapIn = SnapMin(num * 0.06, dpi);
		metrics.R = Math.Min(num / 2.0, Math.Max(2.0, Snap(num * 0.22, dpi)));
		Color c = (_light ? ShellDark : Colors.White);
		metrics.Fg = Frozen(c);
		metrics.TextW = MakeText(Label(), metrics).Width;
		metrics.TotalW = metrics.BodyW + metrics.NubW + metrics.Gap + Math.Ceiling(metrics.TextW);
		metrics.TotalH = metrics.BodyH + 2.0 * metrics.VPad;
		return metrics;
	}

	private string Label()
	{
		if (_pct >= 0)
		{
			return Math.Max(0, Math.Min(100, _pct)).ToString(CultureInfo.InvariantCulture) + "%";
		}
		return "--%";
	}

	private static Brush Frozen(Color c)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(c);
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	private FormattedText MakeText(string s, Metrics m)
	{
		return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, m.BodyH * 1.15, m.Fg, null, TextFormattingMode.Display, m.Dpi);
	}

	protected override Size MeasureOverride(Size availableSize)
	{
		Metrics metrics = Layout();
		return new Size(metrics.TotalW, metrics.TotalH);
	}

	protected override void OnRender(DrawingContext dc)
	{
		Metrics metrics = Layout();
		double dpi = metrics.Dpi;
		int num = Math.Max(0, Math.Min(100, _pct));
		dc.DrawRectangle(Brushes.Transparent, null, new Rect(0.0, 0.0, ActualWidth, ActualHeight));
		double num2 = 0.0;
		double num3 = Snap((ActualHeight - metrics.BodyH) / 2.0, dpi);
		Color c;
		if (_charging)
		{
			c = Green;
		}
		else if (num <= 5)
		{
			c = Red;
		}
		else if (num <= 20)
		{
			c = Amber;
		}
		else
		{
			c = (_light ? ShellDark : Colors.White);
		}
		Brush brush = Frozen(c);
		RectangleGeometry geometry = new RectangleGeometry(new Rect(num2, num3, metrics.BodyW, metrics.BodyH), metrics.R, metrics.R);
		double num4 = Math.Max(0.5, metrics.R - metrics.T);
		Geometry geometry2 = new RectangleGeometry(new Rect(num2 + metrics.T, num3 + metrics.T, metrics.BodyW - 2.0 * metrics.T, metrics.BodyH - 2.0 * metrics.T), num4, num4);
		Geometry geometry3 = Geometry.Combine(geometry, geometry2, GeometryCombineMode.Exclude, null);
		double num5 = metrics.T + metrics.GapIn;
		double num6 = metrics.BodyW - 2.0 * num5;
		double num7 = metrics.BodyH - 2.0 * num5;
		double num8 = ((_pct < 0) ? 0.0 : Snap(num6 * (double)num / 100.0, dpi));
		if (_pct > 0 && num8 < 1.0 / dpi)
		{
			num8 = 1.0 / dpi;
		}
		Geometry geometry4 = null;
		if (num8 > 0.0 && num7 > 0.0)
		{
			double num9 = Math.Max(1.0, Math.Min(metrics.R - num5 + 1.0, Math.Min(num8, num7) / 2.0));
			geometry4 = new RectangleGeometry(new Rect(num2 + num5, num3 + num5, num8, num7), num9, num9);
		}
		Geometry geometry5 = null;
		if (_charging)
		{
			double num10 = Snap(metrics.BodyH * 0.95, dpi);
			double num11 = num10 * 0.56;
			double num12 = num2 + metrics.BodyW / 2.0;
			double num13 = num3 + metrics.BodyH * 0.27;
			Point[] array = new Point[6]
			{
				new Point(0.66, 0.0),
				new Point(0.1, 0.56),
				new Point(0.44, 0.56),
				new Point(0.32, 1.0),
				new Point(0.9, 0.4),
				new Point(0.55, 0.4)
			};
			Point[] array2 = new Point[array.Length];
			for (int i = 0; i < array.Length; i++)
			{
				array2[i] = new Point(num12 - num11 / 2.0 + array[i].X * num11, num13 - num10 / 2.0 + array[i].Y * num10);
			}
			PathFigure pathFigure = new PathFigure
			{
				StartPoint = array2[0],
				IsClosed = true,
				IsFilled = true
			};
			Point[] array3 = new Point[array2.Length - 1];
			Array.Copy(array2, 1, array3, 0, array3.Length);
			pathFigure.Segments.Add(new PolyLineSegment(array3, isStroked: true));
			PathGeometry pathGeometry = new PathGeometry
			{
				Figures = { pathFigure }
			};
			geometry5 = pathGeometry;
			Pen pen = new Pen(thickness: SnapMin(metrics.BodyH * 0.075, dpi) * 2.0, brush: Brushes.Black)
			{
				LineJoin = PenLineJoin.Round
			};
			Geometry widenedPathGeometry = pathGeometry.GetWidenedPathGeometry(pen);
			Geometry geometry6 = Geometry.Combine(pathGeometry, widenedPathGeometry, GeometryCombineMode.Union, null);
			geometry3 = Geometry.Combine(geometry3, geometry6, GeometryCombineMode.Exclude, null);
			if (geometry4 != null)
			{
				geometry4 = Geometry.Combine(geometry4, geometry6, GeometryCombineMode.Exclude, null);
			}
		}
		dc.DrawGeometry(metrics.Fg, null, geometry3);
		if (geometry4 != null)
		{
			dc.DrawGeometry(brush, null, geometry4);
		}
		double y = Snap(num3 + (metrics.BodyH - metrics.NubH) / 2.0, dpi);
		double num14 = Math.Min(metrics.NubW, metrics.NubH / 2.0);
		dc.DrawGeometry(metrics.Fg, null, new RectangleGeometry(new Rect(num2 + metrics.BodyW - metrics.T, y, metrics.NubW + metrics.T, metrics.NubH), num14, num14));
		if (geometry5 != null)
		{
			dc.DrawGeometry(metrics.Fg, null, geometry5);
		}
		FormattedText formattedText = MakeText(Label(), metrics);
		double x = Snap(num2 + metrics.BodyW + metrics.NubW + metrics.Gap, dpi);
		double num15 = formattedText.Baseline - 0.35 * metrics.BodyH * 1.15;
		double y2 = Snap(num3 + metrics.BodyH / 2.0 - num15, dpi);
		dc.DrawText(formattedText, new Point(x, y2));
	}
}
