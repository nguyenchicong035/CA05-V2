namespace SysInfoWpf.Services.Prefs;

public enum SyncState
{
	Idle,
	Syncing,
	Ok,
	Off,
	SignedOut,
	NotLinked,
	Disabled,
	Waiting,
	RateLimited,
	Error,
	Paused
}
