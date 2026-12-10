using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SysInfoWpf.Services;

namespace SysInfoWpf.Models;

public sealed class DiskCardModel
{
	public sealed class VolumeFacts
	{
		public long Total { get; set; }

		public long Free { get; set; }

		public string Label { get; set; } = "";

		public string FileSystem { get; set; } = "";
	}

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public const double CoolBelow = 45.0;

	public const double HotAbove = 60.0;

	public const double GoodFrom = 90.0;

	public static readonly string[] Palette = new string[8] { "#1D4ED8", "#6366F1", "#8B5CF6", "#10B981", "#EC4899", "#F59E0B", "#14B8A6", "#EF4444" };

	public const string OtherColor = "#94A3B8";

	public static Func<string, VolumeFacts> VolumeReader = ReadVolume;

	public string HealthTone { get; }

	public string HealthText { get; }

	public string TempTone { get; }

	public string TempText { get; }

	public string HealthNote { get; }

	public string TempNote { get; }

	public bool HasHealthNote => !string.IsNullOrEmpty(HealthNote);

	public bool HasTempNote => !string.IsNullOrEmpty(TempNote);

	public IReadOnlyList<DiskChip> Chips { get; }

	public IReadOnlyList<DiskSegment> Segments { get; }

	public bool HasSegments => Segments.Count > 0;

	public DiskCardModel(DiskDriveInfo d, string healthLabel, string healthPercentText)
	{
		if (d == null)
		{
			throw new ArgumentNullException("d");
		}
		HealthTone = HealthToneOf(d);
		HealthText = ((HealthTone == "Unknown" && string.IsNullOrEmpty(healthPercentText)) ? "N/A" : (string.IsNullOrEmpty(healthPercentText) ? (healthLabel ?? "N/A") : (healthLabel + " " + healthPercentText)));
		string text = ((HealthTone != "Unknown") ? "" : (d.IsVirtual ? "Không đo được - ổ ảo không có cảm biến S.M.A.R.T thật" : ("Không đo được" + (string.IsNullOrEmpty(d.SmartUnavailableReason) ? "" : (" - " + d.SmartUnavailableReason)))));
		string text2 = (d.TemperatureC.HasValue ? "" : (d.IsVirtual ? "Không đo được - ổ ảo không có cảm biến nhiệt độ thật" : DiskViewModel.TempNoteOf(d)));
		HealthNote = LanguageManager.Translate(text);
		TempNote = LanguageManager.Translate(text2);
		TempTone = TempToneOf(d.TemperatureC);
		TempText = (d.TemperatureC.HasValue ? (Math.Round(d.TemperatureC.Value).ToString(Inv) + " °C") : "N/A");
		Chips = ChipsOf(d);
		Segments = SegmentsOf(d, Environment.GetFolderPath(Environment.SpecialFolder.Windows));
	}

	public static string HealthToneOf(DiskDriveInfo d)
	{
		if (d == null)
		{
			return "Unknown";
		}
		if (d.HealthStatus == DiskHealthStatus.Bad || (d.CriticalWarning.HasValue && d.CriticalWarning.Value != 0) || (d.MediaAndDataIntegrityErrors.HasValue && d.MediaAndDataIntegrityErrors.Value != 0) || (d.InterfaceKind != DiskInterfaceKind.NVMe && d.AtaAttributes.Any(IsBadSectorCount)))
		{
			return "Bad";
		}
		if (d.HealthStatus == DiskHealthStatus.Caution)
		{
			return "Caution";
		}
		if (d.HealthPercent.HasValue && d.HealthPercent.Value < 90.0)
		{
			return "Caution";
		}
		if (d.HealthStatus == DiskHealthStatus.Good)
		{
			return "Good";
		}
		if (!d.HealthPercent.HasValue)
		{
			return "Unknown";
		}
		return "Good";
	}

	private static bool IsBadSectorCount(SmartAttribute a)
	{
		if (a == null || !a.Raw.HasValue || (a.Raw.Value & 0xFFFFFFFFu) == 0L)
		{
			return false;
		}
		string text = a.Name ?? "";
		if (a.Id == "05")
		{
			return text.IndexOf("Percentage", StringComparison.OrdinalIgnoreCase) < 0;
		}
		if (!(a.Id == "C5"))
		{
			return a.Id == "C6";
		}
		return true;
	}

	public static string TempToneOf(double? c)
	{
		if (c.HasValue)
		{
			if (!(c.Value > 60.0))
			{
				if (!(c.Value >= 45.0))
				{
					return "Cool";
				}
				return "Warm";
			}
			return "Hot";
		}
		return "Unknown";
	}

	public static List<DiskChip> ChipsOf(DiskDriveInfo d)
	{
		List<DiskChip> list = new List<DiskChip>();
		string text = InterfaceChipText(d);
		if (text.Length > 0)
		{
			list.Add(new DiskChip("⚡", text, "Chuẩn giao tiếp đang chạy" + (string.IsNullOrEmpty(d.TransferModeText) ? "" : (": " + d.TransferModeText)), "Interface"));
		}
		if (d.FormFactorBasis != FormFactorBasis.Unknown && !string.IsNullOrEmpty(d.FormFactor))
		{
			list.Add(new DiskChip("▭", d.FormFactor, "Kích thước vật lý", "Form"));
		}
		if (d.TotalHostWritesGB.HasValue && d.TotalHostWritesGB.Value > 0.0)
		{
			double value = d.TotalHostWritesGB.Value;
			string text2 = ((value >= 1000.0) ? ((value / 1000.0).ToString("N2", Inv) + " TBW") : (value.ToString("N0", Inv) + " GB"));
			list.Add(new DiskChip("\ud83d\udcdd", "Đã ghi: " + text2, "Tổng dữ liệu đã ghi (Total Host Writes) - so với TBW hãng công bố", "Tbw"));
		}
		if (d.PowerOnHours.HasValue)
		{
			double num = (double)d.PowerOnHours.Value / 24.0;
			list.Add(new DiskChip("⏱\ufe0f", "Giờ chạy: " + d.PowerOnHours.Value.ToString("N0", Inv) + " giờ", DiskViewModelText.L("Thời gian hoạt động ≈ " + num.ToString("N0", Inv) + " ngày", "Power-On Hours ≈ " + num.ToString("N0", Inv) + " days"), "Hours"));
		}
		if (d.PowerOnCount.HasValue)
		{
			list.Add(new DiskChip("\ud83d\udd04", "Số lần bật: " + d.PowerOnCount.Value.ToString("N0", Inv) + " lần", DiskViewModelText.L("Số lần bật nguồn", "Power On Count"), "Neutral"));
		}
		return list;
	}

	public static string InterfaceChipText(DiskDriveInfo d)
	{
		if (d == null)
		{
			return "";
		}
		if (d.InterfaceKind == DiskInterfaceKind.NVMe)
		{
			int? num = d.PcieCurrentGen ?? d.PcieMaxGen;
			int? num2 = d.PcieCurrentLanes ?? d.PcieMaxLanes;
			return "NVMe" + (num.HasValue ? (" PCIe " + num.Value.ToString(Inv) + ".0") : "") + (num2.HasValue ? (" x" + num2.Value.ToString(Inv)) : "");
		}
		if (d.InterfaceKind == DiskInterfaceKind.SATA)
		{
			int? num3 = d.SataCurrentGen ?? d.SataMaxGen;
			string text;
			if (num3 == 3)
			{
				text = "SATA III 6 Gb/s";
			}
			else if (num3 == 2)
			{
				text = "SATA II 3 Gb/s";
			}
			else
			{
				text = ((num3 == 1) ? "SATA I 1.5 Gb/s" : "SATA");
			}
			string text2 = text;
			string text3;
			if (string.Equals(d.MediaType, "HDD", StringComparison.OrdinalIgnoreCase))
			{
				text3 = " · HDD";
			}
			else
			{
				text3 = (string.Equals(d.MediaType, "SSD", StringComparison.OrdinalIgnoreCase) ? " · SSD" : "");
			}
			return text2 + text3;
		}
		if (!string.IsNullOrEmpty(d.InterfaceText))
		{
			return d.InterfaceText;
		}
		return d.BusType ?? "";
	}

	public static List<DiskSegment> SegmentsOf(DiskDriveInfo d, string windowsDir)
	{
		List<DiskSegment> list = new List<DiskSegment>();
		if (d == null || d.CapacityBytes <= 0)
		{
			return list;
		}
		string text = "";
		if (!string.IsNullOrEmpty(windowsDir) && windowsDir.Length >= 2 && windowsDir[1] == ':')
		{
			text = windowsDir.Substring(0, 2).ToUpperInvariant();
		}
		long num = 0L;
		int num2 = 1;
		foreach (string driveLetter in d.DriveLetters)
		{
			string text2 = (driveLetter ?? "").Trim().TrimEnd(new char[2] { '\\', '/' }).ToUpperInvariant();
			if (text2.Length == 1)
			{
				text2 += ":";
			}
			if (text2.Length != 0)
			{
				VolumeFacts volumeFacts = null;
				try
				{
					volumeFacts = VolumeReader?.Invoke(text2);
				}
				catch (Exception)
				{
					volumeFacts = null;
				}
				bool flag = text2 == text;
				string text3 = (flag ? Palette[0] : Palette[num2++ % Palette.Length]);
				if (volumeFacts == null || volumeFacts.Total <= 0)
				{
					list.Add(new DiskSegment
					{
						Name = text2 + (flag ? " Windows" : ""),
						Detail = "",
						ToolTip = LanguageManager.Translate(text2 + " – không đọc được dung lượng"),
						Weight = 0.05,
						UsedPercent = 0.0,
						Color = text3,
						SoftColor = Soft(text3)
					});
					continue;
				}
				long num3 = Math.Max(0L, volumeFacts.Total - volumeFacts.Free);
				num += volumeFacts.Total;
				double num4 = Math.Max(0.0, Math.Min(100.0, (double)num3 * 100.0 / (double)volumeFacts.Total));
				string text4;
				if (string.IsNullOrWhiteSpace(volumeFacts.Label))
				{
					text4 = (flag ? "Windows" : "Data");
				}
				else
				{
					text4 = volumeFacts.Label.Trim();
				}
				list.Add(new DiskSegment
				{
					Name = text2 + " " + text4,
					Detail = Gb(num3) + " / " + Gb(volumeFacts.Total),
					ToolTip = (LanguageManager.IsEnglish ? (text2 + " " + text4 + (string.IsNullOrEmpty(volumeFacts.FileSystem) ? "" : (" (" + volumeFacts.FileSystem + ")")) + "\nUsed " + Gb(num3) + " / " + Gb(volumeFacts.Total) + " (" + Math.Round(num4).ToString(Inv) + " %)\nFree " + Gb(volumeFacts.Free)) : (text2 + " " + text4 + (string.IsNullOrEmpty(volumeFacts.FileSystem) ? "" : (" (" + volumeFacts.FileSystem + ")")) + "\nĐã dùng " + Gb(num3) + " / " + Gb(volumeFacts.Total) + " (" + Math.Round(num4).ToString(Inv) + " %)\nCòn trống " + Gb(volumeFacts.Free))),
					Weight = (double)volumeFacts.Total / (double)d.CapacityBytes,
					UsedPercent = num4,
					Color = text3,
					SoftColor = Soft(text3)
				});
			}
		}
		long num5 = d.CapacityBytes - num;
		if (list.Count > 0 && (double)num5 > (double)d.CapacityBytes * 0.01)
		{
			list.Add(new DiskSegment
			{
				Name = (LanguageManager.IsEnglish ? "Other" : "Khác"),
				Detail = Gb(num5),
				ToolTip = (LanguageManager.IsEnglish ? "EFI / Recovery / unmounted partitions / unallocated space: " : "EFI / Recovery / phân vùng không có ký tự / vùng chưa chia: ") + Gb(num5),
				Weight = (double)num5 / (double)d.CapacityBytes,
				UsedPercent = 0.0,
				Color = "#94A3B8",
				SoftColor = Soft("#94A3B8"),
				IsOther = true
			});
		}
		return list;
	}

	private static string Soft(string hex)
	{
		return "#40" + hex.TrimStart('#');
	}

	private static string Gb(long bytes)
	{
		return Gb(bytes, LanguageManager.Culture);
	}

	public static string Gb(long bytes, CultureInfo culture)
	{
		CultureInfo cultureInfo = culture ?? Inv;
		double num = (double)bytes / 1000000000.0;
		if (!(num >= 1000.0))
		{
			if (!(num >= 10.0))
			{
				return num.ToString("0.0", cultureInfo) + " GB";
			}
			return num.ToString("0", cultureInfo) + " GB";
		}
		return (num / 1000.0).ToString("0.0#", cultureInfo) + " TB";
	}

	private static VolumeFacts ReadVolume(string letter)
	{
		try
		{
			DriveInfo driveInfo = new DriveInfo(letter);
			if (!driveInfo.IsReady)
			{
				return null;
			}
			return new VolumeFacts
			{
				Total = driveInfo.TotalSize,
				Free = driveInfo.TotalFreeSpace,
				Label = (driveInfo.VolumeLabel ?? ""),
				FileSystem = (driveInfo.DriveFormat ?? "")
			};
		}
		catch (Exception)
		{
			return null;
		}
	}
}
