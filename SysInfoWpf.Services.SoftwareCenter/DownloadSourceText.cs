using System;

namespace SysInfoWpf.Services.SoftwareCenter;

public static class DownloadSourceText
{
	public const string MirrorHost = "";

	public const string MirrorHost2 = "";

	public const string MirrorHost3 = "";

	private static string L(bool en, string vi, string e)
	{
		if (!en)
		{
			return vi;
		}
		return e;
	}

	public static string Host(string usedUrl)
	{
		if (string.IsNullOrWhiteSpace(usedUrl) || !Uri.TryCreate(usedUrl.Trim(), UriKind.Absolute, out Uri result))
		{
			return "";
		}
		if (result.Scheme != Uri.UriSchemeHttp && result.Scheme != Uri.UriSchemeHttps)
		{
			return "";
		}
		return result.IdnHost.ToLowerInvariant();
	}

	public static bool IsMirror(string host)
	{
		return false;
	}

	public static string Text(string host, bool en)
	{
		host = host?.Trim() ?? "";
		if (host.Length == 0)
		{
			return "";
		}
		if (!IsMirror(host))
		{
			return L(en, "Nguồn: hãng (" + host + ")", "Source: vendor (" + host + ")");
		}
		return L(en, "Nguồn: máy chủ CA05 (bản sao)", "Source: CA05 server (mirror)");
	}

	public static string Text(string host)
	{
		return Text(host, LanguageManager.IsEnglish);
	}
}
