using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Threading;
using SysInfoWpf.Services;

namespace SysInfoWpf;

public sealed class GpuTabViewModel : INotifyPropertyChanged, IDisposable, IGuessSource
{
	public const string BadgeHardware = "[HW]";

	public const string BadgeDriver = "[DRV]";

	public const string BadgeReference = "[REF]";

	public const string IconIntegrated = "\ud83c\udfae";

	public const string IconDedicated = "\ud83d\ude80";

	public const string NotAvailable = "N/A";

	public const string SuspendedText = "\ud83d\udca4 Đang ngủ (Tiết kiệm pin)";

	private const int MaxShortNameLength = 28;

	private static readonly CultureInfo Ci = CultureInfo.CurrentCulture;

	private readonly GpuInfo _gpu;

	private readonly Dispatcher _dispatcher;

	private readonly object _pendingLock = new object();

	private readonly HashSet<string> _pending = new HashSet<string>(StringComparer.Ordinal);

	private bool _flushScheduled;

	private bool _disposed;

	public const string RoleBadgeOnboard = "⚡ Onboard • Tiết kiệm điện";

	public const string RoleBadgeDiscrete = "\ud83d\ude80 Card rời (dGPU)";

	public const string StatusRunningText = "\ud83d\udfe2 Hoạt động";

	public const string StatusSleepingText = "\ud83d\udca4 Đang ngủ";

	public const string StatusNoDriverText = "⚠\ufe0f Chưa cài driver";

	private bool _naReported;

	private string _vbios;

	private static readonly Regex MaxQRegex = new Regex("\\s+with\\s+Max-Q\\s+Design", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex NvidiaPrefixRegex = new Regex("^NVIDIA\\s+(GeForce\\s+)?", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex AmdPrefixRegex = new Regex("^AMD\\s+", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex TrailingGpuRegex = new Regex("\\s+GPU$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex IntelGraphicsRegex = new Regex("\\s+Graphics\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RadeonGraphicsRegex = new Regex("(?<=Radeon\\s+\\S+)\\s+Graphics$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex SpacesRegex = new Regex("\\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Dictionary<string, string[]> DependencyMap = BuildDependencyMap();

	private static readonly string[] AllProperties = new string[57]
	{
		"TabIcon", "ShortName", "TabHeader", "FullName", "VendorText", "GpuTypeText", "PciIdText", "AdapterLuidText", "IsTelemetrySuspended", "PowerStateText",
		"LoadPercent", "LoadText", "VramUsagePercent", "VramText", "SharedMemoryText", "TemperatureText", "HotspotText", "GraphicsClockText", "MemoryClockText", "PowerText",
		"ArchitectureText", "ProcessText", "ShaderUnitsText", "RayTracingText", "TensorText", "AiTopsText", "BusWidthText", "BandwidthText", "MemoryTypeText", "PcieText",
		"ComputeCapabilityText", "DirectMlText", "ReferenceNote", "HasReferenceGuess", "DriverText", "DirectXText", "CodecsText", "VramSubText", "VramSummaryText", "TemperatureLevel",
		"TemperatureSubText", "ClockSubText", "WddmText", "IsPowerSaving", "PowerSavingLabel", "IsDriverMissing", "DriverMissingLabel", "SpecTierLabel", "IsReferenceNominal", "IsOnboard",
		"IsDiscrete", "SelectorTitle", "RoleBadgeText", "IsRunning", "IsSleeping", "PowerStatusText", "StatusText"
	};

	public GpuInfo Gpu => _gpu;

	public string TabIcon
	{
		get
		{
			if (!_gpu.IsDedicatedGpu)
			{
				return "\ud83c\udfae";
			}
			return "\ud83d\ude80";
		}
	}

	public string ShortName => BuildShortName(_gpu.Name);

	public string TabHeader => TabIcon + " " + ShortName;

	public bool IsOnboard => !_gpu.IsDedicatedGpu;

	public bool IsDiscrete => _gpu.IsDedicatedGpu;

	public string SelectorTitle => TabIcon + " " + CleanFullName(_gpu.Name);

	public string RoleBadgeText
	{
		get
		{
			string text = (_gpu.IsDedicatedGpu ? "\ud83d\ude80 Card rời (dGPU)" : "⚡ Onboard • Tiết kiệm điện");
			if (!LanguageManager.IsEnglish)
			{
				return text;
			}
			return LanguageManager.Translate(text, toEnglish: true);
		}
	}

	public bool IsRunning
	{
		get
		{
			if (!_gpu.IsDriverMissing)
			{
				if (_gpu.IsDedicatedGpu)
				{
					return !IsTelemetrySuspended;
				}
				return true;
			}
			return false;
		}
	}

	public bool IsSleeping
	{
		get
		{
			if (_gpu.IsDedicatedGpu && !_gpu.IsDriverMissing)
			{
				return IsTelemetrySuspended;
			}
			return false;
		}
	}

	public string PowerStatusText
	{
		get
		{
			string text;
			if (_gpu.IsDriverMissing)
			{
				text = "⚠\ufe0f Chưa cài driver";
			}
			else
			{
				text = ((_gpu.IsDedicatedGpu && IsTelemetrySuspended) ? "\ud83d\udca4 Đang ngủ" : "\ud83d\udfe2 Hoạt động");
			}
			if (!LanguageManager.IsEnglish)
			{
				return text;
			}
			return LanguageManager.Translate(text, toEnglish: true);
		}
	}

	public string StatusText
	{
		get
		{
			string text = (string.IsNullOrEmpty(_gpu.StatusText) ? PowerStatusText : _gpu.StatusText);
			if (!LanguageManager.IsEnglish)
			{
				return text;
			}
			return LanguageManager.Translate(text, toEnglish: true);
		}
	}

	public string FullName => WithBadge(TextOrNa(_gpu.Name), _gpu.NameSource);

	public string VendorText => WithBadge(TextOrNa(_gpu.VendorName), _gpu.VendorNameSource);

	public string GpuTypeText => WithBadge(_gpu.IsDedicatedGpu ? "Discrete GPU (dGPU)" : "Integrated GPU (iGPU)", _gpu.IsDedicatedGpuSource);

	public string PciIdText
	{
		get
		{
			if (!string.IsNullOrEmpty(_gpu.PciIdString))
			{
				return WithBadge(_gpu.PciIdString, _gpu.PciIdStringSource);
			}
			if (_gpu.VendorIdSource == DataSource.Unknown && _gpu.DeviceIdSource == DataSource.Unknown)
			{
				return "N/A";
			}
			return WithBadge(_gpu.VendorId.ToString("X4", CultureInfo.InvariantCulture) + ":" + _gpu.DeviceId.ToString("X4", CultureInfo.InvariantCulture), _gpu.DeviceIdSource);
		}
	}

	public string AdapterLuidText
	{
		get
		{
			if (_gpu.AdapterLuidSource == DataSource.Unknown)
			{
				return "N/A";
			}
			return WithBadge(PdhLuid.Format(_gpu.AdapterLuid), _gpu.AdapterLuidSource);
		}
	}

	public bool IsTelemetrySuspended
	{
		get
		{
			if (!_gpu.IsPowerSaving)
			{
				return string.Equals(_gpu.PowerStateDescription, "Idle / Telemetry Suspended", StringComparison.Ordinal);
			}
			return true;
		}
	}

	public bool IsPowerSaving => IsTelemetrySuspended;

	public string PowerSavingLabel
	{
		get
		{
			if (!IsTelemetrySuspended)
			{
				return string.Empty;
			}
			return "\ud83d\udca4 Đang ngủ (Tiết kiệm pin)";
		}
	}

	public bool IsDriverMissing => _gpu.IsDriverMissing;

	public string DriverMissingLabel
	{
		get
		{
			if (!_gpu.IsDriverMissing)
			{
				return string.Empty;
			}
			return _gpu.DriverMissingLabel ?? string.Empty;
		}
	}

	public string SpecTierLabel => _gpu.SpecTierLabel ?? string.Empty;

	public bool IsReferenceNominal => _gpu.IsReferenceNominal;

	public string PowerStateText
	{
		get
		{
			if (string.IsNullOrEmpty(_gpu.PowerStateDescription))
			{
				return "N/A";
			}
			return WithBadge(_gpu.PowerStateDescription, _gpu.PowerStateDescriptionSource);
		}
	}

	public double LoadPercent
	{
		get
		{
			if (_gpu.GpuLoadPercentageSource == DataSource.Unknown)
			{
				return 0.0;
			}
			return Clamp(_gpu.GpuLoadPercentage, 0.0, 100.0);
		}
	}

	public string LoadText
	{
		get
		{
			if (IsTelemetrySuspended && _gpu.IsDedicatedGpu)
			{
				return "\ud83d\udca4 Đang ngủ (Tiết kiệm pin)";
			}
			if (_gpu.GpuLoadPercentageSource == DataSource.Unknown)
			{
				return "N/A";
			}
			return WithBadge(string.Format(Ci, "{0:0.#} %", Clamp(_gpu.GpuLoadPercentage, 0.0, 100.0)), _gpu.GpuLoadPercentageSource);
		}
	}

	public double VramUsagePercent
	{
		get
		{
			if (_gpu.DedicatedMemoryTotalBytes == 0L || _gpu.DedicatedMemoryUsedBytesSource == DataSource.Unknown)
			{
				return 0.0;
			}
			return Clamp((double)_gpu.DedicatedMemoryUsedBytes * 100.0 / (double)_gpu.DedicatedMemoryTotalBytes, 0.0, 100.0);
		}
	}

	public string VramText
	{
		get
		{
			bool flag = _gpu.DedicatedMemoryUsedBytesSource != DataSource.Unknown;
			bool flag2 = _gpu.DedicatedMemoryTotalBytesSource != DataSource.Unknown && _gpu.DedicatedMemoryTotalBytes != 0;
			if (!flag && !flag2)
			{
				return "N/A";
			}
			string text = (flag ? FormatGb(_gpu.DedicatedMemoryUsedBytes) : "N/A");
			string text2 = (flag2 ? FormatGb(_gpu.DedicatedMemoryTotalBytes) : "N/A");
			return WithBadge(source: flag ? _gpu.DedicatedMemoryUsedBytesSource : _gpu.DedicatedMemoryTotalBytesSource, text: text + " / " + text2);
		}
	}

	public string VramSubText
	{
		get
		{
			if (!_gpu.IsDedicatedGpu)
			{
				return IntegratedMemoryLine();
			}
			string text = ShortMemoryType();
			string text2 = ((_gpu.DedicatedMemoryUsedBytesSource != DataSource.Unknown && _gpu.DedicatedMemoryTotalBytes != 0) ? string.Format(Ci, "{0:0} %", VramUsagePercent) : string.Empty);
			if (text.Length > 0 && text2.Length > 0)
			{
				return text + " • " + text2;
			}
			if (text.Length <= 0)
			{
				if (text2.Length <= 0)
				{
					return "Bộ nhớ đồ họa";
				}
				return text2;
			}
			return text;
		}
	}

	public string VramSummaryText
	{
		get
		{
			if (!_gpu.IsDedicatedGpu)
			{
				string text = IntegratedMemoryLine();
				if (text.Length != 0)
				{
					return WithBadge(text, _gpu.SharedMemoryTotalBytesSource);
				}
				return "N/A";
			}
			if (_gpu.DedicatedMemoryTotalBytes == 0L)
			{
				return "N/A";
			}
			bool flag = _gpu.DedicatedMemoryUsedBytesSource != DataSource.Unknown;
			string text2 = ShortMemoryType();
			string text3 = (flag ? (FormatGb(_gpu.DedicatedMemoryUsedBytes) + " / ") : string.Empty) + FormatGb(_gpu.DedicatedMemoryTotalBytes);
			if (text2.Length > 0)
			{
				text3 = text3 + " " + text2;
			}
			if (flag)
			{
				text3 += string.Format(Ci, " ({0:0}%)", VramUsagePercent);
			}
			return WithBadge(text3, flag ? _gpu.DedicatedMemoryUsedBytesSource : _gpu.DedicatedMemoryTotalBytesSource);
		}
	}

	public string SharedMemoryText
	{
		get
		{
			if (_gpu.SharedMemoryUsedBytesSource == DataSource.Unknown)
			{
				return "N/A";
			}
			return WithBadge(FormatBytes(_gpu.SharedMemoryUsedBytes), _gpu.SharedMemoryUsedBytesSource);
		}
	}

	public string TemperatureText
	{
		get
		{
			if (_gpu.GpuTemperatureC.HasValue)
			{
				if (_gpu.IsTemperatureEstimated)
				{
					return string.Format(Ci, "~{0:0} °C", _gpu.GpuTemperatureC.Value);
				}
				return FormatTelemetry(_gpu.GpuTemperatureC, _gpu.GpuTemperatureCSource, "{0:0.#} °C");
			}
			if (!_gpu.IsDedicatedGpu)
			{
				if (!_gpu.TemperatureProbeDone)
				{
					return "\u200b" + L("Đang dò cảm biến nhiệt", "Probing thermal sensor");
				}
				return "\u200b" + (ElevationService.IsElevated ? L("Không có cảm biến", "No sensor") : L("Không đọc được (cần quyền Admin)", "Not readable (requires Admin)"));
			}
			return FormatTelemetry(null, DataSource.Unknown, "{0:0.#} °C");
		}
	}

	public string TemperatureLevel
	{
		get
		{
			if (!_gpu.GpuTemperatureC.HasValue)
			{
				return "None";
			}
			double value = _gpu.GpuTemperatureC.Value;
			if (!(value < 65.0))
			{
				if (!(value <= 80.0))
				{
					return "Hot";
				}
				return "Warm";
			}
			return "Cool";
		}
	}

	public string TemperatureSubText
	{
		get
		{
			if (!_gpu.IsDedicatedGpu)
			{
				if (!_gpu.GpuTemperatureC.HasValue)
				{
					if (!_gpu.TemperatureProbeDone)
					{
						return "Đang dò cảm biến CPU / SoC (iGPU dùng chung nhiệt kế với CPU)";
					}
					if (!ElevationService.IsElevated)
					{
						return L("Chạy app bằng quyền Admin để đọc cảm biến nhiệt CPU / SoC", "Run the app as Admin to read the CPU / SoC thermal sensor");
					}
					return L("Máy không công bố cảm biến nhiệt CPU / SoC (iGPU dùng chung nhiệt kế với CPU)", "This machine exposes no CPU / SoC thermal sensor (the iGPU shares the CPU's thermometer)");
				}
				if (_gpu.IsTemperatureEstimated)
				{
					return "Ước tính theo công suất / tải CPU (máy không công bố cảm biến)";
				}
				if (_gpu.IsSocShared)
				{
					return "Nhiệt độ chung CPU / SoC (iGPU không có cảm biến riêng)";
				}
				if (_gpu.GpuTemperatureCSource != DataSource.DriverReport)
				{
					return "Cảm biến riêng của iGPU";
				}
				return "Lõi GPU • cùng số với Task Manager";
			}
			string text = ((_gpu.GpuTemperatureCSource == DataSource.DriverReport) ? "Lõi GPU • cùng số với Task Manager" : "Lõi GPU (Core)");
			if (_gpu.HotspotTemperatureC.HasValue)
			{
				return text + string.Format(Ci, " • Hotspot (điểm nóng nhất): {0:0.#} °C", _gpu.HotspotTemperatureC.Value);
			}
			if (!IsTelemetrySuspended)
			{
				return text;
			}
			return "Card đang nghỉ - chưa có số mới";
		}
	}

	public string HotspotText => FormatTelemetry(_gpu.HotspotTemperatureC, _gpu.HotspotTemperatureCSource, "{0:0.#} °C");

	public string GraphicsClockText
	{
		get
		{
			if (_gpu.GraphicsClockMhz.HasValue)
			{
				return FormatTelemetry(_gpu.GraphicsClockMhz, _gpu.GraphicsClockMhzSource, "{0:0} MHz");
			}
			if (!_gpu.IsDedicatedGpu && !string.IsNullOrEmpty(_gpu.ClockRangeText))
			{
				if (_gpu.ClockRangeTextSource == DataSource.Unknown)
				{
					return "\u200b" + L("Không đọc được", "Not readable");
				}
				return WithBadge(_gpu.ClockRangeText, _gpu.ClockRangeTextSource);
			}
			return FormatTelemetry(null, DataSource.Unknown, "{0:0} MHz");
		}
	}

	public string MemoryClockText => FormatTelemetry(_gpu.MemoryClockMhz, _gpu.MemoryClockMhzSource, "{0:0} MHz");

	public string ClockSubText
	{
		get
		{
			if (!_gpu.IsDedicatedGpu)
			{
				if (!_gpu.GraphicsClockMhz.HasValue)
				{
					return L("Dải xung tăng tốc động", "Dynamic Boost (clock range)");
				}
				return "Xung iGPU hiện tại";
			}
			if (_gpu.MemoryClockMhz.HasValue)
			{
				return string.Format(Ci, "VRAM: {0:0} MHz", _gpu.MemoryClockMhz.Value);
			}
			if (!IsTelemetrySuspended)
			{
				return "Xung đồ họa thực tế";
			}
			return "Đang nghỉ";
		}
	}

	public string PowerText
	{
		get
		{
			bool hasValue = _gpu.CurrentPowerWatts.HasValue;
			bool hasValue2 = _gpu.PowerManagementLimitWatts.HasValue;
			if (!hasValue && !hasValue2)
			{
				if (!_gpu.IsDedicatedGpu && !string.IsNullOrEmpty(_gpu.PowerRangeText))
				{
					if (_gpu.PowerRangeTextSource == DataSource.Unknown)
					{
						return "\u200b" + L("Không đọc được (SoC Package)", "Not readable (SoC Package)");
					}
					return WithBadge(_gpu.PowerRangeText + " (SoC Package)", _gpu.PowerRangeTextSource);
				}
				if (!IsTelemetrySuspended)
				{
					return "N/A";
				}
				return "\ud83d\udca4 Đang ngủ (Tiết kiệm pin)";
			}
			string text;
			if (hasValue & hasValue2)
			{
				text = string.Format(Ci, "{0:0.#} W (limit {1:0.#} W)", _gpu.CurrentPowerWatts.Value, _gpu.PowerManagementLimitWatts.Value);
			}
			else if (hasValue)
			{
				text = string.Format(Ci, "{0:0.#} W", _gpu.CurrentPowerWatts.Value);
				if (_gpu.IsPowerSocPackage)
				{
					text += " (SoC Package)";
				}
			}
			else
			{
				text = string.Format(Ci, "limit {0:0.#} W", _gpu.PowerManagementLimitWatts.Value);
			}
			DataSource source = (hasValue ? _gpu.CurrentPowerWattsSource : _gpu.PowerManagementLimitWattsSource);
			return WithBadge(text, source);
		}
	}

	public string ArchitectureText => WithBadge(TextOrNa(_gpu.Architecture), _gpu.ArchitectureSource);

	public string ProcessText
	{
		get
		{
			if (!_gpu.ProcessNm.HasValue)
			{
				return "N/A";
			}
			return WithBadge(_gpu.ProcessNm.Value.ToString(Ci) + " nm", _gpu.ProcessNmSource);
		}
	}

	public string ShaderUnitsText
	{
		get
		{
			if (!_gpu.CudaCoresCount.HasValue)
			{
				return "N/A";
			}
			return WithBadge(_gpu.CudaCoresCount.Value.ToString("N0", Ci) + " " + ShaderUnitLabel(), _gpu.CudaCoresCountSource);
		}
	}

	public string RayTracingText
	{
		get
		{
			if (!_gpu.RayTracingCoresCount.HasValue)
			{
				return "N/A";
			}
			int value = _gpu.RayTracingCoresCount.Value;
			return WithBadge((value <= 0) ? "None" : (value.ToString("N0", Ci) + " " + RayTracingLabel()), _gpu.RayTracingCoresCountSource);
		}
	}

	public string TensorText
	{
		get
		{
			if (!_gpu.TensorCoresCount.HasValue)
			{
				return "N/A";
			}
			int value = _gpu.TensorCoresCount.Value;
			if (value <= 0)
			{
				return WithBadge("None", _gpu.TensorCoresCountSource);
			}
			string text = value.ToString("N0", Ci) + " " + TensorLabel();
			if (_gpu.TensorCoreGen.HasValue)
			{
				text = text + " (Gen " + _gpu.TensorCoreGen.Value.ToString(Ci) + ")";
			}
			return WithBadge(text, _gpu.TensorCoresCountSource);
		}
	}

	public string AiTopsText
	{
		get
		{
			if (!_gpu.EstimatedInt8DenseTops.HasValue)
			{
				return "N/A";
			}
			return WithBadge(string.Format(Ci, "~{0:0.#} TOPS INT8 (dense, est.)", _gpu.EstimatedInt8DenseTops.Value), _gpu.EstimatedInt8DenseTopsSource);
		}
	}

	public string BusWidthText
	{
		get
		{
			if (!_gpu.BusWidthBits.HasValue)
			{
				return "N/A";
			}
			return WithBadge(_gpu.BusWidthBits.Value.ToString(Ci) + "-bit", _gpu.BusWidthBitsSource);
		}
	}

	public string BandwidthText
	{
		get
		{
			if (!_gpu.BandwidthGbps.HasValue)
			{
				return "N/A";
			}
			return WithBadge(string.Format(Ci, "{0:0.#} GB/s", _gpu.BandwidthGbps.Value), _gpu.BandwidthGbpsSource);
		}
	}

	public string MemoryTypeText => WithBadge(TextOrNa(_gpu.MemoryType), _gpu.MemoryTypeSource);

	public string PcieText
	{
		get
		{
			bool flag = !string.IsNullOrEmpty(_gpu.PcieLinkCurrent);
			bool flag2 = !string.IsNullOrEmpty(_gpu.PcieLinkMax);
			if (!flag && !flag2)
			{
				return "N/A";
			}
			string text;
			DataSource source;
			if ((flag & flag2) && !string.Equals(_gpu.PcieLinkCurrent, _gpu.PcieLinkMax, StringComparison.OrdinalIgnoreCase))
			{
				text = _gpu.PcieLinkCurrent + " (max " + _gpu.PcieLinkMax + ")";
				source = _gpu.PcieLinkCurrentSource;
			}
			else if (flag)
			{
				text = _gpu.PcieLinkCurrent;
				source = _gpu.PcieLinkCurrentSource;
			}
			else
			{
				text = "max " + _gpu.PcieLinkMax;
				source = _gpu.PcieLinkMaxSource;
			}
			return WithBadge(text, source);
		}
	}

	public string ComputeCapabilityText => WithBadge(TextOrNa(_gpu.CudaComputeCapability), _gpu.CudaComputeCapabilitySource);

	public string DirectMlText => WithBadge(TextOrNa(_gpu.DirectMlStatus), _gpu.DirectMlStatusSource);

	public bool HasReferenceGuess
	{
		get
		{
			try
			{
				string[] array = new string[11]
				{
					ArchitectureText, ProcessText, ShaderUnitsText, RayTracingText, TensorText, AiTopsText, BusWidthText, BandwidthText, MemoryTypeText, PcieText,
					ComputeCapabilityText
				};
				foreach (string text in array)
				{
					if (text != null && text.IndexOf("Phỏng đoán", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						return true;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("GpuTabViewModel.Catch", ex);
			}
			return false;
		}
	}

	public string GuessTitleText => GuessNotice.Title(GuessContext.Gpu);

	public string GuessNoteText => GuessNotice.Note(GuessContext.Gpu);

	public bool IsEstimateOnly => false;

	public string ReferenceNote
	{
		get
		{
			try
			{
				GpuSpecRecord gpuSpecRecord = GpuSpecsDb.FindSpecs(_gpu.VendorId, _gpu.DeviceId, _gpu.Name);
				return (gpuSpecRecord == null || string.IsNullOrEmpty(gpuSpecRecord.Notes)) ? string.Empty : gpuSpecRecord.Notes;
			}
			catch (Exception)
			{
				return string.Empty;
			}
		}
	}

	public string VramMakerText
	{
		get
		{
			string text = ((_gpu.VendorId == 4318) ? NvApiInfo.SingleRamMaker() : "");
			if (text.Length > 0)
			{
				return text + "   (driver NVIDIA báo)";
			}
			string text2 = _gpu.Name ?? "";
			if (text2.Length < 3 || !_gpu.IsDedicatedGpu)
			{
				return "N/A";
			}
			string text3 = Collector.NaLookup(text2, "Hãng chip nhớ VRAM", out var _);
			if (text3 != null)
			{
				return "Phỏng đoán " + text3 + "   (AI tra web - chưa xác thực từ phần cứng)";
			}
			if (!_naReported)
			{
				_naReported = true;
				Collector.NaReport(text2, "Hãng chip nhớ VRAM", "GPU dedicated");
			}
			return "N/A";
		}
	}

	public string BoardPartnerText
	{
		get
		{
			string text = GpuBoardInfo.BoardPartnerText(_gpu.SubSysId, _gpu.VendorId);
			if (text.Length == 0)
			{
				text = GpuBoardInfo.BoardPartnerText(ParseSubSys(_gpu.PnpInstanceId), _gpu.VendorId);
			}
			if (text.Length <= 0)
			{
				return "N/A";
			}
			return text;
		}
	}

	public string VbiosText
	{
		get
		{
			if (_vbios == null)
			{
				_vbios = GpuBoardInfo.ReadVbios(_gpu.PnpInstanceId);
			}
			if (_vbios.Length <= 0)
			{
				return "N/A";
			}
			return _vbios;
		}
	}

	public string DriverText
	{
		get
		{
			if (string.IsNullOrEmpty(_gpu.DriverVersion))
			{
				return "N/A";
			}
			string text = _gpu.DriverVersion;
			if (_gpu.DriverDate.HasValue)
			{
				text = text + " (" + _gpu.DriverDate.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) + ")";
			}
			if (!string.IsNullOrEmpty(_gpu.DriverProvider))
			{
				text = text + " - " + _gpu.DriverProvider;
			}
			return WithBadge(text, _gpu.DriverVersionSource);
		}
	}

	public string DirectXText
	{
		get
		{
			bool flag = !string.IsNullOrEmpty(_gpu.DirectXVersion);
			bool flag2 = !string.IsNullOrEmpty(_gpu.DirectXFeatureLevel);
			if (!flag && !flag2)
			{
				return "N/A";
			}
			string text = (flag ? _gpu.DirectXVersion : "DirectX");
			if (flag2)
			{
				text = text + " (Feature Level " + _gpu.DirectXFeatureLevel + ")";
			}
			DataSource source = (flag ? _gpu.DirectXVersionSource : _gpu.DirectXFeatureLevelSource);
			return WithBadge(text, source);
		}
	}

	public string WddmText => WithBadge(TextOrNa(_gpu.WddmVersion), _gpu.WddmVersionSource);

	public string CodecsText => WithBadge(TextOrNa(_gpu.VideoCodecsSupported), _gpu.VideoCodecsSupportedSource);

	public event PropertyChangedEventHandler PropertyChanged;

	public GpuTabViewModel(GpuInfo gpu)
	{
		if (gpu == null)
		{
			throw new ArgumentNullException("gpu");
		}
		_gpu = gpu;
		_dispatcher = ((Application.Current != null) ? Application.Current.Dispatcher : null);
		_gpu.PropertyChanged += OnGpuPropertyChanged;
	}

	public void NotifyLanguageChanged()
	{
		try
		{
			_gpu?.NotifyAll();
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
		}
		catch
		{
		}
	}

	public override string ToString()
	{
		return ShortName ?? "";
	}

	public static string CountText(int count)
	{
		return Math.Max(0, count).ToString(CultureInfo.InvariantCulture) + " GPU";
	}

	public static GpuTabViewModel PickDefault(IEnumerable<GpuTabViewModel> tabs)
	{
		if (tabs == null)
		{
			return null;
		}
		GpuTabViewModel gpuTabViewModel = null;
		GpuTabViewModel gpuTabViewModel2 = null;
		foreach (GpuTabViewModel tab in tabs)
		{
			if (tab == null)
			{
				continue;
			}
			if (gpuTabViewModel == null)
			{
				gpuTabViewModel = tab;
			}
			if (tab.Gpu.IsDedicatedGpu)
			{
				if (!tab.Gpu.IsDriverMissing)
				{
					return tab;
				}
				if (gpuTabViewModel2 == null)
				{
					gpuTabViewModel2 = tab;
				}
			}
		}
		return gpuTabViewModel2 ?? gpuTabViewModel;
	}

	public static string CleanFullName(string fullName)
	{
		if (string.IsNullOrWhiteSpace(fullName))
		{
			return "GPU";
		}
		string input = fullName.Replace("(R)", string.Empty).Replace("(r)", string.Empty).Replace("(TM)", string.Empty)
			.Replace("(tm)", string.Empty)
			.Replace("®", string.Empty)
			.Replace("™", string.Empty);
		input = SpacesRegex.Replace(input, " ").Trim();
		if (input.Length != 0)
		{
			return input;
		}
		return "GPU";
	}

	private string IntegratedMemoryLine()
	{
		bool flag = _gpu.SharedMemoryTotalBytes != 0;
		bool flag2 = _gpu.DedicatedReservedBytes != 0;
		if (!flag && !flag2)
		{
			return string.Empty;
		}
		string text = (flag ? L(FormatGb(_gpu.SharedMemoryTotalBytes) + " dùng chung động", FormatGb(_gpu.SharedMemoryTotalBytes) + " Dynamic Shared") : string.Empty);
		string text2 = (flag2 ? L(FormatGb(_gpu.DedicatedReservedBytes) + " phần cứng giữ riêng", FormatGb(_gpu.DedicatedReservedBytes) + " Hardware Reserved") : string.Empty);
		if (text.Length <= 0 || text2.Length <= 0)
		{
			return text + text2;
		}
		return text + " • " + text2;
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private string ShortMemoryType()
	{
		string text = _gpu.MemoryType ?? string.Empty;
		int num = text.IndexOf('(');
		if (num > 0)
		{
			text = text.Substring(0, num);
		}
		text = text.Trim();
		if (text.Length > 0 && _gpu.MemoryTypeSource == DataSource.DatabaseRef)
		{
			text += " (phỏng đoán)";
		}
		return text;
	}

	public GuessDetail BuildGuessDetail()
	{
		try
		{
			bool isEnglish = LanguageManager.IsEnglish;
			(string, string)[] array = new (string, string)[11]
			{
				(isEnglish ? "Architecture" : "Kiến trúc", ArchitectureText),
				(isEnglish ? "Process node" : "Tiến trình", ProcessText),
				(isEnglish ? "Shader units" : "Số nhân xử lý (Shader)", ShaderUnitsText),
				(isEnglish ? "RT cores" : "Nhân Ray Tracing", RayTracingText),
				(isEnglish ? "Tensor cores" : "Nhân Tensor", TensorText),
				(isEnglish ? "AI performance" : "Hiệu năng AI", AiTopsText),
				(isEnglish ? "Memory bus width" : "Độ rộng bus bộ nhớ", BusWidthText),
				(isEnglish ? "Memory bandwidth" : "Băng thông bộ nhớ", BandwidthText),
				(isEnglish ? "Memory type" : "Loại bộ nhớ", MemoryTypeText),
				(isEnglish ? "PCIe link" : "Kết nối PCIe", PcieText),
				("Compute Capability", ComputeCapabilityText)
			};
			List<string> list = new List<string>();
			string text = null;
			(string, string)[] array2 = array;
			for (int i = 0; i < array2.Length; i++)
			{
				(string, string) tuple = array2[i];
				string item = tuple.Item2;
				if (item != null && item.IndexOf("Phỏng đoán", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					list.Add(tuple.Item1 + ":  " + GuessNotice.StripGuessWord(item));
					(text, _) = tuple;
				}
			}
			if (list.Count == 0)
			{
				return null;
			}
			string text2 = CleanFullName(_gpu.Name);
			GuessDetail guessDetail = GuessNotice.Build(GuessContext.Gpu, (list.Count == 1) ? text : "", string.Join("\n", list), "", SpecSearch.Gpu(text2), text2);
			string referenceNote = ReferenceNote;
			if (!string.IsNullOrWhiteSpace(referenceNote))
			{
				guessDetail.SourceText = guessDetail.SourceText + "\n" + referenceNote.Trim();
			}
			return guessDetail;
		}
		catch (Exception ex)
		{
			Diag.Silent("GpuTabViewModel.BuildGuessDetail", ex);
			return null;
		}
	}

	private static uint ParseSubSys(string pnp)
	{
		Match match = Regex.Match(pnp ?? "", "SUBSYS_([0-9A-F]{8})", RegexOptions.IgnoreCase);
		if (!match.Success)
		{
			return 0u;
		}
		return uint.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
	}

	public static string Badge(DataSource source)
	{
		return source switch
		{
			DataSource.HardwareDirect => "[HW]", 
			DataSource.DriverReport => "[DRV]", 
			DataSource.DatabaseRef => "[REF]", 
			_ => string.Empty, 
		};
	}

	public static string WithBadge(string text, DataSource source)
	{
		if (string.IsNullOrEmpty(text) || string.Equals(text, "N/A", StringComparison.Ordinal))
		{
			return "N/A";
		}
		string text2 = Badge(source);
		if (source == DataSource.DatabaseRef)
		{
			text = "Phỏng đoán " + text;
		}
		if (text2.Length != 0)
		{
			return text + " " + text2;
		}
		return text;
	}

	public static string FormatBytes(ulong bytes)
	{
		if (bytes >= 1073741824)
		{
			return string.Format(Ci, "{0:0.00} GB", (double)bytes / 1073741824.0);
		}
		return string.Format(Ci, "{0:0} MB", (double)bytes / 1048576.0);
	}

	public static string FormatGb(ulong bytes)
	{
		if (bytes >= 1073741824)
		{
			return string.Format(Ci, "{0:0.0} GB", (double)bytes / 1073741824.0);
		}
		return string.Format(Ci, "{0:0} MB", (double)bytes / 1048576.0);
	}

	public static string BuildShortName(string fullName)
	{
		if (string.IsNullOrWhiteSpace(fullName))
		{
			return "GPU";
		}
		string input = fullName.Replace("(R)", string.Empty).Replace("(r)", string.Empty).Replace("(TM)", string.Empty)
			.Replace("(tm)", string.Empty)
			.Replace("®", string.Empty)
			.Replace("™", string.Empty);
		input = SpacesRegex.Replace(input, " ").Trim();
		input = NvidiaPrefixRegex.Replace(input, string.Empty);
		input = AmdPrefixRegex.Replace(input, string.Empty);
		input = MaxQRegex.Replace(input, " Max-Q");
		input = TrailingGpuRegex.Replace(input, string.Empty);
		if (input.StartsWith("Intel", StringComparison.OrdinalIgnoreCase))
		{
			input = IntelGraphicsRegex.Replace(input, string.Empty);
		}
		else if (input.StartsWith("Radeon", StringComparison.OrdinalIgnoreCase))
		{
			input = RadeonGraphicsRegex.Replace(input, string.Empty);
		}
		input = SpacesRegex.Replace(input, " ").Trim();
		if (input.Length == 0)
		{
			return "GPU";
		}
		if (input.Length > 28)
		{
			input = input.Substring(0, 27).TrimEnd() + "…";
		}
		return input;
	}

	private string FormatTelemetry(double? value, DataSource source, string format)
	{
		if (!value.HasValue)
		{
			if (!IsTelemetrySuspended)
			{
				return "N/A";
			}
			return "\ud83d\udca4 Đang ngủ (Tiết kiệm pin)";
		}
		return WithBadge(string.Format(Ci, format, value.Value), source);
	}

	private static string TextOrNa(string s)
	{
		if (!string.IsNullOrWhiteSpace(s))
		{
			return s.Trim();
		}
		return "N/A";
	}

	private static double Clamp(double v, double min, double max)
	{
		if (double.IsNaN(v))
		{
			return min;
		}
		if (!(v < min))
		{
			if (!(v > max))
			{
				return v;
			}
			return max;
		}
		return min;
	}

	private string ShaderUnitLabel()
	{
		if (!string.IsNullOrWhiteSpace(_gpu.ShaderUnitLabel))
		{
			return _gpu.ShaderUnitLabel;
		}
		GpuSpecRecord gpuSpecRecord = GpuSpecsDb.FindByPciId(_gpu.VendorId, _gpu.DeviceId);
		if (gpuSpecRecord != null && !string.IsNullOrEmpty(gpuSpecRecord.ShaderUnitLabel))
		{
			return gpuSpecRecord.ShaderUnitLabel;
		}
		return _gpu.VendorId switch
		{
			4318u => "CUDA Cores", 
			4098u => "Stream Processors", 
			32902u => "EUs", 
			_ => "Shader Units", 
		};
	}

	private string RayTracingLabel()
	{
		return _gpu.VendorId switch
		{
			4098u => "Ray Accelerators", 
			32902u => "RT Units", 
			_ => "RT Cores", 
		};
	}

	private string TensorLabel()
	{
		return _gpu.VendorId switch
		{
			4098u => "AI Accelerators", 
			32902u => "XMX Engines", 
			_ => "Tensor Cores", 
		};
	}

	private static Dictionary<string, string[]> BuildDependencyMap()
	{
		Dictionary<string, string[]> map = new Dictionary<string, string[]>(StringComparer.Ordinal);
		Action<string, string[]> action = (string gpuProp, string[] vmProps) =>
		{
			map[gpuProp] = vmProps;
			map[gpuProp + "Source"] = vmProps;
		};
		action("Name", new string[4] { "ShortName", "TabHeader", "FullName", "SelectorTitle" });
		action("VendorName", new string[1] { "VendorText" });
		action("IsDedicatedGpu", new string[17]
		{
			"TabIcon", "TabHeader", "SelectorTitle", "IsOnboard", "IsDiscrete", "RoleBadgeText", "IsRunning", "IsSleeping", "PowerStatusText", "GpuTypeText",
			"VramSubText", "VramSummaryText", "TemperatureText", "TemperatureSubText", "GraphicsClockText", "ClockSubText", "PowerText"
		});
		action("AdapterLuid", new string[1] { "AdapterLuidText" });
		action("PciIdString", new string[1] { "PciIdText" });
		action("VendorId", new string[6] { "PciIdText", "ShaderUnitsText", "RayTracingText", "TensorText", "ReferenceNote", "HasReferenceGuess" });
		action("DeviceId", new string[6] { "PciIdText", "ShaderUnitsText", "RayTracingText", "TensorText", "ReferenceNote", "HasReferenceGuess" });
		action("SubSysId", new string[1] { "PciIdText" });
		action("GpuLoadPercentage", new string[2] { "LoadPercent", "LoadText" });
		action("DedicatedMemoryUsedBytes", new string[4] { "VramUsagePercent", "VramText", "VramSubText", "VramSummaryText" });
		action("DedicatedMemoryTotalBytes", new string[4] { "VramUsagePercent", "VramText", "VramSubText", "VramSummaryText" });
		action("SharedMemoryTotalBytes", new string[2] { "VramSubText", "VramSummaryText" });
		action("DedicatedReservedBytes", new string[2] { "VramSubText", "VramSummaryText" });
		action("SharedMemoryUsedBytes", new string[1] { "SharedMemoryText" });
		action("GpuTemperatureC", new string[3] { "TemperatureText", "TemperatureLevel", "TemperatureSubText" });
		action("HotspotTemperatureC", new string[2] { "HotspotText", "TemperatureSubText" });
		action("GraphicsClockMhz", new string[2] { "GraphicsClockText", "ClockSubText" });
		action("MemoryClockMhz", new string[2] { "MemoryClockText", "ClockSubText" });
		action("CurrentPowerWatts", new string[1] { "PowerText" });
		action("PowerManagementLimitWatts", new string[1] { "PowerText" });
		action("IsSocShared", new string[2] { "TemperatureText", "TemperatureSubText" });
		action("IsTemperatureEstimated", new string[2] { "TemperatureText", "TemperatureSubText" });
		action("TemperatureProbeDone", new string[2] { "TemperatureText", "TemperatureSubText" });
		action("IsPowerSocPackage", new string[1] { "PowerText" });
		action("ClockRangeText", new string[2] { "GraphicsClockText", "ClockSubText" });
		action("PowerRangeText", new string[1] { "PowerText" });
		action("WddmVersion", new string[1] { "WddmText" });
		action("PowerStateDescription", new string[15]
		{
			"PowerStateText", "IsTelemetrySuspended", "TemperatureText", "HotspotText", "GraphicsClockText", "MemoryClockText", "PowerText", "TemperatureSubText", "ClockSubText", "IsPowerSaving",
			"PowerSavingLabel", "LoadText", "IsRunning", "IsSleeping", "PowerStatusText"
		});
		action("IsPowerSaving", new string[14]
		{
			"IsTelemetrySuspended", "IsPowerSaving", "PowerSavingLabel", "LoadText", "TemperatureText", "HotspotText", "GraphicsClockText", "MemoryClockText", "PowerText", "TemperatureSubText",
			"ClockSubText", "IsRunning", "IsSleeping", "PowerStatusText"
		});
		action("PowerSavingLabel", new string[1] { "PowerSavingLabel" });
		action("StatusText", new string[1] { "StatusText" });
		action("IsDriverMissing", new string[5] { "IsDriverMissing", "DriverMissingLabel", "IsRunning", "IsSleeping", "PowerStatusText" });
		action("DriverMissingLabel", new string[1] { "DriverMissingLabel" });
		action("SpecTierLabel", new string[3] { "SpecTierLabel", "ReferenceNote", "HasReferenceGuess" });
		action("SpecMatchTier", new string[2] { "ReferenceNote", "HasReferenceGuess" });
		action("IsReferenceNominal", new string[1] { "IsReferenceNominal" });
		action("ShaderUnitLabel", new string[1] { "ShaderUnitsText" });
		string[] arg = new string[0];
		string[] array = new string[35]
		{
			"ChipDie", "HasEccSupport", "TgpRange", "PcieInterface", "AiPerformanceTops", "DisplayOutputs", "VulkanVersion", "IsvCertified", "ProcessNodeText", "RtCoreGen",
			"OpenGlVersion", "OpenClVersion", "DirectXApiLevel", "AiFrameworks", "IsWorkstationGpu", "VideoEngineName", "Codename", "TransistorsMillion", "TdpWatts", "ShadersCount",
			"RopsCount", "TmusCount", "Fp32Tflops", "BaseClockMhz", "BoostClockMhz", "ShaderUnitName", "DirectMlAvailable", "AiPciId", "GoogleSearchUrl", "GeminiPrompt",
			"NeedsAiLookup", "PnpInstanceId", "PnpCaption", "ClockRangeText", "SharedMemoryTotalBytes"
		};
		foreach (string text in array)
		{
			if (!map.ContainsKey(text))
			{
				action(text, arg);
			}
		}
		action("Architecture", new string[1] { "ArchitectureText" });
		action("ProcessNm", new string[1] { "ProcessText" });
		action("PcieLinkCurrent", new string[1] { "PcieText" });
		action("PcieLinkMax", new string[1] { "PcieText" });
		action("MemoryType", new string[3] { "MemoryTypeText", "VramSubText", "VramSummaryText" });
		action("BusWidthBits", new string[1] { "BusWidthText" });
		action("BandwidthGbps", new string[1] { "BandwidthText" });
		action("CudaComputeCapability", new string[1] { "ComputeCapabilityText" });
		action("CudaCoresCount", new string[1] { "ShaderUnitsText" });
		action("RayTracingCoresCount", new string[1] { "RayTracingText" });
		action("TensorCoresCount", new string[1] { "TensorText" });
		action("TensorCoreGen", new string[1] { "TensorText" });
		action("EstimatedInt8DenseTops", new string[1] { "AiTopsText" });
		action("DirectMlStatus", new string[1] { "DirectMlText" });
		action("DriverVersion", new string[1] { "DriverText" });
		action("DriverDate", new string[1] { "DriverText" });
		action("DriverProvider", new string[1] { "DriverText" });
		action("DirectXVersion", new string[1] { "DirectXText" });
		action("DirectXFeatureLevel", new string[1] { "DirectXText" });
		action("VideoCodecsSupported", new string[1] { "CodecsText" });
		return map;
	}

	private void OnGpuPropertyChanged(object sender, PropertyChangedEventArgs e)
	{
		if (_disposed)
		{
			return;
		}
		lock (_pendingLock)
		{
			_pending.Add((e == null || e.PropertyName == null) ? string.Empty : e.PropertyName);
			if (_flushScheduled)
			{
				return;
			}
			_flushScheduled = true;
		}
		Dispatcher dispatcher = _dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess())
		{
			Flush();
		}
		else
		{
			dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Flush));
		}
	}

	private void Flush()
	{
		string[] array;
		lock (_pendingLock)
		{
			array = new string[_pending.Count];
			_pending.CopyTo(array);
			_pending.Clear();
			_flushScheduled = false;
		}
		if (_disposed)
		{
			return;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		bool flag = false;
		string[] array2 = array;
		foreach (string text in array2)
		{
			if (!string.IsNullOrEmpty(text) && DependencyMap.TryGetValue(text, out var value))
			{
				string[] array3 = value;
				foreach (string item in array3)
				{
					hashSet.Add(item);
				}
				continue;
			}
			flag = true;
			break;
		}
		IEnumerable<string> enumerable2;
		if (!flag)
		{
			IEnumerable<string> enumerable = hashSet;
			enumerable2 = enumerable;
		}
		else
		{
			IEnumerable<string> enumerable = AllProperties;
			enumerable2 = enumerable;
		}
		IEnumerable<string> enumerable3 = enumerable2;
		PropertyChangedEventHandler propertyChangedEventHandler = PropertyChanged;
		if (propertyChangedEventHandler == null)
		{
			return;
		}
		foreach (string item2 in enumerable3)
		{
			propertyChangedEventHandler(this, new PropertyChangedEventArgs(item2));
		}
	}

	public void Dispose()
	{
		if (!_disposed)
		{
			_disposed = true;
			_gpu.PropertyChanged -= OnGpuPropertyChanged;
		}
	}
}
