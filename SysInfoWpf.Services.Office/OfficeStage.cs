namespace SysInfoWpf.Services.Office;

public enum OfficeStage
{
	CheckSystem,
	CheckOffice,
	VerifyConfig,
	DownloadOdt,
	DownloadOffice,
	Install,
	Verify,
	Done,
	Failed,
	Cancelled
}
