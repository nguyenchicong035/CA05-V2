using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views;

public sealed class NetMonitorPanel : UserControl
{
	private enum Quick
	{
		All,
		Threat,
		Open,
		Blocked,
		New,
		Unsigned
	}

	private static class G
	{
		public const string Block = "\ue733";

		public const string Unblock = "\ue73e";

		public const string Add = "\ue710";

		public const string Globe = "\ue774";

		public const string List = "\ue8fd";

		public const string Sync = "\ue895";

		public const string Note = "\ue70b";

		public const string Pause = "\ue769";

		public const string Play = "\ue768";

		public const string Group = "\ue8a9";

		public const string Search = "\ue721";

		public const string All = "\ue8b3";

		public const string Warn = "\ue7ba";

		public const string Live = "\ue71b";

		public const string Star = "\ue734";

		public const string Shield = "\uea18";

		public const string History = "\ue81c";

		public const string Speed = "\uec4a";
	}

	private enum Tone
	{
		None,
		Red,
		Green,
		Blue
	}

	public sealed class RowVm : INotifyPropertyChanged
	{
		public readonly NetRecord R;

		private readonly NetMonitorPanel _p;

		private string _status = "";

		private string _geo = "";

		private bool _blocked;

		private bool _appBlocked;

		private NetNotes.Hit _note;

		private NetMonitorLogic.DescParts _d = new NetMonitorLogic.DescParts();

		public bool Blocked
		{
			get
			{
				if (!_blocked)
				{
					return _appBlocked;
				}
				return true;
			}
		}

		public bool IpBlocked => _blocked;

		public bool Trusted { get; private set; }

		public ImageSource Icon { get; private set; }

		public long FirstTicks => R.First.Ticks;

		public string TimeLine1 => R.First.ToString("HH:mm:ss") + "  →  " + R.Last.ToString("HH:mm:ss");

		public string TimeLine2 => R.First.ToString("dd/MM") + " · " + NetMonitorLogic.FormatDuration(R.Last - R.First, En);

		public string Program => R.Program;

		private NetMonitorService.SigInfo Sig
		{
			get
			{
				if (!NetMonitorService.TryGetSignature(R.ExePath, out var s))
				{
					return null;
				}
				return s;
			}
		}

		public bool Unsigned
		{
			get
			{
				if (!string.IsNullOrEmpty(R.ExePath))
				{
					NetMonitorService.SigInfo sig = Sig;
					if (sig != null && !sig.Signed)
					{
						return !sig.WindowsFile;
					}
					return false;
				}
				return false;
			}
		}

		public string Publisher
		{
			get
			{
				NetMonitorService.SigInfo sig = Sig;
				if (sig == null)
				{
					return "";
				}
				if (sig.Publisher.Length <= 0)
				{
					if (!sig.WindowsFile)
					{
						return "";
					}
					return "Microsoft Windows";
				}
				return sig.Publisher;
			}
		}

		private bool SystemPid
		{
			get
			{
				if (!string.Equals(R.Program, "System", StringComparison.OrdinalIgnoreCase))
				{
					return string.Equals(R.Program, "Idle", StringComparison.OrdinalIgnoreCase);
				}
				return true;
			}
		}

		public string SigText
		{
			get
			{
				if (!string.IsNullOrEmpty(R.ExePath))
				{
					if (Sig != null)
					{
						if (!Unsigned)
						{
							if (!Sig.Signed)
							{
								return L("Tệp Windows (ký bằng catalog)", "Windows file (catalog-signed)");
							}
							return L("✔ Đã ký số bởi " + Publisher, "✔ Signed by " + Publisher);
						}
						return L("⚠ Không có chữ ký số hợp lệ", "⚠ No valid digital signature");
					}
					return L("Đang kiểm tra…", "Checking…");
				}
				if (!SystemPid)
				{
					return L("Không đọc được tệp chương trình (tiến trình được bảo vệ)", "Can't read the program file (protected process)");
				}
				return L("Nhân Windows (System)", "Windows kernel (System)");
			}
		}

		public string ProgLine2
		{
			get
			{
				if (!R.NewProgram)
				{
					if (!Unsigned)
					{
						if (Publisher.Length <= 0)
						{
							if (!string.IsNullOrEmpty(R.ExePath))
							{
								return System.IO.Path.GetFileName(R.ExePath);
							}
							if (!SystemPid)
							{
								return L("Không đọc được tệp", "File unreadable");
							}
							return L("Nhân Windows", "Windows kernel");
						}
						return Publisher;
					}
					return L("⚠ Chưa ký số", "⚠ Unsigned");
				}
				return L("★ Chương trình lạ", "★ New program");
			}
		}

		public Brush ProgLine2Brush
		{
			get
			{
				if (!R.NewProgram && !Unsigned)
				{
					return Res("TextMutedBrush", Brushes.Gray);
				}
				return Res("WarnBrush", Brushes.DarkOrange);
			}
		}

		public string Ip => R.Ip;

		public int Port => R.Port;

		public string PortText => R.Port.ToString();

		public string Geo => _geo;

		public long Used => _p.UsedOf(R.Key);

		public string SpeedText
		{
			get
			{
				(double down, double up) tuple = _p.RateOf(R.Key);
				double item = tuple.down;
				double item2 = tuple.up;
				long used = Used;
				if (item <= 0.0 && item2 <= 0.0 && used <= 0)
				{
					return "";
				}
				return "↓ " + Rate(item) + "   ↑ " + Rate(item2) + L("   ·   đã dùng " + Bytes(used) + " (phiên này)", "   ·   used " + Bytes(used) + " (this session)");
			}
		}

		public string ProgDown => "↓ " + Rate(_p.ProgRate(R.Program).down);

		public string ProgUp => "↑ " + Rate(_p.ProgRate(R.Program).up);

		public Visibility ProgSpeedVis
		{
			get
			{
				if (!R.Open)
				{
					return Visibility.Collapsed;
				}
				return Visibility.Visible;
			}
		}

		private double SpeedKey
		{
			get
			{
				var (num, num2) = _p.ProgRate(R.Program);
				var (num3, num4) = _p.RateOf(R.Key);
				return num + num2 + (num3 + num4) / 1000000000.0;
			}
		}

		public double SpeedDesc
		{
			get
			{
				if (!R.Open)
				{
					return -1.0;
				}
				return SpeedKey;
			}
		}

		public double SpeedAsc
		{
			get
			{
				if (!R.Open)
				{
					return double.MaxValue;
				}
				return SpeedKey;
			}
		}

		public string PortLine2
		{
			get
			{
				var (num, num2) = _p.RateOf(R.Key);
				if (!(num + num2 >= 1.0))
				{
					return PortService;
				}
				return NetGeoLogic.ShortRate(num, num2);
			}
		}

		public string PortService => (R.Inbound ? (L("↓ Vào máy", "↓ Inbound") + ((NetMonitorLogic.PortName(R.Port).Length > 0) ? " · " : "")) : "") + NetMonitorLogic.PortName(R.Port);

		public string BlockAction
		{
			get
			{
				if (!Blocked)
				{
					return L("⛔ Chặn", "⛔ Block");
				}
				return L("↺ Bỏ chặn", "↺ Unblock");
			}
		}

		public Brush BlockActionBrush
		{
			get
			{
				if (!Blocked)
				{
					return Res("ErrBrush", Brushes.Red);
				}
				return Res("OkBrush", Brushes.SeaGreen);
			}
		}

		public int Count => R.Count;

		public string CountText => R.Count.ToString();

		public string Domain
		{
			get
			{
				if (!string.IsNullOrEmpty(R.Domain))
				{
					return R.Domain;
				}
				if (_d.Rdns.Length <= 0)
				{
					return "";
				}
				return _d.Rdns;
			}
		}

		public string StatusText => _status;

		public string Desc => NetMonitorLogic.DisplayDesc(R.Desc, LanguageManager.IsEnglish);

		public string OrgLine
		{
			get
			{
				if (_d.Org.Length <= 0)
				{
					return Desc;
				}
				return _d.Org;
			}
		}

		public string Cc
		{
			get
			{
				string text = NetMonitorLogic.CountryOf(_d.Location);
				string text2;
				if (text == null || text.Length != 2)
				{
					text2 = NetGeoService.Current?.Lookup(R.Ip);
					if (text2 == null)
					{
						return "";
					}
				}
				else
				{
					text2 = text;
				}
				return text2;
			}
		}

		public ImageSource Flag => FlagFor(Cc);

		public Visibility FlagVis
		{
			get
			{
				if (Flag != null)
				{
					return Visibility.Visible;
				}
				return Visibility.Collapsed;
			}
		}

		public string CountryLine
		{
			get
			{
				string cc = Cc;
				string text = NetMonitorLogic.CityOf(_d.Location);
				if (cc.Length == 0)
				{
					if (!NetMonitorLogic.IsLanIp(R.Ip))
					{
						return text;
					}
					return L("Mạng nội bộ", "Local network");
				}
				string text2 = CountryName(cc);
				if (text.Length <= 0 || string.Equals(text, text2, StringComparison.OrdinalIgnoreCase))
				{
					return text2;
				}
				return text2 + " · " + text;
			}
		}

		public Brush CountryBrush
		{
			get
			{
				if (Blocked || Threat.Level != ThreatLevel.Danger)
				{
					if (Blocked || Threat.Level != ThreatLevel.Warn)
					{
						return Res("TextBrush", Brushes.Black);
					}
					return Res("WarnBrush", Brushes.DarkOrange);
				}
				return Res("ErrBrush", Brushes.Red);
			}
		}

		public string OrgLine3
		{
			get
			{
				if (_d.Rdns.Length <= 0)
				{
					return "";
				}
				return "  ·  " + _d.Rdns;
			}
		}

		public string OrgLine2 => string.Join(" · ", new string[2]
		{
			(_d.Location.Length > 0) ? _d.Location : ((_geo.Length > 0) ? ("\ud83c\udf10 " + _geo) : ""),
			_d.Rdns
		}.Where((string x) => !string.IsNullOrEmpty(x)));

		public string WebLine => _d.Web;

		public string WebLine2 => _d.Content;

		public string NoteText
		{
			get
			{
				if (_note != null)
				{
					if (_note.Range == null)
					{
						return _note.Text;
					}
					return _note.Text + L("  (dải " + _note.Range + ")", "  (range " + _note.Range + ")");
				}
				return "";
			}
		}

		public string Tip
		{
			get
			{
				StringBuilder sb = new StringBuilder();
				sb.AppendLine(R.Program + (string.IsNullOrEmpty(R.ExePath) ? "" : ("  —  " + R.ExePath)));
				Add(L("Trạng thái", "Status"), _status);
				Add(L("Chữ ký số", "Signature"), SigText);
				if (Threat.Reasons.Count > 0)
				{
					sb.AppendLine(L("Đánh giá an ninh:", "Security check:")).AppendLine(ThreatText);
				}
				Add("IP", R.Ip);
				Add(L("Tên miền", "Domain"), Domain);
				Add(L("Cổng", "Port"), (PortService.Length > 0) ? $"{R.Port} ({PortService})" : PortText);
				Add(L("Số kết nối", "Connections"), CountText);
				Add(L("Tổ chức", "Organization"), (_d.Org.Length > 0) ? _d.Org : Desc);
				Add(L("Vị trí", "Location"), _d.Location);
				if (_geo.Length > 0)
				{
					Add(L("Quốc gia", "Country"), _geo + L("  (định vị IP: DB-IP)", "  (IP geolocation by DB-IP)"));
				}
				Add(L("Tốc độ", "Speed"), SpeedText);
				Add("rDNS", _d.Rdns);
				Add(L("Trang web", "Website"), _d.Web);
				Add(L("Nội dung", "Content"), _d.Content);
				Add(L("Bắt đầu", "First seen"), R.First.ToString("yyyy-MM-dd HH:mm:ss"));
				Add(L("Lần cuối", "Last seen"), R.Last.ToString("HH:mm:ss") + "  (" + NetMonitorLogic.FormatDuration(R.Last - R.First, En) + ")");
				Add(L("Ghi chú", "Note"), NoteText);
				sb.Append(L("Bấm để mở chi tiết · chuột phải để chặn / ghi chú", "Click for details · right-click to block / add a note"));
				return sb.ToString();
				void Add(string label, string v)
				{
					if (!string.IsNullOrWhiteSpace(v))
					{
						sb.Append(label).Append(": ").AppendLine(v);
					}
				}
			}
		}

		public string NoteCell
		{
			get
			{
				if (NoteText.Length <= 0)
				{
					return L("+ thêm ghi chú", "+ add note");
				}
				return NoteText;
			}
		}

		public Brush NoteBrush
		{
			get
			{
				if (_note != null)
				{
					return Res("OkBrush", Brushes.SeaGreen);
				}
				return Res("TextMutedBrush", Brushes.Gray);
			}
		}

		public FontWeight NoteWeight
		{
			get
			{
				if (_note != null)
				{
					return FontWeights.SemiBold;
				}
				return FontWeights.Normal;
			}
		}

		public Brush RowBrush
		{
			get
			{
				if (!R.Open && !Blocked)
				{
					return Res("TextMutedBrush", Brushes.Gray);
				}
				return Res("TextBrush", Brushes.Black);
			}
		}

		public Brush IpBrush
		{
			get
			{
				if (!Blocked)
				{
					return Res("LinkBrush", Brushes.RoyalBlue);
				}
				return Res("ErrBrush", Brushes.Red);
			}
		}

		public ThreatResult Threat { get; private set; } = new ThreatResult();

		public bool Risky
		{
			get
			{
				if (!Blocked)
				{
					return Threat.Level >= ThreatLevel.Warn;
				}
				return false;
			}
		}

		public string ThreatText
		{
			get
			{
				if (Threat.Reasons.Count != 0)
				{
					return string.Join("\n", Threat.Reasons.Select((string s) => "• " + s));
				}
				return "";
			}
		}

		public Brush PillBg
		{
			get
			{
				if (!Blocked)
				{
					if (Threat.Level != ThreatLevel.Danger)
					{
						if (Threat.Level != ThreatLevel.Warn && !R.NewProgram)
						{
							if (!R.Open)
							{
								return Res("NaBgBrush", Brushes.WhiteSmoke);
							}
							return Res("OkBgBrush", Brushes.Honeydew);
						}
						return Res("WarnBgBrush", Brushes.LemonChiffon);
					}
					return Res("ErrBgBrush", Brushes.MistyRose);
				}
				return Res("NaBgBrush", Brushes.WhiteSmoke);
			}
		}

		public Brush PillFg
		{
			get
			{
				if (!Blocked)
				{
					if (Threat.Level != ThreatLevel.Danger)
					{
						if (Threat.Level != ThreatLevel.Warn && !R.NewProgram)
						{
							if (!R.Open)
							{
								return Res("NaBrush", Brushes.Gray);
							}
							return Res("OkBrush", Brushes.SeaGreen);
						}
						return Res("WarnBrush", Brushes.DarkOrange);
					}
					return Res("ErrBrush", Brushes.Red);
				}
				return Res("ErrBrush", Brushes.Red);
			}
		}

		public event PropertyChangedEventHandler PropertyChanged;

		private static Brush Res(string key, Brush fallback)
		{
			return (Application.Current?.TryFindResource(key) as Brush) ?? fallback;
		}

		public RowVm(NetRecord r, NetMonitorPanel p)
		{
			R = r;
			_p = p;
			Icon = IconFor(r.ExePath);
			Refresh();
		}

		public void SetPath(string path)
		{
			R.ExePath = path;
			Icon = IconFor(path);
			R.Dirty = true;
		}

		public void Refresh()
		{
			_status = _p.BlockedStatus(R.Ip, out _blocked);
			_appBlocked = !_blocked && _p.AppBlocked(this);
			if (_appBlocked)
			{
				_status = L("Chặn chương trình", "Program blocked");
			}
			_note = _p.NoteFor(R.Ip);
			_d = NetMonitorLogic.ParseDesc(R.Desc);
			_geo = _p.GeoText(R.Ip);
			NetMonitorService.SigInfo sig = Sig;
			Trusted = _p.IsTrusted(R.Program);
			Threat = NetThreatLogic.Assess(new ThreatInput
			{
				Program = R.Program,
				ExePath = R.ExePath,
				Ip = R.Ip,
				Port = R.Port,
				Domain = R.Domain,
				Org = _d.Org,
				Publisher = Publisher,
				Country = (NetGeoService.Current?.Lookup(R.Ip) ?? ""),
				Unsigned = Unsigned,
				WindowsFile = (sig?.WindowsFile ?? false),
				SigKnown = (sig != null),
				NewProgram = R.NewProgram,
				FanOut = _p.FanOut(R.Program),
				Inbound = R.Inbound,
				LocalPort = (R.Inbound ? R.Port : 0),
				Scan = _p.ScanFor(R.Ip),
				BadIp = _p.IsBadIp(R.Ip)
			}, En);
			bool flag = _p.ScanFor(R.Ip) != null || _p.IsBadIp(R.Ip);
			if (Trusted && !flag && Threat.Level > ThreatLevel.Info)
			{
				Threat.Level = ThreatLevel.Info;
				Threat.Reasons.Insert(0, L("Bạn đã đánh dấu TIN CẬY chương trình này — không cảnh báo (chuột phải › Bỏ tin cậy để hiện lại).", "You marked this program as TRUSTED — no warnings (right-click › Untrust to show them again)."));
			}
			if (!_blocked && !_appBlocked)
			{
				ref string status = ref _status;
				string text;
				if (Threat.Level == ThreatLevel.Danger)
				{
					text = L("⛔ Nguy hiểm", "⛔ Danger");
				}
				else if (Threat.Level == ThreatLevel.Warn)
				{
					text = L("⚠ Cảnh báo", "⚠ Warning");
				}
				else if (R.NewProgram)
				{
					text = L("★ Chương trình lạ", "★ New program");
				}
				else
				{
					text = (R.Open ? L("● Đang kết nối", "● Open") : L("Đã đóng", "Closed"));
				}
				status = text;
			}
			if (Icon == null && !string.IsNullOrEmpty(R.ExePath))
			{
				Icon = IconFor(R.ExePath);
			}
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
		}

		public FrameworkElement BuildTip()
		{
			return _p.RowTip(this);
		}
	}

	private static class DG
	{
		public const string Shield = "\uea18";

		public const string Warn = "\ue7ba";

		public const string Globe = "\ue774";

		public const string People = "\ue716";

		public const string Clock = "\ue823";

		public const string App = "\uecaa";

		public const string History = "\ue81c";

		public const string Speed = "\uec4a";

		public const string Note = "\ue70b";

		public const string Info = "\ue946";

		public const string Copy = "\ue8c8";

		public const string Folder = "\ue838";

		public const string Edit = "\ue70f";

		public const string Block = "\ue733";

		public const string Unblock = "\ue73e";

		public const string Close = "\ue8bb";

		public const string Power = "\ue7e8";

		public const string Search = "\ue721";
	}

	private sealed class FileFacts
	{
		public string Desc = "";

		public string Product = "";

		public string Company = "";

		public string Version = "";

		public string Size = "";

		public string Modified = "";
	}

	private readonly ObservableCollection<RowVm> _rows = new ObservableCollection<RowVm>();

	private readonly Dictionary<string, RowVm> _vmByKey = new Dictionary<string, RowVm>(StringComparer.Ordinal);

	private readonly NetMonitorStore _store = NetMonitorStore.Load();

	private readonly NetRecordBook _book;

	private readonly NetScanDetector _scan = new NetScanDetector();

	private NetBadIpList _badIps = NetBadIpList.Empty;

	private DateTime _badIpNext = DateTime.MinValue;

	private readonly DateTime _learnUntil;

	private readonly DispatcherTimer _timer;

	private readonly bool _admin = Native.IsAdmin();

	private readonly ListBox _list;

	private readonly ComboBox _sort;

	private readonly ComboBox _range;

	private readonly TextBox _filter;

	private readonly CheckBox _chkLan;

	private readonly CheckBox _chkScroll;

	private readonly CheckBox _chkOnline;

	private readonly CheckBox _chkTitle;

	private readonly Button _btnSync;

	private readonly Button _btnBlocked;

	private readonly Button _btnPause;

	private readonly Button _btnGroup;

	private readonly TextBlock _status;

	private readonly TextBlock _stOpen;

	private readonly TextBlock _stTotal;

	private readonly TextBlock _stBlocked;

	private readonly TextBlock _stNew;

	private readonly TextBlock _stThreat;

	private readonly TextBlock _bannerText;

	private readonly Border _banner;

	private Dictionary<string, int> _fanOut = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

	private Dictionary<string, (double down, double up)> _progRate = new Dictionary<string, (double, double)>(StringComparer.OrdinalIgnoreCase);

	private readonly DateTime _monStart = DateTime.Now;

	private readonly DateTime _sessionStart = DateTime.Now;

	private readonly TextBlock _stSpeed;

	private string _ipMix = "";

	private bool _paused;

	private string _flash;

	private DateTime _flashUntil;

	private readonly HashSet<string> _sigPending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private StackPanel _detail;

	private Window _detailWin;

	private RowVm _detailVm;

	private readonly List<ToggleButton> _quickBtns = new List<ToggleButton>();

	private Quick _quick;

	private readonly SemaphoreSlim _lookupGate = new SemaphoreSlim(4);

	private readonly HashSet<string> _pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, string> _descMem = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private HashSet<string> _fwKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private HashSet<string> _blockedApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private NetMonitorService.SelfNet _self = new NetMonitorService.SelfNet();

	private Dictionary<string, string> _dns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private DateTime _lastDns = DateTime.MinValue;

	private DateTime _lastFw = DateTime.MinValue;

	private DateTime _lastSave = DateTime.Now;

	private bool _busy;

	private bool _descDirty;

	private bool _knownDirty;

	private bool _seeded;

	private static readonly string[] ColWidths = new string[12]
	{
		"5", "140", "1.25*", "1.5*", "1.7*", "1.35*", "70", "44", "124", "1.1*",
		"84", "30"
	};

	private readonly List<(TextBlock tb, string text, string path)> _heads = new List<(TextBlock, string, string)>();

	private string _headPath;

	private ListSortDirection _headDir;

	private bool _headSorting;

	private const int SortSpeedDesc = 6;

	private const int SortSpeedAsc = 7;

	private const int SortByHeader = 8;

	private int _historySaving;

	private static DateTime _expireRetryAt;

	private static DispatcherTimer _expTimer;

	private readonly Dictionary<Quick, string> _quickText = new Dictionary<Quick, string>();

	private static bool _dryRun;

	private static readonly List<string> _dryLog = new List<string>();

	private const string IconFont = "Segoe Fluent Icons, Segoe MDL2 Assets";

	private static readonly Lazy<ControlTemplate> ChipTemplate = new Lazy<ControlTemplate>(() => (ControlTemplate)XamlReader.Parse("\r\n<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\"ToggleButton\">\r\n  <Border x:Name=\"b\" CornerRadius=\"16\" Padding=\"{TemplateBinding Padding}\" BorderThickness=\"1\" BorderBrush=\"{DynamicResource LineBrush}\" Background=\"{DynamicResource SurfaceBrush}\">\r\n    <ContentPresenter VerticalAlignment=\"Center\" HorizontalAlignment=\"Center\"/>\r\n  </Border>\r\n  <ControlTemplate.Triggers>\r\n    <Trigger Property=\"IsMouseOver\" Value=\"True\"><Setter TargetName=\"b\" Property=\"BorderBrush\" Value=\"{DynamicResource AccentBrush}\"/></Trigger>\r\n    <Trigger Property=\"IsChecked\" Value=\"True\">\r\n      <Setter TargetName=\"b\" Property=\"Background\" Value=\"{DynamicResource AccentSoftBrush}\"/>\r\n      <Setter TargetName=\"b\" Property=\"BorderBrush\" Value=\"{DynamicResource AccentBrush}\"/>\r\n      <Setter Property=\"FontWeight\" Value=\"SemiBold\"/>\r\n    </Trigger>\r\n  </ControlTemplate.Triggers>\r\n</ControlTemplate>"));

	private static readonly Dictionary<string, ImageSource> _icons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

	private static readonly Dictionary<string, FileFacts> _fileFacts = new Dictionary<string, FileFacts>(StringComparer.OrdinalIgnoreCase);

	private static readonly Dictionary<string, ImageSource> _flags = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

	private static readonly Dictionary<string, string> _countryNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private static readonly Dictionary<string, string> ViCountries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["VN"] = "Việt Nam",
		["US"] = "Hoa Kỳ",
		["CN"] = "Trung Quốc",
		["HK"] = "Hồng Kông",
		["TW"] = "Đài Loan",
		["MO"] = "Ma Cao",
		["JP"] = "Nhật Bản",
		["KR"] = "Hàn Quốc",
		["KP"] = "Triều Tiên",
		["SG"] = "Singapore",
		["TH"] = "Thái Lan",
		["MY"] = "Malaysia",
		["ID"] = "Indonesia",
		["PH"] = "Philippines",
		["KH"] = "Campuchia",
		["LA"] = "Lào",
		["MM"] = "Myanmar",
		["IN"] = "Ấn Độ",
		["PK"] = "Pakistan",
		["BD"] = "Bangladesh",
		["AU"] = "Úc",
		["NZ"] = "New Zealand",
		["CA"] = "Canada",
		["MX"] = "Mexico",
		["BR"] = "Brazil",
		["AR"] = "Argentina",
		["CL"] = "Chile",
		["CO"] = "Colombia",
		["GB"] = "Anh",
		["IE"] = "Ireland",
		["FR"] = "Pháp",
		["DE"] = "Đức",
		["NL"] = "Hà Lan",
		["BE"] = "Bỉ",
		["LU"] = "Luxembourg",
		["CH"] = "Thụy Sĩ",
		["AT"] = "Áo",
		["IT"] = "Ý",
		["ES"] = "Tây Ban Nha",
		["PT"] = "Bồ Đào Nha",
		["SE"] = "Thụy Điển",
		["NO"] = "Na Uy",
		["DK"] = "Đan Mạch",
		["FI"] = "Phần Lan",
		["IS"] = "Iceland",
		["PL"] = "Ba Lan",
		["CZ"] = "Séc",
		["SK"] = "Slovakia",
		["HU"] = "Hungary",
		["RO"] = "Romania",
		["BG"] = "Bulgaria",
		["GR"] = "Hy Lạp",
		["UA"] = "Ukraina",
		["BY"] = "Belarus",
		["RU"] = "Nga",
		["TR"] = "Thổ Nhĩ Kỳ",
		["IL"] = "Israel",
		["IR"] = "Iran",
		["IQ"] = "Iraq",
		["SA"] = "Ả Rập Xê Út",
		["AE"] = "UAE",
		["QA"] = "Qatar",
		["EG"] = "Ai Cập",
		["ZA"] = "Nam Phi",
		["NG"] = "Nigeria",
		["KE"] = "Kenya",
		["MA"] = "Ma-rốc",
		["LT"] = "Litva",
		["LV"] = "Latvia",
		["EE"] = "Estonia",
		["MD"] = "Moldova",
		["RS"] = "Serbia",
		["HR"] = "Croatia",
		["SI"] = "Slovenia",
		["CY"] = "Síp",
		["MT"] = "Malta",
		["KZ"] = "Kazakhstan",
		["SC"] = "Seychelles",
		["PA"] = "Panama",
		["VG"] = "Quần đảo Virgin thuộc Anh",
		["EU"] = "Liên minh châu Âu"
	};

	private readonly NetRateTracker _rates = new NetRateTracker();

	private readonly NetSpeedHistory _speed = new NetSpeedHistory();

	private Canvas _spark;

	private Polyline _sparkDown;

	private Polyline _sparkUp;

	private static bool En => LanguageManager.IsEnglish;

	private Window Host => Window.GetWindow(this);

	private static string GeoSource => L("Định vị IP: DB-IP (https://db-ip.com)", "IP geolocation by DB-IP (https://db-ip.com)");

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public NetMonitorPanel()
	{
		string[] array = new string[2] { "Controls/CardControl/CardControl.xaml", "Resources/Fonts.xaml" };
		foreach (string text in array)
		{
			Resources.MergedDictionaries.Add(new ResourceDictionary
			{
				Source = new Uri("pack://application:,,,/Wpf.Ui;component/" + text)
			});
		}
		_book = new NetRecordBook(_store.Known);
		_learnUntil = (_store.FirstRun ? DateTime.Now.AddSeconds(45.0) : DateTime.MinValue);
		Grid grid = new Grid
		{
			Margin = new Thickness(24.0, 18.0, 24.0, 12.0)
		};
		for (int j = 0; j < 4; j++)
		{
			grid.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
		}
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		stackPanel.Children.Add(Txt(L("Giám sát mạng", "Network monitor"), 20.0, "TextBrush", FontWeights.SemiBold));
		stackPanel.Children.Add(Txt(L("Xem mọi chương trình đang kết nối ra Internet: tới đâu, của ai, từ lúc nào — và chặn bằng Windows Firewall. Rê chuột lên 1 dòng để xem đủ thông tin, bấm đúp (hoặc nút ⓘ) để mở chi tiết, chuột phải để có thêm lựa chọn.", "See every program connecting to the Internet: where to, who owns it, since when — and block it with Windows Firewall. Hover a row to see everything, double-click (or ⓘ) for details, right-click for more."), 12.5, "TextMutedBrush"));
		_banner = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
			BorderThickness = new Thickness(1.0),
			Cursor = Cursors.Hand,
			Visibility = Visibility.Collapsed,
			ToolTip = L("Bấm để chỉ xem các kết nối cần chú ý", "Click to show only the flagged connections")
		};
		_banner.SetResourceReference(Border.BackgroundProperty, "ErrBgBrush");
		_banner.SetResourceReference(Border.BorderBrushProperty, "ErrBrush");
		_bannerText = Txt("", 13.0, "TextBrush");
		_banner.Child = _bannerText;
		_banner.MouseLeftButtonUp += (object _, MouseButtonEventArgs __) =>
		{
			SetQuick(Quick.Threat);
		};
		stackPanel.Children.Add(_banner);
		StackPanel stackPanel2 = new StackPanel
		{
			Children = { (UIElement)stackPanel }
		};
		UniformGrid uniformGrid = new UniformGrid
		{
			Rows = 1,
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		uniformGrid.Children.Add(StatCard(L("Đang kết nối", "Open now"), "OkBrush", "\ue71b", out _stOpen));
		uniformGrid.Children.Add(StatCard(L("Kết nối trong lịch sử", "Connections in history"), "AccentBrush", "\ue81c", out _stTotal));
		uniformGrid.Children.Add(StatCard(L("Đang chặn", "Blocking"), "ErrBrush", "\ue733", out _stBlocked));
		uniformGrid.Children.Add(StatCard(L("Chương trình lạ", "New programs"), "WarnBrush", "\ue734", out _stNew));
		uniformGrid.Children.Add(WithSpark(StatCard(L("Tốc độ mạng (tải về / gửi đi)", "Network speed (down / up)"), "LinkBrush", "\uec4a", out _stSpeed)));
		uniformGrid.Children.Add(StatCard(L("Cảnh báo an ninh", "Security warnings"), "ErrBrush", "\uea18", out _stThreat));
		stackPanel2.Children.Add(uniformGrid);
		Border border = new Border
		{
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(8.0, 6.0, 8.0, 6.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		Grid grid2 = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			}
		};
		WrapPanel wrapPanel = new WrapPanel
		{
			Children = 
			{
				(UIElement)ToolBtn("\ue733", L("Chặn IP đã chọn", "Block selected IPs"), "ErrBrush", OnBlockSelected, L("Chặn các IP đang chọn trong bảng (cả vào và ra). Giữ Ctrl / Shift để chọn nhiều dòng.", "Block the IPs selected in the table (in and out). Hold Ctrl / Shift for several rows.")),
				(UIElement)ToolBtn("\ue73e", L("Bỏ chặn", "Unblock"), "OkBrush", OnUnblockSelected, L("Bỏ chặn các IP đang chọn (hoặc dải chứa chúng)", "Unblock the selected IPs (or ranges containing them)")),
				(UIElement)BarSep(),
				(UIElement)ToolBtn("\ue710", L("Chặn IP / dải…", "Block IP / range…"), "ErrBrush", () =>
				{
					OnManualBlock("");
				}, L("Gõ IP, 1.2.*, 1.2.0.0/16 hoặc a-b", "Type an IP, 1.2.*, 1.2.0.0/16 or a-b")),
				(UIElement)ToolBtn("\ue774", L("Bỏ chặn trang web…", "Unblock website…"), "OkBrush", () =>
				{
					OnUnblockWebAsync("");
				}, L("Gõ tên trang (vd example.com) để bỏ chặn IP của nó", "Type a site (e.g. example.com) to unblock its IPs")),
				(UIElement)BarSep()
			}
		};
		_btnBlocked = ToolBtn("\ue8fd", L("Danh sách chặn", "Block list"), "AccentBrush", OnBlockedList, L("Xem và bỏ chặn từng IP / dải / chương trình", "View and unblock each IP / range / program"));
		_btnSync = ToolBtn("\ue895", L("Đồng bộ", "Sync"), "AccentBrush", OnSync, L("Chặn lại theo danh sách đã lưu (sau khi cài lại Windows, quy tắc bị xoá…)", "Re-apply the saved block list (after reinstalling Windows, deleted rules…)"));
		wrapPanel.Children.Add(_btnBlocked);
		wrapPanel.Children.Add(_btnSync);
		wrapPanel.Children.Add(ToolBtn("\ue70b", L("Ghi chú", "Notes"), "AccentBrush", OnManageNotes, L("Xem và xoá ghi chú theo IP / dải", "View and delete IP / range notes")));
		grid2.Children.Add(wrapPanel);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Top
		};
		_btnPause = ToolBtn("\ue769", L("Tạm dừng", "Pause"), "TextMutedBrush", TogglePause, L("Dừng cập nhật để xem kỹ danh sách (không ảnh hưởng chặn)", "Freeze the list to read it (blocking keeps working)"));
		_btnGroup = ToolBtn("\ue8a9", L("Gộp theo chương trình", "Group by program"), "TextMutedBrush", ToggleGroup, L("Xếp các kết nối thành nhóm theo từng chương trình", "Group connections under each program"));
		stackPanel3.Children.Add(_btnPause);
		stackPanel3.Children.Add(_btnGroup);
		Grid.SetColumn(stackPanel3, 1);
		grid2.Children.Add(stackPanel3);
		border.Child = grid2;
		stackPanel2.Children.Add(border);
		WrapPanel wrapPanel2 = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		Border border2 = new Border
		{
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness(8.0, 0.0, 4.0, 0.0),
			Margin = new Thickness(0.0, 0.0, 12.0, 6.0),
			Height = 32.0
		};
		border2.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		border2.SetResourceReference(Border.BackgroundProperty, "InputBgBrush");
		DockPanel dockPanel = new DockPanel();
		TextBlock textBlock = Glyph("\ue721", 13.0, "TextMutedBrush");
		textBlock.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		dockPanel.Children.Add(textBlock);
		_filter = new TextBox
		{
			Width = 170.0,
			BorderThickness = new Thickness(0.0),
			Background = Brushes.Transparent,
			VerticalContentAlignment = VerticalAlignment.Center,
			ToolTip = L("Tìm theo chương trình, IP, tên miền, tổ chức, ghi chú", "Search by program, IP, domain, owner, note")
		};
		_filter.SetResourceReference(Control.ForegroundProperty, "TextBrush");
		dockPanel.Children.Add(_filter);
		border2.Child = dockPanel;
		wrapPanel2.Children.Add(border2);
		(Quick, string, string, string)[] array2 = new (Quick, string, string, string)[6]
		{
			(Quick.All, "\ue8b3", "TextMutedBrush", L("Tất cả", "All")),
			(Quick.Threat, "\ue7ba", "WarnBrush", L("Cần chú ý", "Flagged")),
			(Quick.Open, "\ue71b", "OkBrush", L("Đang kết nối", "Open")),
			(Quick.Blocked, "\ue733", "ErrBrush", L("Đã chặn", "Blocked")),
			(Quick.New, "\ue734", "WarnBrush", L("Chương trình lạ", "New programs")),
			(Quick.Unsigned, "\uea18", "WarnBrush", L("Chưa ký số", "Unsigned"))
		};
		for (int i = 0; i < array2.Length; i++)
		{
			var (quick, glyph, brushKey, text2) = array2[i];
			_quickText[quick] = text2;
			ToggleButton toggleButton = new ToggleButton
			{
				Content = ChipContent(glyph, text2, brushKey),
				Template = ChipTemplate.Value,
				Height = 32.0,
				Padding = new Thickness(12.0, 0.0, 10.0, 0.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 6.0),
				IsChecked = (quick == Quick.All),
				Tag = quick,
				Cursor = Cursors.Hand,
				FocusVisualStyle = null
			};
			toggleButton.SetResourceReference(Control.ForegroundProperty, "TextBrush");
			toggleButton.Click += (object s, RoutedEventArgs __) =>
			{
				SetQuick((Quick)((ToggleButton)s).Tag);
			};
			_quickBtns.Add(toggleButton);
			wrapPanel2.Children.Add(toggleButton);
		}
		_sort = new ComboBox
		{
			Width = 170.0,
			Height = 30.0,
			Margin = new Thickness(8.0, 0.0, 12.0, 6.0),
			VerticalContentAlignment = VerticalAlignment.Center,
			ToolTip = L("Sắp xếp danh sách", "Sort the list")
		};
		array = new string[9]
		{
			L("Thứ tự xuất hiện", "In order seen"),
			L("Mới nhất trước", "Newest first"),
			L("Theo chương trình", "By program"),
			L("Nhiều kết nối nhất", "Most connections"),
			L("Theo trạng thái", "By status"),
			L("Dùng mạng nhiều nhất", "Most data used"),
			L("Tốc độ cao → thấp", "Speed high → low"),
			L("Tốc độ thấp → cao", "Speed low → high"),
			L("Theo cột đã bấm", "By clicked column")
		};
		foreach (string newItem in array)
		{
			_sort.Items.Add(newItem);
		}
		_sort.SelectedIndex = 0;
		_sort.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			ApplySort();
		};
		wrapPanel2.Children.Add(_sort);
		_range = new ComboBox
		{
			Width = 130.0,
			Height = 30.0,
			Margin = new Thickness(0.0, 0.0, 12.0, 6.0),
			VerticalContentAlignment = VerticalAlignment.Center,
			ToolTip = L($"Lịch sử kết nối được lưu tự động {30} ngày", $"Connection history is kept automatically for {30} days")
		};
		array = new string[4]
		{
			L("Phiên này", "This session"),
			L("24 giờ qua", "Last 24 hours"),
			L("7 ngày qua", "Last 7 days"),
			L("30 ngày qua", "Last 30 days")
		};
		foreach (string newItem2 in array)
		{
			_range.Items.Add(newItem2);
		}
		_range.SelectedIndex = 1;
		_range.SelectionChanged += (object _, SelectionChangedEventArgs __) =>
		{
			ApplyFilter();
		};
		wrapPanel2.Children.Add(_range);
		_chkLan = Chk(L("Ẩn mạng LAN", "Hide LAN"), on: false);
		_chkScroll = Chk(L("Tự cuộn", "Auto scroll"), on: true);
		_chkScroll.ToolTip = L("Tự cuộn tới dòng mới nhất khi có kết nối mới", "Scroll to the newest row when a connection appears");
		wrapPanel2.Children.Add(_chkLan);
		wrapPanel2.Children.Add(_chkScroll);
		_chkOnline = Chk(L("Tra tổ chức online (ipinfo.io)", "Online owner lookup (ipinfo.io)"), on: true);
		_chkOnline.ToolTip = L("Gửi IP đích tới ipinfo.io để biết tổ chức sở hữu / vị trí. Tắt = không gửi IP đi đâu (chỉ tra rDNS tại máy).", "Sends remote IPs to ipinfo.io to show the owner / location. Off = no IP leaves this PC (local rDNS only).");
		_chkTitle = Chk(L("Lấy tiêu đề web", "Get web title"), on: true);
		stackPanel2.Children.Add(wrapPanel2);
		ScrollViewer topScroll = new ScrollViewer
		{
			Content = stackPanel2,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Focusable = false
		};
		Grid.SetRow(topScroll, 0);
		grid.Children.Add(topScroll);
		grid.SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			topScroll.MaxHeight = Math.Max(140.0, e.NewSize.Height - 220.0);
		};
		DockPanel dockPanel2 = new DockPanel();
		Grid grid3 = BuildRowGrid(header: true);
		grid3.Margin = new Thickness(2.0, 0.0, 20.0, 4.0);
		DockPanel.SetDock(grid3, Dock.Top);
		dockPanel2.Children.Add(grid3);
		_list = new ListBox
		{
			BorderThickness = new Thickness(0.0),
			Background = Brushes.Transparent,
			SelectionMode = SelectionMode.Extended
		};
		ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
		VirtualizingPanel.SetIsVirtualizing(_list, value: true);
		VirtualizingPanel.SetVirtualizationMode(_list, VirtualizationMode.Recycling);
		VirtualizingPanel.SetScrollUnit(_list, ScrollUnit.Pixel);
		_list.ItemsSource = _rows;
		_list.ItemTemplate = RowTemplate();
		Style style = new Style(typeof(ListBoxItem));
		ControlTemplate value = new ControlTemplate(typeof(ListBoxItem))
		{
			VisualTree = new FrameworkElementFactory(typeof(ContentPresenter))
		};
		style.Setters.Add(new Setter(Control.TemplateProperty, value));
		style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
		style.Setters.Add(new Setter(Control.ForegroundProperty, new Binding("RowBrush")));
		_list.ItemContainerStyle = style;
		_list.ContextMenu = new ContextMenu();
		_list.ContextMenuOpening += (object _, ContextMenuEventArgs e) =>
		{
			if (Current() == null)
			{
				e.Handled = true;
			}
			else
			{
				_list.ContextMenu = BuildMenu(Current());
			}
		};
		_list.MouseDoubleClick += (object _, MouseButtonEventArgs e) =>
		{
			RowVm rowVm2 = Hit(e.OriginalSource, out var _);
			if (rowVm2 != null)
			{
				OpenDetail(rowVm2);
			}
		};
		_list.PreviewMouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
		{
			RowVm rowVm2 = Hit(e.OriginalSource, out var tag);
			if (rowVm2 != null)
			{
				switch (tag)
				{
				case "ip":
					e.Handled = true;
					OpenIp(rowVm2, "auto");
					break;
				case "note":
					e.Handled = true;
					EditNote(rowVm2);
					break;
				case "info":
					e.Handled = true;
					OpenDetail(rowVm2);
					break;
				case "block":
					e.Handled = true;
					QuickToggleBlock(rowVm2);
					break;
				case "speed":
					e.Handled = true;
					_sort.SelectedIndex = ((_sort.SelectedIndex == 6) ? 7 : 6);
					break;
				default:
					if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == 0)
					{
						OpenDetail(rowVm2);
					}
					break;
				}
			}
		};
		dockPanel2.Children.Add(_list);
		Grid.SetRow(dockPanel2, 4);
		grid.Children.Add(dockPanel2);
		_status = Txt("", 12.0, "TextMutedBrush");
		_status.Margin = new Thickness(2.0, 8.0, 0.0, 0.0);
		_status.TextWrapping = TextWrapping.NoWrap;
		_status.TextTrimming = TextTrimming.CharacterEllipsis;
		Grid.SetRow(_status, 5);
		grid.Children.Add(_status);
		Content = grid;
		foreach (NetRecord item in _book.Restore(_store.History))
		{
			if (string.IsNullOrEmpty(item.Desc) && _store.DescCache.TryGetValue(item.Ip, out var value2))
			{
				item.Desc = value2;
			}
			RowVm rowVm = new RowVm(item, this);
			_vmByKey[item.Key] = rowVm;
			_rows.Add(rowVm);
			StartSig(item.ExePath);
		}
		_list.GroupStyle.Add(new GroupStyle
		{
			HeaderTemplate = (DataTemplate)XamlReader.Parse("<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">\r\n  <TextBlock Margin=\"4,12,0,6\" FontSize=\"13.5\" FontWeight=\"SemiBold\" Foreground=\"{DynamicResource TextBrush}\">\r\n    <Run Text=\"{Binding Name, Mode=OneWay}\"/><Run Text=\"   ·   \" Foreground=\"{DynamicResource TextMutedBrush}\"/><Run Text=\"{Binding ItemCount, Mode=OneWay}\" Foreground=\"{DynamicResource TextMutedBrush}\"/><Run Text=\" " + L("kết nối", "connections") + "\" Foreground=\"{DynamicResource TextMutedBrush}\"/>\r\n  </TextBlock>\r\n</DataTemplate>")
		});
		VirtualizingPanel.SetIsVirtualizingWhenGrouping(_list, value: true);
		ApplyFilter();
		_filter.TextChanged += (object _, TextChangedEventArgs __) =>
		{
			ApplyFilter();
		};
		_chkLan.Click += (object _, RoutedEventArgs __) =>
		{
			ApplyFilter();
		};
		_chkScroll.Click += (object _, RoutedEventArgs __) =>
		{
			if (_chkScroll.IsChecked == true)
			{
				ClearSort();
				ScrollToEnd();
			}
		};
		_chkOnline.Click += (object _, RoutedEventArgs __) =>
		{
			if (_chkOnline.IsChecked == true)
			{
				foreach (RowVm row in _rows)
				{
					if (!_store.DescCache.ContainsKey(row.R.Ip))
					{
						StartLookup(row.R, force: true);
					}
				}
			}
		};
		_timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(1000L)
		};
		_timer.Tick += (object? _, EventArgs __) =>
		{
			if (!_busy && IsVisible && !_paused)
			{
				_ = TickAsync();
			}
		};
		DispatcherTimer dispatcherTimer = new DispatcherTimer();
		dispatcherTimer.Interval = TimeSpan.FromSeconds(30L);
		dispatcherTimer.Tick += (object? _, EventArgs __) =>
		{
			if (!IsVisible)
			{
				CheckExpiredBlocks();
			}
		};
		_expTimer?.Stop();
		_expTimer = dispatcherTimer;
		dispatcherTimer.Start();
		Loaded += (object _, RoutedEventArgs __) =>
		{
			_timer.Start();
			_ = TickAsync();
			_ = LoadGeoAsync();
		};
		Unloaded += (object _, RoutedEventArgs __) =>
		{
			_timer.Stop();
			SaveAll(sync: true);
			_detailWin?.Close();
		};
	}

	public void Reload()
	{
		_timer.Start();
		TickAsync();
	}

	private static string ColDefsXaml()
	{
		return string.Concat("<Grid.ColumnDefinitions>", string.Concat(ColWidths.Select((string w) => "<ColumnDefinition Width=\"" + w + "\"/>")), "</Grid.ColumnDefinitions>");
	}

	private Grid BuildRowGrid(bool header)
	{
		Grid grid = new Grid();
		string[] colWidths = ColWidths;
		foreach (string text in colWidths)
		{
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = (text.EndsWith("*") ? new GridLength(double.Parse(text.TrimEnd('*'), CultureInfo.InvariantCulture), GridUnitType.Star) : new GridLength(double.Parse(text, CultureInfo.InvariantCulture)))
			});
		}
		string[] array = new string[12]
		{
			"",
			L("Trạng thái", "Status"),
			L("Chương trình", "Program"),
			L("Đích (bấm IP để mở web)", "Destination (click IP to open)"),
			L("Tổ chức / vị trí", "Owner / location"),
			L("Trang web", "Website"),
			L("Cổng", "Port"),
			L("Số KN", "Conns"),
			L("Thời gian", "Time"),
			L("Ghi chú của tôi", "My note"),
			L("Thao tác", "Action"),
			""
		};
		string[] array2 = new string[12]
		{
			null, "StatusText", "Program", "Ip", "OrgLine", "WebLine", "Port", "Count", "FirstTicks", "NoteText",
			"BlockAction", null
		};
		for (int j = 0; j < array.Length; j++)
		{
			TextBlock textBlock = Txt(array[j], 11.5, "TextMutedBrush", FontWeights.SemiBold);
			textBlock.TextWrapping = TextWrapping.NoWrap;
			textBlock.TextTrimming = TextTrimming.CharacterEllipsis;
			textBlock.Margin = new Thickness((j == 1) ? 10 : 6, 0.0, 4.0, 0.0);
			if (header && j < array2.Length && array2[j] != null)
			{
				string path = array2[j];
				string item = array[j];
				textBlock.Cursor = Cursors.Hand;
				textBlock.Background = Brushes.Transparent;
				textBlock.ToolTip = ((j == 5) ? L("Trang web = tiêu đề trang chủ của IP đích (CA05 tự mở thẳng IP để đọc), dòng dưới là mô tả trang.\nGiúp đoán IP thuộc dịch vụ gì. Trống = IP không có trang web, hoặc chỉ trả trang lỗi (đã lọc bỏ).\nBấm để sắp xếp A → Z, bấm lần nữa Z → A", "Website = home page title of the destination IP (CA05 opens the IP directly to read it); the line below is the page description.\nHelps tell which service the IP belongs to. Empty = no website, or only an error page (filtered out).\nClick to sort A → Z, click again for Z → A") : L("Bấm để sắp xếp A → Z, bấm lần nữa Z → A", "Click to sort A → Z, click again for Z → A"));
				_heads.Add((textBlock, item, path));
				textBlock.MouseLeftButtonUp += (object _, MouseButtonEventArgs __) =>
				{
					HeaderSort(path);
				};
			}
			Grid.SetColumn(textBlock, j);
			grid.Children.Add(textBlock);
		}
		return grid;
	}

	private static DataTemplate RowTemplate()
	{
		string[] array = new string[11]
		{
			"<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:v=\"clr-namespace:SysInfoWpf.Views;assembly=CA05\">\r\n<Border BorderThickness=\"1\" CornerRadius=\"8\" Margin=\"0,0,4,6\" MinHeight=\"48\"\r\n        ToolTipService.ShowDuration=\"60000\" ToolTipService.InitialShowDelay=\"350\" ToolTipService.Placement=\"Mouse\">\r\n  <Border.ToolTip><ToolTip><v:NetRowTip/></ToolTip></Border.ToolTip>\r\n  <Border.Style>\r\n    <Style TargetType=\"Border\">\r\n      <Setter Property=\"Background\" Value=\"{DynamicResource SurfaceBrush}\"/>\r\n      <Setter Property=\"BorderBrush\" Value=\"{DynamicResource LineBrush}\"/>\r\n      <Style.Triggers>\r\n        <DataTrigger Binding=\"{Binding Blocked}\" Value=\"True\">\r\n          <Setter Property=\"Background\" Value=\"{DynamicResource ErrBgBrush}\"/>\r\n          <Setter Property=\"BorderBrush\" Value=\"{DynamicResource ErrBrush}\"/>\r\n        </DataTrigger>\r\n        <Trigger Property=\"IsMouseOver\" Value=\"True\"><Setter Property=\"BorderBrush\" Value=\"{DynamicResource AccentBrush}\"/></Trigger>\r\n        <DataTrigger Binding=\"{Binding IsSelected, RelativeSource={RelativeSource AncestorType=ListBoxItem}}\" Value=\"True\">\r\n          <Setter Property=\"Background\" Value=\"{DynamicResource AccentSoftBrush}\"/>\r\n          <Setter Property=\"BorderBrush\" Value=\"{DynamicResource AccentBrush}\"/>\r\n        </DataTrigger>\r\n      </Style.Triggers>\r\n    </Style>\r\n  </Border.Style>\r\n  <Grid>",
			ColDefsXaml(),
			"\r\n    <Border Grid.Column=\"0\" CornerRadius=\"7,0,0,7\" Background=\"{Binding PillFg}\"/>\r\n    <Border Grid.Column=\"1\" Background=\"{Binding PillBg}\" CornerRadius=\"10\" Padding=\"9,2\" Margin=\"8,0,4,0\" MinWidth=\"110\" HorizontalAlignment=\"Left\" VerticalAlignment=\"Center\">\r\n      <TextBlock Text=\"{Binding StatusText}\" Foreground=\"{Binding PillFg}\" FontSize=\"11.5\" FontWeight=\"SemiBold\" HorizontalAlignment=\"Center\"/>\r\n    </Border>\r\n    <DockPanel Grid.Column=\"2\" VerticalAlignment=\"Center\" Margin=\"6,0,4,0\">\r\n      <Image DockPanel.Dock=\"Left\" Source=\"{Binding Icon}\" Width=\"20\" Height=\"20\" Margin=\"0,0,8,0\"/>\r\n      <StackPanel DockPanel.Dock=\"Right\" Tag=\"speed\" Cursor=\"Hand\" Background=\"Transparent\" Visibility=\"{Binding ProgSpeedVis}\" Margin=\"6,0,0,0\" VerticalAlignment=\"Center\" ToolTip=\"",
			L("Tốc độ cả chương trình (cộng mọi kết nối đang mở): ↓ tải về · ↑ gửi đi. Bấm để sắp xếp tốc độ cao → thấp, bấm lại thấp → cao", "Whole-program speed (all open connections): ↓ download · ↑ upload. Click to sort speed high → low, click again low → high"),
			"\">\r\n        <TextBlock Text=\"{Binding ProgDown}\" FontSize=\"11.5\" FontWeight=\"SemiBold\" Foreground=\"{DynamicResource LinkBrush}\" HorizontalAlignment=\"Right\"/>\r\n        <TextBlock Text=\"{Binding ProgUp}\" FontSize=\"11.5\" FontWeight=\"SemiBold\" Foreground=\"{DynamicResource OkBrush}\" HorizontalAlignment=\"Right\"/>\r\n      </StackPanel>\r\n      <StackPanel>\r\n        <TextBlock Text=\"{Binding Program}\" FontWeight=\"SemiBold\" TextTrimming=\"CharacterEllipsis\"/>\r\n        <TextBlock Text=\"{Binding ProgLine2}\" Foreground=\"{Binding ProgLine2Brush}\" FontSize=\"11.5\" TextTrimming=\"CharacterEllipsis\"/>\r\n      </StackPanel>\r\n    </DockPanel>\r\n    <StackPanel Grid.Column=\"3\" VerticalAlignment=\"Center\" Margin=\"6,0,4,0\">\r\n      <TextBlock Tag=\"ip\" Text=\"{Binding Ip}\" Foreground=\"{Binding IpBrush}\" TextDecorations=\"Underline\" Cursor=\"Hand\" HorizontalAlignment=\"Left\" TextTrimming=\"CharacterEllipsis\"/>\r\n      <TextBlock Text=\"{Binding Domain}\" TextTrimming=\"CharacterEllipsis\" FontSize=\"11.5\" Foreground=\"{DynamicResource TextMutedBrush}\"/>\r\n    </StackPanel>\r\n    <StackPanel Grid.Column=\"4\" VerticalAlignment=\"Center\" Margin=\"6,0,4,0\">\r\n      <TextBlock Text=\"{Binding OrgLine}\" FontWeight=\"SemiBold\" TextTrimming=\"CharacterEllipsis\"/>\r\n      <DockPanel>\r\n        <Image DockPanel.Dock=\"Left\" Source=\"{Binding Flag}\" Visibility=\"{Binding FlagVis}\" Width=\"20\" Height=\"14\" Stretch=\"Uniform\" Margin=\"0,1,6,0\" VerticalAlignment=\"Center\"/>\r\n        <TextBlock DockPanel.Dock=\"Left\" Text=\"{Binding CountryLine}\" Foreground=\"{Binding CountryBrush}\" FontWeight=\"Bold\" FontSize=\"12\"/>\r\n        <TextBlock Text=\"{Binding OrgLine3}\" TextTrimming=\"CharacterEllipsis\" FontSize=\"11.5\" Foreground=\"{DynamicResource TextMutedBrush}\"/>\r\n      </DockPanel>\r\n    </StackPanel>\r\n    ",
			null,
			null,
			null,
			null,
			null,
			null
		};
		InlineArray4<object> buffer = default;
		buffer[0] = 5;
		buffer[1] = "WebLine";
		buffer[2] = "WebLine2";
		buffer[3] = "";
		array[5] = string.Format("<StackPanel Grid.Column=\"{0}\" VerticalAlignment=\"Center\" Margin=\"6,0,4,0\">\r\n  <TextBlock Text=\"{{Binding {1}}}\" TextTrimming=\"CharacterEllipsis\" {3}/>\r\n  <TextBlock Text=\"{{Binding {2}}}\" TextTrimming=\"CharacterEllipsis\" FontSize=\"11.5\" Foreground=\"{{DynamicResource TextMutedBrush}}\"/>\r\n</StackPanel>", (ReadOnlySpan<object?>)buffer);
		array[6] = "\r\n    ";
		InlineArray4<object> buffer2 = default;
		buffer2[0] = 6;
		buffer2[1] = "PortText";
		buffer2[2] = "PortLine2";
		buffer2[3] = "";
		array[7] = string.Format("<StackPanel Grid.Column=\"{0}\" VerticalAlignment=\"Center\" Margin=\"6,0,4,0\">\r\n  <TextBlock Text=\"{{Binding {1}}}\" TextTrimming=\"CharacterEllipsis\" {3}/>\r\n  <TextBlock Text=\"{{Binding {2}}}\" TextTrimming=\"CharacterEllipsis\" FontSize=\"11.5\" Foreground=\"{{DynamicResource TextMutedBrush}}\"/>\r\n</StackPanel>", (ReadOnlySpan<object?>)buffer2);
		array[8] = "\r\n    <TextBlock Grid.Column=\"7\" Text=\"{Binding CountText}\" VerticalAlignment=\"Center\" Margin=\"6,0,4,0\"/>\r\n    ";
		InlineArray4<object> buffer3 = default;
		buffer3[0] = 8;
		buffer3[1] = "TimeLine1";
		buffer3[2] = "TimeLine2";
		buffer3[3] = "";
		array[9] = string.Format("<StackPanel Grid.Column=\"{0}\" VerticalAlignment=\"Center\" Margin=\"6,0,4,0\">\r\n  <TextBlock Text=\"{{Binding {1}}}\" TextTrimming=\"CharacterEllipsis\" {3}/>\r\n  <TextBlock Text=\"{{Binding {2}}}\" TextTrimming=\"CharacterEllipsis\" FontSize=\"11.5\" Foreground=\"{{DynamicResource TextMutedBrush}}\"/>\r\n</StackPanel>", (ReadOnlySpan<object?>)buffer3);
		array[10] = "\r\n    <TextBlock Grid.Column=\"9\" Tag=\"note\" Text=\"{Binding NoteCell}\" Foreground=\"{Binding NoteBrush}\" FontWeight=\"{Binding NoteWeight}\" Background=\"Transparent\"\r\n               Cursor=\"Hand\" VerticalAlignment=\"Center\" Margin=\"6,0,4,0\" TextTrimming=\"CharacterEllipsis\"/>\r\n    <Border Grid.Column=\"10\" Tag=\"block\" Cursor=\"Hand\" CornerRadius=\"6\" BorderThickness=\"1\" BorderBrush=\"{Binding BlockActionBrush}\" Padding=\"6,3\" Margin=\"2,0,4,0\"\r\n            HorizontalAlignment=\"Center\" VerticalAlignment=\"Center\" Background=\"Transparent\">\r\n      <TextBlock Text=\"{Binding BlockAction}\" Foreground=\"{Binding BlockActionBrush}\" FontSize=\"11.5\" FontWeight=\"SemiBold\"/>\r\n    </Border>\r\n    <TextBlock Grid.Column=\"11\" Tag=\"info\" Text=\"ⓘ\" FontSize=\"16\" Cursor=\"Hand\" Background=\"Transparent\" VerticalAlignment=\"Center\" HorizontalAlignment=\"Center\"\r\n               Foreground=\"{DynamicResource LinkBrush}\"/>\r\n  </Grid>\r\n</Border>\r\n</DataTemplate>";
		return (DataTemplate)XamlReader.Parse(string.Concat(array));
	}

	private static RowVm Hit(object source, out string tag)
	{
		tag = null;
		for (DependencyObject dependencyObject = source as DependencyObject; dependencyObject != null; dependencyObject = ((dependencyObject is Visual || dependencyObject is Visual3D) ? VisualTreeHelper.GetParent(dependencyObject) : LogicalTreeHelper.GetParent(dependencyObject)))
		{
			if (tag == null && dependencyObject is FrameworkElement { Tag: string tag2 })
			{
				tag = tag2;
			}
			if (dependencyObject is ListBoxItem listBoxItem)
			{
				return listBoxItem.DataContext as RowVm;
			}
		}
		return null;
	}

	private void HeaderSort(string path)
	{
		_headDir = ((_headPath == path && _headDir == ListSortDirection.Ascending) ? ListSortDirection.Descending : ListSortDirection.Ascending);
		_headPath = path;
		ICollectionView defaultView = CollectionViewSource.GetDefaultView(_rows);
		defaultView.SortDescriptions.Clear();
		defaultView.SortDescriptions.Add(new SortDescription(path, _headDir));
		if (defaultView is ListCollectionView listCollectionView)
		{
			listCollectionView.IsLiveSorting = true;
		}
		foreach (var head in _heads)
		{
			head.tb.Text = ((head.path == path) ? (head.text + ((_headDir == ListSortDirection.Ascending) ? "  ▲" : "  ▼")) : head.text);
		}
		_chkScroll.IsChecked = false;
		_headSorting = true;
		_sort.SelectedIndex = 8;
		_headSorting = false;
	}

	private void ApplySort()
	{
		if (_headSorting)
		{
			return;
		}
		if (_sort.SelectedIndex == 8 && _headPath == null)
		{
			_sort.SelectedIndex = 0;
		}
		else
		{
			if (_sort.SelectedIndex == 8)
			{
				return;
			}
			_headPath = null;
			foreach (var head in _heads)
			{
				head.tb.Text = head.text;
			}
			ICollectionView defaultView = CollectionViewSource.GetDefaultView(_rows);
			defaultView.SortDescriptions.Clear();
			if (defaultView is ListCollectionView listCollectionView)
			{
				listCollectionView.IsLiveSorting = true;
			}
			switch (_sort.SelectedIndex)
			{
			case 1:
				defaultView.SortDescriptions.Add(new SortDescription("FirstTicks", ListSortDirection.Descending));
				break;
			case 2:
				defaultView.SortDescriptions.Add(new SortDescription("Program", ListSortDirection.Ascending));
				break;
			case 3:
				defaultView.SortDescriptions.Add(new SortDescription("Count", ListSortDirection.Descending));
				break;
			case 4:
				defaultView.SortDescriptions.Add(new SortDescription("StatusText", ListSortDirection.Ascending));
				break;
			case 5:
				defaultView.SortDescriptions.Add(new SortDescription("Used", ListSortDirection.Descending));
				break;
			case 6:
				defaultView.SortDescriptions.Add(new SortDescription("SpeedDesc", ListSortDirection.Descending));
				break;
			case 7:
				defaultView.SortDescriptions.Add(new SortDescription("SpeedAsc", ListSortDirection.Ascending));
				break;
			}
			if (_sort.SelectedIndex > 0)
			{
				_chkScroll.IsChecked = false;
			}
		}
	}

	private void ClearSort()
	{
		if (_sort.SelectedIndex != 0)
		{
			_sort.SelectedIndex = 0;
		}
	}

	private void ScrollToEnd()
	{
		object obj = CollectionViewSource.GetDefaultView(_rows).Cast<object>().LastOrDefault();
		if (obj != null)
		{
			_list.ScrollIntoView(obj);
		}
	}

	private Func<RowVm, bool> BaseFilter()
	{
		string q = (_filter.Text ?? "").Trim();
		bool hideLan = _chkLan.IsChecked == true;
		DateTime since = _range.SelectedIndex switch
		{
			0 => _sessionStart, 
			1 => DateTime.Now.AddHours(-24.0), 
			2 => DateTime.Now.AddDays(-7.0), 
			_ => DateTime.MinValue, 
		};
		return (RowVm vm) =>
		{
			if (!vm.R.Open && vm.R.Last < since)
			{
				return false;
			}
			if (hideLan && NetMonitorLogic.IsLanIp(vm.Ip))
			{
				return false;
			}
			if (q.Length == 0)
			{
				return true;
			}
			string[] array = new string[5] { vm.Program, vm.Ip, vm.Domain, vm.Desc, vm.NoteText };
			foreach (string text in array)
			{
				if (!string.IsNullOrEmpty(text) && text.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
				{
					return true;
				}
			}
			return false;
		};
	}

	private void ApplyFilter()
	{
		Quick quick = _quick;
		Func<RowVm, bool> pass = BaseFilter();
		CollectionViewSource.GetDefaultView(_rows).Filter = (object o) =>
		{
			if (!(o is RowVm rowVm) || !pass(rowVm))
			{
				return false;
			}
			if (quick == Quick.Unsigned && !rowVm.Unsigned)
			{
				return false;
			}
			if (quick == Quick.Threat && !rowVm.Risky)
			{
				return false;
			}
			if (quick == Quick.Open && !rowVm.R.Open)
			{
				return false;
			}
			if (quick == Quick.Blocked && !rowVm.Blocked)
			{
				return false;
			}
			return (quick != Quick.New || rowVm.R.NewProgram) ? true : false;
		};
		if (_quickBtns.Count > 0)
		{
			UpdateQuickCounts();
		}
	}

	private RowVm Current()
	{
		return _list.SelectedItem as RowVm;
	}

	private List<string> SelectedIps()
	{
		return (from v in _list.SelectedItems.OfType<RowVm>()
			select v.Ip).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	private void OpenDetail(RowVm vm)
	{
		if (vm == null)
		{
			return;
		}
		_detailVm = vm;
		if (_detailWin == null)
		{
			_detail = new StackPanel
			{
				Margin = new Thickness(22.0, 18.0, 22.0, 14.0)
			};
			_detailWin = new Window
			{
				Title = L("Chi tiết kết nối", "Connection details"),
				Width = 860.0,
				Height = 900.0,
				MinWidth = 560.0,
				MinHeight = 480.0,
				Owner = Host,
				ShowInTaskbar = false,
				WindowStartupLocation = ((Host == null) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner),
				Content = new ScrollViewer
				{
					Content = _detail,
					VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
					HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
				}
			};
			_detailWin.SetResourceReference(Control.BackgroundProperty, "WindowBgBrush");
			_detailWin.SetResourceReference(Control.ForegroundProperty, "TextBrush");
			_detailWin.Closed += (object? _, EventArgs __) =>
			{
				_detailWin = null;
				_detailVm = null;
				_detail = null;
			};
			_detailWin.Show();
		}
		else if (_detailWin.WindowState == WindowState.Minimized)
		{
			_detailWin.WindowState = WindowState.Normal;
		}
		ShowDetail();
	}

	private async Task TickAsync()
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		try
		{
			DateTime now = DateTime.Now;
			bool needDns = (now - _lastDns).TotalSeconds >= 3.0;
			bool needFw = (now - _lastFw).TotalSeconds >= 5.0 || !_seeded;
			List<(string ip, int remotePort, int localPort, bool halfOpen)> probes = new List<(string, int, int, bool)>();
			var (tcp, dns, fw, apps, self) = await Task.Run(() =>
			{
				Dictionary<string, string> item = (needDns ? NetMonitorService.ReadDnsCache() : null);
				List<NetConnection> item2 = NetMonitorService.ReadConnections(probes);
				HashSet<string> item3 = null;
				HashSet<string> item4 = null;
				NetMonitorService.SelfNet item5 = null;
				if (needFw)
				{
					try
					{
						item3 = FirewallBlockerService.ListBlockedIps();
					}
					catch
					{
					}
					try
					{
						item4 = new HashSet<string>(from r in FirewallBlockerService.ReadOwnRules()
							where r.Enabled && r.Action == 0 && !string.IsNullOrWhiteSpace(r.ApplicationName)
							select FirewallBlockerLogic.NormalizePath(r.ApplicationName), StringComparer.OrdinalIgnoreCase);
					}
					catch
					{
					}
					item5 = NetMonitorService.ReadSelfNet();
				}
				return (t: item2, d: item, f: item3, a: item4, s: item5);
			}).ConfigureAwait(continueOnCapturedContext: true);
			if (now >= _badIpNext)
			{
				_badIpNext = NetBadIpFeed.NextCheck(now, haveList: true);
				RefreshBadIps();
			}
			ApplySnapshot(tcp, probes, dns, fw, apps, self, now, needFw);
		}
		catch (Exception ex)
		{
			Diag.Log("NetMonitor", "Warn", "Quét lỗi: " + Diag.Reason(ex), ex);
		}
		finally
		{
			_busy = false;
		}
	}

	private void ApplySnapshot(List<NetConnection> tcp, List<(string ip, int remotePort, int localPort, bool halfOpen)> probes, Dictionary<string, string> dns, HashSet<string> fw, HashSet<string> apps, NetMonitorService.SelfNet self, DateTime now, bool needFw)
	{
		if (dns != null)
		{
			_dns = dns;
			_lastDns = now;
		}
		if (self != null)
		{
			_scan.OnLink = self.OnLinkV6;
		}
		List<NetConnection> list = NetTableParser.Visible(tcp, probes, _scan, now);
		UpdateRates(list, now);
		int num = Enumerable.Count(list, (NetConnection c) => !c.V6);
		int value = list.Count - num;
		int num2 = Enumerable.Count(list, (NetConnection c) => c.Inbound);
		_ipMix = L($"IPv4 {num} · IPv6 {value}" + ((num2 > 0) ? $" · {num2} kết nối VÀO máy" : ""), $"IPv4 {num} · IPv6 {value}" + ((num2 > 0) ? $" · {num2} inbound" : ""));
		if (needFw)
		{
			if (fw != null)
			{
				_fwKeys = fw;
			}
			if (apps != null)
			{
				_blockedApps = apps;
			}
			if (self != null)
			{
				_self = self;
			}
			_lastFw = now;
			SeedBlockList();
		}
		List<NetSnapItem> snap = NetTableParser.Items(list, _dns);
		bool learning = now < _learnUntil;
		NetRecordBook.MergeResult mergeResult = _book.Merge(snap, now, learning);
		if (mergeResult.KnownChanged)
		{
			_knownDirty = true;
		}
		foreach (NetRecord item in mergeResult.Removed)
		{
			if (_vmByKey.Remove(item.Key, out var value2))
			{
				_rows.Remove(value2);
			}
		}
		RowVm rowVm = null;
		foreach (NetRecord item2 in mergeResult.Added)
		{
			item2.Desc = DescFor(item2.Ip);
			RowVm rowVm2 = new RowVm(item2, this);
			_vmByKey[item2.Key] = rowVm2;
			_rows.Add(rowVm2);
			rowVm = rowVm2;
			StartLookup(item2, force: false);
			StartSig(item2.ExePath);
		}
		if (needFw)
		{
			CheckExpiredBlocks();
		}
		if ((mergeResult.Added.Count > 0) | needFw)
		{
			FillMissingPaths();
		}
		DateTime recent = now.AddMinutes(-10.0);
		_fanOut = _book.Records.Where((NetRecord r) => r.Last >= recent).GroupBy((NetRecord r) => r.Program ?? "", StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, NetRecord> g) => g.Key, (IGrouping<string, NetRecord> g) => g.Select((NetRecord r) => r.Ip).Distinct().Count(), StringComparer.OrdinalIgnoreCase);
		_progRate = _rows.Where((RowVm v) => v.R.Open).GroupBy((RowVm v) => v.Program ?? "", StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, RowVm> g) => g.Key, (IGrouping<string, RowVm> g) => (g.Sum((RowVm v) => _rates.Rate(v.R.Key).down), g.Sum((RowVm v) => _rates.Rate(v.R.Key).up)), StringComparer.OrdinalIgnoreCase);
		IReadOnlyCollection<string> changed = _rates.Changed;
		foreach (RowVm row in _rows)
		{
			if (((row.R.Dirty || row.R.Open) | needFw) || changed.Contains(row.R.Key))
			{
				row.Refresh();
				row.R.Dirty = false;
			}
		}
		UpdateSpeed();
		if (rowVm != null && _chkScroll.IsChecked == true)
		{
			ScrollToEnd();
		}
		if (_detailVm != null && (_detailVm.R.Open | needFw))
		{
			ShowDetail();
		}
		if ((now - _lastSave).TotalSeconds >= 30.0)
		{
			SaveAll();
		}
		UpdateStatus(learning);
	}

	private void FillMissingPaths()
	{
		Dictionary<string, string> dictionary = null;
		foreach (RowVm row in _rows)
		{
			if (!string.IsNullOrEmpty(row.R.ExePath) || string.IsNullOrEmpty(row.R.Program))
			{
				continue;
			}
			if (dictionary == null)
			{
				dictionary = _rows.Where((RowVm v) => !string.IsNullOrEmpty(v.R.ExePath) && !string.IsNullOrEmpty(v.R.Program)).GroupBy((RowVm v) => v.R.Program, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, RowVm> g) => g.Key, (IGrouping<string, RowVm> g) => g.First().R.ExePath, StringComparer.OrdinalIgnoreCase);
			}
			if (dictionary.TryGetValue(row.R.Program, out var value))
			{
				row.SetPath(value);
				StartSig(value);
			}
		}
	}

	private void SeedBlockList()
	{
		if (_seeded)
		{
			return;
		}
		_seeded = true;
		if (_store.BlockListExists)
		{
			return;
		}
		foreach (string fwKey in _fwKeys)
		{
			_store.Blocked[fwKey] = new NetMonitorStore.BlockEntry
			{
				Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
				Note = (NoteFor(fwKey)?.Text ?? "")
			};
		}
		_store.SaveBlocked();
	}

	private void SaveAll(bool sync = false)
	{
		if (_descDirty)
		{
			_store.SaveDesc();
			_descDirty = false;
		}
		if (_knownDirty)
		{
			_store.Known = new HashSet<string>(_book.Known, StringComparer.OrdinalIgnoreCase);
			_store.SaveKnown();
			_knownDirty = false;
		}
		_lastSave = DateTime.Now;
		List<NetRecord> snap = _book.Records.ToList();
		if (sync)
		{
			SpinWait.SpinUntil(() => Volatile.Read(in _historySaving) == 0, 2000);
			_store.SaveHistory(snap);
		}
		else
		{
			if (Interlocked.Exchange(ref _historySaving, 1) != 0)
			{
				return;
			}
			Task.Run(() =>
			{
				try
				{
					_store.SaveHistory(snap);
				}
				catch (Exception ex)
				{
					Diag.Silent("NetMonitor.SaveHistory", ex);
				}
				finally
				{
					Interlocked.Exchange(ref _historySaving, 0);
				}
			});
		}
	}

	private void UpdateStatus(bool learning)
	{
		(List<string> add, List<string> remove) tuple = NetBlockSync.Diff(_store.Blocked.Keys, _fwKeys);
		List<string> item = tuple.add;
		List<string> item2 = tuple.remove;
		int num = item.Count + item2.Count;
		int num2 = Enumerable.Count(_fwKeys, IsRangeKey);
		int value = _fwKeys.Count - num2;
		SetLabel(_btnSync, (num > 0) ? L($"Đồng bộ ({num})", $"Sync ({num})") : L("Đồng bộ", "Sync"));
		if (num > 0)
		{
			Paint(_btnSync, Tone.Blue);
		}
		else
		{
			_btnSync.ClearValue(Control.BackgroundProperty);
			_btnSync.ClearValue(Control.BorderBrushProperty);
		}
		SetLabel(_btnBlocked, L($"Danh sách chặn ({_fwKeys.Count + _blockedApps.Count})", $"Block list ({_fwKeys.Count + _blockedApps.Count})"));
		Func<RowVm, bool> predicate = BaseFilter();
		List<RowVm> list = _rows.Where(predicate).ToList();
		_stOpen.Text = Enumerable.Count(list, (RowVm v) => v.R.Open).ToString("N0");
		_stTotal.Text = list.Count.ToString("N0");
		_stBlocked.Text = ((_blockedApps.Count > 0) ? L($"{value} IP · {num2} dải · {_blockedApps.Count} chương trình", $"{value} IP · {num2} ranges · {_blockedApps.Count} programs") : L($"{value} IP · {num2} dải", $"{value} IP · {num2} ranges"));
		_stNew.Text = Enumerable.Count(list, (RowVm v) => v.R.NewProgram).ToString("N0");
		List<RowVm> list2 = list.Where((RowVm v) => v.Risky).ToList();
		_stThreat.Text = list2.Count.ToString("N0");
		if (list2.Count == 0)
		{
			_banner.Visibility = Visibility.Collapsed;
		}
		else
		{
			int num3 = Enumerable.Count(list2, (RowVm v) => v.Threat.Level == ThreatLevel.Danger);
			List<string> values = (from g in list2.GroupBy((RowVm v) => v.Program + " — " + v.Threat.Tag, StringComparer.OrdinalIgnoreCase)
				select g.Key).Take(4).ToList();
			_bannerText.Text = ((num3 > 0) ? L($"⛔ Phát hiện {num3} kết nối NGUY HIỂM, {list2.Count - num3} cần chú ý", $"⛔ {num3} DANGEROUS connection(s), {list2.Count - num3} to review") : L($"⚠ Có {list2.Count} kết nối cần chú ý", $"⚠ {list2.Count} connection(s) to review")) + ":  " + string.Join("  ·  ", values) + L("   —  bấm để xem", "   —  click to view");
			_banner.SetResourceReference(Border.BackgroundProperty, (num3 > 0) ? "ErrBgBrush" : "WarnBgBrush");
			_banner.SetResourceReference(Border.BorderBrushProperty, (num3 > 0) ? "ErrBrush" : "WarnBrush");
			_banner.Visibility = Visibility.Visible;
		}
		UpdateQuickCounts();
		int value2 = CollectionViewSource.GetDefaultView(_rows).Cast<object>().Count();
		string text = L($"Đang hiển thị {value2} / {_rows.Count} dòng · {_ipMix} · cập nhật {DateTime.Now:HH:mm:ss}", $"Showing {value2} / {_rows.Count} rows · {_ipMix} · updated {DateTime.Now:HH:mm:ss}");
		if (_flash != null && DateTime.Now < _flashUntil)
		{
			text = _flash + "   ·   " + text;
		}
		if (num > 0)
		{
			text += L($" · Firewall lệch danh sách đã lưu {num} mục — bấm Đồng bộ", $" · Firewall differs from the saved list by {num} — press Sync");
		}
		if (learning)
		{
			text += L(" · Đang học các chương trình quen thuộc (45 giây đầu, chưa báo “lạ”)", " · Learning familiar programs (first 45 s, no alerts yet)");
		}
		if (!_admin)
		{
			text += L(" · Cần quyền Admin để chặn", " · Administrator rights needed to block");
		}
		_status.Text = text;
	}

	private static bool IsRangeKey(string k)
	{
		if (!k.Contains('/'))
		{
			return k.Contains('-');
		}
		return true;
	}

	private bool AppBlocked(RowVm vm)
	{
		if (!string.IsNullOrEmpty(vm.R.ExePath))
		{
			return _blockedApps.Contains(FirewallBlockerLogic.NormalizePath(vm.R.ExePath));
		}
		return false;
	}

	private string DescFor(string ip)
	{
		if (_store.DescCache.TryGetValue(ip, out var value))
		{
			return value;
		}
		if (_descMem.TryGetValue(ip, out value))
		{
			return value;
		}
		if (NetMonitorLogic.IsLanIp(ip))
		{
			return L("Mạng nội bộ (router / thiết bị LAN)", "Local network (router / LAN device)");
		}
		return L("Đang tra cứu...", "Looking up...");
	}

	private void StartLookup(NetRecord r, bool force)
	{
		string ip = r.Ip;
		if (NetMonitorLogic.IsLanIp(ip) || _pending.Contains(ip) || _store.DescCache.ContainsKey(ip) || (!force && _descMem.ContainsKey(ip)))
		{
			return;
		}
		bool online = _chkOnline.IsChecked == true;
		bool title = _chkTitle.IsChecked == true;
		string domain = r.Domain;
		_pending.Add(ip);
		Task.Run(async () =>
		{
			await _lookupGate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
			try
			{
				return await NetMonitorService.LookupDescAsync(ip, domain, online, title).ConfigureAwait(continueOnCapturedContext: false);
			}
			finally
			{
				_lookupGate.Release();
			}
		}).ContinueWith((Task<string> t) =>
		{
			_pending.Remove(ip);
			string text = ((t.Status == TaskStatus.RanToCompletion) ? t.Result : "");
			if (string.IsNullOrWhiteSpace(text))
			{
				text = (online ? L("Không tra cứu được", "Lookup failed") : L("Chưa rõ", "Unknown"));
			}
			else if (online)
			{
				_store.DescCache[ip] = text;
				_descDirty = true;
			}
			_descMem[ip] = text;
			foreach (RowVm row in _rows)
			{
				if (row.Ip == ip)
				{
					row.R.Desc = text;
					row.Refresh();
				}
			}
			if (_detailVm?.Ip == ip)
			{
				ShowDetail();
			}
		}, TaskScheduler.FromCurrentSynchronizationContext());
	}

	private NetNotes.Hit NoteFor(string ip)
	{
		return NetNotes.Find(ip, _store.IpNotes, _store.RangeNotes);
	}

	private void EditNote(RowVm vm)
	{
		if (vm == null)
		{
			return;
		}
		string text = vm.Desc ?? "";
		if (text.Length > 150)
		{
			text = text.Substring(0, 150) + "...";
		}
		NetNotes.Hit hit = NoteFor(vm.Ip);
		if (hit != null && hit.Range != null)
		{
			text += L("  |  Đang áp dụng ghi chú dải " + hit.Range + ": " + hit.Text, "  |  Range note " + hit.Range + " applies: " + hit.Text);
		}
		_store.IpNotes.TryGetValue(vm.Ip, out var value);
		string text2 = NetMonitorDialogs.Input(Host, L("Ghi chú cho IP " + vm.Ip, "Note for IP " + vm.Ip), L("Nhập ghi chú (để trống = xoá).\nMô tả tự động: " + text, "Type a note (empty = delete).\nAuto description: " + text), value, multiline: false, L("Lưu", "Save"));
		if (text2 != null)
		{
			if (text2.Length > 0)
			{
				_store.IpNotes[vm.Ip] = text2;
			}
			else
			{
				_store.IpNotes.Remove(vm.Ip);
			}
			if (_store.Blocked.TryGetValue(vm.Ip, out var value2))
			{
				value2.Note = text2;
				_store.SaveBlocked();
			}
			_store.SaveNotes();
			RefreshAll();
		}
	}

	private void EditRangeNote(RowVm vm)
	{
		if (vm == null)
		{
			return;
		}
		NetNotes.Hit hit = NoteFor(vm.Ip);
		string text = hit?.Range ?? NetNotes.DefaultRange(vm.Ip);
		string text2 = ((hit != null && hit.Range != null) ? hit.Text : "");
		if (text == null)
		{
			Warn(L("Ghi chú theo dải chỉ hỗ trợ IPv4.", "Range notes support IPv4 only."));
			return;
		}
		while (true)
		{
			(string, string)? tuple = NetMonitorDialogs.Input2(Host, L("Ghi chú theo dải IP", "Note for an IP range"), L("Dải IP dạng wildcard (vd 142.250.*) hoặc CIDR (vd 142.250.0.0/16).\nIP có ghi chú riêng thì ghi chú riêng được ưu tiên. Để trống ghi chú = xoá dải này.", "IP range as wildcard (e.g. 142.250.*) or CIDR (e.g. 142.250.0.0/16).\nAn IP's own note wins over a range note. Empty note = delete this range."), L("Dải IP:", "Range:"), text, L("Ghi chú:", "Note:"), text2, L("Lưu", "Save"));
			if (!tuple.HasValue)
			{
				return;
			}
			(text, text2) = tuple.Value;
			if (NetMonitorLogic.ParseTarget(text) != null)
			{
				break;
			}
			Warn(L("Dải IP không hợp lệ. Dùng dạng 142.250.* hoặc 142.250.0.0/16", "Invalid range. Use 142.250.* or 142.250.0.0/16"));
		}
		if (hit != null && hit.Range != null && !string.Equals(hit.Range, text, StringComparison.OrdinalIgnoreCase))
		{
			_store.RangeNotes.Remove(hit.Range);
		}
		if (text2.Length > 0)
		{
			_store.RangeNotes[text] = text2;
		}
		else
		{
			_store.RangeNotes.Remove(text);
		}
		_store.SaveNotes();
		RefreshAll();
	}

	private void OnManageNotes()
	{
		List<NetMonitorDialogs.PickRow> list = (from k in _store.IpNotes
			orderby k.Key
			select new NetMonitorDialogs.PickRow
			{
				Kind = "IP",
				Key = k.Key,
				Note = k.Value
			}).Concat(from k in _store.RangeNotes
			orderby k.Key
			select new NetMonitorDialogs.PickRow
			{
				Kind = L("DẢI", "RANGE"),
				Key = k.Key,
				Note = k.Value
			}).ToList();
		if (list.Count == 0)
		{
			Info(L("Chưa có ghi chú nào. Bấm vào ô “Ghi chú của tôi” trên 1 dòng để thêm.", "No notes yet. Click “My note” on a row to add one."));
			return;
		}
		List<NetMonitorDialogs.PickRow> list2 = NetMonitorDialogs.Pick(Host, L("Quản lý ghi chú", "Manage notes"), L("Tích các dòng muốn XOÁ ghi chú rồi bấm Xoá.", "Tick the notes to DELETE, then press Delete."), list, L("Xoá", "Delete"), new string[4]
		{
			L("Loại", "Type"),
			L("Giá trị", "Value"),
			L("Ghi chú", "Note"),
			""
		});
		if (list2 == null || list2.Count == 0)
		{
			return;
		}
		foreach (NetMonitorDialogs.PickRow item in list2)
		{
			_store.IpNotes.Remove(item.Key);
			_store.RangeNotes.Remove(item.Key);
		}
		_store.SaveNotes();
		RefreshAll();
	}

	private void RefreshAll()
	{
		foreach (RowVm row in _rows)
		{
			row.Refresh();
		}
		ShowDetail();
		UpdateStatus(DateTime.Now < _learnUntil);
	}

	private HashSet<string> ProtectedIps()
	{
		HashSet<string> hashSet = new HashSet<string>(_self.Gateways, StringComparer.OrdinalIgnoreCase);
		hashSet.UnionWith(_self.Dns);
		hashSet.UnionWith(_self.SelfIps);
		return hashSet;
	}

	private string BlockedStatus(string ip, out bool blocked)
	{
		blocked = true;
		if (_fwKeys.Contains(ip))
		{
			TimeSpan? timeSpan = TempLeft(ip);
			if (timeSpan.HasValue)
			{
				TimeSpan valueOrDefault = timeSpan.GetValueOrDefault();
				return L("Chặn tạm · còn " + NetMonitorLogic.FormatDuration(valueOrDefault, en: false), "Temp block · " + NetMonitorLogic.FormatDuration(valueOrDefault, en: true) + " left");
			}
			return L("Đã chặn IP", "IP blocked");
		}
		if (_fwKeys.Any((string k) => IsRangeKey(k) && NetMonitorLogic.Covers(k, ip)))
		{
			return L("Chặn theo dải", "Range blocked");
		}
		blocked = false;
		return null;
	}

	private bool BlockKeys(List<NetBlockTarget> todo, out List<string> fail)
	{
		fail = new List<string>();
		foreach (NetBlockTarget item in todo)
		{
			try
			{
				FwBlockIp(item.Key);
				_fwKeys.Add(item.Key);
				_store.AddBlocked(item.Key, NoteFor(item.Key)?.Text);
			}
			catch (Exception ex)
			{
				fail.Add(item.Key + ": " + Diag.Reason(ex));
			}
		}
		return fail.Count == 0;
	}

	private void UnblockKeys(IEnumerable<string> keys)
	{
		List<string> list = new List<string>();
		foreach (string item in keys.ToList())
		{
			try
			{
				FwUnblockIp(item);
				_fwKeys.Remove(item);
				_store.RemoveBlocked(item);
			}
			catch (Exception ex)
			{
				list.Add(item + ": " + Diag.Reason(ex));
			}
		}
		if (list.Count > 0)
		{
			Warn(L("Không bỏ chặn được:\n", "Couldn't unblock:\n") + string.Join("\n", list));
		}
		RefreshAll();
	}

	private List<NetBlockTarget> Vet(IEnumerable<NetBlockTarget> targets, List<string> notes)
	{
		List<NetBlockTarget> list = new List<NetBlockTarget>();
		HashSet<string> protectedIps = ProtectedIps();
		foreach (NetBlockTarget target in targets)
		{
			if (_fwKeys.Contains(target.Key))
			{
				notes.Add(L(target.Key + ": đã chặn từ trước", target.Key + ": already blocked"));
				continue;
			}
			string text = (target.IsRange ? NetMonitorLogic.RangeUnsafeReason(target, protectedIps, En) : NetMonitorLogic.ProtectedReason(target.Key, _self.Gateways, _self.Dns, _self.SelfIps, En));
			if (text != null)
			{
				notes.Add(target.Key + ": " + text);
			}
			else
			{
				list.Add(target);
			}
		}
		return list;
	}

	private void ConfirmAndBlock(List<NetBlockTarget> targets, List<string> notes, TimeSpan? temp = null)
	{
		List<NetBlockTarget> list = Vet(targets, notes);
		if (list.Count == 0)
		{
			if (notes.Count > 0)
			{
				Warn(string.Join("\n", notes));
			}
			return;
		}
		string text = string.Join("\n", list.Select((NetBlockTarget t) => (!t.IsRange) ? t.Key : L($"{t.Key}  (dải {NetMonitorLogic.AddressCount(t):N0} địa chỉ)", $"{t.Key}  (range of {NetMonitorLogic.AddressCount(t):N0} addresses)")));
		string text2 = L("Chặn các mục sau (cả chiều vào và ra)?\n\n" + text + "\n\nChỉ các mục này bị chặn, không ảnh hưởng IP khác.", "Block these (in and out)?\n\n" + text + "\n\nOnly these are blocked; other IPs are not affected.");
		if (list.Any(NetMonitorLogic.IsLan))
		{
			text2 += L("\n\nCó mục thuộc MẠNG NỘI BỘ: chặn có thể mất kết nối tới máy in, NAS, máy khác trong mạng.", "\n\nSome items are on your LOCAL NETWORK: blocking may cut printers, NAS or other PCs.");
		}
		if (notes.Count > 0)
		{
			text2 = text2 + "\n\n" + string.Join("\n", notes);
		}
		if (temp.HasValue)
		{
			TimeSpan valueOrDefault = temp.GetValueOrDefault();
			text2 += L("\n\nCHẶN TẠM " + NetMonitorLogic.FormatDuration(valueOrDefault, en: false) + ": hết giờ CA05 tự bỏ chặn.", "\n\nTEMPORARY BLOCK for " + NetMonitorLogic.FormatDuration(valueOrDefault, en: true) + ": CA05 unblocks automatically afterwards.");
		}
		if (!Confirm(text2))
		{
			return;
		}
		if (!BlockKeys(list, out var fail))
		{
			Warn(L("Không chặn được:\n", "Couldn't block:\n") + string.Join("\n", fail));
		}
		if (temp.HasValue)
		{
			TimeSpan valueOrDefault2 = temp.GetValueOrDefault();
			string until = DateTime.Now.Add(valueOrDefault2).ToString("o");
			foreach (NetBlockTarget item in list)
			{
				if (_store.Blocked.TryGetValue(item.Key, out var value))
				{
					value.Until = until;
				}
			}
			_store.SaveBlocked();
		}
		RefreshAll();
	}

	private TimeSpan? TempLeft(string key)
	{
		if (!_store.Blocked.TryGetValue(key, out var value) || string.IsNullOrEmpty(value.Until))
		{
			return null;
		}
		if (!DateTime.TryParse(value.Until, null, DateTimeStyles.RoundtripKind, out var result))
		{
			return null;
		}
		TimeSpan timeSpan = result - DateTime.Now;
		return (timeSpan < TimeSpan.Zero) ? TimeSpan.Zero : timeSpan;
	}

	private void CheckExpiredBlocks()
	{
		if (!_admin)
		{
			return;
		}
		List<string> list = ExpireTempBlocks(_store);
		if (list.Count == 0)
		{
			return;
		}
		foreach (string item in list)
		{
			_fwKeys.Remove(item);
		}
		Flash(L("Hết giờ chặn tạm → đã tự bỏ chặn: " + string.Join(", ", list), "Temporary block ended → unblocked: " + string.Join(", ", list)));
		RefreshAll();
	}

	public static List<string> ExpireTempBlocks(NetMonitorStore store = null)
	{
		List<string> list = new List<string>();
		if (DateTime.Now < _expireRetryAt)
		{
			return list;
		}
		try
		{
			if (store == null)
			{
				store = NetMonitorStore.Load();
			}
			DateTime now = DateTime.Now;
			foreach (string item in (from kv in store.Blocked
				where !string.IsNullOrEmpty(kv.Value?.Until) && DateTime.TryParse(kv.Value.Until, null, DateTimeStyles.RoundtripKind, out var result) && result <= now
				select kv.Key).ToList())
			{
				try
				{
					FwUnblockIp(item);
					store.Blocked.Remove(item);
					list.Add(item);
				}
				catch (Exception ex)
				{
					_expireRetryAt = now.AddMinutes(5.0);
					Diag.Log("NetMonitor", "Warn", "Bỏ chặn tạm lỗi: " + Diag.Reason(ex), ex);
				}
			}
			if (list.Count > 0)
			{
				store.SaveBlocked();
			}
		}
		catch (Exception ex2)
		{
			_expireRetryAt = DateTime.Now.AddMinutes(5.0);
			Diag.Silent("NetMonitor.Expire", ex2);
		}
		return list;
	}

	private void OnTempBlock(TimeSpan d)
	{
		if (!EnsureAdmin())
		{
			return;
		}
		List<string> list = SelectedIps();
		if (list.Count != 0)
		{
			ConfirmAndBlock((from t in list.Select(NetMonitorLogic.ParseTarget)
				where t != null
				select t).ToList(), new List<string>(), d);
		}
	}

	private void UpdateSpeed()
	{
		try
		{
			long num = 0L;
			long num2 = 0L;
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				if (networkInterface.OperationalStatus == OperationalStatus.Up && networkInterface.NetworkInterfaceType != NetworkInterfaceType.Loopback)
				{
					IPInterfaceStatistics iPStatistics = networkInterface.GetIPStatistics();
					num += iPStatistics.BytesReceived;
					num2 += iPStatistics.BytesSent;
				}
			}
			(double, double)? tuple = _speed.Sample(num, num2, DateTime.Now);
			if (tuple.HasValue)
			{
				var (bps, bps2) = tuple.GetValueOrDefault();
				_stSpeed.Text = "↓ " + Rate(bps) + "   ↑ " + Rate(bps2);
				DrawSpark();
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NetMonitor.Speed", ex);
		}
	}

	private static string Rate(double bps)
	{
		if (!(bps < 0.0))
		{
			if (!(bps < 1024.0))
			{
				if (bps < 1048576.0)
				{
					return $"{bps / 1024.0:0.0} KB/s";
				}
				return $"{bps / 1024.0 / 1024.0:0.0} MB/s";
			}
			return $"{bps:0} B/s";
		}
		return "0 B/s";
	}

	private void UpdateQuickCounts()
	{
		Func<RowVm, bool> predicate = BaseFilter();
		List<RowVm> source = _rows.Where(predicate).ToList();
		foreach (ToggleButton quickBtn in _quickBtns)
		{
			SetChipCount(quickBtn, (Quick)quickBtn.Tag switch
			{
				Quick.Threat => Enumerable.Count(source, (RowVm v) => v.Risky), 
				Quick.Blocked => Enumerable.Count(source, (RowVm v) => v.Blocked), 
				Quick.New => Enumerable.Count(source, (RowVm v) => v.R.NewProgram), 
				Quick.Unsigned => Enumerable.Count(source, (RowVm v) => v.Unsigned), 
				Quick.Open => Enumerable.Count(source, (RowVm v) => v.R.Open), 
				_ => -1, 
			});
		}
	}

	private void QuickToggleBlock(RowVm vm)
	{
		_list.SelectedItems.Clear();
		_list.SelectedItem = vm;
		if (vm.IpBlocked)
		{
			OnUnblockSelected();
		}
		else if (AppBlocked(vm))
		{
			ToggleApp(vm);
		}
		else
		{
			OnBlockSelected();
		}
	}

	public NetScanDetector.Alert ScanFor(string ip)
	{
		return _scan.Find(ip);
	}

	public bool IsBadIp(string ip)
	{
		return _badIps.Contains(ip);
	}

	private void RefreshBadIps()
	{
		Task.Run(async () =>
		{
			NetBadIpList cached = NetBadIpFeed.LoadCached();
			return (await NetBadIpFeed.UpdateIfStaleAsync(NetMonitorService.DownloadTextAsync).ConfigureAwait(continueOnCapturedContext: false)) ? NetBadIpFeed.LoadCached() : cached;
		}).ContinueWith((Task<NetBadIpList> t) =>
		{
			bool flag = t.Status == TaskStatus.RanToCompletion && t.Result.RangeCount > 0;
			_badIpNext = NetBadIpFeed.NextCheck(DateTime.Now, flag || _badIps.RangeCount > 0);
			if (flag)
			{
				_badIps = t.Result;
				foreach (RowVm row in _rows)
				{
					row.Refresh();
				}
				UpdateStatus(DateTime.Now < _learnUntil);
			}
		}, TaskScheduler.FromCurrentSynchronizationContext());
	}

	internal (double down, double up) ProgRate(string program)
	{
		if (!_progRate.TryGetValue(program ?? "", out (double, double) value))
		{
			return (down: 0.0, up: 0.0);
		}
		return value;
	}

	public int FanOut(string program)
	{
		if (!_fanOut.TryGetValue(program ?? "", out var value))
		{
			return 0;
		}
		return value;
	}

	private void SetQuick(Quick q)
	{
		_quick = q;
		foreach (ToggleButton quickBtn in _quickBtns)
		{
			quickBtn.IsChecked = (Quick)quickBtn.Tag == q;
		}
		ApplyFilter();
	}

	public bool IsTrusted(string program)
	{
		if (!string.IsNullOrEmpty(program))
		{
			return _store.Trusted.Contains(program);
		}
		return false;
	}

	private void ToggleTrust(string program)
	{
		if (!string.IsNullOrEmpty(program))
		{
			if (_store.Trusted.Remove(program))
			{
				Flash(L("Đã bỏ tin cậy " + program + " — cảnh báo hiện lại.", program + " untrusted — warnings are shown again."));
			}
			else
			{
				_store.Trusted.Add(program);
				_book.Trust(program);
				_knownDirty = true;
				Flash(L("Đã tin cậy " + program + " — không cảnh báo nữa (chuột phải › Bỏ tin cậy để hoàn tác).", program + " trusted — no more warnings (right-click › Untrust to undo)."));
			}
			_store.SaveTrusted();
			RefreshAll();
		}
	}

	private void Flash(string msg)
	{
		_flash = msg;
		_flashUntil = DateTime.Now.AddSeconds(8.0);
		UpdateStatus(DateTime.Now < _learnUntil);
	}

	private void TogglePause()
	{
		_paused = !_paused;
		SetLabel(_btnPause, _paused ? L("Tiếp tục", "Resume") : L("Tạm dừng", "Pause"), _paused ? "\ue768" : "\ue769");
		Flash(_paused ? L("Đã tạm dừng cập nhật — bấm Tiếp tục để chạy lại", "Updates paused — press Resume to continue") : L("Đang cập nhật trực tiếp", "Live updates resumed"));
	}

	private void ToggleGroup()
	{
		ObservableCollection<GroupDescription> groupDescriptions = CollectionViewSource.GetDefaultView(_rows).GroupDescriptions;
		if (groupDescriptions.Count > 0)
		{
			groupDescriptions.Clear();
		}
		else
		{
			groupDescriptions.Add(new PropertyGroupDescription("Program"));
		}
		SetLabel(_btnGroup, (groupDescriptions.Count > 0) ? L("Bỏ gộp", "Ungroup") : L("Gộp theo chương trình", "Group by program"), (groupDescriptions.Count > 0) ? "\ue8fd" : "\ue8a9");
	}

	private void StartSig(string path)
	{
		if (string.IsNullOrEmpty(path) || NetMonitorService.TryGetSignature(path, out var _) || !_sigPending.Add(path))
		{
			return;
		}
		Task.Run(() => NetMonitorService.Signature(path)).ContinueWith((Task<NetMonitorService.SigInfo> _) =>
		{
			_sigPending.Remove(path);
			foreach (RowVm row in _rows)
			{
				if (string.Equals(row.R.ExePath, path, StringComparison.OrdinalIgnoreCase))
				{
					row.Refresh();
				}
			}
			if (string.Equals(_detailVm?.R.ExePath, path, StringComparison.OrdinalIgnoreCase))
			{
				ShowDetail();
			}
		}, TaskScheduler.FromCurrentSynchronizationContext());
	}

	private async void OnCloseConn(RowVm vm)
	{
		if (EnsureAdmin())
		{
			var (num, num2) = await Task.Run(() => NetMonitorService.CloseConnections(vm.Program, vm.Ip, vm.Port)).ConfigureAwait(continueOnCapturedContext: true);
			if (num == 0 && num2 == 0)
			{
				Flash(L("Kết nối này đã đóng rồi.", "This connection is already closed."));
				return;
			}
			if (num == 0)
			{
				Warn(L("Không ngắt được (Windows chỉ cho ngắt kết nối IPv4).", "Couldn't close it (Windows only allows closing IPv4 connections)."));
				return;
			}
			Flash(L($"Đã ngắt {num} kết nối của {vm.Program} → {vm.Ip}. Chương trình có thể tự kết nối lại — muốn chặn hẳn hãy dùng Chặn.", $"Closed {num} connection(s) of {vm.Program} → {vm.Ip}. The program may reconnect — use Block to stop it for good."));
		}
	}

	private async void OnKill(RowVm vm)
	{
		List<int> pids = await Task.Run(() => NetMonitorService.PidsFor(vm.Program, vm.Ip, vm.Port)).ConfigureAwait(continueOnCapturedContext: true);
		if (pids.Count == 0)
		{
			Info(L("Không còn tiến trình nào giữ kết nối này.", "No process holds this connection any more."));
			return;
		}
		string exe = vm.R.ExePath;
		bool flag = string.IsNullOrEmpty(exe);
		if (!flag)
		{
			flag = await Task.Run(() => NetMonitorService.Signature(exe).WindowsFile).ConfigureAwait(continueOnCapturedContext: true);
		}
		bool flag2 = flag;
		string text = L($"Kết thúc tiến trình {vm.Program} (PID {string.Join(", ", pids)})?\nDữ liệu chưa lưu trong chương trình đó sẽ mất.", $"End process {vm.Program} (PID {string.Join(", ", pids)})?\nUnsaved data in that program will be lost.");
		if (flag2)
		{
			text += L("\n\n⚠ Đây là tiến trình HỆ THỐNG — kết thúc có thể làm Windows lỗi hoặc khởi động lại.", "\n\n⚠ This is a SYSTEM process — ending it may break or restart Windows.");
		}
		if (!Confirm(text))
		{
			return;
		}
		List<string> list = new List<string>();
		foreach (int item in pids)
		{
			try
			{
				using Process process = Process.GetProcessById(item);
				process.Kill();
			}
			catch (Exception ex)
			{
				list.Add($"PID {item}: {Diag.Reason(ex)}");
			}
		}
		if (list.Count > 0)
		{
			Warn(L("Không kết thúc được:\n", "Couldn't end:\n") + string.Join("\n", list));
		}
		else
		{
			Flash(L("Đã kết thúc " + vm.Program + ".", "Ended " + vm.Program + "."));
		}
	}

	private async void OnVirusTotal(RowVm vm)
	{
		string path = vm.R.ExePath;
		if (string.IsNullOrEmpty(path))
		{
			Warn(L("Không đọc được đường dẫn chương trình (tiến trình hệ thống).", "Can't read the program path (system process)."));
			return;
		}
		try
		{
			Flash(L("Đang tính mã SHA-256 của tệp…", "Computing the file's SHA-256…"));
			ShellLaunch.Open("https://www.virustotal.com/gui/file/" + await Task.Run(() => NetMonitorService.Sha256(path)).ConfigureAwait(continueOnCapturedContext: true));
		}
		catch (Exception ex)
		{
			Warn(Diag.Reason(ex));
		}
	}

	private void OnOpenFolder(RowVm vm)
	{
		if (string.IsNullOrEmpty(vm.R.ExePath))
		{
			Warn(L("Không đọc được đường dẫn chương trình (tiến trình hệ thống).", "Can't read the program path (system process)."));
		}
		else
		{
			ShellLaunch.SelectInExplorer(vm.R.ExePath);
		}
	}

	private void OnBlockSelected()
	{
		if (!EnsureAdmin())
		{
			return;
		}
		List<string> list = SelectedIps();
		if (list.Count == 0)
		{
			Info(L("Chọn 1 hoặc nhiều dòng trong bảng trước (giữ Ctrl / Shift để chọn nhiều).", "Select one or more rows first (hold Ctrl / Shift for several)."));
			return;
		}
		ConfirmAndBlock((from t in list.Select(NetMonitorLogic.ParseTarget)
			where t != null
			select t).ToList(), new List<string>());
	}

	private void OnUnblockSelected()
	{
		if (!EnsureAdmin())
		{
			return;
		}
		List<string> list = SelectedIps();
		if (list.Count == 0)
		{
			Info(L("Chọn 1 hoặc nhiều dòng trong bảng trước (giữ Ctrl / Shift để chọn nhiều).", "Select one or more rows first (hold Ctrl / Shift for several)."));
			return;
		}
		List<string> list2 = list.Where(_fwKeys.Contains).ToList();
		List<string> list3 = list.Where((string ip) => !_fwKeys.Contains(ip)).SelectMany((string ip) => _fwKeys.Where((string k) => IsRangeKey(k) && NetMonitorLogic.Covers(k, ip))).Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();
		if (list2.Count == 0 && list3.Count == 0)
		{
			Info(L("Các IP đã chọn không bị chặn.", "The selected IPs aren't blocked."));
			return;
		}
		List<string> list4 = new List<string>(list2);
		if (list3.Count > 0 && Confirm(L("Các IP đã chọn thuộc dải đang bị chặn:\n\n" + string.Join("\n", list3) + "\n\nBỏ chặn CẢ DẢI này?", "The selected IPs are in blocked ranges:\n\n" + string.Join("\n", list3) + "\n\nUnblock the WHOLE ranges?")))
		{
			list4.AddRange(list3);
		}
		UnblockKeys(list4);
	}

	private void OnManualBlock(string prefill)
	{
		if (!EnsureAdmin())
		{
			return;
		}
		string text = NetMonitorDialogs.Input(Host, L("Chặn IP / dải IP nhập tay", "Block IP / range manually"), L("Nhập IP hoặc DẢI IP cần chặn. Ví dụ:\n  1.2.3.4   |   192.138.*   |   192.138.0.0/16   |   10.0.0.1-10.0.0.50\nNhiều mục: mỗi mục một dòng, hoặc ngăn cách bằng dấu cách, phẩy, chấm phẩy. Dải IP chỉ hỗ trợ IPv4.", "Type the IPs or IP RANGES to block. Examples:\n  1.2.3.4   |   192.138.*   |   192.138.0.0/16   |   10.0.0.1-10.0.0.50\nSeveral items: one per line, or separated by spaces, commas, semicolons. Ranges are IPv4 only."), prefill, multiline: true, L("Chặn", "Block"));
		if (!string.IsNullOrWhiteSpace(text))
		{
			List<NetBlockTarget> targets = NetMonitorLogic.ParseTargets(text, out var bad, out var domains);
			List<string> list = new List<string>();
			if (bad.Count > 0)
			{
				list.Add(L("Không hợp lệ (bỏ qua): ", "Invalid (skipped): ") + string.Join(", ", bad));
			}
			if (domains.Count > 0)
			{
				list.Add(L("Tên trang web chỉ dùng để Bỏ chặn (IP của trang hay đổi): ", "Website names are for Unblock only (their IPs change): ") + string.Join(", ", domains));
			}
			ConfirmAndBlock(targets, list);
		}
	}

	private async Task OnUnblockWebAsync(string prefill)
	{
		if (!EnsureAdmin())
		{
			return;
		}
		string text = NetMonitorDialogs.Input(Host, L("Bỏ chặn trang web", "Unblock website"), L("Nhập tên trang web cần bỏ chặn (vd example.com hoặc https://example.com/).\nNhiều trang: mỗi trang một dòng, hoặc ngăn cách bằng dấu cách, phẩy, chấm phẩy.\nCA05 tìm IP của trang và bỏ chặn các IP / dải IP đang chặn nó.", "Type the website to unblock (e.g. example.com or https://example.com/).\nSeveral sites: one per line, or separated by spaces, commas, semicolons.\nCA05 finds the site's IPs and unblocks the IPs / ranges blocking it."), prefill, multiline: true, L("Tìm & bỏ chặn", "Find & unblock"));
		if (string.IsNullOrWhiteSpace(text))
		{
			return;
		}
		List<string> list = (from text5 in text.Split(new char[6] { ' ', '\t', '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(NetMonitorLogic.CleanDomain)
			where text5 != null
			select text5).Distinct().ToList();
		if (list.Count == 0)
		{
			Warn(L("Không có tên trang web hợp lệ.", "No valid website name."));
			return;
		}
		Dictionary<string, string> hits = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		List<string> seen = new List<string>();
		List<string> noRes = new List<string>();
		foreach (string d in list)
		{
			HashSet<string> ips = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			try
			{
				IPAddress[] array = await Dns.GetHostAddressesAsync(d).ConfigureAwait(continueOnCapturedContext: true);
				foreach (IPAddress iPAddress in array)
				{
					ips.Add(iPAddress.ToString());
				}
			}
			catch
			{
			}
			foreach (NetRecord record in _book.Records)
			{
				if (!string.IsNullOrEmpty(record.Domain) && (string.Equals(record.Domain, d, StringComparison.OrdinalIgnoreCase) || record.Domain.EndsWith("." + d, StringComparison.OrdinalIgnoreCase)))
				{
					ips.Add(record.Ip);
				}
			}
			if (ips.Count == 0)
			{
				noRes.Add(d);
				continue;
			}
			foreach (string item in ips)
			{
				seen.Add(d + " → " + item);
				foreach (string fwKey in _fwKeys)
				{
					if (NetMonitorLogic.Covers(fwKey, item))
					{
						hits[fwKey] = d + " (" + item + ")";
					}
				}
			}
		}
		if (hits.Count == 0)
		{
			string text2 = L("Không tìm thấy IP / dải IP nào đang chặn các trang này.", "No blocked IP / range matches these sites.");
			if (seen.Count > 0)
			{
				text2 = text2 + L("\n\nIP đã tìm được:\n", "\n\nIPs found:\n") + string.Join("\n", seen.Take(20));
			}
			if (noRes.Count > 0)
			{
				text2 = text2 + L("\n\nKhông phân giải được tên miền:\n", "\n\nCouldn't resolve:\n") + string.Join("\n", noRes);
			}
			Info(text2);
			return;
		}
		string text3 = string.Join("\n", hits.Select((KeyValuePair<string, string> h) => h.Key + "   (" + h.Value + ")"));
		string text4 = L("Sẽ bỏ chặn các mục sau:\n\n" + text3, "These will be unblocked:\n\n" + text3);
		if (hits.Keys.Any(IsRangeKey))
		{
			text4 += L("\n\nMục là DẢI IP sẽ bỏ chặn CẢ DẢI.", "\n\nRange items unblock the WHOLE range.");
		}
		if (noRes.Count > 0)
		{
			text4 = text4 + L("\n\nKhông phân giải được: ", "\n\nCouldn't resolve: ") + string.Join(", ", noRes);
		}
		if (Confirm(text4 + L("\n\nTiếp tục?", "\n\nContinue?")))
		{
			UnblockKeys(hits.Keys);
		}
	}

	private void OnBlockedList()
	{
		if (_fwKeys.Count == 0 && _blockedApps.Count == 0)
		{
			Info(L("Chưa chặn IP / dải IP / chương trình nào.", "No IP / range / program blocked yet."));
			return;
		}
		string kindApp = L("CHƯƠNG TRÌNH", "PROGRAM");
		List<NetMonitorDialogs.PickRow> list = _fwKeys.OrderBy((string k) => IsRangeKey(k) ? 1 : 0).ThenBy((string k) => k, StringComparer.OrdinalIgnoreCase).Select((string k) =>
		{
			_store.Blocked.TryGetValue(k, out var value);
			string text = value?.Time ?? "";
			TimeSpan? timeSpan = TempLeft(k);
			if (timeSpan.HasValue)
			{
				TimeSpan valueOrDefault = timeSpan.GetValueOrDefault();
				text += L("  (chặn tạm, còn " + NetMonitorLogic.FormatDuration(valueOrDefault, en: false) + ")", "  (temp, " + NetMonitorLogic.FormatDuration(valueOrDefault, en: true) + " left)");
			}
			string value2;
			return new NetMonitorDialogs.PickRow
			{
				Kind = (IsRangeKey(k) ? L($"DẢI ({NetMonitorLogic.AddressCount(NetMonitorLogic.ParseTarget(k)):N0} IP)", $"RANGE ({NetMonitorLogic.AddressCount(NetMonitorLogic.ParseTarget(k)):N0} IPs)") : "IP"),
				Key = k,
				Note = ((value != null && value.Note.Length > 0) ? value.Note : (NoteFor(k)?.Text ?? "")),
				Desc = NetMonitorLogic.DisplayDesc(_store.DescCache.TryGetValue(k, out value2) ? value2 : (_descMem.TryGetValue(k, out value2) ? value2 : ""), LanguageManager.IsEnglish),
				Time = text
			};
		})
			.Concat(from a in _blockedApps.OrderBy((string a) => a, StringComparer.OrdinalIgnoreCase)
				select new NetMonitorDialogs.PickRow
				{
					Kind = kindApp,
					Key = a,
					Desc = L("Chặn mọi kết nối của chương trình (vào + ra)", "All connections of the program blocked (in + out)")
				})
			.ToList();
		List<NetMonitorDialogs.PickRow> list2 = NetMonitorDialogs.Pick(Host, L($"Danh sách đã chặn ({list.Count})", $"Blocked list ({list.Count})"), L("Mọi IP, dải IP và chương trình CA05 đang chặn. Tích các mục muốn BỎ CHẶN (gõ ô tìm để lọc) rồi bấm Bỏ chặn.", "Every IP, range and program CA05 is blocking. Tick the items to UNBLOCK (type in the search box to filter), then press Unblock."), list, L("Bỏ chặn mục đã chọn", "Unblock selected"), new string[5]
		{
			L("Loại", "Type"),
			L("IP / dải / chương trình", "IP / range / program"),
			L("Ghi chú", "Note"),
			L("Mô tả", "Description"),
			L("Chặn lúc", "Blocked at")
		});
		if (list2 == null || list2.Count == 0 || !EnsureAdmin())
		{
			return;
		}
		List<string> apps = (from r in list2
			where r.Kind == kindApp
			select r.Key).ToList();
		if (apps.Count > 0)
		{
			try
			{
				FwUnblockApps((string n) => apps.Any((string a) => FirewallBlockerLogic.PathsEqual(n, a)));
				foreach (string item in apps)
				{
					_blockedApps.Remove(item);
				}
			}
			catch (Exception ex)
			{
				Warn(Diag.Reason(ex));
			}
		}
		UnblockKeys(from r in list2
			where r.Kind != kindApp
			select r.Key);
	}

	private void OnSync()
	{
		if (!EnsureAdmin())
		{
			return;
		}
		var (list, list2) = NetBlockSync.Diff(_store.Blocked.Keys, _fwKeys);
		if (list.Count == 0 && list2.Count == 0)
		{
			Info(L($"Firewall đã khớp với danh sách đã lưu ({_store.Blocked.Count} mục).", $"Firewall matches the saved list ({_store.Blocked.Count} items)."));
			return;
		}
		string text = L("Đồng bộ Firewall theo danh sách đã lưu:\n", "Sync the Firewall with the saved list:\n");
		if (list.Count > 0)
		{
			text = text + L($"\nSẼ CHẶN THÊM ({list.Count}):\n", $"\nWILL BLOCK ({list.Count}):\n") + Fmt(list) + "\n";
		}
		if (list2.Count > 0)
		{
			text = text + L($"\nSẼ BỎ CHẶN ({list2.Count}) — đang chặn nhưng không có trong danh sách:\n", $"\nWILL UNBLOCK ({list2.Count}) — blocked but not in the list:\n") + Fmt(list2) + "\n";
		}
		if (!Confirm(text + L("\nTiến hành đồng bộ?", "\nSync now?")))
		{
			return;
		}
		List<string> list3 = new List<string>();
		List<NetBlockTarget> list4 = Vet(from t in list.Select(NetMonitorLogic.ParseTarget)
			where t != null
			select t, list3);
		BlockKeys(list4, out var fail);
		foreach (string item in list2)
		{
			try
			{
				FwUnblockIp(item);
				_fwKeys.Remove(item);
			}
			catch (Exception ex)
			{
				fail.Add(item + ": " + Diag.Reason(ex));
			}
		}
		int value = list4.Count + list2.Count - fail.Count;
		string text2 = L($"Đã đồng bộ xong: {value} mục.", $"Sync done: {value} items.");
		fail.AddRange(list3);
		if (fail.Count > 0)
		{
			Warn(text2 + L("\n\nKhông xử lý được:\n", "\n\nCouldn't process:\n") + string.Join("\n", fail));
		}
		else
		{
			Info(text2);
		}
		RefreshAll();
		static string Fmt(List<string> l)
		{
			return string.Join("\n", from k in l.Take(15)
				select "  " + k) + ((l.Count > 15) ? L($"\n  ... và {l.Count - 15} mục nữa", $"\n  ... and {l.Count - 15} more") : "");
		}
	}

	private void ToggleApp(RowVm vm)
	{
		if (!EnsureAdmin())
		{
			return;
		}
		string path = vm.R.ExePath;
		if (string.IsNullOrEmpty(path))
		{
			Warn(L("Không đọc được đường dẫn chương trình (tiến trình quyền cao).", "Can't read the program path (elevated process)."));
			return;
		}
		try
		{
			string item = FirewallBlockerLogic.NormalizePath(path);
			if (_blockedApps.Contains(item))
			{
				FwUnblockApps((string n) => FirewallBlockerLogic.PathsEqual(n, path));
				_blockedApps.Remove(item);
			}
			else
			{
				string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
				if ((!string.IsNullOrEmpty(folderPath) && path.StartsWith(folderPath, StringComparison.OrdinalIgnoreCase) && !Confirm(L("Đây là tiến trình HỆ THỐNG (trong C:\\Windows). Chặn có thể gây lỗi Windows. Vẫn chặn?", "This is a SYSTEM process (in C:\\Windows). Blocking may break Windows. Block anyway?"))) || !Confirm(L("Chặn chương trình “" + vm.Program + "” truy cập mạng (cả ra và vào, mọi IP)?\n" + path, "Block program \"" + vm.Program + "\" from the network (in and out, all IPs)?\n" + path)))
				{
					return;
				}
				FwBlockApp(path);
				_blockedApps.Add(item);
			}
			RefreshAll();
		}
		catch (Exception ex)
		{
			Warn(Diag.Reason(ex));
		}
	}

	private ContextMenu BuildMenu(RowVm vm)
	{
		ContextMenu m = new ContextMenu();
		int count = _list.SelectedItems.Count;
		m.Items.Add(Item(L("Xem chi tiết", "View details"), "\ue946", () =>
		{
			OpenDetail(vm);
		}, bold: true));
		m.Items.Add(Item(L("Mở trang web (tự chọn http/https)", "Open website (auto http/https)"), "\ue774", () =>
		{
			OpenIp(vm, "auto");
		}));
		MenuItem menuItem = Item(L("Mở bằng", "Open with"), null, null);
		menuItem.Items.Add(Item("https://", null, () =>
		{
			OpenIp(vm, "https");
		}));
		menuItem.Items.Add(Item("http://", null, () =>
		{
			OpenIp(vm, "http");
		}));
		menuItem.Items.Add(Item(L("ipinfo.io (xem tổ chức sở hữu IP)", "ipinfo.io (see who owns the IP)"), null, () =>
		{
			OpenIp(vm, "info");
		}));
		menuItem.Items.Add(Item(L("Whois (thông tin đăng ký IP)", "Whois (IP registration)"), null, () =>
		{
			OpenIp(vm, "whois");
		}));
		m.Items.Add(menuItem);
		Sep();
		if (vm.IpBlocked)
		{
			m.Items.Add(Item((count > 1) ? L($"Bỏ chặn {count} IP đang chọn", $"Unblock {count} selected IPs") : L("Bỏ chặn IP " + vm.Ip, "Unblock IP " + vm.Ip), "\ue785", OnUnblockSelected));
		}
		else
		{
			m.Items.Add(Item((count > 1) ? L($"Chặn {count} IP đang chọn", $"Block {count} selected IPs") : L("Chặn IP " + vm.Ip, "Block IP " + vm.Ip), "\ue72e", OnBlockSelected));
		}
		string def = NetNotes.DefaultRange(vm.Ip);
		if (def != null)
		{
			m.Items.Add(Item(L("Chặn cả dải " + def + "…", "Block the whole range " + def + "…"), "\ue72e", () =>
			{
				OnManualBlock(def);
			}));
		}
		m.Items.Add(Item(AppBlocked(vm) ? L("Bỏ chặn chương trình " + vm.Program, "Unblock program " + vm.Program) : L("Chặn chương trình " + vm.Program + " (mọi IP)…", "Block program " + vm.Program + " (all IPs)…"), "\ue7ba", () =>
		{
			ToggleApp(vm);
		}));
		if (!string.IsNullOrEmpty(vm.Domain))
		{
			m.Items.Add(Item(L("Bỏ chặn trang " + vm.Domain + "…", "Unblock site " + vm.Domain + "…"), "\ue785", () =>
			{
				OnUnblockWebAsync(vm.Domain);
			}));
		}
		if (!vm.Blocked)
		{
			MenuItem menuItem2 = Item(L("Chặn tạm thời (tự bỏ chặn khi hết giờ)", "Block temporarily (auto-unblocks)"), "\ue916", null);
			(TimeSpan, string)[] array = new (TimeSpan, string)[4]
			{
				(TimeSpan.FromMinutes(15L), L("15 phút", "15 minutes")),
				(TimeSpan.FromHours(1), L("1 giờ", "1 hour")),
				(TimeSpan.FromHours(8), L("8 giờ", "8 hours")),
				(TimeSpan.FromDays(1), L("24 giờ", "24 hours"))
			};
			for (int num = 0; num < array.Length; num++)
			{
				var (d, text) = array[num];
				menuItem2.Items.Add(Item(text, null, () =>
				{
					OnTempBlock(d);
				}));
			}
			m.Items.Add(menuItem2);
		}
		Sep();
		if (vm.R.Open)
		{
			m.Items.Add(Item(L("Ngắt kết nối ngay", "Close connection now"), "\ue711", () =>
			{
				OnCloseConn(vm);
			}));
		}
		m.Items.Add(Item(L("Kết thúc tiến trình " + vm.Program + "…", "End process " + vm.Program + "…"), "\ue74d", () =>
		{
			OnKill(vm);
		}));
		MenuItem menuItem3 = Item(L("Chương trình", "Program"), "\ue7c3", null);
		menuItem3.Items.Add(Item(L("Mở thư mục chứa tệp", "Open file location"), "\ue838", () =>
		{
			OnOpenFolder(vm);
		}));
		menuItem3.Items.Add(Item(L("Kiểm tra trên VirusTotal (gửi mã băm, không gửi tệp)", "Check on VirusTotal (sends the hash, not the file)"), "\ue721", () =>
		{
			OnVirusTotal(vm);
		}));
		menuItem3.Items.Add(Item(L("Tìm tên chương trình trên Google", "Search the program on Google"), "\ue774", () =>
		{
			ShellLaunch.Open("https://www.google.com/search?q=" + Uri.EscapeDataString(System.IO.Path.GetFileName(string.IsNullOrEmpty(vm.R.ExePath) ? vm.Program : vm.R.ExePath)));
		}));
		m.Items.Add(menuItem3);
		Sep();
		m.Items.Add(Item(L("Ghi chú cho IP này…", "Note for this IP…"), "\ue70f", () =>
		{
			EditNote(vm);
		}));
		if (def != null)
		{
			m.Items.Add(Item(L("Ghi chú cho dải " + def + "…", "Note for range " + def + "…"), "\ue70f", () =>
			{
				EditRangeNote(vm);
			}));
		}
		Sep();
		m.Items.Add(Item(L("Chỉ xem chương trình " + vm.Program, "Show only " + vm.Program), "\ue71c", () =>
		{
			_filter.Text = vm.Program;
		}));
		if (!string.IsNullOrEmpty(vm.Domain))
		{
			m.Items.Add(Item(L("Chỉ xem tên miền " + vm.Domain, "Show only " + vm.Domain), "\ue71c", () =>
			{
				_filter.Text = vm.Domain;
			}));
		}
		if (!string.IsNullOrEmpty(_filter.Text))
		{
			m.Items.Add(Item(L("Bỏ lọc", "Clear filter"), "\ue894", () =>
			{
				_filter.Text = "";
			}));
		}
		Sep();
		MenuItem menuItem4 = Item(L("Copy", "Copy"), "\ue8c8", null);
		menuItem4.Items.Add(Item("IP", null, () =>
		{
			ExtBrowserOpen.Copy(vm.Ip);
		}));
		if (!string.IsNullOrEmpty(vm.Domain))
		{
			menuItem4.Items.Add(Item(L("Tên miền", "Domain"), null, () =>
			{
				ExtBrowserOpen.Copy(vm.Domain);
			}));
		}
		if (!string.IsNullOrEmpty(vm.R.ExePath))
		{
			menuItem4.Items.Add(Item(L("Đường dẫn chương trình", "Program path"), null, () =>
			{
				ExtBrowserOpen.Copy(vm.R.ExePath);
			}));
		}
		menuItem4.Items.Add(Item(L("Mô tả (tổ chức / vị trí)", "Description (owner / location)"), null, () =>
		{
			ExtBrowserOpen.Copy(vm.Desc ?? "");
		}));
		m.Items.Add(menuItem4);
		bool flag = IsTrusted(vm.Program);
		if (flag || vm.R.NewProgram || vm.Threat.Level >= ThreatLevel.Warn)
		{
			Sep();
			m.Items.Add(Item(flag ? L("Bỏ tin cậy " + vm.Program + " (hiện lại cảnh báo)", "Untrust " + vm.Program + " (show warnings again)") : L("Tin cậy " + vm.Program + " (bỏ nhãn lạ, không cảnh báo nữa)", "Trust " + vm.Program + " (remove new tag, no more warnings)"), "", () =>
			{
				ToggleTrust(vm.Program);
			}));
		}
		return m;
		static object Ico(string glyph)
		{
			return new TextBlock
			{
				Text = glyph,
				FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
				FontSize = 14.0,
				VerticalAlignment = VerticalAlignment.Center
			};
		}
		static MenuItem Item(string header, string glyph, Action a, bool bold = false)
		{
			MenuItem menuItem5 = new MenuItem
			{
				Header = header,
				Icon = ((glyph == null) ? null : Ico(glyph))
			};
			if (bold)
			{
				menuItem5.FontWeight = FontWeights.SemiBold;
			}
			if (a != null)
			{
				menuItem5.Click += (object _, RoutedEventArgs __) =>
				{
					a();
				};
			}
			return menuItem5;
		}
		void Sep()
		{
			m.Items.Add(new Separator());
		}
	}

	private async void OpenIp(RowVm vm, string mode)
	{
		string ip = vm.Ip;
		string text = (ip.Contains(':') ? ("[" + ip + "]") : ip);
		string host = (string.IsNullOrEmpty(vm.Domain) ? text : vm.Domain);
		int port = (vm.R.Inbound ? 443 : vm.Port);
		string text5;
		switch (mode)
		{
		case "https":
			text5 = "https://" + host;
			break;
		case "http":
			text5 = "http://" + host;
			break;
		case "info":
			text5 = "https://ipinfo.io/" + ip;
			break;
		case "whois":
			text5 = "https://who.is/whois-ip/ip-address/" + ip;
			break;
		default:
		{
			string text2;
			if (new int[7] { 80, 8080, 8000, 8008, 8888, 3000, 5000 }.Contains(port))
			{
				text2 = "http";
			}
			else
			{
				string text3;
				if (new int[3] { 443, 8443, 9443 }.Contains(port))
				{
					text3 = "https";
				}
				else
				{
					text3 = ((await Task.Run(() => NetMonitorService.TestTls(ip, port, 2000)).ConfigureAwait(continueOnCapturedContext: true)) ? "https" : "http");
				}
				text2 = text3;
			}
			string text4 = text2;
			text5 = text4 + "://" + host;
			if ((!(text4 == "http") || port != 80) && (!(text4 == "https") || port != 443))
			{
				text5 = text5 + ":" + port;
			}
			break;
		}
		}
		if (!ShellLaunch.Open(text5))
		{
			Warn(L("Không mở được: ", "Couldn't open: ") + text5);
		}
	}

	private bool EnsureAdmin()
	{
		if (_admin)
		{
			return true;
		}
		Warn(L("Cần quyền Admin. Mở CA05 bằng “Run as administrator” rồi thử lại.", "Administrator rights required. Reopen CA05 as administrator."));
		return false;
	}

	private bool Confirm(string msg)
	{
		if (_dryRun)
		{
			_dryLog.Add("? " + msg);
			return true;
		}
		return AppDialog.Show(Host, msg, "CA05", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;
	}

	private void Warn(string msg)
	{
		if (_dryRun)
		{
			_dryLog.Add("! " + msg);
		}
		else
		{
			AppDialog.Show(Host, msg, "CA05", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private void Info(string msg)
	{
		if (_dryRun)
		{
			_dryLog.Add("i " + msg);
		}
		else
		{
			AppDialog.Show(Host, msg, "CA05", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
	}

	private static void FwBlockIp(string key)
	{
		if (!_dryRun)
		{
			FirewallBlockerService.BlockRemoteIp(key);
		}
	}

	private static void FwUnblockIp(string key)
	{
		if (!_dryRun)
		{
			FirewallBlockerService.UnblockRemoteIp(key);
		}
	}

	private static void FwUnblockApps(Func<string, bool> match)
	{
		if (!_dryRun)
		{
			FirewallBlockerService.RemoveRules(from r in FirewallBlockerService.ReadOwnRules()
				where r.Action == 0 && match(r.ApplicationName)
				select r);
		}
	}

	private static void FwBlockApp(string path)
	{
		if (!_dryRun)
		{
			FirewallBlockerService.AddApplications(new string[1] { path }, 2, 0);
			FirewallBlockerService.AddApplications(new string[1] { path }, 1, 0);
		}
	}

	private static TextBlock Txt(string s, double size, string brushKey, FontWeight? weight = null)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = s,
			FontSize = size,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 1.0, 0.0, 1.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
		if (weight.HasValue)
		{
			textBlock.FontWeight = weight.Value;
		}
		return textBlock;
	}

	private static Border StatCard(string label, string accentKey, string glyph, out TextBlock value)
	{
		Border border = new Border();
		border.BorderThickness = new Thickness(1.0);
		border.CornerRadius = new CornerRadius(8.0);
		border.Padding = new Thickness(14.0, 10.0, 14.0, 10.0);
		border.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		DockPanel dockPanel = new DockPanel();
		Border border2 = new Border
		{
			Width = 4.0,
			CornerRadius = new CornerRadius(2.0),
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
		};
		border2.SetResourceReference(Border.BackgroundProperty, accentKey);
		dockPanel.Children.Add(border2);
		StackPanel stackPanel = new StackPanel();
		value = Txt("0", 20.0, "TextBrush", FontWeights.SemiBold);
		value.TextWrapping = TextWrapping.NoWrap;
		stackPanel.Children.Add(new Viewbox
		{
			Child = value,
			StretchDirection = StretchDirection.DownOnly,
			HorizontalAlignment = HorizontalAlignment.Left,
			Height = 30.0
		});
		DockPanel dockPanel2 = new DockPanel();
		TextBlock textBlock = Glyph(glyph, 12.5, accentKey);
		textBlock.Margin = new Thickness(0.0, 1.0, 6.0, 0.0);
		textBlock.VerticalAlignment = VerticalAlignment.Top;
		dockPanel2.Children.Add(textBlock);
		dockPanel2.Children.Add(Txt(label, 12.0, "TextMutedBrush"));
		stackPanel.Children.Add(dockPanel2);
		dockPanel.Children.Add(stackPanel);
		border.Child = dockPanel;
		return border;
	}

	private static TextBlock Glyph(string glyph, double size, string brushKey)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = glyph,
			FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = size,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (brushKey != null)
		{
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
		}
		return textBlock;
	}

	private static StackPanel IconLabel(string glyph, string text, string brushKey)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		TextBlock textBlock = Glyph(glyph, 14.0, brushKey);
		textBlock.Margin = new Thickness(0.0, 0.0, 7.0, 0.0);
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(new TextBlock
		{
			Text = text,
			VerticalAlignment = VerticalAlignment.Center
		});
		return stackPanel;
	}

	private static void SetLabel(ContentControl b, string text, string glyph = null)
	{
		if (b.Content is StackPanel stackPanel && stackPanel.Children.Count > 1 && stackPanel.Children[1] is TextBlock textBlock)
		{
			textBlock.Text = text;
			if (glyph != null && stackPanel.Children[0] is TextBlock textBlock2)
			{
				textBlock2.Text = glyph;
			}
		}
		else
		{
			b.Content = text;
		}
	}

	internal static string LabelOf(ContentControl b)
	{
		if (!(b.Content is StackPanel stackPanel) || stackPanel.Children.Count < 2 || !(stackPanel.Children[1] is TextBlock textBlock))
		{
			return b.Content?.ToString() ?? "";
		}
		if (stackPanel.Children.Count > 2)
		{
			UIElement uIElement = stackPanel.Children[2];
			if (uIElement is Border border && uIElement.Visibility == Visibility.Visible && border.Child is TextBlock textBlock2)
			{
				return textBlock.Text + " (" + textBlock2.Text + ")";
			}
		}
		return textBlock.Text;
	}

	private static StackPanel ChipContent(string glyph, string text, string brushKey)
	{
		StackPanel stackPanel = IconLabel(glyph, text, brushKey);
		Border border = new Border
		{
			CornerRadius = new CornerRadius(9.0),
			Padding = new Thickness(7.0, 0.0, 7.0, 1.0),
			Margin = new Thickness(7.0, 0.0, 0.0, 0.0),
			MinWidth = 22.0,
			Visibility = Visibility.Collapsed,
			VerticalAlignment = VerticalAlignment.Center
		};
		border.SetResourceReference(Border.BackgroundProperty, "LineBrush");
		TextBlock textBlock = new TextBlock
		{
			FontSize = 11.5,
			FontWeight = FontWeights.SemiBold,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
		border.Child = textBlock;
		stackPanel.Children.Add(border);
		return stackPanel;
	}

	private static void SetChipCount(ContentControl b, int n)
	{
		if (b.Content is StackPanel stackPanel && stackPanel.Children.Count > 2 && stackPanel.Children[2] is Border { Child: TextBlock child } border)
		{
			border.Visibility = ((n < 0) ? Visibility.Collapsed : Visibility.Visible);
			child.Text = n.ToString("N0");
		}
	}

	private static Border BarSep()
	{
		Border border = new Border();
		border.Width = 1.0;
		border.Height = 20.0;
		border.Margin = new Thickness(4.0, 6.0, 10.0, 0.0);
		border.VerticalAlignment = VerticalAlignment.Top;
		border.SetResourceReference(Border.BackgroundProperty, "LineBrush");
		return border;
	}

	private CheckBox Chk(string text, bool on)
	{
		return new CheckBox
		{
			Content = text,
			IsChecked = on,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 14.0, 6.0)
		};
	}

	private static void Paint(Button b, Tone tone)
	{
		Color color;
		switch (tone)
		{
		case Tone.None:
			return;
		default:
			color = Color.FromRgb(59, 130, 246);
			break;
		case Tone.Green:
			color = Color.FromRgb(16, 185, 129);
			break;
		case Tone.Red:
			color = Color.FromRgb(239, 68, 68);
			break;
		}
		Color color2 = color;
		b.Background = new SolidColorBrush(Color.FromArgb(48, color2.R, color2.G, color2.B));
		b.BorderBrush = new SolidColorBrush(color2);
	}

	private Button ToolBtn(string glyph, string text, string iconBrush, Action onClick, string tip)
	{
		Button button = new Button();
		button.Content = IconLabel(glyph, text, iconBrush);
		button.Height = 32.0;
		button.Padding = new Thickness(10.0, 0.0, 12.0, 0.0);
		button.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		button.BorderThickness = new Thickness(1.0);
		button.ToolTip = tip;
		button.Click += (object _, RoutedEventArgs __) =>
		{
			onClick();
		};
		return button;
	}

	private Button SmallBtn(string text, Action onClick, Tone tone = Tone.None)
	{
		Button button = new Button
		{
			Content = text,
			Height = 28.0,
			Padding = new Thickness(10.0, 0.0, 10.0, 0.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 6.0),
			BorderThickness = new Thickness(1.0)
		};
		Paint(button, tone);
		button.Click += (object _, RoutedEventArgs __) =>
		{
			onClick();
		};
		return button;
	}

	private static ImageSource IconFor(string exe)
	{
		if (string.IsNullOrEmpty(exe))
		{
			return null;
		}
		if (_icons.TryGetValue(exe, out var value))
		{
			return value;
		}
		try
		{
			value = AppIconResolver.FromIconPath(exe);
		}
		catch
		{
			value = null;
		}
		_icons[exe] = value;
		return value;
	}

	private static FileFacts FactsOf(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return null;
		}
		if (_fileFacts.TryGetValue(path, out var value))
		{
			return value;
		}
		value = new FileFacts();
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			if (fileInfo.Exists)
			{
				value.Size = Bytes(fileInfo.Length);
				value.Modified = fileInfo.LastWriteTime.ToString("yyyy-MM-dd HH:mm");
				FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(path);
				value.Desc = (versionInfo.FileDescription ?? "").Trim();
				value.Product = (versionInfo.ProductName ?? "").Trim();
				value.Company = (versionInfo.CompanyName ?? "").Trim();
				value.Version = (versionInfo.FileVersion ?? versionInfo.ProductVersion ?? "").Trim();
			}
		}
		catch (Exception)
		{
		}
		_fileFacts[path] = value;
		return value;
	}

	private void ShowDetail()
	{
		if (_detailWin != null && _detailVm != null)
		{
			double offset = (_detailWin.Content as ScrollViewer)?.VerticalOffset ?? 0.0;
			_detail.Children.Clear();
			_detail.Children.Add(BuildInfo(_detailVm, full: true));
			(_detailWin.Content as ScrollViewer)?.ScrollToVerticalOffset(offset);
		}
	}

	private FrameworkElement RowTip(RowVm vm)
	{
		return new Border
		{
			MaxWidth = 620.0,
			Padding = new Thickness(4.0, 4.0, 4.0, 2.0),
			Child = BuildInfo(vm, full: false)
		};
	}

	private FrameworkElement BuildInfo(RowVm vm, bool full)
	{
		StackPanel stackPanel = new StackPanel();
		NetMonitorLogic.DescParts descParts = NetMonitorLogic.ParseDesc(vm.Desc);
		FileFacts fileFacts = FactsOf(vm.R.ExePath);
		double num = (full ? 14 : 13);
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, full ? 12 : 8)
		};
		FrameworkElement frameworkElement = ((vm.Icon != null) ? ((FrameworkElement)new Image
		{
			Source = vm.Icon,
			Width = (full ? 44 : 34),
			Height = (full ? 44 : 34)
		}) : ((FrameworkElement)Glyph("\uecaa", full ? 34 : 26, "TextMutedBrush")));
		frameworkElement.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
		frameworkElement.VerticalAlignment = VerticalAlignment.Top;
		dockPanel.Children.Add(frameworkElement);
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(Txt(vm.Program, full ? 21 : 17, "TextBrush", FontWeights.SemiBold));
		string text = string.Join(" · ", new string[2]
		{
			fileFacts?.Desc,
			(vm.Publisher.Length > 0) ? vm.Publisher : fileFacts?.Company
		}.Where((string s) => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase));
		if (text.Length > 0)
		{
			stackPanel2.Children.Add(Txt(text, num - 0.5, "TextMutedBrush"));
		}
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 5.0, 0.0, 0.0)
		};
		wrapPanel.Children.Add(Pill(vm.StatusText, vm.PillBg, vm.PillFg));
		wrapPanel.Children.Add(PillKey(vm.R.Inbound ? L("↓ Vào máy", "↓ Inbound") : L("↑ Đi ra", "↑ Outbound"), "NaBgBrush", "TextBrush"));
		if (vm.R.Open && vm.StatusText != L("● Đang kết nối", "● Open"))
		{
			wrapPanel.Children.Add(PillKey(L("● Đang kết nối", "● Open"), "OkBgBrush", "OkBrush"));
		}
		if (vm.Trusted)
		{
			wrapPanel.Children.Add(PillKey(L("✔ Tin cậy", "✔ Trusted"), "OkBgBrush", "OkBrush"));
		}
		if (vm.Unsigned)
		{
			wrapPanel.Children.Add(PillKey(L("⚠ Chưa ký số", "⚠ Unsigned"), "WarnBgBrush", "WarnBrush"));
		}
		stackPanel2.Children.Add(wrapPanel);
		dockPanel.Children.Add(stackPanel2);
		stackPanel.Children.Add(dockPanel);
		if (vm.Threat.Reasons.Count > 0)
		{
			ThreatLevel level = vm.Threat.Level;
			string text2 = level switch
			{
				ThreatLevel.Warn => "WarnBrush", 
				ThreatLevel.Danger => "ErrBrush", 
				_ => "LinkBrush", 
			};
			Border border = new Border
			{
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
				BorderThickness = new Thickness(1.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
			};
			border.SetResourceReference(Border.BackgroundProperty, level switch
			{
				ThreatLevel.Warn => (object)"WarnBgBrush", 
				ThreatLevel.Danger => "ErrBgBrush", 
				_ => "NaBgBrush", 
			});
			border.SetResourceReference(Border.BorderBrushProperty, (level >= ThreatLevel.Warn) ? text2 : "LineBrush");
			DockPanel dockPanel2 = new DockPanel();
			TextBlock textBlock = Glyph((level >= ThreatLevel.Warn) ? "\ue7ba" : "\uea18", full ? 22 : 18, text2);
			textBlock.VerticalAlignment = VerticalAlignment.Top;
			textBlock.Margin = new Thickness(0.0, 2.0, 12.0, 0.0);
			dockPanel2.Children.Add(textBlock);
			StackPanel stackPanel3 = new StackPanel();
			string text3 = level switch
			{
				ThreatLevel.Warn => L("Cần chú ý", "Needs attention"), 
				ThreatLevel.Danger => L("Nguy hiểm", "Danger"), 
				_ => L("Thông tin", "Info"), 
			};
			stackPanel3.Children.Add(Txt(L("Đánh giá an ninh: " + text3, "Security check: " + text3), num + 0.5, text2, FontWeights.SemiBold));
			foreach (string reason in vm.Threat.Reasons)
			{
				TextBlock textBlock2 = Txt("• " + reason, num, "TextBrush", full ? ((FontWeight?)null) : new FontWeight?(FontWeights.SemiBold));
				textBlock2.Margin = new Thickness(0.0, 3.0, 0.0, 0.0);
				stackPanel3.Children.Add(textBlock2);
			}
			dockPanel2.Children.Add(stackPanel3);
			border.Child = dockPanel2;
			stackPanel.Children.Add(border);
		}
		if (!full)
		{
			return TipSummary(stackPanel, vm, descParts, num);
		}
		string item = (vm.Ip.Contains(':') ? "IPv6" : "IPv4") + " · " + (NetMonitorLogic.IsLanIp(vm.Ip) ? L("mạng nội bộ (LAN)", "local network (LAN)") : "Internet");
		string item2 = (vm.R.Inbound ? L($"Vào máy — máy khác kết nối tới cổng {vm.R.Port} của máy này", $"Inbound — another device connects to port {vm.R.Port} on this PC") : L("Đi ra — máy này kết nối tới máy chủ", "Outbound — this PC connects to the server"));
		Group(stackPanel, full, "\ue774", "LinkBrush", L("Đích kết nối", "Destination"), num, new (string, string)[7]
		{
			("IP", vm.Ip),
			(L("Loại địa chỉ", "Address type"), item),
			(L("Chiều", "Direction"), item2),
			(L("Tên miền", "Domain"), vm.Domain),
			(L("Cổng", "Port"), (vm.PortService.Length > 0) ? (vm.PortText + " · " + vm.PortService) : vm.PortText),
			(L("Số kết nối", "Connections"), vm.CountText),
			(L("Tốc độ", "Speed"), vm.SpeedText)
		});
		List<RowVm> list = _rows.Where((RowVm v) => string.Equals(v.Program, vm.Program, StringComparison.OrdinalIgnoreCase)).ToList();
		NetRateTracker.Totals t = TotalOf(vm.R.Key);
		NetRateTracker.Totals t2 = default;
		foreach (RowVm item4 in list)
		{
			NetRateTracker.Totals totals = TotalOf(item4.R.Key);
			t2.BytesIn += totals.BytesIn;
			t2.BytesOut += totals.BytesOut;
			t2.SegsIn += totals.SegsIn;
			t2.SegsOut += totals.SegsOut;
		}
		var (bps, bps2) = ProgRate(vm.Program);
		Group(stackPanel, full, "\uec4a", "LinkBrush", L($"Lưu lượng (từ lúc bật giám sát {_monStart:HH:mm})", $"Traffic (since monitoring started {_monStart:HH:mm})"), num, new (string, string)[3]
		{
			(L("Tốc độ chương trình", "Program speed"), L("↓ tải về " + Rate(bps) + "   ↑ gửi đi " + Rate(bps2), "↓ download " + Rate(bps) + "   ↑ upload " + Rate(bps2))),
			(L("Tổng cả chương trình", "Program total"), TrafficText(t2)),
			(L("Tổng kết nối này", "This connection"), TrafficText(t))
		});
		Group(stackPanel, full, "\ue716", "AccentBrush", L("Ai sở hữu IP này", "Who owns this IP"), num, new (string, string)[6]
		{
			(L("Tổ chức", "Organization"), (descParts.Org.Length > 0) ? descParts.Org : ((descParts.Location.Length == 0) ? vm.Desc : "")),
			(L("Vị trí", "Location"), descParts.Location),
			(L("Quốc gia", "Country"), (vm.Geo.Length > 0) ? (vm.Geo + (full ? ("\n" + GeoSource) : "")) : ""),
			("rDNS", descParts.Rdns),
			(L("Trang web", "Website"), (descParts.Web.Length > 0) ? (descParts.Web + (full ? L("\n(tiêu đề trang chủ khi mở thẳng IP này bằng trình duyệt)", "\n(home page title when this IP is opened directly in a browser)") : "")) : ""),
			(L("Nội dung", "Content"), descParts.Content)
		});
		string item3;
		if (vm.IpBlocked)
		{
			item3 = L("IP này đang bị chặn", "This IP is blocked");
		}
		else
		{
			item3 = (AppBlocked(vm) ? L("Chương trình này đang bị chặn ra mạng", "This program is blocked from the network") : L("Không chặn", "Not blocked"));
		}
		Group(stackPanel, full, "\uecaa", "OkBrush", L("Chương trình", "Program"), num, new (string, string)[10]
		{
			(L("Tên tệp", "File name"), string.IsNullOrEmpty(vm.R.ExePath) ? "" : System.IO.Path.GetFileName(vm.R.ExePath)),
			(L("Mô tả", "Description"), fileFacts?.Desc),
			(L("Sản phẩm", "Product"), fileFacts?.Product),
			(L("Hãng", "Company"), fileFacts?.Company),
			(L("Phiên bản", "Version"), fileFacts?.Version),
			(L("Kích thước", "Size"), fileFacts?.Size),
			(L("Ngày sửa tệp", "File modified"), fileFacts?.Modified),
			(L("Đường dẫn", "Path"), string.IsNullOrEmpty(vm.R.ExePath) ? L("(không đọc được — tiến trình hệ thống)", "(unreadable — system process)") : vm.R.ExePath),
			(L("Chữ ký số", "Signature"), vm.SigText),
			(L("Chặn", "Blocking"), item3)
		});
		Group(stackPanel, full, "\ue823", "WarnBrush", L("Thời gian", "Timing"), num, new (string, string)[3]
		{
			(L("Bắt đầu", "First seen"), vm.R.First.ToString("yyyy-MM-dd HH:mm:ss")),
			(L("Lần cuối", "Last seen"), vm.R.Last.ToString("yyyy-MM-dd HH:mm:ss")),
			(L("Kéo dài", "Duration"), NetMonitorLogic.FormatDuration(vm.R.Last - vm.R.First, En))
		});
		List<NetRecord> list2 = _book.Records.Where((NetRecord r) => string.Equals(r.Program, vm.Program, StringComparison.OrdinalIgnoreCase)).ToList();
		List<string> values = (from p in (from r in _book.Records
				where r.Ip == vm.Ip
				select r.Program).Distinct(StringComparer.OrdinalIgnoreCase)
			where !string.Equals(p, vm.Program, StringComparison.OrdinalIgnoreCase)
			select p).ToList();
		List<string> values2 = (from g in (from g in list2.Where((NetRecord r) => !string.IsNullOrEmpty(r.Domain)).GroupBy((NetRecord r) => r.Domain, StringComparer.OrdinalIgnoreCase)
				orderby g.Count() descending
				select g).Take(full ? 6 : 3)
			select g.Key).ToList();
		List<string> values3 = (from g in (from g in (from r in list2
					select NetGeoService.Current?.Lookup(r.Ip) ?? "" into c
					where c.Length > 0
					select c).GroupBy((string c) => c, StringComparer.OrdinalIgnoreCase)
				orderby g.Count() descending
				select g).Take(6)
			select $"{g.Key} ({g.Count()})").ToList();
		Group(stackPanel, full, "\ue81c", "TextMutedBrush", L($"Lịch sử {30} ngày của chương trình", $"Program history ({30} days)"), num, new (string, string)[5]
		{
			(L("Lần đầu thấy", "First seen"), (list2.Count > 0) ? list2.Min((NetRecord r) => r.First).ToString("yyyy-MM-dd HH:mm") : ""),
			(L("Số đích đã tới", "Destinations"), L($"{list2.Count} (IP + cổng) · {list2.Select((NetRecord r) => r.Ip).Distinct().Count()} IP khác nhau", $"{list2.Count} (IP + port) · {list2.Select((NetRecord r) => r.Ip).Distinct().Count()} distinct IPs")),
			(L("Nước hay tới", "Top countries"), string.Join(", ", values3)),
			(L("Tên miền hay tới", "Top domains"), string.Join(full ? "\n" : ", ", values2)),
			(L("IP này còn được", "Also used by"), string.Join(", ", values))
		});
		if (vm.NoteText.Length > 0)
		{
			Group(stackPanel, full, "\ue70b", "OkBrush", L("Ghi chú của tôi", "My note"), num, new (string, string)[1] { (L("Ghi chú", "Note"), vm.NoteText) });
		}
		if (!full)
		{
			TextBlock textBlock3 = Txt(L("Bấm đúp để mở chi tiết · chuột phải để chặn / ghi chú", "Double-click for details · right-click to block / add a note"), 12.0, "TextMutedBrush");
			textBlock3.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
			stackPanel.Children.Add(textBlock3);
			return stackPanel;
		}
		WrapPanel btns = new WrapPanel();
		Add("\ue774", L("Mở web", "Open site"), "LinkBrush", () =>
		{
			OpenIp(vm, "auto");
		});
		Add("\ue946", "ipinfo.io", "LinkBrush", () =>
		{
			OpenIp(vm, "info");
		});
		Add("\uea18", "VirusTotal", "AccentBrush", () =>
		{
			OnVirusTotal(vm);
		});
		Add("\ue8c8", L("Copy IP", "Copy IP"), "TextMutedBrush", () =>
		{
			ExtBrowserOpen.Copy(vm.Ip);
		});
		Add("\ue838", L("Mở thư mục", "Open folder"), "WarnBrush", () =>
		{
			OnOpenFolder(vm);
		});
		Add("\ue70f", L("Sửa ghi chú", "Edit note"), "OkBrush", () =>
		{
			EditNote(vm);
		});
		if (vm.IpBlocked)
		{
			Add("\ue73e", L("Bỏ chặn IP", "Unblock IP"), "OkBrush", () =>
			{
				_list.SelectedItems.Clear();
				_list.SelectedItem = vm;
				OnUnblockSelected();
			});
		}
		else
		{
			Add("\ue733", L("Chặn IP", "Block IP"), "ErrBrush", () =>
			{
				_list.SelectedItems.Clear();
				_list.SelectedItem = vm;
				OnBlockSelected();
			});
		}
		string def = NetNotes.DefaultRange(vm.Ip);
		if (def != null)
		{
			Add("\ue733", L("Chặn dải " + def, "Block " + def), "ErrBrush", () =>
			{
				OnManualBlock(def);
			});
		}
		bool flag = AppBlocked(vm);
		Add(flag ? "\ue73e" : "\ue733", flag ? L("Bỏ chặn chương trình", "Unblock program") : L("Chặn chương trình", "Block program"), flag ? "OkBrush" : "ErrBrush", () =>
		{
			ToggleApp(vm);
		});
		if (vm.R.Open)
		{
			Add("\ue8bb", L("Ngắt kết nối", "Close connection"), "ErrBrush", () =>
			{
				OnCloseConn(vm);
			});
		}
		Add("\ue7e8", L("Kết thúc tiến trình", "End process"), "ErrBrush", () =>
		{
			OnKill(vm);
		});
		stackPanel.Children.Add(Card("\ue721", "AccentBrush", L("Thao tác", "Actions"), num, btns));
		return stackPanel;
		void Add(string glyph, string text4, string brush, Action a)
		{
			Button button = ToolBtn(glyph, text4, brush, a, null);
			button.Margin = new Thickness(0.0, 0.0, 6.0, 6.0);
			btns.Children.Add(button);
		}
	}

	private FrameworkElement TipSummary(StackPanel root, RowVm vm, NetMonitorLogic.DescParts d, double fs)
	{
		string countryLine = vm.CountryLine;
		if (countryLine.Length > 0)
		{
			string text = countryLine;
			string brushKey;
			if (vm.Threat.Level == ThreatLevel.Danger)
			{
				brushKey = "ErrBrush";
			}
			else
			{
				brushKey = ((vm.Threat.Level == ThreatLevel.Warn) ? "WarnBrush" : "LinkBrush");
			}
			DockPanel dockPanel = new DockPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
			};
			ImageSource imageSource = FlagFor(vm.Cc);
			FrameworkElement frameworkElement = ((imageSource != null) ? ((FrameworkElement)new Image
			{
				Source = imageSource,
				Width = 24.0,
				Height = 17.0,
				Stretch = Stretch.Uniform
			}) : ((FrameworkElement)Glyph("\ue774", fs + 4.0, brushKey)));
			frameworkElement.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
			frameworkElement.VerticalAlignment = VerticalAlignment.Center;
			dockPanel.Children.Add(frameworkElement);
			dockPanel.Children.Add(Txt(vm.R.Inbound ? L("Đến từ: " + text, "From: " + text) : L("Trỏ về: " + text, "Goes to: " + text), fs + 2.0, brushKey, FontWeights.Bold));
			root.Children.Insert(1, dockPanel);
		}
		string title = L("Tóm tắt", "Summary");
		(string, string)[] array = new (string, string)[9]
		{
			("IP", (vm.Domain.Length > 0) ? (vm.Ip + "  (" + vm.Domain + ")") : vm.Ip),
			(L("Cổng", "Port"), (vm.PortService.Length > 0) ? (vm.PortText + " · " + vm.PortService) : vm.PortText),
			(L("Tổ chức", "Organization"), (d.Org.Length > 0) ? d.Org : ((d.Location.Length == 0) ? vm.Desc : "")),
			(L("Trang web", "Website"), d.Web),
			(L("Chữ ký số", "Signature"), vm.SigText),
			(L("Thời gian", "Time"), $"{vm.R.First:HH:mm:ss} → {vm.R.Last:HH:mm:ss}  ({NetMonitorLogic.FormatDuration(vm.R.Last - vm.R.First, En)})"),
			(L("Tốc độ", "Speed"), vm.SpeedText),
			default,
			default
		};
		string item = L("Cả chương trình", "Whole program");
		var (num, num2) = ProgRate(vm.Program);
		array[7] = (item, (num + num2 > 0.0) ? ("↓ " + Rate(num) + "   ↑ " + Rate(num2)) : "");
		array[8] = (L("Ghi chú", "Note"), vm.NoteText);
		Group(root, full: false, "\ue946", "LinkBrush", title, fs, array);
		TextBlock textBlock = Txt(L("Bấm đúp để xem đầy đủ · chuột phải để chặn / ghi chú", "Double-click for full details · right-click to block / add a note"), 12.0, "TextMutedBrush");
		textBlock.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		root.Children.Add(textBlock);
		return root;
	}

	private static string TrafficText(NetRateTracker.Totals t)
	{
		if (t.BytesIn + t.BytesOut > 0)
		{
			return L($"↓ tải về {Bytes(t.BytesIn)} ({t.SegsIn:N0} gói)   ↑ gửi đi {Bytes(t.BytesOut)} ({t.SegsOut:N0} gói)", $"↓ download {Bytes(t.BytesIn)} ({t.SegsIn:N0} packets)   ↑ upload {Bytes(t.BytesOut)} ({t.SegsOut:N0} packets)");
		}
		return L("chưa đo được (kết nối chưa truyền dữ liệu từ lúc bật giám sát)", "not measured yet (no data since monitoring started)");
	}

	private static ImageSource FlagFor(string cc)
	{
		if (string.IsNullOrEmpty(cc) || cc.Length != 2)
		{
			return null;
		}
		if (_flags.TryGetValue(cc, out var value))
		{
			return value;
		}
		try
		{
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.UriSource = new Uri("pack://application:,,,/CA05;component/Assets/Flags/" + cc.ToLowerInvariant() + ".png");
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.EndInit();
			bitmapImage.Freeze();
			value = bitmapImage;
		}
		catch (Exception)
		{
			value = null;
		}
		_flags[cc] = value;
		return value;
	}

	private Border Pill(string text, Brush bg, Brush fg)
	{
		return new Border
		{
			Background = bg,
			CornerRadius = new CornerRadius(11.0),
			Padding = new Thickness(10.0, 2.0, 10.0, 3.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 4.0),
			Child = new TextBlock
			{
				Text = text,
				Foreground = fg,
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold
			}
		};
	}

	private static Border PillKey(string text, string bgKey, string fgKey)
	{
		Border border = new Border();
		border.CornerRadius = new CornerRadius(11.0);
		border.Padding = new Thickness(10.0, 2.0, 10.0, 3.0);
		border.Margin = new Thickness(0.0, 0.0, 6.0, 4.0);
		border.SetResourceReference(Border.BackgroundProperty, bgKey);
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, fgKey);
		border.Child = textBlock;
		return border;
	}

	private static void Group(Panel root, bool full, string glyph, string brush, string title, double fs, IEnumerable<(string label, string value)> rows)
	{
		List<(string, string)> list = rows.Where(((string label, string value) r) => !string.IsNullOrWhiteSpace(r.value)).ToList();
		if (list.Count == 0)
		{
			return;
		}
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(full ? 150 : 120)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		int num = 0;
		foreach (var (s, text) in list)
		{
			grid.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
			TextBlock textBlock = Txt(s, fs - 1.0, "TextMutedBrush");
			textBlock.Margin = new Thickness(0.0, full ? 4 : 2, 10.0, full ? 4 : 2);
			FrameworkElement element;
			if (full)
			{
				TextBox textBox = new TextBox();
				textBox.Style = null;
				textBox.Text = text;
				textBox.IsReadOnly = true;
				textBox.BorderThickness = new Thickness(0.0);
				textBox.Background = Brushes.Transparent;
				textBox.TextWrapping = TextWrapping.Wrap;
				textBox.FontSize = fs;
				textBox.Padding = new Thickness(-2.0, 0.0, 0.0, 0.0);
				textBox.Margin = new Thickness(0.0, 3.0, 0.0, 3.0);
				textBox.SetResourceReference(Control.ForegroundProperty, "TextBrush");
				element = textBox;
			}
			else
			{
				TextBlock textBlock2 = Txt(text, fs, "TextBrush");
				textBlock2.Margin = new Thickness(0.0, 2.0, 0.0, 2.0);
				element = textBlock2;
			}
			Grid.SetRow(textBlock, num);
			Grid.SetRow(element, num);
			Grid.SetColumn(element, 1);
			grid.Children.Add(textBlock);
			grid.Children.Add(element);
			num++;
		}
		if (full)
		{
			root.Children.Add(Card(glyph, brush, title, fs, grid));
			return;
		}
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 6.0, 0.0, 2.0)
		};
		TextBlock textBlock3 = Glyph(glyph, fs, brush);
		textBlock3.Margin = new Thickness(0.0, 0.0, 7.0, 0.0);
		stackPanel.Children.Add(textBlock3);
		stackPanel.Children.Add(Txt(title, fs, "TextBrush", FontWeights.SemiBold));
		root.Children.Add(stackPanel);
		root.Children.Add(grid);
	}

	private static Border Card(string glyph, string brush, string title, double fs, UIElement body)
	{
		Border border = new Border();
		border.CornerRadius = new CornerRadius(10.0);
		border.BorderThickness = new Thickness(1.0);
		border.Padding = new Thickness(16.0, 12.0, 16.0, 12.0);
		border.Margin = new Thickness(0.0, 0.0, 0.0, 10.0);
		border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
		border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
		StackPanel stackPanel = new StackPanel();
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		TextBlock textBlock = Glyph(glyph, fs + 3.0, brush);
		textBlock.Margin = new Thickness(0.0, 0.0, 9.0, 0.0);
		stackPanel2.Children.Add(textBlock);
		stackPanel2.Children.Add(Txt(title, fs + 1.5, "TextBrush", FontWeights.SemiBold));
		stackPanel.Children.Add(stackPanel2);
		stackPanel.Children.Add(body);
		border.Child = stackPanel;
		return border;
	}

	private async Task LoadGeoAsync()
	{
		bool had = NetGeoService.Current != null;
		await NetGeoService.EnsureAsync().ConfigureAwait(continueOnCapturedContext: true);
		if (!had && NetGeoService.Current != null)
		{
			RefreshAll();
		}
	}

	private static string CountryName(string cc)
	{
		string key = (En ? "en:" : "vi:") + cc;
		if (_countryNames.TryGetValue(key, out var value))
		{
			return value;
		}
		value = cc;
		try
		{
			if (En)
			{
				value = new RegionInfo(cc).EnglishName;
			}
			else if (!ViCountries.TryGetValue(cc, out value))
			{
				value = cc;
			}
		}
		catch (Exception)
		{
			value = cc;
		}
		_countryNames[key] = value;
		return value;
	}

	internal string GeoText(string ip)
	{
		string text = NetGeoService.Current?.Lookup(ip) ?? "";
		if (text.Length == 0)
		{
			return "";
		}
		string text2 = CountryName(text);
		if (!string.Equals(text2, text, StringComparison.OrdinalIgnoreCase))
		{
			return text + " · " + text2;
		}
		return text;
	}

	private void UpdateRates(List<NetConnection> snap, DateTime now)
	{
		_rates.Update(snap.Select((NetConnection c) => new NetRateTracker.Sample(c.Pid + "|" + c.LocalIp + "|" + c.LocalPort + "|" + c.RemoteIp + "|" + c.RemotePort, (c.Program ?? "").ToLowerInvariant() + "|" + c.RemoteIp + "|" + (c.Inbound ? c.LocalPort : c.RemotePort), c.BytesIn, c.BytesOut, c.SegsIn, c.SegsOut)), now);
	}

	internal (double down, double up) RateOf(string key)
	{
		return _rates.Rate(key);
	}

	internal long UsedOf(string key)
	{
		return _rates.Used(key);
	}

	internal NetRateTracker.Totals TotalOf(string key)
	{
		return _rates.Total(key);
	}

	internal static string Bytes(long b)
	{
		if (b >= 1024)
		{
			if (b >= 1048576)
			{
				if (b < 1073741824)
				{
					return $"{(double)b / 1024.0 / 1024.0:0.0} MB";
				}
				return $"{(double)b / 1024.0 / 1024.0 / 1024.0:0.00} GB";
			}
			return $"{(double)b / 1024.0:0.0} KB";
		}
		return $"{b} B";
	}

	private Border WithSpark(Border card)
	{
		_spark = new Canvas
		{
			Height = 24.0,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
			ClipToBounds = true,
			ToolTip = L("60 giây gần nhất · xanh dương = tải về, xanh lá = gửi đi", "Last 60 seconds · blue = download, green = upload")
		};
		_sparkDown = new Polyline
		{
			StrokeThickness = 1.5
		};
		_sparkDown.SetResourceReference(Shape.StrokeProperty, "LinkBrush");
		_sparkUp = new Polyline
		{
			StrokeThickness = 1.2
		};
		_sparkUp.SetResourceReference(Shape.StrokeProperty, "OkBrush");
		_spark.Children.Add(_sparkDown);
		_spark.Children.Add(_sparkUp);
		_spark.SizeChanged += (object _, SizeChangedEventArgs __) =>
		{
			DrawSpark();
		};
		if (card.Child is DockPanel dockPanel)
		{
			dockPanel.Children.OfType<StackPanel>().FirstOrDefault()?.Children.Add(_spark);
		}
		return card;
	}

	private void DrawSpark()
	{
		if (_spark != null)
		{
			var (source, source2) = NetGeoLogic.Spark(_speed.History, _spark.ActualWidth, _spark.Height);
			_sparkDown.Points = new PointCollection(source.Select(((double x, double y) p) => new Point(p.x, p.y)));
			_sparkUp.Points = new PointCollection(source2.Select(((double x, double y) p) => new Point(p.x, p.y)));
		}
	}
}
