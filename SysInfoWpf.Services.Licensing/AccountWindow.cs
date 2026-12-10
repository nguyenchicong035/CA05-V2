using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Views;

namespace SysInfoWpf.Services.Licensing;

public sealed class AccountWindow : Window
{
	private sealed class UniformGrid2
	{
		public readonly Grid Grid = new Grid();

		public UniformGrid2()
		{
			Grid.ColumnDefinitions.Add(new ColumnDefinition());
			Grid.ColumnDefinitions.Add(new ColumnDefinition());
		}

		public void Add(UIElement e)
		{
			Grid.SetColumn(e, Grid.Children.Count);
			Grid.Children.Add(e);
		}
	}

	private enum NoteKind
	{
		None,
		Info,
		Ok,
		Error
	}

	private static AccountWindow _open;

	private const string StylesXaml = "\r\n<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>\r\n  <Style x:Key='AwPrimary' TargetType='Button'>\r\n    <Setter Property='Foreground' Value='{DynamicResource AwOnAccent}'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='FontSize' Value='14'/>\r\n    <Setter Property='Cursor' Value='Hand'/><Setter Property='MinHeight' Value='42'/>\r\n    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>\r\n      <Border x:Name='b' CornerRadius='10' Background='{DynamicResource AccentBrush}' Padding='16,8'>\r\n        <TextBlock Text='{TemplateBinding Content}' Foreground='{TemplateBinding Foreground}' FontWeight='SemiBold' HorizontalAlignment='Center' VerticalAlignment='Center' TextWrapping='Wrap' TextAlignment='Center'/></Border>\r\n      <ControlTemplate.Triggers>\r\n        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource AccentDarkBrush}'/></Trigger>\r\n        <Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.55'/></Trigger>\r\n      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>\r\n  </Style>\r\n  <Style x:Key='AwGhost' TargetType='Button'>\r\n    <Setter Property='Foreground' Value='{DynamicResource TextBrush}'/><Setter Property='FontSize' Value='13'/><Setter Property='Cursor' Value='Hand'/>\r\n    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>\r\n      <Border x:Name='b' CornerRadius='9' Background='Transparent' BorderBrush='{DynamicResource LineBrush}' BorderThickness='1' Padding='12,7'>\r\n        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>\r\n      <ControlTemplate.Triggers>\r\n        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource HoverBrush}'/></Trigger>\r\n        <Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.55'/></Trigger>\r\n      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>\r\n  </Style>\r\n  <Style x:Key='AwLink' TargetType='Button'>\r\n    <Setter Property='Foreground' Value='{DynamicResource AccentBrush}'/><Setter Property='FontSize' Value='12.5'/><Setter Property='Cursor' Value='Hand'/>\r\n    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>\r\n      <TextBlock x:Name='t' Text='{TemplateBinding Content}' Foreground='{TemplateBinding Foreground}' FontFamily='{TemplateBinding FontFamily}' FontSize='{TemplateBinding FontSize}' VerticalAlignment='Center'/>\r\n      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='TextDecorations' Value='Underline'/></Trigger></ControlTemplate.Triggers>\r\n    </ControlTemplate></Setter.Value></Setter>\r\n  </Style>\r\n  <Style x:Key='AwSeg' TargetType='RadioButton'>\r\n    <Setter Property='Foreground' Value='{DynamicResource TextMutedBrush}'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='FontSize' Value='13'/><Setter Property='Cursor' Value='Hand'/>\r\n    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>\r\n      <Border x:Name='b' CornerRadius='8' Background='Transparent' Padding='10,7'>\r\n        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>\r\n      <ControlTemplate.Triggers>\r\n        <Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource SurfaceBrush}'/><Setter Property='Foreground' Value='{DynamicResource TextBrush}'/></Trigger>\r\n      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>\r\n  </Style>\r\n  <Style x:Key='AwBox' TargetType='Control'>\r\n    <Setter Property='Background' Value='Transparent'/><Setter Property='BorderThickness' Value='0'/><Setter Property='FontSize' Value='14'/>\r\n    <Setter Property='Foreground' Value='{DynamicResource TextBrush}'/><Setter Property='VerticalContentAlignment' Value='Center'/><Setter Property='Padding' Value='2,0'/>\r\n  </Style>\r\n  <Style TargetType='TextBox' BasedOn='{StaticResource AwBox}'><Setter Property='CaretBrush' Value='{DynamicResource TextBrush}'/></Style>\r\n  <Style TargetType='PasswordBox' BasedOn='{StaticResource AwBox}'><Setter Property='CaretBrush' Value='{DynamicResource TextBrush}'/></Style>\r\n</ResourceDictionary>";

	private bool _register;

	private bool _busy;

	private readonly TextBox _email = new TextBox();

	private readonly TextBox _name = new TextBox
	{
		MaxLength = 120
	};

	private readonly PasswordBox _pwd = new PasswordBox();

	private readonly TextBox _pwdShown = new TextBox
	{
		Visibility = Visibility.Collapsed
	};

	private readonly PasswordBox _pwd2 = new PasswordBox();

	private readonly TextBox _code = new TextBox
	{
		MaxLength = 7
	};

	private readonly Button _sendCode = new Button
	{
		Content = "Gửi mã"
	};

	private readonly Button _go = new Button
	{
		IsDefault = true
	};

	private readonly RadioButton _tabLogin = new RadioButton
	{
		Content = "Đăng nhập",
		GroupName = "aw",
		IsChecked = true
	};

	private readonly RadioButton _tabReg = new RadioButton
	{
		Content = "Tạo tài khoản",
		GroupName = "aw"
	};

	private readonly TextBox _cap = new TextBox
	{
		MaxLength = 6,
		CharacterCasing = CharacterCasing.Upper
	};

	private readonly Image _capImg = new Image
	{
		Width = 130.0,
		Height = 38.0,
		Stretch = Stretch.Fill,
		Cursor = Cursors.Hand,
		ToolTip = "Bấm để đổi ảnh khác"
	};

	private string _capId = "";

	private readonly FrameworkElement _nameRow;

	private readonly FrameworkElement _codeRow;

	private readonly FrameworkElement _pwd2Row;

	private readonly FrameworkElement _capRow;

	private readonly StackPanel _keySection = new StackPanel();

	private readonly Button _google = new Button();

	private readonly TextBlock _googleTxt = new TextBlock
	{
		Text = GoogleText,
		VerticalAlignment = VerticalAlignment.Center
	};

	private CancellationTokenSource _googleCts;

	private readonly Border _note = new Border
	{
		CornerRadius = new CornerRadius(10.0),
		Padding = new Thickness(12.0, 9.0, 12.0, 9.0),
		Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
		Visibility = Visibility.Collapsed
	};

	private readonly TextBlock _noteText = new TextBlock
	{
		TextWrapping = TextWrapping.Wrap,
		FontSize = 12.5
	};

	private readonly Border _pill = new Border
	{
		CornerRadius = new CornerRadius(20.0),
		Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
		HorizontalAlignment = HorizontalAlignment.Left,
		Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
	};

	private readonly TextBlock _pillText = new TextBlock
	{
		FontSize = 12.0,
		FontWeight = FontWeights.SemiBold
	};

	private readonly ContentControl _body = new ContentControl();

	private readonly FrameworkElement _form;

	private readonly DispatcherTimer _cooldown = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(1L)
	};

	private int _cooldownLeft;

	private const double NarrowWidth = 440.0;

	private const double WideWidth = 800.0;

	private static string GoogleText => L("Tiếp tục bằng Google", "Continue with Google");

	private static string EmailFile => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SysInfo", "account_email.txt");

	internal static string NameFile => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SysInfo", "account_name.txt");

	private string Password
	{
		get
		{
			if (_pwdShown.Visibility != Visibility.Visible)
			{
				return _pwd.Password;
			}
			return _pwdShown.Text;
		}
	}

	private string CapText => (_cap.Text ?? "").Replace(" ", "").Trim();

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
		try
		{
			if (_open != null)
			{
				_open.Activate();
				return;
			}
			AccountWindow accountWindow = new AccountWindow();
			if (owner != null && owner.IsLoaded && owner.IsVisible)
			{
				accountWindow.Owner = owner;
				accountWindow.WindowStartupLocation = WindowStartupLocation.CenterOwner;
			}
			_open = accountWindow;
			accountWindow.Closed += (object? s, EventArgs e) =>
			{
				_open = null;
			};
			accountWindow.Show();
		}
		catch (Exception ex)
		{
			Diag.Silent("AccountWindow.Show", ex);
		}
	}

	private static FrameworkElement GoogleLogo()
	{
		Canvas c = new Canvas
		{
			Width = 48.0,
			Height = 48.0
		};
		P("#EA4335", "M24 9.5c3.54 0 6.71 1.22 9.21 3.6l6.85-6.85C35.9 2.38 30.47 0 24 0 14.62 0 6.51 5.38 2.56 13.22l7.98 6.19C12.43 13.72 17.74 9.5 24 9.5z");
		P("#4285F4", "M46.98 24.55c0-1.57-.15-3.09-.38-4.55H24v9.02h12.94c-.58 2.96-2.26 5.48-4.78 7.18l7.73 6c4.51-4.18 7.09-10.36 7.09-17.65z");
		P("#FBBC05", "M10.53 28.59c-.48-1.45-.76-2.99-.76-4.59s.27-3.14.76-4.59l-7.98-6.19C.92 16.46 0 20.12 0 24c0 3.88.92 7.54 2.56 10.78l7.97-6.19z");
		P("#34A853", "M24 48c6.48 0 11.93-2.13 15.89-5.81l-7.73-6c-2.15 1.45-4.92 2.3-8.16 2.3-6.26 0-11.57-4.22-13.47-9.91l-7.98 6.19C6.51 42.62 14.62 48 24 48z");
		return new Viewbox
		{
			Width = 18.0,
			Height = 18.0,
			Child = c,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		void P(string color, string data)
		{
			c.Children.Add(new System.Windows.Shapes.Path
			{
				Fill = (Brush)new BrushConverter().ConvertFromString(color),
				Data = Geometry.Parse(data)
			});
		}
	}

	private static void SaveAccount(string email, string name)
	{
		try
		{
			Directory.CreateDirectory(System.IO.Path.GetDirectoryName(EmailFile));
			File.WriteAllText(EmailFile, email);
			File.WriteAllText(NameFile, (name ?? "").Trim());
		}
		catch (Exception)
		{
		}
	}

	private AccountWindow()
	{
		Title = "CA05 - Tài khoản";
		Width = 440.0;
		SizeToContent = SizeToContent.Height;
		ResizeMode = ResizeMode.NoResize;
		WindowStartupLocation = WindowStartupLocation.CenterScreen;
		SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		SetResourceReference(Control.ForegroundProperty, "TextBrush");
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		try
		{
			Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse("\r\n<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>\r\n  <Style x:Key='AwPrimary' TargetType='Button'>\r\n    <Setter Property='Foreground' Value='{DynamicResource AwOnAccent}'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='FontSize' Value='14'/>\r\n    <Setter Property='Cursor' Value='Hand'/><Setter Property='MinHeight' Value='42'/>\r\n    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>\r\n      <Border x:Name='b' CornerRadius='10' Background='{DynamicResource AccentBrush}' Padding='16,8'>\r\n        <TextBlock Text='{TemplateBinding Content}' Foreground='{TemplateBinding Foreground}' FontWeight='SemiBold' HorizontalAlignment='Center' VerticalAlignment='Center' TextWrapping='Wrap' TextAlignment='Center'/></Border>\r\n      <ControlTemplate.Triggers>\r\n        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource AccentDarkBrush}'/></Trigger>\r\n        <Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.55'/></Trigger>\r\n      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>\r\n  </Style>\r\n  <Style x:Key='AwGhost' TargetType='Button'>\r\n    <Setter Property='Foreground' Value='{DynamicResource TextBrush}'/><Setter Property='FontSize' Value='13'/><Setter Property='Cursor' Value='Hand'/>\r\n    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>\r\n      <Border x:Name='b' CornerRadius='9' Background='Transparent' BorderBrush='{DynamicResource LineBrush}' BorderThickness='1' Padding='12,7'>\r\n        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>\r\n      <ControlTemplate.Triggers>\r\n        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource HoverBrush}'/></Trigger>\r\n        <Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.55'/></Trigger>\r\n      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>\r\n  </Style>\r\n  <Style x:Key='AwLink' TargetType='Button'>\r\n    <Setter Property='Foreground' Value='{DynamicResource AccentBrush}'/><Setter Property='FontSize' Value='12.5'/><Setter Property='Cursor' Value='Hand'/>\r\n    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>\r\n      <TextBlock x:Name='t' Text='{TemplateBinding Content}' Foreground='{TemplateBinding Foreground}' FontFamily='{TemplateBinding FontFamily}' FontSize='{TemplateBinding FontSize}' VerticalAlignment='Center'/>\r\n      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='TextDecorations' Value='Underline'/></Trigger></ControlTemplate.Triggers>\r\n    </ControlTemplate></Setter.Value></Setter>\r\n  </Style>\r\n  <Style x:Key='AwSeg' TargetType='RadioButton'>\r\n    <Setter Property='Foreground' Value='{DynamicResource TextMutedBrush}'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='FontSize' Value='13'/><Setter Property='Cursor' Value='Hand'/>\r\n    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>\r\n      <Border x:Name='b' CornerRadius='8' Background='Transparent' Padding='10,7'>\r\n        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>\r\n      <ControlTemplate.Triggers>\r\n        <Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource SurfaceBrush}'/><Setter Property='Foreground' Value='{DynamicResource TextBrush}'/></Trigger>\r\n      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>\r\n  </Style>\r\n  <Style x:Key='AwBox' TargetType='Control'>\r\n    <Setter Property='Background' Value='Transparent'/><Setter Property='BorderThickness' Value='0'/><Setter Property='FontSize' Value='14'/>\r\n    <Setter Property='Foreground' Value='{DynamicResource TextBrush}'/><Setter Property='VerticalContentAlignment' Value='Center'/><Setter Property='Padding' Value='2,0'/>\r\n  </Style>\r\n  <Style TargetType='TextBox' BasedOn='{StaticResource AwBox}'><Setter Property='CaretBrush' Value='{DynamicResource TextBrush}'/></Style>\r\n  <Style TargetType='PasswordBox' BasedOn='{StaticResource AwBox}'><Setter Property='CaretBrush' Value='{DynamicResource TextBrush}'/></Style>\r\n</ResourceDictionary>"));
		}
		catch (Exception ex)
		{
			Diag.Silent("AccountWindow.Styles", ex);
		}
		UpdateOnAccent();
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(22.0, 16.0, 22.0, 14.0)
		};
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition()
			}
		};
		Border border = new Border
		{
			Width = 46.0,
			Height = 46.0,
			CornerRadius = new CornerRadius(8.0),
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top
		};
		border.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
		TextBlock textBlock = new TextBlock
		{
			Text = "\ue192",
			FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = 22.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
		border.Child = textBlock;
		grid.Children.Add(border);
		StackPanel stackPanel2 = new StackPanel
		{
			Children = { (UIElement)new TextBlock
			{
				Text = "Kích hoạt CA05",
				FontSize = 20.0,
				FontWeight = FontWeights.SemiBold
			} }
		};
		_pill.Child = _pillText;
		stackPanel2.Children.Add(_pill);
		Grid.SetColumn(stackPanel2, 1);
		grid.Children.Add(stackPanel2);
		stackPanel.Children.Add(grid);
		StackPanel stackPanel3 = new StackPanel
		{
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		Border border2 = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(4.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		border2.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
		UniformGrid2 uniformGrid = new UniformGrid2();
		_tabLogin.SetResourceReference(FrameworkElement.StyleProperty, "AwSeg");
		_tabReg.SetResourceReference(FrameworkElement.StyleProperty, "AwSeg");
		uniformGrid.Add(_tabLogin);
		uniformGrid.Add(_tabReg);
		border2.Child = uniformGrid.Grid;
		_tabLogin.Checked += (object s, RoutedEventArgs e) =>
		{
			SetMode(register: false);
		};
		_tabReg.Checked += (object s, RoutedEventArgs e) =>
		{
			SetMode(register: true);
		};
		stackPanel3.Children.Add(border2);
		_google.SetResourceReference(FrameworkElement.StyleProperty, "AwGhost");
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		stackPanel4.Children.Add(GoogleLogo());
		stackPanel4.Children.Add(_googleTxt);
		_google.Content = stackPanel4;
		_google.Click += async (object s, RoutedEventArgs e) =>
		{
			await GoogleAsync();
		};
		stackPanel3.Children.Add(_google);
		TextBlock textBlock2 = new TextBlock
		{
			Text = L("— hoặc dùng email & mật khẩu —", "— or use email & password —"),
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 8.0, 0.0, 8.0),
			FontSize = 12.5
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel3.Children.Add(textBlock2);
		stackPanel3.Children.Add(Field("Email", Input(_email, "email@cua-ban.com")));
		Grid grid2 = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition(),
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			},
			Children = { (UIElement)Input(_cap, "Chữ trong ảnh") }
		};
		Border element = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			ClipToBounds = true,
			Child = _capImg,
			Background = Brushes.White
		};
		Grid.SetColumn(element, 1);
		grid2.Children.Add(element);
		_capImg.MouseLeftButtonUp += async (object s, MouseButtonEventArgs e) =>
		{
			await LoadCaptchaAsync();
		};
		_cap.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			SyncSendEnabled();
		};
		_capRow = Field("Nhập 5 ký tự trong ảnh (chống spam)", grid2);
		stackPanel3.Children.Add(_capRow);
		_sendCode.SetResourceReference(FrameworkElement.StyleProperty, "AwGhost");
		_sendCode.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		_sendCode.Click += async (object s, RoutedEventArgs e) =>
		{
			await SendCodeAsync();
		};
		Grid grid3 = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition(),
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			},
			Children = { (UIElement)Input(_code, "6 số trong email") }
		};
		Grid.SetColumn(_sendCode, 1);
		grid3.Children.Add(_sendCode);
		_codeRow = Field("Mã xác thực email", grid3);
		stackPanel3.Children.Add(_codeRow);
		_nameRow = Field("Tên của bạn (tùy chọn)", Input(_name, "Nguyễn Văn A"));
		stackPanel3.Children.Add(_nameRow);
		Grid grid4 = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition(),
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			}
		};
		Grid element2 = new Grid
		{
			Children = 
			{
				(UIElement)_pwd,
				(UIElement)_pwdShown
			}
		};
		grid4.Children.Add(element2);
		Button button = new Button
		{
			Content = "\ue7b3",
			FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			ToolTip = "Hiện / ẩn mật khẩu",
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
			Padding = new Thickness(4.0)
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "AwLink");
		button.Click += (object s, RoutedEventArgs e) =>
		{
			TogglePassword();
		};
		Grid.SetColumn(button, 1);
		grid4.Children.Add(button);
		Button right = null;
		stackPanel3.Children.Add(Field("Mật khẩu", Box(grid4), right));
		_pwd2Row = Field("Nhập lại mật khẩu", Box(_pwd2));
		stackPanel3.Children.Add(_pwd2Row);
		_go.SetResourceReference(FrameworkElement.StyleProperty, "AwPrimary");
		_go.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		_go.Click += async (object s, RoutedEventArgs e) =>
		{
			await GoAsync();
		};
		stackPanel3.Children.Add(_go);
		_note.Child = _noteText;
		stackPanel3.Children.Add(_note);
		
		
		_form = stackPanel3;
		_body.Content = stackPanel3;
		stackPanel.Children.Add(_body);
		Content = new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			MaxHeight = SystemParameters.WorkArea.Height - 40.0
		};
		try
		{
			if (File.Exists(EmailFile))
			{
				_email.Text = File.ReadAllText(EmailFile).Trim();
			}
		}
		catch (Exception)
		{
		}
		_cooldown.Tick += (object? s, EventArgs e) =>
		{
			TickCooldown();
		};
		ShopLicenseService.Instance.Activated += OnActivated;
		PrefsSyncService sync = PrefsSyncService.Current;
		if (sync != null)
		{
			sync.LanguageRestartSuggested += OnSyncLanguage;
		}
		Closed += (object? s, EventArgs e) =>
		{
			ShopLicenseService.Instance.Activated -= OnActivated;
			_cooldown.Stop();
			if (sync != null)
			{
				sync.LanguageRestartSuggested -= OnSyncLanguage;
			}
		};
		SetMode(register: false);
		RefreshStatus();
		Loaded += async (object s, RoutedEventArgs e) =>
		{
			UpdateOnAccent();
			if (string.IsNullOrEmpty(_email.Text))
			{
				_email.Focus();
			}
			else
			{
				_pwd.Focus();
			}
			try
			{
				await ShopLicenseService.Instance.TryActivateNowAsync();
			}
			catch (Exception ex3)
			{
				Diag.Silent("AccountWindow.SilentCheck", ex3);
			}
			RefreshStatus();
		};
	}

	private static Border Box(UIElement inner)
	{
		Border b = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(10.0, 0.0, 8.0, 0.0),
			MinHeight = 34.0,
			Child = inner
		};
		b.SetResourceReference(Border.BackgroundProperty, "InputBgBrush");
		b.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		if (inner is FrameworkElement frameworkElement)
		{
			frameworkElement.VerticalAlignment = VerticalAlignment.Center;
		}
		b.IsKeyboardFocusWithinChanged += (object s, DependencyPropertyChangedEventArgs e) =>
		{
			b.SetResourceReference(Border.BorderBrushProperty, ((bool)e.NewValue) ? "AccentBrush" : "LineBrush");
		};
		return b;
	}

	private static Border Input(TextBox tb, string placeholder)
	{
		Grid grid = new Grid();
		TextBlock hint = new TextBlock
		{
			Text = placeholder,
			FontSize = 14.0,
			IsHitTestVisible = false,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(4.0, 0.0, 0.0, 0.0),
			Opacity = 0.6
		};
		hint.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		tb.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			hint.Visibility = ((!string.IsNullOrEmpty(tb.Text)) ? Visibility.Collapsed : Visibility.Visible);
		};
		hint.Visibility = ((!string.IsNullOrEmpty(tb.Text)) ? Visibility.Collapsed : Visibility.Visible);
		grid.Children.Add(hint);
		grid.Children.Add(tb);
		return Box(grid);
	}

	private static FrameworkElement Field(string label, FrameworkElement control, FrameworkElement right = null)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 3.0),
			LastChildFill = true
		};
		if (right != null)
		{
			DockPanel.SetDock(right, Dock.Right);
			dockPanel.Children.Add(right);
		}
		TextBlock textBlock = new TextBlock
		{
			Text = label,
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		dockPanel.Children.Add(textBlock);
		stackPanel.Children.Add(dockPanel);
		stackPanel.Children.Add(control);
		return stackPanel;
	}

	private Button LinkButton(string text, string url)
	{
		Button button = new Button();
		button.Content = text;
		button.Margin = new Thickness(4.0, 0.0, 4.0, 0.0);
		button.SetResourceReference(FrameworkElement.StyleProperty, "AwLink");
		button.Click += (object s, RoutedEventArgs e) =>
		{
			OpenUrl(url);
		};
		return button;
	}

	private static TextBlock Dot()
	{
		TextBlock textBlock = new TextBlock();
		textBlock.Text = "·";
		textBlock.Margin = new Thickness(4.0, 0.0, 4.0, 0.0);
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		return textBlock;
	}

	private static void OpenUrl(string url)
	{
		try
		{
			Process.Start(new ProcessStartInfo(url)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			Diag.Silent("AccountWindow.Url", ex);
		}
	}

	private void TogglePassword()
	{
		if (_pwdShown.Visibility != Visibility.Visible)
		{
			_pwdShown.Text = _pwd.Password;
			_pwdShown.Visibility = Visibility.Visible;
			_pwd.Visibility = Visibility.Collapsed;
			_pwdShown.Focus();
			_pwdShown.CaretIndex = _pwdShown.Text.Length;
		}
		else
		{
			_pwd.Password = _pwdShown.Text;
			_pwdShown.Text = "";
			_pwdShown.Visibility = Visibility.Collapsed;
			_pwd.Visibility = Visibility.Visible;
			_pwd.Focus();
		}
	}

	private void SetMode(bool register)
	{
		_register = register;
		_nameRow.Visibility = ((!register) ? Visibility.Collapsed : Visibility.Visible);
		_codeRow.Visibility = ((!register) ? Visibility.Collapsed : Visibility.Visible);
		_capRow.Visibility = ((!register) ? Visibility.Collapsed : Visibility.Visible);
		if (register && _capId.Length == 0)
		{
			LoadCaptchaAsync();
		}
		SyncSendEnabled();
		_pwd2Row.Visibility = ((!register) ? Visibility.Collapsed : Visibility.Visible);
		_keySection.Visibility = (register ? Visibility.Collapsed : Visibility.Visible);
		_go.Content = (register ? "Tạo tài khoản" : "Đăng nhập");
		Note("", NoteKind.None);
	}

	private void RefreshStatus()
	{
		try
		{
			bool isActive = ShopLicenseService.Instance.Status.IsActive;
			_pillText.Text = (isActive ? ("● " + ShopLicenseService.Instance.StatusText) : "● Chưa kích hoạt");
			_pill.SetResourceReference(Border.BackgroundProperty, isActive ? "OkBgBrush" : "WarnBgBrush");
			_pillText.SetResourceReference(TextBlock.ForegroundProperty, isActive ? "OkBrush" : "WarnBrush");
		}
		catch (Exception ex)
		{
			Diag.Silent("AccountWindow.Status", ex);
		}
	}

	private void Note(string text, NoteKind kind)
	{
		_note.Visibility = ((kind == NoteKind.None || string.IsNullOrEmpty(text)) ? Visibility.Collapsed : Visibility.Visible);
		_noteText.Text = text ?? "";
		string name = kind switch
		{
			NoteKind.Error => "ErrBgBrush", 
			NoteKind.Ok => "OkBgBrush", 
			_ => "AccentSoftBrush", 
		};
		string name2 = kind switch
		{
			NoteKind.Error => "ErrBrush", 
			NoteKind.Ok => "OkBrush", 
			_ => "AccentDarkBrush", 
		};
		_note.SetResourceReference(Border.BackgroundProperty, name);
		_noteText.SetResourceReference(TextBlock.ForegroundProperty, name2);
	}

	private void UpdateOnAccent()
	{
		bool flag = TryFindResource("AccentBrush") is SolidColorBrush { Color: var color } solidColorBrush && (double)(int)color.R * 0.299 + (double)(int)solidColorBrush.Color.G * 0.587 + (double)(int)solidColorBrush.Color.B * 0.114 > 150.0;
		Resources["AwOnAccent"] = new SolidColorBrush(flag ? Color.FromRgb(11, 18, 32) : Colors.White);
	}

	private static bool LooksLikeEmail(string s)
	{
		return Regex.IsMatch(s ?? "", "^[^@\\s]+@[^@\\s]+\\.[^@\\s]{2,}$");
	}

	private async Task SendCodeAsync()
	{
		string text = (_email.Text ?? "").Trim();
		if (!LooksLikeEmail(text))
		{
			Note("Nhập email đúng định dạng trước khi bấm Gửi mã.", NoteKind.Error);
			_email.Focus();
			return;
		}
		if (CapText.Length < 5)
		{
			Note("Nhập 5 ký tự trong ảnh trước khi bấm Gửi mã.", NoteKind.Error);
			_cap.Focus();
			return;
		}
		_sendCode.IsEnabled = false;
		_sendCode.Content = "Đang gửi…";
		(bool, string) tuple;
		try
		{
			tuple = await ShopLicenseService.Instance.SendEmailCodeAsync(text, _capId, CapText);
		}
		catch (Exception ex)
		{
			Diag.Silent("AccountWindow.SendCode", ex);
			tuple = (false, "Không gửi được mã - thử lại.");
		}
		Note(tuple.Item2, tuple.Item1 ? NoteKind.Info : NoteKind.Error);
		_cap.Text = "";
		LoadCaptchaAsync();
		if (tuple.Item1)
		{
			_code.Focus();
			_cooldownLeft = 60;
			TickCooldown();
			_cooldown.Start();
		}
		else
		{
			_sendCode.Content = "Gửi mã";
			SyncSendEnabled();
			_cap.Focus();
		}
	}

	private void SyncSendEnabled()
	{
		if (!_cooldown.IsEnabled)
		{
			_sendCode.IsEnabled = CapText.Length >= 5 && _capId.Length > 0;
		}
	}

	private async Task LoadCaptchaAsync()
	{
		(string, byte[]) tuple;
		try
		{
			tuple = await ShopLicenseService.Instance.GetCaptchaAsync();
		}
		catch (Exception ex)
		{
			Diag.Silent("AccountWindow.Captcha", ex);
			tuple = ("", null);
		}
		_capId = tuple.Item1 ?? "";
		if (tuple.Item2 != null)
		{
			try
			{
				BitmapImage bitmapImage = new BitmapImage();
				using (MemoryStream streamSource = new MemoryStream(tuple.Item2))
				{
					bitmapImage.BeginInit();
					bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
					bitmapImage.StreamSource = streamSource;
					bitmapImage.EndInit();
				}
				bitmapImage.Freeze();
				_capImg.Source = bitmapImage;
			}
			catch (Exception ex2)
			{
				Diag.Silent("AccountWindow.CaptchaImg", ex2);
			}
		}
		else
		{
			Note("Không tải được ảnh chống spam - kiểm tra Internet rồi bấm vào ô ảnh để thử lại.", NoteKind.Error);
		}
		SyncSendEnabled();
	}

	private void TickCooldown()
	{
		if (_cooldownLeft <= 0)
		{
			_cooldown.Stop();
			_sendCode.Content = "Gửi lại mã";
			SyncSendEnabled();
		}
		else
		{
			_sendCode.Content = "Gửi lại (" + _cooldownLeft + "s)";
			_cooldownLeft--;
		}
	}

	private async Task GoAsync()
	{
		if (_busy)
		{
			return;
		}
		string email = (_email.Text ?? "").Trim();
		string text = Password ?? "";
		if (!LooksLikeEmail(email))
		{
			Note("Email chưa đúng định dạng.", NoteKind.Error);
			_email.Focus();
			return;
		}
		if (text.Length < 8)
		{
			Note("Mật khẩu tối thiểu 8 ký tự.", NoteKind.Error);
			return;
		}
		if (_register && !string.Equals(text, _pwd2.Password ?? "", StringComparison.Ordinal))
		{
			Note("Hai lần nhập mật khẩu không giống nhau.", NoteKind.Error);
			return;
		}
		_busy = true;
		_go.IsEnabled = false;
		object old = _go.Content;
		_go.Content = (_register ? "Đang tạo tài khoản…" : "Đang đăng nhập…");
		Note("", NoteKind.None);
		ShopLicenseService.AccountResult accountResult;
		try
		{
			accountResult = await ShopLicenseService.Instance.SignInAsync(email, text, _register, _name.Text ?? "", _code.Text ?? "");
		}
		catch (Exception ex)
		{
			Diag.Silent("AccountWindow.Go", ex);
			accountResult = new ShopLicenseService.AccountResult
			{
				Message = "Lỗi không xác định - thử lại."
			};
		}
		finally
		{
			_busy = false;
			_go.IsEnabled = true;
			_go.Content = old;
		}
		RefreshStatus();
		if (accountResult.Activated || accountResult.Reason == "no_license")
		{
			PrefsSyncService.Current?.AfterSignInAsync();
		}
		if (accountResult.Reason != "input" && accountResult.Reason != "login")
		{
			SaveAccount(email, accountResult.DisplayName);
			_pwd.Clear();
			_pwd2.Clear();
			_pwdShown.Text = "";
		}
		if (accountResult.Activated)
		{
			ShowActivatedPanel(accountResult.Plan, accountResult.DevicesUsed, accountResult.MaxDevices);
		}
		else if (accountResult.Reason == "no_license")
		{
			ShowAwaitPayment(email);
		}
		else if (accountResult.Reason == "device_limit")
		{
			ShowDeviceLimit(accountResult);
		}
		else
		{
			Note(accountResult.Message, NoteKind.Error);
		}
	}

	private async Task GoogleAsync()
	{
		if (_googleCts != null)
		{
			_googleCts.Cancel();
		}
		else
		{
			if (_busy)
			{
				return;
			}
			_busy = true;
			_googleCts = new CancellationTokenSource();
			_go.IsEnabled = false;
			_googleTxt.Text = L("Đang chờ đăng nhập trên trình duyệt… (bấm để huỷ)", "Waiting for sign-in in the browser… (click to cancel)");
			Note(L("Đã mở trình duyệt - chọn tài khoản Google rồi quay lại đây.", "Browser opened - choose your Google account, then come back here."), NoteKind.None);
			ShopLicenseService.AccountResult accountResult;
			try
			{
				accountResult = await ShopLicenseService.Instance.SignInWithGoogleAsync(OpenUrl, _googleCts.Token);
			}
			catch (Exception ex)
			{
				Diag.Silent("AccountWindow.Google", ex);
				accountResult = new ShopLicenseService.AccountResult
				{
					Message = "Lỗi không xác định - thử lại."
				};
			}
			finally
			{
				_googleCts.Dispose();
				_googleCts = null;
				_busy = false;
				_go.IsEnabled = true;
				_googleTxt.Text = GoogleText;
			}
			RefreshStatus();
			try
			{
				Activate();
			}
			catch
			{
			}
			if (accountResult.Activated || accountResult.Reason == "no_license")
			{
				PrefsSyncService.Current?.AfterSignInAsync();
			}
			if (accountResult.Email.Length > 0)
			{
				_email.Text = accountResult.Email;
				SaveAccount(accountResult.Email, accountResult.DisplayName);
			}
			if (accountResult.Activated)
			{
				ShowActivatedPanel(accountResult.Plan, accountResult.DevicesUsed, accountResult.MaxDevices);
			}
			else if (accountResult.Reason == "no_license")
			{
				ShowAwaitPayment((accountResult.Email.Length > 0) ? accountResult.Email : (_email.Text ?? ""));
			}
			else if (accountResult.Reason == "device_limit")
			{
				ShowDeviceLimit(accountResult);
			}
			else
			{
				Note(accountResult.Message, (!(accountResult.Reason == "input")) ? NoteKind.Error : NoteKind.None);
			}
		}
	}

	private async Task KeyGoAsync(TextBox keyBox, Button btn)
	{
		if (_busy)
		{
			return;
		}
		string text = (keyBox.Text ?? "").Trim();
		if (text.Length < 6)
		{
			Note("Hãy nhập mã bản quyền (KEY).", NoteKind.Error);
			keyBox.Focus();
			return;
		}
		_busy = true;
		btn.IsEnabled = false;
		object old = btn.Content;
		btn.Content = "Đang kích hoạt…";
		Note("", NoteKind.None);
		ShopLicenseService.KeyResult keyResult;
		try
		{
			keyResult = await ShopLicenseService.Instance.ActivateKeyAsync(text);
		}
		catch (Exception ex)
		{
			Diag.Silent("AccountWindow.Key", ex);
			keyResult = new ShopLicenseService.KeyResult
			{
				Error = "Lỗi không xác định - thử lại."
			};
		}
		finally
		{
			_busy = false;
			btn.IsEnabled = true;
			btn.Content = old;
		}
		RefreshStatus();
		if (keyResult.Ok)
		{
			ShowActivatedPanel(keyResult.Plan, keyResult.DevicesUsed, keyResult.MaxDevices);
		}
		else
		{
			Note("✗ " + keyResult.Error, NoteKind.Error);
		}
	}

	private void OnActivated(ShopStatus st)
	{
		try
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				RefreshStatus();
				ShowActivatedPanel("", 0, 0);
			}));
		}
		catch (Exception ex)
		{
			Diag.Silent("AccountWindow.OnActivated", ex);
		}
	}

	private StackPanel ResultPanel(string glyph, string brushKey, string bgKey, string title, string text)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 20.0, 0.0, 0.0)
		};
		Border border = new Border
		{
			Width = 64.0,
			Height = 64.0,
			CornerRadius = new CornerRadius(32.0),
			HorizontalAlignment = HorizontalAlignment.Center
		};
		border.SetResourceReference(Border.BackgroundProperty, bgKey);
		TextBlock textBlock = new TextBlock
		{
			Text = glyph,
			FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = 28.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
		border.Child = textBlock;
		stackPanel.Children.Add(border);
		stackPanel.Children.Add(new TextBlock
		{
			Text = title,
			FontSize = 18.0,
			FontWeight = FontWeights.SemiBold,
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 12.0, 0.0, 6.0),
			TextAlignment = TextAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		});
		TextBlock textBlock2 = new TextBlock
		{
			Text = text,
			FontSize = 13.0,
			TextAlignment = TextAlignment.Center,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 16.0)
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock2);
		return stackPanel;
	}

	private void ShowActivatedPanel(string plan, int used, int max)
	{
		string text = ShopLicenseService.Instance.StatusText;
		if (!string.IsNullOrEmpty(plan))
		{
			text = plan + " · " + text;
		}
		if (max > 0)
		{
			text = text + "\nĐang dùng " + used + "/" + max + " máy của tài khoản.";
		}
		StackPanel stackPanel = ResultPanel("\ue73e", "OkBrush", "OkBgBrush", "Đã kích hoạt", text);
		Button button = new Button
		{
			Content = "Bắt đầu sử dụng"
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "AwPrimary");
		button.IsDefault = true;
		button.Click += (object s, RoutedEventArgs e) =>
		{
			Close();
		};
		stackPanel.Children.Add(button);
		Button button2 = new Button
		{
			Content = L("Đăng nhập tài khoản khác", "Sign In With Another Account"),
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		button2.SetResourceReference(FrameworkElement.StyleProperty, "AwGhost");
		button2.Click += (object s, RoutedEventArgs e) =>
		{
			SetWide(wide: false);
			_body.Content = _form;
			SetMode(register: false);
			_pwd.Clear();
			if (string.IsNullOrEmpty(_email.Text))
			{
				_email.Focus();
			}
			else
			{
				_pwd.Focus();
			}
		};
		stackPanel.Children.Add(button2);
		FrameworkElement frameworkElement = SyncBlock();
		if (frameworkElement.Visibility == Visibility.Collapsed)
		{
			stackPanel.Children.Add(frameworkElement);
			_body.Content = stackPanel;
			return;
		}
		stackPanel.VerticalAlignment = VerticalAlignment.Center;
		frameworkElement.Margin = new Thickness(22.0, 20.0, 0.0, 0.0);
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.Children.Add(stackPanel);
		Grid.SetColumn(frameworkElement, 1);
		grid.Children.Add(frameworkElement);
		SetWide(wide: true);
		_body.Content = grid;
	}

	internal static async void OpenPortal(string to)
	{
		string url = "https://hoangngocquanganh.com/qa98/portal/go.php?to=" + Uri.EscapeDataString(to);
		try
		{
			PrefsSyncService current = PrefsSyncService.Current;
			if (current != null)
			{
				string text = await current.WebLoginCodeAsync().ConfigureAwait(continueOnCapturedContext: true);
				if (text.Length > 0)
				{
					url = url + "&c=" + text;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AccountWindow.OpenPortal", ex);
		}
		AppTelemetryService.OpenUrl(url);
	}

	private void SetWide(bool wide)
	{
		double num = (wide ? 800.0 : 440.0);
		if (!(Math.Abs(Width - num) < 1.0))
		{
			if (IsLoaded)
			{
				Left += (Width - num) / 2.0;
			}
			Width = num;
		}
	}

	private void OnSyncLanguage(string lang)
	{
		try
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				LanguageSwitch.Request(lang);
			}));
		}
		catch (Exception ex)
		{
			Diag.Silent("AccountWindow.SyncLang", ex);
		}
	}

	private FrameworkElement SyncBlock()
	{
		PrefsSyncService svc = PrefsSyncService.Current;
		Border border = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(12.0, 10.0, 12.0, 10.0),
			Margin = new Thickness(0.0, 16.0, 0.0, 0.0),
			BorderThickness = new Thickness(1.0)
		};
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		if (svc == null)
		{
			border.Visibility = Visibility.Collapsed;
			return border;
		}
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new TextBlock
		{
			Text = L("Đồng bộ tuỳ chọn", "Settings Sync"),
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold
		});
		CheckBox toggle = new CheckBox
		{
			Content = L("Tự lưu vào tài khoản", "Save to account automatically"),
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		toggle.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		stackPanel.Children.Add(toggle);
		TextBlock status = new TextBlock
		{
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		stackPanel.Children.Add(status);
		TextBlock last = new TextBlock
		{
			FontSize = 12.0,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		last.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(last);
		TextBlock textBlock = new TextBlock
		{
			Text = L("Chỉ gửi các lựa chọn giao diện; không gửi đường dẫn, thông tin phần cứng, mật khẩu.", "Only interface choices are sent - no paths, hardware details or passwords."),
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock);
		TextBlock help = new TextBlock
		{
			Text = PrefsSyncService.HelpText,
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed
		};
		help.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(help);
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		Button now = new Button
		{
			Content = L("Đồng bộ ngay", "Sync Now")
		};
		now.SetResourceReference(FrameworkElement.StyleProperty, "AwGhost");
		Button wipe = new Button
		{
			Content = L("Xoá dữ liệu trên máy chủ", "Delete Server Data"),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		wipe.SetResourceReference(FrameworkElement.StyleProperty, "AwLink");
		Button more = new Button
		{
			Content = L("Chi tiết", "Details"),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		more.SetResourceReference(FrameworkElement.StyleProperty, "AwLink");
		more.Click += (object s, RoutedEventArgs e) =>
		{
			bool flag = help.Visibility != Visibility.Visible;
			help.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			more.Content = (flag ? L("Ẩn chi tiết", "Hide Details") : L("Chi tiết", "Details"));
		};
		wrapPanel.Children.Add(now);
		wrapPanel.Children.Add(wipe);
		wrapPanel.Children.Add(more);
		stackPanel.Children.Add(wrapPanel);
		border.Child = stackPanel;
		string note = null;
		Action onState = () =>
		{
			try
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					note = null;
					Refresh();
				}));
			}
			catch (Exception ex)
			{
				Diag.Silent("AccountWindow.SyncState", ex);
			}
		};
		border.Loaded += (object s, RoutedEventArgs e) =>
		{
			svc.StateChanged -= onState;
			svc.StateChanged += onState;
			Refresh();
		};
		border.Unloaded += (object s, RoutedEventArgs e) =>
		{
			svc.StateChanged -= onState;
		};
		toggle.Click += (object s, RoutedEventArgs e) =>
		{
			svc.Enabled = toggle.IsChecked == true;
			note = null;
			Refresh();
		};
		now.Click += async (object s, RoutedEventArgs e) =>
		{
			note = null;
			try
			{
				await svc.SyncNowAsync();
			}
			catch (Exception ex)
			{
				Diag.Silent("AccountWindow.SyncNow", ex);
			}
			Refresh();
		};
		wipe.Click += async (object s, RoutedEventArgs e) =>
		{
			if (AppDialog.Show(this, L("Xoá toàn bộ tuỳ chọn đã đồng bộ của tài khoản trên máy chủ?\n\nTuỳ chọn trên máy này vẫn giữ nguyên, đồng bộ trên máy này sẽ tắt.", "Delete all synced settings of this account from the server?\n\nSettings on this PC are kept; sync on this PC will be turned off."), L("Xoá dữ liệu đồng bộ", "Delete Sync Data"), MessageBoxButton.YesNo, MessageBoxImage.Exclamation, MessageBoxResult.No) == MessageBoxResult.Yes)
			{
				wipe.IsEnabled = false;
				bool ok = false;
				try
				{
					ok = await svc.WipeServerAsync();
				}
				catch (Exception ex)
				{
					Diag.Silent("AccountWindow.Wipe", ex);
				}
				wipe.IsEnabled = true;
				note = (ok ? L("Đã xoá dữ liệu trên máy chủ và tắt đồng bộ trên máy này.", "Server data deleted and sync turned off on this PC.") : L("Chưa xoá được - kiểm tra mạng rồi thử lại.", "Could not delete - check the network and try again."));
				Refresh();
			}
		};
		return border;
		void Refresh()
		{
			toggle.IsChecked = svc.Enabled;
			status.Text = note ?? svc.StatusText;
			last.Text = svc.LastSyncText;
			now.IsEnabled = svc.Enabled && svc.State != SyncState.Syncing;
		}
	}

	private void ShowAwaitPayment(string email)
	{
		ShopLicenseService.Instance.WatchForPayment();
		StackPanel stackPanel = ResultPanel("\ue8c7", "AccentBrush", "AccentSoftBrush", "Tài khoản chưa có gói", L(email + "\nChọn gói trên trang web vừa mở. Gói được kích hoạt là máy này TỰ mở khóa (thường dưới 2 phút) - cứ để cửa sổ này mở.", email + "\nChoose a plan on the web page that just opened. Once the plan is active, this PC unlocks AUTOMATICALLY (usually under 2 minutes) - keep this window open."));
		Button button = new Button
		{
			Content = L("Chọn gói", "Choose Plan")
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "AwPrimary");
		button.Click += (object s, RoutedEventArgs e) =>
		{
			/* mua gói: đã gỡ bỏ */
		};
		stackPanel.Children.Add(button);
		TextBlock textBlock = new TextBlock
		{
			Text = L("Đang chờ kích hoạt gói…", "Waiting for plan activation…"),
			FontSize = 12.5,
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock);
		Button button2 = new Button
		{
			Content = "Dùng tài khoản khác",
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Center
		};
		button2.SetResourceReference(FrameworkElement.StyleProperty, "AwLink");
		button2.Click += (object s, RoutedEventArgs e) =>
		{
			_body.Content = _form;
		};
		stackPanel.Children.Add(button2);
		_body.Content = stackPanel;
		/* mua gói: đã gỡ bỏ */
	}

	private void ShowDeviceLimit(ShopLicenseService.AccountResult r)
	{
		StackPanel stackPanel = ResultPanel("\ue7f4", "WarnBrush", "WarnBgBrush", "Tài khoản đã dùng đủ " + r.MaxDevices + " máy", "Gỡ một máy cũ trên trang tài khoản rồi bấm Thử lại.");
		Border border = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(12.0, 8.0, 12.0, 8.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0),
			BorderThickness = new Thickness(1.0)
		};
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		StackPanel stackPanel2 = new StackPanel();
		foreach (string device in r.Devices)
		{
			stackPanel2.Children.Add(new TextBlock
			{
				Text = "\ue7f8  " + device,
				FontSize = 13.0,
				Margin = new Thickness(0.0, 3.0, 0.0, 3.0),
				TextWrapping = TextWrapping.Wrap
			});
		}
		border.Child = stackPanel2;
		if (r.Devices.Count > 0)
		{
			stackPanel.Children.Add(border);
		}
		Button button = new Button
		{
			Content = "Gỡ máy cũ trên web"
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "AwPrimary");
		button.Click += (object s, RoutedEventArgs e) =>
		{
			OpenPortal("devices");
		};
		stackPanel.Children.Add(button);
		Button button2 = new Button
		{
			Content = "Thử lại",
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		button2.SetResourceReference(FrameworkElement.StyleProperty, "AwGhost");
		button2.Click += (object s, RoutedEventArgs e) =>
		{
			_body.Content = _form;
			Note("Đã gỡ máy cũ? Nhập lại mật khẩu rồi bấm Đăng nhập.", NoteKind.Info);
			_pwd.Focus();
		};
		stackPanel.Children.Add(button2);
		_body.Content = stackPanel;
	}
}
