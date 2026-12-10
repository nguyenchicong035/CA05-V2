using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class TrayItemPopup : Window
{
	private readonly StackPanel _body = new StackPanel();

	private readonly TrayMetric _m;

	private static bool En => LanguageManager.IsEnglish;

	private static string L(string vi, string en)
	{
		if (!En)
		{
			return vi;
		}
		return en;
	}

	public static void Open(Window owner, TrayMetric m, string iconKey, string title)
	{
		TrayItemPopup trayItemPopup = new TrayItemPopup(m, iconKey, title);
		trayItemPopup.Owner = owner;
		trayItemPopup.ShowDialog();
	}

	private TrayItemPopup(TrayMetric m, string iconKey, string title)
	{
		_m = m;
		Title = title;
		Width = 440.0;
		SizeToContent = SizeToContent.Height;
		ResizeMode = ResizeMode.NoResize;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		ShowInTaskbar = false;
		SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		PreviewKeyDown += (object s, KeyEventArgs e) =>
		{
			if (e.Key == Key.Escape)
			{
				Close();
			}
		};
		DialogSizing.ClampMaxSize(this);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(20.0, 16.0, 20.0, 16.0)
		};
		DockPanel dockPanel = new DockPanel();
		Border border = new Border
		{
			Width = 40.0,
			Height = 40.0,
			CornerRadius = new CornerRadius(10.0),
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Child = new Image
			{
				Width = 22.0,
				Height = 22.0,
				Source = Icons.Get(iconKey)
			}
		};
		border.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
		TextBlock textBlock = new TextBlock
		{
			Text = title,
			FontSize = 17.0,
			FontWeight = FontWeights.Bold,
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		DockPanel.SetDock(border, Dock.Left);
		dockPanel.Children.Add(border);
		dockPanel.Children.Add(textBlock);
		stackPanel.Children.Add(dockPanel);
		TextBlock textBlock2 = Muted(L("Đổi là áp dụng ngay trên thanh tác vụ.", "Changes apply immediately on the taskbar."));
		textBlock2.Margin = new Thickness(0.0, 6.0, 0.0, 10.0);
		stackPanel.Children.Add(textBlock2);
		stackPanel.Children.Add(_body);
		Button button = new Button
		{
			Content = L("Xong", "Done"),
			Padding = new Thickness(24.0, 7.0, 24.0, 7.0),
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 16.0, 0.0, 0.0),
			IsDefault = true
		};
		if (Application.Current?.TryFindResource("PrimaryButton") is Style style)
		{
			button.Style = style;
		}
		button.Click += (object s, RoutedEventArgs e) =>
		{
			Close();
		};
		stackPanel.Children.Add(button);
		Content = stackPanel;
		Build();
	}

	private void Build()
	{
		_body.Children.Clear();
		if (_m == TrayMetric.BatteryPercent)
		{
			Combo(L("Kích cỡ pin", "Battery size"), L("Mặc định 14. Lăn chuột trên khối pin cũng đổi được.", "Default 14. Scrolling over the battery also works."), new object[8] { 12, 14, 16, 18, 20, 24, 28, 32 }, AppSettings.BatteryWidgetSize, (object v) => ((int)v != 14) ? v.ToString() : (v?.ToString() + L("  (mặc định)", "  (default)")), (object v) =>
			{
				AppSettings.BatteryWidgetSize = (int)v;
			});
			Combo(L("Kiểu hiển thị", "Display style"), "", new object[2]
			{
				TrayBatteryStyle.Windows,
				TrayBatteryStyle.Block
			}, AppSettings.TrayBatteryStyle, (object v) => ((TrayBatteryStyle)v != TrayBatteryStyle.Windows) ? L("Khối màu số to (trong khay)", "Colour block, big number (in the tray)") : L("Pin + % như Windows 11 (trên thanh tác vụ)", "Windows 11 battery + % (on the taskbar)"), (object v) =>
			{
				AppSettings.TrayBatteryStyle = (TrayBatteryStyle)v;
			});
			AddButton(L("Mở trang Tiết kiệm pin & Bảo vệ pin trong Công cụ...", "Open Battery Saver & Protection in Tools..."), () =>
			{
				Close();
				ToolsWindow.ShowSingle(Owner, "Saver");
			});
			return;
		}
		if (_m == TrayMetric.NetTotal)
		{
			Combo(L("Cỡ chữ", "Text size"), L("Mặc định 12. Lăn chuột trên khối mạng cũng đổi được.", "Default 12. Scrolling over the block also works."), new object[8] { 9, 10, 11, 12, 13, 14, 16, 18 }, AppSettings.NetWidgetSize, (object v) => ((int)v != 12) ? v.ToString() : (v?.ToString() + L("  (mặc định)", "  (default)")), (object v) =>
			{
				AppSettings.NetWidgetSize = (int)v;
			});
			Combo(L("Đơn vị", "Unit"), L("Mbps như nhà mạng công bố (100 Mbps ≈ 12,5 MB/s).", "Mbps as ISPs advertise (100 Mbps ≈ 12.5 MB/s)."), new object[2] { true, false }, AppSettings.TraySpeedBits, (object v) => (!(bool)v) ? L("KB/s · MB/s (byte)", "KB/s · MB/s (bytes)") : L("Kb/s · Mb/s (bit)", "Kb/s · Mb/s (bits)"), (object v) =>
			{
				AppSettings.TraySpeedBits = (bool)v;
			});
			return;
		}
		if (_m == TrayMetric.LunarDate)
		{
			LunarDate today = VietLunarCalendar.ToLunar(DateTime.Today);
			bool en = En;
			Combo(L("Hiển thị trên thanh tác vụ", "Shown on the taskbar"), L("2 dòng như đồng hồ Windows; mùng 1, Rằm và ngày lễ có màu nổi bật; tháng nhuận ghi \"n\" (VD 7/4n). Rê chuột xem Can Chi, tiết khí, ngày lễ.", "Two lines like the Windows clock; the 1st, the 15th and holidays are highlighted; leap months end in \"n\" (e.g. 7/4n). Hover to see the stem-branch names, solar term and holidays."), new object[4]
			{
				LunarTrayFormat.DayMonthYearName,
				LunarTrayFormat.DayMonthYearNumber,
				LunarTrayFormat.DayMonth,
				LunarTrayFormat.DayOnly
			}, AppSettings.TrayLunarFormat, (object v) =>
			{
				LunarTrayFormat lunarTrayFormat = (LunarTrayFormat)v;
				string text = VietLunarCalendar.TrayOneLine(today, lunarTrayFormat, en);
				return lunarTrayFormat switch
				{
					LunarTrayFormat.DayMonthYearName => L("Ngày / tháng + năm Can Chi (" + text + ") - mặc định", "Day / month + year name (" + text + ") - default"), 
					LunarTrayFormat.DayMonthYearNumber => L("Ngày / tháng / năm số (" + text + ")", "Day / month / year (" + text + ")"), 
					LunarTrayFormat.DayMonth => L("Ngày / tháng (" + text + ")", "Day / month (" + text + ")"), 
					_ => L("Chỉ ngày (" + text + ")", "Day only (" + text + ")"), 
				};
			}, (object v) =>
			{
				AppSettings.TrayLunarFormat = (LunarTrayFormat)v;
			});
			Combo(L("Cỡ chữ", "Text size"), L("Dùng chung với tốc độ mạng và các ô thông số. Lăn chuột trên ô cũng đổi được.", "Shared with network speed and the other cells. Scrolling over the cell also works."), new object[8] { 9, 10, 11, 12, 13, 14, 16, 18 }, AppSettings.NetWidgetSize, (object v) => ((int)v != 12) ? v.ToString() : (v?.ToString() + L("  (mặc định)", "  (default)")), (object v) =>
			{
				AppSettings.NetWidgetSize = (int)v;
			});
			AddButton(L("Xem lịch âm tháng này...", "Open this month's lunar calendar..."), () =>
			{
				LunarCalendarWindow.ShowFor(this);
			});
			return;
		}
		int slot = FindSlot();
		if (slot < 0)
		{
			_body.Children.Add(Muted(L("Hãy gạt bật mục này trước, sau đó mở lại để chỉnh.", "Turn this item on first, then open its settings again.")));
		}
		else
		{
			TrayIconSlot trayIcon = AppSettings.GetTrayIcon(slot);
			Combo(L("Kiểu icon", "Icon style"), L("Ô màu + số to dễ đọc nhất ở cỡ nhỏ.", "Colour tile + big number is the easiest to read when small."), new object[5]
			{
				TrayIconKind.Tile,
				TrayIconKind.Bar,
				TrayIconKind.Gauge,
				TrayIconKind.Text1,
				TrayIconKind.Graph
			}, trayIcon.Kind, (object v) => KindName((TrayIconKind)v), (object v) =>
			{
				TrayIconSlot trayIcon2 = AppSettings.GetTrayIcon(slot);
				trayIcon2.Kind = (TrayIconKind)v;
				trayIcon2.Normalize();
				AppSettings.SetTrayIcon(slot, trayIcon2);
			});
		}
		Combo(L("Cỡ số trên icon", "Number size"), L("Áp cho mọi icon trong khay.", "Applies to every tray icon."), new object[3]
		{
			TrayTextSize.Normal,
			TrayTextSize.Large,
			TrayTextSize.Max
		}, AppSettings.TrayTextSize, (object v) =>
		{
			string result = (((TrayTextSize)v != TrayTextSize.Max) ? (((TrayTextSize)v != TrayTextSize.Large) ? L("Thường", "Normal") : L("Lớn", "Large")) : L("Rất lớn (mặc định)", "Maximum (default)"));
			return result;
		}, (object v) =>
		{
			AppSettings.TrayTextSize = (TrayTextSize)v;
		});
		Combo(L("Màu số", "Number colour"), L("Áp cho mọi icon trong khay.", "Applies to every tray icon."), new object[2]
		{
			TrayColorMode.Threshold,
			TrayColorMode.Fixed
		}, AppSettings.TrayColorMode, (object v) => ((TrayColorMode)v != TrayColorMode.Threshold) ? L("Một màu cố định", "One fixed colour") : L("Tự đổi theo mức (xanh / cam / đỏ)", "By level (green / orange / red)"), (object v) =>
		{
			AppSettings.TrayColorMode = (TrayColorMode)v;
		});
	}

	private int FindSlot()
	{
		for (int i = 0; i < 6; i++)
		{
			TrayIconSlot trayIcon = AppSettings.GetTrayIcon(i);
			if (trayIcon.Enabled && trayIcon.Kind != TrayIconKind.Battery && trayIcon.Uses(_m))
			{
				return i;
			}
		}
		return -1;
	}

	private static string KindName(TrayIconKind k)
	{
		return k switch
		{
			TrayIconKind.Tile => L("Ô màu + số to (dễ đọc nhất)", "Colour tile + big number (easiest)"), 
			TrayIconKind.Bar => L("Số + thanh mức", "Number + level bar"), 
			TrayIconKind.Gauge => L("Vòng tròn (đồng hồ đo)", "Ring gauge"), 
			TrayIconKind.Text1 => L("Chỉ chữ số (nền trong suốt)", "Number only (transparent)"), 
			TrayIconKind.Graph => L("Biểu đồ như Task Manager", "Graph like Task Manager"), 
			_ => k.ToString(), 
		};
	}

	private TextBlock Muted(string t)
	{
		TextBlock textBlock = new TextBlock();
		textBlock.Text = t;
		textBlock.FontSize = 12.0;
		textBlock.TextWrapping = TextWrapping.Wrap;
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		return textBlock;
	}

	private void Combo(string label, string hint, object[] values, object current, Func<object, string> text, Action<object> apply)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = label,
			FontSize = 13.5,
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		_body.Children.Add(textBlock);
		ComboBox cb = new ComboBox
		{
			MinWidth = 260.0,
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		foreach (object obj in values)
		{
			ComboBoxItem comboBoxItem = new ComboBoxItem
			{
				Content = text(obj),
				Tag = obj
			};
			cb.Items.Add(comboBoxItem);
			if (object.Equals(obj, current))
			{
				cb.SelectedItem = comboBoxItem;
			}
		}
		cb.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			if (cb.SelectedItem is ComboBoxItem comboBoxItem2)
			{
				try
				{
					apply(comboBoxItem2.Tag);
				}
				catch (Exception ex)
				{
					Diag.Silent("TrayItemPopup.Apply", ex);
				}
			}
		};
		_body.Children.Add(cb);
		if (!string.IsNullOrEmpty(hint))
		{
			TextBlock textBlock2 = Muted(hint);
			textBlock2.Margin = new Thickness(0.0, 3.0, 0.0, 0.0);
			_body.Children.Add(textBlock2);
		}
	}

	private void AddButton(string text, Action act)
	{
		Button button = new Button
		{
			Content = text,
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Left
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				act();
			}
			catch (Exception ex)
			{
				Diag.Silent("TrayItemPopup.Action", ex);
			}
		};
		_body.Children.Add(button);
	}
}
