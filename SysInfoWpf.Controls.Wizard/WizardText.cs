using System;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Wizard;

namespace SysInfoWpf.Controls.Wizard;

internal static class WizardText
{
	public static string StepPick => L("1 Chọn", "1 Select");

	public static string StepReview => L("2 Xem lại và đồng ý", "2 Review and accept");

	public static string StepRun => L("3 Đang làm", "3 In progress");

	public static string BackToPick => L("Quay lại lưới chọn", "Back to the grid");

	public static string More => L("Thêm ▾", "More ▾");

	public static string MoreTip => L("Các nhóm khác", "Other groups");

	public static string Categories => L("Danh mục và trang", "Categories and pages");

	public static string NoneSelected => L("Chưa chọn mục nào.", "Nothing selected.");

	public static string Continue => L("Tiếp tục", "Continue");

	public static string ContinueTip => L("Sang bước 2: xem lại và đồng ý.", "Go to step 2: review and accept.");

	public static string PickFirstTip => L("Bấm vào thẻ để chọn (chọn nhiều cũng được).", "Click cards to select (several at once is fine).");

	public static string NoMatch => L("Không có mục nào khớp.", "No matching items.");

	public static string ClearSearch => L("Xoá tìm kiếm", "Clear search");

	public static string Loading => L("Đang tải…", "Loading…");

	public static string Back => L("Quay lại", "Back");

	public static string BackTip => L("Về lưới chọn (giữ nguyên các mục đã chọn).", "Back to the grid (your selection is kept).");

	public static string Remove => L("Bỏ", "Remove");

	public static string Agree => L("Tôi đã đọc và đồng ý", "I have read and accept");

	public static string AgreeHint => L("Tick ô “Tôi đã đọc và đồng ý” ở trên để bắt đầu.", "Tick “I have read and accept” above to start.");

	public static string Start => L("Bắt đầu", "Start");

	public static string StopAll => L("Dừng tất cả", "Stop all");

	public static string StopAllTip => L("Bỏ các mục đang chờ và dừng mục đang chạy.", "Drop the waiting items and stop the running one.");

	public static string ViewProgress => L("Xem tiến độ", "View progress");

	public static string ViewProgressTip => L("Đang chạy — bấm để xem tiến độ. Mục vừa chọn thêm sẽ làm ở lượt sau.", "Running — click to view progress. Newly selected items are handled in the next run.");

	public static string Stopping => L("Đang dừng…", "Stopping…");

	public static string StoppingNote => L("đang dừng, các mục còn chờ sẽ bị bỏ", "stopping, the waiting items will be dropped");

	public static string RetryFailed => L("Thử lại mục lỗi", "Retry failed items");

	public static string Done => L("Xong", "Done");

	public static string DoneBusyTip => L("Đang chạy — chờ xong hoặc bấm “Dừng tất cả”.", "Running — wait for it to finish or press “Stop all”.");

	public static string ShowError => L("Xem lỗi", "Show error");

	public static string HideError => L("Ẩn lỗi", "Hide error");

	public static string CloseBusy => L("Đang chạy dở. Đóng sẽ dừng các mục còn lại. Vẫn đóng?", "Still running. Closing stops the remaining items. Close anyway?");

	internal static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static string StepOf(int cur, int total)
	{
		return L($"Bước {cur} trên {total}", $"Step {cur} of {total}");
	}

	public static string Selected(int n)
	{
		return L($"Đã chọn {n}", $"{n} selected");
	}

	public static string NoResults(string q)
	{
		return L("Không tìm thấy “" + q + "”.", "No results for “" + q + "”.");
	}

	public static string RemoveTip(string name)
	{
		return L("Bỏ " + name + " khỏi danh sách", "Remove " + name + " from the list");
	}

	public static string ReviewTitle(int n)
	{
		return L($"Xem lại {n} mục đã chọn", (n == 1) ? "Review 1 selected item" : $"Review {n} selected items");
	}

	public static string RetryFailedN(int n)
	{
		return L($"Thử lại mục lỗi ({n})", $"Retry failed items ({n})");
	}

	public static string RunTitle(bool running, bool stopped = false)
	{
		if (!running)
		{
			if (!stopped)
			{
				return L("Kết quả", "Results");
			}
			return L("Đã dừng", "Stopped");
		}
		return L("Đang thực hiện", "In progress");
	}

	public static string Progress(int finished, int total, TimeSpan? eta)
	{
		string text;
		if (eta.HasValue)
		{
			TimeSpan valueOrDefault = eta.GetValueOrDefault();
			text = ((valueOrDefault.TotalMinutes >= 1.0) ? L($" · còn khoảng {Math.Ceiling(valueOrDefault.TotalMinutes):0} phút", $" · about {Math.Ceiling(valueOrDefault.TotalMinutes):0} min left") : L($" · còn khoảng {Math.Max(1, valueOrDefault.Seconds)} giây", $" · about {Math.Max(1, valueOrDefault.Seconds)} s left"));
		}
		else
		{
			text = "";
		}
		string text2 = text;
		return L($"Xong {finished}/{total}", $"Done {finished}/{total}") + text2;
	}

	public static string Kind(WizardItemKind k)
	{
		return k switch
		{
			WizardItemKind.Waiting => L("Đang chờ", "Waiting"), 
			WizardItemKind.Running => L("Đang chạy…", "Running…"), 
			WizardItemKind.Done => L("Xong", "Done"), 
			WizardItemKind.Failed => L("Lỗi", "Failed"), 
			WizardItemKind.Stopped => L("Đã dừng", "Stopped"), 
			_ => L("Bỏ qua", "Skipped"), 
		};
	}
}
