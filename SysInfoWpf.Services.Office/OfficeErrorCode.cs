namespace SysInfoWpf.Services.Office;

public enum OfficeErrorCode
{
	None,
	NoInternet,
	MicrosoftUnreachable,
	DownloadInterrupted,
	BadFile,
	BadSignature,
	LowDiskSpace,
	NotAdmin,
	UacDenied,
	OfficeAppsRunning,
	ConflictingOffice,
	InvalidProductId,
	IncompatibleChannel,
	InvalidConfig,
	WrongArchitecture,
	UnsupportedWindows,
	BlockedBySecuritySoftware,
	InterruptedPreviously,
	OdtFailed,
	RebootRequired,
	InstallFailedAfterDownload,
	AppsMissingAfterInstall,
	NoLicense,
	AccountNotEntitled,
	OdtLinkNotFound,
	VolumeNotConfirmed,
	ProductLocked,
	Cancelled,
	Unknown
}
