using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class DataRecoveryDialog : PDialog
{
	private sealed class TrConv : IValueConverter
	{
		public object Convert(object v, Type t, object p, CultureInfo c)
		{
			if (!(v is string text) || !LanguageManager.IsEnglish)
			{
				return v;
			}
			return LanguageManager.Translate(text, toEnglish: true);
		}

		public object ConvertBack(object v, Type t, object p, CultureInfo c)
		{
			return v;
		}
	}

	private sealed class IntegrityBrushConv : IValueConverter
	{
		private static readonly Brush Good = Fz(5, 150, 105);

		private static readonly Brush Deep = Fz(2, 132, 199);

		private static readonly Brush Warn = Fz(217, 119, 6);

		private static Brush Fz(byte r, byte g, byte b)
		{
			SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromRgb(r, g, b));
			solidColorBrush.Freeze();
			return solidColorBrush;
		}

		public object Convert(object v, Type t, object p, CultureInfo c)
		{
			string text = (v as string) ?? "";
			if (!text.StartsWith("Tốt", StringComparison.Ordinal) && !text.StartsWith("Đang", StringComparison.Ordinal))
			{
				if (!text.StartsWith("Quét sâu", StringComparison.Ordinal))
				{
					return Warn;
				}
				return Deep;
			}
			return Good;
		}

		public object ConvertBack(object v, Type t, object p, CultureInfo c)
		{
			return v;
		}
	}

	private char _l;

	private readonly int _sector;

	private readonly int _diskNum;

	private readonly ComboBox _targetCombo = new ComboBox
	{
		MinWidth = 240.0,
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
	};

	private readonly ComboBox _modeCombo = new ComboBox
	{
		MinWidth = 250.0,
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
	};

	private readonly ComboBox _catCombo = new ComboBox
	{
		Width = 155.0,
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
	};

	private readonly TextBox _searchBox = new TextBox
	{
		Width = 210.0,
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
	};

	private readonly CheckBox _chkGoodOnly = new CheckBox
	{
		Content = "Chỉ tệp Nguyên vẹn",
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(4.0, 0.0, 8.0, 0.0)
	};

	private readonly CheckBox _chkKeepFolders = new CheckBox
	{
		Content = "Giữ cấu trúc thư mục gốc khi khôi phục",
		IsChecked = true,
		Margin = new Thickness(0.0, 6.0, 0.0, 2.0)
	};

	private readonly TreeView _folderTree = new TreeView
	{
		MinHeight = 310.0,
		MaxHeight = 350.0
	};

	private readonly ListBox _list = new ListBox
	{
		MinHeight = 310.0,
		MaxHeight = 350.0,
		SelectionMode = SelectionMode.Extended
	};

	private readonly ProgressBar _prog = new ProgressBar
	{
		Height = 7.0,
		Minimum = 0.0,
		Maximum = 100.0,
		Margin = new Thickness(0.0, 6.0, 0.0, 4.0),
		Visibility = Visibility.Collapsed
	};

	private readonly TextBlock _st = new TextBlock
	{
		FontSize = 12.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 2.0, 0.0, 4.0)
	};

	private readonly TextBox _dest;

	private readonly List<(char Letter, int DiskNum, string Label)> _targets = new List<(char, int, string)>();

	private List<DeletedFile> _allFiles = new List<DeletedFile>();

	private string _selectedFolderFilter = "";

	private NtfsUndelete.Volume _vol;

	private IBlockDevice _rawDev;

	private CancellationTokenSource _cts;

	private Func<IBlockDevice> _rangeFactory;

	private readonly HashSet<char> _forbid = new HashSet<char>();

	private char _scanLetter;

	private int _scanDisk = -1;

	private int _scanMode = -1;

	private bool _recovering;

	private Button _btnScan;

	private Button _btnStop;

	private readonly TextBox _pathBox = new TextBox
	{
		Width = 360.0,
		Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
		VerticalContentAlignment = VerticalAlignment.Center
	};

	private readonly CheckBox _chkLive = new CheckBox
	{
		Content = "Cứu CẢ tệp chưa xóa (phân vùng hỏng / RAW / lỡ format nhanh)",
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
	};

	private Button _btnAll;

	private Border[] _modeTiles = new Border[0];

	private string PathFilter
	{
		get
		{
			if (!(RecoveryPath.Canon(_pathBox.Text) == "\\"))
			{
				return RecoveryPath.Canon(_pathBox.Text);
			}
			return "";
		}
	}

	public DataRecoveryDialog(Window owner, char letter, int sector, int diskNumber = -1)
		: base(owner, "Cứu dữ liệu", "Khôi phục các tệp đã chọn", 940.0)
	{
		_l = letter;
		_sector = ((sector > 0) ? sector : 512);
		_diskNum = diskNumber;
		SetIcon("\ue721", Color.FromRgb(2, 132, 199));
		SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
		Subtitle.Text = "Chỉ ĐỌC ổ nguồn - không ghi gì lên ổ đang cứu. Làm theo 3 bước: chọn nơi cần cứu → chọn cách quét → chọn tệp và lưu sang ổ khác.";
		try
		{
			foreach (DriveInfo item in from x in DriveInfo.GetDrives()
				where x.IsReady
				select x)
			{
				char c = char.ToUpperInvariant(item.Name[0]);
				string value = (string.IsNullOrWhiteSpace(item.VolumeLabel) ? "Ổ đĩa" : item.VolumeLabel);
				_targets.Add((c, -1, $"{c}: [{value}] · {item.DriveFormat} · {PartFmt.Size(item.TotalSize)} (Trống {PartFmt.Size(item.AvailableFreeSpace)})"));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("PartitionDialogs.Catch", ex);
		}
		if (_l != '\0' && !_targets.Any(((char Letter, int DiskNum, string Label) t) => t.Letter == char.ToUpperInvariant(_l)))
		{
			_targets.Insert(0, (char.ToUpperInvariant(_l), _diskNum, $"Ổ {_l}: (Phân vùng đang chọn)"));
		}
		if (_diskNum >= 0)
		{
			_targets.Add(('\0', _diskNum, $"\ud83d\udcbd Toàn bộ Ổ cứng vật lý #{_diskNum} (Quét sâu Sector RAW)"));
		}
		foreach (var target in _targets)
		{
			_targetCombo.Items.Add(target.Label);
		}
		int num = _targets.FindIndex(((char Letter, int DiskNum, string Label) t) => _l != '\0' && t.Letter == char.ToUpperInvariant(_l));
		_targetCombo.SelectedIndex = ((num >= 0) ? num : ((_targets.Count <= 0) ? (-1) : 0));
		_targetCombo.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			if (_targetCombo.SelectedIndex >= 0 && _targetCombo.SelectedIndex < _targets.Count)
			{
				_l = _targets[_targetCombo.SelectedIndex].Letter;
				UpdateDefaultDest();
			}
		};
		_modeCombo.Items.Add("⚡ Quét nhanh $MFT + Phục dựng cây thư mục (NTFS)");
		_modeCombo.Items.Add("\ud83d\udd0d Quét sâu từng Sector (Deep Scan + Cứu RAW / Format)");
		_modeCombo.Items.Add("\ud83d\udd25 Quét toàn diện (Kết hợp $MFT + Deep Scan Sector)");
		_modeCombo.Items.Add("\ud83d\udcc1 Quản lý & Phân tích dung lượng thư mục đang có");
		_modeCombo.SelectedIndex = ((_l == '\0') ? 1 : 0);
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		wrapPanel.Children.Add(_targetCombo);
		wrapPanel.Children.Add(_modeCombo);
		Button btnScan = new Button
		{
			Content = "▶ Bắt đầu quét",
			Padding = new Thickness(14.0, 5.0, 14.0, 5.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			FontWeight = FontWeights.SemiBold
		};
		Button btnStop = new Button
		{
			Content = "⏹ Dừng",
			Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			IsEnabled = false
		};
		_btnScan = btnScan;
		_btnStop = btnStop;
		Button button = new Button
		{
			Content = "\ud83d\udcc2 Mở Explorer",
			Padding = new Thickness(10.0, 5.0, 10.0, 5.0),
			ToolTip = "Mở phân vùng này trong Windows File Explorer"
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			if (_l != '\0')
			{
				try
				{
					ShellLaunch.OpenFolder(_l + ":\\");
				}
				catch (Exception ex2)
				{
					Diag.Silent("PartitionDialogs.Catch", ex2);
				}
			}
		};
		wrapPanel.Children.Add(btnScan);
		wrapPanel.Children.Add(btnStop);
		wrapPanel.Children.Add(button);
		Body.Children.Add(wrapPanel);
		WrapPanel wrapPanel2 = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		TextBlock textBlock = new TextBlock
		{
			Text = "Thư mục cần cứu:",
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			FontSize = 12.0
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		wrapPanel2.Children.Add(textBlock);
		_pathBox.ToolTip = "VD: D:\\Tài liệu\\Kế toán  hoặc  \\Users\\Ten\\Desktop - để trống = cứu toàn bộ phân vùng. Tìm cả tệp trong thư mục con và tệp đã qua Thùng rác.";
		wrapPanel2.Children.Add(_pathBox);
		Button button2 = new Button
		{
			Content = "Chọn...",
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
		};
		button2.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				OpenFolderDialog openFolderDialog = new OpenFolderDialog
				{
					Title = "Chọn thư mục đã chứa tệp bị xóa"
				};
				if (_l != '\0')
				{
					openFolderDialog.InitialDirectory = _l + ":\\";
				}
				if (openFolderDialog.ShowDialog(this) == true)
				{
					_pathBox.Text = openFolderDialog.FolderName;
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("PartitionDialogs.Browse", ex2);
			}
		};
		wrapPanel2.Children.Add(button2);
		_chkLive.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		_chkLive.ToolTip = "Bật khi phân vùng báo RAW / không mở được / lỡ định dạng nhanh: cứu luôn các tệp đang có (đọc thẳng $MFT / bảng FAT, chỉ đọc).";
		wrapPanel2.Children.Add(_chkLive);
		Body.Children.Add(wrapPanel2);
		_pathBox.LostFocus += (object s, RoutedEventArgs e) =>
		{
			char dl = RecoveryPath.DriveOf(_pathBox.Text);
			int num3 = ((dl != '\0') ? _targets.FindIndex(((char Letter, int DiskNum, string Label) t) => t.Letter == dl) : (-1));
			if (num3 >= 0 && _targetCombo.SelectedIndex != num3)
			{
				_targetCombo.SelectedIndex = num3;
			}
			if (_allFiles.Count > 0)
			{
				ApplyFilter();
			}
		};
		_pathBox.KeyDown += (object s, KeyEventArgs e) =>
		{
			if (e.Key == Key.Return && _allFiles.Count > 0)
			{
				ApplyFilter();
			}
		};
		WrapPanel wrapPanel3 = new WrapPanel
		{
			Margin = new Thickness(0.0, 2.0, 0.0, 6.0)
		};
		wrapPanel3.Children.Add(new TextBlock
		{
			Text = "Tìm tệp:",
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			FontSize = 12.0
		});
		_searchBox.ToolTip = "Nhập tên tệp hoặc đuôi tệp (VD: .docx, .xlsx, .jpg, .pdf, baocao...)";
		wrapPanel3.Children.Add(_searchBox);
		string[] array = new string[7] { "Tất cả loại tệp", "Tài liệu", "Hình ảnh", "Video & Âm thanh", "Tập tin nén", "Thực thi & Hệ thống", "Khác" };
		foreach (string newItem in array)
		{
			_catCombo.Items.Add(newItem);
		}
		_catCombo.SelectedIndex = 0;
		wrapPanel3.Children.Add(_catCombo);
		wrapPanel3.Children.Add(_chkGoodOnly);
		Button button3 = new Button
		{
			Content = "Chọn tất cả",
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			FontSize = 11.5
		};
		button3.Click += (object s, RoutedEventArgs e) =>
		{
			_list.SelectAll();
		};
		Button button4 = new Button
		{
			Content = "Bỏ chọn",
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			FontSize = 11.5
		};
		button4.Click += (object s, RoutedEventArgs e) =>
		{
			_list.UnselectAll();
		};
		wrapPanel3.Children.Add(button3);
		wrapPanel3.Children.Add(button4);
		_btnAll = new Button
		{
			Content = "\ud83d\udcbe Cứu TẤT CẢ tệp đang lọc",
			Padding = new Thickness(12.0, 3.0, 12.0, 3.0),
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
			FontSize = 11.5,
			FontWeight = FontWeights.SemiBold,
			IsEnabled = false,
			ToolTip = "Cứu mọi tệp khớp bộ lọc hiện tại (thư mục cần cứu / loại tệp / tên) - không giới hạn 5000 dòng đang hiện. Để trống thư mục = cả phân vùng."
		};
		_btnAll.Click += (object s, RoutedEventArgs e) =>
		{
			List<DeletedFile> list = Filtered();
			if (list.Count != 0 && CheckDest(out var dir))
			{
				long b = list.Sum((DeletedFile x) => Math.Max(0L, x.Size));
				if (PMsg.Ask(this, PDialog.L($"Cứu {list.Count:N0} tệp ({PartFmt.Size(b)}) vào:\n{dir}\n\nGiữ nguyên cây thư mục gốc. Tiếp tục?", $"Recover {list.Count:N0} files ({PartFmt.Size(b)}) to:\n{dir}\n\nThe original folder tree is kept. Continue?"), Title))
				{
					RecoverAsync(list, dir);
				}
			}
		};
		wrapPanel3.Children.Add(_btnAll);
		Body.Children.Add(wrapPanel3);
		Body.Children.Add(_prog);
		_st.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		_st.Text = "Hãy chọn phân vùng và chế độ quét rồi bấm [▶ Bắt đầu quét].";
		Body.Children.Add(_st);
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 4.0, 0.0, 6.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(250.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(8.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		Border border = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(6.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		StackPanel stackPanel = new StackPanel();
		TextBlock textBlock2 = new TextBlock
		{
			Text = "\ud83d\udcc1 CÂY THƯ MỤC & PHÂN LOẠI",
			FontSize = 11.0,
			FontWeight = FontWeights.Bold,
			Margin = new Thickness(4.0, 2.0, 4.0, 4.0)
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock2);
		stackPanel.Children.Add(_folderTree);
		border.Child = stackPanel;
		Grid.SetColumn(border, 0);
		grid.Children.Add(border);
		Border border2 = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(6.0)
		};
		border2.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border2.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		StackPanel stackPanel2 = new StackPanel();
		TextBlock textBlock3 = new TextBlock
		{
			Text = "\ud83d\udcc4 DANH SÁCH TỆP (Giữ Ctrl / Shift để chọn nhiều tệp cần cứu)",
			FontSize = 11.0,
			FontWeight = FontWeights.Bold,
			Margin = new Thickness(4.0, 2.0, 4.0, 4.0)
		};
		textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel2.Children.Add(textBlock3);
		SetupVirtualList();
		stackPanel2.Children.Add(_list);
		border2.Child = stackPanel2;
		Grid.SetColumn(border2, 2);
		grid.Children.Add(border2);
		Body.Children.Add(grid);
		string text = (from d in DriveInfo.GetDrives()
			where d.IsReady && (_l == '\0' || char.ToUpperInvariant(d.Name[0]) != char.ToUpperInvariant(_l)) && d.DriveType == DriveType.Fixed
			select d.Name).FirstOrDefault() ?? (from d in DriveInfo.GetDrives()
			where d.IsReady && (_l == '\0' || char.ToUpperInvariant(d.Name[0]) != char.ToUpperInvariant(_l))
			select d.Name).FirstOrDefault() ?? "D:\\";
		_dest = Input("Thư mục lưu tệp khôi phục (BẮT BUỘC nằm trên ổ đĩa khác ổ đang cứu để không ghi đè dữ liệu):", text.TrimEnd('\\') + "\\CA05_KhoiPhuc_" + ((_l != '\0') ? _l.ToString() : ("Disk" + Math.Max(0, _diskNum))));
		_chkKeepFolders.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		Body.Children.Add(_chkKeepFolders);
		TextBlock textBlock4 = Body.Children.OfType<TextBlock>().LastOrDefault();
		Body.Children.Clear();
		wrapPanel.Children.Clear();
		wrapPanel2.Children.Remove(_chkLive);
		StackPanel stackPanel3 = Section("1", "Chọn nơi cần cứu", "Phân vùng / ổ đĩa đã chứa tệp bị mất. Biết thư mục cũ thì nhập vào để cứu nhanh, gọn hơn (để trống = cả phân vùng).");
		_targetCombo.MinHeight = 34.0;
		_targetCombo.HorizontalAlignment = HorizontalAlignment.Stretch;
		_targetCombo.Margin = new Thickness(0.0, 0.0, 0.0, 8.0);
		_targetCombo.FontSize = 13.0;
		stackPanel3.Children.Add(_targetCombo);
		stackPanel3.Children.Add(wrapPanel2);
		StackPanel stackPanel4 = Section("2", "Chọn cách quét", "Không chắc thì chọn Quét nhanh trước - không thấy tệp cần tìm mới dùng Quét sâu.");
		UniformGrid uniformGrid = new UniformGrid
		{
			Columns = 4
		};
		Border[] tiles = new Border[4]
		{
			PDialog.Tile("\ue945", "Quét nhanh", "Tệp vừa xóa / đã qua Thùng rác. Giữ nguyên tên và thư mục gốc.", "Vài giây - vài phút", () =>
			{
				_modeCombo.SelectedIndex = 0;
			}),
			PDialog.Tile("\ue721", "Quét sâu", "Ổ báo RAW, lỡ định dạng, mất phân vùng: dò từng sector theo chữ ký tệp.", "Lâu - theo dung lượng", () =>
			{
				_modeCombo.SelectedIndex = 1;
			}),
			PDialog.Tile("\ue9d9", "Toàn diện", "Kết hợp Quét nhanh + Quét sâu - tìm được nhiều tệp nhất.", "Lâu nhất", () =>
			{
				_modeCombo.SelectedIndex = 2;
			}),
			PDialog.Tile("\ue8b7", "Phân tích thư mục", "Xem cây thư mục / dung lượng các tệp đang có (không phải cứu tệp).", "Nhanh", () =>
			{
				if (_modeCombo.Items.Count > 3)
				{
					_modeCombo.SelectedIndex = 3;
				}
			})
		};
		Border[] array2 = tiles;
		foreach (Border element in array2)
		{
			uniformGrid.Children.Add(element);
		}
		_modeTiles = tiles;
		_modeCombo.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Mark();
		};
		Mark();
		stackPanel4.Children.Add(uniformGrid);
		_chkLive.Margin = new Thickness(0.0, 2.0, 0.0, 6.0);
		stackPanel4.Children.Add(_chkLive);
		WrapPanel wrapPanel4 = new WrapPanel
		{
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		btnScan.MinHeight = 34.0;
		btnScan.Padding = new Thickness(18.0, 5.0, 18.0, 5.0);
		if (Application.Current?.TryFindResource("PrimaryButton") is Style style)
		{
			btnScan.Style = style;
		}
		wrapPanel4.Children.Add(btnScan);
		wrapPanel4.Children.Add(btnStop);
		wrapPanel4.Children.Add(button);
		stackPanel4.Children.Add(wrapPanel4);
		stackPanel4.Children.Add(_prog);
		stackPanel4.Children.Add(_st);
		StackPanel stackPanel5 = Section("3", "Chọn tệp và lưu", "Lọc theo tên / loại tệp, chọn thư mục bên trái; giữ Ctrl / Shift để chọn nhiều tệp. Luôn lưu sang ổ KHÁC ổ đang cứu.");
		stackPanel5.Children.Add(wrapPanel3);
		stackPanel5.Children.Add(grid);
		if (textBlock4 != null)
		{
			stackPanel5.Children.Add(textBlock4);
		}
		stackPanel5.Children.Add(_dest);
		stackPanel5.Children.Add(_chkKeepFolders);
		Ok.IsEnabled = false;
		DispatcherTimer searchDelay = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(300L)
		};
		searchDelay.Tick += (object? s, EventArgs e) =>
		{
			searchDelay.Stop();
			ApplyFilter();
		};
		_searchBox.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			searchDelay.Stop();
			searchDelay.Start();
		};
		Closed += (object? s, EventArgs e) =>
		{
			searchDelay.Stop();
		};
		_catCombo.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			ApplyFilter();
		};
		_chkGoodOnly.Click += (object s, RoutedEventArgs e) =>
		{
			ApplyFilter();
		};
		_folderTree.SelectedItemChanged += (object s, RoutedPropertyChangedEventArgs<object> e) =>
		{
			if (_folderTree.SelectedItem is TreeViewItem { Tag: string tag })
			{
				_selectedFolderFilter = tag;
				ApplyFilter();
			}
		};
		btnStop.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				_cts?.Cancel();
			}
			catch (Exception ex2)
			{
				Diag.Silent("PartitionDialogs.Catch", ex2);
			}
		};
		btnScan.Click += async (object s, RoutedEventArgs e) =>
		{
			if (_recovering)
			{
				return;
			}
			btnScan.IsEnabled = false;
			btnStop.IsEnabled = true;
			_prog.Visibility = Visibility.Visible;
			_prog.Value = 0.0;
			_allFiles = new List<DeletedFile>();
			_list.ItemsSource = null;
			_folderTree.Items.Clear();
			_selectedFolderFilter = "";
			int mode = _modeCombo.SelectedIndex;
			int selectedIndex = _targetCombo.SelectedIndex;
			char curLetter = ((selectedIndex >= 0 && selectedIndex < _targets.Count) ? _targets[selectedIndex].Letter : _l);
			int curDisk = ((selectedIndex >= 0 && selectedIndex < _targets.Count && _targets[selectedIndex].DiskNum >= 0) ? _targets[selectedIndex].DiskNum : Math.Max(0, _diskNum));
			_scanLetter = curLetter;
			_scanDisk = ((_rangeFactory != null) ? (-1) : ((curLetter != '\0') ? NativeLayout.DiskOfLetter(curLetter) : curDisk));
			_cts = new CancellationTokenSource();
			CancellationToken token = _cts.Token;
			bool live = _chkLive.IsChecked == true;
			string pfScan = PathFilter;
			int cap = (live ? 3000000 : 500000);
			try
			{
				List<DeletedFile> allFiles = await Task.Run(() =>
				{
					List<DeletedFile> list = new List<DeletedFile>();
					_vol?.Dispose();
					_vol = null;
					_rawDev?.Dispose();
					_rawDev = null;
					if (mode == 3 && curLetter != '\0')
					{
						ScanActiveDirectoryTree(curLetter + ":" + ((pfScan.Length > 0 && Directory.Exists(curLetter + ":" + pfScan)) ? (pfScan + "\\") : "\\"), list, (string p) =>
						{
							DataRecoveryDialog dataRecoveryDialog = this;
							Dispatcher.BeginInvoke((Action)(() =>
							{
								dataRecoveryDialog._prog.IsIndeterminate = true;
								dataRecoveryDialog._st.Text = "Đang phân tích cây thư mục: " + p;
							}));
						}, token);
						return list;
					}
					if ((mode == 0 || mode == 2) && (curLetter != '\0' || _rangeFactory != null))
					{
						IBlockDevice blockDevice = null;
						try
						{
							IBlockDevice blockDevice3;
							if (_rangeFactory == null)
							{
								IBlockDevice blockDevice2 = new PhysicalDiskDevice("\\\\.\\" + curLetter + ":", _sector, write: false);
								blockDevice3 = blockDevice2;
							}
							else
							{
								blockDevice3 = _rangeFactory();
							}
							blockDevice = blockDevice3;
							_vol = NtfsUndelete.Open(blockDevice);
							List<DeletedFile> collection = NtfsUndelete.Scan(_vol, (double f) =>
							{
								Dispatcher.BeginInvoke((Action)(() =>
								{
									_prog.IsIndeterminate = false;
									_prog.Value = Math.Round(f * (double)((mode == 2) ? 50 : 100));
									_st.Text = $"Đang quét bảng $MFT & dựng cây thư mục ổ {curLetter}: ... {(int)(f * 100.0)}%";
								}));
							}, token, cap, live);
							list.AddRange(collection);
						}
						catch (OperationCanceledException)
						{
							throw;
						}
						catch (Exception ex5)
						{
							Exception ex6 = ex5;
							Exception ex7 = ex6;
							bool flag = false;
							if (blockDevice != null && _vol == null)
							{
								try
								{
									List<DeletedFile> list2 = FatUndelete.Scan(blockDevice, (double f) =>
									{
										Dispatcher.BeginInvoke((Action)(() =>
										{
											_prog.IsIndeterminate = false;
											_prog.Value = Math.Round(f * (double)((mode == 2) ? 50 : 100));
											_st.Text = $"Đang duyệt thư mục FAT32 / exFAT tìm tệp đã xóa... {(int)(f * 100.0)}%";
										}));
									}, token, cap, live);
									if (list2.Count > 0)
									{
										list.AddRange(list2);
										_rawDev = blockDevice;
										flag = true;
									}
								}
								catch (OperationCanceledException)
								{
									throw;
								}
								catch (Exception ex9)
								{
									Diag.Silent("PartitionDialogs.Catch", ex9);
								}
								if (!flag)
								{
									try
									{
										FatRebuild.Result result = FatRebuild.Scan(blockDevice, Math.Min(blockDevice.Length, 2199023255552L), (double f) =>
										{
											Dispatcher.BeginInvoke((Action)(() =>
											{
												_prog.IsIndeterminate = false;
												_prog.Value = Math.Round(f * (double)((mode == 2) ? 50 : 100));
												_st.Text = PDialog.L($"Đang dựng lại FAT32 từ các thư mục còn sót... {(int)(f * 100.0)}%", $"Rebuilding FAT32 from surviving folders... {(int)(f * 100.0)}%");
											}));
										}, token);
										if (result.Files.Count > 0)
										{
											list.AddRange(result.Files);
											_rawDev = blockDevice;
											flag = true;
										}
									}
									catch (OperationCanceledException)
									{
										throw;
									}
									catch (Exception ex11)
									{
										Diag.Silent("PartitionDialogs.FatRebuild", ex11);
									}
								}
								if (!flag)
								{
									try
									{
										blockDevice.Dispose();
									}
									catch (Exception ex12)
									{
										Diag.Silent("PartitionDialogs.Catch", ex12);
									}
								}
							}
							if (!flag && mode == 0)
							{
								Dispatcher.BeginInvoke((Action)(() =>
								{
									_st.Text = ex7.Message + " → Đang chuyển sang Quét sâu Sector...";
								}));
								mode = 1;
							}
						}
					}
					if (mode == 1 || mode == 2)
					{
						IBlockDevice blockDevice4;
						if (_vol == null)
						{
							if (_rawDev == null)
							{
								if (_rangeFactory == null)
								{
									if (curLetter == '\0')
									{
										IBlockDevice blockDevice2 = new PhysicalDiskDevice(curDisk, DiskPartitionManagerService.DiskInfo(curDisk).Size, _sector);
										blockDevice4 = blockDevice2;
									}
									else
									{
										IBlockDevice blockDevice2 = new PhysicalDiskDevice("\\\\.\\" + curLetter + ":", _sector, write: false);
										blockDevice4 = blockDevice2;
									}
								}
								else
								{
									blockDevice4 = _rangeFactory();
								}
							}
							else
							{
								blockDevice4 = _rawDev;
							}
						}
						else
						{
							blockDevice4 = _vol.Dev;
						}
						IBlockDevice blockDevice5 = blockDevice4;
						if (_vol == null)
						{
							_rawDev = blockDevice5;
						}
						List<DeletedFile> collection2 = NtfsUndelete.DeepScanCarve(blockDevice5, long.MaxValue, (double f) =>
						{
							Dispatcher.BeginInvoke((Action)(() =>
							{
								_prog.IsIndeterminate = false;
								_prog.Value = (double)((mode == 2) ? 50 : 0) + Math.Round(f * (double)((mode == 2) ? 50 : 100));
								_st.Text = $"Đang quét sâu từng Sector (File Signature Carving)... {(int)(f * 100.0)}%";
							}));
						}, token);
						list.AddRange(collection2);
					}
					return list;
				}, token);
				_allFiles = allFiles;
				_scanMode = mode;
				BuildFolderTree();
				ApplyFilter();
			}
			catch (OperationCanceledException)
			{
				_st.Text = $"Đã dừng quét theo yêu cầu. Đã ghi nhận {_allFiles.Count:N0} tệp.";
				BuildFolderTree();
				ApplyFilter();
			}
			catch (Exception ex3)
			{
				_st.Text = PDialog.L("Không quét được: ", "Could not scan: ") + Diag.UserReason(ex3);
			}
			finally
			{
				_prog.IsIndeterminate = false;
				_prog.Visibility = Visibility.Collapsed;
				btnScan.IsEnabled = true;
				btnStop.IsEnabled = false;
			}
		};
		Closing += (object? s, CancelEventArgs e) =>
		{
			if (_recovering)
			{
				e.Cancel = true;
				try
				{
					_cts?.Cancel();
				}
				catch (Exception ex2)
				{
					Diag.Silent("PartitionDialogs.Catch", ex2);
				}
				_st.Text = PDialog.L("Đang dừng khôi phục - đóng lại sau khi dừng xong.", "Stopping recovery - close again once it has stopped.");
			}
		};
		Closed += (object? s, EventArgs e) =>
		{
			try
			{
				_cts?.Cancel();
			}
			catch (Exception ex2)
			{
				Diag.Silent("PartitionDialogs.Catch", ex2);
			}
			_vol?.Dispose();
			_rawDev?.Dispose();
		};
		void Mark()
		{
			for (int i = 0; i < tiles.Length; i++)
			{
				PDialog.SetTileSelected(tiles[i], i == _modeCombo.SelectedIndex);
				tiles[i].Visibility = ((i >= _modeCombo.Items.Count) ? Visibility.Collapsed : Visibility.Visible);
			}
		}
	}

	public DataRecoveryDialog(Window owner, Func<IBlockDevice> rangeFactory, string rangeLabel, int sector, IEnumerable<char> sameDiskLetters)
		: this(owner, '\0', sector)
	{
		_rangeFactory = rangeFactory;
		foreach (char item in sameDiskLetters ?? new char[0])
		{
			_forbid.Add(char.ToUpperInvariant(item));
		}
		_targets.Clear();
		_targetCombo.Items.Clear();
		_targets.Add(('\0', -1, rangeLabel));
		_targetCombo.Items.Add(rangeLabel);
		_targetCombo.SelectedIndex = 0;
		if (_modeCombo.Items.Count > 3)
		{
			_modeCombo.Items.RemoveAt(3);
		}
		_modeCombo.SelectedIndex = 0;
		if (_modeTiles.Length > 3)
		{
			_modeTiles[3].Visibility = Visibility.Collapsed;
		}
		Subtitle.Text = "Cứu tệp từ vùng đĩa KHÔNG còn trong bảng phân vùng (chỉ đọc 100%): " + rangeLabel + " · NTFS qua $MFT, FAT32 / exFAT qua mục đã xóa, hoặc quét sâu chữ ký.";
		string text = (from d in DriveInfo.GetDrives()
			where d.IsReady && d.DriveType == DriveType.Fixed && !_forbid.Contains(char.ToUpperInvariant(d.Name[0]))
			select d.Name).FirstOrDefault() ?? (from d in DriveInfo.GetDrives()
			where d.IsReady && !_forbid.Contains(char.ToUpperInvariant(d.Name[0]))
			select d.Name).FirstOrDefault() ?? "D:\\";
		_dest.Text = text.TrimEnd('\\') + "\\CA05_KhoiPhuc_VungMat";
	}

	private void UpdateDefaultDest()
	{
		if (_dest != null)
		{
			string text = (from d in DriveInfo.GetDrives()
				where d.IsReady && (_l == '\0' || char.ToUpperInvariant(d.Name[0]) != char.ToUpperInvariant(_l)) && d.DriveType == DriveType.Fixed
				select d.Name).FirstOrDefault() ?? "D:\\";
			_dest.Text = text.TrimEnd('\\') + "\\CA05_KhoiPhuc_" + ((_l != '\0') ? _l.ToString() : "Disk");
		}
	}

	private static void ScanActiveDirectoryTree(string rootPath, List<DeletedFile> output, Action<string> progress, CancellationToken ct)
	{
		Stack<string> stack = new Stack<string>();
		stack.Push(rootPath);
		int num = 0;
		while (stack.Count > 0 && output.Count < 200000)
		{
			ct.ThrowIfCancellationRequested();
			string text = stack.Pop();
			if (++num % 25 == 0)
			{
				progress?.Invoke(text);
			}
			try
			{
				string[] directories = Directory.GetDirectories(text);
				foreach (string text2 in directories)
				{
					if (string.Equals(Path.GetFileName(text2), "System Volume Information", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					try
					{
						if ((File.GetAttributes(text2) & FileAttributes.ReparsePoint) != 0)
						{
							continue;
						}
					}
					catch (Exception ex)
					{
						Diag.Silent("PartitionDialogs.Catch", ex);
						continue;
					}
					stack.Push(text2);
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("PartitionDialogs.Catch", ex2);
			}
			try
			{
				string[] directories = Directory.GetFiles(text);
				foreach (string fileName in directories)
				{
					try
					{
						FileInfo fileInfo = new FileInfo(fileName);
						string text3 = fileInfo.DirectoryName ?? rootPath;
						if (text3.Length > 2 && text3[1] == ':')
						{
							text3 = text3.Substring(2);
						}
						bool flag = text3.IndexOf("$Recycle.Bin", StringComparison.OrdinalIgnoreCase) >= 0;
						output.Add(new DeletedFile
						{
							Record = output.Count + 1,
							Name = fileInfo.Name,
							FolderPath = (string.IsNullOrEmpty(text3) ? "\\" : text3),
							Size = fileInfo.Length,
							ModifiedUtc = fileInfo.LastWriteTimeUtc,
							Category = NtfsUndelete.ClassifyExtension(fileInfo.Name),
							Integrity = (flag ? "Trong Thùng rác ($Recycle.Bin)" : "Đang tồn tại trên ổ"),
							Resident = false
						});
						if (output.Count >= 200000)
						{
							break;
						}
					}
					catch (Exception ex3)
					{
						Diag.Silent("PartitionDialogs.Catch", ex3);
					}
				}
			}
			catch (Exception ex4)
			{
				Diag.Silent("PartitionDialogs.Catch", ex4);
			}
		}
	}

	private void BuildFolderTree()
	{
		_folderTree.Items.Clear();
		long b = _allFiles.Sum((DeletedFile f) => Math.Max(0L, f.Size));
		TreeViewItem treeViewItem = new TreeViewItem
		{
			Header = $"\ud83d\uddc2 Tất cả thư mục ({_allFiles.Count:N0} tệp · {PartFmt.Size(b)})",
			Tag = "",
			IsExpanded = true,
			FontWeight = FontWeights.SemiBold
		};
		treeViewItem.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		foreach (IGrouping<string, DeletedFile> item in (from f in _allFiles
			group f by (!string.IsNullOrEmpty(f.FolderPath)) ? f.FolderPath : "\\Thư mục gốc (Root)" into g
			orderby g.Count() descending
			select g).Take(250))
		{
			long b2 = item.Sum((DeletedFile x) => Math.Max(0L, x.Size));
			TreeViewItem treeViewItem2 = new TreeViewItem
			{
				Header = $"\ud83d\udcc1 {item.Key} ({item.Count():N0} · {PartFmt.Size(b2)})",
				Tag = item.Key,
				FontWeight = FontWeights.Normal
			};
			treeViewItem2.SetResourceReference(Control.ForegroundProperty, "TextBrush");
			treeViewItem.Items.Add(treeViewItem2);
		}
		_folderTree.Items.Add(treeViewItem);
	}

	private void SetupVirtualList()
	{
		VirtualizingPanel.SetIsVirtualizing(_list, value: true);
		VirtualizingPanel.SetVirtualizationMode(_list, VirtualizationMode.Recycling);
		ScrollViewer.SetCanContentScroll(_list, canContentScroll: true);
		TrConv tr = new TrConv();
		FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(Grid));
		frameworkElementFactory.SetValue(FrameworkElement.MarginProperty, new Thickness(0.0, 2.0, 0.0, 2.0));
		GridLength[] array = new GridLength[5]
		{
			new GridLength(2.2, GridUnitType.Star),
			new GridLength(1.6, GridUnitType.Star),
			new GridLength(90.0),
			new GridLength(120.0),
			new GridLength(155.0)
		};
		foreach (GridLength gridLength in array)
		{
			FrameworkElementFactory frameworkElementFactory2 = new FrameworkElementFactory(typeof(ColumnDefinition));
			frameworkElementFactory2.SetValue(ColumnDefinition.WidthProperty, gridLength);
			frameworkElementFactory.AppendChild(frameworkElementFactory2);
		}
		frameworkElementFactory.AppendChild(Col("Name", 0, 12.5, bold: true, "TextBrush", new Thickness(0.0)));
		frameworkElementFactory.AppendChild(Col("FolderPath", 1, 11.5, bold: false, "TextMutedBrush", new Thickness(6.0, 0.0, 6.0, 0.0), right: false, mono: false, translate: true));
		frameworkElementFactory.AppendChild(Col("SizeText", 2, 11.5, bold: false, "TextBrush", new Thickness(4.0, 0.0, 8.0, 0.0), right: true, mono: true));
		frameworkElementFactory.AppendChild(Col("DateText", 3, 11.0, bold: false, "TextMutedBrush", new Thickness(4.0, 0.0, 6.0, 0.0)));
		FrameworkElementFactory frameworkElementFactory3 = Col("Integrity", 4, 11.0, bold: true, null, new Thickness(0.0), right: false, mono: false, translate: true);
		frameworkElementFactory3.SetBinding(TextBlock.ForegroundProperty, new Binding("Integrity")
		{
			Converter = new IntegrityBrushConv()
		});
		frameworkElementFactory.AppendChild(frameworkElementFactory3);
		frameworkElementFactory.SetBinding(FrameworkElement.ToolTipProperty, new Binding("Tip")
		{
			Converter = tr
		});
		_list.ItemTemplate = new DataTemplate
		{
			VisualTree = frameworkElementFactory
		};
		FrameworkElementFactory Col(string path, int col, double size, bool bold, string brush, Thickness m, bool right = false, bool mono = false, bool translate = false)
		{
			FrameworkElementFactory frameworkElementFactory4 = new FrameworkElementFactory(typeof(TextBlock));
			Binding binding = new Binding(path);
			if (translate)
			{
				binding.Converter = tr;
			}
			frameworkElementFactory4.SetBinding(TextBlock.TextProperty, binding);
			frameworkElementFactory4.SetValue(TextBlock.FontSizeProperty, size);
			frameworkElementFactory4.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
			frameworkElementFactory4.SetValue(FrameworkElement.MarginProperty, m);
			if (bold)
			{
				frameworkElementFactory4.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
			}
			if (right)
			{
				frameworkElementFactory4.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
			}
			if (mono)
			{
				frameworkElementFactory4.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Cascadia Mono, Consolas"));
			}
			if (brush != null)
			{
				frameworkElementFactory4.SetResourceReference(TextBlock.ForegroundProperty, brush);
			}
			frameworkElementFactory4.SetValue(Grid.ColumnProperty, col);
			return frameworkElementFactory4;
		}
	}

	private List<DeletedFile> Filtered()
	{
		string q = (_searchBox.Text ?? "").Trim();
		string cat = ((_catCombo.SelectedIndex > 0) ? ((_catCombo.SelectedItem as string) ?? "") : "");
		bool valueOrDefault = _chkGoodOnly.IsChecked == true;
		string pf = PathFilter;
		IEnumerable<DeletedFile> source = _allFiles;
		if (pf.Length > 0)
		{
			source = source.Where((DeletedFile f) => RecoveryPath.Under(f, pf));
		}
		if (!string.IsNullOrEmpty(_selectedFolderFilter))
		{
			source = source.Where((DeletedFile f) => string.Equals(f.FolderPath, _selectedFolderFilter, StringComparison.OrdinalIgnoreCase));
		}
		if (!string.IsNullOrEmpty(cat))
		{
			source = source.Where((DeletedFile f) => string.Equals(f.Category, cat, StringComparison.OrdinalIgnoreCase));
		}
		if (valueOrDefault)
		{
			source = source.Where((DeletedFile f) => f.Integrity.StartsWith("Tốt", StringComparison.OrdinalIgnoreCase) || f.Integrity.StartsWith("Đang", StringComparison.OrdinalIgnoreCase) || f.Integrity.StartsWith("Trong", StringComparison.OrdinalIgnoreCase));
		}
		if (q.Length > 0)
		{
			source = source.Where((DeletedFile f) => (f.Name ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || (f.FolderPath ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
		}
		return source.ToList();
	}

	private void ApplyFilter()
	{
		string q = (_searchBox.Text ?? "").Trim();
		string cat = ((_catCombo.SelectedIndex > 0) ? ((_catCombo.SelectedItem as string) ?? "") : "");
		bool valueOrDefault = _chkGoodOnly.IsChecked == true;
		string pf = PathFilter;
		IEnumerable<DeletedFile> source = _allFiles;
		if (pf.Length > 0)
		{
			source = source.Where((DeletedFile f) => RecoveryPath.Under(f, pf));
		}
		if (!string.IsNullOrEmpty(_selectedFolderFilter))
		{
			source = source.Where((DeletedFile f) => string.Equals(f.FolderPath, _selectedFolderFilter, StringComparison.OrdinalIgnoreCase));
		}
		if (!string.IsNullOrEmpty(cat))
		{
			source = source.Where((DeletedFile f) => string.Equals(f.Category, cat, StringComparison.OrdinalIgnoreCase));
		}
		if (valueOrDefault)
		{
			source = source.Where((DeletedFile f) => f.Integrity.StartsWith("Tốt", StringComparison.OrdinalIgnoreCase) || f.Integrity.StartsWith("Đang", StringComparison.OrdinalIgnoreCase) || f.Integrity.StartsWith("Trong", StringComparison.OrdinalIgnoreCase));
		}
		if (q.Length > 0)
		{
			source = source.Where((DeletedFile f) => (f.Name ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || (f.FolderPath ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
		}
		List<DeletedFile> list = (from f in source
			orderby f.Integrity.StartsWith("Tốt", StringComparison.Ordinal) descending, f.Name
			select f).ToList();
		_list.ItemsSource = list;
		list.Sum((DeletedFile x) => Math.Max(0L, x.Size));
		int count = list.Count;
		_st.Text = PDialog.L($"Hiển thị {list.Count:N0} / {count:N0} tệp khớp ({_allFiles.Count:N0} tệp tìm thấy). Chọn tệp rồi bấm [Khôi phục các tệp đã chọn], hoặc [\ud83d\udcbe Cứu TẤT CẢ tệp đang lọc].", $"Showing {list.Count:N0} / {count:N0} matching files ({_allFiles.Count:N0} found). Select files and click [Recover selected files], or [\ud83d\udcbe Recover ALL filtered files].");
		Ok.IsEnabled = list.Count > 0 && !_recovering;
		if (_btnAll != null)
		{
			_btnAll.IsEnabled = count > 0 && !_recovering;
		}
	}

	protected override bool Validate()
	{
		if (_recovering || !CheckDest(out var dir))
		{
			return false;
		}
		List<DeletedFile> list = new List<DeletedFile>();
		foreach (object selectedItem in _list.SelectedItems)
		{
			if (selectedItem is ListBoxItem { Tag: DeletedFile tag })
			{
				list.Add(tag);
			}
			else if (selectedItem is DeletedFile item)
			{
				list.Add(item);
			}
		}
		if (list.Count == 0)
		{
			PMsg.Info(this, "Hãy chọn ít nhất 1 tệp trong danh sách (hoặc bấm nút 'Chọn tất cả') trước khi khôi phục.", Title);
			return false;
		}
		RecoverAsync(list, dir);
		return false;
	}

	private bool CheckDest(out string dir)
	{
		dir = (_dest.Text ?? "").Trim();
		HashSet<char> hashSet = new HashSet<char>(_forbid);
		if (_scanLetter != '\0')
		{
			hashSet.Add(char.ToUpperInvariant(_scanLetter));
		}
		if (_l != '\0')
		{
			hashSet.Add(char.ToUpperInvariant(_l));
		}
		if (_scanDisk >= 0)
		{
			foreach (char item in NativeLayout.LettersOnDisk(_scanDisk))
			{
				hashSet.Add(char.ToUpperInvariant(item));
			}
		}
		bool flag = dir.Length >= 3 && char.IsLetter(dir[0]) && dir[1] == ':' && (dir[2] == '\\' || dir[2] == '/');
		if (flag && !hashSet.Contains(char.ToUpperInvariant(dir[0])))
		{
			return true;
		}
		PMsg.Info(this, (!flag) ? "Hãy nhập đường dẫn đầy đủ có ký tự ổ, VD D:\\CA05_KhoiPhuc." : ("Thư mục lưu BẮT BUỘC nằm trên Ổ CỨNG VẬT LÝ KHÁC với đĩa đang cứu (các ổ cùng đĩa: " + string.Join(", ", from c in hashSet
			orderby c
			select c + ":") + ") để không ghi đè lên vùng dữ liệu cần khôi phục."), Title);
		return false;
	}

	private async Task RecoverAsync(List<DeletedFile> selected, string dir)
	{
		if (_recovering)
		{
			return;
		}
		if (_btnAll != null)
		{
			_btnAll.IsEnabled = false;
		}
		string pathFilter = PathFilter;
		ConcurrentQueue<string> failed = new ConcurrentQueue<string>();
		_recovering = true;
		Ok.IsEnabled = false;
		_cts = new CancellationTokenSource();
		CancellationToken token = _cts.Token;
		_prog.Visibility = Visibility.Visible;
		_prog.IsIndeterminate = false;
		_prog.Value = 0.0;
		bool keepTree = _chkKeepFolders.IsChecked == true;
		int modeIdx = _scanMode;
		char src = ((_scanLetter != '\0') ? _scanLetter : _l);
		if (_btnScan != null)
		{
			_btnScan.IsEnabled = false;
		}
		if (_btnStop != null)
		{
			_btnStop.IsEnabled = true;
		}
		NtfsUndelete.Volume vol = _vol;
		IBlockDevice raw = _rawDev;
		int ok = 0;
		int fail = 0;
		bool stopped = false;
		try
		{
			Directory.CreateDirectory(dir);
			await Task.Run(() =>
			{
				int num = 0;
				foreach (DeletedFile item in selected)
				{
					if (token.IsCancellationRequested)
					{
						stopped = true;
						break;
					}
					string text3 = RecoverOne(item, dir, keepTree, pathFilter, modeIdx, src, vol, raw);
					if (text3 == null)
					{
						ok++;
					}
					else
					{
						fail++;
						failed.Enqueue(item.OrigFolder.TrimEnd('\\') + "\\" + item.Name + "  →  " + text3);
					}
					int n;
					num = (n = num + 1);
					if (n % 10 == 0 || n == selected.Count)
					{
						Dispatcher.BeginInvoke((Action)(() =>
						{
							_prog.Value = (double)n * 100.0 / (double)selected.Count;
							_st.Text = PDialog.L($"Đang khôi phục {n:N0} / {selected.Count:N0} tệp...", $"Recovering {n:N0} / {selected.Count:N0} files...");
						}));
					}
				}
			});
		}
		catch (Exception ex)
		{
			PMsg.Warn(this, PDialog.L("Không khôi phục được: ", "Recovery failed: ") + Diag.UserReason(ex));
			return;
		}
		finally
		{
			_recovering = false;
			Ok.IsEnabled = true;
			if (_btnAll != null)
			{
				_btnAll.IsEnabled = true;
			}
			if (_btnScan != null)
			{
				_btnScan.IsEnabled = true;
			}
			if (_btnStop != null)
			{
				_btnStop.IsEnabled = false;
			}
			_prog.Visibility = Visibility.Collapsed;
		}
		string text = "";
		if (fail > 0)
		{
			List<string> list = failed.Take(10).ToList();
			text = string.Join("\n", list) + ((fail > list.Count) ? PDialog.L($"\n... và {fail - list.Count:N0} tệp khác", $"\n... and {fail - list.Count:N0} more files") : "");
		}
		if (ok == 0)
		{
			PMsg.Warn(this, stopped ? PDialog.L("Đã dừng - chưa khôi phục tệp nào.", "Stopped - no files were recovered.") : (PDialog.L($"Không khôi phục được tệp nào ({fail:N0} tệp lỗi / đã bị ghi đè).", $"No files could be recovered ({fail:N0} failed / overwritten).") + ((text.Length > 0) ? (PDialog.L("\nTệp lỗi:\n", "\nFailed files:\n") + text) : "")));
			return;
		}
		string text2 = PDialog.L($"✅ Đã khôi phục {ok:N0} tệp vào thư mục:\n{dir}", $"✅ Recovered {ok:N0} files to:\n{dir}") + ((fail > 0) ? PDialog.L($"\n({fail:N0} tệp lỗi / đã bị ghi đè không đọc được)", $"\n({fail:N0} files failed / overwritten)") : "") + ((text.Length > 0) ? (PDialog.L("\nTệp lỗi:\n", "\nFailed files:\n") + text) : "") + (stopped ? PDialog.L("\n(Đã dừng giữa chừng)", "\n(Stopped part-way)") : "") + PDialog.L("\n\nBạn có muốn mở thư mục chứa tệp vừa khôi phục ngay không?", "\n\nOpen the folder now?");
		if (!PMsg.Ask(this, text2, Title))
		{
			return;
		}
		try
		{
			ShellLaunch.OpenFolder(dir);
		}
		catch (Exception ex2)
		{
			Diag.Silent("PartitionDialogs.Catch", ex2);
		}
	}

	private static string RecoverOne(DeletedFile f, string dir, bool keepTree, string pathFilter, int modeIdx, char src, NtfsUndelete.Volume vol, IBlockDevice raw)
	{
		try
		{
			string text = dir;
			string text2 = (keepTree ? RecoveryPath.Relative(f, pathFilter) : "");
			if (text2.Length > 0)
			{
				string text3 = string.Join("\\", from seg in text2.Split(new char[2] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries)
					select string.Concat(seg.Split(Path.GetInvalidFileNameChars())) into seg
					where seg.Length > 0 && seg != "." && seg != ".."
					select seg);
				if (text3.Length > 0)
				{
					text = Path.Combine(dir, text3);
					Directory.CreateDirectory(text);
				}
			}
			string text4 = string.Concat(f.Name.Split(Path.GetInvalidFileNameChars()));
			if (string.IsNullOrEmpty(text4))
			{
				text4 = "RecFile_" + f.Record;
			}
			string text5 = Path.Combine(text, text4);
			int num = 1;
			while (File.Exists(text5))
			{
				text5 = Path.Combine(text, Path.GetFileNameWithoutExtension(text4) + " (" + num++ + ")" + Path.GetExtension(text4));
			}
			if (modeIdx == 3 && src != '\0')
			{
				string text6 = src + ":\\" + f.OrigFolder.TrimStart('\\') + ((f.OrigFolder == "\\") ? "" : "\\") + f.Name;
				if (File.Exists(text6))
				{
					File.Copy(text6, text5, overwrite: false);
					return null;
				}
				return PDialog.L("tệp không còn ở chỗ cũ", "file is no longer there");
			}
			if (f.IsRawCarved)
			{
				IBlockDevice blockDevice = ((vol != null) ? vol.Dev : raw);
				if (blockDevice == null)
				{
					return PDialog.L("thiết bị nguồn đã đóng - hãy quét lại", "source device closed - scan again");
				}
				NtfsUndelete.RecoverRaw(blockDevice, f, text5);
				return null;
			}
			if (vol == null)
			{
				return PDialog.L("thiết bị nguồn đã đóng - hãy quét lại", "source device closed - scan again");
			}
			NtfsUndelete.Recover(vol, f, text5);
			return null;
		}
		catch (Exception ex)
		{
			Diag.Silent("PartitionDialogs.Recover", ex);
			return ex.Message;
		}
	}
}
