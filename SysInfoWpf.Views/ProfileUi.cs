using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Profiles;

namespace SysInfoWpf.Views;

internal static class ProfileUi
{
	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static void Style(Window w)
	{
		w.Resources.MergedDictionaries.Add(InstallHubWindow.LookResources());
		w.SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		w.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			w.FontFamily = fontFamily;
		}
	}

	public static TextBlock Text(string s, double size = 13.0, bool bold = false, bool muted = false)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = s,
			FontSize = size,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 2.0, 0.0, 2.0)
		};
		if (bold)
		{
			textBlock.FontWeight = FontWeights.SemiBold;
		}
		if (muted)
		{
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		}
		return textBlock;
	}

	public static Button Btn(string s, bool main, Action click)
	{
		Button button = new Button
		{
			Content = s,
			MinWidth = 110.0,
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, main ? "HubBtnMain" : "HubBtnSoft");
		if (click != null)
		{
			button.Click += (object _, RoutedEventArgs __) =>
			{
				click();
			};
		}
		return button;
	}

	public static Border Box(UIElement child)
	{
		Border border = new Border();
		border.Child = child;
		border.BorderThickness = new Thickness(1.0);
		border.CornerRadius = new CornerRadius(8.0);
		border.Padding = new Thickness(12.0, 8.0, 12.0, 8.0);
		border.Margin = new Thickness(0.0, 6.0, 0.0, 6.0);
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		return border;
	}

	public static string StateName(ProfilePreviewState s)
	{
		return s switch
		{
			ProfilePreviewState.Present => L("Đã có", "Already installed"), 
			ProfilePreviewState.WillInstall => L("Sẽ cài", "Will install"), 
			ProfilePreviewState.WillUpdate => L("Sẽ cập nhật", "Will update"), 
			_ => L("Không áp dụng được", "Not applicable"), 
		};
	}

	public static string Counts(Profile p)
	{
		return L($"{p.Software.Count} phần mềm · {p.Settings.Count} thiết lập Windows{((p.Office != null) ? " · Office" : "")}", $"{p.Software.Count} apps · {p.Settings.Count} Windows settings{((p.Office != null) ? " · Office" : "")}");
	}
}
