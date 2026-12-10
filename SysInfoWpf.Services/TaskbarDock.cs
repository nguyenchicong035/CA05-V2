using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using Accessibility;

namespace SysInfoWpf.Services;

internal static class TaskbarDock
{
	public struct RECT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;

		public int Width => Right - Left;

		public int Height => Bottom - Top;
	}

	private struct MONITORINFO
	{
		public int cbSize;

		public RECT rcMonitor;

		public RECT rcWork;

		public uint dwFlags;
	}

	public struct PlaceOutcome
	{
		public bool Placed;

		public int X;

		public int Y;

		public double Scale;

		public int TrayEdge;

		public int TaskbarLeft;

		public int TaskbarTop;

		public bool Horizontal;

		public bool EdgeKnown;

		public bool TaskbarFound;

		public bool Reserved;
	}

	private const uint MONITOR_DEFAULTTONEAREST = 2u;

	private static readonly nint HWND_TOPMOST = new IntPtr(-1);

	private const uint SWP_NOACTIVATE = 16u;

	private const uint SWP_SHOWWINDOW = 64u;

	private const uint SWP_NOOWNERZORDER = 512u;

	private static readonly nint HWND_TOP = IntPtr.Zero;

	private static volatile bool _uiaBusy;

	private static volatile int _uiaLeft = int.MinValue;

	private static volatile int _appRight = int.MinValue;

	private static volatile int _appBtnW;

	private static volatile bool _appCentered;

	private static volatile int _clusterLeft = int.MinValue;

	private static volatile int _leftReserved = int.MinValue;

	private static long _uiaAt = -1000000L;

	private static RECT _sigTb;

	private static RECT _sigNr;

	private static double _sigScale;

	private static volatile bool _scanDirty = true;

	private const int ScanMinMs = 350;

	private const int ScanIdleMs = 3000;

	private static readonly int[] FollowUpMs = new int[2] { 600, 1600 };

	private static long _followUpAt;

	private static int _followUpIdx;

	public static string LastDebug { get; private set; } = "";

	public static event Action AppEdgeChanged;

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern nint FindWindow(string className, string windowName);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern nint FindWindowEx(nint parent, nint childAfter, string className, string windowName);

	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(nint hwnd);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetWindowRect(nint hWnd, out RECT rect);

	[DllImport("user32.dll")]
	private static extern uint GetDpiForWindow(nint hWnd);

	[DllImport("user32.dll")]
	private static extern nint MonitorFromWindow(nint hWnd, uint flags);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFO info);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

	public static bool ApplyPosition(nint hwnd, bool childOfTaskbar, int x, int y, int w, int h)
	{
		if (hwnd == IntPtr.Zero)
		{
			return false;
		}
		return SetWindowPos(hwnd, childOfTaskbar ? HWND_TOP : HWND_TOPMOST, x, y, w, h, 592u);
	}

	public static bool TryGetTaskbar(out RECT tb, out bool horizontal, out nint hwnd)
	{
		tb = default;
		horizontal = true;
		hwnd = IntPtr.Zero;
		try
		{
			hwnd = FindWindow("Shell_TrayWnd", null);
			if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out tb))
			{
				return false;
			}
			if (tb.Width <= 0 || tb.Height <= 0)
			{
				return false;
			}
			horizontal = tb.Width >= tb.Height;
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static double GetScale(nint hwnd)
	{
		try
		{
			if (hwnd != IntPtr.Zero)
			{
				uint dpiForWindow = GetDpiForWindow(hwnd);
				if (dpiForWindow >= 48)
				{
					return (double)dpiForWindow / 96.0;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("TaskbarDock.Catch", ex);
		}
		return 1.0;
	}

	public static TaskbarEdge GetEdge()
	{
		try
		{
			if (!TryGetTaskbar(out var tb, out var _, out var hwnd))
			{
				return TaskbarEdge.Bottom;
			}
			MONITORINFO info = new MONITORINFO
			{
				cbSize = Marshal.SizeOf(typeof(MONITORINFO))
			};
			nint num = MonitorFromWindow(hwnd, 2u);
			if (num == IntPtr.Zero || !GetMonitorInfo(num, ref info))
			{
				return TaskbarEdge.Bottom;
			}
			return TrayPopupPlacement.EdgeOf(new Box(tb.Left, tb.Top, tb.Width, tb.Height), new Box(info.rcMonitor.Left, info.rcMonitor.Top, info.rcMonitor.Width, info.rcMonitor.Height));
		}
		catch (Exception ex)
		{
			Diag.Silent("TaskbarDock.GetEdge", ex);
			return TaskbarEdge.Bottom;
		}
	}

	public static bool TryGetThicknessDip(out double dip)
	{
		dip = 0.0;
		if (!TryGetTaskbar(out var tb, out var horizontal, out var hwnd))
		{
			return false;
		}
		dip = (double)(horizontal ? tb.Height : tb.Width) / GetScale(hwnd);
		return true;
	}

	public static int GapPx(double scale)
	{
		return TaskbarDockGeometry.GapPx(scale);
	}

	public static bool TryGetScale(out double scale)
	{
		scale = 1.0;
		try
		{
			if (TryGetTaskbar(out var _, out var _, out var hwnd))
			{
				scale = GetScale(hwnd);
				return true;
			}
		}
		catch (Exception)
		{
		}
		return false;
	}

	private static bool IsTaskbarShown(nint tray, RECT tb, bool horiz, double scale)
	{
		try
		{
			nint num = MonitorFromWindow(tray, 2u);
			MONITORINFO info = new MONITORINFO
			{
				cbSize = Marshal.SizeOf(typeof(MONITORINFO))
			};
			if (num == IntPtr.Zero || !GetMonitorInfo(num, ref info))
			{
				return true;
			}
			int num2 = Math.Max(tb.Left, info.rcMonitor.Left);
			int num3 = Math.Min(tb.Right, info.rcMonitor.Right);
			int num4 = Math.Max(tb.Top, info.rcMonitor.Top);
			int num5 = Math.Min(tb.Bottom, info.rcMonitor.Bottom);
			if (num3 <= num2 || num5 <= num4)
			{
				return false;
			}
			return (horiz ? (num5 - num4) : (num3 - num2)) >= (int)Math.Round(20.0 * scale);
		}
		catch (Exception)
		{
			return true;
		}
	}

	public static bool TryPlace(int w, int h, out int x, out int y, out double scale)
	{
		PlaceOutcome placeOutcome = TryPlaceEx(w, h);
		x = placeOutcome.X;
		y = placeOutcome.Y;
		scale = placeOutcome.Scale;
		return placeOutcome.Placed;
	}

	public static PlaceOutcome TryPlaceEx(int w, int h)
	{
		PlaceOutcome result = default;
		try
		{
			if (!TryGetTaskbar(out var tb, out var horizontal, out var hwnd))
			{
				return result;
			}
			result.TaskbarFound = true;
			result.TaskbarLeft = tb.Left;
			result.TaskbarTop = tb.Top;
			result.Horizontal = horizontal;
			result.Scale = GetScale(hwnd);
			if (!IsTaskbarShown(hwnd, tb, horizontal, result.Scale))
			{
				return result;
			}
			int num = (result.TrayEdge = TrayEdge(hwnd, tb, horizontal, result.Scale, out var known));
			result.EdgeKnown = known;
			if (!known)
			{
				return result;
			}
			int num2 = tb.Left;
			int num3 = 0;
			if (horizontal)
			{
				int appRight = _appRight;
				if (appRight != int.MinValue && appRight >= tb.Left && appRight <= tb.Right)
				{
					int num4 = Math.Max(TaskbarDockGeometry.GapPx(result.Scale), (int)Math.Round(10.0 * result.Scale));
					num2 = Math.Max(tb.Left, Math.Min(num, appRight + num4));
					int appBtnW = _appBtnW;
					if (appBtnW > 0)
					{
						num3 = (_appCentered ? ((appBtnW + 1) / 2) : appBtnW);
					}
				}
			}
			if (num3 > 0 && num2 + num3 < num && TaskbarDockGeometry.Place(num2 + num3, tb.Top, tb.Right, tb.Bottom, horizontal, num, w, h, result.Scale, out var x, out var y))
			{
				result.TaskbarLeft = num2 + num3;
				result.Placed = true;
				result.Reserved = true;
				result.X = x;
				result.Y = y;
				return result;
			}
			result.TaskbarLeft = num2;
			if (!TaskbarDockGeometry.Place(num2, tb.Top, tb.Right, tb.Bottom, horizontal, num, w, h, result.Scale, out x, out y))
			{
				return result;
			}
			result.Placed = true;
			result.Reserved = num3 == 0;
			result.X = x;
			result.Y = y;
			return result;
		}
		catch (Exception ex)
		{
			Diag.Silent("TaskbarDock.TryPlace", ex);
			return result;
		}
	}

	public static PlaceOutcome TryPlaceLeft(int w, int h)
	{
		PlaceOutcome result = default;
		try
		{
			if (!TryGetTaskbar(out var tb, out var horizontal, out var hwnd))
			{
				return result;
			}
			result.TaskbarFound = true;
			result.Horizontal = horizontal;
			result.TaskbarLeft = tb.Left;
			result.TaskbarTop = tb.Top;
			result.Scale = GetScale(hwnd);
			if (!horizontal || !IsTaskbarShown(hwnd, tb, horizontal, result.Scale))
			{
				return result;
			}
			int clusterLeft = _clusterLeft;
			int leftReserved = _leftReserved;
			if (clusterLeft == int.MinValue || clusterLeft <= tb.Left || clusterLeft > tb.Right)
			{
				return result;
			}
			int leftBound = ((leftReserved != int.MinValue && leftReserved >= tb.Left && leftReserved < clusterLeft) ? leftReserved : tb.Left);
			int appBtnW = _appBtnW;
			int reservePx = ((_appCentered && appBtnW > 0) ? ((appBtnW + 1) / 2) : 0);
			result.EdgeKnown = true;
			result.TrayEdge = clusterLeft;
			if (!TaskbarDockGeometry.PlaceLeft(leftBound, tb.Top, tb.Bottom, clusterLeft, w, h, result.Scale, reservePx, out var x, out var y))
			{
				return result;
			}
			result.Placed = true;
			result.X = x;
			result.Y = y;
			return result;
		}
		catch (Exception ex)
		{
			Diag.Silent("TaskbarDock.TryPlaceLeft", ex);
			return result;
		}
	}

	public static void Invalidate()
	{
		_uiaAt = -1000000L;
		_appRight = int.MinValue;
		_scanDirty = true;
	}

	public static void Nudge()
	{
		_scanDirty = true;
	}

	private static int TrayEdge(nint tray, RECT tb, bool horiz, double scale, out bool known)
	{
		known = false;
		int num = int.MinValue;
		RECT rect = default;
		try
		{
			nint num2 = FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
			if (num2 == IntPtr.Zero || !GetWindowRect(num2, out rect))
			{
				rect = default;
			}
			else if (horiz)
			{
				if (rect.Width > 40 && (double)rect.Width < (double)tb.Width * 0.6 && rect.Bottom > tb.Top && rect.Top < tb.Bottom && rect.Left >= tb.Left && rect.Left < tb.Right)
				{
					num = rect.Left;
				}
			}
			else if (rect.Height > 40 && (double)rect.Height < (double)tb.Height * 0.6 && rect.Right > tb.Left && rect.Left < tb.Right && rect.Top >= tb.Top && rect.Top < tb.Bottom)
			{
				num = rect.Top;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("TaskbarDock.Catch", ex);
		}
		if (horiz && num != int.MinValue && Environment.OSVersion.Version.Build < 22000)
		{
			try
			{
				nint num3 = FindWindowEx(tray, IntPtr.Zero, "ReBarWindow32", null);
				nint num4 = ((num3 == IntPtr.Zero) ? IntPtr.Zero : FindWindowEx(num3, IntPtr.Zero, "MSTaskSwWClass", null));
				if (num4 != IntPtr.Zero && IsWindowVisible(num4) && GetWindowRect(num4, out var rect2) && rect2.Width > 40 && rect2.Bottom > tb.Top && rect2.Top < tb.Bottom && rect2.Right > tb.Left && rect2.Right < num - (int)(8.0 * scale))
				{
					num = rect2.Right;
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("TaskbarDock.Deskband", ex2);
			}
		}
		if (horiz)
		{
			ScanAsync(tray, tb, rect, scale, num != int.MinValue, Environment.TickCount64);
		}
		int num5 = (horiz ? _uiaLeft : int.MinValue);
		bool flag = num5 != int.MinValue && ((!horiz) ? (num5 >= tb.Top && num5 <= tb.Bottom) : (num5 >= tb.Left && num5 <= tb.Right));
		int result;
		if (num != int.MinValue)
		{
			known = true;
			result = num;
			if (flag && num5 < num && num - num5 <= (int)(96.0 * scale))
			{
				result = num5;
			}
		}
		else if (flag)
		{
			known = true;
			result = num5;
		}
		else
		{
			result = (horiz ? tb.Right : tb.Bottom);
		}
		LastDebug = "TrayNotifyWnd=" + ((num == int.MinValue) ? "n/a" : num.ToString()) + " UIA=" + ((num5 == int.MinValue) ? "n/a" : num5.ToString()) + " edge=" + result + " known=" + (known ? "yes" : "no") + " scale=" + scale.ToString("0.00", CultureInfo.InvariantCulture);
		return result;
	}

	private static bool SameRect(RECT a, RECT b)
	{
		if (a.Left == b.Left && a.Top == b.Top && a.Right == b.Right)
		{
			return a.Bottom == b.Bottom;
		}
		return false;
	}

	private static void ScanAsync(nint tray, RECT tb, RECT nr, double scale, bool notifyKnown, long now)
	{
		if (_uiaBusy || tray == IntPtr.Zero)
		{
			return;
		}
		long num = now - _uiaAt;
		if (num < 350)
		{
			return;
		}
		bool num2 = !SameRect(tb, _sigTb) || !SameRect(nr, _sigNr) || Math.Abs(scale - _sigScale) > 0.001;
		bool flag = !notifyKnown && _uiaLeft == int.MinValue;
		bool flag2 = _followUpAt > 0 && now >= _followUpAt;
		if (!num2 && !_scanDirty && !flag && !flag2 && num < 3000)
		{
			return;
		}
		if (flag2)
		{
			_followUpIdx++;
			_followUpAt = ((_followUpIdx < FollowUpMs.Length) ? (now + FollowUpMs[_followUpIdx] - FollowUpMs[_followUpIdx - 1]) : 0);
		}
		else
		{
			_followUpIdx = 0;
			_followUpAt = now + FollowUpMs[0];
		}
		_sigTb = tb;
		_sigNr = nr;
		_sigScale = scale;
		_scanDirty = false;
		_uiaBusy = true;
		_uiaAt = now;
		int tbL = tb.Left;
		int tbT = tb.Top;
		int tbR = tb.Right;
		int tbB = tb.Bottom;
		Task.Run(() =>
		{
			try
			{
				CacheRequest cacheRequest = new CacheRequest();
				cacheRequest.Add(AutomationElement.ClassNameProperty);
				cacheRequest.Add(AutomationElement.BoundingRectangleProperty);
				cacheRequest.Add(AutomationElement.ProcessIdProperty);
				cacheRequest.TreeScope = TreeScope.Element;
				AutomationElementCollection automationElementCollection;
				using (cacheRequest.Activate())
				{
					automationElementCollection = AutomationElement.FromHandle(tray).FindAll(TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
				}
				int num3 = tbR - tbL;
				int num4 = tbL + num3 / 2;
				int num5 = int.MaxValue;
				List<Rect> list = new List<Rect>();
				List<Rect> list2 = new List<Rect>();
				int processId = Environment.ProcessId;
				foreach (AutomationElement item2 in automationElementCollection)
				{
					string text;
					Rect item;
					int num6;
					try
					{
						text = ((string)item2.GetCachedPropertyValue(AutomationElement.ClassNameProperty)) ?? "";
						item = (Rect)item2.GetCachedPropertyValue(AutomationElement.BoundingRectangleProperty);
						num6 = (int)item2.GetCachedPropertyValue(AutomationElement.ProcessIdProperty);
					}
					catch (Exception)
					{
						continue;
					}
					bool flag3 = text == "ReBarWindow32" || text == "TrayNotifyWnd" || text.StartsWith("MSTask", StringComparison.Ordinal);
					if (num6 != processId && !flag3 && !text.StartsWith("SystemTray.", StringComparison.Ordinal) && !item.IsEmpty && item.Width > 0.0 && item.Height > 0.0 && item.Width <= (double)num3 * 0.4 && item.Bottom > (double)tbT && item.Top < (double)tbB)
					{
						list2.Add(item);
					}
					if ((text.StartsWith("Taskbar.", StringComparison.Ordinal) || text.IndexOf("TaskListButton", StringComparison.Ordinal) >= 0) && !item.IsEmpty && item.Width > 0.0 && item.Height > 0.0 && item.Width <= (double)num3 * 0.4 && item.Bottom > (double)tbT && item.Top < (double)tbB)
					{
						list.Add(item);
					}
					if (text.StartsWith("SystemTray.", StringComparison.Ordinal) && !item.IsEmpty && !(item.Width <= 0.0) && !(item.Height <= 0.0) && !(item.Width > (double)num3 * 0.4) && !(item.Left < (double)num4) && !(item.Right > (double)(tbR + 2)) && !(item.Bottom <= (double)tbT) && !(item.Top >= (double)tbB))
					{
						num5 = Math.Min(num5, (int)Math.Floor(item.Left));
					}
				}
				int uiaLeft = _uiaLeft;
				int appRight = _appRight;
				_uiaLeft = ((num5 == int.MaxValue) ? int.MinValue : num5);
				int num7 = ((num5 == int.MaxValue) ? int.MaxValue : (num5 + 2));
				int num8 = int.MinValue;
				int num9 = int.MaxValue;
				List<int> list3 = new List<int>();
				foreach (Rect item3 in list)
				{
					if (!(item3.Right > (double)num7))
					{
						num8 = Math.Max(num8, (int)Math.Ceiling(item3.Right));
						num9 = Math.Min(num9, (int)Math.Floor(item3.Left));
						if (item3.Width >= 24.0 && item3.Width <= 200.0)
						{
							list3.Add((int)Math.Round(item3.Width));
						}
					}
				}
				if (num8 == int.MinValue && TryMsaaAppButtons(tray, num7, list3, out var right, out var left))
				{
					num8 = right;
					num9 = Math.Min(num9, left);
				}
				_appRight = num8;
				if (list3.Count > 0)
				{
					list3.Sort();
					_appBtnW = list3[list3.Count / 2];
				}
				_appCentered = num9 != int.MaxValue && (double)(num9 - tbL) > (double)num3 * 0.15;
				int clusterLeft = _clusterLeft;
				int leftReserved = _leftReserved;
				int num10 = num9;
				int num11 = int.MinValue;
				if (num10 != int.MaxValue)
				{
					int num12 = (int)Math.Ceiling(16.0 * scale);
					bool flag4 = true;
					while (flag4)
					{
						flag4 = false;
						foreach (Rect item4 in list2)
						{
							if (item4.Left < (double)num10 && item4.Right >= (double)(num10 - num12))
							{
								num10 = (int)Math.Floor(item4.Left);
								flag4 = true;
							}
						}
					}
					foreach (Rect item5 in list2)
					{
						if (item5.Right < (double)num10)
						{
							num11 = Math.Max(num11, (int)Math.Ceiling(item5.Right));
						}
					}
				}
				_clusterLeft = ((num10 == int.MaxValue) ? int.MinValue : num10);
				_leftReserved = num11;
				if (_appRight != appRight || _uiaLeft != uiaLeft || _clusterLeft != clusterLeft || _leftReserved != leftReserved)
				{
					AppEdgeChanged?.Invoke();
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("TaskbarDock.Catch", ex2);
			}
			finally
			{
				_uiaBusy = false;
			}
		});
	}

	[DllImport("oleacc.dll")]
	private static extern int AccessibleObjectFromWindow(nint hwnd, uint id, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object acc);

	[DllImport("oleacc.dll")]
	private static extern int AccessibleChildren(IAccessible parent, int start, int count, [Out] object[] children, out int obtained);

	private static bool TryMsaaAppButtons(nint tray, int trayLimit, List<int> widths, out int right, out int left)
	{
		right = int.MinValue;
		left = int.MaxValue;
		try
		{
			nint num = FindWindowEx(tray, IntPtr.Zero, "ReBarWindow32", null);
			nint num2 = ((num == IntPtr.Zero) ? IntPtr.Zero : FindWindowEx(num, IntPtr.Zero, "MSTaskSwWClass", null));
			nint num3 = ((num2 == IntPtr.Zero) ? IntPtr.Zero : FindWindowEx(num2, IntPtr.Zero, "MSTaskListWClass", null));
			if (num3 == IntPtr.Zero)
			{
				return false;
			}
			Guid iid = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");
			if (AccessibleObjectFromWindow(num3, 4294967292u, ref iid, out var acc) != 0 || !(acc is IAccessible { accChildCount: var accChildCount } accessible))
			{
				return false;
			}
			if (accChildCount <= 0 || accChildCount > 500)
			{
				return false;
			}
			object[] array = new object[accChildCount];
			if (AccessibleChildren(accessible, 0, accChildCount, array, out var obtained) != 0)
			{
				return false;
			}
			for (int i = 0; i < obtained; i++)
			{
				int pxLeft;
				int pcxWidth;
				int pcyHeight;
				object obj;
				try
				{
					int pyTop;
					if (array[i] is IAccessible accessible2)
					{
						accessible2.accLocation(out pxLeft, out pyTop, out pcxWidth, out pcyHeight, 0);
						obj = accessible2.get_accRole((object)0);
					}
					else
					{
						int num4 = Convert.ToInt32(array[i]);
						accessible.accLocation(out pxLeft, out pyTop, out pcxWidth, out pcyHeight, num4);
						obj = accessible.get_accRole((object)num4);
					}
				}
				catch (Exception)
				{
					continue;
				}
				if (pcxWidth > 0 && pcyHeight > 0 && (!(obj is int num5) || num5 != 59) && pxLeft + pcxWidth <= trayLimit)
				{
					right = Math.Max(right, pxLeft + pcxWidth);
					left = Math.Min(left, pxLeft);
					if (pcxWidth >= 24 && pcxWidth <= 200)
					{
						widths.Add(pcxWidth);
					}
				}
			}
			return right != int.MinValue;
		}
		catch (Exception ex2)
		{
			Diag.Silent("TaskbarDock.Msaa", ex2);
			return false;
		}
	}
}
