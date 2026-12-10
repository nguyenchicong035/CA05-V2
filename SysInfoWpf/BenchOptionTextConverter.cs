using System;
using System.Globalization;
using System.Windows.Data;
using SysInfoWpf.Models;

namespace SysInfoWpf;

public sealed class BenchOptionTextConverter : IValueConverter
{
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
	{
		if (value is int mib)
		{
			return DiskViewModel.FormatFileSizeMB(mib);
		}
		if (value is string { Length: >0 } text)
		{
			return text.TrimEnd('\\') + "\\";
		}
		return value ?? "";
	}

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
	{
		throw new NotSupportedException();
	}
}
