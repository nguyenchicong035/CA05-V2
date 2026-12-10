using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SysInfoWpf.Models;
using SysInfoWpf.Services;

namespace SysInfoWpf.Controls;

public static class GuessFlyout
{
	private const int OpenDelayMs = 300;

	private const int CloseDelayMs = 350;

	private static Popup _popup;

	private static Grid _root;

	private static ContentControl _content;

	private static FrameworkElement _anchor;

	private static FrameworkElement _pending;

	private static bool _pinned;

	private static DispatcherTimer _openTimer;

	private static DispatcherTimer _closeTimer;

	public static readonly DependencyProperty HoverOpenProperty = DependencyProperty.RegisterAttached("HoverOpen", typeof(bool), typeof(GuessFlyout), new PropertyMetadata(false, OnHoverOpenChanged));

	private static bool IsOpen
	{
		get
		{
			if (_popup != null)
			{
				return _popup.IsOpen;
			}
			return false;
		}
	}

	public static bool GetHoverOpen(DependencyObject d)
	{
		return (bool)d.GetValue(HoverOpenProperty);
	}

	public static void SetHoverOpen(DependencyObject d, bool value)
	{
		d.SetValue(HoverOpenProperty, value);
	}

	private static void OnHoverOpenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
	{
		if (d is FrameworkElement frameworkElement)
		{
			frameworkElement.MouseEnter -= Owner_MouseEnter;
			frameworkElement.MouseLeave -= Owner_MouseLeave;
			frameworkElement.Unloaded -= Owner_Unloaded;
			if ((bool)e.NewValue)
			{
				frameworkElement.MouseEnter += Owner_MouseEnter;
				frameworkElement.MouseLeave += Owner_MouseLeave;
				frameworkElement.Unloaded += Owner_Unloaded;
			}
		}
	}

	private static void Owner_MouseEnter(object sender, MouseEventArgs e)
	{
		if (sender is FrameworkElement frameworkElement)
		{
			EnsureTimers();
			if (_anchor == frameworkElement && IsOpen)
			{
				_closeTimer.Stop();
			}
			else if ((!_pinned || !IsOpen) && e.LeftButton != MouseButtonState.Pressed)
			{
				_pending = frameworkElement;
				_openTimer.Stop();
				_openTimer.Start();
			}
		}
	}

	private static void Owner_MouseLeave(object sender, MouseEventArgs e)
	{
		if (_pending == sender)
		{
			_openTimer?.Stop();
			_pending = null;
		}
		if (_anchor == sender && IsOpen && !_pinned)
		{
			RestartClose();
		}
	}

	private static void Owner_Unloaded(object sender, RoutedEventArgs e)
	{
		if (_pending == sender)
		{
			_openTimer?.Stop();
			_pending = null;
		}
		if (_anchor == sender)
		{
			Close();
		}
	}

	private static void EnsureTimers()
	{
		if (_openTimer != null)
		{
			return;
		}
		_openTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(300L)
		};
		_openTimer.Tick += (object? s, EventArgs e) =>
		{
			_openTimer.Stop();
			FrameworkElement pending = _pending;
			_pending = null;
			if (pending == null || !pending.IsMouseOver || !pending.IsVisible)
			{
				return;
			}
			try
			{
				GuessDetail guessDetail = (pending.DataContext as IGuessSource)?.BuildGuessDetail();
				if (guessDetail != null)
				{
					Show(pending, guessDetail, pinned: false);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("GuessFlyout.HoverOpen", ex);
			}
		};
		_closeTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(350L)
		};
		_closeTimer.Tick += (object? s, EventArgs e) =>
		{
			_closeTimer.Stop();
			if (!_pinned && IsOpen)
			{
				bool num = _anchor != null && _anchor.IsMouseOver;
				bool flag = _root != null && _root.IsMouseOver;
				if (!num && !flag)
				{
					Close();
				}
			}
		};
	}

	private static void RestartClose()
	{
		EnsureTimers();
		_closeTimer.Stop();
		_closeTimer.Start();
	}

	public static void Show(FrameworkElement anchor, GuessDetail detail, bool pinned)
	{
		Show(anchor, detail, pinned, null);
	}

	public static void Show(FrameworkElement anchor, object content, bool pinned, object owner)
	{
		if (anchor == null || content == null)
		{
			return;
		}
		EnsurePopup();
		EnsureTimers();
		_closeTimer.Stop();
		HnqaDetailHost.Close(_popup);
		if (content is HnqaTip hnqaTip)
		{
			hnqaTip.FitToScreen(anchor);
			_content.ContentTemplate = FindTemplate("HnqaHelpCard");
		}
		else
		{
			if (!(content is GuessDetail guessDetail))
			{
				return;
			}
			guessDetail.BodyMaxHeight = HnqaTip.ScreenBodyMaxHeight(anchor);
			_content.ContentTemplate = FindTemplate("HnqaGuessCard");
		}
		_content.Content = content;
		_anchor = anchor;
		_pinned = pinned;
		if (anchor is GuessBadge || anchor is HelpDot || anchor is GuessPill)
		{
			_popup.Placement = PlacementMode.Bottom;
			_popup.HorizontalOffset = -14.0;
			_popup.VerticalOffset = -14.0;
		}
		else
		{
			_popup.Placement = PlacementMode.MousePoint;
			_popup.HorizontalOffset = -6.0;
			_popup.VerticalOffset = -4.0;
		}
		_popup.PlacementTarget = anchor;
		HnqaDetailHost.Open(_popup, owner ?? anchor);
	}

	private static DataTemplate FindTemplate(string key)
	{
		return ((Application.Current != null) ? Application.Current.TryFindResource(key) : null) as DataTemplate;
	}

	public static void Close()
	{
		_closeTimer?.Stop();
		_pinned = false;
		_anchor = null;
		if (_popup != null)
		{
			HnqaDetailHost.Close(_popup);
		}
	}

	private static void EnsurePopup()
	{
		if (_popup != null)
		{
			return;
		}
		_content = new ContentControl
		{
			Focusable = false,
			IsTabStop = false
		};
		_content.ContentTemplate = FindTemplate("HnqaGuessCard");
		_root = new Grid
		{
			Focusable = true,
			UseLayoutRounding = true,
			SnapsToDevicePixels = true
		};
		TextOptions.SetTextFormattingMode(_root, TextFormattingMode.Ideal);
		TextOptions.SetTextRenderingMode(_root, TextRenderingMode.ClearType);
		if (((Application.Current != null) ? Application.Current.TryFindResource("TipFont") : null) is FontFamily value)
		{
			TextElement.SetFontFamily(_root, value);
		}
		_root.Children.Add(_content);
		_root.CommandBindings.Add(new CommandBinding(ApplicationCommands.Close, (object s, ExecutedRoutedEventArgs e) =>
		{
			Close();
			e.Handled = true;
		}));
		_root.CommandBindings.Add(new CommandBinding(NavigationCommands.Search, (object s, ExecutedRoutedEventArgs e) =>
		{
			string text = e.Parameter as string;
			if (!string.IsNullOrWhiteSpace(text))
			{
				InfoRow.OpenExternal(text);
			}
			e.Handled = true;
		}, (object s, CanExecuteRoutedEventArgs e) =>
		{
			e.CanExecute = !string.IsNullOrWhiteSpace(e.Parameter as string);
			e.Handled = true;
		}));
		_root.CommandBindings.Add(new CommandBinding(NavigationCommands.Refresh, (object s, ExecutedRoutedEventArgs e) =>
		{
			AppTelemetryService.SyncHardwareDataNow();
			Close();
			e.Handled = true;
		}));
		_root.AddHandler(UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnPreviewMouseWheel), handledEventsToo: true);
		_root.MouseEnter += (object s, MouseEventArgs e) =>
		{
			_closeTimer?.Stop();
		};
		_root.MouseLeave += (object s, MouseEventArgs e) =>
		{
			if (!_pinned)
			{
				RestartClose();
			}
		};
		_popup = new Popup
		{
			AllowsTransparency = true,
			StaysOpen = true,
			Placement = PlacementMode.Bottom,
			PopupAnimation = PopupAnimation.Fade,
			Child = _root
		};
		_popup.Closed += (object? s, EventArgs e) =>
		{
			_pinned = false;
			_anchor = null;
		};
	}

	private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		ScrollViewer scrollViewer = FindScrollViewer(sender as DependencyObject);
		scrollViewer?.ScrollToVerticalOffset(scrollViewer.VerticalOffset - (double)e.Delta / 2.0);
		e.Handled = true;
	}

	private static ScrollViewer FindScrollViewer(DependencyObject d)
	{
		if (d == null)
		{
			return null;
		}
		if (d is ScrollViewer result)
		{
			return result;
		}
		int childrenCount = VisualTreeHelper.GetChildrenCount(d);
		for (int i = 0; i < childrenCount; i++)
		{
			ScrollViewer scrollViewer = FindScrollViewer(VisualTreeHelper.GetChild(d, i));
			if (scrollViewer != null)
			{
				return scrollViewer;
			}
		}
		return null;
	}
}
