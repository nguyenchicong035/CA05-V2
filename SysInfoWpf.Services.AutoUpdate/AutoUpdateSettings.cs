using System;

namespace SysInfoWpf.Services.AutoUpdate;

public sealed class AutoUpdateSettings
{
	public bool Enabled { get; set; }

	public int DailyMinutes { get; set; } = 1200;

	public bool AllowOnBattery { get; set; }

	public RestorePointMode RestoreMode { get; set; } = RestorePointMode.AlwaysWhen3Plus;

	public DateTime? ConsentUtc { get; set; }
}
