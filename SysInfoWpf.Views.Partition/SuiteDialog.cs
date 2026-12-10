using System;
using System.Collections.Concurrent;
using System.ComponentModel;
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

public sealed class SuiteDialog : PDialog
{
	private readonly TextBox _log = new TextBox
	{
		IsReadOnly = true,
		Height = 320.0,
		VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
		TextWrapping = TextWrapping.NoWrap,
		HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
		FontFamily = new FontFamily("Consolas"),
		FontSize = 11.5
	};

	private readonly TextBlock _state = new TextBlock
	{
		FontSize = 13.0,
		FontWeight = FontWeights.SemiBold,
		Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
	};

	private readonly ConcurrentQueue<string> _q = new ConcurrentQueue<string>();

	private readonly DispatcherTimer _tick = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(250L)
	};

	private readonly CancellationTokenSource _cts = new CancellationTokenSource();

	private bool _running = true;

	public PartitionSuite.Report Result;

	protected override bool AutoCard => false;

	public SuiteDialog(Window owner)
		: base(owner, "Tự kiểm tra chia ổ (trên ổ ảo)", "Đóng", 820.0)
	{
		Subtitle.Text = "Tạo 2 ổ ảo tạm (không đụng ổ thật), chạy hết các thao tác: tạo, chia nhiều lần, dời dữ liệu, mở rộng, FAT32 > 32 GB, đặt tên, ẩn / hiện, Active, chạy song song, xóa - mỗi bước so SHA-256 dữ liệu.";
		_state.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		_state.Text = "Đang chạy… (thường 2 - 8 phút)";
		Body.Children.Add(_state);
		Body.Children.Add(_log);
		Ok.IsEnabled = false;
		Cancel.Content = "Dừng sau bước này";
		Cancel.IsCancel = false;
		Cancel.Click += (object s, RoutedEventArgs e) =>
		{
			if (_running)
			{
				_cts.Cancel();
				Cancel.IsEnabled = false;
				_state.Text = "Đang dừng sau bước hiện tại…";
			}
		};
		Closing += (object? s, CancelEventArgs e) =>
		{
			if (_running)
			{
				e.Cancel = true;
			}
		};
		_tick.Tick += (object? s, EventArgs e) =>
		{
			Flush();
		};
		Loaded += async (object s, RoutedEventArgs e) =>
		{
			_tick.Start();
			try
			{
				Result = await Task.Run(() => PartitionSuite.Run((string l) =>
				{
					_q.Enqueue(l);
				}, _cts.Token));
			}
			catch (Exception ex)
			{
				_q.Enqueue(PDialog.L("LỖI NGOÀI DỰ KIẾN: ", "UNEXPECTED ERROR: ") + Diag.UserReason(ex));
				Result = new PartitionSuite.Report();
				Result.Steps.Add(new PartitionSuite.StepResult
				{
					Name = "(lỗi ngoài dự kiến)",
					Detail = ex.Message
				});
			}
			_running = false;
			_tick.Stop();
			Flush();
			int num = Enumerable.Count(Result.Steps, (PartitionSuite.StepResult x) => x.Ok);
			_state.Text = (Result.Passed ? "✅ ĐẠT " : "❌ KHÔNG ĐẠT ") + num + "/" + Result.Steps.Count + " bước";
			Ok.IsEnabled = true;
			Cancel.Visibility = Visibility.Collapsed;
			string text = string.Join("\n", Result.Steps.Select((PartitionSuite.StepResult x) => (x.Ok ? "✔ " : "✖ ") + x.Name + ((x.Detail.Length > 0) ? ("\n     → " + x.Detail) : "")));
			PMsg.Info(this, (Result.Passed ? PDialog.L("✅ TỰ KIỂM TRA ĐẠT - máy này chia ổ bình thường.\n\n", "✅ SELF-TEST PASSED - partitioning works normally on this PC.\n\n") : PDialog.L("❌ TỰ KIỂM TRA KHÔNG ĐẠT - xem các bước lỗi bên dưới và nhật ký trong cửa sổ.\n\n", "❌ SELF-TEST FAILED - see the failed steps below and the log in this window.\n\n")) + text, Title);
		};
	}

	private void Flush()
	{
		StringBuilder stringBuilder = new StringBuilder();
		string result;
		while (_q.TryDequeue(out result))
		{
			stringBuilder.AppendLine(result);
		}
		if (stringBuilder.Length > 0)
		{
			_log.AppendText(stringBuilder.ToString());
			_log.ScrollToEnd();
		}
	}
}
