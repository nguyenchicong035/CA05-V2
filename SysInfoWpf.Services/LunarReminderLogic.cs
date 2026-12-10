using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services;

public static class LunarReminderLogic
{
	private static string L(bool en, string vi, string e)
	{
		if (!en)
		{
			return vi;
		}
		return e;
	}

	public static DateTime? NextOccurrence(LunarReminder r, DateTime from)
	{
		from = from.Date;
		if (r.Repeat == ReminderRepeat.Once)
		{
			DateTime? result = (r.Lunar ? LunarToSolar(r.Day, r.Month, r.Year, r.Leap) : SafeSolar(r.Year, r.Month, r.Day));
			if (!result.HasValue || !(result.Value >= from))
			{
				return null;
			}
			return result;
		}
		if (r.Repeat == ReminderRepeat.Monthly)
		{
			if (!r.Lunar)
			{
				for (int i = 0; i < 3; i++)
				{
					DateTime dateTime = from.AddMonths(i);
					DateTime dateTime2 = new DateTime(dateTime.Year, dateTime.Month, Math.Min(r.Day, DateTime.DaysInMonth(dateTime.Year, dateTime.Month)));
					if (dateTime2 >= from)
					{
						return dateTime2;
					}
				}
				return null;
			}
			DateTime solar = from.AddDays(1 - VietLunarCalendar.ToLunar(from).Day);
			for (int j = 0; j < 3; j++)
			{
				int num = VietLunarCalendar.MonthLength(solar);
				DateTime dateTime3 = solar.AddDays(Math.Min(r.Day, num) - 1);
				if (dateTime3 >= from)
				{
					return dateTime3;
				}
				solar = solar.AddDays(num);
			}
			return null;
		}
		int num2 = (r.Lunar ? VietLunarCalendar.ToLunar(from).Year : from.Year);
		for (int k = num2 - 1; k <= num2 + 2; k++)
		{
			DateTime? result2 = (r.Lunar ? LunarToSolar(r.Day, r.Month, k, leap: false) : SafeSolar(k, r.Month, r.Day));
			if (result2.HasValue && result2.Value >= from)
			{
				return result2;
			}
		}
		return null;
	}

	private static DateTime? SafeSolar(int y, int m, int d)
	{
		if (y < 1 || m < 1 || m > 12 || d < 1)
		{
			return null;
		}
		return new DateTime(y, m, Math.Min(d, DateTime.DaysInMonth(y, m)));
	}

	public static DateTime? LunarToSolar(int day, int month, int year, bool leap)
	{
		if (day < 1 || day > 30 || month < 1 || month > 12 || year < 1800 || year > 2199)
		{
			return null;
		}
		DateTime? result = VietLunarCalendar.ToSolar(day, month, year, leap);
		if (!result.HasValue && day == 30)
		{
			result = VietLunarCalendar.ToSolar(29, month, year, leap);
		}
		return result;
	}

	public static string Ordinal(LunarReminder r, DateTime occurrence, bool en)
	{
		if (r.Year <= 0 || r.Repeat != ReminderRepeat.Yearly)
		{
			return "";
		}
		int num = (r.Lunar ? VietLunarCalendar.ToLunar(occurrence).Year : occurrence.Year) - r.Year;
		if (num <= 0)
		{
			return "";
		}
		return r.Kind switch
		{
			ReminderKind.DeathAnniversary => L(en, $"giỗ lần thứ {num}", $"{num}{Suffix(num)} anniversary"), 
			ReminderKind.Birthday => L(en, $"tròn {num} tuổi", $"turns {num}"), 
			_ => L(en, $"tròn {num} năm", $"{num} years"), 
		};
	}

	private static string Suffix(int n)
	{
		int num = n % 100;
		if ((uint)(num - 11) <= 2u)
		{
			return "th";
		}
		return (n % 10) switch
		{
			1 => "st", 
			2 => "nd", 
			3 => "rd", 
			_ => "th", 
		};
	}

	public static string KindName(ReminderKind k, bool en)
	{
		return k switch
		{
			ReminderKind.DeathAnniversary => L(en, "Ngày giỗ", "Death anniversary"), 
			ReminderKind.Birthday => L(en, "Sinh nhật", "Birthday"), 
			ReminderKind.Anniversary => L(en, "Ngày kỷ niệm", "Anniversary"), 
			_ => L(en, "Ngày nhắc", "Reminder"), 
		};
	}

	public static string DateText(LunarReminder r, bool en)
	{
		string value = ((r.Repeat == ReminderRepeat.Monthly) ? r.Day.ToString() : ($"{r.Day}/{r.Month}" + ((r.Repeat == ReminderRepeat.Once && r.Year > 0) ? $"/{r.Year}" : "")));
		string value2 = ((r.Lunar && r.Leap && r.Repeat == ReminderRepeat.Once) ? L(en, " (nhuận)", " (leap)") : "");
		string value3 = (r.Lunar ? L(en, "âm lịch", "lunar") : L(en, "dương lịch", "solar"));
		string value4 = r.Repeat switch
		{
			ReminderRepeat.Yearly => L(en, "hằng năm", "every year"), 
			ReminderRepeat.Monthly => L(en, "hằng tháng", "every month"), 
			_ => L(en, "một lần", "once"), 
		};
		if (r.Repeat != ReminderRepeat.Monthly)
		{
			return L(en, $"{value}{value2} {value3} {value4}", $"{value}{value2} ({value3}) {value4}");
		}
		return L(en, $"ngày {value} {value3} {value4}", $"day {value} ({value3}) {value4}");
	}

	private static string WhenText(int daysLeft, bool en)
	{
		return daysLeft switch
		{
			0 => L(en, "hôm nay", "today"), 
			1 => L(en, "ngày mai", "tomorrow"), 
			_ => L(en, $"còn {daysLeft} ngày", $"in {daysLeft} days"), 
		};
	}

	public static List<LunarReminder> On(LunarReminderData data, DateTime day)
	{
		List<LunarReminder> list = new List<LunarReminder>();
		if (data == null)
		{
			return list;
		}
		foreach (LunarReminder item in data.Items)
		{
			if (item.Enabled && NextOccurrence(item, day) == day.Date)
			{
				list.Add(item);
			}
		}
		return list;
	}

	public static (LunarReminder Item, DateTime Date)? Next(LunarReminderData data, DateTime from, int withinDays = 60)
	{
		(LunarReminder, DateTime)? result = null;
		if (data == null)
		{
			return null;
		}
		foreach (LunarReminder item in data.Items)
		{
			if (item.Enabled)
			{
				DateTime? dateTime = NextOccurrence(item, from);
				if (dateTime.HasValue && (dateTime.Value - from.Date).TotalDays <= (double)withinDays && (!result.HasValue || dateTime.Value < result.Value.Item2))
				{
					result = (item, dateTime.Value);
				}
			}
		}
		return result;
	}

	public static string KindIcon(ReminderKind k)
	{
		return k switch
		{
			ReminderKind.Anniversary => "\ud83d\udc9e", 
			ReminderKind.Birthday => "\ud83c\udf82", 
			ReminderKind.DeathAnniversary => "\ud83d\udd6f", 
			_ => "\ud83d\udccc", 
		};
	}

	public static List<DueReminder> Due(LunarReminderData data, DateTime now, ISet<string> fired, bool en)
	{
		List<DueReminder> due = new List<DueReminder>();
		if (data == null)
		{
			return due;
		}
		DateTime today = now.Date;
		foreach (LunarReminder item in data.Items)
		{
			if (!item.Enabled || item.DaysBefore == null || item.DaysBefore.Count == 0)
			{
				continue;
			}
			DateTime? dateTime = NextOccurrence(item, today);
			if (!dateTime.HasValue)
			{
				continue;
			}
			int days = (dateTime.Value - today).Days;
			int num = -1;
			foreach (int item2 in item.DaysBefore.Distinct())
			{
				if (item2 >= 0 && item2 <= 60 && item2 >= days && !(dateTime.Value.AddDays(-item2).AddHours(item.Hour).AddMinutes(item.Minute) > now) && (num < 0 || item2 < num))
				{
					num = item2;
				}
			}
			if (num >= 0)
			{
				string text = $"{item.Id}|{dateTime.Value:yyyyMMdd}|{num}";
				if (!fired.Contains(text))
				{
					string ord = Ordinal(item, dateTime.Value, en);
					string text2 = (string.IsNullOrWhiteSpace(item.Title) ? KindName(item.Kind, en) : item.Title.Trim());
					string title = ((days == 0) ? L(en, "Hôm nay: " + text2, "Today: " + text2) : L(en, "Sắp tới: " + text2, "Coming up: " + text2));
					string body = BodyText(item, dateTime.Value, days, ord, en);
					due.Add(new DueReminder(text, title, body, dateTime.Value, days, KindIcon(item.Kind)));
				}
			}
		}
		if (data.RemindNewFullMoon)
		{
			int num2 = Math.Clamp(data.NewFullMoonDaysBefore, 0, 7);
			for (int i = 0; i <= num2; i++)
			{
				DateTime dateTime2 = today.AddDays(i);
				LunarDate lunarDate = VietLunarCalendar.ToLunar(dateTime2);
				if (lunarDate.Day == 1)
				{
					Builtin("moon1", L(en, "Mùng 1 âm lịch", "1st day of the lunar month"), dateTime2, num2, L(en, "Chuẩn bị hương hoa, lễ cúng đầu tháng.", "Prepare incense, flowers and the monthly offering."));
				}
				else if (lunarDate.Day == 15)
				{
					Builtin("moon15", L(en, "Rằm âm lịch", "Full moon day"), dateTime2, num2, L(en, "Chuẩn bị hương hoa, lễ cúng Rằm.", "Prepare incense, flowers and the full-moon offering."));
				}
			}
		}
		if (data.RemindHolidays)
		{
			int num3 = Math.Clamp(data.HolidayDaysBefore, 0, 14);
			for (int j = 0; j <= num3; j++)
			{
				DateTime dateTime3 = today.AddDays(j);
				LunarDate l = VietLunarCalendar.ToLunar(dateTime3);
				foreach (VietHoliday item3 in VietLunarCalendar.Holidays(dateTime3, l))
				{
					if (item3.Major || item3.Lunar)
					{
						Builtin("hol:" + item3.Vi, item3.Label(en), dateTime3, num3, "");
					}
				}
			}
		}
		return due;
		void Builtin(string id, string title2, DateTime occ, int daysBefore, string extra)
		{
			int days2 = (occ - today).Days;
			if (days2 >= 0 && days2 <= daysBefore)
			{
				int num4 = ((days2 != 0) ? 1 : 0);
				if (!(((num4 == 0) ? occ : occ.AddDays(-daysBefore)).AddHours(data.DefaultHour) > now))
				{
					string text3 = $"{id}|{occ:yyyyMMdd}|{num4}";
					if (!fired.Contains(text3))
					{
						string value = WhenText(days2, en);
						string value2 = VietLunarCalendar.LongLunar(VietLunarCalendar.ToLunar(occ), en);
						string body2 = L(en, $"{occ:dd/MM/yyyy} ({value2}) · {value}", $"{occ:dd/MM/yyyy} ({value2}) · {value}") + ((extra.Length > 0) ? ("\n" + extra) : "");
						due.Add(new DueReminder(text3, title2, body2, occ, days2, id.StartsWith("hol", StringComparison.Ordinal) ? "\ud83c\udfee" : "\ud83c\udf15"));
					}
				}
			}
		}
	}

	private static string BodyText(LunarReminder r, DateTime occ, int left, string ord, bool en)
	{
		string value = VietLunarCalendar.LongLunar(VietLunarCalendar.ToLunar(occ), en);
		string value2 = WhenText(left, en);
		string text = L(en, $"{occ:dd/MM/yyyy} ({value}) · {value2}", $"{occ:dd/MM/yyyy} ({value}) · {value2}");
		if (ord.Length > 0)
		{
			text = text + " · " + ord;
		}
		if (!string.IsNullOrWhiteSpace(r.Note))
		{
			text = text + "\n" + r.Note.Trim();
		}
		return text;
	}
}
