using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.SoftwareCenter;

public sealed class SoftwareInstallQueue
{
	private sealed class InlineProgress : IProgress<SoftwareInstallProgress>
	{
		private readonly Action<SoftwareInstallProgress> _a;

		public InlineProgress(Action<SoftwareInstallProgress> a)
		{
			_a = a;
		}

		public void Report(SoftwareInstallProgress v)
		{
			if (v != null)
			{
				_a(v);
			}
		}
	}

	private readonly ISoftwareInstaller _installer;

	private readonly ISoftwareDetector _detector;

	private readonly Func<SoftwareQueueItem, string> _workDir;

	private readonly string _portableRoot;

	private readonly List<SoftwareQueueItem> _items = new List<SoftwareQueueItem>();

	private readonly object _lock = new object();

	private bool _running;

	public int VerifyAttempts { get; set; } = 3;

	public TimeSpan VerifyRetryDelay { get; set; } = TimeSpan.FromSeconds(3L);

	public IReadOnlyList<SoftwareQueueItem> Items
	{
		get
		{
			lock (_lock)
			{
				return _items.ToList();
			}
		}
	}

	public bool IsRunning
	{
		get
		{
			lock (_lock)
			{
				return _running;
			}
		}
	}

	public event Action<SoftwareQueueItem> Changed;

	public SoftwareInstallQueue(ISoftwareInstaller installer, Func<SoftwareQueueItem, string> workDir, string portableRoot, ISoftwareDetector detector = null)
	{
		_installer = installer;
		_workDir = workDir;
		_portableRoot = portableRoot ?? "";
		_detector = detector;
	}

	public SoftwareQueueItem Add(PackageView v)
	{
		if (v == null || !v.CanQueue || !SoftwareCenterPlanner.IsAutoAction(v.Package.Action))
		{
			return null;
		}
		lock (_lock)
		{
			if (_items.Any((SoftwareQueueItem x) =>
			{
				bool flag = x.Slug == v.Package.Slug;
				if (flag)
				{
					QueueState state = x.State;
					bool flag2 = (uint)state <= 1u;
					flag = flag2;
				}
				return flag;
			}))
			{
				return null;
			}
			SoftwareQueueItem softwareQueueItem = new SoftwareQueueItem
			{
				View = v
			};
			_items.Add(softwareQueueItem);
			return softwareQueueItem;
		}
	}

	private void Report(SoftwareQueueItem it)
	{
		Changed?.Invoke(it);
	}

	public void Cancel(SoftwareQueueItem it)
	{
		if (it.CanCancel)
		{
			it.Cts.Cancel();
			if (it.State == QueueState.Pending)
			{
				it.LocalError = SoftwareInstallError.UserCancelled;
				it.State = QueueState.Cancelled;
				Report(it);
			}
		}
	}

	public void CancelAll()
	{
		foreach (SoftwareQueueItem item in Items)
		{
			Cancel(item);
		}
	}

	public bool Retry(SoftwareQueueItem it)
	{
		if (!it.CanRetry || IsRunningItem(it))
		{
			return false;
		}
		it.Cts.Dispose();
		it.Cts = new CancellationTokenSource();
		it.Result = null;
		it.LocalError = SoftwareInstallError.None;
		it.BytesDone = (it.BytesTotal = null);
		it.DetailVi = (it.DetailEn = "");
		it.Stage = SoftwareInstallStage.Queued;
		it.State = QueueState.Pending;
		Report(it);
		return true;
	}

	private bool IsRunningItem(SoftwareQueueItem it)
	{
		return it.State == QueueState.Running;
	}

	public static QueueState Classify(SoftwareInstallResult r, bool cancelledByUs)
	{
		if (cancelledByUs || (r != null && r.Error == SoftwareInstallError.UserCancelled))
		{
			return QueueState.Cancelled;
		}
		if (r == null)
		{
			return QueueState.Failed;
		}
		switch (r.Error)
		{
		case SoftwareInstallError.None:
		case SoftwareInstallError.RebootRequired:
			return QueueState.Done;
		case SoftwareInstallError.NotDetectedAfterInstall:
			return QueueState.Warning;
		default:
			return QueueState.Failed;
		}
	}

	public async Task RunAsync(CancellationToken stop = default(CancellationToken))
	{
		lock (_lock)
		{
			if (_running)
			{
				return;
			}
			_running = true;
		}
		using (stop.Register(CancelAll))
		{
			_ = 1;
			try
			{
				if (stop.IsCancellationRequested)
				{
					return;
				}
				while (true)
				{
					SoftwareQueueItem it;
					lock (_lock)
					{
						it = _items.FirstOrDefault((SoftwareQueueItem x) => x.State == QueueState.Pending);
					}
					if (it == null)
					{
						break;
					}
					it.State = QueueState.Running;
					Report(it);
					CancellationToken ct = it.Cts.Token;
					SoftwareInstallResult r = null;
					try
					{
						PackageView view = it.View;
						if (!SoftwareCenterPlanner.IsAutoAction(view.Package.Action) || view.Chosen == null || view.Chosen.Invalid.Length > 0)
						{
							r = new SoftwareInstallResult
							{
								Error = SoftwareInstallError.NotAllowedByAction
							};
						}
						else
						{
							ct.ThrowIfCancellationRequested();
							SoftwareInstallRequest request = new SoftwareInstallRequest
							{
								Package = view.Package,
								Version = view.Chosen,
								WorkDir = _workDir(it),
								PortableRoot = _portableRoot,
								UserConsented = true
							};
							InlineProgress progress = new InlineProgress((SoftwareInstallProgress p) =>
							{
								it.Stage = p.Stage;
								it.BytesDone = p.BytesDone;
								it.BytesTotal = p.BytesTotal;
								it.DetailVi = p.DetailVi ?? "";
								it.DetailEn = p.DetailEn ?? "";
								Report(it);
							});
							r = await _installer.InstallAsync(request, progress, ct).ConfigureAwait(continueOnCapturedContext: true);
							if (NeedsVerify(r))
							{
								await VerifyAsync(it, r, ct).ConfigureAwait(continueOnCapturedContext: true);
							}
						}
					}
					catch (OperationCanceledException)
					{
						it.LocalError = SoftwareInstallError.UserCancelled;
					}
					catch (Exception ex2)
					{
						it.LocalError = SoftwareInstallError.Unknown;
						Diag.Log("InstallQueue", "Warn", "install item", ex2);
						it.DetailVi = UserErrorText.Describe(ex2, en: false);
						it.DetailEn = UserErrorText.Describe(ex2, en: true);
					}
					it.Result = r;
					ref QueueState state = ref it.State;
					QueueState queueState;
					if (r == null)
					{
						queueState = ((it.LocalError == SoftwareInstallError.UserCancelled) ? QueueState.Cancelled : QueueState.Failed);
					}
					else
					{
						queueState = Classify(r, ct.IsCancellationRequested && r.Error != SoftwareInstallError.None);
					}
					state = queueState;
					Report(it);
				}
			}
			finally
			{
				lock (_lock)
				{
					_running = false;
				}
			}
		}
	}

	private bool NeedsVerify(SoftwareInstallResult r)
	{
		if (_detector != null && r != null && r.Error == SoftwareInstallError.None && !r.RebootRequired && string.IsNullOrEmpty(r.InstalledPath))
		{
			return string.IsNullOrEmpty(r.DownloadedPath);
		}
		return false;
	}

	private async Task VerifyAsync(SoftwareQueueItem it, SoftwareInstallResult r, CancellationToken ct)
	{
		it.Stage = SoftwareInstallStage.VerifyingInstall;
		it.DetailVi = "Đang xác minh phần mềm đã có trên máy";
		it.DetailEn = "Verifying the app is on this PC";
		Report(it);
		PackageView v = it.View;
		SoftwareDetectResult softwareDetectResult = null;
		for (int i = 0; i < Math.Max(1, VerifyAttempts); i++)
		{
			if (i > 0)
			{
				await Task.Delay(VerifyRetryDelay, ct).ConfigureAwait(continueOnCapturedContext: true);
			}
			try
			{
				softwareDetectResult = await Task.Run(() => _detector.Detect(v.Package, v.Chosen)).ConfigureAwait(continueOnCapturedContext: true);
			}
			catch (Exception ex)
			{
				softwareDetectResult = new SoftwareDetectResult
				{
					TechLine = ex.GetType().Name + ": " + ex.Message
				};
			}
			if (softwareDetectResult == null || softwareDetectResult.State != SoftwareInstallState.NotInstalled)
			{
				break;
			}
		}
		r.TechLog = r.TechLog + "verify: " + (softwareDetectResult?.State.ToString() ?? "-") + " " + softwareDetectResult?.TechLine + Environment.NewLine;
		if (softwareDetectResult != null && softwareDetectResult.State == SoftwareInstallState.NotInstalled)
		{
			r.Error = SoftwareInstallError.NotDetectedAfterInstall;
		}
	}
}
