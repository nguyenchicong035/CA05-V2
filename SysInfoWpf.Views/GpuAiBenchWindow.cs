using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Licensing;

namespace SysInfoWpf.Views;

public sealed class GpuAiBenchWindow : Window
{
	private static GpuAiBenchWindow _open;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static readonly Color Teal = Color.FromRgb(13, 148, 136);

	private static readonly Color CyanDeep = Color.FromRgb(3, 105, 161);

	private static readonly Color Emerald = Color.FromRgb(16, 185, 129);

	private readonly List<GpuAiAdapterInfo> _adapters;

	private readonly ComboBox _cmbGpu = new ComboBox
	{
		Margin = new Thickness(10.0, 0.0, 0.0, 0.0),
		MinWidth = 340.0,
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly ProgressBar _bar = new ProgressBar
	{
		Height = 6.0,
		Minimum = 0.0,
		Maximum = 1.0,
		Margin = new Thickness(0.0, 10.0, 0.0, 4.0),
		BorderThickness = new Thickness(0.0)
	};

	private readonly TextBlock _step = new TextBlock
	{
		FontSize = 12.0
	};

	private readonly UniformGrid _kpis = new UniformGrid
	{
		Columns = 4,
		Margin = new Thickness(0.0, 10.0, -8.0, 6.0)
	};

	private readonly StackPanel _list = new StackPanel
	{
		Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
	};

	private readonly Border _verdict = new Border
	{
		CornerRadius = new CornerRadius(10.0),
		Padding = new Thickness(14.0, 10.0, 14.0, 11.0),
		Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
		Visibility = Visibility.Collapsed
	};

	private readonly TextBlock _verdictTitle = new TextBlock
	{
		FontWeight = FontWeights.Bold,
		FontSize = 14.0,
		TextWrapping = TextWrapping.Wrap
	};

	private readonly TextBlock _verdictText = new TextBlock
	{
		FontSize = 12.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
	};

	private readonly TextBlock _heroName = new TextBlock
	{
		FontSize = 16.5,
		FontWeight = FontWeights.Bold,
		TextWrapping = TextWrapping.Wrap
	};

	private readonly TextBlock _heroEngine = new TextBlock
	{
		FontSize = 12.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
	};

	private readonly TextBlock _heroMem = new TextBlock
	{
		FontSize = 11.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
	};

	private readonly TextBlock _heroTops = new TextBlock
	{
		FontSize = 24.0,
		FontWeight = FontWeights.Bold,
		HorizontalAlignment = HorizontalAlignment.Right
	};

	private readonly TextBlock _heroTopsUnit = new TextBlock
	{
		Text = "ĐỈNH TÍNH TOÁN AI",
		FontSize = 10.5,
		HorizontalAlignment = HorizontalAlignment.Right
	};

	private readonly CheckBox _deep = new CheckBox
	{
		Content = "Đo kỹ (lâu hơn)",
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
		ToolTip = "Chạy phép đo 3 lượt rồi lấy lượt cao/ổn nhất — khử nhiễu hệ thống, kết quả chính xác hơn nhưng lâu hơn."
	};

	private readonly Button _again = new Button
	{
		Padding = new Thickness(15.0, 6.0, 15.0, 6.0),
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
		Content = "↻ Đo & Kiểm tra lại"
	};

	private readonly Button _close = new Button
	{
		Padding = new Thickness(15.0, 6.0, 15.0, 6.0),
		IsCancel = true,
		Content = "Đóng"
	};

	private CancellationTokenSource _cts;

	private GpuAiBenchResult _last;

	private bool _suppressSelect;

	private volatile bool _running;

	public static void ShowFor(Window owner, string preferredGpuName = null)
	{
		if (!ShopLicenseUi.EnsureAllowed(owner, "ai.gpu_bench"))
		{
			return;
		}
		if (_open != null)
		{
			_open.Activate();
			if (!string.IsNullOrWhiteSpace(preferredGpuName))
			{
				_open.SelectGpuByName(preferredGpuName);
			}
			return;
		}
		GpuAiBenchWindow w = new GpuAiBenchWindow(preferredGpuName)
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
		w.Start();
	}

	private GpuAiBenchWindow(string preferredGpuName)
	{
		Title = "Kiểm tra & Đo hiệu năng AI của GPU";
		DialogSizing.ApplyDialog(this, 720.0, 820.0);
		ShowInTaskbar = false;
		_adapters = AiHardware.ListGpuAiAdapters();
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(20.0, 0.0, 20.0, 10.0)
		};
		if (_adapters.Count > 1)
		{
			DockPanel dockPanel = new DockPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
			};
			TextBlock textBlock = new TextBlock
			{
				Text = "Chọn GPU cần đo AI:",
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold,
				VerticalAlignment = VerticalAlignment.Center
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			foreach (GpuAiAdapterInfo adapter in _adapters)
			{
				_cmbGpu.Items.Add(adapter.DisplayTitle);
			}
			_cmbGpu.SelectedIndex = 0;
			_cmbGpu.SelectionChanged += (object s, SelectionChangedEventArgs e) =>
			{
				if (!_suppressSelect)
				{
					Start();
				}
			};
			dockPanel.Children.Add(textBlock);
			dockPanel.Children.Add(_cmbGpu);
			stackPanel.Children.Add(dockPanel);
		}
		else if (_adapters.Count == 1)
		{
			_cmbGpu.Items.Add(_adapters[0].DisplayTitle);
			_cmbGpu.SelectedIndex = 0;
		}
		if (!string.IsNullOrWhiteSpace(preferredGpuName))
		{
			SelectGpuByName(preferredGpuName, autoStart: false);
		}
		stackPanel.Children.Add(Hero());
		_step.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		_bar.Foreground = new SolidColorBrush(Emerald);
		_bar.SetResourceReference(Control.BackgroundProperty, "TrackBrush");
		stackPanel.Children.Add(_bar);
		stackPanel.Children.Add(_step);
		stackPanel.Children.Add(_kpis);
		stackPanel.Children.Add(_list);
		_verdictText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		_verdict.Child = new StackPanel
		{
			Children = 
			{
				(UIElement)_verdictTitle,
				(UIElement)_verdictText
			}
		};
		stackPanel.Children.Add(_verdict);
		TextBlock textBlock2 = new TextBlock
		{
			Text = "Kiểm tra trực tiếp tập lệnh AI phần cứng (D3D12 Feature Check & DirectML) kết hợp đo thực tế bằng 4 Compute Shader thực tế (INT8 Dot-Product, FP16 Tensor, FP32 Neural FMA, Băng thông VRAM).",
			FontSize = 11.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock2);
		_again.Click += (object s, RoutedEventArgs e) =>
		{
			Start();
		};
		_close.Click += (object s, RoutedEventArgs e) =>
		{
			Close();
		};
		if (Application.Current?.TryFindResource("PrimaryButton") is Style style)
		{
			_again.Style = style;
		}
		_deep.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		PrefBind.Check(_deep, "gpuai.deep");
		WrapPanel element = new WrapPanel
		{
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(20.0, 10.0, 20.0, 18.0),
			Children = 
			{
				(UIElement)_deep,
				(UIElement)_again,
				(UIElement)_close
			}
		};
		Grid grid = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition
				{
					Height = new GridLength(1.0, GridUnitType.Star)
				},
				new RowDefinition
				{
					Height = GridLength.Auto
				}
			}
		};
		ScrollViewer element2 = new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		};
		Grid.SetRow(element2, 0);
		Grid.SetRow(element, 1);
		grid.Children.Add(element2);
		grid.Children.Add(element);
		Content = grid;
		FluentShell.Apply(this, "\ue950", "Kiểm tra & Đo hiệu năng AI của GPU", "Kiểm tra GPU có hỗ trợ AI phần cứng không & đo thông lượng Tensor INT8 / FP16 / FP32", resizable: true);
		FillHero(SelectedAdapter(), null);
		FillKpis(null);
	}

	private void SelectGpuByName(string name, bool autoStart = true)
	{
		if (_adapters == null || _adapters.Count == 0 || string.IsNullOrWhiteSpace(name))
		{
			return;
		}
		int num = _adapters.FindIndex((GpuAiAdapterInfo a) => a.Name.IndexOf(name.Trim(), StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf(a.Name, StringComparison.OrdinalIgnoreCase) >= 0);
		if (num >= 0 && num != _cmbGpu.SelectedIndex)
		{
			_suppressSelect = true;
			_cmbGpu.SelectedIndex = num;
			_suppressSelect = false;
			if (autoStart)
			{
				Start();
			}
		}
	}

	private GpuAiAdapterInfo SelectedAdapter()
	{
		if (_adapters == null || _adapters.Count == 0)
		{
			return null;
		}
		int selectedIndex = _cmbGpu.SelectedIndex;
		if (selectedIndex < 0 || selectedIndex >= _adapters.Count)
		{
			return _adapters[0];
		}
		return _adapters[selectedIndex];
	}

	private Border Hero()
	{
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel element = new StackPanel
		{
			Children = 
			{
				(UIElement)_heroName,
				(UIElement)_heroEngine,
				(UIElement)_heroMem
			}
		};
		grid.Children.Add(element);
		StackPanel stackPanel = new StackPanel
		{
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(14.0, 0.0, 0.0, 0.0)
		};
		stackPanel.Children.Add(_heroTops);
		stackPanel.Children.Add(_heroTopsUnit);
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		TextBlock[] array = new TextBlock[5] { _heroName, _heroEngine, _heroMem, _heroTops, _heroTopsUnit };
		foreach (TextBlock textBlock in array)
		{
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, (textBlock.FontWeight == FontWeights.Bold) ? "TextBrush" : "TextMutedBrush");
		}
		Border border = new Border();
		border.CornerRadius = new CornerRadius(8.0);
		border.Padding = new Thickness(18.0, 14.0, 18.0, 14.0);
		border.Margin = new Thickness(0.0, 2.0, 0.0, 4.0);
		border.BorderThickness = new Thickness(1.0);
		border.Child = grid;
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		return border;
	}

	private void FillHero(GpuAiAdapterInfo adp, GpuAiBenchResult r)
	{
		adp = r?.Adapter ?? adp;
		_heroName.Text = ((adp != null) ? (adp.Name + " (" + adp.RoleText + ")") : "Card đồ họa (GPU)");
		TextBlock heroEngine = _heroEngine;
		string text;
		if (r != null && r.SupportHeadline.Length > 0)
		{
			text = r.SupportHeadline;
		}
		else
		{
			text = ((adp != null) ? adp.AiSupportSummary : "Đang kiểm tra khả năng hỗ trợ AI của GPU...");
		}
		heroEngine.Text = text;
		_heroMem.Text = ((adp != null) ? string.Format(Inv, "VRAM riêng: {0:0.#} GB  ·  RAM chia sẻ tối đa: {1:0.#} GB  ·  {2}", adp.VramGb, adp.SharedGb, adp.AiEngineName) : "");
		if (r != null && r.HasValidMeasurement)
		{
			double num = Math.Max(r.Int8Tops, Math.Max(r.Fp16Tflops, r.Fp32Tflops));
			_heroTops.Text = num.ToString("0.##", Inv) + " TOPS";
			_heroTopsUnit.Text = "ĐỈNH TÍNH TOÁN AI";
		}
		else
		{
			_heroTops.Text = (_running ? "Đang đo..." : "—");
			_heroTopsUnit.Text = "ĐỈNH TÍNH TOÁN AI";
		}
	}

	private void FillKpis(GpuAiBenchResult r)
	{
		_kpis.Children.Clear();
		string val = ((r != null && r.Int8Gops > 0.0) ? (r.Int8Gops.ToString("N0", Inv) + " GOPS") : "—");
		string sub = ((r != null && r.Int8Tops > 0.0) ? ("≈ " + r.Int8Tops.ToString("0.00", Inv) + " TOPS (INT8)") : "Lượng tử hóa 8-bit");
		string val2 = ((r != null && r.Fp16Gflops > 0.0) ? (r.Fp16Gflops.ToString("N0", Inv) + " GFLOPS") : "—");
		string sub2;
		if (r != null && r.Fp16Tflops > 0.0)
		{
			sub2 = "≈ " + r.Fp16Tflops.ToString("0.00", Inv) + " TFLOPS (FP16)";
		}
		else
		{
			sub2 = ((r != null && r.Fp16Unreliable) ? "Driver rút gọn kernel — không công bố" : "Bán chính xác 16-bit");
		}
		string val3 = ((r != null && r.Fp32Gflops > 0.0) ? (r.Fp32Gflops.ToString("N0", Inv) + " GFLOPS") : "—");
		string sub3 = ((r != null && r.Fp32Tflops > 0.0) ? ("≈ " + r.Fp32Tflops.ToString("0.00", Inv) + " TFLOPS (FP32)") : "Độ chính xác đơn 32-bit");
		string val4 = ((r != null && r.MemoryBandwidthGbs > 0.0) ? (r.MemoryBandwidthGbs.ToString("0.0", Inv) + " GB/s") : "—");
		string sub4 = ((r != null && r.DmlFeatureLevel.Length > 0) ? ("DirectML " + r.DmlFeatureLevel + ((r.DispatchLatencyUs > 0.0) ? (" · " + r.DispatchLatencyUs.ToString("0", Inv) + " µs") : "")) : "Băng thông Tensor VRAM");
		_kpis.Children.Add(KpiTile("AI LƯỢNG TỬ HÓA (INT8)", val, sub, accent: true));
		_kpis.Children.Add(KpiTile("AI BÁN CHÍNH XÁC (FP16)", val2, sub2, accent: false));
		_kpis.Children.Add(KpiTile("AI ĐƠN CHÍNH XÁC (FP32)", val3, sub3, accent: false));
		_kpis.Children.Add(KpiTile("BĂNG THÔNG & DIRECTML", val4, sub4, accent: false));
	}

	private static Border KpiTile(string title, string val, string sub, bool accent)
	{
		Border border = new Border();
		border.CornerRadius = new CornerRadius(10.0);
		border.Padding = new Thickness(10.0, 8.0, 10.0, 8.0);
		border.Margin = new Thickness(0.0, 0.0, 8.0, 6.0);
		border.BorderThickness = new Thickness(1.0);
		border.SetResourceReference(Border.BackgroundProperty, accent ? "AccentSoftBrush" : "Surface2Brush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		TextBlock textBlock = new TextBlock
		{
			Text = title,
			FontSize = 10.0,
			FontWeight = FontWeights.Bold
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		TextBlock textBlock2 = new TextBlock
		{
			Text = val,
			FontSize = 16.5,
			FontWeight = FontWeights.Bold,
			Margin = new Thickness(0.0, 3.0, 0.0, 2.0),
			TextTrimming = TextTrimming.CharacterEllipsis,
			ToolTip = val
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, accent ? "AccentDarkBrush" : "TextBrush");
		TextBlock textBlock3 = new TextBlock
		{
			Text = sub,
			FontSize = 11.0,
			TextTrimming = TextTrimming.CharacterEllipsis,
			ToolTip = sub
		};
		textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		border.Child = new StackPanel
		{
			Children = 
			{
				(UIElement)textBlock,
				(UIElement)textBlock2,
				(UIElement)textBlock3
			}
		};
		return border;
	}

	private async void Start()
	{
		if (!ShopLicenseUi.EnsureAllowed(this, "ai.gpu_bench"))
		{
			return;
		}
		_cts?.Cancel();
		_cts = new CancellationTokenSource();
		CancellationToken ct = _cts.Token;
		_running = true;
		_again.IsEnabled = false;
		_cmbGpu.IsEnabled = false;
		_deep.IsEnabled = false;
		_verdict.Visibility = Visibility.Collapsed;
		_bar.Visibility = Visibility.Visible;
		_bar.Value = 0.0;
		_list.Children.Clear();
		GpuAiAdapterInfo target = SelectedAdapter();
		bool valueOrDefault = _deep.IsChecked == true;
		FillHero(target, null);
		FillKpis(null);
		try
		{
			Action<double, string> progress = (double v, string t) =>
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					if (_running)
					{
						_bar.Value = v;
						_step.Text = t;
					}
				}));
			};
			int passes = ((!valueOrDefault) ? 1 : 3);
			GpuAiBenchResult best = null;
			for (int p = 0; p < passes; p++)
			{
				if (ct.IsCancellationRequested)
				{
					break;
				}
				if (passes > 1)
				{
					int pass = p + 1;
					Dispatcher.BeginInvoke((Action)(() =>
					{
						if (_running)
						{
							_step.Text = string.Format(Inv, "Đo kỹ — lượt {0}/{1}…", pass, passes);
						}
					}));
				}
				GpuAiBenchResult gpuAiBenchResult = await Task.Run(() => AiHardware.RunGpuAiBench(target, progress, ct), ct);
				if (best == null)
				{
					best = gpuAiBenchResult;
				}
				else if (gpuAiBenchResult.HasValidMeasurement && (!best.HasValidMeasurement || PeakTops(gpuAiBenchResult) > PeakTops(best)))
				{
					best = gpuAiBenchResult;
				}
			}
			_running = false;
			if (!ct.IsCancellationRequested && best != null)
			{
				ShowResult(best);
				if (passes > 1)
				{
					_step.Text += string.Format(Inv, "  ·  Đo kỹ: {0} lượt, lấy lượt cao nhất", passes);
				}
			}
		}
		catch (OperationCanceledException)
		{
			_running = false;
		}
		catch (Exception ex2)
		{
			_running = false;
			Diag.Silent("GpuAiBench", ex2);
			_step.Text = "Không đo được: " + Diag.Reason(ex2);
		}
		finally
		{
			_running = false;
			_again.IsEnabled = true;
			_cmbGpu.IsEnabled = true;
			_deep.IsEnabled = true;
		}
	}

	private static double PeakTops(GpuAiBenchResult r)
	{
		if (r != null)
		{
			return Math.Max(r.Int8Tops, Math.Max(r.Fp16Tflops, r.Fp32Tflops));
		}
		return 0.0;
	}

	private void ShowResult(GpuAiBenchResult r)
	{
		_last = r;
		_bar.Visibility = Visibility.Collapsed;
		_step.Text = string.Format(Inv, "Hoàn tất kiểm tra AI của GPU trong {0:0.0} giây · lúc {1:HH:mm:ss}", r.Seconds, r.At);
		FillHero(r.Adapter, r);
		FillKpis(r);
		_list.Children.Clear();
		foreach (NpuCheck check in r.Checks)
		{
			_list.Children.Add(Row(check));
		}
		HelpLevel helpLevel = ((!r.HasValidMeasurement || r.SupportTier == GpuAiSupportTier.None) ? HelpLevel.Bad : ((r.SupportTier != GpuAiSupportTier.BasicShader) ? HelpLevel.Ok : HelpLevel.Warn));
		string name = helpLevel switch
		{
			HelpLevel.Warn => "WarnBgBrush", 
			HelpLevel.Bad => "ErrBgBrush", 
			_ => "OkBgBrush", 
		};
		string name2 = helpLevel switch
		{
			HelpLevel.Warn => "WarnBrush", 
			HelpLevel.Bad => "ErrBrush", 
			_ => "OkBrush", 
		};
		_verdict.SetResourceReference(Border.BackgroundProperty, name);
		_verdictTitle.SetResourceReference(TextBlock.ForegroundProperty, name2);
		if (!r.HasValidMeasurement)
		{
			_verdictTitle.Text = "✖  Không đo được thông lượng AI trên GPU này";
			_verdictText.Text = "GPU không phản hồi bài đo Compute Shader hoặc thiếu driver DirectX 11/12 chuẩn.";
		}
		else if (r.SupportTier == GpuAiSupportTier.DedicatedTensor)
		{
			_verdictTitle.Text = "✔  GPU HỖ TRỢ AI CHUYÊN DỤNG";
			_verdictText.Text = r.Checks.LastOrDefault()?.Detail ?? r.SupportDetail;
		}
		else if (r.SupportTier == GpuAiSupportTier.ShaderAccelerated)
		{
			_verdictTitle.Text = "✔  GPU HỖ TRỢ TĂNG TỐC AI QUA SHADER";
			_verdictText.Text = r.Checks.LastOrDefault()?.Detail ?? r.SupportDetail;
		}
		else
		{
			_verdictTitle.Text = "!  GPU KHÔNG CÓ NHÂN AI CHUYÊN DỤNG (HỖ TRỢ HẠN CHẾ)";
			_verdictText.Text = r.Checks.LastOrDefault()?.Detail ?? r.SupportDetail;
		}
		_verdict.Visibility = Visibility.Visible;
	}

	private static UIElement Row(NpuCheck c)
	{
		string text;
		string name;
		switch (c.State)
		{
		case NpuCheckState.Pass:
			text = "\ue73e";
			name = "OkBrush";
			break;
		case NpuCheckState.Warn:
			text = "\ue7ba";
			name = "WarnBrush";
			break;
		case NpuCheckState.Fail:
			text = "\ue711";
			name = "ErrBrush";
			break;
		case NpuCheckState.Skip:
			text = "\ue738";
			name = "TextMutedBrush";
			break;
		default:
			text = "\ue946";
			name = "AccentBrush";
			break;
		}
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = 15.0,
			Width = 22.0,
			Margin = new Thickness(0.0, 2.0, 8.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, name);
		TextBlock textBlock2 = new TextBlock
		{
			Text = c.Title,
			FontSize = 13.0,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		TextBlock textBlock3 = new TextBlock
		{
			Text = NpuTestResult.StateText(c.State),
			FontSize = 10.5,
			FontWeight = FontWeights.Bold,
			Margin = new Thickness(8.0, 2.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top
		};
		textBlock3.SetResourceReference(TextBlock.ForegroundProperty, name);
		TextBlock textBlock4 = new TextBlock
		{
			Text = c.Detail,
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
		};
		textBlock4.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		DockPanel dockPanel = new DockPanel();
		DockPanel.SetDock(textBlock3, Dock.Right);
		dockPanel.Children.Add(textBlock3);
		dockPanel.Children.Add(textBlock2);
		StackPanel stackPanel = new StackPanel
		{
			Children = { (UIElement)dockPanel }
		};
		if (c.Detail.Length > 0)
		{
			stackPanel.Children.Add(textBlock4);
		}
		UIElement uIElement = RemediationPanel.Build(c);
		if (uIElement != null)
		{
			stackPanel.Children.Add(uIElement);
		}
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 2.0)
		};
		DockPanel.SetDock(textBlock, Dock.Left);
		dockPanel2.Children.Add(textBlock);
		dockPanel2.Children.Add(stackPanel);
		Border border = new Border();
		border.Padding = new Thickness(10.0, 8.0, 10.0, 8.0);
		border.CornerRadius = new CornerRadius(8.0);
		border.Margin = new Thickness(0.0, 0.0, 0.0, 4.0);
		border.Child = dockPanel2;
		border.BorderThickness = new Thickness(1.0);
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		return border;
	}
}
