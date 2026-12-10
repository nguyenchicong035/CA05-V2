using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class LostPartitionDialog : PDialog
{
	private sealed class Item
	{
		public LostPartition Lost;

		public GptEntry Gpt;

		public string Text = "";
	}

	private sealed class DiskMap : FrameworkElement
	{
		public DiskLayout Disk;

		public List<Item> Found = new List<Item>();

		public Item Selected;

		public int Sector = 512;

		private static readonly Brush FoundBr = Fz(34, 197, 94, 112);

		private static readonly Pen Edge = new Pen(Fz(147, 197, 253), 1.0);

		private static readonly Pen FoundPen = new Pen(Fz(22, 163, 74), 1.5);

		private static readonly Pen SelPen = new Pen(Fz(21, 128, 61), 3.0);

		private static bool Dk => ThemeManager.IsDark;

		private static Brush Track
		{
			get
			{
				if (!Dk)
				{
					return Fz(243, 244, 246);
				}
				return Fz(31, 41, 55);
			}
		}

		private static Brush Part
		{
			get
			{
				if (!Dk)
				{
					return Fz(219, 234, 254);
				}
				return Fz(30, 58, 95);
			}
		}

		private static Brush TextBr
		{
			get
			{
				if (!Dk)
				{
					return Fz(31, 41, 55);
				}
				return Fz(229, 231, 235);
			}
		}

		private static Brush Fz(byte r, byte g, byte b, byte a = byte.MaxValue)
		{
			SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
			solidColorBrush.Freeze();
			return solidColorBrush;
		}

		private static string L(string vi, string en)
		{
			if (!LanguageManager.IsEnglish)
			{
				return vi;
			}
			return en;
		}

		protected override void OnRender(DrawingContext dc)
		{
			double w = ActualWidth;
			double actualHeight = ActualHeight;
			dc.DrawRoundedRectangle(Track, null, new Rect(0.0, 0.0, w, actualHeight), 6.0, 6.0);
			if (Disk == null || Disk.Size <= 0)
			{
				return;
			}
			foreach (PartInfo item in Disk.Parts.Where((PartInfo x) => x.Kind != PartKind.Unallocated))
			{
				double num = X(item.Offset);
				double num2 = Math.Max(num + 2.0, X(item.End));
				dc.DrawRoundedRectangle(Part, Edge, new Rect(num, 2.0, num2 - num, actualHeight - 4.0), 4.0, 4.0);
				if (num2 - num > 34.0)
				{
					T(dc, (item.LetterText.Length > 0) ? item.LetterText : PartFmt.Size(item.Size), num + 4.0, 4.0);
				}
			}
			foreach (Item item2 in Found)
			{
				long num3 = ((item2.Gpt != null) ? item2.Gpt.Offset(Sector) : item2.Lost.Offset);
				long num4 = ((item2.Gpt != null) ? item2.Gpt.Size(Sector) : item2.Lost.Size);
				double num5 = X(num3);
				double num6 = Math.Max(num5 + 3.0, X(num3 + num4));
				dc.DrawRoundedRectangle(FoundBr, (item2 == Selected) ? SelPen : FoundPen, new Rect(num5, 6.0, num6 - num5, actualHeight - 12.0), 4.0, 4.0);
				if (num6 - num5 > 50.0)
				{
					T(dc, PartFmt.Size(num4), num5 + 4.0, actualHeight - 20.0);
				}
			}
			if (Found.Count == 0)
			{
				T(dc, L("Phân vùng tìm thấy sẽ hiện màu xanh lá ở đây", "Partitions found will appear in green here"), 8.0, actualHeight - 18.0);
			}
			double X(long b)
			{
				return Math.Max(0.0, Math.Min(w, w * (double)b / (double)Disk.Size));
			}
		}

		private void T(DrawingContext dc, string s, double x, double y)
		{
			dc.DrawText(new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11.0, TextBr, VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(x, y));
		}
	}

	private readonly DiskLayout _disk;

	private readonly int _sector;

	private int _mode;

	private int _scopeIdx;

	private int _depthIdx;

	private readonly Border[] _tiles;

	private readonly Button _btnScan;

	private readonly Button _btnStop;

	private readonly ProgressBar _prog = new ProgressBar
	{
		Height = 8.0,
		Minimum = 0.0,
		Maximum = 100.0,
		Margin = new Thickness(0.0, 8.0, 0.0, 4.0),
		Visibility = Visibility.Collapsed
	};

	private readonly TextBlock _st = new TextBlock
	{
		FontSize = 12.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 4.0, 0.0, 2.0)
	};

	private readonly ListBox _list = new ListBox
	{
		MinHeight = 120.0,
		MaxHeight = 320.0,
		SelectionMode = SelectionMode.Single,
		BorderThickness = new Thickness(0.0),
		Background = Brushes.Transparent
	};

	private readonly DiskMap _map = new DiskMap
	{
		Height = 46.0,
		Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
	};

	private readonly List<Item> _items = new List<Item>();

	private CancellationTokenSource _cts;

	private bool _busy;

	private int _target = -1;

	public bool Changed;

	public LostPartitionDialog(Window owner, DiskLayout disk)
		: base(owner, "Khôi phục phân vùng - Ổ " + disk.Number, "Đóng", 760.0)
	{
		_disk = disk;
		_sector = ((disk.SectorSize > 0) ? disk.SectorSize : 512);
		Cancel.Visibility = Visibility.Collapsed;
		SetIcon("\ue777", Color.FromRgb(2, 132, 199));
		Subtitle.Text = PDialog.L($"{disk.Model} · {PartFmt.Size(disk.Size)} · {disk.Style} · chỉ ĐỌC khi tìm - không ghi gì cho tới khi bạn bấm Khôi phục.", $"{disk.Model} · {PartFmt.Size(disk.Size)} · {disk.Style} · read-only while searching - nothing is written until you click Restore.");
		Banner("Vừa lỡ xóa / định dạng / đè phân vùng: NGỪNG ghi vào ổ này ngay (không cài phần mềm, không chép thêm tệp) để giữ nguyên dữ liệu cũ.", Color.FromRgb(254, 243, 199), Color.FromRgb(146, 64, 14));
		bool flag = HasFree();
		StackPanel stackPanel = Section("1", "Chọn cách tìm", "Không chắc thì chọn Tìm nhanh trước; không thấy mới dùng Tìm kỹ toàn ổ.");
		UniformGrid uniformGrid = new UniformGrid
		{
			Columns = 3
		};
		_tiles = new Border[3]
		{
			PDialog.Tile("\ue945", "Tìm nhanh", flag ? "Dò phân vùng đã xóa trong vùng chưa phân vùng." : "Ổ không còn vùng trống → dò nhanh toàn ổ.", "Vài giây", () =>
			{
				SelectMode(0);
			}),
			PDialog.Tile("\ue721", "Tìm kỹ toàn ổ", "Dò từng sector cả ổ, nhận cả bản sao boot sector - tìm được phân vùng bị đè / hỏng boot.", "Vài phút - lâu", () =>
			{
				SelectMode(1);
			}),
			PDialog.Tile("\ue81e", "Bảng GPT dự phòng", "Đọc bảng GPT dự phòng cuối ổ, liệt kê mục phân vùng bị mất khỏi bảng chính.", "Tức thì", () =>
			{
				SelectMode(2);
			})
		};
		Border[] tiles = _tiles;
		foreach (Border element in tiles)
		{
			uniformGrid.Children.Add(element);
		}
		if (disk.Style == "MBR")
		{
			_tiles[2].Visibility = Visibility.Collapsed;
		}
		stackPanel.Children.Add(uniformGrid);
		_btnScan = new Button
		{
			Content = "▶ Bắt đầu tìm",
			MinHeight = 34.0,
			Padding = new Thickness(18.0, 5.0, 18.0, 5.0),
			Margin = new Thickness(0.0, 4.0, 6.0, 0.0),
			FontWeight = FontWeights.SemiBold
		};
		if (Application.Current?.TryFindResource("PrimaryButton") is Style style)
		{
			_btnScan.Style = style;
		}
		_btnStop = new Button
		{
			Content = "⏹ Dừng",
			MinHeight = 34.0,
			Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
			Margin = new Thickness(0.0, 4.0, 6.0, 0.0),
			IsEnabled = false
		};
		stackPanel.Children.Add(new WrapPanel
		{
			Children = 
			{
				(UIElement)_btnScan,
				(UIElement)_btnStop
			}
		});
		stackPanel.Children.Add(_prog);
		_st.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(_st);
		StackPanel stackPanel2 = Section("2", "Chọn phân vùng để khôi phục", "Xanh lá trên bản đồ = phân vùng tìm thấy. Khôi phục = chỉ tạo lại mục phân vùng (không định dạng); Cứu tệp = chép tệp sang ổ khác (chỉ đọc).");
		_map.Disk = disk;
		_map.Sector = _sector;
		stackPanel2.Children.Add(_map);
		stackPanel2.Children.Add(_list);
		SelectMode(0);
		_list.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			_map.Selected = Selected();
			_map.InvalidateVisual();
		};
		_btnScan.Click += (object s, RoutedEventArgs e) =>
		{
			if (_mode == 2)
			{
				CheckGpt();
			}
			else
			{
				RunScan();
			}
		};
		_btnStop.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				_cts?.Cancel();
			}
			catch (Exception ex)
			{
				Diag.Silent("LostPartitionDialog.Catch", ex);
			}
		};
		Closed += (object? s, EventArgs e) =>
		{
			try
			{
				_cts?.Cancel();
			}
			catch (Exception ex)
			{
				Diag.Silent("LostPartitionDialog.Catch", ex);
			}
		};
	}

	private bool HasFree()
	{
		if (!_disk.Parts.Any((PartInfo p) => p.Kind == PartKind.Unallocated))
		{
			return _disk.Style == "RAW";
		}
		return true;
	}

	private void SelectMode(int m)
	{
		_mode = m;
		for (int i = 0; i < _tiles.Length; i++)
		{
			PDialog.SetTileSelected(_tiles[i], i == m);
		}
		if (m == 0)
		{
			_scopeIdx = ((!HasFree()) ? 1 : 0);
			_depthIdx = 0;
		}
		if (m == 1)
		{
			_scopeIdx = 1;
			_depthIdx = 1;
		}
		if (!_busy)
		{
			_st.Text = ((m == 2) ? "Bấm [▶ Bắt đầu tìm] để đọc bảng GPT dự phòng." : "Bấm [▶ Bắt đầu tìm]. Có thể bấm [⏹ Dừng] bất cứ lúc nào.");
		}
	}

	private IBlockDevice OpenDisk()
	{
		return new PhysicalDiskDevice("\\\\.\\PhysicalDrive" + _disk.Number, _sector, write: false);
	}

	private IEnumerable<(long Offset, long Size, string Title)> Existing()
	{
		return from p in _disk.Parts
			where p.Kind != PartKind.Unallocated
			select (Offset: p.Offset, Size: p.Size, Title: p.Title);
	}

	private Item Selected()
	{
		return (_list.SelectedItem as ListBoxItem)?.Tag as Item;
	}

	private bool CanRestore(Item it)
	{
		if (!_busy && it != null)
		{
			if (it.Gpt == null)
			{
				if (it.Lost != null)
				{
					return it.Lost.OverlapWith.Length == 0;
				}
				return false;
			}
			return true;
		}
		return false;
	}

	private void Fill(IEnumerable<Item> items)
	{
		_items.Clear();
		_list.Items.Clear();
		foreach (Item item in items)
		{
			_items.Add(item);
			bool flag = item.Gpt != null || (item.Lost?.Strong ?? false);
			bool flag2 = item.Lost != null && item.Lost.OverlapWith.Length > 0;
			long num = ((item.Gpt != null) ? item.Gpt.Offset(_sector) : item.Lost.Offset);
			long b = ((item.Gpt != null) ? item.Gpt.Size(_sector) : item.Lost.Size);
			string text = ((item.Gpt != null) ? (item.Gpt.TypeText + ((item.Gpt.Name.Length > 0) ? (" · \"" + item.Gpt.Name + "\"") : "")) : item.Lost.FileSystem);
			TextBlock textBlock = new TextBlock
			{
				Text = text + " · " + PartFmt.Size(b),
				FontSize = 14.0,
				FontWeight = FontWeights.SemiBold
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			TextBlock textBlock2 = new TextBlock
			{
				Text = PDialog.L($"Vị trí {num / 1048576:N0} MB", $"Position {num / 1048576:N0} MB"),
				FontSize = 11.5,
				Margin = new Thickness(0.0, 1.0, 0.0, 3.0)
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			Border element = new Border
			{
				CornerRadius = new CornerRadius(6.0),
				Padding = new Thickness(7.0, 1.0, 7.0, 1.0),
				HorizontalAlignment = HorizontalAlignment.Left,
				Background = new SolidColorBrush(flag2 ? Color.FromRgb(254, 226, 226) : (flag ? Color.FromRgb(220, 252, 231) : Color.FromRgb(254, 243, 199))),
				Child = new TextBlock
				{
					FontSize = 11.0,
					FontWeight = FontWeights.SemiBold,
					Foreground = new SolidColorBrush(flag2 ? Color.FromRgb(153, 27, 27) : (flag ? Color.FromRgb(22, 101, 52) : Color.FromRgb(146, 64, 14))),
					Text = (flag2 ? PDialog.L("⛔ Bị phân vùng " + item.Lost.OverlapWith + " đè - chỉ cứu tệp được", "⛔ Overwritten by partition " + item.Lost.OverlapWith + " - files can only be rescued") : ((item.Gpt != null) ? "✔ Có trong bảng GPT dự phòng" : (flag ? "✔ Chắc chắn - còn boot sector / cấu trúc hợp lệ" : "⚠ Có thể - dấu vết yếu, có thể đã bị ghi đè một phần")))
				}
			};
			TextBlock textBlock3 = new TextBlock
			{
				Text = ((item.Gpt != null) ? "Có trong bảng GPT nhưng không còn trong bảng phân vùng Windows đang dùng." : item.Lost.Evidence),
				FontSize = 11.0,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
			};
			textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			StackPanel element2 = new StackPanel
			{
				Children = 
				{
					(UIElement)textBlock,
					(UIElement)textBlock2,
					(UIElement)element,
					(UIElement)textBlock3
				}
			};
			Button button = new Button
			{
				Content = "Khôi phục phân vùng",
				MinHeight = 32.0,
				Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0),
				IsEnabled = CanRestore(item),
				ToolTip = "Tạo lại MỤC phân vùng đúng vị trí / kích thước (không định dạng, không ghi vào dữ liệu)"
			};
			if (Application.Current?.TryFindResource("PrimaryButton") is Style style)
			{
				button.Style = style;
			}
			Button button2 = new Button
			{
				Content = "Cứu tệp",
				MinHeight = 32.0,
				Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
				ToolTip = "Mở trình cứu dữ liệu (chỉ đọc) trên vùng này, lưu tệp sang ổ khác"
			};
			StackPanel element3 = new StackPanel
			{
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(12.0, 0.0, 0.0, 0.0),
				Children = 
				{
					(UIElement)button,
					(UIElement)button2
				}
			};
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition());
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.Children.Add(element2);
			Grid.SetColumn(element3, 1);
			grid.Children.Add(element3);
			TextBlock element4 = new TextBlock
			{
				Text = (flag2 ? "\ue7ba" : "\ueda2"),
				FontSize = 22.0,
				Margin = new Thickness(0.0, 2.0, 12.0, 0.0),
				VerticalAlignment = VerticalAlignment.Top,
				FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
				Foreground = new SolidColorBrush(flag2 ? Color.FromRgb(220, 38, 38) : Color.FromRgb(22, 163, 74))
			};
			DockPanel dockPanel = new DockPanel();
			DockPanel.SetDock(element4, Dock.Left);
			dockPanel.Children.Add(element4);
			dockPanel.Children.Add(grid);
			Border border = new Border
			{
				CornerRadius = new CornerRadius(10.0),
				BorderThickness = new Thickness(1.0),
				Padding = new Thickness(12.0, 10.0, 12.0, 10.0),
				Child = dockPanel
			};
			border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
			border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
			ListBoxItem lbi = new ListBoxItem
			{
				Content = border,
				Tag = item,
				HorizontalContentAlignment = HorizontalAlignment.Stretch,
				Padding = new Thickness(0.0, 0.0, 0.0, 6.0)
			};
			button.Click += (object s, RoutedEventArgs e) =>
			{
				_list.SelectedItem = lbi;
				RestoreSelected();
			};
			button2.Click += (object s, RoutedEventArgs e) =>
			{
				_list.SelectedItem = lbi;
				RescueSelected();
			};
			_list.Items.Add(lbi);
		}
		_map.Found = _items.ToList();
		_map.Selected = null;
		_map.InvalidateVisual();
	}

	private void SetBusy(bool on)
	{
		_busy = on;
		_btnScan.IsEnabled = !on;
		_btnStop.IsEnabled = on && _mode != 2;
		Border[] tiles = _tiles;
		for (int i = 0; i < tiles.Length; i++)
		{
			tiles[i].IsEnabled = !on;
		}
		_prog.Visibility = ((!on) ? Visibility.Collapsed : Visibility.Visible);
	}

	private async void RunScan()
	{
		int scope = _scopeIdx;
		int depth = _depthIdx;
		List<(long, long)> regions = new List<(long, long)>();
		string text = "";
		if (scope == 0)
		{
			regions = (from x in _disk.Parts
				where x.Kind == PartKind.Unallocated
				select (Offset: x.Offset, Size: x.Size)).ToList();
			if (_disk.Style == "RAW")
			{
				regions = new List<(long, long)> { (0L, _disk.Size) };
			}
			if (regions.Count == 0)
			{
				scope = 1;
				text = PDialog.L("Ổ này không còn vùng chưa phân vùng → tự chuyển sang quét TOÀN Ổ. ", "This disk has no unallocated space → switched to scanning the WHOLE disk. ");
			}
		}
		if (scope == 1)
		{
			regions = new List<(long, long)> { (0L, _disk.Size) };
		}
		SetBusy(on: true);
		_prog.Value = 0.0;
		Fill(new Item[0]);
		_st.Text = text + PDialog.L("Đang tìm...", "Searching...");
		_cts = new CancellationTokenSource();
		CancellationToken ct = _cts.Token;
		string startNote = text;
		try
		{
			List<LostPartition> list = PartitionRecoveryEngine.Classify(await Task.Run(() =>
			{
				int lastPct = -1;
				Action<double> progress = (double f) =>
				{
					int pct = (int)(f * 100.0);
					if (pct != lastPct)
					{
						lastPct = pct;
						string what = ((depth != 1) ? ((scope == 1) ? PDialog.L($"Đang dò boot sector trên toàn ổ... {pct}%", $"Scanning boot sectors on the whole disk... {pct}%") : PDialog.L($"Đang dò boot sector trong vùng chưa phân vùng... {pct}%", $"Scanning boot sectors in unallocated space... {pct}%")) : ((scope == 1) ? PDialog.L($"Đang dò từng sector trên toàn ổ... {pct}%", $"Scanning every sector of the whole disk... {pct}%") : PDialog.L($"Đang dò từng sector trong vùng chưa phân vùng... {pct}%", $"Scanning every sector of unallocated space... {pct}%")));
						Dispatcher.BeginInvoke((Action)(() =>
						{
							_prog.Value = pct;
							_st.Text = startNote + what;
						}));
					}
				};
				using IBlockDevice dev = OpenDisk();
				return (depth == 1) ? PartitionRecoveryEngine.ScanFull(dev, regions, _sector, progress, ct) : PartitionRecoveryEngine.ScanQuick(dev, regions, _sector, progress, ct);
			}, ct), Existing());
			Fill(list.Select((LostPartition c) => new Item
			{
				Lost = c
			}));
			string text2 = ((depth == 0) ? PDialog.L("Không tìm thấy phân vùng bị mất (NTFS / FAT32 / exFAT). Thử [Tìm kỹ toàn ổ]" + ((_disk.Style == "GPT") ? " hoặc [Bảng GPT dự phòng]" : "") + "; hoặc dùng [Cứu dữ liệu] để quét sâu theo chữ ký tệp.", "No lost partition found (NTFS / FAT32 / exFAT). Try [Deep search whole disk]" + ((_disk.Style == "GPT") ? " or [Backup GPT table]" : "") + "; or use [Data Recovery] for a deep file-signature scan.") : PDialog.L("Không tìm thấy phân vùng bị mất (NTFS / FAT32 / exFAT). Thử [Cứu dữ liệu] để quét sâu theo chữ ký tệp.", "No lost partition found (NTFS / FAT32 / exFAT). Try [Data Recovery] for a deep file-signature scan."));
			_st.Text = startNote + ((list.Count == 0) ? text2 : PDialog.L($"Tìm thấy {list.Count} phân vùng có thể đã mất - chọn hành động ngay trên thẻ ở bước 2.", $"Found {list.Count} possibly lost partition(s) - choose an action on the card in step 2."));
		}
		catch (OperationCanceledException)
		{
			_st.Text = PDialog.L("Đã dừng tìm.", "Search stopped.");
		}
		catch (Exception ex2)
		{
			_st.Text = PDialog.L("Không quét được: ", "Could not scan: ") + Diag.UserReason(ex2);
		}
		finally
		{
			SetBusy(on: false);
			Fill(_items.ToList());
		}
	}

	private async void CheckGpt()
	{
		SetBusy(on: true);
		_prog.IsIndeterminate = true;
		_st.Text = "Đang đọc bảng GPT (chính + dự phòng)...";
		try
		{
			GptTableInfo gptTableInfo = await Task.Run(() =>
			{
				using IBlockDevice dev = OpenDisk();
				return GptRecovery.Read(dev, _sector);
			});
			string text = PDialog.L($"GPT chính: {okVi(gptTableInfo.PrimaryValid)} · GPT dự phòng: {okVi(gptTableInfo.BackupValid)}. ", $"Primary GPT: {okEn(gptTableInfo.PrimaryValid)} · Backup GPT: {okEn(gptTableInfo.BackupValid)}. ");
			if (!gptTableInfo.PrimaryValid && !gptTableInfo.BackupValid)
			{
				Fill(new Item[0]);
				_st.Text = text + PDialog.L("Không có bảng GPT nào đọc được (ổ MBR, hoặc cả hai bản đã bị xóa). Dùng [Tìm kỹ toàn ổ].", "No readable GPT table (MBR disk, or both copies erased). Use [Deep search whole disk].");
				return;
			}
			List<GptEntry> list = GptRecovery.Missing(gptTableInfo, _sector, from x in Existing()
				select (Offset: x.Offset, Size: x.Size));
			Fill(list.Select((GptEntry e) => new Item
			{
				Gpt = e
			}));
			_st.Text = text + ((list.Count == 0) ? PDialog.L("Mọi phân vùng trong bảng GPT đều đã có trong bảng hiện tại - bảng phân vùng không bị mất mục nào.", "Every partition in the GPT table is already in the current table - no entry is missing.") : PDialog.L($"Có {list.Count} phân vùng có thể khôi phục từ GPT - chọn hành động ngay trên thẻ ở bước 2.", $"{list.Count} partition(s) can be restored from GPT - choose an action on the card in step 2."));
		}
		catch (Exception ex)
		{
			_st.Text = PDialog.L("Không đọc được GPT: ", "Could not read the GPT: ") + Diag.UserReason(ex);
		}
		finally
		{
			_prog.IsIndeterminate = false;
			SetBusy(on: false);
			Fill(_items.ToList());
		}
		static string okEn(bool v)
		{
			if (!v)
			{
				return "NOT valid / missing";
			}
			return "valid";
		}
		static string okVi(bool v)
		{
			if (!v)
			{
				return "KHÔNG hợp lệ / không có";
			}
			return "hợp lệ";
		}
	}

	private static string Quote(Guid g)
	{
		return "'{" + g.ToString("D") + "}'";
	}

	private async void RestoreSelected()
	{
		Item it = Selected();
		if (it == null || _busy)
		{
			return;
		}
		long off;
		long size;
		string value;
		if (it.Gpt != null)
		{
			off = it.Gpt.Offset(_sector);
			size = it.Gpt.Size(_sector);
			value = it.Gpt.TypeText + " " + PartFmt.Size(size);
		}
		else
		{
			off = it.Lost.Offset;
			size = it.Lost.Size;
			value = it.Lost.FileSystem + " " + PartFmt.Size(size);
		}
		if (Existing().Any(((long Offset, long Size, string Title) e) => e.Offset < off + size && off < e.Offset + e.Size))
		{
			PMsg.Info(this, "Vùng này chồng lên phân vùng đang có - không thể tạo lại mục. Hãy dùng [Cứu tệp].", Title);
			return;
		}
		long value2 = off / 1048576;
		if (!PMsg.Ask(this, PDialog.L($"Khôi phục = tạo lại MỤC phân vùng {value} tại {value2} MB.\nKHÔNG định dạng, KHÔNG ghi vào vùng dữ liệu. Phần mềm sẽ sao lưu bảng phân vùng hiện tại trước khi ghi.\n", $"Restore = recreate the partition ENTRY {value} at {value2} MB.\nNo format, nothing is written to the data area. The current partition table is backed up before writing.\n") + ((it.Lost != null && !it.Lost.Strong) ? PDialog.L("\n⚠ Bằng chứng YẾU - có thể là dữ liệu cũ đã bị ghi đè một phần.\n", "\n⚠ WEAK evidence - may be old data that was partly overwritten.\n") : "") + ((_disk.Style == "RAW") ? PDialog.L("\nỔ chưa khởi tạo (RAW): sẽ khởi tạo bảng GPT trống trước (chỉ ghi bảng phân vùng).\n", "\nUninitialized disk (RAW): an empty GPT table is created first (partition table only).\n") : "") + PDialog.L("\nKhôi phục ngay?", "\nRestore now?"), Title, warning: true))
		{
			return;
		}
		SetBusy(on: true);
		_prog.IsIndeterminate = true;
		_st.Text = "Đang khôi phục mục phân vùng...";
		try
		{
			string text = await Task.Run(() =>
			{
				try
				{
					if (PartitionMover.Blocked())
					{
						return PDialog.L("Có lần dời phân vùng / sửa hệ thống tệp dở dang hoặc nhật ký hỏng - mở trang Chia ổ để Chạy tiếp / Hoàn tác trước.", "A partition move / file system repair is unfinished or its log is damaged - open the Partition page to Resume / Undo first.");
					}
					int num = DiskPartitionManagerService.ResolveDisk(_disk.Number, _disk.UniqueId);
					DiskIdentity.Require(_disk.UniqueId, DiskPartitionManagerService.DiskIdFor(num, _disk.UniqueId), num);
					if (num != _disk.Number)
					{
						return PDialog.L($"Windows đã đánh số lại ổ (\"Ổ {_disk.Number}\" nay là \"Ổ {num}\") sau khi quét - hãy đóng hộp thoại, Đọc lại rồi quét lại.", $"Windows renumbered the disk (\"Disk {_disk.Number}\" is now \"Disk {num}\") after the scan - close this dialog, Reload and scan again.");
					}
					if (!DiskPartitionManagerService.RegionFree(num, off, size).Free)
					{
						return PDialog.L($"Vùng {off / 1048576} MB ({PartFmt.Size(size)}) trên ổ {num} không còn trống - bảng phân vùng đã đổi kể từ lúc quét. Hãy đóng hộp thoại, Đọc lại rồi quét lại.", $"The region at {off / 1048576} MB ({PartFmt.Size(size)}) on disk {num} is no longer free - the partition table changed since the scan. Close this dialog, Reload and scan again.");
					}
					_target = num;
					return "";
				}
				catch (Exception ex2)
				{
					return ex2.Message;
				}
			});
			if (text.Length > 0)
			{
				PMsg.Info(this, PDialog.L("Không khôi phục: " + text + "\nChưa thay đổi gì.", "Not restored: " + text + "\nNothing was changed."), Title);
				return;
			}
			int disk = _target;
			string backupErr = null;
			await Task.Run(() =>
			{
				try
				{
					DiskPartitionBackup.Backup(_disk);
				}
				catch (Exception ex2)
				{
					backupErr = Diag.UserReason(ex2);
				}
			});
			if (backupErr != null && !PMsg.Ask(this, PDialog.L("Không sao lưu được bảng phân vùng hiện tại (" + backupErr + ").\nVẫn tiếp tục khôi phục?", "Could not back up the current partition table (" + backupErr + ").\nContinue restoring anyway?"), Title, warning: true))
			{
				return;
			}
			string text2;
			if (it.Gpt == null || !(it.Gpt.TypeGuid != new Guid("ebd0a0a2-b9e5-4433-87c0-68b6b72699c7")))
			{
				string fs = it.Lost?.FileSystem ?? "NTFS";
				string style = _disk.Style;
				long dsz = _disk.Size;
				int sec = _sector;
				text2 = await Task.Run(() =>
				{
					try
					{
						return PartitionRestore.RestoreEntry(disk, style, dsz, sec, off, size, fs, (string l) =>
						{
							PartitionLog.Line(l);
						});
					}
					catch (Exception ex2)
					{
						return ex2.Message;
					}
				});
			}
			else
			{
				string ps = ((_disk.Style == "RAW") ? ("Initialize-Disk -Number " + disk + " -PartitionStyle GPT -ErrorAction Stop; ") : "") + "New-Partition -DiskNumber " + disk + " -Offset " + off + " -Size " + size + " -GptType " + Quote(it.Gpt.TypeGuid) + " -ErrorAction Stop | Out-Null";
				(int, string, string) tuple = await Task.Run(() => DiskPartitionManagerService.RunPs(ps, -1));
				text2 = ((tuple.Item1 == 0) ? "" : tuple.Item3);
			}
			if (text2.Length == 0)
			{
				Changed = true;
				PMsg.Info(this, PDialog.L("Đã tạo lại mục phân vùng. Mở File Explorer để kiểm tra dữ liệu; nếu Windows báo cần định dạng thì KHÔNG định dạng - dùng [Cứu tệp].\nBản sao lưu bảng phân vùng: " + DiskPartitionBackup.Dir, "Partition entry recreated. Open File Explorer to check the data; if Windows asks to format, do NOT format - use [Rescue files].\nPartition table backup: " + DiskPartitionBackup.Dir), Title);
				_st.Text = "✔ Đã khôi phục mục phân vùng. Đóng hộp thoại để đọc lại danh sách ổ.";
			}
			else
			{
				PMsg.Info(this, PDialog.L("Không tạo được: " + text2, "Could not create: " + text2), Title);
				_st.Text = PDialog.L("Không khôi phục được - xem thông báo.", "Could not restore - see the message.");
			}
		}
		catch (Exception ex)
		{
			PMsg.Info(this, PDialog.L("Không khôi phục được: ", "Recovery failed: ") + Diag.UserReason(ex), Title);
		}
		finally
		{
			_prog.IsIndeterminate = false;
			SetBusy(on: false);
			Fill(_items.ToList());
		}
	}

	private void RescueSelected()
	{
		Item item = Selected();
		if (item != null)
		{
			long off;
			long size;
			string rangeLabel;
			if (item.Gpt != null)
			{
				off = item.Gpt.Offset(_sector);
				size = item.Gpt.Size(_sector);
				rangeLabel = "Vùng GPT " + item.Gpt.TypeText + " · " + PartFmt.Size(size) + " · " + off / 1048576 + " MB";
			}
			else
			{
				off = item.Lost.Offset;
				size = item.Lost.Size;
				rangeLabel = "Vùng mất " + item.Lost.FileSystem + " · " + PartFmt.Size(size) + " · " + off / 1048576 + " MB";
			}
			int disk = _disk.Number;
			int sector = _sector;
			List<char> sameDiskLetters = (from p in _disk.Parts
				where p.Letter != '\0'
				select p.Letter).ToList();
			Func<IBlockDevice> rangeFactory = () => new SubRangeDevice(new PhysicalDiskDevice("\\\\.\\PhysicalDrive" + disk, sector, write: false), off, size, ownsInner: true);
			new DataRecoveryDialog(this, rangeFactory, rangeLabel, sector, sameDiskLetters).ShowDialog();
		}
	}
}
