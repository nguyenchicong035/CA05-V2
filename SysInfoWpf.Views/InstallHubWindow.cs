using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using SysInfoWpf.Controls;
using SysInfoWpf.Controls.Wizard;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Ai;
using SysInfoWpf.Services.AiSearch;
using SysInfoWpf.Services.AutoUpdate;
using SysInfoWpf.Services.BrowserExt;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.NewPc;
using SysInfoWpf.Services.Phien5;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Services.Profiles;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.History;
using SysInfoWpf.Services.SoftwareCenter.Install;
using SysInfoWpf.Services.SoftwareCenter.Inventory;
using SysInfoWpf.Services.SoftwareCenter.Queue;
using SysInfoWpf.Services.SoftwareCenter.Trust;
using SysInfoWpf.Services.Uninstall;
using SysInfoWpf.Services.Wizard;
using Wpf.Ui.Controls;

namespace SysInfoWpf.Views;

internal sealed class InstallHubWindow : Window
{
	private enum ItemState
	{
		Idle,
		Queued,
		Running,
		Done,
		Failed
	}

	private sealed class AppItem
	{
		public string Id;

		public string Name;

		public string CategoryVi = "";

		public string CategoryEn = "";

		public string CategoryKey = "";

		public string Site = "";

		public CatalogApp Catalog;

		public SoftwarePackage Package;

		public string Installed = "";

		public string Available = "";

		public string InstalledName = "";

		public string HoldNote = "";

		public HubListLogic.UpdateHold Hold;

		public bool IconLoaded;

		public bool Selected;

		public ItemState State;

		public WingetAction Action;

		public WingetProgress Progress;

		public string Result = "";

		public string DownloadHost = "";

		public string ResultVi = "";

		public string ResultEn = "";

		public bool ResultOk;

		public int? ExitCode;

		public SoftwareInstallError? DirectError;

		public ImageSource Icon;

		public Task<ImageSource> IconTask;

		public bool VerifySkip;

		public bool VerifyReboot;

		public bool Reinstall;

		public bool Uninstalling;

		public bool Remove;

		public bool Unverified;

		public bool Rechecking;

		public bool BgPending;

		public InstallerProcessTree BgTree;

		public CancellationTokenSource BgStop;

		public SoftwareInstallStage? DirectStage;

		public string DirectDetail = "";

		public InstallNotice Notice;

		public bool RebootWarn;

		public int StalledMin;

		public InstallWatchdog Watch;

		public DateTime MovedAt;

		public string MoveSig = "";

		public bool DialogHint;

		public bool AdminWarn;

		public string FlowNote = "";

		public string GateNote = "";

		public string Locale;

		public AppCenterService.VersionFallback Fallback;

		public Border Card;

		public Border Avatar;

		public Border Chip;

		public System.Windows.Controls.TextBlock Status;

		public System.Windows.Controls.TextBlock Sub;

		public UIElement Tick;

		public ProgressBar Bar;

		public Border Hero;

		public System.Windows.Controls.Image HeroImg;

		public FrameworkElement AiTag;

		public System.Windows.Controls.Button CardAct;

		public bool ByWinget;

		public bool Paused;

		public bool HwSkip;

		public BrowserExtension Ext;

		public bool SuggestAll;

		public FeatureEntry Feature;

		public ExtWebItem Web;

		public bool Remote
		{
			get
			{
				CatalogApp catalog = Catalog;
				if ((object)catalog == null)
				{
					return false;
				}
				return catalog.Revision > 0;
			}
		}

		public string Publisher
		{
			get
			{
				string text = Package?.Publisher;
				if (text == null || text.Length <= 0)
				{
					return HubSearchLogic.Publisher(Id, Catalog);
				}
				return text;
			}
		}

		public bool CanInstall
		{
			get
			{
				if (Remote && Catalog.ApprovedVersion.Length > 0)
				{
					return ApiSigner.UnixNow() < Catalog.ExpiresAt;
				}
				return false;
			}
		}

		public bool Direct => Catalog?.DirectVersion != null;

		public bool IsInstalled => Installed.Length > 0;

		public bool HasUpdate => Available.Length > 0;

		public bool Selectable
		{
			get
			{
				bool flag = CanInstall && !Paused && (Direct || _hasWinget);
				if (flag)
				{
					ItemState state = State;
					bool flag2 = ((state == ItemState.Idle || (uint)(state - 3) <= 1u) ? true : false);
					flag = flag2;
				}
				return flag;
			}
		}

		public bool NeedsClick
		{
			get
			{
				if (CanInstall)
				{
					return (Catalog.DirectVersion ?? Catalog.ApprovedWinget)?.NeedsUserClick ?? false;
				}
				return false;
			}
		}

		public bool HwMismatch => HwVendorLogic.Mismatch(Catalog?.HwVendor, HardwareFactsService.Current);

		public bool Special
		{
			get
			{
				if (Ext == null && !SuggestAll && Feature == null)
				{
					return Web != null;
				}
				return true;
			}
		}

		public string Category => L((CategoryVi.Length > 0) ? CategoryVi : "Ứng dụng khác", (CategoryEn.Length > 0) ? CategoryEn : "Other apps");

		public void SetResult(Func<string> make)
		{
			(string, string) tuple = LanguageManager.Both(make);
			ResultVi = tuple.Item1;
			ResultEn = tuple.Item2;
			Result = (LanguageManager.IsEnglish ? ResultEn : ResultVi);
		}

		public void AppendResult(Func<string> make)
		{
			(string Vi, string En) tuple = ResultPair();
			string item = tuple.Vi;
			string item2 = tuple.En;
			(string Vi, string En) tuple2 = LanguageManager.Both(make);
			string item3 = tuple2.Vi;
			string item4 = tuple2.En;
			ResultVi = item + item3;
			ResultEn = item2 + item4;
			Result = (LanguageManager.IsEnglish ? ResultEn : ResultVi);
		}

		public (string Vi, string En) ResultPair()
		{
			string text = Result ?? "";
			bool isEnglish = LanguageManager.IsEnglish;
			if (text == (isEnglish ? ResultEn : ResultVi))
			{
				return (Vi: ResultVi, En: ResultEn);
			}
			if (text.Length == 0)
			{
				return (Vi: "", En: "");
			}
			if (isEnglish)
			{
				string text2 = LanguageManager.Translate(text, toEnglish: false);
				return (Vi: (text2 != text || LanguageManager.HasVietnamese(text2)) ? text2 : "", En: text);
			}
			string text3 = LanguageManager.Translate(text, toEnglish: true);
			return (Vi: text, En: LanguageManager.HasVietnamese(text3) ? "" : text3);
		}
	}

	private sealed class NavEntry : INotifyPropertyChanged
	{
		private bool _isBusy;

		private string _busy = "";

		public string Key { get; set; } = "";

		public string Text { get; set; } = "";

		public string Icon { get; set; } = "apps";

		public int Count { get; set; } = -1;

		public bool Header { get; set; }

		public string CountText
		{
			get
			{
				if (Count < 0)
				{
					return "";
				}
				return Count.ToString();
			}
		}

		public bool IsBusy
		{
			get
			{
				return _isBusy;
			}
			set
			{
				if (_isBusy != value)
				{
					_isBusy = value;
					Changed("IsBusy");
				}
			}
		}

		public string Busy
		{
			get
			{
				return _busy;
			}
			set
			{
				if (!(_busy == (value ?? "")))
				{
					_busy = value ?? "";
					Changed("Busy");
				}
			}
		}

		public string BusyTip => L("Đang chạy — bấm để xem tiến độ", "Running — click to view progress");

		public string Chevron { get; set; } = "";

		public Thickness Indent { get; set; }

		public event PropertyChangedEventHandler PropertyChanged;

		private void Changed(string name)
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
		}

		public override string ToString()
		{
			return Text ?? "";
		}
	}

	private sealed class GateRelease : IDisposable
	{
		private SemaphoreSlim _gate;

		public GateRelease(SemaphoreSlim gate)
		{
			_gate = gate;
		}

		public void Dispose()
		{
			Interlocked.Exchange(ref _gate, null)?.Release();
		}
	}

	private sealed class ExtBrowseState
	{
		public readonly List<ExtWebItem> Items = new List<ExtWebItem>();

		public int NextView;

		public bool Loading;

		public bool ParseFailed;

		public ExtWebError Err;
	}

	private sealed class ExtRowSpec
	{
		public string Name = "";

		public string Publisher = "";

		public string Desc = "";

		public string Stats = "";

		public string Note = "";

		public Border Icon;

		public bool? Picked;

		public bool CanPick;

		public Action<bool> OnPick;

		public bool Unreviewed;

		public bool Zip;

		public readonly List<(BrowserKind B, ExtChipKind K)> Chips = new List<(BrowserKind, ExtChipKind)>();

		public (string Text, string Tip, Action Run, bool Main)? Install;

		public readonly List<(string Text, Action Run)> Remove = new List<(string, Action)>();

		public Action Detail;

		public string HeroUrl = "";

		public Func<Task<ImageSource>> IconSource;

		public string ColorKey = "";
	}

	private sealed class ExtDetailSpec
	{
		public FrameworkElement Header;

		public string Desc = "";

		public string Note = "";

		public bool Unreviewed;

		public readonly List<(string Text, bool Risky)> Permissions = new List<(string, bool)>();

		public readonly List<string> Status = new List<string>();

		public readonly List<FrameworkElement> Addresses = new List<FrameworkElement>();

		public string StoreUrl = "";

		public readonly List<(string Text, string Tip, Action Run, bool Main)> Actions = new List<(string, string, Action, bool)>();
	}

	internal sealed record NewPcAppInfo(string Id, string NameVi, string NameEn, string Installed, string Approved, bool Present, bool HasUpdate, bool CanInstall, bool HasWinget, bool Direct, bool Interactive, bool Busy, string Publisher, HubListLogic.UpdateHold Hold = HubListLogic.UpdateHold.None, IReadOnlyList<string> HwVendorMismatch = null, bool Paused = false, string BlockVi = "", string BlockEn = "", bool HasNext = false, string DescVi = "", string DescEn = "");

	internal sealed record NewPcAppDetail(string Publisher, string Category, string Description, string SourceVi, string SourceEn, string License, string Approved, string Arch, string PackageId, bool HasSite);

	internal sealed class UnLeft
	{
		public InstalledApp App;

		public string ItemId = "";

		public SysInfoWpf.Services.UninstallEntry Entry;

		public string Dir = "";

		public List<RelatedTarget> Related = new List<RelatedTarget>();

		public List<Leftover> Items = new List<Leftover>();

		public bool Force;
	}

	private sealed class UnFlow : IWizardFlow
	{
		private readonly InstallHubWindow _w;

		public (string Vi, string En) Title => (Vi: "Gỡ cài đặt", En: "Uninstall");

		public PickMode Mode => PickMode.Multi;

		public IReadOnlyList<ChipItem> Chips => _w.UnChips();

		public UnFlow(InstallHubWindow w)
		{
			_w = w;
		}

		public Task<IReadOnlyList<PickCardItem>> LoadAsync(CancellationToken ct)
		{
			return Task.FromResult((IReadOnlyList<PickCardItem>)_w.UnSorted());
		}

		public bool Matches(PickCardItem item, string chipKey, string search)
		{
			InstalledApp installedApp = (InstalledApp)item.Tag;
			installedApp.Selected = item.Selected;
			UninstallFilter f = (Enum.TryParse<UninstallFilter>(chipKey, out var result) ? result : _w._unFilter);
			if (UninstallLogic.Shown(installedApp, _w._unShowSys) && UninstallLogic.Match(installedApp, f, DateTime.Now, _w.UnPrefetchOk))
			{
				return UninstallLogic.Search(installedApp, search);
			}
			return false;
		}

		public string PrimaryText(int n)
		{
			if (n != 0)
			{
				return L($"Gỡ {n} phần mềm", (n == 1) ? "Uninstall 1 app" : $"Uninstall {n} apps");
			}
			return L("Chọn phần mềm để gỡ", "Select apps to uninstall");
		}

		public void BuildReview(ReviewPage page, IReadOnlyList<PickCardItem> picked)
		{
			_w.BuildUnReview(page, picked.Select((PickCardItem p) => (InstalledApp)p.Tag).ToList());
		}

		public Task RunAsync(IReadOnlyList<PickCardItem> picked, IProgress<WizardItemState> progress, CancellationToken ct)
		{
			return _w.RunUninstallAsync(picked, progress, ct);
		}
	}

	private enum HubStep
	{
		Pick,
		Review,
		Run
	}

	private readonly Dictionary<AppItem, bool> _avWriteBefore = new Dictionary<AppItem, bool>();

	private bool _avGuideShown;

	private Border _syncBar;

	private System.Windows.Controls.TextBlock _syncText;

	private System.Windows.Controls.Button _syncApply;

	private System.Windows.Controls.Button _syncRefreshBtn;

	private CatalogLoadResult _syncPending;

	private CatalogLoadResult _shownResult;

	private bool _syncInFlight;

	private bool _syncDeferred;

	private readonly DispatcherTimer _syncTimer = new DispatcherTimer(DispatcherPriority.Background)
	{
		Interval = HubCatalogSyncLogic.PeriodicEvery
	};

	private readonly DispatcherTimer _syncResume = new DispatcherTimer(DispatcherPriority.Background)
	{
		Interval = TimeSpan.FromSeconds(5L)
	};

	private readonly List<AppItem> _apps = new List<AppItem>();

	private readonly SoftwareDetectService _detector = new SoftwareDetectService();

	private readonly ISoftwareInstaller _installer = new SoftwareInstallService();

	private bool _inventoryAvailable;

	private bool _usingSignedCatalog;

	private string _catalogSource = "";

	private List<AppItem> _updates = new List<AppItem>();

	private SoftwareCatalog _catalogModel;

	private readonly HashSet<LicenseLabel> _lic = new HashSet<LicenseLabel>();

	private readonly DispatcherTimer _searchTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(250L)
	};

	private readonly Queue<AppItem> _queue = new Queue<AppItem>();

	private AppItem _running;

	private int _queueTotal;

	private int _queueDone;

	private readonly ListBox _nav = new ListBox();

	private readonly System.Windows.Controls.TextBlock _pageTitle = new System.Windows.Controls.TextBlock();

	private readonly System.Windows.Controls.TextBlock _pageSub = new System.Windows.Controls.TextBlock();

	private readonly System.Windows.Controls.TextBox _query = new System.Windows.Controls.TextBox();

	private readonly System.Windows.Controls.TextBlock _queryHint = new System.Windows.Controls.TextBlock();

	private readonly Grid _searchWrap = new Grid
	{
		Width = 320.0,
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly PickCardGrid _grid = new PickCardGrid
	{
		Chunk = 48,
		MinCell = 380.0
	};

	private const double CardCell = 380.0;

	private readonly WrapPanel _cards;

	private readonly ScrollViewer _cardsScroll;

	private readonly Border _emptyBox;

	private readonly System.Windows.Controls.TextBlock _emptyText;

	private readonly System.Windows.Controls.Button _btnStore;

	private readonly System.Windows.Controls.Button _btnSearchAll;

	private readonly Grid _appsPage = new Grid();

	private readonly Grid _cardsHost = new Grid();

	private readonly ContentControl _officeHost = new ContentControl
	{
		HorizontalContentAlignment = HorizontalAlignment.Stretch,
		VerticalContentAlignment = VerticalAlignment.Stretch
	};

	private readonly DockPanel _officeWrap = new DockPanel();

	private readonly Border _officeBusyNote;

	private readonly FrameworkElement _footer;

	private readonly Border _progressBox;

	private readonly System.Windows.Controls.TextBlock _selInfo = new System.Windows.Controls.TextBlock();

	private readonly System.Windows.Controls.Button _btnGo;

	private readonly System.Windows.Controls.Button _btnClear;

	private readonly System.Windows.Controls.Button _btnSelectAll;

	private readonly System.Windows.Controls.Button _btnRemove;

	private OfficeManagerWindow _office;

	private bool _loading;

	private bool _compact;

	private static bool _hasWinget;

	private string _navKey = "";

	private string _status = "";

	private readonly ComboBox _sort = new ComboBox
	{
		MinWidth = 170.0,
		HorizontalAlignment = HorizontalAlignment.Left
	};

	private Border _searchBox;

	private bool _syncNav;

	private readonly HubStartTiming _startTiming = new HubStartTiming();

	private const double SideWide = 252.0;

	private const double SideNarrow = 212.0;

	private readonly ColumnDefinition _sideCol = new ColumnDefinition
	{
		Width = new GridLength(252.0)
	};

	private readonly DispatcherTimer _navTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(1L)
	};

	private Border _termsBox;

	private Border _header;

	private Border _statusBar;

	private Border _wingetCard;

	private System.Windows.Controls.Button _btnPopular;

	private System.Windows.Controls.Button _btnRetryLoad;

	private System.Windows.Controls.Button _btnClearSearch;

	private string _wingetTech = "";

	private bool _cachedReady;

	private bool _wingetChecking;

	private string _wingetBootstrapError = "";

	private bool _afterUninstallBusy;

	private static readonly object AiRegGate = new object();

	private static Task _aiRegChain = Task.CompletedTask;

	private bool _appsOpen = HubPrefs?.Get("hub.nav_open", fallback: false) ?? false;

	private bool _navPicked;

	private string _appsKey = "";

	private string _navCountSig = "";

	private bool _navRebuilding;

	private bool _installStale;

	private HashSet<AppItem> _aiOnly = new HashSet<AppItem>();

	private readonly WrapPanel _licBar = new WrapPanel();

	private bool _rebootPendingMsi;

	private int _runDoneMark;

	private bool _draining;

	private readonly SemaphoreSlim _machineGate = new SemaphoreSlim(1, 1);

	private CancellationTokenSource _gateCts;

	private bool _unHooked;

	private System.Windows.Controls.Button _btnNewPc;

	private string _installLocale = "";

	private AppItem _progPaintItem;

	private long _progPaintAt;

	private CancellationTokenSource _directCts;

	private CancellationTokenSource _wingetCts;

	private CancellationTokenSource _itemStop;

	private bool _stopAsked;

	internal Func<string, System.Windows.MessageBoxResult> CloseAsk;

	private bool _forceClose;

	private bool _hiddenInBackground;

	private bool _bgApps;

	private bool _bgUn;

	private bool _bgNewPc;

	private bool _bgOffice;

	private bool _restartAsk;

	private const long IconCacheGeneration = 1L;

	private List<AppItem> _shownList = new List<AppItem>();

	private const double CardStatusWidth = 170.0;

	private readonly Dictionary<string, DeepTarget> _unSnap = new Dictionary<string, DeepTarget>();

	private bool _unAvAsked;

	private System.Windows.Controls.Button _unForceBtn;

	private System.Windows.Controls.Button _btnDockClose;

	private Border _dock;

	private Border _dockHead;

	private readonly System.Windows.Controls.TextBlock _dockTitle = new System.Windows.Controls.TextBlock();

	private ScrollViewer _dockScroll;

	private readonly ColumnDefinition _dockCol = new ColumnDefinition
	{
		Width = new GridLength(320.0)
	};

	private readonly TranslateTransform _dockSlide = new TranslateTransform();

	private bool _overlay;

	private bool _dockOpen;

	private bool _dockLaidOut;

	private Border _queueEmpty;

	private readonly StackPanel _dockQueue = new StackPanel();

	private readonly StackPanel _pickPlan = new StackPanel
	{
		Margin = new Thickness(18.0, 16.0, 18.0, 16.0)
	};

	private readonly StackPanel _planList = new StackPanel();

	private readonly System.Windows.Controls.TextBlock _planCount = new System.Windows.Controls.TextBlock
	{
		FontSize = 13.0,
		FontWeight = FontWeights.Bold,
		Foreground = Brushes.White,
		HorizontalAlignment = HorizontalAlignment.Center
	};

	private readonly System.Windows.Controls.TextBlock _planSize = new System.Windows.Controls.TextBlock
	{
		FontSize = 17.0,
		FontWeight = FontWeights.Bold,
		Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
	};

	private readonly System.Windows.Controls.TextBlock _planSizeNote = new System.Windows.Controls.TextBlock
	{
		FontSize = 12.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
	};

	private readonly System.Windows.Controls.TextBlock _planEmpty = new System.Windows.Controls.TextBlock
	{
		FontSize = 13.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
	};

	private readonly Border _planTerms = new Border
	{
		Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
	};

	private Border _planCountPill;

	private Border _planSizeBox;

	private Border _planGoBar;

	private System.Windows.Controls.Button _planGo;

	private string _planSig;

	private string _planTermsKey;

	private const string ExtGroupStore = "*cws";

	private StackPanel _extBrowseBox;

	private string _extBrowseSlug = "";

	private readonly Dictionary<string, ExtBrowseState> _extBrowse = new Dictionary<string, ExtBrowseState>(StringComparer.Ordinal);

	private CancellationTokenSource _extBrowseCts;

	private readonly Dictionary<string, ExtWebItem> _extWebPicked = new Dictionary<string, ExtWebItem>(StringComparer.Ordinal);

	private readonly Dictionary<string, string> _extInstPicked = new Dictionary<string, string>(StringComparer.Ordinal);

	private readonly HashSet<string> _extShownCat = new HashSet<string>(StringComparer.Ordinal);

	private readonly Dictionary<string, ExtWebItem> _extShownWeb = new Dictionary<string, ExtWebItem>(StringComparer.Ordinal);

	private readonly Dictionary<string, ExtWebItem> _extShownBrowse = new Dictionary<string, ExtWebItem>(StringComparer.Ordinal);

	private readonly Dictionary<string, string> _extShownInst = new Dictionary<string, string>(StringComparer.Ordinal);

	private System.Windows.Controls.TextBlock _extBulkSel;

	private System.Windows.Controls.Button _extSelAll;

	private System.Windows.Controls.Button _extSelNone;

	private readonly Dictionary<(bool Install, ExtTarget Target), System.Windows.Controls.Button> _extBulkBtns = new Dictionary<(bool, ExtTarget), System.Windows.Controls.Button>();

	private readonly List<UIElement> _extBulkMore = new List<UIElement>();

	private const string ExtNavKey = "*browserext";

	private const string ExtGroupInstalled = "*installed";

	private Grid _extPage;

	private ComboBox _extGroupBox;

	private System.Windows.Controls.TextBox _extSearch;

	private System.Windows.Controls.TextBlock _extSearchHint;

	private System.Windows.Controls.TextBlock _extMsg;

	private System.Windows.Controls.TextBlock _extSel;

	private System.Windows.Controls.TextBlock _extEmpty;

	private Border _extMsgBox;

	private CardFlowPanel _extList;

	private Border _extListCard;

	private bool _extPainting;

	private bool _extRepaintQueued;

	private System.Windows.Controls.Button _extInstall;

	private System.Windows.Controls.Button _extRescan;

	private DispatcherTimer _extSearchTimer;

	private BrowserExtSnapshot _extSnap;

	private bool _extBusy;

	private bool _extGroupSync;

	private string _extBusyText = "";

	private string _extGroup = "";

	private readonly HashSet<string> _extPicked = new HashSet<string>(StringComparer.Ordinal);

	private readonly ContentControl _extEnableHost = new ContentControl();

	private ComboBox _extTargetBox;

	private ExtTarget _extTarget;

	private bool _extTargetReady;

	private bool _extTargetSync;

	private ScrollViewer _extScroll;

	private bool _extScrollPending;

	private double _extScrollKeep;

	private int _extRowsGen;

	private bool _extAddAll;

	private const int ExtRowsBatch = 12;

	private static readonly ConcurrentDictionary<string, ImageSource> _extLocalIcons = new ConcurrentDictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

	private Grid _extDetailLayer;

	private Border _extDetailPanel;

	private StackPanel _extDetailBody;

	private System.Windows.Controls.TextBlock _extDetailNote;

	private Func<ExtDetailSpec> _extDetailSrc;

	private string _extDetailNoteText = "";

	private bool _extDetailNoteWarn;

	private static readonly HttpClient ExtWebHttp = MakeExtWebHttp();

	private static readonly ConcurrentDictionary<string, ImageSource> _extWebIcons = new ConcurrentDictionary<string, ImageSource>(StringComparer.Ordinal);

	private const long ExtWebMaxIconBytes = 262144L;

	private StackPanel _extWebBox;

	private DispatcherTimer _extWebTimer;

	private CancellationTokenSource _extWebCts;

	private string _extWebQuery;

	private bool _extWebLoading;

	private ExtWebError _extWebErr;

	private List<ExtWebItem> _extWebItems = new List<ExtWebItem>();

	private DateTime _extWebLastCall = DateTime.MinValue;

	private static readonly ExtWebCache ExtWebCacheMem = new ExtWebCache();

	private static readonly ConcurrentDictionary<string, int> ExtWebServerHiddenMem = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);

	private int _extWebServerHidden;

	private static readonly HttpClient ExtStoreHttp = MakeExtStoreHttp();

	private ExtSort _extSort;

	private static readonly ConcurrentDictionary<string, Task<ImageSource>> _extWebImgInflight = new ConcurrentDictionary<string, Task<ImageSource>>(StringComparer.Ordinal);

	private bool? _gridViewPref;

	private bool _gridResizeHooked;

	private readonly List<(System.Windows.Controls.Button Grid, System.Windows.Controls.Button List)> _viewToggles = new List<(System.Windows.Controls.Button, System.Windows.Controls.Button)>();

	private Grid _extBar;

	private CardGridLogic.CardSize _cardSize;

	private DispatcherTimer _cardSizeTimer;

	private const double ExtSearchMin = 170.0;

	private static readonly ConditionalWeakTable<ImageSource, StrongBox<(byte R, byte G, byte B)?>> _tintOf = new ConditionalWeakTable<ImageSource, StrongBox<(byte, byte, byte)?>>();

	private const double DenseTile = 52.0;

	private static readonly DropShadowEffect LiftShadow = MakeLift();

	private static readonly ConcurrentDictionary<string, ImageSource> _extWebHeroes = new ConcurrentDictionary<string, ImageSource>(StringComparer.Ordinal);

	private const long ExtWebMaxHeroBytes = 3145728L;

	private FrameworkElement _histPage;

	private readonly StackPanel _histList = new StackPanel();

	private readonly WrapPanel _histChips = new WrapPanel
	{
		Margin = new Thickness(0.0, 6.0, 0.0, 4.0)
	};

	private readonly WrapPanel _histRangeChips = new WrapPanel
	{
		Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
	};

	private readonly StackPanel _histStats = new StackPanel();

	private readonly System.Windows.Controls.TextBlock _histStatus = new System.Windows.Controls.TextBlock();

	private HistoryResult _histResult;

	private HistoryRange _histRange;

	internal Func<InstallJobStore> HistoryLoad = () => InstallJobStore.Load(InstallJobStore.DefaultPath);

	private const double HistoryNameMinWidth = 220.0;

	private readonly HubInstalledWatch _instWatch = new HubInstalledWatch();

	private readonly DispatcherTimer _instTimer = new DispatcherTimer(DispatcherPriority.Background)
	{
		Interval = HubInstalledWatch.TickEvery
	};

	private bool _instProbing;

	private bool _instRefreshing;

	private InstallJobStore _jobs = new InstallJobStore();

	private readonly Dictionary<AppItem, InstallJob> _jobOf = new Dictionary<AppItem, InstallJob>();

	private DateTime _lastJobSave;

	private DispatcherTimer _heartbeat;

	private int _resumeCount;

	private readonly Dictionary<InstallJob, int> _jobsUnsynced = new Dictionary<InstallJob, int>();

	private readonly HashSet<InstallJob> _jobsDirty = new HashSet<InstallJob>();

	private bool _jobRetryArmed;

	private int _jobRetryCount;

	private readonly InstallJobSaveQueue _jobSaver = new InstallJobSaveQueue();

	private int _jobSaveSeq;

	private bool _jobFlushHooked;

	private CheckBox _keepBox;

	private System.Windows.Controls.TextBlock _keepDir;

	private System.Windows.Controls.TextBlock _keepSize;

	private System.Windows.Controls.Button _keepClear;

	private int _keepPaintSeq;

	private readonly Dictionary<string, string> _launchOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, List<Action>> _launchWait = new Dictionary<string, List<Action>>(StringComparer.OrdinalIgnoreCase);

	private Task<(HashSet<string> Lnks, List<(string Name, string DisplayIcon, string Location)> Entries)> _launchScan;

	private readonly SemaphoreSlim _launchGate = new SemaphoreSlim(1, 1);

	private readonly HashSet<Action> _launchRepaint = new HashSet<Action>();

	private bool _launchRepaintQueued;

	private const string LogoXaml = "\r\n<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'\r\n        Width='38' Height='38' CornerRadius='8.5' Margin='0,0,10,0' VerticalAlignment='Center' SnapsToDevicePixels='True'\r\n        BorderThickness='1.5' BorderBrush='#38BDF8' ClipToBounds='True' Background='#0B2559'>\r\n  <Grid>\r\n    <Grid.RowDefinitions><RowDefinition Height='13'/><RowDefinition Height='1'/><RowDefinition Height='*'/></Grid.RowDefinitions>\r\n    <Border Grid.Row='0' CornerRadius='7,7,0,0' Background='#005FB8'>\r\n      <TextBlock Text='QA' FontSize='8.8' FontWeight='Black' Foreground='#FFFFFF' HorizontalAlignment='Left' VerticalAlignment='Center' Margin='4,-0.5,0,0'/>\r\n    </Border>\r\n    <Border Grid.Row='1' Background='#7DD3FC'/>\r\n    <TextBlock Grid.Row='2' Text='98' FontSize='17' FontWeight='Black' Foreground='#FFFFFF' HorizontalAlignment='Center' VerticalAlignment='Center' Margin='0,-1,0,0'/>\r\n    <Canvas Grid.RowSpan='3' Width='35' Height='35' HorizontalAlignment='Center' VerticalAlignment='Center' IsHitTestVisible='False'>\r\n      <Path Data='M28.2,1.2 L33.8,3.0 L33.3,8.2 C33.3,11.2 30.8,13.4 28.2,14.6 C25.6,13.4 23.1,11.2 23.1,8.2 L22.6,3.0 Z' Fill='#10B981' Stroke='#A7F3D0' StrokeThickness='0.9' StrokeLineJoin='Round'/>\r\n      <Path Data='M25.4,7.8 L27.4,9.8 L31.2,5.6' Stroke='#FFFFFF' StrokeThickness='1.6' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'/>\r\n    </Canvas>\r\n  </Grid>\r\n</Border>";

	private string _newPcEndId;

	private NewPcSetupPanel _newPc;

	private readonly Border _newPcPlanHost = new Border();

	private readonly StackPanel _dockSel = new StackPanel();

	private bool _openNewPcWhenReady;

	private bool _newPcBuildQueued;

	private Border _newPcWait;

	private AutoUpdateStore _au = new AutoUpdateStore();

	private Dictionary<string, WingetPin> _auPins = new Dictionary<string, WingetPin>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<AppItem, System.Windows.Controls.TextBlock> _policyTag = new Dictionary<AppItem, System.Windows.Controls.TextBlock>();

	private Border _pendingBar;

	private System.Windows.Controls.TextBlock _pendingText;

	public const int MaxPrefetch = 3;

	private readonly HashSet<AppItem> _prefetching = new HashSet<AppItem>();

	private readonly HashSet<AppItem> _prefetched = new HashSet<AppItem>();

	private CancellationTokenSource _prefetchCts;

	private DownloadFirstPlan _flow;

	private bool _downloadPhase;

	private DateTime _flowNoteAt;

	private readonly HashSet<AppItem> _newPcDl = new HashSet<AppItem>();

	private readonly List<AppItem> _batch = new List<AppItem>();

	private readonly System.Windows.Controls.TextBlock _pTitle = new System.Windows.Controls.TextBlock();

	private readonly System.Windows.Controls.TextBlock _pSub = new System.Windows.Controls.TextBlock();

	private readonly System.Windows.Controls.TextBlock _pPct = new System.Windows.Controls.TextBlock();

	private readonly Border _pIcon = new Border();

	private readonly System.Windows.Controls.TextBlock _pBig = new System.Windows.Controls.TextBlock();

	private readonly ProgressBar _pBar = new ProgressBar
	{
		Height = 6.0,
		Maximum = 100.0
	};

	private readonly StackPanel _qList = new StackPanel();

	private System.Windows.Controls.Button _btnStop;

	private System.Windows.Controls.Button _btnRetry;

	private System.Windows.Controls.Button _btnDetail;

	private ScrollViewer _pScroll;

	private bool _pDetailOpen = true;

	private bool _pDetailUser;

	private AppItem _speedFor;

	private DateTime _speedAt;

	private long _speedBytes;

	private double _bps;

	private AppItem _qRunFor;

	private System.Windows.Controls.TextBlock _qRunStep;

	private System.Windows.Controls.TextBlock _qRunPct;

	private ProgressBar _qRunBar;

	private readonly StackPanel _pNotices = new StackPanel();

	private readonly StackPanel _pNow = new StackPanel();

	private string _runNoticeSig;

	private readonly ContentControl _pAdminHost = new ContentControl();

	private readonly ContentControl _reviewAdminHost = new ContentControl();

	private string _pAdminSig;

	private string _reviewAdminSig;

	private string _batchSig;

	private Border _rebootBanner;

	private string _rebootLaterSig;

	private readonly Dictionary<AppItem, Border> _failRows = new Dictionary<AppItem, Border>();

	private System.Windows.Controls.TextBlock _qRunTime;

	private AppItem _curFor;

	private DateTime _curSince;

	private DispatcherTimer _dockTick;

	private static readonly DependencyProperty RangeBase_Value = RangeBase.ValueProperty;

	private CancellationTokenSource _removeCts;

	private readonly Dictionary<string, AppItem> _extItems = new Dictionary<string, AppItem>(StringComparer.Ordinal);

	private AppItem _suggestAll;

	private DispatcherTimer _allWebTimer;

	private CancellationTokenSource _allWebCts;

	private string _allWebWant;

	private string _allWebQuery;

	private List<ExtWebItem> _allWebItems = new List<ExtWebItem>();

	private readonly Dictionary<string, AppItem> _webItems = new Dictionary<string, AppItem>(StringComparer.Ordinal);

	private readonly Dictionary<string, AppItem> _featItems = new Dictionary<string, AppItem>(StringComparer.Ordinal);

	private readonly Dictionary<string, Border> _extRowOf = new Dictionary<string, Border>(StringComparer.Ordinal);

	private string _focusExtWhenReady;

	private Border _selPanel;

	private readonly StackPanel _selList = new StackPanel();

	private ScrollViewer _selScroll;

	private readonly System.Windows.Controls.TextBlock _selHead = new System.Windows.Controls.TextBlock();

	private readonly System.Windows.Controls.TextBlock _selNotes = new System.Windows.Controls.TextBlock();

	private readonly StackPanel _selNotices = new StackPanel();

	private readonly CheckBox _agree = new CheckBox();

	private readonly ComboBox _lang = new ComboBox
	{
		MinWidth = 130.0,
		FontSize = 12.5
	};

	private string _agreeSig = "";

	private string _selSig = "";

	private string _selStateSig = "";

	private readonly Dictionary<AppItem, Border> _selRows = new Dictionary<AppItem, Border>();

	private bool _langSync;

	private string _localePref;

	private string _noticeSig;

	private System.Windows.Controls.TextBlock _goHint;

	private Border _detail;

	private readonly StackPanel _detailBody = new StackPanel();

	private AppItem _detailFor;

	private System.Windows.Controls.Button _detailPick;

	private System.Windows.Controls.TextBlock _detailState;

	private readonly Border _wingetPill = new Border();

	private readonly System.Windows.Controls.TextBlock _wingetPillText = new System.Windows.Controls.TextBlock();

	private readonly System.Windows.Controls.TextBlock _statusText = new System.Windows.Controls.TextBlock();

	private readonly Ellipse _statusDot = new Ellipse
	{
		Width = 8.0,
		Height = 8.0,
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(0.0, 1.0, 8.0, 0.0)
	};

	private Border _banner;

	private System.Windows.Controls.TextBlock _bannerDesc;

	private HashSet<string> _lnkBefore;

	private readonly Dictionary<string, Task<WingetShowInfo>> _termsCache = new Dictionary<string, Task<WingetShowInfo>>(StringComparer.OrdinalIgnoreCase);

	private static readonly SemaphoreSlim TermsGate = new SemaphoreSlim(3);

	private FrameworkElement _unPage;

	private WizardHost _unWiz;

	private readonly StackPanel _unLeftList = new StackPanel();

	private readonly System.Windows.Controls.TextBlock _unStatus = new System.Windows.Controls.TextBlock();

	private readonly System.Windows.Controls.TextBlock _unLeftHead = new System.Windows.Controls.TextBlock();

	private readonly System.Windows.Controls.TextBlock _unInfo = new System.Windows.Controls.TextBlock();

	private readonly ComboBox _unSort = new ComboBox
	{
		Width = 190.0,
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly WrapPanel _unLevelChips = new WrapPanel
	{
		Margin = new Thickness(0.0, 6.0, 0.0, 6.0)
	};

	private System.Windows.Controls.Button _unRefresh;

	private System.Windows.Controls.Button _unUndo;

	private System.Windows.Controls.Button _unUndoPick;

	private System.Windows.Controls.Button _unLeftDel;

	private System.Windows.Controls.Button _unLeftKeep;

	private Border _unLeftBox;

	private List<InstalledApp> _unApps = new List<InstalledApp>();

	private readonly Dictionary<InstalledApp, PickCardItem> _unItemOf = new Dictionary<InstalledApp, PickCardItem>();

	private Dictionary<string, DateTime> _unPrefetch;

	private bool _unLoaded;

	private bool _unLoadingNow;

	private bool _unBusy;

	private bool _unShowSys;

	private UninstallFilter _unFilter;

	private UninstallSort _unSortBy;

	private LeftoverLevel _unLevel = LeftoverLevel.Moderate;

	private bool _unForce;

	private bool _unScan = true;

	private bool _unRestorePoint;

	private int _unRemoved;

	private bool _unReboot;

	private DateTime _unLoadedAt;

	private string _unShownSig;

	private readonly Dictionary<InstalledApp, (string Dir, List<RelatedTarget> Related)> _unRel = new Dictionary<InstalledApp, (string, List<RelatedTarget>)>();

	internal List<UnLeft> _unLeft = new List<UnLeft>();

	private readonly List<string> _unBackups = new List<string>();

	internal Func<(List<InstalledApp> Apps, Dictionary<string, DateTime> Prefetch)> UninstallLoad = LoadInstalledApps;

	internal Func<SysInfoWpf.Services.UninstallEntry, bool> UnStillThere = UninstallEngine.StillThere;

	internal Func<string, string, CancellationToken, RunResult> UnRunCmd;

	private Border _unSkipBar;

	private System.Windows.Controls.TextBlock _unSkipText;

	private DispatcherTimer _unSkipTick;

	private CancellationTokenSource _unSkipCts;

	private string _unSkipName = "";

	private DateTime _unSkipStart;

	private volatile bool _unSkipInteractive;

	private static readonly (LeftoverLevel, string, string, string, string)[] LevelDefs = new (LeftoverLevel, string, string, string, string)[3]
	{
		(LeftoverLevel.Safe, "An toàn", "Safe", "Chỉ thư mục cài và khóa gỡ cài đặt.", "Only the install folder and the uninstall entry."),
		(LeftoverLevel.Moderate, "Vừa", "Moderate", "Khớp đúng tên phần mềm / nhà phát hành (khuyên dùng).", "Exact app / publisher name matches (recommended)."),
		(LeftoverLevel.Advanced, "Nâng cao", "Advanced", "Thêm thư mục / khóa bắt đầu bằng tên app — không tích sẵn, kiểm tra kỹ.", "Also folders / keys starting with the app name — not pre-ticked, review carefully.")
	};

	private readonly List<Action> _unLeftSync = new List<Action>();

	private readonly Dictionary<InstalledApp, List<Border>> _unLogos = new Dictionary<InstalledApp, List<Border>>();

	private int _unIconGen;

	private readonly HashSet<AppItem> _pinnedRun = new HashSet<AppItem>();

	private SoftwareInstallRequest _pinnedReq;

	private HubStep _step;

	private readonly Grid _pickLayer = new Grid();

	private readonly ChipBar _chipBar = new ChipBar();

	private readonly StepHeader _stepBar = new StepHeader
	{
		Visibility = Visibility.Collapsed
	};

	private readonly ReviewPage _reviewWiz = new ReviewPage
	{
		Visibility = Visibility.Collapsed
	};

	private readonly ProgressPage _runWiz = new ProgressPage
	{
		Visibility = Visibility.Collapsed
	};

	private Border _navRow;

	private Border _reviewFoot;

	private Border _runFoot;

	private FrameworkElement _reviewPage;

	private FrameworkElement _runPage;

	private StackPanel _runStack;

	private readonly System.Windows.Controls.TextBlock _pickNames = new System.Windows.Controls.TextBlock();

	private System.Windows.Controls.TextBlock _runTitle;

	private Border _runWhy;

	private System.Windows.Controls.Button _btnNext;

	private System.Windows.Controls.Button _btnBack;

	private System.Windows.Controls.Button _btnDone;

	private System.Windows.Controls.Button _btnProgress;

	private System.Windows.Controls.Button _btnAdvanced;

	private Popup _advPopup;

	internal HubStartTiming StartTiming => _startTiming;

	private bool LoadBlocks
	{
		get
		{
			if (_loading)
			{
				return !_cachedReady;
			}
			return false;
		}
	}

	private static UserPrefs HubPrefs
	{
		get
		{
			try
			{
				return UserPrefs.Current;
			}
			catch (Exception)
			{
				return null;
			}
		}
	}

	private bool IsOffice => _navKey.StartsWith("*office", StringComparison.Ordinal);

	private bool InventoryKnown => HubCountLogic.InventoryKnown(_inventoryAvailable, _loading, _installStale);

	private bool AppsBusy
	{
		get
		{
			if (_running == null)
			{
				return _queue.Count > 0;
			}
			return true;
		}
	}

	private static string OfficeBusyText => L("Microsoft Office đang cài / gỡ. Chờ phần Office xong rồi mới cài ứng dụng (không chạy hai trình cài cùng lúc).", "Microsoft Office is installing / uninstalling. Wait for the Office section to finish before installing apps (two installers never run at once).");

	private static string OfficeWaitText => L("Đang triển khai Office — chờ Office xong rồi mới cài tiếp.", "Office is being deployed — wait for Office to finish before installing more.");

	private static (string Vi, string En) UnverifiedTextBi => (Vi: "Đã chạy trình cài nhưng chưa thấy phần mềm trên máy — bấm \"Thử kiểm tra lại\" hoặc thử cài lại.", En: "The installer ran, but the app is not on this PC yet — press \"Check again\" or try reinstalling.");

	private static string RunErrorText => L("Không chạy được trình cài trên máy này (chi tiết đã ghi vào nhật ký chẩn đoán). Khởi động lại máy rồi thử lại; nếu vẫn lỗi, mở trang chính thức để tải bản cài.", "Could not run the installer on this PC (details written to the diagnostic log). Restart the PC and try again; if it still fails, open the official website to get the installer.");

	private CancellationToken ItemToken
	{
		get
		{
			try
			{
				return _itemStop?.Token ?? CancellationToken.None;
			}
			catch (ObjectDisposedException)
			{
				return CancellationToken.None;
			}
		}
	}

	private bool ItemStopped => HubQueueLogic.ShouldNotStartInstaller(ItemToken.IsCancellationRequested || _stopAsked, _forceClose);

	private static string StoppedText => L("Đã dừng theo yêu cầu", "Stopped on request");

	private bool AnyWorkBusy
	{
		get
		{
			if (!AppsBusy)
			{
				WizardHost unWiz = _unWiz;
				if (unWiz == null || !unWiz.IsRunning)
				{
					NewPcSetupPanel newPc = _newPc;
					if (newPc == null || !newPc.Busy)
					{
						OfficeManagerWindow office = _office;
						if (office == null || !office.IsBusy)
						{
							return OfficeDeployService.IsOfficeBusy;
						}
					}
				}
			}
			return true;
		}
	}

	internal static bool AppWorkBusy
	{
		get
		{
			InstallHubWindow current = Current;
			if (current != null && current.IsLoaded)
			{
				if (!current.AnyWorkBusy)
				{
					return current._unBusy;
				}
				return true;
			}
			return false;
		}
	}

	internal static ImageSource DefaultAppIcon => Icons.Get("apps");

	private bool ExtBrowseOn
	{
		get
		{
			if (_extGroup == "*cws")
			{
				return ExtBrowseLogic.Available(ExtWebConfig);
			}
			return false;
		}
	}

	private int ExtPickedCount => _extPicked.Count + _extWebPicked.Count + _extInstPicked.Count;

	private bool IsBrowserExt => _navKey == "*browserext";

	private IReadOnlyList<BrowserExtension> ExtCatalog
	{
		get
		{
			IReadOnlyList<BrowserExtension> readOnlyList = _catalogModel?.BrowserExtensions;
			return readOnlyList ?? Array.Empty<BrowserExtension>();
		}
	}

	private IReadOnlyList<BrowserExtensionGroup> ExtGroups
	{
		get
		{
			IReadOnlyList<BrowserExtensionGroup> readOnlyList = _catalogModel?.BrowserExtensionGroups;
			return readOnlyList ?? Array.Empty<BrowserExtensionGroup>();
		}
	}

	internal IReadOnlyList<BrowserExtension> NewPcBrowserExtensions => ExtCatalog;

	internal BrowserExtSearchConfig NewPcBrowserExtSearch => _catalogModel?.BrowserExtensionSearch ?? BrowserExtSearchConfig.Off;

	internal static ImageSource DefaultExtIcon => Icons.Get("puzzle");

	private bool ExtDetailOpen
	{
		get
		{
			if (_extDetailSrc != null)
			{
				Grid extDetailLayer = _extDetailLayer;
				if (extDetailLayer == null)
				{
					return false;
				}
				return extDetailLayer.Visibility == Visibility.Visible;
			}
			return false;
		}
	}

	private BrowserExtSearchConfig ExtWebConfig => _catalogModel?.BrowserExtensionSearch ?? BrowserExtSearchConfig.Off;

	private bool DenseCards
	{
		get
		{
			if (!_compact)
			{
				return _cardSize == CardGridLogic.CardSize.Dense;
			}
			return true;
		}
	}

	private bool GridView
	{
		get
		{
			bool valueOrDefault = _gridViewPref == true;
			if (!_gridViewPref.HasValue)
			{
				valueOrDefault = CardGridLogic.IsGrid(HubPrefs?.Get<string>("hub.view"));
				_gridViewPref = valueOrDefault;
				return valueOrDefault;
			}
			return valueOrDefault;
		}
	}

	private bool IsHistory => _navKey == "*history";

	private bool InstalledWatchVisible
	{
		get
		{
			if (IsVisible)
			{
				return WindowState != WindowState.Minimized;
			}
			return false;
		}
	}

	private static string JobsPath => InstallJobStore.DefaultPath;

	private string ResumeNote
	{
		get
		{
			if (_resumeCount <= 0)
			{
				return null;
			}
			return L($"{_resumeCount} mục chưa cài xong từ lần trước đã được chọn lại — tick đồng ý rồi bấm Cài để chạy tiếp (phần đã tải được tải tiếp)", $"{_resumeCount} items left unfinished last time were reselected — tick to accept, then press Install to continue (partial downloads resume)");
		}
	}

	internal bool NewPcHasWinget => _hasWinget;

	internal bool NewPcLoading => _loading;

	internal bool NewPcQueueBusy => AppsBusy;

	internal static InstallHubWindow Current { get; private set; }

	private bool IsNewPc => _navKey == "*newpc";

	private bool NewPcOwnsSearch => IsNewPc;

	internal static bool NewPcBusy => (Current?._newPc)?.Busy ?? false;

	internal DownloadFirstPlan NewPcFlow { get; set; }

	private DownloadFirstPlan FlowNow => NewPcFlow ?? _flow;

	private DownloadFirstPlan FlowForBatch
	{
		get
		{
			DownloadFirstPlan flowNow = FlowNow;
			if (flowNow == null || !flowNow.Covers(_batch.Where((AppItem x) =>
			{
				bool flag = !x.Remove;
				if (flag)
				{
					ItemState state = x.State;
					bool flag2 = (uint)(state - 1) <= 1u;
					flag = flag2;
				}
				return flag;
			}).Select(FlowKey)))
			{
				return null;
			}
			return flowNow;
		}
	}

	private bool HostClosedOrClosing
	{
		get
		{
			if (!_forceClose)
			{
				return PresentationSource.FromVisual(this) == null;
			}
			return true;
		}
	}

	private string LocalePref => _localePref ?? (_localePref = HubPrefs?.Get<string>("hub.install_locale") ?? "");

	private static string[] StartMenuDirs => new string[2]
	{
		Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
		Environment.GetFolderPath(Environment.SpecialFolder.Programs)
	};

	private static string[] DesktopDirs => new string[2]
	{
		Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
		Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
	};

	private bool IsUninstall => _navKey == "*uninstall";

	private string UninstallSearchHint => L("Tìm phần mềm đã cài…", "Search installed apps…");

	private static UserPrefs UnPrefs
	{
		get
		{
			try
			{
				return UserPrefs.Current;
			}
			catch (Exception ex)
			{
				Diag.Silent("Uninstall.prefs", ex);
				return null;
			}
		}
	}

	private string UndoTip => L("Nhập lại các tệp .reg đã sao lưu trước khi xoá (thư mục / lối tắt nằm trong Thùng rác, khôi phục ở đó).", "Imports the .reg backups taken before deletion (folders / shortcuts are in the Recycle Bin; restore them there).");

	private bool UnPrefetchOk => _unPrefetch != null;

	private HubStep ShownStep
	{
		get
		{
			if (!(PageKind(_navKey) == "apps"))
			{
				return HubStep.Pick;
			}
			return _step;
		}
	}

	private event Action<AppItem> ItemLeftQueue;

	private static AntivirusLogic.AvInfo AvOf(AppItem a)
	{
		if (a != null && !a.Remove)
		{
			string slug = a.Package?.Slug;
			string id = a.Id;
			string name = a.Name;
			string publisher = a.Package?.Publisher;
			string text = a.Package?.Category;
			return AntivirusLogic.Classify(slug, id, name, publisher, (text != null && text.Length > 0) ? text : a.CategoryKey);
		}
		return default;
	}

	private bool AskAntivirus(List<AppItem> pick)
	{
		List<AppItem> list = pick.Where((AppItem a) => AvOf(a).Realtime).ToList();
		if (list.Count == 0)
		{
			return true;
		}
		var (vi, en) = AntivirusLogic.WarnText(list.Select((AppItem a) => a.Name));
		var (vi2, en2) = AntivirusLogic.WarnTitle;
		if (AppDialog.Confirm(this, L(vi, en), L(vi2, en2), L("Tiếp tục", "Continue"), L("Huỷ", "Cancel"), MessageBoxImage.Exclamation, "\uea18"))
		{
			return true;
		}
		foreach (AppItem item in list)
		{
			pick.Remove(item);
		}
		return pick.Count > 0;
	}

	private void AntivirusToEnd()
	{
		if (!_queue.Any((AppItem a) => AvOf(a).IsAv))
		{
			return;
		}
		List<AppItem> list = AntivirusLogic.AvLast(_queue.ToList(), (AppItem a) => a.State == ItemState.Queued && AvOf(a).IsAv);
		_queue.Clear();
		foreach (AppItem item in list)
		{
			_queue.Enqueue(item);
		}
	}

	private async Task BeforeAntivirusAsync(AppItem a)
	{
		if (!AvOf(a).IsAv)
		{
			return;
		}
		try
		{
			SaveJobs(_jobOf.Values.ToArray());
			bool value = await Task.Run(() =>
			{
				_jobSaver.Flush(TimeSpan.FromSeconds(6L));
				return SelfProbe().WriteOk;
			});
			_avWriteBefore[a] = value;
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.AvBefore", ex);
		}
	}

	private void AfterAntivirus(AppItem a)
	{
		try
		{
			if (!AvOf(a).IsAv)
			{
				return;
			}
			bool before = !_avWriteBefore.Remove(a, out var value) || value;
			if (a.State != ItemState.Done)
			{
				return;
			}
			string name = a.Name;
			TimeSpan[] selfCheckDelays = AntivirusLogic.SelfCheckDelays;
			foreach (TimeSpan timeSpan in selfCheckDelays)
			{
				if (timeSpan == TimeSpan.Zero)
				{
					CheckSelfAsync(before, name);
					continue;
				}
				DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
				{
					Interval = timeSpan
				};
				t.Tick += (object? _, EventArgs __) =>
				{
					t.Stop();
					_ = CheckSelfAsync(before, name);
				};
				t.Start();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.AvAfter", ex);
		}
	}

	private async Task CheckSelfAsync(bool writeBefore, string avName)
	{
		if (_avGuideShown)
		{
			return;
		}
		try
		{
			(string, bool, bool, bool) tuple = await Task.Run((Func<(string, bool, bool, bool)>)SelfProbe);
			AntivirusLogic.SelfState selfState = AntivirusLogic.DecideSelf(tuple.Item2, tuple.Item3, tuple.Item4, writeBefore);
			Diag.Log("InstallHub", (selfState == AntivirusLogic.SelfState.Ok) ? "Info" : "Warn", $"sau khi cai diet virus ({avName}): {selfState}");
			if (selfState != AntivirusLogic.SelfState.Ok && !_avGuideShown)
			{
				_avGuideShown = true;
				var (vi, en) = AntivirusLogic.RestoreGuide(tuple.Item1, selfState);
				var (vi2, en2) = AntivirusLogic.RestoreTitle;
				AppDialog.Show(this, L(vi, en), L(vi2, en2), System.Windows.MessageBoxButton.OK, MessageBoxImage.Exclamation, "\uea18");
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.AvSelfCheck", ex);
		}
	}

	private static (string Path, bool Exists, bool ReadOk, bool WriteOk) SelfProbe()
	{
		string text = Environment.ProcessPath ?? "";
		bool flag = text.Length > 0 && File.Exists(text);
		bool item = false;
		bool item2 = false;
		if (flag)
		{
			try
			{
				using FileStream fileStream = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
				item = fileStream.ReadByte() >= 0;
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
				item = false;
			}
		}
		string text2 = ((text.Length > 0) ? System.IO.Path.GetDirectoryName(text) : null);
		if (!string.IsNullOrEmpty(text2))
		{
			string path = System.IO.Path.Combine(text2, ".qa98_write_" + Guid.NewGuid().ToString("N") + ".tmp");
			try
			{
				File.WriteAllBytes(path, new byte[1] { 1 });
				item2 = true;
			}
			catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException || ex2 is SecurityException)
			{
				item2 = false;
			}
			finally
			{
				try
				{
					if (File.Exists(path))
					{
						File.Delete(path);
					}
				}
				catch (Exception ex3)
				{
					Diag.Silent("InstallHub.AvProbeDelete", ex3);
				}
			}
		}
		return (Path: text, Exists: flag, ReadOk: item, WriteOk: item2);
	}

	private void InitCatalogSync(Grid main)
	{
		_syncText = new System.Windows.Controls.TextBlock
		{
			FontSize = 13.0,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		};
		_syncText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "AccentBrush");
		_syncApply = new System.Windows.Controls.Button
		{
			Content = L("Làm mới", "Refresh"),
			Margin = new Thickness(12.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		_syncApply.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		_syncApply.ToolTip = L("Nạp danh mục mới. Lựa chọn và vị trí đang xem được giữ lại.", "Loads the new catalog. Your selection and scroll position are kept.");
		_syncApply.Click += (object _, RoutedEventArgs __) =>
		{
			_ = ApplyPendingCatalogSafe();
		};
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = "✕",
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Padding = new Thickness(8.0, 2.0, 8.0, 2.0)
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		button.ToolTip = L("Ẩn thông báo", "Hide notice");
		AutomationProperties.SetName(button, L("Ẩn thông báo", "Hide notice"));
		button.Click += (object _, RoutedEventArgs __) =>
		{
			_syncBar.Visibility = Visibility.Collapsed;
		};
		DockPanel dockPanel = new DockPanel();
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		DockPanel.SetDock(_syncApply, Dock.Right);
		dockPanel.Children.Add(_syncApply);
		dockPanel.Children.Add(_syncText);
		_syncBar = new Border
		{
			Child = dockPanel,
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(14.0, 6.0, 8.0, 6.0),
			Margin = new Thickness(22.0, 6.0, 22.0, 4.0),
			BorderThickness = new Thickness(1.0),
			Visibility = Visibility.Collapsed
		};
		_syncBar.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
		_syncBar.SetResourceReference(Border.BorderBrushProperty, "HubAccentBrush");
		Grid.SetRow(_syncBar, 0);
		main.Children.Add(_syncBar);
		Activated += (object? _, EventArgs __) =>
		{
			_ = CheckCatalogSafe(HubSyncTrigger.Activated);
		};
		_syncTimer.Tick += (object? _, EventArgs __) =>
		{
			_ = CheckCatalogSafe(HubSyncTrigger.Timer);
		};
		_syncResume.Tick += (object? _, EventArgs __) =>
		{
			if (!AnyWorkBusy)
			{
				_syncResume.Stop();
				if (_syncDeferred)
				{
					_syncDeferred = false;
					_ = CheckCatalogSafe(HubSyncTrigger.Resume);
				}
				PaintSyncButtons();
			}
		};
		Loaded += (object _, RoutedEventArgs __) =>
		{
			_syncTimer.Start();
		};
		Closed += (object? _, EventArgs __) =>
		{
			_syncTimer.Stop();
			_syncResume.Stop();
		};
	}

	private System.Windows.Controls.Button BuildSyncButton()
	{
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = "↻",
			FontSize = 14.0,
			Padding = new Thickness(9.0, 0.0, 9.0, 1.0),
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		System.Windows.Controls.Button button2 = button;
		_syncRefreshBtn = button;
		System.Windows.Controls.Button b = button2;
		b.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		b.ToolTip = HubCatalogSyncLogic.RefreshTip(default, LanguageManager.IsEnglish);
		b.ToolTipOpening += (object _, ToolTipEventArgs __) =>
		{
			b.ToolTip = HubCatalogSyncLogic.RefreshTip(SoftwareCenterService.LastAskedUtc, LanguageManager.IsEnglish);
		};
		AutomationProperties.SetName(b, L("Làm mới danh mục", "Refresh catalog"));
		ToolTipService.SetShowOnDisabled(b, value: true);
		b.Click += (object _, RoutedEventArgs __) =>
		{
			_ = CheckCatalogSafe(HubSyncTrigger.Force);
		};
		return b;
	}

	private void PaintSyncButtons()
	{
		bool anyWorkBusy = AnyWorkBusy;
		if (_syncRefreshBtn != null)
		{
			_syncRefreshBtn.IsEnabled = !anyWorkBusy && !_syncInFlight && !_loading;
		}
		if (_syncApply != null)
		{
			_syncApply.IsEnabled = !anyWorkBusy && !_loading && _syncPending != null;
		}
		if (anyWorkBusy && (_syncPending != null || _syncDeferred))
		{
			_syncResume.Start();
		}
	}

	private async Task CheckCatalogSafe(HubSyncTrigger trigger)
	{
		try
		{
			await CheckCatalogAsync(trigger);
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Warn", "catalog sync", ex);
			_syncInFlight = false;
			PaintSyncButtons();
		}
	}

	private async Task CheckCatalogAsync(HubSyncTrigger trigger)
	{
		if (!IsLoaded)
		{
			return;
		}
		switch (HubCatalogSyncLogic.Decide(trigger, DateTime.UtcNow, SoftwareCenterService.LastAskedUtc, SoftwareCenterService.RecheckEvery, AnyWorkBusy, _loading, _syncInFlight))
		{
		case HubSyncDecision.Defer:
			_syncDeferred = true;
			_syncResume.Start();
			break;
		case HubSyncDecision.Check:
		{
			bool force = trigger == HubSyncTrigger.Force;
			_syncInFlight = true;
			PaintSyncButtons();
			CatalogLoadResult catalogLoadResult;
			try
			{
				if (force)
				{
					CatalogSourcePicker.RequestUserRetry();
				}
				catalogLoadResult = await Task.Run(() => SoftwareCenterService.LoadCatalogAsync(force));
			}
			finally
			{
				_syncInFlight = false;
				PaintSyncButtons();
			}
			if (!IsLoaded || _loading || catalogLoadResult == null || catalogLoadResult.Trust?.Ok != true || _catalogModel == null)
			{
				break;
			}
			if (!catalogLoadResult.FromCache || catalogLoadResult.OnlineError.Length <= 0)
			{
				_catalogSource = SoftwareCenterService.LastSource;
			}
			SoftwareCatalog catalogModel = _catalogModel;
			SoftwareCatalog catalog = catalogLoadResult.Trust.Catalog;
			bool otherChange = catalogModel.Revision == catalog.Revision && _shownResult != null && HubRound4Logic.NeedsSwap(_shownResult.Trust?.Catalog?.Revision ?? catalogModel.Revision, _shownResult.Freshness, _shownResult.Blocked, catalog.Revision, catalogLoadResult.Freshness, catalogLoadResult.Blocked);
			HubCatalogDiff hubCatalogDiff = HubCatalogSyncLogic.Diff(catalogModel.Revision, AppIds(catalogModel), ExtIds(catalogModel), catalog.Revision, AppIds(catalog), ExtIds(catalog), otherChange);
			if (!hubCatalogDiff.Changed)
			{
				if (_syncPending != null)
				{
					_syncPending = null;
					_syncBar.Visibility = Visibility.Collapsed;
				}
				PaintStatusBar();
			}
			else
			{
				_syncPending = catalogLoadResult;
				_syncText.Text = HubCatalogSyncLogic.NoticeText(hubCatalogDiff, LanguageManager.IsEnglish);
				_syncApply.Visibility = Visibility.Visible;
				_syncBar.Visibility = Visibility.Visible;
				PaintSyncButtons();
			}
			break;
		}
		}
	}

	private static IEnumerable<string> AppIds(SoftwareCatalog c)
	{
		return c?.Packages?.Select((SoftwarePackage p) => p.Slug) ?? Enumerable.Empty<string>();
	}

	private static IEnumerable<string> ExtIds(SoftwareCatalog c)
	{
		return c?.BrowserExtensions?.Select((BrowserExtension e) => e.Id) ?? Enumerable.Empty<string>();
	}

	private async Task ApplyPendingCatalogSafe()
	{
		try
		{
			await ApplyPendingCatalogAsync();
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Error", "apply catalog", ex);
			Render();
		}
	}

	private async Task ApplyPendingCatalogAsync()
	{
		CatalogLoadResult syncPending = _syncPending;
		if (syncPending == null || syncPending.Trust?.Ok != true || AnyWorkBusy || _loading)
		{
			return;
		}
		_syncPending = null;
		List<string> selectedIds = (from a in AllItems()
			where a.Selected
			select a.Id).ToList();
		List<string> selectedIds2 = _extPicked.ToList();
		double verticalOffset = _cardsScroll.VerticalOffset;
		_shownResult = syncPending;
		ShowCatalog(syncPending.Trust.Catalog);
		List<string> list = HubCatalogSyncLogic.Dropped(selectedIds, _apps.Select((AppItem a) => a.Id));
		List<string> list2 = HubCatalogSyncLogic.Dropped(selectedIds2, ExtCatalog.Select((BrowserExtension e) => e.Id));
		Render();
		_grid.RestoreOffset(verticalOffset);
		string text = HubCatalogSyncLogic.DroppedText(list.Count, list2.Count, LanguageManager.IsEnglish);
		if (text.Length > 0)
		{
			_syncText.Text = text;
			_syncApply.Visibility = Visibility.Collapsed;
			_syncBar.Visibility = Visibility.Visible;
		}
		else
		{
			_syncBar.Visibility = Visibility.Collapsed;
		}
		PaintSyncButtons();
		if (_hasWinget)
		{
			await RefreshInstalled();
		}
		else
		{
			await ReadInstalledAsync(AllItems(), new Dictionary<string, WingetRow>(), new Dictionary<string, WingetRow>());
			_updates = _apps.Where((AppItem a) => a.HasUpdate).ToList();
		}
		if (_detailFor != null)
		{
			ShowDetail(_detailFor);
		}
		BuildNav();
		RenderStates();
		PaintDetail();
		_newPc?.RefreshHubApps();
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public InstallHubWindow(Window owner)
	{
		TrackCurrent();
		Window window = Application.Current?.MainWindow;
		owner = ((window != null && window != this && window.IsLoaded) ? window : owner);
		Owner = owner;
		Title = L("Cài phần mềm", "Install Software");
		FitWorkArea(SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);
		WindowStartupLocation = ((owner == null) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner);
		ShowInTaskbar = false;
		SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		SetResourceReference(Control.ForegroundProperty, "TextBrush");
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			FontFamily = fontFamily;
		}
		Resources.MergedDictionaries.Add(LookResources());
		_wingetPill.Child = _wingetPillText;
		_wingetPill.CornerRadius = new CornerRadius(10.0);
		_wingetPill.Padding = new Thickness(10.0, 2.0, 10.0, 3.0);
		_wingetPill.VerticalAlignment = VerticalAlignment.Center;
		_wingetPillText.FontSize = 11.5;
		_wingetPillText.FontWeight = FontWeights.SemiBold;
		_wingetCard = _wingetPill;
		_nav.BorderThickness = new Thickness(0.0);
		_nav.Background = Brushes.Transparent;
		_nav.Padding = new Thickness(0.0);
		_nav.SetResourceReference(ItemsControl.ItemContainerStyleProperty, "HubNavItem");
		ScrollViewer.SetHorizontalScrollBarVisibility(_nav, ScrollBarVisibility.Disabled);
		AutomationProperties.SetName(_nav, L("Menu trang", "Page menu"));
		_nav.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			OnNav();
		};
		string downKey = null;
		_nav.PreviewMouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
		{
			downKey = _navKey;
			if (e.OriginalSource is System.Windows.Controls.TextBlock { Name: "Chev", DataContext: NavEntry { Header: false, Key: "" } })
			{
				ToggleAppsBranch();
				e.Handled = true;
				downKey = null;
			}
		};
		_nav.PreviewMouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
		{
			if (downKey == "" && e.OriginalSource is DependencyObject element9 && ItemsControl.ContainerFromElement(_nav, element9) is ListBoxItem { DataContext: NavEntry { Header: false, Key: "" } } && _navKey == "")
			{
				ToggleAppsBranch();
			}
			downKey = null;
		};
		_nav.PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			if (_nav.SelectedItem is NavEntry { Key: "" } && (e.Key == Key.Right || e.Key == Key.Left))
			{
				ToggleAppsBranch(e.Key == Key.Right);
				e.Handled = true;
			}
		};
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(6.0, 2.0, 0.0, 10.0)
		};
		FrameworkElement element = Logo();
		DockPanel.SetDock(element, Dock.Left);
		dockPanel.Children.Add(element);
		dockPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = L("Cài phần mềm", "Install Software"),
			FontSize = 15.5,
			FontWeight = FontWeights.Bold,
			VerticalAlignment = VerticalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(10.0, 14.0, 10.0, 10.0)
		};
		DockPanel.SetDock(dockPanel, Dock.Top);
		dockPanel2.Children.Add(dockPanel);
		dockPanel2.Children.Add(_nav);
		Border border = new Border
		{
			Child = dockPanel2,
			BorderThickness = new Thickness(0.0, 0.0, 1.0, 0.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		_navTimer.Tick += (object? _, EventArgs __) =>
		{
			PaintNavBusy();
			CloseIfDrainedInBackground();
		};
		Grid grid = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition
				{
					Height = GridLength.Auto
				},
				new RowDefinition
				{
					Height = new GridLength(1.0, GridUnitType.Star)
				}
			}
		};
		DockPanel dockPanel3 = new DockPanel();
		Grid searchWrap = _searchWrap;
		_query.Padding = new Thickness(6.0, 0.0, 6.0, 0.0);
		_query.FontSize = 13.5;
		_query.VerticalContentAlignment = VerticalAlignment.Center;
		_query.BorderThickness = new Thickness(0.0);
		_query.Background = Brushes.Transparent;
		_query.MinHeight = 0.0;
		_query.ToolTip = L("Lọc các ứng dụng trong danh mục.", "Filter apps in the catalog.");
		_query.TextChanged += (object _, TextChangedEventArgs __) =>
		{
			_queryHint.Visibility = ((_query.Text.Length != 0) ? Visibility.Collapsed : Visibility.Visible);
			_searchTimer.Stop();
			_searchTimer.Start();
		};
		_searchTimer.Tick += (object? _, EventArgs __) =>
		{
			_searchTimer.Stop();
			if (_apps.Any((AppItem a) => a.Paused && !a.IsInstalled))
			{
				BuildNav();
			}
			Render();
		};
		_query.KeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.Escape)
			{
				_query.Text = "";
			}
		};
		_queryHint.Text = L("Tìm trong danh mục…", "Search the catalog…");
		_queryHint.IsHitTestVisible = false;
		_queryHint.Margin = new Thickness(9.0, 0.0, 0.0, 0.0);
		_queryHint.VerticalAlignment = VerticalAlignment.Center;
		_queryHint.FontSize = 13.0;
		Muted(_queryHint);
		searchWrap.Children.Add(_query);
		searchWrap.Children.Add(_queryHint);
		searchWrap.Width = double.NaN;
		System.Windows.Shapes.Path glass = new System.Windows.Shapes.Path
		{
			Width = 15.0,
			Height = 15.0,
			Stretch = Stretch.Uniform,
			VerticalAlignment = VerticalAlignment.Center,
			StrokeThickness = 2.2,
			StrokeStartLineCap = PenLineCap.Round,
			StrokeEndLineCap = PenLineCap.Round,
			Data = Geometry.Parse("M10.5,3 A7.5,7.5 0 1 1 10.5,18 A7.5,7.5 0 1 1 10.5,3 Z M16,16 L21.5,21.5")
		};
		glass.SetResourceReference(Shape.StrokeProperty, "TextMutedBrush");
		Grid grid2 = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			},
			Children = { (UIElement)glass }
		};
		Grid.SetColumn(searchWrap, 1);
		grid2.Children.Add(searchWrap);
		Border searchBox = new Border
		{
			Child = grid2,
			Width = 320.0,
			Height = 40.0,
			CornerRadius = new CornerRadius(12.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(12.0, 0.0, 8.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Cursor = Cursors.IBeam
		};
		searchBox.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		PaintSearch();
		searchBox.MouseEnter += (object _, MouseEventArgs __) =>
		{
			PaintSearch();
		};
		searchBox.MouseLeave += (object _, MouseEventArgs __) =>
		{
			PaintSearch();
		};
		_query.GotKeyboardFocus += (object _, KeyboardFocusChangedEventArgs __) =>
		{
			PaintSearch();
		};
		_query.LostKeyboardFocus += (object _, KeyboardFocusChangedEventArgs __) =>
		{
			PaintSearch();
		};
		searchBox.MouseLeftButtonDown += (object _, MouseButtonEventArgs __) =>
		{
			_query.Focus();
		};
		_searchBox = searchBox;
		DockPanel.SetDock(searchBox, Dock.Right);
		dockPanel3.Children.Add(searchBox);
		AiSearchBox aiSearchBox = new AiSearchBox(_query, _queryHint, grid2, new CornerRadius(12.0), new Thickness(-13.0, -1.0, -9.0, -1.0), searchBox, 60.0);
		aiSearchBox.Button.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		Grid.SetColumn(aiSearchBox.Button, 2);
		grid2.Children.Add(aiSearchBox.Button);
		AiSearchHook.Attach(this, () =>
		{
			if (_query.Text.Trim().Length > 0)
			{
				_searchTimer.Start();
			}
		});
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 16.0, 0.0)
		};
		_pageTitle.FontSize = 24.0;
		_pageTitle.FontWeight = FontWeights.Bold;
		_pageTitle.TextTrimming = TextTrimming.CharacterEllipsis;
		_pageSub.FontSize = 13.0;
		_pageSub.TextWrapping = TextWrapping.Wrap;
		_pageSub.TextTrimming = TextTrimming.CharacterEllipsis;
		_pageSub.MaxHeight = 36.0;
		_pageSub.Margin = new Thickness(0.0, 2.0, 0.0, 0.0);
		_pageSub.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubSubTextBrush");
		stackPanel.Children.Add(_pageTitle);
		stackPanel.Children.Add(_pageSub);
		dockPanel3.Children.Add(stackPanel);
		Border element2 = (_header = new Border
		{
			Child = dockPanel3,
			Padding = new Thickness(22.0, 10.0, 22.0, 10.0)
		});
		_cardsHost.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		_cardsHost.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		_cards = _grid.Panel;
		_cardsScroll = _grid.Scroll;
		_emptyBox = _grid.EmptyBox;
		_emptyText = _grid.EmptyText;
		_sort.Items.Add(L("Gợi ý", "Suggested"));
		_sort.Items.Add(L("Tên A → Z", "Name A → Z"));
		_sort.Items.Add(L("Tên Z → A", "Name Z → A"));
		_sort.SelectedIndex = (int)Math.Clamp(HubPrefs?.Get("hub.sort", 0L) ?? 0, 0L, _sort.Items.Count - 1);
		_sort.FontSize = 12.5;
		_sort.ToolTip = L("Gợi ý: có bản mới lên đầu, rồi đến chưa cài, đã cài xếp cuối.", "Suggested: updates first, then not installed, installed last.");
		AutomationProperties.SetName(_sort, L("Sắp xếp", "Sort"));
		_sort.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			HubPrefs?.Set("hub.sort", (long)Math.Max(0, _sort.SelectedIndex));
			Render();
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		stackPanel2.Children.Add(BuildPopularBanner());
		stackPanel2.Children.Add(BuildPendingBar());
		_cardsHost.Children.Add(stackPanel2);
		Grid.SetRow(_grid, 1);
		_cardsHost.Children.Add(_grid);
		StackPanel emptyExtras = _grid.EmptyExtras;
		_btnStore = new System.Windows.Controls.Button
		{
			Content = L("Mở App Installer trên Microsoft Store", "Open App Installer in Microsoft Store"),
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Center,
			Visibility = Visibility.Collapsed
		};
		_btnStore.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
		_btnStore.Click += (object _, RoutedEventArgs __) =>
		{
			OpenStore();
		};
		emptyExtras.Children.Add(_btnStore);
		_btnSearchAll = new System.Windows.Controls.Button
		{
			Content = L("Tìm trong tất cả (gồm tiện ích)", "Search everything (incl. extensions)"),
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Center,
			Visibility = Visibility.Collapsed
		};
		_btnSearchAll.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
		_btnSearchAll.Click += (object _, RoutedEventArgs __) =>
		{
			GoNav("");
		};
		emptyExtras.Children.Add(_btnSearchAll);
		_btnRetryLoad = new System.Windows.Controls.Button
		{
			Content = L("Thử lại", "Try again"),
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Center,
			Visibility = Visibility.Collapsed
		};
		_btnRetryLoad.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
		_btnRetryLoad.Click += async (object _, RoutedEventArgs __) =>
		{
			if (!_loading)
			{
				await StartSafeAsync(force: true);
			}
		};
		emptyExtras.Children.Add(_btnRetryLoad);
		_btnClearSearch = _grid.ClearSearch;
		_grid.ClearSearchRequested += () =>
		{
			_query.Text = "";
			_query.Focus();
		};
		FrameworkElement element3 = BuildHistoryPage();
		Grid.SetRow(element3, 0);
		Grid.SetRowSpan(element3, 2);
		_cardsHost.Children.Add(element3);
		_detail = BuildDetailPane();
		_selPanel = BuildSelectionPanel();
		_progressBox = BuildProgressPanel();
		_btnSelectAll = new System.Windows.Controls.Button
		{
			Content = L("Chọn tất cả", "Select all")
		};
		_btnSelectAll.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		_btnSelectAll.Click += (object _, RoutedEventArgs __) =>
		{
			foreach (AppItem item in from a in Visible()
				where a.Selectable && (!a.IsInstalled || a.HasUpdate)
				select a)
			{
				item.Selected = true;
			}
			RenderStates();
		};
		_btnClear = new System.Windows.Controls.Button
		{
			Content = L("Bỏ chọn", "Clear")
		};
		_btnClear.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		_btnClear.Click += (object _, RoutedEventArgs __) =>
		{
			foreach (AppItem item2 in AllItems())
			{
				item2.Selected = false;
			}
			AppItem detailFor = _detailFor;
			if (detailFor != null && detailFor.Selectable)
			{
				_detailFor = null;
			}
			RenderStates();
			PaintDetail();
		};
		_btnNewPc = new System.Windows.Controls.Button
		{
			Content = L("Thiết lập máy mới…", "New PC setup…")
		};
		_btnNewPc.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		_btnNewPc.ToolTip = L("Mở trang Thiết lập máy mới (ngay trong cửa sổ này) với bộ phần mềm cơ bản chọn sẵn (danh sách do CA05 chọn, cập nhật từ máy chủ). Chưa cài gì: bạn xem lại, bỏ bớt hoặc thêm rồi mới bấm Cài.", "Opens the New PC setup page (in this window) with the basic app set pre-selected (list chosen by CA05, updated from the server). Nothing is installed yet: review, remove or add apps, then press Install.");
		_btnNewPc.Click += (object _, RoutedEventArgs __) =>
		{
			OneClickNewPc();
		};
		_btnGo = new System.Windows.Controls.Button
		{
			MinWidth = 170.0,
			MinHeight = 38.0,
			VerticalAlignment = VerticalAlignment.Center,
			IsEnabled = false
		};
		_btnGo.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		_btnGo.Click += (object _, RoutedEventArgs __) =>
		{
			ConfirmAndRun();
		};
		_btnRemove = new System.Windows.Controls.Button
		{
			Content = L("Gỡ sạch", "Uninstall")
		};
		_btnRemove.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		ActionGlyph.Set(_btnRemove, "\ue74d");
		_btnRemove.ToolTip = L("Gỡ ứng dụng đã chọn (đã cài trên máy), rồi quét thư mục / registry / lối tắt còn sót để bạn chọn xoá.", "Uninstall the selected installed apps, then scan for leftover folders / registry keys / shortcuts for you to delete.");
		_btnRemove.Click += (object _, RoutedEventArgs __) =>
		{
			ConfirmRemove();
		};
		_btnPopular = new System.Windows.Controls.Button();
		_btnPopular.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		_btnPopular.ToolTip = L("Chọn các phần mềm phổ biến (theo danh mục đã ký) chưa cài hoặc có bản mới. Chỉ chọn, chưa cài.", "Selects the popular apps (from the signed catalog) that are not installed or have an update. Only selects, does not install.");
		_btnPopular.Click += (object _, RoutedEventArgs __) =>
		{
			foreach (AppItem item3 in PopularPick())
			{
				item3.Selected = true;
			}
			RenderStates();
		};
		_goHint = new System.Windows.Controls.TextBlock
		{
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			TextAlignment = TextAlignment.Right,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed,
			Text = L("Tick ô “Tôi đồng ý” ở trên để bật nút Cài.", "Tick “I accept” above to enable Install.")
		};
		_goHint.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarnBrush");
		_selInfo.VerticalAlignment = VerticalAlignment.Center;
		_selInfo.FontSize = 13.0;
		_selInfo.FontWeight = FontWeights.SemiBold;
		_selInfo.TextTrimming = TextTrimming.CharacterEllipsis;
		WireAgree();
		System.Windows.Controls.TextBlock agreeText = new System.Windows.Controls.TextBlock
		{
			TextWrapping = TextWrapping.Wrap
		};
		_agree.Content = agreeText;
		_termsBox = new Border
		{
			Child = _agree,
			CornerRadius = new CornerRadius(14.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(14.0, 6.0, 14.0, 12.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		_termsBox.SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			agreeText.MaxWidth = Math.Max(120.0, e.NewSize.Width - 56.0);
		};
		_termsBox.SetResourceReference(Border.BorderBrushProperty, "HubOkPanelBorderBrush");
		_termsBox.SetResourceReference(Border.BackgroundProperty, "HubOkPanelBg");
		_footer = BuildPickFooter();
		BuildDock();
		Grid pickLayer = _pickLayer;
		pickLayer.Children.Add(_appsPage);
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 13.5,
			Text = L("Đang cài / gỡ ứng dụng (xem mục có vòng quay ở menu trái). Chờ xong, hoặc bấm Dừng tất cả ở trang đó, rồi mới cài / gỡ Office.", "Apps are being installed / uninstalled (see the spinning item in the left menu). Wait for it to finish, or press Stop all on that page, before installing / removing Office.")
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarnBrush");
		_officeBusyNote = new Border
		{
			Child = textBlock,
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
			Margin = new Thickness(16.0, 0.0, 16.0, 8.0),
			Visibility = Visibility.Collapsed
		};
		_officeBusyNote.SetResourceReference(Border.BackgroundProperty, "WarnBgBrush");
		DockPanel.SetDock(_officeBusyNote, Dock.Top);
		_officeWrap.Children.Add(_officeBusyNote);
		_officeWrap.Children.Add(_officeHost);
		_officeWrap.Visibility = Visibility.Collapsed;
		_officeHost.Margin = new Thickness(8.0, 0.0, 8.0, 0.0);
		pickLayer.Children.Add(_officeWrap);
		Grid.SetRow(pickLayer, 1);
		grid.Children.Add(pickLayer);
		FrameworkElement element4 = BuildReviewPage();
		Grid.SetRow(element4, 1);
		grid.Children.Add(element4);
		FrameworkElement element5 = BuildRunPage();
		Grid.SetRow(element5, 1);
		grid.Children.Add(element5);
		InitInstalledWatch();
		InitCatalogSync(grid);
		Grid grid3 = new Grid();
		grid3.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "HubCanvasBrush");
		grid3.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid3.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid3.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid3.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid3.Children.Add(element2);
		Border element6 = BuildNavRow();
		Grid.SetRow(element6, 1);
		grid3.Children.Add(element6);
		StepHeader element7 = BuildStepBar();
		Grid.SetRow(element7, 1);
		grid3.Children.Add(element7);
		Grid.SetRow(grid, 2);
		grid3.Children.Add(grid);
		Border element8 = (_statusBar = BuildStatusBar());
		Grid.SetRow(element8, 3);
		grid3.Children.Add(element8);
		Grid grid4 = new Grid
		{
			ColumnDefinitions = 
			{
				_sideCol,
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				}
			},
			Children = { (UIElement)border }
		};
		Grid.SetColumn(grid3, 1);
		grid4.Children.Add(grid3);
		Content = grid4;
		SizeChanged += (object _, SizeChangedEventArgs __) =>
		{
			_sideCol.Width = new GridLength((ActualWidth < 1100.0) ? 212.0 : 252.0);
			searchBox.MaxWidth = ((ActualWidth < 1100.0) ? 240.0 : double.PositiveInfinity);
			bool flag = ActualHeight < 700.0;
			if (flag != _compact)
			{
				_compact = flag;
				ApplyCompact(flag);
			}
			ApplyDockMode();
		};
		BuildNav();
		PaintSteps();
		Closing += OnClosing;
		_navTimer.Start();
		DispatcherTimer awake = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(2L)
		};
		awake.Tick += (object? _, EventArgs __) =>
		{
			InstallAwakeGuard.Set(AnyWorkBusy);
		};
		awake.Start();
		Closed += (object? _, EventArgs __) =>
		{
			awake.Stop();
			InstallAwakeGuard.Set(on: false);
		};
		Closed += (object? _, EventArgs __) =>
		{
			foreach (AppItem item4 in _apps.Concat(_batch).ToList())
			{
				if (item4.BgPending)
				{
					ClearBackground(item4);
				}
			}
			_searchTimer.Stop();
			_navTimer.Stop();
			try
			{
				_office?.Close();
			}
			catch (Exception ex)
			{
				Diag.Silent("InstallHub.CloseOffice", ex);
			}
			_office = null;
		};
		Loaded += async (object _, RoutedEventArgs __) =>
		{
			_startTiming.Mark("loaded");
			WatchHwFacts();
			await StartSafeAsync();
		};
		ContentRendered += (object? _, EventArgs __) =>
		{
			_startTiming.Mark("rendered");
		};
		_startTiming.Mark("ctor");
		void PaintSearch()
		{
			bool flag = searchBox.IsMouseOver || _query.IsKeyboardFocused;
			searchBox.SetResourceReference(Border.BorderBrushProperty, flag ? "HubAccentBrush" : "HubCardBorderBrush");
			glass.SetResourceReference(Shape.StrokeProperty, flag ? "AccentBrush" : "TextMutedBrush");
		}
	}

	private void LogStartTiming(string end)
	{
		_startTiming.Mark(end);
		Diag.Log("InstallHub.start", "Info", "timing " + _startTiming.Summary());
	}

	private async Task StartSafeAsync(bool force = false)
	{
		try
		{
			await StartAsync(force);
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Error", "start", ex);
			_loading = false;
			_cachedReady = false;
			_wingetChecking = false;
			SetWingetInfo(L("Không đọc được danh sách phần mềm — bấm Thử lại.", "Could not read the app list — press Try again."));
			Render();
		}
	}

	private void SetWingetInfo(string text, string tech = null)
	{
		if (tech != null)
		{
			_wingetTech = tech;
		}
		if (_wingetCard != null)
		{
			_wingetCard.ToolTip = ((_wingetTech.Length > 0) ? (text + "\n" + _wingetTech) : text);
		}
	}

	private List<AppItem> PopularPick()
	{
		return _apps.Where((AppItem a) =>
		{
			SoftwarePackage package = a.Package;
			return package != null && package.Popular && !a.HwMismatch && a.Selectable && !a.Selected && (!a.IsInstalled || a.HasUpdate);
		}).ToList();
	}

	internal void FitWorkArea(double waWidth, double waHeight)
	{
		Width = Math.Min(1180.0, waWidth - 24.0);
		Height = Math.Min(780.0, waHeight - 24.0);
		MinWidth = Math.Min(760.0, waWidth - 24.0);
		MinHeight = Math.Min(500.0, waHeight - 24.0);
	}

	private void SetCatalog(IEnumerable<CatalogApp> catalog)
	{
		List<CatalogApp> list = catalog.Where((CatalogApp c) => c.Revision > 0).ToList();
		HashSet<CatalogApp> hashSet = LinkHealthService.HiddenApps(list);
		List<AppItem> list2 = _apps.Concat(_updates).Distinct().ToList();
		List<AppItem> list3 = HubRound4Logic.Reuse(list.Select((CatalogApp c) => c.Id).ToList(), list2, (AppItem x) => x.Id);
		List<AppItem> list4 = new List<AppItem>(list.Count);
		for (int num = 0; num < list.Count; num++)
		{
			CatalogApp catalogApp = list[num];
			AppItem appItem = list3[num];
			if (appItem != null && InFlight(appItem))
			{
				list4.Add(appItem);
				continue;
			}
			if (appItem == null)
			{
				appItem = new AppItem();
			}
			appItem.Paused = hashSet.Contains(catalogApp);
			appItem.Catalog = catalogApp;
			appItem.Id = catalogApp.Id;
			appItem.Name = L((catalogApp.NameVi.Length > 0) ? catalogApp.NameVi : catalogApp.Name, catalogApp.Name);
			appItem.Site = catalogApp.Site;
			appItem.CategoryKey = ((catalogApp.CategoryKey.Length > 0) ? catalogApp.CategoryKey : catalogApp.CategoryVi);
			appItem.CategoryVi = catalogApp.CategoryVi;
			appItem.CategoryEn = catalogApp.CategoryEn;
			appItem.Package = HubListLogic.PackageFor(catalogApp, _catalogModel);
			appItem.Card = null;
			appItem.IconLoaded = false;
			list4.Add(appItem);
		}
		HashSet<AppItem> kept = new HashSet<AppItem>(list4);
		list4.AddRange(list2.Where((AppItem x) => !kept.Contains(x) && InFlight(x)));
		_apps.Clear();
		_apps.AddRange(list4);
		_installStale = true;
		_selRows.Clear();
		HashSet<AppItem> live = new HashSet<AppItem>(list4);
		_updates = _updates.Where(live.Contains).ToList();
		foreach (AppItem item in list2.Where((AppItem x) => !live.Contains(x)))
		{
			item.Selected = false;
		}
		if (_detailFor != null && !live.Contains(_detailFor))
		{
			_detailFor = null;
		}
		_selSig = "\u0001";
		_noticeSig = null;
	}

	private bool InFlight(AppItem a)
	{
		ItemState state = a.State;
		bool flag = (uint)(state - 1) <= 1u;
		if (!flag && !_queue.Contains(a))
		{
			return a == _running;
		}
		return true;
	}

	private async Task<(bool Ok, string Ver)> CheckWingetAsync()
	{
		string ver = "";
		bool flag = await Task.Run(() => AppCenterService.IsAvailable(out ver));
		if (!flag)
		{
			SetWingetInfo(L("Đang bật công cụ cài có sẵn của Windows…", "Turning on the built-in Windows install tool…"), L("winget chưa đăng ký - đang thử đăng ký App Installer (thiếu Windows App Runtime thì tải bản chính thức của Microsoft, có thể mất vài phút).", "winget not registered - trying to register App Installer (if Windows App Runtime is missing, the official Microsoft package is downloaded; this can take a few minutes)."));
			flag = await Task.Run(() => AppCenterService.TryRegister() && AppCenterService.IsAvailable(out ver));
		}
		_wingetBootstrapError = "";
		if (!flag)
		{
			SetWingetInfo(L("Đang tự cài công cụ cài của Windows (App Installer) từ Microsoft…", "Installing the Windows install tool (App Installer) from Microsoft…"), L("Tải App Installer 1.29.380 chính thức (~300 MB), kiểm mã băm + chữ ký Microsoft rồi cài. Có thể mất vài phút.", "Downloading official App Installer 1.29.380 (~300 MB), checking hash + Microsoft signature, then installing. This can take a few minutes."));
			string err = await Task.Run((Func<string>)AppCenterService.TryBootstrap);
			bool flag2 = err.Length == 0;
			if (flag2)
			{
				flag2 = await Task.Run(() => AppCenterService.IsAvailable(out ver));
			}
			flag = flag2;
			ref string wingetBootstrapError = ref _wingetBootstrapError;
			string text;
			if (err.Length > 0)
			{
				text = err;
			}
			else
			{
				text = (flag ? "" : L("Đã cài App Installer nhưng winget chưa chạy được.", "App Installer was installed but winget does not run yet."));
			}
			wingetBootstrapError = text;
		}
		return (Ok: flag, Ver: ver ?? "");
	}

	private async Task StartAsync(bool force = false)
	{
		Task.Run(() =>
		{
			try
			{
				SoftwareCenterService.CleanupStaleWork();
			}
			catch (Exception ex)
			{
				Diag.Silent("InstallHub.cleanupWork", ex);
			}
		});
		_loading = true;
		_cachedReady = false;
		_wingetChecking = true;
		SetWingetInfo(L("Đang kiểm tra công cụ cài của Windows…", "Checking the Windows install tool…"));
		Render();
		OpenNewPcIfRequested();
		if (force)
		{
			CatalogSourcePicker.RequestUserRetry();
		}
		Task<CatalogLoadResult> catalogTask = Task.Run(() => SoftwareCenterService.LoadCatalogAsync(force));
		Task<string> healthTask = Task.Run((Func<Task<string>?>)LinkHealthService.RefreshAsync);
		Task.Run((Action)WarmInstalledScan);
		AcceptInstalledFingerprintInBackground();
		_startTiming.Mark("tasksStarted");
		Task<(bool Ok, string Ver)> wingetTask = CheckWingetAsync();
		CatalogLoadResult shown = null;
		if (!catalogTask.IsCompleted)
		{
			CatalogLoadResult cached;
			using (_startTiming.Step("cacheLoad"))
			{
				cached = await Task.Run((Func<CatalogLoadResult>)SoftwareCenterService.LoadCachedCatalog);
			}
			if ((cached.Trust?.Ok ?? false) && !catalogTask.IsCompleted)
			{
				using (_startTiming.Step("showCatalog"))
				{
					ShowCatalog(cached.Trust.Catalog);
				}
				shown = cached;
				_shownResult = cached;
				using (_startTiming.Step("render"))
				{
					Render();
				}
				_startTiming.Mark("cardsShown");
				using (_startTiming.Step("registryScan"))
				{
					await ReadInstalledAsync(AllItems(), new Dictionary<string, WingetRow>(), new Dictionary<string, WingetRow>());
				}
				_inventoryAvailable = true;
				_cachedReady = HubRound4Logic.CachedUsable(trustOk: true, cached.Trust.Catalog.ExpiresAt, ApiSigner.UnixNow());
				SetWingetInfo(L("Đang tìm bản danh mục mới nhất…", "Looking for the latest catalog…"));
				Render();
			}
		}
		CatalogLoadResult loaded;
		using (_startTiming.Step("catalogWait"))
		{
			loaded = await catalogTask;
		}
		_catalogSource = ((loaded.FromCache && loaded.OnlineError.Length > 0) ? "cache" : SoftwareCenterService.LastSource);
		await healthTask;
		if ((loaded.Trust?.Ok ?? false) && (shown == null || HubRound4Logic.NeedsSwap(shown.Trust.Catalog.Revision, shown.Freshness, shown.Blocked, loaded.Trust.Catalog.Revision, loaded.Freshness, loaded.Blocked)))
		{
			_shownResult = loaded;
			_syncPending = null;
			if (_syncBar != null)
			{
				_syncBar.Visibility = Visibility.Collapsed;
			}
			using (_startTiming.Step("showCatalogNew"))
			{
				ShowCatalog(loaded.Trust.Catalog);
			}
			using (_startTiming.Step("renderNew"))
			{
				Render();
			}
			if (_startTiming.FirstAt("cardsShown") < 0)
			{
				_startTiming.Mark("cardsShown");
			}
			using (_startTiming.Step("registryScanNew"))
			{
				await ReadInstalledAsync(AllItems(), new Dictionary<string, WingetRow>(), new Dictionary<string, WingetRow>());
			}
			_inventoryAvailable = true;
			_cachedReady = HubRound4Logic.CachedUsable(trustOk: true, loaded.Trust.Catalog.ExpiresAt, ApiSigner.UnixNow());
			if (_detailFor != null)
			{
				ShowDetail(_detailFor);
			}
		}
		else
		{
			ApplyHealth();
		}
		Render();
		bool flag = false;
		string ver = "";
		using (_startTiming.Step("wingetWait"))
		{
			(flag, ver) = await wingetTask;
		}
		_wingetChecking = false;
		if (flag != _hasWinget)
		{
			_hasWinget = flag;
			if (_usingSignedCatalog && _catalogModel != null)
			{
				ShowCatalog(_catalogModel);
				await ReadInstalledAsync(AllItems(), new Dictionary<string, WingetRow>(), new Dictionary<string, WingetRow>());
				if (_detailFor != null)
				{
					ShowDetail(_detailFor);
				}
			}
		}
		if (!_hasWinget)
		{
			await ReadInstalledAsync(AllItems(), new Dictionary<string, WingetRow>(), new Dictionary<string, WingetRow>());
			_inventoryAvailable = true;
			_loading = false;
			_cachedReady = false;
			RecoverJobs();
			LoadPoliciesAsync();
			NewPcHubReady();
			SetWingetInfo(L("Máy thiếu công cụ cài của Windows (App Installer). Phần mềm tải thẳng từ nhà phát hành vẫn cài được.", "This PC is missing the Windows install tool (App Installer). Apps downloaded straight from the publisher can still be installed."), (_wingetBootstrapError.Length > 0) ? _wingetBootstrapError : L("Không tìm thấy winget (App Installer).", "winget (App Installer) not found."));
			BuildNav();
			Render();
			LogStartTiming("done");
			return;
		}
		SetWingetInfo(L("Đang đọc phần mềm đã cài…", "Reading installed apps…"), L("winget " + ver + " · tải từ nguồn của nhà phát hành, kiểm mã băm trước khi cài.", "winget " + ver + " · downloads from each publisher's source and checks the hash before installing."));
		string before = InstallStateSig(Picked());
		using (_startTiming.Step("wingetList"))
		{
			await RefreshInstalled();
		}
		if (_agree.IsChecked == true && InstallStateSig(Picked()) != before)
		{
			_agree.IsChecked = false;
		}
		_loading = false;
		_cachedReady = false;
		RecoverJobs();
		LoadPoliciesAsync();
		NewPcHubReady();
		SetWingetInfo(L("Phần mềm chính hãng, đã kiểm tra an toàn trước khi cài.", "Genuine software, safety-checked before installing."));
		BuildNav();
		Render();
		foreach (AppItem item in _apps.Where((AppItem x) => x.Card != null && x.IsInstalled))
		{
			item.IconLoaded = false;
			LoadIcon(item);
		}
		LogStartTiming("done");
	}

	private static string InstallStateSig(IEnumerable<AppItem> pick)
	{
		return string.Join("|", pick.Select((AppItem a) =>
		{
			string id = a.Id;
			string text = (a.HasUpdate ? "u" : (a.IsInstalled ? "i" : "n"));
			return id + ":" + text;
		}).OrderBy((string s) => s, StringComparer.OrdinalIgnoreCase));
	}

	internal async Task RefreshAfterUninstallAsync()
	{
		AppIconFetcher.ResetInstalled();
		_detector.Invalidate();
		AcceptInstalledFingerprintInBackground();
		if (_afterUninstallBusy || _loading || _apps.Count == 0)
		{
			return;
		}
		_afterUninstallBusy = true;
		try
		{
			if (_hasWinget)
			{
				await RefreshInstalled();
			}
			else
			{
				await ReadInstalledAsync(AllItems(), new Dictionary<string, WingetRow>(), new Dictionary<string, WingetRow>());
				_updates = _apps.Where((AppItem a) => a.HasUpdate).ToList();
			}
			BuildNav();
			if (IsUninstall)
			{
				RenderStates();
			}
			else
			{
				Render();
			}
			PaintDetail();
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.afterUninstall", ex);
		}
		finally
		{
			_afterUninstallBusy = false;
		}
	}

	private void ShowCatalog(SoftwareCatalog catalog)
	{
		_usingSignedCatalog = true;
		_catalogModel = catalog;
		using (_startTiming.Step("aiRegister"))
		{
			string aiRev = catalog.Revision.ToString();
			RegisterAiInBackground(() =>
			{
				SemanticSearchService.Instance.Register("hub.catalog", () => ((string Version, IReadOnlyList<SemanticItem> Items))(Version: aiRev, Items: CatalogSemanticSource.Items(catalog)));
			});
		}
		List<CatalogApp> catalog2;
		using (_startTiming.Step("plan"))
		{
			catalog2 = AppCatalog.FromSignedCatalog(catalog, SoftwareCenterService.MachineArch, typeof(InstallHubWindow).Assembly.GetName().Version.ToString(), Environment.OSVersion.Version.Build, _installer, _hasWinget).ToList();
		}
		using (_startTiming.Step("setCatalog"))
		{
			SetCatalog(catalog2);
		}
		using (_startTiming.Step("nav"))
		{
			BuildNav();
		}
		using (_startTiming.Step("extCatalog"))
		{
			ExtCatalogChanged();
		}
		FocusExtIfRequested();
	}

	internal static void RegisterAiInBackground(Action register)
	{
		lock (AiRegGate)
		{
			_aiRegChain = _aiRegChain.ContinueWith((Task _) =>
			{
				try
				{
					register();
				}
				catch (Exception ex)
				{
					Diag.Silent("InstallHub.aiRegister", ex);
				}
			}, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
		}
	}

	private static void WarmInstalledScan()
	{
		try
		{
			InventoryService.Get();
			AppIconFetcher.FindInstalledPerUser("\u0001", null);
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.warmInstalled", ex);
		}
	}

	private async Task RefreshInstalled()
	{
		(List<WingetRow>, ProcResult, bool) tuple = await Task.Run(() => AppCenterService.InstalledCached());
		var (installed, procResult, _) = tuple;
		if (tuple.Item3)
		{
			Diag.Log("InstallHub", "Info", "winget list: dung lai ket qua da luu (registry khong doi)");
		}
		_inventoryAvailable = procResult.Started && !procResult.TimedOut && procResult.ExitCode == 0;
		await ReadInstalledAsync(_apps, AppCatalog.IndexInstalled(installed), new Dictionary<string, WingetRow>());
		_updates = _apps.Where((AppItem a) => a.HasUpdate).ToList();
	}

	private async Task ReadInstalledAsync(IEnumerable<AppItem> items, Dictionary<string, WingetRow> installed, Dictionary<string, WingetRow> updates)
	{
		List<AppItem> snapshot = items.ToList();
		List<(string, string, string, string, HubListLogic.UpdateHold)> list = await Task.Run(() => snapshot.AsParallel().AsOrdered().WithDegreeOfParallelism(HubStartLogic.ScanThreads(Environment.ProcessorCount))
			.Select((AppItem a) =>
			{
				installed.TryGetValue(a.Id, out var value);
				updates.TryGetValue(a.Id, out var value2);
				SoftwareVersion softwareVersion = a.Catalog?.Detection;
				SoftwareDetectResult softwareDetectResult = ((softwareVersion != null) ? _detector.Detect(null, softwareVersion) : null);
				(HubDetectDecision Decision, string Version) tuple2 = HubRound4Logic.Decide(softwareDetectResult, softwareVersion?.Detect);
				HubDetectDecision item = tuple2.Decision;
				string item2 = tuple2.Version;
				(string, string) tuple3 = ((value == null && item != HubDetectDecision.NotInstalled) ? AppIconFetcher.FindInstalled(a.Name, a.Catalog?.Name, Pub(a)) : default((string, string)));
				string text = ((value == null) ? HubRound4Logic.InstalledVersion(item, item2, tuple3.Item2) : ((value.Version.Length > 0) ? value.Version : "?"));
				string item3 = value?.Name ?? tuple3.Item1 ?? a.Name;
				string text2 = value2?.Available ?? value?.Available ?? "";
				string text3;
				if (a.Remote)
				{
					string approvedVersion = a.Catalog.ApprovedVersion;
					if (a.CanInstall && !a.Paused)
					{
						int? num2 = SoftwareDetectLogic.CompareVersions(text, approvedVersion);
						if (num2.HasValue && num2.GetValueOrDefault() < 0)
						{
							text3 = approvedVersion;
							goto IL_0176;
						}
					}
					text3 = "";
					goto IL_0176;
				}
				goto IL_0178;
				IL_0178:
				string item4 = "";
				HubListLogic.UpdateHold item5 = HubListLogic.UpdateHold.None;
				if (text2.Length > 0)
				{
					bool flag = item == HubDetectDecision.Installed;
					bool perUser = (flag ? softwareDetectResult.PerUser : AppIconFetcher.FindInstalledPerUser(a.Name, a.Catalog?.Name, Pub(a)));
					(InstallerType? Type, string Scope, bool Store) tuple4 = ScopeKey(a);
					InstallerType? item6 = tuple4.Type;
					string item7 = tuple4.Scope;
					HubListLogic.UpdateHold updateHold = HubListLogic.HoldUpdate(perUser, item6, item7, flag ? softwareDetectResult.MatchedName : "", a.Name, a.Catalog?.Name);
					if (updateHold != HubListLogic.UpdateHold.None)
					{
						(string Vi, string En) tuple5 = HubListLogic.UpdateHoldText(updateHold);
						string item8 = tuple5.Vi;
						string item9 = tuple5.En;
						item4 = L(item8, item9);
						text2 = "";
						item5 = updateHold;
					}
				}
				return (version: text, name: item3, available: text2, hold: item4, holdKind: item5);
				IL_0176:
				text2 = text3;
				goto IL_0178;
			})
			.ToList());
		for (int num = 0; num < snapshot.Count; num++)
		{
			AppItem appItem = snapshot[num];
			AppItem appItem2 = appItem;
			AppItem appItem3 = appItem;
			AppItem appItem4 = appItem;
			AppItem appItem5 = appItem;
			(string, string, string, string, HubListLogic.UpdateHold) tuple = list[num];
			appItem.Installed = tuple.Item1;
			appItem2.InstalledName = tuple.Item2;
			appItem3.Available = tuple.Item3;
			appItem4.HoldNote = tuple.Item4;
			appItem5.Hold = tuple.Item5;
			appItem.ByWinget = installed.ContainsKey(appItem.Id);
			if (!appItem.Selectable)
			{
				appItem.Selected = false;
			}
		}
		HashSet<AppItem> hashSet = new HashSet<AppItem>(snapshot);
		if (_apps.All(hashSet.Contains))
		{
			_installStale = false;
		}
	}

	private IEnumerable<AppItem> AllItems()
	{
		return _apps.Concat(_updates).Distinct();
	}

	private void BuildNav()
	{
		string keep = _navKey;
		HubNavCounts hubNavCounts = NavCounts();
		_navCountSig = hubNavCounts.Signature;
		int popular = hubNavCounts.Popular;
		if (!_navPicked && keep.Length == 0)
		{
			string chip = HubPrefs?.Get<string>("hub.chip");
			bool flag = chip != null && (chip.Length == 0 || (chip == "*popular" && popular > 0) || (chip.StartsWith("cat:", StringComparison.Ordinal) && _apps.Any((AppItem a) => Listed(a) && "cat:" + a.CategoryKey == chip)));
			if ((!_appsOpen | flag) || popular > 0)
			{
				keep = HubNavLogic.StartKey(_appsOpen, chip, flag, popular > 0);
				_navPicked = true;
			}
		}
		bool flag2 = HubNavLogic.AppsOpen(_appsOpen, keep);
		Thickness indent = new Thickness(8.0, 0.0, 0.0, 0.0);
		List<NavEntry> list = new List<NavEntry>
		{
			new NavEntry
			{
				Header = true,
				Text = L("ỨNG DỤNG", "APPS")
			},
			new NavEntry
			{
				Key = "",
				Icon = "apps",
				Text = L("Tất cả", "All"),
				Count = hubNavCounts.All,
				Chevron = (flag2 ? "▾" : "▸")
			}
		};
		if (flag2)
		{
			if (popular > 0)
			{
				list.Add(new NavEntry
				{
					Key = "*popular",
					Icon = "rocket",
					Text = L("Phổ biến", "Popular"),
					Count = popular,
					Indent = indent
				});
			}
			foreach (IGrouping<string, AppItem> item in from a in _apps.Where(Listed)
				group a by a.CategoryKey)
			{
				list.Add(new NavEntry
				{
					Key = "cat:" + item.Key,
					Icon = CategoryIcon(item.Key + " " + item.First().CategoryEn),
					Text = item.First().Category,
					Count = hubNavCounts.Of(item.Key),
					Indent = indent
				});
			}
		}
		list.Add(ExtNavEntry());
		list.Add(new NavEntry
		{
			Key = "*newpc",
			Icon = "rocket",
			Text = L("Thiết lập máy mới", "New PC setup")
		});
		list.Add(new NavEntry
		{
			Key = "*history",
			Icon = "clock",
			Text = L("Lịch sử cài đặt", "Install history")
		});
		list.Add(new NavEntry
		{
			Key = "*uninstall",
			Icon = "trash",
			Text = L("Gỡ cài đặt", "Uninstall")
		});
		list.Add(new NavEntry
		{
			Header = true,
			Text = L("MICROSOFT OFFICE", "MICROSOFT OFFICE")
		});
		list.Add(new NavEntry
		{
			Key = "*office:0",
			Icon = "sw",
			Text = L("Triển khai Office", "Deploy Office")
		});
		list.Add(new NavEntry
		{
			Key = "*office:1",
			Icon = "tools",
			Text = L("Công cụ Office", "Office tools")
		});
		_nav.ItemsSource = list;
		_syncNav = true;
		try
		{
			_nav.SelectedItem = list.FirstOrDefault((NavEntry i) => !i.Header && i.Key == keep) ?? list.First((NavEntry i) => !i.Header && i.Key == "");
		}
		finally
		{
			_syncNav = false;
		}
		PaintNavBusy();
	}

	private void PaintNavBusy()
	{
		if (!(_nav.ItemsSource is List<NavEntry> list))
		{
			return;
		}
		bool flag = _newPc?.Busy ?? false;
		bool flag2 = _unWiz?.IsRunning ?? false;
		bool flag3 = _office?.IsBusy ?? false;
		foreach (NavEntry item in list)
		{
			if (item.Header)
			{
				continue;
			}
			string busy = "";
			string key = item.Key;
			bool flag4;
			if (key == null || key.Length != 0)
			{
				if (!(key == "*newpc"))
				{
					if (key == "*uninstall")
					{
						flag4 = flag2 || _unBusy;
						if (flag2)
						{
							(int, int) runCounts = _unWiz.RunCounts;
							busy = $"{runCounts.Item1}/{runCounts.Item2}";
						}
					}
					else
					{
						flag4 = flag3 && item.Key.StartsWith("*office", StringComparison.Ordinal);
					}
				}
				else
				{
					flag4 = flag;
				}
			}
			else
			{
				flag4 = AppsBusy && !flag;
				if (flag4)
				{
					busy = $"{Math.Min(_queueDone, _queueTotal)}/{Math.Max(1, _queueTotal)}";
				}
			}
			item.Busy = busy;
			item.IsBusy = flag4;
		}
		if (flag2 || _unBusy)
		{
			PaintStatusBar();
		}
	}

	private void ToggleAppsBranch(bool? open = null)
	{
		bool flag = open ?? (!HubNavLogic.AppsOpen(_appsOpen, _navKey));
		if (flag != _appsOpen || HubNavLogic.AppsOpen(_appsOpen, _navKey) != flag)
		{
			_appsOpen = flag;
			HubPrefs?.Set("hub.nav_open", flag);
			if (!flag && _navKey.Length > 0 && PageKind(_navKey) == "apps")
			{
				GoNav("");
			}
			else
			{
				BuildNav();
			}
		}
	}

	private void OnNav()
	{
		if (!(_nav.SelectedItem is NavEntry navEntry))
		{
			return;
		}
		if (navEntry.Header)
		{
			_nav.SelectedItem = _nav.Items.Cast<NavEntry>().FirstOrDefault((NavEntry i) => !i.Header && i.Key == _navKey);
			return;
		}
		if (navEntry.Key == "*newpc" && navEntry.Key != _navKey && !CanNewPc(tell: false))
		{
			_nav.SelectedItem = _nav.Items.Cast<NavEntry>().FirstOrDefault((NavEntry i) => !i.Header && i.Key == _navKey);
			if (!_syncNav && !_loading)
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					CanNewPc(tell: true);
				}));
			}
			return;
		}
		if (!_syncNav)
		{
			_navPicked = true;
		}
		if (_syncNav && navEntry.Key == _navKey)
		{
			return;
		}
		if (PageKind(navEntry.Key) != PageKind(_navKey) && _query.Text.Length > 0)
		{
			_query.Text = "";
		}
		if (!_syncNav && PageKind(navEntry.Key) == "apps" && PageKind(_navKey) == "apps")
		{
			_step = HubStep.Pick;
		}
		if (!_syncNav && navEntry.Key != _navKey)
		{
			AppTelemetryService.TrackFeature("hub." + PageKind(navEntry.Key));
		}
		_navKey = navEntry.Key;
		if (PageKind(navEntry.Key) == "apps")
		{
			_appsKey = navEntry.Key;
		}
		if (!_syncNav && PageKind(navEntry.Key) == "apps")
		{
			HubPrefs?.Set("hub.chip", navEntry.Key);
		}
		bool isOffice = IsOffice;
		if (isOffice)
		{
			EnsureOffice();
			if (!_syncNav && int.TryParse(navEntry.Key.Substring("*office:".Length), out var result))
			{
				_office?.ShowSection(result);
			}
		}
		_officeWrap.Visibility = ((!isOffice) ? Visibility.Collapsed : Visibility.Visible);
		_appsPage.Visibility = ((isOffice || IsBrowserExt) ? Visibility.Collapsed : Visibility.Visible);
		ShowExtPage(IsBrowserExt);
		System.Windows.Controls.TextBlock queryHint = _queryHint;
		string text;
		if (IsHistory)
		{
			text = L("Tìm trong lịch sử…", "Search the history…");
		}
		else
		{
			text = (IsUninstall ? UninstallSearchHint : L("Tìm trong danh mục…", "Search the catalog…"));
		}
		queryHint.Text = text;
		ShowHistoryPage(IsHistory);
		ShowNewPcPage(IsNewPc);
		ShowUninstallPage(IsUninstall);
		HookUninstallHost();
		if (_wingetCard != null)
		{
			_wingetCard.Visibility = ((isOffice || IsHistory || IsUninstall || IsBrowserExt) ? Visibility.Collapsed : Visibility.Visible);
		}
		SetDockOpen(open: false);
		ApplyDockMode();
		PlaceProgress();
		PaintSteps();
		Render();
	}

	private static string PageKind(string key)
	{
		if (key.Length != 0 && !(key == "*popular") && !key.StartsWith("cat:", StringComparison.Ordinal))
		{
			if (!key.StartsWith("*office", StringComparison.Ordinal))
			{
				return key;
			}
			return "office";
		}
		return "apps";
	}

	private void EnsureOffice()
	{
		if (_office != null)
		{
			return;
		}
		try
		{
			_office = new OfficeManagerWindow(null);
			_officeHost.Content = _office.DetachContent();
			_office.SectionChanged += (int i) =>
			{
				string key = "*office:" + i;
				if (_nav.ItemsSource is List<NavEntry> source)
				{
					NavEntry navEntry = source.FirstOrDefault((NavEntry n) => n.Key == key);
					if (navEntry != null && _nav.SelectedItem != navEntry)
					{
						_syncNav = true;
						try
						{
							_nav.SelectedItem = navEntry;
						}
						finally
						{
							_syncNav = false;
						}
					}
				}
			};
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Error", "office", ex);
			_officeHost.Content = Muted(new System.Windows.Controls.TextBlock
			{
				Text = L("Không mở được phần Microsoft Office. Đóng rồi mở lại cửa sổ này; chi tiết lỗi đã ghi vào nhật ký chẩn đoán.", "Could not open the Microsoft Office section. Close and reopen this window; the error details were written to the diagnostic log."),
				Margin = new Thickness(24.0),
				TextWrapping = TextWrapping.Wrap
			});
		}
	}

	private bool Listed(AppItem a)
	{
		return HubCountLogic.Listed(a.Paused, a.IsInstalled, _query.Text.Trim().Length > 0);
	}

	private static HubCountRow CountRow(AppItem a)
	{
		return new HubCountRow(a.CategoryKey, a.Package?.Popular ?? false, a.Paused, a.IsInstalled, a.HasUpdate);
	}

	private HubNavCounts NavCounts()
	{
		return HubCountLogic.Nav(_apps.Select(CountRow), _query.Text.Trim().Length > 0);
	}

	private IEnumerable<AppItem> InGroup()
	{
		object source;
		if (_navKey.Length != 0 && !IsOffice)
		{
			source = ((_navKey == "*popular") ? _apps.Where((AppItem a) => a.Package?.Popular ?? false) : _apps.Where((AppItem a) => "cat:" + a.CategoryKey == _navKey));
		}
		else
		{
			IEnumerable<AppItem> apps = _apps;
			source = apps;
		}
		return ((IEnumerable<AppItem>)source).Where(Listed);
	}

	private static bool MatchStatus(AppItem a, string status)
	{
		return HubWorkLogic.MatchStatus(status, a.IsInstalled, a.HasUpdate);
	}

	private IEnumerable<AppItem> Visible()
	{
		if (IsHistory || IsUninstall)
		{
			return Enumerable.Empty<AppItem>();
		}
		return from a in Filtered()
			where MatchStatus(a, _status)
			select a;
	}

	private IEnumerable<AppItem> Filtered()
	{
		IEnumerable<AppItem> enumerable = from a in InGroup()
			where HubListLogic.LicenseMatch(a.Package?.License ?? LicenseLabel.Unknown, _lic)
			select a;
		string q = _query.Text.Trim();
		if (q.Length > 0)
		{
			IReadOnlyList<string> ai = AiHits(q);
			enumerable = enumerable.Where((AppItem a) => TextMatch(a, q) || SemanticRank.AiOrder(ai, AiKey(a)) != int.MaxValue);
		}
		return enumerable;
	}

	private static string AiKey(AppItem a)
	{
		string text = a.Package?.Slug;
		if (text == null || text.Length <= 0)
		{
			return a.Id;
		}
		return text;
	}

	private static bool TextMatch(AppItem a, string q)
	{
		return HubSearchLogic.Matches(q, a.Id, a.Name, a.Catalog, a.Package?.Publisher, (a.Package == null) ? null : (a.Package.DescriptionVi + " " + a.Package.DescriptionEn));
	}

	private IReadOnlyList<string> AiHits(string q)
	{
		return AiResult(q)?.Hits;
	}

	private AiResult AiResult(string q)
	{
		return SemanticSearchService.Instance.Result("hub.catalog", q, () =>
		{
			if (_query.Text.Trim() == q && !IsUninstall && !IsHistory)
			{
				Render();
			}
		});
	}

	private void Render()
	{
		PaintPending();
		if (IsOffice)
		{
			_pageTitle.Text = PageTitle((_nav.SelectedItem as NavEntry)?.Text ?? "Microsoft Office");
			_pageSub.Text = L("Công cụ chính thức của Microsoft. CA05 không cung cấp giấy phép, không kích hoạt.", "Microsoft's official tools. CA05 does not provide a license or activate Office.");
			return;
		}
		if (IsNewPc)
		{
			RenderNewPcPage();
			return;
		}
		if (IsBrowserExt)
		{
			RenderExtPage();
			return;
		}
		if (IsUninstall)
		{
			RenderUninstallPage();
			return;
		}
		if (IsHistory)
		{
			_pageTitle.Text = PageTitle(L("Lịch sử cài đặt", "Install history"));
			_pageSub.Text = L("Các lần cài, cập nhật, gỡ gần đây.", "Recent installs, updates and uninstalls.");
			ClearGrid();
			PaintHistory();
			RenderStates();
			return;
		}
		_aiOnly.Clear();
		IEnumerable<AppItem> source = Visible();
		List<AppItem> list = (_sort.SelectedIndex switch
		{
			1 => (IEnumerable<AppItem>)source.OrderBy((AppItem a) => a.Name, StringComparer.CurrentCultureIgnoreCase), 
			2 => source.OrderByDescending((AppItem a) => a.Name, StringComparer.CurrentCultureIgnoreCase), 
			_ => source.OrderBy((AppItem a) => (!a.HasUpdate) ? ((!a.IsInstalled) ? 1 : 2) : 0).ThenBy((AppItem a) => a.Name, StringComparer.CurrentCultureIgnoreCase), 
		}).ToList();
		if (_query.Text.Trim().Length > 0)
		{
			list = BlendSearch(list, _query.Text.Trim());
		}
		NavEntry navEntry = _nav.SelectedItem as NavEntry;
		_pageTitle.Text = PageTitle((_navKey.Length == 0) ? L("Tất cả ứng dụng", "All apps") : (navEntry?.Text ?? ""));
		PaintBanner();
		_pageSub.Text = ((_status == "upd") ? L("Ứng dụng trên máy có bản mới. Chọn rồi bấm Cập nhật.", "Apps on this PC with a newer version. Select them and press Update.") : L($"Phần mềm chính hãng, đã kiểm tra an toàn · {Enumerable.Count(_apps, Listed)} ứng dụng", $"Genuine software, safety-checked · {Enumerable.Count(_apps, Listed)} apps"));
		_shownList = list;
		FitGridMode();
		_grid.SetSource(list.Count, (int i) =>
		{
			AppItem appItem = _shownList[i];
			return appItem.Card ?? (appItem.Card = (_shownList[i].Special ? BuildSpecialCard(_shownList[i]) : (GridView ? BuildGridCard(_shownList[i]) : BuildCard(_shownList[i]))));
		}, (int i) =>
		{
			PaintCard(_shownList[i]);
		});
		bool flag = list.Count == 0;
		_emptyBox.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		_btnStore.Visibility = ((!flag || _hasWinget || _loading || !_usingSignedCatalog) ? Visibility.Collapsed : Visibility.Visible);
		string text = _query.Text.Trim();
		_btnRetryLoad.Visibility = ((!flag || _loading || _usingSignedCatalog) ? Visibility.Collapsed : Visibility.Visible);
		_btnClearSearch.Visibility = ((!flag || !_usingSignedCatalog || _apps.Count <= 0 || text.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
		_btnSearchAll.Visibility = ((_btnClearSearch.Visibility != Visibility.Visible || string.IsNullOrEmpty(_navKey) || !(PageKind(_navKey) == "apps")) ? Visibility.Collapsed : Visibility.Visible);
		if (_loading && _apps.Count == 0)
		{
			_emptyText.Text = L("Đang tải danh mục phần mềm đã duyệt…", "Loading the approved software catalog…");
		}
		else if (!_usingSignedCatalog)
		{
			_emptyText.Text = L("Chưa tải được danh sách phần mềm (cần mạng). Kiểm tra kết nối rồi bấm Thử lại.\nMục Gỡ cài đặt và Microsoft Office ở menu trái vẫn dùng được.", "Could not load the app list (internet required). Check the connection, then press Try again.\nUninstall and Microsoft Office in the left menu still work.");
		}
		else if (flag && _apps.Count == 0 && !_hasWinget)
		{
			_emptyText.Text = L("Máy thiếu công cụ cài của Windows (App Installer) nên một số ứng dụng chưa cài được. Bấm nút dưới để cài App Installer từ Microsoft Store, rồi mở lại cửa sổ này.", "This PC is missing the Windows install tool (App Installer), so some apps cannot be installed. Press the button below to get App Installer from the Microsoft Store, then reopen this window.");
		}
		else if (flag)
		{
			System.Windows.Controls.TextBlock emptyText = _emptyText;
			emptyText.Text = HubRound4Logic.EmptyKind(text, _status) switch
			{
				HubEmptyKind.NoResults => L("Không tìm thấy “" + text + "”.", "No results for “" + text + "”."), 
				HubEmptyKind.AllUpToDate => L("Mọi ứng dụng đều đã là bản mới nhất.", "All apps are up to date."), 
				_ => L("Không có ứng dụng nào khớp.", "No matching apps."), 
			};
		}
		RenderStates();
	}

	private Border BuildCard(AppItem a)
	{
		bool compact = _compact;
		double num = (compact ? 38 : 48);
		Border border = (a.Avatar = new Border
		{
			Width = num,
			Height = num,
			CornerRadius = new CornerRadius(compact ? 9 : 12),
			Margin = new Thickness(0.0, 0.0, compact ? 10 : 14, 0.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = (compact ? VerticalAlignment.Center : VerticalAlignment.Top)
		});
		PutIcon(border, a.Icon ?? DefaultAppIcon, 0.7);
		HorizontalAlignment horizontalAlignment = HorizontalAlignment.Left;
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 26.0, 0.0),
			VerticalAlignment = (compact ? VerticalAlignment.Center : VerticalAlignment.Top)
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = a.Name,
			FontSize = (compact ? 13.5 : 15.0),
			FontWeight = (compact ? FontWeights.SemiBold : FontWeights.Bold),
			TextWrapping = TextWrapping.Wrap,
			TextTrimming = TextTrimming.CharacterEllipsis,
			MaxHeight = (compact ? 19 : 42),
			HorizontalAlignment = horizontalAlignment
		});
		string text = a.Catalog?.ApprovedVersion ?? "";
		string text2;
		if (compact)
		{
			text2 = a.Category;
		}
		else if (a.Publisher.Length > 0 && text.Length > 0)
		{
			text2 = L(a.Publisher + " · Phiên bản " + V(text), a.Publisher + " · Version " + V(text));
		}
		else if (text.Length > 0)
		{
			text2 = L("Phiên bản " + V(text), "Version " + V(text));
		}
		else
		{
			text2 = ((a.Publisher.Length > 0) ? a.Publisher : a.Category);
		}
		a.Sub = new System.Windows.Controls.TextBlock
		{
			FontSize = 12.5,
			TextWrapping = (compact ? TextWrapping.NoWrap : TextWrapping.Wrap),
			MaxHeight = (compact ? double.PositiveInfinity : 36.0),
			TextTrimming = TextTrimming.CharacterEllipsis,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0),
			HorizontalAlignment = horizontalAlignment,
			Text = text2,
			Visibility = (compact ? Visibility.Collapsed : Visibility.Visible)
		};
		a.Sub.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubSubTextBrush");
		stackPanel.Children.Add(a.Sub);
		if (!compact)
		{
			string text3 = Description(a);
			if (text3 != null && text3.Length > 0)
			{
				System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
				{
					Text = text3,
					FontSize = 12.5,
					TextWrapping = TextWrapping.NoWrap,
					TextTrimming = TextTrimming.CharacterEllipsis,
					Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
					HorizontalAlignment = horizontalAlignment,
					ToolTip = text3
				};
				textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextBrush");
				stackPanel.Children.Add(textBlock);
			}
		}
		a.Status = new System.Windows.Controls.TextBlock
		{
			TextTrimming = TextTrimming.CharacterEllipsis,
			TextAlignment = TextAlignment.Left
		};
		a.Chip = PillBox(a.Status);
		a.Chip.HorizontalAlignment = horizontalAlignment;
		a.Chip.Margin = new Thickness(0.0, compact ? 3 : 6, 0.0, 0.0);
		a.Chip.Padding = new Thickness(8.0, 2.0, 8.0, 3.0);
		stackPanel.Children.Add(a.Chip);
		a.AiTag = AiLook.SuggestionTag();
		a.AiTag.Margin = new Thickness(0.0, 5.0, 0.0, 0.0);
		a.AiTag.Visibility = ((!_aiOnly.Contains(a)) ? Visibility.Collapsed : Visibility.Visible);
		stackPanel.Children.Add(a.AiTag);
		System.Windows.Controls.TextBlock textBlock2 = PolicyTag(a);
		textBlock2.HorizontalAlignment = horizontalAlignment;
		stackPanel.Children.Add(textBlock2);
		if (a.NeedsClick)
		{
			Border border2 = NeedsClickTag();
			border2.HorizontalAlignment = horizontalAlignment;
			stackPanel.Children.Add(border2);
		}
		if (a.HwMismatch)
		{
			Border border3 = HwVendorTag(a);
			border3.HorizontalAlignment = horizontalAlignment;
			stackPanel.Children.Add(border3);
		}
		a.Bar = new ProgressBar
		{
			Height = 4.0,
			Maximum = 100.0,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed
		};
		a.Bar.SetResourceReference(Control.ForegroundProperty, "HubAccentBrush");
		stackPanel.Children.Add(a.Bar);
		a.CardAct = new System.Windows.Controls.Button
		{
			FontSize = 12.5,
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			Margin = new Thickness(0.0, 5.0, 0.0, 0.0),
			HorizontalAlignment = horizontalAlignment,
			Visibility = Visibility.Collapsed
		};
		a.CardAct.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		a.CardAct.Click += (object _, RoutedEventArgs e) =>
		{
			e.Handled = true;
			CardAction(a);
		};
		stackPanel.Children.Add(a.CardAct);
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(border);
		grid.Children.Add(stackPanel);
		if (!compact)
		{
			FrameworkElement element = CardFoot(a);
			Grid.SetRow(element, 1);
			Grid.SetColumnSpan(element, 2);
			grid.Children.Add(element);
		}
		PickCard pickCard = new PickCard
		{
			Width = 370.0,
			MinHeight = (compact ? 62 : 132),
			Child = grid,
			ToolTip = a.Name + "\n" + a.Id
		};
		Thickness pad = (pickCard.Padding = new Thickness(16.0, 14.0, 16.0, 12.0));
		pickCard.Pad = pad;
		Border border4 = pickCard.MakeTick();
		a.Tick = border4.Child;
		grid.Children.Add(border4);
		a.Hero = null;
		a.HeroImg = null;
		return WireCard(a, pickCard);
	}

	private PickCard WireCard(AppItem a, PickCard card)
	{
		card.IsOn = () => a.Selected && a.Selectable;
		card.CanToggle = CanToggle;
		card.Toggle = Toggle;
		AutomationProperties.SetName(card, a.Name);
		card.ContextMenuOpening += (object _, ContextMenuEventArgs __) =>
		{
			card.ContextMenu = CardMenu(a);
		};
		card.ContextMenu = new ContextMenu();
		card.KeyDown += (object _, KeyEventArgs e) =>
		{
			bool flag = e.OriginalSource != card;
			if (!flag)
			{
				Key key = e.Key;
				bool flag2 = ((key == Key.Return || key == Key.Space) ? true : false);
				flag = !flag2;
			}
			if (!flag && CanToggle())
			{
				Toggle();
				e.Handled = true;
			}
		};
		card.GotKeyboardFocus += (object _, KeyboardFocusChangedEventArgs __) =>
		{
			PaintCard(a);
			ShowDetail(a);
		};
		card.LostKeyboardFocus += (object _, KeyboardFocusChangedEventArgs __) =>
		{
			PaintCard(a);
		};
		card.MouseLeftButtonDown += (object _, MouseButtonEventArgs __) =>
		{
			card.Focus();
		};
		LoadIcon(a);
		card.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
		{
			for (FrameworkContentElement frameworkContentElement = e.OriginalSource as FrameworkContentElement; frameworkContentElement != null; frameworkContentElement = frameworkContentElement.Parent as FrameworkContentElement)
			{
				if (frameworkContentElement is Hyperlink)
				{
					return;
				}
			}
			if (!_queue.Contains(a) && a.State != ItemState.Running)
			{
				if (!a.Selectable)
				{
					ShowDetail(a);
					SetDockOpen(open: true);
				}
				else
				{
					a.Selected = !a.Selected;
					ForgetDetailIfUnpicked(a);
					RenderStates();
				}
			}
		};
		card.MouseEnter += (object _, MouseEventArgs __) =>
		{
			if (a.Selectable && !a.Selected)
			{
				card.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
			}
		};
		card.MouseLeave += (object _, MouseEventArgs __) =>
		{
			PaintCard(a);
		};
		return card;
		bool CanToggle()
		{
			if (a.Selectable)
			{
				return !_queue.Contains(a);
			}
			return false;
		}
		void Toggle()
		{
			if (CanToggle())
			{
				a.Selected = !a.Selected;
				ForgetDetailIfUnpicked(a);
				RenderStates();
			}
		}
	}

	private FrameworkElement CardFoot(AppItem a)
	{
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
			LastChildFill = false
		};
		Hyperlink hyperlink = new Hyperlink(new Run(L("Chi tiết", "Details")))
		{
			TextDecorations = null,
			FontWeight = FontWeights.SemiBold
		};
		hyperlink.SetResourceReference(TextElement.ForegroundProperty, "HubAccentTextBrush");
		hyperlink.Click += (object _, RoutedEventArgs __) =>
		{
			ShowDetail(a);
			SetDockOpen(open: true);
		};
		System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
		{
			Inlines = { (Inline)hyperlink },
			FontSize = 13.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		AutomationProperties.SetName(hyperlink, L("Chi tiết " + a.Name, a.Name + " details"));
		DockPanel.SetDock(element, Dock.Right);
		dockPanel.Children.Add(element);
		LicenseLabel licenseLabel = a.Package?.License ?? LicenseLabel.Unknown;
		if (licenseLabel != LicenseLabel.Unknown)
		{
			Border element2 = WizardLook.Pill(SoftwareCenterText.License(licenseLabel), "HubPillNeutralBg", "HubPillNeutralFg");
			DockPanel.SetDock(element2, Dock.Left);
			dockPanel.Children.Add(element2);
		}
		return dockPanel;
	}

	private void ForgetDetailIfUnpicked(AppItem a)
	{
		if (!a.Selected && _detailFor == a)
		{
			_detailFor = null;
			PaintDetail();
		}
	}

	private void RenderStates()
	{
		foreach (AppItem item in from x in AllItems()
			where x.Card != null
			select x)
		{
			PaintCard(item);
		}
		List<AppItem> list = Picked();
		PrefetchTerms();
		PaintSelection();
		PaintAdminWarns();
		int num = Enumerable.Count(list, (AppItem a) => a.HasUpdate);
		int num2 = Enumerable.Count(list, (AppItem a) => a.IsInstalled && !a.HasUpdate);
		int num3 = Enumerable.Count(list, (AppItem a) => a.Catalog?.Interactive ?? false);
		bool flag = _running != null || _queue.Count > 0;
		int count = list.Count;
		int count2 = PopularPick().Count;
		_btnPopular.Content = L($"⚡ Chọn bộ phổ biến ({count2} app)", $"⚡ Select popular set ({count2} apps)");
		_btnPopular.Visibility = ((count2 <= 0 || flag || count != 0) ? Visibility.Collapsed : Visibility.Visible);
		System.Windows.Controls.Button btnGo = _btnGo;
		string content;
		if (count != 0)
		{
			if (num == count)
			{
				content = L($"Cập nhật {count} ứng dụng", (count == 1) ? "Update 1 app" : $"Update {count} apps");
			}
			else
			{
				content = ((num2 == count) ? L($"Cài lại {count} ứng dụng", (count == 1) ? "Reinstall 1 app" : $"Reinstall {count} apps") : L($"Cài {count} ứng dụng", (count == 1) ? "Install 1 app" : $"Install {count} apps"));
			}
		}
		else
		{
			content = L("Chọn ứng dụng để cài", "Select apps to install");
		}
		btnGo.Content = content;
		System.Windows.Controls.Button btnGo2 = _btnGo;
		string glyph;
		if (count != 0)
		{
			if (num == count)
			{
				glyph = "\ue895";
			}
			else
			{
				glyph = ((num2 == count) ? "\ue777" : "\ue896");
			}
		}
		else
		{
			glyph = null;
		}
		ActionGlyph.Set(btnGo2, glyph);
		bool flag2 = HubListLogic.Conflict(startingOffice: false, flag, _office?.IsBusy ?? false) == HubConflict.OfficeBusy;
		bool flag3 = Consented(list) && !LoadBlocks && !flag2;
		_btnGo.IsEnabled = flag3;
		System.Windows.Controls.Button btnGo3 = _btnGo;
		object toolTip;
		if (flag2)
		{
			toolTip = OfficeWaitText;
		}
		else if (count != 0)
		{
			if (TermsPending(list))
			{
				toolTip = L("Đang đọc điều khoản của các gói đã chọn…", "Reading the terms of the selected packages…");
			}
			else
			{
				toolTip = ((!flag3) ? L("Tick ô “Tôi đồng ý” ở trên để bật nút Cài.", "Tick “I accept” above to enable Install.") : null);
			}
		}
		else
		{
			toolTip = L("Chọn ứng dụng trước.", "Select apps first.");
		}
		btnGo3.ToolTip = toolTip;
		ToolTipService.SetShowOnDisabled(_btnGo, value: true);
		_btnClear.IsEnabled = count > 0;
		int num4 = Enumerable.Count(list, (AppItem a) => a.IsInstalled);
		_btnRemove.Visibility = ((!(_status == "inst")) ? Visibility.Collapsed : Visibility.Visible);
		_btnRemove.Content = ((num4 == 0) ? L("Gỡ sạch", "Uninstall") : L($"Gỡ sạch ({num4})", $"Uninstall ({num4})"));
		_btnRemove.IsEnabled = num4 > 0 && !LoadBlocks;
		_btnSelectAll.IsEnabled = Visible().Any((AppItem a) => a.Selectable && !a.Selected && (!a.IsInstalled || a.HasUpdate));
		int num5 = HiddenPicked(list);
		System.Windows.Controls.TextBlock selInfo = _selInfo;
		string text;
		if (flag2)
		{
			text = OfficeWaitText;
		}
		else if (LoadBlocks)
		{
			text = L("Đang đọc ứng dụng đã cài…", "Reading installed apps…");
		}
		else if (count != 0)
		{
			text = L($"Đã chọn {count}", $"{count} selected") + ((num > 0) ? L($" · {num} cập nhật", $" · {num} updates") : "") + ((num3 > 0) ? L($" · {num3} cần bạn thao tác", $" · {num3} need your input") : "") + ((num5 > 0) ? L($" · {num5} đang ẩn do bộ lọc", $" · {num5} hidden by filters") : "");
		}
		else
		{
			text = (flag ? L("Có thể chọn thêm ứng dụng; chúng sẽ cài sau các mục đang chờ.", "You can select more apps; they install after the waiting ones.") : L("Chưa chọn ứng dụng nào.", "No apps selected."));
		}
		selInfo.Text = text;
		PaintPickBar(list, flag);
		if (_step == HubStep.Review && count == 0 && !LoadBlocks)
		{
			SetStep(HubStep.Pick);
		}
		BuildNavCountsLight();
		PaintDock();
		PaintStatusBar();
	}

	private int HiddenPicked(List<AppItem> sel)
	{
		if (IsOffice)
		{
			return 0;
		}
		HashSet<AppItem> shown = new HashSet<AppItem>(Visible());
		return Enumerable.Count(sel, (AppItem a) => !shown.Contains(a));
	}

	private void PaintCard(AppItem a)
	{
		if (!(a.Card is PickCard pickCard) || a.Special)
		{
			return;
		}
		if (a.AiTag != null)
		{
			a.AiTag.Visibility = ((!_aiOnly.Contains(a)) ? Visibility.Collapsed : Visibility.Visible);
		}
		bool flag = a.Selected && a.Selectable;
		bool flag2 = _queue.Contains(a) || a.State == ItemState.Running;
		pickCard.PaintFrame(flag, a.State == ItemState.Running, flag && !flag2);
		pickCard.Cursor = ((a.Selectable && !flag2) ? Cursors.Hand : Cursors.Arrow);
		string text = ((a.Selectable || a.State != ItemState.Idle || LoadBlocks || (_wingetChecking && !a.Direct)) ? null : BlockReason(a));
		pickCard.Opacity = ((text != null) ? 0.72 : 1.0);
		string text2 = "TextMutedBrush";
		string text3 = "";
		bool flag3 = false;
		a.Bar.Visibility = Visibility.Collapsed;
		int num;
		string text4;
		System.Windows.Controls.TextBlock status;
		switch (a.State)
		{
		case ItemState.Queued:
		{
			System.Windows.Controls.TextBlock status3 = a.Status;
			string text9;
			if (a.Remove)
			{
				text9 = L("Chờ gỡ…", "Waiting to uninstall…");
			}
			else if (a.Reinstall)
			{
				text9 = L("Chờ cài lại…", "Waiting to reinstall…");
			}
			else
			{
				text9 = ((a.Action == WingetAction.Upgrade) ? L("Chờ cập nhật…", "Waiting to update…") : L("Chờ cài…", "Waiting to install…"));
			}
			status3.Text = text9;
			text2 = "HubAccentTextBrush";
			text3 = "HubAccentSoftBrush";
			break;
		}
		case ItemState.Running:
		{
			WingetProgress progress = a.Progress;
			a.Bar.Visibility = Visibility.Visible;
			a.Bar.IsIndeterminate = !progress.Percent.HasValue;
			a.Bar.Value = progress.Percent.GetValueOrDefault();
			status = a.Status;
			string text5;
			if (a.GateNote.Length > 0)
			{
				text5 = a.GateNote;
			}
			else
			{
				string text6;
				if (a.Uninstalling)
				{
					text6 = (a.Remove ? L("Đang gỡ… (nếu hiện cửa sổ trình gỡ, làm theo cửa sổ đó)", "Uninstalling… (if an uninstaller window appears, follow it)") : L("Đang gỡ bản cũ… (làm theo cửa sổ trình gỡ)", "Removing the old copy… (follow the uninstaller window)"));
				}
				else
				{
					string text7;
					switch (progress.Phase)
					{
					case WingetPhase.Downloading:
					{
						double? percent = progress.Percent;
						if (percent.HasValue)
						{
							double valueOrDefault2 = percent.GetValueOrDefault();
							if (progress.BytesTotal > 0)
							{
								text7 = L($"Đang tải {valueOrDefault2:0}% · {Size(progress.BytesDone)} / {Size(progress.BytesTotal)}", $"Downloading {valueOrDefault2:0}% · {Size(progress.BytesDone)} / {Size(progress.BytesTotal)}");
								break;
							}
						}
						percent = progress.Percent;
						if (percent.HasValue)
						{
							double valueOrDefault3 = percent.GetValueOrDefault();
							text7 = L($"Đang tải {valueOrDefault3:0}%", $"Downloading {valueOrDefault3:0}%");
						}
						else
						{
							text7 = L("Đang tải…", "Downloading…");
						}
						break;
					}
					case WingetPhase.Installing:
					{
						double? percent = progress.Percent;
						if (percent.HasValue)
						{
							double valueOrDefault = percent.GetValueOrDefault();
							text7 = L($"Đang cài {valueOrDefault:0}%", $"Installing {valueOrDefault:0}%");
						}
						else
						{
							text7 = L("Đang cài… (trình cài không báo %)", "Installing… (installer reports no %)");
						}
						break;
					}
					default:
						text7 = L("Đang chuẩn bị…", "Preparing…");
						break;
					}
					text6 = text7;
				}
				text5 = text6;
			}
			status.Text = text5;
			text2 = "HubAccentTextBrush";
			text3 = "HubAccentSoftBrush";
			flag3 = true;
			break;
		}
		case ItemState.Done:
		{
			System.Windows.Controls.TextBlock status2 = a.Status;
			string text8;
			if (a.BgPending)
			{
				text8 = "● " + L(HubListLogic.BackgroundShort.Vi, HubListLogic.BackgroundShort.En);
			}
			else
			{
				text8 = ((a.Unverified && !a.ResultOk) ? ("● " + L("Chưa xác minh được", "Not verified")) : a.Result);
			}
			status2.Text = text8;
			if (!a.HwSkip)
			{
				num = (a.BgPending ? 1 : 0);
				if (num == 0)
				{
					text4 = (a.ResultOk ? "HubPillOkFg" : "WarnBrush");
					goto IL_059f;
				}
			}
			else
			{
				num = 1;
			}
			text4 = "HubPillNeutralFg";
			goto IL_059f;
		}
		case ItemState.Failed:
		{
			a.Status.Text = a.Result;
			flag3 = true;
			bool flag4 = HubListLogic.IsCancelExit(a.ExitCode);
			text2 = (flag4 ? "HubPillNeutralFg" : "ErrBrush");
			text3 = (flag4 ? "HubPillNeutralBg" : "ErrBgBrush");
			break;
		}
		default:
			{
				a.Status.Text = text ?? (a.HasUpdate ? L("Có bản mới " + a.Available, "Update " + a.Available) : (a.IsInstalled ? L("● Đã cài " + a.Installed, "● Installed " + a.Installed) : ((!_inventoryAvailable) ? L("Chưa rõ", "Unknown") : L("Chưa cài", "Not installed"))));
				if (text != null)
				{
					text2 = "TextMutedBrush";
					text3 = "Surface2Brush";
					flag3 = true;
				}
				else if (a.HasUpdate)
				{
					text2 = "WarnBrush";
					text3 = "WarnBgBrush";
					a.Status.Text = "● " + a.Status.Text;
				}
				else if (a.IsInstalled)
				{
					text2 = "HubPillOkFg";
					text3 = "HubPillOkBg";
				}
				else
				{
					text2 = "HubPillNeutralFg";
					text3 = "HubPillNeutralBg";
				}
				break;
			}
			IL_059f:
			text2 = text4;
			if (num != 0)
			{
				text3 = "HubPillNeutralBg";
			}
			else
			{
				text3 = (a.ResultOk ? "HubPillOkBg" : "WarnBgBrush");
			}
			flag3 = true;
			break;
		}
		a.Status.TextWrapping = ((!flag3) ? TextWrapping.NoWrap : TextWrapping.Wrap);
		a.Status.MaxHeight = (flag3 ? 33.599999999999994 : double.PositiveInfinity);
		status = a.Status;
		ItemState state = a.State;
		bool flag5 = (uint)(state - 3) <= 1u;
		status.ToolTip = (flag5 ? a.Result : (text ?? (a.HasUpdate ? L("Đang dùng " + a.Installed + " · bản mới " + a.Available, "Current " + a.Installed + " · new " + a.Available) : ((a.IsInstalled && a.HoldNote.Length > 0) ? a.HoldNote : null))));
		a.Status.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, text2);
		if (text3.Length > 0)
		{
			a.Chip.SetResourceReference(Border.BackgroundProperty, text3);
		}
		else
		{
			a.Chip.Background = Brushes.Transparent;
		}
		bool flag6 = a.State == ItemState.Idle && text == null && !a.HasUpdate && !a.IsInstalled && _inventoryAvailable;
		a.Chip.Visibility = ((flag6 || string.IsNullOrEmpty(a.Status.Text)) ? Visibility.Collapsed : Visibility.Visible);
		if (_compact && a.Hero == null)
		{
			a.Sub.Visibility = ((a.Chip.Visibility == Visibility.Visible) ? Visibility.Collapsed : Visibility.Visible);
		}
		string text10;
		if (a.State == ItemState.Queued && !a.Remove)
		{
			text10 = L("Bỏ khỏi hàng đợi", "Remove from queue");
		}
		else if (a.State == ItemState.Failed || (a.State == ItemState.Done && !a.ResultOk))
		{
			text10 = L("Xem cách xử lý", "See how to fix");
		}
		else
		{
			text10 = ((text != null && a.Site.Length > 0) ? L("Trang chính thức", "Official website") : null);
		}
		a.CardAct.Content = text10;
		a.CardAct.Visibility = ((text10 == null) ? Visibility.Collapsed : Visibility.Visible);
		AutomationProperties.SetHelpText(pickCard, string.IsNullOrEmpty(a.Status.Text) ? a.Category : (a.Category + " · " + a.Status.Text));
		PaintPolicy(a);
		if (a.Hero != null)
		{
			PaintGridTick(pickCard, flag, flag2, a.Selectable);
		}
		pickCard.NotifyToggle();
	}

	private void CardAction(AppItem a)
	{
		if (a.State == ItemState.Queued && !a.Remove)
		{
			Dequeue(a);
		}
		else if (a.State == ItemState.Failed || (a.State == ItemState.Done && !a.ResultOk))
		{
			ShowFailInDock(a);
		}
		else if (a.Selectable && a.IsInstalled && BlockReason(a) == null)
		{
			a.Selected = true;
			RenderStates();
		}
		else
		{
			OpenSite(a);
		}
	}

	private void Dequeue(AppItem a)
	{
		if (a.State != ItemState.Queued)
		{
			return;
		}
		List<AppItem> list = _queue.Where((AppItem x) => x != a).ToList();
		_queue.Clear();
		foreach (AppItem item in list)
		{
			_queue.Enqueue(item);
		}
		a.State = ItemState.Idle;
		_queueTotal = Math.Max(0, _queueTotal - 1);
		_batch.Remove(a);
		JobFinish(a);
		RenderStates();
		UpdateOverall();
	}

	private void OpenSite(AppItem a)
	{
		if (a.Site.Length == 0)
		{
			return;
		}
		try
		{
			SoftwareCenterService.OpenUrl(a.Site);
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Error", "homepage", ex);
			AppDialog.Show(this, L("Không mở được trang chính thức.", "Could not open the official website."), Title, System.Windows.MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private void OpenBuy(string url)
	{
		if (!BuyLinkLogic.IsAllowedUrl(url))
		{
			return;
		}
		try
		{
			SoftwareCenterService.OpenUrl(url);
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Error", "buy", ex);
			AppDialog.Show(this, L("Không mở được trang mua.", "Could not open the purchase page."), Title, System.Windows.MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private string BlockReason(AppItem a)
	{
		if (a.Selectable)
		{
			return null;
		}
		if (a.Paused)
		{
			return L("Tạm ngừng — link tải đang lỗi, tự mở lại khi sửa xong", "Paused — the download link is broken; it reopens automatically once fixed");
		}
		CatalogApp catalog = a.Catalog;
		string text = BlockerText(catalog);
		if (text != null)
		{
			return text;
		}
		return HubListLogic.Block(a.Remote, (object)catalog != null && catalog.ApprovedVersion.Length > 0, ApiSigner.UnixNow() >= (catalog?.ExpiresAt ?? 0), a.Direct, _hasWinget) switch
		{
			HubBlock.Expired => L("Không cài được: danh mục đã hết hạn — mở lại cửa sổ khi có mạng", "Can't install: the catalog expired — reopen this window when online"), 
			HubBlock.NeedsWinget => L("Không cài được: máy thiếu công cụ cài của Windows (App Installer)", "Can't install: this PC is missing the Windows install tool (App Installer)"), 
			HubBlock.OfficialOnly => L("CA05 chỉ mở trang chính thức cho phần mềm này — tải và cài từ nhà phát hành", "CA05 only opens the official website for this app — download and install it from the publisher"), 
			_ => null, 
		};
	}

	private static string BlockerText(CatalogApp c)
	{
		if (c == null)
		{
			return null;
		}
		switch (c.Blocker)
		{
		case InstallBlocker.OsTooOld:
		{
			int build = Environment.OSVersion.Version.Build;
			return L($"Không cài được: cần Windows build {c.MinOsBuild} trở lên (máy này: build {build})", $"Can't install: needs Windows build {c.MinOsBuild} or later (this PC: build {build})");
		}
		case InstallBlocker.WrongArch:
		{
			string text = AppCatalog.ArchName(SoftwareCenterService.MachineArch);
			return L("Không cài được: chỉ có bản " + c.Arches + ", máy này là " + text, "Can't install: only " + c.Arches + " builds, this PC is " + text);
		}
		case InstallBlocker.ClientTooOld:
			return L("Không cài được: cần cập nhật CA05 lên bản mới hơn", "Can't install: update CA05 to a newer version");
		default:
			return null;
		}
	}

	private static Border NeedsClickTag()
	{
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = L("Cần bạn bấm trong trình cài", "Needs a click in the installer"),
			FontSize = 11.0,
			FontWeight = FontWeights.SemiBold
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarnBrush");
		Border border = new Border();
		border.Child = textBlock;
		border.CornerRadius = new CornerRadius(8.0);
		border.Padding = new Thickness(6.0, 0.0, 6.0, 1.0);
		border.Margin = new Thickness(0.0, 3.0, 0.0, 0.0);
		border.HorizontalAlignment = HorizontalAlignment.Left;
		border.ToolTip = SoftwareCenterText.NeedsUserClick();
		border.SetResourceReference(Border.BackgroundProperty, "WarnBgBrush");
		return border;
	}

	private static Border HwVendorTag(AppItem a)
	{
		(string Vi, string En) tuple = HwVendorLogic.OnlyForText(a.Catalog?.HwVendor);
		string item = tuple.Vi;
		string item2 = tuple.En;
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = L(item, item2),
			FontSize = 11.0,
			FontWeight = FontWeights.SemiBold
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextMutedBrush");
		Border border = new Border();
		border.Child = textBlock;
		border.CornerRadius = new CornerRadius(8.0);
		border.Padding = new Thickness(6.0, 0.0, 6.0, 1.0);
		border.Margin = new Thickness(0.0, 3.0, 0.0, 0.0);
		border.HorizontalAlignment = HorizontalAlignment.Left;
		border.ToolTip = L("Máy này không có phần cứng phù hợp. Vẫn cài được nếu bạn muốn.", "This PC lacks the matching hardware. You can still install it if you want.");
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		return border;
	}

	private async void WatchHwFacts()
	{
		try
		{
			await HardwareFactsService.GetAsync();
			List<AppItem> list = (from a in AllItems()
				where a.HwMismatch
				select a).ToList();
			if (list.Count == 0)
			{
				return;
			}
			foreach (AppItem item in list)
			{
				item.Card = null;
				item.IconLoaded = false;
			}
			if (!IsOffice && !IsNewPc && !IsHistory && !IsUninstall)
			{
				Render();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.hwfacts", ex);
		}
	}

	private void BuildNavCountsLight()
	{
		if (!_navRebuilding && NavCounts().Signature != _navCountSig)
		{
			_navRebuilding = true;
			try
			{
				BuildNav();
			}
			finally
			{
				_navRebuilding = false;
			}
		}
		PaintFilterChips();
	}

	private void PaintFilterChips()
	{
		PaintNavRow();
		List<AppItem> source = InGroup().ToList();
		_licBar.Children.Clear();
		List<LicenseLabel> present = (from a in source
			select a.Package?.License ?? LicenseLabel.Unknown into l
			where l != LicenseLabel.Unknown
			select l).Distinct().ToList();
		foreach (LicenseLabel item in new LicenseLabel[4]
		{
			LicenseLabel.Free,
			LicenseLabel.OpenSource,
			LicenseLabel.Trial,
			LicenseLabel.Paid
		}.Where((LicenseLabel l) => present.Contains(l) || _lic.Contains(l)))
		{
			LicenseLabel lic = item;
			_licBar.Children.Add(FilterChip(SoftwareCenterText.License(lic), _lic.Contains(lic), () =>
			{
				if (!_lic.Remove(lic))
				{
					_lic.Add(lic);
				}
				Render();
			}, small: true));
		}
		_licBar.Visibility = ((_licBar.Children.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private static Border FilterChip(string text, bool on, Action pick, bool small = false)
	{
		return ChipBar.MakeChip(text, on, pick, small);
	}

	private ContextMenu CardMenu(AppItem a)
	{
		ContextMenu m = new ContextMenu();
		bool enabled = a.Selectable && !_queue.Contains(a);
		string text;
		if (a.Selected)
		{
			text = L("Bỏ chọn", "Deselect");
		}
		else if (a.HasUpdate)
		{
			text = L("Chọn để cập nhật", "Select to update");
		}
		else
		{
			text = (a.IsInstalled ? L("Chọn để cài lại", "Select to reinstall") : L("Chọn để cài", "Select to install"));
		}
		Add(text, enabled, () =>
		{
			a.Selected = !a.Selected;
			RenderStates();
		});
		Add(L("Xem chi tiết", "View details"), true, () =>
		{
			ShowDetail(a);
			SetDockOpen(open: true);
		});
		if (a.IsInstalled)
		{
			Add(L("Gỡ sạch…", "Uninstall…"), enabled, () =>
			{
				foreach (AppItem item in AllItems())
				{
					item.Selected = false;
				}
				a.Selected = true;
				RenderStates();
				ConfirmRemove();
			});
		}
		AddPolicyMenu(m, a);
		m.Items.Add(new Separator());
		Add(L("Mở trang chính thức", "Open official website"), a.Site.Length > 0, () =>
		{
			OpenSite(a);
		});
		return m;
		System.Windows.Controls.MenuItem Add(string header, bool isEnabled, Action act)
		{
			System.Windows.Controls.MenuItem menuItem = new System.Windows.Controls.MenuItem
			{
				Header = header,
				IsEnabled = isEnabled
			};
			menuItem.Click += (object _, RoutedEventArgs __) =>
			{
				act();
			};
			m.Items.Add(menuItem);
			return menuItem;
		}
	}

	private bool BlockedByOffice()
	{
		if (HubListLogic.Conflict(startingOffice: false, AppsBusy, _office?.IsBusy ?? false) != HubConflict.OfficeBusy)
		{
			return false;
		}
		AppDialog.Show(this, OfficeBusyText, Title, System.Windows.MessageBoxButton.OK, MessageBoxImage.Asterisk);
		return true;
	}

	private void ConfirmAndRun()
	{
		List<AppItem> list = Picked();
		if (list.Count == 0 || LoadBlocks || !Consented(list) || BlockedByOffice() || !PreCheckBatch(list) || !AskAntivirus(list))
		{
			return;
		}
		foreach (AppItem item in list)
		{
			item.Reinstall = HubQueueLogic.IsReinstall(item.IsInstalled, item.HasUpdate);
		}
		_agree.IsChecked = false;
		EnqueueAndRun(list);
	}

	private void EnqueueAndRun(List<AppItem> pick)
	{
		if (_running == null && _queue.Count == 0)
		{
			_queueTotal = 0;
			_queueDone = 0;
			_batch.Clear();
			if (!_draining)
			{
				_flow = null;
			}
		}
		string locale = _installLocale ?? "";
		foreach (AppItem item in pick)
		{
			item.Selected = false;
			item.Remove = false;
			item.Locale = locale;
			item.Action = ((item.HasUpdate && !item.Reinstall) ? WingetAction.Upgrade : WingetAction.Install);
			item.State = ItemState.Queued;
			item.Result = "";
			item.Progress = default;
			item.VerifyReboot = false;
			_queue.Enqueue(item);
			_queueTotal++;
			JobQueued(item);
			if (!_batch.Contains(item))
			{
				_batch.Add(item);
			}
			if (_draining)
			{
				FlowAppend(item);
			}
		}
		AntivirusToEnd();
		RenderStates();
		SetStep(HubStep.Run);
		UpdateOverall();
		if (_running == null)
		{
			RunQueue();
		}
	}

	private async Task RunQueue()
	{
		if (_draining)
		{
			return;
		}
		_draining = true;
		try
		{
			await DownloadPhaseAsync();
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Error", "download phase", ex);
		}
		if (NewPcFlow == null)
		{
			DownloadFirstPlan flow = _flow;
			if (flow != null)
			{
				foreach (AppItem item in _queue.Where((AppItem x) => x.State == ItemState.Queued))
				{
					HubWorkLogic.Requeue(flow, FlowKey(item), item.Name, KindOf(item));
				}
			}
		}
		await HubListLogic.DrainAsync(_queue, RunOne, (AppItem a, Exception ex2) =>
		{
			Diag.Log("InstallHub", "Error", "queue " + a.Action.ToString() + " " + a.Id, ex2);
			ItemState state = a.State;
			bool flag = (uint)(state - 1) <= 1u;
			if (flag || (a.State == ItemState.Done && a.ResultOk))
			{
				a.State = ItemState.Failed;
				a.ResultOk = false;
				a.SetResult(() => L("Lỗi nội bộ khi xử lý mục này (đã ghi vào nhật ký chẩn đoán). Thử lại; nếu vẫn lỗi, mở trang chính thức để tải bản cài.", "Internal error while processing this item (written to the diagnostic log). Try again; if it still fails, open the official website to get the installer."));
			}
			if (_runDoneMark == _queueDone)
			{
				_queueDone++;
			}
			_running = null;
			JobFinish(a);
			PaintCard(a);
			UpdateOverall();
		}, () =>
		{
			_running = null;
			_draining = false;
			PaintProgress(done: true);
			RenderStates();
			CloseIfDrainedInBackground();
		});
	}

	private void HookUninstallHost()
	{
		if (_unHooked || _unWiz == null)
		{
			return;
		}
		_unHooked = true;
		_unWiz.RunGateNote = L("chờ ứng dụng đang cài xong rồi mới gỡ (không chạy hai trình cài / gỡ cùng lúc)", "waiting for the install in progress to finish (installers and uninstallers never run at the same time)");
		_unWiz.RunGate = async (CancellationToken ct) =>
		{
			if ((_office?.IsBusy ?? false) || OfficeDeployService.IsOfficeBusy)
			{
				Diag.Log("Uninstall", "Info", "cho Office cai / go xong roi moi go");
				_unWiz.SetWaitNote(L("chờ Microsoft Office cài / gỡ xong rồi mới gỡ (không chạy hai trình cài / gỡ cùng lúc)", "waiting for the Microsoft Office install / uninstall to finish (installers and uninstallers never run at the same time)"));
				while ((_office?.IsBusy ?? false) || OfficeDeployService.IsOfficeBusy)
				{
					await Task.Delay(500, ct);
				}
				_unWiz.SetWaitNote(_unWiz.RunGateNote);
			}
			await _machineGate.WaitAsync(ct);
			UpdateOverall();
			PaintNavBusy();
			PaintStatusBar();
			return new GateRelease(_machineGate);
		};
		_unWiz.RunFinished += () =>
		{
			UpdateOverall();
			PaintNavBusy();
			PaintStatusBar();
		};
	}

	private async Task RunOne(AppItem a)
	{
		if (a.State != ItemState.Queued)
		{
			return;
		}
		CancellationTokenSource stop = (_itemStop = new CancellationTokenSource());
		_stopAsked = false;
		try
		{
			await BeforeAntivirusAsync(a);
			await RunOneGated(a);
		}
		finally
		{
			if (_itemStop == stop)
			{
				_itemStop = null;
			}
			stop.Dispose();
			a.Locale = null;
		}
	}

	private async Task RunOneGated(AppItem a)
	{
		if (_machineGate.CurrentCount == 0)
		{
			_running = a;
			a.State = ItemState.Running;
			a.Progress = new WingetProgress(WingetPhase.Preparing, null, 0L, 0L);
			a.GateNote = L("Chờ phần mềm đang gỡ xong rồi mới cài (không chạy hai trình cài / gỡ cùng lúc)…", "Waiting for the uninstall in progress to finish (installers and uninstallers never run at the same time)…");
			PaintCard(a);
			UpdateOverall();
		}
		bool stopped = false;
		using (CancellationTokenSource cts = (_gateCts = CancellationTokenSource.CreateLinkedTokenSource(ItemToken)))
		{
			try
			{
				await _machineGate.WaitAsync(cts.Token);
			}
			catch (OperationCanceledException)
			{
				stopped = true;
			}
			finally
			{
				_gateCts = null;
			}
		}
		bool flag = a.GateNote.Length > 0;
		a.GateNote = "";
		if (flag)
		{
			_running = null;
			a.State = ItemState.Queued;
		}
		if (stopped)
		{
			a.State = ItemState.Idle;
			_queueTotal = Math.Max(0, _queueTotal - 1);
			_batch.Remove(a);
			JobFinish(a);
			PaintCard(a);
			UpdateOverall();
			return;
		}
		InstallLock machineLock = InstallLock.TryAcquire();
		if (machineLock == null)
		{
			_running = a;
			a.State = ItemState.Running;
			a.Progress = new WingetProgress(WingetPhase.Preparing, null, 0L, 0L);
			a.GateNote = L("Chờ trình cài khác trên máy (VD tự cập nhật nền) chạy xong rồi mới cài…", "Waiting for another installer on this PC (e.g. background update) to finish…");
			PaintCard(a);
			UpdateOverall();
			using (CancellationTokenSource cts = (_gateCts = CancellationTokenSource.CreateLinkedTokenSource(ItemToken)))
			{
				_ = 1;
				try
				{
					while (true)
					{
						InstallLock installLock;
						machineLock = (installLock = InstallLock.TryAcquire());
						if (installLock != null)
						{
							break;
						}
						await Task.Delay(2000, cts.Token);
					}
				}
				catch (OperationCanceledException)
				{
					stopped = true;
				}
				finally
				{
					_gateCts = null;
				}
			}
			a.GateNote = "";
			_running = null;
			if (stopped)
			{
				_machineGate.Release();
				a.State = ItemState.Idle;
				_queueTotal = Math.Max(0, _queueTotal - 1);
				_batch.Remove(a);
				JobFinish(a);
				PaintCard(a);
				UpdateOverall();
				return;
			}
			a.State = ItemState.Queued;
		}
		try
		{
			await RunOneCore(a);
		}
		finally
		{
			machineLock?.Dispose();
			_machineGate.Release();
		}
	}

	private async Task RunOneCore(AppItem a)
	{
		if (a.State != ItemState.Queued)
		{
			return;
		}
		SnapshotShortcuts();
		_runDoneMark = _queueDone;
		a.ExitCode = null;
		a.Fallback = null;
		a.DirectError = null;
		if ((_office?.IsBusy ?? false) || OfficeDeployService.IsOfficeBusy)
		{
			a.State = ItemState.Failed;
			a.ResultOk = false;
			a.SetResult(() => OfficeBusyText);
			_queueDone++;
			JobFinish(a);
			PaintCard(a);
			UpdateOverall();
		}
		else
		{
			if (SkipIfHiddenAtStart(a))
			{
				return;
			}
			if (AutoUpdateSession.AutoJobRunning(InstallJobStore.Load(JobsPath), a.Id, PidAlive, DateTime.UtcNow, Environment.ProcessId))
			{
				a.State = ItemState.Failed;
				a.ResultOk = false;
				a.SetResult(() => L("Phần mềm này đang được tự cập nhật nền. Chờ vài phút rồi thử lại.", "This app is being updated in the background. Wait a few minutes, then try again."));
				_queueDone++;
				JobFinish(a);
				PaintCard(a);
				UpdateOverall();
				return;
			}
			if (ItemStopped)
			{
				MarkStopped(a);
				await FinishItem(a);
				return;
			}
			if (a.Remove)
			{
				_running = a;
				a.State = ItemState.Running;
				a.Progress = new WingetProgress(WingetPhase.Preparing, null, 0L, 0L);
				JobPhase(a, JobState.Installing);
				PaintCard(a);
				UpdateOverall();
				await RemoveApp(a);
				await FinishItem(a);
				return;
			}
			if (!a.CanInstall)
			{
				a.State = ItemState.Failed;
				a.ResultOk = false;
				a.SetResult(() => L("Danh mục đã hết hạn. Mở lại cửa sổ để tải danh mục mới.", "The catalog expired. Reopen this window to refresh it."));
				_queueDone++;
				JobFinish(a);
				PaintCard(a);
				UpdateOverall();
				return;
			}
			_running = a;
			a.State = ItemState.Running;
			a.Progress = new WingetProgress(WingetPhase.Preparing, null, 0L, 0L);
			a.Unverified = false;
			a.HwSkip = false;
			a.DirectStage = null;
			ClearBackground(a);
			a.DirectDetail = "";
			a.Notice = InstallNotice.None;
			a.RebootWarn = false;
			a.Watch = null;
			a.FlowNote = "";
			a.MovedAt = DateTime.UtcNow;
			a.MoveSig = "";
			a.DialogHint = false;
			bool isElevated = ElevationService.IsElevated;
			CatalogApp catalog = a.Catalog;
			a.AdminWarn = HubListLogic.NeedsAdminWarn(isElevated, (object)catalog != null && catalog.DirectVersion?.Type == InstallerType.Msi, a.Catalog?.ApprovedScope);
			DownloadFirstPlan flowNow = FlowNow;
			if (flowNow != null)
			{
				FlowItem flowItem = flowNow.Find(FlowKey(a));
				if (flowItem != null)
				{
					flowNow.Set(flowItem, FlowStatus.Installing);
				}
			}
			JobPhase(a, JobState.PreCheck);
			KickPrefetch();
			PaintCard(a);
			UpdateOverall();
			if (a.Direct)
			{
				SoftwareInstallResult softwareInstallResult = await RunDirect(a);
				if (a.State == ItemState.Failed && softwareInstallResult != null && InstallExitTable.IsCrashExit(softwareInstallResult.ExitCode) && !ItemStopped)
				{
					Diag.Log("InstallHub", "Warn", "direct " + a.Name + " trinh cai sap (exit 0x" + softwareInstallResult.ExitCode.Value.ToString("X8") + ") -> tu thu lai 1 lan sau " + 5000 + " ms");
					a.State = ItemState.Running;
					a.ResultOk = false;
					a.Result = "";
					a.ExitCode = null;
					a.DirectError = null;
					a.Progress = new WingetProgress(WingetPhase.Preparing, null, 0L, 0L);
					a.DirectStage = null;
					a.Notice = InstallNotice.None;
					a.Watch = null;
					a.DirectDetail = L("Trình cài bị sập — tự thử lại sau 5 giây", "The installer crashed — retrying in 5 seconds");
					PaintCard(a);
					UpdateOverall();
					try
					{
						await Task.Delay(5000, ItemToken);
					}
					catch (OperationCanceledException)
					{
					}
					a.DirectDetail = "";
					if (ItemStopped)
					{
						MarkStopped(a);
						await FinishItem(a);
						return;
					}
					softwareInstallResult = await RunDirect(a);
				}
				if (_hasWinget)
				{
					CatalogApp next = a.Catalog?.NextVersion;
					if ((object)next != null && HubWorkLogic.TryNextVersion(a.State == ItemState.Failed, ItemStopped, hasNext: true, softwareInstallResult?.Error, a.ExitCode))
					{
						string[] array = new string[12]
						{
							"direct ",
							a.Name,
							" loi (",
							(softwareInstallResult?.Error).ToString(),
							", exit ",
							null,
							null,
							null,
							null,
							null,
							null,
							null
						};
						int? exitCode = a.ExitCode;
						array[5] = exitCode.ToString();
						array[6] = ") -> thu ban ke ";
						array[7] = (next.Store ? "Store" : "WinGet");
						array[8] = " ";
						array[9] = next.Id;
						array[10] = " ";
						array[11] = next.ApprovedVersion;
						Diag.Log("InstallHub", "Warn", string.Concat(array));
						CatalogApp first = a.Catalog;
						a.Catalog = next;
						try
						{
							a.State = ItemState.Running;
							a.ResultOk = false;
							a.Result = "";
							a.ExitCode = null;
							a.DirectError = null;
							a.Unverified = false;
							a.HwSkip = false;
							a.Progress = new WingetProgress(WingetPhase.Preparing, null, 0L, 0L);
							a.DirectStage = null;
							a.Notice = InstallNotice.None;
							a.Watch = null;
							a.DirectDetail = "";
							PaintCard(a);
							UpdateOverall();
							await RunWinget(a);
							if (a.State == ItemState.Done && a.ResultOk)
							{
								var (nv, ne) = HubWorkLogic.NextVersionNote(next.Store);
								a.AppendResult(() => " · " + L(nv, ne));
							}
							Diag.Log("InstallHub", "Info", "ban ke " + a.Name + ": " + a.State.ToString() + " ok=" + a.ResultOk);
							await FinishItem(a);
							return;
						}
						finally
						{
							a.Catalog = first;
						}
					}
				}
				await FinishItem(a);
			}
			else
			{
				await RunWinget(a);
				await FinishItem(a);
			}
		}
	}

	private async Task RunWinget(AppItem a)
	{
		if (await TryWingetPinned(a))
		{
			return;
		}
		if (ItemStopped)
		{
			MarkStopped(a);
			return;
		}
		var (r, flag) = await WingetTry(a, a.Reinstall);
		if (!WingetOk(r, flag) && r != null && !Unfixable(r) && !WingetOk(r, verified: true) && HubListLogic.ClassifyWinget(r.TimedOut, r.ExitCode, flag) != WingetOutcome.Done)
		{
			Diag.Log("InstallHub", "Warn", a.Action.ToString() + " " + a.Id + " lan 1 exit " + r.ExitCode + ": " + WingetLogic.Tail(r.Out + "\n" + r.Err));
			int exitCode = r.ExitCode;
			if ((exitCode != -1978334975 && exitCode != -1978334973 && exitCode != -1978334959) || 1 == 0)
			{
				int num = InstallExitTable.WingetRetryDelayMs(r.ExitCode, r.Started, r.TimedOut);
				if (num != 3000)
				{
					Diag.Log("InstallHub", "Warn", a.Action.ToString() + " " + a.Id + " exit 0x" + r.ExitCode.ToString("X8") + " -> tu thu lai 1 lan sau " + num + " ms");
				}
				try
				{
					await Task.Delay(num, ItemToken);
				}
				catch (OperationCanceledException)
				{
				}
				if (ItemStopped)
				{
					MarkStopped(a);
					return;
				}
				(r, flag) = await WingetTry(a, force: true);
			}
		}
		if (r == null)
		{
			return;
		}
		a.ExitCode = ((r.Started && !r.TimedOut) ? new int?(r.ExitCode) : ((int?)null));
		bool reboot = HubListLogic.IsRebootExit(r.ExitCode);
		if (!flag && HubListLogic.ClassifyWinget(r.TimedOut, r.ExitCode, verified: false) == WingetOutcome.Unverified)
		{
			flag = await SeenOnPc(a);
		}
		if (!flag && HubListLogic.ClassifyWinget(r.TimedOut, r.ExitCode, verified: false) == WingetOutcome.Unverified)
		{
			int i = 0;
			for (int n = HubListLogic.WingetLateVerifyTries((a.Catalog?.Detection?.Kind).GetValueOrDefault(), r.ExitCode); i < n; i++)
			{
				if (flag)
				{
					break;
				}
				if (_stopAsked)
				{
					break;
				}
				if (_forceClose)
				{
					break;
				}
				await Task.Delay(5000);
				flag = await SeenOnPc(a);
			}
		}
		switch (HubListLogic.ClassifyWinget(r.TimedOut, r.ExitCode, flag))
		{
		case WingetOutcome.Done:
			a.State = ItemState.Done;
			a.ResultOk = true;
			a.VerifyReboot = reboot;
			a.SetResult(() =>
			{
				string result = ((!reboot) ? ((r.ExitCode != -1978335189) ? ((!a.Reinstall) ? ((a.Action != WingetAction.Upgrade) ? L("Đã cài xong", "Installed") : L("Đã cập nhật", "Updated")) : L("Đã cài lại", "Reinstalled")) : L("Đã có bản đã duyệt · không cần cập nhật", "Approved version already installed · no update needed")) : L("Đã cài · cần khởi động lại máy", "Installed · restart the PC"));
				return result;
			});
			if (a.Fallback != null)
			{
				a.AppendResult(() => " · " + L(a.Fallback.Note.Vi, a.Fallback.Note.En));
			}
			break;
		case WingetOutcome.Unverified:
			if (EnterBackground(a, r))
			{
				a.VerifyReboot = reboot;
				break;
			}
			if (HwSkipResult(a))
			{
				a.State = ItemState.Done;
				a.VerifyReboot = reboot;
				Diag.Log("InstallHub", "Info", a.Action.ToString() + " " + a.Id + " exit " + r.ExitCode + ": may khong co phan cung " + string.Join(",", a.Catalog?.HwVendor ?? Array.Empty<string>()));
				break;
			}
			a.State = ItemState.Done;
			a.ResultOk = false;
			a.Unverified = true;
			a.VerifyReboot = reboot;
			a.SetResult(() => UnverifiedResult(a, UnverifiedTextBi));
			Diag.Log("InstallHub", "Warn", a.Action.ToString() + " " + a.Id + " exit " + r.ExitCode + " nhung chua thay tren may (elevated=" + ElevationService.IsElevated + ")");
			break;
		default:
			if (a.Action != WingetAction.Uninstall && r.Started && !r.TimedOut && HubListLogic.IsInstallerRefusal(r.ExitCode))
			{
				bool flag2 = flag;
				if (!flag2)
				{
					flag2 = await SeenOnPc(a);
				}
				bool seen = flag2;
				string n2 = a.Name;
				string n3 = a.Catalog?.Name;
				string pub = Pub(a);
				string text = ((!seen) ? (await Task.Run(() => AppIconFetcher.FindSameProduct(n2, n3, pub))) : null);
				string text2 = text;
				if (HubListLogic.RefusedButPresent(r.ExitCode, seen, text2 != null))
				{
					a.State = ItemState.Done;
					a.ResultOk = true;
					var (svi, sen) = HubListLogic.SameProductPresentText;
					a.SetResult(() => L(svi, sen));
					Diag.Log("InstallHub", "Info", a.Action.ToString() + " " + a.Id + " exit " + r.ExitCode + ": may da co " + (text2 ?? a.Name));
					break;
				}
			}
			a.State = ItemState.Failed;
			a.ResultOk = false;
			a.SetResult(() =>
			{
				CatalogApp catalog = a.Catalog;
				if ((object)catalog != null && catalog.Store && r.Started && !r.TimedOut)
				{
					(string, string)? tuple4 = StoreInstall.DescribeExit(r.ExitCode, r.Out + "\n" + r.Err);
					if (tuple4.HasValue)
					{
						(string, string) valueOrDefault = tuple4.GetValueOrDefault();
						return L(valueOrDefault.Item1, valueOrDefault.Item2);
					}
				}
				return (!NeedsAdminFail(r)) ? FriendlyFail(WingetLogic.DescribeExit(a.Action, r)) : SoftwareCenterText.NeedsAdmin;
			});
			Diag.Log("InstallHub", "Warn", a.Action.ToString() + " " + a.Id + " exit " + r.ExitCode + ": " + WingetLogic.Tail(r.Out + "\n" + r.Err));
			break;
		}
		if (a.BgTree != r.Leftover)
		{
			r.Leftover?.Dispose();
		}
	}

	private bool EnterBackground(AppItem a, ProcResult r)
	{
		IReadOnlyList<string> readOnlyList = r.Leftover?.Alive() ?? Array.Empty<string>();
		if (!HubListLogic.EnterBackgroundWait(a.Remove || a.Action == WingetAction.Uninstall, (r.Started && !r.TimedOut) ? new int?(r.ExitCode) : ((int?)null), seen: false, readOnlyList.Count))
		{
			return false;
		}
		ClearBackground(a);
		a.State = ItemState.Done;
		a.ResultOk = false;
		a.Unverified = true;
		a.BgPending = true;
		a.BgTree = r.Leftover;
		a.SetResult(() => L(HubListLogic.BackgroundText.Vi, HubListLogic.BackgroundText.En));
		Diag.Log("InstallHub", "Info", a.Action.ToString() + " " + a.Id + " exit 0, chua thay tren may, con tien trinh nen: " + string.Join(",", readOnlyList) + " -> cho cai nen");
		return true;
	}

	private static void ClearBackground(AppItem a)
	{
		try
		{
			a.BgStop?.Cancel();
		}
		catch (ObjectDisposedException)
		{
		}
		a.BgStop = null;
		a.BgTree?.Dispose();
		a.BgTree = null;
		a.BgPending = false;
	}

	private async Task WatchBackground(AppItem a)
	{
		if (!a.BgPending || a.BgTree == null)
		{
			return;
		}
		CancellationTokenSource stop = (a.BgStop = new CancellationTokenSource());
		InstallerProcessTree tree = a.BgTree;
		DateTime started = DateTime.UtcNow;
		try
		{
			BackgroundVerify backgroundVerify;
			while (true)
			{
				try
				{
					await Task.Delay(60000, stop.Token);
				}
				catch (OperationCanceledException)
				{
					return;
				}
				if (stop.IsCancellationRequested || _forceClose || !a.BgPending || a.BgTree != tree)
				{
					return;
				}
				if (!a.Unverified)
				{
					ClearBackground(a);
					PaintCard(a);
					PaintProgress(!AppsBusy);
					return;
				}
				bool alive = tree.AliveCount() > 0;
				if (!AppsBusy && !a.Rechecking)
				{
					await RefreshOne(a);
					bool flag = a.IsInstalled;
					if (!flag)
					{
						flag = await SeenOnPc(a);
					}
					bool seen = flag;
					if (stop.IsCancellationRequested || a.BgTree != tree)
					{
						return;
					}
					backgroundVerify = HubListLogic.BackgroundStep(seen, alive, DateTime.UtcNow - started);
					if (backgroundVerify != BackgroundVerify.Wait)
					{
						break;
					}
				}
			}
			ClearBackground(a);
			if (backgroundVerify == BackgroundVerify.Done)
			{
				MarkVerifiedLater(a);
			}
			else
			{
				a.SetResult(() => UnverifiedResult(a, UnverifiedTextBi));
			}
			Diag.Log("InstallHub", "Info", "cai nen " + a.Id + ": " + backgroundVerify.ToString() + " sau " + (int)(DateTime.UtcNow - started).TotalMinutes + " phut");
			PaintCard(a);
			PaintProgress(!AppsBusy);
			RenderStates();
		}
		catch (Exception ex2)
		{
			Diag.Log("InstallHub", "Warn", "cai nen " + a.Id, ex2);
		}
	}

	private void MarkVerifiedLater(AppItem a)
	{
		a.ResultOk = true;
		a.Unverified = false;
		a.SetResult(() => L("Đã cài xong · đã xác minh lại trên máy", "Installed · verified on this PC"));
		a.IconLoaded = false;
		LoadIcon(a);
		InstallJob installJob = HubQueueLogic.LatestUnverified(_jobs.Jobs, a.Id, a.Package?.Slug);
		if (installJob != null)
		{
			HubQueueLogic.MarkReverified(installJob);
			_jobs.Upsert(installJob);
			SaveJobs(installJob);
		}
	}

	private static string FriendlyFail(string described)
	{
		(string Text, string Code) tuple = InstallHistoryLogic.SplitCode(described);
		var (text, _) = tuple;
		if (tuple.Code.Length <= 0 || text.Length >= 24)
		{
			return text;
		}
		return text + L(" Thử lại; nếu vẫn lỗi, mở trang hãng để tải bản cài.", " Try again; if it still fails, open the publisher's site to get the installer.");
	}

	private static bool HwSkipResult(AppItem a)
	{
		if (a.Remove || a.Action == WingetAction.Uninstall || !a.HwMismatch)
		{
			return false;
		}
		a.ResultOk = true;
		a.Unverified = false;
		a.HwSkip = true;
		var (vi, en) = HwVendorLogic.NoHardwareText(a.Catalog?.HwVendor);
		a.SetResult(() => L(vi, en));
		return true;
	}

	private static string UnverifiedResult(AppItem a, (string Vi, string En) normal)
	{
		var (vi, en) = HubListLogic.UnverifiedMessage(ElevationService.IsElevated, a.Catalog?.ApprovedScope, normal);
		return L(vi, en);
	}

	private async Task<bool> SeenOnPc(AppItem a)
	{
		AppIconFetcher.ResetInstalled();
		string n1 = a.Name;
		string n2 = a.Catalog?.Name;
		string pub = Pub(a);
		SoftwareVersion rule = a.Catalog?.Detection;
		return await Task.Run(() =>
		{
			SoftwareDetectResult declared = null;
			if (rule != null)
			{
				try
				{
					_detector.Invalidate();
					declared = _detector.Detect(null, rule);
				}
				catch (Exception ex)
				{
					Diag.Silent("InstallHub.SeenOnPc", ex);
				}
			}
			return HubListLogic.SeenAfterInstall(declared, rule?.Detect, () => AppIconFetcher.FindInstalled(n1, n2, pub).Name != null);
		});
	}

	private static string Pub(AppItem a)
	{
		return a.Catalog?.Detection?.Detect?.Publisher ?? "";
	}

	private async Task Recheck(AppItem a)
	{
		if (a.Rechecking || !a.Unverified || AppsBusy)
		{
			return;
		}
		a.Rechecking = true;
		PaintProgress(done: true);
		try
		{
			await Task.Delay(3000);
			await RefreshOne(a);
			bool flag = a.IsInstalled;
			if (!flag)
			{
				flag = await SeenOnPc(a);
			}
			if (flag)
			{
				ClearBackground(a);
				MarkVerifiedLater(a);
			}
			else if (!a.BgPending)
			{
				a.SetResult(() => L("Vẫn chưa thấy phần mềm trên máy. Thử cài lại, hoặc mở trang chính thức để tải bản cài.", "The app is still not on this PC. Try reinstalling, or open the official website to get the installer."));
			}
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Warn", "recheck " + a.Id, ex);
		}
		finally
		{
			a.Rechecking = false;
			PaintCard(a);
			PaintProgress(!AppsBusy);
			RenderStates();
		}
	}

	private void OneClickNewPc()
	{
		if (CanNewPc(tell: true))
		{
			GoNav("*newpc");
			_newPc?.TakePendingProfile();
		}
	}

	private void ConfirmRemove()
	{
		List<AppItem> list = (from a in AllItems()
			where a.Selected && a.Selectable && a.IsInstalled
			select a).ToList();
		if (list.Count == 0 || LoadBlocks || BlockedByOffice())
		{
			return;
		}
		string value = string.Join("\n", list.Select((AppItem a) => "• " + a.Name));
		string message = L($"Gỡ {list.Count} ứng dụng:\n{value}\n\nCA05 thử gỡ tự động (im lặng) trước; không được thì mở trình gỡ của chính phần mềm. Gỡ xong, CA05 quét thư mục, khóa registry và lối tắt còn sót để bạn chọn xoá (thư mục vào Thùng rác, registry được sao lưu .reg). Nếu không tự gỡ được, CA05 mở Cài đặt > Ứng dụng để bạn gỡ tay.", $"Uninstall {list.Count} apps:\n{value}\n\nCA05 tries a silent uninstall first; if that fails it opens the app's own uninstaller. Afterwards CA05 scans for leftover folders, registry keys and shortcuts for you to delete (folders go to the Recycle Bin, registry keys are backed up as .reg). If it cannot uninstall, CA05 opens Settings > Apps so you can remove it by hand.");
		if (AppDialog.Show(this, message, L("Gỡ sạch", "Uninstall"), System.Windows.MessageBoxButton.YesNo, MessageBoxImage.Question) != System.Windows.MessageBoxResult.Yes)
		{
			return;
		}
		if (_running == null && _queue.Count == 0)
		{
			_queueTotal = 0;
			_queueDone = 0;
			_batch.Clear();
			if (!_draining)
			{
				_flow = null;
			}
		}
		foreach (AppItem item in list)
		{
			item.Selected = false;
			item.Remove = true;
			item.Reinstall = false;
			item.Locale = null;
			item.State = ItemState.Queued;
			item.Result = "";
			item.Progress = default;
			item.VerifyReboot = false;
			_queue.Enqueue(item);
			_queueTotal++;
			JobQueued(item);
			if (!_batch.Contains(item))
			{
				_batch.Add(item);
			}
		}
		RenderStates();
		SetStep(HubStep.Run);
		UpdateOverall();
		if (_running == null)
		{
			RunQueue();
		}
	}

	private async Task<(ProcResult, bool)> WingetTry(AppItem a, bool force)
	{
		try
		{
			if (ItemStopped)
			{
				MarkStopped(a);
				return (null, false);
			}
			if (_itemStop == null)
			{
				Diag.Log("InstallHub", "Warn", "winget " + a.Id + ": khong co token Dung cua muc (chi huy qua _wingetCts)");
			}
			CancellationTokenSource cts = (_wingetCts = CancellationTokenSource.CreateLinkedTokenSource(ItemToken));
			try
			{
				if (_stopAsked)
				{
					cts.Cancel();
				}
				string locale = a.Locale ?? "";
				string text = a.Catalog?.Id;
				string wid = ((text != null && text.Length > 0) ? text : a.Id);
				try
				{
					var (item, wingetVerify, fallback) = await Task.Run(() => AppCenterService.AutoActEx(a.Action, wid, (WingetProgress p) =>
					{
						Dispatcher.BeginInvoke((Action)(() =>
						{
							if (_running == a)
							{
								a.Progress = p;
								if (ProgressPaintDue(a))
								{
									JobProgress(a);
									PaintCard(a);
									UpdateOverall();
								}
							}
						}));
					}, a.Catalog?.ApprovedVersion ?? "", a.Catalog?.ApprovedArchitecture ?? "", a.Catalog?.Interactive ?? false, userAccepted: true, force, locale, a.Catalog?.ApprovedScope ?? "", cts.Token, a.Catalog?.Store ?? false));
					a.Fallback = fallback;
					return (item, wingetVerify == WingetVerify.Verified);
				}
				finally
				{
					_wingetCts = null;
				}
			}
			finally
			{
				if (cts != null)
				{
					((IDisposable)cts).Dispose();
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Error", a.Action.ToString() + " " + a.Id, ex);
			a.State = ItemState.Failed;
			a.ResultOk = false;
			a.SetResult(() => RunErrorText);
			return (null, false);
		}
	}

	private static bool WingetOk(ProcResult r, bool verified)
	{
		if (((r != null) & verified) && !r.TimedOut)
		{
			if (r.ExitCode != 0 && r.ExitCode != -1978334967 && r.ExitCode != 1641)
			{
				return r.ExitCode == 3010;
			}
			return true;
		}
		return false;
	}

	private static bool Unfixable(ProcResult r)
	{
		bool flag = r.TimedOut || HubListLogic.IsCancelExit(r.ExitCode);
		if (!flag)
		{
			bool flag2;
			switch (r.ExitCode)
			{
			case -1978335212:
			case -1978334971:
			case -1978334969:
			case -1978334964:
			case -1978334961:
			case -1978334957:
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = flag2;
		}
		if (!flag && !StoreInstall.Unfixable(r.ExitCode) && !HubListLogic.NoForceRetry(r.ExitCode))
		{
			return NeedsAdminFail(r);
		}
		return true;
	}

	private static bool NeedsAdminFail(ProcResult r)
	{
		if (r != null && r.Started && !r.TimedOut && !HubListLogic.IsCancelExit(r.ExitCode) && r.ExitCode != 0)
		{
			return SoftwareCenterText.IsElevationFailure(ElevationService.IsElevated, r.ExitCode, r.Out + "\n" + r.Err);
		}
		return false;
	}

	private async Task FinishItem(AppItem a)
	{
		_queueDone++;
		bool pinnedRun = _pinnedRun.Remove(a);
		JobPhase(a, JobState.VerifyingInstalled);
		if (a.State == ItemState.Done)
		{
			AppIconFetcher.ResetInstalled();
			a.IconLoaded = false;
			a.IconTask = null;
		}
		await RefreshOne(a);
		if (!a.Remove && (a.Direct | pinnedRun) && a.State == ItemState.Done && a.ResultOk && !a.VerifySkip)
		{
			int i = 0;
			for (int n = HubListLogic.DetachedVerifyTries((a.Catalog?.DirectVersion?.Kind).GetValueOrDefault()); i < n; i++)
			{
				if (!string.IsNullOrEmpty(a.Installed))
				{
					break;
				}
				if (_stopAsked)
				{
					break;
				}
				if (_forceClose)
				{
					break;
				}
				await Task.Delay(5000);
				await RefreshOne(a);
			}
		}
		if (!a.Remove && (a.Direct | pinnedRun) && a.State == ItemState.Done && a.ResultOk && !a.VerifySkip && string.IsNullOrEmpty(a.Installed) && HwSkipResult(a))
		{
			Diag.Log("InstallHub", "Info", "direct/pinned " + a.Id + " xong, khong thay tren may: may khong co phan cung " + string.Join(",", a.Catalog?.HwVendor ?? Array.Empty<string>()));
		}
		else if (!a.Remove && (a.Direct | pinnedRun) && a.State == ItemState.Done && a.ResultOk && !a.VerifySkip && string.IsNullOrEmpty(a.Installed))
		{
			a.ResultOk = false;
			a.Unverified = true;
			a.SetResult(() => (!HubListLogic.UnverifiedNeedsAdmin(ElevationService.IsElevated, a.Catalog?.ApprovedScope)) ? SoftwareCenterText.Error(SoftwareInstallError.NotDetectedAfterInstall) : UnverifiedResult(a, default));
			Diag.Log("InstallHub", "Warn", "direct/pinned " + a.Id + " xong nhung chua thay tren may (elevated=" + ElevationService.IsElevated + ")");
		}
		a.VerifySkip = false;
		await EnsureDesktopShortcut(a);
		if (!a.Remove && a.State == ItemState.Done && !a.Direct && !a.BgPending)
		{
			PostInstallSpec spec = a.Catalog?.PostInstall;
			if (spec != null)
			{
				string id = a.Id;
				switch (await Task.Run(() => PostInstallSetup.Apply(id, spec)))
				{
				case PostInstallSetup.Outcome.Applied:
					a.AppendResult(() => L(" · đã đặt cấu hình mặc định", " · default settings applied"));
					break;
				case PostInstallSetup.Outcome.KeptExisting:
					a.AppendResult(() => L(" · giữ cấu hình đang có", " · existing settings kept"));
					break;
				case PostInstallSetup.Outcome.NotFound:
					a.AppendResult(() => L(" · không tìm thấy thư mục cài để đặt cấu hình", " · install folder not found to apply settings"));
					break;
				default:
					a.AppendResult(() => L(" · không đặt được cấu hình mặc định", " · could not apply default settings"));
					break;
				}
			}
		}
		_running = null;
		JobFinish(a);
		if (!a.IconLoaded)
		{
			LoadIcon(a);
		}
		PaintCard(a);
		UpdateOverall();
		if (a.BgPending)
		{
			WatchBackground(a);
		}
	}

	private async Task<SoftwareInstallResult> RunDirect(AppItem a)
	{
		bool installing = false;
		Progress<SoftwareInstallProgress> progress = new Progress<SoftwareInstallProgress>((SoftwareInstallProgress p) =>
		{
			if (p.Stage == SoftwareInstallStage.Installing)
			{
				installing = true;
			}
			if (_running != a)
			{
				return;
			}
			a.DirectStage = p.Stage;
			if (p.Notice == InstallNotice.RebootPending)
			{
				a.RebootWarn = true;
			}
			else
			{
				a.Notice = p.Notice;
				a.StalledMin = p.StalledMinutes;
				if (p.Watch != null)
				{
					a.Watch = p.Watch;
				}
				a.DirectDetail = ((p.Watch != null || p.Notice != InstallNotice.None) ? L(p.DetailVi, p.DetailEn) : a.DirectDetail);
				SoftwareInstallStage stage = p.Stage;
				if ((uint)(stage - 4) > 1u)
				{
					a.DirectDetail = "";
				}
			}
			long? bytesDone = p.BytesDone;
			double? num;
			if (bytesDone.HasValue)
			{
				long valueOrDefault = bytesDone.GetValueOrDefault();
				bytesDone = p.BytesTotal;
				if (bytesDone.HasValue)
				{
					long valueOrDefault2 = bytesDone.GetValueOrDefault();
					if (valueOrDefault2 > 0)
					{
						num = Math.Min(100.0, (double)valueOrDefault * 100.0 / (double)valueOrDefault2);
						goto IL_0156;
					}
				}
			}
			num = null;
			goto IL_0156;
			IL_0156:
			double? percent = num;
			AppItem appItem = a;
			WingetProgress progress2;
			switch (p.Stage)
			{
			case SoftwareInstallStage.Downloading:
				progress2 = new WingetProgress(WingetPhase.Downloading, percent, p.BytesDone.GetValueOrDefault(), p.BytesTotal.GetValueOrDefault());
				break;
			case SoftwareInstallStage.WaitingForUser:
			case SoftwareInstallStage.Installing:
			case SoftwareInstallStage.VerifyingInstall:
				progress2 = new WingetProgress(WingetPhase.Installing, null, 0L, 0L);
				break;
			default:
				progress2 = new WingetProgress(WingetPhase.Preparing, null, 0L, 0L);
				break;
			}
			appItem.Progress = progress2;
			if (ProgressPaintDue(a, p.Notice != InstallNotice.None || p.Watch != null))
			{
				JobProgress(a);
				PaintCard(a);
				UpdateOverall();
			}
		});
		SoftwareInstallResult r;
		try
		{
			SoftwareInstallRequest req = _pinnedReq ?? DirectRequest(a);
			CancellationTokenSource cts = (_directCts = CancellationTokenSource.CreateLinkedTokenSource(ItemToken));
			try
			{
				try
				{
					SoftwareInstallResult softwareInstallResult = await Task.Run(() => _installer.InstallAsync(req, progress, cts.Token));
					r = softwareInstallResult;
				}
				finally
				{
					_directCts = null;
				}
			}
			finally
			{
				if (cts != null)
				{
					((IDisposable)cts).Dispose();
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Error", "direct " + a.Name, ex);
			a.State = ItemState.Failed;
			a.ResultOk = false;
			a.SetResult(() => RunErrorText);
			return null;
		}
		a.ExitCode = HubListLogic.DirectExitCode(r?.ExitCode, r?.Error);
		a.DirectError = r?.Error;
		string text = DownloadSourceText.Host(r?.UsedUrl);
		if (text != null && text.Length > 0)
		{
			a.DownloadHost = text;
		}
		if (SoftwareInstallQueue.Classify(r, cancelledByUs: false) == QueueState.Done)
		{
			a.State = ItemState.Done;
			a.ResultOk = true;
			a.VerifySkip = r.InstalledPath.Length > 0 || r.RebootRequired;
			a.VerifyReboot = r.RebootRequired;
			a.SetResult(() =>
			{
				string result = ((r.MessageVi.Length <= 0) ? ((r.InstalledPath.Length <= 0) ? ((!r.AlreadyNewer) ? ((!r.RebootRequired) ? ((!a.HasUpdate) ? ((!a.Reinstall) ? L("Đã cài xong", "Installed") : L("Đã cài lại", "Reinstalled")) : L("Đã cập nhật", "Updated")) : L("Đã cài · cần khởi động lại máy", "Installed · restart the PC")) : L("Đã có sẵn (máy đã có bản mới hơn)", "Already present (a newer version is installed)")) : L("Đã giải nén vào " + r.InstalledPath, "Extracted to " + r.InstalledPath)) : L(r.MessageVi, r.MessageEn));
				return result;
			});
		}
		else
		{
			SoftwareVersion obj = _pinnedReq?.Version ?? a.Catalog.DirectVersion;
			if (HubListLogic.NeedsVerifyAfterKill(obj != null && obj.Type == InstallerType.Msi, installing, r?.Error ?? SoftwareInstallError.Unknown))
			{
				a.State = ItemState.Done;
				a.ResultOk = false;
				a.Unverified = true;
				a.VerifySkip = true;
				a.SetResult(() => L("Đã dừng trình cài MSI; Windows Installer có thể vẫn đang hoàn tất — chờ một lát rồi bấm \"Thử kiểm tra lại\".", "The MSI installer was stopped; Windows Installer may still be finishing — wait a moment, then press \"Check again\"."));
				Diag.Log("InstallHub", "Warn", "direct " + a.Name + " MSI " + (r?.Error).ToString() + " -> chua xac minh");
			}
			else if (ItemToken.IsCancellationRequested)
			{
				MarkStopped(a);
				Diag.Log("InstallHub", "Info", "direct " + a.Name + " stopped: " + (r?.Error).ToString());
			}
			else
			{
				a.State = ItemState.Failed;
				a.ResultOk = false;
				a.SetResult(() =>
				{
					if (r == null || r.MessageVi.Length <= 0)
					{
						SoftwareInstallResult softwareInstallResult2 = r;
						if (softwareInstallResult2 == null || softwareInstallResult2.Error != SoftwareInstallError.InstallerFailed || !SoftwareCenterText.IsElevationFailure(ElevationService.IsElevated, r.ExitCode, r.TechLog))
						{
							SoftwareInstallResult softwareInstallResult3 = r;
							return FriendlyFail((softwareInstallResult3 != null && softwareInstallResult3.Error == SoftwareInstallError.InstallerFailed && r.ExitCode.HasValue) ? InstallerExitText.Describe(r.ExitCode.Value, LanguageManager.IsEnglish) : SoftwareCenterText.Error(r?.Error ?? SoftwareInstallError.Unknown));
						}
						return SoftwareCenterText.NeedsAdmin;
					}
					return L(r.MessageVi, r.MessageEn);
				});
				if (_pinnedReq == null && a.HasUpdate && InstallerMismatch(a))
				{
					a.AppendResult(() => L(" · Bản trên máy cài bằng kiểu khác (MSI / EXE) nên trình cài mới có thể từ chối: gỡ bản cũ (Gỡ sạch) rồi cài lại.", " · The copy on this PC uses a different installer type (MSI / EXE), so the new installer may refuse it: remove the old copy (Uninstall), then install again."));
				}
				Diag.Log("InstallHub", "Warn", "direct " + a.Name + " " + (r?.Error).ToString() + ": " + r?.TechLog);
			}
		}
		return r;
	}

	private static SoftwareInstallRequest DirectRequest(AppItem a)
	{
		return new SoftwareInstallRequest
		{
			Package = a.Catalog.DirectPackage,
			Version = a.Catalog.DirectVersion,
			WorkDir = System.IO.Path.Combine(SoftwareCenterService.WorkRoot, Guid.NewGuid().ToString("N").Substring(0, 12)),
			PortableRoot = SoftwareCenterService.PortableRoot,
			UserConsented = true,
			AcceptedTermsInApp = true
		};
	}

	private async Task RefreshOne(AppItem a)
	{
		_ = 1;
		try
		{
			string id = a.Id;
			Dictionary<string, WingetRow> installed = AppCatalog.IndexInstalled((await Task.Run(() => (!_hasWinget) ? (Rows: new List<WingetRow>(), Result: null) : AppCenterService.InstalledOne(id))).Item1);
			_detector.Invalidate();
			await ReadInstalledAsync(new AppItem[1] { a }, installed, new Dictionary<string, WingetRow>());
			if (!a.HasUpdate)
			{
				_updates.Remove(a);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.RefreshOne", ex);
		}
	}

	private void UpdateOverall()
	{
		PaintProgress();
	}

	private bool ProgressPaintDue(AppItem a, bool force = false)
	{
		long tickCount = Environment.TickCount64;
		if (!force && a == _progPaintItem && a.Progress.Phase == WingetPhase.Downloading && !(a.Progress.Percent >= 100.0) && tickCount - _progPaintAt < 100)
		{
			return false;
		}
		_progPaintItem = ((a.Progress.Phase == WingetPhase.Downloading) ? a : null);
		_progPaintAt = tickCount;
		return true;
	}

	private void StopItem()
	{
		if (_running != null)
		{
			_stopAsked = true;
		}
		Diag.Log("InstallHub", "Info", $"Dung muc {_running?.Id}: itemStop={_itemStop != null} winget={_wingetCts != null} direct={_directCts != null} gate={_gateCts != null}");
		try
		{
			_itemStop?.Cancel();
		}
		catch (ObjectDisposedException)
		{
		}
		catch (AggregateException ex2)
		{
			Diag.Log("InstallHub", "Warn", "Dung muc: callback huy loi", ex2);
		}
	}

	private static void MarkStopped(AppItem a)
	{
		if (a.State != ItemState.Failed || !HubListLogic.IsCancelExit(a.ExitCode))
		{
			a.State = ItemState.Failed;
			a.ResultOk = false;
			a.Unverified = false;
			a.ExitCode = 1223;
			a.SetResult(() => StoppedText);
		}
	}

	private void StopQueue(bool killRunning = true)
	{
		if (killRunning)
		{
			_directCts?.Cancel();
		}
		_prefetchCts?.Cancel();
		_prefetchCts = null;
		if (killRunning)
		{
			_wingetCts?.Cancel();
		}
		if (killRunning)
		{
			CancelRemove();
		}
		if (killRunning)
		{
			StopItem();
		}
		try
		{
			_gateCts?.Cancel();
		}
		catch (ObjectDisposedException)
		{
		}
		while (_queue.Count > 0)
		{
			AppItem appItem = _queue.Dequeue();
			if (appItem.State == ItemState.Queued)
			{
				appItem.State = ItemState.Idle;
				appItem.Locale = null;
				_queueTotal--;
				_batch.Remove(appItem);
				JobFinish(appItem);
			}
		}
		RenderStates();
		UpdateOverall();
	}

	private void OnClosing(object sender, CancelEventArgs e)
	{
		e.Cancel = !ConfirmClose();
		if (!e.Cancel)
		{
			_unWiz?.StopAll();
			_newPc?.HostClosing();
		}
	}

	private bool ConfirmClose()
	{
		if (_forceClose)
		{
			return true;
		}
		bool flag = _office?.IsBusy ?? false;
		bool anyWorkBusy = AnyWorkBusy;
		if (!anyWorkBusy)
		{
			return true;
		}
		if (_hiddenInBackground)
		{
			_hiddenInBackground = false;
			_forceClose = true;
			StopQueue(killRunning: false);
			return true;
		}
		List<string> list = new List<string>();
		if (AppsBusy)
		{
			AppItem running = _running;
			AppItem appItem = ((running != null && running.State == ItemState.Running) ? _running : _apps.FirstOrDefault((AppItem x) => x.State == ItemState.Running));
			list.Add((appItem != null) ? L("cài " + appItem.Name, "installing " + appItem.Name) : L("cài các ứng dụng", "installing the apps"));
		}
		WizardHost unWiz = _unWiz;
		if (unWiz != null && unWiz.IsRunning)
		{
			list.Add(L("gỡ phần mềm", "uninstalling apps"));
		}
		NewPcSetupPanel newPc = _newPc;
		if (newPc != null && newPc.Busy)
		{
			list.Add(L("thiết lập máy mới", "New PC setup"));
		}
		if (flag)
		{
			list.Add(L("cài / gỡ Microsoft Office", "Microsoft Office install / uninstall"));
		}
		string text = string.Join(", ", list);
		string text2 = L("Microsoft Office đang cài / gỡ. Bấm Hủy trong phần Office và chờ dừng hẳn rồi mới đóng.", "Microsoft Office is installing / uninstalling. Press Cancel in the Office section and wait until it stops before closing.");
		string text3 = L("Đang chạy: " + text + ". Bạn muốn làm gì?\n\n• Chạy ngầm: cửa sổ đóng lại, CA05 làm tiếp mọi việc đang chạy; kết quả ghi vào Lịch sử cài đặt.\n• Dừng hết và đóng: bỏ các mục đang chờ, kết thúc trình cài đang chạy (kể cả khi nó bị treo) rồi đóng ngay; trình gỡ đang mở tự chạy nốt. Trình cài dừng giữa chừng có thể để lại bản cài dở.", "Running: " + text + ". What do you want to do?\n\n• Run in background: the window closes and CA05 keeps everything running; results go to the install history.\n• Stop all and close: drop the waiting items, end the running installer (even if it is stuck) and close right away; an open uninstaller finishes on its own. An installer stopped midway may leave a partial install.") + (flag ? ("\n\n" + text2) : "");
		if (_restartAsk)
		{
			text3 = L("CA05 sắp khởi động lại. Chọn \"Chạy ngầm\" hoặc \"Quay lại\" thì CA05 chưa khởi động lại lúc này.", "CA05 is about to restart. Choose \"Run in Background\" or \"Go Back\" to keep CA05 running for now.") + "\n\n" + text3;
		}
		CloseChoice closeChoice = ((CloseAsk != null) ? CloseAsk(text3) : AppDialog.Choice(this, text3, Title, L("Chạy ngầm, đóng cửa sổ", "Run in Background, Close"), L("Dừng hết và đóng", "Stop All and Close"), L("Quay lại", "Go Back"))) switch
		{
			System.Windows.MessageBoxResult.No => CloseChoice.StopAllAndClose, 
			System.Windows.MessageBoxResult.Yes => CloseChoice.RunInBackground, 
			_ => CloseChoice.GoBack, 
		};
		switch (HubWorkLogic.Close(anyWorkBusy, flag, closeChoice))
		{
		case CloseAction.Hide:
			_hiddenInBackground = true;
			_bgApps = (_bgUn = (_bgNewPc = (_bgOffice = false)));
			NoteBackgroundWork();
			Hide();
			if (_newPc != null)
			{
				_newPc.RunChanged -= CloseIfDrainedInBackground;
				_newPc.RunChanged += CloseIfDrainedInBackground;
			}
			return false;
		case CloseAction.CloseNow:
			StopAllForClose();
			return true;
		default:
			if (flag && closeChoice == CloseChoice.StopAllAndClose)
			{
				AppDialog.Show(this, text2, Title, System.Windows.MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
			return false;
		}
	}

	private void NoteBackgroundWork()
	{
		if (_hiddenInBackground)
		{
			_bgApps |= AppsBusy;
			bool bgUn = _bgUn;
			WizardHost unWiz = _unWiz;
			_bgUn = bgUn | ((unWiz != null && unWiz.IsRunning) || _unBusy);
			_bgNewPc |= _newPc?.Busy ?? false;
			_bgOffice |= _office?.IsBusy ?? false;
		}
	}

	private void StopAllForClose()
	{
		AppItem running = _running;
		StopQueue();
		if (running != null && running.State == ItemState.Running)
		{
			running.State = ItemState.Failed;
			running.ResultOk = false;
			running.ExitCode = 1602;
			running.SetResult(() => L("Đã dừng theo yêu cầu (đóng cửa sổ khi đang cài)", "Stopped on request (window closed during install)"));
			JobFinish(running);
		}
		_forceClose = true;
	}

	private void CloseIfDrainedInBackground()
	{
		NoteBackgroundWork();
		if (!HubCloseLogic.CloseWhenDrained(_hiddenInBackground, AnyWorkBusy || _unBusy || _batch.Any((AppItem x) => x.BgPending)))
		{
			return;
		}
		string text = HubWorkLogic.AttentionPage(_bgApps && _batch.Any((AppItem x) => x.State == ItemState.Failed || x.VerifyReboot || x.Unverified), _bgUn && (_unLeft.Count > 0 || _unReboot || (_unWiz != null && WizardLogic.Counts(_unWiz.State).Failed > 0)), _bgNewPc && _newPc != null && _newPc.Tasks.Any((NewPcTask t) =>
		{
			bool flag = !t.IsGroup;
			if (flag)
			{
				NewPcState state = t.State;
				bool flag2 = ((state == NewPcState.NeedsReboot || state == NewPcState.Failed) ? true : false);
				flag = flag2 || (t.Selected && t.State == NewPcState.NeedsAction);
			}
			return flag;
		}), _bgOffice);
		if (text != null)
		{
			if (ShowExisting())
			{
				if (text == "apps")
				{
					GoNav("");
					SetStep(HubStep.Run);
				}
				else
				{
					InstallHubWindow installHubWindow = this;
					string key;
					if (text == "office")
					{
						key = ((PageKind(_navKey) == "office") ? _navKey : "*office:0");
					}
					else
					{
						key = text;
					}
					installHubWindow.GoNav(key);
				}
			}
			return;
		}
		_hiddenInBackground = false;
		_forceClose = true;
		Dispatcher.BeginInvoke((Action)(() =>
		{
			if (IsVisible)
			{
				_forceClose = false;
				return;
			}
			try
			{
				Close();
			}
			catch (Exception ex)
			{
				Diag.Silent("InstallHub.closeBg", ex);
			}
		}));
	}

	internal static bool ShowExisting()
	{
		InstallHubWindow current = Current;
		if (current == null || !current.IsLoaded)
		{
			return false;
		}
		if (current._hiddenInBackground || !current.IsVisible)
		{
			current._hiddenInBackground = false;
			try
			{
				current.Show();
			}
			catch (Exception ex)
			{
				Diag.Silent("InstallHub.reshow", ex);
				return false;
			}
		}
		if (current.WindowState == WindowState.Minimized)
		{
			current.WindowState = WindowState.Normal;
		}
		current.Activate();
		return true;
	}

	internal static bool ConfirmAppClose()
	{
		InstallHubWindow current = Current;
		if (current == null || !current.IsLoaded)
		{
			return true;
		}
		if (current.AnyWorkBusy && !current._hiddenInBackground)
		{
			ShowExisting();
		}
		if (!current.ConfirmClose())
		{
			return false;
		}
		try
		{
			current.Close();
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.appClose", ex);
		}
		return true;
	}

	internal static bool ConfirmAppRestart()
	{
		InstallHubWindow current = Current;
		if (current == null || !current.IsLoaded)
		{
			return true;
		}
		if (current.AnyWorkBusy && !ShowExisting())
		{
			return false;
		}
		current._restartAsk = true;
		try
		{
			return ConfirmAppClose();
		}
		finally
		{
			current._restartAsk = false;
		}
	}

	internal static async Task WaitWorkDoneAsync(CancellationToken ct)
	{
		while (AppWorkBusy)
		{
			await Task.Delay(1000, ct);
		}
	}

	private void OpenStore()
	{
		try
		{
			Process.Start(new ProcessStartInfo("ms-windows-store://pdp/?ProductId=9NBLGGH4NNS1")
			{
				UseShellExecute = true
			})?.Dispose();
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Warn", "store", ex);
			AppDialog.Show(this, L("Không mở được Microsoft Store. Hãy mở Microsoft Store và tìm \"App Installer\".", "Could not open the Microsoft Store. Open the Microsoft Store and search for \"App Installer\"."), Title, System.Windows.MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private async Task LoadIcon(AppItem a)
	{
		if (!a.IconLoaded && a.Avatar != null)
		{
			a.IconLoaded = true;
			ImageSource imageSource = await (a.IconTask = FetchIcon(a));
			if (imageSource == null)
			{
				a.IconLoaded = a.Site.Length == 0 && a.IsInstalled;
			}
			else
			{
				a.Icon = imageSource;
			}
			if (imageSource == null)
			{
				imageSource = DefaultAppIcon;
			}
			PutIcon(a.Avatar, imageSource, (a.Hero != null) ? 0.72 : 0.7);
			if (a.HeroImg != null)
			{
				PaintHero(a.Hero, a.HeroImg, imageSource, HeroKey(a));
			}
		}
	}

	internal static void PutIcon(Border b, ImageSource img, double scale)
	{
		double num = Math.Round(b.Width * scale);
		System.Windows.Controls.Image image = new System.Windows.Controls.Image
		{
			Source = img,
			Width = num,
			Height = num,
			Stretch = Stretch.Uniform
		};
		RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
		b.Child = image;
		b.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		b.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		b.BorderThickness = new Thickness(1.0);
	}

	private static async Task<ImageSource> FetchIcon(AppItem a)
	{
		ImageSource img = null;
		try
		{
			CatalogApp catalog = a.Catalog;
			if ((object)catalog != null && catalog.IconUrl.Length > 0)
			{
				img = await AppIconFetcher.FromCatalogAsync(a.Catalog.IconUrl, 1L);
			}
			if (img == null && a.IsInstalled)
			{
				string name = ((a.InstalledName.Length > 0) ? a.InstalledName : a.Name);
				img = await Task.Run(() => AppIconFetcher.Installed(name));
			}
			if (img == null)
			{
				img = AppIconFetcher.Bundled(a.Id ?? "");
			}
			if (img == null && a.Site.Length > 0)
			{
				img = await AppIconFetcher.FromWebAsync((!string.IsNullOrEmpty(a.Id)) ? a.Id : a.Site, a.Site);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.icon", ex);
		}
		return img;
	}

	private Border MiniIcon(AppItem a, double size)
	{
		Border b = new Border
		{
			Width = size,
			Height = size,
			CornerRadius = new CornerRadius(Math.Round(size / 4.0)),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		if (a.Icon != null)
		{
			Put(a.Icon);
			return b;
		}
		Put(DefaultAppIcon);
		Fill();
		return b;
		async Task Fill()
		{
			AppItem appItem = a;
			ImageSource imageSource = await (appItem.IconTask ?? (appItem.IconTask = FetchIcon(a)));
			if (imageSource == null)
			{
				Put(DefaultAppIcon);
			}
			else
			{
				appItem = a;
				if (appItem.Icon == null)
				{
					appItem.Icon = imageSource;
				}
				Put(imageSource);
			}
		}
		void Put(ImageSource img)
		{
			PutIcon(b, img, 0.72);
		}
	}

	private void ClearGrid()
	{
		_shownList = new List<AppItem>();
		_grid.Clear();
	}

	private void FitCards()
	{
		_grid.FitCards();
	}

	private static Border Panel(UIElement child, Thickness margin)
	{
		Border border = new Border();
		border.Child = child;
		border.Margin = margin;
		border.Padding = new Thickness(14.0, 12.0, 14.0, 12.0);
		border.CornerRadius = new CornerRadius(14.0);
		border.BorderThickness = new Thickness(1.0);
		border.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		return border;
	}

	private static Border PillBox(System.Windows.Controls.TextBlock t)
	{
		t.FontSize = 12.0;
		t.FontWeight = FontWeights.SemiBold;
		return new Border
		{
			Child = t,
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(10.0, 3.0, 10.0, 4.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Center
		};
	}

	private static T Muted<T>(T t) where T : FrameworkElement
	{
		t.SetResourceReference(TextElement.ForegroundProperty, "TextMutedBrush");
		return t;
	}

	private static string Size(long b)
	{
		if (b < 1073741824)
		{
			if (b >= 1048576)
			{
				return $"{(double)b / 1048576.0:0.0} MB";
			}
			return $"{Math.Max(1L, b / 1024)} KB";
		}
		return $"{(double)b / 1073741824.0:0.0} GB";
	}

	private static int StableHash(string s)
	{
		int num = 23;
		string text = s ?? "";
		foreach (char c in text)
		{
			num = num * 31 + char.ToLowerInvariant(c);
		}
		return num;
	}

	private static SolidColorBrush Hex(string hex)
	{
		return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
	}

	private static List<InstalledApp> UnStoreApps(List<BloatwareItem> bloat)
	{
		List<StoreApp> list = StoreAppService.List();
		if (list == null)
		{
			return null;
		}
		Dictionary<string, BloatwareItem> byFam = (bloat ?? new List<BloatwareItem>()).Where((BloatwareItem b) => b.IsAppx && !string.IsNullOrEmpty(b.PackageFamilyName)).GroupBy((BloatwareItem b) => b.PackageFamilyName, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, BloatwareItem> g) => g.Key, (IGrouping<string, BloatwareItem> g) => g.First(), StringComparer.OrdinalIgnoreCase);
		return list.Select((StoreApp s) =>
		{
			byFam.TryGetValue(s.FamilyName, out var value);
			object icon = value?.AppIcon;
			InstalledApp installedApp = new InstalledApp();
			string text = value?.Name;
			installedApp.Name = ((text != null && text.Length > 0) ? text : s.DisplayName);
			installedApp.Publisher = s.Publisher;
			installedApp.Version = s.Version;
			installedApp.InstallDir = s.InstallLocation;
			installedApp.KeyName = s.FullName;
			installedApp.Store = true;
			installedApp.Silent = true;
			installedApp.Bloat = value != null && value.Category != BloatwareCategory.Other;
			installedApp.BloatRecommended = value != null && value.Safety == BloatwareSafety.Recommended;
			installedApp.InstallDate = s.Installed;
			installedApp.Bloatware = value;
			installedApp.Icon = icon;
			return installedApp;
		}).ToList();
	}

	private static void UnFixStoreBloat(List<InstalledApp> store, List<(string, string, DateTime)> hist)
	{
		if (store == null || store.Count == 0)
		{
			return;
		}
		try
		{
			HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
			HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (SoftwarePackage item in (SoftwareCenterService.LoadCachedCatalog()?.Trust?.Catalog)?.Packages ?? new List<SoftwarePackage>())
			{
				string[] array = new string[2] { item.NameEn, item.NameVi };
				for (int i = 0; i < array.Length; i++)
				{
					string text = DeepMatch.Norm(DeepMatch.Clean(array[i]));
					if (text.Length >= 3)
					{
						hashSet.Add(text);
					}
				}
				if (!string.IsNullOrEmpty(item.WingetId))
				{
					hashSet2.Add(item.WingetId);
				}
			}
			DateTime? osInstalled = BloatwareService.ReadOriginalOsInstallDate();
			foreach (InstalledApp item2 in store)
			{
				if (item2.Bloat || item2.BloatRecommended)
				{
					BloatwareItem bloatwareItem = item2.Bloatware as BloatwareItem;
					bool inCatalog = hashSet.Contains(DeepMatch.Norm(DeepMatch.Clean(item2.Name))) || (!string.IsNullOrEmpty(bloatwareItem?.WingetId) && hashSet2.Contains(bloatwareItem.WingetId)) || (!string.IsNullOrEmpty(bloatwareItem?.StoreProductId) && hashSet2.Contains(bloatwareItem.StoreProductId));
					bool hasValue = UninstallLogic.HistoryDate(item2.Name, hist, UninstallEngine.CleanName).HasValue;
					if (!UninstallLogic.StoreIsBloat(scanSaysBloat: true, inCatalog, hasValue, item2.InstallDate, osInstalled))
					{
						item2.Bloat = (item2.BloatRecommended = false);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Uninstall.StoreBloat", ex);
		}
	}

	private static void UnMarkAv(IEnumerable<InstalledApp> win32)
	{
		try
		{
			List<AvTool> tools = AvCleanService.Tools();
			List<string> wscProducts = (from p in AvCleanService.WscProducts()
				select p.Name).ToList();
			foreach (InstalledApp item in win32)
			{
				item.Av = !item.Store && AvCleanLogic.IsAv(item.Name, item.Publisher, wscProducts, tools);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("Uninstall.MarkAv", ex);
		}
	}

	private async Task UnSnapshotAsync(InstalledApp a, SysInfoWpf.Services.UninstallEntry e)
	{
		try
		{
			DeepTarget value = await Task.Run(() => DeepSystem.Snapshot(e, a.SharedUninstaller));
			lock (_unSnap)
			{
				_unSnap[a.Key] = value;
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Uninstall", "Warn", "snapshot " + a.Name, ex);
		}
	}

	private List<Leftover> UnScanAll(InstalledApp a, SysInfoWpf.Services.UninstallEntry e, string dir, LeftoverLevel lev, IEnumerable<RelatedTarget> related)
	{
		List<Leftover> old = UninstallEngine.Scan(e, dir, lev, related);
		DeepTarget value;
		lock (_unSnap)
		{
			_unSnap.TryGetValue(a.Key, out value);
		}
		if (value == null)
		{
			value = DeepSystem.Snapshot(e, a.SharedUninstaller);
		}
		DeepEnv env = DeepSystem.Env();
		if (!string.IsNullOrEmpty(dir) && DeepGuard.FolderAllowed(dir, env, installDir: true) && !value.Dirs.Any((string d) => string.Equals(d, dir, StringComparison.OrdinalIgnoreCase)))
		{
			value.Dirs.Add(dir.TrimEnd('\\'));
		}
		return DeepSystem.Merge(old, DeepSystem.Scan(value, lev));
	}

	private static DeepKind KindOf(Leftover l)
	{
		if (!(l.Deep is DeepItem deepItem))
		{
			if (!Enum.TryParse<DeepKind>(l.Kind.ToString(), out var result))
			{
				return DeepKind.Folder;
			}
			return result;
		}
		return deepItem.Kind;
	}

	private static (DeepTally Tally, List<Leftover> Failed, List<string> Backups, bool Reboot) UnClean(List<Leftover> items, string app)
	{
		List<Leftover> list = new List<Leftover>();
		List<string> list2 = new List<string>();
		List<Leftover> list3 = items.Where((Leftover i) => i.Checked && i.Deep == null).ToList();
		DeepTally item = default;
		bool flag = false;
		if (list3.Count > 0)
		{
			(int Ok, List<string> Failed, string BackupDir) r = UninstallEngine.Clean(list3, app, out var reboot);
			flag |= reboot;
			List<Leftover> list4 = list3.Where((Leftover i) => r.Failed.Any((string f) => f.StartsWith(i.Display + ": ", StringComparison.Ordinal))).ToList();
			list.AddRange(list4);
			item = item.Add(DeepTally.Of(list3.Except(list4).Select(KindOf)));
			if (Directory.Exists(r.BackupDir))
			{
				list2.Add(r.BackupDir);
			}
		}
		List<Leftover> list5 = items.Where((Leftover i) => i.Checked && i.Deep is DeepItem).ToList();
		if (list5.Count > 0)
		{
			foreach (Leftover item2 in list5)
			{
				((DeepItem)item2.Deep).Checked = true;
			}
			DeepCleaner.Result result = DeepCleaner.Clean(list5.Select((Leftover l) => (DeepItem)l.Deep), app);
			flag |= result.Reboot;
			HashSet<DeepItem> bad = new HashSet<DeepItem>(result.Failed);
			list.AddRange(list5.Where((Leftover l) => bad.Contains((DeepItem)l.Deep)));
			item = item.Add(result.Done);
			if (result.BackupDir.Length > 0)
			{
				list2.Add(result.BackupDir);
			}
		}
		return (Tally: item, Failed: list, Backups: list2, Reboot: flag);
	}

	private static (int Ok, int Failed) UnRestore(string dir)
	{
		if (DeepCleaner.IsDeepBackup(dir))
		{
			(int, int, int) tuple = DeepCleaner.Restore(dir);
			return (Ok: tuple.Item1, Failed: tuple.Item2);
		}
		return UninstallEngine.RestoreBackup(dir);
	}

	private async Task<(WizardItemKind Kind, string Vi, string En)> UnStoreRemoveAsync(InstalledApp a, string itemId)
	{
		var (text, item) = await StoreAppService.RemoveAsync(a.KeyName);
		if (text.Length > 0)
		{
			return (Kind: WizardItemKind.Failed, Vi: text, En: item);
		}
		string fam = StoreAppRules.FamilyOf(a.KeyName);
		if (!_unScan || fam.Length == 0)
		{
			return (Kind: WizardItemKind.Done, Vi: "Đã gỡ gói Store", En: "Store package removed");
		}
		List<DeepItem> list = await Task.Run(() => (!StoreAppService.Installed(fam)) ? DeepSystem.Scan(new DeepTarget
		{
			Name = a.Name,
			StoreFamily = fam
		}, LeftoverLevel.Safe) : new List<DeepItem>());
		_unLeft.RemoveAll((UnLeft x) => x.App.Key == a.Key);
		if (list.Count > 0)
		{
			_unLeft.Add(new UnLeft
			{
				App = a,
				ItemId = itemId,
				Items = list.Select(DeepSystem.ToLeftover).ToList()
			});
		}
		return (list.Count > 0) ? (Kind: WizardItemKind.Done, Vi: $"Đã gỡ gói Store · {list.Count} mục tàn dư chờ chọn", En: $"Store package removed · {list.Count} leftovers to review") : (Kind: WizardItemKind.Done, Vi: "Đã gỡ sạch gói Store", En: "Store package removed cleanly");
	}

	private async Task<(WizardItemKind Kind, string Vi, string En)> UnAvRunAsync(InstalledApp a, SysInfoWpf.Services.UninstallEntry e)
	{
		DeepTarget snap;
		lock (_unSnap)
		{
			_unSnap.TryGetValue(a.Key, out snap);
		}
		if (snap == null)
		{
			snap = await Task.Run(() => DeepSystem.Snapshot(e, a.SharedUninstaller));
		}
		AvTool tool = AvCleanLogic.ToolFor(a.Name, AvCleanService.Tools());
		var (avOutcome, tuple2) = await Dispatcher.InvokeAsync(() =>
		{
			AvCleanWindow avCleanWindow = new AvCleanWindow(this, a.Name, a.Publisher, e, snap, tool, null);
			avCleanWindow.ShowDialog();
			return (Outcome: avCleanWindow.Outcome, Message: avCleanWindow.Message);
		});
		return avOutcome switch
		{
			AvOutcome.Removed => (Kind: WizardItemKind.Done, Vi: tuple2.Item1, En: tuple2.Item2), 
			AvOutcome.PendingReboot => (Kind: WizardItemKind.Done, Vi: tuple2.Item1, En: tuple2.Item2), 
			AvOutcome.Failed => (Kind: WizardItemKind.Failed, Vi: tuple2.Item1, En: tuple2.Item2), 
			_ => (Kind: WizardItemKind.Stopped, Vi: "Đã huỷ gỡ sạch phần mềm diệt virus", En: "Antivirus clean removal cancelled"), 
		};
	}

	private void UnAvResumeCheck()
	{
		if (_unAvAsked)
		{
			return;
		}
		_unAvAsked = true;
		AvCleanState st = AvCleanService.LoadState();
		if (st == null || st.Stage == AvStage.Finished || st.Stage == AvStage.Started)
		{
			return;
		}
		Dispatcher.BeginInvoke((Action)(() =>
		{
			if (AppDialog.Show(this, L("Đang gỡ sạch " + st.Name + " dở dang (đã khởi động lại?). Tiếp tục kiểm tra phần còn sót và dọn tàn dư?", "The clean removal of " + st.Name + " is not finished (restarted?). Continue checking what is left and cleaning leftovers?"), L("Gỡ sạch phần mềm diệt virus", "Antivirus clean removal"), System.Windows.MessageBoxButton.YesNo, MessageBoxImage.Question, System.Windows.MessageBoxResult.Yes) == System.Windows.MessageBoxResult.Yes)
			{
				AvTool tool = AvCleanService.Tools().FirstOrDefault((AvTool t) => t.Slug == st.Slug);
				new AvCleanWindow(this, st.Name, st.Publisher, null, null, tool, st).ShowDialog();
				if (!_unWiz.IsRunning)
				{
					LoadUninstallAsync();
				}
			}
		}), DispatcherPriority.ApplicationIdle);
	}

	private System.Windows.Controls.Button BuildUnForceBtn()
	{
		_unForceBtn = SoftBtn(L("Gỡ cưỡng bức…", "Forced uninstall…"), L("Cho phần mềm hỏng / mất trình gỡ: chọn thư mục cài hoặc tệp chạy, CA05 quét phần còn sót theo cùng luật gỡ sạch rồi để bạn tick xoá.", "For broken apps / missing uninstallers: pick the install folder or program file, CA05 scans what is left with the same clean-removal rules, then you tick what to delete."), () =>
		{
			ContextMenu contextMenu = new ContextMenu
			{
				PlacementTarget = _unForceBtn,
				Placement = PlacementMode.Bottom
			};
			System.Windows.Controls.MenuItem menuItem = new System.Windows.Controls.MenuItem
			{
				Header = L("Chọn thư mục cài…", "Pick the install folder…")
			};
			System.Windows.Controls.MenuItem menuItem2 = new System.Windows.Controls.MenuItem
			{
				Header = L("Chọn tệp chạy (.exe)…", "Pick the program file (.exe)…")
			};
			menuItem.Click += (object _, RoutedEventArgs __) =>
			{
				UnForcedPick(exe: false);
			};
			menuItem2.Click += (object _, RoutedEventArgs __) =>
			{
				UnForcedPick(exe: true);
			};
			contextMenu.Items.Add(menuItem);
			contextMenu.Items.Add(menuItem2);
			contextMenu.IsOpen = true;
		});
		return _unForceBtn;
	}

	private void UnForcedPick(bool exe)
	{
		if (_unBusy)
		{
			return;
		}
		WizardHost unWiz = _unWiz;
		if (unWiz != null && unWiz.IsRunning)
		{
			return;
		}
		string text;
		if (exe)
		{
			OpenFileDialog openFileDialog = new OpenFileDialog
			{
				Title = L("Chọn tệp chạy của phần mềm cần gỡ", "Pick the program file of the app to remove"),
				Filter = L("Tệp chạy", "Programs") + " (*.exe)|*.exe",
				CheckFileExists = true
			};
			if (openFileDialog.ShowDialog(this) != true)
			{
				return;
			}
			text = openFileDialog.FileName;
		}
		else
		{
			OpenFolderDialog openFolderDialog = new OpenFolderDialog
			{
				Title = L("Chọn thư mục cài của phần mềm cần gỡ", "Pick the install folder of the app to remove")
			};
			if (openFolderDialog.ShowDialog(this) != true)
			{
				return;
			}
			text = openFolderDialog.FolderName;
		}
		DeepEnv env = DeepSystem.Env();
		string path = (exe ? (System.IO.Path.GetDirectoryName(text) ?? "") : text);
		if (DeepGuard.Forbidden(path, env) && !DeepGuard.FolderAllowed(path, env, installDir: true))
		{
			AppDialog.Show(this, L("Thư mục này thuộc Windows / thư mục hệ thống / thư mục gốc — CA05 không gỡ cưỡng bức ở đây.", "This folder belongs to Windows / is a system or root folder — CA05 will not force-remove here."), L("Gỡ cưỡng bức", "Forced uninstall"), System.Windows.MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		string productName = "";
		string company = "";
		if (exe)
		{
			try
			{
				FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(text);
				productName = versionInfo.ProductName ?? "";
				company = versionInfo.CompanyName ?? "";
			}
			catch (Exception)
			{
			}
		}
		DeepTarget target = DeepScanner.ForcedTarget(text, exe, productName, company, env);
		if (_unApps.FirstOrDefault((InstalledApp a) => !a.Store && a.Entry is SysInfoWpf.Services.UninstallEntry uninstallEntry2 && target.Dirs.Count > 0 && DeepMatch.InAny((uninstallEntry2.Location.Length > 0) ? uninstallEntry2.Location : UninstallLogic.ExePart(uninstallEntry2.Uninstall), target.Dirs))?.Entry is SysInfoWpf.Services.UninstallEntry uninstallEntry)
		{
			target.Name = uninstallEntry.Name;
			target.Publisher = uninstallEntry.Publisher;
			target.KeyName = uninstallEntry.KeyName;
			target.KeyRoot = RealDeepReg.RootOf(uninstallEntry.Hive, uninstallEntry.View);
			if (target.MainExe.Length == 0)
			{
				target.MainExe = UninstallLogic.ExeFromIcon(uninstallEntry.DisplayIcon);
			}
		}
		if (AppDialog.Show(this, L("Gỡ cưỡng bức \"" + target.Name + "\": KHÔNG chạy trình gỡ của phần mềm; CA05 dừng chương trình đang chạy từ thư mục này, quét phần còn sót theo cùng luật gỡ sạch, bạn xem và tick mục muốn xoá.", "Force-remove \"" + target.Name + "\": the app's own uninstaller is NOT run; CA05 stops programs running from this folder, scans what is left with the same clean-removal rules, and you review and tick what to delete."), L("Gỡ cưỡng bức", "Forced uninstall"), System.Windows.MessageBoxButton.OKCancel, MessageBoxImage.Exclamation, System.Windows.MessageBoxResult.Cancel) != System.Windows.MessageBoxResult.OK)
		{
			return;
		}
		Task sysTask = Task.Run(() =>
		{
			DeepSystemView sys = DeepSystem.ReadSystem(firewall: false);
			var (services, tasks) = DeepSnapshotLogic.Related(target.Dirs, sys, env.WindowsDir);
			target.Services = services;
			target.Tasks = tasks;
		});
		DeepCleanWindow deepCleanWindow = new DeepCleanWindow(this, L("Gỡ cưỡng bức: " + target.Name, "Forced uninstall: " + target.Name), L("Mục in đậm chắc chắn thuộc phần mềm (đã tick sẵn); mục chưa chắc để trống. Xem lại rồi bấm Xoá.", "Bold items surely belong to the app (pre-ticked); unsure items are left unticked. Review, then press Delete."), target.Name, (LeftoverLevel lv) =>
		{
			sysTask.Wait();
			return DeepSystem.Scan(target, lv);
		}, LeftoverLevel.Moderate, () => Task.Run(() =>
		{
			foreach (string dir in target.Dirs)
			{
				try
				{
					UninstallEngine.StopRelated(from r in UninstallEngine.FindRelated(dir)
						where r.Kind == RelatedKind.Process
						select r);
				}
				catch (Exception ex2)
				{
					Diag.Silent("Uninstall.ForceStop", ex2);
				}
			}
		}));
		deepCleanWindow.ShowDialog();
		if (deepCleanWindow.Deleted.Total <= 0)
		{
			return;
		}
		foreach (string item in UninstallEngine.PendingUndoBackups())
		{
			if (!_unBackups.Contains(item, StringComparer.OrdinalIgnoreCase))
			{
				_unBackups.Add(item);
			}
		}
		LoadUninstallAsync();
		RefreshAfterUninstallAsync();
	}

	private void BuildDock()
	{
		_appsPage.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		_appsPage.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		_appsPage.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		_appsPage.ColumnDefinitions.Add(_dockCol);
		StackPanel stackPanel = new StackPanel();
		_btnDockClose = new System.Windows.Controls.Button
		{
			Content = L("Đóng", "Close"),
			Padding = new Thickness(12.0, 4.0, 12.0, 4.0)
		};
		_btnDockClose.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		_btnDockClose.Click += (object _, RoutedEventArgs __) =>
		{
			SetDockOpen(open: false);
		};
		DockPanel.SetDock(_btnDockClose, Dock.Right);
		_dockTitle.FontSize = 15.0;
		_dockTitle.FontWeight = FontWeights.Bold;
		_dockTitle.VerticalAlignment = VerticalAlignment.Center;
		_dockTitle.TextTrimming = TextTrimming.CharacterEllipsis;
		_dockHead = new Border
		{
			Child = new DockPanel
			{
				Children = 
				{
					(UIElement)_btnDockClose,
					(UIElement)_dockTitle
				}
			},
			Padding = new Thickness(16.0, 8.0, 12.0, 8.0),
			BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0),
			Visibility = Visibility.Collapsed
		};
		_dockHead.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		_dockSel.Children.Add(_detail);
		stackPanel.Children.Add(_dockSel);
		stackPanel.Children.Add(BuildPickPlan());
		stackPanel.Children.Add(_newPcPlanHost);
		_dockQueue.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = L("Hàng đợi", "Queue"),
			FontSize = 16.0,
			FontWeight = FontWeights.Bold,
			Margin = new Thickness(16.0, 16.0, 16.0, 8.0)
		});
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = L("Chưa có app nào đang cài", "No apps installing yet"),
			FontSize = 13.5,
			FontWeight = FontWeights.SemiBold
		});
		stackPanel2.Children.Add(Muted(new System.Windows.Controls.TextBlock
		{
			Text = L("Bấm Cài là hàng đợi chạy ngay tại đây.", "Press Install and the queue runs right here."),
			FontSize = 13.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		}));
		_queueEmpty = Panel(stackPanel2, new Thickness(12.0, 0.0, 12.0, 0.0));
		_queueEmpty.CornerRadius = new CornerRadius(8.0);
		_dockQueue.Children.Add(_queueEmpty);
		_dockQueue.Children.Add(_progressBox);
		stackPanel.Children.Add(_dockQueue);
		_dockScroll = new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		Grid grid = new Grid();
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		Grid.SetRow(_dockScroll, 1);
		Grid.SetRow(_planGoBar, 2);
		grid.Children.Add(_dockHead);
		grid.Children.Add(_dockScroll);
		grid.Children.Add(_planGoBar);
		_dock = new Border
		{
			Child = grid,
			RenderTransform = _dockSlide
		};
		_dock.Resources.MergedDictionaries.Add(new ResourceDictionary
		{
			Source = new Uri("pack://application:,,,/Wpf.Ui;component/Resources/Fonts.xaml")
		});
		_dock.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		AutomationProperties.SetName(_dock, L("Chi tiết ứng dụng", "App details"));
		_appsPage.Children.Add(_cardsHost);
		_appsPage.Children.Add(_dock);
		Grid.SetRow(_footer, 1);
		_appsPage.Children.Add(_footer);
		ApplyDockMode();
	}

	private void ApplyDockMode()
	{
		if (_dock == null)
		{
			return;
		}
		double num;
		if (ActualWidth > 0.0)
		{
			num = ActualWidth;
		}
		else
		{
			num = (double.IsNaN(Width) ? 1180.0 : Width);
		}
		bool flag = HubListLogic.DockOverlay(num - _sideCol.Width.Value - 320.0);
		double num2 = Math.Min(380.0, Math.Max(260.0, num - 32.0));
		Grid.SetRowSpan(_cardsHost, (flag || !IsNewPc) ? 1 : 2);
		if (flag == _overlay && _dockLaidOut)
		{
			if (flag)
			{
				_dock.Width = num2;
				PaintDock();
			}
			return;
		}
		_overlay = flag;
		_dockLaidOut = true;
		_newPc?.SetPlanHidden(flag);
		_dockCol.Width = new GridLength(flag ? 0.0 : 320.0);
		Grid.SetRow(_dock, 0);
		Grid.SetColumn(_dock, (!flag) ? 1 : 0);
		Grid.SetColumnSpan(_dock, (!flag) ? 1 : 2);
		Grid.SetRowSpan(_dock, flag ? 1 : 2);
		System.Windows.Controls.Panel.SetZIndex(_dock, flag ? 10 : 0);
		_dock.HorizontalAlignment = (flag ? HorizontalAlignment.Right : HorizontalAlignment.Stretch);
		_dock.Width = (flag ? num2 : double.NaN);
		_dock.BorderThickness = (flag ? new Thickness(1.0, 1.0, 1.0, 0.0) : new Thickness(1.0, 0.0, 0.0, 0.0));
		_dock.SetResourceReference(Border.BorderBrushProperty, flag ? "LineStrongBrush" : "LineBrush");
		_dockHead.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (_pNow.Parent is StackPanel stackPanel)
		{
			stackPanel.Children.Remove(_pNow);
			stackPanel.Children.Insert((!flag) ? stackPanel.Children.Count : 0, _pNow);
		}
		_dockOpen = false;
		_dock.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
		_dockSlide.X = 0.0;
		PaintDock();
		FitCards();
	}

	private void SetDockOpen(bool open)
	{
		if (_dock == null || open == _dockOpen)
		{
			return;
		}
		_dockOpen = open;
		if (!_overlay)
		{
			PaintDock();
			_dockScroll?.ScrollToTop();
			return;
		}
		_dock.Visibility = ((!open) ? Visibility.Collapsed : Visibility.Visible);
		if (open)
		{
			double fromValue = (double.IsNaN(_dock.Width) ? 320.0 : _dock.Width);
			_dockSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(fromValue, 0.0, TimeSpan.FromMilliseconds(200L))
			{
				EasingFunction = new CubicEase
				{
					EasingMode = EasingMode.EaseOut
				}
			});
		}
		PaintDock();
	}

	private void PaintDock()
	{
		if (_dock != null)
		{
			bool flag = IsUninstall || IsHistory;
			if (!_overlay)
			{
				_dockCol.Width = new GridLength(flag ? 0.0 : 320.0);
				_dock.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
			}
			else if (flag && _dockOpen)
			{
				SetDockOpen(open: false);
			}
			PaintDetail();
			NewPcSetupPanel newPc = _newPc;
			bool flag2 = newPc != null && newPc.Visibility == Visibility.Visible;
			_dockQueue.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
			_queueEmpty.Visibility = ((_progressBox.Visibility == Visibility.Visible || _progressBox.Parent != _dockQueue) ? Visibility.Collapsed : Visibility.Visible);
			bool flag3 = !_overlay && _dockOpen && _detailFor != null && !flag2;
			_dockHead.Visibility = ((!(_overlay | flag3)) ? Visibility.Collapsed : Visibility.Visible);
			PaintPickPlan(!_overlay && !flag3 && !flag2 && !flag && PageKind(_navKey) == "apps");
			_dockTitle.Text = (flag2 ? L("Kế hoạch và hàng đợi", "Plan and queue") : L("Chi tiết ứng dụng", "App details"));
			double bottom = (((_overlay & flag2) && _newPc.Content is Grid grid && grid.RowDefinitions.Count > 2) ? grid.RowDefinitions[2].ActualHeight : 0.0);
			_dock.Margin = new Thickness(0.0, 0.0, 0.0, bottom);
		}
	}

	private FrameworkElement BuildPickPlan()
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = L("Kế hoạch cài đặt", "Install plan"),
			FontSize = 18.0,
			FontWeight = FontWeights.Bold,
			VerticalAlignment = VerticalAlignment.Center
		});
		_planCountPill = new Border
		{
			Child = _planCount,
			CornerRadius = new CornerRadius(11.0),
			MinWidth = 24.0,
			Padding = new Thickness(8.0, 1.0, 8.0, 2.0),
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		_planCountPill.SetResourceReference(Border.BackgroundProperty, "HubAccentBrush");
		stackPanel.Children.Add(_planCountPill);
		_pickPlan.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel();
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = L("Tổng dung lượng tải", "Total download size"),
			FontSize = 12.5
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubSubTextBrush");
		stackPanel2.Children.Add(textBlock);
		stackPanel2.Children.Add(_planSize);
		stackPanel2.Children.Add(Muted(_planSizeNote));
		_planSizeBox = new Border
		{
			Child = stackPanel2,
			CornerRadius = new CornerRadius(12.0),
			Padding = new Thickness(14.0, 10.0, 14.0, 12.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		_planSizeBox.SetResourceReference(Border.BackgroundProperty, "HubCanvasBrush");
		_planSizeBox.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		_pickPlan.Children.Add(_planSizeBox);
		_planEmpty.Text = L("Chưa chọn phần mềm nào. Bấm vào thẻ để thêm vào kế hoạch.", "No apps selected yet. Click a card to add it to the plan.");
		_pickPlan.Children.Add(Muted(_planEmpty));
		_pickPlan.Children.Add(_planList);
		_pickPlan.Children.Add(_planTerms);
		_planGo = new System.Windows.Controls.Button
		{
			MinHeight = 50.0,
			FontSize = 16.0,
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		_planGo.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		ToolTipService.SetShowOnDisabled(_planGo, value: true);
		_planGo.Click += (object _, RoutedEventArgs __) =>
		{
			SetStep(HubStep.Review);
		};
		_planGoBar = new Border
		{
			Child = _planGo,
			Padding = new Thickness(18.0, 10.0, 18.0, 16.0),
			BorderThickness = new Thickness(0.0, 1.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed
		};
		_planGoBar.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		AutomationProperties.SetName(_pickPlan, L("Kế hoạch cài đặt", "Install plan"));
		_pickPlan.Visibility = Visibility.Collapsed;
		return _pickPlan;
	}

	private void PaintPickPlan(bool show)
	{
		_pickPlan.Visibility = ((!show) ? Visibility.Collapsed : Visibility.Visible);
		if (_planGoBar != null)
		{
			_planGoBar.Visibility = _pickPlan.Visibility;
		}
		if (_btnNext != null)
		{
			_btnNext.Visibility = (show ? Visibility.Collapsed : Visibility.Visible);
		}
		if (!show || _planGo == null)
		{
			return;
		}
		List<AppItem> list = Picked();
		int count = list.Count;
		_planCount.Text = count.ToString();
		_planCountPill.Visibility = ((count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		_planEmpty.Visibility = ((count != 0) ? Visibility.Collapsed : Visibility.Visible);
		string text = Signature(list);
		if (text != _planSig)
		{
			_planSig = text;
			_planList.Children.Clear();
			foreach (AppItem item3 in list)
			{
				_planList.Children.Add(PlanRow(item3));
			}
			(long Known, int Missing) tuple = HubListLogic.DownloadTotal(list.Select((AppItem a) => HubListLogic.PlanSize(a.Catalog)));
			long item = tuple.Known;
			int item2 = tuple.Missing;
			string text2 = HubListLogic.DownloadTotalText(item, item2);
			_planSizeBox.Visibility = ((text2 == null) ? Visibility.Collapsed : Visibility.Visible);
			_planSize.Text = text2 ?? "";
			_planSizeNote.Text = ((item2 > 0) ? L($"Chưa tính {item2} gói danh mục không ghi dung lượng", $"Excludes {item2} packages with no listed size") : "");
			_planSizeNote.Visibility = ((item2 <= 0) ? Visibility.Collapsed : Visibility.Visible);
		}
		bool flag = Consented(list);
		string text3 = ((count == 0) ? "" : $"{flag}|{count}");
		if (text3 != _planTermsKey)
		{
			_planTermsKey = text3;
			Border planTerms = _planTerms;
			UIElement child;
			if (count != 0)
			{
				child = (flag ? PlanAgreedBox(count) : WizardLook.InfoBox(L("Điều khoản", "Terms"), L("Bạn sẽ đọc và đồng ý điều khoản của từng phần mềm ở bước 2.", "You will read and accept each app's terms in step 2.")));
			}
			else
			{
				child = null;
			}
			planTerms.Child = child;
		}
		int num = Enumerable.Count(list, (AppItem a) => a.HasUpdate);
		int num2 = Enumerable.Count(list, (AppItem a) => a.IsInstalled && !a.HasUpdate);
		System.Windows.Controls.Button planGo = _planGo;
		string content;
		if (count != 0)
		{
			if (num == count)
			{
				content = L($"Cập nhật {count} phần mềm", (count == 1) ? "Update 1 app" : $"Update {count} apps");
			}
			else if (num2 == count)
			{
				content = L($"Cài lại {count} phần mềm", (count == 1) ? "Reinstall 1 app" : $"Reinstall {count} apps");
			}
			else
			{
				content = ((num > 0) ? L($"Cài / cập nhật {count} phần mềm", (count == 1) ? "Install / update 1 app" : $"Install / update {count} apps") : L($"Cài {count} phần mềm", (count == 1) ? "Install 1 app" : $"Install {count} apps"));
			}
		}
		else
		{
			content = L("Chọn ứng dụng để cài", "Select apps to install");
		}
		planGo.Content = content;
		_planGo.IsEnabled = _btnNext?.IsEnabled ?? false;
		_planGo.ToolTip = _btnNext?.ToolTip;
	}

	private Border PlanAgreedBox(int n)
	{
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = L($"Điều khoản: đã đồng ý {n}/{n}", $"Terms: accepted {n}/{n}"),
			FontSize = 13.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		};
		System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
		{
			Text = L("Mỗi phần mềm một điều khoản riêng; xem lại ở bước 2.", "Each app has its own terms; review them in step 2."),
			FontSize = 13.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubPillOkFg");
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(element);
		Border border = new Border();
		border.Child = stackPanel;
		border.CornerRadius = new CornerRadius(14.0);
		border.Padding = new Thickness(16.0, 12.0, 16.0, 14.0);
		border.BorderThickness = new Thickness(1.0);
		border.SetResourceReference(Border.BackgroundProperty, "HubOkPanelBg");
		border.SetResourceReference(Border.BorderBrushProperty, "HubOkPanelBorderBrush");
		return border;
	}

	private FrameworkElement PlanRow(AppItem a)
	{
		string text = L("Bỏ chọn " + a.Name, "Deselect " + a.Name);
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = "✕",
			Padding = new Thickness(9.0, 3.0, 9.0, 4.0),
			MinHeight = 0.0,
			VerticalAlignment = VerticalAlignment.Center,
			ToolTip = text,
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		AutomationProperties.SetName(button, text);
		button.Click += (object _, RoutedEventArgs __) =>
		{
			a.Selected = false;
			ForgetDetailIfUnpicked(a);
			RenderStates();
		};
		DockPanel dockPanel = new DockPanel();
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		Border border = MiniIcon(a, 36.0);
		border.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
		DockPanel.SetDock(border, Dock.Left);
		dockPanel.Children.Add(border);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = a.Name,
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		long num = HubListLogic.PlanSize(a.Catalog);
		if (num > 0)
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = StorageToolsService.FormatBytes(num),
				FontSize = 12.5
			};
			textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubSubTextBrush");
			stackPanel.Children.Add(textBlock);
		}
		dockPanel.Children.Add(stackPanel);
		Border border2 = new Border();
		border2.Child = dockPanel;
		border2.Padding = new Thickness(0.0, 8.0, 0.0, 8.0);
		border2.BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0);
		border2.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		return border2;
	}

	private StackPanel BuildExtBrowseBox()
	{
		_extBrowseBox = new StackPanel
		{
			Margin = new Thickness(0.0, 2.0, 0.0, 6.0),
			Visibility = Visibility.Collapsed
		};
		AutomationProperties.SetName(_extBrowseBox, L("Khám phá Chrome Web Store", "Browse Chrome Web Store"));
		return _extBrowseBox;
	}

	private ExtBrowseState ExtBrowseOf(string slug)
	{
		if (!_extBrowse.TryGetValue(slug, out var value))
		{
			value = (_extBrowse[slug] = new ExtBrowseState());
		}
		return value;
	}

	private async Task ExtBrowseLoadAsync(bool more)
	{
		if (!ExtBrowseOn)
		{
			return;
		}
		string slug = _extBrowseSlug;
		ExtBrowseState st = ExtBrowseOf(slug);
		if (st.Loading || (!more && st.NextView > 0 && st.Err == ExtWebError.None) || st.NextView >= ExtBrowseLogic.ViewCount(slug))
		{
			PaintExtBrowse();
			return;
		}
		int view = st.NextView;
		bool en = LanguageManager.IsEnglish;
		string url = ExtBrowseLogic.CategoryUrl(slug, view, en);
		if (url.Length == 0)
		{
			return;
		}
		string key = ExtBrowseLogic.CacheKey(slug, view);
		st.Err = ExtWebError.None;
		st.ParseFailed = false;
		if (ExtWebCacheMem.TryGet(key, en, out var items))
		{
			ExtBrowseTake(st, slug, view, items);
			PaintExtBrowse();
			return;
		}
		_extBrowseCts?.Cancel();
		CancellationTokenSource cts = (_extBrowseCts = new CancellationTokenSource());
		st.Loading = true;
		PaintExtBrowse();
		List<ExtWebItem> items2 = null;
		ExtWebError err = ExtWebError.None;
		try
		{
			TimeSpan timeSpan = _extWebLastCall + TimeSpan.FromSeconds(1L) - DateTime.UtcNow;
			if (timeSpan > TimeSpan.Zero)
			{
				await Task.Delay(timeSpan, cts.Token);
			}
			_extWebLastCall = DateTime.UtcNow;
			using HttpResponseMessage resp = await ExtStoreHttp.GetAsync(url, cts.Token);
			err = ExtWebSearchLogic.ErrorOf((int)resp.StatusCode);
			switch (err)
			{
			case ExtWebError.None:
				items2 = ExtWebSearchLogic.ParseStoreHtml(await resp.Content.ReadAsStringAsync(cts.Token));
				break;
			default:
				err = ExtWebError.Network;
				break;
			case ExtWebError.RateLimited:
				break;
			}
		}
		catch (OperationCanceledException) when (cts.IsCancellationRequested)
		{
			st.Loading = false;
			return;
		}
		catch (Exception ex2) when ((ex2 is HttpRequestException || ex2 is TaskCanceledException || ex2 is IOException || ex2 is InvalidOperationException) ? true : false)
		{
			err = ExtWebError.Network;
			Diag.Silent("InstallHub.extBrowse", ex2);
		}
		st.Loading = false;
		if (err == ExtWebError.None)
		{
			if (items2.Count > 0 || view > 0)
			{
				ExtWebCacheMem.Put(key, en, items2);
			}
			if (items2.Count == 0 && view == 0)
			{
				st.ParseFailed = true;
			}
			else
			{
				ExtBrowseTake(st, slug, view, items2);
			}
		}
		else
		{
			st.Err = err;
		}
		if (cts == _extBrowseCts)
		{
			PaintExtBrowse();
		}
	}

	private static void ExtBrowseTake(ExtBrowseState st, string slug, int view, List<ExtWebItem> items)
	{
		ExtBrowseLogic.Merge(st.Items, items);
		st.NextView = view + 1;
		if (items.Count == 0)
		{
			st.NextView = ExtBrowseLogic.ViewCount(slug);
		}
	}

	private void PaintExtBrowse()
	{
		if (_extBrowseBox == null)
		{
			return;
		}
		_extBrowseBox.Children.Clear();
		_extShownBrowse.Clear();
		if (!ExtBrowseOn || ExtWebSearchLogic.NormalizeQuery(_extSearch?.Text) != null)
		{
			_extBrowseBox.Visibility = Visibility.Collapsed;
			return;
		}
		_extBrowseBox.Visibility = Visibility.Visible;
		bool isEnglish = LanguageManager.IsEnglish;
		ExtStoreCategory extStoreCategory = ExtBrowseLogic.Find(_extBrowseSlug) ?? ExtBrowseLogic.Categories[0];
		ExtBrowseState extBrowseState = ExtBrowseOf(extStoreCategory.Slug);
		_extBrowseBox.Children.Add(ExtStoreHeader(L("Khám phá Chrome Web Store", "Browse Chrome Web Store"), extBrowseState.Items.Count > 1));
		_extBrowseBox.Children.Add(Muted(new System.Windows.Controls.TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			Margin = new Thickness(2.0, 0.0, 0.0, 2.0),
			Text = ExtBrowseLogic.Intro(ExtCatalog.Count, isEnglish)
		}));
		_extBrowseBox.Children.Add(Muted(new System.Windows.Controls.TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			Margin = new Thickness(2.0, 0.0, 0.0, 8.0),
			Text = L("Kết quả lấy thẳng từ cửa hàng của Google. Cài vào trình duyệt đã chọn ở ô Cài vào (Chrome / Edge).", "Results come straight from Google's store. Installs to the browser chosen in Install into (Chrome / Edge).")
		}));
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		foreach (ExtStoreCategory category in ExtBrowseLogic.Categories)
		{
			bool flag = category.Slug == extStoreCategory.Slug;
			System.Windows.Controls.Button button = new System.Windows.Controls.Button
			{
				Content = category.Name(isEnglish),
				Padding = new Thickness(10.0, 4.0, 10.0, 4.0),
				FontSize = 12.5,
				Margin = new Thickness(0.0, 0.0, 6.0, 6.0)
			};
			button.SetResourceReference(FrameworkElement.StyleProperty, flag ? "HubBtnMain" : "HubBtnSoft");
			AutomationProperties.SetName(button, L("Danh mục " + category.NameVi, "Category " + category.NameEn));
			string slug = category.Slug;
			button.Click += (object _, RoutedEventArgs __) =>
			{
				_extBrowseSlug = slug;
				PaintExtBrowse();
				_ = ExtBrowseLoadAsync(more: false);
			};
			wrapPanel.Children.Add(button);
		}
		_extBrowseBox.Children.Add(wrapPanel);
		List<string> catalogChromeIds = (from e in ExtCatalog
			where e.ChromeId.Length > 0
			select e.ChromeId).ToList();
		List<ExtWebItem> list = ExtRowLogic.Sort(ExtWebSearchLogic.Filter(extBrowseState.Items, ExtWebConfig, catalogChromeIds, out var belowThreshold, 400), _extSort);
		if (extBrowseState.Items.Count > 0)
		{
			_extBrowseBox.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = ExtBrowseLogic.CountLine(list.Count, extStoreCategory.Name(isEnglish), isEnglish),
				FontSize = 13.0,
				FontWeight = FontWeights.SemiBold,
				Margin = new Thickness(2.0, 0.0, 0.0, 6.0)
			}));
		}
		string text;
		if (extBrowseState.Loading && extBrowseState.Items.Count == 0)
		{
			text = L("Đang tải danh mục từ Chrome Web Store…", "Loading the category from the Chrome Web Store…");
		}
		else if (extBrowseState.Err != ExtWebError.None)
		{
			text = ExtWebSearchLogic.ErrorText(extBrowseState.Err, isEnglish);
		}
		else if (extBrowseState.ParseFailed)
		{
			text = L("Không đọc được trang danh mục của cửa hàng — gõ tên tiện ích vào ô tìm để tìm.", "Could not read the store's category page — type an extension name in the search box instead.");
		}
		else if (extBrowseState.NextView > 0 && list.Count == 0 && belowThreshold > 0)
		{
			text = ExtWebSearchLogic.ThresholdText(belowThreshold, ExtWebConfig, isEnglish);
		}
		else
		{
			text = ((extBrowseState.NextView > 0 && list.Count == 0) ? L("Không có tiện ích nào qua bộ lọc của CA05 trong danh mục này.", "No extensions in this category pass CA05's filter.") : "");
		}
		if (text.Length > 0)
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = text,
				TextWrapping = TextWrapping.Wrap,
				FontSize = 13.0,
				Margin = new Thickness(4.0, 2.0, 4.0, 8.0)
			};
			textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, (extBrowseState.Err != ExtWebError.None || extBrowseState.ParseFailed) ? "WarnBrush" : "TextMutedBrush");
			_extBrowseBox.Children.Add(textBlock);
		}
		if (list.Count > 0)
		{
			CardFlowPanel cardFlowPanel = ExtRowsGroup(_extBrowseBox);
			foreach (ExtWebItem item in list)
			{
				cardFlowPanel.Children.Add(ExtWebRow(item, _extShownBrowse));
			}
		}
		if (list.Count > 0 && belowThreshold > 0)
		{
			_extBrowseBox.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = ExtWebSearchLogic.ThresholdText(belowThreshold, ExtWebConfig, isEnglish),
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(4.0, 2.0, 4.0, 6.0)
			}));
		}
		bool num = extBrowseState.NextView > 0 && extBrowseState.NextView < ExtBrowseLogic.ViewCount(extStoreCategory.Slug);
		bool retry = extBrowseState.Err != ExtWebError.None && !extBrowseState.Loading;
		if ((num | retry) || (extBrowseState.Loading && extBrowseState.Items.Count > 0))
		{
			System.Windows.Controls.Button button2 = new System.Windows.Controls.Button
			{
				Content = (retry ? L("Thử lại", "Try again") : (extBrowseState.Loading ? L("Đang tải…", "Loading…") : L("Xem thêm", "Load more"))),
				Padding = new Thickness(16.0, 6.0, 16.0, 6.0),
				FontSize = 13.0,
				HorizontalAlignment = HorizontalAlignment.Center,
				Margin = new Thickness(0.0, 6.0, 0.0, 8.0),
				IsEnabled = !extBrowseState.Loading
			};
			button2.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
			AutomationProperties.SetName(button2, L("Xem thêm tiện ích trong " + extStoreCategory.NameVi, "Load more extensions in " + extStoreCategory.NameEn));
			button2.Click += (object _, RoutedEventArgs __) =>
			{
				_ = ExtBrowseLoadAsync(!retry);
			};
			_extBrowseBox.Children.Add(button2);
		}
		else if (extBrowseState.NextView > 0 && !extBrowseState.Loading)
		{
			_extBrowseBox.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				TextWrapping = TextWrapping.Wrap,
				FontSize = 12.5,
				Margin = new Thickness(4.0, 6.0, 4.0, 8.0),
				Text = L("Đã hiện hết những gì trang danh mục của cửa hàng cho xem. Muốn tìm tiện ích khác, gõ tên hoặc công dụng vào ô tìm.", "That's everything the store's category page shows. To find other extensions, type a name or purpose in the search box.")
			}));
		}
	}

	private FrameworkElement BuildExtBulkBar()
	{
		WrapPanel wrap = new WrapPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		AutomationProperties.SetName(wrap, L("Thao tác với tiện ích đã chọn", "Actions for selected extensions"));
		_extBulkMore.Clear();
		string text = L("Chọn tất cả (đang hiện)", "Select all (shown)");
		_extSelAll = Btn(text, text, L("Tick mọi tiện ích đang hiện trong danh sách.", "Ticks every extension shown in the list."), "HubBtnSoft");
		_extSelAll.Click += (object _, RoutedEventArgs __) =>
		{
			ExtSelectShown();
		};
		string text2 = L("Bỏ chọn", "Clear selection");
		_extSelNone = Btn(text2, text2, L("Bỏ tick mọi tiện ích đã chọn.", "Unticks every selected extension."), "HubBtnSoft");
		_extSelNone.Click += (object _, RoutedEventArgs __) =>
		{
			_extPicked.Clear();
			_extWebPicked.Clear();
			_extInstPicked.Clear();
			PaintExtList();
		};
		_extBulkMore.Add(_extSelNone);
		_extBulkSel = Label("", new Thickness(4.0, 0.0, 14.0, 6.0));
		bool[] array = new bool[2] { true, false };
		foreach (bool flag in array)
		{
			Label(flag ? L("Cài vào:", "Install into:") : L("Gỡ khỏi:", "Remove from:"), new Thickness((!flag) ? 8 : 0, 0.0, 6.0, 6.0));
			ExtTarget[] array2 = new ExtTarget[3]
			{
				ExtTarget.Chrome,
				ExtTarget.Edge,
				ExtTarget.Both
			};
			foreach (ExtTarget extTarget in array2)
			{
				string text3 = ((!flag) ? (extTarget switch
				{
					ExtTarget.Chrome => L("Gỡ khỏi Chrome", "Remove from Chrome"), 
					ExtTarget.Edge => L("Gỡ khỏi Edge", "Remove from Edge"), 
					_ => L("Gỡ khỏi cả hai", "Remove from both"), 
				}) : (extTarget switch
				{
					ExtTarget.Chrome => L("Cài vào Chrome", "Install to Chrome"), 
					ExtTarget.Edge => L("Cài vào Edge", "Install to Edge"), 
					_ => L("Cài vào cả hai", "Install to both"), 
				}));
				string name = text3;
				System.Windows.Controls.Button button = Btn(TargetName(extTarget), name, flag ? L("Cài các tiện ích đã tick vào trình duyệt này.", "Installs the ticked extensions into this browser.") : L("Gỡ các tiện ích đã tick khỏi trình duyệt này (khoá của CA05 bị xoá; tiện ích bạn tự cài thì mở trang tiện ích để bạn bấm Xoá).", "Removes the ticked extensions from this browser (CA05's key is deleted; for ones you installed yourself, the extensions page opens so you can click Remove)."), "HubBtnSoft");
				ActionGlyph.Set(button, flag ? "\ue896" : "\ue74d");
				bool inst = flag;
				ExtTarget target = extTarget;
				button.Click += (object _, RoutedEventArgs __) =>
				{
					_ = ExtBulkAsync(inst, target);
				};
				_extBulkBtns[(flag, extTarget)] = button;
				_extBulkMore.Add(button);
			}
		}
		foreach (UIElement item in _extBulkMore)
		{
			item.Visibility = Visibility.Collapsed;
		}
		return wrap;
		System.Windows.Controls.Button Btn(string content, string value, string tip, string style)
		{
			System.Windows.Controls.Button button2 = new System.Windows.Controls.Button
			{
				Content = content,
				ToolTip = tip,
				Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
				FontSize = 12.5,
				Margin = new Thickness(0.0, 0.0, 6.0, 6.0),
				MinHeight = 0.0
			};
			button2.SetResourceReference(FrameworkElement.StyleProperty, style);
			AutomationProperties.SetName(button2, value);
			wrap.Children.Add(button2);
			return button2;
		}
		System.Windows.Controls.TextBlock Label(string text4, Thickness margin)
		{
			System.Windows.Controls.TextBlock textBlock = Muted(new System.Windows.Controls.TextBlock
			{
				Text = text4,
				FontSize = 12.5,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = margin
			});
			wrap.Children.Add(textBlock);
			_extBulkMore.Add(textBlock);
			return textBlock;
		}
	}

	private void ExtSelectShown()
	{
		_extPicked.UnionWith(_extShownCat);
		foreach (KeyValuePair<string, ExtWebItem> item in _extShownWeb.Concat(_extShownBrowse))
		{
			_extWebPicked[item.Key] = item.Value;
		}
		foreach (KeyValuePair<string, string> item2 in _extShownInst)
		{
			_extInstPicked[item2.Key] = item2.Value;
		}
		PaintExtList();
	}

	private void PaintExtBulkBar()
	{
		if (_extBulkSel == null)
		{
			return;
		}
		int extPickedCount = ExtPickedCount;
		_extBulkSel.Text = L($"Đã chọn {extPickedCount}", $"{extPickedCount} selected");
		_extSelAll.IsEnabled = !_extBusy && _extShownCat.Count + _extShownWeb.Count + _extShownBrowse.Count + _extShownInst.Count > 0;
		_extSelNone.IsEnabled = !_extBusy && extPickedCount > 0;
		foreach (UIElement item in _extBulkMore)
		{
			item.Visibility = ((extPickedCount <= 0) ? Visibility.Collapsed : Visibility.Visible);
		}
		List<ExtBulkItem> list = ((extPickedCount > 0 && _extSnap != null) ? ExtBulkItems(out var _) : new List<ExtBulkItem>());
		List<BrowserKind> present = _extSnap?.Present.ToList() ?? new List<BrowserKind>();
		foreach (KeyValuePair<(bool, ExtTarget), System.Windows.Controls.Button> extBulkBtn in _extBulkBtns)
		{
			extBulkBtn.Value.IsEnabled = !_extBusy && _extSnap != null && list.Count > 0 && ExtBulkLogic.Plan(list, extBulkBtn.Key.Item1, extBulkBtn.Key.Item2, present).Count > 0;
		}
	}

	private bool ExtRegKey(BrowserKind b, string id)
	{
		try
		{
			return BrowserExtLogic.HasRegistryInstall(new Win32ExtRegistry(), b, id, _extSnap?.Is64 ?? Environment.Is64BitOperatingSystem);
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException) ? true : false)
		{
			return false;
		}
	}

	private ExtBulkItem ExtCatBulkItem(BrowserExtension e)
	{
		return new ExtBulkItem
		{
			Key = e.Id,
			Name = e.DisplayName,
			Ext = e,
			Curated = true,
			States = _extSnap.StatesOf(e.Id).ToDictionary((KeyValuePair<BrowserKind, ExtBrowserState> kv) => kv.Key, (KeyValuePair<BrowserKind, ExtBrowserState> kv) => kv.Value)
		};
	}

	private ExtBulkItem ExtLooseBulkItem(string key, string id, string name, BrowserExtension ext, bool curated)
	{
		ExtBulkItem extBulkItem = new ExtBulkItem
		{
			Key = key,
			Name = name,
			Ext = ext,
			Curated = curated
		};
		BrowserKind[] browsers = BrowserExtSnapshot.Browsers;
		foreach (BrowserKind browserKind in browsers)
		{
			extBulkItem.Ids[browserKind] = id;
			extBulkItem.States[browserKind] = ExtBulkLogic.StateOf(supported: true, _extSnap.Exe.ContainsKey(browserKind), ExtRegKey(browserKind, id), _extSnap.InProfile(browserKind, id));
		}
		return extBulkItem;
	}

	private ExtBulkItem ExtWebBulkItem(ExtWebItem w)
	{
		BrowserExtension browserExtension = ExtWebSearchLogic.ToExtension(w);
		if (browserExtension != null && _extSnap != null)
		{
			return ExtLooseBulkItem(browserExtension.Id, w.Id, w.Name, browserExtension, w.Curated);
		}
		return null;
	}

	private List<ExtBulkItem> ExtBulkItems(out Dictionary<string, ExtWebItem> webOf)
	{
		webOf = new Dictionary<string, ExtWebItem>(StringComparer.Ordinal);
		List<ExtBulkItem> list = new List<ExtBulkItem>();
		if (_extSnap == null)
		{
			return list;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (BrowserExtension item in ExtCatalog.Where((BrowserExtension e) => _extPicked.Contains(e.Id) && !e.UsesZip))
		{
			list.Add(ExtCatBulkItem(item));
			BrowserKind[] browsers = BrowserExtSnapshot.Browsers;
			foreach (BrowserKind b in browsers)
			{
				if (item.IdFor(b).Length > 0)
				{
					hashSet.Add(item.IdFor(b));
				}
			}
		}
		foreach (ExtWebItem value in _extWebPicked.Values)
		{
			if (!hashSet.Contains(value.Id))
			{
				ExtBulkItem extBulkItem = ExtWebBulkItem(value);
				if (extBulkItem != null)
				{
					list.Add(extBulkItem);
					webOf[extBulkItem.Key] = value;
					hashSet.Add(value.Id);
				}
			}
		}
		foreach (KeyValuePair<string, string> item2 in _extInstPicked)
		{
			if (!hashSet.Contains(item2.Key))
			{
				list.Add(ExtLooseBulkItem("inst-" + item2.Key, item2.Key, item2.Value, null, curated: true));
			}
		}
		return list;
	}

	private async Task ExtBulkAsync(bool install, ExtTarget target)
	{
		if (!_extBusy && _extSnap != null)
		{
			List<ExtBulkItem> items = ExtBulkItems(out var webOf);
			List<ExtBulkOp> list = ExtBulkLogic.Plan(items, install, target, _extSnap.Present);
			if (list.Count == 0)
			{
				ExtSay(install ? L("Không có tiện ích nào cần cài vào trình duyệt này.", "Nothing to install into this browser.") : L("Không có tiện ích nào để gỡ khỏi trình duyệt này.", "Nothing to remove from this browser."), warn: true);
			}
			else
			{
				await ExtRunOpsAsync(items, list, webOf, BrowserExtTarget.BrowsersOf(target).Where(_extSnap.Present.Contains).ToList(), clearPicks: true);
			}
		}
	}

	private Task ExtRemoveBothAsync(ExtBulkItem item)
	{
		if (_extBusy || _extSnap == null || item == null)
		{
			return Task.CompletedTask;
		}
		List<ExtBulkOp> list = ExtBulkLogic.Plan(new ExtBulkItem[1] { item }, install: false, ExtTarget.Both, _extSnap.Present);
		if (list.Count != 0)
		{
			return ExtRunOpsAsync(new List<ExtBulkItem> { item }, list, new Dictionary<string, ExtWebItem>(), BrowserExtSnapshot.Browsers.ToList(), clearPicks: false);
		}
		return Task.CompletedTask;
	}

	private async Task ExtRunOpsAsync(List<ExtBulkItem> items, List<ExtBulkOp> ops, Dictionary<string, ExtWebItem> webOf, List<BrowserKind> targetBrowsers, bool clearPicks)
	{
		bool en = LanguageManager.IsEnglish;
		if (ops.Any((ExtBulkOp o) => o.Kind != ExtBulkOpKind.OpenPage) && !ElevationService.IsElevated)
		{
			ExtSay(L("Cần chạy CA05 bằng quyền quản trị để cài / gỡ tiện ích.", "CA05 must run as administrator to install / remove extensions."), warn: true);
			return;
		}
		HashSet<string> catKeys = ExtCatalog.Select((BrowserExtension e) => e.Id).ToHashSet(StringComparer.Ordinal);
		if (ops.Any((ExtBulkOp o) => o.Kind == ExtBulkOpKind.WriteKey && catKeys.Contains(o.Key)) && (_catalogModel == null || _catalogModel.ExpiresAt <= ApiSigner.UnixNow()))
		{
			ExtSay(L("Danh mục đã hết hạn — mở lại Cài phần mềm khi có mạng.", "The catalog expired — reopen Install Software when online."), warn: true);
			return;
		}
		List<ExtBulkItem> unreviewed = ExtBulkLogic.NeedsConfirm(items, ops);
		if (unreviewed.Count > 0)
		{
			string text = NewPcBrowserExt.BrowserNames(targetBrowsers);
			List<ExtWebItem> items2 = (from i in unreviewed
				select (!webOf.TryGetValue(i.Key, out var value5)) ? null : value5 into w
				where w != null
				select w).ToList();
			bool flag = ops.Any((ExtBulkOp o) => o.Kind != ExtBulkOpKind.WriteKey || unreviewed.All((ExtBulkItem u) => u.Key != o.Key));
			string message = ExtBulkLogic.ConfirmManyMessage(items2, en, text);
			string caption = L("Cài tiện ích chưa qua CA05 duyệt", "Install extensions not reviewed by CA05");
			switch ((System.Windows.MessageBoxResult)(flag ? ((int)AppDialog.Choice(this, message, caption, L("Cài vào " + text, "Install to " + text), L("Bỏ qua các mục này", "Skip these"), L("Huỷ", "Cancel"), MessageBoxImage.Exclamation)) : (AppDialog.Confirm(this, message, caption, L("Cài vào " + text, "Install to " + text), L("Huỷ", "Cancel"), MessageBoxImage.Exclamation) ? 6 : 2)))
			{
			case System.Windows.MessageBoxResult.No:
			{
				HashSet<string> skip = unreviewed.Select((ExtBulkItem u) => u.Key).ToHashSet(StringComparer.Ordinal);
				ops = ops.Where((ExtBulkOp o) => o.Kind != ExtBulkOpKind.WriteKey || !skip.Contains(o.Key)).ToList();
				if (ops.Count == 0)
				{
					return;
				}
				break;
			}
			default:
				return;
			case System.Windows.MessageBoxResult.Yes:
				break;
			}
		}
		bool is64 = _extSnap.Is64;
		int value = ExtBulkLogic.ItemCount(ops);
		_extBusy = true;
		_extBusyText = L($"Đang xử lý {value} tiện ích…", $"Processing {value} extension(s)…");
		PaintExtList();
		ExtBulkResult res = await Task.Run(() => ExtBulkLogic.Execute(new Win32ExtRegistry(), items, ops, is64, (ExtBulkOp op, Exception ex) =>
		{
			Diag.Log("InstallHub", "Warn", "browserext bulk " + op.Kind.ToString() + " " + op.ExtId, ex);
		}));
		_extBusy = false;
		Dictionary<string, ExtBulkItem> byKey = items.ToDictionary((ExtBulkItem i) => i.Key, StringComparer.Ordinal);
		List<string> list = new List<string> { ExtBulkLogic.Summary(res.Installed.Count, res.Removed.Count, res.Failed.Count, en) + "." };
		if (res.Installed.Count > 0)
		{
			string text2 = NewPcBrowserExt.BrowserNames(res.Installed.Values.SelectMany((List<BrowserKind> x) => x).Distinct());
			list.Add(L("Lần mở " + text2 + " tới, trình duyệt sẽ hỏi bật tiện ích — bấm Bật tiện ích.", "Next time you open " + text2 + ", the browser will ask to enable them — click Enable extension."));
		}
		if (res.Removed.Count > 0)
		{
			list.Add(L("Đóng hẳn rồi mở lại trình duyệt để trình duyệt gỡ tiện ích.", "Close the browser completely and reopen it so it removes the extensions."));
		}
		if (res.Failed.Count > 0)
		{
			list.Add(L("Chi tiết lỗi trong nhật ký chẩn đoán.", "Error details are in the diagnostic log."));
		}
		foreach (IGrouping<BrowserKind, ExtBulkOp> item in from o in res.OpenPages
			group o by o.Browser)
		{
			BrowserKind key = item.Key;
			string value2 = BrowserName(key);
			List<ExtBulkOp> list2 = item.ToList();
			string text3 = ((list2.Count == 1) ? BrowserExtLogic.ExtensionsPageUrl(key, list2[0].ExtId) : BrowserExtLogic.ExtensionsPageUrl(key));
			string exe = (_extSnap.Exe.TryGetValue(key, out var value3) ? value3 : "");
			string value4 = string.Join(", ", list2.Select((ExtBulkOp o) => (!byKey.TryGetValue(o.Key, out var value5)) ? o.ExtId : value5.Name));
			list.Add(ExtBrowserOpen.Open(key, exe, text3) switch
			{
				ExtBrowserOpen.Result.BrowserOpenedUrlCopied => L($"Đã mở {value2} và chép sẵn địa chỉ {text3}. Dán (Ctrl+V) vào thanh địa chỉ, nhấn Enter rồi bấm Xoá ở: {value4}.", $"{value2} is open and {text3} was copied. Paste it (Ctrl+V) into the address bar, press Enter, then click Remove on: {value4}."), 
				ExtBrowserOpen.Result.Failed => L($"Không mở được {value2}. Mở {value2}, vào trang Tiện ích rồi xoá: {value4}.", $"Could not open {value2}. Open {value2}, go to Extensions and remove: {value4}."), 
				_ => L($"Đã mở {value2}. Gõ {text3} vào thanh địa chỉ, nhấn Enter rồi bấm Xoá ở: {value4}.", $"{value2} is open. Type {text3} in the address bar, press Enter, then click Remove on: {value4}."), 
			});
		}
		if (clearPicks)
		{
			foreach (string k in ops.Select((ExtBulkOp o) => o.Key).ToHashSet(StringComparer.Ordinal))
			{
				_extPicked.Remove(k);
				foreach (string item2 in (from kv in _extWebPicked
					where "cws-" + kv.Key == k
					select kv.Key).ToList())
				{
					_extWebPicked.Remove(item2);
				}
				if (k.StartsWith("inst-", StringComparison.Ordinal))
				{
					_extInstPicked.Remove(k.Substring(5));
				}
			}
		}
		ExtSay(string.Join("\n", list), res.Failed.Count > 0);
		List<(BrowserKind, string)> list3 = (from o in ops
			where o.Kind == ExtBulkOpKind.DeleteKey && !res.Failed.Contains(o.Key)
			select (Browser: o.Browser, ExtId: o.ExtId)).ToList();
		if (list3.Count > 0)
		{
			ExtEnableDrop(list3);
		}
		await ExtRescanAsync();
		List<ExtEnablePanel.Item> list4 = (from kv in res.Installed
			where byKey.TryGetValue(kv.Key, out var value5) && value5.Ext != null
			select new ExtEnablePanel.Item(byKey[kv.Key].Ext, kv.Value)).ToList();
		if (list4.Count > 0)
		{
			ExtEnableSet(ExtEnablePanel.Accumulate(_extEnableHost.Content as ExtEnablePanel, list4, _extSnap));
		}
	}

	private void ExtEnableDrop(IEnumerable<(BrowserKind Browser, string Id)> removed)
	{
		if (_extEnableHost.Content is ExtEnablePanel current)
		{
			ExtEnableSet(ExtEnablePanel.Without(current, removed, _extSnap));
		}
	}

	private List<BrowserKind> ExtRowTargets(BrowserExtension e)
	{
		List<BrowserKind> list = _extSnap?.Present.ToList() ?? new List<BrowserKind>();
		return BrowserExtTarget.Targets(e, _extTarget).Where(list.Contains).ToList();
	}

	private void InitExtTarget()
	{
		if (!_extTargetReady && _extSnap != null)
		{
			_extTargetReady = true;
			(ExtTarget Target, bool Rewrite) tuple = BrowserExtTarget.HubInitial(HubPrefs?.Get<string>("hub.ext_target"), _extSnap.Present);
			ExtTarget item = tuple.Target;
			bool item2 = tuple.Rewrite;
			_extTarget = item;
			if (item2)
			{
				HubPrefs?.Set("hub.ext_target", BrowserExtTarget.HubKey(item));
			}
		}
	}

	private static string TargetName(ExtTarget t)
	{
		return t switch
		{
			ExtTarget.Edge => "Edge", 
			ExtTarget.Both => L("Cả hai", "Both"), 
			_ => "Chrome", 
		};
	}

	private void PaintExtTargetBox()
	{
		if (_extTargetBox == null)
		{
			return;
		}
		List<ExtTarget> list = ((_extSnap == null) ? new List<ExtTarget>() : BrowserExtTarget.Choices(_extSnap.Present));
		_extTargetSync = true;
		try
		{
			_extTargetBox.Items.Clear();
			foreach (ExtTarget item in list)
			{
				_extTargetBox.Items.Add(new ComboBoxItem
				{
					Content = TargetName(item),
					Tag = item
				});
			}
			_extTargetBox.SelectedItem = _extTargetBox.Items.Cast<ComboBoxItem>().FirstOrDefault((ComboBoxItem i) => (ExtTarget)i.Tag == _extTarget);
			_extTargetBox.Visibility = ((list.Count <= 1) ? Visibility.Collapsed : Visibility.Visible);
		}
		finally
		{
			_extTargetSync = false;
		}
	}

	internal IReadOnlyList<ExtSearchEntry> BrowserExtSearchEntries()
	{
		return BrowserExtLogic.SearchEntries(ExtCatalog, ExtGroups, LanguageManager.IsEnglish);
	}

	private void RegisterExtAi(SoftwareCatalog catalog)
	{
		if (catalog == null)
		{
			return;
		}
		string rev = catalog.Revision.ToString();
		RegisterAiInBackground(() =>
		{
			SemanticSearchService.Instance.Register("hub.browserext", () => ((string Version, IReadOnlyList<SemanticItem> Items))(Version: rev, Items: BrowserExtLogic.SemanticItems(catalog.BrowserExtensions, catalog.BrowserExtensionGroups)));
		});
	}

	private IReadOnlyList<string> ExtAiHits(string q)
	{
		return SemanticSearchService.Instance.Hits("hub.browserext", q, () =>
		{
			if (IsBrowserExt && (_extSearch?.Text ?? "").Trim() == q)
			{
				PaintExtList();
			}
		});
	}

	private NavEntry ExtNavEntry()
	{
		return new NavEntry
		{
			Key = "*browserext",
			Icon = "puzzle",
			Text = L("Tiện ích trình duyệt", "Browser extensions"),
			Count = ((ExtCatalog.Count > 0) ? ExtCatalog.Count : (-1))
		};
	}

	private void EnsureExtPage()
	{
		if (_extPage != null)
		{
			return;
		}
		Grid grid = new Grid
		{
			Margin = new Thickness(22.0, 0.0, 22.0, 0.0),
			Visibility = Visibility.Collapsed
		};
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		Grid grid2 = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		Grid grid3 = grid2;
		_extBar = grid2;
		Grid grid4 = grid3;
		grid4.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid4.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(100.0, GridUnitType.Star),
			MaxWidth = 320.0
		});
		grid4.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid4.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid4.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid4.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		_extGroupBox = new ComboBox
		{
			MinWidth = 200.0,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		AutomationProperties.SetName(_extGroupBox, L("Lọc theo nhóm", "Filter by group"));
		_extGroupBox.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			if (!_extGroupSync && _extGroupBox.SelectedItem is ComboBoxItem comboBoxItem)
			{
				_extGroup = (comboBoxItem.Tag as string) ?? "";
				PaintExtList();
				if (_extGroup == "*cws")
				{
					_ = ExtBrowseLoadAsync(more: false);
				}
			}
		};
		Grid grid5 = new Grid
		{
			MinWidth = 170.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		_extSearch = new System.Windows.Controls.TextBox
		{
			Padding = new Thickness(8.0, 4.0, 8.0, 4.0),
			FontSize = 13.5,
			VerticalContentAlignment = VerticalAlignment.Center
		};
		AutomationProperties.SetName(_extSearch, L("Tìm tiện ích", "Search extensions"));
		_extSearchHint = Muted(new System.Windows.Controls.TextBlock
		{
			Text = L("Tìm tiện ích theo tên hoặc công dụng…", "Search extensions by name or purpose…"),
			IsHitTestVisible = false,
			Margin = new Thickness(11.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			FontSize = 13.5
		});
		grid5.Children.Add(_extSearch);
		grid5.Children.Add(_extSearchHint);
		_extSearch.Padding = new Thickness(8.0, 4.0, 62.0, 4.0);
		AiSearchBox aiSearchBox = new AiSearchBox(_extSearch, _extSearchHint, grid5, new CornerRadius(5.0), default, grid5, 56.0, L("Hỏi bằng lời: chặn quảng cáo, dịch trang, lưu mật khẩu…", "Ask in plain words: block ads, translate pages, save passwords…"));
		aiSearchBox.Button.HorizontalAlignment = HorizontalAlignment.Right;
		aiSearchBox.Button.Margin = new Thickness(0.0, 0.0, 5.0, 0.0);
		grid5.Children.Add(aiSearchBox.Button);
		AiSearchHook.Attach(grid5, () =>
		{
			if (_extSearch.Text.Trim().Length > 0)
			{
				PaintExtList();
			}
		});
		_extSearchTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(250L)
		};
		_extSearchTimer.Tick += (object? _, EventArgs __) =>
		{
			_extSearchTimer.Stop();
			PaintExtList();
		};
		_extSearch.TextChanged += (object _, TextChangedEventArgs __) =>
		{
			_extSearchHint.Visibility = ((_extSearch.Text.Length != 0) ? Visibility.Collapsed : Visibility.Visible);
			_extSearchTimer.Stop();
			_extSearchTimer.Start();
			ExtWebQueryChanged();
		};
		_extSearch.KeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.Escape)
			{
				_extSearch.Text = "";
			}
		};
		_extRescan = new System.Windows.Controls.Button
		{
			Content = L("Kiểm tra lại", "Check again"),
			Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
			VerticalAlignment = VerticalAlignment.Center,
			ToolTip = L("Đọc lại tiện ích đã có trong Chrome / Edge trên máy này.", "Re-read the extensions already in Chrome / Edge on this PC.")
		};
		_extRescan.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		_extRescan.Click += (object _, RoutedEventArgs __) =>
		{
			_ = ExtRescanAsync();
		};
		DockPanel.SetDock(_extRescan, Dock.Right);
		_extTargetBox = new ComboBox
		{
			MinWidth = 100.0,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Visibility = Visibility.Collapsed
		};
		AutomationProperties.SetName(_extTargetBox, L("Cài vào trình duyệt", "Install into browser"));
		_extTargetBox.ToolTip = L("Nút Cài trên từng hàng cài vào Chrome, Edge hay cả hai. Mặc định là Chrome.", "The Install button on each row installs into Chrome, Edge or both. Defaults to Chrome.");
		_extTargetBox.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			if (!_extTargetSync && _extTargetBox.SelectedItem is ComboBoxItem comboBoxItem)
			{
				_extTarget = (ExtTarget)comboBoxItem.Tag;
				HubPrefs?.Set("hub.ext_target", BrowserExtTarget.HubKey(_extTarget));
				PaintExtList();
			}
		};
		DockPanel.SetDock(_extTargetBox, Dock.Right);
		System.Windows.Controls.TextBlock textBlock = Muted(new System.Windows.Controls.TextBlock
		{
			Text = L("Cài vào:", "Install into:"),
			VerticalAlignment = VerticalAlignment.Center,
			FontSize = 13.0,
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
		});
		textBlock.SetBinding(UIElement.VisibilityProperty, new Binding("Visibility")
		{
			Source = _extTargetBox
		});
		DockPanel.SetDock(textBlock, Dock.Right);
		_extGroupBox.MinWidth = 180.0;
		_extTargetBox.MinWidth = ExtTargetBoxMin(_extTargetBox);
		_extTargetBox.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
		_extSearchHint.TextTrimming = TextTrimming.CharacterEllipsis;
		FrameworkElement viewToggle = ViewToggle();
		viewToggle.Margin = new Thickness(10.0, 0.0, 0.0, 0.0);
		StackPanel right = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
		};
		right.Children.Add(textBlock);
		right.Children.Add(_extTargetBox);
		right.Children.Add(_extRescan);
		right.Children.Add(viewToggle);
		Grid.SetColumn(grid5, 1);
		Grid.SetColumn(right, 3);
		grid4.Children.Add(_extGroupBox);
		grid4.Children.Add(grid5);
		grid4.Children.Add(right);
		grid4.SizeChanged += (object _, SizeChangedEventArgs __) =>
		{
			FitExtBar(right, viewToggle);
		};
		_extTargetBox.IsVisibleChanged += (object _, DependencyPropertyChangedEventArgs __) =>
		{
			FitExtBar(right, viewToggle);
		};
		grid.Children.Add(grid4);
		_extMsg = new System.Windows.Controls.TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 13.5
		};
		_extMsgBox = new Border
		{
			Child = _extMsg,
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(14.0, 9.0, 14.0, 9.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
			Visibility = Visibility.Collapsed
		};
		_extMsgBox.SetResourceReference(Border.BackgroundProperty, "WarnBgBrush");
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(_extMsgBox);
		stackPanel.Children.Add(_extEnableHost);
		Grid.SetRow(stackPanel, 1);
		grid.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel();
		_extList = ExtRowsGroup(stackPanel2);
		_extListCard = (Border)stackPanel2.Children[0];
		stackPanel2.Children.Clear();
		_extEmpty = Muted(new System.Windows.Controls.TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 13.5,
			Margin = new Thickness(4.0, 12.0, 4.0, 12.0),
			Visibility = Visibility.Collapsed
		});
		StackPanel stackPanel3 = new StackPanel();
		stackPanel3.Children.Add(_extEmpty);
		stackPanel3.Children.Add(_extListCard);
		stackPanel3.Children.Add(BuildExtBrowseBox());
		stackPanel3.Children.Add(BuildExtWebBox());
		ScrollViewer scrollViewer = new ScrollViewer
		{
			Content = stackPanel3,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		ScrollViewer scrollViewer2 = scrollViewer;
		_extScroll = scrollViewer;
		ScrollViewer scrollViewer3 = scrollViewer2;
		Grid.SetRow(scrollViewer3, 2);
		grid.Children.Add(scrollViewer3);
		scrollViewer3.SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			if (e.HeightChanged)
			{
				QueueCardSize();
			}
		};
		scrollViewer3.IsVisibleChanged += (object _, DependencyPropertyChangedEventArgs __) =>
		{
			QueueCardSize();
		};
		grid.SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			_extEnableHost.MaxHeight = Math.Max(120.0, e.NewSize.Height * 0.3);
		};
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 12.0)
		};
		_extInstall = new System.Windows.Controls.Button
		{
			Padding = new Thickness(18.0, 6.0, 18.0, 6.0),
			MinWidth = 120.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		_extInstall.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		ActionGlyph.Set(_extInstall, "\ue896");
		_extInstall.Click += (object _, RoutedEventArgs __) =>
		{
			_ = ExtInstallAsync();
		};
		DockPanel.SetDock(_extInstall, Dock.Right);
		FrameworkElement frameworkElement = BuildExtBulkBar();
		frameworkElement.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		DockPanel.SetDock(frameworkElement, Dock.Left);
		_extSel = Muted(new System.Windows.Controls.TextBlock
		{
			VerticalAlignment = VerticalAlignment.Center,
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
		});
		dockPanel.Children.Add(_extInstall);
		dockPanel.Children.Add(frameworkElement);
		dockPanel.Children.Add(_extSel);
		Grid.SetRow(dockPanel, 4);
		grid.Children.Add(dockPanel);
		BuildExtDetailLayer(grid);
		_extPage = grid;
		_pickLayer.Children.Add(grid);
	}

	private void ShowExtPage(bool on)
	{
		if (on || _extPage != null)
		{
			EnsureExtPage();
			_extPage.Visibility = ((!on) ? Visibility.Collapsed : Visibility.Visible);
			if (on && _extSnap == null && !_extBusy)
			{
				ExtRescanAsync();
			}
		}
	}

	private void RenderExtPage()
	{
		EnsureExtPage();
		_pageTitle.Text = PageTitle(L("Tiện ích trình duyệt", "Browser extensions"));
		_pageSub.Text = L("Tiện ích cho Chrome / Edge từ cửa hàng chính thức. Cài xong, lần mở trình duyệt tới sẽ hỏi bạn bật tiện ích.", "Chrome / Edge extensions from the official stores. After installing, the browser asks you to enable them the next time it opens.");
		PaintExtGroups();
		PaintExtTargetBox();
		PaintExtList();
	}

	private void ExtCatalogChanged()
	{
		RegisterExtAi(_catalogModel);
		if (_extPage == null)
		{
			return;
		}
		_extPicked.RemoveWhere((string id) => ExtCatalog.All((BrowserExtension e) => e.Id != id));
		_extSnap = null;
		if (IsBrowserExt)
		{
			RenderExtPage();
			ExtRescanAsync();
		}
	}

	private async Task ExtRescanAsync()
	{
		if (_extBusy)
		{
			return;
		}
		_extBusy = true;
		_extBusyText = L("Đang kiểm tra Chrome / Edge…", "Checking Chrome / Edge…");
		PaintExtFooter();
		List<BrowserExtension> cat = ExtCatalog.ToList();
		try
		{
			_extSnap = await Task.Run(() => BrowserExtSnapshot.TakeMachine(cat));
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Warn", "browserext scan", ex);
		}
		finally
		{
			_extBusy = false;
		}
		InitExtTarget();
		if (IsBrowserExt)
		{
			RenderExtPage();
		}
		else
		{
			PaintExtFooter();
		}
		if (_extEnableHost.Content is ExtEnablePanel current)
		{
			ExtEnableSet(ExtEnablePanel.Accumulate(current, null, _extSnap));
		}
	}

	private void PaintExtGroups()
	{
		_extGroupSync = true;
		try
		{
			_extGroupBox.Items.Clear();
			Add("", L($"Tất cả ({ExtCatalog.Count})", $"All ({ExtCatalog.Count})"), "puzzle");
			int value = ((_extSnap != null) ? _extSnap.Installed.Values.Sum((List<InstalledBrowserExtension> l) => l.Count) : 0);
			Add("*installed", L($"Đã có trên máy ({value})", $"On this PC ({value})"), "ok");
			if (ExtBrowseLogic.Available(ExtWebConfig))
			{
				Add("*cws", L("Khám phá Chrome Web Store", "Browse Chrome Web Store"), "globe");
			}
			foreach (BrowserExtensionGroup g in ExtGroups)
			{
				int num = Enumerable.Count(ExtCatalog, (BrowserExtension e) => e.Group == g.Id);
				if (num > 0)
				{
					Add(g.Id, L($"{g.NameVi} ({num})", $"{g.NameEn} ({num})"), AppIconMap.ExtGroup(g.Id, g.NameEn));
				}
			}
			int num2 = Enumerable.Count(ExtCatalog, (BrowserExtension e) => ExtGroups.All((BrowserExtensionGroup browserExtensionGroup) => browserExtensionGroup.Id != e.Group));
			if (num2 > 0)
			{
				Add("*other", L($"Khác ({num2})", $"Other ({num2})"), "puzzle");
			}
			ComboBoxItem comboBoxItem = _extGroupBox.Items.Cast<ComboBoxItem>().FirstOrDefault((ComboBoxItem i) => i.Tag as string == _extGroup);
			if (comboBoxItem == null)
			{
				_extGroup = "";
			}
			_extGroupBox.SelectedItem = comboBoxItem ?? _extGroupBox.Items[0];
		}
		finally
		{
			_extGroupSync = false;
		}
		void Add(string tag, string text, string icon)
		{
			ComboBoxItem comboBoxItem2 = new ComboBoxItem
			{
				Content = text,
				Tag = tag
			};
			ActionGlyph.SetIcon(comboBoxItem2, Icons.Get(icon));
			_extGroupBox.Items.Add(comboBoxItem2);
		}
	}

	private List<string> ExtSearchKeys(string q)
	{
		IReadOnlyList<ExtSearchEntry> readOnlyList = BrowserExtSearchEntries();
		if (q.Trim().Length == 0)
		{
			return readOnlyList.Select((ExtSearchEntry x) => x.Key).ToList();
		}
		return SemanticRank.Merge(BrowserExtLogic.LocalSearch(readOnlyList, q).Concat(from x in readOnlyList
			where ExtIntentLogic.IntentHit(x.Text, q)
			select x.Key).Distinct(StringComparer.Ordinal)
			.ToList(), readOnlyList.Select((ExtSearchEntry x) => x.Key), (string k) => k, ExtAiHits(q.Trim()));
	}

	private void ExtKeepScroll()
	{
		if (_extScroll == null || _extScrollPending)
		{
			return;
		}
		_extScrollPending = true;
		_extScrollKeep = _extScroll.VerticalOffset;
		Dispatcher.BeginInvoke(DispatcherPriority.Loaded, (Action)(() =>
		{
			_extScrollPending = false;
			if (_extScroll != null)
			{
				_extScroll.UpdateLayout();
				_extScroll.ScrollToVerticalOffset(Math.Min(_extScrollKeep, Math.Max(0.0, _extScroll.ScrollableHeight)));
				_extScroll.InvalidateMeasure();
				(_extScroll.Content as UIElement)?.InvalidateVisual();
			}
		}));
	}

	private void ExtEnableSet(ExtEnablePanel panel)
	{
		ExtKeepScroll();
		_extEnableHost.Content = panel;
	}

	private void PaintExtList()
	{
		if (_extList == null)
		{
			return;
		}
		if (_extPainting)
		{
			if (!_extRepaintQueued)
			{
				_extRepaintQueued = true;
				Dispatcher.BeginInvoke((Action)(() =>
				{
					_extRepaintQueued = false;
					PaintExtList();
				}));
			}
			return;
		}
		_extPainting = true;
		try
		{
			PaintExtListCore();
		}
		finally
		{
			_extPainting = false;
		}
		if (_extListCard != null)
		{
			_extListCard.Visibility = ((_extList.Children.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (_extDetailSrc != null)
		{
			PaintExtDetail();
		}
	}

	private void ExtAddRows(List<Func<Border>> rows)
	{
		int gen = ++_extRowsGen;
		bool num = !_extAddAll && (_extScroll?.VerticalOffset ?? 0.0) < 1.0 && rows.Count > 12;
		_extAddAll = false;
		int num2 = (num ? 12 : rows.Count);
		for (int i = 0; i < num2; i++)
		{
			_extList.Children.Add(rows[i]());
		}
		if (num2 < rows.Count)
		{
			Next(num2);
		}
		void Next(int from)
		{
			Dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)(() =>
			{
				if (gen == _extRowsGen)
				{
					int num3 = Math.Min(rows.Count, from + 12);
					for (int j = from; j < num3; j++)
					{
						_extList.Children.Add(rows[j]());
					}
					if (num3 < rows.Count)
					{
						Next(num3);
					}
				}
			}));
		}
	}

	private void PaintExtListCore()
	{
		if (_extList == null)
		{
			return;
		}
		ExtKeepScroll();
		_extList.Children.Clear();
		_extRowsGen++;
		_extShownCat.Clear();
		_extShownInst.Clear();
		string q = _extSearch.Text ?? "";
		if (_extGroup == "*installed")
		{
			PaintExtWeb();
			PaintExtBrowse();
			PaintInstalledList(q);
			PaintExtFooter();
			return;
		}
		if (_extGroup == "*cws")
		{
			_extRowOf.Clear();
			_extEmpty.Visibility = Visibility.Collapsed;
			PaintExtWeb();
			PaintExtBrowse();
			PaintExtFooter();
			return;
		}
		Dictionary<string, BrowserExtension> byId = ExtCatalog.ToDictionary((BrowserExtension e) => e.Id, StringComparer.Ordinal);
		List<BrowserExtension> list = (from k in ExtSearchKeys(q).Where(byId.ContainsKey)
			select byId[k] into e
			where _extGroup.Length == 0 || ((!(_extGroup == "*other")) ? (e.Group == _extGroup) : ExtGroups.All((BrowserExtensionGroup g) => g.Id != e.Group))
			select e).ToList();
		_extRowOf.Clear();
		List<Func<Border>> list2 = new List<Func<Border>>(list.Count);
		foreach (BrowserExtension item in list)
		{
			ExtRowSpec spec = ExtRow(item);
			string id = item.Id;
			_extRowOf[id] = null;
			list2.Add(() => _extRowOf[id] = ExtListRow(spec));
		}
		ExtAddRows(list2);
		System.Windows.Controls.TextBlock extEmpty = _extEmpty;
		string text;
		if (ExtCatalog.Count != 0)
		{
			text = L("Không có tiện ích nào khớp.", "No matching extensions.");
		}
		else
		{
			text = (_loading ? L("Đang tải danh mục…", "Loading the catalog…") : L("Danh mục chưa có tiện ích trình duyệt (cần kết nối mạng để tải danh mục mới).", "The catalog has no browser extensions yet (an internet connection is needed to load the latest catalog)."));
		}
		extEmpty.Text = text;
		_extEmpty.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		PaintExtWeb();
		PaintExtBrowse();
		PaintExtFooter();
	}

	private static string BrowserName(BrowserKind b)
	{
		if (b != BrowserKind.Chrome)
		{
			return "Edge";
		}
		return "Chrome";
	}

	private static string ExtStateText(BrowserKind b, ExtBrowserState s)
	{
		string text = BrowserName(b);
		return s switch
		{
			ExtBrowserState.NotSupported => L(text + ": không có bản", text + ": not available"), 
			ExtBrowserState.BrowserMissing => L(text + ": máy chưa có trình duyệt", text + ": browser not installed"), 
			ExtBrowserState.NotInstalled => L(text + ": chưa cài", text + ": not installed"), 
			ExtBrowserState.Pending => L(text + ": chờ bật ở lần mở tới", text + ": waiting to be enabled on next launch"), 
			ExtBrowserState.InstalledByQa => L(text + ": đã cài (CA05)", text + ": installed (CA05)"), 
			_ => L(text + ": đã cài", text + ": installed"), 
		};
	}

	private List<string> ExtStatusLines(BrowserExtension e, IReadOnlyDictionary<BrowserKind, ExtBrowserState> states)
	{
		List<string> list = new List<string>();
		if (_extSnap == null)
		{
			list.Add(L("Đang kiểm tra Chrome / Edge…", "Checking Chrome / Edge…"));
			return list;
		}
		BrowserKind[] browsers = BrowserExtSnapshot.Browsers;
		foreach (BrowserKind browserKind in browsers)
		{
			string text = BrowserName(browserKind);
			ExtBrowserState extBrowserState = ((states != null && states.TryGetValue(browserKind, out var value)) ? value : ExtBrowserState.NotSupported);
			if (_extSnap.WaitingEnable(browserKind, e))
			{
				list.Add(L(text + ": chờ bật — dán địa chỉ bên dưới vào " + text + " rồi gạt công tắc sang Bật", text + ": waiting to be enabled — paste the address below into " + text + ", then switch it on"));
				continue;
			}
			bool flag = (uint)(extBrowserState - 4) <= 1u;
			if (flag && _extSnap.EnableOf(browserKind, e.IdFor(browserKind)) == ExtEnableState.Enabled)
			{
				list.Add(L(text + ": đang bật", text + ": on"));
			}
			else
			{
				list.Add(ExtStateText(browserKind, extBrowserState));
			}
		}
		return list;
	}

	private string ExtExeOf(BrowserKind b)
	{
		if (_extSnap == null || !_extSnap.Exe.TryGetValue(b, out var value))
		{
			return BrowserExtSnapshot.FindBrowserExe(b);
		}
		return value;
	}

	private void ExtEnableRows(List<FrameworkElement> into, BrowserExtension e, IEnumerable<BrowserKind> targets)
	{
		if (_extSnap == null)
		{
			return;
		}
		foreach (BrowserKind item in targets.Where((BrowserKind b) => e.Supports(b) && (_extSnap.WaitingEnable(b, e) || _extSnap.InProfile(b, e.IdFor(b)))))
		{
			BrowserKind kind = item;
			FrameworkElement frameworkElement = ExtBrowserOpen.AddressRow(kind, e, () => ExtExeOf(kind), (string s, bool err) =>
			{
				ExtSay(s, err);
			});
			if (frameworkElement != null)
			{
				into.Add(frameworkElement);
			}
		}
	}

	private ExtRowSpec ExtRow(BrowserExtension e)
	{
		BrowserExtSnapshot snap = _extSnap;
		IReadOnlyDictionary<BrowserKind, ExtBrowserState> states = snap?.StatesOf(e.Id);
		ExtZipState extZipState = ((e.UsesZip && snap != null) ? snap.ZipOf(e.Id) : ExtZipState.NotInstalled);
		List<BrowserKind> list = ExtRowTargets(e);
		bool flag = snap != null && (e.UsesZip ? (extZipState != ExtZipState.Installed) : (list.Any((BrowserKind b) => states.TryGetValue(b, out var value) && value == ExtBrowserState.NotInstalled) || BrowserExtLogic.Installable(states) || BrowserExtLogic.Removable(states)));
		if (!flag)
		{
			_extPicked.Remove(e.Id);
		}
		else
		{
			_extShownCat.Add(e.Id);
		}
		string id = e.Id;
		ExtRowSpec extRowSpec = new ExtRowSpec
		{
			Name = e.DisplayName,
			Publisher = e.Publisher,
			Desc = ExtRowLogic.OneLine(BrowserExtLogic.Description(e, LanguageManager.IsEnglish)),
			Icon = ExtIcon(e.IconUrl, 40.0),
			Picked = _extPicked.Contains(id),
			CanPick = (flag && !_extBusy),
			Zip = e.UsesZip,
			IconSource = () => ExtIconSourceAsync(e.IconUrl, null),
			ColorKey = e.Group + "|" + e.Id,
			OnPick = (bool on) =>
			{
				if (on)
				{
					_extPicked.Add(id);
				}
				else
				{
					_extPicked.Remove(id);
				}
				PaintExtFooter();
			},
			Detail = () =>
			{
				OpenExtDetail(() =>
				{
					BrowserExtension browserExtension = ExtCatalog.FirstOrDefault((BrowserExtension x) => x.Id == id);
					return (browserExtension == null) ? null : ExtCatDetail(browserExtension);
				});
			}
		};
		if (snap == null)
		{
			extRowSpec.Note = L("Đang kiểm tra Chrome / Edge…", "Checking Chrome / Edge…");
		}
		else if (e.UsesZip)
		{
			extRowSpec.Note = ZipStateText(e, extZipState, snap.ZipVersionOf(id));
			if (extZipState != ExtZipState.Installed && !_extBusy)
			{
				extRowSpec.Install = ((extZipState == ExtZipState.UpdateAvailable) ? L("Cập nhật", "Update") : L("Cài", "Install"), L("Tải, kiểm rồi giải nén bản cá nhân", "Download, verify and unpack the personal build"), () =>
				{
					ExtInstallAsync(new BrowserExtension[1] { e });
				}, true);
			}
			if (extZipState != ExtZipState.NotInstalled)
			{
				extRowSpec.Remove.Add((L("Xoá thư mục đã giải nén rồi mở trang tiện ích để bạn bấm Xoá", "Delete the unpacked folder, then open the extensions page so you can click Remove"), () =>
				{
					ExtZipRemoveAsync(e);
				}));
			}
		}
		else
		{
			ExtAddChips(extRowSpec, (BrowserKind b) => (!e.Supports(b)) ? ((ExtChipKind?)null) : ExtRowLogic.Chip(states.TryGetValue(b, out var value) ? value : ExtBrowserState.NotSupported, snap.WaitingEnable(b, e)));
			if (list.Count == 0)
			{
				BrowserKind? browserKind = BrowserExtTarget.OnlyFor(e);
				string note;
				if (browserKind.HasValue)
				{
					BrowserKind valueOrDefault = browserKind.GetValueOrDefault();
					note = L("Chỉ có bản cho " + BrowserName(valueOrDefault) + " — máy chưa có " + BrowserName(valueOrDefault), $"Only available for {BrowserName(valueOrDefault)} — {BrowserName(valueOrDefault)} is not on this PC");
				}
				else
				{
					note = L("Máy chưa có Chrome hoặc Edge", "Neither Chrome nor Edge is on this PC");
				}
				extRowSpec.Note = note;
			}
			else
			{
				BrowserKind? browserKind = BrowserExtTarget.OnlyFor(e);
				if (browserKind.HasValue)
				{
					BrowserKind valueOrDefault2 = browserKind.GetValueOrDefault();
					if (snap.Present.Count() > 1)
					{
						extRowSpec.Note = L("Chỉ có bản cho " + BrowserName(valueOrDefault2), "Only available for " + BrowserName(valueOrDefault2));
					}
				}
			}
			ExtBulkItem item = ExtCatBulkItem(e);
			List<ExtBulkOp> ops = ExtBulkLogic.Plan(new ExtBulkItem[1] { item }, install: true, _extTarget, snap.Present);
			if (ops.Count > 0)
			{
				string text = NewPcBrowserExt.BrowserNames(ops.Select((ExtBulkOp o) => o.Browser).Distinct());
				extRowSpec.Install = (L("Cài", "Install"), L("Cài vào " + text, "Install to " + text), () =>
				{
					ExtRunOne(item, ops);
				}, true);
			}
			foreach (var item4 in ExtRemovePlans(item))
			{
				ExtTarget item2 = item4.T;
				List<ExtBulkOp> item3 = item4.Ops;
				List<ExtBulkOp> r = item3;
				extRowSpec.Remove.Add((RemoveLabel(item2), () =>
				{
					ExtRunOne(item, r);
				}));
			}
		}
		return extRowSpec;
	}

	private ExtDetailSpec ExtCatDetail(BrowserExtension e)
	{
		IReadOnlyDictionary<BrowserKind, ExtBrowserState> states = _extSnap?.StatesOf(e.Id);
		ExtDetailSpec extDetailSpec = new ExtDetailSpec();
		extDetailSpec.Header = WithIcon(ExtIcon(e.IconUrl, 64.0), ExtDetailTitle(e.DisplayName, e.Publisher, ""));
		extDetailSpec.Desc = BrowserExtLogic.Description(e, LanguageManager.IsEnglish);
		extDetailSpec.StoreUrl = new string[3]
		{
			e.ChromeStoreUrl,
			e.EdgeStoreUrl,
			ExtWebSearchLogic.StoreUrl(e.ChromeId)
		}.FirstOrDefault((string u) => SoftwareCatalogUrl(u)) ?? "";
		ExtDetailSpec extDetailSpec2 = extDetailSpec;
		if (e.UsesZip)
		{
			ExtZipState extZipState = ((_extSnap != null) ? _extSnap.ZipOf(e.Id) : ExtZipState.NotInstalled);
			extDetailSpec2.Note = ((_extSnap == null) ? L("Đang kiểm tra Chrome / Edge…", "Checking Chrome / Edge…") : ZipStateText(e, extZipState, _extSnap.ZipVersionOf(e.Id)));
			if (_extSnap != null && extZipState != ExtZipState.Installed)
			{
				extDetailSpec2.Actions.Add(((extZipState == ExtZipState.UpdateAvailable) ? L("Cập nhật", "Update") : L("Cài", "Install"), L("Tải, kiểm rồi giải nén bản cá nhân", "Download, verify and unpack the personal build"), () =>
				{
					ExtInstallAsync(new BrowserExtension[1] { e });
				}, true));
			}
			if (_extSnap != null && extZipState != ExtZipState.NotInstalled)
			{
				extDetailSpec2.Actions.Add((L("Gỡ", "Remove"), L("Xoá thư mục đã giải nén rồi mở trang tiện ích để bạn bấm Xoá", "Delete the unpacked folder, then open the extensions page so you can click Remove"), () =>
				{
					ExtZipRemoveAsync(e);
				}, false));
			}
			return extDetailSpec2;
		}
		extDetailSpec2.Status.AddRange(ExtStatusLines(e, states));
		if (_extSnap == null)
		{
			return extDetailSpec2;
		}
		ExtEnableRows(extDetailSpec2.Addresses, e, _extSnap.Present);
		ExtBulkItem item = ExtCatBulkItem(e);
		foreach (var item6 in ExtInstallPlans(item))
		{
			ExtTarget item2 = item6.T;
			List<ExtBulkOp> item3 = item6.Ops;
			List<ExtBulkOp> o = item3;
			extDetailSpec2.Actions.Add((InstallLabel(item2), InstallLabel(item2), () =>
			{
				ExtRunOne(item, o);
			}, true));
		}
		foreach (var item7 in ExtRemovePlans(item))
		{
			ExtTarget item4 = item7.T;
			List<ExtBulkOp> item5 = item7.Ops;
			List<ExtBulkOp> o2 = item5;
			extDetailSpec2.Actions.Add((RemoveLabel(item4), RemoveLabel(item4), () =>
			{
				ExtRunOne(item, o2);
			}, false));
		}
		return extDetailSpec2;
	}

	private static bool SoftwareCatalogUrl(string u)
	{
		if (!string.IsNullOrEmpty(u))
		{
			return u.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static ImageSource LoadLocalExtIcon(string path)
	{
		return _extLocalIcons.GetOrAdd(path, (string p) =>
		{
			try
			{
				BitmapImage bitmapImage = new BitmapImage();
				bitmapImage.BeginInit();
				bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
				bitmapImage.DecodePixelWidth = 48;
				bitmapImage.UriSource = new Uri(p, UriKind.Absolute);
				bitmapImage.EndInit();
				bitmapImage.Freeze();
				return bitmapImage;
			}
			catch (Exception)
			{
				return (ImageSource)null;
			}
		});
	}

	internal static Border ExtIcon(string iconUrl, double size, string localPath = null)
	{
		System.Windows.Controls.Image lim;
		if (string.IsNullOrEmpty(iconUrl) && !string.IsNullOrEmpty(localPath))
		{
			Border border = ExtIcon(null, size);
			lim = (System.Windows.Controls.Image)border.Child;
			LoadLocal();
			return border;
		}
		System.Windows.Controls.Image im = new System.Windows.Controls.Image
		{
			Source = DefaultExtIcon,
			Width = size * 0.72,
			Height = size * 0.72,
			Stretch = Stretch.Uniform
		};
		RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
		Border border2 = new Border();
		border2.Width = size;
		border2.Height = size;
		border2.CornerRadius = new CornerRadius(Math.Round(size / 4.0));
		border2.BorderThickness = new Thickness(1.0);
		border2.Child = im;
		border2.VerticalAlignment = VerticalAlignment.Top;
		border2.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
		border2.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		border2.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		if (!string.IsNullOrEmpty(iconUrl))
		{
			Load();
		}
		return border2;
		async Task Load()
		{
			ImageSource img = null;
			try
			{
				img = await AppIconFetcher.FromCatalogAsync(iconUrl, 1L);
			}
			catch (Exception ex)
			{
				Diag.Silent("InstallHub.extIcon", ex);
			}
			if (img != null)
			{
				im.Source = img;
			}
		}
		async Task LoadLocal()
		{
			ImageSource imageSource = await Task.Run(() => LoadLocalExtIcon(localPath));
			if (imageSource != null)
			{
				lim.Source = imageSource;
			}
		}
	}

	internal static DockPanel WithIcon(Border icon, UIElement text)
	{
		DockPanel dockPanel = new DockPanel();
		DockPanel.SetDock(icon, Dock.Left);
		dockPanel.Children.Add(icon);
		dockPanel.Children.Add(text);
		return dockPanel;
	}

	private void PaintInstalledList(string q)
	{
		List<InstalledBrowserExtension> list = new List<InstalledBrowserExtension>();
		if (_extSnap != null)
		{
			BrowserKind[] browsers = BrowserExtSnapshot.Browsers;
			foreach (BrowserKind key in browsers)
			{
				list.AddRange(_extSnap.Installed.TryGetValue(key, out var value) ? value : new List<InstalledBrowserExtension>());
			}
		}
		string[] words = BrowserExtLogic.Fold(q).Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		list = list.Where((InstalledBrowserExtension x) => words.All((string w) => BrowserExtLogic.Fold(x.Name + " " + x.Id).Contains(w, StringComparison.Ordinal))).ToList();
		ExtAddRows(list.Select(ExtInstalledRow).Select((Func<Border, Func<Border>>)((Border b) => () => b)).ToList());
		System.Windows.Controls.TextBlock extEmpty = _extEmpty;
		string text;
		if (_extSnap == null)
		{
			text = L("Đang kiểm tra Chrome / Edge…", "Checking Chrome / Edge…");
		}
		else
		{
			text = ((q.Trim().Length > 0) ? L("Không có tiện ích nào khớp.", "No matching extensions.") : L("Chưa thấy tiện ích nào trong Chrome / Edge trên máy này.", "No extensions found in Chrome / Edge on this PC."));
		}
		extEmpty.Text = text;
		_extEmpty.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private ExtBrowserState ExtInstalledState(InstalledBrowserExtension x, BrowserExtension cat)
	{
		ExtBrowserState result;
		if (cat == null)
		{
			result = ExtBrowserState.Installed;
		}
		else
		{
			result = (_extSnap.StatesOf(cat.Id).TryGetValue(x.Browser, out var value) ? value : ExtBrowserState.Installed);
		}
		if (cat == null)
		{
			bool flag = false;
			try
			{
				flag = BrowserExtLogic.HasRegistryInstall(new Win32ExtRegistry(), x.Browser, x.Id, _extSnap.Is64);
			}
			catch (Exception ex)
			{
				Diag.Silent("ExtInstalled.regkey", ex);
			}
			if (flag)
			{
				result = ExtBrowserState.InstalledByQa;
			}
		}
		return result;
	}

	private List<(string Text, Action Run)> ExtInstalledRemove(InstalledBrowserExtension x, BrowserExtension cat)
	{
		List<(string, Action)> list = new List<(string, Action)>();
		ExtRemoveAction act = BrowserExtLogic.RemoveAction(ExtInstalledState(x, cat));
		if (act == ExtRemoveAction.None)
		{
			act = ExtRemoveAction.OpenExtensionsPage;
		}
		string text = BrowserName(x.Browser);
		InstalledBrowserExtension item = x;
		list.Add(((act == ExtRemoveAction.DeleteRegistry) ? L("Gỡ khỏi " + text + " (xoá khoá cài của CA05)", "Remove from " + text + " (deletes CA05's install key)") : L("Gỡ khỏi " + text + " (mở trang tiện ích để bạn bấm Xoá)", "Remove from " + text + " (opens the extensions page so you can click Remove)"), () =>
		{
			ExtRemoveAsync(item.Browser, item.Id, item.Name, act);
		}));
		ExtBulkItem bothItem = ((cat != null) ? ExtCatBulkItem(cat) : ExtLooseBulkItem("inst-" + x.Id, x.Id, x.Name, null, curated: true));
		if (ExtRemovePlans(bothItem).FirstOrDefault(((ExtTarget T, List<ExtBulkOp> Ops) p) => p.T == ExtTarget.Both).Ops != null)
		{
			list.Add((RemoveLabel(ExtTarget.Both), () =>
			{
				ExtRemoveBothAsync(bothItem);
			}));
		}
		return list;
	}

	private Border ExtInstalledRow(InstalledBrowserExtension x)
	{
		BrowserExtension cat = ExtCatalog.FirstOrDefault((BrowserExtension e) => e.IdFor(x.Browser) == x.Id);
		string xid = x.Id;
		string xname = x.Name;
		BrowserExtension catItem = cat;
		BrowserKind browserKind = x.Browser;
		if (cat != null)
		{
			_extShownCat.Add(cat.Id);
		}
		else
		{
			_extShownInst[xid] = xname;
		}
		BrowserName(x.Browser);
		int count = x.Profiles.Count;
		ExtRowSpec extRowSpec = new ExtRowSpec
		{
			Name = x.Name,
			Icon = ExtIcon(cat?.IconUrl, 40.0, x.IconPath),
			IconSource = () => ExtIconSourceAsync(cat?.IconUrl, x.IconPath),
			ColorKey = x.Id,
			Desc = ((cat != null) ? ExtRowLogic.OneLine(BrowserExtLogic.Description(cat, LanguageManager.IsEnglish)) : ""),
			Note = ((x.Version.Length > 0) ? L($"phiên bản {x.Version} · {count} hồ sơ", $"version {x.Version} · {count} profile(s)") : L($"{count} hồ sơ", $"{count} profile(s)")),
			Picked = ((cat != null) ? _extPicked.Contains(cat.Id) : _extInstPicked.ContainsKey(xid)),
			CanPick = !_extBusy,
			OnPick = (bool on) =>
			{
				if (catItem != null)
				{
					if (on)
					{
						_extPicked.Add(catItem.Id);
					}
					else
					{
						_extPicked.Remove(catItem.Id);
					}
				}
				else if (on)
				{
					_extInstPicked[xid] = xname;
				}
				else
				{
					_extInstPicked.Remove(xid);
				}
				PaintExtList();
			},
			Detail = () =>
			{
				OpenExtDetail(() =>
				{
					InstalledBrowserExtension installedBrowserExtension = ExtInstalledFind(browserKind, xid);
					return (installedBrowserExtension == null) ? null : ExtInstalledDetail(installedBrowserExtension);
				});
			}
		};
		extRowSpec.Chips.Add((x.Browser, (cat != null && _extSnap.WaitingEnable(x.Browser, cat)) ? ExtChipKind.Waiting : ExtChipKind.Have));
		extRowSpec.Remove.AddRange(ExtInstalledRemove(x, cat));
		return ExtListRow(extRowSpec);
	}

	private InstalledBrowserExtension ExtInstalledFind(BrowserKind b, string id)
	{
		if (_extSnap == null || !_extSnap.Installed.TryGetValue(b, out var value))
		{
			return null;
		}
		return value.FirstOrDefault((InstalledBrowserExtension i) => i.Id == id);
	}

	private ExtDetailSpec ExtInstalledDetail(InstalledBrowserExtension x)
	{
		BrowserExtension browserExtension = ExtCatalog.FirstOrDefault((BrowserExtension browserExtension2) => browserExtension2.IdFor(x.Browser) == x.Id);
		if (browserExtension != null)
		{
			return ExtCatDetail(browserExtension);
		}
		string value = BrowserName(x.Browser);
		ExtDetailSpec extDetailSpec = new ExtDetailSpec
		{
			Header = WithIcon(ExtIcon(browserExtension?.IconUrl, 64.0, x.IconPath), ExtDetailTitle(x.Name, "", "")),
			Note = L("Tiện ích không có trong danh mục của CA05 (bạn hoặc chương trình khác tự cài).", "This extension isn't in CA05's catalog (installed by you or another program)."),
			StoreUrl = ExtWebSearchLogic.StoreUrl(x.Id)
		};
		extDetailSpec.Status.Add((x.Version.Length > 0) ? L($"{value} · phiên bản {x.Version} · {x.Profiles.Count} hồ sơ", $"{value} · version {x.Version} · {x.Profiles.Count} profile(s)") : L($"{value} · {x.Profiles.Count} hồ sơ", $"{value} · {x.Profiles.Count} profile(s)"));
		BrowserExtension e = new BrowserExtension
		{
			Id = "inst-" + x.Id,
			Name = x.Name,
			NameEn = x.Name,
			ChromeId = ((x.Browser == BrowserKind.Chrome) ? x.Id : ""),
			EdgeId = ((x.Browser == BrowserKind.Edge) ? x.Id : "")
		};
		ExtEnableRows(extDetailSpec.Addresses, e, new BrowserKind[1] { x.Browser });
		foreach (var (text, item) in ExtInstalledRemove(x, null))
		{
			extDetailSpec.Actions.Add((text, text, item, false));
		}
		return extDetailSpec;
	}

	private void PaintExtFooter()
	{
		if (_extInstall != null)
		{
			int count = _extPicked.Count;
			_extInstall.Content = ((count > 0) ? L($"Cài ({count})", $"Install ({count})") : L("Cài", "Install"));
			_extInstall.IsEnabled = count > 0 && !_extBusy && _extSnap != null;
			PaintExtBulkBar();
			_extRescan.IsEnabled = !_extBusy;
			string value = ((_extSnap == null) ? "" : NewPcBrowserExt.BrowserNames(BrowserExtTarget.BrowsersOf(_extTarget).Where(_extSnap.Present.Contains)));
			System.Windows.Controls.TextBlock extSel = _extSel;
			string text;
			if (_extBusy)
			{
				text = ((_extBusyText.Length > 0) ? _extBusyText : L("Đang kiểm tra Chrome / Edge…", "Checking Chrome / Edge…"));
			}
			else if (_extSnap != null && !_extSnap.Present.Any())
			{
				text = L("Máy chưa có Chrome hoặc Edge — cài trình duyệt trước.", "Neither Chrome nor Edge is on this PC — install a browser first.");
			}
			else
			{
				text = ((count > 0) ? L($"Đã chọn {count} tiện ích · cài cho {value} trên máy này", $"{count} selected · installs for {value} on this PC") : L("Bấm Cài trên hàng, hoặc tick nhiều tiện ích rồi bấm Cài.", "Press Install on a row, or tick several extensions and press Install."));
			}
			extSel.Text = text;
		}
	}

	private void ExtSay(string text, bool warn)
	{
		if (_extMsgBox != null)
		{
			_extMsg.Text = text;
			_extMsgBox.SetResourceReference(Border.BackgroundProperty, warn ? "WarnBgBrush" : "HubOkPanelBg");
			_extMsgBox.Visibility = ((text.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
			if (ExtDetailOpen)
			{
				ExtDetailSay(text, warn);
			}
		}
	}

	private async Task ExtInstallAsync(IReadOnlyList<BrowserExtension> only = null)
	{
		if (_extBusy || _extSnap == null || (only == null && _extPicked.Count == 0))
		{
			return;
		}
		if (!ElevationService.IsElevated)
		{
			ExtSay(L("Cần chạy CA05 bằng quyền quản trị để cài tiện ích.", "CA05 must run as administrator to install extensions."), warn: true);
			return;
		}
		if (_catalogModel == null || _catalogModel.ExpiresAt <= ApiSigner.UnixNow())
		{
			ExtSay(L("Danh mục đã hết hạn — mở lại Cài phần mềm khi có mạng.", "The catalog expired — reopen Install Software when online."), warn: true);
			return;
		}
		BrowserExtSnapshot snap = _extSnap;
		List<BrowserExtension> list = only?.ToList() ?? ExtCatalog.Where((BrowserExtension browserExtension) => _extPicked.Contains(browserExtension.Id)).ToList();
		List<BrowserExtension> picked = list.Where((BrowserExtension browserExtension) => !browserExtension.UsesZip).ToList();
		List<BrowserExtension> zips = list.Where((BrowserExtension browserExtension) => browserExtension.UsesZip).ToList();
		_extBusy = true;
		_extBusyText = L($"Đang cài {list.Count} tiện ích…", $"Installing {list.Count} extension(s)…");
		PaintExtList();
		HashSet<BrowserKind> done = new HashSet<BrowserKind>();
		int ok = 0;
		int fail = 0;
		List<ExtEnablePanel.Item> installed = new List<ExtEnablePanel.Item>();
		Dictionary<string, List<BrowserKind>> rowTargets = picked.ToDictionary((BrowserExtension browserExtension) => browserExtension.Id, ExtRowTargets);
		await Task.Run(() =>
		{
			Win32ExtRegistry reg = new Win32ExtRegistry();
			foreach (BrowserExtension item in picked)
			{
				IReadOnlyDictionary<BrowserKind, ExtBrowserState> states = snap.StatesOf(item.Id);
				List<BrowserKind> list2 = rowTargets[item.Id].Where((BrowserKind b) => states.TryGetValue(b, out var value2) && value2 == ExtBrowserState.NotInstalled).ToList();
				if (list2.Count != 0)
				{
					try
					{
						BrowserExtLogic.Apply(reg, BrowserExtLogic.InstallWrites(item, list2, snap.Is64));
						ok++;
						foreach (BrowserKind item2 in list2)
						{
							done.Add(item2);
						}
						installed.Add(new ExtEnablePanel.Item(item, list2));
					}
					catch (Exception ex2)
					{
						fail++;
						Diag.Log("InstallHub", "Warn", "browserext install " + item.Id, ex2);
					}
				}
			}
		});
		List<string> zipFail = new List<string>();
		int zipOk = 0;
		foreach (BrowserExtension e in zips)
		{
			bool update = snap.ZipOf(e.Id) == ExtZipState.UpdateAvailable;
			try
			{
				ExtZipResult extZipResult = await ExtZipGuide.InstallAsync(e);
				if (extZipResult.Ok)
				{
					zipOk++;
					ExtZipGuide.ShowInstalled(this, e, extZipResult.Folder, update);
				}
				else
				{
					zipFail.Add(e.DisplayName + ": " + L(extZipResult.Vi, extZipResult.En));
				}
			}
			catch (Exception ex)
			{
				Diag.Log("InstallHub", "Warn", "browserext zip " + e.Id, ex);
				zipFail.Add(L(e.DisplayName + ": lỗi ngoài dự kiến (chi tiết trong nhật ký chẩn đoán).", e.DisplayName + ": unexpected error (details in the diagnostic log)."));
			}
		}
		_extBusy = false;
		if (only == null)
		{
			_extPicked.Clear();
		}
		else
		{
			foreach (BrowserExtension item3 in only)
			{
				_extPicked.Remove(item3.Id);
			}
		}
		string value = NewPcBrowserExt.BrowserNames(done);
		string text = ((ok > 0) ? L($"Đã cài {ok} tiện ích cho {value}. Lần mở {value} tới, trình duyệt sẽ hỏi bật tiện ích — bấm Bật tiện ích.", $"Installed {ok} extension(s) for {value}. Next time you open {value}, the browser will ask to enable them — click Enable extension.") : "");
		if (fail > 0)
		{
			text = ((text.Length > 0) ? (text + "\n") : "") + L($"{fail} tiện ích không ghi được khoá cài (chi tiết trong nhật ký chẩn đoán).", $"{fail} extension(s) could not be written (details in the diagnostic log).");
		}
		if (zipOk > 0)
		{
			text = ((text.Length > 0) ? (text + "\n") : "") + L($"Đã giải nén {zipOk} tiện ích cá nhân — làm theo hộp hướng dẫn để tải vào trình duyệt.", $"Unpacked {zipOk} personal extension(s) — follow the guide to load them in the browser.");
		}
		if (zipFail.Count > 0)
		{
			text = ((text.Length > 0) ? (text + "\n") : "") + string.Join("\n", zipFail);
		}
		fail += zipFail.Count;
		if (text.Length == 0)
		{
			text = L("Không có tiện ích nào cần cài: các tiện ích đã chọn đã có trên trình duyệt được chọn.", "Nothing to install: the selected extensions are already in the chosen browser(s).");
		}
		ExtSay(text, fail > 0);
		await ExtRescanAsync();
		ExtEnableSet(ExtEnablePanel.Accumulate(_extEnableHost.Content as ExtEnablePanel, installed, _extSnap));
	}

	private static string ZipStateText(BrowserExtension e, ExtZipState s, string have)
	{
		return s switch
		{
			ExtZipState.Installed => L("Bản cá nhân (ZIP) · đã giải nén, bản " + have, "Personal build (ZIP) · unpacked, version " + have), 
			ExtZipState.UpdateAvailable => L($"Có bản mới {e.ZipVersion} (đang có {have}) — tick rồi bấm Cài để cập nhật", $"New version {e.ZipVersion} available (you have {have}) — tick and press Install to update"), 
			_ => L("Bản cá nhân (ZIP) " + e.ZipVersion + " · chưa cài · CA05 giải nén, bạn tự tải vào trình duyệt", "Personal build (ZIP) " + e.ZipVersion + " · not installed · CA05 unpacks it, you load it in the browser"), 
		};
	}

	private async Task ExtZipRemoveAsync(BrowserExtension e)
	{
		if (!_extBusy)
		{
			string folder = ExtZipGuide.FolderOf(e);
			_extBusy = true;
			_extBusyText = L("Đang xoá bản giải nén của " + e.DisplayName + "…", "Deleting the unpacked copy of " + e.DisplayName + "…");
			PaintExtList();
			bool flag = await Task.Run(() => ExtZipLogic.Remove(folder));
			_extBusy = false;
			if (flag)
			{
				ExtSay("", warn: false);
				ExtZipGuide.ShowRemoved(this, e, folder);
			}
			else
			{
				ExtSay(L("Không xoá được thư mục " + folder + " (đang bị khoá — đóng trình duyệt rồi thử lại).", "Could not delete the folder " + folder + " (locked — close the browser and try again)."), warn: true);
			}
			await ExtRescanAsync();
		}
	}

	private async Task ExtRemoveAsync(BrowserKind b, string extId, string name, ExtRemoveAction act)
	{
		if (_extBusy || _extSnap == null)
		{
			return;
		}
		string browser = BrowserName(b);
		switch (act)
		{
		case ExtRemoveAction.OpenExtensionsPage:
		{
			string text = BrowserExtLogic.ExtensionsPageUrl(b, extId);
			string exe = (_extSnap.Exe.TryGetValue(b, out var value) ? value : "");
			ExtBrowserOpen.Result result = ((text.Length > 0) ? ExtBrowserOpen.Open(b, exe, text) : ExtBrowserOpen.Result.Failed);
			ExtSay(result switch
			{
				ExtBrowserOpen.Result.BrowserOpenedUrlCopied => L($"Đã mở {browser} và chép sẵn địa chỉ {text}. Dán (Ctrl+V) vào thanh địa chỉ, nhấn Enter rồi bấm Xoá ở {name}.", $"{browser} is open and {text} was copied. Paste it (Ctrl+V) into the address bar, press Enter, then click Remove on {name}."), 
				ExtBrowserOpen.Result.Failed => L($"Không mở được {browser}. Mở {browser}, vào trang Tiện ích rồi xoá {name}.", $"Could not open {browser}. Open {browser}, go to Extensions and remove {name}."), 
				_ => L($"Đã mở {browser}. Gõ {text} vào thanh địa chỉ, nhấn Enter rồi bấm Xoá ở {name}.", $"{browser} is open. Type {text} in the address bar, press Enter, then click Remove on {name}."), 
			}, result == ExtBrowserOpen.Result.Failed);
			break;
		}
		case ExtRemoveAction.DeleteRegistry:
		{
			if (!ElevationService.IsElevated)
			{
				ExtSay(L("Cần chạy CA05 bằng quyền quản trị để gỡ tiện ích.", "CA05 must run as administrator to remove extensions."), warn: true);
				break;
			}
			bool is64 = _extSnap.Is64;
			_extBusy = true;
			_extBusyText = L($"Đang gỡ {name} khỏi {browser}…", $"Removing {name} from {browser}…");
			PaintExtList();
			bool flag = await Task.Run(() =>
			{
				try
				{
					BrowserExtLogic.RemoveRegistry(new Win32ExtRegistry(), b, extId, is64);
					return true;
				}
				catch (Exception ex)
				{
					Diag.Log("InstallHub", "Warn", "browserext remove " + extId, ex);
					return false;
				}
			});
			_extBusy = false;
			ExtSay(flag ? L($"Đã gỡ {name} khỏi {browser}. Đóng hẳn rồi mở lại {browser} để trình duyệt gỡ tiện ích.", $"Removed {name} from {browser}. Close {browser} completely and reopen it so the browser removes the extension.") : L("Không gỡ được " + name + " (chi tiết trong nhật ký chẩn đoán).", "Could not remove " + name + " (details in the diagnostic log)."), !flag);
			if (flag)
			{
				ExtEnableDrop(new (BrowserKind, string)[1] { (b, extId) });
			}
			await ExtRescanAsync();
			break;
		}
		}
	}

	private CardFlowPanel ExtRowsGroup(Panel into)
	{
		CardFlowPanel cardFlowPanel = new CardFlowPanel();
		Border border = new Border
		{
			Child = cardFlowPanel
		};
		StyleExtRowsGroup(border, cardFlowPanel);
		into.Children.Add(border);
		return cardFlowPanel;
	}

	private void StyleExtRowsGroup(Border card, CardFlowPanel rows)
	{
		bool flag = (rows.IsGrid = GridView);
		card.CornerRadius = new CornerRadius((!flag) ? 10 : 0);
		card.BorderThickness = new Thickness((!flag) ? 1 : 0);
		card.Margin = new Thickness(0.0, flag ? 4 : 0, 0.0, flag ? 4 : 8);
		card.ClipToBounds = !flag;
		if (flag)
		{
			card.Background = Brushes.Transparent;
			card.BorderBrush = null;
		}
		else
		{
			card.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
			card.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		}
	}

	private static System.Windows.Controls.Button ExtSmallButton(string text, string style, string name, string tip = null)
	{
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = text,
			Padding = new Thickness(12.0, 3.0, 12.0, 3.0),
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
			FontSize = 12.5,
			MinHeight = 0.0,
			MinWidth = 0.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, style);
		AutomationProperties.SetName(button, name);
		if (!string.IsNullOrEmpty(tip))
		{
			button.ToolTip = tip;
		}
		return button;
	}

	private static Border ExtChip(string text, string bg, string fg, string tip = null)
	{
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = text,
			FontSize = 11.5,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, fg);
		Border border = new Border
		{
			Child = textBlock,
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(7.0, 0.0, 7.0, 1.0),
			Margin = new Thickness(0.0, 0.0, 5.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		border.SetResourceReference(Border.BackgroundProperty, bg);
		if (tip != null)
		{
			border.ToolTip = tip;
		}
		return border;
	}

	private static Border ExtStateChip(BrowserKind b, ExtChipKind k)
	{
		var (vi, en) = ExtRowLogic.ChipText(b, k);
		return k switch
		{
			ExtChipKind.Have => ExtChip(L(vi, en), "HubOkPanelBg", "TextBrush"), 
			ExtChipKind.Waiting => ExtChip(L(vi, en), "WarnBgBrush", "TextBrush", L("Trình duyệt tắt sẵn tiện ích cài từ ngoài — mở chi tiết để bật.", "The browser turns off extensions added from outside — open the details to turn it on.")), 
			_ => ExtChip(L(vi, en), "Surface2Brush", "TextMutedBrush"), 
		};
	}

	private static bool InsideButton(object src)
	{
		DependencyObject dependencyObject = src as DependencyObject;
		while (dependencyObject != null)
		{
			if ((dependencyObject is ButtonBase || dependencyObject is System.Windows.Controls.TextBox) ? true : false)
			{
				return true;
			}
			bool flag = ((dependencyObject is Visual || dependencyObject is Visual3D) ? true : false);
			dependencyObject = (flag ? VisualTreeHelper.GetParent(dependencyObject) : LogicalTreeHelper.GetParent(dependencyObject));
		}
		return false;
	}

	private Border ExtListRow(ExtRowSpec s)
	{
		if (!GridView)
		{
			return ExtListRowCore(s);
		}
		return ExtGridCard(s);
	}

	private Border ExtListRowCore(ExtRowSpec s)
	{
		Grid grid = new Grid();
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
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		bool? picked = s.Picked;
		if (picked.HasValue)
		{
			bool valueOrDefault = picked == true;
			CheckBox cb = new CheckBox
			{
				IsChecked = valueOrDefault,
				IsEnabled = s.CanPick,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
			};
			AutomationProperties.SetName(cb, L("Chọn " + s.Name, "Select " + s.Name));
			cb.Click += (object _, RoutedEventArgs __) =>
			{
				s.OnPick?.Invoke(cb.IsChecked == true);
			};
			grid.Children.Add(cb);
		}
		Border border = s.Icon ?? ExtIcon(null, 40.0);
		border.VerticalAlignment = VerticalAlignment.Center;
		Grid.SetColumn(border, 1);
		grid.Children.Add(border);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			TextTrimming = TextTrimming.CharacterEllipsis,
			TextWrapping = TextWrapping.NoWrap,
			ToolTip = s.Name
		};
		textBlock.Inlines.Add(new Run(s.Name)
		{
			FontWeight = FontWeights.SemiBold,
			FontSize = 14.0
		});
		if (s.Publisher.Length > 0)
		{
			Run run = new Run("   " + s.Publisher)
			{
				FontSize = 12.0
			};
			run.SetResourceReference(TextElement.ForegroundProperty, "TextMutedBrush");
			textBlock.Inlines.Add(run);
		}
		stackPanel.Children.Add(textBlock);
		if (s.Desc.Length > 0)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = s.Desc,
				FontSize = 12.5,
				TextTrimming = TextTrimming.CharacterEllipsis,
				TextWrapping = TextWrapping.NoWrap,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0),
				ToolTip = s.Desc
			});
		}
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
			ClipToBounds = true
		};
		if (s.Stats.Length > 0)
		{
			stackPanel2.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = s.Stats,
				FontSize = 12.0,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
			}));
		}
		foreach (var (b, k) in s.Chips)
		{
			stackPanel2.Children.Add(ExtStateChip(b, k));
		}
		if (s.Zip)
		{
			stackPanel2.Children.Add(ExtChip("ZIP", "Surface2Brush", "TextMutedBrush", L("Bản cá nhân: CA05 giải nén, bạn tự tải vào trình duyệt.", "Personal build: CA05 unpacks it, you load it in the browser.")));
		}
		if (s.Unreviewed)
		{
			stackPanel2.Children.Add(ExtChip(L("Chưa qua CA05 duyệt", "Not reviewed by CA05"), "WarnBgBrush", "WarnBrush"));
		}
		if (s.Note.Length > 0)
		{
			stackPanel2.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = s.Note,
				FontSize = 12.0,
				VerticalAlignment = VerticalAlignment.Center,
				TextTrimming = TextTrimming.CharacterEllipsis,
				ToolTip = s.Note
			}));
		}
		if (stackPanel2.Children.Count > 0)
		{
			stackPanel.Children.Add(stackPanel2);
		}
		Grid.SetColumn(stackPanel, 2);
		grid.Children.Add(stackPanel);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
		};
		(string, string, Action, bool)? install = s.Install;
		if (install.HasValue)
		{
			(string, string, Action, bool) valueOrDefault2 = install.GetValueOrDefault();
			System.Windows.Controls.Button button = ExtSmallButton(valueOrDefault2.Item1, valueOrDefault2.Item4 ? "HubBtnMain" : "HubBtnSoft", L(valueOrDefault2.Item2 + ": " + s.Name, valueOrDefault2.Item2 + ": " + s.Name), valueOrDefault2.Item2);
			button.IsEnabled = !_extBusy;
			Action run2 = valueOrDefault2.Item3;
			button.Click += (object _, RoutedEventArgs __) =>
			{
				run2();
			};
			stackPanel3.Children.Add(button);
		}
		if (s.Remove.Count > 0)
		{
			stackPanel3.Children.Add(ExtRemoveButton(s.Remove, s.Name));
		}
		if (s.Detail != null)
		{
			System.Windows.Controls.Button button2 = ExtSmallButton("⋯", "HubBtnSoft", L("Chi tiết " + s.Name, "Details of " + s.Name), L("Xem chi tiết, quyền, địa chỉ trang tiện ích", "View details, permissions and the extensions page address"));
			button2.Padding = new Thickness(9.0, 3.0, 9.0, 3.0);
			Action d = s.Detail;
			button2.Click += (object _, RoutedEventArgs __) =>
			{
				d();
			};
			stackPanel3.Children.Add(button2);
		}
		Grid.SetColumn(stackPanel3, 3);
		grid.Children.Add(stackPanel3);
		Border row = new Border
		{
			Child = grid,
			Padding = new Thickness(12.0, 7.0, 12.0, 7.0),
			BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0),
			MinHeight = 64.0,
			Background = Brushes.Transparent
		};
		row.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		AutomationProperties.SetName(row, s.Name);
		if (s.Detail != null)
		{
			row.Cursor = Cursors.Hand;
			Action d2 = s.Detail;
			row.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
			{
				if (!InsideButton(e.OriginalSource))
				{
					d2();
				}
			};
		}
		row.MouseEnter += (object _, MouseEventArgs __) =>
		{
			row.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		};
		row.MouseLeave += (object _, MouseEventArgs __) =>
		{
			row.Background = Brushes.Transparent;
		};
		return row;
	}

	private System.Windows.Controls.Button ExtRemoveButton(List<(string Text, Action Run)> options, string name)
	{
		if (options.Count == 1)
		{
			System.Windows.Controls.Button button = ExtSmallButton(L("Gỡ", "Remove"), "HubBtnSoft", L(options[0].Text + ": " + name, options[0].Text + ": " + name), options[0].Text);
			button.IsEnabled = !_extBusy;
			Action run = options[0].Run;
			button.Click += (object _, RoutedEventArgs __) =>
			{
				run();
			};
			return button;
		}
		System.Windows.Controls.Button button2 = ExtSmallButton(L("Gỡ ▾", "Remove ▾"), "HubBtnSoft", L("Gỡ " + name, "Remove " + name), L("Chọn trình duyệt cần gỡ", "Choose the browser to remove it from"));
		button2.IsEnabled = !_extBusy;
		ContextMenu menu = new ContextMenu
		{
			PlacementTarget = button2,
			Placement = PlacementMode.Bottom
		};
		foreach (var option in options)
		{
			string item = option.Text;
			Action item2 = option.Run;
			System.Windows.Controls.MenuItem menuItem = new System.Windows.Controls.MenuItem
			{
				Header = item
			};
			Action r = item2;
			menuItem.Click += (object _, RoutedEventArgs __) =>
			{
				r();
			};
			menu.Items.Add(menuItem);
		}
		button2.ContextMenu = menu;
		button2.Click += (object _, RoutedEventArgs __) =>
		{
			menu.IsOpen = true;
		};
		return button2;
	}

	private static string RemoveLabel(ExtTarget t)
	{
		return t switch
		{
			ExtTarget.Edge => L("Gỡ khỏi Edge", "Remove from Edge"), 
			ExtTarget.Both => L("Gỡ khỏi cả hai", "Remove from both"), 
			_ => L("Gỡ khỏi Chrome", "Remove from Chrome"), 
		};
	}

	private static string InstallLabel(ExtTarget t)
	{
		return t switch
		{
			ExtTarget.Edge => L("Cài vào Edge", "Install to Edge"), 
			ExtTarget.Both => L("Cài vào cả hai", "Install to both"), 
			_ => L("Cài vào Chrome", "Install to Chrome"), 
		};
	}

	private List<(ExtTarget T, List<ExtBulkOp> Ops)> ExtRemovePlans(ExtBulkItem item)
	{
		List<(ExtTarget, List<ExtBulkOp>)> list = new List<(ExtTarget, List<ExtBulkOp>)>();
		if (item == null || _extSnap == null)
		{
			return list;
		}
		ExtTarget[] array = new ExtTarget[3]
		{
			ExtTarget.Chrome,
			ExtTarget.Edge,
			ExtTarget.Both
		};
		foreach (ExtTarget extTarget in array)
		{
			List<ExtBulkOp> list2 = ExtBulkLogic.Plan(new ExtBulkItem[1] { item }, install: false, extTarget, _extSnap.Present);
			if (list2.Count != 0 && (extTarget != ExtTarget.Both || list2.Select((ExtBulkOp o) => o.Browser).Distinct().Count() >= 2))
			{
				list.Add((extTarget, list2));
			}
		}
		return list;
	}

	private List<(ExtTarget T, List<ExtBulkOp> Ops)> ExtInstallPlans(ExtBulkItem item)
	{
		List<(ExtTarget, List<ExtBulkOp>)> list = new List<(ExtTarget, List<ExtBulkOp>)>();
		if (item == null || _extSnap == null)
		{
			return list;
		}
		foreach (ExtTarget item2 in BrowserExtTarget.Choices(_extSnap.Present))
		{
			List<ExtBulkOp> list2 = ExtBulkLogic.Plan(new ExtBulkItem[1] { item }, install: true, item2, _extSnap.Present);
			if (list2.Count != 0 && (item2 != ExtTarget.Both || list2.Select((ExtBulkOp o) => o.Browser).Distinct().Count() >= 2))
			{
				list.Add((item2, list2));
			}
		}
		return list;
	}

	private void ExtRunOne(ExtBulkItem item, List<ExtBulkOp> ops, ExtWebItem web = null)
	{
		if (!_extBusy && _extSnap != null && item != null && ops.Count != 0)
		{
			Dictionary<string, ExtWebItem> dictionary = new Dictionary<string, ExtWebItem>(StringComparer.Ordinal);
			if (web != null)
			{
				dictionary[item.Key] = web;
			}
			ExtRunOpsAsync(new List<ExtBulkItem> { item }, ops, dictionary, ops.Select((ExtBulkOp o) => o.Browser).Distinct().ToList(), clearPicks: false);
		}
	}

	private void ExtAddChips(ExtRowSpec s, Func<BrowserKind, ExtChipKind?> chipOf)
	{
		if (_extSnap == null)
		{
			return;
		}
		foreach (BrowserKind item in BrowserExtSnapshot.Browsers.Where(_extSnap.Present.Contains))
		{
			ExtChipKind? extChipKind = chipOf(item);
			if (extChipKind.HasValue)
			{
				ExtChipKind valueOrDefault = extChipKind.GetValueOrDefault();
				s.Chips.Add((item, valueOrDefault));
			}
		}
	}

	private void BuildExtDetailLayer(Grid page)
	{
		Grid grid = new Grid
		{
			Visibility = Visibility.Collapsed
		};
		Border border = new Border
		{
			Background = new SolidColorBrush(Color.FromArgb(85, 0, 0, 0))
		};
		border.MouseLeftButtonUp += (object _, MouseButtonEventArgs __) =>
		{
			CloseExtDetail();
		};
		grid.Children.Add(border);
		_extDetailBody = new StackPanel
		{
			Margin = new Thickness(18.0, 14.0, 18.0, 18.0)
		};
		ScrollViewer child = new ScrollViewer
		{
			Content = _extDetailBody,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		_extDetailPanel = new Border
		{
			Child = child,
			HorizontalAlignment = HorizontalAlignment.Right,
			BorderThickness = new Thickness(1.0, 0.0, 0.0, 0.0),
			Width = 460.0
		};
		_extDetailPanel.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		_extDetailPanel.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		AutomationProperties.SetName(_extDetailPanel, L("Chi tiết tiện ích", "Extension details"));
		grid.Children.Add(_extDetailPanel);
		Grid.SetRowSpan(grid, Math.Max(1, page.RowDefinitions.Count));
		System.Windows.Controls.Panel.SetZIndex(grid, 10);
		page.Children.Add(grid);
		page.SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			_extDetailPanel.Width = Math.Max(0.0, Math.Min(e.NewSize.Width - 48.0, Math.Max(300.0, Math.Min(480.0, e.NewSize.Width * 0.62))));
		};
		page.PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.Escape && _extDetailLayer.Visibility == Visibility.Visible)
			{
				CloseExtDetail();
				e.Handled = true;
			}
		};
		_extDetailLayer = grid;
	}

	private void OpenExtDetail(Func<ExtDetailSpec> src)
	{
		if (_extDetailLayer != null)
		{
			_extDetailSrc = src;
			_extDetailNoteText = "";
			_extDetailNoteWarn = false;
			PaintExtDetail();
		}
	}

	private void CloseExtDetail()
	{
		_extDetailSrc = null;
		if (_extDetailLayer != null)
		{
			_extDetailLayer.Visibility = Visibility.Collapsed;
		}
	}

	private void ExtDetailSay(string text, bool warn)
	{
		_extDetailNoteText = text ?? "";
		_extDetailNoteWarn = warn;
		if (_extDetailNote != null)
		{
			_extDetailNote.Text = _extDetailNoteText;
			_extDetailNote.Visibility = ((_extDetailNoteText.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
			_extDetailNote.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, warn ? "WarnBrush" : "TextMutedBrush");
		}
	}

	private void PaintExtDetail()
	{
		if (_extDetailSrc == null || _extDetailLayer == null)
		{
			return;
		}
		ExtDetailSpec extDetailSpec;
		try
		{
			extDetailSpec = _extDetailSrc();
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.extDetail", ex);
			extDetailSpec = null;
		}
		if (extDetailSpec == null)
		{
			CloseExtDetail();
			return;
		}
		_extDetailLayer.Visibility = Visibility.Visible;
		StackPanel extDetailBody = _extDetailBody;
		extDetailBody.Children.Clear();
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		System.Windows.Controls.Button button = ExtSmallButton("✕", "HubBtnSoft", L("Đóng chi tiết", "Close details"), L("Đóng (Esc)", "Close (Esc)"));
		button.VerticalAlignment = VerticalAlignment.Top;
		button.Click += (object _, RoutedEventArgs __) =>
		{
			CloseExtDetail();
		};
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		if (extDetailSpec.Header != null)
		{
			dockPanel.Children.Add(extDetailSpec.Header);
		}
		extDetailBody.Children.Add(dockPanel);
		if (extDetailSpec.Unreviewed)
		{
			WrapPanel wrapPanel = new WrapPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
			};
			wrapPanel.Children.Add(ExtChip(L("Chưa qua CA05 duyệt", "Not reviewed by CA05"), "WarnBgBrush", "WarnBrush"));
			extDetailBody.Children.Add(wrapPanel);
		}
		if (extDetailSpec.Desc.Length > 0)
		{
			extDetailBody.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = extDetailSpec.Desc,
				TextWrapping = TextWrapping.Wrap,
				FontSize = 13.0,
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
			});
		}
		if (extDetailSpec.Note.Length > 0)
		{
			extDetailBody.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = extDetailSpec.Note,
				TextWrapping = TextWrapping.Wrap,
				FontSize = 12.5,
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
			}));
		}
		if (extDetailSpec.Actions.Count > 0)
		{
			WrapPanel wrapPanel2 = new WrapPanel
			{
				Margin = new Thickness(-6.0, 0.0, 0.0, 6.0)
			};
			foreach (var action in extDetailSpec.Actions)
			{
				string item = action.Text;
				string item2 = action.Tip;
				Action item3 = action.Run;
				bool item4 = action.Main;
				System.Windows.Controls.Button button2 = ExtSmallButton(item, item4 ? "HubBtnMain" : "HubBtnSoft", item, item2);
				button2.Margin = new Thickness(6.0, 0.0, 0.0, 6.0);
				button2.Padding = new Thickness(12.0, 4.0, 12.0, 4.0);
				button2.IsEnabled = !_extBusy;
				Action r = item3;
				button2.Click += (object _, RoutedEventArgs __) =>
				{
					r();
				};
				wrapPanel2.Children.Add(button2);
			}
			extDetailBody.Children.Add(wrapPanel2);
		}
		_extDetailNote = new System.Windows.Controls.TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		extDetailBody.Children.Add(_extDetailNote);
		ExtDetailSay(_extDetailNoteText, _extDetailNoteWarn);
		if (extDetailSpec.Status.Count > 0)
		{
			extDetailBody.Children.Add(Section(L("Trạng thái trên máy này", "Status on this PC")));
			foreach (string item7 in extDetailSpec.Status)
			{
				extDetailBody.Children.Add(Muted(new System.Windows.Controls.TextBlock
				{
					Text = item7,
					TextWrapping = TextWrapping.Wrap,
					FontSize = 12.5,
					Margin = new Thickness(0.0, 0.0, 0.0, 2.0)
				}));
			}
		}
		if (extDetailSpec.Addresses.Count > 0)
		{
			extDetailBody.Children.Add(Section(L("Trang tiện ích của trình duyệt", "Browser extensions page")));
			extDetailBody.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				TextWrapping = TextWrapping.Wrap,
				FontSize = 12.0,
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0),
				Text = L("Trình duyệt không mở được địa chỉ này từ ứng dụng khác: sao chép rồi dán vào thanh địa chỉ để bật / gỡ tiện ích.", "Browsers won't open this address from another app: copy it and paste it into the address bar to turn the extension on or remove it.")
			}));
			foreach (FrameworkElement address in extDetailSpec.Addresses)
			{
				extDetailBody.Children.Add(address);
			}
		}
		if (extDetailSpec.Permissions.Count > 0)
		{
			extDetailBody.Children.Add(Section(L("Quyền tiện ích xin", "Permissions requested")));
			foreach (var permission in extDetailSpec.Permissions)
			{
				string item5 = permission.Text;
				bool item6 = permission.Risky;
				System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
				{
					Text = "• " + item5,
					TextWrapping = TextWrapping.Wrap,
					FontSize = 12.5,
					Margin = new Thickness(0.0, 0.0, 0.0, 2.0)
				};
				textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, item6 ? "WarnBrush" : "TextMutedBrush");
				extDetailBody.Children.Add(textBlock);
			}
		}
		if (extDetailSpec.StoreUrl.Length <= 0)
		{
			return;
		}
		System.Windows.Controls.Button button3 = ExtSmallButton(L("Mở trang cửa hàng", "Open the store page"), "HubBtnSoft", L("Mở trang tiện ích trên cửa hàng", "Open the extension's store page"), extDetailSpec.StoreUrl);
		button3.HorizontalAlignment = HorizontalAlignment.Left;
		button3.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
		string url = extDetailSpec.StoreUrl;
		button3.Click += (object _, RoutedEventArgs __) =>
		{
			try
			{
				SoftwareCenterService.OpenUrl(url);
			}
			catch (Exception ex2)
			{
				Diag.Silent("InstallHub.extStore", ex2);
				ExtDetailSay(L("Không mở được trình duyệt mặc định.", "Could not open the default browser."), warn: true);
			}
		};
		extDetailBody.Children.Add(button3);
		static System.Windows.Controls.TextBlock Section(string t)
		{
			return new System.Windows.Controls.TextBlock
			{
				Text = t,
				FontWeight = FontWeights.SemiBold,
				FontSize = 13.5,
				Margin = new Thickness(0.0, 6.0, 0.0, 4.0)
			};
		}
	}

	private static StackPanel ExtDetailTitle(string name, string publisher, string stats)
	{
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = name,
			FontWeight = FontWeights.SemiBold,
			FontSize = 17.0,
			TextWrapping = TextWrapping.Wrap
		});
		if (!string.IsNullOrEmpty(publisher))
		{
			stackPanel.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = publisher,
				FontSize = 12.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
			}));
		}
		if (!string.IsNullOrEmpty(stats))
		{
			stackPanel.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = stats,
				FontSize = 12.5,
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
			}));
		}
		return stackPanel;
	}

	private static HttpClient MakeExtWebHttp()
	{
		HttpClient httpClient = new HttpClient(new SocketsHttpHandler
		{
			AllowAutoRedirect = false,
			ConnectTimeout = TimeSpan.FromSeconds(10L),
			PooledConnectionLifetime = TimeSpan.FromMinutes(5L)
		})
		{
			Timeout = TimeSpan.FromSeconds(15L),
			MaxResponseContentBufferSize = 1048576L
		};
		try
		{
			httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("CA05");
		}
		catch (FormatException)
		{
		}
		return httpClient;
	}

	private static HttpClient MakeExtStoreHttp()
	{
		HttpClient httpClient = new HttpClient(new SocketsHttpHandler
		{
			AllowAutoRedirect = false,
			ConnectTimeout = TimeSpan.FromSeconds(8L),
			PooledConnectionLifetime = TimeSpan.FromMinutes(5L),
			AutomaticDecompression = (DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli)
		})
		{
			Timeout = TimeSpan.FromSeconds(10L),
			MaxResponseContentBufferSize = 6291456L
		};
		try
		{
			httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36");
			httpClient.DefaultRequestHeaders.AcceptLanguage.ParseAdd(LanguageManager.IsEnglish ? "en" : "vi,en;q=0.8");
		}
		catch (FormatException)
		{
		}
		return httpClient;
	}

	private StackPanel BuildExtWebBox()
	{
		_extWebBox = new StackPanel
		{
			Margin = new Thickness(0.0, 14.0, 0.0, 6.0),
			Visibility = Visibility.Collapsed
		};
		AutomationProperties.SetName(_extWebBox, L("Trên Chrome Web Store", "On Chrome Web Store"));
		_extWebTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(500L)
		};
		_extWebTimer.Tick += (object? _, EventArgs __) =>
		{
			_extWebTimer.Stop();
			_ = ExtWebSearchAsync();
		};
		return _extWebBox;
	}

	private void ExtWebQueryChanged()
	{
		if (_extWebTimer != null)
		{
			_extWebTimer.Stop();
			if (ExtWebSearchLogic.NormalizeQuery(_extSearch.Text) == null)
			{
				_extWebCts?.Cancel();
				_extWebQuery = null;
				_extWebLoading = false;
				_extWebErr = ExtWebError.None;
				_extWebItems = new List<ExtWebItem>();
				PaintExtWeb();
			}
			else
			{
				_extWebTimer.Start();
			}
		}
	}

	private async Task ExtWebSearchAsync()
	{
		string q = ExtWebSearchLogic.NormalizeQuery(_extSearch?.Text);
		if (q == null || ExtWebConfig.Mode == ExtSearchMode.Off || (q == _extWebQuery && (_extWebLoading || _extWebErr == ExtWebError.None)))
		{
			return;
		}
		_extWebCts?.Cancel();
		CancellationTokenSource cts = (_extWebCts = new CancellationTokenSource());
		_extWebQuery = q;
		_extWebErr = ExtWebError.None;
		bool en = LanguageManager.IsEnglish;
		if (ExtWebCacheMem.TryGet(q, en, out var items))
		{
			_extWebLoading = false;
			_extWebItems = items;
			_extWebServerHidden = (ExtWebServerHiddenMem.TryGetValue((en ? "en|" : "vi|") + q.ToLowerInvariant(), out var value) ? value : 0);
			PaintExtWeb();
			return;
		}
		_extWebLoading = true;
		PaintExtWeb();
		List<ExtWebItem> items2 = new List<ExtWebItem>();
		ExtWebError err = ExtWebError.None;
		List<List<ExtWebItem>> lists = new List<List<ExtWebItem>>();
		int hidden = 0;
		try
		{
			foreach (string item2 in ExtIntentLogic.StoreQueries(q))
			{
				var (item, extWebError, val) = await ExtWebQueryAsync(item2, en, cts.Token);
				if (extWebError == ExtWebError.None)
				{
					lists.Add(item);
					hidden = Math.Max(hidden, val);
				}
				else
				{
					err = extWebError;
				}
			}
		}
		catch (OperationCanceledException) when (cts.IsCancellationRequested)
		{
			return;
		}
		if (lists.Count > 0)
		{
			items2 = ExtIntentLogic.Merge(lists);
			err = ExtWebError.None;
		}
		if (!cts.IsCancellationRequested && cts == _extWebCts)
		{
			if (err == ExtWebError.None)
			{
				ExtWebCacheMem.Put(q, en, items2);
				ExtWebServerHiddenMem[(en ? "en|" : "vi|") + q.ToLowerInvariant()] = hidden;
			}
			_extWebLoading = false;
			_extWebErr = err;
			_extWebItems = items2;
			_extWebServerHidden = hidden;
			PaintExtWeb();
		}
	}

	private async Task<(List<ExtWebItem> Items, ExtWebError Err, int ServerHidden)> ExtWebQueryAsync(string q, bool en, CancellationToken ct)
	{
		List<ExtWebItem> items = new List<ExtWebItem>();
		ExtWebError err = ExtWebError.None;
		int serverHidden = 0;
		bool flag = default;
		foreach (var item in ExtWebSearchLogic.Sources(ExtWebConfig, q, en))
		{
			string url = item.Url;
			bool store = item.Store;
			TimeSpan timeSpan = _extWebLastCall + TimeSpan.FromSeconds(1L) - DateTime.UtcNow;
			if (timeSpan > TimeSpan.Zero)
			{
				await Task.Delay(timeSpan, ct);
			}
			_extWebLastCall = DateTime.UtcNow;
			try
			{
				using HttpResponseMessage resp = await (store ? ExtStoreHttp : ExtWebHttp).GetAsync(url, ct);
				err = ExtWebSearchLogic.ErrorOf((int)resp.StatusCode);
				if (err == ExtWebError.None)
				{
					string text = await resp.Content.ReadAsStringAsync(ct);
					items = (store ? ExtWebSearchLogic.ParseStoreHtml(text) : ExtWebSearchLogic.Parse(text));
					serverHidden = ((!store) ? ExtWebSearchLogic.HiddenCount(0, ExtWebSearchLogic.ParseTotal(text), items.Count) : 0);
				}
			}
			catch (Exception ex) when (((Func<bool>)delegate
			{
				// Could not convert BlockContainer to single expression
				flag = !ct.IsCancellationRequested;
				if (flag)
				{
					flag = ((ex is HttpRequestException || ex is TaskCanceledException || ex is IOException || ex is InvalidOperationException) ? true : false);
				}
				return flag;
			}).Invoke())
			{
				err = ExtWebError.Network;
				Diag.Silent("InstallHub.extWeb", ex);
			}
			if (err != ExtWebError.None || items.Count <= 0)
			{
				if (store && err != ExtWebError.None)
				{
					err = ExtWebError.Network;
				}
				continue;
			}
			break;
		}
		return (Items: items, Err: err, ServerHidden: serverHidden);
	}

	private void PaintExtWeb()
	{
		if (_extWebBox == null)
		{
			return;
		}
		_extWebBox.Children.Clear();
		_extShownWeb.Clear();
		if (_extWebQuery == null || _extGroup == "*installed" || ExtWebConfig.Mode == ExtSearchMode.Off)
		{
			_extWebBox.Visibility = Visibility.Collapsed;
			return;
		}
		_extWebBox.Visibility = Visibility.Visible;
		_extWebBox.Children.Add(ExtStoreHeader(L("Trên Chrome Web Store", "On Chrome Web Store"), !_extWebLoading && _extWebItems.Count > 1));
		_extWebBox.Children.Add(Muted(new System.Windows.Controls.TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			Margin = new Thickness(2.0, 0.0, 0.0, 8.0),
			Text = L("Kết quả lấy thẳng từ cửa hàng của Google. Cài vào trình duyệt đã chọn ở ô Cài vào (Chrome / Edge).", "Results come straight from Google's store. Installs to the browser chosen in Install into (Chrome / Edge).")
		}));
		List<string> catalogChromeIds = (from e in ExtCatalog
			where e.ChromeId.Length > 0
			select e.ChromeId).ToList();
		HashSet<string> above = new HashSet<string>(from e in ExtCatalog
			where _extRowOf.ContainsKey(e.Id) && e.ChromeId.Length > 0
			select e.ChromeId, StringComparer.Ordinal);
		List<ExtWebItem> list = ExtRowLogic.Sort(from x in ExtWebSearchLogic.Filter(_extWebItems, ExtWebConfig, catalogChromeIds, out var belowThreshold)
			where !above.Contains(x.Id)
			select x, _extSort);
		int num = ExtWebSearchLogic.HiddenCount(belowThreshold, _extWebServerHidden, _extWebItems.Count);
		string text;
		if (_extWebLoading)
		{
			text = L("Đang tìm trên Chrome Web Store…", "Searching the Chrome Web Store…");
		}
		else if (_extWebErr != ExtWebError.None)
		{
			text = ExtWebSearchLogic.ErrorText(_extWebErr, LanguageManager.IsEnglish);
		}
		else if (list.Count == 0 && num > 0)
		{
			text = ExtWebSearchLogic.ThresholdText(num, ExtWebConfig, LanguageManager.IsEnglish);
		}
		else
		{
			text = ((list.Count == 0) ? L("Không tìm thấy tiện ích nào khác trên Chrome Web Store.", "No other extensions found on the Chrome Web Store.") : "");
		}
		if (text.Length > 0)
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = text,
				TextWrapping = TextWrapping.Wrap,
				FontSize = 13.0,
				Margin = new Thickness(4.0, 2.0, 4.0, 8.0)
			};
			textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, (_extWebErr != ExtWebError.None && !_extWebLoading) ? "WarnBrush" : "TextMutedBrush");
			_extWebBox.Children.Add(textBlock);
		}
		if (_extWebLoading)
		{
			return;
		}
		if (list.Count > 0)
		{
			CardFlowPanel cardFlowPanel = ExtRowsGroup(_extWebBox);
			foreach (ExtWebItem item in list)
			{
				cardFlowPanel.Children.Add(ExtWebRow(item, _extShownWeb));
			}
		}
		if (list.Count > 0 && num > 0)
		{
			_extWebBox.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = ExtWebSearchLogic.ThresholdText(num, ExtWebConfig, LanguageManager.IsEnglish),
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(4.0, 2.0, 4.0, 6.0)
			}));
		}
	}

	private List<BrowserKind> ExtWebTargets()
	{
		if (_extSnap != null)
		{
			return (from b in BrowserExtTarget.BrowsersOf(_extTarget)
				where _extSnap.Exe.ContainsKey(b)
				select b).ToList();
		}
		return new List<BrowserKind>();
	}

	private FrameworkElement ExtStoreHeader(string title, bool withSort)
	{
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(2.0, 0.0, 0.0, 2.0),
			LastChildFill = true
		};
		if (withSort)
		{
			ComboBox box = new ComboBox
			{
				MinWidth = 120.0,
				FontSize = 12.5,
				VerticalAlignment = VerticalAlignment.Center
			};
			AutomationProperties.SetName(box, L("Sắp xếp kết quả cửa hàng", "Sort store results"));
			(ExtSort, string)[] array = new (ExtSort, string)[3]
			{
				(ExtSort.Relevance, L("Liên quan", "Relevance")),
				(ExtSort.Rating, L("Sao", "Rating")),
				(ExtSort.Users, L("Lượt dùng", "Users"))
			};
			for (int i = 0; i < array.Length; i++)
			{
				var (extSort, content) = array[i];
				box.Items.Add(new ComboBoxItem
				{
					Content = content,
					Tag = extSort
				});
			}
			box.SelectedItem = box.Items.Cast<ComboBoxItem>().First((ComboBoxItem comboBoxItem) => (ExtSort)comboBoxItem.Tag == _extSort);
			box.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
			{
				if (box.SelectedItem is ComboBoxItem comboBoxItem && (ExtSort)comboBoxItem.Tag != _extSort)
				{
					_extSort = (ExtSort)comboBoxItem.Tag;
					Dispatcher.BeginInvoke((Action)(() =>
					{
						ExtKeepScroll();
						PaintExtWeb();
						PaintExtBrowse();
					}));
				}
			};
			System.Windows.Controls.TextBlock element = Muted(new System.Windows.Controls.TextBlock
			{
				Text = L("Sắp xếp:", "Sort:"),
				FontSize = 12.5,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
			});
			DockPanel.SetDock(box, Dock.Right);
			DockPanel.SetDock(element, Dock.Right);
			dockPanel.Children.Add(box);
			dockPanel.Children.Add(element);
		}
		dockPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = title,
			FontWeight = FontWeights.SemiBold,
			FontSize = 15.0,
			VerticalAlignment = VerticalAlignment.Center
		});
		return dockPanel;
	}

	private Border ExtWebRow(ExtWebItem it, Dictionary<string, ExtWebItem> shownInto)
	{
		bool isEnglish = LanguageManager.IsEnglish;
		if (_extSnap != null)
		{
			shownInto[it.Id] = it;
		}
		ExtBulkItem item = ExtWebBulkItem(it);
		ExtRowSpec extRowSpec = new ExtRowSpec
		{
			Name = it.Name,
			Desc = ExtRowLogic.OneLine(it.Description),
			Stats = ExtWebSearchLogic.Stats(it.Rating, it.Users, isEnglish),
			Icon = ExtWebIcon(it.IconUrl, 40.0),
			HeroUrl = (it.HeroUrl ?? ""),
			IconSource = () => ExtWebIconAsync(it.IconUrl),
			ColorKey = it.Id,
			Unreviewed = !it.Curated,
			Picked = _extWebPicked.ContainsKey(it.Id),
			CanPick = (!_extBusy && _extSnap != null),
			OnPick = (bool on) =>
			{
				if (on)
				{
					_extWebPicked[it.Id] = it;
				}
				else
				{
					_extWebPicked.Remove(it.Id);
				}
				PaintExtFooter();
			},
			Detail = () =>
			{
				OpenExtDetail(() => ExtWebDetail(it));
			}
		};
		if (_extSnap == null)
		{
			extRowSpec.Note = L("Đang kiểm tra Chrome / Edge…", "Checking Chrome / Edge…");
		}
		else if (!_extSnap.Present.Any())
		{
			extRowSpec.Note = L("Máy chưa có Chrome hoặc Edge", "Neither Chrome nor Edge is on this PC");
		}
		if (item != null)
		{
			ExtAddChips(extRowSpec, (BrowserKind b) => ExtRowLogic.Chip(item.StateOf(b), waitingEnable: false));
			List<BrowserKind> todo = (from extBulkOp in ExtBulkLogic.Plan(new ExtBulkItem[1] { item }, install: true, _extTarget, _extSnap.Present)
				select extBulkOp.Browser).Distinct().ToList();
			if (todo.Count > 0)
			{
				string text = NewPcBrowserExt.BrowserNames(todo);
				extRowSpec.Install = (L("Cài", "Install"), L("Cài vào " + text, "Install to " + text), () =>
				{
					ExtWebInstallAsync(it, todo);
				}, it.Curated);
			}
			foreach (var item4 in ExtRemovePlans(item))
			{
				ExtTarget item2 = item4.T;
				List<ExtBulkOp> item3 = item4.Ops;
				List<ExtBulkOp> o = item3;
				extRowSpec.Remove.Add((RemoveLabel(item2), () =>
				{
					ExtRunOne(item, o, it);
				}));
			}
		}
		return ExtListRow(extRowSpec);
	}

	private ExtDetailSpec ExtWebDetail(ExtWebItem it)
	{
		bool en = LanguageManager.IsEnglish;
		ExtDetailSpec extDetailSpec = new ExtDetailSpec
		{
			Header = WithIcon(ExtWebIcon(it.IconUrl, 64.0), ExtDetailTitle(it.Name, "", ExtWebSearchLogic.Stats(it.Rating, it.Users, en))),
			Desc = it.Description,
			Unreviewed = !it.Curated,
			StoreUrl = ExtWebSearchLogic.StoreUrl(it.Id)
		};
		foreach (var item6 in it.Permissions.Select((string p) => ExtWebSearchLogic.Permission(p, en)).Distinct())
		{
			extDetailSpec.Permissions.Add(item6);
		}
		ExtBulkItem item = ExtWebBulkItem(it);
		if (item == null)
		{
			extDetailSpec.Status.Add(L("Đang kiểm tra Chrome / Edge…", "Checking Chrome / Edge…"));
			return extDetailSpec;
		}
		BrowserKind[] browsers = BrowserExtSnapshot.Browsers;
		foreach (BrowserKind b in browsers)
		{
			extDetailSpec.Status.Add(ExtStateText(b, item.StateOf(b)));
		}
		if (item.Ext != null)
		{
			ExtEnableRows(extDetailSpec.Addresses, item.Ext, _extSnap.Present);
		}
		foreach (var item7 in ExtInstallPlans(item))
		{
			ExtTarget item2 = item7.T;
			List<ExtBulkOp> item3 = item7.Ops;
			List<BrowserKind> todo = item3.Select((ExtBulkOp extBulkOp) => extBulkOp.Browser).Distinct().ToList();
			extDetailSpec.Actions.Add((InstallLabel(item2), InstallLabel(item2), () =>
			{
				ExtWebInstallAsync(it, todo);
			}, it.Curated));
		}
		foreach (var item8 in ExtRemovePlans(item))
		{
			ExtTarget item4 = item8.T;
			List<ExtBulkOp> item5 = item8.Ops;
			List<ExtBulkOp> o = item5;
			extDetailSpec.Actions.Add((RemoveLabel(item4), RemoveLabel(item4), () =>
			{
				ExtRunOne(item, o, it);
			}, false));
		}
		if (_extSnap.Exe.TryGetValue(BrowserKind.Edge, out var edgeExe) && !_extSnap.InProfile(BrowserKind.Edge, it.Id))
		{
			extDetailSpec.Actions.Add((L("Mở trên cửa hàng trong Edge", "Open the store page in Edge"), L("Mở trang tiện ích trên Chrome Web Store bằng Edge để bạn bấm Tải.", "Opens the extension's Chrome Web Store page in Edge so you can click Get."), () =>
			{
				string text = ExtEnableLinkLogic.EdgeStoreArgs(it.Id);
				bool flag = text.Length > 0 && ShellLaunch.RunAsUser(edgeExe, text);
				ExtSay(flag ? L("Đã mở trang " + it.Name + " trên Chrome Web Store bằng Edge — bấm Tải (Get) rồi Thêm tiện ích.", "Opened " + it.Name + " on the Chrome Web Store in Edge — click Get, then Add extension.") : L("Không mở được Edge. Mở Edge rồi vào Chrome Web Store để cài tiện ích.", "Could not open Edge. Open Edge, then go to the Chrome Web Store to install the extension."), !flag);
			}, false));
		}
		return extDetailSpec;
	}

	private async Task ExtWebInstallAsync(ExtWebItem it, List<BrowserKind> targets)
	{
		if (_extBusy || _extSnap == null)
		{
			return;
		}
		BrowserExtension e = ExtWebSearchLogic.ToExtension(it);
		if (e == null)
		{
			return;
		}
		targets = (targets ?? new List<BrowserKind>()).Where((BrowserKind b) => _extSnap.Exe.ContainsKey(b)).ToList();
		if (targets.Count == 0)
		{
			ExtSay(L("Máy chưa có trình duyệt đã chọn — cài Chrome hoặc Edge trước.", "The chosen browser is not on this PC — install Chrome or Edge first."), warn: true);
			return;
		}
		if (!ElevationService.IsElevated)
		{
			ExtSay(L("Cần chạy CA05 bằng quyền quản trị để cài tiện ích.", "CA05 must run as administrator to install extensions."), warn: true);
			return;
		}
		string names = NewPcBrowserExt.BrowserNames(targets);
		if (!it.Curated)
		{
			switch (AppDialog.Choice(this, ExtWebSearchLogic.ConfirmMessage(it, LanguageManager.IsEnglish, names), L("Cài tiện ích chưa qua CA05 duyệt", "Install an extension not reviewed by CA05"), L("Cài vào " + names, "Install to " + names), L("Xem trên cửa hàng", "View in store"), L("Huỷ", "Cancel"), MessageBoxImage.Exclamation))
			{
			case System.Windows.MessageBoxResult.No:
			{
				string text = ExtWebSearchLogic.StoreUrl(it.Id);
				if (text.Length > 0)
				{
					try
					{
						SoftwareCenterService.OpenUrl(text);
						return;
					}
					catch (Exception ex)
					{
						Diag.Silent("InstallHub.extWebStore", ex);
						return;
					}
				}
				return;
			}
			default:
				return;
			case System.Windows.MessageBoxResult.Yes:
				break;
			}
		}
		bool is64 = _extSnap.Is64;
		_extBusy = true;
		_extBusyText = L("Đang cài " + it.Name + "…", "Installing " + it.Name + "…");
		PaintExtList();
		bool ok = await Task.Run(() =>
		{
			try
			{
				BrowserExtLogic.Apply(new Win32ExtRegistry(), BrowserExtLogic.InstallWrites(e, targets, is64));
				return true;
			}
			catch (Exception ex2)
			{
				Diag.Log("InstallHub", "Warn", "browserext web install " + it.Id, ex2);
				return false;
			}
		});
		_extBusy = false;
		ExtSay(ok ? L($"Đã cài {it.Name} cho {names}. Lần mở {names} tới, trình duyệt sẽ hỏi bật tiện ích — bấm Bật tiện ích.", $"Installed {it.Name} for {names}. Next time you open {names}, the browser will ask to enable it — click Enable extension.") : L("Không ghi được khoá cài cho " + it.Name + " (chi tiết trong nhật ký chẩn đoán).", "Could not write the install key for " + it.Name + " (details in the diagnostic log)."), !ok);
		await ExtRescanAsync();
		if (ok)
		{
			ExtEnableSet(ExtEnablePanel.Accumulate(_extEnableHost.Content as ExtEnablePanel, new ExtEnablePanel.Item[1]
			{
				new ExtEnablePanel.Item(e, targets)
			}, _extSnap));
		}
	}

	private static Border ExtWebIcon(string url, double size)
	{
		Border border = ExtIcon(null, size);
		if (!ExtWebSearchLogic.IsStoreIcon(url))
		{
			return border;
		}
		System.Windows.Controls.Image im = (System.Windows.Controls.Image)border.Child;
		if (_extWebIcons.TryGetValue(url, out var value))
		{
			if (value != null)
			{
				im.Source = value;
			}
			return border;
		}
		Load();
		return border;
		async Task Load()
		{
			ImageSource imageSource = await ExtWebIconAsync(url);
			if (imageSource != null)
			{
				im.Source = imageSource;
			}
		}
	}

	private static Task<ImageSource> ExtWebIconAsync(string url)
	{
		return ExtWebImageAsync(url, 262144L, 48, _extWebIcons, 512);
	}

	private static async Task<ImageSource> ExtWebImageAsync(string url, long maxBytes, int decodeWidth, ConcurrentDictionary<string, ImageSource> cache, int cap)
	{
		if (!ExtWebSearchLogic.IsStoreIcon(url))
		{
			return null;
		}
		if (cache.TryGetValue(url, out var value))
		{
			return value;
		}
		Task<ImageSource> orAdd = _extWebImgInflight.GetOrAdd(decodeWidth + "|" + url, (string _) => Fetch());
		try
		{
			return await orAdd;
		}
		finally
		{
			_extWebImgInflight.TryRemove(decodeWidth + "|" + url, out var _);
		}
		async Task<ImageSource> Fetch()
		{
			ImageSource img = null;
			try
			{
				using HttpResponseMessage resp = await ExtWebHttp.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
				if (resp.IsSuccessStatusCode && resp.Content.Headers.ContentLength.GetValueOrDefault() <= maxBytes)
				{
					using Stream s = await resp.Content.ReadAsStreamAsync();
					MemoryStream ms = new MemoryStream();
					byte[] buf = new byte[16384];
					long total = 0L;
					int num;
					while ((num = await s.ReadAsync(buf)) > 0)
					{
						total += num;
						if (total > maxBytes)
						{
							ms = null;
							break;
						}
						ms.Write(buf, 0, num);
					}
					if (ms != null)
					{
						ms.Position = 0L;
						img = await Task.Run((Func<ImageSource>)(() =>
						{
							BitmapImage bitmapImage = new BitmapImage();
							bitmapImage.BeginInit();
							bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
							bitmapImage.DecodePixelWidth = decodeWidth;
							bitmapImage.StreamSource = ms;
							bitmapImage.EndInit();
							bitmapImage.Freeze();
							return bitmapImage;
						}));
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("InstallHub.extWebImg", ex);
			}
			if (cache.Count < cap)
			{
				cache[url] = img;
			}
			return img;
		}
	}

	private void QueueCardSize()
	{
		if (_cardSizeTimer == null)
		{
			_cardSizeTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(150L)
			};
			_cardSizeTimer.Tick += (object? _, EventArgs __) =>
			{
				_cardSizeTimer.Stop();
				ApplyCardSize();
			};
		}
		_cardSizeTimer.Stop();
		_cardSizeTimer.Start();
	}

	private void ApplyCardSize()
	{
		ScrollViewer scrollViewer;
		if (IsBrowserExt)
		{
			scrollViewer = _extScroll;
		}
		else
		{
			scrollViewer = ((!IsOffice && !IsNewPc && !IsHistory && !IsUninstall) ? _grid?.Scroll : null);
		}
		if (scrollViewer == null || !scrollViewer.IsVisible)
		{
			return;
		}
		CardGridLogic.CardSize cardSize = CardGridLogic.SizeFor(scrollViewer.ActualHeight, _cardSize);
		if (cardSize == _cardSize)
		{
			return;
		}
		_cardSize = cardSize;
		PaintHeaderDensity();
		if (!GridView)
		{
			return;
		}
		foreach (AppItem item in AllItems())
		{
			item.Card = null;
			item.IconLoaded = false;
		}
		if (IsBrowserExt)
		{
			PaintExtList();
			return;
		}
		FitGridMode();
		Render();
	}

	private FrameworkElement ViewToggle()
	{
		System.Windows.Controls.Button button = Seg(L("▦ Lưới", "▦ Grid"), L("Xem dạng lưới thẻ (ảnh lớn)", "Show as a card grid (large images)"), grid: true);
		System.Windows.Controls.Button button2 = Seg(L("☰ Danh sách", "☰ List"), L("Xem dạng danh sách gọn", "Show as a compact list"), grid: false);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			Children = 
			{
				(UIElement)button,
				(UIElement)button2
			}
		};
		AutomationProperties.SetName(stackPanel, L("Kiểu hiển thị", "View"));
		_viewToggles.Add((button, button2));
		PaintViewToggles();
		return stackPanel;
		System.Windows.Controls.Button Seg(string text, string tip, bool grid)
		{
			System.Windows.Controls.Button button3 = new System.Windows.Controls.Button
			{
				Content = text,
				Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
				FontSize = 12.5,
				MinWidth = 0.0,
				MinHeight = 0.0,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness((!grid) ? 4 : 0, 0.0, 0.0, 0.0),
				ToolTip = tip
			};
			AutomationProperties.SetName(button3, tip);
			button3.Click += (object _, RoutedEventArgs __) =>
			{
				SetGridView(grid);
			};
			return button3;
		}
	}

	private void SetViewToggleShort(FrameworkElement row, bool shortLabels)
	{
		foreach (var (button, button2) in _viewToggles)
		{
			if (button.Parent == row)
			{
				button.Content = (shortLabels ? "▦" : L("▦ Lưới", "▦ Grid"));
				button2.Content = (shortLabels ? "☰" : L("☰ Danh sách", "☰ List"));
			}
		}
	}

	private static double ExtTargetBoxMin(ComboBox box)
	{
		double num = 0.0;
		double pixelsPerDip = VisualTreeHelper.GetDpi(box).PixelsPerDip;
		string[] array = new string[3]
		{
			"Chrome",
			"Edge",
			L("Cả hai", "Both")
		};
		for (int i = 0; i < array.Length; i++)
		{
			FormattedText formattedText = new FormattedText(array[i], CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(box.FontFamily, box.FontStyle, box.FontWeight, box.FontStretch), Math.Max(12.0, box.FontSize), Brushes.Black, pixelsPerDip);
			num = Math.Max(num, formattedText.WidthIncludingTrailingWhitespace);
		}
		return Math.Ceiling(num + 44.0);
	}

	private void FitExtBar(FrameworkElement right, FrameworkElement viewToggle)
	{
		if (_extBar == null || _extBar.ActualWidth <= 0.0)
		{
			return;
		}
		double actualWidth = _extBar.ActualWidth;
		double num = _extGroupBox.ActualWidth + _extGroupBox.Margin.Left + _extGroupBox.Margin.Right + 170.0;
		bool flag = false;
		bool flag2 = false;
		if (num + Need(shortLabels: false) > actualWidth)
		{
			flag2 = true;
			if (num + Need(shortLabels: true) > actualWidth)
			{
				flag = true;
				flag2 = Need(shortLabels: false) > actualWidth;
				SetViewToggleShort(viewToggle, flag2);
			}
		}
		Grid.SetRow(right, flag ? 1 : 0);
		Grid.SetColumn(right, (!flag) ? 3 : 0);
		Grid.SetColumnSpan(right, (!flag) ? 1 : 4);
		right.Margin = (flag ? new Thickness(0.0, 6.0, 0.0, 0.0) : new Thickness(10.0, 0.0, 0.0, 0.0));
		double Need(bool shortLabels)
		{
			SetViewToggleShort(viewToggle, shortLabels);
			right.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
			return right.DesiredSize.Width;
		}
	}

	private void PaintViewToggles()
	{
		bool gridView = GridView;
		foreach (var (button, button2) in _viewToggles)
		{
			button.SetResourceReference(FrameworkElement.StyleProperty, gridView ? "HubBtnMain" : "HubBtnSoft");
			button2.SetResourceReference(FrameworkElement.StyleProperty, gridView ? "HubBtnSoft" : "HubBtnMain");
		}
	}

	private void SetGridView(bool grid)
	{
		bool flag = GridView != grid;
		_gridViewPref = grid;
		PaintViewToggles();
		if (!flag)
		{
			return;
		}
		HubPrefs?.Set("hub.view", CardGridLogic.PrefOf(grid));
		foreach (AppItem item in AllItems())
		{
			item.Card = null;
			item.IconLoaded = false;
		}
		if (_extListCard != null && _extList != null)
		{
			StyleExtRowsGroup(_extListCard, _extList);
		}
		if (IsBrowserExt)
		{
			PaintExtList();
		}
		else if (!IsOffice && !IsNewPc && !IsHistory && !IsUninstall)
		{
			Render();
		}
	}

	private void FitGridMode()
	{
		bool gridView = GridView;
		double num = _grid.Scroll.ActualWidth - SystemParameters.VerticalScrollBarWidth - _grid.Panel.Margin.Left - _grid.Panel.Margin.Right - 1.0;
		ref double minCell = ref _grid.MinCell;
		double num2;
		if (gridView)
		{
			num2 = CardGridLogic.CellFor(num, 10.0);
		}
		else
		{
			num2 = (_compact ? 220.0 : 380.0);
		}
		minCell = num2;
		if (!_gridResizeHooked)
		{
			_gridResizeHooked = true;
			_grid.Scroll.SizeChanged += (object _, SizeChangedEventArgs e) =>
			{
				if (e.HeightChanged)
				{
					QueueCardSize();
				}
				if (GridView)
				{
					double minCell2 = _grid.MinCell;
					FitGridMode();
					if (_grid.MinCell != minCell2)
					{
						_grid.FitCards();
					}
				}
			};
			_grid.Scroll.IsVisibleChanged += (object _, DependencyPropertyChangedEventArgs __) =>
			{
				QueueCardSize();
			};
		}
		if (!gridView)
		{
			_grid.Chunk = 48;
			return;
		}
		var (cols, cardWidth) = WizardLogic.Columns(Math.Max(1.0, num), _grid.MinCell, 10.0);
		_grid.Chunk = CardGridLogic.Chunk(_grid.Scroll.ActualHeight, CardGridLogic.CardHeight(DenseCards ? CardGridLogic.CardSize.Dense : CardGridLogic.CardSize.Large, cardWidth, _compact), cols);
	}

	private static (byte R, byte G, byte B)? IconTint(ImageSource img)
	{
		if (!(img is BitmapSource bitmapSource))
		{
			return null;
		}
		if (_tintOf.TryGetValue(img, out StrongBox<(byte, byte, byte)?> value))
		{
			return value.Value;
		}
		(byte, byte, byte)? tuple = null;
		try
		{
			BitmapSource source = bitmapSource;
			if (bitmapSource.PixelWidth > 32 || bitmapSource.PixelHeight > 32)
			{
				source = new TransformedBitmap(bitmapSource, new ScaleTransform(32.0 / (double)Math.Max(1, bitmapSource.PixelWidth), 32.0 / (double)Math.Max(1, bitmapSource.PixelHeight)));
			}
			FormatConvertedBitmap formatConvertedBitmap = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0.0);
			int pixelWidth = formatConvertedBitmap.PixelWidth;
			int pixelHeight = formatConvertedBitmap.PixelHeight;
			if (pixelWidth > 0 && pixelHeight > 0 && pixelWidth * pixelHeight <= 4096)
			{
				byte[] array = new byte[pixelWidth * pixelHeight * 4];
				formatConvertedBitmap.CopyPixels(array, pixelWidth * 4, 0);
				tuple = CardGridLogic.Dominant(array);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.iconTint", ex);
		}
		try
		{
			_tintOf.AddOrUpdate(img, new StrongBox<(byte, byte, byte)?>(tuple));
		}
		catch (Exception)
		{
		}
		return tuple;
	}

	private static void TintHero(Border hero, ImageSource icon, string key)
	{
		(byte, byte, byte) tuple = IconTint(icon) ?? CardGridLogic.KeyColor(key);
		(byte R, byte G, byte B) tuple2 = CardGridLogic.HeroTint(tuple.Item1, tuple.Item2, tuple.Item3, ThemeManager.IsDark);
		byte item = tuple2.R;
		byte item2 = tuple2.G;
		byte item3 = tuple2.B;
		SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromRgb(item, item2, item3));
		solidColorBrush.Freeze();
		hero.Background = solidColorBrush;
	}

	private static void PaintHero(Border hero, System.Windows.Controls.Image big, ImageSource img, string key)
	{
		big.Source = img ?? DefaultAppIcon;
		TintHero(hero, img, key);
	}

	private static string HeroKey(AppItem a)
	{
		return a.Category + "|" + (a.Id ?? a.Name ?? "");
	}

	private static AspectBox HeroBox(Border hero, bool compact)
	{
		return new AspectBox
		{
			Child = hero,
			Ratio = (compact ? 0.25 : 0.3125)
		};
	}

	private static Border DenseTileOf(Border hero)
	{
		double width = (hero.Height = 52.0);
		hero.Width = width;
		hero.CornerRadius = new CornerRadius(12.0);
		hero.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
		hero.VerticalAlignment = VerticalAlignment.Center;
		return hero;
	}

	private static DropShadowEffect MakeLift()
	{
		DropShadowEffect dropShadowEffect = new DropShadowEffect();
		dropShadowEffect.BlurRadius = 16.0;
		dropShadowEffect.ShadowDepth = 3.0;
		dropShadowEffect.Direction = 270.0;
		dropShadowEffect.Opacity = 0.22;
		dropShadowEffect.Color = Colors.Black;
		dropShadowEffect.Freeze();
		return dropShadowEffect;
	}

	private static void AddLift(FrameworkElement card)
	{
		card.MouseEnter += (object _, MouseEventArgs __) =>
		{
			card.Effect = LiftShadow;
			card.RenderTransform = new TranslateTransform(0.0, -2.0);
		};
		card.MouseLeave += (object _, MouseEventArgs __) =>
		{
			card.Effect = null;
			card.RenderTransform = null;
		};
	}

	private Border BuildGridCard(AppItem a)
	{
		bool compact = _compact;
		bool denseCards = DenseCards;
		double num = (denseCards ? 32 : (compact ? 36 : 48));
		System.Windows.Controls.Image image = (a.HeroImg = new System.Windows.Controls.Image
		{
			Width = num,
			Height = num,
			Stretch = Stretch.Uniform,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		});
		RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
		Border hero = (a.Hero = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Child = image
		});
		PaintHero(hero, image, a.Icon ?? DefaultAppIcon, HeroKey(a));
		Border border = (a.Avatar = new Border
		{
			Width = 40.0,
			Height = 40.0,
			CornerRadius = new CornerRadius(10.0),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		});
		PutIcon(border, a.Icon ?? DefaultAppIcon, 0.72);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = a.Name,
			FontSize = 14.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.NoWrap,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		string text = a.Catalog?.ApprovedVersion ?? "";
		string text2;
		if (a.Publisher.Length > 0 && text.Length > 0)
		{
			text2 = L(a.Publisher + " · Phiên bản " + V(text), a.Publisher + " · Version " + V(text));
		}
		else if (text.Length > 0)
		{
			text2 = L("Phiên bản " + V(text), "Version " + V(text));
		}
		else
		{
			text2 = ((a.Publisher.Length > 0) ? a.Publisher : a.Category);
		}
		a.Sub = new System.Windows.Controls.TextBlock
		{
			Text = text2,
			FontSize = 12.0,
			TextWrapping = TextWrapping.NoWrap,
			TextTrimming = TextTrimming.CharacterEllipsis,
			Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
		};
		a.Sub.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubSubTextBrush");
		stackPanel.Children.Add(a.Sub);
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(denseCards ? 26 : 0, (!denseCards) ? 8 : 0, 0.0, 0.0)
		};
		Border element = (denseCards ? DenseTileOf(hero) : border);
		DockPanel.SetDock(element, Dock.Left);
		dockPanel.Children.Add(element);
		dockPanel.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel();
		if (!denseCards)
		{
			stackPanel2.Children.Add(HeroBox(hero, compact));
		}
		stackPanel2.Children.Add(dockPanel);
		if (!compact)
		{
			string text3 = Description(a);
			if (text3 != null && text3.Length > 0)
			{
				System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
				{
					Text = text3,
					FontSize = 12.5,
					TextWrapping = TextWrapping.Wrap,
					TextTrimming = TextTrimming.CharacterEllipsis,
					MaxHeight = 35.0,
					Margin = new Thickness(0.0, denseCards ? 5 : 6, 0.0, 0.0),
					ToolTip = text3
				};
				textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextBrush");
				stackPanel2.Children.Add(textBlock);
			}
		}
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, denseCards ? 4 : 6, 0.0, 0.0)
		};
		a.Status = new System.Windows.Controls.TextBlock
		{
			TextTrimming = TextTrimming.CharacterEllipsis,
			TextAlignment = TextAlignment.Left
		};
		a.Chip = PillBox(a.Status);
		a.Chip.HorizontalAlignment = HorizontalAlignment.Left;
		a.Chip.Margin = new Thickness(0.0, 0.0, 6.0, 4.0);
		a.Chip.Padding = new Thickness(8.0, 2.0, 8.0, 3.0);
		wrapPanel.Children.Add(a.Chip);
		a.AiTag = AiLook.SuggestionTag();
		a.AiTag.Margin = new Thickness(0.0, 0.0, 6.0, 4.0);
		a.AiTag.Visibility = ((!_aiOnly.Contains(a)) ? Visibility.Collapsed : Visibility.Visible);
		wrapPanel.Children.Add(a.AiTag);
		wrapPanel.Children.Add(PolicyTag(a));
		if (a.NeedsClick)
		{
			wrapPanel.Children.Add(NeedsClickTag());
		}
		if (a.HwMismatch)
		{
			wrapPanel.Children.Add(HwVendorTag(a));
		}
		stackPanel2.Children.Add(wrapPanel);
		a.Bar = new ProgressBar
		{
			Height = 4.0,
			Maximum = 100.0,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed
		};
		a.Bar.SetResourceReference(Control.ForegroundProperty, "HubAccentBrush");
		stackPanel2.Children.Add(a.Bar);
		a.CardAct = new System.Windows.Controls.Button
		{
			FontSize = 12.5,
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			Margin = new Thickness(0.0, 5.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			Visibility = Visibility.Collapsed
		};
		a.CardAct.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		a.CardAct.Click += (object _, RoutedEventArgs e) =>
		{
			e.Handled = true;
			CardAction(a);
		};
		stackPanel2.Children.Add(a.CardAct);
		DockPanel dockPanel2 = new DockPanel();
		if (!denseCards)
		{
			FrameworkElement frameworkElement = CardFoot(a);
			frameworkElement.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
			DockPanel.SetDock(frameworkElement, Dock.Bottom);
			dockPanel2.Children.Add(frameworkElement);
		}
		dockPanel2.Children.Add(stackPanel2);
		Grid grid = new Grid();
		grid.Children.Add(dockPanel2);
		PickCard pickCard = new PickCard
		{
			Width = 212.0,
			Child = grid,
			ToolTip = a.Name + "\n" + a.Id
		};
		Thickness pad = (pickCard.Padding = (denseCards ? new Thickness(8.0, 8.0, 8.0, 8.0) : new Thickness(10.0, 10.0, 10.0, 12.0)));
		pickCard.Pad = pad;
		Border border2 = pickCard.MakeTick();
		border2.HorizontalAlignment = HorizontalAlignment.Left;
		double width = (border2.Height = 22.0);
		border2.Width = width;
		border2.Margin = (denseCards ? new Thickness(0.0, 15.0, 0.0, 0.0) : new Thickness(8.0, 8.0, 0.0, 0.0));
		border2.ToolTip = L("Chọn / bỏ chọn", "Select / clear");
		a.Tick = border2.Child;
		grid.Children.Add(border2);
		AddLift(pickCard);
		return WireCard(a, pickCard);
	}

	private static void PaintGridTick(PickCard card, bool sel, bool queued, bool selectable)
	{
		Border tickBox = card.TickBox;
		if (tickBox != null)
		{
			UIElement child = tickBox.Child;
			if (child != null)
			{
				child.Visibility = ((!sel) ? Visibility.Hidden : Visibility.Visible);
			}
			if (!sel || queued)
			{
				tickBox.Visibility = ((!selectable || queued) ? Visibility.Hidden : Visibility.Visible);
				tickBox.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
				tickBox.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
			}
		}
	}

	private static async Task<ImageSource> ExtIconSourceAsync(string iconUrl, string localPath)
	{
		try
		{
			if (!string.IsNullOrEmpty(iconUrl))
			{
				return await AppIconFetcher.FromCatalogAsync(iconUrl, 1L);
			}
			if (!string.IsNullOrEmpty(localPath))
			{
				return await Task.Run(() => LoadLocalExtIcon(localPath));
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.extHeroIcon", ex);
		}
		return null;
	}

	private Border ExtGridCard(ExtRowSpec s)
	{
		bool compact = _compact;
		bool denseCards = DenseCards;
		string key = ((s.ColorKey.Length > 0) ? s.ColorKey : s.Name);
		double num = (denseCards ? 32 : (compact ? 36 : 48));
		System.Windows.Controls.Image big = new System.Windows.Controls.Image
		{
			Source = DefaultExtIcon,
			Width = num,
			Height = num,
			Stretch = Stretch.Uniform,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		RenderOptions.SetBitmapScalingMode(big, BitmapScalingMode.HighQuality);
		Border hero = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Child = big
		};
		TintHero(hero, null, key);
		FillHero();
		Border border = null;
		bool? picked = s.Picked;
		if (picked.HasValue)
		{
			bool valueOrDefault = picked == true;
			CheckBox cb = new CheckBox
			{
				IsChecked = valueOrDefault,
				IsEnabled = s.CanPick,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0)
			};
			AutomationProperties.SetName(cb, L("Chọn " + s.Name, "Select " + s.Name));
			cb.Click += (object _, RoutedEventArgs __) =>
			{
				s.OnPick?.Invoke(cb.IsChecked == true);
			};
			border = new Border
			{
				Child = cb,
				CornerRadius = new CornerRadius(6.0),
				Padding = new Thickness(5.0, 4.0, 1.0, 4.0),
				Margin = (denseCards ? new Thickness(0.0, 0.0, 4.0, 0.0) : new Thickness(8.0, 8.0, 0.0, 0.0)),
				HorizontalAlignment = HorizontalAlignment.Left,
				VerticalAlignment = (denseCards ? VerticalAlignment.Center : VerticalAlignment.Top)
			};
			border.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		}
		Grid grid = null;
		if (!denseCards)
		{
			grid = new Grid();
			grid.Children.Add(HeroBox(hero, compact));
			if (border != null)
			{
				grid.Children.Add(border);
			}
		}
		FrameworkElement frameworkElement;
		if (denseCards)
		{
			frameworkElement = DenseTileOf(hero);
		}
		else
		{
			frameworkElement = s.Icon ?? ExtIcon(null, 40.0);
			frameworkElement.VerticalAlignment = VerticalAlignment.Center;
			frameworkElement.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
		}
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = s.Name,
			FontSize = 14.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.NoWrap,
			TextTrimming = TextTrimming.CharacterEllipsis,
			ToolTip = s.Name
		});
		bool flag = denseCards && s.Note.Length > 0;
		string text;
		if (flag)
		{
			text = s.Note;
		}
		else
		{
			text = ((s.Stats.Length > 0) ? s.Stats : s.Publisher);
		}
		if (text.Length > 0)
		{
			stackPanel.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = text,
				FontSize = 12.0,
				TextWrapping = TextWrapping.NoWrap,
				TextTrimming = TextTrimming.CharacterEllipsis,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0),
				ToolTip = (flag ? (s.Note + ((s.Publisher.Length > 0) ? ("\n" + s.Publisher) : "")) : ((s.Stats.Length > 0 && s.Publisher.Length > 0) ? s.Publisher : null))
			}));
		}
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, (!denseCards) ? 10 : 0, 0.0, 0.0)
		};
		if (denseCards && border != null)
		{
			DockPanel.SetDock(border, Dock.Left);
			dockPanel.Children.Add(border);
		}
		DockPanel.SetDock(frameworkElement, Dock.Left);
		dockPanel.Children.Add(frameworkElement);
		dockPanel.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel();
		if (grid != null)
		{
			stackPanel2.Children.Add(grid);
		}
		stackPanel2.Children.Add(dockPanel);
		if (s.Desc.Length > 0 && !compact && !denseCards)
		{
			stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = s.Desc,
				FontSize = 12.5,
				TextWrapping = TextWrapping.Wrap,
				TextTrimming = TextTrimming.CharacterEllipsis,
				MaxHeight = 35.0,
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
				ToolTip = s.Desc
			});
		}
		else if ((s.Desc.Length > 0) & denseCards)
		{
			dockPanel.ToolTip = s.Desc;
		}
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, denseCards ? 4 : 6, 0.0, 0.0)
		};
		foreach (var chip in s.Chips)
		{
			BrowserKind item = chip.B;
			ExtChipKind item2 = chip.K;
			Border border2 = ExtStateChip(item, item2);
			border2.Margin = new Thickness(0.0, 0.0, 5.0, 4.0);
			wrapPanel.Children.Add(border2);
		}
		if (s.Zip)
		{
			Border border3 = ExtChip("ZIP", "Surface2Brush", "TextMutedBrush", L("Bản cá nhân: CA05 giải nén, bạn tự tải vào trình duyệt.", "Personal build: CA05 unpacks it, you load it in the browser."));
			border3.Margin = new Thickness(0.0, 0.0, 5.0, 4.0);
			wrapPanel.Children.Add(border3);
		}
		if (s.Unreviewed)
		{
			Border border4 = ExtChip(L("Chưa qua CA05 duyệt", "Not reviewed by CA05"), "WarnBgBrush", "WarnBrush");
			border4.Margin = new Thickness(0.0, 0.0, 5.0, 4.0);
			wrapPanel.Children.Add(border4);
		}
		if (wrapPanel.Children.Count > 0)
		{
			stackPanel2.Children.Add(wrapPanel);
		}
		if (s.Note.Length > 0 && !flag)
		{
			stackPanel2.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = s.Note,
				FontSize = 12.0,
				TextWrapping = (denseCards ? TextWrapping.NoWrap : TextWrapping.Wrap),
				TextTrimming = TextTrimming.CharacterEllipsis,
				MaxHeight = (denseCards ? 17 : 34),
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0),
				ToolTip = s.Note
			}));
		}
		WrapPanel wrapPanel2 = new WrapPanel
		{
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		(string, string, Action, bool)? install = s.Install;
		if (install.HasValue)
		{
			(string, string, Action, bool) valueOrDefault2 = install.GetValueOrDefault();
			System.Windows.Controls.Button button = ExtSmallButton(valueOrDefault2.Item1, valueOrDefault2.Item4 ? "HubBtnMain" : "HubBtnSoft", L(valueOrDefault2.Item2 + ": " + s.Name, valueOrDefault2.Item2 + ": " + s.Name), valueOrDefault2.Item2);
			button.IsEnabled = !_extBusy;
			Action run = valueOrDefault2.Item3;
			button.Click += (object _, RoutedEventArgs __) =>
			{
				run();
			};
			wrapPanel2.Children.Add(button);
		}
		if (s.Remove.Count > 0)
		{
			wrapPanel2.Children.Add(ExtRemoveButton(s.Remove, s.Name));
		}
		if (s.Detail != null)
		{
			System.Windows.Controls.Button button2 = ExtSmallButton(L("Chi tiết", "Details"), "HubBtnSoft", L("Chi tiết " + s.Name, "Details of " + s.Name), L("Xem chi tiết, quyền, địa chỉ trang tiện ích", "View details, permissions and the extensions page address"));
			Action d = s.Detail;
			button2.Click += (object _, RoutedEventArgs __) =>
			{
				d();
			};
			wrapPanel2.Children.Add(button2);
		}
		DockPanel dockPanel2 = new DockPanel();
		if (denseCards)
		{
			wrapPanel2.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
			wrapPanel2.VerticalAlignment = VerticalAlignment.Bottom;
			if (wrapPanel2.Children.Count > 0)
			{
				DockPanel.SetDock(wrapPanel2, Dock.Bottom);
				dockPanel2.Children.Add(wrapPanel2);
			}
		}
		else if (wrapPanel2.Children.Count > 0)
		{
			DockPanel.SetDock(wrapPanel2, Dock.Bottom);
			dockPanel2.Children.Add(wrapPanel2);
		}
		dockPanel2.Children.Add(stackPanel2);
		Border card = new Border
		{
			Child = dockPanel2,
			CornerRadius = new CornerRadius(14.0),
			BorderThickness = new Thickness(1.0),
			Padding = (denseCards ? new Thickness(8.0) : new Thickness(10.0, 10.0, 10.0, 10.0))
		};
		card.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		card.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		AutomationProperties.SetName(card, s.Name);
		if (s.Detail != null)
		{
			card.Cursor = Cursors.Hand;
			Action d2 = s.Detail;
			card.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
			{
				if (!InsideButton(e.OriginalSource))
				{
					d2();
				}
			};
		}
		card.MouseEnter += (object _, MouseEventArgs __) =>
		{
			card.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
		};
		card.MouseLeave += (object _, MouseEventArgs __) =>
		{
			card.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		};
		AddLift(card);
		return card;
		async Task FillHero()
		{
			if (ExtWebSearchLogic.IsStoreIcon(s.HeroUrl))
			{
				ImageSource imageSource = await ExtWebImageAsync(s.HeroUrl, 3145728L, 480, _extWebHeroes, 256);
				if (imageSource != null)
				{
					ImageBrush imageBrush = new ImageBrush(imageSource)
					{
						Stretch = Stretch.UniformToFill,
						AlignmentY = AlignmentY.Top
					};
					imageBrush.Freeze();
					hero.Background = imageBrush;
					hero.Child = null;
					return;
				}
			}
			if (s.IconSource != null)
			{
				ImageSource ic = null;
				try
				{
					ic = await s.IconSource();
				}
				catch (Exception ex)
				{
					Diag.Silent("InstallHub.extHero", ex);
				}
				if (ic != null)
				{
					big.Source = ic;
					TintHero(hero, ic, key);
				}
			}
		}
	}

	private void ApplyHealth()
	{
		HashSet<CatalogApp> hashSet = LinkHealthService.HiddenApps((from a in _apps
			where a.Catalog != null
			select a.Catalog).ToList());
		int num = 0;
		foreach (AppItem item in _apps.Where((AppItem a) => a.Catalog != null))
		{
			bool flag = hashSet.Contains(item.Catalog);
			if (flag == item.Paused)
			{
				continue;
			}
			bool flag2 = flag;
			if (flag2)
			{
				bool flag3 = item.Selected;
				if (!flag3)
				{
					ItemState state = item.State;
					bool flag4 = ((state == ItemState.Idle || (uint)(state - 3) <= 1u) ? true : false);
					flag3 = !flag4;
				}
				flag2 = flag3;
			}
			if (!flag2)
			{
				item.Paused = flag;
				if (flag)
				{
					item.Available = "";
				}
				num++;
			}
		}
		if (num != 0)
		{
			_updates = _apps.Where((AppItem a) => a.HasUpdate).ToList();
			BuildNav();
			Render();
		}
	}

	private static (string Vi, string En) HiddenText(string reason)
	{
		string text = ((reason.Length > 0) ? reason : "?");
		return (Vi: "Tạm ẩn: nguồn tải đã duyệt hiện không phục vụ đúng bộ cài (" + text + "). Chưa cài gói này; các gói khác vẫn cài bình thường.", En: "Temporarily hidden: the approved download source no longer serves the expected installer (" + text + "). This package was not installed; other packages continue normally.");
	}

	private bool SkipIfHiddenAtStart(AppItem a)
	{
		if (a.Remove || a.Catalog == null || !LinkHealthService.IsHidden(a.Catalog, out var reason))
		{
			return false;
		}
		(string Vi, string En) t = HiddenText(reason);
		a.State = ItemState.Failed;
		a.ResultOk = false;
		a.SetResult(() => L(t.Vi, t.En));
		_queueDone++;
		JobFinish(a);
		PaintCard(a);
		UpdateOverall();
		return true;
	}

	private NewPcResult? NewPcHiddenResult(AppItem a)
	{
		if (a?.Catalog == null || !LinkHealthService.IsHidden(a.Catalog, out var reason))
		{
			return null;
		}
		(string, string) tuple = HiddenText(reason);
		return new NewPcResult(NewPcState.Unsupported, tuple.Item1, tuple.Item2);
	}

	private FrameworkElement BuildHistoryPage()
	{
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(22.0, 12.0, 16.0, 12.0)
		};
		_histStatus.FontSize = 12.5;
		_histStatus.TextWrapping = TextWrapping.Wrap;
		_histStatus.Margin = new Thickness(2.0, 0.0, 2.0, 4.0);
		Muted(_histStatus);
		DockPanel.SetDock(_histStatus, Dock.Top);
		dockPanel.Children.Add(_histStatus);
		dockPanel.Children.Add(new ScrollViewer
		{
			Content = _histList,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		});
		Grid grid = HubPageLook.TwoColumns(dockPanel, HubPageLook.Side(new StackPanel
		{
			Children = 
			{
				(UIElement)HubPageLook.SideTitle(L("30 ngày qua", "Last 30 days")),
				(UIElement)_histStats,
				(UIElement)Muted(new System.Windows.Controls.TextBlock
				{
					Text = L("Kết quả", "Result"),
					FontSize = 12.5,
					FontWeight = FontWeights.SemiBold,
					Margin = new Thickness(0.0, 16.0, 0.0, 0.0)
				}),
				(UIElement)_histChips,
				(UIElement)Muted(new System.Windows.Controls.TextBlock
				{
					Text = L("Thời gian", "Time"),
					FontSize = 12.5,
					FontWeight = FontWeights.SemiBold,
					Margin = new Thickness(0.0, 8.0, 0.0, 6.0)
				}),
				(UIElement)_histRangeChips,
				(UIElement)HubPageLook.InfoBox(L("Mã lỗi kỹ thuật ở đâu?", "Where is the technical error code?"), L("Bấm Chi tiết ở từng dòng để xem mã lỗi gốc, nguồn tải và tệp cài còn trong bộ nhớ đệm — danh sách chỉ nói bằng lời dễ hiểu.", "Press Details on any row to see the original error code, the download source and the cached installer — the list itself stays in plain words."), new Thickness(0.0, 14.0, 0.0, 0.0))
			}
		}));
		grid.Visibility = Visibility.Collapsed;
		return _histPage = grid;
	}

	private void ShowHistoryPage(bool on)
	{
		if (_histPage != null)
		{
			_histPage.Visibility = ((!on) ? Visibility.Collapsed : Visibility.Visible);
			if (on)
			{
				ScrollViewer cardsScroll = _cardsScroll;
				Visibility visibility = (_emptyBox.Visibility = Visibility.Collapsed);
				cardsScroll.Visibility = visibility;
			}
		}
	}

	private void PaintHistory()
	{
		_histChips.Children.Clear();
		_histRangeChips.Children.Clear();
		foreach (var item7 in InstallHistoryLogic.ResultChips(LanguageManager.IsEnglish))
		{
			HistoryResult item = item7.Key;
			string item2 = item7.Text;
			HistoryResult key = item;
			_histChips.Children.Add(FilterChip(item2, _histResult == key, () =>
			{
				_histResult = key;
				PaintHistory();
			}));
		}
		(HistoryRange, string)[] array = new (HistoryRange, string)[4]
		{
			(HistoryRange.All, L("Mọi lúc", "Any time")),
			(HistoryRange.Today, L("Hôm nay", "Today")),
			(HistoryRange.Days7, L("7 ngày", "7 days")),
			(HistoryRange.Days30, L("30 ngày", "30 days"))
		};
		for (int num = 0; num < array.Length; num++)
		{
			(HistoryRange, string) tuple = array[num];
			HistoryRange item3 = tuple.Item1;
			string item4 = tuple.Item2;
			HistoryRange key2 = item3;
			_histRangeChips.Children.Add(FilterChip(item4, _histRange == key2, () =>
			{
				_histRange = key2;
				PaintHistory();
			}, small: true));
		}
		InstallJobStore installJobStore;
		try
		{
			installJobStore = HistoryLoad();
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Warn", "history load", ex);
			installJobStore = new InstallJobStore();
		}
		List<InstallJob> list = (from j in InstallHistoryLogic.Merge(installJobStore.Jobs, UnsyncedJobs())
			where InstallJobStore.IsFinished(j.State)
			select j).ToList();
		List<InstallJob> list2 = InstallHistoryLogic.Filter(list, _histResult, _histRange, _query.Text, DateTime.Now);
		(int, int, int, int) tuple2 = InstallHistoryLogic.Stats30(list, DateTime.Now);
		_histStats.Children.Clear();
		_histStats.Children.Add(HubPageLook.SumRow(L("Tổng số lượt", "Total entries"), new System.Windows.Controls.TextBlock
		{
			Text = tuple2.Item1.ToString(CultureInfo.InvariantCulture)
		}));
		_histStats.Children.Add(HubPageLook.SumRow(L("Thành công", "Succeeded"), new System.Windows.Controls.TextBlock
		{
			Text = tuple2.Item2.ToString(CultureInfo.InvariantCulture)
		}, (tuple2.Item2 > 0) ? "OkBrush" : null));
		_histStats.Children.Add(HubPageLook.SumRow(L("Chưa thành công", "Not successful"), new System.Windows.Controls.TextBlock
		{
			Text = tuple2.Item3.ToString(CultureInfo.InvariantCulture)
		}, (tuple2.Item3 > 0) ? "ErrBrush" : null));
		_histStats.Children.Add(HubPageLook.SumRow(L("Đã gỡ", "Uninstalled"), new System.Windows.Controls.TextBlock
		{
			Text = tuple2.Item4.ToString(CultureInfo.InvariantCulture)
		}));
		_histStatus.Text = ((list.Count == 0) ? L("Chưa có lượt cài / gỡ nào được ghi lại. Mỗi lượt cài, cập nhật, cài lại, gỡ qua cửa sổ này sẽ hiện ở đây (giữ 200 lượt gần nhất).", "No installs or uninstalls recorded yet. Every install, update, reinstall and uninstall from this window shows up here (the latest 200 are kept).") : L($"{list2.Count} / {list.Count} lượt khớp bộ lọc · mới nhất ở trên · đọc lúc {DateTime.Now:HH:mm}", $"{list2.Count} of {list.Count} entries match · newest first · read at {DateTime.Now:HH:mm}"));
		_histList.Children.Clear();
		string text = _query.Text.Trim();
		if (list2.Count == 0 && list.Count > 0 && text.Length > 0)
		{
			_histList.Children.Add(HistoryNoMatch(text));
		}
		foreach (var item8 in InstallHistoryLogic.GroupByDay(list2))
		{
			DateTime item5 = item8.Day;
			List<InstallJob> item6 = item8.Items;
			System.Windows.Controls.TextBlock element = Muted(new System.Windows.Controls.TextBlock
			{
				Text = DayCap(item5),
				FontSize = 12.5,
				FontWeight = FontWeights.Bold,
				Margin = new Thickness(2.0, 14.0, 0.0, 8.0)
			});
			_histList.Children.Add(element);
			foreach (InstallJob item9 in item6)
			{
				_histList.Children.Add(HistoryRow(item9, InstallHistoryLogic.FixedLater(item9, list)));
			}
		}
	}

	private FrameworkElement HistoryNoMatch(string q)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(2.0, 12.0, 0.0, 0.0),
			Children = { (UIElement)new System.Windows.Controls.TextBlock
			{
				Text = L("Không có lượt nào khớp \"" + q + "\"", "No entries match \"" + q + "\""),
				FontSize = 13.5,
				VerticalAlignment = VerticalAlignment.Center
			} }
		};
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Xoá tìm kiếm", "Clear search"),
			Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
			Margin = new Thickness(12.0, 0.0, 0.0, 0.0),
			FontSize = 12.5
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		button.Click += (object _, RoutedEventArgs __) =>
		{
			_query.Text = "";
			_searchTimer.Stop();
			Render();
		};
		stackPanel.Children.Add(button);
		return stackPanel;
	}

	private static string DayCap(DateTime day)
	{
		DateTime today = DateTime.Today;
		string text = day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
		if (!(day == today))
		{
			if (!(day == today.AddDays(-1.0)))
			{
				return text;
			}
			return L("HÔM QUA · " + text, "YESTERDAY · " + text);
		}
		return L("HÔM NAY · " + text, "TODAY · " + text);
	}

	private Border HistoryRow(InstallJob j, bool fixedLater = false)
	{
		bool isEnglish = LanguageManager.IsEnglish;
		AppItem item = HubItem(j.WingetId);
		HistoryOutcome historyOutcome = InstallHistoryLogic.Outcome(j.State);
		Grid g = new Grid();
		g.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		g.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		ColumnDefinition statusCol = new ColumnDefinition
		{
			Width = new GridLength(170.0)
		};
		g.ColumnDefinitions.Add(statusCol);
		g.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		g.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		g.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		g.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		FrameworkElement icon = ((item != null) ? MiniIcon(item, 40.0) : new Border
		{
			Width = 40.0,
			Height = 40.0,
			CornerRadius = new CornerRadius(10.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			BorderThickness = new Thickness(1.0)
		});
		if (item == null)
		{
			((Border)icon).SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
			((Border)icon).SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		}
		icon.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
		icon.VerticalAlignment = VerticalAlignment.Top;
		Grid.SetRowSpan(icon, 3);
		g.Children.Add(icon);
		StackPanel text = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
		};
		string text2 = InstallHistoryLogic.OutcomeText(historyOutcome, isEnglish);
		Border pill = StatusPill(text2, historyOutcome switch
		{
			HistoryOutcome.Success => (Fg: "OkBrush", Bg: "OkBgBrush"), 
			HistoryOutcome.Failed => (Fg: "ErrBrush", Bg: "ErrBgBrush"), 
			HistoryOutcome.Unverified => (Fg: "WarnBrush", Bg: "WarnBgBrush"), 
			_ => (Fg: "TextMutedBrush", Bg: "Surface2Brush"), 
		});
		Grid.SetColumn(pill, 2);
		g.Children.Add(pill);
		text.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = ((j.Name.Length > 0) ? j.Name : j.WingetId),
			FontSize = 14.5,
			FontWeight = FontWeights.SemiBold,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		string text3 = InstallHistoryLogic.VersionText(j);
		string text4 = DateTime.SpecifyKind(j.UpdatedUtc, DateTimeKind.Utc).ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
		text.Children.Add(Muted(new System.Windows.Controls.TextBlock
		{
			FontSize = 13.0,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0),
			TextTrimming = TextTrimming.CharacterEllipsis,
			Text = string.Join(" · ", new string[4]
			{
				item?.Publisher ?? "",
				InstallHistoryLogic.ActionText(j.Action, isEnglish),
				text3,
				text4
			}.Where((string s) => s.Length > 0))
		}));
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = InstallHistoryLogic.Message(j, isEnglish) + (fixedLater ? (" · " + InstallHistoryLogic.FixedLaterText(isEnglish)) : ""),
			FontSize = 13.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, fixedLater ? "TextMutedBrush" : (historyOutcome switch
		{
			HistoryOutcome.Unverified => (object)"WarnBrush", 
			HistoryOutcome.Failed => "ErrBrush", 
			_ => "TextMutedBrush", 
		}));
		text.Children.Add(textBlock);
		string text5 = DownloadSourceText.Text(j.DownloadHost, isEnglish);
		if (text5 != null && text5.Length > 0)
		{
			text.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = text5,
				FontSize = 12.5,
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0),
				TextTrimming = TextTrimming.CharacterEllipsis,
				ToolTip = text5
			}));
		}
		Grid.SetColumn(text, 1);
		g.Children.Add(text);
		WrapPanel acts = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		bool? narrow = null;
		bool flag = item != null && item.Selectable && !_queue.Contains(item);
		string text6;
		if (item == null)
		{
			text6 = L("Gói này không còn trong danh mục đã duyệt.", "This package is no longer in the approved catalog.");
		}
		else
		{
			text6 = ((!flag) ? (BlockReason(item) ?? L("Đang trong hàng đợi.", "Already in the queue.")) : null);
		}
		string tip = text6 ?? InstallHistoryLogic.ReinstallNote(j.TargetVersion, item.Catalog?.ApprovedVersion, isEnglish) ?? L("Chọn lại gói này (cùng phiên bản đã duyệt) — đọc điều khoản, tick đồng ý rồi bấm Cài.", "Selects this package again (same approved version) — read the terms, tick to accept, then press Install.");
		if (item != null && item.IsInstalled && InstallHistoryLogic.CanOpen(j))
		{
			string text7 = LaunchTarget(item, () =>
			{
				if (_launchOf.TryGetValue(item.Id, out var value) && value.Length != 0 && !acts.Children.OfType<FrameworkElement>().Any((FrameworkElement c) => object.Equals(c.Tag, "open")))
				{
					System.Windows.Controls.Button button2 = OpenAppButton(item, value);
					button2.Tag = "open";
					acts.Children.Insert(0, button2);
					Relayout();
				}
			});
			if (text7 != null)
			{
				System.Windows.Controls.Button button = OpenAppButton(item, text7);
				button.Tag = "open";
				acts.Children.Add(button);
			}
		}
		HistoryRetry historyRetry = InstallHistoryLogic.RetryKind(j);
		bool flag2 = item != null && item.IsInstalled;
		if (historyRetry == HistoryRetry.RetryUninstall)
		{
			Act(L("Thử gỡ lại", "Try uninstall again"), "HubBtnSoft", text6 ?? (flag2 ? L("Gỡ lại phần mềm này (xác nhận trước, rồi quét tàn dư).", "Uninstall this app again (asks first, then scans for leftovers).") : L("Phần mềm này không còn trên máy.", "This app is no longer on this PC.")), flag & flag2, () =>
			{
				UninstallFromHistory(item);
			});
		}
		else
		{
			Act((historyRetry == HistoryRetry.RetryInstall) ? L("Thử cài lại", "Try again") : L("Cài lại", "Reinstall"), "HubBtnSoft", tip, flag, () =>
			{
				ReinstallFromHistory(j, item);
			});
			if (flag2)
			{
				ActionGlyph.Set(Act(L("Gỡ", "Uninstall"), "HubBtnSoft", L("Gỡ phần mềm này (xác nhận trước, rồi quét tàn dư).", "Uninstall this app (asks first, then scans for leftovers)."), flag, () =>
				{
					UninstallFromHistory(item);
				}), "\ue74d");
			}
		}
		Act(L("Chi tiết", "Details"), "HubBtnSoft", null, enabled: true, () =>
		{
			ShowHistoryDetail(j, item);
		});
		g.Children.Add(acts);
		Grid.SetColumn(acts, 3);
		g.SizeChanged += (object _, SizeChangedEventArgs __) =>
		{
			Relayout();
		};
		g.Loaded += (object _, RoutedEventArgs __) =>
		{
			Relayout();
		};
		return HubPageLook.Card(g, new Thickness(0.0, 0.0, 0.0, 10.0));
		System.Windows.Controls.Button Act(string label, string style, string toolTip, bool enabled, Action click)
		{
			System.Windows.Controls.Button button2 = new System.Windows.Controls.Button
			{
				Content = label,
				Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
				Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
				IsEnabled = enabled,
				ToolTip = toolTip,
				FontSize = 12.5
			};
			button2.SetResourceReference(FrameworkElement.StyleProperty, style);
			ToolTipService.SetShowOnDisabled(button2, value: true);
			button2.Click += (object _, RoutedEventArgs e) =>
			{
				e.Handled = true;
				click();
			};
			acts.Children.Add(button2);
			return button2;
		}
		void Relayout()
		{
			double actualWidth = g.ActualWidth;
			if (!(actualWidth <= 0.0))
			{
				double num = 0.0;
				foreach (UIElement child in acts.Children)
				{
					child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
					num += child.DesiredSize.Width;
				}
				double num2 = icon.ActualWidth + icon.Margin.Left + icon.Margin.Right;
				bool flag3 = actualWidth < num2 + 220.0 + 170.0 + num;
				if (narrow != flag3)
				{
					narrow = flag3;
					statusCol.Width = (flag3 ? new GridLength(0.0) : new GridLength(170.0));
					Grid.SetRow(text, 0);
					Grid.SetColumn(text, 1);
					Grid.SetColumnSpan(text, (!flag3) ? 1 : 3);
					Grid.SetRow(pill, flag3 ? 1 : 0);
					Grid.SetColumn(pill, flag3 ? 1 : 2);
					Grid.SetColumnSpan(pill, (!flag3) ? 1 : 3);
					pill.Margin = (flag3 ? new Thickness(0.0, 6.0, 0.0, 0.0) : new Thickness(0.0));
					Grid.SetRow(acts, flag3 ? 2 : 0);
					Grid.SetColumn(acts, flag3 ? 1 : 3);
					Grid.SetColumnSpan(acts, (!flag3) ? 1 : 3);
					acts.Margin = (flag3 ? new Thickness(-6.0, 8.0, 0.0, 0.0) : new Thickness(0.0));
					acts.HorizontalAlignment = HorizontalAlignment.Left;
				}
			}
		}
	}

	private void UninstallFromHistory(AppItem item)
	{
		if (item == null || !item.IsInstalled)
		{
			return;
		}
		List<AppItem> list = (from x in AllItems()
			where x.Selected
			select x).ToList();
		foreach (AppItem item2 in AllItems())
		{
			item2.Selected = false;
		}
		item.Selected = true;
		try
		{
			ConfirmRemove();
		}
		finally
		{
			bool flag = item.Remove && !item.Selected;
			foreach (AppItem item3 in AllItems())
			{
				if (item3 != item || !flag)
				{
					item3.Selected = list.Contains(item3);
				}
			}
			RenderStates();
			if (IsHistory)
			{
				PaintHistory();
			}
		}
	}

	private static Border StatusPill(string text, (string Fg, string Bg) keys)
	{
		Ellipse ellipse = new Ellipse
		{
			Width = 6.0,
			Height = 6.0,
			Margin = new Thickness(0.0, 0.0, 5.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		ellipse.SetResourceReference(Shape.FillProperty, keys.Fg);
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = text,
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, keys.Fg);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(ellipse);
		stackPanel.Children.Add(textBlock);
		Border border = new Border();
		border.Child = stackPanel;
		border.CornerRadius = new CornerRadius(10.0);
		border.Padding = new Thickness(10.0, 3.0, 10.0, 4.0);
		border.VerticalAlignment = VerticalAlignment.Center;
		border.HorizontalAlignment = HorizontalAlignment.Left;
		border.SetResourceReference(Border.BackgroundProperty, keys.Bg);
		return border;
	}

	private void ReinstallFromHistory(InstallJob j, AppItem item)
	{
		if (item != null && item.Selectable)
		{
			string text = InstallHistoryLogic.ReinstallNote(j.TargetVersion, item.Catalog?.ApprovedVersion, LanguageManager.IsEnglish);
			if (text == null || AppDialog.Show(this, text, L("Cài lại", "Reinstall"), System.Windows.MessageBoxButton.OKCancel, MessageBoxImage.Asterisk) == System.Windows.MessageBoxResult.OK)
			{
				item.Selected = true;
				_histStatus.Text = L("Đã chọn " + item.Name + " — đọc điều khoản, tick đồng ý rồi bấm Cài.", item.Name + " selected — read the terms, tick to accept, then press Install.");
				RenderStates();
				SetStep(HubStep.Review);
			}
		}
	}

	private void ShowHistoryDetail(InstallJob j, AppItem item)
	{
		bool isEnglish = LanguageManager.IsEnglish;
		SoftwareVersion softwareVersion = item?.Catalog?.DirectVersion;
		string value;
		if (softwareVersion != null && Uri.TryCreate(softwareVersion.Url, UriKind.Absolute, out Uri result))
		{
			value = L("Tải thẳng từ nhà phát hành (" + result.Host + ")", "Direct download from the publisher (" + result.Host + ")");
		}
		else
		{
			value = ((j.WingetId.Length > 0) ? L("winget (" + j.WingetId + ")", "winget (" + j.WingetId + ")") : L("Không rõ", "Unknown"));
		}
		string text = null;
		if (softwareVersion != null && softwareVersion.Sha256.Length > 0)
		{
			string ext = (Uri.TryCreate(softwareVersion.Url, UriKind.Absolute, out Uri result2) ? System.IO.Path.GetExtension(result2.AbsolutePath) : "");
			string text2 = InstallerCache.PathFor(SoftwareInstallService.CacheRoot, softwareVersion.Sha256, ext);
			if (text2 != null && File.Exists(text2))
			{
				text = text2;
			}
		}
		string text3 = InstallHistoryLogic.VersionText(j);
		string value2 = ((j.ErrorCode.Length > 0) ? InstallHistoryLogic.CodeText(j.ErrorCode) : L("không có", "none"));
		string value3 = DateTime.SpecifyKind(j.UpdatedUtc, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);
		string message = L($"{j.Name}\n\nHành động: {InstallHistoryLogic.ActionText(j.Action, isEnglish)}\nThời gian: {value3}\nPhiên bản: {((text3.Length > 0) ? text3 : "không rõ")}\nKết quả: {InstallHistoryLogic.OutcomeText(InstallHistoryLogic.Outcome(j.State), isEnglish)}\nLý do: {InstallHistoryLogic.Message(j, isEnglish)}\n\nNguồn tải (theo danh mục hiện tại): {value}\nTệp cài trong cache (theo danh mục hiện tại): {text ?? "không còn trong cache"}\nMã lỗi gốc: {value2}\nCần khởi động lại: {(j.PendingReboot ? "có" : "không")}", $"{j.Name}\n\nAction: {InstallHistoryLogic.ActionText(j.Action, isEnglish)}\nTime: {value3}\nVersion: {((text3.Length > 0) ? text3 : "unknown")}\nResult: {InstallHistoryLogic.OutcomeText(InstallHistoryLogic.Outcome(j.State), isEnglish)}\nReason: {InstallHistoryLogic.Message(j, isEnglish)}\n\nDownload source (per current catalog): {value}\nInstaller in cache (per current catalog): {text ?? "no longer cached"}\nOriginal error code: {value2}\nRestart needed: {(j.PendingReboot ? "yes" : "no")}");
		AppDialog.Show(this, message, L("Chi tiết lượt cài", "Install details"), System.Windows.MessageBoxButton.OK, MessageBoxImage.Asterisk);
	}

	private void InitInstalledWatch()
	{
		Activated += (object? _, EventArgs __) =>
		{
			_ = ProbeInstalledAsync(force: false);
		};
		_instTimer.Tick += (object? _, EventArgs __) =>
		{
			_ = ProbeInstalledAsync(force: false);
		};
		Loaded += (object _, RoutedEventArgs __) =>
		{
			_instTimer.Start();
		};
		Closed += (object? _, EventArgs __) =>
		{
			_instTimer.Stop();
		};
	}

	private void AcceptInstalledFingerprintInBackground()
	{
		Task.Run(() =>
		{
			try
			{
				string fp = UninstallFingerprint.Compute();
				Dispatcher.BeginInvoke((Action)(() =>
				{
					_instWatch.Accept(fp);
				}));
			}
			catch (Exception ex)
			{
				Diag.Silent("InstallHub.instWatch.accept", ex);
			}
		});
	}

	private async Task ProbeInstalledAsync(bool force)
	{
		if (_instProbing || _instRefreshing || _afterUninstallBusy || _apps.Count == 0 || !_instWatch.TryBeginProbe(DateTime.UtcNow, AnyWorkBusy, _loading, InstalledWatchVisible, force))
		{
			return;
		}
		_instProbing = true;
		try
		{
			string current = await Task.Run((Func<string>)UninstallFingerprint.Compute);
			if (_instWatch.Observe(current))
			{
				Diag.Log("InstallHub", "Info", "Danh sach phan mem tren may doi ngoai CA05: doc lai trang thai da cai");
				await RefreshInstalledStateAsync(Picked(), full: true);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.instWatch.probe", ex);
		}
		finally
		{
			_instProbing = false;
		}
	}

	private async Task RecheckPickedForReviewAsync()
	{
		_ = 1;
		try
		{
			List<AppItem> list = Picked();
			if (list.Count != 0 && !_loading)
			{
				await RefreshInstalledStateAsync(list, full: false);
				await ProbeInstalledAsync(force: true);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.instWatch.review", ex);
		}
	}

	private async Task RefreshInstalledStateAsync(IReadOnlyCollection<AppItem> fast, bool full)
	{
		if (_instRefreshing || _afterUninstallBusy || _loading || _apps.Count == 0)
		{
			return;
		}
		_instRefreshing = true;
		string before = InstallStateSig(Picked());
		try
		{
			AppIconFetcher.ResetInstalled();
			_detector.Invalidate();
			List<AppItem> list = fast.Where((AppItem a) => !a.ByWinget && !InFlight(a)).ToList();
			if (list.Count > 0)
			{
				await ReadInstalledAsync(list, new Dictionary<string, WingetRow>(), new Dictionary<string, WingetRow>());
				_updates = _apps.Where((AppItem a) => a.HasUpdate).ToList();
				RepaintInstalledState();
			}
			if (full && !AnyWorkBusy)
			{
				if (_hasWinget)
				{
					await RefreshInstalled();
				}
				else
				{
					await ReadInstalledAsync(AllItems(), new Dictionary<string, WingetRow>(), new Dictionary<string, WingetRow>());
					_updates = _apps.Where((AppItem a) => a.HasUpdate).ToList();
				}
				RepaintInstalledState();
			}
			if (_agree.IsChecked == true && InstallStateSig(Picked()) != before)
			{
				_agree.IsChecked = false;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.instWatch.refresh", ex);
		}
		finally
		{
			_instRefreshing = false;
		}
	}

	private void RepaintInstalledState()
	{
		BuildNav();
		if (IsUninstall)
		{
			RenderStates();
		}
		else
		{
			Render();
		}
		PaintDetail();
	}

	private void SaveJobs(params InstallJob[] changed)
	{
		List<InstallJob> source = changed.Where((InstallJob j) => j != null && j.Source != "auto").Concat(_jobsDirty).Distinct()
			.ToList();
		_jobsDirty.Clear();
		List<(InstallJob live, InstallJob copy)> pairs = source.Select((InstallJob j) => (live: j, copy: j.Clone())).ToList();
		_lastJobSave = DateTime.UtcNow;
		int seq = ++_jobSaveSeq;
		foreach (var item in pairs)
		{
			_jobsUnsynced[item.live] = seq;
		}
		HookJobSaveFlush();
		_jobSaver.Enqueue(JobsPath, pairs.Select(((InstallJob live, InstallJob copy) p) => p.copy).ToList()).ContinueWith((Task<InstallJobStore> t) =>
		{
			InstallJobStore disk = ((t.Status == TaskStatus.RanToCompletion) ? t.Result : null);
			if (!Dispatcher.HasShutdownStarted)
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					if (disk == null)
					{
						foreach (var item2 in pairs)
						{
							if (_jobsUnsynced.TryGetValue(item2.live, out var value) && value == seq)
							{
								_jobsDirty.Add(item2.live);
							}
						}
						if (_jobsDirty.Count > 0 && seq == _jobSaveSeq && !_jobRetryArmed && _jobRetryCount < 3)
						{
							_jobRetryArmed = true;
							_jobRetryCount++;
							DispatcherTimer retry = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
							{
								Interval = TimeSpan.FromSeconds(3L)
							};
							retry.Tick += (object? _, EventArgs __) =>
							{
								retry.Stop();
								_jobRetryArmed = false;
								if (_jobsDirty.Count > 0)
								{
									SaveJobs();
								}
							};
							retry.Start();
						}
					}
					else
					{
						_jobRetryCount = 0;
						foreach (var item3 in pairs)
						{
							if (item3.live.State == item3.copy.State)
							{
								item3.live.UpdatedUtc = item3.copy.UpdatedUtc;
							}
							if (_jobsUnsynced.TryGetValue(item3.live, out var value2) && value2 == seq)
							{
								_jobsUnsynced.Remove(item3.live);
							}
						}
						if (seq == _jobSaveSeq)
						{
							_jobs = disk;
						}
					}
				}));
			}
		}, TaskScheduler.Default);
	}

	private IEnumerable<InstallJob> UnsyncedJobs()
	{
		return _jobsUnsynced.Keys.ToList();
	}

	private void HookJobSaveFlush()
	{
		if (!_jobFlushHooked)
		{
			_jobFlushHooked = true;
			Closed += (object? _, EventArgs __) =>
			{
				_jobSaver.Flush(TimeSpan.FromSeconds(6L));
			};
		}
	}

	private void JobQueued(AppItem a)
	{
		InstallJob installJob = new InstallJob
		{
			Slug = (a.Package?.Slug ?? ""),
			WingetId = (a.Id ?? ""),
			Name = (a.Name ?? ""),
			Action = (a.Remove ? "uninstall" : (a.Reinstall ? "reinstall" : ((a.Action == WingetAction.Upgrade) ? "upgrade" : "install"))),
			TargetVersion = (a.Catalog?.ApprovedVersion ?? ""),
			FromVersion = InstallHistoryLogic.KnownVersion(a.Installed)
		};
		NewPcSetupPanel newPc = _newPc;
		installJob.Source = ((newPc != null && newPc.Busy) ? (ProfileService.ActiveJobSource ?? "newpc") : "hub");
		installJob.State = JobState.Queued;
		installJob.Pid = Environment.ProcessId;
		installJob.HeartbeatUtc = DateTime.UtcNow;
		InstallJob installJob2 = installJob;
		_jobOf[a] = installJob2;
		a.DownloadHost = "";
		_jobs.Upsert(installJob2);
		_resumeCount = 0;
		SaveJobs(installJob2);
		EnsureHeartbeat();
	}

	private void JobPhase(AppItem a, JobState s)
	{
		if (_jobOf.TryGetValue(a, out var value))
		{
			value.State = s;
			value.HeartbeatUtc = DateTime.UtcNow;
			value.Pid = Environment.ProcessId;
			_jobs.Upsert(value);
			SaveJobs(value);
		}
	}

	private void JobProgress(AppItem a)
	{
		if (_jobOf.TryGetValue(a, out var value))
		{
			JobState jobState = ((!a.Uninstalling) ? (a.Progress.Phase switch
			{
				WingetPhase.Downloading => JobState.Downloading, 
				WingetPhase.Installing => JobState.Installing, 
				_ => (value.State == JobState.Downloading) ? JobState.VerifyingFile : value.State, 
			}) : JobState.Installing);
			JobState jobState2 = jobState;
			bool flag = jobState2 != value.State;
			value.State = jobState2;
			value.Percent = ((a.Progress.Phase == WingetPhase.Downloading) ? a.Progress.Percent : ((double?)null));
			value.HeartbeatUtc = DateTime.UtcNow;
			if (flag || DateTime.UtcNow - _lastJobSave >= InstallJobStore.ProgressSaveInterval)
			{
				_jobs.Upsert(value);
				SaveJobs(value);
			}
		}
	}

	private void JobFinish(AppItem a)
	{
		try
		{
			SaveJobFinish(a);
			FlowFinish(a);
		}
		finally
		{
			ReportSoftwareFeedback(a);
			TrackInstall(a);
			AfterAntivirus(a);
			ItemLeftQueue?.Invoke(a);
		}
	}

	private static void TrackInstall(AppItem a)
	{
		if (a != null && !a.Remove)
		{
			string downloadHost = a.DownloadHost;
			if (downloadHost != null && downloadHost.Length > 0)
			{
				string text = a.Package?.Slug;
				AppTelemetryService.TrackDownload((text != null && text.Length > 0) ? text : a.Id, downloadHost);
			}
		}
		if (a != null && !a.Remove && a.Action == WingetAction.Install && (a.State != ItemState.Failed || !HubListLogic.IsCancelExit(a.ExitCode)))
		{
			ItemState state = a.State;
			if ((uint)(state - 3) <= 1u)
			{
				string text2 = a.Package?.Slug;
				AppTelemetryService.TrackInstall((text2 != null && text2.Length > 0) ? text2 : a.Id, a.State == ItemState.Done && a.ResultOk);
			}
		}
	}

	private static void ReportSoftwareFeedback(AppItem a)
	{
		try
		{
			if (a != null)
			{
				AppCenterService.VersionFallback fallback = a.Fallback;
				string version = (((object)fallback != null && fallback.Installed.Length > 0 && a.State == ItemState.Done) ? fallback.Installed : (a.Catalog?.ApprovedVersion ?? ""));
				string telemetryConsent = AppSettings.TelemetryConsent;
				bool remove = a.Remove;
				string text = a.Package?.Slug;
				SoftwareFeedbackLogic.TryReport(telemetryConsent, remove, (text != null && text.Length > 0) ? text : a.Id, version, a.State == ItemState.Done, a.State == ItemState.Failed, a.ResultOk, a.ExitCode, a.DirectError, AppTelemetryService.AppVersion(), AppTelemetryService.OsBuildNumber(), AppTelemetryService.SendSoftwareFeedback);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.SoftwareFeedback", ex);
		}
	}

	private void SaveJobFinish(AppItem a)
	{
		if (!_jobOf.Remove(a, out var value))
		{
			return;
		}
		value.State = HubWorkLogic.FinalJobState(a.State == ItemState.Done, a.State == ItemState.Failed, a.ResultOk, a.ExitCode);
		value.Percent = null;
		value.Pid = 0;
		value.PendingReboot = a.VerifyReboot;
		value.ErrorCode = a.ExitCode?.ToString() ?? "";
		InstallJob installJob = value;
		InstallJob installJob2 = value;
		(string, string) tuple = a.ResultPair();
		installJob.MessageVi = tuple.Item1;
		installJob2.MessageEn = tuple.Item2;
		value.DownloadHost = a.DownloadHost ?? "";
		AppCenterService.VersionFallback fallback = a.Fallback;
		if ((object)fallback != null && a.State == ItemState.Done)
		{
			if (fallback.Installed.Length > 0)
			{
				value.TargetVersion = fallback.Installed;
			}
			if (LanguageManager.IsEnglish)
			{
				value.MessageVi = fallback.Note.Vi;
			}
			else
			{
				value.MessageEn = fallback.Note.En;
			}
		}
		_jobs.Upsert(value);
		SaveJobs(value);
	}

	private void EnsureHeartbeat()
	{
		if (_heartbeat != null)
		{
			_heartbeat.Start();
			return;
		}
		_heartbeat = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
		{
			Interval = TimeSpan.FromSeconds(10L)
		};
		_heartbeat.Tick += (object? _, EventArgs __) =>
		{
			if (_jobOf.Count == 0)
			{
				_heartbeat.Stop();
			}
			else
			{
				DateTime utcNow = DateTime.UtcNow;
				foreach (InstallJob value in _jobOf.Values)
				{
					value.HeartbeatUtc = utcNow;
					_jobs.Upsert(value);
				}
				SaveJobs(_jobOf.Values.ToArray());
			}
		};
		_heartbeat.Start();
		Closed += (object? _, EventArgs __) =>
		{
			_heartbeat?.Stop();
		};
	}

	private static bool PidAlive(int pid)
	{
		if (pid == Environment.ProcessId)
		{
			return true;
		}
		try
		{
			using Process process = Process.GetProcessById(pid);
			return !process.HasExited;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private void RecoverJobs()
	{
		try
		{
			_jobs = InstallJobStore.Load(JobsPath);
			List<InstallJob> hit = _jobs.Recover(PidAlive, DateTime.UtcNow);
			if (hit.Count == 0)
			{
				return;
			}
			int num = 0;
			foreach (InstallJob j in hit)
			{
				AppItem appItem = _apps.FirstOrDefault((AppItem x) => string.Equals(x.Id, j.WingetId, StringComparison.OrdinalIgnoreCase));
				bool flag = j.Action == "uninstall";
				if (InstallJobStore.NextAction(j) == RecoveryAction.VerifyFirst)
				{
					bool flag2 = appItem != null && (flag ? (!appItem.IsInstalled) : (appItem.IsInstalled && !appItem.HasUpdate));
					InstallJobStore.ConcludeVerify(j, flag2);
					if (((flag2 || appItem == null) | flag) || !appItem.Selectable)
					{
						continue;
					}
				}
				else
				{
					j.State = JobState.Cancelled;
					j.MessageVi = "App bị tắt khi mục này chưa cài xong; đã chọn lại để chạy tiếp";
					j.MessageEn = "The app was closed before this item finished; it was reselected to continue";
					if (((appItem == null) | flag) || !appItem.Selectable || (appItem.IsInstalled && !appItem.HasUpdate && j.Action != "reinstall"))
					{
						continue;
					}
				}
				appItem.Selected = true;
				num++;
			}
			foreach (InstallJob item in hit)
			{
				_jobs.Upsert(item);
			}
			InstallJobStore installJobStore = InstallJobStore.Update(JobsPath, (InstallJobStore d) =>
			{
				foreach (InstallJob item2 in hit.Where((InstallJob installJob) => installJob.Source != "auto"))
				{
					d.UpsertKeepTime(item2);
				}
			});
			if (installJobStore != null)
			{
				_jobs = installJobStore;
			}
			_resumeCount = num;
			Diag.Log("InstallHub", "Info", $"khoi phuc hang doi: {hit.Count} job bi ngat, chon lai {num}");
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Warn", "khoi phuc hang doi", ex);
		}
	}

	private FrameworkElement BuildKeepCacheSection()
	{
		StackPanel stackPanel = new StackPanel
		{
			Children = { (UIElement)Muted(new System.Windows.Controls.TextBlock
			{
				Text = L("Bộ cài sau khi cài", "Installers after install"),
				FontSize = 12.5,
				Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
			}) }
		};
		_keepBox = new CheckBox
		{
			Content = L("Giữ lại bộ cài sau khi cài", "Keep installers after install"),
			IsChecked = SoftwareInstallService.KeepInstallers,
			ToolTip = L("Tắt: cài xong tự xoá bộ cài và tệp tạm. Bật: lưu bộ cài đã kiểm vào thư mục bên dưới, lần sau cài lại không phải tải.", "Off: installers and temp files are deleted after install. On: verified installers are saved to the folder below so the next install needs no download.")
		};
		_keepBox.Click += (object _, RoutedEventArgs __) =>
		{
			SoftwareInstallService.KeepInstallers = _keepBox.IsChecked == true;
			PaintKeepCache();
		};
		stackPanel.Children.Add(_keepBox);
		_keepDir = Muted(new System.Windows.Controls.TextBlock
		{
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		});
		stackPanel.Children.Add(_keepDir);
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Chọn thư mục…", "Choose folder…"),
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 4.0)
		};
		button.Click += (object _, RoutedEventArgs __) =>
		{
			PickKeepDir();
		};
		_keepClear = new System.Windows.Controls.Button
		{
			Content = L("Dọn ngay", "Clean now"),
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 4.0),
			ToolTip = L("Xoá các bộ cài đang giữ (không xoá tệp khác trong thư mục).", "Delete the kept installers (other files in the folder are not touched).")
		};
		_keepClear.Click += async (object _, RoutedEventArgs __) =>
		{
			await ClearKeptAsync();
		};
		wrapPanel.Children.Add(button);
		wrapPanel.Children.Add(_keepClear);
		stackPanel.Children.Add(wrapPanel);
		_keepSize = Muted(new System.Windows.Controls.TextBlock
		{
			FontSize = 12.0,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		});
		stackPanel.Children.Add(_keepSize);
		PaintKeepCache();
		return stackPanel;
	}

	private static (string Root, bool Shared, string Dir, bool Reachable) KeepRootInfo()
	{
		TechnicianSettings technicianSettings = TechnicianSettings.Load();
		string item = technicianSettings.SharedCacheDir ?? "";
		string text = technicianSettings.SharedRootOrNull();
		return (Root: text ?? SoftwareInstallService.CacheRoot, Shared: text != null, Dir: item, Reachable: text != null);
	}

	private void PickKeepDir()
	{
		OpenFolderDialog openFolderDialog = new OpenFolderDialog
		{
			Title = L("Chọn thư mục giữ bộ cài (USB, ổ mạng…)", "Choose a folder to keep installers (USB, network drive…)")
		};
		if (openFolderDialog.ShowDialog(this) == true)
		{
			TechnicianSettings technicianSettings = TechnicianSettings.Load();
			technicianSettings.SharedCacheDir = openFolderDialog.FolderName;
			technicianSettings.Save();
			PaintKeepCache();
		}
	}

	private async Task ClearKeptAsync()
	{
		_keepClear.IsEnabled = false;
		try
		{
			(string Root, bool Shared, string Dir, bool Reachable) info = await Task.Run((Func<(string, bool, string, bool)>)KeepRootInfo);
			string message = (info.Shared ? L("Xoá mọi bộ cài đang giữ trong thư mục dùng chung:\n" + info.Root + "\n\nĐây là thư mục dùng chung (USB / ổ mạng của kỹ thuật viên) — bộ cài mà các máy khác đã lưu vào đây cũng bị xoá, lần sau các máy đó phải tải lại. Tệp khác trong thư mục không bị đụng tới.\n\nTiếp tục?", "Delete all kept installers in the shared folder:\n" + info.Root + "\n\nThis is a shared folder (technician USB / network drive) — installers saved here by other PCs are deleted too, and those PCs will have to download them again. Other files in the folder are not touched.\n\nContinue?") : L("Xoá mọi bộ cài đang giữ trong thư mục:\n" + info.Root + "\n\nTệp khác trong thư mục không bị đụng tới. Tiếp tục?", "Delete all kept installers in this folder:\n" + info.Root + "\n\nOther files in the folder are not touched. Continue?"));
			if (AppDialog.Show(this, message, L("Dọn ngay", "Clean now"), System.Windows.MessageBoxButton.YesNo, info.Shared ? MessageBoxImage.Exclamation : MessageBoxImage.Question) == System.Windows.MessageBoxResult.Yes)
			{
				_keepSize.Text = L("Đang dọn bộ cài đang giữ…", "Cleaning kept installers…");
				int value = await Task.Run(() => InstallerCache.Clear(info.Root));
				Diag.Log("InstallHub", "Info", $"don bo cai dang giu: {value} tep");
			}
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Warn", "don bo cai dang giu", ex);
		}
		finally
		{
			_keepClear.IsEnabled = true;
			PaintKeepCache();
		}
	}

	private void PaintKeepCache()
	{
		if (_keepDir == null)
		{
			return;
		}
		int seq = ++_keepPaintSeq;
		if (_keepDir.Text.Length == 0)
		{
			_keepDir.Text = L("Thư mục: đang kiểm tra…", "Folder: checking…");
		}
		_keepSize.Text = L("Đang tính dung lượng…", "Measuring size…");
		Task.Run(() =>
		{
			(string, bool, string, bool) item = KeepRootInfo();
			long item2 = 0L;
			try
			{
				item2 = InstallerCache.SizeOf(item.Item1);
			}
			catch (Exception ex)
			{
				Diag.Silent("InstallHub.KeepCache", ex);
			}
			return (((string Root, bool Shared, string Dir, bool Reachable) info, long b))(info: item, b: item2);
		}).ContinueWith((Task<((string Root, bool Shared, string Dir, bool Reachable) info, long b)> t) =>
		{
			if (t.Status == TaskStatus.RanToCompletion && !Dispatcher.HasShutdownStarted)
			{
				(string Root, bool Shared, string Dir, bool Reachable) info;
				long b;
				(info, b) = t.Result;
				Dispatcher.BeginInvoke((Action)(() =>
				{
					if (seq == _keepPaintSeq)
					{
						System.Windows.Controls.TextBlock keepDir = _keepDir;
						string text = ((info.Dir.Length == 0) ? L("Thư mục: chưa chọn — bộ cài được giữ trong máy này.", "Folder: not chosen — installers are kept on this PC.") : ((!info.Reachable) ? L("Thư mục: " + info.Dir + " (không truy cập được)", "Folder: " + info.Dir + " (not accessible)") : L("Thư mục: " + info.Dir, "Folder: " + info.Dir)));
						keepDir.Text = text;
						_keepSize.Text = ((b > 0) ? L("Đang giữ " + Size(b), "Keeping " + Size(b)) : L("Chưa giữ bộ cài nào", "No installers kept"));
					}
				}));
			}
		}, TaskScheduler.Default);
	}

	private void ForgetLaunch(AppItem a)
	{
		_launchOf.Remove(a.Id);
		_launchScan = null;
	}

	private string LaunchTarget(AppItem a, Action repaint)
	{
		if (_launchOf.TryGetValue(a.Id, out var value))
		{
			if (value.Length <= 0)
			{
				return null;
			}
			return value;
		}
		if (_launchWait.TryGetValue(a.Id, out var value2))
		{
			if (repaint != null && !value2.Contains(repaint))
			{
				value2.Add(repaint);
			}
			return null;
		}
		_launchWait[a.Id] = ((repaint != null) ? new List<Action> { repaint } : new List<Action>());
		FindLaunchAsync(a);
		return null;
	}

	private async Task FindLaunchAsync(AppItem a)
	{
		string name = ((a.InstalledName.Length > 0) ? a.InstalledName : a.Name);
		string alt = a.Catalog?.Name ?? a.Name;
		string text = "";
		try
		{
			HashSet<string> lnks;
			List<(string Name, string DisplayIcon, string Location)> entries;
			(lnks, entries) = await (_launchScan ?? (_launchScan = Task.Run(() =>
			{
				HashSet<string> item = DesktopShortcutLogic.Snapshot(StartMenuDirs, DesktopDirs);
				List<(string, string, string)> item2 = (from e in UninstallEngine.ListAll()
					select (Name: e.Name, DisplayIcon: e.DisplayIcon, Location: e.Location)).ToList();
				return ((HashSet<string> lnks, List<(string Name, string DisplayIcon, string Location)> entries))(lnks: item, entries: item2);
			})));
			await _launchGate.WaitAsync();
			try
			{
				text = await Task.Run(() => AppLaunchLogic.Pick(name, alt, lnks, entries, File.Exists, (string d) => (!Directory.Exists(d)) ? Enumerable.Empty<string>() : Directory.EnumerateFiles(d, "*.exe")) ?? "");
			}
			finally
			{
				_launchGate.Release();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.Launch", ex);
			text = "";
			Task<(HashSet<string>, List<(string, string, string)>)> launchScan = _launchScan;
			if (launchScan != null && launchScan.IsFaulted)
			{
				_launchScan = null;
			}
		}
		_launchWait.Remove(a.Id, out var value);
		_launchOf[a.Id] = text;
		if (text.Length == 0 || value == null || Dispatcher.HasShutdownStarted)
		{
			return;
		}
		foreach (Action item3 in value)
		{
			_launchRepaint.Add(item3);
		}
		if (_launchRepaintQueued)
		{
			return;
		}
		_launchRepaintQueued = true;
		Dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)(() =>
		{
			_launchRepaintQueued = false;
			List<Action> list = _launchRepaint.ToList();
			_launchRepaint.Clear();
			foreach (Action item4 in list)
			{
				try
				{
					item4();
				}
				catch (Exception ex2)
				{
					Diag.Silent("InstallHub.Launch", ex2);
				}
			}
		}));
	}

	private System.Windows.Controls.Button OpenAppButton(AppItem a, string target)
	{
		System.Windows.Controls.Button button = new System.Windows.Controls.Button();
		button.Content = L("Mở app", "Open app");
		button.Padding = new Thickness(12.0, 5.0, 12.0, 5.0);
		button.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		button.FontSize = 12.5;
		button.VerticalAlignment = VerticalAlignment.Center;
		button.ToolTip = L("Mở " + a.Name, "Open " + a.Name);
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		AutomationProperties.SetName(button, L("Mở " + a.Name, "Open " + a.Name));
		button.Click += (object _, RoutedEventArgs e) =>
		{
			e.Handled = true;
			if (!ShellLaunch.Open(target))
			{
				ForgetLaunch(a);
				AppDialog.Show(this, L("Không mở được " + a.Name + ". Hãy mở từ menu Start.", "Could not open " + a.Name + ". Open it from the Start menu."), L("Mở app", "Open app"), System.Windows.MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
		};
		return button;
	}

	internal static ResourceDictionary LookResources()
	{
		return WizardLook.Resources();
	}

	private static FrameworkElement Logo()
	{
		return (FrameworkElement)XamlReader.Parse("\r\n<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'\r\n        Width='38' Height='38' CornerRadius='8.5' Margin='0,0,10,0' VerticalAlignment='Center' SnapsToDevicePixels='True'\r\n        BorderThickness='1.5' BorderBrush='#38BDF8' ClipToBounds='True' Background='#0B2559'>\r\n  <Grid>\r\n    <Grid.RowDefinitions><RowDefinition Height='13'/><RowDefinition Height='1'/><RowDefinition Height='*'/></Grid.RowDefinitions>\r\n    <Border Grid.Row='0' CornerRadius='7,7,0,0' Background='#005FB8'>\r\n      <TextBlock Text='QA' FontSize='8.8' FontWeight='Black' Foreground='#FFFFFF' HorizontalAlignment='Left' VerticalAlignment='Center' Margin='4,-0.5,0,0'/>\r\n    </Border>\r\n    <Border Grid.Row='1' Background='#7DD3FC'/>\r\n    <TextBlock Grid.Row='2' Text='98' FontSize='17' FontWeight='Black' Foreground='#FFFFFF' HorizontalAlignment='Center' VerticalAlignment='Center' Margin='0,-1,0,0'/>\r\n    <Canvas Grid.RowSpan='3' Width='35' Height='35' HorizontalAlignment='Center' VerticalAlignment='Center' IsHitTestVisible='False'>\r\n      <Path Data='M28.2,1.2 L33.8,3.0 L33.3,8.2 C33.3,11.2 30.8,13.4 28.2,14.6 C25.6,13.4 23.1,11.2 23.1,8.2 L22.6,3.0 Z' Fill='#10B981' Stroke='#A7F3D0' StrokeThickness='0.9' StrokeLineJoin='Round'/>\r\n      <Path Data='M25.4,7.8 L27.4,9.8 L31.2,5.6' Stroke='#FFFFFF' StrokeThickness='1.6' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'/>\r\n    </Canvas>\r\n  </Grid>\r\n</Border>");
	}

	internal static Border SkeletonCard(double width, double height)
	{
		double num = Math.Max(0.0, width - 28.0 - 40.0 - 12.0);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(Block(num * 0.7, 14.0, 7.0, new Thickness(0.0, 0.0, 0.0, 8.0)));
		stackPanel.Children.Add(Block(num * 0.45, 11.0, 5.5, new Thickness(0.0)));
		DockPanel dockPanel = new DockPanel();
		Border element = Block(40.0, 40.0, 9.0, new Thickness(0.0, 0.0, 12.0, 0.0));
		DockPanel.SetDock(element, Dock.Left);
		dockPanel.Children.Add(element);
		dockPanel.Children.Add(stackPanel);
		Border border = new Border();
		border.Width = width;
		border.Height = height;
		border.CornerRadius = new CornerRadius(8.0);
		border.BorderThickness = new Thickness(1.0);
		border.Padding = new Thickness(14.0, 12.0, 14.0, 12.0);
		border.Child = dockPanel;
		border.IsHitTestVisible = false;
		border.Focusable = false;
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		return border;
		static Border Block(double w, double h, double r, Thickness m)
		{
			Border border2 = new Border();
			border2.Width = w;
			border2.Height = h;
			border2.CornerRadius = new CornerRadius(r);
			border2.Margin = m;
			border2.HorizontalAlignment = HorizontalAlignment.Left;
			border2.SetResourceReference(Border.BackgroundProperty, "LineBrush");
			return border2;
		}
	}

	private static string CategoryIcon(string key)
	{
		return AppIconMap.Category(key);
	}

	private AppItem HubItem(string id)
	{
		if (!string.IsNullOrEmpty(id))
		{
			return FlowAppItem(id);
		}
		return null;
	}

	private static string NewPcKey(AppItem a)
	{
		return FlowKey(a);
	}

	private static (string Vi, string En) Bi(string vi, string en)
	{
		return (Vi: vi, En: en);
	}

	private (string Vi, string En) NewPcBlockReason(AppItem a)
	{
		CatalogApp catalog = a.Catalog;
		switch (catalog?.Blocker)
		{
		case InstallBlocker.OsTooOld:
		{
			int build = Environment.OSVersion.Version.Build;
			return Bi($"cần Windows build {catalog.MinOsBuild} trở lên (máy này: build {build})", $"needs Windows build {catalog.MinOsBuild} or later (this PC: build {build})");
		}
		case InstallBlocker.WrongArch:
		{
			string text = AppCatalog.ArchName(SoftwareCenterService.MachineArch);
			return Bi("chỉ có bản " + catalog.Arches + ", máy này là " + text, "only " + catalog.Arches + " builds, this PC is " + text);
		}
		case InstallBlocker.ClientTooOld:
			return Bi("cần cập nhật CA05 lên bản mới hơn", "update CA05 to a newer version");
		default:
			return HubListLogic.Block(a.Remote, (object)catalog != null && catalog.ApprovedVersion.Length > 0, ApiSigner.UnixNow() >= (catalog?.ExpiresAt ?? 0), a.Direct, _hasWinget) switch
			{
				HubBlock.Expired => Bi("danh mục đã hết hạn — mở lại Cài phần mềm khi có mạng", "the catalog expired — reopen Install Software when online"), 
				HubBlock.OfficialOnly => Bi("CA05 chỉ mở trang chính thức cho phần mềm này — tải và cài từ nhà phát hành", "CA05 only opens the official website for this app — download and install it from the publisher"), 
				_ => Bi("danh mục chưa có bản được duyệt cài được trên máy này", "the catalog has no approved build that installs on this PC"), 
			};
		}
	}

	internal NewPcAppInfo NewPcApp(string id)
	{
		AppItem appItem = HubItem(id);
		if (appItem?.Catalog == null)
		{
			return null;
		}
		CatalogApp catalog = appItem.Catalog;
		(string, string) tuple = (appItem.CanInstall ? ("", "") : NewPcBlockReason(appItem));
		string id2 = NewPcKey(appItem);
		string nameVi = ((catalog.NameVi.Length > 0) ? catalog.NameVi : catalog.Name);
		string name = catalog.Name;
		string installed = appItem.Installed;
		string approvedVersion = catalog.ApprovedVersion;
		bool present = appItem.IsInstalled && !appItem.HasUpdate;
		bool hasUpdate = appItem.HasUpdate;
		bool canInstall = appItem.CanInstall;
		bool hasWinget = _hasWinget;
		bool direct = appItem.Direct;
		bool interactive = catalog.Interactive;
		ItemState state = appItem.State;
		bool busy = (uint)(state - 1) <= 1u;
		return new NewPcAppInfo(id2, nameVi, name, installed, approvedVersion, present, hasUpdate, canInstall, hasWinget, direct, interactive, busy, catalog.DirectPackage?.Publisher ?? "", (appItem.IsInstalled && !appItem.HasUpdate) ? appItem.Hold : HubListLogic.UpdateHold.None, appItem.HwMismatch ? catalog.HwVendor : null, appItem.Paused, tuple.Item1, tuple.Item2, _hasWinget && catalog.NextVersion != null, appItem.Package?.DescriptionVi ?? "", appItem.Package?.DescriptionEn ?? "");
	}

	internal NewPcAppDetail NewPcDetail(string id)
	{
		AppItem appItem = HubItem(id);
		if (appItem?.Catalog == null)
		{
			return null;
		}
		InstallSourceKind installSourceKind = SourceOf(appItem);
		string sourceVi;
		string sourceEn;
		if (installSourceKind != InstallSourceKind.None)
		{
			(sourceVi, sourceEn) = InstallSourceText.Label(installSourceKind);
		}
		else
		{
			sourceVi = "";
			sourceEn = "";
		}
		return new NewPcAppDetail(appItem.Publisher ?? "", appItem.Category ?? "", Description(appItem), sourceVi, sourceEn, (appItem.Package != null) ? SoftwareCenterText.License(appItem.Package.License) : "", V(appItem.Catalog.ApprovedVersion ?? ""), appItem.Catalog.ApprovedArchitecture ?? "", appItem.Id ?? "", (appItem.Site ?? "").Length > 0);
	}

	internal void NewPcOpenSite(string id)
	{
		AppItem appItem = HubItem(id);
		if (appItem != null && (appItem.Site ?? "").Length > 0)
		{
			OpenSite(appItem);
		}
	}

	internal List<NewPcFound> NewPcSearch(string q, Action onReady)
	{
		List<NewPcFound> list = new List<NewPcFound>();
		q = (q ?? "").Trim();
		if (q.Length == 0)
		{
			return list;
		}
		List<string> queries = MultiIntent.Queries(q);
		AiResult ai = null;
		try
		{
			ai = SemanticSearchService.Instance.ResultAll("hub.catalog", queries, onReady);
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.search.ai", ex);
		}
		List<AppItem> list2 = _apps.Where((AppItem a) => a.Catalog != null && a.CanInstall && !a.Paused && a.Catalog.Blocker == InstallBlocker.None).ToList();
		HashSet<AppItem> hashSet = new HashSet<AppItem>(list2.Where(Text));
		foreach (AppItem item in SemanticRank.Blend(list2, hashSet.Contains, Tier, Score, Hit, ai != null))
		{
			list.Add(new NewPcFound(NewPcKey(item), item.CategoryVi ?? "", item.CategoryEn ?? "", !hashSet.Contains(item)));
		}
		return list;
		bool Hit(AppItem a)
		{
			return SemanticRank.AiOrder(ai?.Hits, AiKey(a)) != int.MaxValue;
		}
		float Score(AppItem a)
		{
			if (ai == null || !ai.Scores.TryGetValue(AiKey(a), out var value))
			{
				return float.NaN;
			}
			return value;
		}
		bool Text(AppItem a)
		{
			return queries.Any((string x) => TextMatch(a, x));
		}
		int Tier(AppItem a)
		{
			return queries.Min((string x) =>
			{
				string[] names = new string[3]
				{
					a.Name,
					a.Catalog?.Name,
					a.Catalog?.NameVi
				};
				string idPublisher = a.Id + " " + a.Publisher;
				InlineArray3<string> buffer = default;
				buffer[0] = a.CategoryVi;
				buffer[1] = a.CategoryEn;
				buffer[2] = a.Site;
				return HubSearchRank.Rank(x, names, idPublisher, string.Join(" ", (ReadOnlySpan<string?>)buffer), a.Package?.DescriptionVi + " · " + a.Package?.DescriptionEn);
			});
		}
	}

	internal bool NewPcInstalling(string id)
	{
		AppItem running = _running;
		if (running != null && running.State == ItemState.Running && !running.Remove)
		{
			return string.Equals(NewPcKey(running), id, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	internal bool NewPcDialogHint(string id)
	{
		if (NewPcInstalling(id))
		{
			return _running.DialogHint;
		}
		return false;
	}

	internal bool NewPcEndInstaller(string id)
	{
		if (!NewPcInstalling(id))
		{
			return false;
		}
		_newPcEndId = id;
		Diag.Log("InstallHub", "Info", "newpc: ket thuc trinh cai " + id);
		StopCurrent();
		return true;
	}

	internal static ImageSource NewPcBundledIcon(string id)
	{
		return AppIconFetcher.Bundled(id);
	}

	internal ImageSource NewPcCachedIcon(string id)
	{
		return HubItem(id)?.Icon;
	}

	internal async Task<ImageSource> NewPcLocalIconAsync(string id)
	{
		AppItem appItem = HubItem(id);
		if (appItem?.Icon != null)
		{
			return appItem.Icon;
		}
		ImageSource imageSource = AppIconFetcher.Bundled(id ?? "");
		if (imageSource == null && appItem?.Catalog != null)
		{
			imageSource = await AppIconFetcher.FromCatalogCacheAsync(appItem.Catalog.IconUrl, 1L);
		}
		return imageSource;
	}

	internal async Task<ImageSource> NewPcIconAsync(string id)
	{
		AppItem a = HubItem(id);
		if (a == null)
		{
			return null;
		}
		AppItem appItem = a;
		ImageSource imageSource = await (appItem.IconTask ?? (appItem.IconTask = FetchIcon(a)));
		if (imageSource != null)
		{
			appItem = a;
			if (appItem.Icon == null)
			{
				appItem.Icon = imageSource;
			}
		}
		return imageSource;
	}

	internal FrameworkElement NewPcTermsCard(string id, Action onRead)
	{
		AppItem appItem = HubItem(id);
		if (appItem?.Catalog == null)
		{
			return null;
		}
		var (result, body, status) = TermsCard(appItem);
		FillTermsFor(appItem, body, status, onRead, storeNotice: true);
		return result;
	}

	internal bool NewPcTermsPending(IEnumerable<string> ids)
	{
		return TermsPending(from a in ids.Select(HubItem)
			where a != null
			select a);
	}

	internal string NewPcSignature(IEnumerable<string> ids)
	{
		return Signature(from a in ids.Select(HubItem)
			where a != null
			select a);
	}

	internal async Task<NewPcResult> NewPcInstallAsync(string id, string approvedSeen, IProgress<string> log, CancellationToken ct)
	{
		AppItem a = HubItem(id);
		if (a?.Catalog == null)
		{
			return new NewPcResult(NewPcState.Unsupported, "Không có trong danh mục đã duyệt.", "Not in the approved catalog.");
		}
		if (!string.Equals(a.Catalog.ApprovedVersion, approvedSeen ?? "", StringComparison.OrdinalIgnoreCase))
		{
			return new NewPcResult(NewPcState.NeedsAction, $"Danh mục đã đổi bản được duyệt ({approvedSeen} → {a.Catalog.ApprovedVersion}). Mở lại để xem kế hoạch mới.", $"The catalog changed the approved version ({approvedSeen} → {a.Catalog.ApprovedVersion}). Reopen to review the new plan.");
		}
		ItemState state = a.State;
		if ((uint)(state - 1) <= 1u)
		{
			return new NewPcResult(NewPcState.NeedsAction, "Gói đang trong hàng đợi của Cài phần mềm.", "The package is already in the Install Software queue.");
		}
		NewPcResult? newPcResult = NewPcHiddenResult(a);
		if (newPcResult.HasValue)
		{
			return newPcResult.GetValueOrDefault();
		}
		if (!a.Selectable)
		{
			return new NewPcResult(NewPcState.Unsupported, "Không cài được trên máy này (danh mục hết hạn hoặc thiếu winget).", "Can't install on this PC (catalog expired or winget missing).");
		}
		if (ct.IsCancellationRequested)
		{
			return new NewPcResult(NewPcState.Skipped, "Đã hủy trước khi bắt đầu.", "Cancelled before starting.");
		}
		a.Reinstall = HubQueueLogic.IsReinstall(a.IsInstalled, a.HasUpdate);
		if (_running == null && _queue.Count == 0)
		{
			_queueTotal = 0;
			_queueDone = 0;
			_batch.Clear();
		}
		a.Selected = false;
		a.Remove = false;
		if (string.Equals(_newPcEndId, NewPcKey(a), StringComparison.OrdinalIgnoreCase))
		{
			_newPcEndId = null;
		}
		a.Action = ((a.HasUpdate && !a.Reinstall) ? WingetAction.Upgrade : WingetAction.Install);
		a.State = ItemState.Queued;
		a.Result = "";
		a.Progress = default;
		a.VerifyReboot = false;
		_queue.Enqueue(a);
		_queueTotal++;
		JobQueued(a);
		if (!_batch.Contains(a))
		{
			_batch.Add(a);
		}
		AntivirusToEnd();
		RenderStates();
		UpdateOverall();
		TaskCompletionSource left = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		bool cancelledQueued = false;
		ItemLeftQueue += OnLeft;
		try
		{
			using (ct.Register(() =>
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					if (a.State == ItemState.Queued)
					{
						cancelledQueued = true;
						a.State = ItemState.Idle;
						_queueTotal--;
						_batch.Remove(a);
						JobFinish(a);
						RenderStates();
						UpdateOverall();
					}
				}));
			}))
			{
				if (_running == null)
				{
					RunQueue();
				}
				log?.Report(a.Name);
				await left.Task;
			}
		}
		finally
		{
			ItemLeftQueue -= OnLeft;
		}
		if (cancelledQueued)
		{
			return new NewPcResult(NewPcState.Skipped, "Đã hủy trước khi bắt đầu.", "Cancelled before starting.");
		}
		bool flag = string.Equals(_newPcEndId, NewPcKey(a), StringComparison.OrdinalIgnoreCase);
		if (flag)
		{
			_newPcEndId = null;
		}
		if (flag && (a.State != ItemState.Done || !a.ResultOk))
		{
			return new NewPcResult(NewPcState.Skipped, "Đã dừng theo yêu cầu — trình cài đã được kết thúc.", "Stopped on request — the installer was ended.");
		}
		state = a.State;
		if ((uint)(state - 3) > 1u)
		{
			return new NewPcResult(NewPcState.Skipped, "Hàng đợi đã dừng.", "The queue was stopped.");
		}
		string msg = a.Result ?? "";
		if (a.State == ItemState.Done && a.ResultOk && a.ExitCode == 1638)
		{
			return new NewPcResult(NewPcState.Present, "Đã có sẵn (máy đã có bản mới hơn)", "Already present (a newer version is installed)");
		}
		if (a.State == ItemState.Done && a.ResultOk && !a.VerifyReboot && HubWorkLogic.AlreadyPresentExit(a.ExitCode))
		{
			return BiResult(NewPcState.Present, msg);
		}
		if (a.State == ItemState.Done && a.ResultOk)
		{
			return BiResult(a.VerifyReboot ? NewPcState.NeedsReboot : NewPcState.Success, msg);
		}
		if (a.State == ItemState.Failed && HubListLogic.IsCancelExit(a.ExitCode))
		{
			return new NewPcResult(NewPcState.NeedsAction, "Đã hủy hộp thoại quyền quản trị (UAC) hoặc trình cài.", "The administrator prompt (UAC) or the installer was cancelled.");
		}
		return BiResult(NewPcState.Failed, msg);
		void OnLeft(AppItem x)
		{
			if (x == a)
			{
				left.TrySetResult();
			}
		}
	}

	private static NewPcResult BiResult(NewPcState s, string msg)
	{
		bool isEnglish = LanguageManager.IsEnglish;
		string reasonVi = (isEnglish ? LanguageManager.Translate(msg, toEnglish: false) : msg);
		string reasonEn = (isEnglish ? msg : LanguageManager.Translate(msg, toEnglish: true));
		return new NewPcResult(s, reasonVi, reasonEn);
	}

	private void RenderNewPcPage()
	{
		_pageTitle.Text = PageTitle(L("Thiết lập máy mới", "New PC setup"));
		_pageSub.Text = NewPcSetupPanel.MachineLine();
		ClearGrid();
		if (_newPc == null && _apps.Count > 0)
		{
			ShowNewPcPage(on: true);
		}
		if (_newPc == null && !_newPcBuildQueued)
		{
			_emptyText.Text = (_loading ? L("Đang tải danh mục phần mềm đã duyệt…", "Loading the approved software catalog…") : L("Danh mục chưa có bộ phần mềm cho Win mới (cần kết nối mạng để tải danh mục).", "The catalog has no new-PC app set yet (an internet connection is needed to load the catalog)."));
			_emptyBox.Visibility = Visibility.Visible;
			System.Windows.Controls.Button btnStore = _btnStore;
			System.Windows.Controls.Button btnClearSearch = _btnClearSearch;
			Visibility visibility = (_btnSearchAll.Visibility = Visibility.Collapsed);
			Visibility visibility3 = (btnClearSearch.Visibility = visibility);
			btnStore.Visibility = visibility3;
			_btnRetryLoad.Visibility = (_loading ? Visibility.Collapsed : Visibility.Visible);
		}
		RenderStates();
	}

	private void TrackCurrent()
	{
		Current = this;
		ProfileService.DirectSha256 = (string id) => HubItem(id)?.Catalog?.DirectVersion?.Sha256 ?? "";
		Closed += (object? _, EventArgs __) =>
		{
			if (Current == this)
			{
				Current = null;
			}
		};
		Closed += (object? _, EventArgs __) =>
		{
			_newPc?.HostClosed();
		};
	}

	private void NewPcHubReady()
	{
		_newPc?.RefreshHubApps();
	}

	private void OpenNewPcIfRequested()
	{
		if (_openNewPcWhenReady)
		{
			_openNewPcWhenReady = false;
			Dispatcher.BeginInvoke(new Action(OneClickNewPc));
		}
	}

	internal void GoNav(string key)
	{
		if (_nav.ItemsSource is List<NavEntry> source)
		{
			NavEntry navEntry = source.FirstOrDefault((NavEntry n) => !n.Header && n.Key == key);
			if (navEntry != null)
			{
				_nav.SelectedItem = navEntry;
			}
		}
	}

	private bool CanNewPc(bool tell)
	{
		if (NewPcPlan.Enterable(_apps.Count, _loading))
		{
			return true;
		}
		if (tell)
		{
			AppDialog.Show(this, L("Danh mục chưa có bộ phần mềm cho Win mới (cần kết nối mạng để tải danh mục).", "The catalog has no new-PC app set yet (an internet connection is needed to load the catalog)."), Title, System.Windows.MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
		return false;
	}

	private void EnsureNewPc()
	{
		if (_newPc == null)
		{
			NewPcSetupPanel newPcSetupPanel = new NewPcSetupPanel(this);
			WireNewPc(newPcSetupPanel);
			Grid.SetRow(newPcSetupPanel, 0);
			Grid.SetRowSpan(newPcSetupPanel, 2);
			_cardsHost.Children.Add(newPcSetupPanel);
			_newPc = newPcSetupPanel;
		}
	}

	private void ShowNewPcPage(bool on)
	{
		if (on && _apps.Count > 0 && _newPc == null)
		{
			QueueNewPcBuild();
		}
		if (!on)
		{
			ShowNewPcWait(on: false);
		}
		if (_newPc != null)
		{
			_newPc.Visibility = ((!on) ? Visibility.Collapsed : Visibility.Visible);
		}
		_newPcPlanHost.Child = ((!on) ? null : _newPc?.SidePlan);
		_dockSel.Visibility = (on ? Visibility.Collapsed : Visibility.Visible);
		if (_footer != null)
		{
			_footer.Visibility = (on ? Visibility.Collapsed : Visibility.Visible);
		}
		if (on)
		{
			ScrollViewer cardsScroll = _cardsScroll;
			Visibility visibility = (_emptyBox.Visibility = Visibility.Collapsed);
			cardsScroll.Visibility = visibility;
		}
	}

	private void ShowNewPcWait(bool on)
	{
		if (!on)
		{
			if (_newPcWait != null)
			{
				_newPcWait.Visibility = Visibility.Collapsed;
			}
			return;
		}
		if (_newPcWait == null)
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = L("Đang chuẩn bị Thiết lập máy mới…", "Preparing New PC setup…"),
				FontSize = 15.0,
				HorizontalAlignment = HorizontalAlignment.Center
			};
			textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextMutedBrush");
			_newPcWait = new Border
			{
				Child = textBlock,
				VerticalAlignment = VerticalAlignment.Top,
				Margin = new Thickness(24.0, 48.0, 24.0, 0.0)
			};
			Grid.SetRow(_newPcWait, 0);
			Grid.SetRowSpan(_newPcWait, 2);
			_cardsHost.Children.Add(_newPcWait);
		}
		_newPcWait.Visibility = Visibility.Visible;
	}

	private void QueueNewPcBuild()
	{
		ShowNewPcWait(on: true);
		if (_newPcBuildQueued)
		{
			return;
		}
		_newPcBuildQueued = true;
		Dispatcher.BeginInvoke((Action)(() =>
		{
			_newPcBuildQueued = false;
			ShowNewPcWait(on: false);
			if (_newPc == null && IsNewPc && _apps.Count != 0)
			{
				Stopwatch stopwatch = Stopwatch.StartNew();
				EnsureNewPc();
				Diag.Log("NewPc.open", "Info", $"build {stopwatch.ElapsedMilliseconds} ms");
				ShowNewPcPage(on: true);
				RenderStates();
				_newPc?.TakePendingProfile();
			}
		}), DispatcherPriority.Background);
	}

	internal static bool OpenNewPcSetup(Window owner)
	{
		InstallHubWindow current = Current;
		if (current != null && current.IsLoaded && ShowExisting())
		{
			current.OneClickNewPc();
			return current.IsNewPc;
		}
		if (!ShopLicenseUi.EnsureAllowed(owner, "tools.page.repair"))
		{
			return false;
		}
		try
		{
			current = new InstallHubWindow(owner)
			{
				_openNewPcWhenReady = true
			};
			current.Show();
			return true;
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Error", "open-newpc", ex);
			AppDialog.Show(owner, L("Không mở được Thiết lập máy mới do lỗi ngoài dự kiến — chi tiết đã ghi vào nhật ký chẩn đoán.", "Could not open New PC Setup due to an unexpected error — details were written to the diagnostic log."), "CA05", System.Windows.MessageBoxButton.OK, MessageBoxImage.Hand);
			return false;
		}
	}

	private void WireNewPc(NewPcSetupPanel w)
	{
		w.OpenToolsRequested += (string tag) =>
		{
			try
			{
				ToolsWindow.ShowSingle(this, tag);
			}
			catch (Exception ex)
			{
				Diag.Log("InstallHub", "Warn", "open-tools " + tag, ex);
			}
		};
		w.CatalogEntries = () => (from a in _apps
			where a.Catalog != null
			select (NewPcKey(a), CategoryVi: a.CategoryVi, CategoryEn: a.CategoryEn)).ToList();
	}

	private string PolicyKey(AppItem a)
	{
		return AutoUpdatePolicy.KeyOf(a.Id, a.Package?.Slug);
	}

	private PinKind PinOf(AppItem a)
	{
		if (a.Direct || string.IsNullOrEmpty(a.Id) || !_auPins.TryGetValue(a.Id, out var value))
		{
			return PinKind.None;
		}
		return value.Kind;
	}

	private bool PinIsExternal(AppItem a)
	{
		PinKind pinKind = PinOf(a);
		if (pinKind != PinKind.None)
		{
			if (_au.OwnedPins.TryGetValue(a.Id ?? "", out var value))
			{
				return value != pinKind;
			}
			return true;
		}
		return false;
	}

	private AppPolicy PolicyOf(AppItem a)
	{
		string text = PolicyKey(a);
		SoftwareCategory category = _catalogModel?.Categories.FirstOrDefault((SoftwareCategory c) => c.Slug == a.CategoryKey);
		AppPolicy fallback = AutoUpdatePolicy.DefaultFor(a.Package, category, a.Catalog?.Interactive ?? false);
		AppPolicy value;
		return AutoUpdatePolicy.Effective((text.Length > 0 && _au.Policies.TryGetValue(text, out value)) ? new AppPolicy?(value) : ((AppPolicy?)null), fallback, PinOf(a), !PinIsExternal(a));
	}

	private static string PolicyName(AppPolicy p)
	{
		return p switch
		{
			AppPolicy.Auto => L("Tự động cập nhật", "Update automatically"), 
			AppPolicy.Ask => L("Báo tôi duyệt", "Ask me first"), 
			_ => L("Không bao giờ (ghim phiên bản)", "Never (pin this version)"), 
		};
	}

	private System.Windows.Controls.TextBlock PolicyTag(AppItem a)
	{
		System.Windows.Controls.TextBlock textBlock = Muted(new System.Windows.Controls.TextBlock
		{
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed
		});
		_policyTag[a] = textBlock;
		PaintPolicy(a);
		return textBlock;
	}

	private void PaintPolicy(AppItem a)
	{
		if (_policyTag.TryGetValue(a, out var value))
		{
			if (!a.IsInstalled || PolicyKey(a).Length == 0)
			{
				value.Visibility = Visibility.Collapsed;
				return;
			}
			AppPolicy appPolicy = PolicyOf(a);
			System.Windows.Controls.TextBlock textBlock = value;
			textBlock.Text = appPolicy switch
			{
				AppPolicy.Auto => L("⟳ Tự động cập nhật", "⟳ Auto-update"), 
				AppPolicy.Ask => L("\ud83d\udd14 Báo tôi duyệt", "\ud83d\udd14 Ask me first"), 
				_ => L("\ud83d\udccc Ghim phiên bản", "\ud83d\udccc Version pinned"), 
			};
			value.ToolTip = (PinIsExternal(a) ? L("Ghim bằng winget đặt ngoài CA05 — CA05 tôn trọng, không tự gỡ.", "Pinned with winget outside CA05 — CA05 respects it and never removes it.") : L("Chính sách cập nhật nền của ứng dụng này (chuột phải để đổi).", "Background update policy for this app (right-click to change)."));
			value.Visibility = Visibility.Visible;
		}
	}

	private void AddPolicyMenu(ContextMenu m, AppItem a)
	{
		if (PolicyKey(a).Length == 0 || !a.Remote)
		{
			return;
		}
		System.Windows.Controls.MenuItem menuItem = new System.Windows.Controls.MenuItem
		{
			Header = L("Chính sách cập nhật", "Update policy")
		};
		AppPolicy appPolicy = PolicyOf(a);
		AppPolicy[] array = new AppPolicy[3]
		{
			AppPolicy.Auto,
			AppPolicy.Ask,
			AppPolicy.Never
		};
		foreach (AppPolicy p in array)
		{
			System.Windows.Controls.MenuItem menuItem2 = new System.Windows.Controls.MenuItem
			{
				Header = PolicyName(p),
				IsCheckable = true,
				IsChecked = (appPolicy == p)
			};
			menuItem2.Click += async (object _, RoutedEventArgs __) =>
			{
				await SetPolicy(a, p);
			};
			menuItem.Items.Add(menuItem2);
		}
		m.Items.Add(menuItem);
	}

	private async Task SetPolicy(AppItem a, AppPolicy p)
	{
		string key = PolicyKey(a);
		if (key.Length == 0)
		{
			return;
		}
		try
		{
			_au = await Task.Run(() => AutoUpdateService.Update((AutoUpdateStore s) =>
			{
				s.Policies[key] = p;
				if (p != AppPolicy.Ask)
				{
					s.RemovePending(key);
				}
			}));
			HubPrefs?.Set(HubPolicyPref.Key(key), HubPolicyPref.ToText(p));
			if (!a.Direct && _hasWinget && !string.IsNullOrEmpty(a.Id))
			{
				string id = a.Id;
				(bool, bool) tuple = await Task.Run(() => AutoUpdateService.SyncPin(id, p));
				bool ok = tuple.Item1;
				bool kept = tuple.Item2;
				_au = await Task.Run((Func<AutoUpdateStore>)AutoUpdateService.LoadStore);
				(List<WingetPin>, bool) tuple2 = await Task.Run((Func<(List<WingetPin>, bool)>)AutoUpdateService.PinList);
				var (pins, _) = tuple2;
				if (tuple2.Item2)
				{
					_auPins = AutoUpdatePolicy.IndexPins(pins);
				}
				if (kept)
				{
					AppDialog.Show(this, L("Ứng dụng này đang được ghim bằng winget từ ngoài CA05. CA05 không gỡ hay thay ghim đó; chính sách hiệu lực vẫn theo ghim cho tới khi bạn tự gỡ ghim trong winget.", "This app is pinned with winget outside CA05. CA05 does not remove or replace that pin; it stays in effect until you remove it in winget yourself."), Title, System.Windows.MessageBoxButton.OK, MessageBoxImage.Asterisk);
				}
				else if (!ok)
				{
					AppDialog.Show(this, L("Đã lưu chính sách nhưng chưa đồng bộ được ghim của winget (chi tiết trong nhật ký chẩn đoán).", "The policy is saved, but the winget pin could not be synced (details in the diagnostic log)."), Title, System.Windows.MessageBoxButton.OK, MessageBoxImage.Exclamation);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Warn", "doi chinh sach " + key, ex);
		}
		PaintCard(a);
		PaintPending();
	}

	private Border BuildPendingBar()
	{
		_pendingText = new System.Windows.Controls.TextBlock
		{
			FontSize = 13.0,
			TextWrapping = TextWrapping.Wrap,
			VerticalAlignment = VerticalAlignment.Center
		};
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Chọn để cập nhật", "Select to update"),
			Padding = new Thickness(14.0, 5.0, 14.0, 5.0),
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		button.ToolTip = L("Chọn sẵn các ứng dụng chờ duyệt. Bạn vẫn đọc điều khoản, tick đồng ý rồi bấm Cập nhật như bình thường.", "Pre-selects the apps waiting for approval. You still read the terms, tick to accept, then press Update as usual.");
		button.Click += (object _, RoutedEventArgs __) =>
		{
			ApprovePending();
		};
		System.Windows.Controls.Button button2 = new System.Windows.Controls.Button
		{
			Content = L("Bỏ qua lần này", "Skip this time"),
			Padding = new Thickness(14.0, 5.0, 14.0, 5.0),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		button2.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		button2.Click += async (object _, RoutedEventArgs __) =>
		{
			int count = PendingApps().Count;
			if (count != 0 && AppDialog.Show(this, L($"Bỏ qua {count} bản cập nhật đang chờ duyệt? Các ứng dụng này sẽ không còn trong thanh Chờ duyệt cho tới khi phiên nền phát hiện bản mới hơn.", $"Skip {count} updates waiting for approval? These apps leave the approval bar until the background check finds a newer version."), L("Bỏ qua lần này", "Skip this time"), System.Windows.MessageBoxButton.YesNo, MessageBoxImage.Question) == System.Windows.MessageBoxResult.Yes)
			{
				try
				{
					_au = await Task.Run(() => AutoUpdateService.Update((AutoUpdateStore s) =>
					{
						s.Pending.Clear();
					}));
				}
				catch (Exception ex)
				{
					Diag.Log("InstallHub", "Warn", "bo qua cho duyet", ex);
				}
				PaintPending();
			}
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(button);
		stackPanel.Children.Add(button2);
		DockPanel dockPanel = new DockPanel();
		DockPanel.SetDock(stackPanel, Dock.Right);
		dockPanel.Children.Add(stackPanel);
		dockPanel.Children.Add(_pendingText);
		_pendingBar = new Border
		{
			Child = dockPanel,
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(14.0, 8.0, 10.0, 8.0),
			Margin = new Thickness(22.0, 0.0, 22.0, 10.0),
			BorderThickness = new Thickness(1.0),
			Visibility = Visibility.Collapsed
		};
		_pendingBar.SetResourceReference(Border.BackgroundProperty, "WarnBgBrush");
		_pendingBar.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		return _pendingBar;
	}

	private List<AppItem> PendingApps()
	{
		return (from p in _au.Pending
			select _apps.FirstOrDefault((AppItem a) => string.Equals(PolicyKey(a), p.Key, StringComparison.OrdinalIgnoreCase)) into a
			where a?.HasUpdate ?? false
			select a).Distinct().ToList();
	}

	private void PaintPending()
	{
		if (_pendingBar == null)
		{
			return;
		}
		List<AppItem> list = PendingApps();
		_pendingBar.Visibility = ((list.Count <= 0 || IsOffice || IsBrowserExt || IsNewPc || IsHistory || IsUninstall) ? Visibility.Collapsed : Visibility.Visible);
		if (list.Count != 0)
		{
			string value = string.Join(", ", from a in list.Take(4)
				select a.Name) + ((list.Count > 4) ? "…" : "");
			_pendingText.Text = L($"Chờ duyệt: {list.Count} bản cập nhật ({value})", $"Waiting for approval: {list.Count} updates ({value})");
		}
	}

	private void ApprovePending()
	{
		foreach (AppItem item in from a in PendingApps()
			where a.Selectable
			select a)
		{
			item.Selected = true;
		}
		RenderStates();
	}

	private async Task ReconcilePolicyPrefsAsync()
	{
		UserPrefs hubPrefs = HubPrefs;
		if (hubPrefs == null)
		{
			return;
		}
		List<(string Key, string Id, AppPolicy P)> pull = new List<(string, string, AppPolicy)>();
		foreach (AppItem app in _apps)
		{
			string key = PolicyKey(app);
			if (key.Length == 0 || pull.Any(((string Key, string Id, AppPolicy P) tuple3) => tuple3.Key == key))
			{
				continue;
			}
			string key2 = HubPolicyPref.Key(key);
			bool flag = _au.Policies.TryGetValue(key, out var value);
			AppPolicy? appPolicy = HubPolicyPref.FromText(hubPrefs.Get<string>(key2));
			if (appPolicy.HasValue)
			{
				AppPolicy valueOrDefault = appPolicy.GetValueOrDefault();
				if (!flag || value != valueOrDefault)
				{
					pull.Add((key, app.Direct ? "" : (app.Id ?? ""), valueOrDefault));
				}
			}
			else if (flag)
			{
				hubPrefs.Set(key2, HubPolicyPref.ToText(value));
			}
		}
		if (pull.Count == 0)
		{
			return;
		}
		_au = await Task.Run(() => AutoUpdateService.Update((AutoUpdateStore s) =>
		{
			foreach (var item in pull)
			{
				s.Policies[item.Key] = item.P;
				if (item.P != AppPolicy.Ask)
				{
					s.RemovePending(item.Key);
				}
			}
		}));
		if (!_hasWinget)
		{
			return;
		}
		foreach (var x in pull.Where(((string Key, string Id, AppPolicy P) tuple3) => tuple3.Id.Length > 0))
		{
			await Task.Run(() => AutoUpdateService.SyncPin(x.Id, x.P));
		}
		_au = await Task.Run((Func<AutoUpdateStore>)AutoUpdateService.LoadStore);
		(List<WingetPin>, bool) tuple = await Task.Run((Func<(List<WingetPin>, bool)>)AutoUpdateService.PinList);
		var (pins, _) = tuple;
		if (tuple.Item2)
		{
			_auPins = AutoUpdatePolicy.IndexPins(pins);
		}
	}

	private async Task LoadPoliciesAsync()
	{
		_ = 3;
		try
		{
			_au = await Task.Run((Func<AutoUpdateStore>)AutoUpdateService.LoadStore);
			if (_hasWinget)
			{
				(List<WingetPin>, bool) tuple = await Task.Run((Func<(List<WingetPin>, bool)>)AutoUpdateService.PinList);
				var (pins, _) = tuple;
				if (tuple.Item2)
				{
					_auPins = AutoUpdatePolicy.IndexPins(pins);
				}
			}
			List<string> stale = (from p in _au.Pending
				where _apps.Any((AppItem a) => string.Equals(PolicyKey(a), p.Key, StringComparison.OrdinalIgnoreCase) && a.IsInstalled && !a.HasUpdate)
				select p.Key).ToList();
			if (stale.Count > 0)
			{
				_au = await Task.Run(() => AutoUpdateService.Update((AutoUpdateStore s) =>
				{
					stale.ForEach(s.RemovePending);
				}));
			}
			await ReconcilePolicyPrefsAsync();
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Warn", "nap chinh sach cap nhat", ex);
		}
		foreach (AppItem item in _policyTag.Keys.ToList())
		{
			PaintPolicy(item);
		}
		PaintPending();
	}

	private bool PreCheckBatch(IReadOnlyList<AppItem> pick)
	{
		List<PreCheckIssue> list;
		try
		{
			List<string> procs = RunningProcessNames();
			PreCheckInput preCheckInput = new PreCheckInput(pick.Select((AppItem a) =>
			{
				string name = HubRound4Logic.RunningProbeName(a.Name, a.Catalog?.Name, procs);
				InstallerType type = a.Catalog?.DirectVersion?.Type ?? InstallerType.Winget;
				long valueOrDefault = (a.Catalog?.DirectVersion?.Size).GetValueOrDefault();
				CatalogApp catalog = a.Catalog;
				return new PreCheckItem(name, type, valueOrDefault, ((object)catalog != null && catalog.DirectVersion?.Type == InstallerType.Msi) || string.Equals(a.Catalog?.ApprovedScope, "machine", StringComparison.OrdinalIgnoreCase), a.IsInstalled);
			}).ToList(), FreeBytesAt(SoftwareCenterService.WorkRoot), ElevationService.IsElevated, PendingRebootReader.Read(), procs);
			list = InstallPreCheck.Run(preCheckInput);
			_rebootPendingMsi = preCheckInput.PendingReboot && preCheckInput.Items.Any((PreCheckItem i) => i.Type == InstallerType.Msi);
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Warn", "precheck", ex);
			return true;
		}
		foreach (PreCheckIssue item in list)
		{
			Diag.Log("InstallHub", "Info", $"precheck {item.Level} {item.Code}: {item.En}");
		}
		PreCheckIssue preCheckIssue = list.FirstOrDefault((PreCheckIssue i) => i.Level == PreCheckLevel.Block);
		if ((object)preCheckIssue != null)
		{
			AppDialog.Show(this, L(preCheckIssue.Vi, preCheckIssue.En), Title, System.Windows.MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return false;
		}
		List<PreCheckIssue> list2 = list.Where((PreCheckIssue i) => i.Level == PreCheckLevel.Warn).ToList();
		if (list2.Count == 0)
		{
			return true;
		}
		string text = string.Join("\n\n", list2.Select((PreCheckIssue i) => "• " + L(i.Vi, i.En)));
		return AppDialog.Show(this, text + "\n\n" + L("Vẫn cài đợt này?", "Install this batch anyway?"), Title, System.Windows.MessageBoxButton.YesNo, MessageBoxImage.Exclamation) == System.Windows.MessageBoxResult.Yes;
	}

	private static long? FreeBytesAt(string dir)
	{
		try
		{
			return new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(dir))).AvailableFreeSpace;
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static List<string> RunningProcessNames()
	{
		List<string> list = new List<string>();
		Process[] processes = Process.GetProcesses();
		foreach (Process process in processes)
		{
			try
			{
				list.Add(process.ProcessName);
			}
			catch (Exception)
			{
			}
			finally
			{
				process.Dispose();
			}
		}
		return list;
	}

	private static FlowKind KindOf(AppItem a)
	{
		if (!a.Direct || a.Remove)
		{
			CatalogApp catalog = a.Catalog;
			if ((object)catalog == null || !catalog.Store)
			{
				return FlowKind.Winget;
			}
			return FlowKind.Store;
		}
		return FlowKind.Direct;
	}

	private static string FlowKey(AppItem a)
	{
		return HubWorkLogic.FlowKey(a.Id, a.Package?.Slug ?? a.Catalog?.DirectPackage?.Slug ?? a.Catalog?.ApprovedWingetPackage?.Slug, a.Name);
	}

	private AppItem FlowAppItem(string key)
	{
		return AllItems().FirstOrDefault((AppItem a) => string.Equals(FlowKey(a), key, StringComparison.OrdinalIgnoreCase));
	}

	private async Task DownloadPhaseAsync()
	{
		List<AppItem> list = _queue.Where((AppItem x) => x.State == ItemState.Queued).ToList();
		if (NewPcFlow != null)
		{
			foreach (AppItem item in list)
			{
				if (NewPcFlow.Find(FlowKey(item)) == null)
				{
					NewPcFlow.Add(FlowKey(item), item.Name, KindOf(item));
				}
			}
			return;
		}
		_flow = new DownloadFirstPlan();
		foreach (AppItem item2 in list)
		{
			_flow.Add(FlowKey(item2), item2.Name, KindOf(item2));
		}
		if (_installer == null || !list.Any((AppItem x) => KindOf(x) == FlowKind.Direct))
		{
			_flow.Start();
			return;
		}
		if (_prefetchCts == null)
		{
			_prefetchCts = new CancellationTokenSource();
		}
		_downloadPhase = true;
		PaintProgress();
		try
		{
			await DownloadFirstPlan.DownloadAllAsync(_flow, (FlowItem fi, CancellationToken ct) => DownloadOneAsync(FlowAppItem(fi.Id), ct), FlowChanged, _prefetchCts.Token);
		}
		finally
		{
			_downloadPhase = false;
			PaintProgress();
		}
	}

	private async Task<DownloadFirstPlan.StepResult> DownloadOneAsync(AppItem a, CancellationToken ct)
	{
		if (a.State != ItemState.Queued && !_newPcDl.Contains(a))
		{
			return new DownloadFirstPlan.StepResult(FlowStatus.Cancelled, "Đã bỏ khỏi hàng đợi", "Removed from the queue");
		}
		if (IsPrefetched(a))
		{
			return new DownloadFirstPlan.StepResult(FlowStatus.Downloaded);
		}
		SoftwareInstallRequest req = DirectRequest(a);
		req.PrefetchOnly = true;
		Progress<SoftwareInstallProgress> prog = new Progress<SoftwareInstallProgress>((SoftwareInstallProgress p) =>
		{
			if ((a.State != ItemState.Queued && !_newPcDl.Contains(a)) || (DateTime.UtcNow - _flowNoteAt < TimeSpan.FromMilliseconds(400L) && p.Stage == SoftwareInstallStage.Downloading))
			{
				return;
			}
			_flowNoteAt = DateTime.UtcNow;
			AppItem appItem = a;
			string flowNote;
			if (p.Stage == SoftwareInstallStage.Downloading)
			{
				long? bytesTotal = p.BytesTotal;
				if (bytesTotal.HasValue)
				{
					long valueOrDefault = bytesTotal.GetValueOrDefault();
					if (valueOrDefault > 0)
					{
						flowNote = L("Đang tải · " + Size(p.BytesDone.GetValueOrDefault()) + " / " + Size(valueOrDefault), "Downloading · " + Size(p.BytesDone.GetValueOrDefault()) + " / " + Size(valueOrDefault));
						goto IL_010e;
					}
				}
			}
			flowNote = ((p.Stage == SoftwareInstallStage.Verifying) ? L("Đang kiểm tra tệp an toàn…", "Checking the file is safe…") : L("Đang tải…", "Downloading…"));
			goto IL_010e;
			IL_010e:
			appItem.FlowNote = flowNote;
			PaintProgress();
		});
		Stopwatch sw = Stopwatch.StartNew();
		SoftwareInstallResult r = await Task.Run(() => _installer.InstallAsync(req, prog, ct));
		Diag.Log("InstallHub", "Info", $"tai truoc: {a.Name} {r?.Error} {sw.ElapsedMilliseconds} ms");
		if (r == null)
		{
			var (vi, en) = LanguageManager.Both(() => RunErrorText);
			return new DownloadFirstPlan.StepResult(FlowStatus.DownloadFailed, vi, en);
		}
		if (r.Error == SoftwareInstallError.None)
		{
			_prefetched.Add(a);
			a.DownloadHost = DownloadSourceText.Host(r.UsedUrl);
			return new DownloadFirstPlan.StepResult(FlowStatus.Downloaded);
		}
		if (r.Error == SoftwareInstallError.UserCancelled)
		{
			throw new OperationCanceledException();
		}
		a.DirectError = r.Error;
		var (vi2, en2) = LanguageManager.Both(() => SoftwareCenterText.Error(r.Error));
		Diag.Log("InstallHub", "Warn", "tai truoc loi " + a.Name + " " + r.Error.ToString() + ": " + r.TechLog);
		return new DownloadFirstPlan.StepResult(FlowStatus.DownloadFailed, vi2, en2);
	}

	private bool IsPrefetched(AppItem a)
	{
		if (a != null)
		{
			return _prefetched.Contains(a);
		}
		return false;
	}

	private void FlowChanged(FlowItem fi)
	{
		AppItem appItem = FlowAppItem(fi.Id);
		if (appItem == null)
		{
			return;
		}
		switch (fi.Status)
		{
		case FlowStatus.Downloading:
			appItem.FlowNote = L("Đang tải…", "Downloading…");
			break;
		case FlowStatus.Downloaded:
			appItem.FlowNote = L("Đã tải và kiểm tra · chờ tới lượt cài", "Downloaded and verified · waiting to install");
			break;
		case FlowStatus.DownloadFailed:
			if (appItem.State == ItemState.Queued)
			{
				appItem.FlowNote = "";
				appItem.State = ItemState.Failed;
				appItem.ResultOk = false;
				appItem.SetResult(() => L("Tải lỗi: " + fi.ReasonVi, "Download failed: " + fi.ReasonEn));
				_queueDone++;
				JobFinish(appItem);
				PaintCard(appItem);
			}
			break;
		}
		PaintProgress();
	}

	private void FlowFinish(AppItem a)
	{
		a.FlowNote = "";
		_prefetched.Remove(a);
		DownloadFirstPlan flowNow = FlowNow;
		FlowItem flowItem = flowNow?.Find(FlowKey(a));
		if (flowItem == null || flowItem.Status == FlowStatus.DownloadFailed)
		{
			return;
		}
		bool flag = a.State == ItemState.Failed && HubListLogic.IsCancelExit(a.ExitCode);
		FlowStatus flowStatus = HubWorkLogic.FinalFlowStatus(a.State == ItemState.Done, a.State == ItemState.Failed, a.ResultOk, a.ExitCode);
		switch (flowStatus)
		{
		case FlowStatus.InstallFailed:
			flowNow.Set(flowItem, FlowStatus.InstallFailed, a.Result, a.Result);
			break;
		case FlowStatus.Cancelled:
			if (flag)
			{
				flowNow.MarkStopped(flowItem, "Đã dừng theo yêu cầu", "Stopped on request");
			}
			else
			{
				flowNow.Set(flowItem, FlowStatus.Cancelled, "Đã bỏ khỏi hàng đợi", "Removed from the queue");
			}
			break;
		default:
			flowNow.Set(flowItem, flowStatus);
			break;
		}
	}

	private void FlowAppend(AppItem item)
	{
		DownloadFirstPlan flowNow = FlowNow;
		if (item != null && flowNow != null)
		{
			HubWorkLogic.Requeue(flowNow, FlowKey(item), item.Name, KindOf(item));
			PaintProgress();
		}
	}

	internal async Task<DownloadFirstPlan.StepResult> NewPcDownloadAsync(string id, CancellationToken ct)
	{
		AppItem a = FlowAppItem(id);
		if (a?.Catalog == null || !a.Direct || _installer == null || !a.Selectable)
		{
			return new DownloadFirstPlan.StepResult(FlowStatus.Downloaded);
		}
		_newPcDl.Add(a);
		try
		{
			return await DownloadOneAsync(a, ct);
		}
		finally
		{
			_newPcDl.Remove(a);
			a.FlowNote = "";
		}
	}

	private void KickPrefetch()
	{
		if (_installer == null || !AppSettings.InstallParallelDownload)
		{
			return;
		}
		if (_prefetchCts == null)
		{
			_prefetchCts = new CancellationTokenSource();
		}
		CancellationToken ct = _prefetchCts.Token;
		foreach (AppItem a in _queue.Where((AppItem x) => x.State == ItemState.Queued && x.Direct && !x.Remove && !_prefetching.Contains(x) && !IsPrefetched(x)).Take(Math.Max(0, 3 - _prefetching.Count)).ToList())
		{
			_prefetching.Add(a);
			SoftwareInstallRequest req = DirectRequest(a);
			req.PrefetchOnly = true;
			string name = a.Name;
			Stopwatch sw = Stopwatch.StartNew();
			Diag.Log("InstallHub", "Info", $"tai san bat dau: {name} t={DateTime.Now:HH:mm:ss.fff}");
			Task.Run(() => _installer.InstallAsync(req, null, ct)).ContinueWith((Task<SoftwareInstallResult> t) =>
			{
				_prefetching.Remove(a);
				SoftwareInstallResult softwareInstallResult = ((t.Status == TaskStatus.RanToCompletion) ? t.Result : null);
				if (softwareInstallResult != null && softwareInstallResult.Error == SoftwareInstallError.None)
				{
					_prefetched.Add(a);
					a.DownloadHost = DownloadSourceText.Host(softwareInstallResult.UsedUrl);
				}
				Diag.Log("InstallHub", "Info", $"tai san xong: {name} {softwareInstallResult?.Error.ToString() ?? t.Status.ToString()} {sw.ElapsedMilliseconds} ms");
				if (!ct.IsCancellationRequested && AppsBusy)
				{
					KickPrefetch();
				}
			}, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.FromCurrentSynchronizationContext());
		}
	}

	private Border BuildProgressPanel()
	{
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
		for (int i = 0; i < 5; i++)
		{
			grid.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
		}
		_pIcon.Width = 32.0;
		_pIcon.Height = 32.0;
		_pIcon.CornerRadius = new CornerRadius(8.0);
		_pIcon.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
		_pIcon.VerticalAlignment = VerticalAlignment.Center;
		_pIcon.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
		_pBig.FontSize = 44.0;
		_pBig.FontWeight = FontWeights.Bold;
		_pBig.VerticalAlignment = VerticalAlignment.Center;
		_pBig.Margin = new Thickness(0.0, 0.0, 18.0, 0.0);
		_pBig.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubAccentTextBrush");
		grid.Children.Add(new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Children = 
			{
				(UIElement)_pBig,
				(UIElement)_pIcon
			}
		});
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		_pTitle.FontSize = 16.0;
		_pTitle.FontWeight = FontWeights.Bold;
		_pTitle.TextWrapping = TextWrapping.Wrap;
		stackPanel.Children.Add(_pTitle);
		_pSub.FontSize = 13.0;
		_pSub.Margin = new Thickness(0.0, 2.0, 0.0, 0.0);
		_pSub.TextWrapping = TextWrapping.Wrap;
		_pSub.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(_pSub);
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		_pPct.FontSize = 15.0;
		_pPct.FontWeight = FontWeights.SemiBold;
		_btnStop = _runWiz.Stop;
		_btnStop.ToolTip = L("Bỏ các ứng dụng đang chờ và dừng ứng dụng đang cài (đang tải thì hủy tải; trình cài đang chạy thì bị đóng hẳn). Trình cài bị dừng giữa chừng có thể để lại bản cài dở — kiểm tra lại hoặc cài lại sau.", "Drop the waiting apps and stop the app being installed (a download is cancelled; a running installer is closed). An installer stopped midway may leave a partial install — check again or reinstall later.");
		_runWiz.StopRequested += () =>
		{
			StopQueue();
		};
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		_btnRetry = new System.Windows.Controls.Button
		{
			Padding = new Thickness(12.0, 4.0, 12.0, 5.0),
			FontSize = 13.0,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Visibility = Visibility.Collapsed
		};
		_btnRetry.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		_btnRetry.ToolTip = L("Chọn lại mọi mục tải lỗi / cài lỗi — tick đồng ý rồi bấm Cài.", "Selects every item that failed to download or install again — tick to accept, then press Install.");
		_btnRetry.Click += (object _, RoutedEventArgs __) =>
		{
			foreach (AppItem item in _batch.Where(RetryCandidate))
			{
				item.Selected = true;
			}
			RenderStates();
			SetStep(HubStep.Review);
		};
		wrapPanel.Children.Add(_btnRetry);
		_btnDetail = new System.Windows.Controls.Button
		{
			Padding = new Thickness(12.0, 4.0, 12.0, 5.0),
			FontSize = 13.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		_btnDetail.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		_btnDetail.Click += (object _, RoutedEventArgs __) =>
		{
			_pDetailOpen = !_pDetailOpen;
			_pDetailUser = true;
			_batchSig = null;
			PaintProgress();
		};
		wrapPanel.Children.Add(_btnDetail);
		Grid.SetRow(wrapPanel, 3);
		Grid.SetColumnSpan(wrapPanel, 3);
		grid.Children.Add(wrapPanel);
		_pNotices.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
		_pNow.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(_pNotices);
		stackPanel2.Children.Add(_pNow);
		Grid.SetRow(stackPanel2, 2);
		Grid.SetColumnSpan(stackPanel2, 3);
		grid.Children.Add(stackPanel2);
		_pBar.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
		_pBar.Template = RoundBarTemplate();
		_pBar.SetResourceReference(Control.ForegroundProperty, "HubAccentBrush");
		_pBar.SetResourceReference(Control.BackgroundProperty, "LineBrush");
		AutomationProperties.SetName(_pBar, L("Tiến độ cả hàng đợi", "Overall queue progress"));
		Grid.SetRow(_pBar, 1);
		Grid.SetColumnSpan(_pBar, 3);
		grid.Children.Add(_pBar);
		_qList.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		_pScroll = new ScrollViewer
		{
			Content = _qList,
			VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		Grid.SetRow(_pScroll, 4);
		Grid.SetColumnSpan(_pScroll, 3);
		grid.Children.Add(_pScroll);
		_rebootBanner = BuildRebootBanner();
		Border border = Panel(new StackPanel
		{
			Children = 
			{
				(UIElement)_rebootBanner,
				(UIElement)_pAdminHost,
				(UIElement)grid
			}
		}, new Thickness(12.0, 0.0, 12.0, 12.0));
		border.Padding = new Thickness(20.0, 16.0, 20.0, 16.0);
		border.CornerRadius = new CornerRadius(16.0);
		border.Visibility = Visibility.Collapsed;
		return border;
	}

	private static (InstallerType? Type, string Scope, bool Store) ScopeKey(AppItem a)
	{
		CatalogApp catalogApp = a?.Catalog;
		if (catalogApp == null)
		{
			return (Type: null, Scope: "", Store: false);
		}
		if (catalogApp.DirectVersion != null)
		{
			InstallerType? item = catalogApp.DirectVersion.Type;
			string scope = catalogApp.DirectVersion.Scope;
			return (Type: item, Scope: (scope != null && scope.Length > 0) ? scope : catalogApp.ApprovedScope, Store: false);
		}
		return (Type: catalogApp.ApprovedWinget?.Type, Scope: catalogApp.ApprovedScope, Store: catalogApp.Store);
	}

	private void PaintAdminWarns()
	{
		bool isElevated = ElevationService.IsElevated;
		bool appsBusy = AppsBusy;
		int num = ((!isElevated) ? HubListLogic.MachineWideCount(Picked().Select(ScopeKey)) : 0);
		string text = (HubListLogic.ShowNotElevatedBatchWarn(isElevated, num) ? $"{num}:{appsBusy}" : "");
		if (text != _reviewAdminSig)
		{
			_reviewAdminSig = text;
			_reviewAdminHost.Content = ((text.Length > 0) ? AdminBatchWarn(num, appsBusy) : null);
			_reviewAdminHost.Visibility = ((text.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
		}
		int num2 = ((!isElevated) ? HubListLogic.MachineWideCount(_batch.Where((AppItem x) => !x.Remove).Select(ScopeKey)) : 0);
		string text2 = (HubListLogic.ShowNotElevatedBatchWarn(isElevated, num2) ? $"{num2}:{appsBusy}" : "");
		if (text2 != _pAdminSig)
		{
			_pAdminSig = text2;
			_pAdminHost.Content = ((text2.Length > 0) ? AdminBatchWarn(num2, appsBusy) : null);
			_pAdminHost.Visibility = ((text2.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private Border AdminBatchWarn(int n, bool busy)
	{
		(string Vi, string En) tuple = HubListLogic.NotElevatedBatchText(n);
		string item = tuple.Vi;
		string item2 = tuple.En;
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Mở lại bằng quyền quản trị", "Reopen as administrator"),
			Padding = new Thickness(12.0, 4.0, 12.0, 5.0),
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			IsEnabled = !busy
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		button.ToolTip = (busy ? L("Đang cài — chờ xong hoặc bấm “Dừng tất cả” rồi mới mở lại.", "Installing — wait for it to finish or press “Stop all” before reopening.") : L("Đóng CA05 và mở lại với quyền quản trị (Windows sẽ hỏi UAC). Các mục đã chọn cần chọn lại.", "Closes CA05 and reopens it as administrator (Windows will ask via UAC). You will need to select the apps again."));
		ToolTipService.SetShowOnDisabled(button, value: true);
		button.Click += (object _, RoutedEventArgs __) =>
		{
			RestartAsAdmin();
		};
		Border border = Notice(warn: true, "", L(item, item2), button);
		border.Margin = new Thickness(0.0, 0.0, 0.0, 10.0);
		return border;
	}

	private void RestartAsAdmin()
	{
		if (AppsBusy)
		{
			return;
		}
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
		}
		catch (Exception ex2)
		{
			Diag.Silent("InstallHub.Elevate", ex2);
		}
	}

	private static bool RetryCandidate(AppItem x)
	{
		if ((x.State == ItemState.Failed || (x.State == ItemState.Done && !x.ResultOk)) && x.Selectable && !x.Remove)
		{
			return !x.BgPending;
		}
		return false;
	}

	private void PaintProgress(bool done = false)
	{
		bool flag = _running != null || _queue.Count > 0;
		_progressBox.Visibility = ((_batch.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		_queue.Any((AppItem q) => q.State == ItemState.Queued);
		bool flag2 = _directCts != null || _wingetCts != null || _removeCts != null;
		_btnStop.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		_btnStop.IsEnabled = flag;
		bool appsBusy = flag || (_unWiz?.IsRunning ?? false);
		OfficeManagerWindow office = _office;
		bool flag3 = HubListLogic.Conflict(startingOffice: true, appsBusy, (office != null && office.IsBusy) || OfficeDeployService.IsOfficeBusy) == HubConflict.AppsBusy;
		_officeHost.IsEnabled = !flag3;
		_officeBusyNote.Visibility = ((!flag3) ? Visibility.Collapsed : Visibility.Visible);
		int num = Enumerable.Count(_batch, RetryCandidate);
		_btnRetry.Visibility = ((flag || num <= 0) ? Visibility.Collapsed : Visibility.Visible);
		_btnRetry.Content = L($"Thử lại các mục lỗi ({num})", $"Retry failed items ({num})");
		_pBar.Visibility = ((!flag && num > 0) ? Visibility.Collapsed : Visibility.Visible);
		string text = string.Join("|", _batch.Select((AppItem x) => $"{x.Id}:{x.State}:{x.ResultOk}:{x.Unverified}:{x.BgPending}:{x.Rechecking}:{x.Result}:{x.FlowNote}:{x.GateNote}")) + AppsBusy + done + _pDetailOpen + _downloadPhase;
		if (text != _batchSig)
		{
			_batchSig = text;
			PaintQueueList();
		}
		bool flag4 = !flag && _batch.Any((AppItem x) => x.State == ItemState.Done && x.VerifyReboot);
		_rebootBanner.Visibility = ((!flag4 || !(_rebootLaterSig != _batchSig)) ? Visibility.Collapsed : Visibility.Visible);
		bool flag5 = _batch.Count > 1 || _batch.Any((AppItem x) => x.State == ItemState.Failed || (x.State == ItemState.Done && !x.ResultOk));
		_btnDetail.Visibility = ((!flag5) ? Visibility.Collapsed : Visibility.Visible);
		_btnDetail.Content = (_pDetailOpen ? L("Thu gọn", "Collapse") : L($"Xem cả hàng đợi ({_batch.Count})", $"Show whole queue ({_batch.Count})"));
		((FrameworkElement)_btnDetail.Parent).Visibility = ((_btnRetry.Visibility != Visibility.Visible && _btnDetail.Visibility != Visibility.Visible) ? Visibility.Collapsed : Visibility.Visible);
		PaintDock();
		PaintRunHead(flag);
		PaintAdminWarns();
		PaintNotices(flag);
		PaintStatusBar();
		TickElapsed();
		DownloadFirstPlan flowForBatch = FlowForBatch;
		bool flag6 = _batch.Count > 0 && _batch.All((AppItem x) => x.Remove);
		if (done || !flag)
		{
			int value = Enumerable.Count(_batch, (AppItem a) => a.State == ItemState.Done && a.ResultOk);
			int num2 = Enumerable.Count(_batch, (AppItem a) => a.State == ItemState.Failed);
			int num3 = Enumerable.Count(_batch, (AppItem a) => a.State == ItemState.Done && !a.ResultOk && a.BgPending);
			int num4 = Enumerable.Count(_batch, (AppItem a) => a.State == ItemState.Done && !a.ResultOk) - num3;
			int num5 = Enumerable.Count(_batch, (AppItem a) => a.State == ItemState.Done && a.ResultOk && a.VerifyReboot);
			_pTitle.Text = ((flowForBatch != null && !flag6 && flowForBatch.Items.Count > 0) ? L(flowForBatch.Summary().Vi, flowForBatch.Summary().En) : (L($"Xong: {value} thành công", $"Done: {value} succeeded") + ((num2 > 0) ? L($", {num2} lỗi", $", {num2} failed") : "") + ((num4 > 0) ? L($", {num4} chưa xác minh", $", {num4} unverified") : "") + ((num3 > 0) ? L($", {num3} đang cài nền", $", {num3} installing in the background") : "")));
			System.Windows.Controls.TextBlock pSub = _pSub;
			string text2;
			if (num > 0)
			{
				text2 = L($"{num} ứng dụng chưa cài được. Bấm “Thử lại các mục lỗi”, hoặc xem lý do trên từng thẻ.", $"{num} apps could not be installed. Press “Retry failed items”, or see the reason on each card.");
			}
			else if (num2 + num4 != 0)
			{
				text2 = (flag6 ? L("Nguyên nhân và cách xử lý ghi ngay trong thẻ bên dưới. Xử lý xong, chọn lại ứng dụng đó rồi bấm Gỡ sạch.", "The reason and fix are in the cards below. After fixing, select the app again and press Uninstall.") : L("Nguyên nhân và cách xử lý ghi ngay trong thẻ bên dưới. Xử lý xong, chọn lại ứng dụng đó rồi bấm cài.", "The reason and fix are in the cards below. After fixing, select the app again and install."));
			}
			else
			{
				text2 = (_batch.All((AppItem a) => a.Remove) ? L("Đã gỡ xong. Kết quả từng ứng dụng ghi trên thẻ.", "Uninstall finished. Each app's result is on its card.") : L("Đã cài xong. Kết quả từng ứng dụng ghi trên thẻ.", "Installation finished. Each app's result is on its card.")) + ((num5 > 0) ? L($" {num5} ứng dụng cần khởi động lại máy.", $" {num5} apps need a restart.") : "") + ((num3 > 0) ? L($" {num3} ứng dụng đang tải / cài nền — CA05 tự kiểm lại mỗi phút.", $" {num3} apps are downloading / installing in the background — CA05 checks again every minute.") : "");
			}
			pSub.Text = text2;
			_pIcon.Visibility = Visibility.Visible;
			_pBig.Visibility = Visibility.Collapsed;
			bool flag7 = num2 + num4 + num3 == 0 && _batch.Count > 0;
			_progressBox.SetResourceReference(Border.BackgroundProperty, flag7 ? "HubOkPanelBg" : "HubCardBrush");
			_progressBox.SetResourceReference(Border.BorderBrushProperty, flag7 ? "HubOkPanelBorderBrush" : "HubCardBorderBrush");
			SetIcon(null, (num2 == 0) ? "OkBrush" : "WarnBrush");
			Animate(100.0);
			return;
		}
		AppItem running = _running;
		_pIcon.Visibility = Visibility.Collapsed;
		_pBig.Visibility = Visibility.Visible;
		_progressBox.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		_progressBox.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		var (text3, text4, to) = BusyHead();
		_pTitle.Text = text3;
		_pSub.Text = text4;
		Animate(to);
		if (running != null)
		{
			(string Step, double? Pct) tuple2 = RunStep(running);
			string item = tuple2.Step;
			double? item2 = tuple2.Pct;
			System.Windows.Controls.TextBlock pPct = _pPct;
			string text5;
			if (item2.HasValue)
			{
				double valueOrDefault = item2.GetValueOrDefault();
				text5 = $"{valueOrDefault:0}%";
			}
			else
			{
				text5 = "";
			}
			pPct.Text = text5;
			if (_qRunFor != running)
			{
				_batchSig = null;
				PaintQueueList();
			}
			if (_qRunFor == running)
			{
				_qRunStep.Text = item;
				_qRunPct.Text = _pPct.Text;
				_qRunBar.Visibility = ((!item2.HasValue) ? Visibility.Collapsed : Visibility.Visible);
				_qRunBar.Value = item2.GetValueOrDefault();
			}
		}
	}

	private (string Title, string Sub, double Frac) BusyHead()
	{
		int num = Math.Max(1, _queueTotal);
		int num2 = Enumerable.Count(_queue, (AppItem q) => q.State == ItemState.Queued);
		bool flag = _batch.Count > 0 && _batch.All((AppItem x) => x.Remove);
		DownloadFirstPlan flowForBatch = FlowForBatch;
		if (flowForBatch != null && !flag && flowForBatch.Items.Count > 0)
		{
			int downloadFailed = flowForBatch.DownloadFailed;
			string text = ((downloadFailed > 0) ? L($" · {downloadFailed} tải lỗi (xem thẻ đỏ)", $" · {downloadFailed} download failed (see red card)") : "");
			if (flowForBatch.Phase == FlowPhase.Downloading)
			{
				var (vi, en) = DownloadFirstPlan.DownloadPhaseText(flowForBatch.DownloadDone, flowForBatch.DownloadTotal, downloadFailed, flowForBatch.Items.Count, cardHint: true);
				return (Title: L("Đang tải", "Downloading"), Sub: L(vi, en), Frac: (double)flowForBatch.DownloadDone * 100.0 / (double)Math.Max(1, flowForBatch.DownloadTotal));
			}
			if (NewPcFlow != null && flowForBatch == NewPcFlow)
			{
				num2 = Math.Max(num2, flowForBatch.PendingInstall);
			}
			var (vi2, en2) = flowForBatch.InstallLine(num2);
			return (Title: L("Đang cài đặt", "Installing"), Sub: L(vi2, en2) + text, Frac: (double)flowForBatch.InstallProcessed * 100.0 / (double)Math.Max(1, flowForBatch.InstallTotal));
		}
		bool flag2 = _running != null && _running.Progress.Phase == WingetPhase.Downloading;
		string item;
		if (flag)
		{
			item = L("Đang gỡ", "Uninstalling");
		}
		else
		{
			item = (flag2 ? L("Đang tải", "Downloading") : L("Đang cài đặt", "Installing"));
		}
		return (Title: item, Sub: L($"Xong {_queueDone}/{num} · {num2} đang chờ", $"{_queueDone}/{num} done · {num2} waiting"), Frac: (double)_queueDone * 100.0 / (double)num);
	}

	private (string Step, double? Pct) RunStep(AppItem a)
	{
		if (a.GateNote.Length > 0)
		{
			return (Step: a.GateNote, Pct: null);
		}
		if (a.Uninstalling)
		{
			return (Step: L("Gỡ im lặng trước; nếu hiện cửa sổ trình gỡ, hãy làm theo cửa sổ đó", "Silent uninstall first; if an uninstaller window appears, follow it"), Pct: null);
		}
		WingetProgress progress = a.Progress;
		UpdateSpeed(a, progress);
		bool flag = a.Catalog?.Store ?? false;
		string text;
		if (progress.Phase == WingetPhase.Downloading && progress.BytesTotal > 0)
		{
			text = L("Đang tải · " + Size(progress.BytesDone) + " / " + Size(progress.BytesTotal), "Downloading · " + Size(progress.BytesDone) + " / " + Size(progress.BytesTotal));
			if (_bps > 1024.0)
			{
				text += L(" · " + Size((long)_bps) + "/giây", " · " + Size((long)_bps) + "/s");
				double num = (double)(progress.BytesTotal - progress.BytesDone) / _bps;
				if (num >= 1.0)
				{
					text += L(" · còn khoảng " + Eta(num), " · about " + Eta(num) + " left");
				}
			}
		}
		else if (a.Direct && progress.Phase == WingetPhase.Installing && a.DirectDetail.Length > 0)
		{
			text = a.DirectDetail;
		}
		else
		{
			if (a.Direct && progress.Phase == WingetPhase.Preparing)
			{
				SoftwareInstallStage? directStage = a.DirectStage;
				if (directStage.HasValue && directStage == SoftwareInstallStage.Verifying)
				{
					text = L("Đang kiểm tra tệp an toàn…", "Checking the file is safe…");
					goto IL_02ff;
				}
			}
			if (a.Direct)
			{
				SoftwareInstallStage? directStage = a.DirectStage;
				if (directStage.HasValue && directStage == SoftwareInstallStage.VerifyingInstall)
				{
					text = L("Đang kiểm chứng phần mềm trên máy…", "Verifying the app on this PC…");
					goto IL_02ff;
				}
			}
			if (a.Direct && progress.Phase == WingetPhase.Preparing)
			{
				text = L("Đang chuẩn bị tải từ nhà phát hành…", "Preparing the download from the publisher…");
			}
			else if (flag)
			{
				text = ((progress.Phase == WingetPhase.Installing) ? L("Microsoft Store đang cài (có thể mất vài phút)…", "Microsoft Store is installing (may take a few minutes)…") : L("Đang kết nối Microsoft Store…", "Connecting to Microsoft Store…"));
			}
			else
			{
				text = progress.Phase switch
				{
					WingetPhase.Downloading => L("Đang kết nối máy chủ của nhà phát hành…", "Connecting to the publisher's server…"), 
					WingetPhase.Installing => (!progress.Percent.HasValue) ? L("Đã tải và kiểm tra an toàn · đang cài (trình cài không báo %)", "Downloaded and safety-checked · installing (no % reported)") : L("Đang cài đặt…", "Installing…"), 
					_ => L("Đang tìm phần mềm…", "Finding the app…"), 
				};
			}
		}
		goto IL_02ff;
		IL_02ff:
		return (Step: text, Pct: progress.Percent);
	}

	private void PaintNotices(bool active)
	{
		AppItem appItem = (active ? _running : null);
		string text = ((appItem == null) ? "" : $"{appItem.Id}:{appItem.RebootWarn}:{appItem.Notice}:{appItem.StalledMin}:{appItem.DialogHint}:{appItem.AdminWarn}");
		if (text == _runNoticeSig)
		{
			return;
		}
		_runNoticeSig = text;
		_pNotices.Children.Clear();
		if (appItem != null && appItem.Notice == InstallNotice.Stalled)
		{
			(string Vi, string En) tuple = InstallWatchText.Stalled(appItem.StalledMin);
			string item = tuple.Vi;
			string item2 = tuple.En;
			AppItem item3 = appItem;
			System.Windows.Controls.Button button = new System.Windows.Controls.Button
			{
				Content = L("Chờ thêm", "Wait longer"),
				Padding = new Thickness(12.0, 4.0, 12.0, 5.0),
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
				ToolTip = L("Ẩn cảnh báo thêm vài phút. Tới 20 phút mà trình cài vẫn đứng yên thì CA05 tự dừng.", "Hide this warning for a few more minutes. If the installer is still stuck at 20 minutes, CA05 stops it.")
			};
			button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
			button.Click += (object _, RoutedEventArgs __) =>
			{
				item3.Watch?.Snooze(DateTime.UtcNow);
				item3.Notice = InstallNotice.None;
				PaintProgress();
			};
			System.Windows.Controls.Button button2 = new System.Windows.Controls.Button
			{
				Content = L("Dừng cài", "Stop install"),
				Padding = new Thickness(12.0, 4.0, 12.0, 5.0),
				ToolTip = L("Kết thúc trình cài này (cả các tiến trình con) rồi cài tiếp mục sau.", "End this installer (and its child processes), then continue with the next item.")
			};
			button2.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
			button2.Click += (object _, RoutedEventArgs __) =>
			{
				StopCurrent();
			};
			WrapPanel wrapPanel = new WrapPanel
			{
				Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
			};
			wrapPanel.Children.Add(button);
			wrapPanel.Children.Add(button2);
			_pNotices.Children.Add(Notice(warn: true, L(item, item2), L("Thường chỉ cần chờ thêm. Trình cài cũng có thể đang mở một hộp thoại chờ bạn — kiểm tra cửa sổ trình cài / thanh tác vụ. Nếu vẫn đứng yên lâu, bấm “Dừng cài” để chuyển sang ứng dụng tiếp theo.", "Usually it just needs more time. The installer may also be showing a dialog waiting for you — check the installer window / taskbar. If it stays stuck, press “Stop install” to move on to the next app."), wrapPanel));
		}
		else if (appItem != null && appItem.DialogHint)
		{
			var (vi, en) = HubListLogic.DialogHintTitle;
			var (vi2, en2) = HubListLogic.DialogHintBody(ElevationService.IsElevated);
			_pNotices.Children.Add(Notice(warn: true, L(vi, en), L(vi2, en2)));
		}
		else if (appItem != null && appItem.Notice == InstallNotice.MsiBusy)
		{
			var (vi3, en3) = InstallWatchText.MsiBusy;
			_pNotices.Children.Add(Notice(warn: false, L(vi3, en3), L("CA05 tự cài tiếp khi Windows Installer rảnh.", "CA05 continues automatically once Windows Installer is free.")));
		}
		if (appItem != null && appItem.AdminWarn && !appItem.DialogHint)
		{
			var (vi4, en4) = HubListLogic.AdminWarnTitle;
			var (vi5, en5) = HubListLogic.AdminWarnBody;
			_pNotices.Children.Add(Notice(warn: false, L(vi4, en4), L(vi5, en5)));
		}
		if (appItem != null && appItem.RebootWarn)
		{
			var (vi6, en6) = InstallWatchText.RebootPending;
			_pNotices.Children.Add(Notice(warn: true, L(vi6, en6), L("Bộ cài có thể chờ rất lâu hoặc không phản hồi khi máy đang chờ khởi động lại.", "Installers may wait a long time or stop responding while the PC is waiting for a restart.")));
		}
		_pNotices.Visibility = ((_pNotices.Children.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private Border BuildRebootBanner()
	{
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Khởi động lại ngay", "Restart now"),
			Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		button.Click += (object _, RoutedEventArgs __) =>
		{
			RestartNow();
		};
		System.Windows.Controls.Button button2 = new System.Windows.Controls.Button
		{
			Content = L("Để sau", "Later"),
			Padding = new Thickness(12.0, 5.0, 12.0, 5.0)
		};
		button2.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		button2.Click += (object _, RoutedEventArgs __) =>
		{
			_rebootLaterSig = _batchSig;
			_rebootBanner.Visibility = Visibility.Collapsed;
		};
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		wrapPanel.Children.Add(button);
		wrapPanel.Children.Add(button2);
		Border border = Notice(warn: true, L("Một số phần mềm cần khởi động lại để hoàn tất", "Some apps need a restart to finish"), L("Lưu công việc đang mở trước khi khởi động lại. CA05 không tự khởi động lại máy.", "Save your open work before restarting. CA05 never restarts the PC on its own."), wrapPanel);
		border.Margin = new Thickness(0.0, 0.0, 0.0, 12.0);
		border.Visibility = Visibility.Collapsed;
		return border;
	}

	private void RestartNow()
	{
		if (AppsBusy || AppDialog.Show(this, L("Khởi động lại máy sau 60 giây? Lưu công việc đang mở trước. Muốn huỷ: chạy \"shutdown /a\" trong 60 giây đó.", "Restart the PC in 60 seconds? Save your open work first. To cancel, run \"shutdown /a\" within those 60 seconds."), L("Khởi động lại", "Restart"), System.Windows.MessageBoxButton.YesNo, MessageBoxImage.Question) != System.Windows.MessageBoxResult.Yes)
		{
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 60 /d p:4:2")
			{
				UseShellExecute = false,
				CreateNoWindow = true
			})?.Dispose();
			_rebootLaterSig = _batchSig;
			_rebootBanner.Visibility = Visibility.Collapsed;
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Error", "restart", ex);
			AppDialog.Show(this, L("Không gọi được lệnh khởi động lại. Hãy khởi động lại máy từ menu Start.", "Could not start the restart. Restart the PC from the Start menu."), Title, System.Windows.MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private void UpdateSpeed(AppItem a, WingetProgress p)
	{
		DateTime utcNow = DateTime.UtcNow;
		if (_speedFor != a || p.Phase != WingetPhase.Downloading || p.BytesDone < _speedBytes)
		{
			_speedFor = a;
			_speedAt = utcNow;
			_speedBytes = p.BytesDone;
			_bps = 0.0;
			return;
		}
		double totalSeconds = (utcNow - _speedAt).TotalSeconds;
		if (!(totalSeconds < 0.4) && (p.BytesDone != _speedBytes || !(totalSeconds < 3.0)))
		{
			double num = (double)(p.BytesDone - _speedBytes) / totalSeconds;
			_bps = ((_bps <= 0.0) ? num : (_bps * 0.7 + num * 0.3));
			_speedAt = utcNow;
			_speedBytes = p.BytesDone;
		}
	}

	private static string Eta(double s)
	{
		if (!(s < 60.0))
		{
			return L($"{Math.Ceiling(s / 60.0):0} phút", $"{Math.Ceiling(s / 60.0):0} min");
		}
		return L($"{s:0} giây", $"{s:0} s");
	}

	private void SetIcon(AppItem a, string bgKey)
	{
		if (a != null)
		{
			Border border = MiniIcon(a, 36.0);
			border.Margin = new Thickness(0.0);
			_pIcon.Child = border;
			_pIcon.Background = Brushes.Transparent;
			return;
		}
		_pIcon.SetResourceReference(Border.BackgroundProperty, bgKey);
		bool flag = bgKey == "WarnBrush";
		System.Windows.Shapes.Path path = new System.Windows.Shapes.Path
		{
			Data = Geometry.Parse(flag ? "M 2,2 L 2,10 M 2,15 L 2,15.01" : "M 1,7 L 6,12 L 17,1"),
			StrokeThickness = (flag ? 3.0 : 2.6),
			Width = (flag ? 4 : 18),
			Height = (flag ? 17 : 13),
			StrokeStartLineCap = PenLineCap.Round,
			StrokeEndLineCap = PenLineCap.Round,
			StrokeLineJoin = PenLineJoin.Round,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		path.SetResourceReference(Shape.StrokeProperty, "CheckTickBrush");
		_pIcon.Child = path;
	}

	private void PaintQueueList()
	{
		_qList.Children.Clear();
		_failRows.Clear();
		_qRunFor = null;
		_qRunStep = null;
		_qRunPct = null;
		_qRunBar = null;
		_qRunTime = null;
		bool flag = _running == null && _queue.Count <= 0;
		AppItem cur = DockCurrent();
		_pNow.Children.Clear();
		foreach (AppItem item in _batch.OrderBy((AppItem x) => (x != cur) ? ((x.State == ItemState.Failed || (x.State == ItemState.Done && !x.ResultOk)) ? 1 : 2) : 0))
		{
			if (_pDetailOpen || DockQueueText.KeepWhenCollapsed(item == cur, item.State == ItemState.Failed, item.State == ItemState.Done && !item.ResultOk))
			{
				((item == cur && !flag) ? _pNow : _qList).Children.Add(QueueCard(item, flag));
			}
		}
		_pScroll.Visibility = ((_qList.Children.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private Border QueueCard(AppItem a, bool idle)
	{
		bool flag = a == _running && a.State == ItemState.Running;
		bool flag2 = a.State == ItemState.Failed;
		bool flag3 = a.State == ItemState.Done && !a.ResultOk;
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
		for (int i = 0; i < 4; i++)
		{
			grid.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
		}
		Border border = MiniIcon(a, 40.0);
		border.VerticalAlignment = VerticalAlignment.Top;
		border.Margin = new Thickness(0.0, 0.0, 14.0, 0.0);
		Grid.SetRowSpan(border, 2);
		grid.Children.Add(border);
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = a.Name.Replace("++", "+\u2060+"),
			FontSize = 13.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextBrush");
		System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock
		{
			FontSize = 13.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		textBlock2.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, (flag2 | flag3) ? "TextBrush" : "TextMutedBrush");
		(string Vi, string En) tuple = InstallSourceText.Label(SourceOf(a));
		string item = tuple.Vi;
		string item2 = tuple.En;
		System.Windows.Controls.TextBlock textBlock3 = textBlock2;
		string text;
		if (flag)
		{
			text = RunStep(a).Step;
		}
		else if (a.State == ItemState.Queued && a.FlowNote.Length > 0)
		{
			text = a.FlowNote;
		}
		else if (a.State != ItemState.Queued)
		{
			text = a.Result;
		}
		else if (a.Remove)
		{
			text = L("Đang chờ gỡ", "Waiting to uninstall");
		}
		else
		{
			text = ((item.Length > 0) ? L("Đang chờ · " + item, "Waiting · " + item2) : L("Đang chờ", "Waiting"));
		}
		textBlock3.Text = text;
		bool flag4 = !flag;
		if (flag4)
		{
			ItemState state = a.State;
			bool flag5 = (uint)(state - 3) <= 1u;
			flag4 = flag5;
		}
		string text2 = (flag4 ? DownloadSourceText.Text(a.DownloadHost) : "");
		if (text2.Length > 0)
		{
			textBlock2.Text = ((a.Result.Length > 0) ? (a.Result + " · " + text2) : text2);
		}
		Grid.SetColumn(textBlock, 1);
		grid.Children.Add(textBlock);
		Grid.SetRow(textBlock2, 1);
		Grid.SetColumn(textBlock2, 1);
		Grid.SetColumnSpan(textBlock2, 2);
		grid.Children.Add(textBlock2);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		if (flag)
		{
			System.Windows.Controls.TextBlock textBlock4 = new System.Windows.Controls.TextBlock
			{
				FontSize = 15.0,
				FontWeight = FontWeights.SemiBold,
				VerticalAlignment = VerticalAlignment.Center
			};
			textBlock4.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextBrush");
			stackPanel.Children.Add(textBlock4);
			System.Windows.Controls.Button button = Small(L("Dừng", "Stop"), L("Dừng mục này (đang tải thì hủy tải; trình cài đang chạy thì bị đóng). Các mục đang chờ vẫn chạy tiếp.", "Stop this item (a download is cancelled; a running installer is closed). Waiting items still run."), L("Dừng " + a.Name, "Stop " + a.Name), enabled: true, StopCurrent);
			button.Margin = new Thickness(10.0, 6.0, 0.0, 0.0);
			ProgressBar progressBar = new ProgressBar
			{
				Height = 4.0,
				Maximum = 100.0,
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
				Template = RoundBarTemplate(),
				Visibility = Visibility.Collapsed,
				VerticalAlignment = VerticalAlignment.Center
			};
			progressBar.SetResourceReference(Control.ForegroundProperty, "HubAccentBrush");
			progressBar.SetResourceReference(Control.BackgroundProperty, "LineBrush");
			AutomationProperties.SetName(progressBar, L("Tiến độ " + a.Name, a.Name + " progress"));
			Grid.SetRow(progressBar, 2);
			Grid.SetColumn(progressBar, 1);
			grid.Children.Add(progressBar);
			Grid.SetRow(button, 2);
			Grid.SetColumn(button, 2);
			button.HorizontalAlignment = HorizontalAlignment.Right;
			grid.Children.Add(button);
			_qRunFor = a;
			_qRunStep = textBlock2;
			_qRunPct = textBlock4;
			_qRunBar = progressBar;
			(string Step, double? Pct) tuple2 = RunStep(a);
			string item3 = tuple2.Step;
			double? item4 = tuple2.Pct;
			textBlock2.Text = item3;
			string text3;
			if (item4.HasValue)
			{
				double valueOrDefault = item4.GetValueOrDefault();
				text3 = $"{valueOrDefault:0}%";
			}
			else
			{
				text3 = "";
			}
			textBlock4.Text = text3;
			progressBar.Value = item4.GetValueOrDefault();
			progressBar.Visibility = ((!item4.HasValue) ? Visibility.Collapsed : Visibility.Visible);
		}
		else if (a.State == ItemState.Queued)
		{
			stackPanel.Children.Add(Small(L("Bỏ", "Remove"), L("Bỏ mục này khỏi hàng đợi", "Remove this item from the queue"), L("Bỏ " + a.Name + " khỏi hàng đợi", "Remove " + a.Name + " from the queue"), enabled: true, () =>
			{
				Dequeue(a);
			}));
		}
		else if (a.State == ItemState.Done && a.ResultOk)
		{
			stackPanel.Children.Add(a.HwSkip ? StatusPill(L("Không cần cài", "Not needed"), (Fg: "HubPillNeutralFg", Bg: "HubPillNeutralBg")) : StatusPill(a.VerifyReboot ? L("Cần khởi động lại", "Restart needed") : L("Xong", "Done"), a.VerifyReboot ? (Fg: "WarnBrush", Bg: "WarnBgBrush") : (Fg: "HubPillOkFg", Bg: "HubPillOkBg")));
			if (!a.Remove && !a.VerifyReboot && !a.HwSkip)
			{
				string text4 = LaunchTarget(a, PaintQueueList);
				if (text4 != null)
				{
					stackPanel.Children.Add(OpenAppButton(a, text4));
				}
			}
		}
		else if (flag2 | flag3)
		{
			UIElementCollection children = stackPanel.Children;
			Border element;
			if (flag3 && a.BgPending)
			{
				element = StatusPill(L("Đang cài nền", "Installing in background"), (Fg: "HubPillNeutralFg", Bg: "HubPillNeutralBg"));
			}
			else if (flag3)
			{
				element = StatusPill(L("Chưa xác minh", "Not verified"), (Fg: "WarnBrush", Bg: "Surface2Brush"));
			}
			else
			{
				element = (HubListLogic.IsCancelExit(a.ExitCode) ? StatusPill(L("Đã dừng", "Stopped"), (Fg: "TextMutedBrush", Bg: "Surface2Brush")) : StatusPill(L("Lỗi", "Failed"), (Fg: "ErrBrush", Bg: "Surface2Brush")));
			}
			children.Add(element);
		}
		Grid.SetColumn(stackPanel, 2);
		grid.Children.Add(stackPanel);
		AppItem item5;
		WrapPanel acts;
		if (flag2 | flag3)
		{
			item5 = a;
			acts = new WrapPanel
			{
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			};
			if (a.Unverified)
			{
				Act(a.Rechecking ? L("Đang kiểm tra lại…", "Checking again…") : L("Kiểm tra lại", "Check again"), null, !a.Rechecking & idle, () =>
				{
					Recheck(item5);
				});
				Act(L("Cài lại", "Reinstall"), L("Chọn lại ứng dụng này — tick đồng ý rồi bấm Cài.", "Selects this app again — tick to accept, then press Install."), idle && item5.Selectable, () =>
				{
					item5.Selected = true;
					RenderStates();
					SetStep(HubStep.Review);
				});
			}
			else if (flag2 && !a.Remove)
			{
				Act(L("Thử lại", "Try again"), L("Chọn lại ứng dụng này — tick đồng ý rồi bấm Cài.", "Selects this app again — tick to accept, then press Install."), idle && item5.Selectable, () =>
				{
					item5.Selected = true;
					RenderStates();
					SetStep(HubStep.Review);
				});
				if (item5.Site.Length > 0)
				{
					Act(L("Mở trang hãng", "Open publisher site"), item5.Site, enabled: true, () =>
					{
						OpenSite(item5);
					});
				}
				Act(L("Bỏ qua app này", "Skip this app"), null, idle, () =>
				{
					_batch.Remove(item5);
					_batchSig = null;
					PaintProgress(done: true);
				});
			}
			foreach (System.Windows.Controls.Button child in acts.Children)
			{
				child.Margin = new Thickness(0.0, 0.0, 6.0, 4.0);
			}
			if (acts.Children.Count > 0)
			{
				Grid.SetRow(acts, 3);
				Grid.SetColumn(acts, 1);
				Grid.SetColumnSpan(acts, 2);
				grid.Children.Add(acts);
			}
		}
		bool flag6 = a == DockCurrent();
		if (flag6 && !idle)
		{
			System.Windows.Controls.TextBlock textBlock5 = new System.Windows.Controls.TextBlock
			{
				FontSize = 13.0,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
			};
			textBlock5.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextMutedBrush");
			Grid.SetRow(textBlock5, 3);
			Grid.SetColumn(textBlock5, 1);
			Grid.SetColumnSpan(textBlock5, 2);
			grid.Children.Add(textBlock5);
			_qRunTime = textBlock5;
			TickElapsed();
		}
		Border border2 = new Border
		{
			Child = grid,
			CornerRadius = new CornerRadius(14.0),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(14.0, 12.0, 14.0, 12.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		flag |= flag6 && !idle;
		Border border3 = border2;
		DependencyProperty backgroundProperty = Border.BackgroundProperty;
		string name;
		if (flag)
		{
			name = "HubCardBrush";
		}
		else if (flag2)
		{
			name = "HubErrRowBg";
		}
		else
		{
			name = (flag3 ? "WarnBgBrush" : "HubCardBrush");
		}
		border3.SetResourceReference(backgroundProperty, name);
		Border border4 = border2;
		DependencyProperty borderBrushProperty = Border.BorderBrushProperty;
		string name2;
		if (flag)
		{
			name2 = "HubAccentBrush";
		}
		else if (flag2)
		{
			name2 = "HubErrRowBorderBrush";
		}
		else
		{
			name2 = (flag3 ? "WarnBrush" : "HubCardBorderBrush");
		}
		border4.SetResourceReference(borderBrushProperty, name2);
		object obj;
		if (flag2 | flag3)
		{
			int? exitCode = a.ExitCode;
			if (exitCode.HasValue)
			{
				obj = InstallHistoryLogic.CodeText(exitCode.GetValueOrDefault().ToString(CultureInfo.InvariantCulture));
				goto IL_0dd9;
			}
		}
		obj = null;
		goto IL_0dd9;
		IL_0dd9:
		string text5 = (string)obj;
		string text6 = ((text5 != null) ? L("Mã kỹ thuật (cho nhật ký): " + text5, "Technical code (for logs): " + text5) : "");
		if (text6.Length > 0 || text2.Length > 0)
		{
			border2.ToolTip = string.Join("\n", new string[2] { text2, text6 }.Where((string s) => s.Length > 0));
		}
		AutomationProperties.SetName(border2, a.Name + " — " + textBlock2.Text);
		if (flag2 | flag3)
		{
			_failRows[a] = border2;
		}
		return border2;
		void Act(string label, string tip, bool enabled, Action click)
		{
			acts.Children.Add(Small(label, tip, label + " " + item5.Name, enabled, click));
		}
		static System.Windows.Controls.Button Small(string content, string tip, string autoName, bool enabled, Action click)
		{
			System.Windows.Controls.Button button2 = new System.Windows.Controls.Button();
			button2.Content = content;
			button2.ToolTip = tip;
			button2.IsEnabled = enabled;
			button2.FontSize = 13.0;
			button2.Padding = new Thickness(10.0, 3.0, 10.0, 4.0);
			button2.VerticalAlignment = VerticalAlignment.Center;
			button2.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
			ToolTipService.SetShowOnDisabled(button2, value: true);
			AutomationProperties.SetName(button2, autoName);
			button2.Click += (object _, RoutedEventArgs __) =>
			{
				click();
			};
			return button2;
		}
	}

	private AppItem DockCurrent()
	{
		AppItem? appItem = _running;
		if (appItem == null)
		{
			FlowItem fi = FlowNow?.Items.FirstOrDefault((FlowItem i) => i.Status == FlowStatus.Downloading);
			if (fi == null)
			{
				return null;
			}
			appItem = _batch.FirstOrDefault((AppItem x) => string.Equals(FlowKey(x), fi.Id, StringComparison.OrdinalIgnoreCase));
		}
		return appItem;
	}

	private void TickElapsed()
	{
		int num;
		if (_running == null)
		{
			num = ((_queue.Count > 0) ? 1 : 0);
			if (num == 0)
			{
				goto IL_0024;
			}
		}
		else
		{
			num = 1;
		}
		if (!IsLoaded)
		{
			goto IL_0024;
		}
		object obj = DockCurrent();
		goto IL_002d;
		IL_0024:
		obj = null;
		goto IL_002d;
		IL_002d:
		AppItem appItem = (AppItem)obj;
		if (appItem != _curFor)
		{
			_curFor = appItem;
			_curSince = DateTime.UtcNow;
		}
		if (_qRunTime != null && appItem != null)
		{
			var (vi, en) = DockQueueText.Elapsed((DateTime.UtcNow - _curSince < TimeSpan.Zero) ? TimeSpan.Zero : (DateTime.UtcNow - _curSince));
			_qRunTime.Text = L(vi, en);
		}
		if (num != 0 && IsLoaded)
		{
			WatchQuiet(_running);
		}
		if (appItem != null && _dockTick == null)
		{
			_dockTick = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(1L)
			};
			_dockTick.Tick += (object? _, EventArgs __) =>
			{
				TickElapsed();
			};
			_dockTick.Start();
		}
		else if (appItem == null && _dockTick != null)
		{
			_dockTick.Stop();
			_dockTick = null;
		}
	}

	private void WatchQuiet(AppItem a)
	{
		if (a == null || a.State != ItemState.Running || a.Remove)
		{
			return;
		}
		WingetProgress progress = a.Progress;
		string text = $"{progress.Phase}:{progress.Percent}:{progress.BytesDone}:{a.DirectStage}:{a.DirectDetail}:{a.GateNote}:{a.Notice}";
		DateTime utcNow = DateTime.UtcNow;
		if (text != a.MoveSig || a.MovedAt == default(DateTime))
		{
			a.MoveSig = text;
			a.MovedAt = utcNow;
			if (a.DialogHint)
			{
				a.DialogHint = false;
				PaintNotices(active: true);
			}
			return;
		}
		bool installing = a.GateNote.Length == 0 && progress.Phase != WingetPhase.Downloading && a.Notice != InstallNotice.MsiBusy;
		if (!a.DialogHint && HubListLogic.ShowDialogHint(utcNow - a.MovedAt, installing))
		{
			a.DialogHint = true;
			Diag.Log("InstallHub", "Warn", $"{a.Id}: tien do dung yen {(utcNow - a.MovedAt).TotalSeconds:0} s => nhac kiem tra hop thoai trinh cai");
			PaintNotices(active: true);
		}
	}

	private void StopCurrent()
	{
		StopItem();
		try
		{
			_directCts?.Cancel();
		}
		catch (Exception ex) when ((ex is ObjectDisposedException || ex is AggregateException) ? true : false)
		{
		}
		try
		{
			_wingetCts?.Cancel();
		}
		catch (Exception ex2) when ((ex2 is ObjectDisposedException || ex2 is AggregateException) ? true : false)
		{
		}
		try
		{
			_gateCts?.Cancel();
		}
		catch (Exception ex3) when ((ex3 is ObjectDisposedException || ex3 is AggregateException) ? true : false)
		{
		}
		CancelRemove();
	}

	private void ShowFailInDock(AppItem a)
	{
		_pDetailOpen = true;
		_pDetailUser = true;
		PaintProgress(_running == null && _queue.Count == 0);
		SetStep(HubStep.Run);
		if (_failRows.TryGetValue(a, out var row))
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				row.BringIntoView();
			}), DispatcherPriority.Loaded);
		}
	}

	private void Animate(double to)
	{
		to = Math.Max(0.0, Math.Min(100.0, to));
		DoubleAnimation animation = new DoubleAnimation(to, TimeSpan.FromMilliseconds(320L))
		{
			EasingFunction = new CubicEase
			{
				EasingMode = EasingMode.EaseOut
			}
		};
		_pBar.BeginAnimation(RangeBase_Value, animation, HandoffBehavior.SnapshotAndReplace);
		if (_pBig != null)
		{
			_pBig.Text = $"{to:0}%";
		}
	}

	private static ControlTemplate RoundBarTemplate()
	{
		return (ControlTemplate)XamlReader.Parse("\r\n<ControlTemplate TargetType='ProgressBar' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>\r\n  <Grid>\r\n    <Border x:Name='PART_Track' CornerRadius='3' Background='{TemplateBinding Background}'/>\r\n    <Border x:Name='PART_Indicator' CornerRadius='3' HorizontalAlignment='Left' Background='{TemplateBinding Foreground}'/>\r\n  </Grid>\r\n</ControlTemplate>");
	}

	private async Task<(string Err, SysInfoWpf.Services.UninstallEntry Entry, string Dir)> UninstallSmart(AppItem a, CancellationToken ct = default(CancellationToken))
	{
		a.Uninstalling = true;
		PaintCard(a);
		string name = ((a.InstalledName.Length > 0) ? a.InstalledName : a.Name);
		SysInfoWpf.Services.UninstallEntry entry = null;
		string dir = "";
		try
		{
			entry = await Task.Run(() => UninstallEngine.Find(name, a.Catalog?.Name));
			if (entry != null)
			{
				dir = await Task.Run(() => UninstallEngine.GuessInstallDir(entry));
			}
			if (ct.IsCancellationRequested)
			{
				return (Err: RemoveStoppedText(), Entry: entry, Dir: dir);
			}
			if (!a.Direct && a.Id.Length > 0 && _hasWinget)
			{
				var (r, gone) = await Task.Run(() => AppCenterService.Act(WingetAction.Uninstall, a.Id, fromWingetSource: true, userAcceptedAgreements: false));
				await Task.Run(() => UninstallEngine.WaitUninstallers(null, 1800, ct));
				AppIconFetcher.ResetInstalled();
				bool flag = gone;
				if (!flag)
				{
					flag = await Task.Run((Func<bool>)Gone);
				}
				if (flag)
				{
					return (Err: "", Entry: entry, Dir: dir);
				}
				if (ct.IsCancellationRequested)
				{
					return (Err: RemoveStoppedText(), Entry: entry, Dir: dir);
				}
				Diag.Log("InstallHub", "Warn", "uninstall " + a.Id + " exit " + r.ExitCode + ": " + WingetLogic.Tail(r.Out + "\n" + r.Err));
			}
			if (entry == null)
			{
				return (Err: ManualMessage(name, L("không tìm thấy trình gỡ của phần mềm trên máy", "its uninstaller was not found on this PC")), Entry: null, Dir: dir);
			}
			(string Exe, string Args)?[] array = new (string, string)?[2]
			{
				UninstallEngine.SilentCommand(entry),
				UninstallEngine.InteractiveCommand(entry)
			};
			for (int num = 0; num < array.Length; num++)
			{
				(string, string)? tuple2 = array[num];
				if (!tuple2.HasValue)
				{
					continue;
				}
				(string, string) valueOrDefault = tuple2.GetValueOrDefault();
				var (exe, _) = valueOrDefault;
				if (exe == null)
				{
					continue;
				}
				string args = valueOrDefault.Item2;
				if (args != null)
				{
					if (ct.IsCancellationRequested)
					{
						return (Err: RemoveStoppedText(), Entry: entry, Dir: dir);
					}
					RunResult r2 = await Task.Run(() =>
					{
						string exe2 = exe;
						string args2 = args;
						CancellationToken ct2 = ct;
						bool asUser = entry.Hive == RegistryHive.CurrentUser;
						return UninstallEngine.Run(exe2, args2, ct2, 1800, default, null, asUser);
					});
					if (r2.Stop != RunStop.None)
					{
						var (vi, en) = UninstallFlow.StopText(r2);
						return (Err: L(vi, en), Entry: entry, Dir: dir);
					}
					AppIconFetcher.ResetInstalled();
					if (await Task.Run((Func<bool>)Gone))
					{
						return (Err: "", Entry: entry, Dir: dir);
					}
				}
			}
			return (Err: ManualMessage(name, L("trình gỡ đã đóng nhưng phần mềm vẫn còn (có thể đã bấm Hủy)", "the uninstaller closed but the app is still there (it may have been cancelled)")), Entry: entry, Dir: dir);
		}
		catch (Exception ex)
		{
			Diag.Log("InstallHub", "Error", "uninstall " + a.Name, ex);
			return (Err: L("Gỡ không thành công do lỗi ngoài dự kiến — chi tiết đã ghi vào nhật ký chẩn đoán.", "Uninstall failed due to an unexpected error — details were written to the diagnostic log."), Entry: entry, Dir: dir);
		}
		finally
		{
			a.Uninstalling = false;
			_detector.Invalidate();
		}
		bool Gone()
		{
			if (entry == null)
			{
				return AppIconFetcher.FindInstalled(name, a.Catalog?.Name, Pub(a)).Name == null;
			}
			return !UninstallEngine.StillThere(entry);
		}
	}

	private static string ManualMessage(string name, string why)
	{
		try
		{
			Process.Start(new ProcessStartInfo("ms-settings:appsfeatures")
			{
				UseShellExecute = true
			})?.Dispose();
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.OpenAppsSettings", ex);
		}
		return L($"Không tự gỡ được {name}: {why}. Đã mở Cài đặt > Ứng dụng — hãy gỡ tay ở đó, rồi chọn lại ứng dụng này.", $"Could not remove {name} automatically: {why}. Settings > Apps is open — remove it there, then select this app again.");
	}

	private async Task RemoveApp(AppItem a)
	{
		a.ExitCode = null;
		a.Unverified = false;
		using CancellationTokenSource cts = (_removeCts = new CancellationTokenSource());
		try
		{
			await RemoveAppCore(a, cts.Token);
		}
		finally
		{
			_removeCts = null;
		}
	}

	private async Task RemoveAppCore(AppItem a, CancellationToken ct)
	{
		var (text, entry, dir) = await UninstallSmart(a, ct);
		if (text.Length > 0)
		{
			a.State = ItemState.Failed;
			a.ResultOk = false;
			a.Result = text;
			if (ct.IsCancellationRequested)
			{
				a.ExitCode = 1602;
			}
			return;
		}
		a.State = ItemState.Done;
		a.VerifySkip = true;
		RemoveOutcome o = RemoveOutcome.Removed;
		int found = 0;
		int deleted = 0;
		int stuck = 0;
		if (entry != null)
		{
			if (RemoveStopped(ct))
			{
				o = RemoveOutcome.LeftoverStepSkipped;
			}
			else
			{
				List<Leftover> left = await Task.Run(() => UninstallEngine.Scan(entry, dir));
				found = left.Count;
				if (RemoveStopped(ct))
				{
					o = RemoveOutcome.LeftoverStepSkipped;
				}
				else
				{
					bool del = found > 0 && AskLeftovers(entry.Name, left);
					if (del)
					{
						var (num, list, _) = await Task.Run(() => UninstallEngine.Clean(left, entry.Name));
						deleted = num;
						stuck = list.Count;
					}
					o = HubWorkLogic.AfterLeftovers(found, del, stuck);
				}
			}
		}
		a.ResultOk = HubWorkLogic.RemoveOk(o);
		a.SetResult(() => o switch
		{
			RemoveOutcome.LeftoverStepSkipped => L("Đã gỡ · bỏ qua bước dọn tàn dư (đã dừng)", "Removed · leftover cleanup skipped (stopped)"), 
			RemoveOutcome.RemovedClean => L("Đã gỡ sạch (không còn tàn dư)", "Removed cleanly (no leftovers)"), 
			RemoveOutcome.KeptLeftovers => L($"Đã gỡ · giữ lại {found} mục tàn dư", $"Removed · kept {found} leftovers"), 
			RemoveOutcome.CleanedLeftovers => L($"Đã gỡ sạch · xoá {deleted} mục tàn dư", $"Removed cleanly · deleted {deleted} leftovers"), 
			RemoveOutcome.LeftoversStuck => L($"Đã gỡ · xoá {deleted} mục tàn dư; {stuck} mục không xoá được (đang được dùng hoặc thiếu quyền), có thể xoá tay sau", $"Removed · deleted {deleted} leftovers; {stuck} could not be deleted (in use or no permission), you can delete them manually later"), 
			_ => L("Đã gỡ", "Removed"), 
		});
	}

	private void CancelRemove()
	{
		try
		{
			_removeCts?.Cancel();
		}
		catch (ObjectDisposedException)
		{
		}
	}

	private bool RemoveStopped(CancellationToken ct)
	{
		if (!ct.IsCancellationRequested)
		{
			return HostClosedOrClosing;
		}
		return true;
	}

	private static string RemoveStoppedText()
	{
		return L("Đã dừng theo yêu cầu; trình gỡ đang mở (nếu có) tự chạy nốt.", "Stopped on request; any open uninstaller finishes on its own.");
	}

	private bool AskLeftovers(string appName, List<Leftover> items)
	{
		if (HostClosedOrClosing)
		{
			return false;
		}
		Window dlg = new Window
		{
			Owner = this,
			Title = L("Tàn dư sau khi gỡ", "Leftovers after uninstall"),
			ShowInTaskbar = false
		};
		DialogSizing.ApplyDialog(dlg, 640.0, 520.0, 480.0, 360.0);
		if (Application.Current?.TryFindResource("UiFont") is FontFamily fontFamily)
		{
			dlg.FontFamily = fontFamily;
		}
		dlg.SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		dlg.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(20.0)
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = L($"{appName} đã gỡ, còn {items.Count} mục tàn dư", $"{appName} is removed; {items.Count} leftovers remain"),
			FontSize = 16.0,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		});
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = L("Bỏ tick mục muốn giữ (ví dụ thư mục có dữ liệu, save game). Thư mục và lối tắt được chuyển vào Thùng rác; khóa registry được sao lưu thành tệp .reg trước khi xoá.", "Untick anything you want to keep (e.g. folders with data or save games). Folders and shortcuts go to the Recycle Bin; registry keys are backed up as .reg files before deletion."),
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock);
		DockPanel.SetDock(stackPanel, Dock.Top);
		dockPanel.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Giữ lại hết", "Keep all"),
			Padding = new Thickness(16.0, 6.0, 16.0, 6.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			IsCancel = true
		};
		System.Windows.Controls.Button button2 = new System.Windows.Controls.Button
		{
			Content = L("Xoá mục đã chọn", "Delete selected"),
			Padding = new Thickness(16.0, 6.0, 16.0, 6.0),
			IsDefault = true
		};
		button2.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
		button.Click += (object _, RoutedEventArgs __) =>
		{
			dlg.DialogResult = false;
		};
		button2.Click += (object _, RoutedEventArgs __) =>
		{
			dlg.DialogResult = true;
		};
		stackPanel2.Children.Add(button);
		stackPanel2.Children.Add(button2);
		DockPanel.SetDock(stackPanel2, Dock.Bottom);
		dockPanel.Children.Add(stackPanel2);
		StackPanel stackPanel3 = new StackPanel();
		foreach (IGrouping<int, Leftover> item in from i in items
			group i by (int)((!i.Personal) ? i.Kind : ((LeftoverKind)(-1))) into g
			orderby (g.Key >= 0) ? g.Key : int.MaxValue
			select g)
		{
			int value = item.Count();
			System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock();
			System.Windows.Controls.TextBlock textBlock3 = textBlock2;
			textBlock3.Text = item.Key switch
			{
				-1 => L($"Dữ liệu cá nhân ({value})", $"Personal data ({value})"), 
				0 => L($"Thư mục ({value})", $"Folders ({value})"), 
				1 => L($"Khóa registry ({value})", $"Registry keys ({value})"), 
				_ => L($"Lối tắt ({value})", $"Shortcuts ({value})"), 
			};
			textBlock2.FontWeight = FontWeights.SemiBold;
			textBlock2.Margin = new Thickness(4.0, 10.0, 0.0, 4.0);
			System.Windows.Controls.TextBlock element = textBlock2;
			stackPanel3.Children.Add(element);
			if (item.Key < 0)
			{
				System.Windows.Controls.TextBlock textBlock4 = new System.Windows.Controls.TextBlock
				{
					Text = L("Xoá sẽ mất đăng nhập / dữ liệu của bạn trong ứng dụng này.", "Deleting removes your sign-in / data for this app."),
					FontSize = 12.0,
					TextWrapping = TextWrapping.Wrap,
					Margin = new Thickness(4.0, -2.0, 0.0, 4.0)
				};
				textBlock4.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarnBrush");
				stackPanel3.Children.Add(textBlock4);
			}
			foreach (Leftover it in item)
			{
				CheckBox checkBox = new CheckBox
				{
					IsChecked = it.Checked,
					Margin = new Thickness(4.0, 3.0, 4.0, 3.0),
					ToolTip = it.Display
				};
				checkBox.Content = new System.Windows.Controls.TextBlock
				{
					Text = it.Display,
					TextTrimming = TextTrimming.CharacterEllipsis,
					FontFamily = new FontFamily("Consolas, Segoe UI"),
					FontSize = 12.5
				};
				checkBox.Checked += (object _, RoutedEventArgs __) =>
				{
					it.Checked = true;
				};
				checkBox.Unchecked += (object _, RoutedEventArgs __) =>
				{
					it.Checked = false;
				};
				stackPanel3.Children.Add(checkBox);
			}
		}
		Border border = new Border
		{
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(8.0, 2.0, 8.0, 8.0),
			Child = new ScrollViewer
			{
				Content = stackPanel3,
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto
			}
		};
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		dockPanel.Children.Add(border);
		dlg.Content = dockPanel;
		if (dlg.ShowDialog() == true)
		{
			return items.Any((Leftover i) => i.Checked);
		}
		return false;
	}

	private static bool InstallerMismatch(AppItem a)
	{
		SoftwareVersion softwareVersion = a.Catalog?.DirectVersion;
		bool flag = softwareVersion == null;
		if (!flag)
		{
			InstallerType type = softwareVersion.Type;
			bool flag2 = (uint)(type - 1) <= 1u;
			flag = !flag2;
		}
		if (flag)
		{
			return false;
		}
		string text = AppIconFetcher.FindUninstall((a.InstalledName.Length > 0) ? a.InstalledName : a.Name, a.Catalog?.Name, Pub(a));
		if (text.Length == 0)
		{
			return false;
		}
		return text.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0 != (softwareVersion.Type == InstallerType.Msi);
	}

	private string ExtGroupText(BrowserExtension e)
	{
		return BrowserExtLogic.GroupName(ExtGroups, e.Group, english: false) + " " + BrowserExtLogic.GroupName(ExtGroups, e.Group, english: true);
	}

	private bool ExtTextMatch(BrowserExtension e, string q)
	{
		if (!M(q))
		{
			return ExtIntentLogic.IntentHit($"{e.Name} {e.NameEn} {e.DescriptionVi} · {e.DescriptionEn} · {ExtGroupText(e)}", q);
		}
		return true;
		bool M(string s)
		{
			return HubSearchLogic.Matches(s, e.Id, e.DisplayName, null, e.Publisher, e.DescriptionVi + " · " + e.DescriptionEn + " · " + ExtGroupText(e));
		}
	}

	private int ExtTier(BrowserExtension e, string q)
	{
		return ExtIntentLogic.EnglishTerms(q).Select(T).Append(T(q))
			.Min();
		int T(string s)
		{
			return HubSearchRank.Rank(s, new string[1] { e.DisplayName }, e.Id + " " + e.Publisher, ExtGroupText(e), e.DescriptionVi + " · " + e.DescriptionEn);
		}
	}

	private AiResult ExtAiResult(string q)
	{
		return SemanticSearchService.Instance.Result("hub.browserext", q, () =>
		{
			if (_query.Text.Trim() == q && !IsBrowserExt && !IsUninstall && !IsHistory)
			{
				Render();
			}
		});
	}

	private List<AppItem> ExtCandidates(string q, AiResult res)
	{
		List<AppItem> list = new List<AppItem>();
		if (!HubWorkLogic.MatchStatus(_status, installed: false, hasUpdate: false) || !HubListLogic.LicenseMatch(LicenseLabel.Unknown, _lic))
		{
			return list;
		}
		foreach (BrowserExtension item in ExtCatalog)
		{
			if (!ExtTextMatch(item, q) && SemanticRank.AiOrder(res?.Hits, item.Id) == int.MaxValue)
			{
				continue;
			}
			float cos = ((res != null && res.Scores.TryGetValue(item.Id, out var value)) ? value : float.NaN);
			if (ExtIntentLogic.Accept(item, q, cos, ExtGroupText(item)))
			{
				if (!_extItems.TryGetValue(item.Id, out var value2))
				{
					value2 = (_extItems[item.Id] = new AppItem());
				}
				value2.Ext = item;
				value2.Id = "ext:" + item.Id;
				value2.Name = item.DisplayName;
				value2.Card = null;
				list.Add(value2);
			}
		}
		return list;
	}

	private List<AppItem> BlendSearch(List<AppItem> software, string q)
	{
		AiResult ai = AiResult(q);
		bool flag = _navKey.Length == 0;
		AiResult extRes = (flag ? ExtAiResult(q) : null);
		List<AppItem> list = software.Concat(flag ? ExtCandidates(q, extRes) : new List<AppItem>()).ToList();
		_aiOnly = new HashSet<AppItem>(list.Where((AppItem a) => !Text(a)));
		List<AppItem> list2 = SemanticRank.Blend(list, Text, Tier, Score, Hit, ai != null || extRes != null);
		if (flag)
		{
			AllWebEnsure(q);
			list2.AddRange(WebCandidates(q, list2));
		}
		if (flag)
		{
			list2.InsertRange(0, FeatureCandidates(q));
		}
		if (!flag && PageKind(_navKey) == "apps" && list2.Count > 0 && list2.Count < 3)
		{
			if (_suggestAll == null)
			{
				_suggestAll = new AppItem
				{
					SuggestAll = true,
					Id = "*search-all"
				};
			}
			_suggestAll.Name = L("Tìm trong tất cả (gồm tiện ích)", "Search everything (incl. extensions)");
			_suggestAll.Card = null;
			list2.Add(_suggestAll);
		}
		return list2;
		bool Hit(AppItem a)
		{
			return SemanticRank.AiOrder((a.Ext == null) ? ai?.Hits : extRes?.Hits, (a.Ext != null) ? a.Ext.Id : AiKey(a)) != int.MaxValue;
		}
		float Score(AppItem a)
		{
			IReadOnlyDictionary<string, float> readOnlyDictionary = ((a.Ext == null) ? ai?.Scores : extRes?.Scores);
			if (readOnlyDictionary == null || !readOnlyDictionary.TryGetValue((a.Ext != null) ? a.Ext.Id : AiKey(a), out var value))
			{
				return float.NaN;
			}
			return value;
		}
		bool Text(AppItem a)
		{
			if (a.Ext == null)
			{
				return TextMatch(a, q);
			}
			return ExtTextMatch(a.Ext, q);
		}
		int Tier(AppItem a)
		{
			if (a.Ext == null)
			{
				string query = q;
				string[] names = new string[3]
				{
					a.Name,
					a.Catalog?.Name,
					a.Catalog?.NameVi
				};
				string idPublisher = a.Id + " " + a.Publisher;
				InlineArray3<string> buffer = default;
				buffer[0] = a.CategoryVi;
				buffer[1] = a.CategoryEn;
				buffer[2] = a.Site;
				return HubSearchRank.Rank(query, names, idPublisher, string.Join(" ", (ReadOnlySpan<string?>)buffer), a.Package?.DescriptionVi + " · " + a.Package?.DescriptionEn);
			}
			return ExtTier(a.Ext, q);
		}
	}

	private void AllWebEnsure(string q)
	{
		string text = ExtWebSearchLogic.NormalizeQuery(q);
		if (text == null || ExtWebConfig.Mode == ExtSearchMode.Off)
		{
			_allWebCts?.Cancel();
			_allWebWant = null;
			_allWebTimer?.Stop();
		}
		else
		{
			if (text == _allWebWant)
			{
				return;
			}
			_allWebWant = text;
			if (_allWebTimer == null)
			{
				_allWebTimer = new DispatcherTimer
				{
					Interval = TimeSpan.FromMilliseconds(600L)
				};
				_allWebTimer.Tick += (object? _, EventArgs __) =>
				{
					_allWebTimer.Stop();
					_ = AllWebSearchAsync();
				};
			}
			_allWebTimer.Stop();
			_allWebTimer.Start();
		}
	}

	private async Task AllWebSearchAsync()
	{
		string q = _allWebWant;
		if (q == null || q == _allWebQuery)
		{
			return;
		}
		_allWebCts?.Cancel();
		CancellationTokenSource cts = (_allWebCts = new CancellationTokenSource());
		List<List<ExtWebItem>> lists = new List<List<ExtWebItem>>();
		try
		{
			foreach (string item2 in ExtIntentLogic.StoreQueries(q))
			{
				(List<ExtWebItem>, ExtWebError) tuple = await ExtWebFetch.SearchAsync(ExtWebConfig, item2, LanguageManager.IsEnglish, cts.Token);
				var (item, _) = tuple;
				if (tuple.Item2 == ExtWebError.None)
				{
					lists.Add(item);
				}
			}
		}
		catch (OperationCanceledException)
		{
			return;
		}
		catch (Exception ex2)
		{
			Diag.Silent("InstallHub.allWeb", ex2);
		}
		if (!cts.IsCancellationRequested && cts == _allWebCts)
		{
			_allWebQuery = q;
			_allWebItems = ExtIntentLogic.Merge(lists);
			if (ExtWebSearchLogic.NormalizeQuery(_query.Text) == q && _navKey.Length == 0)
			{
				Render();
			}
		}
	}

	private List<AppItem> WebCandidates(string q, IEnumerable<AppItem> shown)
	{
		List<AppItem> list = new List<AppItem>();
		string text = ExtWebSearchLogic.NormalizeQuery(q);
		if (text == null || text != _allWebQuery || ExtWebConfig.Mode == ExtSearchMode.Off)
		{
			return list;
		}
		if (!HubWorkLogic.MatchStatus(_status, installed: false, hasUpdate: false) || !HubListLogic.LicenseMatch(LicenseLabel.Unknown, _lic))
		{
			return list;
		}
		List<string> catalogChromeIds = (from e in ExtCatalog
			where e.ChromeId.Length > 0
			select e.ChromeId).ToList();
		HashSet<string> have = new HashSet<string>(from a in shown
			where a.Ext != null && a.Ext.ChromeId.Length > 0
			select a.Ext.ChromeId, StringComparer.Ordinal);
		foreach (ExtWebItem item in (from x in ExtWebSearchLogic.Filter(_allWebItems, ExtWebConfig, catalogChromeIds)
			where !have.Contains(x.Id)
			select x).Take(8))
		{
			if (!_webItems.TryGetValue(item.Id, out var value))
			{
				value = (_webItems[item.Id] = new AppItem());
			}
			value.Web = item;
			value.Id = "web:" + item.Id;
			value.Name = item.Name;
			value.Card = null;
			list.Add(value);
		}
		return list;
	}

	private async Task ExtAllInstallAsync(BrowserExtension approved, ExtWebItem web)
	{
		if (_extBusy)
		{
			return;
		}
		if (_extSnap == null)
		{
			await ExtRescanAsync();
		}
		if (_extSnap != null)
		{
			GoNav("*browserext");
			EnsureExtPage();
			if (IsBrowserExt)
			{
				RenderExtPage();
			}
			if (web != null)
			{
				await ExtWebInstallAsync(web, ExtWebTargets());
			}
			else if (approved != null)
			{
				_extPicked.Clear();
				_extPicked.Add(approved.Id);
				await ExtInstallAsync();
			}
		}
	}

	private string ExtTargetNames()
	{
		return NewPcBrowserExt.BrowserNames(BrowserExtTarget.BrowsersOf(_extTarget));
	}

	private System.Windows.Controls.Button ExtAllInstallButton(string name, Action go)
	{
		string text = ExtTargetNames();
		System.Windows.Controls.Button button = new System.Windows.Controls.Button();
		button.Content = L("Cài vào " + text, "Install to " + text);
		button.Padding = new Thickness(12.0, 4.0, 12.0, 4.0);
		button.FontSize = 12.5;
		button.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		button.HorizontalAlignment = HorizontalAlignment.Left;
		button.ToolTip = L("Cài theo ô Cài vào của trang Tiện ích trình duyệt.", "Installs to the browser chosen in Install into on the Browser extensions page.");
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		ActionGlyph.Set(button, "\ue896");
		AutomationProperties.SetName(button, L("Cài " + name + " vào " + text, "Install " + name + " to " + text));
		button.Click += (object _, RoutedEventArgs __) =>
		{
			go();
		};
		return button;
	}

	private List<AppItem> FeatureCandidates(string q)
	{
		List<AppItem> list = new List<AppItem>();
		if (!SemanticRank.WorthAsking(q))
		{
			return list;
		}
		List<FeatureHit> source;
		try
		{
			source = FeatureOpener.Hits(q, (FeatureEntry e) => e.Kind != FeatureKind.Install || e.Target.Length != 0, () =>
			{
				if (_query.Text.Trim() == q && _navKey.Length == 0)
				{
					Render();
				}
			}, 8);
		}
		catch (Exception ex)
		{
			Diag.Silent("Hub.FeatureSearch", ex);
			return list;
		}
		foreach (FeatureHit item in source.Where((FeatureHit h) => !h.AiOnly || h.Score >= 0.55).Take(4))
		{
			if (!_featItems.TryGetValue(item.Entry.Key, out var value))
			{
				value = (_featItems[item.Entry.Key] = new AppItem());
			}
			value.Feature = item.Entry;
			value.Id = "feat:" + item.Entry.Key;
			value.Name = item.Entry.Title(LanguageManager.IsEnglish);
			value.Card = null;
			list.Add(value);
		}
		return list;
	}

	private void OpenFeature(FeatureEntry e)
	{
		if (e.Kind == FeatureKind.Install)
		{
			if (e.Target == "*newpc")
			{
				OneClickNewPc();
			}
			else
			{
				GoNav(e.Target);
			}
		}
		else if (e.Kind == FeatureKind.NewPc)
		{
			OneClickNewPc();
		}
		else
		{
			FeatureOpener.Open(this, e);
		}
	}

	private Border FeatureIcon(FeatureEntry e)
	{
		Border border = new Border();
		border.Width = 48.0;
		border.Height = 48.0;
		border.CornerRadius = new CornerRadius(10.0);
		border.VerticalAlignment = VerticalAlignment.Top;
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border.Child = new System.Windows.Controls.Image
		{
			Source = Icons.Get(FeatureOpener.IconOf(e)),
			Width = 26.0,
			Height = 26.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		return border;
	}

	private Border BuildSpecialCard(AppItem a)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		FrameworkElement child;
		if (a.Feature != null)
		{
			FeatureEntry feature = a.Feature;
			bool isEnglish = LanguageManager.IsEnglish;
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = feature.Title(isEnglish),
				FontSize = 15.0,
				FontWeight = FontWeights.Bold,
				TextWrapping = TextWrapping.Wrap,
				TextTrimming = TextTrimming.CharacterEllipsis,
				MaxHeight = 42.0
			});
			string text = feature.Desc(isEnglish);
			if (text.Length > 0)
			{
				stackPanel.Children.Add(Muted(new System.Windows.Controls.TextBlock
				{
					Text = text,
					FontSize = 12.5,
					Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
					TextWrapping = TextWrapping.Wrap,
					TextTrimming = TextTrimming.CharacterEllipsis,
					MaxHeight = 36.0,
					ToolTip = text
				}));
			}
			WrapPanel wrapPanel = new WrapPanel
			{
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			};
			wrapPanel.Children.Add(WizardLook.Pill(FeatureOpener.GroupName, "HubPillNeutralBg", "HubPillNeutralFg"));
			Border border = WizardLook.Pill(FeatureOpener.KindLabel(feature.Kind), "HubPillNeutralBg", "HubPillNeutralFg");
			border.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
			wrapPanel.Children.Add(border);
			stackPanel.Children.Add(wrapPanel);
			child = WithIcon(FeatureIcon(feature), stackPanel);
		}
		else if (a.SuggestAll)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = a.Name,
				FontSize = 15.0,
				FontWeight = FontWeights.Bold,
				TextWrapping = TextWrapping.Wrap
			});
			stackPanel.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = L("Nhóm này có ít kết quả cho “" + _query.Text.Trim() + "”. Bấm để tìm trong mọi phần mềm và tiện ích trình duyệt.", "This group has few results for “" + _query.Text.Trim() + "”. Click to search all software and browser extensions."),
				FontSize = 12.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
			}));
			child = stackPanel;
		}
		else if (a.Web != null)
		{
			ExtWebItem it = a.Web;
			bool isEnglish2 = LanguageManager.IsEnglish;
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = it.Name,
				FontSize = 15.0,
				FontWeight = FontWeights.Bold,
				TextWrapping = TextWrapping.Wrap,
				TextTrimming = TextTrimming.CharacterEllipsis,
				MaxHeight = 42.0
			});
			string text2 = ExtWebSearchLogic.Stats(it.Rating, it.Users, isEnglish2);
			if (text2.Length > 0)
			{
				stackPanel.Children.Add(Muted(new System.Windows.Controls.TextBlock
				{
					Text = text2,
					FontSize = 12.5,
					Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
				}));
			}
			if (it.Description.Length > 0)
			{
				stackPanel.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = it.Description,
					FontSize = 12.5,
					Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
					TextWrapping = TextWrapping.NoWrap,
					TextTrimming = TextTrimming.CharacterEllipsis,
					ToolTip = it.Description
				});
			}
			WrapPanel wrapPanel2 = new WrapPanel
			{
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			};
			wrapPanel2.Children.Add(WizardLook.Pill(L("Tiện ích", "Extension"), "HubPillNeutralBg", "HubPillNeutralFg"));
			Border border2 = WizardLook.Pill("Chrome Web Store", "HubPillNeutralBg", "HubPillNeutralFg");
			border2.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
			wrapPanel2.Children.Add(border2);
			stackPanel.Children.Add(wrapPanel2);
			if (!it.Curated)
			{
				System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
				{
					Text = L("Chưa qua CA05 duyệt", "Not reviewed by CA05"),
					FontSize = 12.0,
					Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
				};
				textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarnBrush");
				stackPanel.Children.Add(textBlock);
			}
			stackPanel.Children.Add(ExtAllInstallButton(it.Name, () =>
			{
				ExtAllInstallAsync(null, it);
			}));
			child = WithIcon(ExtWebIcon(it.IconUrl, 48.0), stackPanel);
		}
		else
		{
			BrowserExtension e = a.Ext;
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = e.DisplayName,
				FontSize = 15.0,
				FontWeight = FontWeights.Bold,
				TextWrapping = TextWrapping.Wrap,
				TextTrimming = TextTrimming.CharacterEllipsis,
				MaxHeight = 42.0
			});
			if (e.Publisher.Length > 0)
			{
				stackPanel.Children.Add(Muted(new System.Windows.Controls.TextBlock
				{
					Text = e.Publisher,
					FontSize = 12.5,
					Margin = new Thickness(0.0, 2.0, 0.0, 0.0),
					TextTrimming = TextTrimming.CharacterEllipsis
				}));
			}
			string text3 = BrowserExtLogic.Description(e, LanguageManager.IsEnglish);
			if (text3.Length > 0)
			{
				stackPanel.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = text3,
					FontSize = 12.5,
					Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
					TextWrapping = TextWrapping.NoWrap,
					TextTrimming = TextTrimming.CharacterEllipsis,
					ToolTip = text3
				});
			}
			Border border3 = WizardLook.Pill(L("Tiện ích", "Extension"), "HubPillNeutralBg", "HubPillNeutralFg");
			border3.HorizontalAlignment = HorizontalAlignment.Left;
			border3.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
			stackPanel.Children.Add(border3);
			if (_aiOnly.Contains(a))
			{
				Border border4 = AiLook.SuggestionTag();
				border4.Margin = new Thickness(0.0, 5.0, 0.0, 0.0);
				stackPanel.Children.Add(border4);
			}
			if (!e.UsesZip)
			{
				stackPanel.Children.Add(ExtAllInstallButton(e.DisplayName, () =>
				{
					ExtAllInstallAsync(e, null);
				}));
			}
			child = WithIcon(ExtIcon(e.IconUrl, 48.0), stackPanel);
		}
		PickCard card = new PickCard
		{
			Width = 370.0,
			MinHeight = (_compact ? 62 : 132),
			Child = child,
			Cursor = Cursors.Hand
		};
		PickCard pickCard = card;
		Thickness pad = (card.Padding = new Thickness(16.0, 14.0, 16.0, 12.0));
		pickCard.Pad = pad;
		card.Focusable = true;
		string value;
		if (a.Feature != null)
		{
			value = L("Trong CA05: " + a.Name, "In CA05: " + a.Name);
		}
		else if (a.SuggestAll)
		{
			value = a.Name;
		}
		else
		{
			value = ((a.Web != null) ? L("Tiện ích " + a.Web.Name + " trên Chrome Web Store", "Extension " + a.Web.Name + " on the Chrome Web Store") : L("Tiện ích " + a.Ext.Name, "Extension " + a.Ext.Name));
		}
		AutomationProperties.SetName(card, value);
		PickCard pickCard2 = card;
		object toolTip;
		if (a.Feature != null)
		{
			toolTip = L("Chức năng của CA05 — bấm để mở", "A CA05 feature — click to open");
		}
		else if (a.SuggestAll)
		{
			toolTip = null;
		}
		else
		{
			toolTip = ((a.Web != null) ? L("Tiện ích trên Chrome Web Store — bấm để cài theo ô Cài vào", "Extension on the Chrome Web Store — click to install to the browser in Install into") : L("Tiện ích trình duyệt — bấm để mở trang Tiện ích trình duyệt", "Browser extension — click to open the Browser extensions page"));
		}
		pickCard2.ToolTip = toolTip;
		card.MouseLeftButtonUp += (object _, MouseButtonEventArgs __) =>
		{
			Go();
		};
		card.KeyDown += (object _, KeyEventArgs ev) =>
		{
			bool flag = ev.OriginalSource == card;
			if (flag)
			{
				Key key = ev.Key;
				bool flag2 = ((key == Key.Return || key == Key.Space) ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				Go();
				ev.Handled = true;
			}
		};
		card.MouseEnter += (object _, MouseEventArgs __) =>
		{
			card.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
		};
		card.MouseLeave += (object _, MouseEventArgs __) =>
		{
			card.PaintFrame(selected: false, running: false, showTick: false);
		};
		card.PaintFrame(selected: false, running: false, showTick: false);
		return card;
		void Go()
		{
			if (a.Feature != null)
			{
				OpenFeature(a.Feature);
			}
			else if (a.SuggestAll)
			{
				GoNav("");
			}
			else if (a.Web != null)
			{
				ExtAllInstallAsync(null, a.Web);
			}
			else
			{
				FocusExtension(a.Ext.Id);
			}
		}
	}

	internal void FocusExtension(string id)
	{
		if (string.IsNullOrEmpty(id))
		{
			return;
		}
		if (ExtCatalog.All((BrowserExtension e) => e.Id != id))
		{
			_focusExtWhenReady = id;
			return;
		}
		GoNav("*browserext");
		EnsureExtPage();
		_extGroup = "";
		if (_extSearch.Text.Length > 0)
		{
			_extSearch.Text = "";
			_extSearchTimer.Stop();
		}
		_extAddAll = true;
		if (IsBrowserExt)
		{
			RenderExtPage();
		}
		Dispatcher.BeginInvoke((Action)(() =>
		{
			if (_extRowOf.TryGetValue(id, out var row) && row != null)
			{
				row.BringIntoView();
				row.BorderThickness = new Thickness(2.0);
				row.SetResourceReference(Border.BorderBrushProperty, "HubAccentBrush");
				DispatcherTimer t = new DispatcherTimer
				{
					Interval = TimeSpan.FromSeconds(2.5)
				};
				t.Tick += (object? _, EventArgs __) =>
				{
					t.Stop();
					row.BorderThickness = new Thickness(1.0);
					row.SetResourceReference(Border.BorderBrushProperty, GridView ? "HubCardBorderBrush" : "LineBrush");
				};
				t.Start();
			}
		}), DispatcherPriority.Loaded);
	}

	private void FocusExtIfRequested()
	{
		string id = _focusExtWhenReady;
		if (id != null && !ExtCatalog.All((BrowserExtension e) => e.Id != id))
		{
			_focusExtWhenReady = null;
			Dispatcher.BeginInvoke((Action)(() =>
			{
				FocusExtension(id);
			}), DispatcherPriority.Background);
		}
	}

	internal static void OpenNav(Window owner, string key)
	{
		if (key == null)
		{
			key = "";
		}
		InstallHubWindow current = Current;
		if (current != null && current.IsLoaded && ShowExisting())
		{
			current.GoNav(key);
		}
		else if (ShopLicenseUi.EnsureAllowed(owner, "tools.page.repair"))
		{
			try
			{
				InstallHubWindow installHubWindow = new InstallHubWindow(owner);
				installHubWindow.GoNav(key);
				installHubWindow.Show();
			}
			catch (Exception ex)
			{
				Diag.Log("InstallHub", "Error", "open-nav " + key, ex);
				AppDialog.Show(owner, L("Không mở được cửa sổ Cài phần mềm. Chi tiết lỗi đã ghi vào nhật ký chẩn đoán.", "Could not open the Install Software window. The error details were written to the diagnostic log."), "CA05", System.Windows.MessageBoxButton.OK, MessageBoxImage.Hand);
			}
		}
	}

	internal static void OpenBrowserExtension(Window owner, string id)
	{
		InstallHubWindow current = Current;
		if (current != null && current.IsLoaded && ShowExisting())
		{
			current.FocusExtension(id);
		}
		else if (ShopLicenseUi.EnsureAllowed(owner, "tools.page.repair"))
		{
			try
			{
				current = new InstallHubWindow(owner)
				{
					_focusExtWhenReady = id
				};
				current.Show();
			}
			catch (Exception ex)
			{
				Diag.Log("InstallHub", "Error", "open-ext", ex);
				AppDialog.Show(owner, L("Không mở được cửa sổ Cài phần mềm. Chi tiết lỗi đã ghi vào nhật ký chẩn đoán.", "Could not open the Install Software window. The error details were written to the diagnostic log."), "CA05", System.Windows.MessageBoxButton.OK, MessageBoxImage.Hand);
			}
		}
	}

	private List<AppItem> Picked()
	{
		return (from a in AllItems()
			where a.Selected && a.Selectable
			select a).ToList();
	}

	private static string Signature(IEnumerable<AppItem> pick)
	{
		return string.Join("|", pick.Select((AppItem a) =>
		{
			string id = a.Id;
			string text = a.Catalog?.ApprovedVersion;
			string text2;
			if (!a.Direct)
			{
				CatalogApp catalog = a.Catalog;
				text2 = (((object)catalog != null && catalog.Store) ? ":s" : ":w");
			}
			else
			{
				text2 = ":d";
			}
			return id + "@" + text + text2;
		}).OrderBy((string s) => s, StringComparer.OrdinalIgnoreCase));
	}

	private async Task RefreshLangsAsync(List<AppItem> pick, string sig)
	{
		IReadOnlyList<string>[] source = await Task.WhenAll(from a in pick
			where UsesWingetShow(a) && a.Catalog != null
			select WingetLocales.GetAsync(a.Id, a.Catalog.ApprovedVersion ?? ""));
		if (!(sig != _selSig))
		{
			FillLangs((from x in source.SelectMany((IReadOnlyList<string> x) => x).Distinct(StringComparer.OrdinalIgnoreCase)
				orderby (!x.StartsWith("vi", StringComparison.OrdinalIgnoreCase)) ? (x.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? 1 : 2) : 0
				select x).ThenBy((string x) => x, StringComparer.OrdinalIgnoreCase).ToList());
		}
	}

	private void FillLangs(IReadOnlyList<string> locales)
	{
		_langSync = true;
		try
		{
			_lang.Items.Clear();
			_lang.Items.Add(new ComboBoxItem
			{
				Content = L("Mặc định của nhà phát hành", "Publisher default"),
				Tag = ""
			});
			foreach (string locale in locales)
			{
				(string, string) tuple = WingetLocales.Name(locale);
				_lang.Items.Add(new ComboBoxItem
				{
					Content = L(tuple.Item1, tuple.Item2),
					Tag = locale
				});
			}
			int num = locales.ToList().FindIndex((string x) => string.Equals(x, LocalePref, StringComparison.OrdinalIgnoreCase));
			_installLocale = ((num < 0) ? "" : locales[num]);
			_lang.SelectedIndex = num + 1;
			_lang.IsEnabled = locales.Count > 0;
		}
		finally
		{
			_langSync = false;
		}
	}

	private Border BuildSelectionPanel()
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		DockPanel dockPanel = new DockPanel();
		_lang.HorizontalAlignment = HorizontalAlignment.Stretch;
		_lang.ToolTip = L("Chỉ liệt kê ngôn ngữ mà trình cài của phần mềm đã chọn thật sự có. Phần mềm không có ngôn ngữ đó thì cài bản mặc định.", "Lists only languages the selected apps’ installers actually offer. Apps without that language install their default version.");
		AutomationProperties.SetName(_lang, L("Ngôn ngữ trình cài", "Installer language"));
		_lang.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			if (!_langSync && _lang.SelectedItem is ComboBoxItem comboBoxItem)
			{
				_installLocale = (_localePref = (string)comboBoxItem.Tag);
				HubPrefs?.Set("hub.install_locale", _installLocale);
			}
		};
		FillLangs(Array.Empty<string>());
		_selHead.FontSize = 24.0;
		_selHead.FontWeight = FontWeights.Bold;
		_selHead.VerticalAlignment = VerticalAlignment.Center;
		_selHead.TextWrapping = TextWrapping.Wrap;
		dockPanel.Children.Add(_selHead);
		stackPanel.Children.Add(dockPanel);
		_selNotices.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		stackPanel.Children.Add(_selNotices);
		_selNotes.FontSize = 12.5;
		_selNotes.TextWrapping = TextWrapping.Wrap;
		_selNotes.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		Muted(_selNotes);
		_selScroll = new ScrollViewer
		{
			Content = _selList,
			VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		DockPanel dockPanel2 = new DockPanel();
		DockPanel.SetDock(stackPanel, Dock.Top);
		dockPanel2.Children.Add(stackPanel);
		Border border = WizardLook.InfoBox(L("Vì sao phải xem lại?", "Why review?"), L("Để bạn chắc chắn không cài nhầm phần mềm lạ. Mọi phiên bản ở đây đều là bản đã duyệt trong danh mục ký số của CA05.", "So you are sure you are not installing anything unexpected. Every version here is an approved one from CA05's signed catalog."));
		border.Margin = new Thickness(0.0, 12.0, 0.0, 0.0);
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(_selNotes);
		stackPanel2.Children.Add(border);
		DockPanel.SetDock(stackPanel2, Dock.Bottom);
		dockPanel2.Children.Add(stackPanel2);
		dockPanel2.Children.Add(_selScroll);
		return new Border
		{
			Child = dockPanel2,
			Margin = new Thickness(12.0, 12.0, 12.0, 0.0),
			Padding = new Thickness(0.0, 4.0, 0.0, 12.0),
			Visibility = Visibility.Collapsed
		};
	}

	private Border SelRow(AppItem a)
	{
		(Border Card, StackPanel Body, System.Windows.Controls.TextBlock Status) tuple = TermsCard(a);
		Border item = tuple.Card;
		StackPanel item2 = tuple.Body;
		System.Windows.Controls.TextBlock item3 = tuple.Status;
		item.Margin = new Thickness(0.0, 0.0, 0.0, 10.0);
		item.Padding = new Thickness(16.0, 12.0, 12.0, 12.0);
		string text = V(a.Catalog.ApprovedVersion);
		string text2;
		if (a.HasUpdate)
		{
			text2 = (InstallerMismatch(a) ? L($"Cập nhật {V(a.Installed)} → {text} · bản trên máy cài bằng kiểu khác (MSI / EXE), trình cài có thể từ chối; CA05 không tự gỡ bản cũ", $"Update {V(a.Installed)} → {text} · the copy on this PC uses a different installer type (MSI / EXE) and the installer may refuse; CA05 never removes the old copy") : L("Cập nhật " + V(a.Installed) + " → " + text, "Update " + V(a.Installed) + " → " + text));
		}
		else
		{
			text2 = (a.IsInstalled ? L("Cài lại đè lên " + V(a.Installed), "Reinstall over " + V(a.Installed)) : L("Cài mới · " + text, "New install · " + text));
		}
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = (a.Catalog.Interactive ? (text2 + L(" · cần bạn thao tác", " · needs your input")) : text2),
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubSubTextBrush");
		((System.Windows.Controls.TextBlock)item2.Children[0]).Text = a.Name;
		FillTermsFor(a, item2, item3, RenderStates);
		item2.Children.Insert(1, textBlock);
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = "×",
			FontSize = 16.0,
			Width = 30.0,
			Height = 30.0,
			Padding = new Thickness(0.0, -2.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		button.ToolTip = L("Bỏ " + a.Name + " khỏi lựa chọn", "Remove " + a.Name + " from the selection");
		AutomationProperties.SetName(button, L("Bỏ " + a.Name, "Remove " + a.Name));
		button.Click += (object _, RoutedEventArgs __) =>
		{
			a.Selected = false;
			RenderStates();
			_agree.Focus();
		};
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		Border border = MiniIcon(a, 44.0);
		border.VerticalAlignment = VerticalAlignment.Top;
		border.Margin = new Thickness(0.0, 0.0, 14.0, 0.0);
		grid.Children.Add(border);
		((System.Windows.Controls.TextBlock)item2.Children[0]).Margin = new Thickness(0.0, 0.0, 36.0, 0.0);
		((System.Windows.Controls.TextBlock)item2.Children[0]).FontSize = 15.0;
		((System.Windows.Controls.TextBlock)item2.Children[0]).FontWeight = FontWeights.Bold;
		item.Child = null;
		Grid.SetColumn(item2, 1);
		grid.Children.Add(item2);
		button.HorizontalAlignment = HorizontalAlignment.Right;
		button.Margin = new Thickness(0.0);
		Grid.SetColumn(button, 1);
		grid.Children.Add(button);
		item.Child = grid;
		return item;
	}

	private void ApplyCompact(bool compact)
	{
		PaintHeaderDensity();
		if (_statusBar != null)
		{
			_statusBar.Padding = (compact ? new Thickness(20.0, 3.0, 20.0, 4.0) : new Thickness(24.0, 7.0, 24.0, 8.0));
		}
		foreach (AppItem item in AllItems())
		{
			item.Card = null;
			item.IconLoaded = false;
		}
		FitGridMode();
		if (!IsOffice && !IsNewPc && !IsHistory && !IsUninstall)
		{
			Render();
		}
		PaintSelection();
		PaintProgress();
	}

	private void PaintHeaderDensity()
	{
		bool flag = !_compact && _cardSize == CardGridLogic.CardSize.Dense;
		_pageSub.Visibility = (_compact ? Visibility.Collapsed : Visibility.Visible);
		_pageSub.TextWrapping = (flag ? TextWrapping.NoWrap : TextWrapping.Wrap);
		_pageSub.MaxHeight = (flag ? 20 : 36);
		PaintBanner();
		if (_header != null)
		{
			Border header = _header;
			Thickness padding;
			if (_compact)
			{
				padding = new Thickness(20.0, 6.0, 20.0, 6.0);
			}
			else
			{
				padding = (flag ? new Thickness(22.0, 6.0, 22.0, 6.0) : new Thickness(22.0, 10.0, 22.0, 10.0));
			}
			header.Padding = padding;
			_pageTitle.FontSize = (_compact ? 17 : (flag ? 20 : 24));
		}
	}

	private bool TermsPending(IEnumerable<AppItem> pick)
	{
		return pick.Any((AppItem a) => UsesWingetShow(a) && !TermsFor(a).IsCompleted);
	}

	private void PaintSelNotices(List<AppItem> pick, string sig)
	{
		if (!(sig == _noticeSig))
		{
			_noticeSig = sig;
			_selNotices.Children.Clear();
			List<string> list = (from a in pick
				where a.Catalog?.Store ?? false
				select a.Name).ToList();
			if (list.Count > 0)
			{
				_selNotices.Children.Add(StoreNotice(list));
			}
			List<string> list2 = (from a in pick.Where((AppItem a) =>
				{
					CatalogApp catalog = a.Catalog;
					return ((object)catalog != null && catalog.Interactive) || a.NeedsClick;
				})
				select a.Name).ToList();
			if (list2.Count > 0)
			{
				_selNotices.Children.Add(Notice(warn: true, L($"{list2.Count} phần mềm cần bạn bấm trong trình cài", (list2.Count == 1) ? "1 app needs you to click in its installer" : $"{list2.Count} apps need you to click in their installer"), L("Trình cài sẽ mở cửa sổ riêng; làm theo cửa sổ đó để cài xong: " + string.Join(", ", list2) + ".", "The installer opens its own window; follow it to finish: " + string.Join(", ", list2) + ".")));
			}
			_selNotices.Visibility = ((_selNotices.Children.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private void PaintSelection()
	{
		if (_selPanel == null)
		{
			return;
		}
		List<AppItem> pick = Picked();
		string text = Signature(pick);
		if (text != _agreeSig && _agree.IsChecked == true)
		{
			_agree.IsChecked = false;
		}
		string text2 = InstallStateSig(pick);
		string text3 = text + "#" + text2;
		if (text3 != _selSig)
		{
			if (text2 != _selStateSig)
			{
				_selRows.Clear();
				_selStateSig = text2;
			}
			_selSig = text3;
			text = text3;
			foreach (AppItem item in _selRows.Keys.Where((AppItem k) => !pick.Contains(k)).ToList())
			{
				_selRows.Remove(item);
			}
			_selList.Children.Clear();
			foreach (AppItem item2 in pick)
			{
				UIElementCollection children = _selList.Children;
				Border element;
				if (!_selRows.TryGetValue(item2, out var value))
				{
					Border border = (_selRows[item2] = SelRow(item2));
					element = border;
				}
				else
				{
					element = value;
				}
				children.Add(element);
			}
			RefreshLangsAsync(pick, text);
		}
		_selPanel.Visibility = ((pick.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		int num = Enumerable.Count(pick, (AppItem a) => a.HasUpdate);
		_selHead.Text = ((num == pick.Count && num > 0) ? L($"Xem lại {pick.Count} ứng dụng sẽ cập nhật", (pick.Count == 1) ? "Review the app to update" : $"Review the {pick.Count} apps to update") : L($"Xem lại {pick.Count} ứng dụng sẽ cài", (pick.Count == 1) ? "Review the app to install" : $"Review the {pick.Count} apps to install"));
		PaintSelNotices(pick, text);
		List<string> list = new List<string>();
		if (pick.Any((AppItem a) => a.IsInstalled && !a.HasUpdate))
		{
			list.Add(L("Cài lại = cài đè, giữ dữ liệu; lỗi thì bản đang dùng được giữ nguyên, CA05 không tự gỡ.", "Reinstall = install over the existing copy, data kept; on failure the current copy is kept, CA05 never removes it."));
		}
		list.Add(L("Windows có thể hỏi quyền quản trị (UAC). Điều khoản thuộc về từng nhà phát hành; đã cài không có nghĩa là đã có bản quyền.", "Windows may ask for administrator permission (UAC). Terms belong to each publisher; installed does not mean licensed."));
		_selNotes.Text = string.Join("\n", list);
		bool flag = TermsPending(pick);
		_agree.IsEnabled = pick.Count > 0 && !LoadBlocks;
		_agree.Visibility = ((pick.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		((System.Windows.Controls.TextBlock)_agree.Content).Text = (flag ? L("Đang đọc điều khoản…", "Reading terms…") : L($"Tôi đồng ý điều khoản của {pick.Count} phần mềm", (pick.Count == 1) ? "I accept the terms of the app" : $"I accept the terms of the {pick.Count} apps"));
		bool flag2 = pick.Count > 0 && !LoadBlocks && !flag && _agree.IsChecked != true;
		_agree.ApplyTemplate();
		if (_agree.Template?.FindName("Box", _agree) is Border border3)
		{
			if (flag2)
			{
				border3.SetResourceReference(Border.BorderBrushProperty, "WarnBrush");
			}
			else
			{
				border3.ClearValue(Border.BorderBrushProperty);
			}
		}
		if (_goHint != null)
		{
			_goHint.Visibility = ((!flag2) ? ((pick.Count > 0) ? Visibility.Hidden : Visibility.Collapsed) : Visibility.Visible);
		}
	}

	private void WireAgree()
	{
		_agree.FontWeight = FontWeights.SemiBold;
		_agree.VerticalAlignment = VerticalAlignment.Center;
		_agree.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		_agree.Checked += (object _, RoutedEventArgs __) =>
		{
			_agreeSig = Signature(Picked());
			RenderStates();
		};
		_agree.Unchecked += (object _, RoutedEventArgs __) =>
		{
			_agreeSig = "";
			RenderStates();
		};
	}

	private Border BuildDetailPane()
	{
		Border border = Panel(_detailBody, new Thickness(12.0, 12.0, 12.0, 0.0));
		border.CornerRadius = new CornerRadius(16.0);
		border.Padding = new Thickness(18.0, 16.0, 18.0, 16.0);
		border.Visibility = Visibility.Collapsed;
		AutomationProperties.SetName(border, L("Chi tiết ứng dụng", "App details"));
		return border;
	}

	private void ShowDetail(AppItem a)
	{
		if (_detail == null || a == null)
		{
			return;
		}
		_detailFor = a;
		_detailBody.Children.Clear();
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		Border border = MiniIcon(a, 52.0);
		border.Margin = new Thickness(0.0, 0.0, 14.0, 0.0);
		DockPanel.SetDock(border, Dock.Left);
		dockPanel.Children.Add(border);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = a.Name,
			FontSize = 19.0,
			FontWeight = FontWeights.Bold,
			TextWrapping = TextWrapping.Wrap
		});
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = ((a.Publisher.Length > 0) ? (a.Category + " · " + a.Publisher) : a.Category),
			FontSize = 13.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubSubTextBrush");
		stackPanel.Children.Add(textBlock);
		dockPanel.Children.Add(stackPanel);
		_detailBody.Children.Add(dockPanel);
		string text = Description(a);
		if (text != null && text.Length > 0)
		{
			_detailBody.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = text,
				FontSize = 13.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
			});
		}
		if (SourceOf(a) != InstallSourceKind.None)
		{
			_detailBody.Children.Add(SourceLine(a));
		}
		string text2 = BlockReason(a);
		if (text2 != null)
		{
			_detailBody.Children.Add(Notice(warn: true, null, text2));
		}
		else
		{
			CatalogApp catalog = a.Catalog;
			if ((object)catalog != null && catalog.Store && a.CanInstall)
			{
				_detailBody.Children.Add(StoreNotice(null));
			}
			else
			{
				if (a.NeedsClick)
				{
					goto IL_033b;
				}
				if (a.CanInstall)
				{
					CatalogApp catalog2 = a.Catalog;
					if ((object)catalog2 != null && catalog2.Interactive)
					{
						goto IL_033b;
					}
				}
			}
		}
		goto IL_0371;
		IL_0371:
		List<(string, string)> list = new List<(string, string)>();
		CatalogApp catalog3 = a.Catalog;
		if ((object)catalog3 != null && catalog3.ApprovedVersion.Length > 0)
		{
			list.Add((L("Phiên bản được duyệt", "Approved version"), V(a.Catalog.ApprovedVersion)));
		}
		int count = list.Count;
		list.Add((L("Trạng thái trên máy", "Status on this PC"), DetailState(a)));
		if (a.Package != null)
		{
			list.Add((L("Giấy phép", "License"), SoftwareCenterText.License(a.Package.License)));
		}
		CatalogApp catalog4 = a.Catalog;
		if ((object)catalog4 != null && catalog4.ApprovedArchitecture.Length > 0)
		{
			list.Add((L("Kiến trúc", "Architecture"), a.Catalog.ApprovedArchitecture));
		}
		if (!string.IsNullOrEmpty(a.Id))
		{
			list.Add((L("Mã gói", "Package ID"), a.Id));
		}
		_detailState = null;
		for (int i = 0; i < list.Count; i++)
		{
			FrameworkElement frameworkElement = PropRow(list[i].Item1, list[i].Item2);
			if (i == count && frameworkElement is StackPanel stackPanel2 && stackPanel2.Children.Count > 0 && stackPanel2.Children[0] is DockPanel dockPanel2 && dockPanel2.Children.Count > 0 && dockPanel2.Children[0] is System.Windows.Controls.TextBlock detailState)
			{
				_detailState = detailState;
			}
			_detailBody.Children.Add(frameworkElement);
		}
		if (a.Package != null)
		{
			string text3 = SoftwareCenterText.LicenseNotice(a.Package.License);
			if (text3 != null && text3.Length > 0)
			{
				_detailBody.Children.Add(Muted(new System.Windows.Controls.TextBlock
				{
					Text = text3,
					FontSize = 12.5,
					TextWrapping = TextWrapping.Wrap,
					Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
				}));
			}
		}
		_detailPick = new System.Windows.Controls.Button
		{
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
			MinHeight = 46.0,
			FontSize = 15.0,
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		_detailPick.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		_detailPick.Click += (object _, RoutedEventArgs __) =>
		{
			if (a.Selectable && !_queue.Contains(a))
			{
				a.Selected = !a.Selected;
				RenderStates();
			}
		};
		_detailBody.Children.Add(_detailPick);
		if (a.Site.Length > 0)
		{
			System.Windows.Controls.Button button = new System.Windows.Controls.Button
			{
				Content = L("Mở trang chính thức", "Open official website"),
				Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
				HorizontalAlignment = HorizontalAlignment.Stretch
			};
			button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
			button.Click += (object _, RoutedEventArgs __) =>
			{
				OpenSite(a);
			};
			_detailBody.Children.Add(button);
		}
		BuyLink buy = a.Package?.Buy;
		if (buy != null && BuyLinkLogic.IsAllowedUrl(buy.Url))
		{
			System.Windows.Controls.Button button2 = new System.Windows.Controls.Button
			{
				Content = buy.Label(LanguageManager.IsEnglish) + " ↗",
				Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
				HorizontalAlignment = HorizontalAlignment.Stretch,
				ToolTip = L("Mở trang mua trên trình duyệt", "Open the purchase page in your browser")
			};
			button2.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
			button2.Click += (object _, RoutedEventArgs __) =>
			{
				OpenBuy(buy.Url);
			};
			_detailBody.Children.Add(button2);
		}
		if (a.Catalog != null)
		{
			var (border2, stackPanel3, status) = TermsCard(a);
			stackPanel3.Children.RemoveAt(0);
			border2.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
			if (a.CanInstall)
			{
				FillTermsFor(a, stackPanel3, status, null, storeNotice: false, 0);
			}
			else
			{
				FillTerms(stackPanel3, status, a.Package?.Publisher ?? "", "", a.Package?.LicenseUrl ?? "", "", null, a.Site);
			}
			_detailBody.Children.Add(border2);
		}
		PaintDetail();
		return;
		IL_033b:
		_detailBody.Children.Add(Notice(warn: true, L("Cần bạn bấm trong trình cài", "Needs your click in the installer"), L("Trình cài mở cửa sổ riêng; làm theo cửa sổ đó để cài xong.", "The installer opens its own window; follow it to finish.")));
		goto IL_0371;
	}

	private void PaintDetail()
	{
		if (_detail == null)
		{
			return;
		}
		bool flag = _detailFor != null && !IsOffice && (_overlay || _dockOpen);
		_detail.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (_detailPick != null && _detailFor != null)
		{
			AppItem detailFor = _detailFor;
			if (_detailState != null)
			{
				_detailState.Text = DetailState(detailFor);
			}
			bool flag2 = detailFor.Selectable && !_queue.Contains(detailFor) && detailFor.State != ItemState.Running;
			_detailPick.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
			System.Windows.Controls.Button detailPick = _detailPick;
			string content;
			if (detailFor.Selected)
			{
				content = L("Bỏ chọn", "Deselect");
			}
			else if (detailFor.HasUpdate)
			{
				content = L("+ Chọn để cập nhật", "+ Select to update");
			}
			else
			{
				content = (detailFor.IsInstalled ? L("+ Chọn để cài lại", "+ Select to reinstall") : L("+ Chọn để cài", "+ Select to install"));
			}
			detailPick.Content = content;
			_detailPick.SetResourceReference(FrameworkElement.StyleProperty, detailFor.Selected ? "HubBtnSoft" : "HubBtnMain");
		}
	}

	private static string Description(AppItem a)
	{
		return (((!LanguageManager.IsEnglish) ? a.Package?.DescriptionVi : a.Package?.DescriptionEn) ?? "").Trim();
	}

	private string DetailState(AppItem a)
	{
		if (_inventoryAvailable)
		{
			if (!a.HasUpdate)
			{
				if (!a.IsInstalled)
				{
					return L("Chưa cài", "Not installed");
				}
				return L("Đã cài " + V(a.Installed), "Installed " + V(a.Installed)) + ((a.HoldNote.Length > 0) ? ("\n" + a.HoldNote) : "");
			}
			return L(V(a.Installed) + " → bản mới " + V(a.Available), V(a.Installed) + " → new " + V(a.Available));
		}
		return L("Chưa rõ", "Unknown");
	}

	private static FrameworkElement PropRow(string label, string value)
	{
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 8.0)
		};
		System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
		{
			Text = value,
			FontSize = 13.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap,
			TextAlignment = TextAlignment.Right,
			MaxWidth = 200.0,
			Margin = new Thickness(12.0, 0.0, 0.0, 0.0)
		};
		DockPanel.SetDock(element, Dock.Right);
		dockPanel.Children.Add(element);
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = label,
			FontSize = 13.5,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubSubTextBrush");
		dockPanel.Children.Add(textBlock);
		Line line = new Line
		{
			X2 = 1.0,
			Stretch = Stretch.Fill,
			StrokeThickness = 1.0,
			StrokeDashArray = new DoubleCollection { 3.0, 3.0 }
		};
		line.SetResourceReference(Shape.StrokeProperty, "HubCardBorderBrush");
		return new StackPanel
		{
			Children = 
			{
				(UIElement)dockPanel,
				(UIElement)line
			}
		};
	}

	private bool Consented(List<AppItem> pick)
	{
		if (_agree.IsChecked == true && pick.Count > 0 && _agreeSig == Signature(pick))
		{
			return !TermsPending(pick);
		}
		return false;
	}

	private static string PageTitle(string section)
	{
		return section;
	}

	private Border BuildStatusBar()
	{
		_statusText.FontSize = 12.5;
		_statusText.TextTrimming = TextTrimming.CharacterEllipsis;
		_statusText.VerticalAlignment = VerticalAlignment.Center;
		Muted(_statusText);
		DockPanel dockPanel = new DockPanel();
		_wingetPill.Margin = new Thickness(10.0, 0.0, 0.0, 0.0);
		DockPanel.SetDock(_wingetPill, Dock.Right);
		dockPanel.Children.Add(_wingetPill);
		System.Windows.Controls.Button element = BuildSyncButton();
		DockPanel.SetDock(element, Dock.Right);
		dockPanel.Children.Add(element);
		dockPanel.Children.Add(_statusDot);
		dockPanel.Children.Add(_statusText);
		Border border = new Border();
		border.Child = dockPanel;
		border.Padding = new Thickness(24.0, 7.0, 24.0, 8.0);
		border.BorderThickness = new Thickness(0.0, 1.0, 0.0, 0.0);
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		return border;
	}

	private void PaintStatusBar()
	{
		_statusText.ToolTip = null;
		string name;
		if (AppsBusy)
		{
			var (text, text2, _) = BusyHead();
			_statusText.Text = text + " · " + text2 + L(" · Đừng đóng cửa sổ khi ứng dụng đang cài", " · Do not close this window while apps are installing") + (_rebootPendingMsi ? L(" · Windows đang chờ khởi động lại: gói MSI có thể lỗi, nếu lỗi hãy khởi động lại máy rồi cài lại", " · Windows is waiting to restart: MSI packages may fail; if so, restart the PC and install again") : "");
			WizardHost unWiz = _unWiz;
			if (unWiz != null && unWiz.IsRunning)
			{
				System.Windows.Controls.TextBlock statusText = _statusText;
				statusText.Text = statusText.Text + " · " + UnStatusLine();
			}
			name = (_rebootPendingMsi ? "WarnBrush" : "AccentBrush");
		}
		else
		{
			WizardHost unWiz2 = _unWiz;
			if ((unWiz2 != null && unWiz2.IsRunning) || _unBusy)
			{
				_statusText.Text = UnStatusLine() + L(" · Chuyển sang trang khác vẫn chạy tiếp", " · Keeps running while you use other pages");
				name = "AccentBrush";
			}
			else if (_loading && _apps.Count == 0)
			{
				_statusText.Text = L("Đang tải danh mục phần mềm đã duyệt…", "Loading the approved software catalog…");
				name = "AccentBrush";
			}
			else
			{
				string resumeNote = ResumeNote;
				if (resumeNote != null)
				{
					_statusText.Text = resumeNote;
					name = "WarnBrush";
				}
				else if (_usingSignedCatalog)
				{
					int value = Enumerable.Count(_apps, (AppItem a) => a.IsInstalled);
					_statusText.ToolTip = HubListLogic.CatalogLine(_catalogModel?.Revision ?? 0, _catalogModel?.IssuedAt ?? 0, ApiSigner.UnixNow(), _catalogSource, LanguageManager.IsEnglish) + L(" · đã kiểm chữ ký", " · signature verified");
					_statusText.Text = ((_catalogSource == "cache") ? L("Danh sách phần mềm đã kiểm tra an toàn (bản lưu trên máy)", "Safety-checked app list (saved copy)") : L("Danh sách phần mềm đã kiểm tra an toàn", "Safety-checked app list")) + (LoadBlocks ? L(" · đang đọc phần mềm đã cài…", " · reading installed apps…") : L($" · {value} phần mềm đã cài", $" · {value} apps installed"));
					name = "OkBrush";
				}
				else
				{
					_statusText.Text = L("Chưa tải được danh sách phần mềm (cần mạng)", "Could not load the app list (internet required)");
					name = "WarnBrush";
				}
			}
		}
		_statusDot.SetResourceReference(Shape.FillProperty, name);
		PaintSyncButtons();
		bool flag = _loading && !_hasWinget;
		System.Windows.Controls.TextBlock wingetPillText = _wingetPillText;
		string text3;
		if (_hasWinget)
		{
			text3 = L("● SẴN SÀNG CÀI", "● READY TO INSTALL");
		}
		else
		{
			text3 = (flag ? L("● ĐANG KIỂM TRA", "● CHECKING") : L("● THIẾU CÔNG CỤ CÀI", "● INSTALL TOOL MISSING"));
		}
		wingetPillText.Text = text3;
		Border wingetPill = _wingetPill;
		DependencyProperty backgroundProperty = Border.BackgroundProperty;
		string name2;
		if (_hasWinget)
		{
			name2 = "OkBgBrush";
		}
		else
		{
			name2 = (flag ? "AccentSoftBrush" : "WarnBgBrush");
		}
		wingetPill.SetResourceReference(backgroundProperty, name2);
		System.Windows.Controls.TextBlock wingetPillText2 = _wingetPillText;
		DependencyProperty foregroundProperty = System.Windows.Controls.TextBlock.ForegroundProperty;
		string name3;
		if (_hasWinget)
		{
			name3 = "OkBrush";
		}
		else
		{
			name3 = (flag ? "AccentBrush" : "WarnBrush");
		}
		wingetPillText2.SetResourceReference(foregroundProperty, name3);
	}

	private string UnStatusLine()
	{
		WizardHost unWiz = _unWiz;
		if (unWiz == null || !unWiz.IsRunning)
		{
			return L("Đang xoá tàn dư / hoàn tác", "Deleting leftovers / undoing");
		}
		(int, int) runCounts = _unWiz.RunCounts;
		return L($"Đang gỡ phần mềm · xong {runCounts.Item1}/{runCounts.Item2}", $"Uninstalling · done {runCounts.Item1}/{runCounts.Item2}");
	}

	private Border BuildPopularBanner()
	{
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = L("Bộ phần mềm thiết yếu cho máy mới", "Essential apps for a new PC"),
			FontSize = 19.0,
			FontWeight = FontWeights.Bold,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextBrush");
		_bannerDesc = new System.Windows.Controls.TextBlock
		{
			FontSize = 13.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		_bannerDesc.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubSubTextBrush");
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 16.0, 0.0)
		};
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(_bannerDesc);
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Cài nhanh 1 chạm", "One-click setup"),
			FontSize = 14.5,
			FontWeight = FontWeights.Bold,
			Padding = new Thickness(22.0, 10.0, 22.0, 10.0),
			VerticalAlignment = VerticalAlignment.Center,
			Cursor = Cursors.Hand
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		button.ToolTip = L("Mở Thiết lập máy mới với bộ cơ bản chọn sẵn. Bạn xem lại, đồng ý điều khoản rồi bấm Chạy — tiến trình hiện ở cột phải, dừng lúc nào cũng được.", "Opens New PC setup with the basic set pre-selected. Review it, accept the terms, then press Run — progress shows in the right column and can be stopped at any time.");
		button.Click += (object _, RoutedEventArgs __) =>
		{
			OneClickNewPc();
		};
		DockPanel dockPanel = new DockPanel();
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		dockPanel.Children.Add(stackPanel);
		_banner = new Border
		{
			Child = dockPanel,
			CornerRadius = new CornerRadius(16.0),
			Padding = new Thickness(26.0, 20.0, 22.0, 20.0),
			Margin = new Thickness(22.0, 0.0, 22.0, 12.0),
			Visibility = Visibility.Collapsed,
			BorderThickness = new Thickness(1.0)
		};
		_banner.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		_banner.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		return _banner;
	}

	private void PaintBanner()
	{
		if (_banner != null)
		{
			bool flag = _navKey == "*popular" && !_compact;
			_banner.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			if (flag)
			{
				_bannerDesc.Text = L("Bộ cơ bản cho Win mới chọn sẵn (bản đã duyệt trong danh mục ký số). Đã cài thì tự bỏ qua; lỗi app nào báo app đó, không dừng cả bộ.", "The basic set for a fresh Windows, pre-selected (approved versions from the signed catalog). Installed apps are skipped; a failure is reported for that app only, the rest continue.");
			}
		}
	}

	private void SnapshotShortcuts()
	{
		_lnkBefore = DesktopShortcutLogic.Snapshot(StartMenuDirs, DesktopDirs);
	}

	private async Task EnsureDesktopShortcut(AppItem a)
	{
		ForgetLaunch(a);
		HashSet<string> before = _lnkBefore;
		_lnkBefore = null;
		if (before == null || a.State != ItemState.Done || !a.ResultOk || a.Action != WingetAction.Install || a.Reinstall)
		{
			return;
		}
		string name = a.Name;
		string alt = a.Catalog?.Name ?? "";
		try
		{
			if (await Task.Run(() =>
			{
				HashSet<string> startMenuNow = DesktopShortcutLogic.Snapshot(StartMenuDirs);
				HashSet<string> hashSet = DesktopShortcutLogic.Snapshot(null, DesktopDirs);
				string text = DesktopDirs[0];
				if (string.IsNullOrEmpty(text))
				{
					return 0;
				}
				if (hashSet.Any((string d) => !before.Contains(d)))
				{
					return 0;
				}
				int num = 0;
				foreach (string item in DesktopShortcutLogic.Pick(before, startMenuNow, name, alt))
				{
					if (!DesktopShortcutLogic.DesktopHas(before, hashSet, System.IO.Path.GetFileName(item)))
					{
						try
						{
							File.Copy(item, System.IO.Path.Combine(text, System.IO.Path.GetFileName(item)), overwrite: false);
							num++;
						}
						catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException)
						{
							Diag.Silent("InstallHub.DesktopShortcut", ex2);
						}
					}
				}
				return num;
			}) > 0)
			{
				a.AppendResult(() => L(" · đã tạo lối tắt trên Desktop", " · desktop shortcut created"));
			}
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			Diag.Silent("InstallHub.DesktopShortcut", ex);
		}
	}

	private static InstallSourceKind SourceOf(AppItem a)
	{
		return (a?.Catalog?.Source).GetValueOrDefault();
	}

	private static bool UsesWingetShow(AppItem a)
	{
		if (!a.Direct)
		{
			CatalogApp catalog = a.Catalog;
			if ((object)catalog == null)
			{
				return true;
			}
			return !catalog.Store;
		}
		return false;
	}

	private static string V(string ver)
	{
		if (!string.IsNullOrEmpty(ver))
		{
			if (!char.IsDigit(ver[0]))
			{
				return VerText(ver);
			}
			return "v" + ver;
		}
		return "";
	}

	private static string VerText(string ver)
	{
		if (!StoreInstall.IsLatest(ver))
		{
			return ver;
		}
		return L("bản mới nhất", "latest version");
	}

	private FrameworkElement SourceLine(AppItem a)
	{
		InstallSourceKind installSourceKind = SourceOf(a);
		(string Vi, string En) tuple = InstallSourceText.Label(installSourceKind);
		string item = tuple.Vi;
		string item2 = tuple.En;
		long valueOrDefault = (a.Catalog?.DirectVersion?.Size).GetValueOrDefault();
		string text = L(item, item2) + ((valueOrDefault > 0) ? (" · " + Size(valueOrDefault)) : "");
		SymbolIcon symbolIcon = new SymbolIcon();
		SymbolIcon symbolIcon2 = symbolIcon;
		symbolIcon2.Symbol = installSourceKind switch
		{
			InstallSourceKind.Direct => SymbolRegular.ShieldCheckmark24, 
			InstallSourceKind.Store => SymbolRegular.StoreMicrosoft24, 
			_ => SymbolRegular.Box24, 
		};
		symbolIcon.FontSize = 14.0;
		symbolIcon.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		symbolIcon.VerticalAlignment = VerticalAlignment.Center;
		SymbolIcon symbolIcon3 = symbolIcon;
		symbolIcon3.SetResourceReference(Control.ForegroundProperty, (installSourceKind == InstallSourceKind.Direct) ? "OkBrush" : "TextMutedBrush");
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = text,
			FontSize = 12.5,
			TextTrimming = TextTrimming.CharacterEllipsis,
			ToolTip = text,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextBrush");
		DockPanel dockPanel = new DockPanel();
		DockPanel.SetDock(symbolIcon3, Dock.Left);
		dockPanel.Children.Add(symbolIcon3);
		dockPanel.Children.Add(textBlock);
		Border border = new Border
		{
			Child = dockPanel,
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness(8.0, 3.0, 10.0, 4.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			Margin = new Thickness(0.0, 4.0, 0.0, 2.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		AutomationProperties.SetName(border, L("Nguồn cài: " + text, "Install source: " + text));
		switch (installSourceKind)
		{
		case InstallSourceKind.Winget:
			border.ToolTip = L("winget tải trình cài từ nhà phát hành và kiểm mã băm SHA-256 theo kho winget.", "winget downloads the publisher's installer and checks its SHA-256 hash against the winget repository.");
			break;
		case InstallSourceKind.Direct:
			border.ToolTip = L("CA05 tải trình cài gốc từ nhà phát hành, kiểm SHA-256 và chữ ký số rồi mới chạy.", "CA05 downloads the original installer from the publisher and checks SHA-256 and the digital signature before running it.");
			break;
		}
		return border;
	}

	private static Border Notice(bool warn, string title, string body, UIElement extra = null)
	{
		StackPanel stackPanel = new StackPanel();
		if (!string.IsNullOrEmpty(title))
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = title,
				FontSize = 13.0,
				FontWeight = FontWeights.SemiBold,
				TextWrapping = TextWrapping.Wrap
			};
			textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextBrush");
			stackPanel.Children.Add(textBlock);
		}
		if (!string.IsNullOrEmpty(body))
		{
			System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock
			{
				Text = body,
				FontSize = 12.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, (!string.IsNullOrEmpty(title)) ? 2 : 0, 0.0, 0.0)
			};
			textBlock2.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextBrush");
			stackPanel.Children.Add(textBlock2);
		}
		if (extra != null)
		{
			stackPanel.Children.Add(extra);
		}
		SymbolIcon symbolIcon = new SymbolIcon
		{
			Symbol = (warn ? SymbolRegular.Warning24 : SymbolRegular.Info24),
			FontSize = 18.0,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top
		};
		symbolIcon.SetResourceReference(Control.ForegroundProperty, warn ? "WarnBrush" : "AccentBrush");
		DockPanel dockPanel = new DockPanel();
		DockPanel.SetDock(symbolIcon, Dock.Left);
		dockPanel.Children.Add(symbolIcon);
		dockPanel.Children.Add(stackPanel);
		Border border = new Border();
		border.Child = dockPanel;
		border.CornerRadius = new CornerRadius(8.0);
		border.BorderThickness = new Thickness(1.0);
		border.Padding = new Thickness(12.0, 10.0, 12.0, 10.0);
		border.Margin = new Thickness(0.0, 0.0, 0.0, 8.0);
		border.SetResourceReference(Border.BackgroundProperty, warn ? "WarnBgBrush" : "AccentSoftBrush");
		border.SetResourceReference(Border.BorderBrushProperty, warn ? "WarnBrush" : "AccentBrush");
		return border;
	}

	private static WrapPanel LinkRow(params (string Url, string Text)[] links)
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		for (int i = 0; i < links.Length; i++)
		{
			var (url, text) = links[i];
			if (!SoftwareCatalogParser.IsHttps(url))
			{
				continue;
			}
			Hyperlink hyperlink = new Hyperlink(new Run(text))
			{
				ToolTip = url
			};
			hyperlink.Click += (object _, RoutedEventArgs __) =>
			{
				try
				{
					SoftwareCenterService.OpenUrl(url);
				}
				catch (Exception ex)
				{
					Diag.Silent("InstallHub.Link", ex);
				}
			};
			wrapPanel.Children.Add(new System.Windows.Controls.TextBlock(hyperlink)
			{
				Margin = new Thickness(0.0, 0.0, 16.0, 0.0),
				FontSize = 12.5
			});
		}
		return wrapPanel;
	}

	private static Border StoreNotice(IReadOnlyCollection<string> names)
	{
		string text = ((names == null || names.Count == 0) ? "" : string.Join(", ", names));
		string body = L("Microsoft Store tự kiểm tra và cài phần mềm này. Cần mạng; có thể mất vài phút. Tiến trình hiện ở Hàng đợi.", "Microsoft Store checks and installs this app itself. Needs internet; may take a few minutes. Progress shows in the Queue.");
		StackPanel stackPanel = new StackPanel();
		if (text.Length > 0)
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = L("Áp dụng cho: " + text, "Applies to: " + text),
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
			};
			textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextBrush");
			stackPanel.Children.Add(textBlock);
		}
		stackPanel.Children.Add(LinkRow(("https://www.microsoft.com/storedocs/terms-of-sale", L("Điều khoản Microsoft Store", "Microsoft Store terms")), ("https://www.microsoft.com/servicesagreement", L("Thỏa thuận dịch vụ Microsoft", "Microsoft Services Agreement"))));
		Border border = Notice(warn: false, L("Cài từ Microsoft Store", "Install from Microsoft Store"), body, stackPanel);
		AutomationProperties.SetName(border, L("Thông báo cài từ Microsoft Store", "Microsoft Store install notice"));
		return border;
	}

	private void FillTermsFor(AppItem a, StackPanel body, System.Windows.Controls.TextBlock status, Action onRead = null, bool storeNotice = false, int sourceAt = 1)
	{
		body.Children.Insert(Math.Min(sourceAt, body.Children.Count), SourceLine(a));
		string license = ((a.Package != null) ? SoftwareCenterText.License(a.Package.License) : "");
		if (a.Direct)
		{
			SoftwarePackage directPackage = a.Catalog.DirectPackage;
			FillTerms(body, status, directPackage?.Publisher ?? "", license, directPackage?.LicenseUrl ?? "", "", null, a.Site);
			return;
		}
		CatalogApp catalog = a.Catalog;
		if ((object)catalog != null && catalog.Store)
		{
			FillTerms(body, status, a.Publisher, license, a.Package?.LicenseUrl ?? "", "https://privacy.microsoft.com/privacystatement", null, a.Site);
			body.Children.Add(LinkRow((StoreInstall.PageUrl(a.Id), L("Trang ứng dụng trên Microsoft Store", "App page on Microsoft Store"))));
			if (storeNotice)
			{
				Border border = StoreNotice(null);
				border.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
				body.Children.Add(border);
			}
		}
		else if (_hasWinget && a.CanInstall)
		{
			LoadWingetTerms(a, body, status).ContinueWith((Task _) => Dispatcher.BeginInvoke((Action)(() =>
			{
				onRead?.Invoke();
			})));
		}
		else
		{
			FillTerms(body, status, a.Package?.Publisher ?? "", license, a.Package?.LicenseUrl ?? "", "", null, a.Site);
		}
	}

	private (Border Card, StackPanel Body, System.Windows.Controls.TextBlock Status) TermsCard(AppItem a)
	{
		StackPanel stackPanel = new StackPanel();
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = (a.HasUpdate ? L($"{a.Name} — cập nhật {a.Installed} → {a.Available}", $"{a.Name} — update {a.Installed} → {a.Available}") : (a.IsInstalled ? L(a.Name + " — cài lại đè lên bản " + a.Installed, a.Name + " — reinstall over " + a.Installed) : a.Name)),
			FontWeight = FontWeights.SemiBold,
			FontSize = 14.0,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextBrush");
		stackPanel.Children.Add(textBlock);
		System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock
		{
			Text = L("Đang đọc điều khoản…", "Reading terms…"),
			FontSize = 12.5,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
			TextWrapping = TextWrapping.Wrap
		};
		textBlock2.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextMutedBrush");
		stackPanel.Children.Add(textBlock2);
		Border border = new Border();
		border.Child = stackPanel;
		border.Padding = new Thickness(14.0, 10.0, 14.0, 10.0);
		border.Margin = new Thickness(0.0, 0.0, 0.0, 8.0);
		border.CornerRadius = new CornerRadius(14.0);
		border.BorderThickness = new Thickness(1.0);
		border.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "HubCardBorderBrush");
		return (Card: border, Body: stackPanel, Status: textBlock2);
	}

	private Task<WingetShowInfo> TermsFor(AppItem a)
	{
		if (_termsCache.TryGetValue(a.Id, out var value) && (!value.IsCompleted || (!value.IsFaulted && value.Result != null)))
		{
			return value;
		}
		string ver = a.Catalog?.ApprovedVersion ?? "";
		value = Task.Run(async () =>
		{
			await TermsGate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
			try
			{
				var (wingetShowInfo, r) = AppCenterService.Show(a.Id, ver);
				return (!wingetShowInfo.Parsed && WingetLogic.ShouldRetryWithoutVersion(WingetLogic.ShowArgs(a.Id, ver), r, cancelled: false)) ? AppCenterService.Show(a.Id).Info : wingetShowInfo;
			}
			catch (Exception ex)
			{
				Diag.Silent("InstallHub.Terms", ex);
				return (WingetShowInfo)null;
			}
			finally
			{
				TermsGate.Release();
			}
		});
		return _termsCache[a.Id] = value;
	}

	private void PrefetchTerms()
	{
		foreach (AppItem item in from x in AllItems()
			where x.Selected && x.Selectable && UsesWingetShow(x)
			select x)
		{
			TermsFor(item);
		}
	}

	private async Task LoadWingetTerms(AppItem a, StackPanel body, System.Windows.Controls.TextBlock status)
	{
		WingetShowInfo info = null;
		try
		{
			info = await TermsFor(a);
		}
		catch (Exception ex)
		{
			Diag.Silent("InstallHub.Terms", ex);
		}
		await Dispatcher.InvokeAsync(() =>
		{
			if (info == null || !info.Parsed)
			{
				FillTerms(body, status, "", "", "", "", null, a.Site, L("Chưa đọc được điều khoản của phần mềm này — xem trên trang chính thức.", "Couldn't read the terms for this app — see the official website."));
			}
			else
			{
				FillTerms(body, status, info.Publisher, info.License, info.LicenseUrl, info.PrivacyUrl, info.Agreements, a.Site);
			}
		});
	}

	private void FillTerms(StackPanel body, System.Windows.Controls.TextBlock status, string publisher, string license, string licenseUrl, string privacyUrl, IEnumerable<string> agreements, string site, string note = "")
	{
		List<string> list = new List<string>();
		if (publisher.Length > 0)
		{
			list.Add(L("Nhà phát hành: " + publisher, "Publisher: " + publisher));
		}
		if (license.Length > 0)
		{
			list.Add(L("Giấy phép: " + license, "License: " + license));
		}
		System.Windows.Controls.TextBlock textBlock = status;
		string text;
		if (note.Length > 0)
		{
			text = note;
		}
		else
		{
			text = ((list.Count > 0) ? string.Join("   ·   ", list) : L("Không có thông tin giấy phép.", "No license information."));
		}
		textBlock.Text = text;
		WrapPanel links = new WrapPanel
		{
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		Link(licenseUrl, L("Điều khoản / giấy phép", "Terms / license"));
		Link(privacyUrl, L("Quyền riêng tư", "Privacy"));
		Link(site, L("Trang chính thức", "Official website"));
		if (links.Children.Count > 0)
		{
			body.Children.Add(links);
		}
		List<string> lines = (agreements ?? Enumerable.Empty<string>()).ToList();
		StackPanel more = new StackPanel
		{
			Visibility = Visibility.Collapsed
		};
		System.Windows.Controls.Button toggle;
		if (lines.Count > 0)
		{
			toggle = new System.Windows.Controls.Button
			{
				FontSize = 12.5,
				Padding = new Thickness(8.0, 2.0, 8.0, 3.0),
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
				HorizontalAlignment = HorizontalAlignment.Left
			};
			toggle.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
			toggle.Click += (object _, RoutedEventArgs __) =>
			{
				more.Visibility = ((more.Visibility == Visibility.Visible) ? Visibility.Collapsed : Visibility.Visible);
				Paint();
			};
			Paint();
			System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock
			{
				Text = L("Điều khoản gốc từ nhà phát hành (tiếng Anh):", "Original terms from the publisher (English):"),
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold,
				Margin = new Thickness(0.0, 6.0, 0.0, 2.0),
				TextWrapping = TextWrapping.Wrap
			};
			textBlock2.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextBrush");
			more.Children.Add(textBlock2);
			body.Children.Add(toggle);
			body.Children.Add(more);
		}
		foreach (string item in lines)
		{
			int num = item.IndexOf("https://", StringComparison.OrdinalIgnoreCase);
			System.Windows.Controls.TextBlock textBlock3 = new System.Windows.Controls.TextBlock
			{
				TextWrapping = TextWrapping.Wrap,
				FontSize = 12.5,
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
			};
			textBlock3.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextMutedBrush");
			if (num >= 0)
			{
				string url = item.Substring(num).Split(' ')[0];
				textBlock3.Inlines.Add(new Run(item.Substring(0, num)));
				Hyperlink hyperlink = new Hyperlink(new Run(url));
				hyperlink.Click += (object _, RoutedEventArgs __) =>
				{
					try
					{
						SoftwareCenterService.OpenUrl(url);
					}
					catch (Exception ex)
					{
						Diag.Silent("InstallHub.TermsLink", ex);
					}
				};
				textBlock3.Inlines.Add(hyperlink);
			}
			else
			{
				textBlock3.Text = item;
			}
			more.Children.Add(textBlock3);
		}
		void Link(string text2, string text3)
		{
			if (SoftwareCatalogParser.IsHttps(text2))
			{
				Hyperlink hyperlink2 = new Hyperlink(new Run(text3))
				{
					ToolTip = text2
				};
				hyperlink2.Click += (object _, RoutedEventArgs __) =>
				{
					try
					{
						SoftwareCenterService.OpenUrl(text2);
					}
					catch (Exception ex)
					{
						Diag.Silent("InstallHub.TermsLink", ex);
					}
				};
				links.Children.Add(new System.Windows.Controls.TextBlock(hyperlink2)
				{
					Margin = new Thickness(0.0, 0.0, 16.0, 0.0),
					FontSize = 12.5
				});
			}
		}
		void Paint()
		{
			toggle.Content = ((more.Visibility == Visibility.Visible) ? L("Ẩn điều khoản gốc", "Hide original terms") : L($"Xem điều khoản gốc của nhà phát hành ({lines.Count} mục, tiếng Anh)", $"Show the publisher's original terms ({lines.Count} items, English)"));
		}
	}

	private Border BuildUnSkipBar()
	{
		_unSkipText = new System.Windows.Controls.TextBlock
		{
			FontSize = 13.0,
			TextWrapping = TextWrapping.Wrap,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
		};
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Bỏ qua mục này", "Skip this item"),
			Padding = new Thickness(12.0, 4.0, 12.0, 5.0),
			VerticalAlignment = VerticalAlignment.Center,
			ToolTip = L("Kết thúc trình gỡ này (cả các tiến trình con) rồi chuyển sang phần mềm tiếp theo. Mục được ghi Đã dừng.", "End this uninstaller (and its child processes), then move on to the next app. The item is marked Stopped.")
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		button.Click += (object _, RoutedEventArgs e) =>
		{
			e.Handled = true;
			AskUnSkip();
		};
		DockPanel dockPanel = new DockPanel();
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		dockPanel.Children.Add(_unSkipText);
		Border border = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(12.0, 8.0, 12.0, 8.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
			Child = dockPanel,
			Visibility = Visibility.Collapsed
		};
		border.SetResourceReference(Border.BackgroundProperty, "WarnBgBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "WarnBrush");
		return _unSkipBar = border;
	}

	private void BeginUnSkipWatch(string name, CancellationTokenSource skip)
	{
		Dispatcher.BeginInvoke((Action)(() =>
		{
			_unSkipCts = skip;
			_unSkipName = name ?? "";
			_unSkipStart = DateTime.Now;
			_unSkipInteractive = false;
			_unSkipTick?.Stop();
			_unSkipTick = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(1L)
			};
			_unSkipTick.Tick += (object? _, EventArgs __) =>
			{
				PaintUnSkip();
			};
			_unSkipTick.Start();
			PaintUnSkip();
		}));
	}

	private void EndUnSkipWatch()
	{
		Dispatcher.BeginInvoke((Action)(() =>
		{
			_unSkipTick?.Stop();
			_unSkipTick = null;
			_unSkipCts = null;
			PaintUnSkip();
		}));
	}

	private void PaintUnSkip()
	{
		if (_unSkipBar != null)
		{
			bool flag = UninstallFlow.ShowSkip(_unSkipCts != null && !_unSkipCts.IsCancellationRequested, _unSkipInteractive, DateTime.Now - _unSkipStart);
			_unSkipBar.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			if (flag)
			{
				_unSkipText.Text = L("Đang chờ trình gỡ của " + _unSkipName + ".", "Waiting for the " + _unSkipName + " uninstaller.");
			}
		}
	}

	private void AskUnSkip()
	{
		CancellationTokenSource unSkipCts = _unSkipCts;
		if (unSkipCts == null || unSkipCts.IsCancellationRequested)
		{
			return;
		}
		string unSkipName = _unSkipName;
		if (AppDialog.Show(this, L("Kết thúc trình gỡ của " + unSkipName + " (cả các tiến trình con) và bỏ qua mục này?\n\nPhần mềm có thể chưa gỡ xong; nếu đã gỡ dở, CA05 vẫn quét tàn dư để bạn chọn xoá.", "End the " + unSkipName + " uninstaller (and its child processes) and skip this item?\n\nThe app may not be fully removed; if it was partly removed, CA05 still scans for leftovers for you to pick."), L("Bỏ qua mục này", "Skip this item"), System.Windows.MessageBoxButton.YesNo, MessageBoxImage.Question, System.Windows.MessageBoxResult.No) == System.Windows.MessageBoxResult.Yes && unSkipCts == _unSkipCts)
		{
			try
			{
				unSkipCts.Cancel();
			}
			catch (ObjectDisposedException)
			{
			}
			PaintUnSkip();
		}
	}

	private void RenderUninstallPage()
	{
		_pageTitle.Text = PageTitle(L("Gỡ cài đặt", "Uninstall"));
		_pageSub.Text = L("Gỡ sạch phần mềm: chạy trình gỡ, tìm phần còn sót, bạn chọn xoá (có Hoàn tác).", "Remove apps cleanly: runs the uninstaller, finds leftovers, you choose what to delete (with Undo).");
		ClearGrid();
		_unWiz?.SetSearch(_query.Text);
		PaintUninstall();
		RenderStates();
	}

	private static (List<InstalledApp>, Dictionary<string, DateTime>) LoadInstalledApps()
	{
		List<SysInfoWpf.Services.UninstallEntry> list = UninstallEngine.ListAll();
		List<BloatwareItem> list2;
		try
		{
			list2 = BloatwareService.ScanBloatwareAsync(null, includeAllStoreApps: true).GetAwaiter().GetResult() ?? new List<BloatwareItem>();
		}
		catch (Exception ex)
		{
			Diag.Log("Uninstall", "Warn", "scan bloat", ex);
			list2 = new List<BloatwareItem>();
		}
		Dictionary<string, BloatwareItem> dictionary = (from b in list2
			where !b.IsAppx
			group b by ToolsSearchCore.Normalize(b.Name)).ToDictionary((IGrouping<string, BloatwareItem> g) => g.Key, (IGrouping<string, BloatwareItem> g) => g.First());
		Dictionary<string, DateTime> dictionary2 = UninstallEngine.PrefetchIndex();
		HashSet<string> hashSet = UninstallLogic.SharedUninstallers(list.Select((SysInfoWpf.Services.UninstallEntry x) => x.Uninstall));
		List<(string, string, DateTime)> list3;
		try
		{
			list3 = (from j in InstallJobStore.Load(InstallJobStore.DefaultPath).Jobs.Where((InstallJob j) =>
				{
					bool flag2 = j.State == JobState.Done;
					if (flag2)
					{
						string action = j.Action;
						bool flag3 = ((action == "install" || action == "reinstall") ? true : false);
						flag2 = flag3;
					}
					return flag2;
				})
				select (j.Name ?? "", j.WingetId ?? "", UpdatedUtc: j.UpdatedUtc)).ToList();
		}
		catch (Exception ex2)
		{
			Diag.Silent("Uninstall.history", ex2);
			list3 = new List<(string, string, DateTime)>();
		}
		bool isElevated = ElevationService.IsElevated;
		DateTime now = DateTime.Now;
		List<InstalledApp> list4 = new List<InstalledApp>();
		foreach (SysInfoWpf.Services.UninstallEntry item in list)
		{
			dictionary.TryGetValue(ToolsSearchCore.Normalize(item.Name), out var value);
			bool flag = UninstallLogic.IsSystem(item.Name, item.SystemComponent, item.ParentKey, item.ReleaseType) || item.NoRemove;
			InstalledApp installedApp = new InstalledApp
			{
				Name = item.Name,
				Publisher = item.Publisher,
				Version = item.Version,
				InstallDir = item.Location,
				KeyName = item.KeyName,
				UninstallCmd = item.Uninstall,
				QuietCmd = item.Quiet,
				SizeBytes = item.SizeKb * 1024,
				InstallDate = (UninstallLogic.ParseDate(item.InstallDate) ?? UninstallLogic.InstallDateOf(item.InstallDate, UninstallLogic.HistoryDate(item.Name, list3, UninstallEngine.CleanName), UninstallEngine.FolderCreated(item), item.KeyWritten, now)),
				SystemComp = flag,
				Runtime = UninstallLogic.IsRuntime(item.Name),
				NoRemove = item.NoRemove,
				Bloat = (value != null),
				BloatRecommended = (value != null && value.Safety == BloatwareSafety.Recommended),
				Bloatware = value,
				Silent = UninstallLogic.ShowSilent(UninstallLogic.KnownSilent(item.Uninstall, item.Quiet, item.KeyName), UninstallEngine.IsMsi(item), item.Hive == RegistryHive.LocalMachine, isElevated),
				Broken = (!item.NoRemove && !flag && UninstallLogic.IsBroken(item.Uninstall, File.Exists)),
				Exe = UninstallLogic.ExeFromIcon(item.DisplayIcon),
				Entry = item,
				SharedUninstaller = hashSet.Contains(UninstallLogic.ExePart(item.Uninstall))
			};
			installedApp.LastUsed = UninstallLogic.LastUsed(installedApp.Exe, dictionary2);
			list4.Add(installedApp);
		}
		UnMarkAv(list4);
		List<InstalledApp> store = UnStoreApps(list2) ?? (from b in list2
			where b.IsAppx && !b.ProvisionedOnly
			select new InstalledApp
			{
				Name = (b.Name ?? ""),
				Publisher = (b.Publisher ?? ""),
				Version = (b.Version ?? ""),
				InstallDir = (b.InstallLocation ?? ""),
				KeyName = (b.PackageFullName ?? ""),
				Store = true,
				Silent = true,
				Bloat = (b.Category != BloatwareCategory.Other),
				BloatRecommended = (b.Safety == BloatwareSafety.Recommended),
				InstallDate = (Directory.Exists(b.InstallLocation ?? "") ? new DateTime?(Directory.GetCreationTime(b.InstallLocation)) : ((DateTime?)null)),
				Bloatware = b,
				Icon = b.AppIcon
			}).ToList();
		UnFixStoreBloat(store, list3);
		return (UninstallLogic.Merge(list4, store), dictionary2);
	}

	private async Task LoadUninstallAsync()
	{
		if (_unLoadingNow)
		{
			return;
		}
		_unLoadingNow = true;
		if (_unWiz != null)
		{
			_unWiz.Cards.Scroll.Visibility = Visibility.Collapsed;
			_unWiz.Cards.ShowEmpty(empty: true, L("Đang đọc danh sách phần mềm đã cài (registry + gói Microsoft Store)…", "Reading installed apps (registry + Microsoft Store packages)…"), showClear: false);
		}
		PaintUnInfo();
		Func<(List<InstalledApp> Apps, Dictionary<string, DateTime> Prefetch)> load = UninstallLoad;
		((List<InstalledApp> Apps, Dictionary<string, DateTime> Prefetch), Exception) res = await Task.Run(() =>
		{
			try
			{
				return (((List<InstalledApp> Apps, Dictionary<string, DateTime> Prefetch), Exception))(load(), null);
			}
			catch (Exception item)
			{
				return (((List<InstalledApp> Apps, Dictionary<string, DateTime> Prefetch), Exception))((Apps: null, Prefetch: null), item);
			}
		});
		if (Dispatcher.HasShutdownStarted)
		{
			return;
		}
		Dispatcher.Invoke(() =>
		{
			_unLoadingNow = false;
			if (res.Item2 != null)
			{
				Diag.Log("Uninstall", "Error", "load", res.Item2);
				_unWiz?.Cards.ShowEmpty(empty: true, L("Không đọc được danh sách phần mềm — chi tiết đã ghi vào nhật ký chẩn đoán. Bấm “Quét lại” để thử lại.", "Could not read the installed apps — details were written to the diagnostic log. Press “Rescan” to try again."), showClear: false);
				PaintUnInfo();
			}
			else
			{
				_unApps = res.Item1.Apps ?? new List<InstalledApp>();
				_unPrefetch = res.Item1.Prefetch;
				_unLoaded = true;
				_unLoadedAt = DateTime.Now;
				SetUnItems();
				if (IsUninstall)
				{
					PaintUninstall();
				}
			}
		});
	}

	private void SetUnItems()
	{
		if (_unWiz == null)
		{
			return;
		}
		HashSet<string> hashSet = new HashSet<string>(from i in _unItemOf.Values
			where i.Selected
			select i.Id, StringComparer.Ordinal);
		_unItemOf.Clear();
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.Ordinal);
		foreach (InstalledApp unApp in _unApps)
		{
			string text = unApp.Key;
			int num = 2;
			while (!hashSet2.Add(text))
			{
				text = unApp.Key + "#" + num;
				num++;
			}
			unApp.Selected = !unApp.NoRemove && hashSet.Contains(text);
			_unItemOf[unApp] = new PickCardItem
			{
				Id = text,
				Title = unApp.Name,
				Sub = UnSub(unApp),
				Badge = UnBadge(unApp),
				BadgeTone = UnTone(unApp),
				Icon = (unApp.Icon as ImageSource),
				Enabled = !unApp.NoRemove,
				Selected = unApp.Selected,
				Tag = unApp
			};
		}
		_unWiz.SetItems(UnSorted());
		_unShownSig = UnSig();
		UnLoadIconsAsync(_unApps);
	}

	private string UnSig()
	{
		return $"{_unFilter}|{_unShowSys}|{_query.Text.Trim()}";
	}

	private List<PickCardItem> UnSorted()
	{
		return (from a in UninstallLogic.Apply(_unApps, UninstallFilter.All, "", showSystem: true, _unSortBy, DateTime.Now, UnPrefetchOk)
			select _unItemOf[a]).ToList();
	}

	private string UnSub(InstalledApp a)
	{
		List<string> list = new List<string>();
		if (a.Version.Length > 0)
		{
			list.Add(L("Bản " + a.Version, "Version " + a.Version));
		}
		DateTime? installDate = a.InstallDate;
		if (installDate.HasValue)
		{
			string text = installDate.GetValueOrDefault().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
			list.Add(L("Cài ngày " + text, "Installed " + text));
		}
		if (list.Count == 0 && a.Publisher.Length > 0)
		{
			list.Add(a.Publisher);
		}
		return string.Join(" · ", list);
	}

	private string UnBadge(InstalledApp a)
	{
		if (!a.NoRemove)
		{
			if (!a.Broken)
			{
				if (!a.Av)
				{
					if (!a.Runtime)
					{
						if (!a.Bloat)
						{
							if (!a.SystemComp)
							{
								if (!a.Store)
								{
									if (!a.Silent)
									{
										return "";
									}
									return L("Gỡ im lặng", "Silent");
								}
								return "Store";
							}
							return L("Hệ thống", "System");
						}
						if (!a.BloatRecommended)
						{
							BloatwareItem obj = a.Bloatware as BloatwareItem;
							if (obj == null || obj.Safety != BloatwareSafety.Caution)
							{
								return L("Cài sẵn", "Preinstalled");
							}
							return L("Cân nhắc", "Consider");
						}
						return L("Nên gỡ", "Remove");
					}
					return L("Thư viện dùng chung", "Shared runtime");
				}
				return L("Diệt virus", "Antivirus");
			}
			return L("Trình gỡ hỏng", "Uninstaller missing");
		}
		return L("Không gỡ được", "Cannot be removed");
	}

	private static string UnTone(InstalledApp a)
	{
		if (!a.NoRemove && !a.Broken)
		{
			if (!a.Runtime && a.Bloat)
			{
				if (!a.BloatRecommended)
				{
					BloatwareItem obj = a.Bloatware as BloatwareItem;
					if (obj == null || obj.Safety != BloatwareSafety.Caution)
					{
						goto IL_0044;
					}
				}
				return "warn";
			}
			goto IL_0044;
		}
		return "err";
		IL_0044:
		return "";
	}

	private PickCard UnRow(PickCardItem it)
	{
		InstalledApp installedApp = (InstalledApp)it.Tag;
		Grid grid = new Grid();
		GridLength[] array = new GridLength[5]
		{
			GridLength.Auto,
			GridLength.Auto,
			new GridLength(1.0, GridUnitType.Star),
			GridLength.Auto,
			GridLength.Auto
		};
		foreach (GridLength width in array)
		{
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = width
			});
		}
		PickCard pickCard = new PickCard
		{
			Child = grid,
			Pad = new Thickness(16.0, 12.0, 18.0, 12.0),
			ToolTip = it.Title
		};
		Border border = new Border
		{
			Width = 20.0,
			Height = 20.0,
			CornerRadius = new CornerRadius(5.0),
			BorderThickness = new Thickness(1.5),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0)
		};
		border.SetResourceReference(Border.BorderBrushProperty, "HubPillBorderBrush");
		border.SetResourceReference(Border.BackgroundProperty, "HubCardBrush");
		Border border2 = pickCard.MakeTick();
		Grid.SetRowSpan(border2, 1);
		Grid.SetColumnSpan(border2, 1);
		border2.HorizontalAlignment = HorizontalAlignment.Left;
		border2.VerticalAlignment = VerticalAlignment.Center;
		grid.Children.Add(border);
		grid.Children.Add(border2);
		Border element = UnIcon(installedApp, 40.0);
		Grid.SetColumn(element, 1);
		grid.Children.Add(element);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = it.Title,
			FontSize = 14.5,
			FontWeight = FontWeights.SemiBold,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		if (it.Sub.Length > 0)
		{
			stackPanel.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = it.Sub,
				FontSize = 13.0,
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0),
				TextTrimming = TextTrimming.CharacterEllipsis
			}));
		}
		Grid.SetColumn(stackPanel, 2);
		grid.Children.Add(stackPanel);
		if (it.Badge.Length > 0)
		{
			string badgeTone = it.BadgeTone;
			(string, string) tuple;
			if (badgeTone == "warn")
			{
				tuple = ("WarnBgBrush", "WarnBrush");
			}
			else
			{
				tuple = ((!(badgeTone == "err")) ? ("HubPillNeutralBg", "HubPillNeutralFg") : ("ErrBgBrush", "ErrBrush"));
			}
			(string, string) tuple2 = tuple;
			string item = tuple2.Item1;
			string item2 = tuple2.Item2;
			Border border3 = WizardLook.Pill(it.Badge, item, item2);
			border3.Margin = new Thickness(0.0, 0.0, 14.0, 0.0);
			Grid.SetColumn(border3, 3);
			grid.Children.Add(border3);
		}
		if (installedApp.SizeBytes > 0)
		{
			System.Windows.Controls.TextBlock element2 = new System.Windows.Controls.TextBlock
			{
				Text = Size(installedApp.SizeBytes),
				FontSize = 15.0,
				FontWeight = FontWeights.Bold,
				VerticalAlignment = VerticalAlignment.Center,
				MinWidth = 64.0,
				TextAlignment = TextAlignment.Right
			};
			Grid.SetColumn(element2, 4);
			grid.Children.Add(element2);
		}
		AutomationProperties.SetName(pickCard, it.Title);
		if (it.Sub.Length > 0)
		{
			AutomationProperties.SetHelpText(pickCard, it.Sub);
		}
		return pickCard;
	}

	private void PaintUnBar(IReadOnlyList<PickCardItem> picked)
	{
		_unWiz.Bar.Primary.SetResourceReference(FrameworkElement.StyleProperty, _unWiz.IsRunning ? "HubBtnMain" : "HubBtnDangerMain");
		int count = picked.Count;
		ActionGlyph.Set(_unWiz.Bar.Primary, (count > 0 && !_unWiz.IsRunning) ? "\ue74d" : null);
		if (count != 0 && !_unWiz.IsRunning)
		{
			long num = picked.Sum((PickCardItem p) => Math.Max(0L, ((InstalledApp)p.Tag).SizeBytes));
			if (num > 0)
			{
				_unWiz.Bar.CountText.Text = L($"Đã chọn {count} · Giải phóng ≈ {Size(num)}", $"{count} selected · Frees ≈ {Size(num)}");
			}
			_unWiz.Bar.Primary.Content = L($"Gỡ sạch {count} ứng dụng", (count == 1) ? "Clean uninstall 1 app" : $"Clean uninstall {count} apps");
		}
	}

	private void EnsureUninstallPage()
	{
		if (_unPage != null)
		{
			return;
		}
		UninstallView uninstallView = UninstallView.Load(UnPrefs);
		_unFilter = uninstallView.Filter;
		_unSortBy = uninstallView.Sort;
		_unShowSys = uninstallView.ShowSystem;
		_unWiz = new WizardHost(new UnFlow(this));
		_unWiz.EnableAi("pc.installed", WizardHost.DefaultAiItem, null, chip: false);
		_unWiz.Cards.Rows = true;
		_unWiz.Cards.CardFactory = UnRow;
		_unWiz.Bar.Primary.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnDangerMain");
		_unWiz.BarPainted += PaintUnBar;
		BuildUnSearch();
		_unWiz.Cards.ClearSearchRequested += () =>
		{
			_query.Text = "";
		};
		_unWiz.Chips.WrapAll = true;
		_unWiz.Chips.ChipChanged += (string k) =>
		{
			if (Enum.TryParse<UninstallFilter>(k, out var result))
			{
				_unFilter = result;
				_unShownSig = UnSig();
				SaveUnView();
				PaintUnInfo();
			}
		};
		_unWiz.Chips.SideChipChanged += (string _) =>
		{
			_unShowSys = !_unShowSys;
			SaveUnView();
			PaintUninstall();
		};
		_unWiz.Chips.SetChips(UnChips(), _unFilter.ToString());
		_unSort.Items.Add(L("Tên A → Z", "Name A → Z"));
		_unSort.Items.Add(L("Dung lượng lớn trước", "Largest first"));
		_unSort.Items.Add(L("Cài gần đây trước", "Newest first"));
		_unSort.Items.Add(L("Tên Z → A", "Name Z → A"));
		_unSort.Items.Add(L("Dung lượng nhỏ trước", "Smallest first"));
		_unSort.Items.Add(L("Cài lâu nhất trước", "Oldest first"));
		_unSort.Items.Add(L("Nhà phát hành A → Z", "Publisher A → Z"));
		_unSort.SelectedIndex = (int)_unSortBy;
		_unSort.FontSize = 12.5;
		AutomationProperties.SetName(_unSort, L("Sắp xếp", "Sort"));
		_unSort.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			_unSortBy = (UninstallSort)Math.Max(0, _unSort.SelectedIndex);
			SaveUnView();
			if (_unLoaded)
			{
				_unWiz.SetItems(UnSorted());
				_unShownSig = UnSig();
				PaintUnInfo();
			}
		};
		_unRefresh = SoftBtn(L("Quét lại", "Rescan"), L("Đọc lại danh sách phần mềm trên máy.", "Read the installed apps again."), () =>
		{
			if (!_unBusy && !_unWiz.IsRunning)
			{
				LoadUninstallAsync();
			}
		});
		_unUndoPick = SoftBtn(L("Hoàn tác xoá tàn dư", "Undo leftover deletion"), UndoTip, () =>
		{
			UndoLeftoversAsync();
		});
		ActionGlyph.Set(_unRefresh, "\ue72c");
		ActionGlyph.Set(_unUndoPick, "\ue7a7");
		_unInfo.FontSize = 12.5;
		_unInfo.VerticalAlignment = VerticalAlignment.Center;
		_unInfo.Margin = new Thickness(10.0, 0.0, 18.0, 0.0);
		Muted(_unInfo);
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		FrameworkElement[] array = new FrameworkElement[5]
		{
			_unSort,
			_unRefresh,
			BuildUnForceBtn(),
			_unUndoPick,
			_unInfo
		};
		foreach (FrameworkElement frameworkElement in array)
		{
			frameworkElement.Margin = new Thickness((frameworkElement == _unSort) ? 0.0 : frameworkElement.Margin.Left, 2.0, frameworkElement.Margin.Right, 2.0);
			wrapPanel.Children.Add(frameworkElement);
		}
		_unWiz.Bar.LeftHost.Content = wrapPanel;
		_unStatus.FontSize = 12.5;
		_unStatus.TextWrapping = TextWrapping.Wrap;
		_unStatus.Margin = new Thickness(0.0, 0.0, 0.0, 8.0);
		Muted(_unStatus);
		_unUndo = SoftBtn(L("Hoàn tác xoá registry / dịch vụ", "Undo registry / service deletion"), UndoTip, () =>
		{
			UndoLeftoversAsync();
		});
		_unUndo.HorizontalAlignment = HorizontalAlignment.Left;
		_unUndo.Margin = new Thickness(0.0, 0.0, 0.0, 8.0);
		ActionGlyph.Set(_unUndo, "\ue7a7");
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(24.0, 0.0, 24.0, 16.0)
		};
		stackPanel.Children.Add(BuildUnSkipBar());
		stackPanel.Children.Add(_unStatus);
		stackPanel.Children.Add(_unUndo);
		stackPanel.Children.Add(_unLeftBox = BuildLeftoverBox());
		_unWiz.Run.Stack.Children.Add(stackPanel);
		_unWiz.Run.DoneRequested += () =>
		{
			if (!_unBusy)
			{
				_unLeft.Clear();
				_unStatus.Text = "";
				PaintUnRun();
			}
		};
		_unWiz.RunFinished += () =>
		{
			PaintUnRun();
			if (_unRemoved > 0)
			{
				_unRemoved = 0;
				LoadUninstallAsync();
				RefreshAfterUninstallAsync();
			}
		};
		Grid element = (Grid)(_unPage = HubPageLook.TwoColumns(_unWiz, HubPageLook.Side(UnSidePanel())));
		Grid.SetRow(element, 0);
		Grid.SetRowSpan(element, 2);
		_cardsHost.Children.Add(element);
		if (_unLoaded)
		{
			SetUnItems();
		}
		PaintUnRun();
	}

	private static StackPanel UnSidePanel()
	{
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(HubPageLook.SideTitle(L("Sau khi gỡ", "When you uninstall")));
		string[] array = new string[4]
		{
			L("Tạo điểm khôi phục nếu bạn bật ở bước Xem lại — gỡ nhầm thì quay lại được", "Creates a restore point if you turn it on in Review — undo a mistake later"),
			L("Chạy trình gỡ chính hãng của từng phần mềm (im lặng khi được)", "Runs each app's own uninstaller (silently when possible)"),
			L("Quét tàn dư: thư mục thừa, khoá registry, lối tắt, dịch vụ", "Scans leftovers: folders, registry keys, shortcuts, services"),
			L("Bạn chọn xoá tàn dư; registry được sao lưu để Hoàn tác, lượt gỡ ghi vào Lịch sử", "You pick which leftovers to delete; registry is backed up for Undo, and the run is saved to History")
		};
		for (int i = 0; i < array.Length; i++)
		{
			stackPanel.Children.Add(HubPageLook.StepRow(i + 1, array[i], i == array.Length - 1));
		}
		stackPanel.Children.Add(HubPageLook.InfoBox(L("Gỡ khác xoá thư mục ở chỗ nào?", "How is this different from deleting the folder?"), L("Xoá thư mục bằng tay để lại tàn dư khắp máy. Gỡ ở đây đi đúng quy trình và dọn sạch phần còn sót.", "Deleting the folder by hand leaves traces all over the PC. Uninstalling here follows the proper steps and cleans up what is left."), new Thickness(0.0, 16.0, 0.0, 0.0)));
		return stackPanel;
	}

	private void BuildUnSearch()
	{
		System.Windows.Controls.TextBox box = _unWiz.Search;
		if (!(box.Parent is Grid grid))
		{
			return;
		}
		System.Windows.Controls.TextBlock textBlock = grid.Children.OfType<System.Windows.Controls.TextBlock>().FirstOrDefault();
		if (textBlock != null)
		{
			textBlock.Text = UninstallSearchHint;
		}
		AutomationProperties.SetName(box, UninstallSearchHint);
		box.Width = 260.0;
		box.Padding = new Thickness(box.Padding.Left, 0.0, 28.0, 0.0);
		System.Windows.Controls.Button clear = new System.Windows.Controls.Button
		{
			Content = "×",
			FontSize = 15.0,
			Padding = new Thickness(6.0, 0.0, 6.0, 2.0),
			Margin = new Thickness(0.0, 0.0, 4.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Center,
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand,
			Visibility = Visibility.Collapsed,
			ToolTip = L("Xoá tìm kiếm", "Clear search")
		};
		AutomationProperties.SetName(clear, L("Xoá tìm kiếm", "Clear search"));
		clear.Click += (object _, RoutedEventArgs e) =>
		{
			e.Handled = true;
			box.Text = "";
			box.Focus();
		};
		grid.Children.Add(clear);
		box.TextChanged += (object _, TextChangedEventArgs __) =>
		{
			clear.Visibility = ((box.Text.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
			if (_query.Text != box.Text)
			{
				_query.Text = box.Text;
			}
		};
	}

	private void SaveUnView()
	{
		new UninstallView(_unFilter, _unSortBy, _unShowSys).Save(UnPrefs);
	}

	private System.Windows.Controls.Button SoftBtn(string text, string tip, Action click)
	{
		System.Windows.Controls.Button button = new System.Windows.Controls.Button();
		button.Content = text;
		button.Padding = new Thickness(12.0, 5.0, 12.0, 5.0);
		button.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		button.FontSize = 12.5;
		button.ToolTip = tip;
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		button.Click += (object _, RoutedEventArgs e) =>
		{
			e.Handled = true;
			click();
		};
		return button;
	}

	private void ShowUninstallPage(bool on)
	{
		if (on)
		{
			EnsureUninstallPage();
		}
		if (_unPage != null)
		{
			_unPage.Visibility = ((!on) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (!on)
		{
			return;
		}
		if (_footer != null)
		{
			_footer.Visibility = Visibility.Collapsed;
		}
		ScrollViewer cardsScroll = _cardsScroll;
		Visibility visibility = (_emptyBox.Visibility = Visibility.Collapsed);
		cardsScroll.Visibility = visibility;
		foreach (string item in UninstallEngine.PendingUndoBackups())
		{
			if (!_unBackups.Contains(item, StringComparer.OrdinalIgnoreCase))
			{
				_unBackups.Add(item);
			}
		}
		PaintUnRun();
		if (!_unLoaded && !_unLoadingNow)
		{
			LoadUninstallAsync();
		}
		UnAvResumeCheck();
	}

	private List<ChipItem> UnChips()
	{
		DateTime now = DateTime.Now;
		string text = _query.Text;
		foreach (InstalledApp unApp in _unApps)
		{
			if (_unItemOf.TryGetValue(unApp, out var value))
			{
				unApp.Selected = value.Selected;
			}
		}
		List<ChipItem> list = new List<ChipItem>();
		(UninstallFilter, string, string)[] array = new (UninstallFilter, string, string)[9]
		{
			(UninstallFilter.All, "Tất cả", "All"),
			(UninstallFilter.Recent7, "Cài 7 ngày qua", "Last 7 days"),
			(UninstallFilter.Recent30, "Cài 30 ngày qua", "Last 30 days"),
			(UninstallFilter.Large, "Dung lượng lớn", "Large"),
			(UninstallFilter.Rare, "Ít dùng", "Rarely used"),
			(UninstallFilter.Bloat, "Ứng dụng rác / cài sẵn", "Bloatware / preinstalled"),
			(UninstallFilter.Store, "Từ Store", "From Store"),
			(UninstallFilter.Silent, "Gỡ im lặng được", "Silent uninstall"),
			(UninstallFilter.Broken, "Trình gỡ hỏng", "Broken uninstaller")
		};
		for (int i = 0; i < array.Length; i++)
		{
			(UninstallFilter, string, string) tuple = array[i];
			UninstallFilter item = tuple.Item1;
			string item2 = tuple.Item2;
			string item3 = tuple.Item3;
			int num = (_unLoaded ? UninstallLogic.Count(_unApps, item, text, _unShowSys, now, UnPrefetchOk) : (-1));
			if (num != 0 || item == UninstallFilter.All || _unFilter == item)
			{
				list.Add(new ChipItem(item.ToString(), item2, item3, num));
			}
		}
		return list;
	}

	private void PaintUninstall()
	{
		if (_unWiz == null)
		{
			return;
		}
		if (_unLoaded)
		{
			DateTime now = DateTime.Now;
			string text = _query.Text;
			if (UninstallLogic.ShouldSearchAll(_unFilter, text, UninstallLogic.Count(_unApps, _unFilter, text, _unShowSys, now, UnPrefetchOk), UninstallLogic.Count(_unApps, UninstallFilter.All, text, _unShowSys, now, UnPrefetchOk)))
			{
				_unWiz.Chips.Select(UninstallFilter.All.ToString());
			}
		}
		_unWiz.Chips.SetChips(UnChips(), _unFilter.ToString());
		_unWiz.Chips.SetSide(new ChipItem[1]
		{
			new ChipItem("sys", "Thành phần hệ thống", "System components", _unLoaded ? Enumerable.Count(_unApps, (InstalledApp a) => a.SystemComp) : (-1))
		}, _unShowSys ? "sys" : null);
		if (_unWiz.Chips.Side.Children.Count > 0 && _unWiz.Chips.Side.Children[0] is FrameworkElement frameworkElement)
		{
			frameworkElement.ToolTip = L("Bản cập nhật Windows (KB), driver, thư viện VC++ / .NET và mục Windows đánh dấu hệ thống. Ẩn mặc định để không gỡ nhầm.", "Windows updates (KB), drivers, VC++ / .NET runtimes and entries Windows marks as system. Hidden by default to avoid removing them by mistake.");
		}
		string text2 = UnSig();
		if (_unLoaded && text2 != _unShownSig)
		{
			_unShownSig = text2;
			_unWiz.Refilter();
		}
		PaintUnInfo();
		PaintUnRun();
	}

	private void PaintUnInfo()
	{
		if (_unWiz != null)
		{
			bool isEnabled = !_unBusy && !_unLoadingNow && !_unWiz.IsRunning;
			_unRefresh.IsEnabled = isEnabled;
			_unUndoPick.Visibility = ((_unBackups.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
			_unUndoPick.IsEnabled = isEnabled;
			_unInfo.Text = ((!_unLoaded) ? "" : L($"{_unWiz.Cards.Total} / {_unApps.Count} phần mềm", $"{_unWiz.Cards.Total} of {_unApps.Count} apps"));
			_unInfo.ToolTip = ((!_unLoaded) ? null : L($"Đọc lúc {_unLoadedAt:HH:mm}", $"Read at {_unLoadedAt:HH:mm}"));
		}
	}

	private void PaintUnRun()
	{
		if (_unLeftBox != null)
		{
			bool flag = _unLeft.Count > 0;
			_unLeftBox.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			if (flag)
			{
				PaintLeftovers();
			}
			_unUndo.Visibility = ((_unBackups.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
			_unUndo.IsEnabled = !_unBusy;
			_unStatus.Visibility = ((_unStatus.Text.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
			PaintUnInfo();
		}
	}

	private Border UnIcon(InstalledApp a, double size)
	{
		Border border = new Border
		{
			Width = size,
			Height = size,
			CornerRadius = new CornerRadius(Math.Round(size / 4.0)),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
		};
		if (a.Icon is ImageSource source)
		{
			System.Windows.Controls.Image image = new System.Windows.Controls.Image
			{
				Source = source,
				Width = size * 0.72,
				Height = size * 0.72,
				Stretch = Stretch.Uniform
			};
			RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
			border.Child = image;
			border.BorderThickness = new Thickness(1.0);
			border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
			border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
			return border;
		}
		UnDefaultIcon(border, a);
		return border;
	}

	private void BuildUnReview(ReviewPage page, List<InstalledApp> apps)
	{
		_unForce = false;
		_unScan = true;
		page.RequireAgree = true;
		if (page.Agree.Content is System.Windows.Controls.TextBlock textBlock)
		{
			textBlock.Text = L("Tôi đã kiểm tra danh sách và đồng ý gỡ các phần mềm này khỏi máy.", "I have checked the list and agree to remove these apps from this PC.");
		}
		page.Hint.Text = L("Tick ô xác nhận ở trên để bắt đầu gỡ.", "Tick the confirmation box above to start.");
		StackPanel body = new StackPanel();
		StackPanel how = new StackPanel();
		StackPanel stops = new StackPanel();
		System.Windows.Controls.TextBlock forceWarn = new System.Windows.Controls.TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 13.0,
			Margin = new Thickness(0.0, 8.0, 0.0, 2.0),
			Text = L("⚠ Gỡ cưỡng bức xoá dịch vụ, tác vụ lịch, mục khởi động và thư mục của app theo tên / nhà phát hành. Kiểm tra kỹ bảng tàn dư trước khi xoá.", "⚠ Force uninstall removes the app's services, scheduled tasks, startup entries and folders by name / publisher. Review the leftover list carefully before deleting.")
		};
		forceWarn.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarnBrush");
		Line(L("Cách gỡ", "How each app is removed"), null, bold: true);
		body.Children.Add(how);
		if (apps.Any((InstalledApp a) => a.Runtime))
		{
			Line(L("⚠ Có thư viện chạy dùng chung (VC++ / .NET / WebView2…): phần mềm khác cần nó có thể không mở được nữa.", "⚠ Includes a shared runtime (VC++ / .NET / WebView2…): other apps that need it may stop working."), "WarnBrush", bold: false, 8.0);
		}
		body.Children.Add(forceWarn);
		body.Children.Add(stops);
		Line(L("Tuỳ chọn", "Options"), null, bold: true, 14.0);
		if (apps.Any((InstalledApp a) => !a.Store))
		{
			CheckBox checkBox = new CheckBox
			{
				IsChecked = false,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
				Content = new System.Windows.Controls.TextBlock
				{
					TextWrapping = TextWrapping.Wrap,
					Text = L("Ép gỡ: không chạy trình gỡ, dừng mọi thứ chạy từ thư mục cài rồi chỉ dọn tàn dư (dùng khi trình gỡ hỏng / treo)", "Force uninstall: skip the uninstaller, stop everything running from the install folder, then clean leftovers only (for broken / stuck uninstallers)")
				}
			};
			checkBox.Checked += (object _, RoutedEventArgs __) =>
			{
				_unForce = true;
				PaintHow();
			};
			checkBox.Unchecked += (object _, RoutedEventArgs __) =>
			{
				_unForce = false;
				PaintHow();
			};
			body.Children.Add(checkBox);
		}
		CheckBox checkBox2 = new CheckBox
		{
			IsChecked = true,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Content = new System.Windows.Controls.TextBlock
			{
				TextWrapping = TextWrapping.Wrap,
				Text = L("Quét tàn dư sau khi gỡ (thư mục, registry, lối tắt, dịch vụ) để bạn chọn xoá", "Scan for leftovers after uninstalling (folders, registry, shortcuts, services) for you to pick")
			}
		};
		WrapPanel levels = new WrapPanel
		{
			Margin = new Thickness(26.0, 4.0, 0.0, 0.0)
		};
		PaintLevels();
		checkBox2.Checked += (object _, RoutedEventArgs __) =>
		{
			_unScan = true;
			levels.IsEnabled = true;
		};
		checkBox2.Unchecked += (object _, RoutedEventArgs __) =>
		{
			_unScan = false;
			levels.IsEnabled = false;
		};
		body.Children.Add(checkBox2);
		body.Children.Add(levels);
		UserPrefs prefs = UnPrefs;
		bool value = ((prefs != null && prefs.Has("uninstall.restore_point")) ? prefs.Get("uninstall.restore_point", fallback: true) : apps.Any((InstalledApp a) => !a.Store));
		CheckBox restore = new CheckBox
		{
			IsChecked = value,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Content = new System.Windows.Controls.TextBlock
			{
				TextWrapping = TextWrapping.Wrap,
				Text = L("Tạo điểm khôi phục hệ thống trước khi gỡ (khuyên dùng, mất khoảng 1 phút)", "Create a system restore point first (recommended, takes about a minute)")
			}
		};
		if (!ElevationService.RequireAdmin())
		{
			restore.IsChecked = false;
			restore.IsEnabled = false;
			restore.ToolTip = L("Cần chạy CA05 bằng quyền quản trị.", "CA05 must run as administrator.");
		}
		_unRestorePoint = restore.IsChecked == true;
		restore.Checked += (object _, RoutedEventArgs __) =>
		{
			_unRestorePoint = true;
			prefs?.Set("uninstall.restore_point", value: true);
		};
		restore.Unchecked += (object _, RoutedEventArgs __) =>
		{
			_unRestorePoint = false;
			if (restore.IsEnabled)
			{
				prefs?.Set("uninstall.restore_point", value: false);
			}
		};
		body.Children.Add(restore);
		Line(L("Sau khi gỡ, CA05 quét tàn dư để bạn chọn xoá: thư mục / lối tắt vào Thùng rác, registry và dịch vụ được sao lưu để Hoàn tác.", "After uninstalling, CA05 scans leftovers for you to pick: folders / shortcuts go to the Recycle Bin, registry and services are backed up for Undo."), "TextMutedBrush", bold: false, 10.0);
		page.OptionsHost.Content = body;
		PaintHow();
		List<InstalledApp> need = apps.Where((InstalledApp a) => !a.Store && a.Entry is SysInfoWpf.Services.UninstallEntry && !_unRel.ContainsKey(a)).ToList();
		if (need.Count <= 0)
		{
			return;
		}
		Task.Run(() => need.Select((InstalledApp a) => (a: a, UnReadRelated(a))).ToList()).ContinueWith((Task<List<(InstalledApp a, (string Dir, List<RelatedTarget> Related))>> t) => Dispatcher.BeginInvoke((Action)(() =>
		{
			if (t.Status == TaskStatus.RanToCompletion)
			{
				foreach (var (key, value2) in t.Result)
				{
					_unRel[key] = value2;
				}
				if (page.OptionsHost.Content == body)
				{
					FillStops(stops, apps);
				}
			}
		})), TaskScheduler.Default);
		System.Windows.Controls.TextBlock Line(string t, string brush = null, bool bold = false, double top = 0.0)
		{
			System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock
			{
				Text = t,
				TextWrapping = TextWrapping.Wrap,
				FontSize = 13.0,
				Margin = new Thickness(0.0, top, 0.0, 2.0),
				FontWeight = (bold ? FontWeights.SemiBold : FontWeights.Normal)
			};
			if (brush != null)
			{
				textBlock2.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brush);
			}
			body.Children.Add(textBlock2);
			return textBlock2;
		}
		void PaintHow()
		{
			how.Children.Clear();
			foreach (InstalledApp app in apps)
			{
				string text;
				if (app.Store)
				{
					text = L("gói Store, gỡ im lặng, lưu Hoàn tác", "Store package, silent, undo saved");
				}
				else if (app.Av && !_unForce)
				{
					text = L("phần mềm diệt virus: luồng Gỡ sạch riêng, có thể khởi động lại 1–2 lần", "antivirus: separate clean-removal flow, may restart 1–2 times");
				}
				else if (_unForce || app.Broken)
				{
					text = L("ép gỡ: không chạy trình gỡ, chỉ dọn tàn dư", "forced: no uninstaller, leftovers only");
				}
				else
				{
					text = (app.Silent ? L("gỡ im lặng", "silent") : L("có thể cần bạn bấm trong trình gỡ", "may need clicks in the uninstaller"));
				}
				how.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = "• " + app.Name + "  —  " + text,
					TextWrapping = TextWrapping.Wrap,
					FontSize = 13.0,
					Margin = new Thickness(0.0, 0.0, 0.0, 2.0)
				});
			}
			forceWarn.Visibility = ((!_unForce && !apps.Any((InstalledApp a) => a.Broken && !a.Store)) ? Visibility.Collapsed : Visibility.Visible);
			FillStops(stops, apps);
		}
		void PaintLevels()
		{
			levels.Children.Clear();
			levels.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = L("Mức quét:", "Scan mode:"),
				FontSize = 12.5,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
			}));
			(LeftoverLevel, string, string, string, string)[] levelDefs = LevelDefs;
			for (int i = 0; i < levelDefs.Length; i++)
			{
				(LeftoverLevel, string, string, string, string) tuple = levelDefs[i];
				LeftoverLevel item = tuple.Item1;
				string item2 = tuple.Item2;
				string item3 = tuple.Item3;
				string item4 = tuple.Item4;
				string item5 = tuple.Item5;
				LeftoverLevel key = item;
				Border border = FilterChip(L(item2, item3), _unLevel == key, () =>
				{
					_unLevel = key;
					PaintLevels();
				}, small: true);
				border.ToolTip = L(item4, item5);
				levels.Children.Add(border);
			}
		}
	}

	private static (string Dir, List<RelatedTarget> Related) UnReadRelated(InstalledApp a)
	{
		try
		{
			string text = UninstallEngine.GuessInstallDir((SysInfoWpf.Services.UninstallEntry)a.Entry, a.SharedUninstaller);
			return (Dir: text, Related: UninstallEngine.FindRelated(text));
		}
		catch (Exception ex)
		{
			Diag.Log("Uninstall", "Warn", "related", ex);
			return (Dir: "", Related: new List<RelatedTarget>());
		}
	}

	private void FillStops(StackPanel host, List<InstalledApp> apps)
	{
		host.Children.Clear();
		List<RelatedTarget> list = apps.Where((InstalledApp a) => _unRel.ContainsKey(a)).SelectMany((InstalledApp a) => from r in _unRel[a].Related
			where _unForce || a.Broken || r.Kind == RelatedKind.Process
			select (r)).ToList();
		if (list.Count == 0)
		{
			return;
		}
		Add(L($"Sẽ dừng {list.Count} thứ đang chạy từ thư mục cài:", $"{list.Count} things running from the install folder will be stopped:"), bold: true);
		foreach (RelatedTarget item in list.Take(30))
		{
			Add("   " + item.Kind switch
			{
				RelatedKind.Process => L($"Tiến trình {item.Name} (PID {item.Pid})", $"Process {item.Name} (PID {item.Pid})"), 
				RelatedKind.Service => L("Dịch vụ " + item.Name + " (dừng + tắt)", "Service " + item.Name + " (stop + disable)"), 
				RelatedKind.Task => L("Tác vụ lịch " + item.Name + " (tắt)", "Scheduled task " + item.Name + " (disable)"), 
				_ => L("Khởi động cùng Windows: " + item.Name, "Startup entry: " + item.Name), 
			}, bold: false, "TextMutedBrush");
		}
		void Add(string t, bool bold, string brush = null)
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = t,
				TextWrapping = TextWrapping.Wrap,
				FontSize = 13.0,
				FontWeight = (bold ? FontWeights.SemiBold : FontWeights.Normal),
				Margin = new Thickness(0.0, bold ? 10 : 0, 0.0, 2.0)
			};
			if (brush != null)
			{
				textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brush);
			}
			host.Children.Add(textBlock);
		}
	}

	private async Task RunUninstallAsync(IReadOnlyList<PickCardItem> picked, IProgress<WizardItemState> progress, CancellationToken ct)
	{
		if (_unBusy)
		{
			_unStatus.Text = L("Đang chờ xử lý xong tàn dư của lượt trước…", "Waiting for the previous run's leftover cleanup to finish…");
			PaintUnRun();
		}
		while (_unBusy)
		{
			await Task.Delay(200, ct);
		}
		_unBusy = true;
		_unReboot = false;
		_unStatus.Text = "";
		PaintUnRun();
		try
		{
			if (_unRestorePoint && picked.Any((PickCardItem p) => !((InstalledApp)p.Tag).Store))
			{
				_unStatus.Text = L("Đang tạo điểm khôi phục hệ thống…", "Creating a system restore point…");
				PaintUnRun();
				System.Windows.Controls.TextBlock unStatus = _unStatus;
				unStatus.Text = await Task.Run(() =>
				{
					int count = AutoUpdateService.ListRestorePoints().Count;
					if (RestorePointNative.Create("CA05 - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " (uninstall)") == RestorePointNative.Result.Disabled)
					{
						return L("System Restore đang tắt nên không tạo được điểm khôi phục — vẫn tiếp tục gỡ.", "System Restore is off, so no restore point was created — continuing.");
					}
					return (AutoUpdateService.ListRestorePoints().Count <= count) ? L("Không có điểm khôi phục mới (System Restore đang tắt, hoặc Windows vừa tạo một điểm trong 24 giờ qua) — vẫn tiếp tục gỡ.", "No new restore point (System Restore is off, or Windows already made one in the last 24 hours) — continuing.") : L("Đã tạo điểm khôi phục.", "Restore point created.");
				});
				PaintUnRun();
			}
			foreach (PickCardItem it in picked)
			{
				ct.ThrowIfCancellationRequested();
				InstalledApp a = (InstalledApp)it.Tag;
				if (a.NoRemove)
				{
					progress.Report(new WizardItemState(it.Id, WizardItemKind.Skipped, L("Không gỡ được (Windows chặn gỡ)", "Cannot be removed (blocked by Windows)")));
					continue;
				}
				progress.Report(new WizardItemState(it.Id, WizardItemKind.Running, L("Đang gỡ…", "Uninstalling…")));
				WizardItemKind wizardItemKind;
				string text;
				string text2;
				try
				{
					(string, List<RelatedTarget>) tuple = ("", new List<RelatedTarget>());
					if (!a.Store && a.Entry is SysInfoWpf.Services.UninstallEntry)
					{
						tuple = await Task.Run(() => UnReadRelated(a));
					}
					(wizardItemKind, text, text2) = await UninstallOne(a, it.Id, _unForce || a.Broken, tuple.Item1, tuple.Item2, (string note) =>
					{
						progress.Report(new WizardItemState(it.Id, WizardItemKind.Running, note));
					}, ct);
				}
				catch (Exception ex) when (!(ex is OperationCanceledException))
				{
					Diag.Log("Uninstall", "Error", "run " + a.Name, ex);
					wizardItemKind = WizardItemKind.Failed;
					text = "Lỗi ngoài dự kiến — chi tiết đã ghi vào nhật ký chẩn đoán";
					text2 = "Unexpected error — details were written to the diagnostic log";
				}
				_unRel.Remove(a);
				bool ok = wizardItemKind == WizardItemKind.Done;
				if (wizardItemKind != WizardItemKind.Failed)
				{
					_unRemoved++;
				}
				string text3 = (LanguageManager.IsEnglish ? text2 : text);
				progress.Report(new WizardItemState(it.Id, wizardItemKind, text3, (wizardItemKind == WizardItemKind.Failed) ? text3 : ""));
				SaveUninstallJob(a, ok, text, text2);
			}
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex3)
		{
			Diag.Log("Uninstall", "Error", "run", ex3);
			_unStatus.Text = L("Gỡ dừng giữa chừng do lỗi ngoài dự kiến — chi tiết đã ghi vào nhật ký chẩn đoán.", "Uninstall stopped due to an unexpected error — details were written to the diagnostic log.");
		}
		finally
		{
			int num = _unLeft.Sum((UnLeft x) => x.Items.Count);
			if (num > 0)
			{
				_unStatus.Text = ((_unStatus.Text.Length > 0) ? (_unStatus.Text + " ") : "") + L($"Còn {num} mục tàn dư — chọn mục muốn xoá bên dưới.", $"{num} leftovers found — pick what to delete below.");
			}
			_unBusy = false;
			PaintUnRun();
		}
	}

	private async Task<(WizardItemKind Kind, string Vi, string En)> UninstallOne(InstalledApp a, string itemId, bool force, string dir, List<RelatedTarget> related, Action<string> note, CancellationToken ct)
	{
		if (a.Store)
		{
			return await UnStoreRemoveAsync(a, itemId);
		}
		object entry = a.Entry;
		SysInfoWpf.Services.UninstallEntry e = entry as SysInfoWpf.Services.UninstallEntry;
		if (e == null)
		{
			return (Kind: WizardItemKind.Failed, Vi: "Không có thông tin gỡ cài đặt", En: "No uninstall info");
		}
		if (!(await Task.Run(() => UnStillThere(e))))
		{
			return (Kind: WizardItemKind.Skipped, Vi: "Phần mềm này không còn trên máy (đã gỡ từ trước)", En: "This app is no longer on this PC (already removed)");
		}
		await UnSnapshotAsync(a, e);
		if (a.Av && !force)
		{
			return await UnAvRunAsync(a, e);
		}
		List<RelatedTarget> stop = related.Where((RelatedTarget r) => force || r.Kind == RelatedKind.Process).ToList();
		if (stop.Count > 0)
		{
			await Task.Run(() => UninstallEngine.StopRelated(stop));
		}
		bool flag = false;
		if (!force)
		{
			(string, string)? quiet = await Task.Run(() => UninstallEngine.SilentCommand(e));
			(string, string)? shown = UninstallEngine.InteractiveCommand(e);
			bool skipSilentMsi = HubWorkLogic.SilentMsiNeedsUi(msi: true, e.Hive == RegistryHive.LocalMachine, ElevationService.IsElevated);
			CancellationTokenSource skip = new CancellationTokenSource();
			try
			{
				CancellationTokenSource both = CancellationTokenSource.CreateLinkedTokenSource(ct, skip.Token);
				try
				{
					Func<string, string, CancellationToken, RunResult> run = UnRunCmd;
					BeginUnSkipWatch(a.Name, skip);
					FlowResult flowResult;
					try
					{
						flowResult = await UninstallFlow.RunAsync(quiet, shown, skipSilentMsi, (string exe, string args) => Task.Run(() => (run == null) ? UninstallEngine.Run(exe, args, ct, 1800, skip.Token, UninstallLogic.EndsWhenGone(exe, args) ? ((Func<bool>)(() => UninstallLogic.GoneNow(UnStillThere(e), File.Exists(exe)))) : null, e.Hive == RegistryHive.CurrentUser) : run(exe, args, both.Token)), () => Task.Run(() => UnStillThere(e)), () =>
						{
							_unSkipInteractive = true;
							note(L("Cần bạn bấm trong trình gỡ — tìm cửa sổ trình gỡ (có thể nằm sau cửa sổ này)", "Needs your clicks in the uninstaller — look for its window (it may be behind this one)"));
						}, ct);
					}
					finally
					{
						EndUnSkipWatch();
					}
					if (skip.IsCancellationRequested && !ct.IsCancellationRequested)
					{
						flowResult = new FlowResult(UnFlowKind.Skipped);
					}
					if (flowResult.Kind == UnFlowKind.Skipped)
					{
						bool flag2 = await Task.Run(() => UnStillThere(e));
						bool flag3 = !string.IsNullOrEmpty(dir);
						bool dirExists = flag3 && Directory.Exists(dir);
						Diag.Log("Uninstall", "Info", "skip " + a.Name + " still=" + flag2 + " dir=" + dirExists);
						if (!UninstallFlow.ScanAfterSkip(_unScan, flag2, flag3, dirExists))
						{
							if (flag2)
							{
								return (Kind: WizardItemKind.Stopped, Vi: "Đã bỏ qua · phần mềm vẫn còn trên máy", En: "Skipped · the app is still on this PC");
							}
							return (Kind: WizardItemKind.Stopped, Vi: "Đã bỏ qua", En: "Skipped");
						}
						note(L("Đang quét tàn dư…", "Scanning for leftovers…"));
						List<RelatedTarget> relS = await Task.Run(() => UninstallEngine.FindRelated(dir));
						List<Leftover> list = await Task.Run(() => UnScanAll(a, e, dir, _unLevel, relS.Where((RelatedTarget r) => r.Kind != RelatedKind.Process)));
						_unLeft.RemoveAll((UnLeft x) => x.App.Key == a.Key);
						if (list.Count > 0)
						{
							_unLeft.Add(new UnLeft
							{
								App = a,
								ItemId = itemId,
								Entry = e,
								Dir = dir,
								Related = relS,
								Items = list
							});
						}
						return (Kind: WizardItemKind.Stopped, Vi: $"Đã bỏ qua · gỡ dở, {list.Count} mục tàn dư chờ chọn", En: $"Skipped · partly removed, {list.Count} leftovers to review");
					}
					if (flowResult.Kind == UnFlowKind.Failed)
					{
						return (Kind: WizardItemKind.Failed, Vi: flowResult.Vi, En: flowResult.En);
					}
					if (flowResult.Kind == UnFlowKind.Orphan)
					{
						force = true;
					}
					flag = flowResult.Reboot;
				}
				finally
				{
					if (both != null)
					{
						((IDisposable)both).Dispose();
					}
				}
			}
			finally
			{
				if (skip != null)
				{
					((IDisposable)skip).Dispose();
				}
			}
		}
		_unReboot |= flag;
		string rbVi;
		string rbEn;
		if (!flag)
		{
			rbVi = "";
			rbEn = "";
		}
		else
		{
			rbVi = " · cần khởi động lại máy để hoàn tất";
			rbEn = " · restart the PC to finish";
		}
		if (!_unScan && !force)
		{
			return (Kind: WizardItemKind.Done, Vi: "Đã gỡ (không quét tàn dư)" + rbVi, En: "Removed (leftover scan off)" + rbEn);
		}
		note(L("Đang quét tàn dư…", "Scanning for leftovers…"));
		LeftoverLevel lev = ((!force || LeftoverRules.ForceNameOk(UninstallEngine.CleanName(e.Name))) ? _unLevel : LeftoverLevel.Safe);
		List<RelatedTarget> rel2 = await Task.Run(() => UninstallEngine.FindRelated(dir));
		List<Leftover> list2 = await Task.Run(() => UnScanAll(a, e, dir, lev, rel2.Where((RelatedTarget r) => r.Kind != RelatedKind.Process)));
		_unLeft.RemoveAll((UnLeft x) => x.App.Key == a.Key);
		if (list2.Count > 0)
		{
			_unLeft.Add(new UnLeft
			{
				App = a,
				ItemId = itemId,
				Entry = e,
				Dir = dir,
				Related = rel2,
				Items = list2,
				Force = force
			});
		}
		return force ? (Kind: WizardItemKind.Done, Vi: $"Đã ép gỡ · {list2.Count} mục tàn dư chờ chọn", En: $"Force-removed · {list2.Count} leftovers to review") : (Kind: WizardItemKind.Done, Vi: ((list2.Count > 0) ? $"Đã gỡ · {list2.Count} mục tàn dư chờ chọn" : "Đã gỡ sạch") + rbVi, En: ((list2.Count > 0) ? $"Removed · {list2.Count} leftovers to review" : "Removed cleanly") + rbEn);
	}

	private void SaveUninstallJob(InstalledApp a, bool ok, string vi, string en)
	{
		try
		{
			InstallJob installJob = new InstallJob
			{
				Name = a.Name,
				Action = "uninstall",
				FromVersion = (a.Version ?? ""),
				Source = "hub",
				State = (ok ? JobState.Done : JobState.Failed),
				MessageVi = vi,
				MessageEn = en
			};
			_jobs.Upsert(installJob);
			SaveJobs(installJob);
		}
		catch (Exception ex)
		{
			Diag.Log("Uninstall", "Warn", "history", ex);
		}
	}

	private Border BuildLeftoverBox()
	{
		DockPanel dockPanel = new DockPanel();
		_unLeftHead.FontSize = 15.0;
		_unLeftHead.FontWeight = FontWeights.SemiBold;
		_unLeftHead.TextWrapping = TextWrapping.Wrap;
		System.Windows.Controls.TextBlock element = Muted(new System.Windows.Controls.TextBlock
		{
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
			Text = L("Chỉ mục chắc chắn thuộc phần mềm được tích sẵn. Thư mục / lối tắt vào Thùng rác; registry, dịch vụ, tác vụ được sao lưu trước để Hoàn tác. Tệp đang bị khoá sẽ xoá khi khởi động lại.", "Only items that surely belong to the app are pre-ticked. Folders / shortcuts go to the Recycle Bin; registry, services and tasks are backed up first for Undo. Locked files are deleted on restart.")
		});
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(_unLeftHead);
		stackPanel.Children.Add(element);
		stackPanel.Children.Add(_unLevelChips);
		DockPanel.SetDock(stackPanel, Dock.Top);
		dockPanel.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		_unLeftKeep = SoftBtn(L("Giữ lại hết", "Keep all"), null, () =>
		{
			_unLeft.Clear();
			PaintUnRun();
		});
		_unLeftDel = new System.Windows.Controls.Button
		{
			Padding = new Thickness(16.0, 6.0, 16.0, 6.0),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		_unLeftDel.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		_unLeftDel.Click += (object _, RoutedEventArgs __) =>
		{
			_ = DeleteLeftoversAsync();
		};
		stackPanel2.Children.Add(_unLeftKeep);
		stackPanel2.Children.Add(_unLeftDel);
		DockPanel.SetDock(stackPanel2, Dock.Bottom);
		dockPanel.Children.Add(stackPanel2);
		Border border = new Border
		{
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(10.0, 4.0, 10.0, 8.0),
			MaxHeight = 420.0,
			Child = new ScrollViewer
			{
				Content = _unLeftList,
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
				HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
			}
		};
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		dockPanel.Children.Add(border);
		return new Border
		{
			Child = dockPanel,
			Visibility = Visibility.Collapsed,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
	}

	private void SyncLeftoverHeads()
	{
		int value = _unLeft.Sum((UnLeft x) => x.Items.Count);
		int num = _unLeft.Sum((UnLeft x) => Enumerable.Count(x.Items, (Leftover i) => i.Checked));
		_unLeftHead.Text = L($"Tàn dư sau khi gỡ: {value} mục ở {_unLeft.Count} phần mềm", $"Leftovers after uninstall: {value} items in {_unLeft.Count} apps");
		_unLeftDel.Content = L($"Xoá {num} mục đã chọn", $"Delete {num} selected");
		_unLeftDel.IsEnabled = num > 0 && !_unBusy;
		_unLeftKeep.IsEnabled = !_unBusy;
		_unLeftList.IsEnabled = !_unBusy;
		foreach (Action item in _unLeftSync)
		{
			item();
		}
	}

	private void PaintLeftovers()
	{
		_unLeftSync.Clear();
		_unLevelChips.Children.Clear();
		_unLevelChips.Children.Add(Muted(new System.Windows.Controls.TextBlock
		{
			Text = L("Mức quét:", "Scan mode:"),
			FontSize = 12.5,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		}));
		(LeftoverLevel, string, string, string, string)[] levelDefs = LevelDefs;
		for (int i = 0; i < levelDefs.Length; i++)
		{
			(LeftoverLevel, string, string, string, string) tuple = levelDefs[i];
			LeftoverLevel item = tuple.Item1;
			string item2 = tuple.Item2;
			string item3 = tuple.Item3;
			string item4 = tuple.Item4;
			string item5 = tuple.Item5;
			LeftoverLevel key = item;
			Border border = FilterChip(L(item2, item3), _unLevel == key, () =>
			{
				if (_unLevel != key && !_unBusy)
				{
					_unLevel = key;
					RescanLeftoversAsync();
				}
			}, small: true);
			border.ToolTip = L(item4, item5);
			_unLevelChips.Children.Add(border);
		}
		_unLeftList.Children.Clear();
		foreach (UnLeft grp in _unLeft)
		{
			CheckBox appHead = new CheckBox
			{
				Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
			};
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel.Children.Add(UnIcon(grp.App, 22.0));
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = grp.App.Name + (grp.Force ? L(" · ép gỡ", " · forced") : ""),
				FontSize = 14.0,
				FontWeight = FontWeights.SemiBold,
				VerticalAlignment = VerticalAlignment.Center
			});
			System.Windows.Controls.TextBlock headCount = Muted(new System.Windows.Controls.TextBlock
			{
				FontSize = 12.5,
				VerticalAlignment = VerticalAlignment.Center
			});
			stackPanel.Children.Add(headCount);
			appHead.Content = stackPanel;
			_unLeftSync.Add(() =>
			{
				CheckBox checkBox2 = appHead;
				bool? isChecked = (grp.Items.All((Leftover leftover) => leftover.Checked) ? new bool?(true) : (grp.Items.Any((Leftover leftover) => leftover.Checked) ? ((bool?)null) : new bool?(false)));
				checkBox2.IsChecked = isChecked;
				headCount.Text = $"  {Enumerable.Count(grp.Items, (Leftover leftover) => leftover.Checked)}/{grp.Items.Count}";
			});
			appHead.Click += (object _, RoutedEventArgs __) =>
			{
				bool flag = grp.Items.Where((Leftover leftover) => !leftover.Personal).Any((Leftover leftover) => !leftover.Checked);
				foreach (Leftover item9 in grp.Items)
				{
					item9.Checked = flag && !item9.Personal;
				}
				PaintLeftovers();
			};
			_unLeftList.Children.Add(appHead);
			List<(bool, List<Leftover>, LeftoverKind)> list = (from leftover in grp.Items
				where !leftover.Personal
				group leftover by leftover.Kind into g
				orderby g.Key
				select (Personal: false, Items: g.ToList(), Kind: g.Key)).ToList();
			List<Leftover> list2 = grp.Items.Where((Leftover leftover) => leftover.Personal).ToList();
			if (list2.Count > 0)
			{
				list.Add((true, list2, LeftoverKind.Folder));
			}
			foreach (var item10 in list)
			{
				bool item6 = item10.Item1;
				List<Leftover> item7 = item10.Item2;
				LeftoverKind item8 = item10.Item3;
				List<Leftover> list3 = item7;
				if (item6)
				{
					_unLeftList.Children.Add(new System.Windows.Controls.TextBlock
					{
						Text = L($"Dữ liệu cá nhân ({list3.Count})", $"Personal data ({list3.Count})"),
						FontSize = 12.0,
						FontWeight = FontWeights.SemiBold,
						Margin = new Thickness(26.0, 8.0, 0.0, 0.0)
					});
					System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
					{
						Text = L("Xoá sẽ mất đăng nhập / dữ liệu của bạn trong ứng dụng này.", "Deleting removes your sign-in / data for this app."),
						FontSize = 12.0,
						TextWrapping = TextWrapping.Wrap,
						Margin = new Thickness(26.0, 0.0, 0.0, 2.0)
					};
					textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarnBrush");
					_unLeftList.Children.Add(textBlock);
				}
				else
				{
					_unLeftList.Children.Add(Muted(new System.Windows.Controls.TextBlock
					{
						Text = DeepCleanWindow.KindLabel(Enum.TryParse<DeepKind>(item8.ToString(), out var result) ? result : DeepKind.Folder, list3.Count),
						FontSize = 12.0,
						FontWeight = FontWeights.SemiBold,
						Margin = new Thickness(26.0, 6.0, 0.0, 2.0)
					}));
				}
				foreach (Leftover it in list3)
				{
					StackPanel stackPanel2 = new StackPanel
					{
						Orientation = Orientation.Horizontal
					};
					stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
					{
						Text = it.Display,
						FontFamily = new FontFamily("Consolas, Segoe UI"),
						FontSize = 12.5,
						FontWeight = (it.Sure ? FontWeights.Bold : FontWeights.Normal),
						TextTrimming = TextTrimming.CharacterEllipsis,
						MaxWidth = 640.0
					});
					if (!it.Sure && !it.Personal)
					{
						Border border2 = StatusPill((it.Deep is DeepItem deepItem && deepItem.SharedWith.Length > 0) ? L("phần mềm khác còn dùng", "used by another app") : L("chưa chắc — kiểm tra", "unsure — review"), (Fg: "WarnBrush", Bg: "WarnBgBrush"));
						border2.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
						border2.Padding = new Thickness(8.0, 1.0, 8.0, 2.0);
						stackPanel2.Children.Add(border2);
					}
					string toolTip = ((it.Deep is DeepItem i2) ? (L(DeepText.Why(i2).Vi, DeepText.Why(i2).En) + "\n" + it.Display) : it.Display);
					CheckBox checkBox = new CheckBox
					{
						IsChecked = it.Checked,
						Margin = new Thickness(40.0, 2.0, 4.0, 2.0),
						ToolTip = toolTip,
						Content = stackPanel2
					};
					checkBox.Checked += (object _, RoutedEventArgs __) =>
					{
						it.Checked = true;
						SyncLeftoverHeads();
					};
					checkBox.Unchecked += (object _, RoutedEventArgs __) =>
					{
						it.Checked = false;
						SyncLeftoverHeads();
					};
					_unLeftList.Children.Add(checkBox);
				}
			}
		}
		SyncLeftoverHeads();
	}

	private async Task RescanLeftoversAsync()
	{
		_unBusy = true;
		PaintUnRun();
		try
		{
			foreach (UnLeft item in _unLeft)
			{
				if (item.Entry == null)
				{
					continue;
				}
				LeftoverLevel lev = ((!item.Force || LeftoverRules.ForceNameOk(UninstallEngine.CleanName(item.Entry.Name))) ? _unLevel : LeftoverLevel.Safe);
				UnLeft g = item;
				UnLeft unLeft = g;
				unLeft.Items = await Task.Run(() => UnScanAll(g.App, g.Entry, g.Dir, lev, g.Related.Where((RelatedTarget r) => r.Kind != RelatedKind.Process)));
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Uninstall", "Warn", "rescan", ex);
		}
		finally
		{
			_unBusy = false;
			PaintUnRun();
		}
	}

	private async Task DeleteLeftoversAsync()
	{
		if (_unBusy)
		{
			return;
		}
		_unBusy = true;
		PaintUnRun();
		int ok = 0;
		int bad = 0;
		bool reboot = false;
		DeepTally total = default;
		try
		{
			foreach (UnLeft item in _unLeft.ToList())
			{
				UnLeft g = item;
				(DeepTally, List<Leftover>, List<string>, bool) tuple = await Task.Run(() => UnClean(g.Items, g.App.Name));
				int count = tuple.Item2.Count;
				ok += tuple.Item1.Total;
				bad += count;
				reboot |= tuple.Item4;
				total = total.Add(tuple.Item1);
				foreach (string item2 in tuple.Item3)
				{
					if (Directory.Exists(item2) && !_unBackups.Contains(item2, StringComparer.OrdinalIgnoreCase))
					{
						_unBackups.Add(item2);
					}
				}
				var (text, text2) = tuple.Item1.Text();
				_unWiz.Run.Row(g.ItemId)?.Apply(new WizardItemState(g.ItemId, WizardItemKind.Done, (count == 0) ? L("Đã gỡ sạch · " + text.ToLowerInvariant(), "Removed cleanly · " + text2.ToLowerInvariant()) : L($"Đã gỡ · {count} mục tàn dư không xoá được", $"Removed · {count} leftovers could not be deleted")));
				HashSet<Leftover> failSet = new HashSet<Leftover>(tuple.Item2);
				g.Items = g.Items.Where((Leftover i) => i.Checked && failSet.Contains(i)).ToList();
				if (g.Items.Count == 0)
				{
					_unLeft.Remove(g);
				}
			}
			var (text3, text4) = total.Text();
			_unStatus.Text = L(text3 + ((bad > 0) ? $"; {bad} mục không xoá được (đang dùng hoặc thiếu quyền) — còn trong bảng bên dưới" : "") + (reboot ? ". Cần khởi động lại máy để xoá nốt tệp đang bị khoá." : "."), text4 + ((bad > 0) ? $"; {bad} could not be deleted (in use or no permission) — still listed below" : "") + (reboot ? ". Restart the PC to finish deleting locked files." : "."));
		}
		catch (Exception ex)
		{
			Diag.Log("Uninstall", "Error", "clean", ex);
			_unStatus.Text = L("Xoá tàn dư dừng giữa chừng do lỗi ngoài dự kiến — chi tiết đã ghi vào nhật ký chẩn đoán.", "Deleting leftovers stopped due to an unexpected error — details were written to the diagnostic log.");
		}
		finally
		{
			_unBusy = false;
			PaintUnRun();
			if (ok > 0 && !_unWiz.IsRunning)
			{
				LoadUninstallAsync();
				RefreshAfterUninstallAsync();
			}
		}
	}

	private async Task UndoLeftoversAsync()
	{
		if (_unBusy || _unBackups.Count == 0)
		{
			return;
		}
		string text = UninstallLogic.UndoAppList(from u in UninstallUndoStore.List()
			where _unBackups.Contains(u.Dir, StringComparer.OrdinalIgnoreCase)
			select u.App);
		if (AppDialog.Show(this, L("Nhập lại registry, dịch vụ và tác vụ lịch đã sao lưu trước khi xoá? Thư mục / lối tắt khôi phục từ Thùng rác.", "Restore the registry, services and scheduled tasks backed up before deletion? Restore folders / shortcuts from the Recycle Bin.") + ((text.Length > 0) ? ("\n\n" + L("Tàn dư đã xoá của: " + text, "Deleted leftovers of: " + text)) : ""), L("Hoàn tác", "Undo"), System.Windows.MessageBoxButton.OKCancel, MessageBoxImage.Question) != System.Windows.MessageBoxResult.OK)
		{
			return;
		}
		_unBusy = true;
		PaintUnRun();
		try
		{
			List<string> dirs = _unBackups.ToList();
			var (value, num) = await Task.Run(() =>
			{
				int num2 = 0;
				int num3 = 0;
				foreach (string item in dirs)
				{
					(int, int) tuple2 = UnRestore(item);
					num2 += tuple2.Item1;
					num3 += tuple2.Item2;
				}
				return (o: num2, b: num3);
			});
			_unBackups.Clear();
			_unBackups.AddRange(UninstallEngine.PendingUndoBackups());
			_unStatus.Text = L($"Đã hoàn tác {value} mục" + ((num > 0) ? $", {num} mục lỗi" : "") + ". Thư mục / lối tắt khôi phục từ Thùng rác.", $"Restored {value} items" + ((num > 0) ? $", {num} failed" : "") + ". Restore folders / shortcuts from the Recycle Bin.");
			if (_unWiz.Step != WizardStep.Run)
			{
				AppDialog.Show(this, _unStatus.Text, L("Hoàn tác", "Undo"), System.Windows.MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
		}
		catch (Exception ex)
		{
			Diag.Log("Uninstall", "Error", "undo", ex);
			_unStatus.Text = L("Hoàn tác không chạy được do lỗi ngoài dự kiến — chi tiết đã ghi vào nhật ký chẩn đoán.", "Undo failed due to an unexpected error — details were written to the diagnostic log.");
		}
		finally
		{
			_unBusy = false;
			PaintUnRun();
			if (!_unWiz.IsRunning)
			{
				LoadUninstallAsync();
			}
		}
	}

	internal static void OpenUninstall(Window owner)
	{
		InstallHubWindow current = Current;
		if (current != null && current.IsLoaded && ShowExisting())
		{
			current.GoNav("*uninstall");
		}
		else if (ShopLicenseUi.EnsureAllowed(owner, "tools.page.repair"))
		{
			try
			{
				InstallHubWindow installHubWindow = new InstallHubWindow(owner);
				installHubWindow.GoNav("*uninstall");
				installHubWindow.Show();
			}
			catch (Exception ex)
			{
				Diag.Log("InstallHub", "Error", "open-uninstall", ex);
				AppDialog.Show(owner, L("Không mở được trình gỡ cài đặt do lỗi ngoài dự kiến — chi tiết đã ghi vào nhật ký chẩn đoán.", "Could not open the uninstaller due to an unexpected error — details were written to the diagnostic log."), "CA05", System.Windows.MessageBoxButton.OK, MessageBoxImage.Hand);
			}
		}
	}

	private static string UnKindKey(InstalledApp a)
	{
		return AppIconMap.Installed(a.Store, a.Runtime, a.SystemComp, a.Name, a.Publisher);
	}

	private void UnDefaultIcon(Border b, InstalledApp a)
	{
		PutIcon(b, Icons.Get(UnKindKey(a)), 0.62);
		if (!_unLogos.TryGetValue(a, out var value))
		{
			value = (_unLogos[a] = new List<Border>());
		}
		value.Add(b);
	}

	private async Task UnLoadIconsAsync(List<InstalledApp> apps)
	{
		int gen = ++_unIconGen;
		HashSet<InstalledApp> live = new HashSet<InstalledApp>(apps);
		foreach (InstalledApp item in _unLogos.Keys.Where((InstalledApp k) => !live.Contains(k)).ToList())
		{
			_unLogos.Remove(item);
		}
		List<InstalledApp> todo = apps.Where((InstalledApp a) => a.Icon == null).ToList();
		if (todo.Count == 0)
		{
			return;
		}
		List<(InstalledApp App, ImageSource Img)> found = new List<(InstalledApp, ImageSource)>();
		object gate = new object();
		try
		{
			await Task.Run(() =>
			{
				int done = 0;
				Parallel.ForEach(todo, new ParallelOptions
				{
					MaxDegreeOfParallelism = 4
				}, (InstalledApp a) =>
				{
					if (gen == _unIconGen)
					{
						ImageSource imageSource = UnReadIcon(a);
						if (imageSource != null)
						{
							bool flag;
							lock (gate)
							{
								found.Add((a, imageSource));
								flag = ++done % 24 == 0;
							}
							if (flag)
							{
								Flush();
							}
						}
					}
				});
			});
		}
		catch (Exception ex)
		{
			Diag.Silent("Uninstall.icons", ex);
		}
		Flush();
		void Flush()
		{
			List<(InstalledApp, ImageSource)> batch;
			lock (gate)
			{
				batch = found.ToList();
				found.Clear();
			}
			if (batch.Count != 0)
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					if (gen == _unIconGen)
					{
						foreach (var (a, img) in batch)
						{
							UnApplyIcon(a, img);
						}
					}
				}));
			}
		}
	}

	private static ImageSource UnReadIcon(InstalledApp a)
	{
		try
		{
			if (a.Store)
			{
				return (a.InstallDir.Length > 0) ? AppIconResolver.FromAppx(a.InstallDir) : null;
			}
			if (a.Entry is SysInfoWpf.Services.UninstallEntry uninstallEntry)
			{
				return AppIconResolver.FromWin32(uninstallEntry.DisplayIcon, uninstallEntry.Location, uninstallEntry.Uninstall);
			}
			return (a.Exe.Length > 0) ? AppIconResolver.FromIconPath(a.Exe) : null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	private void UnApplyIcon(InstalledApp a, ImageSource img)
	{
		if (a.Icon == null)
		{
			a.Icon = img;
		}
		if (_unItemOf.TryGetValue(a, out var value))
		{
			PickCardItem pickCardItem = value;
			if (pickCardItem.Icon == null)
			{
				pickCardItem.Icon = img;
			}
		}
		if (!_unLogos.Remove(a, out var value2))
		{
			return;
		}
		foreach (Border item in value2)
		{
			PutIcon(item, img, 0.72);
		}
	}

	private async Task<bool> TryWingetPinned(AppItem a)
	{
		if (a.Direct || a.Remove || a.Catalog?.ApprovedWinget == null || (a.Locale ?? "").Length > 0)
		{
			return false;
		}
		WingetRouteDecision d;
		try
		{
			d = await AppCenterService.PinnedRouteAsync(a.Catalog.ApprovedWingetPackage, a.Catalog.ApprovedWinget, a.Action == WingetAction.Upgrade, ItemToken);
		}
		catch (OperationCanceledException)
		{
			MarkStopped(a);
			return true;
		}
		if (ItemStopped)
		{
			MarkStopped(a);
			return true;
		}
		if (d.Kind == WingetRouteKind.WingetCli)
		{
			return false;
		}
		if (d.Kind == WingetRouteKind.Blocked)
		{
			a.State = ItemState.Failed;
			a.ResultOk = false;
			a.ExitCode = null;
			a.SetResult(() => L(d.Vi, d.En));
			Diag.Log("InstallHub", "Warn", "winget-pinned " + a.Id + " blocked: " + d.Code);
			return true;
		}
		SoftwareInstallRequest pinnedReq = new SoftwareInstallRequest
		{
			Package = d.Package,
			Version = d.Pinned,
			WorkDir = System.IO.Path.Combine(SoftwareCenterService.WorkRoot, Guid.NewGuid().ToString("N").Substring(0, 12)),
			PortableRoot = SoftwareCenterService.PortableRoot,
			UserConsented = true,
			AcceptedTermsInApp = !a.Catalog.Interactive
		};
		_pinnedReq = pinnedReq;
		SoftwareInstallResult softwareInstallResult;
		try
		{
			softwareInstallResult = await RunDirect(a);
		}
		finally
		{
			_pinnedReq = null;
		}
		if (!ItemStopped && WingetRoute.FallBackToWinget(d, softwareInstallResult?.Error))
		{
			Diag.Log("InstallHub", "Warn", "winget-pinned " + a.Id + " " + (softwareInstallResult?.Error).ToString() + " -> winget --version");
			a.State = ItemState.Running;
			a.Result = "";
			a.ExitCode = null;
			a.DirectError = null;
			a.DirectStage = null;
			return false;
		}
		_pinnedRun.Add(a);
		return true;
	}

	private Border BuildNavRow()
	{
		_chipBar.ChipChanged += (string key) =>
		{
			int num = key.IndexOf('|');
			PickChip(key.Substring(0, num), key.Substring(num + 1));
		};
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true
		};
		FrameworkElement frameworkElement = ViewToggle();
		frameworkElement.Margin = new Thickness(10.0, 0.0, 0.0, 0.0);
		frameworkElement.VerticalAlignment = VerticalAlignment.Center;
		DockPanel.SetDock(frameworkElement, Dock.Right);
		dockPanel.Children.Add(frameworkElement);
		dockPanel.Children.Add(_chipBar);
		_navRow = new Border
		{
			Child = dockPanel,
			Margin = new Thickness(20.0, 10.0, 20.0, 2.0)
		};
		AutomationProperties.SetName(_navRow, L("Lọc ứng dụng", "App filters"));
		return _navRow;
	}

	private void PaintNavRow()
	{
		if (_navRow != null && !(PageKind(_navKey) != "apps"))
		{
			HubChipCounts hubChipCounts = HubCountLogic.Chips(Filtered().Select(CountRow), InventoryKnown);
			List<ChipItem> chips = new List<ChipItem>
			{
				new ChipItem(_navKey + "|", "Tất cả", "All", hubChipCounts.All),
				new ChipItem(_navKey + "|new", "Chưa cài", "Not installed", hubChipCounts.NotInstalled),
				new ChipItem(_navKey + "|inst", "Đã cài", "Installed", hubChipCounts.Installed),
				new ChipItem(_navKey + "|upd", "Có bản mới", "Updates", hubChipCounts.Updates)
			};
			_chipBar.SetChips(chips, _navKey + "|" + _status);
		}
	}

	private void PickChip(string key, string status)
	{
		_status = status;
		if (key == _navKey)
		{
			Render();
		}
		else
		{
			GoNav(key);
		}
	}

	private FrameworkElement BuildPickFooter()
	{
		_btnAdvanced = new System.Windows.Controls.Button
		{
			Content = L("Tuỳ chọn nâng cao…", "Advanced options…"),
			Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			ToolTip = L("Sắp xếp, lọc theo giấy phép, ngôn ngữ trình cài.", "Sort, filter by license, installer language.")
		};
		_btnAdvanced.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		_advPopup = BuildAdvancedPopup(_btnAdvanced);
		_btnAdvanced.Click += (object _, RoutedEventArgs __) =>
		{
			_advPopup.IsOpen = !_advPopup.IsOpen;
		};
		_btnProgress = new System.Windows.Controls.Button
		{
			Content = L("Xem tiến độ cài đặt", "View install progress"),
			Visibility = Visibility.Collapsed
		};
		_btnProgress.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		_btnProgress.Click += (object _, RoutedEventArgs __) =>
		{
			SetStep(HubStep.Run);
		};
		SelectionBar selectionBar = new SelectionBar(_selInfo, _pickNames);
		_btnNext = selectionBar.Primary;
		_btnNext.Click += (object _, RoutedEventArgs __) =>
		{
			SetStep(HubStep.Review);
		};
		System.Windows.Controls.Button[] array = new System.Windows.Controls.Button[3] { _btnProgress, _btnPopular, _btnRemove };
		foreach (System.Windows.Controls.Button button in array)
		{
			button.Padding = new Thickness(14.0, 6.0, 14.0, 6.0);
			button.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
			button.VerticalAlignment = VerticalAlignment.Center;
			selectionBar.Buttons.Children.Add(button);
		}
		Grid grid = new Grid();
		grid.Children.Add(_btnAdvanced);
		grid.Children.Add(_advPopup);
		selectionBar.LeftHost.Content = grid;
		return selectionBar;
	}

	private Popup BuildAdvancedPopup(UIElement target)
	{
		StackPanel stackPanel = new StackPanel
		{
			Width = 320.0
		};
		System.Windows.Controls.TextBlock textBlock = Label(L("Sắp xếp", "Sort"));
		textBlock.Margin = new Thickness(0.0, 0.0, 0.0, 4.0);
		stackPanel.Children.Add(textBlock);
		_sort.HorizontalAlignment = HorizontalAlignment.Stretch;
		stackPanel.Children.Add(_sort);
		stackPanel.Children.Add(Label(L("Lọc theo giấy phép", "Filter by license")));
		stackPanel.Children.Add(_licBar);
		stackPanel.Children.Add(Label(L("Ngôn ngữ trình cài (theo các ứng dụng đang chọn)", "Installer language (for the selected apps)")));
		stackPanel.Children.Add(_lang);
		stackPanel.Children.Add(BuildKeepCacheSection());
		Border border = new Border
		{
			Child = stackPanel,
			Padding = new Thickness(16.0, 14.0, 16.0, 16.0),
			CornerRadius = new CornerRadius(8.0),
			BorderThickness = new Thickness(1.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
		AutomationProperties.SetName(border, L("Tuỳ chọn nâng cao", "Advanced options"));
		return new Popup
		{
			Child = border,
			PlacementTarget = target,
			Placement = PlacementMode.Top,
			StaysOpen = false,
			AllowsTransparency = true,
			VerticalOffset = -6.0
		};
		static System.Windows.Controls.TextBlock Label(string text)
		{
			return Muted(new System.Windows.Controls.TextBlock
			{
				Text = text,
				FontSize = 12.5,
				Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
			});
		}
	}

	private void PaintPickBar(List<AppItem> sel, bool busy)
	{
		if (_btnNext != null)
		{
			int count = sel.Count;
			_btnNext.Content = ((count == 0) ? L("Chọn ứng dụng để cài", "Select apps to install") : L("Tiếp tục", "Continue"));
			_btnNext.IsEnabled = count > 0 && !LoadBlocks;
			_btnNext.ToolTip = ((count == 0) ? L("Bấm vào thẻ để chọn ứng dụng (chọn nhiều cũng được).", "Click cards to select apps (several at once is fine).") : L("Sang bước 2: xem lại và đồng ý điều khoản.", "Go to step 2: review and accept the terms."));
			_pickNames.Text = string.Join(", ", sel.Select((AppItem a) => a.Name));
			_btnProgress.Visibility = ((!busy) ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private StepHeader BuildStepBar()
	{
		_stepBar.SetNames(L("1 Chọn", "1 Select"), L("2 Xem lại và đồng ý", "2 Review and accept"), L("3 Đang cài", "3 Installing"), L("Quay lại lưới chọn ứng dụng", "Back to the app grid"));
		_stepBar.BackToFirst += () =>
		{
			SetStep(HubStep.Pick);
		};
		return _stepBar;
	}

	private static void AddIconFont(FrameworkElement el)
	{
		el.Resources.MergedDictionaries.Add(new ResourceDictionary
		{
			Source = new Uri("pack://application:,,,/Wpf.Ui;component/Resources/Fonts.xaml")
		});
	}

	private FrameworkElement BuildReviewPage()
	{
		_reviewPage = _reviewWiz;
		AddIconFont(_reviewWiz);
		_selPanel.Margin = new Thickness(24.0, 16.0, 24.0, 16.0);
		_reviewAdminHost.Margin = new Thickness(24.0, 16.0, 24.0, 0.0);
		_reviewAdminHost.Visibility = Visibility.Collapsed;
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(_reviewAdminHost);
		stackPanel.Children.Add(_selPanel);
		_reviewWiz.UseParts(stackPanel, _termsBox, _btnGo, _goHint);
		_btnBack = _reviewWiz.Back;
		_btnBack.ToolTip = L("Về lưới chọn ứng dụng (giữ nguyên các mục đã chọn).", "Back to the app grid (your selection is kept).");
		_reviewWiz.BackRequested += () =>
		{
			SetStep(HubStep.Pick);
		};
		_reviewFoot = _reviewWiz.Foot;
		return _reviewWiz;
	}

	private FrameworkElement BuildRunPage()
	{
		_runPage = _runWiz;
		AddIconFont(_runWiz);
		_runTitle = _runWiz.Title;
		_runStack = _runWiz.Body;
		_btnDone = _runWiz.Done;
		_runWiz.DoneRequested += () =>
		{
			SetStep(HubStep.Pick);
			Render();
		};
		_runFoot = _runWiz.Foot;
		_runWhy = WizardLook.InfoBox(L("Vì sao có bước kiểm chứng?", "Why the verification step?"), L("Nhiều phần mềm báo “cài xong” dù thực tế chưa cài được. CA05 kiểm tra lại trên máy sau khi cài; chưa thấy thì ghi “Chưa xác minh”, không báo xong.", "Many apps report “installed” even when they are not. CA05 checks the PC again after installing; if the app is not found it shows “Not verified” instead of done."));
		_runWhy.Margin = new Thickness(24.0, 0.0, 24.0, 16.0);
		_runWhy.Visibility = Visibility.Collapsed;
		_runStack.Children.Add(_runWhy);
		return _runWiz;
	}

	private void PaintRunHead(bool active)
	{
		if (_btnDone != null)
		{
			int count = _batch.Count;
			bool flag = count > 0 && _batch.All((AppItem x) => x.Remove);
			if (_runWhy != null)
			{
				_runWhy.Visibility = ((count <= 0 || flag) ? Visibility.Collapsed : Visibility.Visible);
			}
			System.Windows.Controls.TextBlock runTitle = _runTitle;
			string text;
			if (count != 0)
			{
				if (active)
				{
					text = (flag ? L($"Đang gỡ {count} ứng dụng", (count == 1) ? "Uninstalling 1 app" : $"Uninstalling {count} apps") : L($"Đang cài {count} ứng dụng", (count == 1) ? "Installing 1 app" : $"Installing {count} apps"));
				}
				else
				{
					text = L("Kết quả", "Results");
				}
			}
			else
			{
				text = L("Chưa có app nào đang cài", "No apps installing yet");
			}
			runTitle.Text = text;
			_btnDone.IsEnabled = !active;
			_btnDone.ToolTip = (active ? L("Đang cài — chờ xong, hoặc bấm “Dừng tất cả”. Bấm “1 Chọn” ở trên để chọn thêm ứng dụng trong lúc chờ.", "Installing — wait for it to finish, or press “Stop all”. Press “1 Select” above to pick more apps meanwhile.") : L("Về lưới chọn ứng dụng.", "Back to the app grid."));
		}
	}

	private void SetStep(HubStep s)
	{
		if (s == HubStep.Review && Picked().Count == 0)
		{
			s = HubStep.Pick;
		}
		bool flag = s != _step;
		_step = s;
		if (s != HubStep.Pick && PageKind(_navKey) != "apps")
		{
			GoNav(_appsKey);
			if (PageKind(_navKey) != "apps")
			{
				GoNav("");
			}
		}
		if (s != HubStep.Pick)
		{
			SetDockOpen(open: false);
			if (_advPopup != null)
			{
				_advPopup.IsOpen = false;
			}
		}
		PlaceProgress();
		PaintSteps();
		if (flag && s == HubStep.Review)
		{
			RenderStates();
			RecheckPickedForReviewAsync();
		}
		if (!flag)
		{
			return;
		}
		Dispatcher.BeginInvoke((Action)(() =>
		{
			Control control = ((s == HubStep.Review) ? ((ButtonBase)_agree) : ((ButtonBase)((s != HubStep.Run) ? (_btnNext.IsVisible ? _btnNext : _planGo) : (_btnDone.IsEnabled ? _btnDone : _btnStop))));
			if (control.IsVisible && control.IsEnabled)
			{
				control.Focus();
			}
		}), DispatcherPriority.Loaded);
	}

	private void PlaceProgress()
	{
		if (_runStack == null || _progressBox == null)
		{
			return;
		}
		HubStep shownStep = ShownStep;
		StackPanel stackPanel = ((shownStep == HubStep.Run) ? _runStack : _dockQueue);
		if (_progressBox.Parent != stackPanel)
		{
			(_progressBox.Parent as Panel)?.Children.Remove(_progressBox);
			if (shownStep == HubStep.Run)
			{
				stackPanel.Children.Insert(0, _progressBox);
			}
			else
			{
				stackPanel.Children.Add(_progressBox);
			}
			_progressBox.Margin = ((shownStep == HubStep.Run) ? new Thickness(24.0, 8.0, 24.0, 16.0) : new Thickness(12.0, 0.0, 12.0, 12.0));
			PaintDock();
		}
	}

	private void PaintSteps()
	{
		if (_navRow != null && _reviewPage != null)
		{
			HubStep shownStep = ShownStep;
			bool flag = shownStep == HubStep.Pick;
			_pickLayer.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			_navRow.Visibility = ((!flag || !(PageKind(_navKey) == "apps")) ? Visibility.Collapsed : Visibility.Visible);
			_stepBar.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
			_reviewPage.Visibility = ((shownStep != HubStep.Review) ? Visibility.Collapsed : Visibility.Visible);
			_runPage.Visibility = ((shownStep != HubStep.Run) ? Visibility.Collapsed : Visibility.Visible);
			if (_searchBox != null)
			{
				_searchBox.Visibility = ((!flag || IsOffice || NewPcOwnsSearch || IsBrowserExt) ? Visibility.Collapsed : Visibility.Visible);
			}
			_stepBar.Paint((int)shownStep);
			PaintRunHead(AppsBusy);
		}
	}
}
