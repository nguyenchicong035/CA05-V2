using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.Office;

public static class OfficeDetectLogic
{
	public sealed class VNextResult
	{
		public Dictionary<string, string> Modes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		public List<(string Product, string LicenseState)> Licenses = new List<(string, string)>();
	}

	private static readonly Dictionary<string, string> ChannelByGuid = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["492350f6-3a01-4f97-b9c0-c7c6ddf67d60"] = "Current",
		["64256afe-f5d9-4f86-8936-8840a6a4f5be"] = "CurrentPreview",
		["5440fd1f-7ecb-4221-8110-145efaa6372f"] = "BetaChannel",
		["55336b82-a18d-4dd6-b5f6-9e5095c314a6"] = "MonthlyEnterprise",
		["7ffbc6bf-bc32-4f92-8982-f9dd17fd3114"] = "SemiAnnual",
		["b8f9b850-328d-4355-9145-c59439a0c4cf"] = "SemiAnnualPreview",
		["f2e724c1-748f-4b47-8fb8-8e0d210e9208"] = "PerpetualVL2019",
		["5030841d-c919-4594-8d2d-84ae4f96e58e"] = "PerpetualVL2021",
		["7983bac0-e531-40cf-be00-fd24fe66619c"] = "PerpetualVL2024"
	};

	private static readonly Regex GuidRx = new Regex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", RegexOptions.Compiled);

	private static readonly Regex YearRx = new Regex("20\\d\\d", RegexOptions.Compiled);

	private static readonly Regex VariantRx = new Regex("(EEA)?NoTeams|EEA(?=Retail|Volume|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex MsiCodeRx = new Regex("^\\{9[0-9A-F](?<mm>[0-9A-F]{2})[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[01]000-[01]000000FF1CE\\}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly string[] NonSuiteParts = new string[12]
	{
		"Filter Pack", "Access Database Engine", "Access Runtime", "Primary Interop", "Compatibility Pack", "Viewer", "Web Components", "Visual Studio", "Office Shared", "Proofing",
		"Language Pack", "Language Interface Pack"
	};

	public static readonly IReadOnlyList<string> OfficeProcessNames = new string[12]
	{
		"WINWORD", "EXCEL", "POWERPNT", "OUTLOOK", "ONENOTE", "MSACCESS", "MSPUB", "lync", "VISIO", "WINPROJ",
		"GROOVE", "ONENOTEM"
	};

	private static readonly Regex ModeLineRx = new Regex("^\\s*(?<prid>[A-Za-z0-9]+(?:retail|volume))\\s*=\\s*(?<mode>vNext|Device|Legacy)\\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);

	private static readonly Regex JsonBlockRx = new Regex("\\{[^{}]*\\}", RegexOptions.Compiled);

	private static readonly Regex JsonFieldRx = new Regex("\"(?<k>Product|LicenseState)\"\\s*:\\s*\"(?<v>[^\"]*)\"", RegexOptions.Compiled);

	private static readonly Regex OsppStatusRx = new Regex("---(?<s>[A-Z_]+)---", RegexOptions.Compiled);

	private static readonly Regex KeyTailRx = new Regex("(Last 5 characters of installed product key\\s*:\\s*)\\S+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex EmailRx = new Regex("[\\w.+\\-]+@[\\w\\-]+(\\.[\\w\\-]+)+", RegexOptions.Compiled);

	private static readonly Regex MsiPartsRx = new Regex("^\\{9[0-9A-F]{3}[0-9A-F]{4}-[0-9A-F]{4}-(?<lcid>[0-9A-F]{4})-(?<p>[01])000-", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public static IReadOnlyList<string> SplitReleaseIds(string raw)
	{
		return (raw ?? "").Split(new char[2] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static string ChannelName(string updateChannel, string cdnBaseUrl)
	{
		string[] array = new string[2] { updateChannel, cdnBaseUrl };
		foreach (string text in array)
		{
			if (!string.IsNullOrWhiteSpace(text))
			{
				Match match = GuidRx.Match(text);
				if (match.Success && ChannelByGuid.TryGetValue(match.Value, out var value))
				{
					return value;
				}
			}
		}
		return "";
	}

	public static string CanonicalProductId(string id)
	{
		return VariantRx.Replace((id ?? "").Trim(), "");
	}

	public static bool SameProduct(string installedId, string catalogId)
	{
		if (!string.IsNullOrWhiteSpace(installedId) && !string.IsNullOrWhiteSpace(catalogId))
		{
			return string.Equals(CanonicalProductId(installedId), CanonicalProductId(catalogId), StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static string FriendlyProduct(string prid)
	{
		string id = (prid ?? "").Trim();
		if (id.Length == 0 || id.StartsWith("Proofing", StringComparison.OrdinalIgnoreCase) || id.StartsWith("LanguagePack", StringComparison.OrdinalIgnoreCase))
		{
			return "";
		}
		if (id.StartsWith("O365", StringComparison.OrdinalIgnoreCase) || id.StartsWith("M365", StringComparison.OrdinalIgnoreCase))
		{
			return "Microsoft 365";
		}
		OfficeProduct officeProduct = OfficeCatalog.All.FirstOrDefault((OfficeProduct p) => SameProduct(id, p.ProductId));
		if (officeProduct != null)
		{
			return officeProduct.NameEn;
		}
		string[] array = new string[9] { "Visio", "Project", "Access", "Word", "Excel", "PowerPoint", "Outlook", "Publisher", "OneNote" };
		foreach (string text in array)
		{
			if (id.StartsWith(text, StringComparison.OrdinalIgnoreCase))
			{
				return text;
			}
		}
		string text2;
		if (id.StartsWith("HomeBusiness", StringComparison.OrdinalIgnoreCase))
		{
			text2 = "Home & Business";
		}
		else if (id.StartsWith("HomeStudent", StringComparison.OrdinalIgnoreCase))
		{
			text2 = "Home & Student";
		}
		else if (id.StartsWith("ProPlus", StringComparison.OrdinalIgnoreCase))
		{
			text2 = "Professional Plus";
		}
		else if (id.StartsWith("Professional", StringComparison.OrdinalIgnoreCase))
		{
			text2 = "Professional";
		}
		else if (id.StartsWith("Standard", StringComparison.OrdinalIgnoreCase))
		{
			text2 = "Standard";
		}
		else
		{
			text2 = (id.StartsWith("Home", StringComparison.OrdinalIgnoreCase) ? "Home" : "");
		}
		if (text2.Length == 0)
		{
			return id;
		}
		Match match = YearRx.Match(id);
		if (!match.Success)
		{
			return "Office " + text2;
		}
		return "Office " + text2 + " " + match.Value;
	}

	public static IReadOnlyList<string> ParseCultures(IEnumerable<string> cultureKeyNames, string clientCulture)
	{
		List<string> list = (from c in (cultureKeyNames ?? Array.Empty<string>()).Select((string n) =>
			{
				string text = n.Trim();
				int num = text.IndexOf('.');
				return ((num > 0) ? text.Substring(0, num) : text).ToLowerInvariant();
			})
			where c.Length >= 2 && c != "x-none"
			select c).Distinct().ToList();
		if (list.Count == 0 && !string.IsNullOrWhiteSpace(clientCulture))
		{
			list.Add(clientCulture.Trim().ToLowerInvariant());
		}
		return list;
	}

	public static int? MsiOfficeYear(string productCode)
	{
		Match match = MsiCodeRx.Match(productCode ?? "");
		if (!match.Success)
		{
			return null;
		}
		return match.Groups["mm"].Value switch
		{
			"12" => (int?)2007, 
			"14" => 2010, 
			"15" => 2013, 
			"16" => 2016, 
			_ => null, 
		};
	}

	public static bool IsMsiOfficeProduct(string keyName, string displayName, int systemComponent)
	{
		if (systemComponent == 1 || string.IsNullOrWhiteSpace(displayName))
		{
			return false;
		}
		if (displayName.Contains("Click-to-Run", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		if (!MsiOfficeYear(keyName).HasValue)
		{
			return false;
		}
		if (!keyName.Substring(10, 2).Equals("00", StringComparison.Ordinal))
		{
			return false;
		}
		string[] nonSuiteParts = NonSuiteParts;
		foreach (string value in nonSuiteParts)
		{
			if (displayName.Contains(value, StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
		}
		return true;
	}

	public static bool IsVisio(string name)
	{
		return (name ?? "").Contains("Visio", StringComparison.OrdinalIgnoreCase);
	}

	public static bool IsProject(string name)
	{
		return (name ?? "").Contains("Project", StringComparison.OrdinalIgnoreCase);
	}

	public static OfficeInstallKind KindOf(bool hasC2R, bool hasMsi)
	{
		if (!(hasC2R & hasMsi))
		{
			if (!hasC2R)
			{
				if (!hasMsi)
				{
					return OfficeInstallKind.None;
				}
				return OfficeInstallKind.Msi;
			}
			return OfficeInstallKind.ClickToRun;
		}
		return OfficeInstallKind.Both;
	}

	public static IReadOnlyList<string> FilterOfficeProcesses(IEnumerable<string> running)
	{
		HashSet<string> hashSet = new HashSet<string>(running ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		return OfficeProcessNames.Where(hashSet.Contains).ToList();
	}

	public static VNextResult ParseVNextDiag(string output)
	{
		VNextResult vNextResult = new VNextResult();
		if (string.IsNullOrEmpty(output))
		{
			return vNextResult;
		}
		foreach (Match item2 in ModeLineRx.Matches(output))
		{
			vNextResult.Modes[item2.Groups["prid"].Value] = item2.Groups["mode"].Value;
		}
		foreach (Match item3 in JsonBlockRx.Matches(output))
		{
			string item = "";
			string text = "";
			foreach (Match item4 in JsonFieldRx.Matches(item3.Value))
			{
				if (item4.Groups["k"].Value == "Product")
				{
					item = item4.Groups["v"].Value;
				}
				else
				{
					text = item4.Groups["v"].Value;
				}
			}
			if (text.Length > 0)
			{
				vNextResult.Licenses.Add((item, text));
			}
		}
		return vNextResult;
	}

	public static OfficeLicenseState? StateFromVNext(VNextResult r)
	{
		if (r.Licenses.Any(((string Product, string LicenseState) l) => l.LicenseState.Equals("Licensed", StringComparison.OrdinalIgnoreCase)))
		{
			return OfficeLicenseState.ActivatedPerMicrosoft;
		}
		if (r.Licenses.Count > 0)
		{
			return OfficeLicenseState.NeedsActivation;
		}
		if (r.Modes.Values.Any((string v) => !v.Equals("Legacy", StringComparison.OrdinalIgnoreCase)))
		{
			return OfficeLicenseState.NotSignedIn;
		}
		return null;
	}

	public static IReadOnlyList<string> ParseOsppStatuses(string output)
	{
		if (string.IsNullOrEmpty(output))
		{
			return Array.Empty<string>();
		}
		return (from m in OsppStatusRx.Matches(output)
			select m.Groups["s"].Value into s
			where s != "PROCESSING" && s != "EXITING"
			select s).ToList();
	}

	public static OfficeLicenseState? StateFromOspp(string output)
	{
		IReadOnlyList<string> source = ParseOsppStatuses(output);
		if (source.Contains("LICENSED"))
		{
			return OfficeLicenseState.ActivatedPerMicrosoft;
		}
		if (source.Any((string s) =>
		{
			switch (s)
			{
			case "NOTIFICATIONS":
			case "UNLICENSED":
			case "OOB_GRACE":
			case "OOT_GRACE":
			case "NON_GENUINE_GRACE":
			case "EXTENDED_GRACE":
				return true;
			default:
				return false;
			}
		}))
		{
			return OfficeLicenseState.NeedsActivation;
		}
		return null;
	}

	public static OfficeLicenseState Combine(OfficeInstallKind kind, OfficeLicenseState? vnext, OfficeLicenseState? ospp)
	{
		if (kind == OfficeInstallKind.None)
		{
			return OfficeLicenseState.NotInstalled;
		}
		if (vnext == OfficeLicenseState.ActivatedPerMicrosoft || ospp == OfficeLicenseState.ActivatedPerMicrosoft)
		{
			return OfficeLicenseState.ActivatedPerMicrosoft;
		}
		return vnext ?? ospp ?? OfficeLicenseState.Unknown;
	}

	public static string Redact(string text)
	{
		return EmailRx.Replace(KeyTailRx.Replace(text ?? "", "$1<redacted>"), "<email>");
	}

	public static (string Prid, string Lang)? ParseC2RArpKeyName(string keyName)
	{
		Match match = Regex.Match(keyName ?? "", "^(?<p>[A-Za-z0-9]+) - (?<l>[a-z]{2,3}(?:-[a-z0-9]{2,8})*)$", RegexOptions.IgnoreCase);
		if (!match.Success)
		{
			return null;
		}
		return (match.Groups["p"].Value, match.Groups["l"].Value.ToLowerInvariant());
	}

	public static string StripLangSuffix(string displayName, string lang)
	{
		string text = displayName ?? "";
		string text2 = " - " + lang;
		if (string.IsNullOrEmpty(lang) || !text.EndsWith(text2, StringComparison.OrdinalIgnoreCase))
		{
			return text;
		}
		string text3 = text;
		int length = text2.Length;
		return text3.Substring(0, text3.Length - length);
	}

	public static bool IsLanguagePackName(string name)
	{
		string text = name ?? "";
		if (!text.Contains("LanguagePack", StringComparison.OrdinalIgnoreCase) && !text.Contains("Language Pack", StringComparison.OrdinalIgnoreCase) && !text.Contains("Language Interface Pack", StringComparison.OrdinalIgnoreCase) && !text.Contains("ProofingTools", StringComparison.OrdinalIgnoreCase))
		{
			return text.Contains("Proofing Tools", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static string MsiPlatform(string productCode)
	{
		if (!MsiOfficeYear(productCode).HasValue)
		{
			return "";
		}
		if (!(MsiPartsRx.Match(productCode).Groups["p"].Value == "1"))
		{
			return "x86";
		}
		return "x64";
	}

	public static string MsiLanguage(string productCode)
	{
		if (!MsiOfficeYear(productCode).HasValue)
		{
			return "";
		}
		int num = Convert.ToInt32(MsiPartsRx.Match(productCode).Groups["lcid"].Value, 16);
		if (num == 0)
		{
			return "";
		}
		try
		{
			return CultureInfo.GetCultureInfo(num).Name.ToLowerInvariant();
		}
		catch (CultureNotFoundException)
		{
			return "";
		}
	}

	public static string ExtractExePath(string uninstallString)
	{
		string text = (uninstallString ?? "").Trim();
		if (text.StartsWith('"'))
		{
			int num = text.IndexOf('"', 1);
			if (num <= 1)
			{
				return "";
			}
			return text.Substring(1, num - 1);
		}
		int num2 = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
		if (num2 <= 0)
		{
			return "";
		}
		return text.Substring(0, num2 + 4);
	}

	public static bool IsStoreOfficePackage(string packageName)
	{
		return (packageName ?? "").StartsWith("Microsoft.Office.Desktop", StringComparison.OrdinalIgnoreCase);
	}

	public static bool IsStoreOfficeListed(string packageName)
	{
		if (!IsStoreOfficePackage(packageName))
		{
			return false;
		}
		if (!packageName.Equals("Microsoft.Office.Desktop", StringComparison.OrdinalIgnoreCase) && !IsLanguagePackName(packageName) && !IsVisio(packageName))
		{
			return IsProject(packageName);
		}
		return true;
	}

	public static bool IsOutlookDataFile(string path)
	{
		string extension = Path.GetExtension(path ?? "");
		if (!extension.Equals(".pst", StringComparison.OrdinalIgnoreCase))
		{
			return extension.Equals(".ost", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static (string Vi, string En) B(string vi, string en)
	{
		return (Vi: vi, En: en);
	}

	public static (string Vi, string En) LicenseDetail(OfficeLicenseState state, string tool)
	{
		string text = (string.IsNullOrEmpty(tool) ? "Microsoft" : tool);
		return state switch
		{
			OfficeLicenseState.NotInstalled => B("Không tìm thấy Office trên máy.", "No Office found on this PC."), 
			OfficeLicenseState.ActivatedPerMicrosoft => B("Công cụ " + text + " của Microsoft báo đã kích hoạt. Đây chỉ là điều Microsoft báo, không xác nhận bản quyền hợp lệ.", "Microsoft's " + text + " tool reports activated. This is only what Microsoft reports, not proof of a valid license."), 
			OfficeLicenseState.NeedsActivation => B("Công cụ " + text + " của Microsoft báo chưa kích hoạt hoặc đã hết hạn.", "Microsoft's " + text + " tool reports not activated or expired."), 
			OfficeLicenseState.NotSignedIn => B("Công cụ " + text + " của Microsoft không thấy giấy phép nào: có thể chưa đăng nhập tài khoản Microsoft trong Office.", "Microsoft's " + text + " tool found no license: you may not be signed in to Office with a Microsoft account."), 
			OfficeLicenseState.Error => B("Không chạy được công cụ kiểm tra của Microsoft.", "Could not run Microsoft's checking tool."), 
			_ => B("Công cụ của Microsoft chưa cho kết luận rõ về giấy phép.", "Microsoft's tools did not give a clear license status."), 
		};
	}
}
