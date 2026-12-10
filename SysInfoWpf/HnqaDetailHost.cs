using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using SysInfoWpf.Services;

namespace SysInfoWpf;

public static class HnqaDetailHost
{
	private static Popup _current;

	private static object _owner;

	private static object _suppress;

	private static bool _hooked;

	private static readonly HashSet<Window> _windows = new HashSet<Window>();

	public static bool IsOpen
	{
		get
		{
			if (_current != null)
			{
				return _current.IsOpen;
			}
			return false;
		}
	}

	public static void Open(Popup popup, object owner)
	{
		if (popup != null)
		{
			EnsureHooked();
			if (_current != null)
			{
				Close();
			}
			HookWindow(popup);
			_current = popup;
			_owner = owner;
			popup.StaysOpen = true;
			popup.IsOpen = true;
		}
	}

	public static void Close()
	{
		Popup current = _current;
		_current = null;
		_owner = null;
		if (current != null && current.IsOpen)
		{
			current.IsOpen = false;
		}
	}

	public static void Close(Popup popup)
	{
		if (popup != null)
		{
			if (popup == _current)
			{
				Close();
			}
			else if (popup.IsOpen)
			{
				popup.IsOpen = false;
			}
		}
	}

	public static bool IsSuppressed(object owner)
	{
		if (_suppress != null)
		{
			return _suppress == owner;
		}
		return false;
	}

	private static void EnsureHooked()
	{
		if (_hooked)
		{
			return;
		}
		_hooked = true;
		EventManager.RegisterClassHandler(typeof(UIElement), Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler(OnMouseDown), handledEventsToo: true);
		EventManager.RegisterClassHandler(typeof(UIElement), Mouse.PreviewMouseUpEvent, new MouseButtonEventHandler(OnMouseUp), handledEventsToo: true);
		EventManager.RegisterClassHandler(typeof(UIElement), Mouse.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnMouseWheel), handledEventsToo: true);
		EventManager.RegisterClassHandler(typeof(UIElement), Keyboard.PreviewKeyDownEvent, new KeyEventHandler(OnKeyDown), handledEventsToo: true);
		if (Application.Current != null)
		{
			Application.Current.Deactivated += delegate
			{
				Close();
			};
		}
	}

	private static void HookWindow(Popup popup)
	{
		Window w = null;
		try
		{
			w = Window.GetWindow(popup);
		}
		catch (Exception ex)
		{
			Diag.Silent("HnqaDetailHost.Catch", ex);
		}
		if (w == null && popup.PlacementTarget != null)
		{
			w = Window.GetWindow(popup.PlacementTarget);
		}
		if (w == null && Application.Current != null)
		{
			w = Application.Current.MainWindow;
		}
		if (w != null && _windows.Add(w))
		{
			w.Deactivated += delegate
			{
				Close();
			};
			w.LocationChanged += delegate
			{
				Close();
			};
			w.SizeChanged += delegate
			{
				Close();
			};
			w.StateChanged += delegate
			{
				Close();
			};
			w.Closed += delegate
			{
				Close();
				_windows.Remove(w);
			};
		}
	}

	private static bool IsInside(DependencyObject d)
	{
		Popup current = _current;
		if (current == null || current.Child == null)
		{
			return false;
		}
		while (d != null)
		{
			if (d == current.Child)
			{
				return true;
			}
			d = ((!(d is Visual) && !(d is Visual3D)) ? LogicalTreeHelper.GetParent(d) : VisualTreeHelper.GetParent(d));
		}
		return false;
	}

	private static void OnMouseDown(object sender, MouseButtonEventArgs e)
	{
		if (_current != null && !IsInside(e.OriginalSource as DependencyObject))
		{
			_suppress = _owner;
			Close();
		}
	}

	private static void OnMouseUp(object sender, MouseButtonEventArgs e)
	{
		if (_suppress != null)
		{
			Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, (Action)(() =>
			{
				_suppress = null;
			}));
		}
	}

	private static void OnMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (_current != null && !IsInside(e.OriginalSource as DependencyObject))
		{
			Close();
		}
	}

	private static void OnKeyDown(object sender, KeyEventArgs e)
	{
		if (_current != null && e.Key == Key.Escape)
		{
			Close();
			e.Handled = true;
		}
	}
}
