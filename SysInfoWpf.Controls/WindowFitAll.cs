using System;
using System.Windows;
using SysInfoWpf.Services;
using SysInfoWpf.Views;

namespace SysInfoWpf.Controls;

internal static class WindowFitAll
{
	private static bool _registered;

	public static void Register()
	{
		if (!_registered)
		{
			_registered = true;
			EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, (RoutedEventHandler)((object s, RoutedEventArgs _) =>
			{
				Apply(s as Window);
			}));
		}
	}

	private static void Apply(Window w)
	{
		try
		{
			if (w == null || w is MainWindow || w.Left < -10000.0 || w.Top < -10000.0 || w is CustomTrayDockWindow || w is DisplayTestWindow)
			{
				return;
			}
			DialogSizing.ClampMinSize(w);
			DialogSizing.ClampMaxSize(w);
			if (w.WindowState != WindowState.Normal || double.IsNaN(w.Left) || double.IsNaN(w.Top))
			{
				return;
			}
			Rect workAreaDips = DialogSizing.GetWorkAreaDips(w);
			double num = Math.Min(w.ActualWidth, w.MaxWidth);
			double num2 = Math.Min(w.ActualHeight, w.MaxHeight);
			if (num > 0.0 && num2 > 0.0)
			{
				double num3 = Math.Max(workAreaDips.Left, Math.Min(w.Left, workAreaDips.Right - num));
				double num4 = Math.Max(workAreaDips.Top, Math.Min(w.Top, workAreaDips.Bottom - num2));
				if (Math.Abs(num3 - w.Left) > 0.5)
				{
					w.Left = num3;
				}
				if (Math.Abs(num4 - w.Top) > 0.5)
				{
					w.Top = num4;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("WindowFitAll", ex);
		}
	}
}
