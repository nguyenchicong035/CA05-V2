namespace SysInfoWpf.Services.SoftwareCenter;

public enum Availability
{
	Installable,
	OfficialPageOnly,
	SourceUnavailable,
	NeedsClientUpdate,
	WrongArch,
	NoValidVersion,
	Module,
	Hidden
}
