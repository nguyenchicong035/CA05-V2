using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class KeepDataFormatDialog : PDialog
{
	private readonly PartInfo _p;

	private readonly bool _toFat;

	private readonly ComboBox _cluster;

	private readonly ComboBox _tmp;

	public PartitionOperation Result;

	public KeepDataFormatDialog(Window owner, PartInfo p, bool toFat32, IEnumerable<(char Letter, long Free)> temps)
		: base(owner, toFat32 ? "Chuyển NTFS sang FAT32 (giữ dữ liệu)" : "Đổi cỡ cluster (giữ dữ liệu)", "OK", 560.0)
	{
		_p = p;
		_toFat = toFat32;
		SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
		long need = Math.Max(0L, p.UsedBytes) + 1073741824;
		Text(p.Title + " · đã dùng " + PartFmt.Size(Math.Max(0L, p.UsedBytes)) + ". Cách làm: chép toàn bộ ra ổ tạm → xác minh SHA-256 → định dạng nhanh " + (toFat32 ? "FAT32" : "với cỡ cluster mới") + " → chép trả → xác minh → xóa bản tạm.", 12.5);
		_cluster = Combo("Cỡ cluster mới", (!toFat32) ? new object[10] { "4 KB", "8 KB", "16 KB", "32 KB", "64 KB", "128 KB", "256 KB", "512 KB", "1024 KB", "2048 KB" } : new object[1] { "Mặc định" }, toFat32 ? "Mặc định" : "4 KB");
		List<(char, long)> list = temps.Where(((char Letter, long Free) t) => t.Letter != p.Letter && t.Free >= need).ToList();
		_tmp = Combo("Ổ chứa tạm (cần trống ≥ " + PartFmt.Size(need) + ")", ((IEnumerable<(char, long)>)list).Select((Func<(char, long), object>)(((char Letter, long Free) t) => t.Letter + ":  (trống " + PartFmt.Size(t.Free) + ")")), (list.Count > 0) ? (list[0].Item1 + ":  (trống " + PartFmt.Size(list[0].Item2) + ")") : null);
		if (toFat32)
		{
			Text(PDialog.L("FAT32: tệp > 4 GB không chứa được (sẽ kiểm tra trước); quyền NTFS (ACL), nén, mã hóa EFS, liên kết KHÔNG giữ được.", "FAT32: files > 4 GB cannot be stored (checked beforehand); NTFS permissions (ACL), compression, EFS encryption and links are NOT kept."), 11.5, bold: false, "WarnBrush");
		}
		if (list.Count == 0)
		{
			Text(PDialog.L("Không có ổ nào khác đủ chỗ chứa tạm.", "No other drive has enough space for temporary storage."), 12.0, bold: false, "ErrBrush");
			Ok.IsEnabled = false;
		}
	}

	protected override bool Validate()
	{
		string text = (_tmp.SelectedItem as string) ?? "";
		if (text.Length == 0)
		{
			return false;
		}
		string text2 = (_cluster.SelectedItem as string) ?? "";
		Result = new PartitionOperation
		{
			Kind = (_toFat ? OpKind.NtfsToFat32 : OpKind.ChangeClusterKeep),
			DiskNumber = _p.DiskNumber,
			PartitionNumber = _p.PartitionNumber,
			OldLetter = _p.Letter,
			AuxLetter = text[0],
			Label = _p.Label,
			ClusterSize = (text2.EndsWith(" KB") ? (int.Parse(text2.Split(' ')[0]) * 1024) : 0),
			Description = (_toFat ? PDialog.L($"Chuyển {_p.Title} NTFS → FAT32 (giữ dữ liệu, tạm trên {text[0]}:)", $"Convert {_p.Title} NTFS → FAT32 (keep data, temp on {text[0]}:)") : PDialog.L($"Đổi cluster {_p.Title} → {text2} (giữ dữ liệu, tạm trên {text[0]}:)", $"Change cluster {_p.Title} → {text2} (keep data, temp on {text[0]}:)"))
		};
		return true;
	}
}
