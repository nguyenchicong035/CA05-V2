namespace SysInfoWpf.Services.SoftwareCenter;

public enum SoftwareInstallError
{
	None,
	NotAllowedByAction,
	NeedsClientUpdate,
	WrongArchitecture,
	NoInternet,
	SourceUnavailable,
	HostNotAllowed,
	NotAnInstaller,
	SizeMismatch,
	HashMismatch,
	BadSignature,
	SignerMismatch,
	UnsafeArchive,
	LowDiskSpace,
	UacDeclined,
	UserCancelled,
	InstallerFailed,
	RebootRequired,
	NotDetectedAfterInstall,
	WingetMissing,
	Unknown,
	InstallerTimedOut,
	DownloadTimedOut,
	Unsigned,
	CertRevoked,
	KillSwitchBlocked,
	CatalogNotFresh
}
