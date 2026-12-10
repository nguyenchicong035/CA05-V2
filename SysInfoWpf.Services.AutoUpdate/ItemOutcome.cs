namespace SysInfoWpf.Services.AutoUpdate;

public enum ItemOutcome
{
	Updated,
	UpdatedNeedsReboot,
	Failed,
	Unverified,
	PendingApproval,
	SkippedRunning,
	SkippedScanOnly,
	SkippedInteractive,
	NotRun,
	SkippedBusy
}
