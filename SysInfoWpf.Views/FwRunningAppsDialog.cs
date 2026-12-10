using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Ai;
using SysInfoWpf.Services.AiSearch;

namespace SysInfoWpf.Views;

internal sealed class FwRunningAppsDialog : Window
{
	private readonly List<(CheckBox Cb, FirewallBlockerService.RunningApp App, Border Row)> _rows = new List<(CheckBox, FirewallBlockerService.RunningApp, Border)>();

	private readonly TextBlock _count;

	private readonly CheckBox _deep;

	private readonly AiListAssist<(CheckBox Cb, FirewallBlockerService.RunningApp App, Border Row)> _ai = new AiListAssist<(CheckBox, FirewallBlockerService.RunningApp, Border)>("fw.running", ((CheckBox Cb, FirewallBlockerService.RunningApp App, Border Row) r) => r.App.ExePath ?? r.App.Name, ((CheckBox Cb, FirewallBlockerService.RunningApp App, Border Row) r) => SemanticRank.Text(r.App.Name, Path.GetFileNameWithoutExtension(r.App.ExePath ?? "")));

	private string _q = "";

	public List<FirewallBlockerService.RunningApp> SelectedApps { get; private set; } = new List<FirewallBlockerService.RunningApp>();

	public bool DeepBlock { get; private set; }

	public FwRunningAppsDialog(Window owner, List<FirewallBlockerService.RunningApp> apps)
	{
		bool dark = ThemeManager.IsDark;
		Brush background = B(dark ? "#1E1E2A" : "#FFFFFF");
		Brush brush = B(dark ? "#262633" : "#F4F5F7");
		Brush rowHover = B(dark ? "#2F2F3D" : "#ECEEF2");
		Brush brush2 = B(dark ? "#ECECEC" : "#1A1A1A");
		Brush foreground = B(dark ? "#9AA0AA" : "#6B7280");
		Brush brush3 = B(dark ? "#3B82F6" : "#2563EB");
		Brush foreground2 = B("#E0803A");
		Owner = owner;
		Title = "Quét ứng dụng đang chạy — chọn để chặn mạng";
		Width = 680.0;
		Height = 600.0;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		Background = background;
		ShowInTaskbar = false;
		SnapsToDevicePixels = true;
		Grid grid = new Grid
		{
			Margin = new Thickness(16.0)
		};
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		TextBlock element = new TextBlock
		{
			Text = "Chọn các ứng dụng đang chạy để CHẶN truy cập mạng. Tiến trình hệ thống (Windows) được đánh dấu — cân nhắc trước khi chặn.",
			Foreground = foreground,
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			Margin = new Thickness(2.0, 0.0, 2.0, 10.0)
		};
		Grid.SetRow(element, 0);
		grid.Children.Add(element);
		Grid grid2 = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		TextBox search = new TextBox
		{
			Padding = new Thickness(8.0, 6.0, 8.0, 6.0),
			FontSize = 13.0,
			Background = brush,
			Foreground = brush2,
			BorderBrush = B(dark ? "#3A3A4A" : "#D1D5DB"),
			BorderThickness = new Thickness(1.0),
			VerticalContentAlignment = VerticalAlignment.Center
		};
		search.TextChanged += (object _, TextChangedEventArgs __) =>
		{
			ApplyFilter(search.Text);
		};
		Grid.SetColumn(search, 0);
		grid2.Children.Add(search);
		Button button = MakeButton("Chọn app người dùng", brush, brush2, B(dark ? "#3A3A4A" : "#D1D5DB"));
		button.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		button.Click += (object _, RoutedEventArgs __) =>
		{
			foreach (var row2 in _rows)
			{
				if (!row2.App.System && row2.Row.Visibility == Visibility.Visible)
				{
					row2.Cb.IsChecked = true;
				}
			}
		};
		Grid.SetColumn(button, 1);
		grid2.Children.Add(button);
		Button button2 = MakeButton("Bỏ chọn", brush, brush2, B(dark ? "#3A3A4A" : "#D1D5DB"));
		button2.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		button2.Click += (object _, RoutedEventArgs __) =>
		{
			foreach (var row3 in _rows)
			{
				row3.Cb.IsChecked = false;
			}
		};
		Grid.SetColumn(button2, 2);
		grid2.Children.Add(button2);
		Grid.SetRow(grid2, 1);
		grid.Children.Add(grid2);
		StackPanel stackPanel = new StackPanel();
		foreach (FirewallBlockerService.RunningApp app in apps)
		{
			DockPanel dockPanel = new DockPanel();
			CheckBox cb = new CheckBox
			{
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(10.0, 0.0, 10.0, 0.0)
			};
			StackPanel stackPanel2 = new StackPanel
			{
				Orientation = Orientation.Vertical
			};
			WrapPanel wrapPanel = new WrapPanel
			{
				Children = { (UIElement)new TextBlock
				{
					Text = app.Name,
					Foreground = brush2,
					FontSize = 13.5,
					FontWeight = FontWeights.SemiBold,
					TextTrimming = TextTrimming.CharacterEllipsis
				} }
			};
			if (app.Count > 1)
			{
				wrapPanel.Children.Add(new TextBlock
				{
					Text = "  ×" + app.Count,
					Foreground = foreground,
					FontSize = 12.0,
					VerticalAlignment = VerticalAlignment.Center
				});
			}
			if (app.System)
			{
				wrapPanel.Children.Add(new TextBlock
				{
					Text = "  [hệ thống]",
					Foreground = foreground2,
					FontSize = 11.5,
					VerticalAlignment = VerticalAlignment.Center
				});
			}
			stackPanel2.Children.Add(wrapPanel);
			stackPanel2.Children.Add(new TextBlock
			{
				Text = app.ExePath,
				Foreground = foreground,
				FontSize = 11.5,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
			dockPanel.Children.Add(cb);
			dockPanel.Children.Add(stackPanel2);
			Border row = new Border
			{
				Child = dockPanel,
				Padding = new Thickness(6.0, 7.0, 6.0, 7.0),
				CornerRadius = new CornerRadius(6.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 3.0),
				Background = Brushes.Transparent
			};
			row.MouseLeftButtonUp += (object _, MouseButtonEventArgs __) =>
			{
				cb.IsChecked = cb.IsChecked != true;
			};
			row.MouseEnter += (object _, MouseEventArgs __) =>
			{
				if (cb.IsChecked != true)
				{
					row.Background = rowHover;
				}
			};
			row.MouseLeave += (object _, MouseEventArgs __) =>
			{
				if (cb.IsChecked != true)
				{
					row.Background = Brushes.Transparent;
				}
			};
			cb.Checked += (object _, RoutedEventArgs __) =>
			{
				row.Background = B(dark ? "#2A3550" : "#DCE7FF");
			};
			cb.Unchecked += (object _, RoutedEventArgs __) =>
			{
				row.Background = Brushes.Transparent;
			};
			stackPanel.Children.Add(row);
			_rows.Add((cb, app, row));
		}
		ScrollViewer element2 = new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Background = brush,
			Padding = new Thickness(6.0),
			BorderBrush = B(dark ? "#3A3A4A" : "#E5E7EB"),
			BorderThickness = new Thickness(1.0)
		};
		Grid.SetRow(element2, 2);
		grid.Children.Add(element2);
		Grid grid3 = new Grid
		{
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Vertical,
			VerticalAlignment = VerticalAlignment.Center
		};
		CheckBox checkBox = new CheckBox
		{
			Content = "Chặn sâu — chặn CẢ thư mục cài đặt (mọi .exe, gồm thư mục con)",
			Foreground = brush2,
			FontSize = 13.0,
			FontWeight = FontWeights.SemiBold
		};
		stackPanel3.Children.Add(checkBox);
		stackPanel3.Children.Add(new TextBlock
		{
			Text = (LanguageManager.IsEnglish ? "Block network access for all executables in the installation folder." : "Chặn truy cập mạng cho mọi tệp thực thi trong thư mục cài đặt."),
			Foreground = foreground,
			FontSize = 11.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 2.0, 12.0, 0.0)
		});
		_count = new TextBlock
		{
			Text = "",
			Foreground = foreground,
			FontSize = 11.5,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		stackPanel3.Children.Add(_count);
		Grid.SetColumn(stackPanel3, 0);
		grid3.Children.Add(stackPanel3);
		Button button3 = MakeButton("Hủy", brush, brush2, B(dark ? "#3A3A4A" : "#D1D5DB"));
		button3.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		button3.MinWidth = 90.0;
		button3.Click += (object _, RoutedEventArgs __) =>
		{
			DialogResult = false;
			Close();
		};
		Grid.SetColumn(button3, 1);
		grid3.Children.Add(button3);
		Button button4 = MakeButton("Chặn đã chọn", brush3, Brushes.White, brush3);
		button4.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		button4.MinWidth = 140.0;
		button4.FontWeight = FontWeights.SemiBold;
		button4.Click += (object _, RoutedEventArgs __) =>
		{
			Confirm();
		};
		Grid.SetColumn(button4, 2);
		grid3.Children.Add(button4);
		Grid.SetRow(grid3, 3);
		grid.Children.Add(grid3);
		Content = grid;
		_deep = checkBox;
		UpdateCount();
		foreach (var row4 in _rows)
		{
			row4.Cb.Checked += (object _, RoutedEventArgs __) =>
			{
				UpdateCount();
			};
			row4.Cb.Unchecked += (object _, RoutedEventArgs __) =>
			{
				UpdateCount();
			};
		}
	}

	private void UpdateCount()
	{
		int num = Enumerable.Count(_rows, ((CheckBox Cb, FirewallBlockerService.RunningApp App, Border Row) r) => r.Cb.IsChecked == true);
		_count.Text = ((num == 0) ? "Chưa chọn ứng dụng nào." : ("Đã chọn " + num + " ứng dụng."));
	}

	private void ApplyFilter(string q)
	{
		_q = (q = (q ?? "").Trim());
		AiPanelFilter.Apply(_rows, ((CheckBox Cb, FirewallBlockerService.RunningApp App, Border Row) r) => r.Row, _ai, ((CheckBox Cb, FirewallBlockerService.RunningApp App, Border Row) r) => q.Length == 0 || r.App.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 || r.App.ExePath.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0, q, () =>
		{
			if (_q == q)
			{
				ApplyFilter(q);
			}
		});
	}

	private void Confirm()
	{
		SelectedApps = (from r in _rows
			where r.Cb.IsChecked == true
			select r.App).ToList();
		DeepBlock = _deep.IsChecked == true;
		if (SelectedApps.Count == 0)
		{
			AppDialog.Show(this, "Hãy tích chọn ít nhất 1 ứng dụng.", Title, MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		DialogResult = true;
		Close();
	}

	private static Button MakeButton(string text, Brush bg, Brush fg, Brush border)
	{
		return new Button
		{
			Content = text,
			Background = bg,
			Foreground = fg,
			BorderBrush = border,
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(12.0, 6.0, 12.0, 6.0),
			FontSize = 13.0,
			Cursor = Cursors.Hand
		};
	}

	private static SolidColorBrush B(string hex)
	{
		return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
	}
}
