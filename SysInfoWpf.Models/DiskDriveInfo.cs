using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Models;

public sealed class DiskDriveInfo
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private string _displayName;

	public const string FormFactorNa = "N/A - Windows không công bố kích thước vật lý, tên model không ghi (2230 / 2242 / 2280 / 2.5\")";

	private static readonly Regex RxVirtual = new Regex("(?i)\\bVMware\\b|\\bVirtual\\s*(Disk|NVMe|SATA|IDE|HD)\\b|Msft\\s+Virtual|\\bVBOX\\b|VirtualBox|\\bQEMU\\b|\\bVirtIO\\b|Red\\s*Hat|\\bXen\\b|Parallels|\\bHyper-?V\\b|Arsenal|\\bvDisk\\b", RegexOptions.CultureInvariant);

	public int Index { get; set; }

	public string Model { get; set; } = "";

	public string DisplayName
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(_displayName))
			{
				return _displayName;
			}
			return Model;
		}
		set
		{
			_displayName = value;
		}
	}

	public string BridgeName { get; set; } = "";

	public long CapacityBytes { get; set; }

	public string MediaType { get; set; } = "";

	public string BusType { get; set; } = "";

	public string Firmware { get; set; } = "";

	public string SerialNumber { get; set; } = "";

	public DiskInterfaceKind InterfaceKind { get; set; }

	public string InterfaceName { get; set; } = "";

	public string InterfaceVersion { get; set; } = "";

	public string InterfaceText
	{
		get
		{
			if (!string.IsNullOrEmpty(InterfaceVersion))
			{
				if (InterfaceKind != DiskInterfaceKind.SATA)
				{
					return InterfaceName + " " + InterfaceVersion;
				}
				return InterfaceName + " (" + InterfaceVersion + ")";
			}
			return InterfaceName;
		}
	}

	public int? PcieCurrentGen { get; set; }

	public int? PcieCurrentLanes { get; set; }

	public int? PcieMaxGen { get; set; }

	public int? PcieMaxLanes { get; set; }

	public int? SataCurrentGen { get; set; }

	public int? SataMaxGen { get; set; }

	public string TransferModeText { get; set; } = "";

	public List<string> DriveLetters { get; } = new List<string>();

	public string FormFactor { get; set; } = "";

	public FormFactorBasis FormFactorBasis { get; set; }

	public string FormFactorText
	{
		get
		{
			if (!string.IsNullOrEmpty(FormFactor))
			{
				return FormFactor;
			}
			return "N/A - Windows không công bố kích thước vật lý, tên model không ghi (2230 / 2242 / 2280 / 2.5\")";
		}
	}

	public DiskHealthStatus HealthStatus { get; set; }

	public double? HealthPercent { get; set; }

	public string HealthSource { get; set; } = "";

	public string HealthStatusText
	{
		get
		{
			if (HealthStatus != DiskHealthStatus.Unknown)
			{
				if (!HealthPercent.HasValue)
				{
					return HealthStatus.ToString();
				}
				return HealthStatus.ToString() + " (" + Math.Round(HealthPercent.Value).ToString(Inv) + " %)";
			}
			return "Unknown";
		}
	}

	public string WindowsHealth { get; set; } = "";

	public string WindowsOperationalStatus { get; set; } = "";

	public double? TemperatureC { get; set; }

	public double? TotalHostReadsGB { get; set; }

	public double? TotalHostWritesGB { get; set; }

	public double? TotalReadsTb { get; set; }

	public double? TotalWritesTb { get; set; }

	public ulong? PowerOnCount { get; set; }

	public ulong? PowerOnHours { get; set; }

	public ulong? UnsafeShutdowns { get; set; }

	public double? WriteAmplification { get; set; }

	public long? SpindleSpeedRpm { get; set; }

	public byte? CriticalWarning { get; set; }

	public int? AvailableSparePercent { get; set; }

	public int? AvailableSpareThreshold { get; set; }

	public int? PercentageUsed { get; set; }

	public ulong? MediaAndDataIntegrityErrors { get; set; }

	public ulong? ErrorInfoLogEntries { get; set; }

	public List<SmartAttribute> NvmeAttributes { get; } = new List<SmartAttribute>();

	public List<SmartAttribute> AtaAttributes { get; } = new List<SmartAttribute>();

	public string SmartSource { get; set; } = "";

	public string SmartUnavailableReason { get; set; } = "";

	public bool HasSmart
	{
		get
		{
			if (NvmeAttributes.Count <= 0 && AtaAttributes.Count <= 0 && !HealthPercent.HasValue && !PowerOnHours.HasValue && !TotalHostWritesGB.HasValue)
			{
				return TemperatureC.HasValue;
			}
			return true;
		}
	}

	public string TemperatureText
	{
		get
		{
			if (!TemperatureC.HasValue)
			{
				return "";
			}
			return Math.Round(TemperatureC.Value).ToString(Inv) + " °C";
		}
	}

	public string TotalHostReadsText => FormatDataSize(TotalHostReadsGB);

	public string TotalHostWritesText => FormatDataSize(TotalHostWritesGB);

	public string PowerOnHoursText
	{
		get
		{
			if (!PowerOnHours.HasValue)
			{
				return "";
			}
			return PowerOnHours.Value.ToString("N0", Inv) + " giờ";
		}
	}

	public string PowerOnCountText
	{
		get
		{
			if (!PowerOnCount.HasValue)
			{
				return "";
			}
			return PowerOnCount.Value.ToString("N0", Inv) + " lần";
		}
	}

	public bool IsVirtual { get; set; }

	public static bool LooksVirtual(string model, string busType, string pnp)
	{
		string text = (busType ?? "").Trim();
		if (text == "14" || text == "15" || text.Equals("Virtual", StringComparison.OrdinalIgnoreCase) || text.Replace(" ", "").Equals("FileBackedVirtual", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (RxVirtual.IsMatch(model ?? ""))
		{
			return true;
		}
		string text2 = pnp ?? "";
		if (text2.IndexOf("VEN_VMWARE", StringComparison.OrdinalIgnoreCase) < 0 && text2.IndexOf("VEN_MSFT&PROD_VIRTUAL", StringComparison.OrdinalIgnoreCase) < 0 && text2.IndexOf("VBOX", StringComparison.OrdinalIgnoreCase) < 0 && text2.IndexOf("QEMU", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return text2.IndexOf("VEN_15AD", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	public static string FormatDataSize(double? gb)
	{
		if (!gb.HasValue)
		{
			return "";
		}
		if (!(gb.Value >= 1000.0))
		{
			return gb.Value.ToString("N0", Inv) + " GB";
		}
		return (gb.Value / 1000.0).ToString("N2", Inv) + " TB";
	}
}
