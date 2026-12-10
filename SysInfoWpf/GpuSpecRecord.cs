using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SysInfoWpf;

public sealed class GpuSpecRecord
{
	private static readonly Regex NmRegex = new Regex("(?<n>\\d+)\\s*nm", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public string CommercialName { get; init; } = "";

	public string Codename { get; init; } = "";

	public string Architecture { get; init; } = "";

	public string ProcessNm { get; init; } = "";

	public int? ProcessNmValue
	{
		get
		{
			if (string.IsNullOrEmpty(ProcessNm))
			{
				return null;
			}
			Match match = NmRegex.Match(ProcessNm);
			if (match.Success && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var result))
			{
				return result;
			}
			return null;
		}
	}

	public double? TransistorsMillion { get; init; }

	public double? TdpWatts { get; init; }

	public string ShaderUnitName { get; init; } = "";

	public int? ShadersCount { get; init; }

	public int? RopsCount { get; init; }

	public int? TmusCount { get; init; }

	public double? Fp32Tflops { get; init; }

	public double? BaseClockMhz { get; init; }

	public double? BoostClockMhz { get; init; }

	public string MemoryType { get; init; } = "";

	public int? BusWidthBits { get; init; }

	public double? BandwidthGbps { get; init; }

	public double? VramGb { get; init; }

	public string? CudaComputeCapability { get; init; }

	public int TensorCores { get; init; }

	public int RtCores { get; init; }

	public double? EstimatedInt8Tops { get; init; }

	public int? CudaCores { get; init; }

	public string ShaderUnitLabel { get; init; } = "CUDA Cores";

	public string? TensorCoreGen { get; init; }

	public string? RtCoreGen { get; init; }

	public int? MemoryBusWidthBits => BusWidthBits;

	public double? TheoreticalBandwidthGbps => BandwidthGbps;

	public bool IsLaptop { get; init; }

	public bool IsApproximate { get; init; }

	public string? Notes { get; init; }

	public bool? EccSupported { get; init; }

	public string? TgpRange { get; init; }

	public string? PcieInterface { get; init; }

	public string? AiTopsText { get; init; }

	public string? DisplayOutputs { get; init; }

	public bool IsWorkstation { get; init; }

	public int MatchTier { get; init; }

	public bool IsFamily { get; init; }

	public bool CountsKnown { get; init; } = true;

	public IReadOnlyList<string> Aliases { get; init; } = new string[0];

	public string Origin { get; init; } = "embedded";

	public GpuSpecRecord()
	{
	}

	private GpuSpecRecord(GpuSpecRecord s)
	{
		CommercialName = s.CommercialName;
		Codename = s.Codename;
		Architecture = s.Architecture;
		ProcessNm = s.ProcessNm;
		TransistorsMillion = s.TransistorsMillion;
		TdpWatts = s.TdpWatts;
		ShaderUnitName = s.ShaderUnitName;
		ShadersCount = s.ShadersCount;
		RopsCount = s.RopsCount;
		TmusCount = s.TmusCount;
		Fp32Tflops = s.Fp32Tflops;
		BaseClockMhz = s.BaseClockMhz;
		BoostClockMhz = s.BoostClockMhz;
		MemoryType = s.MemoryType;
		BusWidthBits = s.BusWidthBits;
		BandwidthGbps = s.BandwidthGbps;
		CudaComputeCapability = s.CudaComputeCapability;
		TensorCores = s.TensorCores;
		RtCores = s.RtCores;
		EstimatedInt8Tops = s.EstimatedInt8Tops;
		CudaCores = s.CudaCores;
		ShaderUnitLabel = s.ShaderUnitLabel;
		TensorCoreGen = s.TensorCoreGen;
		RtCoreGen = s.RtCoreGen;
		IsLaptop = s.IsLaptop;
		IsApproximate = s.IsApproximate;
		Notes = s.Notes;
		Aliases = s.Aliases;
		Origin = s.Origin;
		EccSupported = s.EccSupported;
		TgpRange = s.TgpRange;
		PcieInterface = s.PcieInterface;
		AiTopsText = s.AiTopsText;
		DisplayOutputs = s.DisplayOutputs;
		IsWorkstation = s.IsWorkstation;
		VramGb = s.VramGb;
		MatchTier = s.MatchTier;
		IsFamily = s.IsFamily;
		CountsKnown = s.CountsKnown;
	}

	public GpuSpecRecord AsApproximate(string reason)
	{
		return new GpuSpecRecord(this)
		{
			IsApproximate = true,
			MatchTier = 2,
			Notes = (string.IsNullOrEmpty(Notes) ? reason : (reason + " " + Notes))
		};
	}

	public GpuSpecRecord WithTier(int tier, string? reason)
	{
		return new GpuSpecRecord(this)
		{
			MatchTier = tier,
			IsApproximate = (IsApproximate || tier >= 2),
			Notes = (string.IsNullOrEmpty(reason) ? Notes : (string.IsNullOrEmpty(Notes) ? reason : (reason + " " + Notes)))
		};
	}

	public GpuSpecRecord Extend(string? tgp = null, string? pcie = null, string? aiTops = null, bool? ecc = null, bool? workstation = null, string? display = null, double? vramGb = null, string? rtGen = null)
	{
		return new GpuSpecRecord(this)
		{
			TgpRange = (tgp ?? TgpRange),
			PcieInterface = (pcie ?? PcieInterface),
			AiTopsText = (aiTops ?? AiTopsText),
			EccSupported = (ecc ?? EccSupported),
			IsWorkstation = (workstation ?? IsWorkstation),
			DisplayOutputs = (display ?? DisplayOutputs),
			VramGb = (vramGb ?? VramGb),
			RtCoreGen = (rtGen ?? RtCoreGen)
		};
	}
}
