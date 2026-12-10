using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SysInfoWpf.Services;

public sealed class QuickReminderResult
{
	public string Title = "";

	public DateTime? At;

	public int IntervalMinutes;

	public List<int> Times = new List<int>();

	public int Days = 127;

	public bool Repeating
	{
		get
		{
			if (IntervalMinutes <= 0)
			{
				return Times.Count > 0;
			}
			return true;
		}
	}

	public CustomReminder ToReminder()
	{
		CustomReminder customReminder = new CustomReminder
		{
			Title = Title,
			Icon = "⏰",
			Days = Days
		};
		if (IntervalMinutes > 0)
		{
			customReminder.UseTimes = false;
			customReminder.IntervalMinutes = IntervalMinutes;
		}
		else if (Times.Count > 0)
		{
			customReminder.UseTimes = true;
			customReminder.Times = string.Join(", ", Times.Select((int m) => $"{m / 60:00}:{m % 60:00}"));
		}
		else
		{
			customReminder.UseTimes = true;
			customReminder.OnceAt = At;
			customReminder.Times = (At.HasValue ? At.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : "");
		}
		return customReminder;
	}
}
