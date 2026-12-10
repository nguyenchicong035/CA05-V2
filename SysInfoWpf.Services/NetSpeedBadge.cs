using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SysInfoWpf.Services;

internal sealed class NetSpeedBadge : FrameworkElement
{
	private static readonly Typeface Face = new Typeface(new FontFamily("Segoe UI, Tahoma, Arial"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

	private const double SideMargin = 1.0;

	private string _up = "↑: 0 B/s";

	private string _down = "↓: 0 B/s";

	private bool _light;

	private double _size = 12.0;

	private double LineH => Math.Ceiling(_size * 1.3);

	public NetSpeedBadge()
	{
		SnapsToDevicePixels = true;
		UseLayoutRounding = true;
		TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
		TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
	}

	public void SetData(string up, string down, bool light, double fontSize)
	{
		if (!(up == _up) || !(down == _down) || light != _light || !(Math.Abs(fontSize - _size) < 0.01))
		{
			_up = up;
			_down = down;
			_light = light;
			_size = fontSize;
			InvalidateMeasure();
			InvalidateVisual();
		}
	}

	public void DpiChanged()
	{
		InvalidateMeasure();
		InvalidateVisual();
	}

	private FormattedText Text(string s, Brush b)
	{
		double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
		return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, _size, b, null, TextFormattingMode.Display, pixelsPerDip);
	}

	protected override Size MeasureOverride(Size available)
	{
		double num = Math.Ceiling(Math.Max(Math.Max(Text(_up, Brushes.Black).Width, Text(_down, Brushes.Black).Width), Text("↓888.8 MB/s", Brushes.Black).Width)) + 2.0;
		if (!double.IsInfinity(available.Width))
		{
			num = Math.Min(num, available.Width);
		}
		return new Size(Math.Max(0.0, num), LineH * 2.0 + 2.0);
	}

	protected override void OnRender(DrawingContext dc)
	{
		dc.DrawRectangle(Brushes.Transparent, null, new Rect(0.0, 0.0, ActualWidth, ActualHeight));
		Brush brush = (_light ? new SolidColorBrush(Color.FromRgb(27, 27, 27)) : Brushes.White);
		if (brush.CanFreeze)
		{
			brush.Freeze();
		}
		double num = ActualWidth - 1.0;
		double maxTextWidth = Math.Max(0.0, ActualWidth - 2.0);
		FormattedText formattedText = Text(_up, brush);
		FormattedText formattedText2 = Text(_down, brush);
		formattedText.MaxTextWidth = maxTextWidth;
		formattedText.Trimming = TextTrimming.CharacterEllipsis;
		formattedText2.MaxTextWidth = maxTextWidth;
		formattedText2.Trimming = TextTrimming.CharacterEllipsis;
		dc.DrawText(formattedText, new Point(num - formattedText.Width, 1.0));
		dc.DrawText(formattedText2, new Point(num - formattedText2.Width, 1.0 + LineH));
	}
}
