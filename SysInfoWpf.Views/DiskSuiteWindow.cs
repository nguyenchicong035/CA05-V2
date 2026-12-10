using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class DiskSuiteWindow : Window
{
	private static DiskSuiteWindow _open;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private readonly string _volume;

	private readonly int _sizeMiB;

	private readonly Grid _table = new Grid
	{
		Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
	};

	private readonly TextBlock _status = new TextBlock
	{
		FontSize = 12.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
	};

	private readonly Button _start = new Button
	{
		Padding = new Thickness(18.0, 6.0, 18.0, 6.0),
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
	};

	private readonly Button _cancel = new Button
	{
		Padding = new Thickness(18.0, 6.0, 18.0, 6.0),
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

	public static void ShowFor(Window owner, string volume, int fileSizeMiB, string diskTitle)
	{
		if (_open != null)
		{
			_open.Activate();
			return;
		}
		DiskSuiteWindow w = new DiskSuiteWindow(volume, (fileSizeMiB <= 0) ? 1024 : fileSizeMiB, diskTitle)
		{
			Owner = owner
		};
		_open = w;
		w.Closed += (object? s, EventArgs e) =>
		{
			w._cts?.Cancel();
			_open = null;
		};
		w.Show();
	}

	private DiskSuiteWindow(string volume, int sizeMiB, string diskTitle)
	{
		_volume = volume;
		_sizeMiB = sizeMiB;
		Title = L("Đo tốc độ ổ đĩa đầy đủ", "Full disk benchmark");
		Width = 640.0;
		SizeToContent = SizeToContent.Height;
		ResizeMode = ResizeMode.NoResize;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		ShowInTaskbar = false;
		SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		DialogSizing.ClampMaxSize(this);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(20.0, 16.0, 20.0, 16.0)
		};
		TextBlock textBlock = new TextBlock
		{
			Text = "\ud83d\udcca  " + L("Đo tốc độ ổ: đọc liền mạch + đọc rời rạc", "Drive speed: sequential + random"),
			FontSize = 17.0,
			FontWeight = FontWeights.Bold
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		TextBlock textBlock2 = new TextBlock
		{
			Text = diskTitle + "   ·   " + L("Phân vùng ", "Volume ") + volume + "   ·   " + L("File test ", "Test file ") + ((sizeMiB >= 1024) ? (sizeMiB / 1024 + " GiB") : (sizeMiB + " MiB")) + "   ·   Direct I/O",
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(textBlock2);
		BuildTable();
		stackPanel.Children.Add(_table);
		_status.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		_status.Text = L("Mỗi dòng ngẫu nhiên đo ~5 giây cho đọc và ~5 giây cho ghi. Tổng thời gian khoảng 30 giây - 2 phút tùy ổ.", "Each random row measures ~5 s read and ~5 s write. Total about 30 s - 2 min depending on the drive.");
		stackPanel.Children.Add(_status);
		_start.Content = L("▶  Bắt đầu đo", "▶  Start");
		_cancel.Content = L("Dừng", "Stop");
		_start.Click += (object s, RoutedEventArgs e) =>
		{
			Run();
		};
		_cancel.Click += (object s, RoutedEventArgs e) =>
		{
			_cts?.Cancel();
		};
		Button button = new Button
		{
			Content = L("Đóng", "Close"),
			Padding = new Thickness(18.0, 6.0, 18.0, 6.0),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			IsCancel = true
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			Close();
		};
		stackPanel.Children.Add(new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
			Children = 
			{
				(UIElement)_start,
				(UIElement)_cancel,
				(UIElement)button
			}
		});
		Content = new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		};
		PreviewKeyDown += (object s, KeyEventArgs e) =>
		{
			if (e.Key == Key.Escape)
			{
				Close();
			}
		};
	}

	private void BuildTable()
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
				Width = ((i == 0) ? new GridLength(170.0) : new GridLength(1.0, GridUnitType.Star))
			});
		}
		string[] array2 = new string[3] { "SEQ1M Q8T1", "RND4K Q32T1", "RND4K Q1T1" };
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
				FontSize = 12.0,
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
				Padding = new Thickness(10.0, 8.0, 10.0, 8.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 6.0)
			};
			border.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
			string[] array3 = new string[3]
			{
				L("File lớn, đọc liền mạch", "Large files, sequential"),
				L("Nhiều file nhỏ cùng lúc", "Many small files at once"),
				L("File nhỏ từng cái (dùng hằng ngày)", "Small files one by one (daily use)")
			};
			border.Child = new StackPanel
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
			};
			Grid.SetRow(border, l + 1);
			_table.Children.Add(border);
			TextBlock[] array4 = new TextBlock[4];
			for (int m = 0; m < 4; m++)
			{
				Border border2 = new Border
				{
					CornerRadius = new CornerRadius(8.0),
					Padding = new Thickness(8.0, 6.0, 8.0, 6.0),
					Margin = new Thickness(0.0, 0.0, 6.0, 6.0),
					BorderThickness = new Thickness(1.0)
				};
				border2.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
				border2.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
				TextBlock textBlock2 = new TextBlock
				{
					Text = "—",
					FontSize = ((m < 2) ? 20 : 14),
					FontWeight = FontWeights.Bold,
					HorizontalAlignment = HorizontalAlignment.Right
				};
				textBlock2.SetResourceReference(TextBlock.ForegroundProperty, (m % 2 == 0) ? "BenchReadBrush" : "BenchWriteBrush");
				border2.Child = textBlock2;
				Grid.SetRow(border2, l + 1);
				Grid.SetColumn(border2, m + 1);
				_table.Children.Add(border2);
				array4[m] = textBlock2;
			}
			_cells[array2[l]] = array4;
		}
	}

	private async void Run()
	{
		_cts = new CancellationTokenSource();
		_start.IsEnabled = false;
		_cancel.IsEnabled = true;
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
			await DiskBenchmarkService.RunSuiteAsync(_volume, _sizeMiB, status, (DiskSuiteRow row) =>
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					ShowRow(row);
				}));
			}, _cts.Token);
			_status.Text = L("Xong. Số đo thật trên máy này (1 MB = 1.000.000 byte).", "Done. Real measurements on this PC (1 MB = 1,000,000 bytes).");
		}
		catch (OperationCanceledException)
		{
			_status.Text = L("Đã dừng - file tạm đã được xóa.", "Stopped - the temporary file was deleted.");
		}
		catch (Exception ex2)
		{
			_status.Text = L("Không đo được: ", "Could not measure: ") + Diag.UserReason(ex2);
			Diag.Silent("DiskSuite", ex2);
		}
		finally
		{
			_start.IsEnabled = true;
			_cancel.IsEnabled = false;
		}
	}

	private void ShowRow(DiskSuiteRow r)
	{
		if (_cells.TryGetValue(r.Name, out var value))
		{
			value[0].Text = r.ReadMBps.ToString("N2", Inv);
			value[1].Text = r.WriteMBps.ToString("N2", Inv);
			value[2].Text = r.ReadIops.ToString("N0", Inv);
			value[3].Text = r.WriteIops.ToString("N0", Inv);
		}
	}
}
