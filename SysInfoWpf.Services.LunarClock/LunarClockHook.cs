using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;

namespace SysInfoWpf.Services.LunarClock;

internal sealed class LunarClockHook : IDisposable
{
	private delegate nint LowLevelMouseProc(int code, nint wParam, nint lParam);

	private struct MSLLHOOKSTRUCT
	{
		public POINT pt;

		public uint mouseData;

		public uint flags;

		public uint time;

		public nint extra;
	}

	private struct MSG
	{
		public nint hwnd;

		public uint message;

		public nint wParam;

		public nint lParam;

		public uint time;

		public POINT pt;
	}

	private delegate void WinEventProc(nint hook, uint evt, nint hwnd, int idObject, int idChild, uint thread, uint time);

	private delegate bool EnumProc(nint hwnd, nint lParam);

	private struct POINT
	{
		public int X;

		public int Y;
	}

	private struct RECT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private readonly Func<Rect, bool> _onClockClick;

	private readonly Dispatcher _ui;

	private WinEventProc _proc;

	private nint _hook;

	private Timer _scan;

	private volatile Rect[] _uiaClocks = Array.Empty<Rect>();

	private int _scanning;

	private readonly Action _onOtherForeground;

	private readonly Action _onFlyoutGone;

	private long _shownAt;

	private Thread _llThread;

	private uint _llThreadId;

	private LowLevelMouseProc _llProc;

	private volatile bool _swallowUp;

	private volatile Rect[] _legacyClocks = Array.Empty<Rect>();

	private long _ignoreOtherUntil;

	private const string IslandClass = "XamlExplorerHostIslandWindow";

	private const uint EVENT_SYSTEM_FOREGROUND = 3u;

	private const uint WINEVENT_OUTOFCONTEXT = 0u;

	private const uint WINEVENT_SKIPOWNPROCESS = 2u;

	private const uint PROCESS_QUERY_LIMITED_INFORMATION = 4096u;

	private const int SW_HIDE = 0;

	private const int SW_SHOWNA = 8;

	private const int VK_LWIN = 91;

	private const int VK_RWIN = 92;

	private const byte VK_ESCAPE = 27;

	private const uint KEYEVENTF_KEYUP = 2u;

	private const int WH_MOUSE_LL = 14;

	private const int WM_LBUTTONDOWN = 513;

	private const int WM_LBUTTONUP = 514;

	private const uint WM_QUIT = 18u;

	public LunarClockHook(Func<Rect, bool> onClockClick, Action onOtherForeground = null, Action onFlyoutGone = null)
	{
		_onClockClick = onClockClick;
		_onOtherForeground = onOtherForeground;
		_onFlyoutGone = onFlyoutGone;
		_ui = Dispatcher.CurrentDispatcher;
	}

	private void OtherForeground()
	{
		if (_onOtherForeground == null || Environment.TickCount64 - Interlocked.Read(in _shownAt) < 600 || Environment.TickCount64 < Interlocked.Read(in _ignoreOtherUntil))
		{
			return;
		}
		_ui.BeginInvoke((Action)(() =>
		{
			try
			{
				_onOtherForeground();
			}
			catch (Exception ex)
			{
				Diag.Silent("LunarClockHook.Other", ex);
			}
		}));
	}

	public bool Start()
	{
		_proc = OnForeground;
		_hook = SetWinEventHook(3u, 3u, IntPtr.Zero, _proc, 0u, 0u, 2u);
		if (_hook == IntPtr.Zero)
		{
			return false;
		}
		RestoreHiddenFlyouts();
		_scan = new Timer((object? _) =>
		{
			RescanUia();
		}, null, 0, -1);
		StartMouseHook();
		return true;
	}

	public void Dispose()
	{
		try
		{
			_scan?.Dispose();
		}
		catch (Exception)
		{
		}
		StopMouseHook();
		if (_hook != IntPtr.Zero)
		{
			UnhookWinEvent(_hook);
			_hook = IntPtr.Zero;
		}
		RestoreHiddenFlyouts();
	}

	private void StartMouseHook()
	{
		_llThread = new Thread(() =>
		{
			_llThreadId = GetCurrentThreadId();
			_llProc = OnLowLevelMouse;
			nint num = SetWindowsHookEx(14, _llProc, GetModuleHandle(null), 0u);
			if (num == IntPtr.Zero)
			{
				Diag.Log("LunarClock", "Warn", "Không gắn được móc chuột (dùng cách dự phòng: ẩn khay Windows sau khi mở)");
				return;
			}
			try
			{
				MSG m;
				while (GetMessage(out m, IntPtr.Zero, 0u, 0u) > 0)
				{
				}
			}
			finally
			{
				UnhookWindowsHookEx(num);
			}
		})
		{
			IsBackground = true,
			Name = "LunarClock.MouseHook"
		};
		_llThread.Start();
	}

	private void StopMouseHook()
	{
		try
		{
			if (_llThreadId != 0)
			{
				PostThreadMessage(_llThreadId, 18u, IntPtr.Zero, IntPtr.Zero);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarClockHook.StopMouse", ex);
		}
	}

	private nint OnLowLevelMouse(int code, nint wParam, nint lParam)
	{
		try
		{
			if (code >= 0)
			{
				int num = ((IntPtr)wParam).ToInt32();
				if (num == 513 || num == 514)
				{
					POINT pt = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam).pt;
					if (num == 513)
					{
						Rect clock = Hit(_uiaClocks, pt);
						if (clock.IsEmpty)
						{
							clock = Hit(_legacyClocks, pt);
						}
						if (!clock.IsEmpty)
						{
							_swallowUp = true;
							_ui.BeginInvoke((Action)(() =>
							{
								try
								{
									if (_onClockClick(clock))
									{
										_onFlyoutGone?.Invoke();
									}
								}
								catch (Exception ex2)
								{
									Diag.Silent("LunarClockHook.LlShow", ex2);
								}
								Interlocked.Exchange(ref _shownAt, Environment.TickCount64);
							}));
							ThreadPool.QueueUserWorkItem((object? _) =>
							{
								RescanUia();
							});
							return 1;
						}
					}
					else if (_swallowUp)
					{
						_swallowUp = false;
						return 1;
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarClockHook.LowLevel", ex);
		}
		return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
	}

	private static void RestoreHiddenFlyouts()
	{
		try
		{
			List<nint> hidden = new List<nint>();
			EnumWindows((nint h, nint l) =>
			{
				if (!IsWindowVisible(h))
				{
					string text = ClassOf(h);
					if (text == "Windows.UI.Core.CoreWindow" || text == "ControlCenterWindow")
					{
						hidden.Add(h);
					}
				}
				return true;
			}, IntPtr.Zero);
			foreach (nint item in hidden)
			{
				if (IsShellFlyoutProcess(item))
				{
					ShowWindow(item, 8);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarClockHook.Restore", ex);
		}
	}

	private void RestoreLater(nint hwnd, bool reshow)
	{
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			try
			{
				Thread.Sleep(250);
				for (int i = 0; i < 16; i++)
				{
					if (GetForegroundWindow() != hwnd)
					{
						break;
					}
					if (i % 2 == 0)
					{
						Interlocked.Exchange(ref _ignoreOtherUntil, Environment.TickCount64 + 600);
						keybd_event(27, 0, 0u, UIntPtr.Zero);
						keybd_event(27, 0, 2u, UIntPtr.Zero);
					}
					Thread.Sleep(150);
					if (IsWindowVisible(hwnd) && GetForegroundWindow() == hwnd)
					{
						ShowWindow(hwnd, 0);
					}
				}
				if (_onFlyoutGone != null)
				{
					Interlocked.Exchange(ref _ignoreOtherUntil, Environment.TickCount64 + 600);
					_ui.BeginInvoke((Action)(() =>
					{
						try
						{
							_onFlyoutGone();
						}
						catch (Exception ex2)
						{
							Diag.Silent("LunarClockHook.Gone", ex2);
						}
					}));
				}
				if (reshow && GetForegroundWindow() != hwnd)
				{
					Thread.Sleep(500);
					if (!IsWindowVisible(hwnd))
					{
						ShowWindow(hwnd, 8);
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("LunarClockHook.RestoreLater", ex);
			}
		});
	}

	private void OnForeground(nint hook, uint evt, nint hwnd, int idObject, int idChild, uint thread, uint time)
	{
		try
		{
			if (idObject != 0 || hwnd == IntPtr.Zero)
			{
				return;
			}
			string text = ClassOf(hwnd);
			bool flag = text == "XamlExplorerHostIslandWindow";
			if (!flag && text != "Windows.UI.Core.CoreWindow" && text != "ControlCenterWindow")
			{
				OtherForeground();
				return;
			}
			if (flag ? (!IsProcess(hwnd, "explorer.exe")) : (!IsShellFlyoutProcess(hwnd)))
			{
				OtherForeground();
				return;
			}
			if ((GetAsyncKeyState(91) & 0x8000) != 0 || (GetAsyncKeyState(92) & 0x8000) != 0)
			{
				OtherForeground();
				return;
			}
			if (!GetCursorPos(out var pt))
			{
				OtherForeground();
				return;
			}
			Rect clock = ClockAt(pt);
			if (clock.IsEmpty)
			{
				OtherForeground();
				return;
			}
			Interlocked.Exchange(ref _shownAt, Environment.TickCount64);
			Interlocked.Exchange(ref _ignoreOtherUntil, Environment.TickCount64 + 800);
			ShowWindow(hwnd, 0);
			RestoreLater(hwnd, !flag);
			_ui.BeginInvoke((Action)(() =>
			{
				try
				{
					if (_onClockClick(clock))
					{
						_onFlyoutGone?.Invoke();
					}
				}
				catch (Exception ex2)
				{
					Diag.Silent("LunarClockHook.Show", ex2);
				}
				Interlocked.Exchange(ref _shownAt, Environment.TickCount64);
			}));
			ThreadPool.QueueUserWorkItem((object? _) =>
			{
				RescanUia();
			});
		}
		catch (Exception ex)
		{
			Diag.Silent("LunarClockHook.Event", ex);
		}
	}

	private Rect ClockAt(POINT pt)
	{
		Rect result = LegacyClockAt(pt);
		if (!result.IsEmpty)
		{
			return result;
		}
		if (!PointOnTaskbar(pt))
		{
			return Rect.Empty;
		}
		result = Hit(_uiaClocks, pt);
		if (!result.IsEmpty)
		{
			return result;
		}
		RescanUia();
		return Hit(_uiaClocks, pt);
	}

	private static Rect Hit(Rect[] rects, POINT pt)
	{
		for (int i = 0; i < rects.Length; i++)
		{
			Rect result = rects[i];
			if ((double)pt.X >= result.Left + 10.0 && (double)pt.X < result.Right && (double)pt.Y >= result.Top && (double)pt.Y < result.Bottom)
			{
				return result;
			}
		}
		return Rect.Empty;
	}

	private static IEnumerable<nint> Taskbars()
	{
		nint tb = IntPtr.Zero;
		while (true)
		{
			nint num;
			tb = (num = FindWindowEx(IntPtr.Zero, tb, "Shell_TrayWnd", null));
			if (num == IntPtr.Zero)
			{
				break;
			}
			yield return tb;
		}
		tb = IntPtr.Zero;
		while (true)
		{
			nint num;
			tb = (num = FindWindowEx(IntPtr.Zero, tb, "Shell_SecondaryTrayWnd", null));
			if (num != IntPtr.Zero)
			{
				yield return tb;
				continue;
			}
			break;
		}
	}

	private static bool PointOnTaskbar(POINT pt)
	{
		foreach (nint item in Taskbars())
		{
			if (GetWindowRect(item, out var r) && pt.X >= r.Left && pt.X < r.Right && pt.Y >= r.Top && pt.Y < r.Bottom)
			{
				return true;
			}
		}
		return false;
	}

	private static Rect LegacyClockAt(POINT pt)
	{
		Rect found = Rect.Empty;
		foreach (nint item in Taskbars())
		{
			if (!GetWindowRect(item, out var r) || pt.X < r.Left || pt.X >= r.Right || pt.Y < r.Top || pt.Y >= r.Bottom)
			{
				continue;
			}
			EnumChildWindows(item, (nint h, nint l) =>
			{
				string text = ClassOf(h);
				if ((text == "TrayClockWClass" || text == "ClockButton") && GetWindowRect(h, out var r2) && pt.X >= r2.Left && pt.X < r2.Right && pt.Y >= r2.Top && pt.Y < r2.Bottom)
				{
					found = new Rect(r2.Left, r2.Top, r2.Right - r2.Left, r2.Bottom - r2.Top);
					return false;
				}
				return true;
			}, IntPtr.Zero);
			if (!found.IsEmpty)
			{
				break;
			}
		}
		return found;
	}

	private void RescanUia()
	{
		if (Interlocked.Exchange(ref _scanning, 1) == 1)
		{
			return;
		}
		try
		{
			List<Rect> list = new List<Rect>();
			CacheRequest cacheRequest = new CacheRequest();
			cacheRequest.Add(AutomationElement.NameProperty);
			cacheRequest.Add(AutomationElement.BoundingRectangleProperty);
			PropertyCondition condition = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
			foreach (nint item2 in Taskbars())
			{
				try
				{
					AutomationElementCollection automationElementCollection;
					using (cacheRequest.Activate())
					{
						automationElementCollection = AutomationElement.FromHandle(item2).FindAll(TreeScope.Descendants, condition);
					}
					foreach (AutomationElement item3 in automationElementCollection)
					{
						if (LunarClockLogic.IsClockButtonName((item3.GetCachedPropertyValue(AutomationElement.NameProperty) as string) ?? ""))
						{
							Rect item = (Rect)item3.GetCachedPropertyValue(AutomationElement.BoundingRectangleProperty);
							if (!item.IsEmpty && item.Width > 0.0 && item.Height > 0.0)
							{
								list.Add(item);
							}
						}
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("LunarClockHook.Uia", ex);
				}
			}
			_uiaClocks = list.ToArray();
			List<Rect> legacy = new List<Rect>();
			foreach (nint item4 in Taskbars())
			{
				EnumChildWindows(item4, (nint h, nint l) =>
				{
					string text = ClassOf(h);
					if ((text == "TrayClockWClass" || text == "ClockButton") && GetWindowRect(h, out var r) && r.Right > r.Left)
					{
						legacy.Add(new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
					}
					return true;
				}, IntPtr.Zero);
			}
			_legacyClocks = legacy.ToArray();
		}
		finally
		{
			Interlocked.Exchange(ref _scanning, 0);
		}
	}

	private static bool IsShellFlyoutProcess(nint hwnd)
	{
		return IsProcess(hwnd, "ShellExperienceHost.exe", "ShellHost.exe");
	}

	private static bool IsProcess(nint hwnd, params string[] exeNames)
	{
		GetWindowThreadProcessId(hwnd, out var pid);
		nint num = OpenProcess(4096u, inherit: false, pid);
		if (num == IntPtr.Zero)
		{
			return false;
		}
		try
		{
			StringBuilder stringBuilder = new StringBuilder(1024);
			int size = stringBuilder.Capacity;
			if (!QueryFullProcessImageName(num, 0, stringBuilder, ref size))
			{
				return false;
			}
			string name = Path.GetFileName(stringBuilder.ToString());
			return Array.Exists(exeNames, (string n) => name.Equals(n, StringComparison.OrdinalIgnoreCase));
		}
		finally
		{
			CloseHandle(num);
		}
	}

	private static string ClassOf(nint h)
	{
		StringBuilder stringBuilder = new StringBuilder(64);
		GetClassName(h, stringBuilder, stringBuilder.Capacity);
		return stringBuilder.ToString();
	}

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int vk);

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern void keybd_event(byte vk, byte scan, uint flags, nuint extra);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint SetWindowsHookEx(int id, LowLevelMouseProc proc, nint mod, uint thread);

	[DllImport("user32.dll")]
	private static extern bool UnhookWindowsHookEx(nint h);

	[DllImport("user32.dll")]
	private static extern nint CallNextHookEx(nint h, int code, nint wParam, nint lParam);

	[DllImport("user32.dll")]
	private static extern int GetMessage(out MSG m, nint hwnd, uint min, uint max);

	[DllImport("user32.dll")]
	private static extern bool PostThreadMessage(uint thread, uint msg, nint wParam, nint lParam);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern nint GetModuleHandle(string name);

	[DllImport("kernel32.dll")]
	private static extern uint GetCurrentThreadId();

	[DllImport("user32.dll")]
	private static extern nint SetWinEventHook(uint min, uint max, nint mod, WinEventProc proc, uint pid, uint tid, uint flags);

	[DllImport("user32.dll")]
	private static extern bool UnhookWinEvent(nint hook);

	[DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumProc proc, nint lParam);

	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(nint hwnd);

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out POINT pt);

	[DllImport("user32.dll")]
	private static extern bool ShowWindow(nint hwnd, int cmd);

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint hwnd, out RECT r);

	[DllImport("user32.dll")]
	private static extern bool EnumChildWindows(nint parent, EnumProc proc, nint lParam);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern nint FindWindowEx(nint parent, nint after, string cls, string title);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetClassName(nint hwnd, StringBuilder sb, int max);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);

	[DllImport("kernel32.dll")]
	private static extern nint OpenProcess(uint access, bool inherit, uint pid);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint h);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern bool QueryFullProcessImageName(nint proc, int flags, StringBuilder sb, ref int size);
}
