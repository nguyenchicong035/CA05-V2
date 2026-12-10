using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using SysInfoWpf.Services.BrowserExt;
using SysInfoWpf.Services.SoftwareCenter.Install;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services.SoftwareCenter;

public static class SoftwareCatalogParser
{
	public const int SupportedSchema = 1;

	public const int MaxSupportedSchema = 2;

	private static readonly string[] ForbiddenFields = new string[31]
	{
		"args", "arguments", "argument", "command", "commands", "cmd", "script", "silent_args", "install_args", "parameters",
		"switches", "commandline", "command_line", "install_command", "uninstall_command", "uninstall_args", "custom_args", "extra_args", "silent_switch", "silent_switches",
		"switch", "pre_install", "post_install_command", "post_install_script", "exec", "shell", "powershell", "properties", "msi_properties", "transforms",
		"env"
	};

	private static readonly string[] ForbiddenTokens = new string[19]
	{
		"arg", "args", "argument", "arguments", "switch", "switches", "command", "commands", "cmd", "cmdline",
		"commandline", "script", "scripts", "param", "params", "parameters", "exec", "shell", "powershell"
	};

	private static readonly Regex SilentTokenRe = new Regex("^[/-]{1,2}[A-Za-z0-9_][A-Za-z0-9_.:=+/-]{0,60}$", RegexOptions.CultureInvariant);

	private static readonly char[] SilentForbiddenChars = new char[10] { '\'', '"', '\\', '%', '&', '|', '<', '>', '^', ';' };

	private static readonly Regex Sha256Re = new Regex("^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant);

	private static readonly Regex SlugRe = new Regex("^[a-z0-9][a-z0-9._-]{0,63}$", RegexOptions.CultureInvariant);

	private static readonly Regex GuidRe = new Regex("^\\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\\}$", RegexOptions.CultureInvariant);

	private static readonly string[] FileRoots = new string[4] { "programfiles", "programfilesx86", "localappdata", "programdata" };

	private static readonly Regex HexRe = new Regex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

	private static readonly Regex ThumbRe = new Regex("^[0-9A-F]{40}$", RegexOptions.CultureInvariant);

	private static readonly Regex AppxNameRe = new Regex("^[A-Za-z0-9.-]{3,128}$", RegexOptions.CultureInvariant);

	private static readonly Regex NameTokenRe = new Regex("^[A-Za-z0-9][A-Za-z0-9 ._()+-]{0,127}$", RegexOptions.CultureInvariant);

	public static List<string> ParseSilentArgs(string s)
	{
		List<string> result = new List<string>();
		if (string.IsNullOrEmpty(s) || s.Length > 200 || s.IndexOfAny(SilentForbiddenChars) >= 0)
		{
			return result;
		}
		string[] array = s.Split(' ');
		if (array.Length > 8)
		{
			return result;
		}
		string[] array2 = array;
		foreach (string input in array2)
		{
			if (!SilentTokenRe.IsMatch(input))
			{
				return result;
			}
		}
		return array.ToList();
	}

	public static SoftwareCatalog Parse(string json, List<string> warnings = null)
	{
		using JsonDocument jsonDocument = JsonDocument.Parse(json, new JsonDocumentOptions
		{
			MaxDepth = 32
		});
		JsonElement rootElement = jsonDocument.RootElement;
		bool flag = rootElement.TryGetProperty("schema_version", out var _);
		JsonElement body = (flag ? rootElement.GetProperty("catalog") : rootElement);
		JsonElement health = ((rootElement.TryGetProperty("health", out var value2) && value2.ValueKind == JsonValueKind.Object) ? value2 : default(JsonElement));
		SoftwareCatalog softwareCatalog = new SoftwareCatalog
		{
			Schema = (int)Num(rootElement, flag ? "schema_version" : "schema"),
			Revision = Num(rootElement, "revision"),
			IssuedAt = Num(rootElement, "issued_at"),
			ExpiresAt = Num(rootElement, "expires_at"),
			RequiresFreshness = (rootElement.TryGetProperty("requires_freshness", out var value3) && value3.ValueKind == JsonValueKind.True)
		};
		if (softwareCatalog.Schema >= 2)
		{
			softwareCatalog.RequiresFreshness = true;
		}
		softwareCatalog.AvailabilityDisabled = rootElement.TryGetProperty("availability_disabled", out var value4) && value4.ValueKind == JsonValueKind.True;
		if (rootElement.TryGetProperty("availability_revoked_kids", out var value5) && value5.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value5.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.String && (item.GetString() ?? "").Trim().Length > 0)
				{
					softwareCatalog.AvailabilityRevokedKids.Add(item.GetString().Trim());
				}
			}
		}
		if (body.TryGetProperty("categories", out var value6) && value6.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item2 in value6.EnumerateArray())
			{
				if (item2.ValueKind == JsonValueKind.Object && SlugRe.IsMatch(Str(item2, "slug")))
				{
					SoftwareCategory softwareCategory = new SoftwareCategory
					{
						Slug = Str(item2, "slug"),
						NameVi = Str(item2, "name_vi"),
						NameEn = Str(item2, "name_en"),
						Order = (int)Num(item2, flag ? "sort" : "order")
					};
					if (softwareCategory.NameVi == "Bộ gõ (Việt, Trung, Nhật)")
					{
						softwareCategory.NameVi = "Bộ gõ";
					}
					if (softwareCategory.NameEn == "Input methods (Vietnamese, Chinese, Japanese)")
					{
						softwareCategory.NameEn = "Input Methods";
					}
					softwareCatalog.Categories.Add(softwareCategory);
				}
			}
		}
		if (body.TryGetProperty("packages", out var value7) && value7.ValueKind == JsonValueKind.Array)
		{
			HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
			foreach (JsonElement item3 in value7.EnumerateArray())
			{
				SoftwarePackage softwarePackage = ParsePackage(item3, health, softwareCatalog.Schema, out var why);
				if (softwarePackage == null || !hashSet.Add(softwarePackage.Slug))
				{
					warnings?.Add((why.Length > 0) ? why : "duplicate slug");
				}
				else
				{
					softwareCatalog.Packages.Add(softwarePackage);
				}
			}
		}
		softwareCatalog.BrowserExtensionGroups = BrowserExtensionParser.ParseGroups(body, warnings);
		softwareCatalog.BrowserExtensions = BrowserExtensionParser.ParseExtensions(body, warnings);
		softwareCatalog.BrowserExtensionSearch = BrowserExtensionParser.ParseSearch(body, warnings);
		return softwareCatalog;
	}

	private static SoftwarePackage ParsePackage(JsonElement e, JsonElement health, int schema, out string why)
	{
		why = "";
		if (e.ValueKind != JsonValueKind.Object)
		{
			why = "package is not an object";
			return null;
		}
		string text = Str(e, "slug");
		if (!SlugRe.IsMatch(text))
		{
			why = "bad slug";
			return null;
		}
		if (HasForbidden(e, out var field))
		{
			why = text + ": forbidden field '" + field + "'";
			return null;
		}
		SoftwarePackage softwarePackage = new SoftwarePackage
		{
			Slug = text,
			NameVi = Str(e, "name_vi"),
			NameEn = Str(e, "name_en"),
			Publisher = Str(e, "publisher"),
			Category = Str(e, "category"),
			DescriptionVi = Str(e, "description_vi"),
			DescriptionEn = Str(e, "description_en"),
			OfficialUrl = HttpsOrEmpty(Str(e, "homepage")),
			LicenseUrl = HttpsOrEmpty(Str(e, "license_url")),
			WingetId = Str(e, "winget_id"),
			IconUrl = Str(e, "icon_url"),
			MinOsBuild = (int)Num(e, "min_os_build"),
			License = ParseLicense(Str(e, "license_label")),
			ActionRaw = Str(e, "action"),
			Popular = (e.TryGetProperty("popular", out var value) && value.ValueKind == JsonValueKind.True),
			Featured = (e.TryGetProperty("featured", out var value2) && value2.ValueKind == JsonValueKind.True),
			Module = Str(e, "module")
		};
		if (softwarePackage.OfficialUrl.Length == 0)
		{
			softwarePackage.OfficialUrl = HttpsOrEmpty(Str(e, "official_url"));
		}
		if (!IsCatalogIconUrl(softwarePackage.IconUrl))
		{
			softwarePackage.IconUrl = "";
		}
		if (!IsSafeWingetId(softwarePackage.WingetId))
		{
			softwarePackage.WingetId = "";
		}
		if (e.TryGetProperty("post_install", out var value3))
		{
			softwarePackage.PostInstall = PostInstallSpec.Parse(value3);
		}
		softwarePackage.Buy = BuyLinkLogic.Parse(e);
		softwarePackage.Action = ParseAction(softwarePackage.ActionRaw);
		SoftwarePackage softwarePackage2 = softwarePackage;
		string text2 = Str(e, "lifecycle");
		if (text2 == null || text2.Length != 0)
		{
			switch (text2)
			{
			case "active":
				break;
			case "deprecated":
				goto IL_0296;
			case "vendor_changed":
				goto IL_029b;
			case "signer_changed":
				goto IL_02a0;
			default:
				goto IL_02a5;
			}
		}
		PackageLifecycle lifecycle = PackageLifecycle.Active;
		goto IL_02a8;
		IL_02a5:
		lifecycle = PackageLifecycle.Unknown;
		goto IL_02a8;
		IL_029b:
		lifecycle = PackageLifecycle.VendorChanged;
		goto IL_02a8;
		IL_0296:
		lifecycle = PackageLifecycle.Deprecated;
		goto IL_02a8;
		IL_02a0:
		lifecycle = PackageLifecycle.SignerChanged;
		goto IL_02a8;
		IL_02a8:
		softwarePackage2.Lifecycle = lifecycle;
		softwarePackage.LifecycleNote = Str(e, "lifecycle_note");
		if (softwarePackage.Lifecycle == PackageLifecycle.Deprecated)
		{
			softwarePackage.Featured = false;
		}
		if (softwarePackage.NameVi.Length == 0)
		{
			softwarePackage.NameVi = softwarePackage.NameEn;
		}
		if (softwarePackage.NameEn.Length == 0)
		{
			softwarePackage.NameEn = softwarePackage.NameVi;
		}
		if (softwarePackage.NameVi.Length == 0)
		{
			why = text + ": missing name";
			return null;
		}
		if (e.TryGetProperty("versions", out var value4) && value4.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value4.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.Object)
				{
					softwarePackage.Versions.Add(ParseVersion(item, health, schema));
				}
			}
		}
		softwarePackage.HwVendor = HwVendorLogic.Effective(HwVendorLogic.Parse(e), ((IEnumerable<SoftwareVersion>)softwarePackage.Versions).Select((Func<SoftwareVersion, IReadOnlyList<string>>)((SoftwareVersion v) => v.HwVendor)));
		return softwarePackage;
	}

	private static SoftwareVersion ParseVersion(JsonElement e, JsonElement health, int schema)
	{
		SoftwareVersion softwareVersion = new SoftwareVersion();
		softwareVersion.Version = Str(e, "version");
		softwareVersion.MinClientVersion = Str(e, "min_client_version");
		softwareVersion.ArchRaw = Str(e, "arch");
		softwareVersion.TypeRaw = Str(e, "installer_type");
		softwareVersion.Url = Str(e, "url");
		softwareVersion.Sha256 = Str(e, "sha256").ToLowerInvariant();
		softwareVersion.Size = Num(e, "size");
		softwareVersion.SignerSubject = Str(e, "signer_subject");
		softwareVersion.AllowedHosts = Hosts(e, "allowed_hosts");
		softwareVersion.WingetId = Str(e, "winget_id");
		SoftwareVersion softwareVersion2 = softwareVersion;
		string text = Str(e, "scope").Trim().ToLowerInvariant();
		bool flag = ((text == "machine" || text == "user") ? true : false);
		softwareVersion2.Scope = (flag ? Str(e, "scope").Trim().ToLowerInvariant() : "");
		softwareVersion.Status = ParseSourceStatus(e, health);
		SoftwareVersion softwareVersion3 = softwareVersion;
		softwareVersion3.Type = ParseType(softwareVersion3.TypeRaw);
		if (softwareVersion3.Type == InstallerType.MsStore)
		{
			softwareVersion3.WingetId = softwareVersion3.WingetId.ToUpperInvariant();
			if (softwareVersion3.ArchRaw.Length == 0)
			{
				softwareVersion3.ArchRaw = "neutral";
			}
		}
		softwareVersion3.Arch = ParseArch(softwareVersion3.ArchRaw);
		string v2Bad = ParseV2(e, softwareVersion3);
		if (e.TryGetProperty("detect", out var value) && value.ValueKind == JsonValueKind.Object)
		{
			softwareVersion3.Detect = new DetectRule
			{
				DisplayName = Str(value, "uninstall_display_name"),
				Publisher = Str(value, "uninstall_publisher"),
				MsiProductCode = Str(value, "msi_product_code"),
				WingetId = Str(value, "winget_id")
			};
			if (softwareVersion3.Detect.DisplayName.Length == 0)
			{
				softwareVersion3.Detect.DisplayName = Str(value, "display_name");
			}
			if (softwareVersion3.Detect.Publisher.Length == 0)
			{
				softwareVersion3.Detect.Publisher = Str(value, "publisher");
			}
		}
		if (e.TryGetProperty("fallbacks", out var value2) && value2.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value2.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.Object)
				{
					softwareVersion3.Fallbacks.Add(new FallbackSource
					{
						Url = Str(item, "url"),
						AllowedHosts = Hosts(item, "allowed_hosts"),
						Status = ParseSourceStatus(item, health)
					});
				}
			}
		}
		if (softwareVersion3.Type == InstallerType.ExeInteractive && e.TryGetProperty("silent_args", out var value3) && value3.ValueKind == JsonValueKind.String)
		{
			softwareVersion3.SilentArgs = ParseSilentArgs(value3.GetString());
		}
		softwareVersion3.Invalid = Validate(e, softwareVersion3, schema, v2Bad);
		return softwareVersion3;
	}

	public static InstallerKind ParseKind(string s)
	{
		return s switch
		{
			"" => InstallerKind.None, 
			"msi" => InstallerKind.Msi, 
			"inno" => InstallerKind.Inno, 
			"nsis" => InstallerKind.Nsis, 
			"installshield-basicmsi" => InstallerKind.InstallShieldBasicMsi, 
			"installshield-script" => InstallerKind.InstallShieldScript, 
			"burn" => InstallerKind.Burn, 
			"squirrel" => InstallerKind.Squirrel, 
			"clickonce" => InstallerKind.ClickOnce, 
			"portable-zip" => InstallerKind.PortableZip, 
			"winget-only" => InstallerKind.WingetOnly, 
			"dup" => InstallerKind.Dup, 
			_ => InstallerKind.Unknown, 
		};
	}

	private static InstallerType TypeOfKind(InstallerKind k)
	{
		switch (k)
		{
		case InstallerKind.Msi:
			return InstallerType.Msi;
		case InstallerKind.PortableZip:
			return InstallerType.ZipPortable;
		case InstallerKind.WingetOnly:
			return InstallerType.Winget;
		case InstallerKind.Inno:
		case InstallerKind.Nsis:
		case InstallerKind.InstallShieldBasicMsi:
		case InstallerKind.InstallShieldScript:
		case InstallerKind.Burn:
		case InstallerKind.Squirrel:
		case InstallerKind.Dup:
			return InstallerType.ExeInteractive;
		default:
			return InstallerType.Unknown;
		}
	}

	private static bool KindMatchesType(InstallerKind k, InstallerType t)
	{
		if (t != TypeOfKind(k))
		{
			if (t == InstallerType.WebInstaller)
			{
				return TypeOfKind(k) == InstallerType.ExeInteractive;
			}
			return false;
		}
		return true;
	}

	private static string ParseV2(JsonElement e, SoftwareVersion v)
	{
		string result = "";
		v.KindRaw = Str(e, "installer_kind").ToLowerInvariant();
		v.Kind = ParseKind(v.KindRaw);
		if (v.TypeRaw.Length == 0 && v.Kind != InstallerKind.None)
		{
			v.Type = TypeOfKind(v.Kind);
		}
		long num = Num(e, "size_bytes");
		if (num > 0)
		{
			v.Size = num;
		}
		string text = Str(e, "silent_level");
		if ((text == null || text.Length != 0) && !(text == "full"))
		{
			if (text == "progress")
			{
				v.Silent = SilentLevel.Progress;
			}
			else
			{
				result = "NEEDS_CLIENT_UPDATE";
			}
		}
		else
		{
			v.Silent = SilentLevel.Full;
		}
		if (e.TryGetProperty("noreboot", out var value) && value.ValueKind != JsonValueKind.True)
		{
			result = "NEEDS_CLIENT_UPDATE";
		}
		if (e.TryGetProperty("per_machine", out var value2))
		{
			if (value2.ValueKind == JsonValueKind.True)
			{
				v.PerMachine = true;
			}
			else if (value2.ValueKind == JsonValueKind.False)
			{
				v.PerMachine = false;
			}
			else
			{
				result = "NEEDS_CLIENT_UPDATE";
			}
		}
		v.HwVendor = HwVendorLogic.Parse(e);
		v.NeedsUserClick = e.TryGetProperty("needs_user_click", out var value3) && value3.ValueKind == JsonValueKind.True;
		if (e.TryGetProperty("download_only", out var value4))
		{
			ref bool? downloadOnly = ref v.DownloadOnly;
			bool? flag;
			if (value4.ValueKind == JsonValueKind.True)
			{
				flag = true;
			}
			else
			{
				flag = ((value4.ValueKind == JsonValueKind.False) ? new bool?(false) : new bool?(true));
			}
			downloadOnly = flag;
		}
		string text2 = Str(e, "signer_thumbprint").Replace(" ", "").ToUpperInvariant();
		if (text2.Length > 0)
		{
			if (ThumbRe.IsMatch(text2))
			{
				v.SignerThumbprint = text2;
			}
			else
			{
				result = "bad signer_thumbprint";
			}
		}
		if (e.TryGetProperty("chunk_sha256", out var value5) && value5.ValueKind == JsonValueKind.Array)
		{
			bool num2 = !e.TryGetProperty("chunk_size", out var value6) || (value6.ValueKind == JsonValueKind.Number && value6.TryGetInt64(out var value7) && value7 == 4194304);
			List<string> list = (from x in value5.EnumerateArray()
				select (x.ValueKind != JsonValueKind.String) ? "" : (x.GetString() ?? "").ToLowerInvariant()).ToList();
			if (num2 && list.All(HexRe.IsMatch) && ChunkHashes.Usable(list, v.Size))
			{
				v.ChunkSha256 = list;
			}
		}
		if (e.TryGetProperty("detection", out var value8) && value8.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value8.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.Object)
				{
					if (HasForbidden(item, out var field))
					{
						return "forbidden field '" + field + "'";
					}
					DetectionSignal detectionSignal = ParseSignal(item);
					if (detectionSignal != null)
					{
						v.Detection.Add(detectionSignal);
					}
				}
			}
		}
		return result;
	}

	private static DetectionSignal ParseSignal(JsonElement x)
	{
		DetectionSignal detectionSignal = new DetectionSignal
		{
			MinVersion = Str(x, "min_version")
		};
		switch (Str(x, "type"))
		{
		case "arp":
			detectionSignal.Type = DetectionType.Arp;
			detectionSignal.DisplayName = Str(x, "display_name");
			detectionSignal.Publisher = Str(x, "publisher");
			detectionSignal.Key = Str(x, "key");
			if ((detectionSignal.Key.Length > 0 && !GuidRe.IsMatch(detectionSignal.Key) && !NameTokenRe.IsMatch(detectionSignal.Key)) || (detectionSignal.Key.Length == 0 && detectionSignal.DisplayName.Length == 0))
			{
				return null;
			}
			return detectionSignal;
		case "msi_upgradecode":
			detectionSignal.Type = DetectionType.MsiUpgradeCode;
			detectionSignal.UpgradeCode = Str(x, "code").ToUpperInvariant();
			if (!GuidRe.IsMatch(detectionSignal.UpgradeCode))
			{
				return null;
			}
			return detectionSignal;
		case "file":
			detectionSignal.Type = DetectionType.File;
			detectionSignal.Root = Str(x, "root").ToLowerInvariant();
			detectionSignal.Path = Str(x, "path").Replace('/', '\\');
			if (!FileRoots.Contains(detectionSignal.Root) || !SafeRelativePath(detectionSignal.Path))
			{
				return null;
			}
			return detectionSignal;
		case "unins":
			detectionSignal.Type = DetectionType.Unins;
			detectionSignal.AppId = Str(x, "app_id");
			if (detectionSignal.AppId.Length <= 0 || detectionSignal.AppId.Length > 128 || (!GuidRe.IsMatch(detectionSignal.AppId) && !NameTokenRe.IsMatch(detectionSignal.AppId)))
			{
				return null;
			}
			return detectionSignal;
		case "squirrel":
			detectionSignal.Type = DetectionType.Squirrel;
			detectionSignal.Folder = Str(x, "folder");
			if (!NameTokenRe.IsMatch(detectionSignal.Folder) || detectionSignal.Folder.Contains(".."))
			{
				return null;
			}
			return detectionSignal;
		case "appx":
			detectionSignal.Type = DetectionType.Appx;
			detectionSignal.PackageName = Str(x, "name");
			if (!AppxNameRe.IsMatch(detectionSignal.PackageName))
			{
				return null;
			}
			return detectionSignal;
		default:
			return null;
		}
	}

	private static bool SafeRelativePath(string p)
	{
		if (p.Length > 0 && p.Length <= 260 && !p.Contains(':') && p.IndexOf('\0') < 0 && p[0] != '\\' && !Path.IsPathRooted(p))
		{
			return p.Split('\\').All((string seg) => seg.Length > 0 && seg != "." && seg != "..");
		}
		return false;
	}

	private static string Validate(JsonElement e, SoftwareVersion v, int schema, string v2Bad)
	{
		if (HasForbidden(e, out var field, allowSilentArgs: true))
		{
			return "forbidden field '" + field + "'";
		}
		if (v2Bad.StartsWith("forbidden", StringComparison.Ordinal))
		{
			return v2Bad;
		}
		if (e.TryGetProperty("fallbacks", out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.Object && HasForbidden(item, out field))
				{
					return "forbidden field '" + field + "'";
				}
			}
		}
		if (v.Kind == InstallerKind.Unknown || v.Kind == InstallerKind.ClickOnce)
		{
			return "NEEDS_CLIENT_UPDATE";
		}
		if (v2Bad.Length > 0)
		{
			return v2Bad;
		}
		if (v.Type == InstallerType.Unknown)
		{
			return "NEEDS_CLIENT_UPDATE";
		}
		if (v.Kind != InstallerKind.None && !KindMatchesType(v.Kind, v.Type))
		{
			return "installer_kind does not match installer_type";
		}
		bool flag = schema >= 2;
		if (flag)
		{
			InstallerType type = v.Type;
			bool flag2 = ((type == InstallerType.Winget || type == InstallerType.MsStore) ? true : false);
			flag = !flag2;
		}
		if (flag && v.Size <= 0)
		{
			return "missing size_bytes";
		}
		if (v.Arch == CpuArch.Unknown)
		{
			return "unknown arch";
		}
		if (v.Detect.MsiProductCode.Length > 0 && !GuidRe.IsMatch(v.Detect.MsiProductCode))
		{
			return "bad msi_product_code";
		}
		if (v.Type == InstallerType.Winget)
		{
			if (!IsSafeWingetId(v.WingetId))
			{
				return "bad winget_id";
			}
			return "";
		}
		if (v.Type == InstallerType.MsStore)
		{
			if (StoreInstall.IsProductId(v.WingetId))
			{
				if (v.Version.Length != 0)
				{
					return "";
				}
				return "missing version";
			}
			return "bad store product id";
		}
		if (!IsHttps(v.Url))
		{
			return "url must be https";
		}
		if (!Sha256Re.IsMatch(v.Sha256))
		{
			return "missing sha256";
		}
		if (v.AllowedHosts.Count == 0)
		{
			return "missing allowed_hosts";
		}
		if (!HostAllowed(v.Url, v.AllowedHosts))
		{
			return "url host not in allowed_hosts";
		}
		if (v.Type != InstallerType.ZipPortable && v.SignerSubject.Length == 0)
		{
			return "missing signer_subject";
		}
		foreach (FallbackSource fallback in v.Fallbacks)
		{
			if (!IsHttps(fallback.Url) || fallback.AllowedHosts.Count == 0 || !HostAllowed(fallback.Url, fallback.AllowedHosts))
			{
				fallback.Status = SourceStatus.Broken;
			}
		}
		return "";
	}

	public static bool IsSafeWingetId(string id)
	{
		if (!string.IsNullOrEmpty(id) && id.Length <= 128)
		{
			return Regex.IsMatch(id, "^[A-Za-z0-9][A-Za-z0-9._+-]*$", RegexOptions.CultureInvariant);
		}
		return false;
	}

	private static SourceStatus ParseSourceStatus(JsonElement source, JsonElement health)
	{
		long num = Num(source, "source_id");
		SourceStatus sourceStatus = ParseStatus(Str(source, "source_status"));
		if (num <= 0 || sourceStatus == SourceStatus.Broken || health.ValueKind != JsonValueKind.Object)
		{
			return sourceStatus;
		}
		SourceStatus sourceStatus2 = ParseStatus(Str(health, num.ToString(CultureInfo.InvariantCulture)));
		if ((uint)(sourceStatus2 - 2) > 1u)
		{
			return sourceStatus;
		}
		return sourceStatus2;
	}

	public static bool IsCatalogIconUrl(string url)
	{
		if (url != null)
		{
			return Regex.IsMatch(url, "\\Ahttps://hoangngocquanganh\\.com/qa98/assets/software-icons/[a-zA-Z0-9][a-zA-Z0-9._-]{0,127}\\.(png|svg)\\z", RegexOptions.CultureInvariant);
		}
		return false;
	}

	public static bool IsHttps(string url)
	{
		if (Uri.TryCreate(url, UriKind.Absolute, out Uri result) && result.Scheme == Uri.UriSchemeHttps)
		{
			return string.IsNullOrEmpty(result.UserInfo);
		}
		return false;
	}

	public static bool HostAllowed(string url, IReadOnlyCollection<string> hosts)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result) || result.Scheme != Uri.UriSchemeHttps || !result.IsDefaultPort || !string.IsNullOrEmpty(result.UserInfo))
		{
			return false;
		}
		string h = result.IdnHost.TrimEnd('.');
		return hosts?.Any((string x) => string.Equals(x, h, StringComparison.OrdinalIgnoreCase)) ?? false;
	}

	private static bool HasForbidden(JsonElement e, out string field, bool allowSilentArgs = false)
	{
		foreach (JsonProperty item in e.EnumerateObject())
		{
			if (IsForbiddenName(item.Name) && (!allowSilentArgs || !(item.Name == "silent_args")))
			{
				field = item.Name;
				return true;
			}
		}
		field = "";
		return false;
	}

	public static bool IsForbiddenName(string name)
	{
		string text = (name ?? "").ToLowerInvariant();
		if (!ForbiddenFields.Contains(text))
		{
			return text.Split('_', '-', '.').Any((string t) => ForbiddenTokens.Contains(t));
		}
		return true;
	}

	private static string HttpsOrEmpty(string url)
	{
		if (!IsHttps(url))
		{
			return "";
		}
		return url;
	}

	private static List<string> Hosts(JsonElement e, string name)
	{
		List<string> list = new List<string>();
		if (e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.String)
				{
					string text = (item.GetString() ?? "").Trim().TrimEnd('.').ToLowerInvariant();
					if (text.Length > 0 && Uri.CheckHostName(text) == UriHostNameType.Dns && !text.Contains('*'))
					{
						list.Add(text);
					}
				}
			}
		}
		return list;
	}

	private static string Str(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return (value.GetString() ?? "").Trim();
	}

	private static long Num(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value))
		{
			return 0L;
		}
		if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var value2))
		{
			return value2;
		}
		if (value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value2))
		{
			return value2;
		}
		return 0L;
	}

	public static LicenseLabel ParseLicense(string s)
	{
		return s switch
		{
			"FREE" => LicenseLabel.Free, 
			"OPEN_SOURCE" => LicenseLabel.OpenSource, 
			"TRIAL" => LicenseLabel.Trial, 
			"PAID" => LicenseLabel.Paid, 
			_ => LicenseLabel.Unknown, 
		};
	}

	public static PackageAction ParseAction(string s)
	{
		return s switch
		{
			"OFFICIAL_PAGE_ONLY" => PackageAction.OfficialPageOnly, 
			"OFFICIAL_DOWNLOAD_USER_DRIVEN" => PackageAction.OfficialDownloadUserDriven, 
			"APPROVED_DIRECT_DOWNLOAD" => PackageAction.ApprovedDirectDownload, 
			"APPROVED_INTERACTIVE_INSTALL" => PackageAction.ApprovedInteractiveInstall, 
			"APPROVED_UNATTENDED_INSTALL" => PackageAction.ApprovedUnattendedInstall, 
			"BLOCKED" => PackageAction.Blocked, 
			_ => PackageAction.Unknown, 
		};
	}

	public static InstallerType ParseType(string s)
	{
		return s switch
		{
			"MSI" => InstallerType.Msi, 
			"EXE_INTERACTIVE" => InstallerType.ExeInteractive, 
			"ZIP_PORTABLE" => InstallerType.ZipPortable, 
			"WINGET" => InstallerType.Winget, 
			"MSSTORE" => InstallerType.MsStore, 
			"MSIX" => InstallerType.Msix, 
			"WEB_INSTALLER" => InstallerType.WebInstaller, 
			_ => InstallerType.Unknown, 
		};
	}

	public static SourceStatus ParseStatus(string s)
	{
		return s switch
		{
			"HEALTHY" => SourceStatus.Healthy, 
			"DEGRADED" => SourceStatus.Degraded, 
			"BROKEN" => SourceStatus.Broken, 
			_ => SourceStatus.Unknown, 
		};
	}

	public static CpuArch ParseArch(string s)
	{
		return (s ?? "").ToLowerInvariant() switch
		{
			"x86" => CpuArch.X86, 
			"x64" => CpuArch.X64, 
			"arm64" => CpuArch.Arm64, 
			"neutral" => CpuArch.Neutral, 
			_ => CpuArch.Unknown, 
		};
	}
}
