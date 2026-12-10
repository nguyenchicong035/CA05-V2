namespace SysInfoWpf.Services.SoftwareCenter;

public enum PackageAction
{
	Unknown,
	OfficialPageOnly,
	OfficialDownloadUserDriven,
	ApprovedDirectDownload,
	ApprovedInteractiveInstall,
	ApprovedUnattendedInstall,
	Blocked
}
