using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using SysInfoWpf.Services.Phien5;

namespace SysInfoWpf.Controls.Wizard;

public static class WheelRouter
{
	private static readonly ConditionalWeakTable<Window, object> _hooked = new ConditionalWeakTable<Window, object>();

	private static WeakReference<ScrollViewer> _lastSv;

	private static double _lastTarget = double.NaN;

	private static double _lastSeen;

	public static void AttachTo(DependencyObject element)
	{
		if (element != null)
		{
			Window window = Window.GetWindow(element);
			if (window != null)
			{
				Attach(window);
			}
		}
	}

	public static void Attach(Window w)
	{
		if (w != null && !_hooked.TryGetValue(w, out var _))
		{
			_hooked.Add(w, new object());
			w.PreviewMouseWheel += OnWheel;
		}
	}

	private static void OnWheel(object sender, MouseWheelEventArgs e)
	{
		if (e.Handled || e.Delta == 0 || (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0 || !(sender is Window window) || !(e.OriginalSource is DependencyObject dependencyObject))
		{
			return;
		}
		Visual visual = FirstVisual(dependencyObject);
		if (visual == null || PresentationSource.FromVisual(visual)?.RootVisual != window)
		{
			return;
		}
		ScrollViewer scrollViewer = null;
		for (DependencyObject dependencyObject2 = dependencyObject; dependencyObject2 != null; dependencyObject2 = Parent(dependencyObject2))
		{
			if (dependencyObject2 is ComboBox { IsDropDownOpen: not false })
			{
				return;
			}
			if (dependencyObject2 is ScrollViewer scrollViewer2 && WheelRoute.CanScroll(scrollViewer2.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled, scrollViewer2.ScrollableHeight, scrollViewer2.VerticalOffset, e.Delta))
			{
				scrollViewer = scrollViewer2;
				break;
			}
		}
		if (scrollViewer != null)
		{
			ScrollBy(scrollViewer, e.Delta);
			e.Handled = true;
		}
	}

	internal static void ScrollBy(ScrollViewer sv, int delta)
	{
		int wheelScrollLines = SystemParameters.WheelScrollLines;
		int num = WheelRoute.Notches(delta);
		if (wheelScrollLines < 0)
		{
			for (int i = 0; i < num; i++)
			{
				if (delta > 0)
				{
					sv.PageUp();
				}
				else
				{
					sv.PageDown();
				}
			}
			return;
		}
		if (sv.CanContentScroll)
		{
			int num2 = num * ((wheelScrollLines == 0) ? 3 : wheelScrollLines);
			for (int j = 0; j < num2; j++)
			{
				if (delta > 0)
				{
					sv.LineUp();
				}
				else
				{
					sv.LineDown();
				}
			}
			return;
		}
		double num3 = sv.VerticalOffset;
		if (_lastSv != null && _lastSv.TryGetTarget(out var target) && target == sv && !double.IsNaN(_lastTarget) && num3 == _lastSeen)
		{
			num3 = _lastTarget;
		}
		double num4 = WheelScrollMath.NextOffset(num3, sv.ScrollableHeight, sv.ViewportHeight, delta, wheelScrollLines);
		_lastSv = new WeakReference<ScrollViewer>(sv);
		_lastSeen = sv.VerticalOffset;
		_lastTarget = num4;
		sv.ScrollToVerticalOffset(num4);
	}

	private static Visual FirstVisual(DependencyObject d)
	{
		while (d != null && !(d is Visual))
		{
			d = LogicalTreeHelper.GetParent(d);
		}
		return d as Visual;
	}

	private static DependencyObject Parent(DependencyObject d)
	{
		if (d is Visual || d is Visual3D)
		{
			return VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d);
		}
		return LogicalTreeHelper.GetParent(d);
	}
}
