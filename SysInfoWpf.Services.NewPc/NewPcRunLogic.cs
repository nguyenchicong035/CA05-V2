using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SysInfoWpf.Services.Wizard;

namespace SysInfoWpf.Services.NewPc;

public static class NewPcRunLogic
{
	public readonly record struct CardTally(int Succeeded, int Present, int Reboot, int NeedsAction, int Failed, int Stopped, int Skipped)
	{
		public int Retry => Failed + NeedsAction + Stopped;
	}

	public static bool IsDone(NewPcState s)
	{
		if (s == NewPcState.Present || s == NewPcState.Success)
		{
			return true;
		}
		return false;
	}

	public static bool IsPending(NewPcState s)
	{
		switch (s)
		{
		case NewPcState.Pending:
		case NewPcState.UpdateAvailable:
		case NewPcState.Running:
		case NewPcState.NeedsReboot:
		case NewPcState.Waiting:
		case NewPcState.Failed:
			return true;
		default:
			return false;
		}
	}

	public static bool IsPending(NewPcTask t, ISet<string> cancelled)
	{
		if (t != null && !t.IsGroup)
		{
			if (!IsPending(t.State))
			{
				if (t.State == NewPcState.Skipped && cancelled != null)
				{
					return cancelled.Contains(t.Id);
				}
				return false;
			}
			return true;
		}
		return false;
	}

	public static bool HasPending(IEnumerable<NewPcTask> job, ISet<string> cancelled = null)
	{
		return job.Any((NewPcTask t) => IsPending(t, cancelled));
	}

	internal static bool InstallUnfinished(NewPcState s)
	{
		switch (s)
		{
		case NewPcState.Pending:
		case NewPcState.UpdateAvailable:
		case NewPcState.Running:
		case NewPcState.NeedsReboot:
		case NewPcState.Waiting:
			return true;
		default:
			return false;
		}
	}

	public static NewPcResult? Gate(NewPcTask t, IEnumerable<NewPcTask> job, IEnumerable<NewPcTask> later = null)
	{
		NewPcStage stage = t.Stage;
		bool flag = (((uint)stage <= 2u || stage == NewPcStage.Office) ? true : false);
		if (flag || NewPcOrder.WuOn(t) || NewPcOrder.IsEarly(t))
		{
			return null;
		}
		HashSet<NewPcTask> after = new HashSet<NewPcTask>(later ?? Enumerable.Empty<NewPcTask>());
		List<NewPcTask> source = job.Where((NewPcTask o) => !o.IsGroup && o != t && !after.Contains(o) && !string.Equals(o.Id, t.Id, StringComparison.OrdinalIgnoreCase)).ToList();
		stage = t.Stage;
		if ((uint)(stage - 3) <= 1u)
		{
			List<NewPcTask> list = source.Where((NewPcTask o) => NewPcOrder.IsInstall(o) && InstallUnfinished(o.State)).ToList();
			if (list.Count == 0)
			{
				return null;
			}
			NewPcTask newPcTask = list[0];
			return new NewPcResult(NewPcState.Waiting, $"chờ phần cài đặt xong ({list.Count} mục chưa xong, VD {newPcTask.Vi}) — xử lý mục đó hoặc bỏ chọn nó để chạy tiếp", $"waiting for installs to finish ({list.Count} items not done, e.g. {newPcTask.En}) — resolve that item or untick it to continue");
		}
		List<NewPcTask> list2 = source.Where((NewPcTask o) => o.Stage != NewPcStage.BitLocker && Unfinished(o.State)).ToList();
		if (list2.Count == 0)
		{
			return null;
		}
		NewPcTask newPcTask2 = list2[0];
		return new NewPcResult(NewPcState.Waiting, $"chỉ chặn Windows Update khi mọi mục khác đã chạy xong ({list2.Count} mục chưa chạy xong, VD {newPcTask2.Vi})", $"Windows Update is blocked only after everything else has run ({list2.Count} items not finished, e.g. {newPcTask2.En})");
	}

	private static bool Unfinished(NewPcState s)
	{
		if (s == NewPcState.Pending || (uint)(s - 2) <= 1u)
		{
			return true;
		}
		return false;
	}

	private static bool NotOk(NewPcTask o)
	{
		NewPcState state = o.State;
		if ((state != NewPcState.NeedsAction && state != NewPcState.Failed) || 1 == 0)
		{
			if (o.State == NewPcState.Waiting)
			{
				return o.Stage != NewPcStage.BitLocker;
			}
			return false;
		}
		return true;
	}

	public static NewPcResult WuBlockNote(NewPcTask t, IEnumerable<NewPcTask> job, NewPcResult r)
	{
		if (t == null || !NewPcOrder.WuOff(t) || !IsDone(r.State))
		{
			return r;
		}
		List<NewPcTask> list = (job ?? Enumerable.Empty<NewPcTask>()).Where((NewPcTask o) => !o.IsGroup && o != t && !string.Equals(o.Id, t.Id, StringComparison.OrdinalIgnoreCase) && NotOk(o)).ToList();
		if (list.Count == 0)
		{
			return r;
		}
		NewPcTask newPcTask = list[0];
		string text = $"đã chặn Windows Update, còn {list.Count} mục lỗi (VD {newPcTask.Vi}) — trước khi Thử lại, mục cần Microsoft Store / Windows Update có thể phải bật lại Update";
		string text2 = $"Windows Update blocked, {list.Count} items still failed (e.g. {newPcTask.En}) — before retrying, items that need Microsoft Store / Windows Update may need Update turned back on";
		return new NewPcResult(r.State, (r.ReasonVi.Length > 0) ? (r.ReasonVi + " · " + text) : text, (r.ReasonEn.Length > 0) ? (r.ReasonEn + " · " + text2) : text2);
	}

	public static async Task RunPlanAsync(IReadOnlyList<NewPcTask> plan0, IReadOnlyList<NewPcTask> job, IReadOnlyList<INewPcExecutor> executors, Func<bool> stop, Func<bool> closing, ISet<string> cancelled, Action<NewPcTask, int, int> before, Action<NewPcTask> after, IProgress<string> log, CancellationToken ct, IReadOnlyList<NewPcRule> rules = null, Action<NewPcTask, IReadOnlyList<NewPcRuleFired>> fired = null)
	{
		List<NewPcTask> plan1 = plan0.ToList();
		Dictionary<string, NewPcRuleFired> skip = new Dictionary<string, NewPcRuleFired>(StringComparer.OrdinalIgnoreCase);
		NewPcRuleFired? stopBy = null;
		for (int i = 0; i < plan1.Count; i++)
		{
			NewPcTask t = plan1[i];
			if (closing())
			{
				break;
			}
			NewPcRuleFired value;
			NewPcResult r;
			if (stopBy.HasValue)
			{
				NewPcRuleFired valueOrDefault = stopBy.GetValueOrDefault();
				(string, string) tuple = NewPcOrder.RuleReason(valueOrDefault, stop: true);
				r = new NewPcResult(NewPcState.Skipped, tuple.Item1, tuple.Item2);
				cancelled.Add(t.Id);
			}
			else if (stop())
			{
				r = CancelledBeforeStart();
				cancelled.Add(t.Id);
			}
			else if (skip.TryGetValue(t.Id, out value))
			{
				(string, string) tuple2 = NewPcOrder.RuleReason(value, stop: false);
				r = new NewPcResult(NewPcState.Skipped, tuple2.Item1, tuple2.Item2);
			}
			else
			{
				NewPcResult newPcResult = Gate(t, job, plan1.Skip(i + 1)) ?? (await RunOne(t, i + 1, plan1.Count, executors, before, log, ct));
				r = newPcResult;
				if (r.State == NewPcState.Skipped)
				{
					if (closing())
					{
						r = Interrupted();
					}
					else
					{
						cancelled.Add(t.Id);
					}
				}
			}
			r = WuBlockNote(t, job, Normalize(r));
			t.Set(r.State, r.ReasonVi, r.ReasonEn);
			after?.Invoke(t);
			if (stopBy.HasValue || rules == null || rules.Count <= 0 || r.State == NewPcState.Skipped)
			{
				continue;
			}
			List<NewPcRuleFired> list = new List<NewPcRuleFired>();
			if (NewPcOrder.Fire(plan1, i, skip, rules, list))
			{
				stopBy = list.Last((NewPcRuleFired f) => f.Rule.Action == NewPcRuleAction.Stop);
			}
			if (list.Count > 0)
			{
				fired?.Invoke(t, list);
			}
		}
	}

	private static async Task<NewPcResult> RunOne(NewPcTask t, int n, int total, IReadOnlyList<INewPcExecutor> executors, Action<NewPcTask, int, int> before, IProgress<string> log, CancellationToken ct)
	{
		INewPcExecutor newPcExecutor = null;
		foreach (INewPcExecutor executor in executors)
		{
			try
			{
				if (executor.Handles(t))
				{
					newPcExecutor = executor;
					break;
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("NewPc.handles", ex);
			}
		}
		if (newPcExecutor == null)
		{
			return NoExecutor();
		}
		t.Set(NewPcState.Running);
		before?.Invoke(t, n, total);
		try
		{
			return await newPcExecutor.RunAsync(t, log, ct);
		}
		catch (OperationCanceledException)
		{
			return Interrupted();
		}
		catch (Exception ex3)
		{
			Diag.Silent("NewPc.run." + t.Id, ex3);
			return FromException(ex3);
		}
	}

	public static NewPcResult Interrupted()
	{
		return new NewPcResult(NewPcState.Waiting, "bị ngắt khi đóng cửa sổ, mở lại để kiểm tra và chạy tiếp", "interrupted when the window was closed, reopen to check and continue");
	}

	public static NewPcResult NoExecutor()
	{
		return new NewPcResult(NewPcState.Unsupported, "chưa có luồng CA05 thực hiện mục này", "no CA05 flow can run this item yet");
	}

	public static NewPcResult FromException(Exception ex)
	{
		return new NewPcResult(NewPcState.Failed, "lỗi khi chạy: " + ex?.Message, "error while running: " + ex?.Message);
	}

	public static NewPcResult CancelledBeforeStart()
	{
		return new NewPcResult(NewPcState.Skipped, "Đã hủy trước khi chạy", "Cancelled before it started");
	}

	public static NewPcResult Normalize(NewPcResult r)
	{
		NewPcState state = r.State;
		if ((state == NewPcState.Pending || state == NewPcState.Running) ? true : false)
		{
			return new NewPcResult(NewPcState.Failed, "bộ thực thi không trả kết quả cuối", "the executor returned no final result");
		}
		if (IsDone(r.State) || (r.ReasonVi.Length > 0 && r.ReasonEn.Length > 0))
		{
			return r;
		}
		NewPcResult newPcResult = new NewPcResult(r.State, "không có chi tiết từ bộ thực thi", "no details from the executor");
		return new NewPcResult(r.State, (r.ReasonVi.Length > 0) ? r.ReasonVi : newPcResult.ReasonVi, (r.ReasonEn.Length > 0) ? r.ReasonEn : newPcResult.ReasonEn);
	}

	public static List<NewPcTask> RetryCandidates(IEnumerable<NewPcTask> job, ISet<string> cancelled)
	{
		return job.Where((NewPcTask t) =>
		{
			bool flag = !t.IsGroup && t.Selected;
			if (flag)
			{
				NewPcState state = t.State;
				bool flag2 = ((state == NewPcState.Waiting || state == NewPcState.Failed) ? true : false);
				flag = flag2 || (t.State == NewPcState.Skipped && cancelled.Contains(t.Id));
			}
			return flag;
		}).ToList();
	}

	public static NewPcState? RetryReset(NewPcTask t, bool ranBefore, NewPcState? baseState)
	{
		if (t.IsGroup || !t.Selected)
		{
			return null;
		}
		if (t.State == NewPcState.Skipped)
		{
			return NewPcState.Pending;
		}
		if (t.State != NewPcState.NeedsAction || !ranBefore)
		{
			return null;
		}
		if (!baseState.HasValue)
		{
			return NewPcState.Pending;
		}
		bool flag;
		switch (baseState)
		{
		case NewPcState.Pending:
		case NewPcState.UpdateAvailable:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			return null;
		}
		return baseState;
	}

	public static HashSet<string> DoneBefore(IEnumerable<NewPcTask> job, IEnumerable<NewPcTask> plan)
	{
		HashSet<string> run = new HashSet<string>(plan.Select((NewPcTask t) => t.Id), StringComparer.OrdinalIgnoreCase);
		return new HashSet<string>(from t in job
			where !t.IsGroup && IsDone(t.State) && !run.Contains(t.Id)
			select t.Id, StringComparer.OrdinalIgnoreCase);
	}

	private static string ChoiceOf(IReadOnlyDictionary<string, string> options, bool toggle, bool doOn)
	{
		if (options == null || !options.TryGetValue("want", out var value) || string.IsNullOrEmpty(value))
		{
			if (!toggle)
			{
				return "";
			}
			if (!doOn)
			{
				return "off";
			}
			return "on";
		}
		return value.ToLowerInvariant();
	}

	public static bool SameChoice(NewPcTask t, NewPcCheckpoint.Item it)
	{
		if (t != null && it != null)
		{
			return ChoiceOf(t.Options, t.Toggle, t.DoOn) == ChoiceOf(it.Options, t.Toggle, t.DoOn);
		}
		return false;
	}

	public static bool KeepDoneFromCheckpoint(NewPcTask t, NewPcCheckpoint.Item it, bool? liveMatches)
	{
		if (it != null && IsDone(it.State) && SameChoice(t, it))
		{
			return liveMatches == true;
		}
		return false;
	}

	public static bool AllDone(IEnumerable<NewPcTask> tasks)
	{
		List<NewPcTask> list = tasks.Where((NewPcTask t) => !t.IsGroup).ToList();
		if (list.Count > 0)
		{
			return list.All((NewPcTask t) => IsDone(t.State));
		}
		return false;
	}

	public static int StartCount(int picked, int allDoneCards)
	{
		if (picked - allDoneCards <= 0)
		{
			return picked;
		}
		return picked - allDoneCards;
	}

	public static WizardItemKind CardKindOf(NewPcTask t, ISet<string> cancelled)
	{
		if (cancelled.Contains(t.Id))
		{
			return WizardItemKind.Stopped;
		}
		switch (t.State)
		{
		case NewPcState.Running:
			return WizardItemKind.Running;
		case NewPcState.Present:
		case NewPcState.Success:
		case NewPcState.NeedsReboot:
			return WizardItemKind.Done;
		case NewPcState.Waiting:
			return (t.Stage == NewPcStage.BitLocker) ? WizardItemKind.Done : WizardItemKind.Failed;
		case NewPcState.NeedsAction:
		case NewPcState.Failed:
			return WizardItemKind.Failed;
		case NewPcState.Pending:
		case NewPcState.UpdateAvailable:
			return WizardItemKind.Waiting;
		default:
			return WizardItemKind.Skipped;
		}
	}

	public static WizardItemKind CardKind(IReadOnlyCollection<WizardItemKind> kinds)
	{
		if (!kinds.Contains(WizardItemKind.Running))
		{
			if (!kinds.Contains(WizardItemKind.Waiting))
			{
				if (!kinds.Contains(WizardItemKind.Failed))
				{
					if (!kinds.Contains(WizardItemKind.Stopped))
					{
						if (!kinds.All((WizardItemKind k) => k == WizardItemKind.Skipped))
						{
							return WizardItemKind.Done;
						}
						return WizardItemKind.Skipped;
					}
					return WizardItemKind.Stopped;
				}
				return WizardItemKind.Failed;
			}
			if (!kinds.Any((WizardItemKind k) => k != WizardItemKind.Waiting))
			{
				return WizardItemKind.Waiting;
			}
			return WizardItemKind.Running;
		}
		return WizardItemKind.Running;
	}

	public static WizardItemKind FinalCardKind(IReadOnlyCollection<NewPcTask> tasks, ISet<string> cancelled, ISet<string> doneBefore, bool stopped)
	{
		if (cancelled == null)
		{
			cancelled = new HashSet<string>();
		}
		if (tasks == null || tasks.Count == 0)
		{
			if (!stopped)
			{
				return WizardItemKind.Failed;
			}
			return WizardItemKind.Stopped;
		}
		if (doneBefore != null && tasks.All((NewPcTask t) => doneBefore.Contains(t.Id)) && AllDone(tasks))
		{
			return WizardItemKind.Skipped;
		}
		WizardItemKind wizardItemKind = CardKind(tasks.Select((NewPcTask t) => CardKindOf(t, cancelled)).ToList());
		if ((uint)wizardItemKind > 1u)
		{
			return wizardItemKind;
		}
		if (!stopped)
		{
			return WizardItemKind.Failed;
		}
		return WizardItemKind.Stopped;
	}

	public static CardTally TallyCards(IEnumerable<IReadOnlyCollection<NewPcTask>> cards, ISet<string> cancelled, ISet<string> doneBefore, bool stopped)
	{
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		int num6 = 0;
		int num7 = 0;
		foreach (IReadOnlyCollection<NewPcTask> item in cards ?? Enumerable.Empty<IReadOnlyCollection<NewPcTask>>())
		{
			IReadOnlyCollection<NewPcTask> readOnlyCollection = item ?? Array.Empty<NewPcTask>();
			switch (FinalCardKind(readOnlyCollection, cancelled, doneBefore, stopped))
			{
			case WizardItemKind.Done:
				if (readOnlyCollection.Any((NewPcTask t) => t.State == NewPcState.NeedsReboot))
				{
					num3++;
				}
				else if (readOnlyCollection.Any((NewPcTask t) => t.State == NewPcState.Success))
				{
					num++;
				}
				else
				{
					num2++;
				}
				break;
			case WizardItemKind.Failed:
				if (!readOnlyCollection.Any((NewPcTask t) =>
				{
					NewPcState state = t.State;
					return (state == NewPcState.Waiting || state == NewPcState.Failed) ? true : false;
				}) && readOnlyCollection.Any((NewPcTask t) => t.State == NewPcState.NeedsAction))
				{
					num4++;
				}
				else
				{
					num5++;
				}
				break;
			case WizardItemKind.Stopped:
				num6++;
				break;
			case WizardItemKind.Skipped:
				if (readOnlyCollection.Count > 0 && doneBefore != null && readOnlyCollection.All((NewPcTask t) => doneBefore.Contains(t.Id)) && AllDone(readOnlyCollection))
				{
					num2++;
				}
				else
				{
					num7++;
				}
				break;
			}
		}
		return new CardTally(num, num2, num3, num4, num5, num6, num7);
	}

	public static (string Vi, string En) CardSummary(CardTally c, bool apply)
	{
		List<(int, string, string)> list = new (int, string, string)[7]
		{
			(c.Succeeded, "Thành công", "Succeeded"),
			apply ? (c.Present, "Đã đúng sẵn", "Already set") : (c.Present, "Đã có", "Already installed"),
			(c.Reboot, "Cần khởi động lại", "Restart required"),
			(c.NeedsAction, "Cần thao tác", "Needs action"),
			(c.Failed, "Lỗi", "Failed"),
			(c.Stopped, "Đã dừng", "Stopped"),
			(c.Skipped, "Bỏ qua", "Skipped")
		}.Where(((int, string, string) p) => p.Item1 > 0).ToList();
		if (list.Count == 0)
		{
			return Pair("Không có mục nào được chạy", "No items were run");
		}
		return (Vi: string.Join(" · ", list.Select(((int, string, string) p) => $"{p.Item2}: {p.Item1}")), En: string.Join(" · ", list.Select(((int, string, string) p) => $"{p.Item3}: {p.Item1}")));
	}

	private static (string Vi, string En) Pair(string vi, string en)
	{
		return (Vi: vi, En: en);
	}

	public static (string Vi, string En) Summary(IEnumerable<NewPcTask> job)
	{
		List<NewPcTask> list = job.Where((NewPcTask t) => !t.IsGroup).ToList();
		bool flag = NewPcWording.KindOf(list) == NewPcPlanKind.Apply && list.Count > 0;
		List<(int, string, string)> list2 = new (int, string, string)[7]
		{
			P(C(new NewPcState[1] { NewPcState.Success }), "Thành công", "Succeeded"),
			flag ? P(C(new NewPcState[1] { NewPcState.Present }), "Đã đúng sẵn", "Already set") : P(C(new NewPcState[1] { NewPcState.Present }), "Đã có", "Already installed"),
			P(C(new NewPcState[2]
			{
				NewPcState.Running,
				NewPcState.Waiting
			}), "Đang xử lý", "In progress"),
			P(C(new NewPcState[1] { NewPcState.NeedsReboot }), "Cần khởi động lại", "Restart required"),
			P(C(new NewPcState[1] { NewPcState.NeedsAction }), "Cần thao tác", "Needs action"),
			P(C(new NewPcState[2]
			{
				NewPcState.Skipped,
				NewPcState.Unsupported
			}), "Bỏ qua", "Skipped"),
			P(C(new NewPcState[1] { NewPcState.Failed }), "Lỗi", "Failed")
		}.Where(((int N, string Vi, string En) p) => p.N > 0).ToList();
		if (list2.Count == 0)
		{
			return Pair("Không có mục nào được chạy", "No items were run");
		}
		return (Vi: string.Join(" · ", list2.Select(((int N, string Vi, string En) p) => $"{p.Vi}: {p.N}")), En: string.Join(" · ", list2.Select(((int N, string Vi, string En) p) => $"{p.En}: {p.N}")));
		int C(params NewPcState[] s)
		{
			return Enumerable.Count(list, (NewPcTask t) => s.Contains(t.State, null));
		}
		static (int N, string Vi, string En) P(int n, string vi, string en)
		{
			return (N: n, Vi: vi, En: en);
		}
	}
}
