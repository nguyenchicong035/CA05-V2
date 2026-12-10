using System;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SysInfoWpf.Models;

namespace SysInfoWpf.Services;

public static class CpuHelpText
{
	private static string _lookupName;

	private static bool En => LanguageManager.IsEnglish;

	private static string L(string vi, string en)
	{
		if (!En)
		{
			return vi;
		}
		return en;
	}

	private static string KeyOf(string f)
	{
		string text = HelpCatalog.KeyFor("cpu", f);
		if (text == null || !text.StartsWith("cpu.", StringComparison.Ordinal))
		{
			return null;
		}
		return text.Substring(4);
	}

	public static bool Has(string field)
	{
		return KeyOf(field) != null;
	}

	public static HnqaTip Build(InfoRow row)
	{
		if (row == null)
		{
			return null;
		}
		try
		{
			string field = row.Field;
			string text = KeyOf(field);
			if (text == null)
			{
				return null;
			}
			Content(text, field, out var title, out var abbr, out var tech, out var plain);
			string text2 = CleanValue(row.Value);
			string text3 = ((text2.Length > 0) ? Meaning(text, field, text2) : string.Empty);
			string text4 = SourceTag(text, field, row.Source, row.Value);
			string sourceText = ((text4.Length > 0) ? SourceText(text4, row.Source) : string.Empty);
			string sourceTag = HnqaSource.Label(SourceCode(text4));
			HnqaTip hnqaTip = new HnqaTip();
			hnqaTip.Set(title, abbr, L("Ý NGHĨA KỸ THUẬT & TÁC DỤNG THỰC TẾ", "TECHNICAL MEANING & REAL-WORLD ROLE"), tech, L("Con số trên máy:", "On your PC:"), text2, L("Ý NGHĨA VỚI MÁY BẠN", "WHAT IT MEANS FOR YOUR PC"), text3, string.Empty, string.Empty, L("MINH BẠCH NGUỒN GỐC", "DATA PROVENANCE"), sourceTag, sourceText);
			hnqaTip.SetIcon(HnqaIcons.For(text));
			HelpVerdict helpVerdict = HelpCatalog.Judge("cpu." + text, row.Value, row.Field);
			if (helpVerdict != null && text3.Length > 0)
			{
				helpVerdict = new HelpVerdict(helpVerdict.Level, helpVerdict.Label.Vi, helpVerdict.Label.En, text3, text3);
				hnqaTip.Set(title, abbr, L("Ý NGHĨA KỸ THUẬT & TÁC DỤNG THỰC TẾ", "TECHNICAL MEANING & REAL-WORLD ROLE"), tech, L("Con số trên máy:", "On your PC:"), text2, L("Ý NGHĨA VỚI MÁY BẠN", "WHAT IT MEANS FOR YOUR PC"), string.Empty, L("GIẢI THÍCH DỄ HIỂU (VÍ VON ĐỜI THƯỜNG)", "PLAIN-LANGUAGE EXPLANATION (EVERYDAY ANALOGY)"), plain, L("MINH BẠCH NGUỒN GỐC", "DATA PROVENANCE"), sourceTag, sourceText);
			}
			hnqaTip.SetVerdict(HelpCatalog.Ui("value", En), helpVerdict, En);
			HelpEvaluator.Enrich(hnqaTip, "cpu." + text, field ?? title, text2, En);
			hnqaTip.SetLookup(row.HasGoogleLookup ? row.GoogleUrl : SpecSearch.Cpu(LookupName()), HelpCatalog.Ui("lookup", En));
			return hnqaTip;
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static string Meaning(string key, string field, string value)
	{
		switch (key)
		{
		case "cores":
		{
			int num5 = FirstInt(value);
			if (field.StartsWith("Siêu phân luồng", StringComparison.Ordinal))
			{
				if (!value.StartsWith("Có", StringComparison.Ordinal))
				{
					return L("Mỗi nhân chạy 1 luồng: mát và tiết kiệm điện; với đa nhiệm rất nặng, chip có siêu phân luồng xử lý được nhiều việc song song hơn.", "Each core runs 1 thread: cool and power-efficient; for very heavy multitasking, chips with Hyper-Threading run more work in parallel.");
				}
				return L("Mỗi nhân chạy được 2 luồng, giúp đa nhiệm và render nhanh hơn ở các tác vụ chia nhỏ được.", "Each core runs 2 threads, helping multitasking and rendering of work that can be split up.");
			}
			if (num5 <= 0)
			{
				return string.Empty;
			}
			bool flag2 = field.IndexOf("luồng", StringComparison.OrdinalIgnoreCase) >= 0;
			if (field.StartsWith("Số P-core", StringComparison.Ordinal))
			{
				return L("Đây là các nhân mạnh nhất, quyết định tốc độ game và ứng dụng đơn nhân.", "These are the strongest cores and decide game and single-thread app speed.");
			}
			if (field.StartsWith("Số E-core", StringComparison.Ordinal))
			{
				return L("Các nhân tiết kiệm điện gánh việc nền (chat, trình duyệt, cập nhật) để P-core rảnh tay cho việc chính.", "The efficiency cores carry background work (chat, browser, updates) so the P-cores are free for the main job.");
			}
			if (num5 <= (flag2 ? 4 : 2))
			{
				return L("Mức cơ bản: đủ cho văn phòng nhẹ, xem phim, học online; đa nhiệm nặng cần thêm thời gian.", "Entry level: enough for light office work, movies and online classes; heavy multitasking takes a bit longer.");
			}
			if (num5 <= (flag2 ? 8 : 4))
			{
				return L("Mức phổ thông: văn phòng, học tập, đa nhiệm vừa phải và chơi game nhẹ khá thoải mái.", "Mainstream level: office, study, moderate multitasking and light gaming are comfortable.");
			}
			if (num5 <= (flag2 ? 16 : 8))
			{
				return L("Mức khá - tốt: đa nhiệm mượt, chơi game, dựng video cơ bản và chạy 1 - 2 máy ảo.", "Good level: smooth multitasking, gaming, basic video editing and 1 - 2 virtual machines.");
			}
			if (num5 <= (flag2 ? 24 : 12))
			{
				return L("Mức cao: dựng video, render 3D, biên dịch code và nhiều máy ảo đều nhanh.", "High level: video editing, 3D rendering, code compiling and many virtual machines are all fast.");
			}
			return L("Mức rất cao (workstation): dành cho render, mô phỏng và máy ảo quy mô lớn.", "Very high (workstation) level: built for rendering, simulation and large-scale virtual machines.");
		}
		case "clock":
		{
			double num4 = ParseMhz(value);
			if (num4 <= 0.0)
			{
				return string.Empty;
			}
			bool flag = field.IndexOf("Turbo", StringComparison.OrdinalIgnoreCase) >= 0 || field.IndexOf("tối đa", StringComparison.Ordinal) >= 0;
			if (field.StartsWith("Bus tham chiếu", StringComparison.Ordinal))
			{
				return L("Xung nền để CPU nhân lên ra xung thật (xung = hệ số × BCLK); gần như luôn là 100 MHz.", "The base clock the CPU multiplies into its real clock (clock = multiplier × BCLK); almost always 100 MHz.");
			}
			if (!flag)
			{
				return L("Xung nền đảm bảo ổn định khi tải kéo dài; đây không phải tốc độ tối đa của chip.", "The guaranteed clock under sustained load; it is not the chip's top speed.");
			}
			if (num4 >= 5000.0)
			{
				return L("Turbo rất cao: ứng dụng đơn nhân và game phản hồi cực nhanh (khi tản nhiệt đủ tốt).", "Very high Turbo: single-thread apps and games respond extremely fast (with good enough cooling).");
			}
			if (num4 >= 4000.0)
			{
				return L("Turbo cao: thao tác hằng ngày và game nhanh, mượt.", "High Turbo: daily tasks and games feel fast and smooth.");
			}
			if (num4 >= 3000.0)
			{
				return L("Turbo trung bình: đủ cho công việc thường ngày, chơi game nhẹ.", "Medium Turbo: enough for everyday work and light gaming.");
			}
			return L("Turbo thiên về tiết kiệm điện: mát, pin bền; tác vụ nặng cần thêm thời gian.", "Turbo tuned for efficiency: cool with long battery life; heavy tasks take a bit longer.");
		}
		case "cache":
		{
			double num2 = ParseMb(value);
			if (num2 <= 0.0)
			{
				return string.Empty;
			}
			if (field.StartsWith("Cache L3", StringComparison.Ordinal))
			{
				if (!(num2 >= 24.0))
				{
					if (!(num2 >= 8.0))
					{
						return L("L3 nhỏ: tiết kiệm diện tích và điện, đủ cho tác vụ cơ bản.", "Small L3: saves die area and power, enough for basic tasks.");
					}
					return L("L3 mức phổ thông, đủ cho game và đa nhiệm thường ngày.", "Mainstream L3, enough for games and everyday multitasking.");
				}
				return L("L3 lớn: giảm mạnh độ trễ khi chơi game và xử lý dữ liệu lớn.", "Large L3: sharply lowers latency in games and big-data work.");
			}
			if (field.StartsWith("Cache L2", StringComparison.Ordinal))
			{
				return L("L2 lớn giúp mỗi nhân ít phải chờ dữ liệu từ L3 / RAM, tăng hiệu năng đơn nhân.", "A large L2 means each core waits less for data from L3 / RAM, raising single-thread performance.");
			}
			return L("L1 là tầng nhanh nhất, nằm sát từng nhân; dung lượng nhỏ là bình thường.", "L1 is the fastest tier, right next to each core; a small size is normal.");
		}
		case "isa":
			if (field.StartsWith("Ảo hóa", StringComparison.Ordinal))
			{
				if (value.IndexOf("bật", StringComparison.OrdinalIgnoreCase) < 0)
				{
					return L("Ảo hóa đang tắt hoặc không có: nếu cần máy ảo / giả lập Android, hãy bật VT-x / SVM trong BIOS.", "Virtualization is off or missing: if you need virtual machines / Android emulators, enable VT-x / SVM in the BIOS.");
				}
				return L("Ảo hóa đang bật: chạy được máy ảo, giả lập Android (WSA / BlueStacks), WSL2, Docker.", "Virtualization is on: virtual machines, Android emulators (WSA / BlueStacks), WSL2 and Docker can run.");
			}
			if (field.StartsWith("SLAT", StringComparison.Ordinal))
			{
				if (!value.StartsWith("Có", StringComparison.Ordinal))
				{
					return L("Không có SLAT: một số tính năng ảo hóa của Windows sẽ không dùng được.", "No SLAT: some Windows virtualization features will not be usable.");
				}
				return L("Có SLAT: máy ảo và Hyper-V chạy nhanh hơn, là yêu cầu của Windows 11 / WSL2.", "SLAT present: virtual machines and Hyper-V run faster; it is a requirement for Windows 11 / WSL2.");
			}
			return string.Empty;
		case "tjmax":
		{
			int num3 = FirstInt(value);
			if (num3 <= 0)
			{
				return string.Empty;
			}
			return L("CPU sẽ tự giảm xung khi lõi chạm khoảng " + num3 + " °C; giữ nhiệt thấp hơn mức này thì hiệu năng ổn định hơn.", "The CPU lowers its clock when the core nears about " + num3 + " °C; keeping it cooler than this keeps performance stable.");
		}
		case "power":
		{
			int num = FirstInt(value);
			if (num <= 0)
			{
				return string.Empty;
			}
			if (num <= 15)
			{
				return L("Mức tiết kiệm điện: máy mỏng nhẹ, pin bền, ít nóng nhưng hiệu năng kéo dài hạn chế.", "Low-power level: thin-and-light, long battery life and cool, but sustained performance is limited.");
			}
			if (num <= 35)
			{
				return L("Mức cân bằng: đủ cho làm việc và game vừa phải, cần quạt tản nhiệt khá.", "Balanced level: enough for work and moderate gaming, needs a decent cooling fan.");
			}
			return L("Mức hiệu năng cao: mạnh khi chạy nặng nhưng nóng, tốn pin và cần tản nhiệt tốt.", "High-performance level: strong under heavy load but hot, battery-hungry and in need of good cooling.");
		}
		default:
			return string.Empty;
		}
	}

	internal static string LookupName()
	{
		if (_lookupName != null)
		{
			return _lookupName;
		}
		string text = string.Empty;
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0");
			text = (((registryKey != null) ? (registryKey.GetValue("ProcessorNameString") as string) : null) ?? string.Empty).Trim();
		}
		catch (Exception)
		{
			text = string.Empty;
		}
		_lookupName = text;
		return text;
	}

	private static string CleanValue(string v)
	{
		if (string.IsNullOrWhiteSpace(v))
		{
			return string.Empty;
		}
		string text = Regex.Replace(v.Trim(), "\\s{2,}", "  ");
		if (text.Length <= 160)
		{
			return text;
		}
		return text.Substring(0, 157) + "...";
	}

	private static void Content(string key, string field, out string title, out string abbr, out string tech, out string plain)
	{
		HelpEntry helpEntry = HelpCatalog.Get("cpu." + key) ?? HelpCatalog.Get("cpu.cpuid");
		bool en = En;
		title = ((helpEntry != null) ? helpEntry.Title.Get(en) : field);
		abbr = ((helpEntry != null) ? helpEntry.Abbr : string.Empty);
		tech = ((helpEntry != null) ? helpEntry.Tech.Get(en) : string.Empty);
		plain = ((helpEntry != null) ? helpEntry.Plain.Get(en) : string.Empty);
	}

	private static string SourceTag(string key, string field, string src, string value)
	{
		string text = src ?? string.Empty;
		if (text.IndexOf("CSDL", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Intel ARK", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Product Spec", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "[REF]";
		}
		if (text.IndexOf("CPUID leaf", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("MSR", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("LibreHardwareMonitor", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("LHM", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "[LIVE]";
		}
		if (text.IndexOf("powrprof", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("CallNtPower", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "[OS]";
		}
		if (field.StartsWith("Dòng / Thế hệ", StringComparison.Ordinal) || field.StartsWith("Vi kiến trúc", StringComparison.Ordinal) || field.StartsWith("Family", StringComparison.Ordinal) || field.StartsWith("Model", StringComparison.Ordinal) || field.StartsWith("Stepping", StringComparison.Ordinal))
		{
			return "[DERIVED]";
		}
		if (field.StartsWith("Bus tham chiếu", StringComparison.Ordinal))
		{
			return "[LIVE]";
		}
		if (field.StartsWith("Xung nhịp tối đa", StringComparison.Ordinal))
		{
			string text2 = value ?? string.Empty;
			if (text2.IndexOf("CPUID", StringComparison.OrdinalIgnoreCase) >= 0 || text2.IndexOf("MSR", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return "[LIVE]";
			}
			if (text2.IndexOf("Windows báo", StringComparison.Ordinal) < 0)
			{
				return "[REF]";
			}
			return "[OS]";
		}
		if (key == "power")
		{
			return "[REF]";
		}
		if (key == "tjmax")
		{
			return "[LIVE]";
		}
		return "[OS]";
	}

	private static string SourceCode(string rawTag)
	{
		switch (rawTag)
		{
		case "[LIVE]":
			return "LIVE";
		case "[OS]":
		case "[DRIVER]":
			return "OS";
		case "[REF]":
		case "[DERIVED]":
			return "REF";
		default:
			return string.Empty;
		}
	}

	private static string SourceText(string tag, string src)
	{
		string text = (string.IsNullOrWhiteSpace(src) ? string.Empty : ("  (" + src.Trim() + ")"));
		return tag switch
		{
			"[OS]" => L("Do Windows báo cáo (WMI Win32_Processor / API hệ thống).", "Reported by Windows (WMI Win32_Processor / system API).") + text, 
			"[DRIVER]" => L("Do driver báo cáo.", "Reported by the driver.") + text, 
			"[LIVE]" => L("Đọc trực tiếp từ CPU / cảm biến (CPUID, MSR, LibreHardwareMonitor).", "Read directly from the CPU / sensors (CPUID, MSR, LibreHardwareMonitor).") + text, 
			"[REF]" => L("Tra từ cơ sở dữ liệu thông số của hãng (Intel ARK / AMD) - không đo trực tiếp.", "Looked up in the maker's spec database (Intel ARK / AMD) - not measured directly.") + text, 
			"[DERIVED]" => L("Tính / giải mã từ dữ liệu khác (tên CPU, CPUID Family / Model).", "Calculated / decoded from other data (CPU name, CPUID Family / Model).") + text, 
			_ => string.Empty, 
		};
	}

	private static int FirstInt(string s)
	{
		Match match = Regex.Match(s ?? string.Empty, "\\d+");
		if (!match.Success || !int.TryParse(match.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return 0;
		}
		return result;
	}

	private static double ParseMhz(string s)
	{
		Match match = Regex.Match(s ?? string.Empty, "(\\d[\\d.,]*)\\s*(GHz|MHz)", RegexOptions.IgnoreCase);
		if (!match.Success)
		{
			return 0.0;
		}
		string value = match.Groups[1].Value;
		bool flag = string.Equals(match.Groups[2].Value, "GHz", StringComparison.OrdinalIgnoreCase);
		value = ((!flag) ? value.Replace(",", string.Empty) : value.Replace(',', '.'));
		if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return 0.0;
		}
		if (!flag)
		{
			return result;
		}
		return result * 1000.0;
	}

	private static double ParseMb(string s)
	{
		Match match = Regex.Match(s ?? string.Empty, "(\\d[\\d.,]*)\\s*(MB|KB|GB)", RegexOptions.IgnoreCase);
		if (!match.Success)
		{
			return 0.0;
		}
		if (!double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return 0.0;
		}
		string text = match.Groups[2].Value.ToUpperInvariant();
		if (!(text == "KB"))
		{
			if (!(text == "GB"))
			{
				return result;
			}
			return result * 1024.0;
		}
		return result / 1024.0;
	}
}
