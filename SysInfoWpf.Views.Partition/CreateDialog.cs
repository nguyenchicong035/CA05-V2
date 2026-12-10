using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class CreateDialog : PDialog
{
	private readonly PartInfo _gap;

	private readonly DiskLayout _disk;

	private readonly long _start;

	private readonly long _range;

	private readonly ResizeBar _bar = new ResizeBar
	{
		Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
		HorizontalAlignment = HorizontalAlignment.Stretch,
		NewMode = true
	};

	private readonly ComboBox _unit = PDialog.UnitPicker();

	private readonly TextBox _bBefore;

	private readonly TextBox _bSize;

	private readonly TextBox _bAfter;

	private readonly ComboBox _letter;

	private readonly ComboBox _fs;

	private readonly ComboBox _cluster;

	private readonly ComboBox _kind;

	private readonly TextBox _label;

	private readonly TextBlock _preview = new TextBlock
	{
		FontSize = 12.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
	};

	private bool _sync;

	public PartitionOperation Result;

	private double Unit
	{
		get
		{
			if (_unit.SelectedIndex != 1)
			{
				if (_unit.SelectedIndex != 2)
				{
					return 1073741824.0;
				}
				return 1099511627776.0;
			}
			return 1048576.0;
		}
	}

	private long Off => PartFmt.AlignUp(_start + _bar.Before);

	private long Len => PartFmt.AlignDown(Math.Min(_bar.Size, _start + _range - Off));

	private int Kind
	{
		get
		{
			if (!(_disk?.Style == "MBR"))
			{
				return 0;
			}
			return Math.Max(0, _kind.SelectedIndex);
		}
	}

	public CreateDialog(Window owner, PartInfo gap, List<char> letters, DiskLayout disk = null)
		: base(owner, "Tạo phân vùng mới", "Thêm vào hàng đợi", 640.0)
	{
		_gap = gap;
		_disk = disk;
		_start = PartFmt.AlignUp(gap.Offset);
		_range = Math.Max(0L, PartFmt.AlignDown(gap.Offset + gap.Size - _start));
		Subtitle.Text = PDialog.L("Trống " + PartFmt.Size(_range) + " · kéo mép để chọn cỡ, kéo thân để chọn vị trí, hoặc nhập số.", PartFmt.Size(_range) + " free · drag the edges to size, drag the body to place, or type numbers.");
		SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
		StackPanel stackPanel = Card("KÍCH THƯỚC VÀ VỊ TRÍ", _unit);
		_bar.Range = Math.Max(1L, _range);
		_bar.Before = 0L;
		_bar.Size = _range;
		_bar.Min = Math.Min(_range, 67108864L);
		_bar.Max = _range;
		_bar.Used = 0L;
		stackPanel.Children.Add(_bar);
		TextBox[] array = PDialog.SizeRow(stackPanel, new string[3] { "Trống phía trước", "Kích thước", "Trống phía sau" }, Nudge, FromBox);
		_bBefore = array[0];
		_bSize = array[1];
		_bAfter = array[2];
		StackPanel stackPanel2 = Card("THÔNG TIN PHÂN VÙNG");
		Grid grid = PDialog.Form(stackPanel2);
		bool flag = disk?.Style == "MBR";
		_label = PDialog.FieldText(grid, 0, 0, PDialog.L("Tên phân vùng", "Partition label"), "Data");
		List<object> list = new List<object> { "Không" };
		list.AddRange(((IEnumerable<char>)letters).Select((Func<char, object>)((char c) => c + ":")));
		_letter = PDialog.Field(grid, 0, 2, "Ký tự ổ", list);
		_letter.SelectedIndex = ((letters.Count > 0) ? 1 : 0);
		_fs = PDialog.Field(grid, 1, 0, "Hệ thống tệp", new object[3] { "NTFS", "exFAT", "FAT32" });
		_cluster = PDialog.Field(grid, 1, 2, "Cỡ cluster", new object[11]
		{
			"Mặc định", "4 KB", "8 KB", "16 KB", "32 KB", "64 KB", "128 KB", "256 KB", "512 KB", "1024 KB",
			"2048 KB"
		});
		_kind = PDialog.Field(grid, 2, 0, "Tạo dạng", (!flag) ? new object[1] { "GPT (Phân vùng dữ liệu)" } : new object[3] { "Tự động", "Chính", "Logic" });
		_kind.ToolTip = (flag ? "Tự động: CA05 tự chọn (còn khe chính thì tạo Chính; khe cuối / trong vùng mở rộng → Logic để không bao giờ hết khe)." : "Ổ GPT: mọi phân vùng đều là phân vùng chính (tối đa 128).");
		if (!flag)
		{
			((FrameworkElement)_kind.Parent).Visibility = Visibility.Collapsed;
		}
		_preview.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		if (flag)
		{
			_preview.VerticalAlignment = VerticalAlignment.Center;
			_preview.Margin = new Thickness(0.0, 20.0, 0.0, 6.0);
			Grid.SetRow(_preview, 2);
			Grid.SetColumn(_preview, 2);
			grid.Children.Add(_preview);
		}
		else
		{
			stackPanel2.Children.Add(_preview);
		}
		FooterHint.Text = "ⓘ  Tự căn chỉnh 1 MB (chuẩn 4K) - giữ tốc độ và tuổi thọ SSD.";
		_bar.ValueChanged += (long v) =>
		{
			Sync();
		};
		_unit.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Sync();
		};
		_kind.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Preview();
		};
		_fs.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
		{
			Preview();
		};
		Loaded += (object s, RoutedEventArgs e) =>
		{
			Sync();
			_bar.Focus();
		};
		if (_range < 67108864)
		{
			Ok.IsEnabled = false;
			_preview.Text = "Vùng trống quá nhỏ (dưới 64 MB).";
		}
	}

	private string Fmt(long b)
	{
		double reference = (double)b / Unit;
		string text;
		if (_unit.SelectedIndex == 1)
		{
			text = "0";
		}
		else
		{
			text = ((_unit.SelectedIndex == 2) ? "0.000" : "0.00");
		}
		return reference.ToString(text, PDialog.Inv);
	}

	private void Nudge(TextBox t, int dir)
	{
		long num = ((_unit.SelectedIndex == 1) ? 268435456 : 1073741824);
		if (t == _bSize)
		{
			_bar.Set(_bar.Before, _bar.Size + dir * num, raise: true);
			return;
		}
		if (t == _bAfter)
		{
			_bar.Set(_bar.Before, _bar.Size - dir * num, raise: true);
			return;
		}
		long num2 = Math.Max(0L, _bar.Before + dir * num);
		_bar.Set(num2, Math.Min(_bar.Size, _range - num2), raise: true);
	}

	private void FromBox(TextBox t)
	{
		if (_sync || (t.Tag is string text && text == (t.Text ?? "").Trim()))
		{
			return;
		}
		if (!double.TryParse((t.Text ?? "").Replace(',', '.'), NumberStyles.Float, PDialog.Inv, out var result) || result < 0.0)
		{
			Sync();
			return;
		}
		long num = PartFmt.AlignDown((long)(result * Unit));
		if (t == _bSize)
		{
			_bar.Set(_bar.Before, num, raise: true);
		}
		else if (t == _bAfter)
		{
			_bar.Set(_bar.Before, _range - _bar.Before - num, raise: true);
		}
		else
		{
			_bar.Set(num, Math.Min(_bar.Size, _range - num), raise: true);
		}
		Sync();
	}

	private void Sync()
	{
		if (!_sync)
		{
			_sync = true;
			try
			{
				TextBox bBefore = _bBefore;
				object obj = (_bBefore.Tag = Fmt(_bar.Before));
				bBefore.Text = (string)obj;
				TextBox bSize = _bSize;
				obj = (_bSize.Tag = Fmt(_bar.Size));
				bSize.Text = (string)obj;
				TextBox bAfter = _bAfter;
				obj = (_bAfter.Tag = Fmt(_bar.After));
				bAfter.Text = (string)obj;
			}
			finally
			{
				_sync = false;
			}
			Preview();
		}
	}

	private string Preview()
	{
		string text = "";
		if (_disk != null && _disk.Style == "MBR")
		{
			text = OperationPlanner.MbrPlace(_disk, Off, Len, null, out var logical, out var _, out var _, out var shift, Kind);
			string text2 = (_disk.HasExtended ? "" : PDialog.L(" (CA05 tự tạo vùng mở rộng)", " (CA05 creates the extended partition)"));
			string text3 = ((shift > 0) ? PDialog.L(" · tự lùi 1 MB chừa chỗ EBR", " · shifted 1 MB to leave room for the EBR") : "");
			_preview.Text = ((text.Length > 0) ? ("⛔ " + text) : ((logical ? (PDialog.L("Sẽ tạo phân vùng LOGIC trong vùng mở rộng", "Will create a LOGICAL partition in the extended partition") + text2) : PDialog.L("Sẽ tạo phân vùng CHÍNH", "Will create a PRIMARY partition")) + text3 + "."));
			_preview.SetResourceReference(TextBlock.ForegroundProperty, (text.Length > 0) ? "ErrBrush" : "TextMutedBrush");
		}
		else
		{
			_preview.Text = ((_bar.Before > 0) ? PDialog.L($"Sẽ tạo phân vùng {PartFmt.Size(Len)}, cách đầu vùng trống {PartFmt.Size(_bar.Before)}.", $"Will create a {PartFmt.Size(Len)} partition, {PartFmt.Size(_bar.Before)} from the start of the free space.") : PDialog.L("Sẽ tạo phân vùng " + PartFmt.Size(Len) + ".", "Will create a " + PartFmt.Size(Len) + " partition."));
		}
		if (_fs.SelectedItem as string == "FAT32" && Len > 2199023255552L)
		{
			text = "FAT32 tối đa 2 TB - chọn NTFS / exFAT hoặc giảm dung lượng.";
		}
		Ok.IsEnabled = text.Length == 0 && _range >= 67108864;
		return text;
	}

	private static int ClusterBytes(string s)
	{
		if (s == null || !s.EndsWith(" KB", StringComparison.Ordinal) || !int.TryParse(s.Substring(0, s.Length - 3), out var result))
		{
			return 0;
		}
		return result * 1024;
	}

	protected override bool Validate()
	{
		string text = Preview();
		if (text.Length > 0)
		{
			PMsg.Info(this, text, Title);
			return false;
		}
		string text2 = (_fs.SelectedItem as string) ?? "NTFS";
		int num = ClusterBytes(_cluster.SelectedItem as string);
		if (text2 == "FAT32" && num > 65536)
		{
			PMsg.Info(this, "FAT32 chỉ hỗ trợ cỡ cluster tới 64 KB.", Title);
			return false;
		}
		Result = new PartitionOperation
		{
			Kind = OpKind.Create,
			DiskNumber = _gap.DiskNumber,
			CreateOffset = Off,
			CreateSize = Len,
			NewLetter = ((_letter.SelectedIndex > 0) ? ((_letter.SelectedItem as string) ?? "\0")[0] : '\0'),
			Label = DiskPartitionManagerService.CleanLabel(_label.Text),
			FileSystem = text2,
			ClusterSize = num,
			MbrKind = Kind
		};
		string value = ((Result.NewLetter != '\0') ? (Result.NewLetter + ": ") : "");
		string value2 = PartFmt.Size(Result.CreateSize);
		Result.Description = PDialog.L($"Tạo ổ {value}{value2} ({Result.FileSystem})", $"Create drive {value}{value2} ({Result.FileSystem})");
		if (Kind == 1)
		{
			Result.Description += PDialog.L(" - chính", " - primary");
		}
		else if (Kind == 2)
		{
			Result.Description += PDialog.L(" - logic", " - logical");
		}
		return true;
	}
}
