using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using SysInfoWpf.Controls;

namespace SysInfoWpf.Views;

public sealed class ConfirmDeleteWindow : Window
{
	public ConfirmDeleteWindow()
	{
		Title = "CA05 — Xác nhận thao tác Zalo";
		Width = 580.0;
		SizeToContent = SizeToContent.Height;
		MinWidth = 520.0;
		ResizeMode = ResizeMode.NoResize;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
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
				Opacity = 0.28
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
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		Button button = new Button
		{
			Content = "Hủy bỏ",
			MinWidth = 110.0,
			MinHeight = 38.0,
			Padding = new Thickness(18.0, 8.0, 18.0, 8.0),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			IsCancel = true
		};
		Button accept = new Button
		{
			Content = "Chuyển vào Thùng rác",
			MinWidth = 170.0,
			MinHeight = 38.0,
			Padding = new Thickness(18.0, 8.0, 18.0, 8.0),
			IsEnabled = false,
			IsDefault = true
		};
		if (Application.Current?.TryFindResource("DangerButton") is Style style)
		{
			accept.Style = style;
		}
		stackPanel.Children.Add(button);
		stackPanel.Children.Add(accept);
		border2.Child = stackPanel;
		DockPanel.SetDock(border2, Dock.Bottom);
		dockPanel.Children.Add(border2);
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(24.0, 22.0, 24.0, 20.0)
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
			VerticalAlignment = VerticalAlignment.Top
		};
		border3.SetResourceReference(Border.BackgroundProperty, "WarnBgBrush");
		border3.SetResourceReference(Border.BorderBrushProperty, "WarnBrush");
		border3.BorderThickness = new Thickness(1.0);
		TextBlock textBlock = new TextBlock
		{
			Text = "!",
			FontSize = 22.0,
			FontWeight = FontWeights.Bold,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "WarnBrush");
		border3.Child = textBlock;
		DockPanel.SetDock(border3, Dock.Left);
		dockPanel2.Children.Add(border3);
		StackPanel stackPanel3 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock textBlock2 = new TextBlock
		{
			Text = "Xác nhận lần cuối trước khi dọn Zalo",
			FontSize = 18.0,
			FontWeight = FontWeights.Bold
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		TextBlock textBlock3 = new TextBlock
		{
			Text = "Bảo vệ an toàn dữ liệu người dùng",
			FontSize = 12.5,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel3.Children.Add(textBlock2);
		stackPanel3.Children.Add(textBlock3);
		dockPanel2.Children.Add(stackPanel3);
		stackPanel2.Children.Add(dockPanel2);
		TextBlock textBlock4 = new TextBlock
		{
			Text = "Nhập chính xác cụm từ  XOA ZALO  vào ô bên dưới để xác nhận chuyển thư mục tệp đã nhận vào Thùng rác Windows. Bạn vẫn có thể khôi phục lại từ Thùng rác nếu cần.",
			TextWrapping = TextWrapping.Wrap,
			FontSize = 14.0,
			LineHeight = 21.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		textBlock4.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel2.Children.Add(textBlock4);
		TextBox input = new TextBox
		{
			Height = 40.0,
			FontSize = 15.0,
			FontWeight = FontWeights.SemiBold,
			Padding = new Thickness(10.0, 6.0, 10.0, 6.0),
			MaxLength = 8
		};
		stackPanel2.Children.Add(input);
		dockPanel.Children.Add(stackPanel2);
		input.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			accept.IsEnabled = string.Equals(input.Text?.Trim(), "XOA ZALO", StringComparison.Ordinal);
		};
		accept.Click += (object s, RoutedEventArgs e) =>
		{
			DialogResult = true;
			Close();
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			DialogResult = false;
			Close();
		};
		Loaded += (object s, RoutedEventArgs e) =>
		{
			input.Focus();
		};
	}
}
