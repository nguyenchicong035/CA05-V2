using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace SysInfoWpf.Controls;

public sealed class TreeIndentConverter : IValueConverter
{
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
	{
		int num = 0;
		for (DependencyObject dependencyObject = ((value is TreeViewItem container) ? ItemsControl.ItemsControlFromItemContainer(container) : null); dependencyObject is TreeViewItem container2; dependencyObject = ItemsControl.ItemsControlFromItemContainer(container2))
		{
			num++;
		}
		return new Thickness(12 + num * 16, 0.0, 8.0, 0.0);
	}

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
	{
		throw new NotSupportedException();
	}
}
