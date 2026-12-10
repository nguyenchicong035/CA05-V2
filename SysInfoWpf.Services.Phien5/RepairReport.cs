using System.Collections.Generic;

namespace SysInfoWpf.Services.Phien5;

internal sealed class RepairReport
{
	public bool Ran { get; set; }

	public bool Verified { get; set; }

	public bool RebootNeeded { get; set; }

	public List<string> Log { get; } = new List<string>();

	public RepairPlan After { get; set; }
}
