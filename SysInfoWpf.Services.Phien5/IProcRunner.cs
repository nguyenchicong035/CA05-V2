using System.Collections.Generic;

namespace SysInfoWpf.Services.Phien5;

internal interface IProcRunner
{
	ProcResult Run(string file, IReadOnlyList<string> args, int timeoutMs, bool hidden = true);
}
