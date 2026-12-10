using System;
using System.Windows;
using System.Windows.Media;
using SysInfoWpf.Services;

namespace SysInfoWpf;

public static class HnqaDpi
{
	private static bool _installed;

	public static void Install()
	{
		if (!_installed)
		{
			_installed = true;
			EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnWindowLoaded));
		}
	}

	private static void OnWindowLoaded(object sender, RoutedEventArgs e)
	{
		if (!(sender is Window window) || e.OriginalSource != window)
		{
			return;
		}
		try
		{
			Apply(window, VisualTreeHelper.GetDpi(window));
			window.DpiChanged -= OnDpiChanged;
			window.DpiChanged += OnDpiChanged;
		}
		catch (Exception ex)
		{
			Diag.Silent("HnqaDpi.Catch", ex);
		}
	}

	private static void OnDpiChanged(object sender, DpiChangedEventArgs e)
	{
		if (!(sender is Window w))
		{
			return;
		}
		try
		{
			Apply(w, e.NewDpi);
		}
		catch (Exception ex)
		{
			Diag.Silent("HnqaDpi.Catch", ex);
		}
	}

	private static void Apply(Window w, DpiScale dpi)
	{
		if (TextOptions.GetTextFormattingMode(w) != TextFormattingMode.Ideal)
		{
			TextOptions.SetTextFormattingMode(w, TextFormattingMode.Ideal);
		}
		if (TextOptions.GetTextRenderingMode(w) != TextRenderingMode.ClearType)
		{
			TextOptions.SetTextRenderingMode(w, TextRenderingMode.ClearType);
		}
	}
}
