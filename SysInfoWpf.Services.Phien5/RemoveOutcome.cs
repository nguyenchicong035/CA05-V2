namespace SysInfoWpf.Services.Phien5;

internal enum RemoveOutcome
{
	Failed,
	Cancelled,
	Removed,
	LeftoverStepSkipped,
	RemovedClean,
	KeptLeftovers,
	CleanedLeftovers,
	LeftoversStuck
}
