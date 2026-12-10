namespace SysInfoWpf.Services;

public sealed class HealthItem
{
	public HealthKind Kind { get; set; }

	public bool Enabled { get; set; }

	public int IntervalMinutes { get; set; } = 60;

	public int Hour { get; set; } = 23;

	public int Minute { get; set; }

	public int FromHour { get; set; } = 8;

	public int FromMinute { get; set; }

	public int ToHour { get; set; } = 18;

	public int ToMinute { get; set; }

	public int Times { get; set; } = 6;

	public string Sound { get; set; }
}
