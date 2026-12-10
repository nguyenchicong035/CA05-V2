using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class ApplyDialog : PDialog
{
	private readonly StackPanel _gates = new StackPanel();

	private readonly Func<List<GateResult>> _recheck;

	private readonly bool _bootMode;

	private List<GateResult> _warnings;

	public IReadOnlyList<GateResult> Gates => _warnings;

	public ApplyDialog(Window owner, IList<PartitionOperation> ops, IEnumerable<GateResult> warnings, IDictionary<string, string> bootNeed = null, Func<List<GateResult>> recheck = null, bool bootMode = false)
		: base(owner, "Áp dụng thay đổi?", (bootNeed != null && bootNeed.Count > 0) ? "Có, áp dụng (cần khởi động lại)" : "Có, áp dụng", 640.0)
	{
		_recheck = recheck;
		_bootMode = bootMode;
		_warnings = warnings.ToList();
		Cancel.Content = PDialog.L("Không", "No");
		Text(PDialog.L($"Áp dụng {ops.Count} thao tác đang chờ:", $"Apply {ops.Count} pending operations:"), 13.0, bold: true);
		int num = 1;
		foreach (PartitionOperation op in ops)
		{
			string text = ((op.DestDisk >= 0 && op.DestDisk != op.DiskNumber) ? PDialog.L($"[Ổ {op.DiskNumber} → Ổ {op.DestDisk}]", $"[Disk {op.DiskNumber} → Disk {op.DestDisk}]") : PDialog.L($"[Ổ {op.DiskNumber}]", $"[Disk {op.DiskNumber}]"));
			Text("  " + num++ + ". " + text + " " + op.Description, 12.5, bold: false, op.Irreversible ? "ErrBrush" : "TextBrush");
			if (bootNeed != null && bootNeed.TryGetValue(op.Id, out var value))
			{
				Text(PDialog.L("       ↻ chạy TRƯỚC KHI WINDOWS KHỞI ĐỘNG (" + value + ")", "       ↻ runs BEFORE WINDOWS STARTS (" + value + ")"), 12.0, bold: false, "WarnBrush");
			}
		}
		Text(ApplyEstimate.Text(ops), 12.5, bold: true, "AccentBrush");
		if (bootNeed != null && bootNeed.Count > 0)
		{
			Text(PDialog.L("Giống MiniTool: các bước đánh dấu ↻ được thực hiện ở màn hình đen TRƯỚC khi Windows khởi động xong (cùng lúc với kiểm tra đĩa autochk) - lúc đó không tệp nào bị khóa. Các bước trước đó chạy ngay; khi Windows vào lại, CA05 tự mở và chạy tiếp các bước còn lại.", "Like MiniTool: steps marked ↻ run on the black screen BEFORE Windows finishes starting (together with the autochk disk check) - no files are locked then. Earlier steps run now; when Windows starts again, CA05 reopens and runs the remaining steps."), 12.0, bold: false, "WarnBrush");
		}
		Body.Children.Add(_gates);
		RenderGates();
		Text(PDialog.L("Hãy đóng các ứng dụng khác đang dùng ổ liên quan trước khi áp dụng. Trong khi thực hiện: không tắt máy, không rút sạc.", "Close other apps using the affected drives before applying. While it runs: do not turn off the PC, do not unplug the charger."), 12.0, bold: false, "TextMutedBrush");
		Text(PDialog.L("Cung cấp theo nguyên trạng (As-Is). Hãy tự sao lưu dữ liệu quan trọng trước. Trong phạm vi pháp luật cho phép, tác giả miễn trừ MỌI trách nhiệm với mất mát/hư hỏng dữ liệu — dù do lỗi phần mềm, mất điện, lỗi phần cứng hay thao tác người dùng. Không đồng ý thì vui lòng không dùng.", "Provided as-is. Back up important data yourself first. To the extent permitted by law, the author disclaims ALL liability for data loss/damage — whether caused by software bugs, power loss, hardware faults or user actions. If you do not agree, please do not use it."), 11.5, bold: false, "TextMutedBrush");
	}

	private void RenderGates()
	{
		_gates.Children.Clear();
		foreach (GateResult item in _warnings.Where((GateResult x) => x.Hard))
		{
			StackPanel stackPanel = new StackPanel();
			stackPanel.Children.Add(T("⛔ " + item.Title, 12.5, bold: true, "ErrBrush"));
			if (item.Detail.Length > 0)
			{
				stackPanel.Children.Add(T(item.Detail, 12.0, bold: false, "TextBrush"));
			}
			StackPanel stackPanel2 = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			};
			if (item.Action.StartsWith("bitlocker-suspend:", StringComparison.Ordinal) && item.Action.Length > 18)
			{
				char L = item.Action[18];
				Button b = new Button
				{
					Content = "Tạm dừng BitLocker ổ " + L + ":",
					MinHeight = 30.0,
					Padding = new Thickness(12.0, 3.0, 12.0, 3.0)
				};
				b.Click += async (object s, RoutedEventArgs e) =>
				{
					b.IsEnabled = false;
					Ok.IsEnabled = false;
					string text = "";
					Mouse.OverrideCursor = Cursors.Wait;
					int count = ((!_bootMode) ? 1 : 2);
					try
					{
						text = await Task.Run(() => DiskPartitionSafetyGuard.SuspendBitLocker(L, count));
					}
					catch (Exception ex)
					{
						text = ex.Message;
					}
					finally
					{
						Mouse.OverrideCursor = null;
					}
					if (text.Length > 0)
					{
						PMsg.Warn(this, "Không tạm dừng được BitLocker trên " + L + ": " + text + "\nHãy tạm dừng trong Control Panel → BitLocker Drive Encryption → Suspend protection, rồi bấm Kiểm tra lại.");
					}
					await RecheckAsync();
				};
				stackPanel2.Children.Add(b);
			}
			if (item.Action.StartsWith("chkdsk:", StringComparison.Ordinal) && item.Action.Length > 7)
			{
				char l = item.Action[7];
				Button button = new Button
				{
					Content = "Mở kiểm tra lỗi ổ " + l + ": (chkdsk)",
					MinHeight = 30.0,
					Padding = new Thickness(12.0, 3.0, 12.0, 3.0)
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
				stackPanel2.Children.Add(button);
			}
			if (_recheck != null)
			{
				Button r = new Button
				{
					Content = "Kiểm tra lại",
					MinHeight = 30.0,
					Padding = new Thickness(12.0, 3.0, 12.0, 3.0),
					Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
				};
				r.Click += async (object s, RoutedEventArgs e) =>
				{
					r.IsEnabled = false;
					await RecheckAsync();
				};
				stackPanel2.Children.Add(r);
			}
			if (stackPanel2.Children.Count > 0)
			{
				stackPanel.Children.Add(stackPanel2);
			}
			Border border = new Border
			{
				CornerRadius = new CornerRadius(8.0),
				Padding = new Thickness(12.0, 8.0, 12.0, 10.0),
				Margin = new Thickness(0.0, 6.0, 0.0, 4.0),
				BorderThickness = new Thickness(1.0),
				Child = stackPanel
			};
			border.SetResourceReference(Border.BorderBrushProperty, "ErrBrush");
			_gates.Children.Add(border);
		}
		foreach (GateResult item2 in _warnings.Where((GateResult x) => !x.Hard))
		{
			if (item2.Level == GateLevel.Ok)
			{
				_gates.Children.Add(T(item2.Title + ((item2.Detail.Length > 0) ? (":\n" + item2.Detail) : ""), 12.0, bold: false, "TextBrush"));
			}
			else
			{
				_gates.Children.Add(T("⚠ " + item2.Title + ((item2.Detail.Length > 0) ? (" - " + item2.Detail) : ""), 12.0, bold: false, "WarnBrush"));
			}
		}
		bool flag = _warnings.Any((GateResult x) => x.Hard);
		Ok.IsEnabled = !flag;
		FooterHint.Text = (flag ? "⛔ Còn điều kiện an toàn chưa đạt - xử lý ở khung đỏ rồi bấm Kiểm tra lại." : "⚠  Nên sao lưu dữ liệu trước khi thay đổi phân vùng.");
		FooterHint.Visibility = Visibility.Visible;
		static TextBlock T(string t, double size, bool bold, string brush)
		{
			TextBlock textBlock = new TextBlock();
			textBlock.Text = t;
			textBlock.FontSize = size;
			textBlock.FontWeight = (bold ? FontWeights.SemiBold : FontWeights.Normal);
			textBlock.TextWrapping = TextWrapping.Wrap;
			textBlock.Margin = new Thickness(0.0, 4.0, 0.0, 2.0);
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, brush);
			return textBlock;
		}
	}

	private async Task RecheckAsync()
	{
		if (_recheck == null)
		{
			return;
		}
		Mouse.OverrideCursor = Cursors.Wait;
		Ok.IsEnabled = false;
		try
		{
			List<GateResult> old = _warnings.ToList();
			_warnings = await Task.Run(() =>
			{
				List<GateResult> fresh = _recheck();
				return old.Where((GateResult x) =>
				{
					if (!fresh.Any((GateResult f) => f.Gate == x.Gate))
					{
						if (!(x.Gate == "dirty"))
						{
							return !x.Hard;
						}
						if (x.Action.Length > 7)
						{
							return DiskPartitionSafetyGuard.IsDirty(x.Action[7]) != false;
						}
						return false;
					}
					return false;
				}).ToList().Concat(fresh)
					.ToList();
			});
		}
		catch (Exception ex)
		{
			PMsg.Warn(this, PDialog.L("Kiểm tra lại lỗi: ", "Re-check failed: ") + Diag.UserReason(ex));
		}
		finally
		{
			Mouse.OverrideCursor = null;
		}
		RenderGates();
	}

	protected override bool Validate()
	{
		return !_warnings.Any((GateResult x) => x.Hard);
	}
}
