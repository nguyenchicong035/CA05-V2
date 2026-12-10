using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace SysInfoWpf.Controls;

public sealed class TempBrushConverter : IValueConverter
{
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
	{
		double celsius;
		if (value is double num)
		{
			celsius = num;
		}
		else if (!TempScale.TryParse(value as string, out celsius))
		{
			return Application.Current?.TryFindResource("TextBrush") ?? Brushes.Black;
		}
		return TempScale.BrushOf(celsius);
	}

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
	{
		throw new NotSupportedException();
	}
}
