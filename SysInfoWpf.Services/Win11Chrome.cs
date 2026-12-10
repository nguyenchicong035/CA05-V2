using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace SysInfoWpf.Services;

public static class Win11Chrome
{
	private struct MARGINS
	{
		public int L;

		public int R;

		public int T;

		public int B;
	}

	private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

	private const int DWMSBT_NONE = 1;

	private const int DWMSBT_MAINWINDOW = 2;

	private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

	private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

	private const int DWMWCP_ROUND = 2;

	private static bool _registered;

	public static bool MicaSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621);

	private static bool MicaOn
	{
		get
		{
			if (MicaSupported)
			{
				return AppSettings.UseMica;
			}
			return false;
		}
	}

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);

	[DllImport("dwmapi.dll")]
	private static extern int DwmExtendFrameIntoClientArea(nint hwnd, ref MARGINS m);

	private static void TintForMica()
	{
	}

	public static void ApplyAll()
	{
		try
		{
			if (!MicaOn)
			{
				ThemeManager.ApplyTheme(ThemeManager.CurrentId, save: false);
			}
			else
			{
				TintForMica();
			}
			foreach (Window window in Application.Current.Windows)
			{
				Apply(window);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Win11Chrome.ApplyAll", ex);
		}
	}

	public static void Register()
	{
		if (_registered)
		{
			return;
		}
		_registered = true;
		try
		{
			EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, (RoutedEventHandler)((object s, RoutedEventArgs e) =>
			{
				Apply(s as Window);
			}));
			ThemeManager.Changed += () =>
			{
				try
				{
					TintForMica();
					foreach (Window window in Application.Current.Windows)
					{
						Apply(window);
					}
				}
				catch (Exception ex2)
				{
					Diag.Silent("Win11Chrome.Catch", ex2);
				}
			};
			TintForMica();
		}
		catch (Exception ex)
		{
			Diag.Silent("Win11Chrome.Register", ex);
		}
	}

	public static void Apply(Window w)
	{
		if (w == null || w.AllowsTransparency)
		{
			return;
		}
		try
		{
			nint handle = new WindowInteropHelper(w).Handle;
			if (handle != IntPtr.Zero)
			{
				int value = 2;
				DwmSetWindowAttribute(handle, 33, ref value, 4);
				int value2 = (ThemeManager.IsDark ? 1 : 0);
				DwmSetWindowAttribute(handle, 20, ref value2, 4);
				if (MicaSupported)
				{
					int value3 = ((!MicaOn || w != Application.Current?.MainWindow) ? 1 : 2);
					w.SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
					DwmSetWindowAttribute(handle, 38, ref value3, 4);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Win11Chrome.Catch", ex);
		}
	}
}
