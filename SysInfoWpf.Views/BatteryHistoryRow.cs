using SysInfo.Services;

namespace SysInfoWpf.Views;

public sealed class BatteryHistoryRow
{
	public BatterySession Session { get; set; }

	public string StartText { get; set; }

	public string DurationText { get; set; }

	public string DropText { get; set; }

	public string RateText { get; set; }

	public string DesignText { get; set; }

	public string FullText { get; set; }

	public string WearText { get; set; }

	public string HealthText { get; set; }

	public string ViewText { get; set; }

	public string DeleteText { get; set; }

	public bool CanDelete { get; set; }
}
