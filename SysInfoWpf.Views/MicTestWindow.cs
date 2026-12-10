using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class MicTestWindow : Window
{
	private struct WAVEFORMATEX
	{
		public ushort wFormatTag;

		public ushort nChannels;

		public uint nSamplesPerSec;

		public uint nAvgBytesPerSec;

		public ushort nBlockAlign;

		public ushort wBitsPerSample;

		public ushort cbSize;
	}

	private struct WAVEHDR
	{
		public nint lpData;

		public uint dwBufferLength;

		public uint dwBytesRecorded;

		public nint dwUser;

		public uint dwFlags;

		public uint dwLoops;

		public nint lpNext;

		public nint reserved;
	}

	private delegate void WaveInProc(nint hwi, uint msg, nint dwInstance, nint dwParam1, nint dwParam2);

	private const int WAVE_MAPPER = -1;

	private const uint CALLBACK_FUNCTION = 196608u;

	private const uint WIM_DATA = 960u;

	private const int SampleRate = 16000;

	private const int BufferMs = 120;

	private readonly int _bytesPerBuffer = 3840;

	private nint _hWaveIn;

	private WaveInProc _callback;

	private readonly List<GCHandle> _hdrHandles = new List<GCHandle>();

	private readonly List<GCHandle> _bufHandles = new List<GCHandle>();

	private readonly List<nint> _hdrPtrs = new List<nint>();

	private readonly MemoryStream _recorded = new MemoryStream();

	private readonly object _lock = new object();

	private readonly object _waveLock = new object();

	private volatile bool _recording;

	private volatile int _session;

	private bool _signalSeen;

	private DateTime _startAt;

	private double _peak;

	private double _maxPeak;

	private readonly TextBlock _status;

	private readonly TextBlock _levelText;

	private readonly TextBlock _timeText;

	private readonly TextBlock _deviceText;

	private readonly TextBlock _signalBadgeText;

	private readonly Border _signalBadge;

	private readonly ProgressBar _levelBar;

	private readonly List<Border> _vuBars = new List<Border>();

	private readonly Button _btnStart;

	private readonly Button _btnStop;

	private readonly Button _btnPlay;

	private readonly Button _btnSave;

	private readonly DispatcherTimer _uiTimer;

	public bool SignalDetected => _signalSeen;

	public int MaxPeakPercent => (int)Math.Round(_maxPeak * 100.0);

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	[DllImport("winmm.dll", SetLastError = true)]
	private static extern uint waveInOpen(out nint hwi, int uDeviceID, ref WAVEFORMATEX pwfx, WaveInProc dwCallback, nint dwInstance, uint fdwOpen);

	[DllImport("winmm.dll", SetLastError = true)]
	private static extern uint waveInPrepareHeader(nint hwi, nint pwh, uint cbwh);

	[DllImport("winmm.dll", SetLastError = true)]
	private static extern uint waveInAddBuffer(nint hwi, nint pwh, uint cbwh);

	[DllImport("winmm.dll", SetLastError = true)]
	private static extern uint waveInStart(nint hwi);

	[DllImport("winmm.dll", SetLastError = true)]
	private static extern uint waveInStop(nint hwi);

	[DllImport("winmm.dll", SetLastError = true)]
	private static extern uint waveInReset(nint hwi);

	[DllImport("winmm.dll", SetLastError = true)]
	private static extern uint waveInUnprepareHeader(nint hwi, nint pwh, uint cbwh);

	[DllImport("winmm.dll", SetLastError = true)]
	private static extern uint waveInClose(nint hwi);

	[DllImport("winmm.dll", CharSet = CharSet.Auto)]
	private static extern uint waveInGetNumDevs();

	[DllImport("winmm.dll", CharSet = CharSet.Auto)]
	private static extern uint waveInGetErrorText(uint mmrError, StringBuilder pszText, uint cchText);

	public MicTestWindow()
	{
		Title = "CA05 Tools — Kiểm tra Micro: Đo tín hiệu & Nghe lại";
		Width = 740.0;
		Height = 560.0;
		MinWidth = 620.0;
		MinHeight = 480.0;
		DialogSizing.ClampMaxSize(this);
		DialogSizing.ClampMinSize(this);
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		ResizeMode = ResizeMode.CanResize;
		SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		SetResourceReference(Control.ForegroundProperty, "TextBrush");
		FontFamily = new FontFamily("Segoe UI");
		FontSize = 14.0;
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(24.0, 20.0, 24.0, 20.0)
		};
		Content = new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Focusable = false
		};
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		Button button = new Button
		{
			Content = "✕ Đóng",
			Padding = new Thickness(14.0, 7.0, 14.0, 7.0),
			VerticalAlignment = VerticalAlignment.Top,
			FontWeight = FontWeights.SemiBold,
			Focusable = false
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			Close();
		};
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		StackPanel element = new StackPanel
		{
			Children = 
			{
				(UIElement)new TextBlock
				{
					Text = "Thu thử & Kiểm tra Micro",
					FontSize = 22.0,
					FontWeight = FontWeights.Bold
				},
				(UIElement)new TextBlock
				{
					Text = "Nói bình thường cách máy khoảng 30–50 cm. Thanh mức tín hiệu sẽ nhảy theo giọng nói. Bấm Nghe lại để kiểm tra độ trong, không rè, không sôi nền.",
					TextWrapping = TextWrapping.Wrap,
					FontSize = 13.0,
					Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
				}.Muted()
			}
		};
		dockPanel.Children.Add(element);
		stackPanel.Children.Add(dockPanel);
		Border border = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(16.0, 12.0, 16.0, 12.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		DockPanel dockPanel2 = new DockPanel();
		_signalBadge = new Border
		{
			CornerRadius = new CornerRadius(999.0),
			Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
			BorderThickness = new Thickness(1.0),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
		};
		_signalBadge.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		_signalBadge.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		_signalBadgeText = new TextBlock
		{
			Text = "● Chưa nhận được tiếng",
			FontSize = 12.5,
			FontWeight = FontWeights.Bold
		}.Muted();
		_signalBadge.Child = _signalBadgeText;
		DockPanel.SetDock(_signalBadge, Dock.Right);
		dockPanel2.Children.Add(_signalBadge);
		_deviceText = new TextBlock
		{
			FontWeight = FontWeights.SemiBold,
			FontSize = 13.5,
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		};
		dockPanel2.Children.Add(_deviceText);
		border.Child = dockPanel2;
		stackPanel.Children.Add(border);
		Border border2 = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(18.0, 16.0, 18.0, 16.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		border2.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border2.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		StackPanel stackPanel2 = (StackPanel)(border2.Child = new StackPanel());
		DockPanel dockPanel3 = new DockPanel
		{
			Children = { (UIElement)new TextBlock
			{
				Text = "MỨC TÍN HIỆU ĐẦU VÀO (VU METER)",
				FontSize = 11.5,
				FontWeight = FontWeights.Bold
			}.Muted() }
		};
		_timeText = new TextBlock
		{
			Text = "Thời lượng: 0.0s / tối đa 60s",
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		DockPanel.SetDock(_timeText, Dock.Right);
		dockPanel3.Children.Add(_timeText);
		stackPanel2.Children.Add(dockPanel3);
		UniformGrid uniformGrid = new UniformGrid
		{
			Columns = 28,
			Height = 28.0,
			Margin = new Thickness(0.0, 12.0, 0.0, 8.0)
		};
		for (int num = 0; num < 28; num++)
		{
			Border border3 = new Border
			{
				CornerRadius = new CornerRadius(3.0),
				Margin = new Thickness(1.5, 0.0, 1.5, 0.0)
			};
			border3.SetResourceReference(Border.BackgroundProperty, "TrackBrush");
			_vuBars.Add(border3);
			uniformGrid.Children.Add(border3);
		}
		stackPanel2.Children.Add(uniformGrid);
		_levelBar = new ProgressBar
		{
			Minimum = 0.0,
			Maximum = 100.0,
			Height = 8.0,
			Margin = new Thickness(0.0, 2.0, 0.0, 8.0),
			Foreground = new SolidColorBrush(Color.FromRgb(16, 185, 129))
		};
		stackPanel2.Children.Add(_levelBar);
		_levelText = new TextBlock
		{
			Text = "Mức hiện tại: 0%   ·   Đỉnh lớn nhất: 0%",
			FontSize = 13.0,
			FontWeight = FontWeights.SemiBold
		};
		stackPanel2.Children.Add(_levelText);
		stackPanel.Children.Add(border2);
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 2.0, 0.0, 12.0)
		};
		stackPanel.Children.Add(wrapPanel);
		_btnStart = new Button
		{
			Content = "● Bắt đầu thu thử",
			Padding = new Thickness(18.0, 10.0, 18.0, 10.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
			MinWidth = 155.0,
			FontWeight = FontWeights.SemiBold
		};
		_btnStart.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
		_btnStop = new Button
		{
			Content = "■ Dừng thu",
			Padding = new Thickness(16.0, 10.0, 16.0, 10.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
			MinWidth = 110.0,
			IsEnabled = false,
			FontWeight = FontWeights.SemiBold
		};
		_btnPlay = new Button
		{
			Content = "▶ Nghe lại đoạn vừa thu",
			Padding = new Thickness(16.0, 10.0, 16.0, 10.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
			MinWidth = 175.0,
			IsEnabled = false,
			FontWeight = FontWeights.SemiBold
		};
		_btnSave = new Button
		{
			Content = "Lưu WAV...",
			Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
			MinWidth = 110.0,
			IsEnabled = false,
			FontWeight = FontWeights.SemiBold
		};
		Button button2 = new Button
		{
			Content = "Cài đặt Sound",
			Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			FontWeight = FontWeights.SemiBold
		};
		wrapPanel.Children.Add(_btnStart);
		wrapPanel.Children.Add(_btnStop);
		wrapPanel.Children.Add(_btnPlay);
		wrapPanel.Children.Add(_btnSave);
		wrapPanel.Children.Add(button2);
		_btnStart.Click += (object s, RoutedEventArgs e) =>
		{
			StartRecording();
		};
		_btnStop.Click += (object s, RoutedEventArgs e) =>
		{
			StopRecording();
		};
		_btnPlay.Click += (object s, RoutedEventArgs e) =>
		{
			if (_recording)
			{
				StopRecording();
			}
			PlayBack();
		};
		_btnSave.Click += (object s, RoutedEventArgs e) =>
		{
			SaveWav();
		};
		button2.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				Process.Start(new ProcessStartInfo("ms-settings:sound")
				{
					UseShellExecute = true
				});
			}
			catch (Exception ex)
			{
				_status.Text = L("Không mở được Sound Settings: ", "Could not open Sound Settings: ") + Diag.UserReason(ex);
			}
		};
		Border border4 = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
			BorderThickness = new Thickness(1.0)
		};
		border4.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border4.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		StackPanel stackPanel3 = new StackPanel();
		_status = new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontWeight = FontWeights.SemiBold,
			FontSize = 13.5
		};
		_status.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel3.Children.Add(_status);
		stackPanel3.Children.Add(new TextBlock
		{
			Text = "An toàn riêng tư: Âm thanh chỉ giữ trong RAM trên máy này để bạn nghe lại, không gửi đi đâu — chỉ lưu file khi bạn bấm Lưu WAV.",
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.0,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		}.Muted());
		border4.Child = stackPanel3;
		stackPanel.Children.Add(border4);
		_uiTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(80L)
		};
		_uiTimer.Tick += (object? s, EventArgs e) =>
		{
			double peak;
			long length;
			lock (_lock)
			{
				peak = _peak;
				length = _recorded.Length;
				_peak *= 0.78;
			}
			int num2 = (int)Math.Min(100.0, Math.Round(peak * 140.0));
			int value = (int)Math.Min(100.0, Math.Round(_maxPeak * 140.0));
			_levelBar.Value = num2;
			_levelText.Text = $"Mức hiện tại: {num2}%   ·   Đỉnh lớn nhất: {value}%";
			int num3 = (int)Math.Round((double)num2 / 100.0 * (double)_vuBars.Count);
			for (int i = 0; i < _vuBars.Count; i++)
			{
				if (i < num3)
				{
					Color color = ((i > 22) ? Color.FromRgb(239, 68, 68) : ((i > 16) ? Color.FromRgb(245, 158, 11) : Color.FromRgb(16, 185, 129)));
					_vuBars[i].Background = new SolidColorBrush(color);
				}
				else
				{
					_vuBars[i].SetResourceReference(Border.BackgroundProperty, "TrackBrush");
				}
			}
			if (num2 >= 8 && !_signalSeen)
			{
				_signalSeen = true;
				_signalBadge.SetResourceReference(Border.BackgroundProperty, "OkBgBrush");
				_signalBadge.SetResourceReference(Border.BorderBrushProperty, "OkBrush");
				_signalBadgeText.Text = "✓ Đã nhận được tiếng nói";
				_signalBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "OkBrush");
			}
			if (_recording)
			{
				double totalSeconds = (DateTime.Now - _startAt).TotalSeconds;
				_timeText.Text = $"Đang thu: {totalSeconds:0.0}s / 60s";
				if (length > 16000)
				{
					_btnPlay.IsEnabled = true;
				}
				if (totalSeconds >= 60.0)
				{
					StopRecording();
				}
			}
		};
		_uiTimer.Start();
		RefreshDevices();
		Closed += (object? s, EventArgs e) =>
		{
			try
			{
				StopRecording();
			}
			catch
			{
			}
			_uiTimer?.Stop();
		};
	}

	private void RefreshDevices()
	{
		uint num = 0u;
		try
		{
			num = waveInGetNumDevs();
		}
		catch
		{
		}
		_deviceText.Text = ((num == 0) ? "⚠ Không tìm thấy thiết bị ghi âm nào (mic chưa cắm hoặc driver chưa nhận)." : $"Thiết bị ghi âm: Đã phát hiện {num} ngõ vào Micro (sử dụng Micro mặc định của Windows).");
		_status.Text = ((num == 0) ? "Không có micro để kiểm tra." : "Sẵn sàng. Bấm '● Bắt đầu thu thử' rồi nói vài câu để kiểm tra.");
	}

	private void StartRecording()
	{
		if (_recording)
		{
			return;
		}
		if (waveInGetNumDevs() == 0)
		{
			_status.Text = "Không tìm thấy thiết bị micro.";
			return;
		}
		lock (_lock)
		{
			_recorded.SetLength(0L);
			_peak = 0.0;
			_maxPeak = 0.0;
		}
		WAVEFORMATEX pwfx = new WAVEFORMATEX
		{
			wFormatTag = 1,
			nChannels = 1,
			nSamplesPerSec = 16000u,
			wBitsPerSample = 16,
			nBlockAlign = 2,
			nAvgBytesPerSec = 32000u,
			cbSize = 0
		};
		_callback = WaveCallback;
		uint num = waveInOpen(out _hWaveIn, -1, ref pwfx, _callback, IntPtr.Zero, 196608u);
		if (num != 0)
		{
			_status.Text = "Không mở được micro (mã " + num + "): " + ErrorText(num) + " — kiểm tra quyền Privacy → Microphone hoặc tắt ứng dụng đang chiếm mic.";
			return;
		}
		try
		{
			for (int i = 0; i < 4; i++)
			{
				byte[] array = new byte[_bytesPerBuffer];
				GCHandle item = GCHandle.Alloc(array, GCHandleType.Pinned);
				_bufHandles.Add(item);
				GCHandle item2 = GCHandle.Alloc(new WAVEHDR
				{
					lpData = item.AddrOfPinnedObject(),
					dwBufferLength = (uint)array.Length,
					dwFlags = 0u
				}, GCHandleType.Pinned);
				_hdrHandles.Add(item2);
				nint num2 = item2.AddrOfPinnedObject();
				_hdrPtrs.Add(num2);
				waveInPrepareHeader(_hWaveIn, num2, (uint)Marshal.SizeOf<WAVEHDR>());
				waveInAddBuffer(_hWaveIn, num2, (uint)Marshal.SizeOf<WAVEHDR>());
			}
			_session++;
			_recording = true;
			waveInStart(_hWaveIn);
			_startAt = DateTime.Now;
			_btnStart.IsEnabled = false;
			_btnStop.IsEnabled = true;
			_btnPlay.IsEnabled = false;
			_btnSave.IsEnabled = false;
			_status.Text = "● ĐANG THU ÂM — hãy nói bình thường vào micro, sau đó bấm '▶ Nghe lại đoạn vừa thu'...";
		}
		catch (Exception ex)
		{
			lock (_waveLock)
			{
				_recording = false;
				CleanupWaveIn();
			}
			_status.Text = L("Lỗi khi bắt đầu ghi: ", "Could not start recording: ") + Diag.UserReason(ex);
		}
	}

	private void WaveCallback(nint hwi, uint msg, nint inst, nint p1, nint p2)
	{
		if (msg != 960 || !_recording)
		{
			return;
		}
		try
		{
			WAVEHDR wAVEHDR = Marshal.PtrToStructure<WAVEHDR>(p1);
			int dwBytesRecorded = (int)wAVEHDR.dwBytesRecorded;
			if (dwBytesRecorded > 0)
			{
				byte[] array = new byte[dwBytesRecorded];
				Marshal.Copy(wAVEHDR.lpData, array, 0, dwBytesRecorded);
				double num = 0.0;
				for (int i = 0; i + 1 < dwBytesRecorded; i += 2)
				{
					double num2 = Math.Abs((double)(short)(array[i] | (array[i + 1] << 8)) / 32768.0);
					if (num2 > num)
					{
						num = num2;
					}
				}
				lock (_lock)
				{
					_recorded.Write(array, 0, dwBytesRecorded);
					if (num > _peak)
					{
						_peak = num;
					}
					if (num > _maxPeak)
					{
						_maxPeak = num;
					}
				}
			}
			if (_recording)
			{
				int session = _session;
				ThreadPool.QueueUserWorkItem((object? _) =>
				{
					Requeue(p1, session);
				});
			}
		}
		catch
		{
		}
	}

	private void Requeue(nint hdr, int session)
	{
		lock (_waveLock)
		{
			if (!_recording || session != _session || _hWaveIn == IntPtr.Zero || !_hdrPtrs.Contains(hdr))
			{
				return;
			}
			try
			{
				waveInUnprepareHeader(_hWaveIn, hdr, (uint)Marshal.SizeOf<WAVEHDR>());
				waveInPrepareHeader(_hWaveIn, hdr, (uint)Marshal.SizeOf<WAVEHDR>());
				waveInAddBuffer(_hWaveIn, hdr, (uint)Marshal.SizeOf<WAVEHDR>());
			}
			catch
			{
			}
		}
	}

	private void StopRecording()
	{
		if (!_recording && _hWaveIn == IntPtr.Zero)
		{
			return;
		}
		lock (_waveLock)
		{
			_recording = false;
			try
			{
				if (_hWaveIn != IntPtr.Zero)
				{
					waveInStop(_hWaveIn);
					waveInReset(_hWaveIn);
				}
			}
			catch
			{
			}
			CleanupWaveIn();
		}
		_btnStart.IsEnabled = true;
		_btnStop.IsEnabled = false;
		long length;
		bool flag;
		lock (_lock)
		{
			length = _recorded.Length;
			flag = length > 0;
		}
		_btnPlay.IsEnabled = flag;
		_btnSave.IsEnabled = flag;
		double value = (double)length / 2.0 / 16000.0;
		_timeText.Text = $"Đã thu: {value:0.0}s";
		_status.Text = (flag ? $"Đã thu {value:0.0} giây (Đỉnh tín hiệu: {(int)Math.Min(100.0, _maxPeak * 140.0)}%). Bấm '▶ Nghe lại đoạn vừa thu' để kiểm tra chất lượng âm thanh." : "Chưa thu được dữ liệu âm thanh nào.");
	}

	private void CleanupWaveIn()
	{
		try
		{
			if (_hWaveIn != IntPtr.Zero)
			{
				foreach (nint hdrPtr in _hdrPtrs)
				{
					try
					{
						waveInUnprepareHeader(_hWaveIn, hdrPtr, (uint)Marshal.SizeOf<WAVEHDR>());
					}
					catch
					{
					}
				}
				waveInClose(_hWaveIn);
				_hWaveIn = IntPtr.Zero;
			}
		}
		catch
		{
		}
		foreach (GCHandle hdrHandle in _hdrHandles)
		{
			try
			{
				if (hdrHandle.IsAllocated)
				{
					hdrHandle.Free();
				}
			}
			catch
			{
			}
		}
		foreach (GCHandle bufHandle in _bufHandles)
		{
			try
			{
				if (bufHandle.IsAllocated)
				{
					bufHandle.Free();
				}
			}
			catch
			{
			}
		}
		_hdrHandles.Clear();
		_bufHandles.Clear();
		_hdrPtrs.Clear();
	}

	private byte[] BuildWav()
	{
		byte[] array;
		lock (_lock)
		{
			array = _recorded.ToArray();
		}
		using MemoryStream memoryStream = new MemoryStream();
		using BinaryWriter binaryWriter = new BinaryWriter(memoryStream, Encoding.ASCII, leaveOpen: true);
		binaryWriter.Write(Encoding.ASCII.GetBytes("RIFF"));
		binaryWriter.Write(36 + array.Length);
		binaryWriter.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
		binaryWriter.Write(16);
		binaryWriter.Write((short)1);
		binaryWriter.Write((short)1);
		binaryWriter.Write(16000);
		binaryWriter.Write(32000);
		binaryWriter.Write((short)2);
		binaryWriter.Write((short)16);
		binaryWriter.Write(Encoding.ASCII.GetBytes("data"));
		binaryWriter.Write(array.Length);
		binaryWriter.Write(array);
		return memoryStream.ToArray();
	}

	private void PlayBack()
	{
		try
		{
			byte[] array = BuildWav();
			if (array.Length <= 44)
			{
				_status.Text = "Chưa có dữ liệu âm thanh để phát.";
				return;
			}
			new SoundPlayer(new MemoryStream(array)).Play();
			_status.Text = "♪ Đang phát lại đoạn thu âm từ RAM — hãy lắng nghe xem tiếng có rõ và trong không...";
		}
		catch (Exception ex)
		{
			_status.Text = L("Không phát được: ", "Could not play: ") + Diag.UserReason(ex);
		}
	}

	private void SaveWav()
	{
		try
		{
			SaveFileDialog saveFileDialog = new SaveFileDialog
			{
				Filter = "WAV audio (*.wav)|*.wav",
				FileName = "CA05-mic-test-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".wav",
				Title = "Lưu bản ghi micro"
			};
			if (saveFileDialog.ShowDialog() == true)
			{
				File.WriteAllBytes(saveFileDialog.FileName, BuildWav());
				_status.Text = "Đã lưu tệp WAV: " + saveFileDialog.FileName;
			}
		}
		catch (Exception ex)
		{
			_status.Text = L("Không lưu được: ", "Could not save: ") + Diag.UserReason(ex);
		}
	}

	private static string ErrorText(uint rc)
	{
		try
		{
			StringBuilder stringBuilder = new StringBuilder(256);
			if (waveInGetErrorText(rc, stringBuilder, (uint)stringBuilder.Capacity) == 0)
			{
				return stringBuilder.ToString();
			}
		}
		catch
		{
		}
		return "lỗi WinMM " + rc;
	}
}
