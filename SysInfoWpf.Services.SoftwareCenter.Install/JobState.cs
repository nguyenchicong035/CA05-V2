namespace SysInfoWpf.Services.SoftwareCenter.Install;

public enum JobState
{
	Queued,
	PreCheck,
	Downloading,
	VerifyingFile,
	Installing,
	VerifyingInstalled,
	Done,
	Failed,
	Cancelled,
	Unverified,
	Interrupted
}
