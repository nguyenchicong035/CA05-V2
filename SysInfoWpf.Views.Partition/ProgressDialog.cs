using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class ProgressDialog : PDialog
{
	private readonly TextBox _log = new TextBox
	{
		IsReadOnly = true,
		Height = 200.0,
		VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
		TextWrapping = TextWrapping.Wrap,
		FontFamily = new FontFamily("Consolas"),
		FontSize = 11.5
	};

	private readonly TextBlock _state = new TextBlock
	{
		FontSize = 15.0,
		FontWeight = FontWeights.SemiBold
	};

	private readonly TextBlock _opLine = new TextBlock
	{
		FontSize = 13.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
	};

	private readonly TextBlock _phase = new TextBlock
	{
		FontSize = 12.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 10.0, 0.0, 2.0)
	};

	private readonly TextBlock _times = new TextBlock
	{
		FontSize = 12.0,
		Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
	};

	private readonly ProgressBar _overall = new ProgressBar
	{
		Height = 10.0,
		Maximum = 1.0,
		Margin = new Thickness(0.0, 8.0, 0.0, 2.0)
	};

	private readonly TextBlock _ovPct = new TextBlock
	{
		FontSize = 12.0,
		HorizontalAlignment = HorizontalAlignment.Right
	};

	private readonly ProgressBar _step = new ProgressBar
	{
		Height = 6.0,
		Maximum = 1.0,
		Margin = new Thickness(0.0, 4.0, 0.0, 2.0)
	};

	private readonly TextBlock _bytes = new TextBlock
	{
		FontSize = 12.0,
		TextWrapping = TextWrapping.Wrap
	};

	private readonly StackPanel _opList = new StackPanel
	{
		Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
	};

	private readonly List<(TextBlock Icon, TextBlock Text)> _opRows = new List<(TextBlock, TextBlock)>();

	private readonly TextBlock _summary = new TextBlock
	{
		FontSize = 13.0,
		FontWeight = FontWeights.SemiBold,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 8.0, 0.0, 4.0)
	};

	private readonly ConcurrentQueue<string> _pending = new ConcurrentQueue<string>();

	private readonly DateTime _t0 = DateTime.Now;

	private readonly DispatcherTimer _tick = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(250L)
	};

	private ApplyProgress _ap;

	private bool _running = true;

	private bool _verifying;

	private double _rate;

	public bool Success;

	public string ResultText = "";

	public string ErrorText = "";

	public bool ShowResultPopup = true;

	protected override bool AutoCard => false;

	public long ElapsedMs { get; private set; }

	public ProgressDialog(Window owner, IList<PartitionOperation> ops)
		: this(owner, ops, null)
	{
	}

	public ProgressDialog(Window owner, IList<PartitionOperation> ops, string prePerf)
		: base(owner, "Đang áp dụng thay đổi phân vùng", "Đóng", 720.0)
	{
		ProgressDialog progressDialog = this;
		Subtitle.Text = "Không tắt máy trong lúc thực hiện. Pin thấp: nên cắm sạc.";
		TextBlock[] array = new TextBlock[2] { _state, _opLine };
		for (int i = 0; i < array.Length; i++)
		{
			array[i].SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		}
		array = new TextBlock[4] { _phase, _times, _ovPct, _bytes };
		for (int i = 0; i < array.Length; i++)
		{
			array[i].SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		}
		_phase.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		Border border = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(14.0, 12.0, 14.0, 12.0),
			BorderThickness = new Thickness(1.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		border.Child = new StackPanel
		{
			Children = 
			{
				(UIElement)_state,
				(UIElement)_opLine,
				(UIElement)_times,
				(UIElement)_overall,
				(UIElement)_ovPct,
				(UIElement)_phase,
				(UIElement)_step,
				(UIElement)_bytes
			}
		};
		Body.Children.Add(border);
		_ap = new ApplyProgress(ops.Count);
		for (int j = 0; j < ops.Count; j++)
		{
			TextBlock textBlock = new TextBlock
			{
				Text = "○",
				Width = 22.0,
				FontWeight = FontWeights.Bold,
				Foreground = new SolidColorBrush(Color.FromRgb(156, 163, 175))
			};
			TextBlock textBlock2 = new TextBlock
			{
				Text = j + 1 + ". " + ops[j].Description,
				TextWrapping = TextWrapping.Wrap
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			DockPanel dockPanel = new DockPanel
			{
				Margin = new Thickness(0.0, 2.0, 0.0, 2.0)
			};
			DockPanel.SetDock(textBlock, Dock.Left);
			dockPanel.Children.Add(textBlock);
			dockPanel.Children.Add(textBlock2);
			_opList.Children.Add(dockPanel);
			_opRows.Add((textBlock, textBlock2));
		}
		Text("Các thao tác", 12.0, bold: true, "TextMutedBrush").Margin = new Thickness(0.0, 12.0, 0.0, 2.0);
		Body.Children.Add(_opList);
		_summary.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		Body.Children.Add(_summary);
		Body.Children.Add(new Expander
		{
			Header = "Nhật ký chi tiết",
			Content = _log,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			IsExpanded = false
		});
		Ok.IsEnabled = false;
		Cancel.Visibility = Visibility.Collapsed;
		Closing += (object? s, CancelEventArgs e) =>
		{
			if (progressDialog._running)
			{
				e.Cancel = true;
			}
		};
		_tick.Tick += (object? s, EventArgs e) =>
		{
			progressDialog.Refresh();
		};
		Loaded += async (object s, RoutedEventArgs e) =>
		{
			progressDialog._tick.Start();
			if (!string.IsNullOrEmpty(prePerf))
			{
				progressDialog._log.AppendText(prePerf);
				PartitionLog.Line(prePerf.Trim());
			}
			Stopwatch sw = Stopwatch.StartNew();
			try
			{
				bool success = await Task.Run(() => DiskPartitionExecutor.Run(ops, (string line) =>
				{
					PartitionLog.Line(line);
					progressDialog._pending.Enqueue(line);
					if (line.StartsWith("✖ Lỗi", StringComparison.Ordinal) && progressDialog.ErrorText.Length == 0)
					{
						int num = line.IndexOf(':');
						progressDialog.ErrorText = ((num >= 0) ? line.Substring(num + 1).Trim() : line);
					}
				}, CancellationToken.None));
				progressDialog.Success = success;
			}
			catch (Exception ex)
			{
				progressDialog.Success = false;
				if (progressDialog.ErrorText.Length == 0)
				{
					progressDialog.ErrorText = ex.Message;
				}
				string text = PDialog.L("✖ Lỗi ngoài dự kiến: ", "✖ Unexpected error: ") + Diag.UserReason(ex);
				PartitionLog.Line(text + "\n" + ex);
				progressDialog._pending.Enqueue(text);
			}
			progressDialog.ElapsedMs = sw.ElapsedMilliseconds;
			progressDialog._verifying = true;
			bool layoutOk = false;
			string verr = "";
			try
			{
				layoutOk = (await Task.Run(() => DiskPartitionManagerService.ReadLayout())).Count > 0;
			}
			catch (Exception ex2)
			{
				verr = ex2.Message;
			}
			progressDialog._verifying = false;
			progressDialog._running = false;
			progressDialog.Refresh();
			progressDialog._tick.Stop();
			string text2 = ((!progressDialog.Success) ? PDialog.L("Thất bại", "Failed") : (layoutOk ? PDialog.L("Hoàn tất", "Completed") : PDialog.L("Cần kiểm tra", "Needs checking")));
			progressDialog._state.Text = ((progressDialog.Success & layoutOk) ? "✅ " : "⚠ ") + text2;
			string text3 = ((double)progressDialog.ElapsedMs / 1000.0).ToString("0.0");
			progressDialog._summary.Text = progressDialog._ap.Summary(progressDialog.Success) + ((progressDialog.Success && !layoutOk) ? PDialog.L(" Không đọc lại được bố cục ổ (" + verr + ") - bấm Đọc lại / kiểm tra Disk Management.", " Could not re-read the disk layout (" + verr + ") - click Reload / check Disk Management.") : "");
			progressDialog._summary.Foreground = new SolidColorBrush((progressDialog.Success & layoutOk) ? Color.FromRgb(22, 163, 74) : Color.FromRgb(180, 83, 9));
			progressDialog._log.AppendText(Environment.NewLine + PDialog.L("⏱ Backend thực thi + xác minh: " + text3 + " s · " + progressDialog._summary.Text, "⏱ Backend run + verification: " + text3 + " s · " + progressDialog._summary.Text) + Environment.NewLine);
			PartitionLog.End(PDialog.L(text2 + " sau " + text3 + " s", text2 + " after " + text3 + " s"));
			progressDialog.Title = text2;
			progressDialog.Ok.IsEnabled = true;
			progressDialog.ResultText = progressDialog._summary.Text;
			if (progressDialog.ShowResultPopup)
			{
				int value = progressDialog._ap.States.Count((OpRunState st) => st == OpRunState.Done);
				int count = ops.Count;
				string text4 = ((progressDialog.ErrorText.Length > 0) ? PDialog.L("\nLý do: " + progressDialog.ErrorText, "\nReason: " + progressDialog.ErrorText) : "");
				string text5 = ((progressDialog.Success & layoutOk) ? (PDialog.L($"✅ THAY ĐỔI PHÂN VÙNG THÀNH CÔNG!\n\nĐã thực hiện xong {value}/{count} thao tác trong {text3} giây.\n", $"✅ PARTITION CHANGES SUCCEEDED!\n\nCompleted {value}/{count} operations in {text3} seconds.\n") + progressDialog._summary.Text) : (progressDialog.Success ? (PDialog.L("⚠ ĐÃ THỰC HIỆN XONG nhưng chưa xác minh được bố cục ổ.\n\n", "⚠ FINISHED, but the disk layout could not be verified.\n\n") + progressDialog._summary.Text) : (PDialog.L($"❌ THAY ĐỔI PHÂN VÙNG KHÔNG THÀNH CÔNG.\n\nĐã xong {value}/{count} thao tác.", $"❌ PARTITION CHANGES FAILED.\n\nCompleted {value}/{count} operations.") + text4 + "\n\n" + progressDialog._summary.Text + PDialog.L("\n\nXem mục \"Nhật ký chi tiết\" trong cửa sổ này để biết từng bước.", "\n\nSee \"Detailed log\" in this window for each step."))));
				string title = PDialog.L("Kết quả thay đổi phân vùng", "Partition change result");
				if (progressDialog.Success & layoutOk)
				{
					PMsg.Info(progressDialog, text5, title);
				}
				else
				{
					PMsg.Warn(progressDialog, text5, title);
				}
			}
		};
	}

	private void Refresh()
	{
		StringBuilder stringBuilder = new StringBuilder();
		string result;
		while (_pending.TryDequeue(out result))
		{
			_ap.Feed(result);
			stringBuilder.AppendLine(result);
		}
		if (stringBuilder.Length > 0)
		{
			_log.AppendText(stringBuilder.ToString());
			_log.ScrollToEnd();
		}
		for (int i = 0; i < _opRows.Count && i < _ap.Total; i++)
		{
			OpRunState opRunState = _ap.States[i];
			_opRows[i].Icon.Text = opRunState switch
			{
				OpRunState.NotRun => "–", 
				OpRunState.Failed => "✖", 
				OpRunState.Running => "▶", 
				OpRunState.Done => "✔", 
				_ => "○", 
			};
			_opRows[i].Icon.Foreground = new SolidColorBrush(opRunState switch
			{
				OpRunState.Running => Color.FromRgb(37, 99, 235), 
				OpRunState.Failed => Color.FromRgb(220, 38, 38), 
				OpRunState.Done => Color.FromRgb(22, 163, 74), 
				_ => Color.FromRgb(156, 163, 175), 
			});
			_opRows[i].Text.FontWeight = ((opRunState == OpRunState.Running) ? FontWeights.SemiBold : FontWeights.Normal);
		}
		ExecStatus status = DiskPartitionExecutor.Status;
		DateTime now = DateTime.Now;
		if (_running)
		{
			_state.Text = (_verifying ? "Đang xác minh bố cục ổ thật…" : "Đang thực hiện…");
		}
		_opLine.Text = ((status.OpCount > 0) ? ("Thao tác " + status.Op + "/" + status.OpCount + " (đã xong " + status.OpsDone + "): " + status.OpTitle) : "Đang chuẩn bị…");
		string text = "";
		if (_running && status.Determinate && status.Fraction >= 0.01 && status.Fraction < 1.0)
		{
			double totalSeconds = (now - status.PhaseStart).TotalSeconds;
			if (totalSeconds >= 3.0)
			{
				TimeSpan timeSpan = TimeSpan.FromSeconds(totalSeconds * (1.0 - status.Fraction) / status.Fraction);
				string text2 = ((timeSpan.TotalHours >= 1.0) ? "h\\:mm\\:ss" : "mm\\:ss");
				text = PDialog.Lx($" · còn khoảng {timeSpan.ToString(text2)} · dự kiến xong lúc {now + timeSpan:HH:mm}", $" · about {timeSpan.ToString(text2)} left · done at {now + timeSpan:HH:mm}");
			}
		}
		_times.Text = "Đã chạy " + (now - _t0).ToString("mm\\:ss") + ((status.OpCount > 0 && _running) ? (" · thao tác hiện tại " + (now - status.OpStart).ToString("mm\\:ss")) : "") + text;
		ProgressBar overall = _overall;
		double value;
		if (_running)
		{
			value = status.Overall;
		}
		else
		{
			value = (Success ? 1.0 : status.Overall);
		}
		overall.Value = value;
		_ovPct.Text = "Tổng: " + (_overall.Value * 100.0).ToString("0") + "%";
		TextBlock phase = _phase;
		string text3;
		if (_verifying)
		{
			text3 = "Đọc lại bố cục ổ từ Windows";
		}
		else
		{
			text3 = ((status.Phase.Length > 0) ? ("Đang: " + status.Phase + " · " + (now - status.PhaseStart).ToString("mm\\:ss")) : "");
		}
		phase.Text = text3;
		_step.IsIndeterminate = _running && !status.Determinate;
		if (status.Determinate)
		{
			_step.Value = status.Fraction;
			double totalSeconds2 = (now - status.PhaseStart).TotalSeconds;
			if (totalSeconds2 >= 2.0)
			{
				_rate = (double)status.Written / totalSeconds2;
			}
			_bytes.Text = (status.Fraction * 100.0).ToString("0.0") + "% · khối " + status.Chunks + "/" + status.ChunkTotal + " · đọc " + PartFmt.Size(status.Read) + " · ghi " + PartFmt.Size(status.Written) + " · xác minh " + PartFmt.Size(status.Verified) + " / vùng " + PartFmt.Size(status.Total) + ((_rate > 0.0) ? (" · " + (_rate / 1048576.0).ToString("0") + " MB/s") : "");
		}
		else
		{
			_bytes.Text = (_running ? "Lệnh Windows không báo phần trăm - đang chờ hoàn tất (không phải treo)." : "");
		}
	}
}
