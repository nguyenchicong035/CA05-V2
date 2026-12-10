using System;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Office;

public interface IOfficeDeployer
{
	Task<OfficeRunResult> RunAsync(OfficeInstallRequest request, IProgress<OfficeProgress> progress, CancellationToken ct);
}
