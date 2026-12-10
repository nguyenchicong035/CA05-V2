using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class VersionLockWindow : Window
{
	private readonly TextBlock _title = new TextBlock
	{
		FontSize = 18.0,
		FontWeight = FontWeights.Bold,
		TextWrapping = TextWrapping.Wrap
	};

	private readonly TextBlock _reason = new TextBlock
	{
		FontSize = 13.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
	};

	private readonly TextBlock _meta = new TextBlock
	{
		FontSize = 12.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
	};

	private readonly TextBlock _status = new TextBlock
	{
		FontSize = 12.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
	};

	private readonly Button _retry = new Button
	{
		Content = "Thử lại",
		Padding = new Thickness(18.0, 7.0, 18.0, 7.0),
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
		IsDefault = true
	};

	private readonly Button _download = new Button
	{
		Content = "Tải bản mới",
		Padding = new Thickness(18.0, 7.0, 18.0, 7.0),
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
	};

	private readonly Button _exit = new Button
	{
		Content = "Thoát",
		Padding = new Thickness(18.0, 7.0, 18.0, 7.0)
	};

	private VpVerdict _v;

	public static bool ShowBlocking(VpVerdict v)
	{
		return new VersionLockWindow(v).ShowDialog() == true;
	}

	private VersionLockWindow(VpVerdict v)
	{
		_v = v;
		Title = "CA05 - Mở Rộng - Phải cập nhật";
		Width = 600.0;
		SizeToContent = SizeToContent.Height;
		ResizeMode = ResizeMode.NoResize;
		WindowStartupLocation = WindowStartupLocation.CenterScreen;
		ShowInTaskbar = true;
		Topmost = false;
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(22.0, 0.0, 22.0, 20.0)
		};
		_title.SetResourceReference(TextBlock.ForegroundProperty, "ErrBrush");
		_reason.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		_meta.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		_status.SetResourceReference(TextBlock.ForegroundProperty, "AccentDarkBrush");
		stackPanel.Children.Add(_title);
		stackPanel.Children.Add(_reason);
		stackPanel.Children.Add(_meta);
		stackPanel.Children.Add(_status);
		if (Application.Current?.TryFindResource("PrimaryButton") is Style style)
		{
			_retry.Style = style;
		}
		_retry.Click += async (object s, RoutedEventArgs e) =>
		{
			await RetryAsync();
		};
		_download.Click += (object s, RoutedEventArgs e) =>
		{
			OpenDownload();
		};
		_exit.Click += (object s, RoutedEventArgs e) =>
		{
			DialogResult = false;
		};
		stackPanel.Children.Add(new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 16.0, 0.0, 0.0),
			Children = 
			{
				(UIElement)_retry,
				(UIElement)_download,
				(UIElement)_exit
			}
		});
		Content = stackPanel;
		FluentShell.Apply(this, "\ue72e", "Phần mềm đang bị khóa", "Bắt buộc cập nhật - có hiệu lực cả khi không có mạng", resizable: false, backdrop: false, "ErrBrush");
		ShowVerdict(v);
		Loaded += async (object s, RoutedEventArgs e) =>
		{
			await RetryAsync();
		};
	}

	private void ShowVerdict(VpVerdict v)
	{
		_title.Text = v.Title;
		_reason.Text = v.Reason;
		_meta.Text = "Phiên bản đang chạy: " + AppTelemetryService.AppVersion() + ((v.Kind == VpLockKind.Lease) ? ("   ·   Lần kết nối máy chủ gần nhất: " + v.DaysOffline + " ngày trước") : "");
		_download.Visibility = ((DownloadUrl().Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private string DownloadUrl()
	{
		RemoteUpdateInfo remoteUpdateInfo = AppTelemetryService.Current?.Update;
		if (remoteUpdateInfo == null || !remoteUpdateInfo.HasUpdate || string.IsNullOrEmpty(remoteUpdateInfo.DownloadUrl) || !string.Equals(remoteUpdateInfo.PackageType, "browser_link", StringComparison.OrdinalIgnoreCase))
		{
			return _v?.DownloadUrl ?? "";
		}
		return remoteUpdateInfo.DownloadUrl;
	}

	private void OpenDownload()
	{
		string text = DownloadUrl();
		if (text.Length > 0 && !AppTelemetryService.OpenUrl(text))
		{
			_status.Text = "Không mở được liên kết tải.";
		}
	}

	private async Task RetryAsync()
	{
		_retry.IsEnabled = false;
		_status.Text = "Đang kết nối máy chủ…";
		try
		{
			await AppTelemetryService.SyncNowAsync();
			VpVerdict vpVerdict = VersionPolicyStore.Evaluate();
			if (!vpVerdict.Locked)
			{
				_status.Text = "Đã mở khóa.";
				DialogResult = true;
				return;
			}
			_v = vpVerdict;
			ShowVerdict(vpVerdict);
			RemoteUpdateInfo remoteUpdateInfo = AppTelemetryService.Current?.Update;
			if (remoteUpdateInfo != null && remoteUpdateInfo.HasUpdate && !string.IsNullOrEmpty(remoteUpdateInfo.DownloadUrl) && !string.Equals(remoteUpdateInfo.PackageType, "browser_link", StringComparison.OrdinalIgnoreCase))
			{
				_status.Text = "Đã có bản " + remoteUpdateInfo.LatestVersion + " - đang mở trình cập nhật…";
				DialogResult = true;
			}
			else
			{
				TextBlock status = _status;
				string text;
				if (AppTelemetryService.Current == null)
				{
					text = "Chưa kết nối được máy chủ. Kiểm tra Internet rồi bấm Thử lại.";
				}
				else
				{
					text = ((DownloadUrl().Length > 0) ? "Bấm \"Tải bản mới\" để tải phiên bản mới." : "Liên hệ nơi cung cấp phần mềm để nhận bản mới.");
				}
				status.Text = text;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("VersionLock.Retry", ex);
			_status.Text = "Không kết nối được: " + Diag.Reason(ex);
		}
		finally
		{
			_retry.IsEnabled = true;
		}
	}
}
