using System;
using System.Linq;

namespace SysInfoWpf.Services;

public static class SponsorCard
{
	public const string HouseUrl = "https://hoangngocquanganh.com/";

	public const string HouseTitle = "Nguyễn Chí Công";

	public const string HouseInitials = "HQ";

	public static string DomainOf(string url)
	{
		if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri result))
		{
			return "";
		}
		if (result.Scheme != Uri.UriSchemeHttp && result.Scheme != Uri.UriSchemeHttps)
		{
			return "";
		}
		string text = result.Host.ToLowerInvariant();
		if (!text.StartsWith("www.", StringComparison.Ordinal))
		{
			return text;
		}
		return text.Substring(4);
	}

	public static string Initials(string title)
	{
		string[] array = (from w in (title ?? "").Split(new char[7] { ' ', '-', '_', '|', '·', '.', ',' }, StringSplitOptions.RemoveEmptyEntries)
			where char.IsLetterOrDigit(w[0])
			select w).ToArray();
		if (array.Length == 0)
		{
			return "AD";
		}
		string text = char.ToUpperInvariant(array[0][0]).ToString();
		if (array.Length == 1)
		{
			if (array[0].Length <= 1)
			{
				return text;
			}
			return text + char.ToUpperInvariant(array[0][1]);
		}
		return text + char.ToUpperInvariant(array[^1][0]);
	}
}
