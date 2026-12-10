using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class HealthLogic
{
	public sealed record UpcomingItem(DateTime? At, string Icon, string Title, int EveryMinutes);

	public const double AwaySeconds = 300.0;

	public const int WaterGraceMinutes = 90;

	private static readonly (string Vi, string En)[] StretchTips = new (string, string)[6]
	{
		("Đứng lên, vươn vai thật cao, giữ 10 giây.", "Stand up and stretch tall, hold for 10 seconds."),
		("Đi lại 2 phút: rót nước, ra cửa sổ hít thở.", "Walk for 2 minutes: get water, breathe by a window."),
		("Xoay cổ chậm 5 vòng mỗi bên, rồi xoay vai.", "Roll your neck slowly 5 times each way, then your shoulders."),
		("Đan tay ra sau lưng, ưỡn ngực, giữ 15 giây.", "Clasp hands behind your back, open the chest, hold 15 seconds."),
		("Kiễng gót 15 lần cho máu lưu thông ở chân.", "Do 15 calf raises to get blood moving in your legs."),
		("Vặn người sang trái, sang phải, mỗi bên 10 giây.", "Twist your torso left and right, 10 seconds each.")
	};

	private static readonly (string Vi, string En)[] EyeTips = new (string, string)[4]
	{
		("Chớp mắt chậm 10 lần để mắt đỡ khô.", "Blink slowly 10 times to refresh dry eyes."),
		("Nhắm mắt, xoa ấm lòng bàn tay rồi áp lên mắt.", "Close your eyes, rub your palms warm and cup them over your eyes."),
		("Đảo mắt theo hình số 8, chậm rãi 5 lần.", "Trace a slow figure 8 with your eyes, 5 times."),
		("Nhìn ngón tay gần rồi nhìn ra xa, đổi 10 lần.", "Focus on your finger up close, then far away, 10 times.")
	};

	private static readonly (string Vi, string En)[] PostureTips = new (string, string)[4]
	{
		("Lưng thẳng, vai thả lỏng, hai chân đặt phẳng sàn.", "Back straight, shoulders relaxed, feet flat on the floor."),
		("Mép trên màn hình ngang tầm mắt, cách mắt một sải tay.", "Top of the screen at eye level, an arm's length away."),
		("Khuỷu tay vuông góc, cổ tay thẳng khi gõ phím.", "Elbows at a right angle, wrists straight while typing."),
		("Kéo cằm về sau nhẹ, đừng chúi đầu vào màn hình.", "Tuck your chin slightly, don't lean toward the screen.")
	};

	public static List<DateTime> WaterSlots(HealthItem it, DateTime day)
	{
		List<DateTime> list = new List<DateTime>();
		int num = Math.Clamp(it.Times, 1, 24);
		int num2 = Math.Clamp(it.FromHour, 0, 23) * 60 + Math.Clamp(it.FromMinute, 0, 59);
		int num3 = Math.Clamp(it.ToHour, 0, 23) * 60 + Math.Clamp(it.ToMinute, 0, 59);
		if (num3 < num2)
		{
			int num4 = num3;
			num3 = num2;
			num2 = num4;
		}
		for (int i = 0; i < num; i++)
		{
			double a = ((num == 1) ? ((double)num2) : ((double)num2 + (double)(num3 - num2) * (double)i / (double)(num - 1)));
			list.Add(day.Date.AddMinutes(Math.Round(a)));
		}
		return list.Distinct().ToList();
	}

	public static bool InHours(HealthSettings s, DateTime now)
	{
		if (s.WeekdaysOnly && (now.DayOfWeek == DayOfWeek.Saturday || now.DayOfWeek == DayOfWeek.Sunday))
		{
			return false;
		}
		int hour = now.Hour;
		if (s.StartHour > s.EndHour)
		{
			if (hour < s.StartHour)
			{
				return hour < s.EndHour;
			}
			return true;
		}
		if (hour >= s.StartHour)
		{
			return hour < s.EndHour;
		}
		return false;
	}

	public static List<HealthKind> Due(HealthSettings s, Dictionary<HealthKind, DateTime> last, DateTime now, double idleSeconds, bool busy)
	{
		List<HealthKind> list = new List<HealthKind>();
		if (s == null || !s.AnyEnabled)
		{
			return list;
		}
		bool flag = idleSeconds >= 300.0;
		bool flag2 = InHours(s, now);
		foreach (HealthItem item in s.Items.Where((HealthItem i) => i.Enabled))
		{
			if (item.Kind == HealthKind.Water)
			{
				if (!s.WeekdaysOnly || (now.DayOfWeek != DayOfWeek.Saturday && now.DayOfWeek != DayOfWeek.Sunday))
				{
					DateTime? dateTime = (from x in WaterSlots(item, now)
						where x <= now
						select x).Select((Func<DateTime, DateTime?>)((DateTime x) => x)).LastOrDefault();
					if (!(!dateTime.HasValue | flag | busy) && (!last.TryGetValue(HealthKind.Water, out var value) || !(value >= dateTime.Value)) && (now - dateTime.Value).TotalMinutes <= 90.0)
					{
						list.Add(HealthKind.Water);
						last[HealthKind.Water] = now;
					}
				}
			}
			else if (item.Kind == HealthKind.Bedtime)
			{
				DateTime dateTime2 = now.Date.AddHours(item.Hour).AddMinutes(item.Minute);
				bool flag3 = last.TryGetValue(HealthKind.Bedtime, out var value2) && value2.Date == now.Date && value2 >= dateTime2;
				if (!flag && !busy && !flag3 && now >= dateTime2 && now < dateTime2.AddHours(2.0))
				{
					list.Add(HealthKind.Bedtime);
					last[HealthKind.Bedtime] = now;
				}
			}
			else
			{
				int num = Math.Clamp(item.IntervalMinutes, 5, 600);
				if (!last.TryGetValue(item.Kind, out var value3) || !flag2)
				{
					last[item.Kind] = now;
				}
				else if (flag)
				{
					last[item.Kind] = now;
				}
				else if (!busy && (now - value3).TotalMinutes >= (double)num)
				{
					list.Add(item.Kind);
					last[item.Kind] = now;
				}
			}
		}
		return list;
	}

	public static List<UpcomingItem> Upcoming(HealthSettings s, DateTime now, bool en, int max = 6)
	{
		List<UpcomingItem> list = new List<UpcomingItem>();
		List<UpcomingItem> list2 = new List<UpcomingItem>();
		if (s == null)
		{
			return list;
		}
		foreach (HealthItem it in s.Items.Where((HealthItem i) => i.Enabled))
		{
			string icon = Icon(it.Kind);
			string title = Name(it.Kind, en);
			if (it.Kind == HealthKind.Water)
			{
				DateTime? at = Next((DateTime d) => WaterSlots(it, d), (DateTime d) => !s.WeekdaysOnly || !Weekend(d));
				if (at.HasValue)
				{
					list.Add(new UpcomingItem(at, icon, title, 0));
				}
			}
			else if (it.Kind == HealthKind.Bedtime)
			{
				DateTime? at2 = Next((DateTime d) => new DateTime[1] { d.AddHours(it.Hour).AddMinutes(it.Minute) }, (DateTime d) => true);
				if (at2.HasValue)
				{
					list.Add(new UpcomingItem(at2, icon, title, 0));
				}
			}
			else
			{
				list2.Add(new UpcomingItem(null, icon, title, Math.Clamp(it.IntervalMinutes, 5, 600)));
			}
		}
		foreach (CustomReminder c in (s.Custom ?? new List<CustomReminder>()).Where((CustomReminder x) => x.Enabled))
		{
			string icon2 = (string.IsNullOrWhiteSpace(c.Icon) ? "⏰" : c.Icon.Trim());
			string title2;
			if (string.IsNullOrWhiteSpace(c.Title))
			{
				title2 = (en ? "Reminder" : "Nhắc nhở");
			}
			else
			{
				title2 = c.Title.Trim();
			}
			if (c.OnceAt.HasValue)
			{
				if (c.OnceAt.Value > now)
				{
					list.Add(new UpcomingItem(c.OnceAt, icon2, title2, 0));
				}
			}
			else if (c.UseTimes)
			{
				List<int> mins = ParseTimes(c.Times);
				DateTime? at3 = Next((DateTime d) => mins.Select((int m) => d.AddMinutes(m)), (DateTime d) => DayOn(c.Days, d.DayOfWeek));
				if (at3.HasValue)
				{
					list.Add(new UpcomingItem(at3, icon2, title2, 0));
				}
			}
			else
			{
				list2.Add(new UpcomingItem(null, icon2, title2, Math.Clamp(c.IntervalMinutes, 5, 1440)));
			}
		}
		return list.OrderBy((UpcomingItem x) => x.At).Take(max).Concat(list2.OrderBy((UpcomingItem x) => x.EveryMinutes))
			.ToList();
		DateTime? Next(Func<DateTime, IEnumerable<DateTime>> slotsOfDay, Func<DateTime, bool> dayOk)
		{
			for (int i = 0; i < 8; i++)
			{
				DateTime arg = now.Date.AddDays(i);
				if (dayOk(arg))
				{
					DateTime? result = ((IEnumerable<DateTime>)(from x in slotsOfDay(arg)
						where x > now
						orderby x
						select x)).Select((Func<DateTime, DateTime?>)((DateTime x) => x)).FirstOrDefault();
					if (result.HasValue)
					{
						return result;
					}
				}
			}
			return null;
		}
		static bool Weekend(DateTime d)
		{
			if (d.DayOfWeek != DayOfWeek.Saturday)
			{
				return d.DayOfWeek == DayOfWeek.Sunday;
			}
			return true;
		}
	}

	public static string Until(DateTime at, DateTime now, bool en)
	{
		TimeSpan timeSpan = at - now;
		if (at.Date != now.Date && timeSpan.TotalHours >= 12.0)
		{
			if (en)
			{
				return $"{at:HH:mm} on {at:dd/MM}";
			}
			return $"{at:HH:mm} ngày {at:dd/MM}";
		}
		int num = Math.Max(1, (int)Math.Ceiling(timeSpan.TotalMinutes));
		int num2 = num / 60;
		int num3 = num % 60;
		if (num2 == 0)
		{
			if (en)
			{
				return $"in {num3} min";
			}
			return $"còn {num3} phút";
		}
		if (num3 == 0)
		{
			if (en)
			{
				return $"in {num2} h";
			}
			return $"còn {num2} giờ";
		}
		if (en)
		{
			return $"in {num2} h {num3} min";
		}
		return $"còn {num2} giờ {num3} phút";
	}

	public static List<int> ParseTimes(string text)
	{
		List<int> list = new List<int>();
		if (string.IsNullOrWhiteSpace(text))
		{
			return list;
		}
		foreach (Match item in Regex.Matches(text, "(\\d{1,2})\\s*(?:[:hHgG.]\\s*(\\d{1,2})?)?"))
		{
			int num = int.Parse(item.Groups[1].Value);
			int num2 = (item.Groups[2].Success ? int.Parse(item.Groups[2].Value) : 0);
			if (num < 24 && num2 < 60)
			{
				list.Add(num * 60 + num2);
			}
		}
		return (from x in list.Distinct()
			orderby x
			select x).ToList();
	}

	public static bool DayOn(int days, DayOfWeek d)
	{
		return (days & (1 << (int)(d + 6) % 7)) != 0;
	}

	public static List<CustomReminder> DueCustom(HealthSettings s, Dictionary<string, DateTime> last, DateTime now, double idleSeconds, bool busy)
	{
		List<CustomReminder> list = new List<CustomReminder>();
		if (s?.Custom == null)
		{
			return list;
		}
		bool flag = idleSeconds >= 300.0;
		foreach (CustomReminder item in s.Custom.Where((CustomReminder x) => x.Enabled))
		{
			if (item.OnceAt.HasValue)
			{
				if (!((now < item.OnceAt.Value) | flag | busy))
				{
					if ((now - item.OnceAt.Value).TotalHours <= 24.0)
					{
						list.Add(item);
					}
					item.Enabled = false;
				}
			}
			else if (!DayOn(item.Days, now.DayOfWeek))
			{
				last[item.Id] = now;
			}
			else if (item.UseTimes)
			{
				DateTime? dateTime = (from m in ParseTimes(item.Times)
					select now.Date.AddMinutes(m) into x
					where x <= now
					select x).Select((Func<DateTime, DateTime?>)((DateTime x) => x)).LastOrDefault();
				if (!(!dateTime.HasValue | flag | busy) && (!last.TryGetValue(item.Id, out var value) || !(value >= dateTime.Value)) && (now - dateTime.Value).TotalMinutes <= 90.0)
				{
					list.Add(item);
					last[item.Id] = now;
				}
			}
			else
			{
				int num = Math.Clamp(item.IntervalMinutes, 5, 1440);
				if ((!last.TryGetValue(item.Id, out var value2) || !InHours(s, now)) | flag)
				{
					last[item.Id] = now;
				}
				else if (!busy && (now - value2).TotalMinutes >= (double)num)
				{
					list.Add(item);
					last[item.Id] = now;
				}
			}
		}
		return list;
	}

	public static HealthCardText CustomCard(CustomReminder c, bool en)
	{
		string obj = (string.IsNullOrWhiteSpace(c.Icon) ? "⏰" : c.Icon.Trim());
		string text;
		if (string.IsNullOrWhiteSpace(c.Title))
		{
			text = (en ? "Reminder" : "Nhắc nhở");
		}
		else
		{
			text = c.Title.Trim();
		}
		string icon = obj;
		string title = text;
		string body;
		if (string.IsNullOrWhiteSpace(c.Note))
		{
			body = (en ? "Time for what you planned." : "Đến giờ việc bạn đã hẹn.");
		}
		else
		{
			body = c.Note.Trim();
		}
		return new HealthCardText(icon, title, body, en ? "Done" : "Đã xong", 0);
	}

	private static (string Vi, string En) Pick((string Vi, string En)[] tips, DateTime now)
	{
		return tips[(now.DayOfYear * 24 + now.Hour) % tips.Length];
	}

	private static string T((string Vi, string En) t, bool en)
	{
		if (!en)
		{
			return t.Vi;
		}
		return t.En;
	}

	public static string Name(HealthKind k, bool en)
	{
		return k switch
		{
			HealthKind.Water => en ? "Drink water" : "Uống nước", 
			HealthKind.Stretch => en ? "Stand up and move" : "Đứng dậy vận động", 
			HealthKind.Eyes => en ? "Rest your eyes (20-20-20)" : "Cho mắt nghỉ (20-20-20)", 
			HealthKind.Posture => en ? "Check your posture" : "Ngồi thẳng lưng", 
			HealthKind.Breathe => en ? "Deep breathing" : "Hít thở sâu", 
			_ => en ? "Bedtime" : "Giờ đi ngủ", 
		};
	}

	public static string Icon(HealthKind k)
	{
		return k switch
		{
			HealthKind.Water => "\ud83d\udca7", 
			HealthKind.Stretch => "\ud83e\udd38", 
			HealthKind.Eyes => "\ud83d\udc40", 
			HealthKind.Posture => "\ud83d\udcba", 
			HealthKind.Breathe => "\ud83c\udf43", 
			_ => "\ud83c\udf19", 
		};
	}

	public static string Description(HealthKind k, bool en)
	{
		return k switch
		{
			HealthKind.Water => en ? "Pick a time range and how many glasses; reminders are spread evenly, with a pouring sound." : "Chọn từ mấy giờ đến mấy giờ, uống mấy lần: tự chia đều giờ uống, nhắc kèm tiếng rót nước.", 
			HealthKind.Stretch => en ? "Sitting too long hurts your back and circulation. Get up and move a little." : "Ngồi lâu hại lưng, chân, tuần hoàn máu. Đứng lên vận động nhẹ.", 
			HealthKind.Eyes => en ? "Every 20 minutes, look 6 m away for 20 seconds. Built-in 20-second timer." : "Cứ 20 phút nhìn xa 6 m trong 20 giây, giảm mỏi, khô mắt. Có đồng hồ đếm 20 giây.", 
			HealthKind.Posture => en ? "A quick check of back, shoulders, screen height." : "Nhắc chỉnh lưng, vai, độ cao màn hình cho đỡ đau cổ vai gáy.", 
			HealthKind.Breathe => en ? "One minute of slow breathing to calm down and refocus." : "1 phút thở chậm cho đỡ căng thẳng, tỉnh táo lại.", 
			_ => en ? "A nudge to wind down and sleep on time." : "Nhắc tắt máy, đi ngủ đúng giờ.", 
		};
	}

	public static HealthCardText Card(HealthKind k, DateTime now, int waterToday, int goal, bool en)
	{
		return k switch
		{
			HealthKind.Water => new HealthCardText(Icon(k), en ? "Time to drink water" : "Đến giờ uống nước", en ? $"Have a glass of water (~250 ml). Today: glass {waterToday + 1} of {goal}." : $"Uống một cốc nước (~250 ml) nhé. Hôm nay: cốc thứ {waterToday + 1} / {goal}.", en ? "Done \ud83d\udca7" : "Đã uống \ud83d\udca7", 0), 
			HealthKind.Stretch => new HealthCardText(Icon(k), en ? "Time to stand up and move" : "Đứng dậy vận động thôi", T(Pick(StretchTips, now), en), en ? "Done" : "Đã làm", 0), 
			HealthKind.Eyes => new HealthCardText(Icon(k), en ? "Give your eyes a break" : "Cho mắt nghỉ một chút", (en ? "Look at something about 6 m away for 20 seconds. " : "Nhìn vật cách xa khoảng 6 m trong 20 giây. ") + T(Pick(EyeTips, now), en), en ? "Start 20 s" : "Bắt đầu 20 giây", 20), 
			HealthKind.Posture => new HealthCardText(Icon(k), en ? "Check your posture" : "Ngồi thẳng lưng nào", T(Pick(PostureTips, now), en), en ? "Done" : "Đã chỉnh", 0), 
			HealthKind.Breathe => new HealthCardText(Icon(k), en ? "One minute of deep breathing" : "Hít thở sâu 1 phút", en ? "Breathe in 4 s, hold 4 s, breathe out 6 s. Repeat 4 times." : "Hít vào 4 giây, giữ 4 giây, thở ra 6 giây. Lặp lại 4 lần.", en ? "Start 1 min" : "Bắt đầu 1 phút", 56), 
			_ => new HealthCardText(Icon(k), en ? "Bedtime is coming" : "Sắp đến giờ đi ngủ", en ? "Wind down, dim the screen and get ready to rest for tomorrow." : "Tắt bớt màn hình, chuẩn bị nghỉ ngơi để mai tỉnh táo.", en ? "Got it" : "Đã biết", 0), 
		};
	}

	public static string CountdownText(HealthKind k, int left, int total, bool en)
	{
		if (k == HealthKind.Breathe)
		{
			int num = (total - left) % 14;
			string value;
			if (num >= 4)
			{
				if (num >= 8)
				{
					value = (en ? "Breathe out…" : "Thở ra…");
				}
				else
				{
					value = (en ? "Hold…" : "Giữ hơi…");
				}
			}
			else
			{
				value = (en ? "Breathe in…" : "Hít vào…");
			}
			if (en)
			{
				return $"{value}   {left} s left";
			}
			return $"{value}   còn {left} giây";
		}
		if (en)
		{
			return $"Look far away…   {left} s left";
		}
		return $"Nhìn ra xa…   còn {left} giây";
	}
}
