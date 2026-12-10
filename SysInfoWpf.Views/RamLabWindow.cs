using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.Prefs;

namespace SysInfoWpf.Views;

public sealed class RamLabWindow : Window
{
	private const int WalkWindowWords = 4194304;

	private const int MaxLoggedErrors = 20;

	private readonly ComboBox _cmbSize = new ComboBox
	{
		Width = 110.0,
		Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
	};

	private readonly List<(CheckBox Box, string Key)> _tests = new List<(CheckBox, string)>();

	private readonly Button _btnStart = new Button
	{
		Content = "▶ Bắt đầu",
		Padding = new Thickness(16.0, 5.0, 16.0, 5.0),
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
	};

	private readonly Button _btnStop = new Button
	{
		Content = "■ Dừng",
		Padding = new Thickness(16.0, 5.0, 16.0, 5.0),
		IsEnabled = false
	};

	private readonly ProgressBar _bar = new ProgressBar
	{
		Height = 14.0,
		Minimum = 0.0,
		Maximum = 100.0,
		Margin = new Thickness(0.0, 10.0, 0.0, 6.0)
	};

	private readonly TextBlock _status = new TextBlock
	{
		Text = "Sẵn sàng. Bấm \"Bắt đầu\" để kiểm tra.",
		Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
	};

	private readonly TextBox _log = new TextBox
	{
		IsReadOnly = true,
		FontFamily = new FontFamily("Consolas"),
		FontSize = 12.0,
		VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
		HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
		TextWrapping = TextWrapping.Wrap,
		VerticalContentAlignment = VerticalAlignment.Top,
		Padding = new Thickness(8.0)
	};

	private CancellationTokenSource _cts;

	private static RamLabWindow _instance;

	private int _loggedErrors;

	public static void ShowFor(Window owner)
	{
		if (!ShopLicenseUi.EnsureAllowed(owner, "ram.deep"))
		{
			return;
		}
		if (_instance != null && _instance.IsLoaded)
		{
			if (_instance.WindowState == WindowState.Minimized)
			{
				_instance.WindowState = WindowState.Normal;
			}
			_instance.Activate();
			return;
		}
		_instance = new RamLabWindow
		{
			Owner = owner
		};
		_instance.Closed += (object? s, EventArgs e) =>
		{
			_instance = null;
		};
		_instance.Show();
	}

	public RamLabWindow()
		: this(0)
	{
	}

	public RamLabWindow(int initialTab)
	{
		Title = "RAM chuyên sâu — kiểm tra bit trong Windows";
		Width = 820.0;
		Height = 620.0;
		MinWidth = 640.0;
		MinHeight = 460.0;
		DialogSizing.ClampMaxSize(this);
		DialogSizing.ClampMinSize(this);
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(16.0)
		};
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		wrapPanel.Children.Add(new TextBlock
		{
			Text = "Dung lượng RAM cần kiểm tra:",
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		});
		long totalAvailableMemoryBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
		int[] array = new int[5] { 128, 256, 512, 1024, 2048 };
		foreach (int num in array)
		{
			if ((long)num * 1024L * 1024 <= totalAvailableMemoryBytes / 2)
			{
				_cmbSize.Items.Add((num >= 1024) ? $"{num / 1024} GB" : $"{num} MB");
			}
		}
		if (_cmbSize.Items.Count == 0)
		{
			_cmbSize.Items.Add("64 MB");
		}
		_cmbSize.SelectedIndex = Math.Min(1, _cmbSize.Items.Count - 1);
		wrapPanel.Children.Add(_cmbSize);
		wrapPanel.Children.Add(_btnStart);
		wrapPanel.Children.Add(_btnStop);
		DockPanel.SetDock(wrapPanel, Dock.Top);
		dockPanel.Children.Add(wrapPanel);
		WrapPanel wrapPanel2 = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		Button element = new Button
		{
			Content = "Khởi động lại để test — Chưa có engine UEFI",
			IsEnabled = false,
			Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			ToolTip = "Chưa có EFI/engine ngoài Windows nên không thể kiểm tra khả năng boot, chuẩn bị USB hay đặt lần khởi động một lần."
		};
		wrapPanel2.Children.Add(element);
		wrapPanel2.Children.Add(new TextBlock
		{
			Text = "Kiểm tra ngoài Windows (UEFI): chưa triển khai. Hãy dùng USB MemTest86 nếu cần quét ngoài Windows.",
			VerticalAlignment = VerticalAlignment.Center,
			Opacity = 0.75,
			TextWrapping = TextWrapping.Wrap,
			MaxWidth = 520.0
		});
		DockPanel.SetDock(wrapPanel2, Dock.Top);
		dockPanel.Children.Add(wrapPanel2);
		WrapPanel testPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		};
		AddTest("walk1", "Dịch bit 1 (mẫu 32 MB đầu)", "CHỈ chạy trên 32 MB đầu của vùng (sampled), không phải toàn vùng. Ghi lần lượt từng bit 1 chạy qua 64 vị trí rồi đọc lại. Phát hiện bit bị kẹt ở mức 0 hoặc bị chập với bit bên cạnh.");
		AddTest("walk0", "Dịch bit 0 (mẫu 32 MB đầu)", "CHỈ chạy trên 32 MB đầu của vùng (sampled), không phải toàn vùng. Ngược lại với \"Dịch bit 1\": một bit 0 chạy qua 64 vị trí giữa các bit 1. Phát hiện bit bị kẹt ở mức 1.");
		AddTest("check", "Bàn cờ", "Ghi xen kẽ 1010… rồi 0101… vào toàn bộ vùng nhớ. Phát hiện hai ô nhớ kề nhau ảnh hưởng lẫn nhau.");
		AddTest("addr", "Theo địa chỉ", "Mỗi ô nhớ được ghi một giá trị riêng tính từ địa chỉ của nó. Phát hiện lỗi đường địa chỉ (hai địa chỉ trỏ vào cùng một ô).");
		AddTest("marchc", "March C- (quét lên/xuống)", "Thuật toán March chuẩn: ghi 0 và 1 lần lượt theo chiều tăng rồi giảm địa chỉ. Bắt được nhiều kiểu lỗi ô nhớ nhất, nhưng chạy lâu hơn.");
		AddTest("random", "Dữ liệu ngẫu nhiên", "Ghi một dãy dữ liệu giả ngẫu nhiên rồi tạo lại đúng dãy đó để so sánh. Gần với dữ liệu thật khi dùng máy.");
		try
		{
			string[] array2 = UserPrefs.Current.Get<string[]>("ramlab.tests");
			if (array2 != null)
			{
				foreach (var test in _tests)
				{
					CheckBox item = test.Box;
					string item2 = test.Key;
					item.IsChecked = Array.IndexOf(array2, item2) >= 0;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("RamLab.prefs", ex);
		}
		DockPanel.SetDock(testPanel, Dock.Top);
		dockPanel.Children.Add(testPanel);
		DockPanel.SetDock(_bar, Dock.Top);
		dockPanel.Children.Add(_bar);
		DockPanel.SetDock(_status, Dock.Top);
		dockPanel.Children.Add(_status);
		dockPanel.Children.Add(_log);
		Content = dockPanel;
		_btnStart.Click += async (object s, RoutedEventArgs e) =>
		{
			if (ShopLicenseUi.EnsureAllowed(this, "ram.deep"))
			{
				await RunAsync();
			}
		};
		_btnStop.Click += (object s, RoutedEventArgs e) =>
		{
			_cts?.Cancel();
		};
		Closing += (object? s, CancelEventArgs e) =>
		{
			_cts?.Cancel();
		};
		Log("Cách dùng: chọn dung lượng, tick các bài test rồi bấm \"Bắt đầu\". Di chuột vào tên bài test để xem giải thích.");
		Log("Giới hạn: chỉ kiểm tra vùng bộ nhớ ảo Windows cấp cho tiến trình này (không biết địa chỉ vật lý, không phải toàn bộ RAM lắp máy). Không phát hiện lỗi trong một phiên không chứng minh RAM hoàn toàn không lỗi.");
		void AddTest(string key, string text, string tip)
		{
			CheckBox checkBox = new CheckBox
			{
				Content = text,
				IsChecked = true,
				Margin = new Thickness(0.0, 0.0, 16.0, 4.0),
				ToolTip = tip
			};
			_tests.Add((checkBox, key));
			testPanel.Children.Add(checkBox);
		}
	}

	private async Task RunAsync()
	{
		List<string> selected = (from t in _tests
			where t.Box.IsChecked == true
			select t.Key).ToList();
		if (selected.Count == 0)
		{
			_status.Text = "Hãy tick ít nhất một bài test.";
			return;
		}
		UserPrefs.Current.Set("ramlab.tests", selected.ToArray());
		string text = _cmbSize.SelectedItem?.ToString() ?? "64 MB";
		long bytes = (text.EndsWith("GB") ? (long.Parse(text.Split(' ')[0]) * 1024 * 1024 * 1024) : (long.Parse(text.Split(' ')[0]) * 1024 * 1024));
		_cts = new CancellationTokenSource();
		CancellationToken ct = _cts.Token;
		SetRunning(running: true);
		_log.Clear();
		_loggedErrors = 0;
		Log($"Bắt đầu: vùng {text} bộ nhớ ảo, {selected.Count} bài. Bài Dịch bit 1/0 chỉ chạy mẫu 32 MB đầu (sampled); các bài còn lại quét toàn vùng.");
		Stopwatch sw = Stopwatch.StartNew();
		try
		{
			int num = await Task.Run(() => RunTests(bytes, selected, ct), ct);
			Log($"HOÀN TẤT lịch đã chọn sau {sw.Elapsed.TotalSeconds:F1} giây. Số sai khác dữ liệu: {num}.");
			if (num == 0)
			{
				_status.Text = "NO_ERRORS_DETECTED: không phát hiện sai khác trong vùng và lịch đã chạy. Điều này không chứng minh RAM không lỗi.";
				return;
			}
			_status.Text = $"ERRORS_DETECTED: {num} sai khác dữ liệu. Có thể do RAM, CPU/cache, bo mạch hoặc cấu hình — hãy lặp lại ở cấu hình mặc định và thử từng thanh.";
		}
		catch (OperationCanceledException)
		{
			int num2 = Volatile.Read(in _loggedErrors);
			Log("Đã dừng — kết quả INCOMPLETE (chưa chạy hết lịch).");
			_status.Text = ((num2 > 0) ? $"ERRORS_DETECTED (INCOMPLETE): đã thấy {num2} sai khác trước khi dừng." : "INCOMPLETE: đã dừng, chưa đủ lịch để kết luận.");
		}
		catch (OutOfMemoryException)
		{
			Log("EXECUTION_FAILED: không đủ RAM trống để cấp vùng kiểm tra. Hãy chọn dung lượng nhỏ hơn.");
			_status.Text = "EXECUTION_FAILED: thiếu RAM trống.";
		}
		catch (Exception ex3)
		{
			Log("EXECUTION_FAILED: " + ex3.Message);
			_status.Text = "EXECUTION_FAILED: lỗi khi chạy test (không phải kết quả RAM).";
		}
		finally
		{
			SetRunning(running: false);
			_bar.Value = 0.0;
		}
	}

	private void SetRunning(bool running)
	{
		_btnStart.IsEnabled = !running;
		_btnStop.IsEnabled = running;
		_cmbSize.IsEnabled = !running;
		foreach (var test in _tests)
		{
			test.Box.IsEnabled = !running;
		}
	}

	private void Ui(Action a)
	{
		Dispatcher.BeginInvoke(a);
	}

	private void Log(string s)
	{
		if (Dispatcher.CheckAccess())
		{
			AppendLog(s);
			return;
		}
		Ui(() =>
		{
			AppendLog(s);
		});
	}

	private void AppendLog(string s)
	{
		_log.AppendText($"[{DateTime.Now:HH:mm:ss}] {s}\n");
		_log.ScrollToEnd();
	}

	private void Progress(double pct, string text)
	{
		Ui(() =>
		{
			_bar.Value = Math.Min(100.0, pct);
			_status.Text = text;
		});
	}

	private int RunTests(long bytes, List<string> keys, CancellationToken ct)
	{
		ulong[] mem = new ulong[bytes / 8];
		int num = 0;
		for (int i = 0; i < keys.Count; i++)
		{
			ct.ThrowIfCancellationRequested();
			string text = keys[i];
			double basePct = 100.0 * (double)i / (double)keys.Count;
			double span = 100.0 / (double)keys.Count;
			Stopwatch stopwatch = Stopwatch.StartNew();
			string text2;
			int num2;
			switch (text)
			{
			case "walk1":
				text2 = "Dịch bit 1 (mẫu 32 MB)";
				num2 = Walking(mem, zeros: false, text2, basePct, span, ct);
				break;
			case "walk0":
				text2 = "Dịch bit 0 (mẫu 32 MB)";
				num2 = Walking(mem, zeros: true, text2, basePct, span, ct);
				break;
			case "check":
				text2 = "Bàn cờ";
				num2 = Checkerboard(mem, text2, basePct, span, ct);
				break;
			case "addr":
				text2 = "Theo địa chỉ";
				num2 = AddressTest(mem, text2, basePct, span, ct);
				break;
			case "marchc":
				text2 = "March C-";
				num2 = MarchC(mem, text2, basePct, span, ct);
				break;
			default:
				text2 = "Dữ liệu ngẫu nhiên";
				num2 = RandomTest(mem, text2, basePct, span, ct);
				break;
			}
			num += num2;
			Log($"{((num2 == 0) ? "KHÔNG PHÁT HIỆN SAI KHÁC" : "PHÁT HIỆN SAI KHÁC")}  Bài \"{text2}\" — {stopwatch.Elapsed.TotalSeconds:F1} giây, {num2} lỗi");
		}
		return num;
	}

	private void ReportError(string test, long index, ulong expected, ulong actual)
	{
		if (Interlocked.Increment(ref _loggedErrors) <= 20)
		{
			Log($"  ⚠ Lỗi ở bài \"{test}\": ô nhớ số {index} (cách đầu vùng 0x{index * 8:X} byte). Đáng lẽ là 0x{expected:X16} nhưng đọc ra 0x{actual:X16}. Các bit sai: 0x{expected ^ actual:X16}");
		}
	}

	private int FillVerify(ulong[] mem, int start, int length, ulong pattern, string test, CancellationToken ct)
	{
		Span<ulong> span = mem.AsSpan(start, length);
		span.Fill(pattern);
		int num = 0;
		for (int i = 0; i < span.Length; i++)
		{
			if ((i & 0xFFFFF) == 0)
			{
				ct.ThrowIfCancellationRequested();
			}
			if (span[i] != pattern)
			{
				num++;
				ReportError(test, start + i, pattern, span[i]);
			}
		}
		return num;
	}

	private int Walking(ulong[] mem, bool zeros, string name, double basePct, double span, CancellationToken ct)
	{
		int length = Math.Min(mem.Length, 4194304);
		int num = 0;
		for (int i = 0; i < 64; i++)
		{
			ulong num2 = (ulong)(1L << i);
			if (zeros)
			{
				num2 = ~num2;
			}
			num += FillVerify(mem, 0, length, num2, name, ct);
			Progress(basePct + span * (double)(i + 1) / 64.0, $"{name}: vị trí bit {i + 1}/64");
		}
		return num;
	}

	private int Checkerboard(ulong[] mem, string name, double basePct, double span, CancellationToken ct)
	{
		int num = FillVerify(mem, 0, mem.Length, 12297829382473034410uL, name, ct);
		Progress(basePct + span / 2.0, name + ": ghi mẫu 1010…");
		int result = num + FillVerify(mem, 0, mem.Length, 6148914691236517205uL, name, ct);
		Progress(basePct + span, name + ": ghi mẫu 0101…");
		return result;
	}

	private int AddressTest(ulong[] mem, string name, double basePct, double span, CancellationToken ct)
	{
		for (int i = 0; i < mem.Length; i++)
		{
			if ((i & 0xFFFFF) == 0)
			{
				ct.ThrowIfCancellationRequested();
			}
			mem[i] = (ulong)(i * -7046029254386353131L);
		}
		Progress(basePct + span / 2.0, name + ": ghi xong, đang đọc lại để so sánh");
		int num = 0;
		for (int j = 0; j < mem.Length; j++)
		{
			if ((j & 0xFFFFF) == 0)
			{
				ct.ThrowIfCancellationRequested();
			}
			ulong num2 = (ulong)(j * -7046029254386353131L);
			if (mem[j] != num2)
			{
				num++;
				ReportError(name, j, num2, mem[j]);
			}
		}
		Progress(basePct + span, name + ": đã đọc lại xong");
		return num;
	}

	private int MarchC(ulong[] mem, string name, double basePct, double span, CancellationToken ct)
	{
		int n = mem.Length;
		int errs = 0;
		Step(1, asc: true, 0uL, 0uL, hasRead: false);
		Step(2, asc: true, 0uL, ulong.MaxValue, hasRead: true);
		Step(3, asc: true, ulong.MaxValue, 0uL, hasRead: true);
		Step(4, asc: false, 0uL, ulong.MaxValue, hasRead: true);
		Step(5, asc: false, ulong.MaxValue, 0uL, hasRead: true);
		Step(6, asc: true, 0uL, null, hasRead: true);
		return errs;
		void Step(int stepNo, bool asc, ulong read, ulong? write, bool hasRead)
		{
			for (int i = 0; i < n; i++)
			{
				int num = (asc ? i : (n - 1 - i));
				if ((i & 0xFFFFF) == 0)
				{
					ct.ThrowIfCancellationRequested();
				}
				if (hasRead && mem[num] != read)
				{
					errs++;
					ReportError(name, num, read, mem[num]);
				}
				if (write.HasValue)
				{
					mem[num] = write.Value;
				}
			}
			Progress(basePct + span * (double)stepNo / 6.0, $"{name}: bước {stepNo}/6");
		}
	}

	private int RandomTest(ulong[] mem, string name, double basePct, double span, CancellationToken ct)
	{
		ulong num = 1311862289879068417uL;
		for (int i = 0; i < mem.Length; i++)
		{
			if ((i & 0xFFFFF) == 0)
			{
				ct.ThrowIfCancellationRequested();
			}
			num ^= num << 13;
			num ^= num >> 7;
			num = (mem[i] = num ^ (num << 17));
		}
		Progress(basePct + span / 2.0, name + ": ghi xong, đang đọc lại để so sánh");
		num = 1311862289879068417uL;
		int num2 = 0;
		for (int j = 0; j < mem.Length; j++)
		{
			if ((j & 0xFFFFF) == 0)
			{
				ct.ThrowIfCancellationRequested();
			}
			num ^= num << 13;
			num ^= num >> 7;
			num ^= num << 17;
			if (mem[j] != num)
			{
				num2++;
				ReportError(name, j, num, mem[j]);
			}
		}
		Progress(basePct + span, name + ": đã đọc lại xong");
		return num2;
	}
}
