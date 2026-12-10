using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SysInfoWpf.Services.SoftwareCenter;

public static class WingetLocales
{
	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(8L)
	};

	private static readonly ConcurrentDictionary<string, Task<IReadOnlyList<string>>> Cache = new ConcurrentDictionary<string, Task<IReadOnlyList<string>>>(StringComparer.OrdinalIgnoreCase);

	private static readonly Regex IdRx = new Regex("^[A-Za-z0-9][A-Za-z0-9._+-]*$", RegexOptions.CultureInvariant);

	private static readonly Regex LocaleLine = new Regex("^\\s*-?\\s*InstallerLocale:\\s*['\"]?([A-Za-z]{2,3}(?:-[A-Za-z0-9]{2,8}){0,2})['\"]?\\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant);

	private static readonly Regex LocaleRx = new Regex("^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8}){0,2}$", RegexOptions.CultureInvariant);

	public static bool IsValid(string locale)
	{
		if (!string.IsNullOrEmpty(locale))
		{
			return LocaleRx.IsMatch(locale);
		}
		return false;
	}

	public static string ManifestUrl(string id, string version)
	{
		if (string.IsNullOrEmpty(id) || !IdRx.IsMatch(id) || string.IsNullOrEmpty(version) || !IdRx.IsMatch(version))
		{
			return null;
		}
		string value = string.Join("/", id.Split('.').Select(Uri.EscapeDataString));
		return $"https://raw.githubusercontent.com/microsoft/winget-pkgs/master/manifests/{char.ToLowerInvariant(id[0])}/{value}/{Uri.EscapeDataString(version)}/{Uri.EscapeDataString(id)}.installer.yaml";
	}

	public static IReadOnlyList<string> Parse(string yaml)
	{
		return (from m in LocaleLine.Matches(yaml ?? "")
			select m.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static Task<IReadOnlyList<string>> GetAsync(string id, string version)
	{
		string text = ManifestUrl(id, version);
		if (text == null)
		{
			return Task.FromResult((IReadOnlyList<string>)Array.Empty<string>());
		}
		return Cache.GetOrAdd(text, async (string u) =>
		{
			try
			{
				return Parse(await Http.GetStringAsync(u).ConfigureAwait(continueOnCapturedContext: false));
			}
			catch (Exception ex)
			{
				Diag.Silent("winget.locales", ex);
				return Array.Empty<string>();
			}
		});
	}

	public static (string Vi, string En) Name(string locale)
	{
		(string, string) tuple = (locale ?? "").Split('-')[0].ToLowerInvariant() switch
		{
			"en" => ("Tiếng Anh", "English"), 
			"vi" => ("Tiếng Việt", "Vietnamese"), 
			"fr" => ("Tiếng Pháp", "French"), 
			"de" => ("Tiếng Đức", "German"), 
			"es" => ("Tiếng Tây Ban Nha", "Spanish"), 
			"it" => ("Tiếng Ý", "Italian"), 
			"pt" => ("Tiếng Bồ Đào Nha", "Portuguese"), 
			"ru" => ("Tiếng Nga", "Russian"), 
			"ja" => ("Tiếng Nhật", "Japanese"), 
			"ko" => ("Tiếng Hàn", "Korean"), 
			"zh" => ("Tiếng Trung", "Chinese"), 
			"th" => ("Tiếng Thái", "Thai"), 
			"pl" => ("Tiếng Ba Lan", "Polish"), 
			"nl" => ("Tiếng Hà Lan", "Dutch"), 
			"tr" => ("Tiếng Thổ Nhĩ Kỳ", "Turkish"), 
			_ => ("", ""), 
		};
		if (tuple.Item1.Length != 0)
		{
			return (Vi: tuple.Item1 + " (" + locale + ")", En: tuple.Item2 + " (" + locale + ")");
		}
		return (Vi: locale, En: locale);
	}
}
