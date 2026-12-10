using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SysInfoWpf.Views;

namespace SysInfoWpf.Services.Licensing;

public sealed class HiddenAdminWindow : Window
{
	private delegate nint LowLevelKeyboardProc(int nCode, nint wParam, nint lParam);

	private static readonly byte[] Salt = new byte[16]
	{
		163, 86, 91, 203, 65, 252, 30, 84, 92, 167,
		85, 155, 169, 87, 107, 183
	};

	private static readonly byte[] Expected = new byte[32]
	{
		116, 10, 149, 62, 17, 154, 53, 104, 118, 136,
		170, 158, 103, 14, 65, 59, 85, 216, 137, 254,
		172, 69, 138, 135, 123, 37, 155, 139, 93, 3,
		9, 208
	};

	private const int Iterations = 600000;

	private static int _fails;

	private static DateTime _lockedUntil = DateTime.MinValue;

	private static bool _registered;

	private static HiddenAdminWindow _open;

	private const uint VK_Q = 81u;

	public static nint GateHwnd;

	private const int WH_KEYBOARD_LL = 13;

	private const int WM_KEYDOWN = 256;

	private const int WM_SYSKEYDOWN = 260;

	private const int WM_KEYUP = 257;

	private const int WM_SYSKEYUP = 261;

	private const int VK_CONTROL = 17;

	private const int VK_SHIFT = 16;

	private const int VK_MENU = 18;

	private const int VK_LCONTROL = 162;

	private const int VK_RCONTROL = 163;

	private const int VK_LSHIFT = 160;

	private const int VK_RSHIFT = 161;

	private const int VK_LMENU = 164;

	private const int VK_RMENU = 165;

	private static LowLevelKeyboardProc _hookProc;

	private static nint _hook;

	private static long _lastHookOpen;

	private static long _lastHookEmg;

	private static bool _ctrlDown;

	private static bool _shiftDown;

	private static bool _altDown;

	private static bool _emgOpen;

	private readonly PasswordBox _pwd = new PasswordBox
	{
		MinWidth = 220.0,
		Padding = new Thickness(6.0, 4.0, 6.0, 4.0)
	};

	private readonly TextBlock _msg = new TextBlock
	{
		Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
		TextWrapping = TextWrapping.Wrap
	};

	private readonly StackPanel _root = new StackPanel
	{
		Margin = new Thickness(20.0)
	};

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	private static bool GateOpen()
	{
		nint gateHwnd = GateHwnd;
		if (gateHwnd != IntPtr.Zero)
		{
			return GetForegroundWindow() == gateHwnd;
		}
		return false;
	}

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, nint hMod, uint dwThreadId);

	[DllImport("user32.dll")]
	private static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern nint GetModuleHandle(string lpModuleName);

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int vKey);

	private static int EmergencyVk()
	{
		try
		{
			char emergencyLetter = ShopLicenseService.Instance.EmergencyLetter;
			return (emergencyLetter >= 'A' && emergencyLetter <= 'Z') ? emergencyLetter : 'A';
		}
		catch (Exception)
		{
			return 65;
		}
	}

	public static async void TriggerEmergency(Window owner)
	{
		if (_emgOpen)
		{
			return;
		}
		_emgOpen = true;
		try
		{
			ShopLicenseService svc = ShopLicenseService.Instance;
			if (svc.Status.Kind == ShopStatusKind.Perpetual)
			{
				ToolsWindow.ShowFluentAlert(owner, "Kích hoạt tạm", "Đã có bản quyền vĩnh viễn", "Máy đang có bản quyền vĩnh viễn — không cần kích hoạt tạm.", isWarning: false);
				return;
			}
			if (!svc.EmergencyConfigured)
			{
				ToolsWindow.ShowFluentAlert(owner, "Kích hoạt tạm", "Chưa bật kích hoạt khẩn cấp", "Kích hoạt khẩn cấp chưa được quản trị viên bật cho phiên bản này. Hãy kết nối Internet để kích hoạt bản quyền.");
				return;
			}
			int num = svc.EmergencyLockSeconds();
			if (num > 0)
			{
				ToolsWindow.ShowFluentAlert(owner, "Kích hoạt tạm", "Đã khóa tạm", "Nhập sai quá nhiều lần. Thử lại sau " + (num + 59) / 60 + " phút.");
				return;
			}
			int days = svc.EmergencyDays;
			string emergencyHelp = svc.EmergencyHelp;
			string prompt = "Nhập mật khẩu để kích hoạt tạm " + days + " ngày." + (string.IsNullOrEmpty(emergencyHelp) ? "" : ("\n\n" + emergencyHelp));
			string pw = PromptPassword(owner, "CA05 — Kích hoạt tạm", prompt);
			if (pw != null)
			{
				if (!(await Task.Run(() => svc.VerifyEmergencyPassword(pw)).ConfigureAwait(continueOnCapturedContext: true)))
				{
					svc.EmergencyNoteWrong();
					ToolsWindow.ShowFluentAlert(owner, "Kích hoạt tạm", "Sai mật khẩu", "Mật khẩu không đúng.");
				}
				else
				{
					svc.EmergencyNoteOk();
					svc.GrantEmergencyDays(days);
					ToolsWindow.ShowFluentAlert(owner, "Kích hoạt tạm", "Thành công", "Đã kích hoạt tạm " + days + " ngày cho máy này.", isWarning: false);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("HiddenAdmin.Emergency", ex);
		}
		finally
		{
			_emgOpen = false;
		}
	}

	private static string PromptPassword(Window owner, string title, string prompt)
	{
		Window win = new Window
		{
			Title = title,
			Width = 400.0,
			SizeToContent = SizeToContent.Height,
			WindowStartupLocation = WindowStartupLocation.CenterScreen,
			ResizeMode = ResizeMode.NoResize,
			WindowStyle = WindowStyle.ToolWindow,
			Topmost = true,
			ShowInTaskbar = false
		};
		try
		{
			if (owner != null && owner.IsVisible)
			{
				win.Owner = owner;
			}
		}
		catch (Exception)
		{
		}
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(16.0)
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = prompt,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
			TextWrapping = TextWrapping.Wrap
		});
		PasswordBox pb = new PasswordBox
		{
			Padding = new Thickness(6.0),
			FontSize = 15.0
		};
		stackPanel.Children.Add(pb);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
		};
		string result = null;
		Button button = new Button
		{
			Content = "Kích hoạt",
			Padding = new Thickness(16.0, 6.0, 16.0, 6.0),
			IsDefault = true,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		Button element = new Button
		{
			Content = "Hủy",
			Padding = new Thickness(16.0, 6.0, 16.0, 6.0),
			IsCancel = true
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			result = pb.Password;
			win.DialogResult = true;
		};
		stackPanel2.Children.Add(button);
		stackPanel2.Children.Add(element);
		stackPanel.Children.Add(stackPanel2);
		win.Content = stackPanel;
		pb.Loaded += (object s, RoutedEventArgs e) =>
		{
			pb.Focus();
		};
		bool flag = false;
		try
		{
			flag = win.ShowDialog() == true;
		}
		catch (Exception)
		{
		}
		if (!flag)
		{
			return null;
		}
		return result;
	}

	public static void RegisterHotkey()
	{
		if (_registered)
		{
			return;
		}
		_registered = true;
		EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewKeyDownEvent, (KeyEventHandler)((object s, KeyEventArgs e) =>
		{
			if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == (ModifierKeys.Control | ModifierKeys.Shift) && (Keyboard.Modifiers & ModifierKeys.Alt) == 0 && GateOpen())
			{
				if (e.Key == Key.Q)
				{
					e.Handled = true;
					Open(s as Window);
				}
				else if (e.Key == (Key)(44 + (EmergencyVk() - 65)))
				{
					e.Handled = true;
					TriggerEmergency(s as Window);
				}
			}
		}));
		try
		{
			_hookProc = HookCallback;
			_hook = SetWindowsHookEx(13, _hookProc, GetModuleHandle(null), 0u);
		}
		catch (Exception ex)
		{
			Diag.Silent("HiddenAdmin.KbHook", ex);
		}
	}

	private static nint HookCallback(int nCode, nint wParam, nint lParam)
	{
		try
		{
			if (nCode >= 0)
			{
				int num = ((IntPtr)wParam).ToInt32();
				int num2 = Marshal.ReadInt32(lParam);
				bool flag = num == 256 || num == 260;
				bool flag2 = num == 257 || num == 261;
				if (flag | flag2)
				{
					bool flag3 = flag;
					switch (num2)
					{
					case 17:
					case 162:
					case 163:
						_ctrlDown = flag3;
						break;
					case 16:
					case 160:
					case 161:
						_shiftDown = flag3;
						break;
					case 18:
					case 164:
					case 165:
						_altDown = flag3;
						break;
					}
				}
				if (flag && GateOpen())
				{
					bool flag4 = _ctrlDown || (GetAsyncKeyState(17) & 0x8000) != 0;
					bool flag5 = _shiftDown || (GetAsyncKeyState(16) & 0x8000) != 0;
					bool flag6 = _altDown || (GetAsyncKeyState(18) & 0x8000) != 0;
					if (((num2 == 81) & flag4 & flag5) && !flag6)
					{
						long tickCount = Environment.TickCount64;
						if (tickCount - _lastHookOpen > 400)
						{
							_lastHookOpen = tickCount;
							Dispatcher dispatcher = Application.Current?.Dispatcher;
							Action action = () =>
							{
								Application current = Application.Current;
								Open((current != null && current.Windows.Count > 0) ? Application.Current.MainWindow : null);
							};
							if (dispatcher != null)
							{
								dispatcher.BeginInvoke(action, DispatcherPriority.Normal);
							}
							else
							{
								action();
							}
						}
						return new IntPtr(1);
					}
					if (((num2 == EmergencyVk()) & flag4 & flag5) && !flag6)
					{
						long tickCount2 = Environment.TickCount64;
						if (tickCount2 - _lastHookEmg > 600)
						{
							_lastHookEmg = tickCount2;
							Dispatcher dispatcher2 = Application.Current?.Dispatcher;
							Action action2 = () =>
							{
								Application current = Application.Current;
								TriggerEmergency((current != null && current.Windows.Count > 0) ? Application.Current.MainWindow : null);
							};
							if (dispatcher2 != null)
							{
								dispatcher2.BeginInvoke(action2, DispatcherPriority.Normal);
							}
							else
							{
								action2();
							}
						}
						return new IntPtr(1);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("HiddenAdmin.HookCb", ex);
		}
		return CallNextHookEx(_hook, nCode, wParam, lParam);
	}

	private static void Open(Window owner)
	{
		if (_open != null)
		{
			try
			{
				_open.Activate();
				return;
			}
			catch (Exception)
			{
				return;
			}
		}
		HiddenAdminWindow w = new HiddenAdminWindow();
		bool flag = false;
		try
		{
			if (owner != null && owner.IsLoaded && !(owner is HiddenAdminWindow))
			{
				w.Owner = owner;
				flag = true;
			}
		}
		catch (Exception)
		{
		}
		if (!flag)
		{
			try
			{
				w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
				w.ShowInTaskbar = false;
			}
			catch (Exception)
			{
			}
		}
		_open = w;
		w.Closed += (object? s, EventArgs e) =>
		{
			_open = null;
		};
		w.Show();
		try
		{
			w.Topmost = true;
			w.Activate();
			w.Dispatcher.BeginInvoke((Action)(() =>
			{
				try
				{
					w.Topmost = false;
				}
				catch (Exception)
				{
				}
			}), DispatcherPriority.ApplicationIdle);
		}
		catch (Exception)
		{
		}
	}

	private HiddenAdminWindow()
	{
		Title = "CA05 — Cài đặt ẩn";
		Width = 560.0;
		SizeToContent = SizeToContent.Height;
		ResizeMode = ResizeMode.NoResize;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		ShowInTaskbar = false;
		SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		SetResourceReference(Control.ForegroundProperty, "TextBrush");
		Content = _root;
		ShowLogin();
	}

	private void ShowLogin()
	{
		_root.Children.Clear();
		_root.Children.Add(new TextBlock
		{
			Text = "Cài đặt ẩn (chủ cửa hàng)",
			FontSize = 16.0,
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		});
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = "Mật khẩu:",
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		});
		stackPanel.Children.Add(_pwd);
		Button ok = new Button
		{
			Content = "Mở",
			Padding = new Thickness(16.0, 4.0, 16.0, 4.0),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			IsDefault = true
		};
		ok.Click += async (object s, RoutedEventArgs e) =>
		{
			await TryLoginAsync(ok);
		};
		stackPanel.Children.Add(ok);
		_root.Children.Add(stackPanel);
		_root.Children.Add(_msg);
		Loaded += (object s, RoutedEventArgs e) =>
		{
			_pwd.Focus();
		};
	}

	private async Task TryLoginAsync(Button ok)
	{
		if (DateTime.UtcNow < _lockedUntil)
		{
			_msg.Text = "Sai quá nhiều lần — thử lại sau " + Math.Ceiling((_lockedUntil - DateTime.UtcNow).TotalMinutes) + " phút.";
			return;
		}
		string pwd = _pwd.Password ?? "";
		_pwd.Clear();
		ok.IsEnabled = false;
		_msg.Text = "Đang kiểm tra…";
		bool flag = await Task.Run(() => CryptographicOperations.FixedTimeEquals(Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pwd), Salt, 600000, HashAlgorithmName.SHA256, 32), Expected));
		ok.IsEnabled = true;
		if (!flag)
		{
			_fails++;
			if (_fails >= 5)
			{
				_lockedUntil = DateTime.UtcNow.AddMinutes(5.0);
				_fails = 0;
			}
			_msg.Text = "Sai mật khẩu.";
			Diag.Log("HiddenAdmin", "Warn", "Sai mật khẩu cài đặt ẩn.");
		}
		else
		{
			_fails = 0;
			ShowPanel();
		}
	}

	private void ShowPanel()
	{
		_root.Children.Clear();
		_root.Children.Add(new TextBlock
		{
			Text = "Bản quyền trên máy này",
			FontSize = 16.0,
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		});
		TextBox info = new TextBox
		{
			IsReadOnly = true,
			TextWrapping = TextWrapping.Wrap,
			FontFamily = new FontFamily("Consolas, Segoe UI"),
			FontSize = 12.5,
			Padding = new Thickness(8.0),
			MinHeight = 190.0,
			Text = SafeInfo()
		};
		_root.Children.Add(info);
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		Button recheck = new Button
		{
			Content = "Kiểm tra lại ngay",
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 8.0)
		};
		recheck.Click += async (object s, RoutedEventArgs e) =>
		{
			recheck.IsEnabled = false;
			recheck.Content = "Đang kiểm tra…";
			try
			{
				await ShopLicenseService.Instance.TryActivateNowAsync();
			}
			catch (Exception ex)
			{
				Diag.Silent("HiddenAdmin.Recheck", ex);
			}
			recheck.IsEnabled = true;
			recheck.Content = "Kiểm tra lại ngay";
			info.Text = SafeInfo();
		};
		Button wifi = new Button
		{
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 8.0)
		};
		wifi.Content = (ShopLicenseService.Instance.WifiSuppressed ? "Bật lại bản quyền mạng + Ghost" : "Tạm tắt mạng + Ghost (chỉ chừa tài khoản)");
		wifi.Click += async (object s, RoutedEventArgs e) =>
		{
			bool wifiSuppressed = !ShopLicenseService.Instance.WifiSuppressed;
			wifi.IsEnabled = false;
			wifi.Content = "Đang áp dụng…";
			try
			{
				ShopLicenseService.Instance.SetWifiSuppressed(wifiSuppressed);
				await Task.Delay(2500);
			}
			catch (Exception ex)
			{
				Diag.Silent("HiddenAdmin.WifiToggle", ex);
			}
			wifi.IsEnabled = true;
			wifi.Content = (ShopLicenseService.Instance.WifiSuppressed ? "Bật lại bản quyền mạng + Ghost" : "Tạm tắt mạng + Ghost (chỉ chừa tài khoản)");
			info.Text = SafeInfo();
		};
		Button button = new Button
		{
			Content = "Xóa bản quyền trên máy này",
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 8.0)
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			if (ToolsWindow.ShowFluentConfirm(this, "Xóa TOÀN BỘ bản quyền trên máy này?", "Đưa máy về như MỚI CÀI (xóa cả key vĩnh viễn)", "Xóa sạch: lease, KEY vĩnh viễn, chính sách, dấu dùng thử và ghost/tối cao/tạm — ở mọi nơi lưu (file + registry + nơi ẩn).\nMọi tính năng cần bản quyền sẽ khóa lại cho tới khi kích hoạt lại.\nMáy cũng được đăng xuất tài khoản: không tự nhận lại quyền, chỉ đăng nhập lại hoặc nhập KEY mới mở lại.\nLưu ý: máy vẫn chiếm 1 chỗ trong tài khoản cho tới khi gỡ ở trang tài khoản.", "Xóa toàn bộ", isDanger: true))
			{
				ShopLicenseService.Instance.ResetAll();
				info.Text = SafeInfo();
			}
		};
		Button button2 = new Button
		{
			Content = "Đóng",
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			IsCancel = true
		};
		button2.Click += (object s, RoutedEventArgs e) =>
		{
			Close();
		};
		wrapPanel.Children.Add(recheck);
		wrapPanel.Children.Add(wifi);
		wrapPanel.Children.Add(button);
		wrapPanel.Children.Add(button2);
		_root.Children.Add(wrapPanel);
	}

	private static string SafeInfo()
	{
		try
		{
			return ShopLicenseService.Instance.DebugInfo();
		}
		catch (Exception ex)
		{
			Diag.Silent("HiddenAdmin.Info", ex);
			return "Không đọc được trạng thái bản quyền.";
		}
	}
}
