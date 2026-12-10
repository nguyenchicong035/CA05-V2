using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class ConfirmApplyDialog : PDialog
{
	private readonly CheckBox _chk = new CheckBox
	{
		Content = new TextBlock
		{
			Text = "Tôi xác nhận đã sao lưu toàn bộ dữ liệu quan trọng và hoàn toàn chịu trách nhiệm về dữ liệu của mình.",
			TextWrapping = TextWrapping.Wrap
		},
		Margin = new Thickness(0.0, 10.0, 0.0, 6.0)
	};

	private readonly TextBox _type = new TextBox
	{
		Padding = new Thickness(6.0, 4.0, 6.0, 4.0)
	};

	public ConfirmApplyDialog(Window owner, IList<PartitionOperation> ops, string backupInfo)
		: base(owner, "Xác nhận áp dụng thay đổi", "Bắt đầu thực thi", 640.0)
	{
		Banner("CẢNH BÁO RỦI RO: thao tác ghi trực tiếp lên ổ đĩa. Không tắt máy, không rút sạc cho tới khi xong.", Color.FromRgb(254, 226, 226), Color.FromRgb(153, 27, 27));
		Text("Các thao tác sẽ thực hiện:", 12.5, bold: true);
		int num = 1;
		foreach (PartitionOperation op in ops)
		{
			Text("  " + num++ + ". " + op.Description, 12.5, bold: false, op.Irreversible ? "ErrBrush" : "TextBrush");
		}
		Text(backupInfo, 11.5, bold: false, "TextMutedBrush");
		Text(PDialog.L("Nếu một bước lỗi, phần mềm tự hoàn tác các bước đã làm (trừ Xóa / Định dạng) để đưa ổ về như ban đầu.", "If a step fails, the app automatically undoes the completed steps (except Delete / Format) to restore the drive to its original state."), 11.5, bold: false, "TextMutedBrush");
		Text("ĐIỀU KHOẢN MIỄN TRỪ TRÁCH NHIỆM: Phân hệ chia ổ được cung cấp MIỄN PHÍ, theo nguyên trạng (As-Is). Người dùng BẮT BUỘC tự sao lưu dữ liệu quan trọng ra thiết bị lưu trữ ngoài trước khi thực hiện. Trong phạm vi tối đa pháp luật cho phép, tác giả và phần mềm KHÔNG chịu trách nhiệm cho MỌI mất mát/hư hỏng dữ liệu, gián đoạn hay hỏng hóc — dù do lỗi phần mềm, mất điện/sập nguồn/tuột sạc, lỗi phần cứng tiềm ẩn, hay thao tác của người dùng. Nếu không đồng ý, vui lòng không sử dụng chức năng này.", 11.5, bold: false, "TextMutedBrush");
		_chk.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		Body.Children.Add(_chk);
		Text("Gõ chính xác DONG Y để mở khóa nút thực thi:", 12.5, bold: true);
		Body.Children.Add(_type);
		Ok.IsEnabled = false;
		_chk.Click += (object s, RoutedEventArgs e) =>
		{
			U();
		};
		_type.TextChanged += (object s, TextChangedEventArgs e) =>
		{
			U();
		};
		void U()
		{
			Ok.IsEnabled = _chk.IsChecked == true && _type.Text.Trim() == "DONG Y";
		}
	}
}
