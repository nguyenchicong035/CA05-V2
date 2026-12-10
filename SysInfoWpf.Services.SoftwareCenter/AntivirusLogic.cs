using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.SoftwareCenter;

public static class AntivirusLogic
{
	public readonly record struct AvInfo(bool IsAv, bool Realtime, string Vendor);

	public enum SelfState
	{
		Ok,
		Missing,
		Blocked
	}

	private static readonly (string Vendor, Regex Pattern, bool Realtime)[] Known = new (string, Regex, bool)[18]
	{
		("adwcleaner", R("adw\\s*cleaner"), false),
		("superantispyware", R("super\\s*anti\\s*spyware"), false),
		("clamwin", R("clam\\s*win"), false),
		("clamav", R("clam\\s*av"), false),
		("iobit malware fighter", R("malware\\s*fighter"), true),
		("avast", R("\\bavast"), true),
		("avg", R("\\bavg\\b"), true),
		("norton", R("\\bnorton"), true),
		("eset", R("\\beset\\b"), true),
		("bitdefender", R("bit\\s*defender"), true),
		("malwarebytes", R("malware\\s*bytes"), true),
		("kaspersky", R("kaspersky"), true),
		("avira", R("\\bavira\\b"), true),
		("sophos", R("\\bsophos"), true),
		("mcafee", R("mc\\s*afee"), true),
		("trend micro", R("\\btrend\\s*micro"), true),
		("emsisoft", R("emsisoft"), true),
		("bkav", R("\\bbkav"), true)
	};

	private static readonly Regex AvWords = R("anti\\s*-?\\s*virus|anti\\s*-?\\s*malware|internet\\s*security|total\\s*security|diệt\\s*virus|diet\\s*virus");

	private static readonly HashSet<string> SecurityCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "security", "antivirus", "anti-virus", "av", "bao-mat", "diet-virus" };

	public static readonly TimeSpan[] SelfCheckDelays = new TimeSpan[3]
	{
		TimeSpan.Zero,
		TimeSpan.FromMinutes(2L),
		TimeSpan.FromMinutes(5L)
	};

	public static (string Vi, string En) WarnTitle => (Vi: "Cài phần mềm diệt virus", En: "Install antivirus software");

	public static (string Vi, string En) RestoreTitle => (Vi: "CA05 có thể đã bị cách ly", En: "CA05 may have been quarantined");

	private static Regex R(string p)
	{
		return new Regex(p, RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);
	}

	private static string Norm(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		s = Regex.Replace(s, "(?<=[a-z0-9])(?=[A-Z])", " ");
		s = Regex.Replace(s, "[^\\p{L}\\p{N}]+", " ");
		return s.ToLowerInvariant().Trim();
	}

	public static AvInfo Classify(string slug, string wingetId, string name, string publisher = null, string category = null)
	{
		string text = string.Join(" ", from x in new string[4] { slug, wingetId, name, publisher }.Select(Norm)
			where x.Length > 0
			select x);
		if (text.Length > 0)
		{
			(string, Regex, bool)[] known = Known;
			for (int num = 0; num < known.Length; num++)
			{
				(string, Regex, bool) tuple = known[num];
				if (tuple.Item2.IsMatch(text))
				{
					return new AvInfo(IsAv: true, tuple.Item3, tuple.Item1);
				}
			}
		}
		string text2 = (category ?? "").Trim();
		if ((SecurityCategories.Contains(text2) || AvWords.IsMatch(Norm(text2))) && AvWords.IsMatch(text))
		{
			return new AvInfo(IsAv: true, Realtime: true, "");
		}
		return default;
	}

	public static bool IsAntivirus(string slug, string wingetId, string name, string publisher = null, string category = null)
	{
		return Classify(slug, wingetId, name, publisher, category).IsAv;
	}

	public static bool IsRealtime(string slug, string wingetId, string name, string publisher = null, string category = null)
	{
		return Classify(slug, wingetId, name, publisher, category).Realtime;
	}

	public static List<T> AvLast<T>(IEnumerable<T> items, Func<T, bool> isAv)
	{
		List<T> source = items?.ToList() ?? new List<T>();
		return source.Where((T x) => !isAv(x)).Concat(source.Where(isAv)).ToList();
	}

	public static SelfState DecideSelf(bool exists, bool readOk, bool writeOk, bool writeOkBefore)
	{
		if (exists)
		{
			if (readOk)
			{
				if (!(!writeOk & writeOkBefore))
				{
					return SelfState.Ok;
				}
				return SelfState.Blocked;
			}
			return SelfState.Blocked;
		}
		return SelfState.Missing;
	}

	public static (string Vi, string En) WarnText(IEnumerable<string> names)
	{
		string text = string.Join("\n", from n in (names ?? Enumerable.Empty<string>()).Where((string n) => !string.IsNullOrWhiteSpace(n)).Distinct()
			select "• " + n);
		return (Vi: "Sắp cài phần mềm diệt virus:\n" + text + "\n\nPhần mềm diệt virus có thể chặn hoặc cách ly CA05 (CA05 chưa ký số nên dễ bị nghi nhầm).\n• Nếu nó hỏi về CA05, hãy chọn Cho phép / Tin cậy.\n• CA05 lưu tiến độ: nếu bị đóng giữa chừng, mở lại CA05 là cài tiếp được từ chỗ dở.\n• Phần mềm diệt virus luôn được cài cuối cùng.\n\nBấm Tiếp tục để cài, Huỷ để bỏ phần mềm diệt virus khỏi lượt này (các mục khác vẫn chạy).", En: "About to install antivirus software:\n" + text + "\n\nAntivirus software may block or quarantine CA05 (CA05 is not code-signed, so it can be flagged by mistake).\n• If it asks about CA05, choose Allow / Trust.\n• CA05 saves its progress: if it gets closed midway, reopen CA05 to continue where it left off.\n• Antivirus software is always installed last.\n\nClick Continue to install, or Cancel to leave the antivirus out of this run (other items still run).");
	}

	public static (string Vi, string En) RestoreGuide(string exePath, SelfState state)
	{
		string text = (string.IsNullOrEmpty(exePath) ? "CA05.exe" : exePath);
		string text2 = ((state == SelfState.Missing) ? ("Không còn thấy tệp " + text + " trên đĩa.") : ("Không đọc / ghi được tệp " + text + " hoặc thư mục chứa nó."));
		string text3 = ((state == SelfState.Missing) ? ("The file " + text + " is no longer on the disk.") : ("The file " + text + " or its folder can no longer be read / written."));
		return (Vi: "Phần mềm diệt virus vừa cài có thể đã cách ly CA05. " + text2 + "\n\nCách khôi phục:\n1. Mở phần mềm diệt virus.\n2. Vào mục Cách ly (Quarantine / Virus Chest).\n3. Chọn CA05 → Khôi phục.\n4. Thêm CA05 vào danh sách ngoại lệ (Exceptions / Exclusions) để không bị chặn lại.\n\nCửa sổ CA05 đang mở vẫn chạy tiếp; hàng chờ đã được lưu, lần mở sau cài tiếp được.", En: "The antivirus you just installed may have quarantined CA05. " + text3 + "\n\nHow to restore it:\n1. Open the antivirus software.\n2. Go to Quarantine (or Virus Chest).\n3. Select CA05 → Restore.\n4. Add CA05 to the exceptions (Exclusions) list so it is not blocked again.\n\nThe open CA05 window keeps running; the queue is saved, so the next launch can continue.");
	}
}
