using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class NetMonitorLogic
{
	public sealed class DescParts
	{
		public string Org = "";

		public string Location = "";

		public string Rdns = "";

		public string Web = "";

		public string Content = "";
	}

	private static readonly Regex ErrorTitle = new Regex("^(error\\b.*|an error occurred.*|\\d{3}\\b.*|.*\\bnot found\\b.*|.*\\bforbidden|bad request|access denied|unauthori[sz]ed|service unavailable|bad gateway|gateway time-?out|internal server error|attention required.*|just a moment.*|invalid (url|request)|request rejected|welcome to nginx!?|it works!?|iis windows server|index of .*|default (web )?page|site not configured|object moved|redirect(ing)?\\.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static bool IsValidIp(string ip)
	{
		IPAddress address;
		return IPAddress.TryParse((ip ?? "").Trim(), out address);
	}

	public static bool IsNoiseIp(string ip)
	{
		if (!IPAddress.TryParse((ip ?? "").Trim(), out IPAddress address))
		{
			return true;
		}
		if (IPAddress.IsLoopback(address))
		{
			return true;
		}
		byte[] addressBytes = address.GetAddressBytes();
		if (address.AddressFamily == AddressFamily.InterNetwork)
		{
			if (addressBytes[0] == 0)
			{
				return true;
			}
			if (addressBytes[0] == 169 && addressBytes[1] == 254)
			{
				return true;
			}
			if (addressBytes[0] >= 224)
			{
				return true;
			}
			return false;
		}
		if (address.IsIPv6LinkLocal || address.IsIPv6Multicast)
		{
			return true;
		}
		if (address.Equals(IPAddress.IPv6Any))
		{
			return true;
		}
		return false;
	}

	public static string ProtectedReason(string ip, ISet<string> gateways, ISet<string> dnsServers, ISet<string> selfIps, bool en)
	{
		string text = (ip ?? "").Trim();
		if (!IPAddress.TryParse(text, out IPAddress _))
		{
			if (!en)
			{
				return "IP không hợp lệ";
			}
			return "invalid IP";
		}
		if (IsNoiseIp(text))
		{
			if (!en)
			{
				return "địa chỉ hệ thống / loopback";
			}
			return "system/loopback address";
		}
		if (gateways != null && gateways.Contains(text))
		{
			if (!en)
			{
				return "đây là gateway (bộ định tuyến) của máy";
			}
			return "this is your gateway (router)";
		}
		if (dnsServers != null && dnsServers.Contains(text))
		{
			if (!en)
			{
				return "đây là máy chủ DNS";
			}
			return "this is a DNS server";
		}
		if (selfIps != null && selfIps.Contains(text))
		{
			if (!en)
			{
				return "đây là IP của chính máy bạn";
			}
			return "this is your own PC's IP";
		}
		return null;
	}

	public static string FormatPorts(IEnumerable<int> ports, int max = 4)
	{
		List<int> list = (from p in (ports ?? Enumerable.Empty<int>()).Where((int p) => p > 0).Distinct()
			orderby p
			select p).ToList();
		if (list.Count == 0)
		{
			return "";
		}
		if (list.Count <= max)
		{
			return string.Join(", ", list);
		}
		return string.Join(", ", list.Take(max)) + " +" + (list.Count - max);
	}

	public static List<NetConnGroup> Group(IEnumerable<NetConnection> conns, Func<string, bool> isSystemPath)
	{
		Dictionary<string, NetConnGroup> dictionary = new Dictionary<string, NetConnGroup>(StringComparer.Ordinal);
		foreach (NetConnection item in conns ?? Enumerable.Empty<NetConnection>())
		{
			if (item != null && !string.IsNullOrWhiteSpace(item.RemoteIp) && !IsNoiseIp(item.RemoteIp))
			{
				string text = (string.IsNullOrWhiteSpace(item.ProcessName) ? "(?)" : item.ProcessName);
				string key = text.ToLowerInvariant() + "|" + item.RemoteIp;
				if (!dictionary.TryGetValue(key, out var value))
				{
					value = (dictionary[key] = new NetConnGroup
					{
						ProcessName = text,
						ExePath = (item.ExePath ?? ""),
						Pid = item.Pid,
						RemoteIp = item.RemoteIp,
						V6 = item.V6,
						System = (isSystemPath != null && !string.IsNullOrEmpty(item.ExePath) && isSystemPath(item.ExePath))
					});
				}
				if (item.RemotePort > 0)
				{
					value.Ports.Add(item.RemotePort);
				}
				value.Count++;
			}
		}
		return (from g in dictionary.Values
			orderby g.System ? 1 : 0, g.Count descending
			select g).ThenBy((NetConnGroup g) => g.ProcessName, StringComparer.CurrentCultureIgnoreCase).ToList();
	}

	private static uint ToNum(IPAddress a)
	{
		byte[] addressBytes = a.GetAddressBytes();
		return (uint)((addressBytes[0] << 24) | (addressBytes[1] << 16) | (addressBytes[2] << 8) | addressBytes[3]);
	}

	private static string FromNum(uint n)
	{
		return $"{n >> 24}.{(n >> 16) & 0xFF}.{(n >> 8) & 0xFF}.{n & 0xFF}";
	}

	private static bool TryV4(string s, out uint n)
	{
		n = 0u;
		string[] array = (s ?? "").Split('.');
		if (array.Length != 4 || array.Any((string p) => p.Length == 0 || p.Length > 3 || !p.All(char.IsDigit) || int.Parse(p, CultureInfo.InvariantCulture) > 255))
		{
			return false;
		}
		n = ToNum(IPAddress.Parse(s));
		return true;
	}

	public static NetBlockTarget ParseTarget(string token)
	{
		string text = (token ?? "").Trim();
		int num = text.IndexOf('%');
		if (num >= 0)
		{
			text = text.Substring(0, num);
		}
		if (text.Length == 0)
		{
			return null;
		}
		int num2 = text.IndexOf('-');
		if (num2 > 0)
		{
			if (!TryV4(text.Substring(0, num2), out var n) || !TryV4(text.Substring(num2 + 1), out var n2) || n > n2)
			{
				return null;
			}
			if (n != n2)
			{
				return new NetBlockTarget
				{
					Key = FromNum(n) + "-" + FromNum(n2),
					IsRange = true,
					Start = n,
					End = n2
				};
			}
			return Single(FromNum(n), n);
		}
		int num3 = text.IndexOf('/');
		uint n3;
		int result;
		if (num3 > 0)
		{
			if (!TryV4(text.Substring(0, num3), out n3))
			{
				return null;
			}
			if (!int.TryParse(text.Substring(num3 + 1), NumberStyles.None, CultureInfo.InvariantCulture, out result) || result < 1 || result > 32)
			{
				return null;
			}
		}
		else
		{
			if (!text.Contains('*'))
			{
				if ((!text.Contains(':') && text.Split('.').Length != 4) || !IPAddress.TryParse(text, out IPAddress address))
				{
					return null;
				}
				string key = address.ToString();
				if (address.AddressFamily != AddressFamily.InterNetwork)
				{
					return new NetBlockTarget
					{
						Key = key,
						V6 = true
					};
				}
				return Single(key, ToNum(address));
			}
			string text2 = text.TrimEnd(new char[2] { '*', '.' });
			if (text2.Length == 0 || text2.Contains('*'))
			{
				return null;
			}
			string[] array = text2.Split('.');
			if (array.Length > 3)
			{
				return null;
			}
			result = 8 * array.Length;
			if (!TryV4(string.Join(".", array.Concat(Enumerable.Repeat("0", 4 - array.Length))), out n3))
			{
				return null;
			}
		}
		uint num4 = ((result == 32) ? uint.MaxValue : ((uint)(~(-1 >>> result))));
		uint num5 = n3 & num4;
		uint end = num5 | ~num4;
		if (result != 32)
		{
			return new NetBlockTarget
			{
				Key = FromNum(num5) + "/" + result,
				IsRange = true,
				Start = num5,
				End = end
			};
		}
		return Single(FromNum(num5), num5);
	}

	private static NetBlockTarget Single(string key, uint n)
	{
		return new NetBlockTarget
		{
			Key = key,
			Start = n,
			End = n
		};
	}

	public static List<NetBlockTarget> ParseTargets(string text, out List<string> bad, out List<string> domains)
	{
		List<NetBlockTarget> list = new List<NetBlockTarget>();
		bad = new List<string>();
		domains = new List<string>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string[] array = (text ?? "").Split(new char[6] { ' ', '\t', '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string text2 in array)
		{
			NetBlockTarget netBlockTarget = ParseTarget(text2);
			if (netBlockTarget != null)
			{
				if (hashSet.Add(netBlockTarget.Key))
				{
					list.Add(netBlockTarget);
				}
				continue;
			}
			string text3 = CleanDomain(text2);
			if (text3 != null)
			{
				if (!domains.Contains(text3))
				{
					domains.Add(text3);
				}
			}
			else
			{
				bad.Add(text2);
			}
		}
		return list;
	}

	public static string CleanDomain(string s)
	{
		string text = (s ?? "").Trim().ToLowerInvariant();
		int num = text.IndexOf("://", StringComparison.Ordinal);
		if (num >= 0)
		{
			text = text.Substring(num + 3);
		}
		int num2 = text.IndexOfAny(new char[4] { '/', ':', '?', '#' });
		if (num2 >= 0)
		{
			text = text.Substring(0, num2);
		}
		text = text.Trim('.');
		if (text.Length < 3 || !text.Contains('.') || IPAddress.TryParse(text, out IPAddress _))
		{
			return null;
		}
		if (!text.All((char c) => char.IsLetterOrDigit(c) || c == '-' || c == '.'))
		{
			return null;
		}
		if (text.Split('.').Any((string l) => l.Length == 0 || l.StartsWith("-") || l.EndsWith("-")))
		{
			return null;
		}
		if (text.Split('.').Last().All(char.IsDigit))
		{
			return null;
		}
		return text;
	}

	public static string NormalizeRemote(string part)
	{
		string text = (part ?? "").Trim();
		if (text.Length == 0)
		{
			return text;
		}
		int num = text.IndexOf('-');
		if (num >= 0)
		{
			if (!IPAddress.TryParse(text.Substring(0, num).Trim(), out IPAddress address) || !IPAddress.TryParse(text.Substring(num + 1).Trim(), out IPAddress address2) || !address.Equals(address2))
			{
				return text;
			}
			return address.ToString();
		}
		int num2 = text.IndexOf('/');
		if (num2 < 0)
		{
			if (!IPAddress.TryParse(text, out IPAddress address3))
			{
				return text;
			}
			return address3.ToString();
		}
		string text2 = text.Substring(0, num2);
		string s = text.Substring(num2 + 1);
		int i;
		if (TryV4(s, out var n))
		{
			for (i = 0; i < 32 && (n & (uint)(int.MinValue >>> i)) != 0; i++)
			{
			}
		}
		else if (!int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out i))
		{
			return text;
		}
		if (IPAddress.TryParse(text2, out IPAddress address4))
		{
			text2 = address4.ToString();
		}
		if (!(text2.Contains(':') ? (i == 128) : (i == 32)))
		{
			return text2 + "/" + i.ToString(CultureInfo.InvariantCulture);
		}
		return text2;
	}

	public static bool Covers(string key, string ip)
	{
		NetBlockTarget netBlockTarget = ParseTarget(key);
		if (netBlockTarget == null || !IPAddress.TryParse((ip ?? "").Trim(), out IPAddress address))
		{
			return false;
		}
		if (netBlockTarget.V6 || address.AddressFamily != AddressFamily.InterNetwork)
		{
			return string.Equals(netBlockTarget.Key, address.ToString(), StringComparison.OrdinalIgnoreCase);
		}
		uint num = ToNum(address);
		if (num >= netBlockTarget.Start)
		{
			return num <= netBlockTarget.End;
		}
		return false;
	}

	public static string RangeUnsafeReason(NetBlockTarget t, IEnumerable<string> protectedIps, bool en)
	{
		if (t == null || !t.IsRange)
		{
			return null;
		}
		if ((long)t.End - (long)t.Start + 1 > 16777216)
		{
			if (!en)
			{
				return "dải quá rộng (rộng hơn /8)";
			}
			return "range too wide (wider than /8)";
		}
		foreach (string item in protectedIps ?? Enumerable.Empty<string>())
		{
			if (Covers(t.Key, item) && !IsNoiseIp(item))
			{
				return en ? ("range contains a system address " + item + " (gateway / DNS / this PC)") : ("dải chứa địa chỉ hệ thống " + item + " (gateway / DNS / máy này)");
			}
		}
		return null;
	}

	public static bool IsLan(NetBlockTarget t)
	{
		if (t == null || t.V6)
		{
			return false;
		}
		if (!Lan(t.Start))
		{
			return Lan(t.End);
		}
		return true;
		static bool Lan(uint n)
		{
			if (n >> 24 != 10 && n >> 20 != 2753)
			{
				return n >> 16 == 49320;
			}
			return true;
		}
	}

	public static (string title, string meta) ParseHtmlTitle(string html)
	{
		RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.Singleline;
		Match match = Regex.Match(html ?? "", "<title[^>]*>(.*?)</title>", options);
		Match match2 = Regex.Match(html ?? "", "<meta[^>]+name=[\"']description[\"'][^>]+content=[\"']([^\"']*)[\"']", options);
		string text = (match.Success ? Clean(match.Groups[1].Value) : "");
		if (IsErrorTitle(text))
		{
			return (title: "", meta: "");
		}
		string text2 = (match2.Success ? Clean(match2.Groups[1].Value) : "");
		if (text2.Length > 120)
		{
			text2 = text2.Substring(0, 120) + "...";
		}
		return (title: text, meta: text2);
		static string Clean(string s)
		{
			return Regex.Replace(WebUtility.HtmlDecode(s ?? ""), "\\s+", " ").Trim();
		}
	}

	public static bool IsErrorTitle(string title)
	{
		if (!string.IsNullOrWhiteSpace(title))
		{
			return ErrorTitle.IsMatch(title.Trim());
		}
		return false;
	}

	public static string CountryOf(string location)
	{
		int num = (location ?? "").LastIndexOf(',');
		string text = ((num >= 0) ? location.Substring(num + 1).Trim() : (location ?? "").Trim());
		if (text.Length != 2 || !char.IsLetter(text[0]) || !char.IsLetter(text[1]))
		{
			return "";
		}
		return text.ToUpperInvariant();
	}

	public static string CityOf(string location)
	{
		string text = (location ?? "").Trim();
		if (CountryOf(text).Length == 0)
		{
			if (!text.Contains(','))
			{
				if (text.Length != 2)
				{
					return text;
				}
				return "";
			}
			return text;
		}
		int num = text.LastIndexOf(',');
		if (num <= 0)
		{
			return "";
		}
		return text.Substring(0, num).Trim();
	}

	public static string DisplayDesc(string desc, bool english)
	{
		if (!english || string.IsNullOrEmpty(desc))
		{
			return desc ?? "";
		}
		string[] array = desc.Split(new string[1] { " | " }, StringSplitOptions.None);
		for (int i = 0; i < array.Length; i++)
		{
			if (array[i].StartsWith("ND: ", StringComparison.Ordinal))
			{
				array[i] = "Content: " + array[i].Substring(4);
			}
		}
		return string.Join(" | ", array);
	}

	public static DescParts ParseDesc(string desc)
	{
		DescParts descParts = new DescParts();
		string[] array = (desc ?? "").Split(new string[1] { " | " }, StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].Trim();
			if (text.StartsWith("rDNS: ", StringComparison.Ordinal))
			{
				descParts.Rdns = text.Substring(6);
			}
			else if (text.StartsWith("Web: ", StringComparison.Ordinal))
			{
				descParts.Web = text.Substring(5);
				if (IsErrorTitle(descParts.Web.Split(new string[1] { " — " }, StringSplitOptions.None)[0]))
				{
					descParts.Web = "";
				}
			}
			else if (text.StartsWith("ND: ", StringComparison.Ordinal))
			{
				descParts.Content = text.Substring(4);
			}
			else if (descParts.Org.Length == 0)
			{
				descParts.Org = text;
			}
			else if (descParts.Location.Length == 0)
			{
				descParts.Location = text;
			}
		}
		return descParts;
	}

	public static string SubjectCn(string subject)
	{
		Match match = Regex.Match(subject ?? "", "(?:^|,\\s*)CN=(?:\"([^\"]*)\"|([^,]*))");
		if (!match.Success)
		{
			return "";
		}
		return (match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value).Trim();
	}

	public static string PortName(int port)
	{
		return port switch
		{
			80 => "HTTP", 
			443 => "HTTPS", 
			8080 => "HTTP", 
			8443 => "HTTPS", 
			53 => "DNS", 
			853 => "DNS-TLS", 
			22 => "SSH", 
			21 => "FTP", 
			25 => "SMTP", 
			465 => "SMTP", 
			587 => "SMTP", 
			993 => "IMAP", 
			143 => "IMAP", 
			995 => "POP3", 
			110 => "POP3", 
			3389 => "RDP", 
			5228 => "Google Play", 
			5222 => "XMPP", 
			1935 => "RTMP", 
			3478 => "STUN", 
			5938 => "TeamViewer", 
			7680 => "Delivery Opt.", 
			_ => "", 
		};
	}

	public static string FormatDuration(TimeSpan t, bool en)
	{
		if (t < TimeSpan.Zero)
		{
			t = TimeSpan.Zero;
		}
		if (t.TotalSeconds < 60.0)
		{
			if (en)
			{
				return $"{(int)t.TotalSeconds} s";
			}
			return $"{(int)t.TotalSeconds} giây";
		}
		if (t.TotalMinutes < 60.0)
		{
			if (en)
			{
				return $"{(int)t.TotalMinutes} min";
			}
			return $"{(int)t.TotalMinutes} phút";
		}
		if (en)
		{
			return $"{(int)t.TotalHours} h {t.Minutes} min";
		}
		return $"{(int)t.TotalHours} giờ {t.Minutes} phút";
	}

	public static string Unmap(string ip)
	{
		if (!IPAddress.TryParse((ip ?? "").Trim(), out IPAddress address) || !address.IsIPv4MappedToIPv6)
		{
			return ip;
		}
		return address.MapToIPv4().ToString();
	}

	public static bool InOnLinkV6(string ip, IEnumerable<(IPAddress addr, int bits)> onLink)
	{
		if (onLink == null || !IPAddress.TryParse((ip ?? "").Trim(), out IPAddress address) || address.AddressFamily != AddressFamily.InterNetworkV6 || address.IsIPv4MappedToIPv6)
		{
			return false;
		}
		byte[] addressBytes = address.GetAddressBytes();
		foreach (var (iPAddress, num) in onLink)
		{
			if (iPAddress != null && iPAddress.AddressFamily == AddressFamily.InterNetworkV6 && num >= 8 && num <= 128)
			{
				byte[] addressBytes2 = iPAddress.GetAddressBytes();
				int num2 = num / 8;
				int num3 = num % 8;
				bool flag = true;
				for (int i = 0; (i < num2) & flag; i++)
				{
					flag = addressBytes[i] == addressBytes2[i];
				}
				if (flag && num3 > 0)
				{
					int num4 = (255 << 8 - num3) & 0xFF;
					flag = (addressBytes[num2] & num4) == (addressBytes2[num2] & num4);
				}
				if (flag)
				{
					return true;
				}
			}
		}
		return false;
	}

	public static bool IsLanIp(string ip)
	{
		NetBlockTarget netBlockTarget = ParseTarget(Unmap(ip));
		if (netBlockTarget == null)
		{
			return false;
		}
		if (!netBlockTarget.V6)
		{
			if (!IsLan(netBlockTarget))
			{
				return netBlockTarget.Start >> 16 == 43518;
			}
			return true;
		}
		string text = netBlockTarget.Key.ToLowerInvariant();
		if (!text.StartsWith("fe80") && !text.StartsWith("fc"))
		{
			return text.StartsWith("fd");
		}
		return true;
	}

	public static long AddressCount(NetBlockTarget t)
	{
		if (t != null && !t.V6)
		{
			return (long)t.End - (long)t.Start + 1;
		}
		return 1L;
	}

	public static string TcpStateName(int state)
	{
		return state switch
		{
			1 => "Closed", 
			2 => "Listen", 
			3 => "SynSent", 
			4 => "SynRcvd", 
			5 => "Established", 
			6 => "FinWait1", 
			7 => "FinWait2", 
			8 => "CloseWait", 
			9 => "Closing", 
			10 => "LastAck", 
			11 => "TimeWait", 
			12 => "DeleteTcb", 
			_ => state.ToString(CultureInfo.InvariantCulture), 
		};
	}
}
