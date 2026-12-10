using System;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SysInfoWpf.Services;
using SysInfoWpf.Services.BrowserExt;

namespace SysInfoWpf.Views;

internal static class ExtBrowserOpen
{
	public enum Result
	{
		Failed,
		PageOpened,
		BrowserOpenedUrlCopied,
		BrowserOpened
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static string Name(BrowserKind b)
	{
		if (b != BrowserKind.Chrome)
		{
			return "Edge";
		}
		return "Chrome";
	}

	public static bool Copy(string text)
	{
		return ExtEnableLinkLogic.TryCopy(Clipboard.SetText, text, 5, () =>
		{
			Thread.Sleep(100);
		});
	}

	public static Result Open(BrowserKind b, string exe, string url, bool copyUrl = true)
	{
		if (string.IsNullOrEmpty(exe) || string.IsNullOrEmpty(url))
		{
			return Result.Failed;
		}
		if (!ShellLaunch.RunAsUser(exe, "\"" + url + "\""))
		{
			return Result.Failed;
		}
		if (!copyUrl)
		{
			return Result.BrowserOpened;
		}
		if (!Copy(url))
		{
			return Result.BrowserOpened;
		}
		return Result.BrowserOpenedUrlCopied;
	}

	public static string Hint(Result r, BrowserKind b, string url)
	{
		return r switch
		{
			Result.PageOpened => "", 
			Result.BrowserOpenedUrlCopied => (b == BrowserKind.Chrome) ? L("Đã mở Chrome và chép sẵn địa chỉ " + url + ". Bấm vào thanh địa chỉ của Chrome, dán (Ctrl+V), nhấn Enter rồi gạt công tắc của tiện ích sang Bật.", "Chrome is open and " + url + " was copied. Click Chrome's address bar, paste (Ctrl+V), press Enter, then switch the extension on.") : L("Đã mở Edge và chép sẵn địa chỉ " + url + ". Bấm vào thanh địa chỉ của Edge, dán (Ctrl+V), nhấn Enter rồi gạt công tắc của tiện ích sang Bật.", "Edge is open and " + url + " was copied. Click Edge's address bar, paste (Ctrl+V), press Enter, then switch the extension on."), 
			Result.BrowserOpened => (b == BrowserKind.Chrome) ? L("Đã mở Chrome. Gõ " + url + " vào thanh địa chỉ, nhấn Enter rồi làm theo hướng dẫn.", "Chrome is open. Type " + url + " in the address bar, press Enter, then follow the steps.") : L("Đã mở Edge. Gõ " + url + " vào thanh địa chỉ, nhấn Enter rồi làm theo hướng dẫn.", "Edge is open. Type " + url + " in the address bar, press Enter, then follow the steps."), 
			_ => (b == BrowserKind.Chrome) ? L("Không mở được Chrome. Mở Chrome, vào trang Tiện ích rồi bật tiện ích.", "Could not open Chrome. Open Chrome, go to Extensions and turn the extension on.") : L("Không mở được Edge. Mở Edge, vào trang Tiện ích rồi bật tiện ích.", "Could not open Edge. Open Edge, go to Extensions and turn the extension on."), 
		};
	}

	public static FrameworkElement AddressRow(BrowserKind b, BrowserExtension e, Func<string> exe, Action<string, bool> say)
	{
		string url = ExtEnableLinkLogic.PageUrl(b, e);
		if (url.Length == 0)
		{
			return null;
		}
		string n = Name(b);
		string displayName = e.DisplayName;
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 3.0, 0.0, 2.0)
		};
		TextBox box = new TextBox
		{
			Text = url,
			IsReadOnly = true,
			BorderThickness = new Thickness(0.0),
			Background = Brushes.Transparent,
			FontSize = 12.0,
			Padding = new Thickness(0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 8.0, 2.0),
			IsTabStop = true,
			ToolTip = L("Địa chỉ trang tiện ích — bôi đen để tự sao chép.", "Extension page address — select it to copy it yourself.")
		};
		box.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		AutomationProperties.SetName(box, L("Địa chỉ trang tiện ích của " + displayName + " trong " + n, "Extensions page address of " + displayName + " in " + n));
		wrapPanel.Children.Add(box);
		string copyText = L("Sao chép địa chỉ", "Copy address");
		Button copy = new Button
		{
			Content = copyText,
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 2.0),
			FontSize = 12.0,
			MinHeight = 0.0
		};
		copy.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		AutomationProperties.SetName(copy, L($"Sao chép địa chỉ trang tiện ích của {displayName} ({n})", $"Copy the extensions page address of {displayName} ({n})"));
		DispatcherTimer revert = null;
		copy.Click += (object _, RoutedEventArgs __) =>
		{
			if (Copy(url))
			{
				copy.Content = L("✓ Đã sao chép", "✓ Copied");
				revert?.Stop();
				revert = new DispatcherTimer
				{
					Interval = TimeSpan.FromSeconds(3L)
				};
				revert.Tick += (object? obj, EventArgs e2) =>
				{
					revert.Stop();
					copy.Content = copyText;
				};
				revert.Start();
				say?.Invoke(L($"Đã sao chép {url}. Mở {n}, bấm vào thanh địa chỉ, dán (Ctrl+V), nhấn Enter rồi gạt công tắc của tiện ích sang Bật.", $"Copied {url}. Open {n}, click the address bar, paste (Ctrl+V), press Enter, then switch the extension on."), arg2: false);
			}
			else
			{
				say?.Invoke(L("Không sao chép được (bộ nhớ tạm đang bị chương trình khác giữ). Bôi đen địa chỉ " + url + " rồi bấm Ctrl+C.", "Could not copy (the clipboard is busy in another program). Select the address " + url + ", then press Ctrl+C."), arg2: true);
				SelectAll(box);
			}
		};
		wrapPanel.Children.Add(copy);
		Button button = new Button
		{
			Content = L("Mở trong " + n, "Open in " + n),
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 2.0),
			FontSize = 12.0,
			MinHeight = 0.0
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		AutomationProperties.SetName(button, L("Mở " + n + " để bật " + displayName, "Open " + n + " to enable " + displayName));
		button.Click += (object _, RoutedEventArgs __) =>
		{
			string text = exe?.Invoke() ?? "";
			bool num = text.Length > 0 && ShellLaunch.RunAsUser(text, "\"" + url + "\"");
			bool flag = Copy(url);
			if (num)
			{
				say?.Invoke(flag ? L($"Đã mở {n} và chép sẵn địa chỉ {url}. Bấm vào thanh địa chỉ của {n}, dán (Ctrl+V), nhấn Enter rồi gạt công tắc của tiện ích sang Bật.", $"{n} is open and {url} was copied. Click {n}'s address bar, paste (Ctrl+V), press Enter, then switch the extension on.") : L($"Đã mở {n}. Bôi đen địa chỉ {url}, sao chép, dán vào thanh địa chỉ của {n}, nhấn Enter rồi gạt công tắc của tiện ích sang Bật.", $"{n} is open. Select the address {url}, copy it, paste it into {n}'s address bar, press Enter, then switch the extension on."), arg2: false);
				if (!flag)
				{
					SelectAll(box);
				}
			}
			else
			{
				string text2 = ExtEnableLinkLogic.FallbackUrl(b, e);
				bool flag2 = false;
				if (text2.Length > 0)
				{
					try
					{
						SoftwareCenterService.OpenUrl(text2);
						flag2 = true;
					}
					catch (Exception ex)
					{
						Diag.Silent("ExtBrowserOpen.store", ex);
					}
				}
				say?.Invoke(flag2 ? L($"Không mở được {n} — đã mở trang tiện ích trên cửa hàng bằng trình duyệt mặc định. Trong {n}, dán địa chỉ {url} vào thanh địa chỉ để bật tiện ích.", $"Could not open {n} — opened the extension's store page in the default browser. In {n}, paste {url} into the address bar to turn the extension on.") : L($"Không mở được {n}. Mở {n}, dán địa chỉ {url} vào thanh địa chỉ, nhấn Enter rồi gạt công tắc của tiện ích sang Bật.", $"Could not open {n}. Open {n}, paste {url} into the address bar, press Enter, then switch the extension on."), !flag2);
				if (!flag)
				{
					SelectAll(box);
				}
			}
		};
		wrapPanel.Children.Add(button);
		return wrapPanel;
	}

	private static void SelectAll(TextBox box)
	{
		try
		{
			box.Focus();
			box.SelectAll();
		}
		catch (InvalidOperationException)
		{
		}
	}
}
