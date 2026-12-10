using System;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public static class DownloadNetError
{
	public const int WinInetNameNotResolved = -2147012889;

	public const int WingetDownloadFailed = -1978335224;

	private static readonly Regex DnsHint = new Regex("0x80072ee7|name not resolved|could not be resolved|no such host|name or service not known|NAME_NOT_RESOLVED|HostNotFound", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex UrlRx = new Regex("https?://[A-Za-z0-9.\\-]+(?::\\d+)?(?:/[^\\s\"'<>]*)?", RegexOptions.CultureInvariant);

	public static bool IsDnsFailure(Exception ex)
	{
		for (Exception ex2 = ex; ex2 != null; ex2 = ex2.InnerException)
		{
			if (ex2 is HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError })
			{
				return true;
			}
			SocketException ex4 = ex2 as SocketException;
			bool flag = ex4 != null;
			if (flag)
			{
				SocketError socketErrorCode = ex4.SocketErrorCode;
				bool flag2 = (((uint)(socketErrorCode - 11001) <= 1u || socketErrorCode == SocketError.NoData) ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				return true;
			}
			if (ex2 is WebException { Status: WebExceptionStatus.NameResolutionFailure })
			{
				return true;
			}
		}
		return false;
	}

	public static string HostOf(string url)
	{
		if (!Uri.TryCreate(url ?? "", UriKind.Absolute, out Uri result) || (!(result.Scheme == Uri.UriSchemeHttps) && !(result.Scheme == Uri.UriSchemeHttp)))
		{
			return "";
		}
		return result.Host;
	}

	public static string WingetDnsHost(int exitCode, string output)
	{
		string input = output ?? "";
		if (exitCode != -2147012889 && (exitCode != -1978335224 || !DnsHint.IsMatch(input)))
		{
			return null;
		}
		string result = "";
		foreach (Match item in UrlRx.Matches(input))
		{
			string text = HostOf(item.Value);
			if (text.Length > 0)
			{
				result = text;
			}
		}
		return result;
	}

	public static (string Vi, string En) Message(string host)
	{
		if (!string.IsNullOrEmpty(host))
		{
			return (Vi: "Mạng/DNS đang chặn " + host + " — thử đổi DNS (VD 8.8.8.8) hoặc mạng khác", En: "Your network/DNS is blocking " + host + " — try another DNS (e.g. 8.8.8.8) or another network");
		}
		return (Vi: "Mạng/DNS đang chặn máy chủ tải của hãng — thử đổi DNS (VD 8.8.8.8) hoặc mạng khác", En: "Your network/DNS is blocking the publisher's download server — try another DNS (e.g. 8.8.8.8) or another network");
	}
}
