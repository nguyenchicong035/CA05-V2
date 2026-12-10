using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.SoftwareCenter;

public static class HwVendorLogic
{
	public const int MaxEntries = 16;

	private static readonly string[] Kinds = new string[3] { "gpu", "cpu", "oem" };

	private static readonly Regex VendorRe = new Regex("^[a-z0-9-]{1,32}$", RegexOptions.CultureInvariant);

	private static readonly (string Token, string Vendor)[] OemTokens = new (string, string)[28]
	{
		("ASUSTeK", "asus"),
		("ASUS", "asus"),
		("Hewlett-Packard", "hp"),
		("Hewlett Packard", "hp"),
		("Dell", "dell"),
		("Alienware", "dell"),
		("LENOVO", "lenovo"),
		("Acer", "acer"),
		("Micro-Star", "msi"),
		("Microsoft Corporation", "microsoft"),
		("Samsung", "samsung"),
		("Gigabyte", "gigabyte"),
		("AORUS", "gigabyte"),
		("Huawei", "huawei"),
		("HONOR", "honor"),
		("Xiaomi", "xiaomi"),
		("Razer", "razer"),
		("Toshiba", "toshiba"),
		("Dynabook", "dynabook"),
		("Fujitsu", "fujitsu"),
		("Panasonic", "panasonic"),
		("LG Electronics", "lg"),
		("Sony", "sony"),
		("VAIO", "vaio"),
		("Apple", "apple"),
		("Framework", "framework"),
		("ASRock", "asrock"),
		("Intel Corporation", "intel")
	};

	private static readonly Dictionary<string, string> Display = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["amd"] = "AMD",
		["nvidia"] = "NVIDIA",
		["intel"] = "Intel",
		["qualcomm"] = "Qualcomm",
		["moorethreads"] = "Moore Threads",
		["asus"] = "ASUS",
		["dell"] = "Dell",
		["hp"] = "HP",
		["lenovo"] = "Lenovo",
		["acer"] = "Acer",
		["msi"] = "MSI",
		["microsoft"] = "Microsoft",
		["samsung"] = "Samsung",
		["gigabyte"] = "Gigabyte",
		["huawei"] = "Huawei",
		["honor"] = "HONOR",
		["xiaomi"] = "Xiaomi",
		["razer"] = "Razer",
		["toshiba"] = "Toshiba",
		["dynabook"] = "Dynabook",
		["fujitsu"] = "Fujitsu",
		["panasonic"] = "Panasonic",
		["lg"] = "LG",
		["sony"] = "Sony",
		["vaio"] = "VAIO",
		["apple"] = "Apple",
		["framework"] = "Framework",
		["asrock"] = "ASRock"
	};

	public static bool TryNormalizeEntry(string raw, out string entry)
	{
		entry = "";
		string text = (raw ?? "").Trim().ToLowerInvariant();
		int num = text.IndexOf(':');
		if (num <= 0 || num != text.LastIndexOf(':'))
		{
			return false;
		}
		string text2 = text.Substring(0, num);
		string text3 = text.Substring(num + 1);
		if (Array.IndexOf(Kinds, text2) < 0 || !VendorRe.IsMatch(text3))
		{
			return false;
		}
		entry = text2 + ":" + text3;
		return true;
	}

	public static List<string> Parse(JsonElement e)
	{
		List<string> list = new List<string>();
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("hw_vendor", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return list;
		}
		foreach (JsonElement item in value.EnumerateArray())
		{
			if (item.ValueKind == JsonValueKind.String && TryNormalizeEntry(item.GetString(), out var entry) && !list.Contains(entry) && list.Count < 16)
			{
				list.Add(entry);
			}
		}
		return list;
	}

	public static List<string> Effective(IReadOnlyList<string> package, IEnumerable<IReadOnlyList<string>> versions)
	{
		if (package != null && package.Count > 0)
		{
			return package.ToList();
		}
		List<IReadOnlyList<string>> list = versions?.ToList() ?? new List<IReadOnlyList<string>>();
		if (list.Count == 0 || list.Any((IReadOnlyList<string> v) => v == null || v.Count == 0))
		{
			return new List<string>();
		}
		return list.SelectMany((IReadOnlyList<string> v) => v).Distinct(StringComparer.Ordinal).Take(16)
			.ToList();
	}

	public static bool Matches(IReadOnlyCollection<string> required, HwFacts facts)
	{
		if (required == null || required.Count == 0 || facts == null || !facts.Known)
		{
			return true;
		}
		foreach (string item in required)
		{
			int num = item.IndexOf(':');
			if (num > 0 && facts.Has(item.Substring(0, num), item.Substring(num + 1)))
			{
				return true;
			}
		}
		return false;
	}

	public static bool Mismatch(IReadOnlyCollection<string> required, HwFacts facts)
	{
		return !Matches(required, facts);
	}

	private static bool Has(string s, string token)
	{
		return s.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
	}

	public static string NormalizeGpu(string name, string adapterCompatibility)
	{
		string text = (adapterCompatibility + " " + name).Trim();
		if (text.Length == 0)
		{
			return "";
		}
		if (Has(text, "NVIDIA"))
		{
			return "nvidia";
		}
		if (Has(text, "Advanced Micro Devices") || Has(text, "AMD") || Has(text, "ATI Technologies") || Has(text, "Radeon"))
		{
			return "amd";
		}
		if (Has(text, "Intel"))
		{
			return "intel";
		}
		if (Has(text, "Qualcomm") || Has(text, "Adreno"))
		{
			return "qualcomm";
		}
		if (Has(text, "Moore Threads"))
		{
			return "moorethreads";
		}
		return "";
	}

	public static string NormalizeCpu(string manufacturer)
	{
		string text = (manufacturer ?? "").Trim();
		if (text.Length == 0)
		{
			return "";
		}
		if (Has(text, "GenuineIntel") || Has(text, "Intel"))
		{
			return "intel";
		}
		if (Has(text, "AuthenticAMD") || Has(text, "AMD") || Has(text, "Advanced Micro Devices"))
		{
			return "amd";
		}
		if (Has(text, "Qualcomm"))
		{
			return "qualcomm";
		}
		return "";
	}

	public static string NormalizeOem(string manufacturer)
	{
		string text = (manufacturer ?? "").Trim();
		if (text.Length == 0 || Has(text, "O.E.M") || Has(text, "System manufacturer") || Has(text, "Default string"))
		{
			return "";
		}
		(string, string)[] oemTokens = OemTokens;
		for (int i = 0; i < oemTokens.Length; i++)
		{
			var (token, result) = oemTokens[i];
			if (Has(text, token))
			{
				return result;
			}
		}
		string text2 = text.ToUpperInvariant();
		if (text2 == "HP" || text2.StartsWith("HP ", StringComparison.Ordinal))
		{
			return "hp";
		}
		if (text2 == "MSI" || text2.StartsWith("MSI ", StringComparison.Ordinal))
		{
			return "msi";
		}
		return "";
	}

	public static string DisplayName(string vendor)
	{
		string text = (vendor ?? "").Trim().ToLowerInvariant();
		if (text.Length == 0)
		{
			return "";
		}
		if (!Display.TryGetValue(text, out var value))
		{
			return char.ToUpperInvariant(text[0]) + text.Substring(1);
		}
		return value;
	}

	public static string VendorsText(IEnumerable<string> required)
	{
		return string.Join(" / ", (from v in (required ?? Enumerable.Empty<string>()).Select((string r) =>
			{
				int num = r.IndexOf(':');
				return (num <= 0) ? r : r.Substring(num + 1);
			})
			where v.Length > 0
			select v).Distinct(StringComparer.Ordinal).Select(DisplayName));
	}

	public static (string Vi, string En) OnlyForText(IEnumerable<string> required)
	{
		string text = VendorsText(required);
		return (Vi: "Chỉ dành cho máy " + text, En: "Only for " + text + " PCs");
	}

	public static (string Vi, string En) NoHardwareText(IEnumerable<string> required)
	{
		string text = VendorsText(required);
		return (Vi: "Máy này không có phần cứng " + text + " — trình cài không cài gì.", En: "This PC has no " + text + " hardware — the installer did nothing.");
	}
}
