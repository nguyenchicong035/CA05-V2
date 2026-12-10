using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public sealed class InstallJobSaveQueue
{
	private readonly object _gate = new object();

	private readonly Func<string, Action<InstallJobStore>, InstallJobStore> _update;

	private Task _tail = Task.CompletedTask;

	public InstallJobSaveQueue()
		: this(null)
	{
	}

	public InstallJobSaveQueue(Func<string, Action<InstallJobStore>, InstallJobStore> update)
	{
		_update = update ?? ((Func<string, Action<InstallJobStore>, InstallJobStore>)((string p, Action<InstallJobStore> c) => InstallJobStore.Update(p, c)));
	}

	public Task<InstallJobStore> Enqueue(string path, IReadOnlyList<InstallJob> snapshot)
	{
		List<InstallJob> jobs = (snapshot ?? Array.Empty<InstallJob>()).Where((InstallJob j) => j != null).ToList();
		lock (_gate)
		{
			return (Task<InstallJobStore>)(_tail = _tail.ContinueWith((Task _) =>
			{
				try
				{
					return _update(path, (InstallJobStore d) =>
					{
						foreach (InstallJob item in jobs)
						{
							d.Upsert(item);
						}
					});
				}
				catch (Exception ex)
				{
					Diag.Silent("InstallJobStore.save-queue", ex);
					return (InstallJobStore)null;
				}
			}, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default));
		}
	}

	public bool Flush(TimeSpan timeout)
	{
		Task tail;
		lock (_gate)
		{
			tail = _tail;
		}
		try
		{
			return tail.Wait(timeout);
		}
		catch (Exception)
		{
			return true;
		}
	}
}
