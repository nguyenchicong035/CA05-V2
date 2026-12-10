using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class GatesDialog : PDialog
{
	public GatesDialog(Window owner, List<GateResult> gates)
		: base(owner, "Kiểm tra an toàn trước khi chia ổ", "Tiếp tục", 600.0)
	{
		bool flag = gates.Any((GateResult g) => g.Level == GateLevel.Block);
		if (flag)
		{
			Banner("KHÔNG THỂ THỰC HIỆN: có điều kiện chưa an toàn (đánh dấu ⛔). Chưa có gì bị thay đổi.", Color.FromRgb(254, 226, 226), Color.FromRgb(153, 27, 27));
		}
		foreach (GateResult gate in gates)
		{
			string text = ((gate.Level == GateLevel.Block) ? "⛔ " : ((gate.Level == GateLevel.Warn) ? "⚠ " : "✅ "));
			Text(text + gate.Title, 13.0, bold: true, (gate.Level == GateLevel.Block) ? "ErrBrush" : ((gate.Level == GateLevel.Warn) ? "WarnBrush" : "OkBrush"));
			if (gate.Detail.Length > 0)
			{
				Text("    " + gate.Detail, 12.0, bold: false, "TextMutedBrush");
			}
			if (!gate.Action.StartsWith("chkdsk:", StringComparison.Ordinal))
			{
				continue;
			}
			char l = gate.Action[7];
			Button button = new Button
			{
				Content = "Mở kiểm tra lỗi ổ " + l + ": (chkdsk)",
				Padding = new Thickness(10.0, 4.0, 10.0, 4.0),
				HorizontalAlignment = HorizontalAlignment.Left,
				Margin = new Thickness(18.0, 2.0, 0.0, 6.0)
			};
			button.Click += (object s, RoutedEventArgs e) =>
			{
				try
				{
					Process.Start(new ProcessStartInfo("cmd.exe", "/k chkdsk " + l + ": /scan & echo. & echo O dia he thong (C:) can khoi dong lai: chkdsk " + l + ": /f")
					{
						UseShellExecute = true
					});
				}
				catch (Exception ex)
				{
					Diag.Silent("Partition.Chkdsk", ex);
				}
			};
			Body.Children.Add(button);
		}
		if (flag)
		{
			Ok.Visibility = Visibility.Collapsed;
			Cancel.Content = "Đóng";
		}
	}
}
