namespace SysInfoWpf.Services.SoftwareCenter.Install;

public enum ExitClass
{
	Success,
	SuccessReboot,
	AlreadyCurrent,
	RetryBusy,
	UserCancelled,
	UacDeclined,
	HashMismatch,
	Failed
}
