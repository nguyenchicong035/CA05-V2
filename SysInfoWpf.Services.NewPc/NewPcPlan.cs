using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.NewPc;

public static class NewPcPlan
{
	public readonly record struct Counts(int Selected, int Ready, int AwaitingTerms, int NeedsAction, int Present);

	public static IReadOnlyList<NewPcTask> RunOrder(IEnumerable<NewPcTask> tasks)
	{
		return NewPcOrder.Auto(from g in tasks.Where((NewPcTask t) => t.Selected && t.Runnable).GroupBy((NewPcTask t) => t.Id, StringComparer.OrdinalIgnoreCase)
			select g.First());
	}

	public static void ApplyDefaults(IEnumerable<NewPcTask> tasks)
	{
		foreach (NewPcTask task in tasks)
		{
			if (task.Touched || task.DefaultsApplied)
			{
				continue;
			}
			if (task.SystemTask && !task.IsGroup && NewPcDefaults.SystemWants.TryGetValue(task.Id, out var value))
			{
				if (task.Toggle)
				{
					task.Options["want"] = value;
					if (NewPcSystemLogic.FeatureOff(task.Id))
					{
						task.Options["sem"] = "x";
					}
				}
				NewPcTask newPcTask = task;
				NewPcState state = task.State;
				bool flag = ((state == NewPcState.NeedsAction || state == NewPcState.Unsupported) ? true : false);
				newPcTask.Selected = !flag && (task.Toggle || task.State != NewPcState.Present);
			}
			else
			{
				NewPcTask newPcTask = task;
				bool flag = !task.SystemTask && task.DefaultSelected && !task.HwMismatch;
				if (flag)
				{
					NewPcState state = task.State;
					bool flag2 = ((state == NewPcState.Present || state == NewPcState.Unsupported) ? true : false);
					flag = !flag2;
				}
				newPcTask.Selected = flag && (task.State != NewPcState.NeedsAction || task.AwaitingTerms);
			}
			task.DefaultsApplied = true;
		}
	}

	public static void ApplyRemembered(IEnumerable<NewPcTask> tasks, ICollection<string> remembered)
	{
		if (remembered == null)
		{
			ApplyDefaults(tasks);
			return;
		}
		HashSet<string> hashSet = new HashSet<string>(remembered, StringComparer.OrdinalIgnoreCase);
		foreach (NewPcTask task in tasks)
		{
			if (!task.Touched && !task.DefaultsApplied && !task.IsGroup)
			{
				task.Selected = hashSet.Contains(task.Id) && task.Plannable && !task.HwMismatch;
				task.DefaultsApplied = true;
			}
		}
	}

	public static bool Enterable(int catalogApps, bool loading)
	{
		return (catalogApps > 0) | loading;
	}

	public static bool CanRestate(NewPcTask t, NewPcState? baseState, bool inJob)
	{
		if (!t.IsGroup && !inJob)
		{
			if (t.State != NewPcState.Waiting)
			{
				return baseState == t.State;
			}
			return true;
		}
		return false;
	}

	public static void DropUnplannable(NewPcTask t)
	{
		if (!t.Touched && !t.Plannable)
		{
			t.Selected = false;
		}
	}

	public static NewPcTask FindByPackage(IEnumerable<NewPcTask> tasks, string wingetId)
	{
		return tasks.FirstOrDefault((NewPcTask t) => !t.IsGroup && (string.Equals(t.Id, "app:" + wingetId, StringComparison.OrdinalIgnoreCase) || (t.Options.TryGetValue("wingetId", out var value) && string.Equals(value, wingetId, StringComparison.OrdinalIgnoreCase))));
	}

	public static bool? GroupCheck(IEnumerable<NewPcTask> kids)
	{
		List<NewPcTask> list = kids.Where((NewPcTask k) => k.Plannable).ToList();
		int num = Enumerable.Count(list, (NewPcTask k) => k.Selected);
		if (num != 0)
		{
			if (num != list.Count)
			{
				return null;
			}
			return true;
		}
		return false;
	}

	public static void SetGroup(IEnumerable<NewPcTask> kids, bool on)
	{
		foreach (NewPcTask kid in kids)
		{
			kid.Selected = on && kid.Plannable;
			kid.Touched = true;
		}
	}

	public static Counts Count(IEnumerable<NewPcTask> tasks)
	{
		List<NewPcTask> list = (from g in tasks.Where((NewPcTask t) => !t.IsGroup).GroupBy((NewPcTask t) => t.Id, StringComparer.OrdinalIgnoreCase)
			select g.First()).ToList();
		return new Counts(Enumerable.Count(list, (NewPcTask t) => t.Selected), RunOrder(list).Count, Enumerable.Count(list, (NewPcTask t) => t.Selected && t.AwaitingTerms), Enumerable.Count(list, (NewPcTask t) => t.Selected && t.State == NewPcState.NeedsAction && !t.AwaitingTerms), Enumerable.Count(list, (NewPcTask t) => !t.SystemTask && IsOnMachine(t.State)));
	}

	public static bool IsOnMachine(NewPcState s)
	{
		if (s == NewPcState.Present || s == NewPcState.Success)
		{
			return true;
		}
		return false;
	}

	public static NewPcState? GroupState(IEnumerable<NewPcTask> kids)
	{
		List<NewPcTask> list = kids.Where((NewPcTask k) => k.State != NewPcState.Unsupported).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		if (list.Any((NewPcTask k) => k.State == NewPcState.Running))
		{
			return NewPcState.Running;
		}
		if (list.Any((NewPcTask k) => k.State == NewPcState.Failed))
		{
			return NewPcState.Failed;
		}
		if (list.Any((NewPcTask k) => k.State == NewPcState.NeedsReboot))
		{
			return NewPcState.NeedsReboot;
		}
		if (list.All((NewPcTask k) => IsOnMachine(k.State)))
		{
			return (!list.Any((NewPcTask k) => k.State == NewPcState.Success)) ? NewPcState.Present : NewPcState.Success;
		}
		if (list.Any((NewPcTask k) => k.State == NewPcState.Waiting) && !list.Any((NewPcTask k) =>
		{
			NewPcState state = k.State;
			return (state == NewPcState.Pending || state == NewPcState.UpdateAvailable) ? true : false;
		}))
		{
			return NewPcState.Waiting;
		}
		return NewPcState.Pending;
	}

	public static bool GroupExpanded(bool userOpen, bool searchHasChildMatch)
	{
		return userOpen | searchHasChildMatch;
	}

	public static void SelectAll(IEnumerable<NewPcTask> tasks, bool on)
	{
		foreach (NewPcTask item in tasks.Where((NewPcTask t) => !t.SystemTask && !t.IsGroup))
		{
			item.Selected = on && item.Runnable;
		}
	}
}
