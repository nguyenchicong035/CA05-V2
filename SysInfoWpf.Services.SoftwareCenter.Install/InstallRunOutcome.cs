using System;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public sealed class InstallRunOutcome
{
	public int? ExitCode;

	public bool UacDeclined;

	public bool Cancelled;

	public bool TimedOut;

	public bool Stalled;

	public TimeSpan Cap;

	public string Error = "";
}
