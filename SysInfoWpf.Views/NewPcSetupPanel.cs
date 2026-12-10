using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.CompilerServices;
using System.Security.Principal;
using System.Text.Json;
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
using System.Windows.Threading;
using Microsoft.Win32;
using SysInfoWpf.Controls.Wizard;
using SysInfoWpf.Services;
using SysInfoWpf.Services.Ai;
using SysInfoWpf.Services.AiSearch;
using SysInfoWpf.Services.BrowserExt;
using SysInfoWpf.Services.NewPc;
using SysInfoWpf.Services.Office;
using SysInfoWpf.Services.Partition;
using SysInfoWpf.Services.Phien5;
using SysInfoWpf.Services.Power;
using SysInfoWpf.Services.Prefs;
using SysInfoWpf.Services.Profiles;
using SysInfoWpf.Services.SettingsFile;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Install;
using SysInfoWpf.Services.SoftwareCenter.Inventory;
using SysInfoWpf.Services.Wizard;
using Wpf.Ui.Controls;

namespace SysInfoWpf.Views;

internal sealed class NewPcSetupPanel : UserControl, IWizardFlow
{
	private sealed class BrowserExtExecutor : INewPcExecutor
	{
		private readonly NewPcSetupPanel _w;

		public BrowserExtExecutor(NewPcSetupPanel w)
		{
			_w = w;
		}

		public bool Handles(NewPcTask t)
		{
			return NewPcBrowserExt.IsChild(t);
		}

		public async Task<NewPcResult> RunAsync(NewPcTask t, IProgress<string> log, CancellationToken ct)
		{
			BrowserExtension e = _w._bext.FirstOrDefault(((BrowserExtension E, NewPcTask T) x) => x.T == t || x.T.Id == t.Id).E;
			if (ct.IsCancellationRequested)
			{
				return new NewPcResult(NewPcState.Skipped, "Đã hủy trước khi bắt đầu.", "Cancelled before starting.");
			}
			if (!ElevationService.IsElevated)
			{
				return new NewPcResult(NewPcState.NeedsAction, "Cần chạy CA05 bằng quyền quản trị để cài tiện ích.", "CA05 must run as administrator to install extensions.");
			}
			log?.Report(e?.Name ?? t.Id);
			if (e != null && e.UsesZip)
			{
				bool update = ExtZipGuide.StateOf(e) == ExtZipState.UpdateAvailable;
				ExtZipResult extZipResult = await ExtZipGuide.InstallAsync(e, ct);
				if (!extZipResult.Ok)
				{
					return new NewPcResult(NewPcState.Failed, extZipResult.Vi, extZipResult.En);
				}
				ExtZipGuide.ShowInstalled(_w.Dispatcher.Invoke(() => Window.GetWindow(_w)), e, extZipResult.Folder, update);
				return update ? new NewPcResult(NewPcState.Success, "Đã cập nhật thư mục — bấm Tải lại (↻) trên thẻ tiện ích.", "Folder updated — click Reload (↻) on the extension card.") : new NewPcResult(NewPcState.Success, "Đã giải nén vào " + extZipResult.Folder + " — làm theo hộp hướng dẫn để tải vào trình duyệt.", "Unpacked to " + extZipResult.Folder + " — follow the guide to load it in the browser.");
			}
			return await Task.Run(() =>
			{
				BrowserExtSnapshot browserExtSnapshot = ((e == null) ? new BrowserExtSnapshot() : BrowserExtSnapshot.TakeMachine(new BrowserExtension[1] { e }));
				return NewPcBrowserExt.Run(e, browserExtSnapshot, new Win32ExtRegistry(), NewPcBrowserExt.TargetOf(t, browserExtSnapshot.DefaultProgId, browserExtSnapshot.Present));
			}, ct);
		}
	}

	private sealed class OfflineSkipExecutor : INewPcExecutor
	{
		private readonly ISet<string> _ids;

		public OfflineSkipExecutor(ISet<string> ids)
		{
			_ids = ids;
		}

		public bool Handles(NewPcTask t)
		{
			return _ids.Contains(t.Id);
		}

		public Task<NewPcResult> RunAsync(NewPcTask t, IProgress<string> log, CancellationToken ct)
		{
			return Task.FromResult(new NewPcResult(NewPcState.Skipped, "hoãn vì máy không có mạng lúc bấm Chạy — kết nối mạng rồi bấm Thử lại", "postponed because the PC was offline when Run was pressed — connect, then press Retry"));
		}
	}

	private sealed class NetFxExecutor : INewPcExecutor
	{
		public bool Handles(NewPcTask t)
		{
			string id = t.Id;
			if (id == "netfx48" || id == "netfx35")
			{
				return true;
			}
			return false;
		}

		public Task<NewPcResult> RunAsync(NewPcTask t, IProgress<string> log, CancellationToken ct)
		{
			NewPcTask newPcTask = new NewPcTask
			{
				Id = t.Id
			};
			if (t.Id == "netfx48")
			{
				Classify48(newPcTask);
			}
			else
			{
				Classify35(newPcTask);
			}
			return Task.FromResult(new NewPcResult(newPcTask.State, newPcTask.ReasonVi, newPcTask.ReasonEn));
		}
	}

	private sealed class HubAppExecutor : INewPcExecutor
	{
		private readonly NewPcSetupPanel _w;

		public HubAppExecutor(NewPcSetupPanel w)
		{
			_w = w;
		}

		public bool Handles(NewPcTask t)
		{
			return t.Options.ContainsKey("wingetId");
		}

		public Task<NewPcResult> RunAsync(NewPcTask t, IProgress<string> log, CancellationToken ct)
		{
			return _w.Dispatcher.InvokeAsync(() => _w.InstallViaHub(t, log, ct)).Task.Unwrap();
		}
	}

	private sealed class SysExecutor : INewPcExecutor
	{
		private readonly Func<NewPcTask, bool> _handles;

		private readonly Func<NewPcTask, IProgress<string>, CancellationToken, Task<NewPcResult>> _run;

		public SysExecutor(Func<NewPcTask, bool> handles, Func<NewPcTask, IProgress<string>, CancellationToken, Task<NewPcResult>> run)
		{
			_handles = handles;
			_run = run;
		}

		public bool Handles(NewPcTask t)
		{
			if (t != null)
			{
				return _handles(t);
			}
			return false;
		}

		public Task<NewPcResult> RunAsync(NewPcTask t, IProgress<string> log, CancellationToken ct)
		{
			return _run(t, log, ct);
		}
	}

	private sealed record BatOpt(string Name, string Brief, string Spec, NewPcTask Mode, bool Enabled);

	private sealed class GroupHeader : Border
	{
		public double Full = double.NaN;

		static GroupHeader()
		{
			FrameworkElement.WidthProperty.OverrideMetadata(typeof(GroupHeader), new FrameworkPropertyMetadata(double.NaN, null, (DependencyObject d, object _) => ((GroupHeader)d).Full));
		}
	}

	private sealed record ToggleDef(string Id, NewPcTab Tab, string Vi, string En, string SubVi, string SubEn, bool NeedsRestart, Func<Task<bool?>> Read, Func<bool, Task> Set, Func<bool> Applicable = null, Func<Task<(string Vi, string En)?>> Block = null, Func<Task<bool>> RestartNow = null, Func<bool, Task<(string Vi, string En)?>> Refuse = null, Func<Task<bool>> FixPending = null, bool OnOnly = false, Func<bool, Task<NewPcResult>> Run = null);

	private bool _customOrder;

	private List<string> _order = new List<string>();

	private List<NewPcRule> _rules = new List<NewPcRule>();

	internal const string DefaultProfileName = "last-setup";

	private DispatcherTimer _saveTimer;

	private string _savedSha;

	private const string BextSeenKey = "newpc.bext_seen";

	private readonly List<(BrowserExtension E, NewPcTask T)> _bext = new List<(BrowserExtension, NewPcTask)>();

	private BrowserExtSnapshot _bextSnap;

	private ExtTarget? _bextTarget;

	private readonly HashSet<string> _bextExplicit = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<string> _bextOptLoaded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private ScrollViewer _bextView;

	private ContentControl _bextTargetHost;

	private StackPanel _bextListPanel;

	private string _bextListSig;

	private readonly List<(BrowserExtension E, NewPcTask T)> _bextShown = new List<(BrowserExtension, NewPcTask)>();

	private ContentControl _bextBulkHost;

	private const string BextWebKey = "newpc.bext_web";

	private const int BextWebMax = 20;

	private System.Windows.Controls.TextBox _bextQ;

	private StackPanel _bextWebBox;

	private DispatcherTimer _bextWebTimer;

	private CancellationTokenSource _bextWebCts;

	private string _bextWebText = "";

	private string _bextWebQuery;

	private bool _bextWebLoading;

	private ExtWebError _bextWebErr;

	private List<ExtWebItem> _bextWebItems = new List<ExtWebItem>();

	private int _bextWebOrder = 14000;

	private string _bextWebSig;

	private int _bextWebServerHidden;

	private readonly Grid _cartLayer = new Grid
	{
		Visibility = Visibility.Collapsed
	};

	private readonly Border _cartDrawer = new Border
	{
		HorizontalAlignment = HorizontalAlignment.Right,
		BorderThickness = new Thickness(1.0, 0.0, 0.0, 0.0)
	};

	private readonly ContentControl _cartBody = new ContentControl
	{
		Focusable = false,
		IsTabStop = false
	};

	private NewPcTask _cartDetail;

	private string _cartSig;

	internal readonly InstallHubWindow Hub;

	internal readonly List<NewPcTask> Tasks = new List<NewPcTask>();

	internal readonly List<INewPcExecutor> Executors = new List<INewPcExecutor>();

	internal readonly WizardHost Host;

	private const string ChipSw = "sw";

	private const string ChipBext = "bext";

	private const string ChipComp = "comp";

	private const string ChipWin = "win";

	private const string ChipTweak = "tweak";

	private const string ChipOffice = "office";

	private const string BatteryCardId = "battery";

	private static readonly ChipItem[] ChipDefs = new ChipItem[6]
	{
		new ChipItem("sw", "Phần mềm", "Software"),
		new ChipItem("bext", "Tiện ích trình duyệt", "Browser extensions"),
		new ChipItem("comp", "Thành phần", "Components"),
		new ChipItem("win", "Thiết lập Windows", "Windows settings"),
		new ChipItem("tweak", "Tinh chỉnh", "Tweaks"),
		new ChipItem("office", "Office", "Office")
	};

	private readonly Dictionary<string, PickCardItem> _items = new Dictionary<string, PickCardItem>(StringComparer.OrdinalIgnoreCase);

	private readonly System.Windows.Controls.TextBlock _statusPick = new System.Windows.Controls.TextBlock
	{
		FontSize = 12.5,
		TextTrimming = TextTrimming.CharacterEllipsis,
		VerticalAlignment = VerticalAlignment.Center,
		MaxWidth = 420.0,
		Margin = new Thickness(14.0, 0.0, 18.0, 0.0)
	};

	private readonly System.Windows.Controls.TextBlock _statusRun = new System.Windows.Controls.TextBlock
	{
		FontSize = 13.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(24.0, 0.0, 24.0, 8.0)
	};

	private readonly Popup _fly = new Popup
	{
		StaysOpen = false,
		AllowsTransparency = true,
		Placement = PlacementMode.Bottom
	};

	private readonly List<System.Windows.Controls.Button> _toolsButtons = new List<System.Windows.Controls.Button>();

	private string _chip = "sw";

	private int _filter;

	private bool _refreshQueued;

	private HashSet<string> _remember;

	private bool _quiet;

	internal readonly HubStartTiming OpenTiming = new HubStartTiming();

	private static readonly Dictionary<string, ImageSource> _kindIcons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

	private static readonly Color CPower = Color.FromRgb(16, 124, 16);

	private static readonly Color CPriv = Color.FromRgb(136, 23, 152);

	private static readonly Color CUi = Color.FromRgb(202, 80, 16);

	private static readonly Color CNet = Color.FromRgb(0, 122, 110);

	private static readonly Color CSys = Color.FromRgb(74, 84, 89);

	private static readonly Color CGame = Color.FromRgb(16, 124, 65);

	private static readonly Color CAi = Color.FromRgb(91, 63, 209);

	private static readonly Color CRegion = Color.FromRgb(164, 38, 44);

	private static readonly Dictionary<string, (string Glyph, Color Color)> TaskGlyphs = new Dictionary<string, (string, Color)>(StringComparer.OrdinalIgnoreCase)
	{
		["win:hibernate"] = ("\ue708", CPower),
		["win:faststartup"] = ("\ue7e8", CPower),
		["win:sleeps3"] = ("\uec46", CPower),
		["tweak:storage_sense"] = ("\ueda2", CPower),
		["tweak:transparency_off"] = ("\ue771", CUi),
		["win:telemetry"] = ("\ue9d9", CPriv),
		["tweak:ads"] = ("\ue8ec", CPriv),
		["tweak:start_recent_off"] = ("\ue81c", CPriv),
		["tweak:activity_off"] = ("\ue81c", CPriv),
		["tweak:copilot_off"] = ("\ue99a", CAi),
		["tweak:recall_off"] = ("\ue722", CPriv),
		["tweak:no_web_search"] = ("\ue721", CPriv),
		["tweak:delivery_lan_off"] = ("\ue968", CNet),
		["tweak:dark_mode"] = ("\ue771", CUi),
		["tweak:show_ext"] = ("\ue7c3", CUi),
		["tweak:show_hidden"] = ("\ue890", CUi),
		["tweak:sticky_keys_off"] = ("\ue765", CUi),
		["tweak:explorer_thispc"] = ("\ue8b7", CUi),
		["tweak:explorer_full_path"] = ("\ue8b7", CUi),
		["tweak:explorer_compact"] = ("\ue8fd", CUi),
		["tweak:long_paths"] = ("\ue71b", CSys),
		["tweak:numlock_logon"] = ("\ue8ef", CSys),
		["tweak:taskbar_left"] = ("\ue90c", CUi),
		["tweak:taskbar_no_taskview"] = ("\ue7c4", CUi),
		["tweak:taskbar_search_icon"] = ("\ue721", CUi),
		["tweak:snap"] = ("\ue90d", CUi),
		["tweak:taskbar_end_task"] = ("\ue711", CUi),
		["tweak:widgets_off"] = ("\ueca5", CUi),
		["tweak:game_mode"] = ("\ue7fc", CGame),
		["tweak:mouse_accel_off"] = ("\ue962", CGame),
		["tweak:hags_on"] = ("\ue7f4", CGame),
		["tweak:browser_ai"] = ("\ue774", CAi),
		["tweak:region_date_vn"] = ("\ue787", CRegion),
		["tweak:region_time_24h"] = ("\ue823", CRegion),
		["tweak:region_number_vn"] = ("\ue8ef", CRegion),
		["win:vntime"] = ("\ue909", CRegion),
		["sys:classicmenu"] = ("\ue700", CSys),
		["sys:gamedvr"] = ("\ue714", CGame),
		["sys:dualboot"] = ("\ue823", CSys),
		["tweak:location_off"] = ("\ue81d", CPriv),
		["tweak:first_logon_anim_off"] = ("\ue77b", CUi),
		["tweak:autoplay_off"] = ("\ue88e", CSys),
		["tweak:smb1_off"] = ("\ue8ce", CNet),
		["tweak:ps2_off"] = ("\ue756", CSys),
		["tweak:media_sharing_off"] = ("\ue93c", CNet),
		["tweak:click_to_do_off"] = ("\ue99a", CAi),
		["tweak:ink_typing_off"] = ("\ue765", CPriv),
		["tweak:search_highlights_off"] = ("\ue721", CPriv),
		["tweak:start_account_notif_off"] = ("\ue7e7", CPriv),
		["tweak:background_apps_off"] = ("\ue9f5", CPower),
		["tweak:edge_background_off"] = ("\ue774", CPower)
	};

	private bool _loadedLogged;

	private bool _firstRefreshLogged;

	private long _loadedAt = -1L;

	internal HubStartTiming LastRefreshTiming;

	internal HubStartTiming LastFullRefreshTiming;

	private readonly ConditionalWeakTable<PickCard, string> _cardSig = new ConditionalWeakTable<PickCard, string>();

	private bool _decorateQueued;

	private const int DecorateBudgetMs = 60;

	private static readonly (string Vi, string En, Func<NewPcTask, bool> Pass)[] Filters = new (string, string, Func<NewPcTask, bool>)[7]
	{
		("Tất cả", "All", (NewPcTask _) => true),
		F("Đã chọn", "Selected", (NewPcTask t) => t.Selected),
		("Đã có", "Already installed", (NewPcTask t) => !t.SystemTask && NewPcPlan.IsOnMachine(t.State)),
		("Cần cài", "To install", (NewPcTask t) => t.State == NewPcState.Pending),
		("Có bản được duyệt mới hơn", "Newer approved version", (NewPcTask t) => t.State == NewPcState.UpdateAvailable),
		("Cần thao tác", "Needs action", (NewPcTask t) => t.State == NewPcState.NeedsAction),
		("Chưa có sẵn", "Not available yet", (NewPcTask t) => t.State == NewPcState.Unsupported)
	};

	private bool _summaryShown;

	private NewPcTask _officeTask;

	private OfficeManagerWindow _officeEditor;

	private FrameworkElement _officeView;

	private InstalledOffice _officeInst;

	private string _officeSig;

	private bool _officeReloading;

	private Grid _cardsOverlay;

	private bool _officeIdleQueued;

	private CancellationTokenSource _officeStop;

	private static readonly TimeSpan OfficeWaitLimit = TimeSpan.FromMinutes(30L);

	private const string PickerRowTemplate = "\r\n<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>\r\n  <Border BorderThickness='0,0,0,1' BorderBrush='{DynamicResource LineBrush}' Padding='4,5,4,5' Background='Transparent'>\r\n    <DockPanel>\r\n      <CheckBox DockPanel.Dock='Left' VerticalAlignment='Center' Margin='0,0,10,0' Focusable='False'\r\n                IsChecked='{Binding Checked, Mode=TwoWay}' IsEnabled='{Binding CanTick}' AutomationProperties.Name='{Binding Name}'/>\r\n      <Grid DockPanel.Dock='Left' Width='28' Height='28' Margin='0,0,10,0' VerticalAlignment='Center'>\r\n        <Border CornerRadius='6' Background='{DynamicResource AccentSoftBrush}'>\r\n          <Border.Style><Style TargetType='Border'><Style.Triggers>\r\n            <DataTrigger Binding='{Binding HasIcon}' Value='True'><Setter Property='Visibility' Value='Collapsed'/></DataTrigger>\r\n          </Style.Triggers></Style></Border.Style>\r\n          <TextBlock Text='{Binding Letter}' FontWeight='SemiBold' FontSize='14' HorizontalAlignment='Center' VerticalAlignment='Center' Foreground='{DynamicResource AccentBrush}'/>\r\n        </Border>\r\n        <Image Source='{Binding Icon}' RenderOptions.BitmapScalingMode='HighQuality'/>\r\n      </Grid>\r\n      <StackPanel VerticalAlignment='Center'>\r\n        <TextBlock Text='{Binding Name}' FontWeight='SemiBold' TextTrimming='CharacterEllipsis'/>\r\n        <TextBlock Text='{Binding Sub}' FontSize='12' TextTrimming='CharacterEllipsis' Foreground='{DynamicResource TextMutedBrush}'/>\r\n      </StackPanel>\r\n    </DockPanel>\r\n  </Border>\r\n</DataTemplate>";

	private static DataTemplate _pickerTemplate;

	private NewPcPlanView _planOverride;

	private readonly Stopwatch _runClock = new Stopwatch();

	private bool _sessionEnded;

	private bool _planQueued;

	private DispatcherTimer _clockTick;

	private readonly StackPanel _progressHost = new StackPanel
	{
		Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
	};

	private System.Windows.Controls.TextBlock _progTime;

	private ReviewPage _review;

	private readonly Dictionary<string, FrameworkElement> _termsCards = new Dictionary<string, FrameworkElement>(StringComparer.OrdinalIgnoreCase);

	private readonly StackPanel _side = new StackPanel
	{
		Margin = new Thickness(18.0, 16.0, 18.0, 4.0)
	};

	private string _sideSig;

	private ColumnDefinition _hubSideCol;

	private FrameworkElement _hubSide;

	private ProfileService.PendingRun _profileRun;

	private DateTime _profileStartUtc;

	private (string Vi, string En)? _profileNote;

	private bool _profileAgreed;

	private List<NewPcTask> _job = new List<NewPcTask>();

	private HashSet<string> _doneBefore = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<string> _cancelled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private NewPcCheckpoint _resume;

	private bool _stop;

	private bool _closing;

	private CancellationTokenSource _abort;

	private CancellationTokenSource _dlCts;

	private IProgress<WizardItemState> _wizProgress;

	private readonly HashSet<string> _runCards = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<string> _avDeclined = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private bool _avUnattended;

	private readonly HashSet<string> _offlineSkip = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private Border _stuckBanner;

	private DispatcherTimer _watchTick;

	private readonly Stopwatch _runSw = new Stopwatch();

	private const string Net48Url = "https://dotnet.microsoft.com/download/dotnet-framework/net48";

	private const string Net35Url = "https://learn.microsoft.com/en-us/dotnet/framework/install/dotnet-35-windows-11";

	private const string VcGroupId = "vc";

	private static readonly (string Id, string Name, string Vi, string En)[] BasicApps = new (string, string, string, string)[3]
	{
		A("Google.Chrome", "Google Chrome", "Trình duyệt", "Browser"),
		A("7zip.7zip", "7-Zip", "Nén và giải nén", "Archiver"),
		A("lamquangminh.EVKey", "EVKey", "Bộ gõ tiếng Việt · nguồn tác giả", "Vietnamese input · from the author")
	};

	private static readonly (string Vi, string En, string[] Ids)[] OptionalGroups = new (string, string, string[])[11]
	{
		G("Trình duyệt", "Browsers", "Mozilla.Firefox"),
		G("Nén và giải nén", "Archivers", "RARLab.WinRAR"),
		G("Video và âm thanh", "Media", "VideoLAN.VLC"),
		G("Bộ gõ tiếng Việt", "Vietnamese input", "UniKey.UniKey"),
		G("Đọc PDF", "PDF readers", "SumatraPDF.SumatraPDF", "Adobe.Acrobat.Reader.64-bit"),
		G("Văn phòng", "Office", "TheDocumentFoundation.LibreOffice"),
		G("Họp và liên lạc", "Communication", "VNGCorp.Zalo", "Zoom.Zoom", "Microsoft.Teams"),
		G("Đồng bộ tệp", "File sync", "Microsoft.OneDrive", "Google.GoogleDrive"),
		G("Tiện ích", "Utilities", "voidtools.Everything", "Microsoft.PowerToys", "Notepad++.Notepad++"),
		G("Trò chơi", "Games", "Valve.Steam", "EpicGames.EpicGamesLauncher", "Discord.Discord"),
		G("Phát triển", "Development", "Git.Git", "Microsoft.VisualStudioCode")
	};

	private readonly List<NewPcTask> _sw = new List<NewPcTask>();

	private readonly Dictionary<string, (NewPcState S, string Vi, string En)> _swBase = new Dictionary<string, (NewPcState, string, string)>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, ImageSource> _swIcons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<string> _swIconLoading = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private string _consentSig = "";

	private readonly List<(VcChild C, NewPcTask T)> _vc = new List<(VcChild, NewPcTask)>();

	private NetFx35Path _net35Path;

	private int _pickOrder = 500;

	private HashSet<string> _extra;

	private List<NewPcFound> _found = new List<NewPcFound>();

	private Dictionary<string, (NewPcFound Found, int Rank)> _foundBy = new Dictionary<string, (NewPcFound, int)>(StringComparer.OrdinalIgnoreCase);

	private string _foundQ = "";

	private string _foundSig = "";

	private readonly Dictionary<string, (NewPcTask Task, NewPcFound Found)> _foundTasks = new Dictionary<string, (NewPcTask, NewPcFound)>(StringComparer.OrdinalIgnoreCase);

	private (bool Known, bool Admin, bool Managed, bool Hard, bool Soft) _wuSnap;

	private bool _wuGuard;

	private NewPcTask _bl;

	private NewPcTask _wu;

	private static readonly (BitLockerService.Block B, string Vi, string En)[] BlBlocks = new (BitLockerService.Block, string, string)[3]
	{
		(BitLockerService.Block.AutoEncrypt, "Windows tự mã hóa ổ", "Automatic drive encryption"),
		(BitLockerService.Block.RemovableDrives, "BitLocker cho ổ USB", "BitLocker for USB drives"),
		(BitLockerService.Block.ContextMenu, "BitLocker trong menu chuột phải", "BitLocker in the right-click menu")
	};

	private readonly List<NewPcTask> _batModes = new List<NewPcTask>();

	private NewPcTask _batPick;

	private bool _hasBattery;

	private const double ToggleCell = 400.0;

	private const double GridCell = 172.0;

	private static DataTemplate _batTemplate;

	private const double BtnH = 34.0;

	private static readonly (string Key, string Vi, string En)[] WinGroups = new (string, string, string)[7]
	{
		("time", "Ngày giờ & vùng", "Date, time & region"),
		("perf", "Hiệu năng & nguồn", "Performance & power"),
		("upd", "Cập nhật", "Updates"),
		("sec", "Bảo mật", "Security"),
		("priv", "Riêng tư & quảng cáo", "Privacy & ads"),
		("ui", "Giao diện", "Appearance"),
		("net", "Mạng & chia sẻ", "Network & sharing")
	};

	private static readonly Dictionary<string, string> WinGroupOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["bitlocker:os"] = "sec",
		["win:telemetry"] = "priv",
		["tweak:ads"] = "priv",
		["tweak:start_recent_off"] = "priv",
		["tweak:activity_off"] = "priv",
		["tweak:copilot_off"] = "priv",
		["tweak:recall_off"] = "priv",
		["tweak:no_web_search"] = "priv",
		["tweak:dark_mode"] = "ui",
		["tweak:show_ext"] = "ui",
		["tweak:show_hidden"] = "ui",
		["tweak:sticky_keys_off"] = "ui",
		["battery"] = "perf",
		["win:hibernate"] = "perf",
		["win:faststartup"] = "perf",
		["win:sleeps3"] = "perf",
		["tweak:storage_sense"] = "perf",
		["tweak:transparency_off"] = "perf",
		["tweak:delivery_lan_off"] = "net",
		["tweak:media_sharing_off"] = "net",
		["tweak:click_to_do_off"] = "priv",
		["tweak:ink_typing_off"] = "priv",
		["tweak:search_highlights_off"] = "priv",
		["tweak:start_account_notif_off"] = "priv",
		["tweak:background_apps_off"] = "perf",
		["tweak:edge_background_off"] = "perf",
		["tweak:location_off"] = "priv",
		["tweak:first_logon_anim_off"] = "ui",
		["tweak:autoplay_off"] = "sec",
		["tweak:smb1_off"] = "sec",
		["tweak:ps2_off"] = "sec",
		["wu:block"] = "upd",
		["win:vntime"] = "time",
		["tweak:region_date_vn"] = "time",
		["tweak:region_time_24h"] = "time",
		["tweak:region_number_vn"] = "time"
	};

	private bool _headerHook;

	private readonly WrapPanel _tabs = new WrapPanel
	{
		Margin = new Thickness(20.0, 12.0, 20.0, 0.0)
	};

	private Border _tabBar;

	private string _tabSig;

	private readonly Dictionary<string, bool?> _now = new Dictionary<string, bool?>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, NewPcResult> _toggleBlock = new Dictionary<string, NewPcResult>(StringComparer.OrdinalIgnoreCase);

	private readonly List<ToggleDef> _toggleDefs = new List<ToggleDef>();

	private readonly Dictionary<string, List<NewPcSystemLogic.TogglePart>> _parts = new Dictionary<string, List<NewPcSystemLogic.TogglePart>>(StringComparer.OrdinalIgnoreCase);

	public const string VnTimeId = "win:vntime";

	internal string CurrentProfileName
	{
		get
		{
			try
			{
				Dictionary<string, string> dictionary = Prefs?.Get<Dictionary<string, string>>(OptKey("current-profile"));
				if (dictionary != null && dictionary.TryGetValue("name", out var value) && value.Trim().Length > 0)
				{
					return value.Trim();
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("NewPc.prefs.profile", ex);
			}
			return "last-setup";
		}
	}

	internal string CurrentProfileDisplay
	{
		get
		{
			if (!(CurrentProfileName == "last-setup"))
			{
				return CurrentProfileName;
			}
			return L("Thiết lập gần nhất", "Last setup");
		}
	}

	internal IReadOnlyList<NewPcRule> Rules => _rules;

	internal Window AdvancedWindow { get; private set; }

	private NewPcTask BextGroup => Tasks.FirstOrDefault((NewPcTask t) => t.Id == "bext");

	private BrowserExtSearchConfig BextWebConfig => Hub?.NewPcBrowserExtSearch ?? BrowserExtSearchConfig.Off;

	internal bool CartOpen => _cartLayer.Visibility == Visibility.Visible;

	private static UserPrefs Prefs => UserPrefs.Current;

	internal bool Busy { get; private set; }

	internal bool Resumed { get; set; }

	internal bool Alive { get; private set; } = true;

	internal static string Title => L("Thiết lập máy mới", "New PC Setup");

	internal IReadOnlyCollection<string> FallbackIconIds => (from t in Tasks
		where t.IconKey.StartsWith("app:", StringComparison.OrdinalIgnoreCase) && SoftwareIcon(t) == null
		select t.Id).ToList();

	(string Vi, string En) IWizardFlow.Title => (Vi: "Thiết lập máy mới", En: "New PC setup");

	PickMode IWizardFlow.Mode => PickMode.Multi;

	IReadOnlyList<ChipItem> IWizardFlow.Chips => ChipDefs;

	private bool OfficePlanned
	{
		get
		{
			NewPcTask officeTask = _officeTask;
			if (officeTask != null && officeTask.Selected)
			{
				return NewPcOffice.ProductOf(officeTask.Options) != null;
			}
			return false;
		}
	}

	internal static long LastPickerOpenMs { get; private set; }

	internal FrameworkElement SidePlan => _side;

	private static string ProfileFileFilter => L("Hồ sơ cài đặt CA05 (*.qa98settings)|*.qa98settings", "CA05 settings profile (*.qa98settings)|*.qa98settings");

	private static string CheckpointPath => NewPcCheckpoint.DefaultPath;

	private bool Unattended => _profileRun?.Unattended ?? false;

	internal DownloadFirstPlan Flow { get; private set; }

	internal NewPcTask CurrentTask { get; private set; }

	internal int StepIndex { get; private set; }

	internal int StepTotal { get; private set; }

	internal DateTime RunStartedUtc { get; private set; }

	internal bool RebootPendingWarn { get; private set; }

	private static (string Vi, string En) PickedGroup => (Vi: "Đã thêm từ danh mục", En: "Added from the catalog");

	internal Func<IReadOnlyList<(string Id, string CategoryVi, string CategoryEn)>> CatalogEntries { get; set; }

	private static string SystemDrive => Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";

	private bool ToggleTab
	{
		get
		{
			string chip = _chip;
			if (chip == "win" || chip == "tweak")
			{
				return true;
			}
			return false;
		}
	}

	private static (string Vi, string En) WuOnImpact => (Vi: "Bật lại Windows Update (gỡ chặn của CA05, tắt Guard) để Windows tải bản vá và driver. Chạy đầu phiên.", En: "Turns Windows Update back on (removes the CA05 block, turns off Guard) so Windows can download patches and drivers. Runs first.");

	internal event Action<NewPcTask> SelectionChanged;

	internal event Action<string> OpenToolsRequested;

	internal event EventHandler Closing;

	internal event EventHandler Closed;

	internal event Action RunChanged;

	private void SetCurrentProfile(string name)
	{
		Prefs?.Set(OptKey("current-profile"), new Dictionary<string, string> { ["name"] = name ?? "" });
		_savedSha = null;
	}

	internal List<NewPcTask> PlanOrder(IEnumerable<NewPcTask> tasks)
	{
		List<NewPcTask> list = NewPcPlan.RunOrder(tasks).ToList();
		if (!_customOrder)
		{
			return list;
		}
		return NewPcOrder.AntivirusLast(NewPcOrder.ApplyCustom(list, _order));
	}

	private List<NewPcTask> CurrentPlan()
	{
		return PlanOrder(from g in Tasks.Where((NewPcTask t) => t.Selected && !t.IsGroup).GroupBy((NewPcTask t) => t.Id, StringComparer.OrdinalIgnoreCase)
			select g.First());
	}

	private void LoadAdvanced()
	{
		try
		{
			string path = ProfileService.LibraryPath(CurrentProfileName);
			if (File.Exists(path))
			{
				ProfileOpenResult profileOpenResult = ProfileService.Open(path);
				if (profileOpenResult.CanRun)
				{
					UseAdvanced(profileOpenResult.Profile.Advanced);
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.advanced.load", ex);
		}
	}

	private void UseAdvanced(ProfileAdvanced a)
	{
		_customOrder = a?.CustomOrder ?? false;
		_order = (from x in ProfilePlanLogic.OrderOf(a)
			where !ProfilePlanLogic.IsRetired(x)
			select x).ToList();
		_rules = ProfilePlanLogic.RulesOf(a);
	}

	internal void QueueAutoSave()
	{
		if (_quiet || Host == null)
		{
			return;
		}
		if (_saveTimer == null)
		{
			_saveTimer = new DispatcherTimer(TimeSpan.FromSeconds(3L), DispatcherPriority.Background, (object? _, EventArgs __) =>
			{
				_saveTimer.Stop();
				AutoSaveNow();
			}, Dispatcher);
		}
		_saveTimer.Stop();
		_saveTimer.Start();
	}

	internal void AutoSaveNow()
	{
		try
		{
			Profile profile = ProfilePlanLogic.FromTasks(Tasks, CurrentProfileName, "", DateTime.UtcNow, ProfilePlanLogic.AdvancedOf(_customOrder, _order, _rules));
			string text = ProfileFormat.ContentSha256(profile);
			if (!(text == _savedSha))
			{
				Directory.CreateDirectory(ProfileService.LibraryDir);
				ProfileService.Save(profile, ProfileService.LibraryPath(profile.Name));
				_savedSha = text;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.autosave", ex);
			Say("Không tự lưu được bộ thiết lập: " + Diag.UserReason(ex), "Could not auto-save the setup: " + Diag.UserReason(ex));
		}
	}

	internal static (string Vi, string En) SaveExplain(string name)
	{
		return (Vi: ((name == null) ? "Thiết lập máy mới tự lưu vào bộ đang dùng, không cần bấm Lưu.\n" : ("Bộ đang dùng: \"" + name + "\" — tự lưu, không cần bấm Lưu.\n")) + "• Lưu khi nào: 3 giây sau mỗi lần bạn chọn / bỏ mục, đổi Bật / Tắt, tùy chọn Office, thứ tự hoặc luật.\n• Lưu ở đâu: " + ProfileService.LibraryDir + " (tên tệp không dấu, tên có dấu nằm trong tệp).\n• Sang máy khác: chép tệp .json đó (USB / mạng) rồi kéo thả vào trang này hoặc dùng \"Mở tệp thiết lập…\".\n• Đăng nhập tài khoản CA05: bộ thiết lập tự đồng bộ lên tài khoản và hiện ở máy khác cùng tài khoản.", En: ((name == null) ? "New PC Setup saves to the current setup automatically, no Save button.\n" : ("Current setup: \"" + name + "\" — saved automatically, no Save button.\n")) + "• When: 3 seconds after you tick / untick an item, switch On / Off, change Office options, the order or rules.\n• Where: " + ProfileService.LibraryDir + " (file name without accents, the full name is inside the file).\n• Another PC: copy that .json file (USB / network), then drag it onto this page or use \"Open setup file…\".\n• Signed in to a CA05 account: setups sync to your account and appear on other PCs with the same account.");
	}

	internal void OpenAdvanced()
	{
		if (Busy)
		{
			return;
		}
		Window window = new Window
		{
			Owner = Hub,
			Title = L("Thứ tự & luật nâng cao", "Order & advanced rules"),
			Width = Math.Min(1120.0, Math.Max(760.0, ActualWidth - 40.0)),
			Height = Math.Min(780.0, Math.Max(520.0, ActualHeight - 40.0)),
			MinWidth = 680.0,
			MinHeight = 460.0,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			ShowInTaskbar = false
		};
		Window window2 = window;
		AdvancedWindow = window;
		Window win = window2;
		win.Resources.MergedDictionaries.Add(InstallHubWindow.LookResources());
		win.SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		win.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		win.FontFamily = FontFamily;
		win.Closed += (object? _, EventArgs __) =>
		{
			AdvancedWindow = null;
			QueueRefresh();
		};
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(16.0)
		};
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Xong", "Done"),
			MinWidth = 110.0,
			IsCancel = true
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		button.Click += (object _, RoutedEventArgs __) =>
		{
			win.Close();
		};
		DockPanel.SetDock(button, Dock.Right);
		dockPanel2.Children.Add(button);
		System.Windows.Controls.TextBlock textBlock = Note(L("Tự lưu vào bộ đang dùng.", "Saved automatically to the current setup."));
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		dockPanel2.Children.Add(textBlock);
		DockPanel.SetDock(dockPanel2, Dock.Bottom);
		dockPanel.Children.Add(dockPanel2);
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star),
			MinWidth = 280.0
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(20.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.3, GridUnitType.Star),
			MinWidth = 360.0
		});
		dockPanel.Children.Add(grid);
		DockPanel dockPanel3 = new DockPanel();
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Head("Thứ tự chạy", "Run order"));
		CheckBox custom = new CheckBox
		{
			Content = L("Dùng thứ tự tự chọn", "Use a custom order"),
			IsChecked = _customOrder,
			Margin = new Thickness(0.0, 2.0, 0.0, 2.0)
		};
		AutomationProperties.SetName(custom, L("Dùng thứ tự tự chọn", "Use a custom order"));
		stackPanel.Children.Add(custom);
		System.Windows.Controls.TextBlock hint = Note("");
		stackPanel.Children.Add(hint);
		DockPanel.SetDock(stackPanel, Dock.Top);
		dockPanel3.Children.Add(stackPanel);
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		System.Windows.Controls.Button up = Small("Lên", "Up");
		System.Windows.Controls.Button down = Small("Xuống", "Down");
		System.Windows.Controls.Button reset = Small("Về thứ tự tự động", "Back to automatic");
		wrapPanel.Children.Add(up);
		wrapPanel.Children.Add(down);
		wrapPanel.Children.Add(reset);
		DockPanel.SetDock(wrapPanel, Dock.Bottom);
		dockPanel3.Children.Add(wrapPanel);
		StackPanel warnBox = new StackPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		System.Windows.Controls.Button fix = Small("Sửa tự động", "Fix automatically");
		fix.HorizontalAlignment = HorizontalAlignment.Left;
		fix.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(warnBox);
		stackPanel2.Children.Add(fix);
		DockPanel.SetDock(stackPanel2, Dock.Bottom);
		dockPanel3.Children.Add(stackPanel2);
		ListBox list = new ListBox
		{
			AllowDrop = true,
			MinHeight = 160.0
		};
		AutomationProperties.SetName(list, L("Các bước theo thứ tự chạy", "Steps in run order"));
		dockPanel3.Children.Add(list);
		grid.Children.Add(dockPanel3);
		Grid right = new Grid();
		GridLength[] array = new GridLength[7]
		{
			GridLength.Auto,
			GridLength.Auto,
			GridLength.Auto,
			new GridLength(1.0, GridUnitType.Star),
			GridLength.Auto,
			GridLength.Auto,
			new GridLength(1.2, GridUnitType.Star)
		};
		foreach (GridLength height in array)
		{
			right.RowDefinitions.Add(new RowDefinition
			{
				Height = height
			});
		}
		Grid.SetColumn(right, 2);
		grid.Children.Add(right);
		Row(Head("Luật nếu-thì", "If-then rules"), 0);
		ComboBox cA = Combo("Sau khi mục", "After item", 170.0);
		ComboBox cW = Combo("Khi", "When", 110.0);
		ComboBox cAct = Combo("Thì", "Then", 130.0);
		ComboBox cT = Combo("Mục bị tác động", "Affected item", 170.0);
		foreach (NewPcRuleWhen value2 in Enum.GetValues(typeof(NewPcRuleWhen)))
		{
			(string, string) tuple = NewPcOrder.WhenText(value2);
			cW.Items.Add(new ComboBoxItem
			{
				Content = L(tuple.Item1, tuple.Item2),
				Tag = value2
			});
		}
		foreach (NewPcRuleAction value3 in Enum.GetValues(typeof(NewPcRuleAction)))
		{
			(string, string) tuple2 = NewPcOrder.ActionText(value3);
			cAct.Items.Add(new ComboBoxItem
			{
				Content = L(tuple2.Item1, tuple2.Item2),
				Tag = value3
			});
		}
		cW.SelectedIndex = 0;
		cAct.SelectedIndex = 0;
		System.Windows.Controls.Button addBtn = Small("Thêm", "Add");
		AutomationProperties.SetName(addBtn, L("Thêm luật", "Add rule"));
		WrapPanel wrapPanel2 = new WrapPanel
		{
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		wrapPanel2.Children.Add(Word(L("Sau khi", "After")));
		wrapPanel2.Children.Add(cA);
		wrapPanel2.Children.Add(cW);
		wrapPanel2.Children.Add(Word(L("thì", "then")));
		wrapPanel2.Children.Add(cAct);
		wrapPanel2.Children.Add(cT);
		wrapPanel2.Children.Add(addBtn);
		Row(wrapPanel2, 1);
		System.Windows.Controls.TextBlock problem = Note("");
		Row(problem, 2);
		StackPanel rules = new StackPanel();
		Row(new ScrollViewer
		{
			Content = rules,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		}, 3);
		Row(Head("Chạy thử (giả lập)", "Test run (simulated)", 12.0), 4);
		StackPanel stackPanel3 = new StackPanel();
		stackPanel3.Children.Add(Note(L("Chạy kế hoạch bằng bộ chạy giả theo đúng luật chạy thật — không cài, không đổi gì trên máy.", "Runs the plan with a fake runner using the real run logic — nothing is installed or changed on this PC.")));
		WrapPanel wrapPanel3 = new WrapPanel();
		wrapPanel3.Children.Add(Word(L("Cho bước này thất bại:", "Make this step fail:")));
		ComboBox cFail = Combo("Bước giả lập thất bại", "Step to simulate failing", 170.0);
		wrapPanel3.Children.Add(cFail);
		System.Windows.Controls.Button simBtn = Small("Chạy thử (giả lập)", "Test run (simulated)");
		wrapPanel3.Children.Add(simBtn);
		stackPanel3.Children.Add(wrapPanel3);
		Row(stackPanel3, 5);
		StackPanel simOut = new StackPanel();
		Row(new ScrollViewer
		{
			Content = simOut,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		}, 6);
		List<NewPcTask> plan = null;
		bool filling = false;
		custom.Click += (object _, RoutedEventArgs __) =>
		{
			_customOrder = custom.IsChecked == true;
			if (_customOrder && _order.Count == 0)
			{
				_order = (plan ?? CurrentPlan()).Select((NewPcTask t) => t.Id).ToList();
			}
			QueueAutoSave();
			Fill();
		};
		up.Click += (object _, RoutedEventArgs __) =>
		{
			Move(list.SelectedIndex, list.SelectedIndex - 1);
		};
		down.Click += (object _, RoutedEventArgs __) =>
		{
			Move(list.SelectedIndex, list.SelectedIndex + 1);
		};
		reset.Click += (object _, RoutedEventArgs __) =>
		{
			_order.Clear();
			_customOrder = false;
			custom.IsChecked = false;
			QueueAutoSave();
			Fill();
		};
		fix.Click += (object _, RoutedEventArgs __) =>
		{
			plan = NewPcOrder.Fix(plan);
			Changed();
		};
		list.PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			bool flag = Keyboard.Modifiers != ModifierKeys.Alt;
			if (!flag)
			{
				Key systemKey = e.SystemKey;
				bool flag2 = ((systemKey == Key.Up || systemKey == Key.Down) ? true : false);
				flag = !flag2;
			}
			if (!flag)
			{
				Move(list.SelectedIndex, list.SelectedIndex + ((e.SystemKey != Key.Up) ? 1 : (-1)));
				e.Handled = true;
			}
		};
		cA.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			AutoTarget();
			Validate();
		};
		cW.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			Validate();
		};
		cAct.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			Validate();
		};
		cT.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			Validate();
		};
		addBtn.Click += (object _, RoutedEventArgs __) =>
		{
			if (plan != null)
			{
				NewPcRule newPcRule = Draft();
				if (NewPcOrder.RuleProblem(newPcRule, plan, _rules).HasValue)
				{
					Validate();
				}
				else
				{
					_rules.Add(newPcRule);
					Changed();
				}
			}
		};
		simBtn.Click += async (object _, RoutedEventArgs __) =>
		{
			if (plan == null || plan.Count == 0)
			{
				return;
			}
			simBtn.IsEnabled = false;
			try
			{
				string text = ((cFail.SelectedItem as ComboBoxItem)?.Tag as string) ?? "";
				List<NewPcSimStep> list2 = await NewPcSimulation.RunAsync(plan, _rules.ToList(), (text.Length > 0) ? new HashSet<string> { text } : null);
				simOut.Children.Clear();
				for (int i = 0; i < list2.Count; i++)
				{
					NewPcSimStep newPcSimStep = list2[i];
					NewPcTask task = newPcSimStep.Task;
					string value = (newPcSimStep.RunNow ? L(" · làm ngay theo luật", " · run now by rule") : "");
					System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock
					{
						Text = $"{i + 1}. {L(task.Vi, task.En)} — {StateName(task.State)}{value}",
						TextWrapping = TextWrapping.Wrap,
						Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
					};
					if (task.State == NewPcState.Failed)
					{
						textBlock2.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarnBrush");
					}
					else
					{
						NewPcState state = task.State;
						if ((uint)(state - 7) <= 1u)
						{
							textBlock2.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextMutedBrush");
						}
					}
					simOut.Children.Add(textBlock2);
					if (!NewPcRunLogic.IsDone(task.State) && (task.ReasonVi.Length > 0 || task.ReasonEn.Length > 0))
					{
						System.Windows.Controls.TextBlock textBlock3 = Note("    " + L(task.ReasonVi, task.ReasonEn));
						textBlock3.Margin = new Thickness(0.0);
						simOut.Children.Add(textBlock3);
					}
					foreach (NewPcRuleFired item2 in newPcSimStep.Fired)
					{
						(string, string) tuple3 = NewPcOrder.Describe(item2.Rule, NameOf);
						System.Windows.Controls.TextBlock textBlock4 = new System.Windows.Controls.TextBlock
						{
							Text = "    ⚡ " + L("Luật kích hoạt: " + tuple3.Item1, "Rule fired: " + tuple3.Item2),
							TextWrapping = TextWrapping.Wrap
						};
						textBlock4.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "AccentBrush");
						simOut.Children.Add(textBlock4);
					}
				}
				(string, string) tuple4 = NewPcRunLogic.Summary(list2.Select((NewPcSimStep x) => x.Task));
				System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
				{
					Text = L("Kết quả giả lập: " + tuple4.Item1, "Simulated result: " + tuple4.Item2),
					FontWeight = FontWeights.SemiBold,
					TextWrapping = TextWrapping.Wrap,
					Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
				};
				simOut.Children.Add(element);
			}
			catch (Exception ex)
			{
				Diag.Silent("NewPc.simulate", ex);
				simOut.Children.Clear();
				simOut.Children.Add(Warn(L("Không chạy thử được: " + Diag.UserReason(ex), "Could not run the test: " + Diag.UserReason(ex))));
			}
			finally
			{
				simBtn.IsEnabled = plan.Count > 0;
			}
		};
		Point start = default;
		string dragId = null;
		list.PreviewMouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
		{
			start = e.GetPosition(list);
			dragId = ((e.OriginalSource is DependencyObject element && ItemsControl.ContainerFromElement(list, element) is ListBoxItem listBoxItem) ? (listBoxItem.Tag as string) : null);
		};
		list.PreviewMouseMove += (object _, MouseEventArgs e) =>
		{
			if (_customOrder && e.LeftButton == MouseButtonState.Pressed && dragId != null && !(Math.Abs(e.GetPosition(list).Y - start.Y) < SystemParameters.MinimumVerticalDragDistance))
			{
				string data = dragId;
				dragId = null;
				DragDrop.DoDragDrop(list, data, DragDropEffects.Move);
			}
		};
		list.DragOver += (object _, DragEventArgs e) =>
		{
			e.Effects = ((_customOrder && e.Data.GetDataPresent(typeof(string))) ? DragDropEffects.Move : DragDropEffects.None);
			e.Handled = true;
		};
		list.Drop += (object _, DragEventArgs e) =>
		{
			if (_customOrder)
			{
				object data = e.Data.GetData(typeof(string));
				string id = data as string;
				if (id != null && plan != null)
				{
					int num2 = plan.FindIndex((NewPcTask t) => t.Id == id);
					ListBoxItem listBoxItem = ((e.OriginalSource is DependencyObject element) ? (ItemsControl.ContainerFromElement(list, element) as ListBoxItem) : null);
					int to = ((listBoxItem == null) ? (plan.Count - 1) : list.Items.IndexOf(listBoxItem));
					Move(num2, to);
				}
			}
		};
		Fill();
		win.Content = dockPanel;
		win.ShowDialog();
		void AutoTarget()
		{
			if (!filling && plan != null)
			{
				int selectedIndex = cA.SelectedIndex;
				int selectedIndex2 = cT.SelectedIndex;
				if (selectedIndex >= 0 && selectedIndex2 <= selectedIndex && selectedIndex + 1 < cT.Items.Count)
				{
					filling = true;
					cT.SelectedIndex = selectedIndex + 1;
					filling = false;
				}
			}
		}
		void Changed()
		{
			if (_customOrder)
			{
				_order = plan.Select((NewPcTask t) => t.Id).ToList();
			}
			QueueAutoSave();
			Fill();
		}
		static ComboBox Combo(string vi, string en, double w)
		{
			ComboBox comboBox = new ComboBox
			{
				MinWidth = w,
				MaxWidth = 280.0,
				Margin = new Thickness(0.0, 2.0, 6.0, 2.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			AutomationProperties.SetName(comboBox, L(vi, en));
			return comboBox;
		}
		NewPcRule Draft()
		{
			NewPcRuleAction newPcRuleAction2 = (((cAct.SelectedItem as ComboBoxItem)?.Tag is NewPcRuleAction newPcRuleAction3) ? newPcRuleAction3 : NewPcRuleAction.RunNext);
			return new NewPcRule
			{
				After = (((cA.SelectedItem as ComboBoxItem)?.Tag as string) ?? ""),
				When = (((cW.SelectedItem as ComboBoxItem)?.Tag is NewPcRuleWhen newPcRuleWhen2) ? newPcRuleWhen2 : NewPcRuleWhen.Success),
				Action = newPcRuleAction2,
				Target = ((newPcRuleAction2 == NewPcRuleAction.Stop) ? "" : (((cT.SelectedItem as ComboBoxItem)?.Tag as string) ?? ""))
			};
		}
		void Fill()
		{
			filling = true;
			plan = CurrentPlan();
			int selectedIndex = list.SelectedIndex;
			list.Items.Clear();
			for (int i = 0; i < plan.Count; i++)
			{
				ListBoxItem listBoxItem = new ListBoxItem
				{
					Content = $"{i + 1}. {L(plan[i].Vi, plan[i].En)}",
					Tag = plan[i].Id
				};
				if (_customOrder)
				{
					listBoxItem.Cursor = Cursors.SizeNS;
				}
				list.Items.Add(listBoxItem);
			}
			if (plan.Count == 0)
			{
				list.Items.Add(new ListBoxItem
				{
					Content = L("Chưa có mục nào sẽ chạy — chọn mục ở các tab trước.", "Nothing will run yet — pick items in the tabs first."),
					IsEnabled = false
				});
			}
			list.SelectedIndex = Math.Min(selectedIndex, list.Items.Count - 1);
			System.Windows.Controls.Button button2 = up;
			bool isEnabled = (down.IsEnabled = _customOrder && plan.Count > 1);
			button2.IsEnabled = isEnabled;
			reset.IsEnabled = _customOrder;
			hint.Text = (_customOrder ? L("Kéo-thả bằng chuột, hoặc chọn một bước rồi bấm Lên / Xuống (bàn phím: Alt+↑ / Alt+↓). Vi phạm thứ tự bắt buộc sẽ cảnh báo ngay.", "Drag and drop with the mouse, or select a step and use Up / Down (keyboard: Alt+↑ / Alt+↓). Breaking a required order is flagged right away.") : L("Hệ thống tự xếp thứ tự thông minh, không xung đột. Bật ô trên nếu muốn tự sắp xếp.", "The order is arranged automatically, conflict-free. Tick the box above to arrange it yourself."));
			warnBox.Children.Clear();
			List<(string Vi, string En)> list2 = NewPcOrder.Check(plan, _rules, Tasks);
			if (list2.Count == 0)
			{
				warnBox.Children.Add(Note(L("✓ Không có xung đột thứ tự.", "✓ No order conflicts.")));
			}
			foreach (var item3 in list2)
			{
				warnBox.Children.Add(Warn("⚠ " + L(item3.Vi, item3.En)));
			}
			fix.Visibility = ((!_customOrder || NewPcOrder.Check(plan).Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
			ComboBox[] array2 = new ComboBox[2] { cA, cT };
			foreach (ComboBox comboBox in array2)
			{
				string keep = (comboBox.SelectedItem as ComboBoxItem)?.Tag as string;
				comboBox.Items.Clear();
				for (int k = 0; k < plan.Count; k++)
				{
					comboBox.Items.Add(new ComboBoxItem
					{
						Content = $"{k + 1}. {L(plan[k].Vi, plan[k].En)}",
						Tag = plan[k].Id
					});
				}
				comboBox.SelectedIndex = ((plan.Count == 0) ? (-1) : Math.Max(0, plan.FindIndex((NewPcTask t) => t.Id == keep)));
			}
			string keepFail = (cFail.SelectedItem as ComboBoxItem)?.Tag as string;
			cFail.Items.Clear();
			cFail.Items.Add(new ComboBoxItem
			{
				Content = L("Không bước nào", "None"),
				Tag = ""
			});
			foreach (NewPcTask item4 in plan)
			{
				cFail.Items.Add(new ComboBoxItem
				{
					Content = L(item4.Vi, item4.En),
					Tag = item4.Id
				});
			}
			cFail.SelectedIndex = Math.Max(0, plan.FindIndex((NewPcTask t) => t.Id == keepFail) + 1);
			simBtn.IsEnabled = plan.Count > 0;
			rules.Children.Clear();
			if (_rules.Count == 0)
			{
				rules.Children.Add(Note(L("Chưa có luật. VD: Sau khi Google Chrome thành công thì làm ngay mục Tắt Windows Update.", "No rules yet. E.g.: After Google Chrome succeeds, run Turn off Windows Update next.")));
			}
			foreach (NewPcRule r in _rules.ToList())
			{
				(string, string) tuple3 = NewPcOrder.Describe(r, NameOf);
				DockPanel dockPanel4 = new DockPanel
				{
					Margin = new Thickness(0.0, 2.0, 0.0, 2.0)
				};
				System.Windows.Controls.Button button3 = Small("Xóa", "Delete");
				AutomationProperties.SetName(button3, L("Xóa luật: " + tuple3.Item1, "Delete rule: " + tuple3.Item2));
				button3.Click += (object _, RoutedEventArgs __) =>
				{
					_rules.Remove(r);
					Changed();
				};
				DockPanel.SetDock(button3, Dock.Right);
				dockPanel4.Children.Add(button3);
				dockPanel4.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = "• " + L(tuple3.Item1, tuple3.Item2),
					TextWrapping = TextWrapping.Wrap,
					VerticalAlignment = VerticalAlignment.Center
				});
				rules.Children.Add(dockPanel4);
			}
			filling = false;
			AutoTarget();
			Validate();
			ShowSimHint();
		}
		static System.Windows.Controls.TextBlock Head(string vi, string en, double top = 0.0)
		{
			return new System.Windows.Controls.TextBlock
			{
				Text = L(vi, en),
				FontSize = 15.0,
				FontWeight = FontWeights.SemiBold,
				Margin = new Thickness(0.0, top, 0.0, 4.0)
			};
		}
		void Move(int from, int to)
		{
			if (_customOrder && plan != null && from >= 0 && to >= 0 && from < plan.Count && to < plan.Count && from != to)
			{
				NewPcTask item = plan[from];
				plan.RemoveAt(from);
				plan.Insert(to, item);
				_order = plan.Select((NewPcTask x) => x.Id).ToList();
				QueueAutoSave();
				Fill();
				list.SelectedIndex = to;
				(list.ItemContainerGenerator.ContainerFromIndex(to) as ListBoxItem)?.Focus();
			}
		}
		(string Vi, string En) NameOf(string id)
		{
			NewPcTask newPcTask = Tasks.FirstOrDefault((NewPcTask t) => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
			if (newPcTask == null)
			{
				return (Vi: id, En: id);
			}
			return (Vi: newPcTask.Vi, En: newPcTask.En);
		}
		void Row(UIElement e, int r)
		{
			Grid.SetRow(e, r);
			right.Children.Add(e);
		}
		void ShowSimHint()
		{
			simOut.Children.Clear();
			simOut.Children.Add(Note(L("Bấm \"Chạy thử (giả lập)\" để xem từng bước theo thứ tự cuối cùng, luật nào kích hoạt, bước nào bị bỏ hay làm ngay.", "Click \"Test run (simulated)\" to see each step in the final order, which rules fire, and which steps are skipped or run now.")));
		}
		static System.Windows.Controls.Button Small(string vi, string en)
		{
			System.Windows.Controls.Button button2 = new System.Windows.Controls.Button();
			button2.Content = L(vi, en);
			button2.Padding = new Thickness(10.0, 3.0, 10.0, 3.0);
			button2.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
			button2.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
			AutomationProperties.SetName(button2, L(vi, en));
			return button2;
		}
		void Validate()
		{
			if (!filling && plan != null)
			{
				ComboBox comboBox = cT;
				object obj = (cAct.SelectedItem as ComboBoxItem)?.Tag;
				comboBox.Visibility = ((obj is NewPcRuleAction && (NewPcRuleAction)obj == NewPcRuleAction.Stop) ? Visibility.Collapsed : Visibility.Visible);
				NewPcRule r = Draft();
				object obj2;
				if (plan.Count != 0)
				{
					(string, string)? tuple3 = NewPcOrder.RuleProblem(r, plan, _rules);
					if (tuple3.HasValue)
					{
						(string, string) valueOrDefault = tuple3.GetValueOrDefault();
						obj2 = L(valueOrDefault.Item1, valueOrDefault.Item2);
					}
					else
					{
						obj2 = null;
					}
				}
				else
				{
					obj2 = L("Chưa có bước nào để đặt luật.", "There are no steps to add a rule to.");
				}
				string text = (string)obj2;
				addBtn.IsEnabled = text == null;
				if (text != null)
				{
					problem.Text = "⚠ " + text;
					problem.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarnBrush");
				}
				else
				{
					(string, string) tuple4 = NewPcOrder.Describe(r, NameOf);
					problem.Text = L("Sẽ thêm: " + tuple4.Item1, "Will add: " + tuple4.Item2);
					problem.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextMutedBrush");
				}
			}
		}
		static System.Windows.Controls.TextBlock Warn(string text)
		{
			System.Windows.Controls.TextBlock textBlock2 = Note(text);
			textBlock2.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarnBrush");
			return textBlock2;
		}
		static System.Windows.Controls.TextBlock Word(string text)
		{
			return new System.Windows.Controls.TextBlock
			{
				Text = text,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
			};
		}
	}

	private FrameworkElement ReviewSteps(IReadOnlyList<NewPcTask> job)
	{
		List<NewPcTask> list = PlanOrder(job);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
		};
		if (list.Count == 0)
		{
			return stackPanel;
		}
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 2.0)
		};
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Thứ tự & luật nâng cao…", "Order & advanced rules…"),
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0)
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		button.Click += (object _, RoutedEventArgs __) =>
		{
			OpenAdvanced();
			if (_review != null)
			{
				BuildReviewPage(_review);
			}
		};
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		dockPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = (_customOrder ? L($"Các bước ({list.Count}) — thứ tự tự chọn", $"Steps ({list.Count}) — custom order") : L($"Các bước ({list.Count}) — thứ tự tự động", $"Steps ({list.Count}) — automatic order")),
			FontSize = 15.0,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center
		});
		stackPanel.Children.Add(dockPanel);
		for (int num = 0; num < list.Count; num++)
		{
			NewPcTask newPcTask = list[num];
			string value;
			if (newPcTask.Toggle)
			{
				value = (newPcTask.WantOn ? L(" → Bật", " → On") : L(" → Tắt", " → Off"));
			}
			else
			{
				value = "";
			}
			stackPanel.Children.Add(Note($"{num + 1}. {L(newPcTask.Vi, newPcTask.En)}{value}", 13.0));
		}
		foreach (var item in NewPcOrder.Check(list, _rules, Tasks))
		{
			System.Windows.Controls.TextBlock textBlock = Note("⚠ " + L(item.Vi, item.En), 13.0);
			textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarnBrush");
			stackPanel.Children.Add(textBlock);
		}
		if (_rules.Count > 0)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = L("Luật nếu-thì", "If-then rules"),
				FontWeight = FontWeights.SemiBold,
				Margin = new Thickness(0.0, 6.0, 0.0, 2.0)
			});
			foreach (NewPcRule rule in _rules)
			{
				(string, string) tuple = NewPcOrder.Describe(rule, Name);
				stackPanel.Children.Add(Note("• " + L(tuple.Item1, tuple.Item2), 13.0));
			}
		}
		return stackPanel;
		(string, string) Name(string id)
		{
			NewPcTask newPcTask2 = Tasks.FirstOrDefault((NewPcTask x) => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
			if (newPcTask2 == null)
			{
				return (id, id);
			}
			return (newPcTask2.Vi, newPcTask2.En);
		}
	}

	private void BuildBrowserExt()
	{
		IReadOnlyList<BrowserExtension> readOnlyList = Hub.NewPcBrowserExtensions ?? Array.Empty<BrowserExtension>();
		Executors.Add(new BrowserExtExecutor(this));
		if (readOnlyList.Count > 0)
		{
			EnsureBextGroup(readOnlyList.Any((BrowserExtension e) => e.NewPcDefault));
		}
		int num = 0;
		foreach (BrowserExtension item in readOnlyList)
		{
			NewPcTask newPcTask = NewPcBrowserExt.Child(item, num++);
			newPcTask.Set(NewPcState.Waiting, "đang kiểm tra Chrome / Edge…", "checking Chrome / Edge…");
			_bext.Add((item, newPcTask));
			Add(newPcTask);
		}
		LoadRememberedWeb();
		if (_bext.Count > 0)
		{
			DetectBrowserExtAsync();
		}
	}

	private void EnsureBextGroup(bool anyDefault = false)
	{
		if (BextGroup == null)
		{
			Add(NewPcBrowserExt.Group(anyDefault));
		}
	}

	private void ApplyBrowserExtDefaults()
	{
		if (_bext.Count == 0)
		{
			return;
		}
		List<string> list = null;
		try
		{
			list = Prefs?.Get<List<string>>("newpc.bext_seen");
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.prefs.bext", ex);
		}
		HashSet<string> before = new HashSet<string>(list ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
		HashSet<string> source = NewPcBrowserExt.ApplyNewDefaults(from x in _bext
			where !NewPcBrowserExt.IsWeb(x.E)
			select x.T, before);
		bool flag = false;
		try
		{
			flag = Prefs?.Has("newpc.selected") ?? false;
		}
		catch (Exception ex2)
		{
			Diag.Silent("NewPc.prefs.bext", ex2);
		}
		if (flag)
		{
			foreach (var item2 in _bext.Where(((BrowserExtension E, NewPcTask T) x) => !before.Contains(x.T.Id) && x.T.Selected))
			{
				NewPcTask item = item2.T;
				Remember(item);
			}
		}
		try
		{
			Prefs?.Set("newpc.bext_seen", source.OrderBy((string x) => x, StringComparer.Ordinal).ToList());
		}
		catch (Exception ex3)
		{
			Diag.Silent("NewPc.prefs.bext", ex3);
		}
	}

	private async Task DetectBrowserExtAsync()
	{
		BrowserExtSnapshot snap = null;
		List<BrowserExtension> cat = _bext.Select(((BrowserExtension E, NewPcTask T) x) => x.E).ToList();
		try
		{
			snap = await Task.Run(() => BrowserExtSnapshot.TakeMachine(cat));
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.bext.scan", ex);
		}
		if (Busy)
		{
			return;
		}
		if (snap != null)
		{
			_bextSnap = snap;
			ApplyBrowserExtTarget();
		}
		foreach (var item3 in _bext)
		{
			BrowserExtension item = item3.E;
			NewPcTask item2 = item3.T;
			NewPcState state = item2.State;
			if (((uint)state <= 2u || state == NewPcState.Waiting) ? true : false)
			{
				(NewPcState, string, string) tuple;
				if (snap == null)
				{
					tuple = (NewPcState.Pending, "", "");
				}
				else
				{
					tuple = (item.UsesZip ? NewPcBrowserExt.ZipBaseState(snap.ZipOf(item.Id)) : NewPcBrowserExt.BaseState(NewPcBrowserExt.ForTarget(item, snap.StatesOf(item.Id), KidTarget(item2))));
				}
				item2.Set(tuple.Item1, tuple.Item2, tuple.Item3);
				NewPcPlan.DropUnplannable(item2);
			}
		}
		QueueRefresh();
	}

	private void ApplyBrowserExtTarget()
	{
		NewPcTask bextGroup = BextGroup;
		if (bextGroup == null || _bextSnap == null)
		{
			return;
		}
		if (!_bextTarget.HasValue)
		{
			LoadOptions(bextGroup);
			if (NewPcBrowserExt.MigrateDefaultTarget(bextGroup.Options))
			{
				SaveOptions(bextGroup);
			}
			_bextTarget = NewPcBrowserExt.TargetOf(bextGroup, null, _bextSnap.Present);
		}
		bextGroup.Options["target"] = BrowserExtTarget.ToKey(_bextTarget.Value);
		foreach (var item2 in _bext)
		{
			NewPcTask item = item2.T;
			if (_bextOptLoaded.Add(item.Id) && !item.Options.ContainsKey("target"))
			{
				LoadOptions(item);
				if (item.Options.ContainsKey("target"))
				{
					_bextExplicit.Add(item.Id);
				}
			}
			else if (item.Options.ContainsKey("target") && item.Selected)
			{
				_bextExplicit.Add(item.Id);
			}
			if (item.Selected && item.Options.ContainsKey("target"))
			{
				_bextExplicit.Add(item.Id);
			}
			else if (!_bextExplicit.Contains(item.Id))
			{
				item.Options["target"] = BrowserExtTarget.ToKey(_bextTarget.Value);
			}
		}
	}

	private ExtTarget KidTarget(NewPcTask k)
	{
		return NewPcBrowserExt.TargetOf(k, null, _bextSnap?.Present ?? BrowserExtSnapshot.Browsers);
	}

	private void SetBrowserExtTarget(ExtTarget t)
	{
		_bextTarget = t;
		NewPcTask bextGroup = BextGroup;
		if (bextGroup != null)
		{
			bextGroup.Options["target"] = BrowserExtTarget.ToKey(t);
			SaveOptions(bextGroup);
		}
		foreach (var (e, newPcTask) in _bext.Where(((BrowserExtension E, NewPcTask T) x) => !x.T.Selected && !_bextExplicit.Contains(x.T.Id)))
		{
			newPcTask.Options["target"] = BrowserExtTarget.ToKey(t);
			RestateKid(e, newPcTask);
		}
		QueueRefresh();
		PaintBrowserExtList();
	}

	private void SetKidTarget(BrowserExtension e, NewPcTask k, ExtTarget t)
	{
		if (!Busy)
		{
			k.Options["target"] = BrowserExtTarget.ToKey(t);
			_bextExplicit.Add(k.Id);
			SaveOptions(k);
			RestateKid(e, k);
			SelectionChanged?.Invoke(k);
			QueueRefresh();
		}
	}

	private void RestateKid(BrowserExtension e, NewPcTask k)
	{
		bool flag = _bextSnap == null || e.UsesZip;
		if (!flag)
		{
			NewPcState state = k.State;
			bool flag2 = (uint)state <= 1u;
			flag = !flag2;
		}
		if (!flag)
		{
			if (NewPcBrowserExt.IsWeb(e))
			{
				RecheckWebAsync(e, k);
				return;
			}
			(NewPcState, string, string) tuple = NewPcBrowserExt.BaseState(NewPcBrowserExt.ForTarget(e, _bextSnap.StatesOf(e.Id), KidTarget(k)));
			k.Set(tuple.Item1, tuple.Item2, tuple.Item3);
		}
	}

	private FrameworkElement KidTargetChips(BrowserExtension e, NewPcTask k)
	{
		List<ExtTarget> list = ((_bextSnap == null) ? new List<ExtTarget>() : BrowserExtTarget.Choices(_bextSnap.Present));
		if (list.Count < 2 || BrowserExtTarget.OnlyFor(e).HasValue || e.UsesZip)
		{
			return null;
		}
		ExtTarget extTarget = KidTarget(k);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(28.0, 0.0, 0.0, 4.0)
		};
		stackPanel.Children.Add(Note(L("Cài vào:", "Install into:"), 12.0));
		foreach (ExtTarget item in list)
		{
			string text = item switch
			{
				ExtTarget.Edge => "Edge", 
				ExtTarget.Both => L("Cả hai", "Both"), 
				_ => "Chrome", 
			};
			bool flag = item == extTarget;
			System.Windows.Controls.Button button = new System.Windows.Controls.Button
			{
				Content = (flag ? "✓ " : "") + text,
				FontSize = 12.0,
				Padding = new Thickness(9.0, 1.0, 9.0, 1.0),
				Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
				MinHeight = 0.0,
				IsEnabled = !Busy,
				Tag = k.Id + "|" + item
			};
			button.SetResourceReference(FrameworkElement.StyleProperty, flag ? "HubBtnMain" : "HubBtnSoft");
			AutomationProperties.SetName(button, L("Cài " + e.DisplayName + " vào " + text, "Install " + e.DisplayName + " into " + text));
			AutomationProperties.SetItemStatus(button, flag ? L("Đang chọn", "Selected") : L("Không chọn", "Not selected"));
			ExtTarget v = item;
			button.Click += (object _, RoutedEventArgs __) =>
			{
				if (KidTarget(k) != v)
				{
					SetKidTarget(e, k, v);
				}
			};
			stackPanel.Children.Add(button);
		}
		return stackPanel;
	}

	private FrameworkElement BrowserExtTargetRow()
	{
		List<ExtTarget> list = ((_bextSnap == null) ? new List<ExtTarget>() : BrowserExtTarget.Choices(_bextSnap.Present));
		if (list.Count < 2)
		{
			return null;
		}
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 2.0, 0.0, 8.0)
		};
		wrapPanel.Children.Add(Note(L("Mặc định cài vào (mục mới chọn):", "Default install target (newly picked items):")));
		foreach (ExtTarget item in list)
		{
			string text = item switch
			{
				ExtTarget.Edge => "Edge", 
				ExtTarget.Both => L("Cả hai", "Both"), 
				_ => "Chrome", 
			};
			RadioButton radioButton = new RadioButton
			{
				Content = text,
				GroupName = "bextTarget",
				IsChecked = (_bextTarget == item),
				IsEnabled = !Busy,
				Margin = new Thickness(10.0, 2.0, 0.0, 2.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			AutomationProperties.SetName(radioButton, L("Mặc định cài tiện ích vào " + text, "Install extensions into " + text + " by default"));
			ExtTarget v = item;
			radioButton.Checked += (object _, RoutedEventArgs __) =>
			{
				if (!Busy && _bextTarget != v)
				{
					SetBrowserExtTarget(v);
				}
			};
			wrapPanel.Children.Add(radioButton);
		}
		return wrapPanel;
	}

	private FrameworkElement BrowserExtEnableRow()
	{
		List<ExtEnablePanel.Item> items = (from x in _bext
			where !x.E.UsesZip && _job.Contains(x.T) && x.T.State == NewPcState.Success
			select new ExtEnablePanel.Item(x.E, BrowserExtTarget.Targets(x.E, KidTarget(x.T))) into i
			where i.Browsers.Count > 0
			select i).ToList();
		if (items.Count == 0)
		{
			return null;
		}
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Bật tiện ích…", "Enable extensions…"),
			Padding = new Thickness(14.0, 5.0, 14.0, 5.0),
			FontSize = 12.5
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		AutomationProperties.SetName(button, L($"Bật {items.Count} tiện ích trình duyệt vừa cài", $"Enable the {items.Count} browser extensions just installed"));
		button.Click += (object _, RoutedEventArgs __) =>
		{
			ExtEnablePanel.ShowDialog(Window.GetWindow(this), items);
		};
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		dockPanel.Children.Add(Note(L($"Tiện ích trình duyệt: {items.Count} tiện ích vừa cài đang chờ bạn bật trong trình duyệt.", $"Browser extensions: {items.Count} just installed, waiting for you to enable them in the browser."), 13.0));
		return dockPanel;
	}

	private void PaintBextHost()
	{
		if (Host == null || (_bextView == null && _chip != "bext"))
		{
			return;
		}
		if (_bextView == null)
		{
			Grid grid = CardsOverlay();
			if (grid == null)
			{
				return;
			}
			StackPanel stackPanel = new StackPanel
			{
				Margin = new Thickness(24.0, 8.0, 24.0, 16.0),
				MaxWidth = 900.0,
				HorizontalAlignment = HorizontalAlignment.Left
			};
			stackPanel.Children.Add(Note(L("Chọn tiện ích sẽ cài cho Chrome / Edge có trên máy. Tiện ích cài sau phần mềm (trình duyệt cài trong cùng kế hoạch thì có trước). Lần mở trình duyệt tới, trình duyệt sẽ hỏi bật tiện ích.", "Pick the extensions to install for Chrome / Edge on this PC. Extensions install after the apps (a browser installed in the same plan comes first). The next time the browser opens, it asks to enable them."), 13.0));
			_bextTargetHost = new ContentControl
			{
				Focusable = false,
				IsTabStop = false
			};
			stackPanel.Children.Add(_bextTargetHost);
			BrowserExtWebSearch(stackPanel);
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = L("Tiện ích đã duyệt", "Approved extensions"),
				FontWeight = FontWeights.SemiBold,
				FontSize = 14.0,
				Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
			});
			_bextBulkHost = new ContentControl
			{
				Focusable = false,
				IsTabStop = false
			};
			stackPanel.Children.Add(_bextBulkHost);
			_bextListPanel = new StackPanel();
			AutomationProperties.SetName(_bextListPanel, L("Danh sách tiện ích trình duyệt", "Browser extension list"));
			stackPanel.Children.Add(_bextListPanel);
			_bextView = new ScrollViewer
			{
				Content = stackPanel,
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
				Visibility = Visibility.Collapsed
			};
			AutomationProperties.SetName(_bextView, L("Tiện ích trình duyệt", "Browser extensions"));
			grid.Children.Add(_bextView);
			Host.Search.TextChanged += (object _, TextChangedEventArgs __) =>
			{
				if (_chip == "bext")
				{
					PaintBextTab();
					BextWebQueryChanged();
				}
			};
		}
		bool flag = _chip == "bext";
		_bextView.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (!flag)
		{
			if (_chip != "office" || _officeView == null)
			{
				Host.Cards.Visibility = Visibility.Visible;
			}
		}
		else
		{
			Host.Cards.Visibility = Visibility.Collapsed;
			PaintBextTab();
		}
	}

	private void PaintBextTab()
	{
		if (_bextView != null)
		{
			_bextTargetHost.Content = BrowserExtTargetRow();
			if (_bextQ != null)
			{
				_bextQ.IsEnabled = !Busy;
			}
			PaintBrowserExtList();
			PaintBrowserExtWeb();
		}
	}

	private void PaintBrowserExtList()
	{
		if (_bextListPanel == null)
		{
			return;
		}
		string raw = (Host?.Search.Text ?? "").Trim();
		string q = ToolsSearchCore.Normalize(raw);
		IReadOnlyDictionary<string, float> cos = ((raw.Length == 0) ? null : SemanticSearchService.Instance.Result("hub.browserext", raw, () =>
		{
			if (_chip == "bext" && (Host?.Search.Text ?? "").Trim() == raw)
			{
				_bextListSig = null;
				PaintBrowserExtList();
			}
		})?.Scores);
		Func<NewPcTask, bool> pass = Filters[_filter].Pass;
		List<(BrowserExtension, NewPcTask)> list = _bext.Where(((BrowserExtension E, NewPcTask T) x) => pass(x.T) && (TextHit(x) || (!NewPcBrowserExt.IsWeb(x.E) && ExtIntentLogic.Accept(x.E, raw, Cos(x.E))))).ToList();
		if (q.Length > 0)
		{
			list = (from p in list.Select(((BrowserExtension E, NewPcTask T) x, int i) => (x: x, i: i))
				orderby (!TextHit(p.x)) ? 1 : 0, ExtIntentLogic.Score(p.x.E, raw, Cos(p.x.E)) descending, p.i
				select p.x).ToList();
		}
		_bextShown.Clear();
		_bextShown.AddRange(list);
		if (_bextBulkHost != null)
		{
			_bextBulkHost.Content = BrowserExtBulkRow();
		}
		string text = $"{Busy}|{_bextTarget}|{_bextSnap == null}|{q}|{cos != null}|{_filter}|" + string.Join(";", list.Select(((BrowserExtension E, NewPcTask T) x) => $"{x.T.Id},{x.T.State},{x.T.Selected},{x.T.Plannable},{x.T.ReasonVi},{KidTarget(x.T)}"));
		if (text == _bextListSig)
		{
			return;
		}
		_bextListSig = text;
		string text2 = (Keyboard.FocusedElement as FrameworkElement)?.Tag as string;
		bool flag = text2 != null && _bextListPanel.IsKeyboardFocusWithin;
		_bextListPanel.Children.Clear();
		if (list.Count == 0)
		{
			_bextListPanel.Children.Add(Note((_bext.Count == 0) ? L("Danh mục chưa có tiện ích trình duyệt — tìm trên Chrome Web Store ở trên.", "The catalog has no browser extensions yet — search the Chrome Web Store above.") : L("Không có tiện ích nào khớp.", "No matching extensions.")));
		}
		foreach (var item2 in list)
		{
			BrowserExtension e = item2.Item1;
			NewPcTask item = item2.Item2;
			NewPcTask k = item;
			bool flag2 = NewPcBrowserExt.IsWeb(e);
			CheckBox cb = new CheckBox
			{
				IsChecked = k.Selected,
				IsEnabled = (!Busy && (k.Plannable || k.Selected)),
				Margin = new Thickness(0.0, 5.0, 0.0, 3.0),
				Tag = k.Id
			};
			StackPanel stackPanel = new StackPanel
			{
				Children = { (UIElement)new System.Windows.Controls.TextBlock
				{
					Text = e.DisplayName,
					FontWeight = FontWeights.SemiBold,
					TextWrapping = TextWrapping.Wrap
				} }
			};
			string text3 = (flag2 ? L(k.SubVi, k.SubEn) : BrowserExtLogic.Description(e, LanguageManager.IsEnglish));
			string text4 = StatusText(k);
			if (k.State == NewPcState.Present || (k.State == NewPcState.Success && _bextSnap != null && BrowserExtSnapshot.Browsers.Any((BrowserKind b) => _bextSnap.InProfile(b, e.IdFor(b)))))
			{
				text4 = L("Đã có trên máy", "Already on this PC");
			}
			if (text3.Length > 0)
			{
				stackPanel.Children.Add(Note(text3, 12.0));
			}
			if (flag2 && k.Options.TryGetValue("cws_unrev", out var value) && value != "0")
			{
				System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
				{
					Text = L("Chưa qua CA05 duyệt", "Not reviewed by CA05"),
					FontSize = 12.0,
					Margin = new Thickness(0.0, 1.0, 0.0, 2.0)
				};
				textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarnBrush");
				stackPanel.Children.Add(textBlock);
			}
			if (text4.Length > 0)
			{
				stackPanel.Children.Add(Note(text4, 12.0));
			}
			Border icon = (flag2 ? ExtWebFetch.Icon(k.Options.TryGetValue("cws_icon", out var value2) ? value2 : null, 30.0) : InstallHubWindow.ExtIcon(e.IconUrl, 30.0));
			cb.Content = InstallHubWindow.WithIcon(icon, stackPanel);
			AutomationProperties.SetName(cb, e.DisplayName);
			cb.Checked += (object _, RoutedEventArgs __) =>
			{
				Changed(on: true);
			};
			cb.Unchecked += (object _, RoutedEventArgs __) =>
			{
				Changed(on: false);
			};
			_bextListPanel.Children.Add(cb);
			FrameworkElement frameworkElement = KidTargetChips(e, k);
			if (frameworkElement != null)
			{
				_bextListPanel.Children.Add(frameworkElement);
			}
			if (flag && k.Id == text2)
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					cb.Focus();
				}), DispatcherPriority.Input);
			}
			void Changed(bool on)
			{
				if (Busy)
				{
					if (cb.IsChecked != k.Selected)
					{
						cb.IsChecked = k.Selected;
					}
				}
				else if (k.Selected != on)
				{
					k.Selected = on;
					k.Touched = true;
					Remember(k);
					SelectionChanged?.Invoke(k);
					QueueRefresh();
				}
			}
		}
		float Cos(BrowserExtension browserExtension)
		{
			if (cos == null || !cos.TryGetValue(browserExtension.Id, out var value3))
			{
				return float.NaN;
			}
			return value3;
		}
		bool TextHit((BrowserExtension E, NewPcTask T) x)
		{
			if (q.Length == 0)
			{
				return true;
			}
			string text5 = $"{x.E.Name} {x.E.NameEn} {x.E.Publisher} {x.E.DescriptionVi} {x.E.DescriptionEn} {x.T.SubVi} {x.T.SubEn}";
			if (!ToolsSearchCore.ContainsNormalized(text5, q))
			{
				return ExtIntentLogic.IntentHit(text5, raw);
			}
			return true;
		}
	}

	private static bool BextRetargetable(BrowserExtension e)
	{
		if (e != null && !e.UsesZip)
		{
			return !BrowserExtTarget.OnlyFor(e).HasValue;
		}
		return false;
	}

	private FrameworkElement BrowserExtBulkRow()
	{
		WrapPanel row = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		AutomationProperties.SetName(row, L("Thao tác với tiện ích đã chọn", "Actions for selected extensions"));
		List<(BrowserExtension, NewPcTask)> list = _bextShown.Where(((BrowserExtension E, NewPcTask T) x) => x.T.Plannable && !x.T.Selected).ToList();
		List<(BrowserExtension, NewPcTask)> list2 = _bextShown.Where(((BrowserExtension E, NewPcTask T) x) => x.T.Selected).ToList();
		Btn(L("Chọn tất cả", "Select all"), list.Count > 0, () =>
		{
			BextSetSelected(on: true);
		});
		Btn(L("Bỏ chọn", "Clear selection"), list2.Count > 0, () =>
		{
			BextSetSelected(on: false);
		});
		List<ExtTarget> list3 = ((_bextSnap == null) ? new List<ExtTarget>() : BrowserExtTarget.Choices(_bextSnap.Present));
		if (list3.Count >= 2)
		{
			System.Windows.Controls.TextBlock textBlock = Note(L("Đặt đích cho mục đã chọn:", "Set target for selected:"), 12.0);
			textBlock.VerticalAlignment = VerticalAlignment.Center;
			textBlock.Margin = new Thickness(8.0, 0.0, 6.0, 4.0);
			row.Children.Add(textBlock);
			bool enabled = _bext.Any(((BrowserExtension E, NewPcTask T) x) => x.T.Selected && BextRetargetable(x.E));
			foreach (ExtTarget item in list3)
			{
				string text = item switch
				{
					ExtTarget.Edge => "Edge", 
					ExtTarget.Both => L("Cả hai", "Both"), 
					_ => "Chrome", 
				};
				ExtTarget v = item;
				AutomationProperties.SetName(Btn(text, enabled, () =>
				{
					BextRetargetSelected(v);
				}), L("Cài các tiện ích đã chọn vào " + text, "Install the selected extensions into " + text));
			}
		}
		return row;
		System.Windows.Controls.Button Btn(string text2, bool flag, Action click)
		{
			System.Windows.Controls.Button button = new System.Windows.Controls.Button
			{
				Content = text2,
				FontSize = 12.0,
				Padding = new Thickness(10.0, 2.0, 10.0, 2.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 4.0),
				MinHeight = 0.0,
				IsEnabled = (flag && !Busy)
			};
			button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
			AutomationProperties.SetName(button, text2);
			button.Click += (object _, RoutedEventArgs __) =>
			{
				click();
			};
			row.Children.Add(button);
			return button;
		}
	}

	private void BextSetSelected(bool on)
	{
		if (Busy)
		{
			return;
		}
		foreach (var item2 in _bextShown.ToList())
		{
			NewPcTask item = item2.T;
			if (item.Selected != on && (!on || item.Plannable))
			{
				item.Selected = on;
				item.Touched = true;
				Remember(item);
				SelectionChanged?.Invoke(item);
			}
		}
		_bextListSig = null;
		QueueRefresh();
		PaintBextTab();
	}

	private void BextRetargetSelected(ExtTarget t)
	{
		if (Busy)
		{
			return;
		}
		foreach (var (e, newPcTask) in _bext.Where(((BrowserExtension E, NewPcTask T) x) => x.T.Selected && BextRetargetable(x.E)).ToList())
		{
			newPcTask.Options["target"] = BrowserExtTarget.ToKey(t);
			_bextExplicit.Add(newPcTask.Id);
			SaveOptions(newPcTask);
			RestateKid(e, newPcTask);
			SelectionChanged?.Invoke(newPcTask);
		}
		_bextListSig = null;
		QueueRefresh();
		PaintBextTab();
	}

	private string BextTargetNames()
	{
		return NewPcBrowserExt.BrowserNames(BrowserExtTarget.BrowsersOf(_bextTarget.GetValueOrDefault()));
	}

	private void LoadRememberedWeb()
	{
		List<ProfileBrowserExt> records = null;
		try
		{
			records = Prefs?.Get<List<ProfileBrowserExt>>("newpc.bext_web");
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.prefs.bextWeb", ex);
		}
		foreach (ExtWebItem item in NewPcBrowserExt.AcceptRecords(records, BextWebConfig))
		{
			NewPcTask newPcTask = AddWebTask(item, select: false, remember: false);
			if (newPcTask != null)
			{
				bool touched = (newPcTask.DefaultsApplied = false);
				newPcTask.Touched = touched;
			}
		}
	}

	private void SaveRememberedWeb()
	{
		List<ProfileBrowserExt> list = (from x in _bext
			select NewPcBrowserExt.ToRecord(x.T) into r
			where r != null
			select r).ToList();
		if (list.Count > 20)
		{
			list = list.Skip(list.Count - 20).ToList();
		}
		while (list.Count > 0 && JsonSerializer.Serialize(list).Length > 7000)
		{
			list.RemoveAt(0);
		}
		try
		{
			Prefs?.Set("newpc.bext_web", list);
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.prefs.bextWeb", ex);
		}
	}

	private List<NewPcTask> AddWebFromProfile(Profile p)
	{
		List<NewPcTask> list = new List<NewPcTask>();
		if (p?.BrowserExtensions == null)
		{
			return list;
		}
		foreach (ExtWebItem item in NewPcBrowserExt.AcceptRecords(p.BrowserExtensions, BextWebConfig))
		{
			string webId = "bext:cws-" + item.Id;
			if (!p.Settings.Any((ProfileSetting s) => s.Id == webId))
			{
				continue;
			}
			BrowserExtension cat = NewPcBrowserExt.CatalogMatch(_bext.Select(((BrowserExtension E, NewPcTask T) x) => x.E), item.Id);
			if (cat != null)
			{
				list.Add(_bext.First(((BrowserExtension E, NewPcTask T) x) => x.E == cat).T);
			}
			else
			{
				AddWebTask(item, select: false, remember: false);
			}
		}
		return list;
	}

	private NewPcTask AddWebTask(ExtWebItem it, bool select, bool remember = true)
	{
		var (browserExtension, t) = NewPcBrowserExt.WebChild(it, _bextWebOrder++);
		if (browserExtension == null || _bext.Any(((BrowserExtension E, NewPcTask T) x) => x.T.Id == t.Id))
		{
			return null;
		}
		t.Selected = select;
		t.Set(NewPcState.Waiting, "đang kiểm tra Chrome…", "checking Chrome…");
		EnsureBextGroup();
		_bext.Add((browserExtension, t));
		Add(t);
		ApplyBrowserExtTarget();
		if (remember)
		{
			SaveRememberedWeb();
		}
		DetectWebAsync(browserExtension, t);
		return t;
	}

	private Task RecheckWebAsync(BrowserExtension e, NewPcTask t)
	{
		t.Set(NewPcState.Waiting, "đang kiểm tra Chrome / Edge…", "checking Chrome / Edge…");
		return DetectWebAsync(e, t);
	}

	private async Task DetectWebAsync(BrowserExtension e, NewPcTask t)
	{
		BrowserExtSnapshot snap = null;
		try
		{
			snap = await Task.Run(() => BrowserExtSnapshot.TakeMachine(new BrowserExtension[1] { e }));
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.bextWeb.scan", ex);
		}
		if (!Busy && t.State == NewPcState.Waiting)
		{
			(NewPcState, string, string) tuple = ((snap == null) ? (NewPcState.Pending, "", "") : NewPcBrowserExt.BaseState(NewPcBrowserExt.ForTarget(e, snap.StatesOf(e.Id), KidTarget(t))));
			t.Set(tuple.Item1, tuple.Item2, tuple.Item3);
			NewPcPlan.DropUnplannable(t);
			QueueRefresh();
		}
	}

	private void BrowserExtWebSearch(StackPanel body)
	{
		_bextQ = null;
		_bextWebBox = null;
		if (BextWebConfig.Mode != ExtSearchMode.Off)
		{
			body.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = L("Tìm trên Chrome Web Store", "Search the Chrome Web Store"),
				FontWeight = FontWeights.SemiBold,
				FontSize = 14.0,
				Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
			});
			_bextQ = new System.Windows.Controls.TextBox
			{
				Text = _bextWebText,
				Padding = new Thickness(8.0, 5.0, 8.0, 5.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0),
				MaxWidth = 520.0,
				HorizontalAlignment = HorizontalAlignment.Left,
				MinWidth = 320.0,
				ToolTip = L("Gõ ít nhất 2 ký tự để tìm tiện ích trên Chrome Web Store.", "Type at least 2 characters to search the Chrome Web Store.")
			};
			AutomationProperties.SetName(_bextQ, L("Tìm tiện ích trên Chrome Web Store", "Search extensions on the Chrome Web Store"));
			if (_bextWebTimer == null)
			{
				_bextWebTimer = NewWebTimer();
			}
			_bextQ.TextChanged += (object _, TextChangedEventArgs __) =>
			{
				BextWebQueryChanged();
			};
			body.Children.Add(_bextQ);
			_bextWebBox = new StackPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
			};
			AutomationProperties.SetName(_bextWebBox, L("Kết quả trên Chrome Web Store", "Chrome Web Store results"));
			body.Children.Add(_bextWebBox);
		}
	}

	private DispatcherTimer NewWebTimer()
	{
		DispatcherTimer t = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(500L)
		};
		t.Tick += (object? _, EventArgs __) =>
		{
			t.Stop();
			_ = BextWebSearchAsync();
		};
		return t;
	}

	private string BextWebInput()
	{
		string text = _bextQ?.Text ?? _bextWebText ?? "";
		if (text.Trim().Length > 0)
		{
			return text;
		}
		if (!(_chip == "bext"))
		{
			return "";
		}
		return Host?.Search.Text ?? "";
	}

	private void BextWebQueryChanged()
	{
		_bextWebText = _bextQ?.Text ?? "";
		if (_bextWebTimer != null)
		{
			_bextWebTimer.Stop();
			if (ExtWebSearchLogic.NormalizeQuery(BextWebInput()) == null)
			{
				_bextWebCts?.Cancel();
				_bextWebQuery = null;
				_bextWebLoading = false;
				_bextWebErr = ExtWebError.None;
				_bextWebItems = new List<ExtWebItem>();
				PaintBrowserExtWeb();
			}
			else
			{
				_bextWebTimer.Start();
			}
		}
	}

	private async Task BextWebSearchAsync()
	{
		string text = ExtWebSearchLogic.NormalizeQuery(BextWebInput());
		BrowserExtSearchConfig cfg = BextWebConfig;
		if (text == null || cfg.Mode == ExtSearchMode.Off || (text == _bextWebQuery && (_bextWebLoading || _bextWebErr == ExtWebError.None)))
		{
			return;
		}
		_bextWebCts?.Cancel();
		CancellationTokenSource cts = (_bextWebCts = new CancellationTokenSource());
		_bextWebQuery = text;
		_bextWebErr = ExtWebError.None;
		_bextWebLoading = true;
		PaintBrowserExtWeb();
		List<ExtWebItem> items = new List<ExtWebItem>();
		ExtWebError err = ExtWebError.None;
		int hidden = 0;
		try
		{
			List<List<ExtWebItem>> lists = new List<List<ExtWebItem>>();
			foreach (string sq in ExtIntentLogic.StoreQueries(text))
			{
				var (item, extWebError) = await ExtWebFetch.SearchAsync(cfg, sq, LanguageManager.IsEnglish, cts.Token);
				if (extWebError == ExtWebError.None)
				{
					lists.Add(item);
					hidden = Math.Max(hidden, ExtWebFetch.ServerHidden(sq, LanguageManager.IsEnglish));
				}
				else
				{
					err = extWebError;
				}
			}
			if (lists.Count > 0)
			{
				items = ExtIntentLogic.Merge(lists);
				err = ExtWebError.None;
			}
		}
		catch (OperationCanceledException)
		{
			return;
		}
		catch (Exception ex2)
		{
			Diag.Silent("NewPc.bextWeb", ex2);
			items = new List<ExtWebItem>();
			err = ExtWebError.Network;
		}
		if (!cts.IsCancellationRequested && cts == _bextWebCts)
		{
			_bextWebLoading = false;
			_bextWebErr = err;
			_bextWebItems = items;
			_bextWebServerHidden = hidden;
			PaintBrowserExtWeb();
		}
	}

	private void PaintBrowserExtWeb()
	{
		if (_bextWebBox == null)
		{
			return;
		}
		List<string> catalogChromeIds = (from x in _bext
			where !NewPcBrowserExt.IsWeb(x.E) && x.E.ChromeId.Length > 0
			select x.E.ChromeId).ToList();
		int belowThreshold = 0;
		List<ExtWebItem> list = ((_bextWebQuery == null) ? new List<ExtWebItem>() : ExtWebSearchLogic.Filter(_bextWebItems, BextWebConfig, catalogChromeIds, out belowThreshold));
		int num = ExtWebSearchLogic.HiddenCount(belowThreshold, _bextWebServerHidden, _bextWebItems.Count);
		string text = $"{_bextWebQuery}|{num}|{_bextWebLoading}|{_bextWebErr}|{Busy}|" + string.Join(";", list.Select((ExtWebItem x) =>
		{
			string id = x.Id;
			NewPcTask newPcTask = BextTaskFor(x.Id);
			return id + "," + ((newPcTask != null) ? $"{newPcTask.Selected},{newPcTask.State}" : "-");
		}));
		if (text == _bextWebSig)
		{
			return;
		}
		_bextWebSig = text;
		_bextWebBox.Children.Clear();
		if (_bextWebQuery == null)
		{
			return;
		}
		string text2;
		if (_bextWebLoading)
		{
			text2 = L("Đang tìm trên Chrome Web Store…", "Searching the Chrome Web Store…");
		}
		else if (_bextWebErr != ExtWebError.None)
		{
			text2 = ExtWebSearchLogic.ErrorText(_bextWebErr, LanguageManager.IsEnglish);
		}
		else if (list.Count == 0 && num > 0)
		{
			text2 = ExtWebSearchLogic.ThresholdText(num, BextWebConfig, LanguageManager.IsEnglish);
		}
		else
		{
			text2 = ((list.Count == 0) ? L("Không tìm thấy tiện ích nào trên Chrome Web Store.", "No extensions found on the Chrome Web Store.") : "");
		}
		if (text2.Length > 0)
		{
			System.Windows.Controls.TextBlock textBlock = Note(text2);
			if (_bextWebErr != ExtWebError.None && !_bextWebLoading)
			{
				textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarnBrush");
			}
			_bextWebBox.Children.Add(textBlock);
		}
		if (_bextWebLoading)
		{
			return;
		}
		if (list.Count > 0)
		{
			_bextWebBox.Children.Add(Note(L("Tick để thêm vào kế hoạch (cài vào " + BextTargetNames() + " khi chạy kế hoạch).", "Tick to add to the plan (installs to " + BextTargetNames() + " when the plan runs)."), 12.0));
		}
		foreach (ExtWebItem item in list)
		{
			_bextWebBox.Children.Add(BextWebRow(item));
		}
		if (list.Count > 0 && num > 0)
		{
			_bextWebBox.Children.Add(Note(ExtWebSearchLogic.ThresholdText(num, BextWebConfig, LanguageManager.IsEnglish), 12.0));
		}
	}

	private NewPcTask BextTaskFor(string chromeId)
	{
		BrowserExtension cat = NewPcBrowserExt.CatalogMatch(_bext.Select(((BrowserExtension E, NewPcTask T) x) => x.E), chromeId);
		if (cat != null)
		{
			return _bext.First(((BrowserExtension E, NewPcTask T) x) => x.E == cat).T;
		}
		return _bext.FirstOrDefault(((BrowserExtension E, NewPcTask T) x) => NewPcBrowserExt.IsWeb(x.E) && x.E.ChromeId == chromeId).T;
	}

	private FrameworkElement BextWebRow(ExtWebItem it)
	{
		bool isEnglish = LanguageManager.IsEnglish;
		NewPcTask newPcTask = BextTaskFor(it.Id);
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = it.Name,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		});
		string text = ExtWebSearchLogic.Stats(it.Rating, it.Users, isEnglish);
		if (text.Length > 0)
		{
			stackPanel.Children.Add(Note(text, 12.0));
		}
		if (!it.Curated)
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = L("Chưa qua CA05 duyệt", "Not reviewed by CA05"),
				FontSize = 12.0,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
			};
			textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarnBrush");
			stackPanel.Children.Add(textBlock);
		}
		if (newPcTask != null && newPcTask.State == NewPcState.Present)
		{
			stackPanel.Children.Add(Note(L("Đã có trên máy", "Already on this PC"), 12.0));
		}
		CheckBox cb = new CheckBox
		{
			IsChecked = (newPcTask?.Selected ?? false),
			Margin = new Thickness(0.0, 4.0, 0.0, 3.0),
			IsEnabled = (!Busy && (newPcTask == null || newPcTask.Plannable || newPcTask.Selected)),
			Content = InstallHubWindow.WithIcon(ExtWebFetch.Icon(it.IconUrl, 30.0), stackPanel)
		};
		AutomationProperties.SetName(cb, L("Thêm " + it.Name + " vào kế hoạch", "Add " + it.Name + " to the plan"));
		cb.Checked += (object _, RoutedEventArgs __) =>
		{
			if (!BextWebPick(it, on: true))
			{
				cb.IsChecked = false;
			}
		};
		cb.Unchecked += (object _, RoutedEventArgs __) =>
		{
			BextWebPick(it, on: false);
		};
		return cb;
	}

	private bool BextWebPick(ExtWebItem it, bool on)
	{
		if (Busy || it == null)
		{
			return false;
		}
		NewPcTask newPcTask = BextTaskFor(it.Id);
		if (newPcTask != null)
		{
			if (newPcTask.Selected == on)
			{
				return true;
			}
			if (on && !newPcTask.Plannable)
			{
				return false;
			}
			newPcTask.Selected = on;
			newPcTask.Touched = true;
			Remember(newPcTask);
			SelectionChanged?.Invoke(newPcTask);
			QueueRefresh();
			return true;
		}
		if (!on)
		{
			return true;
		}
		if (!it.Curated)
		{
			System.Windows.MessageBoxResult messageBoxResult = AppDialog.Choice(Window.GetWindow(this), ExtWebSearchLogic.ConfirmMessage(it, LanguageManager.IsEnglish, BextTargetNames()), L("Thêm tiện ích chưa qua CA05 duyệt", "Add an extension not reviewed by CA05"), L("Thêm vào kế hoạch", "Add to plan"), L("Xem trên cửa hàng", "View in store"), L("Huỷ", "Cancel"), MessageBoxImage.Exclamation);
			if (messageBoxResult == System.Windows.MessageBoxResult.No)
			{
				string text = ExtWebSearchLogic.StoreUrl(it.Id);
				if (text.Length > 0)
				{
					try
					{
						SoftwareCenterService.OpenUrl(text);
					}
					catch (Exception ex)
					{
						Diag.Silent("NewPc.bextWebStore", ex);
					}
				}
				return false;
			}
			if (messageBoxResult != System.Windows.MessageBoxResult.Yes || Busy)
			{
				return false;
			}
		}
		NewPcTask newPcTask2 = AddWebTask(it, select: true);
		if (newPcTask2 == null)
		{
			return false;
		}
		Remember(newPcTask2);
		SelectionChanged?.Invoke(newPcTask2);
		QueueRefresh();
		return true;
	}

	private FrameworkElement CartLayer()
	{
		Border border = new Border
		{
			Background = new SolidColorBrush(Color.FromArgb(85, 0, 0, 0))
		};
		border.MouseLeftButtonUp += (object _, MouseButtonEventArgs __) =>
		{
			CloseCart();
		};
		_cartLayer.Children.Add(border);
		_cartDrawer.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		_cartDrawer.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
		_cartDrawer.Child = _cartBody;
		AutomationProperties.SetName(_cartDrawer, L("Danh sách đã chọn", "Selected items"));
		_cartLayer.Children.Add(_cartDrawer);
		_cartLayer.SizeChanged += (object _, SizeChangedEventArgs __) =>
		{
			FitCart();
		};
		_cartLayer.PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.Escape)
			{
				if (_cartDetail != null)
				{
					_cartDetail = null;
					PaintCart(force: true);
				}
				else
				{
					CloseCart();
				}
				e.Handled = true;
			}
		};
		if (Host.Bar.CountText.Parent is FrameworkElement frameworkElement)
		{
			if (frameworkElement is Panel panel)
			{
				panel.Background = Brushes.Transparent;
			}
			frameworkElement.Cursor = Cursors.Hand;
			frameworkElement.Focusable = true;
			frameworkElement.ToolTip = L("Xem và chỉnh các mục đã chọn", "View and edit the selected items");
			AutomationProperties.SetName(frameworkElement, L("Xem danh sách đã chọn", "View the selected items"));
			frameworkElement.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
			{
				e.Handled = true;
				OpenCart();
			};
			frameworkElement.KeyDown += (object _, KeyEventArgs e) =>
			{
				Key key = e.Key;
				if ((key == Key.Return || key == Key.Space) ? true : false)
				{
					e.Handled = true;
					OpenCart();
				}
			};
			Host.Bar.CountText.TextDecorations = TextDecorations.Underline;
			Host.Bar.CountText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubAccentBrush");
		}
		DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, typeof(UIElement)).AddValueChanged(Host.Steps, (object? _, EventArgs __) =>
		{
			if (Host.Steps.Visibility == Visibility.Visible)
			{
				CloseCart();
			}
		});
		SelectionChanged += (NewPcTask _) =>
		{
			if (CartOpen)
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					PaintCart();
				}));
			}
		};
		return _cartLayer;
	}

	private void FitCart()
	{
		_cartDrawer.Width = Math.Max(300.0, Math.Min(500.0, _cartLayer.ActualWidth - 48.0));
	}

	internal void OpenCart()
	{
		if (Host.Step == WizardStep.Pick)
		{
			_fly.IsOpen = false;
			_cartDetail = null;
			_cartLayer.Visibility = Visibility.Visible;
			FitCart();
			PaintCart(force: true);
			Dispatcher.BeginInvoke((Action)(() =>
			{
				_cartBody.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
			}), DispatcherPriority.Input);
		}
	}

	internal void CloseCart()
	{
		if (CartOpen)
		{
			_cartLayer.Visibility = Visibility.Collapsed;
			_cartDetail = null;
			if (Host.Bar.CountText.Parent is FrameworkElement { IsVisible: not false } frameworkElement)
			{
				frameworkElement.Focus();
			}
		}
	}

	private void PaintCart(bool force = false)
	{
		if (!CartOpen)
		{
			return;
		}
		List<NewPcCartLine> list = NewPcCart.Lines(Tasks);
		if (_cartDetail != null && !list.Any((NewPcCartLine l) => l.Task == _cartDetail))
		{
			_cartDetail = null;
		}
		string text = $"{Busy}|{_cartDetail?.Id}|" + string.Join(",", list.Select((NewPcCartLine l) => l.Id + ":" + l.Task.State.ToString() + ":" + l.Task.WantOn + ":" + NewPcCart.TargetText(l.Task).En));
		if (!force && text == _cartSig)
		{
			return;
		}
		_cartSig = text;
		DockPanel obj = _cartBody.Content as DockPanel;
		double keep = ((obj == null) ? ((double?)null) : obj.Children.OfType<ScrollViewer>().FirstOrDefault()?.VerticalOffset).GetValueOrDefault();
		_cartBody.Content = ((_cartDetail != null) ? CartDetailView(_cartDetail) : CartListView(list));
		if (_cartDetail != null || !(keep > 0.0))
		{
			return;
		}
		DockPanel obj2 = _cartBody.Content as DockPanel;
		ScrollViewer sv = ((obj2 != null) ? obj2.Children.OfType<ScrollViewer>().FirstOrDefault() : null);
		if (sv != null)
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				sv.ScrollToVerticalOffset(keep);
			}), DispatcherPriority.Loaded);
		}
	}

	private FrameworkElement CartListView(List<NewPcCartLine> lines)
	{
		int count = lines.Count;
		DockPanel dockPanel = new DockPanel();
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(20.0, 16.0, 14.0, 8.0)
		};
		System.Windows.Controls.Button button = SoftBtn("✕", L("Đóng", "Close"));
		button.Click += (object _, RoutedEventArgs __) =>
		{
			CloseCart();
		};
		DockPanel.SetDock(button, Dock.Right);
		dockPanel2.Children.Add(button);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = L("Đã chọn", "Selected"),
			FontSize = 19.0,
			FontWeight = FontWeights.Bold,
			VerticalAlignment = VerticalAlignment.Center
		});
		Border border = new Border
		{
			Child = new System.Windows.Controls.TextBlock
			{
				Text = L($"{count} mục", (count == 1) ? "1 item" : $"{count} items"),
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = Brushes.White
			},
			CornerRadius = new CornerRadius(11.0),
			Padding = new Thickness(9.0, 2.0, 9.0, 3.0),
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		border.SetResourceReference(Border.BackgroundProperty, "HubAccentBrush");
		stackPanel.Children.Add(border);
		dockPanel2.Children.Add(stackPanel);
		DockPanel.SetDock(dockPanel2, Dock.Top);
		dockPanel.Children.Add(dockPanel2);
		DockPanel dockPanel3 = new DockPanel
		{
			Margin = new Thickness(20.0, 10.0, 20.0, 14.0)
		};
		System.Windows.Controls.Button button2 = new System.Windows.Controls.Button
		{
			Content = (Host.IsRunning ? L("Xem tiến độ", "View progress") : L("Tiếp tục", "Continue")),
			MinWidth = 150.0,
			MinHeight = 38.0,
			IsEnabled = (count > 0 || Host.IsRunning)
		};
		button2.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		AutomationProperties.SetName(button2, L("Tiếp tục sang bước Xem lại", "Continue to the Review step"));
		button2.Click += (object _, RoutedEventArgs __) =>
		{
			CloseCart();
			Host.GoTo((!Host.IsRunning) ? WizardStep.Review : WizardStep.Run);
		};
		DockPanel.SetDock(button2, Dock.Right);
		dockPanel3.Children.Add(button2);
		System.Windows.Controls.Button button3 = new System.Windows.Controls.Button
		{
			Content = L("Bỏ tất cả", "Remove all"),
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
			IsEnabled = (count > 0 && !Busy),
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Center
		};
		button3.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		button3.Click += (object _, RoutedEventArgs __) =>
		{
			CartRemoveAll();
		};
		dockPanel3.Children.Add(button3);
		Border border2 = new Border
		{
			Child = dockPanel3,
			BorderThickness = new Thickness(0.0, 1.0, 0.0, 0.0)
		};
		border2.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		DockPanel.SetDock(border2, Dock.Bottom);
		dockPanel.Children.Add(border2);
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(20.0, 0.0, 14.0, 12.0)
		};
		AutomationProperties.SetName(stackPanel2, L($"Mục đã chọn, {count} mục", (count == 1) ? "Selected items, 1 item" : $"Selected items, {count} items"));
		if (count == 0)
		{
			stackPanel2.Children.Add(Note(L("Chưa chọn mục nào. Bấm vào thẻ ở các tab để thêm vào kế hoạch.", "Nothing selected yet. Click a card in the tabs to add it to the plan."), 13.0));
		}
		foreach (var item5 in NewPcCart.Groups(lines))
		{
			NewPcCartGroup item = item5.Group;
			List<NewPcCartLine> item2 = item5.Lines;
			(string Vi, string En) tuple = NewPcCart.GroupName(item);
			string item3 = tuple.Vi;
			string item4 = tuple.En;
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = L($"{item3} · {item2.Count}", $"{item4} · {item2.Count}"),
				FontSize = 13.0,
				FontWeight = FontWeights.SemiBold,
				Margin = new Thickness(0.0, 12.0, 0.0, 4.0)
			};
			textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubSubTextBrush");
			AutomationProperties.SetHeadingLevel(textBlock, AutomationHeadingLevel.Level2);
			stackPanel2.Children.Add(textBlock);
			foreach (NewPcCartLine item6 in item2)
			{
				stackPanel2.Children.Add(CartRow(item6.Task));
			}
		}
		dockPanel.Children.Add(new ScrollViewer
		{
			Content = stackPanel2,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		});
		return dockPanel;
	}

	private FrameworkElement CartRow(NewPcTask t)
	{
		string text = L(t.Vi, t.En);
		DockPanel dockPanel = new DockPanel
		{
			Background = Brushes.Transparent,
			Cursor = Cursors.Hand
		};
		if (!Busy)
		{
			string tip = L("Bỏ " + text + " khỏi kế hoạch", "Remove " + text + " from the plan");
			System.Windows.Controls.Button button = SoftBtn("✕", tip);
			button.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
			button.Click += (object _, RoutedEventArgs e) =>
			{
				e.Handled = true;
				CartRemove(t);
			};
			DockPanel.SetDock(button, Dock.Right);
			dockPanel.Children.Add(button);
		}
		Border border = IconSquare(PickCard.Logo(t.Id, text, TaskIcon(t), 36.0));
		border.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
		border.VerticalAlignment = VerticalAlignment.Center;
		DockPanel.SetDock(border, Dock.Left);
		dockPanel.Children.Add(border);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		DockPanel dockPanel2 = new DockPanel();
		FrameworkElement element = StatusPill(t);
		DockPanel.SetDock(element, Dock.Right);
		dockPanel2.Children.Add(element);
		dockPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = text,
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold,
			TextTrimming = TextTrimming.CharacterEllipsis,
			VerticalAlignment = VerticalAlignment.Center
		});
		stackPanel.Children.Add(dockPanel2);
		string text2 = CartSub(t);
		if (text2.Length > 0)
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = text2,
				FontSize = 12.5,
				TextTrimming = TextTrimming.CharacterEllipsis,
				ToolTip = text2
			};
			textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubSubTextBrush");
			stackPanel.Children.Add(textBlock);
		}
		dockPanel.Children.Add(stackPanel);
		dockPanel.MouseLeftButtonUp += (object _, MouseButtonEventArgs __) =>
		{
			_cartDetail = t;
			PaintCart(force: true);
		};
		Border b = new Border
		{
			Child = dockPanel,
			Padding = new Thickness(4.0, 8.0, 0.0, 8.0),
			BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0),
			Focusable = true
		};
		b.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		b.KeyDown += (object _, KeyEventArgs e) =>
		{
			Key key = e.Key;
			bool flag = ((key == Key.Return || key == Key.Space) ? true : false);
			if (flag && e.OriginalSource == b)
			{
				e.Handled = true;
				_cartDetail = t;
				PaintCart(force: true);
			}
		};
		AutomationProperties.SetName(b, (text2.Length > 0) ? (text + ", " + text2) : text);
		AutomationProperties.SetHelpText(b, L("Bấm để xem chi tiết", "Click to view details"));
		return b;
	}

	private string CartSub(NewPcTask t)
	{
		List<string> list = new List<string>();
		(string, string) tuple = NewPcCart.TargetText(t);
		if (tuple.Item1.Length > 0)
		{
			list.Add(L(tuple.Item1, tuple.Item2));
		}
		InstallHubWindow.NewPcAppDetail newPcAppDetail = AppDetail(t);
		if ((object)newPcAppDetail != null)
		{
			if (newPcAppDetail.Approved.Length > 0)
			{
				list.Add(newPcAppDetail.Approved);
			}
			if (newPcAppDetail.SourceVi.Length > 0)
			{
				list.Add(L(newPcAppDetail.SourceVi, newPcAppDetail.SourceEn));
			}
		}
		else if (!t.SystemTask && t.Approved.Length > 0)
		{
			list.Add(t.Approved);
		}
		if (list.Count == 0)
		{
			string text = L(t.SubVi, t.SubEn);
			if (text.Length > 0)
			{
				list.Add(text);
			}
		}
		return string.Join(" · ", list);
	}

	private FrameworkElement StatusPill(NewPcTask t)
	{
		(string Vi, string En) tuple = NewPcCart.Status(t);
		string item = tuple.Vi;
		string item2 = tuple.En;
		string text = NewPcCart.Tone(t);
		(string, string) tuple2;
		if (text == "ok")
		{
			tuple2 = ("HubPillOkFg", "HubPillOkBg");
		}
		else
		{
			tuple2 = ((!(text == "warn")) ? ("HubPillNeutralFg", "HubPillNeutralBg") : ("WarnBrush", "WarnBgBrush"));
		}
		(string, string) tuple3 = tuple2;
		string item3 = tuple3.Item1;
		string item4 = tuple3.Item2;
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = L(item, item2),
			FontSize = 11.5,
			FontWeight = FontWeights.SemiBold
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, item3);
		Border border = new Border();
		border.Child = textBlock;
		border.CornerRadius = new CornerRadius(9.0);
		border.Padding = new Thickness(7.0, 1.0, 7.0, 2.0);
		border.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		border.VerticalAlignment = VerticalAlignment.Center;
		border.SetResourceReference(Border.BackgroundProperty, item4);
		return border;
	}

	private FrameworkElement CartDetailView(NewPcTask t)
	{
		string text = L(t.Vi, t.En);
		InstallHubWindow.NewPcAppDetail newPcAppDetail = AppDetail(t);
		DockPanel dockPanel = new DockPanel();
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(14.0, 14.0, 14.0, 6.0)
		};
		System.Windows.Controls.Button button = SoftBtn("✕", L("Đóng", "Close"));
		button.Click += (object _, RoutedEventArgs __) =>
		{
			CloseCart();
		};
		DockPanel.SetDock(button, Dock.Right);
		dockPanel2.Children.Add(button);
		System.Windows.Controls.Button button2 = new System.Windows.Controls.Button
		{
			Content = L("‹ Danh sách đã chọn", "‹ Selected items"),
			Padding = new Thickness(10.0, 4.0, 12.0, 5.0),
			HorizontalAlignment = HorizontalAlignment.Left
		};
		button2.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		button2.Click += (object _, RoutedEventArgs __) =>
		{
			_cartDetail = null;
			PaintCart(force: true);
		};
		dockPanel2.Children.Add(button2);
		DockPanel.SetDock(dockPanel2, Dock.Top);
		dockPanel.Children.Add(dockPanel2);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(20.0, 6.0, 20.0, 16.0)
		};
		DockPanel dockPanel3 = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		Border border = IconSquare(PickCard.Logo(t.Id, text, TaskIcon(t), 52.0));
		border.Margin = new Thickness(0.0, 0.0, 14.0, 0.0);
		DockPanel.SetDock(border, Dock.Left);
		dockPanel3.Children.Add(border);
		StackPanel stackPanel2 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = text,
			FontSize = 19.0,
			FontWeight = FontWeights.Bold,
			TextWrapping = TextWrapping.Wrap
		});
		(string Vi, string En) tuple = NewPcCart.GroupName(NewPcCart.GroupOf(t));
		string item = tuple.Vi;
		string item2 = tuple.En;
		string text2 = ((newPcAppDetail != null && newPcAppDetail.Publisher.Length > 0) ? L(item + " · " + newPcAppDetail.Publisher, item2 + " · " + newPcAppDetail.Publisher) : L(item, item2));
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = text2,
			FontSize = 13.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubSubTextBrush");
		stackPanel2.Children.Add(textBlock);
		dockPanel3.Children.Add(stackPanel2);
		stackPanel.Children.Add(dockPanel3);
		string text3 = newPcAppDetail?.Description ?? "";
		if (text3.Length == 0)
		{
			text3 = L(t.SubVi, t.SubEn);
		}
		if (text3.Length > 0)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = text3,
				FontSize = 13.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
			});
		}
		string text4 = L(t.ImpactVi, t.ImpactEn);
		if (text4.Length > 0 && text4 != text3)
		{
			stackPanel.Children.Add(Note(text4));
		}
		List<(string, string)> list = new List<(string, string)>();
		(string Vi, string En) tuple2 = NewPcCart.Status(t);
		string item3 = tuple2.Vi;
		string item4 = tuple2.En;
		string text5 = L(t.ReasonVi, t.ReasonEn);
		list.Add((L("Trạng thái trên máy", "Status on this PC"), (text5.Length > 0 && !t.Toggle) ? L(item3 + " (" + t.ReasonVi + ")", item4 + " (" + t.ReasonEn + ")") : L(item3, item4)));
		if (t.Toggle && text5.Length > 0)
		{
			list.Add((L("Hiện tại", "Now"), text5));
		}
		(string, string) tuple3 = NewPcCart.TargetText(t);
		if (tuple3.Item1.Length > 0)
		{
			list.Add((L("Đích cài", "Install target"), L(tuple3.Item1, tuple3.Item2)));
		}
		if (newPcAppDetail != null)
		{
			if (newPcAppDetail.Approved.Length > 0)
			{
				list.Add((L("Phiên bản được duyệt", "Approved version"), newPcAppDetail.Approved));
			}
			if (t.Installed.Length > 0)
			{
				list.Add((L("Đã cài", "Installed"), t.Installed));
			}
			if (newPcAppDetail.SourceVi.Length > 0)
			{
				list.Add((L("Nguồn cài", "Install source"), L(newPcAppDetail.SourceVi, newPcAppDetail.SourceEn)));
			}
			if (newPcAppDetail.License.Length > 0)
			{
				list.Add((L("Giấy phép", "License"), newPcAppDetail.License));
			}
			if (newPcAppDetail.Arch.Length > 0)
			{
				list.Add((L("Kiến trúc", "Architecture"), newPcAppDetail.Arch));
			}
			if (newPcAppDetail.PackageId.Length > 0)
			{
				list.Add((L("Mã gói", "Package ID"), newPcAppDetail.PackageId));
			}
		}
		else if (!t.SystemTask)
		{
			if (t.Approved.Length > 0)
			{
				list.Add((L("Phiên bản được duyệt", "Approved version"), t.Approved));
			}
			if (t.Installed.Length > 0)
			{
				list.Add((L("Đã cài", "Installed"), t.Installed));
			}
		}
		foreach (var (label, value) in list)
		{
			stackPanel.Children.Add(PropLine(label, value));
		}
		if ((object)newPcAppDetail != null && newPcAppDetail.HasSite && t.Options.TryGetValue("wingetId", out var wid))
		{
			System.Windows.Controls.Button button3 = new System.Windows.Controls.Button
			{
				Content = L("Mở trang chính thức", "Open official website"),
				Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
				HorizontalAlignment = HorizontalAlignment.Stretch,
				MinHeight = 34.0
			};
			button3.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
			button3.Click += (object _, RoutedEventArgs __) =>
			{
				try
				{
					Hub?.NewPcOpenSite(wid);
				}
				catch (Exception ex)
				{
					Diag.Silent("NewPc.cart.site", ex);
				}
			};
			stackPanel.Children.Add(button3);
		}
		if (!Busy)
		{
			System.Windows.Controls.Button button4 = new System.Windows.Controls.Button
			{
				Content = L("Bỏ khỏi kế hoạch", "Remove from plan"),
				Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
				HorizontalAlignment = HorizontalAlignment.Stretch,
				MinHeight = 34.0
			};
			button4.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
			button4.Click += (object _, RoutedEventArgs __) =>
			{
				_cartDetail = null;
				CartRemove(t);
			};
			stackPanel.Children.Add(button4);
		}
		dockPanel.Children.Add(new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		});
		return dockPanel;
	}

	private static FrameworkElement PropLine(string label, string value)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 0.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(150.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = label,
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 6.0, 8.0, 6.0)
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubSubTextBrush");
		System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
		{
			Text = value,
			FontSize = 13.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 6.0, 0.0, 6.0)
		};
		Grid.SetColumn(element, 1);
		grid.Children.Add(textBlock);
		grid.Children.Add(element);
		Border border = new Border();
		border.Child = grid;
		border.BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0);
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		return border;
	}

	private static System.Windows.Controls.Button SoftBtn(string text, string tip)
	{
		System.Windows.Controls.Button button = new System.Windows.Controls.Button();
		button.Content = text;
		button.Padding = new Thickness(9.0, 3.0, 9.0, 4.0);
		button.MinHeight = 0.0;
		button.VerticalAlignment = VerticalAlignment.Center;
		button.ToolTip = tip;
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		AutomationProperties.SetName(button, tip);
		return button;
	}

	private InstallHubWindow.NewPcAppDetail AppDetail(NewPcTask t)
	{
		if (Hub == null || !t.Options.TryGetValue("wingetId", out var value) || string.IsNullOrEmpty(value))
		{
			return null;
		}
		try
		{
			return Hub.NewPcDetail(value);
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.cart.detail", ex);
			return null;
		}
	}

	private ImageSource TaskIcon(NewPcTask t)
	{
		if (_items.TryGetValue(t.Id, out var value) && value.Icon != null)
		{
			return value.Icon;
		}
		if (t.Id.StartsWith("battery:", StringComparison.Ordinal))
		{
			return KindIcon("battery");
		}
		if (t.IconKey.StartsWith("app:", StringComparison.OrdinalIgnoreCase))
		{
			return SoftwareIcon(t) ?? InstallHubWindow.DefaultAppIcon;
		}
		if (!TaskGlyphs.TryGetValue(t.Id, out (string, Color) value2))
		{
			return KindIcon(t.IconKey);
		}
		return GlyphIcon(t.Id, value2.Item1, value2.Item2);
	}

	private void CartRemove(NewPcTask t, bool paint = true)
	{
		if (Busy || t == null || !t.Selected)
		{
			return;
		}
		PickCardItem value;
		if (t.Id.StartsWith("battery:", StringComparison.Ordinal))
		{
			PickBattery(t, on: false);
		}
		else if (t.Toggle && _items.TryGetValue(t.Id, out value))
		{
			SetToggle(value, 2);
		}
		else
		{
			if (!NewPcCart.Remove(t))
			{
				return;
			}
			Remember(t);
			SelectionChanged?.Invoke(t);
			if (NewPcBrowserExt.IsChild(t))
			{
				PaintBrowserExtList();
			}
			QueueRefresh();
		}
		if (paint)
		{
			PaintCart(force: true);
		}
	}

	private void CartRemoveAll()
	{
		List<NewPcCartLine> list = NewPcCart.Lines(Tasks);
		if (Busy || list.Count == 0)
		{
			return;
		}
		int count = list.Count;
		if (AppDialog.Show(Window.GetWindow(this), L($"Bỏ cả {count} mục đã chọn khỏi kế hoạch?", (count == 1) ? "Remove the 1 selected item from the plan?" : $"Remove all {count} selected items from the plan?"), L("Bỏ tất cả", "Remove all"), System.Windows.MessageBoxButton.YesNo, MessageBoxImage.Question) != System.Windows.MessageBoxResult.Yes)
		{
			return;
		}
		foreach (NewPcCartLine item in list)
		{
			CartRemove(item.Task, paint: false);
		}
		PaintCart(force: true);
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public NewPcSetupPanel(InstallHubWindow hub)
	{
		Hub = hub;
		SetResourceReference(Control.ForegroundProperty, "TextBrush");
		Resources.MergedDictionaries.Add(new ResourceDictionary
		{
			Source = new Uri("pack://application:,,,/Wpf.Ui;component/Resources/Fonts.xaml")
		});
		string c = Prefs?.Get("newpc.chip", "sw");
		_chip = ((c != null && ChipDefs.Any((ChipItem d) => d.Key == c)) ? c : "sw");
		_filter = Math.Clamp(Prefs?.Get("newpc.filter", 0) ?? 0, 0, Filters.Length - 1);
		HubStartTiming openTiming = OpenTiming;
		using (openTiming.Step("software"))
		{
			BuildSoftware();
		}
		using (openTiming.Step("bext"))
		{
			BuildBrowserExt();
		}
		using (openTiming.Step("components"))
		{
			BuildComponents();
		}
		using (openTiming.Step("windows"))
		{
			BuildWindows();
		}
		using (openTiming.Step("tweaks"))
		{
			BuildTweaks();
		}
		using (openTiming.Step("toggles"))
		{
			BuildToggles();
		}
		using (openTiming.Step("office"))
		{
			BuildOffice();
		}
		using (openTiming.Step("advanced"))
		{
			LoadAdvanced();
		}
		IDisposable disposable = openTiming.Step("host");
		Host = new WizardHost(this);
		Host.EnableAi("app.newpc", (PickCardItem it) => (!IsFoundCard(it)) ? new SemanticItem(it.Id, SemanticRank.Text(new string[2] { it.Title, it.Sub }.Concat(TasksOf(it).SelectMany((NewPcTask t) => new string[2] { t.Vi, t.SubVi })).ToArray()), SemanticRank.Text(TasksOf(it).SelectMany((NewPcTask t) => new string[2] { t.En, t.SubEn }).ToArray())) : null);
		Host.Steps.SetNames(L("1 Chọn", "1 Select"), L("2 Xem lại và đồng ý", "2 Review and accept"), L("3 Đang thiết lập", "3 Setting up"));
		Host.Chips.SetChips(ChipDefs, _chip);
		Host.Chips.ChipChanged += (string k) =>
		{
			PickTab(k);
		};
		Host.Chips.SideChipChanged += SideChip;
		Host.Cards.SelectionChanged += () =>
		{
			SyncFromItems();
			QueueRefresh();
		};
		Host.ReviewItemRemoved += (PickCardItem _) =>
		{
			SyncFromItems();
		};
		Host.Cards.Scroll.ScrollChanged += (object _, ScrollChangedEventArgs __) =>
		{
			Dispatcher.BeginInvoke(new Action(DecorateCards), DispatcherPriority.Background);
		};
		AttachSoftwareSearch();
		AutomationProperties.SetName(Host.Search, L("Tìm mục", "Search items"));
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Thêm phần mềm…", "Add software…"),
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		AutomationProperties.SetName(button, L("Thêm phần mềm từ danh mục đã duyệt", "Add software from the approved catalog"));
		button.Click += (object _, RoutedEventArgs __) =>
		{
			OpenPicker();
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(button);
		stackPanel.Children.Add(Muted(_statusPick));
		Host.Bar.LeftHost.Content = stackPanel;
		Muted(_statusRun);
		Host.Run.Body.Children.Add(_statusRun);
		Host.Run.Body.Children.Add(StuckBanner());
		Host.Run.Body.Children.Add(_progressHost);
		_progressHost.Margin = new Thickness(24.0, 0.0, 24.0, 12.0);
		PaintSide();
		AttachSidePlan();
		Content = new Grid
		{
			Children = 
			{
				(UIElement)BuildTabBar(),
				(UIElement)_fly,
				(UIElement)CartLayer()
			}
		};
		disposable.Dispose();
		Loaded += (object _, RoutedEventArgs __) =>
		{
			QueueRefresh();
			if (!_loadedLogged)
			{
				_loadedLogged = true;
				_loadedAt = OpenTiming.Elapsed;
			}
		};
		SelectionChanged += (NewPcTask _) =>
		{
			QueueAutoSave();
		};
		SelectionChanged += (NewPcTask _) =>
		{
			if (_summaryShown && !Busy && !_quiet)
			{
				Say("", "");
			}
		};
		using (openTiming.Step("runner"))
		{
			AttachRunner();
		}
		using (openTiming.Step("bextDefaults"))
		{
			ApplyBrowserExtDefaults();
		}
		using (openTiming.Step("profile"))
		{
			AttachProfile();
		}
		QueueRefresh();
		Diag.Log("NewPc.open", "Info", "timing " + openTiming.Summary());
	}

	internal void SetPlanHidden(bool hidden)
	{
	}

	internal void HostClosing()
	{
		Closing?.Invoke(this, EventArgs.Empty);
	}

	internal void HostClosed()
	{
		if (Alive)
		{
			Alive = false;
			Closed?.Invoke(this, EventArgs.Empty);
		}
	}

	internal void SetBusy(bool busy)
	{
		Busy = busy;
		PlanSession(busy);
		foreach (System.Windows.Controls.Button toolsButton in _toolsButtons)
		{
			toolsButton.IsEnabled = !busy;
		}
		if (busy)
		{
			_fly.IsOpen = false;
		}
		QueueRefresh();
	}

	internal static string MachineLine()
	{
		string text = Environment.OSVersion.Version.ToString();
		string value = "";
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion");
			string text2 = (registryKey?.GetValue("ProductName") as string) ?? "Windows";
			if (Environment.OSVersion.Version.Build >= 22000)
			{
				text2 = text2.Replace("Windows 10", "Windows 11");
			}
			value = $"{text2} {(registryKey?.GetValue("DisplayVersion") as string) ?? ""} (build {Environment.OSVersion.Version.Build}.{registryKey?.GetValue("UBR") ?? ((object)0)})".Replace("  ", " ");
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.osver", ex);
			value = "Windows " + text;
		}
		bool flag = false;
		try
		{
			flag = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
		}
		catch (Exception ex2)
		{
			Diag.Silent("NewPc.admin", ex2);
		}
		bool isNetworkAvailable = NetworkInterface.GetIsNetworkAvailable();
		return L($"Máy báo: {value} · {(flag ? "Quyền quản trị" : "Chưa có quyền quản trị (Windows sẽ hỏi UAC)")} · {(isNetworkAvailable ? "Có mạng" : "Không có mạng (dùng danh mục đã lưu)")}", $"PC reports: {value} · {(flag ? "Administrator" : "Not elevated (Windows will ask for UAC)")} · {(isNetworkAvailable ? "Online" : "Offline (using the saved catalog)")}");
	}

	Task<IReadOnlyList<PickCardItem>> IWizardFlow.LoadAsync(CancellationToken ct)
	{
		return Task.FromResult((IReadOnlyList<PickCardItem>)BuildItems());
	}

	bool IWizardFlow.Matches(PickCardItem it, string chipKey, string search)
	{
		if (ChipOf(it) != _chip)
		{
			return false;
		}
		Func<NewPcTask, bool> item = Filters[_filter].Pass;
		if ((!it.Selected || _filter != 1) && !TasksOf(it).Any(item))
		{
			return false;
		}
		string text = (search ?? "").Trim();
		if (IsFoundCard(it))
		{
			if (text.Length > 0)
			{
				return FoundRank(it, text) >= 0;
			}
			return false;
		}
		if (text.Length != 0 && !CardText(it, text))
		{
			return FoundRank(it, text) >= 0;
		}
		return true;
	}

	private bool CardText(PickCardItem it, string search)
	{
		string text = ToolsSearchCore.Normalize(search ?? "");
		if (text.Length != 0)
		{
			return ToolsSearchCore.ContainsNormalized(it.Title + " " + it.Sub + " " + string.Join(" ", from t in TasksOf(it)
				select $"{t.Vi} {t.En} {t.SubVi} {t.SubEn} {t.Id}"), text);
		}
		return true;
	}

	string IWizardFlow.PrimaryText(int n)
	{
		if (n == 0)
		{
			return L("Chọn mục cần thiết lập", "Pick what to set up");
		}
		int allDoneCards = Enumerable.Count(_items.Values, (PickCardItem it) => it.Selected && NewPcRunLogic.AllDone(from t in TasksOf(it)
			where t.Selected
			select t));
		(string, string) tuple = NewPcWording.StartText(NewPcRunLogic.StartCount(n, allDoneCards), NewPcWording.KindOf(Tasks.Where((NewPcTask t) => t.Selected && !t.IsGroup)));
		return L(tuple.Item1, tuple.Item2);
	}

	void IWizardFlow.BuildReview(ReviewPage page, IReadOnlyList<PickCardItem> picked)
	{
		BuildReviewPage(page);
	}

	Task IWizardFlow.RunAsync(IReadOnlyList<PickCardItem> picked, IProgress<WizardItemState> progress, CancellationToken ct)
	{
		return RunWizardAsync(picked, progress, ct);
	}

	private static string ChipOf(PickCardItem it)
	{
		if (!(it.Id == "battery"))
		{
			return ChipOf((it.Tag as NewPcTask)?.Tab ?? NewPcTab.Tweaks);
		}
		return "win";
	}

	private static string ChipOf(NewPcTab tab)
	{
		return tab switch
		{
			NewPcTab.Software => "sw", 
			NewPcTab.BrowserExt => "bext", 
			NewPcTab.Components => "comp", 
			NewPcTab.Windows => "win", 
			NewPcTab.Office => "office", 
			_ => "tweak", 
		};
	}

	private IEnumerable<NewPcTask> TasksOf(PickCardItem it)
	{
		if (!(it.Id == "battery"))
		{
			object tag = it.Tag;
			NewPcTask g = tag as NewPcTask;
			if (g == null || !g.IsGroup)
			{
				return (!(it.Tag is NewPcTask newPcTask)) ? Array.Empty<NewPcTask>() : new NewPcTask[1] { newPcTask };
			}
			return Tasks.Where((NewPcTask k) => k.ParentId == g.Id);
		}
		return _batModes;
	}

	private string CardIdOf(NewPcTask t)
	{
		if (!t.Id.StartsWith("battery:", StringComparison.Ordinal))
		{
			if (t.ParentId.Length <= 0)
			{
				return t.Id;
			}
			return t.ParentId;
		}
		return "battery";
	}

	private PickCardItem Item(string id)
	{
		if (!_items.TryGetValue(id, out var value))
		{
			Dictionary<string, PickCardItem> items = _items;
			PickCardItem pickCardItem = new PickCardItem
			{
				Id = id
			};
			PickCardItem result = pickCardItem;
			items[id] = pickCardItem;
			return result;
		}
		return value;
	}

	private List<PickCardItem> BuildItems()
	{
		List<PickCardItem> list = new List<PickCardItem>();
		bool flag = false;
		foreach (NewPcTask item in Tasks.Where((NewPcTask t) => t.ParentId.Length == 0))
		{
			if (item.Id.StartsWith("battery:", StringComparison.Ordinal))
			{
				if (!flag && _batModes.Count > 0)
				{
					flag = true;
					list.Add(FillBattery());
				}
			}
			else
			{
				list.Add(Fill(Item(item.Id), item));
			}
		}
		list.AddRange(FoundItems().ToList());
		foreach (PickCardItem item2 in list)
		{
			FoundBadge(item2);
		}
		return OrderByGroup(list);
	}

	private PickCardItem Fill(PickCardItem it, NewPcTask t)
	{
		it.Tag = t;
		it.Title = L(t.Vi, t.En);
		if (t.IsGroup)
		{
			List<NewPcTask> list = Tasks.Where((NewPcTask c) => c.ParentId == t.Id).ToList();
			NewPcState? newPcState = NewPcPlan.GroupState(list);
			if (newPcState.HasValue)
			{
				NewPcState valueOrDefault = newPcState.GetValueOrDefault();
				if (valueOrDefault != t.State)
				{
					t.Set(valueOrDefault);
				}
			}
			int value = Enumerable.Count(list, (NewPcTask c) => c.Selected && c.Plannable);
			int num = Enumerable.Count(list, (NewPcTask c) => c.Plannable);
			it.Selected = NewPcPlan.GroupCheck(list) != false;
			it.Enabled = !Busy && (num > 0 || it.Selected);
			it.Sub = ((num > 0) ? L($"{StatusLine(t)} · {value}/{num} gói", $"{StatusLine(t)} · {value}/{num} packages") : StatusLine(t));
		}
		else
		{
			it.Selected = t.Selected;
			it.Enabled = !Busy && (t.Plannable || t.Selected || (t.Toggle && ToggleUsable(t)));
			string text;
			if (!(t.Id == "wu:block") || t.WantOn)
			{
				text = "";
			}
			else
			{
				text = (NewPcSystemLogic.AllowStore(t) ? L("Giữ Microsoft Store", "Keep Microsoft Store") : L("Chặn cả Microsoft Store", "Block Microsoft Store too"));
			}
			string text2 = (t.Toggle ? ToggleSubLine(t) : StatusLine(t));
			it.Sub = ((text.Length > 0 && text2.Length > 0) ? (text + " · " + text2) : (text + text2));
			if (t.Toggle)
			{
				(it.Badge, it.BadgeTone) = ToggleBadge(t);
			}
			else
			{
				it.Badge = "";
				it.BadgeTone = "";
			}
		}
		it.Pick = NewPcDefaults.Recommended(t);
		ref ImageSource icon = ref it.Icon;
		ImageSource imageSource;
		if (t.IconKey.StartsWith("app:", StringComparison.OrdinalIgnoreCase))
		{
			imageSource = SoftwareIcon(t) ?? InstallHubWindow.DefaultAppIcon;
		}
		else
		{
			imageSource = (TaskGlyphs.TryGetValue(t.Id, out (string, Color) value2) ? GlyphIcon(t.Id, value2.Item1, value2.Item2) : KindIcon(t.IconKey));
		}
		icon = imageSource;
		return it;
	}

	private PickCardItem FillBattery()
	{
		PickCardItem pickCardItem = Item("battery");
		NewPcTask newPcTask = (NewPcTask)(pickCardItem.Tag = BatteryCurrent());
		pickCardItem.Title = L("Chế độ pin", "Battery mode");
		pickCardItem.Icon = KindIcon("battery");
		pickCardItem.Selected = _batModes.Any((NewPcTask m) => m.Selected);
		pickCardItem.Enabled = !Busy && (pickCardItem.Selected || NewPcSystemLogic.BatteryCardUsable(_batModes));
		string text = StatusLine(newPcTask);
		pickCardItem.Sub = ((text.Length > 0) ? (L(newPcTask.Vi, newPcTask.En) + " · " + text) : L(newPcTask.Vi, newPcTask.En));
		pickCardItem.Pick = NewPcDefaults.Recommended(_batModes.FirstOrDefault());
		return pickCardItem;
	}

	private static ImageSource KindIcon(string kind)
	{
		if (_kindIcons.TryGetValue(kind, out var value))
		{
			return value;
		}
		var (glyph, color) = kind switch
		{
			"netfx" => ("\ue943", Color.FromRgb(81, 43, 212)), 
			"vcredist" => ("\ue74c", Color.FromRgb(0, 120, 212)), 
			"bitlocker" => ("\ue72e", Color.FromRgb(16, 110, 190)), 
			"wu" => ("\ue895", Color.FromRgb(0, 122, 110)), 
			"battery" => ("\ue83f", Color.FromRgb(16, 124, 16)), 
			"tweak" => ("\ue713", Color.FromRgb(92, 92, 112)), 
			"power" => ("\ue7e8", Color.FromRgb(0, 99, 177)), 
			"office" => ("\ue8a5", Color.FromRgb(216, 59, 1)), 
			"driver" => ("\ue964", Color.FromRgb(72, 78, 138)), 
			"browserext" => ("\ue774", Color.FromRgb(234, 88, 12)), 
			_ => ("\ue7f8", Color.FromRgb(92, 92, 112)), 
		};
		return GlyphIcon(kind, glyph, color);
	}

	private static ImageSource GlyphIcon(string key, string glyph, Color color)
	{
		if (_kindIcons.TryGetValue(key, out var value))
		{
			return value;
		}
		FormattedText formattedText = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe MDL2 Assets"), 26.0, Brushes.White, 1.0);
		DrawingImage drawingImage = new DrawingImage(new DrawingGroup
		{
			Children = 
			{
				(Drawing)new GeometryDrawing(new SolidColorBrush(color), null, new RectangleGeometry(new Rect(0.0, 0.0, 52.0, 52.0), 12.0, 12.0)),
				(Drawing)new GeometryDrawing(Brushes.White, null, formattedText.BuildGeometry(new Point((52.0 - formattedText.Width) / 2.0, (52.0 - formattedText.Height) / 2.0)))
			}
		});
		drawingImage.Freeze();
		return _kindIcons[key] = drawingImage;
	}

	private static string StatusLine(NewPcTask t)
	{
		string text = StatusName(t);
		string text2 = L(t.ReasonVi, t.ReasonEn);
		if (text.Length > 0)
		{
			return text;
		}
		if (text2.Length > 0)
		{
			return char.ToUpper(text2[0]) + text2.Substring(1);
		}
		return L(t.SubVi, t.SubEn);
	}

	private void SyncFromItems()
	{
		foreach (PickCardItem value in _items.Values)
		{
			if (value.Id == "battery")
			{
				if (!Busy && _hasBattery && _batModes.Any((NewPcTask m) => m.State == NewPcState.Failed))
				{
					foreach (NewPcTask item in _batModes.Where((NewPcTask m) => m.State == NewPcState.Failed))
					{
						item.Set(NewPcState.Pending, "Đang kiểm tra…", "Checking…");
					}
					RereadBattery();
				}
				if (value.Selected != _batModes.Any((NewPcTask m) => m.Selected))
				{
					PickBattery(BatteryCurrent(), value.Selected);
				}
				continue;
			}
			object tag = value.Tag;
			NewPcTask t = tag as NewPcTask;
			if (t == null)
			{
				continue;
			}
			if (IsFoundCard(value))
			{
				if (value.Selected)
				{
					PickFound(value);
				}
				continue;
			}
			if (value.Selected && !t.Selected && t.Toggle)
			{
				PrepareToggle(t);
			}
			if (t.IsGroup)
			{
				List<NewPcTask> list = Tasks.Where((NewPcTask c) => c.ParentId == t.Id).ToList();
				if (value.Selected == (NewPcPlan.GroupCheck(list) != false))
				{
					continue;
				}
				if (t.Id == "bext")
				{
					NewPcBrowserExt.SetGroup(list, value.Selected);
				}
				else
				{
					NewPcPlan.SetGroup(list, value.Selected);
				}
				foreach (NewPcTask item2 in list)
				{
					Remember(item2);
				}
				SelectionChanged?.Invoke(t);
			}
			else if (t.Selected != value.Selected)
			{
				t.Selected = value.Selected;
				t.Touched = true;
				Remember(t);
				SelectionChanged?.Invoke(t);
			}
		}
	}

	private void ApplyRemembered()
	{
		List<string> saved = null;
		try
		{
			UserPrefs prefs = Prefs;
			if (prefs != null && prefs.Has("newpc.selected"))
			{
				saved = Prefs.Get<List<string>>("newpc.selected");
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.prefs", ex);
		}
		try
		{
			UserPrefs prefs2 = Prefs;
			int stored = ((prefs2 != null && prefs2.Has("newpc.defaults_v")) ? Prefs.Get("newpc.defaults_v", 0) : 0);
			if (Prefs != null && NewPcDefaults.ResetRemembered(stored))
			{
				saved = null;
				Prefs.Reset("newpc.selected");
				Prefs.Set("newpc.defaults_v", 6);
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("NewPc.prefs.defaults", ex2);
		}
		saved = NewPcOffice.MigrateSelected(saved);
		if (saved != null && saved.Any((string id) => NewPcSystemLogic.MergedId(id) != id))
		{
			foreach (NewPcTask item in Tasks.Where((NewPcTask t) => t.Toggle))
			{
				string text = NewPcSystemLogic.MergedWant(item.Id, saved, (string id) => Prefs?.Get<Dictionary<string, string>>(OptKey(id)));
				if (text != null)
				{
					if (item.Id == "bitlocker:os" && saved.Contains("bitlocker:os", StringComparer.OrdinalIgnoreCase))
					{
						text = "off";
					}
					item.Options["want"] = text;
					if (NewPcSystemLogic.FeatureOff(item.Id))
					{
						item.Options["sem"] = "x";
					}
					SaveOptions(item);
				}
			}
			saved = saved.Select(NewPcSystemLogic.MergedId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			Prefs?.Set("newpc.selected", saved);
		}
		NewPcPlan.ApplyRemembered(Tasks, saved);
		if (saved == null)
		{
			foreach (NewPcTask item2 in Tasks.Where((NewPcTask t) => t.Toggle && NewPcDefaults.SystemWants.ContainsKey(t.Id)))
			{
				SaveOptions(item2);
				ToggleRecalc(item2);
				if (_items.TryGetValue(item2.Id, out var value))
				{
					value.Selected = item2.Selected;
				}
			}
		}
		if (_remember == null)
		{
			_remember = ((saved != null) ? new HashSet<string>(saved, StringComparer.OrdinalIgnoreCase) : new HashSet<string>(from t in Tasks
				where !t.IsGroup && t.Selected
				select t.Id, StringComparer.OrdinalIgnoreCase));
		}
		NewPcTask newPcTask = _batModes.FirstOrDefault((NewPcTask m) => m.Selected);
		if (newPcTask != null)
		{
			_batPick = newPcTask;
		}
		BatteryDropRestore();
	}

	private void Remember(NewPcTask t)
	{
		if (t.IsGroup || _quiet)
		{
			return;
		}
		if (_remember == null)
		{
			_remember = new HashSet<string>(from x in Tasks
				where !x.IsGroup && x.Selected
				select x.Id, StringComparer.OrdinalIgnoreCase);
		}
		if (t.Selected)
		{
			_remember.Add(t.Id);
		}
		else
		{
			_remember.Remove(t.Id);
		}
		Prefs?.Set("newpc.selected", _remember.OrderBy((string x) => x, StringComparer.Ordinal).ToList());
		QueueAutoSave();
	}

	private static string OptKey(string taskId)
	{
		return PrefCatalog.Dyn("newpc.opt", taskId);
	}

	private void LoadOptions(NewPcTask t)
	{
		try
		{
			Dictionary<string, string> dictionary = Prefs?.Get<Dictionary<string, string>>(OptKey(t.Id));
			if (dictionary != null)
			{
				foreach (KeyValuePair<string, string> item in dictionary.Where((KeyValuePair<string, string> kv) => NewPcSystemLogic.PersistOption(kv.Key)))
				{
					t.Options[item.Key] = item.Value;
				}
			}
			NewPcSystemLogic.MigrateWant(t.Id, t.Options);
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.prefs.opt", ex);
		}
	}

	private void SaveOptions(NewPcTask t)
	{
		Prefs?.Set(OptKey(t.Id), t.Options.Where((KeyValuePair<string, string> kv) => NewPcSystemLogic.PersistOption(kv.Key)).ToDictionary((KeyValuePair<string, string> kv) => kv.Key, (KeyValuePair<string, string> kv) => kv.Value));
		QueueAutoSave();
	}

	internal void PaintAll()
	{
		QueueRefresh();
	}

	internal void Paint(NewPcTask t)
	{
		if (!Dispatcher.CheckAccess())
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				Paint(t);
			}));
			return;
		}
		if (Busy)
		{
			QueuePlan();
			ReportTask(t);
		}
		QueueRefresh();
	}

	private void QueueRefresh()
	{
		if (!_refreshQueued)
		{
			_refreshQueued = true;
			Dispatcher.BeginInvoke(new Action(DoRefresh), DispatcherPriority.Background);
		}
	}

	private void DoRefresh()
	{
		_refreshQueued = false;
		if (Host == null)
		{
			return;
		}
		double offset = Host.Cards.Scroll.VerticalOffset;
		string focusName = ((Keyboard.FocusedElement is System.Windows.Controls.Button button && Host.Cards.Panel.IsAncestorOf(button)) ? AutomationProperties.GetName(button) : null);
		HubStartTiming hubStartTiming = (LastRefreshTiming = new HubStartTiming());
		FitCellForTab();
		List<PickCardItem> items;
		using (hubStartTiming.Step("items"))
		{
			items = BuildItems();
		}
		using (hubStartTiming.Step("patch"))
		{
			if (TryPatchCards(items, focusName))
			{
				using (hubStartTiming.Step("side"))
				{
					PaintSidePlan();
				}
				if (CartOpen)
				{
					PaintCart();
				}
				return;
			}
		}
		LastFullRefreshTiming = hubStartTiming;
		using (hubStartTiming.Step("setItems"))
		{
			Host.SetItems(items);
		}
		using (hubStartTiming.Step("tabs"))
		{
			Host.Chips.SetChips(ChipDefs, _chip);
			PaintTabs();
		}
		if (ToggleTab)
		{
			using (hubStartTiming.Step("decorate"))
			{
				DecorateCards((offset <= 0.0) ? 60 : int.MaxValue);
			}
			if (focusName != null)
			{
				Host.Cards.Panel.Children.OfType<PickCard>().SelectMany((PickCard c) => LogicalDescendants(c)).OfType<System.Windows.Controls.Button>()
					.FirstOrDefault((System.Windows.Controls.Button b) => AutomationProperties.GetName(b) == focusName && b.IsEnabled)?.Focus();
			}
			using (hubStartTiming.Step("layout"))
			{
				Host.Cards.Scroll.UpdateLayout();
			}
			Host.Cards.Scroll.ScrollToVerticalOffset(Math.Min(offset, Host.Cards.Scroll.ScrollableHeight));
		}
		Dispatcher.BeginInvoke((Action)(() =>
		{
			Host.Cards.Scroll.ScrollToVerticalOffset(offset);
			DecorateCards((offset <= 0.0) ? 60 : int.MaxValue);
		}), DispatcherPriority.Loaded);
		using (hubStartTiming.Step("side"))
		{
			PaintSidePlan();
		}
		if (CartOpen)
		{
			PaintCart();
		}
		if (!_firstRefreshLogged || hubStartTiming.Elapsed >= 150)
		{
			_firstRefreshLogged = true;
			Diag.Log("NewPc.loaded", "Info", $"timing loaded@{_loadedAt}; refresh@{OpenTiming.Elapsed}: {hubStartTiming.Summary()}");
		}
	}

	private string CardSig(PickCardItem it)
	{
		string text = $"{it.Title}|{it.Sub}|{it.Enabled}|{it.Badge}|{it.BadgeTone}|{it.Pick}|{RuntimeHelpers.GetHashCode(it.Icon)}|{Busy}|{HasFlyout(it)}";
		if (!ToggleTab || !IsToggleCard(it))
		{
			return text;
		}
		if (it.Id == "battery")
		{
			return text + $"|{it.Selected}|" + string.Join(",", _batModes.Select((NewPcTask m) => $"{m.Id}:{m.Selected}:{m.WantOn}:{m.State}:{m.Plannable}")) + "|" + ToggleLines(it, BatteryCurrent()).ToString();
		}
		NewPcTask newPcTask = it.Tag as NewPcTask;
		(string, string, bool) tuple = ToggleLines(it, newPcTask);
		return text + $"|{it.Selected}|{newPcTask?.Selected}|{newPcTask?.WantOn}|{newPcTask?.State}|{ToggleNow(newPcTask)}|{FastStartupOnLocked(newPcTask)}|{tuple.Item1}|{tuple.Item2}|{tuple.Item3}";
	}

	private bool TryPatchCards(List<PickCardItem> items, string focusName)
	{
		bool flag = Host.Step != WizardStep.Pick || (Host.Search.Text ?? "").Trim().Length > 0;
		if (!flag)
		{
			string chip = _chip;
			bool flag2 = ((chip == "office" || chip == "bext") ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return false;
		}
		IReadOnlyList<PickCardItem> items2 = Host.Items;
		if (items2.Count == 0 || items2.Count != items.Count)
		{
			return false;
		}
		for (int i = 0; i < items.Count; i++)
		{
			if (items2[i] != items[i])
			{
				return false;
			}
		}
		IReadOnlyList<PickCardItem> shown = Host.Cards.Shown;
		List<PickCardItem> list = items.Where((PickCardItem item) => ((IWizardFlow)this).Matches(item, _chip, "")).ToList();
		if (list.Count != shown.Count)
		{
			return false;
		}
		for (int num = 0; num < list.Count; num++)
		{
			if (list[num] != shown[num])
			{
				return false;
			}
		}
		List<PickCard> list2 = Host.Cards.Panel.Children.OfType<PickCard>().ToList();
		List<(PickCard, PickCardItem)> list3 = new List<(PickCard, PickCardItem)>();
		foreach (PickCard item in list2)
		{
			if (!(item.Tag is PickCardItem pickCardItem) || !_cardSig.TryGetValue(item, out var value))
			{
				flag = false;
			}
			else
			{
				if (value == CardSig(pickCardItem))
				{
					continue;
				}
				if (ToggleTab && IsToggleCard(pickCardItem))
				{
					list3.Add((item, pickCardItem));
					continue;
				}
				flag = false;
			}
			goto IL_02ff;
		}
		double verticalOffset = Host.Cards.Scroll.VerticalOffset;
		foreach (var (card, it) in list3)
		{
			DecorateCard(card, it);
		}
		Host.SyncPicked();
		PaintTabs();
		if (list3.Count > 0)
		{
			if (focusName != null)
			{
				list3.SelectMany(((PickCard Card, PickCardItem It) r) => LogicalDescendants(r.Card)).OfType<System.Windows.Controls.Button>().FirstOrDefault((System.Windows.Controls.Button b) => AutomationProperties.GetName(b) == focusName && b.IsEnabled)?.Focus();
			}
			Host.Cards.Scroll.UpdateLayout();
			Host.Cards.Scroll.ScrollToVerticalOffset(Math.Min(verticalOffset, Host.Cards.Scroll.ScrollableHeight));
		}
		return true;
		IL_02ff:
		return flag;
	}

	private static IEnumerable<DependencyObject> LogicalDescendants(DependencyObject root)
	{
		foreach (DependencyObject c in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
		{
			yield return c;
			foreach (DependencyObject item in LogicalDescendants(c))
			{
				yield return item;
			}
		}
	}

	private void DecorateCards()
	{
		DecorateCards(int.MaxValue);
	}

	private void DecorateCards(int budgetMs)
	{
		PaintOfficeHost();
		PaintBextHost();
		IReadOnlyList<PickCardItem> shown = Host.Cards.Shown;
		List<PickCard> list = Host.Cards.Panel.Children.OfType<PickCard>().ToList();
		Stopwatch stopwatch = Stopwatch.StartNew();
		for (int i = 0; i < Math.Min(shown.Count, list.Count); i++)
		{
			PickCard pickCard = list[i];
			if (pickCard.Tag is PickCardItem pickCardItem && pickCardItem == shown[i])
			{
				continue;
			}
			if (stopwatch.ElapsedMilliseconds >= budgetMs)
			{
				if (_decorateQueued)
				{
					break;
				}
				_decorateQueued = true;
				Dispatcher.BeginInvoke((Action)(() =>
				{
					_decorateQueued = false;
					if (Host.Cards.Scroll.VerticalOffset <= 0.0)
					{
						DecorateCards(budgetMs);
					}
					else
					{
						DecorateCards();
					}
				}), DispatcherPriority.Background);
				break;
			}
			DecorateCard(pickCard, shown[i]);
		}
		PlaceGroupHeaders();
	}

	private void DecorateCard(PickCard card, PickCardItem it)
	{
		card.Tag = it;
		_cardSig.AddOrUpdate(card, CardSig(it));
		string text = ((!(it.Tag is NewPcTask newPcTask)) ? "" : L(newPcTask.ImpactVi, newPcTask.ImpactEn));
		PickCard pickCard = card;
		object toolTip;
		if (text.Length > 0)
		{
			toolTip = $"{it.Title}\n{it.Sub}\n\n{text}";
		}
		else
		{
			toolTip = ((it.Sub.Length > 0) ? (it.Title + "\n" + it.Sub) : it.Title);
		}
		pickCard.ToolTip = toolTip;
		if (ToggleTab && IsToggleCard(it))
		{
			card.Child = ToggleRow(it);
			card.MinHeight = 0.0;
			card.ToolTip = ((text.Length > 0) ? text : null);
		}
		else
		{
			if (!(card.Child is Grid grid))
			{
				return;
			}
			if (grid.Children.Count > 0 && grid.Children[0] is Border logo)
			{
				IconSquare(logo);
			}
			if (HasFlyout(it))
			{
				System.Windows.Controls.Button gear = new System.Windows.Controls.Button
				{
					Content = new System.Windows.Controls.TextBlock
					{
						Text = "\ue713",
						FontFamily = new FontFamily("Segoe MDL2 Assets"),
						FontSize = 14.0
					},
					Width = 30.0,
					Height = 30.0,
					MinHeight = 0.0,
					Padding = new Thickness(0.0),
					HorizontalAlignment = HorizontalAlignment.Left,
					VerticalAlignment = VerticalAlignment.Top,
					ToolTip = L("Tùy chọn", "Options")
				};
				gear.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
				AutomationProperties.SetName(gear, L("Tùy chọn: " + it.Title, "Options: " + it.Title));
				Grid.SetRowSpan(gear, 2);
				gear.Click += (object _, RoutedEventArgs __) =>
				{
					OpenFlyout(gear, it);
				};
				grid.Children.Add(gear);
			}
		}
	}

	private bool HasFlyout(PickCardItem it)
	{
		bool flag;
		switch (it.Id)
		{
		case "vc":
		case "wu:block":
		case "bitlocker:os":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		bool flag2 = flag;
		if (!flag2)
		{
			string id = it.Id;
			bool flag3 = ((id == "netfx48" || id == "netfx35") ? true : false);
			flag2 = flag3 && it.Tag is NewPcTask newPcTask && newPcTask.State == NewPcState.NeedsAction;
		}
		return flag2;
	}

	private void OpenFlyout(FrameworkElement anchor, PickCardItem it)
	{
		StackPanel body = new StackPanel();
		_toolsButtons.Clear();
		body.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = it.Title,
			FontSize = 15.0,
			FontWeight = FontWeights.Bold,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		});
		if (it.Id == "vc")
		{
			VcOptions(body);
		}
		else if (it.Id == "wu:block")
		{
			WuOptions(body, (NewPcTask)it.Tag);
		}
		else if (it.Id == "bitlocker:os")
		{
			BitLockerOptions(body, (NewPcTask)it.Tag);
		}
		else
		{
			NetFxOptions(body, (NewPcTask)it.Tag);
		}
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Đóng", "Close"),
			Padding = new Thickness(14.0, 5.0, 14.0, 5.0),
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Right
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		button.Click += (object _, RoutedEventArgs __) =>
		{
			_fly.IsOpen = false;
		};
		body.Children.Add(button);
		Border border = new Border
		{
			Child = new ScrollViewer
			{
				Content = body,
				MaxHeight = FlyoutMaxHeight(anchor),
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto
			},
			Width = 400.0,
			Padding = new Thickness(16.0, 12.0, 16.0, 12.0),
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(0.0, 4.0, 8.0, 8.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
		AutomationProperties.SetName(border, L("Tùy chọn: " + it.Title, "Options: " + it.Title));
		ShowFly(anchor, border);
		Dispatcher.BeginInvoke((Action)(() =>
		{
			body.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
		}), DispatcherPriority.Input);
	}

	private double FlyoutMaxHeight(FrameworkElement anchor)
	{
		try
		{
			Window window = Window.GetWindow(this);
			if (window != null && window.ActualHeight > 0.0)
			{
				return Math.Max(220.0, Math.Min(480.0, window.ActualHeight - anchor.TranslatePoint(new Point(0.0, anchor.ActualHeight), window).Y - 80.0));
			}
		}
		catch (InvalidOperationException)
		{
		}
		return 480.0;
	}

	private void ShowFly(FrameworkElement anchor, FrameworkElement box)
	{
		_fly.Child = box;
		_fly.PlacementTarget = anchor;
		_fly.HorizontalOffset = 0.0;
		try
		{
			if (Window.GetWindow(this)?.Content is FrameworkElement { ActualWidth: >0.0 } frameworkElement)
			{
				double x = anchor.TranslatePoint(new Point(0.0, 0.0), frameworkElement).X;
				double width = (double.IsNaN(box.Width) ? 400.0 : box.Width) + box.Margin.Left + box.Margin.Right;
				_fly.HorizontalOffset = NewPcLayout.FlyoutShift(x, width, frameworkElement.ActualWidth);
			}
		}
		catch (InvalidOperationException)
		{
		}
		_fly.IsOpen = true;
	}

	internal static System.Windows.Controls.TextBlock Note(string text, double size = 12.5)
	{
		return Muted(new System.Windows.Controls.TextBlock
		{
			Text = text,
			FontSize = size,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 2.0, 0.0, 4.0)
		});
	}

	internal System.Windows.Controls.Button ToolsButton(string tag, Action reread)
	{
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Mở trong Công cụ", "Open in Tools"),
			Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			IsEnabled = !Busy,
			Visibility = ((OpenToolsRequested == null) ? Visibility.Collapsed : Visibility.Visible)
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		button.Click += (object _, RoutedEventArgs __) =>
		{
			if (!Busy && OpenToolsRequested != null)
			{
				_fly.IsOpen = false;
				try
				{
					OpenToolsRequested(tag);
				}
				catch (Exception ex)
				{
					Diag.Silent("NewPc.openTools", ex);
				}
				reread?.Invoke();
			}
		};
		_toolsButtons.Add(button);
		return button;
	}

	private static (string Vi, string En, Func<NewPcTask, bool> Pass) F(string vi, string en, Func<NewPcTask, bool> pass)
	{
		return (Vi: vi, En: en, Pass: pass);
	}

	private void PaintSide()
	{
		(string, string, Func<NewPcTask, bool>) tuple = Filters[_filter];
		string text = L("Lọc: " + tuple.Item1 + " ▾", "Filter: " + tuple.Item2 + " ▾");
		string text2 = L("Bộ thiết lập đã lưu ▾", "Saved setups ▾");
		Host.Chips.SetSide(new ChipItem[2]
		{
			new ChipItem("filter", text, text),
			new ChipItem("profile", text2, text2)
		}, (_filter > 0) ? "filter" : null);
	}

	private void SideChip(string key)
	{
		FrameworkElement placementTarget = Host.Chips.Side.Children.OfType<FrameworkElement>().ElementAtOrDefault((!(key == "filter")) ? 1 : 0);
		ContextMenu contextMenu = new ContextMenu
		{
			PlacementTarget = placementTarget,
			Placement = PlacementMode.Bottom
		};
		if (key == "filter")
		{
			for (int i = 0; i < Filters.Length; i++)
			{
				int idx = i;
				System.Windows.Controls.MenuItem menuItem = new System.Windows.Controls.MenuItem
				{
					Header = L(Filters[i].Vi, Filters[i].En),
					IsChecked = (i == _filter)
				};
				menuItem.Click += (object _, RoutedEventArgs __) =>
				{
					_filter = idx;
					Prefs?.Set("newpc.filter", idx);
					PaintSide();
					Host.Refilter();
					DecorateCards();
				};
				contextMenu.Items.Add(menuItem);
			}
		}
		else
		{
			if (Busy)
			{
				return;
			}
			ProfileMenu(contextMenu);
		}
		contextMenu.IsOpen = true;
	}

	internal static string StateName(NewPcState s)
	{
		return s switch
		{
			NewPcState.Present => L("Đã có", "Already installed"), 
			NewPcState.UpdateAvailable => L("Có bản được duyệt mới hơn", "Newer approved version"), 
			NewPcState.Running => L("Đang xử lý", "In progress"), 
			NewPcState.Success => L("Thành công", "Succeeded"), 
			NewPcState.NeedsReboot => L("Cần khởi động lại", "Restart required"), 
			NewPcState.NeedsAction => L("Cần bạn thao tác", "Needs your action"), 
			NewPcState.Waiting => L("Đang chờ", "Waiting"), 
			NewPcState.Skipped => L("Bỏ qua", "Skipped"), 
			NewPcState.Failed => L("Lỗi", "Failed"), 
			NewPcState.Unsupported => L("Chưa có sẵn", "Not available yet"), 
			_ => L("Cần cài", "To install"), 
		};
	}

	private static string StatusName(NewPcTask t)
	{
		if (t.SystemTask)
		{
			if (t.State != NewPcState.Pending)
			{
				if (t.State != NewPcState.Present || !(t.Id == "wu:block"))
				{
					if (t.State != NewPcState.Present || !(t.IconKey == "tweak"))
					{
						if (t.State != NewPcState.Present)
						{
							return StateName(t.State);
						}
						return L("Đã đạt sẵn", "Already done");
					}
					return L("Đã áp dụng sẵn", "Already applied");
				}
				return L(NewPcWording.WuPresentName(t.WantOn).Vi, NewPcWording.WuPresentName(t.WantOn).En);
			}
			return "";
		}
		return StateName(t.State);
	}

	internal static string StatusText(NewPcTask t)
	{
		string text = L(t.ReasonVi, t.ReasonEn);
		string text2 = StatusName(t);
		if (text2.Length == 0)
		{
			if (text.Length <= 0)
			{
				return "";
			}
			return char.ToUpper(text[0]) + text.Substring(1);
		}
		if (text.Length <= 0)
		{
			return text2;
		}
		return text2 + ": " + text;
	}

	internal void Say(string vi, string en)
	{
		if (!Dispatcher.CheckAccess())
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				Say(vi, en);
			}));
			return;
		}
		_summaryShown = false;
		System.Windows.Controls.TextBlock statusPick = _statusPick;
		string text = (_statusRun.Text = L(vi, en));
		statusPick.Text = text;
		_statusPick.ToolTip = ((_statusPick.Text.Length > 0) ? _statusPick.Text : null);
	}

	internal static T Muted<T>(T tb) where T : System.Windows.Controls.TextBlock
	{
		tb.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextMutedBrush");
		return tb;
	}

	private void BuildOffice()
	{
		NewPcTask newPcTask = new NewPcTask
		{
			Id = "office:deploy",
			Tab = NewPcTab.Office,
			Stage = NewPcStage.Office,
			IconKey = "office",
			Vi = "Microsoft Office",
			En = "Microsoft Office",
			SubVi = "Office Deployment Tool chính thức của Microsoft",
			SubEn = "Microsoft's official Office Deployment Tool"
		};
		NewPcTask newPcTask2 = newPcTask;
		_officeTask = newPcTask;
		NewPcTask newPcTask3 = newPcTask2;
		SetImpact(newPcTask3, (Vi: Profile.OfficeLicense.Vi + ".", En: Profile.OfficeLicense.En + "."));
		LoadOptions(newPcTask3);
		if (!newPcTask3.Options.ContainsKey("product"))
		{
			MigrateLegacyOffice(newPcTask3);
		}
		newPcTask3.Set(NewPcState.Pending);
		PaintOfficeTask();
		Tasks.Add(newPcTask3);
		Executors.Add(new SysExecutor((NewPcTask x) => x.Id == "office:deploy", RunOfficeAsync));
		DetectOfficeAsync();
	}

	private void MigrateLegacyOffice(NewPcTask t)
	{
		try
		{
			UserPrefs prefs = Prefs;
			List<string> obj = ((prefs != null && prefs.Has("newpc.selected")) ? Prefs.Get<List<string>>("newpc.selected") : null);
			string text = ((obj != null) ? obj.FirstOrDefault((string id) => NewPcOffice.LegacyKey(id) != null) : null);
			if (text == null)
			{
				return;
			}
			Dictionary<string, string> dictionary = NewPcOffice.FromLegacy(text, Prefs.Get<Dictionary<string, string>>(OptKey(text)));
			if (dictionary == null)
			{
				return;
			}
			foreach (KeyValuePair<string, string> item in dictionary)
			{
				t.Options[item.Key] = item.Value;
			}
			Prefs.Set(OptKey(t.Id), new Dictionary<string, string>(t.Options, StringComparer.OrdinalIgnoreCase));
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.office.migrate", ex);
		}
	}

	private void PaintOfficeTask()
	{
		NewPcTask officeTask = _officeTask;
		(string, string)? tuple = NewPcOffice.Summary(officeTask.Options);
		officeTask.SubVi = tuple?.Item1 ?? "Không cài Office";
		officeTask.SubEn = tuple?.Item2 ?? "Don't install Office";
		bool flag = Busy || _officeInst == null;
		if (!flag)
		{
			NewPcState state = officeTask.State;
			bool flag2 = (uint)state <= 1u;
			flag = !flag2;
		}
		if (flag)
		{
			return;
		}
		OfficeProduct p = NewPcOffice.ProductOf(officeTask.Options);
		if (p != null && _officeInst.ProductReleaseIds.Any((string r) => OfficeDetectLogic.SameProduct(r, p.ProductId)))
		{
			officeTask.Set(NewPcState.Present, "đã có trên máy (" + _officeInst.Version + ")", "already on this PC (" + _officeInst.Version + ")");
			return;
		}
		OfficeInstallKind kind = _officeInst.Kind;
		if ((kind != OfficeInstallKind.None && kind != OfficeInstallKind.Unknown) || 1 == 0)
		{
			officeTask.Set(NewPcState.Pending, "máy đang có bản Office khác: trình cài sẽ kiểm xung đột trước khi cài", "another Office is on this PC: setup checks for conflicts before installing");
		}
		else
		{
			officeTask.Set(NewPcState.Pending);
		}
	}

	private async Task DetectOfficeAsync()
	{
		try
		{
			_officeInst = await Task.Run(() => new OfficeDetectService().Detect());
			if (!Busy)
			{
				PaintOfficeTask();
				PaintAll();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.office.detect", ex);
		}
	}

	private string OfficeSig()
	{
		return _officeTask.Selected + "|" + string.Join(";", from kv in _officeTask.Options.OrderBy((KeyValuePair<string, string> kv) => kv.Key, StringComparer.OrdinalIgnoreCase)
			select kv.Key + "=" + kv.Value);
	}

	private Grid CardsOverlay()
	{
		if (_cardsOverlay != null)
		{
			return _cardsOverlay;
		}
		if (!(Host?.Cards.Parent is DockPanel dockPanel))
		{
			return null;
		}
		int index = dockPanel.Children.IndexOf(Host.Cards);
		dockPanel.Children.RemoveAt(index);
		_cardsOverlay = new Grid();
		_cardsOverlay.Children.Add(Host.Cards);
		dockPanel.Children.Insert(index, _cardsOverlay);
		return _cardsOverlay;
	}

	private void PaintOfficeHost()
	{
		if (Host == null || _officeTask == null)
		{
			return;
		}
		NewPcTask officeTask = _officeTask;
		bool flag = _chip == "office";
		if (_officeView == null && !flag && officeTask.Selected && !_officeIdleQueued)
		{
			_officeIdleQueued = true;
			Dispatcher.BeginInvoke((Action)(() =>
			{
				if (_officeView == null)
				{
					BuildOfficeView();
				}
				PaintOfficeHost();
			}), DispatcherPriority.ApplicationIdle);
		}
		if ((_officeView == null) & flag)
		{
			BuildOfficeView();
		}
		if (_officeView != null)
		{
			_officeView.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			Host.Cards.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
			_officeView.IsEnabled = !Busy;
		}
		if (Busy || (!Resumed && _remember == null))
		{
			return;
		}
		bool flag2 = NewPcOffice.ProductOf(officeTask.Options) != null;
		if (!officeTask.Selected & flag2)
		{
			officeTask.Options["product"] = "";
			SaveOptions(officeTask);
		}
		else if (officeTask.Selected && !flag2)
		{
			officeTask.Selected = false;
			Remember(officeTask);
		}
		if (_officeView != null && !(OfficeSig() == _officeSig))
		{
			_officeReloading = true;
			try
			{
				_officeEditor.ReloadPlan();
			}
			finally
			{
				_officeReloading = false;
			}
			_officeSig = OfficeSig();
			PaintOfficeTask();
		}
	}

	private void BuildOfficeView()
	{
		NewPcTask officeTask = _officeTask;
		if (officeTask == null || Host == null)
		{
			return;
		}
		Grid grid = CardsOverlay();
		if (grid != null)
		{
			_officeEditor = new OfficeManagerWindow(null, officeTask.Options);
			_officeEditor.PlanChanged += OnOfficePlanChanged;
			_officeSig = OfficeSig();
			_officeReloading = true;
			try
			{
				_officeView = _officeEditor.DetachPlanContent();
			}
			finally
			{
				_officeReloading = false;
			}
			_officeView.Visibility = Visibility.Collapsed;
			grid.Children.Add(_officeView);
		}
	}

	private void OnOfficePlanChanged()
	{
		NewPcTask officeTask = _officeTask;
		string officeSig = _officeSig;
		bool flag = NewPcOffice.ProductOf(officeTask.Options) != null;
		if (!_officeReloading && officeTask.Selected != flag)
		{
			officeTask.Selected = flag;
			officeTask.Touched = true;
			Remember(officeTask);
			SelectionChanged?.Invoke(officeTask);
		}
		_officeSig = OfficeSig();
		if (!(_officeSig == officeSig))
		{
			PaintOfficeTask();
			SaveOptions(officeTask);
			QueueRefresh();
		}
	}

	private FrameworkElement OfficeReviewNote()
	{
		NewPcTask officeTask = _officeTask;
		if (officeTask != null && officeTask.Selected)
		{
			(string, string)? tuple = NewPcOffice.Summary(officeTask.Options);
			if (tuple.HasValue)
			{
				(string, string) valueOrDefault = tuple.GetValueOrDefault();
				return new StackPanel
				{
					Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
					Children = 
					{
						(UIElement)new System.Windows.Controls.TextBlock
						{
							Text = "Microsoft Office",
							FontSize = 15.0,
							FontWeight = FontWeights.SemiBold,
							Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
						},
						(UIElement)Note(L(valueOrDefault.Item1, valueOrDefault.Item2), 13.0),
						(UIElement)Note(L(Profile.OfficeLicense.Vi + ". Điều khoản sử dụng do Microsoft hiển thị — bạn tự đọc và chấp nhận.", Profile.OfficeLicense.En + ". Microsoft shows its license terms — you read and accept them yourself."))
					}
				};
			}
		}
		return null;
	}

	private async Task<NewPcResult> RunOfficeAsync(NewPcTask t, IProgress<string> log, CancellationToken ct)
	{
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		_officeStop = cts;
		if (_stop)
		{
			cts.Cancel();
		}
		try
		{
			return await RunOfficeCoreAsync(t, log, cts.Token);
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			return new NewPcResult(NewPcState.Skipped, "Đã dừng theo yêu cầu trước khi cài Office", "Stopped on request before Office was installed");
		}
		finally
		{
			_officeStop = null;
		}
	}

	private async Task<NewPcResult> RunOfficeCoreAsync(NewPcTask t, IProgress<string> log, CancellationToken ct)
	{
		string text = Prefs?.Get<string>("office.cache_dir");
		string workDir = ((text != null && text.Length > 0) ? text : Path.Combine(Path.GetTempPath(), "CA05", "OfficeSetup"));
		OfficeInstallRequest req = NewPcOffice.Request(t.Options, workDir, NewPcOffice.KeepCache(t.Options) ?? Prefs?.Get("office.keep_cache", fallback: false) ?? false);
		if (req == null)
		{
			return new NewPcResult(NewPcState.Skipped, "Không cài Office", "Office not installed");
		}
		bool os64 = Environment.Is64BitOperatingSystem;
		OfficeErrorCode officeErrorCode = OfficeConfigXml.Validate(req, os64, out var reason);
		if (officeErrorCode != OfficeErrorCode.None)
		{
			return OfficeFail(officeErrorCode, reason);
		}
		InstalledOffice inst = _officeInst;
		try
		{
			inst = (await Task.Run(() => new OfficeDetectService().Detect())) ?? inst;
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.office.detect.run", ex);
		}
		string text2 = OfficeConfigXml.ResolveArch(req.Arch, os64, inst);
		if (OfficeDeployLogic.ArchConflict(inst, text2))
		{
			string value = ((text2 == "64") ? "32" : "64");
			OfficeErrorInfo officeErrorInfo = OfficeErrorCatalog.Describe(OfficeErrorCode.WrongArchitecture);
			return new NewPcResult(NewPcState.NeedsAction, $"{officeErrorInfo.Id}: {officeErrorInfo.TitleVi} · Máy đang có Office {value}-bit, không cài chồng bản {text2}-bit được. Chọn kiến trúc Tự động (hoặc {value}-bit) trong tab Office", $"{officeErrorInfo.Id}: {officeErrorInfo.TitleEn} · This PC has {value}-bit Office; {text2}-bit cannot be installed alongside it. Choose Automatic architecture (or {value}-bit) on the Office tab");
		}
		if (!(await WaitHubIdleAsync(log, ct)))
		{
			return new NewPcResult(NewPcState.Failed, $"Chờ hàng đợi Cài phần mềm quá {(int)OfficeWaitLimit.TotalMinutes} phút — xử lý gói đang cài rồi bấm Thử lại", $"Waited more than {(int)OfficeWaitLimit.TotalMinutes} minutes for the install queue — resolve the package being installed, then press Retry");
		}
		if (!(await WaitOfficeIdleAsync(log, ct)))
		{
			return new NewPcResult(NewPcState.Failed, $"Chờ thao tác Office khác trong CA05 quá {(int)OfficeWaitLimit.TotalMinutes} phút — đợi nó xong rồi bấm Thử lại", $"Waited more than {(int)OfficeWaitLimit.TotalMinutes} minutes for another Office operation in CA05 — let it finish, then press Retry");
		}
		ct.ThrowIfCancellationRequested();
		log?.Report(L("Office: bắt đầu cài " + req.Product.NameVi, "Office: installing " + req.Product.NameEn));
		OfficeRunResult r = await new OfficeDeployService(new OfficeDetectService()).RunAsync(req, new Progress<OfficeProgress>((OfficeProgress pr) =>
		{
			string value2 = L(pr.DetailVi, pr.DetailEn);
			if (!string.IsNullOrWhiteSpace(value2))
			{
				log?.Report(value2);
			}
		}), ct);
		AppTelemetryService.TrackOfficeInstall(req, r);
		if (OfficeDeployLogic.IsBusyRefusal(r))
		{
			var (reasonVi, reasonEn) = OfficeDeployLogic.BusyText;
			return new NewPcResult(NewPcState.Failed, reasonVi, reasonEn);
		}
		if (r.Installed && (NewPcOffice.DesktopShortcuts(t.Options) ?? Prefs?.Get("office.desktop_shortcuts", fallback: true) ?? true))
		{
			try
			{
				OfficeDesktopShortcuts.Result result = await Task.Run((Func<OfficeDesktopShortcuts.Result>)OfficeDesktopShortcuts.Create);
				string text3 = string.Join(", ", result.Created);
				string text4 = string.Join(", ", result.AlreadyThere);
				if (result.Created.Count > 0)
				{
					log?.Report(L("Office: đã tạo lối tắt ngoài Desktop: " + text3, "Office: Desktop shortcuts created: " + text3));
				}
				else if (result.AlreadyThere.Count > 0)
				{
					log?.Report(L("Office: lối tắt Desktop đã có sẵn: " + text4, "Office: Desktop shortcuts already exist: " + text4));
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("NewPc.office.shortcuts", ex2);
			}
		}
		return NewPcOffice.ResultOf(r);
	}

	private static NewPcResult OfficeFail(OfficeErrorCode code, string reason)
	{
		OfficeErrorInfo officeErrorInfo = OfficeErrorCatalog.Describe(code);
		string text = reason ?? "";
		bool isEnglish = LanguageManager.IsEnglish;
		string text2;
		if (text.Length != 0)
		{
			text2 = (isEnglish ? LanguageManager.Translate(text, toEnglish: false) : text);
		}
		else
		{
			text2 = "";
		}
		string text3;
		if (text.Length != 0)
		{
			text3 = (isEnglish ? text : LanguageManager.Translate(text, toEnglish: true));
		}
		else
		{
			text3 = "";
		}
		return new NewPcResult(NewPcState.Failed, (text2.Length > 0) ? $"{officeErrorInfo.Id}: {officeErrorInfo.TitleVi} · {text2}" : (officeErrorInfo.Id + ": " + officeErrorInfo.TitleVi), (text3.Length > 0) ? $"{officeErrorInfo.Id}: {officeErrorInfo.TitleEn} · {text3}" : (officeErrorInfo.Id + ": " + officeErrorInfo.TitleEn));
	}

	private async Task<bool> WaitHubIdleAsync(IProgress<string> log, CancellationToken ct)
	{
		if (!Hub.NewPcQueueBusy)
		{
			return true;
		}
		log?.Report(L("Chờ hàng đợi Cài phần mềm xong…", "Waiting for the install queue to finish…"));
		Stopwatch sw = Stopwatch.StartNew();
		while (Hub.NewPcQueueBusy)
		{
			if (sw.Elapsed > OfficeWaitLimit)
			{
				return false;
			}
			await Task.Delay(1000, ct);
		}
		return true;
	}

	private static async Task<bool> WaitOfficeIdleAsync(IProgress<string> log, CancellationToken ct)
	{
		if (!OfficeDeployService.IsOfficeBusy)
		{
			return true;
		}
		log?.Report(L("Chờ thao tác Office khác trong CA05 xong…", "Waiting for another Office operation in CA05 to finish…"));
		Stopwatch sw = Stopwatch.StartNew();
		while (OfficeDeployService.IsOfficeBusy)
		{
			if (sw.Elapsed > OfficeWaitLimit)
			{
				return false;
			}
			await Task.Delay(1000, ct);
		}
		return true;
	}

	private void OpenPicker()
	{
		if (Busy)
		{
			return;
		}
		Stopwatch sw = Stopwatch.StartNew();
		List<(string, string, string, InstallHubWindow.NewPcAppInfo)> list = (from g in (from e in CatalogList()
				select (Id: e.Id, CategoryVi: e.CategoryVi, CategoryEn: e.CategoryEn, Info: Hub.NewPcApp(e.Id)) into e
				where e.Info != null
				select e).GroupBy(((string Id, string CategoryVi, string CategoryEn, InstallHubWindow.NewPcAppInfo Info) e) => e.Id, StringComparer.OrdinalIgnoreCase)
			select g.First()).OrderBy(((string Id, string CategoryVi, string CategoryEn, InstallHubWindow.NewPcAppInfo Info) e) => L(e.Info.NameVi, e.Info.NameEn), StringComparer.CurrentCultureIgnoreCase).ToList();
		Window win = new Window
		{
			Owner = Hub,
			Title = L("Thêm phần mềm", "Add software"),
			Width = Math.Min(720.0, ActualWidth - 40.0),
			Height = Math.Min(620.0, ActualHeight - 40.0),
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			ShowInTaskbar = false
		};
		win.Resources.MergedDictionaries.Add(InstallHubWindow.LookResources());
		win.SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
		win.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		win.FontFamily = FontFamily;
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(16.0)
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		System.Windows.Controls.TextBox q = new System.Windows.Controls.TextBox
		{
			Width = 260.0,
			Padding = new Thickness(6.0, 4.0, 6.0, 4.0)
		};
		AutomationProperties.SetName(q, L("Tìm theo tên, nhà phát hành hoặc ID", "Search by name, publisher or ID"));
		List<(string, string)> list2 = (from c in list.Select(((string Id, string CategoryVi, string CategoryEn, InstallHubWindow.NewPcAppInfo Info) e) => (Vi: e.CategoryVi ?? "", En: e.CategoryEn ?? ""))
			where c.Vi.Length + c.En.Length > 0
			select c).Distinct().ToList();
		ComboBox cat = new ComboBox
		{
			Width = 200.0,
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		AutomationProperties.SetName(cat, L("Lọc theo nhóm", "Filter by category"));
		cat.Items.Add(new ComboBoxItem
		{
			Content = L("Mọi nhóm", "All categories")
		});
		foreach (var item3 in list2)
		{
			ItemCollection items = cat.Items;
			ComboBoxItem comboBoxItem = new ComboBoxItem();
			string vi;
			if (item3.Item1.Length > 0)
			{
				(vi, _) = item3;
			}
			else
			{
				vi = item3.Item2;
			}
			string en;
			if (item3.Item2.Length <= 0)
			{
				(en, _) = item3;
			}
			else
			{
				en = item3.Item2;
			}
			comboBoxItem.Content = L(vi, en);
			items.Add(comboBoxItem);
		}
		cat.SelectedIndex = 0;
		stackPanel.Children.Add(Muted(new System.Windows.Controls.TextBlock
		{
			Text = L("Tìm:", "Search:"),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
		}));
		Grid grid = new Grid
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		grid.Children.Add(q);
		q.Padding = new Thickness(6.0, 4.0, 62.0, 4.0);
		AiSearchBox aiSearchBox = new AiSearchBox(q, null, grid, new CornerRadius(5.0), default, q);
		aiSearchBox.Button.HorizontalAlignment = HorizontalAlignment.Right;
		aiSearchBox.Button.Margin = new Thickness(0.0, 0.0, 4.0, 0.0);
		aiSearchBox.Button.MinHeight = 22.0;
		grid.Children.Add(aiSearchBox.Button);
		stackPanel.Children.Add(grid);
		stackPanel.Children.Add(cat);
		DockPanel.SetDock(stackPanel, Dock.Top);
		dockPanel.Children.Add(stackPanel);
		System.Windows.Controls.TextBlock element = Muted(new System.Windows.Controls.TextBlock
		{
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0),
			Text = L("Chỉ gói trong danh mục Cài phần mềm đã ký. Gói không cài được trên máy này hoặc cần trình cài của hãng hiện lý do và không tick được.", "Only packages in the signed Install Software catalog. Packages that cannot install on this PC or need the publisher's installer show why and cannot be ticked.")
		});
		DockPanel.SetDock(element, Dock.Top);
		dockPanel.Children.Add(element);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		System.Windows.Controls.Button ok = new System.Windows.Controls.Button
		{
			MinWidth = 160.0,
			IsDefault = true
		};
		ok.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnMain");
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Hủy", "Cancel"),
			MinWidth = 90.0,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			IsCancel = true
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		stackPanel2.Children.Add(button);
		stackPanel2.Children.Add(ok);
		DockPanel.SetDock(stackPanel2, Dock.Bottom);
		dockPanel.Children.Add(stackPanel2);
		HashSet<string> keep = new HashSet<string>(from t in _sw
			where t.Selected && t.Options.ContainsKey("wingetId")
			select t.Options["wingetId"], StringComparer.OrdinalIgnoreCase);
		List<NewPcPickerRow> rows = new List<NewPcPickerRow>(list.Count);
		foreach (var item4 in list)
		{
			InstallHubWindow.NewPcAppInfo item = item4.Item4;
			(NewPcState, string, string) tuple3 = BaseState(item);
			string text = L(item.NameVi, item.NameEn);
			string value;
			if (tuple3.Item1 == NewPcState.Present)
			{
				value = StateName(NewPcState.Present);
			}
			else
			{
				value = ((tuple3.Item2.Length > 0) ? (StateName(tuple3.Item1) + ": " + L(tuple3.Item2, tuple3.Item3)) : StateName(tuple3.Item1));
			}
			NewPcPickerRow newPcPickerRow = new NewPcPickerRow
			{
				Id = item.Id,
				Name = text
			};
			NewPcPickerRow newPcPickerRow2 = newPcPickerRow;
			NewPcState item2 = tuple3.Item1;
			bool canTick = ((item2 == NewPcState.Pending || item2 == NewPcState.UpdateAvailable) ? true : false);
			newPcPickerRow2.CanTick = canTick;
			newPcPickerRow.Sub = $"{item.Publisher}{((item.Publisher.Length > 0) ? " · " : "")}{item.Id} · {value}";
			newPcPickerRow.Letter = ((text.Trim().Length > 0) ? char.ToUpperInvariant(text.Trim()[0]).ToString() : "?");
			newPcPickerRow.Hay = $"{item.NameVi} {item.NameEn} {item.Publisher} {item.Id}";
			newPcPickerRow.Cat = list2.IndexOf((item4.Item2 ?? "", item4.Item3 ?? "")) + 1;
			NewPcPickerRow newPcPickerRow3 = newPcPickerRow;
			newPcPickerRow3.Checked = keep.Contains(item.Id);
			if (_swIcons.TryGetValue(item.Id, out var value2))
			{
				newPcPickerRow3.Icon = value2;
			}
			newPcPickerRow3.Changed = (NewPcPickerRow r) =>
			{
				if (r.Checked)
				{
					keep.Add(r.Id);
				}
				else
				{
					keep.Remove(r.Id);
				}
				Count();
			};
			rows.Add(newPcPickerRow3);
		}
		ListBox list3 = new ListBox
		{
			ItemsSource = rows,
			ItemTemplate = (_pickerTemplate ?? (_pickerTemplate = (DataTemplate)XamlReader.Parse("\r\n<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>\r\n  <Border BorderThickness='0,0,0,1' BorderBrush='{DynamicResource LineBrush}' Padding='4,5,4,5' Background='Transparent'>\r\n    <DockPanel>\r\n      <CheckBox DockPanel.Dock='Left' VerticalAlignment='Center' Margin='0,0,10,0' Focusable='False'\r\n                IsChecked='{Binding Checked, Mode=TwoWay}' IsEnabled='{Binding CanTick}' AutomationProperties.Name='{Binding Name}'/>\r\n      <Grid DockPanel.Dock='Left' Width='28' Height='28' Margin='0,0,10,0' VerticalAlignment='Center'>\r\n        <Border CornerRadius='6' Background='{DynamicResource AccentSoftBrush}'>\r\n          <Border.Style><Style TargetType='Border'><Style.Triggers>\r\n            <DataTrigger Binding='{Binding HasIcon}' Value='True'><Setter Property='Visibility' Value='Collapsed'/></DataTrigger>\r\n          </Style.Triggers></Style></Border.Style>\r\n          <TextBlock Text='{Binding Letter}' FontWeight='SemiBold' FontSize='14' HorizontalAlignment='Center' VerticalAlignment='Center' Foreground='{DynamicResource AccentBrush}'/>\r\n        </Border>\r\n        <Image Source='{Binding Icon}' RenderOptions.BitmapScalingMode='HighQuality'/>\r\n      </Grid>\r\n      <StackPanel VerticalAlignment='Center'>\r\n        <TextBlock Text='{Binding Name}' FontWeight='SemiBold' TextTrimming='CharacterEllipsis'/>\r\n        <TextBlock Text='{Binding Sub}' FontSize='12' TextTrimming='CharacterEllipsis' Foreground='{DynamicResource TextMutedBrush}'/>\r\n      </StackPanel>\r\n    </DockPanel>\r\n  </Border>\r\n</DataTemplate>"))),
			BorderThickness = new Thickness(0.0),
			Background = Brushes.Transparent,
			HorizontalContentAlignment = HorizontalAlignment.Stretch
		};
		list3.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		AutomationProperties.SetName(list3, L("Danh sách phần mềm", "Software list"));
		VirtualizingPanel.SetIsVirtualizing(list3, value: true);
		VirtualizingPanel.SetVirtualizationMode(list3, VirtualizationMode.Recycling);
		VirtualizingPanel.SetScrollUnit(list3, ScrollUnit.Pixel);
		ScrollViewer.SetCanContentScroll(list3, canContentScroll: true);
		ScrollViewer.SetHorizontalScrollBarVisibility(list3, ScrollBarVisibility.Disabled);
		list3.KeyDown += (object _, KeyEventArgs a) =>
		{
			if (a.Key == Key.Space && list3.SelectedItem is NewPcPickerRow { CanTick: not false } newPcPickerRow4)
			{
				newPcPickerRow4.Checked = !newPcPickerRow4.Checked;
				a.Handled = true;
			}
		};
		ICollectionView view = CollectionViewSource.GetDefaultView(rows);
		string nq = "";
		List<SemanticItem> aiItems = list.Select(((string Id, string CategoryVi, string CategoryEn, InstallHubWindow.NewPcAppInfo Info) e) => new SemanticItem(e.Info.Id, SemanticRank.Text(e.Info.NameVi, e.Info.Publisher, e.CategoryVi), SemanticRank.Text(e.Info.NameEn, e.Info.Publisher, e.CategoryEn))).ToList();
		string aiVer = SemanticIndexFile.Hash(string.Join("\n", aiItems.Select((SemanticItem x) => x.Key + "\t" + string.Join("\t", x.Texts)))).ToString("x");
		SemanticSearchService.Instance.Register("newpc.picker", () => ((string Version, IReadOnlyList<SemanticItem> Items))(Version: aiVer, Items: aiItems));
		Dictionary<string, int> order = (from x in rows.Select((NewPcPickerRow r, int i) => (Id: r.Id, i: i))
			group x by x.Id).ToDictionary((IGrouping<string, (string Id, int i)> g) => g.Key, (IGrouping<string, (string Id, int i)> g) => g.First().i);
		IReadOnlyList<string> ai = null;
		IReadOnlyDictionary<string, float> aiScores = null;
		view.Filter = (object o) => o is NewPcPickerRow newPcPickerRow4 && (cat.SelectedIndex <= 0 || newPcPickerRow4.Cat == cat.SelectedIndex) && (Text(newPcPickerRow4) || SemanticRank.AiOrder(ai, newPcPickerRow4.Id) != int.MaxValue);
		DispatcherTimer debounce = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(180L)
		};
		debounce.Tick += (object? _, EventArgs __) =>
		{
			debounce.Stop();
			nq = ToolsSearchCore.Normalize(q.Text ?? "");
			Requery();
		};
		q.TextChanged += (object _, TextChangedEventArgs __) =>
		{
			debounce.Stop();
			debounce.Start();
		};
		AiSearchHook.Attach(list3, () =>
		{
			if ((q.Text ?? "").Trim().Length > 0)
			{
				Requery();
			}
		});
		cat.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			view.Refresh();
		};
		Grid grid2 = new Grid();
		grid2.Children.Add(list3);
		if (list.Count == 0)
		{
			grid2.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = L("Danh mục chưa tải xong hoặc trống.", "The catalog is not loaded yet or is empty."),
				Margin = new Thickness(4.0)
			}));
		}
		dockPanel.Children.Add(grid2);
		Count();
		ok.Click += (object _, RoutedEventArgs __) =>
		{
			win.DialogResult = true;
		};
		win.Content = dockPanel;
		win.Loaded += (object _, RoutedEventArgs __) =>
		{
			q.Focus();
		};
		win.ContentRendered += (object? _, EventArgs __) =>
		{
			LastPickerOpenMs = sw.ElapsedMilliseconds;
			_ = LoadPickerIconsAsync(rows, win);
		};
		win.Closed += (object? _, EventArgs __) =>
		{
			debounce.Stop();
		};
		if (win.ShowDialog() == true)
		{
			ApplyPicked(list.Select(((string Id, string CategoryVi, string CategoryEn, InstallHubWindow.NewPcAppInfo Info) e) => (Id: e.Id, e.CategoryVi ?? "", e.CategoryEn ?? "")).ToList(), keep);
		}
		void Count()
		{
			ok.Content = L($"Cập nhật kế hoạch ({keep.Count})", $"Update plan ({keep.Count})");
		}
		void Requery()
		{
			string raw = (q.Text ?? "").Trim();
			AiResult aiResult = ((raw.Length == 0) ? null : SemanticSearchService.Instance.Result("newpc.picker", raw, () =>
			{
				if ((q.Text ?? "").Trim() == raw)
				{
					Requery();
				}
			}));
			ai = aiResult?.Hits;
			aiScores = aiResult?.Scores;
			if (view is ListCollectionView listCollectionView)
			{
				listCollectionView.CustomSort = ((ai == null) ? null : Comparer<object>.Create((object a, object b) =>
				{
					NewPcPickerRow newPcPickerRow4 = (NewPcPickerRow)a;
					NewPcPickerRow newPcPickerRow5 = (NewPcPickerRow)b;
					bool flag = Text(newPcPickerRow4);
					bool flag2 = Text(newPcPickerRow5);
					if (flag != flag2)
					{
						if (!flag)
						{
							return 1;
						}
						return -1;
					}
					int num = (flag ? Sc(newPcPickerRow5).CompareTo(Sc(newPcPickerRow4)) : 0);
					if (num != 0)
					{
						return num;
					}
					return (!flag) ? SemanticRank.AiOrder(ai, newPcPickerRow4.Id).CompareTo(SemanticRank.AiOrder(ai, newPcPickerRow5.Id)) : order[newPcPickerRow4.Id].CompareTo(order[newPcPickerRow5.Id]);
				}));
			}
			view.Refresh();
		}
		float Sc(NewPcPickerRow r)
		{
			if (aiScores == null || !aiScores.TryGetValue(r.Id, out var value3))
			{
				return float.NegativeInfinity;
			}
			return value3;
		}
		bool Text(NewPcPickerRow r)
		{
			if (nq.Length != 0)
			{
				return ToolsSearchCore.ContainsNormalized(r.Hay, nq);
			}
			return true;
		}
	}

	private async Task LoadPickerIconsAsync(IReadOnlyList<NewPcPickerRow> rows, Window win)
	{
		bool open = true;
		win.Closed += (object? _, EventArgs __) =>
		{
			open = false;
		};
		foreach (NewPcPickerRow r in rows)
		{
			if (!open)
			{
				return;
			}
			if (r.Icon != null)
			{
				continue;
			}
			try
			{
				ImageSource imageSource = await Hub.NewPcLocalIconAsync(r.Id);
				if (imageSource == null)
				{
					continue;
				}
				_swIcons[r.Id] = imageSource;
				r.Icon = imageSource;
				goto IL_0146;
			}
			catch (Exception ex)
			{
				Diag.Silent("NewPc.picker.icon", ex);
				goto IL_0146;
			}
			IL_0146:
			await Dispatcher.Yield(DispatcherPriority.Background);
		}
	}

	internal void UpdatePlanView(NewPcPlanView view)
	{
		if (!Dispatcher.CheckAccess())
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				UpdatePlanView(view);
			}));
		}
		else
		{
			_planOverride = view;
			RenderPlan();
		}
	}

	internal NewPcPlanView CurrentPlanView()
	{
		NewPcPlanView planOverride = _planOverride;
		NewPcPlanView newPcPlanView;
		if ((object)planOverride == null || !planOverride.Running)
		{
			newPcPlanView = _planOverride;
			if ((object)newPcPlanView == null)
			{
				return NewPcPlanGroups.FromTasks(Tasks, Busy, _sessionEnded, _runClock.Elapsed);
			}
		}
		else
		{
			newPcPlanView = planOverride with
			{
				Elapsed = _runClock.Elapsed
			};
		}
		return newPcPlanView;
	}

	private void PlanSession(bool busy)
	{
		if (busy)
		{
			_runClock.Restart();
			_sessionEnded = false;
			if (_clockTick == null)
			{
				_clockTick = new DispatcherTimer(TimeSpan.FromSeconds(1L), DispatcherPriority.Background, (object? _, EventArgs __) =>
				{
					TickClock();
				}, Dispatcher);
			}
			_clockTick.Start();
		}
		else if (_runClock.IsRunning)
		{
			_runClock.Stop();
			_sessionEnded = true;
			_clockTick?.Stop();
		}
	}

	private void QueuePlan()
	{
		if (!_planQueued)
		{
			_planQueued = true;
			Dispatcher.BeginInvoke((Action)(() =>
			{
				_planQueued = false;
				RenderPlan();
			}), DispatcherPriority.Background);
		}
	}

	private void RenderPlan()
	{
		NewPcPlanView v = CurrentPlanView();
		RenderProgress(v);
	}

	private void TickClock()
	{
		if (_progTime == null || _progTime.Parent == null)
		{
			RenderPlan();
		}
		else
		{
			_progTime.Text = TimeText(CurrentPlanView());
		}
	}

	private static string TimeText(NewPcPlanView v)
	{
		string text = NewPcPlanGroups.Clock(v.Elapsed);
		TimeSpan? remaining = v.Remaining;
		if (remaining.HasValue)
		{
			TimeSpan valueOrDefault = remaining.GetValueOrDefault();
			if (v.Running)
			{
				return L("Đã chạy " + text + " · còn khoảng " + NewPcPlanGroups.Clock(valueOrDefault), $"Elapsed {text} · about {NewPcPlanGroups.Clock(valueOrDefault)} left");
			}
		}
		return L("Đã chạy " + text, "Elapsed " + text);
	}

	private void BuildReviewPage(ReviewPage page)
	{
		_review = page;
		_quiet = true;
		try
		{
			SyncFromItems();
		}
		finally
		{
			_quiet = false;
		}
		foreach (PickCardItem value2 in _items.Values)
		{
			if (value2.Id != "battery" && value2.Tag is NewPcTask { Toggle: not false, IsGroup: false } newPcTask)
			{
				Fill(value2, newPcTask);
			}
			else if (value2.Tag is NewPcTask { Toggle: false, IsGroup: false, State: NewPcState.Success, Selected: not false })
			{
				value2.Sub = L("Đã có, bỏ qua (lượt trước đã cài xong)", "Already there, skipped (installed in an earlier run)");
			}
		}
		List<NewPcTask> list = Tasks.Where((NewPcTask t) => t.Selected && !t.IsGroup).ToList();
		List<string> list2 = ReviewTermsIds();
		StackPanel stackPanel = new StackPanel();
		int num = Enumerable.Count(list, (NewPcTask t) =>
		{
			NewPcState state = t.State;
			return (state == NewPcState.Pending || state == NewPcState.UpdateAvailable || (uint)(state - 7) <= 2u) ? true : false;
		});
		int num2 = Enumerable.Count(list, (NewPcTask t) =>
		{
			NewPcState state = t.State;
			return (state == NewPcState.Present || state == NewPcState.Success) ? true : false;
		});
		int num3 = list.Count - num - num2;
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		wrapPanel.Children.Add(Stat(list2.Count, L("phần mềm sẽ cài", (list2.Count == 1) ? "app to install" : "apps to install")));
		wrapPanel.Children.Add(Stat(num, L("mục cần làm", (num == 1) ? "item to do" : "items to do")));
		if (num2 > 0)
		{
			wrapPanel.Children.Add(Stat(num2, L("đã có, bỏ qua", "already there, skipped")));
		}
		if (num3 > 0)
		{
			wrapPanel.Children.Add(Stat(num3, L("cần bạn thao tác / không hỗ trợ", "need your action / not supported")));
		}
		stackPanel.Children.Add(wrapPanel);
		stackPanel.Children.Add(ReviewSteps(list));
		FrameworkElement frameworkElement = OfficeReviewNote();
		if (frameworkElement != null)
		{
			stackPanel.Children.Add(frameworkElement);
		}
		if (list.Count > 0)
		{
			stackPanel.Children.Add(Note(L("Một lần bấm Bắt đầu chạy hết theo đúng thứ tự trên. Không tự khởi động lại máy.", "One click on Start runs everything in the order above. The PC never restarts on its own."), 13.0));
		}
		page.RequireAgree = list2.Count > 0 || OfficePlanned;
		if (list2.Count > 0)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = L("Điều khoản phần mềm", "Software terms"),
				FontSize = 15.0,
				FontWeight = FontWeights.SemiBold,
				Margin = new Thickness(0.0, 12.0, 0.0, 4.0)
			});
			stackPanel.Children.Add(Note(L("Điều khoản thuộc về từng nhà phát hành; đã cài không có nghĩa là đã có bản quyền. Windows có thể hỏi quyền quản trị (UAC).", "Terms belong to each publisher; installed does not mean licensed. Windows may ask for administrator permission (UAC).")));
			foreach (string item in list2)
			{
				if (!_termsCards.TryGetValue(item, out var value) && (value = Hub.NewPcTermsCard(item, PaintAgree)) != null)
				{
					_termsCards[item] = value;
				}
				if (value != null)
				{
					(value.Parent as Panel)?.Children.Remove(value);
					stackPanel.Children.Add(value);
				}
			}
		}
		page.OptionsHost.Content = stackPanel;
		PaintAgree();
	}

	private void PaintAgree()
	{
		if (_review != null)
		{
			List<string> list = ReviewTermsIds();
			bool flag = list.Count > 0 && Hub.NewPcTermsPending(list);
			_review.Agree.IsEnabled = !flag;
			if (_review.Agree.Content is System.Windows.Controls.TextBlock textBlock)
			{
				textBlock.Text = (flag ? L("Đang đọc điều khoản…", "Reading terms…") : L($"Tôi đã đọc và đồng ý điều khoản của {list.Count + (OfficePlanned ? 1 : 0)} phần mềm ở trên", (list.Count + (OfficePlanned ? 1 : 0) == 1) ? "I have read and accept the terms of the app above" : $"I have read and accept the terms of the {list.Count + (OfficePlanned ? 1 : 0)} apps above"));
			}
		}
	}

	private static FrameworkElement Stat(int n, string label)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 24.0, 4.0),
			Children = 
			{
				(UIElement)new System.Windows.Controls.TextBlock
				{
					Text = n.ToString(),
					FontSize = 22.0,
					FontWeight = FontWeights.Bold
				},
				(UIElement)Muted(new System.Windows.Controls.TextBlock
				{
					Text = label,
					FontSize = 12.5
				})
			}
		};
		AutomationProperties.SetName(stackPanel, $"{n} {label}");
		return stackPanel;
	}

	private void RenderProgress(NewPcPlanView v)
	{
		_progressHost.Children.Clear();
		_progTime = null;
		_progressHost.Visibility = ((!v.ShowProgress) ? Visibility.Collapsed : Visibility.Visible);
		if (!v.ShowProgress)
		{
			return;
		}
		Border border = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(12.0, 10.0, 12.0, 12.0),
			BorderThickness = new Thickness(1.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		StackPanel stackPanel = (StackPanel)(border.Child = new StackPanel());
		NewPcPlanTotals t = NewPcPlanGroups.Totals(v.Items);
		int num = (int)Math.Round(v.Fraction * 100.0);
		DockPanel dockPanel = new DockPanel();
		System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
		{
			Text = $"{num} %",
			FontSize = 20.0,
			FontWeight = FontWeights.Bold,
			VerticalAlignment = VerticalAlignment.Center
		};
		DockPanel.SetDock(element, Dock.Right);
		dockPanel.Children.Add(element);
		dockPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = L(NewPcPlanGroups.HeadText(v).Vi, NewPcPlanGroups.HeadText(v).En),
			FontSize = 15.0,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center
		});
		stackPanel.Children.Add(dockPanel);
		ProgressBar element2 = new ProgressBar
		{
			Minimum = 0.0,
			Maximum = 100.0,
			Value = num,
			Height = 8.0,
			Margin = new Thickness(0.0, 8.0, 0.0, 10.0)
		};
		AutomationProperties.SetName(element2, L($"Tiến độ {num} %", $"Progress {num} %"));
		stackPanel.Children.Add(element2);
		WrapPanel wrapPanel = new WrapPanel();
		if (v.DownloadTotal > 0)
		{
			UIElementCollection children = wrapPanel.Children;
			string text = ((v.DownloadFailed > 0) ? L($"Tải về {v.DownloadDone}/{v.DownloadTotal} · {v.DownloadFailed} lỗi", $"Download {v.DownloadDone}/{v.DownloadTotal} · {v.DownloadFailed} failed") : L($"Tải về {v.DownloadDone}/{v.DownloadTotal}", $"Download {v.DownloadDone}/{v.DownloadTotal}"));
			string brush;
			if (v.DownloadFailed > 0)
			{
				brush = "ErrBrush";
			}
			else
			{
				brush = ((v.DownloadDone >= v.DownloadTotal) ? "OkBrush" : "AccentBrush");
			}
			children.Add(Phase(SymbolRegular.ArrowDownload24, text, brush));
		}
		NewPcPlanKind newPcPlanKind = PlanKind();
		if (v.InstallTotal > 0)
		{
			(string, string) tuple = NewPcWording.PhaseText(v.InstallDone, v.InstallTotal, newPcPlanKind);
			wrapPanel.Children.Add(Phase((newPcPlanKind == NewPcPlanKind.Apply) ? SymbolRegular.WindowWrench24 : SymbolRegular.Box24, L(tuple.Item1, tuple.Item2), (v.InstallDone >= v.InstallTotal) ? "OkBrush" : "AccentBrush"));
		}
		stackPanel.Children.Add(wrapPanel);
		System.Windows.Controls.TextBlock sum;
		if (v.Running && (v.CurrentVi.Length > 0 || v.CurrentEn.Length > 0))
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				TextWrapping = TextWrapping.Wrap,
				FontSize = 13.5,
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			};
			textBlock.Inlines.Add(new Run(L("Đang làm: ", "Now: "))
			{
				FontWeight = FontWeights.SemiBold
			});
			textBlock.Inlines.Add(new Run(L(v.CurrentVi, v.CurrentEn)));
			stackPanel.Children.Add(textBlock);
		}
		else if (v.SessionEnded)
		{
			sum = new System.Windows.Controls.TextBlock
			{
				TextWrapping = TextWrapping.Wrap,
				FontSize = 13.5,
				FontWeight = FontWeights.SemiBold,
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			};
			IReadOnlyList<NewPcWording.SummaryPart> readOnlyList = NewPcWording.SummaryParts(t, newPcPlanKind);
			foreach (NewPcWording.SummaryPart item in readOnlyList)
			{
				string text2 = L(item.Vi, item.En);
				string brush2;
				if (item.Tone == "ok")
				{
					brush2 = "OkBrush";
				}
				else
				{
					brush2 = ((item.Tone == "err") ? "ErrBrush" : null);
				}
				Part(text2, brush2);
			}
			AutomationProperties.SetName(sum, string.Join(", ", readOnlyList.Select((NewPcWording.SummaryPart p) => L(p.Vi, p.En))));
			stackPanel.Children.Add(sum);
			FrameworkElement frameworkElement = BrowserExtEnableRow();
			if (frameworkElement != null)
			{
				stackPanel.Children.Add(frameworkElement);
			}
		}
		_progTime = new System.Windows.Controls.TextBlock
		{
			Text = TimeText(v),
			FontSize = 13.0,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		stackPanel.Children.Add(Muted(_progTime));
		_progressHost.Children.Add(border);
		void Part(string text3, string text4)
		{
			if (sum.Inlines.Count > 0)
			{
				sum.Inlines.Add(new Run(" · "));
			}
			Run run = new Run(text3);
			if (text4 != null)
			{
				run.SetResourceReference(TextElement.ForegroundProperty, text4);
			}
			sum.Inlines.Add(run);
		}
	}

	private NewPcPlanKind PlanKind()
	{
		IEnumerable<NewPcTask> tasks;
		if (_job.Count <= 0)
		{
			tasks = Tasks.Where((NewPcTask t) => t.Selected && !t.IsGroup);
		}
		else
		{
			IEnumerable<NewPcTask> job = _job;
			tasks = job;
		}
		return NewPcWording.KindOf(tasks);
	}

	private static FrameworkElement Phase(SymbolRegular sym, string text, string brush)
	{
		SymbolIcon symbolIcon = new SymbolIcon
		{
			Symbol = sym,
			FontSize = 16.0,
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		symbolIcon.SetResourceReference(Control.ForegroundProperty, brush);
		return new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 16.0, 2.0),
			Children = 
			{
				(UIElement)symbolIcon,
				(UIElement)new System.Windows.Controls.TextBlock
				{
					Text = text,
					FontSize = 13.5,
					VerticalAlignment = VerticalAlignment.Center
				}
			}
		};
	}

	private void AttachSidePlan()
	{
		DependencyPropertyDescriptor dependencyPropertyDescriptor = DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, typeof(UIElement));
		dependencyPropertyDescriptor.AddValueChanged(Host.Steps, (object? _, EventArgs __) =>
		{
			PaintSidePlan();
		});
		dependencyPropertyDescriptor.AddValueChanged(this, (object? _, EventArgs __) =>
		{
			SyncHubSideColumn();
		});
		Loaded += (object _, RoutedEventArgs __) =>
		{
			SyncHubSideColumn();
		};
	}

	private void SyncHubSideColumn()
	{
		bool flag = Visibility == Visibility.Visible;
		ApplyHubSideColumn(flag);
		if (flag)
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				ApplyHubSideColumn(Visibility == Visibility.Visible);
			}), DispatcherPriority.Loaded);
		}
	}

	private void ApplyHubSideColumn(bool on)
	{
		if ((Parent as FrameworkElement)?.Parent is Grid grid && grid.ColumnDefinitions.Count >= 2)
		{
			if (_hubSideCol == null)
			{
				_hubSideCol = grid.ColumnDefinitions[grid.ColumnDefinitions.Count - 1];
			}
			if (_hubSide == null)
			{
				DependencyObject dependencyObject = _side;
				DependencyObject parent = LogicalTreeHelper.GetParent(dependencyObject);
				while (parent != null && parent != grid)
				{
					dependencyObject = parent;
					parent = LogicalTreeHelper.GetParent(dependencyObject);
				}
				if (dependencyObject != _side && dependencyObject is FrameworkElement frameworkElement && LogicalTreeHelper.GetParent(frameworkElement) == grid)
				{
					_hubSide = frameworkElement;
				}
			}
		}
		double num = (on ? 0.0 : double.PositiveInfinity);
		if (_hubSideCol != null && _hubSideCol.MaxWidth != num)
		{
			_hubSideCol.MaxWidth = num;
		}
		if (_hubSide != null && _hubSide.MaxWidth != num)
		{
			_hubSide.MaxWidth = num;
		}
	}

	private void PaintSidePlan()
	{
		bool flag = Host != null && Host.Step == WizardStep.Pick;
		_side.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (!flag)
		{
			return;
		}
		List<PickCardItem> list = Host.Items.Where((PickCardItem i) => i.Selected).ToList();
		bool flag2 = OfficePlanned && !list.Any((PickCardItem i) => i.Tag == _officeTask);
		string text = $"{Busy}|{flag2}|" + string.Join(",", list.Select((PickCardItem i) => i.Id + ":" + i.Title + ":" + i.Sub + ":" + i.Enabled + ":" + i.Pick));
		if (text == _sideSig)
		{
			return;
		}
		_sideSig = text;
		_side.Children.Clear();
		int num = list.Count + (flag2 ? 1 : 0);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = L("Kế hoạch", "Plan"),
			FontSize = 18.0,
			FontWeight = FontWeights.Bold,
			VerticalAlignment = VerticalAlignment.Center
		});
		if (num > 0)
		{
			Border border = new Border
			{
				Child = new System.Windows.Controls.TextBlock
				{
					Text = num.ToString(),
					FontSize = 13.0,
					FontWeight = FontWeights.Bold,
					Foreground = Brushes.White,
					HorizontalAlignment = HorizontalAlignment.Center
				},
				CornerRadius = new CornerRadius(11.0),
				MinWidth = 24.0,
				Padding = new Thickness(8.0, 1.0, 8.0, 2.0),
				Margin = new Thickness(10.0, 0.0, 0.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			border.SetResourceReference(Border.BackgroundProperty, "HubAccentBrush");
			stackPanel.Children.Add(border);
		}
		_side.Children.Add(stackPanel);
		if (list.Any((PickCardItem i) => i.Pick))
		{
			_side.Children.Add(Note(L("Mục có nhãn xanh là gợi ý của tác giả. Bỏ hoặc thêm tùy ý.", "Items with a green tag are the author's picks. Remove or add as you like.")));
		}
		AutomationProperties.SetName(_side, L($"Kế hoạch, {num} mục", (num == 1) ? "Plan, 1 item" : $"Plan, {num} items"));
		if (num == 0)
		{
			_side.Children.Add(Note(L("Chưa chọn việc nào. Bấm vào thẻ để thêm vào kế hoạch.", "Nothing selected yet. Click a card to add it to the plan."), 13.0));
			return;
		}
		List<(NewPcPlanGroup, PickCardItem)> list2 = list.Select((PickCardItem i) => (Group: (i.Tag is NewPcTask t) ? NewPcPlanGroups.GroupOf(t) : NewPcPlanGroup.Windows, Item: i)).ToList();
		if (flag2)
		{
			list2.Add((NewPcPlanGroup.Apps, null));
		}
		foreach (IGrouping<NewPcPlanGroup, (NewPcPlanGroup, PickCardItem)> item3 in list2.GroupBy(((NewPcPlanGroup Group, PickCardItem Item) r) => r.Group).OrderBy((IGrouping<NewPcPlanGroup, (NewPcPlanGroup Group, PickCardItem Item)> g) => g.Key))
		{
			(string Vi, string En, SymbolRegular Sym) tuple = GroupName(item3.Key);
			string item = tuple.Vi;
			string item2 = tuple.En;
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = L(item, item2),
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold,
				Margin = new Thickness(0.0, 10.0, 0.0, 2.0)
			};
			textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubSubTextBrush");
			_side.Children.Add(textBlock);
			foreach (var item4 in item3)
			{
				_side.Children.Add(SideRow(item4.Item2));
			}
		}
		Border border2 = WizardLook.InfoBox(L("An toàn", "Safety"), L("CA05 không tự khởi động lại máy. Đóng cửa sổ giữa chừng thì mục chưa chạy được giữ lại, mở lại là chạy tiếp được.", "CA05 never restarts the PC on its own. If you close the window midway, unfinished items are kept and you can continue when you reopen it."));
		border2.Margin = new Thickness(0.0, 14.0, 0.0, 0.0);
		_side.Children.Add(border2);
	}

	private FrameworkElement SideRow(PickCardItem it)
	{
		string text = it?.Title ?? L(_officeTask.Vi, _officeTask.En);
		string text2 = it?.Sub ?? "";
		DockPanel dockPanel = new DockPanel();
		if (it != null && it.Enabled && !Busy)
		{
			string text3 = L("Bỏ chọn " + text, "Deselect " + text);
			System.Windows.Controls.Button button = new System.Windows.Controls.Button
			{
				Content = "✕",
				Padding = new Thickness(9.0, 3.0, 9.0, 4.0),
				MinHeight = 0.0,
				VerticalAlignment = VerticalAlignment.Center,
				ToolTip = text3,
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
			};
			button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
			AutomationProperties.SetName(button, text3);
			button.Click += (object _, RoutedEventArgs __) =>
			{
				it.Selected = false;
				SyncFromItems();
				QueueRefresh();
			};
			DockPanel.SetDock(button, Dock.Right);
			dockPanel.Children.Add(button);
		}
		Border border = IconSquare(PickCard.Logo(it?.Id ?? "office", text, (it != null) ? it.Icon : KindIcon("office"), 34.0));
		border.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
		border.VerticalAlignment = VerticalAlignment.Center;
		DockPanel.SetDock(border, Dock.Left);
		dockPanel.Children.Add(border);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = text,
			FontSize = 14.0,
			FontWeight = FontWeights.SemiBold,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		if (text2.Length > 0)
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = text2,
				FontSize = 12.5,
				TextTrimming = TextTrimming.CharacterEllipsis
			};
			textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "HubSubTextBrush");
			stackPanel.Children.Add(textBlock);
		}
		PickCardItem pickCardItem = it;
		if (pickCardItem != null && pickCardItem.Pick)
		{
			stackPanel.Children.Add(PickCard.PickPill(HorizontalAlignment.Left));
		}
		dockPanel.Children.Add(stackPanel);
		Border border2 = new Border();
		border2.Child = dockPanel;
		border2.Padding = new Thickness(0.0, 7.0, 0.0, 7.0);
		border2.BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0);
		border2.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		return border2;
	}

	private static Border IconSquare(Border logo)
	{
		if (!(logo.Child is System.Windows.Controls.Image))
		{
			return logo;
		}
		logo.Padding = new Thickness(Math.Round(logo.Width * 0.2));
		logo.BorderThickness = new Thickness(1.0);
		logo.CornerRadius = new CornerRadius(Math.Round(logo.Width * 0.27));
		logo.SetResourceReference(Border.BackgroundProperty, "HubAccentSoftBrush");
		logo.SetResourceReference(Border.BorderBrushProperty, "HubInfoBorderBrush");
		return logo;
	}

	private static (string Vi, string En, SymbolRegular Sym) GroupName(NewPcPlanGroup g)
	{
		return g switch
		{
			NewPcPlanGroup.DiskUpdate => (Vi: "Ổ đĩa & cập nhật", En: "Drive & updates", Sym: SymbolRegular.LockClosed24), 
			NewPcPlanGroup.Libraries => (Vi: "Thư viện Visual C++ / .NET", En: "Visual C++ / .NET libraries", Sym: SymbolRegular.Cube24), 
			NewPcPlanGroup.Apps => (Vi: "Phần mềm", En: "Software", Sym: SymbolRegular.AppGeneric24), 
			_ => (Vi: "Thiết lập Windows", En: "Windows settings", Sym: SymbolRegular.WindowWrench24), 
		};
	}

	private void ProfileMenu(ContextMenu menu)
	{
		(string, string) tuple = SaveExplain(CurrentProfileDisplay);
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = L(tuple.Item1, tuple.Item2),
			TextWrapping = TextWrapping.Wrap,
			MaxWidth = 420.0,
			FontSize = 12.0
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextMutedBrush");
		menu.Items.Add(new System.Windows.Controls.MenuItem
		{
			Header = textBlock,
			StaysOpenOnClick = true,
			IsHitTestVisible = false
		});
		menu.Items.Add(new Separator());
		Item(L("Lưu thành bộ mới…", "Save as a new setup…"), SaveAsProfile);
		Item(L("Tạo từ máy này…", "Create from this PC…"), () =>
		{
			CreateFromMachineSafeAsync();
		});
		Item(L("Mở tệp thiết lập…", "Open setup file…"), OpenProfileDialog);
		Item(L("Xem các bộ đã lưu…", "View saved setups…"), () =>
		{
			ProfileLibraryWindow.Show(Hub);
		});
		menu.Items.Add(new Separator());
		Item(L("Nhập hồ sơ…", "Import profile…"), ImportProfileFile);
		Item(L("Xuất hồ sơ…", "Export profile…"), ExportProfileFile);
		void Item(string text, Action a)
		{
			System.Windows.Controls.MenuItem menuItem = new System.Windows.Controls.MenuItem
			{
				Header = text
			};
			menuItem.Click += (object _, RoutedEventArgs __) =>
			{
				a();
			};
			menu.Items.Add(menuItem);
		}
	}

	private static string ProfileFileDir()
	{
		string portableData = AppPaths.PortableData;
		if (portableData != null)
		{
			return portableData;
		}
		try
		{
			return Environment.GetFolderPath(Environment.SpecialFolder.Personal);
		}
		catch (Exception)
		{
			return "";
		}
	}

	private void ExportProfileFile()
	{
		if (Busy)
		{
			return;
		}
		if (!Tasks.Any((NewPcTask t) => (t.Selected && !t.IsGroup) || ProfilePlanLogic.IsMetToggle(t)))
		{
			Say("Chưa chọn mục nào để xuất hồ sơ.", "Nothing is selected to export.");
			return;
		}
		string initial = ((CurrentProfileName == "last-setup") ? L("Hồ sơ máy mới", "New PC profile") : CurrentProfileName);
		string text = ProfileLibraryWindow.AskName(Hub, L("Xuất hồ sơ", "Export profile"), initial);
		if (string.IsNullOrWhiteSpace(text))
		{
			return;
		}
		Profile profile = ProfilePlanLogic.FromTasks(Tasks, text.Trim(), "", DateTime.UtcNow, ProfilePlanLogic.AdvancedOf(_customOrder, _order, _rules));
		if (profile.Software.Count + profile.Settings.Count == 0 && profile.Office == null)
		{
			Say("Chưa chọn mục nào để xuất hồ sơ.", "Nothing is selected to export.");
			return;
		}
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			Title = L("Xuất hồ sơ Thiết lập máy mới", "Export New PC Setup profile"),
			Filter = ProfileFileFilter,
			DefaultExt = ".qa98settings",
			FileName = NewPcProfileFile.SuggestedFileName(DateTime.Now),
			InitialDirectory = ProfileFileDir(),
			AddExtension = true,
			OverwritePrompt = true
		};
		if (saveFileDialog.ShowDialog(Hub) == true)
		{
			SettingsFileService service = SettingsFileApp.Service;
			SettingsFileModel m = NewPcProfileFile.Build(profile, service.Prefs.Snapshot(), AppPaths.MachineTag, service.AppVersion, DateTime.UtcNow);
			(string, string)? tuple = SettingsFileService.WriteFile(saveFileDialog.FileName, m);
			string fileName = Path.GetFileName(saveFileDialog.FileName);
			string value = ProfileUi.Counts(profile);
			if (tuple.HasValue)
			{
				(string, string) valueOrDefault = tuple.GetValueOrDefault();
				Say("Không xuất được hồ sơ: " + valueOrDefault.Item1, "Could not export the profile: " + valueOrDefault.Item2);
				return;
			}
			Say($"Đã xuất hồ sơ \"{profile.Name}\" ra tệp {fileName}: {value}. Trên máy khác: Bộ thiết lập đã lưu › Nhập hồ sơ…", $"Exported profile \"{profile.Name}\" to {fileName}: {value}. On the other PC: Saved setups › Import profile…");
		}
	}

	private void ImportProfileFile()
	{
		if (Busy)
		{
			Say("Đang chạy thiết lập — mở hồ sơ sau khi chạy xong.", "Setup is running — open the profile after it finishes.");
			return;
		}
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = L("Nhập hồ sơ Thiết lập máy mới", "Import New PC Setup profile"),
			Filter = ProfileFileFilter,
			InitialDirectory = ProfileFileDir()
		};
		if (openFileDialog.ShowDialog(Hub) == true)
		{
			ImportProfileFrom(openFileDialog.FileName);
		}
	}

	private void ImportProfileFrom(string path)
	{
		if (Busy)
		{
			Say("Đang chạy thiết lập — mở hồ sơ sau khi chạy xong.", "Setup is running — open the profile after it finishes.");
			return;
		}
		SettingsFileOpen settingsFileOpen = SettingsFileService.Open(path);
		if (settingsFileOpen.Status != SettingsOpenStatus.Ok || settingsFileOpen.Model == null)
		{
			AppDialog.Show(Hub, L("Không mở được hồ sơ: " + settingsFileOpen.ReasonVi, "Could not open the profile: " + settingsFileOpen.ReasonEn), Title, System.Windows.MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		Profile profile = NewPcProfileFile.Pick(settingsFileOpen.Model);
		if (profile == null)
		{
			bool flag = settingsFileOpen.Model.BadGroups.Contains("newpc");
			AppDialog.Show(Hub, flag ? L("Phần Thiết lập máy mới trong tệp bị hỏng (mã kiểm không khớp).", "The New PC Setup part of the file is damaged (checksum mismatch).") : L("Tệp không có hồ sơ Thiết lập máy mới.", "The file has no New PC Setup profile."), Title, System.Windows.MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		string path2 = null;
		try
		{
			string text = ProfileService.LibraryPath(profile.Name);
			if (!File.Exists(text))
			{
				EnsureLibrary();
				ProfileService.Save(profile, text);
			}
			path2 = text;
		}
		catch (Exception ex)
		{
			Diag.Silent("Profile.import.save", ex);
		}
		int num = (profile.BrowserExtensions?.Count ?? 0) - NewPcBrowserExt.AcceptRecords(profile.BrowserExtensions, BextWebConfig).Count;
		_profileNote = ((num > 0) ? new (string, string)?(($"Bỏ {num} tiện ích ngoài danh mục không hợp lệ hoặc bị chặn trên bản CA05 này.", $"Skipped {num} out-of-catalog extension(s) that are invalid or blocked on this CA05 version.")) : (((string, string)?)null));
		StartProfileAsync(new ProfileService.PendingRun(profile, path2, Unattended: false));
	}

	private void AttachProfile()
	{
		AllowDrop = true;
		PreviewDragOver += (object _, DragEventArgs e) =>
		{
			if (DroppedJson(e) != null)
			{
				e.Effects = DragDropEffects.Copy;
				e.Handled = true;
			}
		};
		PreviewDrop += (object _, DragEventArgs e) =>
		{
			string text = DroppedJson(e);
			if (text != null)
			{
				e.Handled = true;
				if (text.EndsWith(".qa98settings", StringComparison.OrdinalIgnoreCase))
				{
					ImportProfileFrom(text);
				}
				else
				{
					OpenProfileFile(text);
				}
			}
		};
		Loaded += (object _, RoutedEventArgs __) =>
		{
			ProfileService.PendingRun r = ProfileService.TakePending();
			if ((object)r != null)
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					_ = StartProfileAsync(r);
				}));
			}
		};
		Closed += (object? _, EventArgs __) =>
		{
			if (_profileRun != null)
			{
				ProfileService.ActiveJobSource = null;
			}
		};
	}

	internal void TakePendingProfile()
	{
		if (!IsLoaded)
		{
			return;
		}
		ProfileService.PendingRun r = ProfileService.TakePending();
		if ((object)r != null)
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				StartProfileAsync(r);
			}));
		}
	}

	private static string DroppedJson(DragEventArgs e)
	{
		if (!e.Data.GetDataPresent(DataFormats.FileDrop) || !(e.Data.GetData(DataFormats.FileDrop) is string[] array) || array.Length != 1 || (!array[0].EndsWith(".json", StringComparison.OrdinalIgnoreCase) && !array[0].EndsWith(".qa98settings", StringComparison.OrdinalIgnoreCase)))
		{
			return null;
		}
		return array[0];
	}

	private string AskSavePath(string title, string suggested, out string name)
	{
		name = ProfileLibraryWindow.AskName(Hub, title, suggested);
		if (string.IsNullOrWhiteSpace(name))
		{
			return null;
		}
		ProfileService.LibraryFiles();
		string text = ProfileService.LibraryPath(name);
		if (File.Exists(text) && AppDialog.Show(Hub, L("Đã có hồ sơ tên \"" + name + "\". Ghi đè?", "A profile named \"" + name + "\" already exists. Replace it?"), Title, System.Windows.MessageBoxButton.YesNo, MessageBoxImage.Question) != System.Windows.MessageBoxResult.Yes)
		{
			return null;
		}
		return text;
	}

	private static string EnsureLibrary()
	{
		try
		{
			Directory.CreateDirectory(ProfileService.LibraryDir);
			return ProfileService.LibraryDir;
		}
		catch (Exception ex)
		{
			Diag.Silent("Profile.libdir", ex);
			return "";
		}
	}

	private void WriteProfile(Profile p, string path)
	{
		try
		{
			ProfileService.Save(p, path);
			(string, string)? lastSyncWarning = ProfileService.LastSyncWarning;
			if (lastSyncWarning.HasValue)
			{
				(string, string) valueOrDefault = lastSyncWarning.GetValueOrDefault();
				Say(valueOrDefault.Item1, valueOrDefault.Item2);
			}
			else if (ProfileService.SyncStatus(p.Name) == ProfileSync.Status.Pending)
			{
				Say($"Đã lưu hồ sơ \"{p.Name}\" vào máy này, đang đồng bộ lên tài khoản: {ProfileUi.Counts(p)}.", $"Saved profile \"{p.Name}\" on this PC, syncing to your account: {ProfileUi.Counts(p)}.");
			}
			else
			{
				Say($"Đã lưu hồ sơ \"{p.Name}\" vào máy này: {ProfileUi.Counts(p)}.", $"Saved profile \"{p.Name}\" on this PC: {ProfileUi.Counts(p)}.");
			}
		}
		catch (Exception ex)
		{
			Say("Không lưu được hồ sơ: " + Diag.UserReason(ex), "Could not save the profile: " + Diag.UserReason(ex));
		}
	}

	private void SaveAsProfile()
	{
		if (Busy)
		{
			return;
		}
		if (!Tasks.Any((NewPcTask t) => (t.Selected && !t.IsGroup) || ProfilePlanLogic.IsMetToggle(t)))
		{
			Say("Chưa chọn mục nào để lưu vào hồ sơ.", "Nothing is selected to save in the profile.");
			return;
		}
		string text = AskSavePath(L("Lưu thiết lập đang chọn", "Save current setup"), L("Hồ sơ mới", "New profile"), out var name);
		if (text == null)
		{
			return;
		}
		Profile profile = ProfilePlanLogic.FromTasks(Tasks, name, "", DateTime.UtcNow, ProfilePlanLogic.AdvancedOf(_customOrder, _order, _rules));
		if (profile.Software.Count + profile.Settings.Count == 0 && profile.Office == null)
		{
			Say("Chưa chọn mục nào để lưu vào hồ sơ.", "Nothing is selected to save in the profile.");
			return;
		}
		WriteProfile(profile, text);
		if (File.Exists(text))
		{
			SetCurrentProfile(profile.Name);
			_savedSha = ProfileFormat.ContentSha256(profile);
		}
	}

	private async Task CreateFromMachineSafeAsync()
	{
		try
		{
			await CreateFromMachineAsync();
		}
		catch (Exception ex)
		{
			Diag.Log("Profile", "Error", "from-machine", ex);
			if (Alive)
			{
				Say("Không tạo được hồ sơ từ máy này: " + Diag.UserReason(ex), "Could not create a profile from this PC: " + Diag.UserReason(ex));
			}
		}
	}

	private async Task CreateFromMachineAsync()
	{
		if (Busy)
		{
			return;
		}
		List<InstallHubWindow.NewPcAppInfo> source = (from g in (from e in CatalogList()
				select Hub.NewPcApp(e.Id) into i
				where i != null
				select i).GroupBy((InstallHubWindow.NewPcAppInfo i) => i.Id, StringComparer.OrdinalIgnoreCase)
			select g.First()).ToList();
		List<(string Id, string)> installed = (from i in source
			where i.Present || i.HasUpdate || i.Installed.Length > 0
			select (Id: i.Id, i.Installed ?? "")).ToList();
		Say("Đang đọc danh sách ứng dụng đã cài…", "Reading installed apps…");
		List<string> names = (from n in source.SelectMany((InstallHubWindow.NewPcAppInfo i) => new string[2] { i.NameEn, i.NameVi })
			where !string.IsNullOrWhiteSpace(n)
			select n).Distinct().ToList();
		List<string> unmatchedApps = await Task.Run(() => (from u in SoftwareInventoryReader.Read().Uninstall
			where !u.SystemComponent && u.DisplayName.Length > 0 && !names.Any((string n) => SoftwareDetectLogic.SameApp(n, u.DisplayName))
			select u.DisplayName).ToList());
		string text = AskSavePath(L("Tạo từ máy này", "Create from this PC"), L("Máy này", "This PC"), out var name);
		if (text == null)
		{
			Say("", "");
			return;
		}
		Profile profile = ProfilePlanLogic.FromMachine(installed, unmatchedApps, name, DateTime.UtcNow, MachineToggles());
		WriteProfile(profile, text);
		if (profile.Notes.Count > 0 && File.Exists(text))
		{
			Say($"Đã lưu hồ sơ \"{profile.Name}\": {profile.Software.Count} phần mềm khớp danh mục, {profile.Settings.Count} thiết lập Windows theo máy này; {profile.Notes.Count} app không có trong danh mục được ghi vào phần ghi chú của hồ sơ.", $"Saved profile \"{profile.Name}\": {profile.Software.Count} apps match the catalog, {profile.Settings.Count} Windows settings from this PC; {profile.Notes.Count} apps not in the catalog were listed in the profile notes.");
		}
	}

	private List<(string Id, bool DoOn, bool? Now)> MachineToggles()
	{
		List<(string, bool, bool?)> list = new List<(string, bool, bool?)>();
		foreach (NewPcTask item2 in Tasks.Where((NewPcTask t) => t != null && t.Toggle && !t.IsGroup))
		{
			bool? item = null;
			if (!_toggleBlock.ContainsKey(item2.Id) && _now.TryGetValue(item2.Id, out var value) && value.HasValue)
			{
				item = ((_parts.TryGetValue(item2.Id, out var value2) && value2.Count > 0) ? NewPcSystemLogic.PartsNow(value2) : value);
			}
			list.Add((item2.Id, item2.DoOn, item));
		}
		return list;
	}

	private void OpenProfileDialog()
	{
		if (!Busy)
		{
			ProfileService.LibraryFiles();
			OpenFileDialog openFileDialog = new OpenFileDialog
			{
				Title = L("Mở hồ sơ CA05", "Open CA05 profile"),
				Filter = L("Hồ sơ CA05 (*.json)|*.json", "CA05 profile (*.json)|*.json"),
				InitialDirectory = EnsureLibrary()
			};
			if (openFileDialog.ShowDialog(Hub) == true)
			{
				OpenProfileFile(openFileDialog.FileName);
			}
		}
	}

	private void OpenProfileFile(string path)
	{
		if (Busy)
		{
			Say("Đang chạy thiết lập — mở hồ sơ sau khi chạy xong.", "Setup is running — open the profile after it finishes.");
			return;
		}
		ProfileOpenResult profileOpenResult = ProfileService.Open(path);
		if (!profileOpenResult.CanRun)
		{
			AppDialog.Show(Hub, L("Không mở được hồ sơ: " + profileOpenResult.ReasonVi, "Could not open the profile: " + profileOpenResult.ReasonEn), Title, System.Windows.MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		if (profileOpenResult.Status == ProfileOpenStatus.Modified)
		{
			string text = string.Join("\n", profileOpenResult.Diff.Select((ProfileDiff d) => "• " + d.Vi));
			string text2 = string.Join("\n", profileOpenResult.Diff.Select((ProfileDiff d) => "• " + d.En));
			if (AppDialog.Show(Hub, L("Hồ sơ đã bị thay đổi sau khi tạo:\n" + text + "\n\nVẫn nạp hồ sơ này?", "The profile was changed after it was created:\n" + text2 + "\n\nLoad this profile anyway?"), Title, System.Windows.MessageBoxButton.YesNo, MessageBoxImage.Exclamation) != System.Windows.MessageBoxResult.Yes)
			{
				return;
			}
		}
		StartProfileAsync(new ProfileService.PendingRun(profileOpenResult.Profile, path, Unattended: false));
	}

	private async Task StartProfileAsync(ProfileService.PendingRun r)
	{
		try
		{
			await StartProfileCoreAsync(r);
		}
		catch (Exception ex)
		{
			Diag.Log("Profile", "Error", "start", ex);
			_profileRun = null;
			ProfileService.ActiveJobSource = null;
			if (Alive)
			{
				Say("Không chạy được hồ sơ: " + Diag.UserReason(ex), "Could not run the profile: " + Diag.UserReason(ex));
			}
		}
	}

	private async Task StartProfileCoreAsync(ProfileService.PendingRun r)
	{
		if (r?.Profile == null)
		{
			return;
		}
		if (Busy)
		{
			Say("Đang chạy thiết lập — mở hồ sơ sau khi chạy xong.", "Setup is running — open the profile after it finishes.");
			return;
		}
		Profile p = r.Profile;
		ProfileRunState rs = ProfileRunState.Load(ProfileRunState.DefaultPath);
		bool resume = Resumed && rs != null && rs.Matches(p);
		if (!resume)
		{
			List<NewPcTask> source = AddWebFromProfile(p);
			ProfilePlanLogic.ApplyResult applyResult = ProfilePlanLogic.ApplyTo(p, Tasks);
			foreach (NewPcTask item in source.Where((NewPcTask t) => t.Plannable))
			{
				item.Selected = true;
			}
			ExtTarget? extTarget = ProfilePlanLogic.BextTargetOf(p);
			if (extTarget.HasValue)
			{
				ExtTarget valueOrDefault = extTarget.GetValueOrDefault();
				_bextTarget = valueOrDefault;
				ApplyBrowserExtTarget();
			}
			foreach (NewPcTask item2 in Tasks.Where((NewPcTask t) => t.Toggle && !t.IsGroup).ToList())
			{
				ToggleRecalc(item2);
			}
			SyncBatteryPick();
			UseAdvanced(p.Advanced);
			if (p.Name.Length > 0)
			{
				SetCurrentProfile(p.Name);
			}
			if (applyResult.MissingSoftware.Count > 0)
			{
				(string Vi, string En) g = ProfileGroup("Hồ sơ", "Profile");
				ApplyPicked(applyResult.MissingSoftware.Select((string id) => (id: id, Vi: g.Vi, En: g.En)).ToList(), new HashSet<string>(applyResult.MissingSoftware, StringComparer.OrdinalIgnoreCase), remember: false);
			}
			foreach (NewPcTask task in Tasks)
			{
				task.Touched = true;
			}
		}
		DoRefresh();
		Say("Đang đối chiếu hồ sơ \"" + p.Name + "\" với máy này…", "Checking profile \"" + p.Name + "\" against this PC…");
		for (int i = 0; i < 120; i++)
		{
			if (!Hub.NewPcTermsPending(TermsIds()))
			{
				break;
			}
			await Task.Delay(500);
		}
		if (!Alive)
		{
			return;
		}
		if (Busy)
		{
			Say("Đang chạy thiết lập — mở hồ sơ sau khi chạy xong.", "Setup is running — open the profile after it finishes.");
			return;
		}
		if (!ReviewProfile(p, r.Unattended))
		{
			Say("Đã hủy phiên hồ sơ \"" + p.Name + "\".", "Profile session \"" + p.Name + "\" cancelled.");
			return;
		}
		_profileRun = r;
		_profileStartUtc = (resume ? rs.StartedUtc : DateTime.UtcNow);
		ProfileService.ActiveJobSource = ProfilePlanLogic.JobSource(p.Name);
		ProfileRunState profileRunState = new ProfileRunState();
		profileRunState.ProfileName = p.Name;
		profileRunState.ProfilePath = r.Path ?? "";
		profileRunState.ContentSha256 = ProfileFormat.ContentSha256(p);
		profileRunState.StartedUtc = _profileStartUtc;
		profileRunState.Unattended = r.Unattended;
		profileRunState.Save(ProfileRunState.DefaultPath);
		DoRefresh();
		var (toDo, present) = ProfilePlanLogic.LoadCounts(p, Tasks);
		var (vi, en) = ProfilePlanLogic.LoadedText(p.Name, toDo, present, review: false);
		Host.GoTo(WizardStep.Review);
		if (Host.State.Step != WizardStep.Review)
		{
			ProfileSummary();
			Say(vi, en);
			return;
		}
		if (_profileAgreed)
		{
			Host.Review.Agree.IsChecked = true;
		}
		if (r.Unattended)
		{
			Host.Review.Primary.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
			if (!Busy)
			{
				ProfileSummary();
				Say(vi, en);
				return;
			}
		}
		else
		{
			var (vi2, en2) = ProfilePlanLogic.LoadedText(p.Name, toDo, present, review: true);
			Say(vi2, en2);
		}
		while (Alive && !Busy && Host.State.Step == WizardStep.Review)
		{
			await Task.Delay(500);
		}
		if (!Busy)
		{
			_profileRun = null;
			ProfileService.ActiveJobSource = null;
			return;
		}
		while (Alive && Busy)
		{
			await Task.Delay(500);
		}
		if (Alive && (object)_profileRun == r)
		{
			ProfileSummary();
		}
	}

	private static (string Vi, string En) ProfileGroup(string vi, string en)
	{
		return (Vi: vi, En: en);
	}

	private ProfileAppFacts Facts(string id)
	{
		InstallHubWindow.NewPcAppInfo newPcAppInfo = Hub.NewPcApp(id);
		if (!(newPcAppInfo == null))
		{
			return new ProfileAppFacts(newPcAppInfo.NameVi, newPcAppInfo.NameEn, newPcAppInfo.CanInstall, newPcAppInfo.HasWinget, newPcAppInfo.Direct, newPcAppInfo.Present, newPcAppInfo.HasUpdate, newPcAppInfo.Interactive, newPcAppInfo.Approved ?? "", newPcAppInfo.Installed ?? "");
		}
		return null;
	}

	private bool SettingAlreadyDone(ProfileSetting s)
	{
		NewPcTask newPcTask = Tasks.FirstOrDefault((NewPcTask x) => !x.IsGroup && string.Equals(x.Id, NewPcSystemLogic.MergedId(s.Id), StringComparison.OrdinalIgnoreCase));
		if (newPcTask == null)
		{
			return false;
		}
		if (newPcTask.Toggle && s.Options != null && s.Options.TryGetValue("want", out var value))
		{
			bool? flag = ToggleNow(newPcTask);
			if (flag.HasValue)
			{
				bool valueOrDefault = flag == true;
				return valueOrDefault == string.Equals(value?.ToString(), "on", StringComparison.OrdinalIgnoreCase);
			}
		}
		return newPcTask.State == NewPcState.Present;
	}

	private bool ReviewProfile(Profile p, bool unattended)
	{
		_profileAgreed = false;
		bool isNetworkAvailable = NetworkInterface.GetIsNetworkAvailable();
		List<ProfilePreviewRow> source = ProfilePlanLogic.Preview(p, Facts, (string id) =>
		{
			NewPcTask newPcTask2 = Tasks.FirstOrDefault((NewPcTask t) => !t.IsGroup && string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
			return (newPcTask2 == null) ? (((string, string)?)null) : new (string, string)?((newPcTask2.Vi, newPcTask2.En));
		}, isNetworkAvailable, ProfileService.DirectCached, SettingAlreadyDone);
		Window win = new Window
		{
			Owner = Hub,
			Title = L("Hồ sơ: " + p.Name, "Profile: " + p.Name),
			Width = Math.Min(760.0, Math.Max(480.0, ActualWidth - 40.0)),
			Height = Math.Min(680.0, Math.Max(400.0, ActualHeight - 40.0)),
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			ShowInTaskbar = false
		};
		ProfileUi.Style(win);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(16.0, 12.0, 16.0, 8.0)
		};
		stackPanel.Children.Add(ProfileUi.Text(L("Xem trước trên máy này", "Preview on this PC"), 16.0, bold: true));
		(string, string)? profileNote = _profileNote;
		if (profileNote.HasValue)
		{
			(string, string) valueOrDefault = profileNote.GetValueOrDefault();
			stackPanel.Children.Add(ProfileUi.Text(L(valueOrDefault.Item1, valueOrDefault.Item2), 12.5, bold: true));
		}
		_profileNote = null;
		if (!isNetworkAvailable)
		{
			stackPanel.Children.Add(ProfileUi.Text(L("Máy đang không có mạng: chỉ gói tải thẳng có sẵn trong cache bộ cài mới cài được.", "This PC is offline: only direct-download packages already in the installer cache can be installed."), 12.5, bold: true));
		}
		foreach (IGrouping<ProfilePreviewState, ProfilePreviewRow> item in from x in source
			group x by x.State into g
			orderby g.Key
			select g)
		{
			stackPanel.Children.Add(ProfileUi.Text($"{ProfileUi.StateName(item.Key)} ({item.Count()})", 13.5, bold: true));
			foreach (ProfilePreviewRow item2 in item)
			{
				string text = L(item2.ReasonVi, item2.ReasonEn);
				stackPanel.Children.Add(ProfileUi.Text("• " + L(item2.NameVi, item2.NameEn) + ((text.Length > 0) ? (" — " + text) : ""), 12.5));
			}
		}
		if (p.Office != null)
		{
			stackPanel.Children.Add(ProfileUi.Text(L(Profile.OfficeLicense.Vi + ".", Profile.OfficeLicense.En + "."), 12.5, bold: true));
		}
		List<string> list = TermsIds();
		List<(string, CheckBox)> list2 = new List<(string, CheckBox)>();
		if (list.Count > 0)
		{
			stackPanel.Children.Add(ProfileUi.Text(L("Điều khoản của phần mềm sẽ cài", "Terms of the apps to install"), 16.0, bold: true));
			stackPanel.Children.Add(ProfileUi.Text(L("Điều khoản thuộc từng nhà phát hành; tick từng gói bạn đồng ý. Gói không tick sẽ bỏ khỏi phiên này. Sau bước này phiên chạy không hỏi lại.", "Terms belong to each publisher; tick each package you accept. Unticked packages are dropped from this session. After this step the session does not ask again."), 12.0, bold: false, muted: true));
			foreach (string item3 in list)
			{
				InstallHubWindow.NewPcAppInfo newPcAppInfo = Hub.NewPcApp(item3);
				string text2 = ((newPcAppInfo == null) ? item3 : L(newPcAppInfo.NameVi, newPcAppInfo.NameEn));
				FrameworkElement frameworkElement = Hub.NewPcTermsCard(item3, null);
				if (frameworkElement != null)
				{
					stackPanel.Children.Add(frameworkElement);
				}
				CheckBox checkBox = new CheckBox
				{
					Content = L("Tôi đồng ý điều khoản của " + text2, "I accept the terms of " + text2),
					FontWeight = FontWeights.SemiBold,
					Margin = new Thickness(4.0, 4.0, 0.0, 10.0)
				};
				stackPanel.Children.Add(checkBox);
				list2.Add((item3, checkBox));
			}
		}
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(16.0, 8.0, 16.0, 12.0)
		};
		System.Windows.Controls.Button button = ProfileUi.Btn(L("Hủy", "Cancel"), main: false, null);
		button.IsCancel = true;
		System.Windows.Controls.Button element = ProfileUi.Btn(unattended ? L("Đồng ý và chạy", "Accept and run") : L("Đồng ý và xem lại", "Accept and review"), main: true, () =>
		{
			win.DialogResult = true;
		});
		stackPanel2.Children.Add(button);
		stackPanel2.Children.Add(element);
		DockPanel dockPanel = new DockPanel();
		DockPanel.SetDock(stackPanel2, Dock.Bottom);
		dockPanel.Children.Add(stackPanel2);
		dockPanel.Children.Add(new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		});
		win.Content = dockPanel;
		if (win.ShowDialog() != true)
		{
			return false;
		}
		foreach (var item4 in list2.Where(((string Id, CheckBox Cb) x) => x.Cb.IsChecked != true))
		{
			NewPcTask newPcTask = NewPcPlan.FindByPackage(wingetId: item4.Item1, tasks: Tasks);
			if (newPcTask != null)
			{
				newPcTask.Selected = false;
				newPcTask.Touched = true;
			}
		}
		_profileAgreed = list2.Any(((string Id, CheckBox Cb) x) => x.Cb.IsChecked == true);
		return true;
	}

	private void ProfileSummary()
	{
		ProfileService.PendingRun profileRun = _profileRun;
		if (profileRun == null)
		{
			return;
		}
		(string Vi, string En) tuple = NewPcRunLogic.Summary(_job);
		string item = tuple.Vi;
		string item2 = tuple.En;
		ProfilePlanLogic.JobCounts c = ProfilePlanLogic.CountJobs(InstallJobStore.Load(InstallJobStore.DefaultPath).Jobs, ProfilePlanLogic.JobSource(profileRun.Profile.Name), _profileStartUtc);
		(string Vi, string En) tuple2 = ProfilePlanLogic.JobSummary(c);
		string item3 = tuple2.Vi;
		string item4 = tuple2.En;
		bool flag = c.PendingReboot || _job.Any((NewPcTask t) => t.State == NewPcState.NeedsReboot);
		bool flag2 = NewPcRunLogic.HasPending(_job);
		if (!flag2)
		{
			ProfileRunState.Clear(ProfileRunState.DefaultPath);
		}
		ProfileService.ActiveJobSource = null;
		_profileRun = null;
		Window win = new Window
		{
			Owner = Hub,
			Title = L("Tổng kết hồ sơ: " + profileRun.Profile.Name, "Profile summary: " + profileRun.Profile.Name),
			Width = 620.0,
			SizeToContent = SizeToContent.Height,
			MaxHeight = Math.Max(400.0, ActualHeight - 40.0),
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			ShowInTaskbar = false
		};
		ProfileUi.Style(win);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(16.0, 12.0, 16.0, 8.0)
		};
		stackPanel.Children.Add(ProfileUi.Text(L("Hồ sơ " + profileRun.Profile.Name, "Profile " + profileRun.Profile.Name), 16.0, bold: true));
		stackPanel.Children.Add(ProfileUi.Text(L(item, item2), 13.0, bold: true));
		stackPanel.Children.Add(ProfileUi.Text(L(item3, item4), 12.5));
		foreach (NewPcTask item5 in _job.Where((NewPcTask t) => !NewPcRunLogic.IsDone(t.State)))
		{
			UIElementCollection children = stackPanel.Children;
			DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(4, 3);
			defaultInterpolatedStringHandler.AppendLiteral("• ");
			defaultInterpolatedStringHandler.AppendFormatted(L(item5.Vi, item5.En));
			defaultInterpolatedStringHandler.AppendLiteral(": ");
			defaultInterpolatedStringHandler.AppendFormatted(StateName(item5.State));
			string text = L(item5.ReasonVi, item5.ReasonEn);
			defaultInterpolatedStringHandler.AppendFormatted((text != null && text.Length > 0) ? (" — " + text) : "");
			children.Add(ProfileUi.Text(defaultInterpolatedStringHandler.ToStringAndClear(), 12.5));
		}
		if (flag2)
		{
			stackPanel.Children.Add(ProfileUi.Text(L("Còn mục chưa xong: mở lại hồ sơ này để chạy tiếp đúng các mục còn lại.", "Some items are not finished: reopen this profile to continue with the remaining items."), 12.5, bold: false, muted: true));
		}
		if (flag)
		{
			stackPanel.Children.Add(ProfileUi.Text(L("Cần khởi động lại để hoàn tất. CA05 không tự khởi động lại.", "A restart is needed to finish. CA05 does not restart on its own."), 12.5, bold: true));
		}
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(16.0, 8.0, 16.0, 12.0)
		};
		if (flag)
		{
			stackPanel2.Children.Add(ProfileUi.Btn(L("Khởi động lại để hoàn tất", "Restart to finish"), main: false, () =>
			{
				if (AppDialog.Show(win, L("Khởi động lại máy ngay? Hãy lưu công việc đang mở.", "Restart the PC now? Save any open work first."), win.Title, System.Windows.MessageBoxButton.YesNo, MessageBoxImage.Question) != System.Windows.MessageBoxResult.Yes)
				{
					return;
				}
				try
				{
					Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 5")
					{
						UseShellExecute = false,
						CreateNoWindow = true
					});
				}
				catch (Exception ex)
				{
					Diag.Log("Profile", "Warn", "restart", ex);
				}
			}));
		}
		System.Windows.Controls.Button button = ProfileUi.Btn(L("Đóng", "Close"), main: true, () =>
		{
			win.Close();
		});
		button.IsCancel = true;
		stackPanel2.Children.Add(button);
		DockPanel dockPanel = new DockPanel();
		DockPanel.SetDock(stackPanel2, Dock.Bottom);
		dockPanel.Children.Add(stackPanel2);
		dockPanel.Children.Add(new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		});
		win.Content = dockPanel;
		Say(item, item2);
		win.ShowDialog();
	}

	private void AttachRunner()
	{
		Host.RunFinished += () =>
		{
			_quiet = true;
			try
			{
				SyncFromItems();
			}
			finally
			{
				_quiet = false;
			}
			QueueRefresh();
		};
		Closing += (object? _, EventArgs __) =>
		{
			if (Busy)
			{
				_closing = (_stop = true);
				_abort?.Cancel();
			}
		};
		SelectionChanged += InvalidateCheckpoint;
		NewPcCheckpoint cp = NewPcCheckpoint.Load(CheckpointPath);
		if (cp == null || !cp.HasPending)
		{
			return;
		}
		Resumed = true;
		_resume = cp;
		cp.ApplyTo(Tasks);
		foreach (NewPcTask item2 in Tasks.Where((NewPcTask t) =>
		{
			if (t.Toggle && !t.IsGroup)
			{
				NewPcCheckpoint.Item item = cp.Find(t.Id);
				if (item != null)
				{
					if (NewPcRunLogic.IsDone(item.State))
					{
						return LiveMatches(t) == false;
					}
					return true;
				}
			}
			return false;
		}).ToList())
		{
			ToggleRecalc(item2);
		}
		SyncBatteryPick();
		foreach (NewPcTask task in Tasks)
		{
			task.Touched = true;
		}
		PaintAll();
		int value = Enumerable.Count(cp.Items, (NewPcCheckpoint.Item i) => NewPcRunLogic.IsDone(i.State));
		Say($"Tiếp tục kế hoạch đã duyệt: {value}/{cp.Items.Count} mục đã xong. Bấm Chạy thiết lập để chạy tiếp các mục còn lại.", $"Resuming the approved plan: {value}/{cp.Items.Count} items done. Click Run setup to continue with the rest.");
	}

	private bool? LiveMatches(NewPcTask t)
	{
		if (t != null && t.Toggle && !_toggleBlock.ContainsKey(t.Id))
		{
			bool? flag = ToggleNow(t);
			if (flag.HasValue)
			{
				bool valueOrDefault = flag == true;
				return valueOrDefault == t.WantOn;
			}
		}
		return null;
	}

	private void InvalidateCheckpoint(NewPcTask t)
	{
		if (t == null || t.IsGroup || Busy)
		{
			return;
		}
		NewPcCheckpoint resume = _resume;
		if (resume != null && resume.Invalidate(t))
		{
			_resume.Save(CheckpointPath);
		}
		if (File.Exists(CheckpointPath))
		{
			NewPcCheckpoint newPcCheckpoint = NewPcCheckpoint.Load(CheckpointPath);
			if (newPcCheckpoint != null && newPcCheckpoint.Invalidate(t))
			{
				newPcCheckpoint.Save(CheckpointPath);
			}
		}
	}

	private async Task RunWizardAsync(IReadOnlyList<PickCardItem> picked, IProgress<WizardItemState> progress, CancellationToken ct)
	{
		if (Busy)
		{
			return;
		}
		List<string> list = TermsIds();
		_consentSig = ((list.Count > 0) ? Hub.NewPcSignature(list) : "");
		foreach (NewPcTask item in Tasks.Where((NewPcTask t) => t.Selected && !t.IsGroup).Concat(from x in _bext
			select x.T into t
			where t.Selected
			select t).Distinct())
		{
			NewPcState? newPcState = NewPcRunLogic.RetryReset(item, _job.Contains(item), _swBase.TryGetValue(item.Id, out (NewPcState, string, string) value) ? new NewPcState?(value.Item1) : ((NewPcState?)null));
			if (newPcState.HasValue)
			{
				NewPcState valueOrDefault = newPcState.GetValueOrDefault();
				item.Set(valueOrDefault);
			}
		}
		_runCards.Clear();
		foreach (PickCardItem item2 in picked)
		{
			_runCards.Add(item2.Id);
		}
		_wizProgress = progress;
		try
		{
			if (!AskNetwork())
			{
				Say("Đã hủy lượt chạy: máy đang không có mạng.", "Run cancelled: this PC is offline.");
				{
					foreach (PickCardItem item3 in picked)
					{
						ReportCard(item3.Id, final: true);
					}
					return;
				}
			}
			AskAntivirus();
			using (ct.Register(() =>
			{
				Dispatcher.BeginInvoke(new Action(StopRequested));
			}))
			{
				await RunAsync(retry: false);
			}
			foreach (PickCardItem item4 in picked)
			{
				ReportCard(item4.Id, final: true);
			}
		}
		finally
		{
			_wizProgress = null;
		}
	}

	private void AskAntivirus()
	{
		_avDeclined.Clear();
		_avUnattended = false;
		List<NewPcTask> list = CurrentPlan().Where(NewPcOrder.IsRealtimeAntivirus).ToList();
		if (list.Count == 0)
		{
			return;
		}
		if (Unattended)
		{
			_avUnattended = true;
			foreach (NewPcTask item in list)
			{
				_avDeclined.Add(item.Id);
			}
			Say("Phiên tự chạy: hoãn cài phần mềm diệt virus (nó có thể chặn CA05 khi không có ai cho phép) — cài tay sau khi phiên xong.", "Unattended session: the antivirus install is postponed (it may block CA05 with nobody there to allow it) — install it yourself after the session.");
			return;
		}
		var (vi, en) = AntivirusLogic.WarnText(list.Select((NewPcTask t) => L(t.Vi, t.En)));
		var (vi2, en2) = AntivirusLogic.WarnTitle;
		if (AppDialog.Confirm(Hub, L(vi, en), L(vi2, en2), L("Tiếp tục", "Continue"), L("Huỷ", "Cancel"), MessageBoxImage.Exclamation))
		{
			return;
		}
		foreach (NewPcTask item2 in list)
		{
			_avDeclined.Add(item2.Id);
		}
	}

	private bool NeedsNetwork(NewPcTask t)
	{
		if (t == null || t.IsGroup)
		{
			return false;
		}
		if (t.Stage == NewPcStage.Office)
		{
			return true;
		}
		if (!NewPcOrder.IsInstall(t) || NewPcBrowserExt.IsChild(t) || !t.Options.TryGetValue("wingetId", out var value))
		{
			return false;
		}
		InstallHubWindow.NewPcAppInfo newPcAppInfo = Hub.NewPcApp(value);
		if ((object)newPcAppInfo != null && newPcAppInfo.Direct)
		{
			return !ProfileService.DirectCached(value);
		}
		return true;
	}

	private bool AskNetwork()
	{
		_offlineSkip.Clear();
		if (NetworkInterface.GetIsNetworkAvailable())
		{
			return true;
		}
		List<NewPcTask> list = CurrentPlan().Where(NeedsNetwork).ToList();
		if (list.Count == 0)
		{
			return true;
		}
		if (!Unattended)
		{
			string value = string.Join(", ", from t in list.Take(4)
				select L(t.Vi, t.En)) + ((list.Count > 4) ? ", …" : "");
			if (!AppDialog.Confirm(Hub, L($"Máy đang không có mạng. {list.Count} mục cần tải từ mạng ({value}) sẽ được hoãn ở lượt này; các mục còn lại vẫn chạy.\n\nKết nối mạng rồi bấm Thử lại để chạy các mục bị hoãn.", $"This PC is offline. {list.Count} items that need to download ({value}) will be postponed in this run; the rest still run.\n\nConnect to a network, then press Retry to run the postponed items."), L("Không có mạng", "No network"), L("Chạy phần không cần mạng", "Run the offline part"), L("Huỷ", "Cancel"), MessageBoxImage.Exclamation))
			{
				return false;
			}
		}
		foreach (NewPcTask item in list)
		{
			_offlineSkip.Add(item.Id);
		}
		Say($"Không có mạng: hoãn {list.Count} mục cần tải, chạy các mục còn lại.", $"Offline: {list.Count} items that need to download are postponed, running the rest.");
		return true;
	}

	private void ReportTask(NewPcTask t)
	{
		if (t != null && _wizProgress != null)
		{
			ReportCard(CardIdOf(t), final: false);
		}
	}

	private void ReportCard(string cardId, bool final)
	{
		if (_wizProgress == null || !_runCards.Contains(cardId))
		{
			return;
		}
		List<NewPcTask> list = CardTasks(cardId);
		if (list.Count == 0)
		{
			return;
		}
		if (list.All((NewPcTask t) => _doneBefore.Contains(t.Id)) && NewPcRunLogic.AllDone(list))
		{
			_wizProgress.Report(new WizardItemState(cardId, WizardItemKind.Skipped, L("Đã có, bỏ qua", "Already there, skipped")));
			return;
		}
		WizardItemKind kind = NewPcRunLogic.CardKind(list.Select(KindOf).ToList());
		bool flag = final;
		if (flag)
		{
			WizardItemKind wizardItemKind = kind;
			bool flag2 = (uint)wizardItemKind <= 1u;
			flag = flag2;
		}
		if (!flag)
		{
			NewPcTask newPcTask = ((list.Count == 1) ? list[0] : (list.FirstOrDefault((NewPcTask t) => t.State == NewPcState.Running) ?? list.FirstOrDefault((NewPcTask t) => KindOf(t) == kind)));
			string text;
			if (newPcTask == null)
			{
				text = "";
			}
			else
			{
				text = ((list.Count == 1) ? StatusText(newPcTask) : (L(newPcTask.Vi, newPcTask.En) + " · " + StatusText(newPcTask)));
			}
			_wizProgress.Report(new WizardItemState(cardId, kind, text));
		}
	}

	private List<NewPcTask> CardTasks(string cardId)
	{
		List<NewPcTask> list = _job.Where((NewPcTask t) => CardIdOf(t) == cardId).ToList();
		if (list.Count == 0 && _items.TryGetValue(cardId, out var value))
		{
			List<NewPcTask> list2 = TasksOf(value).ToList();
			list = list2.Where((NewPcTask t) => t.Selected).ToList();
			if (list.Count == 0 && list2.Count > 0)
			{
				list.Add(list2[0]);
			}
		}
		return list;
	}

	private (string Vi, string En) RunSummary()
	{
		if (_wizProgress == null || _runCards.Count == 0)
		{
			return NewPcRunLogic.Summary(_job);
		}
		return NewPcRunLogic.CardSummary(NewPcRunLogic.TallyCards(((IEnumerable<string>)_runCards).Select((Func<string, IReadOnlyCollection<NewPcTask>>)((string id) => CardTasks(id))), _cancelled, _doneBefore, _stop), _job.Count > 0 && NewPcWording.KindOf(_job) == NewPcPlanKind.Apply);
	}

	private WizardItemKind KindOf(NewPcTask t)
	{
		return NewPcRunLogic.CardKindOf(t, _cancelled);
	}

	private void StopRequested()
	{
		if (!Busy)
		{
			return;
		}
		_stop = true;
		_dlCts?.Cancel();
		try
		{
			_officeStop?.Cancel();
		}
		catch (ObjectDisposedException)
		{
		}
		Say("Đang dừng: mục đang chạy sẽ chạy xong, các mục chưa bắt đầu sẽ bị hủy.", "Stopping: the running item will finish, items not yet started will be cancelled.");
		NewPcTask currentTask = CurrentTask;
		string text = RunningInstallId();
		if (currentTask != null && text != null)
		{
			string text2 = L(currentTask.Vi, currentTask.En);
			if (AppDialog.Show(Hub, L(text2 + " vẫn đang cài. Kết thúc trình cài ngay (cả các tiến trình con) để dừng hẳn?\n\nChọn Không để chờ mục này chạy xong rồi mới dừng.", text2 + " is still installing. End the installer now (and its child processes) to stop right away?\n\nChoose No to let this item finish first."), Title, System.Windows.MessageBoxButton.YesNo, MessageBoxImage.Question, System.Windows.MessageBoxResult.No) == System.Windows.MessageBoxResult.Yes)
			{
				EndRunningInstaller();
			}
			else
			{
				Say("Đang dừng: chờ " + text2 + " cài xong. Nếu trình cài đứng yên, bấm “Kết thúc trình cài”.", "Stopping: waiting for " + text2 + " to finish. If the installer is stuck, press “End installer”.");
			}
		}
	}

	private string RunningInstallId()
	{
		NewPcTask currentTask = CurrentTask;
		if (currentTask == null || !currentTask.Options.TryGetValue("wingetId", out var value) || !Hub.NewPcInstalling(value))
		{
			return null;
		}
		return value;
	}

	private void EndRunningInstaller()
	{
		NewPcTask currentTask = CurrentTask;
		string text = RunningInstallId();
		if (currentTask != null && text != null && Hub.NewPcEndInstaller(text))
		{
			Say("Đang kết thúc trình cài của " + currentTask.Vi + "…", "Ending the installer of " + currentTask.En + "…");
			PaintStuck();
		}
	}

	private Border StuckBanner()
	{
		(string Vi, string En) dialogHintTitle = HubListLogic.DialogHintTitle;
		string item = dialogHintTitle.Vi;
		string item2 = dialogHintTitle.En;
		(string Vi, string En) tuple = HubListLogic.DialogHintBody(ElevationService.IsElevated);
		string item3 = tuple.Vi;
		string item4 = tuple.En;
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = L(item, item2),
			FontWeight = FontWeights.SemiBold,
			FontSize = 13.5,
			TextWrapping = TextWrapping.Wrap
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = L(item3 + " Không thấy hộp thoại nào thì bấm “Kết thúc trình cài” để chuyển sang mục tiếp theo.", item4 + " If there is no dialog, press “End installer” to move on to the next item."),
			FontSize = 13.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		});
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Kết thúc trình cài", "End installer"),
			Padding = new Thickness(12.0, 4.0, 12.0, 5.0),
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			ToolTip = L("Kết thúc trình cài này (cả các tiến trình con). Mục được ghi Đã dừng, còn Thử lại được.", "End this installer (and its child processes). The item is marked Stopped and can be retried.")
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		button.Click += (object _, RoutedEventArgs __) =>
		{
			EndRunningInstaller();
		};
		stackPanel.Children.Add(button);
		Border border = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(12.0, 10.0, 12.0, 12.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(24.0, 0.0, 24.0, 12.0),
			Child = stackPanel,
			Visibility = Visibility.Collapsed
		};
		border.SetResourceReference(Border.BackgroundProperty, "WarnBgBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "WarnBrush");
		return _stuckBanner = border;
	}

	private void StartWatch()
	{
		_watchTick?.Stop();
		_watchTick = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1L)
		};
		_watchTick.Tick += (object? _, EventArgs __) =>
		{
			PaintStuck();
		};
		_watchTick.Start();
	}

	private void StopWatch()
	{
		_watchTick?.Stop();
		_watchTick = null;
		PaintStuck();
	}

	private void PaintStuck()
	{
		if (_stuckBanner == null)
		{
			return;
		}
		int num;
		if (Busy)
		{
			string text = RunningInstallId();
			if (text != null && Hub.NewPcDialogHint(text))
			{
				num = 0;
				goto IL_0030;
			}
		}
		num = 2;
		goto IL_0030;
		IL_0030:
		Visibility visibility = (Visibility)num;
		if (_stuckBanner.Visibility != visibility)
		{
			_stuckBanner.Visibility = visibility;
		}
	}

	private async Task RunAsync(bool retry)
	{
		if (Busy)
		{
			return;
		}
		AppTelemetryService.TrackFeature(retry ? "newpc.retry" : "newpc.run");
		List<NewPcTask> plan;
		if (retry)
		{
			List<NewPcTask> list = NewPcRunLogic.RetryCandidates(_job, _cancelled);
			foreach (NewPcTask item2 in list.Where((NewPcTask t) => t.State == NewPcState.Skipped))
			{
				item2.Set(NewPcState.Pending);
			}
			plan = PlanOrder(list);
		}
		else
		{
			if (_resume != null)
			{
				foreach (NewPcTask item3 in Tasks.Where((NewPcTask t) => t.Selected && !t.IsGroup))
				{
					NewPcCheckpoint.Item item = _resume.Find(item3.Id);
					if (item == null || !NewPcRunLogic.IsDone(item.State))
					{
						continue;
					}
					if (NewPcRunLogic.KeepDoneFromCheckpoint(item3, item, item3.Toggle ? LiveMatches(item3) : new bool?(true)))
					{
						item3.Set(item.State, item.ReasonVi, item.ReasonEn);
					}
					else if (item3.Toggle)
					{
						ToggleRecalc(item3);
						if (item3.State == NewPcState.Success)
						{
							item3.Set(NewPcState.Pending);
						}
					}
				}
				_resume = null;
			}
			EnforcePowerRule();
			_job = (from g in Tasks.Where((NewPcTask t) => t.Selected && !t.IsGroup).GroupBy((NewPcTask t) => t.Id, StringComparer.OrdinalIgnoreCase)
				select g.First()).ToList();
			plan = PlanOrder(_job);
		}
		if (plan.Count == 0)
		{
			return;
		}
		_doneBefore = NewPcRunLogic.DoneBefore(_job, plan);
		foreach (string id in _runCards.ToList())
		{
			List<NewPcTask> list2 = _job.Where((NewPcTask t) => CardIdOf(t) == id).ToList();
			if (list2 != null && list2.Count > 0 && list2.All((NewPcTask t) => _doneBefore.Contains(t.Id)))
			{
				ReportCard(id, final: false);
			}
		}
		_cancelled.Clear();
		_stop = false;
		_abort = new CancellationTokenSource();
		SetBusy(busy: true);
		StartWatch();
		try
		{
			NewPcCheckpoint newPcCheckpoint = NewPcCheckpoint.From(_job);
			newPcCheckpoint.Save(CheckpointPath);
			Progress<string> log = new Progress<string>((string s) =>
			{
				if (!string.IsNullOrWhiteSpace(s))
				{
					Say(s, s);
				}
			});
			foreach (NewPcTask item4 in plan)
			{
				newPcCheckpoint.RestoreApproved(item4);
			}
			RunStartedUtc = DateTime.UtcNow;
			_runSw.Restart();
			CurrentTask = null;
			StepIndex = 0;
			StepTotal = plan.Count;
			RebootPendingWarn = plan.Any((NewPcTask t) => t.Stage == NewPcStage.Runtime) && WindowsInstallEnvironment.RebootPendingNow();
			if (RebootPendingWarn)
			{
				var (vi, en) = InstallWatchText.RebootPending;
				Say(vi, en);
			}
			await DownloadFirstAsync(plan);
			IReadOnlyList<INewPcExecutor> executors = ((_offlineSkip.Count > 0) ? new INewPcExecutor[1]
			{
				new OfflineSkipExecutor(_offlineSkip)
			}.Concat(Executors).ToList() : Executors);
			await NewPcRunLogic.RunPlanAsync(plan, _job, executors, () => _stop, () => _closing, _cancelled, (NewPcTask t, int n, int total) =>
			{
				CurrentTask = t;
				StepIndex = n;
				StepTotal = total;
				Paint(t);
				Say($"Đang chạy {n}/{total}: {t.Vi}", $"Running {n}/{total}: {t.En}");
				Changed();
			}, (NewPcTask t) =>
			{
				Paint(t);
				NewPcCheckpoint.From(_job, _cancelled).Save(CheckpointPath);
				Changed();
			}, log, _abort.Token, _rules.ToList());
			await VerifyPowerFinalAsync();
		}
		catch (Exception ex)
		{
			Diag.Log("NewPc", "Error", "run", ex);
			foreach (NewPcTask item5 in _job.Where((NewPcTask t) => t.State == NewPcState.Running))
			{
				NewPcResult newPcResult = NewPcRunLogic.FromException(ex);
				item5.Set(newPcResult.State, newPcResult.ReasonVi, newPcResult.ReasonEn);
			}
		}
		finally
		{
			_dlCts?.Dispose();
			_dlCts = null;
			_abort.Dispose();
			_abort = null;
			_offlineSkip.Clear();
			CurrentTask = null;
			Hub.NewPcFlow = null;
			SetBusy(busy: false);
			StopWatch();
			try
			{
				Finish();
			}
			catch (Exception ex2)
			{
				Diag.Silent("NewPc.finish", ex2);
			}
			finally
			{
				Changed(ended: true);
			}
		}
	}

	private async Task DownloadFirstAsync(List<NewPcTask> plan)
	{
		DownloadFirstPlan downloadFirstPlan = (Flow = new DownloadFirstPlan());
		DownloadFirstPlan flow = downloadFirstPlan;
		Dictionary<string, NewPcTask> byId = new Dictionary<string, NewPcTask>(StringComparer.OrdinalIgnoreCase);
		foreach (NewPcTask item in plan.Where((NewPcTask t) => t.Options.ContainsKey("wingetId") && !_offlineSkip.Contains(t.Id)))
		{
			string text = item.Options["wingetId"];
			if (!byId.ContainsKey(text))
			{
				byId[text] = item;
				InstallHubWindow.NewPcAppInfo newPcAppInfo = Hub.NewPcApp(text);
				flow.Add(text, L(item.Vi, item.En), ((object)newPcAppInfo == null || !newPcAppInfo.Direct) ? FlowKind.Winget : FlowKind.Direct);
			}
		}
		Hub.NewPcFlow = flow;
		Changed();
		if (flow.DownloadTotal > 0)
		{
			Say("Đang tải trước các bộ cài — tải hết rồi mới cài lần lượt.", "Downloading the installers first — everything downloads, then installs one by one.");
		}
		await DownloadFirstPlan.DownloadAllAsync(flow, (FlowItem fi, CancellationToken ct) => Hub.NewPcDownloadAsync(fi.Id, ct), (FlowItem fi) =>
		{
			if (fi.Status == FlowStatus.DownloadFailed && byId.TryGetValue(fi.Id, out var value))
			{
				InstallHubWindow.NewPcAppInfo newPcAppInfo2 = Hub.NewPcApp(fi.Id);
				if ((object)newPcAppInfo2 != null && newPcAppInfo2.HasNext)
				{
					Say(value.Vi + ": tải thẳng lỗi (" + fi.ReasonVi + ") — lúc cài sẽ thử bản dự phòng qua winget.", value.En + ": direct download failed (" + fi.ReasonEn + ") — the install step will try the winget fallback.");
				}
				else
				{
					value.Set(NewPcState.Failed, "tải lỗi: " + fi.ReasonVi, "download failed: " + fi.ReasonEn);
					plan.Remove(value);
					Paint(value);
				}
			}
			Changed();
		}, (_dlCts = CancellationTokenSource.CreateLinkedTokenSource(_abort.Token)).Token);
		_dlCts.Dispose();
		_dlCts = null;
		if (flow.Phase == FlowPhase.Done && flow.Items.Any((FlowItem i) => i.Status == FlowStatus.Cancelled))
		{
			_stop = true;
		}
	}

	private void Changed(bool ended = false)
	{
		RunChanged?.Invoke();
		UpdatePlanView(BuildPlanView(ended));
	}

	private NewPcPlanView BuildPlanView(bool ended)
	{
		DownloadFirstPlan flow = Flow;
		NewPcPlanView newPcPlanView = NewPcPlanGroups.FromTasks(_job, !ended, ended, _runSw.Elapsed, _doneBefore, _cancelled);
		List<NewPcTask> tasks = (from g in _job.Where((NewPcTask t) => t.Selected && !t.IsGroup).GroupBy((NewPcTask t) => t.Id, StringComparer.OrdinalIgnoreCase)
			select g.First()).ToList();
		tasks = NewPcOrder.Auto(tasks);
		List<NewPcPlanItem> items = newPcPlanView.Items.Select((NewPcPlanItem it, int i) =>
		{
			FlowItem flowItem = ((flow != null && tasks[i].Options.TryGetValue("wingetId", out var value)) ? flow.Find(value) : null);
			if (flowItem != null && flowItem.Status == FlowStatus.DownloadFailed)
			{
				return it with
				{
					FailedDownload = true
				};
			}
			return (flowItem != null && flowItem.Status == FlowStatus.Downloading && it.Status == NewPcPlanStatus.Waiting) ? it with
			{
				Status = NewPcPlanStatus.Downloading
			} : it;
		}).ToList();
		NewPcTask currentTask = CurrentTask;
		return new NewPcPlanView(items)
		{
			Running = newPcPlanView.Running,
			SessionEnded = newPcPlanView.SessionEnded,
			Elapsed = newPcPlanView.Elapsed,
			Stopped = (newPcPlanView.SessionEnded && _stop),
			DownloadDone = (flow?.DownloadDone ?? 0),
			DownloadTotal = (flow?.DownloadTotal ?? 0),
			DownloadFailed = (flow?.DownloadFailed ?? 0),
			InstallDone = newPcPlanView.InstallDone,
			InstallTotal = newPcPlanView.InstallTotal,
			Step = ((currentTask != null) ? StepIndex : newPcPlanView.Step),
			StepTotal = ((currentTask != null) ? StepTotal : newPcPlanView.StepTotal),
			CurrentVi = (currentTask?.Vi ?? newPcPlanView.CurrentVi),
			CurrentEn = (currentTask?.En ?? newPcPlanView.CurrentEn)
		};
	}

	private void Finish()
	{
		PaintAll();
		var (text, text2) = RunSummary();
		if (_job.Any((NewPcTask t) => t.State == NewPcState.NeedsReboot))
		{
			Say(text + ". Hãy tự khởi động lại máy rồi mở lại Thiết lập máy mới để chạy tiếp các mục còn lại.", text2 + ". Restart the PC yourself, then reopen New PC Setup to continue with the remaining items.");
		}
		else
		{
			Say(text, text2);
		}
		_summaryShown = true;
		List<string> list = NewPcSystemLogic.ForgetAfterRun(_job);
		if (list.Count > 0 && _remember != null)
		{
			foreach (string item in list)
			{
				_remember.Remove(item);
			}
			Prefs?.Set("newpc.selected", _remember.OrderBy((string x) => x, StringComparer.Ordinal).ToList());
			Prefs?.Set(OptKey("battery"), new Dictionary<string, string> { ["mode"] = list[0] });
		}
		if (NewPcRunLogic.HasPending(_job, _cancelled))
		{
			NewPcCheckpoint.From(_job, _cancelled).Save(CheckpointPath);
		}
		else
		{
			NewPcCheckpoint.Clear(CheckpointPath);
		}
		if (_profileRun == null)
		{
			ProfileRunState.Clear(ProfileRunState.DefaultPath);
		}
		InventoryService.Invalidate();
		DetectVcAsync(afterSession: true);
	}

	private static (string Id, string Name, string Vi, string En) A(string id, string name, string vi, string en)
	{
		return (Id: id, Name: name, Vi: vi, En: en);
	}

	private static (string Vi, string En, string[] Ids) G(string vi, string en, params string[] ids)
	{
		return (Vi: vi, En: en, Ids: ids);
	}

	private static (NewPcState S, string Vi, string En) Base(NewPcState s, string vi = "", string en = "")
	{
		return (S: s, Vi: vi, En: en);
	}

	private static NewPcTask SwTask(string id, string vi, string en, string subVi, string subEn, string iconKey, NewPcStage stage, int order, bool def, string parentId = "", bool isGroup = false)
	{
		return new NewPcTask
		{
			Id = id,
			Vi = vi,
			En = en,
			SubVi = subVi,
			SubEn = subEn,
			IconKey = iconKey,
			Tab = ((stage == NewPcStage.Runtime) ? NewPcTab.Components : NewPcTab.Software),
			Stage = stage,
			Order = order,
			DefaultSelected = def,
			ParentId = parentId,
			IsGroup = isGroup
		};
	}

	private void Add(NewPcTask t)
	{
		if (t != null && !Tasks.Contains(t))
		{
			Tasks.Add(t);
			NewPcTab tab = t.Tab;
			bool flag = ((tab == NewPcTab.Software || tab == NewPcTab.Components) ? true : false);
			if (flag && !_sw.Contains(t))
			{
				_sw.Add(t);
			}
		}
	}

	private void BuildSoftware()
	{
		Executors.Add(new HubAppExecutor(this));
		Executors.Add(new NetFxExecutor());
		int num = 100;
		(string, string, string, string)[] basicApps = BasicApps;
		for (int i = 0; i < basicApps.Length; i++)
		{
			(string, string, string, string) tuple = basicApps[i];
			Add(AppTask(tuple.Item1, tuple.Item3, tuple.Item4, NewPcStage.App, num++, basic: true, tuple.Item2));
		}
		num = 200;
		(string, string, string[])[] optionalGroups = OptionalGroups;
		for (int i = 0; i < optionalGroups.Length; i++)
		{
			(string, string, string[]) tuple2 = optionalGroups[i];
			string[] item = tuple2.Item3;
			foreach (string id in item)
			{
				Add(AppTask(id, tuple2.Item1, tuple2.Item2, NewPcStage.App, num++, basic: false, null));
			}
		}
		List<string> list = null;
		try
		{
			list = Prefs?.Get<List<string>>("newpc.extra_apps");
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.prefs.extra", ex);
		}
		(string, string) pickedGroup = PickedGroup;
		foreach (string item2 in list ?? new List<string>())
		{
			if (NewPcPlan.FindByPackage(_sw, item2) == null)
			{
				Add(AppTask(item2, pickedGroup.Item1, pickedGroup.Item2, NewPcStage.App, _pickOrder++, basic: false, null));
			}
		}
	}

	private void BuildComponents()
	{
		Add(NetFx48Task());
		Add(NetFx35Task(out _net35Path));
		BuildVcGroup();
		int num = 300;
		foreach (NewPcRuntime item in NewPcRuntimes.Visible((string id) => Hub.NewPcApp(id) != null, NewPcRuntimes.HasNvidiaGpu()))
		{
			InstallHubWindow.NewPcAppInfo newPcAppInfo = Hub.NewPcApp(item.WingetId);
			(string, string) tuple = NewPcRuntimes.Describe(item, newPcAppInfo?.DescVi, newPcAppInfo?.DescEn);
			NewPcTask newPcTask = AppTask(item.WingetId, item.Vi, item.En, NewPcStage.Runtime, num++, basic: false, null, item.Default);
			if (newPcTask != null)
			{
				(newPcTask.ImpactVi, newPcTask.ImpactEn) = tuple;
				if (item.WingetId == "Microsoft.DirectX")
				{
					ClassifyDirectX(newPcTask);
				}
				Add(newPcTask);
			}
		}
		DetectVcAsync();
	}

	private void NetFxOptions(StackPanel body, NewPcTask t)
	{
		body.Children.Add(Note(StatusText(t), 13.0));
		if (t.Id == "netfx48")
		{
			body.Children.Add(LinkButton(L("Trang Microsoft", "Microsoft page"), () =>
			{
				OpenUrl("https://dotnet.microsoft.com/download/dotnet-framework/net48");
			}));
		}
		else if (_net35Path == NetFx35Path.WindowsFeature)
		{
			body.Children.Add(LinkButton(L("Mở Tính năng Windows", "Open Windows Features"), OpenWindowsFeatures));
		}
		else if (_net35Path == NetFx35Path.StandaloneInstaller)
		{
			body.Children.Add(LinkButton(L("Trang Microsoft", "Microsoft page"), () =>
			{
				OpenUrl("https://learn.microsoft.com/en-us/dotnet/framework/install/dotnet-35-windows-11");
			}));
		}
	}

	private IReadOnlyList<(string Id, string CategoryVi, string CategoryEn)> CatalogList()
	{
		try
		{
			IReadOnlyList<(string, string, string)> readOnlyList = CatalogEntries?.Invoke();
			if (readOnlyList != null && readOnlyList.Count > 0)
			{
				return readOnlyList;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.catalog", ex);
		}
		return BasicApps.Select(((string Id, string Name, string Vi, string En) b) => (Id: b.Id, Vi: b.Vi, En: b.En)).Concat(OptionalGroups.SelectMany(((string Vi, string En, string[] Ids) g) => g.Ids.Select((string id) => (id: id, Vi: g.Vi, En: g.En)))).Concat(NewPcRuntimes.All.Select((NewPcRuntime r) => (WingetId: r.WingetId, "Thành phần chạy ứng dụng", "Runtimes")))
			.ToList();
	}

	private void ApplyPicked(IReadOnlyList<(string Id, string CategoryVi, string CategoryEn)> entries, ISet<string> picked, bool remember = true)
	{
		if (_extra == null)
		{
			try
			{
				_extra = new HashSet<string>(Prefs?.Get<List<string>>("newpc.extra_apps") ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
			}
			catch (Exception ex)
			{
				Diag.Silent("NewPc.prefs.extra", ex);
				_extra = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			}
		}
		foreach (var entry in entries)
		{
			NewPcTask newPcTask = NewPcPlan.FindByPackage(_sw, entry.Id);
			bool flag = picked.Contains(entry.Id);
			if (newPcTask == null)
			{
				if (!flag)
				{
					continue;
				}
				NewPcTask newPcTask2 = AppTask(entry.Id, entry.CategoryVi, entry.CategoryEn, NewPcStage.App, _pickOrder++, basic: false, null);
				if (newPcTask2 != null)
				{
					newPcTask2.Selected = newPcTask2.Plannable;
					bool touched = (newPcTask2.DefaultsApplied = true);
					newPcTask2.Touched = touched;
					Add(newPcTask2);
					if (remember)
					{
						_extra.Add(entry.Id);
						Remember(newPcTask2);
					}
				}
			}
			else
			{
				if (newPcTask.Selected == (flag && newPcTask.Plannable) || !newPcTask.Options.ContainsKey("wingetId"))
				{
					continue;
				}
				newPcTask.Selected = flag && newPcTask.Plannable;
				newPcTask.Touched = true;
				if (remember)
				{
					if (!flag)
					{
						_extra.Remove(entry.Id);
					}
					Remember(newPcTask);
				}
			}
		}
		if (remember)
		{
			Prefs?.Set("newpc.extra_apps", _extra.OrderBy((string x) => x, StringComparer.Ordinal).ToList());
		}
		QueueRefresh();
	}

	private static int? ReadHklm64Int(string path, string name)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey(path, writable: false);
			return (registryKey2?.GetValue(name) is int value) ? new int?(value) : ((int?)null);
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.netfx", ex);
			return null;
		}
	}

	private static int? Release48()
	{
		return ReadHklm64Int("SOFTWARE\\Microsoft\\NET Framework Setup\\NDP\\v4\\Full", "Release");
	}

	private static int? Install35()
	{
		return ReadHklm64Int("SOFTWARE\\Microsoft\\NET Framework Setup\\NDP\\v3.5", "Install");
	}

	private NewPcTask NetFx48Task()
	{
		NewPcTask newPcTask = SwTask("netfx48", ".NET Framework 4.8 trở lên", ".NET Framework 4.8 or later", "Microsoft · thành phần Windows (4.8.1 cũng đáp ứng)", "Microsoft · Windows component (4.8.1 also counts)", "netfx", NewPcStage.Runtime, 0, def: true);
		Classify48(newPcTask);
		InstallHubWindow.NewPcAppInfo newPcAppInfo = Hub.NewPcApp("Microsoft.DotNet.Framework.Runtime");
		bool catalogInstallable = newPcAppInfo != null && newPcAppInfo.CanInstall && (newPcAppInfo.Direct || newPcAppInfo.HasWinget);
		if (NetFxDetectLogic.Install48ViaHub(Release48(), catalogInstallable))
		{
			newPcTask.Approved = newPcAppInfo.Approved ?? "";
			newPcTask.Options["wingetId"] = "Microsoft.DotNet.Framework.Runtime";
			(NewPcState, string, string) b = BaseState(newPcAppInfo);
			if (b.Item1 == NewPcState.Present)
			{
				b = Base(NewPcState.Pending);
			}
			SetBase(newPcTask, b);
		}
		return newPcTask;
	}

	private static void Classify48(NewPcTask t)
	{
		int? release = Release48();
		t.Installed = NetFxDetectLogic.VersionName(release);
		if (NetFxDetectLogic.Classify48(release) == NewPcState.Present)
		{
			t.Set(NewPcState.Present);
		}
		else
		{
			t.Set(NewPcState.NeedsAction, "chưa có 4.8 — cài bằng bộ cài Microsoft trên trang chính thức", "4.8 is missing — install it with Microsoft's installer from the official page");
		}
	}

	private static NewPcTask NetFx35Task(out NetFx35Path path)
	{
		NewPcTask newPcTask = SwTask("netfx35", ".NET Framework 3.5", ".NET Framework 3.5", "Microsoft · gồm 2.0 và 3.0, cho phần mềm cũ", "Microsoft · includes 2.0 and 3.0, for older apps", "netfx", NewPcStage.Runtime, 1, def: true);
		path = Classify35(newPcTask);
		return newPcTask;
	}

	private static NetFx35Path Classify35(NewPcTask t)
	{
		NetFx35Path netFx35Path = NetFxDetectLogic.Classify35(Install35(), Environment.OSVersion.Version.Build);
		switch (netFx35Path)
		{
		case NetFx35Path.Present:
			t.Installed = "3.5";
			t.Set(NewPcState.Present);
			break;
		case NetFx35Path.WindowsFeature:
			t.Set(NewPcState.NeedsAction, "bật trong Tính năng Windows (Windows Update / nguồn sources\\sxs)", "turn it on in Windows Features (Windows Update / sources\\sxs)");
			break;
		default:
			t.Set(NewPcState.NeedsAction, "Microsoft chuyển sang bộ cài độc lập", "Microsoft moved it to a standalone installer");
			break;
		}
		return netFx35Path;
	}

	private void ClassifyDirectX(NewPcTask t)
	{
		bool flag = !_swBase.TryGetValue(t.Id, out (NewPcState, string, string) value);
		if (!flag)
		{
			NewPcState item = value.Item1;
			bool flag2 = (uint)item <= 2u;
			flag = !flag2;
		}
		if (!flag)
		{
			SetBase(t, NewPcRuntimes.DirectXPresentNow() ? Base(NewPcState.Present) : Base(NewPcState.Pending, value.Item2, value.Item3));
		}
	}

	private void BuildVcGroup()
	{
		NewPcTask newPcTask = SwTask("vc", "Visual C++ Redistributable 2005–2026", "Visual C++ Redistributable 2005–2026", "Microsoft · v14 mới nhất + các dòng cũ, theo kiến trúc máy", "Microsoft · latest v14 + older lines, by PC architecture", "vcredist", NewPcStage.Runtime, 10, def: true, "", isGroup: true);
		Add(newPcTask);
		foreach (VcChild item in VcRedistPlan.ChildrenFor(SoftwareCenterService.MachineArch, (string id) => Hub.NewPcApp(id) != null))
		{
			InstallHubWindow.NewPcAppInfo newPcAppInfo = Hub.NewPcApp(item.WingetId);
			NewPcTask newPcTask2 = SwTask(item.TaskId, "Visual C++ " + item.LabelVi + " · " + item.ArchName, "Visual C++ " + item.LabelEn + " · " + item.ArchName, item.Legacy ? "Phiên bản cũ, đã hết hỗ trợ" : "Microsoft · runtime C++ dùng chung cho 2015–2026", item.Legacy ? "Older version, no longer supported" : "Microsoft · shared C++ runtime for 2015–2026", "vcredist", NewPcStage.Runtime, 11 + item.Order, def: true, "vc");
			newPcTask2.Approved = newPcAppInfo?.Approved ?? "";
			if (newPcAppInfo == null)
			{
				newPcTask2.Set(NewPcState.Unsupported, "CA05 chưa có bản cài cho phần mềm này", "CA05 has no installer for this app yet");
			}
			else
			{
				newPcTask2.Options["wingetId"] = item.WingetId;
				_swBase[newPcTask2.Id] = BaseState(newPcAppInfo);
				newPcTask2.Set(NewPcState.Waiting, "đang kiểm tra gói đã cài…", "checking installed packages…");
			}
			_vc.Add((item, newPcTask2));
			Add(newPcTask2);
		}
		if (_vc.Count == 0)
		{
			newPcTask.Set(NewPcState.Unsupported, "không rõ kiến trúc máy", "unknown PC architecture");
		}
	}

	private void VcOptions(StackPanel body)
	{
		body.Children.Add(Note(L("Chọn từng bản Visual C++ sẽ cài trên máy này (theo kiến trúc máy).", "Pick each Visual C++ version to install on this PC (by PC architecture).")));
		foreach (var item2 in _vc)
		{
			NewPcTask item = item2.T;
			NewPcTask k = item;
			CheckBox cb = new CheckBox
			{
				IsChecked = k.Selected,
				IsEnabled = (!Busy && (k.Plannable || k.Selected)),
				Margin = new Thickness(0.0, 4.0, 0.0, 2.0)
			};
			StackPanel stackPanel = new StackPanel();
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = L(k.Vi, k.En),
				FontWeight = FontWeights.SemiBold,
				TextWrapping = TextWrapping.Wrap
			});
			string text = StatusText(k);
			string text2 = ((k.Installed.Length > 0) ? k.Installed : k.Approved);
			stackPanel.Children.Add(Note((text2.Length > 0 && text.Length > 0) ? (text + " · " + text2) : (text + text2), 12.0));
			cb.Content = stackPanel;
			AutomationProperties.SetName(cb, L(k.Vi, k.En));
			cb.Click += (object _, RoutedEventArgs __) =>
			{
				if (Busy)
				{
					cb.IsChecked = k.Selected;
				}
				else
				{
					k.Selected = cb.IsChecked == true;
					k.Touched = true;
					Remember(k);
					SelectionChanged?.Invoke(k);
					QueueRefresh();
				}
			};
			body.Children.Add(cb);
		}
	}

	private async Task DetectVcAsync(bool afterSession = false)
	{
		SoftwareInventory inv = null;
		try
		{
			inv = await Task.Run((Func<SoftwareInventory>)InventoryService.Get);
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.vcinv", ex);
		}
		if (Busy)
		{
			return;
		}
		foreach (var item3 in _vc.Where(((VcChild C, NewPcTask T) x) => x.T.Options.ContainsKey("wingetId")))
		{
			VcChild item = item3.C;
			NewPcTask item2 = item3.T;
			InstallHubWindow.NewPcAppInfo newPcAppInfo = Hub.NewPcApp(item.WingetId);
			(NewPcState, string, string) tuple = ((newPcAppInfo == null) ? Base(NewPcState.Unsupported, "CA05 chưa có bản cài cho phần mềm này", "CA05 has no installer for this app yet") : BaseState(newPcAppInfo));
			string text = ((inv?.ReadOk ?? false) ? VcRedistPlan.InstalledVersion(item, inv) : null);
			if (text == null)
			{
				string text2 = newPcAppInfo?.Installed;
				if (text2 != null && text2.Length > 0 && text2 != "?")
				{
					text = text2;
				}
			}
			item2.Installed = text ?? "";
			NewPcState newPcState;
			(newPcState, _, _) = tuple;
			if ((uint)newPcState <= 2u)
			{
				NewPcState newPcState2 = VcRedistPlan.Classify(text, item2.Approved);
				if (newPcState2 == NewPcState.Pending && (object)newPcAppInfo != null && newPcAppInfo.Present)
				{
					newPcState2 = NewPcState.Present;
				}
				tuple = (newPcState2, "", "");
			}
			newPcState = item2.State;
			bool flag = (uint)(newPcState - 4) <= 1u;
			bool flag2 = flag;
			if (!flag2)
			{
				bool flag3 = afterSession && _job.Contains(item2);
				if (flag3)
				{
					NewPcState state = item2.State;
					bool flag4 = ((state == NewPcState.Pending || state == NewPcState.UpdateAvailable || state == NewPcState.Waiting) ? true : false);
					flag3 = !flag4;
				}
				flag2 = flag3;
			}
			if (flag2)
			{
				_swBase[item2.Id] = tuple;
			}
			else
			{
				SetBase(item2, tuple);
			}
		}
		if (!Resumed && !afterSession)
		{
			ApplyRemembered();
		}
		QueueRefresh();
	}

	private NewPcTask AppTask(string id, string groupVi, string groupEn, NewPcStage stage, int order, bool basic, string fallbackName, bool def = false)
	{
		InstallHubWindow.NewPcAppInfo newPcAppInfo = Hub.NewPcApp(id);
		if (newPcAppInfo == null && !basic)
		{
			return null;
		}
		(NewPcState, string, string) tuple = (((object)newPcAppInfo != null && newPcAppInfo.Direct) ? Base(NewPcState.Pending, "tải thẳng từ nhà phát hành", "direct from the publisher") : Base(NewPcState.Pending));
		string text = newPcAppInfo?.Publisher ?? "";
		IReadOnlyList<string> readOnlyList = newPcAppInfo?.HwVendorMismatch;
		(string, string) tuple2 = ((readOnlyList != null && readOnlyList.Count > 0) ? HwVendorLogic.OnlyForText(readOnlyList) : ("", ""));
		NewPcTask newPcTask = SwTask("app:" + id, newPcAppInfo?.NameVi ?? fallbackName, newPcAppInfo?.NameEn ?? fallbackName, Join(new string[4] { groupVi, text, tuple.Item2, tuple2.Item1 }), Join(new string[4] { groupEn, text, tuple.Item3, tuple2.Item2 }), "app:" + id, stage, order, basic | def);
		newPcTask.HwMismatch = tuple2.Item1.Length > 0;
		newPcTask.Installed = newPcAppInfo?.Installed ?? "";
		newPcTask.Approved = newPcAppInfo?.Approved ?? "";
		if (newPcAppInfo == null)
		{
			newPcTask.Set(NewPcState.Unsupported, "CA05 chưa có bản cài cho phần mềm này", "CA05 has no installer for this app yet");
			return newPcTask;
		}
		newPcTask.Options["wingetId"] = id;
		SetBase(newPcTask, BaseState(newPcAppInfo));
		bool flag = Hub.NewPcLoading;
		if (flag)
		{
			NewPcState state = newPcTask.State;
			bool flag2 = ((state == NewPcState.Pending || state == NewPcState.UpdateAvailable) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			newPcTask.Set(NewPcState.Waiting, "đang kiểm tra gói đã cài…", "checking installed packages…");
		}
		return newPcTask;
		static string Join(params string[] p)
		{
			return string.Join(" · ", p.Where((string x) => x.Length > 0));
		}
	}

	internal void RefreshHubApps()
	{
		if (Busy)
		{
			return;
		}
		foreach (NewPcTask item in Tasks.Where((NewPcTask t) => t.Id.StartsWith("app:", StringComparison.OrdinalIgnoreCase)).ToList())
		{
			if (!NewPcPlan.CanRestate(item, _swBase.TryGetValue(item.Id, out (NewPcState, string, string) value) ? new NewPcState?(value.Item1) : ((NewPcState?)null), _job.Contains(item)))
			{
				continue;
			}
			string id = item.Id.Substring(4);
			InstallHubWindow.NewPcAppInfo newPcAppInfo = Hub.NewPcApp(id);
			if (newPcAppInfo == null)
			{
				if (!item.Options.ContainsKey("wingetId"))
				{
					continue;
				}
				item.Options.Remove("wingetId");
				SetBase(item, Base(NewPcState.Unsupported, "CA05 chưa có bản cài cho phần mềm này", "CA05 has no installer for this app yet"));
			}
			else
			{
				item.Options["wingetId"] = id;
				item.Installed = newPcAppInfo.Installed ?? "";
				item.Approved = newPcAppInfo.Approved ?? "";
				IReadOnlyList<string> hwVendorMismatch = newPcAppInfo.HwVendorMismatch;
				item.HwMismatch = hwVendorMismatch != null && hwVendorMismatch.Count > 0;
				SetBase(item, BaseState(newPcAppInfo));
				if (string.Equals(id, "Microsoft.DirectX", StringComparison.OrdinalIgnoreCase))
				{
					ClassifyDirectX(item);
				}
				if (item.Stage == NewPcStage.Runtime)
				{
					NewPcRuntime newPcRuntime = NewPcRuntimes.All.FirstOrDefault((NewPcRuntime r) => string.Equals(r.WingetId, id, StringComparison.OrdinalIgnoreCase));
					if ((object)newPcRuntime != null)
					{
						(item.ImpactVi, item.ImpactEn) = NewPcRuntimes.Describe(newPcRuntime, newPcAppInfo.DescVi, newPcAppInfo.DescEn);
					}
				}
			}
			NewPcPlan.DropUnplannable(item);
		}
		RefreshApproved();
		QueueRefresh();
		DetectVcAsync(afterSession: true);
	}

	private void RefreshApproved()
	{
		foreach (NewPcTask item in Tasks.Where((NewPcTask t) => !t.IsGroup && t.Options.TryGetValue("wingetId", out var _)).ToList())
		{
			bool flag = item.Id.StartsWith("app:", StringComparison.OrdinalIgnoreCase);
			bool flag2 = _job.Contains(item);
			if ((flag && !flag2) || item.State == NewPcState.Running || NewPcRunLogic.IsDone(item.State))
			{
				continue;
			}
			bool flag3 = flag2;
			if (flag3)
			{
				NewPcState state = item.State;
				bool flag4 = (uint)(state - 6) <= 3u;
				flag3 = !flag4;
			}
			if (flag3)
			{
				continue;
			}
			InstallHubWindow.NewPcAppInfo newPcAppInfo = Hub.NewPcApp(item.Options["wingetId"]);
			if ((object)newPcAppInfo != null)
			{
				item.Approved = newPcAppInfo.Approved ?? "";
				if (!string.Equals(item.Id, "netfx48", StringComparison.OrdinalIgnoreCase))
				{
					_swBase[item.Id] = BaseState(newPcAppInfo);
				}
			}
		}
	}

	private static (NewPcState S, string Vi, string En) BaseState(InstallHubWindow.NewPcAppInfo i)
	{
		if (!i.CanInstall)
		{
			if (i.BlockVi.Length <= 0 || i.BlockEn.Length <= 0)
			{
				return Base(NewPcState.Unsupported, "danh mục chưa có bản được duyệt cài được trên máy này", "the catalog has no approved build that installs on this PC");
			}
			return Base(NewPcState.Unsupported, i.BlockVi, i.BlockEn);
		}
		if (!i.Direct && !i.HasWinget)
		{
			return Base(NewPcState.Unsupported, "máy thiếu công cụ cài phần mềm của Windows (App Installer)", "this PC is missing the Windows app installer tool (App Installer)");
		}
		if (i.Paused && !i.Present)
		{
			return Base(NewPcState.Unsupported, "tạm ngừng — link tải đang lỗi, tự mở lại khi sửa xong", "paused — the download link is broken; it reopens automatically once fixed");
		}
		if (i.Busy)
		{
			return Base(NewPcState.NeedsAction, "đang trong hàng đợi của Cài phần mềm", "already in the Install Software queue");
		}
		if (i.Present)
		{
			var (vi, en) = HubListLogic.HoldReason(i.Hold);
			return Base(NewPcState.Present, vi, en);
		}
		if (i.Interactive)
		{
			return Base(NewPcState.NeedsAction, "trình cài của hãng cần bạn thao tác — cài trong Cài phần mềm", "the publisher's installer needs your input — install it from Install Software");
		}
		return Base(i.HasUpdate ? NewPcState.UpdateAvailable : NewPcState.Pending);
	}

	private void SetBase(NewPcTask t, (NewPcState S, string Vi, string En) b)
	{
		_swBase[t.Id] = b;
		t.Set(b.S, b.Vi, b.En);
	}

	private List<string> TermsIds()
	{
		return (from t in _sw.Where((NewPcTask t) =>
			{
				(NewPcState, string, string) value = default;
				bool flag = t.Selected && t.Options.ContainsKey("wingetId") && _swBase.TryGetValue(t.Id, out value);
				if (flag)
				{
					NewPcState item = value.Item1;
					bool flag2 = ((item == NewPcState.Pending || item == NewPcState.UpdateAvailable) ? true : false);
					flag = flag2;
				}
				return flag;
			})
			select t.Options["wingetId"]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	private List<string> ReviewTermsIds()
	{
		return (from t in _sw.Where((NewPcTask t) =>
			{
				(NewPcState, string, string) value = default;
				bool flag = t.Selected && t.Options.ContainsKey("wingetId") && !NewPcRunLogic.IsDone(t.State) && _swBase.TryGetValue(t.Id, out value);
				if (flag)
				{
					NewPcState item = value.Item1;
					bool flag2 = ((item == NewPcState.Pending || item == NewPcState.UpdateAvailable) ? true : false);
					flag = flag2;
				}
				return flag;
			})
			select t.Options["wingetId"]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	private bool SwConsented()
	{
		List<string> list = TermsIds();
		if (list.Count > 0 && _consentSig.Length > 0)
		{
			return _consentSig == Hub.NewPcSignature(list);
		}
		return false;
	}

	private async Task<NewPcResult> InstallViaHub(NewPcTask t, IProgress<string> log, CancellationToken ct)
	{
		if (!SwConsented())
		{
			return new NewPcResult(NewPcState.NeedsAction, "chưa đồng ý điều khoản", "terms not accepted");
		}
		if (_avDeclined.Contains(t.Id))
		{
			return _avUnattended ? new NewPcResult(NewPcState.Skipped, "phiên tự chạy không cài phần mềm diệt virus (nó có thể chặn CA05 khi không có ai cho phép) — cài tay sau khi phiên xong", "the unattended session does not install antivirus (it may block CA05 with nobody there to allow it) — install it yourself after the session") : new NewPcResult(NewPcState.Skipped, "bạn đã chọn không cài phần mềm diệt virus ở lượt này", "you chose not to install the antivirus in this run");
		}
		string id = t.Options["wingetId"];
		NewPcResult newPcResult = await Hub.NewPcInstallAsync(id, t.Approved, log, ct);
		if (t.Id == "netfx48")
		{
			int? num = Release48();
			t.Installed = NetFxDetectLogic.VersionName(num);
			return NetFxDetectLogic.After48Install(newPcResult, num);
		}
		InstallHubWindow.NewPcAppInfo newPcAppInfo = Hub.NewPcApp(id);
		if ((object)newPcAppInfo != null)
		{
			t.Installed = newPcAppInfo.Installed;
		}
		if (id == "Microsoft.DirectX" && newPcResult.State == NewPcState.Success && !NewPcRuntimes.DirectXPresentNow())
		{
			return new NewPcResult(NewPcState.Failed, "trình cài chạy xong nhưng chưa thấy đủ tệp DirectX", "the installer finished but the DirectX files are still missing");
		}
		return newPcResult;
	}

	private ImageSource SoftwareIcon(NewPcTask t)
	{
		if (!t.IconKey.StartsWith("app:", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		string text = t.IconKey.Substring(4);
		if (_swIcons.TryGetValue(text, out var value))
		{
			return value;
		}
		if ((value = Hub.NewPcCachedIcon(text)) != null)
		{
			_swIcons[text] = value;
			return value;
		}
		if (_swIconLoading.Add(text))
		{
			LoadIconAsync(t.Id, text);
		}
		return null;
	}

	private async Task LoadIconAsync(string taskId, string id)
	{
		ImageSource img = null;
		try
		{
			img = await Task.Run(() => InstallHubWindow.NewPcBundledIcon(id));
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.icon.bundled", ex);
		}
		try
		{
			if (img == null && Hub.NewPcApp(id) != null)
			{
				img = await Hub.NewPcIconAsync(id);
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("NewPc.icon", ex2);
		}
		if (img == null)
		{
			_swIconLoading.Remove(id);
			return;
		}
		_swIcons[id] = img;
		QueueRefresh();
	}

	private static System.Windows.Controls.Button LinkButton(string text, Action click)
	{
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = text,
			FontSize = 12.0,
			Padding = new Thickness(8.0, 2.0, 8.0, 2.0),
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Left
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		if (click != null)
		{
			button.Click += (object _, RoutedEventArgs __) =>
			{
				click();
			};
		}
		return button;
	}

	private void OpenUrl(string url)
	{
		try
		{
			SoftwareCenterService.OpenUrl(url);
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.link", ex);
			Say("Không mở được trang Microsoft.", "Could not open the Microsoft page.");
		}
	}

	private void OpenWindowsFeatures()
	{
		try
		{
			Process.Start(new ProcessStartInfo("optionalfeatures.exe")
			{
				UseShellExecute = true
			})?.Dispose();
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.optionalfeatures", ex);
			Say("Không mở được Tính năng Windows.", "Could not open Windows Features.");
		}
	}

	internal static Border SingleFrameSearch(System.Windows.Controls.TextBox box)
	{
		if (!(box?.Parent is Grid grid))
		{
			return null;
		}
		Border frame = new Border
		{
			CornerRadius = new CornerRadius(5.0),
			BorderThickness = new Thickness(1.0),
			IsHitTestVisible = false,
			SnapsToDevicePixels = true
		};
		frame.SetResourceReference(Border.BackgroundProperty, "InputBgBrush");
		frame.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
		Grid.SetColumnSpan(frame, Math.Max(1, grid.ColumnDefinitions.Count));
		Grid.SetRowSpan(frame, Math.Max(1, grid.RowDefinitions.Count));
		Panel.SetZIndex(frame, -1);
		grid.Children.Insert(0, frame);
		box.BorderThickness = new Thickness(0.0);
		box.Background = Brushes.Transparent;
		box.VerticalAlignment = VerticalAlignment.Stretch;
		box.Height = double.NaN;
		box.MinHeight = 34.0;
		box.GotKeyboardFocus += (object _, KeyboardFocusChangedEventArgs __) =>
		{
			Paint();
		};
		box.LostKeyboardFocus += (object _, KeyboardFocusChangedEventArgs __) =>
		{
			Paint();
		};
		box.MouseEnter += (object _, MouseEventArgs __) =>
		{
			Paint();
		};
		box.MouseLeave += (object _, MouseEventArgs __) =>
		{
			Paint();
		};
		return frame;
		void Paint()
		{
			Border border = frame;
			DependencyProperty borderBrushProperty = Border.BorderBrushProperty;
			string name;
			if (box.IsKeyboardFocused)
			{
				name = "AccentBrush";
			}
			else
			{
				name = (box.IsMouseOver ? "TextDisabledBrush" : "LineStrongBrush");
			}
			border.SetResourceReference(borderBrushProperty, name);
		}
	}

	private void AttachSoftwareSearch()
	{
		SingleFrameSearch(Host.Search);
		Host.Searching = (string q) =>
		{
			if (UpdateFound(q))
			{
				QueueRefresh();
			}
		};
		Host.Reorder = ReorderFound;
	}

	private bool UpdateFound(string q)
	{
		q = (q ?? "").Trim();
		List<NewPcFound> found = new List<NewPcFound>();
		if (_chip == "sw" && q.Length > 0 && !Busy && Hub != null)
		{
			try
			{
				found = Hub.NewPcSearch(q, () =>
				{
					if (Alive && (Host?.Search.Text ?? "").Trim() == q)
					{
						Host?.Refilter();
					}
				});
			}
			catch (Exception ex)
			{
				Diag.Silent("NewPc.search", ex);
			}
		}
		_foundQ = q;
		_found = found;
		_foundBy = NewPcCatalogSearch.ByPackage(found);
		string text = NewPcCatalogSearch.Signature(found);
		if (text == _foundSig)
		{
			return false;
		}
		_foundSig = text;
		return true;
	}

	private int FoundRank(PickCardItem it, string q)
	{
		if (_chip != "sw" || q.Length == 0 || _foundQ != q)
		{
			return -1;
		}
		string text = NewPcCatalogSearch.PackageOf(it.Tag as NewPcTask);
		if (text == null || !_foundBy.TryGetValue(text, out (NewPcFound, int) value))
		{
			return -1;
		}
		return value.Item2;
	}

	private bool IsFoundCard(PickCardItem it)
	{
		string text = NewPcCatalogSearch.PackageOf(it.Tag as NewPcTask);
		if (text != null && _foundTasks.TryGetValue(text, out (NewPcTask, NewPcFound) value))
		{
			return value.Item1 == it.Tag;
		}
		return false;
	}

	private IEnumerable<PickCardItem> FoundItems()
	{
		string text = (Host?.Search.Text ?? "").Trim();
		if (_chip != "sw" || text.Length == 0 || _foundQ != text || Busy)
		{
			yield break;
		}
		foreach (NewPcFound item in NewPcCatalogSearch.Suggestions(_found, Tasks))
		{
			if (_foundTasks.TryGetValue(item.Id, out (NewPcTask, NewPcFound) value))
			{
				value = (_foundTasks[item.Id] = (value.Item1, item));
			}
			else
			{
				NewPcTask newPcTask = AppTask(item.Id, item.CategoryVi, item.CategoryEn, NewPcStage.App, 0, basic: false, null);
				if (newPcTask == null)
				{
					continue;
				}
				value = (_foundTasks[item.Id] = (newPcTask, item));
			}
			PickCardItem pickCardItem = Fill(Item(value.Item1.Id), value.Item1);
			pickCardItem.Selected = false;
			yield return pickCardItem;
		}
	}

	private void FoundBadge(PickCardItem it)
	{
		string text = (Host?.Search.Text ?? "").Trim();
		if (text.Length != 0 && it.Badge.Length <= 0)
		{
			string text2 = NewPcCatalogSearch.PackageOf(it.Tag as NewPcTask);
			if (text2 != null && !(_foundQ != text) && _foundBy.TryGetValue(text2, out (NewPcFound, int) value) && value.Item1.AiOnly && !CardText(it, text))
			{
				string badge = L("✦ Gợi ý AI", "✦ AI suggestion");
				it.Badge = badge;
				it.BadgeTone = "";
			}
		}
	}

	private void PickFound(PickCardItem it)
	{
		string text = NewPcCatalogSearch.PackageOf(it.Tag as NewPcTask);
		if (text != null && _foundTasks.TryGetValue(text, out (NewPcTask, NewPcFound) value))
		{
			_foundTasks.Remove(text);
			ApplyPicked(new (string, string, string)[1] { NewPcCatalogSearch.Entry(value.Item2) }, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { value.Item2.Id });
			NewPcTask newPcTask = NewPcPlan.FindByPackage(Tasks, text);
			if (newPcTask != null)
			{
				SelectionChanged?.Invoke(newPcTask);
			}
		}
	}

	private IEnumerable<PickCardItem> ReorderFound(string q, IEnumerable<PickCardItem> list)
	{
		if (_chip != "sw" || q.Length == 0 || _foundQ != q || _found.Count == 0)
		{
			return list;
		}
		return (from x in list.Select((PickCardItem it, int i) => (it: it, i: i, r: FoundRank(it, q)))
			orderby (x.r >= 0) ? x.r : int.MaxValue, x.i
			select x.it).ToList();
	}

	private static NewPcTask SysTask(string id, string icon, NewPcTab tab, NewPcStage stage, int order, string vi, string en, string subVi, string subEn, bool toggle = false, bool doOn = true, bool restart = false)
	{
		return new NewPcTask
		{
			Id = id,
			IconKey = icon,
			Tab = tab,
			Stage = stage,
			Order = order,
			Vi = vi,
			En = en,
			SubVi = (subVi ?? ""),
			SubEn = (subEn ?? ""),
			SystemTask = true,
			Toggle = toggle,
			DoOn = doOn,
			NeedsRestart = restart
		};
	}

	private static void SetImpact(NewPcTask t, (string Vi, string En) s)
	{
		(t.ImpactVi, t.ImpactEn) = s;
	}

	private static void SetResult(NewPcTask t, NewPcResult r)
	{
		t.Set(r.State, r.ReasonVi, r.ReasonEn);
	}

	private void RereadWindows()
	{
		if (!Busy)
		{
			DetectWindowsAsync(_bl, _wu);
		}
	}

	private void BuildWindows()
	{
		_bl = SysTask("bitlocker:os", "bitlocker", NewPcTab.Windows, NewPcStage.BitLocker, 0, "BitLocker", "BitLocker", "Tắt = giải mã ổ Windows, chặn Windows tự mã hóa, chặn mã hóa ổ USB, ẩn mục BitLocker ở menu chuột phải. Ổ dữ liệu giữ nguyên", "Off = decrypts the Windows drive, stops automatic encryption, blocks USB drive encryption, hides BitLocker from the right-click menu. Data drives are left as they are", toggle: true, doOn: false);
		LoadOptions(_bl);
		_bl.Set(NewPcState.Pending, "Đang kiểm tra…", "Checking…");
		Tasks.Add(_bl);
		Executors.Add(new SysExecutor((NewPcTask t) => t.Id == "bitlocker:os", RunBitLockerAsync));
		_wu = SysTask("wu:block", "wu", NewPcTab.Windows, NewPcStage.WindowsUpdate, 0, "Windows Update", "Windows Update", "Tắt = chặn hẳn sau khi cài xong; Bật = bật lại đầu phiên", "Off = blocks it after setup; On = turns it back on at the start", toggle: true, doOn: false);
		_wu.Options["allowStore"] = "1";
		LoadOptions(_wu);
		SetImpact(_wu, _wu.WantOn ? WuOnImpact : NewPcSystemLogic.WuImpact(NewPcSystemLogic.AllowStore(_wu)));
		_wu.Set(NewPcState.Pending, "Đang kiểm tra…", "Checking…");
		Tasks.Add(_wu);
		Executors.Add(new SysExecutor((NewPcTask t) => t.Id == "wu:block", RunWuAsync));
		DetectWindowsAsync(_bl, _wu);
	}

	private void WuOptions(StackPanel body, NewPcTask wu)
	{
		string text = L("Vẫn cho phép tải ứng dụng từ Microsoft Store", "Still allow app downloads from Microsoft Store");
		CheckBox child = new CheckBox
		{
			Content = text,
			IsChecked = NewPcSystemLogic.AllowStore(wu),
			IsEnabled = !Busy,
			Margin = new Thickness(0.0, 2.0, 0.0, 4.0)
		};
		AutomationProperties.SetName(child, text);
		body.Children.Add(child);
		body.Children.Add(Note(L("Tích: chặn Windows Update, Microsoft Store vẫn tải và cập nhật ứng dụng. Bỏ tích: chặn cứng cả Microsoft Store.", "Ticked: Windows Update is blocked, Microsoft Store still downloads and updates apps. Unticked: Microsoft Store is hard-blocked too.")));
		System.Windows.Controls.TextBlock now = Note("");
		System.Windows.Controls.TextBlock guard = Note("");
		body.Children.Add(now);
		body.Children.Add(guard);
		child.Click += (object _, RoutedEventArgs __) =>
		{
			if (Busy)
			{
				child.IsChecked = NewPcSystemLogic.AllowStore(wu);
			}
			else
			{
				wu.Options["allowStore"] = ((child.IsChecked == true) ? "1" : "0");
				SaveOptions(wu);
				SetImpact(wu, NewPcSystemLogic.WuImpact(NewPcSystemLogic.AllowStore(wu)));
				bool flag = _wuSnap.Known;
				if (flag)
				{
					NewPcState state = wu.State;
					bool flag2 = (uint)state <= 1u;
					flag = flag2;
				}
				if (flag)
				{
					WuRecalc(wu);
				}
				Sync();
				PaintAll();
			}
		};
		Sync();
		body.Children.Add(ToolsButton("Update", RereadWindows));
		void Sync()
		{
			(string, string) tuple = NewPcSystemLogic.WuStateLine(_wuSnap.Known, _wuSnap.Hard, _wuSnap.Soft, wu.Selected, NewPcSystemLogic.AllowStore(wu));
			now.Text = L(tuple.Item1, tuple.Item2);
			now.Visibility = ((now.Text.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
			(string, string) tuple2 = NewPcSystemLogic.WuGuardLine(_wuSnap.Known, _wuGuard, wu.Selected);
			guard.Text = L(tuple2.Item1, tuple2.Item2);
			guard.Visibility = ((tuple2.Item1.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private void BitLockerOptions(StackPanel body, NewPcTask t)
	{
		string text = L(t.ImpactVi, t.ImpactEn);
		body.Children.Add(Note(ToggleNowLine(t), 13.0));
		if (_parts.TryGetValue(t.Id, out var value))
		{
			foreach (NewPcSystemLogic.TogglePart item in value)
			{
				body.Children.Add(Note(item.On ? L("• " + item.Vi + ": Đang bật", "• " + item.En + ": On") : L("• " + item.Vi + ": Đang tắt", "• " + item.En + ": Off")));
			}
		}
		body.Children.Add(Note(L(t.SubVi, t.SubEn)));
		if (text.Length > 0)
		{
			body.Children.Add(Note(text));
		}
		body.Children.Add(ToolsButton("BitLocker", RereadWindows));
	}

	private async Task DetectWindowsAsync(NewPcTask bl, NewPcTask wu)
	{
		_ = 2;
		try
		{
			(NewPcResult R, BlVolume Os, bool Managed, bool DataAutoUnlock) b = await CheckBitLockerAsync();
			List<NewPcSystemLogic.TogglePart> parts = await BlPartsAsync(b.Os, b.Managed);
			(NewPcResult, (bool, bool, bool, bool, bool)) tuple = await CheckWuAsync(NewPcSystemLogic.AllowStore(wu));
			if (Busy)
			{
				return;
			}
			if (!ElevationService.IsElevated)
			{
				_toggleBlock["bitlocker:os"] = new NewPcResult(NewPcState.NeedsAction, "Cần quyền quản trị: mở CA05 bằng quyền quản trị", "Needs administrator rights: run CA05 as administrator");
			}
			else if (parts.Count == 0)
			{
				_toggleBlock["bitlocker:os"] = b.R;
			}
			else
			{
				NewPcResult? newPcResult = NewPcSystemLogic.BitLockerUserProtected(b.Os);
				if (newPcResult.HasValue)
				{
					NewPcResult valueOrDefault = newPcResult.GetValueOrDefault();
					_toggleBlock["bitlocker:os"] = valueOrDefault;
				}
				else
				{
					_toggleBlock.Remove("bitlocker:os");
				}
			}
			_parts["bitlocker:os"] = parts;
			_now["bitlocker:os"] = parts.Any((NewPcSystemLogic.TogglePart x) => x.On);
			ToggleRecalc(bl);
			if (b.Os != null)
			{
				(bool, bool, int) tuple2 = DiskPartitionSafetyGuard.Power();
				SetImpact(bl, NewPcSystemLogic.BitLockerDetail(b.Os, b.Managed, tuple2.Item1, tuple2.Item2, b.DataAutoUnlock));
			}
			_wuSnap = tuple.Item2;
			SetResult(wu, tuple.Item1);
			WuRecalc(wu);
			PaintAll();
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.detectWindows", ex);
		}
	}

	private static async Task<List<BlVolume>> ScanBitLockerQuietAsync()
	{
		try
		{
			return await BitLockerService.ScanStatusAsync();
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.bitlocker.scan", ex);
			return null;
		}
	}

	private static async Task<(NewPcResult R, BlVolume Os, bool Managed, bool DataAutoUnlock)> CheckBitLockerAsync()
	{
		if (!ElevationService.IsElevated)
		{
			return (R: NewPcSystemLogic.BitLockerPrecheck(admin: false, scanOk: false, managed: false, null), Os: null, Managed: false, DataAutoUnlock: false);
		}
		List<BlVolume> vols = await ScanBitLockerQuietAsync();
		bool flag = await Task.Run(() => WindowsUpdateControlService.DetectManagement()) == WuOpenPlanner.Management.Managed;
		BlVolume blVolume = NewPcSystemLogic.OsVolume(vols, SystemDrive);
		bool item = vols?.Any((BlVolume v) => v.VolumeType != 0 && v.AutoUnlock) ?? false;
		return (R: NewPcSystemLogic.BitLockerPrecheck(admin: true, vols != null, flag, blVolume), Os: blVolume, Managed: flag, DataAutoUnlock: item);
	}

	private static bool BlApplicable(BitLockerService.Block b)
	{
		try
		{
			return BitLockerService.IsApplicable(b);
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.toggle.applicable", ex);
			return false;
		}
	}

	private static async Task<List<NewPcSystemLogic.TogglePart>> BlPartsAsync(BlVolume os, bool managed)
	{
		List<NewPcSystemLogic.TogglePart> ps = new List<NewPcSystemLogic.TogglePart>();
		BitLockerLogic.DriveState driveState = ((os == null) ? BitLockerLogic.DriveState.Unknown : BitLockerLogic.StateOf(os));
		if (driveState != BitLockerLogic.DriveState.Unknown && (!managed || driveState == BitLockerLogic.DriveState.Off))
		{
			List<NewPcSystemLogic.TogglePart> list = ps;
			bool flag = driveState != BitLockerLogic.DriveState.Off;
			bool canOn;
			switch (driveState)
			{
			case BitLockerLogic.DriveState.Encrypted:
			case BitLockerLogic.DriveState.Encrypting:
			case BitLockerLogic.DriveState.EncryptPaused:
			case BitLockerLogic.DriveState.Locked:
				canOn = true;
				break;
			default:
				canOn = false;
				break;
			}
			list.Add(new NewPcSystemLogic.TogglePart("Mã hóa ổ Windows", "Windows drive encryption", flag, canOn));
		}
		(BitLockerService.Block B, string Vi, string En)[] blBlocks = BlBlocks;
		bool on = default;
		for (int i = 0; i < blBlocks.Length; i++)
		{
			(BitLockerService.Block B, string Vi, string En) b = blBlocks[i];
			bool canOn = BlApplicable(b.B);
			if (canOn)
			{
				bool? flag2 = await ReadBl(b.B);
				int num;
				if (flag2.HasValue)
				{
					on = flag2 == true;
					num = 1;
				}
				else
				{
					num = 0;
				}
				canOn = (byte)num != 0;
			}
			if (canOn)
			{
				ps.Add(new NewPcSystemLogic.TogglePart(b.Vi, b.En, on));
			}
		}
		return ps;
	}

	private async Task<NewPcResult> RunBitLockerAsync(NewPcTask t, IProgress<string> log, CancellationToken ct)
	{
		if (!ElevationService.IsElevated)
		{
			return new NewPcResult(NewPcState.NeedsAction, "Cần quyền quản trị: mở CA05 bằng quyền quản trị", "Needs administrator rights: run CA05 as administrator");
		}
		bool want = t.WantOn;
		bool flag = !want;
		NewPcResult keep = default;
		if (flag)
		{
			NewPcResult? newPcResult = NewPcSystemLogic.BitLockerUserProtected((await CheckBitLockerAsync()).Item2);
			int num;
			if (newPcResult.HasValue)
			{
				keep = newPcResult.GetValueOrDefault();
				num = 1;
			}
			else
			{
				num = 0;
			}
			flag = (byte)num != 0;
		}
		if (flag)
		{
			log?.Report(L(keep.ReasonVi, keep.ReasonEn));
			return keep;
		}
		List<(string Vi, string En, NewPcResult R)> parts = new List<(string, string, NewPcResult)>();
		(BitLockerService.Block B, string Vi, string En)[] blBlocks = BlBlocks;
		string item2;
		for (int i = 0; i < blBlocks.Length; i++)
		{
			(BitLockerService.Block B, string Vi, string En) b = blBlocks[i];
			if (!BlApplicable(b.B))
			{
				continue;
			}
			ct.ThrowIfCancellationRequested();
			if (await ReadBl(b.B) == want)
			{
				parts.Add((b.Vi, b.En, new NewPcResult(NewPcState.Present)));
				continue;
			}
			log?.Report(want ? L(b.Vi + ": đang bật", b.En + ": turning on") : L(b.Vi + ": đang tắt", b.En + ": turning off"));
			(string Vi, string En)? err = null;
			try
			{
				await SetBl(b.B, want);
			}
			catch (Exception ex)
			{
				err = Diag.UserReasonBoth(ex);
				Diag.Silent("NewPc.bitlocker.block", ex);
			}
			List<(string Vi, string En, NewPcResult R)> list = parts;
			string item = b.Vi;
			item2 = b.En;
			bool? flag2 = await ReadBl(b.B);
			flag = want;
			List<(string Vi, string En, NewPcResult R)> list2 = list;
			string item3 = item2;
			NewPcResult item4;
			if (flag2 != flag)
			{
				if (err.HasValue)
				{
					(string, string) valueOrDefault = err.GetValueOrDefault();
					item4 = new NewPcResult(NewPcState.Failed, "không đổi được: " + valueOrDefault.Item1, "could not change it: " + valueOrDefault.Item2);
				}
				else
				{
					item4 = new NewPcResult(NewPcState.Failed, "đọc lại: trạng thái chưa đổi", "read-back: the state did not change");
				}
			}
			else
			{
				item4 = new NewPcResult(NewPcState.Success, "đọc lại khớp", "read-back matches");
			}
			list2.Add((item, item3, item4));
		}
		if (!want)
		{
			List<(string Vi, string En, NewPcResult R)> list = parts;
			list.Add(("Mã hóa ổ Windows", "Windows drive encryption", await DecryptOsAsync(t, log, ct)));
		}
		(NewPcResult, BlVolume, bool, bool) tuple = await CheckBitLockerAsync();
		Dictionary<string, List<NewPcSystemLogic.TogglePart>> parts2 = _parts;
		item2 = t.Id;
		parts2[item2] = await BlPartsAsync(tuple.Item2, tuple.Item3);
		_now[t.Id] = _parts[t.Id].Any((NewPcSystemLogic.TogglePart x) => x.On);
		return NewPcSystemLogic.CombineParts(parts);
	}

	private async Task<NewPcResult> DecryptOsAsync(NewPcTask t, IProgress<string> log, CancellationToken ct)
	{
		(NewPcResult R, BlVolume Os, bool Managed, bool DataAutoUnlock) c = await CheckBitLockerAsync();
		if (c.Os != null)
		{
			(bool, bool, int) tuple = DiskPartitionSafetyGuard.Power();
			SetImpact(t, NewPcSystemLogic.BitLockerDetail(c.Os, c.Managed, tuple.Item1, tuple.Item2, c.DataAutoUnlock));
		}
		if (c.R.State != NewPcState.Pending)
		{
			return c.R;
		}
		(bool, bool, int) tuple2 = DiskPartitionSafetyGuard.Power();
		NewPcResult? newPcResult = NewPcSystemLogic.BitLockerPowerGate(tuple2.Item1, tuple2.Item2);
		if (newPcResult.HasValue)
		{
			return newPcResult.GetValueOrDefault();
		}
		ct.ThrowIfCancellationRequested();
		string drive = c.Os.Drive;
		log?.Report(L("BitLocker: bắt đầu tắt trên ổ Windows " + drive, "BitLocker: turning off on Windows drive " + drive));
		log?.Report((await BitLockerService.ClearAutoUnlockAsync(drive)).Item2);
		Tuple<bool, string> tuple3 = ((BitLockerLogic.StateOf(c.Os) != BitLockerLogic.DriveState.DecryptPaused) ? (await BitLockerService.DecryptAsync(drive)) : (await BitLockerService.ResumeConversionAsync(drive)));
		Tuple<bool, string> r = tuple3;
		log?.Report(r.Item2);
		BlVolume blVolume = null;
		for (int i = 0; i < 3; i++)
		{
			await Task.Delay((i == 0) ? 1500 : 3000);
			blVolume = NewPcSystemLogic.OsVolume(await ScanBitLockerQuietAsync(), SystemDrive);
			BitLockerLogic.DriveState driveState = BitLockerLogic.StateOf(blVolume);
			if ((driveState == BitLockerLogic.DriveState.Off || driveState == BitLockerLogic.DriveState.Decrypting) ? true : false)
			{
				break;
			}
		}
		return NewPcSystemLogic.BitLockerAfterStart(blVolume, r.Item1, r.Item2);
	}

	private async Task<(NewPcResult R, (bool Known, bool Admin, bool Managed, bool Hard, bool Soft) Snap)> CheckWuAsync(bool allowStore)
	{
		if (!ElevationService.IsElevated)
		{
			return (R: NewPcSystemLogic.WuPrecheck(admin: false, managed: false, allowStore, hardBlocked: false, storeFriendlyBlocked: false), Snap: (false, false, false, false, false));
		}
		bool managed = await Task.Run(() => WindowsUpdateControlService.DetectManagement()) == WuOpenPlanner.Management.Managed;
		WindowsUpdateControlService.Snapshot snapshot = await Task.Run((Func<WindowsUpdateControlService.Snapshot>)WindowsUpdateControlService.Read);
		_wuGuard = snapshot.GuardEnabled;
		return (R: NewPcSystemLogic.WuPrecheck(admin: true, managed, allowStore, snapshot.HardBlocked, snapshot.StoreFriendlyBlocked), Snap: (true, true, managed, snapshot.HardBlocked, snapshot.StoreFriendlyBlocked));
	}

	private async Task<NewPcResult> RunWuAsync(NewPcTask t, IProgress<string> log, CancellationToken ct)
	{
		if (t.WantOn)
		{
			return await RunWuOnAsync(log, ct);
		}
		NewPcResult? newPcResult = NewPcSystemLogic.PostInstallGate(Tasks, rebootBlocks: false);
		if (newPcResult.HasValue)
		{
			return newPcResult.GetValueOrDefault();
		}
		bool allowStore = NewPcSystemLogic.AllowStore(t);
		(NewPcResult, (bool, bool, bool, bool, bool)) tuple = await CheckWuAsync(allowStore);
		NewPcResult item = tuple.Item1;
		(bool, bool, bool, bool, bool) item2 = tuple.Item2;
		_wuSnap = item2;
		if (item.State != NewPcState.Pending)
		{
			return item;
		}
		ct.ThrowIfCancellationRequested();
		log?.Report(allowStore ? L("Windows Update: chặn, giữ Microsoft Store", "Windows Update: blocking, keeping Microsoft Store") : L("Windows Update: chặn cứng cả Microsoft Store", "Windows Update: hard-blocking, including Microsoft Store"));
		(string Vi, string En)? err = null;
		try
		{
			await Task.Run(() => (!allowStore) ? WindowsUpdateControlService.BlockHardAsync() : WindowsUpdateControlService.BlockSoftAsync());
		}
		catch (Exception ex)
		{
			err = Diag.UserReasonBoth(ex);
			log?.Report(L(err.Value.Vi, err.Value.En));
		}
		WindowsUpdateControlService.Snapshot snapshot = await Task.Run((Func<WindowsUpdateControlService.Snapshot>)WindowsUpdateControlService.Read);
		_wuSnap = (Known: true, Admin: true, Managed: _wuSnap.Managed, Hard: snapshot.HardBlocked, Soft: snapshot.StoreFriendlyBlocked);
		_wuGuard = snapshot.GuardEnabled;
		NewPcResult newPcResult2 = NewPcSystemLogic.WuVerify(allowStore, snapshot.HardBlocked, snapshot.StoreFriendlyBlocked, snapshot.HardPartial);
		NewPcResult result;
		if (err.HasValue)
		{
			(string, string) valueOrDefault = err.GetValueOrDefault();
			if (newPcResult2.State != NewPcState.Success)
			{
				result = new NewPcResult(NewPcState.Failed, newPcResult2.ReasonVi + " (" + valueOrDefault.Item1 + ")", newPcResult2.ReasonEn + " (" + valueOrDefault.Item2 + ")");
				goto IL_03cd;
			}
		}
		result = newPcResult2;
		goto IL_03cd;
		IL_03cd:
		return result;
	}

	private async Task<NewPcResult> RunWuOnAsync(IProgress<string> log, CancellationToken ct)
	{
		if (!ElevationService.IsElevated)
		{
			return NewPcSystemLogic.WuPrecheck(admin: false, managed: false, allowStore: true, hardBlocked: false, storeFriendlyBlocked: false);
		}
		WindowsUpdateControlService.Snapshot snapshot = await Task.Run((Func<WindowsUpdateControlService.Snapshot>)WindowsUpdateControlService.Read);
		if (!snapshot.Blocked && !snapshot.HardBlocked && !snapshot.StoreFriendlyBlocked && !snapshot.ServiceDisabled && !snapshot.AutoPolicyOff)
		{
			return new NewPcResult(NewPcState.Present, "Windows Update đang bật sẵn", "Windows Update is already on");
		}
		ct.ThrowIfCancellationRequested();
		log?.Report(L("Windows Update: đang bật lại", "Windows Update: turning back on"));
		(string Vi, string En)? err = null;
		try
		{
			await Task.Run(async () =>
			{
				try
				{
					await WindowsUpdateControlService.DisableGuardAsync();
				}
				catch (Exception ex2)
				{
					Diag.Silent("NewPc.wu.guard", ex2);
				}
				return await WindowsUpdateControlService.UnblockHardAsync();
			});
		}
		catch (Exception ex)
		{
			err = Diag.UserReasonBoth(ex);
		}
		WindowsUpdateControlService.Snapshot snapshot2 = await Task.Run((Func<WindowsUpdateControlService.Snapshot>)WindowsUpdateControlService.Read);
		_wuSnap = (Known: true, Admin: true, Managed: _wuSnap.Managed, Hard: snapshot2.HardBlocked, Soft: snapshot2.StoreFriendlyBlocked);
		_wuGuard = snapshot2.GuardEnabled;
		if (!snapshot2.HardBackup && !snapshot2.Blocked && !snapshot2.AutoPolicyOff && !snapshot2.ServiceDisabled)
		{
			return new NewPcResult(NewPcState.Success, "Đã bật lại Windows Update, đọc lại khớp", "Windows Update is back on, read-back matches");
		}
		NewPcResult result;
		if (err.HasValue)
		{
			(string, string) valueOrDefault = err.GetValueOrDefault();
			result = new NewPcResult(NewPcState.Failed, "Chưa bật lại được Windows Update: " + valueOrDefault.Item1, "Could not turn Windows Update back on: " + valueOrDefault.Item2);
		}
		else
		{
			result = new NewPcResult(NewPcState.Failed, "Đọc lại: Windows Update vẫn bị chặn một phần (chính sách hoặc phần mềm khác)", "Read-back: Windows Update is still partly blocked (a policy or other software)");
		}
		return result;
	}

	private NewPcTask BatteryCurrent()
	{
		return _batPick ?? _batModes.FirstOrDefault();
	}

	private void PickBattery(NewPcTask cur, bool on)
	{
		if (cur == null)
		{
			return;
		}
		_batPick = cur;
		foreach (NewPcTask batMode in _batModes)
		{
			bool flag = on && batMode == cur && (batMode.Plannable || batMode.Selected);
			if (batMode.Selected != flag)
			{
				batMode.Selected = flag;
				batMode.Touched = true;
				Remember(batMode);
			}
		}
		BatteryDropRestore();
		SelectionChanged?.Invoke(cur);
		QueueRefresh();
	}

	private void BatteryDropRestore()
	{
		bool flag = false;
		foreach (NewPcTask item in _batModes.Where((NewPcTask m) => !m.Selected && !m.WantOn))
		{
			flag |= item.Options.Remove("want");
		}
		if (flag)
		{
			RereadBattery();
		}
	}

	private void SyncBatteryPick()
	{
		NewPcTask newPcTask = _batModes.FirstOrDefault((NewPcTask m) => m.Selected);
		if (newPcTask != null)
		{
			_batPick = newPcTask;
		}
		RereadBattery();
	}

	private void RereadBattery()
	{
		if (!Busy && _hasBattery && _batModes.Count > 0)
		{
			DetectBatteryAsync(_batModes[0], _batModes.Skip(1).ToList());
		}
	}

	private void BuildTweaks()
	{
		NewPcTask newPcTask = SysTask("battery:recommended", "battery", NewPcTab.Windows, NewPcStage.Battery, 0, "Chế độ 1: Tối ưu toàn diện (khuyên dùng)", "Mode 1: Full optimization (recommended)", "", "");
		(bool, bool, int) tuple = DiskPartitionSafetyGuard.Power();
		(_hasBattery, _, _) = tuple;
		SetImpact(newPcTask, BatteryImpact(null));
		if (tuple.Item1)
		{
			newPcTask.Set(NewPcState.Pending, "Đang kiểm tra…", "Checking…");
		}
		else
		{
			SetResult(newPcTask, NewPcSystemLogic.BatteryPrecheck(hasBattery: false, alreadyApplied: false));
		}
		_batModes.Add(newPcTask);
		Executors.Add(new SysExecutor((NewPcTask t) => t.Id == "battery:recommended", RunBatteryAsync));
		int num = 1;
		foreach (BatteryMode value2 in Enum.GetValues(typeof(BatteryMode)))
		{
			(string, string) tuple3 = NewPcSystemLogic.BatteryModeName(value2);
			NewPcTask newPcTask2 = SysTask(NewPcSystemLogic.BatteryModeId(value2), "battery", NewPcTab.Windows, NewPcStage.Battery, num++, tuple3.Item1, tuple3.Item2, "", "");
			SetImpact(newPcTask2, NewPcSystemLogic.BatteryModeImpact(value2, null));
			if (tuple.Item1)
			{
				newPcTask2.Set(NewPcState.Pending, "Đang kiểm tra…", "Checking…");
			}
			else
			{
				SetResult(newPcTask2, NewPcSystemLogic.BatteryModePrecheck(value2, hasBattery: false, alreadyApplied: false));
			}
			_batModes.Add(newPcTask2);
		}
		foreach (NewPcTask batMode in _batModes)
		{
			if (!Tasks.Contains(batMode))
			{
				Tasks.Add(batMode);
			}
		}
		try
		{
			Dictionary<string, string> dictionary = Prefs?.Get<Dictionary<string, string>>(OptKey("battery"));
			if (dictionary != null && dictionary.TryGetValue("mode", out var id))
			{
				_batPick = _batModes.FirstOrDefault((NewPcTask x) => x.Id == id);
				string value = default;
				bool flag = _batPick != null && dictionary.TryGetValue("want", out value);
				if (flag)
				{
					bool flag2 = ((value == "on" || value == "off") ? true : false);
					flag = flag2;
				}
				if (flag)
				{
					_batPick.Options["want"] = value;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.prefs.battery", ex);
		}
		Executors.Add(new SysExecutor((NewPcTask t) => NewPcSystemLogic.BatteryModeOf(t).HasValue, RunBatteryModeAsync));
		SelectionChanged += (NewPcTask t) =>
		{
			if (NewPcSystemLogic.BatteryExclusive(Tasks, t).Count > 0)
			{
				QueueRefresh();
			}
		};
		SelectionChanged += (NewPcTask t) =>
		{
			if (t?.Id == "win:hibernate")
			{
				RereadBattery();
			}
		};
		RereadBattery();
		TweakService.RealReg reg = new TweakService.RealReg
		{
			NoSlowReads = true
		};
		bool isElevated = ElevationService.IsElevated;
		int num2 = 0;
		List<(NewPcTask, IReadOnlyList<TweakLogic.Tweak>)> list = new List<(NewPcTask, IReadOnlyList<TweakLogic.Tweak>)>();
		foreach (var item3 in NewPcSystemLogic.TweakCards())
		{
			string item = item3.Id;
			IReadOnlyList<TweakLogic.Tweak> item2 = item3.Members;
			bool restart = item2.Any((TweakLogic.Tweak tw) => (tw.NoteEn ?? "").IndexOf("restart", StringComparison.OrdinalIgnoreCase) >= 0);
			bool flag3 = NewPcSystemLogic.FeatureOff(item);
			(string, string) tuple4 = NewPcSystemLogic.CardName(item, item2);
			TweakLogic.Tweak tweak = item2[0];
			bool flag4 = item2.Count > 1;
			string subVi = (flag4 ? ("Gồm: " + string.Join(", ", item2.Select((TweakLogic.Tweak t) => NewPcSystemLogic.FeatureName(t).Vi))) : NewPcSystemLogic.ShortNote(tweak.NoteVi));
			string subEn = (flag4 ? ("Includes: " + string.Join(", ", item2.Select((TweakLogic.Tweak t) => NewPcSystemLogic.FeatureName(t).En))) : NewPcSystemLogic.ShortNote(tweak.NoteEn));
			NewPcTask newPcTask3 = SysTask(item, "tweak", TweakTab(item.Substring("tweak:".Length)), NewPcStage.Tweak, num2++, tuple4.Item1, tuple4.Item2, subVi, subEn, toggle: true, !flag3, restart);
			(string, string) tuple5 = NewPcSystemLogic.TweakImpact(item2.FirstOrDefault((TweakLogic.Tweak tweak2) => tweak2.NeedsAdmin) ?? tweak);
			SetImpact(newPcTask3, (Vi: JoinLines(string.Join("\n", item2.Select((TweakLogic.Tweak tweak2) => tweak2.NoteVi)), tuple5.Item1), En: JoinLines(string.Join("\n", item2.Select((TweakLogic.Tweak tweak2) => tweak2.NoteEn)), tuple5.Item2)));
			LoadOptions(newPcTask3);
			SetResult(newPcTask3, ReadTweakCard(newPcTask3, item2, reg, isElevated));
			ToggleRecalc(newPcTask3);
			Tasks.Add(newPcTask3);
			if (item2.Any((TweakLogic.Tweak tweak2) => tweak2.Slow))
			{
				list.Add((newPcTask3, item2));
			}
		}
		Executors.Add(new SysExecutor((NewPcTask t) => t.Id.StartsWith("tweak:", StringComparison.Ordinal), RunTweakAsync));
		if (list.Count > 0)
		{
			ReadSlowTweakCardsAsync(list, isElevated);
		}
	}

	private async Task ReadSlowTweakCardsAsync(List<(NewPcTask Task, IReadOnlyList<TweakLogic.Tweak> Members)> cards, bool admin)
	{
		try
		{
			await Task.Run(() =>
			{
				TweakService.WarmSlow(cards.SelectMany(((NewPcTask Task, IReadOnlyList<TweakLogic.Tweak> Members) c) => c.Members));
			});
			if (Busy)
			{
				return;
			}
			TweakService.RealReg reg = new TweakService.RealReg
			{
				NoSlowReads = true
			};
			foreach (var (t, members) in cards)
			{
				SetResult(t, ReadTweakCard(t, members, reg, admin));
				ToggleRecalc(t);
			}
			PaintAll();
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.tweak.slowread", ex);
		}
	}

	private NewPcResult ReadTweakCard(NewPcTask t, IReadOnlyList<TweakLogic.Tweak> members, TweakLogic.IReg reg, bool admin)
	{
		bool inv = NewPcSystemLogic.FeatureOff(t.Id);
		List<NewPcResult> pres = members.Select((TweakLogic.Tweak m) => NewPcSystemLogic.TweakPrecheck(m, reg, admin)).ToList();
		List<int> list = Enumerable.Range(0, members.Count).Where((int i) =>
		{
			NewPcState state = pres[i].State;
			return (uint)state <= 1u;
		}).ToList();
		if (list.Count == 0)
		{
			_toggleBlock[t.Id] = pres[0];
			return pres[0];
		}
		_toggleBlock.Remove(t.Id);
		_now[t.Id] = list.Any((int i) => pres[i].State == NewPcState.Present != inv);
		if (members.Count > 1)
		{
			_parts[t.Id] = list.Select((int i) => new NewPcSystemLogic.TogglePart(NewPcSystemLogic.FeatureName(members[i]).Vi, NewPcSystemLogic.FeatureName(members[i]).En, pres[i].State == NewPcState.Present != inv)).ToList();
		}
		if (!list.All((int i) => pres[i].State == NewPcState.Present))
		{
			return new NewPcResult(NewPcState.Pending);
		}
		return new NewPcResult(NewPcState.Present);
	}

	private static string JoinLines(string a, string b)
	{
		return string.Join("\n", new string[2]
		{
			a ?? "",
			b ?? ""
		}.Where((string x) => x.Length > 0));
	}

	private (string Vi, string En) BatteryImpact(BatteryPowerState st)
	{
		return NewPcSystemLogic.BatteryImpact((st == null) ? null : BatteryPowerService.FormatSummaryText(st, LanguageManager.IsEnglish), st?.BoostPluggedIn.ToString(), BatteryHibOff());
	}

	private bool BatteryHibOff()
	{
		NewPcTask newPcTask = Tasks.FirstOrDefault((NewPcTask x) => x.Id == "win:hibernate");
		bool? flag = ((newPcTask != null && _now.TryGetValue(newPcTask.Id, out var value)) ? value : ((bool?)null));
		bool? flag2 = flag;
		if (!flag2.HasValue)
		{
			flag = HibernateEnabledNow();
		}
		return NewPcPowerRules.BatteryHibernateOff(newPcTask?.Selected ?? false, newPcTask?.WantOn ?? false, flag);
	}

	private static bool? HibernateEnabledNow()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Power");
			return (registryKey?.GetValue("HibernateEnabled") is int num) ? new bool?(num != 0) : ((bool?)null);
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.HibernateNow", ex);
			return null;
		}
	}

	private int BatteryCriticalAction()
	{
		return BatteryPolicyLogic.CriticalAction(BatteryHibOff());
	}

	private bool BatteryApplied(BatteryPowerState st)
	{
		if (NewPcSystemLogic.BatteryRecommendedApplied(st.IsTurboDisabledOnBattery, st.BoostPluggedIn == ProcessorBoostMode.Aggressive, st.EnergySaverThresholdDc, st.LowBatteryNotificationOptimized) && st.CriticalBatteryActionDc == BatteryCriticalAction())
		{
			return !st.UltimateActive;
		}
		return false;
	}

	private static string CurrentSummary(BatteryPowerState st)
	{
		return BatteryPowerService.FormatSummaryText(st, LanguageManager.IsEnglish);
	}

	private async Task DetectBatteryAsync(NewPcTask bat, List<NewPcTask> modes)
	{
		try
		{
			BatteryPowerState st = await Task.Run((Func<BatteryPowerState>)BatteryPowerService.GetState);
			if (Busy)
			{
				return;
			}
			SetImpact(bat, BatteryImpact(st));
			SetResult(bat, NewPcSystemLogic.BatteryPrecheck(hasBattery: true, BatteryApplied(st)));
			foreach (NewPcTask mode in modes)
			{
				BatteryMode value = NewPcSystemLogic.BatteryModeOf(mode).Value;
				SetImpact(mode, NewPcSystemLogic.BatteryModeImpact(value, CurrentSummary(st), BatteryHibOff()));
				SetResult(mode, NewPcSystemLogic.BatteryModePrecheck(value, hasBattery: true, BatteryPowerService.ModeApplied(value, st, BatteryCriticalAction())));
			}
			foreach (NewPcTask item in from t in modes.Prepend(bat)
				where !t.WantOn
				select t)
			{
				item.Set(NewPcState.Pending, "sẽ khôi phục thiết lập nguồn mặc định của Windows", "will restore the Windows default power settings");
			}
			foreach (NewPcTask item2 in modes.Prepend(bat))
			{
				NewPcSystemLogic.DropUnchanged(item2);
			}
			PaintAll();
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.battery.state", ex);
			if (Busy)
			{
				return;
			}
			foreach (NewPcTask item3 in modes.Prepend(bat))
			{
				item3.Set(NewPcState.Pending);
				Paint(item3);
			}
		}
	}

	private async Task<NewPcResult> RunBatteryRestoreAsync(IProgress<string> log)
	{
		log?.Report(L("Pin: khôi phục thiết lập nguồn mặc định của Windows", "Battery: restoring the Windows default power settings"));
		string err = null;
		if (await Task.Run(() => BatteryPowerService.RestoreWindowsDefaults(out err)))
		{
			return new NewPcResult(NewPcState.Success, "Đã khôi phục thiết lập nguồn mặc định của Windows", "Restored the Windows default power settings");
		}
		(string, string) tuple = NewPcWording.ErrorSides(err, LanguageManager.IsEnglish);
		return new NewPcResult(NewPcState.Failed, (tuple.Item1.Length > 0) ? ("Không khôi phục được: " + tuple.Item1) : "Không khôi phục được thiết lập nguồn mặc định", (tuple.Item2.Length > 0) ? ("Could not restore: " + tuple.Item2) : "Could not restore the default power settings");
	}

	private async Task<NewPcResult> RunBatteryModeAsync(NewPcTask t, IProgress<string> log, CancellationToken ct)
	{
		NewPcResult? newPcResult = NewPcSystemLogic.PostInstallGate(Tasks);
		if (newPcResult.HasValue)
		{
			return newPcResult.GetValueOrDefault();
		}
		if (!t.WantOn)
		{
			return await RunBatteryRestoreAsync(log);
		}
		BatteryMode m = NewPcSystemLogic.BatteryModeOf(t).Value;
		(bool HasBattery, bool Ac, int Percent) p = DiskPartitionSafetyGuard.Power();
		bool hibOff = BatteryHibOff();
		int action = BatteryCriticalAction();
		BatteryPowerState st = await Task.Run((Func<BatteryPowerState>)BatteryPowerService.GetState);
		NewPcResult result = NewPcSystemLogic.BatteryModePrecheck(m, p.HasBattery, BatteryPowerService.ModeApplied(m, st, action));
		if (result.State != NewPcState.Pending)
		{
			return result;
		}
		ct.ThrowIfCancellationRequested();
		log?.Report(L("Pin: trước khi áp — " + BatteryPowerService.FormatSummaryText(st), "Battery: before — " + BatteryPowerService.FormatSummaryText(st, en: true)));
		if (hibOff)
		{
			log?.Report(L("Pin: Ngủ đông đang để Tắt — mốc pin cực yếu dùng Tắt máy, không bật lại ngủ đông", "Battery: Hibernate is set to Off — the critical battery level shuts down instead, Hibernate is not turned back on"));
		}
		string err = null;
		string powerLog = null;
		string vendor = null;
		bool ok = await Task.Run(() => BatteryPowerService.ApplyMode(m, hibOff, out err, out powerLog, out vendor));
		BatteryPowerState st2 = await Task.Run((Func<BatteryPowerState>)BatteryPowerService.GetState);
		SetImpact(t, NewPcSystemLogic.BatteryModeImpact(m, CurrentSummary(st2), hibOff));
		return NewPcSystemLogic.BatteryModeVerify(m, ok, BatteryPowerService.ModeApplied(m, st2, action), NewPcWording.ErrorSides(err, LanguageManager.IsEnglish));
	}

	private async Task<NewPcResult> RunBatteryAsync(NewPcTask t, IProgress<string> log, CancellationToken ct)
	{
		NewPcResult? newPcResult = NewPcSystemLogic.PostInstallGate(Tasks);
		if (newPcResult.HasValue)
		{
			return newPcResult.GetValueOrDefault();
		}
		if (!t.WantOn)
		{
			return await RunBatteryRestoreAsync(log);
		}
		(bool HasBattery, bool Ac, int Percent) p = DiskPartitionSafetyGuard.Power();
		BatteryPowerState st = await Task.Run((Func<BatteryPowerState>)BatteryPowerService.GetState);
		NewPcResult result = NewPcSystemLogic.BatteryPrecheck(p.HasBattery, BatteryApplied(st));
		if (result.State != NewPcState.Pending)
		{
			return result;
		}
		ct.ThrowIfCancellationRequested();
		log?.Report(L("Pin: trước khi áp — " + BatteryPowerService.FormatSummaryText(st), "Battery: before — " + BatteryPowerService.FormatSummaryText(st, en: true)));
		bool en = LanguageManager.IsEnglish;
		bool hibOff = BatteryHibOff();
		BatteryPowerService.OneClickOptimizationReport rep = await Task.Run(() => BatteryPowerService.RunOneClickOptimization(25, 24, 20, en, hibOff));
		foreach (BatteryPowerService.OneClickStepReport step in rep.Steps)
		{
			log?.Report(step.Title + ": " + (step.Success ? L("Thành công", "Succeeded") : step.ErrorMessage));
		}
		BatteryPowerState st2 = await Task.Run((Func<BatteryPowerState>)BatteryPowerService.GetState);
		SetImpact(t, BatteryImpact(st2));
		string err = string.Join("; ", from s in rep.Steps
			where !s.Success
			select s.Title + " (" + s.ErrorMessage + ")");
		return NewPcSystemLogic.BatteryVerify(rep.AllSucceeded, BatteryApplied(st2), NewPcWording.ErrorSides(err, en));
	}

	private async Task<NewPcResult> RunTweakAsync(NewPcTask t, IProgress<string> log, CancellationToken ct)
	{
		NewPcResult? newPcResult = NewPcSystemLogic.PostInstallGate(Tasks);
		if (newPcResult.HasValue)
		{
			return newPcResult.GetValueOrDefault();
		}
		IReadOnlyList<TweakLogic.Tweak> members = NewPcSystemLogic.TweaksOf(t);
		TweakService.RealReg reg = new TweakService.RealReg();
		bool admin = ElevationService.IsElevated;
		bool undo = t.WantOn == NewPcSystemLogic.FeatureOff(t.Id);
		List<(string Vi, string En, NewPcResult R)> parts = new List<(string, string, NewPcResult)>();
		foreach (TweakLogic.Tweak tw in members)
		{
			ct.ThrowIfCancellationRequested();
			(string, string) tuple = NewPcSystemLogic.FeatureName(tw);
			List<(string Vi, string En, NewPcResult R)> list = parts;
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			NewPcResult item3 = ((!undo) ? (await ApplyTweakAsync(tw, reg, admin, log, ct)) : (await Task.Run(() => UndoTweak(t, tw, reg, admin, log))));
			list.Add((item, item2, item3));
		}
		if (members.Count > 0)
		{
			ReadTweakCard(t, members, new TweakService.RealReg
			{
				NoSlowReads = true
			}, admin);
		}
		return NewPcSystemLogic.CombineParts(parts);
	}

	private async Task<NewPcResult> ApplyTweakAsync(TweakLogic.Tweak tw, TweakService.RealReg reg, bool admin, IProgress<string> log, CancellationToken ct)
	{
		NewPcResult newPcResult = ((!tw.Slow) ? NewPcSystemLogic.TweakPrecheck(tw, reg, admin) : (await Task.Run(() => NewPcSystemLogic.TweakPrecheck(tw, reg, admin))));
		NewPcResult result = newPcResult;
		if (result.State != NewPcState.Pending)
		{
			return result;
		}
		ct.ThrowIfCancellationRequested();
		return await Task.Run(() =>
		{
			log?.Report(TweakLogic.PreviewText(new TweakLogic.Tweak[1] { tw }, reg, admin));
			TweakLogic.Store store = TweakService.LoadStore();
			try
			{
				TweakService.SaveStore(store);
			}
			catch (Exception ex)
			{
				(string, string) tuple = Diag.UserReasonBoth(ex);
				return new NewPcResult(NewPcState.Failed, "Không ghi được tệp sao lưu giá trị gốc, chưa thay đổi gì: " + tuple.Item1, "Could not write the original-value backup file; nothing was changed: " + tuple.Item2);
			}
			(TweakLogic.Tweak, TweakLogic.Outcome, string) tuple2 = TweakPresets.Run(new TweakLogic.Tweak[1] { tw }, undo: false, reg, store, admin, TweakService.SaveStore)[0];
			try
			{
				TweakService.SaveStore(store);
			}
			catch (Exception ex2)
			{
				Diag.Log("NewPc", "Error", "Không lưu được bản sao lưu tinh chỉnh: " + Diag.Reason(ex2), ex2);
				log?.Report(L("⚠ Không lưu được bản sao lưu giá trị gốc: " + Diag.UserReason(ex2), "⚠ Could not save the original-value backup: " + Diag.UserReason(ex2)));
			}
			return NewPcSystemLogic.TweakVerify(tuple2.Item2, tuple2.Item3, TweakLogic.IsApplied(tw, reg));
		});
	}

	private NewPcResult UndoTweak(NewPcTask t, TweakLogic.Tweak tw, TweakService.RealReg reg, bool admin, IProgress<string> log)
	{
		bool flag = NewPcSystemLogic.FeatureOff(t.Id);
		if (!TweakLogic.IsApplied(tw, reg))
		{
			_now[t.Id] = flag;
			if (!flag)
			{
				return new NewPcResult(NewPcState.Present, "Đang tắt sẵn", "Already off");
			}
			return new NewPcResult(NewPcState.Present, "Đang bật sẵn", "Already on");
		}
		TweakLogic.Store store = TweakService.LoadStore();
		bool flag2 = store.TryGetValue(tw.Id, out var value) && value.Count > 0;
		if (!flag2 && TweakLogic.HasWindowsDefault(tw))
		{
			(string, string) tuple = NewPcSystemLogic.FeatureName(tw);
			log?.Report(L(tuple.Item1 + ": không có bản sao lưu của CA05 — đặt về giá trị mặc định của Windows", tuple.Item2 + ": no CA05 backup — setting the Windows default value"));
		}
		(TweakLogic.Outcome, string) tuple2 = TweakLogic.Undo(tw, reg, store, admin, windowsDefaultIfNoBackup: true, TweakService.SaveStore);
		try
		{
			TweakService.SaveStore(store);
		}
		catch (Exception ex)
		{
			Diag.Log("NewPc", "Error", "Không lưu được bản sao lưu tinh chỉnh: " + Diag.Reason(ex), ex);
		}
		bool flag3 = !TweakLogic.IsApplied(tw, reg);
		_now[t.Id] = !flag3 != flag;
		return NewPcSystemLogic.TweakUndoResult(tuple2.Item1, tuple2.Item2, flag3, flag2, flag);
	}

	private void FitCellForTab()
	{
		if (Host != null)
		{
			Host.Cards.MinCell = (ToggleTab ? 400.0 : 172.0);
		}
	}

	private bool IsToggleCard(PickCardItem it)
	{
		if (!(it.Id == "battery"))
		{
			if (it.Tag is NewPcTask newPcTask)
			{
				return newPcTask.Toggle;
			}
			return false;
		}
		return true;
	}

	private FrameworkElement ToggleRow(PickCardItem it)
	{
		bool flag = it.Id == "battery";
		NewPcTask newPcTask = (flag ? BatteryCurrent() : (it.Tag as NewPcTask));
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
		Border border = PickCard.Logo(it.Id, it.Title, it.Icon, 44.0);
		border.Margin = new Thickness(0.0, 2.0, 12.0, 0.0);
		grid.Children.Add(border);
		StackPanel stackPanel = new StackPanel();
		Grid.SetColumn(stackPanel, 1);
		DockPanel dockPanel = new DockPanel();
		NewPcHelp.Entry entry = NewPcHelp.Of(HelpId(it));
		if (entry != null)
		{
			System.Windows.Controls.Button element = HelpButton(it, entry);
			DockPanel.SetDock(element, Dock.Right);
			dockPanel.Children.Add(element);
		}
		dockPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = it.Title,
			Tag = "title",
			FontSize = 15.0,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		});
		stackPanel.Children.Add(dockPanel);
		var (text, text2, flag2) = ToggleLines(it, newPcTask);
		if (text.Length > 0)
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = text,
				FontSize = 13.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
				Tag = (flag2 ? "why" : "now")
			};
			textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, flag2 ? "WarnBrush" : "TextBrush");
			stackPanel.Children.Add(textBlock);
		}
		if (text2.Length > 0 && text2 != text)
		{
			stackPanel.Children.Add(Muted(new System.Windows.Controls.TextBlock
			{
				Text = text2,
				FontSize = 12.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
			}));
		}
		if (it.Badge.Length > 0 || (newPcTask != null && !flag))
		{
			bool flag3 = it.Badge.Length == 0;
			System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock
			{
				Text = (flag3 ? " " : it.Badge),
				FontSize = 12.0,
				FontWeight = FontWeights.SemiBold,
				TextWrapping = (flag3 ? TextWrapping.NoWrap : TextWrapping.Wrap)
			};
			var (name, name2) = it.BadgeTone switch
			{
				"warn" => ("WarnBrush", "WarnBgBrush"), 
				"err" => ("ErrBrush", "ErrBgBrush"), 
				"ok" => ("OkBrush", "OkBgBrush"), 
				_ => ("TextMutedBrush", "HoverBrush"), 
			};
			textBlock2.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, name);
			Border border2 = new Border
			{
				Child = textBlock2,
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(8.0, 2.0, 8.0, 3.0),
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
				HorizontalAlignment = HorizontalAlignment.Left
			};
			border2.SetResourceReference(Border.BackgroundProperty, name2);
			if (flag3)
			{
				border2.Visibility = Visibility.Hidden;
				border2.Tag = "badgeSlot";
			}
			stackPanel.Children.Add(border2);
		}
		if (it.Pick)
		{
			stackPanel.Children.Add(PickCard.PickPill(HorizontalAlignment.Left));
		}
		grid.Children.Add(stackPanel);
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Bottom
		};
		Grid.SetRow(wrapPanel, 1);
		Grid.SetColumn(wrapPanel, 1);
		wrapPanel.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
		};
		if (newPcTask != null)
		{
			wrapPanel.Children.Add(flag ? BatteryCombo(it) : Segment(it, newPcTask, entry));
		}
		if (flag && entry != null)
		{
			wrapPanel.Children.Add(RecLabel(entry, new Thickness(0.0, 0.0, 12.0, 4.0)));
		}
		if (flag)
		{
			System.Windows.Controls.Button button = ToolsButton("Saver", RereadBattery);
			button.Content = L("Cài đặt pin nâng cao…", "Advanced battery settings…");
			button.FontSize = 13.0;
			button.Height = 34.0;
			button.Padding = new Thickness(12.0, 0.0, 12.0, 0.0);
			button.VerticalContentAlignment = VerticalAlignment.Center;
			button.Margin = new Thickness(0.0, 0.0, 0.0, 4.0);
			button.VerticalAlignment = VerticalAlignment.Top;
			AutomationProperties.SetName(button, L("Mở trang Nguồn & Pin trong Công cụ", "Open the Power & battery page in Tools"));
			wrapPanel.Children.Add(button);
		}
		if (HasFlyout(it))
		{
			System.Windows.Controls.Button opt = new System.Windows.Controls.Button
			{
				Content = L("Tùy chọn…", "Options…"),
				FontSize = 13.0,
				Height = 34.0,
				Padding = new Thickness(12.0, 0.0, 12.0, 0.0),
				VerticalContentAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0),
				VerticalAlignment = VerticalAlignment.Top
			};
			opt.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
			AutomationProperties.SetName(opt, L("Tùy chọn: " + it.Title, "Options: " + it.Title));
			opt.Click += (object _, RoutedEventArgs e) =>
			{
				e.Handled = true;
				OpenFlyout(opt, it);
			};
			wrapPanel.Children.Add(opt);
		}
		grid.Children.Add(wrapPanel);
		return grid;
	}

	private (string Now, string Desc, bool Blocked) ToggleLines(PickCardItem it, NewPcTask t)
	{
		if (t == null)
		{
			return (Now: it.Sub, Desc: "", Blocked: false);
		}
		NewPcState state = t.State;
		bool flag = ((state == NewPcState.NeedsAction || state == NewPcState.Unsupported) ? true : false);
		bool item = flag || _toggleBlock.ContainsKey(t.Id);
		if (it.Id == "battery")
		{
			string text = StatusText(t);
			(string, string) tuple = BatteryModeDesc(t);
			if (!NewPcSystemLogic.BatteryCardUsable(_batModes))
			{
				return (Now: (text.Length > 0) ? L("Hiện tại: " + text, "Now: " + text) : L("Không áp được chế độ pin trên máy này", "Battery modes can't be applied on this PC"), Desc: L(tuple.Item1, tuple.Item2), Blocked: true);
			}
			if (text.Length == 0 && !_batModes.Any((NewPcTask m) => m.Selected || m.State == NewPcState.Present))
			{
				return (Now: L("Hiện tại: máy chưa dùng chế độ pin nào của CA05", "Now: this PC is not using any CA05 battery mode"), Desc: L(tuple.Item1, tuple.Item2), Blocked: item);
			}
			return (Now: (text.Length > 0) ? L("Hiện tại: " + text, "Now: " + text) : "", Desc: L(tuple.Item1, tuple.Item2), Blocked: item);
		}
		string text2 = L(t.SubVi, t.SubEn);
		if (text2.Length == 0)
		{
			NewPcHelp.Entry entry = NewPcHelp.Of(HelpId(it));
			if ((object)entry != null)
			{
				text2 = NewPcHelp.Brief(entry);
			}
		}
		if (t.Id == "wu:block" && !t.WantOn)
		{
			text2 = (NewPcSystemLogic.AllowStore(t) ? L("Giữ Microsoft Store", "Keep Microsoft Store") : L("Chặn cả Microsoft Store", "Block Microsoft Store too")) + ((text2.Length > 0) ? (" · " + text2) : "");
		}
		if (FastStartupOnLocked(t))
		{
			(string, string) fastStartupNeedsHibernate = NewPcPowerRules.FastStartupNeedsHibernate;
			text2 = L(fastStartupNeedsHibernate.Item1, fastStartupNeedsHibernate.Item2) + ((text2.Length > 0) ? ("\n" + text2) : "");
		}
		else if (FastStartupWillEnableHibernate(t))
		{
			text2 = L("Sẽ bật lại Ngủ đông (Khởi động nhanh cần ngủ đông).", "Will turn Hibernate back on (Fast Startup needs hibernation).") + ((text2.Length > 0) ? ("\n" + text2) : "");
		}
		if (t.Toggle)
		{
			return (Now: ToggleNowLine(t), Desc: text2, Blocked: item);
		}
		string text3 = StatusText(t);
		return (Now: (text3.Length > 0) ? L("Hiện tại: " + text3, "Now: " + text3) : "", Desc: text2, Blocked: item);
	}

	internal bool? ToggleNow(NewPcTask t)
	{
		if (t == null)
		{
			return null;
		}
		if (_parts.TryGetValue(t.Id, out var value) && value.Count > 0)
		{
			return NewPcSystemLogic.PartsNow(value);
		}
		if (t.Id == "wu:block")
		{
			if (!_wuSnap.Known)
			{
				return null;
			}
			return !_wuSnap.Hard && !_wuSnap.Soft;
		}
		if (!_now.TryGetValue(t.Id, out var value2))
		{
			return null;
		}
		return value2;
	}

	private FrameworkElement Segment(PickCardItem it, NewPcTask t, NewPcHelp.Entry help)
	{
		ToggleDef? toggleDef = _toggleDefs.FirstOrDefault((ToggleDef d) => d.Id == t.Id);
		if ((object)toggleDef != null && toggleDef.OnOnly && !t.WantOn)
		{
			t.Options["want"] = "on";
			SaveOptions(t);
		}
		int num = ((help == null || _toggleBlock.ContainsKey(t.Id)) ? (-1) : ((!help.RecommendOn) ? 1 : 0));
		bool? flag = ToggleNow(t);
		int nowIdx = ((!flag.HasValue) ? (-1) : ((!flag.Value) ? 1 : 0));
		int num2 = (t.Selected ? ((!t.WantOn) ? 1 : 0) : nowIdx);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Tag = "seg",
			Margin = new Thickness(0.0, 0.0, 10.0, 4.0),
			VerticalAlignment = VerticalAlignment.Top
		};
		AutomationProperties.SetName(stackPanel, L("Chọn cho " + it.Title, "Choice for " + it.Title));
		string[] array = new string[2] { "Bật", "Tắt" };
		string[] array2 = new string[2] { "On", "Off" };
		bool flag2 = _toggleDefs.FirstOrDefault((ToggleDef d) => d.Id == t.Id)?.OnOnly ?? false;
		for (int num3 = 0; num3 < 2; num3++)
		{
			int k = num3;
			bool isEnabled = !Busy && it.Enabled && (k != 0 || !FastStartupOnLocked(t)) && !((k == 1) & flag2);
			System.Windows.Controls.Button button = new System.Windows.Controls.Button
			{
				Content = L(array[num3], array2[num3]),
				FontSize = 13.0,
				MinWidth = 84.0,
				Height = 34.0,
				Padding = new Thickness(14.0, 0.0, 14.0, 0.0),
				VerticalContentAlignment = VerticalAlignment.Center,
				Margin = new Thickness((num3 != 0) ? 4 : 0, 0.0, 0.0, 0.0),
				IsEnabled = isEnabled,
				Tag = ((k == num2) ? "pressed" : null)
			};
			if ((k == 1) & flag2)
			{
				button.ToolTip = L("CA05 chỉ bật chức năng này khi máy chưa có; không tắt chế độ ngủ của máy.", "CA05 only turns this on when the PC lacks it; it never turns off the PC's sleep mode.");
				ToolTipService.SetShowOnDisabled(button, value: true);
			}
			button.SetResourceReference(FrameworkElement.StyleProperty, (k == num2) ? "HubBtnMain" : "HubBtnSoft");
			AutomationProperties.SetName(button, L(it.Title + ": " + array[num3], it.Title + ": " + array2[num3]));
			AutomationProperties.SetItemStatus(button, (k == num2) ? L("Đang chọn", "Selected") : "");
			button.Click += (object _, RoutedEventArgs e) =>
			{
				e.Handled = true;
				SetToggle(it, (k == nowIdx) ? 2 : k);
			};
			StackPanel stackPanel2 = new StackPanel
			{
				Margin = button.Margin
			};
			button.Margin = new Thickness(0.0);
			stackPanel2.Children.Add(button);
			if (k == num)
			{
				stackPanel2.Children.Add(RecLabel(help, new Thickness(0.0, 3.0, 0.0, 0.0)));
			}
			else if (k == 0 && num < 0)
			{
				stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = " ",
					FontSize = 11.5,
					Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
					Visibility = Visibility.Hidden
				});
			}
			stackPanel.Children.Add(stackPanel2);
		}
		return stackPanel;
	}

	private (string Vi, string En) BatteryModeDesc(NewPcTask t)
	{
		if (t != null && !t.WantOn)
		{
			return NewPcSystemLogic.BatteryRestoreBrief;
		}
		BatteryMode? m = NewPcSystemLogic.BatteryModeOf(t);
		(string, string) tuple = NewPcSystemLogic.BatteryModeBrief(m);
		(string, string) tuple2 = NewPcSystemLogic.BatteryModeSpec(m, BatteryHibOff());
		return (Vi: tuple.Item1 + "\n" + tuple2.Item1, En: tuple.Item2 + "\n" + tuple2.Item2);
	}

	private static DataTemplate BatTemplate()
	{
		if (_batTemplate != null)
		{
			return _batTemplate;
		}
		FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(StackPanel));
		frameworkElementFactory.SetValue(FrameworkElement.MaxWidthProperty, 460.0);
		FrameworkElementFactory frameworkElementFactory2 = new FrameworkElementFactory(typeof(System.Windows.Controls.TextBlock));
		frameworkElementFactory2.SetBinding(System.Windows.Controls.TextBlock.TextProperty, new Binding("Name"));
		frameworkElementFactory2.SetValue(System.Windows.Controls.TextBlock.FontWeightProperty, FontWeights.SemiBold);
		frameworkElementFactory2.SetValue(System.Windows.Controls.TextBlock.TextWrappingProperty, TextWrapping.Wrap);
		frameworkElementFactory.AppendChild(frameworkElementFactory2);
		(string, double)[] array = new (string, double)[2]
		{
			("Brief", 12.5),
			("Spec", 11.5)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, double) tuple = array[i];
			string item = tuple.Item1;
			double item2 = tuple.Item2;
			FrameworkElementFactory frameworkElementFactory3 = new FrameworkElementFactory(typeof(System.Windows.Controls.TextBlock));
			frameworkElementFactory3.SetBinding(System.Windows.Controls.TextBlock.TextProperty, new Binding(item));
			frameworkElementFactory3.SetValue(System.Windows.Controls.TextBlock.FontSizeProperty, item2);
			frameworkElementFactory3.SetValue(System.Windows.Controls.TextBlock.TextWrappingProperty, TextWrapping.Wrap);
			frameworkElementFactory3.SetValue(FrameworkElement.MarginProperty, new Thickness(0.0, 2.0, 0.0, 0.0));
			frameworkElementFactory3.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextMutedBrush");
			frameworkElementFactory3.SetBinding(UIElement.VisibilityProperty, new Binding("IsEnabled")
			{
				RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ComboBoxItem), 1),
				Converter = new BooleanToVisibilityConverter(),
				FallbackValue = Visibility.Collapsed
			});
			frameworkElementFactory.AppendChild(frameworkElementFactory3);
		}
		_batTemplate = new DataTemplate(typeof(BatOpt))
		{
			VisualTree = frameworkElementFactory
		};
		_batTemplate.Seal();
		return _batTemplate;
	}

	private FrameworkElement BatteryCombo(PickCardItem it)
	{
		ComboBox cb = new ComboBox
		{
			FontSize = 13.0,
			MinWidth = 300.0,
			Padding = new Thickness(8.0, 5.0, 8.0, 5.0),
			IsEnabled = !Busy,
			ItemTemplate = BatTemplate()
		};
		Style style = new Style(typeof(ComboBoxItem));
		style.Setters.Add(new Setter(UIElement.IsEnabledProperty, new Binding("Enabled")));
		style.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding("Name")));
		style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8.0, 6.0, 8.0, 6.0)));
		cb.ItemContainerStyle = style;
		AutomationProperties.SetName(cb, L("Chế độ pin", "Battery mode"));
		foreach (NewPcTask batMode in _batModes)
		{
			BatteryMode? m = NewPcSystemLogic.BatteryModeOf(batMode);
			(string, string) tuple = NewPcSystemLogic.BatteryModeBrief(m);
			(string, string) tuple2 = NewPcSystemLogic.BatteryModeSpec(m, BatteryHibOff());
			cb.Items.Add(new BatOpt(L(batMode.Vi, batMode.En), L(tuple.Item1, tuple.Item2), L(tuple2.Item1, tuple2.Item2), batMode, batMode.Plannable || batMode.Selected || batMode.State == NewPcState.Present));
		}
		(string, string) batteryRestoreBrief = NewPcSystemLogic.BatteryRestoreBrief;
		cb.Items.Add(new BatOpt(L("Khôi phục thiết lập nguồn mặc định của Windows", "Restore the Windows default power settings"), L(batteryRestoreBrief.Item1, batteryRestoreBrief.Item2), null, null, it.Enabled));
		NewPcTask newPcTask = BatteryCurrent();
		NewPcTask item = _batModes.FirstOrDefault((NewPcTask newPcTask2) => newPcTask2.State == NewPcState.Present);
		ComboBox comboBox = cb;
		int selectedIndex;
		if (_batModes.Any((NewPcTask newPcTask2) => newPcTask2.Selected))
		{
			selectedIndex = ((newPcTask != null && !newPcTask.WantOn) ? (cb.Items.Count - 1) : _batModes.IndexOf(newPcTask));
		}
		else
		{
			selectedIndex = _batModes.IndexOf(item);
		}
		comboBox.SelectedIndex = selectedIndex;
		cb.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			if (!Busy && cb.SelectedIndex >= 0)
			{
				int selectedIndex2 = cb.SelectedIndex;
				if (selectedIndex2 == cb.Items.Count - 1)
				{
					SetToggle(it, 1);
				}
				else
				{
					NewPcTask mode = ((BatOpt)cb.Items[selectedIndex2]).Mode;
					if (mode != null)
					{
						_batPick = mode;
						SetToggle(it, (mode.State == NewPcState.Present) ? 2 : 0);
					}
				}
			}
		};
		System.Windows.Controls.TextBlock element = Muted(new System.Windows.Controls.TextBlock
		{
			Text = L("Chọn chế độ…", "Pick a mode…"),
			FontSize = 13.0,
			IsHitTestVisible = false,
			Margin = new Thickness(10.0, 0.0, 28.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Tag = "hint",
			Visibility = ((cb.SelectedIndex >= 0) ? Visibility.Collapsed : Visibility.Visible)
		});
		return new Grid
		{
			Margin = new Thickness(0.0, 0.0, 10.0, 4.0),
			Children = 
			{
				(UIElement)cb,
				(UIElement)element
			}
		};
	}

	private static string HelpId(PickCardItem it)
	{
		return it.Id;
	}

	private System.Windows.Controls.TextBlock RecLabel(NewPcHelp.Entry e, Thickness margin)
	{
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = NewPcHelp.RecLabel(e),
			FontSize = 11.5,
			FontWeight = FontWeights.SemiBold,
			Tag = "rec",
			Margin = margin,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "AccentBrush");
		AutomationProperties.SetName(textBlock, L("Gợi ý: " + textBlock.Text, "Suggestion: " + textBlock.Text));
		return textBlock;
	}

	private System.Windows.Controls.Button HelpButton(PickCardItem it, NewPcHelp.Entry e)
	{
		FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(Border))
		{
			Name = "bd"
		};
		frameworkElementFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(12.0));
		frameworkElementFactory.SetValue(Border.BackgroundProperty, Brushes.Transparent);
		FrameworkElementFactory frameworkElementFactory2 = new FrameworkElementFactory(typeof(ContentPresenter));
		frameworkElementFactory2.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
		frameworkElementFactory2.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
		frameworkElementFactory.AppendChild(frameworkElementFactory2);
		ControlTemplate controlTemplate = new ControlTemplate(typeof(System.Windows.Controls.Button))
		{
			VisualTree = frameworkElementFactory
		};
		Trigger trigger = new Trigger
		{
			Property = UIElement.IsMouseOverProperty,
			Value = true
		};
		trigger.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("HoverBrush"), "bd"));
		trigger.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("AccentBrush")));
		Trigger trigger2 = new Trigger
		{
			Property = UIElement.IsKeyboardFocusedProperty,
			Value = true
		};
		trigger2.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("AccentBrush")));
		controlTemplate.Triggers.Add(trigger);
		controlTemplate.Triggers.Add(trigger2);
		System.Windows.Controls.TextBlock content = new System.Windows.Controls.TextBlock
		{
			Text = "\ue946",
			FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = 15.0
		};
		System.Windows.Controls.Button b = new System.Windows.Controls.Button
		{
			Template = controlTemplate,
			Content = content,
			Width = 24.0,
			Height = 24.0,
			Margin = new Thickness(8.0, -1.0, -4.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top,
			Tag = "help",
			Cursor = Cursors.Hand
		};
		b.SetResourceReference(Control.ForegroundProperty, "TextMutedBrush");
		AutomationProperties.SetName(b, L("Giải thích: " + it.Title, "Explanation: " + it.Title));
		AutomationProperties.SetHelpText(b, $"{NewPcHelp.OnText(e)} {NewPcHelp.OffText(e)} {NewPcHelp.WhyText(e)}");
		b.ToolTip = L("Giải thích chi tiết", "Details");
		ToolTipService.SetInitialShowDelay(b, 250);
		b.Click += (object _, RoutedEventArgs ev) =>
		{
			ev.Handled = true;
			ShowHelp(b, it, e);
		};
		b.MouseLeftButtonUp += (object _, MouseButtonEventArgs ev) =>
		{
			ev.Handled = true;
		};
		return b;
	}

	internal StackPanel HelpPanel(PickCardItem it, NewPcHelp.Entry e)
	{
		bool flag = it.Id == "battery";
		StackPanel p = new StackPanel
		{
			Tag = "helpPanel"
		};
		p.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = it.Title,
			FontSize = 15.0,
			FontWeight = FontWeights.Bold,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		});
		Part(flag ? L("Khi chọn một chế độ", "When a mode is picked") : L("Khi Bật", "When On"), NewPcHelp.OnText(e));
		Part(flag ? L("Khi khôi phục mặc định", "When restoring defaults") : L("Khi Tắt", "When Off"), NewPcHelp.OffText(e));
		Part(L("Nên chọn", "Recommendation"), NewPcHelp.WhyText(e));
		Part(L("Khởi động lại / Hoàn tác", "Restart / Undo"), NewPcHelp.UndoText(e));
		return p;
		void Part(string head, string body)
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = head,
				FontSize = 13.0,
				FontWeight = FontWeights.SemiBold,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 8.0, 0.0, 1.0)
			};
			textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "AccentBrush");
			p.Children.Add(textBlock);
			System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock
			{
				Text = body,
				FontSize = 13.0,
				TextWrapping = TextWrapping.Wrap,
				LineHeight = 19.0
			};
			textBlock2.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextBrush");
			p.Children.Add(textBlock2);
		}
	}

	private void ShowHelp(FrameworkElement anchor, PickCardItem it, NewPcHelp.Entry e)
	{
		StackPanel stackPanel = HelpPanel(it, e);
		System.Windows.Controls.Button close = new System.Windows.Controls.Button
		{
			Content = L("Đóng", "Close"),
			Padding = new Thickness(14.0, 5.0, 14.0, 5.0),
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Right
		};
		close.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		close.Click += (object _, RoutedEventArgs __) =>
		{
			_fly.IsOpen = false;
		};
		stackPanel.Children.Add(close);
		Border border = new Border
		{
			Child = new ScrollViewer
			{
				Content = stackPanel,
				MaxHeight = FlyoutMaxHeight(anchor),
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto
			},
			Width = 440.0,
			Padding = new Thickness(16.0, 12.0, 16.0, 12.0),
			CornerRadius = new CornerRadius(10.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(0.0, 4.0, 8.0, 8.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineStrongBrush");
		AutomationProperties.SetName(border, L("Giải thích: " + it.Title, "Explanation: " + it.Title));
		ShowFly(anchor, border);
		Dispatcher.BeginInvoke((Action)(() =>
		{
			close.Focus();
		}), DispatcherPriority.Input);
	}

	private static NewPcTab TweakTab(string tweakId)
	{
		if (!WinGroupOf.ContainsKey("tweak:" + tweakId))
		{
			return NewPcTab.Tweaks;
		}
		return NewPcTab.Windows;
	}

	private static (int Rank, string Title) GroupOf(PickCardItem it)
	{
		if (WinGroupOf.TryGetValue(it.Id, out var k))
		{
			int num = Array.FindIndex(WinGroups, ((string Key, string Vi, string En) g) => g.Key == k);
			return (Rank: num, Title: L(WinGroups[num].Vi, WinGroups[num].En));
		}
		if (it.Tag is NewPcTask { Tab: NewPcTab.Tweaks } newPcTask)
		{
			TweakLogic.Tweak tweak = NewPcSystemLogic.TweaksOf(newPcTask).FirstOrDefault();
			if (tweak != null)
			{
				return (Rank: (int)(100 + tweak.Group), Title: TweakLogic.GroupName(tweak.Group));
			}
			return (Rank: 200, Title: L("Hệ thống", "System"));
		}
		if (it.Tag is NewPcTask { Tab: NewPcTab.Components } newPcTask2)
		{
			string text = NewPcRuntimes.GroupOfTask(newPcTask2.Id);
			if (text != null)
			{
				int num2 = NewPcRuntimes.GroupRank(text);
				if (num2 >= 0)
				{
					return (Rank: 300 + num2, Title: L(NewPcRuntimes.Groups[num2].Vi, NewPcRuntimes.Groups[num2].En));
				}
			}
		}
		return (Rank: -1, Title: null);
	}

	private static List<PickCardItem> OrderByGroup(List<PickCardItem> list)
	{
		return list.OrderBy((PickCardItem it) => GroupOf(it).Rank).ThenBy((PickCardItem it) =>
		{
			string id = it.Id;
			if (id == "battery")
			{
				return 0;
			}
			return (id == "win:faststartup") ? 1 : 2;
		}).ToList();
	}

	private double HeaderWidth()
	{
		PickCardGrid cards = Host.Cards;
		double num = cards.Scroll.ActualWidth - SystemParameters.VerticalScrollBarWidth - cards.Panel.Margin.Left - cards.Panel.Margin.Right - 1.0 - 10.0;
		if (!(num > 100.0))
		{
			return double.NaN;
		}
		return num;
	}

	private void PlaceGroupHeaders()
	{
		WrapPanel panel = Host.Cards.Panel;
		foreach (GroupHeader item2 in panel.Children.OfType<GroupHeader>().ToList())
		{
			panel.Children.Remove(item2);
		}
		if (!_headerHook)
		{
			_headerHook = true;
			Host.Cards.Scroll.SizeChanged += (object _, SizeChangedEventArgs __) =>
			{
				double full = HeaderWidth();
				foreach (GroupHeader item3 in Host.Cards.Panel.Children.OfType<GroupHeader>())
				{
					item3.Full = full;
					item3.CoerceValue(FrameworkElement.WidthProperty);
				}
				FillLastRows();
			};
		}
		if ((!ToggleTab && !(_chip == "comp")) || Host.Cards.Built < Host.Cards.Total)
		{
			return;
		}
		string text = null;
		foreach (PickCard item4 in panel.Children.OfType<PickCard>().ToList())
		{
			if (item4.Tag is PickCardItem it)
			{
				string item = GroupOf(it).Title;
				if (item != null && !(item == text))
				{
					text = item;
					System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
					{
						Text = item,
						FontSize = 14.0,
						FontWeight = FontWeights.SemiBold,
						TextWrapping = TextWrapping.Wrap
					};
					textBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextMutedBrush");
					GroupHeader groupHeader = new GroupHeader
					{
						Child = textBlock,
						Margin = new Thickness(0.0, 8.0, 10.0, 6.0),
						Full = HeaderWidth()
					};
					AutomationProperties.SetName(groupHeader, item);
					AutomationProperties.SetHeadingLevel(groupHeader, AutomationHeadingLevel.Level2);
					panel.Children.Insert(panel.Children.IndexOf(item4), groupHeader);
					groupHeader.CoerceValue(FrameworkElement.WidthProperty);
				}
			}
		}
		FillLastRows();
	}

	private void FillLastRows()
	{
		if (!ToggleTab || Host.Cards.Built < Host.Cards.Total)
		{
			return;
		}
		PickCardGrid cards = Host.Cards;
		double num = cards.Scroll.ActualWidth - SystemParameters.VerticalScrollBarWidth - cards.Panel.Margin.Left - cards.Panel.Margin.Right - 1.0;
		if (num < 150.0)
		{
			return;
		}
		(int, double) tuple = WizardLogic.Columns(num, cards.MinCell, 10.0);
		int cols = tuple.Item1;
		double cw = tuple.Item2;
		List<PickCard> group = new List<PickCard>();
		foreach (object child in cards.Panel.Children)
		{
			if (child is GroupHeader)
			{
				Flush();
			}
			else if (child is PickCard item)
			{
				group.Add(item);
			}
		}
		Flush();
		void Flush()
		{
			double num2 = WizardLogic.LastRowWidth(group.Count, cols, cw, 10.0);
			for (int i = 0; i < group.Count; i++)
			{
				group[i].Width = ((i >= group.Count - group.Count % cols) ? num2 : cw);
			}
			group.Clear();
		}
	}

	private FrameworkElement BuildTabBar()
	{
		DockPanel dockPanel = new DockPanel();
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = L("Thứ tự & luật nâng cao…", "Order & advanced rules…"),
			Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 12.0, 20.0, 0.0)
		};
		button.SetResourceReference(FrameworkElement.StyleProperty, "HubBtnSoft");
		AutomationProperties.SetName(button, L("Thứ tự chạy và luật nếu-thì cho kỹ thuật viên", "Run order and if-then rules for technicians"));
		button.Click += (object _, RoutedEventArgs __) =>
		{
			OpenAdvanced();
		};
		DockPanel dockPanel2 = new DockPanel();
		DockPanel.SetDock(button, Dock.Right);
		dockPanel2.Children.Add(button);
		dockPanel2.Children.Add(_tabs);
		_tabBar = new Border
		{
			Child = dockPanel2
		};
		AutomationProperties.SetName(_tabs, L("Nhóm thiết lập", "Setup groups"));
		DockPanel.SetDock(_tabBar, Dock.Top);
		dockPanel.Children.Add(_tabBar);
		dockPanel.Children.Add(Host);
		Host.Chips.Host.Visibility = Visibility.Collapsed;
		DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, typeof(UIElement)).AddValueChanged(Host.Steps, (object? _, EventArgs __) =>
		{
			_tabBar.Visibility = ((Host.Steps.Visibility == Visibility.Visible) ? Visibility.Collapsed : Visibility.Visible);
		});
		PaintTabs();
		return dockPanel;
	}

	internal int TabCount(string key)
	{
		if (!(key == "bext"))
		{
			return NewPcBrowserExt.CountCollapsed(Tasks.Where((NewPcTask t) => !t.Id.StartsWith("battery:", StringComparison.Ordinal) && ChipOf(t.Tab) == key)) + ((key == "win" && _batModes.Any((NewPcTask m) => m.Selected)) ? 1 : 0);
		}
		return Enumerable.Count(Tasks, (NewPcTask t) => NewPcBrowserExt.IsChild(t) && t.Selected && t.Plannable);
	}

	private void PaintTabs()
	{
		string text = _chip + "|" + string.Join(",", ChipDefs.Select((ChipItem d) => TabCount(d.Key)));
		if (text == _tabSig)
		{
			return;
		}
		_tabSig = text;
		_tabs.Children.Clear();
		ChipItem[] chipDefs = ChipDefs;
		foreach (ChipItem chipItem in chipDefs)
		{
			string k = chipItem.Key;
			int num2 = TabCount(k);
			Border border = ChipBar.MakeChip((num2 > 0) ? L($"{chipItem.Vi} · {num2}", $"{chipItem.En} · {num2}") : L(chipItem.Vi, chipItem.En), k == _chip, () =>
			{
				PickTab(k);
			});
			border.Margin = new Thickness(0.0, 0.0, 8.0, 6.0);
			((System.Windows.Controls.TextBlock)border.Child).FontSize = 14.0;
			border.Padding = new Thickness(16.0, 7.0, 16.0, 8.0);
			AutomationProperties.SetName(border, (num2 > 0) ? L($"{chipItem.Vi}, đã chọn {num2}", $"{chipItem.En}, {num2} selected") : L(chipItem.Vi, chipItem.En));
			_tabs.Children.Add(border);
		}
	}

	internal void PickTab(string key)
	{
		if (ChipDefs.Any((ChipItem d) => d.Key == key))
		{
			_chip = key;
			Prefs?.Set("newpc.chip", key);
			PaintTabs();
			FitCellForTab();
			Host?.Refilter();
			Dispatcher.BeginInvoke(new Action(DecorateCards), DispatcherPriority.Loaded);
		}
	}

	private static async Task<bool?> ReadPower(Func<PowerStorageTweaksInfo, bool> f)
	{
		try
		{
			return f(await SystemRepairService.GetPowerStorageTweaksInfoAsync());
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.toggle.power", ex);
			return null;
		}
	}

	private static async Task<bool?> ReadSys(Func<SystemTweaksState, bool> f)
	{
		try
		{
			return f(await SystemRepairService.GetSystemTweaksStateAsync());
		}
		catch (Exception ex)
		{
			Diag.Silent("NewPc.toggle.sys", ex);
			return null;
		}
	}

	private static Task<bool?> ReadBl(BitLockerService.Block b)
	{
		return Task.Run(() =>
		{
			try
			{
				return !BitLockerService.IsBlocked(b);
			}
			catch (Exception ex)
			{
				Diag.Silent("NewPc.toggle.bl", ex);
				return (bool?)null;
			}
		});
	}

	private static Task SetBl(BitLockerService.Block b, bool on)
	{
		return Task.Run(() =>
		{
			Tuple<bool, string> tuple = BitLockerService.SetBlock(b, !on);
			if (!tuple.Item1)
			{
				throw new InvalidOperationException(tuple.Item2);
			}
		});
	}

	private void BuildToggles()
	{
		int order = 100;
		Add(new ToggleDef("win:hibernate", NewPcTab.Windows, "Ngủ đông (Hibernate)", "Hibernate", "Tắt để giải phóng tệp hiberfil.sys trên ổ C:", "Turn off to free hiberfil.sys on drive C:", NeedsRestart: false, () => ReadPower((PowerStorageTweaksInfo i) => i.IsHibernateEnabled), (bool on) => SystemRepairService.SetHibernateStateAsync(on)));
		Add(new ToggleDef("win:faststartup", NewPcTab.Windows, "Khởi động nhanh (Fast Startup)", "Fast Startup", "Tắt nếu máy cài song song hệ điều hành khác hoặc hay lỗi khi bật", "Turn off for dual boot or if the PC misbehaves after power-on", NeedsRestart: false, () => ReadPower((PowerStorageTweaksInfo i) => i.IsFastStartupEnabled), (bool on) => SystemRepairService.SetFastStartupStateAsync(on)));
		Add(new ToggleDef("win:sleeps3", NewPcTab.Windows, "Nút Sleep (chế độ ngủ)", "Sleep button", "Máy đã có thì hiện Đã có; chưa có thì CA05 ép bật, không bật được thì báo không hỗ trợ", "Shows Already when the PC has it; otherwise CA05 forces it on, or reports not supported", NeedsRestart: true, () => Task.Run((Func<bool?>)(() => SleepS3Service.Ready())), (bool on) => Task.Run((Action)SleepS3Service.Enable), null, S3Block, () => Task.Run((Func<bool>)SleepS3Service.RestartPending), (bool want) => Task.FromResult(want ? (((string, string)?)null) : new (string, string)?(("CA05 không tắt chế độ ngủ của máy", "CA05 does not turn off the PC's sleep mode"))), () => Task.Run((Func<bool>)SleepS3Service.Fixable), OnOnly: true));
		Add(new ToggleDef("win:autobright", NewPcTab.Windows, "Tự đổi độ sáng màn hình", "Automatic screen brightness", "Tắt = màn hình không tự sáng / tối theo ánh sáng phòng, theo nền sáng / tối (Intel DPST, AMD Vari-Bright), khi Tiết kiệm pin", "Off = the screen no longer brightens / dims with room light, light / dark content (Intel DPST, AMD Vari-Bright) or Energy Saver", NeedsRestart: true, ReadScreenDim, (bool on) => Task.Run(() =>
		{
			string text;
			if (on)
			{
				(text, _) = ScreenDimmingService.TurnOn();
			}
			else
			{
				(text, _) = ScreenDimmingService.TurnAllOff();
			}
			if (text != null)
			{
				throw new InvalidOperationException(text);
			}
		}), null, null, () => Task.Run(() => ScreenDimmingService.RestartPending)));
		Add(new ToggleDef("win:vntime", NewPcTab.Windows, "Giờ Việt Nam (múi giờ UTC+7, chỉnh giờ chuẩn)", "Vietnam time (UTC+7 time zone, correct clock)", "Ép múi giờ Hà Nội, tắt tự đổi múi giờ, đồng bộ giờ chuẩn — kể cả khi Windows không tự cập nhật được", "Forces the Hanoi time zone, turns off automatic time zone and syncs the correct time — even when Windows cannot update it", NeedsRestart: false, ReadVnTime, (bool _) => Task.CompletedTask, null, null, null, (bool want) => Task.FromResult(want ? (((string, string)?)null) : new (string, string)?(("CA05 không đổi sang múi giờ khác", "CA05 does not switch to another time zone"))), null, OnOnly: true, (bool _) => Task.Run(() =>
		{
			VnTimeOutcome vnTimeOutcome = VnTimeLogic.Run(new VnTimeEnv());
			return new NewPcResult(vnTimeOutcome.State, vnTimeOutcome.Vi, vnTimeOutcome.En);
		})));
		Add(new ToggleDef("win:telemetry", NewPcTab.Windows, "Gửi dữ liệu chẩn đoán (Telemetry)", "Diagnostic data (Telemetry)", "Tắt = giảm dữ liệu gửi về Microsoft", "Off = less data sent to Microsoft", NeedsRestart: false, () => ReadPower((PowerStorageTweaksInfo i) => !i.IsTelemetryDisabled), (bool on) => SystemRepairService.SetTelemetryStateAsync(!on)));
		Add(new ToggleDef("sys:classicmenu", NewPcTab.Tweaks, "Menu chuột phải kiểu cũ (Windows 10)", "Classic right-click menu (Windows 10)", "Bật = menu đầy đủ ngay, không qua \"Hiện thêm tùy chọn\"", "On = full menu at once, no \"Show more options\"", NeedsRestart: false, () => ReadSys((SystemTweaksState s) => s.IsClassicContextMenuEnabled), (bool on) => SystemRepairService.SetClassicContextMenuStateAsync(on), () => Environment.OSVersion.Version.Build >= 22000));
		Add(new ToggleDef("sys:gamedvr", NewPcTab.Tweaks, "Ghi hình nền Game DVR", "Game DVR background recording", "Tắt = bớt tải khi chơi game", "Off = less load while gaming", NeedsRestart: false, () => ReadSys((SystemTweaksState s) => !s.IsGameDvrDisabled), (bool on) => SystemRepairService.SetGameDvrStateAsync(!on)));
		Add(new ToggleDef("sys:dualboot", NewPcTab.Tweaks, "Giờ UTC khi cài song song Linux", "UTC clock for Linux dual boot", "Bật khi máy cài song song Linux để giờ không bị lệch", "Turn on when dual-booting Linux so the clock does not drift", NeedsRestart: true, () => ReadSys((SystemTweaksState s) => s.IsDualBootTimeFixEnabled), (bool on) => SystemRepairService.SetDualBootTimeFixAsync(on)));
		Executors.Add(new SysExecutor((NewPcTask t) => _toggleDefs.Any((ToggleDef d) => d.Id == t.Id), RunToggleAsync));
		DetectTogglesAsync();
		void Add(ToggleDef d)
		{
			_toggleDefs.Add(d);
			NewPcTask newPcTask = new NewPcTask
			{
				Id = d.Id,
				Tab = d.Tab,
				Stage = NewPcStage.Tweak,
				Order = order++,
				Vi = d.Vi,
				En = d.En,
				SubVi = d.SubVi,
				SubEn = d.SubEn,
				IconKey = ((d.Tab == NewPcTab.Windows) ? "power" : "tweak"),
				SystemTask = true,
				Toggle = true,
				NeedsRestart = d.NeedsRestart
			};
			LoadOptions(newPcTask);
			if (d.OnOnly && (!newPcTask.Options.TryGetValue("want", out var value) || value != "on"))
			{
				newPcTask.Options["want"] = "on";
				SaveOptions(newPcTask);
			}
			newPcTask.Set(NewPcState.Pending, "Đang kiểm tra…", "Checking…");
			Tasks.Add(newPcTask);
		}
	}

	private static Task<(string Vi, string En)?> S3Block()
	{
		return Task.Run(() =>
		{
			SleepS3Service.VerifyAfterReboot();
			return SleepS3Service.AutoUndone ? new (string, string)?(("Đã tự hoàn tác: sau khởi động lại máy vẫn không có S3 — khởi động lại lần nữa để về Modern Standby", "Undone automatically: S3 was still missing after the restart — restart again to return to Modern Standby")) : SleepS3Logic.BlockReason(SleepS3Service.Support(), SleepS3Service.Fixable());
		});
	}

	private static Task<bool?> ReadVnTime()
	{
		return Task.Run(() =>
		{
			try
			{
				var (liveTz, autoTzOn, driftSeconds) = VnTimeEnv.Probe();
				return VnTimeLogic.IsMet(liveTz, autoTzOn, driftSeconds);
			}
			catch (Exception ex)
			{
				Diag.Silent("NewPc.toggle.vntime", ex);
				return (bool?)null;
			}
		});
	}

	private static Task<bool?> ReadScreenDim()
	{
		return Task.Run(() =>
		{
			try
			{
				return !ScreenDimmingService.AllOff();
			}
			catch (Exception ex)
			{
				Diag.Silent("NewPc.toggle.screendim", ex);
				return (bool?)null;
			}
		});
	}

	private async Task DetectTogglesAsync()
	{
		bool admin = ElevationService.IsElevated;
		(string Vi, string En) why = default;
		foreach (ToggleDef d in _toggleDefs)
		{
			NewPcTask t = Tasks.FirstOrDefault((NewPcTask x) => x.Id == d.Id);
			if (t == null)
			{
				continue;
			}
			bool flag = true;
			try
			{
				flag = d.Applicable?.Invoke() ?? true;
			}
			catch (Exception ex)
			{
				Diag.Silent("NewPc.toggle.applicable", ex);
			}
			if (!flag)
			{
				_toggleBlock[d.Id] = new NewPcResult(NewPcState.Unsupported, "Máy này không có mục này", "Not available on this PC");
			}
			else if (!admin)
			{
				_toggleBlock[d.Id] = new NewPcResult(NewPcState.NeedsAction, "Cần quyền quản trị: mở CA05 bằng quyền quản trị", "Needs administrator rights: run CA05 as administrator");
			}
			else
			{
				bool flag2 = d.Block != null;
				if (flag2)
				{
					(string, string)? tuple = await d.Block();
					int num;
					if (tuple.HasValue)
					{
						why = tuple.GetValueOrDefault();
						num = 1;
					}
					else
					{
						num = 0;
					}
					flag2 = (byte)num != 0;
				}
				if (flag2)
				{
					_toggleBlock[d.Id] = new NewPcResult(NewPcState.Unsupported, why.Vi, why.En);
				}
				why = default;
			}
			Dictionary<string, bool?> now = _now;
			string id = d.Id;
			now[id] = await d.Read();
			if (!Busy)
			{
				ToggleRecalc(t);
			}
		}
		if (!Busy)
		{
			EnforcePowerRule();
			PaintAll();
		}
	}

	private bool ToggleUsable(NewPcTask t)
	{
		bool flag = !_toggleBlock.ContainsKey(t.Id);
		if (flag)
		{
			NewPcState state = t.State;
			bool flag2 = ((state == NewPcState.NeedsAction || state == NewPcState.Unsupported) ? true : false);
			flag = !flag2;
		}
		if (!flag)
		{
			return t.Selected;
		}
		return true;
	}

	private void ToggleRecalc(NewPcTask t)
	{
		if (Busy || !t.Toggle)
		{
			return;
		}
		if (t.Id == "wu:block")
		{
			WuRecalc(t);
			DropNoChange(t);
			return;
		}
		if (_toggleBlock.TryGetValue(t.Id, out var value))
		{
			SetResult(t, value);
			t.Options.Remove("alreadyMet");
			if (t.Selected)
			{
				t.Selected = false;
				if (_items.TryGetValue(t.Id, out var value2))
				{
					value2.Selected = false;
				}
			}
			return;
		}
		if (!_now.TryGetValue(t.Id, out var value3) || !value3.HasValue)
		{
			t.Set(NewPcState.Pending, "Đang kiểm tra…", "Checking…");
			return;
		}
		int num;
		bool num2;
		if (_parts.TryGetValue(t.Id, out var value4))
		{
			num = ((value4.Count > 0) ? 1 : 0);
			if (num != 0)
			{
				num2 = NewPcSystemLogic.PartsSatisfied(value4, t.WantOn);
				goto IL_010c;
			}
		}
		else
		{
			num = 0;
		}
		num2 = value3 == t.WantOn;
		goto IL_010c;
		IL_010c:
		bool flag = num2;
		bool? flag2 = ((num != 0) ? NewPcSystemLogic.PartsNow(value4) : value3);
		string vi;
		string en;
		if (flag2.HasValue)
		{
			if (!flag2.Value)
			{
				vi = "Đang tắt";
				en = "Currently off";
			}
			else
			{
				vi = "Đang bật";
				en = "Currently on";
			}
		}
		else
		{
			vi = "Bật một phần";
			en = "Partly on";
		}
		t.Set(flag ? NewPcState.Present : NewPcState.Pending, vi, en);
		DropNoChange(t);
	}

	private void DropNoChange(NewPcTask t)
	{
		if (NewPcSystemLogic.DropUnchanged(t))
		{
			t.Options["alreadyMet"] = "1";
			if (_items.TryGetValue(t.Id, out var value))
			{
				value.Selected = false;
			}
		}
	}

	private void WuRecalc(NewPcTask wu)
	{
		if (_wuSnap.Known || !ElevationService.IsElevated)
		{
			NewPcResult r = NewPcSystemLogic.WuPrecheck(_wuSnap.Admin, _wuSnap.Managed, NewPcSystemLogic.AllowStore(wu), _wuSnap.Hard, _wuSnap.Soft);
			bool flag = !wu.WantOn;
			if (!flag)
			{
				NewPcState state = r.State;
				bool flag2 = (uint)state <= 1u;
				flag = !flag2;
			}
			if (flag)
			{
				SetResult(wu, r);
				return;
			}
			bool flag3 = _wuSnap.Hard || _wuSnap.Soft;
			wu.Set((!flag3) ? NewPcState.Present : NewPcState.Pending, flag3 ? "Đang bị chặn" : "Đang bật", flag3 ? "Currently blocked" : "Currently on");
			DropNoChange(wu);
		}
	}

	private string ToggleNowLine(NewPcTask t)
	{
		if (_toggleBlock.TryGetValue(t.Id, out var value))
		{
			string text = L(value.ReasonVi, value.ReasonEn);
			if (text != null && text.Length > 0)
			{
				return char.ToUpper(text[0]) + text.Substring(1);
			}
		}
		NewPcState state = t.State;
		bool flag = (uint)state <= 1u;
		if (!flag || _toggleBlock.ContainsKey(t.Id))
		{
			return ResultLine(t);
		}
		if (t.Id == "wu:block")
		{
			if (L(t.ReasonVi, t.ReasonEn).Length <= 0)
			{
				return "";
			}
			return L("Hiện tại: " + t.ReasonVi, "Now: " + t.ReasonEn);
		}
		if (!_now.TryGetValue(t.Id, out var value2) || !value2.HasValue)
		{
			if (!t.Id.StartsWith("tweak:", StringComparison.Ordinal))
			{
				if (!_now.ContainsKey(t.Id))
				{
					return L("Đang kiểm tra…", "Checking…");
				}
				return L("Không đọc được trạng thái hiện tại", "Could not read the current state");
			}
			return L(t.SubVi, t.SubEn);
		}
		if (_parts.TryGetValue(t.Id, out var value3) && value3.Count > 0)
		{
			(string, string) tuple = NewPcSystemLogic.PartsLine(value3);
			return L(tuple.Item1, tuple.Item2);
		}
		if (!value2.Value)
		{
			return L("Hiện tại: Đang tắt", "Now: Off");
		}
		return L("Hiện tại: Đang bật", "Now: On");
	}

	private string ToggleSubLine(NewPcTask t)
	{
		bool flag = !t.Selected || _toggleBlock.ContainsKey(t.Id);
		if (!flag)
		{
			NewPcState state = t.State;
			bool flag2 = ((state == NewPcState.Pending || state == NewPcState.Waiting || state == NewPcState.Failed) ? true : false);
			flag = !flag2;
		}
		if (flag)
		{
			return ToggleNowLine(t);
		}
		bool partial = _parts.TryGetValue(t.Id, out var value) && value.Count > 0 && !NewPcSystemLogic.PartsNow(value).HasValue;
		(string, string) tuple = NewPcWording.ToggleChange(ToggleNow(t), partial, t.WantOn);
		return L(tuple.Item1, tuple.Item2);
	}

	private static string ResultLine(NewPcTask t)
	{
		string text = L(t.ReasonVi, t.ReasonEn);
		NewPcState state = t.State;
		bool flag = ((state == NewPcState.NeedsAction || state == NewPcState.Unsupported) ? true : false);
		if (!flag || text.Length <= 0)
		{
			return StatusText(t);
		}
		return char.ToUpper(text[0]) + text.Substring(1);
	}

	private (string, string) ToggleBadge(NewPcTask t)
	{
		if (!t.Selected || t.State == NewPcState.Present)
		{
			return ("", "");
		}
		NewPcState state = t.State;
		if ((state != NewPcState.Pending && state != NewPcState.Waiting && state != NewPcState.Failed) || 1 == 0)
		{
			return ("", "");
		}
		bool wantOn = t.WantOn;
		if (ToggleNow(t).HasValue)
		{
			return (wantOn ? L("Sẽ đổi: Tắt → Bật", "Will change: Off → On") : L("Sẽ đổi: Bật → Tắt", "Will change: On → Off"), "warn");
		}
		return (wantOn ? L("Sẽ đổi sang Bật", "Will change to On") : L("Sẽ đổi sang Tắt", "Will change to Off"), "warn");
	}

	private void PrepareToggle(NewPcTask t)
	{
		bool? flag;
		if (t.Id == "wu:block")
		{
			flag = (_wuSnap.Known ? new bool?(!_wuSnap.Hard && !_wuSnap.Soft) : ((bool?)null));
		}
		else
		{
			flag = (_now.TryGetValue(t.Id, out var value) ? value : ((bool?)null));
		}
		bool flag2 = ((!flag.HasValue) ? t.DoOn : (!flag.Value));
		if (t.Id.StartsWith("tweak:", StringComparison.Ordinal) && !flag.HasValue)
		{
			flag2 = !NewPcSystemLogic.FeatureOff(t.Id);
		}
		t.Options["want"] = (flag2 ? "on" : "off");
		if (NewPcSystemLogic.FeatureOff(t.Id))
		{
			t.Options["sem"] = "x";
		}
		SaveOptions(t);
		ToggleRecalc(t);
		EnforcePowerRule();
	}

	internal void SetToggle(PickCardItem it, int choice)
	{
		if (Busy)
		{
			return;
		}
		if (choice == 1)
		{
			ToggleDef? toggleDef = _toggleDefs.FirstOrDefault((ToggleDef d) => d.Id == it.Id);
			if ((object)toggleDef != null && toggleDef.OnOnly)
			{
				return;
			}
		}
		if (it.Id == "battery")
		{
			NewPcTask newPcTask = BatteryCurrent();
			if (newPcTask == null)
			{
				return;
			}
			if (choice == 2)
			{
				PickBattery(newPcTask, on: false);
				return;
			}
			newPcTask.Options["want"] = ((choice == 0) ? "on" : "off");
			Prefs?.Set(OptKey("battery"), new Dictionary<string, string>
			{
				["mode"] = newPcTask.Id,
				["want"] = newPcTask.Options["want"]
			});
			if (choice == 1)
			{
				newPcTask.Set(NewPcState.Pending, "sẽ khôi phục thiết lập nguồn mặc định của Windows", "will restore the Windows default power settings");
			}
			else
			{
				RereadBattery();
			}
			PickBattery(newPcTask, on: true);
			QueueAutoSave();
		}
		else
		{
			if (!(it.Tag is NewPcTask newPcTask2))
			{
				return;
			}
			newPcTask2.Options.Remove("alreadyMet");
			if (choice == 2)
			{
				newPcTask2.Selected = false;
				SaveOptions(newPcTask2);
			}
			else
			{
				newPcTask2.Options["want"] = ((choice == 0) ? "on" : "off");
				if (NewPcSystemLogic.FeatureOff(newPcTask2.Id))
				{
					newPcTask2.Options["sem"] = "x";
				}
				SaveOptions(newPcTask2);
				newPcTask2.Selected = true;
			}
			newPcTask2.Touched = true;
			ToggleRecalc(newPcTask2);
			if (newPcTask2.Id == "wu:block")
			{
				SetImpact(newPcTask2, newPcTask2.WantOn ? WuOnImpact : NewPcSystemLogic.WuImpact(NewPcSystemLogic.AllowStore(newPcTask2)));
			}
			it.Selected = newPcTask2.Selected;
			Remember(newPcTask2);
			SelectionChanged?.Invoke(newPcTask2);
			EnforcePowerRule();
			QueueRefresh();
		}
	}

	private bool FastStartupOnLocked(NewPcTask t)
	{
		if (t != null && t.Id == "win:faststartup")
		{
			NewPcTask newPcTask = Tasks.FirstOrDefault((NewPcTask x) => x.Id == "win:hibernate");
			if (newPcTask != null && !_toggleBlock.ContainsKey(newPcTask.Id))
			{
				return NewPcPowerRules.FastStartupOnLocked(NewPcPowerRules.HibernateChosen(newPcTask), newPcTask.WantOn);
			}
		}
		return false;
	}

	private bool FastStartupWillEnableHibernate(NewPcTask t)
	{
		if (t != null && t.Id == "win:faststartup" && t.Selected && t.WantOn)
		{
			NewPcTask newPcTask = Tasks.FirstOrDefault((NewPcTask x) => x.Id == "win:hibernate");
			if (newPcTask != null && !newPcTask.Selected && _now.TryGetValue(newPcTask.Id, out var value))
			{
				return value == false;
			}
		}
		return false;
	}

	private void EnforcePowerRule()
	{
		NewPcTask newPcTask = Tasks.FirstOrDefault((NewPcTask x) => x.Id == "win:hibernate");
		NewPcTask newPcTask2 = Tasks.FirstOrDefault((NewPcTask x) => x.Id == "win:faststartup");
		if (newPcTask == null || newPcTask2 == null || _toggleBlock.ContainsKey(newPcTask.Id) || _toggleBlock.ContainsKey(newPcTask2.Id) || (!newPcTask.Selected && !newPcTask2.Selected))
		{
			return;
		}
		_now.TryGetValue(newPcTask2.Id, out var value);
		NewPcPowerRules.FastStartupPick fastStartupPick = NewPcPowerRules.ResolveFastStartup(NewPcPowerRules.HibernateChosen(newPcTask), newPcTask.WantOn, newPcTask2.Selected, newPcTask2.WantOn, value);
		if (fastStartupPick.Changed)
		{
			newPcTask2.Options.Remove("alreadyMet");
			newPcTask2.Options["want"] = (fastStartupPick.WantOn ? "on" : "off");
			SaveOptions(newPcTask2);
			newPcTask2.Selected = fastStartupPick.Selected;
			ToggleRecalc(newPcTask2);
			if (_items.TryGetValue(newPcTask2.Id, out var value2))
			{
				value2.Selected = newPcTask2.Selected;
			}
			Remember(newPcTask2);
			SelectionChanged?.Invoke(newPcTask2);
			var (vi, en) = NewPcPowerRules.FastStartupNeedsHibernate;
			Say(vi, en);
			QueueRefresh();
		}
	}

	private async Task VerifyPowerFinalAsync()
	{
		if (_job.Any((NewPcTask t) => t.Id.StartsWith("battery:", StringComparison.Ordinal) && t.State == NewPcState.Success))
		{
			try
			{
				bool? flag = await ReadScreenDim();
				_now["win:autobright"] = flag;
				NewPcTask newPcTask = _job.FirstOrDefault((NewPcTask t) => t.Id == "win:autobright");
				if (newPcTask != null)
				{
					NewPcResult? newPcResult = NewPcPowerRules.FinalCheck("win:autobright", newPcTask.State, newPcTask.WantOn, flag, fastStartupOnInRun: false);
					if (newPcResult.HasValue)
					{
						NewPcResult valueOrDefault = newPcResult.GetValueOrDefault();
						SetResult(newPcTask, valueOrDefault);
						Paint(newPcTask);
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("NewPc.autobright.final", ex);
			}
		}
		List<NewPcTask> ran = _job.Where((NewPcTask t) =>
		{
			bool flag2 = NewPcPowerRules.InteractingIds.Contains(t.Id);
			if (flag2)
			{
				NewPcState state = t.State;
				bool flag3 = ((state == NewPcState.Present || state == NewPcState.Success) ? true : false);
				flag2 = flag3;
			}
			return flag2;
		}).ToList();
		if (ran.Count == 0)
		{
			return;
		}
		PowerStorageTweaksInfo powerStorageTweaksInfo;
		try
		{
			powerStorageTweaksInfo = await SystemRepairService.GetPowerStorageTweaksInfoAsync();
		}
		catch (Exception ex2)
		{
			Diag.Silent("NewPc.power.final", ex2);
			return;
		}
		if (powerStorageTweaksInfo == null)
		{
			return;
		}
		bool fastStartupOnInRun = _job.Any((NewPcTask t) => t.Id == "win:faststartup" && t.WantOn);
		foreach (NewPcTask item in ran)
		{
			bool value = ((item.Id == "win:hibernate") ? powerStorageTweaksInfo.IsHibernateEnabled : powerStorageTweaksInfo.IsFastStartupEnabled);
			_now[item.Id] = value;
			NewPcResult? newPcResult = NewPcPowerRules.FinalCheck(item.Id, item.State, item.WantOn, value, fastStartupOnInRun);
			if (newPcResult.HasValue)
			{
				NewPcResult valueOrDefault2 = newPcResult.GetValueOrDefault();
				SetResult(item, valueOrDefault2);
				Paint(item);
			}
		}
	}

	private async Task<NewPcResult> RunToggleAsync(NewPcTask t, IProgress<string> log, CancellationToken ct)
	{
		ToggleDef d = _toggleDefs.First((ToggleDef x) => x.Id == t.Id);
		if (!ElevationService.IsElevated)
		{
			return new NewPcResult(NewPcState.NeedsAction, "Cần quyền quản trị: mở CA05 bằng quyền quản trị", "Needs administrator rights: run CA05 as administrator");
		}
		if (d.Applicable != null && !d.Applicable())
		{
			return new NewPcResult(NewPcState.Unsupported, "Máy này không có mục này", "Not available on this PC");
		}
		bool want = t.WantOn;
		bool flag = d.Refuse != null;
		(string Vi, string En) no = default;
		if (flag)
		{
			(string, string)? tuple = await d.Refuse(want);
			int num;
			if (tuple.HasValue)
			{
				no = tuple.GetValueOrDefault();
				num = 1;
			}
			else
			{
				num = 0;
			}
			flag = (byte)num != 0;
		}
		if (flag)
		{
			return new NewPcResult(NewPcState.Unsupported, no.Vi, no.En);
		}
		if (await d.Read() == want)
		{
			return new NewPcResult(NewPcState.Present, want ? "Đã bật sẵn" : "Đã tắt sẵn", want ? "Already on" : "Already off");
		}
		ct.ThrowIfCancellationRequested();
		if (d.Run != null)
		{
			log?.Report(L(t.Vi + ": đang thực hiện", t.En + ": working"));
			NewPcResult rr = await d.Run(want);
			Dictionary<string, bool?> now = _now;
			string id = t.Id;
			now[id] = await d.Read();
			return rr;
		}
		flag = d.FixPending != null;
		if (flag)
		{
			flag = await d.FixPending();
		}
		bool fixBefore = flag;
		log?.Report(want ? L(t.Vi + ": đang bật", t.En + ": turning on") : L(t.Vi + ": đang tắt", t.En + ": turning off"));
		(string Vi, string En)? err = null;
		try
		{
			await d.Set(want);
		}
		catch (Exception ex)
		{
			err = Diag.UserReasonBoth(ex);
			Diag.Silent("NewPc.toggle." + t.Id, ex);
		}
		bool? flag2 = await d.Read();
		_now[t.Id] = flag2;
		if (flag2 == want)
		{
			flag = d.NeedsRestart;
			if (flag)
			{
				bool flag3 = d.RestartNow == null;
				if (!flag3)
				{
					flag3 = await d.RestartNow();
				}
				flag = flag3;
			}
			return flag ? new NewPcResult(NewPcState.NeedsReboot, "Đã đổi, cần khởi động lại để có hiệu lực", "Changed; restart needed to take effect") : new NewPcResult(NewPcState.Success, want ? "Đã bật, đọc lại khớp" : "Đã tắt, đọc lại khớp", want ? "Turned on, read-back matches" : "Turned off, read-back matches");
		}
		flag = !err.HasValue & fixBefore;
		if (flag)
		{
			bool fixableBefore = fixBefore;
			bool fixableAfter = await d.FixPending();
			bool flag3 = d.RestartNow != null;
			if (flag3)
			{
				flag3 = await d.RestartNow();
			}
			flag = SleepS3Logic.FixAwaitsReboot(fixableBefore, fixableAfter, flag3);
		}
		if (flag)
		{
			return new NewPcResult(NewPcState.NeedsReboot, "Đã đổi, cần khởi động lại để có hiệu lực", "Changed; restart needed to take effect");
		}
		NewPcResult result;
		if (err.HasValue)
		{
			(string, string) valueOrDefault = err.GetValueOrDefault();
			result = new NewPcResult(NewPcState.Failed, "Không đổi được: " + valueOrDefault.Item1, "Could not change it: " + valueOrDefault.Item2);
		}
		else
		{
			result = new NewPcResult(NewPcState.Failed, "Đọc lại: trạng thái chưa đổi", "Read-back: the state did not change");
		}
		return result;
	}
}
