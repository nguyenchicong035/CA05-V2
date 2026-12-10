using System;
using System.Globalization;
using System.Windows.Data;
using SysInfoWpf.Services;

namespace SysInfoWpf;

public sealed class GpuBadgeConverter : IValueConverter
{
	public const char FallbackMark = '\u200b';

	public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
	{
		string text = parameter as string;
		string text2 = "value";
		string text3 = null;
		if (!string.IsNullOrEmpty(text))
		{
			int num = text.IndexOf('|');
			if (num < 0)
			{
				text2 = text;
			}
			else
			{
				text2 = text.Substring(0, num);
				text3 = text.Substring(num + 1);
			}
			if (text2.Length == 0)
			{
				text2 = "value";
			}
		}
		string text4 = value as string;
		bool flag = false;
		if (string.IsNullOrEmpty(text4) || string.Equals(text4, "N/A", StringComparison.Ordinal))
		{
			if (!string.IsNullOrEmpty(text3))
			{
				text4 = text3;
				flag = true;
			}
			else
			{
				text4 = "N/A";
			}
		}
		else if (text4[0] == '\u200b')
		{
			text4 = text4.Substring(1);
			flag = true;
		}
		string text5 = text4;
		string text6 = string.Empty;
		if (!flag)
		{
			string[] array = new string[3] { "[HW]", "[DRV]", "[REF]" };
			foreach (string text7 in array)
			{
				string text8 = " " + text7;
				if (text4.EndsWith(text8, StringComparison.Ordinal))
				{
					text5 = text4.Substring(0, text4.Length - text8.Length).TrimEnd();
					text6 = text7;
					break;
				}
			}
		}
		switch (text2)
		{
		case "badge":
			return text6;
		case "kind":
			if (text6.Length <= 2)
			{
				return string.Empty;
			}
			return text6.Substring(1, text6.Length - 2);
		case "tip":
			if (text6.Length != 0)
			{
				return TipFor(text6);
			}
			return null;
		case "fallback":
			return flag;
		default:
			if (!LanguageManager.IsEnglish)
			{
				return text5;
			}
			return LanguageManager.Translate(text5, toEnglish: true);
		}
	}

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
	{
		throw new NotSupportedException();
	}

	private static string TipFor(string badge)
	{
		return badge switch
		{
			"[HW]" => GpuHelpText.T("src.hw"), 
			"[DRV]" => GpuHelpText.T("src.drv"), 
			"[REF]" => GpuHelpText.T("src.ref"), 
			_ => string.Empty, 
		};
	}
}
