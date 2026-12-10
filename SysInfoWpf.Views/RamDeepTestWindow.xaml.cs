using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.ViewModels;

namespace SysInfoWpf.Views;

public partial class RamDeepTestWindow : Window, IComponentConnector
{
	private static RamDeepTestWindow _open;

	private readonly RamDeepTestViewModel _vm = new RamDeepTestViewModel();

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private CancellationTokenSource _cts;

	private ManualResetEventSlim _pause;

	private DispatcherTimer _poll;

	private bool _running;

	private string _lastPreset = "standard";

	private string _lastReportPath = "";

	private string _ramType = "";

	private string _memSpec = "";

	private readonly List<Border> _cells = new List<Border>();

	private DispatcherTimer _memTimer;

	private RamTurboEngine.Options _customOpt;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public RamDeepTestWindow()
	{
		InitializeComponent();
		DialogSizing.ClampMaxSize(this);
		DataContext = _vm;
		PrefBind.ComboTag(CmbCustomTime, "ramdeep.time");
		PrefBind.ComboTag(CmbCustomDepth, "ramdeep.depth");
		Loaded += (object _, RoutedEventArgs __) =>
		{
			try
			{
				_vm.RefreshSystemInfo();
			}
			catch (Exception ex)
			{
				Diag.Silent("RamDeep.Refresh", ex);
			}
			UpdateMachineLine();
			SetRing(0.0);
			(string, double, string) tuple = RamProfile();
			string value = string.Join(" · ", RamTurboEngine.DefaultTests.Select(RamTurboEngine.TestNameUi));
			TxtTestsLine.Text = L($"Bài test phù hợp: {tuple.Item1} — {tuple.Item3}\nMỗi chu kỳ: {value}.", $"Recommended profile: {tuple.Item1} — {tuple.Item3}\nPer pass: {value}.");
			UpdateMemoryPanel();
			_memTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(1000L)
			};
			_memTimer.Tick += (object? s, EventArgs e) =>
			{
				if (!_running)
				{
					UpdateMemoryPanel();
				}
			};
			_memTimer.Start();
		};
		Closing += (object? _, CancelEventArgs e) =>
		{
			if (_running)
			{
				if (AppDialog.Show(this, "Đang test RAM. Dừng và đóng cửa sổ?", "RAM chuyên sâu", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
				{
					e.Cancel = true;
					return;
				}
				StopTurbo();
			}
			try
			{
				_memTimer?.Stop();
				_memTimer = null;
			}
			catch
			{
			}
			if (_open == this)
			{
				_open = null;
			}
		};
	}

	public static void ShowFor(Window owner, string sessionId = null)
	{
		if (!ShopLicenseUi.EnsureAllowed(owner, "ram.deep"))
		{
			return;
		}
		if (_open != null)
		{
			_open.Activate();
			if (!string.IsNullOrWhiteSpace(sessionId))
			{
				_open._vm.LoadSession(sessionId);
			}
			return;
		}
		RamDeepTestWindow ramDeepTestWindow = (_open = new RamDeepTestWindow
		{
			Owner = owner
		});
		if (!string.IsNullOrWhiteSpace(sessionId))
		{
			ramDeepTestWindow._vm.LoadSession(sessionId);
		}
		ramDeepTestWindow.Show();
	}

	private void UpdateMachineLine()
	{
		long item = RamTurboEngine.GetSystemMemory().Installed;
		long b = item;
		string text = "";
		string text2 = "";
		string text3 = "";
		try
		{
			RamSmBios.RamSystemInfo ramSystemInfo = RamSmBiosWindows.ReadSystemInfo();
			if (ramSystemInfo != null)
			{
				if (ramSystemInfo.TotalBytes > 0)
				{
					b = ramSystemInfo.TotalBytes;
				}
				int num = 0;
				foreach (RamSmBios.RamModuleInfo module in ramSystemInfo.Modules)
				{
					if (module.CapacityBytes > 0)
					{
						num++;
					}
				}
				if (num > 0)
				{
					text = L($" · {num} thanh", (num == 1) ? " · 1 module" : $" · {num} modules");
				}
				string text4 = ramSystemInfo.TypeDisplay();
				if (text4.Length > 0)
				{
					text2 = " · " + text4;
					_ramType = text4;
				}
				string text5 = ramSystemInfo.FormClass();
				if (text5.Length > 0)
				{
					text3 = " · " + text5;
				}
				int num2 = 0;
				int num3 = 0;
				int num4 = 0;
				foreach (RamSmBios.RamModuleInfo module2 in ramSystemInfo.Modules)
				{
					num4++;
					if (module2.CapacityBytes > 0)
					{
						num3++;
					}
					if (module2.SpeedMTs > num2)
					{
						num2 = module2.SpeedMTs;
					}
				}
				string text6 = (LanguageManager.IsEnglish ? " slots" : " khe");
				_memSpec = Gb(b) + ((text4.Length > 0) ? (" " + text4) : "") + ((num2 > 0) ? (" · " + num2.ToString(Inv) + " MT/s") : "") + ((num4 > 0) ? (" · " + num3.ToString(Inv) + "/" + num4.ToString(Inv) + text6) : "");
			}
		}
		catch
		{
		}
		TxtMachine.Text = "RAM " + Gb(b) + text + text2 + text3 + " · " + Environment.ProcessorCount + " luồng CPU";
		if (_memSpec.Length > 0)
		{
			TxtMemSpec.Text = _memSpec;
		}
		TxtEngineChip.Text = "Engine Turbo · " + Environment.ProcessorCount + " luồng" + (Avx2.IsSupported ? " · AVX2" : "") + (Sse2.X64.IsSupported ? " · non-temporal" : "");
	}

	private static string Gb(long b)
	{
		if (b > 0)
		{
			return (long)Math.Round((double)b / 1073741824.0) + " GB";
		}
		return "?";
	}

	private void Preset_Click(object sender, RoutedEventArgs e)
	{
		string text = ((sender as FrameworkElement)?.Tag as string) ?? "standard";
		if ((!(text == "deep") && !(text == "endless")) || AppDialog.Show(this, "\ud83d\udd34 NGUY HIỂM — mức Cực sâu / Qua đêm ép RAM & CPU rất nặng, máy RẤT NÓNG và chạy lâu.\n\nBài test này chỉ để THAM KHẢO, KHÔNG cần và KHÔNG nên chạy thường xuyên.\n\nTrước khi chạy:\n• Bắt buộc CẮM SẠC.\n• Đặt máy nơi THOÁNG KHÍ, không che quạt / khe tản nhiệt.\n\nChạy nóng kéo dài có thể làm GIẢM TUỔI THỌ linh kiện.\n\nVẫn tiếp tục chạy mức này?", L("Cảnh báo — " + PresetName(text), "Warning — " + PresetName(text)), MessageBoxButton.YesNo, MessageBoxImage.Exclamation, MessageBoxResult.No) == MessageBoxResult.Yes)
		{
			StartTurbo(text);
		}
	}

	private void BtnRerun_Click(object sender, RoutedEventArgs e)
	{
		StartTurbo(_lastPreset);
	}

	private void BtnCustom_Click(object sender, RoutedEventArgs e)
	{
		if (!_running)
		{
			CustomOverlay.Visibility = Visibility.Visible;
		}
	}

	private void CustomOverlay_Close(object sender, RoutedEventArgs e)
	{
		CustomOverlay.Visibility = Visibility.Collapsed;
	}

	private void CustomOverlay_BackdropDown(object sender, MouseButtonEventArgs e)
	{
		CustomOverlay.Visibility = Visibility.Collapsed;
	}

	private void BtnCustomStart_Click(object sender, RoutedEventArgs e)
	{
		int num = ((CmbCustomTime.SelectedItem is ComboBoxItem comboBoxItem && int.TryParse(comboBoxItem.Tag as string, NumberStyles.Integer, Inv, out var result)) ? result : 300);
		string text = ((CmbCustomDepth.SelectedItem as ComboBoxItem)?.Tag as string) ?? "normal";
		RamTurboEngine.Options options = new RamTurboEngine.Options
		{
			TimeBudgetSeconds = num
		};
		if (num == 0)
		{
			options.MinCycles = 0;
			options.MaxCycles = 0;
		}
		if (!(text == "light"))
		{
			if (text == "hard")
			{
				options.MinCycles = ((num != 0) ? 2 : 0);
				options.BitFadeSeconds = 30;
			}
			else
			{
				options.MinCycles = ((num != 0) ? 1 : 0);
				options.BitFadeSeconds = 20;
			}
		}
		else
		{
			options.MinCycles = Math.Max(1, options.MinCycles);
			options.BitFadeSeconds = 0;
		}
		_customOpt = options;
		CustomOverlay.Visibility = Visibility.Collapsed;
		StartTurbo("custom");
	}

	private static RamTurboEngine.Options OptionsFor(string id)
	{
		RamTurboEngine.Options options = new RamTurboEngine.Options();
		switch (id)
		{
		case "quick":
			options.TimeBudgetSeconds = 60;
			options.MinCycles = 1;
			options.BitFadeSeconds = 0;
			break;
		case "deep":
			options.TimeBudgetSeconds = 7200;
			options.MinCycles = 2;
			options.BitFadeSeconds = 90;
			break;
		case "endless":
			options.TimeBudgetSeconds = 0;
			options.MinCycles = 0;
			options.MaxCycles = 0;
			options.BitFadeSeconds = 60;
			break;
		default:
			options.TimeBudgetSeconds = 300;
			options.MinCycles = 1;
			options.BitFadeSeconds = 20;
			break;
		}
		return options;
	}

	private static string PresetName(string id)
	{
		return id switch
		{
			"quick" => L("Nhanh", "Quick"), 
			"deep" => L("Cực sâu", "Extreme"), 
			"custom" => L("Tùy chọn", "Custom"), 
			"endless" => L("Qua đêm", "Overnight"), 
			_ => L("Tiêu chuẩn", "Standard"), 
		};
	}

	private (string name, double bitFadeMul, string note) RamProfile()
	{
		string text = (_ramType ?? "").ToUpperInvariant();
		if (text.Length == 0)
		{
			return (name: "Auto", bitFadeMul: 1.0, note: L("Loại RAM không xác định — dùng bộ test tổng quát (phù hợp mọi loại).", "Unknown RAM type — using general test suite (compatible with all memory types)."));
		}
		if (text.StartsWith("DDR5") || text.StartsWith("LPDDR5") || text.StartsWith("DDR6") || text.StartsWith("LPDDR6"))
		{
			return (name: _ramType, bitFadeMul: 1.5, note: L("RAM tốc độ cao (" + _ramType + ") — kéo dài kiểm tra giữ dữ liệu (bit-fade) do mật độ cao / ECC trên die dễ che lỗi yếu.", "High-speed RAM (" + _ramType + ") — extended data retention (bit-fade) check because high density / on-die ECC can mask weak errors."));
		}
		if (text.StartsWith("DDR4") || text.StartsWith("LPDDR4") || text.StartsWith("DDR3") || text.StartsWith("LPDDR3"))
		{
			return (name: _ramType, bitFadeMul: 1.0, note: L("Bộ test chuẩn cho " + _ramType + ".", "Standard test suite for " + _ramType + "."));
		}
		return (name: _ramType, bitFadeMul: 1.0, note: L("Bộ test tổng quát cho " + _ramType + ".", "General test suite for " + _ramType + "."));
	}

	private async void StartTurbo(string presetId)
	{
		if (_running || !ShopLicenseUi.EnsureAllowed(this, "ram.deep"))
		{
			return;
		}
		_running = true;
		_lastPreset = presetId;
		RamTurboEngine.Options opt = ((presetId == "custom") ? (_customOpt ?? OptionsFor("standard")) : OptionsFor(presetId));
		(string, double, string) tuple = RamProfile();
		if (opt.BitFadeSeconds > 0)
		{
			opt.BitFadeSeconds = (int)Math.Round((double)opt.BitFadeSeconds * tuple.Item2);
		}
		_cts = new CancellationTokenSource();
		_pause = new ManualResetEventSlim(initialState: true);
		opt.Cancellation = _cts.Token;
		opt.Pause = _pause;
		PnlPresets.IsEnabled = false;
		PnlVerdict.Visibility = Visibility.Collapsed;
		BtnPause.IsEnabled = true;
		BtnPause.Content = "⏸ Tạm dừng";
		BtnStop.IsEnabled = true;
		TxtTitle.Text = "Đang chuẩn bị bộ nhớ (khóa RAM)…";
		TxtCurrent.Text = L($"Mức {PresetName(presetId)} · Bài test: {tuple.Item1} · Máy có thể chậm trong lúc test.", $"Level {PresetName(presetId)} · Test: {tuple.Item1} · The PC may be slow during the test.");
		TxtErrors.Text = "0";
		TxtErrors.SetResourceReference(TextBlock.ForegroundProperty, "OkBrush");
		_cells.Clear();
		MapCells.Items.Clear();
		_poll = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(250L)
		};
		_poll.Tick += (object? s, EventArgs e) =>
		{
			Poll();
		};
		_poll.Start();
		DateTime started = DateTime.UtcNow;
		RamTurboEngine.Result result = null;
		try
		{
			result = await Task.Run(() => RamTurboEngine.Run(opt));
		}
		catch (Exception ex)
		{
			result = new RamTurboEngine.Result
			{
				State = "Failed",
				FailureReason = ex.Message
			};
		}
		finally
		{
			_poll?.Stop();
			_poll = null;
			_running = false;
			PnlPresets.IsEnabled = true;
			BtnPause.IsEnabled = false;
			BtnStop.IsEnabled = false;
		}
		Poll();
		if (result != null && result.AvgThroughputGBs > 0.0)
		{
			TxtSpeed.Text = result.AvgThroughputGBs.ToString("0.0", Inv) + " GB/s (TB)";
		}
		ShowVerdict(result, presetId, started);
	}

	private void Poll()
	{
		RamTurboEngine.Snapshot snapshot = RamTurboEngine.GetSnapshot();
		if (snapshot != null)
		{
			SetRing(snapshot.Percent);
			TxtPercent.Text = snapshot.Percent.ToString("0", Inv) + "%";
			TextBlock txtCycle = TxtCycle;
			string text;
			if (snapshot.Cycle > 0)
			{
				text = "chu kỳ " + snapshot.Cycle;
			}
			else
			{
				text = ((snapshot.State == "Allocating") ? "cấp phát…" : "sẵn sàng");
			}
			txtCycle.Text = text;
			if (snapshot.State == "Running" || snapshot.State == "Paused")
			{
				TxtTitle.Text = ((snapshot.State == "Paused") ? "⏸ Tạm dừng · " : "") + snapshot.CurrentTest;
				TxtCurrent.Text = "Thuật toán " + snapshot.TestIndex + "/" + snapshot.TestsPerCycle + " · chu kỳ " + snapshot.Cycle + " · " + snapshot.CyclePercent.ToString("0", Inv) + "% chu kỳ · " + snapshot.Workers + " luồng CPU";
			}
			TxtErrors.Text = snapshot.Errors.ToString("N0", Inv);
			if (snapshot.Errors > 0)
			{
				TxtErrors.SetResourceReference(TextBlock.ForegroundProperty, "ErrBrush");
			}
			TxtSpeed.Text = ((snapshot.ThroughputGBs > 0.0) ? (snapshot.ThroughputGBs.ToString("0.0", Inv) + " GB/s") : "—");
			TxtElapsed.Text = Fmt(snapshot.ElapsedSeconds);
			TextBlock txtEta = TxtEta;
			string text2;
			if (snapshot.EtaSeconds.HasValue)
			{
				text2 = Fmt(snapshot.EtaSeconds.Value);
			}
			else
			{
				text2 = ((_lastPreset == "endless" && _running) ? "∞" : "—");
			}
			txtEta.Text = text2;
			UpdateCells(snapshot);
			UpdateMemoryPanel();
		}
	}

	private static string MemGb(ulong b)
	{
		return ((double)b / 1073741824.0).ToString("0.0", Inv) + " GB";
	}

	private static string MemAuto(ulong b)
	{
		if (b < 1073741824)
		{
			return ((double)b / 1048576.0).ToString("0", Inv) + " MB";
		}
		return MemGb(b);
	}

	private void UpdateMemoryPanel()
	{
		Native.MEMORYSTATUSEX m = new Native.MEMORYSTATUSEX
		{
			dwLength = (uint)Marshal.SizeOf<Native.MEMORYSTATUSEX>()
		};
		if (Native.GlobalMemoryStatusEx(ref m))
		{
			RamPctChart.Add("RAM", m.dwMemoryLoad, out var _);
			RamPctChart.InvalidateVisual();
			RunRamPct.Text = "— " + m.dwMemoryLoad.ToString(Inv) + "%";
			ulong b = ((m.ullTotalPhys > m.ullAvailPhys) ? (m.ullTotalPhys - m.ullAvailPhys) : 0);
			TxtMemInUse.Text = MemGb(b) + "  (" + m.dwMemoryLoad.ToString(Inv) + "%)";
			TxtMemAvail.Text = MemGb(m.ullAvailPhys);
			Native.PERFORMANCE_INFORMATION pi = new Native.PERFORMANCE_INFORMATION
			{
				cb = (uint)Marshal.SizeOf<Native.PERFORMANCE_INFORMATION>()
			};
			if (Native.GetPerformanceInfo(ref pi, pi.cb))
			{
				ulong num = pi.PageSize;
				TxtMemCommit.Text = MemGb(pi.CommitTotal * num) + " / " + MemGb(pi.CommitLimit * num);
				TxtMemCached.Text = MemAuto(pi.SystemCache * num);
				TxtMemPaged.Text = MemAuto(pi.KernelPaged * num);
				TxtMemNonPaged.Text = MemAuto(pi.KernelNonpaged * num);
			}
		}
	}

	private void UpdateCells(RamTurboEngine.Snapshot sn)
	{
		int workers = sn.Workers;
		if (workers <= 0)
		{
			return;
		}
		if (_cells.Count != workers)
		{
			_cells.Clear();
			MapCells.Items.Clear();
			long b = sn.TestedBytes / workers;
			for (int i = 0; i < workers; i++)
			{
				Border border = new Border
				{
					Width = 46.0,
					Height = 30.0,
					CornerRadius = new CornerRadius(6.0),
					Margin = new Thickness(0.0, 0.0, 5.0, 5.0),
					BorderThickness = new Thickness(1.0),
					ClipToBounds = true,
					ToolTip = "Luồng " + i + " · vùng " + Gb(b)
				};
				border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
				border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
				Grid grid = new Grid();
				Border element = new Border
				{
					HorizontalAlignment = HorizontalAlignment.Left,
					Width = 0.0,
					Background = new SolidColorBrush(Color.FromArgb(153, 34, 197, 94))
				};
				grid.Children.Add(element);
				grid.Children.Add(new TextBlock
				{
					Text = i.ToString(Inv),
					FontSize = 10.5,
					FontWeight = FontWeights.SemiBold,
					HorizontalAlignment = HorizontalAlignment.Center,
					VerticalAlignment = VerticalAlignment.Center
				});
				border.Child = grid;
				_cells.Add(border);
				MapCells.Items.Add(border);
			}
			TxtMapTitle.Text = "BẢN ĐỒ VÙNG RAM ĐANG TEST · " + workers + " ô = " + workers + " luồng CPU, mỗi ô ~" + Gb(b) + " (đỏ = có lỗi)";
		}
		for (int j = 0; j < workers && j < sn.WorkerProgress.Length; j++)
		{
			Border border2 = (Border)((Grid)_cells[j].Child).Children[0];
			border2.Width = Math.Max(0.0, 44.0 * sn.WorkerProgress[j]);
			border2.Background = (sn.WorkerHasError[j] ? new SolidColorBrush(Color.FromArgb(204, 239, 68, 68)) : new SolidColorBrush(Color.FromArgb(153, 34, 197, 94)));
			if (sn.WorkerHasError[j])
			{
				_cells[j].SetResourceReference(Border.BorderBrushProperty, "ErrBrush");
			}
		}
	}

	private static string Fmt(double sec)
	{
		TimeSpan timeSpan = TimeSpan.FromSeconds(Math.Max(0.0, sec));
		if (!(timeSpan.TotalHours >= 1.0))
		{
			return timeSpan.Minutes.ToString("00") + ":" + timeSpan.Seconds.ToString("00");
		}
		return ((int)timeSpan.TotalHours).ToString("0") + ":" + timeSpan.Minutes.ToString("00") + ":" + timeSpan.Seconds.ToString("00");
	}

	private void SetRing(double percent)
	{
		double num = Math.Max(0.0, Math.Min(99.999, percent)) / 100.0;
		double num2 = 47.5;
		double num3 = 52.0;
		double num4 = 52.0;
		double num5 = num * 2.0 * Math.PI;
		Point startPoint = new Point(num3, num4 - num2);
		Point point = new Point(num3 + num2 * Math.Sin(num5), num4 - num2 * Math.Cos(num5));
		PathFigure pathFigure = new PathFigure
		{
			StartPoint = startPoint,
			IsClosed = false
		};
		pathFigure.Segments.Add(new ArcSegment(point, new Size(num2, num2), 0.0, num > 0.5, SweepDirection.Clockwise, isStroked: true));
		RingArc.Data = ((num <= 0.0) ? null : new PathGeometry(new PathFigure[1] { pathFigure }));
	}

	private void ShowVerdict(RamTurboEngine.Result res, string presetId, DateTime startedUtc)
	{
		if (res == null)
		{
			return;
		}
		try
		{
			_lastReportPath = _vm.SaveTurboResult(res, "turbo-" + presetId, startedUtc);
		}
		catch (Exception ex)
		{
			Diag.Silent("RamDeep.SaveTurbo", ex);
		}
		PnlVerdict.Visibility = Visibility.Visible;
		string text;
		string name;
		switch (res.State)
		{
		case "NoErrors":
			text = "✓ Không phát hiện lỗi RAM — " + res.CompletedCycles + " chu kỳ, " + Gb(res.TestedBytes);
			name = "OkBrush";
			break;
		case "Errors":
			text = "✗ PHÁT HIỆN " + res.Errors.ToString("N0", Inv) + " LỖI RAM";
			name = "ErrBrush";
			break;
		case "Cancelled":
			text = ((res.CompletedCycles <= 0) ? "■ Đã dừng — chưa xong chu kỳ nào, chưa đủ để kết luận" : ("■ Đã dừng sớm — " + res.CompletedCycles + " chu kỳ trọn, " + res.Errors.ToString("N0", Inv) + " lỗi (chưa chạy hết mức đã chọn)"));
			name = "WarnBrush";
			break;
		default:
			text = "Không chạy được test: " + res.FailureReason;
			name = "WarnBrush";
			break;
		}
		TxtVerdict.Text = text;
		TxtVerdict.SetResourceReference(TextBlock.ForegroundProperty, name);
		PnlVerdict.SetResourceReference(Border.BorderBrushProperty, name);
		StringBuilder stringBuilder = new StringBuilder();
		string value = res.AvgThroughputGBs.ToString("0.0", Inv);
		string value2 = LanguageManager.Translate(res.Backend ?? "");
		stringBuilder.AppendLine(L($"Mức {PresetName(presetId)} · {Fmt(res.ElapsedSeconds)} · {res.Workers} luồng · TB {value} GB/s · {value2}" + (res.Locked ? " · đã khóa trong RAM" : " · không khóa được (có thể bị đẩy ra pagefile)"), $"Level {PresetName(presetId)} · {Fmt(res.ElapsedSeconds)} · {res.Workers} threads · avg {value} GB/s · {value2}" + (res.Locked ? " · locked in physical RAM" : " · not locked (may be paged out to pagefile)")));
		if (res.Errors > 0)
		{
			stringBuilder.AppendLine("Bit lệch: " + string.Join(", ", from k in res.ErrorsByBit.OrderByDescending((KeyValuePair<int, long> k) => k.Value).Take(8)
				select "bit " + k.Key + " (" + k.Value + ")"));
			stringBuilder.AppendLine("Theo luồng / vùng: " + string.Join(", ", from k in res.ErrorsByWorker.OrderByDescending((KeyValuePair<int, long> k) => k.Value).Take(8)
				select "#" + k.Key + " (" + k.Value + ")"));
			stringBuilder.AppendLine("Theo thuật toán: " + string.Join(", ", from k in res.ErrorsByTest
				orderby k.Value descending
				select k.Key + " (" + k.Value + ")"));
			StringBuilder stringBuilder2 = stringBuilder;
			string value3;
			if (res.ErrorsByBit.Count == 1)
			{
				value3 = "→ Lỗi dồn vào 1 bit cố định: thường là 1 chip / chân dữ liệu hỏng — thử từng thanh để tìm thanh lỗi.";
			}
			else
			{
				value3 = ((res.ErrorsByWorker.Count == 1) ? "→ Lỗi gom ở 1 vùng: thường do 1 thanh RAM / 1 rank — thử từng thanh." : "→ Lỗi rải nhiều bit / nhiều vùng: hay gặp khi XMP/EXPO / ép xung không ổn định hoặc nhiệt cao — thử tắt XMP/EXPO rồi chạy lại.");
			}
			stringBuilder2.AppendLine(value3);
		}
		else if (res.State == "NoErrors")
		{
			stringBuilder.AppendLine("Không có lỗi trong " + res.CompletedCycles + " chu kỳ × " + ((res.TestsPerCycle > 0) ? res.TestsPerCycle : RamTurboEngine.DefaultTests.Length) + " thuật toán. Muốn chắc hơn khi nghi ngờ lỗi chập chờn: chạy mức Cực sâu hoặc Qua đêm.");
		}
		stringBuilder.Append("Kết quả đã lưu vào lịch sử (mục bên dưới).");
		TxtVerdictDetail.Text = stringBuilder.ToString();
		TxtTitle.Text = text;
		TxtCurrent.Text = res.Timeline.LastOrDefault() ?? "";
	}

	private void BtnOpenReport_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			if (string.IsNullOrEmpty(_lastReportPath) || !File.Exists(_lastReportPath))
			{
				AppDialog.Show(this, "Chưa có báo cáo.", "RAM chuyên sâu");
			}
			else if (!ShellLaunch.Open(_lastReportPath))
			{
				AppDialog.Show(this, "Không mở được báo cáo: " + _lastReportPath, "RAM chuyên sâu");
			}
		}
		catch (Exception ex)
		{
			AppDialog.Show(this, L("Không mở được báo cáo: ", "Could not open the report: ") + Diag.UserReason(ex), "RAM chuyên sâu");
		}
	}

	private void BtnPause_Click(object sender, RoutedEventArgs e)
	{
		if (_running && _pause != null)
		{
			if (_pause.IsSet)
			{
				_pause.Reset();
				BtnPause.Content = "▶ Tiếp tục";
			}
			else
			{
				_pause.Set();
				BtnPause.Content = "⏸ Tạm dừng";
			}
		}
	}

	private void BtnStop_Click(object sender, RoutedEventArgs e)
	{
		StopTurbo();
	}

	private void StopTurbo()
	{
		try
		{
			_pause?.Set();
			_cts?.Cancel();
			RamTurboEngine.RequestStop();
		}
		catch
		{
		}
		TxtTitle.Text = "Đang dừng…";
	}

	private void BtnPreflight_Click(object sender, RoutedEventArgs e)
	{
		_vm.RunPreflight();
	}

	private void BtnPrepareUsb_Click(object sender, RoutedEventArgs e)
	{
		_vm.PrepareUsb();
	}

	private void BtnReboot_Click(object sender, RoutedEventArgs e)
	{
		_vm.RequestReboot();
	}

	private void BtnImport_Click(object sender, RoutedEventArgs e)
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = "Nhập báo cáo RAM Deep",
			Filter = "Báo cáo JSON (*.report.json)|*.report.json|Tất cả (*.*)|*.*"
		};
		if (openFileDialog.ShowDialog(this) == true)
		{
			_vm.ImportReport(openFileDialog.FileName);
		}
	}

	private void Window_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Escape)
		{
			if (CustomOverlay.Visibility == Visibility.Visible)
			{
				CustomOverlay.Visibility = Visibility.Collapsed;
			}
			else if (_running)
			{
				StopTurbo();
			}
			else
			{
				Close();
			}
			e.Handled = true;
		}
		else
		{
			if (_running || e.OriginalSource is TextBox)
			{
				return;
			}
			if (e.Key == Key.D3 || e.Key == Key.NumPad3)
			{
				CustomOverlay.Visibility = Visibility.Visible;
				e.Handled = true;
				return;
			}
			string text;
			if (e.Key == Key.D1 || e.Key == Key.NumPad1)
			{
				text = "quick";
			}
			else if (e.Key == Key.D2 || e.Key == Key.NumPad2)
			{
				text = "standard";
			}
			else
			{
				text = ((e.Key == Key.D4 || e.Key == Key.NumPad4) ? "endless" : null);
			}
			if (text != null)
			{
				StartTurbo(text);
				e.Handled = true;
			}
		}
	}

}
