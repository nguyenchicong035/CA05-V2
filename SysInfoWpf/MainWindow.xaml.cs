using System;
using System.CodeDom.Compiler;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;
using SysInfoWpf.Controls;
using SysInfoWpf.Models;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Ai;
using SysInfoWpf.Services.AiSearch;
using SysInfoWpf.Services.BrowserExt;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Views;

namespace SysInfoWpf;

public partial class MainWindow : Window, IComponentConnector, IStyleConnector
{
	private struct FitRect
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private struct FitMonitorInfo
	{
		public int cbSize;

		public FitRect rcMonitor;

		public FitRect rcWork;

		public uint dwFlags;
	}

	private sealed class BenchMemo
	{
		public string Read;

		public string Write;

		public string Status;

		public string Drive;

		public int SizeMB;
	}

	private sealed class StorageRescan
	{
		public string Sig;

		public IReadOnlyList<DiskDriveInfo> Drives;

		public List<InfoRow> All;

		public Dictionary<string, PageCacheEntry> Pages;
	}

	private sealed class PageCacheEntry
	{
		public List<InfoRow> Rows;

		public ListCollectionView View;
	}

	private sealed class QuickSpecsGuess : IGuessSource
	{
		private readonly QuickSpecInfo _q;

		public bool IsEstimateOnly => false;

		public QuickSpecsGuess(QuickSpecInfo q)
		{
			_q = q;
		}

		public GuessDetail BuildGuessDetail()
		{
			if (_q == null || !_q.PanelTypeGuess)
			{
				return null;
			}
			string panelBase = (_q.PanelLookupId ?? "").Trim();
			return GuessNotice.Build(GuessContext.Panel, LanguageManager.IsEnglish ? "Panel type (in the spec summary)" : "Loại tấm nền (trong tóm tắt cấu hình)", "Phỏng đoán " + QuickSpecs.NormalizePanelType(_q.PanelType), PanelSpecDb.Source, SpecSearch.PanelType(panelBase), "");
		}
	}

	private DispatcherTimer _autoDebounce;

	private DispatcherTimer _autoPeriodic;

	private bool _autoRunning;

	private bool _autoAgain;

	private string _autoReason = "";

	private DateTime _lastAutoAt = DateTime.MinValue;

	private readonly StorageSignature.RefreshThrottle _autoThrottle = new StorageSignature.RefreshThrottle();

	private static readonly TimeSpan AutoPeriod = TimeSpan.FromMinutes(5L);

	private static readonly string[] DeviceSections = new string[3] { "Cổng cắm & Ngoại vi", "Loa & Micro", "Thiết bị nhập" };

	private static readonly string[] DevicePages = new string[2] { "per", "mm" };

	private DispatcherTimer _devQuick;

	private bool _devQuickRunning;

	private bool _devQuickAgain;

	private bool _healHooked;

	private nint _fitMonitor = IntPtr.Zero;

	private bool _fitHooked;

	private double _waW = double.PositiveInfinity;

	private double _waH = double.PositiveInfinity;

	private const uint MONITOR_DEFAULTTONEAREST = 2u;

	private const double WorkspaceInfoMinHeight = 320.0;

	private bool _wsHooked;

	private bool _wsScrolling;

	private bool _wsQueued;

	private IDisposable _sensorFast;

	private const double CpuRecordC = 95.0;

	private double _cpuPeak;

	private int _metricPending;

	private long _glanceByMetricAt = -4611686018427387904L;

	private const int GlanceFallbackMs = 2500;

	private const double HudCompactColW = 150.0;

	private bool? _hudDual;

	private GpuCollector _gpuCollector;

	private bool _gpuListReady;

	private bool _gpuShutdown;

	private IReadOnlyList<DiskDriveInfo> _stoSource;

	private int _stoSelectedDisk = -1;

	private CancellationTokenSource _benchCts;

	private bool _benchRunning;

	private readonly Dictionary<int, BenchMemo> _benchCache = new Dictionary<int, BenchMemo>();

	private bool _stoBench;

	private bool _partBenchHooked;

	private static readonly Dictionary<string, string> SectionIcons = new Dictionary<string, string>
	{
		["Máy tính"] = "pc",
		["Bo mạch chủ"] = "board",
		["Hệ thống"] = "pc",
		["BIOS"] = "board",
		["DMI"] = "dmi",
		["Chi tiết BIOS"] = "dmi",
		["Đa phương tiện"] = "audio",
		["Loa & Micro"] = "audio",
		["Thiết bị nhập"] = "key",
		["Tổng quan bộ nhớ"] = "ram",
		["Windows"] = "os",
		["Bảo mật"] = "sec",
		["Bản quyền"] = "sec",
		["Thành phần khác"] = "os",
		["Lỗi"] = "err",
		["Cảnh báo"] = "warn",
		["Thông tin"] = "info",
		["Thuộc tính pin"] = "bat",
		["Độ chai pin"] = "bat",
		["Thuộc tính nguồn"] = "bat",
		["Nguồn"] = "bat",
		["Nguồn & Pin"] = "bat",
		["Wi-Fi"] = "net",
		["Tốc độ kết nối"] = "net",
		["USB"] = "usb",
		["Máy in"] = "usb",
		["Màn hình"] = "disp",
		["Tản nhiệt"] = "fan"
	};

	private string _storageSignature;

	private bool _rescanRunning;

	private bool _rescanAgain;

	private bool? _hudBat;

	private const string InstallFeatureId = "tools.page.repair";

	private ScrollViewer _navScroll;

	private bool _navSnapping;

	private DispatcherOperation _navSnapOp;

	private static readonly System.Windows.Media.Color NpuPurple = System.Windows.Media.Color.FromRgb(43, 76, 126);

	private static readonly System.Windows.Media.Color NpuDeep = System.Windows.Media.Color.FromRgb(43, 76, 126);

	private static readonly System.Windows.Media.Color CpuSky = System.Windows.Media.Color.FromRgb(0, 95, 184);

	private DispatcherTimer _heroTimer;

	private Func<string> _heroLive;

	private TextBlock _heroLiveText;

	private ProgressBar _heroLiveBar;

	private static readonly string[] MainSpotlightChips = new string[3] { "Tất cả", "Trang", "Công cụ" };

	private SpotlightOptions _mainSpot;

	private DateTime _spotClosedAt = DateTime.MinValue;

	private IReadOnlyList<RamModuleInfo> _ramSource;

	private int _ramSel = -1;

	private static readonly System.Windows.Media.Color Gold = System.Windows.Media.Color.FromRgb(201, 150, 26);

	private int _sponsorCampaign;

	private int _sponsorViewedCampaign;

	private RemoteAdConfig _adLatest;

	private bool _sponsorIsHouse = true;

	private bool _sponsorHtml;

	private bool _sponsorDismissedThisSession;

	private DispatcherTimer _adTimer;

	private double _adViewSec;

	private long _lastAdClickTick = -100000L;

	private string _sponsorUrl;

	private string _sponsorImageUrl;

	private string _updateUrl;

	private string _noticeKey;

	private string _noticeDismissedKey;

	private string _noticeUrl;

	private int _noticePopupShownId = -1;

	private bool _noticeShown;

	private const int NoticeTickMs = 100;

	private DispatcherTimer _noticeTimer;

	private int _noticeTotalMs;

	private int _noticeRemainingMs;

	private long _noticeLastTick;

	private bool _noticeCountdownActive;

	private string _noticeCountdownKey;

	private string _brandName = AppTelemetryService.DefaultAppName;

	private bool _remoteEventsHooked;

	private bool _betaTitleHooked;

	private string _updatePopupVersion;

	private string _updateDownloadedVersion;

	private string _updateFile;

	private int _updateDownloading;

	private int _updateApplying;

	private bool _policyLockOnly;

	private string _policyLockUrl;

	private DispatcherTimer _vpTimer;

	private int _sponsorAnimVersion;

	private WebView2 _adWeb;

	private bool _adWebFailed;

	private bool _adWebReady;

	private bool _adNavAllowed;

	private string _adWebRevision;

	private string _adWebPendingHtml;

	private static bool? _webViewRuntime;

	private List<InfoRow> _all = new List<InfoRow>();

	private List<InfoRow> _liveRows = new List<InfoRow>();

	private string _page = "sum";

	private bool _loading;

	private readonly Dictionary<string, PageCacheEntry> _pageCache = new Dictionary<string, PageCacheEntry>();

	private int _showGen;

	private StressTestWindow _stress;

	private readonly DispatcherTimer _searchTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(250L)
	};

	private readonly Dictionary<string, string> _titles = new Dictionary<string, string>();

	private readonly Dictionary<string, string> _icons = new Dictionary<string, string>();

	private readonly Dictionary<string, string> _descs = new Dictionary<string, string>();

	private readonly DispatcherTimer _glance = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(1500L)
	};

	private string _serviceTag;

	private readonly DispatcherTimer _tagTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(2L)
	};

	private ToolTip _copiedTip;

	private bool _runningAction;

	private readonly DispatcherTimer _batTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(3L)
	};

	private bool _samplingStarted;

	private readonly SemaphoreSlim _batGate = new SemaphoreSlim(1, 1);

	private HwndSource _hwndSrc;

	private nint[] _powerNotify;

	private int _powerGen;

	private const int WM_POWERBROADCAST = 536;

	private const int PBT_APMRESUMESUSPEND = 7;

	private const int PBT_APMPOWERSTATUSCHANGE = 10;

	private const int PBT_APMRESUMEAUTOMATIC = 18;

	private const int PBT_POWERSETTINGCHANGE = 32787;

	private int _toolbarLevel = -1;

	private const string StepDriver = "Đang khởi tạo driver phần cứng...";

	private const string StepCpuBoard = "Đang đọc thông số CPU & Bo mạch...";

	private const string StepSensors = "Đang kiểm tra Cảm biến & Ổ đĩa...";

	private const string StepReady = "Sẵn sàng!";

	private bool _overlayHooked;

	private double _progTarget;

	private bool _firstLoadDone;

	private bool _sensCountHooked;

	private bool _userPressedClose;

	private bool _openingSaverFromTree;

	private bool _qsWanted;

	private bool _qsHooked;

	private DispatcherTimer _specsCopiedTimer;

	private bool StressBusy
	{
		get
		{
			if (_stress != null && _stress.IsLoaded)
			{
				return StressEngine.IsRunning;
			}
			return false;
		}
	}

	public ObservableCollection<GpuTabViewModel> GpuTabs { get; } = new ObservableCollection<GpuTabViewModel>();

	private InfoRow Selected => InfoGrid.SelectedItem as InfoRow;

	private void InitAutoRefresh()
	{
		try
		{
			_autoDebounce = new DispatcherTimer(DispatcherPriority.Background)
			{
				Interval = TimeSpan.FromSeconds(2.5)
			};
			_autoDebounce.Tick += (object? s, EventArgs e) =>
			{
				_autoDebounce.Stop();
				if (StressBusy)
				{
					_autoDebounce.Interval = TimeSpan.FromSeconds(60L);
					_autoDebounce.Start();
				}
				else
				{
					_autoDebounce.Interval = TimeSpan.FromSeconds(2.5);
					AutoRefreshAsync();
				}
			};
			_autoPeriodic = new DispatcherTimer(DispatcherPriority.Background)
			{
				Interval = AutoPeriod
			};
			_autoPeriodic.Tick += (object? s, EventArgs e) =>
			{
				if (WindowState != WindowState.Minimized && IsVisible)
				{
					RequestAutoRefresh("định kỳ");
				}
			};
			StateChanged += OnAutoRefreshWindowStateChanged;
			_autoPeriodic.Start();
			NetworkChange.NetworkAddressChanged += OnNetworkChanged;
			NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;
			SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
			AppTelemetryService.HardwareDataUpdated += OnHardwareDataUpdated;
			Closed += (object? s, EventArgs e) =>
			{
				try
				{
					_autoPeriodic?.Stop();
					_autoDebounce?.Stop();
					NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
					NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged;
					SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
					AppTelemetryService.HardwareDataUpdated -= OnHardwareDataUpdated;
					StateChanged -= OnAutoRefreshWindowStateChanged;
				}
				catch (Exception ex2)
				{
					Diag.Silent("AutoRefresh.Unhook", ex2);
				}
			};
		}
		catch (Exception ex)
		{
			Diag.Log("AutoRefresh", "Warn", "Không bật được tự cập nhật: " + Diag.Reason(ex), ex);
		}
	}

	private void OnAutoRefreshWindowStateChanged(object sender, EventArgs e)
	{
		if (WindowState != WindowState.Minimized && IsVisible)
		{
			RequestAutoRefresh("mở lại cửa sổ");
		}
	}

	private void OnNetworkChanged(object sender, EventArgs e)
	{
		PostAutoRefresh("mạng");
	}

	private void OnNetworkAvailabilityChanged(object sender, NetworkAvailabilityEventArgs e)
	{
		PostAutoRefresh("mạng");
	}

	private void OnDisplaySettingsChanged(object sender, EventArgs e)
	{
		PostAutoRefresh("màn hình");
	}

	private void OnHardwareDataUpdated(string dataset)
	{
		PostAutoRefresh("dữ liệu web mới");
	}

	private void PostAutoRefresh(string why)
	{
		try
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				RequestAutoRefresh(why);
			}), DispatcherPriority.Background);
		}
		catch (Exception ex)
		{
			Diag.Silent("AutoRefresh.Post", ex);
		}
	}

	private async Task AskAreaConsentAsync()
	{
		try
		{
			if (AppSettings.ShareArea != "0")
			{
				AppSettings.ShareArea = "0";
			}
			await Task.CompletedTask;
		}
		catch (Exception ex)
		{
			Diag.Silent("AreaConsent", ex);
		}
	}

	private void RequestAutoRefresh(string why)
	{
		if (_autoDebounce != null && _firstLoadDone && WindowState != WindowState.Minimized && IsVisible)
		{
			if (_autoReason.Length == 0 || why != "định kỳ")
			{
				_autoReason = why;
			}
			_autoDebounce.Stop();
			_autoDebounce.Start();
		}
	}

	private async Task AutoRefreshAsync()
	{
		if (WindowState == WindowState.Minimized || !IsVisible)
		{
			return;
		}
		if (_autoRunning)
		{
			_autoAgain = true;
			return;
		}
		_autoRunning = true;
		try
		{
			do
			{
				_autoAgain = false;
				string why = ((_autoReason.Length > 0) ? _autoReason : "định kỳ");
				_autoReason = "";
				while (_loading || _rescanRunning || !_firstLoadDone)
				{
					await Task.Delay(500);
				}
				TimeSpan timeSpan = _autoThrottle.WaitBefore(DateTime.UtcNow);
				if (timeSpan > TimeSpan.Zero)
				{
					await Task.Delay(timeSpan);
				}
				_autoThrottle.MarkRun(DateTime.UtcNow);
				_lastAutoAt = DateTime.UtcNow;
				List<InfoRow> snapshot = _all;
				(string, List<InfoRow>) tuple = await Task.Run(() => (Sig: DeviceWatcherService.ComputeStorageSignature(), Rows: Collector.Collect()));
				if (_loading || snapshot != _all)
				{
					_autoAgain = true;
					continue;
				}
				if (tuple.Item2 == null || tuple.Item2.Count == 0)
				{
					break;
				}
				(_storageSignature, _) = tuple;
				ApplyFreshRows(snapshot, tuple.Item2, why);
				RunSelfHealAsync(0);
				_autoPeriodic?.Stop();
				_autoPeriodic?.Start();
			}
			while (_autoAgain);
		}
		catch (Exception ex)
		{
			Diag.Log("AutoRefresh", "Warn", "Tự cập nhật thông số lỗi: " + Diag.Reason(ex), ex);
		}
		finally
		{
			_autoRunning = false;
		}
	}

	private void RequestDeviceQuickRefresh()
	{
		if (!_firstLoadDone || WindowState == WindowState.Minimized || !IsVisible)
		{
			return;
		}
		if (_devQuick == null)
		{
			_devQuick = new DispatcherTimer(DispatcherPriority.Background)
			{
				Interval = TimeSpan.FromMilliseconds(700L)
			};
			_devQuick.Tick += (object? s, EventArgs e) =>
			{
				_devQuick.Stop();
				if (!StressBusy)
				{
					DeviceQuickRefreshAsync();
				}
			};
		}
		_devQuick.Stop();
		_devQuick.Start();
	}

	private async Task DeviceQuickRefreshAsync()
	{
		if (_devQuickRunning)
		{
			_devQuickAgain = true;
			return;
		}
		_devQuickRunning = true;
		try
		{
			do
			{
				_devQuickAgain = false;
				while (_loading || _autoRunning)
				{
					await Task.Delay(300);
				}
				List<InfoRow> snapshot = _all;
				List<InfoRow> list = await Task.Run(() => Collector.CollectSections(DeviceSections));
				if (_loading || snapshot != _all)
				{
					_devQuickAgain = true;
					continue;
				}
				if (list != null && list.Count != 0)
				{
					HashSet<string> pages = new HashSet<string>(DevicePages);
					ApplyFreshRows(snapshot, MergePages(snapshot, list.Where((InfoRow r) => r.Page != null && pages.Contains(r.Page)).ToList(), pages), "cắm / rút thiết bị");
					continue;
				}
				break;
			}
			while (_devQuickAgain);
		}
		catch (Exception ex)
		{
			Diag.Log("AutoRefresh", "Warn", "Quét nhanh thiết bị lỗi: " + Diag.Reason(ex), ex);
		}
		finally
		{
			_devQuickRunning = false;
		}
	}

	private static List<InfoRow> MergePages(List<InfoRow> all, List<InfoRow> fresh, HashSet<string> pages)
	{
		Dictionary<string, List<InfoRow>> dictionary = (from r in fresh
			group r by r.Page).ToDictionary((IGrouping<string, InfoRow> g) => g.Key ?? "", (IGrouping<string, InfoRow> g) => g.ToList());
		List<InfoRow> list = new List<InfoRow>(all.Count + fresh.Count);
		HashSet<string> hashSet = new HashSet<string>();
		foreach (InfoRow item in all)
		{
			if (item.Page != null && pages.Contains(item.Page))
			{
				if (hashSet.Add(item.Page) && dictionary.TryGetValue(item.Page, out var value))
				{
					list.AddRange(value);
				}
			}
			else
			{
				list.Add(item);
			}
		}
		foreach (KeyValuePair<string, List<InfoRow>> item2 in dictionary)
		{
			if (item2.Key.Length > 0 && !hashSet.Contains(item2.Key))
			{
				list.AddRange(item2.Value);
			}
		}
		return list;
	}

	private static string RowKey(InfoRow r)
	{
		return r.Section + "\u0001" + r.Field;
	}

	private void ApplyFreshRows(List<InfoRow> old, List<InfoRow> fresh, string why)
	{
		Dictionary<string, List<InfoRow>> dictionary = (from r in old
			where r.Page != null
			group r by r.Page).ToDictionary((IGrouping<string, InfoRow> g) => g.Key, (IGrouping<string, InfoRow> g) => g.ToList());
		Dictionary<string, List<InfoRow>> dictionary2 = (from r in fresh
			where r.Page != null
			group r by r.Page).ToDictionary((IGrouping<string, InfoRow> g) => g.Key, (IGrouping<string, InfoRow> g) => g.ToList());
		HashSet<string> hashSet = new HashSet<string>();
		HashSet<string> hashSet2 = new HashSet<string>();
		int num = 0;
		HashSet<string> hashSet3 = new HashSet<string>();
		foreach (KeyValuePair<string, List<InfoRow>> item in dictionary2)
		{
			if (!dictionary.TryGetValue(item.Key, out var value) || value.Count != item.Value.Count || !value.Select(RowKey).SequenceEqual(item.Value.Select(RowKey)))
			{
				hashSet2.Add(item.Key);
				hashSet3.Add(item.Key);
				continue;
			}
			hashSet.Add(item.Key);
			for (int num2 = 0; num2 < value.Count; num2++)
			{
				InfoRow infoRow = value[num2];
				InfoRow infoRow2 = item.Value[num2];
				if (infoRow.Live != null)
				{
					continue;
				}
				bool flag = false;
				if (!string.Equals(infoRow.Value, infoRow2.Value, StringComparison.Ordinal))
				{
					infoRow.Value = infoRow2.Value;
					flag = true;
				}
				if (!string.Equals(infoRow.State, infoRow2.State, StringComparison.Ordinal))
				{
					infoRow.State = infoRow2.State;
					flag = true;
				}
				if (!string.Equals(infoRow.Tip, infoRow2.Tip, StringComparison.Ordinal))
				{
					infoRow.Tip = infoRow2.Tip;
				}
				if (flag)
				{
					num++;
					if (!IsNoisyRow(infoRow))
					{
						hashSet3.Add(item.Key);
					}
				}
			}
		}
		foreach (string key in dictionary.Keys)
		{
			if (!dictionary2.ContainsKey(key))
			{
				hashSet2.Add(key);
				hashSet3.Add(key);
			}
		}
		if (hashSet2.Count == 0 && num == 0)
		{
			return;
		}
		Dictionary<string, int> dictionary3 = new Dictionary<string, int>();
		List<InfoRow> list = new List<InfoRow>(fresh.Count);
		foreach (InfoRow item2 in fresh)
		{
			if (item2.Page != null && hashSet.Contains(item2.Page))
			{
				dictionary3.TryGetValue(item2.Page, out var value2);
				list.Add(dictionary[item2.Page][value2]);
				dictionary3[item2.Page] = value2 + 1;
			}
			else
			{
				list.Add(item2);
			}
		}
		_all = list;
		foreach (string item3 in hashSet2)
		{
			if (dictionary2.ContainsKey(item3))
			{
				_pageCache[item3] = BuildEntry(list, item3);
			}
			else
			{
				_pageCache.Remove(item3);
			}
		}
		string[] array = new string[2] { "sto", "gpu" };
		foreach (string text in array)
		{
			if (hashSet3.Contains(text) && !hashSet2.Contains(text) && _pageCache.TryGetValue(text, out var value3))
			{
				value3.View = null;
			}
		}
		bool flag2 = TxtSearch.Text.Trim().Length > 0;
		if (!flag2 && (hashSet2.Contains(_page) || ((_page == "sto" || _page == "gpu") && hashSet3.Contains(_page))))
		{
			ShowPage(_page);
		}
		else if (_page == "sum" && !flag2)
		{
			UpdateQuickSpecs(show: true);
		}
		UpdateServiceTagBadge();
		List<string> list2 = (from k in hashSet3
			where !k.StartsWith("_")
			select (!_titles.TryGetValue(k, out var value4)) ? k : value4).Distinct().Take(4).ToList();
		if (list2.Count > 0)
		{
			TxtStatus.Text = $"Tự cập nhật lúc {DateTime.Now:HH:mm:ss} ({why}): " + string.Join(", ", list2);
		}
	}

	private static bool IsNoisyRow(InfoRow r)
	{
		string text = r.Field ?? "";
		if (text.IndexOf("Ngày / Giờ", StringComparison.OrdinalIgnoreCase) < 0 && text.IndexOf("Thời gian hoạt động", StringComparison.OrdinalIgnoreCase) < 0 && text.IndexOf("Uptime", StringComparison.OrdinalIgnoreCase) < 0 && text.IndexOf("trống", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return text.IndexOf("đang dùng", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	private async Task RunSelfHealAsync(int delaySeconds)
	{
		_ = 1;
		try
		{
			if (SelfHealService.AskConsent == null)
			{
				SelfHealService.AskConsent = AskHealConsentAsync;
			}
			if (!_healHooked)
			{
				_healHooked = true;
				SelfHealService.Healed += OnSelfHealed;
				Closed += (object? s, EventArgs e) =>
				{
					SelfHealService.Healed -= OnSelfHealed;
				};
			}
			if (delaySeconds > 0)
			{
				await Task.Delay(TimeSpan.FromSeconds(delaySeconds));
			}
			if (IsLoaded && !StressBusy)
			{
				await SelfHealService.RunChecksAsync(Collector.DiskDrives, ForceStorageRescanAsync);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.SelfHeal", ex);
		}
	}

	private async Task<IReadOnlyList<DiskDriveInfo>> ForceStorageRescanAsync()
	{
		TaskCompletionSource<IReadOnlyList<DiskDriveInfo>> tcs = new TaskCompletionSource<IReadOnlyList<DiskDriveInfo>>();
		await Dispatcher.InvokeAsync((Func<Task>)(async () =>
		{
			try
			{
				_storageSignature = null;
				await RescanStorageAsync();
				tcs.TrySetResult(Collector.DiskDrives);
			}
			catch (Exception exception)
			{
				tcs.TrySetException(exception);
			}
		}));
		return await tcs.Task;
	}

	private Task<bool> AskHealConsentAsync(string title, string message)
	{
		TaskCompletionSource<bool> tcs = new TaskCompletionSource<bool>();
		Dispatcher.BeginInvoke((Action)(() =>
		{
			try
			{
				MessageBoxResult messageBoxResult = AppDialog.Show(this, message, AppTelemetryService.DefaultAppName + " - " + title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
				tcs.TrySetResult(messageBoxResult == MessageBoxResult.Yes);
			}
			catch (Exception ex)
			{
				Diag.Silent("MainWindow.AskHealConsent", ex);
				tcs.TrySetResult(result: false);
			}
		}));
		return tcs.Task;
	}

	private void OnSelfHealed(SelfHealService.HealItem it)
	{
		try
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				TxtStatus.Text = (it.Fixed ? "\ud83d\udee0 Đã tự sửa lỗi: " : "⚠ Tự sửa lỗi chưa được: ") + it.Problem + (it.Fixed ? "" : (" - " + it.Action));
				if (it.Fixed && (it.Area == "sensor" || it.Area == "wmi"))
				{
					RequestAutoRefresh("sau khi tự sửa lỗi");
				}
			}));
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.OnSelfHealed", ex);
		}
	}

	private void SetFooterBattery(BatterySnapshot snap, string fallbackText)
	{
		if (snap != null && snap.HasBattery && snap.Percent >= 0)
		{
			BatIcon.Percentage = snap.Percent;
			BatIcon.IsCharging = snap.OnAc || snap.Charging;
			BatIcon.Visibility = Visibility.Visible;
			TxtBattery.Text = "(" + snap.FooterStateText + ")";
		}
		else
		{
			BatIcon.Visibility = Visibility.Collapsed;
			TxtBattery.Text = snap?.FooterText ?? fallbackText ?? "";
		}
	}

	[DllImport("user32.dll")]
	private static extern nint MonitorFromWindow(nint hwnd, uint flags);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetMonitorInfo(nint hMonitor, ref FitMonitorInfo info);

	private void InitWindowFit()
	{
		if (_fitHooked)
		{
			return;
		}
		_fitHooked = true;
		FitToCurrentMonitor(initial: true);
		DpiChanged += (object s, DpiChangedEventArgs e) =>
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				FitToCurrentMonitor(initial: false, force: true);
			}), DispatcherPriority.Background);
		};
		LocationChanged += (object? s, EventArgs e) =>
		{
			FitToCurrentMonitor(initial: false);
		};
		StateChanged += (object? s, EventArgs e) =>
		{
			ApplyMaxBounds();
		};
	}

	private void InitWorkspaceScroll()
	{
		if (_wsHooked || WorkspaceScroll == null || WorkspaceGrid == null)
		{
			return;
		}
		_wsHooked = true;
		WorkspaceScroll.SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			UpdateWorkspaceHeight();
		};
		WorkspaceScroll.PreviewMouseWheel += WorkspaceScroll_PreviewMouseWheel;
		foreach (UIElement child in WorkspaceGrid.Children)
		{
			if (child is FrameworkElement frameworkElement && Grid.GetRow(frameworkElement) < 4 && Grid.GetRowSpan(frameworkElement) == 1)
			{
				frameworkElement.SizeChanged += (object s, SizeChangedEventArgs e) =>
				{
					QueueWorkspaceHeight();
				};
			}
		}
		InfoCard.IsVisibleChanged += (object s, DependencyPropertyChangedEventArgs e) =>
		{
			QueueWorkspaceHeight();
		};
		UpdateWorkspaceHeight();
	}

	private void QueueWorkspaceHeight()
	{
		if (!_wsQueued)
		{
			_wsQueued = true;
			Dispatcher.BeginInvoke((Action)(() =>
			{
				_wsQueued = false;
				UpdateWorkspaceHeight();
			}), DispatcherPriority.Loaded);
		}
	}

	private void UpdateWorkspaceHeight()
	{
		try
		{
			if (WorkspaceScroll == null || WorkspaceGrid == null)
			{
				return;
			}
			double num = WorkspaceScroll.ViewportHeight;
			if (double.IsNaN(num) || num <= 0.0)
			{
				num = WorkspaceScroll.ActualHeight;
			}
			if (num <= 0.0)
			{
				return;
			}
			Thickness margin = WorkspaceGrid.Margin;
			double num2 = Math.Max(0.0, num - margin.Top - margin.Bottom);
			double num3 = 0.0;
			if (InfoCard.Visibility == Visibility.Visible)
			{
				double num4 = 0.0;
				for (int i = 0; i < 4 && i < WorkspaceGrid.RowDefinitions.Count; i++)
				{
					num4 += WorkspaceGrid.RowDefinitions[i].ActualHeight;
				}
				num3 = num4 + 320.0;
			}
			bool flag = (_wsScrolling = (_wsScrolling ? (num3 > num2 - 24.0) : (num3 > num2)));
			double num5 = (flag ? Math.Ceiling(num3) : num2);
			if (Math.Abs(WorkspaceGrid.Height - num5) > 0.5)
			{
				WorkspaceGrid.Height = num5;
			}
			if (!flag && WorkspaceScroll.VerticalOffset > 0.0)
			{
				WorkspaceScroll.ScrollToTop();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.WorkspaceHeight", ex);
		}
	}

	private void WorkspaceScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (!_wsScrolling || e.Handled || WorkspaceScroll.ScrollableHeight <= 0.0)
		{
			return;
		}
		bool flag = e.Delta < 0;
		DependencyObject dependencyObject = e.OriginalSource as DependencyObject;
		while (dependencyObject != null && dependencyObject != WorkspaceScroll)
		{
			if (dependencyObject is ScrollViewer { ScrollableHeight: >0.0 } scrollViewer)
			{
				if (flag ? (scrollViewer.VerticalOffset >= scrollViewer.ScrollableHeight - 0.5) : (scrollViewer.VerticalOffset <= 0.5))
				{
					break;
				}
				return;
			}
			dependencyObject = GetParentSafe(dependencyObject);
		}
		if (!(flag ? (WorkspaceScroll.VerticalOffset >= WorkspaceScroll.ScrollableHeight - 0.5) : (WorkspaceScroll.VerticalOffset <= 0.5)))
		{
			WorkspaceScroll.ScrollToVerticalOffset(WorkspaceScroll.VerticalOffset - (double)e.Delta / 3.0);
			e.Handled = true;
		}
	}

	private static DependencyObject GetParentSafe(DependencyObject d)
	{
		if (d is Visual || d is Visual3D)
		{
			return VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d);
		}
		return LogicalTreeHelper.GetParent(d);
	}

	private void ApplyMaxBounds()
	{
		if (WindowState == WindowState.Maximized)
		{
			MaxWidth = double.PositiveInfinity;
			MaxHeight = double.PositiveInfinity;
		}
		else
		{
			MaxWidth = (double.IsInfinity(_waW) ? double.PositiveInfinity : Math.Max(MinWidth, _waW));
			MaxHeight = (double.IsInfinity(_waH) ? double.PositiveInfinity : Math.Max(MinHeight, _waH));
		}
	}

	private void FitToCurrentMonitor(bool initial, bool force = false)
	{
		try
		{
			nint handle = new WindowInteropHelper(this).Handle;
			if (handle == IntPtr.Zero)
			{
				return;
			}
			nint num = MonitorFromWindow(handle, 2u);
			if (num == IntPtr.Zero || (!initial && !force && num == _fitMonitor))
			{
				return;
			}
			_fitMonitor = num;
			FitMonitorInfo info = new FitMonitorInfo
			{
				cbSize = Marshal.SizeOf(typeof(FitMonitorInfo))
			};
			if (GetMonitorInfo(num, ref info))
			{
				PresentationSource presentationSource = PresentationSource.FromVisual(this);
				Matrix matrix = ((presentationSource?.CompositionTarget != null) ? presentationSource.CompositionTarget.TransformFromDevice : Matrix.Identity);
				System.Windows.Point point = matrix.Transform(new System.Windows.Point(info.rcWork.Left, info.rcWork.Top));
				System.Windows.Point point2 = matrix.Transform(new System.Windows.Point(info.rcWork.Right, info.rcWork.Bottom));
				double num2 = point2.X - point.X;
				double num3 = point2.Y - point.Y;
				WindowFit.Result result = WindowFit.Compute(point.X, point.Y, num2, num3, (ActualWidth > 0.0) ? ActualWidth : Width, (ActualHeight > 0.0) ? ActualHeight : Height, double.IsNaN(Left) ? double.NaN : Left, double.IsNaN(Top) ? double.NaN : Top, initial);
				MinWidth = result.MinWidth;
				MinHeight = result.MinHeight;
				_waW = num2;
				_waH = num3;
				ApplyMaxBounds();
				if (WindowState == WindowState.Normal && result.Resized)
				{
					Width = result.Width;
					Height = result.Height;
					Left = result.Left;
					Top = result.Top;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.Fit", ex);
		}
	}

	private void BtnScale_Click(object sender, RoutedEventArgs e)
	{
		AppSettings.UiScale = AppSettings.UiScale switch
		{
			110 => 125, 
			100 => 110, 
			_ => 100, 
		};
		ApplyMainScale();
		FitToCurrentMonitor(initial: false, force: true);
	}

	private void MainWindow_PreviewScaleKeyDown(object sender, KeyEventArgs e)
	{
		if ((Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control)
		{
			return;
		}
		int uiScale = AppSettings.UiScale;
		if (e.Key == Key.D0 || e.Key == Key.NumPad0)
		{
			AppSettings.UiScale = 100;
		}
		else if (e.Key == Key.Add || e.Key == Key.OemPlus)
		{
			AppSettings.UiScale = ((uiScale == 100) ? 110 : 125);
		}
		else
		{
			if (e.Key != Key.Subtract && e.Key != Key.OemMinus)
			{
				return;
			}
			AppSettings.UiScale = ((uiScale == 125) ? 110 : 100);
		}
		ApplyMainScale();
		FitToCurrentMonitor(initial: false, force: true);
		e.Handled = true;
	}

	private void SetSensorsFast(bool on)
	{
		if (on)
		{
			if (_sensorFast == null)
			{
				_sensorFast = App.Sensors?.AcquireFast();
			}
		}
		else
		{
			_sensorFast?.Dispose();
			_sensorFast = null;
		}
	}

	private void UpdateSamplingPolicy()
	{
		bool flag = WindowState == WindowState.Minimized || !IsVisible;
		if (_stress != null && _stress.IsVisible)
		{
			flag = false;
		}
		SystemMetricService.SetPowerSaving(flag);
		if (flag)
		{
			_glance?.Stop();
		}
		else if (_glance != null && !_glance.IsEnabled)
		{
			_glance.Start();
			UpdateGlance();
		}
		SetSensorsFast(!flag && _liveRows.Any((InfoRow r) => !r.LiveLight));
		if (SensorsPage != null && SensorsPage.Visibility == Visibility.Visible)
		{
			if (flag)
			{
				SensorsPage.Stop();
			}
			else
			{
				SensorsPage.Start();
			}
		}
		if (!_samplingStarted)
		{
			return;
		}
		if (flag)
		{
			_batTimer.Stop();
		}
		else if (!_batTimer.IsEnabled)
		{
			_batTimer.Start();
			if (!_loading)
			{
				RefreshBatteryAsync(force: false);
			}
		}
	}

	private void ApplyMainScale()
	{
		if (MainRoot != null && BtnScale != null)
		{
			int uiScale = AppSettings.UiScale;
			MainRoot.LayoutTransform = ((uiScale == 100) ? Transform.Identity : new ScaleTransform((double)uiScale / 100.0, (double)uiScale / 100.0));
			BtnScale.Content = uiScale + "%";
		}
	}

	public void ApplyUiScaleFromSettings()
	{
		ApplyMainScale();
		FitToCurrentMonitor(initial: false, force: true);
	}

	private void RecordThermalEvents(SensorReading cpuHot)
	{
		if (cpuHot != null && Math.Round(cpuHot.Value) >= 95.0)
		{
			double num = Math.Round(cpuHot.Value);
			if (_cpuPeak < num)
			{
				_cpuPeak = num;
			}
			Diag.RecordEvent("cpu-temp", "Nhiệt độ", $"Nhiệt độ CPU chạm {_cpuPeak:0} °C (Ngưỡng ghi nhận >= {95.0:0} °C)");
		}
		else
		{
			Diag.EndEvent("cpu-temp");
			_cpuPeak = 0.0;
		}
		ThrottleStatus current = CpuThermal.Current;
		if (current.Active)
		{
			Diag.RecordEvent("prochot", "Thermal Throttling", "Thermal Throttling được kích hoạt: " + current.Trigger);
		}
		else
		{
			Diag.EndEvent("prochot");
		}
	}

	private void OnSystemMetricsUpdated()
	{
		if (Interlocked.Exchange(ref _metricPending, 1) == 1)
		{
			return;
		}
		Dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)(() =>
		{
			Interlocked.Exchange(ref _metricPending, 0);
			if (WindowState != WindowState.Minimized && IsVisible)
			{
				_glanceByMetricAt = Environment.TickCount64;
				UpdateGlance();
			}
		}));
	}

	private void OnGlanceTimerTick()
	{
		if (WindowState != WindowState.Minimized && IsVisible && Environment.TickCount64 - _glanceByMetricAt >= 2500)
		{
			UpdateGlance();
		}
	}

	private void SetHudDual(bool dual)
	{
		if (_hudDual != dual)
		{
			_hudDual = dual;
			if (dual)
			{
				ColHudDgpu.Width = new GridLength(1.0, GridUnitType.Star);
				ColHudRam.Width = new GridLength(150.0);
				ColHudTemp.Width = new GridLength(150.0);
				ChipDgpuCard.Visibility = Visibility.Visible;
				ChipGpuIcon.Source = Icons.Get("igpu");
				ChipGpuLbl.Text = LanguageManager.Translate("GPU Onboard");
				ChipGpuBar.SetResourceReference(Control.ForegroundProperty, "LoadBrush");
				ChipRamLbl.Text = "RAM";
				ChipTempLbl.Text = LanguageManager.Translate("Nhiệt độ");
			}
			else
			{
				ColHudDgpu.Width = new GridLength(0.0);
				ColHudRam.Width = new GridLength(1.0, GridUnitType.Star);
				ColHudTemp.Width = new GridLength(1.0, GridUnitType.Star);
				ChipDgpuCard.Visibility = Visibility.Collapsed;
				ChipGpuIcon.Source = Icons.Get("gpu");
				ChipGpuLbl.Text = LanguageManager.Translate("GPU đang dùng");
				ChipGpuBar.SetResourceReference(Control.ForegroundProperty, "FanBrush");
				ChipGpuLive.Visibility = Visibility.Collapsed;
				ChipRamLbl.Text = LanguageManager.Translate("RAM đang dùng");
				ChipTempLbl.Text = LanguageManager.Translate("Nhiệt độ");
			}
			ColHudTemp.Width = new GridLength(0.0);
			if (_hudBat == true)
			{
				ColHudBat.Width = (dual ? new GridLength(150.0) : new GridLength(1.0, GridUnitType.Star));
			}
			ChipRamSub.Visibility = (dual ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private static void SetLiveLine(TextBlock tb, string text)
	{
		string text2 = (tb.Text = LanguageManager.Translate(text ?? ""));
		tb.ToolTip = (string.IsNullOrEmpty(text2) ? null : text2);
		tb.Visibility = (string.IsNullOrEmpty(text2) ? Visibility.Collapsed : Visibility.Visible);
	}

	private static string BuildGpuLiveText(GpuInfo g, bool tempFirst = false)
	{
		if (g == null)
		{
			return "";
		}
		List<string> list = new List<string>(3);
		string text = null;
		if (g.GpuTemperatureC.HasValue && g.GpuTemperatureC.Value > 0.0 && g.GpuTemperatureC.Value < 150.0)
		{
			text = Math.Round(g.GpuTemperatureC.Value).ToString("0", CultureInfo.InvariantCulture) + " °C";
		}
		if (tempFirst && text != null)
		{
			list.Add("Core " + text);
		}
		if (g.GraphicsClockMhz.HasValue && g.GraphicsClockMhz.Value > 0.0)
		{
			list.Add(Math.Round(g.GraphicsClockMhz.Value).ToString("0", CultureInfo.InvariantCulture) + " MHz");
		}
		if (!tempFirst && text != null)
		{
			list.Add(text);
		}
		if (g.CurrentPowerWatts.HasValue && g.CurrentPowerWatts.Value > 0.5)
		{
			list.Add(g.CurrentPowerWatts.Value.ToString("0", CultureInfo.InvariantCulture) + " W");
		}
		return string.Join(" • ", list);
	}

	private void UpdateGpuHud(SystemMetricsSnapshot met, SensorReading[] snap, SensorService sensors)
	{
		GpuInfo gpuInfo = null;
		GpuInfo gpuInfo2 = null;
		try
		{
			IReadOnlyList<GpuInfo> readOnlyList = _gpuCollector?.Gpus;
			if (readOnlyList != null)
			{
				GpuInfo[] array = readOnlyList.ToArray();
				foreach (GpuInfo gpuInfo3 in array)
				{
					if (gpuInfo3.IsDedicatedGpu)
					{
						if (gpuInfo2 == null)
						{
							gpuInfo2 = gpuInfo3;
						}
					}
					else if (gpuInfo == null)
					{
						gpuInfo = gpuInfo3;
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.GpuHud.Enum", ex);
		}
		GpuLoadInfo gpuLoadInfo = null;
		GpuLoadInfo gpuLoadInfo2 = null;
		if (met.GpuReady && met.Gpus != null)
		{
			GpuLoadInfo[] gpus = met.Gpus;
			foreach (GpuLoadInfo gpuLoadInfo3 in gpus)
			{
				if (gpuLoadInfo3.Integrated)
				{
					if (gpuLoadInfo == null)
					{
						gpuLoadInfo = gpuLoadInfo3;
					}
				}
				else if (gpuLoadInfo2 == null)
				{
					gpuLoadInfo2 = gpuLoadInfo3;
				}
			}
		}
		bool flag = (gpuInfo != null && gpuInfo2 != null) || (gpuLoadInfo != null && gpuLoadInfo2 != null);
		SetHudDual(flag);
		if (flag)
		{
			UpdateDualGpuHud(gpuInfo, gpuInfo2, gpuLoadInfo, gpuLoadInfo2);
			return;
		}
		if (met.GpuReady && met.Gpus != null && met.Gpus.Length != 0)
		{
			double num = Math.Max(0.0, Math.Min(100.0, met.Gpus[0].LoadPercent));
			ChipGpuVal.Text = Math.Round(num).ToString("0", CultureInfo.InvariantCulture) + "%";
			ChipGpuBar.Value = num;
			ChipGpuSub.Text = met.Gpus[0].Name;
			ChipGpuSub.ToolTip = met.Gpus[0].Name;
			return;
		}
		SensorReading sensorReading = null;
		string[] array2 = new string[2] { "GPU Core", "D3D 3D" };
		foreach (string b in array2)
		{
			foreach (SensorReading sensorReading2 in snap)
			{
				if (sensorReading2.Kind == SensorKind.Load && sensorReading2.HardwareType != null && sensorReading2.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase) && string.Equals(sensorReading2.Name, b, StringComparison.OrdinalIgnoreCase) && (sensorReading == null || sensorReading2.Value > sensorReading.Value))
				{
					sensorReading = sensorReading2;
				}
			}
			if (sensorReading != null)
			{
				break;
			}
		}
		if (sensorReading != null)
		{
			double value = Math.Max(0.0, Math.Min(100.0, sensorReading.Value));
			ChipGpuVal.Text = value.ToString("0") + "%";
			ChipGpuBar.Value = value;
			ChipGpuSub.Text = (string.IsNullOrEmpty(sensorReading.Hardware) ? LanguageManager.Translate("Tổng tải GPU") : sensorReading.Hardware);
		}
		else
		{
			ChipGpuVal.Text = "N/A";
			ChipGpuBar.Value = 0.0;
			ChipGpuSub.Text = LanguageManager.Translate(sensors.EngineReady ? "Không đọc được tải GPU" : "Đang khởi tạo cảm biến...");
		}
	}

	private void UpdateDualGpuHud(GpuInfo gi, GpuInfo gd, GpuLoadInfo li, GpuLoadInfo ld)
	{
		string text;
		if (gi != null && !string.IsNullOrWhiteSpace(gi.Name))
		{
			text = gi.Name;
		}
		else
		{
			text = ((li != null) ? li.Name : "");
		}
		double num = li?.LoadPercent ?? ((gi != null && gi.GpuLoadPercentageSource != DataSource.Unknown) ? gi.GpuLoadPercentage : double.NaN);
		if (!double.IsNaN(num))
		{
			num = Math.Max(0.0, Math.Min(100.0, num));
		}
		ChipGpuVal.Text = MeasuredText.HudPercent(num);
		ChipGpuBar.Value = (double.IsNaN(num) ? 0.0 : num);
		string text2 = "";
		if (gi != null)
		{
			if (gi.SharedMemoryUsedBytesSource != DataSource.Unknown && gi.SharedMemoryUsedBytes != 0)
			{
				text2 = GpuTabViewModel.FormatGb(gi.SharedMemoryUsedBytes) + " " + LanguageManager.Translate("RAM chia sẻ");
			}
			else if (gi.SharedMemoryTotalBytes != 0)
			{
				text2 = LanguageManager.Translate("RAM chia sẻ tối đa") + " " + GpuTabViewModel.FormatGb(gi.SharedMemoryTotalBytes);
			}
		}
		string text3 = SystemMetricService.ShortGpuName(text);
		ChipGpuSub.Text = ((text2.Length > 0) ? (text3 + " • " + text2) : text3);
		ChipGpuSub.ToolTip = text;
		SetLiveLine(ChipGpuLive, BuildGpuLiveText(gi));
		string text4;
		if (gd != null && !string.IsNullOrWhiteSpace(gd.Name))
		{
			text4 = gd.Name;
		}
		else
		{
			text4 = ((ld != null) ? ld.Name : "");
		}
		double val = ld?.LoadPercent ?? ((gd != null && gd.GpuLoadPercentageSource != DataSource.Unknown) ? gd.GpuLoadPercentage : 0.0);
		val = Math.Max(0.0, Math.Min(100.0, val));
		string a = gd?.PowerStateDescription;
		bool flag = string.Equals(a, "Idle / Telemetry Suspended", StringComparison.Ordinal);
		bool flag2 = gd != null && gd.CurrentPowerWatts.HasValue && gd.CurrentPowerWatts.Value <= 0.5;
		bool flag3 = ld == null && !string.Equals(a, "Active", StringComparison.Ordinal) && !string.Equals(a, "Initializing", StringComparison.Ordinal);
		bool flag4 = (gd != null && gd.IsPowerSaving) || (val < 0.5 && (flag | flag2 | flag3));
		bool num2 = gd?.IsDriverMissing ?? false;
		string text5 = "";
		if (gd != null && gd.DedicatedMemoryTotalBytes != 0)
		{
			text5 = ((gd.DedicatedMemoryUsedBytesSource != DataSource.Unknown && gd.DedicatedMemoryUsedBytes != 0) ? (GpuTabViewModel.FormatGb(gd.DedicatedMemoryUsedBytes) + " / " + GpuTabViewModel.FormatGb(gd.DedicatedMemoryTotalBytes) + " VRAM") : (GpuTabViewModel.FormatGb(gd.DedicatedMemoryTotalBytes) + " VRAM"));
		}
		string text6 = SystemMetricService.ShortGpuName(text4);
		ChipDgpuSub.Text = ((text5.Length > 0) ? (text6 + " • " + text5) : text6);
		ChipDgpuSub.ToolTip = text4;
		if (num2)
		{
			ChipDgpuVal.FontFamily = (System.Windows.Media.FontFamily)FindResource("TipFont");
			ChipDgpuVal.FontSize = 12.5;
			ChipDgpuVal.Text = LanguageManager.Translate("⚠\ufe0f Chưa cài Driver");
			ChipDgpuVal.ToolTip = LanguageManager.Translate("⚠\ufe0f Chưa cài Driver (Chạy driver cơ bản Windows)");
			ChipDgpuBar.Value = 0.0;
			SetLiveLine(ChipDgpuLive, "Đang chạy driver hiển thị cơ bản của Windows");
		}
		else if (flag4)
		{
			ChipDgpuVal.FontFamily = (System.Windows.Media.FontFamily)FindResource("TipFont");
			ChipDgpuVal.FontSize = 13.0;
			ChipDgpuVal.Text = LanguageManager.Translate("\ud83d\udca4 Đang ngủ (Tiết kiệm pin)");
			ChipDgpuVal.ToolTip = ((gd != null && !string.IsNullOrEmpty(gd.StatusText)) ? LanguageManager.Translate(gd.StatusText) : null);
			ChipDgpuBar.Value = 0.0;
			GpuTileResult gpuTileTemperature = App.Sensors.GetGpuTileTemperature();
			SetLiveLine(ChipDgpuLive, (gpuTileTemperature.Discrete && gpuTileTemperature.HasLastKnown && gpuTileTemperature.Asleep) ? (gpuTileTemperature.Text + " • Ngắt điện (D3 Cold) • tự bật khi cần") : "Ngắt điện (D3 Cold) • tự bật khi cần");
		}
		else
		{
			ChipDgpuVal.ClearValue(TextBlock.FontFamilyProperty);
			ChipDgpuVal.ClearValue(TextBlock.FontSizeProperty);
			ChipDgpuVal.ToolTip = null;
			ChipDgpuVal.Text = Math.Round(val).ToString("0", CultureInfo.InvariantCulture) + "%";
			ChipDgpuBar.Value = val;
			SetLiveLine(ChipDgpuLive, BuildGpuLiveText(gd, tempFirst: true));
		}
	}

	private void OnSensorsStateChanged(object sender, PropertyChangedEventArgs e)
	{
		if (_gpuShutdown)
		{
			return;
		}
		try
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				try
				{
					if (IsLoaded && !_gpuShutdown)
					{
						UpdateGlance();
					}
				}
				catch (Exception ex2)
				{
					Diag.Silent("MainWindow.OnSensorsStateChanged.UI", ex2);
				}
			}), DispatcherPriority.Background);
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.OnSensorsStateChanged", ex);
		}
	}

	private void BuildGpuTempProbes(out GpuTempProbe dProbe, out GpuTempProbe iProbe)
	{
		dProbe = null;
		iProbe = null;
		try
		{
			IReadOnlyList<GpuInfo> readOnlyList = _gpuCollector?.Gpus;
			if (readOnlyList == null)
			{
				return;
			}
			GpuInfo[] array = readOnlyList.ToArray();
			foreach (GpuInfo gpuInfo in array)
			{
				GpuTempProbe gpuTempProbe = new GpuTempProbe
				{
					Name = (gpuInfo.Name ?? ""),
					Vendor = (gpuInfo.VendorName ?? "")
				};
				if (gpuInfo.GpuTemperatureC.HasValue && gpuInfo.GpuTemperatureC.Value > 0.0 && gpuInfo.GpuTemperatureC.Value < 150.0)
				{
					gpuTempProbe.Celsius = gpuInfo.GpuTemperatureC.Value;
				}
				if (gpuInfo.IsDedicatedGpu)
				{
					if (dProbe == null)
					{
						gpuTempProbe.Asleep = gpuInfo.IsPowerSaving || string.Equals(gpuInfo.PowerStateDescription, "Idle / Telemetry Suspended", StringComparison.Ordinal);
						dProbe = gpuTempProbe;
					}
				}
				else if (iProbe == null)
				{
					iProbe = gpuTempProbe;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.BuildGpuTempProbes", ex);
		}
	}

	private void UpdateGlance()
	{
		try
		{
			SensorService sensors = App.Sensors;
			SensorReading[] array = sensors.Latest ?? new SensorReading[0];
			SystemMetricsSnapshot snapshot = SystemMetricService.GetSnapshot();
			double num;
			if (snapshot.CpuReady)
			{
				num = snapshot.CpuLoadPercent;
			}
			else
			{
				num = (sensors.EngineReady ? sensors.CpuLoad : double.NaN);
			}
			ChipCpuVal.Text = MeasuredText.HudPercent(num);
			ChipCpuBar.Value = (double.IsNaN(num) ? 0.0 : Math.Max(0.0, Math.Min(100.0, num)));
			double num2 = ((snapshot.CpuReady && snapshot.CpuClockGhz > 0.0) ? snapshot.CpuClockGhz : 0.0);
			SensorReading[] array2;
			if (num2 <= 0.0)
			{
				array2 = array;
				foreach (SensorReading sensorReading in array2)
				{
					if (sensorReading.Kind == SensorKind.Clock && sensorReading.HardwareType == "Cpu" && sensorReading.Name != null && sensorReading.Name.IndexOf("Bus", StringComparison.OrdinalIgnoreCase) < 0 && sensorReading.Value > num2 * 1000.0)
					{
						num2 = sensorReading.Value / 1000.0;
					}
				}
			}
			ChipCpuSub.Text = ((num2 > 0.0) ? (LanguageManager.T("ClockSpeed") + ": " + MeasuredText.UiNum(num2, "0.00") + " GHz") : (LanguageManager.T("ClockSpeed") + ": -- GHz"));
			if (TxtFooterCpu != null)
			{
				TxtFooterCpu.Text = ((num2 > 0.0) ? $"CPU: {MeasuredText.HudPercent(num)} · {MeasuredText.UiNum(num2, "0.00")} GHz" : ("CPU: " + MeasuredText.HudPercent(num)));
			}
			Native.MEMORYSTATUSEX m = new Native.MEMORYSTATUSEX
			{
				dwLength = (uint)Marshal.SizeOf<Native.MEMORYSTATUSEX>()
			};
			if (Native.GlobalMemoryStatusEx(ref m) && m.ullTotalPhys != 0)
			{
				double num3 = (double)m.ullTotalPhys / 1073741824.0;
				double num4 = (double)(m.ullTotalPhys - m.ullAvailPhys) / 1073741824.0;
				ChipRamVal.Text = m.dwMemoryLoad + "%";
				ChipRamBar.Value = m.dwMemoryLoad;
				ChipRamSub.Text = num4.ToString("0.0") + " / " + num3.ToString("0.0") + " GB";
			}
			SensorReading sensorReading2 = null;
			array2 = array;
			foreach (SensorReading sensorReading3 in array2)
			{
				if (sensorReading3.Kind == SensorKind.Temperature && !(sensorReading3.HardwareType != "Cpu") && !(sensorReading3.Value <= 0.0) && !(sensorReading3.Value > 150.0) && !TempScale.IsThresholdName(sensorReading3.Name) && (sensorReading2 == null || sensorReading3.Value > sensorReading2.Value))
				{
					sensorReading2 = sensorReading3;
				}
			}
			BuildGpuTempProbes(out var dProbe, out var iProbe);
			HudTempResult displayTemperature = sensors.GetDisplayTemperature(dProbe, iProbe, double.IsNaN(num) ? (-1.0) : num, snapshot.CpuReady ? snapshot.CpuClockGhz : 0.0);
			CpuTempResult cpu = displayTemperature.Cpu;
			ChipTempVal.Text = LanguageManager.Translate(displayTemperature.TempText);
			ChipTempSub.Text = LanguageManager.Translate(displayTemperature.SourceLine);
			ChipTempSub.ToolTip = LanguageManager.Translate(string.IsNullOrEmpty(displayTemperature.Tooltip) ? displayTemperature.SourceLine : displayTemperature.Tooltip);
			ChipTempVal.ToolTip = ChipTempSub.ToolTip;
			SetLiveLine(ChipTempLive, displayTemperature.DetailLine);
			if (displayTemperature.Available)
			{
				double celsius = displayTemperature.Celsius;
				ChipTempVal.Foreground = TempScale.BrushOf(celsius);
				ChipTempBar.Value = Math.Max(0.0, Math.Min(100.0, celsius));
				ChipTempBar.Foreground = TempScale.BrushOf(celsius);
				if (sensorReading2 == null && cpu.Available && cpu.Tier != 4)
				{
					sensorReading2 = new SensorReading
					{
						Kind = SensorKind.Temperature,
						HardwareType = "Cpu",
						Hardware = cpu.Source,
						Name = cpu.Detail,
						Value = cpu.Celsius
					};
				}
			}
			else
			{
				ChipTempVal.ClearValue(TextBlock.ForegroundProperty);
				ChipTempBar.Value = 0.0;
			}
			UpdateGpuHud(snapshot, array, sensors);
			SetFooterBattery(BatteryService.Latest, sensors.BatteryText);
			UpdateBatteryHud(BatteryService.Latest);
			RecordThermalEvents(sensorReading2);
			RefreshLive();
		}
		catch (Exception ex)
		{
			Diag.Log("MainWindow", "Warn", "Quick glance lỗi: " + ex.Message, ex);
		}
	}

	public void OpenGpuVramAutoMax()
	{
		GpuVramAutoMaxWindow.ConfirmAndRun(this);
	}

	private void InitGpuModule()
	{
		try
		{
			GpuScroll.DataContext = this;
			UpdateGpuViewState();
			_gpuCollector = new GpuCollector();
			_gpuCollector.Enumerated += OnGpuEnumerated;
			_gpuCollector.AdaptersChanged += OnGpuAdaptersChanged;
			Closed += (object? s, EventArgs e) =>
			{
				ShutdownGpuModule();
			};
			App.Sensors.GpuProbeProvider = () =>
			{
				BuildGpuTempProbes(out var dProbe, out var iProbe);
				return new GpuTempProbe[2] { dProbe, iProbe };
			};
			App.Sensors.PropertyChanged += OnSensorsStateChanged;
			_gpuCollector.Start();
		}
		catch (Exception ex)
		{
			_gpuListReady = true;
			UpdateGpuViewState();
			Diag.Log("MainWindow", "Warn", "Khởi tạo module GPU lỗi: " + Diag.Reason(ex), ex);
		}
	}

	private void OnGpuEnumerated(object sender, EventArgs e)
	{
		try
		{
			Dispatcher.BeginInvoke(new Action(ApplyGpuList));
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.Catch", ex);
		}
	}

	private void ApplyGpuList()
	{
		if (_gpuShutdown || _gpuCollector == null)
		{
			return;
		}
		try
		{
			foreach (GpuTabViewModel gpuTab in GpuTabs)
			{
				gpuTab.Dispose();
			}
			GpuTabs.Clear();
			foreach (GpuInfo item in _gpuCollector.Gpus.OrderBy((GpuInfo x) => x.IsDedicatedGpu ? 1 : 0))
			{
				GpuTabs.Add(new GpuTabViewModel(item));
			}
			if (GpuTabs.Count > 0)
			{
				GpuTabControl.SelectedItem = GpuTabViewModel.PickDefault(GpuTabs);
			}
		}
		catch (Exception ex)
		{
			Diag.Log("MainWindow", "Warn", "Nạp danh sách GPU lỗi: " + Diag.Reason(ex), ex);
		}
		_gpuListReady = true;
		UpdateGpuViewState();
		if (_page == "gpu")
		{
			TxtCount.Text = GpuTabViewModel.CountText(GpuTabs.Count);
		}
	}

	private void OnGpuDevicesChanged()
	{
		try
		{
			_gpuCollector?.RefreshAdapters();
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.OnGpuDevicesChanged", ex);
		}
	}

	private void OnGpuAdaptersChanged(object sender, GpuAdaptersChangedEventArgs e)
	{
		try
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				ApplyGpuDelta(e);
			}));
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.Catch", ex);
		}
	}

	private void ApplyGpuDelta(GpuAdaptersChangedEventArgs e)
	{
		if (_gpuShutdown || _gpuCollector == null || e == null)
		{
			return;
		}
		try
		{
			GpuTabViewModel gpuTabViewModel = GpuTabControl.SelectedItem as GpuTabViewModel;
			bool flag = GpuTabs.Any((GpuTabViewModel t) => t.Gpu.IsDedicatedGpu);
			foreach (GpuInfo gone in e.Removed)
			{
				GpuTabViewModel gpuTabViewModel2 = GpuTabs.FirstOrDefault((GpuTabViewModel t) => t.Gpu == gone);
				if (gpuTabViewModel2 != null)
				{
					GpuTabs.Remove(gpuTabViewModel2);
					try
					{
						gpuTabViewModel2.Dispose();
					}
					catch (Exception ex)
					{
						Diag.Silent("MainWindow.Catch", ex);
					}
					if (gpuTabViewModel2 == gpuTabViewModel)
					{
						gpuTabViewModel = null;
					}
				}
			}
			foreach (GpuInfo add in e.Added)
			{
				if (GpuTabs.Any((GpuTabViewModel t) => t.Gpu == add))
				{
					continue;
				}
				int index = GpuTabs.Count;
				if (!add.IsDedicatedGpu)
				{
					for (int num = 0; num < GpuTabs.Count; num++)
					{
						if (GpuTabs[num].Gpu.IsDedicatedGpu)
						{
							index = num;
							break;
						}
					}
				}
				GpuTabs.Insert(index, new GpuTabViewModel(add));
			}
			bool flag2 = !flag && GpuTabs.Any((GpuTabViewModel t) => t.Gpu.IsDedicatedGpu);
			if (GpuTabs.Count > 0 && ((gpuTabViewModel == null || GpuTabControl.SelectedIndex < 0) | flag2))
			{
				GpuTabControl.SelectedItem = GpuTabViewModel.PickDefault(GpuTabs);
			}
		}
		catch (Exception ex2)
		{
			Diag.Log("MainWindow", "Warn", "Cập nhật tab GPU khi cắm/rút lỗi: " + Diag.Reason(ex2), ex2);
		}
		_gpuListReady = true;
		UpdateGpuViewState();
		if (_page == "gpu")
		{
			TxtCount.Text = GpuTabViewModel.CountText(GpuTabs.Count);
		}
	}

	private void UpdateGpuViewState()
	{
		bool flag = GpuTabs.Count > 0;
		GpuTabControl.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		GpuEmpty.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
		GpuEmpty.Text = LanguageManager.Translate(_gpuListReady ? "Không phát hiện card đồ họa vật lý nào (đã bỏ qua card ảo / Microsoft Basic Render)." : "Đang nhận diện card đồ họa...");
		GpuSelector.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void ShowGpuView(bool on)
	{
		GpuScroll.Visibility = ((!on) ? Visibility.Collapsed : Visibility.Visible);
		if (on)
		{
			InfoCard.Visibility = Visibility.Collapsed;
			GlancePanel.Visibility = Visibility.Collapsed;
			UpdateGpuViewState();
			TxtCount.Text = GpuTabViewModel.CountText(GpuTabs.Count);
		}
	}

	internal void ShutdownGpuModule()
	{
		_gpuShutdown = true;
		try
		{
			App.Sensors.PropertyChanged -= OnSensorsStateChanged;
			App.Sensors.GpuProbeProvider = null;
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.Catch", ex);
		}
		try
		{
			if (_gpuCollector != null)
			{
				_gpuCollector.Enumerated -= OnGpuEnumerated;
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("MainWindow.Catch", ex2);
		}
		try
		{
			if (_gpuCollector != null)
			{
				_gpuCollector.AdaptersChanged -= OnGpuAdaptersChanged;
			}
		}
		catch (Exception ex3)
		{
			Diag.Silent("MainWindow.Catch", ex3);
		}
		foreach (GpuTabViewModel gpuTab in GpuTabs)
		{
			try
			{
				gpuTab.Dispose();
			}
			catch (Exception ex4)
			{
				Diag.Silent("MainWindow.Catch", ex4);
			}
		}
		try
		{
			if (_gpuCollector != null)
			{
				_gpuCollector.Dispose();
			}
		}
		catch (Exception ex5)
		{
			Diag.Silent("MainWindow.Catch", ex5);
		}
	}

	private void ShowStorageView(bool on)
	{
		InfoCard.Visibility = (on ? Visibility.Collapsed : Visibility.Visible);
		StorageScroll.Visibility = ((!on) ? Visibility.Collapsed : Visibility.Visible);
		GlancePanel.Visibility = (on ? Visibility.Collapsed : ((!ShouldShowGlance()) ? Visibility.Collapsed : Visibility.Visible));
		if (on)
		{
			BindStorage();
		}
	}

	private void BindStorage()
	{
		IReadOnlyList<DiskDriveInfo> drives = Collector.DiskDrives ?? new DiskDriveInfo[0];
		if (drives != _stoSource)
		{
			_stoSource = drives;
			IEnumerable<DiskViewModel> obj = DiskTabs.ItemsSource as IEnumerable<DiskViewModel>;
			Dictionary<int, DiskViewModel> running = ((obj != null) ? obj.Where((DiskViewModel x) => x.IsBenchmarking).ToDictionary((DiskViewModel x) => x.Index) : null) ?? new Dictionary<int, DiskViewModel>();
			foreach (int item in _benchCache.Keys.Where((int k) => !drives.Any((DiskDriveInfo x) => x.Index == k)).ToList())
			{
				_benchCache.Remove(item);
			}
			List<DiskViewModel> list = drives.Select((DiskDriveInfo d) => (!running.TryGetValue(d.Index, out var value2)) ? new DiskViewModel(d) : value2).ToList();
			foreach (DiskViewModel item2 in list)
			{
				if (!running.ContainsKey(item2.Index))
				{
					if (_benchCache.TryGetValue(item2.Index, out var value))
					{
						item2.BenchReadSpeed = value.Read;
						item2.BenchWriteSpeed = value.Write;
						item2.BenchStatusMessage = value.Status;
						item2.SelectedFileSizeMB = value.SizeMB;
						item2.SelectedDriveLetter = value.Drive;
					}
					else
					{
						item2.SelectedDriveLetter = PickBenchVolume(item2, item2.SelectedFileSizeBytes + new DiskBenchOptions().FreeSpaceMargin) ?? item2.SelectedDriveLetter;
					}
				}
			}
			DiskTabs.ItemsSource = list;
			DiskTabs.SelectedItem = list.FirstOrDefault((DiskViewModel v) => v.Index == _stoSelectedDisk) ?? list.FirstOrDefault();
		}
		bool flag = drives.Count > 0;
		DiskTabs.Visibility = ((drives.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		DiskDetail.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		StorageEmpty.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
		TxtCount.Text = LanguageManager.T((drives.Count == 1) ? "hdr.drives.1" : "hdr.drives", drives.Count);
	}

	private void DiskTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (DiskTabs.SelectedItem is DiskViewModel diskViewModel)
		{
			_stoSelectedDisk = diskViewModel.Index;
			Visibility visibility = ((!diskViewModel.ShowNormalizedColumns) ? Visibility.Collapsed : Visibility.Visible);
			DataGridTextColumn colCurrent = ColCurrent;
			DataGridTextColumn colWorst = ColWorst;
			Visibility visibility2 = (ColThreshold.Visibility = visibility);
			Visibility visibility4 = (colWorst.Visibility = visibility2);
			colCurrent.Visibility = visibility4;
			StorageScroll.ScrollToTop();
		}
	}

	private void SmartGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (!e.Handled)
		{
			e.Handled = true;
			StorageScroll.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
			{
				RoutedEvent = UIElement.MouseWheelEvent,
				Source = sender
			});
		}
	}

	private void SpecCheck_RequestNavigate(object sender, RequestNavigateEventArgs e)
	{
		e.Handled = true;
		string url = e.Uri?.AbsoluteUri ?? "";
		if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
		{
			Task.Run(() => LaunchBrowser(url));
		}
	}

	private async void SpecCopy_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			SpecItem specItem = (sender as FrameworkElement)?.DataContext as SpecItem;
			if (specItem == null && sender is MenuItem { Parent: ContextMenu parent })
			{
				specItem = (parent.PlacementTarget as FrameworkElement)?.DataContext as SpecItem;
			}
			if (specItem != null && !specItem.IsEmpty)
			{
				await CopyTextAsync(specItem.Value, "Đã sao chép " + specItem.Label + ": " + Short(specItem.Value));
			}
		}
		catch (Exception ex)
		{
			TxtStatus.Text = L("Lỗi sao chép: ", "Copy failed: ") + Diag.UserReason(ex);
		}
	}

	private async void BtnRunAll_Click(object sender, RoutedEventArgs e)
	{
		await RunBenchAsync(DiskBenchMode.All);
	}

	private void BuildStoTabs(string active)
	{
		StoTabs.Children.Clear();
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		Border border = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(4.0, 3.0, 4.0, 3.0),
			Child = stackPanel,
			BorderThickness = new Thickness(1.0),
			SnapsToDevicePixels = true
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
		(string, string, string, string)[] array = new (string, string, string, string)[3]
		{
			("info", "\ueda2", Tr("tab.sto.info"), LanguageManager.Translate("Xem thông số kỹ thuật ổ đĩa, nhiệt độ, sức khỏe và bảng thuộc tính S.M.A.R.T.")),
			("bench", "\ue9d9", Tr("tab.sto.bench"), LanguageManager.Translate("Đo tốc độ Đọc / Ghi tuần tự (SEQ) và ngẫu nhiên (4K) theo thời gian thực")),
			("part", "\ue74c", Tr("tab.sto.part"), LanguageManager.Translate("Quản lý phân vùng trực quan kiểu MiniTool & Phục hồi dữ liệu chuyên sâu"))
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, string, string, string) tuple = array[i];
			bool flag = tuple.Item1 == active;
			StackPanel stackPanel2 = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				VerticalAlignment = VerticalAlignment.Center
			};
			TextBlock textBlock = new TextBlock
			{
				Text = tuple.Item2,
				FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
				FontSize = 13.5,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 7.0, 0.0)
			};
			TextBlock textBlock2 = new TextBlock
			{
				Text = tuple.Item3,
				FontSize = 12.8,
				FontWeight = (flag ? FontWeights.Bold : FontWeights.SemiBold),
				VerticalAlignment = VerticalAlignment.Center
			};
			if (flag)
			{
				textBlock.Foreground = System.Windows.Media.Brushes.White;
				textBlock2.Foreground = System.Windows.Media.Brushes.White;
			}
			else
			{
				textBlock.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
				textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			}
			stackPanel2.Children.Add(textBlock);
			stackPanel2.Children.Add(textBlock2);
			ClickableBorder tab = new ClickableBorder
			{
				CornerRadius = new CornerRadius(9.0),
				Padding = new Thickness(14.0, 6.0, 15.0, 6.0),
				Margin = new Thickness((i != 0) ? 3 : 0, 0.0, 0.0, 0.0),
				Child = stackPanel2,
				Cursor = Cursors.Hand,
				BorderThickness = new Thickness(1.0),
				ToolTip = tuple.Item4,
				SnapsToDevicePixels = true
			};
			if (flag)
			{
				SolidColorBrush solidColorBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 95, 184));
				solidColorBrush.Freeze();
				tab.Background = solidColorBrush;
				tab.BorderBrush = solidColorBrush;
			}
			else
			{
				tab.Background = System.Windows.Media.Brushes.Transparent;
				tab.BorderBrush = System.Windows.Media.Brushes.Transparent;
				tab.MouseEnter += (object s, MouseEventArgs e) =>
				{
					tab.SetResourceReference(Border.BackgroundProperty, "GhostHoverBrush");
					tab.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
				};
				tab.MouseLeave += (object s, MouseEventArgs e) =>
				{
					tab.Background = System.Windows.Media.Brushes.Transparent;
					tab.BorderBrush = System.Windows.Media.Brushes.Transparent;
				};
			}
			var (key, _, _, _) = tuple;
			tab.Click += (object s, RoutedEventArgs e) =>
			{
				if (!(key == active))
				{
					if (key == "part")
					{
						ShowPage("part");
					}
					else
					{
						_stoBench = key == "bench";
						DiskViewModel.BenchTab = _stoBench;
						ShowPage("sto");
					}
				}
			};
			stackPanel.Children.Add(tab);
		}
		StoTabs.Children.Add(border);
		PartitionPage.Prefetch();
	}

	private void BtnDiskSuite_Click(object sender, RoutedEventArgs e)
	{
		if (DiskTabs.SelectedItem is DiskViewModel diskViewModel)
		{
			if (_benchRunning || diskViewModel.IsBenchmarking)
			{
				diskViewModel.BenchStatusMessage = "Đang có lượt đo khác - chờ xong rồi bấm lại.";
			}
			else
			{
				DiskSuiteWindow.ShowFor(this, diskViewModel.SelectedDriveLetter, diskViewModel.SelectedFileSizeMB, diskViewModel.Title);
			}
		}
	}

	private async void BtnRunRead_Click(object sender, RoutedEventArgs e)
	{
		await RunBenchAsync(DiskBenchMode.ReadOnly);
	}

	private async void BtnRunWrite_Click(object sender, RoutedEventArgs e)
	{
		await RunBenchAsync(DiskBenchMode.WriteOnly);
	}

	private async Task RunBenchAsync(DiskBenchMode mode)
	{
		object selectedItem = DiskTabs.SelectedItem;
		DiskViewModel vm = selectedItem as DiskViewModel;
		if (vm == null || vm.IsBenchmarking)
		{
			return;
		}
		if (_benchRunning)
		{
			vm.BenchStatusMessage = "Đang đo ở ổ khác - chờ xong rồi bấm lại.";
			return;
		}
		string vol = vm.SelectedDriveLetter;
		if (string.IsNullOrEmpty(vol))
		{
			vm.BenchStatusMessage = "Ổ này không có ký tự phân vùng để tạo file test.";
			return;
		}
		try
		{
			if (!new DriveInfo(vol).IsReady)
			{
				vm.BenchStatusMessage = "Phân vùng " + vol + " chưa sẵn sàng.";
				return;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Kiểm tra phân vùng " + vol, ex);
		}
		bool doRead = mode != DiskBenchMode.WriteOnly;
		bool doWrite = mode != DiskBenchMode.ReadOnly;
		DiskBenchOptions options = new DiskBenchOptions
		{
			FileSizeMiB = vm.SelectedFileSizeMB,
			Mode = mode
		};
		_benchRunning = true;
		AppTelemetryService.TrackEvent("disk_test");
		CancellationTokenSource cts = (_benchCts = new CancellationTokenSource());
		vm.SelectedBenchMode = mode;
		vm.IsBenchmarking = true;
		if (doRead)
		{
			vm.BenchReadSpeed = "—";
		}
		if (doWrite)
		{
			vm.BenchWriteSpeed = "—";
		}
		vm.BenchStatusMessage = "Đang chuẩn bị ...";
		Progress<string> status = new Progress<string>((string msg) =>
		{
			if (vm.IsBenchmarking)
			{
				vm.BenchStatusMessage = msg;
			}
		});
		Progress<DiskBenchProgress> progress = new Progress<DiskBenchProgress>((DiskBenchProgress p) =>
		{
			if (vm.IsBenchmarking)
			{
				string text = DiskViewModel.FormatSpeed(p.MBps);
				if (p.Phase == "Write")
				{
					vm.BenchWriteSpeed = text;
				}
				else
				{
					vm.BenchReadSpeed = text;
				}
			}
		});
		try
		{
			DiskBenchResult diskBenchResult = await DiskBenchmarkService.RunAsync(vol, options, status, progress, cts.Token);
			if (diskBenchResult.WriteMeasured)
			{
				vm.BenchWriteSpeed = DiskViewModel.FormatSpeed(diskBenchResult.WriteMBps);
			}
			if (diskBenchResult.ReadMeasured)
			{
				vm.BenchReadSpeed = DiskViewModel.FormatSpeed(diskBenchResult.ReadMBps);
			}
			vm.BenchStatusMessage = "Đã đo xong (" + ((mode == DiskBenchMode.All) ? "Đọc + Ghi" : (doRead ? "Đọc" : "Ghi")) + ") · " + DiskViewModel.FormatFileSizeMB(vm.SelectedFileSizeMB) + " · " + diskBenchResult.Volume;
			TxtStatus.Text = "Benchmark " + vm.TabCaption + ": đọc " + vm.BenchReadSpeed + " MB/s, ghi " + vm.BenchWriteSpeed + " MB/s";
		}
		catch (OperationCanceledException)
		{
			if (doRead)
			{
				vm.BenchReadSpeed = "—";
			}
			if (doWrite)
			{
				vm.BenchWriteSpeed = "—";
			}
			vm.BenchStatusMessage = "Đã dừng.";
		}
		catch (DiskBenchException ex3)
		{
			if (doRead)
			{
				vm.BenchReadSpeed = "—";
			}
			if (doWrite)
			{
				vm.BenchWriteSpeed = "—";
			}
			vm.BenchStatusMessage = ex3.Message;
			Diag.Log("Storage", "Warn", "Benchmark " + vol + ": " + ex3.Message, ex3);
		}
		catch (Exception ex4)
		{
			if (doRead)
			{
				vm.BenchReadSpeed = "—";
			}
			if (doWrite)
			{
				vm.BenchWriteSpeed = "—";
			}
			vm.BenchStatusMessage = L("Không đo được: ", "Could not measure: ") + Diag.UserReason(ex4);
			Diag.Log("Storage", "Error", "Benchmark " + vol + " lỗi: " + Diag.Reason(ex4), ex4);
		}
		finally
		{
			_benchCache[vm.Index] = new BenchMemo
			{
				Read = vm.BenchReadSpeed,
				Write = vm.BenchWriteSpeed,
				Status = vm.BenchStatusMessage,
				SizeMB = vm.SelectedFileSizeMB,
				Drive = vm.SelectedDriveLetter
			};
			vm.IsBenchmarking = false;
			_benchRunning = false;
			if (_benchCts == cts)
			{
				_benchCts = null;
			}
			cts.Dispose();
		}
	}

	private static string PickBenchVolume(DiskViewModel vm, long needBytes)
	{
		string text = null;
		foreach (string driveLetter in vm.Disk.DriveLetters)
		{
			try
			{
				DriveInfo driveInfo = new DriveInfo(driveLetter);
				if (driveInfo.IsReady && driveInfo.DriveType == DriveType.Fixed)
				{
					if (driveInfo.AvailableFreeSpace >= needBytes)
					{
						return driveLetter;
					}
					if (text == null)
					{
						text = driveLetter;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("Kiểm tra phân vùng " + driveLetter, ex);
			}
		}
		return text;
	}

	private static string GroupIcon(string section, string firstRowIcon)
	{
		string text = section ?? "";
		int num = text.LastIndexOf("  ›  ", StringComparison.Ordinal);
		if (num >= 0)
		{
			text = text.Substring(num + 5);
		}
		if (SectionIcons.TryGetValue(text, out var value))
		{
			return value;
		}
		if (text.StartsWith("Xung nhịp", StringComparison.Ordinal))
		{
			return "clock";
		}
		if (text.StartsWith("Nhiệt độ", StringComparison.Ordinal))
		{
			return "temp";
		}
		if (text.StartsWith("CPU #", StringComparison.Ordinal))
		{
			return "cpu";
		}
		if (text.StartsWith("Thanh RAM", StringComparison.Ordinal))
		{
			return "ram";
		}
		if (text.StartsWith("Card đồ họa", StringComparison.Ordinal))
		{
			return "gpu";
		}
		if (text.StartsWith("Màn hình #", StringComparison.Ordinal))
		{
			return "disp";
		}
		if (text.StartsWith("Ổ cứng", StringComparison.Ordinal))
		{
			return "disk";
		}
		if (!string.IsNullOrEmpty(firstRowIcon))
		{
			return firstRowIcon;
		}
		return "info";
	}

	private void RefreshLive(bool lightOnly = false)
	{
		foreach (InfoRow liveRow in _liveRows)
		{
			if (lightOnly && !liveRow.LiveLight)
			{
				continue;
			}
			try
			{
				string value = liveRow.Live();
				if (!string.IsNullOrEmpty(value))
				{
					liveRow.Value = value;
				}
				if (liveRow.LiveState != null)
				{
					(liveRow.State, liveRow.Tip) = liveRow.LiveState();
				}
				if (liveRow.LiveField != null)
				{
					string text = liveRow.LiveField();
					if (!string.IsNullOrEmpty(text))
					{
						liveRow.Field = text;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Log("MainWindow", "Warn", "Làm mới dòng live lỗi: " + ex.Message, ex);
			}
		}
	}

	private static bool Has(string s, string q)
	{
		if (s != null)
		{
			return s.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0;
		}
		return false;
	}

	private List<InfoRow> DiagRows()
	{
		List<InfoRow> list = new List<InfoRow>();
		foreach (DiagEntry item in Diag.EventSnapshot())
		{
			list.Add(new InfoRow
			{
				Page = "diag",
				Section = "Nhật ký hệ thống",
				Icon = "info",
				Field = $"[{item.Time:dd/MM/yyyy HH:mm:ss}]",
				Value = item.Message,
				State = "Record"
			});
		}
		return list;
	}

	private nint DeviceWndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
	{
		if (msg == 537)
		{
			int num = (int)(((IntPtr)wParam).ToInt64() & 0xFFFF);
			if (num == 32768 || num == 32772 || num == 7)
			{
				DeviceWatcherService.TriggerStorageChange();
				DeviceWatcherService.TriggerGpuChange();
				RequestDeviceQuickRefresh();
				RequestAutoRefresh("cắm / rút thiết bị");
			}
		}
		return IntPtr.Zero;
	}

	private void OnStorageDevicesChanged()
	{
		try
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				RescanStorageAsync();
			}), DispatcherPriority.Background);
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.OnStorageDevicesChanged", ex);
		}
	}

	private async Task RescanStorageAsync()
	{
		if (_rescanRunning)
		{
			_rescanAgain = true;
			return;
		}
		_rescanRunning = true;
		try
		{
			do
			{
				_rescanAgain = false;
				while (_loading || !_firstLoadDone)
				{
					await Task.Delay(400);
				}
				List<InfoRow> snapshot = _all;
				string oldSig = _storageSignature;
				StorageRescan storageRescan = await Task.Run(() =>
				{
					string text = DeviceWatcherService.ComputeStorageSignature();
					if (text == oldSig)
					{
						return (StorageRescan)null;
					}
					if (oldSig != null)
					{
						DeviceWatcherService.RaiseStorageLayoutChanged();
					}
					if (oldSig != null && DiskPart(oldSig) != DiskPart(text))
					{
						try
						{
							App.Sensors?.RefreshStorageAsync().Wait(8000);
						}
						catch (Exception ex2)
						{
							Diag.Silent("MainWindow.RefreshStorage", ex2);
						}
					}
					(IReadOnlyList<DiskDriveInfo>, List<InfoRow>) tuple = Collector.CollectStorage();
					List<InfoRow> all = MergeStorageRows(snapshot, tuple.Item2);
					return new StorageRescan
					{
						Sig = text,
						Drives = tuple.Item1,
						All = all,
						Pages = PrewarmPages(all)
					};
				});
				if (storageRescan == null)
				{
					continue;
				}
				if (_loading || snapshot != _all)
				{
					_rescanAgain = true;
					continue;
				}
				_storageSignature = storageRescan.Sig;
				_all = storageRescan.All;
				string[] array = new string[2] { "sum", "sto" };
				foreach (string key in array)
				{
					if (storageRescan.Pages.TryGetValue(key, out var value))
					{
						_pageCache[key] = value;
					}
					else
					{
						_pageCache.Remove(key);
					}
				}
				TxtStatus.Text = (LanguageManager.IsEnglish ? $"Drive list updated at {DateTime.Now:HH:mm:ss} ({storageRescan.Drives.Count} {((storageRescan.Drives.Count == 1) ? "drive" : "drives")})" : $"Đã cập nhật danh sách ổ đĩa lúc {DateTime.Now:HH:mm:ss} ({storageRescan.Drives.Count} ổ)");
				if (_page == "sum" || _page == "sto")
				{
					ShowPage(_page);
				}
			}
			while (_rescanAgain);
		}
		catch (Exception ex)
		{
			Diag.Log("MainWindow", "Warn", "Cập nhật ổ đĩa sau khi cắm/rút thiết bị lỗi: " + Diag.Reason(ex), ex);
		}
		finally
		{
			_rescanRunning = false;
		}
	}

	private static string DiskPart(string sig)
	{
		if (sig == null)
		{
			return null;
		}
		int num = sig.IndexOf('#');
		if (num >= 0)
		{
			return sig.Substring(0, num);
		}
		return sig;
	}

	private static List<InfoRow> MergeStorageRows(List<InfoRow> all, List<InfoRow> fresh)
	{
		List<InfoRow> list = new List<InfoRow>(all.Count + fresh.Count);
		bool flag = false;
		foreach (InfoRow item in all)
		{
			if (Collector.IsStorageRow(item))
			{
				if (!flag)
				{
					list.AddRange(fresh);
					flag = true;
				}
			}
			else
			{
				list.Add(item);
			}
		}
		if (!flag)
		{
			list.AddRange(fresh);
		}
		return list;
	}

	private void UpdateBatteryHud(BatterySnapshot b)
	{
		try
		{
			bool flag = b?.HasBattery ?? false;
			if (_hudBat != flag)
			{
				_hudBat = flag;
				ChipBatCard.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
				ColumnDefinition colHudBat = ColHudBat;
				GridLength width;
				if (flag)
				{
					width = ((_hudDual == true) ? new GridLength(150.0) : new GridLength(1.0, GridUnitType.Star));
				}
				else
				{
					width = new GridLength(0.0);
				}
				colHudBat.Width = width;
			}
			if (flag)
			{
				int percent = b.Percent;
				ChipBatVal.Text = ((percent >= 0) ? (percent.ToString(CultureInfo.InvariantCulture) + "%") : "--");
				ChipBatBar.Value = ((percent >= 0) ? percent : 0);
				string name;
				if (b.Charging)
				{
					name = "LoadBrush";
				}
				else if (percent < 0)
				{
					name = "TextMutedBrush";
				}
				else if (percent < 20)
				{
					name = "ErrBrush";
				}
				else
				{
					name = ((percent < 50) ? "WarnBrush" : "OkBrush");
				}
				ChipBatBar.SetResourceReference(Control.ForegroundProperty, name);
				TextBlock chipBatLbl = ChipBatLbl;
				string text;
				if (b.Charging)
				{
					text = "Pin · đang sạc";
				}
				else
				{
					text = (b.Discharging ? "Pin · đang xả" : "Pin");
				}
				chipBatLbl.Text = LanguageManager.Translate(text);
				ChipBatSub.Text = LanguageManager.Translate(BatteryHudSub(b));
				ChipBatCard.ToolTip = LanguageManager.Translate(b.PowerStateText) + "\n" + LanguageManager.Translate(b.RateText) + ((b.PowerPlan.Length > 0) ? ("\n" + LanguageManager.Translate("Chế độ nguồn:") + " " + LanguageManager.Translate(b.PowerPlan)) : "");
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.BatHud", ex);
		}
	}

	internal static string BatteryHudSub(BatterySnapshot b)
	{
		return BatteryHudSub(b, LanguageManager.Culture);
	}

	internal static string BatteryHudSub(BatterySnapshot b, CultureInfo culture)
	{
		if (b == null)
		{
			return "-";
		}
		string text = ((b.RateKnown && b.RateMW > 0) ? (MeasuredText.UiNum((double)b.RateMW / 1000.0, "0.#", culture) + " W") : "");
		if (b.Charging)
		{
			return "Đang sạc" + ((text.Length > 0) ? (" +" + text) : "");
		}
		if (b.Discharging)
		{
			string text2 = "";
			if (b.LifeSeconds > 0 && b.LifeSeconds < 259200)
			{
				int num = b.LifeSeconds / 3600;
				int num2 = b.LifeSeconds % 3600 / 60;
				text2 = "còn " + ((num > 0) ? (num + " giờ ") : "") + num2 + " phút";
			}
			return "Đang xả" + ((text.Length > 0) ? (" -" + text) : "") + ((text2.Length > 0) ? (" · " + text2) : "");
		}
		if (b.Full)
		{
			return "Đầy · cắm AC";
		}
		if (!b.OnAc)
		{
			return "-";
		}
		return "Cắm AC · không sạc";
	}

	private static string LI(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private void ApplyInstallButtonText(int level)
	{
		BtnInstall.Content = ((level >= 3) ? null : LI("Cài phần mềm", "Install Software"));
		BtnInstall.ToolTip = LI("Cài ứng dụng thường dùng tự động và Microsoft Office", "Install popular apps automatically, plus Microsoft Office");
	}

	private void BtnInstall_Click(object sender, RoutedEventArgs e)
	{
		if (!ShopLicenseUi.EnsureAllowed(this, "tools.page.repair") || InstallHubWindow.ShowExisting())
		{
			return;
		}
		try
		{
			new InstallHubWindow(this).Show();
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Error", "open", ex);
			AppDialog.Show(this, LI("Không mở được cửa sổ Cài phần mềm. Đóng rồi mở lại CA05; chi tiết lỗi đã ghi vào nhật ký chẩn đoán.", "Could not open the Install Software window. Close and reopen CA05; the error details were written to the diagnostic log."), "CA05", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private void InitNavSnap()
	{
		try
		{
			Tree.ApplyTemplate();
			_navScroll = Tree.Template?.FindName("_tv_scrollviewer_", Tree) as ScrollViewer;
			if (_navScroll == null)
			{
				return;
			}
			_navScroll.ScrollChanged += (object s, ScrollChangedEventArgs e) =>
			{
				if (!_navSnapping && !(Math.Abs(e.VerticalChange) < 0.5))
				{
					_navSnapOp?.Abort();
					_navSnapOp = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(SnapNavScroll));
				}
			};
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.NavSnap.Init", ex);
		}
	}

	private void SnapNavScroll()
	{
		ScrollViewer navScroll = _navScroll;
		if (navScroll == null || navScroll.ScrollableHeight <= 0.0)
		{
			return;
		}
		try
		{
			double verticalOffset = navScroll.VerticalOffset;
			if (verticalOffset <= 0.5 || verticalOffset >= navScroll.ScrollableHeight - 0.5 || !(navScroll.Content is UIElement content))
			{
				return;
			}
			List<double> list = new List<double>();
			CollectItemTops(Tree, content, list);
			if (list.Count == 0)
			{
				return;
			}
			list.Sort();
			double num = double.NaN;
			double num2 = double.NaN;
			foreach (double item in list)
			{
				if (item <= verticalOffset + 0.5)
				{
					num = item;
					continue;
				}
				num2 = item;
				break;
			}
			if (double.IsNaN(num) || Math.Abs(verticalOffset - num) < 0.5)
			{
				return;
			}
			double val = ((double.IsNaN(num2) || verticalOffset - num <= num2 - verticalOffset) ? num : num2);
			val = Math.Max(0.0, Math.Min(navScroll.ScrollableHeight, val));
			_navSnapping = true;
			try
			{
				navScroll.ScrollToVerticalOffset(val);
			}
			finally
			{
				Dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)(() =>
				{
					_navSnapping = false;
				}));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.NavSnap", ex);
		}
	}

	private static void CollectItemTops(ItemsControl parent, UIElement content, List<double> tops)
	{
		foreach (object item in (IEnumerable)parent.Items)
		{
			if (parent.ItemContainerGenerator.ContainerFromItem(item) is TreeViewItem { IsVisible: not false } treeViewItem)
			{
				try
				{
					tops.Add(treeViewItem.TransformToAncestor(content).Transform(new System.Windows.Point(0.0, 0.0)).Y);
				}
				catch (InvalidOperationException)
				{
				}
				if (treeViewItem.IsExpanded)
				{
					CollectItemTops(treeViewItem, content, tops);
				}
			}
		}
	}

	private static TextBlock HeroLabel(string text, System.Windows.Media.Brush fg)
	{
		return new TextBlock
		{
			Text = LanguageManager.Translate(text),
			Foreground = fg
		};
	}

	private void ShowPageHero(string key, List<InfoRow> rows, bool on)
	{
		try
		{
			_heroTimer?.Stop();
			_heroLive = null;
			if (!on || rows == null || (key != "cpu" && key != "ai"))
			{
				PageHeroCard.Visibility = Visibility.Collapsed;
				PageHeroCard.Child = null;
				return;
			}
			List<KeyValuePair<string, string>> rowsIn = rows.Select((InfoRow r) => new KeyValuePair<string, string>(r.Field ?? "", r.Value ?? "")).ToList();
			if (key == "cpu")
			{
				HeroFacts heroFacts = PageHero.Cpu(rowsIn);
				if (!heroFacts.Any)
				{
					PageHeroCard.Visibility = Visibility.Collapsed;
					return;
				}
				BuildHero(heroFacts, "cpu", new SolidColorBrush(CpuSky), CpuSky, null, null, null, null);
			}
			else
			{
				HeroFacts heroFacts2 = PageHero.Npu(rowsIn);
				InfoRow infoRow = rows.FirstOrDefault((InfoRow r) => (r.Field ?? "").StartsWith("Tải NPU", StringComparison.Ordinal) && r.Live != null);
				InfoRow infoRow2 = rows.FirstOrDefault((InfoRow r) => (r.Field ?? "").StartsWith("Kiểm tra tổng thể", StringComparison.Ordinal) && r.ClickAction != null);
				InfoRow infoRow3 = rows.FirstOrDefault((InfoRow r) => (r.Field ?? "").IndexOf("Đo tốc độ AI trên GPU", StringComparison.OrdinalIgnoreCase) >= 0 && r.ClickAction != null);
				InfoRow infoRow4 = rows.FirstOrDefault((InfoRow r) => (r.Field ?? "").StartsWith("Đo tốc độ AI trên CPU", StringComparison.Ordinal) && r.ClickAction != null);
				if (heroFacts2.Title.Length == 0)
				{
					heroFacts2.Title = "Trung tâm Tăng tốc AI (NPU · GPU · CPU)";
				}
				BuildHero(heroFacts2, "cpu", new SolidColorBrush(NpuDeep), NpuDeep, infoRow?.Live, (infoRow2 != null) ? infoRow2.ClickAction : ((Func<string>)(() =>
				{
					NpuTestWindow.ShowFor(this);
					return "";
				})), (infoRow3 != null) ? infoRow3.ClickAction : ((Func<string>)(() =>
				{
					GpuAiBenchWindow.ShowFor(this);
					return "";
				})), infoRow4?.ClickAction);
			}
			PageHeroCard.Visibility = Visibility.Visible;
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.PageHero", ex);
			PageHeroCard.Visibility = Visibility.Collapsed;
		}
	}

	private void BuildHero(HeroFacts h, string icon, System.Windows.Media.Brush bg, System.Windows.Media.Color glow, Func<string> live, Func<string> npuClick, Func<string> gpuClick, Func<string> cpuClick)
	{
		SolidColorBrush white = System.Windows.Media.Brushes.White;
		SolidColorBrush foreground = new SolidColorBrush(System.Windows.Media.Color.FromArgb(217, byte.MaxValue, byte.MaxValue, byte.MaxValue));
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		Border element = new Border
		{
			Width = 52.0,
			Height = 52.0,
			CornerRadius = new CornerRadius(8.0),
			Margin = new Thickness(0.0, 0.0, 16.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top,
			Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(51, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			Child = new System.Windows.Controls.Image
			{
				Width = 30.0,
				Height = 30.0,
				Source = Icons.Get(icon)
			}
		};
		grid.Children.Add(element);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = LanguageManager.Translate(h.Title),
			FontSize = 18.0,
			FontWeight = FontWeights.Bold,
			Foreground = white,
			TextWrapping = TextWrapping.Wrap
		});
		if (h.Subtitle.Length > 0)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = LanguageManager.Translate(h.Subtitle),
				FontSize = 12.5,
				Foreground = foreground,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
			});
		}
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		foreach (KeyValuePair<string, string> chip in h.Chips)
		{
			StackPanel stackPanel2 = new StackPanel();
			stackPanel2.Children.Add(new TextBlock
			{
				Text = LanguageManager.Translate(chip.Key).ToUpperInvariant(),
				FontSize = 10.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = foreground
			});
			string text = ((chip.Key == "TDP" || chip.Key == "Turbo (PL2)" || chip.Key == "Xung tối đa" || chip.Key == "Cache") ? MeasuredText.UiDecimals(chip.Value) : chip.Value);
			stackPanel2.Children.Add(new TextBlock
			{
				Text = LanguageManager.Translate(text),
				FontSize = 14.0,
				FontWeight = FontWeights.Bold,
				Foreground = white,
				FontFamily = (System.Windows.Media.FontFamily)(TryFindResource("MonoFont") ?? new System.Windows.Media.FontFamily("Consolas"))
			});
			wrapPanel.Children.Add(new Border
			{
				Child = stackPanel2,
				Padding = new Thickness(10.0, 5.0, 12.0, 6.0),
				Margin = new Thickness(0.0, 0.0, 8.0, 6.0),
				CornerRadius = new CornerRadius(10.0),
				Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(38, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
				BorderThickness = new Thickness(1.0),
				BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(51, byte.MaxValue, byte.MaxValue, byte.MaxValue))
			});
		}
		if (wrapPanel.Children.Count > 0)
		{
			stackPanel.Children.Add(wrapPanel);
		}
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		if (live != null || npuClick != null || gpuClick != null || cpuClick != null)
		{
			StackPanel stackPanel3 = new StackPanel
			{
				Width = 230.0,
				Margin = new Thickness(16.0, 0.0, 0.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			if (live != null)
			{
				stackPanel3.Children.Add(new TextBlock
				{
					Text = LanguageManager.Translate("TẢI NPU (TRỰC TIẾP)"),
					FontSize = 10.0,
					FontWeight = FontWeights.SemiBold,
					Foreground = foreground
				});
				_heroLiveText = new TextBlock
				{
					Text = "…",
					FontSize = 24.0,
					FontWeight = FontWeights.Bold,
					Foreground = white
				};
				_heroLiveBar = new ProgressBar
				{
					Height = 6.0,
					Minimum = 0.0,
					Maximum = 100.0,
					Margin = new Thickness(0.0, 3.0, 0.0, 8.0),
					BorderThickness = new Thickness(0.0),
					Foreground = white,
					Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(64, byte.MaxValue, byte.MaxValue, byte.MaxValue))
				};
				stackPanel3.Children.Add(_heroLiveText);
				stackPanel3.Children.Add(_heroLiveBar);
				_heroLive = live;
				if (_heroTimer == null)
				{
					_heroTimer = new DispatcherTimer(DispatcherPriority.Background)
					{
						Interval = TimeSpan.FromSeconds(1L)
					};
					_heroTimer.Tick += (object? s, EventArgs e) =>
					{
						TickHeroLive();
					};
				}
				TickHeroLive();
				_heroTimer.Start();
			}
			if (npuClick != null)
			{
				Button button = new Button
				{
					Content = HeroLabel("\ud83d\udd0d Kiểm tra & Đo NPU", new SolidColorBrush(NpuDeep)),
					Padding = new Thickness(10.0, 5.0, 10.0, 5.0),
					Margin = new Thickness(0.0, 0.0, 0.0, 5.0),
					Cursor = Cursors.Hand,
					Foreground = new SolidColorBrush(NpuDeep),
					Background = white,
					BorderThickness = new Thickness(0.0),
					FontWeight = FontWeights.Bold,
					ToolTip = LanguageManager.Translate("Kiểm tra 12 bước & đo độ trễ hàng lệnh, băng thông bộ nhớ, kiểu Tensor INT8/FP16 trên NPU")
				};
				button.Click += (object s, RoutedEventArgs e) =>
				{
					try
					{
						npuClick();
					}
					catch (Exception ex)
					{
						Diag.Silent("Hero.NpuCheck", ex);
					}
				};
				stackPanel3.Children.Add(button);
			}
			if (gpuClick != null)
			{
				Button button2 = new Button
				{
					Content = HeroLabel("⚡ Test AI của GPU", System.Windows.Media.Brushes.White),
					Padding = new Thickness(10.0, 5.0, 10.0, 5.0),
					Margin = new Thickness(0.0, 0.0, 0.0, 5.0),
					Cursor = Cursors.Hand,
					Foreground = System.Windows.Media.Brushes.White,
					Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(64, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
					BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(136, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
					BorderThickness = new Thickness(1.0),
					FontWeight = FontWeights.SemiBold,
					ToolTip = LanguageManager.Translate("Đo thông lượng AI thực tế trên GPU (INT8 TOPS, FP16 TFLOPS, FP32, Băng thông VRAM & DirectML)")
				};
				button2.Click += (object s, RoutedEventArgs e) =>
				{
					try
					{
						gpuClick();
					}
					catch (Exception ex)
					{
						Diag.Silent("Hero.GpuAiCheck", ex);
					}
				};
				stackPanel3.Children.Add(button2);
			}
			if (cpuClick != null)
			{
				Button button3 = new Button
				{
					Content = HeroLabel("\ud83e\udde0 Test AI của CPU", System.Windows.Media.Brushes.White),
					Padding = new Thickness(10.0, 4.0, 10.0, 4.0),
					Cursor = Cursors.Hand,
					Foreground = System.Windows.Media.Brushes.White,
					Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
					BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(102, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
					BorderThickness = new Thickness(1.0),
					FontWeight = FontWeights.SemiBold,
					ToolTip = LanguageManager.Translate("Đo thông lượng AI INT8 & FP32 trên mọi luồng của CPU")
				};
				button3.Click += (object s, RoutedEventArgs e) =>
				{
					try
					{
						cpuClick();
					}
					catch (Exception ex)
					{
						Diag.Silent("Hero.CpuAiCheck", ex);
					}
				};
				stackPanel3.Children.Add(button3);
			}
			Grid.SetColumn(stackPanel3, 2);
			grid.Children.Add(stackPanel3);
		}
		PageHeroCard.Child = grid;
		PageHeroCard.Padding = new Thickness(20.0, 16.0, 20.0, 16.0);
		PageHeroCard.CornerRadius = new CornerRadius(8.0);
		PageHeroCard.Background = bg;
		PageHeroCard.BorderThickness = new Thickness(0.0);
		PageHeroCard.Effect = null;
	}

	private void TickHeroLive()
	{
		try
		{
			if (_heroLive == null || PageHeroCard.Visibility != Visibility.Visible || WindowState == WindowState.Minimized || !IsVisible)
			{
				if (_heroLive == null)
				{
					_heroTimer?.Stop();
				}
				return;
			}
			string text = _heroLive() ?? "";
			Match match = Regex.Match(text, "^(\\d+(?:\\.\\d+)?)\\s*%");
			if (match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				_heroLiveText.Text = Math.Round(result) + " %";
				_heroLiveText.FontSize = 24.0;
				_heroLiveBar.Value = Math.Max(0.0, Math.Min(100.0, result));
			}
			else
			{
				_heroLiveText.Text = ((text.Length > 0) ? LanguageManager.Translate(text) : "N/A");
				_heroLiveText.FontSize = 12.5;
				_heroLiveBar.Value = 0.0;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Hero.Live", ex);
		}
	}

	private void InstallMainSpotlight()
	{
		SpotlightSearch.InstallHotkeys(this, BuildMainSpotlight);
	}

	private SpotlightOptions BuildMainSpotlight()
	{
		SpotlightOptions mainSpot = new SpotlightOptions
		{
			Placeholder = (LanguageManager.IsEnglish ? "Search pages, tools, tweaks, specs…" : "Tìm trang, công cụ, tinh chỉnh, thông số… (vd: pin, ổ cứng, máy in)"),
			Chips = MainSpotlightChips,
			Search = MainSpotlightSearch,
			Suggestions = MainSpotlightSuggestions,
			DidYouMean = (string q) => ToolsSearchCore.Suggest(q, 4),
			AiSource = "app.features",
			Closed = () =>
			{
				_spotClosedAt = DateTime.UtcNow;
			}
		};
		return _mainSpot = mainSpot;
	}

	private void RefreshMainSpot()
	{
		_mainSpot?.RequestRefresh?.Invoke();
	}

	private List<(SpotlightItem Item, double Score)> SpotlightExtItems(string q)
	{
		List<(SpotlightItem, double)> list = new List<(SpotlightItem, double)>();
		SoftwareCatalog softwareCatalog = SemanticSearchService.CachedCatalog();
		if (softwareCatalog == null || softwareCatalog.BrowserExtensions.Count == 0 || !SemanticRank.WorthAsking(q))
		{
			return list;
		}
		bool isEnglish = LanguageManager.IsEnglish;
		List<BrowserExtensionGroup> groups = softwareCatalog.BrowserExtensionGroups;
		AiResult aiResult = SemanticSearchService.Instance.Result("hub.browserext", q, RefreshMainSpot);
		foreach (var item3 in FeatureRank.RankExternal(q, softwareCatalog.BrowserExtensions, (BrowserExtension x) => x.Id, (BrowserExtension x) => x.Name, Desc, aiResult?.Scores, "hub.browserext", 6))
		{
			BrowserExtension item = item3.Item;
			double item2 = item3.Score;
			string id = item.Id;
			list.Add((new SpotlightItem
			{
				Title = item.Name,
				Subtitle = BrowserExtLogic.Description(item, isEnglish),
				IconKey = "puzzle",
				Group = (isEnglish ? "Browser extensions" : "Tiện ích trình duyệt"),
				Badge = (isEnglish ? "Extension" : "Tiện ích"),
				Open = () =>
				{
					InstallHubWindow.OpenBrowserExtension(this, id);
				}
			}, item2));
		}
		return list;
		string Desc(BrowserExtension e)
		{
			return e.DescriptionVi + " · " + e.DescriptionEn + " · " + BrowserExtLogic.GroupName(groups, e.Group, english: false) + " " + BrowserExtLogic.GroupName(groups, e.Group, english: true);
		}
	}

	private static Func<FeatureEntry, bool> ChipFilter(string chip)
	{
		if (!(chip == "Trang"))
		{
			if (chip == "Công cụ")
			{
				return (FeatureEntry e) => e.Kind != FeatureKind.Page;
			}
			return null;
		}
		return (FeatureEntry e) => e.Kind == FeatureKind.Page;
	}

	private List<SpotlightItem> MainSpotlightSearch(string q, string chip)
	{
		List<SpotlightItem> list = new List<SpotlightItem>();
		bool isEnglish = LanguageManager.IsEnglish;
		List<FeatureHit> features = FeatureOpener.Hits(q, ChipFilter(chip), RefreshMainSpot, 12);
		List<(SpotlightItem, double)> list2 = ((chip == "Tất cả") ? SpotlightExtItems(q) : new List<(SpotlightItem, double)>());
		foreach (FeatureHit item in FeatureRank.KeepBeside(features, (list2.Count > 0) ? list2[0].Item2 : 0.0))
		{
			list.Add(FeatureOpener.ToSpotlight(this, item));
		}
		list.AddRange(list2.Select(((SpotlightItem Item, double Score) x) => x.Item));
		if (chip == "Tất cả" && q.Length >= 2)
		{
			string query = q;
			list.Add(new SpotlightItem
			{
				Title = (isEnglish ? ("Filter specs for “" + q + "”") : ("Lọc thông số máy theo “" + q + "”")),
				Subtitle = (isEnglish ? "Shows matching rows in the current page" : "Hiện các dòng thông số khớp trong trang hiện tại"),
				IconKey = "search",
				Group = (isEnglish ? "Specs" : "Thông số"),
				Open = () =>
				{
					try
					{
						TxtSearch.Text = query;
						TxtSearch.CaretIndex = query.Length;
					}
					catch (Exception ex)
					{
						Diag.Silent("Spotlight.Filter", ex);
					}
				}
			});
		}
		return list;
	}

	private List<SpotlightItem> MainSpotlightSuggestions(string chip)
	{
		List<SpotlightItem> list = new List<SpotlightItem>();
		bool isEnglish = LanguageManager.IsEnglish;
		if (chip != "Công cụ")
		{
			string[] array = new string[8] { "sum", "cpu", "gpu", "ram", "sto", "disp", "pwr", "sens" };
			foreach (string text in array)
			{
				if (_titles.TryGetValue(text, out var value))
				{
					_descs.TryGetValue(text, out var value2);
					_icons.TryGetValue(text, out var value3);
					string k = text;
					list.Add(new SpotlightItem
					{
						Title = value,
						Subtitle = (value2 ?? ""),
						IconKey = (value3 ?? "info"),
						Badge = (isEnglish ? "Page" : "Trang"),
						Open = () =>
						{
							ShowPage(k);
						}
					});
				}
			}
		}
		if (chip != "Trang")
		{
			list.AddRange(ToolsWindow.SpotlightSuggestions("Tất cả", OpenToolsEntry).Take((chip == "Công cụ") ? 10 : 5));
		}
		return list;
	}

	private void OpenToolsEntry(ToolsSearchCore.SearchEntry entry)
	{
		if (entry == null)
		{
			return;
		}
		try
		{
			ToolsWindow.ShowForEntry(this, entry);
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.SpotlightTools", ex);
		}
	}

	internal void OpenPageFromSearch(string key)
	{
		if (string.IsNullOrEmpty(key))
		{
			return;
		}
		try
		{
			if (WindowState == WindowState.Minimized)
			{
				WindowState = WindowState.Normal;
			}
			Activate();
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.PageFromSearch", ex);
		}
		ShowPage(key);
	}

	private void OpenSpotlightFromBox()
	{
		if ((DateTime.UtcNow - _spotClosedAt).TotalMilliseconds < 500.0)
		{
			return;
		}
		string initialQuery = (TxtSearch.Text ?? "").Trim();
		try
		{
			FocusManager.SetFocusedElement(this, null);
			Keyboard.ClearFocus();
			SpotlightSearch.Show(this, BuildMainSpotlight(), initialQuery);
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.SearchBox", ex);
		}
	}

	private void TxtSearch_PreviewMouseDown(object sender, MouseButtonEventArgs e)
	{
		e.Handled = true;
		_spotClosedAt = DateTime.MinValue;
		OpenSpotlightFromBox();
	}

	private void TxtSearch_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
	{
		if (IsLoaded && IsActive)
		{
			Dispatcher.BeginInvoke(new Action(OpenSpotlightFromBox), DispatcherPriority.Input);
		}
	}

	private void InitRamView()
	{
		PreviewKeyDown += RamOverlay_PreviewKeyDown;
	}

	private static bool IsRamStickSection(object o)
	{
		if (o is InfoRow { Section: not null } infoRow)
		{
			return infoRow.Section.StartsWith("Thanh RAM", StringComparison.Ordinal);
		}
		return false;
	}

	private void ShowRamView(bool on)
	{
		IReadOnlyList<RamModuleInfo> readOnlyList = Collector.RamModules ?? new RamModuleInfo[0];
		bool flag = on && readOnlyList.Count > 0;
		if (InfoGrid.ItemsSource is ListCollectionView listCollectionView)
		{
			if (flag)
			{
				if (listCollectionView.Filter == null)
				{
					listCollectionView.Filter = (object o) => !IsRamStickSection(o);
				}
			}
			else if (listCollectionView.Filter != null)
			{
				listCollectionView.Filter = null;
			}
		}
		RamStrip.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (!flag)
		{
			CloseRamDetail();
			return;
		}
		GlancePanel.Visibility = Visibility.Collapsed;
		if (_ramSource != readOnlyList || RamCards.Children.Count == 0)
		{
			BuildRamStrip(readOnlyList);
		}
		if (InfoGrid.ItemsSource is ListCollectionView listCollectionView2)
		{
			TxtCount.Text = LanguageManager.T((listCollectionView2.Count == 1) ? "hdr.props.1" : "hdr.props", listCollectionView2.Count);
		}
	}

	private void BuildRamStrip(IReadOnlyList<RamModuleInfo> mods)
	{
		_ramSource = mods;
		RamCards.Children.Clear();
		bool ramSoldered = Collector.RamSoldered;
		int ramSlotsTotal = Collector.RamSlotsTotal;
		int num = Enumerable.Count(mods, (RamModuleInfo m) => m.Onboard);
		int num2 = mods.Count - num;
		int num3 = ((ramSlotsTotal > 0) ? Math.Max(0, ramSlotsTotal - num) : ramSlotsTotal);
		int num4 = ((num3 > 0) ? Math.Max(0, num3 - num2) : 0);
		bool flag = num4 > 0 && !ramSoldered && num3 <= 16;
		if (ramSoldered)
		{
			RamStripTitle.Text = L("RAM hàn sẵn trên bo mạch", "Onboard memory");
			RamStripHint.Text = L("Bấm để xem chi tiết", "Click for details") + "   ·   " + L("không có khe cắm rời", "no removable slots");
		}
		else
		{
			RamStripTitle.Text = L($"Thanh RAM đang cắm ({num2})", $"Installed memory modules ({num2})");
			RamStripHint.Text = L("Bấm vào thanh RAM để xem chi tiết", "Click a module for details") + ((num3 > 0) ? ("   ·   " + L($"{num2}/{num3} khe", $"{num2}/{num3} slots")) : "");
		}
		BuildRamSlotBoard(mods, ramSlotsTotal, num2, num3);
		bool flag2 = mods.Count > 1 && mods.Select((RamModuleInfo m) => m.CapacityText + "|" + m.TypeSpeed + "|" + m.Vendor + "|" + ((m.RunMts > 0) ? m.RunMts : m.SpeedMts)).Distinct().Count() == 1;
		if ((ramSoldered | flag2) || mods.Count > 4)
		{
			RamCards.Children.Add(MakeRamSummaryCard(mods, flag2));
		}
		else
		{
			foreach (RamModuleInfo mod in mods)
			{
				RamCards.Children.Add(MakeRamCard(mod));
			}
		}
		if (flag)
		{
			for (int num5 = 0; num5 < Math.Min(num4, 8); num5++)
			{
				RamCards.Children.Add(MakeEmptySlotCard());
			}
		}
	}

	private TextBlock Tb(string text, double size, bool bold, string brushKey)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			FontSize = size,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		if (bold)
		{
			textBlock.FontWeight = FontWeights.SemiBold;
		}
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
		return textBlock;
	}

	private Border MakeRamCard(RamModuleInfo m)
	{
		Border card = new Border
		{
			MinWidth = 248.0,
			MaxWidth = 340.0,
			Margin = new Thickness(0.0, 0.0, 8.0, 6.0),
			Padding = new Thickness(12.0, 7.0, 12.0, 7.0),
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(1.0),
			Cursor = Cursors.Hand,
			SnapsToDevicePixels = true,
			ToolTip = m.Title + ((m.PartNumber.Length > 0) ? ("\n" + m.PartNumber) : "")
		};
		card.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		card.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel2.Children.Add(new System.Windows.Controls.Image
		{
			Width = 14.0,
			Height = 14.0,
			Margin = new Thickness(0.0, 0.0, 5.0, 0.0),
			Source = Icons.Get("ram"),
			VerticalAlignment = VerticalAlignment.Center
		});
		stackPanel2.Children.Add(Tb(m.Locator, 11.0, bold: true, "TextMutedBrush"));
		Ellipse ellipse = new Ellipse
		{
			Width = 6.0,
			Height = 6.0,
			Margin = new Thickness(5.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		ellipse.SetResourceReference(Shape.FillProperty, "OkBrush");
		stackPanel2.Children.Add(ellipse);
		stackPanel.Children.Add(stackPanel2);
		TextBlock textBlock = Tb(m.CapacityText, 18.0, bold: true, "TextBrush");
		textBlock.FontWeight = FontWeights.Bold;
		stackPanel.Children.Add(textBlock);
		Grid.SetColumn(stackPanel, 0);
		grid.Children.Add(stackPanel);
		StackPanel stackPanel3 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel3.Children.Add(Tb(m.TypeSpeed + ((m.Vendor.Length > 0) ? ("  ·  " + m.Vendor) : ""), 11.5, bold: false, "TextMutedBrush"));
		long num = ((m.RunMts > 0) ? m.RunMts : m.SpeedMts);
		TextBlock textBlock2 = Tb((num > 0) ? (L($"Bus {num} MT/s", $"Bus {num} MT/s") + (m.Ecc ? "  ·  ECC" : "")) : LanguageManager.Translate(m.Form), 11.0, bold: true, "AccentDarkBrush");
		textBlock2.Margin = new Thickness(0.0, 2.0, 0.0, 0.0);
		stackPanel3.Children.Add(textBlock2);
		Grid.SetColumn(stackPanel3, 1);
		grid.Children.Add(stackPanel3);
		if (num > 0)
		{
			HelpDot element = new HelpDot
			{
				Key = "ram.bus",
				Value = BusValueOf(m),
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
			};
			Grid.SetColumn(element, 2);
			grid.Children.Add(element);
		}
		card.Child = grid;
		card.MouseEnter += (object s, MouseEventArgs e) =>
		{
			card.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
			card.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
		};
		card.MouseLeave += (object s, MouseEventArgs e) =>
		{
			card.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
			card.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		};
		int idx = m.Index - 1;
		card.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			ShowRamDetail(idx);
			e.Handled = true;
		};
		return card;
	}

	private static TextBlock ThemedText(string text, double size, FontWeight weight, string fg)
	{
		TextBlock textBlock = new TextBlock();
		textBlock.Text = text;
		textBlock.FontSize = size;
		textBlock.FontWeight = weight;
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, fg);
		return textBlock;
	}

	private static string RamOnboardLine(string capFallback)
	{
		long ramOnboardBytes = Collector.RamOnboardBytes;
		string text = ((ramOnboardBytes > 0) ? RamSlotMath.FormatGb((double)ramOnboardBytes / 1073741824.0, LanguageManager.Culture) : (capFallback ?? ""));
		string text2 = Collector.RamOnboardType ?? "";
		if (text.Length == 0)
		{
			if (text2.Length <= 0)
			{
				return L("RAM hàn sẵn trên bo mạch", "Onboard memory");
			}
			return L("RAM hàn sẵn trên bo mạch (" + text2 + ")", "Onboard memory (" + text2 + ")");
		}
		if (text2.Length <= 0)
		{
			return L(text + " hàn sẵn trên bo mạch", text + " onboard");
		}
		return L(text + " hàn sẵn trên bo mạch (" + text2 + ")", text + " onboard (" + text2 + ")");
	}

	private void BuildRamSlotBoard(IReadOnlyList<RamModuleInfo> mods, int total, int sockUsed, int sockTotal)
	{
		try
		{
			bool ramSoldered = Collector.RamSoldered;
			List<RamSlotCell> list = RamSlotMath.Layout(mods.Select((RamModuleInfo m) => (Locator: m.Locator, Capacity: m.CapacityText, Detail: m.TypeSpeed + ((m.Vendor.Length > 0) ? (" · " + m.Vendor) : ""), Onboard: m.Onboard)).ToList(), total, ramSoldered);
			if (list.Count == 0)
			{
				RamSlotBoard.Visibility = Visibility.Collapsed;
				return;
			}
			string text = (ramSoldered ? "" : LanguageManager.Translate(RamSlotMath.ChannelMode(from c in list
				where c.Occupied && !c.Onboard
				select c.ChannelKey)));
			bool flag = list.Any((RamSlotCell c) => c.Onboard);
			string text2 = (ramSoldered ? L("Hàn sẵn trên bo mạch   ·   không có khe cắm rời", "Onboard   ·   no removable slots") : (((text.Length > 0) ? (text + "   ·   ") : "") + ((sockTotal > 0) ? L($"{sockUsed}/{sockTotal} khe đã cắm", $"{sockUsed}/{sockTotal} slots used") : L($"{sockUsed} thanh", $"{sockUsed} modules")) + (flag ? L("   ·   có RAM hàn trên bo", "   ·   soldered RAM present") : "")));
			DockPanel dockPanel = new DockPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
			};
			TextBlock textBlock = new TextBlock
			{
				FontSize = 11.0,
				VerticalAlignment = VerticalAlignment.Center,
				Text = text2
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			DockPanel.SetDock(textBlock, Dock.Right);
			dockPanel.Children.Add(textBlock);
			dockPanel.Children.Add(ThemedText(ramSoldered ? L("BỘ NHỚ TRÊN BO MẠCH", "ONBOARD MEMORY") : L("SƠ ĐỒ KHE RAM", "MEMORY SLOT MAP"), 10.5, FontWeights.Bold, "TextMutedBrush"));
			bool compact = list.Count > 4;
			int columns = Math.Max(1, Math.Min(8, list.Count));
			UniformGrid uniformGrid = new UniformGrid
			{
				Columns = columns,
				Margin = new Thickness(0.0, 0.0, -8.0, 0.0)
			};
			foreach (RamSlotCell item in list)
			{
				FrameworkElement frameworkElement = SlotRow(item, compact);
				frameworkElement.Margin = new Thickness(0.0, 0.0, 8.0, 2.0);
				uniformGrid.Children.Add(frameworkElement);
			}
			RamSlotBoard.Child = new StackPanel
			{
				Children = 
				{
					(UIElement)dockPanel,
					(UIElement)uniformGrid
				}
			};
			RamSlotBoard.Padding = new Thickness(12.0, 7.0, 12.0, 7.0);
			RamSlotBoard.CornerRadius = new CornerRadius(10.0);
			RamSlotBoard.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
			RamSlotBoard.BorderThickness = new Thickness(1.0);
			RamSlotBoard.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
			RamSlotBoard.Visibility = Visibility.Visible;
		}
		catch (Exception ex)
		{
			Diag.Silent("Ram.SlotBoard", ex);
			RamSlotBoard.Visibility = Visibility.Collapsed;
		}
	}

	private FrameworkElement SlotRow(RamSlotCell c, bool compact = false)
	{
		DockPanel dockPanel = new DockPanel
		{
			Height = 26.0
		};
		if (c.Channel.Length > 0)
		{
			Border border = new Border
			{
				Width = 22.0,
				Height = 20.0,
				CornerRadius = new CornerRadius(5.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center,
				Child = ThemedText(c.Channel, 10.5, FontWeights.Bold, "TextBrush"),
				ToolTip = L("Kênh bộ nhớ " + c.Channel, "Memory channel " + c.Channel)
			};
			border.SetResourceReference(Border.BackgroundProperty, "NaBgBrush");
			((TextBlock)border.Child).HorizontalAlignment = HorizontalAlignment.Center;
			DockPanel.SetDock(border, Dock.Left);
			dockPanel.Children.Add(border);
		}
		if (!c.Occupied)
		{
			Grid grid = new Grid();
			System.Windows.Shapes.Rectangle rectangle = new System.Windows.Shapes.Rectangle
			{
				RadiusX = 5.0,
				RadiusY = 5.0,
				StrokeThickness = 1.2,
				StrokeDashArray = new DoubleCollection { 4.0, 3.0 },
				Fill = System.Windows.Media.Brushes.Transparent
			};
			rectangle.SetResourceReference(Shape.StrokeProperty, "LineStrongBrush");
			grid.Children.Add(rectangle);
			TextBlock textBlock = ThemedText(L("Khe trống", "Empty slot"), 11.0, FontWeights.Normal, "TextMutedBrush");
			textBlock.Margin = new Thickness(10.0, 0.0, 0.0, 0.0);
			grid.Children.Add(textBlock);
			dockPanel.Children.Add(grid);
			return dockPanel;
		}
		bool flag = c.Onboard && c.OnboardCount > 0;
		string text;
		if (flag)
		{
			text = ((c.OnboardCount > 1) ? L($"RAM hàn sẵn trên bo mạch - SMBIOS báo {c.OnboardCount} mục (chip / kênh), không phải khe cắm", $"Onboard memory - SMBIOS lists {c.OnboardCount} entries (chips / channels), not slots") : L("RAM hàn sẵn trên bo mạch - không phải khe cắm", "Onboard memory - not a slot"));
		}
		else
		{
			text = c.Locator;
		}
		if (c.Detail.Length > 0)
		{
			text = ((text.Length > 0) ? (text + "\n") : "") + c.Detail;
		}
		Grid grid2 = new Grid
		{
			Cursor = Cursors.Hand,
			ToolTip = text
		};
		grid2.RowDefinitions.Add(new RowDefinition());
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(3.0)
		});
		Border border2 = new Border
		{
			CornerRadius = new CornerRadius(4.0, 4.0, 1.0, 1.0),
			Padding = new Thickness(8.0, 0.0, 8.0, 0.0),
			BorderThickness = new Thickness(1.0)
		};
		border2.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border2.SetResourceReference(Border.BorderBrushProperty, "TempCoolBrush");
		DockPanel dockPanel2 = new DockPanel();
		TextBlock textBlock2 = ThemedText(c.Capacity, 11.5, FontWeights.Bold, "TextBrush");
		textBlock2.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		DockPanel.SetDock(textBlock2, Dock.Right);
		dockPanel2.Children.Add(textBlock2);
		string text2 = (flag ? L("Hàn sẵn trên bo mạch", "Onboard") : c.Locator);
		TextBlock textBlock3 = ThemedText((compact && !flag) ? "" : string.Join(" · ", new string[2] { text2, c.Detail }.Where((string s) => !string.IsNullOrWhiteSpace(s))), 11.0, FontWeights.Normal, "TextMutedBrush");
		textBlock3.TextTrimming = TextTrimming.CharacterEllipsis;
		dockPanel2.Children.Add(textBlock3);
		border2.Child = dockPanel2;
		grid2.Children.Add(border2);
		if (!flag)
		{
			Border element = new Border
			{
				Background = new SolidColorBrush(Gold),
				CornerRadius = new CornerRadius(0.0, 0.0, 2.0, 2.0),
				Margin = new Thickness(5.0, 0.0, 5.0, 0.0)
			};
			Grid.SetRow(element, 1);
			grid2.Children.Add(element);
		}
		int idx = c.ModuleIndex;
		grid2.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			if (idx >= 0)
			{
				ShowRamDetail(idx);
			}
			e.Handled = true;
		};
		dockPanel.Children.Add(grid2);
		return dockPanel;
	}

	private Border MakeRamSummaryCard(IReadOnlyList<RamModuleInfo> mods, bool uniform)
	{
		RamModuleInfo ramModuleInfo = mods[0];
		long num = ((ramModuleInfo.RunMts > 0) ? ramModuleInfo.RunMts : ramModuleInfo.SpeedMts);
		bool ramSoldered = Collector.RamSoldered;
		List<string> list = new List<string>();
		string text;
		if (ramSoldered)
		{
			text = RamOnboardLine((mods.Count == 1) ? ramModuleInfo.CapacityText : "");
			if ((((Collector.RamOnboardType ?? "").Length == 0) & uniform) && ramModuleInfo.TypeSpeed.Length > 0)
			{
				list.Add(ramModuleInfo.TypeSpeed);
			}
			if ((uniform || mods.Count == 1) && num > 0)
			{
				list.Add("Bus " + num + " MT/s");
			}
			if ((uniform || mods.Count == 1) && VendorShown(ramModuleInfo).Length > 0)
			{
				list.Add(ramModuleInfo.Vendor);
			}
			list.Add(L("Không nâng cấp được", "Not upgradable"));
		}
		else
		{
			text = (uniform ? (mods.Count + " × " + ramModuleInfo.CapacityText) : L($"{mods.Count} thanh RAM — bấm để xem từng thanh", $"{mods.Count} modules — click for details"));
			if (uniform && ramModuleInfo.TypeSpeed.Length > 0)
			{
				list.Add(ramModuleInfo.TypeSpeed);
			}
			if (uniform && num > 0)
			{
				list.Add("Bus " + num + " MT/s");
			}
			if (uniform && ramModuleInfo.Vendor.Length > 0 && !ramModuleInfo.Vendor.StartsWith("Không xác định", StringComparison.Ordinal))
			{
				list.Add(ramModuleInfo.Vendor);
			}
		}
		Border card = new Border
		{
			Margin = new Thickness(0.0, 0.0, 8.0, 6.0),
			Padding = new Thickness(12.0, 7.0, 12.0, 7.0),
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(1.0),
			Cursor = Cursors.Hand,
			ToolTip = (ramSoldered ? L("Bấm để xem chi tiết (← / → để chuyển giữa các mục SMBIOS)", "Click for details (← / → to switch SMBIOS entries)") : L("Bấm để xem chi tiết từng thanh (← / → để chuyển thanh)", "Click for per-module details (← / → to switch)"))
		};
		card.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		card.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(new System.Windows.Controls.Image
		{
			Width = 16.0,
			Height = 16.0,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			Source = Icons.Get("ram"),
			VerticalAlignment = VerticalAlignment.Center
		});
		TextBlock textBlock = Tb(text, 15.0, bold: true, "TextBrush");
		textBlock.FontWeight = FontWeights.Bold;
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		textBlock.TextTrimming = TextTrimming.None;
		stackPanel.Children.Add(textBlock);
		if (list.Count > 0)
		{
			TextBlock textBlock2 = Tb("   ·   " + string.Join("   ·   ", list), 12.0, bold: false, "TextMutedBrush");
			textBlock2.VerticalAlignment = VerticalAlignment.Center;
			stackPanel.Children.Add(textBlock2);
		}
		card.Child = stackPanel;
		card.MouseEnter += (object s, MouseEventArgs e) =>
		{
			card.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
			card.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
		};
		card.MouseLeave += (object s, MouseEventArgs e) =>
		{
			card.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
			card.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		};
		card.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
		{
			ShowRamDetail(0);
			e.Handled = true;
		};
		return card;
	}

	private FrameworkElement MakeEmptySlotCard()
	{
		Grid grid = new Grid
		{
			Width = 170.0,
			Height = 54.0,
			Margin = new Thickness(0.0, 0.0, 8.0, 6.0)
		};
		System.Windows.Shapes.Rectangle rectangle = new System.Windows.Shapes.Rectangle
		{
			RadiusX = 10.0,
			RadiusY = 10.0,
			StrokeThickness = 1.4,
			StrokeDashArray = new DoubleCollection { 4.0, 3.0 },
			Fill = System.Windows.Media.Brushes.Transparent
		};
		rectangle.SetResourceReference(Shape.StrokeProperty, "LineBrush");
		grid.Children.Add(rectangle);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		TextBlock textBlock = Tb("+", 18.0, bold: true, "TextMutedBrush");
		textBlock.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		StackPanel stackPanel2 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel2.Children.Add(Tb(L("Khe trống", "Empty slot"), 11.5, bold: true, "TextMutedBrush"));
		stackPanel2.Children.Add(Tb(L("Nâng cấp được", "Upgradable"), 10.5, bold: false, "OkBrush"));
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(stackPanel2);
		grid.Children.Add(stackPanel);
		grid.ToolTip = L("Khe RAM còn trống (theo SMBIOS) - có thể gắn thêm RAM", "Free RAM slot (per SMBIOS)");
		return grid;
	}

	private void ShowRamDetail(int idx)
	{
		IReadOnlyList<RamModuleInfo> ramSource = _ramSource;
		if (ramSource == null || idx < 0 || idx >= ramSource.Count)
		{
			return;
		}
		_ramSel = idx;
		RamModuleInfo ramModuleInfo = ramSource[idx];
		RamPopTitle.Text = RamName(ramModuleInfo, ramSource) + "  ·  " + ramModuleInfo.TypeSpeed;
		RamPopSub.Text = (VendorShown(ramModuleInfo) + " " + ramModuleInfo.CapacityText + ((ramModuleInfo.PartNumber.Length > 0) ? ("  ·  " + ramModuleInfo.PartNumber) : "")).Trim();
		BuildRamTabs(ramSource, idx);
		RamPopTiles.Children.Clear();
		long num = ((ramModuleInfo.RunMts > 0) ? ramModuleInfo.RunMts : ramModuleInfo.SpeedMts);
		AddTile(L("Dung lượng", "Capacity"), ramModuleInfo.CapacityText, accent: true);
		AddTile(L("Tốc độ đang chạy", "Running speed"), (num > 0) ? (num + " MT/s") : "N/A", accent: false, (num > 0) ? "ram.bus" : null, BusValueOf(ramModuleInfo));
		AddTile(L("Điện áp", "Voltage"), (ramModuleInfo.Voltage.Length > 0) ? ramModuleInfo.Voltage : "N/A", accent: false);
		AddTile(L("Dạng chân", "Form factor"), (ramModuleInfo.Form.Length > 0) ? LanguageManager.Translate(ramModuleInfo.Form.Split(new string[1] { " - " }, StringSplitOptions.None)[0]) : "N/A", accent: false);
		RamPopRows.Children.Clear();
		foreach (InfoRow row in ramModuleInfo.Rows)
		{
			if (row.Live != null)
			{
				try
				{
					row.Value = row.Live();
				}
				catch (Exception ex)
				{
					Diag.Silent("RamPopup.Live", ex);
				}
			}
			string text = row.DisplayValue ?? "";
			if (string.IsNullOrWhiteSpace(text) && !row.HasGoogleLookup)
			{
				continue;
			}
			Grid grid = new Grid
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 0.0)
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(190.0)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			Border border = new Border
			{
				BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0),
				Padding = new Thickness(2.0, 9.0, 2.0, 9.0),
				Child = grid
			};
			border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
			TextBlock textBlock = Tb(row.DisplayField, 12.5, bold: false, "TextMutedBrush");
			textBlock.TextWrapping = TextWrapping.Wrap;
			textBlock.TextTrimming = TextTrimming.None;
			textBlock.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
			grid.Children.Add(textBlock);
			TextBlock textBlock2 = Tb(text, 13.0, row.IsHighlight, row.IsGuess ? "EstBrush" : "TextBrush");
			TextBlock textBlock3 = Ui.MarkEstimate(textBlock2, row.IsEstimate);
			if (textBlock3 != null)
			{
				WrapPanel element = new WrapPanel
				{
					Children = 
					{
						(UIElement)textBlock2,
						(UIElement)textBlock3
					}
				};
				Grid.SetColumn(element, 1);
				grid.Children.Add(element);
			}
			else
			{
				Grid.SetColumn(textBlock2, 1);
				grid.Children.Add(textBlock2);
			}
			if (row.HasGoogleLookup)
			{
				string url = row.GoogleUrl;
				Button button = new Button
				{
					Content = "Google ↗",
					Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
					Margin = new Thickness(10.0, 0.0, 0.0, 0.0),
					FontSize = 11.5,
					Cursor = Cursors.Hand,
					VerticalAlignment = VerticalAlignment.Center,
					ToolTip = row.GoogleTip
				};
				button.Click += (object s, RoutedEventArgs e) =>
				{
					InfoRow.OpenExternal(url);
				};
				Grid.SetColumn(button, 2);
				grid.Children.Add(button);
			}
			if (row.HasHelp)
			{
				HelpDot element2 = new HelpDot
				{
					DataContext = row,
					Margin = new Thickness(8.0, 0.0, 2.0, 0.0)
				};
				Grid.SetColumn(element2, 3);
				grid.Children.Add(element2);
			}
			RamPopRows.Children.Add(border);
		}
		RamPopupCard.Width = Math.Max(420.0, Math.Min(780.0, ActualWidth - 80.0));
		RamPopupCard.MaxHeight = Math.Max(320.0, ActualHeight - 90.0);
		RamPopBodyScroll.ScrollToTop();
		RamOverlay.Visibility = Visibility.Visible;
	}

	private void BuildRamTabs(IReadOnlyList<RamModuleInfo> mods, int sel)
	{
		RamPopTabs.Children.Clear();
		for (int i = 0; i < mods.Count; i++)
		{
			RamModuleInfo ramModuleInfo = mods[i];
			bool flag = i == sel;
			ClickableBorder chip = new ClickableBorder
			{
				CornerRadius = new CornerRadius(10.0),
				BorderThickness = new Thickness(1.0),
				Padding = new Thickness(12.0, 7.0, 14.0, 7.0),
				Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
				Cursor = Cursors.Hand,
				ToolTip = ramModuleInfo.Title
			};
			chip.SetResourceReference(Border.BackgroundProperty, flag ? "AccentSoftBrush" : "Surface2Brush");
			chip.SetResourceReference(Border.BorderBrushProperty, flag ? "AccentBrush" : "LineBrush");
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel.Children.Add(new System.Windows.Controls.Image
			{
				Width = 15.0,
				Height = 15.0,
				Margin = new Thickness(0.0, 0.0, 7.0, 0.0),
				Source = Icons.Get("ram"),
				VerticalAlignment = VerticalAlignment.Center
			});
			TextBlock textBlock = Tb(RamName(ramModuleInfo, mods), 12.5, bold: true, flag ? "AccentDarkBrush" : "TextBrush");
			textBlock.TextTrimming = TextTrimming.None;
			TextBlock textBlock2 = Tb(ramModuleInfo.CapacityText + "  ·  " + ramModuleInfo.TypeSpeed, 12.0, bold: false, "TextMutedBrush");
			textBlock2.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
			textBlock2.TextTrimming = TextTrimming.None;
			stackPanel.Children.Add(textBlock);
			stackPanel.Children.Add(textBlock2);
			chip.Child = stackPanel;
			if (!flag)
			{
				chip.MouseEnter += (object s, MouseEventArgs e) =>
				{
					chip.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
				};
				chip.MouseLeave += (object s, MouseEventArgs e) =>
				{
					chip.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
				};
			}
			int idx = i;
			chip.Click += (object s, RoutedEventArgs e) =>
			{
				if (idx != _ramSel)
				{
					ShowRamDetail(idx);
				}
			};
			RamPopTabs.Children.Add(chip);
		}
	}

	private static string RamName(RamModuleInfo m, IReadOnlyList<RamModuleInfo> mods)
	{
		if (mods == null || Enumerable.Count(mods, (RamModuleInfo x) => x.Locator == m.Locator) <= 1)
		{
			if (m.Locator.Length <= 0)
			{
				return "#" + m.Index;
			}
			return m.Locator;
		}
		if (m.Onboard)
		{
			return L($"Thiết bị nhớ {m.Index}", $"Memory device {m.Index}");
		}
		return (LanguageManager.IsEnglish ? "Module " : "Thanh ") + m.Index;
	}

	private static string VendorShown(RamModuleInfo m)
	{
		if (!m.Vendor.StartsWith("Không xác định", StringComparison.Ordinal) && !m.Vendor.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase))
		{
			return m.Vendor;
		}
		return "";
	}

	private static string BusValueOf(RamModuleInfo m)
	{
		InfoRow infoRow = m.Rows?.FirstOrDefault((InfoRow x) => x.Field != null && x.Field.StartsWith("Bus (", StringComparison.Ordinal));
		if (infoRow != null)
		{
			return infoRow.Value;
		}
		long num = ((m.RunMts > 0) ? m.RunMts : m.SpeedMts);
		if (num <= 0)
		{
			return "";
		}
		return num + " MT/s";
	}

	private void AddTile(string label, string value, bool accent, string helpKey = null, string helpValue = null)
	{
		Border border = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(12.0, 9.0, 12.0, 10.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, accent ? "AccentSoftBrush" : "NaBgBrush");
		StackPanel stackPanel = new StackPanel();
		if (helpKey != null)
		{
			DockPanel dockPanel = new DockPanel
			{
				LastChildFill = true
			};
			HelpDot element = new HelpDot
			{
				Key = helpKey,
				Value = (helpValue ?? value)
			};
			DockPanel.SetDock(element, Dock.Right);
			dockPanel.Children.Add(element);
			dockPanel.Children.Add(Tb(label, 11.0, bold: false, "TextMutedBrush"));
			stackPanel.Children.Add(dockPanel);
		}
		else
		{
			stackPanel.Children.Add(Tb(label, 11.0, bold: false, "TextMutedBrush"));
		}
		TextBlock textBlock = Tb(value, 17.0, bold: true, accent ? "AccentDarkBrush" : "TextBrush");
		textBlock.Margin = new Thickness(0.0, 2.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock);
		border.Child = stackPanel;
		RamPopTiles.Children.Add(border);
	}

	private void CloseRamDetail()
	{
		if (RamOverlay.Visibility == Visibility.Visible)
		{
			RamOverlay.Visibility = Visibility.Collapsed;
		}
	}

	private void RamStep(int d)
	{
		if (_ramSource != null)
		{
			int num = _ramSel + d;
			if (num >= 0 && num < _ramSource.Count)
			{
				ShowRamDetail(num);
			}
		}
	}

	private void RamOverlay_PreviewKeyDown(object sender, KeyEventArgs e)
	{
		if (RamOverlay.Visibility == Visibility.Visible)
		{
			if (e.Key == Key.Escape)
			{
				CloseRamDetail();
				e.Handled = true;
			}
			else if (e.Key == Key.Left)
			{
				RamStep(-1);
				e.Handled = true;
			}
			else if (e.Key == Key.Right)
			{
				RamStep(1);
				e.Handled = true;
			}
		}
	}

	private void RamOverlay_BackdropDown(object sender, MouseButtonEventArgs e)
	{
		CloseRamDetail();
		e.Handled = true;
	}

	private void RamPopupCard_Down(object sender, MouseButtonEventArgs e)
	{
		e.Handled = true;
	}

	private void RamPopClose_Click(object sender, MouseButtonEventArgs e)
	{
		CloseRamDetail();
		e.Handled = true;
	}

	private void OnRemoteConfig(RemoteConfig cfg)
	{
		try
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				ApplyRemoteConfig(cfg);
			}));
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.Catch", ex);
		}
	}

	private void ApplyRemoteConfig(RemoteConfig cfg)
	{
		if (cfg == null)
		{
			return;
		}
		try
		{
			ApplySponsor(cfg.Ad);
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.ApplySponsor", ex);
		}
		try
		{
			ApplyNotice(cfg.Notice);
		}
		catch (Exception ex2)
		{
			Diag.Silent("MainWindow.ApplyNotice", ex2);
		}
		try
		{
			ApplyUpdate(cfg.Update);
		}
		catch (Exception ex3)
		{
			Diag.Silent("MainWindow.ApplyUpdate", ex3);
		}
		try
		{
			RefreshUpdateBadge();
		}
		catch (Exception ex4)
		{
			Diag.Silent("MainWindow.RefreshUpdateBadge", ex4);
		}
	}

	private void ApplySponsor(RemoteAdConfig ad)
	{
		_adLatest = ad;
		EnsureAdTimer();
		if (ad == null || ad.Offline)
		{
			ShowHouseSponsor();
			return;
		}
		if (!ad.IsActive || string.IsNullOrEmpty(ad.TargetUrl) || string.IsNullOrWhiteSpace(ad.Title))
		{
			_sponsorIsHouse = true;
			_sponsorCampaign = 0;
			_sponsorHtml = false;
			_sponsorUrl = null;
			SetSponsorVisible(show: false);
			return;
		}
		_sponsorIsHouse = false;
		_sponsorCampaign = ad.CampaignId;
		_sponsorUrl = ad.TargetUrl;
		_sponsorHtml = ad.IsHtml && ShowHtmlSponsor(ad);
		TxtSponsorBadge.Text = (string.IsNullOrWhiteSpace(ad.Badge) ? Tr("sponsor.badge") : ad.Badge).Trim().ToUpperInvariant();
		txtAdTitle.Text = ad.Title ?? "";
		txtAdDesc.Text = ad.Subtitle ?? "";
		TxtSponsorDomain.Text = SponsorCard.DomainOf(ad.TargetUrl) + "  ↗";
		TxtSponsorInitials.Text = SponsorCard.Initials(ad.Title);
		cardSponsor.ToolTip = ad.TargetUrl;
		if (string.IsNullOrEmpty(ad.ImageUrl))
		{
			SponsorImage.Source = null;
			_sponsorImageUrl = null;
		}
		else if (ad.ImageUrl != _sponsorImageUrl)
		{
			_sponsorImageUrl = ad.ImageUrl;
			try
			{
				BitmapImage bitmapImage = new BitmapImage();
				bitmapImage.BeginInit();
				bitmapImage.UriSource = new Uri(ad.ImageUrl);
				bitmapImage.DecodePixelWidth = 400;
				bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
				bitmapImage.EndInit();
				bitmapImage.DownloadFailed += (object? s, ExceptionEventArgs e) =>
				{
					SponsorImage.Source = null;
					ApplySponsorCompact();
				};
				bitmapImage.DecodeFailed += (object? s, ExceptionEventArgs e) =>
				{
					SponsorImage.Source = null;
					ApplySponsorCompact();
				};
				SponsorImage.Source = bitmapImage;
			}
			catch (Exception)
			{
				SponsorImage.Source = null;
			}
		}
		ApplySponsorCompact();
		SetSponsorVisible(show: true);
	}

	private void ShowHouseSponsor(int defaultCampaignId = 0)
	{
		_sponsorHtml = false;
		_sponsorIsHouse = defaultCampaignId <= 0;
		_sponsorCampaign = defaultCampaignId;
		_sponsorUrl = "https://t.me/Cong_Profile";
		_sponsorImageUrl = null;
		SponsorImage.Source = null;
		TxtSponsorBadge.Text = Tr("sponsor.house.badge");
		txtAdTitle.Text = "Nguyễn Chí Công";
		TxtSponsorDomain.Text = "t.me/Cong_Profile  ↗";
		TxtSponsorInitials.Text = "NC";
		txtAdDesc.Text = Tr("sponsor.house.desc");
		cardSponsor.ToolTip = "https://t.me/Cong_Profile";
		ApplySponsorCompact();
		SetSponsorVisible(show: true);
	}

	private void ApplySponsorCompact()
	{
		bool sponsorHtml = _sponsorHtml;
		SponsorHtmlHost.Visibility = ((!sponsorHtml) ? Visibility.Collapsed : Visibility.Visible);
		SponsorInfoRow.Visibility = (sponsorHtml ? Visibility.Collapsed : Visibility.Visible);
		txtAdDesc.Visibility = ((sponsorHtml || string.IsNullOrWhiteSpace(txtAdDesc.Text)) ? Visibility.Collapsed : Visibility.Visible);
		SponsorImage.Visibility = ((sponsorHtml || SponsorImage.Source == null) ? Visibility.Collapsed : Visibility.Visible);
		TxtAdToggle.Text = "✕";
		btnAdClose.ToolTip = Tr("sponsor.close");
	}

	private void EnsureAdTimer()
	{
		if (_adTimer != null)
		{
			return;
		}
		_adTimer = new DispatcherTimer(DispatcherPriority.Background)
		{
			Interval = TimeSpan.FromSeconds(1L)
		};
		_adTimer.Tick += (object? s, EventArgs e) =>
		{
			try
			{
				CountAdView();
			}
			catch (Exception ex)
			{
				Diag.Silent("MainWindow.AdTimer", ex);
			}
		};
		_adTimer.Start();
		Closed += (object? s, EventArgs e) =>
		{
			_adTimer.Stop();
		};
	}

	private void CountAdView()
	{
		RemoteAdConfig adLatest = _adLatest;
		if (!_sponsorIsHouse && adLatest != null && _sponsorViewedCampaign != adLatest.CampaignId && cardSponsor.Visibility == Visibility.Visible && cardSponsor.Opacity > 0.5 && IsActive && WindowState != WindowState.Minimized)
		{
			_adViewSec++;
			if (!(_adViewSec + 0.001 < (double)Math.Max(0, adLatest.MinViewSec)))
			{
				_sponsorViewedCampaign = adLatest.CampaignId;
				_adViewSec = 0.0;
				AppTelemetryService.TrackAdView(adLatest.CampaignId);
			}
		}
	}

	private void ApplyNotice(RemoteNotice n)
	{
		if (n == null || !n.IsActive)
		{
			_noticeKey = null;
			_noticeUrl = null;
			_noticeDismissedKey = null;
			_noticeCountdownKey = null;
			StopNoticeCountdown();
			if (_noticeShown)
			{
				SlideNotice(show: false);
			}
			else
			{
				NoticeCard.Visibility = Visibility.Collapsed;
			}
			return;
		}
		_noticeKey = (n.Level ?? "info") + "|" + n.Id + "|" + n.Stamp + "|" + n.Text;
		_noticeUrl = n.ActionUrl;
		if (_noticeKey == _noticeDismissedKey)
		{
			StopNoticeCountdown();
			if (_noticeShown)
			{
				SlideNotice(show: false);
			}
			return;
		}
		string name = "AccentSoftBrush";
		string name2 = "AccentBrush";
		string text = "\ud83d\udce2";
		if (n.Level == "critical")
		{
			name = "ErrBgBrush";
			name2 = "ErrBrush";
			text = "\ud83d\udea8";
		}
		else if (n.Level == "warning")
		{
			name = "WarnBgBrush";
			name2 = "WarnBrush";
			text = "⚠";
		}
		NoticeCard.SetResourceReference(Border.BackgroundProperty, name);
		NoticeCard.SetResourceReference(Border.BorderBrushProperty, name2);
		NoticeCard.Cursor = (string.IsNullOrEmpty(_noticeUrl) ? Cursors.Arrow : Cursors.Hand);
		NoticeCard.ToolTip = _noticeUrl;
		TxtNoticeIcon.Text = text;
		TxtNotice.Text = n.Text;
		SlideNotice(show: true);
		if (_noticeCountdownKey != _noticeKey)
		{
			_noticeCountdownKey = _noticeKey;
			StartNoticeCountdown(n.AutoDismissSeconds);
		}
		if (!(n.Level == "critical") || n.Id == _noticePopupShownId)
		{
			return;
		}
		_noticePopupShownId = n.Id;
		string text2 = n.Text;
		string url = n.ActionUrl;
		Dispatcher.BeginInvoke((Action)(() =>
		{
			try
			{
				if (string.IsNullOrEmpty(url))
				{
					AppDialog.Show(this, text2, AppTelemetryService.DefaultAppName, MessageBoxButton.OK, MessageBoxImage.Exclamation);
				}
				else if (AppDialog.Show(this, text2 + "\n\n" + Tr("notice.open"), AppTelemetryService.DefaultAppName, MessageBoxButton.YesNo, MessageBoxImage.Exclamation) == MessageBoxResult.Yes)
				{
					AppTelemetryService.OpenUrl(url);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("MainWindow.NoticePopup", ex);
			}
		}), DispatcherPriority.Background);
	}

	private void SlideNotice(bool show)
	{
		if (show == _noticeShown && (show ? (NoticeCard.Visibility == Visibility.Visible) : (NoticeCard.Visibility != Visibility.Visible)))
		{
			return;
		}
		_noticeShown = show;
		if (show)
		{
			if (NoticeCard.Visibility != Visibility.Visible)
			{
				NoticeScale.ScaleY = 0.0;
				NoticeCard.Visibility = Visibility.Visible;
			}
			NoticeScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180L))
			{
				EasingFunction = new QuadraticEase
				{
					EasingMode = EasingMode.EaseOut
				}
			});
			return;
		}
		DoubleAnimation doubleAnimation = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(160L));
		doubleAnimation.Completed += (object? s, EventArgs e) =>
		{
			if (!_noticeShown)
			{
				NoticeCard.Visibility = Visibility.Collapsed;
			}
		};
		NoticeScale.BeginAnimation(ScaleTransform.ScaleYProperty, doubleAnimation);
	}

	private void StartNoticeCountdown(int seconds)
	{
		StopNoticeCountdown();
		if (seconds > 0)
		{
			_noticeTotalMs = seconds * 1000;
			_noticeRemainingMs = _noticeTotalMs;
			_noticeCountdownActive = true;
			if (_noticeTimer == null)
			{
				_noticeTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher)
				{
					Interval = TimeSpan.FromMilliseconds(100L)
				};
				_noticeTimer.Tick += NoticeTimer_Tick;
			}
			NoticeProgressTrack.Visibility = Visibility.Visible;
			TxtNoticeCountdown.Visibility = Visibility.Visible;
			UpdateNoticeProgress();
			if (!NoticeCard.IsMouseOver)
			{
				_noticeLastTick = Environment.TickCount64;
				_noticeTimer.Start();
			}
		}
	}

	private void StopNoticeCountdown()
	{
		_noticeCountdownActive = false;
		if (_noticeTimer != null)
		{
			_noticeTimer.Stop();
		}
		NoticeProgressTrack.Visibility = Visibility.Collapsed;
		TxtNoticeCountdown.Visibility = Visibility.Collapsed;
	}

	private void NoticeTimer_Tick(object sender, EventArgs e)
	{
		if (!_noticeCountdownActive)
		{
			_noticeTimer.Stop();
			return;
		}
		long tickCount = Environment.TickCount64;
		_noticeRemainingMs -= (int)Math.Max(0L, Math.Min(tickCount - _noticeLastTick, 5000L));
		_noticeLastTick = tickCount;
		if (_noticeRemainingMs > 0)
		{
			UpdateNoticeProgress();
			return;
		}
		StopNoticeCountdown();
		_noticeDismissedKey = _noticeKey;
		SlideNotice(show: false);
	}

	private void UpdateNoticeProgress()
	{
		if (_noticeTotalMs > 0)
		{
			double scaleX = Math.Max(0.0, Math.Min(1.0, (double)_noticeRemainingMs / (double)_noticeTotalMs));
			NoticeProgressScale.ScaleX = scaleX;
			int num = (int)Math.Ceiling((double)Math.Max(0, _noticeRemainingMs) / 1000.0);
			TxtNoticeCountdown.Text = (NoticeCard.IsMouseOver ? "⏸ " : "") + num + "s";
		}
	}

	private void NoticeCard_MouseEnter(object sender, MouseEventArgs e)
	{
		if (_noticeTimer != null)
		{
			_noticeTimer.Stop();
		}
		if (_noticeCountdownActive)
		{
			UpdateNoticeProgress();
		}
	}

	private void NoticeCard_MouseLeave(object sender, MouseEventArgs e)
	{
		if (_noticeCountdownActive && _noticeShown && _noticeTimer != null)
		{
			_noticeLastTick = Environment.TickCount64;
			_noticeTimer.Start();
			UpdateNoticeProgress();
		}
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private void Post(Action a)
	{
		try
		{
			if (!Dispatcher.HasShutdownStarted)
			{
				Dispatcher.BeginInvoke(a, DispatcherPriority.Normal);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.Catch", ex);
		}
	}

	private void HookRemoteEvents()
	{
		if (_remoteEventsHooked)
		{
			return;
		}
		_remoteEventsHooked = true;
		AppTelemetryService.BrandNameChanged += OnBrandNameChanged;
		UpdateService.UpdateAvailable += OnUpdateAvailableEvent;
		UpdateService.UpdateWithdrawn += OnUpdateWithdrawnEvent;
		AppTelemetryService.FeedbackRepliesChanged += OnFeedbackRepliesChanged;
		try
		{
			ApplyBrand(AppTelemetryService.AppName);
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.InitBrand", ex);
		}
		try
		{
			RefreshUpdateBadge();
		}
		catch (Exception ex2)
		{
			Diag.Silent("MainWindow.InitBadge", ex2);
		}
	}

	private void UnhookRemoteEvents()
	{
		if (_remoteEventsHooked)
		{
			_remoteEventsHooked = false;
			AppTelemetryService.BrandNameChanged -= OnBrandNameChanged;
			UpdateService.UpdateAvailable -= OnUpdateAvailableEvent;
			UpdateService.UpdateWithdrawn -= OnUpdateWithdrawnEvent;
			AppTelemetryService.FeedbackRepliesChanged -= OnFeedbackRepliesChanged;
		}
	}

	private void OnBrandNameChanged(string name)
	{
		Post(() =>
		{
			ApplyBrand(name);
		});
	}

	private void OnUpdateAvailableEvent(RemoteUpdateInfo info)
	{
		Post(RefreshUpdateBadge);
	}

	private void OnUpdateWithdrawnEvent()
	{
		Post(RefreshUpdateBadge);
	}

	private void OnFeedbackRepliesChanged(bool unread)
	{
		Post(RefreshUpdateBadge);
	}

	public void OpenSettingsWindow(string tab = null)
	{
		UiStallWatch.Mark("Mở Cài đặt");
		if (string.Equals(tab, "tray", StringComparison.OrdinalIgnoreCase))
		{
			ToolsWindow.ShowSingle(this, "Tray");
			return;
		}
		try
		{
			SettingsWindow current = SettingsWindow.Current;
			if (current != null)
			{
				current.SelectSection(tab);
				current.Activate();
				return;
			}
			Stopwatch sw = Stopwatch.StartNew();
			SettingsWindow settingsWindow = new SettingsWindow(tab)
			{
				Owner = this
			};
			long tCtor = sw.ElapsedMilliseconds;
			settingsWindow.ContentRendered += (object? s, EventArgs a) =>
			{
				if (sw.ElapsedMilliseconds > 400)
				{
					Diag.Log("Perf", "Info", $"Mở Cài đặt: dựng = {tCtor} ms, hiện + vẽ lần đầu = {sw.ElapsedMilliseconds} ms");
				}
			};
			settingsWindow.ShowDialog();
		}
		catch (Exception ex)
		{
			Diag.Log("MainWindow", "Error", "Không mở được cửa sổ Cài đặt: " + Diag.Reason(ex), ex);
		}
		RefreshUpdateBadge();
	}

	private void ApplyBrand(string name)
	{
		if (AppTelemetryService.IsDefaultBrand(name))
		{
			name = AppTelemetryService.DefaultAppName;
		}
		_brandName = name.Trim();
		string text = AppTelemetryService.AppVersion();
		if (text.EndsWith(".0", StringComparison.Ordinal) && text.Split('.').Length > 2)
		{
			text = text.Substring(0, text.Length - 2);
		}
		bool flag = false;
		try
		{
			flag = ShopLicenseService.Instance.Status.Kind == ShopStatusKind.Perpetual;
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.BrandPerp", ex);
		}
		HookBetaTitle();
		string defaultAppName = AppTelemetryService.DefaultAppName;
		TxtBrandName.Text = ((_brandName == AppTelemetryService.DefaultAppName) ? defaultAppName : _brandName);
		string text2 = (flag ? L(" · Bản quyền vĩnh viễn", " · Lifetime license") : "");
		if (TxtBrandVersion != null)
		{
			TxtBrandVersion.Visibility = Visibility.Collapsed;
		}
		Title = "CA05 - Mở Rộng  ·  " + text;
		AppWindowTitle.Set(Title);
	}

	private void HookBetaTitle()
	{
		if (_betaTitleHooked)
		{
			return;
		}
		_betaTitleHooked = true;
		try
		{
			ShopLicenseService.Instance.Changed += () =>
			{
				try
				{
					Dispatcher.BeginInvoke((Action)(() =>
					{
						ApplyBrand(_brandName);
					}));
				}
				catch (Exception ex2)
				{
					Diag.Silent("MainWindow.BetaTitle", ex2);
				}
			};
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.HookBetaTitle", ex);
		}
	}

	private void RefreshUpdateBadge()
	{
		RemoteUpdateInfo pendingUpdate = UpdateService.PendingUpdate;
		bool flag = pendingUpdate != null && (pendingUpdate.Mandatory || BelowMinRequired(pendingUpdate) || AppSettings.AutoCheckUpdates);
		bool feedbackHasUnread = AppTelemetryService.FeedbackHasUnread;
		BadgeUpdateIndicator.Visibility = ((!(flag | feedbackHasUnread)) ? Visibility.Collapsed : Visibility.Visible);
		string text = Tr("btn.settings");
		if (flag)
		{
			text = LanguageManager.T((pendingUpdate.Mandatory || BelowMinRequired(pendingUpdate)) ? "update.titleMust" : "update.title", pendingUpdate.LatestVersion) + "  •  " + text;
		}
		if (feedbackHasUnread)
		{
			text = Tr("fb.btn.unread") + "  •  " + text;
		}
		BtnSettings.ToolTip = text;
		if (BtnNotify != null)
		{
			BtnNotify.Visibility = ((!(flag | feedbackHasUnread)) ? Visibility.Collapsed : Visibility.Visible);
			Button btnNotify = BtnNotify;
			string content;
			if (feedbackHasUnread & flag)
			{
				content = L("2 thông báo mới", "2 new notifications");
			}
			else if (feedbackHasUnread)
			{
				content = L("Có phản hồi góp ý", "Feedback reply");
			}
			else
			{
				content = (flag ? L("Có bản mới " + pendingUpdate.LatestVersion, "New version " + pendingUpdate.LatestVersion) : "");
			}
			btnNotify.Content = content;
			Button btnNotify2 = BtnNotify;
			string toolTip;
			if (feedbackHasUnread & flag)
			{
				toolTip = L("Nhà phát triển đã trả lời góp ý của bạn và có bản cập nhật mới", "The developer replied to your feedback and a new version is available");
			}
			else
			{
				toolTip = (feedbackHasUnread ? L("Nhà phát triển đã trả lời góp ý của bạn - bấm để xem", "The developer replied to your feedback - click to view") : L("Có bản cập nhật mới - bấm để xem", "A new version is available - click to view"));
			}
			btnNotify2.ToolTip = toolTip;
		}
	}

	private void BtnNotify_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			if (AppTelemetryService.FeedbackHasUnread)
			{
				FeedbackWindow feedbackWindow = new FeedbackWindow(openMine: true);
				feedbackWindow.Owner = this;
				feedbackWindow.ShowDialog();
				RefreshUpdateBadge();
			}
			else
			{
				OpenSettingsWindow();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.BtnNotify", ex);
		}
	}

	private void BtnSettings_Click(object sender, RoutedEventArgs e)
	{
		OpenSettingsWindow();
	}

	private void NoticeCard_Click(object sender, MouseButtonEventArgs e)
	{
		if (!string.IsNullOrEmpty(_noticeUrl))
		{
			AppTelemetryService.OpenUrl(_noticeUrl);
		}
	}

	private static bool BelowMinRequired(RemoteUpdateInfo u)
	{
		if (u == null || string.IsNullOrWhiteSpace(u.MinRequiredVersion))
		{
			return false;
		}
		if (Version.TryParse(u.MinRequiredVersion.Trim().TrimStart(new char[2] { 'v', 'V' }), out Version result) && Version.TryParse(AppTelemetryService.AppVersion(), out Version result2))
		{
			return result2 < result;
		}
		return false;
	}

	private void ApplyUpdate(RemoteUpdateInfo u)
	{
		VpVerdict vpVerdict = VersionPolicyStore.Evaluate();
		_policyLockOnly = false;
		if (!UpdateService.IsActionable(u))
		{
			UpdateCard.Visibility = Visibility.Collapsed;
			_updateUrl = null;
			if (vpVerdict.Locked)
			{
				ShowPolicyLock(vpVerdict);
			}
			else
			{
				UpdateLockOverlay.Visibility = Visibility.Collapsed;
			}
			return;
		}
		bool direct = !string.Equals(u.PackageType, "browser_link", StringComparison.OrdinalIgnoreCase);
		bool flag = vpVerdict.Locked || (direct && (u.Mandatory || BelowMinRequired(u)));
		if (!flag && !AppSettings.AutoCheckUpdates)
		{
			UpdateCard.Visibility = Visibility.Collapsed;
			_updateUrl = null;
			UpdateLockOverlay.Visibility = Visibility.Collapsed;
			return;
		}
		_updateUrl = u.DownloadUrl;
		bool flag2 = direct && _updateDownloadedVersion == u.LatestVersion && !string.IsNullOrEmpty(_updateFile) && File.Exists(_updateFile);
		TxtUpdateTitle.Text = LanguageManager.T(flag ? "update.titleMust" : "update.title", u.LatestVersion);
		TxtUpdateSub.Text = (flag2 ? Tr("update.ready") : Tr(direct ? "update.sub.auto" : "update.sub"));
		UpdateCard.SetResourceReference(Border.BackgroundProperty, flag ? "ErrBgBrush" : "AccentSoftBrush");
		UpdateCard.SetResourceReference(Border.BorderBrushProperty, flag ? "ErrBrush" : "AccentBrush");
		UpdateCard.ToolTip = (string.IsNullOrWhiteSpace(u.Changelog) ? null : u.Changelog);
		UpdateCard.Visibility = Visibility.Visible;
		if (flag)
		{
			TxtLockTitle.Text = LanguageManager.T("update.lock.title", u.LatestVersion);
			TxtLockSub.Text = LanguageManager.T("update.lock.sub", AppTelemetryService.AppVersion());
			TxtLockNotes.Text = u.Changelog ?? "";
			BtnLockExit.Content = Tr("update.lock.exit");
			BtnLockUpdate.Content = Tr(direct ? "update.lock.now" : "update.lock.open");
			if (Volatile.Read(in _updateApplying) == 0)
			{
				TxtLockStatus.Text = "";
				LockBar.Visibility = Visibility.Collapsed;
				BtnLockUpdate.IsEnabled = true;
			}
			UpdateLockOverlay.Visibility = Visibility.Visible;
		}
		else
		{
			UpdateLockOverlay.Visibility = Visibility.Collapsed;
		}
		if (direct && (u.SilentDownload || vpVerdict.Locked) && !flag2 && (!u.CheckSha256 || !string.IsNullOrEmpty(u.Sha256)) && Interlocked.Exchange(ref _updateDownloading, 1) == 0)
		{
			RemoteUpdateInfo pre = u;
			Task.Run(async () =>
			{
				_ = 1;
				try
				{
					string file = await new UpdateService().EnsurePackageAsync(pre, null, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
					if (file != null)
					{
						await Dispatcher.BeginInvoke((Action)(() =>
						{
							_updateDownloadedVersion = pre.LatestVersion;
							_updateFile = file;
							if (AppTelemetryService.Current != null)
							{
								ApplyUpdate(AppTelemetryService.Current.Update);
							}
						}));
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("MainWindow.SilentDownload", ex);
				}
				finally
				{
					Interlocked.Exchange(ref _updateDownloading, 0);
				}
			});
		}
		if (!u.ModalDisplay || flag || !(_updatePopupVersion != u.LatestVersion))
		{
			return;
		}
		_updatePopupVersion = u.LatestVersion;
		string ver = u.LatestVersion;
		string notes = u.Changelog;
		Dispatcher.BeginInvoke((Action)(() =>
		{
			try
			{
				string message = LanguageManager.T("update.title", ver) + (string.IsNullOrWhiteSpace(notes) ? "" : ("\n\n" + notes)) + "\n\n" + Tr(direct ? "update.askApply" : "update.askOpen");
				if (AppDialog.Show(this, message, AppTelemetryService.DefaultAppName, MessageBoxButton.YesNo, MessageBoxImage.Asterisk) == MessageBoxResult.Yes)
				{
					BeginUpdate();
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("MainWindow.UpdatePopup", ex);
			}
		}), DispatcherPriority.Background);
	}

	private void SetUpdateBusy(bool busy, int pct)
	{
		if (busy)
		{
			string text = LanguageManager.T("update.downloading", pct);
			TxtUpdateSub.Text = text;
			TxtLockStatus.Text = text;
			LockBar.Visibility = Visibility.Visible;
			LockBar.Value = pct;
			BtnLockUpdate.IsEnabled = false;
		}
		else
		{
			LockBar.Visibility = Visibility.Collapsed;
			BtnLockUpdate.IsEnabled = true;
		}
	}

	private async void BeginUpdate()
	{
		RemoteUpdateInfo u = AppTelemetryService.Current?.Update;
		if (!UpdateService.IsActionable(u))
		{
			return;
		}
		if (string.Equals(u.PackageType, "browser_link", StringComparison.OrdinalIgnoreCase))
		{
			AppTelemetryService.OpenUrl(u.DownloadUrl);
		}
		else
		{
			if (Interlocked.Exchange(ref _updateApplying, 1) != 0)
			{
				return;
			}
			bool exiting = false;
			try
			{
				SetUpdateBusy(busy: true, 0);
				Progress<int> progress = new Progress<int>((int p) =>
				{
					LockBar.Visibility = Visibility.Visible;
					LockBar.Value = p;
				});
				Progress<string> status = new Progress<string>((string s) =>
				{
					TxtUpdateSub.Text = s;
					TxtLockStatus.Text = s;
				});
				UpdateService svc = new UpdateService
				{
					Status = status
				};
				bool ok = true;
				if (InstallHubWindow.AppWorkBusy)
				{
					ok = await Task.Run(() => svc.EnsurePackageAsync(u, progress, CancellationToken.None)) != null;
					if (ok)
					{
						string text = L("Đã tải xong. CA05 sẽ cập nhật ngay khi các việc đang chạy (cài / gỡ phần mềm) xong.", "Downloaded. CA05 will update as soon as the running work (app installs / uninstalls) finishes.");
						TxtUpdateSub.Text = text;
						TxtLockStatus.Text = text;
						await InstallHubWindow.WaitWorkDoneAsync(CancellationToken.None);
					}
				}
				bool flag = ok;
				if (flag)
				{
					flag = await svc.ApplyAsync(u, progress, CancellationToken.None);
				}
				if (flag)
				{
					exiting = true;
					TxtLockStatus.Text = Tr("update.restarting");
					TxtUpdateSub.Text = Tr("update.restarting");
					Application.Current.Shutdown();
					Task.Delay(TimeSpan.FromSeconds(8L)).ContinueWith((Task _) =>
					{
						Environment.Exit(0);
					}, TaskScheduler.Default);
				}
				else
				{
					SetUpdateBusy(busy: false, 0);
					TxtLockStatus.Text = Tr("update.failed");
					AppDialog.Show(this, Tr("update.failed"), AppTelemetryService.DefaultAppName, MessageBoxButton.OK, MessageBoxImage.Exclamation);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("MainWindow.BeginUpdate", ex);
				SetUpdateBusy(busy: false, 0);
			}
			finally
			{
				if (!exiting)
				{
					Interlocked.Exchange(ref _updateApplying, 0);
				}
			}
		}
	}

	private void BtnLockUpdate_Click(object sender, RoutedEventArgs e)
	{
		if (!_policyLockOnly)
		{
			BeginUpdate();
		}
		else
		{
			if (!string.IsNullOrEmpty(_policyLockUrl) && AppTelemetryService.OpenUrl(_policyLockUrl))
			{
				return;
			}
			TxtLockStatus.Text = "Đang kết nối máy chủ…";
			Task.Run(async () =>
			{
				await AppTelemetryService.SyncNowAsync().ConfigureAwait(continueOnCapturedContext: false);
				await Dispatcher.BeginInvoke((Action)(() =>
				{
					RemoteConfig current = AppTelemetryService.Current;
					ApplyUpdate(current?.Update);
					if (_policyLockOnly)
					{
						TxtLockStatus.Text = ((current == null) ? "Chưa kết nối được máy chủ - kiểm tra Internet rồi thử lại." : "Chưa có bản cập nhật tự động - liên hệ nơi cung cấp phần mềm.");
					}
				}));
			});
		}
	}

	private void ShowPolicyLock(VpVerdict v)
	{
		_policyLockOnly = true;
		_policyLockUrl = v.DownloadUrl;
		TxtLockTitle.Text = v.Title;
		TxtLockSub.Text = v.Reason;
		TxtLockNotes.Text = "Phiên bản đang chạy: " + AppTelemetryService.AppVersion();
		BtnLockExit.Content = Tr("update.lock.exit");
		BtnLockUpdate.Content = ((!string.IsNullOrEmpty(v.DownloadUrl)) ? "Tải bản mới" : "Thử lại");
		BtnLockUpdate.IsEnabled = true;
		LockBar.Visibility = Visibility.Collapsed;
		UpdateLockOverlay.Visibility = Visibility.Visible;
	}

	private void InitVersionPolicyWatch()
	{
		VersionPolicyStore.Changed += () =>
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				try
				{
					ApplyUpdate(AppTelemetryService.Current?.Update);
				}
				catch (Exception ex)
				{
					Diag.Silent("VP.Apply", ex);
				}
			}));
		};
		_vpTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMinutes(10L)
		};
		_vpTimer.Tick += (object? s, EventArgs e) =>
		{
			try
			{
				if (VersionPolicyStore.Evaluate().Locked && UpdateLockOverlay.Visibility != Visibility.Visible)
				{
					ApplyUpdate(AppTelemetryService.Current?.Update);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("VP.Tick", ex);
			}
		};
		_vpTimer.Start();
	}

	private void BtnLockExit_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private void SponsorCard_Click(object sender, MouseButtonEventArgs e)
	{
		if (string.IsNullOrEmpty(_sponsorUrl))
		{
			return;
		}
		long tickCount = Environment.TickCount64;
		if (tickCount - _lastAdClickTick < 2000)
		{
			return;
		}
		_lastAdClickTick = tickCount;
		if (!AppTelemetryService.OpenUrl(_sponsorUrl))
		{
			return;
		}
		if (_sponsorIsHouse)
		{
			string appCommunityUrl = AppTelemetryService.AppCommunityUrl;
			if (!string.IsNullOrEmpty(appCommunityUrl))
			{
				AppTelemetryService.OpenUrl(appCommunityUrl);
			}
			AppTelemetryService.TrackHouseClick();
		}
		else
		{
			AppTelemetryService.TrackAdClick(_sponsorCampaign);
		}
	}

	private void SponsorClose_Click(object sender, MouseButtonEventArgs e)
	{
		e.Handled = true;
		_sponsorDismissedThisSession = true;
		SetSponsorVisible(show: false);
	}

	private void SetSponsorVisible(bool show)
	{
		if (_sponsorDismissedThisSession)
		{
			show = false;
		}
		int ver = ++_sponsorAnimVersion;
		if (show)
		{
			bool flag = cardSponsor.Visibility != Visibility.Visible;
			cardSponsor.BeginAnimation(UIElement.OpacityProperty, null);
			cardSponsor.Visibility = Visibility.Visible;
			if (flag)
			{
				cardSponsor.Opacity = 0.0;
				cardSponsor.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220L)));
			}
			else
			{
				cardSponsor.Opacity = 1.0;
			}
		}
		else
		{
			if (cardSponsor.Visibility != Visibility.Visible)
			{
				return;
			}
			DoubleAnimation doubleAnimation = new DoubleAnimation(cardSponsor.Opacity, 0.0, TimeSpan.FromMilliseconds(180L));
			doubleAnimation.Completed += (object? s2, EventArgs e2) =>
			{
				if (ver == _sponsorAnimVersion)
				{
					cardSponsor.BeginAnimation(UIElement.OpacityProperty, null);
					cardSponsor.Opacity = 1.0;
					cardSponsor.Visibility = Visibility.Collapsed;
				}
			};
			cardSponsor.BeginAnimation(UIElement.OpacityProperty, doubleAnimation);
		}
	}

	private void NoticeClose_Click(object sender, MouseButtonEventArgs e)
	{
		e.Handled = true;
		_noticeDismissedKey = _noticeKey;
		StopNoticeCountdown();
		SlideNotice(show: false);
	}

	private void UpdateCard_Click(object sender, MouseButtonEventArgs e)
	{
		RemoteUpdateInfo remoteUpdateInfo = AppTelemetryService.Current?.Update;
		if (remoteUpdateInfo != null && !string.IsNullOrEmpty(_updateUrl) && (string.Equals(remoteUpdateInfo.PackageType, "browser_link", StringComparison.OrdinalIgnoreCase) || VersionPolicyStore.Evaluate().Locked || AppDialog.Show(this, Tr("update.askApply"), AppTelemetryService.DefaultAppName, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes))
		{
			BeginUpdate();
		}
	}

	private static bool WebViewRuntimeAvailable()
	{
		if (_webViewRuntime.HasValue)
		{
			return _webViewRuntime.Value;
		}
		try
		{
			_webViewRuntime = !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
		}
		catch (Exception)
		{
			_webViewRuntime = false;
		}
		return _webViewRuntime.Value;
	}

	private bool ShowHtmlSponsor(RemoteAdConfig ad)
	{
		try
		{
			if (_adWebFailed || ad == null || string.IsNullOrWhiteSpace(ad.HtmlCode) || !WebViewRuntimeAvailable())
			{
				return false;
			}
			if (SponsorHtml.LooksLikeGoogleAds(ad.HtmlCode))
			{
				return false;
			}
			if (_adWeb == null)
			{
				CreateAdWeb();
			}
			string text = ad.CampaignId.ToString(CultureInfo.InvariantCulture) + "|" + ad.Revision;
			if (_adWebRevision != text)
			{
				_adWebRevision = text;
				_adWebPendingHtml = SponsorHtml.BuildDocument(ad.HtmlCode, ThemeManager.IsDark);
				NavigateAdWeb();
			}
			return true;
		}
		catch (Exception ex)
		{
			AdWebFail(ex);
			return false;
		}
	}

	private void CreateAdWeb()
	{
		_adWeb = new WebView2
		{
			DefaultBackgroundColor = System.Drawing.Color.Transparent,
			Focusable = false,
			CreationProperties = new CoreWebView2CreationProperties
			{
				UserDataFolder = System.IO.Path.Combine(AppPaths.Local, "WebView2")
			}
		};
		_adWeb.CoreWebView2InitializationCompleted += AdWeb_InitializationCompleted;
		_adWeb.NavigationStarting += AdWeb_NavigationStarting;
		_adWeb.WebMessageReceived += AdWeb_WebMessageReceived;
		SponsorHtmlHost.Child = _adWeb;
		Closed += (object? s, EventArgs e) =>
		{
			try
			{
				_adWeb?.Dispose();
			}
			catch (Exception ex)
			{
				Diag.Silent("MainWindow.Catch", ex);
			}
		};
		InitAdWebAsync();
	}

	private async Task InitAdWebAsync()
	{
		try
		{
			await _adWeb.EnsureCoreWebView2Async();
		}
		catch (Exception ex)
		{
			AdWebFail(ex);
		}
	}

	private void AdWeb_InitializationCompleted(object sender, CoreWebView2InitializationCompletedEventArgs e)
	{
		if (!e.IsSuccess)
		{
			AdWebFail(e.InitializationException);
			return;
		}
		try
		{
			CoreWebView2 coreWebView = _adWeb.CoreWebView2;
			CoreWebView2Settings settings = coreWebView.Settings;
			settings.AreDevToolsEnabled = false;
			settings.AreDefaultContextMenusEnabled = false;
			settings.AreDefaultScriptDialogsEnabled = false;
			settings.IsStatusBarEnabled = false;
			settings.IsZoomControlEnabled = false;
			settings.AreBrowserAcceleratorKeysEnabled = false;
			settings.AreHostObjectsAllowed = false;
			settings.IsGeneralAutofillEnabled = false;
			settings.IsPasswordAutosaveEnabled = false;
			settings.IsWebMessageEnabled = true;
			coreWebView.NewWindowRequested += AdWeb_NewWindowRequested;
			SetAdWebColorScheme();
			_adWebReady = true;
			NavigateAdWeb();
		}
		catch (Exception ex)
		{
			AdWebFail(ex);
		}
	}

	private void NavigateAdWeb()
	{
		if (_adWebReady && _adWeb?.CoreWebView2 != null && _adWebPendingHtml != null)
		{
			string adWebPendingHtml = _adWebPendingHtml;
			_adWebPendingHtml = null;
			_adNavAllowed = true;
			_adWeb.NavigateToString(adWebPendingHtml);
		}
	}

	private void AdWeb_NavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
	{
		if (_adNavAllowed)
		{
			_adNavAllowed = false;
			return;
		}
		e.Cancel = true;
		if (e.IsUserInitiated)
		{
			OpenAdLink(e.Uri);
		}
	}

	private void AdWeb_NewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
	{
		e.Handled = true;
		if (e.IsUserInitiated)
		{
			OpenAdLink(e.Uri);
		}
	}

	private void OpenAdLink(string uri)
	{
		try
		{
			if (!Uri.TryCreate(uri, UriKind.Absolute, out Uri result) || (result.Scheme != Uri.UriSchemeHttps && result.Scheme != Uri.UriSchemeHttp))
			{
				return;
			}
			long tickCount = Environment.TickCount64;
			if (tickCount - _lastAdClickTick >= 2000)
			{
				_lastAdClickTick = tickCount;
				if (AppTelemetryService.OpenUrl(result.AbsoluteUri) && _sponsorCampaign > 0)
				{
					AppTelemetryService.TrackAdClick(_sponsorCampaign);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.AdWebLink", ex);
		}
	}

	private void AdWeb_WebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
	{
		try
		{
			int? num = SponsorHtml.ParseHeight(e.TryGetWebMessageAsString());
			if (num.HasValue)
			{
				SponsorHtmlHost.Height = num.Value;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.Catch", ex);
		}
	}

	private void SetAdWebColorScheme()
	{
		try
		{
			CoreWebView2 coreWebView = _adWeb?.CoreWebView2;
			if (coreWebView != null)
			{
				coreWebView.Profile.PreferredColorScheme = ((!ThemeManager.IsDark) ? CoreWebView2PreferredColorScheme.Light : CoreWebView2PreferredColorScheme.Dark);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.AdWebScheme", ex);
		}
	}

	private void ApplyAdWebTheme()
	{
		if (_adWebReady && _adWeb?.CoreWebView2 != null)
		{
			SetAdWebColorScheme();
			string text = (ThemeManager.IsDark ? "dark" : "light");
			RunAdWebScriptAsync("window.hnqaSetTheme&&hnqaSetTheme('" + text + "')");
		}
	}

	private async Task RunAdWebScriptAsync(string js)
	{
		try
		{
			await _adWeb.ExecuteScriptAsync(js);
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.AdWebScript", ex);
		}
	}

	private void AdWebFail(Exception ex)
	{
		Diag.Silent("MainWindow.AdWeb", ex);
		_adWebFailed = true;
		_adWebReady = false;
		try
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				try
				{
					SponsorHtmlHost.Child = null;
					_adWeb?.Dispose();
					_adWeb = null;
					_sponsorHtml = false;
					ApplySponsor(_adLatest);
				}
				catch (Exception ex3)
				{
					Diag.Silent("MainWindow.AdWebFallback", ex3);
				}
			}));
		}
		catch (Exception ex2)
		{
			Diag.Silent("MainWindow.Catch", ex2);
		}
	}

	private void BtnTools_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			ToolsWindow.ShowSingle(this);
		}
		catch (Exception ex)
		{
			AppDialog.Show(this, L("Không mở được công cụ Tools: ", "Could not open Tools: ") + Diag.UserReason(ex), "CA05", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
	{
		try
		{
			ShellLaunch.Open(e.Uri.AbsoluteUri);
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.Catch", ex);
		}
		e.Handled = true;
	}

	private void CopyrightNavigate(object sender, RequestNavigateEventArgs e)
	{
		try
		{
			ShellLaunch.Open(AppTelemetryService.AppWebsiteUrl);
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.Catch", ex);
		}
		try
		{
			string appCommunityUrl = AppTelemetryService.AppCommunityUrl;
			if (!string.IsNullOrEmpty(appCommunityUrl))
			{
				ShellLaunch.Open(appCommunityUrl);
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("MainWindow.Catch", ex2);
		}
		e.Handled = true;
	}

	public MainWindow()
	{
		Stopwatch swCtor = Stopwatch.StartNew();
		InitializeComponent();
		long tXaml = swCtor.ElapsedMilliseconds;
		InitWorkspaceScroll();
		Loaded += (object s, RoutedEventArgs e) =>
		{
			InitNavSnap();
		};
		Loaded += (object s, RoutedEventArgs e) =>
		{
			Diag.Log("Perf", "Info", $"MainWindow: InitializeComponent (XAML) = {tXaml} ms, tới sự kiện Loaded = {swCtor.ElapsedMilliseconds} ms");
		};
		ApplyMainScale();
		PreviewKeyDown += MainWindow_PreviewScaleKeyDown;
		InstallMainSpotlight();
		SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			ApplyToolbarDensity();
		};
		InitRamView();
		InitGpuModule();
		MainRoot.IsEnabled = false;
		Ui.FitToWorkArea(this);
		_searchTimer.Tick += (object? s, EventArgs e) =>
		{
			_searchTimer.Stop();
			ShowPage(_page);
		};
		BuildTree();
		ChkDark.IsChecked = ThemeManager.IsDark;
		UpdateQuickThemeButton();
		ThemeManager.Changed += OnThemeChanged;
		Closed += (object? s, EventArgs e) =>
		{
			ThemeManager.Changed -= OnThemeChanged;
		};
		ApplyLanguageTexts();
		LanguageManager.LanguageChanged += OnLanguageChanged;
		AppSettings.Changed += OnAppSettingsChanged;
		Closed += (object? s, EventArgs e) =>
		{
			LanguageManager.LanguageChanged -= OnLanguageChanged;
			AppSettings.Changed -= OnAppSettingsChanged;
		};
		_glance.Tick += (object? s, EventArgs e) =>
		{
			OnGlanceTimerTick();
		};
		Closed += (object? s, EventArgs e) =>
		{
			_glance.Stop();
		};
		Closed += (object? s, EventArgs e) =>
		{
			SetSensorsFast(on: false);
			SensorsPage?.Stop();
		};
		_tagTimer.Tick += (object? s, EventArgs e) =>
		{
			ResetTagBadge();
		};
		Closed += (object? s, EventArgs e) =>
		{
			_tagTimer.Stop();
		};
		Closed += (object? s, EventArgs e) =>
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				try
				{
					Application.Current?.Shutdown();
				}
				catch (Exception ex)
				{
					Diag.Silent("MainWindow.Shutdown", ex);
				}
			}));
		};
		_batTimer.Tick += async (object? s, EventArgs e) =>
		{
			if (!_loading && WindowState != WindowState.Minimized && IsVisible)
			{
				await RefreshBatteryAsync(force: false);
			}
		};
		Closed += (object? s, EventArgs e) =>
		{
			_batTimer.Stop();
		};
		SystemMetricService.Updated += OnSystemMetricsUpdated;
		Closed += (object? s, EventArgs e) =>
		{
			SystemMetricService.Updated -= OnSystemMetricsUpdated;
		};
		StateChanged += (object? s, EventArgs e) =>
		{
			UpdateSamplingPolicy();
		};
		IsVisibleChanged += (object s, DependencyPropertyChangedEventArgs e) =>
		{
			UpdateSamplingPolicy();
		};
		Closed += (object? s, EventArgs e) =>
		{
			SystemMetricService.SetPowerSaving(enabled: false);
		};
		Closed += (object? s, EventArgs e) =>
		{
			BatteryTestPage.Shutdown();
			SystemMetricService.Shutdown();
		};
		Closed += (object? s, EventArgs e) =>
		{
			UnhookRemoteEvents();
		};
		Closed += (object? s, EventArgs e) =>
		{
			AppTelemetryService.Shutdown();
		};
		Closed += (object? s, EventArgs e) =>
		{
			try
			{
				_benchCts?.Cancel();
			}
			catch (Exception ex)
			{
				Diag.Silent("MainWindow.Catch", ex);
			}
		};
		Loaded += async (object s, RoutedEventArgs e) =>
		{
			App.Sensors.Start();
			Task.Run(async () =>
			{
				try
				{
					await Task.Delay(20000);
					if (!AppCenterService.EnsureWinget())
					{
						Diag.Log("Winget", "Warn", "startup ensure: chua co winget");
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("MainWindow.EnsureWinget", ex);
				}
			});
			HookRemoteEvents();
			AppTelemetryService.ConfigReceived += OnRemoteConfig;
			InitVersionPolicyWatch();
			Activated += (object? obj, EventArgs e2) =>
			{
				AppTelemetryService.CheckNow();
			};
			AppTelemetryService.HookWindowOpens();
			AppTelemetryService.Start();
			SystemMetricService.Pin();
			Dispatcher.BeginInvoke((Action)(() =>
			{
				try
				{
					PartitionPage.Prefetch();
				}
				catch (Exception ex)
				{
					Diag.Silent("MainWindow.Catch", ex);
				}
			}), DispatcherPriority.ApplicationIdle);
			Task.Run(() =>
			{
				DiskBenchmarkService.SweepStaleTempFiles();
			});
			await LoadAsync();
			_glance.Start();
			UpdateGlance();
			_batTimer.Start();
			_samplingStarted = true;
			RefreshBatteryAsync(force: true);
		};
	}

	private static string Tr(string key)
	{
		return LanguageManager.T(key);
	}

	private static NavNode FindNav(List<NavNode> nodes, string key)
	{
		if (key == null)
		{
			return null;
		}
		foreach (NavNode node in nodes)
		{
			foreach (NavNode child in node.Children)
			{
				if (child.Key == key)
				{
					return child;
				}
			}
		}
		foreach (NavNode node2 in nodes)
		{
			if (node2.Key == key)
			{
				return node2;
			}
		}
		return null;
	}

	private void BuildTree(string selectKey = null)
	{
		List<NavNode> list = new List<NavNode>();
		list.Add(N(Tr("nav.computer"), "sum", "pc", new NavNode[2]
		{
			N(Tr("nav.sum"), "sum", "dash", Array.Empty<NavNode>()),
			N(Tr("nav.dmi"), "dmi", "dmi", Array.Empty<NavNode>())
		}));
		list.Add(N(Tr("nav.pwrgroup"), "pwr", "bat", new NavNode[2]
		{
			N(Tr("nav.pwr"), "pwr", "bat", Array.Empty<NavNode>()),
			N(Tr("nav.pwrtest"), "pwrtest", "volt", Array.Empty<NavNode>())
		}));
		list.Add(N(Tr("nav.mb"), "mb", "board", new NavNode[6]
		{
			N(Tr("nav.cpu"), "cpu", "cpu", Array.Empty<NavNode>()),
			N(Tr("nav.ai"), "ai", "cpu", Array.Empty<NavNode>()),
			N(Tr("nav.gpu"), "gpu", "gpu", Array.Empty<NavNode>()),
			N(Tr("nav.ram"), "ram", "ram", Array.Empty<NavNode>()),
			N(Tr("nav.sto"), "sto", "disk", Array.Empty<NavNode>()),
			N(Tr("nav.disp"), "disp", "disp", Array.Empty<NavNode>())
		}));
		list.Add(N(Tr("nav.sens"), "sens", "temp", Array.Empty<NavNode>()));
		list.Add(N(Tr("nav.os"), "os", "os", Array.Empty<NavNode>()));
		list.Add(N(Tr("nav.mm"), "mm", "audio", Array.Empty<NavNode>()));
		list.Add(N(Tr("nav.net"), "net", "net", Array.Empty<NavNode>()));
		list.Add(N(Tr("nav.per"), "per", "usb", Array.Empty<NavNode>()));
		List<NavNode> list2 = list;
		_titles.Clear();
		_icons.Clear();
		_descs.Clear();
		foreach (NavNode item in list2)
		{
			Reg(item);
		}
		_titles["sum"] = Tr("nav.sum");
		_titles["mb"] = Tr("nav.mbpage");
		_titles["sto"] = Tr("nav.sto");
		_titles["stogrp"] = Tr("nav.sto");
		string[] array = new string[19]
		{
			"sum", "dmi", "pwr", "pwrsaver", "pwrtest", "sens", "part", "mb", "cpu", "ai",
			"ram", "gpu", "os", "disp", "mm", "sto", "net", "per", "diag"
		};
		foreach (string text in array)
		{
			_descs[text] = Tr("desc." + text);
		}
		foreach (NavNode item2 in list2)
		{
			if (_descs.TryGetValue(item2.Key, out var value))
			{
				item2.Description = value;
			}
			foreach (NavNode child in item2.Children)
			{
				if (_descs.TryGetValue(child.Key, out var value2))
				{
					child.Description = value2;
				}
			}
		}
		Tree.ItemsSource = list2;
		(FindNav(list2, selectKey) ?? list2[0].Children[0]).IsSelected = true;
		static NavNode N(string t, string k, string icon, params NavNode[] c)
		{
			return new NavNode
			{
				Title = t,
				Key = k,
				Icon = icon,
				Children = c.ToList()
			};
		}
		void Reg(NavNode n)
		{
			if (!_titles.ContainsKey(n.Key))
			{
				_titles[n.Key] = n.Title;
			}
			if (!_icons.ContainsKey(n.Key))
			{
				_icons[n.Key] = n.Icon;
			}
			foreach (NavNode child2 in n.Children)
			{
				Reg(child2);
			}
		}
	}

	private void BtnLang_Click(object sender, RoutedEventArgs e)
	{
		LanguageSwitch.Request(LanguageManager.IsEnglish ? "vi" : "en");
	}

	private void ApplyToolbarDensity(bool force = false, double width = 0.0)
	{
		double num;
		if (width > 0.0)
		{
			num = width;
		}
		else
		{
			num = ((ActualWidth > 0.0) ? ActualWidth : Width);
		}
		int num2 = ((!(num >= 1400.0)) ? ((num >= 1150.0) ? 1 : ((num >= 920.0) ? 2 : ((num >= 900.0) ? 3 : 4))) : 0);
		if (!force && num2 == _toolbarLevel)
		{
			return;
		}
		_toolbarLevel = num2;
		try
		{
			BtnRefresh.Content = ((num2 >= 1) ? null : Tr("btn.refresh"));
			BtnRefresh.ToolTip = Tr("btn.refresh");
			BtnScale.Visibility = ((num2 >= 2) ? Visibility.Collapsed : Visibility.Visible);
			BtnStress.Content = ((num2 >= 3) ? null : Tr("btn.stress"));
			BtnStress.ToolTip = Tr("btn.stress");
			BtnTools.Content = ((num2 >= 3) ? "⚒" : L("Công cụ ▾", "Tools ▾"));
			ApplyInstallButtonText(num2);
			TxtBtnSettings.Visibility = ((num2 >= 3) ? Visibility.Collapsed : Visibility.Visible);
			TxtBtnSettingsIcon.Margin = ((num2 >= 3) ? new Thickness(0.0) : new Thickness(0.0, 0.0, 8.0, 0.0));
			SearchBox.Width = ((num2 == 0) ? 188 : ((num2 <= 2) ? 140 : ((num2 == 3) ? 115 : 100)));
			BrandText.Visibility = Visibility.Collapsed;
			ChkDark.Content = ((num2 >= 2) ? null : Tr("btn.dark"));
			RunCopyPrefix.Text = ((num2 >= 2) ? "© " : LanguageManager.Translate("© Bản quyền thuộc về "));
			RunCopyName.Text = ((num2 >= 2) ? "" : "Nguyễn Chí Công");
			RunCopySep.Text = ((num2 >= 2) ? "" : " • ");
			TxtCopyright.ToolTip = LanguageManager.Translate("© Bản quyền thuộc về Nguyễn Chí Công • Zalo 0333532607");
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.ToolbarDensity", ex);
		}
	}

	private void ApplyLanguageTexts()
	{
		UpdateQuickLangButton();
		BtnRefresh.Content = Tr("btn.refresh");
		BtnStress.Content = Tr("btn.stress");
		ChkDark.Content = Tr("btn.dark");
		ChkDark.ToolTip = Tr("btn.dark.tip");
		BtnLang.ToolTip = Tr("btn.lang.tip");
		TxtSearch.ToolTip = Tr("search.tip");
		BtnClearSearch.ToolTip = Tr("search.clear.tip");
		TxtNavHeader.Text = Tr("nav.header");
		BtnNoticeClose.ToolTip = Tr("sponsor.close");
		TxtBtnSettings.Text = Tr("btn.settings");
		BtnSettings.ToolTip = Tr("btn.settings");
		if (AppTelemetryService.Current != null)
		{
			ApplyRemoteConfig(AppTelemetryService.Current);
		}
		ApplyBrand(_brandName);
		RefreshUpdateBadge();
		ApplyBatHeaderTexts();
		ApplyToolbarDensity(force: true);
		if (AppTelemetryService.Current == null)
		{
			ApplySponsor(null);
		}
		bool isElevated = ElevationService.IsElevated;
		TxtAdmin.Text = (isElevated ? Tr("status.admin") : "");
		TxtAdmin.Visibility = ((!isElevated) ? Visibility.Collapsed : Visibility.Visible);
		TxtAdmin.ToolTip = (isElevated ? Tr("elev.admin") : Tr("elev.banner"));
		if (ElevationBanner != null)
		{
			ElevationBanner.Visibility = (isElevated ? Visibility.Collapsed : Visibility.Visible);
		}
		if (TxtElevationBanner != null)
		{
			TxtElevationBanner.Text = Tr("elev.banner");
		}
		if (BtnElevationRestart != null)
		{
			BtnElevationRestart.Content = Tr("elev.restart");
		}
		if (TxtStatus.Text == LanguageManager.Get("status.ready", "vi") || TxtStatus.Text == LanguageManager.Get("status.ready", "en"))
		{
			TxtStatus.Text = Tr("status.ready");
		}
		bool isEnglish = LanguageManager.IsEnglish;
		TxtLangVi.FontWeight = (isEnglish ? FontWeights.Normal : FontWeights.Bold);
		TxtLangEn.FontWeight = (isEnglish ? FontWeights.Bold : FontWeights.Normal);
		TxtLangVi.SetResourceReference(TextBlock.ForegroundProperty, isEnglish ? "TextMutedBrush" : "AccentDarkBrush");
		TxtLangEn.SetResourceReference(TextBlock.ForegroundProperty, isEnglish ? "AccentDarkBrush" : "TextMutedBrush");
	}

	private void BtnElevationRestart_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			if (ElevationService.RestartElevated())
			{
				try
				{
					Application.Current.Shutdown();
					return;
				}
				catch (Exception)
				{
					return;
				}
			}
			if (TxtStatus != null)
			{
				TxtStatus.Text = Tr("elev.stillstandard");
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("MainWindow.ElevationRestart", ex2);
		}
	}

	private void OnAppSettingsChanged()
	{
		try
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				ApplyMainScale();
				RemoteConfig current = AppTelemetryService.Current;
				if (current != null)
				{
					ApplyUpdate(current.Update);
				}
				RefreshUpdateBadge();
			}));
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.Catch", ex);
		}
	}

	private void OnLanguageChanged()
	{
		ApplyLanguageTexts();
		_stoSource = null;
		_ramSource = null;
		_hudDual = null;
		_hudBat = null;
		if (_all != null)
		{
			foreach (InfoRow item in _all)
			{
				item.NotifyLanguageChanged();
			}
		}
		if (GpuTabs != null)
		{
			foreach (GpuTabViewModel gpuTab in GpuTabs)
			{
				gpuTab.NotifyLanguageChanged();
			}
		}
		BuildTree(_page);
		UpdateGlance();
		ToolsI18n.Apply(this, LanguageManager.IsEnglish);
		Dispatcher.BeginInvoke((Action)(() =>
		{
			if (IsLoaded && !_loading && _all.Count > 0)
			{
				ShowPage(_page);
			}
			if (_ramSel >= 0 && RamOverlay.Visibility == Visibility.Visible)
			{
				ShowRamDetail(_ramSel);
			}
			ToolsI18n.Apply(this, LanguageManager.IsEnglish);
		}), DispatcherPriority.Loaded);
	}

	private static string StepFor(double pct)
	{
		if (!(pct >= 100.0))
		{
			if (!(pct < 25.0))
			{
				if (!(pct < 60.0))
				{
					return "Đang kiểm tra Cảm biến & Ổ đĩa...";
				}
				return "Đang đọc thông số CPU & Bo mạch...";
			}
			return "Đang khởi tạo driver phần cứng...";
		}
		return "Sẵn sàng!";
	}

	private void ShowOverlay(bool firstRun)
	{
		if (!_overlayHooked)
		{
			_overlayHooked = true;
			LoadBar.ValueChanged += (object s, RoutedPropertyChangedEventArgs<double> e) =>
			{
				TxtLoadPct.Text = (int)Math.Round(e.NewValue) + " %";
			};
			TxtLoadVer.Text = "v" + AppTelemetryService.AppVersion() + "  ·  t.me/Cong_Profile";
			try
			{
				BitmapDecoder bitmapDecoder = BitmapDecoder.Create(new Uri("pack://application:,,,/app.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
				LoadLogo.Source = bitmapDecoder.Frames.OrderByDescending((BitmapFrame f) => f.PixelWidth).First();
			}
			catch (Exception ex)
			{
				Diag.Silent("Main.LoadLogo", ex);
			}
		}
		LoadBar.BeginAnimation(RangeBase.ValueProperty, null);
		LoadBar.Value = 0.0;
		_progTarget = 0.0;
		TxtLoadSub.Text = LanguageManager.Translate(firstRun ? "Đang chuẩn bị dữ liệu phần cứng" : "Đang làm mới dữ liệu phần cứng");
		TxtLoadStep.Text = LanguageManager.Translate("Đang khởi tạo driver phần cứng...");
		LoadingOverlay.BeginAnimation(UIElement.OpacityProperty, null);
		LoadingOverlay.Opacity = 1.0;
		LoadingOverlay.Visibility = Visibility.Visible;
		MainRoot.IsEnabled = false;
	}

	private void SetProgress(double pct, string step = null)
	{
		pct = Math.Max(0.0, Math.Min(100.0, pct));
		TxtLoadStep.Text = LanguageManager.Translate(step ?? StepFor(pct));
		if (!(pct <= _progTarget) || !(pct < 100.0))
		{
			_progTarget = pct;
			LoadBar.BeginAnimation(RangeBase.ValueProperty, new DoubleAnimation(pct, TimeSpan.FromMilliseconds(250L))
			{
				EasingFunction = new QuadraticEase
				{
					EasingMode = EasingMode.EaseOut
				}
			});
		}
	}

	private async Task HideOverlayAsync()
	{
		SetProgress(100.0, "Sẵn sàng!");
		await Task.Delay(150);
		DoubleAnimation doubleAnimation = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(250L));
		doubleAnimation.Completed += (object? s, EventArgs e) =>
		{
			LoadingOverlay.Visibility = Visibility.Collapsed;
			LoadingOverlay.BeginAnimation(UIElement.OpacityProperty, null);
		};
		LoadingOverlay.BeginAnimation(UIElement.OpacityProperty, doubleAnimation);
		MainRoot.IsEnabled = true;
	}

	private async Task LoadAsync()
	{
		if (_loading)
		{
			return;
		}
		_loading = true;
		bool firstRun = !_firstLoadDone;
		BtnRefresh.IsEnabled = false;
		TxtStatus.Text = LanguageManager.Translate("Đang thu thập thông tin phần cứng...");
		ShowOverlay(firstRun);
		Stopwatch clock = Stopwatch.StartNew();
		Collector collector = null;
		try
		{
			IProgress<(int, int)> prog = new Progress<(int, int)>(((int, int) u) =>
			{
				double pct = ((u.Item1 <= 0) ? 40.0 : (40.0 + 50.0 * (double)u.Item1 / (double)Math.Max(1, u.Item2)));
				SetProgress(pct);
			});
			BatteryService.InvalidateCache();
			Task<Collector> beginTask = Task.Run(() =>
			{
				_storageSignature = DeviceWatcherService.ComputeStorageSignature();
				return Collector.Begin((int d, int t) =>
				{
					prog.Report((d, t));
				});
			});
			Task init = App.Sensors.InitTask;
			while (!init.IsCompleted && !beginTask.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(1.5))
			{
				double totalSeconds = clock.Elapsed.TotalSeconds;
				SetProgress(24.0 * (1.0 - Math.Exp((0.0 - totalSeconds) / 2.5)), "Đang khởi tạo driver phần cứng...");
				InlineArray3<Task> buffer = default;
				buffer[0] = init;
				buffer[1] = beginTask;
				buffer[2] = Task.Delay(120);
				await Task.WhenAny(buffer);
			}
			SetProgress(70.0, "Đang đọc thông số CPU & Bo mạch...");
			collector = await beginTask;
			_all = collector.Rows.ToList();
			_pageCache.Clear();
			foreach (KeyValuePair<string, PageCacheEntry> item in PrewarmPages(_all))
			{
				_pageCache[item.Key] = item.Value;
			}
			UpdateServiceTagBadge();
			Stopwatch w = Stopwatch.StartNew();
			while (App.Sensors.Latest.Length == 0 && w.ElapsedMilliseconds < 800)
			{
				SetProgress(90.0 + 8.0 * Math.Min(1.0, (double)w.ElapsedMilliseconds / 800.0), "Đang kiểm tra Cảm biến & Ổ đĩa...");
				await Task.Delay(80);
			}
			SetProgress(98.0, "Đang kiểm tra Cảm biến & Ổ đĩa...");
		}
		catch (Exception ex)
		{
			Diag.Log("MainWindow", "Error", "Thu thập thất bại: " + Diag.Reason(ex), ex);
			TxtStatus.Text = LanguageManager.Translate("Lỗi khi thu thập - xem mục Kiểm tra lỗi");
		}
		_firstLoadDone = true;
		try
		{
			await ShowPageAsync(_page);
		}
		catch (Exception ex2)
		{
			Diag.Silent("MainWindow.ShowPageFast", ex2);
		}
		await HideOverlayAsync();
		UpdateQuickSpecs(_page == "sum");
		if (collector != null)
		{
			FinishRestAsync(collector);
		}
		else
		{
			_loading = false;
			BtnRefresh.IsEnabled = true;
		}
		RunSelfHealAsync(20);
		AskAreaConsentAsync();
	}

	private async Task FinishRestAsync(Collector collector)
	{
		try
		{
			int total = Collector.BackgroundSectionNames.Length;
			int done = 0;
			_all = (await Task.Run(() => collector.FinishRest((string name) =>
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					int num = done;
					done = num + 1;
					string value = LanguageManager.Translate(name);
					TxtStatus.Text = L($"Đang nạp ngầm ({done}/{total}): {value}…", $"Loading in background ({done}/{total}): {value}…");
				}));
			}))).ToList();
			_pageCache.Clear();
			foreach (KeyValuePair<string, PageCacheEntry> item in PrewarmPages(_all))
			{
				_pageCache[item.Key] = item.Value;
			}
			await ShowPageAsync(_page);
			UpdateQuickSpecs(_page == "sum");
			TxtStatus.Text = LanguageManager.Translate($"Đã tải {_all.Count} thuộc tính lúc {DateTime.Now:HH:mm:ss}");
		}
		catch (Exception ex)
		{
			Diag.Log("MainWindow", "Error", "Nạp ngầm lỗi: " + Diag.Reason(ex), ex);
		}
		finally
		{
			_loading = false;
			BtnRefresh.IsEnabled = true;
		}
	}

	private void ShowPage(string key)
	{
		HnqaDetailHost.Close();
		ShowPageAsync(key);
	}

	private bool ShouldShowGlance()
	{
		if (_page == "sum" || _page == "dmi")
		{
			if (TxtSearch != null)
			{
				return TxtSearch.Text.Trim().Length == 0;
			}
			return true;
		}
		return false;
	}

	public void OpenPartitionPage()
	{
		ShowPage("part");
	}

	private static Dictionary<string, PageCacheEntry> PrewarmPages(List<InfoRow> all)
	{
		Dictionary<string, PageCacheEntry> dictionary = new Dictionary<string, PageCacheEntry>();
		foreach (IGrouping<string, InfoRow> item in from r in all
			where r.Page != null && !r.Page.StartsWith("_")
			group r by r.Page)
		{
			List<InfoRow> rows = item.ToList();
			AssignGroupIcons(rows);
			dictionary[item.Key] = new PageCacheEntry
			{
				Rows = rows
			};
		}
		return dictionary;
	}

	private static PageCacheEntry BuildEntry(List<InfoRow> all, string key)
	{
		List<InfoRow> rows = all.Where((InfoRow r) => r.Page == key).ToList();
		AssignGroupIcons(rows);
		return new PageCacheEntry
		{
			Rows = rows
		};
	}

	private static List<InfoRow> SearchRows(List<InfoRow> all, string q, Dictionary<string, string> titles)
	{
		List<InfoRow> list = (from r in all
			where r.Page != null && !r.Page.StartsWith("_") && (Has(r.Field, q) || Has(r.Value, q) || Has(r.Section, q))
			select r.CloneWithSection((titles.TryGetValue(r.Page, out var value) ? value : r.Page) + "  ›  " + r.Section)).ToList();
		AssignGroupIcons(list);
		return list;
	}

	private static void AssignGroupIcons(List<InfoRow> rows)
	{
		foreach (IGrouping<string, InfoRow> item in from r in rows
			group r by r.Section)
		{
			string sectionIcon = GroupIcon(item.Key, item.First().Icon);
			foreach (InfoRow item2 in item)
			{
				item2.SectionIcon = sectionIcon;
			}
		}
	}

	private void SetHeaderCompact(bool compact)
	{
		WorkspaceGrid.Margin = (compact ? new Thickness(18.0, 8.0, 18.0, 8.0) : new Thickness(18.0, 14.0, 18.0, 12.0));
		HdrGrid.Margin = (compact ? new Thickness(0.0, 0.0, 0.0, 6.0) : new Thickness(0.0, 0.0, 0.0, 14.0));
		Border hdrIconBox = HdrIconBox;
		double width = (HdrIconBox.Height = (compact ? 30 : 48));
		hdrIconBox.Width = width;
		HdrIconBox.Margin = (compact ? new Thickness(0.0, 0.0, 10.0, 0.0) : new Thickness(0.0, 0.0, 14.0, 0.0));
		System.Windows.Controls.Image hdrIcon = HdrIcon;
		width = (HdrIcon.Height = (compact ? 18 : 28));
		hdrIcon.Width = width;
		TxtTitle.FontSize = (compact ? 16 : 20);
		TxtSubtitle.Visibility = (compact ? Visibility.Collapsed : Visibility.Visible);
		UpdateBatHeaderButtons(_page);
		QueueWorkspaceHeight();
	}

	private void UpdateBatHeaderButtons(string pageKey)
	{
		bool flag = pageKey == "pwr" || pageKey == "pwrtest";
		bool flag2 = pageKey == "pwrtest";
		if (BatHdrButtons != null)
		{
			BatHdrButtons.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (BtnHdrBatSaver != null)
		{
			BtnHdrBatSaver.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (BtnHdrWinReport != null)
		{
			BtnHdrWinReport.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private void ApplyBatHeaderTexts()
	{
		if (TxtHdrBatSaver != null)
		{
			TxtHdrBatSaver.Text = Tr("bt.saverBtn");
		}
		TxtHdrWinReport.Text = Tr("bt.reportWin");
	}

	public void OpenBatterySaverPopup()
	{
		try
		{
			BatterySaverWindow.Open(this);
			RefreshBatteryAsync(force: true);
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.OpenBatterySaverPopup", ex);
		}
	}

	private void BtnHdrBatSaver_Click(object sender, RoutedEventArgs e)
	{
		OpenBatterySaverPopup();
	}

	private async void BtnHdrWinReport_Click(object sender, RoutedEventArgs e)
	{
		BtnHdrWinReport.IsEnabled = false;
		try
		{
			await BatteryTestPage.OpenWindowsReportAsync();
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.WinReport", ex);
			try
			{
				TxtStatus.Text = "Không tạo được báo cáo pin Windows (cần quyền ghi / máy có pin).";
			}
			catch (Exception)
			{
			}
		}
		finally
		{
			BtnHdrWinReport.IsEnabled = true;
		}
	}

	private static string SensorCountText(int n)
	{
		if (n <= 0)
		{
			return "";
		}
		return L($"{n} cảm biến", $"{n} sensors");
	}

	private async Task ShowPageAsync(string key)
	{
		if (key == "pwrsaver")
		{
			if (_page != "pwr" && _page != "pwrtest")
			{
				await ShowPageAsync("pwr");
			}
			OpenBatterySaverPopup();
			return;
		}
		UiStallWatch.Mark("Mở trang " + key);
		if (key == "stogrp")
		{
			key = "sto";
		}
		bool flag = key == "sto" || key == "part";
		StoTabs.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (flag)
		{
			MainWindow mainWindow = this;
			string active;
			if (key == "part")
			{
				active = "part";
			}
			else
			{
				active = (_stoBench ? "bench" : "info");
			}
			mainWindow.BuildStoTabs(active);
			if (key == "sto")
			{
				DiskViewModel.BenchTab = _stoBench;
			}
		}
		int gen = ++_showGen;
		if (key != _page)
		{
			AppTelemetryService.TrackFeature("page." + key);
		}
		_page = key;
		try
		{
			string q = TxtSearch.Text.Trim();
			bool searching = q.Length > 0;
			if (key == "part" && !searching)
			{
				BatteryTestPage.Visibility = Visibility.Collapsed;
				if (SensorsPage.Visibility == Visibility.Visible)
				{
					SensorsPage.Stop();
				}
				SensorsPage.Visibility = Visibility.Collapsed;
				PartitionPage.Visibility = Visibility.Visible;
				if (!_partBenchHooked)
				{
					_partBenchHooked = true;
					PartitionPage.BenchRequested += () =>
					{
						_stoBench = true;
						DiskViewModel.BenchTab = true;
						ShowPage("sto");
					};
				}
				SetHeaderCompact(compact: false);
				BatHdrButtons.Visibility = Visibility.Collapsed;
				InfoCard.Visibility = Visibility.Collapsed;
				StorageScroll.Visibility = Visibility.Collapsed;
				GpuScroll.Visibility = Visibility.Collapsed;
				GlancePanel.Visibility = Visibility.Collapsed;
				QuickSpecsCard.Visibility = Visibility.Collapsed;
				PageHeroCard.Visibility = Visibility.Collapsed;
				_heroTimer?.Stop();
				_qsWanted = false;
				HdrIcon.Source = Icons.Get("disk");
				TxtTitle.Text = Tr("nav.sto");
				TxtSubtitle.Text = Tr("desc.sto");
				TxtCount.Text = "";
				CountPill.Visibility = Visibility.Collapsed;
				_liveRows = new List<InfoRow>();
				SetSensorsFast(on: false);
				PartitionPage.Start();
				if (LanguageManager.IsEnglish)
				{
					ToolsI18n.Apply(PartitionPage, english: true);
				}
				return;
			}
			if (PartitionPage.Visibility == Visibility.Visible)
			{
				PartitionPage.Visibility = Visibility.Collapsed;
				CountPill.Visibility = Visibility.Visible;
				SetHeaderCompact(compact: false);
				BatHdrButtons.Visibility = Visibility.Collapsed;
				InfoCard.Visibility = Visibility.Visible;
				GlancePanel.Visibility = ((!ShouldShowGlance()) ? Visibility.Collapsed : Visibility.Visible);
			}
			if (key == "sens" && !searching)
			{
				BatteryTestPage.Visibility = Visibility.Collapsed;
				PartitionPage.Visibility = Visibility.Collapsed;
				SensorsPage.Visibility = Visibility.Visible;
				SetHeaderCompact(compact: true);
				InfoCard.Visibility = Visibility.Collapsed;
				StorageScroll.Visibility = Visibility.Collapsed;
				GpuScroll.Visibility = Visibility.Collapsed;
				GlancePanel.Visibility = Visibility.Collapsed;
				QuickSpecsCard.Visibility = Visibility.Collapsed;
				PageHeroCard.Visibility = Visibility.Collapsed;
				_heroTimer?.Stop();
				_qsWanted = false;
				HdrIcon.Source = Icons.Get("temp");
				TxtTitle.Text = (_titles.TryGetValue(key, out var value) ? value : key);
				TxtSubtitle.Text = (_descs.TryGetValue(key, out var value2) ? value2 : "");
				if (!_sensCountHooked)
				{
					_sensCountHooked = true;
					SensorsPage.CountChanged += (int n) =>
					{
						if (_page == "sens" && SensorsPage.Visibility == Visibility.Visible)
						{
							TxtCount.Text = SensorCountText(n);
						}
					};
				}
				CountPill.Visibility = Visibility.Visible;
				TxtCount.Text = SensorCountText(SensorsPage.SensorCount);
				_liveRows = new List<InfoRow>();
				SetSensorsFast(on: false);
				SensorsPage.Start();
				if (LanguageManager.IsEnglish)
				{
					ToolsI18n.Apply(SensorsPage, english: true);
				}
				return;
			}
			if (SensorsPage.Visibility == Visibility.Visible)
			{
				SensorsPage.Stop();
				SensorsPage.Visibility = Visibility.Collapsed;
				SetHeaderCompact(compact: false);
				InfoCard.Visibility = Visibility.Visible;
				GlancePanel.Visibility = ((!ShouldShowGlance()) ? Visibility.Collapsed : Visibility.Visible);
				SetSensorsFast(on: false);
			}
			if (key == "pwrtest" && !searching)
			{
				BatteryTestPage.Visibility = Visibility.Visible;
				SetHeaderCompact(compact: true);
				InfoCard.Visibility = Visibility.Collapsed;
				StorageScroll.Visibility = Visibility.Collapsed;
				GpuScroll.Visibility = Visibility.Collapsed;
				GlancePanel.Visibility = Visibility.Collapsed;
				QuickSpecsCard.Visibility = Visibility.Collapsed;
				PageHeroCard.Visibility = Visibility.Collapsed;
				_heroTimer?.Stop();
				_qsWanted = false;
				HdrIcon.Source = Icons.Get(_icons.TryGetValue(key, out var value3) ? value3 : "info");
				TxtTitle.Text = (_titles.TryGetValue(key, out var value4) ? value4 : key);
				TxtSubtitle.Text = (_descs.TryGetValue(key, out var value5) ? value5 : "");
				TxtCount.Text = "";
				CountPill.Visibility = Visibility.Collapsed;
				_liveRows = new List<InfoRow>();
				_batTimer.Interval = TimeSpan.FromSeconds(3L);
				SetSensorsFast(on: false);
				return;
			}
			if (BatteryTestPage.Visibility == Visibility.Visible)
			{
				BatteryTestPage.Visibility = Visibility.Collapsed;
				CountPill.Visibility = Visibility.Visible;
				SetHeaderCompact(compact: false);
				InfoCard.Visibility = Visibility.Visible;
				GlancePanel.Visibility = ((!ShouldShowGlance()) ? Visibility.Collapsed : Visibility.Visible);
			}
			UpdateBatHeaderButtons(key);
			string value6 = "info";
			if (searching)
			{
				value6 = "search";
			}
			else if (!_icons.TryGetValue(key, out value6))
			{
				value6 = "info";
			}
			HdrIcon.Source = Icons.Get(value6);
			TextBlock txtSubtitle = TxtSubtitle;
			string text;
			if (searching)
			{
				text = Tr("desc.search");
			}
			else
			{
				text = (_descs.TryGetValue(key, out var value7) ? value7 : "");
			}
			txtSubtitle.Text = text;
			if (!searching)
			{
				TextBlock txtTitle = TxtTitle;
				string text2;
				if (key == "diag")
				{
					text2 = Tr("nav.diag");
				}
				else
				{
					text2 = (_titles.TryGetValue(key, out var value8) ? value8 : key);
				}
				txtTitle.Text = text2;
			}
			await Dispatcher.InvokeAsync(() =>
			{
			}, DispatcherPriority.Background);
			if (gen != _showGen)
			{
				return;
			}
			PageCacheEntry entry = null;
			List<InfoRow> all = _all;
			Dictionary<string, string> titles = _titles;
			List<InfoRow> list;
			string text3;
			if (searching)
			{
				list = await Task.Run(() => SearchRows(all, q, titles));
				text3 = LanguageManager.T((list.Count == 1) ? "hdr.searchresult.1" : "hdr.searchresult", q, list.Count);
			}
			else if (key == "diag")
			{
				list = DiagRows();
				AssignGroupIcons(list);
				text3 = Tr("nav.diag");
			}
			else
			{
				if (!_pageCache.TryGetValue(key, out entry))
				{
					PageCacheEntry pageCacheEntry = await Task.Run(() => BuildEntry(all, key));
					if (gen != _showGen || all != _all)
					{
						return;
					}
					if (!_pageCache.TryGetValue(key, out entry))
					{
						Dictionary<string, PageCacheEntry> pageCache = _pageCache;
						string key2 = key;
						PageCacheEntry value9;
						entry = (value9 = pageCacheEntry);
						pageCache[key2] = value9;
					}
				}
				list = entry.Rows;
				text3 = (_titles.TryGetValue(key, out var value10) ? value10 : key);
			}
			Stopwatch perf;
			List<string> slow;
			if (gen == _showGen)
			{
				perf = Stopwatch.StartNew();
				slow = new List<string>();
				TxtTitle.Text = text3;
				TxtCount.Text = LanguageManager.T((list.Count == 1) ? "hdr.props.1" : "hdr.props", list.Count);
				_liveRows = list.Where((InfoRow r) => r.Live != null).ToList();
				RefreshLive();
				P("RefreshLive");
				SetSensorsFast(_liveRows.Any((InfoRow r) => !r.LiveLight) && WindowState != WindowState.Minimized && IsVisible);
				P("Sensors.SetActive");
				_batTimer.Interval = ((key == "pwr" && !searching) ? TimeSpan.FromSeconds(1L) : TimeSpan.FromSeconds(3L));
				if (_liveRows.Any((InfoRow r) => r.LiveLight))
				{
					RefreshBatteryAsync(force: true);
				}
				BindGrid(list, entry);
				P("BindGrid");
				ShowStorageView(key == "sto" && !searching);
				ShowGpuView(key == "gpu" && !searching);
				ShowRamView(key == "ram" && !searching);
				P("Sto/Gpu/RamView");
				GlancePanel.Visibility = ((searching || (!(key == "sum") && !(key == "dmi"))) ? Visibility.Collapsed : Visibility.Visible);
				UpdateQuickSpecs(key == "sum" && !searching);
				P("Glance+QuickSpecs");
				ShowPageHero(key, list, !searching);
				if (LanguageManager.IsEnglish)
				{
					ToolsI18n.Apply(this, english: true);
				}
				P("PageHero");
				await Dispatcher.InvokeAsync(() =>
				{
				}, DispatcherPriority.Loaded);
				P("Layout+Render");
				if (slow.Count > 0)
				{
					Diag.Log("Perf", "Info", "Mở trang " + key + " chậm: " + string.Join(", ", slow));
				}
			}
			void P(string step)
			{
				long elapsedMilliseconds = perf.ElapsedMilliseconds;
				if (elapsedMilliseconds > 150)
				{
					slow.Add(step + "=" + elapsedMilliseconds + "ms");
				}
				perf.Restart();
			}
		}
		catch (Exception ex)
		{
			Diag.Log("MainWindow", "Error", "Chuyển trang '" + key + "' lỗi: " + Diag.Reason(ex), ex);
		}
	}

	private void BindGrid(List<InfoRow> rows, PageCacheEntry entry)
	{
		ListCollectionView listCollectionView = entry?.View;
		if (listCollectionView == null)
		{
			listCollectionView = new ListCollectionView(rows);
			listCollectionView.GroupDescriptions.Add(new PropertyGroupDescription("Section"));
			if (entry != null)
			{
				entry.View = listCollectionView;
			}
		}
		if (InfoGrid.ItemsSource != listCollectionView)
		{
			InfoGrid.ItemsSource = listCollectionView;
		}
	}

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		InitWindowFit();
		try
		{
			WindowInteropHelper windowInteropHelper = new WindowInteropHelper(this);
			_hwndSrc = HwndSource.FromHwnd(windowInteropHelper.Handle);
			_hwndSrc?.AddHook(PowerWndProc);
			_hwndSrc?.AddHook(DeviceWndProc);
			DeviceWatcherService.OnStorageDevicesChanged += OnStorageDevicesChanged;
			DeviceWatcherService.OnGpuDevicesChanged += OnGpuDevicesChanged;
			DeviceWatcherService.StartVolumePoll();
			_powerNotify = BatteryService.RegisterPowerNotifications(windowInteropHelper.Handle);
			InitAutoRefresh();
		}
		catch (Exception ex)
		{
			Diag.Log("MainWindow", "Warn", "Không đăng ký được thông báo nguồn: " + ex.Message, ex);
		}
	}

	protected override void OnClosing(CancelEventArgs e)
	{
		base.OnClosing(e);
		if (!e.Cancel && !InstallHubWindow.ConfirmAppClose())
		{
			e.Cancel = true;
		}
		if (!e.Cancel && _userPressedClose && AppSettings.MinimizeToTray && AppSettings.TrayEnabled)
		{
			App.RequestTrayOnlyAfterExit();
		}
		_userPressedClose = false;
	}

	protected override void OnClosed(EventArgs e)
	{
		try
		{
			_hwndSrc?.RemoveHook(PowerWndProc);
			_hwndSrc?.RemoveHook(DeviceWndProc);
			DeviceWatcherService.OnStorageDevicesChanged -= OnStorageDevicesChanged;
			DeviceWatcherService.OnGpuDevicesChanged -= OnGpuDevicesChanged;
			DeviceWatcherService.Stop();
			BatteryService.UnregisterPowerNotifications(_powerNotify);
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.Catch", ex);
		}
		base.OnClosed(e);
	}

	private nint PowerWndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
	{
		if (msg == 274 && (((IntPtr)wParam).ToInt64() & 0xFFF0) == 61536)
		{
			_userPressedClose = true;
		}
		if (msg == 536)
		{
			int num = (int)(((IntPtr)wParam).ToInt64() & 0xFFFF);
			if (num == 10 || num == 32787 || num == 18 || num == 7)
			{
				if (num != 32787 || BatteryService.IsAcDcSetting(lParam))
				{
					BatteryService.InvalidateCache();
					RequestAutoRefresh((num == 18 || num == 7) ? "máy thức dậy" : "cắm / rút sạc");
				}
				OnPowerChanged();
			}
		}
		return IntPtr.Zero;
	}

	private async void OnPowerChanged()
	{
		SystemTrayService.NotifyPowerChanged();
		int gen = ++_powerGen;
		try
		{
			await RefreshBatteryAsync(force: true);
			await Task.Delay(700);
			if (gen == _powerGen)
			{
				await RefreshBatteryAsync(force: true);
				await Task.Delay(1500);
				if (gen == _powerGen)
				{
					await RefreshBatteryAsync(force: true);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("MainWindow", "Warn", "Làm mới pin sau sự kiện nguồn lỗi: " + ex.Message, ex);
		}
	}

	private async Task RefreshBatteryAsync(bool force)
	{
		if (force)
		{
			await _batGate.WaitAsync();
		}
		else if (!(await _batGate.WaitAsync(0)))
		{
			return;
		}
		try
		{
			BatterySnapshot snap = await BatteryService.ReadAsync();
			if (IsLoaded)
			{
				SetFooterBattery(snap, null);
				RefreshLive(lightOnly: true);
			}
		}
		catch (Exception ex)
		{
			Diag.Log("MainWindow", "Warn", "Làm mới pin lỗi: " + ex.Message, ex);
		}
		finally
		{
			_batGate.Release();
		}
	}

	private void ChkDark_Click(object sender, RoutedEventArgs e)
	{
		ThemeManager.Apply(ChkDark.IsChecked == true);
	}

	private void BtnQuickTheme_Click(object sender, RoutedEventArgs e)
	{
		ThemeManager.Apply(!ThemeManager.IsDark);
	}

	private void BtnQuickLang_Click(object sender, RoutedEventArgs e)
	{
		LanguageSwitch.Request(LanguageManager.IsEnglish ? "vi" : "en");
	}

	private void UpdateQuickLangButton()
	{
		if (BtnQuickLang != null)
		{
			BtnQuickLang.Content = (LanguageManager.IsEnglish ? "EN" : "VI");
			BtnQuickLang.ToolTip = (LanguageManager.IsEnglish ? "English — click to switch to Vietnamese" : "Tiếng Việt — bấm để chuyển English");
		}
	}

	private void UpdateQuickThemeButton()
	{
		if (BtnQuickTheme != null)
		{
			Ui.SetIcon(BtnQuickTheme, ThemeManager.IsDark ? "sun" : "moon");
		}
		if (BtnQuickTheme != null)
		{
			BtnQuickTheme.ToolTip = LanguageManager.Translate(ThemeManager.IsDark ? "Đang nền Tối. Bấm chuyển sang nền Sáng" : "Đang nền Sáng. Bấm chuyển sang nền Tối");
		}
	}

	private void OnThemeChanged()
	{
		ChkDark.IsChecked = ThemeManager.IsDark;
		UpdateQuickThemeButton();
		foreach (PageCacheEntry value in _pageCache.Values)
		{
			value.View = null;
		}
		if (IsLoaded && !_loading && _all.Count > 0)
		{
			ShowPage(_page);
		}
		UpdateGlance();
		ApplyAdWebTheme();
	}

	private void Tree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
	{
		if (!(e.NewValue is NavNode { Key: not null } navNode))
		{
			return;
		}
		if (navNode.Key == "pwrsaver")
		{
			if (_page != "pwr" && _page != "pwrtest")
			{
				TxtSearch.TextChanged -= TxtSearch_TextChanged;
				TxtSearch.Text = "";
				TxtSearch.TextChanged += TxtSearch_TextChanged;
				ShowPage("pwr");
			}
			if (_openingSaverFromTree)
			{
				return;
			}
			_openingSaverFromTree = true;
			Dispatcher.BeginInvoke((Action)(() =>
			{
				try
				{
					OpenBatterySaverPopup();
				}
				finally
				{
					_openingSaverFromTree = false;
				}
			}), DispatcherPriority.Input);
		}
		else
		{
			TxtSearch.TextChanged -= TxtSearch_TextChanged;
			TxtSearch.Text = "";
			TxtSearch.TextChanged += TxtSearch_TextChanged;
			ShowPage(navNode.Key);
		}
	}

	private void Tree_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		try
		{
			DependencyObject dependencyObject = e.OriginalSource as DependencyObject;
			while (dependencyObject != null && !(dependencyObject is TreeViewItem))
			{
				dependencyObject = VisualTreeHelper.GetParent(dependencyObject);
			}
			if (!(dependencyObject is TreeViewItem { DataContext: NavNode { Key: "pwrsaver" } } treeViewItem) || !treeViewItem.IsSelected || _openingSaverFromTree)
			{
				return;
			}
			_openingSaverFromTree = true;
			Dispatcher.BeginInvoke((Action)(() =>
			{
				try
				{
					OpenBatterySaverPopup();
				}
				finally
				{
					_openingSaverFromTree = false;
				}
			}), DispatcherPriority.Input);
		}
		catch (Exception ex)
		{
			Diag.Silent("MainWindow.TreePreviewMouseUp", ex);
		}
	}

	private static bool LaunchBrowser(string url)
	{
		if (ShellLaunch.Open(url))
		{
			return true;
		}
		Diag.Log("MainWindow", "Warn", "Không mở được trình duyệt: " + url);
		return false;
	}

	private async void BtnRefresh_Click(object sender, RoutedEventArgs e)
	{
		AppTelemetryService.ForceOnlineRefresh();
		try
		{
			await LoadAsync();
		}
		finally
		{
			AppTelemetryService.EndForcedCollection();
		}
	}

	private void BtnStress_Click(object sender, RoutedEventArgs e)
	{
		if (_stress != null && _stress.IsLoaded)
		{
			_stress.Activate();
			return;
		}
		_stress = new StressTestWindow
		{
			Owner = this
		};
		AppTelemetryService.TrackEvent("stress_test");
		_stress.Show();
	}

	private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
	{
		if (IsLoaded)
		{
			_searchTimer.Stop();
			_searchTimer.Start();
		}
	}

	private void BtnClearSearch_Click(object sender, RoutedEventArgs e)
	{
		TxtSearch.Text = "";
	}

	private void Grid_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		if (IsInsideButton(e.OriginalSource as DependencyObject))
		{
			return;
		}
		DataGridRow dataGridRow = ItemsControl.ContainerFromElement(InfoGrid, e.OriginalSource as DependencyObject) as DataGridRow;
		if (dataGridRow?.Item is InfoRow infoRow)
		{
			if (infoRow.ClickAction != null)
			{
				RunAction(infoRow);
			}
			else if (infoRow.IsHyperlink)
			{
				OpenLink(infoRow);
			}
			else if (infoRow.HasHelp)
			{
				ShowRowHelp(dataGridRow, infoRow);
			}
		}
	}

	private static bool IsInsideButton(DependencyObject d)
	{
		while (d != null)
		{
			if (d is ButtonBase)
			{
				return true;
			}
			d = ((!(d is Visual) && !(d is Visual3D)) ? LogicalTreeHelper.GetParent(d) : VisualTreeHelper.GetParent(d));
		}
		return false;
	}

	private void GoogleButton_Click(object sender, RoutedEventArgs e)
	{
		e.Handled = true;
		if (sender is FrameworkElement { DataContext: InfoRow dataContext })
		{
			OpenGoogle(dataContext);
		}
	}

	private async void OpenGoogle(InfoRow r)
	{
		try
		{
			string url = r?.GoogleUrl;
			bool flag = await Task.Run(() => r != null && r.OpenGoogle());
			TxtStatus.Text = (flag ? (LanguageManager.Translate("Đã mở Google: ") + HostOf(url)) : LanguageManager.Translate("Không mở được Google"));
		}
		catch (Exception ex)
		{
			TxtStatus.Text = L("Không mở được Google: ", "Could not open Google: ") + Diag.UserReason(ex);
		}
	}

	private void ShowRowHelp(DataGridRow row, InfoRow r)
	{
		if (!HnqaDetailHost.IsSuppressed(r))
		{
			object obj = HelpContent.ForRow(r);
			if (obj != null)
			{
				GuessFlyout.Show(row, obj, pinned: true, r);
			}
		}
	}

	private void InfoGrid_PreviewKeyDown(object sender, KeyEventArgs e)
	{
		if ((Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.None && (e.Key == Key.C || e.Key == Key.Insert))
		{
			e.Handled = true;
			InfoRow selected = Selected;
			if (selected != null)
			{
				CopyTextAsync(selected.DisplayValue, "Đã sao chép giá trị: " + Short(selected.DisplayValue));
			}
		}
	}

	private void MenuOpenLink_Click(object s, RoutedEventArgs e)
	{
		if (Selected != null && Selected.HasGoogleLookup)
		{
			OpenGoogle(Selected);
		}
		else if (Selected != null && Selected.IsHyperlink)
		{
			if (Selected.ClickAction != null)
			{
				RunAction(Selected);
			}
			else
			{
				OpenLink(Selected);
			}
		}
		else
		{
			TxtStatus.Text = "Dòng này không phải liên kết";
		}
	}

	private async void MenuCopyLink_Click(object s, RoutedEventArgs e)
	{
		_ = 1;
		try
		{
			if (Selected != null && Selected.HasGoogleLookup)
			{
				await CopyTextAsync(Selected.GoogleUrl, "Đã sao chép địa chỉ liên kết Google");
			}
			else if (Selected != null && Selected.IsHyperlink && !string.IsNullOrEmpty(Selected.NavigateUrl))
			{
				await CopyTextAsync(Selected.NavigateUrl, "Đã sao chép địa chỉ liên kết");
			}
			else
			{
				TxtStatus.Text = LanguageManager.Translate("Dòng này không phải liên kết");
			}
		}
		catch (Exception ex)
		{
			TxtStatus.Text = L("Lỗi sao chép: ", "Copy failed: ") + Diag.UserReason(ex);
		}
	}

	private async void MenuCopyValue_Click(object s, RoutedEventArgs e)
	{
		if (Selected != null)
		{
			await CopyTextAsync(Selected.DisplayValue, "Đã sao chép giá trị");
		}
	}

	private async void MenuCopyRow_Click(object s, RoutedEventArgs e)
	{
		if (Selected != null)
		{
			await CopyTextAsync(Selected.DisplayField + ": " + Selected.DisplayValue, "Đã sao chép dòng");
		}
	}

	private async Task<bool> CopyTextAsync(string text, string msg)
	{
		try
		{
			bool flag = await SafeClipboard.TrySetTextAsync(text);
			TxtStatus.Text = LanguageManager.Translate(flag ? msg : "Không sao chép được: clipboard đang bị ứng dụng khác giữ - hãy thử lại");
			return flag;
		}
		catch (Exception ex)
		{
			TxtStatus.Text = L("Lỗi sao chép: ", "Copy failed: ") + Diag.UserReason(ex);
			return false;
		}
	}

	private void InfoGrid_ScrollChanged(object sender, ScrollChangedEventArgs e)
	{
		if (_qsWanted && e.OriginalSource is ScrollViewer scrollViewer && scrollViewer.TemplatedParent == InfoGrid)
		{
			Visibility visibility = ((!(scrollViewer.VerticalOffset <= 2.0)) ? Visibility.Collapsed : Visibility.Visible);
			if (QuickSpecsCard.Visibility != visibility)
			{
				QuickSpecsCard.Visibility = visibility;
			}
		}
	}

	private void UpdateQuickSpecs(bool show)
	{
		if (!_qsHooked)
		{
			_qsHooked = true;
			InfoGrid.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(InfoGrid_ScrollChanged));
		}
		string text = "";
		if (show)
		{
			try
			{
				text = QuickSpecs.Format(Collector.LastQuickSpecs, Collector.DiskDrives);
			}
			catch (Exception ex)
			{
				Diag.Log("MainWindow", "Warn", "Dựng tóm tắt cấu hình lỗi: " + Diag.Reason(ex), ex);
			}
		}
		bool flag = (_qsWanted = show && text.Length > 0);
		QuickSpecsCard.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (flag && TxtQuickSpecs.Text != text)
		{
			TxtQuickSpecs.Text = text;
		}
		QuickSpecInfo quickSpecInfo = (flag ? Collector.LastQuickSpecs : null);
		bool flag2 = quickSpecInfo?.PanelTypeGuess ?? false;
		if (flag2)
		{
			TxtQuickSpecs.DataContext = new QuickSpecsGuess(quickSpecInfo);
		}
		else
		{
			TxtQuickSpecs.ClearValue(FrameworkElement.DataContextProperty);
		}
		GuessFlyout.SetHoverOpen(TxtQuickSpecs, flag2);
		TxtQuickSpecs.ToolTip = (flag2 ? null : L("Có thể bôi đen để chép một phần, hoặc bấm Copy cấu hình để chép cả dòng (không kèm Service Tag)", "Select text to copy part of it, or press Copy specs to copy the whole line (without the Service Tag)"));
	}

	private async void BtnCopySpecs_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			string text = QuickSpecs.Format(Collector.LastQuickSpecs, Collector.DiskDrives, includeServiceTag: false);
			if (string.IsNullOrWhiteSpace(text))
			{
				return;
			}
			if (!(await SafeClipboard.TrySetTextAsync(text)))
			{
				TxtStatus.Text = LanguageManager.Translate("Không sao chép được cấu hình: clipboard đang bị ứng dụng khác giữ - hãy thử lại");
				return;
			}
			TxtStatus.Text = LanguageManager.Translate("Đã sao chép cấu hình!");
			BtnCopySpecs.Content = LanguageManager.Translate("✓ Đã sao chép cấu hình!");
			Ui.SetIcon(BtnCopySpecs, "ok");
			if (_specsCopiedTimer == null)
			{
				_specsCopiedTimer = new DispatcherTimer
				{
					Interval = TimeSpan.FromSeconds(2L)
				};
				_specsCopiedTimer.Tick += (object? a, EventArgs b) =>
				{
					try
					{
						_specsCopiedTimer?.Stop();
						BtnCopySpecs.Content = LanguageManager.Translate("Copy cấu hình");
						Ui.SetIcon(BtnCopySpecs, "copy");
					}
					catch
					{
					}
				};
			}
			_specsCopiedTimer.Stop();
			_specsCopiedTimer.Start();
		}
		catch (Exception ex)
		{
			TxtStatus.Text = L("Lỗi sao chép cấu hình: ", "Could not copy the specs: ") + Diag.UserReason(ex);
		}
	}

	private void UpdateServiceTagBadge()
	{
		_serviceTag = _all.FirstOrDefault((InfoRow r) => r.Page == "_meta" && r.Field == "ServiceTag")?.Value;
		bool flag = !string.IsNullOrWhiteSpace(_serviceTag);
		TxtServiceTag.Text = (flag ? _serviceTag : "");
		BtnServiceTag.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		ResetTagBadge();
	}

	private async void BtnServiceTag_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			string tag = _serviceTag;
			if (!string.IsNullOrWhiteSpace(tag))
			{
				if (await SafeClipboard.TrySetTextAsync(tag))
				{
					TxtStatus.Text = LanguageManager.Translate("Đã sao chép Service Tag: ") + tag;
					ShowTagCopied();
				}
				else
				{
					TxtStatus.Text = LanguageManager.Translate("Không sao chép được Service Tag: clipboard đang bị ứng dụng khác giữ - hãy thử lại");
				}
			}
		}
		catch (Exception ex)
		{
			TxtStatus.Text = L("Lỗi sao chép Service Tag: ", "Could not copy the Service Tag: ") + Diag.UserReason(ex);
		}
	}

	private void ShowTagCopied()
	{
		ImgServiceTag.Source = Icons.Get("ok");
		BtnServiceTag.Tag = "copied";
		BtnServiceTag.ToolTip = null;
		if (_copiedTip == null)
		{
			_copiedTip = new ToolTip
			{
				Placement = PlacementMode.Bottom,
				StaysOpen = true
			};
		}
		_copiedTip.Content = LanguageManager.Translate("Đã sao chép!");
		_copiedTip.PlacementTarget = BtnServiceTag;
		_copiedTip.IsOpen = true;
		_tagTimer.Stop();
		_tagTimer.Start();
	}

	private void ResetTagBadge()
	{
		_tagTimer.Stop();
		if (_copiedTip != null)
		{
			_copiedTip.IsOpen = false;
		}
		BtnServiceTag.Tag = null;
		BtnServiceTag.ToolTip = LanguageManager.Translate("Bấm để sao chép Service Tag");
		ImgServiceTag.Source = Icons.Get("copy");
	}

	private async void RunAction(InfoRow r)
	{
		if (r?.ClickAction == null || _runningAction)
		{
			return;
		}
		_runningAction = true;
		TxtStatus.Text = "Đang thực hiện: " + r.Field + " ...";
		try
		{
			string text = await Task.Run(r.ClickAction);
			TxtStatus.Text = (string.IsNullOrEmpty(text) ? "Xong" : text);
		}
		catch (Exception ex)
		{
			Diag.Log("MainWindow", "Warn", "Chạy '" + r.Field + "' lỗi: " + Diag.Reason(ex), ex);
			TxtStatus.Text = L("Không thực hiện được: ", "Could not do that: ") + Diag.UserReason(ex);
		}
		finally
		{
			_runningAction = false;
		}
	}

	private async void OpenLink(InfoRow r)
	{
		try
		{
			bool flag = await Task.Run(() => r != null && r.OpenLink());
			TxtStatus.Text = (flag ? (LanguageManager.Translate("Đã mở trình duyệt: ") + HostOf(r?.NavigateUrl)) : LanguageManager.Translate("Không mở được liên kết"));
		}
		catch (Exception ex)
		{
			TxtStatus.Text = L("Không mở được liên kết: ", "Could not open the link: ") + Diag.UserReason(ex);
		}
	}

	private static string HostOf(string url)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
		{
			return "";
		}
		return result.Host;
	}

	private static string Short(string t)
	{
		if (t == null || t.Length <= 80)
		{
			return t;
		}
		return t.Substring(0, 80) + "...";
	}

}
