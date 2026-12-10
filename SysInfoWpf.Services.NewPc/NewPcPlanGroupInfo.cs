using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.NewPc;

public sealed record NewPcPlanGroupInfo(NewPcPlanGroup Group, IReadOnlyList<NewPcPlanItem> Items)
{
	public int Todo => Enumerable.Count(Items, (NewPcPlanItem i) =>
	{
		NewPcPlanStatus status = i.Status;
		return ((status == NewPcPlanStatus.Waiting || status == NewPcPlanStatus.NeedsAction) ? true : false) || i.Active;
	});

	public int Present => Enumerable.Count(Items, (NewPcPlanItem i) => i.Status == NewPcPlanStatus.Present);

	public int Done => Enumerable.Count(Items, (NewPcPlanItem i) => i.Status == NewPcPlanStatus.Done);

	public int Failed => Enumerable.Count(Items, (NewPcPlanItem i) => i.Status == NewPcPlanStatus.Failed);

	public int Skipped => Enumerable.Count(Items, (NewPcPlanItem i) => i.Status == NewPcPlanStatus.Skipped);

	public bool HasActive => Items.Any((NewPcPlanItem i) => i.Active);

	public bool AutoOpen
	{
		get
		{
			if (Failed <= 0)
			{
				return HasActive;
			}
			return true;
		}
	}
}
