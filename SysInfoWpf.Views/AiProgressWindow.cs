using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Ai;

namespace SysInfoWpf.Views;

internal sealed class AiProgressWindow : Window
{
	private static AiProgressWindow _open;

	private readonly TextBlock _head = new TextBlock
	{
		FontSize = 15.0,
		FontWeight = FontWeights.SemiBold,
		TextWrapping = TextWrapping.Wrap
	};

	private readonly TextBlock _detail = new TextBlock
	{
		Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
		TextWrapping = TextWrapping.Wrap
	};

	private readonly ProgressBar _bar = new ProgressBar
	{
		Height = 8.0,
		Maximum = 1.0,
		Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
	};

	private readonly Button _cancel = new Button
	{
		Padding = new Thickness(16.0, 6.0, 16.0, 6.0),
		Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
	};

	private readonly Button _close = new Button
	{
		Padding = new Thickness(16.0, 6.0, 16.0, 6.0)
	};

	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private double _p0 = -1.0;

	private long _t0;

	private AiSearchState _phase;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static void ShowFor(Window owner)
	{
		if (_open != null)
		{
			_open.Activate();
			return;
		}
		_open = new AiProgressWindow(owner);
		_open.Show();
	}

	private AiProgressWindow(Window owner)
	{
		Width = 440.0;
		SizeToContent = SizeToContent.Height;
		ResizeMode = ResizeMode.NoResize;
		ShowInTaskbar = false;
		WindowStartupLocation = ((owner == null || !owner.IsVisible) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner);
		if (owner != null && owner.IsVisible)
		{
			Owner = owner;
		}
		SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		SetResourceReference(Control.ForegroundProperty, "TextBrush");
		_detail.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		_cancel.Content = L("Huỷ tải", "Cancel");
		_close.Content = L("Chạy nền", "Run in Background");
		_cancel.Click += (object _, RoutedEventArgs __) =>
		{
			SemanticSearchService.Instance.Cancel();
		};
		_close.Click += (object _, RoutedEventArgs __) =>
		{
			Close();
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 16.0, 0.0, 0.0)
		};
		stackPanel.Children.Add(_cancel);
		stackPanel.Children.Add(_close);
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(20.0)
		};
		stackPanel2.Children.Add(_head);
		stackPanel2.Children.Add(_bar);
		stackPanel2.Children.Add(_detail);
		stackPanel2.Children.Add(stackPanel);
		Content = stackPanel2;
		AutomationProperties.SetName(_bar, L("Tiến trình Tìm bằng AI", "AI search progress"));
		SemanticSearchService.Instance.Changed += Paint;
		Closed += (object? _, EventArgs __) =>
		{
			SemanticSearchService.Instance.Changed -= Paint;
			_open = null;
		};
		Paint();
	}

	private void Paint()
	{
		SemanticSearchService instance = SemanticSearchService.Instance;
		double progress = instance.Progress;
		if (instance.State != _phase)
		{
			_phase = instance.State;
			_p0 = -1.0;
		}
		if (progress >= 0.0 && _p0 < 0.0)
		{
			_p0 = progress;
			_t0 = _clock.ElapsedMilliseconds;
		}
		_bar.IsIndeterminate = progress < 0.0;
		if (progress >= 0.0)
		{
			_bar.Value = progress;
		}
		string text = ((progress >= 0.0) ? $"{Math.Round(progress * 100.0)}%" : "");
		switch (instance.State)
		{
		case AiSearchState.Downloading:
		{
			long downloadBytes = AiModelManifest.DownloadBytes;
			long num = (long)(Math.Max(0.0, progress) * (double)downloadBytes);
			double num2 = (double)(_clock.ElapsedMilliseconds - _t0) / 1000.0;
			double num3 = ((num2 > 1.0 && _p0 >= 0.0) ? ((progress - _p0) * (double)downloadBytes / num2) : 0.0);
			string value = ((num3 > 1024.0) ? Eta((double)(downloadBytes - num) / num3) : L("đang tính…", "estimating…"));
			string value2 = ((num3 > 0.0) ? $"{num3 / 1048576.0:0.0}" : "-");
			_head.Text = L("Đang tải model AI… " + text, "Downloading the AI model… " + text);
			_detail.Text = L($"Bước 1/2 · {num >> 20} / {downloadBytes >> 20} MB · {value2} MB/s · còn {value}", $"Step 1/2 · {num >> 20} / {downloadBytes >> 20} MB · {value2} MB/s · {value} left");
			_cancel.Visibility = Visibility.Visible;
			break;
		}
		case AiSearchState.Indexing:
			_head.Text = L("Đang cài Tìm bằng AI… " + text, "Installing AI search… " + text);
			_detail.Text = L("Bước 2/2 · Đang chuẩn bị chỉ mục trên máy này (1–5 phút tùy máy).", "Step 2/2 · Preparing the index on this PC (1–5 minutes depending on the PC).");
			_cancel.Visibility = Visibility.Visible;
			break;
		case AiSearchState.Ready:
			_bar.IsIndeterminate = false;
			_bar.Value = 1.0;
			_head.Text = L("✓ Đã cài xong Tìm bằng AI (100%)", "✓ AI search is installed (100%)");
			_detail.Text = L("Gõ điều bạn cần vào ô tìm, không cần đúng tên.", "Type what you need in a search box; no exact name needed.");
			_cancel.Visibility = Visibility.Collapsed;
			_close.Content = L("Đóng", "Close");
			break;
		case AiSearchState.Error:
			_bar.IsIndeterminate = false;
			_head.Text = L("✗ Chưa cài được Tìm bằng AI", "✗ AI search could not be installed");
			_detail.Text = instance.Error;
			_cancel.Visibility = Visibility.Collapsed;
			_close.Content = L("Đóng", "Close");
			break;
		default:
			Close();
			break;
		}
	}

	private static string Eta(double sec)
	{
		if (sec < 60.0)
		{
			return L($"{Math.Max(1, (int)sec)} giây", $"{Math.Max(1, (int)sec)} s");
		}
		if (sec < 3600.0)
		{
			return L($"{(int)Math.Ceiling(sec / 60.0)} phút", $"{(int)Math.Ceiling(sec / 60.0)} min");
		}
		return L($"{sec / 3600.0:0.0} giờ", $"{sec / 3600.0:0.0} h");
	}
}
