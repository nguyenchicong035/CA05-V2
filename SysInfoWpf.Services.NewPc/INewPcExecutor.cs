using System;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.NewPc;

public interface INewPcExecutor
{
	bool Handles(NewPcTask t);

	Task<NewPcResult> RunAsync(NewPcTask t, IProgress<string> log, CancellationToken ct);
}
