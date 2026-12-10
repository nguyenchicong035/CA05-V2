namespace SysInfoWpf.Services.Printers;

public enum PrinterDriverError
{
	None,
	HostNotAllowed,
	Network,
	NotFound,
	NotAnInstaller,
	SizeMismatch,
	HashMismatch,
	Unsigned,
	BadSignature,
	SignerMismatch,
	NoLink,
	UnsafeArchive,
	NoInf,
	InstallFailed,
	Cancelled,
	NotElevated,
	Unsupported
}
