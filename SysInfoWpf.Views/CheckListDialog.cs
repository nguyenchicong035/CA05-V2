using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Ai;

namespace SysInfoWpf.Views;

internal sealed class CheckListDialog : Window
{
	private readonly List<(CheckBox Cb, Border Row, string Hay)> _rows = new List<(CheckBox, Border, string)>();

	private readonly List<CheckBox> _optionBoxes = new List<CheckBox>();

	private readonly AiListAssist<(CheckBox Cb, Border Row, string Hay)> _ai = new AiListAssist<(CheckBox, Border, string)>("checklist", ((CheckBox Cb, Border Row, string Hay) r) => r.Hay, ((CheckBox Cb, Border Row, string Hay) r) => r.Hay);

	private string _q = "";

	public List<int> SelectedIndices { get; private set; } = new List<int>();

	public List<bool> OptionValues => _optionBoxes.Select((CheckBox c) => c.IsChecked == true).ToList();

	public CheckListDialog(Window owner, string title, string header, IList<(string Title, string Sub)> items, string okLabel, bool preCheckAll = false, IList<(string Label, Func<int, bool> Match)> quickPicks = null, IList<(string Label, bool Checked, string Tip)> options = null)
	{
		bool dark = ThemeManager.IsDark;
		Brush background = B(dark ? "#1E1E2A" : "#FFFFFF");
		Brush brush = B(dark ? "#262633" : "#F4F5F7");
		Brush hover = B(dark ? "#2F2F3D" : "#ECEEF2");
		Brush brush2 = B(dark ? "#ECECEC" : "#1A1A1A");
		Brush foreground = B(dark ? "#9AA0AA" : "#6B7280");
		Brush brush3 = B(dark ? "#3B82F6" : "#2563EB");
		Owner = owner;
		Title = title;
		Width = 680.0;
		Height = 600.0;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		Background = background;
		ShowInTaskbar = false;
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
			Text = header,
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
			Filter(search.Text);
		};
		Grid.SetColumn(search, 0);
		grid2.Children.Add(search);
		Button button = Btn("Chọn tất cả", brush, brush2, B(dark ? "#3A3A4A" : "#D1D5DB"));
		button.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		button.Click += (object _, RoutedEventArgs __) =>
		{
			foreach (var row2 in _rows)
			{
				if (row2.Row.Visibility == Visibility.Visible)
				{
					row2.Cb.IsChecked = true;
				}
			}
		};
		Grid.SetColumn(button, 1);
		grid2.Children.Add(button);
		Button button2 = Btn("Bỏ chọn", brush, brush2, B(dark ? "#3A3A4A" : "#D1D5DB"));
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
		StackPanel stackPanel = new StackPanel
		{
			Children = { (UIElement)grid2 }
		};
		if (quickPicks != null && quickPicks.Count > 0)
		{
			WrapPanel wrapPanel = new WrapPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
			};
			wrapPanel.Children.Add(new TextBlock
			{
				Text = (LanguageManager.IsEnglish ? "Quick select:" : "Chọn nhanh:"),
				Foreground = foreground,
				FontSize = 12.5,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(2.0, 0.0, 8.0, 4.0)
			});
			foreach (var quickPick in quickPicks)
			{
				Button button3 = Btn(quickPick.Label, brush, brush2, B(dark ? "#3A3A4A" : "#D1D5DB"));
				button3.Margin = new Thickness(0.0, 0.0, 6.0, 4.0);
				button3.Padding = new Thickness(10.0, 4.0, 10.0, 4.0);
				Func<int, bool> match = quickPick.Match;
				button3.Click += (object _, RoutedEventArgs __) =>
				{
					for (int i = 0; i < _rows.Count; i++)
					{
						if (match(i))
						{
							_rows[i].Cb.IsChecked = true;
						}
					}
				};
				wrapPanel.Children.Add(button3);
			}
			stackPanel.Children.Add(wrapPanel);
		}
		Grid.SetRow(stackPanel, 1);
		grid.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel();
		for (int num = 0; num < items.Count; num++)
		{
			(string, string) tuple = items[num];
			DockPanel dockPanel = new DockPanel();
			CheckBox cb = new CheckBox
			{
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(10.0, 0.0, 10.0, 0.0)
			};
			StackPanel stackPanel3 = new StackPanel
			{
				Children = { (UIElement)new TextBlock
				{
					Text = tuple.Item1,
					Foreground = brush2,
					FontSize = 13.5,
					FontWeight = FontWeights.SemiBold,
					TextTrimming = TextTrimming.CharacterEllipsis
				} }
			};
			if (!string.IsNullOrEmpty(tuple.Item2))
			{
				stackPanel3.Children.Add(new TextBlock
				{
					Text = tuple.Item2,
					Foreground = foreground,
					FontSize = 11.5,
					TextTrimming = TextTrimming.CharacterEllipsis
				});
			}
			dockPanel.Children.Add(cb);
			dockPanel.Children.Add(stackPanel3);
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
					row.Background = hover;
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
			stackPanel2.Children.Add(row);
			cb.IsChecked = preCheckAll;
			_rows.Add((cb, row, (tuple.Item1 + " " + tuple.Item2).ToLowerInvariant()));
		}
		ScrollViewer element2 = new ScrollViewer
		{
			Content = stackPanel2,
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
		if (options != null && options.Count > 0)
		{
			WrapPanel wrapPanel2 = new WrapPanel
			{
				VerticalAlignment = VerticalAlignment.Center
			};
			foreach (var option in options)
			{
				CheckBox checkBox = new CheckBox
				{
					Content = option.Label,
					IsChecked = option.Checked,
					ToolTip = (string.IsNullOrEmpty(option.Tip) ? null : option.Tip),
					Foreground = brush2,
					FontSize = 12.5,
					Margin = new Thickness(0.0, 0.0, 14.0, 4.0)
				};
				_optionBoxes.Add(checkBox);
				wrapPanel2.Children.Add(checkBox);
			}
			Grid.SetColumn(wrapPanel2, 0);
			grid3.Children.Add(wrapPanel2);
		}
		Button button4 = Btn("Hủy", brush, brush2, B(dark ? "#3A3A4A" : "#D1D5DB"));
		button4.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		button4.MinWidth = 90.0;
		button4.Click += (object _, RoutedEventArgs __) =>
		{
			DialogResult = false;
			Close();
		};
		Grid.SetColumn(button4, 1);
		grid3.Children.Add(button4);
		Button button5 = Btn(okLabel, brush3, Brushes.White, brush3);
		button5.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		button5.MinWidth = 150.0;
		button5.FontWeight = FontWeights.SemiBold;
		button5.Click += (object _, RoutedEventArgs __) =>
		{
			SelectedIndices = (from x in _rows.Select(((CheckBox Cb, Border Row, string Hay) r, int i) => (r.Cb.IsChecked == true, i: i))
				where x.Item1
				select x.i).ToList();
			if (SelectedIndices.Count == 0)
			{
				AppDialog.Show(this, "Hãy tích chọn ít nhất 1 mục.", Title, MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
			else
			{
				DialogResult = true;
				Close();
			}
		};
		Grid.SetColumn(button5, 2);
		grid3.Children.Add(button5);
		Grid.SetRow(grid3, 3);
		grid.Children.Add(grid3);
		Content = grid;
	}

	private void Filter(string raw)
	{
		string q = (raw ?? "").Trim().ToLowerInvariant();
		_q = raw ?? "";
		AiPanelFilter.Apply(_rows, ((CheckBox Cb, Border Row, string Hay) r) => r.Row, _ai, ((CheckBox Cb, Border Row, string Hay) r) => q.Length == 0 || r.Hay.Contains(q), raw, () =>
		{
			if (_q == (raw ?? ""))
			{
				Filter(raw);
			}
		});
	}

	private static Button Btn(string t, Brush bg, Brush fg, Brush br)
	{
		return new Button
		{
			Content = t,
			Background = bg,
			Foreground = fg,
			BorderBrush = br,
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
