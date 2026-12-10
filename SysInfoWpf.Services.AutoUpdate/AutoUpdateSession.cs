using System;
using System.Collections.Generic;
using System.Linq;
using SysInfoWpf.Services.SoftwareCenter.Install;

namespace SysInfoWpf.Services.AutoUpdate;

public static class AutoUpdateSession
{
	public const int MinBatteryPercent = 30;

	public const int RestoreMinApps = 3;

	public static readonly TimeSpan RestoreRecent = TimeSpan.FromHours(24);

	private static (string Vi, string En) Bi(string vi, string en)
	{
		return (Vi: vi, En: en);
	}

	public static bool ManualSessionRunning(InstallJobStore store, Func<int, bool> pidAlive, DateTime nowUtc, int myPid)
	{
		if (store == null)
		{
			return false;
		}
		return store.Jobs?.Any((InstallJob j) => j.Source != "auto" && (InstallJobStore.IsRunning(j.State) || j.State == JobState.Queued) && j.Pid > 0 && j.Pid != myPid && pidAlive(j.Pid) && nowUtc - j.HeartbeatUtc <= InstallJobStore.HeartbeatStale) == true;
	}

	public static bool AutoJobRunning(InstallJobStore store, string wingetId, Func<int, bool> pidAlive, DateTime nowUtc, int myPid)
	{
		if (!string.IsNullOrEmpty(wingetId))
		{
			if (store == null)
			{
				return false;
			}
			return store.Jobs?.Any((InstallJob j) => j.Source == "auto" && InstallJobStore.IsRunning(j.State) && string.Equals(j.WingetId, wingetId, StringComparison.OrdinalIgnoreCase) && j.Pid > 0 && j.Pid != myPid && pidAlive(j.Pid) && nowUtc - j.HeartbeatUtc <= InstallJobStore.HeartbeatStale) == true;
		}
		return false;
	}

	public static GateResult Check(GateInput i)
	{
		if (i.ManualSessionRunning)
		{
			return R(GateMode.Defer, Bi("Hoãn: đang có phiên cài phần mềm do bạn chạy trong CA05.", "Postponed: you are installing software in CA05 right now."));
		}
		if (i.Metered)
		{
			return R(GateMode.Defer, Bi("Hoãn: mạng đang dùng là mạng tính phí theo dung lượng.", "Postponed: the current network is metered."));
		}
		if (i.OnBattery)
		{
			int? batteryPercent = i.BatteryPercent;
			if (batteryPercent.HasValue)
			{
				int valueOrDefault = batteryPercent.GetValueOrDefault();
				if (valueOrDefault < 30)
				{
					return R(GateMode.Defer, Bi($"Hoãn: pin còn {valueOrDefault}% (dưới {30}%).", $"Postponed: battery at {valueOrDefault}% (below {30}%)."));
				}
			}
		}
		if (i.OnBattery && !i.AllowOnBattery)
		{
			return R(GateMode.Defer, Bi("Hoãn: máy đang chạy bằng pin, chưa cắm sạc.", "Postponed: the PC is on battery power."));
		}
		if (i.PendingReboot)
		{
			return R(GateMode.ScanOnly, Bi("Windows đang chờ khởi động lại: chỉ kiểm tra bản mới, không cài.", "Windows is waiting for a restart: checked for updates only, nothing installed."));
		}
		return R(GateMode.Run, Bi("", ""));
		static GateResult R(GateMode m, (string Vi, string En) t)
		{
			GateResult gateResult = new GateResult
			{
				Mode = m
			};
			(gateResult.Vi, gateResult.En) = t;
			return gateResult;
		}
	}

	public static RestoreOutcome? Plan(RestorePointMode mode, int installCount, bool protectionOn)
	{
		if (installCount <= 0)
		{
			return RestoreOutcome.NotNeeded;
		}
		switch (mode)
		{
		case RestorePointMode.Never:
			return RestoreOutcome.SkippedByMode;
		case RestorePointMode.AskEachTime:
			return RestoreOutcome.SkippedAskMode;
		default:
			if (installCount < 3)
			{
				return RestoreOutcome.NotNeeded;
			}
			if (!protectionOn)
			{
				return RestoreOutcome.ProtectionOff;
			}
			return null;
		}
	}

	public static RestoreOutcome Verify(IReadOnlyCollection<RestorePointInfo> before, IReadOnlyCollection<RestorePointInfo> after, DateTime nowUtc)
	{
		long maxBefore = ((before != null && before.Count > 0) ? before.Max((RestorePointInfo p) => p.Sequence) : long.MinValue);
		if (after != null && after.Any((RestorePointInfo p) => p.Sequence > maxBefore))
		{
			return RestoreOutcome.Created;
		}
		if (!(after ?? Array.Empty<RestorePointInfo>()).Concat(before ?? Array.Empty<RestorePointInfo>()).Any((RestorePointInfo p) => p.CreatedUtc <= nowUtc.AddMinutes(5.0) && nowUtc - p.CreatedUtc < RestoreRecent))
		{
			return RestoreOutcome.Failed;
		}
		return RestoreOutcome.ExistingRecent;
	}

	public static (string Vi, string En) RestoreText(RestoreOutcome o)
	{
		return o switch
		{
			RestoreOutcome.Created => Bi("Đã tạo điểm khôi phục trước khi cập nhật (đã kiểm chứng).", "Created a restore point before updating (verified)."), 
			RestoreOutcome.ExistingRecent => Bi("Không tạo điểm mới: Windows đã có điểm khôi phục trong 24 giờ qua (vẫn có lưới an toàn).", "No new restore point: Windows already has one from the last 24 hours (still a safety net)."), 
			RestoreOutcome.Failed => Bi("Không tạo được điểm khôi phục.", "Could not create a restore point."), 
			RestoreOutcome.ProtectionOff => Bi("Không tạo điểm khôi phục: System Protection của ổ hệ thống đang tắt.", "No restore point: System Protection is off for the system drive."), 
			RestoreOutcome.SkippedAskMode => Bi("Không tạo điểm khôi phục: chế độ \"Hỏi mỗi lần\" không hỏi được khi chạy nền.", "No restore point: \"Ask each time\" cannot ask during a background run."), 
			RestoreOutcome.SkippedByMode => Bi("Không tạo điểm khôi phục (đã tắt trong Cài đặt).", "No restore point (turned off in Settings)."), 
			_ => Bi("", ""), 
		};
	}

	public static bool IsTaskNotFound(int hresult)
	{
		if ((uint)(hresult - -2147024894) <= 1u)
		{
			return true;
		}
		return false;
	}

	public static bool CanStartItem(DateTime processStartUtc, DateTime nowUtc, TimeSpan budget, TimeSpan reserve)
	{
		return nowUtc - processStartUtc + reserve < budget;
	}

	public static (string Vi, string En) ItemText(ItemOutcome o)
	{
		return o switch
		{
			ItemOutcome.Updated => Bi("Đã cập nhật", "Updated"), 
			ItemOutcome.UpdatedNeedsReboot => Bi("Đã cập nhật · cần khởi động lại máy", "Updated · restart the PC"), 
			ItemOutcome.Unverified => Bi("Đã chạy trình cài nhưng chưa thấy bản mới trên máy", "The installer ran, but the new version is not on this PC yet"), 
			ItemOutcome.PendingApproval => Bi("Chờ bạn duyệt", "Waiting for your approval"), 
			ItemOutcome.SkippedRunning => Bi("Đang mở — bỏ qua", "Open — skipped"), 
			ItemOutcome.SkippedScanOnly => Bi("Có bản mới — chờ khởi động lại máy rồi cập nhật", "Update available — restart the PC first"), 
			ItemOutcome.SkippedInteractive => Bi("Có bản mới — trình cài cần bạn thao tác, cập nhật trong CA05", "Update available — the installer needs you, update in CA05"), 
			ItemOutcome.NotRun => Bi("Có bản mới — chưa chạy ở phiên này, để phiên sau", "Update available — not run this time, left for the next run"), 
			ItemOutcome.SkippedBusy => Bi("Đang có trình cài khác chạy — để phiên sau", "Another installer is running — left for the next run"), 
			_ => Bi("Chưa cập nhật được", "Could not update"), 
		};
	}

	public static (string TitleVi, string BodyVi, string TitleEn, string BodyEn)? Toast(SessionSummary s)
	{
		if (s == null || s.Gate == GateMode.Defer)
		{
			return null;
		}
		int num = s.Count(ItemOutcome.Updated) + s.Count(ItemOutcome.UpdatedNeedsReboot);
		int num2 = s.Count(ItemOutcome.UpdatedNeedsReboot);
		int num3 = s.Count(ItemOutcome.PendingApproval);
		int num4 = s.Count(ItemOutcome.Failed) + s.Count(ItemOutcome.Unverified);
		int num5 = s.Count(ItemOutcome.SkippedScanOnly) + s.Count(ItemOutcome.SkippedInteractive) + s.Count(ItemOutcome.NotRun) + s.Count(ItemOutcome.SkippedBusy);
		List<string> vi = new List<string>();
		List<string> en = new List<string>();
		(string, string) tuple;
		if (num > 0)
		{
			tuple = Bi($"CA05 đã cập nhật {num} phần mềm", $"CA05 updated {num} apps");
		}
		else if (num3 > 0)
		{
			tuple = Bi($"Có {num3} bản cập nhật cần bạn duyệt", $"{num3} updates need your approval");
			num3 = 0;
		}
		else if (num4 > 0)
		{
			tuple = Bi($"CA05 chưa cập nhật được {num4} phần mềm", $"CA05 could not update {num4} apps");
			num4 = 0;
		}
		else
		{
			if (num5 <= 0)
			{
				return null;
			}
			tuple = Bi($"Có {num5} bản cập nhật chờ bạn", $"{num5} updates are waiting for you");
			num5 = 0;
		}
		if (num3 > 0)
		{
			Add(Bi($"{num3} bản cập nhật cần bạn duyệt", $"{num3} updates need your approval"));
		}
		if (num4 > 0)
		{
			Add(Bi($"{num4} phần mềm chưa cập nhật được", $"{num4} apps could not be updated"));
		}
		if (num5 > 0)
		{
			Add(Bi($"{num5} bản cập nhật chờ bạn", $"{num5} updates are waiting for you"));
		}
		if (num2 > 0)
		{
			Add(Bi("cần khởi động lại máy", "restart the PC"));
		}
		Add(Bi("Mở CA05 › Cài phần mềm để xem.", "Open CA05 › Install Software for details."));
		return (tuple.Item1, string.Join(" · ", vi), tuple.Item2, string.Join(" · ", en));
		void Add((string Vi, string En) t)
		{
			vi.Add(t.Vi);
			en.Add(t.En);
		}
	}
}
