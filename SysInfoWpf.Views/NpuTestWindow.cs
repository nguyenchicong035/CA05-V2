using System;
using System.Globalization;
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

public sealed class NpuTestWindow : Window
{
	private static NpuTestWindow _open;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static readonly Color Purple = Color.FromRgb(109, 40, 217);

	private static readonly Color Indigo = Color.FromRgb(37, 99, 235);

	private static readonly Color Emerald = Color.FromRgb(16, 185, 129);

	private NpuDevice _npu;

	private int _refreshCount;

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
		FontSize = 14.0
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

	private readonly TextBlock _heroArch = new TextBlock
	{
		FontSize = 12.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
	};

	private readonly TextBlock _heroEngines = new TextBlock
	{
		FontSize = 11.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
	};

	private readonly TextBlock _heroTops = new TextBlock
	{
		FontSize = 26.0,
		FontWeight = FontWeights.Bold,
		HorizontalAlignment = HorizontalAlignment.Right
	};

	private readonly TextBlock _heroTopsEst = new TextBlock
	{
		FontSize = 10.5,
		HorizontalAlignment = HorizontalAlignment.Right,
		Visibility = Visibility.Collapsed
	};

	private readonly TextBlock _heroTopsUnit = new TextBlock
	{
		Text = "SỨC TÍNH AI (THEO CHIP)",
		FontSize = 10.5,
		HorizontalAlignment = HorizontalAlignment.Right
	};

	private readonly CheckBox _deep = new CheckBox
	{
		Content = "Đo kỹ (lâu hơn)",
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
		ToolTip = "Chạy phép đo 3 lượt rồi lấy lượt có độ trễ thấp/ổn nhất — khử nhiễu hệ thống, kết quả chính xác hơn nhưng lâu hơn."
	};

	private readonly Button _again = new Button
	{
		Padding = new Thickness(15.0, 6.0, 15.0, 6.0),
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
		Content = "↻ Kiểm tra & Đo lại"
	};

	private readonly Button _gpuBtn = new Button
	{
		Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
		Content = "⚡ Đo AI của GPU"
	};

	private readonly Button _close = new Button
	{
		Padding = new Thickness(15.0, 6.0, 15.0, 6.0),
		IsCancel = true,
		Content = "Đóng"
	};

	private CancellationTokenSource _cts;

	private NpuTestResult _last;

	private volatile bool _running;

	public static void ShowFor(Window owner, NpuDevice npu = null)
	{
		if (!ShopLicenseUi.EnsureAllowed(owner, "ai.npu_test"))
		{
			return;
		}
		if (_open != null)
		{
			_open._npu = npu ?? _open._npu;
			_open.Activate();
			_open.Start();
			return;
		}
		NpuTestWindow w = new NpuTestWindow(npu)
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

	private NpuTestWindow(NpuDevice npu)
	{
		_npu = npu;
		Title = "Kiểm tra tổng thể & Đo hiệu năng NPU";
		DialogSizing.ApplyDialog(this, 700.0, 820.0);
		ShowInTaskbar = false;
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(20.0, 0.0, 20.0, 10.0)
		};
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
		TextBlock textBlock = new TextBlock
		{
			Text = "Kiểm tra trực tiếp bằng lệnh phần cứng: PnP Device Manager → Driver hãng → DXCore / MCDM → DirectX 12 Compute Queue → Đo độ trễ Fence (µs) & Cấp phát bộ nhớ AI → DirectML & kiểu dữ liệu Tensor (INT8/FP16/INT4) → Bộ đếm tải NPU. NPU Intel không có DirectX 12: đo trực tiếp qua Intel Level Zero (driver gốc).",
			FontSize = 11.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock);
		_again.Click += (object s, RoutedEventArgs e) =>
		{
			Start();
		};
		_gpuBtn.Click += (object s, RoutedEventArgs e) =>
		{
			GpuAiBenchWindow.ShowFor(Owner ?? this);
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
		PrefBind.Check(_deep, "npu.deep");
		WrapPanel element = new WrapPanel
		{
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(20.0, 10.0, 20.0, 18.0),
			Children = 
			{
				(UIElement)_deep,
				(UIElement)_again,
				(UIElement)_gpuBtn,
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
		FluentShell.Apply(this, "\ue950", "Kiểm tra tổng thể & Đo hiệu năng NPU", "Chẩn đoán 12 bước phần cứng, đo độ trễ điều phối D3D12, bộ nhớ Tensor & DirectML", resizable: true);
		FillHero(null);
		FillKpis(null);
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
				(UIElement)_heroArch,
				(UIElement)_heroEngines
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
		stackPanel.Children.Add(_heroTopsEst);
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		_heroTopsEst.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		TextBlock[] array = new TextBlock[5] { _heroName, _heroArch, _heroEngines, _heroTops, _heroTopsUnit };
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

	private void FillHero(NpuTestResult r)
	{
		NpuDevice npuDevice = r?.Device ?? _npu;
		NpuArch npuArch = r?.Arch ?? ((npuDevice != null) ? NpuCatalog.Identify(NpuCatalog.ParsePci(npuDevice.DeviceId).Ven, NpuCatalog.ParsePci(npuDevice.DeviceId).Dev, npuDevice.Name) : null);
		_heroName.Text = ((npuDevice != null) ? npuDevice.Name : "Bộ xử lý AI chuyên dụng (NPU)");
		_heroArch.Text = ((npuArch != null) ? (npuArch.Vendor + " · " + npuArch.Generation + (npuArch.CopilotPlus ? " · Đạt chuẩn Copilot+ PC (≥ 40 TOPS)" : " · Tăng tốc AI cục bộ tiết kiệm điện")) : "Đang nhận diện phần cứng NPU...");
		_heroEngines.Text = ((npuArch != null && npuArch.Engines.Length > 0) ? ("Nhân xử lý: " + npuArch.Engines + "  ·  Chuẩn dữ liệu: " + npuArch.Precision) : "");
		_heroTops.Text = ((npuArch != null && npuArch.TopsText.Length > 0) ? npuArch.TopsText : "NPU");
		_heroTopsUnit.Visibility = ((npuArch == null || npuArch.TopsText.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
		_heroTopsEst.Text = Ui.EstimateTagText;
		_heroTopsEst.Visibility = ((!MeasuredText.IsEstimateMarker(_heroTops.Text)) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void FillKpis(NpuTestResult r)
	{
		_kpis.Children.Clear();
		bool flag = r?.MeasuredViaLevelZero ?? false;
		string val = ((r != null && r.DispatchLatencyUs > 0.0) ? (((flag && r.LatencyMedianUs > 0.0) ? r.LatencyMedianUs : r.DispatchLatencyUs).ToString("0.0", Inv) + " µs") : "—");
		string sub = ((r != null && r.CommandRateOps > 0.0) ? (string.Format(Inv, "{0:N0} lệnh/giây", r.CommandRateOps) + (flag ? " · trung vị Level Zero" : "")) : "Độ trễ hàng lệnh D3D12");
		string val2 = ((r != null && r.MemoryAllocMb > 0.0) ? (r.MemoryAllocMb.ToString("0", Inv) + " MB OK") : "—");
		string sub2;
		if (r != null && r.MemoryBandwidthGbs > 0.0)
		{
			sub2 = string.Format(Inv, "DMA: {0:0.0} GB/s", r.MemoryBandwidthGbs);
		}
		else
		{
			sub2 = ((r != null && r.Adapter != null) ? ("RAM chia sẻ tối đa " + NpuCatalog.Bytes(r.Adapter.SharedSystemMemory)) : "Cấp phát bộ đệm Tensor");
		}
		string val3;
		if (r != null && r.SupportedDataTypes.Length > 0)
		{
			val3 = r.SupportedDataTypes;
		}
		else
		{
			val3 = ((r?.Arch != null && r.Arch.Precision.Length > 0) ? r.Arch.Precision : "—");
		}
		string sub3 = ((r != null && r.DmlFeatureLevel.Length > 0) ? ("DirectML FL " + r.DmlFeatureLevel) : "Kiểu dữ liệu Tensor hỗ trợ");
		string val4 = ((r != null && r.DeviceInitMs > 0.0) ? (r.DeviceInitMs.ToString("0.0", Inv) + " ms") : "—");
		string sub4;
		if (r != null && r.PeakLoadPercent.HasValue)
		{
			sub4 = "Tải NPU: " + Math.Round(r.PeakLoadPercent.Value).ToString(Inv) + " %";
		}
		else
		{
			sub4 = (flag ? "Khởi tạo Level Zero" : "Khởi tạo D3D12 & Tải NPU");
		}
		_kpis.Children.Add(KpiTile("ĐỘ TRỄ ĐIỀU PHỐI", val, sub, accent: true));
		_kpis.Children.Add(KpiTile(flag ? "BỘ NHỚ AI LEVEL ZERO" : "BỘ NHỚ AI D3D12", val2, sub2, accent: false));
		_kpis.Children.Add(KpiTile("KIỂU DỮ LIỆU TENSOR", val3, sub3, accent: false));
		_kpis.Children.Add(KpiTile("MỞ THIẾT BỊ & TẢI", val4, sub4, accent: false));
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
			FontSize = 15.0,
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
		if (!ShopLicenseUi.EnsureAllowed(this, "ai.npu_test"))
		{
			return;
		}
		_cts?.Cancel();
		_cts = new CancellationTokenSource();
		CancellationToken ct = _cts.Token;
		_running = true;
		_again.IsEnabled = false;
		_deep.IsEnabled = false;
		_verdict.Visibility = Visibility.Collapsed;
		_bar.Visibility = Visibility.Visible;
		_bar.Value = 0.0;
		_list.Children.Clear();
		bool valueOrDefault = _deep.IsChecked == true;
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
			bool flag = _refreshCount++ > 0;
			if (flag)
			{
				AiHardware.InvalidateNpuCache();
			}
			NpuDevice npu = (flag ? null : _npu);
			int passes = ((!valueOrDefault) ? 1 : 3);
			NpuTestResult best = null;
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
				NpuTestResult npuTestResult = await Task.Run(() => AiHardware.RunNpuSelfTest(npu, progress, ct), ct);
				if (best == null)
				{
					best = npuTestResult;
				}
				else if (npuTestResult.DispatchLatencyUs > 0.0 && (best.DispatchLatencyUs <= 0.0 || npuTestResult.DispatchLatencyUs < best.DispatchLatencyUs))
				{
					best = npuTestResult;
				}
			}
			_running = false;
			if (!ct.IsCancellationRequested && best != null)
			{
				ShowResult(best);
				if (passes > 1)
				{
					_step.Text += string.Format(Inv, "  ·  Đo kỹ: {0} lượt, lấy lượt ổn nhất", passes);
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
			Diag.Silent("NpuTest", ex2);
			_step.Text = "Không kiểm tra được: " + Diag.Reason(ex2);
		}
		finally
		{
			_running = false;
			_again.IsEnabled = true;
			_deep.IsEnabled = true;
		}
	}

	private void ShowResult(NpuTestResult r)
	{
		_last = r;
		_bar.Visibility = Visibility.Collapsed;
		_step.Text = "Hoàn tất 12 hạng mục kiểm tra trong " + r.Seconds.ToString("0.0", Inv) + " giây · lúc " + r.At.ToString("HH:mm:ss", Inv);
		FillHero(r);
		FillKpis(r);
		_list.Children.Clear();
		foreach (NpuCheck check in r.Checks)
		{
			_list.Children.Add(Row(check));
		}
		(HelpLevel Level, string Title, string Text) tuple = LevelZeroLogic.Summarize(r.Checks);
		HelpLevel item = tuple.Level;
		string item2 = tuple.Title;
		string item3 = tuple.Text;
		string name = item switch
		{
			HelpLevel.Warn => "WarnBgBrush", 
			HelpLevel.Ok => "OkBgBrush", 
			_ => "ErrBgBrush", 
		};
		string name2 = item switch
		{
			HelpLevel.Warn => "WarnBrush", 
			HelpLevel.Ok => "OkBrush", 
			_ => "ErrBrush", 
		};
		_verdict.SetResourceReference(Border.BackgroundProperty, name);
		_verdictTitle.SetResourceReference(TextBlock.ForegroundProperty, name2);
		_verdictTitle.Text = item switch
		{
			HelpLevel.Warn => "!  ", 
			HelpLevel.Ok => "✔  ", 
			_ => "✖  ", 
		} + item2;
		_verdictText.Text = item3;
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
