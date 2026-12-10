using System.Collections.Generic;

namespace SysInfoWpf.Services;

public static class NetValueFormat
{
	public static string JoinList(IEnumerable<string> values)
	{
		if (values == null)
		{
			return "";
		}
		List<string> list = new List<string>();
		foreach (string value in values)
		{
			string text = (value ?? "").Trim();
			if (text.Length > 0)
			{
				list.Add(text);
			}
		}
		return string.Join(", ", list);
	}

	public static string FormatSubnets(IEnumerable<string> values)
	{
		if (values == null)
		{
			return "";
		}
		List<string> list = new List<string>();
		foreach (string value in values)
		{
			string text = (value ?? "").Trim();
			if (text.Length == 0)
			{
				continue;
			}
			bool flag = true;
			string text2 = text;
			foreach (char c in text2)
			{
				if (c < '0' || c > '9')
				{
					flag = false;
					break;
				}
			}
			list.Add(flag ? ("/" + text) : text);
		}
		return string.Join(", ", list);
	}
}
