using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SysInfoWpf.Models;

namespace SysInfoWpf.Services;

public static class HeadlessReport
{
	public const string Arg = "--collect-json";

	public const string SafeArg = "--web-safe";

	public const int SchemaVersion = 1;

	private static readonly HashSet<string> SafeDropPages = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "sw", "diag" };

	private static readonly Regex SafeDropField = new Regex("product\\s*key|khóa sản phẩm|key bản quyền|license key|oem key|key oem|ký tự cuối của key|partial product key|recovery key|mã khôi phục|serial\\s*number|serialnumber|\\bserial\\b|\\bsê-?ri\\b|số sê-?ri|số seri|\\bs/n\\b|tên người dùng|người dùng đăng nhập|user\\s*name|username|logged.?on user|tài khoản windows|registered owner|chủ sở hữu|tên máy tính|computer name|hostname|host name|tên thiết bị|device name|workgroup|domain|^tên máy$|^tài khoản$|\\bmac\\b|địa chỉ mac|physical address|địa chỉ ip|\\bip\\s*address|^ip\\b|\\bipv4\\b|\\bipv6\\b|gateway|cổng mặc định|subnet|mặt nạ mạng con|dns|dhcp|\\bssid\\b|wi-?fi đang kết nối|tên wi-?fi|bssid|mạng đang kết nối|connected network|\\buuid\\b|machine\\s*guid|installation id|sid\\b|\\bunique\\s*id\\b|batteryuniqueid|mã định danh duy nhất", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex IpInValue = new Regex("(?<![\\w.:])(?:(?:25[0-5]|2[0-4]\\d|1?\\d?\\d)\\.){3}(?:25[0-5]|2[0-4]\\d|1?\\d?\\d)(?![\\w.])|(?<![\\w:])(?:(?:[0-9a-f]{1,4}:){7}[0-9a-f]{1,4}|(?:[0-9a-f]{1,4}:)*[0-9a-f]{1,4}?::(?:[0-9a-f]{1,4}:)*[0-9a-f]{1,4})(?:%\\w+)?(?![\\w:])", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public const string ServiceTagArg = "--include-service-tag";

	private static readonly Regex IdentityField = new Regex("tên máy|computer name|host\\s*name|tên thiết bị|device name|tên người dùng|user\\s*name|tài khoản|logged.?on user|registered owner|chủ sở hữu|domain|workgroup|service\\s*tag|servicetag|express service code|asset\\s*tag|mã máy|serial|sê-?ri|seri|\\bs/n\\b|\\buuid\\b|guid|unique\\s*id|uniqueid|mã định danh duy nhất|\\bssid\\b|bssid|mạng đang kết nối|connected network|tên wi-?fi|\\bmac\\b|địa chỉ mac|physical address", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex ServiceTagField = new Regex("^service\\s*tag$|^servicetag$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex ShareDropField = new Regex("service\\s*tag|express service code|asset\\s*tag|mã máy|\\bpart\\s*number\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static string ScrubIp(string value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return value ?? "";
		}
		return Regex.Replace(IpInValue.Replace(value, ""), "\\(\\s*(?:,\\s*)*\\)", "").TrimEnd();
	}

	public static bool IsRequested(string[] args)
	{
		return args?.Any((string a) => string.Equals(a, "--collect-json", StringComparison.OrdinalIgnoreCase)) ?? false;
	}

	public static string ParseOutPath(string[] args)
	{
		if (args == null)
		{
			return null;
		}
		for (int i = 0; i < args.Length - 1; i++)
		{
			if (string.Equals(args[i], "--collect-json", StringComparison.OrdinalIgnoreCase))
			{
				string text = (args[i + 1] ?? "").Trim().Trim('"');
				if (text.Length == 0 || text.StartsWith("--", StringComparison.Ordinal))
				{
					return null;
				}
				if (!text.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
				{
					return null;
				}
				try
				{
					return Path.GetFullPath(text);
				}
				catch (Exception)
				{
					return null;
				}
			}
		}
		return null;
	}

	public static bool IsPrivate(string page, string field)
	{
		if (!SafeDropPages.Contains(page ?? ""))
		{
			return SafeDropField.IsMatch(field ?? "");
		}
		return true;
	}

	public static List<ReportRow> FilterForShare(IEnumerable<ReportRow> rows, bool safe, bool keepServiceTag = false)
	{
		List<ReportRow> list = (rows ?? Enumerable.Empty<ReportRow>()).Where((ReportRow r) => r != null).ToList();
		List<string> secrets = (from v in (from v in list.Where((ReportRow r) => Drop(r) && IdentityField.IsMatch(r.Field ?? "")).SelectMany((ReportRow r) => (r.Value ?? "").Split(new char[7] { '\\', '/', '(', ')', ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries))
				select v.Trim() into v
				where v.Length >= 4 && !Regex.IsMatch(v, "^(?i:n/?a|none|unknown|không rõ|default string|to be filled by o\\.e\\.m\\.?|system serial number|\\d{1,3}( %)?)$")
				select v).Distinct(StringComparer.OrdinalIgnoreCase)
			orderby v.Length descending
			select v).ToList();
		List<ReportRow> list2 = new List<ReportRow>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (ReportRow item in list)
		{
			string text = item.Page ?? "";
			string text2 = item.Field ?? "";
			if (text2.Length != 0 && !Drop(item))
			{
				string text3 = SecretRedactor.Scrub(item.Value ?? "");
				if (text == "net" || item.Section == "Mạng")
				{
					text3 = ScrubIp(text3);
				}
				if (!KeepTag(item))
				{
					text3 = Mask(text3);
				}
				if (hashSet.Add(text + "\u0001" + item.Section + "\u0001" + text2 + "\u0001" + text3))
				{
					bool flag = KeepTag(item);
					string url = ((flag || !Leaks(item.Url)) ? item.Url : null);
					string g = ((flag || !Leaks(item.G)) ? item.G : null);
					list2.Add(new ReportRow
					{
						Page = text,
						Section = item.Section,
						Icon = item.Icon,
						Field = text2,
						Value = text3,
						Link = item.Link,
						Hi = item.Hi,
						Url = url,
						State = item.State,
						Src = item.Src,
						Est = item.Est,
						StT = item.StT,
						Unit = item.Unit,
						Mono = item.Mono,
						Temp = item.Temp,
						G = g,
						GT = item.GT,
						Hl = item.Hl,
						Use = item.Use
					});
				}
			}
		}
		return list2;
		bool Drop(ReportRow r)
		{
			string text4 = r.Page ?? "";
			string input = r.Field ?? "";
			if (KeepTag(r))
			{
				return false;
			}
			if (!text4.StartsWith("_", StringComparison.Ordinal) && !SafeDropField.IsMatch(input) && !ShareDropField.IsMatch(input))
			{
				if (safe)
				{
					return SafeDropPages.Contains(text4);
				}
				return false;
			}
			return true;
		}
		bool KeepTag(ReportRow r)
		{
			if (keepServiceTag)
			{
				return ServiceTagField.IsMatch((r.Field ?? "").Trim());
			}
			return false;
		}
		bool Leaks(string text4)
		{
			if (!string.IsNullOrEmpty(text4))
			{
				return secrets.Any((string s) => text4.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 || text4.IndexOf(Uri.EscapeDataString(s), StringComparison.OrdinalIgnoreCase) >= 0);
			}
			return false;
		}
		string Mask(string v)
		{
			foreach (string item2 in secrets)
			{
				if (v.IndexOf(item2, StringComparison.OrdinalIgnoreCase) >= 0)
				{
					v = Regex.Replace(v, Regex.Escape(item2), "•••", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
				}
			}
			return v;
		}
	}

	public static string BuildJson(IEnumerable<ReportRow> rows, bool safe, string appVersion, bool keepServiceTag = false)
	{
		List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
		foreach (ReportRow item in FilterForShare(rows, safe, keepServiceTag))
		{
			string page = item.Page;
			string field = item.Field;
			string value = item.Value;
			string text = FirstSafeUrl(item.Url);
			string text2 = FirstSafeUrl(item.G);
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["Page"] = page,
				["Section"] = item.Section ?? "",
				["Icon"] = item.Icon ?? "",
				["Field"] = field,
				["Value"] = value,
				["Link"] = item.Link,
				["Hi"] = item.Hi,
				["Url"] = text,
				["State"] = item.State ?? "",
				["Src"] = item.Src ?? "",
				["Est"] = item.Est ?? "",
				["StT"] = item.StT ?? "",
				["Unit"] = item.Unit ?? "",
				["Mono"] = item.Mono,
				["Temp"] = item.Temp ?? "",
				["G"] = text2,
				["GT"] = ((text2.Length > 0) ? (item.GT ?? "") : ""),
				["Hl"] = item.Hl && text.Length > 0
			};
			if (item.Use.HasValue && !double.IsNaN(item.Use.Value))
			{
				dictionary["Use"] = Math.Round(Math.Max(0.0, Math.Min(100.0, item.Use.Value)), 1);
			}
			list.Add(dictionary);
		}
		return JsonSerializer.Serialize(new Dictionary<string, object>
		{
			["source"] = "hnqa-laptest",
			["schema"] = 1,
			["app"] = "CA05",
			["version"] = appVersion ?? "",
			["generated"] = DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture),
			["safe"] = safe,
			["rows"] = list
		}, new JsonSerializerOptions
		{
			WriteIndented = false
		});
	}

	private static string FirstSafeUrl(params string[] urls)
	{
		foreach (string text in urls)
		{
			if (!string.IsNullOrWhiteSpace(text) && Uri.TryCreate(text.Trim(), UriKind.Absolute, out Uri result) && (result.Scheme == Uri.UriSchemeHttps || result.Scheme == Uri.UriSchemeHttp))
			{
				return result.AbsoluteUri;
			}
		}
		return "";
	}

	public static int Run(string[] args)
	{
		string text = ParseOutPath(args);
		if (text == null)
		{
			return 2;
		}
		bool safe = args.Any((string a) => string.Equals(a, "--web-safe", StringComparison.OrdinalIgnoreCase));
		string progPath = text + ".progress";
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(text));
			WriteProgress(progPath, 0, 1);
			List<InfoRow> rows = Collector.Collect((int done, int total) =>
			{
				WriteProgress(progPath, done, total);
			});
			string contents = BuildJson(keepServiceTag: args.Any((string a) => string.Equals(a, "--include-service-tag", StringComparison.OrdinalIgnoreCase)), rows: ToReport(rows), safe: safe, appVersion: AppTelemetryService.AppVersion());
			string text2 = text + ".tmp";
			File.WriteAllText(text2, contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			File.Move(text2, text, overwrite: true);
			WriteProgress(progPath, 1, 1);
			return 0;
		}
		catch (Exception ex)
		{
			Diag.Log("Headless", "Error", "Đọc cấu hình cho web lỗi: " + Diag.Reason(ex), ex);
			try
			{
				File.WriteAllText(progPath, "error " + Diag.Reason(ex), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			}
			catch (Exception ex2)
			{
				Diag.Silent("HeadlessReport.Catch", ex2);
			}
			return 3;
		}
	}

	private static void WriteProgress(string path, int done, int total)
	{
		try
		{
			File.WriteAllText(path, done.ToString(CultureInfo.InvariantCulture) + " " + Math.Max(1, total).ToString(CultureInfo.InvariantCulture));
		}
		catch (Exception ex)
		{
			Diag.Silent("HeadlessReport.Catch", ex);
		}
	}

	public static IEnumerable<ReportRow> ToReport(IEnumerable<InfoRow> rows)
	{
		foreach (InfoRow item in rows ?? Enumerable.Empty<InfoRow>())
		{
			if (item != null)
			{
				bool hl = item.IsHyperlink && InfoRow.IsSafeWebUrl(item.NavigateUrl);
				yield return new ReportRow
				{
					Page = item.Page,
					Section = item.Section,
					Icon = item.Icon,
					Field = item.Field,
					Value = item.Value,
					Link = item.IsLink,
					Hi = item.IsHighlight,
					Url = FirstSafeUrl(item.Url, item.GoogleUrl),
					State = item.State,
					Src = item.Source,
					Est = (item.EffectiveState ?? ""),
					StT = (item.StateText ?? ""),
					Unit = (item.UnitText ?? ""),
					Mono = item.UseMono,
					Temp = (item.TempLevel ?? ""),
					G = (item.HasGoogleLookup ? item.GoogleUrl : ""),
					GT = (item.HasGoogleLookup ? item.GoogleButtonText : ""),
					Hl = hl,
					Use = item.UsedPercentage
				};
			}
		}
	}
}
