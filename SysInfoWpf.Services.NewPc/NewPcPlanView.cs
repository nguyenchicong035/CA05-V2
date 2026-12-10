using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.NewPc;

public sealed record NewPcPlanView(IReadOnlyList<NewPcPlanItem> Items)
{
	public bool Running { get; init; }

	public bool SessionEnded { get; init; }

	public bool Stopped { get; init; }

	public int DownloadDone { get; init; }

	public int DownloadTotal { get; init; }

	public int DownloadFailed { get; init; }

	public int InstallDone { get; init; }

	public int InstallTotal { get; init; }

	public int Step { get; init; }

	public int StepTotal { get; init; }

	public string CurrentVi { get; init; } = "";

	public string CurrentEn { get; init; } = "";

	public TimeSpan Elapsed { get; init; }

	public TimeSpan? Remaining { get; init; }

	public bool ShowProgress
	{
		get
		{
			if (!Running)
			{
				return SessionEnded;
			}
			return true;
		}
	}

	public double Fraction
	{
		get
		{
			int num = Enumerable.Count(Items, (NewPcPlanItem i) => i.Status != NewPcPlanStatus.Present);
			if (num > 0)
			{
				return Math.Clamp((double)Enumerable.Count(Items, (NewPcPlanItem i) => i.Finished) / (double)num, 0.0, 1.0);
			}
			return 0.0;
		}
	}
}
