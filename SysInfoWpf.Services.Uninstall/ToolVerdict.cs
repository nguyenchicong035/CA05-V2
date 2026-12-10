namespace SysInfoWpf.Services.Uninstall;

internal enum ToolVerdict
{
	Ok,
	SizeMismatch,
	ShaMismatch,
	Unsigned,
	SignerMismatch
}
