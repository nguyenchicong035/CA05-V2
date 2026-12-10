using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class PreOsDialog : PDialog
{
	public string Choice = "";

	public PreOsDialog(Window owner, OperationPlanner.BootPlan plan)
		: base(owner, "Cần khởi động lại để thực hiện", "Khởi động lại ngay", 600.0)
	{
		SetIcon("\ue713", Color.FromRgb(245, 158, 11));
		Cancel.Content = "Hủy";
		Text("Thao tác có tác động đến phân vùng hệ thống Windows. Để bảo vệ an toàn dữ liệu và tránh file bị khóa, máy tính cần khởi động lại để xử lý ở chế độ an toàn (Pre-OS Mode) giống MiniTool. Bạn có muốn khởi động lại ngay không?", 13.0, bold: true);
		if (plan.Pre.Count > 0)
		{
			Text(PDialog.L("Chạy ngay bây giờ (trong Windows):", "Runs now (in Windows):"), 12.5, bold: true, "TextMutedBrush");
			foreach (PartitionOperation item in plan.Pre)
			{
				Text("  • " + item.Description, 12.5);
			}
		}
		Text(PDialog.L("Chạy ở màn hình đen trước khi Windows khởi động:", "Runs on the black screen before Windows starts:"), 12.5, bold: true, "WarnBrush");
		foreach (PartitionOperation item2 in plan.Boot)
		{
			Text("  ↻ " + item2.Description + (plan.Why.TryGetValue(item2.Id, out var value) ? ("  (" + value + ")") : ""), 12.5);
		}
		if (plan.Post.Count > 0)
		{
			Text(PDialog.L("CA05 tự mở và chạy tiếp khi Windows vào lại:", "CA05 reopens and continues when Windows starts again:"), 12.5, bold: true, "TextMutedBrush");
			foreach (PartitionOperation item3 in plan.Post)
			{
				Text("  • " + item3.Description, 12.5);
			}
		}
		Text("Máy sẽ khởi động lại ĐẦY ĐỦ (Restart). Đừng tắt máy khi đang ở màn hình đen \"CA05\" - Windows tự vào tiếp khi xong. Nếu mất điện giữa chừng: lần bật sau Windows vẫn khởi động bình thường (CA05 tự gỡ khỏi danh sách chạy lúc khởi động ngay khi bắt đầu); mở CA05 để Chạy tiếp / Hoàn tác.", 12.0, bold: false, "TextMutedBrush");
		if (!plan.Hard)
		{
			Button button = new Button
			{
				Content = "Chạy trong Windows",
				MinWidth = 96.0,
				MinHeight = 32.0,
				Padding = new Thickness(18.0, 4.0, 18.0, 4.0),
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
			};
			button.ToolTip = "Không khởi động lại: Windows tự thu nhỏ trong lúc chạy - nhanh hơn nhưng có thể không thu nhỏ được tới mức đã chọn nếu pagefile / tệp hệ thống nằm ở phần bị cắt.";
			button.Click += (object s, RoutedEventArgs e) =>
			{
				Choice = "online";
				DialogResult = true;
			};
			((StackPanel)Ok.Parent).Children.Insert(1, button);
		}
	}

	protected override bool Validate()
	{
		Choice = "reboot";
		return true;
	}
}
