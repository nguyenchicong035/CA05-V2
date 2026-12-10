namespace SysInfoWpf.Services.Uninstall;

internal enum SafeModeAction
{
	WriteScript,
	RunOnceMain,
	RunOnceBackup,
	SuspendBitLocker,
	SetSafeBoot
}
