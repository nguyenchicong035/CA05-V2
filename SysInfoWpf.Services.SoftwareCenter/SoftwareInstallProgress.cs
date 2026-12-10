using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class SoftwareInstallProgress
{
	public SoftwareInstallStage Stage;

	public long? BytesDone;

	public long? BytesTotal;

	public string DetailVi = "";

	public string DetailEn = "";

	public string TechLine = "";

	public InstallNotice Notice;

	public int StalledMinutes;

	public InstallWatchdog Watch;
}
