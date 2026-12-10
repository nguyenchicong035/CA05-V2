using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.SoftwareCenter;

public static class SoftwareDetectLogic
{
	private static readonly Regex NameVersionRe = new Regex("(?<![\\w.])v?(\\d+(?:\\.\\d+)+)(?![\\w.])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex Spaces = new Regex("\\s+", RegexOptions.CultureInvariant);

	private static readonly Regex LeadingVersion = new Regex("^[vV]?(\\d+(?:\\.\\d+)*)", RegexOptions.CultureInvariant);

	private static readonly Regex VcName = new Regex("^Microsoft Visual C\\+\\+ (?:(?<y1>20\\d\\d)(?:-(?<y2>20\\d\\d))?|(?<v14>v14)) (?:(?<a1>x64|x86|arm64) )?Redistributable(?: \\((?<a2>x64|x86|arm64)\\)| - (?<a3>x64|x86|arm64)\\b)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex YearHead = new Regex("^20(\\d\\d)\\.", RegexOptions.CultureInvariant);

	private static readonly Regex PreRelease = new Regex("^[-_. ]?(alpha|beta|preview|pre|rc|dev|nightly|canary|insider)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex TagNum = new Regex("^[-_. ]?([A-Za-z]+)[-_. ]?(\\d*)$", RegexOptions.CultureInvariant);

	private static readonly Regex BuildSuffix = new Regex("^\\s*(?:\\(\\s*(?:build\\s*)?(?<b>\\d+)\\s*\\)|\\[\\s*(?:build\\s*)?(?<b>\\d+)\\s*\\]|build\\s*(?<b>\\d+)\\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static string CoreName(string s)
	{
		s = Regex.Replace((s ?? "").ToLowerInvariant(), "\\([^)]*\\)|\\[[^\\]]*\\]", " ");
		s = Regex.Replace(s, "\\b(x64|x86|amd64|arm64|64-bit|32-bit|64bit|32bit|win64|win32|version|v?\\d+(\\.\\d+)+)\\b", " ");
		return Regex.Replace(s, "\\s+", " ").Trim().TrimEnd(new char[5] { '-', '–', ':', ',', ' ' });
	}

	public static bool SameApp(string catalogName, string registryName)
	{
		string text = CoreName(catalogName);
		string text2 = CoreName(registryName);
		if (text.Length < 4 || text2.Length < 4)
		{
			return false;
		}
		if (!(text == text2) && !text.EndsWith(" " + text2, StringComparison.Ordinal) && !text2.EndsWith(" " + text, StringComparison.Ordinal))
		{
			return false;
		}
		string[] array = NameVersion(catalogName);
		string[] array2 = NameVersion(registryName);
		if (array != null && array2 != null && !IsPrefix(array, array2))
		{
			return IsPrefix(array2, array);
		}
		return true;
	}

	private static string[] NameVersion(string name)
	{
		Match match = NameVersionRe.Match(Regex.Replace(name ?? "", "\\([^)]*\\)|\\[[^\\]]*\\]", " "));
		if (!match.Success)
		{
			return null;
		}
		return match.Groups[1].Value.Split('.').Select((string p) =>
		{
			string text = p.TrimStart('0');
			return (text == null || text.Length <= 0) ? "0" : text;
		}).ToArray();
	}

	private static bool IsPrefix(string[] shorter, string[] longer)
	{
		if (shorter.Length <= longer.Length)
		{
			return shorter.Select((string p, int i) => p == longer[i]).All((bool x) => x);
		}
		return false;
	}

	private static bool PublisherMatches(string rulePublisher, string registryPublisher)
	{
		string text = Norm(rulePublisher);
		if (text.Length != 0)
		{
			return Norm(registryPublisher).IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	public static bool PublishersCompatible(string a, string b)
	{
		a = Norm(a);
		b = Norm(b);
		if (a.Length != 0 && b.Length != 0 && a.IndexOf(b, StringComparison.OrdinalIgnoreCase) < 0)
		{
			return b.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	public static T PickInstalled<T>(IEnumerable<T> all, Func<T, string> name, Func<T, string> publisher, string displayName, string wantPublisher) where T : class
	{
		if (all == null || string.IsNullOrWhiteSpace(displayName))
		{
			return null;
		}
		string want = Norm(displayName);
		List<T> source = all.Where((T x) => x != null && PublishersCompatible(wantPublisher, publisher(x))).ToList();
		return source.FirstOrDefault((T x) => string.Equals(Norm(name(x)), want, StringComparison.OrdinalIgnoreCase)) ?? source.FirstOrDefault((T x) => SameApp(displayName, name(x)));
	}

	public static SoftwareDetectResult Evaluate(SoftwareVersion version, SoftwareInventory inv)
	{
		SoftwareDetectResult softwareDetectResult = new SoftwareDetectResult();
		if (version == null)
		{
			softwareDetectResult.TechLine = "no catalog version";
			return softwareDetectResult;
		}
		if (inv == null || !inv.ReadOk)
		{
			softwareDetectResult.TechLine = "registry read failed: " + inv?.ReadError;
			return softwareDetectResult;
		}
		DetectRule detectRule = version.Detect ?? new DetectRule();
		string text = Norm(detectRule.DisplayName);
		string text2 = Norm(detectRule.MsiProductCode);
		if (text.Length == 0 && text2.Length == 0)
		{
			softwareDetectResult.TechLine = ((Norm(detectRule.WingetId).Length > 0 || Norm(version.WingetId).Length > 0) ? "winget id only: not checked (no `winget list`)" : "empty detect rule");
			return softwareDetectResult;
		}
		string text3 = null;
		if (TryVc(detectRule, version.Arch, inv, out var ver, out var how, out var isVcRule))
		{
			text3 = ver;
			softwareDetectResult.MatchedBy = "registry";
			softwareDetectResult.TechLine = how;
		}
		else
		{
			if (isVcRule && text2.Length == 0)
			{
				if (inv.Partial)
				{
					softwareDetectResult.TechLine = how + " (registry read partial)";
					return softwareDetectResult;
				}
				softwareDetectResult.State = SoftwareInstallState.NotInstalled;
				softwareDetectResult.TechLine = how;
				return softwareDetectResult;
			}
			UninstallEntry uninstallEntry = Match(detectRule, inv.Uninstall);
			if (uninstallEntry != null)
			{
				text3 = uninstallEntry.DisplayVersion.Trim();
				bool flag = text2.Length > 0 && string.Equals(uninstallEntry.KeyName.Trim(), text2, StringComparison.OrdinalIgnoreCase);
				softwareDetectResult.MatchedBy = (flag ? "msi" : "registry");
				softwareDetectResult.TechLine = $"{uninstallEntry.Source}\\{uninstallEntry.KeyName} \"{uninstallEntry.DisplayName}\" {uninstallEntry.DisplayVersion}";
				softwareDetectResult.PerUser = string.Equals(uninstallEntry.Source, "HKCU", StringComparison.OrdinalIgnoreCase);
				softwareDetectResult.MatchedName = uninstallEntry.DisplayName ?? "";
			}
		}
		if (text3 == null)
		{
			if (inv.Partial)
			{
				softwareDetectResult.TechLine = "no match, registry read partial: " + inv.ReadError;
				return softwareDetectResult;
			}
			softwareDetectResult.State = SoftwareInstallState.NotInstalled;
			softwareDetectResult.TechLine = "no uninstall entry matched";
			return softwareDetectResult;
		}
		softwareDetectResult.InstalledVersion = YearVersion(text3, version.Version);
		int? num = CompareVersions(softwareDetectResult.InstalledVersion, version.Version);
		ref SoftwareInstallState state = ref softwareDetectResult.State;
		SoftwareInstallState softwareInstallState;
		if (!num.HasValue || num == 0)
		{
			softwareInstallState = SoftwareInstallState.Installed;
		}
		else
		{
			softwareInstallState = ((num < 0) ? SoftwareInstallState.UpdateAvailable : SoftwareInstallState.NewerThanCatalog);
		}
		state = softwareInstallState;
		return softwareDetectResult;
	}

	public static string YearVersion(string installed, string catalog)
	{
		string text = (installed ?? "").Trim();
		Match match = YearHead.Match((catalog ?? "").Trim());
		if (!match.Success)
		{
			return text;
		}
		string value = match.Groups[1].Value;
		if (!text.StartsWith(value + ".", StringComparison.Ordinal))
		{
			return text;
		}
		return "20" + text;
	}

	public static UninstallEntry Match(DetectRule rule, IEnumerable<UninstallEntry> entries)
	{
		if (rule == null || entries == null)
		{
			return null;
		}
		string code = Norm(rule.MsiProductCode);
		string name = Norm(rule.DisplayName);
		string pub = Norm(rule.Publisher);
		List<UninstallEntry> source = entries.Where((UninstallEntry e) => e != null).ToList();
		if (code.Length > 0)
		{
			UninstallEntry uninstallEntry = source.FirstOrDefault((UninstallEntry e) => string.Equals(Norm(e.KeyName), code, StringComparison.OrdinalIgnoreCase));
			if (uninstallEntry != null)
			{
				return uninstallEntry;
			}
		}
		if (name.Length == 0)
		{
			return null;
		}
		return source.Where((UninstallEntry e) => !e.SystemComponent && PublisherMatches(pub, e.Publisher) && (NameMatches(Norm(e.DisplayName), name) || (pub.Length > 0 && SameApp(name, e.DisplayName)))).OrderByDescending((UninstallEntry e) => e, Comparer<UninstallEntry>.Create((UninstallEntry a, UninstallEntry b) => CompareVersions(a.DisplayVersion, b.DisplayVersion).GetValueOrDefault())).FirstOrDefault();
	}

	private static bool NameMatches(string display, string rule)
	{
		if (display.StartsWith(rule, StringComparison.OrdinalIgnoreCase))
		{
			if (display.Length != rule.Length)
			{
				return !char.IsLetterOrDigit(display[rule.Length]);
			}
			return true;
		}
		return false;
	}

	public static int? CompareVersions(string a, string b)
	{
		string[] array = Parts(a);
		string[] array2 = Parts(b);
		if (array == null || array2 == null)
		{
			return null;
		}
		for (int i = 0; i < Math.Max(array.Length, array2.Length); i++)
		{
			string text = ((i < array.Length) ? array[i] : "0");
			string text2 = ((i < array2.Length) ? array2[i] : "0");
			int num = ((text.Length != text2.Length) ? text.Length.CompareTo(text2.Length) : string.CompareOrdinal(text, text2));
			if (num != 0)
			{
				if (i >= 3 && (i >= array.Length || i >= array2.Length))
				{
					return null;
				}
				return Math.Sign(num);
			}
		}
		return CompareSuffix(Suffix(a), Suffix(b));
	}

	private static string[] Split(string v, out string suffix)
	{
		v = (v ?? "").Trim();
		suffix = "";
		Match match = LeadingVersion.Match(v);
		if (!match.Success)
		{
			return null;
		}
		List<string> list = match.Groups[1].Value.Split('.').Select(TrimZeros).ToList();
		string text = v.Substring(match.Length);
		if (list.Count < 4)
		{
			Match match2 = BuildSuffix.Match(text);
			if (match2 != null && match2.Success)
			{
				list.Add(TrimZeros(match2.Groups["b"].Value));
				text = text.Substring(match2.Length);
			}
		}
		suffix = text.Trim();
		return list.ToArray();
	}

	private static string TrimZeros(string p)
	{
		string text = p.TrimStart('0');
		if (text == null || text.Length <= 0)
		{
			return "0";
		}
		return text;
	}

	private static string Suffix(string v)
	{
		Split(v, out var suffix);
		return suffix;
	}

	private static int CompareSuffix(string x, string y)
	{
		bool flag = PreRelease.IsMatch(x);
		bool flag2 = PreRelease.IsMatch(y);
		if (flag != flag2)
		{
			if (!flag)
			{
				return 1;
			}
			return -1;
		}
		Match match = TagNum.Match(x);
		Match match2 = TagNum.Match(y);
		if (!match.Success || !match2.Success)
		{
			return 0;
		}
		int num = string.Compare(match.Groups[1].Value, match2.Groups[1].Value, StringComparison.OrdinalIgnoreCase);
		if (num != 0)
		{
			if (!flag)
			{
				return 0;
			}
			return Math.Sign(num);
		}
		string text = match.Groups[2].Value.TrimStart('0');
		string text2 = match2.Groups[2].Value.TrimStart('0');
		num = ((text.Length != text2.Length) ? text.Length.CompareTo(text2.Length) : string.CompareOrdinal(text, text2));
		return Math.Sign(num);
	}

	private static string[] Parts(string v)
	{
		string suffix;
		return Split(v, out suffix);
	}

	public static bool TryParseVcName(string displayName, out int year, out bool v14Family, out CpuArch arch)
	{
		year = 0;
		v14Family = false;
		arch = CpuArch.Unknown;
		Match match = VcName.Match(Norm(displayName));
		if (!match.Success)
		{
			return false;
		}
		if (match.Groups["v14"].Success)
		{
			year = 2015;
			v14Family = true;
		}
		else
		{
			year = int.Parse(match.Groups["y1"].Value);
			int num = (match.Groups["y2"].Success ? int.Parse(match.Groups["y2"].Value) : year);
			v14Family = year >= 2015 || num >= 2015;
		}
		string s;
		if (match.Groups["a1"].Success)
		{
			s = match.Groups["a1"].Value;
		}
		else
		{
			s = (match.Groups["a2"].Success ? match.Groups["a2"].Value : match.Groups["a3"].Value);
		}
		arch = SoftwareCatalogParser.ParseArch(s);
		return true;
	}

	private static bool TryVc(DetectRule rule, CpuArch catalogArch, SoftwareInventory inv, out string ver, out string how, out bool isVcRule)
	{
		ver = null;
		how = "";
		isVcRule = TryParseVcName(rule.DisplayName, out var year, out var v14, out var arch);
		if (!isVcRule)
		{
			return false;
		}
		if (arch == CpuArch.Unknown)
		{
			arch = catalogArch;
		}
		if (arch != CpuArch.X64 && arch != CpuArch.X86 && arch != CpuArch.Arm64)
		{
			isVcRule = false;
			return false;
		}
		if (v14)
		{
			VcRuntimeEntry vcRuntimeEntry = inv.VcRuntimes.Where((VcRuntimeEntry x) => x != null && x.Installed && x.Arch == arch).OrderByDescending((VcRuntimeEntry x) => x, Comparer<VcRuntimeEntry>.Create((VcRuntimeEntry a, VcRuntimeEntry b) => CompareVersions(a.Version, b.Version).GetValueOrDefault())).FirstOrDefault();
			if (vcRuntimeEntry != null)
			{
				string[] array = Parts(vcRuntimeEntry.Version);
				ver = ((array != null) ? string.Join(".", array) : "");
				how = $"{vcRuntimeEntry.Source} VC\\Runtimes\\{arch} {vcRuntimeEntry.Version}";
				return true;
			}
		}
		UninstallEntry uninstallEntry = inv.Uninstall.Where((UninstallEntry e) => e != null && !e.SystemComponent && TryParseVcName(e.DisplayName, out var year2, out var v14Family, out var arch2) && VcEntryArch(arch2) == arch && ((!v14) ? (year2 == year) : v14Family)).OrderByDescending((UninstallEntry e) => e, Comparer<UninstallEntry>.Create((UninstallEntry a, UninstallEntry b) => CompareVersions(a.DisplayVersion, b.DisplayVersion).GetValueOrDefault())).FirstOrDefault();
		if (uninstallEntry != null)
		{
			ver = uninstallEntry.DisplayVersion.Trim();
			how = $"{uninstallEntry.Source}\\{uninstallEntry.KeyName} \"{uninstallEntry.DisplayName}\" {uninstallEntry.DisplayVersion}";
			return true;
		}
		how = $"vc++ {(v14 ? "2015-2026" : year.ToString())} {arch}: not found";
		return false;
	}

	public static CpuArch VcEntryArch(CpuArch parsed)
	{
		if (parsed != CpuArch.Unknown)
		{
			return parsed;
		}
		return CpuArch.X86;
	}

	public static SoftwareDetectResult MergeDeclared(SoftwareDetectResult v1, SoftwareVersion version, Func<SoftwareDetectResult> declared)
	{
		if (version?.Detection == null || version.Detection.Count == 0 || declared == null)
		{
			return v1;
		}
		if (v1 != null && IsFound(v1.State))
		{
			return v1;
		}
		SoftwareDetectResult softwareDetectResult;
		try
		{
			softwareDetectResult = declared();
		}
		catch (Exception)
		{
			return v1;
		}
		if (softwareDetectResult == null)
		{
			return v1;
		}
		if (IsFound(softwareDetectResult.State))
		{
			if (string.IsNullOrEmpty(softwareDetectResult.TechLine))
			{
				softwareDetectResult.TechLine = (softwareDetectResult.MatchedBy + " " + softwareDetectResult.InstalledVersion).Trim();
			}
			return softwareDetectResult;
		}
		DetectRule detectRule = version.Detect ?? new DetectRule();
		bool flag = Norm(detectRule.DisplayName).Length == 0 && Norm(detectRule.MsiProductCode).Length == 0;
		if (((v1 == null || v1.State == SoftwareInstallState.Unknown) & flag) && softwareDetectResult.State == SoftwareInstallState.NotInstalled)
		{
			return softwareDetectResult;
		}
		return v1 ?? softwareDetectResult;
	}

	private static bool IsFound(SoftwareInstallState s)
	{
		if (s != SoftwareInstallState.Installed && s != SoftwareInstallState.UpdateAvailable)
		{
			return s == SoftwareInstallState.NewerThanCatalog;
		}
		return true;
	}

	private static string Norm(string s)
	{
		return Spaces.Replace(s ?? "", " ").Trim();
	}

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static string Describe(SoftwareDetectResult r)
	{
		string text = r?.InstalledVersion ?? "";
		switch (r?.State ?? SoftwareInstallState.Unknown)
		{
		case SoftwareInstallState.NotInstalled:
			return L("Chưa cài", "Not installed");
		case SoftwareInstallState.Installed:
			if (text.Length <= 0)
			{
				return L("Đã cài", "Installed");
			}
			return L("Đã cài " + text, "Installed " + text);
		case SoftwareInstallState.UpdateAvailable:
			return L("Đã cài " + text + " - có bản mới hơn", "Installed " + text + " - update available");
		case SoftwareInstallState.NewerThanCatalog:
			return L("Đã cài " + text + " - mới hơn bản trong danh mục", "Installed " + text + " - newer than catalog");
		default:
			return L("Không rõ đã cài hay chưa", "Install status unknown");
		}
	}
}
