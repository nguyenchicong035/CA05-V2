using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Microsoft.Win32;
using SysInfoWpf.Services.LunarClock;

namespace SysInfoWpf.Services;

public sealed class LunarToolsWindow : Window
{
	public enum Tab
	{
		Day,
		Reminders,
		Health,
		Convert,
		Count,
		Age,
		Couple,
		GoodDays,
		Prayers,
		Dreams,
		Cast,
		Numerology,
		Units,
		Look
	}

	private sealed record SearchHit(string Text, string Sub, Action Go);

	private static LunarToolsWindow _inst;

	private static bool _themeLoaded;

	private DatePicker _dayPicker;

	private readonly StackPanel _nav = new StackPanel();

	private readonly Dictionary<Tab, RadioButton> _navItems = new Dictionary<Tab, RadioButton>();

	private Tab _current;

	private readonly ContentControl _host = new ContentControl();

	private readonly Dictionary<Tab, Func<UIElement>> _builders = new Dictionary<Tab, Func<UIElement>>();

	private readonly Dictionary<Tab, UIElement> _built = new Dictionary<Tab, UIElement>();

	private const double NavWide = 264.0;

	private const double NavCompact = 64.0;

	private readonly ColumnDefinition _navCol = new ColumnDefinition
	{
		Width = new GridLength(264.0)
	};

	private readonly List<FrameworkElement> _navLabels = new List<FrameworkElement>();

	private bool _narrow;

	private LunarReminderData _data;

	private DateTime _dataStamp;

	private StackPanel _list = new StackPanel();

	private LunarReminder _editing;

	private TextBox _title;

	private TextBox _year;

	private TextBox _note;

	private ComboBox _kind;

	private ComboBox _day;

	private ComboBox _month;

	private ComboBox _repeat;

	private ComboBox _hour;

	private ComboBox _minute;

	private RadioButton _lunar;

	private RadioButton _solar;

	private CheckBox _leap;

	private List<(int Days, CheckBox Box)> _before = new List<(int, CheckBox)>();

	private TextBlock _preview;

	private TextBlock _status;

	private TextBlock _formTitle;

	private Button _btnDelete;

	private TextBox _dreamBox;

	private int _prayerPick;

	private Popup _search;

	private bool _voiceHooked;

	private static readonly string[] CustomIcons = new string[14]
	{
		"⏰", "\ud83d\udc8a", "\ud83d\udcde", "\ud83d\udcb0", "\ud83e\uddfe", "\ud83c\udf5a", "\ud83d\uded2", "\ud83d\udcda", "\ud83c\udfc3", "\ud83d\ude97",
		"\ud83d\udc36", "\ud83c\udf31", "\ud83c\udf81", "\ud83d\udcbc"
	};

	private Action _voiceNote;

	private StackPanel _customList;

	private StackPanel _customForm;

	private CustomReminder _customEditing;

	private Action _upcomingRefresh;

	private DispatcherTimer _upcomingTimer;

	private bool _viAsked;

	private static bool _installingVoice;

	private const string UploadTag = "upload";

	private readonly List<Action> _soundRefresh = new List<Action>();

	private Action _libraryRefresh;

	private static bool En => LanguageManager.IsEnglish;

	private HealthSettings H
	{
		get
		{
			LunarReminderData lunarReminderData = EnsureData();
			return lunarReminderData.Health ?? (lunarReminderData.Health = new HealthSettings());
		}
	}

	private event Action<bool> NarrowChanged;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static void OpenDay(DateTime d)
	{
		Open(Tab.Day);
		if (_inst?._dayPicker != null)
		{
			_inst._dayPicker.SelectedDate = d.Date;
		}
	}

	public static void Open(Tab tab)
	{
		try
		{
			if (!_themeLoaded)
			{
				_themeLoaded = true;
				try
				{
					ThemeManager.Load();
				}
				catch (Exception ex)
				{
					Diag.Silent("LunarTools.Theme", ex);
				}
			}
			if (_inst == null)
			{
				_inst = new LunarToolsWindow();
				_inst.Closed += (object? s, EventArgs e) =>
				{
					_inst = null;
				};
			}
			_inst.Select(tab);
			if (!_inst.IsVisible)
			{
				_inst.Show();
			}
			if (_inst.WindowState == WindowState.Minimized)
			{
				_inst.WindowState = WindowState.Normal;
			}
			_inst.Activate();
		}
		catch (Exception ex2)
		{
			Diag.Silent("LunarTools.Open", ex2);
		}
	}

	private LunarToolsWindow()
	{
		string text = AppTelemetryService.AppVersion();
		Title = L("Lịch vạn niên · Tiện ích — CA05 " + text, "Perpetual Calendar · Tools — CA05 " + text);
		Width = 1180.0;
		Height = 780.0;
		MinWidth = 560.0;
		MinHeight = 460.0;
		WindowStartupLocation = WindowStartupLocation.CenterScreen;
		try
		{
			Resources.MergedDictionaries.Add(new ResourceDictionary
			{
				Source = new Uri("pack://application:,,,/Themes/ToolsLook.xaml")
			});
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarTools.Look", ex);
		}
		SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		SetResourceReference(Control.ForegroundProperty, "TextBrush");
		if (TryFindResource("UiFont") is System.Windows.Media.FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		FontSize = 14.0;
		UseLayoutRounding = true;
		SnapsToDevicePixels = true;
		TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
		try
		{
			Icon = Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath).Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
		}
		catch (Exception)
		{
		}
		SourceInitialized += (object? s, EventArgs e) =>
		{
			try
			{
				Win11Chrome.Apply(this);
			}
			catch (Exception ex4)
			{
				Diag.Silent("LunarTools.Chrome", ex4);
			}
		};
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				_navCol,
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				}
			}
		};
		Border border = new Border
		{
			BorderThickness = new Thickness(0.0, 0.0, 1.0, 0.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "SidebarBgBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		DockPanel dockPanel = (DockPanel)(border.Child = new DockPanel
		{
			Margin = new Thickness(14.0, 14.0, 14.0, 10.0)
		});
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(6.0, 0.0, 0.0, 14.0)
		};
		System.Windows.Controls.Image image = new System.Windows.Controls.Image
		{
			Width = 38.0,
			Height = 38.0,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		try
		{
			image.Source = new BitmapImage(new Uri("pack://application:,,,/app.ico"));
		}
		catch (Exception)
		{
		}
		RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
		stackPanel.Children.Add(image);
		StackPanel stackPanel2 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel2.Children.Add(Tb(L("Lịch vạn niên", "Perpetual Calendar"), 16.0, bold: true));
		stackPanel2.Children.Add(Tb(L("CA05 · Âm dương lịch Việt Nam", "CA05 · Vietnamese lunar calendar"), 12.0, bold: false, "TextMutedBrush"));
		((TextBlock)stackPanel2.Children[0]).FontWeight = FontWeights.Bold;
		stackPanel.Children.Add(stackPanel2);
		_navLabels.Add(stackPanel2);
		DockPanel.SetDock(stackPanel, Dock.Top);
		dockPanel.Children.Add(stackPanel);
		FrameworkElement element = BuildFooter(text);
		DockPanel.SetDock(element, Dock.Bottom);
		dockPanel.Children.Add(element);
		dockPanel.Children.Add(new ScrollViewer
		{
			Content = _nav,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		});
		grid.Children.Add(border);
		Grid.SetColumn(_host, 1);
		grid.Children.Add(_host);
		Content = grid;
		AddNav(Tab.Day, "\ue787", L("Xem ngày", "Day details"), BuildDay);
		AddNav(Tab.Reminders, "\uea8f", L("Nhắc ngày giỗ, sinh nhật", "Reminders"), BuildReminders);
		AddNav(Tab.Health, "\ueb51", L("Nhắc nhở & sức khỏe", "Reminders & health"), BuildHealth);
		AddNav(Tab.Convert, "\ue8ab", L("Đổi ngày âm ↔ dương", "Lunar ↔ solar"), BuildConvert);
		AddNav(Tab.Count, "\ue8ef", L("Đếm ngày", "Date calculator"), BuildCount);
		AddNav(Tab.Age, "\ue77b", L("Xem tuổi làm nhà, cưới", "Age check"), BuildAge);
		AddNav(Tab.Couple, "\ue716", L("Xem hợp tuổi", "Compatibility"), BuildCouple);
		AddNav(Tab.GoodDays, "\ue734", L("Tìm ngày tốt", "Find good days"), BuildGoodDays);
		AddNav(Tab.Prayers, "\ue8f1", L("Văn khấn", "Prayers"), BuildPrayers);
		AddNav(Tab.Dreams, "\ue708", L("Sổ mơ", "Dream book"), BuildDreams);
		AddNav(Tab.Cast, "\ue9ce", L("Gieo quẻ", "Fortune casting"), BuildCast);
		AddNav(Tab.Numerology, "\ue7be", L("Thần số học", "Numerology"), BuildNumerology);
		AddNav(Tab.Units, "\ued5e", L("Đổi đơn vị", "Unit converter"), BuildUnits);
		AddNav(Tab.Look, "\ue790", L("Giao diện, màu sắc", "Look & colors"), BuildLook);
		PreviewKeyDown += (object s, KeyEventArgs e) =>
		{
			if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)
			{
				e.Handled = true;
				ShowSearch();
			}
		};
		SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			ApplyWidth(e.NewSize.Width);
		};
		HealthSound.Warm();
		AddHandler(UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(ForwardWheel), handledEventsToo: true);
		Activated += (object? s, EventArgs e) =>
		{
			if (_data != null && !(LunarReminderStore.LastWrite() == _dataStamp))
			{
				_data = null;
				_built.Remove(Tab.Reminders);
				_built.Remove(Tab.Health);
				_customEditing = null;
				if (_current == Tab.Reminders || _current == Tab.Health)
				{
					Show(_current);
				}
			}
		};
	}

	private static void ForwardWheel(object sender, MouseWheelEventArgs e)
	{
		if (!e.Handled && e.OriginalSource is DependencyObject d)
		{
			ComboBox comboBox = FindAncestor<ComboBox>(d);
			if (comboBox != null && !comboBox.IsDropDownOpen)
			{
				e.Handled = true;
				ScrollViewer scrollViewer = FindAncestor<ScrollViewer>(VisualTreeHelper.GetParent(comboBox));
				scrollViewer?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
				{
					RoutedEvent = UIElement.MouseWheelEvent,
					Source = scrollViewer
				});
			}
		}
	}

	private static T FindAncestor<T>(DependencyObject d) where T : DependencyObject
	{
		while (d != null && !(d is T))
		{
			d = ((d is Visual || d is Visual3D) ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d));
		}
		return d as T;
	}

	private void AddNav(Tab tab, string glyph, string text, Func<UIElement> build)
	{
		_builders[tab] = build;
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		TextBlock textBlock = new TextBlock
		{
			Text = glyph,
			FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = 17.0,
			Width = 20.0,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
		TextBlock textBlock2 = new TextBlock
		{
			Text = text,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		if (TryFindResource("NavText") is Style style)
		{
			textBlock2.Style = style;
		}
		_navLabels.Add(textBlock2);
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(textBlock2);
		RadioButton radioButton = new RadioButton
		{
			Content = stackPanel,
			GroupName = "lunar_nav",
			ToolTip = text
		};
		if (TryFindResource("NavItem") is Style style2)
		{
			radioButton.Style = style2;
		}
		radioButton.Checked += (object s, RoutedEventArgs e) =>
		{
			Show(tab);
		};
		_navItems[tab] = radioButton;
		_nav.Children.Add(radioButton);
	}

	private void Select(Tab t)
	{
		if (_navItems.TryGetValue(t, out var value))
		{
			if (value.IsChecked == true)
			{
				Show(t);
			}
			else
			{
				value.IsChecked = true;
			}
		}
	}

	private void Show(Tab t)
	{
		try
		{
			_current = t;
			if (!_built.TryGetValue(t, out var value))
			{
				value = _builders[t]();
				_built[t] = value;
			}
			_host.Content = value;
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarTools.Show." + t, ex);
		}
	}

	private void ApplyWidth(double w)
	{
		bool flag = w < 880.0;
		_navCol.Width = new GridLength(flag ? 64.0 : 264.0);
		foreach (FrameworkElement navLabel in _navLabels)
		{
			navLabel.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
		}
		bool flag2 = w - (flag ? 64.0 : 264.0) < 780.0;
		if (flag2 != _narrow)
		{
			_narrow = flag2;
			NarrowChanged?.Invoke(flag2);
		}
	}

	private static TextBlock Tb(string s, double size = 13.5, bool bold = false, string brush = "TextBrush", Thickness? m = null)
	{
		TextBlock textBlock = new TextBlock();
		textBlock.Text = s;
		textBlock.FontSize = size;
		textBlock.FontWeight = (bold ? FontWeights.SemiBold : FontWeights.Normal);
		textBlock.TextWrapping = TextWrapping.Wrap;
		textBlock.Margin = m ?? new Thickness(0.0);
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, brush);
		return textBlock;
	}

	private Border Card(UIElement child, string title = null, Thickness? m = null)
	{
		UIElement child2 = child;
		if (title != null)
		{
			StackPanel stackPanel = new StackPanel();
			TextBlock textBlock = new TextBlock
			{
				Text = title,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
			};
			if (TryFindResource("CardTitle2") is Style style)
			{
				textBlock.Style = style;
			}
			textBlock.Margin = new Thickness(0.0, 0.0, 0.0, 12.0);
			stackPanel.Children.Add(textBlock);
			stackPanel.Children.Add(child);
			child2 = stackPanel;
		}
		Border border = new Border
		{
			Child = child2
		};
		if (TryFindResource("TCard") is Style style2)
		{
			border.Style = style2;
		}
		border.Padding = new Thickness(18.0, 16.0, 18.0, 16.0);
		border.Margin = m ?? new Thickness(0.0, 0.0, 0.0, 14.0);
		return border;
	}

	private static FrameworkElement Field(string label, FrameworkElement control, double minWidth = 0.0)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(156.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		if (!string.IsNullOrWhiteSpace(label))
		{
			TextBlock textBlock = Tb(label, 14.0, bold: false, "TextBrush", new Thickness(0.0, 0.0, 14.0, 0.0));
			textBlock.VerticalAlignment = ((!(control is WrapPanel) && !(control is TextBox { AcceptsReturn: not false })) ? VerticalAlignment.Center : VerticalAlignment.Top);
			if (textBlock.VerticalAlignment == VerticalAlignment.Top)
			{
				textBlock.Margin = new Thickness(0.0, 4.0, 14.0, 0.0);
			}
			grid.Children.Add(textBlock);
		}
		if (control.HorizontalAlignment == HorizontalAlignment.Stretch && !(control is TextBox) && !(control is WrapPanel))
		{
			control.HorizontalAlignment = HorizontalAlignment.Left;
		}
		if (control is TextBox textBox2 && double.IsNaN(textBox2.Width))
		{
			textBox2.MaxWidth = 460.0;
			textBox2.HorizontalAlignment = HorizontalAlignment.Stretch;
		}
		else if (!double.IsNaN(control.Width))
		{
			control.HorizontalAlignment = HorizontalAlignment.Left;
		}
		Grid.SetColumn(control, 1);
		grid.Children.Add(control);
		return grid;
	}

	private static StackPanel Fields(params UIElement[] items)
	{
		StackPanel stackPanel = new StackPanel();
		foreach (UIElement element in items)
		{
			stackPanel.Children.Add(element);
		}
		return stackPanel;
	}

	private Button Btn(string s, Action act, bool primary = false)
	{
		Button button = new Button
		{
			Content = s,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			MinWidth = 88.0
		};
		if (TryFindResource(primary ? "BtnMain" : "BtnSoft") is Style style)
		{
			button.Style = style;
		}
		button.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		button.Click += (object obj, RoutedEventArgs e) =>
		{
			act();
		};
		return button;
	}

	private FrameworkElement SwitchRow(string title, string desc, bool on, Action<bool> changed, Thickness? m = null)
	{
		DockPanel dockPanel = new DockPanel
		{
			Margin = (m ?? new Thickness(0.0, 0.0, 0.0, 12.0))
		};
		ToggleButton sw = new ToggleButton
		{
			IsChecked = on,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(16.0, 0.0, 0.0, 0.0),
			ToolTip = title
		};
		if (TryFindResource("Switch") is Style style)
		{
			sw.Style = style;
		}
		sw.Click += (object s, RoutedEventArgs e) =>
		{
			changed(sw.IsChecked == true);
		};
		DockPanel.SetDock(sw, Dock.Right);
		dockPanel.Children.Add(sw);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock element = Tb(title, 14.0, bold: true);
		stackPanel.Children.Add(element);
		if (!string.IsNullOrEmpty(desc))
		{
			TextBlock textBlock = new TextBlock
			{
				Text = desc,
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
			};
			if (TryFindResource("Muted") is Style style2)
			{
				textBlock.Style = style2;
			}
			else
			{
				textBlock.TextWrapping = TextWrapping.Wrap;
			}
			stackPanel.Children.Add(textBlock);
		}
		dockPanel.Children.Add(stackPanel);
		return dockPanel;
	}

	private void OpenMainApp()
	{
		try
		{
			Window window = Application.Current?.MainWindow;
			if (window != null && window != this && !(window is LunarToolsWindow) && window.GetType().Name == "MainWindow")
			{
				if (!window.IsVisible)
				{
					window.Show();
				}
				if (window.WindowState == WindowState.Minimized)
				{
					window.WindowState = WindowState.Normal;
				}
				window.Activate();
			}
			else
			{
				string processPath = Environment.ProcessPath;
				if (!string.IsNullOrEmpty(processPath))
				{
					Process.Start(new ProcessStartInfo(processPath)
					{
						UseShellExecute = true
					});
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarTools.OpenMain", ex);
		}
	}

	private FrameworkElement BuildFooter(string ver)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(6.0, 10.0, 0.0, 0.0)
		};
		Border border = new Border
		{
			Height = 1.0,
			Margin = new Thickness(-6.0, 0.0, 0.0, 10.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "LineBrush");
		stackPanel.Children.Add(border);
		stackPanel.Children.Add(Tb("CA05 " + ver, 12.5, bold: true, "TextMutedBrush"));
		stackPanel.Children.Add(Tb(L("Tác giả: Nguyễn Chí Công", "By Nguyễn Chí Công"), 12.5, bold: false, "TextBrush", new Thickness(0.0, 2.0, 0.0, 0.0)));
		TextBlock site = Tb("hoangngocquanganh.com ↗", 12.5, bold: true, "AccentBrush", new Thickness(0.0, 2.0, 0.0, 0.0));
		site.Cursor = Cursors.Hand;
		site.ToolTip = L("Mở trang web CA05", "Open the CA05 website");
		site.MouseEnter += (object s, MouseEventArgs e) =>
		{
			site.TextDecorations = TextDecorations.Underline;
		};
		site.MouseLeave += (object s, MouseEventArgs e) =>
		{
			site.TextDecorations = null;
		};
		site.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			OpenUri("https://hoangngocquanganh.com/");
		};
		stackPanel.Children.Add(site);
		Button button = Btn(L("Mở CA05", "Open CA05"), OpenMainApp, primary: true);
		button.HorizontalAlignment = HorizontalAlignment.Stretch;
		button.Margin = new Thickness(-6.0, 12.0, 0.0, 0.0);
		button.ToolTip = L("Mở cửa sổ chính CA05 (kiểm tra máy, công cụ, cài đặt)", "Open the main CA05 window (checks, tools, settings)");
		stackPanel.Children.Add(button);
		_navLabels.Add(stackPanel);
		return stackPanel;
	}

	private static ComboBox Numbers(int from, int to, int sel, double w = 76.0)
	{
		ComboBox comboBox = new ComboBox
		{
			Width = w
		};
		for (int i = from; i <= to; i++)
		{
			comboBox.Items.Add(i);
		}
		comboBox.SelectedItem = Math.Clamp(sel, from, to);
		return comboBox;
	}

	private static ComboBox Choices(double w, params string[] items)
	{
		ComboBox comboBox = new ComboBox
		{
			Width = w
		};
		foreach (string newItem in items)
		{
			comboBox.Items.Add(newItem);
		}
		comboBox.SelectedIndex = 0;
		return comboBox;
	}

	private static TextBox Input(double w, string text = "")
	{
		return new TextBox
		{
			Width = w,
			Text = text
		};
	}

	private static int? IntOf(TextBox t, int min, int max)
	{
		if (!int.TryParse(t.Text.Trim(), out var result) || result < min || result > max)
		{
			return null;
		}
		return result;
	}

	private UIElement Page(string title, string desc, UIElement body)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(28.0, 22.0, 28.0, 28.0),
			MaxWidth = 1160.0,
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		TextBlock textBlock = new TextBlock
		{
			Text = title,
			TextWrapping = TextWrapping.Wrap
		};
		if (TryFindResource("PageTitle") is Style style)
		{
			textBlock.Style = style;
		}
		stackPanel.Children.Add(textBlock);
		TextBlock textBlock2 = new TextBlock
		{
			Text = (desc ?? "")
		};
		if (TryFindResource("PageSub") is Style style2)
		{
			textBlock2.Style = style2;
		}
		else
		{
			textBlock2.TextWrapping = TextWrapping.Wrap;
			textBlock2.Margin = new Thickness(0.0, 4.0, 0.0, 14.0);
		}
		stackPanel.Children.Add(textBlock2);
		stackPanel.Children.Add(body);
		return new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Content = stackPanel
		};
	}

	private static Grid InfoGrid(IEnumerable<(string Label, string Value, string Brush)> rows)
	{
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(150.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		int num = 0;
		foreach (var (s, s2, text) in rows)
		{
			grid.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
			TextBlock element = Tb(s, 13.5, bold: false, "TextMutedBrush", new Thickness(0.0, 4.0, 12.0, 4.0));
			TextBlock element2 = Tb(s2, 13.5, bold: true, text ?? "TextBrush", new Thickness(0.0, 4.0, 0.0, 4.0));
			Grid.SetRow(element, num);
			Grid.SetRow(element2, num);
			Grid.SetColumn(element2, 1);
			grid.Children.Add(element);
			grid.Children.Add(element2);
			num++;
		}
		return grid;
	}

	private Border Chip(string text, string fg, string bg)
	{
		Border border = new Border();
		border.CornerRadius = new CornerRadius(10.0);
		border.Padding = new Thickness(9.0, 2.0, 9.0, 3.0);
		border.Margin = new Thickness(0.0, 0.0, 6.0, 4.0);
		border.Child = Tb(text, 12.5, bold: true, fg);
		border.SetResourceReference(Border.BackgroundProperty, bg);
		return border;
	}

	private Grid TwoPane(UIElement a, UIElement b, double ratioA = 1.0, double ratioB = 1.0)
	{
		Grid g = new Grid();
		g.Children.Add(a);
		g.Children.Add(b);
		Lay(_narrow);
		NarrowChanged += Lay;
		g.Loaded += (object s, RoutedEventArgs e) =>
		{
			NarrowChanged -= Lay;
			NarrowChanged += Lay;
			Lay(_narrow);
		};
		g.Unloaded += (object s, RoutedEventArgs e) =>
		{
			NarrowChanged -= Lay;
		};
		return g;
		void Lay(bool narrow)
		{
			g.ColumnDefinitions.Clear();
			g.RowDefinitions.Clear();
			if (narrow)
			{
				g.RowDefinitions.Add(new RowDefinition
				{
					Height = GridLength.Auto
				});
				g.RowDefinitions.Add(new RowDefinition
				{
					Height = GridLength.Auto
				});
				Grid.SetColumn(a, 0);
				Grid.SetRow(a, 0);
				Grid.SetColumn(b, 0);
				Grid.SetRow(b, 1);
			}
			else
			{
				g.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = new GridLength(ratioA, GridUnitType.Star)
				});
				g.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = new GridLength(16.0)
				});
				g.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = new GridLength(ratioB, GridUnitType.Star)
				});
				Grid.SetRow(a, 0);
				Grid.SetColumn(a, 0);
				Grid.SetRow(b, 0);
				Grid.SetColumn(b, 2);
			}
		}
	}

	private static string Weekday(DateTime d)
	{
		if (!En)
		{
			return WeekdayVi(d.DayOfWeek);
		}
		return d.ToString("dddd", CultureInfo.InvariantCulture);
	}

	private static string WeekdayVi(DayOfWeek w)
	{
		return w switch
		{
			DayOfWeek.Monday => "Thứ Hai", 
			DayOfWeek.Tuesday => "Thứ Ba", 
			DayOfWeek.Wednesday => "Thứ Tư", 
			DayOfWeek.Thursday => "Thứ Năm", 
			DayOfWeek.Friday => "Thứ Sáu", 
			DayOfWeek.Saturday => "Thứ Bảy", 
			_ => "Chủ Nhật", 
		};
	}

	private static Border KindBadge(ReminderKind k, double size = 38.0)
	{
		(string Fg, string Bg) tuple = KindColors(k);
		string item = tuple.Fg;
		string item2 = tuple.Bg;
		TextBlock textBlock = new TextBlock
		{
			Text = KindIcon(k).Trim(),
			FontSize = size * 0.5,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (Application.Current?.TryFindResource("TipFont") is System.Windows.Media.FontFamily fontFamily)
		{
			textBlock.FontFamily = fontFamily;
		}
		Border border = new Border();
		border.Width = size;
		border.Height = size;
		border.CornerRadius = new CornerRadius(size * 0.28);
		border.BorderThickness = new Thickness(1.5);
		border.Child = textBlock;
		border.VerticalAlignment = VerticalAlignment.Center;
		border.SetResourceReference(Border.BackgroundProperty, item2);
		border.SetResourceReference(Border.BorderBrushProperty, item);
		return border;
	}

	private static (string Fg, string Bg) KindColors(ReminderKind k)
	{
		return k switch
		{
			ReminderKind.DeathAnniversary => (Fg: "WarnBrush", Bg: "WarnBgBrush"), 
			ReminderKind.Birthday => (Fg: "ErrBrush", Bg: "ErrBgBrush"), 
			ReminderKind.Anniversary => (Fg: "AccentBrush", Bg: "AccentSoftBrush"), 
			_ => (Fg: "OkBrush", Bg: "OkBgBrush"), 
		};
	}

	private static Border ReminderBanner(LunarReminder r, string sub)
	{
		(string Fg, string Bg) tuple = KindColors(r.Kind);
		string item = tuple.Fg;
		string item2 = tuple.Bg;
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.Children.Add(KindBadge(r.Kind, 34.0));
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(Tb(r.Title, 14.0, bold: true, item));
		if (!string.IsNullOrEmpty(sub))
		{
			stackPanel.Children.Add(Tb(sub, 12.5));
		}
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		Border border = new Border();
		border.Child = grid;
		border.CornerRadius = new CornerRadius(8.0);
		border.BorderThickness = new Thickness(4.0, 1.0, 1.0, 1.0);
		border.Padding = new Thickness(8.0, 7.0, 10.0, 7.0);
		border.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		border.SetResourceReference(Border.BackgroundProperty, item2);
		border.SetResourceReference(Border.BorderBrushProperty, item);
		return border;
	}

	private static string KindIcon(ReminderKind k)
	{
		return k switch
		{
			ReminderKind.Anniversary => "\ud83d\udc9e ", 
			ReminderKind.Birthday => "\ud83c\udf82 ", 
			ReminderKind.DeathAnniversary => "\ud83d\udd6f ", 
			_ => "\ud83d\udccc ", 
		};
	}

	private UIElement BuildDay()
	{
		StackPanel stackPanel = new StackPanel();
		DatePicker dp = new DatePicker
		{
			SelectedDate = DateTime.Today,
			Width = 170.0
		};
		_dayPicker = dp;
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		wrapPanel.Children.Add(Field(L("Chọn ngày (dương lịch)", "Pick a date (solar)"), dp));
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Bottom,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		stackPanel2.Children.Add(Btn(L("‹ Hôm trước", "‹ Previous"), () =>
		{
			dp.SelectedDate = (dp.SelectedDate ?? DateTime.Today).AddDays(-1.0);
		}));
		stackPanel2.Children.Add(Btn(L("Hôm nay", "Today"), () =>
		{
			dp.SelectedDate = DateTime.Today;
		}, primary: true));
		stackPanel2.Children.Add(Btn(L("Hôm sau ›", "Next ›"), () =>
		{
			dp.SelectedDate = (dp.SelectedDate ?? DateTime.Today).AddDays(1.0);
		}));
		wrapPanel.Children.Add(stackPanel2);
		stackPanel.Children.Add(wrapPanel);
		StackPanel result = new StackPanel();
		stackPanel.Children.Add(result);
		dp.SelectedDateChanged += (object? s, SelectionChangedEventArgs e) =>
		{
			Render();
		};
		Render();
		return Page(L("Xem ngày", "Day details"), L("Toàn bộ thông tin lịch vạn niên của một ngày: âm dương, can chi, giờ tốt, phong thủy, việc nên làm và kiêng.", "Everything about a day: lunar date, stems and branches, good hours, feng shui, what to do and avoid."), stackPanel);
		static StackPanel Big(string cap, string num, string line1, string line2, string brush)
		{
			return new StackPanel
			{
				Children = 
				{
					(UIElement)Tb(cap, 12.0, bold: true, "TextMutedBrush"),
					(UIElement)Tb(num, 44.0, bold: true, brush),
					(UIElement)Tb(line1, 14.0, bold: true),
					(UIElement)Tb(line2, 12.5, bold: false, "TextMutedBrush")
				}
			};
		}
		WrapPanel Gods(IEnumerable<string> names, string fg, string bg)
		{
			WrapPanel wrapPanel2 = new WrapPanel();
			foreach (string name in names)
			{
				wrapPanel2.Children.Add(Chip(name, fg, bg));
			}
			return wrapPanel2;
		}
		static string Rate(int r)
		{
			if (r <= 0)
			{
				if (r >= 0)
				{
					return L("bình thường", "neutral");
				}
				return L("xấu", "bad");
			}
			return L("tốt", "good");
		}
		void Render()
		{
			result.Children.Clear();
			DateTime date = (dp.SelectedDate ?? DateTime.Today).Date;
			LunarDate l = VietLunarCalendar.ToLunar(date);
			bool en = En;
			(string, bool) tuple = VietLunarCalendar.DayGod(date, l, en);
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
						Width = new GridLength(1.0, GridUnitType.Star)
					}
				}
			};
			StackPanel element = Big(L("DƯƠNG LỊCH", "SOLAR"), date.Day.ToString(), L($"{Weekday(date)}, tháng {date.Month} năm {date.Year}", $"{Weekday(date)}, {date:MMMM yyyy}"), L($"Tuần {ISOWeek.GetWeekOfYear(date)} · ngày thứ {date.DayOfYear} trong năm", $"Week {ISOWeek.GetWeekOfYear(date)} · day {date.DayOfYear} of the year"), "OkBrush");
			StackPanel element2 = Big(L("ÂM LỊCH", "LUNAR"), l.Day.ToString(), VietLunarCalendar.LongLunar(l, en), L("Ngày " + VietLunarCalendar.DayName(date) + " · tháng " + VietLunarCalendar.MonthName(l.Month, l.Year), "Day " + VietLunarCalendar.DayName(date, en: true) + " · month " + VietLunarCalendar.MonthName(l.Month, l.Year, en: true)), "ErrBrush");
			Grid.SetColumn(element2, 1);
			grid.Children.Add(element);
			grid.Children.Add(element2);
			WrapPanel wrapPanel2 = new WrapPanel
			{
				Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
			};
			wrapPanel2.Children.Add(tuple.Item2 ? Chip(L("Ngày hoàng đạo · " + tuple.Item1, "Auspicious · " + tuple.Item1), "OkBrush", "OkBgBrush") : Chip(L("Ngày hắc đạo · " + tuple.Item1, "Inauspicious · " + tuple.Item1), "ErrBrush", "ErrBgBrush"));
			foreach (VietHoliday item5 in VietLunarCalendar.Holidays(date, l))
			{
				wrapPanel2.Children.Add(Chip("★ " + item5.Label(en), "ErrBrush", "ErrBgBrush"));
			}
			foreach (string item6 in VietPhongThuy.BadDayNotes(date, l, en))
			{
				wrapPanel2.Children.Add(Chip("⚠ " + item6, "ErrBrush", "ErrBgBrush"));
			}
			StackPanel stackPanel3 = new StackPanel
			{
				Children = 
				{
					(UIElement)grid,
					(UIElement)wrapPanel2
				}
			};
			foreach (LunarReminder item7 in LunarReminderLogic.On(LunarReminderStore.Cached(), date))
			{
				string text = LunarReminderLogic.Ordinal(item7, date, en);
				string sub = LunarReminderLogic.KindName(item7.Kind, en) + ((text.Length > 0) ? (" · " + text) : "") + (string.IsNullOrWhiteSpace(item7.Note) ? "" : (" · " + item7.Note));
				stackPanel3.Children.Add(ReminderBanner(item7, sub));
			}
			result.Children.Add(Card(stackPanel3));
			VietPhongThuy.Truc truc = VietPhongThuy.TrucOf(date, l, en);
			(string, bool) tuple2 = VietPhongThuy.StarOf(date, en);
			HoangLich.DayAlmanac dayAlmanac = HoangLich.For(date, en);
			(string Joy, string Wealth) tuple3 = VietPhongThuy.Directions(date, en);
			string item = tuple3.Joy;
			string item2 = tuple3.Wealth;
			(List<string> Match, string Clash) tuple4 = VietPhongThuy.Ages(date, en);
			List<string> item3 = tuple4.Match;
			string item4 = tuple4.Clash;
			string text2 = VietLunarCalendar.SolarTerm(date, en);
			Grid child = InfoGrid(new (string, string, string)[5]
			{
				(L("Mệnh ngày", "Day element"), VietLunarCalendar.DayElement(date, en), null),
				(L("Tiết khí", "Solar term"), VietLunarCalendar.IsSolarTermStart(date) ? L(text2 + " (ngày giao tiết)", text2 + " (starts today)") : text2, null),
				(L("Giờ hoàng đạo", "Good hours"), VietLunarCalendar.GoodHoursText(date, en), "OkBrush"),
				(L("Tuổi hợp", "Matching ages"), string.Join(", ", item3), "OkBrush"),
				(L("Tuổi xung", "Clashing age"), item4, "ErrBrush")
			});
			Grid child2 = InfoGrid(new (string, string, string)[5]
			{
				(L("Trực", "Officer"), truc.Name + " (" + Rate(truc.Rating) + ")", (truc.Rating > 0) ? "OkBrush" : ((truc.Rating < 0) ? "ErrBrush" : null)),
				(L("Sao (28 tú)", "Star (28 mansions)"), tuple2.Item1 + " (" + Rate(tuple2.Item2 ? 1 : (-1)) + ")", tuple2.Item2 ? "OkBrush" : "ErrBrush"),
				(L("Nên làm", "Good for"), (dayAlmanac.Good.Count > 0) ? string.Join(", ", dayAlmanac.Good) : truc.Good, "OkBrush"),
				(L("Kiêng", "Avoid"), (dayAlmanac.Avoid.Count > 0) ? string.Join(", ", dayAlmanac.Avoid) : truc.Avoid, "ErrBrush"),
				(L("Xuất hành", "Travel"), L("Hỷ thần hướng " + item + " · Tài thần hướng " + item2, "Joy god: " + item + " · Wealth god: " + item2), null)
			});
			result.Children.Add(TwoPane(Card(child, L("Thông tin ngày", "Day information")), Card(child2, L("Phong thủy", "Feng shui"))));
			StackPanel stackPanel4 = new StackPanel
			{
				Children = 
				{
					(UIElement)Tb(L("Cát thần (sao tốt)", "Good spirits"), 13.0, bold: true, "OkBrush", new Thickness(0.0, 0.0, 0.0, 4.0)),
					(UIElement)Gods(dayAlmanac.GoodGods, "OkBrush", "OkBgBrush"),
					(UIElement)Tb(L("Hung sát (sao xấu)", "Bad spirits"), 13.0, bold: true, "ErrBrush", new Thickness(0.0, 8.0, 0.0, 4.0)),
					(UIElement)Gods(dayAlmanac.BadGods, "ErrBrush", "ErrBgBrush")
				}
			};
			List<(string, string, string)> list = new List<(string, string, string)>();
			if (dayAlmanac.PengZu.Length > 0)
			{
				list.Add((L("Bành Tổ bách kỵ", "Peng Zu taboos"), dayAlmanac.PengZu, null));
			}
			if (dayAlmanac.ShaDirection != null)
			{
				list.Add((L("Hướng sát", "Sha direction"), L("Sát hướng " + dayAlmanac.ShaDirection + " — tránh xuất hành, động thổ về hướng này", "Sha in the " + dayAlmanac.ShaDirection + " — avoid travel or groundwork that way"), "WarnBrush"));
			}
			if (list.Count > 0)
			{
				Grid grid2 = InfoGrid(list);
				grid2.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
				stackPanel4.Children.Add(grid2);
			}
			TextBlock textBlock = Tb(L("Dữ liệu hoàng lịch: thư viện lunar-csharp © 2022 6tail, giấy phép MIT ↗", "Almanac data: lunar-csharp library © 2022 6tail, MIT licence ↗"), 11.5, bold: false, "TextMutedBrush", new Thickness(0.0, 10.0, 0.0, 0.0));
			textBlock.Cursor = Cursors.Hand;
			textBlock.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				OpenUri("https://github.com/6tail/lunar-csharp");
			};
			stackPanel4.Children.Add(textBlock);
			result.Children.Add(Card(stackPanel4, L("Hoàng lịch", "Almanac")));
			WrapPanel wrapPanel3 = new WrapPanel();
			foreach (var item8 in VietPhongThuy.LyThuanPhong(l, en))
			{
				Border border = new Border
				{
					CornerRadius = new CornerRadius(8.0),
					Padding = new Thickness(10.0, 6.0, 10.0, 7.0),
					Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
					Width = 150.0
				};
				border.SetResourceReference(Border.BackgroundProperty, item8.Good ? "OkBgBrush" : "SectionBgBrush");
				border.Child = new StackPanel
				{
					Children = 
					{
						(UIElement)Tb($"{item8.Chi} ({item8.From}-{item8.To}h)", 13.0, bold: true, item8.Good ? "OkBrush" : "TextBrush"),
						(UIElement)Tb(item8.Name, 12.0, bold: false, item8.Good ? "OkBrush" : "TextMutedBrush")
					}
				};
				wrapPanel3.Children.Add(border);
			}
			result.Children.Add(Card(wrapPanel3, L("Giờ xuất hành (Lý Thuần Phong) — ô xanh là giờ tốt", "Departure hours (Ly Thuan Phong) — green is good")));
		}
	}

	private LunarReminderData EnsureData()
	{
		if (_data == null)
		{
			_data = LunarReminderStore.Load();
			_dataStamp = LunarReminderStore.LastWrite();
		}
		return _data;
	}

	private UIElement BuildReminders()
	{
		EnsureData();
		_list = new StackPanel();
		_before = new List<(int, CheckBox)>();
		_editing = null;
		StackPanel stackPanel = new StackPanel();
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
			LastChildFill = false
		};
		dockPanel.Children.Add(Tb(L("Ngày đã lưu", "Saved dates"), 15.0, bold: true));
		Button button = Btn(L("+ Thêm ngày", "+ Add date"), () =>
		{
			Edit(null);
		}, primary: true);
		button.Margin = new Thickness(0.0);
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		stackPanel.Children.Add(dockPanel);
		stackPanel.Children.Add(_list);
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(Card(stackPanel));
		stackPanel2.Children.Add(BuildGeneral());
		StackPanel stackPanel3 = new StackPanel();
		_formTitle = Tb("", 15.0, bold: true, "HeaderTextBrush", new Thickness(0.0, 0.0, 0.0, 10.0));
		stackPanel3.Children.Add(_formTitle);
		_title = new TextBox
		{
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		stackPanel3.Children.Add(Field(L("Tên (VD: Giỗ ông nội, Sinh nhật mẹ)", "Name (e.g. Grandpa's anniversary)"), _title, 200.0));
		_kind = new ComboBox
		{
			Width = 190.0
		};
		foreach (ReminderKind value in Enum.GetValues(typeof(ReminderKind)))
		{
			_kind.Items.Add(LunarReminderLogic.KindName(value, En));
		}
		_repeat = Choices(170.0, L("Hằng năm", "Every year"), L("Hằng tháng", "Every month"), L("Một lần", "Once"));
		stackPanel3.Children.Add(Fields(Field(L("Loại", "Type"), _kind), Field(L("Lặp lại", "Repeat"), _repeat)));
		_lunar = new RadioButton
		{
			Content = L("Âm lịch", "Lunar"),
			GroupName = "lt_basis",
			Margin = new Thickness(0.0, 0.0, 18.0, 0.0)
		};
		_solar = new RadioButton
		{
			Content = L("Dương lịch", "Solar"),
			GroupName = "lt_basis"
		};
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		stackPanel4.Children.Add(_lunar);
		stackPanel4.Children.Add(_solar);
		_day = Numbers(1, 31, 1);
		_month = Numbers(1, 12, 1);
		_year = Input(90.0);
		_leap = new CheckBox
		{
			Content = L("Tháng nhuận", "Leap month"),
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		stackPanel3.Children.Add(Fields(Field(L("Theo lịch", "Calendar"), stackPanel4, 190.0), Field(L("Ngày", "Day"), _day, 80.0), Field(L("Tháng", "Month"), _month, 80.0), Field(L("Năm gốc", "Base year"), _year, 90.0), Field(" ", _leap, 100.0)));
		stackPanel3.Children.Add(Tb(L("Năm gốc = năm mất / năm sinh, để tự tính \"giỗ lần thứ N\", \"tròn N tuổi\". Bỏ trống nếu không rõ. Nhắc một lần thì là năm diễn ra.", "Base year = year of death / birth, used to count anniversaries and ages. Optional. For one-time reminders it is the event year."), 12.0, bold: false, "TextMutedBrush", new Thickness(0.0, -4.0, 0.0, 10.0)));
		WrapPanel wrapPanel = new WrapPanel();
		int[] array = new int[6] { 0, 1, 2, 3, 7, 14 };
		foreach (int num2 in array)
		{
			CheckBox checkBox = new CheckBox
			{
				Content = ((num2 == 0) ? L("Đúng ngày", "On the day") : L($"Trước {num2} ngày", $"{num2} days before")),
				Margin = new Thickness(0.0, 0.0, 16.0, 6.0)
			};
			_before.Add((num2, checkBox));
			wrapPanel.Children.Add(checkBox);
		}
		stackPanel3.Children.Add(Field(L("Nhắc khi nào", "Remind me"), wrapPanel, 200.0));
		_hour = Numbers(0, 23, 7, 70.0);
		_minute = new ComboBox
		{
			Width = 70.0
		};
		array = new int[4] { 0, 15, 30, 45 };
		foreach (int num3 in array)
		{
			_minute.Items.Add(num3.ToString("00"));
		}
		StackPanel stackPanel5 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel5.Children.Add(_hour);
		stackPanel5.Children.Add(new TextBlock
		{
			Text = " : ",
			VerticalAlignment = VerticalAlignment.Center
		});
		stackPanel5.Children.Add(_minute);
		stackPanel3.Children.Add(Field(L("Giờ nhắc", "Time"), stackPanel5));
		_note = new TextBox
		{
			MinHeight = 60.0,
			TextWrapping = TextWrapping.Wrap,
			AcceptsReturn = true,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		};
		stackPanel3.Children.Add(Field(L("Ghi chú (hiện trong thông báo)", "Note (shown in the notification)"), _note, 200.0));
		_preview = Tb("", 13.5, bold: true, "AccentBrush", new Thickness(0.0, 2.0, 0.0, 12.0));
		stackPanel3.Children.Add(_preview);
		WrapPanel wrapPanel2 = new WrapPanel();
		wrapPanel2.Children.Add(Btn(L("Lưu", "Save"), SaveEditing, primary: true));
		wrapPanel2.Children.Add(Btn(L("Thử thông báo", "Test notification"), TestCard));
		_btnDelete = Btn(L("Xoá", "Delete"), DeleteEditing);
		if (TryFindResource("DangerButton") is Style style)
		{
			_btnDelete.Style = style;
		}
		wrapPanel2.Children.Add(_btnDelete);
		stackPanel3.Children.Add(wrapPanel2);
		_status = Tb("", 12.5, bold: false, "TextMutedBrush", new Thickness(0.0, 10.0, 0.0, 0.0));
		stackPanel3.Children.Add(_status);
		_kind.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			if (_kind.SelectedIndex == 0)
			{
				_lunar.IsChecked = true;
			}
			else if (_kind.SelectedIndex == 1)
			{
				_solar.IsChecked = true;
			}
		};
		ComboBox[] array2 = new ComboBox[6] { _kind, _day, _month, _repeat, _hour, _minute };
		for (int num = 0; num < array2.Length; num++)
		{
			array2[num].SelectionChanged += (object s, SelectionChangedEventArgs e) =>
			{
				UpdatePreview();
			};
		}
		_lunar.Checked += (object s, RoutedEventArgs e) =>
		{
			UpdatePreview();
		};
		_solar.Checked += (object s, RoutedEventArgs e) =>
		{
			UpdatePreview();
		};
		_leap.Click += (object s, RoutedEventArgs e) =>
		{
			UpdatePreview();
		};
		_year.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			UpdatePreview();
		};
		RefreshList();
		Edit(null);
		return Page(L("Nhắc ngày giỗ, sinh nhật", "Reminders"), L("Đến hạn sẽ hiện thẻ nhắc ở góc màn hình, kể cả khi đã tắt CA05. Máy tắt lúc đến giờ thì bật lên sẽ nhắc bù.", "A reminder card pops up in the screen corner when due, even with CA05 closed. Missed reminders are shown when the PC is back on."), TwoPane(stackPanel2, Card(stackPanel3), 1.0, 1.15));
	}

	private UIElement BuildGeneral()
	{
		StackPanel stackPanel = new StackPanel();
		bool moonOn = _data.RemindNewFullMoon;
		bool holOn = _data.RemindHolidays;
		ComboBox moonDays = Numbers(0, 3, _data.NewFullMoonDaysBefore, 70.0);
		ComboBox holDays = Numbers(0, 7, _data.HolidayDaysBefore, 70.0);
		ComboBox hour = Numbers(0, 23, _data.DefaultHour, 70.0);
		stackPanel.Children.Add(SwitchRow(L("Mùng 1 và Rằm", "1st and 15th lunar day"), L("Nhắc chuẩn bị đồ cúng.", "A heads-up to prepare offerings."), moonOn, (bool v) =>
		{
			moonOn = v;
			Apply();
		}));
		stackPanel.Children.Add(SwitchRow(L("Ngày lễ, Tết", "Holidays, Tet"), L("Ngày lễ, Tết và các ngày cúng truyền thống.", "Public holidays, Tet and traditional offering days."), holOn, (bool v) =>
		{
			holOn = v;
			Apply();
		}));
		stackPanel.Children.Add(Fields(Field(L("Mùng 1 / Rằm: nhắc trước (ngày)", "1st / 15th: days before"), moonDays, 150.0), Field(L("Ngày lễ: nhắc trước (ngày)", "Holidays: days before"), holDays, 150.0), Field(L("Giờ nhắc", "Hour"), hour, 80.0)));
		moonDays.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Apply();
		};
		holDays.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Apply();
		};
		hour.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Apply();
		};
		return Card(stackPanel, L("Nhắc chung", "General reminders"));
		void Apply()
		{
			_data.RemindNewFullMoon = moonOn;
			_data.NewFullMoonDaysBefore = (int)moonDays.SelectedItem;
			_data.RemindHolidays = holOn;
			_data.HolidayDaysBefore = (int)holDays.SelectedItem;
			_data.DefaultHour = (int)hour.SelectedItem;
			Persist();
		}
	}

	private void RefreshList()
	{
		_list.Children.Clear();
		DateTime today = DateTime.Today;
		if (_data.Items.Count == 0)
		{
			_list.Children.Add(Tb(L("Chưa có ngày nào. Bấm \"+ Thêm ngày\" để thêm ngày giỗ, sinh nhật, kỷ niệm…", "No dates yet. Click \"+ Add date\" to add an anniversary, birthday…"), 13.0, bold: false, "TextMutedBrush"));
			return;
		}
		foreach (LunarReminder r in _data.Items.OrderBy((LunarReminder x) => LunarReminderLogic.NextOccurrence(x, today) ?? DateTime.MaxValue))
		{
			DateTime? dateTime = LunarReminderLogic.NextOccurrence(r, today);
			int num = (dateTime.HasValue ? (dateTime.Value - today).Days : (-1));
			Grid grid = new Grid
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 0.0)
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.Children.Add(KindBadge(r.Kind));
			StackPanel stackPanel = new StackPanel
			{
				Margin = new Thickness(12.0, 0.0, 8.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			Grid.SetColumn(stackPanel, 1);
			stackPanel.Children.Add(Tb(string.IsNullOrWhiteSpace(r.Title) ? LunarReminderLogic.KindName(r.Kind, En) : r.Title, 14.0, bold: true));
			string text = (dateTime.HasValue ? LunarReminderLogic.Ordinal(r, dateTime.Value, En) : "");
			stackPanel.Children.Add(Tb(LunarReminderLogic.DateText(r, En) + (dateTime.HasValue ? $" · {dateTime.Value:dd/MM/yyyy}" : "") + ((text.Length > 0) ? (" · " + text) : ""), 12.5, bold: false, "TextMutedBrush"));
			grid.Children.Add(stackPanel);
			Border border;
			if (num < 0)
			{
				border = Chip(L("đã qua", "passed"), "TextMutedBrush", "NaBgBrush");
			}
			else if (num != 0)
			{
				border = ((num <= 7) ? Chip(L($"còn {num} ngày", $"in {num} days"), "WarnBrush", "WarnBgBrush") : Chip(L($"còn {num} ngày", $"in {num} days"), "AccentBrush", "AccentSoftBrush"));
			}
			else
			{
				border = Chip(L("hôm nay", "today"), "ErrBrush", "ErrBgBrush");
			}
			border.VerticalAlignment = VerticalAlignment.Center;
			Grid.SetColumn(border, 2);
			grid.Children.Add(border);
			Border item = new Border
			{
				Child = grid,
				Padding = new Thickness(10.0, 8.0, 10.0, 8.0),
				CornerRadius = new CornerRadius(6.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0),
				Cursor = Cursors.Hand,
				Opacity = (r.Enabled ? 1.0 : 0.55)
			};
			item.SetResourceReference(Border.BackgroundProperty, (r == _editing) ? "SelectedBrush" : "SectionBgBrush");
			item.MouseEnter += (object a, MouseEventArgs e) =>
			{
				if (r != _editing)
				{
					item.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
				}
			};
			item.MouseLeave += (object a, MouseEventArgs e) =>
			{
				item.SetResourceReference(Border.BackgroundProperty, (r == _editing) ? "SelectedBrush" : "SectionBgBrush");
			};
			item.MouseLeftButtonUp += (object a, MouseButtonEventArgs e) =>
			{
				Edit(r);
			};
			_list.Children.Add(item);
		}
	}

	private void Edit(LunarReminder r)
	{
		_editing = r;
		LunarReminder lunarReminder = r ?? new LunarReminder
		{
			Kind = ReminderKind.DeathAnniversary,
			Hour = (_data?.DefaultHour ?? 7),
			DaysBefore = new List<int> { 0, 1 }
		};
		_formTitle.Text = ((r == null) ? L("Thêm ngày mới", "New date") : L("Sửa ngày nhắc", "Edit reminder"));
		_btnDelete.Visibility = ((r == null) ? Visibility.Collapsed : Visibility.Visible);
		_title.Text = lunarReminder.Title;
		_kind.SelectedIndex = (int)lunarReminder.Kind;
		_lunar.IsChecked = lunarReminder.Lunar;
		_solar.IsChecked = !lunarReminder.Lunar;
		_day.SelectedItem = Math.Clamp(lunarReminder.Day, 1, 31);
		_month.SelectedItem = Math.Clamp(lunarReminder.Month, 1, 12);
		_leap.IsChecked = lunarReminder.Leap;
		_year.Text = ((lunarReminder.Year > 0) ? lunarReminder.Year.ToString(CultureInfo.InvariantCulture) : "");
		_repeat.SelectedIndex = (int)lunarReminder.Repeat;
		foreach (var item2 in _before)
		{
			var (item, _) = item2;
			item2.Box.IsChecked = lunarReminder.DaysBefore?.Contains(item) ?? false;
		}
		_hour.SelectedItem = Math.Clamp(lunarReminder.Hour, 0, 23);
		_minute.SelectedItem = (lunarReminder.Minute / 15 * 15).ToString("00");
		_note.Text = lunarReminder.Note;
		_status.Text = "";
		UpdatePreview();
		RefreshList();
	}

	private LunarReminder FromForm(LunarReminder into)
	{
		into.Title = _title.Text.Trim();
		into.Kind = (ReminderKind)Math.Max(0, _kind.SelectedIndex);
		into.Lunar = _lunar.IsChecked == true;
		into.Day = (int)(_day.SelectedItem ?? ((object)1));
		into.Month = (int)(_month.SelectedItem ?? ((object)1));
		into.Leap = _leap.IsChecked == true;
		into.Year = IntOf(_year, 1800, 2199).GetValueOrDefault();
		into.Repeat = (ReminderRepeat)Math.Max(0, _repeat.SelectedIndex);
		into.DaysBefore = (from b in _before
			where b.Box.IsChecked == true
			select b.Days).ToList();
		into.Hour = (int)(_hour.SelectedItem ?? ((object)7));
		into.Minute = (int.TryParse(_minute.SelectedItem as string, out var result) ? result : 0);
		into.Note = _note.Text.Trim();
		return into;
	}

	private void UpdatePreview()
	{
		if (_preview == null || _title == null || _leap == null)
		{
			return;
		}
		try
		{
			LunarReminder lunarReminder = FromForm(new LunarReminder());
			_leap.IsEnabled = lunarReminder.Lunar && lunarReminder.Repeat == ReminderRepeat.Once;
			_month.IsEnabled = lunarReminder.Repeat != ReminderRepeat.Monthly;
			if (lunarReminder.Repeat == ReminderRepeat.Once && lunarReminder.Year == 0)
			{
				_preview.Text = L("Nhắc một lần: nhập năm diễn ra.", "One-time reminder: enter the year.");
				return;
			}
			DateTime? dateTime = LunarReminderLogic.NextOccurrence(lunarReminder, DateTime.Today);
			if (!dateTime.HasValue)
			{
				_preview.Text = L("Ngày này đã qua hoặc không có trong lịch.", "This date has passed or does not exist.");
				return;
			}
			int days = (dateTime.Value - DateTime.Today).Days;
			string text = LunarReminderLogic.Ordinal(lunarReminder, dateTime.Value, En);
			string value = VietLunarCalendar.LongLunar(VietLunarCalendar.ToLunar(dateTime.Value), En);
			_preview.Text = L($"Lần tới: {Weekday(dateTime.Value)} {dateTime.Value:dd/MM/yyyy} ({value}) · còn {days} ngày", $"Next: {Weekday(dateTime.Value)} {dateTime.Value:dd/MM/yyyy} ({value}) · in {days} days") + ((text.Length > 0) ? (" · " + text) : "");
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarTools.Preview", ex);
		}
	}

	private void SaveEditing()
	{
		LunarReminder lunarReminder = FromForm(new LunarReminder());
		if (lunarReminder.Title.Length == 0)
		{
			_status.Text = L("Nhập tên trước khi lưu.", "Enter a name first.");
			_title.Focus();
			return;
		}
		if (lunarReminder.Repeat == ReminderRepeat.Once && lunarReminder.Year == 0)
		{
			_status.Text = L("Nhắc một lần cần năm.", "A one-time reminder needs a year.");
			_year.Focus();
			return;
		}
		LunarReminder lunarReminder2 = _editing ?? new LunarReminder();
		FromForm(lunarReminder2);
		if (lunarReminder2.DaysBefore.Count == 0)
		{
			lunarReminder2.DaysBefore.Add(0);
		}
		if (_editing == null)
		{
			_data.Items.Add(lunarReminder2);
		}
		Persist();
		Edit(lunarReminder2);
		_status.Text = L("✓ Đã lưu. Đến hạn sẽ hiện thẻ nhắc ở góc màn hình (tắt CA05 vẫn nhắc).", "✓ Saved. A reminder card will pop up when due (works with CA05 closed).");
	}

	private void DeleteEditing()
	{
		LunarReminder editing = _editing;
		if (editing != null && MessageBox.Show(this, L("Xoá \"" + editing.Title + "\"?", "Delete \"" + editing.Title + "\"?"), Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
		{
			_data.Items.Remove(editing);
			Persist();
			Edit(null);
		}
	}

	private void TestCard()
	{
		ShowSample(FromForm(new LunarReminder()));
	}

	internal static void ShowSample(LunarReminder r)
	{
		if (string.IsNullOrWhiteSpace(r.Title))
		{
			r.Title = LunarReminderLogic.KindName(r.Kind, En);
		}
		r.Enabled = true;
		DateTime dateTime = LunarReminderLogic.NextOccurrence(r, DateTime.Today) ?? DateTime.Today;
		LunarReminderData data = new LunarReminderData
		{
			Items = { r },
			RemindNewFullMoon = false,
			RemindHolidays = false
		};
		foreach (int item in (from n in r.DaysBefore ?? new List<int>()
			where n > 0
			orderby n descending
			select n).Take(1).ToList())
		{
			DateTime now = dateTime.AddDays(-item).Date.AddHours(r.Hour).AddMinutes(r.Minute);
			if (now.Date < DateTime.Today)
			{
				continue;
			}
			foreach (DueReminder item2 in LunarReminderLogic.Due(data, now, new HashSet<string>(), En))
			{
				ReminderCard.Show(item2.Title, item2.Body, item2.DaysLeft == 0, item2.Icon);
			}
		}
		foreach (DueReminder item3 in from x in LunarReminderLogic.Due(data, dateTime.Date.AddHours(r.Hour).AddMinutes(r.Minute), new HashSet<string>(), En)
			where x.DaysLeft == 0
			select x)
		{
			ReminderCard.Show(item3.Title, item3.Body, today: true, item3.Icon);
		}
	}

	private void Persist()
	{
		if (LunarReminderStore.LastWrite() != _dataStamp && _data.Health?.Custom != null)
		{
			try
			{
				HashSet<string> hashSet = (from c in LunarReminderStore.Load().Health?.Custom ?? new List<CustomReminder>()
					where !c.Enabled && c.OnceAt.HasValue
					select c.Id).ToHashSet();
				foreach (CustomReminder item in _data.Health.Custom)
				{
					if (item.OnceAt.HasValue && hashSet.Contains(item.Id))
					{
						item.Enabled = false;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("LunarTools.PersistMerge", ex);
			}
		}
		LunarReminderStore.Save(_data);
		_dataStamp = LunarReminderStore.LastWrite();
		if (!_data.Items.Any((LunarReminder i) => i.Enabled) && !_data.RemindNewFullMoon && !_data.RemindHolidays)
		{
			HealthSettings health = _data.Health;
			if (health == null || !health.AnyEnabled)
			{
				return;
			}
		}
		LunarClockHost.EnsureForReminders();
	}

	private UIElement BuildConvert()
	{
		StackPanel stackPanel = new StackPanel();
		DatePicker dp = new DatePicker
		{
			SelectedDate = DateTime.Today,
			Width = 170.0
		};
		stackPanel.Children.Add(Field(L("Ngày dương lịch", "Solar date"), dp));
		StackPanel outA = new StackPanel();
		stackPanel.Children.Add(outA);
		dp.SelectedDateChanged += (object? s, SelectionChangedEventArgs e) =>
		{
			ShowA();
		};
		ShowA();
		StackPanel stackPanel2 = new StackPanel();
		ComboBox ld = Numbers(1, 30, 1);
		ComboBox lm = Numbers(1, 12, 1);
		TextBox ly = Input(90.0, VietLunarCalendar.ToLunar(DateTime.Today).Year.ToString(CultureInfo.InvariantCulture));
		CheckBox leap = new CheckBox
		{
			Content = L("Tháng nhuận", "Leap month"),
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		stackPanel2.Children.Add(Fields(Field(L("Ngày âm", "Lunar day"), ld, 80.0), Field(L("Tháng âm", "Lunar month"), lm, 80.0), Field(L("Năm âm", "Lunar year"), ly, 90.0), Field(" ", leap, 110.0)));
		StackPanel outB = new StackPanel();
		stackPanel2.Children.Add(outB);
		ld.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			ShowB();
		};
		lm.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			ShowB();
		};
		ly.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			ShowB();
		};
		leap.Click += (object s, RoutedEventArgs e) =>
		{
			ShowB();
		};
		ShowB();
		StackPanel stackPanel3 = new StackPanel();
		stackPanel3.Children.Add(TwoPane(Card(stackPanel, L("Dương lịch → Âm lịch", "Solar → Lunar")), Card(stackPanel2, L("Âm lịch → Dương lịch", "Lunar → Solar"))));
		DateTime today = DateTime.Today;
		LunarDate lunarDate = VietLunarCalendar.ToLunar(today);
		DateTime dateTime = ((VietLunarCalendar.TetOf(lunarDate.Year) >= today) ? VietLunarCalendar.TetOf(lunarDate.Year) : VietLunarCalendar.TetOf(lunarDate.Year + 1));
		int days = (dateTime - today).Days;
		StackPanel stackPanel4 = new StackPanel();
		stackPanel4.Children.Add(Tb((days == 0) ? L("\ud83e\udde7 Hôm nay là Tết Nguyên Đán!", "\ud83e\udde7 Today is Lunar New Year!") : L($"\ud83e\udde7 Còn {days} ngày đến Tết Nguyên Đán ({Weekday(dateTime)}, {dateTime:dd/MM/yyyy})", $"\ud83e\udde7 {days} days until Lunar New Year ({Weekday(dateTime)}, {dateTime:dd/MM/yyyy})"), 16.0, bold: true, "ErrBrush", new Thickness(0.0, 0.0, 0.0, 8.0)));
		List<(string, string, string)> list = new List<(string, string, string)>();
		DateTime dateTime2 = today;
		for (int num = 0; num < 6; num++)
		{
			(VietHoliday, DateTime)? tuple = VietLunarCalendar.NextMajorHoliday(dateTime2);
			if (!tuple.HasValue)
			{
				break;
			}
			list.Add((tuple.Value.Item1.Label(En), L($"{tuple.Value.Item2:dd/MM/yyyy} · còn {(tuple.Value.Item2 - today).Days} ngày", $"{tuple.Value.Item2:dd/MM/yyyy} · in {(tuple.Value.Item2 - today).Days} days"), null));
			dateTime2 = tuple.Value.Item2;
		}
		stackPanel4.Children.Add(InfoGrid(list));
		stackPanel3.Children.Add(Card(stackPanel4, L("Sắp tới", "Coming up")));
		return Page(L("Đổi ngày âm ↔ dương", "Lunar ↔ solar converter"), L("Đổi qua lại giữa âm lịch và dương lịch Việt Nam (1800–2199), có tháng nhuận.", "Convert between the Vietnamese lunar and solar calendars (1800–2199), leap months included."), stackPanel3);
		void ShowA()
		{
			outA.Children.Clear();
			DateTime? selectedDate = dp.SelectedDate;
			if (selectedDate.HasValue)
			{
				DateTime valueOrDefault = selectedDate.GetValueOrDefault();
				LunarDate l = VietLunarCalendar.ToLunar(valueOrDefault);
				outA.Children.Add(Tb(VietLunarCalendar.LongLunar(l, En), 17.0, bold: true, "ErrBrush", new Thickness(0.0, 4.0, 0.0, 4.0)));
				outA.Children.Add(Tb(L($"{Weekday(valueOrDefault)} · ngày {VietLunarCalendar.DayName(valueOrDefault)} · tháng {VietLunarCalendar.MonthName(l.Month, l.Year)}", $"{Weekday(valueOrDefault)} · day {VietLunarCalendar.DayName(valueOrDefault, en: true)} · month {VietLunarCalendar.MonthName(l.Month, l.Year, en: true)}"), 13.0, bold: false, "TextMutedBrush"));
			}
		}
		void ShowB()
		{
			outB.Children.Clear();
			int? num2 = IntOf(ly, 1800, 2199);
			if (!num2.HasValue)
			{
				outB.Children.Add(Tb(L("Năm từ 1800 đến 2199.", "Year must be 1800–2199."), 13.0, bold: false, "WarnBrush"));
			}
			else
			{
				DateTime? dateTime3 = VietLunarCalendar.ToSolar((int)ld.SelectedItem, (int)lm.SelectedItem, num2.Value, leap.IsChecked == true);
				if (dateTime3.HasValue)
				{
					outB.Children.Add(Tb(L($"{Weekday(dateTime3.Value)}, {dateTime3.Value:dd/MM/yyyy}", $"{Weekday(dateTime3.Value)}, {dateTime3.Value:dd/MM/yyyy}"), 17.0, bold: true, "OkBrush", new Thickness(0.0, 4.0, 0.0, 4.0)));
					outB.Children.Add(Tb(L("Ngày " + VietLunarCalendar.DayName(dateTime3.Value), "Day " + VietLunarCalendar.DayName(dateTime3.Value, en: true)), 13.0, bold: false, "TextMutedBrush"));
				}
				else
				{
					outB.Children.Add(Tb((leap.IsChecked == true) ? L("Năm này không có tháng nhuận đó, hoặc tháng chỉ có 29 ngày.", "That leap month does not exist this year, or the month has only 29 days.") : L("Tháng này chỉ có 29 ngày.", "This month has only 29 days."), 13.0, bold: false, "WarnBrush"));
				}
			}
		}
	}

	private UIElement BuildCount()
	{
		StackPanel stackPanel = new StackPanel();
		DatePicker d1 = new DatePicker
		{
			SelectedDate = DateTime.Today,
			Width = 170.0
		};
		DatePicker d2 = new DatePicker
		{
			SelectedDate = DateTime.Today.AddDays(100.0),
			Width = 170.0
		};
		stackPanel.Children.Add(Fields(Field(L("Từ ngày", "From"), d1), Field(L("Đến ngày", "To"), d2)));
		StackPanel outA = new StackPanel();
		stackPanel.Children.Add(outA);
		d1.SelectedDateChanged += (object? s, SelectionChangedEventArgs e) =>
		{
			ShowA();
		};
		d2.SelectedDateChanged += (object? s, SelectionChangedEventArgs e) =>
		{
			ShowA();
		};
		ShowA();
		StackPanel stackPanel2 = new StackPanel();
		DatePicker d3 = new DatePicker
		{
			SelectedDate = DateTime.Today,
			Width = 170.0
		};
		TextBox n3 = Input(90.0, "100");
		ComboBox dir = Choices(130.0, L("Cộng thêm", "Add"), L("Trừ đi", "Subtract"));
		stackPanel2.Children.Add(Fields(Field(L("Ngày gốc", "Start date"), d3), Field(L("Phép tính", "Operation"), dir), Field(L("Số ngày", "Days"), n3, 90.0)));
		StackPanel outB = new StackPanel();
		stackPanel2.Children.Add(outB);
		d3.SelectedDateChanged += (object? s, SelectionChangedEventArgs e) =>
		{
			ShowB();
		};
		n3.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			ShowB();
		};
		dir.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			ShowB();
		};
		ShowB();
		StackPanel stackPanel3 = new StackPanel();
		stackPanel3.Children.Add(TwoPane(Card(stackPanel, L("Khoảng cách giữa 2 ngày", "Days between two dates")), Card(stackPanel2, L("Cộng / trừ ngày", "Add / subtract days"))));
		return Page(L("Đếm ngày", "Date calculator"), L("Tính số ngày giữa 2 ngày (VD đếm ngày cưới, 100 ngày, ngày dự sinh) hoặc cộng / trừ số ngày.", "Count days between two dates or add / subtract days."), stackPanel3);
		void ShowA()
		{
			outA.Children.Clear();
			DateTime? selectedDate = d1.SelectedDate;
			if (selectedDate.HasValue)
			{
				DateTime valueOrDefault = selectedDate.GetValueOrDefault();
				selectedDate = d2.SelectedDate;
				if (selectedDate.HasValue)
				{
					int days = (selectedDate.GetValueOrDefault().Date - valueOrDefault.Date).Days;
					outA.Children.Add(Tb(L($"{Math.Abs(days)} ngày", $"{Math.Abs(days)} days"), 22.0, bold: true, "AccentBrush", new Thickness(0.0, 4.0, 0.0, 2.0)));
					outA.Children.Add(Tb(L($"= {Math.Abs(days) / 7} tuần {Math.Abs(days) % 7} ngày · khoảng {(double)Math.Abs(days) / 30.44:0.0} tháng", $"= {Math.Abs(days) / 7} weeks {Math.Abs(days) % 7} days · about {(double)Math.Abs(days) / 30.44:0.0} months"), 13.0, bold: false, "TextMutedBrush"));
				}
			}
		}
		void ShowB()
		{
			outB.Children.Clear();
			int? num = IntOf(n3, 0, 100000);
			DateTime? selectedDate = d3.SelectedDate;
			if (selectedDate.HasValue)
			{
				DateTime valueOrDefault = selectedDate.GetValueOrDefault();
				if (num.HasValue)
				{
					DateTime dateTime;
					try
					{
						dateTime = valueOrDefault.AddDays((dir.SelectedIndex == 0) ? num.Value : (-num.Value));
					}
					catch (ArgumentOutOfRangeException)
					{
						return;
					}
					outB.Children.Add(Tb($"{Weekday(dateTime)}, {dateTime:dd/MM/yyyy}", 20.0, bold: true, "AccentBrush", new Thickness(0.0, 4.0, 0.0, 2.0)));
					if (dateTime.Year >= 1800 && dateTime.Year <= 2199)
					{
						outB.Children.Add(Tb(VietLunarCalendar.LongLunar(VietLunarCalendar.ToLunar(dateTime), En), 13.0, bold: false, "TextMutedBrush"));
					}
				}
			}
		}
	}

	private UIElement BuildAge()
	{
		int year = VietLunarCalendar.ToLunar(DateTime.Today).Year;
		DatePicker dob = new DatePicker
		{
			SelectedDate = new DateTime(1990, 5, 15),
			Width = 180.0,
			DisplayDateStart = new DateTime(1900, 1, 31),
			DisplayDateEnd = new DateTime(2199, 12, 31)
		};
		ComboBox sex = Choices(130.0, L("Nam", "Male"), L("Nữ", "Female"));
		TextBox forY = Input(100.0, year.ToString(CultureInfo.InvariantCulture));
		TextBlock lunarNote = Tb("", 12.5, bold: false, "TextMutedBrush", new Thickness(0.0, 2.0, 0.0, 0.0));
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Fields(Field(L("Ngày sinh (dương lịch)", "Date of birth"), dob), Field(L("Giới tính", "Gender"), sex), Field(L("Năm định làm", "Target year"), forY)));
		stackPanel.Children.Add(lunarNote);
		StackPanel result = new StackPanel();
		dob.SelectedDateChanged += (object? s, SelectionChangedEventArgs e) =>
		{
			Show();
		};
		sex.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Show();
		};
		forY.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			Show();
		};
		Show();
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(Card(stackPanel));
		stackPanel2.Children.Add(Card(result, L("Kết quả", "Result")));
		return Page(L("Xem tuổi làm nhà, cưới hỏi", "Age check"), L("Kiểm tra Kim lâu, Hoang ốc, Tam tai theo tuổi mụ, gợi ý tuổi mượn và năm hợp.", "Check Kim Lau, Hoang Oc and Tam Tai by lunar age, with borrow-age and good-year hints."), stackPanel2);
		void Show()
		{
			result.Children.Clear();
			int? num = IntOf(forY, 1900, 2199);
			DateTime? selectedDate = dob.SelectedDate;
			if (selectedDate.HasValue)
			{
				DateTime valueOrDefault = selectedDate.GetValueOrDefault();
				if (valueOrDefault.Year >= 1900 && valueOrDefault.Year <= 2199 && num.HasValue)
				{
					LunarDate l = VietLunarCalendar.ToLunar(valueOrDefault);
					int year2 = l.Year;
					lunarNote.Text = L($"Âm lịch: {VietLunarCalendar.LongLunar(l, en: false)} — tính theo năm âm {year2} (sinh trước Tết đã tự lùi năm).", $"Lunar: {VietLunarCalendar.LongLunar(l, en: true)} — uses lunar year {year2} (births before Tet already count as the previous year).");
					if (num < year2)
					{
						result.Children.Add(Tb(L("Năm cần xem phải từ năm sinh trở đi.", "The year must not be before the birth year."), 13.0, bold: false, "WarnBrush"));
					}
					else
					{
						bool flag = sex.SelectedIndex == 1;
						VietPhongThuy.AgeInfo ageInfo = VietPhongThuy.AgeReport(year2, num.Value, En);
						int age = ageInfo.Age;
						int num2 = age % 9;
						(string, bool) tuple = VietPhongThuy.CuuTrach(age, En);
						string value = num2 switch
						{
							1 => L("hại bản thân gia chủ", "harms the owner"), 
							3 => L("hại vợ / chồng", "harms the spouse"), 
							6 => L("hại con cái", "harms the children"), 
							8 => L("hại vật nuôi, làm ăn", "harms livestock and business"), 
							_ => "", 
						};
						result.Children.Add(Tb(L($"Tuổi {ageInfo.CanChi} ({ageInfo.Animal}) · mệnh {ageInfo.Element}", $"{ageInfo.CanChi} ({ageInfo.Animal}) · element {ageInfo.Element}"), 18.0, bold: true, "HeaderTextBrush"));
						result.Children.Add(Tb(L($"{age} tuổi mụ vào năm {VietLunarCalendar.YearName(num.Value)} ({num})", $"Age {age} (lunar count) in {VietLunarCalendar.YearName(num.Value, en: true)} ({num})"), 13.0, bold: false, "TextMutedBrush", new Thickness(0.0, 2.0, 0.0, 10.0)));
						result.Children.Add(InfoGrid(new (string, string, string)[4]
						{
							(L("Kim lâu", "Kim Lau"), (ageInfo.KimLau == null) ? L($"không phạm ({age} chia 9 dư {num2})", $"clear ({age} mod 9 = {num2})") : L($"phạm {ageInfo.KimLau} — {value} ({age} chia 9 dư {num2})", $"{ageInfo.KimLau} — {value} ({age} mod 9 = {num2})"), (ageInfo.KimLau == null) ? "OkBrush" : "ErrBrush"),
							(L("Hoang ốc", "Hoang Oc"), ageInfo.HoangOcGood ? L(ageInfo.HoangOc + " — tốt", ageInfo.HoangOc + " — good") : L("phạm " + ageInfo.HoangOc + " — xấu", ageInfo.HoangOc + " — bad"), ageInfo.HoangOcGood ? "OkBrush" : "ErrBrush"),
							(L("Tam tai", "Tam Tai"), ageInfo.TamTai ? L("phạm (các năm " + ageInfo.TamTaiYears + ")", "affected (years " + ageInfo.TamTaiYears + ")") : L("không phạm (tam tai rơi vào năm " + ageInfo.TamTaiYears + ")", "clear (tam tai years: " + ageInfo.TamTaiYears + ")"), ageInfo.TamTai ? "ErrBrush" : "OkBrush"),
							(L("Cửu trạch", "Cuu Trach"), tuple.Item2 ? L(tuple.Item1 + " — tốt (tham khảo thêm)", tuple.Item1 + " — good (extra reference)") : L(tuple.Item1 + " — xấu (tham khảo thêm)", tuple.Item1 + " — bad (extra reference)"), tuple.Item2 ? "OkBrush" : "WarnBrush")
						}));
						WrapPanel wrapPanel = new WrapPanel
						{
							Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
						};
						wrapPanel.Children.Add(ageInfo.GoodForBuilding ? Chip(L("✓ Hợp làm nhà", "✓ Good for building"), "OkBrush", "OkBgBrush") : Chip(L("✗ Không nên đứng tên làm nhà", "✗ Avoid building in your name"), "ErrBrush", "ErrBgBrush"));
						if (flag)
						{
							wrapPanel.Children.Add(ageInfo.GoodForWedding ? Chip(L("✓ Hợp cưới hỏi (không phạm Kim lâu)", "✓ Good for marriage (no Kim Lau)"), "OkBrush", "OkBgBrush") : Chip(L("✗ Phạm Kim lâu cưới — nên chọn năm khác", "✗ Kim Lau for marriage — consider another year"), "ErrBrush", "ErrBgBrush"));
						}
						else
						{
							wrapPanel.Children.Add(Chip(L("Cưới hỏi: Kim lâu xét theo tuổi cô dâu", "Marriage: Kim Lau is checked on the bride's age"), "TextMutedBrush", "NaBgBrush"));
						}
						result.Children.Add(wrapPanel);
						if (!ageInfo.GoodForBuilding)
						{
							int[] array = VietPhongThuy.BorrowYears(num.Value, 25, 65);
							result.Children.Add(Tb(L($"Mượn tuổi làm nhà năm {num} — người sinh các năm sau không phạm cả 3 (nên là nam, tuổi 25–65):", $"Borrow an age for {num} — people born in these years are clear of all three (ideally male, age 25–65):"), 13.0, bold: true, "TextBrush", new Thickness(0.0, 12.0, 0.0, 4.0)));
							WrapPanel wrapPanel2 = new WrapPanel();
							int[] array2 = array;
							foreach (int num3 in array2)
							{
								wrapPanel2.Children.Add(Chip($"{num3} · {VietLunarCalendar.YearName(num3, En)}", "OkBrush", "OkBgBrush"));
							}
							result.Children.Add(wrapPanel2);
						}
						WrapPanel wrapPanel3 = new WrapPanel
						{
							Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
						};
						for (int j = num.Value; j < num.Value + 10; j++)
						{
							VietPhongThuy.AgeInfo ageInfo2 = VietPhongThuy.AgeReport(year2, j, En);
							List<string> list = new List<string>();
							if (ageInfo2.KimLau != null)
							{
								list.Add(ageInfo2.KimLau);
							}
							if (!ageInfo2.HoangOcGood)
							{
								list.Add(ageInfo2.HoangOc);
							}
							if (ageInfo2.TamTai)
							{
								list.Add(L("Tam tai", "Tam Tai"));
							}
							Border border = (ageInfo2.GoodForBuilding ? Chip($"{j} ✓", "OkBrush", "OkBgBrush") : Chip($"{j} ✗", "TextMutedBrush", "NaBgBrush"));
							border.ToolTip = L($"{j} — tuổi mụ {ageInfo2.Age}: ", $"{j} — age {ageInfo2.Age}: ") + ((list.Count == 0) ? L("không phạm", "clear") : string.Join(", ", list));
							wrapPanel3.Children.Add(border);
						}
						result.Children.Add(Tb(L("10 năm tới — năm hợp làm nhà (rê chuột xem lý do):", "Next 10 years — good years to build (hover for reasons):"), 13.0, bold: true, "TextBrush", new Thickness(0.0, 12.0, 0.0, 4.0)));
						result.Children.Add(wrapPanel3);
						result.Children.Add(Tb(L("Kim lâu: tuổi mụ chia 9 dư 1, 3, 6, 8. Hoang ốc: đếm tuổi mụ qua 6 cung Nhất cát, Nhì nghi, Tam địa sát, Tứ tấn tài, Ngũ thọ tử, Lục hoang ốc. Tam tai: 3 năm liên tiếp theo nhóm tuổi. Cửu trạch: tuổi mụ chia 9, chỉ tham khảo thêm. Theo quan niệm dân gian, chỉ để tham khảo.", "Kim Lau: lunar age mod 9 is 1, 3, 6 or 8. Hoang Oc: count the lunar age through 6 houses. Tam Tai: 3 straight years by zodiac group. Cuu Trach: lunar age mod 9, extra reference only. Folk beliefs, for reference only."), 12.0, bold: false, "TextMutedBrush", new Thickness(0.0, 10.0, 0.0, 0.0)));
					}
					return;
				}
			}
			lunarNote.Text = "";
			result.Children.Add(Tb(L("Chọn ngày sinh và nhập năm cần xem (1900–2199).", "Pick a date of birth and enter a year (1900–2199)."), 13.0, bold: false, "WarnBrush"));
		}
	}

	private UIElement BuildCouple()
	{
		DatePicker male = new DatePicker
		{
			SelectedDate = new DateTime(1990, 5, 15),
			Width = 180.0,
			DisplayDateStart = new DateTime(1900, 1, 31),
			DisplayDateEnd = new DateTime(2199, 12, 31)
		};
		DatePicker female = new DatePicker
		{
			SelectedDate = new DateTime(1992, 8, 20),
			Width = 180.0,
			DisplayDateStart = new DateTime(1900, 1, 31),
			DisplayDateEnd = new DateTime(2199, 12, 31)
		};
		StackPanel maleInfo = new StackPanel();
		StackPanel femaleInfo = new StackPanel();
		StackPanel result = new StackPanel();
		TextBlock noteText = new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 15.5,
			FontStyle = FontStyles.Italic,
			LineHeight = 24.0
		};
		noteText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		TextBlock noteCloser = Tb("", 13.0, bold: true, "AccentBrush", new Thickness(0.0, 10.0, 0.0, 0.0));
		Border border = new Border
		{
			BorderThickness = new Thickness(4.0, 0.0, 0.0, 0.0),
			Padding = new Thickness(14.0, 2.0, 0.0, 2.0),
			Child = noteText
		};
		border.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
		int noteIdx = new Random().Next(1000);
		int noteScore = 0;
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(border);
		stackPanel.Children.Add(noteCloser);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
		};
		stackPanel2.Children.Add(Btn(L("↻  Câu khác", "↻  Another one"), () =>
		{
			noteIdx++;
			ShowNote();
		}));
		stackPanel.Children.Add(stackPanel2);
		male.SelectedDateChanged += (object? s, SelectionChangedEventArgs e) =>
		{
			Show();
		};
		female.SelectedDateChanged += (object? s, SelectionChangedEventArgs e) =>
		{
			Show();
		};
		StackPanel stackPanel3 = new StackPanel();
		stackPanel3.Children.Add(TwoPane(PersonCard(L("Nam", "Man"), "♂", "AccentBrush", "AccentSoftBrush", male, maleInfo), PersonCard(L("Nữ", "Woman"), "♀", "ErrBrush", "ErrBgBrush", female, femaleInfo)));
		stackPanel3.Children.Add(new Border
		{
			Height = 14.0
		});
		stackPanel3.Children.Add(Card(result, L("Kết quả", "Result")));
		stackPanel3.Children.Add(Card(stackPanel, L("Lời nhắn cho hai bạn", "A note for you both")));
		Show();
		return Page(L("Xem hợp tuổi vợ chồng", "Couple compatibility"), L("Nhập ngày sinh của nam và nữ: tự đổi ra tuổi âm, mệnh, cung mệnh và chấm điểm hợp nhau.", "Enter the man's and woman's dates of birth: lunar year, element and life palace are worked out and scored."), stackPanel3);
		static void FillInfo(StackPanel info, VietPhongThuy.PersonInfo p, DateTime d)
		{
			info.Children.Clear();
			LunarDate lunarDate = VietLunarCalendar.ToLunar(d.Date);
			string value = (VietPhongThuy.CungEast(p.Cung) ? L("Đông tứ mệnh", "East group") : L("Tây tứ mệnh", "West group"));
			info.Children.Add(InfoGrid(new (string, string, string)[4]
			{
				(L("Ngày âm", "Lunar date"), $"{lunarDate.Day:00}/{lunarDate.Month:00}/{lunarDate.Year}" + (lunarDate.Leap ? L(" (nhuận)", " (leap)") : ""), null),
				(L("Tuổi", "Year"), p.YearName, "AccentBrush"),
				(L("Mệnh", "Element"), VietPhongThuy.ElementName(p.Element, En), null),
				(L("Cung mệnh", "Life palace"), $"{VietPhongThuy.CungName(p.Cung, En)} ({VietPhongThuy.ElementName(VietPhongThuy.CungElement(p.Cung), En)}) · {value}", null)
			}));
		}
		FrameworkElement PersonCard(string title, string glyph, string brush, string soft, DatePicker dp, StackPanel info)
		{
			StackPanel stackPanel4 = new StackPanel();
			StackPanel stackPanel5 = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
			};
			Border border2 = new Border
			{
				Width = 36.0,
				Height = 36.0,
				CornerRadius = new CornerRadius(8.0),
				Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
			};
			border2.SetResourceReference(Border.BackgroundProperty, soft);
			TextBlock textBlock = new TextBlock
			{
				Text = glyph,
				FontSize = 18.0,
				FontWeight = FontWeights.Bold,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, brush);
			border2.Child = textBlock;
			stackPanel5.Children.Add(border2);
			TextBlock textBlock2 = Tb(title, 16.0, bold: true);
			textBlock2.VerticalAlignment = VerticalAlignment.Center;
			stackPanel5.Children.Add(textBlock2);
			stackPanel4.Children.Add(stackPanel5);
			stackPanel4.Children.Add(Field(L("Ngày sinh (dương lịch)", "Date of birth"), dp));
			stackPanel4.Children.Add(info);
			return Card(stackPanel4, null, new Thickness(0.0));
		}
		void Show()
		{
			result.Children.Clear();
			if (!male.SelectedDate.HasValue || !female.SelectedDate.HasValue)
			{
				result.Children.Add(Tb(L("Chọn ngày sinh của nam và nữ.", "Pick both dates of birth."), 13.0, bold: false, "WarnBrush"));
			}
			else
			{
				VietPhongThuy.CoupleFull coupleFull = VietPhongThuy.CoupleByBirth(male.SelectedDate.Value, female.SelectedDate.Value, En);
				noteScore = coupleFull.Score;
				ShowNote();
				FillInfo(maleInfo, coupleFull.Male, male.SelectedDate.Value);
				FillInfo(femaleInfo, coupleFull.Female, female.SelectedDate.Value);
				result.Children.Add(Tb(L("Nam " + coupleFull.Male.YearName + "  ✕  Nữ " + coupleFull.Female.YearName, "Man " + coupleFull.Male.YearName + "  ✕  Woman " + coupleFull.Female.YearName), 18.0, bold: true, "HeaderTextBrush"));
				Grid grid = new Grid
				{
					Height = 10.0,
					Margin = new Thickness(0.0, 10.0, 0.0, 4.0),
					HorizontalAlignment = HorizontalAlignment.Left,
					Width = 420.0
				};
				Border border2 = new Border
				{
					CornerRadius = new CornerRadius(5.0)
				};
				border2.SetResourceReference(Border.BackgroundProperty, "TrackBrush");
				Border border3 = new Border
				{
					CornerRadius = new CornerRadius(5.0),
					HorizontalAlignment = HorizontalAlignment.Left,
					Width = 420.0 * (double)coupleFull.Score / 10.0
				};
				string text;
				if (coupleFull.Score >= 6)
				{
					text = "OkBrush";
				}
				else
				{
					text = ((coupleFull.Score >= 4) ? "WarnBrush" : "ErrBrush");
				}
				border3.SetResourceReference(Border.BackgroundProperty, text);
				grid.Children.Add(border2);
				grid.Children.Add(border3);
				result.Children.Add(grid);
				result.Children.Add(Tb(L($"{coupleFull.Score}/10 điểm · {coupleFull.Summary}", $"{coupleFull.Score}/10 · {coupleFull.Summary}"), 16.0, bold: true, text, new Thickness(0.0, 2.0, 0.0, 10.0)));
				result.Children.Add(InfoGrid(coupleFull.Items.Select((VietPhongThuy.CoupleItem i) =>
				{
					string label = i.Label;
					string verdict = i.Verdict;
					string item = ((i.Points >= 3 || (i.Points == 2 && i.Label.Length > 0 && i.Verdict.Contains(En ? "good" : "tốt"))) ? "OkBrush" : ((i.Points == 0) ? "ErrBrush" : null));
					return (Label: label, Verdict: verdict, item);
				})));
				result.Children.Add(Tb(L("Tính trên máy theo cách các trang xem tuổi dùng: mệnh ngũ hành nạp âm, thiên can, địa chi, cung mệnh bát trạch (nam / nữ khác nhau) và thiên mệnh. Theo quan niệm dân gian, chỉ để tham khảo.", "Calculated offline the way Vietnamese fortune sites do: element, stem, branch, Eight Mansions life palace (differs for men and women) and palace element. Folk belief, for reference only."), 12.0, bold: false, "TextMutedBrush", new Thickness(0.0, 10.0, 0.0, 0.0)));
			}
		}
		void ShowNote()
		{
			CoupleQuotes.Quote quote = CoupleQuotes.Pick(noteScore, noteIdx);
			noteText.Text = "“" + (En ? quote.En : quote.Vi) + "”";
			CoupleQuotes.Quote quote2 = CoupleQuotes.Closer(noteIdx);
			noteCloser.Text = (En ? quote2.En : quote2.Vi);
		}
	}

	private UIElement BuildLook()
	{
		WrapPanel cards = new WrapPanel();
		foreach (ThemeManager.ThemeDef theme in ThemeManager.Themes)
		{
			string[] swatch = theme.Swatch;
			Border border = new Border
			{
				Tag = theme.Id,
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(10.0, 8.0, 12.0, 8.0),
				Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
				Cursor = Cursors.Hand,
				ToolTip = theme.DescFor(En),
				MinWidth = 140.0
			};
			border.SetResourceReference(Border.BackgroundProperty, "SectionBgBrush");
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			Border element = new Border
			{
				Width = 26.0,
				Height = 18.0,
				CornerRadius = new CornerRadius(5.0),
				BorderThickness = new Thickness(2.0),
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
				Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(swatch[0])),
				BorderBrush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(swatch[3]))
			};
			stackPanel.Children.Add(element);
			stackPanel.Children.Add(Tb(theme.NameFor(En), 13.5, bold: true));
			border.Child = stackPanel;
			string id = theme.Id;
			border.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				ThemeManager.ApplyTheme(id);
				Sync();
			};
			cards.Children.Add(border);
		}
		Sync();
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(Card(cards, L("Chủ đề màu", "Color theme")));
		stackPanel2.Children.Add(Card(ThemeCustomEditor.Build(), L("Tuỳ chỉnh màu nâng cao", "Advanced colors")));
		stackPanel2.Children.Add(Tb(L("Màu chọn ở đây áp cho cả CA05 (đồng bộ với Cài đặt › Giao diện). Cửa sổ đang mở ở tiến trình khác đổi màu khi mở lại.", "Colors apply to all of CA05 (same as Settings › Appearance). Windows open in another process update when reopened."), 12.0, bold: false, "TextMutedBrush"));
		return Page(L("Giao diện, màu sắc", "Look & colors"), L("Chọn chủ đề có sẵn hoặc tự phối màu nhấn, nền, thẻ, chữ.", "Pick a theme or mix your own accent, background, card and text colors."), stackPanel2);
		void Sync()
		{
			foreach (object child in cards.Children)
			{
				if (child is Border { Tag: string tag } border2)
				{
					bool flag = tag == ThemeManager.CurrentId;
					border2.SetResourceReference(Border.BorderBrushProperty, flag ? "AccentBrush" : "LineBrush");
					border2.BorderThickness = new Thickness((!flag) ? 1 : 2);
				}
			}
		}
	}

	private UIElement BuildGoodDays()
	{
		ComboBox act = new ComboBox
		{
			Width = 190.0
		};
		foreach (VietPhongThuy.GoodDayActivity value in Enum.GetValues(typeof(VietPhongThuy.GoodDayActivity)))
		{
			act.Items.Add(VietPhongThuy.ActivityName(value, En));
		}
		act.SelectedIndex = 0;
		ComboBox month = Numbers(1, 12, DateTime.Today.Month);
		TextBox year = Input(90.0, DateTime.Today.Year.ToString(CultureInfo.InvariantCulture));
		TextBox birth = Input(110.0);
		StackPanel child = Fields(Field(L("Việc cần làm", "Activity"), act), Field(L("Tháng", "Month"), month, 80.0), Field(L("Năm", "Year"), year, 90.0), Field(L("Năm sinh âm (không bắt buộc)", "Lunar birth year (optional)"), birth, 190.0));
		TextBlock count = Tb("", 13.0, bold: true, "TextMutedBrush", new Thickness(0.0, 0.0, 0.0, 8.0));
		StackPanel list = new StackPanel();
		act.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Show();
		};
		month.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Show();
		};
		year.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			Show();
		};
		birth.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			Show();
		};
		Show();
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Card(child));
		stackPanel.Children.Add(count);
		stackPanel.Children.Add(list);
		return Page(L("Tìm ngày tốt", "Find good days"), L("Lọc ngày hoàng đạo có Trực hợp việc hoặc hoàng lịch ghi nên làm, bỏ ngày hoàng lịch ghi kiêng, ngày kỵ (Tam nương, Nguyệt kỵ, Dương công kỵ, Sát chủ, Thụ tử) và ngày xung tuổi.", "Auspicious days with a suitable officer or an almanac recommendation, skipping days the almanac warns against, unlucky days and days clashing with your age."), stackPanel);
		void Show()
		{
			list.Children.Clear();
			int? num = IntOf(year, 1900, 2199);
			if (!num.HasValue)
			{
				count.Text = L("Năm từ 1900 đến 2199.", "Year must be 1900–2199.");
				return;
			}
			int? birthYearLunar = IntOf(birth, 1900, 2199);
			List<VietPhongThuy.GoodDayResult> list2 = VietPhongThuy.FindGoodDays(num.Value, (int)month.SelectedItem, (VietPhongThuy.GoodDayActivity)act.SelectedIndex, birthYearLunar, En);
			count.Text = ((list2.Count == 0) ? L("Tháng này không có ngày đủ tốt cho việc đã chọn. Thử tháng khác.", "No suitable days this month. Try another month.") : L($"{list2.Count} ngày tốt cho {VietPhongThuy.ActivityName((VietPhongThuy.GoodDayActivity)act.SelectedIndex)}", $"{list2.Count} good days for {VietPhongThuy.ActivityName((VietPhongThuy.GoodDayActivity)act.SelectedIndex, en: true).ToLowerInvariant()}"));
			foreach (VietPhongThuy.GoodDayResult item in list2)
			{
				Grid grid = new Grid
				{
					ColumnDefinitions = 
					{
						new ColumnDefinition
						{
							Width = new GridLength(78.0)
						},
						new ColumnDefinition
						{
							Width = new GridLength(1.0, GridUnitType.Star)
						}
					}
				};
				Border border = new Border
				{
					CornerRadius = new CornerRadius(8.0),
					Padding = new Thickness(4.0, 6.0, 4.0, 6.0),
					Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
					VerticalAlignment = VerticalAlignment.Top
				};
				border.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
				StackPanel stackPanel2 = new StackPanel();
				TextBlock textBlock = Tb(item.Date.Day.ToString(), 26.0, bold: true, "AccentBrush");
				textBlock.TextAlignment = TextAlignment.Center;
				TextBlock textBlock2 = Tb(Weekday(item.Date), 11.5, bold: true, "AccentBrush");
				textBlock2.TextAlignment = TextAlignment.Center;
				TextBlock textBlock3 = Tb(item.Date.ToString("MM/yyyy"), 11.0, bold: false, "TextMutedBrush");
				textBlock3.TextAlignment = TextAlignment.Center;
				stackPanel2.Children.Add(textBlock);
				stackPanel2.Children.Add(textBlock2);
				stackPanel2.Children.Add(textBlock3);
				border.Child = stackPanel2;
				grid.Children.Add(border);
				StackPanel stackPanel3 = new StackPanel
				{
					Children = { (UIElement)Tb(item.Lunar, 14.0, bold: true) }
				};
				WrapPanel wrapPanel = new WrapPanel
				{
					Margin = new Thickness(0.0, 4.0, 0.0, 2.0)
				};
				wrapPanel.Children.Add(Chip(L("Trực " + item.Truc, item.Truc), "OkBrush", "OkBgBrush"));
				wrapPanel.Children.Add(item.StarGood ? Chip(L("Sao " + item.Star + " (tốt)", "Star " + item.Star + " (good)"), "OkBrush", "OkBgBrush") : Chip(L("Sao " + item.Star, "Star " + item.Star), "TextMutedBrush", "NaBgBrush"));
				wrapPanel.Children.Add(Chip(L("Hoàng đạo", "Auspicious"), "OkBrush", "OkBgBrush"));
				if (item.Score >= 2)
				{
					wrapPanel.Children.Add(Chip(L("✓ Hoàng lịch ghi nên làm", "✓ Almanac recommends"), "OkBrush", "OkBgBrush"));
				}
				stackPanel3.Children.Add(wrapPanel);
				stackPanel3.Children.Add(Tb(L("Giờ hoàng đạo: " + item.GoodHours, "Good hours: " + item.GoodHours), 12.5, bold: false, "TextMutedBrush"));
				Grid.SetColumn(stackPanel3, 1);
				grid.Children.Add(stackPanel3);
				list.Children.Add(Card(grid, null, new Thickness(0.0, 0.0, 0.0, 8.0)));
			}
		}
	}

	private UIElement BuildUnits()
	{
		bool en = En;
		ComboBox group = Choices(200.0, LunarFolk.Groups.Select((LunarFolk.UnitGroup g) => (!en) ? g.Vi : g.En).ToArray());
		ComboBox from = new ComboBox
		{
			Width = 230.0
		};
		ComboBox to = new ComboBox
		{
			Width = 230.0
		};
		TextBox val = Input(160.0, "1");
		Button element = Btn(L("⇄ Đảo chiều", "⇄ Swap"), () =>
		{
			int selectedIndex = from.SelectedIndex;
			from.SelectedIndex = to.SelectedIndex;
			to.SelectedIndex = selectedIndex;
		});
		TextBlock outBig = Tb("", 22.0, bold: true, "AccentBrush", new Thickness(0.0, 6.0, 0.0, 2.0));
		StackPanel table = new StackPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		bool filling = false;
		group.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Fill();
		};
		from.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Show();
		};
		to.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Show();
		};
		val.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			Show();
		};
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Fields(Field(L("Loại", "Type"), group), Field(L("Giá trị", "Value"), val, 160.0), Field(L("Từ", "From"), from), Field(L("Sang", "To"), to)));
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(156.0, 0.0, 0.0, 6.0)
		};
		stackPanel2.Children.Add(element);
		stackPanel.Children.Add(stackPanel2);
		stackPanel.Children.Add(outBig);
		Fill();
		StackPanel stackPanel3 = new StackPanel();
		stackPanel3.Children.Add(TwoPane(Card(stackPanel, L("Đổi đơn vị", "Convert units")), Card(table, L("Ra tất cả đơn vị cùng loại", "In every unit of this type"))));
		return Page(L("Đổi đơn vị", "Unit converter"), L("Độ dài, khối lượng (cả lạng, yến, tạ, chỉ / cây vàng), diện tích (sào, mẫu, công theo từng miền), thể tích, tốc độ, nhiệt độ.", "Length, weight (incl. Vietnamese lang, yen, ta, gold chi / tael), area (Vietnamese sao, mau, cong by region), volume, speed, temperature."), stackPanel3);
		void Fill()
		{
			filling = true;
			LunarFolk.UnitGroup unitGroup = LunarFolk.Groups[Math.Max(0, group.SelectedIndex)];
			from.Items.Clear();
			to.Items.Clear();
			LunarFolk.Unit[] units = unitGroup.Units;
			foreach (LunarFolk.Unit unit in units)
			{
				from.Items.Add(en ? unit.En : unit.Vi);
				to.Items.Add(en ? unit.En : unit.Vi);
			}
			int num = Math.Max(0, Array.FindIndex(unitGroup.Units, (LunarFolk.Unit u) => u.Factor == 1.0));
			from.SelectedIndex = num;
			to.SelectedIndex = ((num + 1 < unitGroup.Units.Length) ? (num + 1) : Math.Max(0, num - 1));
			filling = false;
			Show();
		}
		void Show()
		{
			if (!filling)
			{
				table.Children.Clear();
				LunarFolk.UnitGroup unitGroup = LunarFolk.Groups[Math.Max(0, group.SelectedIndex)];
				if (from.SelectedIndex >= 0 && to.SelectedIndex >= 0)
				{
					if (!LunarFolk.TryParse(val.Text, out var v))
					{
						outBig.Text = L("Nhập một số, VD 1,5", "Enter a number, e.g. 1.5");
					}
					else
					{
						double v2 = LunarFolk.Convert(unitGroup, from.SelectedIndex, to.SelectedIndex, v);
						LunarFolk.Unit unit = unitGroup.Units[from.SelectedIndex];
						LunarFolk.Unit unit2 = unitGroup.Units[to.SelectedIndex];
						outBig.Text = $"{LunarFolk.Format(v, en)} {(en ? unit.En : unit.Vi)} = {LunarFolk.Format(v2, en)} {(en ? unit2.En : unit2.Vi)}";
						List<(string, string, string)> list = new List<(string, string, string)>();
						for (int i = 0; i < unitGroup.Units.Length; i++)
						{
							if (i != from.SelectedIndex)
							{
								list.Add((en ? unitGroup.Units[i].En : unitGroup.Units[i].Vi, LunarFolk.Format(LunarFolk.Convert(unitGroup, from.SelectedIndex, i, v), en), (i == to.SelectedIndex) ? "AccentBrush" : null));
							}
						}
						table.Children.Add(InfoGrid(list));
					}
				}
			}
		}
	}

	private UIElement BuildNumerology()
	{
		bool en = En;
		DatePicker birth = new DatePicker
		{
			SelectedDate = new DateTime(1990, 1, 1),
			Width = 170.0
		};
		StackPanel outA = new StackPanel();
		birth.SelectedDateChanged += (object? s, SelectionChangedEventArgs e) =>
		{
			Show();
		};
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Fields(Field(L("Ngày sinh (dương lịch)", "Date of birth"), birth)));
		stackPanel.Children.Add(outA);
		Show();
		TextBlock child = Tb(L("Cách tính (Pythagoras): rút gọn ngày, tháng, năm sinh thành 1 chữ số (giữ 11, 22, 33), cộng lại rồi rút gọn lần nữa. VD 15/08/1990 → 6 + 8 + 1 = 15 → 6.\nNăm cá nhân = ngày sinh + tháng sinh + năm đang xét, rút gọn còn 1–9.\nNội dung chỉ để tham khảo, giải trí.", "Method (Pythagorean): reduce day, month and year of birth to one digit (keeping 11, 22, 33), add, then reduce again. E.g. 15/08/1990 → 6 + 8 + 1 = 15 → 6.\nPersonal year = birth day + birth month + the year in question, reduced to 1–9.\nFor reference and fun only."), 13.0, bold: false, "TextMutedBrush");
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(TwoPane(Card(stackPanel, L("Xem số của bạn", "Your numbers")), Card(child, L("Cách tính", "How it works")), 3.0, 2.0));
		return Page(L("Thần số học", "Numerology"), L("Số chủ đạo theo ngày sinh và năm cá nhân 3 năm tới.", "Life path number from your birthday and your personal year for the next 3 years."), stackPanel2);
		void Show()
		{
			outA.Children.Clear();
			DateTime? selectedDate = birth.SelectedDate;
			if (selectedDate.HasValue)
			{
				DateTime valueOrDefault = selectedDate.GetValueOrDefault();
				int num = LunarFolk.LifePath(valueOrDefault);
				var (s, s2) = LunarFolk.LifePathText(num, en);
				outA.Children.Add(Tb(L($"Số chủ đạo: {num}", $"Life path number: {num}"), 24.0, bold: true, "AccentBrush", new Thickness(0.0, 6.0, 0.0, 0.0)));
				outA.Children.Add(Tb(s, 15.0, bold: true, "TextBrush", new Thickness(0.0, 2.0, 0.0, 4.0)));
				outA.Children.Add(Tb(s2, 13.5, bold: false, "TextBrush", new Thickness(0.0, 0.0, 0.0, 12.0)));
				int year = DateTime.Today.Year;
				List<(string, string, string)> list = new List<(string, string, string)>();
				for (int i = 0; i < 3; i++)
				{
					int num2 = LunarFolk.PersonalYear(valueOrDefault, year + i);
					list.Add((L($"Năm {year + i}: số {num2}", $"{year + i}: number {num2}"), LunarFolk.PersonalYearText(num2, en), (i == 0) ? "AccentBrush" : null));
				}
				outA.Children.Add(Tb(L("Năm cá nhân", "Personal year"), 15.0, bold: true, "TextBrush", new Thickness(0.0, 0.0, 0.0, 4.0)));
				outA.Children.Add(InfoGrid(list));
			}
		}
	}

	private UIElement BuildCast()
	{
		bool en = En;
		ComboBox topic = Choices(200.0, LunarFolk.Topics.Select(((string Vi, string En) t) => (!en) ? t.Vi : t.En).ToArray());
		StackPanel outA = new StackPanel();
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Fields(Field(L("Bạn muốn hỏi về", "Ask about"), topic)));
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(156.0, 0.0, 0.0, 4.0)
		};
		stackPanel2.Children.Add(Btn(L("Gieo quẻ", "Cast"), Cast, primary: true));
		stackPanel.Children.Add(stackPanel2);
		stackPanel.Children.Add(outA);
		TextBlock child = Tb(L("Tĩnh tâm, nghĩ rõ việc muốn hỏi rồi bấm Gieo quẻ. Quẻ theo phép Tiểu Lục Nhâm (Khổng Minh): tháng + ngày âm + giờ hiện tại và một lần gieo ngẫu nhiên → 1 trong 6 quẻ: Đại An, Lưu Niên, Tốc Hỷ, Xích Khẩu, Tiểu Cát, Không Vong.\nMỗi việc chỉ nên hỏi 1 lần. Chỉ để tham khảo, giải trí.", "Calm your mind, think of your question, then press Cast. Based on Tieu Luc Nham (Khong Minh): lunar month + day + current hour and one random throw → one of 6 signs.\nAsk each question only once. For fun only."), 13.0, bold: false, "TextMutedBrush");
		StackPanel stackPanel3 = new StackPanel();
		stackPanel3.Children.Add(TwoPane(Card(stackPanel, L("Gieo một quẻ", "Cast a sign")), Card(child, L("Cách gieo", "How it works")), 3.0, 2.0));
		return Page(L("Gieo quẻ", "Fortune casting"), L("Hỏi nhanh công việc, tài lộc, tình cảm, sức khỏe, đi xa.", "A quick sign for work, money, love, health or travel."), stackPanel3);
		void Cast()
		{
			outA.Children.Clear();
			DateTime now = DateTime.Now;
			LunarDate l = VietLunarCalendar.ToLunar(now.Date);
			int num = (now.Hour + 1) / 2 % 12;
			int extra = Random.Shared.Next(1, 7);
			LunarFolk.Que que = LunarFolk.Cast(l, num, extra);
			outA.Children.Add(Tb(en ? que.En : que.Vi, 26.0, bold: true, que.Good ? "OkBrush" : "WarnBrush", new Thickness(0.0, 8.0, 0.0, 2.0)));
			outA.Children.Add(Tb(que.Good ? L("Quẻ tốt", "Good omen") : L("Quẻ xấu — nên thận trọng", "Bad omen — be careful"), 13.0, bold: true, que.Good ? "OkBrush" : "WarnBrush", new Thickness(0.0, 0.0, 0.0, 6.0)));
			outA.Children.Add(Tb(en ? que.SumEn : que.SumVi, 14.0, bold: false, "TextBrush", new Thickness(0.0, 0.0, 0.0, 8.0)));
			int num2 = Math.Max(0, topic.SelectedIndex);
			List<(string, string, string)> list = new List<(string, string, string)>();
			for (int i = 0; i < LunarFolk.Topics.Length; i++)
			{
				list.Add((en ? LunarFolk.Topics[i].En : LunarFolk.Topics[i].Vi, en ? que.TopicEn[i] : que.TopicVi[i], (i == num2) ? "AccentBrush" : null));
			}
			outA.Children.Add(InfoGrid(list));
			outA.Children.Add(Tb(L($"Gieo lúc {now:HH:mm} · giờ {VietLunarCalendar.ChiName(num)} · ngày {l.Day}/{l.Month} âm lịch", $"Cast at {now:HH:mm} · {VietLunarCalendar.ChiName(num, en: true)} hour · lunar {l.Day}/{l.Month}"), 12.0, bold: false, "TextMutedBrush", new Thickness(0.0, 8.0, 0.0, 0.0)));
		}
	}

	private UIElement BuildDreams()
	{
		bool en = En;
		TextBox box = new TextBox
		{
			MaxWidth = 460.0,
			HorizontalAlignment = HorizontalAlignment.Stretch,
			ToolTip = L("Gõ có dấu hoặc không dấu, VD: ran, ca, tien", "Type a keyword, e.g. snake, fish, money")
		};
		_dreamBox = box;
		StackPanel list = new StackPanel();
		box.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			Show();
		};
		Show();
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Fields(Field(L("Bạn mơ thấy", "You dreamt of"), box)));
		stackPanel.Children.Add(list);
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(Card(stackPanel, L("Giải mộng theo dân gian", "Folk dream meanings")));
		return Page(L("Sổ mơ", "Dream book"), L("Ý nghĩa giấc mơ theo quan niệm dân gian (chữ xanh: điềm tốt, chữ cam: nên cẩn thận). Chỉ để tham khảo, giải trí.", "Folk meanings of dreams (green: good sign, orange: be careful). For fun only."), stackPanel2);
		void Show()
		{
			list.Children.Clear();
			List<LunarFolk.Dream> list2 = LunarFolk.FindDreams(box.Text);
			if (list2.Count == 0)
			{
				list.Children.Add(Tb(L("Chưa có giấc mơ này trong sổ.", "Not in the dream book yet."), 13.5, bold: false, "TextMutedBrush"));
			}
			else
			{
				IEnumerable<(string, string, string)> rows = list2.Select((LunarFolk.Dream d) =>
				{
					string item = (en ? d.En : d.Vi);
					string item2 = (en ? d.MeanEn : d.MeanVi);
					string item3 = ((d.Good == true) ? "OkBrush" : ((d.Good == false) ? "WarnBrush" : null));
					return (item, item2, item3);
				});
				list.Children.Add(InfoGrid(rows));
				list.Children.Add(Tb(L($"{list2.Count} giấc mơ", $"{list2.Count} dreams"), 12.0, bold: false, "TextMutedBrush", new Thickness(0.0, 8.0, 0.0, 0.0)));
			}
		}
	}

	private UIElement BuildPrayers()
	{
		bool en = En;
		ComboBox pick = Choices(250.0, LunarFolk.Prayers.Select((LunarFolk.Prayer p) => (!en) ? p.Vi : p.En).ToArray());
		pick.ToolTip = L("Chọn bài văn khấn", "Choose a prayer");
		pick.SelectedIndex = Math.Min(_prayerPick, LunarFolk.Prayers.Length - 1);
		TextBox name = new TextBox();
		TextBox addr = new TextBox();
		TextBox fam = new TextBox();
		TextBox text = new TextBox
		{
			IsReadOnly = true,
			TextWrapping = TextWrapping.Wrap,
			AcceptsReturn = true,
			FontSize = 15.0,
			MinHeight = 260.0,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			BorderThickness = new Thickness(0.0),
			Background = System.Windows.Media.Brushes.Transparent
		};
		text.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		StackPanel info = new StackPanel();
		pick.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Show();
		};
		name.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			Show();
		};
		addr.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			Show();
		};
		fam.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			Show();
		};
		Show();
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Fields(Field(L("Bài khấn", "Prayer"), pick), Field(L("Tên người khấn", "Your name"), name), Field(L("Địa chỉ", "Address"), addr), Field(L("Họ (tổ tiên)", "Family name"), fam)));
		stackPanel.Children.Add(info);
		stackPanel.Children.Add(Tb(L("Ô nào bỏ trống thì giữ chỗ {…} để bạn tự đọc khi khấn. Ngày âm lịch điền sẵn theo hôm nay.", "Blank fields stay as {…} for you to say aloud. Today's lunar date is filled in."), 12.0, bold: false, "TextMutedBrush", new Thickness(0.0, 8.0, 0.0, 0.0)));
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(TwoPane(Card(stackPanel, L("Chọn bài và điền thông tin", "Pick a prayer and fill in")), Card(text, L("Bài văn khấn", "Prayer text")), 2.0, 3.0));
		return Page(L("Văn khấn", "Prayers"), L("Văn khấn cổ truyền rút gọn: mùng 1 – Rằm, Thần Tài, ông Công ông Táo, Giao thừa, ngày giỗ, nhập trạch.", "Short traditional Vietnamese prayers: 1st & 15th, God of Wealth, Kitchen Gods, New Year's Eve, death anniversary, moving house."), stackPanel2);
		void Show()
		{
			_prayerPick = Math.Max(0, pick.SelectedIndex);
			LunarFolk.Prayer prayer = LunarFolk.Prayers[_prayerPick];
			LunarDate lunarDate = VietLunarCalendar.ToLunar(DateTime.Today);
			string lunarDate2 = (en ? $"day {lunarDate.Day} of lunar month {lunarDate.Month}, year {VietLunarCalendar.YearName(lunarDate.Year, en: true)}" : $"{lunarDate.Day} tháng {lunarDate.Month} năm {VietLunarCalendar.YearName(lunarDate.Year)}");
			int lunarYear = ((lunarDate.Month >= 11) ? (lunarDate.Year + 1) : lunarDate.Year);
			text.Text = LunarFolk.FillPrayer(en ? prayer.TextEn : prayer.TextVi, name.Text, addr.Text, fam.Text, lunarDate2, VietLunarCalendar.YearName(lunarYear, en), en);
			info.Children.Clear();
			info.Children.Add(InfoGrid(new (string, string, string)[2]
			{
				(L("Khi nào", "When"), en ? prayer.WhenEn : prayer.WhenVi, null),
				(L("Lễ vật", "Offerings"), en ? prayer.OfferEn : prayer.Offer, null)
			}));
		}
	}

	public static void OpenSearch()
	{
		Open(_inst?._current ?? Tab.Day);
		_inst?.Dispatcher.BeginInvoke((Action)(() =>
		{
			_inst?.ShowSearch();
		}), DispatcherPriority.Input);
	}

	private List<SearchHit> SearchItems(string q)
	{
		bool en = En;
		List<SearchHit> list = new List<SearchHit>();
		foreach (KeyValuePair<Tab, RadioButton> navItem in _navItems)
		{
			var (tab2, radioButton2) = navItem;
			string text = (radioButton2.ToolTip as string) ?? tab2.ToString();
			list.Add(new SearchHit(text, L("Trang", "Page"), () =>
			{
				Select(tab2);
			}));
		}
		for (int num = 0; num < LunarFolk.Prayers.Length; num++)
		{
			int k = num;
			LunarFolk.Prayer prayer = LunarFolk.Prayers[num];
			list.Add(new SearchHit(L("Văn khấn: ", "Prayer: ") + (en ? prayer.En : prayer.Vi), L("Văn khấn", "Prayers"), () =>
			{
				_prayerPick = k;
				_built.Remove(Tab.Prayers);
				Select(Tab.Prayers);
			}));
		}
		LunarFolk.Dream[] dreams = LunarFolk.Dreams;
		foreach (LunarFolk.Dream dream in dreams)
		{
			string key = (en ? dream.En : dream.Vi);
			list.Add(new SearchHit(L("Mơ thấy: ", "Dream: ") + key, L("Sổ mơ", "Dream book"), () =>
			{
				Select(Tab.Dreams);
				if (_dreamBox != null)
				{
					_dreamBox.Text = key;
				}
			}));
		}
		LunarFolk.UnitGroup[] groups = LunarFolk.Groups;
		foreach (LunarFolk.UnitGroup unitGroup in groups)
		{
			list.Add(new SearchHit(L("Đổi đơn vị: ", "Convert: ") + (en ? unitGroup.En : unitGroup.Vi), L("Đổi đơn vị", "Unit converter"), () =>
			{
				Select(Tab.Units);
			}));
		}
		DateTime today = DateTime.Today;
		DateTime dateTime = today;
		while (dateTime < today.AddDays(366.0))
		{
			foreach (VietHoliday item in VietLunarCalendar.Holidays(dateTime))
			{
				DateTime day = dateTime;
				list.Add(new SearchHit(item.Label(en), L($"{dateTime:dd/MM/yyyy} · còn {(dateTime - today).Days} ngày", $"{dateTime:MMM d, yyyy} · in {(dateTime - today).Days} days"), () =>
				{
					OpenDay(day);
				}));
			}
			dateTime = dateTime.AddDays(1.0);
		}
		string[] words = LunarFolk.Fold(q).Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (words.Length == 0)
		{
			return list.Take(12).ToList();
		}
		return list.Where((SearchHit h) =>
		{
			string text2 = LunarFolk.Fold(h.Text + " " + h.Sub);
			return words.All(text2.Contains);
		}).Take(30).ToList();
	}

	private void ShowSearch()
	{
		TextBox box;
		ListBox list;
		try
		{
			if (_search == null)
			{
				box = new TextBox
				{
					FontSize = 15.0,
					Padding = new Thickness(8.0, 6.0, 8.0, 6.0),
					Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
				};
				list = new ListBox
				{
					MaxHeight = 380.0,
					BorderThickness = new Thickness(0.0),
					Background = System.Windows.Media.Brushes.Transparent
				};
				ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
				box.TextChanged += (object s, TextChangedEventArgs e) =>
				{
					Fill();
				};
				box.PreviewKeyDown += (object s, KeyEventArgs e) =>
				{
					if (e.Key == Key.Down && list.Items.Count > 0)
					{
						list.SelectedIndex = Math.Min(list.Items.Count - 1, list.SelectedIndex + 1);
						list.ScrollIntoView(list.SelectedItem);
						e.Handled = true;
					}
					else if (e.Key == Key.Up && list.Items.Count > 0)
					{
						list.SelectedIndex = Math.Max(0, list.SelectedIndex - 1);
						list.ScrollIntoView(list.SelectedItem);
						e.Handled = true;
					}
					else if (e.Key == Key.Return)
					{
						Go();
						e.Handled = true;
					}
					else if (e.Key == Key.Escape)
					{
						_search.IsOpen = false;
						e.Handled = true;
					}
				};
				list.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
				{
					Go();
				};
				StackPanel stackPanel = new StackPanel();
				stackPanel.Children.Add(Tb(L("Tìm nhanh — trang, văn khấn, sổ mơ, ngày lễ, đổi đơn vị", "Quick search — pages, prayers, dreams, holidays, units"), 12.0, bold: false, "TextMutedBrush", new Thickness(2.0, 0.0, 0.0, 6.0)));
				stackPanel.Children.Add(box);
				stackPanel.Children.Add(list);
				Border border = new Border
				{
					Width = 520.0,
					Padding = new Thickness(14.0),
					CornerRadius = new CornerRadius(10.0),
					BorderThickness = new Thickness(1.0),
					Child = stackPanel
				};
				border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
				border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
				border.Effect = new DropShadowEffect
				{
					BlurRadius = 24.0,
					ShadowDepth = 4.0,
					Opacity = 0.25
				};
				_search = new Popup
				{
					Child = border,
					StaysOpen = false,
					AllowsTransparency = true,
					Placement = PlacementMode.Center,
					PlacementTarget = _host,
					VerticalOffset = -120.0
				};
				_search.Opened += (object? s, EventArgs e) =>
				{
					box.Text = "";
					Fill();
					box.Focus();
					Keyboard.Focus(box);
				};
			}
			_search.IsOpen = true;
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarTools.Search", ex);
		}
		void Fill()
		{
			list.Items.Clear();
			foreach (SearchHit item in SearchItems(box.Text))
			{
				StackPanel stackPanel2 = new StackPanel
				{
					Margin = new Thickness(2.0, 3.0, 2.0, 3.0)
				};
				stackPanel2.Children.Add(Tb(item.Text, 14.0, bold: true));
				stackPanel2.Children.Add(Tb(item.Sub, 12.0, bold: false, "TextMutedBrush"));
				list.Items.Add(new ListBoxItem
				{
					Content = stackPanel2,
					Tag = item
				});
			}
			if (list.Items.Count > 0)
			{
				list.SelectedIndex = 0;
			}
		}
		void Go()
		{
			if ((list.SelectedItem as ListBoxItem)?.Tag is SearchHit searchHit)
			{
				_search.IsOpen = false;
				searchHit.Go();
			}
		}
	}

	private UIElement BuildHealth()
	{
		EnsureData();
		_soundRefresh.Clear();
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(BuildUpcoming());
		stackPanel.Children.Add(BuildQuickAdd());
		stackPanel.Children.Add(BuildCustom());
		stackPanel.Children.Add(BuildWater());
		HealthKind[] array = new HealthKind[5]
		{
			HealthKind.Stretch,
			HealthKind.Eyes,
			HealthKind.Posture,
			HealthKind.Breathe,
			HealthKind.Bedtime
		};
		foreach (HealthKind k in array)
		{
			stackPanel.Children.Add(BuildHealthItem(k));
		}
		stackPanel.Children.Add(TwoPane(BuildHealthGeneral(), BuildStartup()));
		stackPanel.Children.Add(BuildSounds());
		return Page(L("Nhắc nhở & sức khỏe", "Reminders & health"), L("Nói hoặc gõ việc cần nhắc, nhắc uống nước, vận động, nghỉ mắt… Bấm ✕ đóng cửa sổ thì nhắc nhở vẫn chạy ngầm, tắt CA05 vẫn nhắc.", "Say or type what to remember, plus water, movement and eye-break reminders. Closing this window keeps reminders running in the background, even with CA05 closed."), stackPanel);
	}

	private void PersistHealth()
	{
		Persist();
		_upcomingRefresh?.Invoke();
		if (H.AnyEnabled)
		{
			LunarClockHost.EnsureForReminders();
		}
	}

	private UIElement BuildUpcoming()
	{
		StackPanel list = new StackPanel();
		_upcomingRefresh = Fill;
		_upcomingTimer?.Stop();
		_upcomingTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(30L)
		};
		_upcomingTimer.Tick += (object? s, EventArgs e) =>
		{
			if (IsVisible)
			{
				Fill();
			}
		};
		_upcomingTimer.Start();
		Closed += (object? s, EventArgs e) =>
		{
			_upcomingTimer?.Stop();
		};
		Fill();
		return Card(list, L("Sắp nhắc", "Coming up"));
		void Fill()
		{
			list.Children.Clear();
			DateTime now = DateTime.Now;
			List<HealthLogic.UpcomingItem> list2 = HealthLogic.Upcoming(H, now, En);
			if (list2.Count == 0)
			{
				list.Children.Add(Tb(L("Chưa bật nhắc nào. Bật uống nước, vận động… ở dưới hoặc gõ một việc cần nhắc.", "No reminders on. Turn on water, movement… below or type something to remember."), 13.0, bold: false, "TextMutedBrush"));
				return;
			}
			foreach (HealthLogic.UpcomingItem item in list2)
			{
				Grid grid = new Grid
				{
					Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
				};
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = GridLength.Auto
				});
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				});
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = GridLength.Auto
				});
				bool flag = item.At.HasValue && (item.At.Value - now).TotalMinutes <= 15.0;
				grid.Children.Add(IconBadge(item.Icon, flag ? "WarnBrush" : "AccentBrush", flag ? "WarnBgBrush" : "AccentSoftBrush", 34.0));
				StackPanel stackPanel = new StackPanel
				{
					Margin = new Thickness(12.0, 0.0, 8.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center
				};
				TextBlock textBlock = Tb(item.Title, 14.0, bold: true);
				textBlock.TextTrimming = TextTrimming.CharacterEllipsis;
				stackPanel.Children.Add(textBlock);
				stackPanel.Children.Add(Tb(item.At.HasValue ? L($"lúc {item.At.Value:HH:mm}", $"at {item.At.Value:HH:mm}") : L($"mỗi {item.EveryMinutes} phút trong giờ làm việc", $"every {item.EveryMinutes} min during active hours"), 12.0, bold: false, "TextMutedBrush"));
				Grid.SetColumn(stackPanel, 1);
				grid.Children.Add(stackPanel);
				Border border = (item.At.HasValue ? Chip(HealthLogic.Until(item.At.Value, now, En), flag ? "WarnBrush" : ((item.At.Value.Date == now.Date) ? "OkBrush" : "TextMutedBrush"), flag ? "WarnBgBrush" : ((item.At.Value.Date == now.Date) ? "OkBgBrush" : "NaBgBrush")) : Chip(L("định kỳ", "repeating"), "TextMutedBrush", "NaBgBrush"));
				border.VerticalAlignment = VerticalAlignment.Center;
				Grid.SetColumn(border, 2);
				grid.Children.Add(border);
				list.Children.Add(grid);
			}
		}
	}

	private UIElement BuildQuickAdd()
	{
		StackPanel stackPanel = new StackPanel();
		TextBox box = new TextBox
		{
			FontSize = 15.0,
			Padding = new Thickness(10.0, 7.0, 10.0, 7.0),
			MinWidth = 200.0
		};
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(box);
		if (!En)
		{
			CultureInfo cultureInfo = ViInputLanguage();
			if (cultureInfo != null)
			{
				InputLanguageManager.SetInputLanguage(box, cultureInfo);
				InputLanguageManager.SetRestoreInputLanguage(box, restore: true);
			}
		}
		Button button = Btn("\ud83c\udfa4 " + L("Nói", "Speak"), async () =>
		{
			try
			{
				bool flag = !En && ViInputLanguage() == null;
				CultureInfo cultureInfo2 = default;
				if (flag)
				{
					cultureInfo2 = await AddVietnameseKeyboardAsync();
					flag = cultureInfo2 != null;
				}
				if (flag)
				{
					InputLanguageManager.SetInputLanguage(box, cultureInfo2);
					InputLanguageManager.SetRestoreInputLanguage(box, restore: true);
				}
				box.Focus();
				if (!En)
				{
					CultureInfo cultureInfo3 = ViInputLanguage();
					if (cultureInfo3 != null)
					{
						InputLanguageManager.Current.CurrentInputLanguage = cultureInfo3;
					}
				}
				VoiceTyping();
			}
			catch (Exception ex)
			{
				Diag.Silent("LunarTools.Mic", ex);
			}
		});
		button.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		button.ToolTip = L("Bật gõ bằng giọng nói của Windows (Win + H) rồi nói, VD \"nhắc 8 giờ tối uống thuốc\"", "Starts Windows voice typing (Win + H); then say e.g. \"remind me at 8pm to take my medicine\"");
		Grid.SetColumn(button, 1);
		grid.Children.Add(button);
		TextBlock preview = Tb("", 13.5, bold: true, "AccentBrush", new Thickness(0.0, 8.0, 0.0, 0.0));
		QuickReminderResult parsed = null;
		Button button2 = Btn(L("Thêm", "Add"), Add, primary: true);
		button2.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		Grid.SetColumn(button2, 2);
		grid.Children.Add(button2);
		box.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			Update();
		};
		box.KeyDown += (object s, KeyEventArgs e) =>
		{
			if (e.Key == Key.Return)
			{
				e.Handled = true;
				Add();
			}
		};
		stackPanel.Children.Add(grid);
		stackPanel.Children.Add(preview);
		stackPanel.Children.Add(Tb(L("VD: \"nhắc 8h tối uống thuốc\" · \"mai 9h đi khám răng\" · \"30 phút nữa gọi lại cho khách\" · \"thứ 6 3 giờ chiều họp\" · \"mỗi ngày 7h sáng uống thuốc huyết áp\" · \"cứ 45 phút đứng dậy\" · \"25/12 mua quà\"", "E.g. \"8pm take medicine\" · \"tomorrow 9am dentist\" · \"in 30 minutes call the customer back\" · \"every day 9am take medicine\" · \"every 45 minutes stand up\""), 12.5, bold: false, "TextMutedBrush", new Thickness(0.0, 6.0, 0.0, 0.0)));
		stackPanel.Children.Add(Tb(L("Bấm \ud83c\udfa4 (hoặc Win + H) rồi nói, Windows tự gõ thành chữ — miễn phí, chạy ngay trên máy. Lần đầu Windows có thể hỏi bật nhận dạng giọng nói.", "Click \ud83c\udfa4 (or press Win + H) and speak; Windows types it for you — free and built in. Windows may ask to turn on speech recognition the first time."), 12.0, bold: false, "TextMutedBrush", new Thickness(0.0, 2.0, 0.0, 0.0)));
		return Card(stackPanel, L("Nhắc nhanh — gõ hoặc nói", "Quick reminder — type or speak"));
		void Add()
		{
			Update();
			if (parsed == null || (!parsed.Repeating && !parsed.At.HasValue))
			{
				box.Focus();
			}
			else
			{
				CustomReminder customReminder = parsed.ToReminder();
				if (string.IsNullOrEmpty(customReminder.Title))
				{
					customReminder.Title = L("Nhắc nhở", "Reminder");
				}
				H.Custom.Add(customReminder);
				PersistHealth();
				RefreshCustom();
				box.Text = "";
				preview.SetResourceReference(TextBlock.ForegroundProperty, "OkBrush");
				preview.Text = L("✓ Đã thêm: " + customReminder.Title + " · " + Schedule(customReminder), "✓ Added: " + customReminder.Title + " · " + Schedule(customReminder));
			}
		}
		void Update()
		{
			parsed = QuickReminderParser.Parse(box.Text, DateTime.Now);
			if (parsed == null)
			{
				preview.Text = "";
			}
			else if (!parsed.Repeating && !parsed.At.HasValue)
			{
				preview.SetResourceReference(TextBlock.ForegroundProperty, "WarnBrush");
				preview.Text = L("Chưa hiểu thời gian — thêm VD \"mai 8h\", \"30 phút nữa\", \"thứ 6\", \"mỗi ngày 9h\".", "No time found — add e.g. \"tomorrow 8am\", \"in 30 minutes\", \"every day 9am\".");
			}
			else
			{
				preview.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
				CustomReminder c = parsed.ToReminder();
				string text = (string.IsNullOrEmpty(parsed.Title) ? L("Nhắc nhở", "Reminder") : parsed.Title);
				preview.Text = "→ " + text + " · " + Schedule(c);
			}
		}
	}

	[DllImport("user32.dll")]
	private static extern void keybd_event(byte vk, byte scan, uint flags, nuint extra);

	private static CultureInfo ViInputLanguage()
	{
		try
		{
			IEnumerable availableInputLanguages = InputLanguageManager.Current.AvailableInputLanguages;
			return (availableInputLanguages != null) ? availableInputLanguages.Cast<CultureInfo>().FirstOrDefault((CultureInfo c) => c.TwoLetterISOLanguageName == "vi") : null;
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarTools.ViInput", ex);
			return null;
		}
	}

	private async Task<CultureInfo> AddVietnameseKeyboardAsync()
	{
		if (_viAsked)
		{
			return null;
		}
		_viAsked = true;
		if (MessageBox.Show(this, L("Windows chỉ nghe tiếng Việt khi máy có bàn phím tiếng Việt (hiện máy chỉ có ngôn ngữ khác nên sẽ nghe tiếng Anh).\n\nThêm tiếng Việt vào ngôn ngữ của Windows ngay? Ngôn ngữ hiển thị không đổi; đổi bàn phím bằng Win + Space. Lần đầu nói, Windows có thể tải thêm gói giọng nói tiếng Việt.", "Windows only hears Vietnamese when a Vietnamese keyboard is installed (this PC has none, so it will listen in English).\n\nAdd Vietnamese to Windows languages now? The display language stays the same; switch keyboards with Win + Space. Windows may download the Vietnamese speech pack the first time."), Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
		{
			return null;
		}
		try
		{
			ProcessStartInfo startInfo = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -Command \"$l = Get-WinUserLanguageList; if (-not ($l | ? LanguageTag -like 'vi*')) { $l.Add('vi-VN'); Set-WinUserLanguageList $l -Force }\"")
			{
				UseShellExecute = false,
				CreateNoWindow = true
			};
			using Process p = Process.Start(startInfo);
			await p.WaitForExitAsync();
			return ViInputLanguage() ?? new CultureInfo("vi-VN");
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarTools.AddVi", ex);
			MessageBox.Show(this, L("Không thêm được tiếng Việt. Thêm tay: Cài đặt › Thời gian và ngôn ngữ › Ngôn ngữ và khu vực › Thêm ngôn ngữ › Tiếng Việt.", "Couldn't add Vietnamese. Add it in Settings › Time & language › Language & region › Add a language › Vietnamese."), Title, MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return null;
		}
	}

	private static void VoiceTyping()
	{
		try
		{
			keybd_event(91, 0, 0u, UIntPtr.Zero);
			keybd_event(72, 0, 0u, UIntPtr.Zero);
			keybd_event(72, 0, 2u, UIntPtr.Zero);
			keybd_event(91, 0, 2u, UIntPtr.Zero);
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarTools.Voice", ex);
		}
	}

	private static string DaysText(int days)
	{
		if ((days & 0x7F) == 127)
		{
			return L("mọi ngày", "every day");
		}
		if ((days & 0x7F) == 31)
		{
			return L("T2–T6", "Mon–Fri");
		}
		if ((days & 0x7F) == 96)
		{
			return L("T7, CN", "Sat, Sun");
		}
		string[] vi = new string[7] { "T2", "T3", "T4", "T5", "T6", "T7", "CN" };
		string[] en = new string[7] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
		return string.Join(", ", from i in Enumerable.Range(0, 7)
			where (days & (1 << i)) != 0
			select (!En) ? vi[i] : en[i]);
	}

	private static string Schedule(CustomReminder c)
	{
		if (c.OnceAt.HasValue)
		{
			return L($"1 lần · {Weekday(c.OnceAt.Value)} {c.OnceAt.Value:dd/MM/yyyy HH:mm}", $"once · {Weekday(c.OnceAt.Value)} {c.OnceAt.Value:dd/MM/yyyy HH:mm}");
		}
		if (!c.UseTimes)
		{
			return L($"mỗi {c.IntervalMinutes} phút (trong khung giờ nhắc) · {DaysText(c.Days)}", $"every {c.IntervalMinutes} min (within reminder hours) · {DaysText(c.Days)}");
		}
		string text = string.Join(", ", from m in HealthLogic.ParseTimes(c.Times)
			select $"{m / 60:00}:{m % 60:00}");
		return L("lúc " + text + " · " + DaysText(c.Days), "at " + text + " · " + DaysText(c.Days));
	}

	private UIElement BuildCustom()
	{
		StackPanel stackPanel = new StackPanel();
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = false,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		dockPanel.Children.Add(Tb(L("Nhắc của bạn", "Your reminders"), 15.0, bold: true));
		Button button = Btn(L("+ Tự đặt nhắc", "+ New reminder"), () =>
		{
			EditCustom(new CustomReminder());
		});
		button.Margin = new Thickness(0.0);
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		stackPanel.Children.Add(dockPanel);
		_customList = new StackPanel();
		stackPanel.Children.Add(_customList);
		_customForm = new StackPanel
		{
			Visibility = Visibility.Collapsed,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		stackPanel.Children.Add(_customForm);
		RefreshCustom();
		return Card(stackPanel);
	}

	private void RefreshCustom()
	{
		if (_customList == null)
		{
			return;
		}
		_customList.Children.Clear();
		List<CustomReminder> custom = H.Custom;
		if (custom.Count == 0)
		{
			_customList.Children.Add(Tb(L("Chưa có. Gõ / nói ở ô trên, hoặc bấm \"+ Tự đặt nhắc\" để nhắc bất cứ việc gì: uống thuốc, đóng tiền, gọi điện, đón con…", "Nothing yet. Type or speak above, or click \"+ New reminder\" for anything: medicine, bills, calls, school pickup…"), 13.0, bold: false, "TextMutedBrush"));
			return;
		}
		foreach (CustomReminder c in (from x in custom
			orderby x.Enabled descending, x.OnceAt ?? DateTime.MaxValue
			select x).ToList())
		{
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.Children.Add(IconBadge(c.Icon, "AccentBrush", "AccentSoftBrush"));
			StackPanel stackPanel = new StackPanel
			{
				Margin = new Thickness(12.0, 0.0, 8.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			stackPanel.Children.Add(Tb(c.Title, 14.0, bold: true));
			stackPanel.Children.Add(Tb(Schedule(c) + (string.IsNullOrWhiteSpace(c.Note) ? "" : (" · " + c.Note)), 12.5, bold: false, "TextMutedBrush"));
			Grid.SetColumn(stackPanel, 1);
			grid.Children.Add(stackPanel);
			ToggleButton on = new ToggleButton
			{
				IsChecked = c.Enabled,
				VerticalAlignment = VerticalAlignment.Center,
				ToolTip = L("Bật / tắt", "On / off")
			};
			if (TryFindResource("Switch") is Style style)
			{
				on.Style = style;
			}
			on.Click += (object s, RoutedEventArgs e) =>
			{
				c.Enabled = on.IsChecked == true;
				if (c.Enabled && c.OnceAt.HasValue && c.OnceAt <= DateTime.Now)
				{
					c.OnceAt = DateTime.Now.AddMinutes(5.0);
				}
				PersistHealth();
				RefreshCustom();
			};
			Grid.SetColumn(on, 2);
			grid.Children.Add(on);
			Border border = new Border
			{
				Child = grid,
				Padding = new Thickness(10.0, 8.0, 10.0, 8.0),
				CornerRadius = new CornerRadius(6.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0),
				Cursor = Cursors.Hand,
				Opacity = (c.Enabled ? 1.0 : 0.55)
			};
			border.SetResourceReference(Border.BackgroundProperty, (c == _customEditing) ? "SelectedBrush" : "SectionBgBrush");
			border.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				if (!(e.OriginalSource is DependencyObject d) || FindParent<ToggleButton>(d) == null)
				{
					EditCustom(c);
				}
			};
			_customList.Children.Add(border);
		}
	}

	private static T FindParent<T>(DependencyObject d) where T : DependencyObject
	{
		while (d != null && !(d is T))
		{
			d = ((d is Visual || d is Visual3D) ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d));
		}
		return d as T;
	}

	private static Border IconBadge(string icon, string fg, string bg, double size = 38.0)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = icon,
			FontSize = size * 0.5,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (Application.Current?.TryFindResource("TipFont") is System.Windows.Media.FontFamily fontFamily)
		{
			textBlock.FontFamily = fontFamily;
		}
		Border border = new Border();
		border.Width = size;
		border.Height = size;
		border.CornerRadius = new CornerRadius(size * 0.28);
		border.BorderThickness = new Thickness(1.5);
		border.Child = textBlock;
		border.VerticalAlignment = VerticalAlignment.Center;
		border.SetResourceReference(Border.BackgroundProperty, bg);
		border.SetResourceReference(Border.BorderBrushProperty, fg);
		return border;
	}

	private void EditCustom(CustomReminder c)
	{
		bool isNew = !H.Custom.Contains(c);
		_customEditing = (isNew ? null : c);
		RefreshCustom();
		StackPanel customForm = _customForm;
		customForm.Children.Clear();
		customForm.Visibility = Visibility.Visible;
		customForm.Children.Add(new Border
		{
			Height = 1.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		}.Also((Border b) =>
		{
			b.SetResourceReference(Border.BackgroundProperty, "LineBrush");
		}));
		customForm.Children.Add(Tb(isNew ? L("Nhắc mới", "New reminder") : L("Sửa nhắc", "Edit reminder"), 15.0, bold: true, "HeaderTextBrush", new Thickness(0.0, 0.0, 0.0, 8.0)));
		TextBox title = new TextBox
		{
			Text = c.Title
		};
		TextBox note = new TextBox
		{
			Text = c.Note
		};
		customForm.Children.Add(Fields(Field(L("Nhắc việc gì", "What to remember"), title, 240.0), Field(L("Ghi chú (không bắt buộc)", "Note (optional)"), note, 240.0)));
		string soundSel = c.Sound;
		customForm.Children.Add(Field(L("Âm thanh", "Sound"), SoundPicker(soundSel, (string v) =>
		{
			soundSel = v;
		}, HealthSound.Tone.Bell)));
		title.MinWidth = 240.0;
		note.MinWidth = 240.0;
		string icon = (string.IsNullOrWhiteSpace(c.Icon) ? "⏰" : c.Icon);
		WrapPanel wrapPanel = new WrapPanel();
		List<(string I, Border B)> iconBorders = new List<(string, Border)>();
		string[] customIcons = CustomIcons;
		foreach (string text in customIcons)
		{
			Border border = new Border
			{
				Width = 36.0,
				Height = 36.0,
				CornerRadius = new CornerRadius(8.0),
				BorderThickness = new Thickness(2.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 6.0),
				Cursor = Cursors.Hand,
				Child = new TextBlock
				{
					Text = text,
					FontSize = 18.0,
					HorizontalAlignment = HorizontalAlignment.Center,
					VerticalAlignment = VerticalAlignment.Center
				}
			};
			border.SetResourceReference(Border.BackgroundProperty, "SectionBgBrush");
			string x = text;
			border.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				icon = x;
				PaintIcons();
			};
			iconBorders.Add((text, border));
			wrapPanel.Children.Add(border);
		}
		PaintIcons();
		customForm.Children.Add(Field(L("Biểu tượng", "Icon"), wrapPanel, 240.0));
		ComboBox mode = Choices(230.0, L("Vào các giờ cố định", "At set times"), L("Lặp mỗi N phút", "Every N minutes"), L("Một lần", "Once"));
		mode.SelectedIndex = (c.OnceAt.HasValue ? 2 : ((!c.UseTimes) ? 1 : 0));
		TextBox times = new TextBox
		{
			Text = c.Times,
			MinWidth = 200.0
		};
		ComboBox interval = new ComboBox
		{
			Width = 110.0
		};
		int[] array = new int[10] { 10, 15, 20, 30, 45, 60, 90, 120, 180, 240 };
		foreach (int num2 in array)
		{
			interval.Items.Add(num2);
		}
		interval.SelectedItem = new int[10] { 10, 15, 20, 30, 45, 60, 90, 120, 180, 240 }.OrderBy((int n) => Math.Abs(n - c.IntervalMinutes)).First();
		DatePicker onceDate = new DatePicker
		{
			SelectedDate = (c.OnceAt ?? DateTime.Now.AddHours(1.0)).Date,
			Width = 150.0
		};
		ComboBox onceH = Numbers(0, 23, (c.OnceAt ?? DateTime.Now.AddHours(1.0)).Hour, 66.0);
		ComboBox onceM = Numbers(0, 59, (c.OnceAt ?? DateTime.Now).Minute, 66.0);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(onceDate);
		stackPanel.Children.Add(new TextBlock
		{
			Width = 10.0
		});
		stackPanel.Children.Add(onceH);
		stackPanel.Children.Add(new TextBlock
		{
			Text = " : ",
			VerticalAlignment = VerticalAlignment.Center
		});
		stackPanel.Children.Add(onceM);
		FrameworkElement fTimes = Field(L("Các giờ, cách nhau dấu phẩy (VD 9:00, 14:30, 20h)", "Times, comma-separated (e.g. 9:00, 14:30, 20:00)"), times, 260.0);
		FrameworkElement fInterval = Field(L("Mỗi (phút)", "Every (minutes)"), interval, 120.0);
		FrameworkElement fOnce = Field(L("Ngày giờ", "Date and time"), stackPanel, 300.0);
		WrapPanel wrapPanel2 = new WrapPanel();
		List<CheckBox> dayBoxes = new List<CheckBox>();
		string[] array2 = ((!En) ? new string[7] { "T2", "T3", "T4", "T5", "T6", "T7", "CN" } : new string[7] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" });
		for (int num3 = 0; num3 < 7; num3++)
		{
			CheckBox checkBox = new CheckBox
			{
				Content = array2[num3],
				IsChecked = ((c.Days & (1 << num3)) != 0),
				Margin = new Thickness(0.0, 0.0, 12.0, 4.0)
			};
			dayBoxes.Add(checkBox);
			wrapPanel2.Children.Add(checkBox);
		}
		FrameworkElement fDays = Field(L("Ngày trong tuần", "Days"), wrapPanel2, 260.0);
		mode.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Mode();
		};
		customForm.Children.Add(Fields(Field(L("Kiểu nhắc", "Schedule"), mode, 240.0), fTimes, fInterval, fOnce));
		customForm.Children.Add(fDays);
		Mode();
		TextBlock status = Tb("", 12.5, bold: false, "WarnBrush", new Thickness(0.0, 6.0, 0.0, 0.0));
		WrapPanel wrapPanel3 = new WrapPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		wrapPanel3.Children.Add(Btn(L("Lưu", "Save"), () =>
		{
			CustomReminder customReminder = Read(new CustomReminder());
			if (customReminder.Title.Length == 0)
			{
				status.Text = L("Nhập việc cần nhắc.", "Enter what to remember.");
				title.Focus();
			}
			else if (mode.SelectedIndex == 0 && HealthLogic.ParseTimes(customReminder.Times).Count == 0)
			{
				status.Text = L("Nhập ít nhất 1 giờ, VD 9:00.", "Enter at least one time, e.g. 9:00.");
				times.Focus();
			}
			else if (mode.SelectedIndex != 2 && customReminder.Days == 0)
			{
				status.Text = L("Chọn ít nhất 1 ngày.", "Pick at least one day.");
			}
			else if (mode.SelectedIndex == 2 && (!customReminder.OnceAt.HasValue || customReminder.OnceAt <= DateTime.Now))
			{
				status.Text = L("Chọn ngày giờ trong tương lai.", "Pick a future date and time.");
			}
			else
			{
				Read(c);
				c.Enabled = true;
				if (isNew)
				{
					H.Custom.Add(c);
				}
				PersistHealth();
				_customEditing = null;
				_customForm.Visibility = Visibility.Collapsed;
				RefreshCustom();
			}
		}, primary: true));
		wrapPanel3.Children.Add(Btn(L("Thử thông báo", "Test"), () =>
		{
			ReminderCard.ShowHealth(HealthKind.Custom, HealthLogic.CustomCard(Read(new CustomReminder()), En), null, H.Sound);
		}));
		if (!isNew)
		{
			Button button = Btn(L("Xoá", "Delete"), () =>
			{
				if (MessageBox.Show(this, L("Xoá \"" + c.Title + "\"?", "Delete \"" + c.Title + "\"?"), Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
				{
					H.Custom.Remove(c);
					PersistHealth();
					_customEditing = null;
					_customForm.Visibility = Visibility.Collapsed;
					RefreshCustom();
				}
			});
			if (TryFindResource("DangerButton") is Style style)
			{
				button.Style = style;
			}
			wrapPanel3.Children.Add(button);
		}
		wrapPanel3.Children.Add(Btn(L("Huỷ", "Cancel"), () =>
		{
			_customEditing = null;
			_customForm.Visibility = Visibility.Collapsed;
			RefreshCustom();
		}));
		customForm.Children.Add(wrapPanel3);
		customForm.Children.Add(status);
		title.Focus();
		void Mode()
		{
			fTimes.Visibility = ((mode.SelectedIndex != 0) ? Visibility.Collapsed : Visibility.Visible);
			fInterval.Visibility = ((mode.SelectedIndex != 1) ? Visibility.Collapsed : Visibility.Visible);
			fOnce.Visibility = ((mode.SelectedIndex != 2) ? Visibility.Collapsed : Visibility.Visible);
			fDays.Visibility = ((mode.SelectedIndex == 2) ? Visibility.Collapsed : Visibility.Visible);
		}
		void PaintIcons()
		{
			foreach (var item in iconBorders)
			{
				var (text2, _) = item;
				item.B.SetResourceReference(Border.BorderBrushProperty, (text2 == icon) ? "AccentBrush" : "LineBrush");
			}
		}
		CustomReminder Read(CustomReminder into)
		{
			into.Title = title.Text.Trim();
			into.Note = note.Text.Trim();
			into.Icon = icon;
			into.Sound = soundSel;
			into.UseTimes = mode.SelectedIndex != 1;
			into.IntervalMinutes = (int)(interval.SelectedItem ?? ((object)60));
			into.Times = times.Text.Trim();
			into.Days = 0;
			for (int i = 0; i < 7; i++)
			{
				if (dayBoxes[i].IsChecked == true)
				{
					into.Days |= 1 << i;
				}
			}
			DateTime? onceAt;
			if (mode.SelectedIndex == 2)
			{
				DateTime? selectedDate = onceDate.SelectedDate;
				if (selectedDate.HasValue)
				{
					onceAt = selectedDate.GetValueOrDefault().Date.AddHours((int)onceH.SelectedItem).AddMinutes((int)onceM.SelectedItem);
					goto IL_014c;
				}
			}
			onceAt = null;
			goto IL_014c;
			IL_014c:
			into.OnceAt = onceAt;
			return into;
		}
	}

	private UIElement BuildWater()
	{
		HealthItem it = H.Get(HealthKind.Water);
		StackPanel stackPanel = new StackPanel();
		StackPanel stackPanel2 = new StackPanel();
		stackPanel.Children.Add(ItemHeader(HealthKind.Water, it, stackPanel2));
		stackPanel.Children.Add(stackPanel2);
		ComboBox fh = Numbers(0, 23, it.FromHour, 66.0);
		ComboBox fm = MinuteBox(it.FromMinute);
		ComboBox th = Numbers(0, 23, it.ToHour, 66.0);
		ComboBox tm = MinuteBox(it.ToMinute);
		ComboBox times = Numbers(1, 24, it.Times);
		stackPanel2.Children.Add(Fields(Field(L("Từ", "From"), Time(fh, fm), 150.0), Field(L("Đến", "To"), Time(th, tm), 150.0), Field(L("Uống mấy lần", "Glasses per day"), times, 120.0)));
		TextBlock slots = Tb("", 13.5, bold: true, "AccentBrush", new Thickness(0.0, 0.0, 0.0, 4.0));
		stackPanel2.Children.Add(slots);
		ComboBox[] array = new ComboBox[5] { fh, fm, th, tm, times };
		for (int i = 0; i < array.Length; i++)
		{
			array[i].SelectionChanged += (object s, SelectionChangedEventArgs e) =>
			{
				Apply(save: true);
			};
		}
		Apply(save: false);
		stackPanel2.Children.Add(Tb(L("Tự chia đều số lần uống trong khung giờ (gồm cả giờ đầu và giờ cuối). Bấm \"Đã uống\" trên thẻ để đếm số cốc trong ngày.", "Glasses are spread evenly across the range (first and last time included). Click \"Done\" on the card to count glasses."), 12.0, bold: false, "TextMutedBrush"));
		stackPanel2.Children.Add(Field(L("Âm thanh", "Sound"), SoundPicker(it.Sound, (string v) =>
		{
			it.Sound = v;
			PersistHealth();
		}, HealthSound.ToneFor(HealthKind.Water))));
		return Card(stackPanel);
		void Apply(bool save)
		{
			it.FromHour = (int)fh.SelectedItem;
			it.FromMinute = int.Parse((string)fm.SelectedItem, CultureInfo.InvariantCulture);
			it.ToHour = (int)th.SelectedItem;
			it.ToMinute = int.Parse((string)tm.SelectedItem, CultureInfo.InvariantCulture);
			it.Times = (int)times.SelectedItem;
			List<DateTime> list = HealthLogic.WaterSlots(it, DateTime.Today);
			slots.Text = L($"Giờ uống ({list.Count} lần): ", $"Water times ({list.Count}): ") + string.Join(" · ", list.Select((DateTime x) => x.ToString("HH:mm", CultureInfo.InvariantCulture)));
			if (save)
			{
				PersistHealth();
			}
		}
		static StackPanel Time(ComboBox h, ComboBox m)
		{
			return new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Children = 
				{
					(UIElement)h,
					(UIElement)new TextBlock
					{
						Text = " : ",
						VerticalAlignment = VerticalAlignment.Center
					},
					(UIElement)m
				}
			};
		}
	}

	private static ComboBox MinuteBox(int sel)
	{
		ComboBox comboBox = new ComboBox
		{
			Width = 66.0
		};
		int[] array = new int[4] { 0, 15, 30, 45 };
		foreach (int num in array)
		{
			comboBox.Items.Add(num.ToString("00", CultureInfo.InvariantCulture));
		}
		comboBox.SelectedItem = (Math.Clamp(sel, 0, 59) / 15 * 15).ToString("00", CultureInfo.InvariantCulture);
		return comboBox;
	}

	private FrameworkElement ItemHeader(HealthKind k, HealthItem it, FrameworkElement details = null)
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
			},
			Children = { (UIElement)IconBadge(HealthLogic.Icon(k), (k == HealthKind.Water) ? "AccentBrush" : "OkBrush", (k == HealthKind.Water) ? "AccentSoftBrush" : "OkBgBrush", 42.0) }
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(12.0, 0.0, 8.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(Tb(HealthLogic.Name(k, En), 15.0, bold: true));
		stackPanel.Children.Add(Tb(HealthLogic.Description(k, En), 12.5, bold: false, "TextMutedBrush"));
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (details != null)
		{
			details.Visibility = Visibility.Collapsed;
			details.Margin = new Thickness(0.0, 12.0, 0.0, 0.0);
			Button more = null;
			more = Btn(L("Tuỳ chỉnh ▾", "Options ▾"), () =>
			{
				bool flag = details.Visibility != Visibility.Visible;
				details.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
				more.Content = (flag ? L("Thu gọn ▴", "Less ▴") : L("Tuỳ chỉnh ▾", "Options ▾"));
			});
			more.MinWidth = 96.0;
			more.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
			stackPanel2.Children.Add(more);
		}
		Button button = Btn(L("Thử", "Test"), () =>
		{
			LunarReminderRunner.FireHealth(k, H);
		});
		button.MinWidth = 60.0;
		stackPanel2.Children.Add(button);
		ToggleButton on = new ToggleButton
		{
			IsChecked = it.Enabled,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			ToolTip = L("Bật / tắt", "On / off")
		};
		if (TryFindResource("Switch") is Style style)
		{
			on.Style = style;
		}
		on.Click += (object s, RoutedEventArgs e) =>
		{
			it.Enabled = on.IsChecked == true;
			PersistHealth();
		};
		stackPanel2.Children.Add(on);
		Grid.SetColumn(stackPanel2, 2);
		grid.Children.Add(stackPanel2);
		return grid;
	}

	private UIElement BuildHealthItem(HealthKind k)
	{
		HealthItem it = H.Get(k);
		StackPanel stackPanel = new StackPanel();
		StackPanel stackPanel2 = new StackPanel();
		stackPanel.Children.Add(ItemHeader(k, it, stackPanel2));
		stackPanel.Children.Add(stackPanel2);
		ComboBox h;
		ComboBox m;
		if (k == HealthKind.Bedtime)
		{
			h = Numbers(18, 23, Math.Max(18, it.Hour), 66.0);
			m = MinuteBox(it.Minute);
			StackPanel stackPanel3 = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel3.Children.Add(h);
			stackPanel3.Children.Add(new TextBlock
			{
				Text = " : ",
				VerticalAlignment = VerticalAlignment.Center
			});
			stackPanel3.Children.Add(m);
			stackPanel2.Children.Add(Field(L("Giờ đi ngủ", "Bedtime"), stackPanel3, 150.0));
			h.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
			{
				Apply();
			};
			m.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
			{
				Apply();
			};
		}
		else
		{
			int[] array = k switch
			{
				HealthKind.Breathe => new int[5] { 60, 90, 120, 180, 240 }, 
				HealthKind.Eyes => new int[5] { 15, 20, 30, 40, 60 }, 
				_ => new int[7] { 20, 30, 45, 50, 60, 90, 120 }, 
			};
			ComboBox every = new ComboBox
			{
				Width = 100.0
			};
			int[] array2 = array;
			foreach (int num2 in array2)
			{
				every.Items.Add(num2);
			}
			every.SelectedItem = array.OrderBy((int n) => Math.Abs(n - it.IntervalMinutes)).First();
			every.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
			{
				it.IntervalMinutes = (int)every.SelectedItem;
				PersistHealth();
			};
			stackPanel2.Children.Add(Field(L("Nhắc mỗi (phút)", "Every (minutes)"), every, 150.0));
		}
		stackPanel2.Children.Add(Field(L("Âm thanh", "Sound"), SoundPicker(it.Sound, (string v) =>
		{
			it.Sound = v;
			PersistHealth();
		}, HealthSound.ToneFor(k))));
		return Card(stackPanel);
		void Apply()
		{
			it.Hour = (int)h.SelectedItem;
			it.Minute = int.Parse((string)m.SelectedItem, CultureInfo.InvariantCulture);
			PersistHealth();
		}
	}

	private UIElement BuildHealthGeneral()
	{
		HealthSettings h = H;
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(SwitchRow(L("Âm thanh", "Sounds"), L("Tiếng rót nước khi nhắc uống nước, chuông riêng cho từng loại nhắc.", "Pouring water for water, a distinct chime for each reminder type."), h.Sound, (bool v) =>
		{
			h.Sound = v;
			PersistHealth();
		}));
		ToggleButton speak = new ToggleButton
		{
			IsChecked = h.Speak
		};
		StackPanel voiceRow = new StackPanel
		{
			Margin = new Thickness(0.0, -4.0, 0.0, 12.0)
		};
		TextBlock voiceNote = Tb("", 12.0, bold: false, "WarnBrush");
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		Button install = Btn(L("Cài giọng tiếng Việt (miễn phí)", "Install voice (free)"), () =>
		{
			InstallVoice(voiceNote);
		}, primary: true);
		wrapPanel.Children.Add(install);
		wrapPanel.Children.Add(Btn(L("Mở cài đặt Giọng nói", "Open Speech settings"), () =>
		{
			OpenUri("ms-settings:speech");
		}));
		wrapPanel.Children.Add(Btn(L("Nghe thử", "Listen"), () =>
		{
			HealthSpeech.Speak(L("Đến giờ uống nước rồi, uống một cốc nước nhé.", "Time to drink some water."), En);
		}));
		voiceRow.Children.Add(voiceNote);
		voiceRow.Children.Add(wrapPanel);
		_voiceNote = VoiceNote;
		if (!_voiceHooked)
		{
			_voiceHooked = true;
			Activated += (object? s, EventArgs e) =>
			{
				_voiceNote?.Invoke();
			};
		}
		VoiceNote();
		stackPanel.Children.Add(SwitchRow(L("Đọc to lời nhắc", "Read aloud"), L("Giọng Windows, miễn phí, không cần mạng.", "Windows voice, free, offline."), h.Speak, (bool v) =>
		{
			speak.IsChecked = v;
			h.Speak = v;
			PersistHealth();
			VoiceNote();
			if (v)
			{
				HealthSpeech.Speak(L("Đến giờ uống nước rồi.", "Time to drink some water."), En);
			}
		}));
		stackPanel.Children.Add(voiceRow);
		ComboBox start = Numbers(0, 23, h.StartHour, 66.0);
		ComboBox end = Numbers(1, 24, h.EndHour, 66.0);
		stackPanel.Children.Add(Fields(Field(L("Nhắc từ (giờ)", "From (hour)"), start, 100.0), Field(L("đến (giờ)", "to (hour)"), end, 100.0)));
		start.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			h.StartHour = (int)start.SelectedItem;
			PersistHealth();
		};
		end.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			h.EndHour = (int)end.SelectedItem;
			PersistHealth();
		};
		stackPanel.Children.Add(SwitchRow(L("Tự đóng thẻ nhắc", "Auto-close reminder cards"), L($"Thẻ nhắc tự đóng sau {60} giây nếu không bấm. Tắt: thẻ chờ đến khi bấm.", $"Cards close after {60} seconds if untouched. Off: cards stay until clicked."), h.AutoClose, (bool v) =>
		{
			h.AutoClose = v;
			PersistHealth();
		}));
		stackPanel.Children.Add(SwitchRow(L("Chỉ ngày làm việc", "Weekdays only"), L("Thứ Hai đến Thứ Sáu.", "Monday to Friday."), h.WeekdaysOnly, (bool v) =>
		{
			h.WeekdaysOnly = v;
			PersistHealth();
		}));
		stackPanel.Children.Add(Tb(L("Tự hoãn khi bạn rời máy (không chạm chuột / phím 5 phút), khi khoá máy, xem phim / chơi game toàn màn hình hoặc trình chiếu.", "Paused while you're away (no input for 5 minutes), locked, in full-screen video / games or presenting."), 12.0, bold: false, "TextMutedBrush", new Thickness(0.0, 8.0, 0.0, 0.0)));
		return Card(stackPanel, L("Cài đặt chung", "General"));
		void VoiceNote()
		{
			bool flag = HealthSpeech.HasVoice(En);
			voiceNote.SetResourceReference(TextBlock.ForegroundProperty, flag ? "OkBrush" : "WarnBrush");
			voiceNote.Text = (flag ? L("✓ Đã có giọng đọc tiếng Việt.", "✓ A voice is installed.") : L("Máy chưa có giọng đọc tiếng Việt. Bấm \"Cài giọng tiếng Việt\" (Windows tải về, cần quyền Admin) hoặc vào Cài đặt › Thời gian và ngôn ngữ › Giọng nói › Thêm giọng › Tiếng Việt.", "No voice for this language. Click \"Install voice\" (Windows downloads it, needs admin) or go to Settings › Time & language › Speech › Add voices."));
			install.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
			voiceRow.Visibility = ((speak.IsChecked != true) ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private static void OpenUri(string uri)
	{
		try
		{
			Process.Start(new ProcessStartInfo(uri)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarTools.OpenUri", ex);
		}
	}

	private async void InstallVoice(TextBlock note)
	{
		if (_installingVoice)
		{
			return;
		}
		_installingVoice = true;
		try
		{
			await InstallVoiceCore(note);
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarTools.InstallVoice", ex);
		}
		finally
		{
			_installingVoice = false;
		}
	}

	private async Task InstallVoiceCore(TextBlock note)
	{
		note.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
		note.Text = L("Đang cài giọng tiếng Việt từ Windows Update… (1–3 phút, cần mạng)", "Installing the voice from Windows Update… (1–3 minutes, needs internet)");
		try
		{
			string text = (En ? "en-US" : "vi-VN");
			ProcessStartInfo startInfo = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"Add-WindowsCapability -Online -Name 'Language.TextToSpeech~~~" + text + "~0.0.1.0' | Out-Null\"")
			{
				UseShellExecute = true,
				Verb = "runas",
				WindowStyle = ProcessWindowStyle.Hidden
			};
			Process p = Process.Start(startInfo);
			try
			{
				if (p != null)
				{
					await Task.Run(() => p.WaitForExit(600000));
					if (p.HasExited)
					{
						_ = p.ExitCode;
					}
				}
			}
			finally
			{
				if (p != null)
				{
					((IDisposable)p).Dispose();
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarTools.InstallVoice", ex);
		}
		bool flag = HealthSpeech.HasVoice(En);
		note.SetResourceReference(TextBlock.ForegroundProperty, flag ? "OkBrush" : "WarnBrush");
		note.Text = (flag ? L("✓ Đã cài giọng tiếng Việt. Bấm \"Nghe thử\".", "✓ Voice installed. Click \"Listen\".") : L("Chưa cài được (bị huỷ quyền Admin, mất mạng hoặc Windows chặn). Thử Cài đặt › Thời gian và ngôn ngữ › Giọng nói › Thêm giọng.", "Couldn't install (admin prompt cancelled, offline or blocked). Try Settings › Time & language › Speech › Add voices."));
		if (flag)
		{
			HealthSpeech.Speak(L("Xin chào, giọng đọc tiếng Việt đã sẵn sàng.", "Hello, the voice is ready."), En);
		}
	}

	private UIElement BuildStartup()
	{
		StackPanel stackPanel = new StackPanel();
		FrameworkElement trayRow = null;
		FrameworkElement lunarRow = null;
		trayRow = SwitchRow(L("Biểu tượng CA05 ở khay", "CA05 tray icons"), L("Chạy ngầm ở khay hệ thống, không mở cửa sổ.", "Runs in the system tray, no window."), BackgroundStartup.TrayEnabled, (bool v) =>
		{
			if (!BackgroundStartup.SetTray(v))
			{
				Sync(trayRow, BackgroundStartup.TrayEnabled);
			}
		});
		lunarRow = SwitchRow(L("Lịch âm dương + nhắc nhở", "Lunar calendar + reminders"), L("Chạy ngầm để hiện lịch trên thanh tác vụ và gửi thẻ nhắc.", "Runs in the background for the taskbar calendar and reminder cards."), LunarClockHost.IsInstalled(), (bool v) =>
		{
			if (!(v ? LunarClockHost.Install(out var error) : LunarClockHost.Uninstall(out error)) && !string.IsNullOrEmpty(error))
			{
				MessageBox.Show(this, error, Title, MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
			Sync(lunarRow, LunarClockHost.IsInstalled());
		});
		stackPanel.Children.Add(trayRow);
		stackPanel.Children.Add(lunarRow);
		stackPanel.Children.Add(Tb(L("Bật lên là chạy ngầm cùng Windows, không cần quyền Admin. Còn nhắc nhở nào đang bật thì phần chạy ngầm lịch âm tự bật lại để nhắc.", "Starts quietly with Windows, no admin rights needed. While any reminder is on, the lunar background part turns itself back on to deliver it."), 12.0, bold: false, "TextMutedBrush", new Thickness(0.0, 8.0, 0.0, 0.0)));
		return Card(stackPanel, L("Khởi động cùng Windows", "Start with Windows"));
		static void Sync(FrameworkElement row, bool v)
		{
			if (row is DockPanel dockPanel && dockPanel.Children[0] is ToggleButton toggleButton)
			{
				toggleButton.IsChecked = v;
			}
		}
	}

	private static string ToneName(HealthSound.Tone t)
	{
		(HealthSound.Tone, string, string) tuple = HealthSound.Builtins.FirstOrDefault(((HealthSound.Tone Tone, string Vi, string En) x) => x.Tone == t);
		if (!En)
		{
			return tuple.Item2;
		}
		return tuple.Item3;
	}

	private FrameworkElement SoundPicker(string current, Action<string> set, HealthSound.Tone def, string defLabel = null)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		ComboBox cb = new ComboBox
		{
			Width = 250.0,
			MaxDropDownHeight = 420.0
		};
		Button button = Btn("▶", () =>
		{
		});
		button.MinWidth = 40.0;
		button.ToolTip = L("Nghe thử", "Listen");
		button.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		string selected = current;
		bool filling = false;
		bool pendingPlay = false;
		cb.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			if (!filling && cb.SelectedItem is ComboBoxItem comboBoxItem)
			{
				string text = (string)comboBoxItem.Tag;
				if (text == "upload")
				{
					string text2 = UploadSound();
					if (text2 != null)
					{
						selected = HealthSound.FileId(text2);
						set(selected);
						RefreshSoundPickers();
						HealthSound.PlayId(selected, def);
					}
					else
					{
						Fill();
					}
				}
				else
				{
					selected = text;
					set(selected);
					if (!cb.IsDropDownOpen && (!cb.IsKeyboardFocusWithin || Mouse.LeftButton != MouseButtonState.Pressed))
					{
						pendingPlay = true;
					}
				}
			}
		};
		cb.DropDownClosed += (object? s, EventArgs e) =>
		{
			if (!filling && cb.SelectedItem is ComboBoxItem comboBoxItem && (string)comboBoxItem.Tag != "upload")
			{
				HealthSound.PlayId(selected, def);
			}
		};
		cb.LostKeyboardFocus += (object s, KeyboardFocusChangedEventArgs e) =>
		{
			if (pendingPlay)
			{
				pendingPlay = false;
				HealthSound.PlayId(selected, def);
			}
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			HealthSound.PlayId(selected, def);
		};
		Fill();
		_soundRefresh.Add(Fill);
		stackPanel.Children.Add(cb);
		stackPanel.Children.Add(button);
		return stackPanel;
		void Fill()
		{
			filling = true;
			cb.Items.Clear();
			cb.Items.Add(new ComboBoxItem
			{
				Content = L("Mặc định (" + (defLabel ?? ToneName(def)) + ")", "Default (" + (defLabel ?? ToneName(def)) + ")"),
				Tag = null
			});
			(HealthSound.Tone, string, string)[] builtins = HealthSound.Builtins;
			for (int i = 0; i < builtins.Length; i++)
			{
				(HealthSound.Tone, string, string) tuple = builtins[i];
				cb.Items.Add(new ComboBoxItem
				{
					Content = "♪  " + (En ? tuple.Item3 : tuple.Item2),
					Tag = HealthSound.ToneId(tuple.Item1)
				});
			}
			string[] array = SoundLibrary.List();
			foreach (string text in array)
			{
				cb.Items.Add(new ComboBoxItem
				{
					Content = "\ud83c\udfb5  " + Path.GetFileNameWithoutExtension(text),
					Tag = HealthSound.FileId(text)
				});
			}
			cb.Items.Add(new ComboBoxItem
			{
				Content = L("\ud83d\udd07  Không có âm thanh", "\ud83d\udd07  No sound"),
				Tag = "none"
			});
			cb.Items.Add(new ComboBoxItem
			{
				Content = L("＋  Tải âm thanh lên…", "＋  Upload a sound…"),
				Tag = "upload",
				FontWeight = FontWeights.SemiBold
			});
			ComboBoxItem selectedItem = cb.Items.Cast<ComboBoxItem>().FirstOrDefault((ComboBoxItem comboBoxItem) => (string)comboBoxItem.Tag == selected) ?? ((ComboBoxItem)cb.Items[0]);
			cb.SelectedItem = selectedItem;
			filling = false;
		}
	}

	private void RefreshSoundPickers()
	{
		Action[] array = _soundRefresh.ToArray();
		for (int i = 0; i < array.Length; i++)
		{
			array[i]();
		}
		_libraryRefresh?.Invoke();
	}

	private string UploadSound()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog();
		openFileDialog.Title = L("Chọn tệp âm thanh", "Choose a sound file");
		openFileDialog.Filter = L("Tệp âm thanh", "Sound files") + "|" + string.Join(";", SoundLibrary.Extensions.Select((string x) => "*" + x)) + "|" + L("Tất cả tệp", "All files") + "|*.*";
		OpenFileDialog openFileDialog2 = openFileDialog;
		if (openFileDialog2.ShowDialog(this) != true)
		{
			return null;
		}
		byte[] array = null;
		Cursor cursor = Cursor;
		try
		{
			Cursor = Cursors.Wait;
			Task<byte[]> task = SoundLibrary.DecodeAsync(openFileDialog2.FileName);
			DispatcherFrame frame = new DispatcherFrame();
			task.ContinueWith((Task<byte[]> _) => frame.Continue = false, TaskScheduler.Default);
			Dispatcher.PushFrame(frame);
			array = ((task.Status == TaskStatus.RanToCompletion) ? task.Result : null);
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarTools.UploadSound", ex);
		}
		finally
		{
			Cursor = cursor;
		}
		if (array == null || !HealthSound.ReadWav(array).HasValue)
		{
			MessageBox.Show(this, L("Không đọc được tệp âm thanh này. Thử tệp MP3, WAV, M4A hoặc WMA khác.", "Couldn't read this sound file. Try another MP3, WAV, M4A or WMA file."), Title, MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return null;
		}
		SoundTrimWindow soundTrimWindow = new SoundTrimWindow(array, Path.GetFileNameWithoutExtension(openFileDialog2.FileName))
		{
			Owner = this
		};
		if (soundTrimWindow.ShowDialog() != true)
		{
			return null;
		}
		return soundTrimWindow.SavedName;
	}

	private UIElement BuildSounds()
	{
		HealthSettings h = H;
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Field(L("Nhắc ngày giỗ, sinh nhật", "Anniversaries, birthdays"), SoundPicker(h.DateSound, (string v) =>
		{
			h.DateSound = v;
			PersistHealth();
		}, HealthSound.Tone.Bell, L("theo loại ngày", "by date type"))));
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 8.0)
		};
		Button element = Btn(L("＋ Tải âm thanh lên", "＋ Upload a sound"), () =>
		{
			if (UploadSound() != null)
			{
				RefreshSoundPickers();
			}
		}, primary: true);
		DockPanel.SetDock(element, Dock.Right);
		dockPanel.Children.Add(element);
		TextBlock textBlock = Tb(L("Âm thanh của bạn", "Your sounds"), 14.0, bold: true);
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		dockPanel.Children.Add(textBlock);
		stackPanel.Children.Add(dockPanel);
		StackPanel list = new StackPanel();
		stackPanel.Children.Add(list);
		_libraryRefresh = Fill;
		Fill();
		return Card(stackPanel, L("Âm thanh", "Sounds"));
		void Fill()
		{
			list.Children.Clear();
			string[] array = SoundLibrary.List();
			if (array.Length == 0)
			{
				list.Children.Add(Tb(L("Chưa có. Tải tệp MP3 / WAV / M4A lên, cắt lấy đoạn hay nhất (tối đa 30 giây) rồi chọn cho từng loại nhắc.", "None yet. Upload an MP3 / WAV / M4A, trim the best part (up to 30 seconds), then pick it for any reminder."), 12.5, bold: false, "TextMutedBrush"));
			}
			else
			{
				string[] array2 = array;
				foreach (string f in array2)
				{
					DockPanel dockPanel2 = new DockPanel
					{
						Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
					};
					Button button = Btn(L("Xoá", "Delete"), () =>
					{
						if (MessageBox.Show(this, L("Xoá âm thanh \"" + Path.GetFileNameWithoutExtension(f) + "\"? Nhắc nào đang dùng sẽ về âm mặc định.", "Delete \"" + Path.GetFileNameWithoutExtension(f) + "\"? Reminders using it go back to the default sound."), Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
						{
							SoundLibrary.Delete(f);
							RefreshSoundPickers();
						}
					});
					button.MinWidth = 60.0;
					button.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
					Button button2 = Btn("▶", () =>
					{
						HealthSound.PlayId(HealthSound.FileId(f), HealthSound.Tone.Bell);
					});
					button2.MinWidth = 40.0;
					button2.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
					DockPanel.SetDock(button, Dock.Right);
					DockPanel.SetDock(button2, Dock.Right);
					dockPanel2.Children.Add(button);
					dockPanel2.Children.Add(button2);
					double num = HealthSound.ReadWav(SoundLibrary.Load(f) ?? Array.Empty<byte>())?.Seconds ?? 0.0;
					TextBlock textBlock2 = Tb("\ud83c\udfb5  " + Path.GetFileNameWithoutExtension(f) + "   ·   " + num.ToString("0.0", LanguageManager.Culture) + L(" giây", " s"));
					textBlock2.VerticalAlignment = VerticalAlignment.Center;
					textBlock2.TextTrimming = TextTrimming.CharacterEllipsis;
					dockPanel2.Children.Add(textBlock2);
					Border border = new Border
					{
						Child = dockPanel2,
						Padding = new Thickness(10.0, 6.0, 6.0, 6.0),
						CornerRadius = new CornerRadius(6.0),
						Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
					};
					border.SetResourceReference(Border.BackgroundProperty, "SectionBgBrush");
					list.Children.Add(border);
				}
			}
		}
	}
}
