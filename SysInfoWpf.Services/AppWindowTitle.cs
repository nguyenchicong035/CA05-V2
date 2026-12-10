using System;
using System.Collections;
using System.ComponentModel;
using System.Windows;

namespace SysInfoWpf.Services;

public static class AppWindowTitle
{
	private static string _text = "";

	private static bool _installed;

	private static readonly DependencyPropertyDescriptor TitleDesc = DependencyPropertyDescriptor.FromProperty(Window.TitleProperty, typeof(Window));

	public static string Text => _text;

	public static void Install()
	{
		if (_installed)
		{
			return;
		}
		_installed = true;
		EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, (RoutedEventHandler)((object s, RoutedEventArgs _) =>
		{
			Window w = s as Window;
			if (w != null)
			{
				Apply(w);
				TitleDesc.AddValueChanged(w, OnTitleChanged);
				w.Closed += (object? obj, EventArgs __) =>
				{
					TitleDesc.RemoveValueChanged(w, OnTitleChanged);
				};
			}
		}));
	}

	public static void Set(string title)
	{
		_text = title ?? "";
		try
		{
			IEnumerable enumerable = Application.Current?.Windows;
			foreach (Window item in enumerable ?? Array.Empty<Window>())
			{
				Apply(item);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AppWindowTitle.Set", ex);
		}
	}

	private static void OnTitleChanged(object sender, EventArgs e)
	{
		if (sender is Window w)
		{
			Apply(w);
		}
	}

	private static void Apply(Window w)
	{
		if (_text.Length > 0 && !string.Equals(w.Title, _text, StringComparison.Ordinal))
		{
			w.Title = _text;
		}
	}
}
