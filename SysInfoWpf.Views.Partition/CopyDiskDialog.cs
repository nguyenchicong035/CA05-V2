using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class CopyDiskDialog : PDialog
{
	private readonly DiskLayout _src;

	private readonly bool _os;

	private readonly ComboBox _dst = new ComboBox
	{
		Margin = new Thickness(0.0, 2.0, 0.0, 8.0)
	};

	private readonly List<DiskLayout> _cands = new List<DiskLayout>();

	public PartitionOperation Result;

	private readonly List<char> _bl;

	private readonly CheckBox _plainOk = new CheckBox
	{
		Content = new TextBlock
		{
			Text = "Tôi hiểu: bản sao trên ổ đích KHÔNG được mã hóa BitLocker",
			TextWrapping = TextWrapping.Wrap
		},
		Margin = new Thickness(0.0, 4.0, 0.0, 6.0)
	};

	public CopyDiskDialog(Window owner, DiskLayout source, IEnumerable<DiskLayout> disks, bool migrateOs)
		: base(owner, migrateOs ? "Chuyển Windows sang ổ khác" : "Sao chép ổ", "OK", 620.0)
	{
		_src = source;
		_os = migrateOs;
		SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
		List<PartInfo> list = source.Parts.Where((PartInfo p) => p.Kind != PartKind.Unallocated && (!migrateOs || p.Kind != PartKind.Data)).ToList();
		long need = ((list.Count > 0) ? (list.Max((PartInfo p) => p.End) + 1048576) : 0);
		Text("Ổ nguồn: Ổ " + source.Number + " (" + source.Model + ", " + source.Style + ") · " + (migrateOs ? "chỉ chép EFI / MSR / Windows / Recovery" : ("chép toàn bộ " + list.Count + " phân vùng")) + " · cần ổ đích ≥ " + PartFmt.Size(need), 12.5, bold: true);
		foreach (DiskLayout item in disks.Where((DiskLayout x) => x.Number != source.Number && !x.IsBoot && !x.IsSystem && x.Unsupported.Length == 0 && x.Size >= need && x.SectorSize == source.SectorSize))
		{
			_cands.Add(item);
			_dst.Items.Add("Ổ " + item.Number + " · " + item.Model + " · " + PartFmt.Size(item.Size));
		}
		Text("Ổ đích (TOÀN BỘ dữ liệu trên ổ đích sẽ bị XÓA):", 12.5, bold: true);
		Body.Children.Add(_dst);
		Text(source.Parts.Any((PartInfo p) => p.Kind == PartKind.Os) ? PDialog.L("Phân vùng có ký tự được đọc từ bản chụp VSS (Windows vẫn chạy bình thường); mỗi khối ghi được đọc lại kiểm tra. Ổ đích nhận bảng phân vùng giống nguồn với GUID mới và được cấu hình khởi động riêng (bcdboot).", "Partitions with a letter are read from a VSS snapshot (Windows keeps running normally); each written block is read back and verified. The target drive gets the same partition table as the source with new GUIDs and its own boot configuration (bcdboot).") : PDialog.L("Phân vùng có ký tự được đọc từ bản chụp VSS (Windows vẫn chạy bình thường); mỗi khối ghi được đọc lại kiểm tra. Ổ đích nhận bảng phân vùng giống nguồn với GUID mới.", "Partitions with a letter are read from a VSS snapshot (Windows keeps running normally); each written block is read back and verified. The target drive gets the same partition table as the source with new GUIDs."), 11.5, bold: false, "TextMutedBrush");
		Text(PDialog.L("Bản sao giữ nguyên vị trí / kích thước phân vùng (phần dư của ổ đích để trống - dùng Mở rộng sau).", "The copy keeps partition positions / sizes (the rest of the target drive is left free - use Extend later)."), 11.5, bold: false, "TextMutedBrush");
		_bl = (from p in list
			where p.Letter != '\0'
			select p.Letter).Where(DiskPartitionExecutor.MaybeEncrypted).ToList();
		if (_bl.Count > 0)
		{
			string text = string.Join(", ", _bl.Select((char c) => c + ":"));
			Text(PDialog.L("⚠ " + text + " đang bật BitLocker. Bản sao được đọc qua bản chụp VSS nên sẽ KHÔNG ĐƯỢC MÃ HÓA - ai cầm ổ đích đều đọc được dữ liệu. Sau khi chép, hãy bật lại BitLocker trên ổ đích nếu cần bảo mật.", "⚠ " + text + " has BitLocker on. The copy is read via a VSS snapshot so it will NOT BE ENCRYPTED - anyone holding the target drive can read the data. After copying, turn BitLocker back on for the target drive if you need security."), 12.0, bold: true, "ErrBrush");
			_plainOk.SetResourceReference(Control.ForegroundProperty, "TextBrush");
			Body.Children.Add(_plainOk);
		}
		if (_cands.Count > 0)
		{
			_dst.SelectedIndex = 0;
			return;
		}
		Text(PDialog.L("Không có ổ đích phù hợp (khác ổ nguồn, không phải ổ Windows, đủ dung lượng, cùng cỡ sector).", "No suitable target drive (different from the source, not the Windows drive, large enough, same sector size)."), 12.0, bold: false, "ErrBrush");
		Ok.IsEnabled = false;
	}

	protected override bool Validate()
	{
		if (_dst.SelectedIndex < 0)
		{
			return false;
		}
		if (_bl.Count > 0 && _plainOk.IsChecked != true)
		{
			PMsg.Info(this, "Hãy đánh dấu ô xác nhận: bản sao của ổ BitLocker sẽ KHÔNG được mã hóa.", Title);
			return false;
		}
		DiskLayout diskLayout = _cands[_dst.SelectedIndex];
		if (!PMsg.Ask(this, "XÓA TOÀN BỘ dữ liệu trên Ổ " + diskLayout.Number + " (" + diskLayout.Model + ") để chứa bản sao?", Title, warning: true))
		{
			return false;
		}
		Result = new PartitionOperation
		{
			Kind = OpKind.CopyDisk,
			DiskNumber = _src.Number,
			DestDisk = diskLayout.Number,
			DestDiskId = (diskLayout.UniqueId ?? ""),
			Value = (_os ? "os" : "all") + ((_bl.Count > 0) ? "|plain" : ""),
			Description = (_os ? PDialog.L($"Chuyển Windows: ổ {_src.Number} → ổ {diskLayout.Number} (ổ đích bị xóa)", $"Migrate Windows: disk {_src.Number} → disk {diskLayout.Number} (target disk is erased)") : PDialog.L($"Sao chép ổ {_src.Number} → ổ {diskLayout.Number} (ổ đích bị xóa)", $"Copy disk {_src.Number} → disk {diskLayout.Number} (target disk is erased)"))
		};
		return true;
	}
}
