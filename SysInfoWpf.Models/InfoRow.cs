using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using SysInfoWpf.Controls;
using SysInfoWpf.Services;

namespace SysInfoWpf.Models;

public sealed class InfoRow : INotifyPropertyChanged, IGuessSource
{
	private sealed class RelayCmd : ICommand
	{
		private readonly Action _run;

		private readonly Func<bool> _can;

		public event EventHandler CanExecuteChanged
		{
			add
			{
			}
			remove
			{
			}
		}

		public RelayCmd(Action run, Func<bool> can)
		{
			_run = run;
			_can = can;
		}

		public bool CanExecute(object p)
		{
			if (_can != null)
			{
				return _can();
			}
			return true;
		}

		public void Execute(object p)
		{
			_run();
		}
	}

	private static readonly ConcurrentDictionary<string, PropertyChangedEventArgs> ArgsCache = new ConcurrentDictionary<string, PropertyChangedEventArgs>();

	private string _field;

	private string _value;

	private string? _navigateUrl;

	private bool? _isHyperlink;

	public const string GoogleDefaultText = "Tra cứu trên Google để đối chiếu thông số chuẩn";

	public const string GoogleButtonTip = "Bấm vào đây để mở Google tìm kiếm và đối chiếu thông số kỹ thuật chuẩn xác từ các nguồn uy tín trên web";

	private string _googleUrl;

	private string _googleText;

	private ICommand _openCmd;

	private string _state;

	private string _tip;

	private string _helpKey;

	private bool _helpKeyDone;

	private bool? _mono;

	private string _temp;

	private bool _tempDone;

	private string _unit;

	private bool _unitDone;

	private string _auto;

	private static readonly string[] NaExact = new string[8] { "-", "n/a", "unknown", "unsupported", "not detected", "not exposed", "không xác định", "không rõ" };

	private static readonly string[] NaPrefix = new string[6] { "n/a", "unsupported", "not exposed", "chưa hỗ trợ", "không đọc được", "không hỗ trợ" };

	public string Page { get; set; }

	public string Section { get; set; }

	public string Icon { get; set; }

	public string DisplaySection
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return Section;
			}
			return LanguageManager.Translate(Section, toEnglish: true);
		}
	}

	public string DisplayField
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return _field;
			}
			return LanguageManager.Translate(_field, toEnglish: true);
		}
	}

	public string Field
	{
		get
		{
			return _field;
		}
		set
		{
			if (!string.Equals(_field, value, StringComparison.Ordinal))
			{
				_field = value;
				_tempDone = false;
				_temp = null;
				_helpKeyDone = false;
				Raise("Field");
				Raise("DisplayField");
				Raise("TempLevel");
				Raise("HelpKey");
				Raise("HasHelp");
				Raise("Help");
			}
		}
	}

	public Func<string> LiveField { get; set; }

	public string Value
	{
		get
		{
			return _value;
		}
		set
		{
			if (!string.Equals(_value, value, StringComparison.Ordinal))
			{
				_value = value;
				_mono = null;
				_tempDone = false;
				_temp = null;
				_auto = null;
				_unitDone = false;
				_unit = null;
				Raise("Value");
				Raise("DisplayValue");
				Raise("HasValueText");
				Raise("UseMono");
				Raise("TempLevel");
				Raise("EffectiveState");
				Raise("StateText");
				Raise("UnitText");
				Raise("IsGuess");
				Raise("IsEstimate");
				Raise("HasHelp");
				Raise("ShowGuessTag");
				Raise("ShowProvenanceTag");
				Raise("ProvenanceKind");
			}
		}
	}

	public bool IsGuess
	{
		get
		{
			if (!IsWebGuess)
			{
				return string.Equals(EffectiveState, "Est", StringComparison.Ordinal);
			}
			return true;
		}
	}

	public string DisplayValue
	{
		get
		{
			string text = GuessNotice.DisplayValue(_value);
			if (!LanguageManager.IsEnglish)
			{
				return text;
			}
			return LanguageManager.Translate(text, toEnglish: true);
		}
	}

	public string GoogleShortText => "Google";

	public bool IsWebGuess => GuessNotice.IsWebGuessText(_value);

	public bool IsEstimate
	{
		get
		{
			if (!string.Equals(EffectiveState, "NA", StringComparison.Ordinal))
			{
				if (!IsGuess)
				{
					return MeasuredText.IsEstimateMarker(_value);
				}
				return true;
			}
			return false;
		}
	}

	public string EstimateTagText
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return "~ ước tính";
			}
			return "~ estimate";
		}
	}

	public bool IsEstimateOnly
	{
		get
		{
			if (!IsWebGuess)
			{
				return string.Equals(EffectiveState, "Est", StringComparison.Ordinal);
			}
			return false;
		}
	}

	public GuessContext? GuessCtx { get; set; }

	public string GuessTitleOverride { get; set; }

	public string GuessNoteOverride { get; set; }

	private GuessContext EffectiveGuessCtx => GuessCtx ?? GuessNotice.Infer(Page);

	public string GuessTitleText
	{
		get
		{
			if (string.IsNullOrEmpty(GuessTitleOverride))
			{
				return GuessNotice.Title(EffectiveGuessCtx);
			}
			return GuessTitleOverride;
		}
	}

	public string GuessNoteText
	{
		get
		{
			if (string.IsNullOrEmpty(GuessNoteOverride))
			{
				return GuessNotice.Note(EffectiveGuessCtx);
			}
			return GuessNoteOverride;
		}
	}

	public Func<string> Live { get; set; }

	public bool LiveLight { get; set; }

	public string? NavigateUrl
	{
		get
		{
			return _navigateUrl;
		}
		set
		{
			_navigateUrl = (string.IsNullOrWhiteSpace(value) ? null : value.Trim());
		}
	}

	public bool IsHyperlink
	{
		get
		{
			bool? isHyperlink = _isHyperlink;
			if (!isHyperlink.HasValue)
			{
				if (ClickAction == null)
				{
					return IsSafeWebUrl(_navigateUrl);
				}
				return true;
			}
			return isHyperlink == true;
		}
		set
		{
			_isHyperlink = value;
		}
	}

	public string GoogleUrl
	{
		get
		{
			return _googleUrl;
		}
		set
		{
			_googleUrl = (string.IsNullOrWhiteSpace(value) ? null : value.Trim());
			Raise("GoogleUrl");
			Raise("HasGoogleLookup");
			Raise("GoogleQuery");
			Raise("GoogleTip");
		}
	}

	public string GoogleQuery => QueryOf(_googleUrl);

	public string GoogleTip
	{
		get
		{
			string text = (LanguageManager.IsEnglish ? LanguageManager.Translate(GoogleButtonText, toEnglish: true) : GoogleButtonText);
			string googleQuery = GoogleQuery;
			if (googleQuery.Length != 0)
			{
				return text + (LanguageManager.IsEnglish ? "\nSearch query: " : "\nTừ khóa: ") + googleQuery;
			}
			return text;
		}
	}

	public string GoogleButtonText
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(_googleText))
			{
				return _googleText;
			}
			return "Tra cứu trên Google để đối chiếu thông số chuẩn";
		}
		set
		{
			_googleText = value;
			Raise("GoogleButtonText");
			Raise("GoogleTip");
		}
	}

	public bool HasGoogleLookup => IsSafeWebUrl(_googleUrl);

	public bool HasValueText => !string.IsNullOrWhiteSpace(_value);

	public string Url
	{
		get
		{
			return _navigateUrl;
		}
		set
		{
			NavigateUrl = value;
		}
	}

	public bool IsLink { get; set; }

	public Func<string> ClickAction { get; set; }

	public string ActionHint { get; set; }

	public string LinkHint => _navigateUrl ?? ActionHint;

	public string DisplayLinkHint
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return LinkHint;
			}
			return LanguageManager.Translate(LinkHint, toEnglish: true);
		}
	}

	public ICommand OpenLinkCommand => _openCmd ?? (_openCmd = new RelayCmd(() =>
	{
		OpenLink();
	}, () => IsHyperlink));

	public string SectionIcon { get; set; }

	public bool IsHighlight { get; set; }

	public string State
	{
		get
		{
			return _state;
		}
		set
		{
			if (!string.Equals(_state, value, StringComparison.Ordinal))
			{
				_state = value;
				_auto = null;
				Raise("State");
				Raise("EffectiveState");
				Raise("StateText");
				Raise("IsGuess");
				Raise("IsEstimate");
				Raise("HasHelp");
			}
		}
	}

	public string Tip
	{
		get
		{
			return _tip;
		}
		set
		{
			if (!string.Equals(_tip, value, StringComparison.Ordinal))
			{
				_tip = value;
				Raise("Tip");
				Raise("DisplayTip");
			}
		}
	}

	public string DisplayTip
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return _tip;
			}
			return LanguageManager.Translate(_tip, toEnglish: true);
		}
	}

	public string HelpKey
	{
		get
		{
			if (!_helpKeyDone)
			{
				_helpKey = HelpCatalog.KeyFor(Page, Field);
				_helpKeyDone = true;
			}
			return _helpKey;
		}
	}

	public bool HasHelp
	{
		get
		{
			if (!string.IsNullOrEmpty(Page) && !Page.StartsWith("_", StringComparison.Ordinal))
			{
				if (HelpKey == null && !IsGuess && !(EffectiveState == "Warn"))
				{
					return EffectiveState == "Error";
				}
				return true;
			}
			return false;
		}
	}

	public object Help
	{
		get
		{
			if (!HasHelp)
			{
				return null;
			}
			return HelpContent.ForRow(this);
		}
	}

	public ProvenanceKind ProvenanceKind => Provenance.Kind(SourceKey, Source, Tip, IsGuess);

	public bool ShowGuessTag
	{
		get
		{
			if (!IsGuess)
			{
				return ProvenanceKind == ProvenanceKind.Guess;
			}
			return true;
		}
	}

	public bool ShowProvenanceTag
	{
		get
		{
			if (!IsGuess)
			{
				if (ProvenanceKind != ProvenanceKind.Hw)
				{
					return ProvenanceKind == ProvenanceKind.Db;
				}
				return true;
			}
			return false;
		}
	}

	public string GuessTagText => HelpCatalog.Ui("tag.guess", LanguageManager.IsEnglish);

	public string GuessTagTip => HelpCatalog.Ui("tag.guess.tip", LanguageManager.IsEnglish);

	public string ProvenanceText => HelpCatalog.Ui((ProvenanceKind == ProvenanceKind.Db) ? "tag.db" : "tag.hw", LanguageManager.IsEnglish);

	public string ProvenanceTip => HelpCatalog.Ui((ProvenanceKind == ProvenanceKind.Db) ? "tag.db.tip" : "tag.hw.tip", LanguageManager.IsEnglish);

	public bool IsLookedUp => Provenance.IsLookedUp(ProvenanceKind, IsEstimateOnly, IsHyperlink, EffectiveState);

	public string LookedUpText
	{
		get
		{
			if (ProvenanceKind != ProvenanceKind.Guess)
			{
				if (!LanguageManager.IsEnglish)
				{
					return "Tra cứu — có thể không chính xác";
				}
				return "Looked up — may be inaccurate";
			}
			if (!LanguageManager.IsEnglish)
			{
				return "Phỏng đoán — có thể không chính xác";
			}
			return "Estimated — may be inaccurate";
		}
	}

	public string LookedUpTip
	{
		get
		{
			if (ProvenanceKind != ProvenanceKind.Guess)
			{
				if (!LanguageManager.IsEnglish)
				{
					return "Thông số tra từ cơ sở dữ liệu theo mã máy, không đo trên máy này; chẩn đoán có thể không chính xác.";
				}
				return "Spec looked up from a database by model ID, not measured on this PC; the diagnosis may be inaccurate.";
			}
			if (!LanguageManager.IsEnglish)
			{
				return "Số phỏng đoán từ dữ liệu web / AI theo mã máy, không đo trên máy này; chẩn đoán có thể không chính xác.";
			}
			return "Estimated from web / AI data by model ID, not measured on this PC; the diagnosis may be inaccurate.";
		}
	}

	public Func<(string State, string Tip)> LiveState { get; set; }

	public string Source { get; set; }

	public ProvenanceSource? SourceKey { get; set; }

	public double? UsedPercentage { get; set; }

	public bool HasUsage => UsedPercentage.HasValue;

	public double UsageValue => Math.Max(0.0, Math.Min(100.0, UsedPercentage.GetValueOrDefault()));

	public string UsageLevel
	{
		get
		{
			if (UsedPercentage.HasValue)
			{
				if (!(UsedPercentage.Value > 90.0))
				{
					if (!(UsedPercentage.Value >= 80.0))
					{
						return "Ok";
					}
					return "Warn";
				}
				return "Crit";
			}
			return "";
		}
	}

	public bool UseMono
	{
		get
		{
			bool? mono = _mono;
			if (!mono.HasValue)
			{
				bool? flag = (_mono = ComputeMono(Value));
				return flag.Value;
			}
			return mono == true;
		}
	}

	public string TempLevel
	{
		get
		{
			if (!_tempDone)
			{
				_tempDone = true;
				_temp = InferTemp();
			}
			return _temp;
		}
	}

	public string UnitText
	{
		get
		{
			if (!_unitDone)
			{
				_unitDone = true;
				_unit = ValueUnit.ColumnUnit(Value, string.IsNullOrEmpty(Value) ? Value : GuessNotice.DisplayValue(Value));
			}
			if (!LanguageManager.IsEnglish || string.IsNullOrEmpty(_unit))
			{
				return _unit;
			}
			return _unit.ToLowerInvariant() switch
			{
				"giờ" => "hours", 
				"phút" => "min", 
				"ngày" => "days", 
				"chu kỳ" => "cycles", 
				_ => _unit, 
			};
		}
	}

	public string EffectiveState => State ?? _auto ?? (_auto = Infer(Value));

	public string StateText
	{
		get
		{
			bool isEnglish = LanguageManager.IsEnglish;
			switch (EffectiveState)
			{
			case "Ok":
				return "OK";
			case "Warn":
				if (!HasUsage)
				{
					if (!isEnglish)
					{
						return "Cảnh báo";
					}
					return "Warning";
				}
				if (!isEnglish)
				{
					return "Sắp đầy";
				}
				return "Almost full";
			case "Error":
				if (!HasUsage)
				{
					if (!isEnglish)
					{
						return "Lỗi";
					}
					return "Error";
				}
				if (!isEnglish)
				{
					return "Gần đầy";
				}
				return "Critically full";
			case "NA":
				return "N/A";
			case "Est":
				if (!IsWebGuess)
				{
					if (!isEnglish)
					{
						return "Ước lượng";
					}
					return "Estimated";
				}
				if (!isEnglish)
				{
					return "Phỏng đoán";
				}
				return "Estimated (Web)";
			case "Record":
				if (!isEnglish)
				{
					return "Ghi nhận";
				}
				return "Recorded";
			default:
				return "";
			}
		}
	}

	public event PropertyChangedEventHandler PropertyChanged;

	public override string ToString()
	{
		string text = DisplayField ?? "";
		string text2 = DisplayValue ?? "";
		if (text.Length != 0)
		{
			if (text2.Length != 0)
			{
				return text + ": " + text2;
			}
			return text;
		}
		return text2;
	}

	private void Raise(string n)
	{
		PropertyChangedEventHandler propertyChangedEventHandler = PropertyChanged;
		if (propertyChangedEventHandler == null)
		{
			return;
		}
		PropertyChangedEventArgs e = ArgsCache.GetOrAdd(n, (string k) => new PropertyChangedEventArgs(k));
		Dispatcher dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess())
		{
			propertyChangedEventHandler(this, e);
			return;
		}
		dispatcher.InvokeAsync(() =>
		{
			PropertyChanged?.Invoke(this, e);
		});
	}

	public GuessDetail BuildGuessDetail()
	{
		if (!ShowGuessTag)
		{
			return null;
		}
		GuessDetail guessDetail = GuessNotice.Build(IsEstimateOnly ? GuessContext.Estimate : EffectiveGuessCtx, Field, Value, Source, GoogleUrl, Section);
		if (!string.IsNullOrEmpty(GuessNoteOverride))
		{
			guessDetail.Caution = GuessNoteOverride;
		}
		return guessDetail;
	}

	public static string QueryOf(string url)
	{
		if (string.IsNullOrEmpty(url) || url.IndexOf("google.", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return "";
		}
		int num = url.IndexOf("?q=", StringComparison.Ordinal);
		if (num < 0)
		{
			num = url.IndexOf("&q=", StringComparison.Ordinal);
		}
		if (num < 0)
		{
			return "";
		}
		string text = url.Substring(num + 3);
		int num2 = text.IndexOf('&');
		if (num2 >= 0)
		{
			text = text.Substring(0, num2);
		}
		try
		{
			return Uri.UnescapeDataString(text.Replace('+', ' '));
		}
		catch (Exception)
		{
			return "";
		}
	}

	public bool OpenGoogle()
	{
		return OpenExternal(_googleUrl);
	}

	public static string GoogleSpecSearchUrl(string deviceName)
	{
		string input = deviceName ?? string.Empty;
		input = Regex.Replace(input, "\\((?:R|TM)\\)|®|™|\\bCPU\\b|\\bProcessor\\b|@.*$|\\bwith\\s+Radeon.*$", " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		input = Regex.Replace(input, "\\b\\d+(?:st|nd|rd|th)\\s+Gen\\b", " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		input = Regex.Replace(input, "\\s+", " ").Trim();
		if (input.Length == 0)
		{
			return null;
		}
		string[] array = (input + " thông số kỹ thuật specs").Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = Uri.EscapeDataString(array[i]);
		}
		return "https://www.google.com/search?q=" + string.Join("+", array);
	}

	public static bool IsSafeWebUrl(string url)
	{
		if (!string.IsNullOrWhiteSpace(url) && Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri result))
		{
			if (!(result.Scheme == Uri.UriSchemeHttps))
			{
				return result.Scheme == Uri.UriSchemeHttp;
			}
			return true;
		}
		return false;
	}

	public bool OpenLink()
	{
		return OpenExternal(_navigateUrl);
	}

	public static bool OpenExternal(string url)
	{
		try
		{
			if (!IsSafeWebUrl(url))
			{
				return false;
			}
			string absoluteUri = new Uri(url.Trim()).AbsoluteUri;
			if (ShellLaunch.Open(absoluteUri))
			{
				return true;
			}
			Diag.Log("InfoRow", "Warn", "Mở URL lỗi: " + absoluteUri);
			return false;
		}
		catch (Exception ex)
		{
			Diag.Log("InfoRow", "Warn", "Mở URL lỗi: " + ex.Message, ex);
			return false;
		}
	}

	public InfoRow CloneWithSection(string section)
	{
		return new InfoRow
		{
			Page = Page,
			Section = section,
			Icon = Icon,
			_field = _field,
			_value = _value,
			Url = _navigateUrl,
			_isHyperlink = _isHyperlink,
			IsLink = IsLink,
			IsHighlight = IsHighlight,
			State = State,
			Source = Source,
			SourceKey = SourceKey,
			Live = Live,
			ClickAction = ClickAction,
			ActionHint = ActionHint,
			UsedPercentage = UsedPercentage,
			LiveLight = LiveLight,
			LiveField = LiveField,
			Tip = Tip,
			LiveState = LiveState,
			_googleUrl = _googleUrl,
			_googleText = _googleText,
			GuessCtx = GuessCtx,
			GuessTitleOverride = GuessTitleOverride,
			GuessNoteOverride = GuessNoteOverride
		};
	}

	private static bool ComputeMono(string v)
	{
		if (string.IsNullOrWhiteSpace(v))
		{
			return false;
		}
		string text = v.Trim();
		if (text.Length > 60)
		{
			return false;
		}
		char c = text[0];
		if (!char.IsDigit(c) && ((c != '+' && c != '-') || text.Length <= 1 || !char.IsDigit(text[1])))
		{
			return false;
		}
		int num = 0;
		int num2 = 0;
		string text2 = text;
		foreach (char c2 in text2)
		{
			if (c2 != ' ')
			{
				num2++;
				if (char.IsDigit(c2))
				{
					num++;
				}
			}
		}
		if (num2 > 0)
		{
			return num * 100 >= num2 * 35;
		}
		return false;
	}

	private string InferTemp()
	{
		if (!TempScale.TryParse(Value, out var celsius))
		{
			return null;
		}
		string text = (Field ?? "").ToLowerInvariant();
		if (!text.Contains("nhiệt") && !text.Contains("temp"))
		{
			return null;
		}
		string[] array = new string[8] { "tjmax", "tối đa", "max", "giới hạn", "limit", "critical", "ngưỡng", "threshold" };
		foreach (string value in array)
		{
			if (text.Contains(value))
			{
				return null;
			}
		}
		return TempScale.Level(celsius);
	}

	public void NotifyLanguageChanged()
	{
		Raise("Section");
		Raise("DisplaySection");
		Raise("Field");
		Raise("DisplayField");
		Raise("Value");
		Raise("DisplayValue");
		Raise("Tip");
		Raise("DisplayTip");
		Raise("LinkHint");
		Raise("DisplayLinkHint");
		Raise("StateText");
		Raise("UnitText");
		Raise("GoogleTip");
		Raise("GuessTagText");
		Raise("GuessTagTip");
		Raise("ProvenanceText");
		Raise("ProvenanceTip");
		Raise("GuessTitleText");
		Raise("GuessNoteText");
		Raise("Help");
		Raise("EstimateTagText");
	}

	private static string Infer(string v)
	{
		if (string.IsNullOrWhiteSpace(v))
		{
			return "NA";
		}
		string text = v.Trim();
		string[] naExact = NaExact;
		foreach (string b in naExact)
		{
			if (string.Equals(text, b, StringComparison.OrdinalIgnoreCase))
			{
				return "NA";
			}
		}
		naExact = NaPrefix;
		foreach (string value in naExact)
		{
			if (text.StartsWith(value, StringComparison.OrdinalIgnoreCase))
			{
				return "NA";
			}
		}
		if (text.IndexOf("CẢNH BÁO", StringComparison.Ordinal) >= 0 || text.IndexOf("nghi ngờ", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "Warn";
		}
		if (text.IndexOf("ước lượng", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("estimated", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "Est";
		}
		if (text.IndexOf("phỏng đoán", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "Est";
		}
		return "";
	}
}
