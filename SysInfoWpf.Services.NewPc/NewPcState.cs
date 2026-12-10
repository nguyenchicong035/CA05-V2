namespace SysInfoWpf.Services.NewPc;

public enum NewPcState
{
	Pending,
	Present,
	UpdateAvailable,
	Running,
	Success,
	NeedsReboot,
	NeedsAction,
	Waiting,
	Skipped,
	Failed,
	Unsupported
}
