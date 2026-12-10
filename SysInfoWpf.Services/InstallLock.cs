using System;
using System.Threading;

namespace SysInfoWpf.Services;

public sealed class InstallLock : IDisposable
{
	public const string DefaultName = "Global\\CA05_InstallLock";

	private readonly Mutex _mutex;

	private int _released;

	private InstallLock(Mutex m)
	{
		_mutex = m;
	}

	public static InstallLock Acquire(TimeSpan timeout)
	{
		return Take("Global\\CA05_InstallLock", timeout);
	}

	public static InstallLock TryAcquire()
	{
		return Take("Global\\CA05_InstallLock", TimeSpan.Zero);
	}

	internal static InstallLock Take(string name, TimeSpan timeout)
	{
		Mutex mutex;
		try
		{
			mutex = new Mutex(initiallyOwned: false, name);
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallLock.create", ex);
			return null;
		}
		bool flag;
		try
		{
			flag = mutex.WaitOne((timeout < TimeSpan.Zero) ? TimeSpan.Zero : timeout);
		}
		catch (AbandonedMutexException)
		{
			flag = true;
		}
		catch (Exception ex3)
		{
			Diag.Silent("InstallLock.wait", ex3);
			flag = false;
		}
		if (flag)
		{
			return new InstallLock(mutex);
		}
		mutex.Dispose();
		return null;
	}

	public void Dispose()
	{
		if (Interlocked.Exchange(ref _released, 1) != 0)
		{
			return;
		}
		try
		{
			_mutex.ReleaseMutex();
		}
		catch (ApplicationException ex)
		{
			Diag.Silent("InstallLock.release", ex);
		}
		finally
		{
			_mutex.Dispose();
		}
	}
}
