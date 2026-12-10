using System.Collections.Generic;

namespace SysInfoWpf.Services.Phien5;

internal sealed class RepairPlan
{
	public Symptom Kind { get; init; }

	public RepairGate Gate { get; set; }

	public bool CanRun => Gate == RepairGate.Ok;

	public List<string> Findings { get; } = new List<string>();

	public List<string> Steps { get; } = new List<string>();

	public string StoreInstallLocation { get; set; } = "";

	public string StoreStatus { get; set; } = "";

	public bool SearchDisabled { get; set; }

	public bool SearchRunning { get; set; }

	public List<RedistItem> Missing { get; } = new List<RedistItem>();
}
