using System;

namespace SysInfoWpf.Services;

public static class Provenance
{
	public static ProvenanceKind KindOf(ProvenanceSource src)
	{
		return src switch
		{
			ProvenanceSource.Measured => ProvenanceKind.Hw, 
			ProvenanceSource.VendorDb => ProvenanceKind.Db, 
			ProvenanceSource.CA05Db => ProvenanceKind.Db, 
			ProvenanceSource.CA05Web => ProvenanceKind.Guess, 
			ProvenanceSource.Guess => ProvenanceKind.Guess, 
			_ => ProvenanceKind.None, 
		};
	}

	public static string Label(ProvenanceSource src, bool english)
	{
		return src switch
		{
			ProvenanceSource.Measured => english ? "Measured on this PC" : "Đo trực tiếp trên máy", 
			ProvenanceSource.Windows => english ? "Reported by Windows" : "Windows báo", 
			ProvenanceSource.VendorDb => english ? "Vendor spec database" : "CSDL thông số hãng", 
			ProvenanceSource.CA05Db => english ? "CA05 database (verified)" : "CSDL CA05 (đã xác thực)", 
			ProvenanceSource.CA05Web => english ? "CA05 web data (estimate)" : "Dữ liệu web CA05 (phỏng đoán)", 
			ProvenanceSource.Guess => english ? "Estimate" : "Phỏng đoán", 
			_ => "", 
		};
	}

	public static ProvenanceKind Kind(ProvenanceSource? key, string source, string tip, bool isGuess)
	{
		if (isGuess)
		{
			return ProvenanceKind.Guess;
		}
		if (key.HasValue && key.Value != ProvenanceSource.None)
		{
			return KindOf(key.Value);
		}
		return KindOf(Infer(source, tip));
	}

	public static ProvenanceKind Kind(string source, string tip, bool isGuess)
	{
		return Kind(null, source, tip, isGuess);
	}

	public static ProvenanceSource Infer(string source, string tip)
	{
		string text = source + " " + tip;
		if (text.Trim().Length == 0)
		{
			return ProvenanceSource.None;
		}
		if (Has(text, "Phỏng đoán", "ước tính", "Gemini"))
		{
			return ProvenanceSource.Guess;
		}
		if (Has(text, "ARK", "AMD Product", "CSDL", "database", "TechPowerUp", "JEP106", "PNP ID", "PCI Subsystem", "theo hãng", "tham chiếu"))
		{
			return ProvenanceSource.VendorDb;
		}
		if (Has(text, "Phần cứng:", "CPUID", "S.M.A.R.T", "SMART", "chip SPD", "NVML", "EDID", "LibreHardwareMonitor", "IOCTL", "GetLogicalProcessorInformation", "DXCore", "MSR", "SMBus"))
		{
			return ProvenanceSource.Measured;
		}
		return ProvenanceSource.None;
	}

	public static bool IsLookedUp(ProvenanceKind kind, bool isEstimateOnly, bool isHyperlink, string effectiveState)
	{
		if ((kind == ProvenanceKind.Db || (kind == ProvenanceKind.Guess && !isEstimateOnly)) && !isHyperlink)
		{
			return !string.Equals(effectiveState, "NA", StringComparison.Ordinal);
		}
		return false;
	}

	private static bool Has(string s, params string[] keys)
	{
		foreach (string value in keys)
		{
			if (s.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return true;
			}
		}
		return false;
	}
}
