using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public sealed class DownloadFirstPlan
{
	public readonly record struct StepResult(FlowStatus Status, string Vi = "", string En = "");

	public readonly List<FlowItem> Items = new List<FlowItem>();

	public const int DefaultMaxParallel = 3;

	public FlowPhase Phase { get; private set; }

	public int DownloadTotal => Enumerable.Count(Items, (FlowItem i) => i.Kind == FlowKind.Direct);

	public int DownloadDone => Enumerable.Count(Items, (FlowItem i) =>
	{
		bool flag = i.Kind == FlowKind.Direct;
		if (flag)
		{
			FlowStatus status = i.Status;
			bool flag2 = (uint)status <= 1u;
			flag = !flag2;
		}
		return flag;
	});

	public int DownloadFailed => Enumerable.Count(Items, (FlowItem i) => i.Status == FlowStatus.DownloadFailed);

	public int InstallTotal => Enumerable.Count(Items, (FlowItem i) =>
	{
		FlowStatus status = i.Status;
		return (status != FlowStatus.DownloadFailed && status != FlowStatus.Cancelled) || 1 == 0 || i.Stopped;
	});

	public int InstallDone => Enumerable.Count(Items, (FlowItem i) =>
	{
		FlowStatus status = i.Status;
		return (uint)(status - 5) <= 1u;
	});

	public int InstallProcessed => Enumerable.Count(Items, (FlowItem i) =>
	{
		FlowStatus status = i.Status;
		return (uint)(status - 5) <= 2u || i.Stopped;
	});

	public int PendingInstall => Enumerable.Count(Items, (FlowItem i) =>
	{
		FlowStatus status = i.Status;
		return (status == FlowStatus.Waiting || status == FlowStatus.Downloaded) ? true : false;
	});

	public int Installed => Enumerable.Count(Items, (FlowItem i) => i.Status == FlowStatus.Installed);

	public int AlreadyPresent => Enumerable.Count(Items, (FlowItem i) => i.Status == FlowStatus.AlreadyPresent);

	public int InstallFailed => Enumerable.Count(Items, (FlowItem i) => i.Status == FlowStatus.InstallFailed);

	public int Stopped => Enumerable.Count(Items, (FlowItem i) => i.Status == FlowStatus.Cancelled && i.Stopped);

	public FlowItem Add(string id, string name, FlowKind kind)
	{
		FlowItem flowItem = new FlowItem
		{
			Id = (id ?? ""),
			Name = (name ?? ""),
			Kind = kind
		};
		Items.Add(flowItem);
		if (Phase == FlowPhase.Done)
		{
			Phase = FlowPhase.Installing;
		}
		return flowItem;
	}

	public FlowItem Find(string id)
	{
		return Items.FirstOrDefault((FlowItem i) => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase));
	}

	public FlowItem NextDownload()
	{
		if (Phase == FlowPhase.Downloading)
		{
			return Items.FirstOrDefault((FlowItem i) => i.Kind == FlowKind.Direct && i.Status == FlowStatus.Waiting);
		}
		return null;
	}

	public FlowItem NextInstall()
	{
		if (Phase == FlowPhase.Installing)
		{
			return Items.FirstOrDefault((FlowItem i) =>
			{
				FlowStatus status = i.Status;
				return (status == FlowStatus.Waiting || status == FlowStatus.Downloaded) ? true : false;
			});
		}
		return null;
	}

	public void Set(FlowItem it, FlowStatus s, string vi = "", string en = "")
	{
		if (it != null)
		{
			it.Status = s;
			it.ReasonVi = vi ?? "";
			it.ReasonEn = en ?? "";
			it.Stopped = false;
			if (Phase == FlowPhase.Downloading && NextDownload() == null && !Items.Any((FlowItem i) => i.Status == FlowStatus.Downloading))
			{
				Phase = FlowPhase.Installing;
			}
			if (Phase == FlowPhase.Installing && NextInstall() == null && !Items.Any((FlowItem i) => i.Status == FlowStatus.Installing))
			{
				Phase = FlowPhase.Done;
			}
		}
	}

	public void MarkStopped(FlowItem it, string vi, string en)
	{
		if (it != null)
		{
			Set(it, FlowStatus.Cancelled, vi, en);
			it.Stopped = true;
		}
	}

	public bool Covers(IEnumerable<string> activeIds)
	{
		return activeIds?.All((string id) => Find(id) != null) ?? true;
	}

	public void Start()
	{
		if (NextDownload() == null)
		{
			Phase = FlowPhase.Installing;
			if (NextInstall() == null)
			{
				Phase = FlowPhase.Done;
			}
		}
	}

	public void CancelRest(string vi, string en)
	{
		foreach (FlowItem item in Items.Where((FlowItem i) => !i.Finished))
		{
			item.Status = FlowStatus.Cancelled;
			item.ReasonVi = vi;
			item.ReasonEn = en;
		}
		Phase = FlowPhase.Done;
	}

	public (string Vi, string En) InstallLine(int waiting)
	{
		int installDone = InstallDone;
		int installTotal = InstallTotal;
		int installFailed = InstallFailed;
		int stopped = Stopped;
		string text = $"Đã cài {installDone}/{installTotal}";
		string text2 = $"Installed {installDone}/{installTotal}";
		if (installFailed > 0)
		{
			text += $" · {installFailed} lỗi";
			text2 += $" · {installFailed} failed";
		}
		if (stopped > 0)
		{
			text += $" · {stopped} đã dừng";
			text2 += $" · {stopped} stopped";
		}
		text += $" · {Math.Max(0, waiting)} đang chờ";
		text2 += $" · {Math.Max(0, waiting)} waiting";
		return (Vi: text, En: text2);
	}

	public static (string Vi, string En) DownloadPhaseText(int done, int total, int failed, int batch, bool cardHint = false)
	{
		string text = $"Đang tải trước {done}/{total} gói tải thẳng";
		string text2 = $"Pre-downloading {done}/{total} direct packages";
		if (failed > 0)
		{
			text += (cardHint ? $" · {failed} tải lỗi (xem thẻ đỏ)" : $" · {failed} tải lỗi");
			text2 += (cardHint ? $" · {failed} download failed (see red card)" : $" · {failed} download failed");
		}
		text += $" · sau đó cài lần lượt {batch} gói";
		text2 += $" · then installing {batch} apps one by one";
		return (Vi: text, En: text2);
	}

	public (string Vi, string En) Headline()
	{
		if (Phase == FlowPhase.Downloading)
		{
			return DownloadPhaseText(DownloadDone, DownloadTotal, DownloadFailed, Items.Count);
		}
		if (Phase == FlowPhase.Installing)
		{
			return (Vi: $"Cài đặt {InstallProcessed}/{InstallTotal}", En: $"Installing {InstallProcessed}/{InstallTotal}");
		}
		return Summary();
	}

	public (string Vi, string En) Summary()
	{
		List<string> list = new List<string> { $"Đã cài {Installed}" };
		List<string> list2 = new List<string> { $"Installed {Installed}" };
		if (AlreadyPresent > 0)
		{
			list.Add($"Đã có {AlreadyPresent}");
			list2.Add($"Already present {AlreadyPresent}");
		}
		if (DownloadFailed > 0)
		{
			list.Add($"Tải lỗi {DownloadFailed}");
			list2.Add($"Download failed {DownloadFailed}");
		}
		if (InstallFailed > 0)
		{
			list.Add($"Cài lỗi {InstallFailed}");
			list2.Add($"Install failed {InstallFailed}");
		}
		if (Stopped > 0)
		{
			list.Add($"Đã dừng {Stopped}");
			list2.Add($"Stopped {Stopped}");
		}
		return (Vi: string.Join(" · ", list), En: string.Join(" · ", list2));
	}

	public static async Task DownloadAllAsync(DownloadFirstPlan plan, Func<FlowItem, CancellationToken, Task<StepResult>> download, Action<FlowItem> changed, CancellationToken ct, int maxParallel = 3)
	{
		plan.Start();
		maxParallel = Math.Max(1, maxParallel);
		List<Task<(FlowItem It, StepResult R, bool Cancelled)>> running = new List<Task<(FlowItem, StepResult, bool)>>();
		while (true)
		{
			FlowItem flowItem;
			if (!ct.IsCancellationRequested && running.Count < maxParallel && (flowItem = plan.NextDownload()) != null)
			{
				plan.Set(flowItem, FlowStatus.Downloading);
				changed?.Invoke(flowItem);
				running.Add(One(flowItem));
				continue;
			}
			if (running.Count == 0)
			{
				break;
			}
			Task<(FlowItem, StepResult, bool)> task = await Task.WhenAny(running).ConfigureAwait(continueOnCapturedContext: true);
			running.Remove(task);
			(FlowItem, StepResult, bool) tuple = await task.ConfigureAwait(continueOnCapturedContext: true);
			var (flowItem2, stepResult, _) = tuple;
			if (tuple.Item3)
			{
				changed?.Invoke(flowItem2);
			}
			else if (flowItem2.Status == FlowStatus.Downloading)
			{
				FlowItem it = flowItem2;
				FlowStatus status = stepResult.Status;
				bool flag = (((uint)(status - 2) <= 1u || status == FlowStatus.Cancelled) ? true : false);
				plan.Set(it, flag ? stepResult.Status : FlowStatus.DownloadFailed, stepResult.Vi, stepResult.En);
				changed?.Invoke(flowItem2);
			}
		}
		if (ct.IsCancellationRequested)
		{
			plan.CancelRest("Đã dừng theo yêu cầu", "Stopped on request");
		}
		async Task<(FlowItem, StepResult, bool)> One(FlowItem flowItem3)
		{
			try
			{
				return (flowItem3, await download(flowItem3, ct).ConfigureAwait(continueOnCapturedContext: true), false);
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				return (flowItem3, default, true);
			}
			catch (Exception ex2)
			{
				Diag.Log("InstallFlow", "Warn", "download step", ex2);
				return (flowItem3, new StepResult(FlowStatus.DownloadFailed, "Lỗi khi tải: " + UserErrorText.Describe(ex2, en: false), "Download error: " + UserErrorText.Describe(ex2, en: true)), false);
			}
		}
	}

	public static async Task RunAsync(DownloadFirstPlan plan, Func<FlowItem, CancellationToken, Task<StepResult>> download, Func<FlowItem, CancellationToken, Task<StepResult>> install, Action<FlowItem> changed, CancellationToken ct)
	{
		await DownloadAllAsync(plan, download, changed, ct).ConfigureAwait(continueOnCapturedContext: true);
		while (true)
		{
			FlowItem flowItem;
			FlowItem it = (flowItem = plan.NextInstall());
			if (flowItem != null)
			{
				if (ct.IsCancellationRequested)
				{
					plan.CancelRest("Đã dừng theo yêu cầu", "Stopped on request");
					break;
				}
				plan.Set(it, FlowStatus.Installing);
				changed?.Invoke(it);
				StepResult stepResult;
				try
				{
					stepResult = await install(it, ct).ConfigureAwait(continueOnCapturedContext: true);
				}
				catch (OperationCanceledException) when (ct.IsCancellationRequested)
				{
					plan.CancelRest("Đã dừng theo yêu cầu", "Stopped on request");
					changed?.Invoke(it);
					break;
				}
				catch (Exception ex2)
				{
					Diag.Log("InstallFlow", "Warn", "install step", ex2);
					stepResult = new StepResult(FlowStatus.InstallFailed, "Lỗi khi cài: " + UserErrorText.Describe(ex2, en: false), "Install error: " + UserErrorText.Describe(ex2, en: true));
				}
				flowItem = it;
				FlowStatus status = stepResult.Status;
				bool flag = (uint)(status - 5) <= 1u;
				plan.Set(flowItem, flag ? stepResult.Status : FlowStatus.InstallFailed, stepResult.Vi, stepResult.En);
				changed?.Invoke(it);
				continue;
			}
			break;
		}
	}
}
