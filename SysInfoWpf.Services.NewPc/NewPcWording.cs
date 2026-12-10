using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.NewPc;

public static class NewPcWording
{
	public readonly record struct SummaryPart(string Vi, string En, string Tone);

	private static (string Vi, string En) Bi(string vi, string en)
	{
		return (Vi: vi, En: en);
	}

	public static (string Vi, string En) ErrorSides(string err, bool english)
	{
		string text = (err ?? "").Trim();
		if (text.Length == 0)
		{
			return (Vi: "", En: "");
		}
		string text2 = (english ? LanguageManager.Translate(text, toEnglish: false) : text);
		string text3 = (english ? text : LanguageManager.Translate(text, toEnglish: true));
		if (LanguageManager.HasVietnamese(text3))
		{
			text3 = "";
		}
		if (text2 == null)
		{
			text2 = "";
		}
		return (Vi: text2, En: text3 ?? "");
	}

	public static bool IsInstallTask(NewPcTask t)
	{
		if (t != null)
		{
			if (!NewPcOrder.IsInstall(t))
			{
				return t.Options.ContainsKey("wingetId");
			}
			return true;
		}
		return false;
	}

	public static (string Vi, string En) WuPresentName(bool wantOn)
	{
		if (!wantOn)
		{
			return Bi("Đã tắt", "Already off");
		}
		return Bi("Đã bật sẵn", "Already on");
	}

	public static NewPcPlanKind KindOf(IEnumerable<NewPcTask> tasks)
	{
		List<NewPcTask> source = (tasks ?? Enumerable.Empty<NewPcTask>()).Where((NewPcTask t) => t != null && !t.IsGroup).ToList();
		bool flag = source.Any(IsInstallTask);
		bool flag2 = source.Any((NewPcTask t) => !IsInstallTask(t));
		if (!(flag & flag2))
		{
			if (!flag2)
			{
				return NewPcPlanKind.Install;
			}
			return NewPcPlanKind.Apply;
		}
		return NewPcPlanKind.Mixed;
	}

	public static (string Vi, string En) StartText(int n, NewPcPlanKind kind)
	{
		return kind switch
		{
			NewPcPlanKind.Apply => Bi($"Bắt đầu áp dụng ({n} mục)", (n == 1) ? "Start applying (1 item)" : $"Start applying ({n} items)"), 
			NewPcPlanKind.Mixed => Bi($"Bắt đầu ({n} mục)", (n == 1) ? "Start (1 item)" : $"Start ({n} items)"), 
			_ => Bi($"Bắt đầu cài ({n} mục)", (n == 1) ? "Start installing (1 item)" : $"Start installing ({n} items)"), 
		};
	}

	public static (string Vi, string En) PhaseText(int done, int total, NewPcPlanKind kind)
	{
		return kind switch
		{
			NewPcPlanKind.Apply => Bi($"Áp dụng {done}/{total}", $"Applying {done}/{total}"), 
			NewPcPlanKind.Mixed => Bi($"Xong {done}/{total}", $"Done {done}/{total}"), 
			_ => Bi($"Cài đặt {done}/{total}", $"Install {done}/{total}"), 
		};
	}

	private static SummaryPart Part(string vi, string en, string tone)
	{
		return new SummaryPart(vi, en, tone);
	}

	public static IReadOnlyList<SummaryPart> SummaryParts(NewPcPlanTotals t, NewPcPlanKind kind)
	{
		IReadOnlyList<SummaryPart> readOnlyList = SummaryPartsCore(t, kind);
		if (t.Stopped <= 0)
		{
			return readOnlyList;
		}
		return readOnlyList.Append(Part($"Đã dừng {t.Stopped}", $"Stopped {t.Stopped}", null)).ToList();
	}

	private static IReadOnlyList<SummaryPart> SummaryPartsCore(NewPcPlanTotals t, NewPcPlanKind kind)
	{
		int num = t.InstallFailed + t.DownloadFailed;
		switch (kind)
		{
		case NewPcPlanKind.Apply:
		{
			int num3 = t.Installed + t.Applied;
			return new SummaryPart[3]
			{
				Part($"Đã áp dụng {num3}", $"Applied {num3}", (num3 > 0) ? "ok" : null),
				Part($"Đã đúng sẵn {t.Present}", $"Already set {t.Present}", null),
				Part($"Lỗi {num}", $"Failed {num}", (num > 0) ? "err" : null)
			};
		}
		case NewPcPlanKind.Mixed:
			return new SummaryPart[4]
			{
				Part($"Đã cài {t.Installed}", $"Installed {t.Installed}", (t.Installed > 0) ? "ok" : null),
				Part($"Đã áp dụng {t.Applied}", $"Applied {t.Applied}", (t.Applied > 0) ? "ok" : null),
				Part($"Đã có {t.Present}", $"Already present {t.Present}", null),
				Part($"Lỗi {num}", $"Failed {num}", (num > 0) ? "err" : null)
			};
		default:
		{
			int num2 = t.Installed + t.Applied;
			return new SummaryPart[4]
			{
				Part($"Đã cài {num2}", $"Installed {num2}", (num2 > 0) ? "ok" : null),
				Part($"Đã có {t.Present}", $"Already had {t.Present}", null),
				Part($"Tải lỗi {t.DownloadFailed}", $"Download failed {t.DownloadFailed}", (t.DownloadFailed > 0) ? "err" : null),
				Part($"Cài lỗi {t.InstallFailed}", $"Install failed {t.InstallFailed}", (t.InstallFailed > 0) ? "err" : null)
			};
		}
		}
	}

	public static (string Vi, string En) ToggleChange(bool? now, bool partial, bool want)
	{
		if (partial)
		{
			if (!want)
			{
				return Bi("Hiện tại: Bật một phần → Tắt", "Now: Partly on → Off");
			}
			return Bi("Hiện tại: Bật một phần → Bật", "Now: Partly on → On");
		}
		if (!now.HasValue)
		{
			if (!want)
			{
				return Bi("Sẽ đổi sang Tắt", "Will change to Off");
			}
			return Bi("Sẽ đổi sang Bật", "Will change to On");
		}
		if (now.Value == want)
		{
			if (!now.Value)
			{
				return Bi("Hiện tại: Đang tắt", "Now: Off");
			}
			return Bi("Hiện tại: Đang bật", "Now: On");
		}
		if (!now.Value)
		{
			return Bi("Hiện tại: Đang tắt → Bật", "Now: Off → On");
		}
		return Bi("Hiện tại: Đang bật → Tắt", "Now: On → Off");
	}
}
