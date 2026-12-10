namespace SysInfoWpf.Services.Uninstall;

public enum AvStage
{
	Started,
	NormalDone,
	AwaitReboot,
	SafeModeArmed,
	SafeModeCleared,
	ToolDone,
	Finished
}
