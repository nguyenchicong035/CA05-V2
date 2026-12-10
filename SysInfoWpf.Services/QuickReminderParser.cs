using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class QuickReminderParser
{
	private const RegexOptions O = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

	public static QuickReminderResult Parse(string text, DateTime now)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return null;
		}
		string input = " " + Regex.Replace(text.Trim().ToLowerInvariant(), "[!?;,]+", " ") + " ";
		input = Regex.Replace(input, "\\s+", " ");
		QuickReminderResult quickReminderResult = new QuickReminderResult();
		input = Rx(input, "^\\s*(hãy\\s+|nhớ\\s+)?(nhắc|báo|nhớ)(\\s+(nhở|giùm|giúp|hộ|cho))?(\\s+(tôi|anh|em|mình|tao|tớ|bố|mẹ|con|chị|ông|bà))?\\s", " ");
		input = Rx(input, "^\\s*remind\\s+me(\\s+to)?\\s", " ");
		Match match = Regex.Match(input, "\\s(mỗi|cứ|every)\\s+(\\d{1,4})\\s*(phút|p|tiếng|giờ|h|minutes?|mins?|hours?)(\\s+một\\s+lần|\\s+1\\s+lần)?\\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		if (match.Success)
		{
			int num = int.Parse(match.Groups[2].Value);
			quickReminderResult.IntervalMinutes = Math.Clamp(IsHourUnit(match.Groups[3].Value) ? (num * 60) : num, 5, 1440);
			input = input.Remove(match.Index, match.Length).Insert(match.Index, " ");
		}
		DateTime? dateTime = null;
		match = Regex.Match(input, "\\s(sau|in)\\s+(\\d{1,4})\\s*(phút|p|tiếng|giờ|ngày|minutes?|mins?|hours?|days?)(\\s+nữa)?\\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		if (!match.Success)
		{
			match = Regex.Match(input, "\\s()(\\d{1,4})\\s*(phút|tiếng|giờ|ngày)\\s+nữa\\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		}
		if (match.Success)
		{
			int num2 = int.Parse(match.Groups[2].Value);
			string value = match.Groups[3].Value;
			DateTime value2;
			if (value.StartsWith("ngày") || value.StartsWith("day"))
			{
				value2 = now.AddDays(num2);
			}
			else
			{
				value2 = (IsHourUnit(value) ? now.AddHours(num2) : now.AddMinutes(num2));
			}
			dateTime = value2;
			input = input.Remove(match.Index, match.Length).Insert(match.Index, " ");
		}
		bool flag = false;
		match = Regex.Match(input, "\\s(mỗi|hằng|hàng)\\s+(ngày|sáng|tối|chiều|trưa)\\s|\\s(every\\s*day|daily)\\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		if (match.Success)
		{
			flag = true;
			string value3 = match.Groups[2].Value;
			input = input.Remove(match.Index, match.Length).Insert(match.Index, Is(value3, "^(sáng|tối|chiều|trưa)$") ? (" " + value3 + " ") : " ");
		}
		int num3 = 0;
		foreach (Match item in Regex.Matches(input, "\\s(?:(mỗi|hằng|hàng|every)\\s+)?(thứ\\s*(\\d|hai|ba|tư|năm|sáu|bảy)|chủ\\s*nhật|cn)(\\s+(hằng|hàng)\\s+tuần)?(?=\\s)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
		{
			if (item.Groups[1].Success || item.Groups[4].Success)
			{
				num3 |= 1 << WeekdayIndex(item.Groups[2].Value);
			}
		}
		if (num3 != 0)
		{
			input = Rx(input, "\\s(?:(mỗi|hằng|hàng|every)\\s+)?(thứ\\s*(\\d|hai|ba|tư|năm|sáu|bảy)|chủ\\s*nhật|cn)(\\s+(hằng|hàng)\\s+tuần)?(?=\\s)", " ");
		}
		DateTime? dateTime2 = null;
		if (Take(ref input, "\\s(ngày\\s+kia|ngày\\s+mốt|mốt|day\\s+after\\s+tomorrow)\\s"))
		{
			dateTime2 = now.Date.AddDays(2.0);
		}
		else if (Take(ref input, "\\s(ngày\\s+mai|mai|tomorrow)\\s"))
		{
			dateTime2 = now.Date.AddDays(1.0);
		}
		else if (Take(ref input, "\\s(hôm\\s+nay|today)\\s"))
		{
			dateTime2 = now.Date;
		}
		match = Regex.Match(input, "\\s(?:ngày\\s+)?(\\d{1,2})[/-](\\d{1,2})(?:[/-](\\d{2,4}))?\\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		if (match.Success)
		{
			int d = int.Parse(match.Groups[1].Value);
			int m = int.Parse(match.Groups[2].Value);
			int num4 = (match.Groups[3].Success ? int.Parse(match.Groups[3].Value) : now.Year);
			if (num4 < 100)
			{
				num4 += 2000;
			}
			if (TryDate(num4, m, d, out var dt))
			{
				if (!match.Groups[3].Success && dt < now.Date && TryDate(num4 + 1, m, d, out var dt2))
				{
					dt = dt2;
				}
				dateTime2 = dt;
				input = input.Remove(match.Index, match.Length).Insert(match.Index, " ");
			}
		}
		else
		{
			match = Regex.Match(input, "\\sngày\\s+(\\d{1,2})(?:\\s+tháng\\s+(\\d{1,2}))?\\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
			if (match.Success)
			{
				int d2 = int.Parse(match.Groups[1].Value);
				int m2 = (match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : now.Month);
				if (TryDate(now.Year, m2, d2, out var dt3))
				{
					if (dt3 < now.Date)
					{
						DateTime dateTime3 = now.AddMonths(1);
						if (match.Groups[2].Success ? TryDate(now.Year + 1, m2, d2, out var dt4) : TryDate(dateTime3.Year, dateTime3.Month, d2, out dt4))
						{
							dt3 = dt4;
						}
					}
					dateTime2 = dt3;
					input = input.Remove(match.Index, match.Length).Insert(match.Index, " ");
				}
			}
		}
		if (!dateTime2.HasValue && num3 == 0)
		{
			match = Regex.Match(input, "\\s(thứ\\s*(\\d|hai|ba|tư|năm|sáu|bảy)|chủ\\s*nhật|cn)(\\s+(này|tới|sau|tuần\\s+sau))?\\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
			if (match.Success)
			{
				int num5 = WeekdayIndex(match.Groups[1].Value);
				int num6 = (int)(now.DayOfWeek + 6) % 7;
				int num7 = (num5 - num6 + 7) % 7;
				if (num7 == 0)
				{
					num7 = 7;
				}
				if (match.Groups[4].Value.Contains("tuần sau") && num7 < 7)
				{
					num7 += 7;
				}
				dateTime2 = now.Date.AddDays(num7);
				input = input.Remove(match.Index, match.Length).Insert(match.Index, " ");
			}
		}
		string text2 = null;
		match = Regex.Match(input, "\\s(sáng|trưa|chiều|tối|đêm|khuya)(\\s+(nay|mai))?\\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		if (match.Success)
		{
			text2 = match.Groups[1].Value;
			if (match.Groups[3].Value == "mai" && !dateTime2.HasValue)
			{
				dateTime2 = now.Date.AddDays(1.0);
			}
			if (match.Groups[3].Value == "nay" && !dateTime2.HasValue)
			{
				dateTime2 = now.Date;
			}
			input = input.Remove(match.Index, match.Length).Insert(match.Index, " ");
		}
		int? num8 = null;
		match = Regex.Match(input, "\\s(?:lúc\\s+|vào\\s+lúc\\s+|vào\\s+|at\\s+)?(\\d{1,2})\\s*(?:(h|giờ|g|:)\\s*(\\d{1,2})?\\s*(?:phút|p)?|(rưỡi)|\\s*(am|pm))(\\s+rưỡi)?(?=\\s)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		if (match.Success && (match.Groups[2].Success || match.Groups[4].Success || match.Groups[5].Success))
		{
			int num9 = int.Parse(match.Groups[1].Value);
			int num10 = (match.Groups[3].Success ? int.Parse(match.Groups[3].Value) : ((match.Groups[4].Success || match.Groups[6].Success) ? 30 : 0));
			if (match.Groups[5].Value == "pm" && num9 < 12)
			{
				num9 += 12;
			}
			if (match.Groups[5].Value == "am" && num9 == 12)
			{
				num9 = 0;
			}
			if (num9 < 24 && num10 < 60)
			{
				num8 = num9 * 60 + num10;
				input = input.Remove(match.Index, match.Length).Insert(match.Index, " ");
			}
		}
		if (num8.HasValue && text2 != null)
		{
			int num11 = num8.Value / 60;
			if (Is(text2, "^(chiều|tối)$") && num11 < 12)
			{
				num8 += 720;
			}
			else if (Is(text2, "^trưa$") && num11 < 5)
			{
				num8 += 720;
			}
			else if (Is(text2, "^(đêm|khuya)$") && num11 >= 9 && num11 < 12)
			{
				num8 += 720;
			}
		}
		if (!num8.HasValue && text2 != null)
		{
			int value4;
			if (Is(text2, "^sáng$"))
			{
				value4 = 480;
			}
			else if (Is(text2, "^trưa$"))
			{
				value4 = 720;
			}
			else if (Is(text2, "^chiều$"))
			{
				value4 = 900;
			}
			else
			{
				value4 = (Is(text2, "^tối$") ? 1200 : 1320);
			}
			num8 = value4;
		}
		string text3 = Regex.Replace(input, "\\s+", " ").Trim();
		for (int i = 0; i < 3; i++)
		{
			text3 = Regex.Replace(text3, "^(lúc|vào|là|để|thì|rồi|phải|cần|to|at|on)\\s+", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
			text3 = Regex.Replace(text3, "\\s+(nhé|nha|nhá|nhe|với|giùm|giúp|hộ|đấy|đó|please)$", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		}
		text3 = text3.Trim(new char[4] { ' ', '.', ':', '-' });
		if (text3.Length > 0)
		{
			text3 = char.ToUpper(text3[0], CultureInfo.CurrentCulture) + text3.Substring(1);
		}
		quickReminderResult.Title = text3;
		if (quickReminderResult.IntervalMinutes > 0)
		{
			return quickReminderResult;
		}
		if (flag || num3 != 0)
		{
			quickReminderResult.Times.Add(num8 ?? 480);
			quickReminderResult.Days = ((num3 != 0) ? num3 : 127);
			return quickReminderResult;
		}
		if (dateTime.HasValue)
		{
			quickReminderResult.At = ((num8.HasValue && !dateTime2.HasValue) ? new DateTime?(dateTime.Value.Date.AddMinutes(num8.Value)) : dateTime);
			return quickReminderResult;
		}
		if (!dateTime2.HasValue && !num8.HasValue)
		{
			return quickReminderResult;
		}
		DateTime dateTime4 = (dateTime2 ?? now.Date).AddMinutes(num8 ?? 480);
		if (!dateTime2.HasValue && dateTime4 <= now)
		{
			dateTime4 = dateTime4.AddDays(1.0);
		}
		quickReminderResult.At = dateTime4;
		return quickReminderResult;
	}

	private static bool IsHourUnit(string u)
	{
		return Is(u, "^(tiếng|giờ|h|hours?)$");
	}

	private static bool Is(string w, string pattern)
	{
		if (w != null)
		{
			return Regex.IsMatch(w, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		}
		return false;
	}

	private static int WeekdayIndex(string w)
	{
		w = Regex.Replace(w, "\\s+", " ").Trim();
		if (w.StartsWith("chủ") || w == "cn")
		{
			return 6;
		}
		string text = w.Replace("thứ", "").Trim();
		if (int.TryParse(text, out var result))
		{
			return Math.Clamp(result - 2, 0, 6);
		}
		if (!Is(text, "^hai$"))
		{
			if (!Is(text, "^ba$"))
			{
				if (!Is(text, "^tư$"))
				{
					if (!Is(text, "^năm$"))
					{
						if (!Is(text, "^sáu$"))
						{
							if (!Is(text, "^bảy$"))
							{
								return 0;
							}
							return 5;
						}
						return 4;
					}
					return 3;
				}
				return 2;
			}
			return 1;
		}
		return 0;
	}

	private static bool TryDate(int y, int m, int d, out DateTime dt)
	{
		dt = default;
		if (m < 1 || m > 12 || y < 1900 || y > 2199 || d < 1 || d > DateTime.DaysInMonth(y, m))
		{
			return false;
		}
		dt = new DateTime(y, m, d);
		return true;
	}

	private static string Rx(string t, string pattern, string repl)
	{
		return Regex.Replace(t, pattern, repl, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
	}

	private static bool Take(ref string t, string pattern)
	{
		Match match = Regex.Match(t, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		if (!match.Success)
		{
			return false;
		}
		t = t.Remove(match.Index, match.Length).Insert(match.Index, " ");
		return true;
	}
}
