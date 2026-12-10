using System;
using System.Collections.Generic;
using System.Linq;
using SysInfoWpf.Services.Office;
using SysInfoWpf.Services.Profiles;

namespace SysInfoWpf.Services.NewPc;

public static class NewPcOffice
{
	public const string Prefix = "office:";

	public const string TaskId = "office:deploy";

	public const string ProductKey = "product";

	public const string AppsKey = "apps";

	public const string LangKey = "lang";

	public const string ArchKey = "arch";

	public const string ChannelKey = "channel";

	public const string AddOnsKey = "addons";

	public const string KeepCacheKey = "keepCache";

	public const string DesktopLnkKey = "desktopLnk";

	public static IReadOnlyList<OfficeProduct> Products => OfficeCatalog.All.Where((OfficeProduct p) => p.Method == OfficeInstallMethod.Odt && !p.IsVolume && p.ProductId.Length > 0).ToList();

	public static bool? ParseFlag(string v)
	{
		if (!(v == "1"))
		{
			if (!(v == "0"))
			{
				return null;
			}
			return false;
		}
		return true;
	}

	public static bool? KeepCache(IReadOnlyDictionary<string, string> o)
	{
		return ParseFlag(Get(o, "keepCache"));
	}

	public static bool? DesktopShortcuts(IReadOnlyDictionary<string, string> o)
	{
		return ParseFlag(Get(o, "desktopLnk"));
	}

	public static bool IsOffice(string id)
	{
		return id?.StartsWith("office:", StringComparison.OrdinalIgnoreCase) ?? false;
	}

	public static OfficeProduct ProductByKey(string key)
	{
		if (!string.IsNullOrWhiteSpace(key))
		{
			return Products.FirstOrDefault((OfficeProduct p) => string.Equals(p.Key, key.Trim(), StringComparison.OrdinalIgnoreCase));
		}
		return null;
	}

	public static OfficeProduct ProductOf(IReadOnlyDictionary<string, string> o)
	{
		return ProductByKey(Get(o, "product"));
	}

	private static string Get(IReadOnlyDictionary<string, string> o, string k)
	{
		if (o == null || !o.TryGetValue(k, out var value))
		{
			return null;
		}
		return value;
	}

	private static string[] Split(string s)
	{
		return (s ?? "").Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
	}

	public static IReadOnlyList<OfficeApp> Apps(IReadOnlyDictionary<string, string> o, OfficeProduct p)
	{
		return OfficeWizardLogic.RestoreApps(p, Split(Get(o, "apps")));
	}

	public static string Language(IReadOnlyDictionary<string, string> o)
	{
		return (from x in Split(Get(o, "lang"))
			select OfficeConfigXml.AllowedLanguages.FirstOrDefault((string a) => string.Equals(a, x, StringComparison.OrdinalIgnoreCase))).FirstOrDefault((string x) => x != null) ?? "MatchOS";
	}

	public static OfficeArch Arch(IReadOnlyDictionary<string, string> o)
	{
		if (!Enum.TryParse<OfficeArch>(Get(o, "arch"), ignoreCase: false, out var result) || int.TryParse(Get(o, "arch"), out var _))
		{
			return OfficeArch.Auto;
		}
		return result;
	}

	public static string Channel(IReadOnlyDictionary<string, string> o, OfficeProduct p)
	{
		return OfficeWizardLogic.RestoreChannel(p, Get(o, "channel"));
	}

	public static IReadOnlyList<string> AddOns(IReadOnlyDictionary<string, string> o, OfficeProduct p)
	{
		return OfficeWizardLogic.RestoreAddOns(p, Split(Get(o, "addons")));
	}

	public static OfficeInstallRequest Request(IReadOnlyDictionary<string, string> o, string workDir, bool keepCache = false)
	{
		OfficeProduct officeProduct = ProductOf(o);
		if (officeProduct != null)
		{
			return OfficeWizardLogic.BuildRequest(officeProduct, Apps(o, officeProduct), Language(o), Arch(o), workDir, keepCache, volumeConfirmed: false, Channel(o, officeProduct), AddOns(o, officeProduct), downloadOnly: false);
		}
		return null;
	}

	public static (string Vi, string En)? Summary(IReadOnlyDictionary<string, string> o)
	{
		OfficeProduct officeProduct = ProductOf(o);
		if (officeProduct == null)
		{
			return null;
		}
		string value = string.Join(", ", Apps(o, officeProduct));
		string text = Language(o);
		(string, string) tuple;
		if (text == "vi-vn")
		{
			tuple = ("Tiếng Việt", "Vietnamese");
		}
		else
		{
			tuple = ((!(text == "en-us")) ? ("Theo ngôn ngữ Windows", "Match Windows") : ("Tiếng Anh", "English"));
		}
		(string, string) tuple2 = tuple;
		string item = tuple2.Item1;
		string item2 = tuple2.Item2;
		(string, string) tuple3 = Arch(o) switch
		{
			OfficeArch.X64 => ("64-bit", "64-bit"), 
			OfficeArch.X86 => ("32-bit", "32-bit"), 
			_ => ("Kiến trúc tự động", "Automatic architecture"), 
		};
		string item3 = tuple3.Item1;
		string item4 = tuple3.Item2;
		string text2 = Channel(o, officeProduct);
		IReadOnlyList<string> readOnlyList = AddOns(o, officeProduct);
		string text3 = string.Join(", ", readOnlyList.Select((string k) =>
		{
			string result = ((!(k == "proofing")) ? ((!(k == "visio")) ? "Project" : "Visio") : "công cụ soát chính tả");
			return result;
		}));
		string text4 = string.Join(", ", readOnlyList.Select((string k) =>
		{
			string result = ((!(k == "proofing")) ? ((!(k == "visio")) ? "Project" : "Visio") : "proofing tools");
			return result;
		}));
		return ($"{officeProduct.NameVi} · {value} · {item} · {item3}" + ((text2.Length > 0) ? (" · kênh " + text2) : "") + ((readOnlyList.Count > 0) ? (" · kèm " + text3) : ""), $"{officeProduct.NameEn} · {value} · {item2} · {item4}" + ((text2.Length > 0) ? (" · " + text2 + " channel") : "") + ((readOnlyList.Count > 0) ? (" · with " + text4) : ""));
	}

	public static string LegacyKey(string id)
	{
		if (!IsOffice(id) || string.Equals(id, "office:deploy", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		return ProductByKey(id.Substring("office:".Length))?.Key;
	}

	public static Dictionary<string, string> FromLegacy(string legacyId, IReadOnlyDictionary<string, string> old)
	{
		OfficeProduct officeProduct = ProductByKey(LegacyKey(legacyId));
		if (officeProduct == null)
		{
			return null;
		}
		IReadOnlyList<OfficeApp> all = officeProduct.Apps;
		string text = Get(old, "apps");
		List<OfficeApp> values = ((text != null && text.Length > 0) ? (from x in Split(text)
			select (!Enum.TryParse<OfficeApp>(x, ignoreCase: false, out var result) || int.TryParse(x, out var _)) ? ((OfficeApp?)null) : new OfficeApp?(result) into a
			where a.HasValue && all.Contains(a.Value)
			select a.Value).Distinct().ToList() : all.Where((OfficeApp a) => ((uint)a <= 4u || a == OfficeApp.OneDrive) ? true : false).ToList());
		return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			["product"] = officeProduct.Key,
			["apps"] = string.Join(".", values),
			["lang"] = Language(old),
			["arch"] = Arch(old).ToString()
		};
	}

	public static List<string> MigrateSelected(IEnumerable<string> saved)
	{
		return saved?.Select((string id) => (LegacyKey(id) == null) ? id : "office:deploy").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static NewPcResult ResultOf(OfficeRunResult r)
	{
		if (r == null)
		{
			return new NewPcResult(NewPcState.Failed, "Không có kết quả triển khai Office", "No Office deployment result");
		}
		if (r.Error == OfficeErrorCode.Cancelled)
		{
			if (!r.Installed)
			{
				return new NewPcResult(NewPcState.Skipped, "Đã hủy cài Office", "Office install cancelled");
			}
			return new NewPcResult(NewPcState.NeedsAction, "Office đã cài xong nhưng chưa kiểm đủ ứng dụng (đã hủy lúc kiểm tra lại). Mở trang Office để kiểm tra", "Office is installed but the apps were not fully checked (cancelled during the final check). Open the Office page to check");
		}
		if (!string.IsNullOrEmpty(r.TimeoutVi) && !string.IsNullOrEmpty(r.TimeoutEn))
		{
			return new NewPcResult(NewPcState.Failed, r.TimeoutVi, r.TimeoutEn);
		}
		IReadOnlyList<OfficeApp> readOnlyList = r.MissingApps ?? Array.Empty<OfficeApp>();
		if (r.Installed && !r.AppsVerified && readOnlyList.Count > 0)
		{
			return new NewPcResult(NewPcState.Failed, "Đã chạy cài Office nhưng thiếu: " + string.Join(", ", readOnlyList), "Office setup ran but these are missing: " + string.Join(", ", readOnlyList));
		}
		if (r.Error != OfficeErrorCode.None && r.Error != OfficeErrorCode.RebootRequired)
		{
			OfficeErrorInfo officeErrorInfo = OfficeErrorCatalog.Describe(r.Error);
			return new NewPcResult(NewPcState.Failed, officeErrorInfo.Id + ": " + officeErrorInfo.TitleVi, officeErrorInfo.Id + ": " + officeErrorInfo.TitleEn);
		}
		if (!r.Installed && r.Error == OfficeErrorCode.None)
		{
			return new NewPcResult(NewPcState.Failed, "Trình cài Office không báo đã cài xong", "Office setup did not report a finished install");
		}
		if (r.RebootRequired || r.Error == OfficeErrorCode.RebootRequired)
		{
			return new NewPcResult(NewPcState.NeedsReboot, "Đã cài Office, cần khởi động lại. Đăng nhập tài khoản Microsoft để dùng", "Office installed; restart needed. Sign in with your Microsoft account to use it");
		}
		return new NewPcResult(NewPcState.Success, "Đã cài Office. Đăng nhập tài khoản Microsoft để dùng (CA05 không kích hoạt)", "Office installed. Sign in with your Microsoft account to use it (CA05 does not activate)");
	}

	public static Dictionary<string, string> OptionsOf(ProfileOffice o)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		if (o == null)
		{
			return dictionary;
		}
		dictionary["product"] = o.Product ?? "";
		if (o.Apps.Count > 0)
		{
			dictionary["apps"] = string.Join(".", o.Apps);
		}
		if (o.Languages.Count > 0)
		{
			dictionary["lang"] = o.Languages[0];
		}
		dictionary["arch"] = (string.IsNullOrWhiteSpace(o.Arch) ? "Auto" : o.Arch);
		dictionary["channel"] = o.Channel ?? "";
		dictionary["addons"] = string.Join(".", o.AddOns ?? new List<string>());
		bool? keepCache = o.KeepCache;
		if (keepCache.HasValue)
		{
			bool valueOrDefault = keepCache == true;
			dictionary["keepCache"] = (valueOrDefault ? "1" : "0");
		}
		keepCache = o.DesktopShortcuts;
		if (keepCache.HasValue)
		{
			bool valueOrDefault2 = keepCache == true;
			dictionary["desktopLnk"] = (valueOrDefault2 ? "1" : "0");
		}
		return dictionary;
	}

	public static ProfileOffice ToProfile(IReadOnlyDictionary<string, string> o)
	{
		OfficeProduct officeProduct = ProductOf(o);
		if (officeProduct == null)
		{
			return null;
		}
		string text = Channel(o, officeProduct);
		IReadOnlyList<string> readOnlyList = AddOns(o, officeProduct);
		return new ProfileOffice
		{
			Product = officeProduct.Key,
			Apps = (from a in Apps(o, officeProduct)
				select a.ToString()).ToList(),
			Languages = new List<string> { Language(o) },
			Arch = Arch(o).ToString(),
			Channel = ((text.Length > 0) ? text : null),
			AddOns = ((readOnlyList.Count > 0) ? readOnlyList.ToList() : null),
			KeepCache = KeepCache(o),
			DesktopShortcuts = DesktopShortcuts(o)
		};
	}
}
