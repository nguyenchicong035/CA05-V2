using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class NetshWlanParser
{
	public static NetshWifi Parse(string txt)
	{
		NetshWifi netshWifi = new NetshWifi();
		if (string.IsNullOrEmpty(txt))
		{
			return null;
		}
		string[] array = txt.Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].TrimEnd('\r');
			int num = text.IndexOf(':');
			if (num >= 0)
			{
				string input = text.Substring(0, num).Trim();
				string text2 = text.Substring(num + 1).Trim();
				if (Regex.IsMatch(input, "(?i)^(Radio type|Loại sóng|Loại radio)$") || (netshWifi.Radio.Length == 0 && text2.StartsWith("802.11")))
				{
					netshWifi.Radio = text2;
				}
				else if (Regex.IsMatch(input, "(?i)^SSID$") && netshWifi.Ssid.Length == 0)
				{
					netshWifi.Ssid = text2;
				}
				else if (Regex.IsMatch(input, "(?i)^(Band|Băng tần)$"))
				{
					netshWifi.Band = text2;
				}
				else if (Regex.IsMatch(input, "(?i)^(Channel|Kênh)$"))
				{
					netshWifi.Chan = text2;
				}
				else if (Regex.IsMatch(input, "(?i)^(Signal|Tín hiệu|Cường độ tín hiệu)$") || (netshWifi.Sig.Length == 0 && Regex.IsMatch(text2, "^\\d+%$")))
				{
					netshWifi.Sig = text2;
				}
				else if (Regex.IsMatch(input, "(?i)^(Receive rate|Tốc độ nhận)"))
				{
					netshWifi.Rx = text2;
				}
				else if (Regex.IsMatch(input, "(?i)^(Transmit rate|Tốc độ truyền)"))
				{
					netshWifi.Tx = text2;
				}
				else if (Regex.IsMatch(input, "(?i)^(Authentication|Xác thực)$"))
				{
					netshWifi.Auth = text2;
				}
			}
		}
		if (netshWifi.Ssid.Length != 0 || netshWifi.Radio.Length != 0)
		{
			return netshWifi;
		}
		return null;
	}
}
