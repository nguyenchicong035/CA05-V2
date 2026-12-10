using System;
using System.Globalization;
using System.Windows.Data;

namespace SysInfoWpf.Controls;

public sealed class IconConverter : IValueConverter
{
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
	{
		string text = value as string;
		if (!string.IsNullOrEmpty(text))
		{
			return Icons.Get(text);
		}
		return null;
	}

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
	{
		throw new NotSupportedException();
	}
}
