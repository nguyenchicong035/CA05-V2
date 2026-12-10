using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

internal sealed class ToolsFluentDialog : Window
{
	public static bool ShowConfirm(Window owner, string title, string subtitle, string bodyText, string okText = "Đồng ý thực hiện", bool isDanger = false, string cancelText = null)
	{
		return new ToolsFluentDialog(owner, title, subtitle, bodyText, okText, showCancel: true, isDanger, cancelText).ShowDialog() == true;
	}

	public static void ShowAlert(Window owner, string title, string subtitle, string bodyText, bool isWarning = true)
	{
		new ToolsFluentDialog(owner, title, subtitle, bodyText, "Đã hiểu", showCancel: false, isWarning).ShowDialog();
	}

	private ToolsFluentDialog(Window owner, string title, string subtitle, string bodyText, string okText, bool showCancel, bool isWarningOrDanger, string cancelText = null)
	{
		bool flag = Regex.IsMatch(title + " " + subtitle + " " + okText, "(?i)xóa|xóa|dọn|thùng rác|gỡ|delete|clean|recycle|remove");
		title = LanguageManager.Translate(title ?? "");
		subtitle = LanguageManager.Translate(subtitle ?? "");
		bodyText = LanguageManager.Translate(bodyText ?? "");
		okText = LanguageManager.Translate(okText ?? "");
		Owner = owner;
		Title = title;
		Width = 620.0;
		MinWidth = 540.0;
		SizeToContent = SizeToContent.Height;
		ResizeMode = ResizeMode.NoResize;
		WindowStartupLocation = ((owner == null) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner);
		ShowInTaskbar = false;
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		Backdrop.AttachTo(this);
		DialogSizing.ClampMaxSize(this);
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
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
				Opacity = 0.3
			}
		};
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "GlassRimBrush");
		DockPanel dockPanel = (DockPanel)(border.Child = new DockPanel());
		Content = border;
		Border border2 = new Border
		{
			BorderThickness = new Thickness(0.0, 1.0, 0.0, 0.0),
			Padding = new Thickness(24.0, 14.0, 24.0, 14.0),
			CornerRadius = new CornerRadius(0.0, 0.0, 14.0, 14.0)
		};
		border2.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border2.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		StackPanel stackPanel = new StackPanel();
		TextBlock textBlock = new TextBlock
		{
			Text = LanguageManager.Translate((!showCancel) ? "Nhấn Esc hoặc Đã hiểu để đóng thông báo." : (flag ? "Lưu ý: thao tác xóa KHÔNG hoàn tác được — hãy đọc kỹ trước khi đồng ý." : (isWarningOrDanger ? "Thao tác nhạy cảm — hãy đọc kỹ nội dung ở trên trước khi đồng ý." : "Mọi thay đổi đều có bản sao lưu để hoàn tác an toàn."))),
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock);
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		if (showCancel)
		{
			Button button = new Button
			{
				Content = LanguageManager.Translate(cancelText ?? "Hủy bỏ"),
				MinWidth = 108.0,
				MinHeight = 38.0,
				Padding = new Thickness(18.0, 8.0, 18.0, 8.0),
				Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
				FontWeight = FontWeights.SemiBold,
				IsCancel = true
			};
			button.Click += (object s, RoutedEventArgs e) =>
			{
				DialogResult = false;
				Close();
			};
			wrapPanel.Children.Add(button);
		}
		Button button2 = new Button
		{
			Content = okText,
			MinWidth = 148.0,
			MinHeight = 38.0,
			Padding = new Thickness(20.0, 8.0, 20.0, 8.0),
			FontWeight = FontWeights.SemiBold,
			IsDefault = true
		};
		if (Application.Current?.TryFindResource((isWarningOrDanger & showCancel) ? "PrimaryButton" : "PrimaryButton") is Style style)
		{
			button2.Style = style;
		}
		button2.Click += (object s, RoutedEventArgs e) =>
		{
			DialogResult = true;
			Close();
		};
		wrapPanel.Children.Add(button2);
		stackPanel.Children.Add(wrapPanel);
		border2.Child = stackPanel;
		DockPanel.SetDock(border2, Dock.Bottom);
		dockPanel.Children.Add(border2);
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(24.0, 20.0, 24.0, 18.0)
		};
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0),
			Background = Brushes.Transparent
		};
		dockPanel2.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			if (e.ButtonState == MouseButtonState.Pressed)
			{
				try
				{
					DragMove();
				}
				catch
				{
				}
			}
		};
		Border border3 = new Border
		{
			Width = 44.0,
			Height = 44.0,
			CornerRadius = new CornerRadius(8.0),
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top,
			BorderThickness = new Thickness(1.0)
		};
		border3.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border3.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		border3.Child = new Image
		{
			Width = 26.0,
			Height = 26.0,
			Source = Icons.Get(isWarningOrDanger ? "warn" : "sec")
		};
		DockPanel.SetDock(border3, Dock.Left);
		dockPanel2.Children.Add(border3);
		Button button3 = new Button
		{
			Content = "✕",
			FontSize = 13.0,
			Width = 32.0,
			Height = 32.0,
			Padding = new Thickness(0.0),
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0.0),
			VerticalAlignment = VerticalAlignment.Top,
			Cursor = Cursors.Hand,
			IsTabStop = false
		};
		button3.SetResourceReference(Control.ForegroundProperty, "TextMutedBrush");
		button3.Click += (object s, RoutedEventArgs e) =>
		{
			DialogResult = false;
			Close();
		};
		DockPanel.SetDock(button3, Dock.Right);
		dockPanel2.Children.Add(button3);
		StackPanel stackPanel3 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock textBlock2 = new TextBlock
		{
			Text = title,
			FontSize = 18.0,
			FontWeight = FontWeights.Bold,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel3.Children.Add(textBlock2);
		if (!string.IsNullOrWhiteSpace(subtitle))
		{
			TextBlock textBlock3 = new TextBlock
			{
				Text = subtitle,
				FontSize = 13.0,
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0),
				TextWrapping = TextWrapping.Wrap
			};
			textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			stackPanel3.Children.Add(textBlock3);
		}
		dockPanel2.Children.Add(stackPanel3);
		stackPanel2.Children.Add(dockPanel2);
		Border border4 = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(16.0, 14.0, 16.0, 14.0)
		};
		border4.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border4.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		TextBlock textBlock4 = new TextBlock
		{
			Text = bodyText,
			FontSize = 13.8,
			LineHeight = 21.5,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock4.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		border4.Child = textBlock4;
		stackPanel2.Children.Add(border4);
		dockPanel.Children.Add(new ScrollViewer
		{
			Content = stackPanel2,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			MaxHeight = SystemParameters.WorkArea.Height * 0.78
		});
		PreviewKeyDown += (object s, KeyEventArgs e) =>
		{
			if (e.Key == Key.Escape)
			{
				DialogResult = false;
				Close();
				e.Handled = true;
			}
		};
	}
}
