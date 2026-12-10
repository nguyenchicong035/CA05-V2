using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using SysInfoWpf.Controls;
using SysInfoWpf.Models;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.Partition;
using SysInfoWpf.ViewModels;
using SysInfoWpf.Views.Controls;
using SysInfoWpf.Views.Partition;

namespace SysInfoWpf.Views;

public partial class DiskPartitionView : UserControl, IComponentConnector
{
	private readonly DiskPartitionViewModel _vm = new DiskPartitionViewModel();

	private readonly Dictionary<int, string> _hardBlock = new Dictionary<int, string>();

	private readonly ConcurrentDictionary<(int, int), (long Min, long Max)> _limits = new ConcurrentDictionary<(int, int), (long, long)>();

	private readonly List<(PartInfo P, Action<bool> Set)> _selVisuals = new List<(PartInfo, Action<bool>)>();

	private bool _loading;

	private HeroBanner _heroPartition;

	private bool _shopLockShown;

	private bool _shopHooked;

	private bool _loaded;

	private Task _prefetch;

	private bool _pagefileResume;

	private bool _pagefileAsked;

	private static IReadOnlyList<DiskDriveInfo> _smart;

	private static DateTime _smartAt;

	private static Task _smartTask;

	private static readonly TimeSpan SmartMaxAge = TimeSpan.FromMinutes(10L);

	private Window _keysWindow;

	private HwndSource _devSrc;

	private DispatcherTimer _devTimer;

	private bool _devDirty;

	private bool _devChecking;

	private static bool _psWarm;

	public const string ShortcutHelp = "Ctrl+A : Áp dụng các thao tác đang chờ\nCtrl+Z : Hoàn tác thao tác cuối\nCtrl+Y : Làm lại\nCtrl+D : Hủy tất cả thao tác đang chờ\nDelete : Xóa phân vùng đang chọn\nCtrl+R : Di chuyển / Đổi kích thước\nCtrl+S : Chia phân vùng\nCtrl+E : Mở rộng phân vùng\nCtrl+F : Định dạng phân vùng\nCtrl+N : Tạo phân vùng (vùng trống)\nF2     : Đặt tên phân vùng\nF5     : Đọc lại ổ đĩa\nEsc    : Bỏ chọn";

	private static readonly ControlTemplate ActionTemplate = MakeActionTemplate();

	private ContentControl _leftHost;

	private int _selDisk = -1;

	private bool _showList = true;

	private bool _showMap = true;

	private bool _showLegend = true;

	private static readonly ControlTemplate PillTemplate = MakePillTemplate();

	private static readonly string[] Heads = new string[7] { "Phân vùng", "Dung lượng", "Đã dùng", "Chưa dùng", "Hệ thống tệp", "Loại", "Trạng thái" };

	private static readonly double[] Widths = new double[7] { 2.0, 1.0, 1.0, 1.0, 1.05, 1.25, 1.45 };

	private readonly List<(Grid G, string[] Cells)> _tblRows = new List<(Grid, string[])>();

	private bool[] _colShown = PartitionLayoutMath.VisibleColumns(double.PositiveInfinity);

	private bool _applying;

	private Window Owner => Window.GetWindow(this);

	public event Action BenchRequested;

	public DiskPartitionView()
	{
		InitializeComponent();
		IsVisibleChanged += (object s, DependencyPropertyChangedEventArgs e) =>
		{
			if (IsVisible && _loaded)
			{
				CheckDevices();
			}
		};
	}

	private bool ShopLocked()
	{
		ShopLicenseService svc = ShopLicenseService.Instance;
		if (!_shopHooked)
		{
			_shopHooked = true;
			svc.Changed += () =>
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					try
					{
						bool flag = svc.IsAllowed("tools.partition", out var _);
						if (flag && _shopLockShown)
						{
							_shopLockShown = false;
							Start(force: true);
						}
						else if (!flag && IsVisible)
						{
							ShopLocked();
						}
					}
					catch (Exception ex)
					{
						Diag.Silent("Partition.ShopChanged", ex);
					}
				}));
			};
		}
		if (svc.IsAllowed("tools.partition", out var message))
		{
			return false;
		}
		FeatureState state = svc.StateOf("tools.partition");
		_shopLockShown = true;
		Top.Children.Clear();
		Root.Children.Clear();
		Border border = ShopLicenseUi.BuildLockBanner(state, message, () =>
		{
			ShopLicenseUi.RecheckWithFeedback(Window.GetWindow(this), "tools.partition");
		});
		border.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		Root.Children.Add(border);
		return true;
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static string UiSize(long b)
	{
		return MeasuredText.UiDecimals(PartFmt.Size(b));
	}

	private static bool IsAdmin()
	{
		try
		{
			return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
		}
		catch (Exception)
		{
			return false;
		}
	}

	public void Prefetch()
	{
		if (!_loaded && _prefetch == null && !_loading)
		{
			_prefetch = Task.Run(() =>
			{
				_vm.Refresh();
			});
		}
	}

	private void Skeleton()
	{
		Root.Children.Clear();
		Top.Children.Clear();
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(PartitionLayoutMath.SideWidth(ActualWidth))
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(12.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		StackPanel stackPanel = new StackPanel();
		for (int i = 0; i < 8; i++)
		{
			stackPanel.Children.Add(Bar(28.0, 0.9 - (double)i * 0.07));
		}
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(Bar(34.0, 1.0));
		for (int j = 0; j < 5; j++)
		{
			stackPanel2.Children.Add(Bar(26.0, 0.85 - (double)j * 0.1));
		}
		stackPanel2.Children.Add(Bar(60.0, 0.8));
		Grid.SetColumn(stackPanel, 0);
		Grid.SetColumn(stackPanel2, 2);
		grid.Children.Add(stackPanel);
		grid.Children.Add(stackPanel2);
		Root.Children.Add(Muted("Đang đọc ổ đĩa và phân vùng từ Windows..."));
		Root.Children.Add(grid);
		static Border Bar(double h, double op)
		{
			Border border = new Border();
			border.Height = h;
			border.CornerRadius = new CornerRadius(8.0);
			border.Margin = new Thickness(0.0, 0.0, 0.0, 10.0);
			border.Opacity = op;
			border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
			return border;
		}
	}

	public async void Start(bool force = false)
	{
		if (_loading || ShopLocked())
		{
			return;
		}
		if (!force && _loaded && _prefetch == null)
		{
			Build();
			return;
		}
		_loading = true;
		bool flag = !force && _prefetch != null;
		if (flag)
		{
			bool flag2 = _prefetch.IsCompleted;
			if (!flag2)
			{
				flag2 = await Task.WhenAny(_prefetch, Task.Delay(150)) == _prefetch;
			}
			flag = flag2;
		}
		if (!flag)
		{
			Skeleton();
		}
		try
		{
			if (force || _prefetch == null)
			{
				await Task.Run(() =>
				{
					_vm.Refresh();
				});
			}
			else
			{
				await _prefetch;
			}
			_loaded = true;
			_hardBlock.Clear();
		}
		catch (Exception ex)
		{
			Diag.Log("Partition", "Warn", "Mở trang phân vùng lỗi: " + Diag.Reason(ex), ex);
		}
		finally
		{
			_loading = false;
			_prefetch = null;
		}
		Build();
		if (!force || _devDirty)
		{
			CheckDevices();
		}
		if (!_psWarm && IsAdmin())
		{
			_psWarm = true;
			Task.Run(() =>
			{
				try
				{
					DiskPartitionManagerService.RunPs("Import-Module Storage -ErrorAction SilentlyContinue", 120000);
				}
				catch (Exception ex2)
				{
					Diag.Silent("DiskPartitionView.Catch", ex2);
				}
			});
		}
		await TakeBootOutcome();
		await TakePagefileResume();
		_limits.Clear();
		(from p in _vm.Disks.Where((DiskLayout d) => d.Unsupported.Length == 0).SelectMany((DiskLayout d) => d.Parts)
			where (p.Kind == PartKind.Os || p.Kind == PartKind.Data) && p.FileSystem == "NTFS" && p.PartitionNumber > 0
			select p).ToList();
	}

	private async Task TakeBootOutcome()
	{
		if (!IsAdmin())
		{
			return;
		}
		StringBuilder lines = new StringBuilder();
		NativeBootService.Outcome o;
		try
		{
			o = await Task.Run(() => NativeBootService.TakeOutcome((string l) =>
			{
				lines.AppendLine(l);
			}));
		}
		catch (Exception ex)
		{
			Diag.Log("Partition", "Warn", "Đọc kết quả chạy lúc khởi động lỗi: " + Diag.Reason(ex), ex);
			return;
		}
		if (o == null)
		{
			string intr = null;
			try
			{
				intr = await Task.Run(() => NativeBootService.TakeInterrupted());
			}
			catch (Exception ex2)
			{
				Diag.Silent("DiskPartitionView.Catch", ex2);
			}
			if (intr != null)
			{
				Info(intr);
				Start(force: true);
			}
		}
		else if (!o.AllOk)
		{
			await Finish();
			Info("Thao tác lúc khởi động lại CHƯA hoàn tất:\n" + o.Text + "\n" + lines?.ToString() + "\nNếu có banner \"Chạy tiếp\" phía trên, bấm để hoàn tất (phân vùng đang được ẩn an toàn, dữ liệu phần chưa chép vẫn nguyên ở vị trí cũ).");
			Start(force: true);
		}
		else if (o.Remaining.Count == 0)
		{
			await Finish();
			Info("✅ Đã thực hiện xong lúc khởi động lại:\n" + o.Text + "\n" + lines);
			Start(force: true);
		}
		else
		{
			PartitionLog.Begin("Chạy tiếp sau khởi động lại: " + string.Join(" ; ", o.Remaining.Select((PartitionOperation x) => x.Description)));
			PartitionLog.Line("Kết quả lúc khởi động:\n" + o.Text);
			new ProgressDialog(Owner, o.Remaining, null).ShowDialog();
			await Finish();
			Start(force: true);
		}
		async Task Finish()
		{
			await Task.Run(() =>
			{
				DiskPartitionSafetyGuard.ResumePendingBitLocker((string l) =>
				{
					PartitionLog.Line(l);
				});
				WinReGuard.Restore(o.BootOps.Concat(o.Remaining), (string l) =>
				{
					PartitionLog.Line(l);
				});
			});
		}
	}

	private async Task TakePagefileResume()
	{
		if (!IsAdmin() || _pagefileAsked || !PagefileReboot.Pending)
		{
			return;
		}
		PagefileReboot.State st = PagefileReboot.Load();
		if (st == null)
		{
			PagefileReboot.Restore(null);
		}
		else
		{
			if (!PagefileReboot.MovedAway(st))
			{
				return;
			}
			_pagefileAsked = true;
			StringBuilder lines = new StringBuilder();
			await Task.Run(() =>
			{
				PagefileReboot.DeleteStale(st.From, (string l) =>
				{
					lines.AppendLine(l);
				});
			});
			List<PartitionOperation> list = new List<PartitionOperation>();
			foreach (PartitionOperation item in st.Queue)
			{
				int num = DiskFingerprint.FindDisk(item.DiskUniqueId, _vm.Disks.Select((DiskLayout x) => (Number: x.Number, UniqueId: x.UniqueId)));
				if (num >= 0)
				{
					item.DiskNumber = num;
				}
				list.Add(item);
			}
			List<string> list2 = OperationPlanner.Validate(_vm.Disks, list);
			if (list2.Count > 0 || list.Count == 0)
			{
				PagefileReboot.Restore((string l) =>
				{
					lines.AppendLine(l);
				});
				Info("Đã khởi động lại nhưng hàng đợi cũ không còn khớp ổ hiện tại:\n" + string.Join("\n", list2) + "\n\n" + lines?.ToString() + "\nHãy xếp lại thao tác.");
			}
			else
			{
				_vm.AddPlan(list);
				Build();
				_pagefileResume = true;
				Info("✅ Pagefile đã rời ổ " + st.From + ": " + lines?.ToString() + "\nBấm Có ở hộp tiếp theo để chạy tiếp " + list.Count + " thao tác (thu nhỏ ổ Windows). Cài đặt pagefile sẽ được trả như cũ sau khi xong.");
				Apply();
			}
		}
	}

	private static void PrefetchSmart()
	{
		if ((_smartTask != null && !_smartTask.IsCompleted) || (_smart != null && DateTime.Now - _smartAt < SmartMaxAge))
		{
			return;
		}
		_smartTask = Task.Run(() =>
		{
			try
			{
				_smart = Collector.CollectStorage().Drives;
				_smartAt = DateTime.Now;
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskPartitionView.Catch", ex);
			}
		});
	}

	private static async Task<(IReadOnlyList<DiskDriveInfo> Drives, string Note)> SmartCacheAsync()
	{
		if (_smartTask != null)
		{
			try
			{
				await _smartTask.ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskPartitionView.Catch", ex);
			}
		}
		if (_smart != null && DateTime.Now - _smartAt < SmartMaxAge)
		{
			string item = "dùng kết quả đọc lúc " + _smartAt.ToString("HH:mm:ss") + " (" + (int)(DateTime.Now - _smartAt).TotalSeconds + " s trước)";
			return (Drives: _smart, Note: item);
		}
		try
		{
			_smart = Collector.CollectStorage().Drives;
			_smartAt = DateTime.Now;
			return (Drives: _smart, Note: "đọc mới");
		}
		catch (Exception ex2)
		{
			return (Drives: _smart, Note: L("lỗi đọc: ", "read error: ") + Diag.UserReason(ex2));
		}
	}

	private void HookKeys()
	{
		Window window = Window.GetWindow(this);
		if (window == null)
		{
			Loaded -= OnLoadedHookKeys;
			Loaded += OnLoadedHookKeys;
		}
		else if (window != _keysWindow)
		{
			if (_keysWindow != null)
			{
				_keysWindow.PreviewKeyDown -= OnWindowKey;
			}
			_keysWindow = window;
			window.PreviewKeyDown += OnWindowKey;
			HookDevices(window);
		}
	}

	private void HookDevices(Window w)
	{
		if (!(PresentationSource.FromVisual(w) is HwndSource hwndSource))
		{
			w.SourceInitialized += (object? s, EventArgs e) =>
			{
				HookDevices(w);
			};
		}
		else if (hwndSource != _devSrc)
		{
			_devSrc?.RemoveHook(DeviceProc);
			_devSrc = hwndSource;
			hwndSource.AddHook(DeviceProc);
			DeviceWatcherService.OnStorageLayoutChanged -= OnStorageLayoutChanged;
			DeviceWatcherService.OnStorageLayoutChanged += OnStorageLayoutChanged;
		}
	}

	private void OnStorageLayoutChanged()
	{
		try
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				if (_devChecking)
				{
					ScheduleDeviceCheck();
				}
				else
				{
					CheckDevices(confirmed: true);
				}
			}));
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartition.LayoutChanged", ex);
		}
	}

	private nint DeviceProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
	{
		if (msg == 537)
		{
			long num = ((IntPtr)wParam).ToInt64();
			if (num == 32768 || num == 32772 || num == 7)
			{
				ScheduleDeviceCheck();
			}
		}
		return IntPtr.Zero;
	}

	private void ScheduleDeviceCheck()
	{
		if (_devTimer == null)
		{
			_devTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(1.5)
			};
			_devTimer.Tick += (object? s, EventArgs e) =>
			{
				_devTimer.Stop();
				CheckDevices();
			};
		}
		_devTimer.Stop();
		_devTimer.Start();
	}

	private async Task CheckDevices(bool confirmed = false)
	{
		if (!_loaded || _loading || _devChecking)
		{
			return;
		}
		if (_applying || !IsVisible)
		{
			_devDirty = true;
			return;
		}
		if (ComponentDispatcher.IsThreadModal)
		{
			ScheduleDeviceCheck();
			return;
		}
		_devChecking = true;
		try
		{
			Func<IEnumerable<DiskLayout>, string> key = ((_vm.PendingOperations.Count > 0) ? new Func<IEnumerable<DiskLayout>, string>(LayoutDrift.Roster) : new Func<IEnumerable<DiskLayout>, string>(LayoutDrift.Layout));
			string before = key(_vm.Disks);
			List<DiskLayout> now;
			try
			{
				now = await Task.Run(() => DiskPartitionManagerService.ReadLayout());
			}
			catch (Exception)
			{
				return;
			}
			_devDirty = false;
			if (_applying || _loading || now.Count == 0 || key(now) == before)
			{
				return;
			}
			List<DiskLayout> list = now;
			if (!confirmed)
			{
				await Task.Delay(1500);
				try
				{
					list = await Task.Run(() => DiskPartitionManagerService.ReadLayout());
				}
				catch (Exception)
				{
					return;
				}
			}
			if (_applying || _loading || list.Count == 0 || key(list) != key(now) || key(list) == key(_vm.Disks))
			{
				return;
			}
			if (ComponentDispatcher.IsThreadModal)
			{
				ScheduleDeviceCheck();
				return;
			}
			int count = _vm.PendingOperations.Count;
			PartitionLog.Line("ⓘ Phát hiện cắm / rút ổ đĩa - đọc lại danh sách ổ" + ((count > 0) ? (" (hủy " + count + " thao tác đang chờ)") : ""));
			if (count > 0)
			{
				Info("Phát hiện CẮM / RÚT ổ đĩa - Windows có thể đã đánh số lại các ổ (Ổ 1 có thể thành Ổ 2...).\n\nĐể KHÔNG chia nhầm ổ, " + count + " thao tác đang chờ đã được HỦY và danh sách ổ được đọc lại.\nHãy chọn lại đúng ổ (xem tên ổ / dung lượng) rồi xếp lại thao tác.");
			}
			Start(force: true);
		}
		finally
		{
			_devChecking = false;
		}
	}

	private void OnLoadedHookKeys(object sender, RoutedEventArgs e)
	{
		Loaded -= OnLoadedHookKeys;
		HookKeys();
	}

	private void OnWindowKey(object sender, KeyEventArgs e)
	{
		if (!IsVisible || _keysWindow == null || !_keysWindow.IsActive || _applying || Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is PasswordBox || !IsAdmin())
		{
			return;
		}
		ModifierKeys modifiers = Keyboard.Modifiers;
		bool flag = modifiers == ModifierKeys.Control;
		bool flag2 = modifiers == ModifierKeys.None;
		Key key = ((e.Key == Key.System) ? e.SystemKey : e.Key);
		Action action = null;
		if (flag)
		{
			switch (key)
			{
			case Key.A:
				action = () =>
				{
					if (_vm.PendingOperations.Count > 0)
					{
						Apply();
					}
					else
					{
						Info("Chưa có thao tác nào đang chờ để Áp dụng.");
					}
				};
				break;
			case Key.Z:
				action = () =>
				{
					if (_vm.PendingOperations.Count > 0)
					{
						_vm.UndoLast();
						Build();
					}
				};
				break;
			case Key.Y:
				action = () =>
				{
					if (_vm.CanRedo)
					{
						_vm.Redo();
						Build();
					}
				};
				break;
			case Key.D:
				action = () =>
				{
					if (_vm.PendingOperations.Count > 0 && Ask("Hủy tất cả " + _vm.PendingOperations.Count + " thao tác đang chờ?"))
					{
						_vm.Discard();
						Build();
					}
				};
				break;
			case Key.R:
				action = () =>
				{
					DoResize(split: false);
				};
				break;
			case Key.S:
				action = () =>
				{
					DoResize(split: true);
				};
				break;
			case Key.E:
				action = DoExtendWizard;
				break;
			case Key.F:
				action = () =>
				{
					DoDestroy(format: true);
				};
				break;
			case Key.N:
				action = DoCreate;
				break;
			}
		}
		else if (flag2)
		{
			switch (key)
			{
			case Key.Delete:
				action = () =>
				{
					DoDestroy(format: false);
				};
				break;
			case Key.F2:
				action = DoLabel;
				break;
			case Key.F5:
				action = Reload;
				break;
			case Key.Escape:
				if (_vm.Selected != null || _selDisk >= 0)
				{
					action = ClearSelection;
				}
				break;
			}
		}
		if (action == null)
		{
			return;
		}
		e.Handled = true;
		try
		{
			action();
		}
		catch (Exception ex)
		{
			Diag.Log("Partition", "Warn", "Phím tắt lỗi: " + Diag.Reason(ex), ex);
		}
	}

	private void ClearSelection()
	{
		_vm.Selected = null;
		_selDisk = -1;
		foreach (var selVisual in _selVisuals)
		{
			selVisual.Set(obj: false);
		}
		if (_leftHost != null)
		{
			_leftHost.Content = LeftPanel();
		}
	}

	private void Build()
	{
		PrefetchSmart();
		PartitionText.English = LanguageManager.IsEnglish;
		Root.Children.Clear();
		Top.Children.Clear();
		SyncPartitionHero();
		_selVisuals.Clear();
		_tblRows.Clear();
		HookKeys();
		Focusable = true;
		if (!IsAdmin())
		{
			BuildAdmin();
			return;
		}
		BuildBanners();
		Top.Children.Add(ToolBarUi());
		Grid grid = new Grid();
		ColumnDefinition side = new ColumnDefinition
		{
			Width = new GridLength(PartitionLayoutMath.SideWidth(ActualWidth))
		};
		ColumnDefinition gap = new ColumnDefinition
		{
			Width = new GridLength(12.0)
		};
		grid.ColumnDefinitions.Add(side);
		grid.ColumnDefinitions.Add(gap);
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		_leftHost = new ContentControl
		{
			Content = LeftPanel()
		};
		grid.Children.Add(_leftHost);
		StackPanel right = new StackPanel();
		if (_showMap)
		{
			right.Children.Add(MapCard());
		}
		if (_showList)
		{
			right.Children.Add(TableCard());
		}
		grid.Children.Add(right);
		Reflow((ActualWidth > 0.0) ? ActualWidth : 1000.0);
		grid.SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			if (PartitionLayoutMath.IsStacked(e.NewSize.Width) != PartitionLayoutMath.IsStacked(e.PreviousSize.Width) || Math.Abs(side.Width.Value - (PartitionLayoutMath.IsStacked(e.NewSize.Width) ? 0.0 : PartitionLayoutMath.SideWidth(e.NewSize.Width))) > 0.5)
			{
				Reflow(e.NewSize.Width);
			}
		};
		Root.Children.Add(grid);
		void Reflow(double w)
		{
			bool flag = PartitionLayoutMath.IsStacked(w);
			side.Width = (flag ? new GridLength(0.0) : new GridLength(PartitionLayoutMath.SideWidth(w)));
			gap.Width = new GridLength((!flag) ? 12 : 0);
			Grid.SetRow(_leftHost, 0);
			Grid.SetColumn(_leftHost, 0);
			Grid.SetColumnSpan(_leftHost, (!flag) ? 1 : 3);
			Grid.SetRow(right, flag ? 1 : 0);
			Grid.SetColumn(right, (!flag) ? 2 : 0);
			Grid.SetColumnSpan(right, (!flag) ? 1 : 3);
		}
	}

	private void SyncPartitionHero()
	{
		try
		{
			if (_heroPartition == null)
			{
				_heroPartition = new HeroBanner
				{
					ShowAction = false,
					Percent = 100.0,
					Compact = true
				};
			}
			bool isEnglish = LanguageManager.IsEnglish;
			int valueOrDefault = (_vm?.Disks?.Count).GetValueOrDefault();
			int valueOrDefault2 = (_vm?.PendingOperations?.Count).GetValueOrDefault();
			bool flag = IsAdmin();
			_heroPartition.Title = (isEnglish ? "Disk Partition Manager" : "Quản lý phân vùng ổ đĩa");
			_heroPartition.Subtitle = (isEnglish ? $"{valueOrDefault} physical {((valueOrDefault == 1) ? "drive" : "drives")} · {valueOrDefault2} pending {((valueOrDefault2 == 1) ? "operation" : "operations")} — nothing is written until you click Apply." : $"{valueOrDefault} ổ vật lý · {valueOrDefault2} thao tác đang chờ — chưa ghi gì lên đĩa cho tới khi bạn bấm Áp dụng.");
			_heroPartition.Kind = ((!flag) ? HeroKind.Error : ((valueOrDefault2 <= 0) ? HeroKind.Open : HeroKind.Partial));
			HeroBanner heroPartition = _heroPartition;
			string statusLine;
			if (flag)
			{
				if (valueOrDefault2 <= 0)
				{
					statusLine = (isEnglish ? "No pending operations." : "Không có thao tác chờ.");
				}
				else
				{
					statusLine = (isEnglish ? $"{valueOrDefault2} operation(s) waiting — click Apply to write to disk." : $"{valueOrDefault2} thao tác đang chờ — bấm Áp dụng để ghi lên đĩa.");
				}
			}
			else
			{
				statusLine = (isEnglish ? "Administrator rights required." : "Cần quyền Administrator.");
			}
			heroPartition.StatusLine = statusLine;
			_heroPartition.LiveText = (isEnglish ? "LIVE · " : "TRỰC TIẾP · ") + DateTime.Now.ToString("HH:mm:ss");
			_heroPartition.Percent = 100.0;
			if (!Top.Children.Contains(_heroPartition))
			{
				Top.Children.Add(_heroPartition);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionView.Hero", ex);
		}
	}

	private void BuildAdmin()
	{
		Border border = Card();
		StackPanel stackPanel = (StackPanel)border.Child;
		stackPanel.Children.Add(Title("\ud83d\udd10 Cần quyền Quản trị (Administrator)"));
		stackPanel.Children.Add(Muted("Chia ổ cần quyền cao nhất của Windows. Bấm nút dưới để mở lại CA05 bằng quyền Quản trị (Windows sẽ hỏi xác nhận UAC)."));
		Button button = Btn("\ue7ef", "Mở lại bằng quyền Quản trị", accent: true);
		button.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName)
				{
					UseShellExecute = true,
					Verb = "runas"
				});
				Application.Current.Shutdown();
			}
			catch (Exception ex)
			{
				Diag.Silent("Partition.Elevate", ex);
			}
		};
		stackPanel.Children.Add(button);
		Root.Children.Add(border);
	}

	private void BuildBanners()
	{
		foreach (var item3 in from x in PartitionMover.Scan()
			where x.Error != null
			select x)
		{
			string item = item3.Path;
			string item2 = item3.Error;
			StackPanel stackPanel = new StackPanel();
			stackPanel.Children.Add(new TextBlock
			{
				Text = "⛔ Nhật ký dời phân vùng bị HỎNG - không xác định được trạng thái lần dời trước. Mọi thao tác ghi đĩa đang bị KHÓA để bảo vệ dữ liệu.",
				Foreground = Brushes.White,
				FontWeight = FontWeights.Bold,
				TextWrapping = TextWrapping.Wrap
			});
			stackPanel.Children.Add(new TextBlock
			{
				Text = item2 + "\nTệp: " + item + "\nKHÔNG xóa tệp này. Gửi thư mục " + PartitionMover.Dir + " (nút \"Xuất nhật ký\") cho kỹ thuật viên; chỉ khi đã kiểm tra ổ dữ liệu ổn mới đổi tên / xóa tệp để mở khóa.",
				Foreground = Brushes.White,
				FontSize = 11.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 4.0, 0.0, 6.0)
			});
			Button button = new Button
			{
				Content = "Mở thư mục nhật ký",
				Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
				HorizontalAlignment = HorizontalAlignment.Left
			};
			button.Click += (object s, RoutedEventArgs e) =>
			{
				try
				{
					ShellLaunch.OpenFolder(PartitionMover.Dir);
				}
				catch (Exception ex2)
				{
					Diag.Silent("DiskPartitionView.Catch", ex2);
				}
			};
			stackPanel.Children.Add(button);
			Root.Children.Add(new Border
			{
				Background = new SolidColorBrush(Color.FromRgb(127, 29, 29)),
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				Child = stackPanel
			});
		}
		if (PagefileReboot.Pending)
		{
			PagefileReboot.State state = PagefileReboot.Load();
			if (state != null && !PagefileReboot.MovedAway(state))
			{
				StackPanel stackPanel2 = new StackPanel();
				stackPanel2.Children.Add(new TextBlock
				{
					Text = "↻ Đã tạm chuyển pagefile khỏi ổ " + state.From + ": - cần KHỞI ĐỘNG LẠI để chạy tiếp " + state.Queue.Count + " thao tác (thu nhỏ ổ Windows).",
					Foreground = Brushes.White,
					FontWeight = FontWeights.Bold,
					TextWrapping = TextWrapping.Wrap
				});
				WrapPanel wrapPanel = new WrapPanel
				{
					Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
				};
				Button button2 = new Button
				{
					Content = "Khởi động lại ngay",
					Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
					Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
				};
				button2.Click += (object s2, RoutedEventArgs e2) =>
				{
					if (Ask("Khởi động lại máy ngay? (Lưu công việc đang mở trước.)"))
					{
						NativeBootService.Reboot();
					}
				};
				Button button3 = new Button
				{
					Content = "Hủy (trả pagefile như cũ)",
					Padding = new Thickness(12.0, 4.0, 12.0, 4.0)
				};
				button3.Click += (object s2, RoutedEventArgs e2) =>
				{
					PagefileReboot.Restore(null);
					Info("Đã hủy - cài đặt pagefile như cũ.");
					Build();
				};
				wrapPanel.Children.Add(button2);
				wrapPanel.Children.Add(button3);
				stackPanel2.Children.Add(wrapPanel);
				Root.Children.Add(new Border
				{
					Background = new SolidColorBrush(Color.FromRgb(30, 64, 175)),
					CornerRadius = new CornerRadius(10.0),
					Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
					Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
					Child = stackPanel2
				});
			}
		}
		if (FsEditLog.OrphanHideMarkers().Count > 0)
		{
			PartitionMover.RecoverOrphanHides((string l) =>
			{
				PartitionLog.Line(l);
			});
		}
		foreach (FsEditLog item4 in FsEditLog.OrphanHideMarkers())
		{
			StackPanel stackPanel3 = new StackPanel();
			stackPanel3.Children.Add(new TextBlock
			{
				Text = "⛔ Phân vùng " + item4.PartitionNumber + " (ổ " + item4.DiskNumber + ") đang được ẨN do lần " + ((item4.Kind == "fat32") ? "đổi kích thước FAT32" : "thu nhỏ NTFS từ trái") + " trước bị gián đoạn" + (PartitionMover.NeedsTechnician(item4) ? " ĐÚNG lúc chốt nhật ký - hệ thống tệp có thể đã sửa dở nên CA05 KHÔNG tự hiện lại ổ." : " và chưa hiện lại được (xem nhật ký).") + " Mọi thao tác ghi đĩa đang bị khóa. KHÔNG xóa tệp trong " + FsEditLog.Dir + "; bấm \"Xuất nhật ký\" và gửi cho kỹ thuật viên.",
				Foreground = Brushes.White,
				FontWeight = FontWeights.Bold,
				TextWrapping = TextWrapping.Wrap
			});
			Root.Children.Add(new Border
			{
				Background = new SolidColorBrush(Color.FromRgb(127, 29, 29)),
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				Child = stackPanel3
			});
		}
		foreach (string item5 in FsEditLog.Pending())
		{
			StackPanel stackPanel4 = new StackPanel();
			FsEditLog fsEditLog = FsEditLog.Open(item5);
			stackPanel4.Children.Add(new TextBlock
			{
				Text = ((fsEditLog == null) ? ("⛔ Nhật ký sửa hệ thống tệp HỎNG: " + item5 + " - KHÔNG xóa tệp; gửi thư mục nhật ký cho kỹ thuật viên. Mọi thao tác ghi đĩa đang bị khóa.") : ("⚠ Thao tác " + ((fsEditLog.Kind == "fat32") ? "đổi kích thước FAT32" : "thu nhỏ NTFS từ trái") + " (ổ " + fsEditLog.DiskNumber + ", phân vùng " + fsEditLog.PartitionNumber + ") chưa hoàn tất. Dữ liệu đã được chuyển an toàn; bấm Chạy tiếp để ghi nốt metadata theo nhật ký.")),
				Foreground = Brushes.White,
				FontWeight = FontWeights.Bold,
				TextWrapping = TextWrapping.Wrap
			});
			if (fsEditLog != null)
			{
				Button gf = new Button
				{
					Content = "Chạy tiếp ngay",
					Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
					HorizontalAlignment = HorizontalAlignment.Left,
					Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
				};
				string fpp = item5;
				gf.Click += async (object s2, RoutedEventArgs e2) =>
				{
					gf.IsEnabled = false;
					StringBuilder lines = new StringBuilder();
					try
					{
						await Task.Run(() =>
						{
							PartitionMover.ResumeFsEdit(fpp, (string l) =>
							{
								lines.AppendLine(l);
							});
						});
						Info("Đã hoàn tất:\n" + lines);
					}
					catch (Exception ex2)
					{
						Info(L("Chạy tiếp lỗi: ", "Resume failed: ") + Diag.UserReason(ex2) + "\n" + lines);
					}
					Start(force: true);
				};
				stackPanel4.Children.Add(gf);
			}
			Root.Children.Add(new Border
			{
				Background = new SolidColorBrush(Color.FromRgb(185, 28, 28)),
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				Child = stackPanel4
			});
		}
		List<MoveJournal> list = (from x in PartitionMover.Pending().Select((string p) =>
			{
				try
				{
					return MoveJournal.Load(p);
				}
				catch (Exception)
				{
					return (MoveJournal)null;
				}
			})
			where x != null && PartitionMover.IsWaitingForBoot(x)
			select x).ToList();
		if (list.Count > 0)
		{
			StackPanel stackPanel5 = new StackPanel();
			stackPanel5.Children.Add(new TextBlock
			{
				Text = "↻ Đã lên lịch " + list.Count + " bước dời phân vùng chạy LÚC KHỞI ĐỘNG LẠI (như MiniTool). Khởi động lại máy để thực hiện; trước đó không áp dụng thao tác mới được.",
				Foreground = Brushes.White,
				FontWeight = FontWeights.Bold,
				TextWrapping = TextWrapping.Wrap
			});
			StackPanel stackPanel6 = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			};
			Button button4 = new Button
			{
				Content = "Khởi động lại ngay",
				Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
			};
			button4.Click += (object s, RoutedEventArgs e) =>
			{
				if (Ask("Khởi động lại máy ngay? (Lưu công việc đang mở trước.)"))
				{
					NativeBootService.Reboot();
				}
			};
			Button button5 = new Button
			{
				Content = "Hủy lịch",
				Padding = new Thickness(12.0, 4.0, 12.0, 4.0)
			};
			button5.Click += (object s, RoutedEventArgs e) =>
			{
				if (Ask("Hủy các bước đã lên lịch chạy lúc khởi động? (Chưa có gì bị thay đổi ở các bước này.)"))
				{
					try
					{
						NativeBootService.Cancel();
					}
					catch (Exception ex2)
					{
						Info(L("Hủy lịch lỗi: ", "Could not cancel the schedule: ") + Diag.UserReason(ex2));
					}
					Start(force: true);
				}
			};
			stackPanel6.Children.Add(button4);
			stackPanel6.Children.Add(button5);
			stackPanel5.Children.Add(stackPanel6);
			Root.Children.Add(new Border
			{
				Background = new SolidColorBrush(Color.FromRgb(29, 78, 216)),
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				Child = stackPanel5
			});
		}
		string[] array = PartitionMover.Pending();
		foreach (string text in array)
		{
			MoveJournal j;
			try
			{
				j = MoveJournal.Load(text);
			}
			catch (Exception)
			{
				continue;
			}
			if (PartitionMover.IsWaitingForBoot(j))
			{
				continue;
			}
			StackPanel stackPanel7 = new StackPanel();
			stackPanel7.Children.Add(new TextBlock
			{
				Text = "⚠ Có thao tác DỜI phân vùng chưa hoàn tất (ổ " + j.DiskNumber + ", phân vùng " + j.PartitionNumber + ", đã chép " + j.ChunksDone + "/" + j.ChunkCount + " khối). Phải chạy tiếp để phân vùng dùng được bình thường.",
				Foreground = Brushes.White,
				FontWeight = FontWeights.Bold,
				TextWrapping = TextWrapping.Wrap
			});
			Button go = new Button
			{
				Content = "Chạy tiếp ngay",
				Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
				HorizontalAlignment = HorizontalAlignment.Left,
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			};
			string jp = text;
			go.Click += async (object s, RoutedEventArgs e) =>
			{
				go.IsEnabled = false;
				StringBuilder lines = new StringBuilder();
				try
				{
					(long Size, int Sector) info;
					string vol;
					(info, vol) = await Task.Run(() => MoveTarget(j, (string l) =>
					{
						lines.AppendLine(l);
					}));
					await Task.Run(() =>
					{
						PartitionMover.Resume(jp, vol, info.Size, info.Sector, (string l) =>
						{
							lines.AppendLine(l);
						});
					});
					Info("Đã chạy tiếp xong:\n" + lines);
				}
				catch (Exception ex2)
				{
					Info(L("Chạy tiếp lỗi: ", "Resume failed: ") + Diag.UserReason(ex2) + "\n" + lines?.ToString() + L("\nNhật ký: ", "\nLog: ") + jp);
				}
				Start(force: true);
			};
			stackPanel7.Children.Add(go);
			if (!j.TableUpdated)
			{
				Button back = new Button
				{
					Content = "Hoàn tác (trả dữ liệu về chỗ cũ)",
					Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
					HorizontalAlignment = HorizontalAlignment.Left,
					Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
				};
				back.Click += async (object s, RoutedEventArgs e) =>
				{
					if (Ask("Trả toàn bộ phần dữ liệu đã dời về vị trí cũ (theo nhật ký, xác minh từng khối)?"))
					{
						Button button7 = back;
						bool isEnabled = (go.IsEnabled = false);
						button7.IsEnabled = isEnabled;
						StringBuilder lines = new StringBuilder();
						try
						{
							(long Size, int Sector) info;
							string vol;
							(info, vol) = await Task.Run(() => MoveTarget(j, (string l) =>
							{
								lines.AppendLine(l);
							}));
							await Task.Run(() =>
							{
								PartitionMover.RollbackMove(jp, vol, info.Size, info.Sector, (string l) =>
								{
									lines.AppendLine(l);
								});
							});
							Info("Đã hoàn tác:\n" + lines);
						}
						catch (Exception ex2)
						{
							Info(L("Hoàn tác lỗi: ", "Undo failed: ") + Diag.UserReason(ex2) + L("\nNhật ký: ", "\nLog: ") + jp);
						}
						Start(force: true);
					}
				};
				stackPanel7.Children.Add(back);
			}
			Root.Children.Add(new Border
			{
				Background = new SolidColorBrush(Color.FromRgb(185, 28, 28)),
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				Child = stackPanel7
			});
		}
		DiskPartitionExecutor.ConvertJournal.Entry entry = DiskPartitionExecutor.ConvertJournal.Pending();
		if (entry != null)
		{
			StackPanel stackPanel8 = new StackPanel();
			stackPanel8.Children.Add(new TextBlock
			{
				Text = L("⛔ Lần chuyển ổ " + entry.Disk + " sang " + entry.To + " bị gián đoạn (" + entry.When + "). Bảng phân vùng có thể đang trống - dữ liệu vẫn nằm nguyên chỗ, KHÔNG định dạng / tạo phân vùng trên ổ này.", "⛔ Converting disk " + entry.Disk + " to " + entry.To + " was interrupted (" + entry.When + "). The partition table may be empty - the data is still in place; do NOT format / create partitions on this disk."),
				FontWeight = FontWeights.Bold,
				Foreground = Brushes.White,
				TextWrapping = TextWrapping.Wrap
			});
			Button fix = new Button
			{
				Content = L("Ghi lại bảng phân vùng", "Rewrite Partition Table"),
				Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
				HorizontalAlignment = HorizontalAlignment.Left,
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			};
			fix.Click += async (object s, RoutedEventArgs e) =>
			{
				fix.IsEnabled = false;
				StringBuilder lines = new StringBuilder();
				try
				{
					string text2 = await Task.Run(() => DiskPartitionExecutor.ConvertJournal.Resume((string l) =>
					{
						lines.AppendLine(l);
					}));
					Info(L("✅ Đã hoàn tất: ", "✅ Completed: ") + text2 + "\n" + lines);
				}
				catch (Exception ex2)
				{
					Info(L("Chưa ghi lại được: ", "Could not rewrite: ") + Diag.UserReason(ex2) + "\n" + lines);
				}
				Start(force: true);
			};
			stackPanel8.Children.Add(fix);
			Root.Children.Add(new Border
			{
				Background = new SolidColorBrush(Color.FromRgb(185, 28, 28)),
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				Child = stackPanel8
			});
		}
		List<string> list2 = DiskPartitionJournal.Interrupted();
		if (list2.Count > 0)
		{
			StackPanel stackPanel9 = new StackPanel();
			stackPanel9.Children.Add(new TextBlock
			{
				Text = "⚠ Lần chia ổ trước bị gián đoạn (mất điện / tắt máy giữa chừng). Các bước đã ghi nhận:",
				FontWeight = FontWeights.Bold,
				Foreground = Brushes.White,
				TextWrapping = TextWrapping.Wrap
			});
			foreach (string item6 in list2.Skip(Math.Max(0, list2.Count - 8)))
			{
				stackPanel9.Children.Add(new TextBlock
				{
					Text = "  " + item6,
					Foreground = Brushes.White,
					FontSize = 11.5,
					TextWrapping = TextWrapping.Wrap
				});
			}
			stackPanel9.Children.Add(new TextBlock
			{
				Text = "Hãy kiểm tra bảng dưới đây. Thu nhỏ / mở rộng không xóa dữ liệu; nếu phân vùng nhỏ hơn mong muốn, dùng \"Đổi kích thước\" để mở rộng lại. Bản sao lưu bảng phân vùng: " + DiskPartitionBackup.Dir,
				Foreground = Brushes.White,
				FontSize = 11.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 4.0, 0.0, 6.0)
			});
			Button button6 = new Button
			{
				Content = "Đã hiểu",
				Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
				HorizontalAlignment = HorizontalAlignment.Left
			};
			button6.Click += (object s, RoutedEventArgs e) =>
			{
				DiskPartitionJournal.Acknowledge();
				Build();
			};
			stackPanel9.Children.Add(button6);
			Root.Children.Add(new Border
			{
				Background = new SolidColorBrush(Color.FromRgb(180, 83, 9)),
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				Child = stackPanel9
			});
		}
		foreach (KeyValuePair<int, string> item7 in _hardBlock)
		{
			Root.Children.Add(new Border
			{
				Background = new SolidColorBrush(Color.FromRgb(185, 28, 28)),
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				Child = new TextBlock
				{
					Text = "⛔ Ổ " + item7.Key + ": Ổ đĩa có dấu hiệu tổn thương vật lý / nguy cơ hỏng hóc cao. Tính năng phân vùng bị khóa cứng để tránh chết ổ giữa chừng. Hãy sao lưu dữ liệu ngay lập tức!\n" + item7.Value,
					Foreground = Brushes.White,
					FontWeight = FontWeights.SemiBold,
					TextWrapping = TextWrapping.Wrap
				}
			});
		}
		foreach (DiskLayout item8 in _vm.Disks.Where((DiskLayout x) => x.Unsupported.Length > 0))
		{
			Root.Children.Add(new Border
			{
				Background = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(14.0, 8.0, 14.0, 8.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
				Child = new TextBlock
				{
					Text = "ⓘ Ổ " + item8.Number + " (" + item8.Model + ") không hỗ trợ chia: " + item8.Unsupported,
					Foreground = Brushes.White,
					TextWrapping = TextWrapping.Wrap
				}
			});
		}
		CalmAlertBanners();
		Expander expander = new Expander
		{
			Header = "ⓘ  Điều khoản miễn trừ trách nhiệm & nguyên tắc an toàn (bấm để xem)",
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		expander.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		StackPanel stackPanel10 = new StackPanel
		{
			Margin = new Thickness(18.0, 4.0, 0.0, 4.0)
		};
		stackPanel10.Children.Add(Muted("ĐIỀU KHOẢN MIỄN TRỪ TRÁCH NHIỆM: Phân hệ chia ổ được cung cấp MIỄN PHÍ, theo nguyên trạng (As-Is). Người dùng BẮT BUỘC tự sao lưu dữ liệu quan trọng ra thiết bị lưu trữ ngoài trước khi thực hiện. Trong phạm vi tối đa pháp luật cho phép, tác giả và phần mềm KHÔNG chịu trách nhiệm cho MỌI mất mát/hư hỏng dữ liệu, gián đoạn hay hỏng hóc — dù do lỗi phần mềm, mất điện/sập nguồn/tuột sạc, lỗi phần cứng tiềm ẩn, hay thao tác của người dùng. Nếu không đồng ý, vui lòng không sử dụng chức năng này."));
		stackPanel10.Children.Add(Muted("An toàn: thay đổi chỉ vào HÀNG ĐỢI cho tới khi bấm Áp dụng · trước khi ghi: kiểm tra lại sức khỏe / nhiệt độ ổ, BitLocker, nguồn điện, lỗi hệ thống tệp, đối chiếu ổ / phân vùng không đổi · sao lưu bảng phân vùng · xác nhận 2 lớp · thực thi bằng bộ máy lưu trữ của Windows (không tự ngắt giữa chừng) · lỗi thì tự hoàn tác (trừ Xóa / Định dạng). EFI / MSR / Recovery chỉ được XÓA sau khi bạn xác nhận cảnh báo; các thao tác khác trên chúng bị khóa."));
		if (_vm.LoadError.Length > 0)
		{
			stackPanel10.Children.Add(Muted("Lỗi đọc ổ: " + _vm.LoadError));
		}
		expander.Content = stackPanel10;
		Root.Children.Add(expander);
	}

	private static ((long Size, int Sector) Info, string Vol) MoveTarget(MoveJournal j, Action<string> log)
	{
		int dn = DiskPartitionManagerService.ResolveDisk(j.DiskNumber, j.DiskId, log);
		(long, int) item = DiskPartitionManagerService.DiskInfo(dn);
		string item2 = "";
		try
		{
			PartInfo partInfo = DiskPartitionManagerService.ReadLayout().FirstOrDefault((DiskLayout x) => x.Number == dn)?.Parts.FirstOrDefault((PartInfo x) => x.Kind != PartKind.Unallocated && x.PartitionNumber > 0 && x.Offset == j.OldOffset && x.Size == j.Length);
			if (partInfo != null)
			{
				item2 = ((partInfo.Letter != '\0') ? partInfo.Letter.ToString() : (partInfo.VolumePath ?? ""));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionView.MoveTarget", ex);
		}
		return (Info: item, Vol: item2);
	}

	private Border Card()
	{
		Border border = new Border();
		border.CornerRadius = new CornerRadius(8.0);
		border.Padding = new Thickness(12.0, 10.0, 12.0, 10.0);
		border.Margin = new Thickness(0.0, 0.0, 0.0, 12.0);
		border.BorderThickness = new Thickness(1.0);
		border.Child = new StackPanel();
		border.Effect = new DropShadowEffect
		{
			BlurRadius = 10.0,
			ShadowDepth = 1.0,
			Opacity = 0.07,
			Direction = 270.0
		};
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		return border;
	}

	private static TextBlock Title(string t)
	{
		TextBlock textBlock = new TextBlock();
		textBlock.Text = t;
		textBlock.FontSize = 14.0;
		textBlock.FontWeight = FontWeights.Bold;
		textBlock.Margin = new Thickness(0.0, 0.0, 0.0, 4.0);
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		return textBlock;
	}

	private static TextBlock Muted(string t)
	{
		TextBlock textBlock = new TextBlock();
		textBlock.Text = t;
		textBlock.FontSize = 12.0;
		textBlock.TextWrapping = TextWrapping.Wrap;
		textBlock.Margin = new Thickness(0.0, 2.0, 0.0, 4.0);
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		return textBlock;
	}

	private static Button Btn(string glyph, string text, bool accent = false)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = glyph,
			FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = 14.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = PartitionText.T(text),
			VerticalAlignment = VerticalAlignment.Center
		});
		Button button = new Button
		{
			Content = stackPanel,
			Padding = new Thickness(10.0, 6.0, 12.0, 6.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 6.0)
		};
		if (accent && Application.Current?.TryFindResource("PrimaryButton") is Style style)
		{
			button.Style = style;
		}
		return button;
	}

	private static ControlTemplate MakeActionTemplate()
	{
		ControlTemplate controlTemplate = new ControlTemplate(typeof(Button));
		FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(Border), "Bd");
		frameworkElementFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(6.0));
		frameworkElementFactory.SetValue(Border.BackgroundProperty, Brushes.Transparent);
		frameworkElementFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
		FrameworkElementFactory frameworkElementFactory2 = new FrameworkElementFactory(typeof(ContentPresenter));
		frameworkElementFactory2.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
		frameworkElementFactory2.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
		frameworkElementFactory.AppendChild(frameworkElementFactory2);
		controlTemplate.VisualTree = frameworkElementFactory;
		Trigger trigger = new Trigger
		{
			Property = UIElement.IsMouseOverProperty,
			Value = true
		};
		trigger.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(22, 96, 96, 112)), "Bd"));
		Trigger trigger2 = new Trigger
		{
			Property = ButtonBase.IsPressedProperty,
			Value = true
		};
		trigger2.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(38, 96, 96, 112)), "Bd"));
		Trigger trigger3 = new Trigger
		{
			Property = UIElement.IsEnabledProperty,
			Value = false
		};
		trigger3.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "Bd"));
		controlTemplate.Triggers.Add(trigger);
		controlTemplate.Triggers.Add(trigger2);
		controlTemplate.Triggers.Add(trigger3);
		return controlTemplate;
	}

	private static Button Link(string glyph, string text, Action click, string key = null)
	{
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true
		};
		TextBlock textBlock = new TextBlock
		{
			Text = glyph,
			FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = 13.0,
			Width = 20.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
		DockPanel.SetDock(textBlock, Dock.Left);
		dockPanel.Children.Add(textBlock);
		if (!string.IsNullOrEmpty(key))
		{
			TextBlock textBlock2 = new TextBlock
			{
				Text = key,
				FontSize = 10.5,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
				Opacity = 0.75
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			DockPanel.SetDock(textBlock2, Dock.Right);
			dockPanel.Children.Add(textBlock2);
		}
		TextBlock textBlock3 = new TextBlock
		{
			Text = PartitionText.T(text),
			VerticalAlignment = VerticalAlignment.Center,
			FontSize = 12.0,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		dockPanel.Children.Add(textBlock3);
		Button button = new Button
		{
			Content = dockPanel,
			HorizontalContentAlignment = HorizontalAlignment.Stretch,
			Padding = new Thickness(6.0, 0.0, 6.0, 0.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 1.0),
			MinHeight = 28.0,
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand,
			Template = ActionTemplate,
			ToolTip = PartitionText.T(text) + (string.IsNullOrEmpty(key) ? "" : ("  (" + key + ")"))
		};
		AutomationProperties.SetName(button, PartitionText.T(text));
		if (!string.IsNullOrEmpty(key))
		{
			AutomationProperties.SetAcceleratorKey(button, key);
		}
		button.Click += (object s, RoutedEventArgs e) =>
		{
			click();
		};
		return button;
	}

	private static TextBlock Group(string t)
	{
		TextBlock textBlock = new TextBlock();
		textBlock.Text = PartitionText.T(t).ToUpperInvariant();
		textBlock.FontWeight = FontWeights.SemiBold;
		textBlock.FontSize = 10.5;
		textBlock.Margin = new Thickness(6.0, 8.0, 0.0, 2.0);
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		return textBlock;
	}

	private static Expander Fold(string header, IEnumerable<UIElement> items, bool open = false)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		foreach (UIElement item in items)
		{
			stackPanel.Children.Add(item);
		}
		Expander expander = new Expander();
		expander.Header = PartitionText.T(header);
		expander.IsExpanded = open;
		expander.Content = stackPanel;
		expander.Margin = new Thickness(2.0, 6.0, 0.0, 0.0);
		expander.FontSize = 11.5;
		expander.SetResourceReference(Control.ForegroundProperty, "TextMutedBrush");
		return expander;
	}

	private UIElement ToolBarUi()
	{
		List<(string, string, Action, string)> list = new List<(string, string, Action, string)>
		{
			("\ue72c", "Đọc lại", Reload, "Đọc lại ổ đĩa từ Windows (F5)"),
			("\ue721", "Khôi phục phân vùng", DoScanLost, "Tìm & khôi phục phân vùng bị mất: vùng trống hoặc toàn ổ, nhanh hoặc từng sector, bảng GPT dự phòng, cứu tệp từ vùng mất (quét chỉ đọc)"),
			("\ue8b7", "Cứu dữ liệu & Thư mục", DoDataRecovery, "Phục hồi dữ liệu chuyên sâu ($MFT + Quét sâu Sector RAW) & Quản lý thư mục kiểu MiniTool"),
			("\ue9f9", "Kiểm tra bề mặt", () =>
			{
				DiskLayout diskLayout = SelDisk();
				if (diskLayout != null)
				{
					new SurfaceTestWindow(Owner, diskLayout).Show();
				}
			}, "Đọc toàn bộ ổ tìm vùng lỗi (chỉ đọc)"),
			("\ue9d2", "Kiểm tra Partition Table", DoTableCheck, "Kiểm tra GPT / MBR (chỉ đọc)"),
			("\ue9d9", "Benchmark", () =>
			{
				BenchRequested?.Invoke();
			}, "Chuyển sang tab Đo tốc độ"),
			("\ue8f1", TestVhdService.Exists ? "Gỡ ổ ảo thử" : "Ổ ảo thử nghiệm", DoTestVhd, "Tạo / gỡ ổ ảo VHDX 8 GB để tập chia ổ"),
			("\ue9d5", "Tự kiểm tra", RunSuite, "Chạy toàn bộ thao tác chia ổ trên 2 ổ ảo tạm (không đụng ổ thật) - kiểm tra máy này chia ổ có ổn không"),
			(PartitionFeatures.Experimental ? "\ue73e" : "\ue9ce", PartitionFeatures.Experimental ? "Thử nghiệm: BẬT" : "Thử nghiệm: TẮT", ToggleExperimental, "Bật / tắt sửa cấu trúc hệ thống tệp (thu nhỏ NTFS từ trái, đổi kích thước FAT32)"),
			("\ue897", "Hướng dẫn", () =>
			{
				Info("ĐIỀU KHOẢN MIỄN TRỪ TRÁCH NHIỆM: Phân hệ chia ổ được cung cấp MIỄN PHÍ, theo nguyên trạng (As-Is). Người dùng BẮT BUỘC tự sao lưu dữ liệu quan trọng ra thiết bị lưu trữ ngoài trước khi thực hiện. Trong phạm vi tối đa pháp luật cho phép, tác giả và phần mềm KHÔNG chịu trách nhiệm cho MỌI mất mát/hư hỏng dữ liệu, gián đoạn hay hỏng hóc — dù do lỗi phần mềm, mất điện/sập nguồn/tuột sạc, lỗi phần cứng tiềm ẩn, hay thao tác của người dùng. Nếu không đồng ý, vui lòng không sử dụng chức năng này.");
			}, "Điều khoản & nguyên tắc an toàn"),
			("\ue765", "Phím tắt", () =>
			{
				Info("PHÍM TẮT (dùng được ở bất kỳ đâu trên trang Chia ổ):\n\nCtrl+A : Áp dụng các thao tác đang chờ\nCtrl+Z : Hoàn tác thao tác cuối\nCtrl+Y : Làm lại\nCtrl+D : Hủy tất cả thao tác đang chờ\nDelete : Xóa phân vùng đang chọn\nCtrl+R : Di chuyển / Đổi kích thước\nCtrl+S : Chia phân vùng\nCtrl+E : Mở rộng phân vùng\nCtrl+F : Định dạng phân vùng\nCtrl+N : Tạo phân vùng (vùng trống)\nF2     : Đặt tên phân vùng\nF5     : Đọc lại ổ đĩa\nEsc    : Bỏ chọn");
			}, "Xem danh sách phím tắt")
		};
		OverflowRow overflowRow = new OverflowRow
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		foreach (var item in list)
		{
			Button button = Tool(item.Item1, item.Item2, item.Item4);
			Action act = item.Item3;
			button.Click += (object s, RoutedEventArgs e) =>
			{
				try
				{
					act();
				}
				catch (Exception ex)
				{
					Diag.Log("Partition", "Warn", "Thanh công cụ lỗi: " + Diag.Reason(ex), ex);
				}
			};
			overflowRow.Children.Add(button);
		}
		Button more = Tool("\ue712", "Thêm", "Tất cả công cụ của trang Quản lý phân vùng");
		ContextMenu menu = new ContextMenu();
		foreach (var item2 in list)
		{
			MenuItem menuItem = new MenuItem
			{
				Header = PartitionText.T(item2.Item2),
				ToolTip = PartitionText.T(item2.Item4),
				Icon = new TextBlock
				{
					Text = item2.Item1,
					FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
					FontSize = 14.0
				}
			};
			Action act2 = item2.Item3;
			menuItem.Click += (object s, RoutedEventArgs e) =>
			{
				try
				{
					act2();
				}
				catch (Exception ex)
				{
					Diag.Log("Partition", "Warn", "Thanh công cụ lỗi: " + Diag.Reason(ex), ex);
				}
			};
			menu.Items.Add(menuItem);
		}
		more.ContextMenu = menu;
		more.Click += (object s, RoutedEventArgs e) =>
		{
			menu.PlacementTarget = more;
			menu.Placement = PlacementMode.Bottom;
			menu.IsOpen = true;
		};
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true
		};
		DockPanel.SetDock(more, Dock.Right);
		Border border = new Border
		{
			Width = 1.0,
			Margin = new Thickness(6.0, 6.0, 6.0, 6.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "LineBrush");
		DockPanel.SetDock(border, Dock.Right);
		dockPanel.Children.Add(more);
		dockPanel.Children.Add(border);
		dockPanel.Children.Add(overflowRow);
		Border border2 = new Border();
		border2.CornerRadius = new CornerRadius(8.0);
		border2.Padding = new Thickness(4.0, 2.0, 4.0, 2.0);
		border2.Margin = new Thickness(0.0, 0.0, 0.0, 10.0);
		border2.BorderThickness = new Thickness(1.0);
		border2.Child = dockPanel;
		border2.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border2.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		return border2;
		static Button Tool(string glyph, string text, string tip)
		{
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			TextBlock textBlock = new TextBlock
			{
				Text = glyph,
				FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
				FontSize = 15.0,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 7.0, 0.0)
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
			TextBlock textBlock2 = new TextBlock
			{
				Text = PartitionText.T(text),
				FontSize = 12.5,
				VerticalAlignment = VerticalAlignment.Center
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			stackPanel.Children.Add(textBlock);
			stackPanel.Children.Add(textBlock2);
			return new Button
			{
				Content = stackPanel,
				Padding = new Thickness(10.0, 7.0, 12.0, 7.0),
				Margin = new Thickness(0.0, 0.0, 2.0, 0.0),
				Background = Brushes.Transparent,
				BorderThickness = new Thickness(0.0),
				Cursor = Cursors.Hand,
				ToolTip = PartitionText.T(tip),
				Template = ActionTemplate
			};
		}
	}

	private void RunSuite()
	{
		if (_vm.PendingOperations.Count > 0)
		{
			Info("Hãy Áp dụng hoặc Hủy các thao tác đang chờ trước khi tự kiểm tra.");
			return;
		}
		long num = 0L;
		try
		{
			num = new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetTempPath())).AvailableFreeSpace;
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionView.Catch", ex);
		}
		if (num > 0 && num < 3221225472u)
		{
			Info("Ổ chứa thư mục tạm còn " + PartFmt.Size(num) + " - cần ít nhất 3 GB trống để tạo ổ ảo thử nghiệm.");
		}
		else if (Ask("TỰ KIỂM TRA CHIA Ổ\n\nPhần mềm sẽ tạo 2 ổ ảo tạm trong thư mục tạm (dùng ≈ 1 - 2 GB, tự xóa khi xong), chạy hết các thao tác chia ổ trên đó và so dữ liệu từng bước.\nKHÔNG đụng ổ cứng thật. Thời gian ≈ 2 - 8 phút. Trong lúc chạy, File Explorer có thể hiện / ẩn vài ổ đĩa ảo.\n\nBắt đầu?"))
		{
			new SuiteDialog(Owner).ShowDialog();
			Start(force: true);
		}
	}

	private void ToggleExperimental()
	{
		if (PartitionFeatures.Experimental || Ask("BẬT TÍNH NĂNG THỬ NGHIỆM?\n\n• Thu nhỏ NTFS từ trái: chỉ chuyển dữ liệu nằm ở phần bị cắt rồi VIẾT LẠI địa chỉ trong bảng MFT (không dời cả ổ) - nhanh hơn nhiều khi ổ nhiều dữ liệu.\n\nĐã kiểm thử trên ảnh NTFS thật bằng công cụ kiểm tra độc lập, có nhật ký chống mất điện, nhưng CHƯA kiểm chứng trên nhiều máy Windows. Sau khi sửa NTFS, Windows sẽ chạy chkdsk xác nhận ở lần khởi động / gắn ổ tiếp theo. Hãy sao lưu dữ liệu quan trọng trước."))
		{
			PartitionFeatures.Experimental = !PartitionFeatures.Experimental;
			Build();
		}
	}

	private void Reload()
	{
		if (_vm.PendingOperations.Count == 0 || Ask("Đọc lại sẽ hủy hàng đợi hiện tại. Tiếp tục?"))
		{
			Start(force: true);
		}
	}

	private IEnumerable<(string, Action)> WizardActions()
	{
		return new (string, Action)[7]
		{
			("Sao chép phân vùng", DoCopy),
			("Khôi phục phân vùng (quét phân vùng bị mất)", DoScanLost),
			("Quản lý BitLocker", () =>
			{
				new BitLockerManagerDialog(Owner).ShowDialog();
			}),
			("Chuyển Windows sang ổ khác", () =>
			{
				DiskLayout diskLayout = _vm.Disks.FirstOrDefault((DiskLayout x) => x.IsBoot || x.Parts.Any((PartInfo p) => p.Kind == PartKind.Os));
				if (diskLayout == null)
				{
					Info("Không tìm thấy ổ Windows.");
				}
				else
				{
					DoCopyDisk(diskLayout, os: true);
				}
			}),
			("Sao chép ổ", () =>
			{
				DiskLayout diskLayout = CurDisk();
				if (diskLayout == null)
				{
					Info("Hãy chọn ổ nguồn (bấm dòng tiêu đề ổ).");
				}
				else
				{
					DoCopyDisk(diskLayout, os: false);
				}
			}),
			("Khôi phục dữ liệu", DoDataRecovery),
			(TestVhdService.Exists ? "Gỡ ổ ảo thử nghiệm" : "Tạo ổ ảo thử nghiệm (8 GB)", DoTestVhd)
		};
	}

	private DiskLayout CurDisk()
	{
		if (_selDisk < 0)
		{
			return SelDiskQuiet();
		}
		return _vm.Disks.FirstOrDefault((DiskLayout x) => x.Number == _selDisk);
	}

	private DiskLayout SelDiskQuiet()
	{
		if (_vm.Selected != null)
		{
			return _vm.Disks.FirstOrDefault((DiskLayout x) => x.Number == _vm.Selected.DiskNumber);
		}
		return null;
	}

	private IEnumerable<(string, Action)> DiskActions()
	{
		return new (string, Action)[15]
		{
			("Căn chỉnh tất cả phân vùng (kiểm tra 4K)", CheckAlign),
			("Kiểm tra bảng phân vùng", DoTableCheck),
			("Xóa tất cả phân vùng", On((DiskLayout d) =>
			{
				DiskOp(d, OpKind.DeleteAll);
			})),
			("Kiểm tra bề mặt", On((DiskLayout d) =>
			{
				new SurfaceTestWindow(Owner, d).Show();
			})),
			("Khôi phục phân vùng", DoScanLost),
			("Xóa sạch ổ", On((DiskLayout d) =>
			{
				DiskOp(d, OpKind.WipeDisk);
			})),
			("Chuyển GPT ↔ MBR / Khởi tạo ổ (ổ trống)", On((DiskLayout d) =>
			{
				DiskOp(d, (d.Style == "RAW") ? OpKind.InitDisk : OpKind.ConvertStyle);
			})),
			("Chuyển MBR sang GPT (ổ Windows, giữ dữ liệu)", On(DoMbr2Gpt)),
			("Dựng lại khởi động (MBR / BCD)", On(DoRebuildBoot)),
			("Chuyển GPT ↔ MBR giữ dữ liệu (ổ dữ liệu)", On(DoConvertKeep)),
			("Sao chép ổ", On((DiskLayout d) =>
			{
				DoCopyDisk(d, os: false);
			})),
			("Chuyển Windows sang ổ khác", On((DiskLayout d) =>
			{
				DoCopyDisk(d, os: true);
			})),
			("Chuyển ổ động sang cơ bản (ổ trống)", On(DoDynToBasic)),
			("Sửa ổ RAW", On(FixRaw)),
			("Thuộc tính ổ", On(DiskProps))
		};
		Action On(Action<DiskLayout> f)
		{
			return () =>
			{
				DiskLayout diskLayout = CurDisk();
				if (diskLayout == null)
				{
					Info("Hãy chọn 1 ổ đĩa (bấm dòng tiêu đề ổ hoặc ô ổ trên bản đồ).");
				}
				else
				{
					f(diskLayout);
				}
			};
		}
	}

	private UIElement LeftPanel()
	{
		Border border = Card();
		border.Padding = new Thickness(8.0, 6.0, 8.0, 8.0);
		StackPanel stackPanel = (StackPanel)border.Child;
		PartInfo selected = _vm.Selected;
		DiskLayout diskLayout;
		if (_selDisk >= 0)
		{
			diskLayout = _vm.SimDisk(_selDisk);
		}
		else
		{
			diskLayout = ((selected != null) ? _vm.SimDisk(selected.DiskNumber) : null);
		}
		if (diskLayout != null)
		{
			Border border2 = new Border
			{
				CornerRadius = new CornerRadius(6.0),
				Padding = new Thickness(8.0, 5.0, 8.0, 5.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 2.0),
				BorderThickness = new Thickness(1.0)
			};
			border2.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
			border2.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
			StackPanel stackPanel2 = new StackPanel();
			TextBlock textBlock = new TextBlock
			{
				Text = "\ud83d\udcbd Ổ " + diskLayout.Number + " · " + diskLayout.Model,
				FontWeight = FontWeights.Bold,
				FontSize = 12.0,
				TextTrimming = TextTrimming.CharacterEllipsis,
				ToolTip = diskLayout.Model + " · " + UiSize(diskLayout.Size)
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			stackPanel2.Children.Add(textBlock);
			TextBlock textBlock2 = new TextBlock();
			textBlock2.FontSize = 11.5;
			textBlock2.TextTrimming = TextTrimming.CharacterEllipsis;
			textBlock2.Text = ((selected != null && _selDisk < 0) ? ("▸ " + PartitionLabels.Name(selected) + " · " + UiSize(selected.Size) + ((selected.FileSystem.Length > 0) ? (" · " + selected.FileSystem) : "")) : ("▸ Cả ổ · " + diskLayout.Style + " · " + UiSize(diskLayout.Size)));
			TextBlock textBlock3 = textBlock2;
			textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			stackPanel2.Children.Add(textBlock3);
			border2.Child = stackPanel2;
			stackPanel.Children.Add(border2);
		}
		if (_selDisk >= 0)
		{
			stackPanel.Children.Add(Group(PartitionText.T("Thao tác ổ đĩa · Ổ ") + _selDisk));
			List<(string, Action)> list = DiskActions().ToList();
			foreach (var (text, click) in list.Take(5))
			{
				stackPanel.Children.Add(Link("\ueda2", text, click));
			}
			if (list.Count > 5)
			{
				stackPanel.Children.Add(Fold("Thêm thao tác ổ (" + (list.Count - 5) + ")", list.Skip(5).Select((Func<(string, Action), UIElement>)(((string, Action) x) => Link("\ueda2", x.Item1, x.Item2)))));
			}
		}
		else if (selected != null && selected.Kind == PartKind.Unallocated)
		{
			stackPanel.Children.Add(Group("Vùng chưa phân vùng"));
			stackPanel.Children.Add(Link("\ue710", "Tạo phân vùng", DoCreate, "Ctrl+N"));
			stackPanel.Children.Add(Link("\ue721", "Khôi phục phân vùng", DoScanLost));
			stackPanel.Children.Add(Link("\ue9f9", "Kiểm tra bề mặt", () =>
			{
				DiskLayout diskLayout2 = SelDiskQuiet();
				if (diskLayout2 != null)
				{
					new SurfaceTestWindow(Owner, diskLayout2).Show();
				}
			}));
		}
		else if (selected != null)
		{
			stackPanel.Children.Add(Group("Phân vùng"));
			stackPanel.Children.Add(Link("\ue740", "Di chuyển / Đổi kích thước", () =>
			{
				DoResize(split: false);
			}, "Ctrl+R"));
			stackPanel.Children.Add(Link("\ue8c6", "Chia phân vùng", () =>
			{
				DoResize(split: true);
			}, "Ctrl+S"));
			stackPanel.Children.Add(Link("\ue8a0", "Mở rộng", DoExtendWizard, "Ctrl+E"));
			stackPanel.Children.Add(Link("\ue8f4", "Gộp", DoMerge));
			stackPanel.Children.Add(Link("\ue74d", "Xóa", () =>
			{
				DoDestroy(format: false);
			}, "Del"));
			stackPanel.Children.Add(Link("\ue8b7", "Định dạng", () =>
			{
				DoDestroy(format: true);
			}, "Ctrl+F"));
			stackPanel.Children.Add(Link("\ue70f", "Đặt tên", DoLabel, "F2"));
			stackPanel.Children.Add(Link("\ue8ac", "Đổi ký tự ổ", DoLetter));
			stackPanel.Children.Add(Link("\ue721", "Cứu dữ liệu & Thư mục", DoDataRecovery));
			stackPanel.Children.Add(Fold("Thêm thao tác", new UIElement[10]
			{
				Link("\ue8c8", "Sao chép phân vùng", DoCopy),
				Link("\ue9d9", "Căn chỉnh phân vùng", DoAlignPart),
				Link("\ue9f9", "Kiểm tra hệ thống tệp", DoChkdsk),
				Link("\ue75c", "Xóa sạch phân vùng", DoWipePart),
				Link("\ue8ec", "Đổi số serial", DoSerial),
				Link("\ue8ec", "Đổi mã loại phân vùng", DoTypeId),
				Link("\ue7b3", selected.IsHidden ? "Hiện phân vùng" : "Ẩn phân vùng", DoHide),
				Link("\ue7e8", selected.IsActive ? "Bỏ Active" : "Đặt Active (MBR)", DoActive),
				Link("\ue8ab", selected.IsLogical ? "Đặt thành phân vùng Chính (MBR)" : "Đặt thành phân vùng Logic (MBR)", DoMbrKind),
				Link("\ue946", "Thuộc tính", () =>
				{
					if (_vm.Selected != null)
					{
						ShowPartProps(_vm.Selected);
					}
				})
			}));
		}
		else
		{
			stackPanel.Children.Add(Muted("Bấm chọn 1 ổ đĩa hoặc phân vùng để xem thao tác."));
		}
		stackPanel.Children.Add(Fold("Trình hướng dẫn", WizardActions().Select((Func<(string, Action), UIElement>)(((string, Action) x) => Link("\ue8c8", x.Item1, x.Item2)))));
		return new StackPanel
		{
			Children = 
			{
				QueueCard(),
				(UIElement)border
			}
		};
	}

	private UIElement QueueCard()
	{
		Border border = Card();
		border.CornerRadius = new CornerRadius(8.0);
		border.Padding = new Thickness(12.0, 10.0, 12.0, 12.0);
		border.Effect = new DropShadowEffect
		{
			BlurRadius = 18.0,
			ShadowDepth = 3.0,
			Opacity = 0.14,
			Direction = 270.0
		};
		StackPanel stackPanel = (StackPanel)border.Child;
		int count = _vm.PendingOperations.Count;
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		Border border2 = new Border
		{
			CornerRadius = new CornerRadius(9.0),
			Padding = new Thickness(7.0, 0.0, 7.0, 1.0),
			VerticalAlignment = VerticalAlignment.Center,
			Child = new TextBlock
			{
				Text = count.ToString(),
				FontSize = 11.0,
				FontWeight = FontWeights.Bold,
				Foreground = Brushes.White
			}
		};
		border2.Background = ((count > 0) ? AccentGradient() : new SolidColorBrush(Color.FromRgb(148, 163, 184)));
		DockPanel.SetDock(border2, Dock.Right);
		dockPanel.Children.Add(border2);
		TextBlock textBlock = new TextBlock
		{
			Text = PartitionText.T("HÀNG CHỜ THAO TÁC"),
			FontSize = 11.0,
			FontWeight = FontWeights.Bold,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		dockPanel.Children.Add(textBlock);
		stackPanel.Children.Add(dockPanel);
		if (count == 0)
		{
			TextBlock textBlock2 = new TextBlock
			{
				Text = "\ueda2",
				FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
				FontSize = 34.0,
				Opacity = 0.32,
				HorizontalAlignment = HorizontalAlignment.Center,
				Margin = new Thickness(0.0, 6.0, 0.0, 4.0)
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			stackPanel.Children.Add(textBlock2);
			TextBlock textBlock3 = Muted(PartitionText.T("Chưa có thao tác nào"));
			textBlock3.HorizontalAlignment = HorizontalAlignment.Center;
			textBlock3.FontWeight = FontWeights.SemiBold;
			textBlock3.TextAlignment = TextAlignment.Center;
			stackPanel.Children.Add(textBlock3);
			TextBlock textBlock4 = Muted(PartitionText.T("Chọn phân vùng rồi chọn thao tác. Ổ đĩa chỉ thay đổi khi bấm Áp dụng."));
			textBlock4.FontSize = 11.0;
			textBlock4.TextAlignment = TextAlignment.Center;
			stackPanel.Children.Add(textBlock4);
			if (_vm.CanRedo)
			{
				Button button = Ghost("\ue7a6", "Làm lại", "Làm lại (Ctrl+Y)", () =>
				{
					_vm.Redo();
					Build();
				});
				button.HorizontalAlignment = HorizontalAlignment.Center;
				stackPanel.Children.Add(button);
			}
			return border;
		}
		for (int num = 0; num < count; num++)
		{
			PartitionOperation partitionOperation = _vm.PendingOperations[num];
			int idx = num;
			Grid grid = new Grid
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 0.0)
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(26.0)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			Grid grid2 = new Grid();
			if (num < count - 1)
			{
				Border border3 = new Border
				{
					Width = 2.0,
					HorizontalAlignment = HorizontalAlignment.Center,
					Margin = new Thickness(0.0, 18.0, 0.0, 0.0)
				};
				border3.SetResourceReference(Border.BackgroundProperty, "LineStrongBrush");
				grid2.Children.Add(border3);
			}
			Border element = new Border
			{
				Width = 18.0,
				Height = 18.0,
				CornerRadius = new CornerRadius(9.0),
				VerticalAlignment = VerticalAlignment.Top,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0),
				Background = (partitionOperation.Irreversible ? new SolidColorBrush(Color.FromRgb(220, 38, 38)) : AccentGradient()),
				Child = new TextBlock
				{
					Text = (num + 1).ToString(),
					FontSize = 10.0,
					FontWeight = FontWeights.Bold,
					Foreground = Brushes.White,
					HorizontalAlignment = HorizontalAlignment.Center,
					VerticalAlignment = VerticalAlignment.Center
				}
			};
			grid2.Children.Add(element);
			grid.Children.Add(grid2);
			TextBlock textBlock5 = new TextBlock();
			textBlock5.Text = (partitionOperation.Irreversible ? "⚠ " : "") + "[Ổ " + partitionOperation.DiskNumber + "] " + partitionOperation.Description;
			textBlock5.FontSize = 12.0;
			textBlock5.TextWrapping = TextWrapping.Wrap;
			textBlock5.Margin = new Thickness(4.0, 1.0, 4.0, 10.0);
			textBlock5.ToolTip = partitionOperation.Description;
			TextBlock textBlock6 = textBlock5;
			textBlock6.SetResourceReference(TextBlock.ForegroundProperty, partitionOperation.Irreversible ? "ErrBrush" : "TextBrush");
			Grid.SetColumn(textBlock6, 1);
			grid.Children.Add(textBlock6);
			Button button2 = new Button
			{
				Content = "✕",
				Padding = new Thickness(5.0, 0.0, 5.0, 0.0),
				Background = Brushes.Transparent,
				BorderThickness = new Thickness(0.0),
				VerticalAlignment = VerticalAlignment.Top,
				ToolTip = "Bỏ thao tác này (kèm các thao tác sau nó trên cùng ổ)",
				Cursor = Cursors.Hand,
				Template = ActionTemplate
			};
			button2.Click += (object s, RoutedEventArgs e) =>
			{
				_vm.RemoveAt(idx);
				Build();
			};
			Grid.SetColumn(button2, 2);
			grid.Children.Add(button2);
			stackPanel.Children.Add(grid);
		}
		Button button3 = new Button();
		button3.Template = PillTemplate;
		button3.Background = AccentGradient();
		button3.Foreground = Brushes.White;
		button3.Cursor = Cursors.Hand;
		button3.Height = 40.0;
		button3.Margin = new Thickness(0.0, 4.0, 0.0, 6.0);
		button3.HorizontalAlignment = HorizontalAlignment.Stretch;
		button3.ToolTip = "Áp dụng các thao tác đang chờ (Ctrl+A)";
		button3.Content = new TextBlock
		{
			Text = "✓  " + PartitionText.T("Áp dụng") + " (" + count + ")",
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Brushes.White
		};
		Button button4 = button3;
		button4.Click += (object s, RoutedEventArgs e) =>
		{
			Apply();
		};
		stackPanel.Children.Add(button4);
		WrapPanel wrapPanel = new WrapPanel();
		wrapPanel.Children.Add(Ghost("\ue7a7", "Hoàn tác", "Hoàn tác (Ctrl+Z)", () =>
		{
			_vm.UndoLast();
			Build();
		}));
		Button button5 = Ghost("\ue7a6", "Làm lại", "Làm lại (Ctrl+Y)", () =>
		{
			_vm.Redo();
			Build();
		});
		button5.IsEnabled = _vm.CanRedo;
		wrapPanel.Children.Add(button5);
		wrapPanel.Children.Add(Ghost("\ue711", "Hủy tất cả", "Hủy tất cả (Ctrl+D)", () =>
		{
			if (Ask("Hủy tất cả " + _vm.PendingOperations.Count + " thao tác đang chờ?"))
			{
				_vm.Discard();
				Build();
			}
		}));
		stackPanel.Children.Add(wrapPanel);
		if (_vm.LastTidy.Length > 0)
		{
			TextBlock textBlock7 = Muted("⚡ Đã tự tối ưu: " + _vm.LastTidy);
			textBlock7.FontSize = 11.0;
			textBlock7.Margin = new Thickness(2.0, 4.0, 0.0, 0.0);
			textBlock7.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
			stackPanel.Children.Add(textBlock7);
		}
		TextBlock textBlock8 = Muted(ApplyEstimate.Short(_vm.PendingOperations));
		textBlock8.FontSize = 11.0;
		textBlock8.Margin = new Thickness(2.0, 4.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock8);
		TextBlock textBlock9 = Muted("Ctrl+A áp dụng · Ctrl+Z hoàn tác · Ctrl+D hủy");
		textBlock9.FontSize = 10.5;
		textBlock9.Margin = new Thickness(2.0, 2.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock9);
		return border;
	}

	private void CalmAlertBanners()
	{
		foreach (Border item2 in Root.Children.OfType<Border>())
		{
			if (!(item2.Background is SolidColorBrush { Color: var color }))
			{
				continue;
			}
			string name;
			string name2;
			if (color == Color.FromRgb(127, 29, 29) || color == Color.FromRgb(185, 28, 28))
			{
				name = "ErrBgBrush";
				name2 = "ErrBrush";
			}
			else if (color == Color.FromRgb(180, 83, 9))
			{
				name = "WarnBgBrush";
				name2 = "WarnBrush";
			}
			else if (color == Color.FromRgb(30, 64, 175) || color == Color.FromRgb(29, 78, 216))
			{
				name = "SurfaceBrush";
				name2 = "AccentBrush";
			}
			else
			{
				if (!(color == Color.FromRgb(71, 85, 105)))
				{
					continue;
				}
				name = "Surface2Brush";
				name2 = "LineStrongBrush";
			}
			item2.SetResourceReference(Border.BackgroundProperty, name);
			item2.SetResourceReference(Border.BorderBrushProperty, name2);
			item2.BorderThickness = new Thickness(1.0);
			Stack<DependencyObject> stack = new Stack<DependencyObject>();
			stack.Push(item2.Child);
			while (stack.Count > 0)
			{
				DependencyObject dependencyObject = stack.Pop();
				if (dependencyObject is TextBlock textBlock && textBlock.Foreground == Brushes.White)
				{
					textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
				}
				else if (dependencyObject is Panel panel)
				{
					foreach (UIElement child in panel.Children)
					{
						stack.Push(child);
					}
				}
				else if (dependencyObject is Decorator { Child: not null } decorator)
				{
					stack.Push(decorator.Child);
				}
			}
		}
	}

	private static Brush AccentGradient()
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromRgb(0, 95, 184));
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	private Button Ghost(string glyph, string text, string tip, Action act)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		TextBlock textBlock = new TextBlock
		{
			Text = glyph,
			FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = 13.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
		TextBlock textBlock2 = new TextBlock
		{
			Text = PartitionText.T(text),
			FontSize = 12.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(textBlock2);
		Button button = new Button();
		button.Content = stackPanel;
		button.Padding = new Thickness(8.0, 5.0, 10.0, 5.0);
		button.Margin = new Thickness(0.0, 0.0, 4.0, 2.0);
		button.Background = Brushes.Transparent;
		button.BorderThickness = new Thickness(0.0);
		button.Cursor = Cursors.Hand;
		button.ToolTip = tip;
		button.Template = ActionTemplate;
		button.Click += (object s, RoutedEventArgs e) =>
		{
			try
			{
				act();
			}
			catch (Exception ex)
			{
				Diag.Log("Partition", "Warn", "Nút hàng chờ lỗi: " + Diag.Reason(ex), ex);
			}
		};
		return button;
	}

	private static ControlTemplate MakePillTemplate()
	{
		ControlTemplate controlTemplate = new ControlTemplate(typeof(Button));
		FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(Border), "Bd");
		frameworkElementFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(8.0));
		frameworkElementFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
		FrameworkElementFactory frameworkElementFactory2 = new FrameworkElementFactory(typeof(ContentPresenter));
		frameworkElementFactory2.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
		frameworkElementFactory2.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
		frameworkElementFactory.AppendChild(frameworkElementFactory2);
		controlTemplate.VisualTree = frameworkElementFactory;
		Trigger trigger = new Trigger
		{
			Property = UIElement.IsMouseOverProperty,
			Value = true
		};
		trigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.9, "Bd"));
		Trigger trigger2 = new Trigger
		{
			Property = ButtonBase.IsPressedProperty,
			Value = true
		};
		trigger2.Setters.Add(new Setter(UIElement.OpacityProperty, 0.78, "Bd"));
		Trigger trigger3 = new Trigger
		{
			Property = UIElement.IsEnabledProperty,
			Value = false
		};
		trigger3.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "Bd"));
		controlTemplate.Triggers.Add(trigger);
		controlTemplate.Triggers.Add(trigger2);
		controlTemplate.Triggers.Add(trigger3);
		return controlTemplate;
	}

	private Grid RowGrid()
	{
		Grid grid = new Grid();
		double[] widths = Widths;
		foreach (double value in widths)
		{
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(value, GridUnitType.Star)
			});
		}
		return grid;
	}

	private void FitColumns(double width)
	{
		bool[] array = PartitionLayoutMath.VisibleColumns(width);
		if (array.SequenceEqual(_colShown))
		{
			return;
		}
		_colShown = array;
		foreach (var tblRow in _tblRows)
		{
			ApplyColumns(tblRow.G, tblRow.Cells);
		}
	}

	private void ApplyColumns(Grid g, string[] cells)
	{
		for (int i = 0; i < Widths.Length && i < g.ColumnDefinitions.Count; i++)
		{
			g.ColumnDefinitions[i].Width = (_colShown[i] ? new GridLength(Widths[i], GridUnitType.Star) : new GridLength(0.0));
		}
		foreach (UIElement child in g.Children)
		{
			if (Grid.GetColumnSpan(child) == 1)
			{
				int column = Grid.GetColumn(child);
				if (column >= 0 && column < _colShown.Length)
				{
					child.Visibility = ((!_colShown[column]) ? Visibility.Collapsed : Visibility.Visible);
				}
			}
		}
		if (cells == null)
		{
			return;
		}
		List<string> list = new List<string>();
		for (int j = 0; j < cells.Length && j < _colShown.Length; j++)
		{
			if (!_colShown[j] && !string.IsNullOrEmpty(cells[j]))
			{
				list.Add(PartitionText.T(Heads[j]) + ": " + cells[j]);
			}
		}
		g.ToolTip = ((list.Count > 0) ? (cells[0] + "\n" + string.Join("\n", list)) : null);
	}

	private static TextBlock Cell(string t, int col, bool bold = false, string brush = "TextBrush")
	{
		TextBlock textBlock = new TextBlock();
		textBlock.Text = t;
		textBlock.FontSize = 12.5;
		textBlock.FontWeight = (bold ? FontWeights.SemiBold : FontWeights.Normal);
		textBlock.TextTrimming = TextTrimming.CharacterEllipsis;
		textBlock.Margin = new Thickness(8.0, 7.0, 8.0, 7.0);
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		textBlock.HorizontalAlignment = ((col >= 1 && col <= 3) ? HorizontalAlignment.Right : HorizontalAlignment.Left);
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, brush);
		Grid.SetColumn(textBlock, col);
		return textBlock;
	}

	private static UIElement FsBadge(PartInfo p, int col)
	{
		string text = ((p.Kind == PartKind.Unallocated) ? "" : (p.FileSystem ?? "").Trim());
		string text2;
		if (p.Kind == PartKind.Unallocated)
		{
			text2 = "—";
		}
		else
		{
			text2 = ((text.Length == 0) ? "RAW" : text.ToUpperInvariant());
		}
		Color color;
		if (text2 == "NTFS")
		{
			color = Color.FromRgb(37, 99, 235);
		}
		else
		{
			color = (text2.StartsWith("FAT", StringComparison.Ordinal) ? Color.FromRgb(13, 148, 136) : (text2 switch
			{
				"RAW" => Color.FromRgb(234, 88, 12), 
				"REFS" => Color.FromRgb(124, 58, 237), 
				"EXFAT" => Color.FromRgb(8, 145, 178), 
				_ => Color.FromRgb(100, 116, 139), 
			}));
		}
		if (text2 == "—")
		{
			TextBlock textBlock = new TextBlock();
			textBlock.Text = "—";
			textBlock.Margin = new Thickness(8.0, 7.0, 8.0, 7.0);
			textBlock.VerticalAlignment = VerticalAlignment.Center;
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextDisabledBrush");
			Grid.SetColumn(textBlock, col);
			return textBlock;
		}
		Border border = new Border
		{
			CornerRadius = new CornerRadius(5.0),
			Padding = new Thickness(7.0, 1.0, 7.0, 2.0),
			Margin = new Thickness(8.0, 6.0, 4.0, 6.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Center,
			Background = new SolidColorBrush(Color.FromArgb(34, color.R, color.G, color.B)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(102, color.R, color.G, color.B)),
			BorderThickness = new Thickness(1.0),
			Child = new TextBlock
			{
				Text = text2,
				FontSize = 11.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = new SolidColorBrush(color),
				TextTrimming = TextTrimming.CharacterEllipsis
			},
			ToolTip = ((text2 == "RAW") ? "RAW - Windows không đọc được hệ thống tệp" : text2)
		};
		Grid.SetColumn(border, col);
		return border;
	}

	private static UIElement KindChip(PartInfo p, string full, int col)
	{
		string vi;
		Color color;
		switch (p.Kind)
		{
		case PartKind.Os:
			vi = "Hệ điều hành";
			color = Color.FromRgb(29, 78, 216);
			break;
		case PartKind.Data:
			vi = "Dữ liệu";
			color = Color.FromRgb(99, 102, 241);
			break;
		case PartKind.Recovery:
			vi = "Recovery";
			color = Color.FromRgb(217, 119, 6);
			break;
		case PartKind.Unallocated:
			vi = "Trống";
			color = Color.FromRgb(148, 163, 184);
			break;
		default:
			vi = "Hệ thống";
			color = Color.FromRgb(100, 116, 139);
			break;
		}
		Border border = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(8.0, 1.0, 8.0, 2.0),
			Margin = new Thickness(8.0, 6.0, 4.0, 6.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Center,
			Background = new SolidColorBrush(Color.FromArgb(30, color.R, color.G, color.B)),
			Child = new TextBlock
			{
				Text = PartitionText.T(vi),
				FontSize = 11.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = new SolidColorBrush(color),
				TextTrimming = TextTrimming.CharacterEllipsis
			},
			ToolTip = full
		};
		Grid.SetColumn(border, col);
		return border;
	}

	private UIElement ReadStatusUi()
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		bool flag = _vm.Disks.Count == 0;
		TextBlock textBlock = Muted(flag ? ("⚠ Chưa đọc được ổ đĩa nào." + ((_vm.LoadError.Length > 0) ? (" Lỗi: " + _vm.LoadError) : "")) : L("Đã đọc " + _vm.Disks.Count + " ổ · " + DiskPartitionManagerService.LastReadInfo + (DiskPartitionManagerService.CompatRead ? " (chế độ tương thích)" : ""), "Read " + _vm.Disks.Count + ((_vm.Disks.Count == 1) ? " drive · " : " drives · ") + DiskPartitionManagerService.LastReadInfo + (DiskPartitionManagerService.CompatRead ? " (compatibility mode)" : "")));
		textBlock.Margin = new Thickness(2.0, 4.0, 10.0, 0.0);
		if (flag)
		{
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "ErrBrush");
		}
		wrapPanel.Children.Add(textBlock);
		Button button = new Button
		{
			Content = PartitionText.T(DiskPartitionManagerService.CompatRead ? "Đọc lại kiểu nhanh (IOCTL)" : "Thiếu ổ? Đọc lại chế độ tương thích"),
			Padding = new Thickness(10.0, 2.0, 10.0, 2.0),
			Cursor = Cursors.Hand,
			ToolTip = "Đọc danh sách ổ bằng PowerShell (Get-Disk / Get-Partition) như bản cũ - chậm hơn vài giây nhưng tương thích mọi driver ổ"
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			if (_vm.PendingOperations.Count <= 0 || Ask("Đọc lại sẽ hủy hàng đợi hiện tại. Tiếp tục?"))
			{
				DiskPartitionManagerService.CompatRead = !DiskPartitionManagerService.CompatRead;
				Start(force: true);
			}
		};
		wrapPanel.Children.Add(button);
		return wrapPanel;
	}

	private UIElement TableCard()
	{
		Border c = Card();
		StackPanel stackPanel = (StackPanel)c.Child;
		c.SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			FitColumns(e.NewSize.Width - c.Padding.Left - c.Padding.Right - 2.0);
		};
		stackPanel.Children.Add(ReadStatusUi());
		Grid grid = RowGrid();
		grid.SetResourceReference(Panel.BackgroundProperty, "Surface2Brush");
		for (int num = 0; num < Heads.Length; num++)
		{
			grid.Children.Add(Cell(PartitionText.T(Heads[num]), num, bold: true, "TextMutedBrush"));
		}
		ApplyColumns(grid, null);
		_tblRows.Add((grid, null));
		stackPanel.Children.Add(grid);
		foreach (DiskLayout simDisk in _vm.SimDisks)
		{
			Border border = new Border
			{
				CornerRadius = new CornerRadius(4.0),
				Margin = new Thickness(0.0, 8.0, 0.0, 2.0),
				Padding = new Thickness(6.0, 5.0, 6.0, 5.0)
			};
			border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
			TextBlock textBlock = new TextBlock();
			textBlock.Text = "\ud83d\udcbd  Ổ " + simDisk.Number + "  (" + simDisk.Model + ", " + simDisk.Style + ", " + UiSize(simDisk.Size) + ")" + ((simDisk.Unsupported.Length > 0) ? "   - không hỗ trợ chia" : "");
			textBlock.FontWeight = FontWeights.Bold;
			textBlock.FontSize = 12.5;
			TextBlock textBlock2 = textBlock;
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			border.Child = textBlock2;
			HookDisk(border, simDisk);
			stackPanel.Children.Add(border);
			foreach (PartInfo part in simDisk.Parts)
			{
				Grid grid2 = RowGrid();
				grid2.MinHeight = 40.0;
				Border border2 = new Border
				{
					Height = 1.0,
					VerticalAlignment = VerticalAlignment.Bottom,
					Opacity = 0.6
				};
				border2.SetResourceReference(Border.BackgroundProperty, "LineBrush");
				Grid.SetColumnSpan(border2, Widths.Length);
				grid2.Children.Add(border2);
				bool flag = IsSel(part);
				Border bg = new Border
				{
					CornerRadius = new CornerRadius(6.0),
					Margin = new Thickness(0.0, 1.0, 0.0, 1.0)
				};
				bool isSel = flag;
				Action<bool> action = (bool on) =>
				{
					isSel = on;
					if (on)
					{
						bg.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
						bg.BorderThickness = new Thickness(1.0);
						bg.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
					}
					else
					{
						bg.ClearValue(Border.BackgroundProperty);
						bg.Background = Brushes.Transparent;
						bg.BorderThickness = new Thickness(0.0);
					}
				};
				action(flag);
				_selVisuals.Add((part, action));
				grid2.MouseEnter += (object s, MouseEventArgs e) =>
				{
					if (!isSel)
					{
						bg.Background = new SolidColorBrush(Color.FromArgb(20, 64, 112, 160));
					}
				};
				grid2.MouseLeave += (object s, MouseEventArgs e) =>
				{
					if (!isSel)
					{
						bg.Background = Brushes.Transparent;
					}
				};
				Grid.SetColumnSpan(bg, Widths.Length);
				grid2.Children.Add(bg);
				string[] array = new string[7]
				{
					(part.IsProtected ? "\ud83d\udd12 " : "") + PartitionLabels.Name(part),
					UiSize(part.Size),
					(part.UsedBytes >= 0) ? UiSize(part.UsedBytes) : ((part.Kind == PartKind.Unallocated) ? "0 B" : "—"),
					(part.FreeBytes >= 0) ? UiSize(part.FreeBytes) : ((part.Kind == PartKind.Unallocated) ? UiSize(part.Size) : "—"),
					PartitionText.T(PartitionLabels.FileSystem(part)),
					PartitionText.T(PartitionLabels.Type(simDisk.Style, part)),
					PartitionText.T(PartitionLabels.Status(part))
				};
				for (int num2 = 0; num2 < array.Length; num2++)
				{
					switch (num2)
					{
					case 4:
						grid2.Children.Add(FsBadge(part, num2));
						continue;
					case 5:
						grid2.Children.Add(KindChip(part, array[num2], num2));
						continue;
					}
					TextBlock textBlock3 = Cell(array[num2], num2, (num2 == 0) & flag);
					if (num2 >= 1 && num2 <= 3)
					{
						textBlock3.FontFamily = new FontFamily("Cascadia Mono, Consolas");
						textBlock3.FontSize = 12.0;
					}
					textBlock3.ToolTip = ((array[num2].Length > 0) ? array[num2] : null);
					grid2.Children.Add(textBlock3);
				}
				ApplyColumns(grid2, array);
				_tblRows.Add((grid2, array));
				Hook(grid2, part);
				stackPanel.Children.Add(grid2);
			}
		}
		return c;
	}

	private DiskLayout SelDisk()
	{
		if (_selDisk >= 0)
		{
			return _vm.Disks.FirstOrDefault((DiskLayout x) => x.Number == _selDisk);
		}
		PartInfo p = _vm.Selected;
		if (p != null)
		{
			return _vm.Disks.FirstOrDefault((DiskLayout x) => x.Number == p.DiskNumber);
		}
		if (_vm.Disks.Count == 1)
		{
			return _vm.Disks[0];
		}
		Info("Hãy bấm chọn 1 ổ đĩa hoặc phân vùng cần thao tác.");
		return null;
	}

	private void ShowPartProps(PartInfo p)
	{
		new PropertiesDialog(Owner, "Thuộc tính " + p.Title, new List<(string, string)>
		{
			("Ổ / phân vùng số", p.DiskNumber + " / " + p.PartitionNumber),
			("Ký tự / tên", ((p.LetterText.Length > 0) ? p.LetterText : "(không có)") + " " + p.Label),
			("Hệ thống tệp", (p.FileSystem.Length > 0) ? p.FileSystem : "RAW / không rõ"),
			("Dung lượng", UiSize(p.Size) + "  (" + p.Size.ToString("N0") + " byte)"),
			("Đã dùng / còn trống", UiSize(p.UsedBytes) + " / " + UiSize(p.FreeBytes)),
			("Bắt đầu tại", (p.Offset / 1048576).ToString("N0") + " MB  (byte " + p.Offset.ToString("N0") + ")"),
			("Căn chỉnh 1 MB (4K)", (p.Offset % 1048576 == 0L) ? "Đạt" : "Chưa"),
			("Loại GPT", p.GptType),
			("Đường dẫn ổ", p.VolumePath),
			("Khởi động / hệ thống / ẩn", (p.IsBoot ? "Có" : "Không") + " / " + (p.IsSystem ? "Có" : "Không") + " / " + (p.IsHidden ? "Có" : "Không"))
		}).ShowDialog();
	}

	private void Select(PartInfo p)
	{
		_vm.Selected = p;
		_selDisk = -1;
		foreach (var selVisual in _selVisuals)
		{
			selVisual.Set(IsSel(selVisual.P));
		}
		if (_leftHost != null)
		{
			_leftHost.Content = LeftPanel();
		}
	}

	private void SelectDisk(DiskLayout d)
	{
		_vm.Selected = null;
		_selDisk = d.Number;
		foreach (var selVisual in _selVisuals)
		{
			selVisual.Set(obj: false);
		}
		if (_leftHost != null)
		{
			_leftHost.Content = LeftPanel();
		}
	}

	private bool IsSel(PartInfo p)
	{
		if (_vm.Selected != null && _vm.Selected.DiskNumber == p.DiskNumber)
		{
			return _vm.Selected.Offset == p.Offset;
		}
		return false;
	}

	private void Hook(FrameworkElement el, PartInfo p)
	{
		el.Cursor = Cursors.Hand;
		el.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			Select(p);
		};
		el.MouseRightButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			Select(p);
		};
		ContextMenu m = new ContextMenu();
		if (p.Kind == PartKind.Unallocated)
		{
			Add("Tạo phân vùng", DoCreate);
		}
		else
		{
			Add("Khôi phục dữ liệu...", DoDataRecovery);
			Add("Định dạng", () =>
			{
				DoDestroy(format: true);
			});
			Add("Xóa", () =>
			{
				DoDestroy(format: false);
			});
			Add("Di chuyển / Đổi kích thước", () =>
			{
				DoResize(split: false);
			});
			Add("Mở rộng", DoExtendWizard);
			Add("Gộp", DoMerge);
			Add("Chia", () =>
			{
				DoResize(split: true);
			});
			Add("Sao chép", DoCopy);
			Add("Đặt tên", DoLabel);
			Add("Căn chỉnh", DoAlignPart);
			Add("Kiểm tra hệ thống tệp", DoChkdsk);
			if (p.Letter != '\0')
			{
				Add("Mở trong File Explorer", () =>
				{
					try
					{
						ShellLaunch.OpenFolder(p.Letter + ":\\");
					}
					catch (Exception ex)
					{
						Diag.Silent("DiskPartitionView.Catch", ex);
					}
				});
			}
			if (p.FileSystem == "FAT32" || p.FileSystem == "FAT")
			{
				Add("Chuyển FAT sang NTFS", DoToNtfs);
			}
			if (p.FileSystem == "NTFS" && p.Letter != '\0')
			{
				Add("Đổi cỡ cluster (giữ dữ liệu)", () =>
				{
					DoKeepFormat(toFat: false);
				});
			}
			if (p.FileSystem == "NTFS" && p.Letter != '\0' && p.Size <= 34359738368L)
			{
				Add("Chuyển NTFS sang FAT32 (giữ dữ liệu)", () =>
				{
					DoKeepFormat(toFat: true);
				});
			}
			Add("Đổi số serial", DoSerial);
			Add("Đổi mã loại phân vùng", DoTypeId);
			Add(p.IsHidden ? "Hiện phân vùng" : "Ẩn phân vùng", DoHide);
			if (_vm.SimDisk(p.DiskNumber)?.Style == "MBR")
			{
				Add(p.IsActive ? "Bỏ Active" : "Đặt Active", DoActive);
			}
			if (_vm.SimDisk(p.DiskNumber)?.Style == "MBR")
			{
				Add(p.IsLogical ? "Đặt thành phân vùng Chính" : "Đặt thành phân vùng Logic", DoMbrKind);
			}
			Add("Kiểm tra bề mặt", () =>
			{
				DiskLayout diskLayout = _vm.Disks.FirstOrDefault((DiskLayout x) => x.Number == p.DiskNumber);
				if (diskLayout != null)
				{
					new SurfaceTestWindow(Owner, diskLayout).Show();
				}
			});
			Add("Xóa sạch phân vùng", DoWipePart);
			Add("Đổi ký tự ổ", DoLetter);
			if (p.Kind == PartKind.Data && (p.FileSystem.Length == 0 || p.FileSystem.Equals("RAW", StringComparison.OrdinalIgnoreCase)))
			{
				Add("Sửa phân vùng RAW...", () =>
				{
					FixRaw(_vm.SimDisk(p.DiskNumber));
				});
			}
			Add("Thuộc tính", () =>
			{
				ShowPartProps(p);
			});
		}
		el.ContextMenu = m;
		void Add(string t, Action a)
		{
			MenuItem menuItem = new MenuItem
			{
				Header = PartitionText.T(t)
			};
			menuItem.Click += (object s, RoutedEventArgs e) =>
			{
				Select(p);
				a();
			};
			m.Items.Add(menuItem);
		}
	}

	private void HookDisk(FrameworkElement el, DiskLayout d)
	{
		el.Cursor = Cursors.Hand;
		el.MouseLeftButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			SelectDisk(d);
		};
		el.MouseRightButtonDown += (object s, MouseButtonEventArgs e) =>
		{
			SelectDisk(d);
		};
		ContextMenu m = new ContextMenu();
		Add("Kiểm tra căn chỉnh tất cả phân vùng", CheckAlign);
		Add("Xóa tất cả phân vùng", () =>
		{
			DiskOp(d, OpKind.DeleteAll);
		});
		Add("Kiểm tra bề mặt ổ (tìm sector lỗi)", () =>
		{
			new SurfaceTestWindow(Owner, _vm.Disks.FirstOrDefault((DiskLayout x) => x.Number == d.Number) ?? d).Show();
		});
		m.Items.Add(new Separator());
		Add("Quản lý thư mục & Khôi phục dữ liệu...", DoDataRecovery);
		Add("Khôi phục phân vùng...", DoScanLost);
		Add("Sửa ổ RAW...", () =>
		{
			FixRaw(d);
		});
		m.Items.Add(new Separator());
		Add("Xóa sạch ổ (Wipe)", () =>
		{
			DiskOp(d, OpKind.WipeDisk);
		});
		if (d.Style == "RAW")
		{
			Add("Khởi tạo ổ (GPT)", () =>
			{
				DiskOp(d, OpKind.InitDisk);
			});
		}
		else
		{
			Add((d.Style == "GPT") ? "Chuyển ổ GPT sang MBR" : "Chuyển ổ MBR sang GPT", () =>
			{
				DiskOp(d, OpKind.ConvertStyle);
			});
		}
		m.Items.Add(new Separator());
		Add("Thuộc tính", () =>
		{
			DiskProps(d);
		});
		el.ContextMenu = m;
		void Add(string t, Action a)
		{
			MenuItem menuItem = new MenuItem
			{
				Header = PartitionText.T(t)
			};
			menuItem.Click += (object s, RoutedEventArgs e) =>
			{
				a();
			};
			m.Items.Add(menuItem);
		}
	}

	private void DiskOp(DiskLayout d, OpKind kind)
	{
		DiskLayout diskLayout = _vm.Disks.FirstOrDefault((DiskLayout x) => x.Number == d.Number) ?? d;
		bool flag = diskLayout.IsBoot || diskLayout.IsSystem || diskLayout.Parts.Any((PartInfo p) => p.Kind == PartKind.Os || p.IsBoot);
		if (_vm.PendingOperations.Any((PartitionOperation o) => o.DiskNumber == d.Number))
		{
			Info("Ổ này đang có thao tác chờ - hãy Áp dụng hoặc Hủy trước.");
			return;
		}
		if ((kind != OpKind.InitDisk) & flag)
		{
			Info("Đây là ổ đang chạy Windows - không thể " + ((kind == OpKind.ConvertStyle) ? "chuyển kiểu ổ" : "xóa") + " khi Windows đang chạy trên nó.");
			return;
		}
		if (diskLayout.Unsupported.Length > 0)
		{
			Info(diskLayout.Unsupported);
			return;
		}
		PartitionOperation partitionOperation = new PartitionOperation
		{
			Kind = kind,
			DiskNumber = d.Number
		};
		_ = "XOA O " + d.Number;
		switch (kind)
		{
		case OpKind.DeleteAll:
			if (!Ask("Xóa TOÀN BỘ phân vùng trên ổ " + d.Number + " (" + d.Model + ", " + PartFmt.Size(d.Size) + ")?\nDữ liệu sẽ mất khi Áp dụng."))
			{
				return;
			}
			partitionOperation.Description = L($"XÓA TẤT CẢ phân vùng ổ {d.Number} - KHÔNG hoàn tác được", $"DELETE ALL partitions on disk {d.Number} - CANNOT be undone");
			break;
		case OpKind.WipeDisk:
		{
			WipeDialog wipeDialog = new WipeDialog(Owner, "ổ " + d.Number, d.Size);
			if (wipeDialog.ShowDialog() != true)
			{
				return;
			}
			partitionOperation.Value = wipeDialog.Method.ToString();
			string value = WipeEngine.Name(Enum.TryParse<WipeMethod>(partitionOperation.Value, out var result) ? result : WipeMethod.Zero);
			partitionOperation.Description = L($"XÓA SẠCH toàn bộ ổ {d.Number} - {value} - KHÔNG hoàn tác được", $"WIPE entire disk {d.Number} - {value} - CANNOT be undone");
			break;
		}
		case OpKind.ConvertStyle:
			if (diskLayout.Parts.Any((PartInfo p) => p.Kind != PartKind.Unallocated))
			{
				DoConvertKeep(diskLayout);
				return;
			}
			partitionOperation.FileSystem = ((diskLayout.Style == "GPT") ? "MBR" : "GPT");
			partitionOperation.Description = L($"Chuyển ổ {d.Number} {diskLayout.Style} → {partitionOperation.FileSystem} (ổ trống)", $"Convert disk {d.Number} {diskLayout.Style} → {partitionOperation.FileSystem} (empty disk)");
			break;
		case OpKind.InitDisk:
		{
			ref string fileSystem = ref partitionOperation.FileSystem;
			string text;
			if (diskLayout.Size > 2199023255552L)
			{
				text = "GPT";
			}
			else
			{
				text = (Ask("Khởi tạo ổ " + d.Number + " kiểu GPT (khuyên dùng, máy mới / UEFI)?\nChọn Không để dùng MBR (máy rất cũ).") ? "GPT" : "MBR");
			}
			fileSystem = text;
			partitionOperation.Description = L($"Khởi tạo ổ {d.Number} ({partitionOperation.FileSystem})", $"Initialize disk {d.Number} ({partitionOperation.FileSystem})");
			break;
		}
		}
		_vm.Add(partitionOperation);
		Build();
	}

	private void DoExtendWizard()
	{
		PartInfo selected = _vm.Selected;
		if (!Guard(selected, allowUnalloc: false))
		{
			return;
		}
		if (selected.Kind != PartKind.Os && selected.Kind != PartKind.Data)
		{
			Info("Hãy chọn ổ Windows hoặc ổ dữ liệu cần mở rộng.");
			return;
		}
		ExtendDialog extendDialog = new ExtendDialog(Owner, _vm.SimDisk(selected.DiskNumber), selected);
		if (extendDialog.ShowDialog() == true && extendDialog.Result != null && extendDialog.Result.Feasible)
		{
			_vm.AddPlan(extendDialog.Result.Ops);
			Build();
		}
	}

	private void DoMerge()
	{
		PartInfo selected = _vm.Selected;
		if (!Guard(selected, allowUnalloc: false))
		{
			return;
		}
		if (selected.Kind != PartKind.Os && selected.Kind != PartKind.Data)
		{
			Info("Chọn phân vùng sẽ được mở rộng (NTFS).");
			return;
		}
		MergeDialog mergeDialog = new MergeDialog(Owner, _vm.SimDisk(selected.DiskNumber), selected);
		if (mergeDialog.ShowDialog() == true && mergeDialog.Result != null)
		{
			_vm.Add(mergeDialog.Result);
			Build();
		}
	}

	private async void DoTableCheck()
	{
		DiskLayout d = SelDisk();
		if (d == null)
		{
			return;
		}
		Mouse.OverrideCursor = Cursors.Wait;
		List<TableFinding> source;
		try
		{
			source = await Task.Run(() => PartitionTableDiagnostics.Check(d));
		}
		catch (Exception ex)
		{
			Info(L("Không kiểm tra được: ", "Could not check: ") + Diag.UserReason(ex));
			return;
		}
		finally
		{
			Mouse.OverrideCursor = null;
		}
		new PropertiesDialog(Owner, "Kiểm tra bảng phân vùng - Ổ " + d.Number + " (chỉ đọc)", source.Select((TableFinding x) => (x.Error ? "✖ Lỗi" : "✔ Ổn", x.Text + ((x.Evidence.Length > 0) ? ("  [" + x.Evidence + "]") : "")))).ShowDialog();
	}

	private void DoCopy()
	{
		PartInfo selected = _vm.Selected;
		if (!Guard(selected, allowUnalloc: false))
		{
			return;
		}
		if (selected.Kind != PartKind.Data || selected.PartitionNumber <= 0 || selected.Letter == '\0')
		{
			Info("Chọn 1 phân vùng DỮ LIỆU có ký tự ổ (không chép được ổ Windows đang chạy).");
			return;
		}
		CopyDialog copyDialog = new CopyDialog(Owner, _vm.SimDisks, selected, _vm.FreeLetters());
		if (copyDialog.ShowDialog() == true && copyDialog.Result != null)
		{
			List<string> list = OperationPlanner.Validate(_vm.Disks, _vm.PendingOperations.Concat(new PartitionOperation[1] { copyDialog.Result }).ToList());
			if (list.Count > 0)
			{
				Info(string.Join("\n", list));
				return;
			}
			_vm.Add(copyDialog.Result);
			Build();
		}
	}

	private void DoScanLost()
	{
		DiskLayout d = SelDisk();
		if (d != null)
		{
			DiskLayout disk = _vm.Disks.FirstOrDefault((DiskLayout x) => x.Number == d.Number) ?? d;
			LostPartitionDialog lostPartitionDialog = new LostPartitionDialog(Owner, disk);
			lostPartitionDialog.ShowDialog();
			if (lostPartitionDialog.Changed)
			{
				Start(force: true);
			}
		}
	}

	private void RecoveryInfo()
	{
		Info("Khôi phục dữ liệu / phân vùng đã xóa - làm theo thứ tự:\n\n1) NGỪNG ghi vào ổ đó ngay (không cài phần mềm, không chép thêm tệp vào ổ).\n2) Mất phân vùng: dùng \"Khôi phục phân vùng\" (quét vùng trống / toàn ổ, từng sector, bảng GPT dự phòng).\n3) Mất tệp hoặc ổ bị RAW / định dạng nhầm: dùng \"Cứu dữ liệu & Thư mục\" ($MFT NTFS, FAT32 / exFAT đã xóa, quét sâu chữ ký) và LƯU sang ổ vật lý KHÁC.\n\nCông cụ ngoài uy tín: TestDisk / PhotoRec (cgsecurity.org), Windows File Recovery (Microsoft Store).\nBản sao lưu bảng phân vùng CA05 tạo trước mỗi lần chia ổ: " + DiskPartitionBackup.Dir + " (gửi kèm cho kỹ thuật viên).");
	}

	private void FixRaw(DiskLayout d)
	{
		DiskLayout diskLayout = _vm.Disks.FirstOrDefault((DiskLayout x) => x.Number == d.Number) ?? d;
		if (diskLayout.Style == "RAW")
		{
			if (Ask("Ổ " + d.Number + " chưa khởi tạo (RAW) - ổ mới hoặc đã bị xóa bảng phân vùng.\nKhởi tạo ổ để dùng được?\n\nNếu đây là ổ CŨ có dữ liệu bị mất bảng phân vùng: chọn Không và dùng công cụ khôi phục phân vùng trước."))
			{
				DiskOp(d, OpKind.InitDisk);
			}
			return;
		}
		List<PartInfo> list = diskLayout.Parts.Where((PartInfo p) => p.Kind == PartKind.Data && (p.FileSystem.Length == 0 || p.FileSystem.Equals("RAW", StringComparison.OrdinalIgnoreCase))).ToList();
		if (list.Count == 0)
		{
			Info("Ổ " + d.Number + " không có phân vùng RAW - mọi phân vùng đều đọc được.");
			return;
		}
		PartInfo partInfo = list[0];
		string text = ((partInfo.Letter != '\0') ? (partInfo.Letter + ":") : ("phân vùng " + partInfo.PartitionNumber));
		switch (PMsg.YesNoCancel(Owner, "Phát hiện " + list.Count + " phân vùng RAW (Windows không đọc được hệ thống tệp), VD " + text + " · " + PartFmt.Size(partInfo.Size) + ".\n\nCó  = thử sửa nhẹ bằng chkdsk /f (không xóa dữ liệu; nhiều trường hợp RAW do lỗi nhẹ sẽ đọc lại được).\nKhông = hướng dẫn cứu dữ liệu rồi định dạng lại (định dạng sẽ XÓA dữ liệu - chỉ làm sau khi đã cứu).", "Sửa ổ RAW"))
		{
		case MessageBoxResult.Yes:
			if (partInfo.Letter == '\0')
			{
				Info("Phân vùng chưa có ký tự ổ - hãy \"Đổi ký tự ổ\" trước rồi chạy lại.");
				break;
			}
			try
			{
				Process.Start(new ProcessStartInfo("cmd.exe", "/k chkdsk " + partInfo.Letter + ": /f & echo. & echo Neu bao 'CHKDSK is not available for RAW drives': can cuu du lieu truoc roi dinh dang lai.")
				{
					UseShellExecute = true
				});
				break;
			}
			catch (Exception ex)
			{
				Info(ex.Message);
				break;
			}
		case MessageBoxResult.No:
			RecoveryInfo();
			if (Ask("Đã cứu xong dữ liệu (hoặc không cần) và muốn ĐỊNH DẠNG LẠI " + text + " để dùng tiếp?"))
			{
				_vm.Selected = partInfo;
				DoDestroy(format: true);
			}
			break;
		}
	}

	private void DiskProps(DiskLayout d)
	{
		DiskLayout diskLayout = _vm.Disks.FirstOrDefault((DiskLayout x) => x.Number == d.Number) ?? d;
		DiskDriveInfo diskDriveInfo = null;
		try
		{
			diskDriveInfo = Collector.DiskDrives?.FirstOrDefault((DiskDriveInfo x) => x.Index == d.Number);
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionView.Catch", ex);
		}
		List<(string, string)> list = new List<(string, string)>
		{
			("Ổ số", diskLayout.Number.ToString()),
			("Tên / model", diskLayout.Model),
			("Dung lượng", UiSize(diskLayout.Size) + "  (" + diskLayout.Size.ToString("N0") + " byte)"),
			("Kiểu bảng phân vùng", diskLayout.Style),
			("Giao tiếp (bus)", diskLayout.BusType),
			("Cỡ sector logic", diskLayout.SectorSize + " byte"),
			("Nhận dạng ổ", DiskFingerprint.Parse(diskLayout.UniqueId).Describe()),
			("Ổ khởi động / hệ thống", (diskLayout.IsBoot ? "Có" : "Không") + " / " + (diskLayout.IsSystem ? "Có" : "Không")),
			("Chỉ đọc / offline", (diskLayout.IsReadOnly ? "Có" : "Không") + " / " + (diskLayout.IsOffline ? "Có" : "Không")),
			("Số phân vùng", Enumerable.Count(diskLayout.Parts, (PartInfo p) => p.Kind != PartKind.Unallocated).ToString()),
			("Vùng chưa phân vùng", UiSize(diskLayout.Parts.Where((PartInfo p) => p.Kind == PartKind.Unallocated).Sum((PartInfo p) => p.Size)))
		};
		if (diskDriveInfo != null)
		{
			if (diskDriveInfo.HealthPercent.HasValue)
			{
				list.Add(("Sức khỏe", diskDriveInfo.HealthPercent.Value.ToString("0") + " %"));
			}
			if (diskDriveInfo.TemperatureC.HasValue)
			{
				list.Add(("Nhiệt độ", diskDriveInfo.TemperatureC.Value.ToString("0") + " °C"));
			}
			if (diskDriveInfo.PowerOnHours.HasValue)
			{
				list.Add(("Số giờ đã chạy", diskDriveInfo.PowerOnHours.Value.ToString("N0") + " giờ"));
			}
		}
		if (diskLayout.Unsupported.Length > 0)
		{
			list.Add(("Hỗ trợ chia ổ", "Không - " + diskLayout.Unsupported));
		}
		new PropertiesDialog(Owner, "Thuộc tính ổ " + d.Number, list).ShowDialog();
	}

	private UIElement MapCard()
	{
		Border border = Card();
		border.CornerRadius = new CornerRadius(8.0);
		border.Padding = new Thickness(12.0, 10.0, 12.0, 10.0);
		StackPanel stackPanel = (StackPanel)border.Child;
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(2.0, 0.0, 2.0, 6.0)
		};
		TextBlock textBlock = Muted(PartitionText.T("Kích thước hiển thị tượng trưng kiểu MiniTool để mọi phân vùng nhỏ đều rõ chữ · Bấm chọn hoặc chuột phải để thao tác"));
		textBlock.FontSize = 11.0;
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		textBlock.TextTrimming = TextTrimming.CharacterEllipsis;
		textBlock.TextAlignment = TextAlignment.Right;
		textBlock.Margin = new Thickness(12.0, 0.0, 0.0, 0.0);
		textBlock.ToolTip = textBlock.Text;
		TextBlock textBlock2 = new TextBlock
		{
			Text = "\ud83d\uddfa  " + PartitionText.T("SƠ ĐỒ PHÂN VÙNG Ổ CỨNG (TRỰC QUAN)"),
			FontSize = 11.5,
			FontWeight = FontWeights.Bold,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
		DockPanel.SetDock(textBlock2, Dock.Left);
		dockPanel.Children.Add(textBlock2);
		dockPanel.Children.Add(textBlock);
		stackPanel.Children.Add(dockPanel);
		foreach (DiskLayout simDisk in _vm.SimDisks)
		{
			bool flag = _selDisk == simDisk.Number;
			Grid grid = new Grid
			{
				Margin = new Thickness(0.0, 3.0, 0.0, 8.0)
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(146.0)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			Border border2 = new Border();
			border2.CornerRadius = new CornerRadius(8.0);
			border2.Padding = new Thickness(10.0, 7.0, 10.0, 7.0);
			border2.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
			border2.BorderThickness = new Thickness((!flag) ? 1 : 2);
			border2.Cursor = Cursors.Hand;
			border2.ToolTip = "Ổ " + simDisk.Number + " · " + simDisk.Model + "\nKiểu: " + simDisk.Style + " · " + UiSize(simDisk.Size) + "\n(Bấm chọn hoặc chuột phải để mở menu thao tác cả ổ)";
			Border border3 = border2;
			border3.SetResourceReference(Border.BackgroundProperty, flag ? "AccentSoftBrush" : "Surface2Brush");
			border3.SetResourceReference(Border.BorderBrushProperty, flag ? "AccentBrush" : "LineStrongBrush");
			StackPanel stackPanel2 = new StackPanel
			{
				VerticalAlignment = VerticalAlignment.Center
			};
			TextBlock textBlock3 = new TextBlock();
			textBlock3.Text = "\ud83d\udcbd Ổ " + simDisk.Number + " (" + simDisk.Style + ")";
			textBlock3.FontSize = 12.0;
			textBlock3.FontWeight = FontWeights.Bold;
			textBlock3.TextTrimming = TextTrimming.CharacterEllipsis;
			TextBlock textBlock4 = textBlock3;
			textBlock4.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			stackPanel2.Children.Add(textBlock4);
			TextBlock textBlock5 = new TextBlock
			{
				Text = simDisk.Model,
				FontSize = 10.5,
				Margin = new Thickness(0.0, 1.0, 0.0, 1.0),
				TextTrimming = TextTrimming.CharacterEllipsis
			};
			textBlock5.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			stackPanel2.Children.Add(textBlock5);
			TextBlock textBlock6 = new TextBlock
			{
				Text = UiSize(simDisk.Size),
				FontSize = 11.5,
				FontWeight = FontWeights.SemiBold,
				FontFamily = new FontFamily("Cascadia Mono, Consolas")
			};
			textBlock6.SetResourceReference(TextBlock.ForegroundProperty, "AccentDarkBrush");
			stackPanel2.Children.Add(textBlock6);
			border3.Child = stackPanel2;
			HookDisk(border3, simDisk);
			Grid.SetColumn(border3, 0);
			grid.Children.Add(border3);
			List<PartInfo> list = simDisk.Parts.Where((PartInfo partInfo2) => partInfo2.Size > 0).ToList();
			WeightedRow weightedRow = new WeightedRow
			{
				MinItem = 110.0
			};
			for (int num = 0; num < list.Count; num++)
			{
				PartInfo partInfo = list[num];
				double x = Math.Max(1.0, (double)partInfo.Size / 1048576.0);
				double v = Math.Max(1.35, Math.Pow(x, 0.135));
				UIElement uIElement = MapSegment(partInfo, num == list.Count - 1);
				WeightedRow.SetWeight(uIElement, v);
				weightedRow.Children.Add(uIElement);
			}
			Grid.SetColumn(weightedRow, 1);
			grid.Children.Add(weightedRow);
			stackPanel.Children.Add(grid);
		}
		if (_showLegend)
		{
			WrapPanel wrapPanel = new WrapPanel
			{
				Margin = new Thickness(2.0, 2.0, 0.0, 0.0)
			};
			(Color, string)[] array = new (Color, string)[6]
			{
				(KindColor(PartKind.Os), "Windows"),
				(KindColor(PartKind.Data), "Dữ liệu"),
				(KindColor(PartKind.Esp), "Hệ thống (EFI/MSR)"),
				(KindColor(PartKind.Recovery), "Recovery"),
				(Color.FromRgb(148, 163, 184), "Chưa phân vùng"),
				(Color.FromRgb(245, 158, 11), "Đang chờ áp dụng (viền nét đứt)")
			};
			for (int num2 = 0; num2 < array.Length; num2++)
			{
				var (color, vi) = array[num2];
				wrapPanel.Children.Add(new Border
				{
					Width = 11.0,
					Height = 11.0,
					CornerRadius = new CornerRadius(3.0),
					Background = new SolidColorBrush(color),
					Margin = new Thickness(0.0, 0.0, 5.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center
				});
				TextBlock textBlock7 = Muted(PartitionText.T(vi));
				textBlock7.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
				textBlock7.FontSize = 11.0;
				wrapPanel.Children.Add(textBlock7);
			}
			stackPanel.Children.Add(wrapPanel);
		}
		return border;
	}

	private static Color KindColor(PartKind k)
	{
		return k switch
		{
			PartKind.Os => Color.FromRgb(2, 132, 199), 
			PartKind.Data => Color.FromRgb(79, 70, 229), 
			PartKind.Recovery => Color.FromRgb(217, 119, 6), 
			PartKind.Unallocated => Color.FromRgb(148, 163, 184), 
			_ => Color.FromRgb(13, 148, 136), 
		};
	}

	private static Color Lighten(Color c, double t)
	{
		return Color.FromRgb((byte)((double)(int)c.R + (double)(255 - c.R) * t), (byte)((double)(int)c.G + (double)(255 - c.G) * t), (byte)((double)(int)c.B + (double)(255 - c.B) * t));
	}

	private UIElement MapSegment(PartInfo p, bool last)
	{
		bool flag = p.Kind == PartKind.Unallocated;
		Color k = KindColor(p.Kind);
		double used;
		if (flag)
		{
			used = 0.0;
		}
		else
		{
			used = ((p.UsedBytes >= 0 && p.VolumeSize > 0) ? Math.Min(1.0, (double)p.UsedBytes / (double)p.VolumeSize) : 1.0);
		}
		Border box = new Border
		{
			CornerRadius = new CornerRadius(7.0),
			Padding = new Thickness(7.0, 5.0, 7.0, 5.0),
			Margin = new Thickness(0.0, 0.0, (!last) ? 4 : 0, 0.0),
			BorderThickness = new Thickness(1.5),
			Cursor = Cursors.Hand,
			SnapsToDevicePixels = true
		};
		box.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		box.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
		StackPanel stackPanel = new StackPanel();
		Grid grid = new Grid
		{
			Height = 12.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 5.0)
		};
		Border element = new Border
		{
			CornerRadius = new CornerRadius(3.0),
			Background = Brushes.White
		};
		grid.Children.Add(element);
		Brush background = ((!flag) ? ((Brush)new SolidColorBrush(Lighten(k, 0.72))) : ((Brush)new LinearGradientBrush
		{
			StartPoint = new Point(0.0, 0.0),
			EndPoint = new Point(6.0, 6.0),
			MappingMode = BrushMappingMode.Absolute,
			SpreadMethod = GradientSpreadMethod.Repeat,
			GradientStops = 
			{
				new GradientStop(Color.FromArgb(102, 148, 163, 184), 0.0),
				new GradientStop(Color.FromArgb(102, 148, 163, 184), 0.45),
				new GradientStop(Color.FromArgb(30, 148, 163, 184), 0.45),
				new GradientStop(Color.FromArgb(30, 148, 163, 184), 1.0)
			}
		}));
		grid.Children.Add(new Border
		{
			CornerRadius = new CornerRadius(3.0),
			Background = background
		});
		if (!flag)
		{
			Border fill = new Border
			{
				CornerRadius = new CornerRadius(3.0),
				HorizontalAlignment = HorizontalAlignment.Left,
				Background = new LinearGradientBrush(Lighten(k, 0.1), k, 0.0)
			};
			grid.SizeChanged += (object s, SizeChangedEventArgs e) =>
			{
				fill.Width = Math.Max(4.0, e.NewSize.Width * used);
			};
			grid.Children.Add(fill);
		}
		stackPanel.Children.Add(grid);
		string text = PartitionText.T(PartitionLabels.FileSystem(p));
		if (string.IsNullOrEmpty(text) || text == "—")
		{
			text = ((p.Kind == PartKind.Msr) ? "MSR" : PartitionText.T("Khác"));
		}
		string text2;
		if (flag)
		{
			text2 = PartitionText.T("(Chưa phân vùng)");
		}
		else
		{
			text2 = ((p.Letter != '\0') ? (p.Letter + ":" + (string.IsNullOrEmpty(p.Label) ? "" : p.Label) + " (" + text + ")") : ("(" + text + ")" + ((p.Kind == PartKind.Recovery) ? " Recovery" : ((p.Kind == PartKind.Esp) ? " EFI" : ""))));
		}
		TextBlock textBlock = new TextBlock
		{
			Text = text2,
			FontSize = 11.5,
			FontWeight = FontWeights.SemiBold,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel.Children.Add(textBlock);
		string text3 = UiSize(p.Size);
		if (!flag && p.UsedBytes >= 0 && p.VolumeSize > 0)
		{
			text3 = text3 + " (Đã dùng: " + Math.Round(used * 100.0) + "%)";
		}
		else if (flag)
		{
			text3 += " (Trống)";
		}
		TextBlock textBlock2 = new TextBlock
		{
			Text = text3,
			FontSize = 10.8,
			Margin = new Thickness(0.0, 1.0, 0.0, 0.0),
			FontFamily = new FontFamily("Cascadia Mono, Consolas"),
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock2);
		Grid grid2 = new Grid();
		grid2.Children.Add(stackPanel);
		if (p.Simulated)
		{
			grid2.Children.Add(new Rectangle
			{
				Stroke = new SolidColorBrush(Color.FromRgb(245, 158, 11)),
				StrokeThickness = 2.0,
				StrokeDashArray = new DoubleCollection { 3.0, 2.0 },
				RadiusX = 6.0,
				RadiusY = 6.0,
				IsHitTestVisible = false
			});
		}
		box.Child = grid2;
		bool selected = false;
		Action<bool> action = (bool on) =>
		{
			selected = on;
			if (on)
			{
				box.BorderBrush = new SolidColorBrush(k);
				box.BorderThickness = new Thickness(2.0);
				box.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
			}
			else
			{
				box.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
				box.BorderThickness = new Thickness(1.5);
				box.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
			}
		};
		action(IsSel(p));
		_selVisuals.Add((p, action));
		box.MouseEnter += (object s, MouseEventArgs e) =>
		{
			if (!selected)
			{
				box.BorderBrush = new SolidColorBrush(k);
			}
		};
		box.MouseLeave += (object s, MouseEventArgs e) =>
		{
			if (!selected)
			{
				box.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
			}
		};
		box.ToolTip = p.Title + "\nDung lượng: " + UiSize(p.Size) + (flag ? "" : ("\nHệ thống tệp: " + text + ((p.UsedBytes >= 0) ? (" · Đã dùng " + UiSize(p.UsedBytes) + " (" + Math.Round(used * 100.0) + "%)") : ""))) + (p.Simulated ? "\n⏳ Thay đổi đang chờ áp dụng" : "");
		Hook(box, p);
		return box;
	}

	private bool Ask(string q)
	{
		return PMsg.Ask(Owner, q);
	}

	private void Info(string t)
	{
		PMsg.Info(Owner, t);
	}

	private bool Guard(PartInfo p, bool allowUnalloc)
	{
		string text = _vm.CanEdit(p);
		if (text.Length > 0)
		{
			Info(text);
			return false;
		}
		if (!allowUnalloc && p.Kind == PartKind.Unallocated)
		{
			Info("Hãy chọn 1 phân vùng (không phải vùng trống).");
			return false;
		}
		return true;
	}

	private void DoResize(bool split)
	{
		PartInfo p = _vm.Selected;
		if (!Guard(p, allowUnalloc: false))
		{
			return;
		}
		DiskLayout diskLayout = _vm.SimDisk(p.DiskNumber);
		int num = diskLayout.Parts.FindIndex((PartInfo x) => x.Offset == p.Offset);
		long before = ((num > 0 && diskLayout.Parts[num - 1].Kind == PartKind.Unallocated) ? diskLayout.Parts[num - 1].Size : 0);
		long after = ((num >= 0 && num + 1 < diskLayout.Parts.Count && diskLayout.Parts[num + 1].Kind == PartKind.Unallocated) ? diskLayout.Parts[num + 1].Size : 0);
		int num2 = DiskPartitionViewModel.OpIndexOf(p);
		if (num2 >= 0)
		{
			if (split)
			{
				if (diskLayout != null && diskLayout.Style == "MBR" && Enumerable.Count(diskLayout.Parts, (PartInfo x) => x.Kind != PartKind.Unallocated) >= 4)
				{
					Info("Ổ MBR đã đủ 4 phân vùng chính - không chia thêm được.");
					return;
				}
				PartitionOperation partitionOperation = _vm.PendingOperations[num2].Clone();
				ResizeDialog resizeDialog = new ResizeDialog(Owner, p, before, after, split: true, _vm.FreeLetters(), () => Task.FromResult((0L, long.MaxValue)), diskLayout);
				if (resizeDialog.ShowDialog() == true && resizeDialog.Result != null)
				{
					long newSize = resizeDialog.Result.NewSize;
					long num3 = PartFmt.AlignUp(p.Offset + newSize);
					long num4 = PartFmt.AlignDown(p.End - num3);
					if (num4 < 16777216)
					{
						Info("Phần còn lại quá nhỏ để tạo phân vùng.");
						return;
					}
					partitionOperation.CreateSize = newSize;
					string text = ((partitionOperation.NewLetter != '\0') ? (partitionOperation.NewLetter + ": ") : "");
					string text2 = PartFmt.Size(newSize);
					partitionOperation.Description = ((partitionOperation.Kind == OpKind.Split) ? L("Chia - phân vùng mới " + text + text2, "Split - new partition " + text + text2) : L("Tạo " + text + text2, "Create " + text + text2));
					_vm.ReplaceAndAddPlan(num2, partitionOperation, new PartitionOperation[1]
					{
						new PartitionOperation
						{
							Kind = OpKind.Create,
							DiskNumber = p.DiskNumber,
							CreateOffset = num3,
							CreateSize = num4,
							NewLetter = resizeDialog.Result.NewLetter,
							Label = resizeDialog.Result.Label,
							FileSystem = "NTFS",
							Description = L("Tạo " + ((resizeDialog.Result.NewLetter != '\0') ? (resizeDialog.Result.NewLetter + ": ") : "") + PartFmt.Size(num4) + " (chia tiếp)", "Create " + ((resizeDialog.Result.NewLetter != '\0') ? (resizeDialog.Result.NewLetter + ": ") : "") + PartFmt.Size(num4) + " (further split)")
						}
					});
					Build();
				}
			}
			else
			{
				PartitionOperation partitionOperation2 = _vm.PendingOperations[num2].Clone();
				Func<Task<(long, long)>> limits = () => Task.FromResult((1073741824L, before + p.Size + after));
				ResizeDialog resizeDialog2 = new ResizeDialog(Owner, p, before, after, split: false, _vm.FreeLetters(), limits, diskLayout, movable: true)
				{
					VirtualPartition = true
				};
				if (resizeDialog2.ShowDialog() == true && resizeDialog2.Result != null)
				{
					partitionOperation2.CreateOffset = ((resizeDialog2.Result.CreateOffset > 0) ? resizeDialog2.Result.CreateOffset : partitionOperation2.CreateOffset);
					partitionOperation2.CreateSize = resizeDialog2.Result.NewSize;
					string text3 = ((partitionOperation2.NewLetter != '\0') ? (partitionOperation2.NewLetter + ": ") : "");
					string text4 = PartFmt.Size(partitionOperation2.CreateSize);
					partitionOperation2.Description = ((partitionOperation2.Kind == OpKind.Split) ? L("Chia " + text3 + text4, "Split " + text3 + text4) : L("Tạo ổ " + text3 + text4, "Create drive " + text3 + text4));
					_vm.Replace(num2, partitionOperation2);
					Build();
				}
			}
			return;
		}
		bool flag = p.Kind == PartKind.Recovery;
		DiskLayout diskLayout2 = _vm.SimDisk(p.DiskNumber);
		if (split && diskLayout2 != null && diskLayout2.Style == "MBR" && Enumerable.Count(diskLayout2.Parts, (PartInfo x) => x.Kind != PartKind.Unallocated) >= 4)
		{
			Info("Ổ MBR đã đủ 4 phân vùng chính - không chia thêm được.");
			return;
		}
		if (flag & split)
		{
			Info("Không chia phân vùng Recovery. Dùng \"Di chuyển / Đổi kích thước\" để dời nó.");
			return;
		}
		if (p.Kind != PartKind.Os && p.Kind != PartKind.Data && !flag)
		{
			Info("Chỉ chia / đổi kích thước ổ Windows, ổ dữ liệu hoặc dời phân vùng Recovery.");
			return;
		}
		if (flag && !OperationPlanner.Movable(_vm.SimDisk(p.DiskNumber), p))
		{
			Info("Phân vùng Recovery trên ổ MBR không dời được (Windows RE tham chiếu theo vị trí). Có thể xóa nó nếu không cần Windows RE.");
			return;
		}
		if (p.FileSystem != "NTFS" && !flag)
		{
			Info("Windows chỉ thu nhỏ / mở rộng an toàn ổ NTFS. Ổ này là " + ((p.FileSystem.Length > 0) ? p.FileSystem : "không rõ định dạng") + ".");
			return;
		}
		PartInfo p2 = p;
		DiskLayout diskLayout3 = diskLayout;
		Func<Task<(long, long)>> limits2 = () => Task.FromResult((0L, long.MaxValue));
		bool movable = OperationPlanner.Movable(diskLayout3, p2);
		ResizeDialog resizeDialog3 = new ResizeDialog(Owner, p2, before, after, split, _vm.FreeLetters(), limits2, diskLayout3, movable);
		if (resizeDialog3.ShowDialog() == true && resizeDialog3.Result != null)
		{
			if (split)
			{
				_vm.Add(resizeDialog3.Result);
			}
			else
			{
				_vm.AddPlan(resizeDialog3.ResultOps);
			}
			Build();
		}
	}

	private void DoCreate()
	{
		PartInfo selected = _vm.Selected;
		if (selected == null || selected.Kind != PartKind.Unallocated)
		{
			Info("Hãy chọn một vùng \"Chưa phân vùng\" (kẻ sọc) trên bản đồ.");
			return;
		}
		DiskLayout diskLayout = _vm.SimDisk(selected.DiskNumber);
		if (diskLayout != null && diskLayout.Style == "RAW")
		{
			Info("Ổ chưa khởi tạo - chuột phải dòng \"\ud83d\udcbd Ổ " + diskLayout.Number + "\" → Khởi tạo ổ trước.");
			return;
		}
		if (diskLayout != null && diskLayout.Style == "MBR")
		{
			string text = OperationPlanner.MbrPlace(diskLayout, PartFmt.AlignUp(selected.Offset), PartFmt.AlignDown(selected.Size), null, out var logical, out var es, out var ee);
			if (text.Length > 0 && OperationPlanner.MbrPlace(diskLayout, PartFmt.AlignUp(selected.Offset), PartFmt.AlignDown(selected.Size), null, out logical, out ee, out es, out var _, 2).Length > 0)
			{
				Info(text);
				return;
			}
		}
		CreateDialog createDialog = new CreateDialog(Owner, selected, _vm.FreeLetters(), diskLayout);
		if (createDialog.ShowDialog() == true && createDialog.Result != null)
		{
			_vm.Add(createDialog.Result);
			Build();
		}
	}

	private void DoDestroy(bool format)
	{
		PartInfo selected = _vm.Selected;
		if (!format)
		{
			DoDelete(selected);
		}
		else
		{
			if (!Guard(selected, allowUnalloc: false))
			{
				return;
			}
			if (selected.Kind == PartKind.Os || selected.IsBoot || selected.IsSystem)
			{
				Info("Không thể định dạng ổ đang chạy Windows / phân vùng khởi động.");
				return;
			}
			if (selected.Kind == PartKind.Recovery)
			{
				Info("Không định dạng phân vùng Recovery.");
				return;
			}
			if (format && selected.Letter == '\0' && DiskPartitionViewModel.OpIndexOf(selected) < 0)
			{
				Info("Phân vùng chưa có ký tự ổ - hãy đổi ký tự trước khi định dạng.");
				return;
			}
			DestroyDialog destroyDialog = new DestroyDialog(Owner, selected, format);
			if (destroyDialog.ShowDialog() == true && destroyDialog.Result != null)
			{
				int num = DiskPartitionViewModel.OpIndexOf(selected);
				if (num >= 0)
				{
					PartitionOperation partitionOperation = _vm.PendingOperations[num].Clone();
					partitionOperation.Label = destroyDialog.Result.Label;
					partitionOperation.FileSystem = destroyDialog.Result.FileSystem;
					_vm.Replace(num, partitionOperation);
				}
				else
				{
					_vm.Add(destroyDialog.Result);
				}
				Build();
			}
		}
	}

	private void DoDelete(PartInfo p)
	{
		if (p == null)
		{
			Info("Hãy bấm chọn 1 phân vùng trên bản đồ.");
			return;
		}
		if (p.Kind == PartKind.Unallocated)
		{
			Info("Hãy chọn 1 phân vùng (không phải vùng trống).");
			return;
		}
		DiskLayout diskLayout = _vm.Disks.FirstOrDefault((DiskLayout x) => x.Number == p.DiskNumber);
		if (diskLayout != null && (diskLayout.IsReadOnly || diskLayout.IsOffline))
		{
			Info("Ổ đang chỉ đọc / offline.");
			return;
		}
		if (diskLayout != null && diskLayout.Unsupported.Length > 0)
		{
			Info(diskLayout.Unsupported);
			return;
		}
		if (p.PartitionNumber <= -1000)
		{
			if (PMsg.Ask(Owner, "Bỏ phân vùng mới " + p.Title + " (" + PartFmt.Size(p.Size) + ") khỏi hàng đợi?", "Xóa phân vùng", warning: true))
			{
				_vm.RemoveAt(-1000 - p.PartitionNumber);
				Build();
			}
			return;
		}
		if ((p.Kind == PartKind.Os && (p.Letter == '\0' || char.ToUpperInvariant(p.Letter) == char.ToUpperInvariant(DiskPartitionManagerService.SystemLetter()))) || (p.IsBoot && p.Letter != '\0' && char.ToUpperInvariant(p.Letter) == char.ToUpperInvariant(DiskPartitionManagerService.SystemLetter())))
		{
			Info("Ổ " + p.Title + " đang chạy Windows hiện tại - Windows không thể tự xóa ổ mình đang chạy.\nMuốn xóa: khởi động máy từ USB cài Windows / USB cứu hộ rồi xóa ở đó.");
			return;
		}
		PartitionOperation partitionOperation = new PartitionOperation
		{
			Kind = OpKind.Delete,
			DiskNumber = p.DiskNumber,
			PartitionNumber = p.PartitionNumber,
			OldLetter = p.Letter,
			SourceOffset = p.Offset,
			Description = L($"Xóa {p.Title} ({PartFmt.Size(p.Size)})", $"Delete {p.Title} ({PartFmt.Size(p.Size)})")
		};
		List<string> list = OperationPlanner.Validate(_vm.Disks, _vm.PendingOperations.Concat(new PartitionOperation[1] { partitionOperation }).ToList());
		if (list.Count > 0)
		{
			Info(L("Không xóa được " + p.Title + ":\n\n", "Cannot delete " + p.Title + ":\n\n") + string.Join("\n", list.Select(PartitionText.T)) + L("\n\nEFI / MSR là phân vùng khởi động - xóa sẽ làm Windows không khởi động được.", "\n\nEFI / MSR are boot partitions - deleting them would leave Windows unable to start."));
			return;
		}
		string text = p.Kind switch
		{
			PartKind.Esp => "⚠ Đây là phân vùng EFI (khởi động)" + (p.IsSystem ? " CỦA WINDOWS ĐANG CHẠY" : "") + ".\nXóa xong, Windows trên ổ này sẽ KHÔNG KHỞI ĐỘNG ĐƯỢC cho tới khi tạo lại EFI + sửa boot (bcdboot).", 
			PartKind.Msr => "⚠ Đây là phân vùng MSR (Microsoft dành riêng).\nThường xóa được an toàn, nhưng một số công cụ của Windows (chuyển ổ động, BitLocker) cần nó.", 
			PartKind.Recovery => "⚠ Đây là phân vùng Recovery (" + PartFmt.Size(p.Size) + ").\nXóa có thể làm mất Windows RE (môi trường khôi phục / Reset this PC).", 
			PartKind.OtherSystem => "⚠ Đây là phân vùng hệ thống / ẩn (OEM, khôi phục của hãng, hệ điều hành khác...).\nXóa có thể làm mất chức năng khôi phục máy hoặc làm hệ điều hành khác không khởi động được.", 
			_ => (p.IsSystem || p.IsBoot) ? "⚠ Đây là phân vùng KHỞI ĐỘNG / hệ thống của Windows.\nXóa xong máy có thể KHÔNG KHỞI ĐỘNG ĐƯỢC." : ((p.Kind == PartKind.Os) ? "⚠ Phân vùng này chứa 1 bản Windows khác (không phải bản đang chạy).\nXóa xong bản Windows đó mất vĩnh viễn." : "Dữ liệu trên phân vùng sẽ mất khi Áp dụng."), 
		};
		if (PMsg.Ask(Owner, "Xóa phân vùng " + p.Title + " (" + PartFmt.Size(p.Size) + ((p.FileSystem.Length > 0) ? (", " + p.FileSystem) : "") + ")?\n\n" + text + "\n\nCó = xóa (khi bấm Áp dụng)     Không = giữ nguyên", "Xóa phân vùng", warning: true))
		{
			_vm.Add(partitionOperation);
			Build();
		}
	}

	private void DoHide()
	{
		PartInfo selected = _vm.Selected;
		if (selected == null || selected.Kind == PartKind.Unallocated || selected.PartitionNumber <= 0)
		{
			Info("Hãy chọn 1 phân vùng đã có trên ổ (đã Áp dụng).");
			return;
		}
		DiskLayout diskLayout = _vm.SimDisk(selected.DiskNumber);
		if (diskLayout != null && (diskLayout.Unsupported.Length > 0 || diskLayout.IsReadOnly || diskLayout.IsOffline))
		{
			Info((diskLayout.Unsupported.Length > 0) ? diskLayout.Unsupported : "Ổ đang chỉ đọc / offline.");
			return;
		}
		if (selected.Kind == PartKind.Esp || selected.Kind == PartKind.Msr || selected.Kind == PartKind.Recovery)
		{
			Info("EFI / MSR / Recovery vốn đã ẩn - không cần đổi.");
			return;
		}
		bool flag = !selected.IsHidden;
		if (flag && (selected.Kind == PartKind.Os || selected.IsBoot || selected.IsSystem))
		{
			Info("Không ẩn ổ đang chạy Windows / phân vùng khởi động - máy sẽ không khởi động được.");
			return;
		}
		bool flag2 = diskLayout != null && diskLayout.Style == "MBR";
		if (flag2 && DiskPartitionManagerService.HiddenMbrType(selected.MbrType, flag) < 0)
		{
			Info("Loại phân vùng MBR 0x" + selected.MbrType.ToString("X2") + " không hỗ trợ ẩn / hiện.");
			return;
		}
		char c = '\0';
		if (!flag)
		{
			List<char> list = _vm.FreeLetters();
			c = ((list.Count > 0) ? list[0] : '\0');
		}
		if (Ask(flag ? ("Ẩn phân vùng " + selected.Title + "?\nỔ sẽ mất ký tự " + ((selected.Letter != '\0') ? (selected.Letter + ":") : "") + " và không hiện trong File Explorer (dữ liệu giữ nguyên).") : ("Hiện phân vùng " + selected.Title + " (" + PartFmt.Size(selected.Size) + ")" + ((c != '\0') ? (" với ký tự " + c + ":") : "") + "?")))
		{
			_vm.Add(new PartitionOperation
			{
				Kind = OpKind.SetHidden,
				DiskNumber = selected.DiskNumber,
				PartitionNumber = selected.PartitionNumber,
				OldLetter = selected.Letter,
				NewLetter = c,
				Value = (flag ? "1" : "0"),
				AuxLetter = (flag2 ? 'M' : 'G'),
				OldValue = (flag2 ? selected.MbrType.ToString("X2") : ""),
				Description = (flag ? L("Ẩn " + selected.Title, "Hide " + selected.Title) : L("Hiện " + selected.Title, "Unhide " + selected.Title)) + ((c != '\0') ? L($" (ký tự {c}:)", $" (letter {c}:)") : "")
			});
			Build();
		}
	}

	private void DoMbrKind()
	{
		PartInfo selected = _vm.Selected;
		if (selected == null || selected.Kind == PartKind.Unallocated || selected.PartitionNumber <= 0)
		{
			Info("Hãy chọn 1 phân vùng đã có trên ổ (đã Áp dụng).");
			return;
		}
		DiskLayout diskLayout = _vm.SimDisk(selected.DiskNumber);
		if (diskLayout == null || diskLayout.Style != "MBR")
		{
			Info("Chỉ ổ MBR mới có phân vùng Chính / Logic.");
			return;
		}
		bool flag = !selected.IsLogical;
		string text = OperationPlanner.MbrKindWhy(diskLayout, selected, flag);
		if (text.Length > 0)
		{
			Info("Không đổi được: " + text);
			return;
		}
		_vm.Add(new PartitionOperation
		{
			Kind = OpKind.SetMbrKind,
			DiskNumber = selected.DiskNumber,
			PartitionNumber = selected.PartitionNumber,
			OldLetter = selected.Letter,
			Value = (flag ? "L" : "P"),
			Description = (flag ? L("Đặt " + selected.Title + " thành phân vùng Logic (chỉ sửa bảng phân vùng)", "Set " + selected.Title + " as Logical partition (partition table only)") : L("Đặt " + selected.Title + " thành phân vùng Chính (chỉ sửa bảng phân vùng)", "Set " + selected.Title + " as Primary partition (partition table only)"))
		});
		Build();
	}

	private void DoActive()
	{
		PartInfo p = _vm.Selected;
		if (p == null || p.Kind == PartKind.Unallocated || p.PartitionNumber <= 0)
		{
			Info("Hãy chọn 1 phân vùng đã có trên ổ (đã Áp dụng).");
			return;
		}
		DiskLayout diskLayout = _vm.SimDisk(p.DiskNumber);
		if (diskLayout == null || diskLayout.Style != "MBR")
		{
			Info("Cờ Active chỉ có trên ổ MBR (ổ GPT khởi động bằng phân vùng EFI).");
			return;
		}
		if (diskLayout.Unsupported.Length > 0 || diskLayout.IsReadOnly || diskLayout.IsOffline)
		{
			Info((diskLayout.Unsupported.Length > 0) ? diskLayout.Unsupported : "Ổ đang chỉ đọc / offline.");
			return;
		}
		bool flag = !p.IsActive;
		if (flag && p.IsLogical)
		{
			Info("Phân vùng Logic không đặt Active được - BIOS chỉ khởi động từ phân vùng Chính.\nCách xử lý: chuột phải → \"Đặt thành phân vùng Chính\" trước, rồi mới đặt Active.");
			return;
		}
		PartInfo partInfo = diskLayout.Parts.FirstOrDefault((PartInfo x) => x.IsActive && x.PartitionNumber > 0 && x.PartitionNumber != p.PartitionNumber);
		string text = (diskLayout.IsBoot ? "\n\n⚠ Đây là ổ đang chạy Windows: đổi phân vùng Active sai có thể làm máy KHÔNG KHỞI ĐỘNG ĐƯỢC (máy BIOS / Legacy)." : "");
		if (Ask((flag ? ("Đặt " + p.Title + " làm phân vùng Active (khởi động)" + ((partInfo != null) ? (" - bỏ Active ở " + partInfo.Title) : "")) : ("Bỏ Active ở " + p.Title)) + "?" + text))
		{
			_vm.Add(new PartitionOperation
			{
				Kind = OpKind.SetActive,
				DiskNumber = p.DiskNumber,
				PartitionNumber = p.PartitionNumber,
				Value = (flag ? "1" : "0"),
				AuxPartition = ((flag && partInfo != null) ? partInfo.PartitionNumber : 0),
				Description = (flag ? L("Đặt Active " + p.Title, "Set Active " + p.Title) : L("Bỏ Active " + p.Title, "Unset Active " + p.Title))
			});
			Build();
		}
	}

	private void DoLetter()
	{
		PartInfo selected = _vm.Selected;
		if (!Guard(selected, allowUnalloc: false))
		{
			return;
		}
		if (selected.Kind == PartKind.Os || selected.IsBoot)
		{
			Info("Không đổi ký tự ổ Windows (C:) - Windows sẽ không khởi động được.");
			return;
		}
		LetterDialog letterDialog = new LetterDialog(Owner, selected, _vm.FreeLetters());
		if (letterDialog.ShowDialog() == true && letterDialog.Result != null)
		{
			int num = DiskPartitionViewModel.OpIndexOf(selected);
			if (num >= 0)
			{
				PartitionOperation partitionOperation = _vm.PendingOperations[num].Clone();
				partitionOperation.NewLetter = letterDialog.Result.NewLetter;
				_vm.Replace(num, partitionOperation);
			}
			else
			{
				_vm.Add(letterDialog.Result);
			}
			Build();
		}
	}

	private void DoSerial()
	{
		PartInfo selected = _vm.Selected;
		if (!Guard(selected, allowUnalloc: false))
		{
			return;
		}
		if (selected.Letter == '\0' || (selected.FileSystem != "NTFS" && selected.FileSystem != "FAT32"))
		{
			Info("Chỉ đổi serial được ổ NTFS / FAT32 có ký tự ổ.");
			return;
		}
		if (selected.Kind == PartKind.Os || selected.IsBoot)
		{
			Info("Không đổi serial ổ Windows đang chạy (không khóa được ổ).");
			return;
		}
		SerialDialog serialDialog = new SerialDialog(Owner, selected);
		if (serialDialog.ShowDialog() == true && serialDialog.Result != null)
		{
			_vm.Add(serialDialog.Result);
			Build();
		}
	}

	private void DoTypeId()
	{
		PartInfo selected = _vm.Selected;
		if (!Guard(selected, allowUnalloc: false))
		{
			return;
		}
		if (selected.Kind == PartKind.Os || selected.IsBoot)
		{
			Info("Không đổi mã loại phân vùng Windows đang chạy.");
			return;
		}
		DiskLayout diskLayout = _vm.SimDisk(selected.DiskNumber);
		TypeIdDialog typeIdDialog = new TypeIdDialog(Owner, selected, diskLayout.Style == "MBR");
		if (typeIdDialog.ShowDialog() == true && typeIdDialog.Result != null)
		{
			_vm.Add(typeIdDialog.Result);
			Build();
		}
	}

	private void DoWipePart()
	{
		PartInfo selected = _vm.Selected;
		if (!Guard(selected, allowUnalloc: false))
		{
			return;
		}
		if (selected.Kind == PartKind.Os || selected.IsBoot || selected.IsSystem || selected.PartitionNumber <= 0)
		{
			Info("Chỉ xóa sạch được phân vùng dữ liệu (không phải ổ Windows / hệ thống).");
			return;
		}
		WipeDialog wipeDialog = new WipeDialog(Owner, selected.Title, selected.Size);
		if (wipeDialog.ShowDialog() == true)
		{
			_vm.Add(new PartitionOperation
			{
				Kind = OpKind.WipePartition,
				DiskNumber = selected.DiskNumber,
				PartitionNumber = selected.PartitionNumber,
				OldLetter = selected.Letter,
				Label = selected.Label,
				FileSystem = selected.FileSystem,
				Value = wipeDialog.Method.ToString(),
				Description = L($"XÓA SẠCH {selected.Title} - {WipeEngine.Name(wipeDialog.Method)} - KHÔNG hoàn tác được", $"WIPE {selected.Title} - {WipeEngine.Name(wipeDialog.Method)} - CANNOT be undone")
			});
			Build();
		}
	}

	private void DoToNtfs()
	{
		PartInfo selected = _vm.Selected;
		if (Guard(selected, allowUnalloc: false) && selected.Letter != 0 && Ask("Chuyển " + selected.Title + " từ " + selected.FileSystem + " sang NTFS, GIỮ NGUYÊN dữ liệu (lệnh convert của Windows)?\nKhông chuyển ngược lại được."))
		{
			_vm.Add(new PartitionOperation
			{
				Kind = OpKind.ConvertToNtfs,
				DiskNumber = selected.DiskNumber,
				PartitionNumber = selected.PartitionNumber,
				OldLetter = selected.Letter,
				Label = selected.Label,
				Description = L($"Chuyển {selected.Title} {selected.FileSystem} → NTFS (giữ dữ liệu)", $"Convert {selected.Title} {selected.FileSystem} → NTFS (keep data)")
			});
			Build();
		}
	}

	private void DoLabel()
	{
		PartInfo selected = _vm.Selected;
		if (!Guard(selected, allowUnalloc: false))
		{
			return;
		}
		if (selected.Letter == '\0' && DiskPartitionViewModel.OpIndexOf(selected) < 0)
		{
			Info("Phân vùng chưa có ký tự ổ - hãy đổi ký tự trước.");
			return;
		}
		LabelDialog labelDialog = new LabelDialog(Owner, selected);
		if (labelDialog.ShowDialog() == true && labelDialog.Result != null)
		{
			int num = DiskPartitionViewModel.OpIndexOf(selected);
			if (num >= 0)
			{
				PartitionOperation partitionOperation = _vm.PendingOperations[num].Clone();
				partitionOperation.Label = labelDialog.Result.Label;
				_vm.Replace(num, partitionOperation);
			}
			else
			{
				_vm.Add(labelDialog.Result);
			}
			Build();
		}
	}

	private void DoChkdsk()
	{
		PartInfo selected = _vm.Selected;
		if (selected == null || selected.Letter == '\0')
		{
			Info("Kiểm tra hệ thống tệp cần ổ có ký tự (như tài liệu). Hãy gán ký tự ổ trước.");
		}
		else
		{
			new CheckFsDialog(Owner, selected.Letter, selected.Kind == PartKind.Os || selected.IsBoot).ShowDialog();
		}
	}

	private void DoAlignPart()
	{
		PartInfo selected = _vm.Selected;
		if (Guard(selected, allowUnalloc: false))
		{
			var (partitionOperation, t) = OperationPlanner.CompileAlign(_vm.SimDisk(selected.DiskNumber), selected);
			if (partitionOperation == null)
			{
				Info(t);
			}
			else if (Ask(partitionOperation.Description + "?\nDữ liệu giữ nguyên (chép khối có nhật ký, đọc lại xác minh)."))
			{
				_vm.AddPlan(new PartitionOperation[1] { partitionOperation });
				Build();
			}
		}
	}

	private void DoConvertKeep(DiskLayout d)
	{
		string text = ((d.Style == "GPT") ? "MBR" : "GPT");
		string text2 = ((text == "MBR") ? LayoutConvert.CheckToMbr(d) : LayoutConvert.CheckToGpt(d));
		if (text2.Length > 0)
		{
			Info(text2);
		}
		else if (_vm.PendingOperations.Any((PartitionOperation o) => o.DiskNumber == d.Number))
		{
			Info("Ổ này đang có thao tác chờ - Áp dụng hoặc Hủy trước.");
		}
		else if (Ask("Chuyển ổ " + d.Number + " từ " + d.Style + " sang " + text + " GIỮ NGUYÊN dữ liệu?\nChỉ viết lại bảng phân vùng (mọi phân vùng giữ vị trí); các ổ đĩa logic trên ổ này bị khóa trong lúc chuyển." + ((text == "MBR") ? "\nPhân vùng MSR (16 MB, không chứa dữ liệu) sẽ bỏ." : "")))
		{
			_vm.Add(new PartitionOperation
			{
				Kind = OpKind.ConvertKeep,
				DiskNumber = d.Number,
				FileSystem = text,
				Value = LayoutConvert.Encode(LayoutConvert.Plan(d, text)),
				Description = L($"Chuyển ổ {d.Number} {d.Style} → {text} (giữ dữ liệu)", $"Convert disk {d.Number} {d.Style} → {text} (keep data)")
			});
			Build();
		}
	}

	private void DoCopyDisk(DiskLayout d, bool os)
	{
		if (os && !d.IsBoot && !d.Parts.Any((PartInfo p) => p.Kind == PartKind.Os))
		{
			Info("Ổ " + d.Number + " không chứa Windows.");
			return;
		}
		CopyDiskDialog copyDiskDialog = new CopyDiskDialog(Owner, d, _vm.Disks, os);
		if (copyDiskDialog.ShowDialog() == true && copyDiskDialog.Result != null)
		{
			_vm.Add(copyDiskDialog.Result);
			Build();
		}
	}

	private void DoDynToBasic(DiskLayout d)
	{
		if (d.Unsupported.IndexOf("Dynamic", StringComparison.OrdinalIgnoreCase) < 0)
		{
			Info("Ổ " + d.Number + " không phải ổ động.");
		}
		else if (Ask("Chuyển ổ động " + d.Number + " sang ổ cơ bản?\nWindows chỉ làm được khi ổ động KHÔNG còn volume nào (sao lưu + xóa volume động trong Disk Management trước). Còn volume → Windows từ chối, không mất dữ liệu."))
		{
			_vm.Add(new PartitionOperation
			{
				Kind = OpKind.DynamicToBasic,
				DiskNumber = d.Number,
				DiskUniqueId = (d.UniqueId ?? ""),
				Description = L($"Chuyển ổ động {d.Number} sang cơ bản", $"Convert dynamic disk {d.Number} to basic")
			});
			Build();
		}
	}

	private void DoKeepFormat(bool toFat)
	{
		PartInfo selected = _vm.Selected;
		if (!Guard(selected, allowUnalloc: false))
		{
			return;
		}
		if (selected.Kind == PartKind.Os || selected.IsBoot || selected.IsSystem)
		{
			Info("Không định dạng lại ổ Windows đang chạy.");
			return;
		}
		List<(char, long)> temps = (from x in DriveInfo.GetDrives()
			where x.IsReady && x.DriveType == DriveType.Fixed
			select (x.Name[0], AvailableFreeSpace: x.AvailableFreeSpace)).ToList();
		KeepDataFormatDialog keepDataFormatDialog = new KeepDataFormatDialog(Owner, selected, toFat, temps);
		if (keepDataFormatDialog.ShowDialog() == true && keepDataFormatDialog.Result != null)
		{
			_vm.Add(keepDataFormatDialog.Result);
			Build();
		}
	}

	private void DoDataRecovery()
	{
		PartInfo p = _vm.Selected;
		DiskLayout diskLayout;
		if (p != null)
		{
			diskLayout = _vm.Disks.FirstOrDefault((DiskLayout x) => x.Number == p.DiskNumber);
		}
		else
		{
			diskLayout = ((_selDisk >= 0) ? _vm.Disks.FirstOrDefault((DiskLayout x) => x.Number == _selDisk) : _vm.Disks.FirstOrDefault());
		}
		char letter = ((p != null && p.Letter != '\0') ? p.Letter : (diskLayout?.Parts.FirstOrDefault((PartInfo x) => x.Letter != '\0')?.Letter).GetValueOrDefault());
		new DataRecoveryDialog(Owner, letter, diskLayout?.SectorSize ?? 512, diskLayout?.Number ?? 0).ShowDialog();
	}

	private void DoMbr2Gpt(DiskLayout d)
	{
		bool flag = d.IsBoot || d.IsSystem || d.Parts.Any((PartInfo x) => x.Kind == PartKind.Os);
		if (d.Style != "MBR")
		{
			Info("Ổ " + d.Number + " không phải MBR.");
		}
		else if (!flag)
		{
			Info("Chuyển MBR → GPT GIỮ dữ liệu chỉ hỗ trợ ổ Windows (công cụ mbr2gpt của Microsoft). Ổ dữ liệu: sao lưu → Xóa tất cả phân vùng → Chuyển kiểu ổ → tạo lại.");
		}
		else if (Ask("Chuyển ổ Windows " + d.Number + " từ MBR sang GPT bằng mbr2gpt (Microsoft)?\n\n• Công cụ tự kiểm tra trước, không đạt thì không đổi gì.\n• SAU khi xong phải vào BIOS / UEFI đổi sang chế độ khởi động UEFI, nếu không máy sẽ không khởi động.\n• Nên sao lưu dữ liệu trước."))
		{
			_vm.Add(new PartitionOperation
			{
				Kind = OpKind.Mbr2Gpt,
				DiskNumber = d.Number,
				Description = L($"Chuyển ổ {d.Number} MBR → GPT (mbr2gpt, giữ dữ liệu)", $"Convert disk {d.Number} MBR → GPT (mbr2gpt, keep data)")
			});
			Build();
		}
	}

	private void DoRebuildBoot(DiskLayout d)
	{
		if (!d.IsBoot && !d.IsSystem && !d.Parts.Any((PartInfo x) => x.Kind == PartKind.Os))
		{
			Info("Dựng lại khởi động chỉ áp dụng cho ổ chứa Windows đang chạy.");
		}
		else if (Ask("Dựng lại tệp khởi động + BCD cho Windows (bcdboot)" + ((d.Style == "MBR") ? " và mã khởi động MBR (bootsect, nếu máy có)" : "") + "?"))
		{
			_vm.Add(new PartitionOperation
			{
				Kind = OpKind.RebuildBoot,
				DiskNumber = d.Number,
				FileSystem = d.Style,
				Description = L($"Dựng lại khởi động ổ {d.Number} ({d.Style})", $"Rebuild boot on disk {d.Number} ({d.Style})")
			});
			Build();
		}
	}

	private async void DoTestVhd()
	{
		bool exists = TestVhdService.Exists;
		if (!Ask(exists ? ("Gỡ ổ ảo thử nghiệm và xóa tệp " + TestVhdService.FilePath + "?") : ("Tạo 1 ổ ảo 8 GB để tập chia ổ (không đụng dữ liệu thật)?\nTệp: " + TestVhdService.FilePath + " (chỉ chiếm chỗ khi ghi dữ liệu)")))
		{
			return;
		}
		Mouse.OverrideCursor = Cursors.Wait;
		try
		{
			await Task.Run(() =>
			{
				if (exists)
				{
					TestVhdService.Remove();
				}
				else
				{
					TestVhdService.Create();
				}
			});
		}
		catch (Exception ex)
		{
			Mouse.OverrideCursor = null;
			Info((exists ? L("Không gỡ được ổ ảo: ", "Could not remove the virtual drive: ") : L("Không tạo được ổ ảo: ", "Could not create the virtual drive: ")) + Diag.UserReason(ex));
			return;
		}
		finally
		{
			Mouse.OverrideCursor = null;
		}
		Start(force: true);
	}

	private void CheckAlign()
	{
		List<PartInfo> list = (from p in _vm.Disks.SelectMany((DiskLayout d) => d.Parts)
			where p.Kind != PartKind.Unallocated && p.Offset % 1048576 != 0
			select p).ToList();
		Info((list.Count == 0) ? "✅ Mọi phân vùng đều căn chỉnh chuẩn 1 MB (4K) - tốc độ và tuổi thọ SSD tối ưu.\nPhân vùng tạo mới bằng CA05 luôn được căn chỉnh tự động." : ("⚠ Phân vùng chưa căn chỉnh 1 MB:\n" + string.Join("\n", list.Select((PartInfo p) => "  Ổ " + p.DiskNumber + " · " + p.Title + " · bắt đầu ở byte " + p.Offset)) + "\n\nSửa căn chỉnh cần dời dữ liệu (không làm trong Windows). Cách an toàn: sao lưu dữ liệu, xóa và tạo lại phân vùng."));
	}

	private async void Apply()
	{
		if (!ElevationService.RequireAdmin())
		{
			Info(PartitionText.T("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng."));
			return;
		}
		List<PartitionOperation> list = _vm.PendingOperations.ToList();
		if (list.Count == 0 || _applying)
		{
			return;
		}
		_applying = true;
		IsEnabled = false;
		try
		{
			await ApplyCore(list);
		}
		finally
		{
			_applying = false;
			IsEnabled = true;
			if (_pagefileResume)
			{
				_pagefileResume = false;
				PagefileReboot.Restore(null);
				Info("Hàng đợi chưa chạy hết - cài đặt pagefile đã được trả như cũ (có hiệu lực sau lần khởi động lại tới).");
			}
		}
	}

	private async Task ApplyCore(List<PartitionOperation> ops)
	{
		List<int> involved = ops.Select((PartitionOperation o) => o.DiskNumber).Concat(from o in ops
			where o.DestDisk >= 0
			select o.DestDisk).ToList();
		Dictionary<int, int> dictionary = null;
		List<DiskLayout> list = null;
		Mouse.OverrideCursor = Cursors.Wait;
		string text;
		try
		{
			(text, dictionary, list) = await Task.Run(() =>
			{
				try
				{
					List<DiskLayout> list6 = DiskPartitionManagerService.ReadLayout();
					Dictionary<int, int> dictionary2 = LayoutDrift.Remap(_vm.Disks, list6, involved);
					return (LayoutDrift.Describe(_vm.Disks, list6, involved, dictionary2), dictionary2, list6);
				}
				catch (Exception ex5)
				{
					return ((string, Dictionary<int, int>, List<DiskLayout>))(L("Không đọc lại được danh sách ổ (", "Could not re-read the drive list (") + Diag.UserReason(ex5) + ").", null, null);
				}
			});
		}
		finally
		{
			Mouse.OverrideCursor = null;
		}
		string remapNote = "";
		if (text.Length == 0 && dictionary != null && dictionary.Count > 0 && list != null)
		{
			remapNote = string.Join(", ", dictionary.Select((KeyValuePair<int, int> kv) => "Ổ " + kv.Key + " → Ổ " + kv.Value));
			LayoutDrift.Apply(ops, dictionary);
			_vm.Disks = list;
			_vm.Simulate();
			Build();
			PartitionLog.Line("ⓘ Windows đã đổi số thứ tự ổ (" + remapNote + ") - hàng đợi tự chuyển theo số sê-ri");
		}
		if (text.Length > 0)
		{
			PartitionLog.Line("⛔ Dừng Áp dụng - danh sách ổ đã đổi: " + text);
			Info("⛔ KHÔNG ÁP DỤNG để bảo vệ dữ liệu:\n\n" + text + "\n\nChưa thay đổi gì trên ổ. Trang sẽ đọc lại ổ đĩa - hãy kiểm tra đúng \"Ổ số mấy / tên ổ\" rồi xếp lại thao tác.");
			Start(force: true);
			return;
		}
		List<string> optNotes = new List<string>();
		ops = OperationPlanner.RepairOrder(_vm.Disks, ops, optNotes);
		List<PartitionOperation> list2 = OperationPlanner.OptimizeSmart(_vm.Disks, ops, optNotes);
		if (list2.Count != ops.Count || optNotes.Count > 0)
		{
			Diag.Log("Partition", "Info", "Tối ưu hàng đợi: " + ops.Count + " → " + list2.Count + " thao tác · " + string.Join(" ; ", optNotes));
			PartitionLog.Line("⚡ Tối ưu hàng đợi: " + ops.Count + " → " + list2.Count + " thao tác" + ((optNotes.Count > 0) ? ("\n  • " + string.Join("\n  • ", optNotes)) : ""));
			ops = list2;
		}
		List<(string, string)> list3 = PartitionMover.Scan();
		if (FsEditLog.Pending().Count > 0 || FsEditLog.OrphanHideMarkers().Count > 0)
		{
			Info("Có thao tác sửa hệ thống tệp chưa hoàn tất - bấm Chạy tiếp ở banner đỏ phía trên trước.");
			return;
		}
		if (DiskPartitionExecutor.ConvertJournal.Pending() != null)
		{
			Info(L("Lần chuyển GPT ↔ MBR trước bị gián đoạn - bấm \"Ghi lại bảng phân vùng\" ở banner đỏ phía trên trước.", "A previous GPT ↔ MBR conversion was interrupted - click \"Rewrite Partition Table\" in the red banner above first."));
			return;
		}
		if (list3.Count > 0)
		{
			Info("Đang có thao tác dời phân vùng chưa hoàn tất - hãy Chạy tiếp hoặc Hoàn tác nó (banner đỏ phía trên) trước khi áp dụng thao tác mới.");
			return;
		}
		Stopwatch swAll = Stopwatch.StartNew();
		StringBuilder perf = new StringBuilder();
		Stopwatch stopwatch = Stopwatch.StartNew();
		List<string> list4 = OperationPlanner.Validate(_vm.Disks, ops);
		perf.AppendLine("⏱ Kiểm tra hợp lệ hàng đợi (planner): " + stopwatch.ElapsedMilliseconds + " ms");
		if (list4.Count > 0)
		{
			Info("Hàng đợi có thao tác không thực hiện được theo thứ tự hiện tại:\n\n" + string.Join("\n", list4) + "\n\nHãy sửa / bỏ thao tác đó rồi Áp dụng lại.");
			return;
		}
		List<DiskLayout> disks = _vm.Disks.Where((DiskLayout d) => ops.Any((PartitionOperation o) => o.DiskNumber == d.Number)).ToList();
		List<GateResult> list5 = new List<GateResult>();
		Dictionary<string, string> bootNeed = new Dictionary<string, string>();
		OperationPlanner.BootPlan plan = null;
		Mouse.OverrideCursor = Cursors.Wait;
		try
		{
			list5 = await Task.Run(async () =>
			{
				List<GateResult> l = new List<GateResult>();
				(bool, bool, int) tuple2 = DiskPartitionSafetyGuard.Power();
				PartitionLog.Begin("Pin: " + (tuple2.Item1 ? (tuple2.Item3 + "% · " + (tuple2.Item2 ? "đang cắm sạc" : "chạy pin")) : "máy không có pin") + "\n" + string.Join("\n", ops.Select((PartitionOperation o, int k) => "Thao tác " + (k + 1) + ": [" + o.Kind.ToString() + ", op " + o.Id + ", ổ " + o.DiskNumber + ", phân vùng " + o.PartitionNumber + "] " + o.Description)));
				Stopwatch swc = Stopwatch.StartNew();
				var (fresh, text2) = await SmartCacheAsync().ConfigureAwait(continueOnCapturedContext: false);
				PartitionLog.Line("⏱ Kiểm tra: S.M.A.R.T / sức khỏe ổ - " + text2 + " - " + swc.ElapsedMilliseconds + " ms");
				foreach (DiskLayout item in disks)
				{
					swc.Restart();
					try
					{
						l.AddRange(from g in DiskPartitionSafetyGuard.HealthAndThermal(item, fresh)
							where g.Gate == "health" && g.Level == GateLevel.Block
							select g);
					}
					catch (Exception ex5)
					{
						Diag.Silent("DiskPartitionView.Catch", ex5);
					}
					PartitionLog.Line("⏱ Kiểm tra: đánh giá sức khỏe ổ " + item.Number + " - " + swc.ElapsedMilliseconds + " ms");
					swc.Restart();
					try
					{
						l.AddRange(DiskPartitionSafetyGuard.DirtyGates(item));
					}
					catch (Exception ex6)
					{
						Diag.Silent("DiskPartitionView.Catch", ex6);
					}
					PartitionLog.Line("⏱ Kiểm tra: cờ dirty (fsutil) ổ " + item.Number + " - " + swc.ElapsedMilliseconds + " ms");
				}
				swc.Restart();
				for (int num = ops.Count - 1; num >= 0; num--)
				{
					if (ops[num].NtfsLeftShrink && ops[num].OldLetter != '\0' && (LockProbe.Test(ops[num].OldLetter).Length > 0 || NativeDisk.PagefileOn(ops[num].OldLetter)))
					{
						List<PartitionOperation> collection = OperationPlanner.ExpandLeftShrink(ops[num]);
						ops.RemoveAt(num);
						ops.InsertRange(num, collection);
					}
				}
				int bootDisk = _vm.Disks.FirstOrDefault((DiskLayout d) => d.IsBoot)?.Number ?? (-1);
				plan = OperationPlanner.PlanBoot(_vm.Disks, ops, NativeBootService.NeedsBootReason, NativeBootService.IsHard, bootDisk);
				foreach (KeyValuePair<string, string> item2 in plan.Why)
				{
					bootNeed[item2.Key] = item2.Value;
				}
				PartitionLog.Line("⏱ Kiểm tra: cần chạy trước khi Windows khởi động (LockProbe / pagefile / ổ Windows) - " + swc.ElapsedMilliseconds + " ms · " + plan.Boot.Count + " bước" + ((plan.Error.Length > 0) ? (" · " + plan.Error) : ""));
				swc.Restart();
				l.AddRange(DiskPartitionSafetyGuard.RunPreflightSafetyCheck(_vm.Disks, plan.Any ? plan.All : ops, plan.Any));
				PartitionLog.Line("⏱ Kiểm tra tiền khởi chạy (BitLocker / nguồn / VSS / Windows RE) - " + swc.ElapsedMilliseconds + " ms · chặn: " + Enumerable.Count(l, (GateResult g) => g.Hard));
				return l;
			});
		}
		finally
		{
			Mouse.OverrideCursor = null;
		}
		perf.AppendLine("⏱ Kiểm tra an toàn (nguồn / sức khỏe / BitLocker / dirty) xong sau: " + swAll.ElapsedMilliseconds + " ms");
		if (optNotes.Count > 0)
		{
			list5.Add(new GateResult
			{
				Level = GateLevel.Ok,
				Gate = "optimize",
				Title = "Tối ưu hàng đợi",
				Detail = "⚡ " + string.Join("\n⚡ ", optNotes)
			});
		}
		if (remapNote.Length > 0)
		{
			list5.Add(new GateResult
			{
				Level = GateLevel.Ok,
				Gate = "remap",
				Title = "Windows đã đổi số thứ tự ổ",
				Detail = remapNote + " - đã tự chuyển thao tác theo SỐ SÊ-RI ổ (đúng ổ vật lý lúc xếp hàng)."
			});
		}
		if (plan != null && plan.Error.Length > 0)
		{
			PartitionLog.End("Không lập được kế hoạch chạy lúc khởi động: " + plan.Error);
			Info(plan.Error + "\n\nChưa thay đổi gì trên ổ.");
			return;
		}
		List<PartitionOperation> shown = ((plan != null && plan.Any) ? plan.All : ops);
		bool bootMode = plan != null && plan.Any;
		Stopwatch stopwatch2 = Stopwatch.StartNew();
		bool flag = new ApplyDialog(Owner, shown, list5, bootNeed, () => DiskPartitionSafetyGuard.RunPreflightSafetyCheck(_vm.Disks, shown, bootMode), bootMode).ShowDialog() == true;
		PartitionLog.Line("⏱ Người dùng đọc / bấm xác nhận Áp dụng: " + ((double)stopwatch2.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s (không phải thời gian xử lý)" + (flag ? "" : " - ĐÃ HỦY"));
		if (flag & bootMode)
		{
			PreOsDialog preOsDialog = new PreOsDialog(Owner, plan);
			if (preOsDialog.ShowDialog() != true || preOsDialog.Choice.Length == 0)
			{
				flag = false;
			}
			else if (preOsDialog.Choice == "online")
			{
				bootMode = false;
				plan = null;
				bootNeed.Clear();
				PartitionLog.Line("Người dùng chọn chạy ngay trong Windows (không khởi động lại)");
			}
		}
		if (!flag)
		{
			DiskPartitionSafetyGuard.ResumePendingBitLocker((string l) =>
			{
				PartitionLog.Line(l);
			});
			PartitionLog.End("Người dùng hủy ở bước xác nhận");
			if (_pagefileResume)
			{
				_pagefileResume = false;
				PagefileReboot.Restore(null);
				Info("Đã hủy - cài đặt pagefile được trả như cũ (có hiệu lực sau lần khởi động lại tới).");
			}
			return;
		}
		Stopwatch swb = Stopwatch.StartNew();
		try
		{
			Mouse.OverrideCursor = Cursors.Wait;
			foreach (DiskLayout item3 in disks)
			{
				DiskLayout dd = item3;
				await Task.Run(() => DiskPartitionBackup.Backup(dd));
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Partition", "Warn", "Sao lưu bảng phân vùng lỗi: " + Diag.Reason(ex), ex);
			Mouse.OverrideCursor = null;
			if (!Ask(L("Không sao lưu được bảng phân vùng (" + Diag.UserReason(ex) + ").\n\nVẫn tiếp tục áp dụng thay đổi (không có bản sao lưu bảng phân vùng)?", "Could not back up the partition table (" + Diag.UserReason(ex) + ").\n\nContinue applying the changes anyway (without a partition table backup)?")))
			{
				DiskPartitionSafetyGuard.ResumePendingBitLocker((string l) =>
				{
					PartitionLog.Line(l);
				});
				PartitionLog.End("Người dùng dừng vì không sao lưu được bảng phân vùng");
				return;
			}
		}
		finally
		{
			Mouse.OverrideCursor = null;
		}
		perf.AppendLine("⏱ Sao lưu bảng phân vùng: " + swb.ElapsedMilliseconds + " ms");
		if (bootMode)
		{
			List<PartitionOperation> pre = plan.Pre;
			List<PartitionOperation> boot = plan.Boot;
			List<PartitionOperation> post = plan.Post;
			if (pre.Count > 0)
			{
				ProgressDialog progressDialog = new ProgressDialog(Owner, pre, DiskPartitionExecutor.PerfLog ? perf.ToString() : null);
				progressDialog.ShowResultPopup = false;
				progressDialog.ShowDialog();
				if (!progressDialog.Success)
				{
					Start(force: true);
					Info("Các bước chạy trước đã lỗi (đã tự hoàn tác) - KHÔNG lên lịch khởi động lại.");
					return;
				}
			}
			StringBuilder lines = new StringBuilder();
			try
			{
				Mouse.OverrideCursor = Cursors.Wait;
				await Task.Run(() =>
				{
					NativeBootService.Schedule(boot, post, (string l) =>
					{
						lines.AppendLine(l);
						PartitionLog.Line(l);
					});
				});
			}
			catch (Exception ex2)
			{
				Info(L("Không lên lịch được thao tác lúc khởi động: ", "Could not schedule the boot-time operation: ") + Diag.UserReason(ex2) + "\n" + lines?.ToString() + L("\nChưa thay đổi gì ở bước Dời.", "\nNothing was changed in the Move step."));
				Start(force: true);
				return;
			}
			finally
			{
				Mouse.OverrideCursor = null;
			}
			PartitionLog.End("Đã lên lịch " + boot.Count + " bước chạy trước khi Windows khởi động - khởi động lại ngay");
			try
			{
				NativeBootService.Reboot();
				return;
			}
			catch (Exception ex3)
			{
				Info(L("Đã lên lịch nhưng không tự khởi động lại được (", "Scheduled, but could not restart automatically (") + Diag.UserReason(ex3) + L(").\nHãy Restart máy (không dùng Shut down) để thực hiện:\n", ").\nRestart the PC (do not use Shut down) to run:\n") + lines);
				Start(force: true);
				return;
			}
		}
		ProgressDialog pd = new ProgressDialog(Owner, ops, DiskPartitionExecutor.PerfLog ? perf.ToString() : null);
		pd.ShowDialog();
		Stopwatch swr = Stopwatch.StartNew();
		try
		{
			await Task.Run(() =>
			{
				DiskPartitionSafetyGuard.ResumePendingBitLocker((string l) =>
				{
					PartitionLog.Line(l);
				});
				WinReGuard.Restore(ops, (string l) =>
				{
					PartitionLog.Line(l);
				});
			});
			if (_pagefileResume)
			{
				_pagefileResume = false;
				StringBuilder pl = new StringBuilder();
				PagefileReboot.Restore((string l) =>
				{
					pl.AppendLine(l);
				});
				Info(pl.ToString().Trim());
			}
		}
		catch (Exception ex4)
		{
			Diag.Log("Partition", "Warn", "Bước dọn sau Áp dụng lỗi: " + Diag.Reason(ex4), ex4);
			Info(L("Các thao tác đã chạy xong nhưng bước bật lại BitLocker / Windows RE / pagefile bị lỗi: " + Diag.UserReason(ex4), "The operations finished, but re-enabling BitLocker / Windows RE / pagefile failed: " + Diag.UserReason(ex4)));
		}
		Start(force: true);
		Diag.Log("Partition", "Info", "⏱ Áp dụng: thực thi " + ((double)pd.ElapsedMs / 1000.0).ToString("0.0") + " s; đọc lại bố cục khởi chạy sau " + swr.ElapsedMilliseconds + " ms");
	}
}
