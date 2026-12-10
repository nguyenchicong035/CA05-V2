using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class LetterDialog : PDialog
{
	private readonly PartInfo _p;

	private readonly ComboBox _c;

	public PartitionOperation Result;

	public LetterDialog(Window owner, PartInfo p, List<char> letters)
		: base(owner, PDialog.L("Đổi ký tự ổ " + p.Title, "Change drive letter " + p.Title), PDialog.L("Thêm vào hàng đợi", "Add to queue"), 420.0)
	{
		_p = p;
		_c = Combo("Ký tự mới", ((IEnumerable<char>)letters).Select((Func<char, object>)((char c) => c + ":")), (letters.Count > 0) ? (letters[0] + ":") : null);
		Text(PDialog.L("Lưu ý: phần mềm / lối tắt đang trỏ tới ký tự cũ sẽ phải chỉnh lại.", "Note: apps / shortcuts pointing to the old letter will need to be updated."), 11.5, bold: false, "TextMutedBrush");
	}

	protected override bool Validate()
	{
		char c = ((_c.SelectedItem as string) ?? "\0")[0];
		if (c == '\0')
		{
			return false;
		}
		Result = new PartitionOperation
		{
			Kind = OpKind.ChangeLetter,
			DiskNumber = _p.DiskNumber,
			PartitionNumber = _p.PartitionNumber,
			OldLetter = _p.Letter,
			NewLetter = c,
			Description = PDialog.L($"Đổi ký tự {((_p.LetterText.Length > 0) ? _p.LetterText : "(không có)")} → {c}:", $"Change letter {((_p.LetterText.Length > 0) ? _p.LetterText : "(none)")} → {c}:")
		};
		return true;
	}
}
