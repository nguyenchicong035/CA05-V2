using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SysInfoWpf.Services;

public static class NetThreatLogic
{
	private static readonly Dictionary<string, string> RemoteTools = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["teamviewer"] = "TeamViewer",
		["teamviewer_service"] = "TeamViewer",
		["tv_w32"] = "TeamViewer",
		["tv_x64"] = "TeamViewer",
		["anydesk"] = "AnyDesk",
		["ultraviewer"] = "UltraViewer",
		["ultraviewer_desktop"] = "UltraViewer",
		["ultraviewer_service"] = "UltraViewer",
		["rustdesk"] = "RustDesk",
		["screenconnect.clientservice"] = "ScreenConnect",
		["screenconnect.windowsclient"] = "ScreenConnect",
		["connectwisecontrol.client"] = "ConnectWise",
		["ammyy_admin"] = "Ammyy Admin",
		["aa_v3"] = "Ammyy Admin",
		["remotepcservice"] = "RemotePC",
		["rserver3"] = "Radmin",
		["radmin"] = "Radmin",
		["winvnc"] = "VNC",
		["tvnserver"] = "TightVNC",
		["vncserver"] = "VNC",
		["uvnc_service"] = "UltraVNC",
		["splashtopstreamer"] = "Splashtop",
		["srserver"] = "Splashtop",
		["logmein"] = "LogMeIn",
		["lmiguardiansvc"] = "LogMeIn",
		["remoting_host"] = "Chrome Remote Desktop",
		["supremo"] = "Supremo",
		["dwrcs"] = "DameWare",
		["parsecd"] = "Parsec",
		["meshagent"] = "MeshCentral",
		["atera_agent"] = "Atera",
		["netsupport"] = "NetSupport",
		["client32"] = "NetSupport",
		["quickassist"] = "Quick Assist",
		["msra"] = "Windows Remote Assistance",
		["zohoassist"] = "Zoho Assist",
		["getscreen"] = "Getscreen"
	};

	private static readonly Dictionary<string, string> Tunnels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["ngrok"] = "ngrok",
		["cloudflared"] = "Cloudflare Tunnel",
		["frpc"] = "frp",
		["frps"] = "frp",
		["tor"] = "Tor",
		["chisel"] = "chisel",
		["plink"] = "PuTTY plink",
		["localtonet"] = "localtonet",
		["playit"] = "playit.gg",
		["zrok"] = "zrok",
		["bore"] = "bore"
	};

	private static readonly Dictionary<string, string> Proxyware = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["earnapp"] = "EarnApp (Bright Data)",
		["honeygain"] = "Honeygain",
		["pawns-cli"] = "IPRoyal Pawns",
		["pawns"] = "IPRoyal Pawns",
		["iproyalpawns"] = "IPRoyal Pawns",
		["packetstream"] = "PacketStream",
		["psclient"] = "PacketStream",
		["peer2profit"] = "Peer2Profit",
		["p2pclient"] = "Peer2Profit",
		["repocket"] = "Repocket",
		["traffmonetizer"] = "Traffmonetizer",
		["proxyrack"] = "Proxyrack",
		["speedshare"] = "SpeedShare",
		["grass"] = "Grass",
		["myst"] = "Mysterium",
		["bitping"] = "Bitping",
		["nodepay"] = "Nodepay",
		["proxylite"] = "ProxyLite",
		["spide"] = "Spide",
		["salad"] = "Salad",
		["uprock"] = "UpRock"
	};

	private static readonly string[] ProxySdkVendors = new string[10] { "bright data", "luminati", "infatica", "oxylabs", "netnut", "soax", "smartproxy", "decodo", "proxyrack", "iproyal" };

	private static readonly HashSet<string> Lolbins = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"powershell", "pwsh", "wscript", "cscript", "mshta", "rundll32", "regsvr32", "certutil", "bitsadmin", "msbuild",
		"installutil", "regasm", "regsvcs", "cmstp", "wmic", "msiexec", "hh", "forfiles", "curl"
	};

	private static readonly HashSet<string> Browsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "browser", "vivaldi", "coccoc", "iexplore",
		"msedgewebview2", "arc", "zen", "svchost", "system", "steam", "steamwebhelper", "epicgameslauncher", "qbittorrent", "utorrent",
		"bittorrent", "idman"
	};

	private static readonly string[] DynDomains = new string[29]
	{
		"duckdns.org", "ddns.net", "hopto.org", "zapto.org", "sytes.net", "no-ip.org", "no-ip.biz", "noip.me", "myftp.biz", "myftp.org",
		"servehttp.com", "serveftp.com", "redirectme.net", "dynu.net", "dyndns.org", "freedns.afraid.org", "ngrok.io", "ngrok-free.app", "ngrok.app", "trycloudflare.com",
		"portmap.io", "portmap.host", "serveo.net", "pagekite.me", "loca.lt", "localtonet.com", "playit.gg", "onion", "tor2web"
	};

	private static readonly string[] MiningHints = new string[16]
	{
		"pool.", "xmr", "monero", "nanopool", "2miners", "ethermine", "f2pool", "nicehash", "moneroocean", "supportxmr",
		"hashvault", "minergate", "unmineable", "herominers", "kryptex", "c3pool"
	};

	private static readonly (string key, string name, string vi, string en, string vendor)[] WatchOrgs = new (string, string, string, string, string)[15]
	{
		("huawei", "Huawei Cloud", "Trung Quốc", "China", "huawei"),
		("alibaba", "Alibaba Cloud", "Trung Quốc", "China", "alibaba"),
		("taobao", "Alibaba (Taobao)", "Trung Quốc", "China", "alibaba"),
		("aliyun", "Alibaba Cloud", "Trung Quốc", "China", "alibaba"),
		("tencent", "Tencent", "Trung Quốc", "China", "tencent"),
		("baidu", "Baidu", "Trung Quốc", "China", "baidu"),
		("bytedance", "ByteDance", "Trung Quốc", "China", "bytedance"),
		("kingsoft", "Kingsoft Cloud", "Trung Quốc", "China", "kingsoft"),
		("chinanet", "China Telecom", "Trung Quốc", "China", "\u0001"),
		("china telecom", "China Telecom", "Trung Quốc", "China", "\u0001"),
		("china unicom", "China Unicom", "Trung Quốc", "China", "\u0001"),
		("china mobile", "China Mobile", "Trung Quốc", "China", "\u0001"),
		("yandex", "Yandex", "Nga", "Russia", "yandex"),
		("mail.ru", "VK / Mail.ru", "Nga", "Russia", "mail.ru"),
		("vkontakte", "VK", "Nga", "Russia", "vk")
	};

	private static readonly Dictionary<string, (string vi, string en)> WatchCountries = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase)
	{
		["CN"] = ("Trung Quốc", "China"),
		["RU"] = ("Nga", "Russia"),
		["KP"] = ("Triều Tiên", "North Korea"),
		["IR"] = ("Iran", "Iran")
	};

	private static readonly string[] Trackers = new string[25]
	{
		"google-analytics.com", "googletagmanager.com", "doubleclick.net", "app-measurement.com", "sentry.io", "appsflyer.com", "adjust.com", "mixpanel.com", "amplitude.com", "segment.io",
		"hotjar.com", "clarity.ms", "scorecardresearch.com", "umeng.com", "bugly.qq.com", "datadoghq.com", "newrelic.com", "branch.io", "onesignal.com", "facebook.net",
		"graph.facebook.com", "tiktokv.com", "byteoversea.com", "yandex.ru", "mc.yandex.ru"
	};

	private static readonly HashSet<int> StratumPorts = new HashSet<int>
	{
		3333, 3334, 4444, 5555, 7777, 8888, 9999, 14444, 14433, 45700,
		10128, 10343, 20535
	};

	private static readonly HashSet<int> BotnetPorts = new HashSet<int>
	{
		6660, 6661, 6662, 6663, 6664, 6665, 6666, 6667, 6668, 6669,
		6697, 1337, 31337, 4444, 5552, 7000, 1604, 2404, 54984
	};

	private static readonly HashSet<int> CommonPorts = new HashSet<int>
	{
		80, 443, 8080, 8443, 53, 853, 123, 993, 995, 587,
		465, 25, 110, 143, 5228, 5222, 3478, 19302
	};

	private static string L(bool en, string vi, string e)
	{
		if (!en)
		{
			return vi;
		}
		return e;
	}

	private static bool DomainHas(string domain, IEnumerable<string> suffixes)
	{
		if (!string.IsNullOrEmpty(domain))
		{
			return suffixes.Any((string s) => domain.Equals(s, StringComparison.OrdinalIgnoreCase) || domain.EndsWith("." + s, StringComparison.OrdinalIgnoreCase));
		}
		return false;
	}

	public static bool SuspiciousPath(string exe)
	{
		if (string.IsNullOrEmpty(exe))
		{
			return false;
		}
		string text = exe.Replace('/', '\\').ToLowerInvariant();
		if (text.Contains("\\appdata\\local\\temp\\") || text.Contains("\\windows\\temp\\") || text.Contains("\\$recycle.bin\\") || text.Contains("\\users\\public\\") || text.Contains("\\downloads\\") || text.Contains("\\appdata\\local\\microsoft\\windows\\inetcache\\"))
		{
			return true;
		}
		string text2 = Path.GetDirectoryName(text) ?? "";
		if (!text2.EndsWith("\\programdata") && !text2.EndsWith("\\appdata\\roaming"))
		{
			return text2.EndsWith("\\appdata\\local");
		}
		return true;
	}

	public static string ProgramKey(string program, string exe)
	{
		return ((string.IsNullOrEmpty(exe) ? (program ?? "") : Path.GetFileNameWithoutExtension(exe)) ?? "").Trim().ToLowerInvariant();
	}

	public static ThreatResult Assess(ThreatInput x, bool en)
	{
		ThreatResult threatResult = new ThreatResult();
		if (x == null)
		{
			return threatResult;
		}
		string text = ProgramKey(x.Program, x.ExePath);
		bool flag = string.IsNullOrEmpty(x.Domain);
		bool flag2 = !CommonPorts.Contains(x.Port);
		if (x.Scan != null)
		{
			threatResult.Hit(ThreatLevel.Danger, L(en, "Bị quét cổng / tấn công", "Port scan / attack"), x.Scan.Reason(en));
		}
		if (x.BadIp)
		{
			threatResult.Hit(ThreatLevel.Danger, L(en, "IP xấu đã biết (botnet / spam)", "Known bad IP (botnet / spam)"), L(en, x.Ip + " nằm trong danh sách IP xấu (FireHOL level1 / Spamhaus DROP): mạng botnet, spam hoặc bị tội phạm chiếm. Nên chặn IP này.", x.Ip + " is on the bad IP lists (FireHOL level1 / Spamhaus DROP): botnet, spam or criminal-hijacked network. Block this IP."));
		}
		if (RemoteTools.TryGetValue(text, out var value))
		{
			threatResult.Hit(ThreatLevel.Warn, L(en, "Điều khiển từ xa", "Remote control"), L(en, value + " là phần mềm xem / điều khiển máy từ xa và đang kết nối. Nếu bạn không tự mở, có thể có người đang theo dõi màn hình hoặc điều khiển máy này.", value + " is remote viewing / control software and it is connected. If you didn't start it, someone may be watching the screen or controlling this PC."));
		}
		if (Proxyware.TryGetValue(text, out var value2) || ProxySdkVendors.Any((string v) => (x.Publisher ?? "").IndexOf(v, StringComparison.OrdinalIgnoreCase) >= 0))
		{
			threatResult.Hit(ThreatLevel.Danger, L(en, "Proxy / botnet cho thuê mạng", "Proxyware / botnet"), L(en, (value2 ?? x.Publisher) + " biến máy này thành điểm trung chuyển mạng cho người khác (proxy dân cư / botnet thu thập dữ liệu). Người lạ dùng IP của bạn để truy cập web — có thể bị liên đới nếu họ làm việc xấu. Nên gỡ ngay.", (value2 ?? x.Publisher) + " turns this PC into a network relay for others (residential proxy / scraping botnet). Strangers browse with your IP — you may be blamed for what they do. Uninstall it."));
		}
		if (x.Inbound && !NetMonitorLogic.IsLanIp(x.Ip))
		{
			bool flag3 = x.LocalPort == 3389 || x.LocalPort == 5900 || x.LocalPort == 5938 || x.LocalPort == 7070;
			threatResult.Hit((flag3 || x.Unsigned) ? ThreatLevel.Danger : ThreatLevel.Warn, L(en, "Kết nối VÀO máy", "Inbound connection"), L(en, $"Máy ngoài Internet ({x.Ip}) đang kết nối VÀO máy này qua cổng {x.LocalPort}{(flag3 ? " (điều khiển / xem màn hình từ xa)" : "")}. Nếu bạn không mở dịch vụ nào cho người ngoài, có thể máy đang bị truy cập trái phép.", $"An Internet host ({x.Ip}) is connecting INTO this PC on port {x.LocalPort}{(flag3 ? " (remote desktop / screen sharing)" : "")}. If you don't serve anything publicly, this may be unauthorized access."));
		}
		if (Tunnels.TryGetValue(text, out var value3))
		{
			threatResult.Hit(x.Unsigned ? ThreatLevel.Danger : ThreatLevel.Warn, L(en, "Đường hầm ẩn", "Hidden tunnel"), L(en, value3 + " tạo đường hầm đưa máy ra Internet / che giấu đích thật — mã độc hay dùng để điều khiển máy từ xa.", value3 + " opens a tunnel exposing this PC to the Internet / hiding the real destination — malware uses this for remote control."));
		}
		if (DomainHas(x.Domain, DynDomains))
		{
			threatResult.Hit(x.Unsigned ? ThreatLevel.Danger : ThreatLevel.Warn, L(en, "Máy chủ DNS động", "Dynamic DNS server"), L(en, "Kết nối tới " + x.Domain + " (DNS động / đường hầm công khai) — kiểu máy chủ điều khiển của mã độc RAT, botnet.", "Connects to " + x.Domain + " (dynamic DNS / public tunnel) — typical of RAT / botnet command servers."));
		}
		bool flag4 = !string.IsNullOrEmpty(x.Domain) && MiningHints.Any((string h) => x.Domain.IndexOf(h, StringComparison.OrdinalIgnoreCase) >= 0);
		if (flag4 || (!x.Inbound && StratumPorts.Contains(x.Port) && x.Unsigned))
		{
			threatResult.Hit(flag4 ? ThreatLevel.Danger : ThreatLevel.Warn, L(en, "Đào tiền ảo", "Crypto mining"), L(en, "Dấu hiệu ĐÀO TIỀN ẢO ngầm (" + (flag4 ? x.Domain : ("cổng " + x.Port)) + ") — máy chạy nóng, chậm, tốn điện.", "Signs of hidden CRYPTO MINING (" + (flag4 ? x.Domain : ("port " + x.Port)) + ") — the PC runs hot, slow and wastes power."));
		}
		if (!x.Inbound && BotnetPorts.Contains(x.Port))
		{
			threatResult.Hit(x.Unsigned ? ThreatLevel.Danger : ThreatLevel.Warn, "Botnet", L(en, $"Cổng {x.Port} hay dùng cho kênh điều khiển botnet (IRC) / mã độc mở cửa hậu.", $"Port {x.Port} is commonly used by botnet command channels (IRC) / backdoors."));
		}
		if (!x.Inbound && (x.Port == 23 || x.Port == 2323))
		{
			threatResult.Hit(ThreatLevel.Warn, "Telnet", L(en, "Kết nối Telnet (không mã hoá) — botnet kiểu Mirai hay dùng.", "Telnet connection (unencrypted) — used by Mirai-style botnets."));
		}
		if (x.FanOut >= 40 && !Browsers.Contains(text))
		{
			threatResult.Hit(x.Unsigned ? ThreatLevel.Danger : ThreatLevel.Warn, L(en, "Quét mạng / botnet", "Scanning / botnet"), L(en, $"Chương trình kết nối tới {x.FanOut} địa chỉ khác nhau trong 10 phút — giống máy bị biến thành botnet hoặc đang quét mạng.", $"The program connected to {x.FanOut} different addresses in 10 minutes — like a botnet node or a network scan."));
		}
		if (SuspiciousPath(x.ExePath))
		{
			threatResult.Hit(x.Unsigned ? ThreatLevel.Danger : ThreatLevel.Warn, L(en, "Chạy từ thư mục lạ", "Odd location"), L(en, "Chạy từ thư mục tạm / Tải về / thư mục chung (" + Path.GetDirectoryName(x.ExePath) + ") — phần mềm đàng hoàng hiếm khi ra mạng từ đây.", "Runs from a temp / Downloads / shared folder (" + Path.GetDirectoryName(x.ExePath) + ") — legitimate software rarely goes online from there."));
		}
		if (Lolbins.Contains(text) && (!(text == "msiexec") || flag))
		{
			threatResult.Hit(ThreatLevel.Warn, L(en, "Công cụ hệ thống ra mạng", "System tool online"), L(en, text + ".exe là công cụ có sẵn của Windows hay bị mã độc lợi dụng để tải thêm mã độc / gửi dữ liệu ra ngoài. Nếu bạn không chạy lệnh nào, hãy kiểm tra.", text + ".exe is a built-in Windows tool often abused by malware to download payloads / send data out. If you ran nothing, check it."));
		}
		(string, string, string, string, string) tuple = WatchOrgs.FirstOrDefault(((string key, string name, string vi, string en, string vendor) o) => !string.IsNullOrEmpty(x.Org) && x.Org.IndexOf(o.key, StringComparison.OrdinalIgnoreCase) >= 0);
		(string, string) value6;
		if (tuple.Item1 != null)
		{
			bool num = !string.IsNullOrEmpty(x.Publisher) && x.Publisher.IndexOf(tuple.Item5, StringComparison.OrdinalIgnoreCase) >= 0;
			string text2 = (x.Country ?? "").Trim().ToUpperInvariant();
			bool flag5 = text2.Length == 2 && (!WatchCountries.TryGetValue(text2, out (string, string) value4) || !(value4.Item1 == tuple.Item3));
			string value5 = (flag5 ? L(en, ", máy chủ đặt tại " + text2, ", server located in " + text2) : "");
			if (num)
			{
				threatResult.Hit(ThreatLevel.Info, flag5 ? L(en, "Máy chủ công ty " + tuple.Item3, tuple.Item4 + " company server") : L(en, "Máy chủ " + tuple.Item3, "Server in " + tuple.Item4), L(en, $"Gửi dữ liệu cho {tuple.Item2} (công ty {tuple.Item3}{value5}) — đúng hãng làm ra chương trình.", $"Sends data to {tuple.Item2} ({tuple.Item4} company{value5}) — the program's own vendor."));
			}
			else
			{
				threatResult.Hit(ThreatLevel.Warn, flag5 ? L(en, "Gửi dữ liệu cho công ty " + tuple.Item3, "Data to a " + tuple.Item4 + " company") : L(en, "Gửi dữ liệu về " + tuple.Item3, "Data to " + tuple.Item4), L(en, $"{x.Program} gửi dữ liệu cho {tuple.Item2} (công ty {tuple.Item3}{value5}), không phải hãng làm ra chương trình{(string.IsNullOrEmpty(x.Publisher) ? "" : (" (" + x.Publisher + ")"))}. Công ty này phải tuân luật giao dữ liệu cho nhà nước {tuple.Item3} — nếu nghi ngờ hãy chặn IP / dải này.", $"{x.Program} sends data to {tuple.Item2} ({tuple.Item4} company{value5}), not the program's own vendor{(string.IsNullOrEmpty(x.Publisher) ? "" : (" (" + x.Publisher + ")"))}. The company is subject to {tuple.Item4}'s data-handover laws — block this IP / range if in doubt."));
			}
		}
		else if (WatchCountries.TryGetValue(x.Country ?? "", out value6) && !x.Inbound)
		{
			threatResult.Hit(ThreatLevel.Warn, L(en, "Gửi dữ liệu về " + value6.Item1, "Data to " + value6.Item2), L(en, $"{x.Program} gửi dữ liệu về máy chủ đặt tại {value6.Item1}{(string.IsNullOrEmpty(x.Org) ? "" : (" (" + x.Org + ")"))}. Dữ liệu có thể bị thu thập — nếu không rõ lý do hãy chặn IP / dải này, hoặc chuột phải › Tin cậy nếu là phần mềm bạn dùng.", $"{x.Program} sends data to a server in {value6.Item2}{(string.IsNullOrEmpty(x.Org) ? "" : (" (" + x.Org + ")"))}. Data may be collected — block this IP / range if unsure, or right-click › Trust if it's software you use."));
		}
		if (DomainHas(x.Domain, Trackers))
		{
			threatResult.Hit(ThreatLevel.Info, L(en, "Theo dõi / thu thập số liệu", "Tracking / analytics"), L(en, x.Domain + " là dịch vụ theo dõi / thu thập số liệu sử dụng (quảng cáo, phân tích, báo lỗi).", x.Domain + " is a tracking / usage analytics service (ads, analytics, crash reports)."));
		}
		if (x.Unsigned)
		{
			if ((flag & flag2) && !x.Inbound)
			{
				threatResult.Hit(ThreatLevel.Warn, L(en, "Chưa ký số + cổng lạ", "Unsigned + odd port"), L(en, $"Chương trình CHƯA KÝ SỐ gọi thẳng IP (không tên miền) qua cổng lạ {x.Port} — cách các mã độc liên lạc với máy chủ điều khiển.", $"An UNSIGNED program calls a bare IP (no domain) on unusual port {x.Port} — how malware talks to its command server."));
			}
			else
			{
				threatResult.Hit(ThreatLevel.Info, L(en, "Chưa ký số", "Unsigned"), L(en, "Chương trình không có chữ ký số hợp lệ — không rõ nhà phát hành.", "The program has no valid digital signature — unknown publisher."));
			}
		}
		if (x.NewProgram)
		{
			threatResult.Hit(ThreatLevel.Info, L(en, "Chương trình lạ", "New program"), L(en, "Lần đầu thấy chương trình này ra mạng trên máy.", "First time this program goes online on this PC."));
		}
		return threatResult;
	}
}
