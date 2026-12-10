using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views.Partition;

public sealed class BitLockerKeyDialog : PDialog
{
	private readonly CheckBox _saved = new CheckBox
	{
		Content = new TextBlock
		{
			Text = "Tôi đã lưu mã khôi phục ra nơi an toàn (giấy / USB / tài khoản Microsoft)",
			TextWrapping = TextWrapping.Wrap
		},
		Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
	};

	public BitLockerKeyDialog(Window owner, char letter, List<string> keys)
		: base(owner, "Lưu mã khôi phục BitLocker ổ " + letter + ":", "Tiếp tục", 620.0)
	{
		BitLockerKeyDialog bitLockerKeyDialog = this;
		Banner("Ổ " + letter + ": đang bật BitLocker. Nếu có sự cố, máy có thể hỏi MÃ KHÔI PHỤC 48 chữ số - không có mã này sẽ KHÔNG mở được dữ liệu.", Color.FromRgb(254, 243, 199), Color.FromRgb(146, 64, 14));
		string all = ((keys.Count > 0) ? string.Join(Environment.NewLine, keys) : "(Không đọc được mã - hãy mở Control Panel → BitLocker → Back up your recovery key)");
		TextBox element = new TextBox
		{
			Text = all,
			IsReadOnly = true,
			FontFamily = new FontFamily("Consolas"),
			TextWrapping = TextWrapping.Wrap,
			Padding = new Thickness(6.0),
			Margin = new Thickness(0.0, 6.0, 0.0, 6.0)
		};
		Body.Children.Add(element);
		Button button = new Button
		{
			Content = "Sao chép",
			Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				Clipboard.SetText(all);
			}
			catch (Exception ex)
			{
				Diag.Silent("PartitionDialogs.Catch", ex);
			}
		};
		Button button2 = new Button
		{
			Content = "Lưu ra tệp...",
			Padding = new Thickness(12.0, 4.0, 12.0, 4.0)
		};
		button2.Click += (object s, RoutedEventArgs e) =>
		{
			SaveFileDialog saveFileDialog = new SaveFileDialog
			{
				FileName = "BitLocker_RecoveryKey_" + letter + ".txt",
				Filter = "Text|*.txt"
			};
			if (saveFileDialog.ShowDialog(bitLockerKeyDialog) == true)
			{
				try
				{
					File.WriteAllText(saveFileDialog.FileName, "Ổ " + letter + ":" + Environment.NewLine + all);
				}
				catch (Exception ex)
				{
					PMsg.Info(bitLockerKeyDialog, ex.Message);
				}
			}
		};
		Body.Children.Add(new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Children = 
			{
				(UIElement)button,
				(UIElement)button2
			}
		});
		Text(PDialog.L("Đừng lưu tệp mã lên chính ổ sắp chia.", "Do not save the key file on the drive being partitioned."), 11.5, bold: false, "TextMutedBrush");
		Body.Children.Add(_saved);
		Ok.IsEnabled = false;
		_saved.Click += (object s, RoutedEventArgs e) =>
		{
			bitLockerKeyDialog.Ok.IsEnabled = bitLockerKeyDialog._saved.IsChecked == true;
		};
	}
}
