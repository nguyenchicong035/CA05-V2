using System;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Office;

public interface IOdtProvider
{
	Task<string> EnsureOdtAsync(string workDir, IProgress<OfficeProgress> progress, CancellationToken ct);
}
