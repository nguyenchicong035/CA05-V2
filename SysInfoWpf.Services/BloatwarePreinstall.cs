using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SysInfoWpf.Services;

public static class BloatwarePreinstall
{
	public static readonly string[] ProtectedSystemPackages = new string[30]
	{
		"microsoft.windowsstore", "microsoft.SecHealthUI", "microsoft.windows.shellexperiencehost", "microsoft.windows.startmenuexperiencehost", "microsoft.AAD.BrokerPlugin", "microsoft.accountsControl", "microsoft.vclibs", "microsoft.ui.xaml", "microsoft.net.native", "microsoft.windowsappruntime",
		"microsoft.desktopappinstaller", "microsoft.winget", "microsoft.windowsterminal", "microsoft.windowsnotepad", "microsoft.windowscalculator", "microsoft.screensketch", "microsoft.windows.photos", "microsoft.mspaint", "microsoft.paint", "microsoft.storepurchaseapp",
		"microsoft.xboxidentityprovider", "microsoft.xbox.tcui", "microsoft.heifimageextension", "microsoft.hevcvideoextension", "microsoft.vp9videoextensions", "microsoft.webmediaextensions", "microsoft.rawimageextension", "microsoft.av1videoextension", "microsoft.webpimageextension", "microsoft.mpeg2videoextension"
	};

	public const int GraceDays = 3;

	public static bool IsProtectedPackage(string nameOrFullName)
	{
		if (string.IsNullOrWhiteSpace(nameOrFullName))
		{
			return true;
		}
		string low = nameOrFullName.Split('_')[0].ToLowerInvariant();
		return ProtectedSystemPackages.Any((string p) => low.Contains(p.ToLowerInvariant()));
	}

	public static string AppxSeenKey(string familyName, string name)
	{
		if (string.IsNullOrWhiteSpace(familyName))
		{
			return "pn:" + (name ?? "").Trim().ToLowerInvariant();
		}
		return "pf:" + familyName.Trim().ToLowerInvariant();
	}

	public static DateTime? ParseInstallDate(string raw)
	{
		string text = (raw ?? "").Trim();
		if (text.Length == 0)
		{
			return null;
		}
		if (DateTime.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var result))
		{
			return result;
		}
		string[] formats = new string[4] { "M/d/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd.MM.yyyy" };
		if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out result))
		{
			return result;
		}
		return null;
	}

	public static DateTime? OriginalOsInstallDate(IEnumerable<long> unixSeconds)
	{
		List<long> list = (unixSeconds ?? Enumerable.Empty<long>()).Where((long x) => x > 946684800).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		return DateTimeOffset.FromUnixTimeSeconds(list.Min()).LocalDateTime.Date;
	}

	public static bool IsWin32Preinstalled(DateTime? appInstallDate, DateTime? osOriginalInstall, bool isOemCategory)
	{
		if (appInstallDate.HasValue && osOriginalInstall.HasValue)
		{
			return appInstallDate.Value.Date <= osOriginalInstall.Value.Date.AddDays(3.0);
		}
		return isOemCategory;
	}

	public static bool IsAppxPreinstalled(bool provisioned, bool provisionListKnown)
	{
		if (!provisioned)
		{
			return !provisionListKnown;
		}
		return true;
	}

	public static bool KeywordHit(string text, string keyword)
	{
		string text2 = Compact(keyword);
		if (text2.Length == 0)
		{
			return false;
		}
		if (text2.Length > 4)
		{
			return Compact(text).Contains(text2);
		}
		List<string> list = Words(text);
		for (int i = 0; i < list.Count; i++)
		{
			string text3 = "";
			for (int j = i; j < list.Count; j++)
			{
				if (text3.Length >= text2.Length)
				{
					break;
				}
				text3 += list[j];
				if (text3 == text2)
				{
					return true;
				}
			}
		}
		return false;
	}

	private static string Compact(string s)
	{
		StringBuilder stringBuilder = new StringBuilder();
		string text = (s ?? "").ToLowerInvariant();
		foreach (char c in text)
		{
			if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.ToString();
	}

	private static List<string> Words(string s)
	{
		List<string> list = new List<string>();
		StringBuilder stringBuilder = new StringBuilder();
		if (s == null)
		{
			s = "";
		}
		for (int i = 0; i < s.Length; i++)
		{
			char c = s[i];
			if ((c < 'a' || c > 'z') && (c < 'A' || c > 'Z') && (c < '0' || c > '9'))
			{
				if (stringBuilder.Length > 0)
				{
					list.Add(stringBuilder.ToString());
					stringBuilder.Clear();
				}
				continue;
			}
			if (stringBuilder.Length > 0)
			{
				char c2 = s[i - 1];
				if ((char.IsLower(c2) && char.IsUpper(c)) || char.IsDigit(c2) != char.IsDigit(c) || (char.IsUpper(c2) && char.IsUpper(c) && i + 1 < s.Length && char.IsLower(s[i + 1])))
				{
					list.Add(stringBuilder.ToString());
					stringBuilder.Clear();
				}
			}
			stringBuilder.Append(char.ToLowerInvariant(c));
		}
		if (stringBuilder.Length > 0)
		{
			list.Add(stringBuilder.ToString());
		}
		return list;
	}
}
