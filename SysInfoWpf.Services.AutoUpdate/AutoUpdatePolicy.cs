using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SysInfoWpf.Services.Phien5;
using SysInfoWpf.Services.SoftwareCenter;

namespace SysInfoWpf.Services.AutoUpdate;

public static class AutoUpdatePolicy
{
	private static readonly string[] AskCategoryWords = new string[8] { "ke toan", "hoa don", "thue", "nghiep vu", "accounting", "invoice", "invoicing", "tax" };

	private static readonly string[] Common = new string[1] { "--disable-interactivity" };

	public static string KeyOf(string wingetId, string slug)
	{
		if (string.IsNullOrWhiteSpace(wingetId))
		{
			if (!string.IsNullOrWhiteSpace(slug))
			{
				return "slug:" + slug.Trim();
			}
			return "";
		}
		return wingetId.Trim();
	}

	public static bool IsAskCategory(SoftwareCategory c)
	{
		if (c == null)
		{
			return false;
		}
		string all = " " + Regex.Replace(Fold(c.Slug + " " + c.NameVi + " " + c.NameEn), "[^a-z0-9]+", " ") + " ";
		return AskCategoryWords.Any((string w) => all.Contains(" " + w + " ", StringComparison.Ordinal));
	}

	public static AppPolicy DefaultFor(SoftwarePackage pkg, SoftwareCategory category, bool interactive)
	{
		if (IsAskCategory(category))
		{
			return AppPolicy.Ask;
		}
		if (interactive)
		{
			return AppPolicy.Ask;
		}
		if (pkg == null || !pkg.Popular)
		{
			return AppPolicy.Ask;
		}
		return AppPolicy.Auto;
	}

	public static AppPolicy? ImpliedByPin(PinKind k)
	{
		switch (k)
		{
		case PinKind.Blocking:
			return AppPolicy.Never;
		case PinKind.Pinning:
		case PinKind.Gating:
		case PinKind.Unknown:
			return AppPolicy.Ask;
		default:
			return null;
		}
	}

	private static AppPolicy Stricter(AppPolicy a, AppPolicy b)
	{
		return (AppPolicy)Math.Max((int)a, (int)b);
	}

	public static AppPolicy Effective(AppPolicy? user, AppPolicy fallback, PinKind pin, bool pinOwnedByQa98)
	{
		AppPolicy appPolicy = user ?? fallback;
		if (!pinOwnedByQa98)
		{
			AppPolicy? appPolicy2 = ImpliedByPin(pin);
			if (appPolicy2.HasValue)
			{
				AppPolicy valueOrDefault = appPolicy2.GetValueOrDefault();
				appPolicy = Stricter(appPolicy, valueOrDefault);
			}
		}
		return appPolicy;
	}

	public static PinKind PinFor(AppPolicy p)
	{
		return p switch
		{
			AppPolicy.Never => PinKind.Blocking, 
			AppPolicy.Ask => PinKind.Pinning, 
			_ => PinKind.None, 
		};
	}

	public static List<PinStep> PinPlan(AppPolicy desired, PinKind current, bool ownedByQa98)
	{
		PinKind pinKind = PinFor(desired);
		if (current == pinKind)
		{
			return new List<PinStep>();
		}
		if (current != PinKind.None && !ownedByQa98)
		{
			return new List<PinStep> { PinStep.KeepExternal };
		}
		List<PinStep> list = new List<PinStep>();
		if (current != PinKind.None)
		{
			list.Add(PinStep.Remove);
		}
		switch (pinKind)
		{
		case PinKind.Blocking:
			list.Add(PinStep.AddBlocking);
			break;
		case PinKind.Pinning:
			list.Add(PinStep.AddPinning);
			break;
		}
		return list;
	}

	public static string[] PinListArgs()
	{
		return new string[3] { "pin", "list", "--accept-source-agreements" }.Concat(Common).ToArray();
	}

	public static string[] PinAddArgs(string id, bool blocking)
	{
		if (!WingetLogic.IsSafeId(id))
		{
			return null;
		}
		return new string[5] { "pin", "add", "--id", id, "--exact" }.Concat((!blocking) ? Array.Empty<string>() : new string[1] { "--blocking" }).Concat(new string[1] { "--accept-source-agreements" }).Concat(Common)
			.ToArray();
	}

	public static string[] PinRemoveArgs(string id)
	{
		if (!WingetLogic.IsSafeId(id))
		{
			return null;
		}
		return new string[5] { "pin", "remove", "--id", id, "--exact" }.Concat(Common).ToArray();
	}

	public static PinKind ParsePinKind(string s)
	{
		return (s ?? "").Trim().ToLowerInvariant() switch
		{
			"pinning" => PinKind.Pinning, 
			"blocking" => PinKind.Blocking, 
			"gating" => PinKind.Gating, 
			_ => PinKind.Unknown, 
		};
	}

	public static List<WingetPin> ParsePinList(string output)
	{
		List<WingetPin> list = new List<WingetPin>();
		List<string> list2 = WingetLogic.CleanLines(output);
		int num = list2.FindIndex((string l) =>
		{
			string text3 = l.Trim();
			return text3.Length >= 10 && text3.All((char c2) => c2 == '-' || c2 == '─');
		});
		if (num < 1)
		{
			return list;
		}
		string text = list2[num - 1];
		List<string> list3 = new List<string>();
		for (int num2 = num + 1; num2 < list2.Count && !string.IsNullOrWhiteSpace(list2[num2]); num2++)
		{
			list3.Add(list2[num2]);
		}
		List<int> starts = new List<int>();
		int c;
		for (c = 0; c < text.Length; c++)
		{
			if (!Blank(text, c) && (c <= 0 || Blank(text, c - 1)) && (c == 0 || list3.All((string r) => Blank(r, c - 1))))
			{
				starts.Add(c);
			}
		}
		if (starts.Count < 5)
		{
			return list;
		}
		foreach (string item in list3)
		{
			string text2 = Col(item, 1);
			if (text2.Length != 0 && !text2.EndsWith("…", StringComparison.Ordinal))
			{
				PinKind pinKind = ParsePinKind(Col(item, 4));
				list.Add(new WingetPin
				{
					Name = Col(item, 0),
					Id = text2,
					Kind = pinKind,
					Range = ((pinKind == PinKind.Gating) ? Col(item, 5) : "")
				});
			}
		}
		return list;
		static bool Blank(string s, int num3)
		{
			if (num3 < s.Length)
			{
				return char.IsWhiteSpace(s[num3]);
			}
			return true;
		}
		string Col(string s, int k)
		{
			if (k >= starts.Count || starts[k] >= s.Length)
			{
				return "";
			}
			int num3 = ((k + 1 < starts.Count) ? Math.Min(starts[k + 1], s.Length) : s.Length);
			return s.Substring(starts[k], num3 - starts[k]).Trim();
		}
	}

	public static Dictionary<string, WingetPin> IndexPins(IEnumerable<WingetPin> pins)
	{
		Dictionary<string, WingetPin> dictionary = new Dictionary<string, WingetPin>(StringComparer.OrdinalIgnoreCase);
		foreach (WingetPin item in pins ?? Enumerable.Empty<WingetPin>())
		{
			if (!dictionary.TryGetValue(item.Id, out var value) || (item.Kind == PinKind.Blocking && value.Kind != PinKind.Blocking))
			{
				dictionary[item.Id] = item;
			}
		}
		return dictionary;
	}

	public static AppDecision Decide(AppPolicy policy, bool hasUpdate, bool interactive, bool scanOnly, bool appRunning)
	{
		if (policy == AppPolicy.Never || !hasUpdate)
		{
			return AppDecision.Skip;
		}
		if (policy == AppPolicy.Ask)
		{
			return AppDecision.Pending;
		}
		if (interactive)
		{
			return AppDecision.SkipInteractive;
		}
		if (scanOnly)
		{
			return AppDecision.SkipScanOnly;
		}
		if (appRunning)
		{
			return AppDecision.SkipRunning;
		}
		return AppDecision.Install;
	}

	public static bool IsAppRunning(IEnumerable<string> installDirs, IEnumerable<string> processPaths)
	{
		List<string> list = (from d in installDirs ?? Enumerable.Empty<string>()
			where !string.IsNullOrWhiteSpace(d)
			select d.Trim().Trim('"').TrimEnd(new char[2] { '\\', '/' }) + "\\" into d
			where d.Length > 4
			where !IsSharedRoot(d)
			select d).ToList();
		if (list.Count == 0)
		{
			return false;
		}
		foreach (string p in processPaths ?? Enumerable.Empty<string>())
		{
			if (!string.IsNullOrEmpty(p) && list.Any((string d) => p.StartsWith(d, StringComparison.OrdinalIgnoreCase)))
			{
				return true;
			}
		}
		return false;
	}

	private static bool IsSharedRoot(string dirWithSlash)
	{
		string text = dirWithSlash.TrimEnd('\\').ToLowerInvariant();
		int num = text.IndexOf('\\');
		string text2 = ((num >= 0) ? text.Substring(num + 1) : "");
		bool flag = text2.Length == 0;
		if (!flag)
		{
			bool flag2;
			switch (text2)
			{
			case "program files":
			case "program files (x86)":
			case "programdata":
			case "windows":
			case "windows\\system32":
			case "users":
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = flag2;
		}
		if (!flag && !text2.EndsWith("\\appdata\\local", StringComparison.Ordinal) && !text2.EndsWith("\\appdata\\roaming", StringComparison.Ordinal))
		{
			return text2.EndsWith("\\appdata\\local\\programs", StringComparison.Ordinal);
		}
		return true;
	}

	private static string Fold(string s)
	{
		string text = (s ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD);
		StringBuilder stringBuilder = new StringBuilder();
		string text2 = text;
		foreach (char c in text2)
		{
			if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.ToString().Replace('đ', 'd');
	}
}
