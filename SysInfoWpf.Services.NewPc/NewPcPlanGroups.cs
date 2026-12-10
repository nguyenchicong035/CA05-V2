using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.NewPc;

public static class NewPcPlanGroups
{
	public static NewPcPlanGroup GroupOf(NewPcTask t)
	{
		switch (t.Stage)
		{
		case NewPcStage.BitLocker:
		case NewPcStage.WindowsUpdate:
			return NewPcPlanGroup.DiskUpdate;
		case NewPcStage.Runtime:
			return NewPcPlanGroup.Libraries;
		case NewPcStage.App:
		case NewPcStage.Office:
			return NewPcPlanGroup.Apps;
		default:
			return NewPcPlanGroup.Windows;
		}
	}

	public static NewPcPlanStatus StatusOf(NewPcTask t)
	{
		if (t.AwaitingTerms)
		{
			return NewPcPlanStatus.NeedsAction;
		}
		NewPcPlanStatus result;
		switch (t.State)
		{
		case NewPcState.Running:
			result = NewPcPlanStatus.Installing;
			break;
		case NewPcState.Success:
		case NewPcState.NeedsReboot:
			result = NewPcPlanStatus.Done;
			break;
		case NewPcState.Present:
			result = NewPcPlanStatus.Present;
			break;
		case NewPcState.Failed:
			result = NewPcPlanStatus.Failed;
			break;
		case NewPcState.Skipped:
		case NewPcState.Unsupported:
			result = NewPcPlanStatus.Skipped;
			break;
		case NewPcState.NeedsAction:
			result = NewPcPlanStatus.NeedsAction;
			break;
		default:
			result = NewPcPlanStatus.Waiting;
			break;
		}
		return result;
	}

	public static (string Vi, string En) SourceOf(NewPcTask t)
	{
		if (t.Options.TryGetValue("wingetId", out var value) && !string.IsNullOrEmpty(value))
		{
			if (!value.Contains('.'))
			{
				return (Vi: "Microsoft Store", En: "Microsoft Store");
			}
			return (Vi: "", En: "");
		}
		if (!t.SystemTask)
		{
			return (Vi: "Tính năng Windows", En: "Windows feature");
		}
		return (Vi: "Thiết lập Windows", En: "Windows setting");
	}

	public static NewPcPlanItem ItemOf(NewPcTask t, ISet<string> doneBefore = null, ISet<string> cancelled = null)
	{
		(string Vi, string En) tuple = SourceOf(t);
		string item = tuple.Vi;
		string item2 = tuple.En;
		NewPcPlanStatus newPcPlanStatus = ((doneBefore != null && doneBefore.Contains(t.Id) && NewPcRunLogic.IsDone(t.State)) ? NewPcPlanStatus.Present : StatusOf(t));
		return new NewPcPlanItem(GroupOf(t), t.Vi, t.En, item, item2, newPcPlanStatus, t.ReasonVi ?? "", t.ReasonEn ?? "", FailedDownload: false, !NewPcWording.IsInstallTask(t), newPcPlanStatus == NewPcPlanStatus.Skipped && cancelled != null && cancelled.Contains(t.Id));
	}

	public static (string Vi, string En) HeadText(NewPcPlanView v)
	{
		if (!v.Running)
		{
			if (!v.Stopped)
			{
				return (Vi: "Đã chạy xong", En: "Finished");
			}
			return (Vi: "Đã dừng", En: "Stopped");
		}
		return (Vi: $"Bước {v.Step}/{v.StepTotal}", En: $"Step {v.Step}/{v.StepTotal}");
	}

	public static NewPcPlanView FromTasks(IEnumerable<NewPcTask> tasks, bool running, bool sessionEnded, TimeSpan elapsed, ISet<string> doneBefore = null, ISet<string> cancelled = null)
	{
		List<NewPcPlanItem> list = (from t in NewPcOrder.Auto(from g in tasks.Where((NewPcTask t) => t.Selected && !t.IsGroup).GroupBy((NewPcTask t) => t.Id, StringComparer.OrdinalIgnoreCase)
				select g.First())
			select ItemOf(t, doneBefore, cancelled)).ToList();
		List<NewPcPlanItem> list2 = list.Where((NewPcPlanItem i) => i.Status != NewPcPlanStatus.Present).ToList();
		int num = Enumerable.Count(list2, (NewPcPlanItem i) => i.Finished);
		NewPcPlanItem newPcPlanItem = list.FirstOrDefault((NewPcPlanItem i) => i.Active);
		return new NewPcPlanView(list)
		{
			Running = running,
			SessionEnded = (sessionEnded && !running),
			Elapsed = elapsed,
			StepTotal = list2.Count,
			Step = Math.Min(list2.Count, num + ((newPcPlanItem != null) ? 1 : 0)),
			InstallTotal = list2.Count,
			InstallDone = num,
			CurrentVi = (newPcPlanItem?.NameVi ?? ""),
			CurrentEn = (newPcPlanItem?.NameEn ?? "")
		};
	}

	public static IReadOnlyList<NewPcPlanGroupInfo> Group(IEnumerable<NewPcPlanItem> items)
	{
		return (from i in items
			group i by i.Group into g
			orderby g.Key
			select new NewPcPlanGroupInfo(g.Key, g.ToList())).ToList();
	}

	public static bool IsOpen(bool? userChoice, NewPcPlanGroupInfo g)
	{
		return userChoice ?? g.AutoOpen;
	}

	public static NewPcPlanTotals Totals(IEnumerable<NewPcPlanItem> items)
	{
		List<NewPcPlanItem> source = items.ToList();
		return new NewPcPlanTotals(Enumerable.Count(source, (NewPcPlanItem i) => i.Status == NewPcPlanStatus.Done && !i.Apply), Enumerable.Count(source, (NewPcPlanItem i) => i.Status == NewPcPlanStatus.Present), Enumerable.Count(source, (NewPcPlanItem i) => i.Status == NewPcPlanStatus.Failed && i.FailedDownload), Enumerable.Count(source, (NewPcPlanItem i) => i.Status == NewPcPlanStatus.Failed && !i.FailedDownload), Enumerable.Count(source, (NewPcPlanItem i) => i.Status == NewPcPlanStatus.Skipped && !i.Stopped), Enumerable.Count(source, (NewPcPlanItem i) => i.Status == NewPcPlanStatus.Done && i.Apply), Enumerable.Count(source, (NewPcPlanItem i) => i.Stopped));
	}

	public static string Clock(TimeSpan t)
	{
		if (t.TotalHours >= 1.0)
		{
			return $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}";
		}
		return $"{(int)t.TotalMinutes}:{t.Seconds:00}";
	}
}
