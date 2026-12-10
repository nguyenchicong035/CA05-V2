using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

public static class NetworkDiagLogic
{
	public enum Step
	{
		Adapter,
		Gateway,
		PingIp,
		Dns,
		PingName,
		Tcp443,
		Https,
		Portal
	}

	public sealed class Result
	{
		public Step Step { get; set; }

		public bool? Ok { get; set; }

		public string Detail { get; set; } = "";

		public long Ms { get; set; } = -1L;
	}

	public sealed record NicView(string Name, bool Physical, bool RouteVirtual, IReadOnlyList<string> Unicast, IReadOnlyList<string> GatewaysV4, bool HasGatewayV6);

	public enum GatewayKind
	{
		Route,
		VpnUnderlay,
		Unverified,
		NoGateway,
		V6Only
	}

	public sealed record GatewayPick(GatewayKind Kind, string Nic, string Gateway, string RouteNic, bool RouteVirtual);

	public enum TraceProbeKind
	{
		Hop,
		Reached,
		Silent,
		Failed
	}

	public enum TraceEnd
	{
		Reached,
		NoReply,
		MaxHops,
		Failed
	}

	public readonly record struct TraceProbe(TraceProbeKind Kind, string Address, long Ms, string Detail = "");

	public sealed record TraceHop(int Ttl, string Address, long Ms);

	public sealed class TraceResult
	{
		public string Target { get; init; } = "";

		public List<TraceHop> Hops { get; init; } = new List<TraceHop>();

		public TraceEnd? End { get; set; }

		public string Detail { get; set; } = "";

		public TraceResult Snapshot()
		{
			return new TraceResult
			{
				Target = Target,
				Hops = Hops.ToList(),
				End = End,
				Detail = Detail
			};
		}
	}

	public const int TraceMaxHops = 30;

	public const int TraceMaxSilent = 6;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static string StepName(Step s)
	{
		return s switch
		{
			Step.Adapter => L("Card mạng thật đang kết nối", "Connected physical adapter"), 
			Step.Gateway => L("Ping cổng mặc định (router)", "Ping default gateway (router)"), 
			Step.PingIp => L("Ping Internet theo IP", "Ping the Internet by IP"), 
			Step.Dns => L("Phân giải tên miền (DNS)", "Name resolution (DNS)"), 
			Step.PingName => L("Ping Internet theo tên", "Ping the Internet by name"), 
			Step.Tcp443 => L("Kết nối TCP cổng 443", "TCP connection on port 443"), 
			Step.Https => L("Truy cập HTTPS", "HTTPS access"), 
			Step.Portal => L("Kiểm tra trang đăng nhập Wi-Fi (Microsoft NCSI)", "Captive portal check (Microsoft NCSI)"), 
			_ => s.ToString(), 
		};
	}

	private static bool? Get(IEnumerable<Result> r, Step s)
	{
		return r.FirstOrDefault((Result x) => x.Step == s)?.Ok;
	}

	public static string Conclusion(IReadOnlyCollection<Result> r)
	{
		if (Get(r, Step.Adapter) == false)
		{
			return L("Không có card mạng thật nào đang kết nối — kiểm tra cáp / Wi-Fi / chế độ máy bay.", "No physical adapter is connected — check the cable / Wi-Fi / airplane mode.");
		}
		bool? flag = Get(r, Step.Gateway);
		bool? flag2 = Get(r, Step.PingIp);
		bool? flag3 = Get(r, Step.Dns);
		bool? flag4 = Get(r, Step.Tcp443);
		bool? flag5 = Get(r, Step.Https);
		bool? flag6 = Get(r, Step.Portal);
		if (flag5 == true && flag6 == false)
		{
			return L("Có Internet nhưng mạng đang chặn bằng trang đăng nhập (Wi-Fi khách sạn/quán) — mở trình duyệt để đăng nhập.", "Internet works but the network shows a sign-in page (hotel/café Wi-Fi) — open a browser to sign in.");
		}
		if (flag5 == true)
		{
			return L("Mạng hoạt động bình thường (DNS, TCP, HTTPS đều đạt).", "The network works normally (DNS, TCP and HTTPS all passed).");
		}
		if (flag3 == false && (flag2 == true || flag4 == true))
		{
			return L("Lỗi DNS: có Internet theo IP nhưng không phân giải được tên miền — thử đổi DNS (Cloudflare/Google) hoặc tắt VPN.", "DNS problem: the Internet is reachable by IP but names do not resolve — try another DNS (Cloudflare/Google) or turn off the VPN.");
		}
		if (flag == false && flag2 == false && flag4 != true)
		{
			return L("Không tới được router — lỗi mạng nội bộ (cáp, Wi-Fi yếu, router). Khởi động lại router/card mạng.", "Cannot reach the router — local network problem (cable, weak Wi-Fi, router). Restart the router/adapter.");
		}
		if (flag4 == true && flag5 == false)
		{
			return L("TCP được nhưng HTTPS lỗi — kiểm tra giờ hệ thống, proxy, phần mềm diệt virus quét HTTPS hoặc VPN.", "TCP works but HTTPS fails — check the system clock, proxy, HTTPS-scanning antivirus or VPN.");
		}
		if (flag4 == false && (flag == true || flag2 == true))
		{
			return L("Router trả lời nhưng không ra được Internet (TCP 443 lỗi) — nhà mạng, tường lửa hoặc proxy chặn.", "The router answers but the Internet is unreachable (TCP 443 failed) — ISP, firewall or proxy is blocking.");
		}
		if (r.Any((Result x) => !x.Ok.HasValue && x.Detail.Length > 0 && x.Step != Step.Adapter))
		{
			return L("Chẩn đoán chưa hoàn tất (đã hủy hoặc hết giờ).", "Diagnosis incomplete (cancelled or timed out).");
		}
		return L("Chưa xác định được nguyên nhân — xem chi tiết từng bước.", "Cause not determined — see each step.");
	}

	public static string Format(IReadOnlyCollection<Result> r, bool share)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine(L("=== CHẨN ĐOÁN MẠNG (chỉ đọc, không đổi cấu hình) ===", "=== NETWORK DIAGNOSIS (read-only, no settings changed) ==="));
		foreach (Result item in r)
		{
			string text;
			if (item.Ok == true)
			{
				text = "✓";
			}
			else
			{
				text = ((item.Ok == false) ? "✗" : "•");
			}
			string text2 = (share ? HeadlessReport.ScrubIp(item.Detail) : item.Detail);
			string text3 = ((item.Ms >= 0) ? $" ({item.Ms} ms)" : "");
			stringBuilder.AppendLine(text + " " + StepName(item.Step) + text3 + (string.IsNullOrWhiteSpace(text2) ? "" : (": " + text2)));
		}
		stringBuilder.AppendLine(L("→ Kết luận: ", "→ Conclusion: ") + Conclusion(r));
		if (share)
		{
			stringBuilder.AppendLine(L("(Đã che địa chỉ IP trong bản sao chép.)", "(IP addresses are masked in this copy.)"));
		}
		return stringBuilder.ToString().TrimEnd();
	}

	public static GatewayPick PickGateway(IReadOnlyList<NicView> nics, string routeLocalIp)
	{
		NicView nicView = ((routeLocalIp == null) ? null : nics.FirstOrDefault((NicView n) => n.Unicast.Contains(routeLocalIp)));
		List<NicView> list = nics.Where((NicView n) => n.Physical && n.GatewaysV4.Count > 0).ToList();
		string routeNic = nicView?.Name;
		bool routeVirtual = nicView?.RouteVirtual ?? false;
		if (list.Count == 0)
		{
			return new GatewayPick(nics.Any((NicView n) => n.Physical && n.HasGatewayV6) ? GatewayKind.V6Only : GatewayKind.NoGateway, null, null, routeNic, routeVirtual);
		}
		if (nicView != null && nicView.Physical && nicView.GatewaysV4.Count > 0)
		{
			return new GatewayPick(GatewayKind.Route, nicView.Name, nicView.GatewaysV4[0], routeNic, routeVirtual);
		}
		if (nicView != null && nicView.RouteVirtual && list.Count == 1)
		{
			return new GatewayPick(GatewayKind.VpnUnderlay, list[0].Name, list[0].GatewaysV4[0], routeNic, routeVirtual);
		}
		return new GatewayPick(GatewayKind.Unverified, null, null, routeNic, routeVirtual);
	}

	public static string AdapterDetail(GatewayPick p, string firstPhysical)
	{
		string text = p.Nic ?? firstPhysical;
		if (text == null)
		{
			return L("không có", "none");
		}
		if (p.RouteNic == null)
		{
			return L(text + " · chưa xác minh được tuyến mặc định", text + " · default route not verified");
		}
		if (string.Equals(p.RouteNic, text, StringComparison.OrdinalIgnoreCase))
		{
			return text;
		}
		if (!p.RouteVirtual)
		{
			return L(text + " · tuyến thực tế đi qua " + p.RouteNic, text + " · traffic actually routes via " + p.RouteNic);
		}
		return L(text + " · tuyến thực tế đi qua " + p.RouteNic + " (VPN/card ảo)", text + " · traffic actually routes via " + p.RouteNic + " (VPN/virtual adapter)");
	}

	public static Result GatewayNoPing(GatewayPick p)
	{
		return p.Kind switch
		{
			GatewayKind.V6Only => new Result
			{
				Step = Step.Gateway,
				Ok = null,
				Detail = L("chỉ có cổng mặc định IPv6 (không có IPv4) — các bước IPv4 có thể lỗi dù mạng vẫn dùng được", "only an IPv6 default gateway (no IPv4) — IPv4 steps may fail even though the network works")
			}, 
			GatewayKind.NoGateway => new Result
			{
				Step = Step.Gateway,
				Ok = false,
				Detail = L("card không có cổng mặc định (chưa nhận IP từ router?)", "the adapter has no default gateway (no IP from the router?)")
			}, 
			GatewayKind.Unverified => new Result
			{
				Step = Step.Gateway,
				Ok = null,
				Detail = ((p.RouteNic == null) ? L("chưa xác minh: không xác định được card giữ tuyến mặc định — bỏ qua ping cổng", "not verified: could not determine which adapter holds the default route — gateway ping skipped") : L("chưa xác minh: không xác định được cổng của card " + p.RouteNic + " — bỏ qua ping cổng", "not verified: could not determine the gateway of adapter " + p.RouteNic + " — gateway ping skipped"))
			}, 
			_ => null, 
		};
	}

	public static string GatewayPingDetail(GatewayPick p, string pingDetail)
	{
		if (p.Kind != GatewayKind.VpnUnderlay)
		{
			return L(pingDetail + " · card " + p.Nic, pingDetail + " · adapter " + p.Nic);
		}
		return L($"{pingDetail} · card {p.Nic} (tuyến mặc định đi qua {p.RouteNic})", $"{pingDetail} · adapter {p.Nic} (default route goes via {p.RouteNic})");
	}

	public static async Task<TraceResult> RunTraceAsync(string target, Func<int, CancellationToken, Task<TraceProbe>> probe, Action<TraceResult> onStep, CancellationToken ct)
	{
		TraceResult result = new TraceResult
		{
			Target = target
		};
		int silent = 0;
		for (int ttl = 1; ttl <= 30; ttl++)
		{
			ct.ThrowIfCancellationRequested();
			TraceProbe traceProbe = await probe(ttl, ct).ConfigureAwait(continueOnCapturedContext: false);
			result.Hops.Add(new TraceHop(ttl, (traceProbe.Kind == TraceProbeKind.Silent) ? null : traceProbe.Address, traceProbe.Ms));
			silent = ((traceProbe.Kind == TraceProbeKind.Silent) ? (silent + 1) : 0);
			if (traceProbe.Kind == TraceProbeKind.Reached)
			{
				result.End = TraceEnd.Reached;
			}
			else if (traceProbe.Kind == TraceProbeKind.Failed)
			{
				result.End = TraceEnd.Failed;
				result.Detail = traceProbe.Detail ?? "";
			}
			else if (silent >= 6)
			{
				result.End = TraceEnd.NoReply;
			}
			else if (ttl == 30)
			{
				result.End = TraceEnd.MaxHops;
			}
			onStep?.Invoke(result.Snapshot());
			if (result.End.HasValue)
			{
				break;
			}
		}
		return result;
	}

	public static string FormatTrace(TraceResult r)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine(L("=== DÒ ĐƯỜNG MẠNG tới " + r.Target + " (chỉ đọc) ===", "=== TRACE ROUTE to " + r.Target + " (read-only) ==="));
		foreach (TraceHop hop in r.Hops)
		{
			stringBuilder.AppendLine((hop.Address == null) ? $"{hop.Ttl,2}  *" : $"{hop.Ttl,2}  {hop.Ms} ms  {hop.Address}");
		}
		int count = r.Hops.Count;
		int value = count - 6 + 1;
		if (r.End == TraceEnd.Reached)
		{
			stringBuilder.AppendLine(L($"→ Đã tới đích sau {count} chặng.", $"→ Reached the target in {count} hops."));
		}
		else if (r.End == TraceEnd.NoReply)
		{
			stringBuilder.AppendLine(L($"→ Không có phản hồi từ chặng {value} trở đi. Nhiều router chặn ICMP nên đây chưa chắc là điểm hỏng.", $"→ No reply from hop {value} onward. Many routers block ICMP, so this is not necessarily the fault."));
		}
		else if (r.End == TraceEnd.MaxHops)
		{
			stringBuilder.AppendLine(L($"→ Chưa tới đích sau {count} chặng.", $"→ Target not reached after {count} hops."));
		}
		else if (r.End == TraceEnd.Failed)
		{
			stringBuilder.AppendLine(L($"→ Dừng ở chặng {count}: {r.Detail}", $"→ Stopped at hop {count}: {r.Detail}"));
		}
		return stringBuilder.ToString().TrimEnd();
	}
}
