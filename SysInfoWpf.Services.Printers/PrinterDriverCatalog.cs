using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Install;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services.Printers;

public static class PrinterDriverCatalog
{
	public enum RetryKind
	{
		None,
		Retry,
		RepairThenRetry,
		WaitMsiThenRetry
	}

	public const string Typ = "printer_driver_catalog";

	public const int Schema = 1;

	public const string KindExe = "exe";

	public const string KindZipInf = "zip_inf";

	public const string KindExeSfxInf = "exe_sfx_inf";

	public const string DeviceScanner = "scanner";

	public const string ResolveEpson = "epson_dsc";

	public const string ResolveBrother = "brother_dl";

	public const string ResolveDirect = "direct";

	public const int MaxPayloadBytes = 8388608;

	public const long MaxDownloadBytes = 1073741824L;

	public const int MaxRedirects = 5;

	private static readonly Regex IdRx = new Regex("^[a-z0-9-]{3,80}$", RegexOptions.CultureInvariant);

	private static readonly Regex ShaRx = new Regex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

	private static readonly HashSet<string> Arches = new HashSet<string> { "x64", "x86", "arm64", "neutral" };

	private static readonly Dictionary<string, RetryKind> FixActions = new Dictionary<string, RetryKind>
	{
		["stop"] = RetryKind.None,
		["retry"] = RetryKind.Retry,
		["repair_retry"] = RetryKind.RepairThenRetry,
		["wait_msi_retry"] = RetryKind.WaitMsiThenRetry
	};

	private static readonly Regex AttrUrlRx = new Regex("(?:href|data-url|src|action)\\s*=\\s*[\"']([^\"'<>]+)[\"']", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex BareUrlRx = new Regex("https://[^\\s\"'<>()]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static PrinterCatalogError Verify(string envelope, LicenseKeyRing ring, long nowUnix, long minRevision, out PrinterDriverCatalogData data, out string detail, bool allowExpired = false)
	{
		data = null;
		detail = "";
		byte[] payload;
		string kid;
		switch (SignedBlob.Verify(CatalogPublishLogic.UnwrapEnvelope(envelope), ring, 8388608, out payload, out kid))
		{
		case SignedBlob.Error.NoKey:
			detail = "no key";
			return PrinterCatalogError.NoKey;
		case SignedBlob.Error.BadEnvelope:
			detail = "envelope";
			return PrinterCatalogError.BadEnvelope;
		default:
			detail = "signature";
			return PrinterCatalogError.BadSignature;
		case SignedBlob.Error.None:
		{
			string why;
			using JsonDocument jsonDocument = SignedBlob.ParsePayload(payload, kid, "printer_driver_catalog", out why);
			if (jsonDocument == null)
			{
				detail = why;
				return PrinterCatalogError.BadPayload;
			}
			JsonElement rootElement = jsonDocument.RootElement;
			long num = SignedBlob.Num(rootElement, "schema");
			if (num != 1)
			{
				detail = "schema " + num;
				return PrinterCatalogError.UnsupportedSchema;
			}
			PrinterDriverCatalogData c = new PrinterDriverCatalogData
			{
				Revision = SignedBlob.Num(rootElement, "revision"),
				IssuedAt = SignedBlob.Num(rootElement, "issued_at"),
				ExpiresAt = SignedBlob.Num(rootElement, "expires_at")
			};
			if (c.Revision <= 0 || c.IssuedAt <= 0 || c.ExpiresAt <= c.IssuedAt)
			{
				detail = "revision / time fields";
				return PrinterCatalogError.BadPayload;
			}
			if (c.IssuedAt > nowUnix + 600)
			{
				detail = "issued_at in the future";
				return PrinterCatalogError.NotYetValid;
			}
			if (c.ExpiresAt - c.IssuedAt > 2678400)
			{
				detail = "validity too long";
				return PrinterCatalogError.ValidityTooLong;
			}
			if (!allowExpired && nowUnix >= c.ExpiresAt)
			{
				detail = "expired";
				return PrinterCatalogError.Expired;
			}
			if (c.Revision < minRevision)
			{
				detail = $"revision {c.Revision} < {minRevision}";
				return PrinterCatalogError.Rollback;
			}
			if (!rootElement.TryGetProperty("drivers", out var value) || value.ValueKind != JsonValueKind.Array || !rootElement.TryGetProperty("models", out var value2) || value2.ValueKind != JsonValueKind.Array)
			{
				detail = "drivers / models";
				return PrinterCatalogError.BadPayload;
			}
			foreach (JsonElement item in value.EnumerateArray())
			{
				PrinterDriver printerDriver = ParseDriver(item, out var bad);
				if (printerDriver == null)
				{
					c.Warnings.Add("driver skipped: " + bad);
				}
				else if (c.Driver(printerDriver.Id) != null)
				{
					c.Warnings.Add("duplicate driver id: " + printerDriver.Id);
				}
				else
				{
					c.Drivers.Add(printerDriver);
				}
			}
			foreach (JsonElement item2 in value2.EnumerateArray())
			{
				if (item2.ValueKind == JsonValueKind.Object)
				{
					PrinterModel printerModel = new PrinterModel
					{
						Brand = SignedBlob.Str(item2, "brand"),
						Model = SignedBlob.Str(item2, "model"),
						Names = Strs(item2, "names"),
						Hwids = (from h in Strs(item2, "hwids").Select(NormHwid)
							where h.Length >= 6
							select h).ToList(),
						Mdl = Strs(item2, "mdl"),
						Drivers = (from id in Strs(item2, "drivers")
							where c.Driver(id) != null
							select id).ToList(),
						Scanner = IsScannerDevice(item2)
					};
					if (printerModel.Model.Length == 0)
					{
						c.Warnings.Add("model without name");
					}
					else
					{
						c.Models.Add(printerModel);
					}
				}
			}
			c.Fixes = ParseFixes(rootElement, c.Warnings);
			data = c;
			return PrinterCatalogError.None;
		}
		}
	}

	public static List<PrinterFixRule> ParseFixes(JsonElement root, List<string> warnings)
	{
		List<PrinterFixRule> list = new List<PrinterFixRule>();
		if (!root.TryGetProperty("fixes", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return list;
		}
		foreach (JsonElement item in value.EnumerateArray())
		{
			if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("code", out var value2) || value2.ValueKind != JsonValueKind.Number || !value2.TryGetInt64(out var value3) || !FixActions.TryGetValue(SignedBlob.Str(item, "action"), out var value4))
			{
				warnings?.Add("fix skipped");
				continue;
			}
			int ic = (int)value3;
			if (!list.Any((PrinterFixRule x) => x.Code == ic))
			{
				list.Add(new PrinterFixRule
				{
					Code = ic,
					Action = value4,
					Vi = Cut(SignedBlob.Str(item, "vi")),
					En = Cut(SignedBlob.Str(item, "en")),
					HintVi = Cut(SignedBlob.Str(item, "hint_vi")),
					HintEn = Cut(SignedBlob.Str(item, "hint_en"))
				});
				if (list.Count >= 200)
				{
					break;
				}
			}
		}
		return list;
		static string Cut(string s)
		{
			if (s.Length <= 400)
			{
				return s;
			}
			return s.Substring(0, 400);
		}
	}

	public static PrinterFixRule FixFor(IReadOnlyList<PrinterFixRule> rules, int exitCode)
	{
		return rules?.FirstOrDefault((PrinterFixRule x) => x.Code == exitCode && exitCode != 0);
	}

	private static bool IsScannerDevice(JsonElement e)
	{
		return string.Equals(SignedBlob.Str(e, "device"), "scanner", StringComparison.OrdinalIgnoreCase);
	}

	private static List<string> Strs(JsonElement e, string name)
	{
		List<string> list = new List<string>();
		if (e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
				{
					list.Add(item.GetString().Trim());
				}
			}
		}
		return list;
	}

	private static PrinterDriver ParseDriver(JsonElement e, out string bad)
	{
		bad = "";
		if (e.ValueKind != JsonValueKind.Object)
		{
			bad = "not object";
			return null;
		}
		PrinterDriver printerDriver = new PrinterDriver
		{
			Id = SignedBlob.Str(e, "id"),
			Brand = SignedBlob.Str(e, "brand"),
			Title = SignedBlob.Str(e, "title"),
			Version = SignedBlob.Str(e, "version"),
			Os = (from s in Strs(e, "os")
				select s.ToLowerInvariant()).ToList(),
			Arch = SignedBlob.Str(e, "arch").ToLowerInvariant(),
			Kind = SignedBlob.Str(e, "kind"),
			Url = SignedBlob.Str(e, "url"),
			Hosts = Strs(e, "hosts"),
			Sha256 = SignedBlob.Str(e, "sha256").ToLowerInvariant(),
			Size = SignedBlob.Num(e, "size"),
			SignerCn = SignedBlob.Str(e, "signer_cn"),
			SilentArgs = SignedBlob.Str(e, "silent_args"),
			InfDriverNames = Strs(e, "inf_driver_names"),
			Universal = (e.TryGetProperty("universal", out var value) && value.ValueKind == JsonValueKind.True),
			Tested = (e.TryGetProperty("tested", out var value2) && value2.ValueKind == JsonValueKind.True),
			SourcePage = SignedBlob.Str(e, "source_page"),
			MirrorUrl = SignedBlob.Str(e, "mirror_url"),
			MirrorHosts = Strs(e, "mirror_hosts"),
			Scanner = IsScannerDevice(e)
		};
		if (e.TryGetProperty("resolve", out var value3) && value3.ValueKind == JsonValueKind.Object)
		{
			printerDriver.Resolve = new PrinterDriverResolve
			{
				Type = SignedBlob.Str(value3, "type"),
				Page = SignedBlob.Str(value3, "page"),
				FileHosts = Strs(value3, "file_hosts"),
				Want = SignedBlob.Str(value3, "want").ToLowerInvariant()
			};
		}
		if (!IdRx.IsMatch(printerDriver.Id))
		{
			bad = "id";
			return null;
		}
		if (printerDriver.Kind != "exe" && printerDriver.Kind != "zip_inf" && printerDriver.Kind != "exe_sfx_inf")
		{
			bad = printerDriver.Id + ": kind";
			return null;
		}
		if (!Arches.Contains(printerDriver.Arch))
		{
			bad = printerDriver.Id + ": arch";
			return null;
		}
		if (printerDriver.Sha256.Length > 0 && !ShaRx.IsMatch(printerDriver.Sha256))
		{
			bad = printerDriver.Id + ": sha256";
			return null;
		}
		if (printerDriver.NeedsSigner && printerDriver.SignerCn.Length == 0)
		{
			bad = printerDriver.Id + ": signer_cn";
			return null;
		}
		if (printerDriver.Resolve != null)
		{
			if ((printerDriver.Resolve.Type != "epson_dsc" && printerDriver.Resolve.Type != "brother_dl" && printerDriver.Resolve.Type != "direct") || printerDriver.Resolve.FileHosts.Count == 0 || !Uri.TryCreate(printerDriver.Resolve.Page, UriKind.Absolute, out Uri result) || !SoftwareCatalogParser.HostAllowed(printerDriver.Resolve.Page, new string[1] { result.IdnHost }) || printerDriver.Kind == "zip_inf")
			{
				bad = printerDriver.Id + ": resolve";
				return null;
			}
		}
		else
		{
			if (!SoftwareCatalogParser.HostAllowed(printerDriver.Url, printerDriver.Hosts))
			{
				bad = printerDriver.Id + ": url / hosts";
				return null;
			}
			if (printerDriver.Sha256.Length == 0)
			{
				bad = printerDriver.Id + ": sha256 required";
				return null;
			}
		}
		if (printerDriver.MirrorUrl.Length > 0 && (printerDriver.Sha256.Length == 0 || !SoftwareCatalogParser.HostAllowed(printerDriver.MirrorUrl, printerDriver.MirrorHosts)))
		{
			printerDriver.MirrorUrl = "";
			printerDriver.MirrorHosts.Clear();
		}
		return printerDriver;
	}

	public static string NormHwid(string s)
	{
		return Regex.Replace(s ?? "", "\\s+", "").ToUpperInvariant();
	}

	public static string NormName(string s)
	{
		return Regex.Replace((s ?? "").ToUpperInvariant(), "[^A-Z0-9]", "");
	}

	private static string StripBrand(string norm, string brand)
	{
		string text = NormName(brand);
		if (text == "HP")
		{
			string[] array = new string[2] { "HEWLETTPACKARD", "HP" };
			foreach (string text2 in array)
			{
				if (norm.StartsWith(text2, StringComparison.Ordinal) && norm.Length > text2.Length)
				{
					return norm.Substring(text2.Length);
				}
			}
		}
		if (text.Length <= 0 || !norm.StartsWith(text, StringComparison.Ordinal) || norm.Length <= text.Length)
		{
			return norm;
		}
		return norm.Substring(text.Length);
	}

	public static (PrinterModel Model, PrinterMatchKind Kind) MatchModel(PrinterDriverCatalogData c, IEnumerable<string> hardwareIds, string mdl, string brand, string name, bool? scanner = null)
	{
		if (c == null)
		{
			return (Model: null, Kind: PrinterMatchKind.None);
		}
		List<PrinterModel> models = ((!scanner.HasValue) ? c.Models : c.Models.Where((PrinterModel m) => m.Scanner == scanner.Value).ToList());
		List<string> source = (from text in (hardwareIds ?? Enumerable.Empty<string>()).Select(NormHwid)
			where text.Length > 0
			select text).ToList();
		PrinterModel printerModel = null;
		int num = 0;
		foreach (PrinterModel item in models)
		{
			foreach (string h in item.Hwids)
			{
				if (h.Length > num && source.Any((string id) => id.StartsWith(h, StringComparison.Ordinal)))
				{
					printerModel = item;
					num = h.Length;
				}
			}
		}
		if (printerModel != null)
		{
			return (Model: printerModel, Kind: PrinterMatchKind.HardwareId);
		}
		string nm = NormName(mdl);
		if (nm.Length > 0)
		{
			PrinterModel printerModel2 = models.FirstOrDefault((PrinterModel m) => m.Mdl.Any((string x) => NormName(x) == nm)) ?? models.FirstOrDefault((PrinterModel m) => m.Mdl.Any((string x) => StripBrand(NormName(x), m.Brand) == StripBrand(nm, m.Brand))) ?? (from x in models.SelectMany((PrinterModel m) => m.Mdl.Select((string x) => (m: m, k: StripBrand(NormName(x), m.Brand))))
				where x.k.Length >= 4 && StripBrand(nm, x.m.Brand).StartsWith(x.k, StringComparison.Ordinal)
				orderby x.k.Length descending
				select x.m).FirstOrDefault();
			if (printerModel2 != null)
			{
				return (Model: printerModel2, Kind: PrinterMatchKind.Mdl);
			}
		}
		string[] array = new string[2] { name, mdl };
		foreach (string s in array)
		{
			string n = NormName(s);
			string bb;
			if (n.Length >= 3)
			{
				bb = NormName(brand);
				(PrinterModel, string) tuple = Cands().FirstOrDefault(((PrinterModel M, string Cand) x) => x.Cand.Length > 0 && (x.Cand == StripBrand(n, x.M.Brand) || x.Cand == n));
				if (tuple.Item1 != null)
				{
					return (Model: tuple.Item1, Kind: PrinterMatchKind.Name);
				}
				(PrinterModel, string) tuple2 = (from x in Cands()
					where x.Cand.Length >= 4 && StripBrand(n, x.M.Brand).Contains(x.Cand)
					orderby x.Cand.Length descending
					select x).FirstOrDefault();
				if (tuple2.Item1 != null)
				{
					return (Model: tuple2.Item1, Kind: PrinterMatchKind.Name);
				}
			}
			bool BrandOk(PrinterModel m)
			{
				if (bb.Length != 0 && NormName(m.Brand).Length != 0 && !(NormName(m.Brand) == bb))
				{
					return n.Contains(NormName(m.Brand));
				}
				return true;
			}
			IEnumerable<(PrinterModel M, string Cand)> Cands()
			{
				return models.Where(BrandOk).SelectMany((PrinterModel m) => from x in m.Names.Append(m.Model)
					select (m: m, StripBrand(NormName(x), m.Brand)));
			}
		}
		return (Model: null, Kind: PrinterMatchKind.None);
	}

	public static List<PrinterModel> Suggest(PrinterDriverCatalogData c, string typed, int max = 12, bool? scanner = null)
	{
		string q = NormName(typed);
		if (c == null || q.Length == 0)
		{
			return new List<PrinterModel>();
		}
		return (from x in (from m in c.Models
				where !scanner.HasValue || m.Scanner == scanner.Value
				select (m: m, s: (from x in m.Names.Append(m.Model).Append(m.Display).Select(NormName)
					select (!x.StartsWith(q, StringComparison.Ordinal) && !StripBrand(x, m.Brand).StartsWith(q, StringComparison.Ordinal)) ? (x.Contains(q) ? 1 : 0) : 2).Max()) into x
				where x.s > 0
				orderby x.s descending
				select x).ThenBy(((PrinterModel m, int s) x) => x.m.Display, StringComparer.OrdinalIgnoreCase).Take(max)
			select x.m).ToList();
	}

	public static PrinterDriver PickDriver(PrinterDriverCatalogData c, PrinterModel m, string os, string arch, bool? scanner = null)
	{
		if (c == null || m == null)
		{
			return null;
		}
		return (from x in m.Drivers.Select((string id, int i) => (d: c.Driver(id), i: i))
			where x.d != null && (x.d.Os.Count == 0 || x.d.Os.Contains(os)) && (x.d.Arch == arch || x.d.Arch == "neutral") && (!scanner.HasValue || x.d.Scanner == scanner.Value)
			orderby x.d.Universal ? 1 : 0, (!(x.d.Arch == arch)) ? 1 : 0, x.i
			select x.d).FirstOrDefault();
	}

	public static string OsKey(int build)
	{
		if (build < 22000)
		{
			return "win10";
		}
		return "win11";
	}

	public static string ArchKey(Architecture a)
	{
		return a switch
		{
			Architecture.X86 => "x86", 
			Architecture.Arm64 => "arm64", 
			_ => "x64", 
		};
	}

	public static List<(string Url, List<string> Hosts, bool Mirror)> Sources(PrinterDriver d, string resolvedUrl = null)
	{
		List<(string, List<string>, bool)> list = new List<(string, List<string>, bool)>();
		if (d == null)
		{
			return list;
		}
		if (d.Resolve != null)
		{
			if (!string.IsNullOrEmpty(resolvedUrl))
			{
				list.Add((resolvedUrl, d.Resolve.FileHosts, false));
			}
		}
		else
		{
			list.Add((d.Url, d.Hosts, false));
		}
		if (d.MirrorUrl.Length > 0 && d.Sha256.Length > 0)
		{
			list.Add((d.MirrorUrl, d.MirrorHosts, true));
		}
		return list;
	}

	public static bool PinApplies(PrinterDriver d, bool fromMirror)
	{
		if (d.Sha256.Length > 0)
		{
			if (!fromMirror)
			{
				return d.Resolve == null;
			}
			return true;
		}
		return false;
	}

	public static bool IsSignatureBlockExit(int exitCode)
	{
		if (exitCode != -536870353 && exitCode != -2146762487 && exitCode != -2146762496)
		{
			return exitCode == -536870329;
		}
		return true;
	}

	public static RetryKind RetryAfter(PrinterDriverError e, int exitCode = 0, IReadOnlyList<PrinterFixRule> rules = null)
	{
		switch (e)
		{
		case PrinterDriverError.Network:
			return RetryKind.Retry;
		default:
			return RetryKind.None;
		case PrinterDriverError.InstallFailed:
		{
			PrinterFixRule printerFixRule = FixFor(rules, exitCode);
			if (printerFixRule != null)
			{
				return printerFixRule.Action;
			}
			switch (exitCode)
			{
			case 1618:
				return RetryKind.WaitMsiThenRetry;
			default:
				if (!IsSignatureBlockExit(exitCode))
				{
					return RetryKind.RepairThenRetry;
				}
				goto case 1223;
			case 1223:
			case 1602:
				return RetryKind.None;
			}
		}
		}
	}

	public static bool ShouldTryMirror(PrinterDriverError e)
	{
		if (e != PrinterDriverError.Network)
		{
			return e == PrinterDriverError.NotFound;
		}
		return true;
	}

	public static PrinterDriverError CheckFile(PrinterDriver d, string actualSha, long actualSize, SignatureCheck sig, bool fromMirror = false)
	{
		if (PinApplies(d, fromMirror))
		{
			if (d.Size > 0 && actualSize != d.Size)
			{
				return PrinterDriverError.SizeMismatch;
			}
			if (!string.Equals(d.Sha256, (actualSha ?? "").ToLowerInvariant(), StringComparison.Ordinal))
			{
				return PrinterDriverError.HashMismatch;
			}
		}
		else if (d.Resolve == null)
		{
			return PrinterDriverError.HashMismatch;
		}
		if (d.NeedsSigner)
		{
			if (sig == null || sig.Failure == SignatureFailure.NoSignature)
			{
				return PrinterDriverError.Unsigned;
			}
			if (!sig.Trusted || sig.Failure != SignatureFailure.None)
			{
				return PrinterDriverError.BadSignature;
			}
			if (!SignerOk(sig.Subject, d.SignerCn))
			{
				return PrinterDriverError.SignerMismatch;
			}
		}
		return PrinterDriverError.None;
	}

	public static bool SignerOk(string subject, string expected)
	{
		if (!string.IsNullOrWhiteSpace(expected))
		{
			if (!expected.Contains('='))
			{
				return string.Equals(SoftwareInstallEngine.CommonName(subject), expected.Trim(), StringComparison.OrdinalIgnoreCase);
			}
			return SoftwareInstallEngine.SignerMatches(subject, expected);
		}
		return false;
	}

	public static string ErrorText(PrinterDriverError e)
	{
		return e switch
		{
			PrinterDriverError.None => L("Xong.", "Done."), 
			PrinterDriverError.HostNotAllowed => L("Link tải không thuộc máy chủ được phép — đã chặn.", "Download link is not on an allowed host — blocked."), 
			PrinterDriverError.Network => L("Không tải được (mạng / máy chủ hãng lỗi).", "Download failed (network / vendor server error)."), 
			PrinterDriverError.NotFound => L("Máy chủ hãng báo không còn tệp (404).", "The vendor server no longer has the file (404)."), 
			PrinterDriverError.NotAnInstaller => L("Máy chủ trả trang web thay vì tệp driver.", "The server returned a web page instead of the driver file."), 
			PrinterDriverError.SizeMismatch => L("Cỡ tệp tải về không khớp danh mục — đã xoá.", "Downloaded file size does not match the catalog — deleted."), 
			PrinterDriverError.HashMismatch => L("Mã SHA-256 không khớp danh mục — tệp có thể bị sửa, đã xoá.", "SHA-256 does not match the catalog — the file may be tampered, deleted."), 
			PrinterDriverError.Unsigned => L("Bộ cài không có chữ ký số — đã chặn.", "Installer is not digitally signed — blocked."), 
			PrinterDriverError.BadSignature => L("Chữ ký số của bộ cài không hợp lệ — đã chặn.", "Installer signature is not valid — blocked."), 
			PrinterDriverError.SignerMismatch => L("Bộ cài không do đúng hãng ký — đã chặn.", "Installer is not signed by the expected vendor — blocked."), 
			PrinterDriverError.NoLink => L("Không tìm thấy link tải trên trang hãng.", "No download link found on the vendor page."), 
			PrinterDriverError.UnsafeArchive => L("Tệp nén có đường dẫn không an toàn — đã chặn.", "Archive contains unsafe paths — blocked."), 
			PrinterDriverError.NoInf => L("Gói driver không có tệp INF.", "The driver package has no INF file."), 
			PrinterDriverError.InstallFailed => L("Cài driver không thành công.", "Driver installation failed."), 
			PrinterDriverError.Cancelled => L("Đã dừng.", "Stopped."), 
			PrinterDriverError.NotElevated => L("Cần chạy CA05 bằng quyền quản trị để cài driver.", "Run CA05 as administrator to install drivers."), 
			_ => L("Loại driver này chưa hỗ trợ cài tự động.", "This driver type cannot be installed automatically yet."), 
		};
	}

	public static string ExtractResolvedLink(string html, string pageUrl, IReadOnlyCollection<string> fileHosts, string want = null)
	{
		if (string.IsNullOrEmpty(html) || !Uri.TryCreate(pageUrl, UriKind.Absolute, out Uri result))
		{
			return "";
		}
		bool flag = WantsScanner(want);
		List<string> list = new List<string>();
		foreach (Match item in AttrUrlRx.Matches(html))
		{
			if (!flag || ScanLink(html, item))
			{
				list.Add(item.Groups[1].Value);
			}
		}
		foreach (Match item2 in BareUrlRx.Matches(html))
		{
			if (!flag || ScanLink(html, item2))
			{
				list.Add(item2.Value);
			}
		}
		List<string> list2 = new List<string>();
		foreach (string item3 in list)
		{
			string relativeUri = WebUtility.HtmlDecode(item3).Trim();
			if (Uri.TryCreate(result, relativeUri, out Uri result2))
			{
				string absoluteUri = result2.AbsoluteUri;
				if (SoftwareCatalogParser.HostAllowed(absoluteUri, fileHosts) && !list2.Contains(absoluteUri))
				{
					list2.Add(absoluteUri);
				}
			}
		}
		return list2.FirstOrDefault((string x) => new Uri(x).AbsolutePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) ?? list2.FirstOrDefault((string x) => new Uri(x).AbsolutePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) ?? "";
	}

	public static PrinterDriverError ExtractZip(string zipFile, string dir)
	{
		try
		{
			using ZipArchive zipArchive = ZipFile.OpenRead(zipFile);
			if (zipArchive.Entries.Count > 20000 || zipArchive.Entries.Sum((ZipArchiveEntry e) => e.Length) > 4294967296L)
			{
				return PrinterDriverError.UnsafeArchive;
			}
			List<(ZipArchiveEntry, string)> list = new List<(ZipArchiveEntry, string)>();
			foreach (ZipArchiveEntry entry in zipArchive.Entries)
			{
				if (!SoftwareInstallEngine.SafeEntryTarget(dir, entry.FullName, out var target))
				{
					return PrinterDriverError.UnsafeArchive;
				}
				list.Add((entry, target));
			}
			foreach (var (zipArchiveEntry, text) in list)
			{
				if (zipArchiveEntry.FullName.EndsWith("/", StringComparison.Ordinal) || zipArchiveEntry.FullName.EndsWith("\\", StringComparison.Ordinal))
				{
					Directory.CreateDirectory(text);
					continue;
				}
				Directory.CreateDirectory(Path.GetDirectoryName(text));
				zipArchiveEntry.ExtractToFile(text, overwrite: false);
			}
			return (!Directory.EnumerateFiles(dir, "*.inf", SearchOption.AllDirectories).Any()) ? PrinterDriverError.NoInf : PrinterDriverError.None;
		}
		catch (InvalidDataException)
		{
			return PrinterDriverError.UnsafeArchive;
		}
		catch (IOException)
		{
			return PrinterDriverError.InstallFailed;
		}
		catch (UnauthorizedAccessException)
		{
			return PrinterDriverError.InstallFailed;
		}
	}

	public static string NextResolvePage(string html, string pageUrl, string want = null)
	{
		if (string.IsNullOrEmpty(html) || !Uri.TryCreate(pageUrl, UriKind.Absolute, out Uri result))
		{
			return "";
		}
		bool flag = WantsScanner(want);
		foreach (Match item in AttrUrlRx.Matches(html))
		{
			if ((!flag || ScanLink(html, item)) && Uri.TryCreate(result, WebUtility.HtmlDecode(item.Groups[1].Value).Trim(), out Uri result2) && result2.Scheme == Uri.UriSchemeHttps && string.Equals(result2.IdnHost, result.IdnHost, StringComparison.OrdinalIgnoreCase) && result2.AbsolutePath.IndexOf("DriverDownloadInfo", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return result2.AbsoluteUri;
			}
		}
		return "";
	}

	private static bool WantsScanner(string want)
	{
		return string.Equals(want, "scanner", StringComparison.OrdinalIgnoreCase);
	}

	private static bool ScanLink(string html, Match m)
	{
		if (m.Value.IndexOf("scan", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return true;
		}
		int num = m.Index + m.Length;
		int num2 = html.IndexOf("</a>", num, Math.Min(400, html.Length - num), StringComparison.OrdinalIgnoreCase);
		if (num2 > num)
		{
			return html.IndexOf("scan", num, num2 - num, StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return false;
	}

	public static async Task<(PrinterDriverError Error, string Body)> GetPageAsync(HttpClient http, string url, IReadOnlyCollection<string> hosts, CancellationToken ct)
	{
		var (printerDriverError, httpResponseMessage) = await FollowAsync(http, url, hosts, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (printerDriverError != PrinterDriverError.None)
		{
			return (Error: printerDriverError, Body: "");
		}
		using (httpResponseMessage)
		{
			if (httpResponseMessage.Content.Headers.ContentLength > 2097152)
			{
				return (Error: PrinterDriverError.NoLink, Body: "");
			}
			using Stream src = await httpResponseMessage.Content.ReadAsStreamAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			using MemoryStream ms = new MemoryStream();
			byte[] buf = new byte[81920];
			int num;
			while ((num = await src.ReadAsync(buf.AsMemory(0, buf.Length), ct).ConfigureAwait(continueOnCapturedContext: false)) > 0)
			{
				if (ms.Length + num > 2097152)
				{
					return (Error: PrinterDriverError.NoLink, Body: "");
				}
				ms.Write(buf, 0, num);
			}
			return (Error: PrinterDriverError.None, Body: Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length));
		}
	}

	public static async Task<PrinterDriverError> DownloadAsync(HttpClient http, string url, IReadOnlyCollection<string> hosts, string dest, long expectedSize, IProgress<double> progress, CancellationToken ct)
	{
		var (printerDriverError, httpResponseMessage) = await FollowAsync(http, url, hosts, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (printerDriverError != PrinterDriverError.None)
		{
			return printerDriverError;
		}
		using (httpResponseMessage)
		{
			long? total = httpResponseMessage.Content.Headers.ContentLength ?? ((expectedSize > 0) ? new long?(expectedSize) : ((long?)null));
			long cap = ((expectedSize > 0) ? expectedSize : 1073741824);
			if (total > cap)
			{
				return PrinterDriverError.SizeMismatch;
			}
			try
			{
				using Stream src = await httpResponseMessage.Content.ReadAsStreamAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				using FileStream dst = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None);
				byte[] buf = new byte[81920];
				long done = 0L;
				bool sniffed = false;
				int num;
				while ((num = await src.ReadAsync(buf.AsMemory(0, buf.Length), ct).ConfigureAwait(continueOnCapturedContext: false)) > 0)
				{
					if (!sniffed)
					{
						sniffed = true;
						if (SoftwareInstallEngine.LooksLikeHtml(buf, Math.Min(num, 64)))
						{
							return PrinterDriverError.NotAnInstaller;
						}
					}
					done += num;
					if (done > cap)
					{
						return PrinterDriverError.SizeMismatch;
					}
					await dst.WriteAsync(buf.AsMemory(0, num), ct).ConfigureAwait(continueOnCapturedContext: false);
					if (total > 0)
					{
						progress?.Report(Math.Min(1.0, (double)done / (double)total.Value));
					}
				}
				return (done == 0L) ? PrinterDriverError.Network : PrinterDriverError.None;
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				return PrinterDriverError.Cancelled;
			}
			catch (Exception ex2) when (ex2 is HttpRequestException || ex2 is IOException || ex2 is OperationCanceledException)
			{
				return PrinterDriverError.Network;
			}
		}
	}

	private static async Task<(PrinterDriverError, HttpResponseMessage)> FollowAsync(HttpClient http, string url, IReadOnlyCollection<string> hosts, CancellationToken ct)
	{
		string cur = url;
		int hop = 0;
		HttpResponseMessage httpResponseMessage;
		int statusCode;
		while (true)
		{
			if (!SoftwareCatalogParser.HostAllowed(cur, hosts))
			{
				return (PrinterDriverError.HostNotAllowed, null);
			}
			if (hop > 5)
			{
				return (PrinterDriverError.Network, null);
			}
			try
			{
				httpResponseMessage = await http.SendAsync(new HttpRequestMessage(HttpMethod.Get, cur), HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				return (PrinterDriverError.Cancelled, null);
			}
			catch (Exception ex2) when (ex2 is HttpRequestException || ex2 is OperationCanceledException || ex2 is IOException)
			{
				return (PrinterDriverError.Network, null);
			}
			statusCode = (int)httpResponseMessage.StatusCode;
			if (((uint)(statusCode - 301) > 2u && (uint)(statusCode - 307) > 1u) || 1 == 0)
			{
				break;
			}
			Uri location = httpResponseMessage.Headers.Location;
			httpResponseMessage.Dispose();
			if (location == null)
			{
				return (PrinterDriverError.Network, null);
			}
			cur = new Uri(new Uri(cur), location).AbsoluteUri;
			hop++;
		}
		switch (statusCode)
		{
		case 404:
		case 410:
			httpResponseMessage.Dispose();
			return (PrinterDriverError.NotFound, null);
		default:
			httpResponseMessage.Dispose();
			return (PrinterDriverError.Network, null);
		case 200:
			return (PrinterDriverError.None, httpResponseMessage);
		}
	}
}
