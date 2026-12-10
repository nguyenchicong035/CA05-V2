using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SysInfoWpf.Services;

internal sealed class TrayMetricBadge : FrameworkElement
{
	private static readonly Typeface Face = new Typeface(new FontFamily("Segoe UI, Tahoma, Arial"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

	private static readonly Typeface Bold = new Typeface(new FontFamily("Segoe UI, Tahoma, Arial"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

	private string _label;

	private bool _valueOnTop;

	private readonly string _widest;

	private string _value = "--";

	private int _level = -1;

	private Color? _bottomInk;

	private bool _light;

	private double _size = 12.0;

	private double LineH => Math.Ceiling(_size * 1.3);

	public TrayMetricBadge(string label, string widest)
	{
		_label = label ?? "";
		_widest = widest ?? "100%";
		SnapsToDevicePixels = true;
		UseLayoutRounding = true;
		TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
		TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
	}

	public void SetData(string value, int level, bool light, double fontSize)
	{
		string text = (string.IsNullOrEmpty(value) ? "--" : value);
		if (!(text == _value) || level != _level || light != _light || !(Math.Abs(fontSize - _size) < 0.01))
		{
			_value = text;
			_level = level;
			_light = light;
			_size = fontSize;
			InvalidateMeasure();
			InvalidateVisual();
		}
	}

	public void SetLines(string top, string bottom, int level, bool light, double fontSize, Color? bottomInk = null)
	{
		string text = (string.IsNullOrEmpty(top) ? "--" : top);
		string text2 = bottom ?? "";
		if (_valueOnTop && text == _value && text2 == _label && level == _level && light == _light)
		{
			Color? color = bottomInk;
			Color? bottomInk2 = _bottomInk;
			if (color.HasValue == bottomInk2.HasValue && (!color.HasValue || color.GetValueOrDefault() == bottomInk2.GetValueOrDefault()) && Math.Abs(fontSize - _size) < 0.01)
			{
				return;
			}
		}
		_valueOnTop = true;
		_value = text;
		_label = text2;
		_level = level;
		_light = light;
		_size = fontSize;
		_bottomInk = bottomInk;
		InvalidateMeasure();
		InvalidateVisual();
	}

	public void DpiChanged()
	{
		InvalidateMeasure();
		InvalidateVisual();
	}

	private FormattedText Text(string s, Typeface face, Brush b)
	{
		double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
		return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, _size, b, null, TextFormattingMode.Display, pixelsPerDip);
	}

	protected override Size MeasureOverride(Size available)
	{
		return new Size(Math.Ceiling(Math.Max(Text(_label, _bottomInk.HasValue ? Bold : Face, Brushes.Black).Width, Math.Max(Text(_widest, Bold, Brushes.Black).Width, Text(_value, Bold, Brushes.Black).Width))) + 2.0, LineH * 2.0 + 2.0);
	}

	protected override void OnRender(DrawingContext dc)
	{
		dc.DrawRectangle(Brushes.Transparent, null, new Rect(0.0, 0.0, ActualWidth, ActualHeight));
		Brush brush = (_light ? new SolidColorBrush(Color.FromRgb(27, 27, 27)) : Brushes.White);
		Brush brush2;
		if (_level == 2)
		{
			brush2 = new SolidColorBrush(Color.FromRgb(239, 68, 68));
		}
		else
		{
			brush2 = ((_level == 1) ? new SolidColorBrush(_light ? Color.FromRgb(194, 65, 12) : Color.FromRgb(251, 191, 36)) : brush);
		}
		if (brush.CanFreeze)
		{
			brush.Freeze();
		}
		if (brush2.CanFreeze)
		{
			brush2.Freeze();
		}
		Brush brush3 = brush;
		Color? bottomInk = _bottomInk;
		if (bottomInk.HasValue)
		{
			Color valueOrDefault = bottomInk.GetValueOrDefault();
			brush3 = new SolidColorBrush(valueOrDefault);
			brush3.Freeze();
		}
		FormattedText formattedText = Text(_label, _bottomInk.HasValue ? Bold : Face, brush3);
		FormattedText formattedText2 = Text(_value, Bold, brush2);
		double num = ActualWidth / 2.0;
		dc.DrawText(formattedText, new Point(Math.Round(num - formattedText.Width / 2.0), _valueOnTop ? (1.0 + LineH) : 1.0));
		dc.DrawText(formattedText2, new Point(Math.Round(num - formattedText2.Width / 2.0), _valueOnTop ? 1.0 : (1.0 + LineH)));
	}
}
