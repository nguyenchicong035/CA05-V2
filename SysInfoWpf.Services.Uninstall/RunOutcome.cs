namespace SysInfoWpf.Services.Uninstall;

internal enum RunOutcome
{
	Gone,
	TryNext,
	Orphan,
	Busy
}
