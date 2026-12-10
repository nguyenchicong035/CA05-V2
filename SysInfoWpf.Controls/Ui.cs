using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Controls;

public static class Ui
{
	public static readonly DependencyProperty IconProperty = DependencyProperty.RegisterAttached("Icon", typeof(string), typeof(Ui), new PropertyMetadata(null));

	public static readonly DependencyProperty MonoIconProperty = DependencyProperty.RegisterAttached("MonoIcon", typeof(bool), typeof(Ui), new PropertyMetadata(false));

	public static string EstimateTagText
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return "~ ước tính";
			}
			return "~ estimate";
		}
	}

	public static string GetIcon(DependencyObject o)
	{
		return (string)o.GetValue(IconProperty);
	}

	public static void SetIcon(DependencyObject o, string value)
	{
		o.SetValue(IconProperty, value);
	}

	public static bool GetMonoIcon(DependencyObject o)
	{
		return (bool)o.GetValue(MonoIconProperty);
	}

	public static void SetMonoIcon(DependencyObject o, bool value)
	{
		o.SetValue(MonoIconProperty, value);
	}

	public static TextBlock MarkEstimate(TextBlock value, string raw, double tagFontSize = 11.0)
	{
		return MarkEstimate(value, MeasuredText.IsEstimateMarker(raw), tagFontSize);
	}

	public static TextBlock MarkEstimate(TextBlock value, bool isEstimate, double tagFontSize = 11.0)
	{
		if (value == null || !isEstimate)
		{
			return null;
		}
		value.FontWeight = FontWeights.Bold;
		TextBlock textBlock = new TextBlock();
		textBlock.Text = EstimateTagText;
		textBlock.FontSize = tagFontSize;
		textBlock.FontWeight = FontWeights.Normal;
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		textBlock.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		return textBlock;
	}

	public static void FitToWorkArea(Window w)
	{
		Rect workAreaDips = DialogSizing.GetWorkAreaDips(w);
		WindowFit.Result result = WindowFit.Compute(workAreaDips.Left, workAreaDips.Top, workAreaDips.Width, workAreaDips.Height, w.Width, w.Height, double.NaN, double.NaN, center: true, w.MinWidth, w.MinHeight);
		w.MinWidth = result.MinWidth;
		w.MinHeight = result.MinHeight;
		if (!double.IsNaN(w.Width))
		{
			w.Width = result.Width;
		}
		if (!double.IsNaN(w.Height))
		{
			w.Height = result.Height;
		}
	}
}
