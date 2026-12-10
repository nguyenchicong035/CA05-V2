using System;

namespace SysInfoWpf.Services;

public sealed class CustomReminder
{
	public string Id { get; set; } = Guid.NewGuid().ToString("N");

	public string Title { get; set; } = "";

	public string Note { get; set; } = "";

	public string Icon { get; set; } = "⏰";

	public bool Enabled { get; set; } = true;

	public string Sound { get; set; }

	public bool UseTimes { get; set; } = true;

	public int IntervalMinutes { get; set; } = 60;

	public string Times { get; set; } = "09:00";

	public int Days { get; set; } = 127;

	public DateTime? OnceAt { get; set; }
}
