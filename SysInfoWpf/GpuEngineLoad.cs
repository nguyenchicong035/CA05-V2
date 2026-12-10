using System.Collections.Generic;

namespace SysInfoWpf;

public sealed class GpuEngineLoad
{
	public long AdapterLuid { get; set; }

	public double TotalLoadPercent { get; set; }

	public IReadOnlyDictionary<string, double> LoadByEngineType { get; set; }

	public int ActiveEngineCount { get; set; }
}
