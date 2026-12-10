namespace SysInfoWpf.Services.SoftwareCenter.Install;

public enum FlowStatus
{
	Waiting,
	Downloading,
	Downloaded,
	DownloadFailed,
	Installing,
	Installed,
	AlreadyPresent,
	InstallFailed,
	Cancelled
}
