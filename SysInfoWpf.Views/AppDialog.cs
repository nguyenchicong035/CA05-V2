using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public static class AppDialog
{
	private sealed class Holder
	{
		public MessageBoxResult Value;
	}

	public const string ShieldGlyph = "\uea18";

	private static string L(string vi, string en)
	{
		try
		{
			return LanguageManager.IsEnglish ? en : vi;
		}
		catch
		{
			return vi;
		}
	}

	public static MessageBoxResult Show(string message)
	{
		return Core(null, message, "CA05", MessageBoxButton.OK, MessageBoxImage.None, MessageBoxResult.OK);
	}

	public static MessageBoxResult Show(string message, string caption)
	{
		return Core(null, message, caption, MessageBoxButton.OK, MessageBoxImage.None, MessageBoxResult.OK);
	}

	public static MessageBoxResult Show(string message, string caption, MessageBoxButton button)
	{
		return Core(null, message, caption, button, MessageBoxImage.None, Default(button));
	}

	public static MessageBoxResult Show(string message, string caption, MessageBoxButton button, MessageBoxImage icon)
	{
		return Core(null, message, caption, button, icon, Default(button));
	}

	public static MessageBoxResult Show(string message, string caption, MessageBoxButton button, MessageBoxImage icon, MessageBoxResult def)
	{
		return Core(null, message, caption, button, icon, def);
	}

	public static MessageBoxResult Show(Window owner, string message)
	{
		return Core(owner, message, "CA05", MessageBoxButton.OK, MessageBoxImage.None, MessageBoxResult.OK);
	}

	public static MessageBoxResult Show(Window owner, string message, string caption)
	{
		return Core(owner, message, caption, MessageBoxButton.OK, MessageBoxImage.None, MessageBoxResult.OK);
	}

	public static MessageBoxResult Show(Window owner, string message, string caption, MessageBoxButton button)
	{
		return Core(owner, message, caption, button, MessageBoxImage.None, Default(button));
	}

	public static MessageBoxResult Show(Window owner, string message, string caption, MessageBoxButton button, MessageBoxImage icon)
	{
		return Core(owner, message, caption, button, icon, Default(button));
	}

	public static MessageBoxResult Show(Window owner, string message, string caption, MessageBoxButton button, MessageBoxImage icon, MessageBoxResult def)
	{
		return Core(owner, message, caption, button, icon, def);
	}

	public static MessageBoxResult Choice(Window owner, string message, string caption, string yes, string no, string cancel, MessageBoxImage icon = MessageBoxImage.Question)
	{
		return Core(owner, message, caption, MessageBoxButton.YesNoCancel, icon, MessageBoxResult.Cancel, new string[3] { yes, no, cancel });
	}

	public static bool Confirm(Window owner, string message, string caption, string yes, string no, MessageBoxImage icon = MessageBoxImage.Question)
	{
		return Core(owner, message, caption, MessageBoxButton.YesNo, icon, MessageBoxResult.No, new string[2] { yes, no }) == MessageBoxResult.Yes;
	}

	public static bool Confirm(Window owner, string message, string caption, string yes, string no, MessageBoxImage icon, string glyph)
	{
		return Core(owner, message, caption, MessageBoxButton.YesNo, icon, MessageBoxResult.No, new string[2] { yes, no }, glyph) == MessageBoxResult.Yes;
	}

	public static MessageBoxResult Show(Window owner, string message, string caption, MessageBoxButton button, MessageBoxImage icon, string glyph)
	{
		return Core(owner, message, caption, button, icon, Default(button), null, glyph);
	}

	private static MessageBoxResult Default(MessageBoxButton b)
	{
		switch (b)
		{
		default:
			return MessageBoxResult.None;
		case MessageBoxButton.YesNoCancel:
		case MessageBoxButton.YesNo:
			return MessageBoxResult.Yes;
		case MessageBoxButton.OK:
		case MessageBoxButton.OKCancel:
			return MessageBoxResult.OK;
		}
	}

	private static MessageBoxResult Core(Window owner, string message, string caption, MessageBoxButton button, MessageBoxImage icon, MessageBoxResult def, string[] labels = null, string glyph = null)
	{
		Dispatcher dispatcher = Application.Current?.Dispatcher;
		if (dispatcher != null && !dispatcher.CheckAccess())
		{
			return dispatcher.Invoke(() => Core(owner, message, caption, button, icon, def, labels, glyph));
		}
		Holder holder = new Holder
		{
			Value = def
		};
		Window window = Build(message ?? "", caption ?? "CA05", button, icon, def, holder, labels, glyph);
		Window window2 = owner ?? ActiveOwner();
		if (window2 != null && window2 != window && window2.IsVisible)
		{
			try
			{
				window.Owner = window2;
				window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
			}
			catch
			{
				window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
			}
		}
		else
		{
			window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
		}
		try
		{
			window.ShowDialog();
		}
		catch
		{
		}
		return holder.Value;
	}

	private static Window ActiveOwner()
	{
		try
		{
			foreach (Window window in Application.Current.Windows)
			{
				if (window.IsActive && window.IsVisible)
				{
					return window;
				}
			}
			return Application.Current?.MainWindow;
		}
		catch
		{
			return null;
		}
	}

	private static Window Build(string message, string caption, MessageBoxButton button, MessageBoxImage icon, MessageBoxResult def, Holder holder, string[] labels = null, string customGlyph = null)
	{
		try
		{
			if (LanguageManager.IsEnglish)
			{
				caption = LanguageManager.Translate(caption ?? "CA05", toEnglish: true);
				message = LanguageManager.Translate(message ?? "", toEnglish: true);
			}
		}
		catch
		{
		}
		Window win = new Window
		{
			Title = caption,
			SizeToContent = SizeToContent.Height,
			Width = 480.0,
			MinWidth = 420.0,
			MaxWidth = 560.0,
			ResizeMode = ResizeMode.NoResize,
			WindowStyle = WindowStyle.None,
			AllowsTransparency = true,
			Background = Brushes.Transparent,
			ShowInTaskbar = false
		};
		if (labels != null)
		{
			Window window = win;
			double width = (win.MaxWidth = 640.0);
			window.Width = width;
		}
		try
		{
			Backdrop.AttachTo(win);
		}
		catch
		{
		}
		try
		{
			DialogSizing.ClampMaxSize(win);
		}
		catch
		{
		}
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			win.FontFamily = fontFamily;
		}
		Border border = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(18.0),
			Effect = new DropShadowEffect
			{
				BlurRadius = 28.0,
				ShadowDepth = 6.0,
				Direction = 270.0,
				Opacity = 0.28
			}
		};
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "GlassRimBrush");
		DockPanel dockPanel = (DockPanel)(border.Child = new DockPanel());
		win.Content = border;
		Border border2 = new Border
		{
			BorderThickness = new Thickness(0.0, 1.0, 0.0, 0.0),
			Padding = new Thickness(22.0, 13.0, 22.0, 13.0),
			CornerRadius = new CornerRadius(0.0, 0.0, 14.0, 14.0)
		};
		border2.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border2.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		StackPanel actions = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		border2.Child = actions;
		DockPanel.SetDock(border2, Dock.Bottom);
		dockPanel.Children.Add(border2);
		string primaryStyle = ((icon == MessageBoxImage.Hand || icon == MessageBoxImage.Exclamation) ? "DangerButton" : "PrimaryButton");
		switch (button)
		{
		case MessageBoxButton.OKCancel:
			Add(L("Hủy", "Cancel"), MessageBoxResult.Cancel, primary: false, cancel: true);
			Add("OK", MessageBoxResult.OK, primary: true, cancel: false);
			break;
		case MessageBoxButton.YesNo:
			Add(((labels != null) ? labels[1] : null) ?? L("Không", "No"), MessageBoxResult.No, primary: false, cancel: true);
			Add(((labels != null) ? labels[0] : null) ?? L("Đồng ý", "Yes"), MessageBoxResult.Yes, primary: true, cancel: false);
			break;
		case MessageBoxButton.YesNoCancel:
			Add(((labels != null) ? labels[2] : null) ?? L("Hủy", "Cancel"), MessageBoxResult.Cancel, primary: false, cancel: true);
			Add(((labels != null) ? labels[1] : null) ?? L("Không", "No"), MessageBoxResult.No, primary: false, cancel: false);
			Add(((labels != null) ? labels[0] : null) ?? L("Đồng ý", "Yes"), MessageBoxResult.Yes, primary: true, cancel: false);
			break;
		default:
			Add("OK", MessageBoxResult.OK, primary: true, cancel: false);
			break;
		}
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(24.0, 22.0, 24.0, 20.0),
			LastChildFill = true
		};
		DockPanel dockPanel3 = new DockPanel
		{
			Background = Brushes.Transparent
		};
		dockPanel3.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			if (e.ButtonState == MouseButtonState.Pressed)
			{
				try
				{
					win.DragMove();
				}
				catch
				{
				}
			}
		};
		if (icon != MessageBoxImage.None)
		{
			string text;
			string name;
			string name2;
			switch (icon)
			{
			case MessageBoxImage.Hand:
				text = "\uea39";
				name = "ErrBgBrush";
				name2 = "ErrBrush";
				break;
			case MessageBoxImage.Exclamation:
				text = "\ue7ba";
				name = "WarnBgBrush";
				name2 = "WarnBrush";
				break;
			case MessageBoxImage.Question:
				text = "\ue9ce";
				name = "Surface2Brush";
				name2 = "AccentBrush";
				break;
			default:
				text = "\ue946";
				name = "Surface2Brush";
				name2 = "AccentBrush";
				break;
			}
			if (!string.IsNullOrEmpty(customGlyph))
			{
				text = customGlyph;
			}
			Border border3 = new Border
			{
				Width = 44.0,
				Height = 44.0,
				CornerRadius = new CornerRadius(8.0),
				Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
				VerticalAlignment = VerticalAlignment.Top,
				BorderThickness = new Thickness(1.0)
			};
			border3.SetResourceReference(Border.BackgroundProperty, name);
			border3.SetResourceReference(Border.BorderBrushProperty, name2);
			TextBlock textBlock = new TextBlock
			{
				Text = text,
				FontSize = 22.0,
				FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, name2);
			border3.Child = textBlock;
			DockPanel.SetDock(border3, Dock.Left);
			dockPanel3.Children.Add(border3);
		}
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock textBlock2 = new TextBlock
		{
			Text = caption,
			FontSize = 17.0,
			FontWeight = FontWeights.Bold,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel.Children.Add(textBlock2);
		dockPanel3.Children.Add(stackPanel);
		DockPanel.SetDock(dockPanel3, Dock.Top);
		dockPanel2.Children.Add(dockPanel3);
		TextBlock textBlock3 = new TextBlock
		{
			Text = message,
			TextWrapping = TextWrapping.Wrap,
			FontSize = 14.0,
			LineHeight = 21.0,
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
		};
		textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		dockPanel2.Children.Add(new ScrollViewer
		{
			Content = textBlock3,
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Focusable = false
		});
		dockPanel.Children.Add(dockPanel2);
		win.KeyDown += (object s, KeyEventArgs e) =>
		{
			if (e.Key == Key.Escape)
			{
				holder.Value = ((button == MessageBoxButton.OK) ? MessageBoxResult.OK : MessageBoxResult.Cancel);
				win.DialogResult = true;
			}
		};
		return win;
		void Add(string content, MessageBoxResult r, bool primary, bool cancel)
		{
			Button button2 = new Button
			{
				Content = content,
				MinWidth = 104.0,
				MinHeight = 38.0,
				Padding = new Thickness(18.0, 8.0, 18.0, 8.0),
				Margin = new Thickness(10.0, 0.0, 0.0, 0.0),
				IsDefault = (r == def),
				IsCancel = cancel
			};
			if (primary && Application.Current?.TryFindResource(primaryStyle) is Style style)
			{
				button2.Style = style;
			}
			button2.Click += (object s, RoutedEventArgs e) =>
			{
				holder.Value = r;
				win.DialogResult = true;
			};
			actions.Children.Add(button2);
		}
	}
}
