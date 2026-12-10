using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class MergeDialog : PDialog
{
	private readonly PartInfo _t;

	private readonly ComboBox _src = new ComboBox
	{
		Margin = new Thickness(0.0, 2.0, 0.0, 8.0)
	};

	private readonly TextBox _folder;

	private readonly List<PartInfo> _cands = new List<PartInfo>();

	public PartitionOperation Result;

	public MergeDialog(Window owner, DiskLayout d, PartInfo target)
		: base(owner, PDialog.L("Gộp phân vùng", "Merge Partition"), PDialog.L("Thêm vào hàng đợi", "Add to queue"), 600.0)
	{
		_t = target;
		SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
		Text(PDialog.L($"Bước 1 - Phân vùng sẽ được mở rộng: {target.Title} ({PartFmt.Size(target.Size)}, {target.FileSystem})", $"Step 1 - Partition to extend: {target.Title} ({PartFmt.Size(target.Size)}, {target.FileSystem})"), 12.5, bold: true);
		int num = d.Parts.FindIndex((PartInfo x) => x.Offset == target.Offset);
		PartInfo partInfo = ((num >= 0 && num + 1 < d.Parts.Count) ? d.Parts[num + 1] : null);
		if (partInfo != null && partInfo.Kind == PartKind.Data && partInfo.FileSystem == "NTFS" && partInfo.Letter != '\0' && partInfo.PartitionNumber > 0)
		{
			_cands.Add(partInfo);
		}
		Text(PDialog.L("Bước 2 - Phân vùng liền kề sẽ được gộp vào (toàn bộ dữ liệu của nó chuyển vào 1 thư mục trên " + target.LetterText + "):", "Step 2 - Adjacent partition to merge in (all its data moves into one folder on " + target.LetterText + "):"), 12.5, bold: true);
		foreach (PartInfo cand in _cands)
		{
			_src.Items.Add(PDialog.L($"{cand.Title} ({PartFmt.Size(cand.Size)}, đã dùng {PartFmt.Size(Math.Max(0L, cand.UsedBytes))})", $"{cand.Title} ({PartFmt.Size(cand.Size)}, {PartFmt.Size(Math.Max(0L, cand.UsedBytes))} used)"));
		}
		Body.Children.Add(_src);
		_folder = Input(PDialog.L("Tên thư mục chứa nội dung phân vùng được gộp", "Folder name for the merged partition's content"), PDialog.L("Noi dung phan vung gop", "Merged partition content"));
		Text(PDialog.L("Giới hạn khi chép tệp: junction bị bỏ qua; liên kết tượng trưng chép dạng liên kết; hard link thành bản riêng; tệp sparse chép đủ dung lượng; ADS không bảo đảm giữ. Quyền (ACL) + chủ sở hữu được chép. Gộp KHÔNG hoàn tác được sau khi Áp dụng.", "File copy limits: junctions are skipped; symbolic links are copied as links; hard links become separate copies; sparse files are copied at full size; ADS are not guaranteed to be kept. Permissions (ACL) + owner are copied. Merge CANNOT be undone after Apply."), 11.5, bold: false, "TextMutedBrush");
		if (_cands.Count > 0)
		{
			_src.SelectedIndex = 0;
			return;
		}
		Text(PDialog.L("Không có phân vùng NTFS có ký tự ổ nằm LIỀN NGAY BÊN PHẢI " + target.Title + " để gộp vào.", "There is no NTFS partition with a drive letter IMMEDIATELY TO THE RIGHT of " + target.Title + " to merge in."), 12.0, bold: false, "ErrBrush");
		Ok.IsEnabled = false;
	}

	protected override bool Validate()
	{
		if (_src.SelectedIndex < 0)
		{
			return false;
		}
		PartInfo partInfo = _cands[_src.SelectedIndex];
		string text = DiskPartitionExecutor.MergeFolderName(_folder.Text);
		if (text.Length == 0)
		{
			PMsg.Info(this, PDialog.L("Tên thư mục không hợp lệ.", "Invalid folder name."), Title);
			return false;
		}
		if (_t.Letter == '\0' || _t.FileSystem != "NTFS")
		{
			PMsg.Info(this, PDialog.L("Phân vùng được mở rộng phải là NTFS và có ký tự ổ.", "The partition to extend must be NTFS and have a drive letter."), Title);
			return false;
		}
		long num = Math.Max(0L, partInfo.UsedBytes);
		if (_t.FreeBytes >= 0 && _t.FreeBytes < num + 67108864 + num / 20)
		{
			PMsg.Info(this, PDialog.L($"{_t.Title} chỉ còn trống {PartFmt.Size(_t.FreeBytes)}, không đủ chứa {PartFmt.Size(num)} dữ liệu của {partInfo.Title}.", $"{_t.Title} has only {PartFmt.Size(_t.FreeBytes)} free, not enough for {PartFmt.Size(num)} of data from {partInfo.Title}."), Title);
			return false;
		}
		(long, long, int) tuple = (0L, 0L, 0);
		Mouse.OverrideCursor = Cursors.Wait;
		UIElement uIElement = Content as UIElement;
		if (uIElement != null)
		{
			uIElement.IsEnabled = false;
		}
		bool closed = false;
		EventHandler value = (object? s, EventArgs e) =>
		{
			closed = true;
		};
		Closed += value;
		try
		{
			string srcRoot = partInfo.Letter + ":\\";
			Task<(long BinFiles, long BinBytes, int Links)> task = Task.Run(() => DiskPartitionManagerService.SkippedByFileCopy(srcRoot));
			DispatcherFrame frame = new DispatcherFrame();
			task.ContinueWith((Task<(long BinFiles, long BinBytes, int Links)> _) => frame.Continue = false, TaskScheduler.Default);
			Dispatcher.PushFrame(frame);
			tuple = task.GetAwaiter().GetResult();
		}
		finally
		{
			Mouse.OverrideCursor = null;
			if (uIElement != null)
			{
				uIElement.IsEnabled = true;
			}
			Closed -= value;
		}
		if (closed)
		{
			return false;
		}
		bool ackLoss = false;
		if (tuple.Item1 > 0 || tuple.Item3 > 0)
		{
			string value2 = tuple.Item1.ToString("N0");
			string value3 = PartFmt.Size(tuple.Item2);
			string text2 = tuple.Item3.ToString("N0");
			string text3 = ((tuple.Item1 > 0) ? PDialog.L($"\n• {value2} tệp trong Thùng rác ({value3})", $"\n• {value2} files in the Recycle Bin ({value3})") : "") + ((tuple.Item3 > 0) ? PDialog.L("\n• " + text2 + " liên kết junction / symlink (chỉ là lối tắt, dữ liệu đích không bị chép)", "\n• " + text2 + " junction / symlink links (shortcuts only, target data is not copied)") : "");
			if (!PMsg.Ask(this, PDialog.L("Những thứ sau trên " + partInfo.Title + " sẽ KHÔNG được chép và MẤT khi gộp (phân vùng nguồn bị xóa):", "The following on " + partInfo.Title + " will NOT be copied and will be LOST when merging (the source partition is deleted):") + text3 + PDialog.L("\n\nNếu cần, hãy khôi phục tệp từ Thùng rác trước. Vẫn gộp?", "\n\nIf needed, restore files from the Recycle Bin first. Merge anyway?"), Title, warning: true))
			{
				return false;
			}
			ackLoss = true;
		}
		Result = new PartitionOperation
		{
			Kind = OpKind.Merge,
			DiskNumber = _t.DiskNumber,
			PartitionNumber = _t.PartitionNumber,
			OldSize = _t.Size,
			OldLetter = _t.Letter,
			NewSize = PartFmt.AlignDown(partInfo.End - _t.Offset),
			AuxPartition = partInfo.PartitionNumber,
			AuxOffset = partInfo.Offset,
			AuxSize = partInfo.Size,
			AuxLetter = partInfo.Letter,
			Value = text,
			AckLoss = ackLoss,
			EstimatedCopyBytes = ((partInfo.UsedBytes >= 0) ? partInfo.UsedBytes : (-1)),
			Description = PDialog.L($"Gộp {partInfo.Title} vào {_t.Title} (thư mục \"{text}\")", $"Merge {partInfo.Title} into {_t.Title} (folder \"{text}\")")
		};
		return true;
	}
}
