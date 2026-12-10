using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.AutoUpdate;

public sealed class SessionSummary
{
	public DateTime StartedUtc { get; set; }

	public DateTime FinishedUtc { get; set; }

	public GateMode Gate { get; set; }

	public string GateVi { get; set; } = "";

	public string GateEn { get; set; } = "";

	public RestoreOutcome Restore { get; set; }

	public string RestoreVi { get; set; } = "";

	public string RestoreEn { get; set; } = "";

	public string ErrorVi { get; set; } = "";

	public string ErrorEn { get; set; } = "";

	public List<SessionItem> Items { get; set; } = new List<SessionItem>();

	public int Count(ItemOutcome o)
	{
		return Enumerable.Count(Items, (SessionItem i) => i.Outcome == o);
	}
}
