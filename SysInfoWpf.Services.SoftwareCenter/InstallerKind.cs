namespace SysInfoWpf.Services.SoftwareCenter;

public enum InstallerKind
{
	None,
	Unknown,
	Msi,
	Inno,
	Nsis,
	InstallShieldBasicMsi,
	InstallShieldScript,
	Burn,
	Squirrel,
	ClickOnce,
	PortableZip,
	WingetOnly,
	Dup
}
