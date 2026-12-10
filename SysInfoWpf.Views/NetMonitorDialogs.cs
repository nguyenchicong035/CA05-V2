using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

internal static class NetMonitorDialogs
{
	public sealed class PickRow
	{
		public string Key { get; set; } = "";

		public string Kind { get; set; } = "";

		public string Note { get; set; } = "";

		public string Desc { get; set; } = "";

		public string Time { get; set; } = "";

		public bool Pick { get; set; }
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static Window MakeWindow(Window owner, string title, double width)
	{
		Window window = new Window();
		window.Title = title;
		window.Width = width;
		window.SizeToContent = SizeToContent.Height;
		window.ResizeMode = ResizeMode.NoResize;
		window.WindowStartupLocation = ((owner == null) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner);
		window.ShowInTaskbar = false;
		window.Owner = owner;
		window.SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		window.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		return window;
	}

	private static StackPanel Buttons(Window w, string okText, Func<bool> onOk)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		Button button = new Button
		{
			Content = okText,
			MinWidth = 90.0,
			Height = 30.0,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			IsDefault = true
		};
		Button element = new Button
		{
			Content = L("Huỷ", "Cancel"),
			MinWidth = 90.0,
			Height = 30.0,
			IsCancel = true
		};
		button.Click += (object _, RoutedEventArgs __) =>
		{
			if (onOk())
			{
				w.DialogResult = true;
			}
		};
		stackPanel.Children.Add(button);
		stackPanel.Children.Add(element);
		return stackPanel;
	}

	private static TextBlock Label(string s)
	{
		return new TextBlock
		{
			Text = s,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
	}

	public static string Input(Window owner, string title, string label, string initial, bool multiline, string okText)
	{
		Window window = MakeWindow(owner, title, 560.0);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(16.0)
		};
		stackPanel.Children.Add(Label(label));
		TextBox tb = new TextBox
		{
			Text = (initial ?? ""),
			AcceptsReturn = multiline,
			TextWrapping = ((!multiline) ? TextWrapping.NoWrap : TextWrapping.Wrap),
			Height = (multiline ? 150 : 30),
			VerticalContentAlignment = ((!multiline) ? VerticalAlignment.Center : VerticalAlignment.Top),
			VerticalScrollBarVisibility = (multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled)
		};
		stackPanel.Children.Add(tb);
		stackPanel.Children.Add(Buttons(window, okText, () => true));
		window.Content = stackPanel;
		window.Loaded += (object _, RoutedEventArgs __) =>
		{
			tb.Focus();
			tb.SelectAll();
		};
		if (window.ShowDialog() != true)
		{
			return null;
		}
		return tb.Text.Trim();
	}

	public static (string a, string b)? Input2(Window owner, string title, string label, string labelA, string a, string labelB, string b, string okText)
	{
		Window window = MakeWindow(owner, title, 580.0);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(16.0)
		};
		stackPanel.Children.Add(Label(label));
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition());
		grid.RowDefinitions.Add(new RowDefinition());
		TextBox textBox = new TextBox
		{
			Text = (a ?? ""),
			Height = 30.0,
			VerticalContentAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		TextBox tb = new TextBox
		{
			Text = (b ?? ""),
			Height = 30.0,
			VerticalContentAlignment = VerticalAlignment.Center
		};
		TextBlock element = new TextBlock
		{
			Text = labelA,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 10.0, 8.0)
		};
		TextBlock element2 = new TextBlock
		{
			Text = labelB,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		};
		Grid.SetColumn(textBox, 1);
		Grid.SetRow(element2, 1);
		Grid.SetRow(tb, 1);
		Grid.SetColumn(tb, 1);
		grid.Children.Add(element);
		grid.Children.Add(textBox);
		grid.Children.Add(element2);
		grid.Children.Add(tb);
		stackPanel.Children.Add(grid);
		stackPanel.Children.Add(Buttons(window, okText, () => true));
		window.Content = stackPanel;
		window.Loaded += (object _, RoutedEventArgs __) =>
		{
			tb.Focus();
		};
		if (window.ShowDialog() != true)
		{
			return null;
		}
		return (textBox.Text.Trim(), tb.Text.Trim());
	}

	public static List<PickRow> Pick(Window owner, string title, string label, IList<PickRow> rows, string okText, string[] headers)
	{
		Window window = MakeWindow(owner, title, 1000.0);
		window.SizeToContent = SizeToContent.Manual;
		window.Height = 620.0;
		window.ResizeMode = ResizeMode.CanResize;
		window.MinWidth = 700.0;
		window.MinHeight = 400.0;
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(16.0)
		};
		StackPanel stackPanel = new StackPanel();
		DockPanel.SetDock(stackPanel, Dock.Top);
		stackPanel.Children.Add(Label(label));
		TextBox search = new TextBox
		{
			Height = 30.0,
			VerticalContentAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			ToolTip = L("Gõ để lọc theo IP, chương trình, ghi chú, mô tả", "Type to filter by IP, program, note, description")
		};
		stackPanel.Children.Add(search);
		dockPanel.Children.Add(stackPanel);
		ListCollectionView view = new ListCollectionView((IList)rows);
		search.TextChanged += (object _, TextChangedEventArgs __) =>
		{
			string q = search.Text.Trim();
			view.Filter = ((q.Length == 0) ? null : ((Predicate<object>)((object o) => o is PickRow pickRow && new string[5] { pickRow.Key, pickRow.Kind, pickRow.Note, pickRow.Desc, pickRow.Time }.Any((string s) => (s ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0))));
		};
		ListView lv = new ListView
		{
			ItemsSource = view
		};
		GridView gridView = new GridView();
		FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(CheckBox));
		frameworkElementFactory.SetBinding(ToggleButton.IsCheckedProperty, new Binding("Pick")
		{
			Mode = BindingMode.TwoWay
		});
		gridView.Columns.Add(new GridViewColumn
		{
			Width = 40.0,
			CellTemplate = new DataTemplate
			{
				VisualTree = frameworkElementFactory
			}
		});
		string[] array = new string[5] { "Kind", "Key", "Note", "Desc", "Time" };
		double[] array2 = new double[5] { 110.0, 240.0, 200.0, 260.0, 140.0 };
		for (int num = 0; num < array.Length && num < headers.Length; num++)
		{
			gridView.Columns.Add(new GridViewColumn
			{
				Header = headers[num],
				Width = array2[num],
				DisplayMemberBinding = new Binding(array[num])
			});
		}
		lv.View = gridView;
		StackPanel stackPanel2 = new StackPanel();
		DockPanel.SetDock(stackPanel2, Dock.Bottom);
		CheckBox all = new CheckBox
		{
			Content = L("Chọn tất cả (đang hiện)", "Select all (shown)"),
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		all.Click += (object _, RoutedEventArgs __) =>
		{
			foreach (PickRow item in view.Cast<PickRow>())
			{
				item.Pick = all.IsChecked == true;
			}
			lv.Items.Refresh();
		};
		stackPanel2.Children.Add(all);
		stackPanel2.Children.Add(Buttons(window, okText, () => true));
		dockPanel.Children.Add(stackPanel2);
		dockPanel.Children.Add(lv);
		window.Content = dockPanel;
		window.Loaded += (object _, RoutedEventArgs __) =>
		{
			search.Focus();
		};
		if (window.ShowDialog() != true)
		{
			return null;
		}
		return (from PickRow r in view
			where r.Pick
			select r).ToList();
	}
}
