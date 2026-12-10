using System;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class SerialDialog : PDialog
{
	private readonly PartInfo _p;

	private readonly TextBox _t;

	public PartitionOperation Result;

	public SerialDialog(Window owner, PartInfo p)
		: base(owner, "Đổi số serial ổ " + p.Title, "Thêm vào hàng đợi", 480.0)
	{
		_p = p;
		Text(PDialog.L("Số serial là mã nhận dạng ổ (lệnh \"vol " + p.LetterText + "\" hiển thị). Một số phần mềm bản quyền gắn với số này. Dữ liệu không bị ảnh hưởng.", "The serial number identifies the drive (shown by the \"vol " + p.LetterText + "\" command). Some licensed software is tied to this number. Data is not affected."), 12.5, bold: false, "TextMutedBrush");
		Random random = new Random();
		_t = Input("Số serial mới (8 chữ số hex, VD 1A2B-3C4D)", random.Next(0, 65535).ToString("X4") + "-" + random.Next(0, 65535).ToString("X4"));
	}

	protected override bool Validate()
	{
		try
		{
			VolumeSerial.Parse(_t.Text);
		}
		catch (FormatException ex)
		{
			PMsg.Info(this, ex.Message, Title);
			return false;
		}
		Result = new PartitionOperation
		{
			Kind = OpKind.ChangeSerial,
			DiskNumber = _p.DiskNumber,
			PartitionNumber = _p.PartitionNumber,
			OldLetter = _p.Letter,
			FileSystem = _p.FileSystem,
			Value = _t.Text.Trim().ToUpperInvariant(),
			Description = PDialog.L("Đổi serial " + _p.Title + " → " + _t.Text.Trim().ToUpperInvariant(), "Change serial " + _p.Title + " → " + _t.Text.Trim().ToUpperInvariant())
		};
		return true;
	}
}
