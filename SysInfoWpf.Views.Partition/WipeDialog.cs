using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class WipeDialog : PDialog
{
	private readonly List<RadioButton> _r = new List<RadioButton>();

	public WipeMethod Method;

	public WipeDialog(Window owner, string target, long size)
		: base(owner, "Xóa sạch " + target, "OK")
	{
		SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
		Banner("Dữ liệu trên " + target + " (" + PartFmt.Size(size) + ") sẽ bị ghi đè và KHÔNG khôi phục được bằng bất kỳ phần mềm nào.", Color.FromRgb(254, 226, 226), Color.FromRgb(153, 27, 27));
		Text("Phương pháp xóa:", 12.5, bold: true);
		foreach (WipeMethod value in Enum.GetValues(typeof(WipeMethod)))
		{
			RadioButton radioButton = new RadioButton
			{
				Content = WipeEngine.Name(value),
				Tag = value,
				IsChecked = (value == WipeMethod.Zero),
				Margin = new Thickness(0.0, 3.0, 0.0, 3.0),
				GroupName = "wipe"
			};
			radioButton.SetResourceReference(Control.ForegroundProperty, "TextBrush");
			_r.Add(radioButton);
			Body.Children.Add(radioButton);
		}
		Text(PDialog.L("Lượt càng nhiều càng chậm. Mỗi khối ghi xong được đọc lại kiểm tra.", "More passes are slower. Each written block is read back and verified."), 11.5, bold: false, "TextMutedBrush");
	}

	protected override bool Validate()
	{
		foreach (RadioButton item in _r)
		{
			if (item.IsChecked == true)
			{
				Method = (WipeMethod)item.Tag;
			}
		}
		return true;
	}
}
