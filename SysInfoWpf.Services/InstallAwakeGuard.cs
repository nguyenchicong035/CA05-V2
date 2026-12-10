using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace SysInfoWpf.Services;

public static class InstallAwakeGuard
{
	private const uint ES_CONTINUOUS = 2147483648u;

	private const uint ES_SYSTEM_REQUIRED = 1u;

	private const uint ES_DISPLAY_REQUIRED = 2u;

	private static readonly object Gate = new object();

	private static Thread _thread;

	private static ManualResetEventSlim _stop;

	public static bool Active
	{
		get
		{
			lock (Gate)
			{
				return _thread != null;
			}
		}
	}

	[DllImport("kernel32.dll")]
	private static extern uint SetThreadExecutionState(uint esFlags);

	public static void Set(bool on)
	{
		lock (Gate)
		{
			if (on == (_thread != null))
			{
				return;
			}
			if (on)
			{
				ManualResetEventSlim stop = (_stop = new ManualResetEventSlim(initialState: false));
				_thread = new Thread(() =>
				{
					try
					{
						SetThreadExecutionState(2147483651u);
						stop.Wait();
					}
					catch (Exception ex2)
					{
						Diag.Silent("InstallAwake.thread", ex2);
					}
					finally
					{
						try
						{
							SetThreadExecutionState(2147483648u);
						}
						catch
						{
						}
					}
				})
				{
					IsBackground = true,
					Name = "CA05-InstallKeepAwake"
				};
				_thread.Start();
				return;
			}
			Thread thread = _thread;
			ManualResetEventSlim stop2 = _stop;
			_thread = null;
			_stop = null;
			try
			{
				stop2?.Set();
				thread?.Join(1000);
				stop2?.Dispose();
			}
			catch (Exception ex)
			{
				Diag.Silent("InstallAwake.stop", ex);
			}
		}
	}
}
