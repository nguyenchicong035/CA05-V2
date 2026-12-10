using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class SearchHighlightConverter : IMultiValueConverter
{
	public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
	{
		string text = ((values != null && values.Length != 0) ? LanguageManager.Translate((values[0] as string) ?? "") : "");
		string text2 = ((values != null && values.Length > 1) ? ((values[1] as string) ?? "") : "");
		string[] array = ((parameter as string) ?? "Title|13").Split('|');
		string a = ((array.Length != 0) ? array[0] : "Title");
		double result = 13.0;
		if (array.Length > 1)
		{
			double.TryParse(array[1], NumberStyles.Any, CultureInfo.InvariantCulture, out result);
		}
		TextBlock textBlock = new TextBlock
		{
			TextWrapping = TextWrapping.NoWrap,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		bool flag = string.Equals(a, "Bold", StringComparison.OrdinalIgnoreCase);
		Tuple<int, int> tuple = ToolsSearchCore.FindHighlight(text, text2);
		if (tuple.Item1 < 0 || tuple.Item2 <= 0 || string.IsNullOrWhiteSpace(text2))
		{
			textBlock.Inlines.Add(new Run(text)
			{
				FontSize = result,
				FontWeight = (flag ? FontWeights.Bold : FontWeights.Normal)
			});
			return textBlock;
		}
		Brush brush = null;
		Brush brush2 = null;
		try
		{
			brush = Application.Current?.TryFindResource("AccentSoftBrush") as Brush;
			brush2 = Application.Current?.TryFindResource("AccentBrush") as Brush;
		}
		catch
		{
		}
		if (brush == null)
		{
			brush = new SolidColorBrush(Color.FromRgb(191, 219, 254));
		}
		if (brush2 == null)
		{
			brush2 = new SolidColorBrush(Color.FromRgb(2, 132, 199));
		}
		if (tuple.Item1 > 0)
		{
			textBlock.Inlines.Add(new Run(text.Substring(0, tuple.Item1))
			{
				FontSize = result,
				FontWeight = (flag ? FontWeights.Bold : FontWeights.Normal)
			});
		}
		textBlock.Inlines.Add(new Run(text.Substring(tuple.Item1, Math.Min(tuple.Item2, text.Length - tuple.Item1)))
		{
			FontSize = result,
			FontWeight = FontWeights.Bold,
			Background = brush,
			Foreground = brush2
		});
		int num = tuple.Item1 + tuple.Item2;
		if (num < text.Length)
		{
			textBlock.Inlines.Add(new Run(text.Substring(num))
			{
				FontSize = result,
				FontWeight = (flag ? FontWeights.Bold : FontWeights.Normal)
			});
		}
		return textBlock;
	}

	public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
	{
		throw new NotSupportedException();
	}
}
