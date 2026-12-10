using System;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class NaFieldPolicy
{
	private static readonly string[] DeviceMeasured = new string[17]
	{
		"Độ mòn", "Tổng dữ liệu đã", "Chế độ truyền", "Tình trạng", "Sức khỏe", "Số lần bật", "Số lần khởi động", "Thời gian bật", "Power-on", "Số serial",
		"Độ sáng hiện tại", "Dung lượng hiện", "Dung lượng còn", "Chu kỳ sạc", "Mức hao mòn", "Kênh bộ nhớ", "Khe M.2"
	};

	private static readonly string[] PanelLookup = new string[4] { "Độ sáng tối đa", "Loại tấm nền", "Độ tương phản", "Dải màu" };

	public static bool Skip(string page, string field)
	{
		field = (field ?? "").Trim();
		if (field.StartsWith("Nhiệt độ", StringComparison.Ordinal))
		{
			return field.IndexOf("TjMax", StringComparison.Ordinal) < 0;
		}
		string[] deviceMeasured = DeviceMeasured;
		foreach (string value in deviceMeasured)
		{
			if (field.StartsWith(value, StringComparison.Ordinal))
			{
				return true;
			}
		}
		if (page == "disp")
		{
			return Array.IndexOf(PanelLookup, field) >= 0;
		}
		if (page == "sto")
		{
			return field.StartsWith("Kích thước (Form factor)", StringComparison.Ordinal);
		}
		return false;
	}

	public static bool RowMatches(string rowSubject, string rowField, string subject, string field)
	{
		if (!string.IsNullOrWhiteSpace(rowField) && !string.Equals(rowField.Trim(), (field ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		if (!string.IsNullOrWhiteSpace(rowSubject) && !string.Equals(Ws(rowSubject), Ws(subject), StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		return true;
		static string Ws(string s)
		{
			return Regex.Replace((s ?? "").Trim(), "\\s+", " ");
		}
	}
}
