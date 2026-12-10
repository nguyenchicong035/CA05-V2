using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services;

public sealed class LunarReminder
{
	public string Id { get; set; } = Guid.NewGuid().ToString("N");

	public string Title { get; set; } = "";

	public ReminderKind Kind { get; set; } = ReminderKind.Other;

	public bool Lunar { get; set; } = true;

	public int Day { get; set; } = 1;

	public int Month { get; set; } = 1;

	public int Year { get; set; }

	public bool Leap { get; set; }

	public ReminderRepeat Repeat { get; set; }

	public List<int> DaysBefore { get; set; } = new List<int> { 0, 1 };

	public int Hour { get; set; } = 7;

	public int Minute { get; set; }

	public bool Enabled { get; set; } = true;

	public string Note { get; set; } = "";
}
