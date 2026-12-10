using System;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class NetMonitorWindow : Window
{
	private static NetMonitorWindow _open;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static void ShowOrActivate(Window from)
	{
		if (_open != null)
		{
			if (_open.WindowState == WindowState.Minimized)
			{
				_open.WindowState = WindowState.Normal;
			}
			_open.Activate();
		}
		else
		{
			_open = new NetMonitorWindow(from);
			_open.Closed += (object? _, EventArgs __) =>
			{
				_open = null;
			};
			_open.Show();
		}
	}

	private NetMonitorWindow(Window from)
	{
		Rect workArea = SystemParameters.WorkArea;
		Width = Math.Max(900.0, workArea.Width * 0.92);
		Height = Math.Max(600.0, workArea.Height * 0.92);
		MinWidth = 900.0;
		MinHeight = 560.0;
		WindowStartupLocation = WindowStartupLocation.CenterScreen;
		if (from?.Icon != null)
		{
			Icon = from.Icon;
		}
		SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		NetMonitorPanel panel = new NetMonitorPanel
		{
			Margin = new Thickness(16.0, 12.0, 16.0, 12.0)
		};
		Content = panel;
		if (LanguageManager.IsEnglish)
		{
			Loaded += (object _, RoutedEventArgs __) =>
			{
				ToolsI18n.Apply(panel, english: true);
			};
		}
	}

	public static FrameworkElement Placeholder(Window from)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(24.0),
			VerticalAlignment = VerticalAlignment.Top
		};
		TextBlock textBlock = new TextBlock
		{
			Text = L("Giám sát mạng", "Network monitor"),
			FontSize = 22.0,
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		TextBlock textBlock2 = new TextBlock
		{
			Text = L("Giám sát mạng mở trong cửa sổ riêng cho rộng. Đóng cửa sổ đó thì dừng giám sát.", "Network monitor opens in its own window for more room. Closing that window stops monitoring."),
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		Button button = new Button
		{
			Content = L("Mở cửa sổ Giám sát mạng", "Open Network Monitor Window"),
			HorizontalAlignment = HorizontalAlignment.Left,
			Padding = new Thickness(16.0, 6.0, 16.0, 6.0)
		};
		button.Click += (object _, RoutedEventArgs __) =>
		{
			ShowOrActivate(from);
		};
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(textBlock2);
		stackPanel.Children.Add(button);
		return stackPanel;
	}
}
