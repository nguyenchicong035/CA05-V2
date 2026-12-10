using System;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.SoftwareCenter;

public static class BuyLinkLogic
{
	public const string Prefix = "https://hoangngocquanganh.com/qa98/go.php?s=";

	public const string DefaultVi = "Mua bản quyền";

	public const string DefaultEn = "Buy license";

	private const int MaxSlug = 64;

	private const int MaxLabel = 40;

	private static readonly Regex SlugRe = new Regex("\\A[a-z0-9-]{1,64}\\z", RegexOptions.CultureInvariant);

	public static bool IsAllowedUrl(string url)
	{
		if (string.IsNullOrEmpty(url) || !url.StartsWith("https://hoangngocquanganh.com/qa98/go.php?s=", StringComparison.Ordinal))
		{
			return false;
		}
		string text = url.Substring("https://hoangngocquanganh.com/qa98/go.php?s=".Length);
		if (text.Length <= 64)
		{
			return SlugRe.IsMatch(text);
		}
		return false;
	}

	public static BuyLink Parse(JsonElement pkg)
	{
		if (pkg.ValueKind != JsonValueKind.Object || !pkg.TryGetProperty("buy", out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		return Create(Str(value, "url"), Str(value, "label_vi"), Str(value, "label_en"));
	}

	public static BuyLink Create(string url, string labelVi, string labelEn)
	{
		url = (url ?? "").Trim();
		if (!IsAllowedUrl(url))
		{
			return null;
		}
		return new BuyLink
		{
			Url = url,
			LabelVi = CleanLabel(labelVi, "Mua bản quyền"),
			LabelEn = CleanLabel(labelEn, "Buy license")
		};
	}

	private static string CleanLabel(string s, string fallback)
	{
		s = (s ?? "").Trim();
		if (s.Length == 0 || s.Length > 40)
		{
			return fallback;
		}
		string text = s;
		for (int i = 0; i < text.Length; i++)
		{
			if (char.IsControl(text[i]))
			{
				return fallback;
			}
		}
		return s;
	}

	private static string Str(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return value.GetString() ?? "";
	}
}
