namespace SysInfoWpf.Services.Partition;

public enum OpKind
{
	Split,
	Resize,
	Create,
	Delete,
	Format,
	ChangeLetter,
	Label,
	DeleteAll,
	WipeDisk,
	ConvertStyle,
	InitDisk,
	ExtendPastRecovery,
	Merge,
	Move,
	CopyPartition,
	WipePartition,
	ChangeType,
	ChangeSerial,
	ConvertToNtfs,
	Mbr2Gpt,
	RebuildBoot,
	ConvertKeep,
	ChangeClusterKeep,
	NtfsToFat32,
	DynamicToBasic,
	CopyDisk,
	SetHidden,
	SetActive,
	SetMbrKind
}
