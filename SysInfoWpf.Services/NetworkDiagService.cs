using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

public static class NetworkDiagService
{
	private const int StepTimeoutMs = 4000;

	private const string TestHost = "www.microsoft.com";

	private const string NcsiUrl = "http://www.msftconnecttest.com/connecttest.txt";

	private const string TraceTarget = "1.1.1.1";

	private const int TraceTimeoutMs = 3000;

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	private static string RouteLocalIp()
	{
		try
		{
			using Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
			socket.Connect("1.1.1.1", 53);
			return ((IPEndPoint)socket.LocalEndPoint).Address.ToString();
		}
		catch
		{
			return null;
		}
	}

	private static List<NetworkDiagLogic.NicView> ReadNics()
	{
		List<NetworkDiagLogic.NicView> list = new List<NetworkDiagLogic.NicView>();
		NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
		foreach (NetworkInterface networkInterface in allNetworkInterfaces)
		{
			try
			{
				if (networkInterface.OperationalStatus == OperationalStatus.Up && networkInterface.NetworkInterfaceType != NetworkInterfaceType.Loopback)
				{
					bool flag = DnsPresetLogic.IsVirtualAdapter(networkInterface.Name, networkInterface.Description);
					IPInterfaceProperties iPProperties = networkInterface.GetIPProperties();
					list.Add(new NetworkDiagLogic.NicView(networkInterface.Name, networkInterface.NetworkInterfaceType != NetworkInterfaceType.Tunnel && !flag, (networkInterface.NetworkInterfaceType == NetworkInterfaceType.Tunnel || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Ppp) | flag, (from u in iPProperties.UnicastAddresses
						where u.Address.AddressFamily == AddressFamily.InterNetwork
						select u.Address.ToString()).ToList(), (from x in iPProperties.GatewayAddresses
						select x?.Address into a
						where a != null && a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any)
						select a.ToString()).ToList(), iPProperties.GatewayAddresses.Any((GatewayIPAddressInformation x) => x?.Address != null && x.Address.AddressFamily == AddressFamily.InterNetworkV6 && !x.Address.Equals(IPAddress.IPv6Any))));
				}
			}
			catch
			{
			}
		}
		return list;
	}

	public static async Task<List<NetworkDiagLogic.Result>> RunAsync(Action<List<NetworkDiagLogic.Result>> onStep, CancellationToken ct)
	{
		List<NetworkDiagLogic.Result> list = new List<NetworkDiagLogic.Result>();
		List<NetworkDiagLogic.NicView> list2 = ReadNics();
		List<NetworkDiagLogic.NicView> list3 = list2.Where((NetworkDiagLogic.NicView n) => n.Physical).ToList();
		NetworkDiagLogic.GatewayPick pick = NetworkDiagLogic.PickGateway(list2, RouteLocalIp());
		Add(new NetworkDiagLogic.Result
		{
			Step = NetworkDiagLogic.Step.Adapter,
			Ok = (list3.Count > 0),
			Detail = NetworkDiagLogic.AdapterDetail(pick, list3.FirstOrDefault()?.Name)
		});
		if (list3.Count == 0)
		{
			return list;
		}
		NetworkDiagLogic.Result result = NetworkDiagLogic.GatewayNoPing(pick);
		if (result == null)
		{
			result = await PingAsync(NetworkDiagLogic.Step.Gateway, pick.Gateway, ct);
			result.Detail = NetworkDiagLogic.GatewayPingDetail(pick, result.Detail);
		}
		Add(result);
		ct.ThrowIfCancellationRequested();
		Add(await PingAsync(NetworkDiagLogic.Step.PingIp, "1.1.1.1", ct));
		ct.ThrowIfCancellationRequested();
		IPAddress[] addrs = null;
		Stopwatch sw = Stopwatch.StartNew();
		try
		{
			using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			cts.CancelAfter(4000);
			addrs = await Dns.GetHostAddressesAsync("www.microsoft.com", cts.Token).ConfigureAwait(continueOnCapturedContext: false);
			Add(new NetworkDiagLogic.Result
			{
				Step = NetworkDiagLogic.Step.Dns,
				Ok = (addrs.Length != 0),
				Ms = sw.ElapsedMilliseconds,
				Detail = "www.microsoft.com → " + string.Join(", ", from a in addrs.Take(2)
					select a.ToString())
			});
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			Add(new NetworkDiagLogic.Result
			{
				Step = NetworkDiagLogic.Step.Dns,
				Ok = false,
				Detail = L("hết giờ", "timed out")
			});
		}
		catch (SocketException ex2)
		{
			Add(new NetworkDiagLogic.Result
			{
				Step = NetworkDiagLogic.Step.Dns,
				Ok = false,
				Ms = sw.ElapsedMilliseconds,
				Detail = "www.microsoft.com: " + ex2.SocketErrorCode
			});
		}
		ct.ThrowIfCancellationRequested();
		Add(await PingAsync(NetworkDiagLogic.Step.PingName, "www.microsoft.com", ct));
		ct.ThrowIfCancellationRequested();
		IPAddress target = addrs?.FirstOrDefault((IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork) ?? IPAddress.Parse("1.1.1.1");
		sw.Restart();
		try
		{
			using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			cts.CancelAfter(4000);
			using TcpClient tcp = new TcpClient();
			await tcp.ConnectAsync(target, 443, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
			Add(new NetworkDiagLogic.Result
			{
				Step = NetworkDiagLogic.Step.Tcp443,
				Ok = true,
				Ms = sw.ElapsedMilliseconds,
				Detail = target?.ToString() + ":443"
			});
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			Add(new NetworkDiagLogic.Result
			{
				Step = NetworkDiagLogic.Step.Tcp443,
				Ok = false,
				Detail = target?.ToString() + ":443 " + L("hết giờ", "timed out")
			});
		}
		catch (SocketException ex4)
		{
			Add(new NetworkDiagLogic.Result
			{
				Step = NetworkDiagLogic.Step.Tcp443,
				Ok = false,
				Ms = sw.ElapsedMilliseconds,
				Detail = target?.ToString() + ":443 " + ex4.SocketErrorCode
			});
		}
		ct.ThrowIfCancellationRequested();
		using (HttpClient http = new HttpClient(new HttpClientHandler
		{
			AllowAutoRedirect = false,
			UseCookies = false
		})
		{
			Timeout = TimeSpan.FromMilliseconds(8000L)
		})
		{
			sw.Restart();
			try
			{
				using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Head, "https://www.microsoft.com/");
				using HttpResponseMessage httpResponseMessage = await http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
				Add(new NetworkDiagLogic.Result
				{
					Step = NetworkDiagLogic.Step.Https,
					Ok = true,
					Ms = sw.ElapsedMilliseconds,
					Detail = "HTTP " + (int)httpResponseMessage.StatusCode
				});
			}
			catch (Exception ex5) when (ex5 is HttpRequestException || (ex5 is TaskCanceledException && !ct.IsCancellationRequested))
			{
				Add(new NetworkDiagLogic.Result
				{
					Step = NetworkDiagLogic.Step.Https,
					Ok = false,
					Ms = sw.ElapsedMilliseconds,
					Detail = ((ex5 is TaskCanceledException) ? L("hết giờ", "timed out") : Short(ex5))
				});
			}
			ct.ThrowIfCancellationRequested();
			sw.Restart();
			try
			{
				bool flag = (await http.GetStringAsync("http://www.msftconnecttest.com/connecttest.txt", ct).ConfigureAwait(continueOnCapturedContext: false)).Trim() == "Microsoft Connect Test";
				Add(new NetworkDiagLogic.Result
				{
					Step = NetworkDiagLogic.Step.Portal,
					Ok = flag,
					Ms = sw.ElapsedMilliseconds,
					Detail = (flag ? L("không có trang chặn", "no sign-in page") : L("nội dung bị thay (có trang đăng nhập/chặn)", "content replaced (sign-in/blocking page)"))
				});
			}
			catch (Exception ex6) when (ex6 is HttpRequestException || (ex6 is TaskCanceledException && !ct.IsCancellationRequested))
			{
				Add(new NetworkDiagLogic.Result
				{
					Step = NetworkDiagLogic.Step.Portal,
					Ok = null,
					Ms = sw.ElapsedMilliseconds,
					Detail = L("không kiểm tra được", "could not check") + ": " + ((ex6 is TaskCanceledException) ? L("hết giờ", "timed out") : Short(ex6))
				});
			}
			return list;
		}
		void Add(NetworkDiagLogic.Result r)
		{
			list.Add(r);
			onStep?.Invoke(list.ToList());
		}
	}

	private static string Short(Exception ex)
	{
		return (ex.InnerException?.Message ?? ex.Message).Split('\n')[0].Trim();
	}

	public static Task<NetworkDiagLogic.TraceResult> TraceAsync(Action<NetworkDiagLogic.TraceResult> onStep, CancellationToken ct)
	{
		return NetworkDiagLogic.RunTraceAsync("1.1.1.1", TraceProbeAsync, onStep, ct);
	}

	private static async Task<NetworkDiagLogic.TraceProbe> TraceProbeAsync(int ttl, CancellationToken ct)
	{
		Stopwatch sw = Stopwatch.StartNew();
		try
		{
			using Ping p = new Ping();
			Task<PingReply> task = p.SendPingAsync("1.1.1.1", 3000, new byte[32], new PingOptions(ttl, dontFragment: true));
			Task task2 = await Task.WhenAny(task, Task.Delay(3500, ct)).ConfigureAwait(continueOnCapturedContext: false);
			ct.ThrowIfCancellationRequested();
			if (task2 != task)
			{
				return new NetworkDiagLogic.TraceProbe(NetworkDiagLogic.TraceProbeKind.Silent, null, -1L);
			}
			PingReply pingReply = await task.ConfigureAwait(continueOnCapturedContext: false);
			string address = ((pingReply.Address == null || pingReply.Address.Equals(IPAddress.Any)) ? null : pingReply.Address.ToString());
			NetworkDiagLogic.TraceProbe result;
			switch (pingReply.Status)
			{
			case IPStatus.Success:
				result = new NetworkDiagLogic.TraceProbe(NetworkDiagLogic.TraceProbeKind.Reached, address, sw.ElapsedMilliseconds);
				break;
			case IPStatus.TtlExpired:
			case IPStatus.TimeExceeded:
				result = new NetworkDiagLogic.TraceProbe(NetworkDiagLogic.TraceProbeKind.Hop, address, sw.ElapsedMilliseconds);
				break;
			case IPStatus.TimedOut:
				result = new NetworkDiagLogic.TraceProbe(NetworkDiagLogic.TraceProbeKind.Silent, null, -1L);
				break;
			default:
				result = new NetworkDiagLogic.TraceProbe(NetworkDiagLogic.TraceProbeKind.Failed, address, sw.ElapsedMilliseconds, pingReply.Status.ToString());
				break;
			}
			return result;
		}
		catch (PingException ex)
		{
			return new NetworkDiagLogic.TraceProbe(NetworkDiagLogic.TraceProbeKind.Failed, null, -1L, Short(ex));
		}
	}

	private static async Task<NetworkDiagLogic.Result> PingAsync(NetworkDiagLogic.Step step, string host, CancellationToken ct)
	{
		_ = 1;
		try
		{
			using Ping p = new Ping();
			Task<PingReply> task = p.SendPingAsync(host, 4000);
			Task task2 = await Task.WhenAny(task, Task.Delay(4500, ct)).ConfigureAwait(continueOnCapturedContext: false);
			ct.ThrowIfCancellationRequested();
			if (task2 != task)
			{
				return new NetworkDiagLogic.Result
				{
					Step = step,
					Ok = false,
					Detail = host + " " + L("hết giờ", "timed out")
				};
			}
			PingReply pingReply = await task.ConfigureAwait(continueOnCapturedContext: false);
			return (pingReply.Status == IPStatus.Success) ? new NetworkDiagLogic.Result
			{
				Step = step,
				Ok = true,
				Ms = pingReply.RoundtripTime,
				Detail = host
			} : new NetworkDiagLogic.Result
			{
				Step = step,
				Ok = false,
				Detail = host + " " + pingReply.Status
			};
		}
		catch (PingException ex)
		{
			return new NetworkDiagLogic.Result
			{
				Step = step,
				Ok = false,
				Detail = host + " " + Short(ex)
			};
		}
	}
}
