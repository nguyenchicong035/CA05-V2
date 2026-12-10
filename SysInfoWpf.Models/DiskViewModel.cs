using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using SysInfoWpf.Services;

namespace SysInfoWpf.Models;

public sealed class DiskViewModel : INotifyPropertyChanged
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static readonly Regex RxGenSuffix = new Regex("\\s*\\(Gen\\s*\\d+\\)\\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public const double TempWarnFrom = 60.0;

	public const double TempHotFrom = 70.0;

	private static bool _benchTab;

	private string _benchReadSpeed = "—";

	private string _benchWriteSpeed = "—";

	private string _benchStatusMessage = "";

	private string _selectedDriveLetter;

	private int _selectedFileSizeMB = 1024;

	private DiskBenchMode _selectedBenchMode;

	private bool _isBenchmarking;

	public static readonly IReadOnlyList<int> FileSizeChoicesMB = new int[4] { 512, 1024, 2048, 4096 };

	public const int DefaultFileSizeMB = 1024;

	private static readonly Regex RxWinSuffix = new Regex("\\s+(SCSI\\s+Disk\\s+Device|ATA\\s+Device|USB\\s+Device|Disk\\s+Device)$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly double[] NominalGb = new double[20]
	{
		16.0, 32.0, 60.0, 64.0, 80.0, 120.0, 128.0, 160.0, 180.0, 240.0,
		250.0, 256.0, 320.0, 400.0, 480.0, 500.0, 512.0, 640.0, 750.0, 800.0
	};

	public DiskDriveInfo Disk { get; }

	public int Index => Disk.Index;

	public string Title { get; }

	public string TabCaption { get; }

	public string TabSubText { get; }

	public string TabHeader { get; }

	public string TabMeta { get; }

	public string TabIconKey { get; }

	public string NominalCapacity { get; }

	public string HealthLevel { get; }

	public string HealthLabel { get; }

	public string HealthPercentText { get; }

	public bool HasHealthPercent { get; }

	public string TabStatusText { get; }

	public string HealthTooltip { get; }

	public string TemperatureText { get; }

	public string TemperatureNote { get; }

	public bool HasTemperatureNote => TemperatureNote.Length > 0;

	public string TempLevel { get; }

	public DiskCardModel Card { get; }

	public IReadOnlyList<SpecItem> LeftSpecs { get; }

	public IReadOnlyList<SpecItem> RightSpecs { get; }

	public IReadOnlyList<SmartRowVm> Attributes { get; }

	public bool HasAttributes { get; }

	public bool ShowNormalizedColumns { get; }

	public string SmartNote { get; }

	public static bool BenchTab
	{
		get
		{
			return _benchTab;
		}
		set
		{
			if (_benchTab != value)
			{
				_benchTab = value;
				TabChanged?.Invoke();
			}
		}
	}

	public bool ShowInfo => !_benchTab;

	public bool ShowBench => _benchTab;

	public int SelectedFileSizeMB
	{
		get
		{
			return _selectedFileSizeMB;
		}
		set
		{
			if (_selectedFileSizeMB != value && FileSizeChoicesMB.Contains(value))
			{
				_selectedFileSizeMB = value;
				Raise("SelectedFileSizeMB");
				Raise("SelectedFileSizeBytes");
			}
		}
	}

	public long SelectedFileSizeBytes => (long)_selectedFileSizeMB << 20;

	public ObservableCollection<string> AvailableDrives { get; }

	public string SelectedDriveLetter
	{
		get
		{
			return _selectedDriveLetter;
		}
		set
		{
			string v = (string.IsNullOrWhiteSpace(value) ? null : value.Trim());
			if (v != null)
			{
				string text = AvailableDrives.FirstOrDefault((string x) => string.Equals(x, v, StringComparison.OrdinalIgnoreCase));
				if (text == null)
				{
					return;
				}
				v = text;
			}
			if (!(_selectedDriveLetter == v))
			{
				_selectedDriveLetter = v;
				Raise("SelectedDriveLetter");
			}
		}
	}

	public DiskBenchMode SelectedBenchMode
	{
		get
		{
			return _selectedBenchMode;
		}
		set
		{
			if (_selectedBenchMode != value)
			{
				_selectedBenchMode = value;
				Raise("SelectedBenchMode");
			}
		}
	}

	public string BenchReadSpeed
	{
		get
		{
			return _benchReadSpeed;
		}
		set
		{
			value = (string.IsNullOrEmpty(value) ? "—" : value);
			if (!(_benchReadSpeed == value))
			{
				_benchReadSpeed = value;
				Raise("BenchReadSpeed");
			}
		}
	}

	public string BenchWriteSpeed
	{
		get
		{
			return _benchWriteSpeed;
		}
		set
		{
			value = (string.IsNullOrEmpty(value) ? "—" : value);
			if (!(_benchWriteSpeed == value))
			{
				_benchWriteSpeed = value;
				Raise("BenchWriteSpeed");
			}
		}
	}

	public bool IsBenchmarking
	{
		get
		{
			return _isBenchmarking;
		}
		set
		{
			if (_isBenchmarking != value)
			{
				_isBenchmarking = value;
				Raise("IsBenchmarking");
				Raise("IsNotBenchmarking");
			}
		}
	}

	public bool IsNotBenchmarking => !_isBenchmarking;

	public string BenchStatusMessage
	{
		get
		{
			if (!LanguageManager.IsEnglish)
			{
				return _benchStatusMessage;
			}
			return LanguageManager.Translate(_benchStatusMessage, toEnglish: true);
		}
		set
		{
			value = value ?? "";
			if (!(_benchStatusMessage == value))
			{
				_benchStatusMessage = value;
				Raise("BenchStatusMessage");
				Raise("BenchStatus");
				Raise("HasBenchStatus");
			}
		}
	}

	public string BenchStatus
	{
		get
		{
			return BenchStatusMessage;
		}
		set
		{
			BenchStatusMessage = value;
		}
	}

	public bool HasBenchStatus => _benchStatusMessage.Length > 0;

	public event PropertyChangedEventHandler PropertyChanged;

	private static event Action TabChanged;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static string Count(ulong n)
	{
		return L(n.ToString("N0", Inv) + " lần", n.ToString("N0", Inv) + " count");
	}

	public override string ToString()
	{
		if (!string.IsNullOrEmpty(TabHeader))
		{
			return TabHeader + (string.IsNullOrEmpty(TabMeta) ? "" : (" · " + TabMeta));
		}
		return Title ?? "";
	}

	public DiskViewModel(DiskDriveInfo d)
	{
		TabChanged += OnTabChanged;
		Disk = d ?? throw new ArgumentNullException("d");
		string text = ((!string.IsNullOrWhiteSpace(d.DisplayName)) ? d.DisplayName.Trim() : (LanguageManager.IsEnglish ? ("Disk #" + d.Index.ToString(Inv)) : ("Ổ đĩa #" + d.Index.ToString(Inv))));
		string text2 = FormatCapacity(d.CapacityBytes);
		Title = ((text2.Length > 0) ? (text + " : " + text2) : text);
		TabCaption = L("Ổ " + d.Index.ToString(Inv), "Disk " + d.Index.ToString(Inv));
		TabSubText = ((d.DriveLetters.Count > 0) ? string.Join(" ", d.DriveLetters) : TabCaption);
		NominalCapacity = FormatNominalCapacity(d.CapacityBytes);
		TabHeader = TabCaption + ": " + ShortModel(text);
		string text3 = KindText(d);
		TabMeta = string.Join("  ·  ", new string[3]
		{
			NominalCapacity,
			(d.DriveLetters.Count > 0) ? ("(" + string.Join(", ", d.DriveLetters) + ")") : "",
			text3
		}.Where((string x) => x.Length > 0));
		TabIconKey = IconKeyOf(d);
		switch (d.HealthStatus)
		{
		case DiskHealthStatus.Good:
			HealthLevel = "Good";
			break;
		case DiskHealthStatus.Caution:
			HealthLevel = "Caution";
			break;
		case DiskHealthStatus.Bad:
			HealthLevel = "Bad";
			break;
		default:
			HealthLevel = "Unknown";
			break;
		}
		HealthLabel = ((HealthLevel == "Good") ? L("Tốt", "Good") : ((HealthLevel == "Caution") ? L("Cần chú ý", "Caution") : ((HealthLevel == "Bad") ? L("Xấu", "Bad") : "N/A")));
		if (d.HealthPercent.HasValue)
		{
			double a = Math.Max(0.0, Math.Min(100.0, d.HealthPercent.Value));
			HealthPercentText = Math.Round(a).ToString(Inv) + "%";
			HasHealthPercent = true;
		}
		else
		{
			HealthPercentText = "";
		}
		TabStatusText = (HasHealthPercent ? (HealthLabel + " " + HealthPercentText) : HealthLabel);
		List<string> list = new List<string>();
		if (!string.IsNullOrEmpty(d.HealthSource))
		{
			list.Add("Nguồn con số %: " + d.HealthSource);
		}
		if (!string.IsNullOrEmpty(d.WindowsHealth))
		{
			list.Add("Windows báo: " + d.WindowsHealth + (string.IsNullOrEmpty(d.WindowsOperationalStatus) ? "" : (" (" + d.WindowsOperationalStatus + ")")));
		}
		if (!string.IsNullOrEmpty(d.SmartSource))
		{
			list.Add("Nguồn dữ liệu: " + d.SmartSource);
		}
		if (!HasHealthPercent && HealthLevel == "Unknown")
		{
			list.Insert(0, d.IsVirtual ? "Không đo được: ổ ảo (máy ảo / VHDX) không có cảm biến S.M.A.R.T thật" : ("Không đo được" + (string.IsNullOrEmpty(d.SmartUnavailableReason) ? "" : (": " + d.SmartUnavailableReason))));
		}
		HealthTooltip = ((list.Count > 0) ? LanguageManager.Translate(string.Join("\n", list)) : null);
		TemperatureText = (d.TemperatureC.HasValue ? d.TemperatureText : "N/A");
		TemperatureNote = LanguageManager.Translate(TempNoteOf(d));
		TempLevel = TempLevelOf(d.TemperatureC);
		Card = new DiskCardModel(d, HealthLabel, HealthPercentText);
		LeftSpecs = new List<SpecItem>
		{
			new SpecItem("Firmware", d.Firmware),
			new SpecItem("Số Serial", d.SerialNumber),
			new SpecItem(L("Giao tiếp", "Interface"), d.InterfaceText),
			new SpecItem("Chuẩn truyền tải", TransferText(d)),
			FormFactorItem(d),
			new SpecItem("Phân vùng ổ đĩa", string.Join(", ", d.DriveLetters))
		};
		RightSpecs = new List<SpecItem>
		{
			new SpecItem(L("Tổng đọc / ghi (Host)", "Total Host Reads / Writes"), ReadsWrites(d)),
			new SpecItem(L("Số lần bật nguồn", "Power On Count"), d.PowerOnCount.HasValue ? Count(d.PowerOnCount.Value) : ""),
			new SpecItem(L("Thời gian hoạt động", "Power On Hours"), d.PowerOnHours.HasValue ? L(d.PowerOnHours.Value.ToString("N0", Inv) + " giờ", d.PowerOnHours.Value.ToString("N0", Inv) + " hours") : "", HoursTip(d.PowerOnHours)),
			new SpecItem(L("Tắt máy đột ngột", "Unsafe Shutdowns"), d.UnsafeShutdowns.HasValue ? Count(d.UnsafeShutdowns.Value) : ""),
			new SpecItem("Loại ổ", string.Join(" · ", new string[2] { d.MediaType, d.BusType }.Where((string x) => !string.IsNullOrEmpty(x)))),
			new SpecItem("Tốc độ quay", d.SpindleSpeedRpm.HasValue ? (d.SpindleSpeedRpm.Value.ToString("N0", Inv) + " RPM") : ((d.MediaType == "SSD") ? "— (SSD)" : ""))
		};
		List<SmartAttribute> source = ((d.InterfaceKind == DiskInterfaceKind.SATA) ? d.AtaAttributes : ((d.NvmeAttributes.Count > 0) ? d.NvmeAttributes : d.AtaAttributes));
		Attributes = source.Select((SmartAttribute a2) => new SmartRowVm(a2)).ToList();
		HasAttributes = Attributes.Count > 0;
		ShowNormalizedColumns = source.Any((SmartAttribute smartAttribute) => smartAttribute.Current.HasValue || smartAttribute.Threshold.HasValue);
		SmartNote = (HasAttributes ? "" : LanguageManager.Translate("Không có bảng thuộc tính S.M.A.R.T" + (string.IsNullOrEmpty(d.SmartUnavailableReason) ? "" : (" - " + d.SmartUnavailableReason)) + "."));
		AvailableDrives = new ObservableCollection<string>(d.DriveLetters);
		_selectedDriveLetter = ((AvailableDrives.Count > 0) ? AvailableDrives[0] : null);
	}

	private void Raise(string name)
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
	}

	private void OnTabChanged()
	{
		Raise("ShowInfo");
		Raise("ShowBench");
	}

	public static string FormatFileSizeMB(int mib)
	{
		if (mib < 1024 || mib % 1024 != 0)
		{
			return mib.ToString(Inv) + " MiB";
		}
		return (mib / 1024).ToString(Inv) + " GiB";
	}

	public static string FormatSpeed(double mbps)
	{
		if (!(mbps <= 0.0) && !double.IsNaN(mbps) && !double.IsInfinity(mbps))
		{
			if (!(mbps >= 100.0))
			{
				return mbps.ToString("N1", Inv);
			}
			return mbps.ToString("N0", Inv);
		}
		return "—";
	}

	public static string ShortModel(string model)
	{
		string input = Regex.Replace((model ?? "").Trim(), "\\s{2,}", " ");
		input = RxWinSuffix.Replace(input, "").Trim();
		if (input.Length <= 0)
		{
			return (model ?? "").Trim();
		}
		return input;
	}

	public static string FormatNominalCapacity(long bytes)
	{
		if (bytes <= 0)
		{
			return "";
		}
		double gb = (double)bytes / 1000000000.0;
		if (gb >= 900.0)
		{
			double tb = gb / 1000.0;
			double num = new double[16]
			{
				1.0, 1.5, 2.0, 3.0, 4.0, 5.0, 6.0, 8.0, 10.0, 12.0,
				14.0, 16.0, 18.0, 20.0, 22.0, 24.0
			}.OrderBy((double t) => Math.Abs(tb - t) / t).First();
			if (!(Math.Abs(tb - num) / num <= 0.06))
			{
				return tb.ToString("0.#", Inv) + " TB";
			}
			return num.ToString("0.#", Inv) + " TB";
		}
		double num2 = NominalGb.OrderBy((double c) => Math.Abs(gb - c) / c).First();
		if (!(Math.Abs(gb - num2) / num2 <= 0.06))
		{
			return Math.Round(gb).ToString("0", Inv) + " GB";
		}
		return num2.ToString("0", Inv) + " GB";
	}

	public static string KindText(DiskDriveInfo d)
	{
		if (d == null)
		{
			return "";
		}
		bool num = string.Equals(d.BusType, "USB", StringComparison.OrdinalIgnoreCase) || (d.DisplayName ?? "").IndexOf("(qua ", StringComparison.OrdinalIgnoreCase) >= 0;
		string text;
		if (d.InterfaceKind == DiskInterfaceKind.NVMe)
		{
			text = "NVMe";
		}
		else if (d.InterfaceKind == DiskInterfaceKind.SATA)
		{
			text = "SATA" + ((d.MediaType.Length > 0) ? (" " + d.MediaType) : "");
		}
		else
		{
			text = ((d.MediaType.Length > 0) ? d.MediaType : d.BusType);
		}
		if (string.Equals(d.BusType, "RAID", StringComparison.OrdinalIgnoreCase))
		{
			text += " (RAID)";
		}
		string text2;
		if (!num)
		{
			text2 = text;
			if (text2 == null)
			{
				return "";
			}
		}
		else
		{
			if (text.Length <= 0)
			{
				return "USB";
			}
			text2 = text + " · USB";
		}
		return text2;
	}

	public static string IconKeyOf(DiskDriveInfo d)
	{
		if (d == null)
		{
			return "hdd";
		}
		if (string.Equals(d.BusType, "USB", StringComparison.OrdinalIgnoreCase))
		{
			return "usb";
		}
		if (d.InterfaceKind == DiskInterfaceKind.NVMe)
		{
			return "nvme";
		}
		if (string.Equals(d.MediaType, "SSD", StringComparison.OrdinalIgnoreCase))
		{
			return "ssd";
		}
		return "hdd";
	}

	public static string FormatCapacity(long bytes)
	{
		if (bytes <= 0)
		{
			return "";
		}
		return ((double)bytes / 1000000000.0).ToString("0.0", LanguageManager.Culture) + " GB";
	}

	private static SpecItem FormFactorItem(DiskDriveInfo d)
	{
		if (d.FormFactorBasis != FormFactorBasis.Unknown)
		{
			return new SpecItem("Kích thước ổ", d.FormFactorText);
		}
		IReadOnlyDictionary<string, string> readOnlyDictionary = null;
		try
		{
			readOnlyDictionary = GuessDb.Find("disk", d.Model);
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskViewModel.Catch", ex);
		}
		string checkUrl = SpecSearch.DiskFormFactor(d.Model) ?? "";
		if (readOnlyDictionary == null)
		{
			return new SpecItem("Kích thước ổ", d.FormFactorText, "Windows không có API đọc kích thước vật lý của ổ. App chỉ ghi kích thước khi tên model ghi rõ (2230 / 2242 / 2280 / 2.5\" / mSATA); không suy theo chuẩn bus. Xem nhãn trên ổ hoặc tra Part Number trên trang hãng.", checkUrl);
		}
		List<string> list = new List<string>();
		string[] array = new string[3] { "Kind", "FormFactor", "Interface" };
		foreach (string col in array)
		{
			string text = GuessDb.Get(readOnlyDictionary, col);
			if (text.Length > 0)
			{
				list.Add(text);
			}
		}
		string text2 = GuessDb.Get(readOnlyDictionary, "Family");
		if (list.Count == 0 && text2.Length == 0)
		{
			return new SpecItem("Kích thước ổ", d.FormFactorText, "Windows không có API đọc kích thước vật lý của ổ. App chỉ ghi kích thước khi tên model ghi rõ (2230 / 2242 / 2280 / 2.5\" / mSATA); không suy theo chuẩn bus. Xem nhãn trên ổ hoặc tra Part Number trên trang hãng.", checkUrl);
		}
		string value = "Phỏng đoán " + string.Join(" ", list) + ((text2.Length > 0) ? (" - " + text2) : "");
		return new SpecItem("Kích thước ổ (phỏng đoán)", value, null, checkUrl, GuessDb.Get(readOnlyDictionary, "Basis"))
		{
			GuessSubject = d.Model
		};
	}

	public static string TempNoteOf(DiskDriveInfo d)
	{
		if (d == null || d.TemperatureC.HasValue)
		{
			return "";
		}
		if (d.AtaAttributes.Count > 0 || d.NvmeAttributes.Count > 0 || d.HealthPercent.HasValue)
		{
			return "Ổ không có cảm biến nhiệt độ (S.M.A.R.T không có mục 190 / 194, ổ không hỗ trợ SCT) - không phải lỗi";
		}
		if (!string.IsNullOrEmpty(d.SmartUnavailableReason))
		{
			return "Không đọc được: " + d.SmartUnavailableReason;
		}
		return "Không đọc được nhiệt độ của ổ";
	}

	public static string TempLevelOf(double? c)
	{
		if (c.HasValue)
		{
			if (!(c.Value >= 70.0))
			{
				if (!(c.Value >= 60.0))
				{
					return "Ok";
				}
				return "Warn";
			}
			return "Hot";
		}
		return "Unknown";
	}

	private static string TransferText(DiskDriveInfo d)
	{
		return RxGenSuffix.Replace(d.TransferModeText ?? "", "");
	}

	private static string ReadsWrites(DiskDriveInfo d)
	{
		if (!d.TotalHostReadsGB.HasValue && !d.TotalHostWritesGB.HasValue)
		{
			return "";
		}
		string totalHostReadsText = d.TotalHostReadsText;
		string totalHostWritesText = d.TotalHostWritesText;
		return ((totalHostReadsText.Length > 0) ? totalHostReadsText : "—") + " / " + ((totalHostWritesText.Length > 0) ? totalHostWritesText : "—");
	}

	private static string HoursTip(ulong? hours)
	{
		if (!hours.HasValue || hours.Value == 0L)
		{
			return null;
		}
		double num = (double)hours.Value / 24.0;
		return "≈ " + num.ToString("N0", Inv) + " ngày" + ((num >= 365.0) ? (" (≈ " + (num / 365.25).ToString("N1", Inv) + " năm)") : "");
	}
}
