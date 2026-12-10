using System;
using System.Windows;
using SysInfoWpf.Views;

namespace SysInfoWpf.Services.Ai;

internal static class AiSearchDialogs
{
	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static string Size(long bytes)
	{
		if (bytes < 1073741824)
		{
			return L($"{Math.Max(1L, bytes >> 20)} MB", $"{Math.Max(1L, bytes >> 20)} MB");
		}
		return L($"{(double)bytes / 1073741824.0:0.0} GB", $"{(double)bytes / 1073741824.0:0.0} GB");
	}

	public static bool ConfirmTurnOn(Window owner, bool needDownload)
	{
		double num = (double)GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1073741824.0;
		string text = L($"⚠ Tìm bằng AI tốn tài nguyên máy:\n• Lúc đang tìm dùng khoảng 0,7–0,9 GB RAM và nhiều nhân CPU.\n• Chỉ nạp khi bạn gõ tìm; không tìm 45 giây thì tự trả lại RAM. Lần tìm sau nạp lại khoảng 2–5 giây (kết quả theo tên vẫn hiện ngay).\n• Máy này có {num:0.#} GB RAM" + ((num < 6.0) ? " — RAM ít, máy có thể chậm khi đang tìm, cân nhắc trước khi bật." : "."), $"⚠ AI search uses a lot of resources:\n• While searching it uses about 0.7–0.9 GB of RAM and several CPU cores.\n• It loads only when you type a search and frees the RAM after 45 seconds without searching. The next search reloads in about 2–5 seconds (name matches still show at once).\n• This PC has {num:0.#} GB of RAM" + ((num < 6.0) ? " — low RAM, the PC may slow down while searching; think before turning it on." : "."));
		if (!needDownload)
		{
			return AppDialog.Confirm(owner, text, L("Bật tìm bằng AI?", "Turn on AI search?"), L("Đồng ý", "Agree"), L("Huỷ", "Cancel"), MessageBoxImage.Exclamation);
		}
		long value = AiModelManifest.DownloadBytes >> 20;
		string message = L($"Tìm bằng AI là gì?\nBạn gõ điều mình cần, không phải nhớ đúng tên phần mềm hay công cụ. AI hiểu nghĩa câu gõ để gợi ý thêm:\n• \"làm ảnh\" ra Photoshop, GIMP…\n• \"máy chạy chậm\" ra Dọn rác, Ứng dụng khởi động…\n• Hiểu cả tiếng Việt lẫn tiếng Anh, gõ có dấu hay không dấu đều được.\n• Kết quả khớp tên vẫn đứng đầu; gợi ý AI có nhãn ✦ xếp sau.\n• Chạy hoàn toàn trên máy này, câu tìm không gửi đi đâu.\n\nChuẩn bị một lần:\n• Tải model bge-m3 khoảng {value} MB từ máy chủ tải của CA05 (dự phòng HuggingFace), có kiểm mã SHA-256. Hiện % tải và thời gian còn lại.\n• Máy tính chỉ mục khoảng 1–2 phút (máy yếu 3–5 phút), chạy nền; bấm nút AI để huỷ.\n\n" + text + "\n\nGỡ lúc nào cũng được: rê chuột lên nút AI hoặc vào Cài đặt › Tìm kiếm AI.", $"What is AI search?\nType what you need; you don't have to remember the exact name of an app or tool. AI understands the meaning to suggest more:\n• \"photo editing\" finds Photoshop, GIMP…\n• \"slow PC\" finds Junk cleanup, Startup apps…\n• Understands Vietnamese and English, with or without accents.\n• Name matches still come first; AI suggestions marked ✦ follow.\n• Runs entirely on this PC; your searches are never sent anywhere.\n\nOne-time setup:\n• Downloads the bge-m3 model, about {value} MB, from the CA05 download server (HuggingFace as backup), verified by SHA-256. Shows the progress and time left.\n• Builds the index in about 1–2 minutes (3–5 minutes on slow PCs) in the background; click the AI button to cancel.\n\n" + text + "\n\nRemove it any time: hover the AI button or go to Settings › AI Search.");
		return AppDialog.Confirm(owner, message, L("Bật tìm bằng AI?", "Turn on AI search?"), L("Đồng ý", "Agree"), L("Huỷ", "Cancel"));
	}

	public static bool ConfirmRemove(Window owner, long bytes)
	{
		string message = L("Xoá model AI và chỉ mục đã tính khỏi máy này, lấy lại khoảng " + Size(bytes) + ".\nCác ô tìm quay về tìm theo chữ. Muốn dùng lại thì bật lại (sẽ tải lại từ đầu).", "Delete the AI model and computed index from this PC, freeing about " + Size(bytes) + ".\nSearch boxes go back to text search. To use it again, turn it back on (it downloads again).");
		return AppDialog.Confirm(owner, message, L("Gỡ tìm kiếm AI?", "Remove AI search?"), L("Gỡ AI", "Remove AI"), L("Huỷ", "Cancel"), MessageBoxImage.Exclamation);
	}

	public static void Toggle(Window owner)
	{
		SemanticSearchService instance = SemanticSearchService.Instance;
		if (instance.Busy)
		{
			instance.Cancel();
		}
		else if (instance.State == AiSearchState.Ready && instance.Enabled)
		{
			instance.TurnOff();
		}
		else
		{
			instance.TurnOnAsync(owner);
		}
	}
}
