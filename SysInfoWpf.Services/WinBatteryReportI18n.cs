using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class WinBatteryReportI18n
{
	private static readonly Dictionary<string, string> State = new Dictionary<string, string>
	{
		["Active"] = "Đang dùng",
		["Connected standby"] = "Chờ (giữ kết nối)",
		["Disconnected standby"] = "Chờ (ngắt kết nối)",
		["Suspended"] = "Ngủ",
		["Hibernate"] = "Ngủ đông",
		["Report generated"] = "Lúc tạo báo cáo"
	};

	private static readonly Dictionary<string, string> Source = new Dictionary<string, string>
	{
		["AC"] = "Cắm sạc",
		["Battery"] = "Pin"
	};

	public static string ToVietnamese(string html)
	{
		if (string.IsNullOrEmpty(html))
		{
			return html;
		}
		html = Cell(html, "state", State);
		html = Cell(html, "acdc", Source);
		html = Regex.Replace(html, "(<th class=\"centered\">)\\s*STATE\\s*(</th>)", "$1TRẠNG THÁI$2");
		html = Regex.Replace(html, "(<th class=\"centered\">)\\s*SOURCE\\s*(</th>)", "$1NGUỒN ĐIỆN$2");
		return html;
	}

	private static string Cell(string html, string cls, Dictionary<string, string> map)
	{
		return Regex.Replace(html, "(<td class=\"" + cls + "\">)\\s*([^<]*?)\\s*(</td>)", (Match m) => (!map.TryGetValue(m.Groups[2].Value, out var value)) ? m.Value : (m.Groups[1].Value + value + m.Groups[3].Value));
	}
}
