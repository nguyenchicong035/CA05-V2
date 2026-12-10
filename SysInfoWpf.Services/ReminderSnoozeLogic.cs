using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services;

public static class ReminderSnoozeLogic
{
	public static DateTime? At(DateTime now, int amount, SnoozeUnit unit)
	{
		if (amount <= 0)
		{
			return null;
		}
		switch (unit)
		{
		case SnoozeUnit.Minutes:
			if (amount > 86400)
			{
				return null;
			}
			return now.AddMinutes(amount);
		case SnoozeUnit.Hours:
			if (amount > 1440)
			{
				return null;
			}
			return now.AddHours(amount);
		default:
			if (amount > 60)
			{
				return null;
			}
			return now.AddDays(amount);
		}
	}

	public static List<ReminderSnooze> TakeDue(List<ReminderSnooze> all, DateTime now)
	{
		List<ReminderSnooze> result = (from x in all
			where x.At <= now
			orderby x.At
			select x).ToList();
		all.RemoveAll((ReminderSnooze x) => x.At <= now);
		return result;
	}
}
