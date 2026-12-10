namespace SysInfoWpf.Services.AutoUpdate;

public enum AppDecision
{
	Skip,
	Install,
	Pending,
	SkipRunning,
	SkipScanOnly,
	SkipInteractive
}
