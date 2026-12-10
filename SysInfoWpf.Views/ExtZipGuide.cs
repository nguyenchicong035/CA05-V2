using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using SysInfoWpf.Services;
using SysInfoWpf.Services.BrowserExt;

namespace SysInfoWpf.Views;

internal static class ExtZipGuide
{
	private static readonly HttpClient Http;

	private static readonly Queue<Action> _queue;

	private static bool _showing;

	public static string Root => ExtZipLogic.DefaultRoot();

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	static ExtZipGuide()
	{
		Http = new HttpClient
		{
			Timeout = TimeSpan.FromMinutes(10L)
		};
		_queue = new Queue<Action>();
		try
		{
			Http.DefaultRequestHeaders.UserAgent.ParseAdd("CA05");
		}
		catch (FormatException)
		{
		}
	}

	public static string FolderOf(BrowserExtension e)
	{
		return ExtZipLogic.FolderFor(Root, e);
	}

	public static ExtZipState StateOf(BrowserExtension e)
	{
		return ExtZipLogic.StateOf(FolderOf(e), e?.ZipVersion);
	}

	public static Task<ExtZipResult> InstallAsync(BrowserExtension e, CancellationToken ct = default(CancellationToken))
	{
		return Task.Run(() => ExtZipLogic.InstallAsync(e, Root, Path.Combine(Path.GetTempPath(), "CA05", "ext"), (string url, string path, long max, CancellationToken c) => ExtZipLogic.DownloadAsync(Http, url, path, max, c), ct), ct);
	}

	private static (BrowserKind B, string Exe)? PickBrowser()
	{
		BrowserKind[] browsers = BrowserExtSnapshot.Browsers;
		foreach (BrowserKind browserKind in browsers)
		{
			string text = BrowserExtSnapshot.FindBrowserExe(browserKind);
			if (text.Length > 0)
			{
				return (browserKind, text);
			}
		}
		return null;
	}

	private static string Name(BrowserKind b)
	{
		if (b != BrowserKind.Chrome)
		{
			return "Edge";
		}
		return "Chrome";
	}

	private static string OpenExtensionsPage()
	{
		(BrowserKind, string)? tuple = PickBrowser();
		if (!tuple.HasValue)
		{
			return "";
		}
		if (!ShellLaunch.RunAsUser(tuple.Value.Item2, ""))
		{
			return "";
		}
		return Name(tuple.Value.Item1);
	}

	private static void CopyPath(string folder)
	{
		for (int i = 0; i < 3; i++)
		{
			try
			{
				Clipboard.SetText(folder);
				break;
			}
			catch (ExternalException)
			{
				Thread.Sleep(80);
			}
		}
	}

	public static void ShowInstalled(Window owner, BrowserExtension e, string folder, bool update)
	{
		Enqueue(owner, () =>
		{
			CopyPath(folder);
			string text = OpenExtensionsPage();
			_ = text.Length;
			_ = 0;
			string value = ((text == "Edge") ? L("Đã mở Edge — gõ edge://extensions vào thanh địa chỉ rồi nhấn Enter.", "Edge is open — type edge://extensions in the address bar and press Enter.") : ((text == "Chrome") ? L("Đã mở Chrome — gõ chrome://extensions vào thanh địa chỉ rồi nhấn Enter.", "Chrome is open — type chrome://extensions in the address bar and press Enter.") : L("Không mở được trình duyệt — mở Chrome / Edge và vào trang Tiện ích (chrome://extensions hoặc edge://extensions).", "Could not open the browser — open Chrome / Edge and go to the Extensions page (chrome://extensions or edge://extensions).")));
			string message = (update ? L($"{e.DisplayName} đã được cập nhật lên bản {e.ZipVersion} trong thư mục cũ:\n{folder}\n\n{value}\nBấm nút Tải lại (↻) trên thẻ tiện ích {e.DisplayName} để dùng bản mới.", $"{e.DisplayName} was updated to version {e.ZipVersion} in the same folder:\n{folder}\n\n{value}\nClick the Reload button (↻) on the {e.DisplayName} card to use the new version.") : L($"{e.DisplayName} đã được giải nén vào:\n{folder}\n(đường dẫn đã chép vào bộ nhớ tạm)\n\n{value} Làm 3 bước:\n1. Bật \"Chế độ nhà phát triển\" (góc trên bên phải).\n2. Bấm \"Tải tiện ích đã giải nén\".\n3. Dán đường dẫn (Ctrl+V) vào ô thư mục rồi bấm \"Chọn thư mục\".\n\nTrình duyệt sẽ cảnh báo về chế độ nhà phát triển (VD khi mở trình duyệt) — đó là bình thường với tiện ích cá nhân.", $"{e.DisplayName} was unpacked to:\n{folder}\n(the path was copied to the clipboard)\n\n{value} Do 3 steps:\n1. Turn on \"Developer mode\" (top right).\n2. Click \"Load unpacked\".\n3. Paste the path (Ctrl+V) into the folder box, then click \"Select Folder\".\n\nThe browser will warn about developer mode (e.g. when it starts) — that is normal for personal extensions."));
			AppDialog.Show(owner, message, L("Tiện ích trình duyệt", "Browser extensions"), MessageBoxButton.OK, MessageBoxImage.Asterisk);
		});
	}

	public static void ShowRemoved(Window owner, BrowserExtension e, string folder)
	{
		Enqueue(owner, () =>
		{
			string text = OpenExtensionsPage();
			string value = ((text.Length > 0) ? text : "Chrome / Edge");
			string value2 = ((text == "Edge") ? L("Gõ edge://extensions vào thanh địa chỉ của Edge, nhấn Enter, rồi ", "Type edge://extensions in Edge's address bar, press Enter, then ") : ((text == "Chrome") ? L("Gõ chrome://extensions vào thanh địa chỉ của Chrome, nhấn Enter, rồi ", "Type chrome://extensions in Chrome's address bar, press Enter, then ") : ""));
			AppDialog.Show(owner, L($"Đã xoá thư mục {folder}.\n{value2}Trên trang Tiện ích của {value}, bấm Xoá trên thẻ {e.DisplayName} để gỡ hẳn khỏi trình duyệt.", $"Deleted the folder {folder}.\n{value2}On the {value} Extensions page, click Remove on the {e.DisplayName} card to remove it from the browser."), L("Tiện ích trình duyệt", "Browser extensions"), MessageBoxButton.OK, MessageBoxImage.Asterisk);
		});
	}

	private static void Enqueue(Window owner, Action show)
	{
		Dispatcher d = owner?.Dispatcher ?? Application.Current?.Dispatcher;
		if (d == null)
		{
			return;
		}
		d.BeginInvoke((Action)(() =>
		{
			_queue.Enqueue(show);
			if (!_showing)
			{
				Next(d);
			}
		}));
	}

	private static void Next(Dispatcher d)
	{
		if (_queue.Count == 0)
		{
			_showing = false;
			return;
		}
		_showing = true;
		Action action = _queue.Dequeue();
		try
		{
			action();
		}
		catch (Exception ex)
		{
			Diag.Silent("ExtZipGuide", ex);
		}
		d.BeginInvoke((Action)(() =>
		{
			Next(d);
		}));
	}
}
