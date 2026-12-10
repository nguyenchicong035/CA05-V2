using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using SysInfoWpf.Services;

namespace SysInfoWpf.Controls;

public static class DialogSizing
{
	private struct SizingRect
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private struct SizingMonitorInfo
	{
		public int cbSize;

		public SizingRect rcMonitor;

		public SizingRect rcWork;

		public uint dwFlags;
	}

	private struct SizingPoint
	{
		public int X;

		public int Y;
	}

	private struct SizingMinMaxInfo
	{
		public SizingPoint ptReserved;

		public SizingPoint ptMaxSize;

		public SizingPoint ptMaxPosition;

		public SizingPoint ptMinTrackSize;

		public SizingPoint ptMaxTrackSize;
	}

	private struct SizingWindowPos
	{
		public nint hwnd;

		public nint hwndInsertAfter;

		public int x;

		public int y;

		public int cx;

		public int cy;

		public uint flags;
	}

	public const double DialogShare = 0.92;

	public const double DefaultMinWidth = 480.0;

	public const double DefaultMinHeight = 420.0;

	private const uint MONITOR_DEFAULTTONEAREST = 2u;

	private const int WM_GETMINMAXINFO = 36;

	private const int WM_WINDOWPOSCHANGED = 71;

	private const int WM_SYSCOMMAND = 274;

	private const int WM_EXITSIZEMOVE = 562;

	private const int SC_SIZE = 61440;

	private const uint SWP_NOSIZE = 1u;

	private static readonly DependencyProperty IsMaxHookedProperty = DependencyProperty.RegisterAttached("DialogSizing_IsMaxHooked", typeof(bool), typeof(DialogSizing), new PropertyMetadata(false));

	private static readonly DependencyProperty IsClampedProperty = DependencyProperty.RegisterAttached("DialogSizing_IsClamped", typeof(bool), typeof(DialogSizing), new PropertyMetadata(false));

	private static readonly DependencyProperty IsMinClampedProperty = DependencyProperty.RegisterAttached("DialogSizing_IsMinClamped", typeof(bool), typeof(DialogSizing), new PropertyMetadata(false));

	private static readonly DependencyProperty IsDialogAppliedProperty = DependencyProperty.RegisterAttached("DialogSizing_IsDialogApplied", typeof(bool), typeof(DialogSizing), new PropertyMetadata(false));

	[DllImport("user32.dll")]
	private static extern nint MonitorFromWindow(nint hwnd, uint flags);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetMonitorInfo(nint hMonitor, ref SizingMonitorInfo info);

	public static Rect GetWorkAreaDips(Window w)
	{
		try
		{
			nint num = IntPtr.Zero;
			try
			{
				if (w != null)
				{
					num = new WindowInteropHelper(w).Handle;
				}
			}
			catch (Exception)
			{
			}
			if (num == IntPtr.Zero && w?.Owner != null)
			{
				try
				{
					num = new WindowInteropHelper(w.Owner).Handle;
				}
				catch (Exception)
				{
				}
			}
			if (num != IntPtr.Zero)
			{
				nint num2 = MonitorFromWindow(num, 2u);
				if (num2 != IntPtr.Zero)
				{
					SizingMonitorInfo info = new SizingMonitorInfo
					{
						cbSize = Marshal.SizeOf(typeof(SizingMonitorInfo))
					};
					if (GetMonitorInfo(num2, ref info))
					{
						PresentationSource presentationSource = null;
						try
						{
							presentationSource = ((w != null) ? PresentationSource.FromVisual(w) : null);
						}
						catch (Exception)
						{
						}
						if (presentationSource == null && w?.Owner != null)
						{
							try
							{
								presentationSource = PresentationSource.FromVisual(w.Owner);
							}
							catch (Exception)
							{
							}
						}
						if (presentationSource?.CompositionTarget != null)
						{
							Matrix transformFromDevice = presentationSource.CompositionTarget.TransformFromDevice;
							Point point = transformFromDevice.Transform(new Point(info.rcWork.Left, info.rcWork.Top));
							Point point2 = transformFromDevice.Transform(new Point(info.rcWork.Right, info.rcWork.Bottom));
							if (point2.X > point.X && point2.Y > point.Y)
							{
								return new Rect(point, point2);
							}
						}
					}
				}
			}
		}
		catch (Exception)
		{
		}
		return SystemParameters.WorkArea;
	}

	public static void RefreshMaxBounds(Window w)
	{
		if (w == null)
		{
			return;
		}
		try
		{
			if (w.WindowState == WindowState.Maximized)
			{
				w.MaxWidth = double.PositiveInfinity;
				w.MaxHeight = double.PositiveInfinity;
				return;
			}
			Rect workAreaDips = GetWorkAreaDips(w);
			if (workAreaDips.Width > 0.0 && workAreaDips.Height > 0.0)
			{
				w.MaxWidth = Math.Max(w.MinWidth, Math.Floor(workAreaDips.Width * 0.92));
				w.MaxHeight = Math.Max(w.MinHeight, Math.Floor(workAreaDips.Height * 0.92));
			}
		}
		catch (Exception)
		{
		}
	}

	public static void ClampMaxSize(Window w)
	{
		if (w == null || (bool)w.GetValue(IsClampedProperty))
		{
			return;
		}
		w.SetValue(IsClampedProperty, true);
		w.SourceInitialized += (object? s, EventArgs e) =>
		{
			RefreshMaxBounds(w);
			HookMaximizeToWorkArea(w);
		};
		w.StateChanged += (object? s, EventArgs e) =>
		{
			RefreshMaxBounds(w);
		};
		w.DpiChanged += (object s, DpiChangedEventArgs e) =>
		{
			w.Dispatcher.BeginInvoke((Action)(() =>
			{
				RefreshMaxBounds(w);
			}));
		};
		try
		{
			if (new WindowInteropHelper(w).Handle != IntPtr.Zero)
			{
				RefreshMaxBounds(w);
				HookMaximizeToWorkArea(w);
			}
		}
		catch (Exception)
		{
		}
	}

	public static void HookMaximizeToWorkArea(Window w)
	{
		if (w == null || (bool)w.GetValue(IsMaxHookedProperty))
		{
			return;
		}
		try
		{
			nint handle = new WindowInteropHelper(w).Handle;
			if (handle == IntPtr.Zero)
			{
				return;
			}
			HwndSource hwndSource = HwndSource.FromHwnd(handle);
			if (hwndSource == null)
			{
				return;
			}
			w.SetValue(IsMaxHookedProperty, true);
			bool userSizing = false;
			hwndSource.AddHook(delegate(nint h, int msg, nint wParam, nint lParam, ref bool handled)
			{
				if (msg == 274)
				{
					userSizing = (int)(((IntPtr)wParam).ToInt64() & 0xFFF0) == 61440;
				}
				else if (msg == 562)
				{
					userSizing = false;
				}
				else if (msg == 36 && lParam != IntPtr.Zero)
				{
					try
					{
						if (FillMinMaxInfo(w, h, lParam, userSizing))
						{
							handled = true;
						}
					}
					catch (Exception)
					{
					}
				}
				else if (msg == 71 && lParam != IntPtr.Zero && !userSizing && w.WindowState == WindowState.Normal)
				{
					try
					{
						SizingWindowPos sizingWindowPos = (SizingWindowPos)Marshal.PtrToStructure(lParam, typeof(SizingWindowPos));
						if ((sizingWindowPos.flags & 1) == 0 && sizingWindowPos.cx > 0 && sizingWindowPos.cy > 0)
						{
							Matrix matrix = PresentationSource.FromVisual(w)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
							double dw = (double)sizingWindowPos.cx * matrix.M11;
							double dh = (double)sizingWindowPos.cy * matrix.M22;
							if ((!double.IsInfinity(w.MaxWidth) && dw > w.MaxWidth + 1.0) || (!double.IsInfinity(w.MaxHeight) && dh > w.MaxHeight + 1.0))
							{
								w.Dispatcher.BeginInvoke((Action)(() =>
								{
									if (w.WindowState == WindowState.Normal)
									{
										if (!double.IsInfinity(w.MaxWidth))
										{
											w.MaxWidth = Math.Max(w.MaxWidth, Math.Ceiling(dw));
										}
										if (!double.IsInfinity(w.MaxHeight))
										{
											w.MaxHeight = Math.Max(w.MaxHeight, Math.Ceiling(dh));
										}
									}
								}));
							}
						}
					}
					catch (Exception)
					{
					}
				}
				return IntPtr.Zero;
			});
		}
		catch (Exception)
		{
		}
	}

	private static bool FillMinMaxInfo(Window w, nint hwnd, nint lParam, bool userSizing)
	{
		nint num = MonitorFromWindow(hwnd, 2u);
		if (num == IntPtr.Zero)
		{
			return false;
		}
		SizingMonitorInfo info = new SizingMonitorInfo
		{
			cbSize = Marshal.SizeOf(typeof(SizingMonitorInfo))
		};
		if (!GetMonitorInfo(num, ref info))
		{
			return false;
		}
		SizingMinMaxInfo structure = (SizingMinMaxInfo)Marshal.PtrToStructure(lParam, typeof(SizingMinMaxInfo));
		double num2 = 1.0;
		double num3 = 1.0;
		try
		{
			PresentationSource presentationSource = PresentationSource.FromVisual(w);
			if (presentationSource?.CompositionTarget != null)
			{
				Matrix transformToDevice = presentationSource.CompositionTarget.TransformToDevice;
				if (transformToDevice.M11 > 0.0)
				{
					num2 = transformToDevice.M11;
				}
				if (transformToDevice.M22 > 0.0)
				{
					num3 = transformToDevice.M22;
				}
			}
		}
		catch (Exception)
		{
		}
		int num4 = info.rcWork.Right - info.rcWork.Left;
		int num5 = info.rcWork.Bottom - info.rcWork.Top;
		if (num4 <= 0 || num5 <= 0)
		{
			return false;
		}
		if (w.WindowStyle == WindowStyle.None)
		{
			structure.ptMaxPosition.X = info.rcWork.Left - info.rcMonitor.Left;
			structure.ptMaxPosition.Y = info.rcWork.Top - info.rcMonitor.Top;
			structure.ptMaxSize.X = num4;
			structure.ptMaxSize.Y = num5;
		}
		if (w.MinWidth > 0.0 && !double.IsInfinity(w.MinWidth))
		{
			structure.ptMinTrackSize.X = Math.Max(structure.ptMinTrackSize.X, (int)Math.Ceiling(w.MinWidth * num2));
		}
		if (w.MinHeight > 0.0 && !double.IsInfinity(w.MinHeight))
		{
			structure.ptMinTrackSize.Y = Math.Max(structure.ptMinTrackSize.Y, (int)Math.Ceiling(w.MinHeight * num3));
		}
		int val = ((double.IsInfinity(w.MaxWidth) || double.IsNaN(w.MaxWidth)) ? structure.ptMaxTrackSize.X : ((int)Math.Floor(w.MaxWidth * num2)));
		int val2 = ((double.IsInfinity(w.MaxHeight) || double.IsNaN(w.MaxHeight)) ? structure.ptMaxTrackSize.Y : ((int)Math.Floor(w.MaxHeight * num3)));
		if (!userSizing || w.WindowState == WindowState.Maximized)
		{
			val = Math.Max(val, structure.ptMaxSize.X);
			val2 = Math.Max(val2, structure.ptMaxSize.Y);
		}
		structure.ptMaxTrackSize.X = Math.Max(val, structure.ptMinTrackSize.X);
		structure.ptMaxTrackSize.Y = Math.Max(val2, structure.ptMinTrackSize.Y);
		Marshal.StructureToPtr(structure, lParam, fDeleteOld: false);
		return true;
	}

	public static void ClampMinSize(Window w)
	{
		if (w == null || (bool)w.GetValue(IsMinClampedProperty))
		{
			return;
		}
		w.SetValue(IsMinClampedProperty, true);
		w.SourceInitialized += (object? s, EventArgs e) =>
		{
			RefreshMinSize(w);
		};
		try
		{
			if (new WindowInteropHelper(w).Handle != IntPtr.Zero)
			{
				RefreshMinSize(w);
			}
		}
		catch (Exception)
		{
		}
	}

	private static void RefreshMinSize(Window w)
	{
		if (w == null)
		{
			return;
		}
		try
		{
			Rect workAreaDips = GetWorkAreaDips(w);
			if (workAreaDips.Width > 0.0 && workAreaDips.Height > 0.0)
			{
				if (!double.IsNaN(w.MinWidth) && w.MinWidth > 0.0)
				{
					w.MinWidth = Math.Min(w.MinWidth, Math.Floor(workAreaDips.Width * 0.92));
				}
				if (!double.IsNaN(w.MinHeight) && w.MinHeight > 0.0)
				{
					w.MinHeight = Math.Min(w.MinHeight, Math.Floor(workAreaDips.Height * 0.92));
				}
			}
		}
		catch (Exception)
		{
		}
	}

	public static void ApplyDialog(Window w, double preferredWidth, double preferredHeight, double minWidth = 480.0, double minHeight = 420.0)
	{
		if (w != null && !(bool)w.GetValue(IsDialogAppliedProperty))
		{
			w.SetValue(IsDialogAppliedProperty, true);
			w.ResizeMode = ResizeMode.CanResizeWithGrip;
			w.SizeToContent = SizeToContent.Manual;
			w.MinWidth = minWidth;
			w.MinHeight = minHeight;
			w.Width = preferredWidth;
			w.Height = preferredHeight;
			w.WindowStartupLocation = WindowStartupLocation.Manual;
			w.SourceInitialized += (object? s, EventArgs e) =>
			{
				FitOnShow(w, minWidth, minHeight);
				HookMaximizeToWorkArea(w);
			};
			w.StateChanged += (object? s, EventArgs e) =>
			{
				RefreshMaxBounds(w);
			};
		}
	}

	private static void FitOnShow(Window w, double minWidth, double minHeight)
	{
		try
		{
			Rect workAreaDips = GetWorkAreaDips(w);
			if (workAreaDips.Width > 0.0 && workAreaDips.Height > 0.0)
			{
				WindowFit.Result result = WindowFit.Compute(workAreaDips.Left, workAreaDips.Top, workAreaDips.Width, workAreaDips.Height, w.Width, w.Height, double.NaN, double.NaN, center: true, minWidth, minHeight, 0.92);
				w.MinWidth = result.MinWidth;
				w.MinHeight = result.MinHeight;
				w.Width = result.Width;
				w.Height = result.Height;
				w.Left = result.Left;
				w.Top = result.Top;
				RefreshMaxBounds(w);
			}
		}
		catch (Exception)
		{
		}
	}
}
