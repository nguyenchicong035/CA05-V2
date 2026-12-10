using System;

namespace SysInfoWpf.Services;

public sealed class ReminderSnooze
{
	public DateTime At { get; set; }

	public string Title { get; set; } = "";

	public string Body { get; set; } = "";

	public bool Today { get; set; }

	public string Icon { get; set; } = "\ud83d\udd14";

	public HealthKind? Health { get; set; }
}
