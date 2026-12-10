using System;
using System.Threading;

namespace SysInfoWpf.Services;

public static class PrinterServiceControl
{
	public sealed class Ops
	{
		public Func<string> ReadState;

		public Func<uint> InvokeStop;

		public Func<uint> InvokeStart;

		public Action<int> Sleep = (int ms) =>
		{
			Thread.Sleep(ms);
		};

		public Action<int, bool> Tick;

		public int PollMs = 500;
	}

	public const string NotFound = "NotFound";

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static bool IsRunning(string state)
	{
		return string.Equals((state ?? "").Trim(), "Running", StringComparison.OrdinalIgnoreCase);
	}

	public static bool IsStopped(string state)
	{
		return string.Equals((state ?? "").Trim(), "Stopped", StringComparison.OrdinalIgnoreCase);
	}

	public static bool IsNotFound(string state)
	{
		return string.Equals((state ?? "").Trim(), "NotFound", StringComparison.OrdinalIgnoreCase);
	}

	public static string ControlMessage(uint rc, bool stopping)
	{
		switch (rc)
		{
		case 0u:
			if (!stopping)
			{
				return L("Khởi động thành công.", "Started successfully.");
			}
			return L("Dừng thành công.", "Stopped successfully.");
		case 2u:
			return L("Từ chối truy cập — cần quyền admin. Bấm nút “Khởi động lại với quyền Admin”.", "Access denied — admin rights needed. Click “Restart as Admin”.");
		case 3u:
			if (!stopping)
			{
				return L("Không khởi động được: còn dịch vụ phụ thuộc đang chạy.", "Could not start: dependent services are still running.");
			}
			return L("Không dừng được: còn dịch vụ phụ thuộc đang chạy.", "Could not stop: dependent services are still running.");
		case 5u:
			return L("Dịch vụ không nhận lệnh lúc này (đang chuyển trạng thái) — thử lại sau vài giây.", "The service is not accepting commands right now (changing state) — try again in a few seconds.");
		case 6u:
			return L("Dịch vụ không hoạt động.", "The service is not active.");
		case 10u:
			return L("Dịch vụ đã ở trạng thái đó rồi.", "The service is already in that state.");
		default:
			if (!stopping)
			{
				return L($"Không khởi động được dịch vụ (mã {rc}).", $"Could not start the service (code {rc}).");
			}
			return L($"Không dừng được dịch vụ (mã {rc}).", $"Could not stop the service (code {rc}).");
		}
	}

	public static bool WaitFor(Ops ops, Func<string, bool> reached, int timeoutSeconds, bool stopping)
	{
		int num = Math.Max(1, ops.PollMs);
		int num2 = Math.Max(1, timeoutSeconds * 1000 / num);
		for (int i = 1; i <= num2; i++)
		{
			ops.Sleep?.Invoke(num);
			int arg = i * num / 1000;
			if (i * num % 1000 == 0)
			{
				ops.Tick?.Invoke(arg, stopping);
			}
			if (reached(ops.ReadState?.Invoke()))
			{
				return true;
			}
		}
		return false;
	}

	public static Tuple<bool, string> Start(string name, Ops ops, int timeoutSeconds = 30)
	{
		try
		{
			string state = ops.ReadState?.Invoke();
			if (IsRunning(state))
			{
				return Tuple.Create(item1: true, L("Dịch vụ " + name + " đang chạy.", "Service " + name + " is running."));
			}
			if (IsNotFound(state))
			{
				return Tuple.Create(item1: false, L("Không tìm thấy dịch vụ " + name + ".", "Service " + name + " not found."));
			}
			uint num = ops.InvokeStart();
			if (num != 0 && num != 10)
			{
				return Tuple.Create(item1: false, ControlMessage(num, stopping: false));
			}
			if (WaitFor(ops, IsRunning, timeoutSeconds, stopping: false))
			{
				return Tuple.Create(item1: true, L("Đã khởi động dịch vụ " + name + ".", "Started service " + name + "."));
			}
			return Tuple.Create(item1: false, L($"Dịch vụ {name} chưa chạy sau {timeoutSeconds} giây chờ.", $"Service {name} is not running after waiting {timeoutSeconds} seconds."));
		}
		catch (Exception ex)
		{
			return Tuple.Create(item1: false, L("Lỗi khởi động dịch vụ " + name + ": " + ex.Message, "Error starting service " + name + ": " + ex.Message));
		}
	}

	public static Tuple<bool, string> Stop(string name, Ops ops, int timeoutSeconds = 30)
	{
		try
		{
			string state = ops.ReadState?.Invoke();
			if (IsNotFound(state))
			{
				return Tuple.Create(item1: false, L("Không tìm thấy dịch vụ " + name + ".", "Service " + name + " not found."));
			}
			if (IsStopped(state))
			{
				return Tuple.Create(item1: true, L("Dịch vụ " + name + " đã dừng.", "Service " + name + " is already stopped."));
			}
			uint num = ops.InvokeStop();
			if (num != 0 && num != 6)
			{
				return Tuple.Create(item1: false, ControlMessage(num, stopping: true));
			}
			if (WaitFor(ops, IsStopped, timeoutSeconds, stopping: true))
			{
				return Tuple.Create(item1: true, L("Đã dừng dịch vụ " + name + ".", "Stopped service " + name + "."));
			}
			return Tuple.Create(item1: false, L($"Dịch vụ {name} chưa dừng sau {timeoutSeconds} giây chờ.", $"Service {name} has not stopped after waiting {timeoutSeconds} seconds."));
		}
		catch (Exception ex)
		{
			return Tuple.Create(item1: false, L("Lỗi dừng dịch vụ " + name + ": " + ex.Message, "Error stopping service " + name + ": " + ex.Message));
		}
	}

	public static Tuple<bool, string> Restart(string name, Ops ops, int timeoutSeconds = 30)
	{
		Tuple<bool, string> tuple = Stop(name, ops, timeoutSeconds);
		if (tuple.Item1)
		{
			return Start(name, ops, timeoutSeconds);
		}
		if (IsNotFound(ops.ReadState?.Invoke()))
		{
			return tuple;
		}
		Tuple<bool, string> tuple2 = Start(name, ops, timeoutSeconds);
		return Tuple.Create(item1: false, tuple.Item2 + " " + (tuple2.Item1 ? L("Dịch vụ " + name + " vẫn đang chạy (chưa khởi động lại được).", "Service " + name + " is still running (not restarted).") : tuple2.Item2));
	}

	public static Tuple<bool, string> StopOrRecover(string name, Ops ops, int timeoutSeconds = 30)
	{
		Tuple<bool, string> tuple = Stop(name, ops, timeoutSeconds);
		if (tuple.Item1 || IsNotFound(ops.ReadState?.Invoke()))
		{
			return tuple;
		}
		Tuple<bool, string> tuple2 = Start(name, ops, timeoutSeconds);
		return Tuple.Create(item1: false, tuple.Item2 + (tuple2.Item1 ? "" : (" " + tuple2.Item2)));
	}
}
