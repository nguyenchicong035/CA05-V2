using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class AiBenchWindow : Window
{
	private static AiBenchWindow _open;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private readonly int? _npuTops;

	private readonly string _cpuName;

	private readonly ProgressBar _bar = new ProgressBar
	{
		Height = 6.0,
		Minimum = 0.0,
		Maximum = 1.0,
		Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
	};

	private readonly TextBlock _step = new TextBlock
	{
		FontSize = 12.0
	};

	private readonly UniformGrid _cards = new UniformGrid
	{
		Columns = 2,
		Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
	};

	private readonly Border _verdict = new Border
	{
		CornerRadius = new CornerRadius(10.0),
		Padding = new Thickness(12.0, 9.0, 12.0, 10.0),
		Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
		Visibility = Visibility.Collapsed
	};

	private readonly TextBlock _verdictTitle = new TextBlock
	{
		FontWeight = FontWeights.Bold,
		FontSize = 13.5
	};

	private readonly TextBlock _verdictText = new TextBlock
	{
		FontSize = 12.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
	};

	private readonly TextBlock _foot = new TextBlock
	{
		FontSize = 11.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
	};

	private readonly Button _again = new Button
	{
		Padding = new Thickness(16.0, 6.0, 16.0, 6.0),
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
	};

	private readonly Button _close = new Button
	{
		Padding = new Thickness(16.0, 6.0, 16.0, 6.0),
		IsCancel = true
	};

	private CancellationTokenSource _cts;

	private static bool En => LanguageManager.IsEnglish;

	private static string L(string vi, string en)
	{
		if (!En)
		{
			return vi;
		}
		return en;
	}

	public static void ShowFor(Window owner, string cpuName, int? npuTops)
	{
		if (_open != null)
		{
			_open.Activate();
			return;
		}
		AiBenchWindow w = new AiBenchWindow(cpuName, npuTops)
		{
			Owner = owner
		};
		_open = w;
		w.Closed += (object? s, EventArgs e) =>
		{
			w._cts?.Cancel();
			_open = null;
		};
		w.Show();
		if (AiHardware.LastBench != null)
		{
			w.ShowResult(AiHardware.LastBench);
		}
		else
		{
			w.Start();
		}
	}

	private AiBenchWindow(string cpuName, int? npuTops)
	{
		_cpuName = cpuName ?? "";
		_npuTops = npuTops;
		Title = L("Đo tốc độ AI trên CPU", "CPU AI speed test");
		Width = 532.0;
		SizeToContent = SizeToContent.Height;
		ResizeMode = ResizeMode.NoResize;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		ShowInTaskbar = false;
		SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(20.0, 0.0, 20.0, 16.0)
		};
		TextBlock textBlock = new TextBlock
		{
			Text = "\ud83e\udde0  " + L("Tốc độ AI của CPU", "CPU AI throughput"),
			FontSize = 17.0,
			FontWeight = FontWeights.Bold
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		TextBlock textBlock2 = new TextBlock
		{
			Text = ((_cpuName.Length > 0) ? (_cpuName + "   ·   ") : "") + Environment.ProcessorCount + L(" luồng", " threads"),
			FontSize = 12.0,
			Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
			TextWrapping = TextWrapping.Wrap
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		_step.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		_bar.SetResourceReference(Control.ForegroundProperty, "AccentBrush");
		_bar.SetResourceReference(Control.BackgroundProperty, "TrackBrush");
		_bar.BorderThickness = new Thickness(0.0);
		_verdict.SetResourceReference(Border.BackgroundProperty, "OkBgBrush");
		_verdictTitle.SetResourceReference(TextBlock.ForegroundProperty, "OkBrush");
		_verdictText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		_verdict.Child = new StackPanel
		{
			Children = 
			{
				(UIElement)_verdictTitle,
				(UIElement)_verdictText
			}
		};
		_foot.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		_again.Content = L("↻ Đo lại", "↻ Run again");
		_close.Content = L("Đóng", "Close");
		_again.Click += (object s, RoutedEventArgs e) =>
		{
			Start();
		};
		_close.Click += (object s, RoutedEventArgs e) =>
		{
			Close();
		};
		StackPanel element = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
			Children = 
			{
				(UIElement)_again,
				(UIElement)_close
			}
		};
		stackPanel.Children.Add(textBlock2);
		stackPanel.Children.Add(_bar);
		stackPanel.Children.Add(_step);
		stackPanel.Children.Add(_cards);
		stackPanel.Children.Add(_verdict);
		stackPanel.Children.Add(_foot);
		stackPanel.Children.Add(element);
		Content = stackPanel;
		FluentShell.Apply(this, "\ue950", textBlock.Text.Replace("\ud83e\udde0  ", ""), L("Đo thật trên máy: INT8 + FP32, 1 luồng và mọi luồng", "Measured on this PC: INT8 + FP32, single and all threads"));
		FillCards(null);
	}

	private async void Start()
	{
		_cts?.Cancel();
		_cts = new CancellationTokenSource();
		CancellationToken ct = _cts.Token;
		_again.IsEnabled = false;
		_verdict.Visibility = Visibility.Collapsed;
		_bar.Visibility = Visibility.Visible;
		_bar.Value = 0.0;
		FillCards(null);
		_foot.Text = L("Đang đo: mọi luồng CPU chạy hết công suất khoảng 5 giây (quạt có thể quay nhanh hơn). Không cần thao tác gì.", "Measuring: every CPU thread runs at full load for about 5 seconds (fans may spin up). No action needed.");
		try
		{
			Action<double, string> progress = (double v, string t) =>
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					_bar.Value = v;
					_step.Text = StepText(t);
				}));
			};
			AiHardware.AiBenchResult r = await Task.Run(() => AiHardware.RunAiBench(progress, ct), ct);
			if (!ct.IsCancellationRequested)
			{
				ShowResult(r);
			}
		}
		catch (OperationCanceledException ex)
		{
			Diag.Silent("AiBenchWindow.Catch", ex);
		}
		catch (Exception ex2)
		{
			Diag.Silent("AiBench", ex2);
			_step.Text = L("Không đo được: ", "Could not measure: ") + Diag.Reason(ex2);
		}
		finally
		{
			_again.IsEnabled = true;
		}
	}

	private static string StepText(string vi)
	{
		if (!En)
		{
			return vi;
		}
		return vi.Replace("Làm nóng CPU (lên xung)...", "Warming up the CPU...").Replace(" luồng...", " thread(s)...").Replace("Xong", "Done");
	}

	private void ShowResult(AiHardware.AiBenchResult r)
	{
		_bar.Visibility = Visibility.Collapsed;
		_step.Text = L("Lệnh dùng: ", "Instructions: ") + r.Path + "   ·   " + r.Seconds.ToString("0.0", Inv) + L(" giây", " s");
		FillCards(r);
		var (text, text2) = Strength(r.Int8Multi);
		_verdictTitle.Text = "✨  " + text;
		string text3 = "";
		if (_npuTops.HasValue && _npuTops.Value > 0 && r.Int8Multi > 0.0)
		{
			double value = (double)_npuTops.Value * 1000.0 / r.Int8Multi;
			text3 = "\n" + L($"Máy còn có NPU {_npuTops.Value} TOPS (theo hãng) ≈ {value:0.#} lần CPU - phần mềm AI hỗ trợ NPU sẽ chạy nhanh và mát hơn nữa.", $"This PC also has a {_npuTops.Value} TOPS NPU (vendor spec) ≈ {value:0.#}× the CPU - NPU-aware AI apps run even faster and cooler.");
		}
		_verdictText.Text = text2 + text3;
		_verdict.Visibility = Visibility.Visible;
		_foot.Text = L("Số đo THẬT trên máy này: GOPS = tỷ phép tính số nguyên 8 bit mỗi giây (kiểu tính của AI lượng tử hóa), GFLOPS = tỷ phép tính số thực 32 bit. Lấy lần cao nhất trong 2 lần đo, sau 0,3 giây làm nóng. Kết quả thay đổi theo chế độ nguồn (cắm sạc / pin) và nhiệt độ máy.", "REAL measurements on this PC: GOPS = billions of 8-bit integer operations per second (quantised AI maths), GFLOPS = billions of 32-bit float operations. Best of 2 runs after a 0.3 s warm-up. Results vary with power mode (AC / battery) and temperature.");
	}

	private static (string, string) Strength(double gops)
	{
		if (gops >= 2500.0)
		{
			return (L("Rất mạnh", "Very strong"), L("CPU có sức tính AI rất lớn: chạy tốt các mô hình AI cục bộ cỡ nhỏ - vừa, xử lý ảnh / giọng nói nhanh.", "Very large AI compute: runs small-to-medium local AI models well, fast image / voice processing."));
		}
		if (gops >= 1200.0)
		{
			return (L("Mạnh", "Strong"), L("CPU tính AI mạnh: các tính năng AI của Windows, lọc nền / khử ồn khi họp, phần mềm AI phổ biến đều chạy mượt.", "Strong AI compute: Windows AI features, background blur / noise removal in calls and popular AI apps run smoothly."));
		}
		if (gops >= 500.0)
		{
			return (L("Khá", "Good"), L("CPU tính AI khá: đáp ứng tốt các tác vụ AI hằng ngày như khử ồn, lọc nền, nhận dạng chữ.", "Good AI compute: handles everyday AI tasks such as noise removal, background blur and text recognition well."));
		}
		if (gops >= 150.0)
		{
			return (L("Ổn định", "Solid"), L("CPU đáp ứng các tác vụ AI nhẹ và ứng dụng văn phòng, học tập một cách ổn định.", "Handles light AI tasks plus office and study apps reliably."));
		}
		return (L("Tiết kiệm điện", "Power-efficient"), L("CPU thiên về tiết kiệm điện, phù hợp văn phòng, học tập và lướt web nhẹ nhàng.", "A power-efficient CPU, well suited to office work, study and web browsing."));
	}

	private void FillCards(AiHardware.AiBenchResult r)
	{
		_cards.Children.Clear();
		_cards.Children.Add(Card("INT8 · " + L("đa luồng", "all threads"), (r == null) ? "—" : r.Int8Multi.ToString("N0", Inv), "GOPS", accent: true));
		_cards.Children.Add(Card("INT8 · " + L("1 luồng", "1 thread"), (r == null) ? "—" : r.Int8Single.ToString("N0", Inv), "GOPS", accent: false));
		_cards.Children.Add(Card("FP32 · " + L("đa luồng", "all threads"), (r == null) ? "—" : r.Fp32Multi.ToString("N0", Inv), "GFLOPS", accent: false));
		_cards.Children.Add(Card("FP32 · " + L("1 luồng", "1 thread"), (r == null) ? "—" : r.Fp32Single.ToString("N0", Inv), "GFLOPS", accent: false));
	}

	private static Border Card(string label, string value, string unit, bool accent)
	{
		Border border = new Border();
		border.CornerRadius = new CornerRadius(10.0);
		border.Padding = new Thickness(12.0, 9.0, 12.0, 10.0);
		border.Margin = new Thickness(0.0, 0.0, 8.0, 8.0);
		border.BorderThickness = new Thickness(1.0);
		border.SetResourceReference(Border.BackgroundProperty, accent ? "AccentSoftBrush" : "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		TextBlock textBlock = new TextBlock
		{
			Text = label,
			FontSize = 11.5
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		TextBlock textBlock2 = new TextBlock
		{
			FontSize = 22.0,
			FontWeight = FontWeights.Bold,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		textBlock2.Inlines.Add(new Run(value));
		textBlock2.Inlines.Add(new Run(" " + unit)
		{
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold
		});
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, accent ? "AccentDarkBrush" : "TextBrush");
		border.Child = new StackPanel
		{
			Children = 
			{
				(UIElement)textBlock,
				(UIElement)textBlock2
			}
		};
		return border;
	}
}
