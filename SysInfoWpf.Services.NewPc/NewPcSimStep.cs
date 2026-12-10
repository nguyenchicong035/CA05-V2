using System.Collections.Generic;

namespace SysInfoWpf.Services.NewPc;

public sealed class NewPcSimStep
{
	public NewPcTask Task { get; init; }

	public bool Ran { get; set; }

	public bool RunNow { get; set; }

	public List<NewPcRuleFired> Fired { get; } = new List<NewPcRuleFired>();
}
