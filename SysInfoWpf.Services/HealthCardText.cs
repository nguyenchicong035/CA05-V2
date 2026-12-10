namespace SysInfoWpf.Services;

public readonly struct HealthCardText(string icon, string title, string body, string action, int countdown)
{
	public readonly string Icon = icon;

	public readonly string Title = title;

	public readonly string Body = body;

	public readonly string Action = action;

	public readonly int Countdown = countdown;
}
