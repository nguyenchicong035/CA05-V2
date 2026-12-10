namespace SysInfoWpf.Services.AutoUpdate;

public enum RestoreOutcome
{
	NotNeeded,
	SkippedByMode,
	SkippedAskMode,
	ProtectionOff,
	Created,
	ExistingRecent,
	Failed
}
