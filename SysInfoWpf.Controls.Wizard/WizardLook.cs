using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace SysInfoWpf.Controls.Wizard;

internal static class WizardLook
{
	internal static ResourceDictionary Resources()
	{
		ResourceDictionary resourceDictionary = new ResourceDictionary();
		if (Application.Current?.TryFindResource("HubBtnMain") != null)
		{
			return resourceDictionary;
		}
		ResourceDictionary resourceDictionary2 = new ResourceDictionary
		{
			Source = new Uri("pack://application:,,,/CA05;component/Themes/Theme.xaml")
		};
		string[] array = new string[5] { "HubNavItem", "HubBtnMain", "HubBtnSoft", "HubBtnDanger", "HubBtnDangerMain" };
		foreach (string key in array)
		{
			resourceDictionary[key] = resourceDictionary2[key];
		}
		return resourceDictionary;
	}

	internal static T Muted<T>(T t) where T : FrameworkElement
	{
		t.SetResourceReference(TextElement.ForegroundProperty, "TextMutedBrush");
		return t;
	}

	internal static Border Pill(string text, string bg, string fg, string border = null)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, fg);
		Border border2 = new Border
		{
			Child = textBlock,
			CornerRadius = new CornerRadius(11.0),
			Padding = new Thickness(10.0, 3.0, 10.0, 4.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			BorderThickness = new Thickness((border != null) ? 1 : 0)
		};
		border2.SetResourceReference(Border.BackgroundProperty, bg);
		if (border != null)
		{
			border2.SetResourceReference(Border.BorderBrushProperty, border);
		}
		return border2;
	}

	internal static Border InfoBox(string title, string body)
	{
		StackPanel stackPanel = new StackPanel();
		TextBlock textBlock = new TextBlock
		{
			Text = title,
			FontSize = 13.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		};
		TextBlock textBlock2 = new TextBlock
		{
			Text = body,
			FontSize = 13.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "HubInfoFg");
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "HubInfoFg");
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(textBlock2);
		Border border = new Border();
		border.Child = stackPanel;
		border.CornerRadius = new CornerRadius(14.0);
		border.Padding = new Thickness(16.0, 12.0, 16.0, 14.0);
		border.BorderThickness = new Thickness(1.0);
		border.SetResourceReference(Border.BackgroundProperty, "HubInfoBg");
		border.SetResourceReference(Border.BorderBrushProperty, "HubInfoBorderBrush");
		return border;
	}

	internal static Border Bar(UIElement child, Thickness padding, Thickness border)
	{
		Border border2 = new Border();
		border2.Child = child;
		border2.Padding = padding;
		border2.BorderThickness = border;
		border2.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border2.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		return border2;
	}
}
