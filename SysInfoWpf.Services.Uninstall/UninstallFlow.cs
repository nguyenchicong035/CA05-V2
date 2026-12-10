using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.Uninstall;

internal static class UninstallFlow
{
	public static readonly TimeSpan SkipAfter = TimeSpan.FromMinutes(2L);

	public static (string Vi, string En) StopText(RunResult r)
	{
		return r.Stop switch
		{
			RunStop.Cancelled => (Vi: "Đã dừng chờ theo yêu cầu; trình gỡ có thể vẫn đang mở.", En: "Stopped waiting as requested; the uninstaller may still be open."), 
			RunStop.Timeout => (Vi: "Trình gỡ chạy quá lâu, đã dừng chờ.", En: "The uninstaller took too long; stopped waiting."), 
			RunStop.UacDeclined => (Vi: "Bạn đã từ chối quyền quản trị (UAC); chưa gỡ gì.", En: "Administrator permission (UAC) was declined; nothing was removed."), 
			RunStop.StartFailed => (Vi: "Không chạy được trình gỡ: " + r.Detail, En: "Could not run the uninstaller: " + r.Detail), 
			RunStop.Skipped => (Vi: "Đã bỏ qua: đã kết thúc trình gỡ theo yêu cầu.", En: "Skipped: the uninstaller was ended on request."), 
			_ => (Vi: "", En: ""), 
		};
	}

	public static bool ShowSkip(bool running, bool interactive, TimeSpan sinceStart)
	{
		if (running)
		{
			if (!interactive)
			{
				return sinceStart >= SkipAfter;
			}
			return true;
		}
		return false;
	}

	public static bool ScanAfterSkip(bool scanOn, bool stillThere, bool hadDir, bool dirExists)
	{
		if (scanOn)
		{
			if (stillThere)
			{
				if (hadDir)
				{
					return !dirExists;
				}
				return false;
			}
			return true;
		}
		return false;
	}

	public static bool NeedsReboot(int exitCode)
	{
		if (exitCode == 1641 || exitCode == 3010)
		{
			return true;
		}
		return false;
	}

	private static FlowResult Fail((string Vi, string En) t)
	{
		return new FlowResult(UnFlowKind.Failed, Reboot: false, t.Vi, t.En);
	}

	public static async Task<FlowResult> RunAsync((string Exe, string Args)? quiet, (string Exe, string Args)? shown, bool skipSilentMsi, Func<string, string, Task<RunResult>> run, Func<Task<bool>> stillThere, Action needsClicks, CancellationToken ct, int graceTries = 3, int graceMs = 1000)
	{
		if (!quiet.HasValue && !shown.HasValue)
		{
			return Fail((Vi: "Không tìm thấy trình gỡ của phần mềm này — quay lại, tick \"Ép gỡ\" để chỉ dọn tàn dư", En: "This app's uninstaller was not found — go back and tick \"Force uninstall\" to clean leftovers only"));
		}
		((string Exe, string Args)?, bool)[] array = new ((string, string)?, bool)[2]
		{
			(quiet, true),
			(shown, false)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (tuple2, silent) = array[i];
			if (!tuple2.HasValue)
			{
				continue;
			}
			(string, string) valueOrDefault = tuple2.GetValueOrDefault();
			var (text, _) = valueOrDefault;
			if (text == null)
			{
				continue;
			}
			string item = valueOrDefault.Item2;
			if (item == null)
			{
				continue;
			}
			bool msi = Path.GetFileName(text).Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase);
			if ((silent && shown.HasValue) & msi & skipSilentMsi)
			{
				continue;
			}
			if (ct.IsCancellationRequested)
			{
				return Fail(StopText(new RunResult(RunStop.Cancelled, 0)));
			}
			if (!silent)
			{
				needsClicks?.Invoke();
			}
			RunResult r = await run(text, item);
			if (r.Stop == RunStop.Skipped)
			{
				return new FlowResult(UnFlowKind.Skipped, Reboot: false, StopText(r).Vi, StopText(r).En);
			}
			if (r.Stop != RunStop.None)
			{
				return Fail(StopText(r));
			}
			bool still = await stillThere();
			int i2 = 0;
			while ((still & silent) && !msi && i2 < graceTries && !ct.IsCancellationRequested)
			{
				try
				{
					await Task.Delay(graceMs, ct);
				}
				catch (OperationCanceledException)
				{
					break;
				}
				still = await stillThere();
				i2++;
			}
			switch (UninstallLogic.AfterRun(msi, r.ExitCode, still))
			{
			case RunOutcome.Gone:
				return new FlowResult(UnFlowKind.Removed, NeedsReboot(r.ExitCode));
			case RunOutcome.Busy:
				return Fail((Vi: "Đang có một trình cài / gỡ khác chạy — đợi nó xong rồi thử lại", En: "Another install / uninstall is in progress — wait for it to finish, then retry"));
			case RunOutcome.Orphan:
				return new FlowResult(UnFlowKind.Orphan);
			}
		}
		return Fail((Vi: "Trình gỡ đã đóng nhưng phần mềm vẫn còn (có thể đã bấm Huỷ)", En: "The uninstaller closed but the app is still there (maybe cancelled)"));
	}
}
