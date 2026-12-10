using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;
using Wpf.Ui.Controls;

namespace SysInfoWpf.Views;

public sealed class TweaksPanel : UserControl
{
	private readonly TweakLogic.IReg _reg = new TweakService.RealReg
	{
		NoSlowReads = true
	};

	private bool _warming;

	private readonly bool _admin = Native.IsAdmin();

	private readonly List<(TweakLogic.Tweak T, CheckBox Cb, WrapPanel Tags)> _rows = new List<(TweakLogic.Tweak, CheckBox, WrapPanel)>();

	private TweakLogic.Store _store = TweakService.LoadStore();

	private readonly System.Windows.Controls.TextBlock _region = Txt("", 12.5, "TextMutedBrush");

	private readonly System.Windows.Controls.TextBlock _power = Txt("", 12.5, "TextMutedBrush");

	private readonly System.Windows.Controls.TextBlock _system = Txt("", 12.5, "TextMutedBrush");

	private readonly System.Windows.Controls.TextBlock _appliedChip = Txt("", 12.0, "AccentDarkBrush");

	private readonly System.Windows.Controls.TextBlock _selCount = Txt("", 13.0, "TextBrush");

	private string Caption => L("Tinh chỉnh Windows", "Windows tweaks");

	private Window Host => Window.GetWindow(this);

	private double TagWidth => (ActualWidth > 0.0 && ActualWidth < 700.0) ? 140 : 190;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static TweakLogic.IReg SlowReg()
	{
		return new TweakService.RealReg();
	}

	public TweaksPanel()
	{
		TweaksPanel tweaksPanel = this;
		string[] array = new string[2] { "Controls/CardControl/CardControl.xaml", "Resources/Fonts.xaml" };
		foreach (string text in array)
		{
			Resources.MergedDictionaries.Add(new ResourceDictionary
			{
				Source = new Uri("pack://application:,,,/Wpf.Ui;component/" + text)
			});
		}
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
			Margin = new Thickness(28.0, 22.0, 28.0, 18.0)
		};
		stackPanel.Children.Add(Header());
		stackPanel.Children.Add(StatusCard());
		stackPanel.Children.Add(Section(L("BỘ CẤU HÌNH", "PRESETS")));
		UniformGrid presets = new UniformGrid
		{
			Columns = 4,
			Margin = new Thickness(0.0, 0.0, -10.0, 6.0)
		};
		foreach (TweakPresets.Preset value in Enum.GetValues(typeof(TweakPresets.Preset)))
		{
			presets.Children.Add(PresetCard(value));
		}
		stackPanel.Children.Add(presets);
		SizeChanged += (object _, SizeChangedEventArgs __) =>
		{
			presets.Columns = ((tweaksPanel.ActualWidth < 520.0) ? 1 : ((tweaksPanel.ActualWidth < 900.0) ? 2 : 4));
			foreach (var row in tweaksPanel._rows)
			{
				row.Tags.Width = tweaksPanel.TagWidth;
			}
		};
		stackPanel.Children.Add(Section(L("DANH SÁCH TINH CHỈNH", "TWEAKS")));
		foreach (IGrouping<TweakLogic.Group, TweakLogic.Tweak> item in from t in TweakLogic.Catalog
			group t by t.Group)
		{
			stackPanel.Children.Add(GroupCard(item.Key, item));
		}
		stackPanel.Children.Add(Section(L("LỐI TẮT & THÔNG TIN", "SHORTCUTS & INFO")));
		Grid grid2 = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(3.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = new GridLength(2.0, GridUnitType.Star)
				}
			}
		};
		FrameworkElement frameworkElement = SettingsCard();
		frameworkElement.Margin = new Thickness(0.0, 0.0, 7.0, 0.0);
		FrameworkElement frameworkElement2 = PowerCard();
		frameworkElement2.Margin = new Thickness(7.0, 0.0, 0.0, 0.0);
		Grid.SetColumn(frameworkElement2, 1);
		grid2.Children.Add(frameworkElement);
		grid2.Children.Add(frameworkElement2);
		stackPanel.Children.Add(grid2);
		grid.Children.Add(new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		});
		FrameworkElement element = ActionBar();
		Grid.SetRow(element, 1);
		grid.Children.Add(element);
		Content = grid;
		Refresh();
	}

	private FrameworkElement Header()
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		System.Windows.Controls.TextBlock textBlock = Txt(Caption, 22.0, "TextBrush");
		textBlock.FontWeight = FontWeights.Bold;
		textBlock.TextWrapping = TextWrapping.NoWrap;
		stackPanel.Children.Add(textBlock);
		Border border = new Border
		{
			Width = 20.0,
			Height = 20.0,
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(10.0, 4.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Cursor = Cursors.Help
		};
		Res(border, Border.BorderBrushProperty, "LineStrongBrush");
		Res(border, Border.BackgroundProperty, "Surface2Brush");
		System.Windows.Controls.TextBlock textBlock2 = Txt("i", 12.0, "TextMutedBrush");
		textBlock2.FontWeight = FontWeights.Bold;
		textBlock2.HorizontalAlignment = HorizontalAlignment.Center;
		textBlock2.VerticalAlignment = VerticalAlignment.Center;
		textBlock2.TextWrapping = TextWrapping.NoWrap;
		border.Child = textBlock2;
		border.ToolTip = L("Chỉ gồm thiết lập registry đơn giản, đảo ngược được; không có mục nào tắt UAC, Defender, SmartScreen, tường lửa, VBS hay Windows Update. Áp dụng sẽ lưu giá trị gốc để Hoàn tác trả lại đúng như cũ.", "Only simple, reversible registry settings; nothing turns off UAC, Defender, SmartScreen, the firewall, VBS or Windows Update. Applying saves the original values so Undo puts them back exactly.");
		ToolTipService.SetInitialShowDelay(border, 150);
		ToolTipService.SetShowDuration(border, 30000);
		stackPanel.Children.Add(border);
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0),
			Children = { (UIElement)stackPanel }
		};
		System.Windows.Controls.TextBlock textBlock3 = Txt(L("Xem trước, áp dụng và hoàn tác thiết lập Windows — luôn lưu giá trị gốc để trả lại.", "Preview, apply and undo Windows settings — original values are always saved for undo."), 13.5, "TextMutedBrush");
		textBlock3.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		stackPanel2.Children.Add(textBlock3);
		return stackPanel2;
	}

	private FrameworkElement StatusCard()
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
			Children = { (UIElement)Bubble("os", 36.0) }
		};
		_system.VerticalAlignment = VerticalAlignment.Center;
		_system.Margin = new Thickness(12.0, 0.0, 12.0, 0.0);
		Grid.SetColumn(_system, 1);
		grid.Children.Add(_system);
		_appliedChip.FontWeight = FontWeights.SemiBold;
		_appliedChip.TextWrapping = TextWrapping.NoWrap;
		Border border = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(12.0, 4.0, 12.0, 5.0),
			VerticalAlignment = VerticalAlignment.Center,
			Child = _appliedChip
		};
		Res(border, Border.BackgroundProperty, "AccentSoftBrush");
		Grid.SetColumn(border, 2);
		grid.Children.Add(border);
		Border border2 = Card(grid);
		border2.Padding = new Thickness(14.0, 10.0, 14.0, 10.0);
		return border2;
	}

	private FrameworkElement PresetCard(TweakPresets.Preset p)
	{
		(string, string) tuple = p switch
		{
			TweakPresets.Preset.Work => ("apps", L("Explorer gọn, bớt gợi ý và quảng cáo", "Tidier Explorer, fewer tips and ads")), 
			TweakPresets.Preset.Gaming => ("rocket", L("Game Mode, chuột chính xác, bớt làm phiền", "Game Mode, precise mouse, fewer pop-ups")), 
			TweakPresets.Preset.Vietnam => ("globe", L("Ngày dd/MM/yyyy, giờ 24h, số kiểu Việt Nam", "dd/MM/yyyy dates, 24h time, Vietnamese numbers")), 
			_ => ("undo", L("Trả các mục CA05 đã đổi về giá trị gốc", "Restore items CA05 changed to their originals")), 
		};
		string item = tuple.Item1;
		string item2 = tuple.Item2;
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		System.Windows.Controls.TextBlock textBlock = Txt(TweakPresets.PresetName(p), 14.5, "TextBrush");
		textBlock.FontWeight = FontWeights.SemiBold;
		stackPanel.Children.Add(textBlock);
		System.Windows.Controls.TextBlock textBlock2 = Txt(item2, 13.0, "TextMutedBrush");
		textBlock2.Margin = new Thickness(0.0, 2.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock2);
		DockPanel dockPanel = new DockPanel();
		Border border = Bubble(item, 32.0);
		border.VerticalAlignment = VerticalAlignment.Top;
		border.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
		DockPanel.SetDock(border, Dock.Left);
		dockPanel.Children.Add(border);
		dockPanel.Children.Add(stackPanel);
		SymbolIcon symbolIcon = new SymbolIcon
		{
			Symbol = SymbolRegular.ChevronRight20,
			FontSize = 16.0
		};
		symbolIcon.SetResourceReference(Control.ForegroundProperty, "TextMutedBrush");
		CardControl card = new CardControl
		{
			Header = dockPanel,
			Content = symbolIcon,
			FontSize = 13.0,
			MinHeight = 72.0,
			Padding = new Thickness(12.0, 12.0, 12.0, 12.0),
			Margin = new Thickness(0.0, 0.0, 10.0, 10.0),
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			VerticalAlignment = VerticalAlignment.Stretch
		};
		card.SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
		card.SetResourceReference(Control.BorderBrushProperty, "LineBrush");
		card.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		card.MouseEnter += (object _, MouseEventArgs __) =>
		{
			card.SetResourceReference(Control.BorderBrushProperty, "AccentBrush");
		};
		card.MouseLeave += (object _, MouseEventArgs __) =>
		{
			card.SetResourceReference(Control.BorderBrushProperty, "LineBrush");
		};
		AutomationProperties.SetName(card, TweakPresets.PresetName(p));
		card.Click += (object _, RoutedEventArgs __) =>
		{
			RunPreset(p);
		};
		return card;
	}

	private static string GroupIcon(TweakLogic.Group g)
	{
		return g switch
		{
			TweakLogic.Group.General => "folder", 
			TweakLogic.Group.Taskbar => "dash", 
			TweakLogic.Group.Game => "rocket", 
			TweakLogic.Group.BrowserAi => "globe", 
			TweakLogic.Group.Region => "clock", 
			_ => "sec", 
		};
	}

	private FrameworkElement GroupCard(TweakLogic.Group key, IEnumerable<TweakLogic.Tweak> items)
	{
		StackPanel stackPanel = new StackPanel();
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		stackPanel2.Children.Add(Bubble(GroupIcon(key), 30.0));
		System.Windows.Controls.TextBlock textBlock = Txt(TweakLogic.GroupName(key), 15.0, "TextBrush");
		textBlock.FontWeight = FontWeights.Bold;
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		textBlock.Margin = new Thickness(10.0, 0.0, 0.0, 0.0);
		stackPanel2.Children.Add(textBlock);
		stackPanel.Children.Add(stackPanel2);
		if (key == TweakLogic.Group.Region)
		{
			Border border = new Border
			{
				CornerRadius = new CornerRadius(8.0),
				Padding = new Thickness(12.0, 8.0, 12.0, 8.0),
				Margin = new Thickness(0.0, 4.0, 0.0, 6.0)
			};
			Res(border, Border.BackgroundProperty, "Surface2Brush");
			StackPanel stackPanel3 = new StackPanel();
			stackPanel3.Children.Add(_region);
			System.Windows.Controls.Button button = SmallBtn(L("Mở Ngày và giờ để đặt múi giờ", "Open Date & Time to set the time zone"), "clock", () =>
			{
				OpenWindowsSettings("dateandtime");
			});
			button.HorizontalAlignment = HorizontalAlignment.Left;
			button.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
			stackPanel3.Children.Add(button);
			border.Child = stackPanel3;
			stackPanel.Children.Add(border);
		}
		bool flag = true;
		foreach (TweakLogic.Tweak item in items)
		{
			Grid grid = new Grid
			{
				Margin = new Thickness(0.0, flag ? 2 : 0, 0.0, 0.0)
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			if (!flag)
			{
				Border border2 = new Border
				{
					Height = 1.0,
					VerticalAlignment = VerticalAlignment.Top
				};
				Res(border2, Border.BackgroundProperty, "LineBrush");
				Grid.SetColumnSpan(border2, 2);
				grid.Children.Add(border2);
			}
			StackPanel stackPanel4 = new StackPanel();
			System.Windows.Controls.TextBlock textBlock2 = Txt(TweakLogic.Name(item), 14.0, "TextBrush");
			textBlock2.FontWeight = FontWeights.SemiBold;
			stackPanel4.Children.Add(textBlock2);
			if (TweakLogic.Note(item).Length > 0)
			{
				System.Windows.Controls.TextBlock textBlock3 = Txt(TweakLogic.Note(item), 13.0, "TextMutedBrush");
				textBlock3.Margin = new Thickness(0.0, 2.0, 0.0, 0.0);
				stackPanel4.Children.Add(textBlock3);
			}
			CheckBox checkBox = new CheckBox
			{
				Content = stackPanel4,
				VerticalContentAlignment = VerticalAlignment.Top,
				Margin = new Thickness(0.0, 9.0, 12.0, 9.0)
			};
			checkBox.Checked += (object _, RoutedEventArgs __) =>
			{
				UpdateCount();
			};
			checkBox.Unchecked += (object _, RoutedEventArgs __) =>
			{
				UpdateCount();
			};
			grid.Children.Add(checkBox);
			WrapPanel wrapPanel = new WrapPanel
			{
				VerticalAlignment = VerticalAlignment.Center,
				Width = TagWidth
			};
			Grid.SetColumn(wrapPanel, 1);
			grid.Children.Add(wrapPanel);
			stackPanel.Children.Add(grid);
			_rows.Add((item, checkBox, wrapPanel));
			flag = false;
		}
		return Card(stackPanel);
	}

	private FrameworkElement SettingsCard()
	{
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(CardHead("gear", L("Mở Cài đặt Windows", "Open Windows Settings"), null));
		UniformGrid uniformGrid = new UniformGrid
		{
			Columns = 2
		};
		(string, string, string)[] array = new (string, string, string)[10]
		{
			(L("Ngày và giờ", "Date & Time"), "dateandtime", "clock"),
			(L("Khu vực và định dạng", "Region & Format"), "regionformatting", "globe"),
			(L("Ngôn ngữ và bàn phím", "Language & Keyboard"), "regionlanguage", "globe"),
			(L("Thông báo", "Notifications"), "notifications", "alert"),
			(L("Nguồn điện và chế độ ngủ", "Power & Sleep"), "powersleep", "power"),
			(L("Màn hình và độ sáng", "Display & Brightness"), "display", "disp"),
			(L("Tùy chọn đăng nhập", "Sign-in Options"), "signinoptions", "key"),
			(L("Thông tin và tên máy", "PC Info & Name"), "about", "info"),
			(L("Mạng và Internet", "Network & Internet"), "network-status", "net"),
			(L("Bảo mật Windows", "Windows Security"), "windowsdefender", "sec")
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, string, string) tuple = array[i];
			string item = tuple.Item1;
			string page = tuple.Item2;
			string item2 = tuple.Item3;
			System.Windows.Controls.Button button = SmallBtn(item, item2, () =>
			{
				OpenWindowsSettings(page);
			});
			button.HorizontalAlignment = HorizontalAlignment.Stretch;
			button.Margin = new Thickness(0.0, 0.0, 6.0, 6.0);
			uniformGrid.Children.Add(button);
		}
		stackPanel.Children.Add(uniformGrid);
		return Card(stackPanel);
	}

	private FrameworkElement PowerCard()
	{
		StackPanel stackPanel = new StackPanel();
		Border border = Pill(L("Chỉ xem", "View only"), "NaBgBrush", "TextMutedBrush");
		border.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		border.VerticalAlignment = VerticalAlignment.Center;
		stackPanel.Children.Add(CardHead("power", L("Nguồn điện", "Power"), border));
		System.Windows.Controls.TextBlock textBlock = Txt(L("Gói nguồn đang dùng · đổi trong Cài đặt Windows hoặc trang Pin", "Active power plan · change it in Windows Settings or the Battery page"), 13.0, "TextMutedBrush");
		textBlock.Margin = new Thickness(0.0, 0.0, 0.0, 8.0);
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(_power);
		stackPanel.Children.Add(new Separator
		{
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		});
		stackPanel.Children.Add(new ScreenDimSwitch
		{
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		});
		return Card(stackPanel);
	}

	private FrameworkElement ActionBar()
	{
		Border bar = new Border
		{
			BorderThickness = new Thickness(0.0, 1.0, 0.0, 0.0),
			Padding = new Thickness(28.0, 10.0, 28.0, 10.0)
		};
		Res(bar, Border.BackgroundProperty, "SurfaceBrush");
		Res(bar, Border.BorderBrushProperty, "LineBrush");
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		WrapPanel wrapPanel = new WrapPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		_selCount.FontWeight = FontWeights.SemiBold;
		_selCount.VerticalAlignment = VerticalAlignment.Center;
		_selCount.TextWrapping = TextWrapping.NoWrap;
		_selCount.Margin = new Thickness(0.0, 0.0, 14.0, 0.0);
		wrapPanel.Children.Add(_selCount);
		wrapPanel.Children.Add(SmallBtn(L("Chọn bộ khuyến nghị", "Select recommended"), "ok", () =>
		{
			Tick(TweakLogic.RecommendedSet());
		}));
		wrapPanel.Children.Add(SmallBtn(L("Bỏ chọn", "Clear selection"), "clear", () =>
		{
			Tick(Array.Empty<TweakLogic.Tweak>());
		}));
		grid.Children.Add(wrapPanel);
		StackPanel right = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		right.Children.Add(Btn(L("Xem trước", "Preview"), "search", null, () =>
		{
			Preview();
		}));
		right.Children.Add(Btn(L("Hoàn tác", "Undo"), "undo", null, () =>
		{
			Run(Selected(), undo: true);
		}));
		System.Windows.Controls.Button button = Btn(L("Áp dụng", "Apply"), null, "HubBtnMain", () =>
		{
			Run(Selected(), undo: false);
		});
		button.MinWidth = 120.0;
		button.Margin = new Thickness(0.0);
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = L("Áp dụng", "Apply"),
			FontWeight = FontWeights.SemiBold
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "CheckTickBrush");
		button.Content = textBlock;
		right.Children.Add(button);
		Grid.SetColumn(right, 1);
		grid.Children.Add(right);
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		bar.SizeChanged += (object _, SizeChangedEventArgs __) =>
		{
			bool flag = bar.ActualWidth < 760.0;
			Grid.SetColumn(right, (!flag) ? 1 : 0);
			Grid.SetRow(right, flag ? 1 : 0);
			Grid.SetColumnSpan(right, (!flag) ? 1 : 2);
			right.HorizontalAlignment = (flag ? HorizontalAlignment.Right : HorizontalAlignment.Stretch);
			right.Margin = new Thickness(0.0, flag ? 8 : 0, 0.0, 0.0);
		};
		bar.Child = grid;
		return bar;
	}

	private static void Res(FrameworkElement el, DependencyProperty p, string key)
	{
		el.SetResourceReference(p, key);
	}

	private static System.Windows.Controls.TextBlock Txt(string text, double size, string brush)
	{
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock();
		textBlock.Text = text;
		textBlock.FontSize = size;
		textBlock.TextWrapping = TextWrapping.Wrap;
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brush);
		return textBlock;
	}

	private static System.Windows.Controls.TextBlock Section(string text)
	{
		System.Windows.Controls.TextBlock textBlock = Txt(text, 12.0, "TextMutedBrush");
		textBlock.FontWeight = FontWeights.Bold;
		textBlock.Margin = new Thickness(2.0, 12.0, 0.0, 8.0);
		return textBlock;
	}

	private static Border Card(UIElement child)
	{
		Border border = new Border
		{
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(16.0, 14.0, 16.0, 12.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0),
			Child = child
		};
		Res(border, Border.BackgroundProperty, "SurfaceBrush");
		Res(border, Border.BorderBrushProperty, "LineBrush");
		return border;
	}

	private static Border Bubble(string icon, double size)
	{
		Border border = new Border
		{
			Width = size,
			Height = size,
			CornerRadius = new CornerRadius(size / 4.0),
			BorderThickness = new Thickness(1.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		Res(border, Border.BackgroundProperty, "Surface2Brush");
		Res(border, Border.BorderBrushProperty, "LineBrush");
		border.Child = new System.Windows.Controls.Image
		{
			Source = Icons.Get(icon),
			Width = size * 0.55,
			Height = size * 0.55,
			Stretch = Stretch.Uniform
		};
		return border;
	}

	private static FrameworkElement CardHead(string icon, string title, UIElement extra)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		stackPanel.Children.Add(Bubble(icon, 30.0));
		System.Windows.Controls.TextBlock textBlock = Txt(title, 15.0, "TextBrush");
		textBlock.FontWeight = FontWeights.Bold;
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		textBlock.Margin = new Thickness(10.0, 0.0, 0.0, 0.0);
		textBlock.TextWrapping = TextWrapping.NoWrap;
		stackPanel.Children.Add(textBlock);
		if (extra != null)
		{
			stackPanel.Children.Add(extra);
		}
		return stackPanel;
	}

	private static Border Pill(string text, string bg, string fg, string tip = null)
	{
		System.Windows.Controls.TextBlock textBlock = Txt(text, 12.0, fg);
		textBlock.FontWeight = FontWeights.SemiBold;
		textBlock.TextWrapping = TextWrapping.NoWrap;
		Border border = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(10.0, 3.0, 10.0, 4.0),
			Margin = new Thickness(0.0, 2.0, 6.0, 2.0),
			Child = textBlock,
			ToolTip = tip
		};
		Res(border, Border.BackgroundProperty, bg);
		return border;
	}

	private static System.Windows.Controls.Button Btn(string text, string icon, string style, Action click)
	{
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = text,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			MinHeight = 36.0,
			Padding = new Thickness(16.0, 7.0, 16.0, 7.0)
		};
		if (style != null)
		{
			button.SetResourceReference(FrameworkElement.StyleProperty, style);
		}
		if (icon != null)
		{
			Ui.SetIcon(button, icon);
		}
		button.Click += (object _, RoutedEventArgs __) =>
		{
			click();
		};
		return button;
	}

	private static System.Windows.Controls.Button SmallBtn(string text, string icon, Action click)
	{
		System.Windows.Controls.Button button = Btn(text, icon, null, click);
		button.MinHeight = 32.0;
		button.FontSize = 12.5;
		button.Padding = new Thickness(11.0, 5.0, 11.0, 5.0);
		button.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		return button;
	}

	private void OpenWindowsSettings(string page)
	{
		try
		{
			using (Process.Start(new ProcessStartInfo("ms-settings:" + page)
			{
				UseShellExecute = true
			}))
			{
			}
		}
		catch (Exception ex) when ((ex is Win32Exception || ex is InvalidOperationException) ? true : false)
		{
			Say(L("Không mở được trang này. Hãy nhấn Win + I để mở Cài đặt Windows.", "This page could not be opened. Press Win + I to open Windows Settings."), Caption, System.Windows.MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
	}

	private List<TweakLogic.Tweak> Selected()
	{
		return (from r in _rows
			where r.Cb.IsChecked == true
			select r.T).ToList();
	}

	private void Tick(IEnumerable<TweakLogic.Tweak> set)
	{
		HashSet<TweakLogic.Tweak> hashSet = set.ToHashSet();
		foreach (var row in _rows)
		{
			row.Cb.IsChecked = hashSet.Contains(row.T);
		}
	}

	private void UpdateCount()
	{
		_selCount.Text = L($"Đã chọn {Enumerable.Count(_rows, ((TweakLogic.Tweak T, CheckBox Cb, WrapPanel Tags) r) => r.Cb.IsChecked == true)}/{_rows.Count} mục", $"{Enumerable.Count(_rows, ((TweakLogic.Tweak T, CheckBox Cb, WrapPanel Tags) r) => r.Cb.IsChecked == true)} of {_rows.Count} selected");
	}

	public void Reload()
	{
		_store = TweakService.LoadStore();
		Refresh();
	}

	public void Reveal(string id)
	{
		(TweakLogic.Tweak T, CheckBox Cb, WrapPanel Tags) r = _rows.FirstOrDefault(((TweakLogic.Tweak T, CheckBox Cb, WrapPanel Tags) x) => x.T.Id == id);
		if (r.Cb == null)
		{
			return;
		}
		Dispatcher.BeginInvoke((Action)(() =>
		{
			DependencyObject parent = r.Cb.Parent;
			Grid row = parent as Grid;
			if (row != null)
			{
				row.BringIntoView();
				r.Cb.Focus();
				Res(row, Panel.BackgroundProperty, "AccentSoftBrush");
				DispatcherTimer t = new DispatcherTimer
				{
					Interval = TimeSpan.FromSeconds(2.5)
				};
				t.Tick += (object? _, EventArgs __) =>
				{
					t.Stop();
					row.ClearValue(Panel.BackgroundProperty);
				};
				t.Start();
			}
		}), DispatcherPriority.Loaded);
	}

	private void Refresh()
	{
		string text = ((TimeZoneInfo.Local.Id == "SE Asia Standard Time") ? L("Múi giờ: " + TimeZoneInfo.Local.DisplayName + " (đã đúng Việt Nam)", "Time zone: " + TimeZoneInfo.Local.DisplayName + " (already Vietnam)") : L("Múi giờ: " + TimeZoneInfo.Local.DisplayName + " — Việt Nam là (UTC+07:00) Bangkok, Hanoi, Jakarta; đổi trong Ngày và giờ (cần quyền quản trị, CA05 không tự đổi)", "Time zone: " + TimeZoneInfo.Local.DisplayName + " — Vietnam is (UTC+07:00) Bangkok, Hanoi, Jakarta; change it in Date & Time (needs admin rights, CA05 does not change it)"));
		_region.Text = text + "\n" + L("Ví dụ hiện tại: " + TweakPresets.FormatSample(Cur("sShortDate"), Cur("sShortTime"), Cur("sDecimal"), Cur("sThousand")), "Current example: " + TweakPresets.FormatSample(Cur("sShortDate"), Cur("sShortTime"), Cur("sDecimal"), Cur("sThousand"))) + "\n" + L("Sau bộ Việt Nam: " + TweakPresets.VietnamSample() + " · ngôn ngữ hiển thị và bàn phím giữ nguyên", "After the Vietnam preset: " + TweakPresets.VietnamSample() + " · display language and keyboard unchanged");
		try
		{
			_power.Text = TweakService.PowerPreview();
		}
		catch (Exception ex)
		{
			Diag.Silent("Tweaks.PowerPreview", ex);
			_power.Text = L("Không đọc được gói nguồn.", "Could not read the power plan.");
		}
		try
		{
			_system.Text = TweakService.SystemLine();
		}
		catch (Exception ex2)
		{
			Diag.Silent("Tweaks.SystemLine", ex2);
			_system.Text = "";
		}
		int num = 0;
		bool flag = false;
		foreach (var (tweak, _, wrapPanel) in _rows)
		{
			wrapPanel.Children.Clear();
			if (TweakService.SlowPending(tweak))
			{
				flag = true;
				wrapPanel.Children.Add(Pill(L("Đang đọc…", "Reading…"), "NaBgBrush", "TextMutedBrush", L("Đang đọc trạng thái tính năng Windows (DISM)", "Reading the Windows feature state (DISM)")));
			}
			else if (TweakLogic.IsUnavailable(tweak, _reg))
			{
				wrapPanel.Children.Add(Pill(L("Không có trên máy này", "Not on this PC"), "NaBgBrush", "TextMutedBrush", L("Không có trên bản Windows này", "Not available on this Windows")));
			}
			else if (TweakLogic.IsManaged(tweak, _reg))
			{
				wrapPanel.Children.Add(Pill(L("Bị quản lý", "Managed"), "WarnBgBrush", "WarnBrush", L("Bị chính sách quản lý (Group Policy/MDM)", "Managed by policy (Group Policy/MDM)")));
			}
			else if (TweakLogic.IsApplied(tweak, _reg))
			{
				num++;
				wrapPanel.Children.Add(Pill(L("Đang bật", "On"), "OkBgBrush", "OkBrush"));
			}
			else
			{
				wrapPanel.Children.Add(Pill(L("Chưa áp dụng", "Not applied"), "NaBgBrush", "TextMutedBrush"));
			}
			if (!TweakLogic.BuildOk(tweak))
			{
				wrapPanel.Children.Add(Pill(L("Không hỗ trợ", "Unsupported"), "WarnBgBrush", "WarnBrush", TweakLogic.BuildReason(tweak)));
			}
			if (tweak.NeedsAdmin && !_admin)
			{
				wrapPanel.Children.Add(Pill(L("Cần Administrator", "Needs Administrator"), "WarnBgBrush", "WarnBrush"));
			}
			if (_store.ContainsKey(tweak.Id))
			{
				wrapPanel.Children.Add(Pill(L("Có bản sao lưu", "Backup saved"), "AccentSoftBrush", "AccentDarkBrush", L("Có bản sao lưu để hoàn tác", "Backup saved for undo")));
			}
		}
		_appliedChip.Text = L($"Đang bật {num}/{_rows.Count} mục", $"{num} of {_rows.Count} items on");
		UpdateCount();
		if (flag)
		{
			WarmAsync();
		}
		string Cur(string name)
		{
			try
			{
				TweakLogic.Snapshot snapshot = _reg.Read(new TweakLogic.RegRef(TweakLogic.Hive.HKCU, "Control Panel\\International", name));
				return ((object)snapshot != null && snapshot.Exists && snapshot.Kind == TweakLogic.Kind.String) ? snapshot.Value : null;
			}
			catch
			{
				return null;
			}
		}
	}

	private async Task WarmAsync()
	{
		if (_warming)
		{
			return;
		}
		_warming = true;
		try
		{
			await Task.Run(() =>
			{
				TweakService.WarmSlow((from r in _rows
					select r.T into t
					where t.Slow
					select t).ToList());
			});
		}
		catch (Exception ex)
		{
			Diag.Silent("Tweaks.WarmSlow", ex);
		}
		finally
		{
			_warming = false;
		}
		if (!_rows.Any(((TweakLogic.Tweak T, CheckBox Cb, WrapPanel Tags) r) => TweakService.SlowPending(r.T)))
		{
			Refresh();
		}
	}

	private System.Windows.MessageBoxResult Say(string text, string caption, System.Windows.MessageBoxButton b, MessageBoxImage i)
	{
		return AppDialog.Show(Host, text, caption, b, i);
	}

	private bool EnsureSelection(List<TweakLogic.Tweak> sel)
	{
		if (sel.Count > 0)
		{
			return true;
		}
		Say(L("Hãy tích chọn ít nhất 1 mục.", "Tick at least one item."), Caption, System.Windows.MessageBoxButton.OK, MessageBoxImage.Asterisk);
		return false;
	}

	private async void Preview()
	{
		List<TweakLogic.Tweak> sel = Selected();
		if (EnsureSelection(sel))
		{
			Say(await OffUi(() => TweakLogic.PreviewText(sel, SlowReg(), _admin), sel), L("Xem trước (chưa ghi gì)", "Preview (nothing written)"), System.Windows.MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
	}

	private async Task<T> OffUi<T>(Func<T> f, IEnumerable<TweakLogic.Tweak> sel)
	{
		if (!sel.Any((TweakLogic.Tweak t) => t.Slow))
		{
			return f();
		}
		IsEnabled = false;
		Cursor old = Cursor;
		Cursor = Cursors.Wait;
		try
		{
			return await Task.Run(f);
		}
		finally
		{
			IsEnabled = true;
			Cursor = old;
		}
	}

	private void RunPreset(TweakPresets.Preset p)
	{
		_store = TweakService.LoadStore();
		List<TweakLogic.Tweak> list = TweakPresets.Resolve(p, _store);
		Tick(list);
		if (list.Count == 0)
		{
			Say(TweakPresets.UndoPreviewText(list, _reg, _store, _admin), Caption, System.Windows.MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
		else
		{
			Run(list, TweakPresets.IsUndo(p), TweakPresets.PresetName(p));
		}
	}

	private async void Run(List<TweakLogic.Tweak> sel, bool undo, string presetName = null)
	{
		if (!EnsureSelection(sel))
		{
			return;
		}
		_store = TweakService.LoadStore();
		TweakLogic.Store previewStore = _store;
		string text = await OffUi(() => (!undo) ? TweakLogic.PreviewText(sel, SlowReg(), _admin) : TweakPresets.UndoPreviewText(sel, SlowReg(), previewStore, _admin), sel);
		int count = sel.Count;
		string text2;
		if (presetName != null)
		{
			text2 = (undo ? L($"Bộ \"{presetName}\": hoàn tác {count} mục về giá trị gốc đã lưu?\n\n", (count == 1) ? ("Preset \"" + presetName + "\": undo 1 item back to the saved original value?\n\n") : $"Preset \"{presetName}\": undo {count} items back to the saved original values?\n\n") : L($"Bộ \"{presetName}\": áp dụng {count} mục sau?\n\n", (count == 1) ? ("Preset \"" + presetName + "\": apply this item?\n\n") : $"Preset \"{presetName}\": apply these {count} items?\n\n")) + text;
		}
		else
		{
			text2 = (undo ? (L($"Hoàn tác {count} mục về giá trị gốc đã lưu?\n\n", (count == 1) ? "Undo 1 item back to the saved original value?\n\n" : $"Undo {count} items back to the saved original values?\n\n") + text) : (L($"Áp dụng {count} mục sau?\n\n", (count == 1) ? "Apply this item?\n\n" : $"Apply these {count} items?\n\n") + text));
		}
		if (Say(text2, Caption, System.Windows.MessageBoxButton.YesNo, MessageBoxImage.Question) == System.Windows.MessageBoxResult.Yes)
		{
			_store = TweakService.LoadStore();
			try
			{
				TweakService.SaveStore(_store);
			}
			catch (Exception ex)
			{
				Say(L("Không ghi được tệp sao lưu giá trị gốc, chưa thay đổi gì: " + Diag.UserReason(ex), "Could not write the original-value backup file; nothing was changed: " + Diag.UserReason(ex)), Caption, System.Windows.MessageBoxButton.OK, MessageBoxImage.Hand);
				return;
			}
			TweakLogic.Store store = _store;
			List<string> list = (await OffUi(() => TweakPresets.Run(sel, undo, SlowReg(), store, _admin, TweakService.SaveStore), sel)).Select(((TweakLogic.Tweak T, TweakLogic.Outcome Outcome, string Detail) r) => TweakLogic.OutcomeLabel(r.Outcome) + " — " + TweakLogic.Name(r.T) + (string.IsNullOrWhiteSpace(r.Detail) ? "" : (" (" + r.Detail + ")"))).ToList();
			string text3 = null;
			try
			{
				TweakService.SaveStore(_store);
			}
			catch (Exception ex2)
			{
				text3 = ex2.Message;
				Diag.Log("Tweaks", "Error", "Không lưu được bản sao lưu tinh chỉnh: " + Diag.Reason(ex2), ex2);
			}
			if (sel.Any((TweakLogic.Tweak t) => t.Group == TweakLogic.Group.Region))
			{
				TweakService.BroadcastIntlChanged();
			}
			if (text3 != null)
			{
				list.Add(L("⚠ Không lưu được bản sao lưu giá trị gốc: " + text3, "⚠ Could not save the original-value backup: " + text3));
			}
			Refresh();
			Say(string.Join("\n", list), undo ? L("Kết quả hoàn tác", "Undo result") : L("Kết quả áp dụng", "Apply result"), System.Windows.MessageBoxButton.OK, (text3 == null) ? MessageBoxImage.Asterisk : MessageBoxImage.Exclamation);
		}
	}
}
