using System;
using System.Collections.Generic;

namespace SysInfoWpf.Services.NewPc;

public sealed class NewPcTask
{
	public string Id { get; init; } = "";

	public string Vi { get; init; } = "";

	public string En { get; init; } = "";

	public string SubVi { get; set; } = "";

	public string SubEn { get; set; } = "";

	public string ImpactVi { get; set; } = "";

	public string ImpactEn { get; set; } = "";

	public string IconKey { get; init; } = "task";

	public NewPcTab Tab { get; init; }

	public NewPcStage Stage { get; init; }

	public int Order { get; init; }

	public string ParentId { get; init; } = "";

	public bool IsGroup { get; init; }

	public bool SystemTask { get; init; }

	public bool DefaultSelected { get; init; }

	public bool HwMismatch { get; set; }

	public bool Selected { get; set; }

	public string Installed { get; set; } = "";

	public string Approved { get; set; } = "";

	public NewPcState State { get; set; }

	public string ReasonVi { get; set; } = "";

	public string ReasonEn { get; set; } = "";

	public Dictionary<string, string> Options { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public bool Runnable
	{
		get
		{
			bool flag = !IsGroup;
			if (flag)
			{
				bool flag2;
				switch (State)
				{
				case NewPcState.Pending:
				case NewPcState.UpdateAvailable:
				case NewPcState.NeedsReboot:
				case NewPcState.Waiting:
				case NewPcState.Failed:
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = flag2;
			}
			return flag;
		}
	}

	public bool AwaitingTerms { get; set; }

	public bool Plannable
	{
		get
		{
			if (!IsGroup)
			{
				if (!Runnable)
				{
					return AwaitingTerms;
				}
				return true;
			}
			return false;
		}
	}

	public bool Touched { get; set; }

	public bool DefaultsApplied { get; set; }

	public bool Toggle { get; init; }

	public bool DoOn { get; init; } = true;

	public bool NeedsRestart { get; init; }

	public bool WantOn
	{
		get
		{
			if (!Options.TryGetValue("want", out var value))
			{
				return DoOn;
			}
			return value == "on";
		}
	}

	public void Set(NewPcState s, string vi = "", string en = "")
	{
		State = s;
		ReasonVi = vi ?? "";
		ReasonEn = en ?? "";
	}
}
