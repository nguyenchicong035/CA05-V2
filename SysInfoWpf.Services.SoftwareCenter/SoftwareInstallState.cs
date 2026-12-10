namespace SysInfoWpf.Services.SoftwareCenter;

public enum SoftwareInstallState
{
	Unknown,
	NotInstalled,
	Installed,
	UpdateAvailable,
	NewerThanCatalog
}
