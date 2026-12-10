using System;
using System.Globalization;
using System.Windows.Data;

namespace SysInfoWpf.Controls;

public sealed class SectionOpenConverter : IValueConverter
{
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
	{
		string text = (value as string) ?? "";
		return text.IndexOf("người rành", StringComparison.OrdinalIgnoreCase) < 0 && text.IndexOf("for experts", StringComparison.OrdinalIgnoreCase) < 0;
	}

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
	{
		return Binding.DoNothing;
	}
}
