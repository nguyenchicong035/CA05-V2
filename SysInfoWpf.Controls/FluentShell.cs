using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using SysInfoWpf.Services;

namespace SysInfoWpf.Controls;

public static class FluentShell
{
	public const string IconFont = "Segoe Fluent Icons, Segoe MDL2 Assets";

	private const uint WM_SYSCOMMAND = 274u;

	[DllImport("user32.dll")]
	private static extern nint SendMessage(nint hWnd, uint Msg, nint wParam, nint lParam);

	[DllImport("user32.dll")]
	private static extern bool ReleaseCapture();

	private static void BeginResize(Window w, int direction)
	{
		if (w == null || w.WindowState == WindowState.Maximized)
		{
			return;
		}
		try
		{
			nint handle = new WindowInteropHelper(w).Handle;
			if (handle != IntPtr.Zero)
			{
				ReleaseCapture();
				SendMessage(handle, 274u, 61440 + direction, IntPtr.Zero);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("FluentShell.Catch", ex);
		}
	}

	private static Path MakeVectorPath(string data, Brush stroke, double thickness = 1.6)
	{
		Geometry geometry = Geometry.Parse(data);
		geometry.Freeze();
		return new Path
		{
			Data = geometry,
			Stroke = stroke,
			StrokeThickness = thickness,
			StrokeStartLineCap = PenLineCap.Round,
			StrokeEndLineCap = PenLineCap.Round,
			StrokeLineJoin = PenLineJoin.Round,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			SnapsToDevicePixels = true
		};
	}

	private static UIElement CreateTileContent(string glyph)
	{
		string data;
		switch (glyph)
		{
		case "\ued15":
			data = "M4,5 H18 A2,2 0 0 1 20,7 V14 A2,2 0 0 1 18,16 H9 L4.5,19.5 V16 H4 A2,2 0 0 1 2,14 V7 A2,2 0 0 1 4,5 Z M7,9.5 H15 M7,12.5 H12";
			break;
		case "\ue72e":
		case "\ue8d7":
			data = "M12,2.5 L19,5.5 V11 C19,15.8 15.8,19.2 12,20.8 C8.2,19.2 5,15.8 5,11 V5.5 Z M9,11.5 L11.2,13.7 L15.2,9.5";
			break;
		case "\ue946":
			data = "M12,3 A9,9 0 1 1 11.99,3 Z M12,10.5 V16 M12,7.5 V7.6";
			break;
		default:
			data = "M12,2.5 L19.5,5.5 V11.2 C19.5,16 16.2,19.5 12,21 C7.8,19.5 4.5,16 4.5,11.2 V5.5 Z M8.8,11.8 L11,14 L15.5,9.5";
			break;
		}
		return new Viewbox
		{
			Width = 20.0,
			Height = 20.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Child = MakeVectorPath(data, Brushes.White, 1.8)
		};
	}

	public static TextBlock Apply(Window w, string glyph, string title, string subtitle, bool resizable = false, bool backdrop = true, string accentBrush = "AccentBrush")
	{
		if (w == null)
		{
			return null;
		}
		DialogSizing.ClampMaxSize(w);
		UIElement uIElement = w.Content as UIElement;
		w.Content = null;
		w.WindowStyle = WindowStyle.None;
		w.AllowsTransparency = true;
		w.Background = Brushes.Transparent;
		if (resizable)
		{
			w.ResizeMode = ResizeMode.CanResizeWithGrip;
		}
		if (backdrop)
		{
			Backdrop.AttachTo(w);
		}
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			w.FontFamily = fontFamily;
		}
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(20.0, 14.0, 14.0, 8.0),
			Background = Brushes.Transparent
		};
		Border border = new Border
		{
			Width = 38.0,
			Height = 38.0,
			CornerRadius = new CornerRadius(10.0),
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top
		};
		border.SetResourceReference(Border.BackgroundProperty, accentBrush);
		border.Child = CreateTileContent(glyph);
		DockPanel.SetDock(border, Dock.Left);
		dockPanel.Children.Add(border);
		Path path = MakeVectorPath("M1,1 L11,11 M11,1 L1,11", Brushes.Gray);
		path.SetResourceReference(Shape.StrokeProperty, "TextMutedBrush");
		Button button = new Button
		{
			Content = path,
			Width = 32.0,
			Height = 32.0,
			Padding = new Thickness(0.0),
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0.0),
			VerticalAlignment = VerticalAlignment.Top,
			Cursor = Cursors.Hand,
			ToolTip = "Đóng (Esc)",
			IsTabStop = false
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			w.Close();
		};
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		Path maxIcon = null;
		if (resizable || w.ResizeMode != ResizeMode.NoResize)
		{
			maxIcon = MakeVectorPath("M1,1 H11 V11 H1 Z", Brushes.Gray, 1.5);
			maxIcon.SetResourceReference(Shape.StrokeProperty, "TextMutedBrush");
			Button button2 = new Button
			{
				Content = maxIcon,
				Width = 32.0,
				Height = 32.0,
				Padding = new Thickness(0.0),
				Background = Brushes.Transparent,
				BorderThickness = new Thickness(0.0),
				VerticalAlignment = VerticalAlignment.Top,
				Cursor = Cursors.Hand,
				ToolTip = "Phóng to / Thu nhỏ",
				IsTabStop = false
			};
			button2.Click += (object s, RoutedEventArgs e) =>
			{
				ToggleMax(w);
			};
			DockPanel.SetDock(button2, Dock.Right);
			dockPanel.Children.Add(button2);
		}
		TextBlock textBlock = new TextBlock
		{
			FontSize = 16.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		};
		if (title != null)
		{
			textBlock.Text = title;
		}
		else
		{
			textBlock.SetBinding(TextBlock.TextProperty, new Binding("Title")
			{
				Source = w
			});
		}
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		TextBlock textBlock2 = new TextBlock
		{
			Text = (subtitle ?? ""),
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		if (string.IsNullOrEmpty(subtitle))
		{
			textBlock2.Visibility = Visibility.Collapsed;
		}
		dockPanel.Children.Add(new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Children = 
			{
				(UIElement)textBlock,
				(UIElement)textBlock2
			}
		});
		dockPanel.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			if (e.ClickCount == 2 && (resizable || w.ResizeMode != ResizeMode.NoResize))
			{
				ToggleMax(w);
			}
			else if (e.ButtonState == MouseButtonState.Pressed)
			{
				try
				{
					w.DragMove();
				}
				catch (InvalidOperationException ex)
				{
					Diag.Silent("FluentShell.Catch", ex);
				}
			}
		};
		DockPanel dockPanel2 = new DockPanel();
		DockPanel.SetDock(dockPanel, Dock.Top);
		dockPanel2.Children.Add(dockPanel);
		if (uIElement != null)
		{
			dockPanel2.Children.Add(uIElement);
		}
		Grid shellGrid = new Grid();
		shellGrid.Children.Add(dockPanel2);
		if (resizable)
		{
			AddEdge(HorizontalAlignment.Left, VerticalAlignment.Stretch, 7.0, double.NaN, Cursors.SizeWE, 1);
			AddEdge(HorizontalAlignment.Right, VerticalAlignment.Stretch, 7.0, double.NaN, Cursors.SizeWE, 2);
			AddEdge(HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, 7.0, Cursors.SizeNS, 3);
			AddEdge(HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, 7.0, Cursors.SizeNS, 6);
			AddEdge(HorizontalAlignment.Left, VerticalAlignment.Top, 14.0, 14.0, Cursors.SizeNWSE, 4);
			AddEdge(HorizontalAlignment.Right, VerticalAlignment.Top, 14.0, 14.0, Cursors.SizeNESW, 5);
			AddEdge(HorizontalAlignment.Left, VerticalAlignment.Bottom, 14.0, 14.0, Cursors.SizeNESW, 7);
			AddEdge(HorizontalAlignment.Right, VerticalAlignment.Bottom, 18.0, 18.0, Cursors.SizeNWSE, 8);
		}
		Border shell = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(12.0),
			Child = shellGrid,
			Effect = new DropShadowEffect
			{
				BlurRadius = 24.0,
				ShadowDepth = 5.0,
				Direction = 270.0,
				Opacity = 0.28
			}
		};
		shell.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		shell.SetResourceReference(Border.BorderBrushProperty, "GlassRimBrush");
		w.StateChanged += (object? s, EventArgs e) =>
		{
			bool flag = w.WindowState == WindowState.Maximized;
			shell.Margin = new Thickness((!flag) ? 12 : 0);
			shell.BorderThickness = new Thickness((!flag) ? 1 : 0);
			shell.CornerRadius = new CornerRadius((!flag) ? 14 : 0);
			if (maxIcon != null)
			{
				Geometry geometry = Geometry.Parse(flag ? "M1,3.5 H8.5 V11 H1 Z M3.5,3.5 V1 H11 V8.5 H8.5" : "M1,1 H11 V11 H1 Z");
				geometry.Freeze();
				maxIcon.Data = geometry;
			}
			if (flag)
			{
				w.MaxWidth = double.PositiveInfinity;
				w.MaxHeight = double.PositiveInfinity;
			}
			else
			{
				DialogSizing.RefreshMaxBounds(w);
			}
		};
		w.Content = shell;
		w.PreviewKeyDown += (object s, KeyEventArgs e) =>
		{
			if (e.Key == Key.Escape && !e.Handled)
			{
				e.Handled = true;
				w.Close();
			}
		};
		return textBlock2;
		void AddEdge(HorizontalAlignment ha, VerticalAlignment va, double width, double height, Cursor cur, int dir)
		{
			Border border2 = new Border
			{
				HorizontalAlignment = ha,
				VerticalAlignment = va,
				Width = width,
				Height = height,
				Background = Brushes.Transparent,
				Cursor = cur
			};
			Panel.SetZIndex(border2, 99);
			border2.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
			{
				e.Handled = true;
				BeginResize(w, dir);
			};
			shellGrid.Children.Add(border2);
		}
	}

	public static void ToggleMax(Window w)
	{
		if (w != null)
		{
			if (w.WindowState == WindowState.Maximized)
			{
				w.WindowState = WindowState.Normal;
				DialogSizing.RefreshMaxBounds(w);
				return;
			}
			Rect workAreaDips = DialogSizing.GetWorkAreaDips(w);
			w.MaxWidth = workAreaDips.Width;
			w.MaxHeight = workAreaDips.Height;
			w.WindowState = WindowState.Maximized;
		}
	}
}
