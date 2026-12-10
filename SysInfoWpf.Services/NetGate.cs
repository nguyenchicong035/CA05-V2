using System;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace SysInfoWpf.Services;

public static class NetGate
{
	private static long _hiddenSinceMs = -1L;

	public static async Task WaitUsableAsync(CancellationToken ct, bool essential = false)
	{
		while (NetSchedule.ShouldPause(Online(), essential, HiddenForMs()))
		{
			await Task.Delay(30000, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	private static bool Online()
	{
		try
		{
			return NetworkInterface.GetIsNetworkAvailable();
		}
		catch (Exception)
		{
			return true;
		}
	}

	private static long HiddenForMs()
	{
		bool flag = false;
		try
		{
			Application app = Application.Current;
			if (app != null)
			{
				flag = app.Dispatcher.Invoke(() => app.Windows.Count > 0 && app.Windows.Cast<Window>().All((Window w) => !w.IsVisible || w.WindowState == WindowState.Minimized), DispatcherPriority.Background, CancellationToken.None, TimeSpan.FromSeconds(2L));
			}
		}
		catch (Exception)
		{
			flag = false;
		}
		long tickCount = Environment.TickCount64;
		if (!flag)
		{
			Interlocked.Exchange(ref _hiddenSinceMs, -1L);
			return 0L;
		}
		long num = Interlocked.CompareExchange(ref _hiddenSinceMs, tickCount, -1L);
		if (num >= 0)
		{
			return tickCount - num;
		}
		return 0L;
	}
}
