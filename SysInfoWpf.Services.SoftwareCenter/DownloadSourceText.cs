using System;

namespace SysInfoWpf.Services.SoftwareCenter;

public static class DownloadSourceText
{
	public const string MirrorHost = "dl.hoangngocquanganh.com";

	public const string MirrorHost2 = "dl2.hoangngocquanganh.com";

	public const string MirrorHost3 = "dl3.hoangngocquanganh.com";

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
		host = host?.Trim();
		if (!string.Equals(host, "dl.hoangngocquanganh.com", StringComparison.OrdinalIgnoreCase) && !string.Equals(host, "dl2.hoangngocquanganh.com", StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(host, "dl3.hoangngocquanganh.com", StringComparison.OrdinalIgnoreCase);
		}
		return true;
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
