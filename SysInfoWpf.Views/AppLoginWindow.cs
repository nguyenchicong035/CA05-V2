using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class AppLoginWindow : Window
{
	private readonly Border _rightHost = new Border();

	private readonly DispatcherTimer _lockTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(1.0)
	};

	private bool _setupMode;

	private bool _otherDevice;

	private Button _btnGo;

	private TextBlock _txtMsg;

	private PasswordBox _pwBox;

	private TextBox _pwText;

	private PasswordBox _confirmBox;

	private TextBox _confirmText;

	private CheckBox _chkShow;

	private readonly bool _allowCancelOnly;

	public static bool ShowLogin(Window owner = null, bool forceSetupMode = false)
	{
		AppLoginWindow win = new AppLoginWindow(forceSetupMode);
		if (owner != null)
		{
			win.Owner = owner;
			win.WindowStartupLocation = WindowStartupLocation.CenterOwner;
		}
		return win.ShowDialog() == true;
	}

	private AppLoginWindow(bool forceSetupMode)
	{
		_allowCancelOnly = forceSetupMode;
		AppLockService.LockStatus st = AppLockService.GetStatus();
		_setupMode = forceSetupMode || st != AppLockService.LockStatus.Login;
		_otherDevice = !forceSetupMode && st == AppLockService.LockStatus.OtherDevice;

		Title = "CA05 - Mở Rộng – Đăng nhập";
		Width = 760.0;
		Height = 520.0;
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

		Border left = LicenseActivationWindow.BuildBrandColumn("Bảo vệ truy cập phần mềm.\nMật khẩu gắn theo thiết bị.");
		Grid.SetColumn(left, 0);
		layout.Children.Add(left);

		Grid.SetColumn(_rightHost, 1);
		layout.Children.Add(_rightHost);
		Content = layout;

		_lockTimer.Tick += (object? s, EventArgs e) => UpdateLockCountdown();
		Closed += (object? s, EventArgs e) => _lockTimer.Stop();

		BuildForm();
	}

	private string GetPassword()
	{
		return (_chkShow.IsChecked == true) ? (_pwText.Text ?? "") : (_pwBox.Password ?? "");
	}

	private string GetConfirmPassword()
	{
		if (_confirmBox == null || _confirmText == null)
		{
			return "";
		}
		return (_chkShow.IsChecked == true) ? (_confirmText.Text ?? "") : (_confirmBox.Password ?? "");
	}

	private void ClearPassword()
	{
		_pwBox.Password = "";
		_pwText.Text = "";
	}

	private void BuildForm()
	{
		_lockTimer.Stop();
		StackPanel pad = new StackPanel
		{
			Margin = new Thickness(32.0, 34.0, 32.0, 26.0),
			VerticalAlignment = VerticalAlignment.Center
		};

		string title = _otherDevice ? "Đặt mật khẩu cho thiết bị này" : (_setupMode ? "Đặt mật khẩu mở phần mềm" : "Đăng nhập");
		pad.Children.Add(new TextBlock
		{
			Text = title,
			FontSize = 22.0,
			FontWeight = FontWeights.Bold
		});

		string hintText = _otherDevice
			? "⚠ Cấu hình đăng nhập hiện có thuộc thiết bị khác. Hãy đặt mật khẩu mới để dùng trên thiết bị này."
			: (_setupMode
				? "Lần đầu sử dụng: đặt mật khẩu để bảo vệ khi mở CA05 - Mở Rộng. Mật khẩu gắn với thiết bị hiện tại."
				: "Nhập mật khẩu để mở phần mềm CA05 - Mở Rộng.");
		TextBlock hint = new TextBlock
		{
			Text = hintText,
			FontSize = 12.5,
			FontWeight = _otherDevice ? FontWeights.SemiBold : FontWeights.Normal,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 18.0),
			LineHeight = 18.0
		};
		hint.SetResourceReference(TextBlock.ForegroundProperty, _otherDevice ? "ErrBrush" : "TextMutedBrush");
		pad.Children.Add(hint);

		pad.Children.Add(new TextBlock
		{
			Text = "Mật khẩu",
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(0.0, 0.0, 0.0, 5.0)
		});

		_pwBox = new PasswordBox
		{
			FontSize = 14.0,
			Padding = new Thickness(10.0, 7.0, 10.0, 7.0)
		};
		_pwText = new TextBox
		{
			FontSize = 14.0,
			Padding = new Thickness(10.0, 7.0, 10.0, 7.0),
			Visibility = Visibility.Collapsed
		};
		Grid pwHost = new Grid { Margin = new Thickness(0.0, 0.0, 0.0, 12.0) };
		pwHost.Children.Add(_pwBox);
		pwHost.Children.Add(_pwText);
		pad.Children.Add(pwHost);

		if (_setupMode)
		{
			pad.Children.Add(new TextBlock
			{
				Text = "Nhập lại mật khẩu",
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold,
				Margin = new Thickness(0.0, 0.0, 0.0, 5.0)
			});
			_confirmBox = new PasswordBox
			{
				FontSize = 14.0,
				Padding = new Thickness(10.0, 7.0, 10.0, 7.0)
			};
			_confirmText = new TextBox
			{
				FontSize = 14.0,
				Padding = new Thickness(10.0, 7.0, 10.0, 7.0),
				Visibility = Visibility.Collapsed
			};
			Grid cfHost = new Grid { Margin = new Thickness(0.0, 0.0, 0.0, 10.0) };
			cfHost.Children.Add(_confirmBox);
			cfHost.Children.Add(_confirmText);
			pad.Children.Add(cfHost);
		}
		else
		{
			_confirmBox = null;
			_confirmText = null;
		}

		_chkShow = new CheckBox
		{
			Content = "Hiện mật khẩu",
			FontSize = 12.5,
			Cursor = Cursors.Hand
		};
		_chkShow.Checked += (object s, RoutedEventArgs e) => SyncShowPassword(show: true);
		_chkShow.Unchecked += (object s, RoutedEventArgs e) => SyncShowPassword(show: false);
		pad.Children.Add(_chkShow);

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

		_btnGo = new Button
		{
			Content = _setupMode ? "Đặt mật khẩu & vào phần mềm" : "Đăng nhập",
			Padding = new Thickness(20.0, 10.0, 20.0, 10.0),
			FontSize = 14.0,
			FontWeight = FontWeights.Bold,
			Margin = new Thickness(0.0, 14.0, 0.0, 10.0),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			Cursor = Cursors.Hand,
			IsDefault = true
		};
		if (Application.Current?.TryFindResource("PrimaryButton") is Style primaryStyle)
		{
			_btnGo.Style = primaryStyle;
		}
		_btnGo.Click += (object s, RoutedEventArgs e) => Submit();
		pad.Children.Add(_btnGo);

		if (_allowCancelOnly)
		{
			Button btnCancel = new Button
			{
				Content = "Hủy",
				Padding = new Thickness(16.0, 8.0, 16.0, 8.0),
				HorizontalAlignment = HorizontalAlignment.Stretch,
				Cursor = Cursors.Hand,
				IsCancel = true
			};
			btnCancel.Click += (object s, RoutedEventArgs e) => DialogResult = false;
			pad.Children.Add(btnCancel);
		}
		else if (!_setupMode)
		{
			TextBlock forgot = new TextBlock
			{
				Text = "Quên mật khẩu? Đặt lại trên thiết bị này",
				FontSize = 12.5,
				Cursor = Cursors.Hand,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
				HorizontalAlignment = HorizontalAlignment.Left
			};
			forgot.SetResourceReference(TextBlock.ForegroundProperty, "AccentDarkBrush");
			forgot.MouseEnter += (object s, MouseEventArgs e) => forgot.TextDecorations = TextDecorations.Underline;
			forgot.MouseLeave += (object s, MouseEventArgs e) => forgot.TextDecorations = null;
			forgot.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				if (AppDialog.Show(this, "Đặt lại mật khẩu đăng nhập trên thiết bị này?\n\nChỉ mật khẩu mở phần mềm được đặt lại; dữ liệu và bản quyền không bị ảnh hưởng.", "CA05 - Mở Rộng", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
				{
					AppLockService.Reset();
					_setupMode = true;
					_otherDevice = false;
					BuildForm();
				}
			};
			pad.Children.Add(forgot);
		}

		_rightHost.Child = pad;
		Dispatcher.BeginInvoke((Action)(() => _pwBox.Focus()));

		if (!_setupMode && AppLockService.LockedSeconds() > 0)
		{
			StartLockCountdown();
		}
	}

	private void SyncShowPassword(bool show)
	{
		if (show)
		{
			_pwText.Text = _pwBox.Password;
			_pwBox.Visibility = Visibility.Collapsed;
			_pwText.Visibility = Visibility.Visible;
			if (_confirmBox != null && _confirmText != null)
			{
				_confirmText.Text = _confirmBox.Password;
				_confirmBox.Visibility = Visibility.Collapsed;
				_confirmText.Visibility = Visibility.Visible;
			}
			_pwText.Focus();
			_pwText.CaretIndex = _pwText.Text.Length;
		}
		else
		{
			_pwBox.Password = _pwText.Text;
			_pwText.Visibility = Visibility.Collapsed;
			_pwBox.Visibility = Visibility.Visible;
			if (_confirmBox != null && _confirmText != null)
			{
				_confirmBox.Password = _confirmText.Text;
				_confirmText.Visibility = Visibility.Collapsed;
				_confirmBox.Visibility = Visibility.Visible;
			}
			_pwBox.Focus();
		}
	}

	private void Submit()
	{
		if (_setupMode)
		{
			string pw = GetPassword();
			if (pw.Length < AppLockService.MinPasswordLength)
			{
				_txtMsg.Text = $"Mật khẩu cần ít nhất {AppLockService.MinPasswordLength} ký tự.";
				return;
			}
			if (!string.Equals(pw, GetConfirmPassword(), StringComparison.Ordinal))
			{
				_txtMsg.Text = "Hai lần nhập mật khẩu chưa khớp.";
				return;
			}
			AppLockService.SetPassword(pw);
			DialogResult = true;
			return;
		}
		int locked = AppLockService.LockedSeconds();
		if (locked > 0)
		{
			StartLockCountdown();
			return;
		}
		if (AppLockService.Verify(GetPassword()))
		{
			DialogResult = true;
			return;
		}
		ClearPassword();
		if (_chkShow.IsChecked == true)
		{
			_pwText.Focus();
		}
		else
		{
			_pwBox.Focus();
		}
		if (AppLockService.LockedSeconds() > 0)
		{
			StartLockCountdown();
		}
		else
		{
			_txtMsg.Text = "Sai mật khẩu.";
		}
	}

	private void StartLockCountdown()
	{
		UpdateLockCountdown();
		_lockTimer.Start();
	}

	private void UpdateLockCountdown()
	{
		int s = AppLockService.LockedSeconds();
		if (s <= 0)
		{
			_lockTimer.Stop();
			_btnGo.IsEnabled = true;
			_txtMsg.Text = "";
			return;
		}
		_btnGo.IsEnabled = false;
		_txtMsg.Text = $"⛔ Nhập sai nhiều lần. Tạm khóa {s} giây để chống dò mật khẩu.";
	}
}
