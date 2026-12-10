using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class LicenseActivationWindow : Window
{
	private readonly TextBox _txtKey;

	private readonly CheckBox _chkRemember;

	private readonly TextBlock _txtMsg;

	private readonly TextBlock _txtCopied;

	private readonly string _deviceId;

	public SharedLicenseInfo ActivatedInfo { get; private set; }

	public static bool ShowActivation(string devId, string reason, string desc, Window owner = null)
	{
		LicenseActivationWindow win = new LicenseActivationWindow(devId, reason, desc);
		if (owner != null)
		{
			win.Owner = owner;
			win.WindowStartupLocation = WindowStartupLocation.CenterOwner;
		}
		return win.ShowDialog() == true;
	}

	internal static Border BuildBrandColumn(string subtitle)
	{
		LinearGradientBrush bg = new LinearGradientBrush(
			Color.FromRgb(7, 20, 48),
			Color.FromRgb(13, 66, 92),
			new Point(0.0, 0.0),
			new Point(1.0, 1.0));
		bg.Freeze();

		StackPanel center = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(24.0, 20.0, 24.0, 20.0)
		};

		Border logoWrap = new Border
		{
			Width = 96.0,
			Height = 96.0,
			CornerRadius = new CornerRadius(20.0),
			Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(65, 125, 211, 252)),
			BorderThickness = new Thickness(1.0),
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 0.0, 18.0),
			Child = new Image
			{
				Width = 74.0,
				Height = 74.0,
				Source = Icons.Get("logo"),
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			}
		};
		RenderOptions.SetBitmapScalingMode(logoWrap.Child, BitmapScalingMode.HighQuality);
		center.Children.Add(logoWrap);

		center.Children.Add(new TextBlock
		{
			Text = "CA05 - Mở Rộng",
			FontSize = 21.0,
			FontWeight = FontWeights.Bold,
			Foreground = Brushes.White,
			HorizontalAlignment = HorizontalAlignment.Center,
			TextAlignment = TextAlignment.Center
		});

		center.Children.Add(new TextBlock
		{
			Text = "Phiên bản " + AppTelemetryService.AppVersion(),
			FontSize = 12.5,
			Foreground = new SolidColorBrush(Color.FromRgb(186, 230, 253)),
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 4.0, 0.0, 14.0)
		});

		center.Children.Add(new Border
		{
			Width = 56.0,
			Height = 2.0,
			CornerRadius = new CornerRadius(1.0),
			Background = new SolidColorBrush(Color.FromRgb(45, 212, 191)),
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		});

		center.Children.Add(new TextBlock
		{
			Text = subtitle,
			FontSize = 12.5,
			Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
			TextWrapping = TextWrapping.Wrap,
			TextAlignment = TextAlignment.Center,
			LineHeight = 19.0
		});

		StackPanel footer = new StackPanel
		{
			Margin = new Thickness(22.0, 0.0, 22.0, 20.0),
			VerticalAlignment = VerticalAlignment.Bottom
		};
		footer.Children.Add(new TextBlock
		{
			Text = "Tác giả: Nguyễn Chí Công",
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Brushes.White,
			TextAlignment = TextAlignment.Center
		});
		footer.Children.Add(new TextBlock
		{
			Text = "Hotline / Zalo: 0333532607 - 0814923222",
			FontSize = 11.5,
			Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
			TextAlignment = TextAlignment.Center,
			Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
		});
		footer.Children.Add(new TextBlock
		{
			Text = "nguyenchicong035@gmail.com",
			FontSize = 11.5,
			Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
			TextAlignment = TextAlignment.Center,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		});

		Grid root = new Grid();
		root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.0, GridUnitType.Star) });
		root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
		Grid.SetRow(center, 0);
		Grid.SetRow(footer, 1);
		root.Children.Add(center);
		root.Children.Add(footer);

		return new Border
		{
			Width = 285.0,
			Background = bg,
			Child = root
		};
	}

	private LicenseActivationWindow(string devId, string reason, string desc)
	{
		_deviceId = devId ?? "";
		Title = "CA05 - Mở Rộng – Kích hoạt bản quyền";
		Width = 780.0;
		Height = 540.0;
		ResizeMode = ResizeMode.NoResize;
		WindowStartupLocation = WindowStartupLocation.CenterScreen;
		ShowInTaskbar = true;
		SetResourceReference(BackgroundProperty, "WindowBgBrush");
		SetResourceReference(ForegroundProperty, "TextBrush");
		SetResourceReference(FontFamilyProperty, "UiFont");
		try
		{
			Icon = Icons.Get("logo");
		}
		catch (Exception)
		{
		}

		Grid layout = new Grid();
		layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

		Border left = BuildBrandColumn("Dùng chung bộ cấp key CA05.\nXác thực chữ ký số ngoại tuyến.");
		Grid.SetColumn(left, 0);
		layout.Children.Add(left);

		StackPanel pad = new StackPanel
		{
			Margin = new Thickness(28.0, 24.0, 28.0, 22.0),
			VerticalAlignment = VerticalAlignment.Stretch
		};

		pad.Children.Add(new TextBlock
		{
			Text = "Kích hoạt bản quyền",
			FontSize = 21.0,
			FontWeight = FontWeights.Bold
		});

		TextBlock verLine = new TextBlock
		{
			Text = "CA05 - Mở Rộng · phiên bản " + AppTelemetryService.AppVersion(),
			FontSize = 12.0,
			Margin = new Thickness(0.0, 2.0, 0.0, 10.0)
		};
		verLine.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		pad.Children.Add(verLine);

		if (!string.IsNullOrWhiteSpace(reason))
		{
			TextBlock reasonTxt = new TextBlock
			{
				Text = reason,
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
			};
			reasonTxt.SetResourceReference(TextBlock.ForegroundProperty, "ErrBrush");
			pad.Children.Add(reasonTxt);
		}

		TextBlock lblDev = new TextBlock
		{
			Text = "Mã thiết bị của bạn (gửi cho tác giả để được cấp key):",
			FontSize = 12.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		};
		lblDev.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		pad.Children.Add(lblDev);

		Grid devRow = new Grid { Margin = new Thickness(0.0, 0.0, 0.0, 4.0) };
		devRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
		devRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		devRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

		TextBox txtDev = new TextBox
		{
			Text = _deviceId,
			IsReadOnly = true,
			FontSize = 16.0,
			FontWeight = FontWeights.Bold,
			Padding = new Thickness(10.0, 6.0, 10.0, 6.0),
			VerticalContentAlignment = VerticalAlignment.Center
		};
		txtDev.SetResourceReference(FontFamilyProperty, "MonoFont");
		Grid.SetColumn(txtDev, 0);
		devRow.Children.Add(txtDev);

		Button btnCopy = new Button
		{
			Content = "Sao chép",
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			Cursor = Cursors.Hand
		};
		btnCopy.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				Clipboard.SetText(_deviceId);
				_txtCopied.Text = "✓ Đã sao chép";
			}
			catch (Exception)
			{
			}
		};
		Grid.SetColumn(btnCopy, 1);
		devRow.Children.Add(btnCopy);

		_txtCopied = new TextBlock
		{
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		_txtCopied.SetResourceReference(TextBlock.ForegroundProperty, "OkBrush");
		Grid.SetColumn(_txtCopied, 2);
		devRow.Children.Add(_txtCopied);

		pad.Children.Add(devRow);

		if (!string.IsNullOrWhiteSpace(desc))
		{
			TextBlock descTxt = new TextBlock
			{
				Text = desc,
				FontSize = 11.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
			};
			descTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			pad.Children.Add(descTxt);
		}

		TextBlock lblKey = new TextBlock
		{
			Text = "Nhập key được cấp:",
			FontSize = 12.0,
			Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
		};
		lblKey.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		pad.Children.Add(lblKey);

		_txtKey = new TextBox
		{
			Height = 88.0,
			FontSize = 12.5,
			AcceptsReturn = true,
			TextWrapping = TextWrapping.Wrap,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Padding = new Thickness(10.0, 8.0, 10.0, 8.0)
		};
		_txtKey.SetResourceReference(FontFamilyProperty, "MonoFont");
		pad.Children.Add(_txtKey);

		_chkRemember = new CheckBox
		{
			Content = "Ghi nhớ key trên thiết bị này (không phải nhập lại)",
			IsChecked = true,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
			FontSize = 12.5,
			Cursor = Cursors.Hand
		};
		pad.Children.Add(_chkRemember);

		_txtMsg = new TextBlock
		{
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			MinHeight = 18.0
		};
		_txtMsg.SetResourceReference(TextBlock.ForegroundProperty, "ErrBrush");
		pad.Children.Add(_txtMsg);

		StackPanel bar = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};

		Button btnActivate = new Button
		{
			Content = "Kích hoạt",
			Padding = new Thickness(24.0, 9.0, 24.0, 9.0),
			FontSize = 13.5,
			FontWeight = FontWeights.Bold,
			Cursor = Cursors.Hand,
			IsDefault = true
		};
		if (Application.Current?.TryFindResource("PrimaryButton") is Style primaryStyle)
		{
			btnActivate.Style = primaryStyle;
		}
		btnActivate.Click += (object s, RoutedEventArgs e) => Activate();
		bar.Children.Add(btnActivate);

		Button btnExit = new Button
		{
			Content = "Thoát",
			Padding = new Thickness(20.0, 9.0, 20.0, 9.0),
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0),
			FontSize = 13.0,
			Cursor = Cursors.Hand,
			IsCancel = true
		};
		btnExit.Click += (object s, RoutedEventArgs e) =>
		{
			DialogResult = false;
		};
		bar.Children.Add(btnExit);

		pad.Children.Add(bar);

		TextBlock contactTxt = new TextBlock
		{
			Text = "Liên hệ cấp key: Nguyễn Chí Công · 0333532607 - 0814923222 · nguyenchicong035@gmail.com",
			FontSize = 11.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
		};
		contactTxt.SetResourceReference(TextBlock.ForegroundProperty, "AccentDarkBrush");
		pad.Children.Add(contactTxt);

		Grid.SetColumn(pad, 1);
		layout.Children.Add(pad);
		Content = layout;

		Loaded += (object s, RoutedEventArgs e) => _txtKey.Focus();
	}

	private void Activate()
	{
		string key = (_txtKey.Text ?? "").Trim();
		var (ok, info, err) = SharedLicenseService.VerifyKey(key, _deviceId);
		if (!ok)
		{
			_txtMsg.Text = "✘ " + err;
			return;
		}
		if (_chkRemember.IsChecked == true)
		{
			try
			{
				SharedLicenseService.SaveKey(key);
			}
			catch (Exception ex)
			{
				AppDialog.Show(this, "Không lưu được key trên thiết bị (" + ex.Message + "). Lần sau sẽ phải nhập lại.", "CA05 - Mở Rộng", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
		}
		SharedLicenseService.SetCurrent(info, _deviceId);
		ActivatedInfo = info;
		DialogResult = true;
	}
}
