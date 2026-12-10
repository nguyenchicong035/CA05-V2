using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class ScreenDimSwitch : Grid
{
	private readonly ToggleButton _sw = new ToggleButton
	{
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly TextBlock _status = Muted(6.0);

	private readonly TextBlock _msg = Muted(6.0);

	private bool _busy;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static TextBlock Muted(double top)
	{
		TextBlock textBlock = new TextBlock();
		textBlock.FontSize = 12.0;
		textBlock.TextWrapping = TextWrapping.Wrap;
		textBlock.Margin = new Thickness(0.0, top, 0.0, 0.0);
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		return textBlock;
	}

	public ScreenDimSwitch()
	{
		ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		Border border = new Border
		{
			Width = 40.0,
			Height = 40.0,
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		border.Child = new Image
		{
			Source = Icons.Get("disp"),
			Width = 22.0,
			Height = 22.0,
			Stretch = Stretch.Uniform
		};
		Children.Add(border);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0)
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = L("Tắt tự đổi độ sáng màn hình", "Disable Automatic Screen Brightness"),
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold
		});
		TextBlock textBlock = Muted(2.0);
		textBlock.Text = L("Bật = màn hình không tự sáng / tối nữa (theo ánh sáng phòng, theo nền sáng / tối, Intel DPST, AMD Vari-Bright, khi Tiết kiệm pin). Cần quyền Admin; DPST / Vari-Bright cần khởi động lại máy.", "On = the screen stops brightening / dimming on its own (room light, light / dark content, Intel DPST, AMD Vari-Bright, Energy Saver). Needs Admin; DPST / Vari-Bright need a restart.");
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(_status);
		stackPanel.Children.Add(_msg);
		_msg.Visibility = Visibility.Collapsed;
		Grid.SetColumn(stackPanel, 1);
		Children.Add(stackPanel);
		_sw.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
		AutomationProperties.SetName(_sw, L("Tắt tự đổi độ sáng màn hình", "Disable Automatic Screen Brightness"));
		_sw.Click += async (object _, RoutedEventArgs __) =>
		{
			await ToggleAsync();
		};
		Grid.SetColumn(_sw, 2);
		Children.Add(_sw);
		Loaded += async (object _, RoutedEventArgs __) =>
		{
			await ReloadAsync();
		};
	}

	public async Task ReloadAsync()
	{
		(List<(string, string, bool, bool)>, bool) tuple = await Task.Run(() => (ScreenDimmingService.Status(), RestartPending: ScreenDimmingService.RestartPending));
		List<(string, string, bool, bool)> item = tuple.Item1;
		bool item2 = tuple.Item2;
		List<(string, string, bool, bool)> source = item.Where(((string Vi, string En, bool Off, bool Present) r) => r.Present).ToList();
		_status.Text = string.Join("\n", source.Select(((string Vi, string En, bool Off, bool Present) r) => (!r.Off) ? L("• " + r.Vi + ": đang bật", "• " + r.En + ": on") : L("✓ " + r.Vi + ": đã tắt", "✓ " + r.En + ": off"))) + (item2 ? ("\n" + L("⟳ Chờ khởi động lại máy để Intel DPST / AMD Vari-Bright có hiệu lực.", "⟳ Restart the PC for Intel DPST / AMD Vari-Bright to take effect.")) : "");
		_sw.IsChecked = source.All(((string Vi, string En, bool Off, bool Present) r) => r.Off);
	}

	private async Task ToggleAsync()
	{
		bool disable = _sw.IsChecked == true;
		if (_busy)
		{
			_sw.IsChecked = !disable;
			return;
		}
		if (!ElevationService.RequireAdmin())
		{
			_sw.IsChecked = !disable;
			Show("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.", ok: false);
			return;
		}
		_busy = true;
		_sw.IsEnabled = false;
		try
		{
			(string, bool) tuple = await Task.Run(() => (!disable) ? ScreenDimmingService.TurnOn() : ScreenDimmingService.TurnAllOff());
			string item = tuple.Item1;
			bool item2 = tuple.Item2;
			bool flag = item == null;
			string text;
			if (flag)
			{
				text = (disable ? L("✓ Đã tắt tự đổi độ sáng màn hình.", "✓ Automatic screen brightness disabled.") : L("✓ Đã bật lại tự đổi độ sáng màn hình.", "✓ Automatic screen brightness re-enabled."));
			}
			else
			{
				text = L("⚠ Chưa đổi hết được: " + item, "⚠ Could not change everything: " + item);
			}
			if (flag & item2)
			{
				text = text + "\n" + L("Khởi động lại máy để có hiệu lực hết.", "Restart the PC for all changes to take effect.");
			}
			if (flag & disable)
			{
				text = text + "\n" + L("Nếu vẫn còn sáng tối: đó là CABC trong tấm nền, chỉ tắt được trong BIOS hoặc phần mềm hãng (nếu có).", "If it still dims: that is CABC inside the panel, only switchable in BIOS or the vendor app (if any).");
			}
			Show(text, flag);
		}
		catch (Exception ex)
		{
			Diag.Silent("ScreenDimSwitch", ex);
			Show(L("⚠ Lỗi: " + ex.Message, "⚠ Error: " + ex.Message), ok: false);
		}
		finally
		{
			_busy = false;
			_sw.IsEnabled = true;
		}
		await ReloadAsync();
	}

	private void Show(string msg, bool ok)
	{
		_msg.Text = msg;
		_msg.SetResourceReference(TextBlock.ForegroundProperty, ok ? "OkBrush" : "WarnBrush");
		_msg.Visibility = Visibility.Visible;
	}
}
