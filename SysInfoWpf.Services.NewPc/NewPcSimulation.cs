using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.NewPc;

public static class NewPcSimulation
{
	private sealed class FakeExecutor : INewPcExecutor
	{
		private readonly ISet<string> _fail;

		public FakeExecutor(ISet<string> fail)
		{
			_fail = fail;
		}

		public bool Handles(NewPcTask t)
		{
			return true;
		}

		public Task<NewPcResult> RunAsync(NewPcTask t, IProgress<string> log, CancellationToken ct)
		{
			return Task.FromResult(_fail.Contains(t.Id) ? new NewPcResult(NewPcState.Failed, "giả lập thất bại", "simulated failure") : NewPcResult.Ok());
		}
	}

	private static NewPcTask Clone(NewPcTask t)
	{
		NewPcTask newPcTask = new NewPcTask
		{
			Id = t.Id,
			Vi = t.Vi,
			En = t.En,
			IconKey = t.IconKey,
			Tab = t.Tab,
			Stage = t.Stage,
			Order = t.Order,
			SystemTask = t.SystemTask,
			Toggle = t.Toggle,
			DoOn = t.DoOn,
			NeedsRestart = t.NeedsRestart,
			Selected = true
		};
		foreach (KeyValuePair<string, string> option in t.Options)
		{
			newPcTask.Options[option.Key] = option.Value;
		}
		newPcTask.Set(NewPcState.Pending);
		return newPcTask;
	}

	public static async Task<List<NewPcSimStep>> RunAsync(IReadOnlyList<NewPcTask> plan, IReadOnlyList<NewPcRule> rules, ISet<string> failIds = null)
	{
		List<NewPcTask> list = plan.Select(Clone).ToList();
		HashSet<string> fail = new HashSet<string>((IEnumerable<string>)(((object)failIds) ?? ((object)Array.Empty<string>())), StringComparer.OrdinalIgnoreCase);
		List<NewPcSimStep> steps = new List<NewPcSimStep>();
		HashSet<NewPcTask> ran = new HashSet<NewPcTask>();
		HashSet<string> runNow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		await NewPcRunLogic.RunPlanAsync(list, list, new INewPcExecutor[1]
		{
			new FakeExecutor(fail)
		}, () => false, () => false, new HashSet<string>(StringComparer.OrdinalIgnoreCase), (NewPcTask t, int _, int __) =>
		{
			ran.Add(t);
		}, (NewPcTask t) =>
		{
			steps.Add(new NewPcSimStep
			{
				Task = t,
				Ran = ran.Contains(t),
				RunNow = runNow.Contains(t.Id)
			});
		}, null, CancellationToken.None, rules, (NewPcTask t, IReadOnlyList<NewPcRuleFired> hit) =>
		{
			List<NewPcSimStep> list2 = steps;
			list2[list2.Count - 1].Fired.AddRange(hit);
			foreach (NewPcRuleFired f in hit.Where((NewPcRuleFired newPcRuleFired) => newPcRuleFired.Rule.Action == NewPcRuleAction.RunNext))
			{
				if (!steps.Any((NewPcSimStep s) => string.Equals(s.Task.Id, f.Rule.Target, StringComparison.OrdinalIgnoreCase)))
				{
					runNow.Add(f.Rule.Target);
				}
			}
		}).ConfigureAwait(continueOnCapturedContext: false);
		return steps;
	}
}
