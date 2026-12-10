using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace SysInfoWpf.Services;

public static class ThemeCustomEditor
{
	private static ResourceDictionary _look;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static Style Look(string key)
	{
		try
		{
			if (_look == null)
			{
				_look = new ResourceDictionary
				{
					Source = new Uri("pack://application:,,,/Themes/ToolsLook.xaml")
				};
			}
			return _look[key] as Style;
		}
		catch (Exception ex)
		{
			Diag.Silent("ThemeCustomEditor.Look", ex);
			return null;
		}
	}

	private static SolidColorBrush Br(string hex)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	public static FrameworkElement Build()
	{
		StackPanel stackPanel = new StackPanel();
		CustomColors cc = ThemeManager.LoadCustom();
		StackPanel rows = new StackPanel();
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		ToggleButton sw = new ToggleButton
		{
			IsChecked = cc.Dark,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(16.0, 0.0, 0.0, 0.0)
		};
		Style style = Look("Switch");
		if (style != null)
		{
			sw.Style = style;
		}
		DockPanel.SetDock(sw, Dock.Right);
		dockPanel.Children.Add(sw);
		StackPanel stackPanel2 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel2.Children.Add(new TextBlock
		{
			Text = L("Nền tối", "Dark base"),
			FontWeight = FontWeights.SemiBold
		});
		TextBlock element = new TextBlock
		{
			Text = L("Đổi nền sáng / tối: nền, thẻ, chữ tự về bộ màu hợp, màu nhấn giữ nguyên.", "Switch light / dark: background, cards and text reset to matching colors, accent is kept."),
			TextWrapping = TextWrapping.Wrap,
			Opacity = 0.75,
			FontSize = 12.5
		};
		stackPanel2.Children.Add(element);
		dockPanel.Children.Add(stackPanel2);
		stackPanel.Children.Add(dockPanel);
		stackPanel.Children.Add(rows);
		sw.Click += (object s, RoutedEventArgs e) =>
		{
			CustomColors customColors = CustomColors.Defaults(sw.IsChecked == true);
			cc.Dark = customColors.Dark;
			cc.Background = customColors.Background;
			cc.Surface = customColors.Surface;
			cc.Text = customColors.Text;
			Apply();
			Fill();
		};
		Fill();
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		Button button = new Button
		{
			Content = L("Đặt lại mặc định", "Reset to default"),
			MinWidth = 120.0
		};
		Style style2 = Look("BtnSoft");
		if (style2 != null)
		{
			button.Style = style2;
		}
		button.Click += (object s, RoutedEventArgs e) =>
		{
			CustomColors customColors = CustomColors.Defaults(cc.Dark);
			cc.Accent = customColors.Accent;
			cc.Background = customColors.Background;
			cc.Surface = customColors.Surface;
			cc.Text = customColors.Text;
			Apply();
			Fill();
		};
		stackPanel3.Children.Add(button);
		stackPanel.Children.Add(stackPanel3);
		return stackPanel;
		void Apply()
		{
			ThemeManager.SaveCustom(cc);
		}
		void Fill()
		{
			rows.Children.Clear();
			rows.Children.Add(ColorRow(L("Màu nhấn", "Accent"), L("Nút chính, mục đang chọn, liên kết", "Main buttons, selection, links"), ThemeCustom.AccentPresets, () => cc.Accent, (string v) =>
			{
				cc.Accent = v;
				Apply();
			}));
			rows.Children.Add(ColorRow(L("Màu nền", "Background"), L("Nền cửa sổ", "Window background"), cc.Dark ? ThemeCustom.DarkBg : ThemeCustom.LightBg, () => cc.Background, (string v) =>
			{
				cc.Background = v;
				Apply();
			}));
			rows.Children.Add(ColorRow(L("Màu thẻ", "Cards"), L("Nền các thẻ, khung, ô nhập", "Cards, panels, inputs"), cc.Dark ? ThemeCustom.DarkSurface : ThemeCustom.LightSurface, () => cc.Surface, (string v) =>
			{
				cc.Surface = v;
				Apply();
			}));
			rows.Children.Add(ColorRow(L("Màu chữ", "Text"), L("Chữ chính (chữ phụ tự nhạt hơn)", "Main text (secondary text is derived)"), cc.Dark ? ThemeCustom.DarkText : ThemeCustom.LightText, () => cc.Text, (string v) =>
			{
				cc.Text = v;
				Apply();
			}));
		}
	}

	private static FrameworkElement ColorRow(string title, string desc, string[] presets, Func<string> get, Action<string> set)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(150.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(0.0, 2.0, 12.0, 0.0)
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = title,
			FontWeight = FontWeights.SemiBold
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = desc,
			TextWrapping = TextWrapping.Wrap,
			Opacity = 0.7,
			FontSize = 12.0
		});
		grid.Children.Add(stackPanel);
		WrapPanel right = new WrapPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		Grid.SetColumn(right, 1);
		grid.Children.Add(right);
		TextBox box = new TextBox
		{
			Width = 92.0,
			Text = get(),
			VerticalContentAlignment = VerticalAlignment.Center,
			Padding = new Thickness(6.0, 4.0, 6.0, 4.0),
			Margin = new Thickness(6.0, 0.0, 6.0, 0.0),
			FontFamily = new FontFamily("Consolas")
		};
		Border preview = new Border
		{
			Width = 30.0,
			Height = 30.0,
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0)
		};
		preview.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
		Show(get());
		foreach (string text in presets)
		{
			Border border = new Border
			{
				Width = 26.0,
				Height = 26.0,
				CornerRadius = new CornerRadius(13.0),
				Background = Br(text),
				Margin = new Thickness(0.0, 2.0, 6.0, 2.0),
				Cursor = Cursors.Hand,
				ToolTip = text,
				BorderThickness = new Thickness((!string.Equals(text, get(), StringComparison.OrdinalIgnoreCase)) ? 1 : 3)
			};
			border.SetResourceReference(Border.BorderBrushProperty, string.Equals(text, get(), StringComparison.OrdinalIgnoreCase) ? "AccentBrush" : "LineStrongBrush");
			string h = text;
			border.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				set(h);
				box.Text = h;
				Show(h);
				foreach (object child in right.Children)
				{
					if (child is Border { ToolTip: string toolTip } border2)
					{
						bool flag = toolTip == h;
						border2.BorderThickness = new Thickness((!flag) ? 1 : 3);
						border2.SetResourceReference(Border.BorderBrushProperty, flag ? "AccentBrush" : "LineStrongBrush");
					}
				}
			};
			right.Children.Add(border);
		}
		right.Children.Add(box);
		right.Children.Add(preview);
		box.LostFocus += (object s, RoutedEventArgs e) =>
		{
			Commit();
		};
		box.KeyDown += (object s, KeyEventArgs e) =>
		{
			if (e.Key == Key.Return)
			{
				Commit();
			}
		};
		box.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			Show(box.Text);
		};
		return grid;
		void Commit()
		{
			if (ThemeCustom.TryHex(box.Text, out var hex) && !string.Equals(hex, get(), StringComparison.OrdinalIgnoreCase))
			{
				box.Text = hex;
				Show(hex);
				set(hex);
			}
		}
		void Show(string hex)
		{
			if (ThemeCustom.TryHex(hex, out var hex2))
			{
				preview.Background = Br(hex2);
			}
		}
	}
}
