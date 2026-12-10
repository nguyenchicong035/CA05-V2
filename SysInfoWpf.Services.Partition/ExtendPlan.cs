using System.Collections.Generic;

namespace SysInfoWpf.Services.Partition;

public sealed class ExtendPlan
{
	public bool Feasible;

	public string Summary = "";

	public List<string> Steps = new List<string>();

	public List<PartitionOperation> Ops = new List<PartitionOperation>();

	public string Reason = "";

	public long EstimatedCopyBytes;
}
