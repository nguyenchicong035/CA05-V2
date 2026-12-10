using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class AdminPromptWindow : Window
{
	private readonly string[] _args;

	private readonly TextBlock _status;

	private readonly Button _yes;

	private bool _relaunched;

	public static bool ShowAndRelaunch(string[] args)
	{
		AdminPromptWindow adminPromptWindow = new AdminPromptWindow(args);
		adminPromptWindow.ShowDialog();
		return adminPromptWindow._relaunched;
	}

	private AdminPromptWindow(string[] args)
	{
		_args = args ?? new string[0];
		Title = "CA05 — Cần quyền Quản trị";
		Width = 500.0;
		SizeToContent = SizeToContent.Height;
		ResizeMode = ResizeMode.NoResize;
		WindowStartupLocation = WindowStartupLocation.CenterScreen;
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		ShowInTaskbar = true;
		Topmost = true;
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		Border border = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(22.0),
			Effect = new DropShadowEffect
			{
				BlurRadius = 34.0,
				ShadowDepth = 8.0,
				Direction = 270.0,
				Opacity = 0.32
			}
		};
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		border.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			if (e.ButtonState == MouseButtonState.Pressed)
			{
				try
				{
					DragMove();
				}
				catch
				{
				}
			}
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(28.0, 26.0, 28.0, 22.0)
		};
		Grid grid = new Grid
		{
			Width = 64.0,
			Height = 64.0,
			HorizontalAlignment = HorizontalAlignment.Left,
			Margin = new Thickness(0.0, 0.0, 0.0, 16.0)
		};
		grid.Children.Add(new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Background = new SolidColorBrush(Color.FromRgb(0, 95, 184))
		});
		grid.Children.Add(new Path
		{
			Data = Geometry.Parse("M32,12 L48,18 V30 C48,40 41,48 32,52 C23,48 16,40 16,30 V18 Z"),
			Fill = new SolidColorBrush(Color.FromArgb(64, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			Stroke = Brushes.White,
			StrokeThickness = 2.2,
			StrokeLineJoin = PenLineJoin.Round
		});
		grid.Children.Add(new Path
		{
			Data = Geometry.Parse("M32,22 V34 M32,40 V41"),
			Stroke = Brushes.White,
			StrokeThickness = 3.4,
			StrokeStartLineCap = PenLineCap.Round,
			StrokeEndLineCap = PenLineCap.Round
		});
		stackPanel.Children.Add(grid);
		TextBlock textBlock = new TextBlock
		{
			Text = "Mở CA05 với quyền Quản trị?",
			FontSize = 21.0,
			FontWeight = FontWeights.Bold,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel.Children.Add(textBlock);
		TextBlock textBlock2 = new TextBlock
		{
			Text = "CA05 cần quyền Administrator để đọc cảm biến nhiệt độ / điện áp, kiểm tra RAM chuyên sâu, chặn Windows Update & driver, sửa máy in và quản lý ổ đĩa.\n\nChọn \"Có\" để Windows hỏi xác nhận (UAC). Chọn \"Không\" để thoát.",
			FontSize = 13.5,
			LineHeight = 21.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock2);
		_status = new TextBlock
		{
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed,
			Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38))
		};
		stackPanel.Children.Add(_status);
		Grid grid2 = new Grid
		{
			Margin = new Thickness(0.0, 22.0, 0.0, 0.0)
		};
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(12.0)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		Button button = new Button
		{
			Content = "Không, thoát",
			MinHeight = 44.0,
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold,
			IsCancel = true,
			Cursor = Cursors.Hand
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			_relaunched = false;
			Close();
		};
		grid2.Children.Add(button);
		_yes = new Button
		{
			Content = "Có, mở với quyền Admin",
			MinHeight = 44.0,
			FontSize = 14.0,
			FontWeight = FontWeights.Bold,
			IsDefault = true,
			Cursor = Cursors.Hand
		};
		if (Application.Current?.TryFindResource("PrimaryButton") is Style style)
		{
			_yes.Style = style;
		}
		_yes.Click += (object s, RoutedEventArgs e) =>
		{
			TryElevate();
		};
		Grid.SetColumn(_yes, 2);
		grid2.Children.Add(_yes);
		stackPanel.Children.Add(grid2);
		if (ElevationService.HasElevatedFlag(_args))
		{
			ShowStatus("Windows chưa cấp quyền Quản trị cho lần mở trước (tài khoản thường hoặc UAC bị chặn). Đăng nhập tài khoản Administrator rồi thử lại.");
		}
		border.Child = stackPanel;
		Content = border;
		Loaded += (object s, RoutedEventArgs e) =>
		{
			try
			{
				_yes.Focus();
			}
			catch
			{
			}
		};
	}

	private void ShowStatus(string msg)
	{
		_status.Text = msg;
		_status.Visibility = Visibility.Visible;
	}

	private void TryElevate()
	{
		_yes.IsEnabled = false;
		try
		{
			if (ElevationService.TryRelaunchElevated(_args, out var error))
			{
				_relaunched = true;
				Close();
			}
			else
			{
				ShowStatus((string.IsNullOrWhiteSpace(error) ? "Không mở được bản Admin." : error) + " Bấm \"Có\" để thử lại hoặc \"Không\" để thoát.");
			}
		}
		finally
		{
			_yes.IsEnabled = true;
		}
	}
}
