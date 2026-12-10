using System;
using System.Runtime.InteropServices;
using System.Text;

namespace SysInfoWpf.Services;

public static class TweakLocale
{
	private const uint LOCALE_NOUSEROVERRIDE = 2147483648u;

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern int GetLocaleInfoEx(string lpLocaleName, uint LCType, StringBuilder lpLCData, int cchData);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern int GetUserDefaultLocaleName(StringBuilder lpLocaleName, int cchLocaleName);

	public static uint LcType(string valueName)
	{
		return valueName switch
		{
			"sShortDate" => 31u, 
			"sLongDate" => 32u, 
			"sShortTime" => 121u, 
			"sTimeFormat" => 4099u, 
			"iTime" => 35u, 
			"sDecimal" => 14u, 
			"sThousand" => 15u, 
			"sList" => 12u, 
			_ => 0u, 
		};
	}

	public static string Name()
	{
		try
		{
			StringBuilder stringBuilder = new StringBuilder(85);
			return (GetUserDefaultLocaleName(stringBuilder, stringBuilder.Capacity) > 0) ? stringBuilder.ToString() : null;
		}
		catch (Exception ex) when ((ex is DllNotFoundException || ex is EntryPointNotFoundException) ? true : false)
		{
			return null;
		}
	}

	public static string Default(string valueName)
	{
		uint num = LcType(valueName);
		string text = Name();
		if (num == 0 || string.IsNullOrEmpty(text))
		{
			return null;
		}
		try
		{
			StringBuilder stringBuilder = new StringBuilder(128);
			return (GetLocaleInfoEx(text, num | 0x80000000u, stringBuilder, stringBuilder.Capacity) > 0) ? stringBuilder.ToString() : null;
		}
		catch (Exception ex) when ((ex is DllNotFoundException || ex is EntryPointNotFoundException) ? true : false)
		{
			return null;
		}
	}
}
