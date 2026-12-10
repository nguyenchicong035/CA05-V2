using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace SysInfoWpf;

public sealed class GpuRawFieldConverter : IMultiValueConverter
{
	public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
	{
		if (values == null || values.Length == 0)
		{
			return "N/A";
		}
		object obj = values[0];
		if (obj == null || obj == DependencyProperty.UnsetValue)
		{
			return "N/A";
		}
		string text = ((!(obj is DateTime dateTime)) ? System.Convert.ToString(obj, CultureInfo.CurrentCulture) : dateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
		if (string.IsNullOrWhiteSpace(text))
		{
			return "N/A";
		}
		DataSource source = DataSource.Unknown;
		if (values.Length > 1 && values[1] is DataSource)
		{
			source = (DataSource)values[1];
		}
		return GpuTabViewModel.WithBadge(text.Trim(), source);
	}

	public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
	{
		throw new NotSupportedException();
	}
}
