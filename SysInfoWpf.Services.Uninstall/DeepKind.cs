namespace SysInfoWpf.Services.Uninstall;

internal enum DeepKind
{
	Folder,
	Registry,
	Shortcut,
	Service,
	Task,
	Startup,
	File,
	RegValue,
	Driver,
	Firewall
}
