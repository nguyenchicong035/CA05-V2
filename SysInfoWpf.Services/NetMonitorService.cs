using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

public static class NetMonitorService
{
	public sealed class SelfNet
	{
		public HashSet<string> Gateways = new HashSet<string>();

		public HashSet<string> Dns = new HashSet<string>();

		public HashSet<string> SelfIps = new HashSet<string>();

		public List<(IPAddress addr, int bits)> OnLinkV6 = new List<(IPAddress, int)>();
	}

	private struct MibTcpRow
	{
		public uint state;

		public uint localAddr;

		public uint localPort;

		public uint remoteAddr;

		public uint remotePort;
	}

	public sealed class SigInfo
	{
		public bool Signed;

		public bool WindowsFile;

		public string Publisher = "";
	}

	private const int AF_INET = 2;

	private const int AF_INET6 = 23;

	private const int TCP_TABLE_OWNER_PID_ALL = 5;

	private const int TcpConnectionEstatsData = 1;

	private const uint RodSize = 96u;

	private static bool _estatsOff;

	private static readonly ConcurrentDictionary<string, string> _descByPath = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private static readonly HttpClient _http = MakeHttp(6);

	public static readonly ConcurrentDictionary<string, DateTime> SelfLookupIps = new ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

	private const uint MIB_TCP_STATE_DELETE_TCB = 12u;

	private static readonly ConcurrentDictionary<string, SigInfo> _sig = new ConcurrentDictionary<string, SigInfo>(StringComparer.OrdinalIgnoreCase);

	private static readonly HttpClient _httpLong = Capped(MakeHttp(30));

	private static readonly ConcurrentDictionary<string, string> _hostCache = new ConcurrentDictionary<string, string>();

	[DllImport("iphlpapi.dll", SetLastError = true)]
	private static extern uint GetExtendedTcpTable(nint pTcpTable, ref int dwOutBufLen, bool sort, int ipVersion, int tableClass, int reserved);

	private static int Self()
	{
		try
		{
			return Environment.ProcessId;
		}
		catch
		{
			return 0;
		}
	}

	[DllImport("iphlpapi.dll")]
	private static extern uint SetPerTcpConnectionEStats(nint row, int type, nint rw, uint rwVer, uint rwSize, uint offset);

	[DllImport("iphlpapi.dll")]
	private static extern uint GetPerTcpConnectionEStats(nint row, int type, nint rw, uint rwVer, uint rwSize, nint ros, uint rosVer, uint rosSize, nint rod, uint rodVer, uint rodSize);

	[DllImport("iphlpapi.dll")]
	private static extern uint SetPerTcp6ConnectionEStats(nint row, int type, nint rw, uint rwVer, uint rwSize, uint offset);

	[DllImport("iphlpapi.dll")]
	private static extern uint GetPerTcp6ConnectionEStats(nint row, int type, nint rw, uint rwVer, uint rwSize, nint ros, uint rosVer, uint rosSize, nint rod, uint rodVer, uint rodSize);

	private static (long inB, long outB, long segIn, long segOut) ReadEStats(nint rowPtr, bool v6, nint rw, nint rod)
	{
		if (_estatsOff)
		{
			return (inB: -1L, outB: -1L, segIn: -1L, segOut: -1L);
		}
		try
		{
			Marshal.WriteInt64(rw, 0L);
			if ((v6 ? GetPerTcp6ConnectionEStats(rowPtr, 1, rw, 0u, 1u, IntPtr.Zero, 0u, 0u, rod, 0u, 96u) : GetPerTcpConnectionEStats(rowPtr, 1, rw, 0u, 1u, IntPtr.Zero, 0u, 0u, rod, 0u, 96u)) == 0 && Marshal.ReadByte(rw) != 0)
			{
				return (inB: Marshal.ReadInt64(rod, 16), outB: Marshal.ReadInt64(rod, 0), segIn: Marshal.ReadInt64(rod, 40), segOut: Marshal.ReadInt64(rod, 32));
			}
			Marshal.WriteByte(rw, 1);
			uint num = (v6 ? SetPerTcp6ConnectionEStats(rowPtr, 1, rw, 0u, 1u, 0u) : SetPerTcpConnectionEStats(rowPtr, 1, rw, 0u, 1u, 0u));
			if (num == 5 || num == 50 || num == 120)
			{
				_estatsOff = true;
			}
		}
		catch (Exception)
		{
			_estatsOff = true;
		}
		return (inB: -1L, outB: -1L, segIn: -1L, segOut: -1L);
	}

	private static uint WirePort(int p)
	{
		return (uint)(((p & 0xFF) << 8) | ((p >> 8) & 0xFF));
	}

	private static void FillEStats(List<NetConnection> list)
	{
		if (_estatsOff || list.Count == 0)
		{
			return;
		}
		nint num = Marshal.AllocHGlobal(52);
		nint num2 = Marshal.AllocHGlobal(8);
		nint num3 = Marshal.AllocHGlobal(128);
		try
		{
			foreach (NetConnection item5 in list)
			{
				if (_estatsOff)
				{
					break;
				}
				if (item5.State != "Established" || !IPAddress.TryParse(item5.LocalIp, out IPAddress address) || !IPAddress.TryParse(item5.RemoteIp, out IPAddress address2))
				{
					continue;
				}
				byte[] addressBytes = address.GetAddressBytes();
				byte[] addressBytes2 = address2.GetAddressBytes();
				bool v = item5.V6;
				int num4 = (v ? 16 : 4);
				if (addressBytes.Length == num4 && addressBytes2.Length == num4)
				{
					Marshal.WriteInt32(num, 0, 5);
					if (!v)
					{
						Marshal.Copy(addressBytes, 0, IntPtr.Add(num, 4), 4);
						Marshal.WriteInt32(num, 8, (int)WirePort(item5.LocalPort));
						Marshal.Copy(addressBytes2, 0, IntPtr.Add(num, 12), 4);
						Marshal.WriteInt32(num, 16, (int)WirePort(item5.RemotePort));
					}
					else
					{
						Marshal.Copy(addressBytes, 0, IntPtr.Add(num, 4), 16);
						Marshal.WriteInt32(num, 20, (int)address.ScopeId);
						Marshal.WriteInt32(num, 24, (int)WirePort(item5.LocalPort));
						Marshal.Copy(addressBytes2, 0, IntPtr.Add(num, 28), 16);
						Marshal.WriteInt32(num, 44, (int)address2.ScopeId);
						Marshal.WriteInt32(num, 48, (int)WirePort(item5.RemotePort));
					}
					(long inB, long outB, long segIn, long segOut) tuple = ReadEStats(num, v, num2, num3);
					long item = tuple.inB;
					long item2 = tuple.outB;
					long item3 = tuple.segIn;
					long item4 = tuple.segOut;
					item5.BytesIn = item;
					item5.BytesOut = item2;
					item5.SegsIn = item3;
					item5.SegsOut = item4;
				}
			}
		}
		finally
		{
			Marshal.FreeHGlobal(num);
			Marshal.FreeHGlobal(num2);
			Marshal.FreeHGlobal(num3);
		}
	}

	public static List<NetConnection> ReadConnections(List<(string ip, int remotePort, int localPort, bool halfOpen)> probes = null)
	{
		Dictionary<int, (string, string, string)> names = new Dictionary<int, (string, string, string)>();
		List<NetTableParser.RawRow> list = NetTableParser.ParseTcp(ReadTable(2), v6: false);
		list.AddRange(NetTableParser.ParseTcp(ReadTable(23), v6: true));
		probes?.AddRange(NetTableParser.InboundProbes(list));
		List<NetConnection> list2 = NetTableParser.BuildTcp(list, Self(), (int pid) => ResolveProcess(pid, names));
		FillEStats(list2);
		return list2;
	}

	private static byte[] ReadTable(int family)
	{
		for (int i = 0; i < 3; i++)
		{
			int dwOutBufLen = 0;
			GetExtendedTcpTable(IntPtr.Zero, ref dwOutBufLen, sort: false, family, 5, 0);
			if (dwOutBufLen <= 0)
			{
				return Array.Empty<byte>();
			}
			dwOutBufLen += 4096;
			int val = dwOutBufLen;
			nint num = Marshal.AllocHGlobal(dwOutBufLen);
			try
			{
				switch (GetExtendedTcpTable(num, ref dwOutBufLen, sort: false, family, 5, 0))
				{
				case 122u:
					break;
				default:
					return Array.Empty<byte>();
				case 0u:
				{
					byte[] array = new byte[Math.Min(Math.Max(dwOutBufLen, 0), val)];
					Marshal.Copy(num, array, 0, array.Length);
					return array;
				}
				}
			}
			finally
			{
				Marshal.FreeHGlobal(num);
			}
		}
		return Array.Empty<byte>();
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint OpenProcess(uint access, bool inherit, int pid);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint h);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool QueryFullProcessImageName(nint h, int flags, StringBuilder buf, ref int size);

	internal static string ImagePath(int pid)
	{
		if (pid <= 4)
		{
			return "";
		}
		nint num = OpenProcess(4096u, inherit: false, pid);
		if (num == IntPtr.Zero)
		{
			return "";
		}
		try
		{
			StringBuilder stringBuilder = new StringBuilder(1024);
			int size = stringBuilder.Capacity;
			return QueryFullProcessImageName(num, 0, stringBuilder, ref size) ? stringBuilder.ToString(0, size) : "";
		}
		finally
		{
			CloseHandle(num);
		}
	}

	private static (string name, string path, string prog) ResolveProcess(int pid, Dictionary<int, (string, string, string)> cache)
	{
		if (cache.TryGetValue(pid, out var value))
		{
			return value;
		}
		string item = "(pid " + pid + ")";
		string text = "";
		string item2 = (LanguageManager.IsEnglish ? "(unknown)" : "(không rõ)");
		try
		{
			using Process process = Process.GetProcessById(pid);
			item2 = process.ProcessName;
			text = ImagePath(pid);
			if (text.Length == 0)
			{
				try
				{
					text = process.MainModule?.FileName ?? "";
				}
				catch
				{
					text = "";
				}
			}
			string text2 = null;
			if (!string.IsNullOrEmpty(text))
			{
				text2 = _descByPath.GetOrAdd(text, (string p) =>
				{
					try
					{
						FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(p);
						return string.IsNullOrWhiteSpace(versionInfo.FileDescription) ? null : versionInfo.FileDescription.Trim();
					}
					catch
					{
						return (string)null;
					}
				});
			}
			item = text2 ?? (string.IsNullOrEmpty(text) ? process.ProcessName : Path.GetFileNameWithoutExtension(text));
		}
		catch
		{
		}
		return cache[pid] = (item, text, item2);
	}

	public static SelfNet ReadSelfNet()
	{
		SelfNet selfNet = new SelfNet();
		try
		{
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				if (networkInterface.OperationalStatus != OperationalStatus.Up)
				{
					continue;
				}
				IPInterfaceProperties iPProperties = networkInterface.GetIPProperties();
				foreach (GatewayIPAddressInformation gatewayAddress in iPProperties.GatewayAddresses)
				{
					if (gatewayAddress?.Address != null)
					{
						selfNet.Gateways.Add(gatewayAddress.Address.ToString());
					}
				}
				foreach (IPAddress dnsAddress in iPProperties.DnsAddresses)
				{
					if (dnsAddress != null)
					{
						selfNet.Dns.Add(dnsAddress.ToString());
					}
				}
				foreach (UnicastIPAddressInformation unicastAddress in iPProperties.UnicastAddresses)
				{
					if (unicastAddress?.Address != null)
					{
						selfNet.SelfIps.Add(unicastAddress.Address.ToString());
						if (unicastAddress.Address.AddressFamily == AddressFamily.InterNetworkV6 && !unicastAddress.Address.IsIPv6LinkLocal && unicastAddress.PrefixLength >= 8 && unicastAddress.PrefixLength < 128)
						{
							selfNet.OnLinkV6.Add((unicastAddress.Address, unicastAddress.PrefixLength));
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NetMonitor.SelfNet", ex);
		}
		return selfNet;
	}

	public static Dictionary<string, string> ReadDnsCache()
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("root\\StandardCimv2", "SELECT Entry, Data, Type FROM MSFT_DNSClientCache");
			foreach (ManagementBaseObject item in managementObjectSearcher.Get())
			{
				using (item)
				{
					int num = Convert.ToInt32(item["Type"] ?? ((object)0));
					if (num == 1 || num == 28)
					{
						string text = item["Data"] as string;
						string text2 = item["Entry"] as string;
						if (!string.IsNullOrWhiteSpace(text) && !string.IsNullOrWhiteSpace(text2))
						{
							dictionary[text.Trim()] = text2.Trim();
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("NetMonitor.DnsCache", ex);
		}
		return dictionary;
	}

	private static HttpClient MakeHttp(int timeoutSec)
	{
		HttpClient httpClient = new HttpClient(new SocketsHttpHandler
		{
			AllowAutoRedirect = true,
			MaxAutomaticRedirections = 3,
			PooledConnectionIdleTimeout = TimeSpan.FromSeconds(5L),
			ConnectCallback = async (SocketsHttpConnectionContext ctx, CancellationToken ct) =>
			{
				Socket s = new Socket(SocketType.Stream, ProtocolType.Tcp)
				{
					NoDelay = true
				};
				try
				{
					await s.ConnectAsync(ctx.DnsEndPoint, ct).ConfigureAwait(continueOnCapturedContext: false);
					if (s.RemoteEndPoint is IPEndPoint iPEndPoint)
					{
						IPAddress iPAddress = (iPEndPoint.Address.IsIPv4MappedToIPv6 ? iPEndPoint.Address.MapToIPv4() : iPEndPoint.Address);
						SelfLookupIps[iPAddress.ToString()] = DateTime.Now;
					}
					return new NetworkStream(s, ownsSocket: true);
				}
				catch
				{
					s.Dispose();
					throw;
				}
			}
		});
		httpClient.Timeout = TimeSpan.FromSeconds(timeoutSec);
		httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
		return httpClient;
	}

	[DllImport("iphlpapi.dll")]
	private static extern uint SetTcpEntry(ref MibTcpRow row);

	private static IEnumerable<NetConnection> Matching(string program, string ip, int port)
	{
		return from c in ReadConnections()
			where string.Equals(c.Program, program, StringComparison.OrdinalIgnoreCase) && string.Equals(c.RemoteIp, ip, StringComparison.OrdinalIgnoreCase) && (c.Inbound ? c.LocalPort : c.RemotePort) == port
			select c;
	}

	public static (int closed, int skipped) CloseConnections(string program, string ip, int port)
	{
		int num = 0;
		int num2 = 0;
		foreach (NetConnection item in Matching(program, ip, port))
		{
			if (item.V6 || !IPAddress.TryParse(item.LocalIp, out IPAddress address) || !IPAddress.TryParse(item.RemoteIp, out IPAddress address2))
			{
				num2++;
				continue;
			}
			MibTcpRow row = new MibTcpRow
			{
				state = 12u,
				localAddr = BitConverter.ToUInt32(address.GetAddressBytes(), 0),
				localPort = WirePort(item.LocalPort),
				remoteAddr = BitConverter.ToUInt32(address2.GetAddressBytes(), 0),
				remotePort = WirePort(item.RemotePort)
			};
			if (SetTcpEntry(ref row) == 0)
			{
				num++;
			}
			else
			{
				num2++;
			}
		}
		return (closed: num, skipped: num2);
	}

	public static List<int> PidsFor(string program, string ip, int port)
	{
		return (from c in Matching(program, ip, port)
			select c.Pid).Distinct().ToList();
	}

	public static bool TryGetSignature(string path, out SigInfo s)
	{
		return _sig.TryGetValue(path ?? "", out s);
	}

	public static SigInfo Signature(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return new SigInfo();
		}
		if (_sig.TryGetValue(path, out var value))
		{
			return value;
		}
		value = new SigInfo();
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
		value.WindowsFile = !string.IsNullOrEmpty(folderPath) && path.StartsWith(folderPath + "\\", StringComparison.OrdinalIgnoreCase);
		try
		{
			value.Signed = File.Exists(path) && UpdateSignature.IsTrustedFile(path);
			if (value.Signed)
			{
				using X509Certificate x509Certificate = X509Certificate.CreateFromSignedFile(path);
				value.Publisher = NetMonitorLogic.SubjectCn(x509Certificate.Subject);
			}
		}
		catch (Exception)
		{
		}
		_sig[path] = value;
		return value;
	}

	public static string Sha256(string path)
	{
		using FileStream source = File.OpenRead(path);
		return Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant();
	}

	public static async Task<string> LookupDescAsync(string ip, string domain, bool online, bool title)
	{
		List<string> parts = new List<string>();
		if (online)
		{
			try
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(await _http.GetStringAsync("https://ipinfo.io/" + Uri.EscapeDataString(ip) + "/json").ConfigureAwait(continueOnCapturedContext: false));
				JsonElement r = jsonDocument.RootElement;
				if (!string.IsNullOrWhiteSpace(S("org")))
				{
					parts.Add(S("org"));
				}
				string text = string.Join(", ", new string[2]
				{
					S("city"),
					S("country")
				}.Where((string x) => !string.IsNullOrWhiteSpace(x)));
				if (text.Length > 0)
				{
					parts.Add(text);
				}
				if (!string.IsNullOrWhiteSpace(S("hostname")))
				{
					parts.Add("rDNS: " + S("hostname"));
				}
				string S(string propertyName)
				{
					if (!r.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.String)
					{
						return null;
					}
					return value.GetString();
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("NetMonitor.ipinfo", ex);
			}
		}
		if (!parts.Any((string p) => p.StartsWith("rDNS: ", StringComparison.Ordinal)))
		{
			string text2 = await ReverseDnsAsync(ip).ConfigureAwait(continueOnCapturedContext: false);
			if (text2.Length > 0)
			{
				parts.Add("rDNS: " + text2);
			}
		}
		if (title && !string.IsNullOrWhiteSpace(domain))
		{
			try
			{
				using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(6L));
				using HttpResponseMessage resp = await _http.GetAsync("https://" + domain, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
				using Stream st = await resp.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(continueOnCapturedContext: false);
				byte[] buf = new byte[262144];
				int n = 0;
				int k = default;
				while (true)
				{
					bool flag = n < buf.Length;
					if (flag)
					{
						int num;
						k = (num = await st.ReadAsync(buf.AsMemory(n), cts.Token).ConfigureAwait(continueOnCapturedContext: false));
						flag = num > 0;
					}
					if (!flag)
					{
						break;
					}
					n += k;
				}
				var (text3, text4) = NetMonitorLogic.ParseHtmlTitle(Encoding.UTF8.GetString(buf, 0, n));
				if (text3.Length > 0)
				{
					parts.Add("Web: " + text3);
				}
				if (text4.Length > 0)
				{
					parts.Add("ND: " + text4);
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("NetMonitor.title", ex2);
			}
		}
		return string.Join(" | ", parts);
	}

	public static async Task<string> DownloadTextAsync(string url)
	{
		using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(30L));
		using HttpResponseMessage resp = await _httpLong.GetAsync(url, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
		resp.EnsureSuccessStatusCode();
		return await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(continueOnCapturedContext: false);
	}

	private static HttpClient Capped(HttpClient h)
	{
		h.MaxResponseContentBufferSize = 33554432L;
		return h;
	}

	public static bool TestTls(string ip, int port, int ms)
	{
		try
		{
			using TcpClient tcpClient = new TcpClient();
			if (!tcpClient.ConnectAsync(ip, port).Wait(ms))
			{
				return false;
			}
			using SslStream sslStream = new SslStream(tcpClient.GetStream(), leaveInnerStreamOpen: false, (object _, X509Certificate? __, X509Chain? ___, SslPolicyErrors ____) => true);
			return sslStream.AuthenticateAsClientAsync(ip).Wait(ms);
		}
		catch
		{
			return false;
		}
	}

	public static async Task<string> ReverseDnsAsync(string ip)
	{
		if (string.IsNullOrWhiteSpace(ip))
		{
			return "";
		}
		if (_hostCache.TryGetValue(ip, out var value))
		{
			return value;
		}
		string host = "";
		try
		{
			IPHostEntry iPHostEntry = await Dns.GetHostEntryAsync(ip).ConfigureAwait(continueOnCapturedContext: false);
			if (!string.IsNullOrWhiteSpace(iPHostEntry?.HostName) && !string.Equals(iPHostEntry.HostName, ip, StringComparison.OrdinalIgnoreCase))
			{
				host = iPHostEntry.HostName;
			}
		}
		catch
		{
			host = "";
		}
		_hostCache[ip] = host;
		return host;
	}
}
