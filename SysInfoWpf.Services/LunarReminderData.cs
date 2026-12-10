using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class LunarReminderData
{
	public List<LunarReminder> Items { get; set; } = new List<LunarReminder>();

	public bool RemindNewFullMoon { get; set; } = true;

	public int NewFullMoonDaysBefore { get; set; } = 1;

	public bool RemindHolidays { get; set; } = true;

	public int HolidayDaysBefore { get; set; } = 1;

	public int DefaultHour { get; set; } = 7;

	public bool ClockTakeover { get; set; } = true;

	public HealthSettings Health { get; set; } = new HealthSettings();
}
