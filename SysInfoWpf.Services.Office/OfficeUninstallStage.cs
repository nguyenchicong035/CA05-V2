namespace SysInfoWpf.Services.Office;

public enum OfficeUninstallStage
{
	CheckOffice,
	CheckRunningApps,
	PrepareTool,
	Uninstalling,
	CheckLeftovers,
	RebootRequired,
	Done,
	Failed,
	Cancelled
}
