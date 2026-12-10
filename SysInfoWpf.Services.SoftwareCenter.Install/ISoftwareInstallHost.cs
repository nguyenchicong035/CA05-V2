using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public interface ISoftwareInstallHost
{
	CpuArch MachineArch { get; }

	string FindWinget();

	long? FreeBytes(string dir);

	SignatureCheck CheckSignature(string path);

	Task<InstallRunOutcome> RunAsync(InstallCommand cmd, CancellationToken ct = default(CancellationToken));
}
