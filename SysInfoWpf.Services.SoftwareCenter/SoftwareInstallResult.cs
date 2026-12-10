using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class SoftwareInstallResult
{
	public SoftwareInstallError Error = SoftwareInstallError.Unknown;

	public int? ExitCode;

	public bool RebootRequired;

	public string UsedUrl = "";

	public bool UsedFallback;

	public string InstalledPath = "";

	public string DownloadedPath = "";

	public SignatureFailure SignatureFailure;

	public bool FromCache;

	public string TechLog = "";

	public string MessageVi = "";

	public string MessageEn = "";

	public bool AlreadyNewer;
}
