using System;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.SoftwareCenter;

public interface ISoftwareInstaller
{
	SoftwareInstallError CanInstall(SoftwarePackage package, SoftwareVersion version);

	Task<SoftwareInstallResult> InstallAsync(SoftwareInstallRequest request, IProgress<SoftwareInstallProgress> progress, CancellationToken ct);
}
