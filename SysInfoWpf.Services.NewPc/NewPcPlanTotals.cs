namespace SysInfoWpf.Services.NewPc;

public readonly record struct NewPcPlanTotals(int Installed, int Present, int DownloadFailed, int InstallFailed, int Skipped, int Applied = 0, int Stopped = 0);
