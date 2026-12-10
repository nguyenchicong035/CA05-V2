namespace SysInfoWpf.Services.Phien5;

internal enum RepairGate
{
	Ok,
	NothingToDo,
	NotAdmin,
	ServiceMissing,
	WuLockedByQa98,
	WuPausedByQa98,
	WuServiceDisabled,
	WuLockUnknown,
	StorePolicyBlocked,
	StoreMissing,
	StoreUnknown
}
