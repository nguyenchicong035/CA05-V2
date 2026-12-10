using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class BatterySaverWindow : Window
{
	private sealed class Win11ToggleSwitch : Border
	{
		private readonly Border _track;

		private readonly Ellipse _thumb;

		private readonly TextBlock _lblState;

		private bool _isOn;

		public string OnText { get; set; } = "Đang bật";

		public string OffText { get; set; } = "Đang tắt";

		public bool IsOn => _isOn;

		public event Action<bool> Toggled;

		public Win11ToggleSwitch()
		{
			Cursor = Cursors.Hand;
			Background = Brushes.Transparent;
			Padding = new Thickness(2.0);
			MinWidth = 150.0;
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				VerticalAlignment = VerticalAlignment.Center
			};
			_lblState = new TextBlock
			{
				FontSize = 13.0,
				FontWeight = FontWeights.SemiBold,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
			};
			_track = new Border
			{
				Width = 44.0,
				Height = 22.0,
				CornerRadius = new CornerRadius(11.0),
				BorderThickness = new Thickness(1.0),
				Padding = new Thickness(3.0, 0.0, 3.0, 0.0)
			};
			_thumb = new Ellipse
			{
				Width = 14.0,
				Height = 14.0,
				VerticalAlignment = VerticalAlignment.Center,
				HorizontalAlignment = HorizontalAlignment.Left
			};
			_track.Child = _thumb;
			stackPanel.Children.Add(_track);
			stackPanel.Children.Add(_lblState);
			Child = stackPanel;
			MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				e.Handled = true;
				SetState(!_isOn);
				Toggled?.Invoke(_isOn);
			};
			UpdateVisual();
		}

		public void SetState(bool on)
		{
			_isOn = on;
			UpdateVisual();
		}

		private void UpdateVisual()
		{
			_lblState.Text = (_isOn ? OnText : OffText);
			if (_isOn)
			{
				_track.SetResourceReference(Border.BackgroundProperty, "HubAccentBrush");
				_track.SetResourceReference(Border.BorderBrushProperty, "HubAccentBrush");
				_thumb.SetResourceReference(Shape.FillProperty, "CheckTickBrush");
				_thumb.HorizontalAlignment = HorizontalAlignment.Right;
				_lblState.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			}
			else
			{
				_track.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
				_track.SetResourceReference(Border.BorderBrushProperty, "TextMutedBrush");
				_thumb.SetResourceReference(Shape.FillProperty, "TextMutedBrush");
				_thumb.HorizontalAlignment = HorizontalAlignment.Left;
				_lblState.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			}
		}
	}

	private static BatterySaverWindow _activeInstance;

	private readonly Action _onAppliedCallback;

	private bool _suppressEvents;

	private bool _busy;

	private Button _btnHeroOneClick;

	private HelpDot _helpTurbo;

	private HelpDot _helpSaver;

	private HelpDot _helpLowBat;

	private Border _pillRegState;

	private TextBlock _txtRegState;

	private Win11ToggleSwitch _swTurboBatteryOff;

	private ComboBox _cbBoostDc;

	private ComboBox _cbBoostAc;

	private Win11ToggleSwitch _swEnergySaver;

	private ComboBox _cbSaverThreshold;

	private CheckBox _chkLowerBrightness;

	private Border _pillLowBatState;

	private TextBlock _txtLowBatState;

	private Win11ToggleSwitch _swLowBatProtect;

	private TextBlock _txtLowBatCurrentStatus;

	private CheckBox _chkShowAdvancedLowBat;

	private Border _pnlAdvancedLowBat;

	private TextBox _txtCustomLowPct;

	private TextBox _txtCustomReservePct;

	private TextBox _txtCustomCritPct;

	private Border _statusBanner;

	private TextBlock _txtStatusBanner;

	private static bool IsEn => LanguageManager.IsEnglish;

	private static string L(string vi, string en)
	{
		if (!IsEn)
		{
			return vi;
		}
		return en;
	}

	public static void Open(Window owner = null)
	{
		ShowDialogOn(owner ?? Application.Current?.MainWindow);
	}

	public static void ShowDialogOn(Window owner, Action onChanged = null)
	{
		try
		{
			if (_activeInstance != null && _activeInstance.IsLoaded)
			{
				if (_activeInstance.WindowState == WindowState.Minimized)
				{
					_activeInstance.WindowState = WindowState.Normal;
				}
				_activeInstance.Activate();
				_activeInstance.Focus();
				return;
			}
			BatterySaverWindow win = new BatterySaverWindow(onChanged);
			if (owner != null && owner.IsLoaded && owner.IsVisible)
			{
				win.Owner = owner;
				win.WindowStartupLocation = WindowStartupLocation.CenterOwner;
			}
			else
			{
				win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
			}
			_activeInstance = win;
			win.Closed += (object? s, EventArgs e) =>
			{
				try
				{
					HnqaDetailHost.Close();
				}
				catch (Exception ex2)
				{
					Diag.Silent("BatterySaverWindow.CloseDetailHost", ex2);
				}
				if (_activeInstance == win)
				{
					_activeInstance = null;
				}
			};
			win.ShowDialog();
		}
		catch (Exception ex)
		{
			Diag.Silent("BatterySaverWindow.ShowDialogOn", ex);
		}
	}

	public BatterySaverWindow(Action onAppliedCallback = null)
	{
		_onAppliedCallback = onAppliedCallback;
		Title = L("Tiết kiệm pin & Bảo vệ pin", "Battery Saver & Protection");
		Width = 720.0;
		SizeToContent = SizeToContent.Height;
		MinWidth = 640.0;
		MaxWidth = 760.0;
		ResizeMode = ResizeMode.NoResize;
		ShowInTaskbar = false;
		DialogSizing.ClampMaxSize(this);
		FontFamily = (Application.Current?.TryFindResource("UiFont") as FontFamily) ?? new FontFamily("Segoe UI, Tahoma, Arial");
		FontSize = 13.0;
		TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
		TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
		UseLayoutRounding = true;
		SnapsToDevicePixels = true;
		SetResourceReference(Control.BackgroundProperty, "HubCanvasBrush");
		SetResourceReference(Control.ForegroundProperty, "TextBrush");
		SourceInitialized += (object? s, EventArgs e) =>
		{
			Win11Chrome.Apply(this);
		};
		PreviewKeyDown += (object s, KeyEventArgs e) =>
		{
			if (e.Key == Key.Escape && !_busy)
			{
				e.Handled = true;
				Close();
			}
		};
		Content = BuildLayout();
		Loaded += async (object s, RoutedEventArgs e) =>
		{
			await ReloadStateAsync();
			if (!_swTurboBatteryOff.IsOn)
			{
				_suppressEvents = true;
				_swTurboBatteryOff.SetState(on: true);
				SelectBoostCombo(_cbBoostDc, ProcessorBoostMode.Disabled);
				_suppressEvents = false;
				await ApplyTurboBoostAsync();
			}
		};
	}

	private UIElement BuildLayout()
	{
		Grid grid = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition
				{
					Height = new GridLength(1.0, GridUnitType.Star)
				},
				new RowDefinition
				{
					Height = GridLength.Auto
				}
			}
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(20.0, 18.0, 20.0, 6.0)
		};
		stackPanel.Children.Add(BuildTopOneClickBanner());
		stackPanel.Children.Add(BuildTurboCard());
		stackPanel.Children.Add(BuildEnergySaverCard());
		stackPanel.Children.Add(BuildLowBatteryCard());
		ScrollViewer element = new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Content = stackPanel
		};
		grid.Children.Add(element);
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(20.0, 8.0, 20.0, 16.0)
		};
		Grid.SetRow(stackPanel2, 1);
		grid.Children.Add(stackPanel2);
		_statusBanner = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(12.0, 8.0, 12.0, 8.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0),
			BorderThickness = new Thickness(1.0),
			Visibility = Visibility.Collapsed
		};
		_txtStatusBanner = new TextBlock
		{
			FontSize = 13.0,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		};
		_statusBanner.Child = _txtStatusBanner;
		stackPanel2.Children.Add(_statusBanner);
		stackPanel2.Children.Add(BuildFooter());
		return grid;
	}

	private UIElement BuildTopOneClickBanner()
	{
		Border border = new Border();
		border.CornerRadius = new CornerRadius(12.0);
		border.Padding = new Thickness(18.0, 16.0, 18.0, 16.0);
		border.Margin = new Thickness(0.0, 0.0, 0.0, 14.0);
		border.BorderThickness = new Thickness(1.0);
		border.SetResourceReference(Border.BackgroundProperty, "HubAccentSoftBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "HubInfoBorderBrush");
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				}
			},
			RowDefinitions = 
			{
				new RowDefinition
				{
					Height = GridLength.Auto
				},
				new RowDefinition
				{
					Height = GridLength.Auto
				}
			}
		};
		Border border2 = new Border
		{
			Width = 44.0,
			Height = 44.0,
			CornerRadius = new CornerRadius(10.0),
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top
		};
		border2.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		border2.Child = new Image
		{
			Width = 24.0,
			Height = 24.0,
			Source = Icons.Get("bat"),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		Grid.SetColumn(border2, 0);
		grid.Children.Add(border2);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock textBlock = new TextBlock
		{
			Text = L("Tối ưu Tiết kiệm pin & Bảo vệ pin", "Battery Saver & Protection"),
			FontSize = 17.0,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel.Children.Add(textBlock);
		TextBlock textBlock2 = new TextBlock
		{
			Text = L("Bấm nút bên dưới để tự động tắt Turbo khi dùng pin, bật Tiết kiệm pin luôn luôn và bật báo pin yếu sớm (hoặc tự gạt từng mục bên dưới).", "Click the button below to disable Turbo on battery, set Energy Saver to Always, and enable early low-battery alerts (or toggle each item below)."),
			FontSize = 12.5,
			LineHeight = 18.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "HubSubTextBrush");
		stackPanel.Children.Add(textBlock2);
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		_btnHeroOneClick = new Button
		{
			Content = L("⚡ Tối ưu toàn bộ (1-Click)", "⚡ Optimize All (1-Click)"),
			ToolTip = L("Tự động thực hiện cả 3 mục: Tắt Turbo khi dùng pin + Bật Tiết kiệm pin Luôn luôn (100%) + Bật Cảnh báo pin yếu sớm, sau đó hiện bảng báo cáo kết quả chi tiết", "Automatically apply all 3 settings and show a detailed completion report"),
			HorizontalAlignment = HorizontalAlignment.Left,
			MinWidth = 220.0,
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
			Cursor = Cursors.Hand
		};
		_btnHeroOneClick.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		_btnHeroOneClick.Click += async (object s, RoutedEventArgs e) =>
		{
			await RunOneClickAndShowPopupAsync();
		};
		Grid.SetColumn(_btnHeroOneClick, 1);
		Grid.SetRow(_btnHeroOneClick, 1);
		grid.Children.Add(_btnHeroOneClick);
		border.Child = grid;
		return border;
	}

	private UIElement BuildTurboCard()
	{
		Border border = CreateCardContainer();
		StackPanel stackPanel = new StackPanel();
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			}
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0)
		};
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock textBlock = new TextBlock
		{
			Text = L("1. Tắt tăng tốc CPU (Turbo Boost) khi dùng pin", "1. Disable CPU Turbo Boost on battery"),
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		wrapPanel.Children.Add(textBlock);
		_helpTurbo = new HelpDot
		{
			Key = "pwr.turboboost",
			Margin = new Thickness(6.0, 0.0, 8.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		wrapPanel.Children.Add(_helpTurbo);
		_pillRegState = CreateBadgePill(out _txtRegState);
		wrapPanel.Children.Add(_pillRegState);
		stackPanel2.Children.Add(wrapPanel);
		TextBlock textBlock2 = new TextBlock
		{
			Text = L("Giữ CPU chạy ở tốc độ chuẩn khi rút sạc dùng pin để máy mát hơn và pin lâu hơn. Khi bật mục này, nếu máy chưa có sẵn tùy chọn trong Windows thì phần mềm sẽ tự cài file Reg mở khóa giúp bạn.", "Keeps the CPU at base clock on battery so the laptop runs cooler and lasts longer. Automatically installs the Registry unlock if needed."),
			FontSize = 12.5,
			LineHeight = 18.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel2.Children.Add(textBlock2);
		Grid.SetColumn(stackPanel2, 0);
		grid.Children.Add(stackPanel2);
		_swTurboBatteryOff = new Win11ToggleSwitch
		{
			VerticalAlignment = VerticalAlignment.Top,
			OnText = L("Đã tắt Turbo", "Turbo OFF"),
			OffText = L("Mặc định Win", "Default (ON)")
		};
		_swTurboBatteryOff.Toggled += async (bool isOn) =>
		{
			if (!_suppressEvents)
			{
				SelectBoostCombo(_cbBoostDc, (!isOn) ? ProcessorBoostMode.Aggressive : ProcessorBoostMode.Disabled);
				await ApplyTurboBoostAsync();
			}
		};
		Grid.SetColumn(_swTurboBatteryOff, 1);
		grid.Children.Add(_swTurboBatteryOff);
		stackPanel.Children.Add(grid);
		stackPanel.Children.Add(CreateDivider());
		Grid grid2 = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = new GridLength(14.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				}
			}
		};
		StackPanel stackPanel3 = new StackPanel
		{
			Children = { (UIElement)CreateFieldLabel(L("Khi dùng pin (On battery):", "On battery:")) }
		};
		_cbBoostDc = CreateBoostComboBox();
		_cbBoostDc.SelectionChanged += async (object s, SelectionChangedEventArgs e) =>
		{
			if (!_suppressEvents)
			{
				ProcessorBoostMode selectedBoostMode = GetSelectedBoostMode(_cbBoostDc, ProcessorBoostMode.Aggressive);
				_suppressEvents = true;
				_swTurboBatteryOff.SetState(selectedBoostMode == ProcessorBoostMode.Disabled);
				_suppressEvents = false;
				await ApplyTurboBoostAsync();
			}
		};
		stackPanel3.Children.Add(_cbBoostDc);
		Grid.SetColumn(stackPanel3, 0);
		grid2.Children.Add(stackPanel3);
		StackPanel stackPanel4 = new StackPanel
		{
			Children = { (UIElement)CreateFieldLabel(L("Khi cắm sạc (Plugged in):", "Plugged in:")) }
		};
		_cbBoostAc = CreateBoostComboBox();
		_cbBoostAc.SelectionChanged += async (object s, SelectionChangedEventArgs e) =>
		{
			if (!_suppressEvents)
			{
				await ApplyTurboBoostAsync();
			}
		};
		stackPanel4.Children.Add(_cbBoostAc);
		Grid.SetColumn(stackPanel4, 2);
		grid2.Children.Add(stackPanel4);
		stackPanel.Children.Add(grid2);
		border.Child = stackPanel;
		return border;
	}

	private UIElement BuildEnergySaverCard()
	{
		Border border = CreateCardContainer();
		StackPanel stackPanel = new StackPanel();
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0)
		};
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock textBlock = new TextBlock
		{
			Text = L("2. Tự động bật chế độ Tiết kiệm pin của Windows", "2. Automatic Windows Energy Saver"),
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		wrapPanel.Children.Add(textBlock);
		_helpSaver = new HelpDot
		{
			Key = "pwr.energysaver",
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		wrapPanel.Children.Add(_helpSaver);
		stackPanel2.Children.Add(wrapPanel);
		TextBlock textBlock2 = new TextBlock
		{
			Text = L("Tự động giảm các ứng dụng chạy ngầm khi dùng pin. Khi gạt Bật, mặc định sẽ đặt ở mức \"Luôn luôn (100%)\" hoặc bạn tự chọn mức % pin ở hộp bên dưới.", "Reduces background tasks on battery. Turning ON defaults to \"Always (100%)\", or you can choose a percentage below."),
			FontSize = 12.5,
			LineHeight = 18.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel2.Children.Add(textBlock2);
		Grid.SetColumn(stackPanel2, 0);
		grid.Children.Add(stackPanel2);
		_swEnergySaver = new Win11ToggleSwitch
		{
			VerticalAlignment = VerticalAlignment.Top,
			OnText = L("Đang bật", "Enabled"),
			OffText = L("Đang tắt", "Off")
		};
		_swEnergySaver.Toggled += async (bool isOn) =>
		{
			if (!_suppressEvents)
			{
				if (isOn)
				{
					SelectThresholdCombo(100);
				}
				else
				{
					SelectThresholdCombo(0);
				}
				await ApplyEnergySaverAsync();
			}
		};
		Grid.SetColumn(_swEnergySaver, 1);
		grid.Children.Add(_swEnergySaver);
		stackPanel.Children.Add(grid);
		stackPanel.Children.Add(CreateDivider());
		Grid grid2 = new Grid();
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(240.0)
		});
		_chkLowerBrightness = new CheckBox
		{
			Content = new TextBlock
			{
				Text = L("Giảm nhẹ độ sáng màn hình khi đang tiết kiệm pin", "Lower screen brightness when using energy saver"),
				TextWrapping = TextWrapping.Wrap
			},
			FontSize = 13.0,
			VerticalAlignment = VerticalAlignment.Bottom,
			VerticalContentAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 16.0, 7.0),
			Cursor = Cursors.Hand
		};
		_chkLowerBrightness.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		_chkLowerBrightness.Checked += async (object s, RoutedEventArgs e) =>
		{
			if (!_suppressEvents)
			{
				await ApplyEnergySaverAsync();
			}
		};
		_chkLowerBrightness.Unchecked += async (object s, RoutedEventArgs e) =>
		{
			if (!_suppressEvents)
			{
				await ApplyEnergySaverAsync();
			}
		};
		Grid.SetColumn(_chkLowerBrightness, 0);
		grid2.Children.Add(_chkLowerBrightness);
		StackPanel stackPanel3 = new StackPanel();
		stackPanel3.Children.Add(CreateFieldLabel(L("Tự động bật khi pin ở mức:", "Turn on automatically at:")));
		_cbSaverThreshold = new ComboBox
		{
			Height = 32.0,
			VerticalContentAlignment = VerticalAlignment.Center,
			FontSize = 13.0,
			Cursor = Cursors.Hand
		};
		foreach (var energySaverThresholdOption in BatteryPowerService.EnergySaverThresholdOptions)
		{
			_cbSaverThreshold.Items.Add(new ComboBoxItem
			{
				Tag = energySaverThresholdOption.Percent,
				Content = (IsEn ? energySaverThresholdOption.LabelEn : energySaverThresholdOption.LabelVi)
			});
		}
		_cbSaverThreshold.SelectionChanged += async (object s, SelectionChangedEventArgs e) =>
		{
			if (!_suppressEvents)
			{
				int selectedThreshold = GetSelectedThreshold();
				_suppressEvents = true;
				_swEnergySaver.SetState(selectedThreshold > 0);
				_suppressEvents = false;
				await ApplyEnergySaverAsync();
			}
		};
		stackPanel3.Children.Add(_cbSaverThreshold);
		Grid.SetColumn(stackPanel3, 1);
		grid2.Children.Add(stackPanel3);
		stackPanel.Children.Add(grid2);
		border.Child = stackPanel;
		return border;
	}

	private UIElement BuildLowBatteryCard()
	{
		Border border = CreateCardContainer();
		StackPanel stackPanel = new StackPanel();
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			}
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0)
		};
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock textBlock = new TextBlock
		{
			Text = L("3. Báo pin yếu sớm & Tự tắt máy bảo vệ pin", "3. Early Low-Battery Alert & Safe Hibernate Protection"),
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		wrapPanel.Children.Add(textBlock);
		_helpLowBat = new HelpDot
		{
			Key = "pwr.lowbatprotect",
			Margin = new Thickness(6.0, 0.0, 8.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		wrapPanel.Children.Add(_helpLowBat);
		_pillLowBatState = CreateBadgePill(out _txtLowBatState);
		wrapPanel.Children.Add(_pillLowBatState);
		stackPanel2.Children.Add(wrapPanel);
		TextBlock textBlock2 = new TextBlock
		{
			Text = L("Mặc định Windows chờ pin cạn còn 10% mới báo và 5% mới tắt máy (dễ làm chai pin hoặc sập nguồn mất dữ liệu). Khi bật mục này, máy sẽ nhắc cắm sạc sớm (mặc định 25%) và tự lưu việc tắt máy an toàn (Ngủ đông ở 20%).", "By default Windows waits until 10% to warn and 5% to hibernate. Enabling this warns you early (default 25%) and safely saves your work and hibernates (default 20%)."),
			FontSize = 12.5,
			LineHeight = 18.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 6.0)
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel2.Children.Add(textBlock2);
		_txtLowBatCurrentStatus = new TextBlock
		{
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		};
		_txtLowBatCurrentStatus.SetResourceReference(TextBlock.ForegroundProperty, "AccentDarkBrush");
		stackPanel2.Children.Add(_txtLowBatCurrentStatus);
		Grid.SetColumn(stackPanel2, 0);
		grid.Children.Add(stackPanel2);
		_swLowBatProtect = new Win11ToggleSwitch
		{
			VerticalAlignment = VerticalAlignment.Top,
			OnText = L("Đang bảo vệ", "Protected"),
			OffText = L("Mặc định Win", "Default")
		};
		_swLowBatProtect.Toggled += async (bool isOn) =>
		{
			if (!_suppressEvents)
			{
				if (isOn && _chkShowAdvancedLowBat.IsChecked != true)
				{
					_txtCustomLowPct.Text = "25";
					_txtCustomReservePct.Text = "24";
					_txtCustomCritPct.Text = "20";
				}
				await ApplyLowBatteryProtectionAsync(isOn);
			}
		};
		Grid.SetColumn(_swLowBatProtect, 1);
		grid.Children.Add(_swLowBatProtect);
		stackPanel.Children.Add(grid);
		stackPanel.Children.Add(CreateDivider());
		_chkShowAdvancedLowBat = new CheckBox
		{
			Content = L("⚙ Tùy chọn nâng cao: Tự chỉnh mức % pin báo yếu & tự tắt máy", "⚙ Advanced options: Customize low-battery & hibernate percentages (%)"),
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold,
			Cursor = Cursors.Hand
		};
		_chkShowAdvancedLowBat.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		_chkShowAdvancedLowBat.Checked += (object s, RoutedEventArgs e) =>
		{
			if (_pnlAdvancedLowBat != null)
			{
				_pnlAdvancedLowBat.Visibility = Visibility.Visible;
			}
		};
		_chkShowAdvancedLowBat.Unchecked += (object s, RoutedEventArgs e) =>
		{
			if (_pnlAdvancedLowBat != null)
			{
				_pnlAdvancedLowBat.Visibility = Visibility.Collapsed;
			}
		};
		stackPanel.Children.Add(_chkShowAdvancedLowBat);
		_pnlAdvancedLowBat = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(12.0, 10.0, 12.0, 10.0),
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed
		};
		_pnlAdvancedLowBat.SetResourceReference(Border.BackgroundProperty, "HubCanvasBrush");
		_pnlAdvancedLowBat.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		Grid grid2 = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = new GridLength(10.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = new GridLength(10.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = new GridLength(12.0)
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			}
		};
		UIElement element = BuildPercentInputColumn(L("Nhắc cắm sạc (%):", "Low warning (%):"), "25", out _txtCustomLowPct);
		Grid.SetColumn(element, 0);
		grid2.Children.Add(element);
		UIElement element2 = BuildPercentInputColumn(L("Mức dự trữ (%):", "Reserve (%):"), "24", out _txtCustomReservePct);
		Grid.SetColumn(element2, 2);
		grid2.Children.Add(element2);
		UIElement element3 = BuildPercentInputColumn(L("Tự tắt an toàn (%):", "Safe Hibernate (%):"), "20", out _txtCustomCritPct);
		Grid.SetColumn(element3, 4);
		grid2.Children.Add(element3);
		Button button = new Button
		{
			Content = L("Áp dụng %", "Apply %"),
			ToolTip = L("Áp dụng ngay các mức % bạn vừa điền vào hệ thống", "Apply custom percentages now"),
			MinHeight = 32.0,
			Height = 32.0,
			Padding = new Thickness(14.0, 0.0, 14.0, 0.0),
			VerticalAlignment = VerticalAlignment.Bottom,
			Cursor = Cursors.Hand
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		button.Click += async (object s, RoutedEventArgs e) =>
		{
			_suppressEvents = true;
			_swLowBatProtect.SetState(on: true);
			_suppressEvents = false;
			await ApplyLowBatteryProtectionAsync(enable: true);
		};
		Grid.SetColumn(button, 6);
		grid2.Children.Add(button);
		_pnlAdvancedLowBat.Child = grid2;
		stackPanel.Children.Add(_pnlAdvancedLowBat);
		border.Child = stackPanel;
		return border;
	}

	private UIElement BuildPercentInputColumn(string labelText, string defaultVal, out TextBox textBox)
	{
		StackPanel stackPanel = new StackPanel
		{
			Children = { (UIElement)CreateFieldLabel(labelText) }
		};
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			}
		};
		textBox = new TextBox
		{
			Text = defaultVal,
			Height = 32.0,
			VerticalContentAlignment = VerticalAlignment.Center,
			HorizontalContentAlignment = HorizontalAlignment.Center,
			FontSize = 13.0,
			FontWeight = FontWeights.SemiBold,
			MaxLength = 2,
			Padding = new Thickness(6.0, 0.0, 6.0, 0.0)
		};
		textBox.PreviewTextInput += (object s, TextCompositionEventArgs e) =>
		{
			string text = e.Text;
			for (int i = 0; i < text.Length; i++)
			{
				if (!char.IsDigit(text[i]))
				{
					e.Handled = true;
					break;
				}
			}
		};
		Grid.SetColumn(textBox, 0);
		grid.Children.Add(textBox);
		TextBlock textBlock = new TextBlock
		{
			Text = "%",
			FontSize = 13.0,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(5.0, 0.0, 2.0, 0.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		Grid.SetColumn(textBlock, 1);
		grid.Children.Add(textBlock);
		stackPanel.Children.Add(grid);
		return stackPanel;
	}

	private UIElement BuildFooter()
	{
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			}
		};
		Button button = CreateSoftButton(L("⚙ Mở Power Options (Windows)", "⚙ Open Windows Power Options"), L("Mở hộp thoại Power Options của Windows để xem trực tiếp", "Open Windows Power Options dialog"));
		button.Click += (object s, RoutedEventArgs e) =>
		{
			BatteryPowerService.OpenWindowsPowerOptionsDialog();
		};
		Grid.SetColumn(button, 0);
		grid.Children.Add(button);
		Button button2 = CreateSoftButton(L("Đóng", "Close"), null);
		button2.MinWidth = 110.0;
		button2.Click += (object s, RoutedEventArgs e) =>
		{
			Close();
		};
		Grid.SetColumn(button2, 2);
		grid.Children.Add(button2);
		return grid;
	}

	private async Task ReloadStateAsync()
	{
		try
		{
			BindStateToUi(await Task.Run(() => BatteryPowerService.GetState()));
		}
		catch (Exception ex)
		{
			Diag.Silent("BatterySaverWindow.ReloadState", ex);
		}
	}

	private void BindStateToUi(BatteryPowerState st)
	{
		if (st == null)
		{
			return;
		}
		_suppressEvents = true;
		try
		{
			SetPillState(_pillRegState, _txtRegState, st.BoostSettingUnlocked, L("Đã mở khóa tùy chọn trong Windows", "Unlocked in Windows"), L("Mặc định Windows", "Windows Default"));
			_swTurboBatteryOff.SetState(st.BoostOnBattery == ProcessorBoostMode.Disabled);
			SelectBoostCombo(_cbBoostDc, st.BoostOnBattery);
			SelectBoostCombo(_cbBoostAc, st.BoostPluggedIn);
			if (_helpTurbo != null)
			{
				_helpTurbo.Value = L($"Khi dùng pin: {st.BoostOnBattery} · Khi cắm sạc: {st.BoostPluggedIn}", $"On battery: {st.BoostOnBattery} · Plugged in: {st.BoostPluggedIn}");
			}
			int energySaverThresholdDc = st.EnergySaverThresholdDc;
			_swEnergySaver.SetState(energySaverThresholdDc > 0);
			SelectThresholdCombo(energySaverThresholdDc);
			_chkLowerBrightness.IsChecked = st.LowerBrightnessOnSaver;
			if (_helpSaver != null)
			{
				HelpDot helpSaver = _helpSaver;
				string value;
				if (energySaverThresholdDc >= 100)
				{
					value = L("Luôn luôn bật (100%)", "Always on (100%)");
				}
				else
				{
					value = ((energySaverThresholdDc <= 0) ? L("Đang tắt (0%)", "Off (0%)") : L($"Tự bật khi pin ≤ {energySaverThresholdDc}%", $"Auto on at ≤ {energySaverThresholdDc}%"));
				}
				helpSaver.Value = value;
			}
			SetPillState(_pillLowBatState, _txtLowBatState, st.LowBatteryNotificationOptimized, L($"Đang bảo vệ ({st.LowBatteryLevelDc}% / {st.CriticalBatteryLevelDc}%)", $"Protected ({st.LowBatteryLevelDc}% / {st.CriticalBatteryLevelDc}%)"), L($"Mặc định Windows ({st.LowBatteryLevelDc}% / {st.CriticalBatteryLevelDc}%)", $"Windows Default ({st.LowBatteryLevelDc}% / {st.CriticalBatteryLevelDc}%)"));
			_swLowBatProtect.SetState(st.LowBatteryNotificationOptimized);
			if (st.LowBatteryNotificationOptimized)
			{
				_txtCustomLowPct.Text = st.LowBatteryLevelDc.ToString(CultureInfo.InvariantCulture);
				_txtCustomReservePct.Text = st.ReserveBatteryLevelDc.ToString(CultureInfo.InvariantCulture);
				_txtCustomCritPct.Text = st.CriticalBatteryLevelDc.ToString(CultureInfo.InvariantCulture);
			}
			string value2 = st.CriticalBatteryActionDc switch
			{
				0 => L("Không làm gì", "Do nothing"), 
				1 => L("Ngủ (Sleep)", "Sleep"), 
				2 => L("Lưu việc & Ngủ đông (Hibernate)", "Save work & Hibernate"), 
				3 => L("Tắt máy (Shut down)", "Shut down"), 
				_ => "Hibernate", 
			};
			_txtLowBatCurrentStatus.Text = (st.LowBatteryNotificationOptimized ? L($"• Đang áp dụng: Nhắc cắm sạc lúc {st.LowBatteryLevelDc}%  |  Mức dự trữ {st.ReserveBatteryLevelDc}%  |  Tự tắt máy an toàn lúc {st.CriticalBatteryLevelDc}% ({value2})", $"• Active: Low-battery alert at {st.LowBatteryLevelDc}%  |  Reserve {st.ReserveBatteryLevelDc}%  |  Safe action at {st.CriticalBatteryLevelDc}% ({value2})") : L($"• Đang ở mặc định Windows: Nhắc cắm sạc lúc {st.LowBatteryLevelDc}%  |  Mức dự trữ {st.ReserveBatteryLevelDc}%  |  Khi cạn còn {st.CriticalBatteryLevelDc}% ({value2})", $"• Windows Default: Low-battery alert at {st.LowBatteryLevelDc}%  |  Reserve {st.ReserveBatteryLevelDc}%  |  Critical at {st.CriticalBatteryLevelDc}% ({value2})"));
			if (_helpLowBat != null)
			{
				_helpLowBat.Value = L($"Báo pin yếu: {st.LowBatteryLevelDc}% · Dự trữ: {st.ReserveBatteryLevelDc}% · Tự tắt an toàn: {st.CriticalBatteryLevelDc}%", $"Low warning: {st.LowBatteryLevelDc}% · Reserve: {st.ReserveBatteryLevelDc}% · Safe hibernate: {st.CriticalBatteryLevelDc}%");
			}
		}
		finally
		{
			_suppressEvents = false;
		}
	}

	private (int Low, int Reserve, int Crit) ReadCustomPercentages()
	{
		int val = (int.TryParse(_txtCustomLowPct?.Text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : 25);
		int val2 = (int.TryParse(_txtCustomReservePct?.Text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2) ? result2 : 24);
		int val3 = (int.TryParse(_txtCustomCritPct?.Text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result3) ? result3 : 20);
		val3 = Math.Max(3, Math.Min(80, val3));
		val = Math.Max(val3 + 2, Math.Min(95, val));
		val2 = Math.Max(val3, Math.Min(val, val2));
		return (Low: val, Reserve: val2, Crit: val3);
	}

	private async Task ApplyTurboBoostAsync()
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		try
		{
			ProcessorBoostMode dc = GetSelectedBoostMode(_cbBoostDc, ProcessorBoostMode.Disabled);
			ProcessorBoostMode ac = GetSelectedBoostMode(_cbBoostAc, ProcessorBoostMode.Aggressive);
			string err = null;
			bool ok = await Task.Run(() => BatteryPowerService.SetProcessorBoostMode(dc, ac, out err));
			await ReloadStateAsync();
			_onAppliedCallback?.Invoke();
			if (ok)
			{
				ShowStatus(ok: true, (dc == ProcessorBoostMode.Disabled) ? L("✓ Đã cài khóa Reg mở khóa và tắt tăng tốc CPU (Turbo Boost) khi dùng pin.", "✓ Installed Registry unlock and disabled CPU Turbo Boost on battery.") : L($"✓ Đã cập nhật chế độ tăng tốc CPU: Khi dùng pin = {dc}, Khi cắm sạc = {ac}.", $"✓ Updated CPU boost mode: On battery = {dc}, Plugged in = {ac}."));
			}
			else
			{
				ShowStatus(ok: false, L("⚠ Không ghi được thiết lập Turbo Boost (cần quyền Administrator). " + err, "⚠ Could not set Turbo Boost mode (Administrator privileges required). " + err));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatterySaverWindow.ApplyTurbo", ex);
		}
		finally
		{
			_busy = false;
		}
	}

	private async Task ApplyEnergySaverAsync()
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		try
		{
			int thr = GetSelectedThreshold();
			bool lowerBri = _chkLowerBrightness.IsChecked == true;
			string err = null;
			bool ok = await Task.Run(() => BatteryPowerService.SetEnergySaverThreshold(thr, lowerBri, out err));
			await ReloadStateAsync();
			_onAppliedCallback?.Invoke();
			if (ok)
			{
				string text;
				if (thr >= 100)
				{
					text = L("Luôn luôn (100% - Khi dùng pin)", "Always (100% - On battery)");
				}
				else
				{
					text = ((thr <= 0) ? L("Không bao giờ (Tắt)", "Never (Off)") : $"{thr}%");
				}
				ShowStatus(ok: true, L("✓ Đã đặt chế độ tự động bật Tiết kiệm pin ở mức: " + text + ".", "✓ Set automatic Energy Saver threshold to: " + text + "."));
			}
			else
			{
				ShowStatus(ok: false, L("⚠ Không đặt được ngưỡng Tiết kiệm pin: " + err, "⚠ Could not set Energy Saver threshold: " + err));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatterySaverWindow.ApplySaver", ex);
		}
		finally
		{
			_busy = false;
		}
	}

	private async Task ApplyLowBatteryProtectionAsync(bool enable)
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		try
		{
			(int, int, int) tuple = ReadCustomPercentages();
			int low = tuple.Item1;
			int res = tuple.Item2;
			int crit = tuple.Item3;
			string err = null;
			bool ok = await Task.Run(() => BatteryPowerService.SetLowBatteryProtection(enable, low, res, crit, out err));
			await ReloadStateAsync();
			_onAppliedCallback?.Invoke();
			if (ok)
			{
				ShowStatus(ok: true, enable ? L($"✓ Đã áp dụng bảo vệ pin yếu: Nhắc cắm sạc lúc {low}% · Dự trữ {res}% · Tự lưu việc tắt máy an toàn lúc {crit}%.", $"✓ Applied low-battery protection: Warning at {low}% · Reserve {res}% · Safe Hibernate at {crit}%.") : L("✓ Đã gỡ cấu hình bảo vệ và trả về mặc định của Windows (Báo 10% / Tắt 5%).", "✓ Restored Windows default low-battery levels (10% / 5%)."));
			}
			else
			{
				ShowStatus(ok: false, L("⚠ Không cài được cấu hình báo pin yếu (hãy chạy với quyền Administrator). " + err, "⚠ Could not apply low-battery setting (run as Administrator). " + err));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BatterySaverWindow.ApplyLowBat", ex);
		}
		finally
		{
			_busy = false;
		}
	}

	private async Task RunOneClickAndShowPopupAsync()
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		_btnHeroOneClick.IsEnabled = false;
		object oldContent = _btnHeroOneClick.Content;
		try
		{
			(int, int, int) tuple = ReadCustomPercentages();
			int low = tuple.Item1;
			int res = tuple.Item2;
			int crit = tuple.Item3;
			bool en = IsEn;
			ShowPct(0);
			Progress<int> progress = new Progress<int>((int p) =>
			{
				ShowPct(Math.Min(p, 95));
			});
			BatteryPowerService.OneClickOptimizationReport report = await Task.Run(() => BatteryPowerService.RunOneClickOptimization(low, res, crit, en, hibernateOff: false, progress));
			await ReloadStateAsync();
			ShowPct(100);
			_onAppliedCallback?.Invoke();
			ShowStatus(report.AllSucceeded, report.AllSucceeded ? L($"✓ Đã hoàn tất tối ưu 1-Click ({report.SuccessCount}/{report.Steps.Count} hạng mục thành công, không có lỗi).", $"✓ Completed 1-Click optimization ({report.SuccessCount}/{report.Steps.Count} steps succeeded, no errors).") : L($"⚠ Đã thực hiện {report.SuccessCount}/{report.Steps.Count} hạng mục (có mục báo lỗi — xem chi tiết trong thông báo).", $"⚠ Completed {report.SuccessCount}/{report.Steps.Count} steps (some steps reported errors)."));
			ShowOneClickResultPopup(report);
		}
		catch (Exception ex)
		{
			Diag.Silent("BatterySaverWindow.RunOneClick", ex);
		}
		finally
		{
			_btnHeroOneClick.Content = oldContent;
			_btnHeroOneClick.IsEnabled = true;
			_busy = false;
		}
		void ShowPct(int p)
		{
			_btnHeroOneClick.Content = L($"⏳ Đang tối ưu… {p}%", $"⏳ Optimizing… {p}%");
		}
	}

	private void ShowOneClickResultPopup(BatteryPowerService.OneClickOptimizationReport report)
	{
		try
		{
			Window dlg = new Window
			{
				Title = L("Báo cáo kết quả Tối ưu 1-Click", "1-Click Optimization Report"),
				Width = 580.0,
				MinWidth = 520.0,
				SizeToContent = SizeToContent.Height,
				ResizeMode = ResizeMode.NoResize,
				ShowInTaskbar = false,
				Owner = this,
				WindowStartupLocation = WindowStartupLocation.CenterOwner,
				FontFamily = ((Application.Current?.TryFindResource("UiFont") as FontFamily) ?? new FontFamily("Segoe UI, Tahoma, Arial")),
				FontSize = 13.0,
				UseLayoutRounding = true,
				SnapsToDevicePixels = true
			};
			TextOptions.SetTextFormattingMode(dlg, TextFormattingMode.Ideal);
			TextOptions.SetTextRenderingMode(dlg, TextRenderingMode.ClearType);
			dlg.SetResourceReference(Control.BackgroundProperty, "HubCanvasBrush");
			dlg.SetResourceReference(Control.ForegroundProperty, "TextBrush");
			dlg.SourceInitialized += (object? s, EventArgs e) =>
			{
				Win11Chrome.Apply(dlg);
			};
			DialogSizing.ClampMaxSize(dlg);
			dlg.PreviewKeyDown += (object s, KeyEventArgs e) =>
			{
				if (e.Key == Key.Escape || e.Key == Key.Return)
				{
					e.Handled = true;
					dlg.Close();
				}
			};
			StackPanel stackPanel = new StackPanel
			{
				Margin = new Thickness(20.0, 18.0, 20.0, 6.0)
			};
			Border border = new Border
			{
				CornerRadius = new CornerRadius(12.0),
				Padding = new Thickness(16.0, 12.0, 16.0, 12.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 14.0),
				BorderThickness = new Thickness(1.0)
			};
			border.SetResourceReference(Border.BackgroundProperty, report.AllSucceeded ? "HubOkPanelBg" : "WarnBgBrush");
			border.SetResourceReference(Border.BorderBrushProperty, report.AllSucceeded ? "HubOkPanelBorderBrush" : "WarnBrush");
			StackPanel stackPanel2 = new StackPanel();
			TextBlock textBlock = new TextBlock
			{
				Text = (report.AllSucceeded ? L($"✓ Đã thực hiện thành công {report.SuccessCount}/{report.Steps.Count} hạng mục — Không có lỗi!", $"✓ Successfully applied {report.SuccessCount}/{report.Steps.Count} items — No errors!") : L($"⚠ Hoàn tất {report.SuccessCount}/{report.Steps.Count} hạng mục — Có mục gặp lỗi!", $"⚠ Completed {report.SuccessCount}/{report.Steps.Count} items — Errors detected!")),
				FontSize = 15.0,
				FontWeight = FontWeights.Bold,
				TextWrapping = TextWrapping.Wrap
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, report.AllSucceeded ? "HubPillOkFg" : "WarnBrush");
			stackPanel2.Children.Add(textBlock);
			TextBlock textBlock2 = new TextBlock
			{
				Text = L("Chi tiết những thay đổi phần mềm vừa thực hiện trên hệ thống của bạn:", "Detailed summary of the changes just applied to your system:"),
				FontSize = 12.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			stackPanel2.Children.Add(textBlock2);
			border.Child = stackPanel2;
			stackPanel.Children.Add(border);
			foreach (BatteryPowerService.OneClickStepReport step in report.Steps)
			{
				Border border2 = CreateCardContainer();
				border2.Padding = new Thickness(16.0, 12.0, 16.0, 12.0);
				border2.Margin = new Thickness(0.0, 0.0, 0.0, 10.0);
				StackPanel stackPanel3 = new StackPanel();
				Grid grid = new Grid();
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				});
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = GridLength.Auto
				});
				TextBlock textBlock3 = new TextBlock
				{
					Text = step.Title,
					FontSize = 13.5,
					FontWeight = FontWeights.SemiBold,
					TextWrapping = TextWrapping.Wrap,
					VerticalAlignment = VerticalAlignment.Top
				};
				textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
				Grid.SetColumn(textBlock3, 0);
				grid.Children.Add(textBlock3);
				Border border3 = CreateBadgePill(out var label);
				SetPillState(border3, label, step.Success, L("✓ Thành công", "✓ Success"), L("✕ Có lỗi", "✕ Error"));
				if (!step.Success)
				{
					border3.SetResourceReference(Border.BackgroundProperty, "ErrBgBrush");
					label.SetResourceReference(TextBlock.ForegroundProperty, "ErrBrush");
				}
				border3.Margin = new Thickness(12.0, 0.0, 0.0, 0.0);
				border3.VerticalAlignment = VerticalAlignment.Top;
				Grid.SetColumn(border3, 1);
				grid.Children.Add(border3);
				stackPanel3.Children.Add(grid);
				TextBlock textBlock4 = new TextBlock
				{
					Text = step.ActionDone,
					FontSize = 12.5,
					LineHeight = 18.0,
					TextWrapping = TextWrapping.Wrap,
					Margin = new Thickness(0.0, 5.0, 0.0, 0.0)
				};
				textBlock4.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
				stackPanel3.Children.Add(textBlock4);
				if (!step.Success && !string.IsNullOrWhiteSpace(step.ErrorMessage))
				{
					TextBlock textBlock5 = new TextBlock
					{
						Text = L("Chi tiết lỗi: ", "Error detail: ") + step.ErrorMessage,
						FontSize = 12.5,
						FontWeight = FontWeights.SemiBold,
						TextWrapping = TextWrapping.Wrap,
						Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
					};
					textBlock5.SetResourceReference(TextBlock.ForegroundProperty, "ErrBrush");
					stackPanel3.Children.Add(textBlock5);
				}
				border2.Child = stackPanel3;
				stackPanel.Children.Add(border2);
			}
			Button button = new Button
			{
				Content = L("Đã hiểu & Đóng", "OK, Close"),
				HorizontalAlignment = HorizontalAlignment.Right,
				MinWidth = 140.0,
				Margin = new Thickness(20.0, 8.0, 20.0, 16.0),
				Cursor = Cursors.Hand
			};
			button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
			button.Click += (object s, RoutedEventArgs e) =>
			{
				dlg.Close();
			};
			Grid grid2 = new Grid();
			grid2.RowDefinitions.Add(new RowDefinition
			{
				Height = new GridLength(1.0, GridUnitType.Star)
			});
			grid2.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
			grid2.Children.Add(new ScrollViewer
			{
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
				HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
				Content = stackPanel
			});
			Grid.SetRow(button, 1);
			grid2.Children.Add(button);
			dlg.Content = grid2;
			dlg.ShowDialog();
		}
		catch (Exception ex)
		{
			Diag.Silent("BatterySaverWindow.ShowResultPopup", ex);
		}
	}

	private static Button CreateSoftButton(string text, string tooltip)
	{
		Button button = new Button();
		button.Content = text;
		button.ToolTip = tooltip;
		button.Margin = new Thickness(0.0);
		button.Cursor = Cursors.Hand;
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		return button;
	}

	private ComboBox CreateBoostComboBox()
	{
		ComboBox comboBox = new ComboBox
		{
			Height = 32.0,
			VerticalContentAlignment = VerticalAlignment.Center,
			FontSize = 13.0,
			Cursor = Cursors.Hand
		};
		foreach (var boostModeOption in BatteryPowerService.BoostModeOptions)
		{
			comboBox.Items.Add(new ComboBoxItem
			{
				Tag = boostModeOption.Mode,
				Content = $"{(uint)boostModeOption.Mode} - {(IsEn ? boostModeOption.LabelEn : boostModeOption.LabelVi)}"
			});
		}
		return comboBox;
	}

	private static void SelectBoostCombo(ComboBox cb, ProcessorBoostMode mode)
	{
		if (cb == null)
		{
			return;
		}
		for (int i = 0; i < cb.Items.Count; i++)
		{
			if (cb.Items[i] is ComboBoxItem { Tag: var tag } && tag is ProcessorBoostMode processorBoostMode && processorBoostMode == mode)
			{
				cb.SelectedIndex = i;
				return;
			}
		}
		cb.SelectedIndex = 0;
	}

	private static ProcessorBoostMode GetSelectedBoostMode(ComboBox cb, ProcessorBoostMode fallback)
	{
		if (cb?.SelectedItem is ComboBoxItem { Tag: var tag } && tag is ProcessorBoostMode)
		{
			return (ProcessorBoostMode)tag;
		}
		return fallback;
	}

	private void SelectThresholdCombo(int percent)
	{
		if (_cbSaverThreshold == null)
		{
			return;
		}
		for (int i = 0; i < _cbSaverThreshold.Items.Count; i++)
		{
			if (_cbSaverThreshold.Items[i] is ComboBoxItem { Tag: var tag } && tag is int num && num == percent)
			{
				_cbSaverThreshold.SelectedIndex = i;
				return;
			}
		}
		_cbSaverThreshold.SelectedIndex = 0;
	}

	private int GetSelectedThreshold()
	{
		if (_cbSaverThreshold?.SelectedItem is ComboBoxItem { Tag: var tag } && tag is int)
		{
			return (int)tag;
		}
		return 100;
	}

	private static Border CreateCardContainer()
	{
		Border border = new Border();
		border.CornerRadius = new CornerRadius(12.0);
		border.BorderThickness = new Thickness(1.0);
		border.Padding = new Thickness(18.0, 14.0, 18.0, 14.0);
		border.Margin = new Thickness(0.0, 0.0, 0.0, 12.0);
		border.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		return border;
	}

	private static Border CreateDivider()
	{
		Border border = new Border();
		border.Height = 1.0;
		border.Margin = new Thickness(0.0, 12.0, 0.0, 12.0);
		border.SetResourceReference(Border.BackgroundProperty, "HubCardBorderBrush");
		return border;
	}

	private static TextBlock CreateFieldLabel(string text)
	{
		TextBlock textBlock = new TextBlock();
		textBlock.Text = text;
		textBlock.FontSize = 12.5;
		textBlock.FontWeight = FontWeights.SemiBold;
		textBlock.Margin = new Thickness(0.0, 0.0, 0.0, 4.0);
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		return textBlock;
	}

	private static Border CreateBadgePill(out TextBlock label)
	{
		label = new TextBlock
		{
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold
		};
		return new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			Margin = new Thickness(0.0, 2.0, 0.0, 2.0),
			VerticalAlignment = VerticalAlignment.Center,
			Child = label
		};
	}

	private static void SetPillState(Border pill, TextBlock label, bool active, string activeText, string defaultText)
	{
		if (pill != null && label != null)
		{
			label.Text = (active ? activeText : defaultText);
			if (active)
			{
				pill.SetResourceReference(Border.BackgroundProperty, "HubPillOkBg");
				label.SetResourceReference(TextBlock.ForegroundProperty, "HubPillOkFg");
			}
			else
			{
				pill.SetResourceReference(Border.BackgroundProperty, "HubPillNeutralBg");
				label.SetResourceReference(TextBlock.ForegroundProperty, "HubPillNeutralFg");
			}
		}
	}

	private void ShowStatus(bool ok, string message)
	{
		if (_statusBanner != null && _txtStatusBanner != null)
		{
			_txtStatusBanner.Text = message;
			if (ok)
			{
				_statusBanner.SetResourceReference(Border.BackgroundProperty, "OkBgBrush");
				_statusBanner.SetResourceReference(Border.BorderBrushProperty, "OkBrush");
				_txtStatusBanner.SetResourceReference(TextBlock.ForegroundProperty, "OkBrush");
			}
			else
			{
				_statusBanner.SetResourceReference(Border.BackgroundProperty, "ErrBgBrush");
				_statusBanner.SetResourceReference(Border.BorderBrushProperty, "ErrBrush");
				_txtStatusBanner.SetResourceReference(TextBlock.ForegroundProperty, "ErrBrush");
			}
			_statusBanner.Visibility = Visibility.Visible;
		}
	}
}
