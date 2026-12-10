using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services;

public static class GpuVendorTelemetry
{
	public enum Source
	{
		None,
		Nvml,
		Lhm,
		Windows
	}

	public readonly struct Plan(Source load, Source temp, Source clock, Source power, bool thr, bool cpuPkg)
	{
		public readonly Source Load = load;

		public readonly Source Temp = temp;

		public readonly Source Clock = clock;

		public readonly Source Power = power;

		public readonly bool ThrottleReasons = thr;

		public readonly bool TempMayBeCpuPackage = cpuPkg;
	}

	public enum TempFallback
	{
		None,
		Tile,
		CpuPackage
	}

	public const long MinDiscreteDedicatedBytes = 1073741824L;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static bool HasNvml(GpuBurnInCore.GpuVendor v)
	{
		return v == GpuBurnInCore.GpuVendor.Nvidia;
	}

	public static string LhmHardwareType(GpuBurnInCore.GpuVendor v)
	{
		return v switch
		{
			GpuBurnInCore.GpuVendor.Intel => "GpuIntel", 
			GpuBurnInCore.GpuVendor.Amd => "GpuAmd", 
			GpuBurnInCore.GpuVendor.Nvidia => "GpuNvidia", 
			_ => null, 
		};
	}

	public static GpuBurnInCore.GpuVendor VendorFromPciId(uint vendorId)
	{
		switch (vendorId)
		{
		default:
			return GpuBurnInCore.GpuVendor.Unknown;
		case 32902u:
			return GpuBurnInCore.GpuVendor.Intel;
		case 4098u:
		case 4130u:
			return GpuBurnInCore.GpuVendor.Amd;
		case 4318u:
			return GpuBurnInCore.GpuVendor.Nvidia;
		}
	}

	public static Plan PlanFor(GpuBurnInCore.GpuVendor v, bool discrete)
	{
		if (v == GpuBurnInCore.GpuVendor.Nvidia)
		{
			return new Plan(Source.Nvml, Source.Nvml, Source.Nvml, Source.Nvml, thr: true, cpuPkg: false);
		}
		return new Plan(Source.Windows, Source.Lhm, Source.Lhm, Source.Lhm, thr: false, !discrete);
	}

	public static string SourceName(Source s)
	{
		return s switch
		{
			Source.Windows => "Windows", 
			Source.Lhm => "LHM", 
			Source.Nvml => "NVML", 
			_ => "", 
		};
	}

	public static string SourceTag(Source s)
	{
		if (s != Source.None)
		{
			return " · " + SourceName(s);
		}
		return "";
	}

	private static bool Ok(double? v)
	{
		if (v.HasValue && !double.IsNaN(v.Value) && v.Value >= 0.0)
		{
			return v.Value <= 100.0;
		}
		return false;
	}

	public static (double? Value, Source Src) ResolveLoad(GpuBurnInCore.GpuVendor v, double? nvmlUtil, double? lhmLoad, double? winLoad)
	{
		if (v == GpuBurnInCore.GpuVendor.Nvidia)
		{
			if (Ok(nvmlUtil))
			{
				return (Value: nvmlUtil, Src: Source.Nvml);
			}
			if (Ok(lhmLoad))
			{
				return (Value: lhmLoad, Src: Source.Lhm);
			}
			if (Ok(winLoad))
			{
				return (Value: winLoad, Src: Source.Windows);
			}
			return (Value: null, Src: Source.None);
		}
		if (Ok(winLoad))
		{
			return (Value: winLoad, Src: Source.Windows);
		}
		if (Ok(lhmLoad))
		{
			return (Value: lhmLoad, Src: Source.Lhm);
		}
		return (Value: null, Src: Source.None);
	}

	public static (double? Value, Source Src) ResolveVramLoad(GpuBurnInCore.GpuVendor v, double? lhmLoad, double? winLoad)
	{
		return ResolveLoad(v, null, lhmLoad, winLoad);
	}

	public static Source PowerSourceFrom(string s)
	{
		if (!string.Equals(s, "NVML", StringComparison.OrdinalIgnoreCase))
		{
			if (!string.Equals(s, "LHM", StringComparison.OrdinalIgnoreCase))
			{
				return Source.None;
			}
			return Source.Lhm;
		}
		return Source.Nvml;
	}

	public static string PowerTooltip(Source s)
	{
		return s switch
		{
			Source.Nvml => L("Nguồn: NVML (nvmlDeviceGetPowerUsage, trung bình 1 s theo driver). Lúc card nghỉ, số này có thể khác cột power.draw tức thời của nvidia-smi.", "Source: NVML (nvmlDeviceGetPowerUsage, 1 s average per the driver). While the card idles it can differ from nvidia-smi's instantaneous power.draw."), 
			Source.Lhm => L("Nguồn: cảm biến GPU (LHM).", "Source: GPU sensor (LHM)."), 
			_ => L("Không đọc được công suất GPU.", "GPU power not available."), 
		};
	}

	public static string DescribeThrottleHud(GpuBurnInCore.GpuVendor v, ulong? bits)
	{
		if (!HasNvml(v))
		{
			return L("không áp dụng (chỉ card NVIDIA)", "not applicable (NVIDIA only)");
		}
		return GpuBurnInCore.DescribeThrottle(bits);
	}

	public static string ThrottleResultLine(GpuBurnInCore.GpuVendor v, IReadOnlyList<GpuBurnInCore.BurnSample> samples)
	{
		if (HasNvml(v))
		{
			string text = GpuBurnInCore.ThrottleSummary(samples ?? Array.Empty<GpuBurnInCore.BurnSample>());
			return L("Lý do giảm xung (NVML): " + text, "Clock reduction reasons (NVML): " + text);
		}
		return L("Lý do giảm xung: không áp dụng (chỉ card NVIDIA có NVML) · nguồn số liệu: nhiệt / xung / điện từ LHM, tải từ bộ đếm Windows", "Clock reduction reasons: not applicable (NVML is NVIDIA only) · data sources: temperature / clock / power from LHM, load from the Windows counter");
	}

	private static bool OkTemp(double? t)
	{
		if (t.HasValue && !double.IsNaN(t.Value) && t.Value > 0.0)
		{
			return t.Value < 150.0;
		}
		return false;
	}

	public static (double? Value, Source Src) ResolveTemp(GpuBurnInCore.GpuVendor v, double? nvmlOwn, double? nvmlRecent, double? lhm)
	{
		if (HasNvml(v))
		{
			if (OkTemp(nvmlOwn))
			{
				return (Value: nvmlOwn, Src: Source.Nvml);
			}
			if (OkTemp(nvmlRecent))
			{
				return (Value: nvmlRecent, Src: Source.Nvml);
			}
		}
		if (OkTemp(lhm))
		{
			return (Value: lhm, Src: Source.Lhm);
		}
		return (Value: null, Src: Source.None);
	}

	public static bool NvmlRetryDue(long nowMs, long lastFailMs, long retryMs = 30000L)
	{
		if (lastFailMs > 0)
		{
			return nowMs - lastFailMs >= retryMs;
		}
		return true;
	}

	private static bool NamesMatch(string a, string b)
	{
		if (!string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b))
		{
			if (a.IndexOf(b, StringComparison.OrdinalIgnoreCase) < 0)
			{
				return b.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0;
			}
			return true;
		}
		return false;
	}

	public static TempFallback ChooseTempFallback(bool gpuDiscrete, string gpuName, bool tileAvailable, bool tileDiscrete, string tileName)
	{
		if (gpuDiscrete)
		{
			if (!(tileAvailable & tileDiscrete) || !NamesMatch(gpuName, tileName))
			{
				return TempFallback.None;
			}
			return TempFallback.Tile;
		}
		if (!tileAvailable || tileDiscrete)
		{
			return TempFallback.CpuPackage;
		}
		return TempFallback.Tile;
	}

	public static List<GpuBurnInCore.GpuInfo> OrderForPicker(IEnumerable<GpuBurnInCore.GpuInfo> gpus)
	{
		return (from g in gpus ?? Enumerable.Empty<GpuBurnInCore.GpuInfo>()
			where g != null
			orderby g.IsDiscrete descending, (int)g.Tier descending, g.VramBytes descending
			select g).ToList();
	}

	public static int DefaultIndex(IReadOnlyList<GpuBurnInCore.GpuInfo> ordered)
	{
		if (ordered == null || ordered.Count == 0)
		{
			return -1;
		}
		for (int i = 0; i < ordered.Count; i++)
		{
			if (ordered[i] != null && ordered[i].IsDiscrete)
			{
				return i;
			}
		}
		return 0;
	}

	public static int PickVramAdapter(IReadOnlyList<GpuStress.AdapterDesc> adapters)
	{
		if (adapters == null)
		{
			return -1;
		}
		int result = -1;
		long num = 0L;
		for (int i = 0; i < adapters.Count; i++)
		{
			GpuStress.AdapterDesc adapterDesc = adapters[i];
			if (!adapterDesc.IsSoftware && !GpuStress.IsVirtualGpuVendor(adapterDesc.VendorId) && adapterDesc.DedicatedVideoMemory >= 1073741824 && GpuBurnInCore.ClassifyGpu(adapterDesc.Name, VendorFromPciId(adapterDesc.VendorId), adapterDesc.DedicatedVideoMemory, "", "", true).IsDiscrete && adapterDesc.DedicatedVideoMemory > num)
			{
				num = adapterDesc.DedicatedVideoMemory;
				result = i;
			}
		}
		return result;
	}
}
