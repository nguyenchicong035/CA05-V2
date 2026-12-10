using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class LabelDialog : PDialog
{
	private readonly PartInfo _p;

	private readonly TextBox _t;

	public PartitionOperation Result;

	public LabelDialog(Window owner, PartInfo p)
		: base(owner, PDialog.L("Đặt tên cho ổ " + p.Title, "Label drive " + p.Title), PDialog.L("Thêm vào hàng đợi", "Add to queue"), 420.0)
	{
		_p = p;
		_t = Input("Tên mới (tối đa 32 ký tự)", p.Label);
	}

	protected override bool Validate()
	{
		Result = new PartitionOperation
		{
			Kind = OpKind.Label,
			DiskNumber = _p.DiskNumber,
			PartitionNumber = _p.PartitionNumber,
			OldLetter = _p.Letter,
			Label = DiskPartitionManagerService.CleanLabel(_t.Text),
			Description = PDialog.L($"Đặt tên {_p.LetterText} → \"{DiskPartitionManagerService.CleanLabel(_t.Text)}\"", $"Label {_p.LetterText} → \"{DiskPartitionManagerService.CleanLabel(_t.Text)}\"")
		};
		return true;
	}
}
