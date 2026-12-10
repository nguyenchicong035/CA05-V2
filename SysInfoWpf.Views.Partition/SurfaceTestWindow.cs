using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Partition;

namespace SysInfoWpf.Views.Partition;

public sealed class SurfaceTestWindow : Window
{
	private sealed class WriteableGrid : FrameworkElement
	{
		private readonly int[] _s;

		private static readonly Brush[] B = new Brush[5]
		{
			Fz(22, 163, 74),
			Fz(37, 99, 235),
			Fz(245, 158, 11),
			Fz(220, 38, 38),
			Fz(209, 213, 219)
		};

		private static Brush Fz(byte r, byte g, byte b)
		{
			SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromRgb(r, g, b));
			solidColorBrush.Freeze();
			return solidColorBrush;
		}

		public WriteableGrid(int n)
		{
			_s = new int[n];
			Reset();
		}

		public void Reset()
		{
			for (int i = 0; i < _s.Length; i++)
			{
				_s[i] = 4;
			}
			InvalidateVisual();
		}

		public void Set(int i, int st)
		{
			if (i >= 0 && i < _s.Length && (_s[i] == 4 || st > _s[i]))
			{
				_s[i] = st;
				InvalidateVisual();
			}
		}

		protected override void OnRender(DrawingContext dc)
		{
			int num = 50;
			int num2 = (_s.Length + num - 1) / num;
			double num3 = ActualWidth / (double)num;
			double num4 = Math.Min(14.0, ActualHeight / (double)num2);
			for (int i = 0; i < _s.Length; i++)
			{
				dc.DrawRoundedRectangle(B[_s[i]], null, new Rect((double)(i % num) * num3 + 1.0, (double)(i / num) * num4 + 1.0, Math.Max(1.0, num3 - 2.0), Math.Max(1.0, num4 - 2.0)), 2.0, 2.0);
			}
		}
	}

	private const uint FILE_FLAG_NO_BUFFERING = 536870912u;

	private const int Block = 4194304;

	private const int Cells = 1600;

	private readonly DiskLayout _d;

	private readonly WriteableGrid _grid = new WriteableGrid(1600);

	private readonly TextBlock _st = new TextBlock
	{
		FontSize = 12.5,
		Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
		TextWrapping = TextWrapping.Wrap
	};

	private readonly Button _start = new Button
	{
		Content = "▶ Bắt đầu",
		Padding = new Thickness(16.0, 5.0, 16.0, 5.0),
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
	};

	private readonly Button _stop = new Button
	{
		Content = "Dừng",
		Padding = new Thickness(16.0, 5.0, 16.0, 5.0),
		IsEnabled = false
	};

	private CancellationTokenSource _cts;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sa, uint disp, uint flags, nint tmpl);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetFilePointerEx(SafeFileHandle h, long dist, out long newPos, uint method);

	[DllImport("kernel32.dll", SetLastError = true)]
	private unsafe static extern bool ReadFile(SafeFileHandle h, byte* buf, int n, out int read, nint ov);

	public SurfaceTestWindow(Window owner, DiskLayout d)
	{
		_d = d;
		Owner = owner;
		Title = L($"Kiểm tra bề mặt - Ổ {d.Number} ({d.Model})", $"Surface Test - Disk {d.Number} ({d.Model})");
		Width = 760.0;
		Height = 600.0;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(16.0)
		};
		StackPanel stackPanel = new StackPanel();
		TextBlock textBlock = new TextBlock
		{
			Text = L("Đọc toàn bộ " + PartFmt.Size(d.Size) + " của ổ để tìm vùng lỗi / đọc chậm. CHỈ ĐỌC - không thay đổi dữ liệu.", "Reads all " + PartFmt.Size(d.Size) + " of the disk to find bad / slow areas. READ-ONLY - no data is changed."),
			TextWrapping = TextWrapping.Wrap,
			FontSize = 13.0
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel.Children.Add(textBlock);
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 6.0)
		};
		(Color, string)[] array = new (Color, string)[5]
		{
			(Color.FromRgb(22, 163, 74), "Tốt (< 50 ms)"),
			(Color.FromRgb(37, 99, 235), "Bình thường (50 - 500 ms)"),
			(Color.FromRgb(245, 158, 11), "Chậm (> 500 ms)"),
			(Color.FromRgb(220, 38, 38), "Lỗi đọc (bad block)"),
			(Color.FromRgb(209, 213, 219), "Chưa kiểm tra")
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (color, text) = array[i];
			wrapPanel.Children.Add(new Border
			{
				Width = 12.0,
				Height = 12.0,
				CornerRadius = new CornerRadius(3.0),
				Background = new SolidColorBrush(color),
				Margin = new Thickness(0.0, 0.0, 5.0, 0.0)
			});
			TextBlock textBlock2 = new TextBlock
			{
				Text = text,
				Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
				FontSize = 12.0
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			wrapPanel.Children.Add(textBlock2);
		}
		stackPanel.Children.Add(wrapPanel);
		DockPanel.SetDock(stackPanel, Dock.Top);
		dockPanel.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel();
		_st.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel2.Children.Add(_st);
		StackPanel element = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Children = 
			{
				(UIElement)_start,
				(UIElement)_stop
			}
		};
		stackPanel2.Children.Add(element);
		DockPanel.SetDock(stackPanel2, Dock.Bottom);
		dockPanel.Children.Add(stackPanel2);
		dockPanel.Children.Add(_grid);
		Content = dockPanel;
		_start.Click += (object s, RoutedEventArgs e) =>
		{
			Run();
		};
		_stop.Click += (object s, RoutedEventArgs e) =>
		{
			_cts?.Cancel();
		};
		Closing += (object? s, CancelEventArgs e) =>
		{
			_cts?.Cancel();
		};
	}

	private async void Run()
	{
		_cts = new CancellationTokenSource();
		CancellationToken ct = _cts.Token;
		_start.IsEnabled = false;
		_stop.IsEnabled = true;
		_grid.Reset();
		long total = _d.Size / 4194304;
		long bad = 0L;
		long slow = 0L;
		long good = 0L;
		long normal = 0L;
		Stopwatch sw = Stopwatch.StartNew();
		string text = ((!string.IsNullOrEmpty(_d.UniqueId)) ? (await Task.Run(() =>
		{
			try
			{
				return DiskPartitionManagerService.DiskIdFor(_d.Number, _d.UniqueId);
			}
			catch (Exception ex3)
			{
				Diag.Silent("SurfaceTest.Id", ex3);
				return "";
			}
		})) : null);
		string text2 = text;
		if (text2 != null && !DiskIdentity.Same(_d.UniqueId, text2))
		{
			_st.Text = L($"Ổ {_d.Number} không còn là ổ lúc mở cửa sổ (Windows đã đánh số lại ổ). Đóng cửa sổ và mở lại từ trang Chia ổ.", $"Disk {_d.Number} is no longer the disk this window opened with (Windows renumbered the disks). Close this window and reopen it from the Partition page.");
			_start.IsEnabled = true;
			_stop.IsEnabled = false;
			return;
		}
		int[] cells = new int[1600];
		for (int num = 0; num < 1600; num++)
		{
			cells[num] = 4;
		}
		long done = 0L;
		DispatcherTimer tick = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(250L)
		};
		tick.Tick += (object? s, EventArgs e) =>
		{
			Paint();
		};
		tick.Start();
		try
		{
			await Task.Run(() =>
			{
				Scan(total, cells, ct, ref done, ref good, ref normal, ref bad, ref slow);
			});
			tick.Stop();
			Paint();
			_st.Text += ((bad == 0L) ? L("\n✅ Xong - không phát hiện vùng lỗi đọc.", "\n✅ Done - no read errors found.") : L($"\n⚠ Xong - phát hiện {bad} khối 4 MB đọc lỗi. Nên sao lưu dữ liệu ngay.", $"\n⚠ Done - {bad} 4 MB blocks failed to read. Back up your data now."));
		}
		catch (OperationCanceledException)
		{
			tick.Stop();
			Paint();
			_st.Text += L("\nĐã dừng.", "\nStopped.");
		}
		catch (Exception ex2)
		{
			tick.Stop();
			_st.Text = L("Không kiểm tra được: ", "Could not check: ") + Diag.UserReason(ex2);
			Diag.Silent("SurfaceTest", ex2);
		}
		finally
		{
			tick.Stop();
			_start.IsEnabled = true;
			_stop.IsEnabled = false;
		}
		void Paint()
		{
			for (int i = 0; i < 1600; i++)
			{
				int num2 = Volatile.Read(in cells[i]);
				if (num2 != 4)
				{
					_grid.Set(i, num2);
				}
			}
			long num3 = Interlocked.Read(in done);
			if (num3 > 0)
			{
				double num4 = 100.0 * (double)num3 / (double)Math.Max(1L, total);
				double num5 = Math.Max(0.1, sw.Elapsed.TotalSeconds);
				double val = (double)num3 * 4194304.0 / 1000000.0 / num5;
				TimeSpan timeSpan = TimeSpan.FromSeconds(Math.Min((double)(total - num3) * 4194304.0 / 1000000.0 / Math.Max(1.0, val), 360000.0));
				string value = num4.ToString("0.0", CultureInfo.InvariantCulture);
				string value2 = val.ToString("0", CultureInfo.InvariantCulture);
				int num6 = (int)timeSpan.TotalHours;
				int minutes = timeSpan.Minutes;
				int seconds = timeSpan.Seconds;
				long value3 = Interlocked.Read(in good);
				long value4 = Interlocked.Read(in normal);
				long value5 = Interlocked.Read(in slow);
				long value6 = Interlocked.Read(in bad);
				string value7 = ((num6 >= 1) ? L($"{num6} giờ {minutes} phút", $"{num6} h {minutes} min") : L($"{minutes} phút {seconds} giây", $"{minutes} min {seconds} s"));
				_st.Text = L($"{value} %  ·  {value2} MB/s  ·  còn khoảng {value7}\nTốt: {value3}  ·  Bình thường: {value4}  ·  Chậm: {value5}  ·  Lỗi đọc: {value6} (khối 4 MB)", $"{value} %  ·  {value2} MB/s  ·  about {value7} left\nGood: {value3}  ·  Normal: {value4}  ·  Slow: {value5}  ·  Read errors: {value6} (4 MB blocks)");
			}
		}
	}

	private unsafe void Scan(long total, int[] cells, CancellationToken ct, ref long done, ref long good, ref long normal, ref long bad, ref long slow)
	{
		using SafeFileHandle safeFileHandle = CreateFile("\\\\.\\PhysicalDrive" + _d.Number, 2147483648u, 3u, IntPtr.Zero, 3u, 536870912u, IntPtr.Zero);
		if (safeFileHandle.IsInvalid)
		{
			int lastWin32Error = Marshal.GetLastWin32Error();
			throw new InvalidOperationException(L($"Không mở được ổ (mã {lastWin32Error}) - cần quyền Quản trị.", $"Could not open the disk (code {lastWin32Error}) - administrator rights required."));
		}
		byte* ptr = (byte*)NativeMemory.AlignedAlloc(4194304u, 4096u);
		try
		{
			for (long num = 0L; num < total; num++)
			{
				ct.ThrowIfCancellationRequested();
				long timestamp = Stopwatch.GetTimestamp();
				bool num2 = SetFilePointerEx(safeFileHandle, num * 4194304, out var _, 0u) && ReadFile(safeFileHandle, ptr, 4194304, out var read, IntPtr.Zero) && read == 4194304;
				double num3 = (double)(Stopwatch.GetTimestamp() - timestamp) * 1000.0 / (double)Stopwatch.Frequency;
				int num4;
				if (num2)
				{
					num4 = ((num3 > 500.0) ? 2 : ((num3 >= 50.0) ? 1 : 0));
				}
				else
				{
					num4 = 3;
				}
				switch (num4)
				{
				case 3:
					Interlocked.Increment(ref bad);
					break;
				case 2:
					Interlocked.Increment(ref slow);
					break;
				case 1:
					Interlocked.Increment(ref normal);
					break;
				default:
					Interlocked.Increment(ref good);
					break;
				}
				int num5 = (int)(num * cells.Length / Math.Max(1L, total));
				int num6 = Volatile.Read(in cells[num5]);
				if (num6 == 4 || num4 > num6)
				{
					Volatile.Write(ref cells[num5], num4);
				}
				Interlocked.Exchange(ref done, num + 1);
			}
		}
		finally
		{
			NativeMemory.AlignedFree(ptr);
		}
	}
}
