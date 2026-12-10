using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using SysInfoWpf.Views;

namespace SysInfoWpf.Services.Licensing;

public static class ShopLicenseUi
{
	public const string LockGlyph = "\ue72e";

	private static bool _toastHooked;

	public static bool EnsureAllowed(Window owner, string featureId)
	{
		return true;
	}

	public static async void RecheckWithFeedback(Window owner, string featureId = null)
	{
		try
		{
			if (owner != null && !owner.IsLoaded)
			{
				owner = null;
			}
			if (ShopLicenseService.Instance.Status.Kind == ShopStatusKind.ClockRollback)
			{
				bool ok = false;
				try
				{
					ok = await ShopLicenseService.Instance.TryActivateNowAsync().ConfigureAwait(continueOnCapturedContext: true);
				}
				catch (Exception ex)
				{
					Diag.Silent("ShopUi.Recheck", ex);
				}
				if (!ok)
				{
					ToolsFluentDialog.ShowAlert(owner, "Chưa kích hoạt được", "Bản quyền CA05", ShopLicenseService.Instance.StatusText);
				}
			}
			else
			{
				AccountWindow.ShowFor(owner);
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("ShopUi.Recheck", ex2);
		}
	}

	public static Border BuildLockBanner(FeatureState state, string message, Action onRecheck)
	{
		bool flag = state == FeatureState.Off;
		Border border = new Border();
		border.CornerRadius = new CornerRadius(8.0);
		border.BorderThickness = new Thickness(1.0);
		border.Padding = new Thickness(14.0, 10.0, 14.0, 10.0);
		border.Margin = new Thickness(0.0, 0.0, 0.0, 0.0);
		border.SnapsToDevicePixels = true;
		border.Effect = new DropShadowEffect
		{
			BlurRadius = 14.0,
			ShadowDepth = 2.0,
			Direction = 270.0,
			Opacity = 0.18
		};
		border.SetResourceReference(Border.BackgroundProperty, flag ? "ErrBgBrush" : "WarnBgBrush");
		border.SetResourceReference(Border.BorderBrushProperty, flag ? "ErrBrush" : "WarnBrush");
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			}
		};
		TextBlock textBlock = new TextBlock
		{
			Text = "\ue72e",
			FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = 22.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, flag ? "ErrBrush" : "WarnBrush");
		grid.Children.Add(textBlock);
		string text;
		if (flag)
		{
			text = "Tính năng đang tạm ngưng";
		}
		else
		{
			text = ((state == FeatureState.ClockRollback) ? "Đồng hồ máy bị chỉnh — trang đang khóa" : "Trang này cần bản quyền CA05");
		}
		TextBlock textBlock2 = new TextBlock
		{
			Text = text,
			FontWeight = FontWeights.SemiBold,
			FontSize = 14.0,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		string text2;
		if (flag)
		{
			text2 = "";
		}
		else
		{
			text2 = ((state == FeatureState.ClockRollback) ? "Đồng hồ máy bị chỉnh — kết nối Internet để kiểm tra lại" : "Chưa kích hoạt bản quyền — bấm Kích hoạt bản quyền để đăng nhập tài khoản CA05");
		}
		TextBlock textBlock3 = new TextBlock
		{
			Text = (message ?? ""),
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(textBlock2);
		stackPanel.Children.Add(textBlock3);
		if (text2.Length > 0 && !string.Equals(text2, message, StringComparison.Ordinal))
		{
			TextBlock textBlock4 = new TextBlock
			{
				Text = text2,
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
			};
			textBlock4.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			stackPanel.Children.Add(textBlock4);
		}
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		if (!flag && onRecheck != null)
		{
			Button btn = new Button
			{
				Content = "Kích hoạt bản quyền",
				Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
				Margin = new Thickness(12.0, 0.0, 0.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center,
				MinHeight = 32.0
			};
			btn.SetResourceReference(FrameworkElement.StyleProperty, "BtnMain");
			btn.Click += async (object s, RoutedEventArgs e) =>
			{
				btn.IsEnabled = false;
				btn.Content = "Đang mở…";
				try
				{
					onRecheck();
					await Task.Delay(600).ConfigureAwait(continueOnCapturedContext: true);
				}
				catch (Exception ex)
				{
					Diag.Silent("ShopUi.BannerRecheck", ex);
				}
				finally
				{
					btn.IsEnabled = true;
					btn.Content = "Kích hoạt bản quyền";
				}
			};
			Grid.SetColumn(btn, 2);
			grid.Children.Add(btn);
		}
		border.Child = grid;
		return border;
	}

	public static void HookActivatedToast(Dispatcher ui)
	{
		if (_toastHooked || ui == null)
		{
			return;
		}
		_toastHooked = true;
		ShopLicenseService.Instance.Activated += (ShopStatus st) =>
		{
			try
			{
				ui.BeginInvoke((Action)(() =>
				{
					ShowActivatedToast(st);
				}));
			}
			catch (Exception ex)
			{
				Diag.Silent("ShopUi.ToastPost", ex);
			}
		};
	}

	public static void ShowActivatedToast(ShopStatus st)
	{
		try
		{
			string text = ((st != null && st.Kind == ShopStatusKind.Perpetual) ? "Đã kích hoạt bản quyền CA05 — dùng vĩnh viễn" : ("Đã kích hoạt bản quyền CA05 — dùng được " + (st?.DaysLeft ?? 0) + " ngày"));
			Window w = new Window
			{
				WindowStyle = WindowStyle.None,
				AllowsTransparency = true,
				Background = Brushes.Transparent,
				ShowInTaskbar = false,
				Topmost = true,
				ShowActivated = false,
				ResizeMode = ResizeMode.NoResize,
				SizeToContent = SizeToContent.WidthAndHeight,
				Title = "CA05"
			};
			if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
			{
				w.FontFamily = fontFamily;
			}
			Border border = new Border
			{
				CornerRadius = new CornerRadius(8.0),
				BorderThickness = new Thickness(1.0),
				Padding = new Thickness(16.0, 12.0, 16.0, 12.0),
				Margin = new Thickness(14.0),
				MaxWidth = 420.0,
				Effect = new DropShadowEffect
				{
					BlurRadius = 22.0,
					ShadowDepth = 4.0,
					Direction = 270.0,
					Opacity = 0.28
				}
			};
			border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
			border.SetResourceReference(Border.BorderBrushProperty, "OkBrush");
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			TextBlock textBlock = new TextBlock
			{
				Text = "\ue73e",
				FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
				FontSize = 20.0,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "OkBrush");
			TextBlock textBlock2 = new TextBlock
			{
				Text = text,
				FontSize = 13.5,
				FontWeight = FontWeights.SemiBold,
				TextWrapping = TextWrapping.Wrap,
				VerticalAlignment = VerticalAlignment.Center,
				MaxWidth = 340.0
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			stackPanel.Children.Add(textBlock);
			stackPanel.Children.Add(textBlock2);
			border.Child = stackPanel;
			w.Content = border;
			w.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
			{
				try
				{
					w.Close();
				}
				catch (Exception)
				{
				}
			};
			w.Loaded += (object s, RoutedEventArgs e) =>
			{
				Rect workArea = SystemParameters.WorkArea;
				w.Left = workArea.Right - w.ActualWidth - 8.0;
				w.Top = workArea.Bottom - w.ActualHeight - 8.0;
			};
			DispatcherTimer timer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(7L)
			};
			timer.Tick += (object? s, EventArgs e) =>
			{
				timer.Stop();
				try
				{
					w.Close();
				}
				catch (Exception)
				{
				}
			};
			w.Show();
			timer.Start();
		}
		catch (Exception ex)
		{
			Diag.Silent("ShopUi.Toast", ex);
		}
	}
}
