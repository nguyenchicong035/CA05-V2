using System;
using System.Globalization;
using System.Windows.Data;

namespace SysInfoWpf;

public sealed class GpuBoolLabelConverter : IMultiValueConverter
{
	public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
	{
		string[] array = ((parameter as string) ?? string.Empty).Split('|');
		bool flag = values != null && values.Length != 0 && values[0] is bool && (bool)values[0];
		if (array.Length < 2)
		{
			return string.Empty;
		}
		return GpuHelpText.T(flag ? array[0] : array[1]);
	}

	public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
	{
		throw new NotSupportedException();
	}
}
