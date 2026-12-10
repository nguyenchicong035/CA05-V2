using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class DestroyDialog : PDialog
{
	private readonly PartInfo _p;

	private readonly bool _format;

	private readonly TextBox _confirm;

	private readonly TextBox _label;

	private readonly ComboBox _fs;

	private CheckBox _full;

	private ComboBox _cluster;

	private readonly bool _hasData;

	public PartitionOperation Result;

	public DestroyDialog(Window owner, PartInfo p, bool format)
		: base(owner, (format ? "Định dạng " : "Xóa ") + p.Title, format ? "Thêm vào hàng đợi" : "Thêm vào hàng đợi")
	{
		_p = p;
		_format = format;
		_hasData = false;
		Banner((format ? "ĐỊNH DẠNG" : "XÓA") + " sẽ làm MẤT VĨNH VIỄN toàn bộ dữ liệu trên " + p.Title + " (" + PartFmt.Size(p.Size) + ", đang dùng " + PartFmt.Size(p.UsedBytes) + "). Thao tác này KHÔNG THỂ hoàn tác.", Color.FromRgb(254, 226, 226), Color.FromRgb(153, 27, 27));
		if (format)
		{
			_label = Input(PDialog.L("Tên ổ sau khi định dạng", "Drive label after formatting"), (p.Label.Length > 0) ? p.Label : "Data");
			List<object> list = new List<object> { "NTFS", "exFAT" };
			if (p.Size <= 2199023255552L)
			{
				list.Add("FAT32");
			}
			_fs = Combo("Định dạng", list, "NTFS");
			_cluster = Combo("Cỡ cluster (đổi cỡ cluster = định dạng lại, MẤT dữ liệu)", new object[11]
			{
				"Mặc định", "4 KB", "8 KB", "16 KB", "32 KB", "64 KB", "128 KB", "256 KB", "512 KB", "1024 KB",
				"2048 KB"
			}, "Mặc định");
			_full = new CheckBox
			{
				Content = new TextBlock
				{
					Text = "Định dạng đầy đủ (quét cả bề mặt ổ - chậm hơn nhiều)",
					TextWrapping = TextWrapping.Wrap
				},
				Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
			};
			_full.SetResourceReference(Control.ForegroundProperty, "TextBrush");
			Body.Children.Add(_full);
		}
		if (_hasData)
		{
			string text = ((p.Letter != '\0') ? p.Letter.ToString() : "XOA");
			_confirm = Input(PDialog.L("Ổ đang có dữ liệu. Gõ đúng \"" + text + "\" để xác nhận:", "The drive has data. Type \"" + text + "\" exactly to confirm:"), "");
		}
	}

	protected override bool Validate()
	{
		if (_hasData)
		{
			string text = ((_p.Letter != '\0') ? _p.Letter.ToString() : "XOA");
			if (!string.Equals((_confirm.Text ?? "").Trim().TrimEnd(':'), text, StringComparison.OrdinalIgnoreCase))
			{
				PMsg.Info(this, "Chưa gõ đúng \"" + text + "\".", Title);
				return false;
			}
		}
		Result = new PartitionOperation
		{
			Kind = (_format ? OpKind.Format : OpKind.Delete),
			DiskNumber = _p.DiskNumber,
			PartitionNumber = _p.PartitionNumber,
			OldLetter = _p.Letter
		};
		if (_format)
		{
			Result.Label = DiskPartitionManagerService.CleanLabel(_label.Text);
			Result.FileSystem = (_fs.SelectedItem as string) ?? "NTFS";
			Result.FullFormat = _full?.IsChecked.GetValueOrDefault() ?? false;
			string text2 = (_cluster?.SelectedItem as string) ?? "";
			Result.ClusterSize = (text2.EndsWith(" KB") ? (int.Parse(text2.Split(' ')[0]) * 1024) : 0);
		}
		Result.Description = (_format ? PDialog.L($"Định dạng {_p.Title} ({PartFmt.Size(_p.Size)}) - KHÔNG hoàn tác được", $"Format {_p.Title} ({PartFmt.Size(_p.Size)}) - CANNOT be undone") : PDialog.L($"XÓA {_p.Title} ({PartFmt.Size(_p.Size)}) - KHÔNG hoàn tác được", $"DELETE {_p.Title} ({PartFmt.Size(_p.Size)}) - CANNOT be undone"));
		return true;
	}
}
