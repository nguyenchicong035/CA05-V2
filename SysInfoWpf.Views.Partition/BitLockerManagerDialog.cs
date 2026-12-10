using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class BitLockerManagerDialog : PDialog
{
	private readonly StackPanel _list = new StackPanel();

	public BitLockerManagerDialog(Window owner)
		: base(owner, "Quản lý BitLocker", "Đóng", 700.0)
	{
		SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
		Cancel.Visibility = Visibility.Collapsed;
		Text("Trạng thái BitLocker của các ổ (lệnh Windows Get-BitLockerVolume). Thao tác chạy ngay sau khi bạn xác nhận.", 12.5);
		Body.Children.Add(_list);
		Loaded += (object s, RoutedEventArgs e) =>
		{
			Reload();
		};
	}

	private async void Reload()
	{
		_list.Children.Clear();
		_list.Children.Add(new TextBlock
		{
			Text = "Đang đọc..."
		});
		try
		{
			(int, string, string) tuple = await Task.Run(() => DiskPartitionManagerService.RunPs("@(Get-BitLockerVolume | Select-Object MountPoint,VolumeStatus,ProtectionStatus,LockStatus,EncryptionPercentage) | ConvertTo-Json -Compress", 60000));
			if (IsLoaded)
			{
				Fill(tuple.Item1, tuple.Item2, tuple.Item3);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BitLockerManagerDialog.Reload", ex);
			if (IsLoaded)
			{
				Fill(-1, string.Empty, ex.Message);
			}
		}
	}

	private void Fill(int code, string json, string err)
	{
		_list.Children.Clear();
		if (code != 0 || string.IsNullOrWhiteSpace(json))
		{
			_list.Children.Add(new TextBlock
			{
				Text = "Không đọc được BitLocker (máy không có BitLocker hoặc thiếu quyền): " + err,
				TextWrapping = TextWrapping.Wrap
			});
			return;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			JsonElement rootElement = jsonDocument.RootElement;
			foreach (JsonElement item in (rootElement.ValueKind == JsonValueKind.Array) ? rootElement.EnumerateArray().ToList() : new List<JsonElement> { rootElement })
			{
				string text = (item.TryGetProperty("MountPoint", out var value) ? value.ToString() : "");
				string text2 = (item.TryGetProperty("VolumeStatus", out var value2) ? value2.ToString() : "");
				string text3 = (item.TryGetProperty("ProtectionStatus", out var value3) ? value3.ToString() : "");
				string text4 = (item.TryGetProperty("LockStatus", out var value4) ? value4.ToString() : "");
				string text5 = (item.TryGetProperty("EncryptionPercentage", out var value5) ? value5.ToString() : "");
				WrapPanel row = new WrapPanel
				{
					Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
				};
				TextBlock textBlock = new TextBlock();
				textBlock.Text = text + "  ·  mã hóa " + text5 + "%  ·  trạng thái " + text2 + "  ·  bảo vệ " + text3 + "  ·  " + text4;
				textBlock.Width = 420.0;
				textBlock.TextWrapping = TextWrapping.Wrap;
				textBlock.VerticalAlignment = VerticalAlignment.Center;
				TextBlock textBlock2 = textBlock;
				textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
				row.Children.Add(textBlock2);
				string drive = text.TrimEnd('\\');
				string text6 = drive.Replace("'", "''");
				if (text2 != "FullyDecrypted")
				{
					if (text3 == "On")
					{
						B("Tạm dừng bảo vệ", "Suspend-BitLocker -MountPoint '" + text6 + "' -RebootCount 1 | Out-Null", "Tạm dừng bảo vệ BitLocker trên " + drive + " (tới lần khởi động lại tới)?");
					}
					else
					{
						B("Tiếp tục bảo vệ", "Resume-BitLocker -MountPoint '" + text6 + "' | Out-Null", "Bật lại bảo vệ BitLocker trên " + drive + "?");
					}
					B("Tắt BitLocker (giải mã)", "Disable-BitLocker -MountPoint '" + text6 + "' | Out-Null", "Tắt BitLocker trên " + drive + "? Windows sẽ giải mã toàn bộ ổ ở nền (có thể mất nhiều giờ).");
					if (drive.Length == 2)
					{
						Button k = new Button
						{
							Content = "Mã khôi phục",
							Padding = new Thickness(8.0, 3.0, 8.0, 3.0),
							Margin = new Thickness(4.0, 0.0, 0.0, 0.0)
						};
						k.Click += async (object s3, RoutedEventArgs e3) =>
						{
							k.IsEnabled = false;
							try
							{
								List<string> keys = await Task.Run(() => DiskPartitionSafetyGuard.RecoveryKeys(drive[0]));
								if (IsLoaded)
								{
									new BitLockerKeyDialog(this, drive[0], keys).ShowDialog();
								}
							}
							finally
							{
								k.IsEnabled = true;
							}
						};
						row.Children.Add(k);
					}
				}
				_list.Children.Add(row);
				void B(string content, string ps1, string ask)
				{
					Button btn = new Button
					{
						Content = content,
						Padding = new Thickness(8.0, 3.0, 8.0, 3.0),
						Margin = new Thickness(4.0, 0.0, 0.0, 0.0)
					};
					btn.Click += async (object s2, RoutedEventArgs e2) =>
					{
						if (PMsg.Ask(this, ask, Title))
						{
							btn.IsEnabled = false;
							try
							{
								(int, string, string) tuple = await Task.Run(() => DiskPartitionManagerService.RunPs(ps1, 120000));
								if (!IsLoaded)
								{
									return;
								}
								PMsg.Info(this, (tuple.Item1 == 0) ? "Đã thực hiện." : ("Lỗi: " + tuple.Item3), Title);
							}
							catch (Exception ex2)
							{
								Diag.Silent("BitLockerManagerDialog.Action", ex2);
								if (IsLoaded)
								{
									PMsg.Info(this, PDialog.L("Lỗi: ", "Error: ") + Diag.UserReason(ex2), Title);
								}
							}
							finally
							{
								if (IsLoaded)
								{
									btn.IsEnabled = true;
								}
							}
							Reload();
						}
					};
					row.Children.Add(btn);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("BitLockerManagerDialog.ParseJson", ex);
			_list.Children.Add(new TextBlock
			{
				Text = PDialog.L("Dữ liệu BitLocker không hợp lệ: ", "Invalid BitLocker data: ") + Diag.UserReason(ex),
				TextWrapping = TextWrapping.Wrap
			});
		}
	}
}
