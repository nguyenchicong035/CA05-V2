using System;

namespace SysInfoWpf.Services;

public readonly struct DueReminder(string key, string title, string body, DateTime eventDate, int daysLeft, string icon = "\ud83d\udd14")
{
	public readonly string Key = key;

	public readonly string Title = title;

	public readonly string Body = body;

	public readonly string Icon = icon;

	public readonly DateTime EventDate = eventDate;

	public readonly int DaysLeft = daysLeft;
}
