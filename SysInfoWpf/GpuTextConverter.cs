using System;
using System.Globalization;
using System.Windows.Data;

namespace SysInfoWpf;

public sealed class GpuTextConverter : IMultiValueConverter
{
	private static readonly GpuBadgeConverter BadgeConv = new GpuBadgeConverter();

	public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
	{
		string value = ((values != null && values.Length != 0) ? (values[0] as string) : null);
		string text = (parameter as string) ?? string.Empty;
		string text2 = text;
		string text3 = null;
		int num = text.IndexOf('|');
		if (num >= 0)
		{
			text2 = text.Substring(0, num);
			text3 = text.Substring(num + 1);
		}
		string text4 = ((text2.Length > 0) ? GpuHelpText.T(text2) : string.Empty);
		string text5 = (string)BadgeConv.Convert(value, typeof(string), (text4.Length > 0) ? ("value|" + text4) : "value", culture);
		if (!string.IsNullOrEmpty(text3))
		{
			string text6 = GpuHelpText.T(text3);
			if (text6.Length > 0)
			{
				text5 = string.Format(CultureInfo.CurrentCulture, text6, text5);
			}
		}
		return text5;
	}

	public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
	{
		throw new NotSupportedException();
	}
}
