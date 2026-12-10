using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using SysInfoWpf.Services;

namespace SysInfoWpf;

public sealed class GpuHelpDotConverter : IMultiValueConverter
{
	public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
	{
		string text = ((values != null && values.Length != 0) ? (values[0] as string) : null);
		string text2 = ((values != null && values.Length > 1) ? (values[1] as string) : null);
		bool flag = !string.IsNullOrEmpty(text2) && text2.IndexOf("Phỏng đoán", StringComparison.OrdinalIgnoreCase) >= 0;
		if (string.Equals(parameter as string, "tag", StringComparison.Ordinal))
		{
			if (!flag)
			{
				return null;
			}
			return "guess";
		}
		return (!flag && (string.IsNullOrEmpty(text) || !HelpCatalog.GpuDashboardDotKeys.Contains(text))) ? Visibility.Collapsed : Visibility.Visible;
	}

	public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
	{
		throw new NotSupportedException();
	}
}
