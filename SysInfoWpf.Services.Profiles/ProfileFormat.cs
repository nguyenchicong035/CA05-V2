using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using SysInfoWpf.Services.BrowserExt;
using SysInfoWpf.Services.Office;

namespace SysInfoWpf.Services.Profiles;

public static class ProfileFormat
{
	private static readonly Regex PackageId = new Regex("^(?:[A-Za-z0-9][A-Za-z0-9._+\\-]{0,127}|:[A-Za-z0-9][A-Za-z0-9._+\\-]{0,126})$", RegexOptions.CultureInvariant);

	private static readonly Regex SettingId = new Regex("^(?:[A-Za-z0-9][A-Za-z0-9_\\-]{0,63}(:[A-Za-z0-9._+\\-]{1,127}){0,2}|app::[A-Za-z0-9][A-Za-z0-9._+\\-]{0,126})$", RegexOptions.CultureInvariant);

	private static readonly Regex Token = new Regex("^[A-Za-z0-9._\\-]{0,64}$", RegexOptions.CultureInvariant);

	private static readonly Regex Sensitive = new Regex("pass|pwd|secret|token|recovery|key", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly string[] ArchValues = new string[4] { "", "x64", "x86", "arm64" };

	private static readonly string[] ScopeValues = new string[3] { "", "user", "machine" };

	private static readonly string[] PolicyValues = new string[4] { "", "auto", "notify", "hold" };

	private static readonly JsonSerializerOptions Pretty = new JsonSerializerOptions
	{
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
	};

	private static readonly JsonSerializerOptions Compact = new JsonSerializerOptions
	{
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
	};

	public static readonly string[] RuleWhenValues = new string[3] { "success", "failed", "finished" };

	public static readonly string[] RuleActionValues = new string[3] { "run", "skip", "stop" };

	private static (string Vi, string En) Bi(string vi, string en)
	{
		return (Vi: vi, En: en);
	}

	public static bool IsPackageId(string s)
	{
		if (s != null)
		{
			return PackageId.IsMatch(s);
		}
		return false;
	}

	public static bool IsSettingId(string s)
	{
		if (s != null)
		{
			return SettingId.IsMatch(s);
		}
		return false;
	}

	public static bool IsSafeOption(string k, string v)
	{
		if (k != null && v != null && k.Length > 0 && Token.IsMatch(k) && Token.IsMatch(v))
		{
			return !Sensitive.IsMatch(k);
		}
		return false;
	}

	private static string Sha(string s)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
	}

	public static string ContentJson(Profile p)
	{
		if (p.NewPcOptions != null)
		{
			List<ProfileSoftware> software = p.Software;
			ProfileOffice office = p.Office;
			List<ProfileSetting> settings = p.Settings;
			ProfileSession session = p.Session;
			ProfileAdvanced advanced = p.Advanced;
			List<ProfileBrowserExt> browserExtensions = p.BrowserExtensions;
			return JsonSerializer.Serialize(new
			{
				software = software,
				office = office,
				settings = settings,
				session = session,
				advanced = advanced,
				browser_extensions = ((browserExtensions != null && browserExtensions.Count > 0) ? browserExtensions : null),
				newpc_options = p.NewPcOptions
			}, Compact);
		}
		List<ProfileBrowserExt> browserExtensions2 = p.BrowserExtensions;
		if (browserExtensions2 != null && browserExtensions2.Count > 0)
		{
			return JsonSerializer.Serialize(new
			{
				software = p.Software,
				office = p.Office,
				settings = p.Settings,
				session = p.Session,
				advanced = p.Advanced,
				browser_extensions = browserExtensions2
			}, Compact);
		}
		if (p.Advanced != null)
		{
			return JsonSerializer.Serialize(new
			{
				software = p.Software,
				office = p.Office,
				settings = p.Settings,
				session = p.Session,
				advanced = p.Advanced
			}, Compact);
		}
		return JsonSerializer.Serialize(new
		{
			software = p.Software,
			office = p.Office,
			settings = p.Settings,
			session = p.Session
		}, Compact);
	}

	public static string ContentSha256(Profile p)
	{
		return Sha(ContentJson(p));
	}

	public static SortedDictionary<string, string> ItemHashes(Profile p)
	{
		SortedDictionary<string, string> sortedDictionary = new SortedDictionary<string, string>(StringComparer.Ordinal);
		foreach (ProfileSoftware item in p.Software)
		{
			sortedDictionary["software:" + item.Id] = Sha(JsonSerializer.Serialize(item, Compact)).Substring(0, 16);
		}
		foreach (ProfileSetting setting in p.Settings)
		{
			sortedDictionary["settings:" + setting.Id] = Sha(JsonSerializer.Serialize(setting, Compact)).Substring(0, 16);
		}
		if (p.Office != null)
		{
			sortedDictionary["office"] = Sha(JsonSerializer.Serialize(p.Office, Compact)).Substring(0, 16);
		}
		sortedDictionary["session"] = Sha(JsonSerializer.Serialize(p.Session, Compact)).Substring(0, 16);
		if (p.Advanced != null)
		{
			sortedDictionary["advanced"] = Sha(JsonSerializer.Serialize(p.Advanced, Compact)).Substring(0, 16);
		}
		foreach (ProfileBrowserExt item2 in p.BrowserExtensions ?? new List<ProfileBrowserExt>())
		{
			sortedDictionary["browser_extension:" + item2.ChromeId] = Sha(JsonSerializer.Serialize(item2, Compact)).Substring(0, 16);
		}
		if (p.NewPcOptions != null)
		{
			sortedDictionary["newpc_options"] = Sha(JsonSerializer.Serialize(p.NewPcOptions, Compact)).Substring(0, 16);
		}
		return sortedDictionary;
	}

	public static void Seal(Profile p)
	{
		p.Integrity = new ProfileIntegrity
		{
			Sha256 = ContentSha256(p),
			Items = ItemHashes(p)
		};
	}

	public static string Serialize(Profile p)
	{
		return JsonSerializer.Serialize(p, Pretty);
	}

	private static ProfileOpenResult Reject((string Vi, string En) r)
	{
		ProfileOpenResult profileOpenResult = new ProfileOpenResult
		{
			Status = ProfileOpenStatus.Rejected
		};
		(profileOpenResult.ReasonVi, profileOpenResult.ReasonEn) = r;
		return profileOpenResult;
	}

	public static ProfileOpenResult Parse(string json)
	{
		JsonDocument jsonDocument;
		try
		{
			jsonDocument = JsonDocument.Parse(json ?? "", new JsonDocumentOptions
			{
				AllowTrailingCommas = true,
				CommentHandling = JsonCommentHandling.Skip
			});
		}
		catch (Exception)
		{
			return Reject(Bi("Tệp không phải JSON hợp lệ.", "The file is not valid JSON."));
		}
		using (jsonDocument)
		{
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object)
			{
				return Reject(Bi("Tệp không phải hồ sơ CA05.", "The file is not a CA05 profile."));
			}
			if (!rootElement.TryGetProperty("format_version", out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var value2))
			{
				return Reject(Bi("Thiếu trường bắt buộc \"format_version\".", "Missing required field \"format_version\"."));
			}
			if (value2 > 1)
			{
				return new ProfileOpenResult
				{
					Status = ProfileOpenStatus.NeedsClientUpdate,
					ReasonVi = $"Hồ sơ dùng định dạng {value2}, bản CA05 này chỉ hỗ trợ tới {1} — cần bản CA05 mới hơn.",
					ReasonEn = $"The profile uses format {value2}; this CA05 supports up to {1} — a newer CA05 is required."
				};
			}
			if (value2 < 1)
			{
				return Reject(Bi("\"format_version\" không hợp lệ.", "\"format_version\" is invalid."));
			}
			(string, JsonValueKind)[] array = new (string, JsonValueKind)[3]
			{
				("name", JsonValueKind.String),
				("software", JsonValueKind.Array),
				("settings", JsonValueKind.Array)
			};
			for (int i = 0; i < array.Length; i++)
			{
				var (text, jsonValueKind) = array[i];
				if (!rootElement.TryGetProperty(text, out var value3) || value3.ValueKind != jsonValueKind)
				{
					return Reject(Bi("Thiếu trường bắt buộc \"" + text + "\".", "Missing required field \"" + text + "\"."));
				}
			}
		}
		Profile profile;
		try
		{
			profile = JsonSerializer.Deserialize<Profile>(json, new JsonSerializerOptions
			{
				AllowTrailingCommas = true,
				ReadCommentHandling = JsonCommentHandling.Skip
			});
		}
		catch (Exception)
		{
			return Reject(Bi("Có trường sai kiểu dữ liệu.", "A field has the wrong data type."));
		}
		if (profile == null)
		{
			return Reject(Bi("Tệp không phải hồ sơ CA05.", "The file is not a CA05 profile."));
		}
		Normalize(profile);
		(string, string)? tuple2 = Validate(profile);
		if (tuple2.HasValue)
		{
			return Reject(tuple2.Value);
		}
		if (profile.Integrity == null || string.IsNullOrEmpty(profile.Integrity.Sha256))
		{
			return new ProfileOpenResult
			{
				Status = ProfileOpenStatus.NoIntegrity,
				Profile = profile,
				ReasonVi = "Hồ sơ không có mã kiểm toàn vẹn — không xác định được có bị sửa hay không.",
				ReasonEn = "The profile has no integrity hash — CA05 cannot tell whether it was changed."
			};
		}
		if (string.Equals(profile.Integrity.Sha256, ContentSha256(profile), StringComparison.OrdinalIgnoreCase))
		{
			return new ProfileOpenResult
			{
				Status = ProfileOpenStatus.Ok,
				Profile = profile
			};
		}
		return new ProfileOpenResult
		{
			Status = ProfileOpenStatus.Modified,
			Profile = profile,
			Diff = DiffItems(profile),
			ReasonVi = "Hồ sơ đã bị thay đổi sau khi tạo.",
			ReasonEn = "The profile was changed after it was created."
		};
	}

	private static void Normalize(Profile p)
	{
		p.Name = (p.Name ?? "").Trim();
		Profile profile = p;
		if (profile.Description == null)
		{
			string text = (profile.Description = "");
		}
		profile = p;
		if (profile.Creator == null)
		{
			string text = (profile.Creator = "");
		}
		profile = p;
		if (profile.Software == null)
		{
			List<ProfileSoftware> list = (profile.Software = new List<ProfileSoftware>());
		}
		profile = p;
		if (profile.Settings == null)
		{
			List<ProfileSetting> list3 = (profile.Settings = new List<ProfileSetting>());
		}
		profile = p;
		if (profile.Session == null)
		{
			ProfileSession profileSession = (profile.Session = new ProfileSession());
		}
		profile = p;
		if (profile.Notes == null)
		{
			List<string> list5 = (profile.Notes = new List<string>());
		}
		p.Software.RemoveAll((ProfileSoftware s) => s == null);
		p.Settings.RemoveAll((ProfileSetting s) => s == null);
		p.Notes.RemoveAll((string n) => n == null);
		foreach (ProfileSoftware item in p.Software)
		{
			item.Id = (item.Id ?? "").Trim();
			item.Version = (string.IsNullOrWhiteSpace(item.Version) ? "latest" : item.Version.Trim());
			item.Arch = (item.Arch ?? "").Trim().ToLowerInvariant();
			item.Scope = (item.Scope ?? "").Trim().ToLowerInvariant();
			item.UpdatePolicy = (item.UpdatePolicy ?? "").Trim().ToLowerInvariant();
		}
		foreach (ProfileSetting setting in p.Settings)
		{
			setting.Id = (setting.Id ?? "").Trim();
			setting.Options = new SortedDictionary<string, string>(setting.Options ?? new SortedDictionary<string, string>(), StringComparer.Ordinal);
		}
		if (p.Integrity != null)
		{
			ProfileIntegrity integrity = p.Integrity;
			if (integrity.Sha256 == null)
			{
				string text = (integrity.Sha256 = "");
			}
			p.Integrity.Items = new SortedDictionary<string, string>(p.Integrity.Items ?? new SortedDictionary<string, string>(), StringComparer.Ordinal);
		}
		if (p.Advanced != null)
		{
			p.Advanced.Order = (from x in p.Advanced.Order ?? new List<string>()
				where x != null
				select x.Trim()).ToList();
			p.Advanced.Rules = (p.Advanced.Rules ?? new List<ProfileRule>()).Where((ProfileRule r) => r != null).ToList();
			foreach (ProfileRule rule in p.Advanced.Rules)
			{
				rule.After = (rule.After ?? "").Trim();
				rule.Target = (rule.Target ?? "").Trim();
				rule.When = (rule.When ?? "").Trim().ToLowerInvariant();
				rule.Action = (rule.Action ?? "").Trim().ToLowerInvariant();
			}
		}
		if (p.BrowserExtensions != null)
		{
			p.BrowserExtensions.RemoveAll((ProfileBrowserExt x) => x == null);
			foreach (ProfileBrowserExt browserExtension in p.BrowserExtensions)
			{
				browserExtension.ChromeId = (browserExtension.ChromeId ?? "").Trim();
				browserExtension.Name = (browserExtension.Name ?? "").Trim();
				browserExtension.Icon = (browserExtension.Icon ?? "").Trim();
				if (!ExtWebSearchLogic.IsStoreIcon(browserExtension.Icon))
				{
					browserExtension.Icon = "";
				}
			}
		}
		if (p.NewPcOptions?.BextTarget != null)
		{
			p.NewPcOptions.BextTarget = p.NewPcOptions.BextTarget.Trim().ToLowerInvariant();
		}
		if (p.Office != null)
		{
			p.Office.Product = (p.Office.Product ?? "").Trim();
			ProfileOffice office = p.Office;
			if (office.Apps == null)
			{
				List<string> list5 = (office.Apps = new List<string>());
			}
			office = p.Office;
			if (office.Languages == null)
			{
				List<string> list5 = (office.Languages = new List<string>());
			}
			p.Office.Arch = (string.IsNullOrWhiteSpace(p.Office.Arch) ? "Auto" : p.Office.Arch.Trim());
		}
	}

	public static (string Vi, string En)? Validate(Profile p)
	{
		if (p.Name.Length == 0)
		{
			return Bi("Thiếu tên hồ sơ (\"name\").", "Missing profile name (\"name\").");
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (ProfileSoftware item in p.Software)
		{
			if (!IsPackageId(item.Id))
			{
				return ("Mã gói không hợp lệ: \"" + item.Id + "\".", "Invalid package ID: \"" + item.Id + "\".");
			}
			if (!hashSet.Add(item.Id))
			{
				return ("Gói bị lặp: " + item.Id + ".", "Duplicate package: " + item.Id + ".");
			}
			if (!Token.IsMatch(item.Version))
			{
				return ("Phiên bản không hợp lệ ở gói " + item.Id + ".", "Invalid version for package " + item.Id + ".");
			}
			if (!ArchValues.Contains(item.Arch))
			{
				return ("Kiến trúc không hợp lệ ở gói " + item.Id + ".", "Invalid architecture for package " + item.Id + ".");
			}
			if (!ScopeValues.Contains(item.Scope))
			{
				return ("Phạm vi cài không hợp lệ ở gói " + item.Id + ".", "Invalid install scope for package " + item.Id + ".");
			}
			if (!PolicyValues.Contains(item.UpdatePolicy))
			{
				return ("Chính sách cập nhật không hợp lệ ở gói " + item.Id + ".", "Invalid update policy for package " + item.Id + ".");
			}
		}
		hashSet.Clear();
		foreach (ProfileSetting setting in p.Settings)
		{
			if (!IsSettingId(setting.Id))
			{
				return ("Mã thiết lập không hợp lệ: \"" + setting.Id + "\".", "Invalid setting ID: \"" + setting.Id + "\".");
			}
			if (!hashSet.Add(setting.Id))
			{
				return ("Thiết lập bị lặp: " + setting.Id + ".", "Duplicate setting: " + setting.Id + ".");
			}
			foreach (KeyValuePair<string, string> option in setting.Options)
			{
				if (!IsSafeOption(option.Key, option.Value))
				{
					return ("Tùy chọn không hợp lệ ở thiết lập " + setting.Id + ".", "Invalid option for setting " + setting.Id + ".");
				}
			}
		}
		if (p.BrowserExtensions != null)
		{
			if (p.BrowserExtensions.Count > 200)
			{
				return Bi("Quá nhiều tiện ích trình duyệt trong hồ sơ.", "Too many browser extensions in the profile.");
			}
			hashSet.Clear();
			foreach (ProfileBrowserExt browserExtension in p.BrowserExtensions)
			{
				if (!BrowserExtensionParser.IsExtensionId(browserExtension.ChromeId))
				{
					return ("Mã tiện ích không hợp lệ: \"" + browserExtension.ChromeId + "\".", "Invalid extension ID: \"" + browserExtension.ChromeId + "\".");
				}
				if (!hashSet.Add(browserExtension.ChromeId))
				{
					return ("Tiện ích bị lặp: " + browserExtension.ChromeId + ".", "Duplicate extension: " + browserExtension.ChromeId + ".");
				}
				if (browserExtension.Name.Length > 200)
				{
					return ("Tên tiện ích quá dài: " + browserExtension.ChromeId + ".", "Extension name too long: " + browserExtension.ChromeId + ".");
				}
			}
		}
		if (p.Advanced != null)
		{
			if (p.Advanced.Order.Count > 500 || p.Advanced.Rules.Count > 100)
			{
				return Bi("Thứ tự / luật nâng cao quá dài.", "The advanced order / rules are too long.");
			}
			foreach (string item2 in p.Advanced.Order)
			{
				if (!IsSettingId(item2) && !IsPackageId(item2))
				{
					return ("Mã mục không hợp lệ trong thứ tự: \"" + item2 + "\".", "Invalid item ID in the order: \"" + item2 + "\".");
				}
			}
			foreach (ProfileRule rule in p.Advanced.Rules)
			{
				if (!IsSettingId(rule.After) || (rule.Action != "stop" && !IsSettingId(rule.Target)))
				{
					return Bi("Luật nếu-thì có mã mục không hợp lệ.", "An if-then rule has an invalid item ID.");
				}
				if (!RuleWhenValues.Contains(rule.When) || !RuleActionValues.Contains(rule.Action))
				{
					return Bi("Luật nếu-thì có điều kiện / hành động không hợp lệ.", "An if-then rule has an invalid condition / action.");
				}
			}
		}
		string text = p.NewPcOptions?.BextTarget;
		if (text != null && !BrowserExtTarget.Parse(text).HasValue)
		{
			return ("\"Cài vào\" của tiện ích không hợp lệ: \"" + text + "\".", "Invalid extension \"Install to\" value: \"" + text + "\".");
		}
		if (p.Office != null)
		{
			if (!OfficeCatalog.All.Any((OfficeProduct o) => o.Key == p.Office.Product))
			{
				return ("Sản phẩm Office không có trong danh mục: \"" + p.Office.Product + "\".", "Office product not in the catalog: \"" + p.Office.Product + "\".");
			}
			int result2;
			foreach (string app in p.Office.Apps)
			{
				if (!Enum.TryParse<OfficeApp>(app, ignoreCase: false, out var _) || int.TryParse(app, out result2))
				{
					return ("Ứng dụng Office không hợp lệ: \"" + app + "\".", "Invalid Office app: \"" + app + "\".");
				}
			}
			foreach (string language in p.Office.Languages)
			{
				if (!OfficeConfigXml.AllowedLanguages.Contains(language))
				{
					return ("Ngôn ngữ Office không hợp lệ: \"" + language + "\".", "Invalid Office language: \"" + language + "\".");
				}
			}
			if (!Enum.TryParse<OfficeArch>(p.Office.Arch, ignoreCase: false, out var _) || int.TryParse(p.Office.Arch, out result2))
			{
				return ("Kiến trúc Office không hợp lệ: \"" + p.Office.Arch + "\".", "Invalid Office architecture: \"" + p.Office.Arch + "\".");
			}
			string channel = p.Office.Channel;
			if (channel != null && channel.Length > 0 && !OfficeConfigXml.DeployChannels.Contains(channel))
			{
				return ("Kênh Office không hợp lệ: \"" + channel + "\".", "Invalid Office channel: \"" + channel + "\".");
			}
			foreach (string item3 in p.Office.AddOns ?? new List<string>())
			{
				if (!OfficeCatalog.AddOns.Contains(item3))
				{
					return ("Sản phẩm kèm Office không hợp lệ: \"" + item3 + "\".", "Invalid Office add-on: \"" + item3 + "\".");
				}
			}
		}
		return null;
	}

	public static List<ProfileDiff> DiffItems(Profile p)
	{
		SortedDictionary<string, string> sortedDictionary = p.Integrity?.Items ?? new SortedDictionary<string, string>(StringComparer.Ordinal);
		SortedDictionary<string, string> now = ItemHashes(p);
		List<ProfileDiff> list = new List<ProfileDiff>();
		foreach (string key in now.Keys)
		{
			if (!sortedDictionary.TryGetValue(key, out var value))
			{
				list.Add(Item(ProfileDiffKind.Added, key, p));
			}
			else if (!string.Equals(value, now[key], StringComparison.OrdinalIgnoreCase))
			{
				list.Add(Item(ProfileDiffKind.Changed, key, p));
			}
		}
		foreach (string item in sortedDictionary.Keys.Where((string k) => !now.ContainsKey(k)))
		{
			list.Add(Item(ProfileDiffKind.Removed, item, p));
		}
		return list;
	}

	private static ProfileDiff Item(ProfileDiffKind kind, string key, Profile p)
	{
		string id = (key.Contains(':') ? key.Substring(key.IndexOf(':') + 1) : key);
		ProfileSoftware profileSoftware = (key.StartsWith("software:", StringComparison.Ordinal) ? p.Software.FirstOrDefault((ProfileSoftware s) => s.Id == id) : null);
		string text;
		string text2;
		if (profileSoftware == null)
		{
			(text, text2) = Bi("", "");
		}
		else if (profileSoftware.Version == "latest")
		{
			(text, text2) = Bi(" (mới nhất)", " (latest)");
		}
		else
		{
			(text, text2) = Bi(" (" + profileSoftware.Version + ")", " (" + profileSoftware.Version + ")");
		}
		return kind switch
		{
			ProfileDiffKind.Added => new ProfileDiff(kind, key, "Thêm: " + id + text, "Added: " + id + text2), 
			ProfileDiffKind.Removed => new ProfileDiff(kind, key, "Bớt: " + id, "Removed: " + id), 
			_ => new ProfileDiff(kind, key, "Đổi phiên bản / tùy chọn: " + id + text, "Changed version / options: " + id + text2), 
		};
	}
}
