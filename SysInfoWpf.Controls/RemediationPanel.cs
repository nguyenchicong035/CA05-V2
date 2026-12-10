using System;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Controls;

public static class RemediationPanel
{
	public static UIElement Build(NpuCheck c)
	{
		Remediation rem = ((c == null) ? null : NpuRemediation.For(c));
		if (rem == null)
		{
			return null;
		}
		Border detail = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(10.0, 8.0, 10.0, 8.0),
			Margin = new Thickness(0.0, 6.0, 0.0, 2.0),
			BorderThickness = new Thickness(1.0),
			Visibility = Visibility.Collapsed
		};
		detail.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		detail.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		StackPanel stackPanel = new StackPanel();
		TextBlock textBlock = new TextBlock
		{
			Text = "Nguyên nhân: " + rem.Cause,
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel.Children.Add(textBlock);
		TextBlock textBlock2 = new TextBlock
		{
			Text = "Cách sửa:",
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(0.0, 6.0, 0.0, 2.0)
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel.Children.Add(textBlock2);
		for (int i = 0; i < rem.Steps.Length; i++)
		{
			TextBlock textBlock3 = new TextBlock
			{
				Text = i + 1 + ". " + rem.Steps[i],
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 0.0, 0.0, 2.0)
			};
			textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			stackPanel.Children.Add(textBlock3);
		}
		if (rem.UpdateHint.Length > 0)
		{
			TextBlock textBlock4 = new TextBlock
			{
				Text = "Gợi ý: " + rem.UpdateHint,
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
			};
			textBlock4.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			stackPanel.Children.Add(textBlock4);
		}
		detail.Child = stackPanel;
		Button fixBtn = new Button
		{
			Content = "Cách sửa ▾",
			Padding = new Thickness(10.0, 4.0, 10.0, 4.0),
			Margin = new Thickness(0.0, 6.0, 8.0, 0.0),
			FontSize = 11.5,
			ToolTip = "Hiện nguyên nhân và các bước sửa lỗi này"
		};
		fixBtn.Click += (object s, RoutedEventArgs e) =>
		{
			bool flag = detail.Visibility != Visibility.Visible;
			detail.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			fixBtn.Content = (flag ? "Cách sửa ▴" : "Cách sửa ▾");
		};
		Button button = new Button
		{
			Content = "Tìm trên Google ↗",
			Padding = new Thickness(10.0, 4.0, 10.0, 4.0),
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			FontSize = 11.5,
			ToolTip = "Mở Google tìm: " + rem.SearchQuery
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				ShellLaunch.Open(NpuRemediation.GoogleSearchUrl(rem.SearchQuery));
			}
			catch (Exception)
			{
			}
		};
		WrapPanel element = new WrapPanel
		{
			Children = 
			{
				(UIElement)fixBtn,
				(UIElement)button
			}
		};
		return new StackPanel
		{
			Children = 
			{
				(UIElement)element,
				(UIElement)detail
			}
		};
	}
}
