using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class PageHero
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static readonly Regex RxInt = new Regex("\\d+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxW = new Regex("(\\d+(?:[.,]\\d+)?)\\s*W\\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxGhz = new Regex("(\\d+(?:[.,]\\d+)?)\\s*GHz", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RxMb = new Regex("(\\d+(?:[.,]\\d+)?)\\s*MB", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Dictionary<string, Regex> _findCache = new Dictionary<string, Regex>(StringComparer.Ordinal);

	private static readonly object _findCacheLock = new object();

	private static Regex FindRx(string pattern)
	{
		lock (_findCacheLock)
		{
			if (_findCache.TryGetValue(pattern, out var value))
			{
				return value;
			}
			Regex regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);
			if (_findCache.Count > 128)
			{
				_findCache.Clear();
			}
			_findCache[pattern] = regex;
			return regex;
		}
	}

	private static string Find(IEnumerable<KeyValuePair<string, string>> rows, string pattern)
	{
		Regex regex = FindRx(pattern);
		string text = "";
		foreach (KeyValuePair<string, string> row in rows)
		{
			string text2 = (row.Value ?? "").Trim();
			if (text2.Length != 0 && !text2.StartsWith("N/A", StringComparison.OrdinalIgnoreCase) && !(text2 == "-") && !(text2 == "—") && regex.IsMatch(row.Key ?? ""))
			{
				if (!GuessNotice.IsWebGuessText(text2))
				{
					return text2;
				}
				if (text.Length == 0)
				{
					text = text2;
				}
			}
		}
		return text;
	}

	private static string Mark(string raw, string chip)
	{
		if (chip.Length <= 0 || !GuessNotice.IsWebGuessText(raw))
		{
			return chip;
		}
		return "≈ " + chip + " (phỏng đoán)";
	}

	private static int? FirstInt(string v)
	{
		Match match = RxInt.Match(v ?? "");
		if (!match.Success || !int.TryParse(match.Value, NumberStyles.Integer, Inv, out var result))
		{
			return null;
		}
		return result;
	}

	private static string Watts(string v)
	{
		Match match = RxW.Match(v ?? "");
		if (!match.Success)
		{
			return "";
		}
		return match.Groups[1].Value.Replace(',', '.') + " W";
	}

	private static string Ghz(string v)
	{
		Match match = RxGhz.Match(v ?? "");
		if (!match.Success)
		{
			return "";
		}
		return match.Groups[1].Value.Replace(',', '.') + " GHz";
	}

	public static HeroFacts Cpu(IEnumerable<KeyValuePair<string, string>> rowsIn)
	{
		List<KeyValuePair<string, string>> rows = (rowsIn ?? Enumerable.Empty<KeyValuePair<string, string>>()).ToList();
		HeroFacts heroFacts = new HeroFacts
		{
			Title = Find(rows, "^Tên đầy đủ")
		};
		string text = Find(rows, "^(Vi kiến trúc|Tên mã|Code ?name)");
		string text2 = Find(rows, "^Tiến trình");
		string text3 = Find(rows, "^Socket");
		heroFacts.Subtitle = string.Join("  ·  ", new string[3] { text, text2, text3 }.Where((string x) => x.Length > 0 && x.Length <= 60));
		int? num = FirstInt(Find(rows, "^(Số nhân \\(theo hãng\\)|Tổng số lõi)"));
		int? num2 = FirstInt(Find(rows, "^Số P-core"));
		int? num3 = FirstInt(Find(rows, "^Số E-core"));
		string input = Find(rows, "^Số nhân \\(theo hãng\\)");
		if (!num2.HasValue)
		{
			Match match = Regex.Match(input, "(\\d+)\\s*P-core", RegexOptions.IgnoreCase);
			if (match.Success)
			{
				num2 = int.Parse(match.Groups[1].Value, Inv);
			}
		}
		if (!num3.HasValue)
		{
			Match match2 = Regex.Match(input, "(\\d+)\\s*E-core", RegexOptions.IgnoreCase);
			if (match2.Success)
			{
				num3 = int.Parse(match2.Groups[1].Value, Inv);
			}
		}
		int? num4 = null;
		Match match3 = Regex.Match(input, "(\\d+)\\s*LP E-core", RegexOptions.IgnoreCase);
		if (match3.Success)
		{
			num4 = int.Parse(match3.Groups[1].Value, Inv);
		}
		if (num.HasValue)
		{
			string text4;
			int? num5;
			if (!num2.HasValue || num3.GetValueOrDefault() + num4.GetValueOrDefault() <= 0)
			{
				text4 = "";
			}
			else
			{
				string[] array = new string[7] { "  (", null, null, null, null, null, null };
				num5 = num2;
				array[1] = num5.ToString();
				array[2] = "P + ";
				array[3] = num3.GetValueOrDefault().ToString();
				array[4] = "E";
				string text5;
				if (!num4.HasValue || !(num4 > 0))
				{
					text5 = "";
				}
				else
				{
					num5 = num4;
					text5 = " + " + num5 + "LP-E";
				}
				array[5] = text5;
				array[6] = ")";
				text4 = string.Concat(array);
			}
			string text6 = text4;
			List<KeyValuePair<string, string>> chips = heroFacts.Chips;
			num5 = num;
			chips.Add(new KeyValuePair<string, string>("Nhân", num5 + text6));
		}
		string text7 = Find(rows, "^(Tổng số luồng|Số luồng \\(theo hãng\\))");
		int? num6 = FirstInt(text7);
		if (num6.HasValue)
		{
			heroFacts.Chips.Add(new KeyValuePair<string, string>("Luồng", Mark(text7, num6.Value.ToString(Inv))));
		}
		string text8 = Find(rows, "^(Processor Base Power|Default TDP|Công suất mặc định|Công suất cơ bản)");
		string text9 = Watts(text8);
		if (text9.Length > 0)
		{
			heroFacts.Chips.Add(new KeyValuePair<string, string>("TDP", Mark(text8, text9)));
		}
		string text10 = Find(rows, "^(Maximum Turbo Power|Giới hạn công suất Turbo|Giới hạn công suất tối đa)");
		string text11 = Watts(text10);
		if (text11.Length > 0 && text11 != text9)
		{
			heroFacts.Chips.Add(new KeyValuePair<string, string>("Turbo (PL2)", Mark(text10, text11)));
		}
		string text12 = Find(rows, "^Xung (nhịp )?tối đa");
		string text13 = Ghz(text12);
		if (text13.Length > 0)
		{
			heroFacts.Chips.Add(new KeyValuePair<string, string>("Xung tối đa", Mark(text12, text13)));
		}
		string text14 = Find(rows, "^(Cache L3|Cache$)");
		Match match4 = RxMb.Match(text14);
		if (match4.Success)
		{
			heroFacts.Chips.Add(new KeyValuePair<string, string>("Cache", Mark(text14, match4.Groups[1].Value.Replace(',', '.') + " MB")));
		}
		return heroFacts;
	}

	public static HeroFacts Npu(IEnumerable<KeyValuePair<string, string>> rowsIn)
	{
		List<KeyValuePair<string, string>> rows = (rowsIn ?? Enumerable.Empty<KeyValuePair<string, string>>()).ToList();
		string text = Find(rows, "^NPU \\((bộ xử lý AI|Bộ xử lý AI chuyên dụng)\\)");
		string text2 = Find(rows, "^Trạng thái NPU");
		int num = text.IndexOf("   —   ", StringComparison.Ordinal);
		if (num > 0)
		{
			if (text2.Length == 0)
			{
				text2 = text.Substring(num + 7).Trim();
			}
			text = text.Substring(0, num).Trim();
		}
		HeroFacts heroFacts = new HeroFacts();
		if (text.Length == 0 || text.StartsWith("Không thấy", StringComparison.OrdinalIgnoreCase) || text.StartsWith("Không có", StringComparison.OrdinalIgnoreCase))
		{
			heroFacts.Subtitle = ((text.Length > 0 && text.StartsWith("Không thấy", StringComparison.OrdinalIgnoreCase)) ? text : "Không thấy NPU trên máy này");
			return heroFacts;
		}
		heroFacts.Title = text;
		string text3 = Find(rows, "^Kiến trúc NPU");
		string text4 = Find(rows, "^Kiến trúc & Sức tính toán AI");
		if (text3.Length == 0 && text4.Length > 0)
		{
			text3 = text4.Split(new string[1] { "   ·   " }, StringSplitOptions.None)[0].Trim();
		}
		heroFacts.Subtitle = text3;
		if (text2.Length > 0)
		{
			heroFacts.Chips.Add(new KeyValuePair<string, string>("Trạng thái", text2));
		}
		string text5 = Find(rows, "^NPU \\(TOPS");
		bool flag = text5.Length == 0 && text4.Length > 0;
		if (flag)
		{
			text5 = text4;
		}
		Match match = Regex.Match(text5, "(\\d+(?:\\s*[–-]\\s*\\d+)?)\\s*TOPS", RegexOptions.IgnoreCase);
		if (match.Success)
		{
			heroFacts.Chips.Add(new KeyValuePair<string, string>("TOPS", Regex.Replace(match.Groups[1].Value, "\\s+", "") + ((flag || text5.Contains("theo dòng") || Regex.IsMatch(text5, "^≈")) ? " (theo dòng chip)" : "")));
		}
		string text6 = Find(rows, "^Driver NPU");
		if (text6.Length == 0)
		{
			Match match2 = Regex.Match(Find(rows, "^Driver & Thông số kỹ thuật NPU"), "Driver\\s+([\\d.]+)");
			if (match2.Success)
			{
				text6 = match2.Groups[1].Value;
			}
		}
		Match match3 = Regex.Match(text6, "^[\\d.]+");
		if (match3.Success)
		{
			heroFacts.Chips.Add(new KeyValuePair<string, string>("Driver", match3.Value));
		}
		Match match4 = Regex.Match(Find(rows, "^Mô hình driver NPU"), "^MCDM [\\d.]+");
		if (match4.Success)
		{
			heroFacts.Chips.Add(new KeyValuePair<string, string>("Mô hình", match4.Value));
		}
		return heroFacts;
	}
}
