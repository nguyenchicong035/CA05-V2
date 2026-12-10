using System;
using System.Globalization;
using System.Linq;

namespace SysInfoWpf.Services;

public static class TempScanPrefs
{
	public static string Encode(bool[] checks, int minSizeIndex, string terms)
	{
		string text = new string((checks ?? new bool[0]).Select((bool b) => (!b) ? '0' : '1').ToArray());
		string text2 = (terms ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
		if (text2.Length > 500)
		{
			text2 = text2.Substring(0, 500);
		}
		return "1|" + text + "|" + Math.Max(0, minSizeIndex).ToString(CultureInfo.InvariantCulture) + "|" + text2;
	}

	public static bool TryDecode(string raw, int checkCount, out bool[] checks, out int minSizeIndex, out string terms)
	{
		checks = null;
		minSizeIndex = 0;
		terms = "";
		string[] array = (raw ?? "").Split(new char[1] { '|' }, 4);
		if (array.Length != 4 || array[0] != "1" || array[1].Length != checkCount || array[1].Any((char c) => c != '0' && c != '1'))
		{
			return false;
		}
		if (!int.TryParse(array[2], NumberStyles.None, CultureInfo.InvariantCulture, out minSizeIndex))
		{
			return false;
		}
		checks = array[1].Select((char c) => c == '1').ToArray();
		terms = array[3];
		return true;
	}
}
