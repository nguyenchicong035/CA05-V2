using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views.Partition;

public class PDialog : Window
{
	protected static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	protected readonly StackPanel Body = new StackPanel();

	protected readonly Button Ok = new Button
	{
		MinWidth = 96.0,
		MinHeight = 32.0,
		Padding = new Thickness(18.0, 4.0, 18.0, 4.0),
		Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
		IsDefault = true
	};

	protected readonly Button Cancel = new Button
	{
		MinWidth = 96.0,
		MinHeight = 32.0,
		Padding = new Thickness(18.0, 4.0, 18.0, 4.0),
		Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
		IsCancel = true,
		Content = "Hủy"
	};

	protected readonly TextBlock FooterHint = new TextBlock
	{
		FontSize = 11.5,
		VerticalAlignment = VerticalAlignment.Center,
		TextWrapping = TextWrapping.Wrap
	};

	protected readonly TextBlock Subtitle = new TextBlock
	{
		FontSize = 12.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
	};

	private readonly TextBlock _icon = new TextBlock
	{
		FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
		FontSize = 20.0,
		HorizontalAlignment = HorizontalAlignment.Center,
		VerticalAlignment = VerticalAlignment.Center,
		Foreground = Brushes.White
	};

	private readonly Border _iconTile = new Border
	{
		Width = 40.0,
		Height = 40.0,
		CornerRadius = new CornerRadius(10.0),
		Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
		VerticalAlignment = VerticalAlignment.Top
	};

	public const string Disclaimer = "ĐIỀU KHOẢN MIỄN TRỪ TRÁCH NHIỆM: Phân hệ chia ổ được cung cấp MIỄN PHÍ, theo nguyên trạng (As-Is). Người dùng BẮT BUỘC tự sao lưu dữ liệu quan trọng ra thiết bị lưu trữ ngoài trước khi thực hiện. Trong phạm vi tối đa pháp luật cho phép, tác giả và phần mềm KHÔNG chịu trách nhiệm cho MỌI mất mát/hư hỏng dữ liệu, gián đoạn hay hỏng hóc — dù do lỗi phần mềm, mất điện/sập nguồn/tuột sạc, lỗi phần cứng tiềm ẩn, hay thao tác của người dùng. Nếu không đồng ý, vui lòng không sử dụng chức năng này.";

	protected virtual bool AutoCard => true;

	protected static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public PDialog(Window owner, string title, string okText, double width = 520.0)
	{
		Owner = owner;
		Title = title;
		Width = Math.Max(width, 460.0) + 32.0;
		SizeToContent = SizeToContent.Height;
		ResizeMode = ResizeMode.NoResize;
		DialogSizing.ClampMaxSize(this);
		DialogSizing.ClampMinSize(this);
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		ShowInTaskbar = false;
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		Backdrop.AttachTo(this);
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		DockPanel dockPanel = new DockPanel();
		Border border = new Border
		{
			BorderThickness = new Thickness(0.0, 1.0, 0.0, 0.0),
			Padding = new Thickness(22.0, 12.0, 22.0, 12.0),
			CornerRadius = new CornerRadius(0.0, 0.0, 14.0, 14.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		Grid grid = new Grid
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
		FooterHint.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		grid.Children.Add(FooterHint);
		StackPanel element = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Children = 
			{
				(UIElement)Cancel,
				(UIElement)Ok
			}
		};
		Grid.SetColumn(element, 1);
		grid.Children.Add(element);
		border.Child = grid;
		DockPanel.SetDock(border, Dock.Bottom);
		dockPanel.Children.Add(border);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(22.0, 18.0, 22.0, 16.0)
		};
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		_iconTile.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
		_icon.Text = GlyphFor(title);
		string tl = (title ?? "").ToLowerInvariant();
		if (new string[20]
		{
			"di chuyển", "đổi kích thước", "mở rộng", "chia", "gộp", "sao chép", "xóa", "định dạng", "chuyển", "move",
			"resize", "extend", "split", "merge", "copy", "delete", "wipe", "format", "convert", "migrate"
		}.Any((string k) => tl.Contains(k)))
		{
			FooterHint.Text = L("⚠  Nên sao lưu dữ liệu trước khi thay đổi phân vùng.", "⚠  Back up your data before changing partitions.");
		}
		_iconTile.Child = _icon;
		DockPanel.SetDock(_iconTile, Dock.Left);
		dockPanel2.Children.Add(_iconTile);
		TextBlock textBlock = new TextBlock
		{
			Text = "\ue711",
			FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = 12.0
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		Button button = new Button
		{
			Content = textBlock,
			Width = 32.0,
			Height = 32.0,
			Padding = new Thickness(0.0),
			Template = FlatButtonTemplate(),
			VerticalAlignment = VerticalAlignment.Top,
			Cursor = Cursors.Hand,
			ToolTip = "Đóng (Esc)",
			IsTabStop = false
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			CloseButtonClicked();
			Close();
		};
		DockPanel.SetDock(button, Dock.Right);
		dockPanel2.Children.Add(button);
		dockPanel2.Background = Brushes.Transparent;
		dockPanel2.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			if (e.ButtonState == MouseButtonState.Pressed)
			{
				try
				{
					DragMove();
				}
				catch (InvalidOperationException ex)
				{
					Diag.Silent("PartitionDialogs.Catch", ex);
				}
			}
		};
		TextBlock textBlock2 = new TextBlock
		{
			Text = title,
			FontSize = 17.0,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		Subtitle.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		dockPanel2.Children.Add(new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Children = 
			{
				(UIElement)textBlock2,
				(UIElement)Subtitle
			}
		});
		stackPanel.Children.Add(dockPanel2);
		stackPanel.Children.Add(Body);
		dockPanel.Children.Add(new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			MaxHeight = SystemParameters.WorkArea.Height * 0.8
		});
		Ok.Content = okText;
		if (Application.Current?.TryFindResource("PrimaryButton") is Style style)
		{
			Ok.Style = style;
		}
		Ok.Click += (object s, RoutedEventArgs e) =>
		{
			if (Validate())
			{
				DialogResult = true;
			}
		};
		Border shell = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(16.0),
			Child = dockPanel,
			Effect = new DropShadowEffect
			{
				BlurRadius = 28.0,
				ShadowDepth = 6.0,
				Direction = 270.0,
				Opacity = 0.28
			}
		};
		shell.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		shell.SetResourceReference(Border.BorderBrushProperty, "GlassRimBrush");
		Content = shell;
		Loaded += (object s, RoutedEventArgs e) =>
		{
			if (FooterHint.Text.Length == 0)
			{
				FooterHint.Visibility = Visibility.Collapsed;
			}
			if (Subtitle.Text.Length == 0)
			{
				Subtitle.Visibility = Visibility.Collapsed;
			}
			Polish(shell);
		};
	}

	protected virtual void CloseButtonClicked()
	{
		if (Cancel.IsEnabled && Cancel.Visibility == Visibility.Visible)
		{
			Cancel.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
		}
	}

	private void Polish(Border shell)
	{
		try
		{
			List<FrameworkElement> source = Body.Children.OfType<FrameworkElement>().ToList();
			bool flag = source.Any((FrameworkElement k) => k is Border border2 && !object.Equals(border2.Tag, "banner"));
			if (AutoCard && !flag && Enumerable.Count(source, (FrameworkElement k) => !object.Equals(k.Tag, "banner")) >= 2)
			{
				Border border = new Border
				{
					CornerRadius = new CornerRadius(10.0),
					Padding = new Thickness(16.0, 10.0, 16.0, 14.0),
					BorderThickness = new Thickness(1.0),
					Margin = new Thickness(0.0, 4.0, 0.0, 4.0),
					Tag = "card"
				};
				border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
				border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
				StackPanel stackPanel = new StackPanel();
				Body.Children.Clear();
				foreach (FrameworkElement item in source.Where((FrameworkElement k) => object.Equals(k.Tag, "banner")))
				{
					Body.Children.Add(item);
				}
				foreach (FrameworkElement item2 in source.Where((FrameworkElement k) => !object.Equals(k.Tag, "banner")))
				{
					stackPanel.Children.Add(item2);
				}
				border.Child = stackPanel;
				Body.Children.Add(border);
			}
			double maxWidth = Math.Max(200.0, Width - 32.0 - 44.0 - 60.0);
			foreach (CheckBox item3 in FindAll<CheckBox>(Body))
			{
				if (item3.Content is TextBlock textBlock)
				{
					textBlock.TextWrapping = TextWrapping.Wrap;
					textBlock.MaxWidth = maxWidth;
				}
			}
			if (SystemParameters.ClientAreaAnimation)
			{
				ScaleTransform scaleTransform = new ScaleTransform(0.98, 0.98);
				shell.RenderTransformOrigin = new Point(0.5, 0.5);
				shell.RenderTransform = scaleTransform;
				Duration duration = new Duration(TimeSpan.FromMilliseconds(160L));
				CubicEase easingFunction = new CubicEase
				{
					EasingMode = EasingMode.EaseOut
				};
				shell.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, duration)
				{
					EasingFunction = easingFunction
				});
				scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.98, 1.0, duration)
				{
					EasingFunction = easingFunction
				});
				scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.98, 1.0, duration)
				{
					EasingFunction = easingFunction
				});
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("PartitionDialogs.Polish", ex);
		}
	}

	private static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
	{
		if (root == null)
		{
			yield break;
		}
		foreach (DependencyObject c in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
		{
			if (c is T val)
			{
				yield return val;
			}
			foreach (T item in FindAll<T>(c))
			{
				yield return item;
			}
		}
	}

	protected void SetIcon(string glyph, Color? tile = null)
	{
		_icon.Text = glyph;
		if (tile.HasValue)
		{
			_iconTile.Background = new SolidColorBrush(tile.Value);
		}
	}

	private static string GlyphFor(string t)
	{
		t = (t ?? "").ToLowerInvariant();
		if (t.Contains("di chuyển") || t.Contains("đổi kích thước"))
		{
			return "\ue740";
		}
		if (t.Contains("mở rộng"))
		{
			return "\ue8a0";
		}
		if (t.Contains("chia"))
		{
			return "\ue8c6";
		}
		if (t.Contains("gộp") || t.Contains("merge"))
		{
			return "\ue8f4";
		}
		if (t.Contains("sao chép") || t.Contains("chuyển windows"))
		{
			return "\ue8c8";
		}
		if (t.Contains("xóa sạch"))
		{
			return "\ue75c";
		}
		if (t.Contains("xóa"))
		{
			return "\ue74d";
		}
		if (t.Contains("định dạng") || t.Contains("cluster") || t.Contains("fat32"))
		{
			return "\ue8b7";
		}
		if (t.Contains("tạo"))
		{
			return "\ue710";
		}
		if (t.Contains("ký tự") || t.Contains("letter"))
		{
			return "\ue8ac";
		}
		if (t.Contains("tên") || t.Contains("label") || t.Contains("serial") || t.Contains("mã loại"))
		{
			return "\ue70f";
		}
		if (t.Contains("bitlocker"))
		{
			return "\ue72e";
		}
		if (t.Contains("khôi phục"))
		{
			return "\ue777";
		}
		if (t.Contains("kiểm tra"))
		{
			return "\ue9d9";
		}
		if (t.Contains("thuộc tính"))
		{
			return "\ue946";
		}
		if (t.Contains("áp dụng") || t.Contains("thực hiện"))
		{
			return "\ue73e";
		}
		return "\ue7ee";
	}

	protected virtual bool Validate()
	{
		return true;
	}

	protected static string Lx(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	protected TextBlock Text(string t, double size = 13.0, bool bold = false, string brush = "TextBrush")
	{
		TextBlock textBlock = new TextBlock
		{
			Text = t,
			FontSize = size,
			FontWeight = (bold ? FontWeights.SemiBold : FontWeights.Normal),
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 2.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, brush);
		Body.Children.Add(textBlock);
		return textBlock;
	}

	protected Border Banner(string t, Color bg, Color fg)
	{
		if (ThemeManager.IsDark)
		{
			Color color = Color.FromRgb(Up(fg.R), Up(fg.G), Up(fg.B));
			bg = Color.FromArgb(85, fg.R, fg.G, fg.B);
			fg = color;
		}
		DockPanel dockPanel = new DockPanel();
		TextBlock element = new TextBlock
		{
			Text = "\ue7ba",
			FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = 16.0,
			Foreground = new SolidColorBrush(fg),
			Margin = new Thickness(0.0, 1.0, 10.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top
		};
		DockPanel.SetDock(element, Dock.Left);
		dockPanel.Children.Add(element);
		dockPanel.Children.Add(new TextBlock
		{
			Text = t,
			Foreground = new SolidColorBrush(fg),
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5
		});
		Border border = new Border
		{
			Background = new SolidColorBrush(bg),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(12.0, 10.0, 12.0, 10.0),
			Margin = new Thickness(0.0, 6.0, 0.0, 6.0),
			Tag = "banner",
			BorderThickness = new Thickness(1.0),
			BorderBrush = new SolidColorBrush(Color.FromArgb(64, fg.R, fg.G, fg.B)),
			Child = dockPanel
		};
		Body.Children.Add(border);
		return border;
		static byte Up(byte v)
		{
			return (byte)((double)(int)v + (double)(255 - v) * 0.62);
		}
	}

	protected TextBox Input(string label, string value)
	{
		Text(label, 12.0, bold: true, "TextMutedBrush").Margin = new Thickness(0.0, 10.0, 0.0, 4.0);
		TextBox textBox = new TextBox
		{
			Text = value,
			Padding = new Thickness(8.0, 5.0, 8.0, 5.0),
			MinHeight = 32.0,
			VerticalContentAlignment = VerticalAlignment.Center
		};
		Body.Children.Add(textBox);
		return textBox;
	}

	protected ComboBox Combo(string label, IEnumerable<object> items, object selected)
	{
		Text(label, 12.0, bold: true, "TextMutedBrush").Margin = new Thickness(0.0, 10.0, 0.0, 4.0);
		ComboBox comboBox = new ComboBox
		{
			MinHeight = 32.0,
			Padding = new Thickness(8.0, 4.0, 8.0, 4.0)
		};
		foreach (object item in items)
		{
			comboBox.Items.Add(item);
		}
		comboBox.SelectedItem = selected ?? ((comboBox.Items.Count > 0) ? comboBox.Items[0] : null);
		Body.Children.Add(comboBox);
		return comboBox;
	}

	protected StackPanel Section(string step, string title, string hint)
	{
		Border border = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(16.0, 12.0, 16.0, 14.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(0.0, 4.0, 0.0, 8.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		Border border2 = new Border
		{
			Width = 26.0,
			Height = 26.0,
			CornerRadius = new CornerRadius(13.0),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top,
			Child = new TextBlock
			{
				Text = step,
				Foreground = Brushes.White,
				FontWeight = FontWeights.Bold,
				FontSize = 13.0,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			}
		};
		border2.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
		DockPanel.SetDock(border2, Dock.Left);
		dockPanel.Children.Add(border2);
		TextBlock textBlock = new TextBlock
		{
			Text = title,
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		StackPanel stackPanel = new StackPanel
		{
			Children = { (UIElement)textBlock }
		};
		if (!string.IsNullOrEmpty(hint))
		{
			TextBlock textBlock2 = new TextBlock
			{
				Text = hint,
				FontSize = 11.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			stackPanel.Children.Add(textBlock2);
		}
		dockPanel.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel();
		border.Child = new StackPanel
		{
			Children = 
			{
				(UIElement)dockPanel,
				(UIElement)stackPanel2
			}
		};
		Body.Children.Add(border);
		return stackPanel2;
	}

	protected StackPanel Card(string title, FrameworkElement titleRight = null)
	{
		Border border = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(16.0, 10.0, 16.0, 10.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(0.0, 2.0, 0.0, 8.0),
			Tag = "card"
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		TextBlock textBlock = new TextBlock
		{
			Text = title,
			FontSize = 11.0,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			LastChildFill = true
		};
		if (titleRight != null)
		{
			DockPanel.SetDock(titleRight, Dock.Right);
			dockPanel.Children.Add(titleRight);
		}
		dockPanel.Children.Add(textBlock);
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(dockPanel);
		border.Child = stackPanel;
		Body.Children.Add(border);
		return stackPanel;
	}

	protected static Grid Form(StackPanel host)
	{
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(14.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		host.Children.Add(grid);
		return grid;
	}

	private static void Place(Grid g, FrameworkElement e, int row, int col)
	{
		while (g.RowDefinitions.Count <= row)
		{
			g.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
		}
		Grid.SetRow(e, row);
		Grid.SetColumn(e, col);
		g.Children.Add(e);
	}

	private static StackPanel FieldCell(string label)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = label,
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(0.0, 2.0, 0.0, 3.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		return new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0),
			Children = { (UIElement)textBlock }
		};
	}

	protected static ComboBox Field(Grid g, int row, int col, string label, IEnumerable<object> items, int colSpan = 1)
	{
		ComboBox comboBox = new ComboBox
		{
			Height = 36.0,
			Padding = new Thickness(10.0, 4.0, 8.0, 4.0),
			VerticalContentAlignment = VerticalAlignment.Center,
			FontSize = 13.0
		};
		foreach (object item in items)
		{
			comboBox.Items.Add(item);
		}
		comboBox.SelectedIndex = ((comboBox.Items.Count <= 0) ? (-1) : 0);
		StackPanel stackPanel = FieldCell(label);
		stackPanel.Children.Add(comboBox);
		Place(g, stackPanel, row, col);
		Grid.SetColumnSpan(stackPanel, colSpan);
		return comboBox;
	}

	protected static TextBox FieldText(Grid g, int row, int col, string label, string value, int colSpan = 1)
	{
		TextBox textBox = new TextBox
		{
			Text = value,
			Height = 36.0,
			Padding = new Thickness(4.0, 0.0, 6.0, 0.0),
			VerticalContentAlignment = VerticalAlignment.Center,
			FontSize = 13.0
		};
		StackPanel stackPanel = FieldCell(label);
		stackPanel.Children.Add(textBox);
		Place(g, stackPanel, row, col);
		Grid.SetColumnSpan(stackPanel, colSpan);
		return textBox;
	}

	private static ControlTemplate FlatButtonTemplate()
	{
		FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(Border), "bd");
		frameworkElementFactory.SetValue(Border.BackgroundProperty, Brushes.Transparent);
		frameworkElementFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(4.0));
		FrameworkElementFactory frameworkElementFactory2 = new FrameworkElementFactory(typeof(ContentPresenter));
		frameworkElementFactory2.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
		frameworkElementFactory2.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
		frameworkElementFactory.AppendChild(frameworkElementFactory2);
		ControlTemplate controlTemplate = new ControlTemplate(typeof(ButtonBase))
		{
			VisualTree = frameworkElementFactory
		};
		Trigger trigger = new Trigger
		{
			Property = UIElement.IsMouseOverProperty,
			Value = true
		};
		trigger.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(48, 128, 128, 128)), "bd"));
		controlTemplate.Triggers.Add(trigger);
		return controlTemplate;
	}

	private static RepeatButton Spin(string glyph, Action click)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = glyph,
			FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = 9.0
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		RepeatButton repeatButton = new RepeatButton();
		repeatButton.Content = textBlock;
		repeatButton.Width = 26.0;
		repeatButton.Height = 16.0;
		repeatButton.Interval = 60;
		repeatButton.Focusable = false;
		repeatButton.Cursor = Cursors.Hand;
		repeatButton.Template = FlatButtonTemplate();
		repeatButton.Click += (object s, RoutedEventArgs e) =>
		{
			click();
		};
		return repeatButton;
	}

	protected static Border NumBox(out TextBox text, Action<int> spin)
	{
		TextBox t = new TextBox
		{
			BorderThickness = new Thickness(0.0),
			Background = Brushes.Transparent,
			VerticalContentAlignment = VerticalAlignment.Center,
			Padding = new Thickness(8.0, 0.0, 4.0, 0.0),
			FontSize = 13.5
		};
		t.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		t.GotKeyboardFocus += (object s, KeyboardFocusChangedEventArgs e) =>
		{
			t.SelectAll();
		};
		t.PreviewMouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			if (!t.IsKeyboardFocusWithin)
			{
				e.Handled = true;
				t.Focus();
			}
		};
		StackPanel element = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 3.0, 0.0),
			Children = 
			{
				(UIElement)Spin("\ue70e", () =>
				{
					spin(1);
				}),
				(UIElement)Spin("\ue70d", () =>
				{
					spin(-1);
				})
			}
		};
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(t);
		Grid.SetColumn(element, 1);
		grid.Children.Add(element);
		Border box = new Border
		{
			Height = 36.0,
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			Child = grid
		};
		box.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		box.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		t.GotKeyboardFocus += (object s, KeyboardFocusChangedEventArgs e) =>
		{
			box.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
		};
		t.LostKeyboardFocus += (object s, KeyboardFocusChangedEventArgs e) =>
		{
			box.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		};
		text = t;
		return box;
	}

	protected static TextBox[] SizeRow(StackPanel host, string[] labels, Action<TextBox, int> nudge, Action<TextBox> commit)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 2.0, 0.0, 2.0)
		};
		TextBox[] array = new TextBox[labels.Length];
		int num = 0;
		for (int i = 0; i < labels.Length; i++)
		{
			if (labels[i] == null)
			{
				continue;
			}
			if (num > 0)
			{
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = new GridLength(12.0)
				});
			}
			grid.ColumnDefinitions.Add(new ColumnDefinition());
			TextBox tb = null;
			Border element = NumBox(out tb, (int d) =>
			{
				nudge(tb, d);
			});
			tb.LostFocus += (object s, RoutedEventArgs e) =>
			{
				commit(tb);
			};
			tb.KeyDown += (object s, KeyEventArgs e) =>
			{
				if (e.Key == Key.Return)
				{
					commit(tb);
				}
			};
			TextBlock textBlock = new TextBlock
			{
				Text = labels[i],
				FontSize = 12.0,
				FontWeight = FontWeights.SemiBold,
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0),
				TextTrimming = TextTrimming.CharacterEllipsis
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			StackPanel element2 = new StackPanel
			{
				Children = 
				{
					(UIElement)textBlock,
					(UIElement)element
				}
			};
			Grid.SetColumn(element2, grid.ColumnDefinitions.Count - 1);
			grid.Children.Add(element2);
			array[i] = tb;
			num++;
		}
		host.Children.Add(grid);
		return array;
	}

	protected static ComboBox UnitPicker()
	{
		return new ComboBox
		{
			Width = 70.0,
			Height = 28.0,
			Padding = new Thickness(8.0, 2.0, 6.0, 2.0),
			VerticalContentAlignment = VerticalAlignment.Center,
			ToolTip = "Đơn vị",
			Items = 
			{
				(object)"GB",
				(object)"MB",
				(object)"TB"
			},
			SelectedIndex = 0
		};
	}

	protected static Border Tile(string icon, string title, string desc, string badge, Action onClick)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = icon,
			FontSize = 20.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0),
			FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets")
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
		TextBlock textBlock2 = new TextBlock
		{
			Text = title,
			FontSize = 13.0,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		TextBlock textBlock3 = new TextBlock
		{
			Text = desc,
			FontSize = 11.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 3.0, 0.0, 6.0)
		};
		textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		Border border = new Border
		{
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness(6.0, 1.0, 6.0, 1.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			Child = new TextBlock
			{
				Text = badge,
				FontSize = 10.5,
				FontWeight = FontWeights.SemiBold
			}
		};
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		Border b = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(2.0),
			Padding = new Thickness(12.0, 10.0, 12.0, 10.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
			Cursor = Cursors.Hand,
			Child = new StackPanel
			{
				Children = 
				{
					(UIElement)textBlock,
					(UIElement)textBlock2,
					(UIElement)textBlock3,
					(UIElement)border
				}
			}
		};
		b.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		b.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		b.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			onClick?.Invoke();
		};
		b.MouseEnter += (object s, MouseEventArgs e) =>
		{
			if (!object.Equals(b.Tag, "sel"))
			{
				b.BorderBrush = new SolidColorBrush(Color.FromArgb(128, 59, 130, 246));
			}
		};
		b.MouseLeave += (object s, MouseEventArgs e) =>
		{
			if (!object.Equals(b.Tag, "sel"))
			{
				b.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
			}
		};
		return b;
	}

	protected static void SetTileSelected(Border tile, bool on)
	{
		tile.Tag = (on ? "sel" : null);
		if (on)
		{
			tile.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
		}
		else
		{
			tile.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		}
	}
}
