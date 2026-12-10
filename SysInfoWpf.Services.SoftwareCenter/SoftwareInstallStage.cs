namespace SysInfoWpf.Services.SoftwareCenter;

public enum SoftwareInstallStage
{
	Queued,
	Resolving,
	Downloading,
	Verifying,
	WaitingForUser,
	Installing,
	VerifyingInstall,
	Done,
	Failed,
	Cancelled
}
