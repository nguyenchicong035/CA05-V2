using System;
using System.CodeDom.Compiler;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Media;
using System.Printing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;
using System.Windows.Navigation;
using System.Windows.Resources;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;
using SysInfoWpf.Controls;
using SysInfoWpf.Models;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Ai;
using SysInfoWpf.Services.AiSearch;
using SysInfoWpf.Services.Bloat;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.LunarClock;
using SysInfoWpf.Services.Phien5;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Services.Printers;
using SysInfoWpf.Views.Controls;

namespace SysInfoWpf.Views;

public partial class ToolsWindow : Window, IComponentConnector, IStyleConnector
{
	private sealed class ActivityEntry
	{
		public object Key;

		public string Title = "";

		public string Stage = "";

		public int Percent = -1;

		public readonly Stopwatch Clock = Stopwatch.StartNew();
	}

	private sealed class ActivityEndOnDispose : IDisposable
	{
		private Action _end;

		public ActivityEndOnDispose(Action end)
		{
			_end = end;
		}

		public void Dispose()
		{
			_end?.Invoke();
			_end = null;
		}
	}

	private sealed class BlRow
	{
		public BlVolume V;

		public string Drive { get; set; }

		public string Kind { get; set; }

		public string State { get; set; }

		public Brush StateBrush { get; set; }

		public string KeyText { get; set; }

		public override string ToString()
		{
			return Drive + " " + State;
		}
	}

	private sealed class PageLockInfo
	{
		public Border Banner;

		public Thickness OrigMargin;

		public UIElement Content;

		public double OrigOpacity = 1.0;

		public FeatureState State;

		public string Msg = "";
	}

	private sealed class PageHit
	{
		public string Text;

		public string PageTag;

		public FrameworkElement Element;

		public int Score;
	}

	private sealed class PrinterRow
	{
		public string Name { get; set; }

		public string Display { get; set; }

		public string Port { get; set; }

		public string State { get; set; }

		public Brush StateBrush { get; set; }

		public override string ToString()
		{
			if (!string.IsNullOrEmpty(Display))
			{
				return Display;
			}
			return Name ?? "";
		}
	}

	private sealed class InputField
	{
		public string Label;

		public bool Password;

		public IList<string> Options;

		public string Value = "";

		public string Placeholder = "";
	}

	private struct SYSTEM_POWER_STATUS
	{
		public byte ACLineStatus;

		public byte BatteryFlag;

		public byte BatteryLifePercent;

		public byte SystemStatusFlag;

		public int BatteryLifeTime;

		public int BatteryFullLifeTime;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct ScreenDevMode
	{
		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string dmDeviceName;

		public short dmSpecVersion;

		public short dmDriverVersion;

		public short dmSize;

		public short dmDriverExtra;

		public int dmFields;

		public int dmPositionX;

		public int dmPositionY;

		public int dmDisplayOrientation;

		public int dmDisplayFixedOutput;

		public short dmColor;

		public short dmDuplex;

		public short dmYResolution;

		public short dmTTOption;

		public short dmCollate;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string dmFormName;

		public short dmLogPixels;

		public int dmBitsPerPel;

		public int dmPelsWidth;

		public int dmPelsHeight;

		public int dmDisplayFlags;

		public int dmDisplayFrequency;

		public int dmICMMethod;

		public int dmICMIntent;

		public int dmMediaType;

		public int dmDitherType;

		public int dmReserved1;

		public int dmReserved2;

		public int dmPanningWidth;

		public int dmPanningHeight;
	}

	private struct ScreenRect
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct ScreenMonitorInfoEx
	{
		public int cbSize;

		public ScreenRect rcMonitor;

		public ScreenRect rcWork;

		public uint dwFlags;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string szDevice;
	}

	private struct ShQueryRbInfo
	{
		public int cbSize;

		public long i64Size;

		public long i64NumItems;
	}

	private sealed class BloatScopeRowConverter : IValueConverter
	{
		public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
		{
			if (!(value is BloatwareItem { IsAppx: not false } bloatwareItem))
			{
				return "";
			}
			return BloatScopePlan.RowText(BloatScopePlan.Get(bloatwareItem.PackageFullName));
		}

		public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
		{
			return System.Windows.Data.Binding.DoNothing;
		}
	}

	private readonly List<ActivityEntry> _activities = new List<ActivityEntry>();

	private DispatcherTimer _activityTimer;

	private DateTime _activityDoneUtc = DateTime.MinValue;

	private string _lastClickedText;

	private readonly Dictionary<FrameworkElement, HeroBanner> _pageHeroes = new Dictionary<FrameworkElement, HeroBanner>();

	private List<AppRestoreEntry> _appRestore;

	private bool _appRestoreBusyFlag;

	private List<BlVolume> _blVolumes = new List<BlVolume>();

	private bool _blBusyFlag;

	private bool _blServicePending;

	private DispatcherTimer _blOffTimer;

	private bool _blCloseHooked;

	private bool _blockRestoreBusy;

	private DefenderSnapshot _defSnap;

	private List<DefenderLogic.Check> _defChecks = new List<DefenderLogic.Check>();

	private DefenderLogic.Plan _defPlan;

	private bool _defBusyFlag;

	private bool _defFollowupRunning;

	private List<FirewallBlockerLogic.RuleInfo> _fwRules = new List<FirewallBlockerLogic.RuleInfo>();

	private List<FirewallBlockerService.RunningApp> _fwApps = new List<FirewallBlockerService.RunningApp>();

	private HashSet<string> _fwExtBlocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private FirewallStatusInfo _fwStatus;

	private int _fwDirection = 2;

	private int _fwActionFilter;

	private bool _fwBusyFlag;

	private bool _fwLoading;

	private readonly AiListAssist<FwRuleRow> _aiFw = new AiListAssist<FwRuleRow>("tools.firewall", (FwRuleRow r) => FirewallBlockerLogic.NormalizePath(r.Location), (FwRuleRow r) => SemanticRank.Text(r.Name, Path.GetFileNameWithoutExtension(r.Location ?? "")));

	private const double FwListMinHeight = 220.0;

	private static readonly string[] LicPageTags = new string[18]
	{
		"Device", "Disk", "Clean", "Update", "Version", "DriverBlock", "Startup", "Bloatware", "Firewall", "Saver",
		"Repair", "Printer", "Tray", "Lunar", "BitLocker", "Defender", "NetMon", "Tweaks"
	};

	private ToggleButton _lastAllowedNav;

	private const string LicBadgeTag = "ShopLicLockBadge";

	private readonly Dictionary<FrameworkElement, PageLockInfo> _licPages = new Dictionary<FrameworkElement, PageLockInfo>();

	private bool _licInit;

	private bool _lunarHealing;

	private static readonly string[] NewPcPages = new string[3] { "Update", "BitLocker", "Saver" };

	private static readonly string[] SearchPageNames = new string[18]
	{
		"PageDevice", "PageDisk", "PageClean", "PageUpdate", "PageVersion", "PageSaver", "PageTray", "PageLunar", "PageDriverBlock", "PageStartup",
		"PageBloatware", "PageFirewall", "PagePrinter", "PageRepair", "PageBitLocker", "PageDefender", "PageNetMon", "PageTweaks"
	};

	private static readonly string[] ItemTextProps = new string[8] { "Name", "Title", "DisplayName", "Ssid", "CleanName", "FileName", "Manufacturer", "HardwareId" };

	private List<PrinterFixService.PrinterQueueInfo> _printerQueues = new List<PrinterFixService.PrinterQueueInfo>();

	private const string PrintKey = "SYSTEM\\CurrentControlSet\\Control\\Print";

	private const string RpcPolicyKey = "SOFTWARE\\Policies\\Microsoft\\Windows NT\\Printers\\RPC";

	private const string PnPPolicyKey = "SOFTWARE\\Policies\\Microsoft\\Windows NT\\Printers\\PointAndPrint";

	private const string ShareBackupKey = "SOFTWARE\\HNQA\\CA05\\PrinterShareBackup";

	private static readonly (string Key, string Name, int Value)[] ShareFixes = new (string, string, int)[4]
	{
		("SYSTEM\\CurrentControlSet\\Control\\Print", "RpcAuthnLevelPrivacyEnabled", 0),
		("SOFTWARE\\Policies\\Microsoft\\Windows NT\\Printers\\RPC", "RpcUseNamedPipeProtocol", 1),
		("SOFTWARE\\Policies\\Microsoft\\Windows NT\\Printers\\RPC", "RpcProtocols", 7),
		("SOFTWARE\\Policies\\Microsoft\\Windows NT\\Printers\\PointAndPrint", "RestrictDriverInstallationToAdministrators", 0)
	};

	private static readonly Regex CopyRx = new Regex("\\s*\\((Copy|Bản sao|Kopie|Copie)\\s*\\d+\\)\\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private bool _printerCodeBusyFlag;

	private CancellationTokenSource _fixAllCts;

	private bool _printerLanBusyFlag;

	private readonly ObservableCollection<NetPrinterRow> _netPrinters = new ObservableCollection<NetPrinterRow>();

	private CancellationTokenSource _netScanCts;

	private CancellationTokenSource _netInstallCts;

	private bool _netScanBusyFlag;

	private bool _netInstallBusyFlag;

	private bool _netEmptyIsScanning;

	private string _netWuBlockReason = "";

	private List<string> _netInstalledDrivers = new List<string>();

	private List<PrinterNetScanLogic.ExistingQueue> _netExistingQueues = new List<PrinterNetScanLogic.ExistingQueue>();

	private bool _updateBusy;

	private DateTime _lastUpdateRead = DateTime.MinValue;

	private WindowsUpdateControlService.Snapshot _updateSnapshot;

	private WindowsUpdateControlService.ConflictReport _conflicts;

	private string _lastVerifyCommand = "reg query \"HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\"";

	private bool _masterLocked;

	private int _wuReadSeq;

	private string _featurePresetKey;

	private static readonly Geometry GeoLock = HeroBanner.GeoLock;

	private static readonly Geometry GeoUnlock = HeroBanner.GeoUnlock;

	private static readonly Geometry GeoShieldOff = HeroBanner.GeoShieldOff;

	private DispatcherTimer _liveTimer;

	private bool _heroBusy;

	private bool _liveReading;

	private string _heroKind = "";

	private string _lastSig;

	private DateTime _lastConflictScan = DateTime.MinValue;

	private CancellationTokenSource _diskCts;

	private CancellationTokenSource _zaloCts;

	private CancellationTokenSource _tempCts;

	private StorageToolsService.TempPreview _tempPreview;

	private SoundPlayer _soundPlayer;

	private MemoryStream _soundMemory;

	private readonly SpaceSnifferControl _sniffer = new SpaceSnifferControl();

	private int _diskViewMode;

	private int _uiSnapPending;

	private readonly Stopwatch _tableRefreshClock = Stopwatch.StartNew();

	private bool _scanRunning;

	private static readonly string[] SpotlightChips = new string[5] { "Tất cả", "Dọn dẹp", "Bảo mật", "Hệ thống", "Sửa lỗi" };

	private static readonly string[] SpotlightSuggestTitles = new string[10] { "Test máy trên Web", "Sửa lỗi máy in", "Dọn rác Temp", "Windows Update", "Chặn Driver Update", "Tiết kiệm pin", "Đổi DNS 1 chạm", "Cài lại ứng dụng đã gỡ", "Gỡ Bloatware", "Ứng dụng khởi động" };

	private static ToolsWindow _current;

	private readonly HashSet<string> _completedDeviceTests = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private MediaPlayer _speakerClip;

	private int _driveBarGen;

	private int _driveSummaryGen;

	private int _diskHeroGen;

	private int _cleanHeroGen;

	private volatile string _diskFocusPath;

	private string _tableShownPath;

	private bool _saverSuppressEvents;

	private bool _saverBusyFlag;

	private bool _recycleBinBusyFlag;

	private CancellationTokenSource _dupCts;

	private List<DuplicateFileGroup> _duplicateGroups = new List<DuplicateFileGroup>();

	private List<StaleLargeFileItem> _staleFiles = new List<StaleLargeFileItem>();

	private bool _dupBusyFlag;

	private DriverBlockSnapshot _driverSnapshot;

	private List<PnpDeviceItem> _installedDeviceList = new List<PnpDeviceItem>();

	private bool _driverBusyFlag;

	private bool _driverOpBusyFlag;

	private string _heroDriverSubtitle;

	private List<StartupAppItem> _startupAppList = new List<StartupAppItem>();

	private bool _startupLoading;

	private readonly AiListAssist<StartupAppItem> _aiStartup = new AiListAssist<StartupAppItem>("tools.startup", (StartupAppItem s) => StartupItemKey(s), (StartupAppItem s) => SemanticRank.Text(s.Name, s.Publisher, Path.GetFileName((s.Command ?? "").Trim('"').Split('"')[0])));

	private readonly AiListAssist<PnpDeviceItem> _aiDevices = new AiListAssist<PnpDeviceItem>("tools.devices", (PnpDeviceItem d) => d.HardwareId + "|" + d.Name, (PnpDeviceItem d) => SemanticRank.Text(d.Name, d.Manufacturer, d.DeviceClass));

	private List<BloatwareItem> _bloatwareList = new List<BloatwareItem>();

	private List<RemovedBloatwareEntry> _removedBloatwareHistory = new List<RemovedBloatwareEntry>();

	private bool _bloatwareBusyFlag;

	private string _bloatHistoryEmptyText;

	private bool _bloatFiltersFilling;

	public static readonly IValueConverter BloatScopeRow = new BloatScopeRowConverter();

	private List<SystemRepairService.WifiProfileItem> _wifiProfiles = new List<SystemRepairService.WifiProfileItem>();

	private bool _repairBusyFlag;

	private DateTime _repairLoadedUtc = DateTime.MinValue;

	private readonly Dictionary<System.Windows.Controls.Button, string> _dnsBaseIcon = new Dictionary<System.Windows.Controls.Button, string>();

	private CancellationTokenSource _netDiagCts;

	private CancellationTokenSource _netTraceCts;

	private PowerStorageTweaksInfo _powerTweaks;

	private WindowsLicenseInfo _licenseInfo;

	private List<ContextMenuItem> _contextMenuItems = new List<ContextMenuItem>();

	private BitLockerDriveInfo _bitLockerInfo;

	private SystemTweaksState _sysTweaks;

	private List<BsodCrashItem> _bsodCrashes = new List<BsodCrashItem>();

	private bool _bitlockerBusyFlag;

	private DispatcherTimer _bitlockerTimer;

	private DispatcherTimer _i18nTimer;

	private string _bitlockerPollDrive;

	private bool _bitlockerPolling;

	private const string BitLockerPolicyKey = "SYSTEM\\CurrentControlSet\\Control\\BitLocker";

	private bool _bitlockerPollEncrypt;

	private bool _driverBackupBusy;

	private bool _restorePointBusyFlag;

	private bool _cleanupBusyFlag;

	private bool _printerBusyFlag;

	private int _printerSpoolerRestartFailures;

	private bool _printerChecklistReported;

	private bool _printerChecklistResetting;

	private bool _printerAutoRediscoverLoading;

	private bool _appRestoreBusy
	{
		get
		{
			return _appRestoreBusyFlag;
		}
		set
		{
			TrackBusy(ref _appRestoreBusyFlag, value, "_appRestoreBusy");
		}
	}

	private bool _blBusy
	{
		get
		{
			return _blBusyFlag;
		}
		set
		{
			TrackBusy(ref _blBusyFlag, value, "_blBusy");
		}
	}

	private bool _defBusy
	{
		get
		{
			return _defBusyFlag;
		}
		set
		{
			TrackBusy(ref _defBusyFlag, value, "_defBusy");
		}
	}

	private bool _fwBusy
	{
		get
		{
			return _fwBusyFlag;
		}
		set
		{
			TrackBusy(ref _fwBusyFlag, value, "_fwBusy");
		}
	}

	private bool _printerCodeBusy
	{
		get
		{
			return _printerCodeBusyFlag;
		}
		set
		{
			TrackBusy(ref _printerCodeBusyFlag, value, "_printerCodeBusy");
		}
	}

	private bool _printerLanBusy
	{
		get
		{
			return _printerLanBusyFlag;
		}
		set
		{
			TrackBusy(ref _printerLanBusyFlag, value, "_printerLanBusy");
		}
	}

	private bool _netScanBusy
	{
		get
		{
			return _netScanBusyFlag;
		}
		set
		{
			TrackBusy(ref _netScanBusyFlag, value, "_netScanBusy");
		}
	}

	private bool _netInstallBusy
	{
		get
		{
			return _netInstallBusyFlag;
		}
		set
		{
			TrackBusy(ref _netInstallBusyFlag, value, "_netInstallBusy");
		}
	}

	private bool _saverBusy
	{
		get
		{
			return _saverBusyFlag;
		}
		set
		{
			TrackBusy(ref _saverBusyFlag, value, "_saverBusy");
		}
	}

	private bool _recycleBinBusy
	{
		get
		{
			return _recycleBinBusyFlag;
		}
		set
		{
			TrackBusy(ref _recycleBinBusyFlag, value, "_recycleBinBusy");
		}
	}

	private bool _dupBusy
	{
		get
		{
			return _dupBusyFlag;
		}
		set
		{
			TrackBusy(ref _dupBusyFlag, value, "_dupBusy");
		}
	}

	private bool _driverBusy
	{
		get
		{
			return _driverBusyFlag;
		}
		set
		{
			TrackBusy(ref _driverBusyFlag, value, "_driverBusy");
		}
	}

	private bool _driverOpBusy
	{
		get
		{
			return _driverOpBusyFlag;
		}
		set
		{
			TrackBusy(ref _driverOpBusyFlag, value, "_driverOpBusy");
		}
	}

	private bool _bloatwareBusy
	{
		get
		{
			return _bloatwareBusyFlag;
		}
		set
		{
			TrackBusy(ref _bloatwareBusyFlag, value, "_bloatwareBusy");
		}
	}

	private bool _repairBusy
	{
		get
		{
			return _repairBusyFlag;
		}
		set
		{
			if (_repairBusyFlag != value)
			{
				_repairBusyFlag = value;
				if (value)
				{
					ActivityBegin(_activities, _lastClickedText ?? L("Tác vụ sửa lỗi", "Repair task"));
				}
				else
				{
					ActivityEnd(_activities, null, null);
				}
			}
		}
	}

	private bool _bitlockerBusy
	{
		get
		{
			return _bitlockerBusyFlag;
		}
		set
		{
			TrackBusy(ref _bitlockerBusyFlag, value, "_bitlockerBusy");
		}
	}

	private bool _restorePointBusy
	{
		get
		{
			return _restorePointBusyFlag;
		}
		set
		{
			TrackBusy(ref _restorePointBusyFlag, value, "_restorePointBusy");
		}
	}

	private bool _cleanupBusy
	{
		get
		{
			return _cleanupBusyFlag;
		}
		set
		{
			TrackBusy(ref _cleanupBusyFlag, value, "_cleanupBusy");
		}
	}

	private bool _printerBusy
	{
		get
		{
			return _printerBusyFlag;
		}
		set
		{
			TrackBusy(ref _printerBusyFlag, value, "_printerBusy");
		}
	}

	private void InitActivityAndStickyHeroes()
	{
		HeroBanner.BusyChanged += OnHeroBusyChanged;
		Closed += (object? s, EventArgs e) =>
		{
			HeroBanner.BusyChanged -= OnHeroBusyChanged;
			_activityTimer?.Stop();
		};
		PreviewMouseLeftButtonDown += RememberClickedButton;
		_activityTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1L)
		};
		_activityTimer.Tick += (object? s, EventArgs e) =>
		{
			RenderActivity();
		};
		FrameworkElement[] array = new FrameworkElement[14]
		{
			PageDevice, PageClean, PageUpdate, PageVersion, PageDriverBlock, PageStartup, PageBloatware, PageFirewall, PageSaver, PageRepair,
			PagePrinter, PageBitLocker, PageDefender, PageDisk
		};
		foreach (FrameworkElement frameworkElement in array)
		{
			HeroBanner heroBanner = FindHero(frameworkElement);
			if (heroBanner != null)
			{
				_pageHeroes[frameworkElement] = heroBanner;
				if (frameworkElement is ScrollViewer sv)
				{
					MakeHeroSticky(sv, heroBanner);
				}
			}
		}
	}

	private static HeroBanner FindHero(object node)
	{
		if (node is HeroBanner result)
		{
			return result;
		}
		if (!(node is DependencyObject current))
		{
			return null;
		}
		foreach (object child in LogicalTreeHelper.GetChildren(current))
		{
			HeroBanner heroBanner = FindHero(child);
			if (heroBanner != null)
			{
				return heroBanner;
			}
		}
		return null;
	}

	private static void MakeHeroSticky(ScrollViewer sv, HeroBanner hero)
	{
		TranslateTransform shift = new TranslateTransform();
		hero.RenderTransform = shift;
		DependencyObject dependencyObject = hero;
		while (dependencyObject != null && dependencyObject != sv)
		{
			if (dependencyObject is UIElement element)
			{
				System.Windows.Controls.Panel.SetZIndex(element, 100);
			}
			dependencyObject = VisualOrLogicalParent(dependencyObject);
		}
		sv.ScrollChanged += (object s, ScrollChangedEventArgs e) =>
		{
			if (e.OriginalSource == sv)
			{
				double num = 0.0;
				DependencyObject dependencyObject2 = hero;
				while (dependencyObject2 != null && dependencyObject2 != sv.Content)
				{
					if (dependencyObject2 is Visual reference)
					{
						num += VisualTreeHelper.GetOffset(reference).Y;
					}
					dependencyObject2 = VisualTreeHelper.GetParent(dependencyObject2);
				}
				shift.Y = Math.Max(0.0, sv.VerticalOffset - num);
			}
		};
	}

	private static DependencyObject VisualOrLogicalParent(DependencyObject d)
	{
		return LogicalTreeHelper.GetParent(d) ?? VisualTreeHelper.GetParent(d);
	}

	private void RememberClickedButton(object sender, MouseButtonEventArgs e)
	{
		for (DependencyObject dependencyObject = e.OriginalSource as DependencyObject; dependencyObject != null; dependencyObject = ((dependencyObject is Visual) ? VisualTreeHelper.GetParent(dependencyObject) : LogicalTreeHelper.GetParent(dependencyObject)))
		{
			if (dependencyObject is System.Windows.Controls.Button button)
			{
				if (button.Content is string text && !string.IsNullOrWhiteSpace(text))
				{
					_lastClickedText = text.Trim();
				}
				break;
			}
		}
	}

	private void OnHeroBusyChanged(HeroBanner hero, string text, int percent, bool? finished)
	{
		if (Window.GetWindow(hero) == this)
		{
			if (finished.HasValue)
			{
				ActivityEnd(hero, finished, text);
				SetHeroLastAction(hero, (finished.Value ? "✓ " : "✗ ") + text);
			}
			else if (_activities.FirstOrDefault((ActivityEntry a) => a.Key == hero) == null)
			{
				ActivityBegin(hero, text);
			}
			else
			{
				ActivityProgress(hero, percent, text);
			}
		}
	}

	private void ActivityBegin(object key, string title)
	{
		_activities.RemoveAll((ActivityEntry a) => a.Key == key);
		_activities.Add(new ActivityEntry
		{
			Key = key,
			Title = LanguageManager.Translate(title ?? "")
		});
		_activityTimer?.Start();
		RenderActivity();
	}

	private void ActivityProgress(object key, int percent, string stage)
	{
		ActivityEntry activityEntry = _activities.FirstOrDefault((ActivityEntry a) => a.Key == key);
		if (activityEntry != null)
		{
			if (percent >= 0)
			{
				activityEntry.Percent = Math.Min(100, percent);
			}
			if (!string.IsNullOrEmpty(stage))
			{
				activityEntry.Stage = LanguageManager.Translate(stage);
			}
			RenderActivity();
		}
	}

	private void ActivityEnd(object key, bool? ok, string message)
	{
		ActivityEntry activityEntry = _activities.FirstOrDefault((ActivityEntry a) => a.Key == key);
		if (activityEntry == null)
		{
			return;
		}
		_activities.Remove(activityEntry);
		if (ok.HasValue || !((DateTime.UtcNow - _activityDoneUtc).TotalSeconds < 6.0))
		{
			string title = activityEntry.Title;
			string text = ElapsedText(activityEntry.Clock.Elapsed);
			string text2 = (string.IsNullOrWhiteSpace(message) ? title : LanguageManager.Translate(message));
			TxtToolActivity.Text = ((ok == false) ? L("✗ Chưa xong: " + text2 + " · " + text, "✗ Not finished: " + text2 + " · " + text) : L("✓ Xong: " + text2 + " · " + text, "✓ Done: " + text2 + " · " + text));
			if (ok.HasValue)
			{
				_activityDoneUtc = DateTime.UtcNow;
			}
			BarToolActivity.Visibility = Visibility.Collapsed;
			PnlToolActivity.Visibility = Visibility.Visible;
			_activityTimer?.Start();
		}
		RenderActivity();
	}

	private void RenderActivity()
	{
		ActivityEntry activityEntry = _activities.LastOrDefault();
		if (activityEntry == null)
		{
			if (PnlToolActivity.Visibility == Visibility.Visible && (DateTime.UtcNow - _activityDoneUtc).TotalSeconds >= 8.0)
			{
				PnlToolActivity.Visibility = Visibility.Collapsed;
				_activityTimer?.Stop();
			}
			return;
		}
		string title = activityEntry.Title;
		string stage = activityEntry.Stage;
		string value = ElapsedText(activityEntry.Clock.Elapsed);
		string value2 = ((stage.Length > 0 && !string.Equals(stage, title, StringComparison.Ordinal)) ? (" · " + stage) : "");
		bool flag = activityEntry.Percent >= 0;
		int num = Math.Max(0, activityEntry.Percent);
		TxtToolActivity.Text = (flag ? L($"Đang chạy: {title}{value2} · {num}% · {value}", $"Running: {title}{value2} · {num}% · {value}") : L($"Đang chạy: {title}{value2} · {value}", $"Running: {title}{value2} · {value}"));
		TxtToolActivity.ToolTip = TxtToolActivity.Text;
		BarToolActivity.IsIndeterminate = !flag;
		BarToolActivity.Value = num;
		BarToolActivity.Visibility = Visibility.Visible;
		PnlToolActivity.Visibility = Visibility.Visible;
	}

	private void TrackBusy(ref bool flag, bool value, [CallerMemberName] string key = "")
	{
		string title;
		if (flag != value)
		{
			flag = value;
			title = _lastClickedText ?? L("Tác vụ nền", "Background task");
			if (Dispatcher.CheckAccess())
			{
				Apply();
			}
			else
			{
				Dispatcher.BeginInvoke(new Action(Apply));
			}
		}
		void Apply()
		{
			if (value)
			{
				ActivityBegin(key, title);
			}
			else
			{
				ActivityEnd(key, null, null);
			}
		}
	}

	private IDisposable ActivityScope(string title = null)
	{
		object key = new object();
		ActivityBegin(key, title ?? _lastClickedText ?? L("Tác vụ nền", "Background task"));
		return new ActivityEndOnDispose(() =>
		{
			ActivityEnd(key, null, null);
		});
	}

	private static string ElapsedText(TimeSpan t)
	{
		int num = (int)t.TotalMinutes;
		int seconds = t.Seconds;
		if (num <= 0)
		{
			return L($"{seconds} giây", $"{seconds} s");
		}
		return L($"{num} phút {seconds:00} giây", $"{num} min {seconds:00} s");
	}

	private void SetHeroLastAction(HeroBanner hero, string text)
	{
		if (hero != null && !string.IsNullOrWhiteSpace(text))
		{
			string text2 = Regex.Replace(text.Trim(), "\\s*[\\r\\n]+\\s*", " · ");
			string text3 = DateTime.Now.ToString("HH:mm:ss");
			hero.SetLastAction(L("Gần nhất (" + text3 + "): " + text2, "Latest (" + text3 + "): " + text2));
		}
	}

	private void RememberLastAction(string message, string raw = null)
	{
		string text = (message ?? "").Trim();
		string text2 = (raw ?? text).Trim();
		if (text.Length != 0 && !text.EndsWith("...", StringComparison.Ordinal) && !text.EndsWith("…", StringComparison.Ordinal) && !text2.StartsWith("Đang", StringComparison.Ordinal) && !text2.StartsWith("Sẵn sàng", StringComparison.Ordinal) && !text.StartsWith("Sẵn sàng", StringComparison.Ordinal) && !text.StartsWith("Ready", StringComparison.Ordinal))
		{
			FrameworkElement frameworkElement = _pageHeroes.Keys.FirstOrDefault((FrameworkElement p) => p.Visibility == Visibility.Visible);
			if (frameworkElement != null)
			{
				SetHeroLastAction(_pageHeroes[frameworkElement], text);
			}
		}
	}

	private void EnsureAppRestoreLoaded()
	{
		if (_appRestore == null)
		{
			_appRestore = AppRestoreService.Catalog();
			LstAppRestore.ItemsSource = _appRestore;
			CheckAppRestoreAsync();
		}
	}

	private async Task CheckAppRestoreAsync()
	{
		if (_appRestore == null || _appRestoreBusy)
		{
			return;
		}
		foreach (AppRestoreEntry item in _appRestore)
		{
			item.Checked = false;
			item.Message = null;
		}
		TxtAppRestoreStatus.Text = "Đang kiểm tra các ứng dụng gốc của Windows…";
		BtnAppRestoreScan.IsEnabled = false;
		try
		{
			await AppRestoreService.CheckAsync(_appRestore);
		}
		catch (Exception ex)
		{
			TxtAppRestoreStatus.Text = "Không kiểm tra được: " + ex.Message;
			return;
		}
		finally
		{
			BtnAppRestoreScan.IsEnabled = true;
		}
		UpdateAppRestoreSummary();
	}

	private void UpdateAppRestoreSummary()
	{
		if (_appRestore.Any((AppRestoreEntry a) => !a.Checked))
		{
			TxtAppRestoreStatus.Text = L("Không kiểm tra được danh sách ứng dụng của Windows (PowerShell lỗi hoặc quá thời gian). Bấm \"Kiểm tra lại\" để thử lần nữa.", "Could not check the Windows app list (PowerShell failed or timed out). Click \"Check again\" to retry.");
			BtnAppRestoreAll.IsEnabled = false;
			return;
		}
		int num = Enumerable.Count(_appRestore, (AppRestoreEntry a) => a.Checked && !a.Installed);
		TxtAppRestoreStatus.Text = ((num == 0) ? $"Tuyệt vời — đủ cả {_appRestore.Count} ứng dụng gốc của Windows, không thiếu app nào." : $"Thiếu {num} ứng dụng gốc. Bấm \"Cài lại\" từng app hoặc \"Cài lại tất cả app thiếu\" — ưu tiên khôi phục từ gói sẵn có trên máy, không có mới tải từ Microsoft Store.");
		BtnAppRestoreAll.IsEnabled = num > 0 && !_appRestoreBusy;
		TxtAppRestoreTabTitle.Text = ((num > 0) ? $"3. Cài lại app Windows lỡ xóa ({num})" : "3. Cài lại app Windows lỡ xóa");
	}

	private IProgress<string> AppRestoreLog()
	{
		PnlBloatwareLog.Visibility = Visibility.Visible;
		return new Progress<string>((string line) =>
		{
			TxtBloatwareLog.Text += $"[{DateTime.Now:HH:mm:ss}] {line}\n";
		});
	}

	private async void AppRestoreScan_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			if (_appRestore == null)
			{
				EnsureAppRestoreLoaded();
				return;
			}
			using (ActivityScope())
			{
				await CheckAppRestoreAsync();
			}
		}
		catch (Exception ex)
		{
			Diag.Log("AppRestore", "Error", "Quét ứng dụng lỗi: " + Diag.Reason(ex), ex);
			Status("Lỗi quét ứng dụng: " + ex.Message);
		}
	}

	private async void AppRestoreOne_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			if ((sender as FrameworkElement)?.Tag is AppRestoreEntry { CanAct: not false } appRestoreEntry)
			{
				if (!ElevationService.RequireAdmin())
				{
					Status("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
					return;
				}
				await RestoreAppsAsync(new AppRestoreEntry[1] { appRestoreEntry });
			}
		}
		catch (Exception ex)
		{
			Diag.Log("AppRestore", "Error", "Khôi phục ứng dụng lỗi: " + Diag.Reason(ex), ex);
			Status("Lỗi khôi phục: " + ex.Message);
		}
	}

	private async void AppRestoreAll_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			if (_appRestore == null)
			{
				return;
			}
			List<AppRestoreEntry> list = _appRestore.Where((AppRestoreEntry a) => a.CanAct).ToList();
			if (list.Count != 0)
			{
				if (!ElevationService.RequireAdmin())
				{
					Status("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
				}
				else
				{
					await RestoreAppsAsync(list);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("AppRestore", "Error", "Khôi phục toàn bộ ứng dụng lỗi: " + Diag.Reason(ex), ex);
			Status("Lỗi khôi phục: " + ex.Message);
		}
	}

	private async Task RestoreAppsAsync(IList<AppRestoreEntry> items)
	{
		if (_appRestoreBusy)
		{
			return;
		}
		_appRestoreBusy = true;
		BtnAppRestoreAll.IsEnabled = false;
		IProgress<string> log = AppRestoreLog();
		List<(AppRestoreEntry It, AppRestoreStep Step)> steps = new List<(AppRestoreEntry, AppRestoreStep)>();
		bool checkOk = false;
		try
		{
			foreach (AppRestoreEntry item2 in items)
			{
				TxtAppRestoreStatus.Text = L("Đang cài lại " + item2.Name + "…", "Reinstalling " + item2.Name + "…");
				List<(AppRestoreEntry It, AppRestoreStep Step)> list = steps;
				AppRestoreEntry item = item2;
				list.Add((item, await AppRestoreService.RestoreAsync(item2, log)));
			}
			await Task.Delay(1500);
			checkOk = await AppRestoreService.CheckAsync(_appRestore);
		}
		finally
		{
			_appRestoreBusy = false;
			UpdateAppRestoreSummary();
		}
		(int, int, int, int, int) tuple = AppRestoreLogic.Tally(checkOk, steps.Select(((AppRestoreEntry It, AppRestoreStep Step) s) => (Step: s.Step, Installed: s.It.Installed)));
		int count = items.Count;
		string text = L($"Đã cài lại {tuple.Item1}/{count} ứng dụng", $"Reinstalled {tuple.Item1}/{count} apps");
		if (tuple.Item2 > 0)
		{
			text += L($" · {tuple.Item2} đã gửi yêu cầu, chưa thấy cài (kiểm tra lại sau ít phút)", $" · {tuple.Item2} requested, not installed yet (check again in a few minutes)");
		}
		if (tuple.Item3 > 0)
		{
			text += L($" · {tuple.Item3} đã mở Microsoft Store — bấm Tải", $" · {tuple.Item3} opened in Microsoft Store — click Get");
		}
		if (tuple.Item4 > 0)
		{
			text += L($" · {tuple.Item4} không mở được Microsoft Store", $" · {tuple.Item4} could not open Microsoft Store");
		}
		if (tuple.Item5 > 0)
		{
			text += L($" · {tuple.Item5} chưa xác minh (không đọc được danh sách app)", $" · {tuple.Item5} not verified (could not read the app list)");
		}
		Status(text);
	}

	private static string BlKind(BlVolume v)
	{
		if (v.VolumeType != 0)
		{
			if (v.VolumeType != 2)
			{
				return L("Ổ dữ liệu", "Data drive");
			}
			return L("USB / ổ rời", "USB / removable");
		}
		return L("Ổ Windows", "Windows drive");
	}

	private static string BlStateText(BlVolume v, out Color c)
	{
		string text = ((v.Percent >= 0.0) ? $" {v.Percent:0}%" : "");
		switch (BitLockerLogic.StateOf(v))
		{
		case BitLockerLogic.DriveState.Off:
			c = Color.FromRgb(22, 163, 74);
			return L("Đã tắt (không mã hóa)", "Off (not encrypted)");
		case BitLockerLogic.DriveState.Encrypted:
			c = Color.FromRgb(217, 119, 6);
			if (v.Protection != 0)
			{
				return L("Đang BẬT (đã mã hóa)", "ON (encrypted)");
			}
			return L("Đã mã hóa — bảo vệ đang tạm dừng", "Encrypted — protection suspended");
		case BitLockerLogic.DriveState.Encrypting:
			c = Color.FromRgb(217, 119, 6);
			return L("Đang mã hóa…" + text, "Encrypting…" + text);
		case BitLockerLogic.DriveState.Decrypting:
			c = Color.FromRgb(2, 132, 199);
			return L("Đang giải mã… còn" + text, "Decrypting… " + text + " left");
		case BitLockerLogic.DriveState.EncryptPaused:
			c = Color.FromRgb(217, 119, 6);
			return L("Mã hóa tạm dừng" + text, "Encryption paused" + text);
		case BitLockerLogic.DriveState.DecryptPaused:
			c = Color.FromRgb(217, 119, 6);
			return L("Giải mã tạm dừng — còn" + text, "Decryption paused — " + text + " left");
		case BitLockerLogic.DriveState.Locked:
			c = Color.FromRgb(220, 38, 38);
			return L("\ud83d\udd12 ĐANG KHÓA — cần mã 48 số", "\ud83d\udd12 LOCKED — needs the 48-digit key");
		default:
			c = Color.FromRgb(100, 116, 139);
			return L("Không đọc được", "Unknown");
		}
	}

	private async void BitLockerRefresh_Click(object sender, RoutedEventArgs e)
	{
		using (ActivityScope())
		{
			await RefreshBitLockerPageAsync();
		}
	}

	private async Task<bool> RefreshBitLockerPageAsync()
	{
		FillBitLockerBlockChecks();
		bool flag = ElevationService.RequireAdmin();
		ShowAdminNotice(PnlBitLockerAdmin, TxtBitLockerAdminTitle, TxtBitLockerAdminBody, BtnBitLockerElevate, !flag, L("Cần quyền Admin để đọc trạng thái BitLocker", "Administrator rights are required to read BitLocker status"), L("CA05 đang chạy không có quyền Admin nên Windows không cho đọc trạng thái mã hóa của các ổ — bảng bên dưới sẽ trống. Bấm nút bên cạnh để mở lại CA05 với quyền Admin.", "CA05 is not running as Administrator, so Windows does not allow reading the drives' encryption status — the table below stays empty. Click the button to reopen CA05 as Administrator."));
		if (!flag)
		{
			HeroBitLocker.Kind = HeroKind.Partial;
			HeroBitLocker.LiveText = L("CẦN QUYỀN ADMIN", "ADMIN RIGHTS REQUIRED");
			HeroBitLocker.StatusLine = L("Cần quyền Admin để đọc trạng thái BitLocker — bấm “Khởi động lại với quyền Admin” ngay bên dưới.", "Administrator rights are required to read BitLocker status — click “Restart as Administrator” just below.");
			if (TxtBitLockerEmpty != null)
			{
				TxtBitLockerEmpty.Visibility = Visibility.Visible;
			}
			return false;
		}
		try
		{
			_blVolumes = await BitLockerService.ScanAsync();
		}
		catch (Exception ex)
		{
			_blVolumes = new List<BlVolume>();
			HeroBitLocker.Kind = HeroKind.Partial;
			HeroBitLocker.LiveText = L("KHÔNG ĐỌC ĐƯỢC BITLOCKER", "CANNOT READ BITLOCKER");
			HeroBitLocker.StatusLine = L("Windows này không có BitLocker (bản Home chỉ có Device Encryption) hoặc dịch vụ bị tắt: ", "This Windows has no BitLocker (Home only has Device Encryption) or the service is off: ") + Diag.Reason(ex);
			LstBitLockerDrives.ItemsSource = null;
			TxtBitLockerEmpty.Visibility = Visibility.Visible;
			return false;
		}
		string keep = (LstBitLockerDrives.SelectedItem as BlRow)?.Drive;
		List<BlRow> list = _blVolumes.Where((BlVolume v) => v.Drive.Length > 0 || !BitLockerLogic.IsFullyOff(v)).Select((BlVolume v) =>
		{
			string state = BlStateText(v, out var c);
			SolidColorBrush solidColorBrush = new SolidColorBrush(c);
			solidColorBrush.Freeze();
			return new BlRow
			{
				Drive = ((v.Drive.Length == 0) ? L("(không có ký tự ổ)", "(no drive letter)") : (v.Drive + ((v.Label.Length > 0) ? ("  " + v.Label) : "") + ((v.SizeGb >= 1.0) ? $"  · {v.SizeGb:0} GB" : ((v.SizeGb > 0.0) ? $"  · {v.SizeGb * 1000.0:0} MB" : "")))),
				Kind = BlKind(v),
				State = state,
				StateBrush = solidColorBrush,
				V = v,
				KeyText = ((v.Lock == 1) ? "—" : ((v.RecoveryKeys.Count > 0) ? L("✓ Có", "✓ Yes") : L("Không", "None")))
			};
		}).ToList();
		LstBitLockerDrives.ItemsSource = list;
		LstBitLockerDrives.SelectedItem = list.FirstOrDefault((BlRow r) => r.Drive == keep) ?? list.FirstOrDefault((BlRow r) => r.V.Lock == 1) ?? list.FirstOrDefault();
		TxtBitLockerEmpty.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		int num = Enumerable.Count(_blVolumes, (BlVolume v) => !BitLockerLogic.IsFullyOff(v));
		int num2 = Enumerable.Count(_blVolumes, (BlVolume v) => v.Lock == 1);
		int num3 = Enumerable.Count(_blVolumes, (BlVolume v) => BitLockerLogic.StateOf(v) == BitLockerLogic.DriveState.Decrypting);
		if (!_blBusy)
		{
			HeroBitLocker.Kind = ((num == 0) ? HeroKind.Locked : HeroKind.Partial);
			HeroBitLocker.LiveText = L($"{_blVolumes.Count} Ổ · {num} CÒN BITLOCKER · {num2} ĐANG KHÓA", $"{_blVolumes.Count} DRIVES · {num} WITH BITLOCKER · {num2} LOCKED");
			HeroBanner heroBitLocker = HeroBitLocker;
			string statusLine;
			if (num != 0)
			{
				statusLine = ((num3 == num) ? L($"Đang giải mã {num3} ổ — Windows chạy nền, cứ dùng máy bình thường (nên cắm sạc).", $"Decrypting {num3} drives in the background — keep using the PC (plug in the charger).") : L($"{num} ổ còn BitLocker{((num2 > 0) ? $", {num2} ổ ĐANG KHÓA" : "")} — bấm TẮT HẾT BITLOCKER.", $"{num} drives still have BitLocker{((num2 > 0) ? $", {num2} LOCKED" : "")} — click TURN OFF ALL BITLOCKER."));
			}
			else
			{
				statusLine = L("✓ Không ổ nào còn BitLocker. Bấm TẮT HẾT BITLOCKER để chặn luôn Windows tự mã hóa lại.", "✓ No drive has BitLocker. Click TURN OFF ALL BITLOCKER to also stop Windows re-encrypting.");
			}
			heroBitLocker.StatusLine = statusLine;
		}
		return true;
	}

	private void ShowAdminNotice(Border panel, TextBlock title, TextBlock body, System.Windows.Controls.Button btn, bool show, string titleText, string bodyText)
	{
		if (panel == null)
		{
			return;
		}
		panel.Visibility = ((!show) ? Visibility.Collapsed : Visibility.Visible);
		if (show)
		{
			if (title != null)
			{
				title.Text = titleText;
			}
			if (body != null)
			{
				body.Text = bodyText;
			}
			if (btn != null)
			{
				btn.Content = L("Khởi động lại với quyền Admin", "Restart as Administrator");
				btn.ToolTip = L("Mở lại CA05 với quyền Quản trị (Windows sẽ hỏi UAC), rồi đóng cửa sổ hiện tại.", "Reopen CA05 with Administrator rights (Windows shows a UAC prompt), then close the current window.");
			}
		}
	}

	private void ToolsRestartElevated_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			if (ElevationService.RestartElevated())
			{
				try
				{
					System.Windows.Application.Current.Shutdown();
					return;
				}
				catch (Exception)
				{
					return;
				}
			}
			Status(L("Chưa mở được CA05 với quyền Admin (UAC bị từ chối hoặc lỗi) — vẫn chạy quyền thường.", "Could not reopen CA05 as Administrator (UAC was declined or failed) — still running without admin rights."));
		}
		catch (Exception ex2)
		{
			Diag.Silent("Tools.ElevationRestart", ex2);
		}
	}

	private void FillBitLockerBlockChecks()
	{
		if (PnlBitLockerBlocks == null)
		{
			return;
		}
		if (PnlBitLockerBlocks.Children.Count == 0)
		{
			BitLockerService.Block[] allBlocks = BitLockerService.AllBlocks;
			foreach (BitLockerService.Block block in allBlocks)
			{
				TextBlock tb = new TextBlock
				{
					Text = BitLockerService.BlockLabel(block),
					TextWrapping = TextWrapping.Wrap
				};
				System.Windows.Controls.CheckBox element = new System.Windows.Controls.CheckBox
				{
					Content = tb,
					Tag = block,
					Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
					VerticalContentAlignment = VerticalAlignment.Top
				};
				PnlBitLockerBlocks.SizeChanged += (object s, SizeChangedEventArgs e) =>
				{
					tb.MaxWidth = Math.Max(80.0, e.NewSize.Width - 26.0);
				};
				PnlBitLockerBlocks.Children.Add(element);
			}
		}
		foreach (System.Windows.Controls.CheckBox item in PnlBitLockerBlocks.Children.OfType<System.Windows.Controls.CheckBox>())
		{
			BitLockerService.Block b = (BitLockerService.Block)item.Tag;
			item.IsEnabled = BitLockerService.IsApplicable(b);
			item.IsChecked = BitLockerService.IsBlocked(b);
		}
	}

	private bool BitLockerBusyNotice()
	{
		if (!_blBusy && !_bitlockerBusy)
		{
			return false;
		}
		BitLockerLog(L("CA05 đang xử lý / theo dõi BitLocker — đợi xong bước hiện tại (tiến độ ở banner trên cùng).", "CA05 is already working on / tracking BitLocker — wait for the current step (progress in the top banner)."));
		return true;
	}

	private void BitLockerLog(string text)
	{
		text = LanguageManager.Translate(text ?? "");
		PnlBitLockerLog.Visibility = Visibility.Visible;
		TxtBitLockerLog.Text = text;
		string text2 = text.Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
		if (text2.Length > 0)
		{
			Status(text2);
		}
	}

	private async Task<Tuple<bool, string>> AskAndUnlockAsync(string drive)
	{
		Tuple<bool, string, bool> tuple;
		while (true)
		{
			InputField inputField = new InputField
			{
				Label = L("Mã khôi phục 48 số (hoặc mật khẩu BitLocker) của ổ " + drive, "48-digit recovery key (or BitLocker password) for " + drive),
				Placeholder = "123456-123456-123456-123456-123456-123456-123456-123456"
			};
			if (!AskInputs(L("Mở khóa ổ " + drive, "Unlock " + drive), L("Lấy mã ở account.microsoft.com/devices/recoverykey (đăng nhập tài khoản Microsoft của chủ máy), hoặc file / giấy đã lưu khi bật BitLocker. Gõ có dấu gạch hay dấu cách đều được.", "Get it from account.microsoft.com/devices/recoverykey (owner's Microsoft account) or the file / printout saved when BitLocker was turned on. Dashes or spaces both work."), L("Mở khóa", "Unlock"), inputField) || string.IsNullOrWhiteSpace(inputField.Value))
			{
				return Tuple.Create(item1: false, L("• " + drive + ": bỏ qua (chưa nhập mã)", "• " + drive + ": skipped (no key entered)"));
			}
			if (new string(inputField.Value.Where(char.IsDigit).ToArray()).Length == 48 && BitLockerLogic.NormalizeRecoveryKey(inputField.Value) == null)
			{
				ShowFluentAlert(this, L("Mã 48 số không hợp lệ", "Invalid 48-digit key"), drive, L("Mỗi nhóm 6 số của mã khôi phục BitLocker phải chia hết cho 11 — có nhóm gõ sai. Kiểm tra lại từng nhóm.", "Each 6-digit group of a BitLocker recovery key is divisible by 11 — one group is mistyped. Check each group."));
				continue;
			}
			tuple = await BitLockerService.UnlockAsync(drive, inputField.Value);
			if (tuple.Item1 || !tuple.Item3)
			{
				break;
			}
			ShowFluentAlert(this, L("Không mở khóa được", "Could not unlock"), drive, tuple.Item2);
		}
		return Tuple.Create(tuple.Item1, tuple.Item2);
	}

	private async void BitLockerTurnOffAll_Click(object sender, RoutedEventArgs e)
	{
		if (!NewPcBlocks())
		{
			await BitLockerTurnOffAllAsync();
		}
	}

	internal async Task BitLockerTurnOffAllAsync()
	{
		if (!ElevationService.RequireAdmin())
		{
			BitLockerLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (BitLockerBusyNotice() || !(await RefreshBitLockerPageAsync()))
			{
				return;
			}
			List<BitLockerLogic.Step> plan = BitLockerLogic.PlanTurnOffAll(_blVolumes);
			List<string> list = (from step in plan
				where step.Kind == BitLockerLogic.StepKind.Decrypt || step.Kind == BitLockerLogic.StepKind.ResumeDecrypt
				select step.Drive).Distinct().ToList();
			List<string> list2 = (from step in plan
				where step.Kind == BitLockerLogic.StepKind.NeedUnlock
				select step.Drive).ToList();
			int num = Enumerable.Count(_blVolumes, (BlVolume v) => v != null && string.IsNullOrEmpty(v.Drive) && BitLockerLogic.StateOf(v) != BitLockerLogic.DriveState.Off);
			string text = ((plan.Count == 0) ? L("Không ổ nào còn BitLocker.\n\n", "No drive has BitLocker.\n\n") : (L("CA05 sẽ làm theo thứ tự:\n", "CA05 will, in order:\n") + ((list2.Count > 0) ? L("• Mở khóa " + string.Join(" ", list2) + " (hỏi mã 48 số)\n", "• Unlock " + string.Join(" ", list2) + " (asks for the 48-digit key)\n") : "") + ((list.Count > 0) ? L("• Giải mã hoàn toàn: " + string.Join(" ", list) + " (ổ dữ liệu / USB trước, ổ Windows sau cùng)\n", "• Fully decrypt: " + string.Join(" ", list) + " (data / USB drives first, Windows drive last)\n") : "") + "\n")) + L("• Chặn Windows tự mã hóa lại, chặn BitLocker cho USB, ẩn “Bật BitLocker” khỏi menu chuột phải và Control Panel\n• Giải mã xong thì tắt luôn dịch vụ BitLocker\n\n⚠ Giải mã chạy nền vài phút tới vài giờ tùy dung lượng — CẮM SẠC, không tắt nguồn đột ngột. Dữ liệu không mất.", "• Stop Windows re-encrypting, block BitLocker on USB drives, hide “Turn on BitLocker” from the right-click menu and Control Panel\n• Disable the BitLocker service once decryption finishes\n\n⚠ Decryption runs in the background for minutes to hours depending on size — KEEP IT PLUGGED IN, don't cut the power. No data is lost.");
			foreach (BlVolume item in BitLockerLogic.UserProtected(_blVolumes))
			{
				(string, string)? tuple = BitLockerProtectors.TurnOffGuard(item.Drive, item.Protectors);
				if (tuple.HasValue)
				{
					(string, string) valueOrDefault = tuple.GetValueOrDefault();
					text = text + "\n\n⚠ " + L(valueOrDefault.Item1, valueOrDefault.Item2);
				}
			}
			if (num > 0)
			{
				text += L($"\n\n⚠ {num} ổ còn BitLocker nhưng KHÔNG có ký tự ổ — CA05 KHÔNG tắt được các ổ này. Hãy gán ký tự (Disk Management) rồi chạy lại, hoặc tắt bằng Quản lý BitLocker.", $"\n\n⚠ {num} drive(s) still have BitLocker but have NO drive letter — CA05 cannot turn these off. Assign a letter (Disk Management) and retry, or use Manage BitLocker.");
			}
			if (!ShowFluentConfirm(this, L("Tắt hết BitLocker?", "Turn off all BitLocker?"), L($"{_blVolumes.Count} ổ đã dò", $"{_blVolumes.Count} drives scanned"), text, L("Tắt hết BitLocker", "Turn off all"), isDanger: true) || (list.Any((string dr) => _blVolumes.Any((BlVolume v) => v != null && v.VolumeType == 0 && string.Equals(v.Drive, dr, StringComparison.OrdinalIgnoreCase))) && !ShowFluentConfirm(this, L("Đã lưu mã khôi phục 48 số?", "Saved the 48-digit recovery key?"), L("Bắt buộc trước khi tắt BitLocker ổ Windows", "Required before turning off Windows BitLocker"), L("Để tắt BitLocker ổ Windows, CA05 phải GỠ khóa tự mở TRƯỚC khi giải mã. Nếu giải mã bị gián đoạn (mất điện / lỗi), ổ sẽ cần MÃ KHÔI PHỤC 48 SỐ để mở lại — không có mã = mất toàn bộ dữ liệu.\n\nHãy chắc chắn bạn ĐÃ LƯU mã 48 số của ổ Windows (nút “Lưu mã 48 số” ở trang này) ra nơi an toàn.\n\nXác nhận đã lưu mã và muốn tiếp tục?", "To turn off Windows BitLocker, CA05 must REMOVE auto-unlock BEFORE decrypting. If decryption is interrupted (power loss / error), the drive will need the 48-DIGIT RECOVERY KEY to unlock — no key = total data loss.\n\nMake sure you have SAVED the Windows drive's 48-digit key (the “Save 48-digit key” button on this page) somewhere safe.\n\nConfirm you saved the key and want to continue?"), L("Đã lưu, tiếp tục", "Saved, continue"), isDanger: true)))
			{
				return;
			}
			_blBusy = true;
			HeroBitLocker.ShowProgress = true;
			HeroBitLocker.BeginBusy(L("Đang tắt hết BitLocker…", "Turning off all BitLocker…"), L("Chuẩn bị…", "Preparing…"));
			StringBuilder sb = new StringBuilder(L("=== TẮT HẾT BITLOCKER ===\n", "=== TURN OFF ALL BITLOCKER ===\n"));
			HashSet<string> skipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			bool started = false;
			try
			{
				int i = 0;
				foreach (BitLockerLogic.Step s in plan)
				{
					i++;
					HeroBitLocker.UpdateStage(5 + 40 * i / Math.Max(1, plan.Count), L($"Bước {i}/{plan.Count}: {s.Drive}", $"Step {i}/{plan.Count}: {s.Drive}"));
					if (skipped.Contains(s.Drive))
					{
						continue;
					}
					Tuple<bool, string> tuple2 = null;
					switch (s.Kind)
					{
					case BitLockerLogic.StepKind.NeedUnlock:
						tuple2 = await AskAndUnlockAsync(s.Drive);
						if (!tuple2.Item1)
						{
							skipped.Add(s.Drive);
						}
						break;
					case BitLockerLogic.StepKind.ClearAutoUnlock:
						tuple2 = await BitLockerService.ClearAutoUnlockAsync(s.Drive);
						break;
					case BitLockerLogic.StepKind.Decrypt:
						tuple2 = await BitLockerService.DecryptAsync(s.Drive);
						started |= tuple2.Item1;
						break;
					case BitLockerLogic.StepKind.ResumeDecrypt:
						tuple2 = await BitLockerService.ResumeConversionAsync(s.Drive);
						started |= tuple2.Item1;
						break;
					case BitLockerLogic.StepKind.AlreadyDecrypting:
						tuple2 = Tuple.Create(item1: true, L("• " + s.Drive + ": đang giải mã sẵn — để chạy tiếp", "• " + s.Drive + ": already decrypting — left running"));
						started = true;
						break;
					}
					if (tuple2 != null)
					{
						sb.AppendLine(tuple2.Item2);
					}
					BitLockerLog(sb.ToString());
				}
				HeroBitLocker.UpdateStage(48, L("Chặn Windows tự bật lại BitLocker…", "Stopping Windows from re-enabling BitLocker…"));
				bool flag = _blVolumes.Any((BlVolume v) => v.VolumeType == 2 && !BitLockerLogic.IsFullyOff(v));
				foreach (BitLockerService.Block item2 in BitLockerService.AllBlocks.Where((BitLockerService.Block b) => b != BitLockerService.Block.Service))
				{
					if ((item2 == BitLockerService.Block.RemovableDrives) & flag)
					{
						sb.AppendLine(L("• Chưa chặn BitLocker cho USB: còn USB đang mã hóa / giải mã — bấm lại TẮT HẾT BITLOCKER khi USB đã giải mã xong.", "• USB BitLocker block not applied yet: a USB drive is still encrypted / decrypting — click TURN OFF ALL BITLOCKER again once it is decrypted."));
					}
					else
					{
						sb.AppendLine(BitLockerService.SetBlock(item2, on: true).Item2);
					}
				}
				if (await RefreshBitLockerPageAsync() && _blVolumes.All(BitLockerLogic.IsFullyOff))
				{
					sb.AppendLine(BitLockerService.SetBlock(BitLockerService.Block.Service, on: true).Item2);
				}
				else
				{
					_blServicePending = true;
					sb.AppendLine(L("• Dịch vụ BitLocker sẽ tự tắt khi mọi ổ giải mã xong (cần để CA05 mở, hoặc bấm lại nút này sau).", "• The BitLocker service is disabled automatically once every drive finishes decrypting (keep CA05 open, or click this button again later)."));
				}
				if (skipped.Count > 0)
				{
					sb.AppendLine(L("\n⚠ Còn khóa: " + string.Join(" ", skipped) + " — có mã 48 số thì bấm lại TẮT HẾT BITLOCKER.", "\n⚠ Still locked: " + string.Join(" ", skipped) + " — click TURN OFF ALL BITLOCKER again once you have the 48-digit key."));
				}
				BitLockerLog(sb.ToString());
			}
			catch (Exception ex)
			{
				sb.AppendLine("✗ " + Diag.Reason(ex));
				BitLockerLog(sb.ToString());
			}
			FillBitLockerBlockChecks();
			if (!started || _blVolumes.All(BitLockerLogic.IsFullyOff))
			{
				await HeroBitLocker.EndBusyAsync(_blVolumes.All(BitLockerLogic.IsFullyOff), L("Đã tắt hết BitLocker", "All BitLocker turned off"));
				_blBusy = false;
				await RefreshBitLockerPageAsync();
			}
			else
			{
				StartBitLockerOffTracking();
			}
		}
	}

	private void StartBitLockerOffTracking()
	{
		_blOffTimer?.Stop();
		_blOffTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(5L)
		};
		if (!_blCloseHooked)
		{
			_blCloseHooked = true;
			Closed += (object? s, EventArgs e) =>
			{
				_blOffTimer?.Stop();
			};
		}
		bool ticking = false;
		int fails = 0;
		_blOffTimer.Tick += async (object? s, EventArgs e) =>
		{
			if (ticking)
			{
				return;
			}
			ticking = true;
			try
			{
				if (!(await RefreshBitLockerPageAsync()))
				{
					if (++fails >= 3)
					{
						_blOffTimer?.Stop();
						await HeroBitLocker.EndBusyAsync(success: false, "");
						_blBusy = false;
						BitLockerLog(L("✗ Mất kết nối WMI BitLocker — đã dừng theo dõi. Giải mã vẫn chạy nền trong Windows; bấm ↻ Quét lại để xem.", "✗ Lost the BitLocker WMI connection — tracking stopped. Decryption keeps running in Windows; click ↻ Rescan to check."));
					}
				}
				else
				{
					fails = 0;
					int num = BitLockerLogic.OffProgressPercent(_blVolumes);
					List<string> list = (from v in _blVolumes
						where !BitLockerLogic.IsFullyOff(v)
						select v.Drive + ((v.Percent >= 0.0) ? $" {100.0 - v.Percent:0}%" : "")).ToList();
					HeroBitLocker.UpdateStage(50 + num / 2, (list.Count == 0) ? L("Giải mã xong", "Decryption finished") : L("Đang giải mã: " + string.Join(" · ", list) + " — cứ dùng máy bình thường, nên cắm sạc", "Decrypting: " + string.Join(" · ", list) + " — keep using the PC, plug in the charger"));
					if (!_blVolumes.Any((BlVolume v) => BitLockerLogic.StateOf(v) == BitLockerLogic.DriveState.Decrypting))
					{
						_blOffTimer?.Stop();
						bool flag = _blVolumes.All(BitLockerLogic.IsFullyOff);
						if (flag && _blServicePending)
						{
							_blServicePending = false;
							BitLockerLog(TxtBitLockerLog.Text + "\n" + BitLockerService.SetBlock(BitLockerService.Block.Service, on: true).Item2);
						}
						else if (!flag)
						{
							BitLockerLog(TxtBitLockerLog.Text + "\n" + L("⚠ Còn ổ chưa giải mã xong (tạm dừng / đang khóa / bị ngắt) — bấm lại TẮT HẾT BITLOCKER để làm tiếp.", "⚠ A drive is not fully decrypted (paused / locked / interrupted) — click TURN OFF ALL BITLOCKER again to continue."));
						}
						await HeroBitLocker.EndBusyAsync(flag, L("Mọi ổ đã giải mã xong — BitLocker đã tắt hết", "Every drive is decrypted — BitLocker is fully off"));
						_blBusy = false;
						FillBitLockerBlockChecks();
						await RefreshBitLockerPageAsync();
					}
				}
			}
			finally
			{
				ticking = false;
			}
		};
		_blOffTimer.Start();
	}

	private async void BitLockerTurnOnAll_Click(object sender, RoutedEventArgs e)
	{
		if (NewPcBlocks())
		{
			return;
		}
		if (!ElevationService.RequireAdmin())
		{
			BitLockerLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		bool flag = _blOffTimer?.IsEnabled ?? false;
		if ((!flag && BitLockerBusyNotice()) || !ShowFluentConfirm(this, L("Bật lại BitLocker như mặc định?", "Restore BitLocker to default?"), L("Trả BitLocker về mặc định của Windows", "Back to the Windows default"), L("CA05 gỡ mọi chặn đã đặt (giống file Enable-BitLocker.reg): bật lại dịch vụ BitLocker, cho Windows tự mã hóa thiết bị, cho BitLocker trên USB, hiện lại BitLocker trong menu chuột phải và Control Panel.\n\nỔ đĩa CHƯA bị mã hóa ngay — muốn mã hóa ổ C: thì bấm “Bật BitLocker (mã hóa ổ C:)” ở dưới sau khi đã lưu mã 48 số.", "CA05 removes every block it set (like Enable-BitLocker.reg): re-enables the BitLocker service, lets Windows auto-encrypt, allows BitLocker on USB drives, shows BitLocker in the right-click menu and Control Panel again.\n\nDrives are NOT encrypted yet — to encrypt C:, click “Turn on BitLocker (encrypt C:)” below after saving the 48-digit key."), L("Bật lại BitLocker", "Restore BitLocker")))
		{
			return;
		}
		_blOffTimer?.Stop();
		_blServicePending = false;
		using (ActivityScope())
		{
			if (flag)
			{
				await HeroBitLocker.EndBusyAsync(success: false, "");
				_blBusy = false;
			}
			StringBuilder stringBuilder = new StringBuilder(L("=== BẬT LẠI BITLOCKER (MẶC ĐỊNH WINDOWS) ===\n", "=== RESTORE BITLOCKER (WINDOWS DEFAULT) ===\n"));
			BitLockerService.Block[] allBlocks = BitLockerService.AllBlocks;
			foreach (BitLockerService.Block b in allBlocks)
			{
				stringBuilder.AppendLine(BitLockerService.SetBlock(b, on: false).Item2);
			}
			BitLockerLog(stringBuilder.ToString());
			FillBitLockerBlockChecks();
			await RefreshBitLockerPageAsync();
			await LoadBitLockerStateAsync();
		}
	}

	private BlVolume SelectedBlVolume()
	{
		return (LstBitLockerDrives.SelectedItem as BlRow)?.V;
	}

	private async void BitLockerUnlockSelected_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			BitLockerLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		BlVolume blVolume = SelectedBlVolume();
		if (blVolume == null)
		{
			BitLockerLog(L("Chọn 1 ổ trong bảng trước.", "Select a drive in the table first."));
			return;
		}
		if (blVolume.Lock != 1 || blVolume.Drive.Length == 0)
		{
			BitLockerLog(L("Ổ " + blVolume.Drive + " không bị khóa.", "Drive " + blVolume.Drive + " is not locked."));
			return;
		}
		using (ActivityScope())
		{
			BitLockerLog((await AskAndUnlockAsync(blVolume.Drive)).Item2);
			await RefreshBitLockerPageAsync();
		}
	}

	private async void BitLockerOffSelected_Click(object sender, RoutedEventArgs e)
	{
		if (NewPcBlocks())
		{
			return;
		}
		if (!ElevationService.RequireAdmin())
		{
			BitLockerLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (BitLockerBusyNotice())
			{
				return;
			}
			BlVolume v = SelectedBlVolume();
			if (v == null)
			{
				BitLockerLog(L("Chọn 1 ổ trong bảng trước.", "Select a drive in the table first."));
				return;
			}
			if (v.Drive.Length == 0)
			{
				BitLockerLog(L("Phân vùng không có ký tự ổ: dùng TẮT HẾT BITLOCKER hoặc gán ký tự ổ trong Disk Management.", "Partition without a drive letter: use TURN OFF ALL BITLOCKER or assign a letter in Disk Management."));
				return;
			}
			if (BitLockerLogic.IsFullyOff(v))
			{
				BitLockerLog(L("Ổ " + v.Drive + " đã tắt BitLocker.", "BitLocker is already off on " + v.Drive + "."));
				return;
			}
			(string, string)? tuple = BitLockerProtectors.TurnOffGuard(v.Drive, v.Protectors);
			if (tuple.HasValue)
			{
				(string, string) valueOrDefault = tuple.GetValueOrDefault();
				string text = L(valueOrDefault.Item1, valueOrDefault.Item2);
				BitLockerLog("⚠ " + text);
				ShowFluentAlert(this, L("Không tắt BitLocker", "BitLocker left on"), "BitLocker", text);
			}
			else
			{
				if (!ShowFluentConfirm(this, L("Tắt BitLocker ổ " + v.Drive + "?", "Turn off BitLocker on " + v.Drive + "?"), BlKind(v), L("Giải mã hoàn toàn ổ này (chạy nền, cắm sạc). Dữ liệu không mất.", "Fully decrypts this drive (in the background, keep it plugged in). No data is lost."), L("Tắt BitLocker", "Turn off"), isDanger: true))
				{
					return;
				}
				_blBusy = true;
				StringBuilder sb = new StringBuilder();
				Tuple<bool, string> r;
				try
				{
					string drive = v.Drive;
					if (v.Lock == 1)
					{
						Tuple<bool, string> tuple2 = await AskAndUnlockAsync(drive);
						sb.AppendLine(tuple2.Item2);
						if (!tuple2.Item1)
						{
							BitLockerLog(sb.ToString());
							return;
						}
						await RefreshBitLockerPageAsync();
						v = _blVolumes.FirstOrDefault((BlVolume o) => string.Equals(o.Drive, drive, StringComparison.OrdinalIgnoreCase)) ?? v;
					}
					if (v.VolumeType == 0)
					{
						StringBuilder stringBuilder = sb;
						stringBuilder.AppendLine((await BitLockerService.ClearAutoUnlockAsync(drive)).Item2);
					}
					BitLockerLogic.DriveState driveState = BitLockerLogic.StateOf(v);
					Tuple<bool, string> tuple3;
					if (driveState == BitLockerLogic.DriveState.DecryptPaused)
					{
						tuple3 = await BitLockerService.ResumeConversionAsync(drive);
					}
					else
					{
						Tuple<bool, string> tuple4 = ((driveState != BitLockerLogic.DriveState.Decrypting) ? (await BitLockerService.DecryptAsync(drive)) : Tuple.Create(item1: true, L("• " + drive + ": đang giải mã sẵn", "• " + drive + ": already decrypting")));
						tuple3 = tuple4;
					}
					r = tuple3;
					sb.AppendLine(r.Item2);
					BitLockerLog(sb.ToString());
				}
				finally
				{
					_blBusy = false;
				}
				await RefreshBitLockerPageAsync();
				if (r.Item1)
				{
					_blBusy = true;
					HeroBitLocker.ShowProgress = true;
					HeroBitLocker.BeginBusy(L("Đang giải mã ổ " + v.Drive + "…", "Decrypting " + v.Drive + "…"), L("Đang theo dõi tiến độ…", "Tracking progress…"));
					StartBitLockerOffTracking();
				}
			}
		}
	}

	private void BitLockerCopySelectedKey_Click(object sender, RoutedEventArgs e)
	{
		BlVolume blVolume = SelectedBlVolume();
		if (blVolume == null || blVolume.RecoveryKeys.Count == 0)
		{
			BitLockerLog(L("Ổ đã chọn không có mã khôi phục 48 số (không bật BitLocker hoặc đang khóa).", "The selected drive has no 48-digit recovery key (BitLocker off or drive locked)."));
			return;
		}
		try
		{
			System.Windows.Clipboard.SetText(string.Join(Environment.NewLine, blVolume.RecoveryKeys));
			BitLockerLog(L("✓ Đã sao chép mã 48 số của ổ " + blVolume.Drive + ".", "✓ Copied the 48-digit key of " + blVolume.Drive + "."));
		}
		catch (Exception ex)
		{
			BitLockerLog("✗ " + ex.Message);
		}
	}

	private void BitLockerSaveKeys_Click(object sender, RoutedEventArgs e)
	{
		List<BlVolume> list = _blVolumes.Where((BlVolume v) => v.RecoveryKeys.Count > 0).ToList();
		if (list.Count == 0)
		{
			BitLockerLog(L("Không ổ nào có mã khôi phục 48 số để lưu.", "No drive has a 48-digit recovery key to save."));
			return;
		}
		Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog();
		saveFileDialog.Filter = "Text (*.txt)|*.txt";
		saveFileDialog.FileName = L("BitLocker_MaKhoiPhuc_", "BitLocker_RecoveryKeys_") + Environment.MachineName + "_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".txt";
		saveFileDialog.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
		Microsoft.Win32.SaveFileDialog saveFileDialog2 = saveFileDialog;
		if (saveFileDialog2.ShowDialog(this) != true)
		{
			return;
		}
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine(L("MÃ KHÔI PHỤC BITLOCKER", "BITLOCKER RECOVERY KEYS") + " — " + Environment.MachineName + " — " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
		stringBuilder.AppendLine(L("Giữ file này ở nơi an toàn (USB / điện thoại), KHÔNG để chung trên ổ đã mã hóa.", "Keep this file somewhere safe (USB / phone), NOT on the encrypted drive."));
		stringBuilder.AppendLine();
		foreach (BlVolume item in list)
		{
			foreach (string recoveryKey in item.RecoveryKeys)
			{
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(5, 3, stringBuilder2);
				handler.AppendFormatted(item.Drive);
				handler.AppendLiteral(" (");
				handler.AppendFormatted(BlKind(item));
				handler.AppendLiteral("): ");
				handler.AppendFormatted(recoveryKey);
				stringBuilder2.AppendLine(ref handler);
			}
		}
		try
		{
			File.WriteAllText(saveFileDialog2.FileName, stringBuilder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
			BitLockerLog(L($"✓ Đã lưu mã 48 số của {list.Count} ổ vào:\n{saveFileDialog2.FileName}", $"✓ Saved the 48-digit keys of {list.Count} drives to:\n{saveFileDialog2.FileName}"));
		}
		catch (Exception ex)
		{
			BitLockerLog("✗ " + ex.Message);
		}
	}

	private void BitLockerApplyBlocks_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			BitLockerLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (BitLockerBusyNotice())
			{
				return;
			}
			StringBuilder stringBuilder = new StringBuilder(L("=== CHẶN BITLOCKER — ÁP DỤNG ===\n", "=== BITLOCKER BLOCKS — APPLY ===\n"));
			foreach (System.Windows.Controls.CheckBox item in PnlBitLockerBlocks.Children.OfType<System.Windows.Controls.CheckBox>())
			{
				BitLockerService.Block block = (BitLockerService.Block)item.Tag;
				bool valueOrDefault = item.IsChecked == true;
				if (valueOrDefault != BitLockerService.IsBlocked(block))
				{
					if (((block == BitLockerService.Block.Service) & valueOrDefault) && _blVolumes.Count == 0)
					{
						stringBuilder.AppendLine(L("✗ Chưa tắt dịch vụ BitLocker: chưa đọc được trạng thái các ổ — bấm ↻ Quét lại trước.", "✗ BitLocker service not disabled: drive status could not be read — click ↻ Rescan first."));
					}
					else if (((block == BitLockerService.Block.Service) & valueOrDefault) && !_blVolumes.All(BitLockerLogic.IsFullyOff))
					{
						stringBuilder.AppendLine(L("✗ Chưa tắt dịch vụ BitLocker: còn ổ đang mã hóa / giải mã / khóa — tắt dịch vụ lúc này làm ổ đó không mở được.", "✗ BitLocker service not disabled: a drive is still encrypted / decrypting / locked — disabling it now would leave that drive inaccessible."));
					}
					else
					{
						stringBuilder.AppendLine(BitLockerService.SetBlock(block, valueOrDefault).Item2);
					}
				}
			}
			BitLockerLog(stringBuilder.ToString().TrimEnd());
			FillBitLockerBlockChecks();
		}
	}

	private async void RestoreAllBlocks_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (_blockRestoreBusy || !ShowFluentConfirm(this, L("Bỏ mọi chặn của CA05?", "Unblock everything CA05 set?"), L("Windows Update · Driver · Tường lửa", "Windows Update · Drivers · Firewall"), L("CA05 gỡ các chặn mà chính CA05 đã đặt:\n• Windows Update: hoàn tác phần CA05 đã chặn (theo bản sao đã lưu), tắt Guard, bỏ khóa phiên bản do CA05 đặt\n• Driver: chặn tự cài driver + các thiết bị đã chặn riêng\n• Tường lửa: chế độ danh sách trắng của CA05 + các app CA05 đã chặn mạng\n\nKhông sửa rộng Windows Update khi CA05 không có bản sao. Luật / chính sách do phần mềm khác hoặc quản trị viên đặt không bị đụng tới. Nên khởi động lại máy sau khi xong.", "CA05 removes the blocks CA05 itself has set:\n• Windows Update: undo what CA05 blocked (from its saved backup), turn off the guard, unlock the version CA05 locked\n• Drivers: automatic driver install block + individually blocked devices\n• Firewall: CA05's whitelist mode + apps CA05 blocked from the network\n\nWindows Update is not broadly repaired when CA05 has no backup. Rules / policies set by other software or an administrator are not touched. Restart the PC afterwards."), L("Bỏ chặn tất cả", "Unblock all"), isDanger: true))
			{
				return;
			}
			_blockRestoreBusy = true;
			using (ActivityScope(L("Gỡ mọi chặn của CA05", "Removing every CA05 block")))
			{
				string head = L("=== GỠ MỌI CHẶN CỦA CA05 ===\n", "=== REMOVE EVERY CA05 BLOCK ===\n");
				try
				{
					AppendRepairLog(head + L("Đang chạy...", "Running..."));
					AppendRepairLog(head + await BlockRestoreService.RestoreAllAsync(null));
				}
				catch (Exception ex)
				{
					AppendRepairLog(head + L("Lỗi: ", "Error: ") + Diag.Reason(ex));
				}
				finally
				{
					_blockRestoreBusy = false;
				}
			}
		}
	}

	private static string T((string Vi, string En) p)
	{
		return L(p.Vi, p.En);
	}

	private static Color DefColor(DefenderLogic.Level l)
	{
		return l switch
		{
			DefenderLogic.Level.Ok => Color.FromRgb(22, 163, 74), 
			DefenderLogic.Level.Bad => Color.FromRgb(220, 38, 38), 
			DefenderLogic.Level.Warn => Color.FromRgb(217, 119, 6), 
			_ => Color.FromRgb(100, 116, 139), 
		};
	}

	private static string DefBadge(DefenderLogic.Level? l)
	{
		return l switch
		{
			DefenderLogic.Level.Ok => "OK", 
			DefenderLogic.Level.Bad => L("LỖI", "ERROR"), 
			DefenderLogic.Level.Warn => L("CẢNH BÁO", "WARNING"), 
			DefenderLogic.Level.Info => L("THÔNG TIN", "INFO"), 
			_ => "—", 
		};
	}

	private static Border DefBadgeBox(DefenderLogic.Level? l)
	{
		Color color = ((!l.HasValue) ? Color.FromRgb(148, 163, 184) : DefColor(l.Value));
		SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromArgb(38, color.R, color.G, color.B));
		solidColorBrush.Freeze();
		SolidColorBrush solidColorBrush2 = new SolidColorBrush(color);
		solidColorBrush2.Freeze();
		return new Border
		{
			Background = solidColorBrush,
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness(8.0, 2.0, 8.0, 2.0),
			MinWidth = 78.0,
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(0.0, 1.0, 10.0, 0.0),
			Child = new TextBlock
			{
				Text = DefBadge(l),
				Foreground = solidColorBrush2,
				FontWeight = FontWeights.Bold,
				FontSize = 11.5,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center
			}
		};
	}

	private static UIElement DefRow(DefenderLogic.Level level, string label, string detail)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0),
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				}
			},
			Children = { (UIElement)DefBadgeBox(level) }
		};
		StackPanel stackPanel = new StackPanel
		{
			Children = { (UIElement)new TextBlock
			{
				Text = label,
				FontWeight = FontWeights.SemiBold,
				FontSize = 12.5,
				TextWrapping = TextWrapping.Wrap
			} }
		};
		if (!string.IsNullOrWhiteSpace(detail))
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = detail,
				FontSize = 12.0,
				Opacity = 0.75,
				TextWrapping = TextWrapping.Wrap
			});
		}
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		return grid;
	}

	private void RenderDefenderChecks()
	{
		if (PnlDefenderChecks == null)
		{
			return;
		}
		PnlDefenderChecks.Children.Clear();
		foreach (DefenderLogic.Check defCheck in _defChecks)
		{
			PnlDefenderChecks.Children.Add(DefRow(defCheck.Level, T(defCheck.Label), T(defCheck.Detail)));
		}
	}

	private void RenderDefenderCompare(List<DefenderLogic.CompareRow> rows)
	{
		if (PnlDefenderCompare == null || CardDefenderCompare == null)
		{
			return;
		}
		PnlDefenderCompare.Children.Clear();
		foreach (DefenderLogic.CompareRow item in rows.Where((DefenderLogic.CompareRow r) => r.Before != DefenderLogic.Level.Ok || r.After != DefenderLogic.Level.Ok))
		{
			Grid grid = new Grid
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.Children.Add(DefBadgeBox(item.Before));
			TextBlock element = new TextBlock
			{
				Text = "→",
				Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
				VerticalAlignment = VerticalAlignment.Top,
				FontWeight = FontWeights.Bold
			};
			Grid.SetColumn(element, 1);
			grid.Children.Add(element);
			Border element2 = DefBadgeBox(item.After);
			Grid.SetColumn(element2, 2);
			grid.Children.Add(element2);
			StackPanel stackPanel = new StackPanel();
			stackPanel.Children.Add(new TextBlock
			{
				Text = T(item.Label),
				FontWeight = FontWeights.SemiBold,
				FontSize = 12.5,
				TextWrapping = TextWrapping.Wrap
			});
			stackPanel.Children.Add(new TextBlock
			{
				Text = T(item.AfterDetail),
				FontSize = 12.0,
				Opacity = 0.75,
				TextWrapping = TextWrapping.Wrap
			});
			Grid.SetColumn(stackPanel, 3);
			grid.Children.Add(stackPanel);
			PnlDefenderCompare.Children.Add(grid);
		}
		if (PnlDefenderCompare.Children.Count == 0)
		{
			PnlDefenderCompare.Children.Add(new TextBlock
			{
				Text = L("Mọi dòng đều OK trước và sau.", "Every line was OK before and after."),
				Opacity = 0.75,
				TextWrapping = TextWrapping.Wrap
			});
		}
		CardDefenderCompare.Visibility = Visibility.Visible;
	}

	private void DefenderLog(string text)
	{
		if (TxtDefenderLog != null && PnlDefenderLog != null && !string.IsNullOrWhiteSpace(text))
		{
			PnlDefenderLog.Visibility = Visibility.Visible;
			string text2 = TxtDefenderLog.Text + (string.IsNullOrEmpty(TxtDefenderLog.Text) ? "" : "\n") + $"[{DateTime.Now:HH:mm:ss}] {text.TrimEnd()}";
			TxtDefenderLog.Text = ((text2.Length > 8000) ? text2.Substring(text2.Length - 8000) : text2);
		}
	}

	private async void DefenderRefresh_Click(object sender, RoutedEventArgs e)
	{
		using (ActivityScope())
		{
			await LoadDefenderPageAsync();
		}
	}

	private async Task LoadDefenderPageAsync()
	{
		if (_defBusy || HeroDefender == null)
		{
			return;
		}
		HeroDefender.Kind = HeroKind.Idle;
		HeroDefender.LiveText = L("ĐANG CHẨN ĐOÁN…", "DIAGNOSING…");
		bool flag = ElevationService.RequireAdmin();
		ShowAdminNotice(PnlDefenderAdmin, TxtDefenderAdminTitle, TxtDefenderAdminBody, BtnDefenderElevate, !flag, L("Cần quyền Admin để đọc trạng thái Defender", "Administrator rights are required to read Defender status"), L("CA05 đang chạy không có quyền Admin nên không đọc được chính sách, dịch vụ và trạng thái bảo vệ của Defender — phần chẩn đoán bên dưới sẽ trống. Bấm nút bên cạnh để mở lại CA05 với quyền Admin.", "CA05 is not running as Administrator, so it cannot read Defender policies, services and protection status — the diagnosis below stays empty. Click the button to reopen CA05 as Administrator."));
		if (!flag)
		{
			HeroDefender.Kind = HeroKind.Partial;
			HeroDefender.LiveText = L("CẦN QUYỀN ADMIN", "ADMIN RIGHTS REQUIRED");
			HeroDefender.StatusLine = L("Cần quyền Admin để đọc trạng thái Defender — bấm “Khởi động lại với quyền Admin” ngay bên dưới.", "Administrator rights are required to read Defender status — click “Restart as Administrator” just below.");
			HeroDefender.ActionEnabled = false;
		}
		else
		{
			await ReadAndRenderDefenderAsync();
			if (DefenderService.FollowupPending && !_defFollowupRunning)
			{
				await DefenderFollowupAsync();
			}
		}
	}

	private async Task ReadAndRenderDefenderAsync()
	{
		_defSnap = await DefenderService.ReadSnapshotAsync();
		_defChecks = DefenderLogic.Evaluate(_defSnap);
		_defPlan = DefenderLogic.BuildPlan(_defSnap);
		RenderDefenderChecks();
		UpdateDefenderHero();
	}

	private void UpdateDefenderHero()
	{
		if (HeroDefender == null || _defPlan == null)
		{
			return;
		}
		int num = Enumerable.Count(_defChecks, (DefenderLogic.Check c) => c.Level == DefenderLogic.Level.Bad);
		bool flag = DefenderLogic.IsSuccess(_defSnap?.Mp);
		if (BtnDefenderTamper != null)
		{
			System.Windows.Controls.Button btnDefenderTamper = BtnDefenderTamper;
			DefenderSnapshot defSnap = _defSnap;
			btnDefenderTamper.Visibility = ((defSnap != null && defSnap.Mp?.IsTamperProtected == true) ? Visibility.Collapsed : Visibility.Visible);
		}
		List<string> list = new List<string>();
		if (_defPlan.Blocked || _defPlan.AlreadyOn)
		{
			list.Add(T(_defPlan.Reason));
		}
		list.AddRange(_defPlan.Notes.Select(T));
		if (TxtDefenderNote != null)
		{
			TxtDefenderNote.Text = string.Join("\n\n", list);
			TxtDefenderNote.Visibility = ((list.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (!_defBusy)
		{
			HeroDefender.ActionEnabled = !_defPlan.Blocked && !_defPlan.AlreadyOn;
			if (_defPlan.Blocked)
			{
				HeroDefender.Kind = HeroKind.Partial;
				HeroDefender.LiveText = L("ĐANG DÙNG TRÌNH DIỆT VIRUS KHÁC", "ANOTHER ANTIVIRUS IS ACTIVE");
				HeroDefender.StatusLine = T(_defPlan.Reason);
				return;
			}
			if (flag && num == 0)
			{
				HeroDefender.Kind = HeroKind.Locked;
				HeroDefender.LiveText = L("DEFENDER ĐANG BẬT", "DEFENDER IS ON");
				HeroDefender.StatusLine = ((_defSnap.Mp.IsTamperProtected == true) ? L("✓ Defender đang chạy, bảo vệ thời gian thực bật, Tamper Protection bật.", "✓ Defender is running, real-time protection on, Tamper Protection on.") : L("✓ Defender đang chạy, bảo vệ thời gian thực bật. Nên bật Tamper Protection (nút bên dưới).", "✓ Defender is running, real-time protection on. Turn on Tamper Protection (button below)."));
				return;
			}
			HeroDefender.Kind = HeroKind.Partial;
			HeroDefender.LiveText = L($"{num} LỖI · DEFENDER {(flag ? "ĐANG CHẠY" : "CHƯA CHẠY")}", $"{num} ERRORS · DEFENDER {(flag ? "RUNNING" : "NOT RUNNING")}");
			HeroDefender.StatusLine = L($"Phát hiện {num} mục đang chặn Defender — bấm ÉP BẬT LẠI (sao lưu .reg trước khi sửa).", $"Found {num} items blocking Defender — click FORCE ON (a .reg backup is made first).");
		}
	}

	private static (string Vi, string En) StepText(DefenderLogic.StepKind k)
	{
		return k switch
		{
			DefenderLogic.StepKind.Backup => (Vi: "Sao lưu .reg các khoá sẽ sửa", En: "Back up the keys to be changed as .reg"), 
			DefenderLogic.StepKind.RemovePolicies => (Vi: "Xoá chính sách tắt Defender", En: "Remove policies disabling Defender"), 
			DefenderLogic.StepKind.RemoveIfeo => (Vi: "Xoá IFEO Debugger chặn exe Defender", En: "Remove IFEO Debugger blocks on Defender exes"), 
			DefenderLogic.StepKind.RemoveToolExclusions => (Vi: "Xoá loại trừ trỏ tới tool tắt Defender", En: "Remove exclusions pointing to Defender-disabling tools"), 
			DefenderLogic.StepKind.ResetServices => (Vi: "Đặt lại kiểu khởi động mặc định cho dịch vụ / driver", En: "Restore default start types for services / drivers"), 
			DefenderLogic.StepKind.StartServices => (Vi: "Khởi động dịch vụ Defender", En: "Start the Defender services"), 
			DefenderLogic.StepKind.RepairImage => (Vi: "DISM RestoreHealth + sfc /scannow (khôi phục tệp)", En: "DISM RestoreHealth + sfc /scannow (restore files)"), 
			DefenderLogic.StepKind.ReRegisterSecurityApp => (Vi: "Đăng ký lại ứng dụng Bảo mật Windows", En: "Re-register the Windows Security app"), 
			DefenderLogic.StepKind.UpdatePlatform => (Vi: "Cập nhật nền tảng Defender", En: "Update the Defender platform"), 
			DefenderLogic.StepKind.EnableRealtime => (Vi: "Bật bảo vệ thời gian thực, cập nhật mẫu, quét nhanh", En: "Turn on real-time protection, update signatures, quick scan"), 
			DefenderLogic.StepKind.NeedReboot => (Vi: "Có thể cần khởi động lại", En: "A restart may be needed"), 
			DefenderLogic.StepKind.TamperGuide => (Vi: "Hướng dẫn bật Tamper Protection", En: "Guide to turn on Tamper Protection"), 
			_ => (Vi: k.ToString(), En: k.ToString()), 
		};
	}

	private async void DefenderForceOn_Click(object sender, RoutedEventArgs e)
	{
		if (_defBusy)
		{
			return;
		}
		if (!ElevationService.RequireAdmin())
		{
			Status("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		await ReadAndRenderDefenderAsync();
		DefenderLogic.Plan defPlan = _defPlan;
		if (defPlan == null || defPlan.Blocked || defPlan.AlreadyOn)
		{
			Status((defPlan == null) ? "" : T(defPlan.Reason));
			return;
		}
		string text = string.Join("\n", defPlan.Steps.Where((DefenderLogic.StepKind s) => s != DefenderLogic.StepKind.NeedReboot && s != DefenderLogic.StepKind.TamperGuide).Select((DefenderLogic.StepKind s, int i) => $"{i + 1}. {T(StepText(s))}"));
		if (ShowFluentConfirm(this, L("Ép bật lại Windows Defender?", "Force Windows Defender back on?"), L("Chạy từ nhẹ tới mạnh, dừng khi Defender đã chạy", "Runs from light to strong, stops once Defender is running"), L("CA05 sẽ chạy các bước:\n" + text + "\n\nTrước khi sửa, các khoá registry được sao lưu (.reg) vào thư mục dữ liệu của CA05. Bước DISM / SFC (nếu có) có thể mất 10–40 phút.", "CA05 will run these steps:\n" + text + "\n\nBefore changing anything, the registry keys are backed up (.reg) to the CA05 data folder. The DISM / SFC step (if any) may take 10–40 minutes."), L("Ép bật lại", "Force on")))
		{
			await DefenderForceOnAsync(defPlan);
		}
	}

	private async Task DefenderForceOnAsync(DefenderLogic.Plan plan)
	{
		if (_defBusy)
		{
			return;
		}
		_defBusy = true;
		DefenderSnapshot snap = _defSnap;
		List<DefenderLogic.Check> before = _defChecks.ToList();
		HashSet<DefenderLogic.StepKind> steps = new HashSet<DefenderLogic.StepKind>(plan.Steps);
		StringBuilder sb = new StringBuilder(L("=== ÉP BẬT LẠI WINDOWS DEFENDER ===\n", "=== FORCE WINDOWS DEFENDER ON ===\n"));
		HeroDefender.ShowProgress = true;
		HeroDefender.BeginBusy(L("Đang ép bật lại Defender…", "Forcing Defender on…"), L("Chuẩn bị…", "Preparing…"));
		Progress<string> progress = new Progress<string>((string t) =>
		{
			HeroDefender.UpdateStage(-1, t);
		});
		bool rebootNeeded = false;
		try
		{
			List<DefenderLogic.RegOp> ops = DefenderLogic.BuildRegOps(snap, steps);
			if (steps.Contains(DefenderLogic.StepKind.Backup))
			{
				HeroDefender.UpdateStage(5, L("Sao lưu registry (.reg)…", "Backing up the registry (.reg)…"));
				(string, string) tuple = await DefenderService.BackupAsync(snap, ops);
				sb.AppendLine(tuple.Item2.TrimEnd());
				if (tuple.Item1 == null)
				{
					sb.AppendLine(L("✗ Dừng: không sao lưu được thì không sửa registry.", "✗ Stopped: no registry changes without a backup."));
					DefenderLog(sb.ToString());
					await HeroDefender.EndBusyAsync(success: false, "");
					_defBusy = false;
					UpdateDefenderHero();
					return;
				}
			}
			if (ops.Count > 0)
			{
				HeroDefender.UpdateStage(15, L("Xoá chặn trong registry…", "Removing registry blocks…"));
				(List<DefenderLogic.RegOp> Failed, string Log) r = await DefenderService.ApplyRegOpsAsync(ops, progress);
				sb.AppendLine(r.Log.TrimEnd());
				if (ops.Any((DefenderLogic.RegOp o) => o.Why.StartsWith("svc:") && !r.Failed.Contains(o)) || ops.Any((DefenderLogic.RegOp o) => o.Why.StartsWith("local:") || o.Why.StartsWith("policy:")))
				{
					rebootNeeded = true;
				}
			}
			DefenderLog(sb.ToString());
			if (steps.Contains(DefenderLogic.StepKind.StartServices))
			{
				HeroDefender.UpdateStage(30, L("Khởi động dịch vụ Defender…", "Starting the Defender services…"));
				StringBuilder stringBuilder = sb;
				stringBuilder.AppendLine((await DefenderService.StartServicesAsync()).TrimEnd());
			}
			if (steps.Contains(DefenderLogic.StepKind.RemoveToolExclusions))
			{
				string text = await DefenderService.RemovePreferenceExclusionsAsync(snap);
				if (text.Length > 0)
				{
					sb.AppendLine(text.TrimEnd());
				}
			}
			DefenderLog(sb.ToString());
			HeroDefender.UpdateStage(38, L("Kiểm tra lại Defender…", "Re-checking Defender…"));
			DefenderSnapshot mid = await DefenderService.ReadSnapshotAsync();
			bool running = DefenderLogic.IsSuccess(mid.Mp) || mid.Mp.AMServiceEnabled == true;
			bool flag = mid.MsMpEngExists == false || DefenderLogic.MissingCoreServices(mid).Count > 0;
			if (steps.Contains(DefenderLogic.StepKind.RepairImage) && (flag || !running))
			{
				HeroDefender.UpdateStage(40, L("DISM RestoreHealth + sfc /scannow…", "DISM RestoreHealth + sfc /scannow…"));
				Progress<int> percent = new Progress<int>((int p) =>
				{
					HeroDefender.UpdateStage(40 + p * 45 / 100, L($"Khôi phục tệp hệ thống… {p}%", $"Restoring system files… {p}%"));
				});
				sb.AppendLine((await SystemRepairService.RunWindowsRepairAsync(progress, percent)).Item2.Split('\n').FirstOrDefault()?.TrimEnd() ?? "");
				rebootNeeded = true;
				DefenderLog(sb.ToString());
			}
			if (steps.Contains(DefenderLogic.StepKind.ReRegisterSecurityApp) || mid.SecHealthUiInstalled == false)
			{
				HeroDefender.UpdateStage(86, L("Đăng ký lại ứng dụng Bảo mật Windows…", "Re-registering the Windows Security app…"));
				StringBuilder stringBuilder = sb;
				stringBuilder.AppendLine((await DefenderService.ReRegisterSecurityAppAsync()).Item2);
			}
			if (steps.Contains(DefenderLogic.StepKind.StartServices) && !running)
			{
				StringBuilder stringBuilder = sb;
				stringBuilder.AppendLine((await DefenderService.StartServicesAsync()).TrimEnd());
			}
			DefenderSnapshot defenderSnapshot = await DefenderService.ReadSnapshotAsync();
			if (defenderSnapshot.Mp.AMServiceEnabled == true)
			{
				StringBuilder stringBuilder;
				if (steps.Contains(DefenderLogic.StepKind.UpdatePlatform) || (defenderSnapshot.PlatformVersions.Count == 0 && defenderSnapshot.PlatformDirExists.HasValue))
				{
					HeroDefender.UpdateStage(90, L("Cập nhật nền tảng Defender…", "Updating the Defender platform…"));
					stringBuilder = sb;
					stringBuilder.AppendLine((await DefenderService.UpdatePlatformAsync()).Item2);
				}
				HeroDefender.UpdateStage(94, L("Bật bảo vệ thời gian thực…", "Turning on real-time protection…"));
				stringBuilder = sb;
				stringBuilder.AppendLine((await DefenderService.EnableRealtimeAsync()).TrimEnd());
			}
			else if (steps.Contains(DefenderLogic.StepKind.UpdatePlatform))
			{
				sb.AppendLine(L("⚠ Dịch vụ Defender chưa chạy nên chưa cập nhật được nền tảng — mở Windows Update và cài mọi bản cập nhật.", "⚠ The Defender service is not running, so the platform could not be updated — open Windows Update and install every update."));
			}
		}
		catch (Exception ex)
		{
			sb.AppendLine("✗ " + Diag.Reason(ex));
		}
		await ReadAndRenderDefenderAsync();
		RenderDefenderCompare(DefenderLogic.Compare(before, _defChecks));
		bool flag2 = DefenderLogic.IsSuccess(_defSnap.Mp);
		string summary;
		if (flag2)
		{
			DefenderService.SetFollowupPending(on: false);
			summary = L("✓ THÀNH CÔNG: Defender đang chạy (AMServiceEnabled = True) và bảo vệ thời gian thực bật (RealTimeProtectionEnabled = True).", "✓ SUCCESS: Defender is running (AMServiceEnabled = True) and real-time protection is on (RealTimeProtectionEnabled = True).");
		}
		else if (rebootNeeded || plan.Steps.Contains(DefenderLogic.StepKind.NeedReboot))
		{
			DefenderService.SetFollowupPending(on: true);
			summary = L("⚠ CHƯA BẬT ĐƯỢC — cần KHỞI ĐỘNG LẠI máy để Windows nạp lại dịch vụ / driver Defender. Mở lại CA05 sau khi khởi động, trang này tự kiểm tiếp.", "⚠ NOT ON YET — RESTART the PC so Windows reloads the Defender services / drivers. Open CA05 again after the restart; this page continues checking automatically.");
		}
		else
		{
			summary = L("✗ CHƯA BẬT ĐƯỢC Defender — xem các dòng còn LỖI. ", "✗ Defender could NOT be turned on — see the lines still in ERROR. ") + (plan.LikelyUnrecoverable ? L("Bản Windows này có thể đã gỡ hẳn Defender: cần cài đè Windows.", "This Windows build may have Defender removed completely: an in-place upgrade is needed.") : "");
		}
		if (BtnDefenderReboot != null)
		{
			BtnDefenderReboot.Visibility = ((flag2 || !DefenderService.FollowupPending) ? Visibility.Collapsed : Visibility.Visible);
		}
		sb.AppendLine(summary);
		DefenderLog(sb.ToString());
		await HeroDefender.EndBusyAsync(flag2, L("Defender đã bật", "Defender is on"));
		_defBusy = false;
		UpdateDefenderHero();
		Status(summary);
	}

	private async Task DefenderFollowupAsync()
	{
		if (_defBusy || _defFollowupRunning)
		{
			return;
		}
		_defFollowupRunning = true;
		_defBusy = true;
		List<DefenderLogic.Check> before = _defChecks.ToList();
		StringBuilder sb = new StringBuilder(L("=== KIỂM TIẾP SAU KHỞI ĐỘNG LẠI ===\n", "=== FOLLOW-UP AFTER RESTART ===\n"));
		HeroDefender.BeginBusy(L("Kiểm tiếp sau khởi động lại…", "Follow-up after restart…"), L("Khởi động dịch vụ Defender…", "Starting the Defender services…"));
		try
		{
			StringBuilder stringBuilder = sb;
			stringBuilder.AppendLine((await DefenderService.StartServicesAsync()).TrimEnd());
			if ((await DefenderService.ReadSnapshotAsync()).Mp.AMServiceEnabled == true)
			{
				HeroDefender.UpdateStage(60, L("Bật bảo vệ thời gian thực…", "Turning on real-time protection…"));
				stringBuilder = sb;
				stringBuilder.AppendLine((await DefenderService.EnableRealtimeAsync()).TrimEnd());
			}
		}
		catch (Exception ex)
		{
			sb.AppendLine("✗ " + Diag.Reason(ex));
		}
		await ReadAndRenderDefenderAsync();
		RenderDefenderCompare(DefenderLogic.Compare(before, _defChecks));
		bool flag = DefenderLogic.IsSuccess(_defSnap.Mp);
		DefenderService.SetFollowupPending(on: false);
		string summary = (flag ? L("✓ THÀNH CÔNG sau khởi động lại: AMServiceEnabled = True, RealTimeProtectionEnabled = True.", "✓ SUCCESS after restart: AMServiceEnabled = True, RealTimeProtectionEnabled = True.") : L("✗ Sau khởi động lại Defender vẫn chưa bật — xem các dòng còn LỖI; bấm ÉP BẬT LẠI lần nữa hoặc cài đè Windows.", "✗ Defender is still off after the restart — see the lines still in ERROR; click FORCE ON again or do an in-place upgrade."));
		sb.AppendLine(summary);
		DefenderLog(sb.ToString());
		await HeroDefender.EndBusyAsync(flag, L("Defender đã bật", "Defender is on"));
		_defBusy = false;
		_defFollowupRunning = false;
		if (BtnDefenderReboot != null)
		{
			BtnDefenderReboot.Visibility = Visibility.Collapsed;
		}
		UpdateDefenderHero();
		Status(summary);
	}

	private void DefenderReboot_Click(object sender, RoutedEventArgs e)
	{
		if (ShowFluentConfirm(this, L("Khởi động lại máy?", "Restart the PC?"), "Windows Defender", L("Lưu lại công việc đang mở. Máy sẽ khởi động lại sau 5 giây. Mở lại CA05 sau khi khởi động — trang Windows Defender tự kiểm tiếp.", "Save any open work. The PC restarts in 5 seconds. Open CA05 again after the restart — the Windows Defender page continues checking automatically."), L("Khởi động lại", "Restart"), isDanger: true))
		{
			DefenderService.SetFollowupPending(on: true);
			Status(DefenderService.Restart() ? L("Đang khởi động lại máy…", "Restarting the PC…") : L("Không khởi động lại được — tự khởi động lại bằng menu Start.", "Could not restart — restart from the Start menu."));
		}
	}

	private void DefenderOpenTamper_Click(object sender, RoutedEventArgs e)
	{
		DefenderOpenUri("windowsdefender://threatsettings");
	}

	private void DefenderOpenSecurity_Click(object sender, RoutedEventArgs e)
	{
		DefenderOpenUri("windowsdefender:");
	}

	private void DefenderOpenUri(string uri)
	{
		try
		{
			Process.Start(new ProcessStartInfo(uri)
			{
				UseShellExecute = true
			})?.Dispose();
		}
		catch (Exception ex)
		{
			Status(L("Không mở được Bảo mật Windows: ", "Could not open Windows Security: ") + Diag.Reason(ex));
		}
	}

	private async Task LoadFirewallPageAsync()
	{
		ApplyFirewallLanguage();
		await FwReloadAsync(null);
	}

	private static string FwL(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private void ApplyFirewallLanguage()
	{
		try
		{
			_ = LanguageManager.IsEnglish;
			if (HeroFirewall != null)
			{
				HeroFirewall.Title = FwL("Chặn ứng dụng truy cập mạng (Firewall)", "Block apps from accessing the network (Firewall)");
				HeroFirewall.Subtitle = FwL("Chặn / cho phép từng phần mềm (.exe) kết nối Internet bằng chính Windows Firewall. Chỉ quản lý quy tắc do CA05 tạo.", "Block / allow each app (.exe) from the Internet using Windows Firewall itself. Manages only rules created by CA05.");
				HeroFirewall.ActionText = FwL("＋ CHẶN ỨNG DỤNG...", "＋ BLOCK AN APP...");
			}
			if (TxtFwGrpDir != null)
			{
				TxtFwGrpDir.Text = FwL("CHIỀU KẾT NỐI", "DIRECTION");
			}
			if (TxtFwGrpFilter != null)
			{
				TxtFwGrpFilter.Text = FwL("LỌC XEM", "VIEW FILTER");
			}
			if (TxtFwGrpAdd != null)
			{
				TxtFwGrpAdd.Text = FwL("THÊM VÀO DANH SÁCH", "ADD TO LIST");
			}
			if (TxtFwGrpSearch != null)
			{
				TxtFwGrpSearch.Text = FwL("TÌM KIẾM", "SEARCH");
			}
			if (FltFwAll != null)
			{
				FltFwAll.Content = FwL("Tất cả", "All");
			}
			if (FltFwBlocked != null)
			{
				FltFwBlocked.Content = FwL("⛔ Đang chặn", "⛔ Blocked");
			}
			if (FltFwAllowed != null)
			{
				FltFwAllowed.Content = FwL("✓ Cho phép", "✓ Allowed");
			}
			if (BtnFwAddApps != null)
			{
				BtnFwAddApps.Content = FwL("＋ Chọn tệp .exe", "＋ Pick .exe files");
			}
			if (BtnFwAddFolder != null)
			{
				BtnFwAddFolder.Content = FwL("Cả thư mục", "Whole folder");
			}
			if (BtnFwScanRunning != null)
			{
				BtnFwScanRunning.Content = FwL("Quét app đang chạy", "Scan running apps");
			}
			if (ChkFwRecursive != null)
			{
				ChkFwRecursive.Content = FwL("Gồm thư mục con", "Include subfolders");
			}
			if (BtnFwRefresh != null)
			{
				BtnFwRefresh.Content = FwL("Làm mới", "Refresh");
			}
			if (ChkFwSelectAll != null)
			{
				ChkFwSelectAll.Content = FwL("Chọn tất cả", "Select all");
			}
			if (TxtFwTip != null)
			{
				TxtFwTip.Text = FwL("Mẹo: chuột phải vào ứng dụng để thao tác · kéo thả .exe vào đây để chặn ngay · nhấp đúp để mở vị trí tệp.", "Tip: right-click an app to act on it · drag & drop .exe here to block instantly · double-click to open file location.");
			}
			if (FwCtxHeader != null)
			{
				FwCtxHeader.Header = FwL("Áp dụng cho mục đang chọn", "Apply to selected items");
			}
			if (FwCtxBlock != null)
			{
				FwCtxBlock.Header = FwL("⛔  Chặn (chiều đang xem)", "⛔  Block (current direction)");
			}
			if (FwCtxAllow != null)
			{
				FwCtxAllow.Header = FwL("✓  Cho phép / Mở chặn (chiều đang xem)", "✓  Allow / Unblock (current direction)");
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("ToolsFw.Language", ex);
		}
	}

	private void SetFwStatus(string msg)
	{
		if (TxtFwStatus != null)
		{
			TxtFwStatus.Text = LanguageManager.Translate(msg ?? "");
		}
	}

	private async Task FwReloadAsync(string doneMessage)
	{
		if (_fwLoading)
		{
			return;
		}
		_fwLoading = true;
		try
		{
			SetFwStatus("Đang đọc trạng thái Windows Firewall và danh sách quy tắc của CA05...");
			Tuple<FirewallStatusInfo, List<FirewallBlockerLogic.RuleInfo>, string> result = await Task.Run(() =>
			{
				List<FirewallBlockerLogic.RuleInfo> item = null;
				string item2 = null;
				FirewallStatusInfo firewallStatusInfo;
				try
				{
					firewallStatusInfo = FirewallBlockerService.ReadStatus();
				}
				catch (Exception ex2)
				{
					Diag.Log("FirewallBlocker", "Error", "ReadStatus lỗi: " + Diag.Reason(ex2), ex2);
					firewallStatusInfo = new FirewallStatusInfo
					{
						ServiceRunning = false,
						ServiceState = "Không xác định",
						Error = Diag.Reason(ex2)
					};
				}
				if (firewallStatusInfo.ServiceRunning)
				{
					try
					{
						item = FirewallBlockerService.ReadOwnRules();
					}
					catch (Exception ex3)
					{
						item2 = ((ex3 is FirewallBlockerException) ? ex3.Message : Diag.Reason(ex3));
						Diag.Log("FirewallBlocker", "Error", "Đọc quy tắc Firewall lỗi: " + Diag.Reason(ex3), ex3);
					}
				}
				return Tuple.Create(firewallStatusInfo, item, item2);
			});
			_fwStatus = result.Item1;
			_fwRules = result.Item2 ?? new List<FirewallBlockerLogic.RuleInfo>();
			try
			{
				_fwApps = await Task.Run((Func<List<FirewallBlockerService.RunningApp>>)FirewallBlockerService.RunningApps);
			}
			catch
			{
				_fwApps = new List<FirewallBlockerService.RunningApp>();
			}
			try
			{
				HashSet<string> fwExtBlocked = ((!_fwStatus.ServiceRunning) ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : (await Task.Run((Func<HashSet<string>>)FirewallBlockerService.ExternalBlockedPaths)));
				_fwExtBlocked = fwExtBlocked;
			}
			catch
			{
				_fwExtBlocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			}
			UpdateFwStatusUi();
			ApplyFwFilter();
			if (result.Item3 != null)
			{
				SetFwStatus("✗ Không đọc được danh sách quy tắc: " + result.Item3);
				return;
			}
			if (!_fwStatus.ServiceRunning)
			{
				SetFwStatus("✗ Dịch vụ Windows Defender Firewall (MpsSvc) không chạy — không thể đọc / sửa quy tắc.");
				return;
			}
			SetFwStatus(doneMessage ?? ("✓ Đã tải " + _fwRules.Count + " quy tắc do CA05 tạo (" + Enumerable.Count(_fwRules, (FirewallBlockerLogic.RuleInfo r) => r.Direction == 2) + " chiều đi, " + Enumerable.Count(_fwRules, (FirewallBlockerLogic.RuleInfo r) => r.Direction == 1) + " chiều đến)."));
		}
		catch (Exception ex)
		{
			Diag.Log("FirewallBlocker", "Error", "Tải trang Firewall lỗi: " + Diag.Reason(ex), ex);
			SetFwStatus("Lỗi khi đọc Windows Firewall: " + ex.Message);
		}
		finally
		{
			_fwLoading = false;
		}
	}

	private void UpdateFwStatusUi()
	{
		FirewallStatusInfo st = _fwStatus;
		if (st == null)
		{
			return;
		}
		bool svc = st.ServiceRunning;
		if (TxtFwServiceError != null)
		{
			string text;
			if (svc)
			{
				text = ((!string.IsNullOrEmpty(st.Error)) ? ("✗ Không đọc được trạng thái tường lửa: " + st.Error) : "");
			}
			else
			{
				text = "✗ Dịch vụ Windows Defender Firewall (MpsSvc) đang không chạy (" + st.ServiceState + "). Mở services.msc → “Windows Defender Firewall” → Start, rồi bấm Làm mới.";
			}
			TxtFwServiceError.Text = text;
			TxtFwServiceError.Visibility = ((text.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
		}
		Prof(1, TxtFwProfDomain, TxtFwOutDomain);
		Prof(2, TxtFwProfPrivate, TxtFwOutPrivate);
		Prof(4, TxtFwProfPublic, TxtFwOutPublic);
		if (TglFwWhitelist != null)
		{
			TglFwWhitelist.IsChecked = st.WhitelistActive;
			TglFwWhitelist.IsEnabled = svc;
		}
		if (TxtFwWhitelistState != null)
		{
			TextBlock txtFwWhitelistState = TxtFwWhitelistState;
			string text2;
			if (svc)
			{
				text2 = (st.WhitelistActive ? "Đang BẬT — chỉ ứng dụng có quy tắc “Cho phép” mới kết nối ra ngoài được." : "Đang TẮT — mọi ứng dụng được ra mạng trừ các quy tắc “Chặn”.");
			}
			else
			{
				text2 = "Không khả dụng khi dịch vụ Firewall tắt.";
			}
			txtFwWhitelistState.Text = text2;
			TxtFwWhitelistState.Foreground = (st.WhitelistActive ? new SolidColorBrush(Color.FromRgb(217, 119, 6)) : ((Brush)FindResource("TextMutedBrush")));
		}
		if (TxtFwSummary != null)
		{
			TxtFwSummary.Text = ((!svc) ? ("Dịch vụ Windows Defender Firewall không chạy — " + (st.ServiceState ?? "không xác định")) : (P(1, "Miền") + " · " + P(2, "Riêng tư") + " · " + P(4, "Công cộng") + " · Danh sách trắng: " + (st.WhitelistActive ? "BẬT" : "TẮT")));
		}
		int num = Enumerable.Count(_fwRules, (FirewallBlockerLogic.RuleInfo r) => r.Direction == 2);
		int num2 = Enumerable.Count(_fwRules, (FirewallBlockerLogic.RuleInfo r) => r.Direction == 1);
		if (TxtFwTabOut != null)
		{
			TxtFwTabOut.Text = FwL("Chiều đi · ", "Outbound · ") + num;
		}
		if (TxtFwTabIn != null)
		{
			TxtFwTabIn.Text = FwL("Chiều đến · ", "Inbound · ") + num2;
		}
		if (HeroFirewall != null)
		{
			int value = Enumerable.Count(_fwRules, (FirewallBlockerLogic.RuleInfo r) => r.Enabled && r.Action == 0);
			int value2 = Enumerable.Count(_fwRules, (FirewallBlockerLogic.RuleInfo r) => r.Enabled && r.Action == 1);
			bool flag = svc && st.FirewallEnabled.Count > 0 && st.FirewallEnabled.Any((KeyValuePair<int, bool> kv) => !kv.Value && (st.CurrentProfiles & kv.Key) != 0);
			HeroBanner heroFirewall = HeroFirewall;
			HeroKind kind;
			if (svc)
			{
				kind = (flag ? HeroKind.Partial : ((!st.WhitelistActive) ? HeroKind.Open : HeroKind.Locked));
			}
			else
			{
				kind = HeroKind.Error;
			}
			heroFirewall.Kind = kind;
			HeroBanner heroFirewall2 = HeroFirewall;
			string title;
			if (svc)
			{
				if (flag)
				{
					title = "Tường lửa đang TẮT ở hồ sơ mạng đang dùng — quy tắc chặn chưa có tác dụng";
				}
				else
				{
					title = (st.WhitelistActive ? "Chế độ danh sách trắng đang bật" : "Chặn ứng dụng truy cập mạng (Firewall)");
				}
			}
			else
			{
				title = "Dịch vụ Windows Firewall đang tắt";
			}
			heroFirewall2.Title = title;
			HeroFirewall.StatusLine = FwL($"Quy tắc CA05: {_fwRules.Count} · Đang chặn: {value} · Cho phép: {value2} · Danh sách trắng: {(st.WhitelistActive ? "BẬT" : "TẮT")}", $"CA05 rules: {_fwRules.Count} · Blocking: {value} · Allowed: {value2} · Whitelist: {(st.WhitelistActive ? "ON" : "OFF")}");
			HeroFirewall.LiveText = "TRỰC TIẾP · " + DateTime.Now.ToString("HH:mm:ss");
			HeroFirewall.ActionEnabled = svc;
		}
		string P(int prof, string label)
		{
			if (!svc || !st.FirewallEnabled.TryGetValue(prof, out var value3))
			{
				return label + ": ?";
			}
			return label + ": " + (value3 ? "BẬT" : "TẮT") + (((st.CurrentProfiles & prof) != 0) ? " (đang dùng)" : "");
		}
		void Prof(int prof, TextBlock state, TextBlock outbound)
		{
			if (state != null)
			{
				bool flag2 = (st.CurrentProfiles & prof) != 0;
				if (!svc || !st.FirewallEnabled.TryGetValue(prof, out var value3))
				{
					state.Text = "Không rõ";
					state.Foreground = (Brush)FindResource("TextMutedBrush");
				}
				else
				{
					state.Text = (value3 ? "● Đang BẬT" : "○ Đang TẮT") + (flag2 ? " · đang dùng" : "");
					state.Foreground = new SolidColorBrush(value3 ? Color.FromRgb(16, 185, 129) : Color.FromRgb(239, 68, 68));
				}
				if (outbound != null)
				{
					outbound.Text = (st.DefaultOutbound.TryGetValue(prof, out var value4) ? ("Chiều đi mặc định: " + FirewallBlockerLogic.ActionLabel(value4)) : "");
				}
			}
		}
	}

	private void ApplyFwFilter()
	{
		if (LstFwRules == null)
		{
			return;
		}
		string text = TxtFwSearch?.Text ?? "";
		bool flag = _fwDirection == 2;
		List<FwRuleRow> list = (from r in FirewallBlockerLogic.FilterOwn(_fwRules, _fwDirection, text)
			select new FwRuleRow(r)).ToList();
		foreach (FwRuleRow item in list)
		{
			item.ExtBlocked = _fwExtBlocked.Contains(FirewallBlockerLogic.NormalizePath(item.Location));
		}
		HashSet<string> hashSet = new HashSet<string>(list.Select((FwRuleRow r) => FirewallBlockerLogic.NormalizePath(r.Location)), StringComparer.OrdinalIgnoreCase);
		List<FwRuleRow> list2 = new List<FwRuleRow>();
		foreach (FirewallBlockerService.RunningApp fwApp in _fwApps)
		{
			if (!fwApp.System && !string.IsNullOrWhiteSpace(fwApp.ExePath) && !hashSet.Contains(FirewallBlockerLogic.NormalizePath(fwApp.ExePath)) && (text.Length <= 0 || fwApp.Name.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0 || fwApp.ExePath.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0))
			{
				list2.Add(new FwRuleRow(fwApp.Name, fwApp.ExePath)
				{
					ExtBlocked = _fwExtBlocked.Contains(FirewallBlockerLogic.NormalizePath(fwApp.ExePath))
				});
			}
		}
		List<FwRuleRow> list3 = list.Concat(list2.OrderBy((FwRuleRow r) => r.Name, StringComparer.CurrentCultureIgnoreCase)).ToList();
		if (text.Trim().Length > 0)
		{
			List<FwRuleRow> list4 = (from r in FirewallBlockerLogic.FilterOwn(_fwRules, _fwDirection, "")
				select new FwRuleRow(r)).ToList();
			HashSet<string> allCovered = new HashSet<string>(list4.Select((FwRuleRow r) => FirewallBlockerLogic.NormalizePath(r.Location)), StringComparer.OrdinalIgnoreCase);
			list4.AddRange(from a in _fwApps
				where !a.System && !string.IsNullOrWhiteSpace(a.ExePath) && !allCovered.Contains(FirewallBlockerLogic.NormalizePath(a.ExePath))
				select new FwRuleRow(a.Name, a.ExePath));
			HashSet<string> shown = new HashSet<string>(list3.Select((FwRuleRow r) => FirewallBlockerLogic.NormalizePath(r.Location)), StringComparer.OrdinalIgnoreCase);
			List<FwRuleRow> list5 = _aiFw.Apply(list4, list4.Where((FwRuleRow r) => !shown.Contains(FirewallBlockerLogic.NormalizePath(r.Location))), (FwRuleRow _) => false, text, () =>
			{
				ApplyFwFilter();
			});
			foreach (FwRuleRow item2 in list5)
			{
				item2.ExtBlocked = _fwExtBlocked.Contains(FirewallBlockerLogic.NormalizePath(item2.Location));
			}
			list3.AddRange(list5);
		}
		if (_fwActionFilter == 1)
		{
			list3 = list3.Where((FwRuleRow r) => r.FilterKind == 1).ToList();
		}
		else if (_fwActionFilter == 2)
		{
			list3 = list3.Where((FwRuleRow r) => r.FilterKind == 2).ToList();
		}
		LstFwRules.ItemsSource = list3;
		if (ChkFwSelectAll != null)
		{
			ChkFwSelectAll.IsChecked = false;
		}
		if (TxtFwListTitle != null)
		{
			int num = Enumerable.Count(list, (FwRuleRow r) => r.HasRule && r.Info.Action == 0);
			TxtFwListTitle.Text = (LanguageManager.IsEnglish ? ((flag ? "Apps (outbound)" : "Apps (inbound)") + " — " + num + " blocked · " + list3.Count + " apps (tick, then right-click):") : ((flag ? "Phần mềm (chiều đi)" : "Phần mềm (chiều đến)") + " — " + num + " đang chặn · " + list3.Count + " ứng dụng (tích chọn rồi chuột phải):"));
		}
		if (TxtFwEmptyHint != null)
		{
			TxtFwEmptyHint.Text = (string.IsNullOrWhiteSpace(text) ? "Không đọc được ứng dụng nào. Bấm “Làm mới”, hoặc “＋ Thêm ứng dụng...” / kéo thả tệp .exe vào đây." : "Không có ứng dụng nào khớp với ô tìm kiếm.");
			TxtFwEmptyHint.Visibility = ((list3.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private List<FirewallBlockerLogic.RuleInfo> FwSelectedTargets()
	{
		List<FirewallBlockerLogic.RuleInfo> list = (from r in (LstFwRules?.ItemsSource as IEnumerable<FwRuleRow>) ?? Enumerable.Empty<FwRuleRow>()
			where r.IsChecked && r.HasRule
			select r.Info).ToList();
		if (list.Count == 0 && LstFwRules != null)
		{
			list = (from r in LstFwRules.SelectedItems.OfType<FwRuleRow>()
				where r.HasRule
				select r.Info).ToList();
		}
		return list;
	}

	private List<string> FwSelectedPaths()
	{
		List<FwRuleRow> list = ((LstFwRules?.ItemsSource as IEnumerable<FwRuleRow>) ?? Enumerable.Empty<FwRuleRow>()).Where((FwRuleRow r) => r.IsChecked).ToList();
		if (list.Count == 0 && LstFwRules != null)
		{
			list = LstFwRules.SelectedItems.OfType<FwRuleRow>().ToList();
		}
		return FirewallBlockerLogic.DistinctExePaths(from r in list
			select r.Location into p
			where !string.IsNullOrWhiteSpace(p) && p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
			select p);
	}

	private void SetFwButtonsEnabled(bool on)
	{
		UIElement[] array = new UIElement[4] { PnlFwToolbar, BtnFwRefresh, BtnFwRefreshTop, TglFwWhitelist };
		foreach (UIElement uIElement in array)
		{
			if (uIElement != null)
			{
				uIElement.IsEnabled = on;
			}
		}
		if (HeroFirewall != null)
		{
			HeroFirewall.ActionEnabled = on && (_fwStatus == null || _fwStatus.ServiceRunning);
		}
	}

	private async Task FwRunAsync(string busyText, Func<string> work)
	{
		if (_fwBusy)
		{
			return;
		}
		if (!ElevationService.RequireAdmin())
		{
			ShowFluentAlert(this, FwL("Chặn ứng dụng (Firewall)", "Block apps (Firewall)"), FwL("Cần quyền Administrator", "Administrator rights required"), LanguageManager.T("elev.needadmin"));
			return;
		}
		_fwBusy = true;
		SetFwButtonsEnabled(on: false);
		SetFwStatus(busyText);
		Status(busyText);
		string msg = null;
		try
		{
			msg = await Task.Run(work);
		}
		catch (FirewallBlockerException ex)
		{
			Diag.Log("FirewallBlocker", "Warn", ex.Message, ex);
			ShowFluentAlert(this, "Chặn ứng dụng (Firewall)", "Không thực hiện được", ex.Message);
		}
		catch (Exception ex2)
		{
			Diag.Log("FirewallBlocker", "Error", busyText + " lỗi: " + Diag.Reason(ex2), ex2);
			string text = ((ex2 is UnauthorizedAccessException || ex2.HResult == -2147024891) ? "\n\nWindows từ chối quyền truy cập — hãy chạy CA05 bằng quyền Administrator." : "");
			ShowFluentAlert(this, "Chặn ứng dụng (Firewall)", "Có lỗi khi thao tác với Windows Firewall", Diag.Reason(ex2) + text);
		}
		finally
		{
			_fwBusy = false;
			SetFwButtonsEnabled(on: true);
		}
		await FwReloadAsync(msg);
		if (msg != null)
		{
			Status(msg);
		}
	}

	private List<string> FwSkipStoreApps(List<string> exePaths)
	{
		List<string> list = exePaths.Where(FirewallBlockerLogic.IsStoreAppPath).ToList();
		if (list.Count == 0)
		{
			return exePaths;
		}
		string text = string.Join("\n", list.Take(8).Select(Path.GetFileName)) + ((list.Count > 8) ? "\n…" : "");
		ShowFluentAlert(this, FwL("Chặn ứng dụng (Firewall)", "Block apps (Firewall)"), FwL($"Bỏ qua {list.Count} ứng dụng Microsoft Store", $"Skipped {list.Count} Microsoft Store apps"), FwL("Ứng dụng cài từ Microsoft Store (thư mục WindowsApps) KHÔNG chặn được bằng đường dẫn .exe — quy tắc kiểu này không có tác dụng, nên CA05 không tạo:\n\n", "Apps installed from Microsoft Store (WindowsApps folder) CANNOT be blocked by .exe path — such rules have no effect, so CA05 did not create them:\n\n") + text);
		return exePaths.Except(list, StringComparer.OrdinalIgnoreCase).ToList();
	}

	private Task FwBlockPathsAsync(List<string> exePaths, string sourceLabel)
	{
		exePaths = FwSkipStoreApps(exePaths);
		if (exePaths.Count == 0)
		{
			return Task.CompletedTask;
		}
		int dir = _fwDirection;
		string dirText = ((dir == 2) ? "chiều đi" : "chiều đến");
		return FwRunAsync("Đang tạo quy tắc chặn " + dirText + " cho " + exePaths.Count + " ứng dụng...", () =>
		{
			FirewallBlockerService.AddResult r = FirewallBlockerService.AddApplications(exePaths, dir, 0);
			string text = "✓ " + sourceLabel + ": đã tạo " + r.Added + " quy tắc chặn " + dirText + ((r.Updated > 0) ? (", cập nhật " + r.Updated + " quy tắc đã có") : "") + ".";
			if (r.Failed.Count > 0)
			{
				text = text + " ✗ Lỗi " + r.Failed.Count + " tệp (xem nhật ký).";
				Dispatcher.BeginInvoke((Action)(() =>
				{
					ShowFluentAlert(this, "Chặn ứng dụng (Firewall)", "Một số tệp chưa tạo được quy tắc", string.Join("\n", r.Failed.Take(8)) + ((r.Failed.Count > 8) ? "\n…" : ""));
				}));
			}
			return text;
		});
	}

	private async void FwAddApps_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
			{
				Title = FwL("Chọn ứng dụng (.exe) cần chặn truy cập mạng", "Choose apps (.exe) to block from the network"),
				Filter = FwL("Ứng dụng (*.exe)|*.exe", "Applications (*.exe)|*.exe"),
				Multiselect = true
			};
			if (openFileDialog.ShowDialog(this) == true)
			{
				List<string> list = FirewallBlockerLogic.DistinctExePaths(openFileDialog.FileNames);
				if (list.Count != 0)
				{
					await FwBlockPathsAsync(list, (list.Count == 1) ? Path.GetFileName(list[0]) : ("Thêm " + list.Count + " ứng dụng"));
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("FirewallBlocker", "Error", "Thêm ứng dụng lỗi: " + Diag.Reason(ex), ex);
			ShowFluentAlert(this, "Chặn ứng dụng (Firewall)", "Không thể thêm ứng dụng", ex.Message);
		}
	}

	private async void FwAddFolder_Click(object sender, RoutedEventArgs e)
	{
		_ = 1;
		try
		{
			OpenFolderDialog openFolderDialog = new OpenFolderDialog
			{
				Title = FwL("Chọn thư mục — chặn mọi tệp .exe bên trong", "Choose a folder — block every .exe inside")
			};
			if (openFolderDialog.ShowDialog(this) != true || string.IsNullOrWhiteSpace(openFolderDialog.FolderName))
			{
				return;
			}
			string folder = openFolderDialog.FolderName;
			bool recursive = ChkFwRecursive?.IsChecked.GetValueOrDefault() ?? false;
			SetFwStatus("Đang tìm tệp .exe trong " + folder + "...");
			List<string> list = await Task.Run(() => FirewallBlockerLogic.DistinctExePaths(FirewallBlockerService.FindExeInFolder(folder, recursive)));
			if (list.Count == 0)
			{
				SetFwStatus("Không tìm thấy tệp .exe nào trong thư mục đã chọn.");
				return;
			}
			string text = string.Join("\n", list.Take(10).Select(Path.GetFileName)) + ((list.Count > 10) ? ("\n… và " + (list.Count - 10) + " tệp khác") : "");
			if (!ShowFluentConfirm(this, "Chặn " + list.Count + " ứng dụng?", folder, "Tạo quy tắc CHẶN " + ((_fwDirection == 2) ? "chiều đi" : "chiều đến") + " cho các tệp sau:\n\n" + text, "Chặn " + list.Count + " tệp"))
			{
				SetFwStatus("Đã hủy.");
			}
			else
			{
				await FwBlockPathsAsync(list, "Thư mục " + Path.GetFileName(folder.TrimEnd('\\')));
			}
		}
		catch (Exception ex)
		{
			Diag.Log("FirewallBlocker", "Error", "Thêm thư mục lỗi: " + Diag.Reason(ex), ex);
			ShowFluentAlert(this, "Chặn ứng dụng (Firewall)", "Không thể thêm thư mục", ex.Message);
		}
	}

	private async void FwScanRunning_Click(object sender, RoutedEventArgs e)
	{
		using (ActivityScope())
		{
			await FwReloadAsync("✓ Đã quét lại ứng dụng đang chạy và cập nhật trạng thái chặn.");
		}
	}

	private void FwActionFilter_Checked(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { Tag: string tag })
		{
			_fwActionFilter = ((tag == "blocked") ? 1 : ((tag == "allowed") ? 2 : 0));
			ApplyFwFilter();
		}
	}

	private void FwList_DragOver(object sender, System.Windows.DragEventArgs e)
	{
		e.Effects = ((e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop) && !_fwBusy) ? System.Windows.DragDropEffects.Copy : System.Windows.DragDropEffects.None);
		e.Handled = true;
	}

	private async void FwList_Drop(object sender, System.Windows.DragEventArgs e)
	{
		_ = 1;
		try
		{
			e.Handled = true;
			if (_fwBusy)
			{
				return;
			}
			object data = e.Data.GetData(System.Windows.DataFormats.FileDrop);
			string[] dropped = data as string[];
			if (dropped != null && dropped.Length != 0)
			{
				bool recursive = ChkFwRecursive?.IsChecked.GetValueOrDefault() ?? false;
				List<string> list = await Task.Run(() => FirewallBlockerService.ExpandDroppedPaths(dropped, recursive));
				if (list.Count == 0)
				{
					SetFwStatus("Không có tệp .exe nào trong các mục vừa kéo thả.");
				}
				else
				{
					await FwBlockPathsAsync(list, (list.Count == 1) ? Path.GetFileName(list[0]) : ("Kéo thả " + list.Count + " ứng dụng"));
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("FirewallBlocker", "Error", "Kéo thả lỗi: " + Diag.Reason(ex), ex);
			SetFwStatus("Lỗi khi kéo thả: " + ex.Message);
		}
	}

	private bool FwRequireSelection(List<FirewallBlockerLogic.RuleInfo> targets)
	{
		if (targets.Count > 0)
		{
			return true;
		}
		ShowFluentAlert(this, "Chặn ứng dụng (Firewall)", "Chưa chọn quy tắc nào", "Hãy tích ô ở đầu dòng (hoặc bấm chọn dòng) trong danh sách rồi thử lại.", isWarning: false);
		return false;
	}

	private async void FwRemove_Click(object sender, RoutedEventArgs e)
	{
		List<FirewallBlockerLogic.RuleInfo> targets = FwSelectedTargets();
		if (!FwRequireSelection(targets))
		{
			return;
		}
		string text = string.Join("\n", from t in targets.Take(10)
			select t.Name) + ((targets.Count > 10) ? "\n…" : "");
		int count = targets.Count;
		if (ShowFluentConfirm(this, FwL($"Xóa {count} quy tắc?", $"Delete {count} rules?"), FwL("Chặn ứng dụng (Firewall)", "Block apps (Firewall)"), FwL("Các quy tắc sau sẽ bị xóa khỏi Windows Firewall (ứng dụng sẽ lại được kết nối theo mặc định):\n\n", "These rules will be deleted from Windows Firewall (the apps can connect again by default):\n\n") + text, FwL("Xóa quy tắc", "Delete Rules"), isDanger: true))
		{
			await FwRunAsync(FwL($"Đang xóa {count} quy tắc...", $"Deleting {count} rules..."), () =>
			{
				int num = FirewallBlockerService.RemoveRules(targets);
				return FwCountMsg(num, targets.Count, $"Đã xóa {num} quy tắc.", $"Removed {num} rules.");
			});
		}
	}

	private static string FwCountMsg(int n, int total, string vi, string en)
	{
		if (n < total)
		{
			return "⚠ " + FwL(vi, en) + FwL($" Lỗi {total - n}/{total} quy tắc (xem nhật ký).", $" {total - n}/{total} rules failed (see log).");
		}
		return "✓ " + FwL(vi, en);
	}

	private async void FwUnblockAll_Click(object sender, RoutedEventArgs e)
	{
		List<FirewallBlockerLogic.RuleInfo> blocks = (_fwRules ?? new List<FirewallBlockerLogic.RuleInfo>()).Where((FirewallBlockerLogic.RuleInfo r) => r.Action == 0).ToList();
		if (blocks.Count == 0)
		{
			ShowFluentAlert(this, "Chặn ứng dụng (Firewall)", "Không có quy tắc nào đang chặn", "Hiện không có quy tắc nào đang ở trạng thái Chặn.", isWarning: false);
		}
		else if (ShowFluentConfirm(this, "Bỏ chặn tất cả?", "Chặn ứng dụng (Firewall)", "Đổi TẤT CẢ " + blocks.Count + " quy tắc đang CHẶN sang CHO PHÉP — các ứng dụng kết nối mạng lại bình thường, nhưng vẫn GIỮ quy tắc trong danh sách để bạn chặn lại sau nếu cần.", "Bỏ chặn tất cả"))
		{
			await FwRunAsync("Đang bỏ chặn " + blocks.Count + " rule...", () =>
			{
				int num = FirewallBlockerService.SetAction(blocks, 1);
				return FwCountMsg(num, blocks.Count, $"Đã bỏ chặn {num} quy tắc (chuyển sang Cho phép).", $"Unblocked {num} rules (switched to Allow).");
			});
		}
	}

	private async void FwResetAll_Click(object sender, RoutedEventArgs e)
	{
		List<FirewallBlockerLogic.RuleInfo> all = _fwRules ?? new List<FirewallBlockerLogic.RuleInfo>();
		bool wlOn = _fwStatus != null && _fwStatus.WhitelistActive;
		if (all.Count == 0 && !wlOn)
		{
			ShowFluentAlert(this, "Chặn ứng dụng (Firewall)", "Chưa có gì để đặt lại", "Chưa có quy tắc nào do CA05 tạo và Danh sách trắng cũng đang tắt — đã là mặc định rồi.", isWarning: false);
		}
		else
		{
			if (!ShowFluentConfirm(this, "Về mặc định — xóa TẤT CẢ quy tắc?", "Chặn ứng dụng (Firewall)", "Thao tác này XÓA TẤT CẢ " + all.Count + " quy tắc do CA05 tạo (cả chiều đi lẫn chiều đến)" + (wlOn ? " và TẮT chế độ Danh sách trắng" : "") + ".\n\nSau khi xong: mọi ứng dụng kết nối mạng BÌNH THƯỜNG trở lại như mặc định Windows. Quy tắc do Windows / phần mềm khác tạo KHÔNG bị ảnh hưởng.", "Xóa tất cả quy tắc", isDanger: true))
			{
				return;
			}
			await FwRunAsync("Đang đặt Firewall về mặc định...", () =>
			{
				int num = ((all.Count > 0) ? FirewallBlockerService.RemoveRules(all) : 0);
				string text = "";
				bool flag = false;
				try
				{
					if (wlOn)
					{
						FirewallBlockerService.DisableWhitelist();
						text = FwL(" · đã tắt Danh sách trắng", " · whitelist turned off");
					}
				}
				catch (Exception ex)
				{
					flag = true;
					Diag.Log("FirewallBlocker", "Warn", "Tắt danh sách trắng khi đặt lại lỗi: " + Diag.Reason(ex), ex);
				}
				return (num >= all.Count && !flag) ? ("✓ " + FwL($"Đã về mặc định: xóa {num} quy tắc CA05", $"Back to default: removed {num} CA05 rules") + text + FwL(". Mọi ứng dụng kết nối mạng bình thường trở lại.", ". All apps can use the network normally again.")) : ("⚠ " + FwL($"Chưa về mặc định hết: xóa {num}/{all.Count} quy tắc CA05", $"Not fully reset: removed {num}/{all.Count} CA05 rules") + text + (flag ? FwL(" · KHÔNG tắt được Danh sách trắng", " · could NOT turn off the whitelist") : "") + FwL(" (xem nhật ký).", " (see log)."));
			});
		}
	}

	private async void FwEnable_Click(object sender, RoutedEventArgs e)
	{
		List<FirewallBlockerLogic.RuleInfo> targets = FwSelectedTargets();
		if (FwRequireSelection(targets))
		{
			await FwRunAsync("Đang bật " + targets.Count + " rule...", () =>
			{
				int num = FirewallBlockerService.SetEnabled(targets, enabled: true);
				return FwCountMsg(num, targets.Count, $"Đã bật {num} quy tắc.", $"Enabled {num} rules.");
			});
		}
	}

	private async void FwDisable_Click(object sender, RoutedEventArgs e)
	{
		List<FirewallBlockerLogic.RuleInfo> targets = FwSelectedTargets();
		if (FwRequireSelection(targets))
		{
			await FwRunAsync("Đang tắt " + targets.Count + " rule...", () =>
			{
				int num = FirewallBlockerService.SetEnabled(targets, enabled: false);
				return FwCountMsg(num, targets.Count, $"Đã tắt {num} quy tắc (ứng dụng không còn bị quy tắc này tác động).", $"Disabled {num} rules (the app is no longer affected by them).");
			});
		}
	}

	private async void FwSetAllow_Click(object sender, RoutedEventArgs e)
	{
		List<string> paths = FwSelectedPaths();
		if (paths.Count == 0)
		{
			ShowFluentAlert(this, "Chặn ứng dụng (Firewall)", "Chưa chọn ứng dụng nào", "Hãy tích ô ở đầu dòng ứng dụng muốn cho phép.", isWarning: false);
			return;
		}
		int dir = _fwDirection;
		await FwRunAsync("Đang cho phép " + paths.Count + " ứng dụng ra mạng...", () =>
		{
			FirewallBlockerService.AddResult addResult = FirewallBlockerService.AddApplications(paths, dir, 1);
			return "✓ Đã cho phép " + (addResult.Added + addResult.Updated) + " ứng dụng ra mạng" + ((addResult.Failed.Count > 0) ? (" · ✗ lỗi " + addResult.Failed.Count) : "") + ".";
		});
	}

	private async void FwSetBlock_Click(object sender, RoutedEventArgs e)
	{
		List<string> list = FwSelectedPaths();
		if (list.Count == 0)
		{
			ShowFluentAlert(this, "Chặn ứng dụng (Firewall)", "Chưa chọn ứng dụng nào", "Hãy tích ô ở đầu dòng ứng dụng muốn chặn mạng.", isWarning: false);
		}
		else
		{
			await FwBlockPathsAsync(list, (list.Count == 1) ? Path.GetFileName(list[0]) : ("Chặn " + list.Count + " ứng dụng"));
		}
	}

	private Task FwBlockBothAsync(List<string> exePaths, string label)
	{
		exePaths = FwSkipStoreApps(exePaths);
		if (exePaths.Count == 0)
		{
			return Task.CompletedTask;
		}
		return FwRunAsync("Đang chặn cả 2 chiều (ra + vào) cho " + exePaths.Count + " ứng dụng...", () =>
		{
			FirewallBlockerService.AddResult addResult = FirewallBlockerService.AddApplications(exePaths, 2, 0);
			FirewallBlockerService.AddResult addResult2 = FirewallBlockerService.AddApplications(exePaths, 1, 0);
			int num = addResult.Failed.Count + addResult2.Failed.Count;
			return "✓ " + label + ": đã chặn RA + VÀO mạng cho " + exePaths.Count + " ứng dụng" + ((num > 0) ? (" · ✗ lỗi " + num) : "") + ".";
		});
	}

	private async void FwCtxBlock_Click(object sender, RoutedEventArgs e)
	{
		List<string> list = FwSelectedPaths();
		if (list.Count == 0)
		{
			ShowFluentAlert(this, "Chặn ứng dụng (Firewall)", "Chưa chọn ứng dụng nào", "Chuột phải vào một ứng dụng trong danh sách rồi chọn lại.", isWarning: false);
		}
		else
		{
			await FwBlockBothAsync(list, (list.Count == 1) ? Path.GetFileName(list[0]) : ("Chặn " + list.Count + " ứng dụng"));
		}
	}

	private async void FwCtxUnblock_Click(object sender, RoutedEventArgs e)
	{
		List<string> paths = FwSelectedPaths();
		if (paths.Count == 0)
		{
			ShowFluentAlert(this, "Chặn ứng dụng (Firewall)", "Chưa chọn ứng dụng nào", "Chuột phải vào một ứng dụng trong danh sách rồi chọn lại.", isWarning: false);
			return;
		}
		List<FirewallBlockerLogic.RuleInfo> blocks = (_fwRules ?? new List<FirewallBlockerLogic.RuleInfo>()).Where((FirewallBlockerLogic.RuleInfo r) => r.Action == 0 && paths.Any((string p) => FirewallBlockerLogic.PathsEqual(p, r.ApplicationName))).ToList();
		bool whitelist = _fwStatus?.WhitelistActive ?? false;
		await FwRunAsync(FwL($"Đang mở chặn {paths.Count} ứng dụng...", $"Unblocking {paths.Count} apps..."), () =>
		{
			int num = ((blocks.Count > 0) ? FirewallBlockerService.RemoveRules(blocks) : 0);
			int num2 = blocks.Count - num;
			string text = "";
			if (whitelist)
			{
				FirewallBlockerService.AddResult addResult = FirewallBlockerService.AddApplications(paths, 2, 1);
				num2 += addResult.Failed.Count;
				text = FwL($", cho phép chiều đi {addResult.Added + addResult.Updated} ứng dụng (đang bật Danh sách trắng)", $", allowed outbound for {addResult.Added + addResult.Updated} apps (whitelist is on)");
			}
			return (blocks.Count == 0 && !whitelist) ? FwL("Các ứng dụng đã chọn không có quy tắc Chặn nào của CA05 — không có gì để mở.", "The selected apps have no CA05 Block rule — nothing to unblock.") : (((num2 == 0) ? "✓ " : "⚠ ") + FwL($"Mở chặn {paths.Count} ứng dụng: gỡ {num} quy tắc Chặn của CA05", $"Unblocked {paths.Count} apps: removed {num} CA05 Block rules") + text + ((num2 > 0) ? FwL($" · ✗ lỗi {num2} (xem nhật ký)", $" · ✗ {num2} failed (see log)") : "") + ".");
		});
	}

	private async void FwDeepBlock_Click(object sender, RoutedEventArgs e)
	{
		_ = 1;
		try
		{
			List<string> source = FwSelectedPaths();
			List<string> folders = (from d in source.Select(Path.GetDirectoryName)
				where !string.IsNullOrWhiteSpace(d) && Directory.Exists(d)
				select d).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			if (folders.Count == 0)
			{
				ShowFluentAlert(this, "Chặn nâng cao", "Chưa chọn được thư mục cài", "Chuột phải vào một ứng dụng có đường dẫn .exe hợp lệ (không phải app trong Windows Store) rồi chọn lại.", isWarning: false);
				return;
			}
			SetFwStatus("Đang liệt kê tệp .exe trong " + folders.Count + " thư mục cài...");
			List<string> list = await Task.Run(() =>
			{
				List<string> list2 = new List<string>();
				foreach (string item in folders)
				{
					list2.AddRange(FirewallBlockerService.FindExeInFolder(item, recursive: true));
				}
				return FirewallBlockerLogic.DistinctExePaths(list2);
			});
			if (list.Count == 0)
			{
				SetFwStatus("Không tìm thấy tệp .exe nào trong thư mục cài.");
				return;
			}
			string text = string.Join("\n", list.Take(12).Select(Path.GetFileName)) + ((list.Count > 12) ? ("\n… và " + (list.Count - 12) + " tệp khác") : "");
			if (!ShowFluentConfirm(this, "Chặn nâng cao " + list.Count + " tệp?", "Chặn CẢ thư mục cài & service", "⚠ CÓ THỂ CHẶN NHẦM tệp không liên quan — chỉ dùng khi bạn hiểu rõ.\n\nSẽ chặn kết nối đi và đến của " + list.Count + " tệp .exe trong thư mục cài đặt, kể cả tệp thực thi của dịch vụ nằm trong thư mục đó.\n\n" + text, "Chặn " + list.Count + " tệp", isDanger: true))
			{
				SetFwStatus("Đã hủy.");
			}
			else
			{
				await FwBlockBothAsync(list, (folders.Count == 1) ? ("Chặn nâng cao: " + Path.GetFileName(folders[0].TrimEnd('\\'))) : ("Chặn nâng cao " + folders.Count + " thư mục"));
			}
		}
		catch (Exception ex)
		{
			Diag.Log("FirewallBlocker", "Error", "Chặn nâng cao lỗi: " + Diag.Reason(ex), ex);
			ShowFluentAlert(this, "Chặn nâng cao", "Không thực hiện được", ex.Message);
		}
	}

	private void FwRuleHelp_Click(object sender, RoutedEventArgs e)
	{
		ShowFluentAlert(this, FwL("Quy tắc tường lửa", "Firewall Rules"), FwL("Chiều kết nối và cách quản lý quy tắc", "Connection directions and rule management"), FwL("• Chiều đi áp dụng khi ứng dụng khởi tạo kết nối mạng.\n• Chiều đến áp dụng khi thiết bị khác kết nối vào ứng dụng.\n• Chặn cả hai chiều áp dụng cho cả kết nối đi và đến.\n\nChặn tạo quy tắc mới. Tắt quy tắc tạm ngưng hiệu lực để có thể bật lại. Xóa quy tắc gỡ quy tắc khỏi Tường lửa Windows.\n\nChặn nâng cao tạo quy tắc hai chiều cho các tệp .exe trong thư mục cài đặt. Hãy xem trước danh sách để tránh chặn nhầm.", "• Outbound rules apply when the app starts a network connection.\n• Inbound rules apply when another device connects to the app.\n• Blocking both directions applies to outbound and inbound connections.\n\nBlock creates a new rule. Disable suspends a rule so you can enable it again. Delete removes the rule from Windows Firewall.\n\nAdvanced Block creates inbound and outbound rules for executables in the installation folder. Review the list to avoid blocking unrelated files."), isWarning: false);
	}

	private void FwList_RightClick(object sender, MouseButtonEventArgs e)
	{
		try
		{
			if (!((LstFwRules?.ItemsSource as IEnumerable<FwRuleRow>) ?? Enumerable.Empty<FwRuleRow>()).Any((FwRuleRow r) => r.IsChecked))
			{
				DependencyObject dependencyObject = e.OriginalSource as DependencyObject;
				while (dependencyObject != null && !(dependencyObject is DataGridRow))
				{
					dependencyObject = VisualTreeHelper.GetParent(dependencyObject);
				}
				if (dependencyObject is DataGridRow { IsSelected: false } dataGridRow)
				{
					LstFwRules.SelectedItems.Clear();
					dataGridRow.IsSelected = true;
				}
			}
		}
		catch
		{
		}
	}

	private void FwOpenLocation_Click(object sender, RoutedEventArgs e)
	{
		IEnumerable<string> checkedLocations = from r in (LstFwRules?.ItemsSource as IEnumerable<FwRuleRow>) ?? Enumerable.Empty<FwRuleRow>()
			where r.IsChecked
			select r.Location;
		System.Windows.Controls.DataGrid lstFwRules = LstFwRules;
		string text = FirewallBlockerLogic.PickOpenLocation(checkedLocations, (lstFwRules != null) ? (from r in lstFwRules.SelectedItems.OfType<FwRuleRow>()
			select r.Location) : null);
		if (text == null)
		{
			ShowFluentAlert(this, L("Mở vị trí tệp", "Open File Location"), L("Chưa chọn ứng dụng nào", "No app selected"), L("Hãy tích ô ở đầu dòng (hoặc bấm chọn dòng) trong danh sách rồi thử lại.", "Tick the box at the start of a row (or select a row) in the list, then try again."), isWarning: false);
		}
		else
		{
			FwOpenLocation(text);
		}
	}

	private void FwOpenLocation(string path)
	{
		try
		{
			FirewallBlockerService.OpenFileLocation(path);
		}
		catch (Exception ex)
		{
			Diag.Log("FirewallBlocker", "Warn", "Mở vị trí tệp lỗi: " + Diag.Reason(ex), ex);
			ShowFluentAlert(this, "Mở vị trí tệp", "Không mở được", ex.Message);
		}
	}

	private void FwList_DoubleClick(object sender, MouseButtonEventArgs e)
	{
		DependencyObject dependencyObject = e.OriginalSource as DependencyObject;
		while (dependencyObject != null && !(dependencyObject is DataGridRow))
		{
			if (dependencyObject is DataGridColumnHeader || dependencyObject is System.Windows.Controls.Primitives.ScrollBar)
			{
				return;
			}
			dependencyObject = ((dependencyObject is Visual || dependencyObject is Visual3D) ? VisualTreeHelper.GetParent(dependencyObject) : LogicalTreeHelper.GetParent(dependencyObject));
		}
		if (dependencyObject is DataGridRow dataGridRow && dataGridRow.Item is FwRuleRow fwRuleRow)
		{
			FwOpenLocation(fwRuleRow.Location);
		}
	}

	private void FwSelectAll_Click(object sender, RoutedEventArgs e)
	{
		bool isChecked = ChkFwSelectAll?.IsChecked.GetValueOrDefault() ?? false;
		foreach (FwRuleRow item in (LstFwRules?.ItemsSource as IEnumerable<FwRuleRow>) ?? Enumerable.Empty<FwRuleRow>())
		{
			item.IsChecked = isChecked;
		}
	}

	private void FwSearch_TextChanged(object sender, TextChangedEventArgs e)
	{
		ApplyFwFilter();
	}

	private void FwTab_Checked(object sender, RoutedEventArgs e)
	{
		_fwDirection = ((sender == TabFwIn) ? 1 : 2);
		ApplyFwFilter();
	}

	private async void FwRefresh_Click(object sender, RoutedEventArgs e)
	{
		using (ActivityScope())
		{
			await FwReloadAsync(null);
		}
	}

	private void FwLayout_SizeChanged(object sender, SizeChangedEventArgs e)
	{
		FwRelayout();
	}

	private void FwRelayout()
	{
		try
		{
			if (PageFirewall == null || FwLayoutRoot == null || PageFirewall.Visibility != Visibility.Visible)
			{
				return;
			}
			double num = PageFirewall.ViewportHeight;
			if (!(num > 0.0))
			{
				num = PageFirewall.ActualHeight;
			}
			if (num > 0.0)
			{
				double num2 = Outer(HeroFirewall) + Outer(PnlFwTop) + Outer(PnlFwStatus);
				double num3 = ((FwGridHost != null && PnlFwDrop != null && PnlFwDrop.ActualHeight > 0.0) ? Math.Max(0.0, Outer(PnlFwDrop) - FwGridHost.ActualHeight) : 60.0);
				Thickness margin = FwLayoutRoot.Margin;
				double num4 = Math.Floor(Math.Max(num - margin.Top - margin.Bottom, num2 + num3 + 220.0));
				if (double.IsNaN(FwLayoutRoot.Height) || Math.Abs(FwLayoutRoot.Height - num4) > 0.5)
				{
					FwLayoutRoot.Height = num4;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Firewall.Relayout", ex);
		}
		static double Outer(FrameworkElement fe)
		{
			if (fe != null && fe.Visibility != Visibility.Collapsed)
			{
				return fe.ActualHeight + fe.Margin.Top + fe.Margin.Bottom;
			}
			return 0.0;
		}
	}

	private void FwDetails_Click(object sender, RoutedEventArgs e)
	{
		bool flag = TglFwDetails?.IsChecked.GetValueOrDefault() ?? false;
		if (PnlFwDetails != null)
		{
			PnlFwDetails.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (TglFwDetails != null)
		{
			TglFwDetails.Content = (flag ? "Thu gọn ▴" : "Chi tiết ▾");
		}
		if (!flag || PnlFwStatus == null)
		{
			return;
		}
		Dispatcher.BeginInvoke((Action)(() =>
		{
			try
			{
				PnlFwStatus.BringIntoView();
			}
			catch
			{
			}
		}), DispatcherPriority.Loaded);
	}

	private void FwOpenWfMsc_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			FirewallBlockerService.OpenAdvancedFirewall();
		}
		catch (Exception ex)
		{
			Diag.Log("FirewallBlocker", "Warn", "Mở wf.msc lỗi: " + Diag.Reason(ex), ex);
			ShowFluentAlert(this, "Windows Firewall nâng cao", "Không mở được wf.msc", ex.Message);
		}
	}

	private async void FwWhitelist_Click(object sender, RoutedEventArgs e)
	{
		_ = 1;
		try
		{
			bool flag = TglFwWhitelist?.IsChecked.GetValueOrDefault() ?? false;
			bool flag2 = _fwStatus?.WhitelistActive ?? false;
			if (TglFwWhitelist != null)
			{
				TglFwWhitelist.IsChecked = flag2;
			}
			if (flag == flag2)
			{
				return;
			}
			if (flag)
			{
				if (ShowFluentConfirm(this, "Bật chế độ danh sách trắng?", "Mặc định CHẶN mọi kết nối chiều đi", "Windows Firewall sẽ chặn TẤT CẢ ứng dụng kết nối ra ngoài ở cả 3 hồ sơ (Domain / Private / Public), trừ các ứng dụng có quy tắc “Cho phép”.\n\n• Trình duyệt, Zalo, Windows Update, phần mềm diệt virus… có thể mất mạng ngay lập tức nếu chưa có quy tắc Cho phép (hiện có " + Enumerable.Count(_fwRules, (FirewallBlockerLogic.RuleInfo r) => r.Enabled && r.Direction == 2 && r.Action == 1) + " quy tắc Cho phép chiều đi của CA05; quy tắc cho phép sẵn có của Windows vẫn có hiệu lực).\n• Cài đặt gốc được sao lưu vào HKLM\\SOFTWARE\\HNQA\\LapCheck\\FirewallBlocker; tắt chế độ này để khôi phục.\n\nMẹo: thêm ứng dụng cần dùng mạng rồi bấm “✓ Cho phép” trước khi bật.", "Bật danh sách trắng", isDanger: true))
				{
					await FwRunAsync("Đang bật chế độ danh sách trắng...", () =>
					{
						FirewallBlockerService.EnableWhitelist();
						return "✓ Đã bật danh sách trắng: chỉ ứng dụng có quy tắc Cho phép mới kết nối ra ngoài được.";
					});
				}
			}
			else
			{
				await FwRunAsync("Đang tắt chế độ danh sách trắng...", () =>
				{
					FirewallBlockerService.DisableWhitelist();
					return "✓ Đã tắt danh sách trắng và khôi phục hành động chiều đi mặc định ban đầu.";
				});
			}
		}
		catch (Exception ex)
		{
			Diag.Log("FirewallBlocker", "Error", "Thao tác danh sách trắng lỗi: " + Diag.Reason(ex), ex);
			ShowFluentAlert(this, "Chặn ứng dụng (Firewall)", "Lỗi danh sách trắng", ex.Message);
		}
	}

	internal bool BlockLockedNav(object sender, string tag)
	{
		if (!(sender is ToggleButton toggleButton))
		{
			return false;
		}
		string featureId = LicFeatureId(tag);
		FeatureState s;
		try
		{
			s = ShopLicenseService.Instance.StateOf(featureId);
		}
		catch (Exception ex)
		{
			Diag.Silent("Tools.NavLic", ex);
			s = FeatureState.Locked;
		}
		if (true)
		{
			_lastAllowedNav = toggleButton;
			return false;
		}
		ToggleButton back = _lastAllowedNav ?? (FindName("NavTray") as ToggleButton);
		if (back == null || back == toggleButton)
		{
			return false;
		}
		if (_lastAllowedNav != null)
		{
			ShopLicenseUi.EnsureAllowed(this, featureId);
		}
		Dispatcher.BeginInvoke((Action)(() =>
		{
			try
			{
				back.IsChecked = true;
			}
			catch (Exception ex2)
			{
				Diag.Silent("Tools.NavBack", ex2);
			}
		}));
		return true;
	}

	private static string LicFeatureId(string tag)
	{
		return ShopFeatureCatalog.ToolsPageFeatureId((tag == "BitLocker" || tag == "Defender") ? "Repair" : tag);
	}

	internal void InitLicenseLocks()
	{
		if (_licInit)
		{
			return;
		}
		_licInit = true;
		Action onChanged = () =>
		{
			try
			{
				Dispatcher.BeginInvoke(new Action(ApplyAllLicenseLocks));
			}
			catch (Exception ex2)
			{
				Diag.Silent("Tools.LicChanged", ex2);
			}
		};
		try
		{
			ShopLicenseService.Instance.Changed += onChanged;
		}
		catch (Exception ex)
		{
			Diag.Silent("Tools.LicHook", ex);
		}
		Closed += (object? s, EventArgs e) =>
		{
			try
			{
				ShopLicenseService.Instance.Changed -= onChanged;
			}
			catch (Exception)
			{
			}
		};
		Loaded += (object s, RoutedEventArgs e) =>
		{
			ApplyAllLicenseLocks();
		};
		ApplyAllLicenseLocks();
	}

	private void ApplyAllLicenseLocks()
	{
		try
		{
			string[] licPageTags = LicPageTags;
			foreach (string text in licPageTags)
			{
				if (FindName("Page" + text) is FrameworkElement pageRoot)
				{
					ApplyPageLock(text, pageRoot);
				}
				UpdateNavLockBadge(FindName("Nav" + text) as ContentControl, LicFeatureId(text), onAccent: false);
			}
			if (FindName("PageDuplicate") is FrameworkElement pageRoot2)
			{
				ApplyPageLock("Duplicate", pageRoot2);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Tools.LicApplyAll", ex);
		}
	}

	internal void ApplyPageLock(string tag, FrameworkElement pageRoot)
	{
		if (pageRoot == null || string.IsNullOrWhiteSpace(tag))
		{
			return;
		}
		try
		{
			string fid = LicFeatureId(tag);
			ShopLicenseService instance = ShopLicenseService.Instance;
			FeatureState featureState = instance.StateOf(fid);
			bool flag = false;
			if (!_licPages.TryGetValue(pageRoot, out var info))
			{
				if (!flag)
				{
					return;
				}
				info = new PageLockInfo
				{
					OrigMargin = pageRoot.Margin
				};
				info.Content = ((pageRoot is ScrollViewer { Content: UIElement content }) ? content : pageRoot);
				info.OrigOpacity = info.Content.Opacity;
				_licPages[pageRoot] = info;
			}
			if (!flag)
			{
				RemoveBanner(pageRoot, info);
				info.Content.IsEnabled = true;
				info.Content.Opacity = info.OrigOpacity;
				info.State = featureState;
				return;
			}
			info.Content.IsEnabled = false;
			info.Content.Opacity = Math.Min(info.OrigOpacity, 0.55);
			string text = instance.MessageFor(fid);
			if (info.Banner != null && info.State == featureState && info.Msg == text)
			{
				return;
			}
			RemoveBanner(pageRoot, info);
			info.State = featureState;
			info.Msg = text;
			Border banner = ShopLicenseUi.BuildLockBanner(featureState, text, () =>
			{
				ShopLicenseUi.RecheckWithFeedback(this, fid);
			});
			banner.VerticalAlignment = VerticalAlignment.Top;
			banner.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
			banner.Margin = new Thickness(24.0, 12.0, 24.0, 0.0);
			System.Windows.Controls.Panel.SetZIndex(banner, 50);
			if (pageRoot.Parent is System.Windows.Controls.Panel panel)
			{
				Grid.SetRow(banner, Grid.GetRow(pageRoot));
				Grid.SetColumn(banner, Grid.GetColumn(pageRoot));
				Grid.SetRowSpan(banner, Grid.GetRowSpan(pageRoot));
				Grid.SetColumnSpan(banner, Grid.GetColumnSpan(pageRoot));
				banner.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("Visibility")
				{
					Source = pageRoot
				});
				panel.Children.Add(banner);
				info.Banner = banner;
				FrameworkElement pr = pageRoot;
				Thickness orig = info.OrigMargin;
				banner.SizeChanged += (object s, SizeChangedEventArgs e) =>
				{
					if (info.Banner == banner)
					{
						double num = ((banner.ActualHeight > 0.0) ? (banner.ActualHeight + banner.Margin.Top + 6.0) : 0.0);
						if (num > 0.0)
						{
							pr.Margin = new Thickness(orig.Left, Math.Max(orig.Top, num), orig.Right, orig.Bottom);
						}
					}
				};
			}
			else
			{
				pageRoot.ToolTip = text;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Tools.LicApplyPage", ex);
		}
	}

	private static void RemoveBanner(FrameworkElement pageRoot, PageLockInfo info)
	{
		if (info.Banner == null)
		{
			return;
		}
		try
		{
			BindingOperations.ClearBinding(info.Banner, UIElement.VisibilityProperty);
			if (info.Banner.Parent is System.Windows.Controls.Panel panel)
			{
				panel.Children.Remove(info.Banner);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Tools.LicRemoveBanner", ex);
		}
		info.Banner = null;
		pageRoot.Margin = info.OrigMargin;
	}

	private static void UpdateNavLockBadge(ContentControl nav, string featureId, bool onAccent)
	{
		if (nav == null)
		{
			return;
		}
		try
		{
			FeatureState featureState = ShopLicenseService.Instance.StateOf(featureId);
			bool flag = false;
			System.Windows.Controls.Panel panel = nav.Content as System.Windows.Controls.Panel;
			if (panel is Grid grid)
			{
				panel = null;
				foreach (object child in grid.Children)
				{
					if (child is StackPanel { Orientation: System.Windows.Controls.Orientation.Horizontal } stackPanel)
					{
						panel = stackPanel;
						break;
					}
				}
			}
			if (panel == null)
			{
				return;
			}
			TextBlock textBlock = null;
			foreach (object child2 in panel.Children)
			{
				if (child2 is TextBlock textBlock2 && object.Equals(textBlock2.Tag, "ShopLicLockBadge"))
				{
					textBlock = textBlock2;
					break;
				}
			}
			if (!flag)
			{
				if (textBlock != null)
				{
					panel.Children.Remove(textBlock);
				}
				return;
			}
			if (textBlock == null)
			{
				textBlock = new TextBlock
				{
					Tag = "ShopLicLockBadge",
					Text = "\ue72e",
					FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
					FontSize = 11.0,
					Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center
				};
				if (onAccent)
				{
					textBlock.Foreground = Brushes.White;
				}
				panel.Children.Add(textBlock);
			}
			if (!onAccent)
			{
				textBlock.SetResourceReference(TextBlock.ForegroundProperty, (featureState == FeatureState.Off) ? "ErrBrush" : "WarnBrush");
			}
			textBlock.ToolTip = ((featureState == FeatureState.Off) ? L("Tính năng đang tạm ngưng", "Feature temporarily disabled") : L("Cần bản quyền CA05", "CA05 license required"));
		}
		catch (Exception ex)
		{
			Diag.Silent("Tools.LicNavBadge", ex);
		}
	}

	private void RefreshLunarPage()
	{
		try
		{
			bool flag = LunarClockHost.IsInstalled();
			bool flag2 = LunarClockHost.IsRunning();
			bool takeover = LunarClockHost.Takeover;
			if (flag && !flag2 && !_lunarHealing)
			{
				_lunarHealing = true;
				Task.Run((Func<bool>)LunarClockHost.EnsureRunningIfInstalled).ContinueWith((Task<bool> _) => Dispatcher.BeginInvoke((Action)(() =>
				{
					RefreshLunarPage();
					_lunarHealing = false;
				})));
			}
			HeroKind kind;
			string text;
			if ((flag | flag2) && !takeover)
			{
				kind = HeroKind.Partial;
				text = L("Đang chạy nền để nhắc ngày giỗ / sinh nhật. Bấm Cài để bấm đồng hồ thanh tác vụ cũng mở lịch âm.", "Running in the background for date reminders. Click Install so the taskbar clock also opens the lunar calendar.");
			}
			else if (flag & flag2)
			{
				kind = HeroKind.Locked;
				text = L("Đã cài và đang chạy. Bấm đồng hồ thanh tác vụ để xem lịch âm. Tự chạy cùng Windows.", "Installed and running. Click the taskbar clock to see the lunar calendar. Starts with Windows.");
			}
			else if (flag)
			{
				kind = HeroKind.Partial;
				text = L("Đã cài nhưng chưa chạy (sẽ chạy ở lần đăng nhập sau). Bấm Cài để bật ngay.", "Installed but not running (it will start at next sign-in). Click Install to start it now.");
			}
			else if (flag2)
			{
				kind = HeroKind.Partial;
				text = L("Đang chạy nhưng không tự chạy cùng Windows. Bấm Cài để giữ lại, Gỡ để tắt.", "Running, but not set to start with Windows. Click Install to keep it, Uninstall to turn it off.");
			}
			else
			{
				kind = HeroKind.Idle;
				text = L("Chưa cài. Bấm đồng hồ thanh tác vụ đang mở khay lịch gốc của Windows.", "Not installed. The taskbar clock opens the standard Windows calendar.");
			}
			TxtLunarState.Text = text;
			BtnLunarInstall.IsEnabled = !(flag & flag2 & takeover);
			BtnLunarUninstall.IsEnabled = flag | flag2;
			HeroLunar.Kind = kind;
			HeroLunar.ActionText = ((flag & flag2 & takeover) ? L("GỠ LỊCH ÂM", "UNINSTALL") : L("CÀI LỊCH ÂM", "INSTALL"));
			HeroLunar.StatusLine = text;
			HeroBanner heroLunar = HeroLunar;
			string liveText;
			if (flag & flag2 & takeover)
			{
				liveText = L("TRỰC TIẾP · đã cài, đang chạy", "LIVE · installed, running");
			}
			else if (flag2)
			{
				liveText = L("TRỰC TIẾP · đang chạy nền", "LIVE · running in background");
			}
			else
			{
				liveText = (flag ? L("TRỰC TIẾP · đã cài, chưa chạy", "LIVE · installed, not running") : L("TRỰC TIẾP · chưa cài", "LIVE · not installed"));
			}
			heroLunar.LiveText = liveText;
			RefreshLunarDockSwitches();
		}
		catch (Exception ex)
		{
			Diag.Silent("Tools.Lunar.Refresh", ex);
		}
	}

	private void RefreshLunarDockSwitches()
	{
		bool flag = AppSettings.IsTrayItemShown(TrayMetric.LunarDate);
		SwLunarDock.IsChecked = flag;
		SwLunarKeep.IsChecked = AppSettings.MinimizeToTray;
		SwLunarKeep.IsEnabled = flag;
	}

	private void LunarDock_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			AppSettings.SetTrayItemShown(TrayMetric.LunarDate, SwLunarDock.IsChecked == true);
		}
		catch (Exception ex)
		{
			Diag.Silent("Tools.Lunar.Dock", ex);
		}
		RefreshLunarDockSwitches();
	}

	private void LunarOpenTray_Click(object sender, RoutedEventArgs e)
	{
		SelectTabByTag("Tray");
	}

	private void LunarToolsOpen_Click(object sender, RoutedEventArgs e)
	{
		LunarToolsWindow.Tab result = LunarToolsWindow.Tab.Day;
		if (sender is FrameworkElement { Tag: string tag })
		{
			Enum.TryParse<LunarToolsWindow.Tab>(tag, ignoreCase: true, out result);
		}
		LunarToolsWindow.Open(result);
	}

	private void LunarKeep_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			AppSettings.MinimizeToTray = SwLunarKeep.IsChecked == true;
		}
		catch (Exception ex)
		{
			Diag.Silent("Tools.Lunar.Keep", ex);
		}
		RefreshLunarDockSwitches();
	}

	private void LunarHeroAction_Click(object sender, RoutedEventArgs e)
	{
		if (LunarClockHost.IsInstalled() && LunarClockHost.IsRunning() && LunarClockHost.Takeover)
		{
			LunarUninstall_Click(sender, e);
		}
		else
		{
			LunarInstall_Click(sender, e);
		}
	}

	private void LunarInstall_Click(object sender, RoutedEventArgs e)
	{
		LunarClockHost.SetTakeover(on: true);
		if (!LunarClockHost.Install(out var error))
		{
			AppDialog.Show(error, L("Lịch vạn niên", "Perpetual calendar"), MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
		RefreshLunarPageSoon();
	}

	private void LunarUninstall_Click(object sender, RoutedEventArgs e)
	{
		if (!LunarClockHost.Uninstall(out var error))
		{
			AppDialog.Show(error, L("Lịch vạn niên", "Perpetual calendar"), MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
		RefreshLunarPageSoon();
	}

	private void LunarPreview_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			LunarCalendarWindow.ShowFor(this);
		}
		catch (Exception ex)
		{
			Diag.Silent("Tools.Lunar.Preview", ex);
		}
	}

	private void RefreshLunarPageSoon()
	{
		RefreshLunarPage();
		DispatcherTimer t = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.5)
		};
		t.Tick += (object? s, EventArgs e) =>
		{
			t.Stop();
			RefreshLunarPage();
		};
		t.Start();
	}

	private void WireNewPcShortcuts()
	{
		(ScrollViewer, string)[] array = new (ScrollViewer, string)[3]
		{
			(PageUpdate, "Update"),
			(PageBitLocker, "BitLocker"),
			(PageSaver, "Saver")
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (scrollViewer, text) = array[i];
			if (scrollViewer?.Content is StackPanel stackPanel)
			{
				System.Windows.Controls.Button button = new System.Windows.Controls.Button
				{
					Content = L("Thiết lập máy mới…", "New PC Setup…"),
					HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
					Margin = new Thickness(0.0, 10.0, 0.0, 4.0),
					Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
					ToolTip = L("Mở Thiết lập máy mới trong Cài phần mềm: chọn phần mềm, BitLocker, Windows Update, pin rồi chạy một lần.", "Open New PC Setup in Install Software: pick apps, BitLocker, Windows Update and battery, then run once.")
				};
				button.SetResourceReference(FrameworkElement.StyleProperty, "BtnSoft");
				AutomationProperties.SetName(button, L("Thiết lập máy mới", "New PC Setup"));
				button.Click += (object _, RoutedEventArgs __) =>
				{
					InstallHubWindow.OpenNewPcSetup(this);
				};
				stackPanel.Children.Insert(Math.Min(stackPanel.Children.Count, (!(text == "Update")) ? 1 : 2), button);
			}
		}
	}

	private bool NewPcBlocks()
	{
		if (!InstallHubWindow.NewPcBusy)
		{
			return false;
		}
		AppDialog.Show(this, L("Thiết lập máy mới đang chạy kế hoạch (BitLocker / Windows Update / pin). Đợi chạy xong rồi thao tác ở đây, để cùng một tác vụ không chạy hai lần.", "New PC Setup is running its plan (BitLocker / Windows Update / battery). Wait until it finishes before changing this here, so the same task does not run twice."), "CA05", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		return true;
	}

	private void BtnOfficeInstaller_Loaded(object sender, RoutedEventArgs e)
	{
		if (sender is System.Windows.Controls.Button button)
		{
			button.Content = L("Microsoft Office — Cài, gỡ, kiểm tra...", "Microsoft Office — Install, Uninstall, Check...");
			button.ToolTip = L("CA05 Office Manager: kiểm tra, gỡ và cài Microsoft Office bằng công cụ chính thức của Microsoft. Không cung cấp giấy phép, không kích hoạt.", "CA05 Office Manager: check, uninstall and install Microsoft Office with Microsoft's official tools. No license provided, no activation.");
		}
	}

	private void BtnOfficeTools_Loaded(object sender, RoutedEventArgs e)
	{
		if (sender is System.Windows.Controls.Button button)
		{
			button.Content = L("Công cụ Office", "Office Toolbox");
		}
	}

	private void OpenOfficeInstaller_Click(object sender, RoutedEventArgs e)
	{
		OpenOfficeManager(0);
	}

	private void OpenOfficeTools_Click(object sender, RoutedEventArgs e)
	{
		OpenOfficeManager(1);
	}

	private void OpenOfficeManager(int section)
	{
		try
		{
			OfficeManagerWindow officeManagerWindow = new OfficeManagerWindow(this);
			officeManagerWindow.ShowSection(section);
			officeManagerWindow.ShowDialog();
		}
		catch (Exception ex)
		{
			AppDialog.Show(this, L("Không mở được CA05 Office Manager: " + ex.Message, "Could not open CA05 Office Manager: " + ex.Message), "CA05", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private List<SpotlightItem> SearchWholeWindow(string q, int max = 30)
	{
		List<SpotlightItem> list = new List<SpotlightItem>();
		string text = ToolsSearchCore.Normalize(q);
		if (text.Length < 2)
		{
			return list;
		}
		List<PageHit> list2 = new List<PageHit>();
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string[] searchPageNames = SearchPageNames;
		foreach (string name in searchPageNames)
		{
			if (FindName(name) is FrameworkElement frameworkElement)
			{
				string text2 = frameworkElement.Tag as string;
				if (!string.IsNullOrEmpty(text2))
				{
					CollectHits(frameworkElement, text2, text, list2, seen, 0);
				}
			}
		}
		foreach (PageHit item in (from h in list2
			orderby h.Score descending, h.Text.Length
			select h).Take(max))
		{
			PageHit hit = item;
			list.Add(new SpotlightItem
			{
				Title = Shorten(hit.Text, q),
				Subtitle = L("Trong trang · " + ToolsSearchCore.PageLabel(hit.PageTag), "On page · " + LanguageManager.Translate(ToolsSearchCore.PageLabel(hit.PageTag), toEnglish: true)),
				IconKey = PageIconKey(hit.PageTag),
				Group = "Nội dung trang",
				Open = () =>
				{
					RevealHit(hit);
				}
			});
		}
		return list;
	}

	private void CollectHits(DependencyObject node, string tag, string nq, List<PageHit> hits, HashSet<string> seen, int depth)
	{
		if (node == null || depth > 60 || hits.Count > 400)
		{
			return;
		}
		if (!(node is TextBlock textBlock))
		{
			if (!(node is HeroBanner heroBanner))
			{
				if (node is HeaderedContentControl { Header: string header } headeredContentControl)
				{
					Consider(header, tag, headeredContentControl, nq, hits, seen);
				}
			}
			else
			{
				Consider(heroBanner.Title, tag, heroBanner, nq, hits, seen);
				Consider(heroBanner.Subtitle, tag, heroBanner, nq, hits, seen);
			}
		}
		else
		{
			Consider(textBlock.Text, tag, textBlock, nq, hits, seen);
		}
		if (node is ContentControl { Content: string content } contentControl)
		{
			Consider(content, tag, contentControl, nq, hits, seen);
		}
		if (node is FrameworkElement { ToolTip: string toolTip } frameworkElement)
		{
			Consider(toolTip, tag, frameworkElement, nq, hits, seen, 0.5);
		}
		if (node is ItemsControl { ItemsSource: not null } itemsControl)
		{
			int num = 0;
			foreach (object item in itemsControl.ItemsSource)
			{
				if (item == null || ++num > 500)
				{
					break;
				}
				if (item is string text)
				{
					Consider(text, tag, itemsControl, nq, hits, seen);
					continue;
				}
				Type type = item.GetType();
				string[] itemTextProps = ItemTextProps;
				foreach (string p in itemTextProps)
				{
					PropertyInfo propertyInfo = type.GetProperties().FirstOrDefault((PropertyInfo x) => x.Name == p && x.GetIndexParameters().Length == 0);
					if (propertyInfo?.PropertyType == typeof(string))
					{
						try
						{
							Consider(propertyInfo.GetValue(item) as string, tag, itemsControl, nq, hits, seen);
						}
						catch
						{
						}
					}
				}
			}
		}
		foreach (object child in LogicalTreeHelper.GetChildren(node))
		{
			if (child is DependencyObject node2)
			{
				CollectHits(node2, tag, nq, hits, seen, depth + 1);
			}
		}
	}

	private static void Consider(string text, string tag, FrameworkElement el, string nq, List<PageHit> hits, HashSet<string> seen, double weight = 1.0)
	{
		if (string.IsNullOrWhiteSpace(text) || el == null)
		{
			return;
		}
		string text2 = text.Trim();
		if (text2.Length < 2)
		{
			return;
		}
		string text3 = ToolsSearchCore.Normalize(text2);
		int num = text3.IndexOf(nq, StringComparison.Ordinal);
		if (num >= 0 && seen.Add(tag + "|" + text3))
		{
			int num2;
			if (text3 == nq)
			{
				num2 = 1000;
			}
			else if (num != 0)
			{
				num2 = ((num > 0 && text3[num - 1] == ' ') ? 650 : 400);
			}
			else
			{
				num2 = 800;
			}
			if (text2.Length <= 60)
			{
				num2 += 100;
			}
			hits.Add(new PageHit
			{
				Text = text2,
				PageTag = tag,
				Element = el,
				Score = (int)((double)num2 * weight)
			});
		}
	}

	private static string Shorten(string text, string q)
	{
		string text2 = Regex.Replace(text, "\\s+", " ");
		if (text2.Length <= 90)
		{
			return text2;
		}
		Tuple<int, int> tuple = ToolsSearchCore.FindHighlight(text2, q);
		int num = Math.Max(0, ((tuple.Item1 >= 0) ? tuple.Item1 : 0) - 30);
		int num2 = Math.Min(90, text2.Length - num);
		return ((num > 0) ? "…" : "") + text2.Substring(num, num2).Trim() + ((num + num2 < text2.Length) ? "…" : "");
	}

	private void RevealHit(PageHit hit)
	{
		try
		{
			SelectTabByTag(hit.PageTag);
			Dispatcher.BeginInvoke((Action)(() =>
			{
				try
				{
					for (DependencyObject dependencyObject = hit.Element; dependencyObject != null; dependencyObject = LogicalTreeHelper.GetParent(dependencyObject) ?? ((dependencyObject is Visual) ? VisualTreeHelper.GetParent(dependencyObject) : null))
					{
						if (dependencyObject is Expander expander)
						{
							expander.IsExpanded = true;
						}
					}
					FrameworkElement frameworkElement = FirstVisible(hit.Element);
					string text = Shorten(hit.Text, "");
					string text2 = ToolsSearchCore.PageLabel(hit.PageTag);
					string text3 = LanguageManager.Translate(text2, toEnglish: true);
					if (frameworkElement == null)
					{
						Status(L($"“{text}” nằm trong phần đang ẩn của trang {text2}.", $"“{text}” is in a hidden part of the {text3} page."));
					}
					else
					{
						frameworkElement.BringIntoView();
						DoubleAnimation animation = new DoubleAnimation(1.0, 0.25, TimeSpan.FromMilliseconds(260L))
						{
							AutoReverse = true,
							RepeatBehavior = new RepeatBehavior(3.0)
						};
						frameworkElement.BeginAnimation(UIElement.OpacityProperty, animation);
						Status(L("Tìm thấy trong trang " + text2 + ": " + text, "Found on the " + text3 + " page: " + text));
					}
				}
				catch
				{
				}
			}), DispatcherPriority.Loaded);
		}
		catch (Exception ex)
		{
			Status(L("Lỗi mở kết quả tìm kiếm: " + ex.Message, "Could not open the search result: " + ex.Message));
		}
	}

	private static FrameworkElement FirstVisible(FrameworkElement el)
	{
		FrameworkElement frameworkElement = el;
		while (frameworkElement != null && !frameworkElement.IsVisible)
		{
			frameworkElement = (LogicalTreeHelper.GetParent(frameworkElement) as FrameworkElement) ?? (frameworkElement.Parent as FrameworkElement);
		}
		return frameworkElement;
	}

	private List<SpotlightItem> ToolsSpotlightSearch(string q, string chip, Action<ToolsSearchCore.SearchEntry> open, Action refresh)
	{
		List<SpotlightItem> list = new List<SpotlightItem>();
		try
		{
			list.AddRange(from h in FeatureOpener.Hits(q, FeatureFilter(chip), refresh, 14)
				select FeatureOpener.ToSpotlight(this, h));
		}
		catch (Exception ex)
		{
			Diag.Log("ToolsSearch", "Warning", "Tìm danh mục lỗi", ex);
		}
		if (chip != "Tất cả")
		{
			return list;
		}
		HashSet<string> hashSet = new HashSet<string>(list.Select((SpotlightItem i) => ToolsSearchCore.Normalize(i.Title)));
		try
		{
			foreach (SpotlightItem item in SearchWholeWindow(q))
			{
				if (hashSet.Add(ToolsSearchCore.Normalize(item.Title)))
				{
					list.Add(item);
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Log("ToolsSearch", "Warning", "Tìm nội dung trang lỗi", ex2);
		}
		return list;
	}

	private void BtnSymptomRepair_Loaded(object sender, RoutedEventArgs e)
	{
		if (sender is System.Windows.Controls.Button button)
		{
			button.Content = L("Sửa theo triệu chứng...", "Fix by Symptom...");
			button.ToolTip = L("Chẩn đoán rồi sửa Windows Update, Windows Search, Microsoft Store, thiếu VC++ / DirectX", "Diagnose, then fix Windows Update, Windows Search, Microsoft Store, missing VC++ / DirectX");
		}
	}

	private void BtnAppCenter_Loaded(object sender, RoutedEventArgs e)
	{
		if (sender is System.Windows.Controls.Button button)
		{
			button.Content = L("Cài phần mềm...", "Install Software...");
			button.ToolTip = L("Mở cửa sổ Cài phần mềm: danh mục CA05 đã ký số (kiểm tra mã băm, chữ ký trước khi chạy), tìm winget nâng cao và Microsoft Office", "Open Install Software: CA05's signed catalog (hash and signature checked before running), advanced winget search and Microsoft Office");
		}
	}

	private void OpenSymptomRepair_Click(object sender, RoutedEventArgs e)
	{
		OpenSymptomRepair(null);
	}

	private static void WhenReady(Window owner, string tag, Action<ToolsWindow> go)
	{
		bool num = _current != null && _current.IsLoaded;
		ToolsWindow w = ShowSingle(owner, tag);
		if (num)
		{
			w.Dispatcher.BeginInvoke((Action)(() =>
			{
				go(w);
			}), DispatcherPriority.Loaded);
			return;
		}
		w.Loaded += (object _, RoutedEventArgs __) =>
		{
			w.Dispatcher.BeginInvoke((Action)(() =>
			{
				go(w);
			}), DispatcherPriority.Loaded);
		};
	}

	internal static void ShowTweak(Window owner, string id)
	{
		WhenReady(owner, "Tweaks", (ToolsWindow w) =>
		{
			w.SelectTabByTag("Tweaks");
			if (w.PageTweaks.Content is TweaksPanel tweaksPanel)
			{
				tweaksPanel.Reveal(id);
			}
		});
	}

	internal static void ShowSymptom(Window owner, string symptom)
	{
		WhenReady(owner, "Repair", (ToolsWindow w) =>
		{
			w.OpenSymptomRepair(symptom);
		});
	}

	private void OpenSymptomRepair(string preselect)
	{
		try
		{
			SymptomRepairWindow w = new SymptomRepairWindow(this);
			if (Enum.TryParse<Symptom>(preselect ?? "", out var result))
			{
				w.Preselect(result);
			}
			w.OpenWindowsUpdatePage = () =>
			{
				w.Close();
				NavUpdate.IsChecked = true;
			};
			w.ShowDialog();
		}
		catch (Exception ex)
		{
			Diag.Log("Tools", "Error", "open-symptom", ex);
			AppDialog.Show(this, L("Không mở được cửa sổ sửa theo triệu chứng (chi tiết đã ghi vào nhật ký chẩn đoán).", "Could not open the fix-by-symptom window (details written to the diagnostic log)."), "CA05", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private void OpenAppCenter_Click(object sender, RoutedEventArgs e)
	{
		if (InstallHubWindow.ShowExisting() || !ShopLicenseUi.EnsureAllowed(this, "tools.page.repair"))
		{
			return;
		}
		try
		{
			new InstallHubWindow(this).Show();
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Error", "open-tools", ex);
			AppDialog.Show(this, L("Không mở được cửa sổ Cài phần mềm. Đóng rồi mở lại CA05; chi tiết lỗi đã ghi vào nhật ký chẩn đoán.", "Could not open the Install Software window. Close and reopen CA05; the error details were written to the diagnostic log."), "CA05", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private async void PrinterRefreshOverview_Click(object sender, RoutedEventArgs e)
	{
		using (ActivityScope())
		{
			await RefreshPrinterOverviewAsync();
		}
	}

	private async Task RefreshPrinterOverviewAsync()
	{
		_ = 2;
		try
		{
			await RefreshPrinterQueueCombo();
			RefreshPrinterFixAllUndoButton();
			_printerQueues = await PrinterFixService.GetQueuesAsync();
			PrinterFixService.SpoolerInfo spoolerInfo = await Task.Run((Func<PrinterFixService.SpoolerInfo>)PrinterFixService.GetSpoolerInfo);
			List<PrinterFixService.PrinterQueueInfo> list = _printerQueues.Where((PrinterFixService.PrinterQueueInfo q) => !q.IsVirtual).ToList();
			string keep = (LstPrinterQueues.SelectedItem as PrinterRow)?.Name;
			List<PrinterRow> list2 = (from x in _printerQueues
				orderby x.IsDefault descending, x.IsVirtual, x.Name
				select x).Select(BuildPrinterRow).ToList();
			LstPrinterQueues.ItemsSource = list2;
			LstPrinterQueues.SelectedItem = list2.FirstOrDefault((PrinterRow r) => r.Name == keep) ?? list2.FirstOrDefault((PrinterRow r) => r.Name == CmbPrinterQueue.SelectedItem as string);
			TxtPrinterEmpty.Visibility = ((_printerQueues.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
			FillPrinterErrorColumns();
			int num = Enumerable.Count(list, (PrinterFixService.PrinterQueueInfo q) => q.WorkOffline || q.IsPaused || q.Jobs.Any((PrinterFixService.PrinterJobInfo j) => PrinterFixCore.IsStuckJob(j.StatusFlags, j.AgeMinutes)));
			if (!spoolerInfo.Running)
			{
				num++;
			}
			HeroPrinter.Kind = ((num == 0) ? HeroKind.Locked : HeroKind.Partial);
			int value = _printerQueues.Count - list.Count;
			HeroPrinter.LiveText = (spoolerInfo.Running ? L($"{list.Count} MÁY IN THẬT · {value} ẢO · SPOOLER ĐANG CHẠY", $"{list.Count} REAL PRINTERS · {value} VIRTUAL · SPOOLER RUNNING") : L($"{list.Count} MÁY IN THẬT · {value} ẢO · SPOOLER ĐANG DỪNG", $"{list.Count} REAL PRINTERS · {value} VIRTUAL · SPOOLER STOPPED"));
			HeroPrinter.StatusLine = ((num == 0) ? L("Chưa thấy lỗi · có nút Hoàn tác sau khi sửa", "No problems found · Undo available after a fix") : L($"Phát hiện {num} lỗi máy in", $"Found {num} printer problems"));
		}
		catch (Exception ex)
		{
			SetPrinterReport(L("Lỗi đọc danh sách máy in: ", "Could not read the printer list: ") + ex.Message);
		}
	}

	private static PrinterRow BuildPrinterRow(PrinterFixService.PrinterQueueInfo q)
	{
		int num = Enumerable.Count(q.Jobs, (PrinterFixService.PrinterJobInfo j) => PrinterFixCore.IsStuckJob(j.StatusFlags, j.AgeMinutes));
		string state;
		Color color;
		if (q.IsVirtual)
		{
			state = L("Máy in ảo", "Virtual");
			color = Color.FromRgb(100, 116, 139);
		}
		else if (q.WorkOffline)
		{
			state = "Offline";
			color = Color.FromRgb(220, 38, 38);
		}
		else if (q.IsPaused)
		{
			state = L("Tạm dừng", "Paused");
			color = Color.FromRgb(217, 119, 6);
		}
		else if (num > 0)
		{
			state = L($"{num} tài liệu kẹt", $"{num} stuck jobs");
			color = Color.FromRgb(217, 119, 6);
		}
		else
		{
			state = L("Sẵn sàng", "Ready");
			color = Color.FromRgb(22, 163, 74);
		}
		SolidColorBrush solidColorBrush = new SolidColorBrush(color);
		solidColorBrush.Freeze();
		return new PrinterRow
		{
			Name = q.Name,
			Display = (q.IsDefault ? "★ " : "") + q.Name,
			Port = (string.IsNullOrEmpty(q.PortName) ? "?" : q.PortName),
			State = state,
			StateBrush = solidColorBrush
		};
	}

	private void LstPrinterQueues_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (LstPrinterQueues.SelectedItem is PrinterRow printerRow)
		{
			try
			{
				CmbPrinterQueue.SelectedItem = printerRow.Name;
			}
			catch
			{
			}
		}
	}

	private async void PrinterClearAllQueues_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			SetPrinterReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (PrinterAnyBusyNotice())
			{
				return;
			}
			try
			{
				_ = 3;
				try
				{
					List<PrinterFixService.PrinterQueueInfo> source = await PrinterFixService.GetQueuesAsync();
					List<Tuple<string, PrinterFixService.PrinterJobInfo>> jobs = source.SelectMany((PrinterFixService.PrinterQueueInfo q) => q.Jobs.Select((PrinterFixService.PrinterJobInfo j) => Tuple.Create(q.Name, j))).ToList();
					string text = ((jobs.Count == 0) ? L("(hàng đợi trống — chỉ dọn thư mục spool + khởi động lại Spooler)", "(queues are empty — only the spool folder is cleared + the Spooler restarted)") : string.Join("\n", from t in jobs.Take(12)
						select "• " + t.Item1 + ": " + (string.IsNullOrWhiteSpace(t.Item2.DocumentName) ? ("job #" + t.Item2.Id) : t.Item2.DocumentName)));
					if (!ShowFluentConfirm(this, L("Xóa toàn bộ hàng đợi in?", "Clear all print queues?"), L($"{jobs.Count} tài liệu", $"{jobs.Count} documents"), L("Sẽ hủy MỌI tài liệu đang chờ in rồi khởi động lại Spooler:\n", "Cancels EVERY pending document, then restarts the Spooler:\n") + text, L("Xóa hàng đợi", "Clear queues"), jobs.Count > 0))
					{
						goto end_IL_0067;
					}
					_printerBusy = true;
					foreach (PrinterFixService.PrinterQueueInfo item in source.Where((PrinterFixService.PrinterQueueInfo q) => q.Jobs.Count > 0))
					{
						await PrinterFixService.PurgeQueueAsync(item.Name);
					}
					Tuple<bool, string> clr = await PrinterFixService.ClearSpoolFolderAsync();
					Tuple<bool, string> tuple = await PrinterFixService.StartSpoolerAsync();
					SetPrinterReport(L("=== HÀNG ĐỢI KẸT ===\n", "=== STUCK QUEUES ===\n") + L($"✓ Đã hủy {jobs.Count} tài liệu", $"✓ Cancelled {jobs.Count} documents") + "\n" + (clr.Item1 ? "✓ " : "✗ ") + clr.Item2 + "\n" + (tuple.Item1 ? "✓ " : "✗ ") + "Spooler: " + tuple.Item2);
					goto end_IL_004c;
					end_IL_0067:;
				}
				catch (Exception ex)
				{
					SetPrinterReport(L("Lỗi xóa hàng đợi: ", "Could not clear the queues: ") + ex.Message);
					goto end_IL_004c;
				}
				end_IL_004c:;
			}
			finally
			{
				_printerBusy = false;
				await RefreshPrinterOverviewAsync();
			}
		}
	}

	private static string ShareFixWhy(string name)
	{
		return name switch
		{
			"RpcAuthnLevelPrivacyEnabled" => L("0x0000011b: máy chủ in đòi mã hóa RPC mà máy khách cũ không hỗ trợ", "0x0000011b: the print server requires RPC encryption an older client does not support"), 
			"RpcUseNamedPipeProtocol" => L("0x00000709 / 0x0000007c (Windows 11 22H2+): kết nối máy in qua named pipes như trước", "0x00000709 / 0x0000007c (Windows 11 22H2+): connect printers over named pipes as before"), 
			"RpcProtocols" => L("Cho phép cả TCP + named pipes cho RPC in", "Allow both TCP + named pipes for print RPC"), 
			_ => L("Cho phép máy khách tự tải driver máy in chia sẻ (Point and Print)", "Let clients download shared printer drivers (Point and Print)"), 
		};
	}

	private async void PrinterShareFix_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			SetPrinterReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (!ShowFluentConfirm(this, L("Sửa lỗi máy in chia sẻ trong mạng LAN?", "Fix LAN shared printer errors?"), "0x0000011b · 0x00000709 · 0x0000007c", L("CA05 chỉnh 4 khóa registry đã được Microsoft hướng dẫn cho lỗi kết nối máy in chia sẻ, rồi khởi động lại Spooler:\n", "CA05 sets the 4 registry values Microsoft documents for shared printer connection errors, then restarts the Spooler:\n") + string.Join("\n", ShareFixes.Select(((string Key, string Name, int Value) f) => "• " + f.Name + " = " + f.Value + " — " + ShareFixWhy(f.Name))) + L("\n\nGiá trị cũ được lưu lại — bấm “Hoàn tác sửa lỗi chia sẻ LAN” để trả về. Nên chạy trên CẢ máy chia sẻ và máy khách.\nLưu ý: nới lỏng bảo mật RPC in — chỉ dùng trong mạng nội bộ tin cậy.", "\n\nOld values are saved — click “Undo LAN sharing fix” to restore them. Run it on BOTH the sharing PC and the client.\nNote: relaxes print RPC security — trusted local networks only."), L("Sửa ngay", "Fix now")) || PrinterAnyBusyNotice())
			{
				return;
			}
			_printerBusy = true;
			StringBuilder sb = new StringBuilder(L("=== SỬA LỖI MÁY IN CHIA SẺ LAN ===\n", "=== FIX LAN SHARED PRINTER ===\n"));
			try
			{
				sb.Append(ApplyShareFixes(out var _, out var _));
				Tuple<bool, string> tuple = await PrinterFixService.RestartSpoolerAsync();
				sb.AppendLine((tuple.Item1 ? "✓ " : "✗ ") + L("Khởi động lại Spooler: ", "Restart Spooler: ") + tuple.Item2);
				sb.AppendLine(L("\nThử kết nối lại máy in chia sẻ (\\\\tên-máy\\tên-máy-in). Vẫn 0x709: khởi động lại cả 2 máy rồi thử lại.", "\nTry connecting to the shared printer again (\\\\pc-name\\printer-name). Still 0x709: restart both PCs and try again."));
			}
			catch (Exception ex)
			{
				sb.AppendLine(L("Lỗi: ", "Error: ") + ex.Message);
			}
			finally
			{
				_printerBusy = false;
			}
			SetPrinterReport(sb.ToString());
		}
	}

	private static bool ShareFixesAlreadySet()
	{
		try
		{
			(string, string, int)[] shareFixes = ShareFixes;
			for (int i = 0; i < shareFixes.Length; i++)
			{
				(string, string, int) tuple = shareFixes[i];
				using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey(tuple.Item1);
				if (!(registryKey?.GetValue(tuple.Item2) is int num) || num != tuple.Item3)
				{
					return false;
				}
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static string ApplyShareFixes(out bool allOk, out int written)
	{
		allOk = true;
		written = 0;
		StringBuilder stringBuilder = new StringBuilder();
		using (RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SOFTWARE\\HNQA\\CA05\\PrinterShareBackup"))
		{
			(string, string, int)[] shareFixes = ShareFixes;
			for (int i = 0; i < shareFixes.Length; i++)
			{
				(string, string, int) tuple = shareFixes[i];
				try
				{
					using RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey(tuple.Item1);
					object value = registryKey2.GetValue(tuple.Item2);
					string name = tuple.Item1.Replace('\\', '|') + "|" + tuple.Item2;
					if (registryKey.GetValue(name) == null)
					{
						registryKey.SetValue(name, (value == null) ? "<none>" : Convert.ToString(value), RegistryValueKind.String);
					}
					registryKey2.SetValue(tuple.Item2, tuple.Item3, RegistryValueKind.DWord);
					written++;
					stringBuilder.AppendLine("✓ " + tuple.Item2 + " = " + tuple.Item3 + ((value == null) ? L(" (trước: chưa có)", " (before: not set)") : L($" (trước: {value})", $" (before: {value})")));
				}
				catch (Exception ex)
				{
					allOk = false;
					stringBuilder.AppendLine("✗ " + tuple.Item2 + ": " + ex.Message);
				}
			}
		}
		return stringBuilder.ToString();
	}

	private static string RevertShareFixes()
	{
		StringBuilder stringBuilder = new StringBuilder();
		using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\HNQA\\CA05\\PrinterShareBackup", writable: true))
		{
			if (registryKey == null || registryKey.ValueCount == 0)
			{
				return null;
			}
			string[] valueNames = registryKey.GetValueNames();
			foreach (string text in valueNames)
			{
				string[] array = text.Split('|');
				string text2 = array[^1];
				string subkey = string.Join("\\", array.Take(array.Length - 1));
				string text3 = Convert.ToString(registryKey.GetValue(text));
				try
				{
					using (RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey(subkey))
					{
						int result;
						if (text3 == "<none>")
						{
							registryKey2.DeleteValue(text2, throwOnMissingValue: false);
						}
						else if (int.TryParse(text3, out result))
						{
							registryKey2.SetValue(text2, result, RegistryValueKind.DWord);
						}
					}
					stringBuilder.AppendLine("✓ " + text2 + " → " + ((text3 == "<none>") ? L("xóa (như trước khi sửa)", "removed (as before the fix)") : text3));
				}
				catch (Exception ex)
				{
					stringBuilder.AppendLine("✗ " + text2 + ": " + ex.Message);
				}
			}
		}
		Registry.LocalMachine.DeleteSubKeyTree("SOFTWARE\\HNQA\\CA05\\PrinterShareBackup", throwOnMissingSubKey: false);
		return stringBuilder.ToString();
	}

	private async void PrinterShareRevert_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			SetPrinterReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (PrinterAnyBusyNotice())
			{
				return;
			}
			_printerBusy = true;
			StringBuilder sb = new StringBuilder(L("=== HOÀN TÁC SỬA LỖI CHIA SẺ LAN ===\n", "=== UNDO LAN SHARING FIX ===\n"));
			try
			{
				string text = RevertShareFixes();
				if (text == null)
				{
					SetPrinterReport(L("Chưa có bản lưu để hoàn tác (chưa từng bấm sửa lỗi chia sẻ LAN).", "Nothing saved to undo (the LAN sharing fix was never run)."));
					return;
				}
				sb.Append(text);
				Tuple<bool, string> tuple = await PrinterFixService.RestartSpoolerAsync();
				sb.AppendLine((tuple.Item1 ? "✓ " : "✗ ") + L("Khởi động lại Spooler: ", "Restart Spooler: ") + tuple.Item2);
			}
			catch (Exception ex)
			{
				sb.AppendLine(L("Lỗi: ", "Error: ") + ex.Message);
			}
			finally
			{
				_printerBusy = false;
			}
			SetPrinterReport(sb.ToString());
		}
	}

	private async void PrinterRemoveDupes_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			SetPrinterReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (PrinterAnyBusyNotice())
			{
				return;
			}
			bool mine = false;
			try
			{
				_ = 1;
				try
				{
					using (ActivityScope())
					{
						List<PrinterFixService.PrinterQueueInfo> source = await PrinterFixService.GetQueuesAsync();
						HashSet<string> names = new HashSet<string>(source.Select((PrinterFixService.PrinterQueueInfo q) => q.Name), StringComparer.OrdinalIgnoreCase);
						List<PrinterFixService.PrinterQueueInfo> dupes = source.Where((PrinterFixService.PrinterQueueInfo q) => CopyRx.IsMatch(q.Name) && names.Contains(CopyRx.Replace(q.Name, "")) && !q.IsDefault && q.Jobs.Count == 0).ToList();
						if (dupes.Count == 0)
						{
							SetPrinterReport(L("Không có máy in trùng dạng “(Copy 1)” cần gỡ (hoặc bản sao đang là mặc định / còn tài liệu).", "No “(Copy 1)” duplicate printers to remove (or the copy is the default / still has documents)."));
							goto end_IL_007f;
						}
						if (!ShowFluentConfirm(this, L("Gỡ máy in trùng?", "Remove duplicate printers?"), L($"{dupes.Count} bản sao", $"{dupes.Count} copies"), L("Sẽ gỡ các bản sao sau (bản gốc được giữ):\n", "These copies will be removed (the originals are kept):\n") + string.Join("\n", dupes.Select((PrinterFixService.PrinterQueueInfo d) => "• " + d.Name)), L("Gỡ bản sao", "Remove copies")) || PrinterAnyBusyNotice())
						{
							goto end_IL_007f;
						}
						ToolsWindow toolsWindow = this;
						bool printerBusy;
						mine = (printerBusy = true);
						toolsWindow._printerBusy = printerBusy;
						StringBuilder sb = new StringBuilder(L("=== GỠ MÁY IN TRÙNG ===\n", "=== REMOVE DUPLICATE PRINTERS ===\n"));
						await Task.Run(() =>
						{
							foreach (PrinterFixService.PrinterQueueInfo item in dupes)
							{
								try
								{
									using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("SELECT * FROM Win32_Printer WHERE Name = '" + item.Name.Replace("\\", "\\\\").Replace("'", "\\'") + "'"))
									{
										using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
										foreach (ManagementObject item2 in managementObjectCollection)
										{
											using (item2)
											{
												item2.Delete();
											}
										}
									}
									lock (sb)
									{
										sb.AppendLine(L("✓ Đã gỡ " + item.Name, "✓ Removed " + item.Name));
									}
								}
								catch (Exception ex2)
								{
									lock (sb)
									{
										sb.AppendLine("✗ " + item.Name + ": " + ex2.Message);
									}
								}
							}
						});
						SetPrinterReport(sb.ToString());
						goto end_IL_0053;
						end_IL_007f:;
					}
				}
				catch (Exception ex)
				{
					SetPrinterReport(L("Lỗi gỡ máy in trùng: ", "Could not remove duplicate printers: ") + ex.Message);
					goto end_IL_0053;
				}
				end_IL_0053:;
			}
			finally
			{
				if (mine)
				{
					_printerBusy = false;
				}
				await RefreshPrinterOverviewAsync();
			}
		}
	}

	private async void PrinterDriverAuto_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			SetPrinterReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (PrinterAnyBusyNotice())
			{
				return;
			}
			_printerBusy = true;
			HeroPrinter.ShowProgress = true;
			HeroPrinter.BeginBusy(L("Đang tự cài máy in…", "Installing printers…"), L("Tải danh mục driver…", "Loading the driver catalog…"));
			string header = L("=== CÀI MÁY IN TỰ ĐỘNG ===", "=== AUTOMATIC PRINTER INSTALL ===");
			bool done = false;
			string endMsg = L("Đã cài xong — xem kết quả bên dưới", "Done — see the results below");
			try
			{
				_ = 6;
				try
				{
					PrinterDriverCatalogData cat = (await PrinterDriverCatalogService.LoadAsync()).Catalog;
					if (cat == null)
					{
						SetPrinterReport(header + "\n" + L("Không tải được danh mục driver — kiểm tra mạng rồi bấm lại.", "Could not load the driver catalog — check the network and try again."));
						return;
					}
					HeroPrinter.UpdateStage(8, L("Dò máy in trên máy…", "Detecting printers on this PC…"));
					List<DetectedPrinter> found = await PrinterDriverCatalogService.DetectAsync();
					List<DetectedPrinter> list = found;
					list.AddRange(await PrinterDriverCatalogService.DetectScannersAsync());
					HeroPrinter.UpdateStage(15, L("Quét máy in trong mạng LAN…", "Scanning the LAN for printers…"));
					try
					{
						List<PrinterNetScanLogic.ExistingQueue> queues = await PrinterFixService.GetExistingQueuesForNetScanAsync();
						foreach (PrinterNetScanner.FoundPrinter f in await PrinterNetScanner.ScanAsync(new Progress<PrinterNetScanner.ScanProgress>((PrinterNetScanner.ScanProgress p) =>
						{
							HeroPrinter.UpdateStage(15 + 35 * p.Done / Math.Max(1, p.Total), L($"Quét mạng… {p.Done}/{p.Total} · thấy {p.Found} máy in", $"Scanning network… {p.Done}/{p.Total} · found {p.Found} printers"));
						}), null, CancellationToken.None))
						{
							if (!found.Any((DetectedPrinter x) => x.Ip == f.Ip) && PrinterNetScanLogic.FindInstalled(f.Ip, f.Manufacturer, f.Model, queues) == null)
							{
								found.Add(PrinterDriverCatalogService.FromNetwork(f));
							}
						}
					}
					catch (Exception ex)
					{
						Diag.Log("PrinterDriver", "Warn", "net scan: " + Diag.Reason(ex), ex);
					}
					(List<PrinterDriverAutoPlan.Item>, List<PrinterDriverAutoPlan.Item>) tuple = PrinterDriverAutoPlan.Decide(found, cat, PrinterDriverCatalogService.MachineOs, PrinterDriverCatalogService.MachineArch);
					List<PrinterDriverAutoPlan.Item> install = tuple.Item1;
					List<PrinterDriverAutoPlan.Item> missing = tuple.Item2;
					StringBuilder sb = new StringBuilder(header + "\n");
					if (install.Count == 0 && missing.Count == 0)
					{
						sb.AppendLine(L("Không có máy in nào cần cài driver (máy in đã cài đều có driver).", "No printer needs a driver (installed printers already have one)."));
					}
					int ok = 0;
					bool reboot = false;
					for (int i = 0; i < install.Count; i++)
					{
						PrinterDriverAutoPlan.Item it = install[i];
						int pct = 50 + 45 * i / install.Count;
						string head = L($"Cài {i + 1}/{install.Count}: {Nm(it.P)}", $"Installing {i + 1}/{install.Count}: {Nm(it.P)}");
						HeroPrinter.UpdateStage(pct, head);
						Progress<string> progress = new Progress<string>((string s) =>
						{
							HeroPrinter.UpdateStage(pct, head + " · " + s);
						});
						PrinterFixService.DriverInstallResult driverInstallResult;
						try
						{
							driverInstallResult = await PrinterFixService.InstallDeviceAsync(it.D, it.P, progress, CancellationToken.None);
						}
						catch (Exception ex2)
						{
							driverInstallResult = new PrinterFixService.DriverInstallResult
							{
								Message = ex2.Message
							};
						}
						if (driverInstallResult.Ok)
						{
							ok++;
						}
						reboot |= driverInstallResult.RebootNeeded;
						sb.AppendLine((driverInstallResult.Ok ? "✓ " : "✗ ") + Nm(it.P) + ": " + driverInstallResult.Message);
					}
					int wuOk = 0;
					foreach (PrinterDriverAutoPlan.Item it in missing.Where((PrinterDriverAutoPlan.Item x) => PrinterWuDriverService.CanTry(x.P)).ToList())
					{
						string head2 = L("Tìm trên Windows Update: " + Nm(it.P), "Searching Windows Update: " + Nm(it.P));
						HeroPrinter.UpdateStage(96, head2);
						PrinterWuDriverService.WuResult wuResult = await PrinterWuDriverService.TryInstallAsync(it.P, new Progress<string>((string s) =>
						{
							HeroPrinter.UpdateStage(96, head2 + " · " + s);
						}), CancellationToken.None);
						reboot |= wuResult.RebootNeeded;
						if (wuResult.Ok)
						{
							missing.Remove(it);
							wuOk++;
							sb.AppendLine("✓ " + Nm(it.P) + ": " + wuResult.Message);
						}
						else
						{
							sb.AppendLine("– " + Nm(it.P) + ": " + wuResult.Message);
						}
					}
					if (missing.Count > 0)
					{
						sb.AppendLine(L($"\n⚠ CẢNH BÁO: {missing.Count} máy in chưa cài được tự động:", $"\n⚠ WARNING: {missing.Count} printers could not be installed automatically:"));
						foreach (PrinterDriverAutoPlan.Item item in missing)
						{
							sb.AppendLine((item.M == null) ? L("⚠ " + Nm(item.P) + ": model chưa có trong danh sách máy in của CA05.", "⚠ " + Nm(item.P) + ": this model is not in the CA05 printer list yet.") : L("⚠ " + Nm(item.P) + ": chưa có driver cho Windows này.", "⚠ " + Nm(item.P) + ": no driver for this Windows yet."));
						}
					}
					if (install.Count + wuOk > 0)
					{
						sb.AppendLine(L($"\nXong: {ok + wuOk}/{install.Count + wuOk} máy in cài thành công.", $"\nDone: {ok + wuOk}/{install.Count + wuOk} printers installed successfully."));
					}
					if (reboot)
					{
						sb.AppendLine(L("Khởi động lại máy để driver vừa cài có hiệu lực.", "Restart the PC so the new driver takes effect."));
					}
					SetPrinterReport(sb.ToString().TrimEnd());
					done = ok == install.Count && missing.Count == 0;
					if (missing.Count > 0)
					{
						Status(L($"⚠ {missing.Count} máy in chưa có trong danh sách / chưa có driver — xem cảnh báo ở ô kết quả.", $"⚠ {missing.Count} printers are not in the list / have no driver — see the warning in the results."));
					}
					endMsg = ((missing.Count > 0) ? L($"⚠ {missing.Count} máy in chưa cài được — xem cảnh báo bên dưới", $"⚠ {missing.Count} printers not installed — see the warning below") : endMsg);
				}
				catch (Exception ex3)
				{
					Diag.Log("PrinterDriver", "Warn", "auto install: " + Diag.Reason(ex3), ex3);
					SetPrinterReport(header + "\n" + L("Lỗi khi cài máy in: ", "Printer install failed: ") + ex3.Message);
				}
			}
			finally
			{
				await HeroPrinter.EndBusyAsync(done, endMsg);
				_printerBusy = false;
				await RefreshPrinterOverviewAsync();
			}
		}
		static string Nm(DetectedPrinter p)
		{
			if (p.Display.Length <= 0)
			{
				if (!p.Scanner)
				{
					return L("Máy in chưa rõ model", "Printer with unknown model");
				}
				return L("Máy scan chưa rõ model", "Scanner with unknown model");
			}
			return p.Display;
		}
	}

	private void PrinterOpenSettings_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			Process.Start(new ProcessStartInfo("ms-settings:printers")
			{
				UseShellExecute = true
			});
		}
		catch
		{
			try
			{
				Process.Start(new ProcessStartInfo("control.exe", "printers")
				{
					UseShellExecute = true
				});
			}
			catch (Exception ex)
			{
				Status(L("Không mở được Cài đặt máy in: ", "Could not open printer Settings: ") + ex.Message);
			}
		}
	}

	private async void PrinterSpoolerCrash_Click(object sender, RoutedEventArgs e)
	{
		if (PrinterAnyBusyNotice())
		{
			return;
		}
		if (!ElevationService.RequireAdmin())
		{
			SetPrinterReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		PrinterFixService.CrashAnalysis a = null;
		await RunPrinterPanelAsync(L("SPOOLER HAY TỰ TẮT", "SPOOLER KEEPS STOPPING"), async () =>
		{
			a = await PrinterFixService.AnalyzeSpoolerCrashesAsync();
			return a.Report;
		});
		if (a == null || !a.CanIsolate)
		{
			return;
		}
		PrinterSpoolerLogic.Component c = a.Culprit;
		string text = ((c.Kind == PrinterSpoolerLogic.PartKind.PrintProcessor) ? L("Đưa các máy in đang dùng print processor “" + c.Name + "” về winprint của Windows (định dạng RAW).", "Switch the printers using print processor “" + c.Name + "” to Windows' winprint (RAW).") : L($"Tạm gỡ bộ quản lý cổng “{c.Name}” ({c.Dll}). Máy in dùng cổng của bộ này sẽ tạm không in được tới khi Hoàn tác / cài lại phần mềm của hãng.", $"Temporarily remove port monitor “{c.Name}” ({c.Dll}). Printers on its ports won't print until you Undo / reinstall the vendor software."));
		if (ShowFluentConfirm(this, L("Cô lập thủ phạm làm Spooler sập?", "Isolate the component crashing the Spooler?"), c.Dll, text + L("\n\nGiá trị cũ được sao lưu - bấm “Hoàn tác cô lập Spooler” để trả lại.", "\n\nThe old values are backed up - click “Undo Spooler isolation” to put them back."), L("Cô lập", "Isolate")))
		{
			await RunPrinterPanelAsync(L("CÔ LẬP THỦ PHẠM SPOOLER", "ISOLATE SPOOLER CULPRIT"), async () => (await PrinterFixService.IsolateComponentAsync(c)).Item2);
		}
	}

	private async void PrinterSpoolerIsolateRevert_Click(object sender, RoutedEventArgs e)
	{
		await RunPrinterPanelAsync(L("HOÀN TÁC CÔ LẬP SPOOLER", "UNDO SPOOLER ISOLATION"), async () => (await PrinterFixService.RevertIsolationAsync()).Item2);
	}

	private async void PrinterSpoolFolderFix_Click(object sender, RoutedEventArgs e)
	{
		await RunPrinterPanelAsync(L("SỬA THƯ MỤC SPOOL", "FIX SPOOL FOLDER"), async () => (await PrinterFixService.FixSpoolFolderAsync()).Item2);
	}

	private async void PrinterGhostClean_Click(object sender, RoutedEventArgs e)
	{
		if (PrinterAnyBusyNotice())
		{
			return;
		}
		if (!ElevationService.RequireAdmin())
		{
			SetPrinterReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		Tuple<bool, string, List<string>> scan = null;
		await RunPrinterPanelAsync(L("MÁY IN CHIA SẺ “MA”", "GHOST SHARED PRINTERS"), async () =>
		{
			scan = await PrinterFixService.CleanGhostConnectionsAsync(apply: false);
			return scan.Item2;
		});
		if (scan != null && scan.Item3.Count != 0 && ShowFluentConfirm(this, L("Gỡ các máy in chia sẻ “ma”?", "Remove the ghost shared printers?"), scan.Item3.Count + L(" kết nối", " connections"), scan.Item2 + L("\n\nSao lưu registry trước khi gỡ (tệp .reg - nhấp đúp để trả lại).", "\n\nThe registry is backed up first (.reg file - double-click to restore)."), L("Gỡ", "Remove")))
		{
			await RunPrinterPanelAsync(L("DỌN MÁY IN CHIA SẺ “MA”", "CLEAN GHOST SHARED PRINTERS"), async () => (await PrinterFixService.CleanGhostConnectionsAsync(apply: true)).Item2);
		}
	}

	private async void PrinterEnableLogging_Click(object sender, RoutedEventArgs e)
	{
		await RunPrinterPanelAsync(L("NHẬT KÝ IN + PRINTNOTIFY", "PRINT LOG + PRINTNOTIFY"), async () => (await PrinterFixService.EnablePrintLoggingAsync()).Item2);
	}

	private void FillPrinterErrorColumns()
	{
		if (PnlErrClient == null || PnlErrClient.Children.Count > 0)
		{
			return;
		}
		FontFamily fontFamily = (TryFindResource("MonoFont") as FontFamily) ?? new FontFamily("Consolas");
		foreach (PrinterErrorCatalog.ErrorInfo item in PrinterErrorCatalog.All)
		{
			Grid label = new Grid();
			label.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			label.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			label.Children.Add(new TextBlock
			{
				Text = item.Short,
				TextWrapping = TextWrapping.Wrap,
				FontWeight = FontWeights.SemiBold,
				VerticalAlignment = VerticalAlignment.Center
			});
			TextBlock element = new TextBlock
			{
				Text = ((item.Code == "Policy") ? "“A policy is in effect…”" : item.Code),
				FontFamily = fontFamily,
				FontSize = 11.0,
				Opacity = 0.65,
				Margin = new Thickness(12.0, 0.0, 0.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			Grid.SetColumn(element, 1);
			label.Children.Add(element);
			System.Windows.Controls.CheckBox checkBox = new System.Windows.Controls.CheckBox();
			checkBox.Content = label;
			checkBox.Tag = item;
			checkBox.Margin = new Thickness(0.0, 0.0, 0.0, 6.0);
			checkBox.VerticalContentAlignment = VerticalAlignment.Center;
			checkBox.HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch;
			checkBox.ToolTip = item.Short + "\n" + L("Nguyên nhân: ", "Cause: ") + item.Cause + "\n" + L("Sửa trên: ", "Fix on: ") + item.Where;
			System.Windows.Controls.CheckBox element2 = checkBox;
			StackPanel stackPanel = PrinterErrorCatalog.SideOf(item) switch
			{
				PrinterErrorCatalog.Side.Server => PnlErrServer, 
				PrinterErrorCatalog.Side.Client => PnlErrClient, 
				_ => PnlErrBoth, 
			};
			stackPanel.SizeChanged += (object s, SizeChangedEventArgs e) =>
			{
				label.Width = Math.Max(60.0, e.NewSize.Width - 26.0);
			};
			stackPanel.Children.Add(element2);
		}
		ApplyPrinterErrorFilter();
	}

	private void PrinterErrChip_Checked(object sender, RoutedEventArgs e)
	{
		ApplyPrinterErrorFilter();
	}

	private void TxtPrinterErrorCode_TextChanged(object sender, TextChangedEventArgs e)
	{
		ApplyPrinterErrorFilter();
	}

	private void ApplyPrinterErrorFilter()
	{
		if (GrpErrClient == null || PnlErrClient == null || ChipErrAll == null)
		{
			return;
		}
		string query = TxtPrinterErrorCode?.Text ?? "";
		int num = 0;
		(StackPanel, StackPanel, System.Windows.Controls.RadioButton)[] array = new (StackPanel, StackPanel, System.Windows.Controls.RadioButton)[3]
		{
			(GrpErrClient, PnlErrClient, ChipErrClient),
			(GrpErrServer, PnlErrServer, ChipErrServer),
			(GrpErrBoth, PnlErrBoth, ChipErrBoth)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(StackPanel, StackPanel, System.Windows.Controls.RadioButton) tuple = array[i];
			StackPanel item = tuple.Item1;
			StackPanel item2 = tuple.Item2;
			System.Windows.Controls.RadioButton item3 = tuple.Item3;
			bool flag = ChipErrAll.IsChecked == true || item3.IsChecked == true;
			int num2 = 0;
			foreach (System.Windows.Controls.CheckBox item4 in item2.Children.OfType<System.Windows.Controls.CheckBox>())
			{
				bool flag2 = flag && (item4.IsChecked == true || PrinterErrorCatalog.MatchesQuery((PrinterErrorCatalog.ErrorInfo)item4.Tag, query));
				item4.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
				if (flag2)
				{
					num2++;
				}
			}
			item.Visibility = ((num2 <= 0) ? Visibility.Collapsed : Visibility.Visible);
			num += num2;
		}
		TxtPrinterErrNone.Visibility = ((num != 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void PrinterFixSelectedCodes_Click(object sender, RoutedEventArgs e)
	{
		List<PrinterErrorCatalog.ErrorInfo> list = (from c in new StackPanel[3] { PnlErrClient, PnlErrServer, PnlErrBoth }.SelectMany((StackPanel p) => p.Children.OfType<System.Windows.Controls.CheckBox>())
			where c.IsChecked == true && c.Visibility == Visibility.Visible
			select (PrinterErrorCatalog.ErrorInfo)c.Tag).ToList();
		if (list.Count == 0)
		{
			SetPrinterReport(L("Hãy tích ít nhất 1 lỗi trong danh sách bên trên.", "Tick at least one error in the list above."));
		}
		else
		{
			FixPrinterErrorsAsync(list);
		}
	}

	private void PrinterFix709_Click(object sender, RoutedEventArgs e)
	{
		FixPrinterErrorCodeAsync("709");
	}

	private void TxtPrinterErrorCode_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
	{
		if (e.Key == Key.Return)
		{
			e.Handled = true;
			PrinterFixByTypedCode_Click(sender, e);
		}
	}

	private void PrinterFixByTypedCode_Click(object sender, RoutedEventArgs e)
	{
		string text = TxtPrinterErrorCode?.Text ?? "";
		if (PrinterErrorCatalog.Find(text) == null)
		{
			string text2 = PrinterFixCore.ErrorCodeHint(text);
			string text3 = text.Trim();
			SetPrinterReport(string.IsNullOrWhiteSpace(text) ? L("Hãy gõ mã lỗi Windows hiện ra (vd: 0x0000011b, 709, 6d9) hoặc bấm 1 nút mã lỗi bên dưới.", "Type the Windows error code you see (e.g. 0x0000011b, 709, 6d9) or click an error-code button below.") : (L("Chưa có bộ sửa riêng cho mã “" + text3 + "”.", "No dedicated fix for code “" + text3 + "” yet.") + "\n" + text2 + "\n" + L("Thử nút “Không in được / Offline” — CA05 sẽ chẩn đoán tổng quát.", "Try the “Can't print / Offline” button — CA05 runs a general diagnosis.")));
		}
		else
		{
			FixPrinterErrorCodeAsync(text);
		}
	}

	private async Task FixPrinterErrorCodeAsync(string code)
	{
		PrinterErrorCatalog.ErrorInfo errorInfo = PrinterErrorCatalog.Find(code);
		if (errorInfo != null)
		{
			await FixPrinterErrorsAsync(new List<PrinterErrorCatalog.ErrorInfo> { errorInfo });
		}
	}

	private async Task FixPrinterErrorsAsync(List<PrinterErrorCatalog.ErrorInfo> infos)
	{
		if (infos.Count == 0 || PrinterAnyBusyNotice())
		{
			return;
		}
		if (!ElevationService.RequireAdmin())
		{
			SetPrinterReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		PrinterErrorCatalog.ErrorInfo info = ((infos.Count == 1) ? infos[0] : new PrinterErrorCatalog.ErrorInfo
		{
			Code = string.Join(", ", infos.Select((PrinterErrorCatalog.ErrorInfo i) => i.Code)),
			Short = L($"{infos.Count} mã lỗi", $"{infos.Count} error codes"),
			Cause = string.Join("\n", infos.Select((PrinterErrorCatalog.ErrorInfo i) => "• " + i.Code + ": " + i.Cause)),
			Where = string.Join(", ", infos.Select((PrinterErrorCatalog.ErrorInfo i) => i.Where).Distinct()),
			After = string.Join("\n", infos.Select((PrinterErrorCatalog.ErrorInfo i) => i.After).Distinct()),
			Steps = (from s in infos.SelectMany((PrinterErrorCatalog.ErrorInfo i) => i.Steps).Distinct()
				orderby (s == PrinterErrorCatalog.FixStep.RestartSpooler) ? 1 : 0
				select s).ToArray()
		});
		List<PrinterErrorCatalog.FixStep> steps = info.Steps.Where((PrinterErrorCatalog.FixStep s) => s != PrinterErrorCatalog.FixStep.ShareRpcFix).ToList();
		bool needsShareFix = info.Steps.Contains(PrinterErrorCatalog.FixStep.ShareRpcFix, null);
		List<string> list = ((!steps.Contains(PrinterErrorCatalog.FixStep.DriverInstall)) ? new List<string>() : (await PrinterFixService.GetRemovableUnusedDriversAsync()));
		List<string> drivers = list;
		string bodyText = L("Nguyên nhân: ", "Cause: ") + info.Cause + "\n" + L("Sửa trên: ", "Fix on: ") + info.Where + "\n\n" + L("CA05 sẽ làm:", "CA05 will:") + "\n" + string.Join("\n", steps.Select((PrinterErrorCatalog.FixStep s, int i) => i + 1 + ". " + PrinterErrorCatalog.StepLabel(s))) + (needsShareFix ? ("\n" + (steps.Count + 1) + ". " + PrinterErrorCatalog.StepLabel(PrinterErrorCatalog.FixStep.ShareRpcFix)) : "") + (steps.Contains(PrinterErrorCatalog.FixStep.ClearSpool) ? L("\n\n⚠ Tài liệu đang chờ in sẽ bị xóa (in lại sau khi sửa).", "\n\n⚠ Pending documents will be deleted (print them again after the fix).") : "") + ((drivers.Count == 0) ? "" : (L($"\n\nDriver sẽ gỡ ({drivers.Count}, KHÔNG hoàn tác được):\n", $"\n\nDrivers to remove ({drivers.Count}, CANNOT be undone):\n") + string.Join("\n", from d in drivers.Take(15)
			select "• " + d) + ((drivers.Count > 15) ? "\n…" : "")));
		if (!ShowFluentConfirm(this, L("Sửa lỗi máy in " + info.Code + "?", "Fix printer error " + info.Code + "?"), info.Short, bodyText, L("Sửa ngay", "Fix now")))
		{
			return;
		}
		_printerCodeBusy = true;
		StringBuilder sb = new StringBuilder(L($"=== SỬA LỖI {info.Code} — {info.Short} ===\n", $"=== FIX ERROR {info.Code} — {info.Short} ===\n"));
		try
		{
			SetPrinterReport(sb?.ToString() + L("Đang sửa...", "Fixing..."));
			foreach (PrinterErrorCatalog.FixStep step in steps)
			{
				Tuple<bool, string> tuple2;
				switch (step)
				{
				case PrinterErrorCatalog.FixStep.RestartSpooler:
					await PrinterFixService.SetSpoolerAutomaticAsync();
					tuple2 = await PrinterFixService.RestartSpoolerAsync();
					break;
				case PrinterErrorCatalog.FixStep.ClearSpool:
					tuple2 = await PrinterFixService.ClearSpoolFolderAsync();
					break;
				case PrinterErrorCatalog.FixStep.FirewallSharing:
					tuple2 = await PrinterFixService.EnableFirewallSharingAsync();
					break;
				case PrinterErrorCatalog.FixStep.NetworkServices:
					tuple2 = await PrinterFixService.EnableNetworkSharingServicesAsync();
					break;
				case PrinterErrorCatalog.FixStep.CopyMscms:
					tuple2 = await Task.Run((Func<Tuple<bool, string>>)PrinterFixService.CopyMscmsToDriverFolders);
					break;
				case PrinterErrorCatalog.FixStep.PrintFeatures:
					tuple2 = await PrinterFixService.EnablePrintFeaturesAsync();
					break;
				case PrinterErrorCatalog.FixStep.BringOnline:
					tuple2 = await PrinterFixService.BringAllPrintersOnlineAsync();
					break;
				case PrinterErrorCatalog.FixStep.LegacyDefault:
				{
					bool flag = PrinterFixService.SetLegacyDefaultPrinterMode();
					tuple2 = Tuple.Create(flag, flag ? L("Đã tắt “Windows tự quản lý máy in mặc định”.", "Turned off “Let Windows manage my default printer”.") : L("Không đổi được cài đặt máy in mặc định.", "Could not change the default printer setting."));
					break;
				}
				case PrinterErrorCatalog.FixStep.OpenCredentials:
					try
					{
						Process.Start(new ProcessStartInfo("control.exe", "/name Microsoft.CredentialManager")
						{
							UseShellExecute = true
						});
						tuple2 = Tuple.Create(item1: true, L("Đã mở Credential Manager → Windows Credentials → Add a Windows credential.", "Opened Credential Manager → Windows Credentials → Add a Windows credential."));
					}
					catch (Exception ex)
					{
						tuple2 = Tuple.Create(item1: false, L("Không mở được Credential Manager: ", "Could not open Credential Manager: ") + ex.Message);
					}
					break;
				case PrinterErrorCatalog.FixStep.SpoolFolder:
					tuple2 = await PrinterFixService.FixSpoolFolderAsync();
					break;
				case PrinterErrorCatalog.FixStep.DriverInstall:
					tuple2 = await PrinterFixService.FixDriverInstallAsync(drivers);
					break;
				case PrinterErrorCatalog.FixStep.SpoolerCrash:
				{
					PrinterFixService.CrashAnalysis crashAnalysis = await PrinterFixService.AnalyzeSpoolerCrashesAsync();
					tuple2 = Tuple.Create(item1: true, crashAnalysis.Report + (crashAnalysis.CanIsolate ? L("\n→ Bấm “\ud83e\uddef Spooler hay tự tắt: tìm thủ phạm” để cô lập (có hoàn tác).", "\n→ Click “\ud83e\uddef Spooler Keeps Stopping: Find Culprit” to isolate it (undoable).") : ""));
					break;
				}
				case PrinterErrorCatalog.FixStep.GhostScan:
				{
					Tuple<bool, string, List<string>> tuple = await PrinterFixService.CleanGhostConnectionsAsync(apply: false);
					tuple2 = Tuple.Create(tuple.Item1, tuple.Item2 + ((tuple.Item3.Count > 0) ? L("\n→ Bấm “\ud83d\udc7b Dọn máy in chia sẻ “ma”” để gỡ (có sao lưu).", "\n→ Click “\ud83d\udc7b Clean Ghost Shared Printers” to remove them (backed up).") : ""));
					break;
				}
				default:
					continue;
				}
				sb.AppendLine((tuple2.Item1 ? "✓ " : "✗ ") + PrinterErrorCatalog.StepLabel(step));
				if (!string.IsNullOrWhiteSpace(tuple2.Item2))
				{
					sb.AppendLine("   " + tuple2.Item2.Replace("\n", "\n   "));
				}
				SetPrinterReport(sb.ToString());
			}
			sb.AppendLine("\n" + L("Tiếp theo: ", "Next: ") + info.After);
			try
			{
				List<string> list2 = (await PrinterFixService.GetQueuesAsync()).Where((PrinterFixService.PrinterQueueInfo q) => !q.IsVirtual).SelectMany((PrinterFixService.PrinterQueueInfo q) => PrinterErrorCatalog.BrandTips(q.Name, q.DriverName)).Distinct()
					.Take(4)
					.ToList();
				if (list2.Count > 0)
				{
					sb.AppendLine(L("\nMẹo theo hãng máy in của bạn:\n• ", "\nTips for your printer brand:\n• ") + string.Join("\n• ", list2));
				}
			}
			catch
			{
			}
			SetPrinterReport(sb.ToString().TrimEnd());
		}
		catch (Exception ex2)
		{
			SetPrinterReport(sb?.ToString() + "\n" + L("Lỗi: ", "Error: ") + ex2.Message);
		}
		finally
		{
			_printerCodeBusy = false;
		}
		if (needsShareFix)
		{
			PrinterShareFix_Click(this, new RoutedEventArgs());
		}
	}

	private static string Tr(string s)
	{
		return LanguageManager.Translate(s ?? "");
	}

	private static Tuple<bool, string> R(Tuple<bool, string> r)
	{
		return Tuple.Create(r.Item1, Tr(r.Item2));
	}

	private void RefreshPrinterFixAllUndoButton()
	{
		try
		{
			if (BtnPrinterFixAllUndo != null)
			{
				BtnPrinterFixAllUndo.Visibility = ((!File.Exists(PrinterFixService.FixAllUndoFile)) ? Visibility.Collapsed : Visibility.Visible);
			}
		}
		catch
		{
		}
	}

	private async Task<List<PrinterFixService.PrinterDiagnosis>> DiagnoseAllPrintersAsync(Action<int, int> progress)
	{
		PrinterFixService.DiagnoseShared shared = await PrinterFixService.ReadDiagnoseSharedAsync();
		List<PrinterFixService.PrinterQueueInfo> queues = shared.Queues.Where((PrinterFixService.PrinterQueueInfo q) => !q.IsVirtual).ToList();
		int qi = 0;
		return (await Task.WhenAll(queues.Select(async (PrinterFixService.PrinterQueueInfo q) =>
		{
			PrinterFixService.PrinterDiagnosis result = await PrinterFixService.DiagnoseAsync(q.Name, _printerSpoolerRestartFailures, shared);
			progress?.Invoke(Interlocked.Increment(ref qi), queues.Count);
			return result;
		}))).Where((PrinterFixService.PrinterDiagnosis d) => d?.Queue != null).ToList();
	}

	private async void PrinterFixAll_Click(object sender, RoutedEventArgs e)
	{
		List<PrinterFixAllPlan.StepResult> results;
		string header;
		int stagePct;
		string stageText;
		if (_fixAllCts != null)
		{
			_fixAllCts.Cancel();
			HeroPrinter.ActionEnabled = false;
			HeroPrinter.ActionText = L("Đang hủy…", "Cancelling…");
			Status(L("Đang hủy — bước đang chạy làm xong rồi dừng.", "Cancelling — the running step finishes, then it stops."));
		}
		else if (!ElevationService.RequireAdmin())
		{
			SetPrinterReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (PrinterAnyBusyNotice())
			{
				return;
			}
			_printerBusy = true;
			HeroPrinter.ShowProgress = true;
			HeroPrinter.BeginBusy(L("Đang tự động sửa máy in…", "Auto-fixing printers…"), L("Kiểm tra dịch vụ in (Spooler)…", "Checking the print service (Spooler)…"));
			CancellationTokenSource cts = (_fixAllCts = new CancellationTokenSource());
			CancellationToken ct = cts.Token;
			HeroPrinter.ActionText = L("Hủy", "Cancel");
			HeroPrinter.ActionEnabled = true;
			bool done = false;
			results = new List<PrinterFixAllPlan.StepResult>();
			List<string> manual = new List<string>();
			List<PrinterFixAllPlan.UndoEntry> undo = new List<PrinterFixAllPlan.UndoEntry>();
			header = L("=== SỬA TẤT CẢ LỖI MÁY IN ===", "=== FIX ALL PRINTER PROBLEMS ===");
			stagePct = 4;
			stageText = "";
			PrinterFixService.ServiceWaitTick += OnWait;
			try
			{
				_ = 17;
				try
				{
					List<PrinterFixService.PrinterDiagnosis> diags = new List<PrinterFixService.PrinterDiagnosis>();
					List<Tuple<string, PrinterFixService.PrinterJobInfo>> stuck = new List<Tuple<string, PrinterFixService.PrinterJobInfo>>();
					List<string> drivers = new List<string>();
					List<Tuple<string, string>> oldDiscovery = new List<Tuple<string, string>>();
					PrinterFixAllPlan.Facts facts = new PrinterFixAllPlan.Facts();
					PrinterFixService.SpoolerInfo spoolerInfo = await Task.Run((Func<PrinterFixService.SpoolerInfo>)PrinterFixService.GetSpoolerInfo);
					facts.SpoolerRunning = spoolerInfo.Running;
					facts.SpoolerAutomatic = string.Equals(spoolerInfo.StartType, "Auto", StringComparison.OrdinalIgnoreCase);
					PrinterFixAllPlan.Facts facts2 = facts;
					facts2.RpcRunning = await Task.Run(() => PrinterFixService.GetServiceState("RpcSs").Item1);
					await PrinterFixAllPlan.RunAsync(PrinterFixAllPlan.Build(facts).Take(1), riskyAgreed: true, Exec, OnStart, OnDone, null, ct);
					Stage(8, L("Đọc danh sách máy in…", "Reading the printer list…"));
					List<PrinterFixService.PrinterDiagnosis> list = diags;
					list.AddRange(await DiagnoseAllPrintersAsync((int n, int total) =>
					{
						HeroPrinter.UpdateStage(8 + 10 * n / Math.Max(1, total), L($"Đã kiểm tra {n}/{total} máy in", $"Checked {n}/{total} printers"));
					}));
					List<PrinterFixService.PrinterQueueInfo> queues = diags.Select((PrinterFixService.PrinterDiagnosis printerDiagnosis2) => printerDiagnosis2.Queue).ToList();
					PrinterFixCore.IssueKind[] fixKinds = new PrinterFixCore.IssueKind[3]
					{
						PrinterFixCore.IssueKind.QueuePaused,
						PrinterFixCore.IssueKind.WorkOffline,
						PrinterFixCore.IssueKind.SnmpFalseOffline
					};
					foreach (PrinterFixService.PrinterDiagnosis item in diags)
					{
						foreach (PrinterFixCore.PrinterIssue item2 in item.Issues.Where((PrinterFixCore.PrinterIssue i) => i.IsHardwareFault || !i.Fixable))
						{
							manual.Add(item.Queue.Name + " — " + Tr(item2.Title) + (string.IsNullOrWhiteSpace(item2.ManualAction) ? "" : (": " + Tr(item2.ManualAction))));
						}
						if (item.Issues.Any((PrinterFixCore.PrinterIssue i) => fixKinds.Contains(i.Kind, null)))
						{
							facts.PausedOrOffline++;
						}
						if (item.Issues.Any((PrinterFixCore.PrinterIssue i) => i.IsHardwareFault))
						{
							continue;
						}
						foreach (PrinterFixService.PrinterJobInfo item3 in item.Queue.Jobs.Where((PrinterFixService.PrinterJobInfo j) => PrinterFixCore.IsStuckJob(j.StatusFlags, j.AgeMinutes)))
						{
							stuck.Add(Tuple.Create(item.Queue.Name, item3));
						}
					}
					Stage(19, L("Kiểm tra thư mục spool, chia sẻ, driver…", "Checking the spool folder, sharing, drivers…"));
					facts.StuckJobs = stuck.Count;
					facts2 = facts;
					facts2.SpoolFolderOk = await Task.Run((Func<bool>)PrinterFixService.SpoolFolderOk);
					List<PrinterFixService.PrinterQueueInfo> capt = queues.Where((PrinterFixService.PrinterQueueInfo q) => PrinterFixCore.IsCanonCaptPrinter(q.Name, q.DriverName)).ToList();
					facts.HasCanonCapt = capt.Count > 0;
					facts2 = facts;
					facts2.UsesSharing = await Task.Run((Func<bool>)PrinterFixService.UsesPrinterSharing);
					facts.ShareRpcAlreadySet = ShareFixesAlreadySet();
					facts.AnyNetworkPrinter = queues.Any((PrinterFixService.PrinterQueueInfo q) => q.IsNetwork);
					await Task.Run(() =>
					{
						string[] discoveryServiceNames = PrinterDiscovery.DiscoveryServiceNames;
						foreach (string text6 in discoveryServiceNames)
						{
							Tuple<bool, string> serviceState = PrinterFixService.GetServiceState(text6);
							if (PrinterFixAllPlan.DiscoveryServiceBroken(serviceState.Item1, serviceState.Item2))
							{
								facts.DiscoveryServicesDown++;
							}
							if (PrinterFixAllPlan.DiscoveryTargetMode(text6, serviceState.Item2) != null)
							{
								oldDiscovery.Add(Tuple.Create(text6, serviceState.Item2));
							}
						}
					});
					facts2 = facts;
					facts2.GhostShares = (await PrinterFixService.CleanGhostConnectionsAsync(apply: false)).Item3.Count;
					List<string> ports = await Task.Run((Func<List<string>>)PrinterFixService.GetGhostTcpPorts);
					facts.GhostPorts = ports.Count;
					List<string> list2 = drivers;
					list2.AddRange(await PrinterFixService.GetRemovableUnusedDriversAsync());
					facts.UnusedDrivers = drivers.Count;
					facts.RealPrinters = queues.Count;
					facts2 = facts;
					bool flag = queues.Count == 0;
					if (!flag)
					{
						flag = (await PrinterFixService.GetQueuesAsync()).Any((PrinterFixService.PrinterQueueInfo q) => q.IsDefault);
					}
					facts2.HasDefault = flag;
					facts.WindowsManagesDefault = PrinterFixService.GetLegacyDefaultPrinterMode() != 1;
					string text = await Task.Run((Func<string>)PrinterFixService.UserHiveNote);
					if (text != null)
					{
						manual.Add(text);
					}
					int crashes = (await PrinterFixService.GetSpoolerCrashesAsync(14)).Count;
					await Task.Run(() =>
					{
						facts.MscmsMissing = PrinterFixService.MscmsMissing();
						if (facts.UsesSharing)
						{
							facts.LanServicesDown = PrinterFixService.LanServicesDown();
							facts.FirewallSharingOff = PrinterFixService.FirewallSharingOff();
							facts.GuestSmbNeeded = PrinterFixService.GuestSmbNeeded();
						}
						if (crashes > 0)
						{
							facts.CsrServers = PrinterFixService.CsrServerCount();
						}
						facts.SpoolerCrashes = crashes;
						facts.IsolationPolicyOff = PrinterFixService.GetDriverIsolationPolicy() == 0;
					});
					if (crashes > 0)
					{
						manual.Add(L($"Spooler đã sập {crashes} lần trong 14 ngày → bấm “\ud83e\uddef Spooler hay tự tắt: tìm thủ phạm”.", $"The Spooler crashed {crashes} times in 14 days → click “\ud83e\uddef Spooler Keeps Stopping: Find Culprit”."));
					}
					List<PrinterFixAllPlan.Step> plan = PrinterFixAllPlan.Build(facts).Skip(1).ToList();
					bool riskyAgreed = false;
					List<PrinterFixAllPlan.Step> list3 = PrinterFixAllPlan.RiskySteps(plan);
					if (list3.Count > 0 && !ct.IsCancellationRequested)
					{
						string text2 = ((stuck.Count == 0) ? "" : (L("\n\nTài liệu sẽ bị hủy:\n", "\n\nDocuments to cancel:\n") + string.Join("\n", from t in stuck.Take(10)
							select "• " + t.Item1 + ": " + (string.IsNullOrWhiteSpace(t.Item2.DocumentName) ? ("#" + t.Item2.Id) : t.Item2.DocumentName)) + ((stuck.Count > 10) ? "\n…" : "")));
						string text3 = ((drivers.Count == 0) ? "" : (L("\n\nDriver sẽ gỡ:\n", "\n\nDrivers to remove:\n") + string.Join("\n", from text6 in drivers.Take(10)
							select "• " + text6) + ((drivers.Count > 10) ? "\n…" : "")));
						string text4 = ((ports.Count == 0) ? "" : (L("\n\nCổng sẽ xóa:\n", "\n\nPorts to delete:\n") + string.Join("\n", from x in ports.Take(10)
							select "• " + x) + ((ports.Count > 10) ? "\n…" : "")));
						string text5 = ((capt.Count == 0) ? "" : (L("\n\nMáy Canon LBP sẽ kiểm tra cổng (có thể xóa + tạo lại hàng đợi):\n", "\n\nCanon LBP printers to check (the queue may be removed + re-created):\n") + string.Join("\n", from q in capt.Take(10)
							select "• " + q.Name + " (" + (string.IsNullOrEmpty(q.PortName) ? "?" : q.PortName) + ")")));
						riskyAgreed = ShowFluentConfirm(this, L("Cho phép các bước có ảnh hưởng?", "Allow the steps that change more?"), L($"{list3.Count} bước cần bạn đồng ý", $"{list3.Count} steps need your OK"), PrinterFixAllPlan.ConsentText(plan) + text2 + text5 + text4 + text3 + L("\n\n“Chỉ chạy bước an toàn”: CA05 vẫn sửa các bước còn lại và bỏ qua các bước trên.", "\n\n“Safe Steps Only”: CA05 still runs the other steps and skips the ones above."), L("Đồng ý, sửa tất cả", "Agree, Fix All"), isDanger: true, MessageBoxButton.YesNo, L("Chỉ chạy bước an toàn", "Safe Steps Only"));
					}
					await PrinterFixAllPlan.RunAsync(plan, riskyAgreed, Exec, OnStart, OnDone, results.ToList(), ct);
					PrinterFixAllPlan.StepResult r = await AutoInstallMissingDriversAsync(Stage, Show, manual, ct);
					OnDone(r);
					r = await FixScannersAsync(Stage, Show, manual, undo, ct);
					OnDone(r);
					if (undo.Count > 0)
					{
						try
						{
							string fixAllUndoFile = PrinterFixService.FixAllUndoFile;
							Directory.CreateDirectory(Path.GetDirectoryName(fixAllUndoFile));
							File.WriteAllText(fixAllUndoFile, PrinterFixAllPlan.MergeUndo(File.Exists(fixAllUndoFile) ? File.ReadAllText(fixAllUndoFile) : "", undo));
						}
						catch (Exception ex)
						{
							manual.Add(L("Không ghi được sổ hoàn tác: ", "Could not save the undo record: ") + ex.Message);
						}
					}
					StringBuilder tail = new StringBuilder("\n" + PrinterFixAllPlan.Summary(results));
					if (ct.IsCancellationRequested)
					{
						tail.Append(L(" · Đã hủy giữa chừng — các bước sau bị bỏ qua.", " · Cancelled midway — the remaining steps were skipped."));
					}
					if (results.Any((PrinterFixAllPlan.StepResult stepResult) => stepResult.Outcome == PrinterFixAllPlan.Outcome.Done) && diags.Count > 0)
					{
						Stage(95, L("Kiểm tra lại sau khi sửa…", "Checking again after the fix…"));
						List<PrinterFixService.PrinterDiagnosis> source = await DiagnoseAllPrintersAsync(null);
						tail.Append(L("\n\nTRƯỚC → SAU:", "\n\nBEFORE → AFTER:"));
						foreach (PrinterFixService.PrinterDiagnosis d in diags)
						{
							PrinterFixService.PrinterDiagnosis printerDiagnosis = source.FirstOrDefault((PrinterFixService.PrinterDiagnosis x) => string.Equals(x.Queue.Name, d.Queue.Name, StringComparison.OrdinalIgnoreCase));
							List<string> after = ((printerDiagnosis == null) ? new List<string> { L("không còn thấy máy in", "printer no longer listed") } : printerDiagnosis.Issues.Select((PrinterFixCore.PrinterIssue i) => Tr(i.Title)).ToList());
							tail.Append("\n").Append(PrinterFixAllPlan.BeforeAfterLine(d.Queue.Name, d.Issues.Select((PrinterFixCore.PrinterIssue i) => Tr(i.Title)), after));
						}
					}
					if (manual.Count > 0)
					{
						tail.Append(L("\n\nCẦN LÀM TAY (lỗi phần cứng / cấu hình máy in):\n", "\n\nDO BY HAND (hardware / printer setup):\n") + string.Join("\n", from f in manual.Distinct()
							select "→ " + f));
					}
					tail.Append(L("\n\nTiếp theo: bấm “\ud83d\udcc4 In trang test”.", "\n\nNext: click “\ud83d\udcc4 Print test page”."));
					if (undo.Count > 0)
					{
						tail.Append(L(" Muốn trả lại như cũ: bấm “↶ Hoàn tác lượt sửa vừa rồi”.", " To put things back: click “↶ Undo the Last Fix Run”."));
					}
					Show(tail.ToString());
					done = !ct.IsCancellationRequested && results.All((PrinterFixAllPlan.StepResult stepResult) => stepResult.Outcome != PrinterFixAllPlan.Outcome.Failed);
					async Task<Tuple<bool, string>> Exec(PrinterFixAllPlan.StepId id)
					{
						switch (id)
						{
						case PrinterFixAllPlan.StepId.SpoolerService:
						{
							StringBuilder sb = new StringBuilder();
							bool ok = true;
							if (!facts.RpcRunning)
							{
								Tuple<bool, string> tuple10 = await Task.Run(() => PrinterFixService.StartServiceWait("RpcSs"));
								ok &= tuple10.Item1;
								sb.AppendLine("RPC: " + Tr(tuple10.Item2));
							}
							string oldMode = await Task.Run(() => PrinterFixService.GetServiceState("Spooler").Item2);
							Tuple<bool, string> auto = await PrinterFixService.SetSpoolerAutomaticAsync();
							if (auto.Item1 && !facts.SpoolerAutomatic)
							{
								undo.Add(new PrinterFixAllPlan.UndoEntry
								{
									Kind = "service",
									Target = "Spooler",
									Old = oldMode
								});
							}
							Tuple<bool, string> tuple11 = await PrinterFixService.StartSpoolerAsync();
							sb.Append(Tr(auto.Item2) + " " + Tr(tuple11.Item2));
							return Tuple.Create(ok && auto.Item1 && tuple11.Item1, sb.ToString());
						}
						case PrinterFixAllPlan.StepId.QueueState:
						{
							StringBuilder sb = new StringBuilder();
							bool ok = true;
							foreach (PrinterFixService.PrinterDiagnosis d2 in diags)
							{
								string n = d2.Queue.Name;
								if (d2.Issues.Any((PrinterFixCore.PrinterIssue i) => i.Kind == PrinterFixCore.IssueKind.QueuePaused))
								{
									Tuple<bool, string> tuple7 = await PrinterFixService.ResumeQueueAsync(n);
									ok &= tuple7.Item1;
									sb.AppendLine(n + ": " + Tr(tuple7.Item2));
								}
								if (d2.Issues.Any((PrinterFixCore.PrinterIssue i) => i.Kind == PrinterFixCore.IssueKind.WorkOffline))
								{
									Tuple<bool, string> tuple8 = await Task.Run(() => PrinterFixService.TrySetWorkOnline(n));
									ok &= tuple8.Item1;
									sb.AppendLine(n + ": " + tuple8.Item2);
								}
								if (d2.Issues.Any((PrinterFixCore.PrinterIssue i) => i.Kind == PrinterFixCore.IssueKind.SnmpFalseOffline))
								{
									Tuple<bool, string> tuple9 = await PrinterFixService.SetSnmpOffAsync(d2.Port?.Name ?? d2.Queue.PortName);
									ok &= tuple9.Item1;
									sb.AppendLine(n + ": " + Tr(tuple9.Item2));
								}
							}
							return Tuple.Create(ok, sb.ToString());
						}
						case PrinterFixAllPlan.StepId.StuckJobs:
						{
							foreach (Tuple<string, PrinterFixService.PrinterJobInfo> item4 in stuck)
							{
								await PrinterFixService.CancelJobAsync(item4.Item1, item4.Item2.Id);
							}
							HashSet<string> listed = new HashSet<string>(stuck.Select((Tuple<string, PrinterFixService.PrinterJobInfo> t) => t.Item1 + "#" + t.Item2.Id));
							List<string> list4 = (await PrinterFixService.GetQueuesAsync()).SelectMany((PrinterFixService.PrinterQueueInfo q) => q.Jobs.Select((PrinterFixService.PrinterJobInfo j) => q.Name + "#" + j.Id)).ToList();
							int num = Enumerable.Count(list4, listed.Contains);
							if (num == 0)
							{
								return Tuple.Create(item1: true, L($"Đã hủy {stuck.Count} tài liệu kẹt.", $"Cancelled {stuck.Count} stuck documents."));
							}
							if (!PrinterSpoolerLogic.CanClearSpoolFolder(list4, listed))
							{
								return Tuple.Create(item1: false, L($"Còn {num} tài liệu chưa hủy được. Máy in khác đang có tài liệu chờ in nên CA05 không dọn thư mục spool.", $"{num} documents could not be cancelled. Other printers have pending jobs, so the spool folder was left alone."));
							}
							return R(await PrinterFixService.ClearSpoolFolderAsync());
						}
						case PrinterFixAllPlan.StepId.SpoolFolder:
							return R(await PrinterFixService.FixSpoolFolderAsync());
						case PrinterFixAllPlan.StepId.CanonCapt:
						{
							PrinterFixService.CaptFixResult captFixResult = await PrinterFixService.FixCanonCaptAsync(await PrinterFixService.GetQueuesAsync());
							if (!string.IsNullOrEmpty(captFixResult.UsbPortListBackup))
							{
								undo.Add(new PrinterFixAllPlan.UndoEntry
								{
									Kind = "regfile",
									Target = captFixResult.UsbPortListBackup
								});
							}
							foreach (var item5 in captFixResult.PortChanges.Where(((string Name, string Driver, string OldPort) x) => !string.IsNullOrWhiteSpace(x.OldPort)))
							{
								undo.Add(new PrinterFixAllPlan.UndoEntry
								{
									Kind = "captqueue",
									Target = item5.Name,
									Old = item5.Driver + "|" + item5.OldPort
								});
							}
							manual.AddRange(captFixResult.Manual.Select(Tr));
							string text6 = string.Join("\n", captFixResult.Fixed.Concat(captFixResult.NotFixed).Select(Tr));
							return Tuple.Create(captFixResult.NotFixed.Count == 0, (text6.Length > 0) ? text6 : L("Máy Canon LBP đã đúng cổng.", "The Canon LBP is already on the right port."));
						}
						case PrinterFixAllPlan.StepId.ShareRpc:
						{
							string text8 = Tr(ApplyShareFixes(out var allOk, out var written));
							if (written > 0)
							{
								undo.Add(new PrinterFixAllPlan.UndoEntry
								{
									Kind = "sharerpc"
								});
							}
							return Tuple.Create(allOk, text8 + L("Nên chạy trên cả máy chia sẻ và máy kết nối.", "Run this on both the sharing PC and the connecting PC."));
						}
						case PrinterFixAllPlan.StepId.Mscms:
							return R(await Task.Run((Func<Tuple<bool, string>>)PrinterFixService.CopyMscmsToDriverFolders));
						case PrinterFixAllPlan.StepId.LanSharing:
						{
							Tuple<bool, string> auto = await PrinterFixService.EnableNetworkSharingServicesAsync();
							Tuple<bool, string> tuple5 = await PrinterFixService.EnableFirewallSharingAsync();
							return Tuple.Create(auto.Item1 && tuple5.Item1, Tr(auto.Item2) + "\n" + Tr(tuple5.Item2));
						}
						case PrinterFixAllPlan.StepId.GuestSmb:
						{
							Tuple<bool, string> tuple = await Task.Run(() => PrinterFixService.SetGuestShareAccess(allow: true));
							if (tuple.Item1)
							{
								undo.Add(new PrinterFixAllPlan.UndoEntry
								{
									Kind = "guestsmb"
								});
							}
							return Tuple.Create(tuple.Item1, Tr(tuple.Item2));
						}
						case PrinterFixAllPlan.StepId.CsrCache:
						{
							Tuple<bool, string, string> tuple12 = await PrinterFixService.ClearCsrCacheAsync();
							if (tuple12.Item3 != null && tuple12.Item1)
							{
								undo.Add(new PrinterFixAllPlan.UndoEntry
								{
									Kind = "regfile",
									Target = tuple12.Item3
								});
							}
							return Tuple.Create(tuple12.Item1, tuple12.Item2);
						}
						case PrinterFixAllPlan.StepId.DriverIsolation:
						{
							Tuple<bool, string, string> tuple13 = await Task.Run((Func<Tuple<bool, string, string>>)PrinterFixService.ClearDriverIsolationPolicy);
							if (tuple13.Item1 && tuple13.Item3 != null)
							{
								undo.Add(new PrinterFixAllPlan.UndoEntry
								{
									Kind = "isolationpolicy",
									Old = tuple13.Item3
								});
							}
							return Tuple.Create(tuple13.Item1, tuple13.Item2);
						}
						case PrinterFixAllPlan.StepId.Discovery:
						{
							List<string> source2 = await PrinterFixService.FixDiscoveryServicesAsync();
							foreach (Tuple<string, string> item6 in oldDiscovery)
							{
								undo.Add(new PrinterFixAllPlan.UndoEntry
								{
									Kind = "service",
									Target = item6.Item1,
									Old = item6.Item2
								});
							}
							return Tuple.Create(source2.All((string x) => x.StartsWith("✓")), string.Join("\n", source2.Select(Tr)));
						}
						case PrinterFixAllPlan.StepId.GhostShares:
						{
							DateTime before = DateTime.Now.AddSeconds(-2.0);
							Tuple<bool, string, List<string>> tuple6 = await PrinterFixService.CleanGhostConnectionsAsync(apply: true);
							try
							{
								FileInfo fileInfo = (from x in new DirectoryInfo(PrinterFixService.PrinterBackupDir).GetFiles("PrinterConnections_*.reg")
									where x.LastWriteTime >= before
									orderby x.LastWriteTime descending
									select x).FirstOrDefault();
								if (fileInfo != null)
								{
									undo.Add(new PrinterFixAllPlan.UndoEntry
									{
										Kind = "regfile",
										Target = fileInfo.FullName
									});
								}
							}
							catch
							{
							}
							return Tuple.Create(tuple6.Item1, tuple6.Item2);
						}
						case PrinterFixAllPlan.StepId.GhostPorts:
						{
							Tuple<bool, string, string> tuple4 = await PrinterFixService.RemoveGhostTcpPortsAsync();
							if (tuple4.Item3 != null)
							{
								undo.Add(new PrinterFixAllPlan.UndoEntry
								{
									Kind = "regfile",
									Target = tuple4.Item3
								});
							}
							return Tuple.Create(tuple4.Item1, tuple4.Item2);
						}
						case PrinterFixAllPlan.StepId.UnusedDrivers:
						{
							StringBuilder sb = new StringBuilder();
							bool ok = true;
							foreach (string item7 in drivers)
							{
								Tuple<bool, string> tuple3 = await PrinterFixService.RemovePrinterDriverAsync(item7);
								ok &= tuple3.Item1;
								sb.AppendLine(Tr(tuple3.Item2));
							}
							return Tuple.Create(ok, sb.ToString());
						}
						case PrinterFixAllPlan.StepId.DefaultPrinter:
						{
							StringBuilder sb = new StringBuilder();
							bool ok = true;
							if (facts.WindowsManagesDefault)
							{
								int? legacyDefaultPrinterMode = PrinterFixService.GetLegacyDefaultPrinterMode();
								bool flag3 = PrinterFixService.SetLegacyDefaultPrinterMode();
								ok &= flag3;
								if (flag3)
								{
									undo.Add(new PrinterFixAllPlan.UndoEntry
									{
										Kind = "legacydefault",
										Old = (legacyDefaultPrinterMode?.ToString() ?? "<none>")
									});
								}
								sb.AppendLine(flag3 ? L("Đã tắt “Windows quản lý máy in mặc định”.", "Turned off “Let Windows manage my default printer”.") : L("Không đổi được cài đặt máy in mặc định.", "Could not change the default printer setting."));
							}
							if (!facts.HasDefault)
							{
								string text7 = PrinterFixAllPlan.PickFallbackDefault((await PrinterFixService.GetQueuesAsync()).Select((PrinterFixService.PrinterQueueInfo q) => new PrinterFixAllPlan.QueueCandidate
								{
									Name = q.Name,
									IsVirtual = q.IsVirtual,
									IsNetwork = q.IsNetwork,
									WorkOffline = q.WorkOffline,
									IsPaused = q.IsPaused,
									StatusFlags = q.QueueStatusFlags
								}));
								if (text7 != null)
								{
									Tuple<bool, string> tuple2 = await PrinterFixService.SetDefaultPrinterAsync(text7);
									ok &= tuple2.Item1;
									sb.AppendLine(Tr(tuple2.Item2));
								}
								else
								{
									sb.AppendLine(L("Không có máy in thật nào đang sẵn sàng để đặt làm mặc định — bật máy in rồi chọn mặc định bằng tay.", "No real printer is ready to become the default — turn a printer on, then pick the default by hand."));
								}
							}
							return Tuple.Create(ok, sb.ToString());
						}
						case PrinterFixAllPlan.StepId.RestartSpooler:
							return R(await PrinterFixService.RestartSpoolerAsync());
						default:
						{
							bool flag2 = PrinterFixService.OpenWindowsTroubleshooter();
							return Tuple.Create(flag2, flag2 ? L("Đã mở Cài đặt → Khắc phục sự cố. Chọn “Máy in” rồi bấm Chạy.", "Opened Settings → Troubleshoot. Pick “Printer”, then Run.") : L("Không mở được trang Khắc phục sự cố.", "Could not open the Troubleshoot page."));
						}
						}
					}
				}
				catch (Exception ex2)
				{
					SetPrinterReport(L("Lỗi khi sửa máy in: ", "Printer repair failed: ") + ex2.Message);
				}
			}
			finally
			{
				PrinterFixService.ServiceWaitTick -= OnWait;
				_fixAllCts = null;
				cts.Dispose();
				await HeroPrinter.EndBusyAsync(done, L("Đã sửa xong — xem kết quả bên dưới", "Done — see the results below"));
				_printerBusy = false;
				await RefreshPrinterOverviewAsync();
			}
		}
		void OnDone(PrinterFixAllPlan.StepResult item)
		{
			results.Add(item);
			Show("");
		}
		void OnStart(PrinterFixAllPlan.Step s)
		{
			Stage((s.Id == PrinterFixAllPlan.StepId.SpoolerService) ? 4 : (20 + 70 * (int)s.Id / 17), s.Title + "…");
			Show(L("… đang chạy: ", "… running: ") + s.Title);
		}
		void OnWait(string svc, int sec, bool stopping)
		{
			HeroPrinter.UpdateStage(stagePct, stageText + " " + (stopping ? L($"(chờ {svc} dừng… {sec} giây)", $"(waiting for {svc} to stop… {sec} s)") : L($"(chờ {svc} chạy… {sec} giây)", $"(waiting for {svc} to start… {sec} s)")));
		}
		void Show(string text6)
		{
			SetPrinterReport(header + "\n" + string.Join("\n", results.Select(PrinterFixAllPlan.Line)) + ((text6.Length > 0) ? ("\n" + text6) : ""));
		}
		void Stage(int pct, string text6)
		{
			stagePct = pct;
			stageText = text6;
			HeroPrinter.UpdateStage(pct, text6);
		}
	}

	private async Task<PrinterFixAllPlan.StepResult> AutoInstallMissingDriversAsync(Action<int, string> stage, Action<string> show, List<string> manual, CancellationToken ct)
	{
		PrinterFixAllPlan.Step step = new PrinterFixAllPlan.Step
		{
			Title = L("Driver máy in còn thiếu", "Missing printer drivers")
		};
		if (ct.IsCancellationRequested)
		{
			return Res(PrinterFixAllPlan.Outcome.Skipped, L("đã hủy", "cancelled"));
		}
		stage(90, L("Tìm máy in thiếu driver…", "Looking for printers without a driver…"));
		show(L("… đang chạy: ", "… running: ") + step.Title);
		List<DetectedPrinter> needy = (await PrinterDriverCatalogService.DetectAsync()).Where(PrinterDriverAutoPlan.NeedsInstall).ToList();
		if (needy.Count == 0)
		{
			return Res(PrinterFixAllPlan.Outcome.Skipped, L("không máy in nào thiếu driver", "no printer is missing a driver"));
		}
		stage(91, L("Tải danh mục driver…", "Loading the driver catalog…"));
		PrinterDriverCatalogData catalog = (await PrinterDriverCatalogService.LoadAsync()).Catalog;
		if (catalog == null)
		{
			return Res(PrinterFixAllPlan.Outcome.Skipped, L($"{needy.Count} máy in thiếu driver nhưng không tải được danh mục driver — bấm “Cài máy in tự động” để thử lại", $"{needy.Count} printers have no driver but the driver catalog could not be loaded — click “Install Printers Automatically” to retry"));
		}
		(List<PrinterDriverAutoPlan.Item>, List<PrinterDriverAutoPlan.Item>) tuple = PrinterDriverAutoPlan.Decide(needy, catalog, PrinterDriverCatalogService.MachineOs, PrinterDriverCatalogService.MachineArch);
		List<PrinterDriverAutoPlan.Item> install = tuple.Item1;
		List<PrinterDriverAutoPlan.Item> missing = tuple.Item2;
		StringBuilder sb = new StringBuilder();
		bool ok = true;
		for (int i = 0; i < install.Count; i++)
		{
			if (ct.IsCancellationRequested)
			{
				break;
			}
			PrinterDriverAutoPlan.Item item = install[i];
			string name = Nm(item.P);
			int pct = 91 + 4 * i / install.Count;
			string head = L($"Cài driver {i + 1}/{install.Count}: {name}", $"Installing driver {i + 1}/{install.Count}: {name}");
			stage(pct, head);
			Progress<string> progress = new Progress<string>((string s) =>
			{
				HeroPrinter.UpdateStage(pct, head + " · " + s);
			});
			PrinterFixService.DriverInstallResult driverInstallResult;
			try
			{
				driverInstallResult = await PrinterFixService.InstallPrinterDriverAsync(item.D, item.P, progress, ct);
			}
			catch (Exception ex)
			{
				driverInstallResult = new PrinterFixService.DriverInstallResult
				{
					Message = ex.Message
				};
			}
			ok &= driverInstallResult.Ok;
			sb.AppendLine((driverInstallResult.Ok ? "✓ " : "✗ ") + name + ": " + driverInstallResult.Message);
			if (driverInstallResult.RebootNeeded)
			{
				manual.Add(L("Khởi động lại máy để driver máy in vừa cài có hiệu lực.", "Restart the PC so the newly installed printer driver takes effect."));
			}
		}
		int wuOk = 0;
		foreach (PrinterDriverAutoPlan.Item m in missing.Where((PrinterDriverAutoPlan.Item x) => PrinterWuDriverService.CanTry(x.P)).ToList())
		{
			if (ct.IsCancellationRequested)
			{
				break;
			}
			string head2 = L("Tìm trên Windows Update: " + Nm(m.P), "Searching Windows Update: " + Nm(m.P));
			stage(95, head2);
			PrinterWuDriverService.WuResult wuResult;
			try
			{
				wuResult = await PrinterWuDriverService.TryInstallAsync(m.P, new Progress<string>((string s) =>
				{
					HeroPrinter.UpdateStage(95, head2 + " · " + s);
				}), ct);
			}
			catch (Exception ex2)
			{
				sb.AppendLine("✗ " + Nm(m.P) + ": " + ex2.Message);
				continue;
			}
			if (wuResult.RebootNeeded)
			{
				manual.Add(L("Khởi động lại máy để driver máy in vừa cài có hiệu lực.", "Restart the PC so the newly installed printer driver takes effect."));
			}
			if (wuResult.Ok)
			{
				missing.Remove(m);
				wuOk++;
				sb.AppendLine("✓ " + Nm(m.P) + ": " + wuResult.Message);
			}
		}
		foreach (PrinterDriverAutoPlan.Item item2 in missing)
		{
			sb.AppendLine(L("– " + Nm(item2.P) + ": chưa có driver phù hợp trong danh mục — bấm “Cài máy in tự động” để mở trang hãng.", "– " + Nm(item2.P) + ": no matching driver in the catalog — click “Install Printers Automatically” to open the vendor page."));
		}
		PrinterFixAllPlan.Outcome o = ((install.Count + wuOk == 0) ? PrinterFixAllPlan.Outcome.Skipped : ((!ok) ? PrinterFixAllPlan.Outcome.Failed : PrinterFixAllPlan.Outcome.Done));
		return Res(o, sb.ToString().TrimEnd());
		static string Nm(DetectedPrinter p)
		{
			if (p.Display.Length <= 0)
			{
				return L("Máy in chưa rõ model", "Printer with unknown model");
			}
			return p.Display;
		}
		PrinterFixAllPlan.StepResult Res(PrinterFixAllPlan.Outcome outcome, string d)
		{
			return new PrinterFixAllPlan.StepResult
			{
				Step = step,
				Outcome = outcome,
				Detail = d
			};
		}
	}

	private async Task<PrinterFixAllPlan.StepResult> FixScannersAsync(Action<int, string> stage, Action<string> show, List<string> manual, List<PrinterFixAllPlan.UndoEntry> undo, CancellationToken ct)
	{
		PrinterFixAllPlan.Step step = new PrinterFixAllPlan.Step
		{
			Title = L("Máy scan", "Scanners")
		};
		if (ct.IsCancellationRequested)
		{
			return Res(PrinterFixAllPlan.Outcome.Skipped, L("đã hủy", "cancelled"));
		}
		stage(96, L("Kiểm tra máy scan…", "Checking scanners…"));
		show(L("… đang chạy: ", "… running: ") + step.Title);
		List<DetectedPrinter> scanners = await PrinterDriverCatalogService.DetectScannersAsync();
		PrinterFixAllPlan.ScannerFacts facts = new PrinterFixAllPlan.ScannerFacts();
		facts.Devices.AddRange(scanners.Select((DetectedPrinter detectedPrinter) => new PrinterFixAllPlan.ScanDevice
		{
			Name = ((detectedPrinter.Display.Length > 0) ? detectedPrinter.Display : L("Máy scan chưa rõ model", "Scanner with unknown model")),
			PnpId = detectedPrinter.PnpId,
			ErrorCode = detectedPrinter.ErrorCode,
			Network = PrinterFixAllPlan.IsNetworkScannerId(detectedPrinter.PnpId)
		}));
		HashSet<string> present = new HashSet<string>(scanners.Select((DetectedPrinter detectedPrinter) => detectedPrinter.PnpId), StringComparer.OrdinalIgnoreCase);
		List<PrinterFixAllPlan.ScanDevice> devices = facts.Devices;
		devices.AddRange((await PrinterFixService.GetDisconnectedNetworkScannersAsync()).Where((PrinterFixAllPlan.ScanDevice scanDevice) => !present.Contains(scanDevice.PnpId)));
		if (facts.Devices.Count == 0)
		{
			return Res(PrinterFixAllPlan.Outcome.Skipped, L("không thấy máy scan nào", "no scanner found"));
		}
		await Task.Run(() =>
		{
			PrinterFixService.ReadScannerServices(facts);
		});
		List<PrinterFixAllPlan.ScanAction> actions = PrinterFixAllPlan.BuildScanner(facts);
		if (actions.Count == 0)
		{
			return Res(PrinterFixAllPlan.Outcome.Skipped, L($"{facts.Devices.Count} máy scan, dịch vụ và thiết bị đều ổn", $"{facts.Devices.Count} scanners, services and devices are fine"));
		}
		StringBuilder sb = new StringBuilder();
		bool ok = true;
		int did = 0;
		PrinterDriverCatalogData cat = null;
		if (actions.Any((PrinterFixAllPlan.ScanAction scanAction) => scanAction.Fix == PrinterFixAllPlan.ScanFix.InstallDriver || scanAction.Fix == PrinterFixAllPlan.ScanFix.RestartDevice))
		{
			cat = (await PrinterDriverCatalogService.LoadAsync()).Catalog;
		}
		foreach (PrinterFixAllPlan.ScanAction a in actions)
		{
			if (ct.IsCancellationRequested)
			{
				sb.AppendLine(L("– Đã hủy các bước máy scan còn lại.", "– Cancelled the remaining scanner steps."));
				break;
			}
			stage(97, a.Why + "…");
			DetectedPrinter p = scanners.FirstOrDefault((DetectedPrinter x) => string.Equals(x.PnpId, a.Target, StringComparison.OrdinalIgnoreCase));
			PrinterDriver d = ((cat == null || p == null) ? null : PrinterDriverAutoPlan.Match(cat, p, PrinterDriverCatalogService.MachineOs, PrinterDriverCatalogService.MachineArch).D);
			Progress<string> prog = new Progress<string>((string s) =>
			{
				HeroPrinter.UpdateStage(97, a.Name + " · " + s);
			});
			switch (a.Fix)
			{
			case PrinterFixAllPlan.ScanFix.StartService:
			{
				string mode = "";
				if (a.SetAutomatic)
				{
					bool flag = await PrinterFixService.SetServiceStartModeAsync(a.Target, "Auto");
					if (flag)
					{
						undo.Add(new PrinterFixAllPlan.UndoEntry
						{
							Kind = "service",
							Target = a.Target,
							Old = a.OldStartMode
						});
					}
					mode = (flag ? L("đã đặt Automatic. ", "set to Automatic. ") : L("không đặt được Automatic. ", "could not set to Automatic. "));
				}
				Tuple<bool, string> tuple3 = await Task.Run(() => PrinterFixService.StartServiceWait(a.Target));
				Line(tuple3.Item1, L("Dịch vụ " + a.Target + ": ", "Service " + a.Target + ": ") + mode + Tr(tuple3.Item2));
				break;
			}
			case PrinterFixAllPlan.ScanFix.EnableDevice:
			{
				Tuple<bool, string> tuple2 = await PrinterFixService.EnablePnpDeviceAsync(a.Target);
				Line(tuple2.Item1, a.Name + ": " + tuple2.Item2);
				break;
			}
			case PrinterFixAllPlan.ScanFix.RestartDevice:
			{
				Tuple<bool, string> r = await PrinterFixService.RestartPnpDeviceAsync(a.Target);
				if (!r.Item1)
				{
					Tuple<bool, string> tuple = await PrinterFixService.ResetPnpDeviceAsync(a.Target);
					r = Tuple.Create(tuple.Item1, r.Item2 + " " + tuple.Item2);
					if (tuple.Item1 && d != null)
					{
						await InstallScannerDriverAsync(a, p, d, prog, manual, Line, ct);
					}
				}
				Line(r.Item1, a.Name + ": " + r.Item2);
				break;
			}
			case PrinterFixAllPlan.ScanFix.InstallDriver:
				if (d != null)
				{
					await InstallScannerDriverAsync(a, p, d, prog, manual, Line, ct);
				}
				else if (p != null && PrinterWuDriverService.CanTry(p))
				{
					PrinterWuDriverService.WuResult wuResult;
					try
					{
						wuResult = await PrinterWuDriverService.TryInstallAsync(p, prog, ct);
					}
					catch (Exception ex)
					{
						manual.Add(a.Name + ": " + ex.Message);
						break;
					}
					if (wuResult.Ok)
					{
						Line(good: true, a.Name + ": " + wuResult.Message);
					}
					else
					{
						manual.Add(a.Name + ": " + wuResult.Message);
					}
					if (wuResult.RebootNeeded)
					{
						manual.Add(L("Khởi động lại máy để driver máy scan vừa cài có hiệu lực.", "Restart the PC so the newly installed scanner driver takes effect."));
					}
				}
				else
				{
					manual.Add(L(a.Name + ": máy scan thiếu driver (mã 28) mà CA05 chưa có driver — cài driver từ trang hãng.", a.Name + ": the scanner has no driver (code 28) and CA05 has none for it — install the driver from the vendor page."));
				}
				break;
			default:
				manual.Add(a.Why);
				break;
			}
		}
		if (did == 0)
		{
			return Res(PrinterFixAllPlan.Outcome.Skipped, L("chỉ có việc cần làm tay (xem bên dưới)", "only manual steps (see below)"));
		}
		return Res((!ok) ? PrinterFixAllPlan.Outcome.Failed : PrinterFixAllPlan.Outcome.Done, sb.ToString().TrimEnd());
		void Line(bool good, string text)
		{
			ok &= good;
			did++;
			sb.AppendLine((good ? "✓ " : "✗ ") + text);
			show(L("… đang chạy: ", "… running: ") + step.Title + "\n" + sb.ToString().TrimEnd());
		}
		PrinterFixAllPlan.StepResult Res(PrinterFixAllPlan.Outcome o, string detail)
		{
			return new PrinterFixAllPlan.StepResult
			{
				Step = step,
				Outcome = o,
				Detail = detail
			};
		}
	}

	private async Task InstallScannerDriverAsync(PrinterFixAllPlan.ScanAction a, DetectedPrinter p, PrinterDriver d, IProgress<string> prog, List<string> manual, Action<bool, string> line, CancellationToken ct)
	{
		PrinterFixService.DriverInstallResult driverInstallResult;
		try
		{
			driverInstallResult = await PrinterFixService.InstallPrinterDriverAsync(d, p, prog, ct);
		}
		catch (Exception ex)
		{
			driverInstallResult = new PrinterFixService.DriverInstallResult
			{
				Message = ex.Message
			};
		}
		line(driverInstallResult.Ok, a.Name + ": " + driverInstallResult.Message);
		if (driverInstallResult.RebootNeeded)
		{
			manual.Add(L("Khởi động lại máy để driver máy scan vừa cài có hiệu lực.", "Restart the PC so the newly installed scanner driver takes effect."));
		}
	}

	private async void PrinterFixAllUndo_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			SetPrinterReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (PrinterAnyBusyNotice())
			{
				return;
			}
			string file = PrinterFixService.FixAllUndoFile;
			List<PrinterFixAllPlan.UndoEntry> entries;
			try
			{
				entries = PrinterFixAllPlan.ParseUndo(File.Exists(file) ? File.ReadAllText(file) : "");
			}
			catch
			{
				entries = new List<PrinterFixAllPlan.UndoEntry>();
			}
			if (entries.Count == 0)
			{
				SetPrinterReport(L("Chưa có gì để hoàn tác.", "Nothing to undo."));
				RefreshPrinterFixAllUndoButton();
			}
			else
			{
				if (!ShowFluentConfirm(this, L("Hoàn tác lượt sửa vừa rồi?", "Undo the last fix run?"), L($"{entries.Count} thay đổi", $"{entries.Count} changes"), L("CA05 trả các cài đặt, kết nối và cổng đã đổi về như trước rồi khởi động lại dịch vụ in. Tài liệu đã hủy và driver đã gỡ không khôi phục được.", "CA05 puts the changed settings, connections and ports back and restarts the print service. Cancelled documents and removed drivers cannot be restored."), L("Hoàn tác", "Undo")))
				{
					return;
				}
				_printerBusy = true;
				StringBuilder sb = new StringBuilder(L("=== HOÀN TÁC LƯỢT SỬA ===\n", "=== UNDO FIX RUN ===\n"));
				List<bool> oks = new List<bool>();
				try
				{
					foreach (PrinterFixAllPlan.UndoEntry u in entries)
					{
						bool flag;
						string text;
						try
						{
							switch (u.Kind)
							{
							case "service":
								flag = await PrinterFixService.SetServiceStartModeAsync(u.Target, u.Old);
								text = L("Kiểu khởi động của " + u.Target + " → " + u.Old, "Startup type of " + u.Target + " → " + u.Old);
								break;
							case "sharerpc":
								flag = RevertShareFixes() != null;
								text = L("Khóa RPC / Point and Print của máy in chia sẻ", "Shared-printer RPC / Point and Print values");
								break;
							case "guestsmb":
								flag = PrinterFixService.SetGuestShareAccess(allow: false).Item1;
								text = L("Đăng nhập khách SMB / ký SMB (khởi động lại máy để áp dụng)", "SMB guest logons / SMB signing (restart to apply)");
								break;
							case "isolationpolicy":
								flag = PrinterFixService.RestoreDriverIsolationPolicy(u.Old);
								text = L("Chính sách cô lập driver in → " + u.Old, "Printer driver isolation policy → " + u.Old);
								break;
							case "legacydefault":
								flag = PrinterFixService.RestoreLegacyDefaultPrinterMode(u.Old);
								text = L("Cài đặt “Windows quản lý máy in mặc định”", "“Let Windows manage my default printer” setting");
								break;
							case "default":
								flag = (await PrinterFixService.SetDefaultPrinterAsync(u.Old)).Item1;
								text = L("Máy in mặc định → " + u.Old, "Default printer → " + u.Old);
								break;
							case "captqueue":
							{
								int num = (u.Old ?? "").LastIndexOf('|');
								string driver = ((num > 0) ? u.Old.Substring(0, num) : "");
								string oldPort = ((num >= 0) ? u.Old.Substring(num + 1) : u.Old);
								Tuple<bool, string> tuple = await PrinterFixService.RestoreQueuePortAsync(u.Target, driver, oldPort);
								flag = tuple.Item1;
								text = tuple.Item2;
								break;
							}
							default:
								flag = await PrinterFixService.ImportBackupRegAsync(u.Target);
								text = L("Nhập lại bản sao lưu " + Path.GetFileName(u.Target), "Re-imported backup " + Path.GetFileName(u.Target));
								break;
							}
						}
						catch (Exception ex)
						{
							flag = false;
							text = u.Kind + " " + u.Target + ": " + ex.Message;
						}
						oks.Add(flag);
						sb.AppendLine((flag ? "✓ " : "✗ ") + text);
					}
					Tuple<bool, string> tuple2 = await PrinterFixService.RestartSpoolerAsync();
					sb.AppendLine((tuple2.Item1 ? "✓ " : "✗ ") + L("Khởi động lại dịch vụ in: ", "Restart the print service: ") + Tr(tuple2.Item2));
					string text2 = PrinterFixAllPlan.KeepFailedUndo(entries, oks);
					try
					{
						if (text2.Length == 0)
						{
							File.Delete(file);
						}
						else
						{
							File.WriteAllText(file, text2);
							sb.AppendLine(L($"Còn {Enumerable.Count(oks, (bool x) => !x)} mục chưa hoàn tác được — vẫn giữ trong sổ, sửa nguyên nhân rồi bấm Hoàn tác lại.", $"{Enumerable.Count(oks, (bool x) => !x)} items could not be undone — kept in the record; fix the cause and click Undo again."));
						}
					}
					catch
					{
					}
				}
				catch (Exception ex2)
				{
					sb.AppendLine(L("Lỗi: ", "Error: ") + ex2.Message);
				}
				finally
				{
					_printerBusy = false;
				}
				SetPrinterReport(sb.ToString());
				await RefreshPrinterOverviewAsync();
			}
		}
	}

	private async void PrinterSpoolerRestart_Click(object sender, RoutedEventArgs e)
	{
		await RunPrinterPanelAsync(L("KHỞI ĐỘNG LẠI PRINT SPOOLER", "RESTART PRINT SPOOLER"), async () =>
		{
			Tuple<bool, string> tuple = await PrinterFixService.RestartSpoolerAsync();
			return (tuple.Item1 ? "✓ " : "✗ ") + Tr(tuple.Item2);
		});
	}

	private bool AskInputs(string title, string note, string okLabel, params InputField[] fields)
	{
		Window w = new Window
		{
			Title = title,
			Owner = this,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			SizeToContent = SizeToContent.Height,
			Width = 460.0,
			ResizeMode = ResizeMode.NoResize,
			ShowInTaskbar = false
		};
		w.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "SurfaceBrush");
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(20.0, 16.0, 20.0, 16.0)
		};
		TextBlock textBlock = new TextBlock
		{
			Text = title,
			FontSize = 16.0,
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0),
			TextWrapping = TextWrapping.Wrap
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		stackPanel.Children.Add(textBlock);
		if (!string.IsNullOrEmpty(note))
		{
			TextBlock textBlock2 = new TextBlock
			{
				Text = note,
				FontSize = 12.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
			};
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			stackPanel.Children.Add(textBlock2);
		}
		List<Func<string>> list = new List<Func<string>>();
		System.Windows.Controls.Control first = null;
		foreach (InputField inputField in fields)
		{
			TextBlock textBlock3 = new TextBlock
			{
				Text = inputField.Label,
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold,
				Margin = new Thickness(0.0, 6.0, 0.0, 3.0)
			};
			textBlock3.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
			stackPanel.Children.Add(textBlock3);
			System.Windows.Controls.Control control;
			if (inputField.Options != null)
			{
				System.Windows.Controls.ComboBox cb = new System.Windows.Controls.ComboBox
				{
					ItemsSource = inputField.Options,
					SelectedIndex = ((inputField.Options.Count <= 0) ? (-1) : 0),
					MinHeight = 32.0
				};
				list.Add(() => (cb.SelectedItem as string) ?? "");
				control = cb;
			}
			else if (inputField.Password)
			{
				PasswordBox pb = new PasswordBox
				{
					MinHeight = 32.0,
					VerticalContentAlignment = VerticalAlignment.Center
				};
				list.Add(() => pb.Password);
				control = pb;
			}
			else
			{
				System.Windows.Controls.TextBox tb = new System.Windows.Controls.TextBox
				{
					Text = inputField.Value,
					MinHeight = 32.0,
					VerticalContentAlignment = VerticalAlignment.Center,
					ToolTip = inputField.Placeholder
				};
				list.Add(() => tb.Text);
				control = tb;
			}
			if (first == null)
			{
				first = control;
			}
			stackPanel.Children.Add(control);
			if (!string.IsNullOrEmpty(inputField.Placeholder) && inputField.Options == null)
			{
				TextBlock textBlock4 = new TextBlock
				{
					Text = inputField.Placeholder,
					FontSize = 11.5,
					Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
				};
				textBlock4.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
				stackPanel.Children.Add(textBlock4);
			}
		}
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 16.0, 0.0, 0.0)
		};
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = okLabel,
			IsDefault = true,
			MinWidth = 110.0,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
		System.Windows.Controls.Button element = new System.Windows.Controls.Button
		{
			Content = L("Hủy", "Cancel"),
			IsCancel = true,
			MinWidth = 90.0
		};
		button.Click += (object s, RoutedEventArgs e) =>
		{
			w.DialogResult = true;
		};
		stackPanel2.Children.Add(button);
		stackPanel2.Children.Add(element);
		stackPanel.Children.Add(stackPanel2);
		w.Content = stackPanel;
		w.Loaded += (object s, RoutedEventArgs e) =>
		{
			first?.Focus();
			Keyboard.Focus(first);
		};
		bool valueOrDefault = w.ShowDialog() == true;
		if (valueOrDefault)
		{
			for (int num = 0; num < fields.Length; num++)
			{
				fields[num].Value = (list[num]() ?? "").Trim();
			}
		}
		return valueOrDefault;
	}

	private async Task RunPrinterLanAsync(string title, Func<Task<string>> work)
	{
		if (PrinterAnyBusyNotice())
		{
			return;
		}
		if (!ElevationService.RequireAdmin())
		{
			SetPrinterReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		_printerLanBusy = true;
		try
		{
			SetPrinterReport("=== " + title + " ===\n" + L("Đang xử lý...", "Working..."));
			SetPrinterReport("=== " + title + " ===\n" + await work());
		}
		catch (Exception ex)
		{
			SetPrinterReport("=== " + title + " ===\n" + L("Lỗi: ", "Error: ") + ex.Message);
		}
		finally
		{
			_printerLanBusy = false;
		}
	}

	private async void PrinterLanShare_Click(object sender, RoutedEventArgs e)
	{
		_ = 1;
		try
		{
			List<string> list = (from q in await PrinterFixService.GetQueuesAsync()
				where !q.IsVirtual && !(q.Name ?? "").StartsWith("\\\\", StringComparison.Ordinal)
				select q.Name).Distinct().ToList();
			if (list.Count == 0)
			{
				SetPrinterReport(L("Không có máy in nào trên máy này để chia sẻ (máy in phải được cài trực tiếp: USB hoặc cổng TCP/IP).", "No printer on this PC to share (it must be installed directly: USB or a TCP/IP port)."));
				return;
			}
			InputField f = new InputField
			{
				Label = L("Máy in muốn chia sẻ", "Printer to share"),
				Options = list
			};
			if (AskInputs(L("Chia sẻ máy in ra mạng LAN", "Share a printer on the LAN"), L("Máy khác trong cùng mạng sẽ in được qua máy này. CA05 đặt tên chia sẻ không dấu, không khoảng trắng và mở tường lửa “Chia sẻ tệp & máy in”.", "Other PCs on the same network can print through this one. CA05 uses a share name without accents or spaces and opens the “File and Printer Sharing” firewall rules."), L("Chia sẻ", "Share"), f))
			{
				await RunPrinterLanAsync(L("CHIA SẺ MÁY IN", "SHARE PRINTER"), async () => (await PrinterFixService.SharePrinterAsync(f.Value)).Item2);
			}
		}
		catch (Exception ex)
		{
			SetPrinterReport(L("Lỗi chia sẻ máy in: ", "Could not share the printer: ") + ex.Message);
		}
	}

	private async void PrinterLanConnect_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			InputField f = new InputField
			{
				Label = L("Đường dẫn máy in chia sẻ", "Shared printer path"),
				Placeholder = L("Ví dụ: \\\\MAY-KE-TOAN\\Canon_LBP2900   hoặc   \\\\192.168.1.10\\Canon_LBP2900", "e.g. \\\\ACCOUNTING-PC\\Canon_LBP2900   or   \\\\192.168.1.10\\Canon_LBP2900")
			};
			if (AskInputs(L("Thêm máy in đang chia sẻ trên máy khác", "Add a printer shared by another PC"), L("Nhập đúng tên máy chủ in (hoặc IP) và tên chia sẻ. Nếu bị hỏi mật khẩu, bấm “Lưu tài khoản máy chủ in” trước rồi thử lại.", "Enter the print server name (or IP) and the share name. If asked for a password, click “Save print server account” first, then try again."), L("Kết nối", "Connect"), f))
			{
				await RunPrinterLanAsync(L("THÊM MÁY IN CHIA SẺ", "ADD SHARED PRINTER"), async () => (await PrinterFixService.ConnectSharedPrinterAsync(f.Value)).Item2);
			}
		}
		catch (Exception ex)
		{
			SetPrinterReport(L("Lỗi kết nối máy in chia sẻ: ", "Could not connect the shared printer: ") + ex.Message);
		}
	}

	private async void PrinterLanSaveCred_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			InputField server = new InputField
			{
				Label = L("Tên hoặc IP máy chủ in", "Print server name or IP"),
				Placeholder = L("Ví dụ: MAY-KE-TOAN hoặc 192.168.1.10", "e.g. ACCOUNTING-PC or 192.168.1.10")
			};
			InputField user = new InputField
			{
				Label = L("Tên đăng nhập trên máy chủ in", "User name on the print server"),
				Placeholder = L("Ví dụ: admin  hoặc  MAY-KE-TOAN\\admin", "e.g. admin  or  ACCOUNTING-PC\\admin")
			};
			InputField pass = new InputField
			{
				Label = L("Mật khẩu", "Password"),
				Password = true
			};
			if (AskInputs(L("Lưu tài khoản máy chủ in", "Save print server account"), L("Dùng khi kết nối máy in chia sẻ bị hỏi mật khẩu / báo lỗi 0x00000005, 0x00004005. Tài khoản lưu trong Windows Credential Manager (CA05 không lưu mật khẩu).", "Use when connecting a shared printer asks for a password / fails with 0x00000005, 0x00004005. The account is stored in Windows Credential Manager (CA05 does not keep the password)."), L("Lưu tài khoản", "Save account"), server, user, pass))
			{
				await RunPrinterLanAsync(L("LƯU TÀI KHOẢN MÁY CHỦ IN", "SAVE PRINT SERVER ACCOUNT"), async () => (await PrinterFixService.SaveServerCredentialAsync(server.Value, user.Value, pass.Value)).Item2);
			}
		}
		catch (Exception ex)
		{
			SetPrinterReport(L("Lỗi lưu tài khoản máy chủ in: ", "Could not save the print server account: ") + ex.Message);
		}
	}

	private async void PrinterLanDeleteCred_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			InputField server = new InputField
			{
				Label = L("Tên hoặc IP máy chủ in", "Print server name or IP"),
				Placeholder = L("Xóa tài khoản đã lưu sai để Windows hỏi lại", "Delete a wrong saved account so Windows asks again")
			};
			if (AskInputs(L("Xóa tài khoản máy chủ in đã lưu", "Delete a saved print server account"), null, L("Xóa", "Delete"), server))
			{
				await RunPrinterLanAsync(L("XÓA TÀI KHOẢN MÁY CHỦ IN", "DELETE PRINT SERVER ACCOUNT"), async () => (await PrinterFixService.DeleteServerCredentialAsync(server.Value)).Item2);
			}
		}
		catch (Exception ex)
		{
			SetPrinterReport(L("Lỗi xóa tài khoản: ", "Could not delete the account: ") + ex.Message);
		}
	}

	private async void PrinterLanFixAll_Click(object sender, RoutedEventArgs e)
	{
		if (PrinterAnyBusyNotice())
		{
			return;
		}
		try
		{
			if (ShowFluentConfirm(this, L("Sửa toàn bộ lỗi in qua mạng LAN?", "Fix all LAN printing problems?"), L("Chạy trên CẢ máy chia sẻ và máy kết nối", "Run on BOTH the sharing PC and the connecting PC"), L("CA05 sẽ lần lượt:\n1. Bật Windows Firewall + mở luật Chia sẻ máy in / Tìm thiết bị mạng (hồ sơ Riêng tư / Miền)\n2. Bật dịch vụ chia sẻ mạng (Workstation, Server) + dịch vụ tìm thiết bị\n3. Bổ sung mscms.dll cho driver in (lỗi 0x7e / 0x12)\n4. Bật Internet Printing Client + LPR Port Monitor\n5. Bỏ chế độ Offline của máy in + khởi động lại Print Spooler\n6. (Hỏi riêng) Sửa RPC chia sẻ LAN cho lỗi 0x11b / 0x709 / 0x7c — có hoàn tác\n\nKhông xóa tài liệu đang chờ in, không gỡ driver.", "CA05 will, in order:\n1. Turn on Windows Firewall + enable the Printer Sharing / Network Discovery rules (Private / Domain profiles)\n2. Turn on network sharing services (Workstation, Server) + discovery services\n3. Add mscms.dll for printer drivers (error 0x7e / 0x12)\n4. Enable Internet Printing Client + LPR Port Monitor\n5. Clear printer Offline mode + restart Print Spooler\n6. (Asked separately) LAN sharing RPC fix for 0x11b / 0x709 / 0x7c — undoable\n\nPending documents are not deleted, no driver is removed."), L("Sửa toàn bộ", "Fix all")))
			{
				string head = L("SỬA TOÀN BỘ LỖI IN QUA LAN", "FIX ALL LAN PRINTING");
				await RunPrinterLanAsync(head, async () =>
				{
					StringBuilder sb = new StringBuilder();
					string step = L("Tường lửa chia sẻ máy in", "Printer sharing firewall");
					Add(step, await PrinterFixService.EnableFirewallSharingAsync());
					step = L("Dịch vụ chia sẻ mạng", "Network sharing services");
					Add(step, await PrinterFixService.EnableNetworkSharingServicesAsync());
					step = L("mscms.dll cho driver in", "mscms.dll for printer drivers");
					Add(step, await Task.Run((Func<Tuple<bool, string>>)PrinterFixService.CopyMscmsToDriverFolders));
					step = L("Thành phần in của Windows", "Windows printing components");
					Add(step, await PrinterFixService.EnablePrintFeaturesAsync());
					step = L("Đưa máy in về Online", "Bring printers Online");
					Add(step, await PrinterFixService.BringAllPrintersOnlineAsync());
					await PrinterFixService.SetSpoolerAutomaticAsync();
					step = L("Khởi động lại Print Spooler", "Restart Print Spooler");
					Add(step, await PrinterFixService.RestartSpoolerAsync());
					sb.AppendLine(L("\nTiếp theo: thử in lại. Vẫn lỗi 0x11b / 0x709 / 0x7c → bước sửa RPC (hộp thoại vừa mở) — chạy trên cả 2 máy rồi khởi động lại.", "\nNext: try printing again. Still 0x11b / 0x709 / 0x7c → the RPC fix step (dialog just opened) — run it on both PCs, then restart."));
					return sb.ToString();
					void Add(string text, Tuple<bool, string> r)
					{
						sb.AppendLine((r.Item1 ? "✓ " : "✗ ") + text);
						if (!string.IsNullOrWhiteSpace(r.Item2))
						{
							sb.AppendLine("   " + r.Item2.Replace("\n", "\n   "));
						}
						SetPrinterReport("=== " + head + " ===\n" + sb?.ToString() + L("Đang chạy...", "Running..."));
					}
				});
				PrinterShareFix_Click(this, new RoutedEventArgs());
			}
		}
		catch (Exception ex)
		{
			SetPrinterReport(L("Lỗi sửa in qua LAN: ", "LAN printing fix failed: ") + ex.Message);
		}
	}

	private void NetPrnEnsureBound()
	{
		if (LstNetPrinters.ItemsSource == null)
		{
			LstNetPrinters.ItemsSource = _netPrinters;
		}
	}

	private void NetPrnUpdateButtons()
	{
		bool flag = _netScanBusy || _netInstallBusy;
		BtnNetPrnScan.IsEnabled = !flag;
		BtnNetPrnStop.IsEnabled = _netScanBusy || (_netInstallBusy && _netInstallCts != null && !_netInstallCts.IsCancellationRequested);
		bool flag2 = _netPrinters.Any((NetPrinterRow r) => r.CanCheck);
		BtnNetPrnInstallSelected.IsEnabled = !flag & flag2;
		BtnNetPrnInstallAll.IsEnabled = !flag & flag2;
		TxtNetPrnEmpty.Visibility = ((_netPrinters.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private async void NetPrnScan_Click(object sender, RoutedEventArgs e)
	{
		if (_netScanBusy || _netInstallBusy)
		{
			return;
		}
		NetPrnEnsureBound();
		_netScanBusy = true;
		_netPrinters.Clear();
		_netScanCts = new CancellationTokenSource();
		CancellationToken ct = _netScanCts.Token;
		PrgNetPrn.Value = 0.0;
		PrgNetPrn.Visibility = Visibility.Visible;
		TxtNetPrnEmpty.Text = L("Đang quét mạng… máy in tìm thấy sẽ hiện ngay tại đây.", "Scanning the network… printers found appear here right away.");
		_netEmptyIsScanning = true;
		TxtNetPrnStatus.Text = L("Đang đọc máy in / driver đã cài trên máy này…", "Reading printers / drivers installed on this PC…");
		NetPrnUpdateButtons();
		try
		{
			Task<List<PrinterNetScanLogic.ExistingQueue>> existingQueuesForNetScanAsync = PrinterFixService.GetExistingQueuesForNetScanAsync();
			Task<List<string>> driversTask = PrinterFixService.GetInstalledPrinterDriverNamesAsync();
			Task<string> blockTask = Task.Run((Func<string>)PrinterFixService.GetWuDriverBlockReason);
			_netExistingQueues = await existingQueuesForNetScanAsync;
			_netInstalledDrivers = await driversTask;
			_netWuBlockReason = await blockTask;
			List<PrinterNetScanner.LocalSubnet> list = await Task.Run((Func<List<PrinterNetScanner.LocalSubnet>>)PrinterNetScanner.GetLocalSubnets);
			if (list.Count == 0)
			{
				TxtNetPrnStatus.Text = L("Không thấy card mạng nào đang kết nối (có gateway) — cắm dây mạng / bật Wi-Fi cùng mạng với máy in rồi quét lại. Card ảo / VPN được bỏ qua.", "No connected network adapter (with a gateway) — plug in the cable / join the printer's Wi-Fi, then scan again. Virtual / VPN adapters are skipped.");
				TxtNetPrnEmpty.Text = L("Chưa quét được: không có mạng LAN / Wi-Fi đang kết nối.", "Could not scan: no LAN / Wi-Fi connected.");
				_netEmptyIsScanning = false;
				return;
			}
			string nets = string.Join(", ", list.Select((PrinterNetScanner.LocalSubnet s) => s.Ip + " (" + s.Adapter + ")"));
			Progress<PrinterNetScanner.ScanProgress> progress = new Progress<PrinterNetScanner.ScanProgress>((PrinterNetScanner.ScanProgress p) =>
			{
				if (p.Total > 0)
				{
					PrgNetPrn.Value = Math.Min(100.0, (double)p.Done * 100.0 / (double)p.Total);
				}
				TxtNetPrnStatus.Text = L($"{p.Phase}  {p.Done}/{p.Total} địa chỉ · tìm thấy {p.Found} máy in · mạng: {nets}", $"{p.Phase}  {p.Done}/{p.Total} addresses · found {p.Found} printers · network: {nets}");
			});
			Action<PrinterNetScanner.FoundPrinter> onFound = (PrinterNetScanner.FoundPrinter fp) =>
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					NetPrnAddRow(fp);
				}));
			};
			await Task.Run(() => PrinterNetScanner.ScanAsync(progress, onFound, ct), ct);
			await Dispatcher.InvokeAsync(() =>
			{
			});
			int value = Enumerable.Count(_netPrinters, (NetPrinterRow r) => r.State == NetPrinterRow.RowState.Installed);
			int count = _netPrinters.Count;
			TxtNetPrnStatus.Text = ((count == 0) ? L($"Xong — tìm thấy {count} máy in ({value} đã cài trên máy này) · mạng: {nets}", $"Done — found {count} printers ({value} installed on this PC) · network: {nets}") : L($"Xong — tìm thấy {count} máy in ({value} đã cài trên máy này) · mạng: {nets}. Kiểm tra danh sách rồi bấm “Cài mục đã chọn” hoặc “Cài tất cả”.", $"Done — found {count} printers ({value} installed on this PC) · network: {nets}. Check the list, then click “Install selected” or “Install all”."));
			if (_netPrinters.Count == 0)
			{
				TxtNetPrnEmpty.Text = L("Không tìm thấy máy in nào trong mạng. Kiểm tra máy in đã bật, cùng mạng (cùng router / Wi-Fi), và không bị tường lửa chặn.", "No printer found on the network. Check the printer is on, on the same network (same router / Wi-Fi), and not blocked by a firewall.");
			}
			_netEmptyIsScanning = false;
		}
		catch (OperationCanceledException)
		{
			TxtNetPrnStatus.Text = L($"Đã dừng quét — giữ {_netPrinters.Count} máy in đã tìm thấy.", $"Scan stopped — kept {_netPrinters.Count} printers found.");
		}
		catch (Exception ex2)
		{
			Diag.Log("PrinterNet", "Warn", "Quét máy in mạng lỗi: " + Diag.Reason(ex2), ex2);
			TxtNetPrnStatus.Text = L("Lỗi khi quét: ", "Scan error: ") + ex2.Message;
		}
		finally
		{
			_netScanBusy = false;
			PrgNetPrn.Visibility = Visibility.Collapsed;
			try
			{
				_netScanCts?.Dispose();
			}
			catch
			{
			}
			_netScanCts = null;
			if (_netPrinters.Count == 0 && _netEmptyIsScanning)
			{
				TxtNetPrnEmpty.Text = L("Chưa có máy in nào trong danh sách.", "No printers in the list yet.");
			}
			_netEmptyIsScanning = false;
			NetPrnUpdateButtons();
		}
	}

	private void NetPrnStop_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			if (_netScanBusy)
			{
				_netScanCts?.Cancel();
				TxtNetPrnStatus.Text = L("Đang dừng quét…", "Stopping the scan…");
			}
			else if (_netInstallBusy && _netInstallCts != null)
			{
				_netInstallCts.Cancel();
				TxtNetPrnStatus.Text = L("Đang dừng cài — xong máy in đang cài dở (ghép WSD sẽ được hủy + gỡ ghép) rồi dừng…", "Stopping the install — finishing the current printer (WSD pairing is cancelled + unpaired), then stopping…");
				NetPrnUpdateButtons();
			}
		}
		catch
		{
		}
	}

	private PrinterNetScanLogic.DriverPlan NetPrnPlan(PrinterNetScanner.FoundPrinter fp)
	{
		return PrinterNetScanLogic.PlanDriver(fp.Manufacturer, fp.Model, fp.Raw9100, fp.Ipp631, fp.Lpd515, _netInstalledDrivers, fp.Wsd, _netWuBlockReason.Length > 0);
	}

	private static string NetPrnNewStatus(PrinterNetScanLogic.DriverPlan plan)
	{
		if (plan.Kind == PrinterNetScanLogic.DriverPlanKind.NeedVendor)
		{
			return L("Cần driver của hãng", "Vendor driver needed");
		}
		if (plan.Kind == PrinterNetScanLogic.DriverPlanKind.WsdPair && plan.WuBlocked)
		{
			return L("Đang chặn driver Windows Update (CA05) — tạm mở để cài?", "Windows Update drivers blocked (CA05) — unblock temporarily to install?");
		}
		return L("Chưa cài", "Not installed");
	}

	private void NetPrnAddRow(PrinterNetScanner.FoundPrinter fp)
	{
		if (fp == null || _netPrinters.Any((NetPrinterRow r) => r.Ip == fp.Ip))
		{
			return;
		}
		if (PrinterNetScanLogic.IsUsableSerial(fp.Serial))
		{
			NetPrinterRow netPrinterRow = _netPrinters.FirstOrDefault((NetPrinterRow r) => string.Equals((r.Found.Serial ?? "").Trim(), fp.Serial.Trim(), StringComparison.OrdinalIgnoreCase));
			if (netPrinterRow != null)
			{
				Diag.Log("PrinterNet", "Info", "Bỏ " + fp.Ip + ": cùng serial " + fp.Serial + " với " + netPrinterRow.Ip + " (1 máy in, 2 IP).");
				return;
			}
		}
		NetPrinterRow netPrinterRow2 = new NetPrinterRow(fp)
		{
			Plan = NetPrnPlan(fp),
			ExistingQueue = PrinterNetScanLogic.FindInstalled(fp.Ip, fp.Manufacturer, fp.Model, _netExistingQueues)
		};
		if (netPrinterRow2.ExistingQueue != null)
		{
			netPrinterRow2.State = NetPrinterRow.RowState.Installed;
			netPrinterRow2.InstalledQueue = netPrinterRow2.ExistingQueue.Name;
			netPrinterRow2.StatusText = L("Đã cài: ", "Installed: ") + netPrinterRow2.ExistingQueue.Name;
		}
		else
		{
			netPrinterRow2.State = NetPrinterRow.RowState.New;
			netPrinterRow2.IsChecked = netPrinterRow2.Plan.Recommended;
			netPrinterRow2.StatusText = NetPrnNewStatus(netPrinterRow2.Plan);
		}
		PrinterNetScanLogic.TryParseIPv4(fp.Ip, out var value);
		int num;
		uint value2;
		for (num = 0; num < _netPrinters.Count && PrinterNetScanLogic.TryParseIPv4(_netPrinters[num].Ip, out value2); num++)
		{
			if (value2 >= value)
			{
				break;
			}
		}
		_netPrinters.Insert(num, netPrinterRow2);
		NetPrnUpdateButtons();
	}

	private void NetPrnSelectAll_Click(object sender, RoutedEventArgs e)
	{
		foreach (NetPrinterRow netPrinter in _netPrinters)
		{
			netPrinter.IsChecked = netPrinter.CanCheck;
		}
	}

	private void NetPrnSelectNone_Click(object sender, RoutedEventArgs e)
	{
		foreach (NetPrinterRow netPrinter in _netPrinters)
		{
			netPrinter.IsChecked = false;
		}
	}

	private void NetPrnSearchDriver_Click(object sender, RoutedEventArgs e)
	{
		if (!((sender as FrameworkElement)?.DataContext is NetPrinterRow netPrinterRow))
		{
			return;
		}
		try
		{
			string text = Uri.EscapeDataString((netPrinterRow.Found.Manufacturer + " " + netPrinterRow.Found.Model).Trim());
			Process.Start(new ProcessStartInfo("https://www.catalog.update.microsoft.com/Search.aspx?q=" + text)
			{
				UseShellExecute = true
			});
			Process.Start(new ProcessStartInfo(PrinterNetScanLogic.DriverSearchUrl(netPrinterRow.Found.Manufacturer, netPrinterRow.Found.Model))
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			Status(L("Không mở được trình duyệt: ", "Could not open the browser: ") + ex.Message);
		}
	}

	private async void NetPrnInstallSelected_Click(object sender, RoutedEventArgs e)
	{
		await NetPrnInstallAsync(_netPrinters.Where((NetPrinterRow r) => r.IsChecked && r.CanCheck).ToList(), L("các máy in đã chọn", "selected printers"));
	}

	private async void NetPrnInstallAll_Click(object sender, RoutedEventArgs e)
	{
		await NetPrnInstallAsync(_netPrinters.Where((NetPrinterRow r) => r.CanCheck).ToList(), L("tất cả máy in chưa cài", "all printers not installed"));
	}

	private async Task NetPrnInstallAsync(List<NetPrinterRow> rows, string what)
	{
		if (_netScanBusy || _netInstallBusy)
		{
			return;
		}
		if (rows.Count == 0)
		{
			SetPrinterReport(L("Chưa có máy in nào để cài (" + what + "). Tích ô ở cột đầu, hoặc bấm “Quét mạng” trước. Máy in “Đã cài” được bỏ qua.", "No printer to install (" + what + "). Tick the first column, or click “Scan network” first. “Installed” printers are skipped."));
			return;
		}
		if (!ElevationService.RequireAdmin())
		{
			SetPrinterReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		NetPrinterRow defRow = ((ChkNetPrnSetDefault.IsChecked == true) ? (LstNetPrinters.SelectedItem as NetPrinterRow) : null);
		if (defRow != null && !rows.Contains(defRow))
		{
			defRow = null;
		}
		bool testPage = ChkNetPrnTestPage.IsChecked == true;
		int num = rows.Count - 15;
		string bodyText = L($"CA05 sẽ cài {rows.Count} máy in sau (cổng Standard TCP/IP “IP_<ip>” hoặc IPP):\n", $"CA05 will install these {rows.Count} printers (Standard TCP/IP port “IP_<ip>” or IPP):\n") + string.Join("\n", from r in rows.Take(15)
			select "• " + r.DisplayName + " — " + r.DriverText) + ((num > 0) ? L($"\n… và {num} máy in khác", $"\n… and {num} more printers") : "") + L("\n\nDriver: dùng driver đã có khớp model → driver có sẵn trong Windows → Microsoft IPP Class Driver (nếu máy in hỗ trợ IPP) → ghép qua Windows (WSD) để Windows tự tải driver từ Windows Update (có thể mất vài phút; bấm “■ Dừng” để hủy). Không có driver phù hợp → báo “cần driver của hãng”, không cài driver chung chung.", "\n\nDriver: an installed driver matching the model → a driver built into Windows → Microsoft IPP Class Driver (if the printer supports IPP) → pair through Windows (WSD) so Windows downloads the driver from Windows Update (may take a few minutes; click “■ Stop” to cancel). No suitable driver → reported as “vendor driver needed”, no generic driver is installed.") + ((_netWuBlockReason.Length > 0) ? L("\n⚠ Máy đang CHẶN tải driver qua Windows Update (do CA05). CA05 sẽ TỰ TẠM MỞ để lấy driver, cài xong TỰ CHẶN LẠI — bạn không phải tự làm gì.", "\n⚠ This PC BLOCKS driver downloads from Windows Update (set by CA05). CA05 will unblock it TEMPORARILY to get the driver and block it AGAIN afterwards — nothing for you to do.") : "") + ((defRow != null) ? ("\n" + L("Đặt làm mặc định: ", "Set as default: ") + defRow.DisplayName) : "") + (testPage ? L("\nIn trang test Windows sau khi cài.", "\nPrint a Windows test page after installing.") : "") + L("\n\nKhông xóa / sửa máy in đang có.", "\n\nExisting printers are not removed / changed.");
		if (!ShowFluentConfirm(this, L("Cài máy in mạng?", "Install network printers?"), L($"{rows.Count} máy in · {what}", $"{rows.Count} printers · {what}"), bodyText, L($"Cài {rows.Count} máy in", $"Install {rows.Count} printers")))
		{
			return;
		}
		_netInstallBusy = true;
		_netInstallCts = new CancellationTokenSource();
		CancellationToken ct = _netInstallCts.Token;
		NetPrnUpdateButtons();
		StringBuilder sb = new StringBuilder(L($"=== TỰ CÀI MÁY IN TRONG MẠNG · {rows.Count} máy in ===\n", $"=== AUTO-INSTALL NETWORK PRINTERS · {rows.Count} printers ===\n"));
		int ok = 0;
		int fail = 0;
		int needDrv = 0;
		int wuBlocked = 0;
		int skipped = 0;
		bool tempUnblockedWu = false;
		try
		{
			_ = 6;
			try
			{
				List<PrinterNetScanLogic.ExistingQueue> existing = await PrinterFixService.GetExistingQueuesForNetScanAsync();
				try
				{
					_netInstalledDrivers = await PrinterFixService.GetInstalledPrinterDriverNamesAsync();
				}
				catch
				{
				}
				try
				{
					_netWuBlockReason = await Task.Run((Func<string>)PrinterFixService.GetWuDriverBlockReason);
				}
				catch
				{
				}
				if (_netWuBlockReason.Length > 0)
				{
					try
					{
						sb.AppendLine(L("⚙ Đang TẠM MỞ chặn tải driver Windows Update để lấy driver máy in (sẽ tự chặn lại sau khi cài)…", "⚙ TEMPORARILY unblocking Windows Update driver downloads to get the printer driver (blocked again after installing)…"));
						SetPrinterReport(sb.ToString());
						await Task.Run(() =>
						{
							DriverBlockService.SetGlobalDriverBlock(block: false);
						});
						tempUnblockedWu = true;
						_netWuBlockReason = "";
					}
					catch (Exception ex)
					{
						Diag.Silent("PrinterNet.TempUnblockWu", ex);
					}
				}
				List<string> names = new List<string>(existing.Select((PrinterNetScanLogic.ExistingQueue q) => q.Name));
				int idx = 0;
				Stopwatch swAll = Stopwatch.StartNew();
				foreach (NetPrinterRow row in rows)
				{
					idx++;
					if (ct.IsCancellationRequested)
					{
						skipped++;
						sb.AppendLine("• " + row.DisplayName + " — " + L("chưa cài (đã bấm Dừng).", "not installed (Stop was clicked)."));
						continue;
					}
					PrinterNetScanLogic.ExistingQueue existingQueue = PrinterNetScanLogic.FindInstalled(row.Ip, row.Found.Manufacturer, row.Found.Model, existing);
					if (existingQueue != null)
					{
						row.State = NetPrinterRow.RowState.Installed;
						row.InstalledQueue = existingQueue.Name;
						row.IsChecked = false;
						row.StatusText = L("Đã cài: ", "Installed: ") + existingQueue.Name;
						sb.AppendLine("• " + row.DisplayName + " — " + L("đã có sẵn (“" + existingQueue.Name + "”), bỏ qua.", "already present (“" + existingQueue.Name + "”), skipped."));
						continue;
					}
					row.Plan = NetPrnPlan(row.Found);
					string qn = PrinterNetScanLogic.QueueName(row.Found.Manufacturer, row.Found.Model, row.Ip, names);
					names.Add(qn);
					row.State = NetPrinterRow.RowState.Installing;
					row.StatusText = L("Đang cài…", "Installing…");
					int value = ((idx > 1) ? Math.Max(1, (int)Math.Round(swAll.Elapsed.TotalSeconds / (double)(idx - 1) * (double)(rows.Count - idx + 1))) : 0);
					string value2 = ((idx > 1) ? L($" · ước tính còn ~{value}s", $" · about {value}s left") : "");
					int value3 = (int)swAll.Elapsed.TotalSeconds;
					int num2 = fail + needDrv;
					string value4 = ((num2 > 0) ? L($", {num2} lỗi", $", {num2} failed") : "");
					SetPrinterReport(sb?.ToString() + L($"Đang cài máy {idx}/{rows.Count}: {row.DisplayName}… (đã {value3}s · {ok} xong{value4}{value2})", $"Installing {idx}/{rows.Count}: {row.DisplayName}… ({value3}s · {ok} done{value4}{value2})"));
					NetPrinterRow rowRef = row;
					Progress<string> progress = new Progress<string>((string m) =>
					{
						if (rowRef.State == NetPrinterRow.RowState.Installing)
						{
							rowRef.StatusText = m;
							TxtNetPrnStatus.Text = rowRef.DisplayName + ": " + m;
						}
					});
					PrinterFixService.NetInstallResult netInstallResult = await PrinterFixService.InstallNetworkPrinterAsync(new PrinterFixService.NetInstallRequest
					{
						Ip = row.Ip,
						Manufacturer = row.Found.Manufacturer,
						Model = row.Found.Model,
						Raw9100 = row.Found.Raw9100,
						Ipp631 = row.Found.Ipp631,
						Lpd515 = row.Found.Lpd515,
						Wsd = row.Found.Wsd,
						IppPath = row.Found.IppPath,
						QueueName = qn,
						Plan = row.Plan,
						Progress = progress,
						Cancel = ct
					});
					row.IsChecked = false;
					if (netInstallResult.Ok)
					{
						ok++;
						string text = (string.IsNullOrEmpty(netInstallResult.QueueName) ? qn : netInstallResult.QueueName);
						if (!names.Contains(text, StringComparer.OrdinalIgnoreCase))
						{
							names.Add(text);
						}
						row.State = NetPrinterRow.RowState.Done;
						row.InstalledQueue = text;
						row.StatusText = L("✓ Đã cài: ", "✓ Installed: ") + text + ((netInstallResult.DriverUsed.Length > 0) ? (" · " + netInstallResult.DriverUsed) : "");
						sb.AppendLine("✓ " + text + " — " + netInstallResult.Message);
						if (testPage)
						{
							Tuple<bool, string> tuple = await PrinterFixService.PrintTestPageAsync(text);
							sb.AppendLine("   " + (tuple.Item1 ? "✓ " : "✗ ") + tuple.Item2);
						}
						continue;
					}
					if (netInstallResult.WuBlocked)
					{
						wuBlocked++;
						row.State = NetPrinterRow.RowState.NeedDriver;
						row.StatusText = L("✗ Đang chặn driver Windows Update (CA05) — tạm mở để cài?", "✗ Windows Update drivers blocked (CA05) — unblock temporarily to install?");
					}
					else if (netInstallResult.NeedVendorDriver)
					{
						needDrv++;
						row.State = NetPrinterRow.RowState.NeedDriver;
						row.StatusText = L("✗ Cần driver của hãng", "✗ Vendor driver needed");
					}
					else if (netInstallResult.Canceled)
					{
						skipped++;
						row.State = NetPrinterRow.RowState.Failed;
						row.StatusText = L("✗ Đã hủy", "✗ Cancelled");
					}
					else
					{
						fail++;
						row.State = NetPrinterRow.RowState.Failed;
						row.StatusText = L("✗ Lỗi — xem báo cáo", "✗ Failed — see the report");
					}
					sb.AppendLine("✗ " + row.DisplayName + " — " + netInstallResult.Message);
				}
				if (defRow != null && defRow.State == NetPrinterRow.RowState.Done)
				{
					Tuple<bool, string> tuple2 = await PrinterFixService.SetDefaultPrinterAsync(defRow.InstalledQueue);
					sb.AppendLine((tuple2.Item1 ? "✓ " : "✗ ") + tuple2.Item2);
				}
				string value5 = ((wuBlocked > 0) ? L($" · {wuBlocked} bị chặn driver Windows Update", $" · {wuBlocked} blocked by Windows Update driver block") : "");
				string value6 = ((skipped > 0) ? L($" · {skipped} đã dừng / hủy", $" · {skipped} stopped / cancelled") : "");
				sb.AppendLine(L($"\nKết quả: {ok} đã cài · {needDrv} cần driver của hãng · {fail} lỗi{value5}{value6}.", $"\nResult: {ok} installed · {needDrv} need a vendor driver · {fail} failed{value5}{value6}."));
				if (needDrv > 0)
				{
					sb.AppendLine(L("→ Máy in “cần driver của hãng”: bấm “Tìm driver” ở dòng đó, tải + cài driver của hãng, rồi bấm Cài lại.", "→ Printers needing a vendor driver: click “Find driver” on that row, download + install the vendor driver, then click Install again."));
				}
				if (wuBlocked > 0)
				{
					sb.AppendLine("→ Đang bật chặn driver từ Windows Update trong CA05 — tạm mở để cài máy in? " + L("Trang “Chặn driver tự cập nhật” → “\ud83d\udd13 BỎ CHẶN”, bấm Cài lại, cài xong bật chặn lại (" + _netWuBlockReason + ").", "Page “Block driver auto-update” → “\ud83d\udd13 UNBLOCK”, click Install again, then block again (" + _netWuBlockReason + ")."));
				}
				if (ok > 0)
				{
					sb.AppendLine(L("→ Nên đặt IP tĩnh / đặt trước IP (DHCP reservation) cho máy in trên router để IP không đổi.", "→ Give the printer a static IP / DHCP reservation on the router so the IP does not change."));
				}
				SetPrinterReport(sb.ToString());
				int value7 = needDrv + wuBlocked;
				string value8 = ((skipped > 0) ? L($" · {skipped} đã dừng", $" · {skipped} stopped") : "");
				TxtNetPrnStatus.Text = L($"Cài xong: {ok} đã cài · {value7} cần driver · {fail} lỗi{value8}. Xem báo cáo bên dưới.", $"Install finished: {ok} installed · {value7} need a driver · {fail} failed{value8}. See the report below.");
			}
			catch (Exception ex2)
			{
				Diag.Log("PrinterNet", "Warn", "Cài máy in mạng lỗi: " + Diag.Reason(ex2), ex2);
				SetPrinterReport(sb?.ToString() + "\n" + L("Lỗi: ", "Error: ") + ex2.Message);
			}
		}
		finally
		{
			if (tempUnblockedWu)
			{
				try
				{
					await Task.Run(() =>
					{
						DriverBlockService.SetGlobalDriverBlock(block: true);
					});
					sb.AppendLine(L("⚙ Đã CHẶN LẠI tải driver Windows Update (trả về như trước khi cài).", "⚙ Windows Update driver downloads BLOCKED AGAIN (as before installing)."));
					SetPrinterReport(sb.ToString());
					try
					{
						_netWuBlockReason = await Task.Run((Func<string>)PrinterFixService.GetWuDriverBlockReason);
					}
					catch
					{
					}
				}
				catch (Exception ex3)
				{
					Diag.Silent("PrinterNet.ReblockWu", ex3);
				}
			}
			foreach (NetPrinterRow item in rows.Where((NetPrinterRow r) => r.State == NetPrinterRow.RowState.Installing))
			{
				item.State = NetPrinterRow.RowState.Failed;
				item.StatusText = L("✗ Bị gián đoạn", "✗ Interrupted");
			}
			_netInstallBusy = false;
			try
			{
				_netInstallCts?.Dispose();
			}
			catch
			{
			}
			_netInstallCts = null;
			try
			{
				_netInstalledDrivers = await PrinterFixService.GetInstalledPrinterDriverNamesAsync();
			}
			catch
			{
			}
			foreach (NetPrinterRow item2 in _netPrinters.Where((NetPrinterRow r) => r.State == NetPrinterRow.RowState.New || r.State == NetPrinterRow.RowState.NeedDriver || r.State == NetPrinterRow.RowState.Failed))
			{
				item2.Plan = NetPrnPlan(item2.Found);
			}
			NetPrnUpdateButtons();
			await RefreshPrinterOverviewAsync();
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

	private string SelectedPrinterOrReport()
	{
		string selectedPrinterName = GetSelectedPrinterName();
		if (string.IsNullOrWhiteSpace(selectedPrinterName))
		{
			SetPrinterReport(L("Chưa chọn máy in — bấm 1 dòng trong bảng “Máy in & cổng đang dùng”.", "No printer selected — click a row in the “Printers & ports” table."));
		}
		return selectedPrinterName;
	}

	private bool PrinterAnyBusyNotice()
	{
		if (!_printerBusy && !_printerLanBusy && !_printerCodeBusy)
		{
			return false;
		}
		Status(L("Đang chạy một thao tác sửa máy in khác — đợi xong rồi bấm lại.", "Another printer repair is running — wait for it to finish, then try again."));
		return true;
	}

	private async Task RunPrinterPanelAsync(string title, Func<Task<string>> work)
	{
		await RunPrinterLanAsync(title, work);
		await RefreshPrinterOverviewAsync();
	}

	private async void PrinterAddLocalPort_Click(object sender, RoutedEventArgs e)
	{
		string selectedPrinterName = GetSelectedPrinterName();
		InputField port = new InputField
		{
			Label = L("Tên cổng cục bộ", "Local port name"),
			Placeholder = L("Ví dụ: \\\\MAY-CHU\\Canon_LBP2900  (in qua máy chia sẻ, tránh lỗi 0x11b)", "e.g. \\\\SERVER\\Canon_LBP2900  (print through a shared PC, avoids 0x11b)")
		};
		InputField inputField = new InputField();
		inputField.Label = L("Gán cổng cho máy in", "Assign the port to");
		inputField.Options = new string[2]
		{
			selectedPrinterName ?? "",
			L("(chỉ thêm cổng)", "(add the port only)")
		}.Where((string x) => x.Length > 0).ToList();
		InputField inputField2 = inputField;
		if (AskInputs(L("Thêm cổng cục bộ", "Add a local port"), L("Cổng Local dùng để in qua đường dẫn chia sẻ \\\\máy\\máy-in hoặc ra file. Hay dùng khi máy khách bị lỗi 0x11b / 0x709 lúc kết nối kiểu thường.", "A local port prints to a \\\\pc\\printer share path or to a file. Useful when a client gets 0x11b / 0x709 with a normal connection."), L("Thêm cổng", "Add port"), port, inputField2))
		{
			string target = ((inputField2.Value == selectedPrinterName) ? selectedPrinterName : null);
			await RunPrinterPanelAsync(L("THÊM CỔNG LOCAL", "ADD LOCAL PORT"), async () => (await PrinterFixService.AddLocalPortAsync(port.Value, target)).Item2);
		}
	}

	private async void PrinterResumeSelected_Click(object sender, RoutedEventArgs e)
	{
		string n = SelectedPrinterOrReport();
		if (string.IsNullOrWhiteSpace(n))
		{
			return;
		}
		await RunPrinterPanelAsync(L("ĐƯA MÁY IN VỀ ONLINE", "BRING PRINTER ONLINE"), async () =>
		{
			Tuple<bool, string> r = await PrinterFixService.ResumeQueueAsync(n);
			Tuple<bool, string> tuple = await Task.Run(() => PrinterFixService.TrySetWorkOnline(n));
			return (r.Item1 ? "✓ " : "✗ ") + r.Item2 + "\n" + (tuple.Item1 ? "✓ " : "✗ ") + "Use Printer Offline: " + tuple.Item2;
		});
	}

	private async void PrinterRemoveSelected_Click(object sender, RoutedEventArgs e)
	{
		string n = SelectedPrinterOrReport();
		if (!string.IsNullOrWhiteSpace(n) && ShowFluentConfirm(this, L("Gỡ máy in này?", "Remove this printer?"), n, L("Máy in sẽ bị gỡ khỏi Windows, tài liệu đang chờ in của nó bị hủy. Driver vẫn giữ lại — thêm lại máy in rất nhanh.", "The printer is removed from Windows and its pending jobs are cancelled. The driver is kept, so re-adding is quick."), L("Gỡ máy in", "Remove"), isDanger: true))
		{
			await RunPrinterPanelAsync(L("GỠ MÁY IN", "REMOVE PRINTER"), async () => (await PrinterFixService.RemovePrinterAsync(n)).Item2);
		}
	}

	private async void PrinterSpoolerFix_Click(object sender, RoutedEventArgs e)
	{
		if (!ShowFluentConfirm(this, L("Sửa Print Spooler?", "Repair Print Spooler?"), "Print Spooler", L("Đặt Spooler tự chạy cùng Windows, xóa tệp in bị kẹt trong thư mục spool rồi khởi động lại.\nTài liệu đang chờ in sẽ bị xóa (in lại sau).", "Set the Spooler to start automatically, clear stuck files in the spool folder, then restart it.\nPending documents are deleted (print them again)."), L("Sửa ngay", "Repair")))
		{
			return;
		}
		await RunPrinterPanelAsync(L("SỬA PRINT SPOOLER", "REPAIR PRINT SPOOLER"), async () =>
		{
			Tuple<bool, string> a = await PrinterFixService.SetSpoolerAutomaticAsync();
			await Task.Run(() => PrinterFixService.StopServiceWait("Spooler"));
			Tuple<bool, string> c = await PrinterFixService.ClearSpoolFolderAsync();
			Tuple<bool, string> tuple = await PrinterFixService.StartSpoolerAsync();
			return (a.Item1 ? "✓ " : "✗ ") + a.Item2 + "\n" + (c.Item1 ? "✓ " : "✗ ") + c.Item2 + "\n" + (tuple.Item1 ? "✓ " : "✗ ") + tuple.Item2;
		});
	}

	private async void PrinterInstallPdf_Click(object sender, RoutedEventArgs e)
	{
		await RunPrinterPanelAsync(L("CÀI MICROSOFT PRINT TO PDF", "INSTALL MICROSOFT PRINT TO PDF"), async () => (await PrinterFixService.InstallPrintToPdfAsync()).Item2);
	}

	private async void PrinterCaptFix_Click(object sender, RoutedEventArgs e)
	{
		if (!ShowFluentConfirm(this, L("Sửa lỗi Canon LBP (USB)?", "Fix Canon LBP (USB)?"), "Communication error", L("CA05 kiểm tra máy Canon LBP (driver CAPT) đang cắm USB:\n• Đúng cổng: chỉ tắt in 2 chiều.\n• Sai cổng: sao lưu rồi xóa danh sách cổng USB cũ, khởi động lại Spooler, xóa + tạo lại máy in trên đúng cổng (giữ tên, chia sẻ, mặc định; mất thiết lập in riêng như khổ giấy).\nMáy in đang có tài liệu chờ in thì chỉ đổi cổng, không xóa.", "CA05 checks the Canon LBP (CAPT driver) plugged in over USB:\n• Right port: only turns off bidirectional printing.\n• Wrong port: backs up and clears the old USB port list, restarts the Spooler, removes + re-creates the printer on the right port (keeps name, sharing, default; loses custom print settings such as paper size).\nA printer with pending jobs only gets its port switched, it is not removed."), L("Sửa ngay", "Fix now")))
		{
			return;
		}
		await RunPrinterPanelAsync(L("SỬA COMMUNICATION ERROR (CANON LBP)", "FIX COMMUNICATION ERROR (CANON LBP)"), async () =>
		{
			PrinterFixService.CaptFixResult captFixResult = await PrinterFixService.FixCanonCaptAsync(await PrinterFixService.GetQueuesAsync());
			if (!captFixResult.Found)
			{
				return L("Không thấy máy in Canon LBP (driver CAPT) nào đang cài hoặc đang cắm.", "No Canon LBP (CAPT driver) printer installed or plugged in.");
			}
			StringBuilder sb = new StringBuilder();
			foreach (string item in captFixResult.Fixed)
			{
				sb.AppendLine("✓ " + item);
			}
			foreach (string item2 in captFixResult.NotFixed)
			{
				sb.AppendLine("✗ " + item2);
			}
			foreach (string item3 in captFixResult.Manual)
			{
				sb.AppendLine("• " + item3);
			}
			if (captFixResult.NeedSpoolerRestart)
			{
				Tuple<bool, string> tuple = await PrinterFixService.RestartSpoolerAsync();
				sb.AppendLine((tuple.Item1 ? "✓ " : "✗ ") + tuple.Item2);
			}
			if (sb.Length == 0)
			{
				sb.Append(L("Máy in Canon LBP đã đúng cổng USB và đã tắt in 2 chiều — không cần sửa.", "The Canon LBP is already on the right USB port with bidirectional printing off — nothing to fix."));
			}
			return sb.ToString().TrimEnd();
		});
	}

	private async void PrinterDriverBackup_Click(object sender, RoutedEventArgs e)
	{
		string text = L("Sao lưu máy in + driver ra file", "Back up printers + drivers to a file");
		string text2 = L("Khôi phục từ file sao lưu", "Restore from a backup file");
		InputField inputField = new InputField();
		inputField.Label = L("Chọn việc", "Action");
		inputField.Options = new string[2] { text, text2 };
		InputField inputField2 = inputField;
		if (!AskInputs(L("Sao lưu / khôi phục driver máy in", "Back up / restore printer drivers"), L("Dùng công cụ PrintBrm có sẵn của Windows: gom mọi máy in, driver, cổng vào 1 file .printerExport — cài lại Windows xong khôi phục là in được ngay.", "Uses Windows' built-in PrintBrm: packs every printer, driver and port into one .printerExport file — restore it after reinstalling Windows."), L("Tiếp tục", "Continue"), inputField2))
		{
			return;
		}
		if (inputField2.Value == text)
		{
			Microsoft.Win32.SaveFileDialog dlg = new Microsoft.Win32.SaveFileDialog
			{
				Filter = "Printer export (*.printerExport)|*.printerExport",
				FileName = "MayIn_" + Environment.MachineName + "_" + DateTime.Now.ToString("yyyyMMdd") + ".printerExport"
			};
			if (dlg.ShowDialog(this) == true)
			{
				await RunPrinterPanelAsync(L("SAO LƯU MÁY IN + DRIVER", "BACK UP PRINTERS + DRIVERS"), async () => (await PrinterFixService.BackupPrintersAsync(dlg.FileName)).Item2);
			}
			return;
		}
		Microsoft.Win32.OpenFileDialog dlg2 = new Microsoft.Win32.OpenFileDialog
		{
			Filter = "Printer export (*.printerExport)|*.printerExport"
		};
		if (dlg2.ShowDialog(this) == true)
		{
			await RunPrinterPanelAsync(L("KHÔI PHỤC MÁY IN + DRIVER", "RESTORE PRINTERS + DRIVERS"), async () => (await PrinterFixService.RestorePrintersAsync(dlg2.FileName)).Item2);
		}
	}

	private async void PrinterFixDriverInstall_Click(object sender, RoutedEventArgs e)
	{
		if (PrinterAnyBusyNotice())
		{
			return;
		}
		List<string> drivers = await PrinterFixService.GetRemovableUnusedDriversAsync();
		string text = ((drivers.Count == 0) ? L("\n\nKhông có driver thừa nào sẽ bị gỡ.", "\n\nNo leftover driver will be removed.") : (L($"\n\nDriver sẽ gỡ ({drivers.Count}, KHÔNG hoàn tác được — cần lại thì cài lại driver của hãng):\n", $"\n\nDrivers to remove ({drivers.Count}, CANNOT be undone — reinstall the vendor driver if needed):\n") + string.Join("\n", from d in drivers.Take(15)
			select "• " + d) + ((drivers.Count > 15) ? "\n…" : "")));
		if (ShowFluentConfirm(this, L("Sửa lỗi không cài được driver?", "Fix printer driver install errors?"), L("Mọi hãng máy in", "Any printer brand"), L("CA05 sẽ: khởi động lại Spooler, bật thành phần in của Windows, bổ sung mscms.dll, kiểm tra Windows Update có chặn driver không, và gỡ các driver máy in KHÔNG còn máy in nào dùng (bản lỗi còn sót). Driver có sẵn của Windows (Microsoft, Remote Desktop Easy Print…) luôn được giữ.", "CA05 will restart the Spooler, enable Windows printing components, add mscms.dll, check whether Windows Update blocks drivers, and remove printer drivers that NO printer uses (broken leftovers). Built-in Windows drivers (Microsoft, Remote Desktop Easy Print…) are always kept.") + text, L("Sửa ngay", "Fix"), drivers.Count > 0))
		{
			await RunPrinterPanelAsync(L("SỬA LỖI KHÔNG CÀI ĐƯỢC DRIVER", "FIX DRIVER INSTALL ERRORS"), async () => (await PrinterFixService.FixDriverInstallAsync(drivers)).Item2);
		}
	}

	private async void PrinterSpoolerDefaults_Click(object sender, RoutedEventArgs e)
	{
		if (ShowFluentConfirm(this, L("Khôi phục cấu hình Spooler gốc?", "Restore the default Spooler configuration?"), PrinterFixService.WindowsVersionText(), L("Đưa dịch vụ Print Spooler về đúng cấu hình gốc của Windows 10/11 (tự chạy, phụ thuộc RPCSS + http, tự khởi động lại khi lỗi) và kiểm tra 4 bộ quản lý cổng gốc. Không đụng tới máy in và driver.", "Reset the Print Spooler service to the Windows 10/11 defaults (automatic, depends on RPCSS + http, restarts on failure) and check the 4 built-in port monitors. Printers and drivers are not touched."), L("Khôi phục", "Restore")))
		{
			await RunPrinterPanelAsync(L("KHÔI PHỤC SPOOLER GỐC", "RESTORE DEFAULT SPOOLER"), async () => (await PrinterFixService.RestoreSpoolerDefaultsAsync()).Item2);
		}
	}

	private async void PrinterCredSaveInline_Click(object sender, RoutedEventArgs e)
	{
		string s = TxtCredServer.Text;
		string u = TxtCredUser.Text;
		string p = PwdCred.Password;
		await RunPrinterLanAsync(L("LƯU TÀI KHOẢN MÁY CHỦ IN", "SAVE PRINT SERVER ACCOUNT"), async () => (await PrinterFixService.SaveServerCredentialAsync(s, u, p)).Item2);
		PwdCred.Clear();
	}

	private async void PrinterCredDeleteInline_Click(object sender, RoutedEventArgs e)
	{
		string s = TxtCredServer.Text;
		await RunPrinterLanAsync(L("XÓA TÀI KHOẢN MÁY CHỦ IN", "DELETE PRINT SERVER ACCOUNT"), async () => (await PrinterFixService.DeleteServerCredentialAsync(s)).Item2);
	}

	private async void PrinterCredList_Click(object sender, RoutedEventArgs e)
	{
		string text = L("=== TÀI KHOẢN ĐÃ LƯU ===\n", "=== SAVED ACCOUNTS ===\n");
		SetPrinterReport(text + await PrinterFixService.ListSavedCredentialsAsync());
	}

	private void PrinterCredOpenManager_Click(object sender, RoutedEventArgs e)
	{
		OpenShell("control.exe", "/name Microsoft.CredentialManager");
	}

	private async void PrinterCreateShareUser_Click(object sender, RoutedEventArgs e)
	{
		if (PwdShareUser.Password != PwdShareUser2.Password)
		{
			SetPrinterReport(L("Hai ô mật khẩu chưa giống nhau.", "The two passwords do not match."));
			return;
		}
		string u = TxtShareUser.Text;
		string p = PwdShareUser.Password;
		await RunPrinterLanAsync(L("TẠO TÀI KHOẢN CHIA SẺ MÁY IN", "CREATE PRINTER SHARING ACCOUNT"), async () => (await PrinterFixService.CreateShareUserAsync(u, p)).Item2);
		PwdShareUser.Clear();
		PwdShareUser2.Clear();
	}

	private void PrinterOpenUserManager_Click(object sender, RoutedEventArgs e)
	{
		OpenShell("ms-settings:otherusers", null);
	}

	private async void PrinterFileShareFix_Click(object sender, RoutedEventArgs e)
	{
		await RunPrinterLanAsync(L("SỬA CHIA SẺ DỮ LIỆU LAN", "FIX LAN FILE SHARING"), async () =>
		{
			string item = (await PrinterFixService.EnableFirewallSharingAsync()).Item2;
			return item + "\n" + (await PrinterFixService.EnableNetworkSharingServicesAsync()).Item2;
		});
	}

	private async void PrinterGuestShareOn_Click(object sender, RoutedEventArgs e)
	{
		if (ShowFluentConfirm(this, L("Cho mở chia sẻ không cần mật khẩu?", "Allow password-less share access?"), L("Đặt 3 giá trị registry — giảm bảo mật", "Sets 3 registry values — lowers security"), L("CA05 sẽ ĐẶT 3 giá trị registry sau (lưu giá trị cũ để Hoàn tác):\n• AllowInsecureGuestAuth = 1 (ở LanmanWorkstation\\Parameters và Policies) — cho đăng nhập khách (không mật khẩu) qua SMB\n• RequireSecuritySignature = 0 — TẮT bắt buộc ký SMB (dễ bị tấn công xen giữa)\n\nCA05 KHÔNG mở tài khoản mật khẩu trống hay chia sẻ quản trị qua mạng.\n⚠ HỆ QUẢ: hạ bảo mật chia sẻ của máy — chỉ dùng trong mạng nội bộ TIN CẬY (văn phòng, nhà). Xong việc bấm “Hoàn tác” để trả về như cũ.", "CA05 will SET these 3 registry values (old values saved for Undo):\n• AllowInsecureGuestAuth = 1 (in LanmanWorkstation\\Parameters and Policies) — allows guest (password-less) SMB sign-in\n• RequireSecuritySignature = 0 — turns OFF required SMB signing (opens the door to man-in-the-middle)\n\nCA05 does NOT open blank-password accounts or admin shares over the network.\n⚠ CONSEQUENCE: lowers this PC's share security — use only on a TRUSTED local network (office, home). When done, click “Undo” to restore."), L("Bật", "Enable"), isDanger: true))
		{
			await RunPrinterLanAsync(L("CHO MỞ CHIA SẺ KHÔNG MẬT KHẨU", "ALLOW PASSWORD-LESS SHARES"), () => Task.FromResult(PrinterFixService.SetGuestShareAccess(allow: true).Item2));
		}
	}

	private async void PrinterGuestShareOff_Click(object sender, RoutedEventArgs e)
	{
		await RunPrinterLanAsync(L("HOÀN TÁC CHIA SẺ KHÔNG MẬT KHẨU", "UNDO PASSWORD-LESS SHARES"), () => Task.FromResult(PrinterFixService.SetGuestShareAccess(allow: false).Item2));
	}

	private void PrinterOpenAdvSharing_Click(object sender, RoutedEventArgs e)
	{
		OpenShell("control.exe", "/name Microsoft.NetworkAndSharingCenter /page Advanced");
	}

	private void PrinterOpenRemoteShare_Click(object sender, RoutedEventArgs e)
	{
		InputField inputField = new InputField
		{
			Label = L("Tên hoặc IP máy khác", "Other PC name or IP"),
			Placeholder = L("Ví dụ: MAY-KE-TOAN  hoặc  192.168.1.10", "e.g. ACCOUNTING-PC  or  192.168.1.10")
		};
		if (AskInputs(L("Mở thư mục chia sẻ của máy khác", "Open another PC's shares"), null, L("Mở", "Open"), inputField))
		{
			string text = inputField.Value.Trim().TrimStart('\\');
			if (text.Length != 0)
			{
				OpenShell("explorer.exe", "\\\\" + text);
			}
		}
	}

	private void OpenShell(string file, string args)
	{
		try
		{
			Process.Start(new ProcessStartInfo(file, args ?? "")
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			SetPrinterReport(L("Không mở được: ", "Could not open: ") + ex.Message);
		}
	}

	[DllImport("kernel32.dll")]
	private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

	private void UpdateSaverOverview(BatteryPowerState st)
	{
		try
		{
			if (GetSystemPowerStatus(out var s))
			{
				if ((s.BatteryFlag & 0x80) != 0 || s.BatteryLifePercent == byte.MaxValue)
				{
					TxtSaverBatPct.Text = "—";
					TxtSaverBatState.Text = "Máy không có pin (PC bàn)";
				}
				else
				{
					int batteryLifePercent = s.BatteryLifePercent;
					TxtSaverBatPct.Text = batteryLifePercent + "%";
					TextBlock txtSaverBatPct = TxtSaverBatPct;
					Color color;
					if (batteryLifePercent <= 20)
					{
						color = Color.FromRgb(239, 68, 68);
					}
					else
					{
						color = ((batteryLifePercent <= 40) ? Color.FromRgb(245, 158, 11) : Color.FromRgb(34, 197, 94));
					}
					txtSaverBatPct.Foreground = new SolidColorBrush(color);
					bool flag = s.ACLineStatus == 1;
					string text = ((!flag && s.BatteryLifeTime > 0) ? $" · còn ~{s.BatteryLifeTime / 3600}h{s.BatteryLifeTime % 3600 / 60:00}" : "");
					TextBlock txtSaverBatState = TxtSaverBatState;
					string text2;
					if (flag)
					{
						text2 = (((s.BatteryFlag & 8) != 0) ? "⚡ Đang sạc" : "\ud83d\udd0c Đang cắm sạc");
					}
					else
					{
						text2 = "\ud83d\udd0b Đang dùng pin" + text;
					}
					txtSaverBatState.Text = text2;
				}
			}
			Border border = null;
			ProcessorBoostMode boostOnBattery = st.BoostOnBattery;
			ProcessorBoostMode boostPluggedIn = st.BoostPluggedIn;
			int energySaverThresholdDc = st.EnergySaverThresholdDc;
			string text3;
			if (boostOnBattery == ProcessorBoostMode.Disabled && boostPluggedIn == ProcessorBoostMode.Disabled)
			{
				text3 = "\ud83d\udd0b Siêu tiết kiệm";
				border = BdSaverModeEco;
			}
			else if (boostOnBattery == ProcessorBoostMode.Disabled && energySaverThresholdDc >= 100)
			{
				text3 = "⚡ Tối ưu (khuyên dùng)";
				border = BdSaverModeRec;
			}
			else if ((boostOnBattery == ProcessorBoostMode.EfficientEnabled || boostOnBattery == ProcessorBoostMode.EfficientAggressive) && energySaverThresholdDc > 0 && energySaverThresholdDc < 100)
			{
				text3 = "⚖ Cân bằng";
				border = BdSaverModeBal;
			}
			else if (boostOnBattery == ProcessorBoostMode.Disabled || energySaverThresholdDc > 0)
			{
				text3 = ((st.LowBatteryNotificationOptimized || boostOnBattery != ProcessorBoostMode.Aggressive || boostPluggedIn != ProcessorBoostMode.Aggressive) ? "Tùy chỉnh riêng" : "Mặc định Windows");
			}
			else
			{
				text3 = "\ud83d\ude80 Hiệu năng";
				border = BdSaverModePerf;
			}
			TxtSaverModeNow.Text = text3;
			(Border, System.Windows.Controls.Button, string, string)[] array = new (Border, System.Windows.Controls.Button, string, string)[4]
			{
				(BdSaverModeRec, BtnSaverPresetRec, "Áp dụng", "Apply"),
				(BdSaverModeEco, BtnSaverPresetEco, "Chọn", "Select"),
				(BdSaverModeBal, BtnSaverPresetBal, "Chọn", "Select"),
				(BdSaverModePerf, BtnSaverPresetPerf, "Chọn", "Select")
			};
			for (int i = 0; i < array.Length; i++)
			{
				(Border, System.Windows.Controls.Button, string, string) tuple = array[i];
				if (tuple.Item1 != null)
				{
					bool flag2 = tuple.Item1 == border;
					tuple.Item1.SetResourceReference(Border.BorderBrushProperty, flag2 ? "AccentBrush" : "LineBrush");
					tuple.Item1.SetResourceReference(Border.BackgroundProperty, flag2 ? "AccentSoftBrush" : "Surface2Brush");
					if (tuple.Item2 != null)
					{
						tuple.Item2.Content = (flag2 ? L("✓ Đang dùng", "✓ In use") : L(tuple.Item3, tuple.Item4));
					}
				}
			}
		}
		catch
		{
		}
	}

	private void SetUpdateBusy(bool busy)
	{
		_updateBusy = busy;
		if (busy)
		{
			_wuReadSeq++;
		}
		bool flag = _updateSnapshot?.IsAdmin ?? false;
		bool flag2 = _updateSnapshot != null;
		BtnUpdateRefresh.IsEnabled = !busy;
		BtnReapplyUpdate.IsEnabled = !busy & flag & flag2;
		BtnVerifyFeature.IsEnabled = !busy;
		BtnGpUpdateFeature.IsEnabled = !busy & flag;
		SwUpdate.IsEnabled = !busy & flag & flag2;
		SwStore.IsEnabled = !busy & flag;
		SwFeature.IsEnabled = !busy & flag & flag2;
		HeroUpdate.ActionEnabled = (!busy && !_heroBusy) & flag & flag2;
		HeroUpdate.SecondaryActionEnabled = ((!busy && !_heroBusy) & flag & flag2) && HeroUpdate.ShowSecondaryAction;
		if (HeroVersion != null)
		{
			HeroVersion.ActionEnabled = !busy & flag & flag2;
		}
	}

	private static Border BuildStatusChip(string text, int kind, string tooltip = null)
	{
		return HeroKitHelper.BuildStatusChip(text, kind, tooltip);
	}

	private void AddChip(string text, int kind)
	{
		PnlChips.Children.Add(BuildStatusChip(text, kind));
	}

	private static int ChipKind(bool shouldBeOn, bool isOn)
	{
		if (shouldBeOn != isOn)
		{
			return 2;
		}
		return isOn ? 1 : 0;
	}

	private void SetAdminBadge(bool isAdmin)
	{
		TxtAdminBadge.Text = (isAdmin ? "●  Đang chạy quyền Administrator" : "●  Chưa có quyền Administrator");
		TxtAdminBadge.SetResourceReference(TextBlock.ForegroundProperty, isAdmin ? "OkBrush" : "WarnBrush");
	}

	private void RenderUpdate(WindowsUpdateControlService.Snapshot state)
	{
		_updateSnapshot = state;
		_lastUpdateRead = DateTime.UtcNow;
		_lastSig = StateSig(state, _conflicts?.BlockingCount ?? 0);
		TouchLive(changed: false);
		WindowsUpdatePolicy.BlockState state2 = state.State;
		bool flag = state2 == WindowsUpdatePolicy.BlockState.Blocked;
		bool flag2 = state2 == WindowsUpdatePolicy.BlockState.Partial;
		TxtWindowsVersion.Text = state.Product + " " + state.DisplayVersion + "   ·   Build " + state.Build + (string.IsNullOrEmpty(state.Edition) ? "" : (" (" + state.Edition + ")"));
		SetAdminBadge(state.IsAdmin);
		SwUpdate.IsChecked = flag;
		if (flag)
		{
			SwStore.IsChecked = state.StoreFriendlyBlocked;
		}
		SwFeature.IsChecked = state.FeatureLocked;
		BtnReapplyUpdate.Visibility = Visibility.Collapsed;
		PnlChips.Children.Clear();
		AddChip("Chính sách chặn (GPO + MDM): " + ((state.AutoPolicyOff && state.DisableOsUpgrade) ? "đã bật" : "đang tắt"), ChipKind(flag, state.AutoPolicyOff && state.DisableOsUpgrade));
		AddChip("Điều phối cập nhật (UsoSvc, WaaSMedic): " + ((state.UsoDisabled && state.MedicDisabled) ? "đã khóa" : "đang mở"), ChipKind(flag, state.UsoDisabled && state.MedicDisabled));
		int kind = ((!flag) ? ((state.TasksDisabled != 0) ? 2 : 0) : ((state.TasksChecked > 0 && state.TasksDisabled >= state.TasksChecked) ? 1 : 2));
		AddChip("Tác vụ nền: " + state.TasksDisabled + "/" + state.TasksChecked + " đã tắt", kind);
		AddChip("Microsoft Store: " + (state.StoreAllowed ? "tải được" : "bị chặn"), flag ? 1 : 0);
		if (flag)
		{
			AddChip("Tự giữ chặn (Guard): " + (state.GuardEnabled ? "bật" : "tắt"), state.GuardEnabled ? 1 : 2);
		}
		if (state.SoftPaused)
		{
			AddChip("Đang Pause kiểu cũ tới " + state.SoftPauseEnd, 2);
		}
		AddChip("Sao lưu CA05: " + (state.HardBackup ? "đã lưu" : "chưa có"), (!state.HardBackup && flag) ? 2 : 0);
		TxtFeatureCurrentOs.Text = $"Hệ điều hành đang chạy: {state.Product} {state.DisplayVersion} · Build {state.Build}" + (string.IsNullOrEmpty(state.Edition) ? "" : (" (" + state.Edition + ")"));
		TxtFeatureUpdateState.Text = (state.FeatureLocked ? ("Đang khóa cố định ở " + state.FeatureProduct + " " + state.FeatureTarget + ((state.FeatureProduct == state.Product && state.FeatureTarget == state.DisplayVersion) ? " (bản hiện tại)" : "") + (state.FeatureMdmSynced ? " · Đồng bộ GPO + MDM ✓" : " · Chỉ GPO (bấm Khóa lại để đồng bộ MDM)")) : "Đang tắt — Windows có thể tự động tải và nâng lên phiên bản lớn mới (25H2, 26H2...).");
		TxtFeatureUpdateState.SetResourceReference(TextBlock.ForegroundProperty, state.FeatureLocked ? "OkBrush" : "TextBrush");
		RenderFeaturePresets(state);
		if (HeroVersion != null)
		{
			HeroVersion.Kind = ((!state.FeatureLocked) ? HeroKind.Open : HeroKind.Locked);
			HeroVersion.Title = (state.FeatureLocked ? ("Đã khóa ở " + state.FeatureProduct + " " + state.FeatureTarget) : ("Chưa khóa phiên bản (" + state.Product + " " + state.DisplayVersion + ")"));
			HeroVersion.Subtitle = (state.FeatureLocked ? $"Giữ cố định tại {state.FeatureProduct} {state.FeatureTarget} (GPO 64-bit + MDM PolicyManager). Máy vẫn nhận bản vá bảo mật hằng tháng nhưng không tự nâng lên bản lớn mới." : ($"Đang chạy {state.Product} {state.DisplayVersion} · Build {state.Build}" + (string.IsNullOrEmpty(state.Edition) ? "" : (" (" + state.Edition + ")")) + ". Bấm nút bên phải để khóa giữ nguyên phiên bản hiện tại."));
			if (state.Product == "Windows 10")
			{
				HeroBanner heroVersion = HeroVersion;
				heroVersion.Subtitle = heroVersion.Subtitle + "\n" + L("ℹ Windows 10 22H2 là bản cuối cùng — Microsoft không phát hành bản lớn mới cho Windows 10, chỉ có thể nâng lên Windows 11.", "ℹ Windows 10 22H2 is the final release — there are no new Windows 10 feature updates, only the upgrade to Windows 11.");
			}
			HeroVersion.ActionText = (state.FeatureLocked ? "MỞ KHÓA PHIÊN BẢN" : ("KHÓA TẠI " + state.DisplayVersion));
			HeroVersion.ActionIcon = (state.FeatureLocked ? HeroBanner.GeoUnlock : HeroBanner.GeoLock);
			HeroVersion.StatusLine = (state.FeatureLocked ? ("Trạng thái thật: ĐÃ KHÓA (" + state.FeatureTarget + ")") : "Trạng thái thật: ĐANG MỞ");
			HeroVersion.Percent = 100.0;
		}
		string text;
		if (state.MedicProtectedByOs)
		{
			text = "Khóa điều phối (" + state.MedicState + ")";
		}
		else
		{
			text = (state.MedicDisabled ? "Disabled" : state.MedicState);
		}
		TxtUpdateAudit.Text = "Chế độ: " + (state.HardBlocked ? "chặn hoàn toàn" : (state.StoreFriendlyBlocked ? "chặn, cho phép Store" : (flag2 ? "dở dang" : "chưa chặn"))) + "\nNoAutoUpdate: " + (state.AutoPolicyOff ? "1" : "—") + "   DisableOSUpgrade: " + (state.DisableOsUpgrade ? "1" : "—") + "   DoNotConnect: " + (state.DoNotConnect ? "1" : "—") + "   WU Access: " + (state.StoreBlocked ? "chặn" : "mở") + "\nwuauserv: " + (state.ServiceDisabled ? "Disabled" : "Manual") + " (" + state.ServiceState + ")   UsoSvc: " + (state.UsoDisabled ? "Disabled" : state.UsoState) + "   WaaSMedic: " + text + "\nBITS: " + (state.BitsDisabled ? "Disabled" : ("Manual (" + state.BitsState + ")")) + "   DoSvc: " + (state.DoDisabled ? "Disabled" : ("Manual (" + state.DoState + ")")) + "\nTask chính: " + state.TasksDisabled + "/" + state.TasksChecked + " Disabled   Pause: " + (state.SoftPaused ? ("tới " + state.SoftPauseEnd) : (state.StoreFriendlyBlocked ? "tới 2099 (bảo hiểm Store)" : "không")) + "   Guard: " + (state.GuardEnabled ? "bật" : "tắt") + "\nFeature lock: " + (state.FeatureLocked ? (state.FeatureProduct + " " + state.FeatureTarget + (state.FeatureMdmSynced ? " (GPO + MDM ✓)" : " (chỉ GPO)")) : "chưa khóa") + "\nSao lưu: " + (state.HardBackup ? "Hard ✓  " : "") + (state.SoftBackup ? "Soft ✓  " : "") + (state.FeatureBackup ? "Phiên bản ✓" : "") + ((state.HardBackup || state.SoftBackup || state.FeatureBackup) ? "" : "—") + "\n\nLưu ý: xác minh cấu hình KHÔNG đồng nghĩa Windows sẽ không bao giờ cập nhật. Máy do tổ chức quản lý (GPO/MDM) có thể ghi đè chính sách.";
		RenderAdvice(state);
		SetUpdateBusy(_updateBusy);
	}

	private void RenderAdvice(WindowsUpdateControlService.Snapshot state)
	{
		if (state != null)
		{
			int num = _conflicts?.Count ?? 0;
			int num2 = _conflicts?.BlockingCount ?? 0;
			_masterLocked = WindowsUpdateAuthority.HasLockTrace(state.AutoPolicyOff, state.DisableOsUpgrade, state.DoNotConnect, state.StoreBlocked, state.ServiceDisabled, state.UsoDisabled, state.MedicDisabled, state.SoftPaused, state.HardBackup, state.TasksDisabled, num2);
			List<string> list = new List<string>();
			if (state.AutoPolicyOff || state.DisableOsUpgrade || state.DoNotConnect || state.StoreBlocked)
			{
				list.Add("chính sách");
			}
			if (state.ServiceDisabled || state.UsoDisabled || state.MedicDisabled)
			{
				list.Add("dịch vụ");
			}
			if (state.TasksDisabled > 0)
			{
				list.Add("tác vụ nền");
			}
			if (state.SoftPaused)
			{
				list.Add("Pause 2099");
			}
			if (num2 > 0)
			{
				list.Add("IFEO/hosts của phần mềm khác");
			}
			string name = (_masterLocked ? "WarnBrush" : "OkBrush");
			ApplyHero(state, list);
			TxtAdviceTitle.Text = (_masterLocked ? ("Phát hiện khóa: " + string.Join(", ", list)) : "Không có khóa nào — Windows Update đang mở hoàn toàn");
			TxtAdviceTitle.SetResourceReference(TextBlock.ForegroundProperty, name);
			TxtAdviceDetail.Text = ((num > 0) ? ("Có " + num + " dấu vết phần mềm chặn/bật khác. CA05 sẽ vô hiệu hóa chúng mỗi khi bạn bấm nút (không xóa file, không gỡ cài đặt).") : "Không thấy Stop Updates, Windows Update Blocker, WuMgr hay công cụ tương tự. Một lần bấm là đổi trạng thái.");
			if (num > 0)
			{
				TxtConflicts.Text = "Phát hiện:\n" + _conflicts.Summary;
				TxtConflicts.Visibility = Visibility.Visible;
			}
			else
			{
				TxtConflicts.Visibility = Visibility.Collapsed;
			}
		}
	}

	private async Task RefreshConflictsAsync()
	{
		try
		{
			_conflicts = await Task.Run((Func<WindowsUpdateControlService.ConflictReport>)WindowsUpdateControlService.DetectConflicts);
			if (_updateSnapshot != null)
			{
				_lastSig = StateSig(_updateSnapshot, _conflicts?.BlockingCount ?? 0);
				RenderAdvice(_updateSnapshot);
			}
		}
		catch
		{
		}
	}

	private async void Master_Click(object sender, RoutedEventArgs e)
	{
		if (!NewPcBlocks() && !_updateBusy && !_heroBusy && _updateSnapshot != null)
		{
			HeroBegin("Đang kiểm tra trạng thái thật…", "Đọc Registry, dịch vụ, tác vụ nền");
			try
			{
				_updateSnapshot = await Task.Run((Func<WindowsUpdateControlService.Snapshot>)WindowsUpdateControlService.Read);
				_conflicts = await Task.Run((Func<WindowsUpdateControlService.ConflictReport>)WindowsUpdateControlService.DetectConflicts);
				RenderUpdate(_updateSnapshot);
			}
			catch (Exception ex)
			{
				await HeroEndAsync(success: false, "");
				Status(L("Không đọc được trạng thái Windows Update: " + ex.Message, "Could not read Windows Update state: " + ex.Message));
				return;
			}
			await HeroEndAsync(success: true, L("Đã đọc trạng thái thật", "Real state read"));
			await RunTakeControlAsync(!_masterLocked, SwStore.IsChecked == true);
		}
	}

	private async void LockAlt_Click(object sender, RoutedEventArgs e)
	{
		if (!NewPcBlocks() && !_updateBusy && !_heroBusy && _updateSnapshot != null)
		{
			await RunTakeControlAsync(wantBlock: true, SwStore.IsChecked == true);
		}
	}

	private async Task RunTakeControlAsync(bool wantBlock, bool allowStore, bool confirm = true)
	{
		StringBuilder lines;
		if (!ElevationService.RequireAdmin())
		{
			Status("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (_updateBusy || _heroBusy || _updateSnapshot == null)
			{
				return;
			}
			string mode;
			if (wantBlock)
			{
				mode = (allowStore ? "KHÓA (giữ Microsoft Store)" : "KHÓA CỨNG (cả Microsoft Store)");
			}
			else
			{
				mode = "MỞ Windows Update";
			}
			WuOpenPlanner.Intent intent = WuOpenPlanner.Intent.UndoQa98;
			if (!wantBlock)
			{
				WuOpenPlanner.BackupState backup;
				try
				{
					backup = await Task.Run((Func<WuOpenPlanner.BackupState>)WindowsUpdateControlService.ReadQa98BackupState);
				}
				catch
				{
					backup = WuOpenPlanner.BackupState.Broken;
				}
				intent = WuOpenPlanner.IntentFor(backup);
			}
			string title;
			string text;
			if (wantBlock)
			{
				title = "CA05 nắm quyền Windows Update";
				text = "CA05 sẽ giành quyền điều khiển và " + mode + ":\n\n• Dừng và vô hiệu hóa công cụ chặn/bật Windows Update của hãng khác đang chạy hoặc còn khởi động cùng máy (không xóa file, không gỡ cài đặt).\n• Áp khóa đa lớp của CA05 và bật Guard.\n• Tự đọc lại trạng thái thật và áp tiếp tối đa 3 lượt cho tới khi khớp.\n\nCông cụ ngoài sẽ không còn hoạt động cho tới khi bạn tự bật lại chúng.";
			}
			else if (intent == WuOpenPlanner.Intent.UndoQa98)
			{
				title = L("Hoàn tác CA05", "Undo CA05");
				text = L("CA05 sẽ CHỈ HOÀN TÁC phần chính CA05 đã ghi khi chặn Windows Update:\n\n• Trả chính sách, dịch vụ, tác vụ nền về đúng bản sao CA05 đã lưu.\n• KHÔNG đụng tới chính sách của tổ chức hay công cụ chặn của hãng khác.\n• Thiếu bản sao hoặc khôi phục lỗi: dừng, giữ nguyên bản sao và báo lại.", "CA05 will ONLY UNDO what CA05 itself wrote when blocking Windows Update:\n\n• Restore policies, services and background tasks to CA05's saved backup.\n• Organization policies and other vendors' blocking tools are NOT touched.\n• If the backup is missing or the restore fails: stop, keep the backup and report.");
			}
			else
			{
				title = L("Sửa Windows Update", "Repair Windows Update");
				text = L("Không có bản sao của CA05. CA05 sẽ SỬA Windows Update do bên khác chặn:\n\n• Kiểm tra máy có do tổ chức quản lý (domain, MDM, WSUS) không. Có hoặc chưa xác minh được thì dừng, không ghi gì.\n• Xuất chính sách hiện tại ra file .reg trước khi sửa.\n• Dừng và vô hiệu hóa công cụ chặn/bật Windows Update của hãng khác (không xóa file, không gỡ cài đặt).\n• Gỡ chính sách chặn, Pause, đưa dịch vụ về mặc định, bật lại tác vụ nền.\n\nCông cụ ngoài sẽ không còn hoạt động cho tới khi bạn tự bật lại chúng.", "There is no CA05 backup. CA05 will REPAIR Windows Update blocked by something else:\n\n• Check whether the PC is managed by an organization (domain, MDM, WSUS). If it is, or this cannot be verified, stop without writing anything.\n• Export the current policy to a .reg file before repairing.\n• Stop and disable other vendors' Windows Update blocking tools (no files deleted, nothing uninstalled).\n• Remove blocking policies and Pause, set services back to default, re-enable background tasks.\n\nExternal tools will stay inactive until you turn them back on yourself.");
			}
			if (confirm && !ConfirmText(this, text, title))
			{
				return;
			}
			bool repairConfirmed = confirm && intent == WuOpenPlanner.Intent.RepairWindowsUpdate;
			SetUpdateBusy(busy: true);
			HeroBegin(wantBlock ? "Đang KHÓA Windows Update…" : "Đang MỞ Windows Update…", "Chuẩn bị");
			PnlTakeLog.Visibility = Visibility.Visible;
			TxtTakeLog.Text = "Đang bắt đầu...";
			Status("CA05 đang giành quyền Windows Update... (có thể mất 10–30 giây)");
			WindowsUpdateControlService.TakeControlResult res;
			bool success;
			try
			{
				lines = new StringBuilder();
				res = await Task.Run(() => WindowsUpdateControlService.TakeControlAsync(wantBlock, allowStore, Progress, (int p, string t) =>
				{
					HeroStage(p, t);
				}, intent, repairConfirmed));
				if (wantBlock && res.Success)
				{
					HeroStage(97, "Bật Guard giữ khóa");
					try
					{
						await WindowsUpdateControlService.EnableGuardAsync();
						res.Log.Add("Đã bật Guard giữ chặn.");
					}
					catch (Exception ex)
					{
						res.Log.Add("Bật Guard lỗi: " + ex.Message);
					}
				}
				HeroStage(98, "Đọc lại trạng thái cuối cùng");
				TxtTakeLog.Text = res.Text;
				RenderUpdate(await Task.Run((Func<WindowsUpdateControlService.Snapshot>)WindowsUpdateControlService.Read));
				await RefreshConflictsAsync();
				success = res.Success;
			}
			catch (Exception ex2)
			{
				TxtTakeLog.Text = "Lỗi: " + ex2.Message;
				try
				{
					RenderUpdate(await Task.Run((Func<WindowsUpdateControlService.Snapshot>)WindowsUpdateControlService.Read));
				}
				catch
				{
				}
				await HeroEndAsync(success: false, "");
				SetUpdateBusy(busy: false);
				ShowFluentAlert(this, "CA05 nắm quyền Windows Update", "Không thể thực hiện", ex2.Message);
				SwUpdate.IsChecked = _updateSnapshot?.Blocked ?? false;
				return;
			}
			await HeroEndAsync(success, wantBlock ? "Đã khóa và xác minh trạng thái thật" : "Đã mở và xác minh trạng thái thật");
			SetUpdateBusy(busy: false);
			if (success)
			{
				Status("✓ CA05 đã nắm quyền và xác minh: " + mode);
			}
			else if (res.Stopped)
			{
				Status(L("Đã dừng, chưa ghi thay đổi nào.", "Stopped — nothing was changed."));
				ShowFluentAlert(this, (intent == WuOpenPlanner.Intent.UndoQa98) ? L("Hoàn tác CA05", "Undo CA05") : L("Sửa Windows Update", "Repair Windows Update"), L("Đã dừng, chưa ghi thay đổi nào", "Stopped — nothing was changed"), res.Text);
			}
			else if (res.Partial)
			{
				Status(L("Một phần: đã hoàn tác thay đổi của CA05, Windows Update vẫn bị bên khác chặn.", "Partial: CA05's changes were undone; Windows Update is still blocked by something else."));
				ShowFluentAlert(this, L("Mở Windows Update", "Open Windows Update"), L("Đã hoàn tác phần CA05 (một phần)", "CA05's part undone (partial)"), res.Text);
			}
			else
			{
				Status("CA05 chưa thể ép được trạng thái mong muốn: " + mode);
				ShowFluentAlert(this, "CA05 nắm quyền Windows Update", "Chưa ép được trạng thái mong muốn", res.Text + "\n\n" + TxtUpdateAudit.Text);
			}
			SwUpdate.IsChecked = _updateSnapshot?.Blocked ?? false;
		}
		void Progress(string line)
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				lines.AppendLine(line);
				TxtTakeLog.Text = lines.ToString().TrimEnd();
			}));
		}
	}

	private async Task RunFeatureVerificationAsync(bool runGpUpdate)
	{
		try
		{
			BtnVerifyFeature.IsEnabled = false;
			BtnGpUpdateFeature.IsEnabled = false;
			TxtFeatureVerifyTitle.Text = (runGpUpdate ? "Đang chạy gpupdate /force và kiểm tra bằng tiến trình reg.exe..." : "Đang chạy lệnh reg.exe kiểm tra độc lập trên hệ thống...");
			WindowsUpdateControlService.FeatureVerifyReport rep = await Task.Run(() => WindowsUpdateControlService.VerifyFeatureLockDeepAsync(runGpUpdate));
			_lastVerifyCommand = rep.CommandLine;
			RenderUpdate(await Task.Run((Func<WindowsUpdateControlService.Snapshot>)WindowsUpdateControlService.Read));
			bool flag = _updateSnapshot?.FeatureLocked ?? false;
			string name;
			if (flag)
			{
				name = (rep.IsRealLocked ? "OkBgBrush" : "WarnBgBrush");
			}
			else
			{
				name = "Surface2Brush";
			}
			string name2;
			if (flag)
			{
				name2 = (rep.IsRealLocked ? "OkBrush" : "WarnBrush");
			}
			else
			{
				name2 = "LineBrush";
			}
			string name3;
			if (flag)
			{
				name3 = (rep.IsRealLocked ? "OkBrush" : "WarnBrush");
			}
			else
			{
				name3 = "TextBrush";
			}
			PnlFeatureVerifyBanner.SetResourceReference(Border.BackgroundProperty, name);
			PnlFeatureVerifyBanner.SetResourceReference(Border.BorderBrushProperty, name2);
			TxtFeatureVerifyTitle.SetResourceReference(TextBlock.ForegroundProperty, name3);
			TxtFeatureVerifyTitle.Text = rep.SummaryTitle;
			TxtFeatureVerifySub.Text = rep.SummaryDetail;
			PnlFeatureVerifyChips.Children.Clear();
			foreach (var check in rep.Checks)
			{
				int kind = (flag ? (check.Passed ? 1 : 2) : 0);
				PnlFeatureVerifyChips.Children.Add(BuildStatusChip(check.Passed ? L(check.Title + ": ĐẠT", check.Title + ": PASS") : L(check.Title + ": CHƯA ĐẠT", check.Title + ": FAIL"), kind, check.Detail));
			}
			StringBuilder stringBuilder = new StringBuilder();
			foreach (var check2 in rep.Checks)
			{
				stringBuilder.AppendLine("• " + check2.Title + " => " + check2.Detail);
			}
			stringBuilder.AppendLine();
			stringBuilder.AppendLine(rep.RawRegOutput);
			TxtFeatureRegDetail.Text = stringBuilder.ToString().Trim();
			if (PageVersion != null && PageVersion.IsVisible)
			{
				Status(rep.SummaryTitle);
			}
		}
		catch (Exception ex)
		{
			TxtFeatureRegDetail.Text = L("Lỗi khi chạy kiểm tra reg.exe: " + ex.Message, "reg.exe check failed: " + ex.Message);
		}
		finally
		{
			SetUpdateBusy(_updateBusy);
		}
	}

	private async void VerifyFeatureLock_Click(object sender, RoutedEventArgs e)
	{
		await RunFeatureVerificationAsync(runGpUpdate: false);
	}

	private async void RefreshGpUpdate_Click(object sender, RoutedEventArgs e)
	{
		await RunFeatureVerificationAsync(runGpUpdate: true);
	}

	private void CopyVerifyCmd_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			System.Windows.Clipboard.SetText(_lastVerifyCommand);
			Status("Đã sao chép lệnh kiểm tra CMD vào Clipboard: " + _lastVerifyCommand);
		}
		catch
		{
		}
	}

	private bool IsUpdatePageVisible()
	{
		ScrollViewer pageUpdate = PageUpdate;
		if (pageUpdate == null || pageUpdate.Visibility != Visibility.Visible)
		{
			ScrollViewer pageVersion = PageVersion;
			if (pageVersion == null)
			{
				return false;
			}
			return pageVersion.Visibility == Visibility.Visible;
		}
		return true;
	}

	private async Task UpdateRefreshAsync(bool force = true)
	{
		if (_updateBusy || _liveReading || (!force && _updateSnapshot != null && (DateTime.UtcNow - _lastUpdateRead).TotalSeconds < 8.0))
		{
			return;
		}
		SetUpdateBusy(busy: true);
		int seq = _wuReadSeq;
		try
		{
			WindowsUpdateControlService.Snapshot state = await Task.Run((Func<WindowsUpdateControlService.Snapshot>)WindowsUpdateControlService.Read);
			if (seq == _wuReadSeq)
			{
				RenderUpdate(state);
				await RefreshConflictsAsync();
				if (IsUpdatePageVisible())
				{
					Status(L("Đã đọc chéo chính sách Registry, dịch vụ, tác vụ định kỳ và quét phần mềm chặn Windows Update khác.", "Cross-checked Registry policies, services, scheduled tasks and scanned for other Windows Update blockers."));
				}
			}
		}
		catch (Exception ex)
		{
			TxtUpdateAudit.Text = "Không thể đọc tình trạng: " + ex.Message;
			if (IsUpdatePageVisible())
			{
				Status("Không kiểm tra được trạng thái Windows Update.");
			}
		}
		finally
		{
			SetUpdateBusy(busy: false);
		}
	}

	private async void UpdateRefresh_Click(object sender, RoutedEventArgs e)
	{
		await UpdateRefreshAsync();
	}

	private async void ReapplyUpdate_Click(object sender, RoutedEventArgs e)
	{
		if (NewPcBlocks())
		{
			return;
		}
		bool allowStore = SwStore.IsChecked == true;
		await ExecuteUpdateAsync(() => Task.Run(() => WindowsUpdateControlService.BlockAsync(allowStore)), (WindowsUpdateControlService.Snapshot s) => (!allowStore) ? s.HardBlocked : s.StoreFriendlyBlocked, "Áp dụng lại chặn Windows Update", () => WindowsUpdateControlService.EnableGuardAsync());
	}

	private void UpdateOpenSettings_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			OpenSystem("ms-settings:windowsupdate");
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Windows Update", "Không thể mở cài đặt", ex.Message);
		}
	}

	private void ToggleVersionDetail_Click(object sender, RoutedEventArgs e)
	{
		bool flag = PnlFeatureRegBox.Visibility != Visibility.Visible;
		PnlFeatureRegBox.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (sender is System.Windows.Controls.Button button)
		{
			button.Content = (flag ? "Ẩn chi tiết kỹ thuật  ▴" : "Xem chi tiết kỹ thuật  ▾");
		}
	}

	private void ToggleDetail_Click(object sender, RoutedEventArgs e)
	{
		bool flag = PnlDetail.Visibility != Visibility.Visible;
		PnlDetail.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (sender is System.Windows.Controls.Button button)
		{
			button.Content = (flag ? "Chi tiết kỹ thuật  ▴" : "Chi tiết kỹ thuật  ▾");
		}
	}

	private static bool ConfirmText(Window window, string text, string title)
	{
		return ToolsFluentDialog.ShowConfirm(window, title, "Xác nhận thay đổi cấu hình hệ thống Windows", text);
	}

	private async Task<bool> ExecuteUpdateAsync(Func<Task<WindowsUpdateControlService.Snapshot>> operation, Func<WindowsUpdateControlService.Snapshot, bool> check, string label, Func<Task> afterSuccess = null)
	{
		if (!ElevationService.RequireAdmin())
		{
			Status("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return false;
		}
		if (_updateBusy)
		{
			return false;
		}
		SetUpdateBusy(busy: true);
		Status("Đang " + label.ToLowerInvariant() + "... (có thể mất vài giây)");
		try
		{
			RenderUpdate(await operation());
			WindowsUpdateControlService.Snapshot state = await Task.Run((Func<WindowsUpdateControlService.Snapshot>)WindowsUpdateControlService.Read);
			RenderUpdate(state);
			await RefreshConflictsAsync();
			bool success = check(state);
			if (success && afterSuccess != null)
			{
				try
				{
					await afterSuccess();
					RenderUpdate(await Task.Run((Func<WindowsUpdateControlService.Snapshot>)WindowsUpdateControlService.Read));
				}
				catch (Exception ex)
				{
					Status("Đã xong nhưng bước phụ lỗi: " + ex.Message);
				}
			}
			if (success)
			{
				Status("✓ ĐÃ XÁC MINH THÀNH CÔNG: " + label);
			}
			else
			{
				Status("CẦN KIỂM TRA THÊM: " + label);
				ShowFluentAlert(this, label, "Thao tác chưa hoàn tất hoặc bị chính sách tổ chức ghi đè", TxtUpdateAudit.Text + "\n\nBấm [Tự xử lý tối ưu] để CA05 giành quyền và áp lại, hoặc mở Windows Update Settings để đối chiếu.");
			}
			return success;
		}
		catch (Exception ex2)
		{
			ShowFluentAlert(this, "Windows Update — Lỗi thực thi", "Không thể " + label.ToLowerInvariant(), ex2.Message + "\n\nCA05 sẽ đọc lại trạng thái thực tế. Bạn có thể thử lại hoặc tắt công tắc để khôi phục.");
			try
			{
				RenderUpdate(await Task.Run((Func<WindowsUpdateControlService.Snapshot>)WindowsUpdateControlService.Read));
			}
			catch
			{
			}
			return false;
		}
		finally
		{
			SetUpdateBusy(busy: false);
		}
	}

	private async void UpdateToggle_Click(object sender, RoutedEventArgs e)
	{
		bool valueOrDefault = SwUpdate.IsChecked == true;
		if (_updateBusy || _updateSnapshot == null || NewPcBlocks())
		{
			SwUpdate.IsChecked = _updateSnapshot?.Blocked ?? false;
			return;
		}
		if (!valueOrDefault)
		{
			await DisableBlockAsync();
		}
		else
		{
			await EnableBlockAsync();
		}
		SwUpdate.IsChecked = _updateSnapshot?.Blocked ?? false;
	}

	private async Task EnableBlockAsync()
	{
		bool allowStore = SwStore.IsChecked == true;
		string text = (allowStore ? "CHẾ ĐỘ CHẶN CẬP NHẬT WINDOWS (GIỮ MICROSOFT STORE):\n\n• Khóa tự động tải & cài đặt bản cập nhật Windows (Group Policy + MDM + UsoSvc + WaaSMedic + 8 tác vụ nền).\n• Giữ Microsoft Store và Windows Defender hoạt động bình thường.\n\nRỦI RO: máy không nhận bản vá bảo mật Windows và driver tự động qua Windows Update cho tới khi bạn bật lại." : "CHẾ ĐỘ CHẶN CỨNG TOÀN DIỆN (CẢ MICROSOFT STORE):\n\n• Khóa toàn bộ chính sách + 6 dịch vụ + 8 tác vụ nền.\n• Cả Windows Update lẫn Microsoft Store đều dừng cập nhật.\n\nNếu bạn vẫn cần tải ứng dụng trên Store, hãy hủy và bật tùy chọn “Vẫn cho phép Microsoft Store”.");
		text += "\n\nCA05 tự động sao lưu cấu hình gốc và bật Guard giữ chặn mỗi 30 phút. Khi cần chỉ việc tắt công tắc để khôi phục nguyên trạng.";
		if (!ConfirmText(this, text, "Chặn Windows Update"))
		{
			return;
		}
		await ExecuteUpdateAsync(() => Task.Run(() => WindowsUpdateControlService.BlockAsync(allowStore)), (WindowsUpdateControlService.Snapshot s) => (!allowStore) ? s.HardBlocked : s.StoreFriendlyBlocked, "Chặn Windows Update", () => WindowsUpdateControlService.EnableGuardAsync());
	}

	private async Task DisableBlockAsync()
	{
		if (!(_updateSnapshot?.HardBackup ?? false) && !ConfirmText(this, "CẤU HÌNH CHẶN HIỆN TẠI KHÔNG PHẢI DO CA05 TẠO.\n\nBạn có muốn chủ động gỡ bỏ chính sách chặn và kích hoạt lại các dịch vụ/tác vụ Windows Update?\n\nCA05 sẽ lưu bản sao dự phòng trong Registry trước khi thực hiện.", "Khôi phục Windows Update"))
		{
			return;
		}
		await ExecuteUpdateAsync(() => Task.Run(async () =>
		{
			try
			{
				await WindowsUpdateControlService.DisableGuardAsync();
			}
			catch
			{
			}
			return await WindowsUpdateControlService.UnblockHardAsync();
		}), (WindowsUpdateControlService.Snapshot s) => !s.HardBackup && !s.Blocked && !s.AutoPolicyOff && !s.ServiceDisabled, "Bật lại Windows Update");
	}

	private async void StoreOption_Click(object sender, RoutedEventArgs e)
	{
		bool valueOrDefault = SwStore.IsChecked == true;
		WindowsUpdateControlService.Snapshot updateSnapshot = _updateSnapshot;
		UpdateStoreNow();
		if (updateSnapshot == null || !updateSnapshot.Blocked)
		{
			Status(valueOrDefault ? "Khi bạn bấm KHÓA, Microsoft Store vẫn tải được." : "Khi bạn bấm KHÓA, Microsoft Store cũng bị chặn.");
		}
		else if (_updateBusy || _heroBusy || !updateSnapshot.IsAdmin)
		{
			SwStore.IsChecked = updateSnapshot.StoreFriendlyBlocked;
			UpdateStoreNow();
		}
		else if (valueOrDefault || ConfirmText(this, "Chuyển sang khóa cứng cả Microsoft Store?\n\nMicrosoft Store và cập nhật ứng dụng sẽ bị khóa cho tới khi bạn bật lại tùy chọn này.", "Khóa cả Microsoft Store"))
		{
			await RunTakeControlAsync(wantBlock: true, valueOrDefault, confirm: false);
		}
		else
		{
			SwStore.IsChecked = true;
			UpdateStoreNow();
		}
	}

	private async void HeroVersion_ActionClick(object sender, RoutedEventArgs e)
	{
		if (!_updateBusy && _updateSnapshot != null)
		{
			if (!_updateSnapshot.FeatureLocked)
			{
				await LockFeatureConfirmed();
			}
			else
			{
				await UnlockFeatureConfirmed();
			}
			SwFeature.IsChecked = _updateSnapshot?.FeatureLocked ?? false;
			await RunFeatureVerificationAsync(runGpUpdate: false);
		}
	}

	private async void FeatureToggle_Click(object sender, RoutedEventArgs e)
	{
		bool valueOrDefault = SwFeature.IsChecked == true;
		if (_updateBusy || _updateSnapshot == null)
		{
			SwFeature.IsChecked = _updateSnapshot?.FeatureLocked ?? false;
			return;
		}
		if (!valueOrDefault)
		{
			await UnlockFeatureConfirmed();
		}
		else
		{
			await LockFeatureConfirmed();
		}
		SwFeature.IsChecked = _updateSnapshot?.FeatureLocked ?? false;
		await RunFeatureVerificationAsync(runGpUpdate: false);
	}

	private async void LockCurrentVer_Click(object sender, RoutedEventArgs e)
	{
		if (!_updateBusy && _updateSnapshot != null)
		{
			await LockFeatureConfirmed();
			SwFeature.IsChecked = _updateSnapshot?.FeatureLocked ?? false;
			await RunFeatureVerificationAsync(runGpUpdate: false);
		}
	}

	private void RenderFeaturePresets(WindowsUpdateControlService.Snapshot state)
	{
		if (PnlFeaturePresets == null || state == null)
		{
			return;
		}
		IReadOnlyList<string> readOnlyList = WindowsUpdatePolicy.FeatureLockPresets(state.Product, state.DisplayVersion);
		string text = string.Join("|", readOnlyList);
		if (text == _featurePresetKey)
		{
			return;
		}
		_featurePresetKey = text;
		foreach (System.Windows.Controls.Button item in (from b in PnlFeaturePresets.Children.OfType<System.Windows.Controls.Button>()
			where b.Tag is string
			select b).ToList())
		{
			PnlFeaturePresets.Children.Remove(item);
		}
		int num = PnlFeaturePresets.Children.IndexOf(BtnFeatureUnlock);
		foreach (string item2 in readOnlyList)
		{
			bool flag = string.Equals(item2, state.DisplayVersion, StringComparison.OrdinalIgnoreCase);
			System.Windows.Controls.Button button = new System.Windows.Controls.Button
			{
				Content = "Chốt " + item2,
				Tag = item2,
				MinHeight = 34.0,
				Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
				ToolTip = (flag ? ("Giữ nguyên " + item2 + " (bản đang chạy) — chặn mọi bản lớn mới hơn.") : $"Cho phép nâng tối đa tới {item2}, chặn mọi bản lớn sau {item2}.")
			};
			button.SetResourceReference(FrameworkElement.StyleProperty, "BtnSoft");
			button.Click += LockPresetVer_Click;
			PnlFeaturePresets.Children.Insert(num++, button);
		}
	}

	private async void LockPresetVer_Click(object sender, RoutedEventArgs e)
	{
		if (_updateBusy || _updateSnapshot == null)
		{
			return;
		}
		string target = (sender as FrameworkElement)?.Tag as string;
		if (string.IsNullOrWhiteSpace(target))
		{
			return;
		}
		_ = _updateSnapshot;
		await ExecuteUpdateAsync(() => Task.Run(() => WindowsUpdateControlService.LockFeatureVersionWithTarget(target)), (WindowsUpdateControlService.Snapshot t) => t.FeatureLocked && string.Equals(t.FeatureTarget, target, StringComparison.OrdinalIgnoreCase), "Khóa phiên bản " + target);
		SwFeature.IsChecked = _updateSnapshot?.FeatureLocked ?? false;
		await RunFeatureVerificationAsync(runGpUpdate: false);
	}

	private async void UnlockFeatureBtn_Click(object sender, RoutedEventArgs e)
	{
		if (!_updateBusy && _updateSnapshot != null)
		{
			await UnlockFeatureConfirmed();
			SwFeature.IsChecked = _updateSnapshot?.FeatureLocked ?? false;
			await RunFeatureVerificationAsync(runGpUpdate: false);
		}
	}

	private async Task LockFeatureConfirmed()
	{
		WindowsUpdateControlService.Snapshot updateSnapshot = _updateSnapshot;
		if (updateSnapshot != null)
		{
			await ExecuteUpdateAsync(() => Task.Run((Func<WindowsUpdateControlService.Snapshot>)WindowsUpdateControlService.LockFeatureVersion), (WindowsUpdateControlService.Snapshot t) => t.FeatureLocked && t.FeatureProduct == t.Product && t.FeatureTarget == t.DisplayVersion, "Khóa phiên bản Windows (" + updateSnapshot.DisplayVersion + ")");
		}
	}

	private async Task UnlockFeatureConfirmed()
	{
		await ExecuteUpdateAsync(() => Task.Run((Func<WindowsUpdateControlService.Snapshot>)WindowsUpdateControlService.UnlockFeatureVersion), (WindowsUpdateControlService.Snapshot s) => !s.FeatureBackup && !s.FeatureLocked, "Mở khóa nâng cấp Windows");
	}

	private void InitUpdateHero()
	{
		HeroUpdate.Kind = HeroKind.Idle;
		HeroUpdate.Percent = 100.0;
		SetHeroKind("reading");
		SetRingFull();
		_liveTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(8L)
		};
		_liveTimer.Tick += async (object? s, EventArgs e) =>
		{
			await LiveTickAsync(force: false);
		};
		_liveTimer.Start();
		Activated += async (object? s, EventArgs e) =>
		{
			await LiveTickAsync(force: true);
		};
		Closed += (object? s, EventArgs e) =>
		{
			try
			{
				_liveTimer.Stop();
			}
			catch
			{
			}
		};
	}

	private void SetHeroKind(string kind)
	{
		if (!(_heroKind == kind))
		{
			_heroKind = kind;
			if (HeroUpdate != null)
			{
				HeroUpdate.Kind = HeroBanner.ParseKind(kind);
			}
		}
	}

	private void SetRingFull()
	{
		ApplyRing(100.0);
	}

	private void ApplyRing(double pct)
	{
		if (HeroUpdate != null)
		{
			HeroUpdate.Percent = Math.Max(0.0, Math.Min(100.0, pct));
		}
	}

	private void HeroBegin(string title, string stage)
	{
		_heroBusy = true;
		HeroUpdate.BeginBusy(title, stage);
		HeroUpdate.Subtitle = "CA05 đang thao tác thật trên Windows. Vui lòng chưa đóng cửa sổ này.";
	}

	private void HeroStage(int pct, string text)
	{
		if (!Dispatcher.CheckAccess())
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				HeroStage(pct, text);
			}));
		}
		else if (_heroBusy)
		{
			HeroUpdate.UpdateStage(pct, text);
		}
	}

	private async Task HeroEndAsync(bool success, string doneText)
	{
		await HeroUpdate.EndBusyAsync(success, doneText);
		_heroBusy = false;
		_heroKind = "";
		if (_updateSnapshot != null)
		{
			RenderAdvice(_updateSnapshot);
		}
	}

	private void ApplyHero(WindowsUpdateControlService.Snapshot s, List<string> layers)
	{
		if (!_heroBusy)
		{
			bool isAdmin = s.IsAdmin;
			bool blocked = s.Blocked;
			bool flag = _masterLocked && !blocked;
			string text;
			if (isAdmin)
			{
				if (blocked)
				{
					text = "locked";
				}
				else
				{
					text = (flag ? "partial" : "open");
				}
			}
			else
			{
				text = "noadmin";
			}
			SetHeroKind(text);
			SetRingFull();
			bool flag2 = text == "partial";
			string text2 = ((layers != null && layers.Count > 0) ? string.Join(", ", layers) : "");
			switch (text)
			{
			case "noadmin":
				HeroUpdate.ApplyState(HeroKind.Error, "Cần quyền Administrator", "Hãy đóng CA05 và mở lại bằng Chạy với quyền Administrator để khóa/mở Windows Update.", "CẦN QUYỀN ADMINISTRATOR", GeoShieldOff, "Chưa có quyền Admin", showSecondary: false, actionEnabled: false);
				break;
			case "locked":
				HeroUpdate.ApplyState(HeroKind.Locked, "Windows Update đã bị KHÓA", (s.StoreFriendlyBlocked ? "Windows không tự cập nhật. Microsoft Store vẫn tải được." : "Khóa toàn bộ: cả Windows lẫn Microsoft Store đều không cập nhật.") + (s.GuardEnabled ? " Guard đang giữ khóa (kiểm tra định kỳ)." : " Chưa có Guard giữ khóa — bấm MỞ rồi KHÓA lại để tạo.") + ((text2.Length > 0) ? ("\nĐang khóa: " + text2 + ".") : ""), "MỞ WINDOWS UPDATE", GeoUnlock, "Trạng thái thật: ĐANG KHÓA");
				break;
			case "partial":
				HeroUpdate.ApplyState(HeroKind.Partial, "Khóa dở dang", "Còn sót dấu vết khóa" + ((text2.Length > 0) ? (" (" + text2 + ")") : "") + " nhưng chưa khóa đủ. Bấm MỞ để gỡ sạch, hoặc bấm KHÓA để khóa đủ ngay.", "MỞ WINDOWS UPDATE", GeoUnlock, "Trạng thái thật: DỞ DANG", showSecondary: true);
				HeroUpdate.SecondaryActionText = "KHÓA WINDOWS UPDATE";
				HeroUpdate.SecondaryActionEnabled = !_updateBusy;
				break;
			default:
				HeroUpdate.ApplyState(HeroKind.Open, "Windows Update đang MỞ", "Windows đang tự tải và cài bản cập nhật bình thường. Bấm nút để KHÓA — CA05 tự sao lưu, tự xác minh và tự giữ khóa.", "KHÓA WINDOWS UPDATE", GeoLock, "Trạng thái thật: ĐANG MỞ");
				break;
			}
			if (isAdmin && s.RebootPending)
			{
				HeroBanner heroUpdate = HeroUpdate;
				heroUpdate.Subtitle = heroUpdate.Subtitle + "\n" + L("⟳ Có bản cập nhật đã cài, đang chờ khởi động lại máy.", "⟳ An installed update is waiting for a restart.");
			}
			if (!flag2)
			{
				HeroUpdate.ShowSecondaryAction = false;
			}
			UpdateStoreNow();
		}
	}

	private void UpdateStoreNow()
	{
		WindowsUpdateControlService.Snapshot updateSnapshot = _updateSnapshot;
		bool valueOrDefault = SwStore.IsChecked == true;
		if (updateSnapshot != null && updateSnapshot.Blocked)
		{
			TxtStoreNow.Text = (updateSnapshot.StoreFriendlyBlocked ? "● Hiện tại: Microsoft Store tải & cập nhật được." : "● Hiện tại: Microsoft Store đang bị chặn (khóa cứng).");
			TxtStoreNow.SetResourceReference(TextBlock.ForegroundProperty, updateSnapshot.StoreFriendlyBlocked ? "OkBrush" : "WarnBrush");
		}
		else
		{
			TxtStoreNow.Text = (valueOrDefault ? "Khi bạn bấm KHÓA: Microsoft Store vẫn hoạt động." : "Khi bạn bấm KHÓA: Microsoft Store cũng bị chặn.");
			TxtStoreNow.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
		}
	}

	private void TouchLive(bool changed)
	{
		string liveText = (changed ? "VỪA THAY ĐỔI · " : "TRỰC TIẾP · kiểm tra lúc ") + DateTime.Now.ToString("HH:mm:ss");
		if (HeroUpdate != null)
		{
			HeroUpdate.LiveText = liveText;
		}
		if (HeroVersion != null)
		{
			HeroVersion.LiveText = liveText;
		}
	}

	private static string StateSig(WindowsUpdateControlService.Snapshot s, int foreignBlocking)
	{
		_003C_003Ey__InlineArray19<object> buffer = default;
		buffer[0] = s.IsAdmin;
		buffer[1] = s.State;
		buffer[2] = s.HardBlocked;
		buffer[3] = s.StoreFriendlyBlocked;
		buffer[4] = s.AutoPolicyOff;
		buffer[5] = s.DisableOsUpgrade;
		buffer[6] = s.DoNotConnect;
		buffer[7] = s.StoreBlocked;
		buffer[8] = s.ServiceDisabled;
		buffer[9] = s.UsoDisabled;
		buffer[10] = s.MedicDisabled;
		buffer[11] = s.SoftPaused;
		buffer[12] = s.TasksDisabled;
		buffer[13] = s.GuardEnabled;
		buffer[14] = s.HardBackup;
		buffer[15] = s.ServiceState;
		buffer[16] = s.UsoState;
		buffer[17] = s.RebootPending;
		buffer[18] = foreignBlocking;
		return string.Join("|", (ReadOnlySpan<object?>)buffer);
	}

	private async Task LiveTickAsync(bool force)
	{
		if (_liveReading || _updateBusy || _heroBusy || PageUpdate == null || PageUpdate.Visibility != Visibility.Visible || !IsVisible || WindowState == WindowState.Minimized || (!force && !IsActive))
		{
			return;
		}
		_liveReading = true;
		int seq = ++_wuReadSeq;
		try
		{
			WindowsUpdateControlService.Snapshot snapshot = await Task.Run((Func<WindowsUpdateControlService.Snapshot>)WindowsUpdateControlService.Read);
			if (!_updateBusy && !_heroBusy && seq == _wuReadSeq)
			{
				string text = StateSig(snapshot, _conflicts?.BlockingCount ?? 0);
				bool flag = _lastSig != null && text != _lastSig;
				if (text != _lastSig)
				{
					RenderUpdate(snapshot);
				}
				else
				{
					_lastUpdateRead = DateTime.UtcNow;
				}
				TouchLive(flag);
				if (flag)
				{
					Status("Windows Update vừa đổi trạng thái (bên ngoài nút này) — CA05 đã cập nhật lại nút theo trạng thái thật.");
				}
				if ((DateTime.UtcNow - _lastConflictScan).TotalSeconds > 60.0)
				{
					_lastConflictScan = DateTime.UtcNow;
					await RefreshConflictsAsync();
				}
			}
		}
		catch
		{
		}
		finally
		{
			_liveReading = false;
		}
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern int SHEmptyRecycleBinW(nint hwnd, string pszRootPath, uint dwFlags);

	public ToolsWindow()
		: this(null)
	{
	}

	public ToolsWindow(string initialTag)
	{
		ToolsWindow toolsWindow = this;
		InitializeComponent();
		TxtSpeakerTitle.Text = L("4. Loa Stereo", "4. Stereo Speakers");
		try
		{
			string text = AppTelemetryService.AppVersion();
			Title = "CA05 Tools v" + text + " — Kiểm tra thiết bị & Quản trị hệ thống";
			if (RunToolsVer != null)
			{
				RunToolsVer.Text = "CA05 Tools v" + text;
			}
			if (RunToolsAdmin != null)
			{
				RunToolsAdmin.Text = (ElevationService.IsElevated ? "  ·  Đang chạy Administrator" : "  ·  Chưa có quyền Administrator");
			}
			SetAdminBadge(ElevationService.IsElevated);
		}
		catch
		{
		}
		PreviewMouseWheel += ForwardWheelToOuterScroll;
		AddStartupExtraButton();
		WireNewPcShortcuts();
		Action langApply = () =>
		{
			toolsWindow.Dispatcher.Invoke(() =>
			{
				try
				{
					ToolsI18n.Apply(toolsWindow, LanguageManager.IsEnglish);
				}
				catch
				{
				}
				try
				{
					toolsWindow.ApplyFirewallLanguage();
				}
				catch
				{
				}
				try
				{
					toolsWindow.UpdateFwStatusUi();
				}
				catch
				{
				}
				try
				{
					toolsWindow.ApplyFwFilter();
				}
				catch
				{
				}
				try
				{
					toolsWindow.LstBlockedDrivers?.Items.Refresh();
				}
				catch
				{
				}
				try
				{
					toolsWindow.LstStartupApps?.Items.Refresh();
				}
				catch
				{
				}
				try
				{
					toolsWindow.LstBloatware?.Items.Refresh();
				}
				catch
				{
				}
				try
				{
					toolsWindow.LstAppRestore?.Items.Refresh();
				}
				catch
				{
				}
				try
				{
					toolsWindow.LstDuplicateGroups?.Items.Refresh();
				}
				catch
				{
				}
				try
				{
					toolsWindow.LstStaleFiles?.Items.Refresh();
				}
				catch
				{
				}
				try
				{
					toolsWindow._sniffer?.InvalidateVisual();
				}
				catch
				{
				}
			});
		};
		LanguageManager.LanguageChanged += langApply;
		Loaded += (object s, RoutedEventArgs e) =>
		{
			try
			{
				if (LanguageManager.IsEnglish)
				{
					ToolsI18n.Apply(toolsWindow, english: true);
				}
			}
			catch
			{
			}
		};
		_i18nTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(600L)
		};
		_i18nTimer.Tick += (object? s, EventArgs e) =>
		{
			try
			{
				if (LanguageManager.IsEnglish && toolsWindow.IsVisible && toolsWindow.WindowState != WindowState.Minimized)
				{
					ToolsI18n.ApplyVisible(toolsWindow, english: true);
				}
			}
			catch
			{
			}
		};
		_i18nTimer.Start();
		Closed += (object? s, EventArgs e) =>
		{
			try
			{
				LanguageManager.LanguageChanged -= langApply;
				toolsWindow._i18nTimer?.Stop();
				toolsWindow._i18nTimer = null;
			}
			catch
			{
			}
		};
		SizeChanged += (object s, SizeChangedEventArgs e) =>
		{
			if (toolsWindow.PnlAdminInfo != null)
			{
				bool flag = toolsWindow.ActualHeight > 0.0 && toolsWindow.ActualHeight < 600.0;
				toolsWindow.PnlAdminInfo.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
			}
		};
		InitUpdateHero();
		InitInlineSaverCombos();
		try
		{
			if (HeroSaver != null)
			{
				HeroSaver.ActionIcon = HeroBanner.GeoBattery;
			}
		}
		catch
		{
		}
		Ui.FitToWorkArea(this);
		DialogSizing.ClampMaxSize(this);
		PnlSnifferHost.Child = _sniffer;
		string text2 = null;
		try
		{
			text2 = AppSettings.ToolsLastPage;
		}
		catch
		{
		}
		string[] array = new string[18]
		{
			"Device", "Disk", "Clean", "Update", "Version", "DriverBlock", "Startup", "Bloatware", "Firewall", "NetMon",
			"Saver", "Tray", "Lunar", "Repair", "Printer", "BitLocker", "Defender", "Tweaks"
		};
		if (string.IsNullOrWhiteSpace(initialTag) && !string.IsNullOrWhiteSpace(text2) && array.Contains(text2))
		{
			SelectTabByTag(text2);
		}
		else
		{
			NavDevice.IsChecked = true;
		}
		string text3 = Path.GetPathRoot(Environment.SystemDirectory);
		if (string.IsNullOrEmpty(text3) || !Directory.Exists(text3))
		{
			text3 = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		}
		TxtDiskFolder.Text = text3;
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		if (TxtDupFolderPath != null)
		{
			TxtDupFolderPath.Text = folderPath;
		}
		if (TxtStaleFolderPath != null)
		{
			TxtStaleFolderPath.Text = folderPath;
		}
		WireSpaceSniffer();
		BuildDriveSelectorBar();
		InitLicenseLocks();
		InitActivityAndStickyHeroes();
		LoadTempScanPrefs();
		PrefBind.ComboIndex(CmbDupMinSize, "clean.dup_min_size");
		PrefBind.ComboIndex(CmbStaleMinSize, "clean.stale_min_size");
		PrefBind.ComboIndex(CmbStaleAge, "clean.stale_age");
		PrefBind.ComboIndex(CmbDeviceCategory, "tools.device_category");
		PrefBind.ComboIndex(CmbStartupFilter, "tools.startup_filter");
		PrefBind.ComboIndex(CmbBloatwareCategory, "bloat.category");
		PrefBind.Check(ChkBloatAllStore, "bloat.all_store");
		PrefBind.Check(ChkNetPrnSetDefault, "printer.set_default");
		PrefBind.Check(ChkNetPrnTestPage, "printer.test_page");
		Closed += (object? s, EventArgs e) =>
		{
			toolsWindow._bitlockerTimer?.Stop();
			toolsWindow._bitlockerTimer = null;
			CancellationTokenSource[] array2 = new CancellationTokenSource[4] { toolsWindow._diskCts, toolsWindow._zaloCts, toolsWindow._tempCts, toolsWindow._dupCts };
			foreach (CancellationTokenSource cancellationTokenSource in array2)
			{
				try
				{
					cancellationTokenSource?.Cancel();
				}
				catch
				{
				}
			}
			toolsWindow.StopSpeakerClip();
			toolsWindow._soundPlayer?.Dispose();
			toolsWindow._soundMemory?.Dispose();
		};
		Loaded += async (object s, RoutedEventArgs e) =>
		{
			if (!string.IsNullOrWhiteSpace(initialTag))
			{
				toolsWindow.SelectTabByTag(initialTag);
			}
			toolsWindow.LoadDeviceSummaryAsync();
			if (toolsWindow.IsUpdatePageVisible())
			{
				await toolsWindow.UpdateRefreshAsync(force: false);
			}
		};
	}

	public void SelectTabByTag(string tag)
	{
		if (string.IsNullOrWhiteSpace(tag))
		{
			return;
		}
		System.Windows.Controls.RadioButton[] array = new System.Windows.Controls.RadioButton[18]
		{
			NavDevice, NavDisk, NavClean, NavUpdate, NavVersion, NavDriverBlock, NavStartup, NavBloatware, NavFirewall, NavNetMon,
			NavSaver, NavTray, NavLunar, NavRepair, NavPrinter, NavBitLocker, NavDefender, NavTweaks
		};
		foreach (System.Windows.Controls.RadioButton radioButton in array)
		{
			if (radioButton != null && string.Equals(radioButton.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
			{
				radioButton.IsChecked = true;
				break;
			}
		}
	}

	private static ToolsSearchCore.ToolsSearchGroup ChipToGroup(string chip)
	{
		return chip switch
		{
			"Dọn dẹp" => ToolsSearchCore.ToolsSearchGroup.Cleanup, 
			"Bảo mật" => ToolsSearchCore.ToolsSearchGroup.Security, 
			"Hệ thống" => ToolsSearchCore.ToolsSearchGroup.System, 
			"Sửa lỗi" => ToolsSearchCore.ToolsSearchGroup.Repair, 
			_ => ToolsSearchCore.ToolsSearchGroup.All, 
		};
	}

	internal static string PageIconKey(string pageTag, string action = null)
	{
		return pageTag switch
		{
			"Device" => "pc", 
			"Disk" => "disk", 
			"Clean" => "trash", 
			"Update" => "os", 
			"Version" => "sec", 
			"DriverBlock" => "driver", 
			"Startup" => "startup", 
			"Bloatware" => "bloatware", 
			"Firewall" => "sec", 
			"NetMon" => "sec", 
			"Saver" => "bat", 
			"Tray" => "dash", 
			"Lunar" => "calendar", 
			"Printer" => "printer", 
			"BitLocker" => "sec", 
			"Defender" => "sec", 
			"Repair" => "repair", 
			_ => "tools", 
		};
	}

	internal static SpotlightItem ToSpotlightItem(ToolsSearchCore.SearchEntry entry, Action<ToolsSearchCore.SearchEntry> open)
	{
		string text = ToolsSearchCore.PageLabel(entry.PageTag);
		bool flag = string.IsNullOrEmpty(entry.ScrollTarget) && entry.Action == null && string.Equals(entry.Title, text, StringComparison.Ordinal);
		return new SpotlightItem
		{
			Title = entry.Title,
			Subtitle = (flag ? ("Mở trang · " + ToolsSearchCore.GroupLabel(entry.Group)) : (text + " · " + ToolsSearchCore.GroupLabel(entry.Group))),
			IconKey = PageIconKey(entry.PageTag, entry.Action),
			Badge = (flag ? "Trang" : ""),
			Open = () =>
			{
				open(entry);
			}
		};
	}

	internal static List<SpotlightItem> SpotlightSuggestions(string chip, Action<ToolsSearchCore.SearchEntry> open)
	{
		ToolsSearchCore.ToolsSearchGroup g = ChipToGroup(chip);
		List<SpotlightItem> list = new List<SpotlightItem>();
		string[] spotlightSuggestTitles = SpotlightSuggestTitles;
		foreach (string t in spotlightSuggestTitles)
		{
			ToolsSearchCore.SearchEntry searchEntry = ToolsSearchCore.AllEntries.FirstOrDefault((ToolsSearchCore.SearchEntry x) => x.Title == t);
			if (searchEntry != null && (g == ToolsSearchCore.ToolsSearchGroup.All || searchEntry.Group == g))
			{
				list.Add(ToSpotlightItem(searchEntry, open));
			}
		}
		if (list.Count == 0)
		{
			foreach (ToolsSearchCore.SearchEntry item in ToolsSearchCore.AllEntries.Where((ToolsSearchCore.SearchEntry x) => g == ToolsSearchCore.ToolsSearchGroup.All || x.Group == g).Take(8))
			{
				list.Add(ToSpotlightItem(item, open));
			}
		}
		return list;
	}

	private static Func<FeatureEntry, bool> FeatureFilter(string chip)
	{
		ToolsSearchCore.ToolsSearchGroup g = ChipToGroup(chip);
		if (g == ToolsSearchCore.ToolsSearchGroup.All)
		{
			return null;
		}
		return (FeatureEntry e) => e.Group == g;
	}

	private void OpenToolsSpotlight(string initial = "")
	{
		Action<ToolsSearchCore.SearchEntry> open = (ToolsSearchCore.SearchEntry entry) =>
		{
			OpenSearchResult(new ToolsSearchCore.SearchResult
			{
				Entry = entry
			});
		};
		SpotlightOptions opts = null;
		opts = new SpotlightOptions
		{
			Placeholder = L("Tìm công cụ, tinh chỉnh, trang hoặc chữ trên các trang… (vd: máy in, dns, pin, quảng cáo)", "Search tools, tweaks, pages or any text on the pages… (e.g. printer, dns, battery, ads)"),
			Chips = SpotlightChips,
			Search = (string q, string chip) => ToolsSpotlightSearch(q, chip, open, () =>
			{
				opts?.RequestRefresh?.Invoke();
			}),
			Suggestions = (string chip) => SpotlightSuggestions(chip, open),
			DidYouMean = (string q) => ToolsSearchCore.Suggest(q, 4),
			AiSource = "app.features"
		};
		SpotlightSearch.Show(this, opts, initial);
	}

	private void ToolsSpotlight_Click(object sender, RoutedEventArgs e)
	{
		OpenToolsSpotlight();
	}

	[DllImport("user32.dll")]
	private static extern bool IsWindowEnabled(nint hWnd);

	[DllImport("user32.dll")]
	private static extern bool EnableWindow(nint hWnd, bool bEnable);

	public static ToolsWindow ShowSingle(Window owner, string tag = null)
	{
		ToolsWindow w = _current;
		if (w != null && w.IsLoaded)
		{
			if (!string.IsNullOrWhiteSpace(tag))
			{
				w.SelectTabByTag(tag);
			}
			if (w.WindowState == WindowState.Minimized)
			{
				w.WindowState = WindowState.Normal;
			}
			nint handle = new WindowInteropHelper(w).Handle;
			bool flag = w.OwnedWindows.Cast<Window>().Any((Window o) => o.IsVisible);
			if (handle != IntPtr.Zero && !flag && !IsWindowEnabled(handle))
			{
				EnableWindow(handle, bEnable: true);
			}
			w.Activate();
			return w;
		}
		w = new ToolsWindow(tag);
		try
		{
			if (owner != null && owner.IsLoaded)
			{
				w.Owner = owner;
			}
		}
		catch
		{
		}
		w.Closed += (object? s, EventArgs e) =>
		{
			if (_current == s)
			{
				_current = null;
			}
		};
		w.Closing += (object? s, CancelEventArgs e) =>
		{
			if (!e.Cancel)
			{
				Window owner2 = w.Owner;
				if (owner2 != null && owner2.IsVisible && owner2.WindowState != WindowState.Minimized)
				{
					owner2.Activate();
				}
			}
		};
		_current = w;
		w.Show();
		return w;
	}

	public static void ShowForEntry(Window owner, ToolsSearchCore.SearchEntry entry)
	{
		bool flag = _current != null && _current.IsLoaded;
		ToolsWindow w = ShowSingle(owner, entry?.PageTag);
		if (entry == null)
		{
			return;
		}
		Action go = () =>
		{
			w.OpenSearchResult(new ToolsSearchCore.SearchResult
			{
				Entry = entry
			});
		};
		if (flag)
		{
			w.Dispatcher.BeginInvoke(go, DispatcherPriority.Loaded);
			return;
		}
		w.Loaded += (object s, RoutedEventArgs e) =>
		{
			w.Dispatcher.BeginInvoke(go, DispatcherPriority.Loaded);
		};
	}

	private void OpenSearchResult(ToolsSearchCore.SearchResult result)
	{
		if (result == null || result.Entry == null)
		{
			return;
		}
		ToolsSearchCore.SearchEntry entry = result.Entry;
		try
		{
			SelectTabByTag(entry.PageTag);
			if (entry.PageTag == "Clean" && entry.SubTab == "Dup" && TabDupFiles != null)
			{
				TabDupFiles.IsChecked = true;
			}
			else if (entry.PageTag == "Clean" && entry.SubTab == "Stale" && TabStaleFiles != null)
			{
				TabStaleFiles.IsChecked = true;
			}
			else if (entry.PageTag == "Bloatware" && entry.SubTab == "Restore" && TabBloatRestore != null)
			{
				TabBloatRestore.IsChecked = true;
			}
			else if (entry.PageTag == "Bloatware" && entry.SubTab == "History" && TabBloatHistory != null)
			{
				TabBloatHistory.IsChecked = true;
			}
			if (string.IsNullOrWhiteSpace(entry.ScrollTarget))
			{
				return;
			}
			string target = entry.ScrollTarget;
			Dispatcher.BeginInvoke((Action)(() =>
			{
				try
				{
					(FindName(target) as FrameworkElement)?.BringIntoView();
				}
				catch
				{
				}
			}), DispatcherPriority.Loaded);
		}
		catch (Exception ex)
		{
			Status("Lỗi mở kết quả tìm kiếm: " + ex.Message);
		}
	}

	private void Status(string msg)
	{
		string text = msg ?? "";
		msg = LanguageManager.Translate(text);
		TxtToolStatus.Text = Regex.Replace(msg.Trim(), "\\s*[\\r\\n]+\\s*", " · ");
		TxtToolStatus.ToolTip = (string.IsNullOrWhiteSpace(msg) ? null : msg);
		RememberLastAction(msg, text);
	}

	private void ForwardWheelToOuterScroll(object sender, MouseWheelEventArgs e)
	{
		if (e.Handled || e.Delta == 0 || (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0)
		{
			return;
		}
		bool flag = e.Delta > 0;
		ScrollViewer scrollViewer = null;
		for (DependencyObject dependencyObject = e.OriginalSource as DependencyObject; dependencyObject != null; dependencyObject = ((dependencyObject is Visual || dependencyObject is Visual3D) ? VisualTreeHelper.GetParent(dependencyObject) : LogicalTreeHelper.GetParent(dependencyObject)))
		{
			if (dependencyObject is System.Windows.Controls.ComboBox { IsDropDownOpen: not false })
			{
				return;
			}
			if (dependencyObject is ScrollViewer { VerticalScrollBarVisibility: not ScrollBarVisibility.Disabled, ScrollableHeight: >0.5 } scrollViewer2 && (flag ? (scrollViewer2.VerticalOffset > 0.01) : (scrollViewer2.VerticalOffset < scrollViewer2.ScrollableHeight - 0.01)))
			{
				scrollViewer = scrollViewer2;
				break;
			}
		}
		if (scrollViewer != null)
		{
			ScrollPageByWheel(scrollViewer, e.Delta);
			e.Handled = true;
		}
	}

	internal static void ScrollPageByWheel(ScrollViewer sv, int delta)
	{
		if (sv == null || delta == 0)
		{
			return;
		}
		int num = SystemParameters.WheelScrollLines;
		double num2 = Math.Max(1.0, (double)Math.Abs(delta) / 120.0);
		if (num < 0)
		{
			for (int i = 0; i < (int)Math.Round(num2); i++)
			{
				if (delta > 0)
				{
					sv.PageUp();
				}
				else
				{
					sv.PageDown();
				}
			}
			return;
		}
		if (num == 0)
		{
			num = 3;
		}
		if (sv.CanContentScroll)
		{
			int num3 = (int)Math.Round(num2 * (double)num);
			for (int j = 0; j < num3; j++)
			{
				if (delta > 0)
				{
					sv.LineUp();
				}
				else
				{
					sv.LineDown();
				}
			}
		}
		else
		{
			double num4 = num2 * (double)num * 16.0;
			double val = sv.VerticalOffset + ((delta > 0) ? (0.0 - num4) : num4);
			sv.ScrollToVerticalOffset(Math.Max(0.0, Math.Min(sv.ScrollableHeight, val)));
		}
	}

	internal static bool ShowFluentConfirm(Window owner, string title, string subtitle, string bodyText, string okLabel = "Đồng ý thực hiện", bool isDanger = false, MessageBoxButton fallbackBtn = MessageBoxButton.YesNo, string cancelLabel = null)
	{
		return ToolsFluentDialog.ShowConfirm(owner, title, subtitle, bodyText, okLabel, isDanger, cancelLabel);
	}

	internal static void ShowFluentAlert(Window owner, string title, string subtitle, string bodyText, bool isWarning = true)
	{
		ToolsFluentDialog.ShowAlert(owner, title, subtitle, bodyText, isWarning);
	}

	private void Nav_Checked(object sender, RoutedEventArgs e)
	{
		string text = (sender as FrameworkElement)?.Tag as string;
		if (text == null || PageVersion == null || BlockLockedNav(sender, text))
		{
			return;
		}
		if (text == "Duplicate")
		{
			text = "Clean";
			if (TabDupFiles != null)
			{
				TabDupFiles.IsChecked = true;
			}
		}
		AppTelemetryService.TrackFeature("tools." + text);
		FrameworkElement[] array = new FrameworkElement[19]
		{
			PageDevice, PageDisk, PageClean, PageDuplicate, PageUpdate, PageVersion, PageDriverBlock, PageStartup, PageBloatware, PageFirewall,
			PageNetMon, PageSaver, PageTray, PageLunar, PageRepair, PagePrinter, PageBitLocker, PageDefender, PageTweaks
		};
		foreach (FrameworkElement frameworkElement in array)
		{
			if (frameworkElement != null)
			{
				frameworkElement.Visibility = ((!string.Equals(frameworkElement.Tag as string, text, StringComparison.Ordinal)) ? Visibility.Collapsed : Visibility.Visible);
			}
		}
		if (text == "Tweaks")
		{
			if (PageTweaks.Content is TweaksPanel tweaksPanel)
			{
				tweaksPanel.Reload();
			}
			else
			{
				PageTweaks.Content = new TweaksPanel();
			}
			if (LanguageManager.IsEnglish)
			{
				ToolsI18n.Apply(PageTweaks, english: true);
			}
		}
		else if (text == "NetMon")
		{
			ContentControl pageNetMon = PageNetMon;
			if (pageNetMon.Content == null)
			{
				object obj = (pageNetMon.Content = NetMonitorWindow.Placeholder(this));
			}
			NetMonitorWindow.ShowOrActivate(this);
		}
		else if (FindName("Page" + text) is FrameworkElement frameworkElement3)
		{
			ApplyPageLock(text, frameworkElement3);
			if (LanguageManager.IsEnglish)
			{
				ToolsI18n.Apply(frameworkElement3, english: true);
			}
		}
		Status("Sẵn sàng.");
		if (text == "Update" || text == "Version")
		{
			UpdateRefreshAsync(force: false);
		}
		if (text == "Version")
		{
			RunFeatureVerificationAsync(runGpUpdate: false);
		}
		if (text == "DriverBlock")
		{
			LoadDriverBlockPageAsync();
		}
		if (text == "Startup")
		{
			LoadStartupAppsAsync();
		}
		if (text == "Lunar")
		{
			RefreshLunarPage();
		}
		if (text == "Firewall")
		{
			LoadFirewallPageAsync();
		}
		if (text == "Bloatware")
		{
			RefreshRemovedBloatwareHistory();
			ScanBloatwareListAsync();
		}
		if (text == "Saver")
		{
			ReloadInlineSaverStateAsync();
		}
		if (text == "Repair" && (DateTime.UtcNow - _repairLoadedUtc).TotalSeconds > 45.0)
		{
			_repairLoadedUtc = DateTime.UtcNow;
			LoadRepairDnsStateAsync();
			LoadLicenseStateAsync();
			LoadTpmStateAsync();
			LoadSystemTweaksStateAsync();
			LoadTelemetryStateAsync();
		}
		if (text == "Printer")
		{
			RefreshPrinterOverviewAsync();
		}
		if (text == "BitLocker")
		{
			RefreshBitLockerPageAsync();
			LoadBitLockerStateAsync();
		}
		if (text == "Defender")
		{
			LoadDefenderPageAsync();
		}
		if (text == "Clean" && string.IsNullOrWhiteSpace(TxtDupFolderPath?.Text))
		{
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
			if (TxtDupFolderPath != null)
			{
				TxtDupFolderPath.Text = folderPath;
			}
			if (TxtStaleFolderPath != null)
			{
				TxtStaleFolderPath.Text = folderPath;
			}
		}
		if (text == "Disk")
		{
			BuildDriveSelectorBar();
			UpdateDriveSummary(TxtDiskFolder.Text);
		}
		try
		{
			AppSettings.ToolsLastPage = text;
		}
		catch
		{
		}
	}

	private void MarkDeviceBadge(Border pill, TextBlock label, string stepKey, string text, int tone)
	{
		if (pill == null || label == null)
		{
			return;
		}
		text = LanguageManager.Translate(text ?? "");
		switch (tone)
		{
		case 1:
			pill.SetResourceReference(Border.BackgroundProperty, "OkBgBrush");
			pill.SetResourceReference(Border.BorderBrushProperty, "OkBrush");
			label.SetResourceReference(TextBlock.ForegroundProperty, "OkBrush");
			label.Text = "✓ " + text;
			_completedDeviceTests.Add(stepKey);
			break;
		case 2:
			pill.SetResourceReference(Border.BackgroundProperty, "WarnBgBrush");
			pill.SetResourceReference(Border.BorderBrushProperty, "WarnBrush");
			label.SetResourceReference(TextBlock.ForegroundProperty, "WarnBrush");
			label.Text = "⚠ " + text;
			_completedDeviceTests.Add(stepKey);
			break;
		default:
			pill.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
			pill.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
			label.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
			label.Text = ((tone == 3) ? ("• " + text) : text);
			if (tone == 3)
			{
				_completedDeviceTests.Add(stepKey);
			}
			else
			{
				_completedDeviceTests.Remove(stepKey);
			}
			break;
		}
		label.TextTrimming = TextTrimming.CharacterEllipsis;
		label.ToolTip = label.Text;
		pill.MaxWidth = 210.0;
		TxtDeviceProgress.Text = $"Tiến độ kiểm tra: {_completedDeviceTests.Count} / 6 hạng mục đã thực hiện trong phiên này";
		if (HeroDevice != null)
		{
			HeroDevice.Kind = ((_completedDeviceTests.Count >= 6) ? HeroKind.Locked : ((_completedDeviceTests.Count == 0) ? HeroKind.Open : HeroKind.Partial));
			HeroDevice.LiveText = "TRỰC TIẾP · " + _completedDeviceTests.Count + " / 6 hạng mục";
			HeroDevice.StatusLine = TxtDeviceProgress.Text;
			HeroDevice.ShowRingPercent = true;
			HeroDevice.ShowProgress = true;
			HeroDevice.RingCaption = "HẠNG MỤC";
			HeroDevice.StageText = _completedDeviceTests.Count + " / 6 hạng mục đã kiểm tra";
			HeroDevice.AnimatePercent((double)_completedDeviceTests.Count * 100.0 / 6.0);
		}
	}

	private void FullCheck_Click(object sender, RoutedEventArgs e)
	{
		FullCheckWindow.Open(this);
	}

	private void DeviceResetStats_Click(object sender, RoutedEventArgs e)
	{
		_completedDeviceTests.Clear();
		MarkDeviceBadge(PnlBadgeScreen, TxtBadgeScreen, "screen", "Chưa kiểm tra", 0);
		MarkDeviceBadge(PnlBadgeKeyboard, TxtBadgeKeyboard, "keyboard", "Chưa kiểm tra", 0);
		MarkDeviceBadge(PnlBadgeMouse, TxtBadgeMouse, "mouse", "Chưa kiểm tra", 0);
		MarkDeviceBadge(PnlBadgeSpeaker, TxtBadgeSpeaker, "speaker", "Chưa kiểm tra", 0);
		MarkDeviceBadge(PnlBadgeMic, TxtBadgeMic, "mic", "Chưa kiểm tra", 0);
		MarkDeviceBadge(PnlBadgeCamera, TxtBadgeCamera, "camera", "Chưa kiểm tra", 0);
		Status("Đã đặt lại trạng thái của 6 hạng mục kiểm tra thiết bị.");
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool EnumDisplaySettingsW(string deviceName, int modeNum, ref ScreenDevMode devMode);

	[DllImport("user32.dll")]
	private static extern nint MonitorFromWindow(nint hwnd, uint flags);

	[DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
	private static extern bool GetMonitorInfoEx(nint hMonitor, ref ScreenMonitorInfoEx info);

	private string DescribeCurrentScreen()
	{
		try
		{
			nint handle = new WindowInteropHelper(this).Handle;
			if (handle == IntPtr.Zero && Owner != null)
			{
				handle = new WindowInteropHelper(Owner).Handle;
			}
			string deviceName = null;
			int num = 0;
			int num2 = 0;
			if (handle != IntPtr.Zero)
			{
				nint num3 = MonitorFromWindow(handle, 2u);
				ScreenMonitorInfoEx info = new ScreenMonitorInfoEx
				{
					cbSize = Marshal.SizeOf(typeof(ScreenMonitorInfoEx))
				};
				if (num3 != IntPtr.Zero && GetMonitorInfoEx(num3, ref info))
				{
					deviceName = info.szDevice;
					num = info.rcMonitor.Right - info.rcMonitor.Left;
					num2 = info.rcMonitor.Bottom - info.rcMonitor.Top;
				}
			}
			ScreenDevMode devMode = new ScreenDevMode
			{
				dmSize = (short)Marshal.SizeOf(typeof(ScreenDevMode))
			};
			int num4 = 0;
			int num5 = 0;
			int num6 = 0;
			if (EnumDisplaySettingsW(deviceName, -1, ref devMode) && devMode.dmPelsWidth > 0 && devMode.dmPelsHeight > 0)
			{
				num4 = devMode.dmPelsWidth;
				num5 = devMode.dmPelsHeight;
				num6 = devMode.dmDisplayFrequency;
			}
			else if (num > 0 && num2 > 0)
			{
				num4 = num;
				num5 = num2;
			}
			if (num4 <= 0 || num5 <= 0)
			{
				return "";
			}
			double num7 = 1.0;
			try
			{
				num7 = VisualTreeHelper.GetDpi(this).DpiScaleX;
			}
			catch
			{
			}
			if (!(num7 > 0.0))
			{
				num7 = 1.0;
			}
			string text = $"{num4} × {num5}";
			if (num6 > 1)
			{
				text += $" @ {num6} Hz";
			}
			return text + " (" + Math.Round(num7 * 100.0) + " %)";
		}
		catch (Exception ex)
		{
			Diag.Silent("ToolsWindow.DescribeCurrentScreen", ex);
			return "";
		}
	}

	private async Task LoadDeviceSummaryAsync()
	{
		try
		{
			string nativeScreen = DescribeCurrentScreen();
			int sw = (int)Math.Round(SystemParameters.PrimaryScreenWidth);
			int sh = (int)Math.Round(SystemParameters.PrimaryScreenHeight);
			double dpiScale = 1.0;
			try
			{
				dpiScale = VisualTreeHelper.GetDpi(this).DpiScaleX;
			}
			catch
			{
			}
			if (!(dpiScale > 0.0))
			{
				dpiScale = 1.0;
			}
			(string, string, string) tuple = await Task.Run(() =>
			{
				List<string> list = new List<string>();
				string text = nativeScreen;
				string item = "";
				if (string.IsNullOrEmpty(text))
				{
					string text2 = " (" + Math.Round(dpiScale * 100.0) + " %)";
					text = $"{(int)Math.Round((double)sw * dpiScale)} × {(int)Math.Round((double)sh * dpiScale)}" + text2;
					try
					{
						WmiObj wmiObj = Wmi.First("Win32_VideoController", "root\\cimv2", null, "Thiết bị", "CurrentHorizontalResolution,CurrentVerticalResolution,CurrentRefreshRate");
						if (wmiObj != null)
						{
							long num = wmiObj.L("CurrentHorizontalResolution");
							long num2 = wmiObj.L("CurrentVerticalResolution");
							long num3 = wmiObj.L("CurrentRefreshRate");
							if (num > 0 && num2 > 0)
							{
								text = ((num3 > 1) ? $"{num} × {num2} @ {num3} Hz" : $"{num} × {num2}") + text2;
							}
						}
					}
					catch
					{
					}
				}
				list.Add("Màn hình: " + text);
				try
				{
					WmiObj wmiObj2 = Wmi.First("Win32_Keyboard", "root\\cimv2", null, "Thiết bị", "Description,Name");
					if (wmiObj2 != null)
					{
						list.Add("Bàn phím: " + (wmiObj2.S("Description") ?? "Đã kết nối"));
					}
				}
				catch
				{
				}
				try
				{
					WmiObj wmiObj3 = Wmi.First("Win32_SoundDevice", "root\\cimv2", null, "Thiết bị", "Name,Status");
					if (wmiObj3 != null)
					{
						list.Add("Âm thanh: " + (wmiObj3.S("Name") ?? "Sẵn sàng"));
					}
				}
				catch
				{
				}
				try
				{
					List<WmiObj> list2 = Wmi.Query("Win32_PnPEntity", "root\\cimv2", "PNPClass = 'Camera' OR PNPClass = 'Image'", "Thiết bị", "Name");
					if (list2 != null && list2.Count > 0)
					{
						item = list2[0].S("Name") ?? "";
					}
				}
				catch
				{
				}
				return (Summary: string.Join("   ·   ", list), Screen: text, Camera: item);
			});
			TxtDeviceSummary.Text = tuple.Item1;
			if (!string.IsNullOrEmpty(tuple.Item2))
			{
				TxtScreenMeta.Text = "Độ phân giải hiện tại: " + tuple.Item2 + " · Phím 1–7 đổi màu";
			}
			if (!string.IsNullOrEmpty(tuple.Item3))
			{
				TxtCameraMeta.Text = "Thiết bị: " + tuple.Item3;
			}
		}
		catch
		{
			TxtDeviceSummary.Text = "Sẵn sàng kiểm tra thiết bị ngoại vi.";
		}
	}

	private void OpenKeyboardTest()
	{
		KeyboardTestWindow keyboardTestWindow = new KeyboardTestWindow
		{
			Owner = this
		};
		keyboardTestWindow.ShowDialog();
		if (keyboardTestWindow.TestedCount > 0)
		{
			bool flag = keyboardTestWindow.TestedCount >= keyboardTestWindow.TotalCounted && keyboardTestWindow.TotalCounted > 0;
			MarkDeviceBadge(PnlBadgeKeyboard, TxtBadgeKeyboard, "keyboard", flag ? $"Đạt {keyboardTestWindow.TestedCount}/{keyboardTestWindow.TotalCounted}" : $"Đã nhận {keyboardTestWindow.TestedCount}/{keyboardTestWindow.TotalCounted}", 1);
			TxtKeyboardMeta.Text = $"Đã nhận {keyboardTestWindow.TestedCount}/{keyboardTestWindow.TotalCounted} phím · Giữ đồng thời tối đa: {keyboardTestWindow.MaxRollover} NKRO";
			Status($"Kiểm tra bàn phím: đã nhận {keyboardTestWindow.TestedCount}/{keyboardTestWindow.TotalCounted} phím (Rollover tối đa {keyboardTestWindow.MaxRollover} phím).");
		}
	}

	private void Keyboard_Click(object sender, RoutedEventArgs e)
	{
		OpenKeyboardTest();
	}

	private void OpenScreenTest(int startColorIndex)
	{
		DisplayTestWindow displayTestWindow = new DisplayTestWindow(startColorIndex)
		{
			Owner = this
		};
		displayTestWindow.ShowDialog();
		if (displayTestWindow.VisitedColorsCount >= 2)
		{
			MarkDeviceBadge(PnlBadgeScreen, TxtBadgeScreen, "screen", $"Đã quét ({displayTestWindow.VisitedColorsCount} màu)", 1);
		}
		else
		{
			MarkDeviceBadge(PnlBadgeScreen, TxtBadgeScreen, "screen", L("Mới mở, chưa đổi màu", "Opened, no colors changed"), 3);
		}
		Status("Đã hoàn tất kiểm tra màn hình toàn màn hình.");
	}

	private void Screen_Click(object sender, RoutedEventArgs e)
	{
		OpenScreenTest(0);
	}

	private void ScreenColor_Click(object sender, RoutedEventArgs e)
	{
		int result = 0;
		if (sender is FrameworkElement { Tag: not null } frameworkElement)
		{
			int.TryParse(frameworkElement.Tag.ToString(), out result);
		}
		OpenScreenTest(result);
	}

	private void MouseTest_Click(object sender, RoutedEventArgs e)
	{
		MouseTestWindow mouseTestWindow = new MouseTestWindow
		{
			Owner = this
		};
		mouseTestWindow.ShowDialog();
		if (mouseTestWindow.ChatterCount > 0)
		{
			MarkDeviceBadge(PnlBadgeMouse, TxtBadgeMouse, "mouse", $"Dội nút ({mouseTestWindow.ChatterCount} lần)", 2);
			TxtMouseMeta.Text = $"Cảnh báo: Phát hiện {mouseTestWindow.ChatterCount} lần tự nháy đúp (< 80 ms)";
		}
		else if (mouseTestWindow.TotalClicks > 0)
		{
			MarkDeviceBadge(PnlBadgeMouse, TxtBadgeMouse, "mouse", mouseTestWindow.AllTasksDone ? "Đạt 3/3 bài thử" : "Đã kiểm tra", 1);
			TxtMouseMeta.Text = (mouseTestWindow.AllTasksDone ? "Hoàn tất: Kéo thả OK · Chuột phải OK · Cuộn 2 chiều OK · Không dội nút" : $"Đã nhấn {mouseTestWindow.TotalClicks} lần · Không phát hiện lỗi dội công tắc");
		}
	}

	private void MicRecord_Click(object sender, RoutedEventArgs e)
	{
		MicTestWindow micTestWindow = new MicTestWindow
		{
			Owner = this
		};
		micTestWindow.ShowDialog();
		if (micTestWindow.SignalDetected)
		{
			MarkDeviceBadge(PnlBadgeMic, TxtBadgeMic, "mic", $"Nhận tiếng ({micTestWindow.MaxPeakPercent}%)", 1);
			TxtMicMeta.Text = $"Đã nhận tín hiệu giọng nói rõ (Đỉnh tín hiệu: {micTestWindow.MaxPeakPercent}%)";
		}
		else if (micTestWindow.MaxPeakPercent > 0)
		{
			MarkDeviceBadge(PnlBadgeMic, TxtBadgeMic, "mic", $"Tín hiệu nhỏ ({micTestWindow.MaxPeakPercent}%)", 2);
		}
	}

	private static void OpenSystem(string address)
	{
		Process.Start(new ProcessStartInfo(address)
		{
			UseShellExecute = true
		});
	}

	private void Camera_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			OpenSystem("microsoft.windows.camera:");
			MarkDeviceBadge(PnlBadgeCamera, TxtBadgeCamera, "camera", "Đã mở Camera", 3);
			Status("Đã yêu cầu mở Windows Camera. Hãy kiểm tra hình ảnh trên ứng dụng Camera.");
		}
		catch (Exception ex)
		{
			Status("Không mở được Windows Camera: " + ex.Message);
			try
			{
				OpenSystem("ms-settings:privacy-webcam");
			}
			catch
			{
			}
			ShowFluentAlert(this, "Kiểm tra Camera", "Ứng dụng Camera hoặc quyền truy cập", "Máy chưa cài ứng dụng Windows Camera hoặc đang tắt quyền truy cập.\n\nCA05 đã mở Cài đặt Quyền riêng tư Camera để bạn kiểm tra.", isWarning: false);
		}
	}

	private void CameraPrivacy_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			OpenSystem("ms-settings:privacy-webcam");
			Status("Đã mở cài đặt quyền truy cập Camera của Windows.");
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Cài đặt Camera", "Không thể mở", "Không mở được cài đặt Camera: " + ex.Message);
		}
	}

	private void Mic_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			OpenSystem("ms-settings:sound");
			Status("Đã mở Sound Settings. Chọn microphone ở Input và thử nói để xem mức âm lượng đầu vào.");
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Cài đặt Âm thanh", "Không thể mở", "Không mở được phần kiểm tra microphone: " + ex.Message);
		}
	}

	private static string SpkL(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private bool PlaySpeakerClip(string name, string chName)
	{
		try
		{
			StreamResourceInfo resourceStream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/CA05;component/Assets/" + name + ".mp3"));
			if (resourceStream == null)
			{
				return false;
			}
			string text = Path.Combine(Path.GetTempPath(), "CA05", "speaker");
			Directory.CreateDirectory(text);
			string text2 = Path.Combine(text, name + ".mp3");
			using (Stream stream = resourceStream.Stream)
			{
				if (!File.Exists(text2) || new FileInfo(text2).Length != stream.Length)
				{
					using FileStream destination = File.Create(text2);
					stream.CopyTo(destination);
				}
			}
			_soundPlayer?.Stop();
			StopSpeakerClip();
			_speakerClip = new MediaPlayer
			{
				Volume = 1.0
			};
			_speakerClip.Open(new Uri(text2));
			_speakerClip.Play();
			MarkDeviceBadge(PnlBadgeSpeaker, TxtBadgeSpeaker, "speaker", SpkL("Đã phát (" + chName + ")", "Played (" + chName + ")"), 1);
			TxtSpeakerMeta.Text = SpkL("Đang phát âm thanh kiểm tra: " + chName, "Playing the test sound: " + chName);
			Status(SpkL("Đang phát âm thanh kiểm tra: " + chName + " — nghe xem tiếng ra đúng bên loa không.", "Playing the test sound: " + chName + " — check the sound comes from the right side."));
			return true;
		}
		catch (Exception ex)
		{
			Diag.Silent("Tools.SpeakerClip", ex);
			return false;
		}
	}

	private void StopSpeakerClip()
	{
		try
		{
			_speakerClip?.Stop();
			_speakerClip?.Close();
		}
		catch (Exception ex)
		{
			Diag.Silent("Tools.SpeakerClipStop", ex);
		}
		_speakerClip = null;
	}

	private void PlayTone(bool left, bool right)
	{
		string name;
		if (left & right)
		{
			name = "SpeakerBoth";
		}
		else
		{
			name = (left ? "SpeakerLeft" : "SpeakerRight");
		}
		string chName;
		if (left & right)
		{
			chName = SpkL("Cả hai loa", "Both speakers");
		}
		else
		{
			chName = (left ? SpkL("Loa Trái", "Left speaker") : SpkL("Loa Phải", "Right speaker"));
		}
		if (PlaySpeakerClip(name, chName))
		{
			return;
		}
		try
		{
			StopSpeakerClip();
			_soundPlayer?.Stop();
			_soundPlayer?.Dispose();
			_soundMemory?.Dispose();
			MemoryStream memoryStream = new MemoryStream(384044);
			using (BinaryWriter binaryWriter = new BinaryWriter(memoryStream, Encoding.ASCII, leaveOpen: true))
			{
				binaryWriter.Write(Encoding.ASCII.GetBytes("RIFF"));
				binaryWriter.Write(384036);
				binaryWriter.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
				binaryWriter.Write(16);
				binaryWriter.Write((short)1);
				binaryWriter.Write((short)2);
				binaryWriter.Write(48000);
				binaryWriter.Write(192000);
				binaryWriter.Write((short)4);
				binaryWriter.Write((short)16);
				binaryWriter.Write(Encoding.ASCII.GetBytes("data"));
				binaryWriter.Write(384000);
				for (int i = 0; i < 96000; i++)
				{
					double num;
					if (i < 32000)
					{
						num = 523.25;
					}
					else
					{
						num = ((i < 64000) ? 659.25 : 783.99);
					}
					int num2 = i % 32000;
					double val = Math.Min(1.0, Math.Min((double)num2 / 1200.0, (double)(32000 - num2) / 1800.0));
					short num3 = (short)((Math.Sin(Math.PI * 2.0 * num * (double)i / 48000.0) * 0.75 + Math.Sin(Math.PI * 2.0 * (num * 2.0) * (double)i / 48000.0) * 0.25) * 19500.0 * Math.Max(0.0, val));
					binaryWriter.Write((short)(left ? num3 : 0));
					binaryWriter.Write((short)(right ? num3 : 0));
				}
			}
			memoryStream.Position = 0L;
			_soundMemory = memoryStream;
			_soundPlayer = new SoundPlayer(memoryStream);
			_soundPlayer.Play();
			string text;
			if (left & right)
			{
				text = "Cả hai loa";
			}
			else
			{
				text = (left ? "Loa Trái" : "Loa Phải");
			}
			MarkDeviceBadge(PnlBadgeSpeaker, TxtBadgeSpeaker, "speaker", "Đã phát (" + text + ")", 1);
			TxtSpeakerMeta.Text = "Đang phát giai điệu kiểm tra: " + text + " (2 giây)";
			ToolsWindow toolsWindow = this;
			string msg;
			if (left & right)
			{
				msg = "Đang phát kiểm tra cả hai loa (Trái + Phải, 2 giây).";
			}
			else
			{
				msg = (left ? "Đang phát kiểm tra riêng LOA TRÁI (2 giây)." : "Đang phát kiểm tra riêng LOA PHẢI (2 giây).");
			}
			toolsWindow.Status(msg);
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Kiểm tra Loa", "Không thể phát âm thanh", ex.Message);
		}
	}

	private void SpeakerLeft_Click(object sender, RoutedEventArgs e)
	{
		PlayTone(left: true, right: false);
	}

	private void SpeakerRight_Click(object sender, RoutedEventArgs e)
	{
		PlayTone(left: false, right: true);
	}

	private void SpeakerBoth_Click(object sender, RoutedEventArgs e)
	{
		PlayTone(left: true, right: true);
	}

	private void SpeakerStop_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			_soundPlayer?.Stop();
			StopSpeakerClip();
			TxtSpeakerMeta.Text = "Đã dừng phát âm thanh kiểm tra loa.";
			Status("Đã dừng phát âm thanh kiểm tra loa.");
		}
		catch
		{
		}
	}

	private void WireSpaceSniffer()
	{
		_sniffer.ViewNodeChanged += (StorageToolsService.SpaceNode node) =>
		{
			BtnNavBack.IsEnabled = _sniffer.CanGoBack;
			BtnNavForward.IsEnabled = _sniffer.CanGoForward;
			BtnNavUp.IsEnabled = _sniffer.CanGoUp;
			BtnNavHome.IsEnabled = _sniffer.RootNode != null && _sniffer.ViewNode != _sniffer.RootNode;
			if (node != null)
			{
				_diskFocusPath = node.FullPath;
				TxtDiskFolder.Text = node.FullPath;
				bool flag = !string.Equals(_tableShownPath, node.FullPath, StringComparison.OrdinalIgnoreCase);
				if ((!_scanRunning | flag) || _tableRefreshClock.ElapsedMilliseconds >= 2500)
				{
					DiskResults.ItemsSource = StorageToolsService.ToFolderUsageList(node);
					_tableShownPath = node.FullPath;
					_tableRefreshClock.Restart();
				}
				UpdateDriveSummary(node.FullPath, node);
			}
		};
		_sniffer.NodeHovered += (StorageToolsService.SpaceNode node) =>
		{
			if (node != null)
			{
				Status($"{node.Name}  —  {node.SizeText}  ({node.FullPath})");
			}
		};
		_sniffer.StatusMessage += Status;
		TxtDiskFilter.KeyDown += (object s, System.Windows.Input.KeyEventArgs e) =>
		{
			if (e.Key == Key.Return)
			{
				_sniffer.FilterText = TxtDiskFilter.Text;
				e.Handled = true;
			}
		};
	}

	private async void BuildDriveSelectorBar()
	{
		int gen = ++_driveBarGen;
		string activeRoot = "";
		try
		{
			activeRoot = Path.GetPathRoot(Path.GetFullPath(TxtDiskFolder.Text)) ?? "";
		}
		catch
		{
		}
		List<(string, string, string, DriveType, long, long)> list = await Task.Run(() =>
		{
			List<(string, string, string, DriveType, long, long)> list2 = new List<(string, string, string, DriveType, long, long)>();
			try
			{
				DriveInfo[] drives = DriveInfo.GetDrives();
				foreach (DriveInfo driveInfo in drives)
				{
					try
					{
						if (driveInfo.IsReady)
						{
							list2.Add((driveInfo.RootDirectory.FullName, driveInfo.Name, driveInfo.VolumeLabel, driveInfo.DriveType, driveInfo.TotalSize, driveInfo.AvailableFreeSpace));
						}
					}
					catch
					{
					}
				}
			}
			catch
			{
			}
			return list2;
		});
		if (gen != _driveBarGen)
		{
			return;
		}
		PnlDriveBar.Children.Clear();
		try
		{
			foreach (var item in list)
			{
				string rootPath = item.Item1;
				long num = Math.Max(1L, item.Item5);
				long num2 = Math.Max(0L, item.Item6);
				long num3 = Math.Max(0L, num - num2);
				int num4 = (int)Math.Round(100.0 * (double)num3 / (double)num);
				string text = (string.IsNullOrWhiteSpace(item.Item3) ? "" : item.Item3.Trim());
				string text2 = item.Item2.TrimEnd('\\');
				bool flag = string.Equals(rootPath.TrimEnd('\\'), activeRoot.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
				Border border = new Border
				{
					CornerRadius = new CornerRadius(10.0),
					BorderThickness = new Thickness(flag ? 1.8 : 1.0),
					Padding = new Thickness(12.0, 8.0, 14.0, 8.0),
					Margin = new Thickness(0.0, 0.0, 10.0, 6.0),
					MinWidth = 225.0,
					Cursor = System.Windows.Input.Cursors.Hand,
					ToolTip = ((text.Length > 0) ? L($"Bấm để quét ngay ổ đĩa {rootPath} ({text})", $"Click to scan drive {rootPath} ({text}) now") : L("Bấm để quét ngay ổ đĩa " + rootPath, "Click to scan drive " + rootPath + " now"))
				};
				border.SetResourceReference(Border.BackgroundProperty, flag ? "AccentSoftBrush" : "SurfaceBrush");
				border.SetResourceReference(Border.BorderBrushProperty, flag ? "AccentBrush" : "LineBrush");
				Grid grid = new Grid();
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = GridLength.Auto
				});
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				});
				Border border2 = new Border
				{
					Width = 36.0,
					Height = 36.0,
					CornerRadius = new CornerRadius(9.0),
					Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center
				};
				border2.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
				border2.Child = new Image
				{
					Width = 22.0,
					Height = 22.0,
					Source = Icons.Get((item.Item4 == DriveType.Fixed) ? "nvme" : "disk")
				};
				grid.Children.Add(border2);
				StackPanel stackPanel = new StackPanel
				{
					VerticalAlignment = VerticalAlignment.Center
				};
				Grid.SetColumn(stackPanel, 1);
				TextBlock textBlock = new TextBlock
				{
					Text = ((text.Length > 0) ? L($"Ổ {text2} ({text})", $"Drive {text2} ({text})") : L("Ổ " + text2, "Drive " + text2)),
					FontSize = 13.0,
					FontWeight = FontWeights.Bold
				};
				textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
				stackPanel.Children.Add(textBlock);
				TextBlock textBlock2 = new TextBlock
				{
					Text = L($"Trống {Gbx(num2)} / {Gbx(num)} ({100 - num4}%)", $"Free {Gbx(num2)} / {Gbx(num)} ({100 - num4}%)"),
					FontSize = 11.5,
					Margin = new Thickness(0.0, 2.0, 0.0, 4.0)
				};
				textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
				stackPanel.Children.Add(textBlock2);
				Border border3 = new Border
				{
					Height = 4.0,
					CornerRadius = new CornerRadius(2.0),
					ClipToBounds = true
				};
				border3.SetResourceReference(Border.BackgroundProperty, "TrackBrush");
				Border child = new Border
				{
					Height = 4.0,
					CornerRadius = new CornerRadius(2.0),
					HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
					Width = Math.Max(4.0, Math.Min(170.0, 170.0 * (double)num4 / 100.0)),
					Background = new SolidColorBrush((num4 >= 90) ? Color.FromRgb(239, 68, 68) : ((num4 >= 80) ? Color.FromRgb(245, 158, 11) : Color.FromRgb(16, 185, 129)))
				};
				border3.Child = child;
				stackPanel.Children.Add(border3);
				grid.Children.Add(stackPanel);
				border.Child = grid;
				border.MouseLeftButtonUp += (object s, MouseButtonEventArgs e) =>
				{
					TxtDiskFolder.Text = rootPath;
					Analyze_Click(s, new RoutedEventArgs());
				};
				PnlDriveBar.Children.Add(border);
			}
		}
		catch
		{
		}
		static string Gbx(long b)
		{
			return DiskCardModel.Gb(b, LanguageManager.Culture);
		}
	}

	private static CancellationToken StartScan(ref CancellationTokenSource cts)
	{
		if (cts != null)
		{
			cts.Cancel();
			cts.Dispose();
		}
		cts = new CancellationTokenSource();
		return cts.Token;
	}

	private void CancelScan_Click(object sender, RoutedEventArgs e)
	{
		_diskCts?.Cancel();
		Status("Đã yêu cầu dừng tác vụ quét.");
	}

	private void CancelZaloScan_Click(object sender, RoutedEventArgs e)
	{
		_zaloCts?.Cancel();
		Status(L("Đã yêu cầu dừng quét Zalo.", "Requested to stop the Zalo scan."));
	}

	private void CancelTemp_Click(object sender, RoutedEventArgs e)
	{
		_tempCts?.Cancel();
		Status(L("Đã yêu cầu dừng quét / dọn tệp tạm.", "Requested to stop scanning / cleaning temp files."));
	}

	private void PickFolder_Click(object sender, RoutedEventArgs e)
	{
		using FolderBrowserDialog folderBrowserDialog = new FolderBrowserDialog
		{
			Description = L("Chọn ổ đĩa hoặc thư mục cần quét dung lượng", "Choose a drive or folder to scan for disk usage"),
			ShowNewFolderButton = false
		};
		if (folderBrowserDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
		{
			TxtDiskFolder.Text = folderBrowserDialog.SelectedPath;
			BuildDriveSelectorBar();
			UpdateDriveSummary(folderBrowserDialog.SelectedPath);
		}
	}

	private void PageDisk_SizeChanged(object sender, SizeChangedEventArgs e)
	{
		DiskTopScroll.MaxHeight = Math.Max(120.0, e.NewSize.Height - 200.0);
		bool flag = DiskNav.DesiredSize.Width + DiskActions.DesiredSize.Width + 200.0 > DiskLine1.ActualWidth;
		Grid.SetRow(DiskActions, flag ? 1 : 0);
		Grid.SetColumn(DiskActions, (!flag) ? 2 : 0);
		Grid.SetColumnSpan(DiskActions, (!flag) ? 1 : 3);
		DiskActions.Margin = new Thickness(0.0, flag ? 6 : 0, 0.0, 0.0);
	}

	private void DiskTopScroll_ScrollChanged(object sender, ScrollChangedEventArgs e)
	{
		if (DiskBottomGrid != null && DiskTopScroll != null)
		{
			double num = 0.0;
			if (DiskTopScroll.ComputedVerticalScrollBarVisibility == Visibility.Visible)
			{
				num = Math.Max(0.0, DiskTopScroll.ActualWidth - DiskTopScroll.ViewportWidth);
			}
			if (Math.Abs(DiskBottomGrid.Margin.Right - num) > 0.5)
			{
				DiskBottomGrid.Margin = new Thickness(0.0, 0.0, num, 0.0);
			}
		}
	}

	private async void UpdateDriveSummary(string path, StorageToolsService.SpaceNode currentView = null)
	{
		int gen = ++_driveSummaryGen;
		if (string.IsNullOrWhiteSpace(path))
		{
			path = Path.GetPathRoot(Environment.SystemDirectory);
		}
		(bool ready, string name, long total, long free) info = default;
		Exception err = null;
		try
		{
			string p = path;
			info = await Task.Run(() =>
			{
				DriveInfo driveInfo = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(p)));
				return (!driveInfo.IsReady) ? (false, Name: driveInfo.Name, 0L, 0L) : (true, Name: driveInfo.Name, driveInfo.TotalSize, driveInfo.AvailableFreeSpace);
			});
		}
		catch (Exception ex)
		{
			err = ex;
		}
		if (gen != _driveSummaryGen)
		{
			return;
		}
		if (err != null)
		{
			Diag.Log("Tools", "Warn", "Không đọc được dung lượng ổ: path=[" + path + "] " + err.GetType().Name + ": " + err.Message);
			TxtDriveSummary.Text = "Không lấy được dung lượng trống của ổ đĩa.";
		}
		else if (info.ready)
		{
			long bytes = Math.Max(0L, info.total - info.free);
			string value = ((currentView != null) ? $"   ·   Đang xem: {currentView.FullPath} ({currentView.SizeText} · {currentView.FileCount:N0} tệp · {currentView.FolderCount:N0} thư mục)" : "   ·   Nhấp đúp vào khối thư mục để phóng to; chuột phải vào khối để mở Explorer hoặc xóa vào Thùng rác.");
			TxtDriveSummary.Text = $"Ổ {info.name.TrimEnd('\\')}: Tổng {DiskCardModel.Gb(info.total, LanguageManager.Culture)} · Đã dùng {DiskCardModel.Gb(bytes, LanguageManager.Culture)} · Còn trống {DiskCardModel.Gb(info.free, LanguageManager.Culture)}{value}";
		}
		else
		{
			TxtDriveSummary.Text = "Ổ đĩa chưa sẵn sàng.";
		}
		try
		{
			if (HeroDisk != null)
			{
				HeroDisk.StatusLine = TxtDriveSummary.Text;
				HeroDisk.LiveText = "TRỰC TIẾP · " + DateTime.Now.ToString("HH:mm:ss");
				if (err == null && info.ready && info.total > 0)
				{
					double num = (double)info.free * 100.0 / (double)info.total;
					HeroDisk.Kind = HeroKitHelper.KindFromFreePercent(num);
					HeroDisk.Percent = Math.Max(0.0, Math.Min(100.0, num));
				}
			}
		}
		catch
		{
		}
	}

	private async void Analyze_Click(object sender, RoutedEventArgs e)
	{
		string targetPath = (TxtDiskFolder.Text ?? "").Trim();
		if (!Directory.Exists(targetPath))
		{
			ShowFluentAlert(this, "Quét dung lượng ổ đĩa", "Đường dẫn không hợp lệ", "Hãy chọn ổ đĩa hoặc thư mục đang tồn tại trên máy.", isWarning: false);
			return;
		}
		BuildDriveSelectorBar();
		UpdateDriveSummary(targetPath);
		CancellationToken token = StartScan(ref _diskCts);
		BtnAnalyze.IsEnabled = false;
		DiskResults.ItemsSource = null;
		_uiSnapPending = 0;
		_scanRunning = true;
		Progress<string> progress = new Progress<string>(Status);
		int heroGen = ++_diskHeroGen;
		string heroTitle = ((HeroDisk != null) ? HeroDisk.Title : "");
		bool heroOk = false;
		long driveUsed = 0L;
		bool isDriveRoot = false;
		try
		{
			await Task.Run(() =>
			{
				string fullPath = Path.GetFullPath(targetPath);
				DriveInfo driveInfo = new DriveInfo(Path.GetPathRoot(fullPath));
				if (driveInfo.IsReady)
				{
					driveUsed = Math.Max(1L, driveInfo.TotalSize - driveInfo.AvailableFreeSpace);
					isDriveRoot = string.Equals(fullPath.TrimEnd('\\'), driveInfo.Name.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
				}
			});
		}
		catch
		{
		}
		HeroDisk?.BeginBusy("Đang quét " + targetPath, "Chuẩn bị quét...");
		try
		{
			int num = 0;
			try
			{
				string root = targetPath;
				StorageToolsService.SpaceNode finalTree = await Task.Run(() => StorageToolsService.ScanSpaceTree(root, token, progress, (StorageToolsService.SpaceNode snap, StorageToolsService.ScanStats stats) =>
				{
					if (!token.IsCancellationRequested)
					{
						if (stats != null && heroGen == _diskHeroGen && HeroDisk != null)
						{
							int pct = ((isDriveRoot && driveUsed > 0) ? ((int)Math.Min(97.0, (double)stats.ScannedBytes * 100.0 / (double)driveUsed)) : ((int)Math.Min(95.0, 100.0 * (1.0 - Math.Exp((double)(-stats.ScannedFiles) / 150000.0)))));
							HeroDisk.UpdateStage(pct, stats.ScannedFiles.ToString("N0") + " tệp · " + StorageToolsService.FormatBytes(stats.ScannedBytes) + " · " + stats.CurrentFolder);
						}
						if (Interlocked.CompareExchange(ref _uiSnapPending, 1, 0) == 0)
						{
							Dispatcher.BeginInvoke((Action)(() =>
							{
								try
								{
									if (!token.IsCancellationRequested)
									{
										_sniffer.SetTree(snap, preserveViewPath: true);
									}
								}
								finally
								{
									Interlocked.Exchange(ref _uiSnapPending, 0);
								}
							}), DispatcherPriority.Background);
						}
					}
				}, 10000000, () => _diskFocusPath), token);
				if (token.IsCancellationRequested)
				{
					goto end_IL_021b;
				}
				_scanRunning = false;
				_sniffer.SetTree(finalTree, preserveViewPath: true);
				List<StorageToolsService.FolderUsage> list = StorageToolsService.ToFolderUsageList(finalTree);
				if (list.Count == 0)
				{
					list = await Task.Run(() => StorageToolsService.Analyze(root, token, progress), token);
				}
				DiskResults.ItemsSource = list;
				heroOk = true;
				Status($"Hoàn tất quét: {finalTree.FileCount:N0} tệp, {finalTree.FolderCount:N0} thư mục ({finalTree.SizeText}). Nhấp đúp vào khối bất kỳ để phóng to.");
				goto end_IL_0206;
				end_IL_021b:;
			}
			catch (OperationCanceledException ex)
			{
				if (ex is StorageToolsService.SpaceScanCanceledException { PartialTree: not null } ex2 && heroGen == _diskHeroGen)
				{
					_scanRunning = false;
					_sniffer.SetTree(ex2.PartialTree, preserveViewPath: true);
				}
				Status("Đã dừng quét theo yêu cầu. Bạn vẫn có thể phóng to xem các khối đã quét được.");
				goto end_IL_0206;
			}
			catch (Exception ex3)
			{
				ShowFluentAlert(this, "Quét dung lượng", "Không thể hoàn tất quét", ex3.Message);
				goto end_IL_0206;
			}
			end_IL_0206:;
		}
		finally
		{
			if (heroGen == _diskHeroGen)
			{
				_scanRunning = false;
				BtnAnalyze.IsEnabled = true;
			}
			if (HeroDisk != null && heroGen == _diskHeroGen)
			{
				await HeroDisk.EndBusyAsync(heroOk, "Đã quét xong");
				if (heroGen == _diskHeroGen)
				{
					HeroDisk.Title = heroTitle;
					HeroDisk.ActionIcon = null;
					UpdateDriveSummary(targetPath);
				}
			}
		}
	}

	private void DiskBack_Click(object sender, RoutedEventArgs e)
	{
		_sniffer.GoBack();
	}

	private void DiskForward_Click(object sender, RoutedEventArgs e)
	{
		_sniffer.GoForward();
	}

	private void DiskUp_Click(object sender, RoutedEventArgs e)
	{
		_sniffer.GoUp();
	}

	private void DiskHome_Click(object sender, RoutedEventArgs e)
	{
		_sniffer.GoHome();
	}

	private void DiskFilter_Click(object sender, RoutedEventArgs e)
	{
		_sniffer.FilterText = TxtDiskFilter.Text;
		Status(string.IsNullOrWhiteSpace(TxtDiskFilter.Text) ? "Đã hiển thị toàn bộ khối dung lượng." : ("Đang lọc theo: " + TxtDiskFilter.Text));
	}

	private void DiskFilterClear_Click(object sender, RoutedEventArgs e)
	{
		TxtDiskFilter.Text = "";
		_sniffer.FilterText = "";
		Status("Đã xóa bộ lọc dung lượng.");
	}

	private void ApplyQuickFilter(string filter, string desc)
	{
		TxtDiskFilter.Text = filter;
		_sniffer.FilterText = filter;
		Status("Đã áp dụng bộ lọc nhanh: " + desc);
	}

	private void Filter100M_Click(object sender, RoutedEventArgs e)
	{
		ApplyQuickFilter(">100MB", "Các tệp lớn hơn 100 MB");
	}

	private void Filter1G_Click(object sender, RoutedEventArgs e)
	{
		ApplyQuickFilter(">1GB", "Các tệp lớn hơn 1 GB");
	}

	private void FilterMedia_Click(object sender, RoutedEventArgs e)
	{
		ApplyQuickFilter("*.mp4; *.mkv; *.avi; *.mov; *.mp3; *.wav; *.flac; *.png; *.jpg; *.psd", "Video, Âm thanh & Hình ảnh");
	}

	private void FilterArchive_Click(object sender, RoutedEventArgs e)
	{
		ApplyQuickFilter("*.iso; *.zip; *.rar; *.7z; *.vhd; *.vhdx; *.exe; *.msi", "Bộ cài đặt, Ảnh đĩa ISO & File nén");
	}

	private void DepthMinus_Click(object sender, RoutedEventArgs e)
	{
		_sniffer.MaxDepth -= 1;
		TxtDepthLevel.Text = _sniffer.MaxDepth + " cấp";
	}

	private void DepthPlus_Click(object sender, RoutedEventArgs e)
	{
		_sniffer.MaxDepth += 1;
		TxtDepthLevel.Text = _sniffer.MaxDepth + " cấp";
	}

	private void ColorByType_Click(object sender, RoutedEventArgs e)
	{
		_sniffer.ColorByType = !_sniffer.ColorByType;
		BtnColorModeToggle.Content = (_sniffer.ColorByType ? "Màu: Theo loại tệp" : "Màu: Cổ điển");
	}

	private void ToggleDiskView_Click(object sender, RoutedEventArgs e)
	{
		_diskViewMode = (_diskViewMode + 1) % 3;
		Grid grid = PnlSnifferHost.Parent as Grid;
		FrameworkElement frameworkElement = DiskResults.Parent as FrameworkElement;
		if (grid != null && grid.RowDefinitions.Count >= 3 && frameworkElement != null)
		{
			RowDefinitionCollection rowDefinitions = grid.RowDefinitions;
			if (_diskViewMode == 0)
			{
				PnlSnifferHost.Visibility = Visibility.Visible;
				PnlDiskSplitGap.Visibility = Visibility.Visible;
				frameworkElement.Visibility = Visibility.Visible;
				rowDefinitions[0].MinHeight = 170.0;
				rowDefinitions[2].MinHeight = 190.0;
				rowDefinitions[0].Height = new GridLength(1.0, GridUnitType.Star);
				rowDefinitions[1].Height = GridLength.Auto;
				rowDefinitions[2].Height = new GridLength(1.0, GridUnitType.Star);
				BtnToggleDiskView.Content = "Hiển thị: Bản đồ + Bảng";
			}
			else if (_diskViewMode == 1)
			{
				PnlSnifferHost.Visibility = Visibility.Visible;
				PnlDiskSplitGap.Visibility = Visibility.Collapsed;
				frameworkElement.Visibility = Visibility.Collapsed;
				rowDefinitions[0].MinHeight = 0.0;
				rowDefinitions[2].MinHeight = 0.0;
				rowDefinitions[0].Height = new GridLength(1.0, GridUnitType.Star);
				rowDefinitions[1].Height = new GridLength(0.0);
				rowDefinitions[2].Height = new GridLength(0.0);
				BtnToggleDiskView.Content = "Hiển thị: Chỉ bản đồ";
			}
			else
			{
				PnlSnifferHost.Visibility = Visibility.Collapsed;
				PnlDiskSplitGap.Visibility = Visibility.Collapsed;
				frameworkElement.Visibility = Visibility.Visible;
				rowDefinitions[0].MinHeight = 0.0;
				rowDefinitions[2].MinHeight = 0.0;
				rowDefinitions[0].Height = new GridLength(0.0);
				rowDefinitions[1].Height = new GridLength(0.0);
				rowDefinitions[2].Height = new GridLength(1.0, GridUnitType.Star);
				BtnToggleDiskView.Content = "Hiển thị: Chỉ bảng";
			}
		}
	}

	private void DiskResults_DoubleClick(object sender, MouseButtonEventArgs e)
	{
		DependencyObject dependencyObject = e.OriginalSource as DependencyObject;
		while (dependencyObject != null && !(dependencyObject is DataGridRow))
		{
			dependencyObject = ((dependencyObject is Visual || dependencyObject is Visual3D) ? VisualTreeHelper.GetParent(dependencyObject) : LogicalTreeHelper.GetParent(dependencyObject));
		}
		if (dependencyObject == null)
		{
			return;
		}
		object selectedItem = DiskResults.SelectedItem;
		StorageToolsService.FolderUsage row = selectedItem as StorageToolsService.FolderUsage;
		if (row != null)
		{
			StorageToolsService.SpaceNode spaceNode = _sniffer.ViewNode?.Children?.FirstOrDefault((StorageToolsService.SpaceNode c) => string.Equals(c.FullPath, row.Path, StringComparison.OrdinalIgnoreCase));
			if (spaceNode != null && spaceNode.IsDirectory)
			{
				_sniffer.ZoomInto(spaceNode);
			}
			else
			{
				OpenDiskFolder_Click(sender, e);
			}
		}
	}

	private static void OpenFolder(string path)
	{
		if (File.Exists(path))
		{
			if (!ShellLaunch.SelectInExplorer(path))
			{
				throw new InvalidOperationException(L("Không mở được Explorer: " + path, "Could not open Explorer: " + path));
			}
			return;
		}
		if (!Directory.Exists(path))
		{
			throw new DirectoryNotFoundException(path);
		}
		if (ShellLaunch.OpenFolder(path))
		{
			return;
		}
		throw new InvalidOperationException(L("Không mở được Explorer: " + path, "Could not open Explorer: " + path));
	}

	private void OpenDiskFolder_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			OpenFolder((DiskResults.SelectedItem as StorageToolsService.FolderUsage)?.Path ?? _sniffer.SelectedNode?.FullPath ?? TxtDiskFolder.Text);
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Mở thư mục", "Không thể mở đường dẫn", ex.Message);
		}
	}

	private async void FindZalo_Click(object sender, RoutedEventArgs e)
	{
		CancellationToken token = StartScan(ref _zaloCts);
		ZaloResults.ItemsSource = null;
		BtnRecycleZalo.IsEnabled = false;
		Progress<string> progress = new Progress<string>(Status);
		int gen = ++_cleanHeroGen;
		string heroTitle = ((HeroClean != null) ? HeroClean.Title : "");
		bool ok = false;
		HeroClean?.BeginBusy("Đang quét sâu Zalo trên mọi ổ đĩa", "Chuẩn bị quét...");
		try
		{
			try
			{
				List<StorageToolsService.FolderUsage> list = await Task.Run(() => StorageToolsService.FindZalo(token, progress, (int p, string t) =>
				{
					HeroClean?.UpdateStage(p, t);
				}), token);
				if (token.IsCancellationRequested)
				{
					goto end_IL_00ea;
				}
				ZaloResults.ItemsSource = list;
				ok = true;
				int num = Enumerable.Count(list, (StorageToolsService.FolderUsage r) => r.Kind == null || !r.Kind.StartsWith("Thư mục con", StringComparison.Ordinal));
				string value = string.Join(", ", (from r in list
					where r.Kind == null || !r.Kind.StartsWith("Thư mục con", StringComparison.Ordinal)
					select (Path.GetPathRoot(r.Path) ?? "").TrimEnd('\\') into x
					where x.Length > 0
					select x).Distinct(StringComparer.OrdinalIgnoreCase));
				Status((num == 0) ? "Đã quét sâu mọi ổ cứng nhưng không thấy thư mục Zalo nào. Zalo có thể chưa cài hoặc lưu ở ổ rời / ổ mạng." : $"Tìm thấy {num} nơi chứa dữ liệu Zalo trên ổ {value} (tổng {StorageToolsService.FormatBytes(StorageToolsService.SumTopLevel(list))}). Dòng có ký hiệu › là thư mục con nặng nhất. Chỉ 'Zalo Received Files' mới chuyển được vào Thùng rác.");
				goto end_IL_00e4;
				end_IL_00ea:;
			}
			catch (OperationCanceledException)
			{
				Status("Đã hủy quét Zalo.");
				goto end_IL_00e4;
			}
			catch (Exception ex2)
			{
				ShowFluentAlert(this, "Quét Zalo", "Quét Zalo gặp lỗi", ex2.Message);
				goto end_IL_00e4;
			}
			end_IL_00e4:;
		}
		finally
		{
			if (HeroClean != null && gen == _cleanHeroGen)
			{
				await HeroClean.EndBusyAsync(ok, "Đã quét xong Zalo");
				if (gen == _cleanHeroGen)
				{
					HeroClean.Title = heroTitle;
					HeroClean.ActionIcon = null;
					HeroClean.Kind = HeroKind.Idle;
					HeroClean.StatusLine = Status_ZaloHero(ok);
				}
			}
		}
	}

	private string Status_ZaloHero(bool ok)
	{
		if (!ok)
		{
			return "Quét Zalo chưa hoàn tất.";
		}
		return "Đã quét sâu Zalo — xem kết quả bên dưới.";
	}

	private void ZaloSelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		StorageToolsService.FolderUsage folderUsage = ZaloResults.SelectedItem as StorageToolsService.FolderUsage;
		BtnRecycleZalo.IsEnabled = folderUsage != null && StorageToolsService.IsReceivedFiles(folderUsage.Path) && !folderUsage.Incomplete;
	}

	private void OpenZalo_Click(object sender, RoutedEventArgs e)
	{
		if (!(ZaloResults.SelectedItem is StorageToolsService.FolderUsage folderUsage))
		{
			ShowFluentAlert(this, "Mở vị trí Zalo", "Chưa chọn mục", "Hãy chọn một thư mục Zalo trong danh sách bên dưới.", isWarning: false);
			return;
		}
		try
		{
			OpenFolder(folderUsage.Path);
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Mở vị trí Zalo", "Lỗi mở thư mục", ex.Message);
		}
	}

	private async void RecycleZalo_Click(object sender, RoutedEventArgs e)
	{
		if (!(ZaloResults.SelectedItem is StorageToolsService.FolderUsage folderUsage) || !StorageToolsService.IsReceivedFiles(folderUsage.Path) || folderUsage.Incomplete || !Directory.Exists(folderUsage.Path))
		{
			return;
		}
		string bodyText = "Đường dẫn: " + folderUsage.Path + "\nDung lượng: " + folderUsage.Size + "\n\nToàn bộ thư mục tệp Zalo đã nhận sẽ được chuyển vào Thùng rác Windows. Hãy sao lưu tệp quan trọng và đóng Zalo trước khi tiếp tục. Không xóa dữ liệu tin nhắn nội bộ.";
		if (!ShowFluentConfirm(this, "Xác nhận lần 1 — Dọn tệp Zalo đã nhận", "Chuyển thư mục Zalo Received Files vào Thùng rác", bodyText, "Tiếp tục bước 2", isDanger: true) || new ConfirmDeleteWindow
		{
			Owner = this
		}.ShowDialog() != true || !ConfirmIfNoRecycleBin(this, folderUsage.Path, out var permanent))
		{
			return;
		}
		BtnRecycleZalo.IsEnabled = false;
		Status("Đang yêu cầu Windows chuyển thư mục đã nhận vào Thùng rác...");
		try
		{
			string path = folderUsage.Path;
			using (ActivityScope())
			{
				await RunStaAsync(() =>
				{
					if (!StorageToolsService.IsReceivedFiles(path) || !Directory.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
					{
						throw new InvalidOperationException("Thư mục không còn hợp lệ hoặc là đường dẫn liên kết.");
					}
					FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, permanent ? RecycleOption.DeletePermanently : RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
				});
				ZaloResults.ItemsSource = null;
				Status(permanent ? L("Đã xóa vĩnh viễn tệp Zalo đã nhận (ổ không có Thùng rác).", "Permanently deleted Zalo received files (drive has no Recycle Bin).") : "Đã chuyển tệp Zalo đã nhận vào Thùng rác Windows.");
			}
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Dọn Zalo", "Không thể chuyển thư mục vào Thùng rác", ex.Message);
		}
	}

	internal static bool ConfirmIfNoRecycleBin(Window owner, string path, out bool permanent)
	{
		permanent = !DuplicateFinderService.HasRecycleBin(path);
		if (!permanent)
		{
			return true;
		}
		return ToolsFluentDialog.ShowConfirm(owner, L("Ổ không có Thùng rác", "Drive has no Recycle Bin"), L("Mục này sẽ bị XÓA VĨNH VIỄN", "This item will be DELETED PERMANENTLY"), L("Đường dẫn: " + path + "\n\nỔ này (USB, thẻ nhớ, ổ mạng…) không có Thùng rác Windows. Nếu tiếp tục, dữ liệu sẽ bị xóa vĩnh viễn và KHÔNG thể khôi phục.", "Path: " + path + "\n\nThis drive (USB, memory card, network drive…) has no Windows Recycle Bin. If you continue, the data will be deleted permanently and CANNOT be restored."), L("Xóa vĩnh viễn", "Delete Permanently"), isDanger: true);
	}

	internal static Task RunStaAsync(Action action)
	{
		TaskCompletionSource<bool> tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		Thread thread = new Thread(() =>
		{
			try
			{
				action();
				tcs.TrySetResult(result: true);
			}
			catch (Exception exception)
			{
				tcs.TrySetException(exception);
			}
		});
		thread.IsBackground = true;
		thread.SetApartmentState(ApartmentState.STA);
		thread.Start();
		return tcs.Task;
	}

	private async void PreviewTemp_Click(object sender, RoutedEventArgs e)
	{
		StorageToolsService.TempScanOptions options = ReadTempScanOptions();
		if (options.Groups == StorageToolsService.TempScanGroup.None)
		{
			Status(L("Hãy chọn ít nhất một nguồn quét.", "Choose at least one scan source."));
			return;
		}
		CancellationToken token = StartScan(ref _tempCts);
		BtnCleanTemp.IsEnabled = false;
		_tempPreview = null;
		int mode = ((NavTempAll.IsChecked == true) ? 1 : ((NavTempOld.IsChecked == true) ? 2 : ((NavTempDay.IsChecked == true) ? 3 : ((NavTempMonth.IsChecked == true) ? 4 : 0))));
		UserPrefs.Current.Set("clean.temp_age", (long)mode);
		Status("Đang quét các thư mục tệp tạm và bộ nhớ đệm (không xóa)...");
		int gen = ++_cleanHeroGen;
		string heroTitle = ((HeroClean != null) ? HeroClean.Title : "");
		bool ok = false;
		HeroClean?.BeginBusy("Đang quét rác hệ thống", "Chuẩn bị quét...");
		try
		{
			try
			{
				StorageToolsService.TempPreview tempPreview = await Task.Run(() => StorageToolsService.PreviewTempByMode(token, mode, (int p, string t) =>
				{
					HeroClean?.UpdateStage(p, t);
				}, options), token);
				if (token.IsCancellationRequested)
				{
					goto end_IL_0199;
				}
				_tempPreview = tempPreview;
				ok = true;
				TxtTempPreview.Text = BuildTempSummary(tempPreview);
				BtnCleanTemp.IsEnabled = tempPreview.EligibleFiles.Count > 0;
				if (HeroClean != null)
				{
					HeroClean.Kind = ((tempPreview.EligibleFiles.Count > 0) ? HeroKind.Partial : HeroKind.Locked);
					HeroClean.StatusLine = $"Tìm thấy {tempPreview.EligibleFiles.Count:N0} tệp rác · {StorageToolsService.FormatBytes(tempPreview.Bytes)}";
					HeroClean.LiveText = "TRỰC TIẾP · vừa quét lúc " + DateTime.Now.ToString("HH:mm:ss");
					HeroClean.Percent = 100.0;
				}
				Status($"Đã quét xong: {tempPreview.EligibleFiles.Count:N0} tệp ({StorageToolsService.FormatBytes(tempPreview.Bytes)}). Chưa xóa bất kỳ tệp nào.");
				goto end_IL_0193;
				end_IL_0199:;
			}
			catch (OperationCanceledException)
			{
				Status("Đã hủy quét Temp.");
				goto end_IL_0193;
			}
			catch (Exception ex2)
			{
				ShowFluentAlert(this, "Quét tệp tạm", "Không thể quét Temp", ex2.Message);
				goto end_IL_0193;
			}
			end_IL_0193:;
		}
		finally
		{
			if (HeroClean != null && gen == _cleanHeroGen)
			{
				HeroKind keepKind = HeroClean.Kind;
				string keepStatus = HeroClean.StatusLine;
				await HeroClean.EndBusyAsync(ok, "Đã quét xong rác");
				if (gen == _cleanHeroGen)
				{
					HeroClean.Title = heroTitle;
					HeroClean.ActionIcon = null;
					if (ok)
					{
						HeroClean.Kind = keepKind;
						HeroClean.StatusLine = keepStatus;
					}
					else
					{
						HeroClean.Kind = HeroKind.Idle;
						HeroClean.StatusLine = "Quét chưa hoàn tất.";
					}
				}
			}
		}
	}

	private System.Windows.Controls.CheckBox[] TempScanPrefChecks()
	{
		return new System.Windows.Controls.CheckBox[12]
		{
			ChkScanTemp, ChkScanBrowser, ChkScanGraphics, ChkScanWinCache, ChkScanCrash, ChkScanUpdate, ChkScanApps, ChkScanLogs, ChkSkipInstallers, ChkSkipLogs,
			ChkSkipRecent, ChkSkipBrowsers
		};
	}

	private System.Windows.Controls.RadioButton[] TempAgeRadios()
	{
		return new System.Windows.Controls.RadioButton[5] { NavTempSafe, NavTempAll, NavTempOld, NavTempDay, NavTempMonth };
	}

	private void LoadTempScanPrefs()
	{
		try
		{
			System.Windows.Controls.CheckBox[] array = TempScanPrefChecks();
			if (TempScanPrefs.TryDecode(AppSettings.TempScanPrefs, array.Length, out var checks, out var minSizeIndex, out var terms))
			{
				for (int i = 0; i < array.Length; i++)
				{
					array[i].IsChecked = checks[i];
				}
				if (minSizeIndex < CmbSkipMinSize.Items.Count)
				{
					CmbSkipMinSize.SelectedIndex = minSizeIndex;
				}
				TxtSkipTerms.Text = terms;
			}
			System.Windows.Controls.RadioButton[] array2 = TempAgeRadios();
			long num = UserPrefs.Current.Get("clean.temp_age", -1L);
			if (num >= 0 && num < array2.Length)
			{
				array2[(int)num].IsChecked = true;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Tools.LoadTempScanPrefs", ex);
		}
	}

	private StorageToolsService.TempScanOptions ReadTempScanOptions()
	{
		AppSettings.TempScanPrefs = TempScanPrefs.Encode((from c in TempScanPrefChecks()
			select c.IsChecked == true).ToArray(), CmbSkipMinSize.SelectedIndex, TxtSkipTerms.Text);
		StorageToolsService.TempScanGroup g = StorageToolsService.TempScanGroup.None;
		Add(ChkScanTemp, StorageToolsService.TempScanGroup.TempFiles);
		Add(ChkScanBrowser, StorageToolsService.TempScanGroup.Browser);
		Add(ChkScanGraphics, StorageToolsService.TempScanGroup.Graphics);
		Add(ChkScanWinCache, StorageToolsService.TempScanGroup.WindowsCache);
		Add(ChkScanCrash, StorageToolsService.TempScanGroup.CrashReports);
		Add(ChkScanUpdate, StorageToolsService.TempScanGroup.WindowsUpdate);
		Add(ChkScanApps, StorageToolsService.TempScanGroup.AppCache);
		Add(ChkScanLogs, StorageToolsService.TempScanGroup.WindowsLogs);
		long.TryParse((CmbSkipMinSize.SelectedItem as ComboBoxItem)?.Tag as string, out var result);
		StorageToolsService.TempScanOptions tempScanOptions = new StorageToolsService.TempScanOptions();
		tempScanOptions.Groups = g;
		tempScanOptions.MinBytes = result;
		tempScanOptions.SkipAccessedWithinHours = ((ChkSkipRecent.IsChecked == true) ? 24 : 0);
		tempScanOptions.SkipInstallers = ChkSkipInstallers.IsChecked == true;
		tempScanOptions.SkipLogs = ChkSkipLogs.IsChecked == true;
		tempScanOptions.SkipRunningBrowsers = ChkSkipBrowsers.IsChecked == true;
		tempScanOptions.ExcludeTerms = (from t in (TxtSkipTerms.Text ?? "").Split(new char[2] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries)
			select t.Trim() into t
			where t.Length > 0
			select t).ToList();
		return tempScanOptions;
		void Add(System.Windows.Controls.CheckBox c, StorageToolsService.TempScanGroup v)
		{
			if (c.IsChecked == true)
			{
				g |= v;
			}
		}
	}

	private static string BuildTempSummary(StorageToolsService.TempPreview r)
	{
		List<StorageToolsService.TempCategoryGroup> list = StorageToolsService.GroupTempCategories(r.Categories);
		int count = r.EligibleFiles.Count;
		int count2 = list.Count;
		string value = F(r.Bytes);
		List<string> list2 = new List<string> { L($"TỔNG CỘNG: {value} · {count:N0} tệp · {count2} nhóm", $"TOTAL: {value} · {count:N0} files · {count2} groups") + (r.Incomplete ? L(" (quét chưa đầy đủ)", " (scan incomplete)") : "") };
		try
		{
			string root = Path.GetPathRoot(Environment.SystemDirectory);
			DriveInfo driveInfo = new DriveInfo(root);
			long num = ((r.EligibleFiles.Count == 0) ? 0 : r.Categories.Where((StorageToolsService.TempCategoryItem c) => (c.Path ?? "").StartsWith(root, StringComparison.OrdinalIgnoreCase)).Sum((StorageToolsService.TempCategoryItem c) => c.Bytes));
			string value2 = root.TrimEnd('\\');
			string value3 = F(driveInfo.AvailableFreeSpace);
			string value4 = F(driveInfo.TotalSize);
			string value5 = F(driveInfo.AvailableFreeSpace + num);
			list2.Add(L($"Ổ {value2}: đang trống {value3} / {value4} · dọn xong trống khoảng {value5}", $"Drive {value2}: {value3} free of {value4} · about {value5} free after cleaning"));
		}
		catch (Exception ex)
		{
			Diag.Silent("Tools.TempSummary", ex);
		}
		if (r.LargestFile != null)
		{
			string fileName = Path.GetFileName(r.LargestFile);
			string value6 = F(r.LargestBytes);
			list2.Add(L($"Tệp lớn nhất: {fileName} ({value6})", $"Largest file: {fileName} ({value6})"));
		}
		if (r.OldestWriteUtc != DateTime.MaxValue)
		{
			string text = r.OldestWriteUtc.ToLocalTime().ToString("dd/MM/yyyy");
			list2.Add(L("Tệp cũ nhất: " + text, "Oldest file: " + text));
		}
		string text2 = r.Duration.TotalSeconds.ToString("0.0");
		list2.Add(L("Thời gian quét: " + text2 + " giây", "Scan time: " + text2 + " s"));
		if (r.SkippedByAgeFiles > 0)
		{
			string value7 = r.SkippedByAgeFiles.ToString("N0");
			string value8 = F(r.SkippedByAgeBytes);
			list2.Add(L($"Giữ lại vì còn mới: {value7} tệp ({value8})", $"Kept because too recent: {value7} files ({value8})"));
		}
		if (r.SkippedByOptionFiles > 0)
		{
			string value9 = r.SkippedByOptionFiles.ToString("N0");
			string value10 = F(r.SkippedByOptionBytes);
			list2.Add(L($"Bỏ qua theo tùy chọn: {value9} tệp ({value10})", $"Skipped by your options: {value9} files ({value10})"));
		}
		if (r.SkippedBrowsers.Count > 0)
		{
			string text3 = string.Join(", ", r.SkippedBrowsers);
			list2.Add(L("Bỏ qua vì đang mở: " + text3, "Skipped because open: " + text3));
		}
		foreach (StorageToolsService.TempCategoryGroup item in list)
		{
			string value11 = LanguageManager.Translate(item.Category);
			string sizeText = item.SizeText;
			string value12 = item.Files.ToString("N0");
			string value13 = ((r.Bytes > 0) ? (100.0 * (double)item.Bytes / (double)r.Bytes) : 0.0).ToString("0.#");
			list2.Add(L($"• {value11}: {sizeText} · {value12} tệp · {value13}%", $"• {value11}: {sizeText} · {value12} files · {value13}%"));
		}
		return string.Join("\n", list2);
		static string F(long b)
		{
			return StorageToolsService.FormatBytes(b);
		}
	}

	private static string TempSkipText(StorageToolsService.TempCleanResult r)
	{
		List<string> list = new List<string>();
		foreach (KeyValuePair<StorageToolsService.TempSkipReason, int> item in r.Skips.OrderBy((KeyValuePair<StorageToolsService.TempSkipReason, int> k) => k.Key))
		{
			int value = item.Value;
			List<string> list2 = list;
			list2.Add(item.Key switch
			{
				StorageToolsService.TempSkipReason.InUse => L($"{value:N0} đang mở/bị khóa", $"{value:N0} in use/locked"), 
				StorageToolsService.TempSkipReason.AccessDenied => L($"{value:N0} thiếu quyền", $"{value:N0} access denied"), 
				StorageToolsService.TempSkipReason.Gone => L($"{value:N0} đã biến mất", $"{value:N0} already gone"), 
				StorageToolsService.TempSkipReason.ChangedSinceScan => L($"{value:N0} đã đổi từ lúc quét", $"{value:N0} changed since the scan"), 
				StorageToolsService.TempSkipReason.LinkChanged => L($"{value:N0} thành liên kết/junction sau lúc xem trước", $"{value:N0} became a link/junction after the preview"), 
				StorageToolsService.TempSkipReason.OutsideScope => L($"{value:N0} ngoài phạm vi an toàn", $"{value:N0} outside the safe scope"), 
				_ => L($"{value:N0} lỗi khác", $"{value:N0} other errors"), 
			});
		}
		return string.Join(" · ", list);
	}

	private async void CleanTemp_Click(object sender, RoutedEventArgs e)
	{
		if (_tempPreview == null || _tempPreview.EligibleFiles.Count == 0)
		{
			return;
		}
		StorageToolsService.TempPreview tempPreview = _tempPreview;
		if (_tempPreview.Categories.Count > 1)
		{
			List<StorageToolsService.TempCategoryGroup> cats = StorageToolsService.GroupTempCategories(_tempPreview.Categories);
			CheckListDialog checkListDialog = new CheckListDialog(this, L("Chọn nhóm cần dọn", "Choose groups to clean"), L("Bỏ tích nhóm muốn GIỮ LẠI (vd giữ Minidump / Báo cáo lỗi Windows nếu còn cần chẩn đoán màn hình xanh, lỗi ứng dụng).", "Untick the groups you want to KEEP (e.g. keep Minidump / Windows Error Reporting if you still need them to diagnose crashes)."), cats.Select((StorageToolsService.TempCategoryGroup c) => (LanguageManager.Translate(c.Category), L($"{c.Files:N0} tệp · {c.SizeText} · {c.Paths.Count} thư mục", $"{c.Files:N0} files · {c.SizeText} · {c.Paths.Count} folders"))).ToList(), L("Tiếp tục", "Continue"), preCheckAll: true);
			if (checkListDialog.ShowDialog() != true)
			{
				return;
			}
			tempPreview = StorageToolsService.FilterCategories(_tempPreview, checkListDialog.SelectedIndices.SelectMany((int i) => cats[i].Paths));
			if (tempPreview.EligibleFiles.Count == 0)
			{
				return;
			}
		}
		string bodyText = $"Số lượng: {tempPreview.EligibleFiles.Count:N0} tệp tạm\nDung lượng giải phóng dự kiến: {StorageToolsService.FormatBytes(tempPreview.Bytes)}" + "\n\nCác tệp đang được sử dụng bởi ứng dụng khác sẽ tự động được bỏ qua an toàn. Không can thiệp dữ liệu cá nhân hay Zalo.";
		if (!ShowFluentConfirm(this, "Xác nhận dọn sạch tệp rác Temp", "Xóa vĩnh viễn các tệp tạm đã duyệt", bodyText, "Xóa tệp rác ngay", isDanger: true))
		{
			return;
		}
		CancellationToken token = StartScan(ref _tempCts);
		BtnCleanTemp.IsEnabled = false;
		int gen = ++_cleanHeroGen;
		string heroTitle = ((HeroClean != null) ? HeroClean.Title : "");
		bool ok = false;
		HeroClean?.BeginBusy("Đang dọn tệp rác", "Chuẩn bị xóa...");
		try
		{
			StorageToolsService.TempPreview snapshot = tempPreview;
			StorageToolsService.TempCleanResult tempCleanResult = await Task.Run(() => StorageToolsService.DeletePreviewedTemp(snapshot, token, (int p, string t) =>
			{
				HeroClean?.UpdateStage(p, t);
			}), token);
			_tempPreview = null;
			ok = true;
			string text = StorageToolsService.FormatBytes(tempCleanResult.Bytes);
			TxtTempPreview.Text = L($"✓ Đã dọn {tempCleanResult.Deleted:N0} tệp (giải phóng {text}).", $"✓ Cleaned {tempCleanResult.Deleted:N0} files (freed {text}).") + ((tempCleanResult.Skipped > 0) ? ("\n" + L($"Bỏ qua {tempCleanResult.Skipped:N0} tệp: {TempSkipText(tempCleanResult)}", $"Skipped {tempCleanResult.Skipped:N0} files: {TempSkipText(tempCleanResult)}")) : "");
			if (HeroClean != null)
			{
				HeroClean.Kind = HeroKind.Locked;
				HeroClean.StatusLine = TxtTempPreview.Text;
				HeroClean.LiveText = "TRỰC TIẾP · vừa dọn lúc " + DateTime.Now.ToString("HH:mm:ss");
				HeroClean.Percent = 100.0;
			}
			Status(L("Đã giải phóng " + text + " từ các thư mục tạm.", "Freed " + text + " from temp folders."));
		}
		catch (OperationCanceledException)
		{
			Status("Đã hủy quá trình dọn Temp; một số tệp có thể đã được xóa.");
		}
		catch (Exception ex2)
		{
			ShowFluentAlert(this, "Dọn tệp tạm", "Dọn Temp gặp lỗi", ex2.Message);
		}
		finally
		{
			if (HeroClean != null && gen == _cleanHeroGen)
			{
				HeroKind keepKind = HeroClean.Kind;
				string keepStatus = HeroClean.StatusLine;
				await HeroClean.EndBusyAsync(ok, "Đã dọn xong");
				if (gen == _cleanHeroGen)
				{
					HeroClean.Title = heroTitle;
					HeroClean.ActionIcon = null;
					if (ok)
					{
						HeroClean.Kind = keepKind;
						HeroClean.StatusLine = keepStatus;
					}
					else
					{
						HeroClean.Kind = HeroKind.Idle;
						HeroClean.StatusLine = "Dọn chưa hoàn tất.";
					}
				}
			}
		}
	}

	private void OpenSaver_Click(object sender, RoutedEventArgs e)
	{
		if (NavSaver != null)
		{
			NavSaver.IsChecked = true;
		}
	}

	private void InitInlineSaverCombos()
	{
		try
		{
			_saverSuppressEvents = true;
			if (CmbSaverBoostDc != null && CmbSaverBoostDc.Items.Count == 0)
			{
				foreach (var boostModeOption in BatteryPowerService.BoostModeOptions)
				{
					CmbSaverBoostDc.Items.Add(new ComboBoxItem
					{
						Tag = boostModeOption.Mode,
						Content = L(boostModeOption.LabelVi, boostModeOption.LabelEn)
					});
					CmbSaverBoostAc.Items.Add(new ComboBoxItem
					{
						Tag = boostModeOption.Mode,
						Content = L(boostModeOption.LabelVi, boostModeOption.LabelEn)
					});
				}
			}
			if (CmbSaverThreshold == null || CmbSaverThreshold.Items.Count != 0)
			{
				return;
			}
			foreach (var energySaverThresholdOption in BatteryPowerService.EnergySaverThresholdOptions)
			{
				CmbSaverThreshold.Items.Add(new ComboBoxItem
				{
					Tag = energySaverThresholdOption.Percent,
					Content = L(energySaverThresholdOption.LabelVi, energySaverThresholdOption.LabelEn)
				});
			}
		}
		catch
		{
		}
		finally
		{
			_saverSuppressEvents = false;
		}
	}

	private static void SelectInlineBoostCombo(System.Windows.Controls.ComboBox box, ProcessorBoostMode mode)
	{
		if (box == null)
		{
			return;
		}
		for (int i = 0; i < box.Items.Count; i++)
		{
			if (box.Items[i] is ComboBoxItem { Tag: var tag } && tag is ProcessorBoostMode processorBoostMode && processorBoostMode == mode)
			{
				box.SelectedIndex = i;
				return;
			}
		}
		if (box.Items.Count > 0)
		{
			box.SelectedIndex = 0;
		}
	}

	private static ProcessorBoostMode GetInlineBoostMode(System.Windows.Controls.ComboBox box, ProcessorBoostMode fallback)
	{
		if (box?.SelectedItem is ComboBoxItem { Tag: var tag } && tag is ProcessorBoostMode)
		{
			return (ProcessorBoostMode)tag;
		}
		return fallback;
	}

	private void SelectInlineThresholdCombo(int percent)
	{
		if (CmbSaverThreshold == null)
		{
			return;
		}
		for (int i = 0; i < CmbSaverThreshold.Items.Count; i++)
		{
			if (CmbSaverThreshold.Items[i] is ComboBoxItem { Tag: var tag } && tag is int num && num == percent)
			{
				CmbSaverThreshold.SelectedIndex = i;
				return;
			}
		}
		if (CmbSaverThreshold.Items.Count > 0)
		{
			CmbSaverThreshold.SelectedIndex = 0;
		}
	}

	private int GetInlineThresholdValue()
	{
		if (CmbSaverThreshold?.SelectedItem is ComboBoxItem { Tag: var tag } && tag is int)
		{
			return (int)tag;
		}
		return 100;
	}

	private (int Low, int Reserve, int Crit) ReadInlineCustomPercentages()
	{
		int val = (int.TryParse(TxtSaverLowPct?.Text?.Trim(), out var result) ? result : 25);
		int val2 = (int.TryParse(TxtSaverReservePct?.Text?.Trim(), out var result2) ? result2 : 24);
		int val3 = (int.TryParse(TxtSaverCritPct?.Text?.Trim(), out var result3) ? result3 : 20);
		val3 = Math.Max(3, Math.Min(80, val3));
		val = Math.Max(val3 + 2, Math.Min(95, val));
		val2 = Math.Max(val3, Math.Min(val, val2));
		return (Low: val, Reserve: val2, Crit: val3);
	}

	private async Task ReloadInlineSaverStateAsync()
	{
		_ = 2;
		try
		{
			InitInlineSaverCombos();
			BatteryPowerState st = await Task.Run(() => BatteryPowerService.GetState());
			if (st == null)
			{
				return;
			}
			_saverSuppressEvents = true;
			try
			{
				if (SwSaverTurbo != null)
				{
					SwSaverTurbo.IsChecked = st.IsTurboDisabledOnBattery;
				}
				SelectInlineBoostCombo(CmbSaverBoostDc, st.BoostOnBattery);
				SelectInlineBoostCombo(CmbSaverBoostAc, st.BoostPluggedIn);
				if (TxtSaverTurboBadge != null)
				{
					TxtSaverTurboBadge.Text = (st.BoostSettingUnlocked ? "Đã mở khóa tùy chọn ẩn" : "Tùy chọn ẩn của Windows");
				}
				if (TxtSaverTurboSwitchLabel != null)
				{
					TxtSaverTurboSwitchLabel.Text = (st.IsTurboDisabledOnBattery ? "Đã tắt · mát & bền pin" : "Đang bật · nóng hơn");
				}
				int energySaverThresholdDc = st.EnergySaverThresholdDc;
				if (SwSaverEnergy != null)
				{
					SwSaverEnergy.IsChecked = energySaverThresholdDc > 0;
				}
				SelectInlineThresholdCombo(energySaverThresholdDc);
				if (ChkSaverBrightness != null)
				{
					ChkSaverBrightness.IsChecked = st.LowerBrightnessOnSaver;
				}
				if (ScreenDimRow != null)
				{
					await ScreenDimRow.ReloadAsync();
				}
				if (SwSaverLowBat != null)
				{
					SwSaverLowBat.IsChecked = st.LowBatteryNotificationOptimized;
				}
				if (TxtSaverLowBatBadge != null)
				{
					TxtSaverLowBatBadge.Text = (st.LowBatteryNotificationOptimized ? $"✓ Báo {st.LowBatteryLevelDc}% · ngủ đông {st.CriticalBatteryLevelDc}%" : $"Mặc định Windows ({st.LowBatteryLevelDc}% / {st.CriticalBatteryLevelDc}%)");
				}
				UpdateSaverOverview(st);
				if (st.LowBatteryNotificationOptimized)
				{
					if (TxtSaverLowPct != null)
					{
						TxtSaverLowPct.Text = st.LowBatteryLevelDc.ToString();
					}
					if (TxtSaverReservePct != null)
					{
						TxtSaverReservePct.Text = st.ReserveBatteryLevelDc.ToString();
					}
					if (TxtSaverCritPct != null)
					{
						TxtSaverCritPct.Text = st.CriticalBatteryLevelDc.ToString();
					}
				}
				if (TxtSaverLowBatStatus != null)
				{
					TxtSaverLowBatStatus.Text = (st.LowBatteryNotificationOptimized ? $"Đang áp dụng: nhắc sạc {st.LowBatteryLevelDc}% · dự trữ {st.ReserveBatteryLevelDc}% · tự ngủ đông {st.CriticalBatteryLevelDc}%" : $"Đang là mặc định Windows: nhắc sạc {st.LowBatteryLevelDc}% · cạn còn {st.CriticalBatteryLevelDc}%");
				}
				if (HeroSaver != null)
				{
					bool flag = st.IsTurboDisabledOnBattery && st.EnergySaverThresholdDc > 0 && st.LowBatteryNotificationOptimized;
					bool flag2 = st.IsTurboDisabledOnBattery || st.EnergySaverThresholdDc >= 50 || st.LowBatteryNotificationOptimized;
					HeroSaver.Kind = (flag ? HeroKind.Locked : ((!flag2) ? HeroKind.Open : HeroKind.Partial));
					HeroBanner heroSaver = HeroSaver;
					string title;
					if (flag)
					{
						title = "Đã tối ưu Tiết kiệm pin & Bảo vệ pin toàn diện";
					}
					else
					{
						title = (flag2 ? "Đang bật một phần chế độ Tiết kiệm pin" : "Đang ở cấu hình Nguồn mặc định của Windows");
					}
					heroSaver.Title = title;
					HeroSaver.StatusLine = BatteryPowerService.FormatSummaryText(st);
					HeroSaver.LiveText = "TRỰC TIẾP · " + DateTime.Now.ToString("HH:mm:ss");
				}
			}
			finally
			{
				_saverSuppressEvents = false;
			}
			await LoadPowerStorageTweaksStateAsync();
		}
		catch
		{
		}
	}

	private void ShowInlineSaverReport(string text, bool isSuccess = true)
	{
		if (PnlSaverReport != null && TxtSaverReport != null)
		{
			PnlSaverReport.Visibility = Visibility.Visible;
			TxtSaverReport.Text = text;
			TxtSaverReport.Foreground = new SolidColorBrush(isSuccess ? Color.FromRgb(4, 120, 87) : Color.FromRgb(180, 83, 9));
		}
		Status(text.Replace("\n", " · "));
	}

	private async void SaverRefresh_Click(object sender, RoutedEventArgs e)
	{
		using (ActivityScope())
		{
			await ReloadInlineSaverStateAsync();
			ShowInlineSaverReport("✓ Đã đọc lại trạng thái thực tế từ Power Plan và Registry 64-bit.");
		}
	}

	private void SaverOpenPowerCfg_Click(object sender, RoutedEventArgs e)
	{
		BatteryPowerService.OpenWindowsPowerOptionsDialog();
		Status("Đã mở hộp thoại Windows Power Options (Advanced Settings).");
	}

	private async Task SaverPresetFailedAsync(Exception ex, string vi, string en)
	{
		Diag.Log("Saver", "Error", vi + ": " + Diag.Reason(ex), ex);
		try
		{
			if (HeroSaver != null && HeroSaver.IsBusy)
			{
				await HeroSaver.EndBusyAsync(success: false, L(vi, en));
			}
		}
		catch
		{
		}
		ShowInlineSaverReport("⚠ " + L(vi + ": " + ex.Message, en + ": " + ex.Message), isSuccess: false);
		await ReloadInlineSaverStateAsync();
	}

	private void SaverRevertIgnoredClick(object sender)
	{
		if (sender is ToggleButton toggleButton)
		{
			_saverSuppressEvents = true;
			toggleButton.IsChecked = toggleButton.IsChecked != true;
			_saverSuppressEvents = false;
			Status(L("Đang áp dụng thao tác trước — vui lòng đợi xong rồi bấm lại.", "Still applying the previous action — please wait, then try again."));
		}
	}

	private bool SaverInlineBlocked(object sender)
	{
		if (_saverBusy)
		{
			if (sender is ToggleButton)
			{
				SaverRevertIgnoredClick(sender);
			}
			return true;
		}
		if (!NewPcBlocks())
		{
			return false;
		}
		if (sender is ToggleButton toggleButton)
		{
			_saverSuppressEvents = true;
			toggleButton.IsChecked = toggleButton.IsChecked != true;
			_saverSuppressEvents = false;
		}
		else if (sender is System.Windows.Controls.ComboBox)
		{
			ReloadInlineSaverStateAsync();
		}
		return true;
	}

	private async void SaverPresetRecommended_Click(object sender, RoutedEventArgs e)
	{
		if (_saverBusy || NewPcBlocks())
		{
			return;
		}
		_saverBusy = true;
		try
		{
			HeroSaver?.BeginBusy("Đang áp dụng Chế độ 1: Tối ưu toàn diện (Khuyên dùng)...", "Mở khóa Reg & cấu hình Power Plan...");
			BatteryPowerService.OneClickOptimizationReport report = await Task.Run(() => BatteryPowerService.RunOneClickOptimization());
			await ReloadInlineSaverStateAsync();
			StringBuilder stringBuilder = new StringBuilder();
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder3 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(66, 2, stringBuilder2);
			handler.AppendLiteral("✓ Đã áp dụng [Chế độ 1: Tối ưu toàn diện] (");
			handler.AppendFormatted(report.SuccessCount);
			handler.AppendLiteral("/");
			handler.AppendFormatted(report.Steps.Count);
			handler.AppendLiteral(" hạng mục thành công):");
			stringBuilder3.AppendLine(ref handler);
			foreach (BatteryPowerService.OneClickStepReport step in report.Steps)
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder4 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(6, 2, stringBuilder2);
				handler.AppendLiteral("  • ");
				handler.AppendFormatted(step.Title);
				handler.AppendLiteral(": ");
				handler.AppendFormatted(step.Success ? "Thành công" : ("Lỗi - " + step.ErrorMessage));
				stringBuilder4.AppendLine(ref handler);
			}
			ShowInlineSaverReport(stringBuilder.ToString().TrimEnd(), report.AllSucceeded);
			if (HeroSaver != null)
			{
				await HeroSaver.EndBusyAsync(report.AllSucceeded, "Đã áp dụng Tối ưu toàn diện");
			}
			await ReloadInlineSaverStateAsync();
		}
		catch (Exception ex)
		{
			await SaverPresetFailedAsync(ex, "Không áp dụng được Chế độ 1: Tối ưu toàn diện", "Could not apply Mode 1: Full optimization");
		}
		finally
		{
			_saverBusy = false;
		}
	}

	private async void SaverPresetEcoMax_Click(object sender, RoutedEventArgs e)
	{
		if (_saverBusy || NewPcBlocks())
		{
			return;
		}
		_saverBusy = true;
		try
		{
			HeroSaver?.BeginBusy("Đang áp dụng Chế độ 2: Siêu tiết kiệm & Cực mát (Eco Max)...", "Tắt Turbo Boost cả Pin & Sạc...");
			string err = null;
			bool ok = await Task.Run(() => BatteryPowerService.ApplyMode(BatteryMode.EcoMax, out err, out var _, out var _));
			if (HeroSaver != null)
			{
				await HeroSaver.EndBusyAsync(ok, "Đã áp dụng Siêu tiết kiệm Eco Max");
			}
			await ReloadInlineSaverStateAsync();
			ShowInlineSaverReport(ok ? "✓ Đã áp dụng [Chế độ 2: Siêu tiết kiệm & Cực mát (Eco Max)]:\n  • CPU Turbo Boost: Đã tắt (Disabled) cả khi dùng pin lẫn khi cắm sạc (máy mát tối đa).\n  • Energy Saver: Luôn bật (100%) kèm giảm nhẹ độ sáng.\n  • Bảo vệ pin sớm: Báo sạc lúc 30% · Dự trữ 28% · Tự ngủ đông lúc 25%." : ("⚠ Có mục chưa ghi được (hãy chạy quyền Administrator): " + err), ok);
		}
		catch (Exception ex)
		{
			await SaverPresetFailedAsync(ex, "Không áp dụng được Chế độ 2: Siêu tiết kiệm", "Could not apply Mode 2: Eco Max");
		}
		finally
		{
			_saverBusy = false;
		}
	}

	private async void SaverPresetBalanced_Click(object sender, RoutedEventArgs e)
	{
		if (_saverBusy || NewPcBlocks())
		{
			return;
		}
		_saverBusy = true;
		try
		{
			HeroSaver?.BeginBusy("Đang áp dụng Chế độ 3: Cân bằng thông minh...", "Cấu hình Efficient Boost & Energy Saver 30%...");
			string err = null;
			bool ok = await Task.Run(() => BatteryPowerService.ApplyMode(BatteryMode.Balanced, out err, out var _, out var _));
			if (HeroSaver != null)
			{
				await HeroSaver.EndBusyAsync(ok, "Đã áp dụng Cân bằng thông minh");
			}
			await ReloadInlineSaverStateAsync();
			ShowInlineSaverReport(ok ? "✓ Đã áp dụng [Chế độ 3: Cân bằng thông minh (Văn phòng / Đa nhiệm)]:\n  • CPU Turbo Boost: Dùng pin = Efficient Enabled · Cắm sạc = Aggressive.\n  • Energy Saver: Tự động bật khi pin ≤ 30%.\n  • Bảo vệ pin: Báo sạc lúc 25% · Dự trữ 24% · Tự ngủ đông lúc 20%." : ("⚠ Có mục chưa ghi được: " + err), ok);
		}
		catch (Exception ex)
		{
			await SaverPresetFailedAsync(ex, "Không áp dụng được Chế độ 3: Cân bằng thông minh", "Could not apply Mode 3: Smart balanced");
		}
		finally
		{
			_saverBusy = false;
		}
	}

	private async void SaverPresetPerformance_Click(object sender, RoutedEventArgs e)
	{
		if (_saverBusy || NewPcBlocks() || !ShowFluentConfirm(this, "Mở khóa HIỆU NĂNG TỐI ĐA?", "Mạnh nhất cho game / đồ họa / render", "Chế độ này ép máy chạy mạnh nhất: bật gói nguồn Ultimate Performance, CPU luôn 100%, quạt ưu tiên làm mát sớm, và (nếu là máy Dell có công cụ) bật Ultra Performance của hãng.\n\n⚠ Đổi lại: MÁY SẼ NÓNG HƠN, QUẠT ỒN HƠN và HAO PIN NHANH HƠN rõ rệt. Nên CẮM SẠC khi dùng. Khi xong việc nặng, bấm “Khôi phục mặc định” để máy mát và tiết kiệm pin trở lại.", "Bật hiệu năng tối đa", isDanger: true))
		{
			return;
		}
		_saverBusy = true;
		try
		{
			HeroSaver?.BeginBusy("Đang áp dụng Chế độ 4: Hiệu năng tối đa...", "Mở tối đa xung nhịp CPU, gói Ultimate Performance & hiệu năng theo hãng...");
			string err = null;
			string upLog = null;
			string vendorNote = null;
			bool ok = await Task.Run(() => BatteryPowerService.ApplyMode(BatteryMode.MaxPerformance, out err, out upLog, out vendorNote));
			if (HeroSaver != null)
			{
				await HeroSaver.EndBusyAsync(ok, "Đã áp dụng Hiệu năng tối đa");
			}
			await ReloadInlineSaverStateAsync();
			string text = (ok ? "✓" : "⚠") + " Đã áp dụng [Chế độ 4: Hiệu năng tối đa (Đồ họa / Gaming)]:\n  • CPU Turbo Boost: Aggressive (Tối đa) cả khi dùng pin lẫn cắm sạc.\n  • RÚT SẠC CHẠY NGANG CẮM SẠC (⚠ TÙY TỪNG MÁY — KHÔNG PHẢI MÁY NÀO CŨNG ĐƯỢC): CA05 đã gỡ MỌI giới hạn ở mức Windows (tắt Power Throttling, bỏ trần xung CPU, Power mode Best Performance) cho cả khi dùng pin. Nhưng có áp dụng được hay không còn TÙY CƠ CHẾ TỪNG MÁY.\n  • Năng lượng: " + upLog + "\n  • Energy Saver: Đã tắt (không bóp hiệu năng nền).\n  • Bảo vệ pin: Nhắc sạc lúc 20% · Tự ngủ đông bảo vệ dữ liệu lúc 15%.";
			if (!string.IsNullOrWhiteSpace(vendorNote))
			{
				text = text + "\n  • Theo hãng: " + vendorNote;
			}
			text += "\n\n⚠ Lưu ý: máy sẽ NÓNG và HAO PIN nhanh hơn — nên cắm sạc. Xong việc nặng, bấm “Khôi phục mặc định” để máy mát và tiết kiệm pin lại.";
			text += "\n\n⚠ QUAN TRỌNG — ĐỌC KỸ: Cơ chế “rút sạc chạy ngang cắm sạc” CHỈ ÁP DỤNG ĐƯỢC TRÊN MỘT SỐ MÁY, KHÔNG phải máy nào cũng dùng được. Nhiều hãng (Dell / HP / Lenovo / Asus…) khóa điện năng CPU ngay ở mức PHẦN CỨNG / FIRMWARE (EC) khi rút sạc, hoặc pin không đủ sức cấp điện — những giới hạn này CA05 (và cả Windows) KHÔNG ép được, phải chỉnh trong phần mềm của hãng hoặc BIOS.\n   → Cách tự kiểm tra: cắm sạc chạy một bài nặng, xem xung CPU (GHz) trong Task Manager; rồi RÚT SẠC chạy lại — nếu xung giữ gần như bằng là máy bạn áp dụng được; nếu tụt hẳn là máy bị khóa ở firmware.";
			if (!ok && !string.IsNullOrWhiteSpace(err))
			{
				text = text + "\n\n(Một số mục chưa ghi được: " + err + ")";
			}
			ShowInlineSaverReport(text, ok);
		}
		catch (Exception ex)
		{
			await SaverPresetFailedAsync(ex, "Không áp dụng được Chế độ 4: Hiệu năng tối đa", "Could not apply Mode 4: Maximum performance");
		}
		finally
		{
			_saverBusy = false;
		}
	}

	private async void SaverPresetRestoreDefault_Click(object sender, RoutedEventArgs e)
	{
		if (_saverBusy || NewPcBlocks() || !ShowFluentConfirm(this, "Khôi phục mặc định gốc Windows?", "Trả toàn bộ cấu hình nguồn về mặc định", "Thao tác này sẽ trả cả 3 mục về đúng mặc định gốc của Windows:\n• Turbo Boost: Aggressive (Bật)\n• Energy Saver: Tự bật ở 20%\n• Báo pin yếu: 10% báo / 5% tắt", "Khôi phục mặc định"))
		{
			return;
		}
		_saverBusy = true;
		try
		{
			string err = null;
			bool ok = await Task.Run(() =>
			{
				bool result = BatteryPowerService.RestoreWindowsDefaults(out err);
				BatteryPowerService.RestoreBalancedScheme();
				return result;
			});
			await ReloadInlineSaverStateAsync();
			ShowInlineSaverReport(ok ? "✓ Đã khôi phục cấu hình nguồn & pin về mặc định gốc Windows (gói nguồn về Cân bằng, CPU hạ xung khi rảnh — máy mát và tiết kiệm pin trở lại)." : ("⚠ Không thể khôi phục một số mục: " + err), ok);
		}
		catch (Exception ex)
		{
			await SaverPresetFailedAsync(ex, "Không khôi phục được mặc định Windows", "Could not restore Windows defaults");
		}
		finally
		{
			_saverBusy = false;
		}
	}

	private async void SaverTurboToggle_Click(object sender, RoutedEventArgs e)
	{
		if (!_saverSuppressEvents && !SaverInlineBlocked(sender))
		{
			bool valueOrDefault = SwSaverTurbo.IsChecked == true;
			_saverSuppressEvents = true;
			SelectInlineBoostCombo(CmbSaverBoostDc, (!valueOrDefault) ? ProcessorBoostMode.Aggressive : ProcessorBoostMode.Disabled);
			_saverSuppressEvents = false;
			await ApplyInlineTurboAsync();
		}
	}

	private async void SaverBoostCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_saverSuppressEvents && !SaverInlineBlocked(sender))
		{
			await ApplyInlineTurboAsync();
		}
	}

	private async Task ApplyInlineTurboAsync()
	{
		if (_saverBusy)
		{
			return;
		}
		_saverBusy = true;
		try
		{
			ProcessorBoostMode dc = GetInlineBoostMode(CmbSaverBoostDc, ProcessorBoostMode.Disabled);
			ProcessorBoostMode ac = GetInlineBoostMode(CmbSaverBoostAc, ProcessorBoostMode.Aggressive);
			string err = null;
			bool ok = await Task.Run(() => BatteryPowerService.SetProcessorBoostMode(dc, ac, out err));
			await ReloadInlineSaverStateAsync();
			ShowInlineSaverReport(ok ? $"✓ Đã cập nhật CPU Turbo Boost: Khi dùng pin = {dc}, Khi cắm sạc = {ac}." : ("⚠ Không ghi được Turbo Boost (cần quyền Administrator): " + err), ok);
		}
		catch (Exception ex)
		{
			await SaverPresetFailedAsync(ex, "Không áp dụng được thay đổi nguồn & pin", "Could not apply the power & battery change");
		}
		finally
		{
			_saverBusy = false;
		}
	}

	private async void SaverEnergyToggle_Click(object sender, RoutedEventArgs e)
	{
		if (!_saverSuppressEvents && !SaverInlineBlocked(sender))
		{
			bool valueOrDefault = SwSaverEnergy.IsChecked == true;
			_saverSuppressEvents = true;
			SelectInlineThresholdCombo(valueOrDefault ? 100 : 0);
			_saverSuppressEvents = false;
			await ApplyInlineEnergySaverAsync();
		}
	}

	private async void SaverThreshold_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_saverSuppressEvents && !SaverInlineBlocked(sender))
		{
			await ApplyInlineEnergySaverAsync();
		}
	}

	private async void SaverBrightness_Click(object sender, RoutedEventArgs e)
	{
		if (!_saverSuppressEvents && !SaverInlineBlocked(sender))
		{
			await ApplyInlineEnergySaverAsync();
		}
	}

	private async Task ApplyInlineEnergySaverAsync()
	{
		if (_saverBusy)
		{
			return;
		}
		_saverBusy = true;
		try
		{
			int thr = GetInlineThresholdValue();
			bool lowerBri = ChkSaverBrightness?.IsChecked.GetValueOrDefault() ?? false;
			string err = null;
			bool ok = await Task.Run(() => BatteryPowerService.SetEnergySaverThreshold(thr, lowerBri, out err));
			await ReloadInlineSaverStateAsync();
			ShowInlineSaverReport(ok ? $"✓ Đã cập nhật chế độ Tiết kiệm pin Windows (Energy Saver): Ngưỡng {thr}% · Giảm nhẹ độ sáng = {(lowerBri ? "Bật" : "Tắt")}." : ("⚠ Không đặt được ngưỡng Tiết kiệm pin: " + err), ok);
		}
		catch (Exception ex)
		{
			await SaverPresetFailedAsync(ex, "Không áp dụng được thay đổi nguồn & pin", "Could not apply the power & battery change");
		}
		finally
		{
			_saverBusy = false;
		}
	}

	private async void SaverLowBatToggle_Click(object sender, RoutedEventArgs e)
	{
		if (!_saverSuppressEvents && !SaverInlineBlocked(sender))
		{
			bool valueOrDefault = SwSaverLowBat.IsChecked == true;
			await ApplyInlineLowBatAsync(valueOrDefault);
		}
	}

	private async void SaverApplyCustomPct_Click(object sender, RoutedEventArgs e)
	{
		if (!SaverInlineBlocked(sender))
		{
			await ApplyInlineLowBatAsync(enable: true);
		}
	}

	private async Task ApplyInlineLowBatAsync(bool enable)
	{
		_saverBusy = true;
		try
		{
			(int, int, int) tuple = ReadInlineCustomPercentages();
			int low = tuple.Item1;
			int res = tuple.Item2;
			int crit = tuple.Item3;
			string err = null;
			bool ok = await Task.Run(() => BatteryPowerService.SetLowBatteryProtection(enable, low, res, crit, out err));
			await ReloadInlineSaverStateAsync();
			ToolsWindow toolsWindow = this;
			string text;
			if (ok)
			{
				text = (enable ? $"✓ Đã bật bảo vệ pin yếu: Nhắc sạc lúc {low}% · Dự trữ {res}% · Tự lưu việc & Ngủ đông (Hibernate) lúc {crit}%." : "✓ Đã tắt bảo vệ pin yếu và trả về ngưỡng mặc định của Windows (10% / 5%).");
			}
			else
			{
				text = "⚠ Không áp dụng được cấu hình bảo vệ pin yếu: " + err;
			}
			toolsWindow.ShowInlineSaverReport(text, ok);
		}
		catch (Exception ex)
		{
			await SaverPresetFailedAsync(ex, "Không áp dụng được thay đổi nguồn & pin", "Could not apply the power & battery change");
		}
		finally
		{
			_saverBusy = false;
		}
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern int SHQueryRecycleBinW(string pszRootPath, ref ShQueryRbInfo pSHQueryRBInfo);

	private async void EmptyRecycleBin_Click(object sender, RoutedEventArgs e)
	{
		if (_recycleBinBusy)
		{
			return;
		}
		ShQueryRbInfo info = default;
		bool haveInfo = false;
		try
		{
			(int, ShQueryRbInfo) tuple = await Task.Run(() =>
			{
				ShQueryRbInfo pSHQueryRBInfo = new ShQueryRbInfo
				{
					cbSize = Marshal.SizeOf<ShQueryRbInfo>()
				};
				return (h: SHQueryRecycleBinW(null, ref pSHQueryRBInfo), r: pSHQueryRBInfo);
			});
			haveInfo = tuple.Item1 == 0;
			info = tuple.Item2;
		}
		catch
		{
		}
		if (haveInfo && info.i64NumItems == 0L)
		{
			Status(L("Thùng rác Windows đang trống — không có gì để xóa.", "The Windows Recycle Bin is already empty — nothing to delete."));
			return;
		}
		string text = (haveInfo ? L($"Thùng rác hiện có {info.i64NumItems:N0} mục ({StorageToolsService.FormatBytes(info.i64Size)}).\n\n", $"The Recycle Bin currently holds {info.i64NumItems:N0} items ({StorageToolsService.FormatBytes(info.i64Size)}).\n\n") : "");
		if (!ShowFluentConfirm(this, "Làm trống Thùng rác Windows", "Xóa vĩnh viễn các mục trong Recycle Bin", text + L("Làm trống toàn bộ Thùng rác Windows trên mọi ổ đĩa?\n\nThao tác này sẽ giải phóng ngay dung lượng các tệp đã xóa trước đó.", "Empty the entire Windows Recycle Bin on all drives?\n\nThis immediately frees the space used by previously deleted files."), "Làm trống ngay", isDanger: true))
		{
			return;
		}
		_recycleBinBusy = true;
		BtnEmptyRecycleBin.IsEnabled = false;
		Status(L("Đang làm trống Thùng rác Windows...", "Emptying the Windows Recycle Bin..."));
		try
		{
			int hr = 0;
			await RunStaAsync(() =>
			{
				hr = SHEmptyRecycleBinW(IntPtr.Zero, null, 1u);
			});
			if (hr == 0)
			{
				Status(haveInfo ? L("Đã làm trống Thùng rác Windows (giải phóng " + StorageToolsService.FormatBytes(info.i64Size) + ").", "Emptied the Windows Recycle Bin (freed " + StorageToolsService.FormatBytes(info.i64Size) + ").") : "Đã làm trống Thùng rác Windows.");
				return;
			}
			if (hr == -2147418113)
			{
				Status(L("Thùng rác Windows đang trống — không có gì để xóa.", "The Windows Recycle Bin is already empty — nothing to delete."));
				return;
			}
			ShowFluentAlert(this, "Thùng rác Windows", "Không thể làm trống Thùng rác", L($"Windows báo lỗi 0x{hr:X8}. Có thể một số tệp đang được ứng dụng khác sử dụng — đóng ứng dụng đó rồi thử lại.", $"Windows returned error 0x{hr:X8}. Some files may be in use by another app — close it and try again."));
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Thùng rác Windows", "Không thể làm trống Thùng rác", ex.Message);
		}
		finally
		{
			_recycleBinBusy = false;
			BtnEmptyRecycleBin.IsEnabled = true;
		}
	}

	private void StorageSettings_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			OpenSystem("ms-settings:storagesense");
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Storage Sense", "Không thể mở cài đặt", ex.Message);
		}
	}

	private void DuplicateTab_Checked(object sender, RoutedEventArgs e)
	{
		if (PnlDuplicateSubView == null || PnlStaleSubView == null || PnlCleanMainSubView == null)
		{
			return;
		}
		bool flag = TabCleanMain?.IsChecked.GetValueOrDefault() ?? false;
		bool flag2 = TabDupFiles?.IsChecked.GetValueOrDefault() ?? false;
		bool flag3 = TabStaleFiles?.IsChecked.GetValueOrDefault() ?? false;
		PnlCleanMainSubView.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		PnlDuplicateSubView.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
		PnlStaleSubView.Visibility = ((!flag3) ? Visibility.Collapsed : Visibility.Visible);
		if ((flag2 | flag3) && string.IsNullOrWhiteSpace(TxtDupFolderPath?.Text))
		{
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
			if (TxtDupFolderPath != null)
			{
				TxtDupFolderPath.Text = folderPath;
			}
			if (TxtStaleFolderPath != null)
			{
				TxtStaleFolderPath.Text = folderPath;
			}
		}
	}

	private void DuplicateQuickFolder_Click(object sender, RoutedEventArgs e)
	{
		string text = ((sender as FrameworkElement)?.Tag as string) ?? "";
		string text2 = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		try
		{
			text2 = text switch
			{
				"Downloads" => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), 
				"Documents" => Environment.GetFolderPath(Environment.SpecialFolder.Personal), 
				"Desktop" => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), 
				"Pictures" => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), 
				"Videos" => Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), 
				_ => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), 
			};
		}
		catch
		{
		}
		if (!string.IsNullOrWhiteSpace(text2) && Directory.Exists(text2))
		{
			if (TxtDupFolderPath != null)
			{
				TxtDupFolderPath.Text = text2;
			}
			if (TxtStaleFolderPath != null)
			{
				TxtStaleFolderPath.Text = text2;
			}
			Status("Đã chọn thư mục quét nhanh: " + text2);
		}
	}

	private void DuplicateOpenFileLocation_Click(object sender, RoutedEventArgs e)
	{
		string text = (sender as FrameworkElement)?.Tag as string;
		if (string.IsNullOrWhiteSpace(text))
		{
			return;
		}
		try
		{
			bool flag = true;
			if (File.Exists(text))
			{
				flag = ShellLaunch.SelectInExplorer(text);
			}
			else if (Directory.Exists(Path.GetDirectoryName(text)))
			{
				flag = ShellLaunch.OpenFolder(Path.GetDirectoryName(text));
			}
			if (!flag)
			{
				ShowFluentAlert(this, "Mở vị trí tệp", "Không thể mở Explorer", text);
			}
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Mở vị trí tệp", "Không thể mở Explorer", ex.Message);
		}
	}

	private void DuplicateBrowseFolder_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			using FolderBrowserDialog folderBrowserDialog = new FolderBrowserDialog();
			folderBrowserDialog.Description = L("Chọn thư mục hoặc ổ đĩa để tìm kiếm tệp", "Choose a folder or drive to search for files");
			folderBrowserDialog.UseDescriptionForTitle = true;
			folderBrowserDialog.ShowNewFolderButton = false;
			if (!string.IsNullOrWhiteSpace(TxtDupFolderPath.Text) && Directory.Exists(TxtDupFolderPath.Text))
			{
				folderBrowserDialog.SelectedPath = TxtDupFolderPath.Text;
			}
			if (folderBrowserDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
			{
				TxtDupFolderPath.Text = folderBrowserDialog.SelectedPath;
				TxtStaleFolderPath.Text = folderBrowserDialog.SelectedPath;
			}
		}
		catch
		{
		}
	}

	private async void DuplicateScan_Click(object sender, RoutedEventArgs e)
	{
		if (_dupBusy)
		{
			Status(L("Đang có tác vụ quét / xóa tệp khác — hãy đợi xong hoặc bấm Dừng quét.", "Another file scan / delete is running — wait for it or press Stop scan."));
			return;
		}
		string text = TxtDupFolderPath.Text?.Trim();
		if (string.IsNullOrWhiteSpace(text) || !Directory.Exists(text))
		{
			ShowFluentAlert(this, "Thư mục không hợp lệ", "Tìm tệp trùng lặp", "Vui lòng chọn một thư mục hoặc ổ đĩa tồn tại để quét.");
			return;
		}
		_dupBusy = true;
		_dupCts = new CancellationTokenSource();
		BtnDupScan.Visibility = Visibility.Collapsed;
		BtnDupStop.Visibility = Visibility.Visible;
		BtnDupDelete.IsEnabled = false;
		long minBytes = 1048576L;
		switch (CmbDupMinSize?.SelectedIndex ?? 1)
		{
		case 0:
			minBytes = 102400L;
			break;
		case 1:
			minBytes = 1048576L;
			break;
		case 2:
			minBytes = 5242880L;
			break;
		case 3:
			minBytes = 10485760L;
			break;
		case 4:
			minBytes = 52428800L;
			break;
		}
		Progress<DuplicateScanProgress> progress = new Progress<DuplicateScanProgress>((DuplicateScanProgress p) =>
		{
			TxtDupStatus.Text = p.CurrentStatus;
			TxtDupScannedCount.Text = p.FilesScanned.ToString("N0");
			TxtDupGroupsCount.Text = p.GroupsFound.ToString("N0");
			TxtDupWasteBytes.Text = StorageToolsService.FormatBytes(p.PotentialWasteBytes);
		});
		try
		{
			TxtDupStatus.Text = "Đang bắt đầu quét tệp trùng lặp (Băm 3 tầng siêu tốc)...";
			_duplicateGroups = (await DuplicateFinderService.ScanDuplicatesAsync(text, minBytes, _dupCts.Token, progress)) ?? new List<DuplicateFileGroup>();
			LstDuplicateGroups.ItemsSource = _duplicateGroups;
			TxtDupEmptyHint.Visibility = ((_duplicateGroups.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
			BtnDupDelete.IsEnabled = _duplicateGroups.Count > 0;
			long value = _duplicateGroups.Sum((DuplicateFileGroup g) => g.WastedBytes);
			if (HeroClean != null)
			{
				HeroClean.Kind = ((_duplicateGroups.Count > 0) ? HeroKind.Partial : HeroKind.Locked);
				HeroClean.StatusLine = ((_duplicateGroups.Count > 0) ? $"Phát hiện {_duplicateGroups.Count} nhóm tệp trùng · Có thể thu hồi {StorageToolsService.FormatBytes(value)}" : "Không phát hiện tệp trùng lặp nào trong thư mục đã quét.");
			}
		}
		catch (OperationCanceledException)
		{
			TxtDupStatus.Text = "Đã dừng quét tệp trùng lặp.";
		}
		catch (Exception ex2)
		{
			TxtDupStatus.Text = "Lỗi khi quét: " + ex2.Message;
		}
		finally
		{
			_dupBusy = false;
			BtnDupScan.Visibility = Visibility.Visible;
			BtnDupStop.Visibility = Visibility.Collapsed;
		}
	}

	private void DuplicateStop_Click(object sender, RoutedEventArgs e)
	{
		_dupCts?.Cancel();
	}

	private void DuplicateSelectKeepNewest_Click(object sender, RoutedEventArgs e)
	{
		if (_duplicateGroups == null)
		{
			return;
		}
		foreach (DuplicateFileGroup duplicateGroup in _duplicateGroups)
		{
			List<DuplicateFileItem> list = duplicateGroup.Files.OrderByDescending((DuplicateFileItem f) => f.LastModified).ToList();
			for (int num = 0; num < list.Count; num++)
			{
				list[num].IsOriginal = num == 0;
				list[num].IsMarkedForDeletion = num > 0;
			}
		}
		LstDuplicateGroups.Items.Refresh();
		Status("Đã tự động đánh dấu giữ lại 1 bản mới nhất trong mỗi nhóm, tích chọn các bản sao cũ.");
	}

	private void DuplicateSelectKeepOldest_Click(object sender, RoutedEventArgs e)
	{
		if (_duplicateGroups == null)
		{
			return;
		}
		foreach (DuplicateFileGroup duplicateGroup in _duplicateGroups)
		{
			List<DuplicateFileItem> list = duplicateGroup.Files.OrderBy((DuplicateFileItem f) => f.LastModified).ToList();
			for (int num = 0; num < list.Count; num++)
			{
				list[num].IsOriginal = num == 0;
				list[num].IsMarkedForDeletion = num > 0;
			}
		}
		LstDuplicateGroups.Items.Refresh();
		Status("Đã tự động đánh dấu giữ lại 1 bản gốc cũ nhất trong mỗi nhóm.");
	}

	private static string RecycleReport(DuplicateFinderService.RecycleResult res, int total, long freed)
	{
		string text = L($"Đã chuyển {res.Deleted}/{total} tệp vào Thùng rác, giải phóng {StorageToolsService.FormatBytes(freed)}.", $"Moved {res.Deleted}/{total} files to the Recycle Bin, freed {StorageToolsService.FormatBytes(freed)}.");
		if (res.Skipped > 0)
		{
			text = text + "\n" + L($"Bỏ qua {res.Skipped} tệp.", $"Skipped {res.Skipped} files.");
		}
		if (res.Warnings.Count > 0)
		{
			text = text + "\n\n" + string.Join("\n", res.Warnings.Take(8)) + ((res.Warnings.Count > 8) ? "\n…" : "");
		}
		return text;
	}

	private static long FreedBytes(DuplicateFinderService.RecycleResult res, Dictionary<string, long> sizes)
	{
		return res.DeletedPaths.Sum((string p) => (!sizes.TryGetValue(p, out var value)) ? 0 : value);
	}

	private async void DuplicateDeleteSelected_Click(object sender, RoutedEventArgs e)
	{
		if (_duplicateGroups == null)
		{
			return;
		}
		if (_dupBusy)
		{
			Status(L("Đang có tác vụ quét / xóa tệp khác — hãy đợi xong hoặc bấm Dừng quét.", "Another file scan / delete is running — wait for it or press Stop scan."));
			return;
		}
		List<string> toDelete = new List<string>();
		Dictionary<string, long> sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
		long num = 0L;
		int num2 = 0;
		foreach (DuplicateFileGroup duplicateGroup in _duplicateGroups)
		{
			List<DuplicateFileItem> list = duplicateGroup.Files.Where((DuplicateFileItem f) => f.IsMarkedForDeletion).ToList();
			if (list.Count == 0)
			{
				continue;
			}
			if (list.Count >= duplicateGroup.Files.Count)
			{
				num2++;
				continue;
			}
			foreach (DuplicateFileItem item in list)
			{
				toDelete.Add(item.FullPath);
				sizes[item.FullPath] = duplicateGroup.FileSize;
				num += duplicateGroup.FileSize;
			}
		}
		if (toDelete.Count == 0)
		{
			if (num2 > 0)
			{
				ShowFluentAlert(this, L("Không thể xóa hết mọi bản", "Cannot delete every copy"), L("Xóa tệp trùng", "Delete duplicates"), L($"{num2} nhóm đang tích chọn TẤT CẢ các bản — xóa sẽ mất luôn dữ liệu. Hãy bỏ tích ít nhất 1 bản trong mỗi nhóm (hoặc dùng \"Giữ 1 bản mới nhất\").", $"{num2} groups have ALL copies ticked — deleting would lose the data. Untick at least one copy in each group (or use \"Keep newest copy\")."));
			}
			else
			{
				ShowFluentAlert(this, "Chưa chọn tệp trùng lặp", "Xóa tệp trùng", "Vui lòng tích chọn các bản sao cần xóa.");
			}
			return;
		}
		string text = ((num2 > 0) ? ("\n\n" + L($"⚠ {num2} nhóm đã tích hết mọi bản sẽ được BỎ QUA để luôn giữ lại ít nhất 1 bản.", $"⚠ {num2} groups with every copy ticked will be SKIPPED so at least one copy is always kept.")) : "");
		if (!ShowFluentConfirm(this, $"Chuyển {toDelete.Count} tệp trùng lặp vào Thùng rác?", "Giải phóng bộ nhớ an toàn", L("Dung lượng ước tính thu hồi: " + StorageToolsService.FormatBytes(num) + ".\n\nCác tệp này sẽ được chuyển an toàn vào Thùng rác (Recycle Bin) để bạn có thể khôi phục nếu cần.", "Estimated space to reclaim: " + StorageToolsService.FormatBytes(num) + ".\n\nThese files will be moved safely to the Recycle Bin so you can restore them if needed.") + text, "Xóa vào Thùng rác", isDanger: true))
		{
			return;
		}
		_dupBusy = true;
		BtnDupDelete.IsEnabled = false;
		DuplicateFinderService.RecycleResult res = null;
		try
		{
			TxtDupStatus.Text = L($"Đang chuyển {toDelete.Count} tệp vào Thùng rác...", $"Moving {toDelete.Count} files to the Recycle Bin...");
			await RunStaAsync(() =>
			{
				res = DuplicateFinderService.DeleteFilesToRecycleBinEx(toDelete);
			});
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Xóa tệp trùng", L("Lỗi khi xóa", "Delete failed"), ex.Message);
		}
		finally
		{
			_dupBusy = false;
		}
		if (res != null)
		{
			bool flag = res.Skipped == 0 && res.Warnings.Count == 0;
			ShowFluentAlert(this, "Đã dọn dẹp tệp trùng", flag ? "Thành công" : L("Hoàn tất (có tệp bị bỏ qua)", "Done (some files skipped)"), RecycleReport(res, toDelete.Count, FreedBytes(res, sizes)), !flag);
		}
		DuplicateScan_Click(null, null);
	}

	private async void StaleScan_Click(object sender, RoutedEventArgs e)
	{
		if (_dupBusy)
		{
			Status(L("Đang có tác vụ quét / xóa tệp khác — hãy đợi xong hoặc bấm Dừng quét.", "Another file scan / delete is running — wait for it or press Stop scan."));
			return;
		}
		string text = TxtStaleFolderPath.Text?.Trim();
		if (string.IsNullOrWhiteSpace(text) || !Directory.Exists(text))
		{
			ShowFluentAlert(this, "Thư mục không hợp lệ", "Tìm tệp lớn", "Vui lòng chọn một thư mục hoặc ổ đĩa để quét.");
			return;
		}
		_dupBusy = true;
		_dupCts = new CancellationTokenSource();
		BtnStaleScan.IsEnabled = false;
		BtnStaleStop.Visibility = Visibility.Visible;
		long minBytes = 104857600L;
		switch (CmbStaleMinSize?.SelectedIndex ?? 1)
		{
		case 0:
			minBytes = 52428800L;
			break;
		case 1:
			minBytes = 104857600L;
			break;
		case 2:
			minBytes = 524288000L;
			break;
		case 3:
			minBytes = 1073741824L;
			break;
		case 4:
			minBytes = 2147483648L;
			break;
		}
		int minDays = 90;
		switch (CmbStaleAge?.SelectedIndex ?? 1)
		{
		case 0:
			minDays = 30;
			break;
		case 1:
			minDays = 90;
			break;
		case 2:
			minDays = 180;
			break;
		case 3:
			minDays = 365;
			break;
		}
		Progress<string> progress = new Progress<string>((string msg) =>
		{
			TxtStaleStatus.Text = msg;
		});
		try
		{
			TxtStaleStatus.Text = "Đang quét tệp lớn lâu không dùng...";
			_staleFiles = (await DuplicateFinderService.ScanStaleLargeFilesAsync(text, minBytes, minDays, _dupCts.Token, progress)) ?? new List<StaleLargeFileItem>();
			long value = _staleFiles.Sum((StaleLargeFileItem x) => x.SizeBytes);
			TxtStaleTotalCount.Text = _staleFiles.Count.ToString("N0");
			TxtStaleTotalSize.Text = StorageToolsService.FormatBytes(value);
			LstStaleFiles.ItemsSource = _staleFiles;
			TxtStaleEmptyHint.Visibility = ((_staleFiles.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
			BtnStaleDelete.IsEnabled = _staleFiles.Count > 0;
		}
		catch (OperationCanceledException)
		{
			TxtStaleStatus.Text = L("Đã dừng quét tệp lớn.", "Large file scan stopped.");
		}
		catch (Exception ex2)
		{
			TxtStaleStatus.Text = "Lỗi khi quét tệp lớn: " + ex2.Message;
		}
		finally
		{
			_dupBusy = false;
			BtnStaleScan.IsEnabled = true;
			BtnStaleStop.Visibility = Visibility.Collapsed;
		}
	}

	private void StaleSelectAll_Click(object sender, RoutedEventArgs e)
	{
		if (_staleFiles == null)
		{
			return;
		}
		foreach (StaleLargeFileItem staleFile in _staleFiles)
		{
			staleFile.IsSelected = true;
		}
		LstStaleFiles.Items.Refresh();
	}

	private void StaleDeselectAll_Click(object sender, RoutedEventArgs e)
	{
		if (_staleFiles == null)
		{
			return;
		}
		foreach (StaleLargeFileItem staleFile in _staleFiles)
		{
			staleFile.IsSelected = false;
		}
		LstStaleFiles.Items.Refresh();
	}

	private void StaleOpenFolder_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is System.Windows.Controls.Button { Tag: StaleLargeFileItem tag }))
		{
			return;
		}
		try
		{
			if (File.Exists(tag.FullPath) && !ShellLaunch.SelectInExplorer(tag.FullPath))
			{
				ShowFluentAlert(this, "Không thể mở Explorer", "Lỗi", tag.FullPath);
			}
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Không thể mở Explorer", "Lỗi", ex.Message);
		}
	}

	private async void StaleDeleteSelected_Click(object sender, RoutedEventArgs e)
	{
		if (_staleFiles == null)
		{
			return;
		}
		if (_dupBusy)
		{
			Status(L("Đang có tác vụ quét / xóa tệp khác — hãy đợi xong hoặc bấm Dừng quét.", "Another file scan / delete is running — wait for it or press Stop scan."));
			return;
		}
		List<StaleLargeFileItem> list = _staleFiles.Where((StaleLargeFileItem x) => x.IsSelected).ToList();
		List<string> selected = list.Select((StaleLargeFileItem x) => x.FullPath).ToList();
		if (selected.Count == 0)
		{
			ShowFluentAlert(this, "Chưa chọn tệp", "Xóa tệp lớn", "Vui lòng tích chọn các tệp bạn muốn chuyển vào Thùng rác.");
		}
		else
		{
			if (!ShowFluentConfirm(this, $"Chuyển {selected.Count} tệp lớn vào Thùng rác?", "Xác nhận dọn dẹp", "Các tệp này sẽ được đưa vào Thùng rác (Recycle Bin), bạn có thể khôi phục lại khi cần.", "Chuyển vào Thùng rác", isDanger: true))
			{
				return;
			}
			Dictionary<string, long> sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
			foreach (StaleLargeFileItem item in list)
			{
				sizes[item.FullPath] = item.SizeBytes;
			}
			_dupBusy = true;
			BtnStaleDelete.IsEnabled = false;
			DuplicateFinderService.RecycleResult res = null;
			try
			{
				TxtStaleStatus.Text = L($"Đang chuyển {selected.Count} tệp vào Thùng rác...", $"Moving {selected.Count} files to the Recycle Bin...");
				await RunStaAsync(() =>
				{
					res = DuplicateFinderService.DeleteFilesToRecycleBinEx(selected);
				});
			}
			catch (Exception ex)
			{
				ShowFluentAlert(this, "Xóa tệp lớn", L("Lỗi khi xóa", "Delete failed"), ex.Message);
			}
			finally
			{
				_dupBusy = false;
			}
			if (res != null)
			{
				bool flag = res.Skipped == 0 && res.Warnings.Count == 0;
				ShowFluentAlert(this, "Đã dọn dẹp", flag ? "Thành công" : L("Hoàn tất (có tệp bị bỏ qua)", "Done (some files skipped)"), RecycleReport(res, selected.Count, FreedBytes(res, sizes)), !flag);
			}
			StaleScan_Click(null, null);
		}
	}

	private bool BeginDriverOp()
	{
		if (_driverOpBusy)
		{
			return false;
		}
		_driverOpBusy = true;
		SetDriverOpButtonsEnabled(on: false);
		return true;
	}

	private void EndDriverOp()
	{
		_driverOpBusy = false;
		SetDriverOpButtonsEnabled(on: true);
	}

	private void SetDriverOpButtonsEnabled(bool on)
	{
		if (BtnBlockTwoLayers != null)
		{
			BtnBlockTwoLayers.IsEnabled = on;
		}
		if (BtnUnblockTwoLayers != null)
		{
			BtnUnblockTwoLayers.IsEnabled = on;
		}
		if (BtnReapplyDriverBlock != null)
		{
			BtnReapplyDriverBlock.IsEnabled = on;
		}
		if (BtnUnblockAll != null)
		{
			BtnUnblockAll.IsEnabled = on;
		}
		if (SwGlobalDriver != null)
		{
			SwGlobalDriver.IsEnabled = on && _driverSnapshot != null;
		}
		if (HeroDriver != null)
		{
			HeroDriver.ActionEnabled = on;
			bool flag = _driverSnapshot != null && (_driverSnapshot.GlobalExcludeWUDrivers || _driverSnapshot.TotalBlockedDevices > 0);
			HeroDriver.SecondaryActionEnabled = on & flag;
		}
	}

	private async Task ReloadDriverStateAndSaveAsync()
	{
		if (await LoadDriverBlockStateAsync())
		{
			SaveDriverBlockAppliedRecord();
		}
	}

	private void OpenDriverDevicePicker_Click(object sender, RoutedEventArgs e)
	{
		DriverDevicePickerWindow.ShowDialogOn(this, startInTreeMode: true, async () =>
		{
			await ReloadDriverStateAndSaveAsync();
			if (_installedDeviceList != null && _installedDeviceList.Count > 0)
			{
				HashSet<string> hashSet = new HashSet<string>(_driverSnapshot?.BlockedHardwareIds?.Select((BlockedDriverEntry b) => b.HardwareId) ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
				foreach (PnpDeviceItem installedDevice in _installedDeviceList)
				{
					installedDevice.IsBlocked = hashSet.Contains(installedDevice.HardwareId);
				}
				ApplyDeviceFilter();
			}
			await RunDriverVerificationAsync();
		});
	}

	private void OpenDriverListPicker_Click(object sender, RoutedEventArgs e)
	{
		DriverDevicePickerWindow.ShowDialogOn(this, startInTreeMode: false, async () =>
		{
			await ReloadDriverStateAndSaveAsync();
			if (_installedDeviceList != null && _installedDeviceList.Count > 0)
			{
				HashSet<string> hashSet = new HashSet<string>(_driverSnapshot?.BlockedHardwareIds?.Select((BlockedDriverEntry b) => b.HardwareId) ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
				foreach (PnpDeviceItem installedDevice in _installedDeviceList)
				{
					installedDevice.IsBlocked = hashSet.Contains(installedDevice.HardwareId);
				}
				ApplyDeviceFilter();
			}
			await RunDriverVerificationAsync();
		});
	}

	private async Task<bool> LoadDriverBlockStateAsync()
	{
		if (_driverBusy)
		{
			return false;
		}
		_driverBusy = true;
		try
		{
			DriverBlockSnapshot driverBlockSnapshot = (_driverSnapshot = await Task.Run((Func<DriverBlockSnapshot>)DriverBlockService.ReadSnapshot));
			try
			{
				if (driverBlockSnapshot.BlockedHardwareIds != null && _installedDeviceList != null && _installedDeviceList.Count > 0)
				{
					foreach (BlockedDriverEntry entry in driverBlockSnapshot.BlockedHardwareIds)
					{
						if (entry == null || string.IsNullOrWhiteSpace(entry.HardwareId))
						{
							continue;
						}
						PnpDeviceItem pnpDeviceItem = _installedDeviceList.FirstOrDefault((PnpDeviceItem d) => string.Equals(d.HardwareId, entry.HardwareId, StringComparison.OrdinalIgnoreCase) || (d.AllHardwareIds != null && d.AllHardwareIds.Any((string h) => string.Equals(h, entry.HardwareId, StringComparison.OrdinalIgnoreCase))));
						if (pnpDeviceItem != null)
						{
							entry.DeviceName = pnpDeviceItem.Name;
							entry.ClassDisplay = pnpDeviceItem.DeviceClassDisplay;
						}
						else if (string.Equals(entry.DeviceName, entry.HardwareId, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(entry.DeviceName))
						{
							entry.DeviceName = entry.HardwareId + " (không nhận diện được tên)";
						}
					}
				}
			}
			catch
			{
			}
			bool globalExcludeWUDrivers = driverBlockSnapshot.GlobalExcludeWUDrivers;
			bool flag = driverBlockSnapshot.TotalBlockedDevices > 0;
			if (TxtTwoLayerStatus != null)
			{
				TextBlock txtTwoLayerStatus = TxtTwoLayerStatus;
				string text;
				if (globalExcludeWUDrivers & flag)
				{
					text = "✓ ĐANG CHẶN — Windows không tải driver mới và không cài đè driver cho " + driverBlockSnapshot.TotalBlockedDevices + " thiết bị.";
				}
				else if (globalExcludeWUDrivers)
				{
					text = "◐ Chặn MỘT PHẦN — Windows không tải driver qua Update, nhưng vẫn có thể cài driver từ nguồn khác. Bấm “Chặn tất cả” để khóa đủ.";
				}
				else
				{
					text = (flag ? ("◐ Đang chặn riêng " + driverBlockSnapshot.TotalBlockedDevices + " thiết bị — thiết bị khác vẫn tự cập nhật driver.") : "○ CHƯA CHẶN — Windows Update có thể tự tải và cài đè driver.");
				}
				txtTwoLayerStatus.Text = text;
				TextBlock txtTwoLayerStatus2 = TxtTwoLayerStatus;
				DependencyProperty foregroundProperty = TextBlock.ForegroundProperty;
				string name;
				if (globalExcludeWUDrivers & flag)
				{
					name = "OkBrush";
				}
				else
				{
					name = ((globalExcludeWUDrivers | flag) ? "WarnBrush" : "TextMutedBrush");
				}
				txtTwoLayerStatus2.SetResourceReference(foregroundProperty, name);
				TxtTwoLayerStatus.ToolTip = (globalExcludeWUDrivers ? "Tầng TẢI: đang chặn (ExcludeWUDriversInQualityUpdate=1)" : "Tầng TẢI: không chặn") + "\n" + (flag ? ("Tầng CÀI: DenyDeviceIDs cho " + driverBlockSnapshot.TotalBlockedDevices + " mã phần cứng") : "Tầng CÀI: không chặn thiết bị nào");
			}
			if (HeroDriver != null)
			{
				if (_heroDriverSubtitle != null)
				{
					HeroDriver.Subtitle = _heroDriverSubtitle;
					_heroDriverSubtitle = null;
				}
				HeroDriver.Kind = ((globalExcludeWUDrivers & flag) ? HeroKind.Locked : ((!(globalExcludeWUDrivers | flag)) ? HeroKind.Open : HeroKind.Partial));
				HeroBanner heroDriver = HeroDriver;
				string title;
				if (globalExcludeWUDrivers & flag)
				{
					title = "Đã chặn driver tự cập nhật";
				}
				else
				{
					title = ((globalExcludeWUDrivers | flag) ? "Đang chặn một phần" : "Chưa chặn driver tự cập nhật");
				}
				heroDriver.Title = title;
				HeroDriver.ActionText = ((globalExcludeWUDrivers & flag) ? L("ÁP LẠI CHẶN", "REAPPLY BLOCK") : L("CHẶN TẤT CẢ (MỘT CHẠM)", "BLOCK ALL (1-CLICK)"));
				HeroDriver.ShowSecondaryAction = globalExcludeWUDrivers | flag;
				HeroDriver.SecondaryActionText = L("BỎ CHẶN", "UNBLOCK");
				HeroDriver.SecondaryActionEnabled = (globalExcludeWUDrivers | flag) && !_driverOpBusy;
				HeroDriver.LiveText = (globalExcludeWUDrivers ? "TẢI: CHẶN" : "TẢI: MỞ") + " · " + (flag ? ("CÀI: CHẶN " + driverBlockSnapshot.TotalBlockedDevices + " THIẾT BỊ") : "CÀI: MỞ");
				HeroDriver.StatusLine = ((globalExcludeWUDrivers & flag) ? "Driver đang chạy giữ nguyên · Muốn cài driver mới: bấm BỎ CHẶN, cài xong bấm CHẶN lại." : "Bấm CHẶN TẤT CẢ: 1 lần là xong, có thể bỏ chặn bất cứ lúc nào.");
			}
			if (SwGlobalDriver != null)
			{
				SwGlobalDriver.IsEnabled = !_driverOpBusy;
				SwGlobalDriver.IsChecked = driverBlockSnapshot.GlobalExcludeWUDrivers;
			}
			if (TxtGlobalDriverState != null)
			{
				TxtGlobalDriverState.Text = (driverBlockSnapshot.GlobalExcludeWUDrivers ? "✓ ĐANG BẬT: Windows Update bị cấm tự động tải hoặc cập nhật driver cho mọi phần cứng." : "ĐANG TẮT: Cho phép Windows Update tự tìm và tải driver cho các thiết bị.");
			}
			if (LstBlockedDrivers != null)
			{
				LstBlockedDrivers.ItemsSource = driverBlockSnapshot.BlockedHardwareIds;
				TxtNoBlockedDriversHint.Visibility = ((driverBlockSnapshot.BlockedHardwareIds.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
			}
			TxtBlockedDevicesCount.Text = driverBlockSnapshot.TotalBlockedDevices.ToString();
			return true;
		}
		catch (Exception ex)
		{
			if (HeroDriver != null)
			{
				HeroDriver.Kind = HeroKind.Warning;
				HeroDriver.Title = "Lỗi đọc trạng thái chặn driver";
				if (_heroDriverSubtitle == null)
				{
					_heroDriverSubtitle = HeroDriver.Subtitle;
				}
				HeroDriver.Subtitle = ex.Message;
			}
			return false;
		}
		finally
		{
			_driverBusy = false;
		}
	}

	private async void GlobalDriverToggle_Click(object sender, RoutedEventArgs e)
	{
		bool wantBlock = SwGlobalDriver.IsChecked == true;
		if (!ElevationService.RequireAdmin())
		{
			SwGlobalDriver.IsChecked = !wantBlock;
			Status("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		if (_driverBusy || _driverSnapshot == null || !BeginDriverOp())
		{
			SwGlobalDriver.IsChecked = !wantBlock;
			return;
		}
		string title = (wantBlock ? "Chặn toàn bộ driver tự cập nhật?" : "Mở lại cập nhật driver?");
		string bodyText = (wantBlock ? "Bật chính sách ExcludeWUDriversInQualityUpdate, MDM PolicyManager và SearchOrderConfig?\n\n• Windows Update sẽ hoàn toàn KHÔNG tự ý tải hoặc cài đè driver mới cho bất kỳ thiết bị nào trên máy.\n• Giúp máy tính hoạt động ổn định, tránh tình trạng Windows tự hạ cấp driver GPU hoặc gây mất âm thanh." : "Cho phép Windows Update tự động tìm và cập nhật driver trở lại?\n\nChính sách ExcludeWUDriversInQualityUpdate sẽ được gỡ bỏ.");
		if (!ShowFluentConfirm(this, title, "Chính sách Windows Update", bodyText, wantBlock ? "Bật chặn driver" : "Mở cập nhật", !wantBlock))
		{
			SwGlobalDriver.IsChecked = !wantBlock;
			EndDriverOp();
			return;
		}
		try
		{
			await Task.Run(() =>
			{
				DriverBlockService.SetGlobalDriverBlock(wantBlock);
			});
			await ReloadDriverStateAndSaveAsync();
			await RunDriverVerificationAsync();
		}
		catch (Exception ex)
		{
			SwGlobalDriver.IsChecked = !wantBlock;
			ShowFluentAlert(this, "Không thể cập nhật chính sách", "Quyền Administrator", ex.Message);
		}
		finally
		{
			EndDriverOp();
		}
	}

	private async void ScanDevices_Click(object sender, RoutedEventArgs e)
	{
		if (BtnScanDevices != null)
		{
			BtnScanDevices.IsEnabled = false;
		}
		if (TxtDeviceScanStatus != null)
		{
			TxtDeviceScanStatus.Text = "Đang quét danh sách thiết bị phần cứng thực tế qua PnP & WMI SignedDriver...";
		}
		try
		{
			using (ActivityScope())
			{
				_installedDeviceList = (await DriverBlockService.ScanInstalledDevicesAsync()) ?? new List<PnpDeviceItem>();
				if (TxtDeviceScanStatus != null)
				{
					TxtDeviceScanStatus.Text = $"✓ Quét xong: Tìm thấy {_installedDeviceList.Count} thiết bị phần cứng. Bạn cũng có thể mở Popup Device Manager để xem dạng cây phân cấp.";
				}
				ApplyDeviceFilter();
			}
		}
		catch (Exception ex)
		{
			if (TxtDeviceScanStatus != null)
			{
				TxtDeviceScanStatus.Text = "Lỗi khi quét thiết bị: " + ex.Message;
			}
		}
		finally
		{
			if (BtnScanDevices != null)
			{
				BtnScanDevices.IsEnabled = true;
			}
		}
	}

	private void ApplyDeviceFilter()
	{
		if (_installedDeviceList == null || LstAvailableDevices == null)
		{
			return;
		}
		string query = ToolsSearchCore.Normalize(TxtDeviceSearch?.Text ?? "");
		int catIdx = CmbDeviceCategory?.SelectedIndex ?? 0;
		IEnumerable<PnpDeviceItem> candidates = _installedDeviceList.Where((PnpDeviceItem d) =>
		{
			if (catIdx == 1 && d.DeviceClass != "Display")
			{
				return false;
			}
			if (catIdx == 2 && d.DeviceClass != "Audio")
			{
				return false;
			}
			if (catIdx == 3 && d.DeviceClass != "Network")
			{
				return false;
			}
			if (catIdx == 4 && d.DeviceClass != "Touchpad")
			{
				return false;
			}
			return (catIdx != 5 || !(d.DeviceClass != "Bluetooth")) ? true : false;
		});
		List<PnpDeviceItem> list = _aiDevices.Apply(_installedDeviceList, candidates, (PnpDeviceItem d) => string.IsNullOrEmpty(query) || ToolsSearchCore.ContainsNormalized(d.Name ?? "", query) || ToolsSearchCore.ContainsNormalized(d.Manufacturer ?? "", query) || ToolsSearchCore.ContainsNormalized(d.HardwareId ?? "", query), TxtDeviceSearch?.Text, () =>
		{
			ApplyDeviceFilter();
		});
		LstAvailableDevices.ItemsSource = null;
		LstAvailableDevices.ItemsSource = list;
		LstAvailableDevices.Tag = TxtDeviceSearch?.Text?.Trim() ?? "";
		if (TxtAvailableDevicesEmpty != null)
		{
			TxtAvailableDevicesEmpty.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (TxtDeviceSearchCount != null)
		{
			if (!string.IsNullOrEmpty(query))
			{
				TxtDeviceSearchCount.Text = list.Count + " / " + _installedDeviceList.Count + " thiết bị";
				TxtDeviceSearchCount.Visibility = Visibility.Visible;
			}
			else
			{
				TxtDeviceSearchCount.Visibility = Visibility.Collapsed;
			}
		}
	}

	private void DeviceFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		ApplyDeviceFilter();
	}

	private void DeviceSearch_TextChanged(object sender, TextChangedEventArgs e)
	{
		ApplyDeviceFilter();
	}

	private async void BlockSpecificDevice_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			Status("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (!(sender is System.Windows.Controls.Button { Tag: var tag }))
			{
				return;
			}
			PnpDeviceItem device = tag as PnpDeviceItem;
			if (device == null)
			{
				return;
			}
			if (string.IsNullOrWhiteSpace(device.HardwareId))
			{
				ShowFluentAlert(this, "Không có Hardware ID", "Lỗi", "Thiết bị này không có mã Hardware ID hợp lệ để chặn.");
			}
			else
			{
				if (!BeginDriverOp())
				{
					return;
				}
				try
				{
					if (device.IsBlocked)
					{
						await Task.Run(() =>
						{
							DriverBlockService.UnblockDeviceHardwareId(device.HardwareId);
						});
						device.IsBlocked = false;
						Status("Đã mở khóa cập nhật driver cho: " + device.Name);
					}
					else
					{
						if (!ShowFluentConfirm(this, "Chặn cập nhật driver cho thiết bị này?", "Windows sẽ KHÔNG tự cài/đè driver mới cho thiết bị", $"Thiết bị: {device.Name}\nLoại: {device.DeviceClassDisplay}\nHardware ID: {device.HardwareId}\n\n" + "Nếu chặn nhầm card màn hình hoặc Wi-Fi, thiết bị có thể bị lỗi hình/mất mạng khi Windows cập nhật. Bạn có thể Mở khóa lại bất cứ lúc nào.", "Chặn thiết bị này", isDanger: true))
						{
							return;
						}
						await Task.Run(() =>
						{
							DriverBlockService.BlockDeviceHardwareId(device.HardwareId, device.Name, device.DeviceClassDisplay);
						});
						device.IsBlocked = true;
						Status($"Đã khóa chặn cập nhật driver cho: {device.Name} ({device.HardwareId})");
					}
					await ReloadDriverStateAndSaveAsync();
					ApplyDeviceFilter();
					await RunDriverVerificationAsync();
				}
				catch (Exception ex)
				{
					ShowFluentAlert(this, "Lỗi khi ghi chính sách", "Quyền Administrator", ex.Message);
				}
				finally
				{
					EndDriverOp();
				}
			}
		}
	}

	private async void UnblockSpecificDevice_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			Status("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (!(sender is System.Windows.Controls.Button { Tag: var tag }))
			{
				return;
			}
			BlockedDriverEntry entry = tag as BlockedDriverEntry;
			if (entry == null || !BeginDriverOp())
			{
				return;
			}
			try
			{
				await Task.Run(() =>
				{
					DriverBlockService.UnblockDeviceHardwareId(entry.HardwareId);
				});
				await ReloadDriverStateAndSaveAsync();
				if (_installedDeviceList != null)
				{
					foreach (PnpDeviceItem installedDevice in _installedDeviceList)
					{
						if (string.Equals(installedDevice.HardwareId, entry.HardwareId, StringComparison.OrdinalIgnoreCase))
						{
							installedDevice.IsBlocked = false;
						}
					}
					ApplyDeviceFilter();
				}
				await RunDriverVerificationAsync();
				Status("Đã bỏ chặn mã phần cứng: " + entry.HardwareId);
			}
			catch (Exception ex)
			{
				ShowFluentAlert(this, "Lỗi khi xóa chính sách", "Quyền Administrator", ex.Message);
			}
			finally
			{
				EndDriverOp();
			}
		}
	}

	private async void UnblockAllDrivers_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			Status("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (_driverSnapshot == null || _driverSnapshot.TotalBlockedDevices == 0 || !ShowFluentConfirm(this, "Gỡ bỏ toàn bộ danh sách chặn driver cụ thể?", "Mở khóa toàn bộ", "Tất cả các mã Hardware IDs đang bị chặn sẽ được gỡ khỏi chính sách Device Installation Restrictions\\DenyDeviceIDs.", "Xóa toàn bộ chặn", isDanger: true) || !BeginDriverOp())
			{
				return;
			}
			try
			{
				await Task.Run((Action)DriverBlockService.ClearAllBlockedDevices);
				await ReloadDriverStateAndSaveAsync();
				if (_installedDeviceList != null)
				{
					HashSet<string> hashSet = new HashSet<string>(_driverSnapshot?.BlockedHardwareIds?.Select((BlockedDriverEntry b) => b.HardwareId) ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
					foreach (PnpDeviceItem installedDevice in _installedDeviceList)
					{
						installedDevice.IsBlocked = hashSet.Contains(installedDevice.HardwareId);
					}
					ApplyDeviceFilter();
				}
				await RunDriverVerificationAsync();
			}
			catch (Exception ex)
			{
				ShowFluentAlert(this, "Lỗi khi xóa", "Quyền Administrator", ex.Message);
			}
			finally
			{
				EndDriverOp();
			}
		}
	}

	private async Task RunDriverVerificationAsync(bool includeGpresult = true, bool includeRawLog = true)
	{
		_ = 3;
		try
		{
			if (TxtDriverVerifyReport != null)
			{
				TxtDriverVerifyReport.Text = "Đang xác minh chéo (Registry API · reg.exe · gpresult)...";
			}
			DriverBlockVerify.ExpectedState expected = LoadDriverBlockExpectedState();
			Task<DriverBlockVerify.PolicyReading> task = Task.Run((Func<DriverBlockVerify.PolicyReading>)DriverBlockService.ReadRegistryPolicyReading);
			Task<DriverBlockVerify.PolicyReading> regExeTask = DriverBlockService.ReadRegExePolicyReadingAsync();
			DriverBlockVerify.Report report = DriverBlockVerify.Verify(gpresult: await (includeGpresult ? DriverBlockService.ReadGpresultPolicyReadingAsync() : Task.FromResult(new DriverBlockVerify.PolicyReading
			{
				Available = false,
				Error = "Không chạy gpresult (kiểm tra nhanh)"
			})), expected: expected, registry: await task, regExe: await regExeTask);
			if (TxtDriverVerifyReport != null)
			{
				TxtDriverVerifyReport.Text = DriverBlockVerify.RenderReport(report);
			}
			if (TxtDriverBlockDrift != null)
			{
				TxtDriverBlockDrift.Visibility = ((!report.ChangedVsApplied) ? Visibility.Collapsed : Visibility.Visible);
			}
			if (BtnReapplyDriverBlock != null)
			{
				BtnReapplyDriverBlock.Visibility = ((!report.ChangedVsApplied) ? Visibility.Collapsed : Visibility.Visible);
			}
			if (includeRawLog && TxtDriverVerifyLog != null)
			{
				TxtDriverVerifyLog.Text = "Đang đối chiếu Registry 64-bit thực tế bằng reg.exe...";
				string text = await DriverBlockService.VerifyDriverBlockDeepAsync();
				TxtDriverVerifyLog.Text = text;
			}
		}
		catch (Exception ex)
		{
			if (TxtDriverVerifyReport != null)
			{
				TxtDriverVerifyReport.Text = "Lỗi khi xác minh chéo: " + ex.Message;
			}
			if (TxtDriverVerifyLog != null)
			{
				TxtDriverVerifyLog.Text = "Lỗi khi kiểm tra Registry: " + ex.Message;
			}
		}
	}

	private async void VerifyDriverBlock_Click(object sender, RoutedEventArgs e)
	{
		using (ActivityScope())
		{
			await RunDriverVerificationAsync();
		}
	}

	private async void RefreshGpDriver_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			TxtDriverVerifyLog.Text += "\nTính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.";
			return;
		}
		if (BtnGpUpdateDriver != null)
		{
			BtnGpUpdateDriver.IsEnabled = false;
		}
		try
		{
			TxtDriverVerifyLog.Text += "\nĐang chạy gpupdate.exe /target:computer /force...";
			using (ActivityScope())
			{
				bool flag = await DriverBlockService.RefreshGpUpdateAsync();
				TxtDriverVerifyLog.Text += (flag ? "\n→ Áp dụng Group Policy thành công." : L("\n→ gpupdate thất bại hoặc quá 30 giây — chính sách có thể chưa được nạp lại. Thử lại hoặc khởi động lại máy.", "\n→ gpupdate failed or timed out after 30 seconds — policy may not be reloaded. Try again or restart the PC."));
			}
		}
		catch (Exception ex)
		{
			TextBlock txtDriverVerifyLog = TxtDriverVerifyLog;
			txtDriverVerifyLog.Text = txtDriverVerifyLog.Text + "\nLỗi gpupdate: " + ex.Message;
		}
		finally
		{
			if (BtnGpUpdateDriver != null)
			{
				BtnGpUpdateDriver.IsEnabled = true;
			}
		}
	}

	private void CopyDriverCmd_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			string text = "reg query \"HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\" /v ExcludeWUDriversInQualityUpdate /reg:64 & reg query \"HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceInstall\\Restrictions\\DenyDeviceIDs\" /reg:64";
			System.Windows.Clipboard.SetText(text);
			ShowFluentAlert(this, "Đã sao chép lệnh", "PowerShell / CMD", "Đã chép lệnh kiểm tra Registry vào Clipboard:\n\n" + text, isWarning: false);
		}
		catch
		{
		}
	}

	private void UpdateStartupSummaryUi()
	{
		int count = _startupAppList.Count;
		int num = Enumerable.Count(_startupAppList, (StartupAppItem x) => x.IsEnabled);
		int value = count - num;
		int num2 = Enumerable.Count(_startupAppList, StartupAppsService.ShouldOptimize);
		if (TxtStartupTotal != null)
		{
			TxtStartupTotal.Text = count.ToString();
		}
		if (TxtStartupEnabled != null)
		{
			TxtStartupEnabled.Text = num.ToString();
		}
		if (TxtStartupDisabled != null)
		{
			TxtStartupDisabled.Text = value.ToString();
		}
		if (TxtStartupHigh != null)
		{
			TxtStartupHigh.Text = num2.ToString();
		}
		if (HeroStartup != null)
		{
			HeroStartup.Kind = ((num2 == 0) ? HeroKind.Locked : ((num2 > 2) ? HeroKind.Open : HeroKind.Partial));
			HeroStartup.Title = ((num2 == 0) ? L("Danh sách khởi động đã tối ưu gọn\u00a0nhẹ", "Startup list is already\u00a0lean") : L($"Phát hiện {num2} ứng dụng phụ đang chạy ngầm khi bật\u00a0máy", $"Found {num2} background apps running at\u00a0startup"));
			HeroStartup.Subtitle = $"Tổng {count} mục khởi động ({num} đang bật, {value} đã tắt). Bấm 'TỐI ƯU KHỞI ĐỘNG 1 CHẠM' để tắt nhanh các phần mềm nặng không thuộc hệ thống.";
			HeroStartup.StatusLine = L($"Tổng:\u00a0{count}\u00a0ứng\u00a0dụng · Đang\u00a0bật:\u00a0{num}\nĐã\u00a0tắt:\u00a0{value} · Khuyên\u00a0tắt:\u00a0{num2}", $"Total:\u00a0{count}\u00a0apps · Enabled:\u00a0{num}\nDisabled:\u00a0{value} · Suggested\u00a0off:\u00a0{num2}");
			HeroStartup.LiveText = "TRỰC TIẾP · " + DateTime.Now.ToString("HH:mm:ss");
		}
	}

	private async Task LoadStartupAppsAsync()
	{
		if (_startupLoading)
		{
			return;
		}
		_startupLoading = true;
		Action restorePos = KeepListPosition(PageStartup, LstStartupApps, StartupItemKey);
		try
		{
			if (TxtStartupStatus != null)
			{
				TxtStartupStatus.Text = "Đang quét danh sách ứng dụng khởi động và trích xuất biểu tượng phần mềm...";
			}
			_startupAppList = (await Task.Run((Func<List<StartupAppItem>>)StartupAppsService.GetAllStartupApps)) ?? new List<StartupAppItem>();
			UpdateStartupSummaryUi();
			if (TxtStartupStatus != null)
			{
				TxtStartupStatus.Text = $"✓ Đã tải {_startupAppList.Count} ứng dụng khởi động (kèm biểu tượng thực tế và đánh giá mức ảnh hưởng).";
			}
			ApplyStartupFilter();
			restorePos();
		}
		catch (Exception ex)
		{
			if (TxtStartupStatus != null)
			{
				TxtStartupStatus.Text = "Lỗi khi đọc ứng dụng khởi động: " + ex.Message;
			}
		}
		finally
		{
			_startupLoading = false;
		}
	}

	private Action KeepListPosition(ScrollViewer page, System.Windows.Controls.ListBox list, Func<object, string> key)
	{
		double offset = page?.VerticalOffset ?? 0.0;
		string selKey = null;
		try
		{
			if (list?.SelectedItem != null)
			{
				selKey = key(list.SelectedItem);
			}
		}
		catch
		{
		}
		return () =>
		{
			if (list != null && selKey != null)
			{
				try
				{
					foreach (object item in (IEnumerable)list.Items)
					{
						if (string.Equals(key(item), selKey, StringComparison.Ordinal))
						{
							list.SelectedItem = item;
							break;
						}
					}
				}
				catch
				{
				}
			}
			if (page != null && !(offset <= 0.0))
			{
				try
				{
					page.UpdateLayout();
					page.ScrollToVerticalOffset(offset);
				}
				catch
				{
				}
				Dispatcher.BeginInvoke((Action)(() =>
				{
					try
					{
						page.ScrollToVerticalOffset(offset);
					}
					catch
					{
					}
				}), DispatcherPriority.Loaded);
				Dispatcher.BeginInvoke((Action)(() =>
				{
					try
					{
						page.ScrollToVerticalOffset(offset);
					}
					catch
					{
					}
				}), DispatcherPriority.ContextIdle);
			}
		};
	}

	private static string StartupItemKey(object o)
	{
		if (!(o is StartupAppItem startupAppItem))
		{
			return null;
		}
		return startupAppItem.Source.ToString() + "|" + startupAppItem.Name + "|" + startupAppItem.Command;
	}

	private static string BloatwareItemKey(object o)
	{
		if (!(o is BloatwareItem bloatwareItem))
		{
			return null;
		}
		return bloatwareItem.PackageFullName + "|" + bloatwareItem.Name + "|" + bloatwareItem.Publisher;
	}

	private static string RemovedBloatwareKey(object o)
	{
		return (o as RemovedBloatwareEntry)?.Id;
	}

	private void ApplyStartupFilter()
	{
		if (_startupAppList == null || LstStartupApps == null)
		{
			return;
		}
		Action action = KeepListPosition(PageStartup, LstStartupApps, StartupItemKey);
		string query = ToolsSearchCore.Normalize(TxtStartupSearch?.Text ?? "");
		int filterIdx = CmbStartupFilter?.SelectedIndex ?? 0;
		IEnumerable<StartupAppItem> candidates = _startupAppList.Where((StartupAppItem item) =>
		{
			if (filterIdx == 1 && !item.IsEnabled)
			{
				return false;
			}
			if (filterIdx == 2 && item.IsEnabled)
			{
				return false;
			}
			if (filterIdx == 3 && !StartupAppsService.ShouldOptimize(item))
			{
				return false;
			}
			if (filterIdx == 4 && item.Impact != StartupImpact.High)
			{
				return false;
			}
			return (filterIdx != 5 || item.IsSystemCritical) ? true : false;
		});
		List<StartupAppItem> list = _aiStartup.Apply(_startupAppList, candidates, (StartupAppItem item) => string.IsNullOrEmpty(query) || ToolsSearchCore.ContainsNormalized(item.Name ?? "", query) || ToolsSearchCore.ContainsNormalized(item.Publisher ?? "", query) || ToolsSearchCore.ContainsNormalized(item.Command ?? "", query), TxtStartupSearch?.Text, () =>
		{
			ApplyStartupFilter();
		});
		LstStartupApps.ItemsSource = null;
		LstStartupApps.ItemsSource = list;
		LstStartupApps.Tag = TxtStartupSearch?.Text?.Trim() ?? "";
		if (TxtStartupEmptyHint != null)
		{
			TxtStartupEmptyHint.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (TxtStartupSearchCount != null)
		{
			if (!string.IsNullOrEmpty(query))
			{
				TxtStartupSearchCount.Text = list.Count + " / " + _startupAppList.Count + " ứng dụng";
				TxtStartupSearchCount.Visibility = Visibility.Visible;
			}
			else
			{
				TxtStartupSearchCount.Visibility = Visibility.Collapsed;
			}
		}
		action();
	}

	private void StartupSearch_TextChanged(object sender, TextChangedEventArgs e)
	{
		ApplyStartupFilter();
	}

	private void StartupFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		ApplyStartupFilter();
	}

	private async void StartupRefresh_Click(object sender, RoutedEventArgs e)
	{
		using (ActivityScope())
		{
			await LoadStartupAppsAsync();
		}
	}

	private void StartupToggle_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is ToggleButton { Tag: StartupAppItem tag, IsChecked: var isChecked } toggleButton))
		{
			return;
		}
		bool valueOrDefault = isChecked == true;
		if (StartupAppsService.IsMachineEntry(tag) && !ElevationService.RequireAdmin())
		{
			toggleButton.IsChecked = !valueOrDefault;
			ShowFluentAlert(this, L("Không thể cập nhật", "Could not update"), L("Cần quyền Administrator", "Administrator rights required"), LanguageManager.T("elev.needadmin"));
			return;
		}
		try
		{
			StartupAppsService.SetStartupItemEnabled(tag, valueOrDefault);
			tag.IsEnabled = valueOrDefault;
			UpdateStartupSummaryUi();
			ApplyStartupFilter();
			if (TxtStartupStatus != null)
			{
				TxtStartupStatus.Text = (valueOrDefault ? "✓ Đã bật" : "✓ Đã tắt") + " khởi động cùng Windows cho: " + tag.Name + ".";
			}
		}
		catch (Exception ex)
		{
			toggleButton.IsChecked = !valueOrDefault;
			ShowFluentAlert(this, "Không thể cập nhật", "Quyền hạn hệ thống", "Không thể " + (valueOrDefault ? "bật" : "tắt") + " ứng dụng khởi động: " + ex.Message);
		}
	}

	private void StartupOptimize_Click(object sender, RoutedEventArgs e)
	{
		if (_startupAppList == null || _startupAppList.Count == 0)
		{
			return;
		}
		List<StartupAppItem> list = _startupAppList.Where(StartupAppsService.ShouldOptimize).ToList();
		if (list.Count == 0)
		{
			ShowFluentAlert(this, "Khởi động đã tối ưu", "Tối ưu khởi động 1 chạm", "Tất cả các ứng dụng nặng không cần thiết đều đã được tắt! Các mục còn lại là dịch vụ hệ thống, bảo mật hoặc âm thanh nên giữ nguyên.", isWarning: false);
			return;
		}
		string text = string.Join("\n• ", from x in list.Take(8)
			select x.Name + " (" + x.ImpactText + ")");
		if (list.Count > 8)
		{
			text += $"\n... và {list.Count - 8} ứng dụng khác";
		}
		if (!ShowFluentConfirm(this, $"Tắt {list.Count} ứng dụng khởi động gây nặng máy?", "Tối ưu tốc độ khởi động Windows (1 chạm)", "CA05 sẽ tạm tắt tự khởi động cho các phần mềm sau (không gỡ phần mềm, bạn vẫn mở dùng bình thường khi cần):\n• " + text + "\n\nCác dịch vụ hệ thống, Windows Security và Driver âm thanh/đồ họa được bảo vệ giữ nguyên.", "Tối ưu ngay"))
		{
			return;
		}
		int value = StartupAppsService.OptimizeRecommendedStartupApps(list, out var failed);
		UpdateStartupSummaryUi();
		ApplyStartupFilter();
		if (failed.Count == 0)
		{
			ShowFluentAlert(this, "Hoàn tất tối ưu khởi động", "Thành công", $"Đã tắt tự khởi động cho {value} ứng dụng phụ giúp máy bật nhanh và tiết kiệm RAM hơn.", isWarning: false);
			return;
		}
		string text2 = string.Join("\n• ", from x in failed.Take(8)
			select x.Name) + ((failed.Count > 8) ? "\n…" : "");
		bool flag = !ElevationService.RequireAdmin() && failed.Any(StartupAppsService.IsMachineEntry);
		ShowFluentAlert(this, L("Tối ưu khởi động chưa trọn vẹn", "Startup optimization incomplete"), L($"Đã tắt {value}/{list.Count} ứng dụng", $"Disabled {value}/{list.Count} apps"), L($"Không tắt được {failed.Count} mục:\n• ", $"Could not disable {failed.Count} items:\n• ") + text2 + (flag ? ("\n\n" + LanguageManager.T("elev.needadmin")) : ""));
	}

	private async void StartupAddApp_Click(object sender, RoutedEventArgs e)
	{
		_ = 1;
		try
		{
			Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
			{
				Title = L("Chọn phần mềm (.exe) muốn thêm vào Khởi động cùng Windows", "Choose the app (.exe) to add to Windows startup"),
				Filter = L("Ứng dụng thực thi (*.exe;*.bat;*.cmd)|*.exe;*.bat;*.cmd|Tất cả tệp (*.*)|*.*", "Executables (*.exe;*.bat;*.cmd)|*.exe;*.bat;*.cmd|All files (*.*)|*.*")
			};
			if (openFileDialog.ShowDialog(this) != true || !File.Exists(openFileDialog.FileName))
			{
				return;
			}
			string appName = Path.GetFileNameWithoutExtension(openFileDialog.FileName);
			using (ActivityScope())
			{
				string exe = openFileDialog.FileName;
				await Task.Run(() =>
				{
					StartupAppsService.AddStartupApp(appName, exe);
				});
				await LoadStartupAppsAsync();
				Status("Đã thêm '" + appName + "' vào danh sách khởi động cùng Windows.");
			}
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Thêm ứng dụng khởi động", "Không thể thêm", ex.Message);
		}
	}

	private void StartupOpenItemLocation_Click(object sender, RoutedEventArgs e)
	{
		if (sender is System.Windows.Controls.Button { Tag: StartupAppItem tag })
		{
			try
			{
				StartupAppsService.OpenFileLocation(tag);
			}
			catch (Exception ex)
			{
				ShowFluentAlert(this, "Mở vị trí tệp", "Không tìm thấy tệp thực thi", ex.Message);
			}
		}
	}

	private async void StartupDeleteItem_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is System.Windows.Controls.Button { Tag: var tag }))
		{
			return;
		}
		StartupAppItem item = tag as StartupAppItem;
		if (item == null || !ShowFluentConfirm(this, "Xóa mục khởi động '" + item.Name + "'?", "Xóa khỏi danh sách khởi động", $"Lệnh: {item.Command}\nNguồn: {item.SourceDisplayName}\n\nThao tác này chỉ xóa mục đăng ký tự chạy lúc bật máy (không xóa phần mềm gốc). Nếu chỉ muốn tạm ngưng, hãy dùng công tắc Bật/Tắt bên phải.", "Xóa mục khởi động", isDanger: true))
		{
			return;
		}
		if (StartupAppsService.IsMachineEntry(item) && !ElevationService.RequireAdmin())
		{
			ShowFluentAlert(this, "Không thể xóa mục khởi động", "Cần quyền Administrator", LanguageManager.T("elev.needadmin"));
			return;
		}
		try
		{
			using (ActivityScope())
			{
				bool deleted = await Task.Run(() => StartupAppsService.DeleteStartupEntry(item));
				await LoadStartupAppsAsync();
				if (deleted)
				{
					Status(L($"Đã xóa mục khởi động: {item.Name} (bản sao lưu: {StartupAppsService.DeletedBackupPath})", $"Deleted startup entry: {item.Name} (backup: {StartupAppsService.DeletedBackupPath})"));
				}
				else
				{
					ShowFluentAlert(this, "Không thể xóa mục khởi động", item.Name, L("Windows không cho xóa mục này (thiếu quyền, tệp đang bị khóa hoặc mục không còn tồn tại). Bấm Làm mới để xem trạng thái thật.", "Windows did not allow deleting this entry (missing rights, file locked, or the entry no longer exists). Click Refresh to see the actual state."));
				}
			}
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Không thể xóa mục khởi động", "Cần quyền Administrator", ex.Message);
		}
	}

	private async void StartupRestoreDeleted_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			List<StartupAppsService.DeletedStartupBackup> backups = StartupAppsService.LoadDeletedBackups();
			if (backups.Count == 0)
			{
				ShowFluentAlert(this, L("Khôi phục mục khởi động", "Restore Startup Entries"), L("Chưa có mục nào", "Nothing to restore"), L("Chưa có mục khởi động nào bị xóa bằng công cụ này.", "No startup entries have been deleted with this tool yet."), isWarning: false);
				return;
			}
			List<(string, string)> items = backups.Select((StartupAppsService.DeletedStartupBackup b) =>
			{
				bool flag = !string.IsNullOrWhiteSpace(b.FilePath);
				string text2 = (flag ? Path.GetFileName(b.FilePath) : b.ValueName);
				string text3 = b.DeletedAt.ToString("dd/MM/yyyy HH:mm");
				string text4 = (b.WasDisabled ? L(" · lúc xóa: đã tắt", " · when deleted: disabled") : "");
				string item = (flag ? ((string.IsNullOrWhiteSpace(b.BackupCopy) ? L(text3 + " · Thư mục Startup (tệp trong Thùng rác) · " + b.FilePath, text3 + " · Startup folder (file in Recycle Bin) · " + b.FilePath) : L(text3 + " · Thư mục Startup (có bản sao CA05) · " + b.FilePath, text3 + " · Startup folder (CA05 copy kept) · " + b.FilePath)) + text4) : ($"{text3} · {b.Hive}\\…\\{((b.SubKey ?? "").Contains("WOW6432Node") ? "WOW6432Node\\…\\Run" : "Run")} · {b.Command}" + text4));
				return (text2 ?? "", sub: item);
			}).ToList();
			CheckListDialog checkListDialog = new CheckListDialog(this, L("Khôi phục mục khởi động đã xóa", "Restore Deleted Startup Entries"), L("Tick các mục muốn thêm lại vào danh sách khởi động. Mục đang có sẵn sẽ được giữ nguyên, không ghi đè.", "Tick the entries to add back to startup. Entries that already exist are left unchanged."), items, L("Khôi phục đã chọn", "Restore Selected"));
			if (checkListDialog.ShowDialog() != true)
			{
				return;
			}
			List<StartupAppsService.DeletedStartupBackup> list = checkListDialog.SelectedIndices.Select((int i) => backups[i]).ToList();
			if (list.Any((StartupAppsService.DeletedStartupBackup b) => string.Equals(b.Hive, "HKLM", StringComparison.OrdinalIgnoreCase)) && !ElevationService.RequireAdmin())
			{
				ShowFluentAlert(this, L("Khôi phục mục khởi động", "Restore Startup Entries"), L("Cần quyền Administrator", "Administrator rights required"), LanguageManager.T("elev.needadmin"));
				return;
			}
			int ok = 0;
			int exists = 0;
			int bin = 0;
			int fail = 0;
			int lost = 0;
			int conflict = 0;
			List<StartupAppsService.DeletedStartupBackup> list2 = new List<StartupAppsService.DeletedStartupBackup>();
			foreach (StartupAppsService.DeletedStartupBackup item2 in list)
			{
				switch (StartupAppsService.RestoreDeleted(item2))
				{
				case StartupAppsService.RestoreOutcome.Restored:
					ok++;
					list2.Add(item2);
					break;
				case StartupAppsService.RestoreOutcome.RestoredStateLost:
					lost++;
					break;
				case StartupAppsService.RestoreOutcome.AlreadyExists:
					exists++;
					list2.Add(item2);
					break;
				case StartupAppsService.RestoreOutcome.Conflict:
					conflict++;
					break;
				case StartupAppsService.RestoreOutcome.InRecycleBin:
					bin++;
					break;
				default:
					fail++;
					break;
				}
			}
			StartupAppsService.RemoveDeletedBackups(list2);
			using (ActivityScope())
			{
				await LoadStartupAppsAsync();
				string text = L($"Đã khôi phục {ok} mục", $"Restored {ok} entries");
				if (lost > 0)
				{
					text += L($" · {lost} mục đã thêm lại nhưng trạng thái chưa đúng và không gỡ lại được (hãy tắt bằng tay; vẫn giữ bản sao)", $" · {lost} re-added with the wrong state and could not be rolled back (disable them manually; backup kept)");
				}
				if (exists > 0)
				{
					text += L($" · {exists} mục đã có sẵn", $" · {exists} already present");
				}
				if (conflict > 0)
				{
					text += L($" · {conflict} mục trùng tên khác lệnh hoặc trạng thái bật/tắt do bên khác đặt (giữ nguyên, chưa ghi đè)", $" · {conflict} have the same name with a different command or an on/off state set by something else (left unchanged)");
				}
				if (fail > 0)
				{
					text += L($" · {fail} mục lỗi", $" · {fail} failed");
				}
				if (bin > 0)
				{
					text += L($" · {bin} tệp nằm trong Thùng rác", $" · {bin} files are in the Recycle Bin");
					ShowFluentAlert(this, L("Khôi phục mục khởi động", "Restore Startup Entries"), text, L("Tệp trong thư mục Startup đã được chuyển vào Thùng rác khi xóa. Mở Thùng rác, chuột phải tệp đó → Restore để đưa lại.", "Startup folder files were moved to the Recycle Bin when deleted. Open the Recycle Bin, right-click the file → Restore to bring it back."), isWarning: false);
				}
				Status(text);
			}
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, L("Khôi phục mục khởi động", "Restore Startup Entries"), L("Lỗi", "Error"), ex.Message);
		}
	}

	private void StartupOpenFolder_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
			if (!ShellLaunch.OpenFolder(folderPath))
			{
				ShowFluentAlert(this, "Lỗi mở thư mục", "Khởi động", "Không mở được: " + folderPath);
			}
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Lỗi mở thư mục", "Khởi động", ex.Message);
		}
	}

	private void AddStartupExtraButton()
	{
		try
		{
			if (BtnStartupTaskMgr?.Parent is System.Windows.Controls.Panel panel)
			{
				System.Windows.Controls.Button button = new System.Windows.Controls.Button
				{
					Content = L("\ud83d\udc41 RunOnce & tác vụ lúc đăng nhập (chỉ xem)", "\ud83d\udc41 RunOnce & sign-in tasks (view only)"),
					ToolTip = L("Xem các lệnh RunOnce và tác vụ Task Scheduler chạy lúc đăng nhập/khởi động — không thay đổi gì", "View RunOnce commands and Task Scheduler tasks that run at sign-in/startup — nothing is changed"),
					MinHeight = 32.0,
					Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
					Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
				};
				if (TryFindResource("BtnSoft") is Style style)
				{
					button.Style = style;
				}
				button.Click += StartupViewExtra_Click;
				panel.Children.Add(button);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Tools.StartupExtraBtn", ex);
		}
	}

	private async void StartupViewExtra_Click(object sender, RoutedEventArgs e)
	{
		System.Windows.Controls.Button b = sender as System.Windows.Controls.Button;
		if (b != null)
		{
			b.IsEnabled = false;
		}
		try
		{
			using (ActivityScope())
			{
				AppDialog.Show(this, await StartupExtraService.BuildReportAsync(), L("RunOnce & tác vụ lúc đăng nhập (chỉ xem)", "RunOnce & sign-in tasks (view only)"), MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
		}
		catch (Exception ex)
		{
			AppDialog.Show(this, L("Không đọc được: " + ex.Message, "Could not read: " + ex.Message), "CA05", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
		finally
		{
			if (b != null)
			{
				b.IsEnabled = true;
			}
		}
	}

	private void StartupOpenTaskMgr_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			Process.Start(new ProcessStartInfo
			{
				FileName = "taskmgr.exe",
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Lỗi mở Task Manager", "Windows", ex.Message);
		}
	}

	private void BloatwareTab_Checked(object sender, RoutedEventArgs e)
	{
		if (PnlBloatwareScanView != null && PnlBloatwareHistoryView != null && PnlAppRestore != null)
		{
			bool flag = TabBloatScan?.IsChecked.GetValueOrDefault() ?? false;
			bool flag2 = TabBloatHistory?.IsChecked.GetValueOrDefault() ?? false;
			bool flag3 = TabBloatRestore?.IsChecked.GetValueOrDefault() ?? false;
			PnlBloatwareScanView.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			PnlBloatwareHistoryView.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
			PnlAppRestore.Visibility = ((!flag3) ? Visibility.Collapsed : Visibility.Visible);
			if (flag2)
			{
				RefreshRemovedBloatwareHistory();
			}
			if (flag3)
			{
				EnsureAppRestoreLoaded();
			}
		}
	}

	private void RefreshRemovedBloatwareHistory()
	{
		try
		{
			Action action = KeepListPosition(PageBloatware, LstRemovedBloatware, RemovedBloatwareKey);
			_removedBloatwareHistory = BloatwareService.GetRemovedHistory(out var error) ?? new List<RemovedBloatwareEntry>();
			if (LstRemovedBloatware != null)
			{
				LstRemovedBloatware.ItemsSource = _removedBloatwareHistory;
			}
			action();
			if (TxtBloatHistoryEmpty != null)
			{
				if (_bloatHistoryEmptyText == null)
				{
					_bloatHistoryEmptyText = TxtBloatHistoryEmpty.Text;
				}
				TxtBloatHistoryEmpty.Text = (string.IsNullOrEmpty(error) ? _bloatHistoryEmptyText : error);
				TxtBloatHistoryEmpty.Visibility = ((_removedBloatwareHistory.Count != 0 && string.IsNullOrEmpty(error)) ? Visibility.Collapsed : Visibility.Visible);
			}
			if (!string.IsNullOrEmpty(error))
			{
				Status(error);
			}
			if (TxtBloatwareAv != null)
			{
				TxtBloatwareAv.Text = _removedBloatwareHistory.Count.ToString();
			}
			if (TxtBloatHistoryTabTitle != null)
			{
				TxtBloatHistoryTabTitle.Text = $"2. Đã gỡ & Hoàn tác / Tải lại ({_removedBloatwareHistory.Count})";
			}
		}
		catch
		{
		}
	}

	private async void BloatwareAllStore_Changed(object sender, RoutedEventArgs e)
	{
		if (IsLoaded)
		{
			await ScanBloatwareListAsync();
		}
	}

	private void BloatwareQuickClean_Click(object sender, RoutedEventArgs e)
	{
		if (_bloatwareList != null && _bloatwareList.Count != 0)
		{
			BloatwareSelectRecommended_Click(sender, e);
			BloatwareUninstallSelected_Click(sender, e);
		}
	}

	private async Task ScanBloatwareListAsync()
	{
		if (_bloatwareBusy)
		{
			return;
		}
		_bloatwareBusy = true;
		Action restorePos = KeepListPosition(PageBloatware, LstBloatware, BloatwareItemKey);
		try
		{
			TxtBloatwareStatus.Text = "Đang quét sâu hơn 65+ nhóm phần mềm rác, diệt virus dùng thử và ứng dụng cài sẵn...";
			BtnBloatwareScan.IsEnabled = false;
			BtnBloatwareUninstall.IsEnabled = false;
			bool includeAllStoreApps = ChkBloatAllStore?.IsChecked.GetValueOrDefault() ?? false;
			_bloatwareList = (await BloatwareService.ScanBloatwareAsync(new Progress<string>((string msg) =>
			{
				TxtBloatwareStatus.Text = msg;
			}), includeAllStoreApps)) ?? new List<BloatwareItem>();
			int count = _bloatwareList.Count;
			int num = Enumerable.Count(_bloatwareList, (BloatwareItem x) => x.Safety == BloatwareSafety.Recommended);
			int value = Enumerable.Count(_bloatwareList, (BloatwareItem x) => x.Category == BloatwareCategory.OEM);
			TxtBloatwareTotal.Text = count.ToString();
			TxtBloatwareRecommended.Text = num.ToString();
			TxtBloatwareOem.Text = value.ToString();
			RefreshRemovedBloatwareHistory();
			if (HeroBloatware != null)
			{
				HeroBloatware.Kind = ((num == 0) ? HeroKind.Locked : HeroKind.Partial);
				HeroBloatware.Title = ((num == 0) ? "Hệ thống sạch — Không có Bloatware khuyên gỡ" : $"Phát hiện {num} ứng dụng rác khuyên gỡ ({count} tổng cộng)");
				HeroBloatware.StatusLine = $"Phát hiện: {count} ứng dụng · Khuyên gỡ: {num} · Tiện ích OEM: {value} · Đã lưu hoàn tác: {_removedBloatwareHistory.Count}";
				HeroBloatware.LiveText = "TRỰC TIẾP · " + DateTime.Now.ToString("HH:mm:ss");
			}
			TxtBloatwareStatus.Text = $"✓ Quét xong: Tìm thấy {count} ứng dụng ({num} mục đề xuất gỡ an toàn). Mọi ứng dụng gỡ đi đều được lưu vào mục Hoàn tác.";
			ApplyBloatwareFilter();
			restorePos();
		}
		catch (Exception ex)
		{
			TxtBloatwareStatus.Text = "Lỗi khi quét bloatware: " + ex.Message;
		}
		finally
		{
			_bloatwareBusy = false;
			BtnBloatwareScan.IsEnabled = true;
			BtnBloatwareUninstall.IsEnabled = true;
		}
	}

	private void ApplyBloatwareFilter()
	{
		if (_bloatwareList == null || LstBloatware == null)
		{
			return;
		}
		Action action = KeepListPosition(PageBloatware, LstBloatware, BloatwareItemKey);
		int catIdx = CmbBloatwareCategory?.SelectedIndex ?? 0;
		EnsureBloatFilters();
		BloatwareSafety? safety = ((CmbBloatwareSafety?.SelectedItem is ComboBoxItem { Tag: var tag } && tag is BloatwareSafety value) ? new BloatwareSafety?(value) : ((BloatwareSafety?)null));
		BloatSource source = ((CmbBloatwareSource?.SelectedItem is ComboBoxItem { Tag: var tag2 } && tag2 is BloatSource bloatSource) ? bloatSource : BloatSource.All);
		List<BloatwareItem> list = _bloatwareList.Where((BloatwareItem item) =>
		{
			if (safety.HasValue && item.Safety != safety)
			{
				return false;
			}
			if (!BloatScopePlan.MatchSource(item.IsAppx, BloatScopePlan.Get(item.PackageFullName), source))
			{
				return false;
			}
			if (catIdx == 1 && item.Safety != BloatwareSafety.Recommended)
			{
				return false;
			}
			if (catIdx == 2 && item.Category != BloatwareCategory.TrialAV)
			{
				return false;
			}
			if (catIdx == 3 && item.Category != BloatwareCategory.OEM)
			{
				return false;
			}
			if (catIdx == 4 && item.Category != BloatwareCategory.Sponsored)
			{
				return false;
			}
			return (catIdx != 5 || item.Category == BloatwareCategory.WindowsBundle) ? true : false;
		}).ToList();
		LstBloatware.ItemsSource = null;
		LstBloatware.ItemsSource = list;
		TxtBloatwareEmptyHint.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		action();
	}

	private void BloatwareFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_bloatFiltersFilling)
		{
			ApplyBloatwareFilter();
		}
	}

	private void EnsureBloatFilters()
	{
		if (CmbBloatwareSafety == null || CmbBloatwareSource == null || CmbBloatwareSafety.Items.Count > 0)
		{
			return;
		}
		_bloatFiltersFilling = true;
		try
		{
			CmbBloatwareSafety.Items.Add(new ComboBoxItem
			{
				Content = L("Mọi mức an toàn", "All safety levels"),
				Tag = null
			});
			CmbBloatwareSafety.Items.Add(new ComboBoxItem
			{
				Content = L("Khuyên gỡ", "Recommended to remove"),
				Tag = BloatwareSafety.Recommended
			});
			CmbBloatwareSafety.Items.Add(new ComboBoxItem
			{
				Content = L("Cân nhắc", "Use caution"),
				Tag = BloatwareSafety.Caution
			});
			CmbBloatwareSafety.Items.Add(new ComboBoxItem
			{
				Content = L("Nên giữ", "Keep"),
				Tag = BloatwareSafety.Keep
			});
			foreach (BloatSource value in Enum.GetValues(typeof(BloatSource)))
			{
				CmbBloatwareSource.Items.Add(new ComboBoxItem
				{
					Content = BloatScopePlan.SourceName(value),
					Tag = value
				});
			}
			CmbBloatwareSafety.SelectedIndex = 0;
			CmbBloatwareSource.SelectedIndex = 0;
			PrefBind.ComboIndex(CmbBloatwareSafety, "bloat.safety");
			PrefBind.ComboIndex(CmbBloatwareSource, "bloat.source");
		}
		finally
		{
			_bloatFiltersFilling = false;
		}
	}

	private static string BloatScopePreview(IEnumerable<BloatwareItem> items, AppRestoreLogic.AppxScope scope)
	{
		string text = BloatScopePlan.PreviewBlock(items.Where((BloatwareItem i) => i.IsAppx).Select((BloatwareItem i) =>
		{
			AppxScopeInfo appxScopeInfo = BloatScopePlan.Get(i.PackageFullName);
			return ((object)appxScopeInfo == null) ? null : appxScopeInfo with
			{
				Name = i.Name
			};
		}), scope);
		if (text.Length != 0)
		{
			return L("\n\nXem trước gói Store:\n", "\n\nStore package preview:\n") + text;
		}
		return "";
	}

	private void ShowBloatSummary(List<(string Name, BloatRunResult Result)> results)
	{
		if (TxtBloatwareSummary != null)
		{
			TxtBloatwareSummary.Text = BloatScopePlan.Summary(results);
			TxtBloatwareSummary.Visibility = Visibility.Visible;
		}
	}

	private void OpenNewUninstaller_Click(object sender, RoutedEventArgs e)
	{
		InstallHubWindow.OpenUninstall(this);
	}

	private async void BloatwareScan_Click(object sender, RoutedEventArgs e)
	{
		await ScanBloatwareListAsync();
	}

	private void BloatwareSelectRecommended_Click(object sender, RoutedEventArgs e)
	{
		if (_bloatwareList == null)
		{
			return;
		}
		foreach (BloatwareItem bloatware in _bloatwareList)
		{
			bloatware.IsSelected = bloatware.Safety == BloatwareSafety.Recommended;
		}
		ApplyBloatwareFilter();
	}

	private void BloatwareSelectAll_Click(object sender, RoutedEventArgs e)
	{
		if (_bloatwareList == null)
		{
			return;
		}
		foreach (BloatwareItem bloatware in _bloatwareList)
		{
			bloatware.IsSelected = bloatware.Safety != BloatwareSafety.Keep;
		}
		ApplyBloatwareFilter();
	}

	private void BloatwareDeselectAll_Click(object sender, RoutedEventArgs e)
	{
		if (_bloatwareList == null)
		{
			return;
		}
		foreach (BloatwareItem bloatware in _bloatwareList)
		{
			bloatware.IsSelected = false;
		}
		ApplyBloatwareFilter();
	}

	private static bool BloatCannotAutoReinstall(BloatwareItem x)
	{
		if (!x.IsAppx && string.IsNullOrWhiteSpace(x.WingetId))
		{
			return string.IsNullOrWhiteSpace(x.StoreProductId);
		}
		return false;
	}

	private static string BloatNameList(List<BloatwareItem> items)
	{
		return string.Join(", ", from x in items.Take(6)
			select x.Name) + ((items.Count > 6) ? "…" : "");
	}

	private void BloatwareBusyNotice()
	{
		string text = L("Đang quét hoặc đang gỡ ứng dụng — vui lòng đợi xong rồi bấm lại.", "Scanning or uninstalling apps — please wait until it finishes, then try again.");
		if (TxtBloatwareStatus != null)
		{
			TxtBloatwareStatus.Text = text;
		}
		Status(text);
	}

	private async void BloatwareUninstallSelected_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			if (PnlBloatwareLog != null)
			{
				PnlBloatwareLog.Visibility = Visibility.Visible;
			}
			TextBlock txtBloatwareLog = TxtBloatwareLog;
			txtBloatwareLog.Text = txtBloatwareLog.Text + "[" + DateTime.Now.ToString("HH:mm:ss") + "] Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.\n";
		}
		else if (_bloatwareBusy)
		{
			BloatwareBusyNotice();
		}
		else
		{
			if (_bloatwareList == null)
			{
				return;
			}
			IEnumerable<BloatwareItem> source = (LstBloatware?.ItemsSource as IEnumerable<BloatwareItem>) ?? _bloatwareList;
			List<BloatwareItem> selected = source.Where((BloatwareItem x) => x.IsSelected).ToList();
			if (selected.Count == 0)
			{
				ShowFluentAlert(this, "Chưa chọn ứng dụng", "Gỡ Bloatware", "Vui lòng tích chọn ít nhất 1 ứng dụng bạn muốn gỡ bỏ.");
				return;
			}
			string text = string.Join("\n• ", from x in selected.Take(6)
				select x.Name);
			if (selected.Count > 6)
			{
				text += L($"\n... và {selected.Count - 6} ứng dụng khác", $"\n... and {selected.Count - 6} more apps");
			}
			List<BloatwareItem> list = selected.Where(BloatCannotAutoReinstall).ToList();
			AppRestoreLogic.AppxScope scope = BloatScope();
			if (!ShowFluentConfirm(this, $"Gỡ bỏ {selected.Count} ứng dụng đã chọn?", "Gỡ sạch phần mềm rác (Có hỗ trợ Hoàn tác)", ((list.Count == 0) ? L("CA05 sẽ tiến hành gỡ các ứng dụng sau:\n• " + text + "\n\n• Thông tin gói cài đặt sẽ được lưu vào tab 'Đã gỡ & Hoàn tác / Tải lại' để bạn có thể khôi phục bất cứ lúc nào nếu cần.", "CA05 will uninstall these apps:\n• " + text + "\n\n• Package info is saved in the 'Removed & Undo / Reinstall' tab so you can restore it at any time if needed.") : L($"CA05 sẽ tiến hành gỡ các ứng dụng sau:\n• {text}\n\n• Thông tin gói cài đặt được lưu vào tab 'Đã gỡ & Hoàn tác / Tải lại'.\n\n⚠ {list.Count} ứng dụng KHÔNG tự cài lại được (phải tự tải bộ cài từ trang hãng): {BloatNameList(list)}", $"CA05 will uninstall these apps:\n• {text}\n\n• Package info is saved in the 'Removed & Undo / Reinstall' tab.\n\n⚠ {list.Count} apps CANNOT be reinstalled automatically (download the installer from the vendor yourself): {BloatNameList(list)}")) + BloatScopeLine(selected, scope) + BloatScopePreview(selected, scope), "Bắt đầu gỡ", isDanger: true))
			{
				return;
			}
			_bloatwareBusy = true;
			if (ChkBloatAllUsers != null)
			{
				ChkBloatAllUsers.IsEnabled = false;
			}
			BtnBloatwareScan.IsEnabled = false;
			BtnBloatwareUninstall.IsEnabled = false;
			PnlBloatwareLog.Visibility = Visibility.Visible;
			TxtBloatwareLog.Text = "";
			IProgress<string> logger = new Progress<string>((string line) =>
			{
				TxtBloatwareLog.Text += $"[{DateTime.Now:HH:mm:ss}] {line}\n";
			});
			try
			{
				int successCount = 0;
				List<(string Name, BloatRunResult Result)> results = new List<(string, BloatRunResult)>();
				foreach (BloatwareItem item in selected)
				{
					BloatRunResult bloatRunResult = await BloatwareService.UninstallItemDetailedAsync(item, logger, scope);
					results.Add((item.Name, bloatRunResult));
					if (bloatRunResult == BloatRunResult.Applied)
					{
						successCount++;
					}
				}
				ShowBloatSummary(results);
				logger.Report(L($"✓ Hoàn tất: Đã gỡ thành công {successCount}/{selected.Count} ứng dụng. Bạn có thể xem lại ở tab 'Đã gỡ & Hoàn tác'.", $"✓ Done: uninstalled {successCount}/{selected.Count} apps. You can review them in the 'Removed & Undo' tab."));
				await Task.Delay(800);
			}
			finally
			{
				_bloatwareBusy = false;
				if (ChkBloatAllUsers != null)
				{
					ChkBloatAllUsers.IsEnabled = true;
				}
				BtnBloatwareScan.IsEnabled = true;
				BtnBloatwareUninstall.IsEnabled = true;
			}
			await ScanBloatwareListAsync();
		}
	}

	private AppRestoreLogic.AppxScope BloatScope()
	{
		System.Windows.Controls.CheckBox chkBloatAllUsers = ChkBloatAllUsers;
		if (chkBloatAllUsers == null || chkBloatAllUsers.IsChecked != true)
		{
			return AppRestoreLogic.AppxScope.CurrentUser;
		}
		return AppRestoreLogic.AppxScope.AllUsersAndProvisioned;
	}

	private string BloatScopeLine(IEnumerable<BloatwareItem> items, AppRestoreLogic.AppxScope scope)
	{
		if (!items.Any((BloatwareItem i) => i.IsAppx))
		{
			return "";
		}
		if (scope != AppRestoreLogic.AppxScope.CurrentUser)
		{
			return L("\n\n⚠ Phạm vi gói Store: MỌI tài khoản trên máy + bỏ gói cài sẵn (tài khoản tạo sau sẽ không có app này).", "\n\n⚠ Store package scope: ALL accounts on this PC + the preinstalled package is removed (new accounts will not get the app).");
		}
		return L("\n\nPhạm vi gói Store: chỉ tài khoản đang dùng (tài khoản khác giữ nguyên).", "\n\nStore package scope: current account only (other accounts keep the app).");
	}

	private async void BloatwareUninstallSingle_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			if (PnlBloatwareLog != null)
			{
				PnlBloatwareLog.Visibility = Visibility.Visible;
			}
			TextBlock txtBloatwareLog = TxtBloatwareLog;
			txtBloatwareLog.Text = txtBloatwareLog.Text + "[" + DateTime.Now.ToString("HH:mm:ss") + "] Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.\n";
		}
		else if (_bloatwareBusy)
		{
			BloatwareBusyNotice();
		}
		else
		{
			if (!(sender is System.Windows.Controls.Button { Tag: var tag }) || !(tag is BloatwareItem item))
			{
				return;
			}
			AppRestoreLogic.AppxScope scope = BloatScope();
			if (!ShowFluentConfirm(this, "Gỡ bỏ ứng dụng " + item.Name + "?", "Gỡ bloatware (Có lưu lịch sử hoàn tác)", ((!BloatCannotAutoReinstall(item)) ? L($"Bạn có chắc chắn muốn gỡ ứng dụng này khỏi hệ thống?\n\nPhân loại: {item.CategoryName}\nLoại gói: {item.PackageTypeLabel}\n(Có thể hoàn tác / tải lại trong tab Đã gỡ & Hoàn tác).", $"Are you sure you want to uninstall this app?\n\nCategory: {item.CategoryName}\nPackage type: {item.PackageTypeLabel}\n(You can undo / reinstall it in the Removed & Undo tab.)") : L($"Bạn có chắc chắn muốn gỡ ứng dụng này khỏi hệ thống?\n\nPhân loại: {item.CategoryName}\nLoại gói: {item.PackageTypeLabel}\n⚠ Ứng dụng này KHÔNG tự cài lại được — muốn dùng lại phải tự tải bộ cài từ trang hãng.", $"Are you sure you want to uninstall this app?\n\nCategory: {item.CategoryName}\nPackage type: {item.PackageTypeLabel}\n⚠ This app CANNOT be reinstalled automatically — download the installer from the vendor to use it again.")) + BloatScopeLine(new BloatwareItem[1] { item }, scope) + BloatScopePreview(new BloatwareItem[1] { item }, scope), "Gỡ ứng dụng", isDanger: true))
			{
				return;
			}
			_bloatwareBusy = true;
			if (ChkBloatAllUsers != null)
			{
				ChkBloatAllUsers.IsEnabled = false;
			}
			PnlBloatwareLog.Visibility = Visibility.Visible;
			IProgress<string> logger = new Progress<string>((string line) =>
			{
				TxtBloatwareLog.Text += $"[{DateTime.Now:HH:mm:ss}] {line}\n";
			});
			try
			{
				BloatRunResult item2 = await BloatwareService.UninstallItemDetailedAsync(item, logger, scope);
				ShowBloatSummary(new List<(string, BloatRunResult)> { (item.Name, item2) });
				await Task.Delay(600);
			}
			finally
			{
				_bloatwareBusy = false;
				if (ChkBloatAllUsers != null)
				{
					ChkBloatAllUsers.IsEnabled = true;
				}
			}
			await ScanBloatwareListAsync();
		}
	}

	private async void BloatwareReinstall_Click(object sender, RoutedEventArgs e)
	{
		if (_bloatwareBusy)
		{
			BloatwareBusyNotice();
		}
		else
		{
			if (!(sender is System.Windows.Controls.Button { Tag: var tag } btn) || !(tag is RemovedBloatwareEntry entry))
			{
				return;
			}
			_bloatwareBusy = true;
			btn.IsEnabled = false;
			PnlBloatwareLog.Visibility = Visibility.Visible;
			TxtBloatwareLog.Text = "";
			IProgress<string> logger = new Progress<string>((string line) =>
			{
				TxtBloatwareLog.Text += $"[{DateTime.Now:HH:mm:ss}] {line}\n";
			});
			try
			{
				bool flag = await BloatwareService.ReinstallRemovedItemAsync(entry, logger);
				RefreshRemovedBloatwareHistory();
				if (flag)
				{
					Status("✓ Đã hoàn tác / cài đặt lại thành công: " + entry.Name);
				}
			}
			finally
			{
				btn.IsEnabled = true;
				_bloatwareBusy = false;
			}
		}
	}

	private void BloatwareOpenStore_Click(object sender, RoutedEventArgs e)
	{
		if (sender is System.Windows.Controls.Button { Tag: RemovedBloatwareEntry tag })
		{
			try
			{
				Process.Start(new ProcessStartInfo((!string.IsNullOrWhiteSpace(tag.StoreProductId)) ? ("ms-windows-store://pdp/?ProductId=" + tag.StoreProductId) : ("ms-windows-store://search/?query=" + Uri.EscapeDataString(tag.Name ?? "")))
				{
					UseShellExecute = true
				});
			}
			catch (Exception ex)
			{
				ShowFluentAlert(this, "Mở Microsoft Store", "Không thể mở Store", ex.Message);
			}
		}
	}

	private void BloatwareRemoveHistoryItem_Click(object sender, RoutedEventArgs e)
	{
		if (sender is System.Windows.Controls.Button { Tag: RemovedBloatwareEntry tag })
		{
			BloatwareService.RemoveFromHistory(tag);
			RefreshRemovedBloatwareHistory();
		}
	}

	private void BloatwareClearHistory_Click(object sender, RoutedEventArgs e)
	{
		if (_removedBloatwareHistory != null && _removedBloatwareHistory.Count != 0 && ShowFluentConfirm(this, "Xóa lịch sử ứng dụng đã gỡ?", "Làm trống danh sách hoàn tác", "Bạn có chắc muốn xóa danh sách lịch sử các ứng dụng đã gỡ?", "Xóa lịch sử", isDanger: true))
		{
			BloatwareService.ClearHistory();
			RefreshRemovedBloatwareHistory();
		}
	}

	private async Task RepairHeroEndAsync(bool success, string doneText)
	{
		if (HeroRepair == null)
		{
			return;
		}
		try
		{
			await HeroRepair.EndBusyAsync(success, doneText);
		}
		finally
		{
			RestoreRepairHero();
		}
	}

	private bool RepairTryEnter()
	{
		if (RepairBusyNotify())
		{
			return false;
		}
		_repairBusy = true;
		return true;
	}

	private bool RepairBusyNotify()
	{
		if (!_repairBusy)
		{
			return false;
		}
		Status(L("Đang chạy một tác vụ sửa lỗi khác — đợi xong rồi bấm lại.", "Another repair task is running — wait for it to finish, then try again."));
		return true;
	}

	private void RepairFail(Exception ex)
	{
		Diag.Silent("Tools.Repair", ex);
		RestoreRepairHero();
		AppendRepairLog(L("✗ Lỗi: " + ex.Message, "✗ Error: " + ex.Message));
	}

	private void RestoreRepairHero()
	{
		if (HeroRepair != null)
		{
			HeroRepair.ApplyState(HeroKind.Open, "Mạng & Sửa lỗi Windows", "Đổi DNS, sửa lỗi mạng, xem bản quyền & BitLocker, tinh chỉnh Windows và cứu hộ khi máy lỗi.", "⚡ TỐI ƯU MẠNG & GIẢI PHÓNG RAM", null, "Sẵn sàng thực hiện các tác vụ tối ưu và cứu hộ nhanh.");
			HeroRepair.ShowProgress = false;
			HeroRepair.LiveText = "TRỰC TIẾP · " + DateTime.Now.ToString("HH:mm:ss");
		}
	}

	private async Task LoadRepairDnsStateAsync()
	{
		_ = 1;
		try
		{
			string dnsInfo = await Task.Run((Func<string>)SystemRepairService.GetCurrentDnsSummary);
			string b = await Task.Run((Func<string>)SystemRepairService.GetActiveDnsPreset);
			if (TxtRepairDnsStatus != null)
			{
				TxtRepairDnsStatus.Text = dnsInfo;
			}
			System.Windows.Controls.Button[] array = new System.Windows.Controls.Button[4] { BtnDnsCf, BtnDnsGg, BtnDnsAg, BtnDnsDhcp };
			foreach (System.Windows.Controls.Button button in array)
			{
				if (button != null && button.ToolTip is string)
				{
					string text = ((button.Content as string) ?? "").TrimStart(new char[2] { '✓', ' ' });
					bool flag = string.Equals(button.Tag as string, b, StringComparison.Ordinal);
					if (!_dnsBaseIcon.ContainsKey(button))
					{
						_dnsBaseIcon[button] = Ui.GetIcon(button);
					}
					string text2 = _dnsBaseIcon[button];
					if (!string.IsNullOrEmpty(text2))
					{
						Ui.SetIcon(button, flag ? "ok" : text2);
						button.Content = text;
					}
					else
					{
						button.Content = (flag ? ("✓ " + text) : text);
					}
					button.SetResourceReference(FrameworkElement.StyleProperty, flag ? "BtnMain" : "BtnSoft");
					if (flag)
					{
						button.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "AccentBrush");
					}
					else
					{
						button.ClearValue(System.Windows.Controls.Control.BorderBrushProperty);
					}
				}
			}
			if (HeroRepair != null)
			{
				HeroRepair.StatusLine = dnsInfo;
				HeroRepair.LiveText = "TRỰC TIẾP · " + DateTime.Now.ToString("HH:mm:ss");
			}
		}
		catch
		{
		}
	}

	private void AppendRepairLog(string text)
	{
		text = SecretRedactor.Scrub(LanguageManager.Translate(text ?? ""));
		if (PnlRepairLog != null && TxtRepairLog != null)
		{
			PnlRepairLog.Visibility = Visibility.Visible;
			TxtRepairLog.Text = $"[{DateTime.Now:HH:mm:ss}] {text}";
		}
		if (PnlBitLockerLog != null && TxtBitLockerLog != null)
		{
			ScrollViewer pageBitLocker = PageBitLocker;
			if (pageBitLocker != null && pageBitLocker.Visibility == Visibility.Visible)
			{
				PnlBitLockerLog.Visibility = Visibility.Visible;
				string text2 = TxtBitLockerLog.Text + (string.IsNullOrEmpty(TxtBitLockerLog.Text) ? "" : "\n") + $"[{DateTime.Now:HH:mm:ss}] {text}";
				TxtBitLockerLog.Text = ((text2.Length > 6000) ? text2.Substring(text2.Length - 6000) : text2);
			}
		}
		Status(text.Replace("\n", " · "));
	}

	private async void RepairRefreshDns_Click(object sender, RoutedEventArgs e)
	{
		using (ActivityScope())
		{
			await LoadRepairDnsStateAsync();
			AppendRepairLog("Đã kiểm tra lại cấu hình DNS trên card mạng đang kết nối.");
		}
	}

	private async Task RunDnsSwitchAsync(string name, string primary, string secondary)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (!RepairTryEnter())
			{
				return;
			}
			try
			{
				HeroRepair?.BeginBusy(L("Đang chuyển sang " + name + "...", "Switching to " + name + "..."), L("Áp dụng DNS trên các card mạng đang kết nối...", "Applying DNS on connected network adapters..."));
				SystemRepairService.DnsResult res = await SystemRepairService.ApplyDnsPresetAsync(name, primary, secondary);
				await RepairHeroEndAsync(res.Outcome == DnsPresetLogic.DnsOutcome.Success, (res.Outcome == DnsPresetLogic.DnsOutcome.Partial) ? L("Áp dụng một phần", "Partly applied") : "Đã áp dụng DNS");
				await LoadRepairDnsStateAsync();
				AppendRepairLog(res.Message);
			}
			catch (Exception ex)
			{
				RepairFail(ex);
			}
			finally
			{
				_repairBusy = false;
			}
		}
	}

	private async void RepairDnsCloudflare_Click(object sender, RoutedEventArgs e)
	{
		await RunDnsSwitchAsync("Cloudflare DNS (1.1.1.1)", "1.1.1.1", "1.0.0.1");
	}

	private async void RepairDnsGoogle_Click(object sender, RoutedEventArgs e)
	{
		await RunDnsSwitchAsync("Google DNS (8.8.8.8)", "8.8.8.8", "8.8.4.4");
	}

	private async void RepairDnsAdGuard_Click(object sender, RoutedEventArgs e)
	{
		await RunDnsSwitchAsync(L("AdGuard DNS (Chặn quảng cáo)", "AdGuard DNS (ad blocking)"), "94.140.14.14", "94.140.15.15");
	}

	private async void RepairDnsDhcp_Click(object sender, RoutedEventArgs e)
	{
		await RunDnsSwitchAsync(L("Mặc định tự động (DHCP)", "Automatic default (DHCP)"), null, null);
	}

	private async void RepairNetDiag_Click(object sender, RoutedEventArgs e)
	{
		if (_netDiagCts != null)
		{
			_netDiagCts.Cancel();
			return;
		}
		CancellationTokenSource cts = (_netDiagCts = new CancellationTokenSource());
		EventHandler onClosed = (object? s, EventArgs a) =>
		{
			try
			{
				cts.Cancel();
			}
			catch
			{
			}
		};
		Closed += onClosed;
		BtnRepairNetDiag.Content = L("Hủy chẩn đoán", "Cancel Diagnosis");
		ActivityBegin(cts, L("Chẩn đoán mạng", "Network Diagnosis"));
		AppendRepairLog(L("Đang chẩn đoán mạng (chỉ đọc, không đổi cấu hình)...", "Diagnosing the network (read-only, no settings changed)..."));
		try
		{
			AppendRepairLog(NetworkDiagLogic.Format(await Task.Run(() => NetworkDiagService.RunAsync((List<NetworkDiagLogic.Result> partial) =>
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					if (!cts.IsCancellationRequested)
					{
						AppendRepairLog(NetworkDiagLogic.Format(partial, share: false));
					}
				}));
			}, cts.Token)), share: false));
		}
		catch (OperationCanceledException)
		{
			AppendRepairLog(L("Đã hủy chẩn đoán mạng.", "Network diagnosis cancelled."));
		}
		catch (Exception ex2)
		{
			AppendRepairLog(L("Chẩn đoán mạng lỗi: " + ex2.Message, "Network diagnosis failed: " + ex2.Message));
		}
		finally
		{
			ActivityEnd(cts, null, null);
			Closed -= onClosed;
			cts.Dispose();
			_netDiagCts = null;
			if (BtnRepairNetDiag != null)
			{
				BtnRepairNetDiag.Content = L("Chẩn đoán mạng (chỉ đọc)", "Network Diagnosis (read-only)");
			}
		}
	}

	private async void RepairNetTrace_Click(object sender, RoutedEventArgs e)
	{
		if (_netTraceCts != null)
		{
			_netTraceCts.Cancel();
			return;
		}
		CancellationTokenSource cts = (_netTraceCts = new CancellationTokenSource());
		EventHandler onClosed = (object? s, EventArgs a) =>
		{
			try
			{
				cts.Cancel();
			}
			catch
			{
			}
		};
		Closed += onClosed;
		BtnRepairNetTrace.Content = L("Hủy dò đường", "Cancel Trace");
		ActivityBegin(cts, L("Dò đường mạng", "Trace Route"));
		AppendRepairLog(L("Đang dò đường mạng (chỉ đọc, không đổi cấu hình)...", "Tracing the network route (read-only, no settings changed)..."));
		try
		{
			AppendRepairLog(NetworkDiagLogic.FormatTrace(await Task.Run(() => NetworkDiagService.TraceAsync((NetworkDiagLogic.TraceResult partial) =>
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					if (!cts.IsCancellationRequested)
					{
						AppendRepairLog(NetworkDiagLogic.FormatTrace(partial));
					}
				}));
			}, cts.Token))));
		}
		catch (OperationCanceledException)
		{
			AppendRepairLog(L("Đã hủy dò đường mạng.", "Route trace cancelled."));
		}
		catch (Exception ex2)
		{
			AppendRepairLog(L("Dò đường mạng lỗi: " + ex2.Message, "Route trace failed: " + ex2.Message));
		}
		finally
		{
			ActivityEnd(cts, null, null);
			Closed -= onClosed;
			cts.Dispose();
			_netTraceCts = null;
			if (BtnRepairNetTrace != null)
			{
				BtnRepairNetTrace.Content = L("Dò đường mạng (traceroute)", "Trace Route (traceroute)");
			}
		}
	}

	private void OpenBloatwarePage_Click(object sender, RoutedEventArgs e)
	{
		NavBloatware.IsChecked = true;
	}

	private void OpenTweaks_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			SelectTabByTag("Tweaks");
		}
		catch (Exception ex)
		{
			AppDialog.Show(this, L("Không mở được trang tinh chỉnh: " + ex.Message, "Could not open the tweaks page: " + ex.Message), "CA05", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private async void RepairScanWifi_Click(object sender, RoutedEventArgs e)
	{
		if (!RepairTryEnter())
		{
			return;
		}
		if (BtnRepairScanWifi != null)
		{
			BtnRepairScanWifi.IsEnabled = false;
		}
		try
		{
			AppendRepairLog("Đang trích xuất danh sách mạng Wi-Fi và mật khẩu đã lưu trên máy qua netsh wlan...");
			_wifiProfiles = await SystemRepairService.GetSavedWifiPasswordsAsync();
			if (LstWifiPasswords != null)
			{
				LstWifiPasswords.ItemsSource = _wifiProfiles;
			}
			if (PnlWifiResults != null)
			{
				PnlWifiResults.Visibility = Visibility.Visible;
			}
			AppendRepairLog((_wifiProfiles.Count > 0) ? $"✓ Tìm thấy {_wifiProfiles.Count} mạng Wi-Fi đã lưu trên máy. Xem bảng bên trên hoặc bấm 'Sao chép toàn bộ Wi-Fi'." : "Không tìm thấy hồ sơ Wi-Fi nào đã lưu trên máy (hoặc máy bàn không có card Wi-Fi).");
		}
		catch (Exception ex)
		{
			RepairFail(ex);
		}
		finally
		{
			if (BtnRepairScanWifi != null)
			{
				BtnRepairScanWifi.IsEnabled = true;
			}
			_repairBusy = false;
		}
	}

	private async void RepairCopyAllWifi_Click(object sender, RoutedEventArgs e)
	{
		if (_wifiProfiles == null || _wifiProfiles.Count == 0)
		{
			ShowFluentAlert(this, "Chưa có dữ liệu Wi-Fi", "Sao chép Wi-Fi", "Hãy bấm 'Xem mật khẩu Wi-Fi đã lưu' trước khi sao chép.", isWarning: false);
			return;
		}
		StringBuilder stringBuilder = new StringBuilder();
		foreach (SystemRepairService.WifiProfileItem wifiProfile in _wifiProfiles)
		{
			stringBuilder.AppendLine(L($"SSID: {wifiProfile.Ssid}  |  Mật khẩu: {wifiProfile.Password}  |  Bảo mật: {wifiProfile.Security}", $"SSID: {wifiProfile.Ssid}  |  Password: {wifiProfile.Password}  |  Security: {wifiProfile.Security}"));
		}
		if (await SafeClipboard.TrySetTextAsync(stringBuilder.ToString()))
		{
			ShowFluentAlert(this, "Đã sao chép danh sách Wi-Fi", "Clipboard", $"Đã sao chép {_wifiProfiles.Count} mạng Wi-Fi và mật khẩu vào Clipboard.", isWarning: false);
		}
		else
		{
			ShowClipboardBusyAlert();
		}
	}

	private void ShowClipboardBusyAlert()
	{
		ShowFluentAlert(this, L("Không sao chép được", "Couldn't Copy"), "Clipboard", L("Clipboard đang bị ứng dụng khác giữ. Đóng ứng dụng đó (hoặc đợi vài giây) rồi bấm lại.", "The clipboard is held by another app. Close that app (or wait a few seconds), then try again."));
	}

	private async void RepairNetworkReset_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (RepairBusyNotify() || !ShowFluentConfirm(this, L("Đặt lại toàn bộ mạng?", "Reset All Networking?"), L("Reset Winsock + TCP/IP (netsh)", "Reset Winsock + TCP/IP (netsh)"), L("Thao tác này đưa Winsock và TCP/IP về mặc định:\n\n• IP TĨNH / DNS đặt tay trên card mạng có thể bị xóa — ghi lại trước nếu đang dùng.\n• VPN, phần mềm proxy / tường lửa bên thứ ba có thể phải cài lại.\n• Cần KHỞI ĐỘNG LẠI máy để hoàn tất.\n\nChỉ dùng khi mạng lỗi mà các cách khác không sửa được.", "This resets Winsock and TCP/IP to defaults:\n\n• STATIC IP / manual DNS on network adapters may be cleared — note them down first.\n• VPN, proxy or third-party firewall software may need reinstalling.\n• A RESTART is required to finish.\n\nUse only when the network is broken and nothing else fixes it."), L("Đặt lại mạng", "Reset Network"), isDanger: true) || !RepairTryEnter())
			{
				return;
			}
			if (BtnRepairNetReset != null)
			{
				BtnRepairNetReset.IsEnabled = false;
			}
			try
			{
				HeroRepair?.BeginBusy("Đang làm mới toàn bộ kết nối mạng...", "Flush DNS · Reset Winsock · Reset TCP/IP...");
				(bool AllOk, string Log) res = await SystemRepairService.ResetNetworkStackAsync();
				await RepairHeroEndAsync(res.AllOk, "Đã làm mới mạng");
				AppendRepairLog(res.Log);
			}
			catch (Exception ex)
			{
				RepairFail(ex);
			}
			finally
			{
				if (BtnRepairNetReset != null)
				{
					BtnRepairNetReset.IsEnabled = true;
				}
				_repairBusy = false;
			}
		}
	}

	private async void RepairCleanRam_Click(object sender, RoutedEventArgs e)
	{
		if (!RepairTryEnter())
		{
			return;
		}
		if (BtnRepairRam != null)
		{
			BtnRepairRam.IsEnabled = false;
		}
		try
		{
			HeroRepair?.BeginBusy("Đang giải phóng bộ nhớ RAM (Working Set)...", "Thu hồi RAM từ các tiến trình chạy ngầm...");
			(int ProcessesTrimmed, long FreedBytesEstimate, string Summary, int FreedMb) res = await SystemRepairService.CleanRamWorkingSetAsync();
			await RepairHeroEndAsync(success: true, $"Đã giải phóng ~{res.FreedMb} MB RAM");
			AppendRepairLog(res.Summary);
		}
		catch (Exception ex)
		{
			RepairFail(ex);
		}
		finally
		{
			if (BtnRepairRam != null)
			{
				BtnRepairRam.IsEnabled = true;
			}
			_repairBusy = false;
		}
	}

	private async void RepairRebuildIconCache_Click(object sender, RoutedEventArgs e)
	{
		if (RepairBusyNotify() || !ShowFluentConfirm(this, "Làm mới Icon Cache & Khởi động lại Explorer?", "Sửa lỗi biểu tượng bị trắng trên Desktop / Taskbar", "CA05 sẽ tạm đóng Windows Explorer trong 1 giây để xóa sạch các tệp iconcache_*.db bị lỗi, sau đó mở lại thanh Taskbar và Desktop ngay lập tức.", "Thực hiện ngay") || !RepairTryEnter())
		{
			return;
		}
		try
		{
			AppendRepairLog(await SystemRepairService.RebuildIconCacheAndRestartExplorerAsync());
		}
		catch (Exception ex)
		{
			RepairFail(ex);
		}
		finally
		{
			_repairBusy = false;
		}
	}

	private async void RepairSystemHealth_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (!RepairTryEnter())
			{
				return;
			}
			if (BtnRepairSfc != null)
			{
				BtnRepairSfc.IsEnabled = false;
			}
			try
			{
				HeroRepair?.BeginBusy("Đang kiểm tra sức khỏe tệp hệ thống Windows...", "Chạy DISM /Online /Cleanup-Image /CheckHealth & SFC...");
				(bool Ok, string Log) res = await SystemRepairService.RunSystemHealthCheckAsync(new Progress<string>((string t) =>
				{
					HeroRepair?.UpdateStage(0, t);
				}), new Progress<int>((int p) =>
				{
					HeroRepair?.UpdateStage(p, null);
				}));
				await RepairHeroEndAsync(res.Ok, "Đã kiểm tra xong");
				AppendRepairLog(res.Log);
			}
			catch (Exception ex)
			{
				RepairFail(ex);
			}
			finally
			{
				if (BtnRepairSfc != null)
				{
					BtnRepairSfc.IsEnabled = true;
				}
				_repairBusy = false;
			}
		}
	}

	private async void RepairWindowsImage_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (RepairBusyNotify() || !ShowFluentConfirm(this, L("Sửa tệp hệ thống Windows?", "Repair Windows System Files?"), L("DISM RestoreHealth → SFC /scannow", "DISM RestoreHealth → SFC /scannow"), L("Theo hướng dẫn của Microsoft: DISM sửa kho ảnh hệ thống (có thể tải tệp từ Windows Update), sau đó SFC thay tệp hệ thống hỏng, cuối cùng kiểm tra lại.\n\n• Mất 15–60 phút, máy vẫn dùng được nhưng chậm hơn.\n• Không xóa dữ liệu cá nhân hay ứng dụng.\n• Có thể cần khởi động lại để hoàn tất.", "Following Microsoft's guidance: DISM repairs the system image store (may download files from Windows Update), then SFC replaces corrupted system files, then everything is re-checked.\n\n• Takes 15–60 minutes; the PC stays usable but slower.\n• Does not delete personal data or apps.\n• A restart may be needed to finish."), L("Bắt đầu sửa", "Start Repair")) || !RepairTryEnter())
			{
				return;
			}
			if (BtnRepairWindows != null)
			{
				BtnRepairWindows.IsEnabled = false;
			}
			try
			{
				HeroRepair?.BeginBusy(L("Đang sửa tệp hệ thống Windows...", "Repairing Windows system files..."), "DISM RestoreHealth → SFC /scannow");
				(RepairParsers.RepairOutcome Outcome, string Log) res = await SystemRepairService.RunWindowsRepairAsync(new Progress<string>((string t) =>
				{
					HeroRepair?.UpdateStage(0, t);
				}), new Progress<int>((int p) =>
				{
					HeroRepair?.UpdateStage(p, null);
				}));
				ToolsWindow toolsWindow = this;
				bool success = res.Outcome == RepairParsers.RepairOutcome.Success;
				string doneText;
				if (res.Outcome != RepairParsers.RepairOutcome.Success)
				{
					if (res.Outcome == RepairParsers.RepairOutcome.RebootRequired)
					{
						doneText = L("Cần khởi động lại", "Restart required");
					}
					else
					{
						doneText = ((res.Outcome == RepairParsers.RepairOutcome.Partial) ? L("Sửa một phần", "Partly repaired") : L("Chưa sửa được", "Not repaired"));
					}
				}
				else
				{
					doneText = L("Đã sửa và xác minh", "Repaired and verified");
				}
				await toolsWindow.RepairHeroEndAsync(success, doneText);
				AppendRepairLog(res.Log);
			}
			catch (Exception ex)
			{
				RepairFail(ex);
			}
			finally
			{
				if (BtnRepairWindows != null)
				{
					BtnRepairWindows.IsEnabled = true;
				}
				_repairBusy = false;
			}
		}
	}

	private async void RepairQuickAll_Click(object sender, RoutedEventArgs e)
	{
		if (!RepairTryEnter())
		{
			return;
		}
		try
		{
			HeroRepair?.BeginBusy("Đang tối ưu mạng & giải phóng bộ nhớ RAM...", "Flush DNS + Giải phóng Working Set...");
			(bool Ok, string Log) dns = await SystemRepairService.FlushDnsAsync();
			(int ProcessesTrimmed, long FreedBytesEstimate, string Summary, int FreedMb) ramRes = await SystemRepairService.CleanRamWorkingSetAsync();
			await RepairHeroEndAsync(dns.Ok, $"Hoàn tất · Giải phóng ~{ramRes.FreedMb} MB RAM");
			AppendRepairLog(dns.Log + "\n\n" + ramRes.Summary);
		}
		catch (Exception ex)
		{
			RepairFail(ex);
		}
		finally
		{
			_repairBusy = false;
		}
	}

	private async Task LoadPowerStorageTweaksStateAsync()
	{
		try
		{
			_powerTweaks = await SystemRepairService.GetPowerStorageTweaksInfoAsync();
			if (_powerTweaks != null)
			{
				if (TxtSaverHiberfilStatus != null)
				{
					TextBlock txtSaverHiberfilStatus = TxtSaverHiberfilStatus;
					string text;
					if (_powerTweaks.IsHibernateEnabled)
					{
						text = ((_powerTweaks.HiberFile == RepairParsers.HiberFile.Reduced) ? L("Đang BẬT (tệp RÚT GỌN — chỉ cho Fast Startup, không có Ngủ đông) · hiberfil.sys chiếm " + _powerTweaks.HiberfileSizeDisplay, "ON (REDUCED file — Fast Startup only, no Hibernate) · hiberfil.sys uses " + _powerTweaks.HiberfileSizeDisplay) : L("Đang BẬT · Tệp hiberfil.sys chiếm " + _powerTweaks.HiberfileSizeDisplay, "ON · hiberfil.sys uses " + _powerTweaks.HiberfileSizeDisplay));
					}
					else
					{
						text = L("Đang TẮT · Đã giải phóng 8–16 GB ổ C:", "OFF · 8–16 GB freed on drive C:");
					}
					txtSaverHiberfilStatus.Text = text;
				}
				if (BtnSaverToggleHibernate != null)
				{
					BtnSaverToggleHibernate.Content = (_powerTweaks.IsHibernateEnabled ? "TẮT NGỦ ĐÔNG (XÓA HIBERFIL)" : "BẬT LẠI NGỦ ĐÔNG");
					BtnSaverToggleHibernate.Style = (Style)FindResource(_powerTweaks.IsHibernateEnabled ? "BtnSoft" : "BtnMain");
				}
				if (TxtSaverFastBootStatus != null)
				{
					TextBlock txtSaverFastBootStatus = TxtSaverFastBootStatus;
					string text2;
					if (_powerTweaks.IsFastStartupEnabled)
					{
						text2 = (_powerTweaks.IsFastStartupEffective ? L("Đang BẬT (Khởi động nhanh)", "ON (fast startup)") : L("Đã đặt BẬT nhưng KHÔNG có hiệu lực — Hibernate đang tắt", "Set to ON but NOT in effect — Hibernate is off"));
					}
					else
					{
						text2 = L("Đang TẮT (Chống hao pin qua đêm)", "OFF (prevents overnight battery drain)");
					}
					txtSaverFastBootStatus.Text = text2;
				}
				if (BtnSaverToggleFastBoot != null)
				{
					BtnSaverToggleFastBoot.Content = (_powerTweaks.IsFastStartupEnabled ? "TẮT FAST STARTUP" : "BẬT FAST STARTUP");
					BtnSaverToggleFastBoot.Style = (Style)FindResource(_powerTweaks.IsFastStartupEnabled ? "BtnSoft" : "BtnMain");
				}
				if (TxtSaverUltimateStatus != null)
				{
					TxtSaverUltimateStatus.Text = (_powerTweaks.IsUltimatePerformanceActive ? "Đang KÍCH HOẠT (Ultimate Performance)" : "Chưa kích hoạt gói Ultimate");
				}
				if (BtnSaverActivateUltimate != null)
				{
					BtnSaverActivateUltimate.IsEnabled = !_powerTweaks.IsUltimatePerformanceActive;
					BtnSaverActivateUltimate.Content = (_powerTweaks.IsUltimatePerformanceActive ? "ĐÃ KÍCH HOẠT" : "MỞ KHÓA & KÍCH HOẠT");
				}
				if (BtnSaverDeactivateUltimate != null)
				{
					BtnSaverDeactivateUltimate.IsEnabled = _powerTweaks.IsUltimatePerformanceActive;
				}
			}
		}
		catch
		{
		}
	}

	private async void SaverToggleHibernate_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			ShowInlineSaverReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.", isSuccess: false);
		}
		else
		{
			if (_saverBusy || NewPcBlocks())
			{
				return;
			}
			_saverBusy = true;
			try
			{
				bool wantEnable = _powerTweaks == null || !_powerTweaks.IsHibernateEnabled;
				if (!wantEnable && !ShowFluentConfirm(this, "Tắt chế độ Ngủ đông (Hibernate)?", "Giải phóng 8–16 GB dung lượng ổ C:", "Windows sẽ xóa tệp ẩn C:\\hiberfil.sys ngay lập tức để lấy lại 8–16 GB dung lượng trống.\n\nLưu ý: Tính năng Khởi động nhanh (Fast Startup) cũng sẽ tự động tắt, giúp laptop ngắt nguồn triệt để và không bị tụt pin qua đêm.", "Tắt ngủ đông ngay"))
				{
					return;
				}
				HeroSaver?.BeginBusy(wantEnable ? "Đang bật chế độ Ngủ đông..." : "Đang tắt Ngủ đông & xóa hiberfil.sys...", "Chạy powercfg -h...");
				string msg = await SystemRepairService.SetHibernateStateAsync(wantEnable);
				bool ok = msg.TrimStart().StartsWith("✓");
				if (HeroSaver != null)
				{
					HeroBanner heroSaver = HeroSaver;
					bool success = ok;
					string doneText;
					if (ok)
					{
						doneText = (wantEnable ? "Đã bật Ngủ đông" : "Đã tắt Ngủ đông");
					}
					else
					{
						doneText = "Không thực hiện được";
					}
					await heroSaver.EndBusyAsync(success, doneText);
				}
				await LoadPowerStorageTweaksStateAsync();
				ShowInlineSaverReport(msg, ok);
			}
			catch (Exception ex)
			{
				await SaverPresetFailedAsync(ex, "Không áp dụng được thay đổi nguồn & pin", "Could not apply the power & battery change");
			}
			finally
			{
				_saverBusy = false;
			}
		}
	}

	private async void SaverToggleFastBoot_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			ShowInlineSaverReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.", isSuccess: false);
		}
		else
		{
			if (_saverBusy || NewPcBlocks())
			{
				return;
			}
			_saverBusy = true;
			try
			{
				bool wantEnable = _powerTweaks == null || !_powerTweaks.IsFastStartupEnabled;
				if (!wantEnable && !ShowFluentConfirm(this, "Tắt Khởi động nhanh (Fast Startup)?", "Khắc phục hao pin qua đêm trên Laptop", "Tính năng Fast Startup của Windows thường lưu kernel vào đĩa và không tắt nguồn phần cứng hoàn toàn, dễ gây hao 5–15% pin qua đêm hoặc lỗi bàn phím/driver khi bật máy lại.\n\nBạn có muốn tắt tính năng này?", "Tắt Fast Startup"))
				{
					return;
				}
				HeroSaver?.BeginBusy(wantEnable ? "Đang bật Fast Startup..." : "Đang tắt Fast Startup...", "Cấu hình HiberbootEnabled...");
				string msg = await SystemRepairService.SetFastStartupStateAsync(wantEnable);
				bool ok = msg.TrimStart().StartsWith("✓");
				if (HeroSaver != null)
				{
					HeroBanner heroSaver = HeroSaver;
					bool success = ok;
					string doneText;
					if (ok)
					{
						doneText = (wantEnable ? "Đã bật Fast Startup" : "Đã tắt Fast Startup");
					}
					else
					{
						doneText = "Không thực hiện được";
					}
					await heroSaver.EndBusyAsync(success, doneText);
				}
				await LoadPowerStorageTweaksStateAsync();
				ShowInlineSaverReport(msg, ok);
			}
			catch (Exception ex)
			{
				await SaverPresetFailedAsync(ex, "Không áp dụng được thay đổi nguồn & pin", "Could not apply the power & battery change");
			}
			finally
			{
				_saverBusy = false;
			}
		}
	}

	private async void SaverActivateUltimate_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			ShowInlineSaverReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.", isSuccess: false);
		}
		else
		{
			if (_saverBusy || NewPcBlocks())
			{
				return;
			}
			_saverBusy = true;
			try
			{
				HeroSaver?.BeginBusy("Đang mở khóa gói nguồn Ultimate Performance...", "Nhúng scheme e9a42b02-d5df-448d-aa00-03f14749eb61...");
				string msg = await SystemRepairService.ActivateUltimatePerformanceAsync();
				bool ok = msg.TrimStart().StartsWith("✓");
				if (HeroSaver != null)
				{
					await HeroSaver.EndBusyAsync(ok, ok ? "Đã kích hoạt Ultimate Performance" : "Không thực hiện được");
				}
				await LoadPowerStorageTweaksStateAsync();
				ShowInlineSaverReport(msg, ok);
			}
			catch (Exception ex)
			{
				await SaverPresetFailedAsync(ex, "Không áp dụng được thay đổi nguồn & pin", "Could not apply the power & battery change");
			}
			finally
			{
				_saverBusy = false;
			}
		}
	}

	private async void SaverDeactivateUltimate_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			ShowInlineSaverReport("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.", isSuccess: false);
		}
		else
		{
			if (_saverBusy || NewPcBlocks())
			{
				return;
			}
			_saverBusy = true;
			try
			{
				HeroSaver?.BeginBusy(L("Đang bỏ kích hoạt Ultimate Performance...", "Turning off Ultimate Performance..."), L("Trở về gói nguồn ban đầu...", "Returning to the original power plan..."));
				string msg = await SystemRepairService.DeactivateUltimatePerformanceAsync();
				bool ok = msg.TrimStart().StartsWith("✓");
				if (HeroSaver != null)
				{
					await HeroSaver.EndBusyAsync(ok, ok ? L("Đã bỏ kích hoạt Ultimate Performance", "Ultimate Performance is off") : L("Không thực hiện được", "Could not complete"));
				}
				await LoadPowerStorageTweaksStateAsync();
				ShowInlineSaverReport(msg, ok);
			}
			catch (Exception ex)
			{
				await SaverPresetFailedAsync(ex, "Không áp dụng được thay đổi nguồn & pin", "Could not apply the power & battery change");
			}
			finally
			{
				_saverBusy = false;
			}
		}
	}

	private async Task LoadLicenseStateAsync()
	{
		try
		{
			if (TxtRepairBiosKey != null)
			{
				TxtRepairBiosKey.Text = "Đang đọc từ chip BIOS...";
			}
			if (TxtRepairLicenseStatus != null)
			{
				TxtRepairLicenseStatus.Text = "Đang kiểm tra...";
			}
			_licenseInfo = await SystemRepairService.GetWindowsLicenseInfoAsync();
			if (_licenseInfo != null)
			{
				if (TxtRepairBiosKey != null)
				{
					TxtRepairBiosKey.Text = (_licenseInfo.HasBiosKey ? _licenseInfo.BiosProductKeyMasked : "(Không có Key nhúng trong BIOS / Máy tự ráp)");
				}
				if (BtnRepairCopyBiosKey != null)
				{
					BtnRepairCopyBiosKey.IsEnabled = _licenseInfo.HasBiosKey;
				}
				if (TxtRepairLicenseStatus != null)
				{
					TxtRepairLicenseStatus.Text = _licenseInfo.ActivationStatus;
					TxtRepairLicenseStatus.Foreground = (_licenseInfo.IsPermanentlyActivated ? new SolidColorBrush(Color.FromRgb(5, 150, 105)) : new SolidColorBrush(Color.FromRgb(220, 38, 38)));
				}
				if (TxtRepairLicenseChannel != null)
				{
					TxtRepairLicenseChannel.Text = (string.IsNullOrWhiteSpace(_licenseInfo.LicenseChannel) ? "Kênh bản quyền: Không xác định" : ("Kênh bản quyền: " + _licenseInfo.LicenseChannel));
				}
			}
		}
		catch
		{
		}
	}

	private async void RepairCheckLicense_Click(object sender, RoutedEventArgs e)
	{
		if (!RepairTryEnter())
		{
			return;
		}
		try
		{
			HeroRepair?.BeginBusy("Đang kiểm tra bản quyền Windows...", "Truy vấn WMI BIOS ACPI MSDM & slmgr.vbs...");
			await LoadLicenseStateAsync();
			await RepairHeroEndAsync(success: true, "Đã kiểm tra bản quyền");
			AppendRepairLog((_licenseInfo?.HasBiosKey ?? false) ? L("✓ Bản quyền Windows: " + LanguageManager.Translate(_licenseInfo.ActivationStatus) + " | Key BIOS: " + _licenseInfo.BiosProductKeyMasked, "✓ Windows license: " + LanguageManager.Translate(_licenseInfo.ActivationStatus) + " | BIOS key: " + _licenseInfo.BiosProductKeyMasked) : L("✓ Bản quyền Windows: " + LanguageManager.Translate(_licenseInfo?.ActivationStatus) + " | Key BIOS: Không có", "✓ Windows license: " + LanguageManager.Translate(_licenseInfo?.ActivationStatus) + " | BIOS key: None"));
		}
		catch (Exception ex)
		{
			RepairFail(ex);
		}
		finally
		{
			_repairBusy = false;
		}
	}

	private async void RepairCopyBiosKey_Click(object sender, RoutedEventArgs e)
	{
		if (_licenseInfo != null && _licenseInfo.HasBiosKey)
		{
			if (!(await SafeClipboard.TrySetTextAsync(_licenseInfo.BiosProductKey)))
			{
				ShowClipboardBusyAlert();
			}
			else
			{
				ShowFluentAlert(this, "Đã sao chép Product Key", "Product Key từ BIOS", L("Đã sao chép key đầy đủ vào Clipboard (" + _licenseInfo.BiosProductKeyMasked + ").\n\nKey này được nhúng vĩnh viễn trong chip BIOS của máy. Đừng dán vào nơi công khai.", "The full key was copied to the Clipboard (" + _licenseInfo.BiosProductKeyMasked + ").\n\nThis key is permanently embedded in the PC's BIOS chip. Do not paste it anywhere public."), isWarning: false);
			}
		}
		else
		{
			ShowFluentAlert(this, "Không có Product Key trong BIOS", "Product Key từ BIOS", "Máy này không nhúng sẵn OEM Product Key trong BIOS (thường gặp ở máy bàn tự lắp ráp hoặc máy DOS).");
		}
	}

	private async Task LoadTelemetryStateAsync()
	{
		try
		{
			bool flag = (await SystemRepairService.GetPowerStorageTweaksInfoAsync())?.IsTelemetryDisabled ?? false;
			if (BtnRepairToggleTelemetry != null)
			{
				BtnRepairToggleTelemetry.Content = (flag ? "BẬT LẠI TELEMETRY" : "TẮT TELEMETRY (HẠ TẢI DISK 100%)");
				BtnRepairToggleTelemetry.Style = (Style)FindResource(flag ? "BtnSoft" : "BtnMain");
			}
		}
		catch
		{
		}
	}

	private async void RepairToggleTelemetry_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (!RepairTryEnter())
			{
				return;
			}
			try
			{
				PowerStorageTweaksInfo powerStorageTweaksInfo = await SystemRepairService.GetPowerStorageTweaksInfoAsync();
				bool wantDisable = powerStorageTweaksInfo == null || !powerStorageTweaksInfo.IsTelemetryDisabled;
				HeroRepair?.BeginBusy(wantDisable ? "Đang tắt Telemetry & Diagnostic Data..." : "Đang bật lại Telemetry...", "Cấu hình DiagTrack & dmwappushservice...");
				string msg = await SystemRepairService.SetTelemetryStateAsync(wantDisable);
				bool flag = msg.TrimStart().StartsWith("✓");
				ToolsWindow toolsWindow = this;
				bool success = flag;
				string doneText;
				if (flag)
				{
					doneText = (wantDisable ? "Đã tắt Telemetry" : "Đã bật Telemetry");
				}
				else
				{
					doneText = "Không thực hiện được";
				}
				await toolsWindow.RepairHeroEndAsync(success, doneText);
				await LoadTelemetryStateAsync();
				AppendRepairLog(msg);
			}
			catch (Exception ex)
			{
				RepairFail(ex);
			}
			finally
			{
				_repairBusy = false;
			}
		}
	}

	private async void RepairScanContextMenu_Click(object sender, RoutedEventArgs e)
	{
		if (!RepairTryEnter())
		{
			return;
		}
		if (BtnRepairScanContextMenu != null)
		{
			BtnRepairScanContextMenu.IsEnabled = false;
		}
		try
		{
			HeroRepair?.BeginBusy("Đang quét tiện ích Menu Chuột Phải...", "Đọc Registry ContextMenuHandlers...");
			_contextMenuItems = await SystemRepairService.GetContextMenuItemsAsync();
			if (LstContextMenuHandlers != null)
			{
				LstContextMenuHandlers.ItemsSource = null;
			}
			if (LstContextMenuHandlers != null)
			{
				LstContextMenuHandlers.ItemsSource = _contextMenuItems;
			}
			if (PnlContextMenuResults != null)
			{
				PnlContextMenuResults.Visibility = Visibility.Visible;
			}
			await RepairHeroEndAsync(success: true, $"Tìm thấy {_contextMenuItems.Count} mục");
			AppendRepairLog($"✓ Đã quét xong Menu Chuột Phải: Tìm thấy {_contextMenuItems.Count} tiện ích đăng ký trong Explorer.");
		}
		catch (Exception ex)
		{
			RepairFail(ex);
		}
		finally
		{
			if (BtnRepairScanContextMenu != null)
			{
				BtnRepairScanContextMenu.IsEnabled = true;
			}
			_repairBusy = false;
		}
	}

	private async void RepairToggleContextMenuItem_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (!((sender as FrameworkElement)?.DataContext is ContextMenuItem contextMenuItem) || !RepairTryEnter())
			{
				return;
			}
			try
			{
				bool enable = !contextMenuItem.IsEnabled;
				AppendRepairLog(await SystemRepairService.ToggleContextMenuItemAsync(contextMenuItem, enable));
				_contextMenuItems = await SystemRepairService.GetContextMenuItemsAsync();
				if (LstContextMenuHandlers != null)
				{
					LstContextMenuHandlers.ItemsSource = null;
					LstContextMenuHandlers.ItemsSource = _contextMenuItems;
				}
			}
			catch (Exception ex)
			{
				RepairFail(ex);
			}
			finally
			{
				_repairBusy = false;
			}
		}
	}

	private async Task LoadBitLockerStateAsync()
	{
		try
		{
			_bitLockerInfo = await SystemRepairService.GetBitLockerInfoAsync();
			if (_bitLockerInfo == null)
			{
				return;
			}
			if (TxtRepairBitLockerStatus != null)
			{
				TxtRepairBitLockerStatus.Text = _bitLockerInfo.ProtectionStatus;
				TxtRepairBitLockerStatus.Foreground = (_bitLockerInfo.IsEncrypted ? new SolidColorBrush(Color.FromRgb(5, 150, 105)) : new SolidColorBrush(Color.FromRgb(180, 83, 9)));
			}
			if (TxtRepairBitLockerKey != null)
			{
				TextBlock txtRepairBitLockerKey = TxtRepairBitLockerKey;
				string text;
				if (_bitLockerInfo.HasRecoveryKey)
				{
					text = SecretRedactor.Scrub(_bitLockerInfo.RecoveryKey);
				}
				else
				{
					text = (_bitLockerInfo.IsEncrypted ? "(Chưa đọc được khóa – hãy chạy bằng quyền Administrator)" : "(Ổ C: không mã hóa)");
				}
				txtRepairBitLockerKey.Text = text;
			}
			if (BtnRepairCopyBitLockerKey != null)
			{
				BtnRepairCopyBitLockerKey.IsEnabled = _bitLockerInfo.HasRecoveryKey;
			}
			SyncBitLockerButtons();
			System.Windows.Controls.Button[] array = new System.Windows.Controls.Button[2] { BtnBitLockerSuspend, BtnBitLockerResume };
			foreach (System.Windows.Controls.Button button in array)
			{
				if (button != null)
				{
					button.IsEnabled = _bitLockerInfo.IsEncrypted;
					ToolTipService.SetShowOnDisabled(button, value: true);
					button.ToolTip = (_bitLockerInfo.IsEncrypted ? null : "Ổ C: không mã hóa BitLocker");
				}
			}
		}
		catch
		{
		}
	}

	private async void RepairCopyBitLockerKey_Click(object sender, RoutedEventArgs e)
	{
		if (_bitLockerInfo != null && _bitLockerInfo.HasRecoveryKey)
		{
			if (!(await SafeClipboard.TrySetTextAsync(_bitLockerInfo.RecoveryKey)))
			{
				ShowClipboardBusyAlert();
				return;
			}
			ShowFluentAlert(this, "Đã sao chép khóa BitLocker 48 số", "Khóa khôi phục BitLocker", L($"Đã sao chép mã khôi phục đầy đủ của ổ {_bitLockerInfo.DriveLetter} vào Clipboard ({SecretRedactor.Scrub(_bitLockerInfo.RecoveryKey)}).\n\nHãy dán và lưu chuỗi 48 số này vào nơi an toàn (ghi chú điện thoại/USB) phòng trường hợp máy đòi mã khôi phục khi cập nhật BIOS.", $"The full recovery key of drive {_bitLockerInfo.DriveLetter} was copied to the Clipboard ({SecretRedactor.Scrub(_bitLockerInfo.RecoveryKey)}).\n\nPaste and keep this 48-digit key somewhere safe (phone note/USB) in case the PC asks for it after a BIOS update."), isWarning: false);
		}
		else
		{
			ShowFluentAlert(this, "Không có khóa khôi phục", "BitLocker Recovery Key", "Ổ đĩa này hiện không bật BitLocker hoặc không tìm thấy mã Recovery Password.");
		}
	}

	private async Task LoadSystemTweaksStateAsync()
	{
		try
		{
			_sysTweaks = await SystemRepairService.GetSystemTweaksStateAsync();
			if (_sysTweaks != null)
			{
				if (TxtRepairClassicMenuStatus != null)
				{
					TxtRepairClassicMenuStatus.Text = (_sysTweaks.IsClassicContextMenuEnabled ? "Đang BẬT (Menu Win 10)" : "Mặc định Windows 11");
				}
				if (BtnRepairToggleClassicMenu != null)
				{
					BtnRepairToggleClassicMenu.Content = (_sysTweaks.IsClassicContextMenuEnabled ? "VỀ MENU WIN 11" : "BẬT MENU WIN 10");
					BtnRepairToggleClassicMenu.Style = (Style)FindResource(_sysTweaks.IsClassicContextMenuEnabled ? "BtnSoft" : "BtnMain");
				}
				if (TxtRepairDualBootStatus != null)
				{
					TxtRepairDualBootStatus.Text = (_sysTweaks.IsDualBootTimeFixEnabled ? "Đang BẬT (Chuẩn UTC)" : "Mặc định (LocalTime)");
				}
				if (BtnRepairToggleDualBoot != null)
				{
					BtnRepairToggleDualBoot.Content = (_sysTweaks.IsDualBootTimeFixEnabled ? "TẮT ĐỒNG BỘ UTC" : "SỬA LỆCH 7 TIẾNG");
					BtnRepairToggleDualBoot.Style = (Style)FindResource(_sysTweaks.IsDualBootTimeFixEnabled ? "BtnSoft" : "BtnMain");
				}
				if (TxtRepairVnTimeStatus != null)
				{
					TxtRepairVnTimeStatus.Text = SystemRepairService.GetVnTimeSummary();
				}
				if (TxtRepairVbsStatus != null)
				{
					TxtRepairVbsStatus.Text = (_sysTweaks.IsVbsDisabled ? "Đã TẮT (Tối ưu FPS)" : "Đang BẬT (Bảo mật)");
				}
				if (BtnRepairToggleVbs != null)
				{
					BtnRepairToggleVbs.Content = (_sysTweaks.IsVbsDisabled ? "BẬT LẠI VBS" : "TẮT VBS (+FPS)");
					BtnRepairToggleVbs.Style = (Style)FindResource(_sysTweaks.IsVbsDisabled ? "BtnSoft" : "BtnMain");
				}
				if (TxtRepairGameDvrStatus != null)
				{
					TxtRepairGameDvrStatus.Text = (_sysTweaks.IsGameDvrDisabled ? "Đã TẮT quay ngầm" : "Đang BẬT quay ngầm");
				}
				if (BtnRepairToggleGameDvr != null)
				{
					BtnRepairToggleGameDvr.Content = (_sysTweaks.IsGameDvrDisabled ? "BẬT LẠI GAME DVR" : "TẮT QUAY NGẦM");
					BtnRepairToggleGameDvr.Style = (Style)FindResource(_sysTweaks.IsGameDvrDisabled ? "BtnSoft" : "BtnMain");
				}
			}
		}
		catch
		{
		}
	}

	private async void RepairToggleClassicMenu_Click(object sender, RoutedEventArgs e)
	{
		if (!RepairTryEnter())
		{
			return;
		}
		try
		{
			bool flag = _sysTweaks == null || !_sysTweaks.IsClassicContextMenuEnabled;
			HeroRepair?.BeginBusy(flag ? "Đang chuyển sang Menu Chuột Phải Windows 10..." : "Đang khôi phục Menu Windows 11...", "Cấu hình Registry CLSID & Khởi động lại Explorer...");
			string msg = await SystemRepairService.SetClassicContextMenuStateAsync(flag);
			bool flag2 = msg.TrimStart().StartsWith("✓");
			await RepairHeroEndAsync(flag2, flag2 ? "Đã cập nhật Menu" : "Không thực hiện được");
			await LoadSystemTweaksStateAsync();
			AppendRepairLog(msg);
		}
		catch (Exception ex)
		{
			RepairFail(ex);
		}
		finally
		{
			_repairBusy = false;
		}
	}

	private async void RepairToggleDualBoot_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (!RepairTryEnter())
			{
				return;
			}
			try
			{
				bool dualBootTimeFixAsync = _sysTweaks == null || !_sysTweaks.IsDualBootTimeFixEnabled;
				HeroRepair?.BeginBusy("Đang cấu hình RealTimeIsUniversal...", "Đồng bộ giờ UTC trong BIOS RTC...");
				string msg = await SystemRepairService.SetDualBootTimeFixAsync(dualBootTimeFixAsync);
				bool flag = msg.TrimStart().StartsWith("✓");
				await RepairHeroEndAsync(flag, flag ? "Đã cập nhật Dual Boot Time" : "Không thực hiện được");
				await LoadSystemTweaksStateAsync();
				AppendRepairLog(msg);
			}
			catch (Exception ex)
			{
				RepairFail(ex);
			}
			finally
			{
				_repairBusy = false;
			}
		}
	}

	private async void RepairSyncVnTime_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (!RepairTryEnter())
			{
				return;
			}
			try
			{
				HeroRepair?.BeginBusy("Đang đồng bộ giờ Việt Nam (GMT+7)...", "Đặt múi giờ · Windows Time · hỏi máy chủ NTP...");
				SystemRepairService.VnTimeResult res = await SystemRepairService.SyncVietnamTimeAsync();
				await RepairHeroEndAsync(res.Ok, res.Ok ? "Đã đồng bộ giờ Việt Nam" : "Chưa đồng bộ hoàn tất");
				await LoadSystemTweaksStateAsync();
				AppendRepairLog(res.Report);
			}
			catch (Exception ex)
			{
				RestoreRepairHero();
				AppendRepairLog("Lỗi đồng bộ giờ: " + ex.Message);
			}
			finally
			{
				_repairBusy = false;
			}
		}
	}

	private async void RepairToggleVbs_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (!RepairTryEnter())
			{
				return;
			}
			try
			{
				bool wantDisable = _sysTweaks == null || !_sysTweaks.IsVbsDisabled;
				if (wantDisable && !ShowFluentConfirm(this, "Tắt VBS / Cách ly lõi (Core Isolation)?", "Thao tác này LÀM GIẢM bảo mật của Windows", "Tắt VBS giúp tăng vài FPS khi chơi game nhưng sẽ TẮT lớp bảo vệ Memory Integrity / Hypervisor của Windows, khiến máy dễ bị mã độc tấn công nhân hệ thống hơn.\n\nChỉ tắt nếu bạn thực sự cần hiệu năng. Có thể bật lại bất cứ lúc nào.", "Tắt VBS", isDanger: true))
				{
					_repairBusy = false;
					return;
				}
				HeroRepair?.BeginBusy(wantDisable ? "Đang tắt VBS / Cách ly lõi..." : "Đang bật lại VBS...", "Cấu hình HypervisorEnforcedCodeIntegrity...");
				string msg = await SystemRepairService.SetVbsStateAsync(wantDisable);
				bool flag = msg.TrimStart().StartsWith("✓");
				ToolsWindow toolsWindow = this;
				bool success = flag;
				string doneText;
				if (flag)
				{
					doneText = (wantDisable ? "Đã tắt VBS" : "Đã bật VBS");
				}
				else
				{
					doneText = "Không thực hiện được";
				}
				await toolsWindow.RepairHeroEndAsync(success, doneText);
				await LoadSystemTweaksStateAsync();
				AppendRepairLog(msg);
			}
			catch (Exception ex)
			{
				RepairFail(ex);
			}
			finally
			{
				_repairBusy = false;
			}
		}
	}

	private async void RepairToggleGameDvr_Click(object sender, RoutedEventArgs e)
	{
		if (!RepairTryEnter())
		{
			return;
		}
		try
		{
			bool wantDisable = _sysTweaks == null || !_sysTweaks.IsGameDvrDisabled;
			HeroRepair?.BeginBusy(wantDisable ? "Đang tắt Xbox Game DVR..." : "Đang bật lại Game DVR...", "Cấu hình GameConfigStore & GameDVR...");
			string msg = await SystemRepairService.SetGameDvrStateAsync(wantDisable);
			bool flag = msg.TrimStart().StartsWith("✓");
			ToolsWindow toolsWindow = this;
			bool success = flag;
			string doneText;
			if (flag)
			{
				doneText = (wantDisable ? "Đã tắt Game DVR" : "Đã bật Game DVR");
			}
			else
			{
				doneText = "Không thực hiện được";
			}
			await toolsWindow.RepairHeroEndAsync(success, doneText);
			await LoadSystemTweaksStateAsync();
			AppendRepairLog(msg);
		}
		catch (Exception ex)
		{
			RepairFail(ex);
		}
		finally
		{
			_repairBusy = false;
		}
	}

	private async void RepairScanBsod_Click(object sender, RoutedEventArgs e)
	{
		if (!RepairTryEnter())
		{
			return;
		}
		if (BtnRepairScanBsod != null)
		{
			BtnRepairScanBsod.IsEnabled = false;
		}
		try
		{
			HeroRepair?.BeginBusy("Đang quét tệp Minidump màn hình xanh...", "Tìm kiếm trong C:\\Windows\\Minidump & System EventLog...");
			(List<BsodCrashItem> Items, bool MinidumpDenied) scan = await SystemRepairService.GetRecentBsodCrashesAsync();
			(_bsodCrashes, _) = scan;
			if (LstBsodCrashes != null)
			{
				LstBsodCrashes.ItemsSource = null;
				LstBsodCrashes.ItemsSource = _bsodCrashes;
			}
			if (PnlBsodResults != null)
			{
				PnlBsodResults.Visibility = Visibility.Visible;
			}
			bool unsure = scan.MinidumpDenied && _bsodCrashes.Count == 0;
			await RepairHeroEndAsync(!unsure, (_bsodCrashes.Count > 0) ? $"Phát hiện {_bsodCrashes.Count} lỗi BSOD" : "Hệ thống sạch, không có BSOD");
			if (_bsodCrashes.Count > 0)
			{
				int count = _bsodCrashes.Count;
				AppendRepairLog(scan.MinidumpDenied ? L($"⚠ Phát hiện {count} lần máy bị Màn hình xanh (BSOD) gần đây (lấy từ nhật ký sự kiện — không đọc được thư mục Minidump vì thiếu quyền Administrator).", $"⚠ Found {count} recent Blue Screen (BSOD) crashes (from the event log — the Minidump folder couldn't be read without Administrator rights).") : $"⚠ Phát hiện {count} lần máy bị Màn hình xanh (BSOD) gần đây. Xem bảng chi tiết bên trên.");
			}
			else if (unsure)
			{
				AppendRepairLog(L("⚠ Không đọc được thư mục C:\\Windows\\Minidump (cần quyền Administrator). Nhật ký sự kiện không ghi BSOD nào, nhưng CHƯA thể kết luận máy sạch — chạy CA05 bằng Administrator rồi quét lại.", "⚠ Couldn't read C:\\Windows\\Minidump (Administrator rights required). The event log shows no BSOD, but the machine can't be confirmed clean yet — run CA05 as Administrator and scan again."));
			}
			else
			{
				AppendRepairLog("✓ Tuyệt vời! Không phát hiện tệp Minidump hoặc ghi nhận lỗi Màn hình xanh (BSOD) nào trên máy.");
			}
		}
		catch (Exception ex)
		{
			RepairFail(ex);
		}
		finally
		{
			if (BtnRepairScanBsod != null)
			{
				BtnRepairScanBsod.IsEnabled = true;
			}
			_repairBusy = false;
		}
	}

	private void ToolsWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
	{
		if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control && (e.Key == Key.K || e.Key == Key.F))
		{
			try
			{
				OpenToolsSpotlight();
			}
			catch (Exception ex)
			{
				Diag.Silent("Tools.Spotlight", ex);
			}
			e.Handled = true;
		}
	}

	private async void RestartFirmware_Click(object sender, RoutedEventArgs e)
	{
		string title = L("Khởi động lại vào BIOS/UEFI", "Restart to BIOS/UEFI");
		switch (FirmwareRestartLogic.Check(FirmwareRestartService.DetectMode(), ElevationService.RequireAdmin()))
		{
		case FirmwareRestartLogic.Readiness.NotUefi:
			ShowFluentAlert(this, title, L("Máy không khởi động bằng UEFI", "This PC does not boot with UEFI"), L("Windows chỉ vào được màn hình cài đặt trên máy UEFI. Máy này cần bấm phím vào BIOS của hãng lúc vừa bật máy.", "Windows can only open the firmware settings on UEFI PCs. On this PC, press the manufacturer's BIOS key right after powering on."));
			return;
		case FirmwareRestartLogic.Readiness.NeedsAdmin:
			ShowFluentAlert(this, title, L("Cần quyền Administrator", "Administrator rights required"), LanguageManager.T("elev.needadmin"));
			return;
		}
		if (!ShowFluentConfirm(this, title, L("Máy sẽ khởi động lại sau 5 giây", "The PC will restart in 5 seconds"), L("Hãy lưu công việc đang mở trước khi tiếp tục.\n\nNếu ổ đĩa bật BitLocker, đổi thiết lập trong BIOS/UEFI có thể khiến Windows hỏi khóa khôi phục. Hãy chuẩn bị sẵn khóa đó.", "Save your open work before continuing.\n\nIf the drive uses BitLocker, changing BIOS/UEFI settings may make Windows ask for the recovery key. Keep that key ready."), L("Khởi động lại", "Restart"), isDanger: true))
		{
			return;
		}
		BtnRestartFirmware.IsEnabled = false;
		try
		{
			using (ActivityScope())
			{
				int num = await FirmwareRestartService.RequestRestartAsync();
				if (num == 0)
				{
					Status(L("Máy sẽ khởi động lại vào BIOS/UEFI sau 5 giây. Hủy bằng lệnh shutdown /a.", "The PC will restart to BIOS/UEFI in 5 seconds. Cancel with shutdown /a."));
					return;
				}
				ShowFluentAlert(this, title, L("Không khởi động lại được", "Could not restart"), FirmwareRestartLogic.FailureText(num));
			}
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, title, L("Không khởi động lại được", "Could not restart"), ex.Message);
		}
		finally
		{
			BtnRestartFirmware.IsEnabled = true;
		}
	}

	private void OpenSystemTool_Click(object sender, RoutedEventArgs e)
	{
		string text = ((sender as FrameworkElement)?.Tag as string) ?? "";
		if (string.IsNullOrWhiteSpace(text))
		{
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo(text)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Không mở được công cụ", "Công cụ hệ thống", "Không mở được “" + text + "”: " + ex.Message);
		}
	}

	private async Task<Tuple<int, string, string>> RunHiddenCmdAsync(string command, int timeoutMs)
	{
		return await Task.Run(() =>
		{
			try
			{
				using Process process = Process.Start(new ProcessStartInfo("cmd.exe", "/c chcp 65001 >nul & " + command)
				{
					UseShellExecute = false,
					CreateNoWindow = true,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					StandardOutputEncoding = Encoding.UTF8,
					StandardErrorEncoding = Encoding.UTF8
				});
				if (process == null)
				{
					return Tuple.Create(-1, "", "Không chạy được cmd.exe");
				}
				string text = ProcUtil.Read(process, timeoutMs, out var stderr);
				int item = -2;
				try
				{
					item = process.ExitCode;
				}
				catch
				{
				}
				return Tuple.Create(item, text ?? "", stderr ?? "");
			}
			catch (Exception ex)
			{
				return Tuple.Create(-3, "", ex.Message);
			}
		});
	}

	private string TailText(string s, int max)
	{
		s = s ?? "";
		if (s.Length > max)
		{
			return "…" + s.Substring(s.Length - max);
		}
		return s;
	}

	private string FmtBytes(long bytes)
	{
		if (bytes < 0)
		{
			return "không đọc được";
		}
		if (bytes >= 1073741824)
		{
			return ((double)bytes / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
		}
		if (bytes >= 1048576)
		{
			return ((double)bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
		}
		if (bytes >= 1024)
		{
			return ((double)bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB";
		}
		return bytes + " byte";
	}

	private long GetFreeBytes(string root)
	{
		try
		{
			return new DriveInfo(root).AvailableFreeSpace;
		}
		catch
		{
			return -1L;
		}
	}

	private void SetDriverBackupStatus(string text)
	{
		text = LanguageManager.Translate(text ?? "");
		if (TxtDriverBackupStatus != null)
		{
			TxtDriverBackupStatus.Text = text;
			TxtDriverBackupStatus.Visibility = Visibility.Visible;
		}
		AppendRepairLog(text);
	}

	private void SetRestorePointStatus(string text)
	{
		text = LanguageManager.Translate(text ?? "");
		if (TxtRestorePointStatus != null)
		{
			TxtRestorePointStatus.Text = text;
			TxtRestorePointStatus.Visibility = Visibility.Visible;
		}
		AppendRepairLog(text);
	}

	private void SetCleanupStatus(string text)
	{
		text = LanguageManager.Translate(text ?? "");
		if (TxtCleanupWindowsUpdateStatus != null)
		{
			TxtCleanupWindowsUpdateStatus.Text = text;
			TxtCleanupWindowsUpdateStatus.Visibility = Visibility.Visible;
		}
		AppendRepairLog(text);
	}

	private void SetPrinterReport(string text)
	{
		text = LanguageManager.Translate(text ?? "");
		if (TxtPrinterFixReport != null)
		{
			TxtPrinterFixReport.Text = text;
		}
		if (!string.IsNullOrWhiteSpace(text))
		{
			string text2 = text.Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
			if (!string.IsNullOrWhiteSpace(text2))
			{
				Status(text2);
			}
		}
	}

	private string BitLockerDrive()
	{
		try
		{
			return string.IsNullOrWhiteSpace(_bitLockerInfo?.DriveLetter) ? "C:" : _bitLockerInfo.DriveLetter;
		}
		catch
		{
			return "C:";
		}
	}

	private async void BitLockerOff_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (_bitlockerBusy || _blBusy || NewPcBlocks())
			{
				return;
			}
			_bitlockerBusy = true;
			try
			{
				string drive = BitLockerDrive();
				Tuple<int, string, string> tuple = await RunHiddenCmdAsync("manage-bde -status " + drive, 30000);
				if (tuple.Item1 != 0)
				{
					AppendRepairLog("Không đọc được trạng thái BitLocker (manage-bde -status thất bại, mã " + tuple.Item1 + "): " + TailText((tuple.Item2 + "\n" + tuple.Item3).Trim(), 400) + "\nHướng xử lý: kiểm tra quyền admin (bấm “Khởi động lại với quyền Admin”), hoặc máy này không hỗ trợ BitLocker.");
					return;
				}
				BitLockerStatus parsed = BitLockerStatus.ParseManageBdeStatus(tuple.Item2);
				if (parsed.IsFullyDecrypted)
				{
					AppendRepairLog("Ổ " + drive + " chưa mã hóa — chỉ cần chặn Windows tự bật lại.");
					SetAutoEncryptionBlocked(block: true);
					await LoadBitLockerStateAsync();
					return;
				}
				if (parsed.IsLocked == true)
				{
					ShowFluentAlert(this, "Ổ đang khóa — cần mã khôi phục", "BitLocker", "Ổ " + drive + " đang ở trạng thái LOCKED (khóa). CA05 không tự mở khóa.\n\nCách xử lý: mở khóa ổ bằng mã khôi phục 48 số (nút “Sao chép mã 48 số” ở trên) hoặc mật khẩu, rồi bấm lại “Tắt BitLocker (giải mã)”.");
					return;
				}
				if (parsed.IsDecrypting)
				{
					AppendRepairLog("Ổ " + drive + " ĐANG GIẢI MÃ dở (" + (parsed.PercentageEncrypted.HasValue ? ("còn " + parsed.PercentageEncrypted.Value.ToString("0") + "% mã hóa") : "không đọc được %") + ") — không chạy lại lệnh, chỉ theo dõi tiến độ.");
					StartBitLockerPolling(drive);
					return;
				}
				List<BitLockerProtectors.Kind> kinds = await BitLockerService.ReadProtectorsAsync(drive);
				(string, string)? tuple2 = BitLockerProtectors.TurnOffGuard(drive, kinds);
				if (tuple2.HasValue)
				{
					(string, string) valueOrDefault = tuple2.GetValueOrDefault();
					string text = L(valueOrDefault.Item1, valueOrDefault.Item2);
					AppendRepairLog("⚠ " + text);
					ShowFluentAlert(this, L("Không tắt BitLocker", "BitLocker left on"), "BitLocker", text);
					return;
				}
				BitLockerProtectors.Protection protection = BitLockerProtectors.Classify(kinds);
				bool flag = (uint)(protection - 1) <= 1u;
				bool flag2 = flag;
				if (parsed.Conversion == BitLockerStatus.ConversionState.DecryptionPaused)
				{
					Tuple<int, string, string> tuple3 = await RunHiddenCmdAsync("manage-bde -resume " + drive, 60000);
					AppendRepairLog((tuple3.Item1 == 0) ? L("✓ Ổ " + drive + ": tiếp tục giải mã đang tạm dừng — theo dõi tiến độ bên dưới.", "✓ " + drive + ": paused decryption resumed — progress below.") : (L("✗ Không tiếp tục giải mã được: ", "✗ Could not resume decryption: ") + TailText((tuple3.Item2 + " " + tuple3.Item3).Trim(), 300)));
					if (tuple3.Item1 == 0)
					{
						StartBitLockerPolling(drive);
					}
				}
				else if (flag2 ? ShowFluentConfirm(this, L("Tắt BitLocker ổ " + drive + "?", "Turn off BitLocker on " + drive + "?"), L("Chỉ có bảo vệ tự động của Windows", "Only automatic Windows protection"), L($"Ổ {drive} chỉ có bảo vệ tự động ({BitLockerProtectors.Describe(kinds).Vi}). Giải mã chạy nền, nên cắm sạc; tiến độ hiện bên dưới. CA05 chặn luôn việc Windows tự bật lại mã hóa thiết bị.", $"Drive {drive} only has automatic protection ({BitLockerProtectors.Describe(kinds).En}). Decryption runs in the background, keep it plugged in; progress is shown below. CA05 also stops Windows from re-enabling device encryption."), L("Tắt BitLocker (giải mã)", "Turn off BitLocker (decrypt)")) : ShowFluentConfirm(this, "Tắt BitLocker — GIẢI MÃ HOÀN TOÀN ổ " + drive + "?", "Hành động nhạy cảm, không hoàn tác nhanh được", "Ổ " + drive + " sẽ được GIẢI MÃ HOÀN TOÀN:\n\n• Mất nhiều thời gian tùy dung lượng ổ (ổ lớn có thể mất hàng giờ).\n• PHẢI cắm sạc / không tắt máy giữa chừng — tắt máy giữa chừng có thể làm hỏng dữ liệu.\n• Sau khi tắt xong, dữ liệu trên ổ KHÔNG còn mã hóa — ai cầm được ổ đều đọc được.\n• Hãy chắc chắn đã lưu mã khôi phục 48 số ở nơi an toàn trước khi tắt.\n• TẮT VĨNH VIỄN: CA05 chặn luôn việc Windows tự bật lại mã hóa thiết bị (bấm “Bật BitLocker” để gỡ chặn).\n\nCA05 chỉ báo “đã tắt” khi manage-bde xác nhận Protection Status = Off / Fully Decrypted — không báo sớm.", "Tôi hiểu — Tắt BitLocker (giải mã)", isDanger: true))
				{
					AppendRepairLog("Đang chạy manage-bde -off " + drive + " — bắt đầu giải mã, theo dõi tiến độ bên dưới...");
					if (string.Equals(drive, Environment.GetEnvironmentVariable("SystemDrive"), StringComparison.OrdinalIgnoreCase))
					{
						await RunHiddenCmdAsync("manage-bde -autounlock -ClearAllKeys " + drive, 60000);
					}
					Tuple<int, string, string> tuple4 = await RunHiddenCmdAsync("manage-bde -off " + drive, 60000);
					string s = (tuple4.Item2 + "\n" + tuple4.Item3).Trim();
					if (tuple4.Item1 != 0)
					{
						AppendRepairLog("✗ manage-bde -off thất bại (mã " + tuple4.Item1 + "): " + TailText(s, 800) + "\nHướng xử lý: kiểm tra quyền admin (bấm “Khởi động lại với quyền Admin”), ổ có đang khóa không (cần mã khôi phục), hoặc chạy lại sau.");
					}
					else
					{
						SetAutoEncryptionBlocked(block: true);
						AppendRepairLog("manage-bde -off đã nhận lệnh. Bắt đầu theo dõi tiến độ giải mã (mỗi 15 giây) — CHƯA kết luận xong.");
						StartBitLockerPolling(drive);
					}
				}
			}
			catch (Exception ex)
			{
				AppendRepairLog("Lỗi tắt BitLocker: " + ex.Message);
			}
			finally
			{
				_bitlockerBusy = false;
			}
		}
	}

	private static bool IsAutoEncryptionBlocked()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\BitLocker");
			return registryKey?.GetValue("PreventDeviceEncryption") is int num && num == 1;
		}
		catch
		{
			return false;
		}
	}

	private bool SetAutoEncryptionBlocked(bool block)
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SYSTEM\\CurrentControlSet\\Control\\BitLocker", writable: true);
			if (block)
			{
				registryKey.SetValue("PreventDeviceEncryption", 1, RegistryValueKind.DWord);
			}
			else
			{
				registryKey.DeleteValue("PreventDeviceEncryption", throwOnMissingValue: false);
			}
			AppendRepairLog(block ? "✓ Đã chặn Windows tự bật lại mã hóa thiết bị (HKLM\\SYSTEM\\CurrentControlSet\\Control\\BitLocker PreventDeviceEncryption = 1)." : "✓ Đã gỡ chặn tự mã hóa thiết bị (xóa PreventDeviceEncryption).");
			return IsAutoEncryptionBlocked() == block;
		}
		catch (Exception ex)
		{
			AppendRepairLog("✗ Không ghi được khóa chặn tự mã hóa: " + ex.Message);
			return false;
		}
	}

	private void SyncBitLockerButtons()
	{
		bool flag = _bitLockerInfo?.IsEncrypted ?? false;
		bool flag2 = IsAutoEncryptionBlocked();
		if (BtnBitLockerOn != null)
		{
			BtnBitLockerOn.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
		}
		if (BtnBitLockerOff != null)
		{
			System.Windows.Controls.Button btnBitLockerOff = BtnBitLockerOff;
			string content;
			if (flag)
			{
				content = "Tắt BitLocker vĩnh viễn (giải mã + chặn tự bật lại)";
			}
			else
			{
				content = (flag2 ? "✓ Đã tắt vĩnh viễn (Windows không tự bật lại)" : "Chặn Windows tự bật lại BitLocker");
			}
			btnBitLockerOff.Content = content;
			BtnBitLockerOff.IsEnabled = flag || !flag2;
		}
	}

	private async void BitLockerOn_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (_bitlockerBusy || _blBusy || NewPcBlocks())
			{
				return;
			}
			_bitlockerBusy = true;
			try
			{
				string drive = BitLockerDrive();
				Tuple<int, string, string> tuple = await RunHiddenCmdAsync("manage-bde -status " + drive, 30000);
				if (tuple.Item1 != 0)
				{
					AppendRepairLog("Không đọc được trạng thái BitLocker (manage-bde -status thất bại, mã " + tuple.Item1 + "): " + TailText((tuple.Item2 + "\n" + tuple.Item3).Trim(), 400) + "\nThường gặp: Windows bản Home không có BitLocker đầy đủ (chỉ có “Device encryption” trong Settings), hoặc chưa chạy quyền Admin.");
					return;
				}
				BitLockerStatus parsed = BitLockerStatus.ParseManageBdeStatus(tuple.Item2);
				if (parsed.IsDecrypting)
				{
					ShowFluentAlert(this, "Ổ đang giải mã", "BitLocker", "Ổ " + drive + " đang trong quá trình GIẢI MÃ. Hãy đợi giải mã xong rồi mới bật lại BitLocker.");
					StartBitLockerPolling(drive);
					return;
				}
				(string, string)? tuple2 = BitLockerProtectors.TurnOnGuard(drive, parsed, await BitLockerService.ReadProtectorsAsync(drive));
				if (tuple2.HasValue)
				{
					(string, string) valueOrDefault = tuple2.GetValueOrDefault();
					string text = L(valueOrDefault.Item1, valueOrDefault.Item2);
					AppendRepairLog("⚠ " + text);
					ShowFluentAlert(this, L("BitLocker đã có sẵn", "BitLocker already present"), "BitLocker", text);
					if (parsed.Conversion == BitLockerStatus.ConversionState.EncryptionInProgress)
					{
						StartBitLockerPolling(drive, encrypting: true);
					}
					else
					{
						await LoadBitLockerStateAsync();
					}
				}
				else
				{
					if (!ShowFluentConfirm(this, "Bật BitLocker — MÃ HÓA ổ " + drive + "?", "Mã hóa chạy nền, máy vẫn dùng bình thường", "CA05 sẽ bật BitLocker cho ổ " + drive + ":\n\n• Thêm khóa TPM (máy tự mở khóa khi khởi động) + tạo MÃ KHÔI PHỤC 48 SỐ.\n• Chỉ mã hóa phần đã dùng (Used space only) — nhanh hơn, phù hợp máy mới / máy test.\n• Mã hóa chạy nền; nên cắm sạc. Có thể tắt máy giữa chừng, Windows sẽ tự làm tiếp.\n• BẮT BUỘC lưu mã 48 số ở nơi an toàn (USB / giấy / điện thoại). Mất mã + đổi BIOS/TPM = có thể MẤT DỮ LIỆU.\n• Cần TPM 2.0 đang bật và Windows bản Pro/Enterprise/Education.\n\nCA05 chỉ báo “đã bật” khi manage-bde xác nhận Fully Encrypted — không báo sớm.", "Tôi hiểu — Bật BitLocker", isDanger: true))
					{
						return;
					}
					BitLockerService.Block[] allBlocks = BitLockerService.AllBlocks;
					foreach (BitLockerService.Block b in allBlocks)
					{
						if (BitLockerService.IsBlocked(b))
						{
							AppendRepairLog(BitLockerService.SetBlock(b, on: false).Item2);
						}
					}
					bool? tpmReady = await ReadTpmReadyAsync();
					if (tpmReady == false)
					{
						AppendRepairLog(L("✗ Không bật BitLocker cho ổ " + drive + ".", "✗ BitLocker not turned on for drive " + drive + ".") + "\n" + BitLockerTpmPrecheck.Explain(BitLockerTpmPrecheck.Diagnosis.TpmNotReady));
						return;
					}
					bool winReRetried = false;
					while (true)
					{
						AppendRepairLog(L("Đang thêm khóa TPM cho ổ " + drive + "...", "Adding TPM protector for drive " + drive + "..."));
						Tuple<int, string, string> tpm = await RunHiddenCmdAsync("manage-bde -protectors -add " + drive + " -TPM", 60000);
						string tpmOut = (tpm.Item2 + "\n" + tpm.Item3).Trim();
						if (tpm.Item1 == 0 || Regex.IsMatch(tpmOut, "already|đã có|0x80310031", RegexOptions.IgnoreCase))
						{
							break;
						}
						BitLockerTpmPrecheck.WinReState winReState = await ReadWinReStateAsync();
						bool flag = WinReImagePresent();
						BitLockerTpmPrecheck.Diagnosis diagnosis = BitLockerTpmPrecheck.Diagnose(tpmReady, winReState, flag);
						string text2 = L($"✗ Không thêm được khóa TPM (mã {tpm.Item1}): {TailText(tpmOut, 600)}", $"✗ Could not add the TPM protector (code {tpm.Item1}): {TailText(tpmOut, 600)}");
						string value = winReState switch
						{
							BitLockerTpmPrecheck.WinReState.Disabled => L("đang tắt", "disabled"), 
							BitLockerTpmPrecheck.WinReState.Enabled => L("đang bật", "enabled"), 
							_ => L("không rõ", "unknown"), 
						};
						string value2 = ((tpmReady == true) ? L("sẵn sàng", "ready") : L("không rõ", "unknown"));
						string value3 = (flag ? L("còn", "present") : L("không có", "missing"));
						string text3 = L($"Kiểm tra: TPM {value2} · Windows RE {value} · Winre.wim {value3}", $"Checks: TPM {value2} · Windows RE {value} · Winre.wim {value3}");
						AppendRepairLog(text2 + "\n" + text3 + "\n" + BitLockerTpmPrecheck.Explain(diagnosis));
						if (((diagnosis != BitLockerTpmPrecheck.Diagnosis.EnableWinRe) | winReRetried) || !ShowFluentConfirm(this, L("Bật Windows RE rồi thử lại?", "Enable Windows RE and try again?"), L("BitLocker cần Windows RE để thêm khóa TPM", "BitLocker needs Windows RE to add the TPM protector"), BitLockerTpmPrecheck.Explain(diagnosis), L("Bật WinRE", "Enable WinRE"), isDanger: false, MessageBoxButton.YesNo, L("Để sau", "Not now")))
						{
							return;
						}
						winReRetried = true;
						AppendRepairLog(L("Đang chạy reagentc /enable ...", "Running reagentc /enable ..."));
						Tuple<int, string, string> re = await RunHiddenCmdAsync("reagentc /enable", 120000);
						string reOut = (re.Item2 + "\n" + re.Item3).Trim();
						BitLockerTpmPrecheck.WinReState winReState2 = await ReadWinReStateAsync();
						if (re.Item1 != 0 || winReState2 != BitLockerTpmPrecheck.WinReState.Enabled)
						{
							AppendRepairLog(L($"✗ Không bật được Windows RE (mã {re.Item1}): {TailText(reOut, 600)}", $"✗ Could not enable Windows RE (code {re.Item1}): {TailText(reOut, 600)}") + "\n" + BitLockerTpmPrecheck.Explain(BitLockerTpmPrecheck.Diagnosis.WinReImageMissing));
							return;
						}
						AppendRepairLog(L("✓ Đã bật Windows RE — thử thêm khóa TPM lại.", "✓ Windows RE enabled — retrying the TPM protector."));
					}
					AppendRepairLog(L("Đang chạy manage-bde -on " + drive + " -UsedSpaceOnly -RecoveryPassword -SkipHardwareTest ...", "Running manage-bde -on " + drive + " -UsedSpaceOnly -RecoveryPassword -SkipHardwareTest ..."));
					Tuple<int, string, string> tuple3 = await RunHiddenCmdAsync("manage-bde -on " + drive + " -UsedSpaceOnly -RecoveryPassword -SkipHardwareTest", 120000);
					string s = (tuple3.Item2 + "\n" + tuple3.Item3).Trim();
					if (tuple3.Item1 != 0)
					{
						AppendRepairLog(L($"✗ manage-bde -on thất bại (mã {tuple3.Item1}): {TailText(s, 800)}\nHướng xử lý: kiểm tra bản Windows (Home không hỗ trợ), TPM trong BIOS, Windows RE (reagentc /info), hoặc chính sách nhóm BitLocker.", $"✗ manage-bde -on failed (code {tuple3.Item1}): {TailText(s, 800)}\nFix: check the Windows edition (Home is not supported), the TPM in BIOS, Windows RE (reagentc /info), or BitLocker group policy."));
					}
					else
					{
						AppendRepairLog(L("✓ manage-bde -on đã nhận lệnh — mã hóa chạy nền. Theo dõi tiến độ mỗi 15 giây.", "✓ manage-bde -on accepted — encryption runs in the background. Checking progress every 15 seconds."));
						await LoadBitLockerStateAsync();
						if (_bitLockerInfo != null && _bitLockerInfo.HasRecoveryKey)
						{
							ShowFluentAlert(this, "LƯU NGAY mã khôi phục 48 số", "BitLocker đã bật", "Mã khôi phục ổ " + drive + ":\n" + _bitLockerInfo.RecoveryKey + "\n\nHãy chép / chụp lại và cất ở nơi an toàn NGOÀI máy này. Bấm “Sao chép mã 48 số” để chép vào clipboard.", isWarning: false);
						}
						StartBitLockerPolling(drive, encrypting: true);
					}
				}
			}
			catch (Exception ex)
			{
				AppendRepairLog("Lỗi bật BitLocker: " + ex.Message);
			}
			finally
			{
				_bitlockerBusy = false;
			}
		}
	}

	private async void BitLockerSuspend_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (_bitlockerBusy)
			{
				return;
			}
			try
			{
				string drive = BitLockerDrive();
				if (!ShowFluentConfirm(this, "Tạm dừng bảo vệ BitLocker?", "Tạm dừng (suspend) — KHÁC với Tắt hẳn", "Tạm dừng bảo vệ trên ổ " + drive + " (manage-bde -protectors -disable):\n\n• Dữ liệu VẪN MÃ HÓA — chỉ tạm tắt bảo vệ khởi động (ví dụ để cập nhật BIOS/firmware).\n• Bấm “Bật lại bảo vệ” là khôi phục ngay, không cần giải mã lại.\n• KHÁC với “Tắt hẳn (giải mã)” — Tắt hẳn giải mã toàn bộ ổ, dữ liệu không còn mã hóa.", "Tạm dừng bảo vệ"))
				{
					return;
				}
				using (ActivityScope())
				{
					Tuple<int, string, string> tuple = await RunHiddenCmdAsync("manage-bde -protectors -disable " + drive, 60000);
					string s = (tuple.Item2 + "\n" + tuple.Item3).Trim();
					if (tuple.Item1 != 0)
					{
						AppendRepairLog("✗ Tạm dừng bảo vệ thất bại (mã " + tuple.Item1 + "): " + TailText(s, 800));
					}
					else
					{
						AppendRepairLog("✓ Đã tạm dừng bảo vệ BitLocker trên ổ " + drive + " (dữ liệu vẫn mã hóa). Bấm “Bật lại bảo vệ” để khôi phục.\n" + TailText(s, 400));
					}
					await LoadBitLockerStateAsync();
				}
			}
			catch (Exception ex)
			{
				AppendRepairLog("Lỗi tạm dừng BitLocker: " + ex.Message);
			}
		}
	}

	private async void BitLockerResume_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (_bitlockerBusy)
			{
				return;
			}
			try
			{
				string drive = BitLockerDrive();
				using (ActivityScope())
				{
					Tuple<int, string, string> tuple = await RunHiddenCmdAsync("manage-bde -protectors -enable " + drive, 60000);
					string s = (tuple.Item2 + "\n" + tuple.Item3).Trim();
					if (tuple.Item1 != 0)
					{
						AppendRepairLog("✗ Bật lại bảo vệ thất bại (mã " + tuple.Item1 + "): " + TailText(s, 800));
					}
					else
					{
						AppendRepairLog("✓ Đã bật lại bảo vệ BitLocker trên ổ " + drive + ".\n" + TailText(s, 400));
					}
					await LoadBitLockerStateAsync();
				}
			}
			catch (Exception ex)
			{
				AppendRepairLog("Lỗi bật lại BitLocker: " + ex.Message);
			}
		}
	}

	private void StartBitLockerPolling(string drive, bool encrypting = false)
	{
		StopBitLockerPolling(collapseProgress: false);
		_bitlockerPollDrive = drive;
		_bitlockerPollEncrypt = encrypting;
		if (TxtBitLockerProgress != null)
		{
			TxtBitLockerProgress.Text = "Đang theo dõi tiến độ " + (encrypting ? "mã hóa" : "giải mã") + " ổ " + drive + " (cập nhật mỗi 15 giây)...";
			TxtBitLockerProgress.Visibility = Visibility.Visible;
		}
		if (BtnBitLockerStopTracking != null)
		{
			BtnBitLockerStopTracking.Visibility = Visibility.Visible;
		}
		_bitlockerTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(15L)
		};
		_bitlockerTimer.Tick += async (object? s, EventArgs ev) =>
		{
			if (_bitlockerPolling)
			{
				return;
			}
			_bitlockerPolling = true;
			try
			{
				await PollBitLockerOnceAsync();
			}
			finally
			{
				_bitlockerPolling = false;
			}
		};
		_bitlockerTimer.Start();
		PollBitLockerOnceAsync();
	}

	private async Task PollBitLockerOnceAsync()
	{
		string drive = _bitlockerPollDrive;
		if (string.IsNullOrWhiteSpace(drive))
		{
			return;
		}
		try
		{
			Tuple<int, string, string> tuple = await RunHiddenCmdAsync("manage-bde -status " + drive, 30000);
			if (_bitlockerPollDrive != drive)
			{
				return;
			}
			BitLockerStatus bitLockerStatus = BitLockerStatus.ParseManageBdeStatus(tuple.Item2);
			if (_bitlockerPollEncrypt)
			{
				if (bitLockerStatus.Conversion == BitLockerStatus.ConversionState.FullyEncrypted)
				{
					string text = ((bitLockerStatus.ProtectionOn == true) ? "bảo vệ BẬT" : "bảo vệ chưa bật (bấm “Bật lại bảo vệ”)");
					if (TxtBitLockerProgress != null)
					{
						TxtBitLockerProgress.Text = "✓ Đã mã hóa xong ổ " + drive + " (Fully Encrypted, " + text + " — xác nhận bằng manage-bde).";
					}
					AppendRepairLog("✓ Đã bật BitLocker trên ổ " + drive + " — manage-bde xác nhận Fully Encrypted, " + text + ".");
					StopBitLockerPolling(collapseProgress: false);
					await LoadBitLockerStateAsync();
				}
				else if (bitLockerStatus.Conversion == BitLockerStatus.ConversionState.EncryptionInProgress)
				{
					string text2 = (bitLockerStatus.PercentageEncrypted.HasValue ? (bitLockerStatus.PercentageEncrypted.Value.ToString("0.0") + "%") : "không đọc được %");
					if (TxtBitLockerProgress != null)
					{
						TxtBitLockerProgress.Text = "Đang mã hóa ổ " + drive + ": " + text2 + " — máy vẫn dùng được, nên cắm sạc. (Cập nhật mỗi 15 giây)";
					}
				}
				else if (TxtBitLockerProgress != null)
				{
					TxtBitLockerProgress.Text = "Chưa thấy ổ " + drive + " bắt đầu mã hóa (manage-bde chưa báo Encryption in Progress) — sẽ thử lại sau 15 giây.";
				}
			}
			else if (bitLockerStatus.IsFullyDecrypted)
			{
				if (TxtBitLockerProgress != null)
				{
					TxtBitLockerProgress.Text = "✓ Đã tắt BitLocker trên ổ " + drive + " (Protection Status = Off / Fully Decrypted — xác nhận bằng manage-bde).";
				}
				AppendRepairLog("✓ Đã tắt BitLocker trên ổ " + drive + " — manage-bde xác nhận Fully Decrypted, dữ liệu không còn mã hóa.");
				StopBitLockerPolling(collapseProgress: false);
				await LoadBitLockerStateAsync();
			}
			else if (bitLockerStatus.IsDecrypting)
			{
				string text3 = (bitLockerStatus.PercentageEncrypted.HasValue ? ("còn " + bitLockerStatus.PercentageEncrypted.Value.ToString("0") + "% mã hóa") : "không đọc được %");
				if (TxtBitLockerProgress != null)
				{
					TxtBitLockerProgress.Text = "Đang giải mã ổ " + drive + ": " + text3 + " — KHÔNG tắt máy, giữ cắm sạc. (Cập nhật mỗi 15 giây)";
				}
			}
			else if (bitLockerStatus.IsEncrypted)
			{
				if (TxtBitLockerProgress != null)
				{
					TxtBitLockerProgress.Text = "Ổ " + drive + " vẫn đang mã hóa (chưa bắt đầu giải mã hoặc đã mã hóa lại). Bấm “Kiểm tra lại” trạng thái BitLocker ở trên.";
				}
			}
			else if (TxtBitLockerProgress != null)
			{
				TxtBitLockerProgress.Text = "Không đọc được trạng thái giải mã ổ " + drive + " (manage-bde không trả trạng thái rõ) — sẽ thử lại sau 15 giây.";
			}
		}
		catch (Exception ex)
		{
			if (TxtBitLockerProgress != null)
			{
				TxtBitLockerProgress.Text = "Lỗi đọc tiến độ giải mã: " + ex.Message;
			}
		}
	}

	private void BitLockerStopTracking_Click(object sender, RoutedEventArgs e)
	{
		StopBitLockerPolling(collapseProgress: false);
		if (TxtBitLockerProgress != null)
		{
			TxtBitLockerProgress.Text = "Đã dừng theo dõi hiển thị. Lưu ý: quá trình mã hóa / giải mã (nếu đang chạy) vẫn tiếp tục trong nền — nút này chỉ dừng việc hiển thị tiến độ.";
		}
		AppendRepairLog("Đã dừng theo dõi hiển thị tiến độ BitLocker (quá trình giải mã — nếu đang chạy — vẫn tiếp tục trong nền).");
	}

	private void StopBitLockerPolling(bool collapseProgress = true)
	{
		try
		{
			if (_bitlockerTimer != null)
			{
				_bitlockerTimer.Stop();
				_bitlockerTimer = null;
			}
		}
		catch
		{
		}
		_bitlockerPollDrive = null;
		_bitlockerPolling = false;
		if (BtnBitLockerStopTracking != null)
		{
			BtnBitLockerStopTracking.Visibility = Visibility.Collapsed;
		}
		if (collapseProgress && TxtBitLockerProgress != null)
		{
			TxtBitLockerProgress.Visibility = Visibility.Collapsed;
		}
	}

	private async void DriverBackup_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			SetDriverBackupStatus("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (_driverBackupBusy)
			{
				return;
			}
			_driverBackupBusy = true;
			try
			{
				SetDriverBackupStatus("Đang đọc danh sách driver đã cài...");
				List<DriverStoreService.DriverEntry> drivers = await Task.Run((Func<List<DriverStoreService.DriverEntry>>)DriverStoreService.EnumThirdPartyDrivers);
				if (drivers.Count == 0)
				{
					SetDriverBackupStatus("Không đọc được driver bên thứ 3 nào (pnputil).");
					return;
				}
				HashSet<int> latest = DriverStoreService.LatestPerDriver(drivers);
				CheckListDialog checkListDialog = new CheckListDialog(this, "Chọn driver để sao lưu", "Tick các driver muốn sao lưu (chỉ gồm driver bên thứ 3: card màn hình, mạng, âm thanh… — không gồm driver gốc của Windows).", drivers.Select((DriverStoreService.DriverEntry driverEntry) => (Display: driverEntry.Display, Sub: driverEntry.Sub)).ToList(), "Sao lưu đã chọn", preCheckAll: false, new List<(string, Func<int, bool>)>
				{
					(L("Bản mới nhất", "Latest versions"), (int item) => latest.Contains(item)),
					(L("Màn hình", "Display"), Group("display")),
					(L("Mạng", "Network"), Group("network")),
					(L("Âm thanh", "Audio"), Group("audio")),
					("Bluetooth", Group("bluetooth")),
					(L("Lưu trữ & USB", "Storage & USB"), Group("storage")),
					(L("Hệ thống", "System"), Group("system"))
				}, new List<(string, bool, string)>
				{
					(L("Thư mục theo ngày", "Dated folder"), true, L("Mỗi lần sao lưu vào một thư mục riêng, không lẫn với lần trước", "Each backup goes to its own folder, separate from earlier ones")),
					(L("Chia theo loại", "Group by type"), false, L("Tạo thư mục con theo loại thiết bị", "Create subfolders by device type")),
					(L("Chia theo hãng", "Group by vendor"), false, L("Tạo thư mục con theo hãng driver", "Create subfolders by driver vendor"))
				});
				if (checkListDialog.ShowDialog() != true)
				{
					SetDriverBackupStatus("Đã hủy.");
					return;
				}
				string folder;
				using (FolderBrowserDialog folderBrowserDialog = new FolderBrowserDialog
				{
					Description = L("Chọn thư mục lưu bản sao lưu driver", "Choose a folder to save the driver backup"),
					ShowNewFolderButton = true
				})
				{
					if (folderBrowserDialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
					{
						return;
					}
					folder = folderBrowserDialog.SelectedPath;
				}
				if (string.IsNullOrWhiteSpace(folder))
				{
					return;
				}
				List<DriverStoreService.DriverEntry> picked = checkListDialog.SelectedIndices.Select((int index) => drivers[index]).ToList();
				List<bool> opts = checkListDialog.OptionValues;
				DateTime startedAt = DateTime.Now;
				string opTitle = L("Sao lưu driver", "Driver Backup");
				ActivityBegin(this, opTitle);
				int okc = 0;
				int failc = 0;
				StringBuilder log = new StringBuilder();
				string outRoot = folder;
				try
				{
					for (int i = 0; i < picked.Count; i++)
					{
						DriverStoreService.DriverEntry d = picked[i];
						int num = (int)Math.Round((double)i * 100.0 / (double)picked.Count);
						SetDriverBackupStatus($"Đang sao lưu {i + 1}/{picked.Count} ({num}%): {d.Display}  [{d.Oem}]…");
						ActivityProgress(this, num, $"{i + 1}/{picked.Count} · {d.Display}");
						string text = DriverStoreService.BackupTargetFolder(folder, d, opts[0], opts[1], opts[2], startedAt);
						if (i == 0 && opts[0])
						{
							outRoot = DriverStoreService.BackupTargetFolder(folder, d, byDate: true, byClass: false, byProvider: false, startedAt);
						}
						Directory.CreateDirectory(text);
						Tuple<int, string, string> tuple = await RunHiddenCmdAsync($"pnputil /export-driver {d.Oem} \"{text}\"", 120000);
						if (tuple.Item1 == 0)
						{
							okc++;
							log.AppendLine("✓ " + d.Display + " (" + d.Oem + ")");
						}
						else
						{
							failc++;
							log.AppendLine("✗ " + d.Display + " (" + d.Oem + ") — mã " + tuple.Item1);
						}
					}
				}
				finally
				{
					ActivityEnd(this, failc == 0, opTitle);
				}
				SetDriverBackupStatus($"✓ Sao lưu xong (100%): {okc} driver vào “{outRoot}”" + ((failc > 0) ? $" · {failc} lỗi" : "") + ".\n" + log.ToString().TrimEnd());
				Func<int, bool> Group(string g)
				{
					return (int index) => DriverStoreService.QuickGroup(drivers[index].Class) == g;
				}
			}
			catch (Exception ex)
			{
				SetDriverBackupStatus("Lỗi sao lưu driver: " + ex.Message);
			}
			finally
			{
				_driverBackupBusy = false;
			}
		}
	}

	private async void DriverRestore_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			SetDriverBackupStatus("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (_driverBackupBusy)
			{
				return;
			}
			_driverBackupBusy = true;
			try
			{
				if (!ShowFluentConfirm(this, "Khôi phục driver từ thư mục sao lưu?", "Cài driver — có thể làm hệ thống không ổn định nếu driver không khớp", "CA05 sẽ cài toàn bộ driver trong thư mục bạn chọn (pnputil /add-driver /subdirs /install).\n\n• Chỉ khôi phục từ bản sao lưu của CHÍNH MÁY NÀY (đã sao lưu bằng nút “Sao lưu driver”).\n• Driver không khớp máy có thể làm thiết bị lỗi / màn hình xanh — hãy tạo điểm khôi phục trước (nút “Tạo điểm khôi phục ngay” ở dưới).", "Tôi hiểu — Khôi phục driver", isDanger: true))
				{
					return;
				}
				string folder = null;
				using (FolderBrowserDialog folderBrowserDialog = new FolderBrowserDialog
				{
					Description = L("Chọn thư mục chứa bản sao lưu driver (có file .inf)", "Choose the folder with the driver backup (.inf files)"),
					ShowNewFolderButton = false
				})
				{
					if (folderBrowserDialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
					{
						return;
					}
					folder = folderBrowserDialog.SelectedPath;
				}
				if (string.IsNullOrWhiteSpace(folder))
				{
					return;
				}
				SetDriverBackupStatus("Đang đọc các file .inf trong thư mục sao lưu...");
				List<string> infs = await Task.Run(() => (!Directory.Exists(folder)) ? new List<string>() : Directory.GetFiles(folder, "*.inf", System.IO.SearchOption.AllDirectories).ToList());
				if (infs.Count == 0)
				{
					SetDriverBackupStatus("Không tìm thấy file .inf nào trong thư mục đã chọn.");
					return;
				}
				List<(string, string)> items = infs.Select((string p) => (Path.GetFileName(Path.GetDirectoryName(p)) ?? Path.GetFileName(p), Path.GetFileName(p) + "  ·  " + p)).ToList();
				CheckListDialog checkListDialog = new CheckListDialog(this, "Chọn driver để khôi phục", "Tick các driver (.inf) muốn cài lại từ bản sao lưu.", items, "Khôi phục đã chọn", preCheckAll: false, null, new List<(string, bool, string)> { (L("Cài ngay vào thiết bị", "Install on devices now"), true, L("Bỏ tích: chỉ nạp vào kho driver, Windows tự dùng khi cần", "Untick: only add to the driver store, Windows uses it when needed")) });
				if (checkListDialog.ShowDialog() != true)
				{
					SetDriverBackupStatus("Đã hủy.");
					return;
				}
				List<string> chosen = checkListDialog.SelectedIndices.Select((int index) => infs[index]).ToList();
				bool installNow = checkListDialog.OptionValues[0];
				string opTitle = L("Khôi phục driver", "Driver Restore");
				ActivityBegin(this, opTitle);
				int okc = 0;
				int failc = 0;
				StringBuilder log = new StringBuilder();
				try
				{
					for (int i = 0; i < chosen.Count; i++)
					{
						int num = (int)Math.Round((double)i * 100.0 / (double)chosen.Count);
						SetDriverBackupStatus($"Đang khôi phục {i + 1}/{chosen.Count} ({num}%): {Path.GetFileName(chosen[i])}…");
						ActivityProgress(this, num, $"{i + 1}/{chosen.Count} · {Path.GetFileName(chosen[i])}");
						Tuple<int, string, string> tuple = await RunHiddenCmdAsync("pnputil /add-driver \"" + chosen[i] + "\"" + (installNow ? " /install" : ""), 180000);
						bool flag = tuple.Item1 == 0 || tuple.Item1 == 3010 || tuple.Item1 == 259;
						if (flag)
						{
							okc++;
						}
						else
						{
							failc++;
						}
						log.AppendLine((flag ? "✓ " : "✗ ") + Path.GetFileName(chosen[i]) + (flag ? "" : (" — mã " + tuple.Item1)));
					}
				}
				finally
				{
					ActivityEnd(this, failc == 0, opTitle);
				}
				SetDriverBackupStatus($"✓ Khôi phục xong (100%): {okc} driver" + ((failc > 0) ? $" · {failc} lỗi" : "") + ". Khởi động lại máy để driver mới có hiệu lực.\n" + log.ToString().TrimEnd());
			}
			catch (Exception ex)
			{
				SetDriverBackupStatus("Lỗi khôi phục driver: " + ex.Message);
			}
			finally
			{
				_driverBackupBusy = false;
			}
		}
	}

	private async void CreateRestorePoint_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			SetRestorePointStatus("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else if (!_restorePointBusy)
		{
			_restorePointBusy = true;
			try
			{
				await CreateRestorePointCoreAsync();
			}
			finally
			{
				_restorePointBusy = false;
			}
		}
	}

	private async Task CreateRestorePointCoreAsync()
	{
		try
		{
			string text = "CA05 - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm");
			SetRestorePointStatus("Đang tạo điểm khôi phục “" + text + "”...");
			(bool, string, bool) tuple = await TryCheckpointAsync(text);
			if (!tuple.Item1 && BtnOpenSystemProtection != null)
			{
				BtnOpenSystemProtection.Visibility = Visibility.Visible;
			}
			SetRestorePointStatus(tuple.Item2);
		}
		catch (Exception ex)
		{
			SetRestorePointStatus("Lỗi tạo điểm khôi phục: " + ex.Message);
		}
	}

	private async Task<(bool ok, string display, bool disabled)> TryCheckpointAsync(string desc)
	{
		string text = "Checkpoint-Computer -Description '" + desc + "' -RestorePointType 'MODIFY_SETTINGS'";
		Tuple<int, string, string> res = await RunHiddenCmdAsync("powershell -NoProfile -NonInteractive -Command \"" + text + "\"", 180000);
		string text2 = (res.Item2 + "\n" + res.Item3).Trim();
		if (res.Item1 != 0)
		{
			RepairParsers.RestorePointError restorePointError = RepairParsers.ClassifyRestorePointError(text2, RestorePolicyDisabled());
			string item = L($"✗ Không tạo được điểm khôi phục (mã {res.Item1}): ", $"✗ Could not create a restore point (code {res.Item1}): ") + RestorePointAdvice(restorePointError) + "\n\n" + TailText(text2, 800);
			return (ok: false, display: item, disabled: restorePointError == RepairParsers.RestorePointError.Disabled);
		}
		Tuple<int, string, string> tuple = await RunHiddenCmdAsync("powershell -NoProfile -NonInteractive -Command \"Get-ComputerRestorePoint | Sort-Object CreationTime -Descending | Select-Object -First 1 | Format-List Description, CreationTime, RestorePointType\"", 60000);
		string text3 = (tuple.Item2 + "\n" + tuple.Item3).Trim();
		if (text3.IndexOf(desc, StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return (ok: true, display: "✓ Đã tạo điểm khôi phục “" + desc + "”.\n" + TailText(text3, 500), disabled: false);
		}
		if (RepairParsers.ClassifyRestorePointError(res.Item2 + "\n" + res.Item3, policyDisabled: false) == RepairParsers.RestorePointError.Throttled)
		{
			return (ok: false, display: L("✗ Chưa tạo điểm mới: ", "✗ No new restore point: ") + RestorePointAdvice(RepairParsers.RestorePointError.Throttled), disabled: false);
		}
		return (ok: false, display: "✗ Lệnh tạo điểm khôi phục chạy xong (mã 0) nhưng KHÔNG xác nhận được điểm mới trong Get-ComputerRestorePoint — coi như CHƯA tạo được:\n" + TailText(text3, 500), disabled: false);
	}

	private static bool RestorePolicyDisabled()
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey("SOFTWARE\\Policies\\Microsoft\\Windows NT\\SystemRestore");
			return registryKey != null && ((registryKey.GetValue("DisableSR") is int num && num == 1) || (registryKey.GetValue("DisableConfig") is int num2 && num2 == 1));
		}
		catch
		{
			return false;
		}
	}

	private static string RestorePointAdvice(RepairParsers.RestorePointError k)
	{
		return k switch
		{
			RepairParsers.RestorePointError.InsufficientStorage => L("vùng lưu bản sao (shadow storage) không đủ dung lượng. Mở System Protection → chọn ổ hệ thống → Configure → tăng Max Usage, hoặc giải phóng dung lượng ổ, rồi thử lại.", "not enough shadow copy storage. Open System Protection → select the system drive → Configure → raise Max Usage, or free up disk space, then try again."), 
			RepairParsers.RestorePointError.Disabled => L("System Protection đang tắt cho ổ hệ thống. Mở System Protection → chọn ổ hệ thống → Configure → Turn on system protection.", "System Protection is off for the system drive. Open System Protection → select the system drive → Configure → Turn on system protection."), 
			RepairParsers.RestorePointError.PolicyBlocked => L("System Restore bị chính sách của tổ chức (Group Policy) tắt — CA05 không thay đổi chính sách này. Liên hệ quản trị viên.", "System Restore is turned off by an organization policy (Group Policy) — CA05 does not change it. Contact your administrator."), 
			RepairParsers.RestorePointError.Throttled => L("Windows chỉ cho tạo 1 điểm khôi phục mỗi 24 giờ và hôm nay đã có điểm. Có thể dùng điểm đó hoặc thử lại sau.", "Windows allows one restore point every 24 hours and one already exists today. Use that point or try again later."), 
			RepairParsers.RestorePointError.ServiceUnavailable => L("dịch vụ Volume Shadow Copy không khởi động được (có thể đang bị tắt). Kiểm tra trong services.msc.", "the Volume Shadow Copy service could not start (it may be disabled). Check it in services.msc."), 
			_ => L("xem chi tiết lỗi bên dưới.", "see the error details below."), 
		};
	}

	private void OpenSystemProtection_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			Process.Start(new ProcessStartInfo("SystemPropertiesProtection.exe")
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Không mở được System Protection", "Cài đặt hệ thống", "Không mở được SystemPropertiesProtection.exe: " + ex.Message);
		}
	}

	private async void OpenRestore_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			SetRestorePointStatus("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (_restorePointBusy)
			{
				return;
			}
			_restorePointBusy = true;
			try
			{
				SetRestorePointStatus("Đang đọc danh sách điểm khôi phục đã có...");
				Tuple<int, string, string> tuple = await RunHiddenCmdAsync("powershell -NoProfile -NonInteractive -Command \"Get-ComputerRestorePoint | Sort-Object CreationTime -Descending | Select-Object SequenceNumber, Description, CreationTime | Format-Table -AutoSize | Out-String -Width 120\"", 60000);
				string text = (tuple.Item2 + "\n" + tuple.Item3).Trim();
				if (tuple.Item1 != 0 || text.IndexOf("SequenceNumber", StringComparison.OrdinalIgnoreCase) < 0 || text.Length <= 40)
				{
					if (ShowFluentConfirm(this, "Chưa có điểm khôi phục nào", "Khôi phục hệ thống", "Máy chưa có điểm khôi phục nào (hoặc System Restore đang tắt). Bạn có muốn TẠO một điểm khôi phục ngay bây giờ không?", "Tạo điểm ngay"))
					{
						await CreateRestorePointCoreAsync();
					}
					else
					{
						SetRestorePointStatus("Chưa có điểm khôi phục để đưa máy về.");
					}
					return;
				}
				string text2 = TailText(text, 1200);
				if (ShowFluentConfirm(this, "Khôi phục hệ thống về điểm trước?", "System Restore", "Các điểm khôi phục đang có trên máy:\n\n" + text2 + "\n\n⚠ Khi khôi phục, Windows sẽ KHỞI ĐỘNG LẠI và đưa hệ thống (chương trình, driver, registry) về trạng thái tại điểm đã chọn. Dữ liệu cá nhân (tài liệu, ảnh…) KHÔNG bị ảnh hưởng.\n\nCA05 sẽ mở trình System Restore chính thức của Windows để bạn chọn điểm và xác nhận.", "Mở trình khôi phục", isDanger: true))
				{
					try
					{
						Process.Start(new ProcessStartInfo("rstrui.exe")
						{
							UseShellExecute = true
						});
						SetRestorePointStatus("Đã mở trình System Restore của Windows — chọn điểm rồi làm theo hướng dẫn trên màn hình.");
						return;
					}
					catch (Exception ex)
					{
						ShowFluentAlert(this, "Khôi phục hệ thống", "Không mở được", "Không mở được rstrui.exe: " + ex.Message);
						return;
					}
				}
				SetRestorePointStatus("Đã hủy khôi phục.");
			}
			catch (Exception ex2)
			{
				SetRestorePointStatus("Lỗi đọc điểm khôi phục: " + ex2.Message);
			}
			finally
			{
				_restorePointBusy = false;
			}
		}
	}

	private void Footer_RequestNavigate(object sender, RequestNavigateEventArgs e)
	{
		try
		{
			Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			Diag.Silent("ToolsFooter.Nav", ex);
		}
		e.Handled = true;
	}

	private void DriverHelp_Click(object sender, RoutedEventArgs e)
	{
		ShowFluentAlert(this, "Sao lưu / Khôi phục Driver", "Driver là gì & cách dùng", "Driver là phần mềm giúp Windows điều khiển phần cứng (card màn hình, wifi, âm thanh, touchpad…).\n\nKHI NÀO SAO LƯU: trước khi cài lại Windows cho máy sắp bán — lưu toàn bộ driver hiện tại ra một thư mục (ví dụ ổ D hoặc USB).\n\nKHI NÀO KHÔI PHỤC: sau khi cài lại Windows mà thiếu driver (không có wifi, màn hình sai độ phân giải…) → trỏ vào thư mục đã sao lưu để cài lại hàng loạt.\n\nCÁCH DÙNG:\n1. Bấm “Sao lưu driver…” → chọn thư mục lưu → đợi chạy xong.\n2. (Sau khi cài Windows) bấm “Khôi phục driver…” → chọn đúng thư mục đã sao lưu.\n\nCần chạy CA05 bằng quyền Administrator. Bản sao lưu dùng tốt nhất cho CÙNG model máy.", isWarning: false);
	}

	private void RestoreHelp_Click(object sender, RoutedEventArgs e)
	{
		ShowFluentAlert(this, "Điểm khôi phục hệ thống", "Là gì & cách dùng", "Điểm khôi phục (System Restore Point) là một “ảnh chụp” trạng thái hệ thống (chương trình, driver, registry) tại một thời điểm. Khi máy lỗi sau khi cài / cập nhật gì đó, bạn có thể đưa máy VỀ điểm đó mà KHÔNG mất tài liệu cá nhân.\n\nCÁCH DÙNG:\n• “Tạo điểm khôi phục ngay”: nên tạo TRƯỚC khi cài driver / phần mềm lạ hoặc chỉnh sửa hệ thống.\n• “Khôi phục về điểm trước…”: xem các điểm đã có và đưa máy về một điểm (Windows sẽ khởi động lại để thực hiện).\n\nLƯU Ý: khôi phục chỉ hoàn tác thay đổi hệ thống, KHÔNG xoá tài liệu / ảnh của bạn. Cần quyền Administrator và System Protection đang bật (CA05 sẽ tự bật giúp nếu đang tắt).", isWarning: false);
	}

	private async void CleanupWindowsUpdate_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			SetCleanupStatus("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (_cleanupBusy)
			{
				return;
			}
			_cleanupBusy = true;
			if (BtnCleanupWindowsUpdate != null)
			{
				BtnCleanupWindowsUpdate.IsEnabled = false;
			}
			try
			{
				if (!ShowFluentConfirm(this, "Dọn file cập nhật cũ?", "DISM Component Cleanup", "Chạy DISM /Online /Cleanup-Image /StartComponentCleanup để dọn các file cập nhật Windows cũ không còn cần.\n\n• Có thể mất vài phút.\n• Không xóa Windows.old — nếu có Windows.old, dùng nút “Mở Disk Cleanup” và chọn “Previous Windows installation(s)”.\n• An toàn: chỉ xóa thành phần superseded (đã bị thay thế).", "Dọn ngay"))
				{
					return;
				}
				string sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
				long before = GetFreeBytes(sysRoot);
				SetCleanupStatus("Đang chạy DISM StartComponentCleanup — có thể mất vài phút...");
				Tuple<int, string, string> tuple = await RunHiddenCmdAsync("DISM.exe /Online /Cleanup-Image /StartComponentCleanup", 1800000);
				long freeBytes = GetFreeBytes(sysRoot);
				string s = (tuple.Item2 + "\n" + tuple.Item3).Trim();
				if (tuple.Item1 != 0)
				{
					SetCleanupStatus("✗ DISM thất bại (mã " + tuple.Item1 + "):\n" + TailText(s, 800));
					return;
				}
				string text;
				if (before >= 0 && freeBytes >= 0)
				{
					long num = freeBytes - before;
					text = ((num > 0) ? ("✓ Đã dọn xong — giải phóng " + FmtBytes(num) + " (trống trước: " + FmtBytes(before) + " → sau: " + FmtBytes(freeBytes) + ").") : ("✓ DISM chạy xong (mã 0) — không giải phóng thêm dung lượng (trống trước: " + FmtBytes(before) + " → sau: " + FmtBytes(freeBytes) + "). Có thể không còn file cập nhật cũ để dọn."));
				}
				else
				{
					text = "✓ DISM chạy xong (mã 0) — không đọc được dung lượng trống trước/sau để tính giải phóng.";
				}
				if (Directory.Exists(Path.Combine(sysRoot, "Windows.old")))
				{
					text += "\n\n⚠ Phát hiện thư mục Windows.old (Windows cũ) — DISM không xóa nó. Bấm “Mở Disk Cleanup” rồi chọn “Previous Windows installation(s)” để dọn.";
				}
				SetCleanupStatus(text + "\n" + TailText(s, 600));
			}
			catch (Exception ex)
			{
				SetCleanupStatus("Lỗi dọn file cập nhật cũ: " + ex.Message);
			}
			finally
			{
				_cleanupBusy = false;
				if (BtnCleanupWindowsUpdate != null)
				{
					BtnCleanupWindowsUpdate.IsEnabled = true;
				}
			}
		}
	}

	private void OpenDiskCleanup_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			Process.Start(new ProcessStartInfo("cleanmgr.exe")
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			ShowFluentAlert(this, "Không mở được Disk Cleanup", "Dọn dẹp hệ thống", "Không mở được cleanmgr.exe: " + ex.Message + "\n\nBạn có thể tự mở: Start → gõ “Disk Cleanup”.");
		}
	}

	private async Task LoadTpmStateAsync()
	{
		try
		{
			TpmStatus tpmStatus = await Task.Run(() =>
			{
				try
				{
					ManagementScope scope = new ManagementScope("\\\\.\\root\\CIMV2\\Security\\MicrosoftTpm");
					ObjectQuery query = new ObjectQuery("SELECT SpecVersion, ManufacturerVersion FROM Win32_Tpm");
					using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(scope, query))
					{
						using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
						using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection.GetEnumerator();
						if (managementObjectEnumerator.MoveNext())
						{
							ManagementObject managementObject = (ManagementObject)managementObjectEnumerator.Current;
							try
							{
								string specVersion = (managementObject["SpecVersion"] as string) ?? "";
								string manufacturerVersion = (managementObject["ManufacturerVersion"] as string) ?? "";
								bool? enabled = ReadTpmBool(managementObject, "IsEnabled");
								bool? activated = ReadTpmBool(managementObject, "IsActivated");
								bool? owned = ReadTpmBool(managementObject, "IsOwned");
								return TpmStatus.FromParts(present: true, specVersion, enabled, activated, owned, manufacturerVersion);
							}
							finally
							{
								managementObject.Dispose();
							}
						}
					}
					return TpmStatus.FromParts(present: false, "", null, null, null, "");
				}
				catch (Exception ex2)
				{
					return TpmStatus.FromUnavailable(ex2.Message);
				}
			});
			if (TxtRepairTpmStatus != null)
			{
				TxtRepairTpmStatus.Text = tpmStatus.Verdict + " — " + tpmStatus.Detail;
			}
		}
		catch (Exception ex)
		{
			if (TxtRepairTpmStatus != null)
			{
				TxtRepairTpmStatus.Text = "Không đọc được trạng thái TPM — " + ex.Message;
			}
		}
	}

	private bool? ReadTpmBool(ManagementObject mo, string method)
	{
		try
		{
			ManagementBaseObject managementBaseObject = mo.InvokeMethod(method, null, null);
			if (managementBaseObject == null)
			{
				return null;
			}
			if (((managementBaseObject["ReturnValue"] != null) ? Convert.ToUInt32(managementBaseObject["ReturnValue"]) : 999) != 0)
			{
				return null;
			}
			if (managementBaseObject[method] is bool value)
			{
				return value;
			}
			return null;
		}
		catch
		{
			return null;
		}
	}

	private async Task<bool?> ReadTpmReadyAsync()
	{
		return await Task.Run(() =>
		{
			try
			{
				using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(new ManagementScope("\\\\.\\root\\CIMV2\\Security\\MicrosoftTpm"), new ObjectQuery("SELECT * FROM Win32_Tpm")))
				{
					using ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get();
					using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectCollection.GetEnumerator();
					if (managementObjectEnumerator.MoveNext())
					{
						ManagementObject managementObject = (ManagementObject)managementObjectEnumerator.Current;
						try
						{
							return BitLockerTpmPrecheck.TpmReady(present: true, ReadTpmBool(managementObject, "IsEnabled"), ReadTpmBool(managementObject, "IsActivated"));
						}
						finally
						{
							managementObject.Dispose();
						}
					}
				}
				return BitLockerTpmPrecheck.TpmReady(present: false, null, null);
			}
			catch
			{
				return (bool?)null;
			}
		});
	}

	private async Task<BitLockerTpmPrecheck.WinReState> ReadWinReStateAsync()
	{
		Tuple<int, string, string> tuple = await RunHiddenCmdAsync("reagentc /info", 30000);
		return BitLockerTpmPrecheck.ParseReagentcStatus(tuple.Item2 + "\n" + tuple.Item3);
	}

	private static bool WinReImagePresent()
	{
		try
		{
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
			string[] array = new string[2] { "Sysnative", "System32" };
			foreach (string path in array)
			{
				if (File.Exists(Path.Combine(folderPath, path, "Recovery", "Winre.wim")))
				{
					return true;
				}
			}
		}
		catch
		{
		}
		return false;
	}

	private async void RefreshTpm_Click(object sender, RoutedEventArgs e)
	{
		using (ActivityScope())
		{
			await LoadTpmStateAsync();
		}
	}

	private async Task LoadDriverBlockPageAsync()
	{
		_ = 3;
		try
		{
			await LoadDriverBlockStateAsync();
			if (_installedDeviceList == null || _installedDeviceList.Count == 0)
			{
				_installedDeviceList = (await DriverBlockService.ScanInstalledDevicesAsync()) ?? new List<PnpDeviceItem>();
				ApplyDeviceFilter();
				await LoadDriverBlockStateAsync();
			}
			await RunDriverVerificationAsync(includeGpresult: false, includeRawLog: false);
		}
		catch (Exception ex)
		{
			Status("Lỗi tải trang Chặn Driver: " + ex.Message);
		}
	}

	private DriverBlockVerify.ExpectedState LoadDriverBlockExpectedState()
	{
		DriverBlockVerify.ExpectedState expectedState = new DriverBlockVerify.ExpectedState();
		try
		{
			string text = AppSettings.DriverBlockApplied ?? "";
			if (string.IsNullOrWhiteSpace(text))
			{
				return expectedState;
			}
			int num = text.IndexOf('|');
			if (num < 0)
			{
				return expectedState;
			}
			expectedState.HasAppliedRecord = true;
			expectedState.GlobalBlockOn = text.Substring(0, num) == "1";
			string text2 = text.Substring(num + 1);
			expectedState.BlockedHardwareIds = text2.Split(new char[1] { ';' }, StringSplitOptions.RemoveEmptyEntries).ToList();
		}
		catch
		{
		}
		return expectedState;
	}

	private void SaveDriverBlockAppliedRecord()
	{
		try
		{
			if (_driverSnapshot != null)
			{
				string text = string.Join(";", _driverSnapshot.BlockedHardwareIds?.Select((BlockedDriverEntry b) => b.HardwareId) ?? Enumerable.Empty<string>());
				AppSettings.DriverBlockApplied = (_driverSnapshot.GlobalExcludeWUDrivers ? "1|" : "0|") + text;
			}
		}
		catch
		{
		}
	}

	private List<BlockedDriverEntry> ResolveBlockedEntries(IEnumerable<string> ids)
	{
		List<BlockedDriverEntry> list = new List<BlockedDriverEntry>();
		foreach (string id in ids ?? Enumerable.Empty<string>())
		{
			if (string.IsNullOrWhiteSpace(id))
			{
				continue;
			}
			PnpDeviceItem pnpDeviceItem = _installedDeviceList?.FirstOrDefault((PnpDeviceItem d) => string.Equals(d.HardwareId, id, StringComparison.OrdinalIgnoreCase) || (d.AllHardwareIds != null && d.AllHardwareIds.Any((string h) => string.Equals(h, id, StringComparison.OrdinalIgnoreCase))));
			list.Add(new BlockedDriverEntry
			{
				HardwareId = id,
				DeviceName = ((pnpDeviceItem != null) ? pnpDeviceItem.Name : id),
				ClassDisplay = ((pnpDeviceItem != null) ? pnpDeviceItem.DeviceClassDisplay : "Thiết bị phần cứng")
			});
		}
		return list;
	}

	private async void BlockTwoLayers_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			Status("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (_driverBusy || !BeginDriverOp())
			{
				return;
			}
			try
			{
				if (_installedDeviceList == null || _installedDeviceList.Count == 0)
				{
					_installedDeviceList = (await DriverBlockService.ScanInstalledDevicesAsync()) ?? new List<PnpDeviceItem>();
					ApplyDeviceFilter();
				}
				List<string> list = (from d in _installedDeviceList
					where DriverBlockVerify.ShouldHardLockOnBlockAll(d.PnpClassRaw, d.HardwareId)
					select d.HardwareId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
				if (ShowFluentConfirm(this, L("Chặn driver 2 tầng (một chạm)?", "Block drivers on both layers (1-Click)?"), "Khóa cứng 2 tầng", "Một click áp CẢ 2 TẦNG:\n(a) TẦNG TẢI — Windows Update không tải driver mới (ExcludeWUDriversInQualityUpdate=1 + SearchOrderConfig=2 ở Policies + DontSearchWindowsUpdate=1).\n(b) TẦNG CÀI — cấm cài đè driver cho " + list.Count + " phần cứng gắn trong máy (card màn hình, âm thanh, Wi-Fi, touchpad...) (DenyDeviceIDs + Retroactive=0).\n\nThiết bị cắm rời (chuột, USB, tai nghe, máy in...) KHÔNG bị khóa — cắm sang cổng khác vẫn nhận bình thường.\n\nDenyDeviceIDs chặn việc CÀI ĐẶT driver vào thiết bị kể cả khi file exe đã chạy — nó KHÔNG chặn việc chạy file exe.", "Chặn 2 tầng", isDanger: true))
				{
					await Task.Run(() =>
					{
						DriverBlockService.SetTwoLayerBlock(block: true, _installedDeviceList);
					});
					await ReloadDriverStateAndSaveAsync();
					await RunDriverVerificationAsync();
					Status("Đã áp chặn 2 tầng — xem báo cáo xác minh chéo bên dưới.");
				}
			}
			catch (Exception ex)
			{
				ShowFluentAlert(this, "Lỗi khi chặn 2 tầng", "Quyền Administrator", ex.Message);
			}
			finally
			{
				EndDriverOp();
			}
		}
	}

	private async void UnblockTwoLayers_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			Status("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (_driverBusy || !BeginDriverOp())
			{
				return;
			}
			try
			{
				if (ShowFluentConfirm(this, L("Bỏ chặn toàn bộ (một chạm)?", "Unblock everything (1-Click)?"), "Gỡ sạch cả 2 tầng", "Một click gỡ CẢ 2 TẦNG:\n(a) TẦNG TẢI — xóa ExcludeWUDrivers / khôi phục SearchOrderConfig / DontSearchWindowsUpdate về mặc định.\n(b) TẦNG CÀI — xóa toàn bộ DenyDeviceIDs đã thêm, không để key mồ côi.\n\nSau đó CA05 chạy xác minh chéo để chắc chắn đã mở thật.", "Bỏ chặn toàn bộ", isDanger: true))
				{
					await Task.Run(() =>
					{
						DriverBlockService.SetTwoLayerBlock(block: false, null);
					});
					bool fresh = await LoadDriverBlockStateAsync();
					if (fresh)
					{
						SaveDriverBlockAppliedRecord();
					}
					bool wuHard = await Task.Run((Func<bool>)WindowsUpdateControlService.HasHardBackup);
					await RunDriverVerificationAsync();
					DriverBlockSnapshot driverBlockSnapshot = (fresh ? _driverSnapshot : null);
					List<string> list = new List<string>();
					if (driverBlockSnapshot != null && driverBlockSnapshot.TotalBlockedDevices > 0)
					{
						list.Add(L($"{driverBlockSnapshot.TotalBlockedDevices} mã Hardware ID do GPO / phần mềm khác đặt", $"{driverBlockSnapshot.TotalBlockedDevices} Hardware IDs set by GPO / other software"));
					}
					if (driverBlockSnapshot != null && driverBlockSnapshot.GlobalExcludeWUDrivers)
					{
						list.Add(wuHard ? L("ExcludeWUDrivers của chế độ Chặn cứng Windows Update (bỏ chặn WU để gỡ)", "ExcludeWUDrivers from Windows Update hard block (unblock Windows Update to remove it)") : L("ExcludeWUDrivers do GPO / phần mềm khác đặt", "ExcludeWUDrivers set by GPO / other software"));
					}
					if (driverBlockSnapshot == null)
					{
						Status(L("Đã gửi lệnh bỏ chặn — chưa đọc lại được trạng thái, xem báo cáo xác minh chéo bên dưới.", "Unblock sent — could not re-read the state, see the cross-check report below."));
					}
					else if (list.Count == 0)
					{
						Status("Đã bỏ chặn toàn bộ — xem báo cáo xác minh chéo bên dưới.");
					}
					else
					{
						Status(L("Đã bỏ phần chặn của CA05. Vẫn giữ: " + string.Join("; ", list) + ".", "Removed CA05's driver blocks. Kept: " + string.Join("; ", list) + "."));
					}
				}
			}
			catch (Exception ex)
			{
				ShowFluentAlert(this, "Lỗi khi bỏ chặn", "Quyền Administrator", ex.Message);
			}
			finally
			{
				EndDriverOp();
			}
		}
	}

	private async void ReapplyDriverBlock_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			Status("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (_driverBusy || !BeginDriverOp())
			{
				return;
			}
			try
			{
				DriverBlockVerify.ExpectedState expected = LoadDriverBlockExpectedState();
				if (!expected.HasAppliedRecord)
				{
					ShowFluentAlert(this, "Chưa có bản ghi lần áp nào", "Áp lại", L("Chưa có lần áp chặn nào được ghi lại — không biết phải khôi phục trạng thái nào.\n\nHãy bấm “CHẶN TẤT CẢ (MỘT CHẠM)” hoặc dùng công tắc chặn toàn bộ trước.", "No block has been recorded yet, so there is no state to restore.\n\nClick “BLOCK ALL (1-CLICK)” or use the block-all switch first."));
				}
				else
				{
					if (!ShowFluentConfirm(this, "Áp lại trạng thái lần áp gần nhất?", "Khôi phục lần áp gần nhất", "Khôi phục đúng trạng thái đã ghi: " + (expected.GlobalBlockOn ? "chặn toàn cục BẬT" : "chặn toàn cục TẮT") + " + " + expected.BlockedHardwareIds.Count + " mã Hardware ID bị chặn.", "Áp lại"))
					{
						return;
					}
					await Task.Run(() =>
					{
						DriverBlockService.SetGlobalDriverBlock(expected.GlobalBlockOn);
					});
					if (expected.BlockedHardwareIds.Count > 0)
					{
						List<BlockedDriverEntry> entries = ResolveBlockedEntries(expected.BlockedHardwareIds);
						await Task.Run(() =>
						{
							DriverBlockService.BlockMultipleHardwareIds(entries);
						});
					}
					await ReloadDriverStateAndSaveAsync();
					await RunDriverVerificationAsync();
					Status("Đã áp lại — xem báo cáo xác minh chéo bên dưới.");
				}
			}
			catch (Exception ex)
			{
				ShowFluentAlert(this, "Lỗi khi áp lại", "Quyền Administrator", ex.Message);
			}
			finally
			{
				EndDriverOp();
			}
		}
	}

	private string GetSelectedPrinterName()
	{
		try
		{
			object obj = LstPrinterQueues?.SelectedItem;
			if (obj != null && obj.GetType().GetProperty("Name")?.GetValue(obj) is string text && !string.IsNullOrWhiteSpace(text))
			{
				return text;
			}
			if (CmbPrinterQueue != null && CmbPrinterQueue.SelectedItem is string text2 && !string.IsNullOrWhiteSpace(text2))
			{
				return text2;
			}
			if (CmbPrinterQueue != null && CmbPrinterQueue.Items.Count > 0 && CmbPrinterQueue.Items[0] is string result)
			{
				return result;
			}
		}
		catch
		{
		}
		return null;
	}

	private async Task RefreshPrinterQueueCombo()
	{
		_ = 1;
		try
		{
			List<PrinterFixService.PrinterQueueInfo> list = await PrinterFixService.GetQueuesAsync();
			if (CmbPrinterQueue == null)
			{
				return;
			}
			string prev = GetSelectedPrinterName();
			CmbPrinterQueue.Items.Clear();
			foreach (PrinterFixService.PrinterQueueInfo item in list)
			{
				CmbPrinterQueue.Items.Add(item.Name);
			}
			string text = list.FirstOrDefault((PrinterFixService.PrinterQueueInfo q) => q.Name == prev)?.Name ?? list.FirstOrDefault((PrinterFixService.PrinterQueueInfo q) => q.IsDefault)?.Name ?? list.FirstOrDefault()?.Name;
			if (text != null)
			{
				CmbPrinterQueue.SelectedItem = text;
			}
			bool isEnabled = list.Count > 0;
			if (BtnPrinterFix != null)
			{
				BtnPrinterFix.IsEnabled = isEnabled;
			}
			if (BtnPrinterTestPage != null)
			{
				BtnPrinterTestPage.IsEnabled = isEnabled;
			}
			if (ChkPrinterAutoRediscover == null)
			{
				return;
			}
			bool? auto = null;
			try
			{
				auto = await Task.Run(() => PrinterFixService.GetAutoRediscoverEnabled());
			}
			catch
			{
			}
			_printerAutoRediscoverLoading = true;
			try
			{
				if (auto.HasValue)
				{
					ChkPrinterAutoRediscover.IsChecked = auto;
				}
			}
			finally
			{
				_printerAutoRediscoverLoading = false;
			}
		}
		catch (Exception ex)
		{
			AppendRepairLog("Lỗi liệt kê máy in: " + ex.Message);
		}
	}

	private void RenderPrinterDiscovery(PrinterDiscovery.DiscoveryResult disc)
	{
		if (TxtPrinterDiscovery == null || disc == null)
		{
			return;
		}
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine(disc.Summary);
		if (disc.Findings.Count > 0)
		{
			stringBuilder.AppendLine("— Phát hiện:");
			foreach (string finding in disc.Findings)
			{
				stringBuilder.AppendLine("• " + finding);
			}
		}
		if (disc.Recommendations.Count > 0)
		{
			stringBuilder.AppendLine("— Đề xuất:");
			foreach (string recommendation in disc.Recommendations)
			{
				stringBuilder.AppendLine("→ " + recommendation);
			}
		}
		TxtPrinterDiscovery.Text = stringBuilder.ToString().Trim();
	}

	private string RenderDiagnosis(PrinterFixService.PrinterDiagnosis diag)
	{
		StringBuilder stringBuilder = new StringBuilder();
		if (diag == null || diag.Queue == null)
		{
			stringBuilder.AppendLine("Không đọc được hàng đợi máy in nào.");
			return stringBuilder.ToString();
		}
		stringBuilder.AppendLine("=== Chẩn đoán (chỉ đọc): " + diag.Queue.Name + " ===");
		stringBuilder.AppendLine("Driver: " + diag.Queue.DriverName + " · Cổng: " + diag.Queue.PortName + " · Mặc định: " + (diag.Queue.IsDefault ? "Có" : "Không") + " · Job trong hàng đợi: " + diag.Queue.Jobs.Count);
		if (diag.Issues.Count == 0)
		{
			stringBuilder.AppendLine("✓ Không phát hiện lỗi nào (hàng đợi + spooler + cổng + driver đều ổn).");
		}
		else
		{
			foreach (PrinterFixCore.PrinterIssue issue in diag.Issues)
			{
				stringBuilder.AppendLine("• " + issue.Title + " — " + issue.Detail);
				if (!string.IsNullOrWhiteSpace(issue.ManualAction))
				{
					stringBuilder.AppendLine("  → Cần làm tay: " + issue.ManualAction);
				}
			}
		}
		return stringBuilder.ToString();
	}

	private async void PrinterFix_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
		}
		else
		{
			if (_printerBusy)
			{
				return;
			}
			_printerBusy = true;
			if (BtnPrinterFix != null)
			{
				BtnPrinterFix.IsEnabled = false;
			}
			try
			{
				string queueName = GetSelectedPrinterName();
				if (string.IsNullOrWhiteSpace(queueName))
				{
					SetPrinterReport("Chưa chọn máy in (danh sách trống — chưa có máy in nào trên máy).");
					return;
				}
				PrinterFixService.PrinterDiagnosis diag = await PrinterFixService.DiagnoseAsync(queueName, _printerSpoolerRestartFailures);
				StringBuilder report = new StringBuilder();
				report.AppendLine("=== QUÉT & SỬA MÁY IN: " + queueName + " ===");
				if (diag.Queue == null)
				{
					report.Append("Không đọc được hàng đợi máy in.");
					SetPrinterReport(report.ToString());
					return;
				}
				foreach (PrinterFixCore.PrinterIssue issue in diag.Issues)
				{
					report.AppendLine("• " + (issue.Fixable ? "" : "[CẦN LÀM TAY] ") + issue.Title + " — " + issue.Detail);
				}
				if (diag.Issues.Count == 0)
				{
					report.AppendLine("✓ Không phát hiện lỗi nào (hàng đợi + spooler + cổng + driver đều ổn).");
					SetPrinterReport(report.ToString());
					return;
				}
				if (PrinterFixCore.HasPrimaryHardwareFault(diag.Issues))
				{
					report.AppendLine("\n⛔ Có lỗi phần cứng/cần làm tay — CA05 KHÔNG tự sửa, KHÔNG xóa hàng đợi.");
					foreach (PrinterFixCore.PrinterIssue item in diag.Issues.Where((PrinterFixCore.PrinterIssue i) => i.IsHardwareFault))
					{
						report.AppendLine("→ " + item.Title + ": " + item.ManualAction);
					}
					report.AppendLine("\nSau khi làm tay xong, bấm “Kiểm tra lại”.");
					SetPrinterReport(report.ToString());
					return;
				}
				List<string> fixedList = new List<string>();
				List<string> notFixed = new List<string>();
				List<string> manualList = new List<string>();
				if (diag.Issues.Any((PrinterFixCore.PrinterIssue i) => i.Kind == PrinterFixCore.IssueKind.QueuePaused))
				{
					Tuple<bool, string> tuple = await PrinterFixService.ResumeQueueAsync(queueName);
					(tuple.Item1 ? fixedList : notFixed).Add("Bỏ tạm dừng hàng đợi: " + tuple.Item2);
				}
				if (diag.Issues.Any((PrinterFixCore.PrinterIssue i) => i.Kind == PrinterFixCore.IssueKind.WorkOffline))
				{
					Tuple<bool, string> tuple2 = await Task.Run(() => PrinterFixService.TrySetWorkOnline(queueName));
					if (tuple2.Item1)
					{
						fixedList.Add("WorkOffline: " + tuple2.Item2);
					}
					else
					{
						Tuple<bool, string> rs = await PrinterFixService.RestartSpoolerAsync();
						Tuple<bool, string> tuple3 = await Task.Run(() => PrinterFixService.TrySetWorkOnline(queueName));
						(tuple3.Item1 ? fixedList : notFixed).Add("WorkOffline: " + tuple3.Item2 + " · Spooler: " + rs.Item2);
					}
				}
				if (diag.Issues.Any((PrinterFixCore.PrinterIssue i) => i.Kind == PrinterFixCore.IssueKind.SpoolerStopped || i.Kind == PrinterFixCore.IssueKind.SpoolerDisabled))
				{
					Tuple<bool, string> rs = await PrinterFixService.SetSpoolerAutomaticAsync();
					Tuple<bool, string> tuple4 = await PrinterFixService.StartSpoolerAsync();
					if (tuple4.Item1)
					{
						fixedList.Add("Spooler: " + rs.Item2 + " " + tuple4.Item2);
					}
					else
					{
						notFixed.Add("Spooler: " + tuple4.Item2);
						_printerSpoolerRestartFailures++;
					}
				}
				if (diag.Issues.Any((PrinterFixCore.PrinterIssue i) => i.Kind == PrinterFixCore.IssueKind.SnmpFalseOffline))
				{
					Tuple<bool, string> tuple5 = await PrinterFixService.SetSnmpOffAsync(diag.Port?.Name ?? diag.Queue.PortName);
					(tuple5.Item1 ? fixedList : notFixed).Add("Tắt SNMP trên cổng (false-offline): " + tuple5.Item2);
				}
				if (diag.Issues.Any((PrinterFixCore.PrinterIssue i) => i.Kind == PrinterFixCore.IssueKind.StuckJobs))
				{
					List<PrinterFixService.PrinterJobInfo> stuckJobs = diag.Queue.Jobs.Where((PrinterFixService.PrinterJobInfo j) => PrinterFixCore.IsStuckJob(j.StatusFlags, j.AgeMinutes)).ToList();
					string text = ((stuckJobs.Count == 0) ? "" : ("\nTài liệu sẽ MẤT: " + string.Join(", ", stuckJobs.Select((PrinterFixService.PrinterJobInfo j) => (!string.IsNullOrWhiteSpace(j.DocumentName)) ? j.DocumentName : ("job #" + j.Id)).Take(10))));
					if (ShowFluentConfirm(this, "Xóa hàng đợi kẹt?", "Hàng đợi kẹt — " + stuckJobs.Count + " job", "Xóa hàng đợi sẽ MẤT vĩnh viễn các tài liệu sau (không khôi phục được):" + text + "\n\nChỉ bấm đồng ý nếu bạn chắc chắn không cần các tài liệu này.", "Đồng ý xóa hàng đợi", isDanger: true))
					{
						foreach (PrinterFixService.PrinterJobInfo item2 in stuckJobs)
						{
							await PrinterFixService.CancelJobAsync(queueName, item2.Id);
						}
						PrinterFixService.PrinterQueueInfo queue = (await PrinterFixService.DiagnoseAsync(queueName, _printerSpoolerRestartFailures)).Queue;
						if (((queue != null && Enumerable.Count(queue.Jobs, (PrinterFixService.PrinterJobInfo j) => PrinterFixCore.IsStuckJob(j.StatusFlags, j.AgeMinutes)) != 0) ? 1 : 0) > (false ? 1 : 0))
						{
							fixedList.Add("Xóa hàng đợi kẹt: đã hủy từng job + Purge toàn bộ (" + (await PrinterFixService.PurgeQueueAsync(queueName)).Item2 + ")");
						}
						else
						{
							fixedList.Add("Đã xóa " + stuckJobs.Count + " job kẹt (hủy từng job).");
						}
					}
					else
					{
						notFixed.Add("Hàng đợi kẹt: bạn chưa đồng ý xóa (giữ nguyên job).");
					}
				}
				foreach (PrinterFixCore.PrinterIssue item3 in diag.Issues.Where((PrinterFixCore.PrinterIssue i) => !i.Fixable))
				{
					manualList.Add(item3.Title + ": " + item3.ManualAction);
				}
				report.AppendLine("\n--- ĐÃ SỬA ---");
				report.AppendLine((fixedList.Count == 0) ? "(không có)" : string.Join("\n", fixedList.Select((string f) => "✓ " + f)));
				report.AppendLine("\n--- CHƯA SỬA ĐƯỢC ---");
				report.AppendLine((notFixed.Count == 0) ? "(không có)" : string.Join("\n", notFixed.Select((string f) => "✗ " + f)));
				report.AppendLine("\n--- CẦN LÀM TAY ---");
				report.AppendLine((manualList.Count == 0) ? "(không có)" : string.Join("\n", manualList.Select((string f) => "→ " + f)));
				report.AppendLine("\nBấm “In trang test tùy chỉnh” để xác minh (chỉ in khi máy in đã sẵn sàng). KHÔNG bao giờ ghi “Đã sửa” khi chỉ mới xóa hàng đợi — xem mục “Đã sửa” ở trên.");
				SetPrinterReport(report.ToString());
			}
			catch (Exception ex)
			{
				AppendRepairLog("Lỗi Quét & Sửa máy in: " + ex.Message);
			}
			finally
			{
				_printerBusy = false;
				if (BtnPrinterFix != null)
				{
					BtnPrinterFix.IsEnabled = true;
				}
			}
		}
	}

	private async void PrinterRecheck_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			string selectedPrinterName = GetSelectedPrinterName();
			if (string.IsNullOrWhiteSpace(selectedPrinterName))
			{
				SetPrinterReport("Chưa chọn máy in (danh sách trống).");
				return;
			}
			using (ActivityScope())
			{
				PrinterFixService.PrinterDiagnosis printerDiagnosis = await PrinterFixService.DiagnoseAsync(selectedPrinterName, _printerSpoolerRestartFailures);
				SetPrinterReport(RenderDiagnosis(printerDiagnosis));
				if (printerDiagnosis.Discovery != null)
				{
					RenderPrinterDiscovery(printerDiagnosis.Discovery);
				}
			}
		}
		catch (Exception ex)
		{
			AppendRepairLog("Lỗi kiểm tra lại máy in: " + ex.Message);
		}
	}

	private async void PrinterTestPage_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			string selectedPrinterName = GetSelectedPrinterName();
			if (string.IsNullOrWhiteSpace(selectedPrinterName))
			{
				SetPrinterReport("Chưa chọn máy in để in trang test.");
				return;
			}
			DrawingVisual visual = BuildPrinterTestPageVisual(selectedPrinterName);
			System.Windows.Controls.PrintDialog printDialog = new System.Windows.Controls.PrintDialog();
			printDialog.PrintQueue = new PrintQueue(new LocalPrintServer(), selectedPrinterName);
			printDialog.PrintVisual(visual, "CA05 - Trang test in");
			_printerChecklistReported = false;
			ResetPrinterChecklistToggles();
			SetPrinterReport("Đã gửi trang test tùy chỉnh tới “" + selectedPrinterName + "” — đối chiếu bản in thật với checklist bên dưới (Màu đều / Không sọc / Chữ không nhòe / Lề không lệch).");
		}
		catch (Exception ex)
		{
			SetPrinterReport("Lỗi in trang test: " + ex.Message + "\n\nNếu máy in chưa sẵn sàng (kẹt giấy/hết mực/offline), xử lý lỗi trước rồi in lại.");
		}
	}

	private void ResetPrinterChecklistToggles()
	{
		try
		{
			_printerChecklistResetting = true;
			ToggleButton[] array = new ToggleButton[8] { ChkColorPass, ChkColorFail, ChkStripesPass, ChkStripesFail, ChkTextPass, ChkTextFail, ChkMarginPass, ChkMarginFail };
			foreach (ToggleButton toggleButton in array)
			{
				if (toggleButton != null)
				{
					toggleButton.IsChecked = false;
				}
			}
		}
		catch
		{
		}
		finally
		{
			_printerChecklistResetting = false;
		}
		if (TxtPrinterChecklistResult != null)
		{
			TxtPrinterChecklistResult.Visibility = Visibility.Collapsed;
		}
	}

	private void PrinterChecklist_Toggled(object sender, RoutedEventArgs e)
	{
		if (_printerChecklistResetting)
		{
			return;
		}
		if (sender is ToggleButton { IsChecked: var isChecked } toggleButton && isChecked == true)
		{
			ToggleButton toggleButton2 = null;
			if (toggleButton == ChkColorPass)
			{
				toggleButton2 = ChkColorFail;
			}
			else if (toggleButton == ChkColorFail)
			{
				toggleButton2 = ChkColorPass;
			}
			else if (toggleButton == ChkStripesPass)
			{
				toggleButton2 = ChkStripesFail;
			}
			else if (toggleButton == ChkStripesFail)
			{
				toggleButton2 = ChkStripesPass;
			}
			else if (toggleButton == ChkTextPass)
			{
				toggleButton2 = ChkTextFail;
			}
			else if (toggleButton == ChkTextFail)
			{
				toggleButton2 = ChkTextPass;
			}
			else if (toggleButton == ChkMarginPass)
			{
				toggleButton2 = ChkMarginFail;
			}
			else if (toggleButton == ChkMarginFail)
			{
				toggleButton2 = ChkMarginPass;
			}
			if (toggleButton2 != null)
			{
				toggleButton2.IsChecked = false;
			}
		}
		try
		{
			ToggleButton chkColorPass = ChkColorPass;
			object obj;
			if (chkColorPass == null || chkColorPass.IsChecked != true)
			{
				ToggleButton chkColorFail = ChkColorFail;
				obj = ((chkColorFail != null && chkColorFail.IsChecked == true) ? "Lỗi" : null);
			}
			else
			{
				obj = "Đạt";
			}
			string text = (string)obj;
			ToggleButton chkStripesPass = ChkStripesPass;
			object obj2;
			if (chkStripesPass == null || chkStripesPass.IsChecked != true)
			{
				ToggleButton chkStripesFail = ChkStripesFail;
				obj2 = ((chkStripesFail != null && chkStripesFail.IsChecked == true) ? "Lỗi" : null);
			}
			else
			{
				obj2 = "Đạt";
			}
			string text2 = (string)obj2;
			ToggleButton chkTextPass = ChkTextPass;
			object obj3;
			if (chkTextPass == null || chkTextPass.IsChecked != true)
			{
				ToggleButton chkTextFail = ChkTextFail;
				obj3 = ((chkTextFail != null && chkTextFail.IsChecked == true) ? "Lỗi" : null);
			}
			else
			{
				obj3 = "Đạt";
			}
			string text3 = (string)obj3;
			ToggleButton chkMarginPass = ChkMarginPass;
			object obj4;
			if (chkMarginPass == null || chkMarginPass.IsChecked != true)
			{
				ToggleButton chkMarginFail = ChkMarginFail;
				obj4 = ((chkMarginFail != null && chkMarginFail.IsChecked == true) ? "Lỗi" : null);
			}
			else
			{
				obj4 = "Đạt";
			}
			string text4 = (string)obj4;
			if (text != null && text2 != null && text3 != null && text4 != null)
			{
				string text5 = "Kết quả đối chiếu bản in test: Màu đều: " + text + "; Không sọc/trắng vệt: " + text2 + "; Chữ không nhòe: " + text3 + "; Lề không lệch: " + text4 + ".";
				if (TxtPrinterChecklistResult != null)
				{
					TxtPrinterChecklistResult.Text = text5;
					TxtPrinterChecklistResult.Visibility = Visibility.Visible;
				}
				if (!_printerChecklistReported)
				{
					_printerChecklistReported = true;
					string text6 = ((TxtPrinterFixReport != null) ? TxtPrinterFixReport.Text : "");
					SetPrinterReport((string.IsNullOrWhiteSpace(text6) ? "" : (text6 + "\n\n")) + text5 + " (ghi vào báo cáo của lượt sửa)");
				}
			}
		}
		catch
		{
		}
	}

	private async void PrinterPortSwitch_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		try
		{
			string selectedPrinterName = GetSelectedPrinterName();
			string text = TxtPrinterNewAddress?.Text?.Trim() ?? "";
			if (string.IsNullOrWhiteSpace(selectedPrinterName))
			{
				SetPrinterReport("Chưa chọn máy in để chuyển cổng.");
			}
			else if (string.IsNullOrWhiteSpace(text))
			{
				ShowFluentAlert(this, "Chưa nhập IP hiện tại", "Chuyển cổng TCP/IP", "Nhập IP HIỆN TẠI của máy in vào ô bên cạnh (xem trên màn hình máy in / router) rồi bấm lại.");
			}
			else if (ShowFluentConfirm(this, "Chuyển “" + selectedPrinterName + "” sang cổng TCP/IP " + text + "?", "WSD → Standard TCP/IP", "CA05 sẽ tạo cổng TCP/IP " + text + " (nếu chưa có) và gán cho máy in. Cổng cũ được GIỮ LẠI, không xóa máy in.\n\n⚠ Sau khi chuyển, HÃY đặt IP tĩnh / đặt trước IP (DHCP reservation) cho máy in trên router — không thì IP đổi lại, máy in sẽ mất tiếp.", "Chuyển sang TCP/IP"))
			{
				using (ActivityScope())
				{
					Tuple<bool, string> tuple = await PrinterFixService.SwitchToTcpIpPortAsync(selectedPrinterName, text);
					SetPrinterReport((tuple.Item1 ? "✓ " : "✗ ") + tuple.Item2);
					await RefreshPrinterQueueCombo();
				}
			}
		}
		catch (Exception ex)
		{
			AppendRepairLog("Lỗi chuyển cổng: " + ex.Message);
		}
	}

	private async void PrinterSetDefault_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			string selectedPrinterName = GetSelectedPrinterName();
			if (string.IsNullOrWhiteSpace(selectedPrinterName))
			{
				SetPrinterReport("Chưa chọn máy in.");
				return;
			}
			using (ActivityScope())
			{
				Tuple<bool, string> tuple = await PrinterFixService.SetDefaultPrinterAsync(selectedPrinterName);
				bool flag = PrinterFixService.SetLegacyDefaultPrinterMode();
				SetPrinterReport((tuple.Item1 ? "✓ " : "✗ ") + tuple.Item2 + (flag ? "\nĐã tắt “Let Windows manage my default printer” (LegacyDefaultPrinterMode=1) để Windows không tự đổi lại mặc định." : ""));
			}
		}
		catch (Exception ex)
		{
			AppendRepairLog("Lỗi đặt mặc định: " + ex.Message);
		}
	}

	private async void PrinterInstallDriver_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		try
		{
			string inf = null;
			using (System.Windows.Forms.OpenFileDialog openFileDialog = new System.Windows.Forms.OpenFileDialog
			{
				Filter = L("Driver INF (*.inf)|*.inf|Tất cả (*.*)|*.*", "Driver INF (*.inf)|*.inf|All files (*.*)|*.*"),
				Title = L("Chọn file INF của driver hãng", "Choose the vendor driver INF file")
			})
			{
				if (openFileDialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
				{
					return;
				}
				inf = openFileDialog.FileName;
			}
			if (string.IsNullOrWhiteSpace(inf))
			{
				return;
			}
			using (ActivityScope())
			{
				(PrinterSpoolerLogic.InfSignature, string) tuple = await PrinterFixService.CheckInfSignatureAsync(inf);
				PrinterSpoolerLogic.InfSignature item = tuple.Item1;
				string item2 = tuple.Item2;
				string text = item switch
				{
					PrinterSpoolerLogic.InfSignature.Valid => L("✓ Driver có chữ ký số hợp lệ: " + item2, "✓ The driver has a valid digital signature: " + item2), 
					PrinterSpoolerLogic.InfSignature.Unsigned => L("⚠ Driver CHƯA ký số — chỉ cài nếu bạn chắc chắn tải từ trang hãng. Nên dùng bản có chữ ký (WHQL) nếu hãng cung cấp.", "⚠ The driver is NOT signed — install only if you are sure it came from the vendor's site. Prefer a signed (WHQL) package if available."), 
					PrinterSpoolerLogic.InfSignature.NoCatalog => L("⚠ INF không có tệp catalog (.cat) đi kèm — driver chưa ký số. Nên dùng bản có chữ ký (WHQL) nếu hãng cung cấp.", "⚠ The INF has no catalog (.cat) file — the driver is unsigned. Prefer a signed (WHQL) package if available."), 
					PrinterSpoolerLogic.InfSignature.Invalid => L("✗ Chữ ký số KHÔNG hợp lệ (tệp bị sửa hoặc không tin cậy) — không nên cài.", "✗ The digital signature is NOT valid (file modified or untrusted) — do not install it."), 
					_ => L("? Không kiểm tra được chữ ký số của driver.", "? Could not check the driver's digital signature."), 
				};
				bool flag = item != PrinterSpoolerLogic.InfSignature.Valid;
				if (!ShowFluentConfirm(this, "Cài driver từ file INF?", "Cài driver — cần đồng ý", "CA05 sẽ chạy pnputil /add-driver với file:\n" + inf + "\n\n" + text + "\n\nCA05 không tự bịa driver — file INF phải là driver hãng do bạn cung cấp.", flag ? L("Vẫn cài driver", "Install anyway") : "Cài driver", flag))
				{
					return;
				}
				Tuple<bool, string> tuple2 = await PrinterFixService.InstallDriverFromInfAsync(inf);
				SetPrinterReport((tuple2.Item1 ? "✓ " : "✗ ") + tuple2.Item2);
				string selectedPrinterName = GetSelectedPrinterName();
				if (!string.IsNullOrWhiteSpace(selectedPrinterName))
				{
					PrinterFixService.PrinterDiagnosis diag = await PrinterFixService.DiagnoseAsync(selectedPrinterName, _printerSpoolerRestartFailures);
					SetPrinterReport(TxtPrinterFixReport?.Text + "\n\n" + RenderDiagnosis(diag));
				}
			}
		}
		catch (Exception ex)
		{
			AppendRepairLog("Lỗi cài driver: " + ex.Message);
		}
	}

	private void PrinterTroubleshooter_Click(object sender, RoutedEventArgs e)
	{
		bool flag = PrinterFixService.OpenWindowsTroubleshooter();
		SetPrinterReport(flag ? "Đã mở Settings → Troubleshoot (nơi chạy trình khắc phục sự cố máy in mới / Get Help). CA05 không dùng msdt.exe — Microsoft đã bỏ trên Windows 11 mới." : "Không mở được Settings → Troubleshoot. Tự mở: Start → Settings → System → Troubleshoot → Other troubleshooters → Printer.");
	}

	private async void PrinterErrorHistory_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			using (ActivityScope())
			{
				List<PrinterFixService.PrinterEventEntry> list = await PrinterFixService.GetRecentErrorHistoryAsync();
				StringBuilder stringBuilder = new StringBuilder();
				stringBuilder.AppendLine("=== Lịch sử lỗi in gần đây (PrintService/Admin + System SCM) ===");
				if (list.Count == 0)
				{
					stringBuilder.AppendLine("Không có lỗi in nào gần đây.");
				}
				else
				{
					foreach (PrinterFixService.PrinterEventEntry item in list)
					{
						stringBuilder.AppendLine(item.Time.ToString("dd/MM HH:mm") + " — [" + item.Source + "] Event #" + item.EventId + " — " + item.MessageVn);
						if (!string.IsNullOrWhiteSpace(item.RawMessage))
						{
							stringBuilder.AppendLine("    " + item.RawMessage.Replace("\r", " ").Replace("\n", " "));
						}
					}
				}
				SetPrinterReport(stringBuilder.ToString());
			}
		}
		catch (Exception ex)
		{
			AppendRepairLog("Lỗi đọc lịch sử: " + ex.Message);
		}
	}

	private async void PrinterDeepRepair_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		try
		{
			if (ShowFluentConfirm(this, "Chạy Sửa sâu (DISM + SFC)?", "Sửa sâu — chậm, cần đồng ý riêng", "Sửa sâu chạy DISM /Online /Cleanup-Image /RestoreHealth rồi sfc /scannow — có thể mất hàng chục phút, DISM cần mạng.\n\nChỉ chạy khi các bước “Quét & Sửa” chưa sửa được. Trong lúc chạy, đừng đóng cửa sổ.", "Chạy sửa sâu"))
			{
				SetPrinterReport("Đang chạy sửa sâu (DISM + SFC) — có thể mất hàng chục phút, đừng đóng cửa sổ...");
				using (ActivityScope())
				{
					SetPrinterReport(await PrinterFixService.RunDeepRepairAsync());
				}
			}
		}
		catch (Exception ex)
		{
			AppendRepairLog("Lỗi sửa sâu: " + ex.Message);
		}
	}

	private async void PrinterInkLevel_Click(object sender, RoutedEventArgs e)
	{
		_ = 1;
		try
		{
			string queueName = GetSelectedPrinterName();
			if (string.IsNullOrWhiteSpace(queueName))
			{
				if (TxtPrinterInkLevel != null)
				{
					TxtPrinterInkLevel.Text = "Chưa chọn máy in.";
				}
				return;
			}
			using (ActivityScope())
			{
				Tuple<bool, string> tuple = await PrinterFixService.GetInkLevelsAsync(PrinterFixService.GetPortInfo((await PrinterFixService.GetQueuesAsync()).FirstOrDefault((PrinterFixService.PrinterQueueInfo x) => string.Equals(x.Name, queueName, StringComparison.OrdinalIgnoreCase))?.PortName ?? ""));
				if (TxtPrinterInkLevel != null)
				{
					TxtPrinterInkLevel.Text = (tuple.Item1 ? "" : "Máy in không báo mức mực. ") + tuple.Item2;
				}
			}
		}
		catch (Exception ex)
		{
			if (TxtPrinterInkLevel != null)
			{
				TxtPrinterInkLevel.Text = "Máy in không báo mức mực. Lỗi: " + ex.Message;
			}
		}
	}

	private async void PrinterRediscover_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		try
		{
			if (!ShowFluentConfirm(this, "Tìm lại máy in ngay?", "Tìm lại máy in — bản lập trình của việc “mở driver lên”", "CA05 sẽ khởi động lại Print Spooler + 4 dịch vụ tìm thiết bị (fdPHost, FDResPub, SSDPSRV, upnphost) rồi liệt kê lại máy in.", "Tìm lại ngay"))
			{
				return;
			}
			using (ActivityScope())
			{
				SetPrinterReport((await PrinterFixService.RediscoverPrintersAsync()).Item2);
				await RefreshPrinterQueueCombo();
				string selectedPrinterName = GetSelectedPrinterName();
				if (!string.IsNullOrWhiteSpace(selectedPrinterName))
				{
					PrinterFixService.PrinterDiagnosis printerDiagnosis = await PrinterFixService.DiagnoseAsync(selectedPrinterName, _printerSpoolerRestartFailures);
					if (printerDiagnosis.Discovery != null)
					{
						RenderPrinterDiscovery(printerDiagnosis.Discovery);
					}
				}
			}
		}
		catch (Exception ex)
		{
			AppendRepairLog("Lỗi tìm lại máy in: " + ex.Message);
		}
	}

	private async void PrinterFixHard_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		string queue = GetSelectedPrinterName();
		if (string.IsNullOrWhiteSpace(queue))
		{
			ShowFluentAlert(this, "Fix cứng máy in", "Chưa chọn máy in", "Hãy chọn máy in cần fix ở ô chọn máy in phía trên.");
			return;
		}
		System.Windows.Controls.Button btn = sender as System.Windows.Controls.Button;
		if (btn != null)
		{
			btn.IsEnabled = false;
		}
		try
		{
			SetPrinterReport("\ud83d\udd12 Đang kiểm tra cổng hiện tại + dò IP máy in trong mạng LAN… (có thể mất ~10–25 giây)");
			using (ActivityScope())
			{
				PrinterFixService.PrinterDiagnosis printerDiagnosis = await PrinterFixService.DiagnoseAsync(queue, _printerSpoolerRestartFailures);
				if (printerDiagnosis.Port != null && !printerDiagnosis.Port.IsWsd && !string.IsNullOrWhiteSpace(printerDiagnosis.Port.HostAddress))
				{
					ShowFluentAlert(this, "Fix cứng máy in", "Máy in đã dùng cổng cố định rồi", "“" + queue + "” đang dùng cổng TCP/IP cố định (IP " + printerDiagnosis.Port.HostAddress + ") — đã là fix cứng.\n\nChỉ cần đảm bảo IP " + printerDiagnosis.Port.HostAddress + " KHÔNG đổi: đặt IP TĨNH trong máy in, hoặc đặt trước IP theo MAC (DHCP reservation) ở router.", isWarning: false);
					return;
				}
				using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(28L));
				List<PrinterNetScanner.FoundPrinter> list = await PrinterNetScanner.ScanAsync(null, null, cts.Token);
				List<string> list2 = new List<string>();
				foreach (PrinterNetScanner.FoundPrinter item in list)
				{
					if ((item.Raw9100 || item.Ipp631 || item.Lpd515) && !string.IsNullOrWhiteSpace(item.Ip) && !list2.Contains(item.Ip))
					{
						list2.Add(item.Ip);
					}
				}
				if (list2.Count == 0)
				{
					ShowFluentAlert(this, "Fix cứng máy in", "Không tìm thấy máy in mạng", "Không dò được máy in nào trong mạng LAN. Kiểm tra: máy in đã BẬT và cùng mạng với máy tính này.\n\nHoặc xem IP trên màn hình máy in / router rồi gõ vào ô IP và bấm “Chuyển sang cổng TCP/IP”.");
					return;
				}
				if (list2.Count > 1)
				{
					try
					{
						TxtPrinterNewAddress.Text = list2[0];
					}
					catch (Exception ex)
					{
						Diag.Silent("Printer.FixHard", ex);
					}
					ShowFluentAlert(this, "Fix cứng máy in", "Tìm thấy nhiều máy in mạng", "Dò thấy " + list2.Count + " máy in: " + string.Join(", ", list2) + ".\n\nChọn đúng IP của máy in này (đã điền sẵn IP đầu tiên vào ô IP), sửa lại nếu cần rồi bấm “Chuyển sang cổng TCP/IP”.", isWarning: false);
					return;
				}
				string ip = list2[0];
				SetPrinterReport("\ud83d\udd12 Thấy máy in ở IP " + ip + " — đang chuyển “" + queue + "” sang cổng TCP/IP cố định…");
				Tuple<bool, string> tuple = await PrinterFixService.SwitchToTcpIpPortAsync(queue, ip);
				ShowFluentAlert(this, "Fix cứng máy in", tuple.Item1 ? "✓ Đã fix cứng (cổng TCP/IP cố định)" : "Chưa chuyển được cổng", tuple.Item2 + (tuple.Item1 ? ("\n\n⚠ QUAN TRỌNG để bền vĩnh viễn: đặt IP " + ip + " là TĨNH trong máy in, hoặc đặt trước IP theo MAC (DHCP reservation) ở router — nếu không, khi IP đổi sẽ mất máy in tiếp.") : ""), !tuple.Item1);
				try
				{
					PrinterFixService.PrinterDiagnosis printerDiagnosis2 = await PrinterFixService.DiagnoseAsync(queue, _printerSpoolerRestartFailures);
					if (printerDiagnosis2.Discovery != null)
					{
						RenderPrinterDiscovery(printerDiagnosis2.Discovery);
					}
				}
				catch (Exception ex2)
				{
					Diag.Silent("Printer.FixHard", ex2);
				}
			}
		}
		catch (Exception ex3)
		{
			AppendRepairLog("Lỗi fix cứng máy in: " + ex3.Message);
			ShowFluentAlert(this, "Fix cứng máy in", "Có lỗi", ex3.Message);
		}
		finally
		{
			if (btn != null)
			{
				btn.IsEnabled = true;
			}
		}
	}

	private async void PrinterFixDiscovery_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		try
		{
			if (!ShowFluentConfirm(this, "Bật + chạy 4 dịch vụ tìm thiết bị?", "Dịch vụ tìm thiết bị", "Đặt 4 dịch vụ (Function Discovery Provider Host, Function Discovery Resource Publication, SSDP Discovery, UPnP Device Host) thành Automatic + chạy.", "Bật + chạy"))
			{
				return;
			}
			using (ActivityScope())
			{
				List<string> list = await PrinterFixService.FixDiscoveryServicesAsync();
				StringBuilder stringBuilder = new StringBuilder();
				stringBuilder.AppendLine("=== Bật + chạy 4 dịch vụ tìm thiết bị ===");
				foreach (string item in list)
				{
					stringBuilder.AppendLine(item);
				}
				SetPrinterReport(stringBuilder.ToString());
				string selectedPrinterName = GetSelectedPrinterName();
				if (!string.IsNullOrWhiteSpace(selectedPrinterName))
				{
					PrinterFixService.PrinterDiagnosis printerDiagnosis = await PrinterFixService.DiagnoseAsync(selectedPrinterName, _printerSpoolerRestartFailures);
					if (printerDiagnosis.Discovery != null)
					{
						RenderPrinterDiscovery(printerDiagnosis.Discovery);
					}
				}
			}
		}
		catch (Exception ex)
		{
			AppendRepairLog("Lỗi bật dịch vụ tìm thiết bị: " + ex.Message);
		}
	}

	private async void PrinterAutoRediscover_Toggled(object sender, RoutedEventArgs e)
	{
		if (_printerAutoRediscoverLoading)
		{
			return;
		}
		try
		{
			bool enable = ChkPrinterAutoRediscover?.IsChecked.GetValueOrDefault() ?? false;
			if (enable)
			{
				if (!ElevationService.RequireAdmin())
				{
					AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
					_printerAutoRediscoverLoading = true;
					try
					{
						ChkPrinterAutoRediscover.IsChecked = false;
						return;
					}
					catch
					{
						return;
					}
					finally
					{
						_printerAutoRediscoverLoading = false;
					}
				}
				if (!ShowFluentConfirm(this, "Bật “Tự tìm lại máy in khi khởi động”?", "Tác vụ chạy khi đăng nhập (mặc định TẮT)", "CA05 sẽ tạo tác vụ “CA05 Rediscover Printers” chạy KHI ĐĂNG NHẬP, làm ĐÚNG như nút “Sửa máy in 1-click” (chờ mạng lên → khởi động lại spooler + đặt 4 dịch vụ tìm thiết bị Automatic + chạy + liệt kê lại máy in).\n\nNhờ chạy lại ở MỖI lần đăng nhập nên tắt/bật máy xong máy in tự về, không cần mở phần mềm driver.\nLưu ý: giữ nguyên vị trí file CA05.exe hiện tại (tác vụ gọi đúng file này). Bỏ tick để tắt bất cứ lúc nào.", "Bật"))
				{
					_printerAutoRediscoverLoading = true;
					try
					{
						ChkPrinterAutoRediscover.IsChecked = false;
						return;
					}
					catch
					{
						return;
					}
					finally
					{
						_printerAutoRediscoverLoading = false;
					}
				}
			}
			ChkPrinterAutoRediscover.IsEnabled = false;
			Tuple<bool, string> tuple = await Task.Run(() => PrinterFixService.SetAutoRediscoverEnabled(enable));
			SetPrinterReport((tuple.Item1 ? "✓ " : "✗ ") + tuple.Item2);
		}
		catch (Exception ex)
		{
			AppendRepairLog("Lỗi tác vụ tự tìm lại: " + ex.Message);
		}
		finally
		{
			try
			{
				ChkPrinterAutoRediscover.IsEnabled = true;
			}
			catch
			{
			}
		}
	}

	private async void PrinterScanUnusedDrivers_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			using (ActivityScope())
			{
				List<PrinterFixService.PrinterDriverInfo> list = await PrinterFixService.GetUnusedPrinterDriversAsync();
				if (LstPrinterUnusedDrivers != null)
				{
					LstPrinterUnusedDrivers.ItemsSource = null;
					LstPrinterUnusedDrivers.ItemsSource = list;
				}
				SetPrinterReport((list.Count == 0) ? "Không có driver máy in thừa (mọi driver đều đang được máy in dùng)." : ("Thấy " + list.Count + " driver máy in không máy in nào dùng — bấm “Dọn” từng driver để gỡ (kèm đồng ý riêng)."));
			}
		}
		catch (Exception ex)
		{
			AppendRepairLog("Lỗi quét driver thừa: " + ex.Message);
		}
	}

	private async void PrinterRemoveUnusedDriver_Click(object sender, RoutedEventArgs e)
	{
		if (!ElevationService.RequireAdmin())
		{
			AppendRepairLog("Tính năng này cần quyền Quản trị — bấm nút 'Khởi động lại với quyền Admin' ở banner trên cùng.");
			return;
		}
		try
		{
			string text = ((sender as FrameworkElement)?.Tag as string) ?? "";
			if (!string.IsNullOrWhiteSpace(text) && ShowFluentConfirm(this, "Dọn driver “" + text + "”?", "Dọn driver máy in không dùng", "Gỡ driver “" + text + "” khỏi hệ thống.\n\nKhông máy in nào đang dùng driver này (CA05 kiểm tra lại ngay trước khi gỡ — đang dùng sẽ từ chối). Hành động này gỡ driver khỏi hệ thống.", "Dọn driver", isDanger: true))
			{
				using (ActivityScope())
				{
					Tuple<bool, string> tuple = await PrinterFixService.RemovePrinterDriverAsync(text);
					SetPrinterReport((tuple.Item1 ? "✓ " : "✗ ") + tuple.Item2);
					PrinterScanUnusedDrivers_Click(null, null);
				}
			}
		}
		catch (Exception ex)
		{
			AppendRepairLog("Lỗi dọn driver: " + ex.Message);
		}
	}

	private DrawingVisual BuildPrinterTestPageVisual(string queueName)
	{
		DrawingVisual drawingVisual = new DrawingVisual();
		double num = 794.0;
		double height = 1123.0;
		double num2 = 3.7795275590551185;
		double pixelsPerDip = 1.0;
		try
		{
			pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
		}
		catch
		{
		}
		using DrawingContext drawingContext = drawingVisual.RenderOpen();
		drawingContext.DrawRectangle(Brushes.White, null, new Rect(0.0, 0.0, num, height));
		double num3 = 36.0;
		DrawTestText(drawingContext, "CA05 — Trang test in tùy chỉnh", 20.0, bold: true, 36.0, num3, pixelsPerDip);
		num3 += 28.0;
		DrawTestText(drawingContext, "Máy in: " + queueName + "  ·  " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"), 11.0, bold: false, 36.0, num3, pixelsPerDip);
		num3 += 26.0;
		Tuple<string, Color>[] array = new Tuple<string, Color>[4]
		{
			Tuple.Create("Cyan (C)", Color.FromRgb(0, 174, 239)),
			Tuple.Create("Magenta (M)", Color.FromRgb(236, 0, 140)),
			Tuple.Create("Yellow (Y)", Color.FromRgb(byte.MaxValue, 242, 0)),
			Tuple.Create("Black (K)", Color.FromRgb(0, 0, 0))
		};
		Tuple<string, Color>[] array2 = array;
		foreach (Tuple<string, Color> tuple in array2)
		{
			DrawTestText(drawingContext, tuple.Item1, 11.0, bold: true, 36.0, num3, pixelsPerDip);
			drawingContext.DrawRectangle(new SolidColorBrush(tuple.Item2), null, new Rect(150.0, num3 - 2.0, 420.0, 16.0));
			LinearGradientBrush brush = new LinearGradientBrush(tuple.Item2, Colors.White, 0.0);
			drawingContext.DrawRectangle(brush, null, new Rect(150.0, num3 + 18.0, 420.0, 10.0));
			num3 += 42.0;
		}
		DrawTestText(drawingContext, "Thang xám (gradient đen → trắng):", 11.0, bold: true, 36.0, num3, pixelsPerDip);
		num3 += 18.0;
		drawingContext.DrawRectangle(new LinearGradientBrush(Colors.Black, Colors.White, 0.0), null, new Rect(36.0, num3, 722.0, 18.0));
		num3 += 34.0;
		DrawTestText(drawingContext, "Chữ nhỏ — 6pt: CA05 kiểm tra độ nét chữ nhỏ, xem có nhòe/mất nét không.", 6.0, bold: false, 36.0, num3, pixelsPerDip);
		num3 += 14.0;
		DrawTestText(drawingContext, "Chữ nhỏ — 8pt: CA05 kiểm tra độ nét chữ nhỏ, xem có nhòe/mất nét không.", 8.0, bold: false, 36.0, num3, pixelsPerDip);
		num3 += 17.0;
		DrawTestText(drawingContext, "Chữ nhỏ — 10pt: CA05 kiểm tra độ nét chữ nhỏ, xem có nhòe/mất nét không.", 10.0, bold: false, 36.0, num3, pixelsPerDip);
		num3 += 20.0;
		DrawTestText(drawingContext, "Chữ nhỏ — 12pt: CA05 kiểm tra độ nét chữ nhỏ.", 12.0, bold: false, 36.0, num3, pixelsPerDip);
		num3 += 30.0;
		double num4 = 10.0 * num2;
		drawingContext.DrawRectangle(null, new Pen(Brushes.Gray, 1.0), new Rect(num4, num3, num - 2.0 * num4, 200.0));
		DrawTestText(drawingContext, "Lề 10mm", 9.0, bold: false, num4 + 4.0, num3 + 4.0, pixelsPerDip);
		for (int j = 1; j <= 18; j++)
		{
			double num5 = num4 + (double)(j * 10) * num2;
			if (num5 < num - num4)
			{
				drawingContext.DrawLine(new Pen(Brushes.LightGray, 0.5), new Point(num5, num3), new Point(num5, num3 + 200.0));
			}
		}
		for (int k = 1; k <= 4; k++)
		{
			double num6 = num3 + (double)(k * 10) * num2;
			if (num6 < num3 + 200.0)
			{
				drawingContext.DrawLine(new Pen(Brushes.LightGray, 0.5), new Point(num4, num6), new Point(num - num4, num6));
			}
		}
		DrawTestText(drawingContext, "Lưới căn lề: mép khung = 10mm từ mép giấy. Đo bằng thước: nếu khung lệch khỏi 10mm thì lề đang lệch.", 10.0, bold: false, 36.0, num3 + 208.0, pixelsPerDip);
		num3 += 236.0;
		DrawTestText(drawingContext, "Mẫu kiểm tra đầu phun (mỗi hàng 1 màu — vạch đứt/chấm thiếu = đầu phun tắc):", 11.0, bold: true, 36.0, num3, pixelsPerDip);
		num3 += 20.0;
		array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			SolidColorBrush brush2 = new SolidColorBrush(array2[i].Item2);
			for (int l = 0; l < 60; l++)
			{
				double num7 = 36 + l * 12;
				if (l % 2 == 0)
				{
					drawingContext.DrawRectangle(brush2, null, new Rect(num7, num3, 6.0, 2.0));
				}
				else
				{
					drawingContext.DrawRectangle(brush2, null, new Rect(num7 + 2.0, num3 + 5.0, 3.0, 3.0));
				}
			}
			num3 += 16.0;
		}
		num3 += 10.0;
		DrawTestText(drawingContext, "Đối chiếu bản in với checklist trong app: Màu đều? Không sọc/trắng vệt? Chữ không nhòe? Lề không lệch?", 10.0, bold: false, 36.0, num3, pixelsPerDip);
		return drawingVisual;
	}

	private void DrawTestText(DrawingContext dc, string text, double size, bool bold, double x, double y, double pixelsPerDip)
	{
		text = LanguageManager.Translate(text ?? "");
		FormattedText formattedText = new FormattedText(text, CultureInfo.CurrentCulture, System.Windows.FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), size, Brushes.Black, pixelsPerDip);
		dc.DrawText(formattedText, new Point(x, y));
	}

}
