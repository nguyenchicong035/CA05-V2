using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using SysInfoWpf.Controls;

namespace SysInfoWpf.Services.Ai;

internal static class AiLook
{
	public static readonly Color Violet = Color.FromRgb(124, 58, 237);

	public static readonly Color Blue = Color.FromRgb(37, 99, 235);

	public static readonly Color Pink = Color.FromRgb(219, 39, 119);

	public static readonly Geometry Sparkle = Freeze(Geometry.Parse("M12,0 C12.7,6.6 17.4,11.3 24,12 C17.4,12.7 12.7,17.4 12,24 C11.3,17.4 6.6,12.7 0,12 C6.6,11.3 11.3,6.6 12,0 Z"));

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static Geometry Freeze(Geometry g)
	{
		g.Freeze();
		return g;
	}

	public static LinearGradientBrush Gradient(double opacity = 1.0, bool frozen = true)
	{
		LinearGradientBrush linearGradientBrush = new LinearGradientBrush
		{
			StartPoint = new Point(0.0, 0.0),
			EndPoint = new Point(1.0, 1.0),
			Opacity = opacity
		};
		linearGradientBrush.GradientStops.Add(new GradientStop(Violet, 0.0));
		linearGradientBrush.GradientStops.Add(new GradientStop(Blue, 0.45));
		linearGradientBrush.GradientStops.Add(new GradientStop(Pink, 1.0));
		if (frozen)
		{
			linearGradientBrush.Freeze();
		}
		return linearGradientBrush;
	}

	public static Path SparkleIcon(double size, Brush fill = null)
	{
		return new Path
		{
			Data = Sparkle,
			Width = size,
			Height = size,
			Stretch = Stretch.Uniform,
			Fill = (fill ?? Gradient()),
			VerticalAlignment = VerticalAlignment.Center,
			SnapsToDevicePixels = true
		};
	}

	public static Border SuggestionTag()
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(SparkleIcon(9.0));
		TextBlock textBlock = new TextBlock
		{
			Text = L("Gợi ý AI", "AI suggestion"),
			FontSize = 11.0,
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(4.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel.Children.Add(textBlock);
		Border border = new Border
		{
			Child = stackPanel,
			CornerRadius = new CornerRadius(999.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(7.0, 1.0, 8.0, 2.0),
			Background = Gradient(0.13),
			BorderBrush = Gradient(0.55),
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Center,
			ToolTip = L("AI tìm ra mục này theo nghĩa câu bạn gõ (tên không khớp chữ).", "AI found this by the meaning of what you typed (the name does not match the text).")
		};
		AutomationProperties.SetName(border, L("Gợi ý AI", "AI suggestion"));
		return border;
	}

	public static FrameworkElement SectionHeader(string text)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(12.0, 10.0, 0.0, 4.0),
			Children = { (UIElement)SparkleIcon(11.0) }
		};
		LinearGradientBrush linearGradientBrush = new LinearGradientBrush(Color.FromRgb(139, 92, 246), Color.FromRgb(236, 72, 153), 0.0);
		linearGradientBrush.Freeze();
		stackPanel.Children.Add(new TextBlock
		{
			Text = text,
			FontSize = 11.0,
			FontWeight = FontWeights.Bold,
			Foreground = linearGradientBrush,
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		});
		return stackPanel;
	}

	public static Window DialogOwner(DependencyObject d)
	{
		Window window = ((d == null) ? null : Window.GetWindow(d));
		if (window is SpotlightSearch { Owner: not null } spotlightSearch)
		{
			window = spotlightSearch.Owner;
		}
		Window window2 = window;
		if (window2 == null)
		{
			Application current = Application.Current;
			if (current == null)
			{
				return null;
			}
			window2 = current.MainWindow;
		}
		return window2;
	}
}
