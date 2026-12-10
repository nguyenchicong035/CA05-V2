using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SysInfoWpf.Models;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class DiskSuitePanel : UserControl
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private readonly Grid _table = new Grid();

	private readonly TextBlock _status = new TextBlock
	{
		FontSize = 12.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
	};

	private readonly Button _start = new Button
	{
		Padding = new Thickness(16.0, 6.0, 16.0, 6.0),
		Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
	};

	private readonly Button _read = new Button
	{
		Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
		Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
	};

	private readonly Button _write = new Button
	{
		Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
		Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
	};

	private readonly Button _stop = new Button
	{
		Padding = new Thickness(16.0, 6.0, 16.0, 6.0),
		IsEnabled = false
	};

	private readonly Dictionary<string, TextBlock[]> _cells = new Dictionary<string, TextBlock[]>();

	private CancellationTokenSource _cts;

	private static bool En => LanguageManager.IsEnglish;

	private static string L(string vi, string en)
	{
		if (!En)
		{
			return vi;
		}
		return en;
	}

	public DiskSuitePanel()
	{
		StackPanel stackPanel = new StackPanel();
		DockPanel dockPanel = new DockPanel();
		StackPanel element = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Children = 
			{
				(UIElement)_start,
				(UIElement)_read,
				(UIElement)_write,
				(UIElement)_stop
			}
		};
		DockPanel.SetDock(element, Dock.Right);
		dockPanel.Children.Add(element);
		TextBlock textBlock = new TextBlock
		{
			Text = L("Đo tốc độ chi tiết (4 bài chuẩn)", "Detailed benchmark (4 standard tests)"),
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		dockPanel.Children.Add(textBlock);
		stackPanel.Children.Add(dockPanel);
		Build();
		_table.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
		stackPanel.Children.Add(_table);
		_status.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		_status.Text = L("Dùng phân vùng và dung lượng file test chọn ở bên trái. Khoảng 30 giây - 2 phút; file tạm tự xóa sau khi đo.", "Uses the volume and test-file size chosen on the left. About 30 s - 2 min; the temporary file is deleted afterwards.");
		stackPanel.Children.Add(_status);
		Content = stackPanel;
		_start.Content = L("All", "All");
		_read.Content = L("Read", "Read");
		_write.Content = L("Write", "Write");
		_start.ToolTip = L("Đo cả đọc và ghi", "Read + write");
		_read.ToolTip = L("Chỉ đo đọc", "Read only");
		_write.ToolTip = L("Chỉ đo ghi", "Write only");
		if (Application.Current?.TryFindResource("PrimaryButton") is Style style)
		{
			_start.Style = style;
		}
		_stop.Content = L("Dừng", "Stop");
		_start.Click += (object s, RoutedEventArgs e) =>
		{
			Run("all");
		};
		_read.Click += (object s, RoutedEventArgs e) =>
		{
			Run("read");
		};
		_write.Click += (object s, RoutedEventArgs e) =>
		{
			Run("write");
		};
		_stop.Click += (object s, RoutedEventArgs e) =>
		{
			_cts?.Cancel();
		};
		Unloaded += (object s, RoutedEventArgs e) =>
		{
			_cts?.Cancel();
		};
	}

	private void Build()
	{
		string[] array = new string[5]
		{
			"",
			L("Đọc (MB/s)", "Read (MB/s)"),
			L("Ghi (MB/s)", "Write (MB/s)"),
			L("Đọc (lần/giây)", "Read (IOPS)"),
			L("Ghi (lần/giây)", "Write (IOPS)")
		};
		for (int i = 0; i < array.Length; i++)
		{
			_table.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = ((i == 0) ? new GridLength(1.5, GridUnitType.Star) : new GridLength(1.0, GridUnitType.Star))
			});
		}
		string[] array2 = new string[4] { "SEQ1M Q8T1", "SEQ1M Q1T1", "RND4K Q32T1", "RND4K Q1T1" };
		string[] array3 = new string[4]
		{
			L("File lớn, nhiều yêu cầu cùng lúc", "Large files, deep queue"),
			L("File lớn, từng yêu cầu", "Large files, single queue"),
			L("Nhiều file nhỏ cùng lúc", "Many small files at once"),
			L("File nhỏ từng cái (mở app, khởi động)", "Small files one by one (app / boot)")
		};
		string[] array4 = new string[4]
		{
			L("ĐỌC / GHI FILE LỚN LIỀN MẠCH (khối 1 MB, 8 yêu cầu cùng lúc) - tốc độ tối đa của ổ khi chép phim, file cài đặt, giải nén.\n\nMức tham khảo phổ biến (đọc): HDD 100-250 MB/s · SSD SATA 500-560 · NVMe Gen3 2.000-3.500 · NVMe Gen4 5.000-7.400 · NVMe Gen5 10.000-14.000.", "LARGE SEQUENTIAL (1 MB blocks, 8 outstanding) - top speed when copying videos, installers.\n\nTypical read: HDD 100-250 MB/s · SATA SSD 500-560 · NVMe Gen3 2,000-3,500 · Gen4 5,000-7,400 · Gen5 10,000-14,000."),
			L("ĐỌC / GHI FILE LỚN, 1 YÊU CẦU MỖI LẦN - giống chép 1 file lớn bằng File Explorer.\n\nMức tham khảo (đọc): HDD 100-200 MB/s · SSD SATA 450-530 · NVMe Gen3 1.500-2.500 · Gen4 2.500-5.000 · Gen5 4.000-8.000.", "LARGE SEQUENTIAL, 1 outstanding - like copying one big file in Explorer.\n\nTypical read: HDD 100-200 · SATA 450-530 · Gen3 1,500-2,500 · Gen4 2,500-5,000 · Gen5 4,000-8,000 MB/s."),
			L("NHIỀU FILE NHỎ 4 KB CÙNG LÚC (32 yêu cầu) - khi nhiều chương trình đọc / ghi song song, cập nhật Windows, quét virus. Kèm số lần đọc / ghi mỗi giây (IOPS).\n\nMức tham khảo (đọc): HDD 1-3 MB/s · SSD SATA 200-400 · NVMe Gen3 300-700 · Gen4 500-900 · Gen5 700-1.500.", "MANY SMALL 4 KB FILES AT ONCE (32 outstanding) - parallel apps, Windows Update, antivirus scans. Also IOPS.\n\nTypical read: HDD 1-3 MB/s · SATA 200-400 · Gen3 300-700 · Gen4 500-900 · Gen5 700-1,500."),
			L("FILE NHỎ 4 KB TỪNG CÁI (1 yêu cầu) - chỉ số phản ánh độ MƯỢT khi mở ứng dụng, khởi động Windows. Số này quan trọng với cảm giác dùng hằng ngày hơn các số tuần tự.\n\nMức tham khảo (đọc): HDD 0,5-1,5 MB/s · SSD SATA 25-50 · NVMe Gen3 40-70 · Gen4 60-90 · Gen5 70-100.", "SMALL 4 KB FILES ONE BY ONE (1 outstanding) - reflects snappiness when opening apps and booting Windows; matters more for daily feel than sequential numbers.\n\nTypical read: HDD 0.5-1.5 MB/s · SATA 25-50 · Gen3 40-70 · Gen4 60-90 · Gen5 70-100.")
		};
		for (int j = 0; j <= array2.Length; j++)
		{
			_table.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
		}
		for (int k = 0; k < array.Length; k++)
		{
			TextBlock textBlock = new TextBlock
			{
				Text = array[k],
				FontSize = 11.5,
				FontWeight = FontWeights.SemiBold,
				HorizontalAlignment = HorizontalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			Grid.SetColumn(textBlock, k);
			_table.Children.Add(textBlock);
		}
		for (int l = 0; l < array2.Length; l++)
		{
			Border border = new Border
			{
				CornerRadius = new CornerRadius(8.0),
				Padding = new Thickness(10.0, 6.0, 10.0, 6.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 6.0)
			};
			border.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
			Border element = new Border
			{
				Width = 18.0,
				Height = 18.0,
				CornerRadius = new CornerRadius(9.0),
				Background = new SolidColorBrush(Color.FromArgb(85, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
				Cursor = Cursors.Help,
				Child = new TextBlock
				{
					Text = "!",
					Foreground = Brushes.White,
					FontWeight = FontWeights.Bold,
					FontSize = 11.0,
					HorizontalAlignment = HorizontalAlignment.Center,
					VerticalAlignment = VerticalAlignment.Center
				},
				ToolTip = new ToolTip
				{
					Content = new TextBlock
					{
						Text = array4[l],
						TextWrapping = TextWrapping.Wrap,
						MaxWidth = 380.0
					}
				},
				VerticalAlignment = VerticalAlignment.Top
			};
			ToolTipService.SetInitialShowDelay(element, 100);
			ToolTipService.SetShowDuration(element, 60000);
			DockPanel dockPanel = new DockPanel();
			DockPanel.SetDock(element, Dock.Right);
			dockPanel.Children.Add(element);
			dockPanel.Children.Add(new StackPanel
			{
				Children = 
				{
					(UIElement)new TextBlock
					{
						Text = array2[l],
						Foreground = Brushes.White,
						FontWeight = FontWeights.Bold,
						FontSize = 13.0
					},
					(UIElement)new TextBlock
					{
						Text = array3[l],
						Foreground = Brushes.White,
						Opacity = 0.85,
						FontSize = 10.5,
						TextWrapping = TextWrapping.Wrap
					}
				}
			});
			border.Child = dockPanel;
			Grid.SetRow(border, l + 1);
			_table.Children.Add(border);
			TextBlock[] array5 = new TextBlock[4];
			for (int m = 0; m < 4; m++)
			{
				Border border2 = new Border
				{
					CornerRadius = new CornerRadius(8.0),
					Padding = new Thickness(8.0, 6.0, 10.0, 6.0),
					Margin = new Thickness(0.0, 0.0, 6.0, 6.0),
					BorderThickness = new Thickness(1.0)
				};
				border2.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
				border2.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
				TextBlock textBlock2 = new TextBlock
				{
					Text = "—",
					FontSize = ((m < 2) ? 19.0 : 13.5),
					FontWeight = FontWeights.Bold,
					HorizontalAlignment = HorizontalAlignment.Right,
					VerticalAlignment = VerticalAlignment.Center
				};
				textBlock2.SetResourceReference(TextBlock.ForegroundProperty, (m % 2 == 0) ? "BenchReadBrush" : "BenchWriteBrush");
				border2.Child = textBlock2;
				Grid.SetRow(border2, l + 1);
				Grid.SetColumn(border2, m + 1);
				_table.Children.Add(border2);
				array5[m] = textBlock2;
			}
			_cells[array2[l]] = array5;
		}
	}

	private async void Run(string mode)
	{
		if (!(DataContext is DiskViewModel diskViewModel))
		{
			return;
		}
		if (diskViewModel.IsBenchmarking)
		{
			_status.Text = L("Đang có lượt đo nhanh - chờ xong rồi bấm lại.", "A quick test is running - wait until it finishes.");
			return;
		}
		string selectedDriveLetter = diskViewModel.SelectedDriveLetter;
		int fileSizeMiB = ((diskViewModel.SelectedFileSizeMB > 0) ? diskViewModel.SelectedFileSizeMB : 1024);
		if (string.IsNullOrWhiteSpace(selectedDriveLetter))
		{
			_status.Text = L("Ổ này chưa có phân vùng để đặt file test.", "This drive has no volume to place the test file.");
			return;
		}
		_cts = new CancellationTokenSource();
		Button start = _start;
		Button read = _read;
		bool flag = (_write.IsEnabled = false);
		bool isEnabled = (read.IsEnabled = flag);
		start.IsEnabled = isEnabled;
		_stop.IsEnabled = true;
		foreach (KeyValuePair<string, TextBlock[]> cell in _cells)
		{
			TextBlock[] value = cell.Value;
			for (int i = 0; i < value.Length; i++)
			{
				value[i].Text = "—";
			}
		}
		Progress<string> status = new Progress<string>((string s) =>
		{
			_status.Text = s;
		});
		try
		{
			await DiskBenchmarkService.RunSuiteAsync(selectedDriveLetter, fileSizeMiB, status, (DiskSuiteRow row) =>
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					ShowRow(row);
				}));
			}, _cts.Token, mode);
			_status.Text = L("Xong. Số đo thật trên máy này (1 MB = 1.000.000 byte).", "Done. Real measurements on this PC (1 MB = 1,000,000 bytes).");
		}
		catch (OperationCanceledException)
		{
			_status.Text = L("Đã dừng - file tạm đã được xóa.", "Stopped - the temporary file was deleted.");
		}
		catch (Exception ex2)
		{
			_status.Text = L("Không đo được: ", "Could not measure: ") + Diag.UserReason(ex2);
			Diag.Silent("DiskSuitePanel", ex2);
		}
		finally
		{
			Button start2 = _start;
			Button read2 = _read;
			flag = (_write.IsEnabled = true);
			isEnabled = (read2.IsEnabled = flag);
			start2.IsEnabled = isEnabled;
			_stop.IsEnabled = false;
		}
	}

	private void ShowRow(DiskSuiteRow r)
	{
		if (_cells.TryGetValue(r.Name, out var value))
		{
			value[0].Text = ((r.ReadMBps > 0.0) ? r.ReadMBps.ToString("N2", Inv) : "—");
			value[1].Text = ((r.WriteMBps > 0.0) ? r.WriteMBps.ToString("N2", Inv) : "—");
			value[2].Text = ((r.ReadMBps > 0.0) ? r.ReadIops.ToString("N0", Inv) : "—");
			value[3].Text = ((r.WriteMBps > 0.0) ? r.WriteIops.ToString("N0", Inv) : "—");
		}
	}
}
