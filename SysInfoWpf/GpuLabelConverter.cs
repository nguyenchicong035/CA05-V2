using System;
using System.Globalization;
using System.Windows.Data;

namespace SysInfoWpf;

public sealed class GpuLabelConverter : IValueConverter
{
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
	{
		string text = parameter as string;
		if (!string.IsNullOrEmpty(text))
		{
			return GpuHelpText.T(text);
		}
		return string.Empty;
	}

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
	{
		throw new NotSupportedException();
	}
}
