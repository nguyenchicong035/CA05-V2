using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class CopyDialog : PDialog
{
	private readonly PartInfo _p;

	private readonly ComboBox _dst = new ComboBox
	{
		Margin = new Thickness(0.0, 2.0, 0.0, 8.0)
	};

	private readonly ComboBox _letter;

	private TextBox _size;

	private readonly List<(DiskLayout Disk, PartInfo Gap)> _gaps = new List<(DiskLayout, PartInfo)>();

	public PartitionOperation Result;

	public CopyDialog(Window owner, IEnumerable<DiskLayout> disks, PartInfo source, List<char> letters)
		: base(owner, "Sao chép phân vùng", "OK", 600.0)
	{
		_p = source;
		SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
		Text("Phân vùng nguồn: " + source.Title + " · " + PartFmt.Size(source.Size) + " · " + source.FileSystem, 12.5, bold: true);
		Text("Chọn vùng trống để chứa bản sao (cùng ổ hoặc ổ khác):", 12.5, bold: true);
		long num = Math.Max(1073741824L, PartFmt.AlignUp((long)((double)Math.Max(0L, source.UsedBytes) / 0.9)));
		foreach (DiskLayout disk in disks)
		{
			if (disk.Unsupported.Length > 0)
			{
				continue;
			}
			foreach (PartInfo item in disk.Parts.Where((PartInfo x) => x.Kind == PartKind.Unallocated))
			{
				long num2 = PartFmt.AlignUp(Math.Max(item.Offset, 1048576L));
				if (item.End - num2 >= num)
				{
					_gaps.Add((disk, item));
					_dst.Items.Add("Ổ " + disk.Number + " (" + disk.Model + ") · tại " + num2 / 1048576 + " MB · trống " + PartFmt.Size(item.Size));
				}
			}
		}
		Body.Children.Add(_dst);
		_letter = Combo("Ký tự ổ cho bản sao", ((IEnumerable<char>)letters).Select((Func<char, object>)((char c) => c + ":")).Concat(new object[1] { "(không gán)" }), (letters.Count > 0) ? (letters[0] + ":") : "(không gán)");
		_size = Input("Kích thước bản sao (GB) - lớn hơn: chép khối rồi mở rộng; nhỏ hơn (≥ đã dùng + 10 %): chép cấp tệp", ((double)source.Size / 1073741824.0).ToString("0.00", PDialog.Inv));
		Text(PDialog.L("Ổ nguồn bị khóa trong lúc chép; bản sao được xác minh (SHA-256) trước khi dùng.", "The source drive is locked while copying; the copy is verified (SHA-256) before use."), 11.5, bold: false, "TextMutedBrush");
		if (_gaps.Count > 0)
		{
			_dst.SelectedIndex = 0;
			return;
		}
		Text(PDialog.L("Không có vùng trống nào đủ " + PartFmt.Size(source.Size) + ".", "No free space large enough for " + PartFmt.Size(source.Size) + "."), 12.0, bold: false, "ErrBrush");
		Ok.IsEnabled = false;
	}

	protected override bool Validate()
	{
		if (_dst.SelectedIndex < 0)
		{
			return false;
		}
		(DiskLayout Disk, PartInfo Gap) tuple = _gaps[_dst.SelectedIndex];
		DiskLayout item = tuple.Disk;
		PartInfo item2 = tuple.Gap;
		string text = (_letter.SelectedItem as string) ?? "";
		long num = _p.Size;
		if (double.TryParse((_size.Text ?? "").Replace(',', '.'), NumberStyles.Float, PDialog.Inv, out var result))
		{
			num = PartFmt.AlignDown((long)(result * 1073741824.0));
		}
		long num2 = PartFmt.AlignUp(Math.Max(item2.Offset, 1048576L));
		long num3 = Math.Max(1073741824L, PartFmt.AlignUp((long)((double)Math.Max(0L, _p.UsedBytes) / 0.9)));
		if (num < num3 || num2 + num > item2.End)
		{
			PMsg.Info(this, "Kích thước bản sao phải từ " + PartFmt.Size(num3) + " tới " + PartFmt.Size(item2.End - num2) + ".", Title);
			return false;
		}
		if (num < _p.Size && text.Length != 2)
		{
			PMsg.Info(this, "Chép kèm thu nhỏ cần gán ký tự ổ cho bản sao.", Title);
			return false;
		}
		if (num > _p.Size && _p.FileSystem != "NTFS")
		{
			PMsg.Info(this, "Chỉ mở rộng được bản sao NTFS.", Title);
			return false;
		}
		Result = new PartitionOperation
		{
			Kind = OpKind.CopyPartition,
			DiskNumber = _p.DiskNumber,
			PartitionNumber = _p.PartitionNumber,
			OldSize = _p.Size,
			OldLetter = _p.Letter,
			CreateOffset = PartFmt.AlignUp(Math.Max(item2.Offset, 1048576L)),
			NewLetter = ((text.Length == 2) ? text[0] : '\0'),
			DestDisk = ((item.Number == _p.DiskNumber) ? (-1) : item.Number),
			DestDiskId = (item.UniqueId ?? ""),
			NewSize = ((num == _p.Size) ? 0 : num),
			Label = _p.Label,
			Description = PDialog.L($"Sao chép {_p.Title} → ổ {item.Number} ({PartFmt.Size(_p.Size)})", $"Copy {_p.Title} → disk {item.Number} ({PartFmt.Size(_p.Size)})")
		};
		return true;
	}
}
