using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SysInfoWpf;

public class GpuInfo : INotifyPropertyChanged
{
	private static readonly Dictionary<string, string> AliasMap = new Dictionary<string, string>
	{
		{ "TensorCoresCount", "TensorCores" },
		{ "RayTracingCoresCount", "RtCores" },
		{ "TmusCount", "Tmus" },
		{ "RopsCount", "Rops" },
		{ "BaseClockMhz", "BaseClock" },
		{ "BoostClockMhz", "BoostClock" },
		{ "MemoryType", "VramType" },
		{ "BusWidthBits", "MemoryBusWidth" },
		{ "VideoCodecsSupported", "VideoCodecs" }
	};

	private long _adapterLuid;

	private DataSource _adapterLuidSource;

	private string _pciIdString = string.Empty;

	private DataSource _pciIdStringSource;

	private uint _vendorId;

	private DataSource _vendorIdSource;

	private uint _deviceId;

	private DataSource _deviceIdSource;

	private uint _subSysId;

	private DataSource _subSysIdSource;

	private string _name = string.Empty;

	private DataSource _nameSource;

	private string _vendorName = string.Empty;

	private DataSource _vendorNameSource;

	private bool _isDedicatedGpu;

	private DataSource _isDedicatedGpuSource;

	private string _codename = string.Empty;

	private DataSource _codenameSource;

	private string _architecture = string.Empty;

	private DataSource _architectureSource;

	private int? _processNm;

	private DataSource _processNmSource;

	private double? _transistorsMillion;

	private DataSource _transistorsMillionSource;

	private double? _tdpWatts;

	private DataSource _tdpWattsSource;

	private string _shaderUnitName = string.Empty;

	private DataSource _shaderUnitNameSource;

	private int? _shadersCount;

	private DataSource _shadersCountSource;

	private int? _cudaCoresCount;

	private DataSource _cudaCoresCountSource;

	private int? _ropsCount;

	private DataSource _ropsCountSource;

	private int? _tmusCount;

	private DataSource _tmusCountSource;

	private double? _fp32Tflops;

	private DataSource _fp32TflopsSource;

	private double? _baseClockMhz;

	private DataSource _baseClockMhzSource;

	private double? _boostClockMhz;

	private DataSource _boostClockMhzSource;

	private string _memoryType = string.Empty;

	private DataSource _memoryTypeSource;

	private int? _busWidthBits;

	private DataSource _busWidthBitsSource;

	private double? _bandwidthGbps;

	private DataSource _bandwidthGbpsSource;

	private ulong _dedicatedMemoryTotalBytes;

	private DataSource _dedicatedMemoryTotalBytesSource;

	private double _gpuLoadPercentage;

	private DataSource _gpuLoadPercentageSource;

	private ulong _dedicatedMemoryUsedBytes;

	private DataSource _dedicatedMemoryUsedBytesSource;

	private ulong _sharedMemoryUsedBytes;

	private DataSource _sharedMemoryUsedBytesSource;

	private double? _gpuTemperatureC;

	private DataSource _gpuTemperatureCSource;

	private bool _isTemperatureEstimated;

	private bool _temperatureProbeDone;

	private double? _hotspotTemperatureC;

	private DataSource _hotspotTemperatureCSource;

	private double? _graphicsClockMhz;

	private DataSource _graphicsClockMhzSource;

	private double? _memoryClockMhz;

	private DataSource _memoryClockMhzSource;

	private string _throttleText = "";

	private double? _currentPowerWatts;

	private DataSource _currentPowerWattsSource;

	private double? _powerManagementLimitWatts;

	private DataSource _powerManagementLimitWattsSource;

	private string _powerStateDescription = string.Empty;

	private DataSource _powerStateDescriptionSource;

	private string _pcieLinkCurrent = string.Empty;

	private DataSource _pcieLinkCurrentSource;

	private string _pcieLinkMax = string.Empty;

	private DataSource _pcieLinkMaxSource;

	private string _cudaComputeCapability = string.Empty;

	private DataSource _cudaComputeCapabilitySource;

	private int? _rayTracingCoresCount;

	private DataSource _rayTracingCoresCountSource;

	private int? _tensorCoresCount;

	private DataSource _tensorCoresCountSource;

	private int? _tensorCoreGen;

	private DataSource _tensorCoreGenSource;

	private double? _estimatedInt8DenseTops;

	private DataSource _estimatedInt8DenseTopsSource;

	private string _directMlStatus = string.Empty;

	private DataSource _directMlStatusSource;

	private string _driverVersion = string.Empty;

	private DataSource _driverVersionSource;

	private DateTime? _driverDate;

	private DataSource _driverDateSource;

	private string _driverProvider = string.Empty;

	private DataSource _driverProviderSource;

	private string _directXVersion = string.Empty;

	private DataSource _directXVersionSource;

	private string _directXFeatureLevel = string.Empty;

	private DataSource _directXFeatureLevelSource;

	private string _videoCodecsSupported = string.Empty;

	private DataSource _videoCodecsSupportedSource;

	private string _wddmVersion = string.Empty;

	private DataSource _wddmVersionSource;

	private string _videoEngineName = string.Empty;

	private DataSource _videoEngineNameSource;

	private ulong _sharedMemoryTotalBytes;

	private DataSource _sharedMemoryTotalBytesSource;

	private ulong _dedicatedReservedBytes;

	private DataSource _dedicatedReservedBytesSource;

	private bool _directMlAvailable;

	private DataSource _directMlAvailableSource;

	private bool _isSocShared;

	private bool _isPowerSocPackage;

	private string _clockRangeText = string.Empty;

	private DataSource _clockRangeTextSource;

	private string _powerRangeText = string.Empty;

	private DataSource _powerRangeTextSource;

	private bool _isDriverMissing;

	private string _driverMissingLabel = string.Empty;

	private string _statusText = string.Empty;

	private string _pnpInstanceId = string.Empty;

	private string _pnpCaption = string.Empty;

	private bool _needsAiLookup;

	private string _aiPciId = string.Empty;

	private string _googleSearchUrl = string.Empty;

	private string _geminiPrompt = string.Empty;

	private string _chipDie = string.Empty;

	private DataSource _chipDieSource;

	private string _hasEccSupport = string.Empty;

	private DataSource _hasEccSupportSource;

	private string _tgpRange = string.Empty;

	private DataSource _tgpRangeSource;

	private string _pcieInterface = string.Empty;

	private DataSource _pcieInterfaceSource;

	private string _aiPerformanceTops = string.Empty;

	private DataSource _aiPerformanceTopsSource;

	private string _displayOutputs = string.Empty;

	private DataSource _displayOutputsSource;

	private string _vulkanVersion = string.Empty;

	private DataSource _vulkanVersionSource;

	private string _isvCertified = string.Empty;

	private DataSource _isvCertifiedSource;

	private int _specMatchTier;

	private string _specTierLabel = string.Empty;

	private bool _isReferenceNominal;

	private bool _isWorkstationGpu;

	private string _processNodeText = string.Empty;

	private DataSource _processNodeTextSource;

	private string _shaderUnitLabel = string.Empty;

	private int? _rtCoreGen;

	private DataSource _rtCoreGenSource;

	private string _openGlVersion = string.Empty;

	private DataSource _openGlVersionSource;

	private string _openClVersion = string.Empty;

	private DataSource _openClVersionSource;

	private string _directXApiLevel = string.Empty;

	private DataSource _directXApiLevelSource;

	private string _aiFrameworks = string.Empty;

	private DataSource _aiFrameworksSource;

	private bool _isPowerSaving;

	private string _powerSavingLabel = string.Empty;

	public long AdapterLuid
	{
		get
		{
			return _adapterLuid;
		}
		set
		{
			Set(ref _adapterLuid, value, "AdapterLuid");
		}
	}

	public DataSource AdapterLuidSource
	{
		get
		{
			return _adapterLuidSource;
		}
		set
		{
			Set(ref _adapterLuidSource, value, "AdapterLuidSource");
		}
	}

	public string PciIdString
	{
		get
		{
			return _pciIdString;
		}
		set
		{
			Set(ref _pciIdString, value, "PciIdString");
		}
	}

	public DataSource PciIdStringSource
	{
		get
		{
			return _pciIdStringSource;
		}
		set
		{
			Set(ref _pciIdStringSource, value, "PciIdStringSource");
		}
	}

	public uint VendorId
	{
		get
		{
			return _vendorId;
		}
		set
		{
			Set(ref _vendorId, value, "VendorId");
		}
	}

	public DataSource VendorIdSource
	{
		get
		{
			return _vendorIdSource;
		}
		set
		{
			Set(ref _vendorIdSource, value, "VendorIdSource");
		}
	}

	public uint DeviceId
	{
		get
		{
			return _deviceId;
		}
		set
		{
			Set(ref _deviceId, value, "DeviceId");
		}
	}

	public DataSource DeviceIdSource
	{
		get
		{
			return _deviceIdSource;
		}
		set
		{
			Set(ref _deviceIdSource, value, "DeviceIdSource");
		}
	}

	public uint SubSysId
	{
		get
		{
			return _subSysId;
		}
		set
		{
			Set(ref _subSysId, value, "SubSysId");
		}
	}

	public DataSource SubSysIdSource
	{
		get
		{
			return _subSysIdSource;
		}
		set
		{
			Set(ref _subSysIdSource, value, "SubSysIdSource");
		}
	}

	public string Name
	{
		get
		{
			return _name;
		}
		set
		{
			Set(ref _name, value, "Name");
		}
	}

	public DataSource NameSource
	{
		get
		{
			return _nameSource;
		}
		set
		{
			Set(ref _nameSource, value, "NameSource");
		}
	}

	public string VendorName
	{
		get
		{
			return _vendorName;
		}
		set
		{
			Set(ref _vendorName, value, "VendorName");
		}
	}

	public DataSource VendorNameSource
	{
		get
		{
			return _vendorNameSource;
		}
		set
		{
			Set(ref _vendorNameSource, value, "VendorNameSource");
		}
	}

	public bool IsDedicatedGpu
	{
		get
		{
			return _isDedicatedGpu;
		}
		set
		{
			Set(ref _isDedicatedGpu, value, "IsDedicatedGpu");
		}
	}

	public DataSource IsDedicatedGpuSource
	{
		get
		{
			return _isDedicatedGpuSource;
		}
		set
		{
			Set(ref _isDedicatedGpuSource, value, "IsDedicatedGpuSource");
		}
	}

	public string Codename
	{
		get
		{
			return _codename;
		}
		set
		{
			Set(ref _codename, value, "Codename");
		}
	}

	public DataSource CodenameSource
	{
		get
		{
			return _codenameSource;
		}
		set
		{
			Set(ref _codenameSource, value, "CodenameSource");
		}
	}

	public string Architecture
	{
		get
		{
			return _architecture;
		}
		set
		{
			Set(ref _architecture, value, "Architecture");
		}
	}

	public DataSource ArchitectureSource
	{
		get
		{
			return _architectureSource;
		}
		set
		{
			Set(ref _architectureSource, value, "ArchitectureSource");
		}
	}

	public int? ProcessNm
	{
		get
		{
			return _processNm;
		}
		set
		{
			Set(ref _processNm, value, "ProcessNm");
		}
	}

	public DataSource ProcessNmSource
	{
		get
		{
			return _processNmSource;
		}
		set
		{
			Set(ref _processNmSource, value, "ProcessNmSource");
		}
	}

	public double? TransistorsMillion
	{
		get
		{
			return _transistorsMillion;
		}
		set
		{
			Set(ref _transistorsMillion, value, "TransistorsMillion");
		}
	}

	public DataSource TransistorsMillionSource
	{
		get
		{
			return _transistorsMillionSource;
		}
		set
		{
			Set(ref _transistorsMillionSource, value, "TransistorsMillionSource");
		}
	}

	public double? TdpWatts
	{
		get
		{
			return _tdpWatts;
		}
		set
		{
			Set(ref _tdpWatts, value, "TdpWatts");
		}
	}

	public DataSource TdpWattsSource
	{
		get
		{
			return _tdpWattsSource;
		}
		set
		{
			Set(ref _tdpWattsSource, value, "TdpWattsSource");
		}
	}

	public string ShaderUnitName
	{
		get
		{
			return _shaderUnitName;
		}
		set
		{
			Set(ref _shaderUnitName, value, "ShaderUnitName");
		}
	}

	public DataSource ShaderUnitNameSource
	{
		get
		{
			return _shaderUnitNameSource;
		}
		set
		{
			Set(ref _shaderUnitNameSource, value, "ShaderUnitNameSource");
		}
	}

	public int? ShadersCount
	{
		get
		{
			return _shadersCount;
		}
		set
		{
			Set(ref _shadersCount, value, "ShadersCount");
		}
	}

	public DataSource ShadersCountSource
	{
		get
		{
			return _shadersCountSource;
		}
		set
		{
			Set(ref _shadersCountSource, value, "ShadersCountSource");
		}
	}

	public int? CudaCoresCount
	{
		get
		{
			return _cudaCoresCount;
		}
		set
		{
			Set(ref _cudaCoresCount, value, "CudaCoresCount");
		}
	}

	public DataSource CudaCoresCountSource
	{
		get
		{
			return _cudaCoresCountSource;
		}
		set
		{
			Set(ref _cudaCoresCountSource, value, "CudaCoresCountSource");
		}
	}

	public int? RopsCount
	{
		get
		{
			return _ropsCount;
		}
		set
		{
			Set(ref _ropsCount, value, "RopsCount");
		}
	}

	public DataSource RopsCountSource
	{
		get
		{
			return _ropsCountSource;
		}
		set
		{
			Set(ref _ropsCountSource, value, "RopsCountSource");
		}
	}

	public int? TmusCount
	{
		get
		{
			return _tmusCount;
		}
		set
		{
			Set(ref _tmusCount, value, "TmusCount");
		}
	}

	public DataSource TmusCountSource
	{
		get
		{
			return _tmusCountSource;
		}
		set
		{
			Set(ref _tmusCountSource, value, "TmusCountSource");
		}
	}

	public double? Fp32Tflops
	{
		get
		{
			return _fp32Tflops;
		}
		set
		{
			Set(ref _fp32Tflops, value, "Fp32Tflops");
		}
	}

	public DataSource Fp32TflopsSource
	{
		get
		{
			return _fp32TflopsSource;
		}
		set
		{
			Set(ref _fp32TflopsSource, value, "Fp32TflopsSource");
		}
	}

	public double? BaseClockMhz
	{
		get
		{
			return _baseClockMhz;
		}
		set
		{
			Set(ref _baseClockMhz, value, "BaseClockMhz");
		}
	}

	public DataSource BaseClockMhzSource
	{
		get
		{
			return _baseClockMhzSource;
		}
		set
		{
			Set(ref _baseClockMhzSource, value, "BaseClockMhzSource");
		}
	}

	public double? BoostClockMhz
	{
		get
		{
			return _boostClockMhz;
		}
		set
		{
			Set(ref _boostClockMhz, value, "BoostClockMhz");
		}
	}

	public DataSource BoostClockMhzSource
	{
		get
		{
			return _boostClockMhzSource;
		}
		set
		{
			Set(ref _boostClockMhzSource, value, "BoostClockMhzSource");
		}
	}

	public string MemoryType
	{
		get
		{
			return _memoryType;
		}
		set
		{
			Set(ref _memoryType, value, "MemoryType");
		}
	}

	public DataSource MemoryTypeSource
	{
		get
		{
			return _memoryTypeSource;
		}
		set
		{
			Set(ref _memoryTypeSource, value, "MemoryTypeSource");
		}
	}

	public int? BusWidthBits
	{
		get
		{
			return _busWidthBits;
		}
		set
		{
			Set(ref _busWidthBits, value, "BusWidthBits");
		}
	}

	public DataSource BusWidthBitsSource
	{
		get
		{
			return _busWidthBitsSource;
		}
		set
		{
			Set(ref _busWidthBitsSource, value, "BusWidthBitsSource");
		}
	}

	public double? BandwidthGbps
	{
		get
		{
			return _bandwidthGbps;
		}
		set
		{
			Set(ref _bandwidthGbps, value, "BandwidthGbps");
		}
	}

	public DataSource BandwidthGbpsSource
	{
		get
		{
			return _bandwidthGbpsSource;
		}
		set
		{
			Set(ref _bandwidthGbpsSource, value, "BandwidthGbpsSource");
		}
	}

	public ulong DedicatedMemoryTotalBytes
	{
		get
		{
			return _dedicatedMemoryTotalBytes;
		}
		set
		{
			Set(ref _dedicatedMemoryTotalBytes, value, "DedicatedMemoryTotalBytes");
		}
	}

	public DataSource DedicatedMemoryTotalBytesSource
	{
		get
		{
			return _dedicatedMemoryTotalBytesSource;
		}
		set
		{
			Set(ref _dedicatedMemoryTotalBytesSource, value, "DedicatedMemoryTotalBytesSource");
		}
	}

	public double GpuLoadPercentage
	{
		get
		{
			return _gpuLoadPercentage;
		}
		set
		{
			Set(ref _gpuLoadPercentage, value, "GpuLoadPercentage");
		}
	}

	public DataSource GpuLoadPercentageSource
	{
		get
		{
			return _gpuLoadPercentageSource;
		}
		set
		{
			Set(ref _gpuLoadPercentageSource, value, "GpuLoadPercentageSource");
		}
	}

	public ulong DedicatedMemoryUsedBytes
	{
		get
		{
			return _dedicatedMemoryUsedBytes;
		}
		set
		{
			Set(ref _dedicatedMemoryUsedBytes, value, "DedicatedMemoryUsedBytes");
		}
	}

	public DataSource DedicatedMemoryUsedBytesSource
	{
		get
		{
			return _dedicatedMemoryUsedBytesSource;
		}
		set
		{
			Set(ref _dedicatedMemoryUsedBytesSource, value, "DedicatedMemoryUsedBytesSource");
		}
	}

	public ulong SharedMemoryUsedBytes
	{
		get
		{
			return _sharedMemoryUsedBytes;
		}
		set
		{
			Set(ref _sharedMemoryUsedBytes, value, "SharedMemoryUsedBytes");
		}
	}

	public DataSource SharedMemoryUsedBytesSource
	{
		get
		{
			return _sharedMemoryUsedBytesSource;
		}
		set
		{
			Set(ref _sharedMemoryUsedBytesSource, value, "SharedMemoryUsedBytesSource");
		}
	}

	public double? GpuTemperatureC
	{
		get
		{
			return _gpuTemperatureC;
		}
		set
		{
			Set(ref _gpuTemperatureC, value, "GpuTemperatureC");
		}
	}

	public DataSource GpuTemperatureCSource
	{
		get
		{
			return _gpuTemperatureCSource;
		}
		set
		{
			Set(ref _gpuTemperatureCSource, value, "GpuTemperatureCSource");
		}
	}

	public bool IsTemperatureEstimated
	{
		get
		{
			return _isTemperatureEstimated;
		}
		set
		{
			Set(ref _isTemperatureEstimated, value, "IsTemperatureEstimated");
		}
	}

	public bool TemperatureProbeDone
	{
		get
		{
			return _temperatureProbeDone;
		}
		set
		{
			Set(ref _temperatureProbeDone, value, "TemperatureProbeDone");
		}
	}

	public double? HotspotTemperatureC
	{
		get
		{
			return _hotspotTemperatureC;
		}
		set
		{
			Set(ref _hotspotTemperatureC, value, "HotspotTemperatureC");
		}
	}

	public DataSource HotspotTemperatureCSource
	{
		get
		{
			return _hotspotTemperatureCSource;
		}
		set
		{
			Set(ref _hotspotTemperatureCSource, value, "HotspotTemperatureCSource");
		}
	}

	public double? GraphicsClockMhz
	{
		get
		{
			return _graphicsClockMhz;
		}
		set
		{
			Set(ref _graphicsClockMhz, value, "GraphicsClockMhz");
		}
	}

	public DataSource GraphicsClockMhzSource
	{
		get
		{
			return _graphicsClockMhzSource;
		}
		set
		{
			Set(ref _graphicsClockMhzSource, value, "GraphicsClockMhzSource");
		}
	}

	public double? MemoryClockMhz
	{
		get
		{
			return _memoryClockMhz;
		}
		set
		{
			Set(ref _memoryClockMhz, value, "MemoryClockMhz");
		}
	}

	public DataSource MemoryClockMhzSource
	{
		get
		{
			return _memoryClockMhzSource;
		}
		set
		{
			Set(ref _memoryClockMhzSource, value, "MemoryClockMhzSource");
		}
	}

	public string ThrottleText
	{
		get
		{
			return _throttleText;
		}
		set
		{
			Set(ref _throttleText, value ?? "", "ThrottleText");
		}
	}

	public double? CurrentPowerWatts
	{
		get
		{
			return _currentPowerWatts;
		}
		set
		{
			Set(ref _currentPowerWatts, value, "CurrentPowerWatts");
		}
	}

	public DataSource CurrentPowerWattsSource
	{
		get
		{
			return _currentPowerWattsSource;
		}
		set
		{
			Set(ref _currentPowerWattsSource, value, "CurrentPowerWattsSource");
		}
	}

	public double? PowerManagementLimitWatts
	{
		get
		{
			return _powerManagementLimitWatts;
		}
		set
		{
			Set(ref _powerManagementLimitWatts, value, "PowerManagementLimitWatts");
		}
	}

	public DataSource PowerManagementLimitWattsSource
	{
		get
		{
			return _powerManagementLimitWattsSource;
		}
		set
		{
			Set(ref _powerManagementLimitWattsSource, value, "PowerManagementLimitWattsSource");
		}
	}

	public string PowerStateDescription
	{
		get
		{
			return _powerStateDescription;
		}
		set
		{
			Set(ref _powerStateDescription, value, "PowerStateDescription");
		}
	}

	public DataSource PowerStateDescriptionSource
	{
		get
		{
			return _powerStateDescriptionSource;
		}
		set
		{
			Set(ref _powerStateDescriptionSource, value, "PowerStateDescriptionSource");
		}
	}

	public string PcieLinkCurrent
	{
		get
		{
			return _pcieLinkCurrent;
		}
		set
		{
			Set(ref _pcieLinkCurrent, value, "PcieLinkCurrent");
		}
	}

	public DataSource PcieLinkCurrentSource
	{
		get
		{
			return _pcieLinkCurrentSource;
		}
		set
		{
			Set(ref _pcieLinkCurrentSource, value, "PcieLinkCurrentSource");
		}
	}

	public string PcieLinkMax
	{
		get
		{
			return _pcieLinkMax;
		}
		set
		{
			Set(ref _pcieLinkMax, value, "PcieLinkMax");
		}
	}

	public DataSource PcieLinkMaxSource
	{
		get
		{
			return _pcieLinkMaxSource;
		}
		set
		{
			Set(ref _pcieLinkMaxSource, value, "PcieLinkMaxSource");
		}
	}

	public string CudaComputeCapability
	{
		get
		{
			return _cudaComputeCapability;
		}
		set
		{
			Set(ref _cudaComputeCapability, value, "CudaComputeCapability");
		}
	}

	public DataSource CudaComputeCapabilitySource
	{
		get
		{
			return _cudaComputeCapabilitySource;
		}
		set
		{
			Set(ref _cudaComputeCapabilitySource, value, "CudaComputeCapabilitySource");
		}
	}

	public int? RayTracingCoresCount
	{
		get
		{
			return _rayTracingCoresCount;
		}
		set
		{
			Set(ref _rayTracingCoresCount, value, "RayTracingCoresCount");
		}
	}

	public DataSource RayTracingCoresCountSource
	{
		get
		{
			return _rayTracingCoresCountSource;
		}
		set
		{
			Set(ref _rayTracingCoresCountSource, value, "RayTracingCoresCountSource");
		}
	}

	public int? TensorCoresCount
	{
		get
		{
			return _tensorCoresCount;
		}
		set
		{
			Set(ref _tensorCoresCount, value, "TensorCoresCount");
		}
	}

	public DataSource TensorCoresCountSource
	{
		get
		{
			return _tensorCoresCountSource;
		}
		set
		{
			Set(ref _tensorCoresCountSource, value, "TensorCoresCountSource");
		}
	}

	public int? TensorCoreGen
	{
		get
		{
			return _tensorCoreGen;
		}
		set
		{
			Set(ref _tensorCoreGen, value, "TensorCoreGen");
		}
	}

	public DataSource TensorCoreGenSource
	{
		get
		{
			return _tensorCoreGenSource;
		}
		set
		{
			Set(ref _tensorCoreGenSource, value, "TensorCoreGenSource");
		}
	}

	public double? EstimatedInt8DenseTops
	{
		get
		{
			return _estimatedInt8DenseTops;
		}
		set
		{
			Set(ref _estimatedInt8DenseTops, value, "EstimatedInt8DenseTops");
		}
	}

	public DataSource EstimatedInt8DenseTopsSource
	{
		get
		{
			return _estimatedInt8DenseTopsSource;
		}
		set
		{
			Set(ref _estimatedInt8DenseTopsSource, value, "EstimatedInt8DenseTopsSource");
		}
	}

	public string DirectMlStatus
	{
		get
		{
			return _directMlStatus;
		}
		set
		{
			Set(ref _directMlStatus, value, "DirectMlStatus");
		}
	}

	public DataSource DirectMlStatusSource
	{
		get
		{
			return _directMlStatusSource;
		}
		set
		{
			Set(ref _directMlStatusSource, value, "DirectMlStatusSource");
		}
	}

	public string DriverVersion
	{
		get
		{
			return _driverVersion;
		}
		set
		{
			Set(ref _driverVersion, value, "DriverVersion");
		}
	}

	public DataSource DriverVersionSource
	{
		get
		{
			return _driverVersionSource;
		}
		set
		{
			Set(ref _driverVersionSource, value, "DriverVersionSource");
		}
	}

	public DateTime? DriverDate
	{
		get
		{
			return _driverDate;
		}
		set
		{
			Set(ref _driverDate, value, "DriverDate");
		}
	}

	public DataSource DriverDateSource
	{
		get
		{
			return _driverDateSource;
		}
		set
		{
			Set(ref _driverDateSource, value, "DriverDateSource");
		}
	}

	public string DriverProvider
	{
		get
		{
			return _driverProvider;
		}
		set
		{
			Set(ref _driverProvider, value, "DriverProvider");
		}
	}

	public DataSource DriverProviderSource
	{
		get
		{
			return _driverProviderSource;
		}
		set
		{
			Set(ref _driverProviderSource, value, "DriverProviderSource");
		}
	}

	public string DirectXVersion
	{
		get
		{
			return _directXVersion;
		}
		set
		{
			Set(ref _directXVersion, value, "DirectXVersion");
		}
	}

	public DataSource DirectXVersionSource
	{
		get
		{
			return _directXVersionSource;
		}
		set
		{
			Set(ref _directXVersionSource, value, "DirectXVersionSource");
		}
	}

	public string DirectXFeatureLevel
	{
		get
		{
			return _directXFeatureLevel;
		}
		set
		{
			Set(ref _directXFeatureLevel, value, "DirectXFeatureLevel");
		}
	}

	public DataSource DirectXFeatureLevelSource
	{
		get
		{
			return _directXFeatureLevelSource;
		}
		set
		{
			Set(ref _directXFeatureLevelSource, value, "DirectXFeatureLevelSource");
		}
	}

	public string VideoCodecsSupported
	{
		get
		{
			return _videoCodecsSupported;
		}
		set
		{
			Set(ref _videoCodecsSupported, value, "VideoCodecsSupported");
		}
	}

	public DataSource VideoCodecsSupportedSource
	{
		get
		{
			return _videoCodecsSupportedSource;
		}
		set
		{
			Set(ref _videoCodecsSupportedSource, value, "VideoCodecsSupportedSource");
		}
	}

	public string WddmVersion
	{
		get
		{
			return _wddmVersion;
		}
		set
		{
			Set(ref _wddmVersion, value, "WddmVersion");
		}
	}

	public DataSource WddmVersionSource
	{
		get
		{
			return _wddmVersionSource;
		}
		set
		{
			Set(ref _wddmVersionSource, value, "WddmVersionSource");
		}
	}

	public string VideoEngineName
	{
		get
		{
			return _videoEngineName;
		}
		set
		{
			Set(ref _videoEngineName, value, "VideoEngineName");
		}
	}

	public DataSource VideoEngineNameSource
	{
		get
		{
			return _videoEngineNameSource;
		}
		set
		{
			Set(ref _videoEngineNameSource, value, "VideoEngineNameSource");
		}
	}

	public ulong SharedMemoryTotalBytes
	{
		get
		{
			return _sharedMemoryTotalBytes;
		}
		set
		{
			Set(ref _sharedMemoryTotalBytes, value, "SharedMemoryTotalBytes");
		}
	}

	public DataSource SharedMemoryTotalBytesSource
	{
		get
		{
			return _sharedMemoryTotalBytesSource;
		}
		set
		{
			Set(ref _sharedMemoryTotalBytesSource, value, "SharedMemoryTotalBytesSource");
		}
	}

	public ulong DedicatedReservedBytes
	{
		get
		{
			return _dedicatedReservedBytes;
		}
		set
		{
			Set(ref _dedicatedReservedBytes, value, "DedicatedReservedBytes");
		}
	}

	public DataSource DedicatedReservedBytesSource
	{
		get
		{
			return _dedicatedReservedBytesSource;
		}
		set
		{
			Set(ref _dedicatedReservedBytesSource, value, "DedicatedReservedBytesSource");
		}
	}

	public bool DirectMlAvailable
	{
		get
		{
			return _directMlAvailable;
		}
		set
		{
			Set(ref _directMlAvailable, value, "DirectMlAvailable");
		}
	}

	public DataSource DirectMlAvailableSource
	{
		get
		{
			return _directMlAvailableSource;
		}
		set
		{
			Set(ref _directMlAvailableSource, value, "DirectMlAvailableSource");
		}
	}

	public bool IsSocShared
	{
		get
		{
			return _isSocShared;
		}
		set
		{
			Set(ref _isSocShared, value, "IsSocShared");
		}
	}

	public bool IsPowerSocPackage
	{
		get
		{
			return _isPowerSocPackage;
		}
		set
		{
			Set(ref _isPowerSocPackage, value, "IsPowerSocPackage");
		}
	}

	public string ClockRangeText
	{
		get
		{
			return _clockRangeText;
		}
		set
		{
			Set(ref _clockRangeText, value, "ClockRangeText");
		}
	}

	public DataSource ClockRangeTextSource
	{
		get
		{
			return _clockRangeTextSource;
		}
		set
		{
			Set(ref _clockRangeTextSource, value, "ClockRangeTextSource");
		}
	}

	public string PowerRangeText
	{
		get
		{
			return _powerRangeText;
		}
		set
		{
			Set(ref _powerRangeText, value, "PowerRangeText");
		}
	}

	public DataSource PowerRangeTextSource
	{
		get
		{
			return _powerRangeTextSource;
		}
		set
		{
			Set(ref _powerRangeTextSource, value, "PowerRangeTextSource");
		}
	}

	public bool IsDriverMissing
	{
		get
		{
			return _isDriverMissing;
		}
		set
		{
			Set(ref _isDriverMissing, value, "IsDriverMissing");
		}
	}

	public string DriverMissingLabel
	{
		get
		{
			return _driverMissingLabel;
		}
		set
		{
			Set(ref _driverMissingLabel, value, "DriverMissingLabel");
		}
	}

	public string StatusText
	{
		get
		{
			return _statusText;
		}
		set
		{
			Set(ref _statusText, value ?? string.Empty, "StatusText");
		}
	}

	public string PnpInstanceId
	{
		get
		{
			return _pnpInstanceId;
		}
		set
		{
			Set(ref _pnpInstanceId, value, "PnpInstanceId");
		}
	}

	public string PnpCaption
	{
		get
		{
			return _pnpCaption;
		}
		set
		{
			Set(ref _pnpCaption, value, "PnpCaption");
		}
	}

	public bool NeedsAiLookup
	{
		get
		{
			return _needsAiLookup;
		}
		set
		{
			Set(ref _needsAiLookup, value, "NeedsAiLookup");
		}
	}

	public string AiPciId
	{
		get
		{
			return _aiPciId;
		}
		set
		{
			Set(ref _aiPciId, value, "AiPciId");
		}
	}

	public string GoogleSearchUrl
	{
		get
		{
			return _googleSearchUrl;
		}
		set
		{
			Set(ref _googleSearchUrl, value, "GoogleSearchUrl");
		}
	}

	public string GeminiPrompt
	{
		get
		{
			return _geminiPrompt;
		}
		set
		{
			Set(ref _geminiPrompt, value, "GeminiPrompt");
		}
	}

	public string ChipDie
	{
		get
		{
			return _chipDie;
		}
		set
		{
			Set(ref _chipDie, value, "ChipDie");
		}
	}

	public DataSource ChipDieSource
	{
		get
		{
			return _chipDieSource;
		}
		set
		{
			Set(ref _chipDieSource, value, "ChipDieSource");
		}
	}

	public int? TensorCores
	{
		get
		{
			return TensorCoresCount;
		}
		set
		{
			TensorCoresCount = value;
		}
	}

	public DataSource TensorCoresSource
	{
		get
		{
			return TensorCoresCountSource;
		}
		set
		{
			TensorCoresCountSource = value;
		}
	}

	public int? RtCores
	{
		get
		{
			return RayTracingCoresCount;
		}
		set
		{
			RayTracingCoresCount = value;
		}
	}

	public DataSource RtCoresSource
	{
		get
		{
			return RayTracingCoresCountSource;
		}
		set
		{
			RayTracingCoresCountSource = value;
		}
	}

	public int? Tmus
	{
		get
		{
			return TmusCount;
		}
		set
		{
			TmusCount = value;
		}
	}

	public DataSource TmusSource
	{
		get
		{
			return TmusCountSource;
		}
		set
		{
			TmusCountSource = value;
		}
	}

	public int? Rops
	{
		get
		{
			return RopsCount;
		}
		set
		{
			RopsCount = value;
		}
	}

	public DataSource RopsSource
	{
		get
		{
			return RopsCountSource;
		}
		set
		{
			RopsCountSource = value;
		}
	}

	public double? BaseClock
	{
		get
		{
			return BaseClockMhz;
		}
		set
		{
			BaseClockMhz = value;
		}
	}

	public DataSource BaseClockSource
	{
		get
		{
			return BaseClockMhzSource;
		}
		set
		{
			BaseClockMhzSource = value;
		}
	}

	public double? BoostClock
	{
		get
		{
			return BoostClockMhz;
		}
		set
		{
			BoostClockMhz = value;
		}
	}

	public DataSource BoostClockSource
	{
		get
		{
			return BoostClockMhzSource;
		}
		set
		{
			BoostClockMhzSource = value;
		}
	}

	public string VramType
	{
		get
		{
			return MemoryType;
		}
		set
		{
			MemoryType = value;
		}
	}

	public DataSource VramTypeSource
	{
		get
		{
			return MemoryTypeSource;
		}
		set
		{
			MemoryTypeSource = value;
		}
	}

	public int? MemoryBusWidth
	{
		get
		{
			return BusWidthBits;
		}
		set
		{
			BusWidthBits = value;
		}
	}

	public DataSource MemoryBusWidthSource
	{
		get
		{
			return BusWidthBitsSource;
		}
		set
		{
			BusWidthBitsSource = value;
		}
	}

	public string HasEccSupport
	{
		get
		{
			return _hasEccSupport;
		}
		set
		{
			Set(ref _hasEccSupport, value, "HasEccSupport");
		}
	}

	public DataSource HasEccSupportSource
	{
		get
		{
			return _hasEccSupportSource;
		}
		set
		{
			Set(ref _hasEccSupportSource, value, "HasEccSupportSource");
		}
	}

	public string TgpRange
	{
		get
		{
			return _tgpRange;
		}
		set
		{
			Set(ref _tgpRange, value, "TgpRange");
		}
	}

	public DataSource TgpRangeSource
	{
		get
		{
			return _tgpRangeSource;
		}
		set
		{
			Set(ref _tgpRangeSource, value, "TgpRangeSource");
		}
	}

	public string PcieInterface
	{
		get
		{
			return _pcieInterface;
		}
		set
		{
			Set(ref _pcieInterface, value, "PcieInterface");
		}
	}

	public DataSource PcieInterfaceSource
	{
		get
		{
			return _pcieInterfaceSource;
		}
		set
		{
			Set(ref _pcieInterfaceSource, value, "PcieInterfaceSource");
		}
	}

	public string AiPerformanceTops
	{
		get
		{
			return _aiPerformanceTops;
		}
		set
		{
			Set(ref _aiPerformanceTops, value, "AiPerformanceTops");
		}
	}

	public DataSource AiPerformanceTopsSource
	{
		get
		{
			return _aiPerformanceTopsSource;
		}
		set
		{
			Set(ref _aiPerformanceTopsSource, value, "AiPerformanceTopsSource");
		}
	}

	public string VideoCodecs
	{
		get
		{
			return VideoCodecsSupported;
		}
		set
		{
			VideoCodecsSupported = value;
		}
	}

	public DataSource VideoCodecsSource
	{
		get
		{
			return VideoCodecsSupportedSource;
		}
		set
		{
			VideoCodecsSupportedSource = value;
		}
	}

	public string DisplayOutputs
	{
		get
		{
			return _displayOutputs;
		}
		set
		{
			Set(ref _displayOutputs, value, "DisplayOutputs");
		}
	}

	public DataSource DisplayOutputsSource
	{
		get
		{
			return _displayOutputsSource;
		}
		set
		{
			Set(ref _displayOutputsSource, value, "DisplayOutputsSource");
		}
	}

	public string VulkanVersion
	{
		get
		{
			return _vulkanVersion;
		}
		set
		{
			Set(ref _vulkanVersion, value, "VulkanVersion");
		}
	}

	public DataSource VulkanVersionSource
	{
		get
		{
			return _vulkanVersionSource;
		}
		set
		{
			Set(ref _vulkanVersionSource, value, "VulkanVersionSource");
		}
	}

	public string IsvCertified
	{
		get
		{
			return _isvCertified;
		}
		set
		{
			Set(ref _isvCertified, value, "IsvCertified");
		}
	}

	public DataSource IsvCertifiedSource
	{
		get
		{
			return _isvCertifiedSource;
		}
		set
		{
			Set(ref _isvCertifiedSource, value, "IsvCertifiedSource");
		}
	}

	public int SpecMatchTier
	{
		get
		{
			return _specMatchTier;
		}
		set
		{
			Set(ref _specMatchTier, value, "SpecMatchTier");
		}
	}

	public string SpecTierLabel
	{
		get
		{
			return _specTierLabel;
		}
		set
		{
			Set(ref _specTierLabel, value, "SpecTierLabel");
		}
	}

	public bool IsReferenceNominal
	{
		get
		{
			return _isReferenceNominal;
		}
		set
		{
			Set(ref _isReferenceNominal, value, "IsReferenceNominal");
		}
	}

	public bool IsWorkstationGpu
	{
		get
		{
			return _isWorkstationGpu;
		}
		set
		{
			Set(ref _isWorkstationGpu, value, "IsWorkstationGpu");
		}
	}

	public string ProcessNodeText
	{
		get
		{
			return _processNodeText;
		}
		set
		{
			Set(ref _processNodeText, value, "ProcessNodeText");
		}
	}

	public DataSource ProcessNodeTextSource
	{
		get
		{
			return _processNodeTextSource;
		}
		set
		{
			Set(ref _processNodeTextSource, value, "ProcessNodeTextSource");
		}
	}

	public string ShaderUnitLabel
	{
		get
		{
			return _shaderUnitLabel;
		}
		set
		{
			Set(ref _shaderUnitLabel, value, "ShaderUnitLabel");
		}
	}

	public int? RtCoreGen
	{
		get
		{
			return _rtCoreGen;
		}
		set
		{
			Set(ref _rtCoreGen, value, "RtCoreGen");
		}
	}

	public DataSource RtCoreGenSource
	{
		get
		{
			return _rtCoreGenSource;
		}
		set
		{
			Set(ref _rtCoreGenSource, value, "RtCoreGenSource");
		}
	}

	public string OpenGlVersion
	{
		get
		{
			return _openGlVersion;
		}
		set
		{
			Set(ref _openGlVersion, value, "OpenGlVersion");
		}
	}

	public DataSource OpenGlVersionSource
	{
		get
		{
			return _openGlVersionSource;
		}
		set
		{
			Set(ref _openGlVersionSource, value, "OpenGlVersionSource");
		}
	}

	public string OpenClVersion
	{
		get
		{
			return _openClVersion;
		}
		set
		{
			Set(ref _openClVersion, value, "OpenClVersion");
		}
	}

	public DataSource OpenClVersionSource
	{
		get
		{
			return _openClVersionSource;
		}
		set
		{
			Set(ref _openClVersionSource, value, "OpenClVersionSource");
		}
	}

	public string DirectXApiLevel
	{
		get
		{
			return _directXApiLevel;
		}
		set
		{
			Set(ref _directXApiLevel, value, "DirectXApiLevel");
		}
	}

	public DataSource DirectXApiLevelSource
	{
		get
		{
			return _directXApiLevelSource;
		}
		set
		{
			Set(ref _directXApiLevelSource, value, "DirectXApiLevelSource");
		}
	}

	public string AiFrameworks
	{
		get
		{
			return _aiFrameworks;
		}
		set
		{
			Set(ref _aiFrameworks, value, "AiFrameworks");
		}
	}

	public DataSource AiFrameworksSource
	{
		get
		{
			return _aiFrameworksSource;
		}
		set
		{
			Set(ref _aiFrameworksSource, value, "AiFrameworksSource");
		}
	}

	public bool IsPowerSaving
	{
		get
		{
			return _isPowerSaving;
		}
		set
		{
			Set(ref _isPowerSaving, value, "IsPowerSaving");
		}
	}

	public string PowerSavingLabel
	{
		get
		{
			return _powerSavingLabel;
		}
		set
		{
			Set(ref _powerSavingLabel, value, "PowerSavingLabel");
		}
	}

	public event PropertyChangedEventHandler PropertyChanged;

	public void NotifyAll()
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
	}

	private bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
	{
		if (EqualityComparer<T>.Default.Equals(field, value))
		{
			return false;
		}
		field = value;
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
		RaiseAliasChanged(name);
		return true;
	}

	private void RaiseAliasChanged(string sourceName)
	{
		if (sourceName != null && AliasMap.TryGetValue(sourceName, out var value))
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(value));
		}
	}
}
