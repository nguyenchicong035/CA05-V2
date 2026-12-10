namespace SysInfoWpf.Services.Uninstall;

internal enum RunStop
{
	None,
	Cancelled,
	Timeout,
	UacDeclined,
	StartFailed,
	Skipped
}
