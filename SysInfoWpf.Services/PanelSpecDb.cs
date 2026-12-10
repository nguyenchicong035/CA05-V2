using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class PanelSpecDb
{
	public sealed class PanelTypeResult
	{
		public string Text { get; set; } = "";

		public string State { get; set; } = "";

		public string Source { get; set; } = "";

		public ProvenanceSource? SourceKey { get; set; }

		public bool Known => State != "NA";
	}

	private static volatile List<PanelSpec> _all;

	private static string _source;

	public const string KeywordReportPrefix = "KW: ";

	private static readonly Regex RxRes = new Regex("(\\d{3,4})\\s*[x×*]\\s*(\\d{3,4})");

	public const string NeedLookupText = "Cần tra cứu đối chiếu";

	public static string Source
	{
		get
		{
			_ = All;
			return _source ?? "";
		}
	}

	public static int Count => All.Count;

	private static List<PanelSpec> All
	{
		get
		{
			List<PanelSpec> all = _all;
			if (all != null)
			{
				return all;
			}
			List<PanelSpec> list = new List<PanelSpec>();
			string source = "";
			try
			{
				byte[] array = HwDbCache.TryReadVerified("panel", out var version);
				if (array != null)
				{
					list = Parse(array);
					if (list.Count > 0)
					{
						source = "Dữ liệu tấm nền CA05 (bộ panel v" + version.ToString(CultureInfo.InvariantCulture) + ", theo datasheet hãng)";
					}
				}
			}
			catch (Exception)
			{
				list = new List<PanelSpec>();
			}
			_source = source;
			_all = list;
			return list;
		}
	}

	public static void Reload()
	{
		_all = null;
	}

	public static string BuildKeyword(string monitorName, string monitorId, string descriptor, string monitorType, string brand = null, string panelCode = null)
	{
		List<string> parts = new List<string>();
		Add(monitorName);
		Add(monitorId);
		Add(descriptor);
		Add(monitorType);
		string s = string.Join(" ", parts);
		string text = (panelCode ?? "").Trim();
		if (text.Length >= 5 && NormKey(s).IndexOf(NormKey(text), StringComparison.Ordinal) < 0)
		{
			parts.Insert(0, text);
		}
		string text2 = (brand ?? "").Trim();
		if ((string.IsNullOrWhiteSpace(monitorName) || monitorName.Trim().StartsWith("N/A", StringComparison.OrdinalIgnoreCase)) && text2.Length > 0 && text2.IndexOf("không", StringComparison.OrdinalIgnoreCase) < 0 && !string.Join(" ", parts).StartsWith(text2, StringComparison.OrdinalIgnoreCase))
		{
			parts.Insert(0, text2);
		}
		return string.Join(" ", parts);
		void Add(string v)
		{
			string text3 = Regex.Replace(v ?? "", "\\s+", " ").Trim();
			if (text3.Length != 0 && !text3.StartsWith("N/A", StringComparison.OrdinalIgnoreCase))
			{
				parts.Add(text3);
			}
		}
	}

	public static string KeywordKey(string keyword)
	{
		string text = NormKey(keyword);
		if (text.Length < 5)
		{
			return "";
		}
		text = "KW" + text;
		if (text.Length <= 64)
		{
			return text;
		}
		return text.Substring(0, 64);
	}

	public static string NormKey(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		string text = s.ToUpperInvariant();
		foreach (char c in text)
		{
			if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.ToString();
	}

	public static List<PanelSpec> Parse(byte[] gz)
	{
		(string[], List<string[]>) tuple = HwDbCache.ParseTsvGz(gz);
		string[] cols = tuple.Item1;
		List<string[]> item = tuple.Item2;
		int num = Ix("Key");
		int num2 = Ix("Model");
		int num3 = Ix("Nits");
		if (num < 0 || num2 < 0 || num3 < 0)
		{
			throw new InvalidDataException("Thiếu cột Key / Model / Nits");
		}
		int i = Ix("Brand");
		int i2 = Ix("SizeIn");
		int i3 = Ix("Resolution");
		int i4 = Ix("PanelType");
		int i5 = Ix("Contrast");
		int i6 = Ix("Gamut");
		int i7 = Ix("RefreshHz");
		int i8 = Ix("Bits");
		int i9 = Ix("Url");
		int i10 = Ix("Note");
		List<PanelSpec> list = new List<PanelSpec>();
		foreach (string[] item2 in item)
		{
			string text = NormKey(C(item2, num));
			string text2 = C(item2, num2);
			if (text.Length >= 4 && text2.Length != 0)
			{
				int.TryParse(C(item2, num3), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result);
				if (result < 0 || result > 10000)
				{
					result = 0;
				}
				list.Add(new PanelSpec
				{
					Key = text,
					Model = text2,
					Brand = C(item2, i),
					SizeIn = C(item2, i2),
					Resolution = C(item2, i3),
					PanelType = C(item2, i4),
					Nits = result,
					Contrast = C(item2, i5),
					Gamut = C(item2, i6),
					RefreshHz = C(item2, i7),
					Bits = C(item2, i8),
					Url = SafeUrl(C(item2, i9)),
					Note = C(item2, i10)
				});
			}
		}
		return list;
		static string C(string[] r, int num4)
		{
			if (num4 < 0 || num4 >= r.Length)
			{
				return "";
			}
			return r[num4].Trim();
		}
		int Ix(string n)
		{
			return Array.IndexOf(cols, n);
		}
	}

	private static string SafeUrl(string u)
	{
		if (!Uri.TryCreate(u, UriKind.Absolute, out Uri result) || (!(result.Scheme == Uri.UriSchemeHttps) && !(result.Scheme == Uri.UriSchemeHttp)))
		{
			return "";
		}
		return result.AbsoluteUri;
	}

	public static int Validate(byte[] gz)
	{
		try
		{
			return Parse(gz).Count;
		}
		catch (Exception)
		{
			return 0;
		}
	}

	public static PanelMatch Find(string panelCode)
	{
		return Find(All, panelCode);
	}

	public static PanelMatch Find(string panelCode, double sizeIn, int resW, int resH, int maxHz)
	{
		return Filter(Find(All, panelCode), sizeIn, resW, resH, maxHz);
	}

	public static PanelMatch Filter(PanelMatch m, double sizeIn, int resW, int resH, int maxHz)
	{
		if (m == null)
		{
			return null;
		}
		List<PanelSpec> list = m.Items.Where((PanelSpec i) => Fits(i, sizeIn, resW, resH, maxHz)).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		return new PanelMatch
		{
			Items = list,
			Exact = m.Exact,
			Rejected = m.Items.Count - list.Count
		};
	}

	private static bool Fits(PanelSpec p, double sizeIn, int w, int h, int maxHz)
	{
		if (sizeIn > 0.0 && double.TryParse((p.SizeIn ?? "").Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && result > 0.0 && Math.Abs(result - sizeIn) > 0.2)
		{
			return false;
		}
		if (w > 0 && h > 0)
		{
			Match match = RxRes.Match(p.Resolution ?? "");
			if (match.Success)
			{
				int num = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
				int num2 = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
				if ((num != w || num2 != h) && (num != h || num2 != w))
				{
					return false;
				}
			}
		}
		if (maxHz > 0 && int.TryParse(Regex.Match(p.RefreshHz ?? "", "\\d{2,3}").Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2) && result2 > 0 && Math.Abs(result2 - maxHz) > 2)
		{
			return false;
		}
		return true;
	}

	public static PanelMatch Find(IReadOnlyList<PanelSpec> all, string panelCode)
	{
		string k = NormKey(panelCode);
		if (k.Length < 5 || all == null || all.Count == 0)
		{
			return null;
		}
		List<PanelSpec> list = all.Where((PanelSpec p) => p.Key == k).ToList();
		if (list.Count > 0)
		{
			return new PanelMatch
			{
				Items = list,
				Exact = true
			};
		}
		List<PanelSpec> list2 = all.Where((PanelSpec p) => p.Key.StartsWith(k, StringComparison.Ordinal)).OrderBy((PanelSpec p) => p.Key, StringComparer.Ordinal).ToList();
		if (list2.Count > 0 && list2.Count <= 12)
		{
			return new PanelMatch
			{
				Items = list2,
				Exact = false
			};
		}
		return null;
	}

	public static PanelTypeResult PanelTypeOf(PanelMatch byKeyword, PanelMatch byCode)
	{
		string text = ((byCode != null) ? byCode.Common((PanelSpec i) => i.PanelType) : "");
		if (text.Length > 0 && byCode.Exact)
		{
			return new PanelTypeResult
			{
				Text = text,
				State = "",
				Source = "Datasheet tấm nền " + byCode.Models + ((Source.Length > 0) ? (" - " + Source) : "")
			};
		}
		string text2 = ((byKeyword != null) ? byKeyword.Common((PanelSpec i) => i.PanelType) : "");
		if (text2.Length > 0)
		{
			return new PanelTypeResult
			{
				Text = "Phỏng đoán " + text2,
				State = "Est",
				Source = "Dữ liệu web CA05 tra theo từ khóa đầy đủ của màn hình (phỏng đoán)",
				SourceKey = ProvenanceSource.CA05Web
			};
		}
		if (text.Length > 0)
		{
			PanelTypeResult panelTypeResult = new PanelTypeResult();
			panelTypeResult.Text = "Phỏng đoán " + text + " (biến thể " + byCode.Models + ")";
			panelTypeResult.State = "Est";
			panelTypeResult.Source = "Datasheet các biến thể cùng mã gốc - chưa xác định đúng biến thể";
			return panelTypeResult;
		}
		return new PanelTypeResult
		{
			Text = "Cần tra cứu đối chiếu",
			State = "NA",
			Source = "EDID không khai báo công nghệ tấm nền; mã chưa có trong cơ sở dữ liệu"
		};
	}

	public static string NitsText(PanelMatch m)
	{
		if (m == null || m.MaxNits <= 0)
		{
			return "";
		}
		int minNits = m.MinNits;
		int maxNits = m.MaxNits;
		if (minNits != maxNits)
		{
			return minNits.ToString(CultureInfo.InvariantCulture) + " - " + maxNits.ToString(CultureInfo.InvariantCulture) + " nits (cd/m²) tùy biến thể";
		}
		return minNits.ToString(CultureInfo.InvariantCulture) + " nits (cd/m²)";
	}
}
