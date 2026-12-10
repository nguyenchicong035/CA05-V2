using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SysInfoWpf.Services;

public static class PrinterNetScanner
{
	public sealed class FoundPrinter
	{
		public string Ip = "";

		public bool Raw9100;

		public bool Ipp631;

		public bool Lpd515;

		public bool Wsd;

		public bool Mdns;

		public string IppPath = "/ipp/print";

		public string Manufacturer = "";

		public string Model = "";

		public string Serial = "";

		public string IdentitySource = "";

		public string SysName = "";
	}

	public sealed class ScanProgress
	{
		public int Done;

		public int Total;

		public int Found;

		public string Phase = "";
	}

	public sealed class LocalSubnet
	{
		public string Adapter = "";

		public string Ip = "";

		public string Mask = "";
	}

	private sealed class Announce
	{
		public bool Wsd;

		public bool Mdns;

		public string WsdManufacturer = "";

		public string WsdModel = "";

		public string MdnsTy = "";

		public string MdnsUsbMfg = "";

		public string MdnsUsbMdl = "";

		public string MdnsRp = "";

		public bool AnnouncedPrinter;
	}

	public const int TcpTimeoutMs = 400;

	public const int TcpConcurrency = 64;

	public const int IdentifyConcurrency = 16;

	public const int MulticastWindowMs = 2000;

	private static readonly HttpClient Http = new HttpClient(new HttpClientHandler
	{
		UseProxy = false,
		AllowAutoRedirect = false
	})
	{
		Timeout = TimeSpan.FromSeconds(4L)
	};

	private const string OidSysDescr = "1.3.6.1.2.1.1.1.0";

	private const string OidSysObjectId = "1.3.6.1.2.1.1.2.0";

	private const string OidSysName = "1.3.6.1.2.1.1.5.0";

	private const string OidHrDeviceType = "1.3.6.1.2.1.25.3.2.1.2.1";

	private const string OidHrDeviceDescr = "1.3.6.1.2.1.25.3.2.1.3.1";

	private const string OidPrtName = "1.3.6.1.2.1.43.5.1.1.16.1";

	private const string OidPrtSerial = "1.3.6.1.2.1.43.5.1.1.17.1";

	private static readonly string[] SnmpOids = new string[7] { "1.3.6.1.2.1.1.1.0", "1.3.6.1.2.1.1.2.0", "1.3.6.1.2.1.1.5.0", "1.3.6.1.2.1.25.3.2.1.2.1", "1.3.6.1.2.1.25.3.2.1.3.1", "1.3.6.1.2.1.43.5.1.1.16.1", "1.3.6.1.2.1.43.5.1.1.17.1" };

	private static string L(string vi, string en)
	{
		if (!LanguageManager.IsEnglish)
		{
			return vi;
		}
		return en;
	}

	public static List<LocalSubnet> GetLocalSubnets()
	{
		List<LocalSubnet> list = new List<LocalSubnet>();
		List<LocalSubnet> list2 = new List<LocalSubnet>();
		try
		{
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				try
				{
					List<LocalSubnet> list3;
					if (networkInterface.OperationalStatus == OperationalStatus.Up && networkInterface.NetworkInterfaceType != NetworkInterfaceType.Loopback && networkInterface.NetworkInterfaceType != NetworkInterfaceType.Tunnel && networkInterface.NetworkInterfaceType != NetworkInterfaceType.Ppp)
					{
						list3 = list;
						if (!PrinterNetScanLogic.IsVirtualAdapter(networkInterface.Name, networkInterface.Description))
						{
							goto IL_008b;
						}
						if (PrinterNetScanLogic.IsHyperVSwitchAdapter(networkInterface.Name, networkInterface.Description))
						{
							list3 = list2;
							goto IL_008b;
						}
					}
					continue;
					IL_008b:
					IPInterfaceProperties iPProperties = networkInterface.GetIPProperties();
					if (!iPProperties.GatewayAddresses.Any((GatewayIPAddressInformation g) => g?.Address != null && g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
					{
						continue;
					}
					foreach (UnicastIPAddressInformation unicastAddress in iPProperties.UnicastAddresses)
					{
						if (unicastAddress.Address.AddressFamily != AddressFamily.InterNetwork)
						{
							continue;
						}
						string text = unicastAddress.Address.ToString();
						if (PrinterNetScanLogic.TryParseIPv4(text, out var value) && PrinterNetScanLogic.IsUsableHostIPv4(value))
						{
							string text2 = ((unicastAddress.IPv4Mask != null) ? unicastAddress.IPv4Mask.ToString() : "255.255.255.0");
							if (text2 == "0.0.0.0")
							{
								text2 = PrinterNetScanLogic.FormatIPv4(PrinterNetScanLogic.PrefixToMask(unicastAddress.PrefixLength));
							}
							list3.Add(new LocalSubnet
							{
								Adapter = networkInterface.Name,
								Ip = text,
								Mask = text2
							});
						}
					}
				}
				catch
				{
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Log("PrinterNet", "Warn", "Không liệt kê được card mạng: " + Diag.Reason(ex), ex);
		}
		if (list.Count <= 0)
		{
			return list2;
		}
		return list;
	}

	public static async Task<List<FoundPrinter>> ScanAsync(IProgress<ScanProgress> progress, Action<FoundPrinter> onFound, CancellationToken ct)
	{
		ConcurrentDictionary<string, FoundPrinter> found = new ConcurrentDictionary<string, FoundPrinter>();
		List<LocalSubnet> localSubnets = GetLocalSubnets();
		Diag.Log("PrinterNet", "Info", "Bắt đầu quét máy in mạng: " + ((localSubnets.Count == 0) ? "không có card mạng phù hợp" : string.Join("; ", localSubnets.Select((LocalSubnet s) => s.Adapter + " " + s.Ip + "/" + PrinterNetScanLogic.MaskToPrefix(PrinterNetScanLogic.TryParseIPv4(s.Mask, out var value) ? value : 0u)))));
		if (localSubnets.Count == 0)
		{
			return new List<FoundPrinter>();
		}
		HashSet<string> localIps = new HashSet<string>(localSubnets.Select((LocalSubnet s) => s.Ip));
		List<string> list = (from h in localSubnets.SelectMany((LocalSubnet s) => PrinterNetScanLogic.HostsToScan(s.Ip, s.Mask))
			where !localIps.Contains(h)
			select h).Distinct().ToList();
		Task<Dictionary<string, Announce>> announceTask = DiscoverAnnouncementsAsync(localSubnets.Select((LocalSubnet s) => s.Ip).ToList(), ct);
		ScanProgress st = new ScanProgress
		{
			Total = list.Count,
			Phase = L("Đang quét cổng 9100 / 631 / 515…", "Scanning ports 9100 / 631 / 515…")
		};
		progress?.Report(Snapshot(st));
		SemaphoreSlim tcpGate = new SemaphoreSlim(64);
		SemaphoreSlim idGate = new SemaphoreSlim(16);
		ConcurrentDictionary<string, bool> scanned = new ConcurrentDictionary<string, bool>();
		List<Task> tasks = ((IEnumerable<string>)list).Select((Func<string, Task>)(async (string ip) =>
		{
			await tcpGate.WaitAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			bool[] ports;
			try
			{
				ports = await ProbePortsAsync(ip, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			finally
			{
				tcpGate.Release();
			}
			scanned[ip] = true;
			Interlocked.Increment(ref st.Done);
			if ((st.Done & 7) == 0 || st.Done == st.Total)
			{
				progress?.Report(Snapshot(st));
			}
			await HandleHost(ip, ports).ConfigureAwait(continueOnCapturedContext: false);
		})).ToList();
		try
		{
			await Task.WhenAll(tasks).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			Diag.Log("PrinterNet", "Warn", "Lỗi khi quét host: " + Diag.Reason(ex2), ex2);
		}
		ct.ThrowIfCancellationRequested();
		Dictionary<string, Announce> dictionary;
		try
		{
			dictionary = await announceTask.ConfigureAwait(continueOnCapturedContext: false);
		}
		catch
		{
			dictionary = new Dictionary<string, Announce>();
		}
		List<string> list2 = dictionary.Keys.Where((string ip) => !scanned.ContainsKey(ip) && !localIps.Contains(ip)).ToList();
		if (list2.Count > 0)
		{
			st.Phase = L($"Kiểm tra {list2.Count} máy in quảng bá qua WSD / mDNS…", $"Checking {list2.Count} printers advertised over WSD / mDNS…");
			st.Total += list2.Count;
			progress?.Report(Snapshot(st));
			await Task.WhenAll(((IEnumerable<string>)list2).Select((Func<string, Task>)(async (string ip) =>
			{
				bool[] ports = await ProbePortsAsync(ip, ct).ConfigureAwait(continueOnCapturedContext: false);
				Interlocked.Increment(ref st.Done);
				await HandleHost(ip, ports).ConfigureAwait(continueOnCapturedContext: false);
			}))).ConfigureAwait(continueOnCapturedContext: false);
		}
		st.Phase = L("Xong", "Done");
		progress?.Report(Snapshot(st));
		Diag.Log("PrinterNet", "Info", "Quét máy in mạng xong: " + st.Done + " host, " + found.Count + " máy in.");
		return found.Values.OrderBy((FoundPrinter f) => PrinterNetScanLogic.TryParseIPv4(f.Ip, out var value) ? value : 0u).ToList();
		async Task HandleHost(string ip, bool[] ports)
		{
			if (ports[0] || ports[1] || ports[2])
			{
				Dictionary<string, Announce> dictionary2;
				try
				{
					dictionary2 = await announceTask.ConfigureAwait(continueOnCapturedContext: false);
				}
				catch
				{
					dictionary2 = new Dictionary<string, Announce>();
				}
				dictionary2.TryGetValue(ip, out var a);
				await idGate.WaitAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				FoundPrinter foundPrinter;
				try
				{
					foundPrinter = await IdentifyAsync(ip, ports[0], ports[1], ports[2], a, ct).ConfigureAwait(continueOnCapturedContext: false);
				}
				finally
				{
					idGate.Release();
				}
				if (foundPrinter != null && found.TryAdd(ip, foundPrinter))
				{
					Interlocked.Increment(ref st.Found);
					Diag.Log("PrinterNet", "Info", "Tìm thấy máy in " + ip + ": " + foundPrinter.Manufacturer + " " + foundPrinter.Model + " [" + PrinterNetScanLogic.PortsLabel(foundPrinter.Raw9100, foundPrinter.Ipp631, foundPrinter.Lpd515, foundPrinter.Wsd, foundPrinter.Mdns) + "] nguồn " + foundPrinter.IdentitySource);
					try
					{
						onFound?.Invoke(foundPrinter);
					}
					catch
					{
					}
					progress?.Report(Snapshot(st));
				}
			}
		}
	}

	private static ScanProgress Snapshot(ScanProgress s)
	{
		return new ScanProgress
		{
			Done = Volatile.Read(in s.Done),
			Total = s.Total,
			Found = Volatile.Read(in s.Found),
			Phase = s.Phase
		};
	}

	private static async Task<bool[]> ProbePortsAsync(string ip, CancellationToken ct)
	{
		if (!IPAddress.TryParse(ip, out IPAddress addr))
		{
			return new bool[3];
		}
		return await Task.WhenAll(PrinterNetScanLogic.ScanPorts.Select((int p) => TcpOpenAsync(addr, p, 400, ct)).ToArray()).ConfigureAwait(continueOnCapturedContext: false);
	}

	private static async Task<bool> TcpOpenAsync(IPAddress ip, int port, int timeoutMs, CancellationToken ct)
	{
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		using Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		cts.CancelAfter(timeoutMs);
		try
		{
			await s.ConnectAsync(new IPEndPoint(ip, port), cts.Token).ConfigureAwait(continueOnCapturedContext: false);
			bool connected = s.Connected;
			try
			{
				s.Shutdown(SocketShutdown.Both);
			}
			catch
			{
			}
			return connected;
		}
		catch
		{
			ct.ThrowIfCancellationRequested();
			return false;
		}
	}

	private static async Task<FoundPrinter> IdentifyAsync(string ip, bool raw, bool ipp, bool lpd, Announce a, CancellationToken ct)
	{
		PrinterNetScanLogic.IdentityInput input = new PrinterNetScanLogic.IdentityInput();
		string ippPath = PrinterNetScanLogic.NormalizeIppPath(a?.MdnsRp);
		if (a != null)
		{
			input.WsdManufacturer = a.WsdManufacturer;
			input.WsdModel = a.WsdModel;
			input.MdnsTy = a.MdnsTy;
			input.MdnsUsbMfg = a.MdnsUsbMfg;
			input.MdnsUsbMdl = a.MdnsUsbMdl;
			input.AnnouncedAsPrinter = a.AnnouncedPrinter;
		}
		Task<Dictionary<string, string>> task = Task.Run(() => QuerySnmp(ip), ct);
		Task<Tuple<string, Dictionary<string, string>>> ippTask = (ipp ? QueryIppAsync(ip, ippPath, ct) : Task.FromResult<Tuple<string, Dictionary<string, string>>>(null));
		Dictionary<string, string> snmp = null;
		Tuple<string, Dictionary<string, string>> ippRes = null;
		try
		{
			snmp = await task.ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch
		{
		}
		try
		{
			ippRes = await ippTask.ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch
		{
		}
		ct.ThrowIfCancellationRequested();
		if (snmp != null)
		{
			input.SysDescr = Get("1.3.6.1.2.1.1.1.0");
			input.SysObjectId = Get("1.3.6.1.2.1.1.2.0");
			input.SysName = Get("1.3.6.1.2.1.1.5.0");
			input.HrDeviceType = Get("1.3.6.1.2.1.25.3.2.1.2.1");
			input.HrDeviceDescr = Get("1.3.6.1.2.1.25.3.2.1.3.1");
			input.PrtGeneralPrinterName = Get("1.3.6.1.2.1.43.5.1.1.16.1");
			input.PrtSerial = Get("1.3.6.1.2.1.43.5.1.1.17.1");
			input.HasPrinterMib = snmp.ContainsKey("1.3.6.1.2.1.43.5.1.1.16.1") || snmp.ContainsKey("1.3.6.1.2.1.43.5.1.1.17.1");
		}
		if (ippRes != null)
		{
			ippPath = ippRes.Item1;
			ippRes.Item2.TryGetValue("printer-make-and-model", out var value);
			ippRes.Item2.TryGetValue("printer-device-id", out var value2);
			input.IppMakeModel = value ?? "";
			input.IppDeviceId = value2 ?? "";
		}
		PrinterNetScanLogic.Identity identity = PrinterNetScanLogic.DeriveIdentity(input);
		if (!PrinterNetScanLogic.IsLikelyPrinter(raw, ipp, lpd, identity))
		{
			Diag.Log("PrinterNet", "Info", "Bỏ qua " + ip + " (không giống máy in): " + Short(input.SysDescr));
			return null;
		}
		return new FoundPrinter
		{
			Ip = ip,
			Raw9100 = raw,
			Ipp631 = ipp,
			Lpd515 = lpd,
			Wsd = (a?.Wsd ?? false),
			Mdns = (a?.Mdns ?? false),
			IppPath = ippPath,
			Manufacturer = identity.Manufacturer,
			Model = identity.Model,
			Serial = identity.Serial,
			IdentitySource = ((identity.Source.Length > 0) ? identity.Source : L("cổng TCP", "TCP port")),
			SysName = input.SysName
		};
		string Get(string oid)
		{
			if (!snmp.TryGetValue(oid, out var value3))
			{
				return "";
			}
			return value3;
		}
	}

	private static string Short(string s)
	{
		s = (s ?? "").Trim();
		if (s.Length > 120)
		{
			return s.Substring(0, 120) + "…";
		}
		return s;
	}

	private static Dictionary<string, string> QuerySnmp(string ip)
	{
		if (SnmpClient.TryGetValues(ip, SnmpOids, 900, out var values) && values.Count > 0)
		{
			return values;
		}
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		string[] array = new string[4] { "1.3.6.1.2.1.1.1.0", "1.3.6.1.2.1.25.3.2.1.3.1", "1.3.6.1.2.1.43.5.1.1.16.1", "1.3.6.1.2.1.1.2.0" };
		foreach (string text in array)
		{
			if (!SnmpClient.TryGetValues(ip, new string[1] { text }, 700, out var values2, 0))
			{
				if (text == "1.3.6.1.2.1.1.1.0")
				{
					break;
				}
				continue;
			}
			foreach (KeyValuePair<string, string> item in values2)
			{
				dictionary[item.Key] = item.Value;
			}
		}
		return dictionary;
	}

	private static async Task<Tuple<string, Dictionary<string, string>>> QueryIppAsync(string ip, string preferredPath, CancellationToken ct)
	{
		List<string> list = new List<string> { preferredPath, "/ipp/print", "/ipp", "/" }.Distinct().ToList();
		foreach (string path in list)
		{
			ct.ThrowIfCancellationRequested();
			string requestUri = PrinterNetScanLogic.IppUrl(ip, path);
			string printerUri = "ipp://" + ip + ":" + 631 + path;
			try
			{
				using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
				cts.CancelAfter(2000);
				ByteArrayContent byteArrayContent = new ByteArrayContent(PrinterNetScanLogic.BuildIppGetPrinterAttributes(printerUri, 1));
				byteArrayContent.Headers.ContentType = new MediaTypeHeaderValue("application/ipp");
				using HttpResponseMessage resp = await Http.PostAsync(requestUri, byteArrayContent, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
				if (!resp.IsSuccessStatusCode)
				{
					goto end_IL_01ae;
				}
				Tuple<int, Dictionary<string, string>> tuple = PrinterNetScanLogic.ParseIppResponse(await resp.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(continueOnCapturedContext: false));
				if (tuple.Item1 >= 0 && tuple.Item1 < 1024 && tuple.Item2.Count > 0)
				{
					return Tuple.Create(path, tuple.Item2);
				}
				continue;
				end_IL_01ae:;
			}
			catch (OperationCanceledException)
			{
				if (ct.IsCancellationRequested)
				{
					throw;
				}
			}
			catch
			{
			}
		}
		return null;
	}

	private static async Task<Dictionary<string, Announce>> DiscoverAnnouncementsAsync(List<string> localIps, CancellationToken ct)
	{
		ConcurrentDictionary<string, Announce> result = new ConcurrentDictionary<string, Announce>();
		ConcurrentDictionary<string, Tuple<string, PrinterNetScanLogic.WsdMatch>> wsdEndpoints = new ConcurrentDictionary<string, Tuple<string, PrinterNetScanLogic.WsdMatch>>();
		List<Task> list = new List<Task>();
		foreach (string lip in localIps)
		{
			list.Add(Task.Run(() =>
			{
				WsdProbe(lip, result, wsdEndpoints, ct);
			}, ct));
			list.Add(Task.Run(() =>
			{
				MdnsQuery(lip, result, ct);
			}, ct));
		}
		try
		{
			await Task.WhenAll(list).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			Diag.Log("PrinterNet", "Warn", "WSD / mDNS lỗi: " + Diag.Reason(ex2), ex2);
		}
		await Task.WhenAll(((IEnumerable<KeyValuePair<string, Tuple<string, PrinterNetScanLogic.WsdMatch>>>)wsdEndpoints).Select((Func<KeyValuePair<string, Tuple<string, PrinterNetScanLogic.WsdMatch>>, Task>)(async (KeyValuePair<string, Tuple<string, PrinterNetScanLogic.WsdMatch>> kv) =>
		{
			string ip = kv.Key;
			PrinterNetScanLogic.WsdMatch m = kv.Value.Item2;
			foreach (string item in m.XAddrs.Take(2))
			{
				try
				{
					using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
					cts.CancelAfter(2000);
					StringContent stringContent = new StringContent(PrinterNetScanLogic.BuildWsdGetMetadata(m.EndpointAddress, Guid.NewGuid().ToString()), Encoding.UTF8);
					stringContent.Headers.ContentType = MediaTypeHeaderValue.Parse("application/soap+xml; charset=utf-8");
					using (HttpResponseMessage resp = await Http.PostAsync(item, stringContent, cts.Token).ConfigureAwait(continueOnCapturedContext: false))
					{
						if (!resp.IsSuccessStatusCode)
						{
							goto end_IL_016b;
						}
						Tuple<string, string, string> tuple = PrinterNetScanLogic.ParseWsdMetadata(await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(continueOnCapturedContext: false));
						if (result.TryGetValue(ip, out var value) && (tuple.Item1.Length > 0 || tuple.Item2.Length > 0))
						{
							lock (value)
							{
								value.WsdManufacturer = tuple.Item1;
								value.WsdModel = tuple.Item2;
							}
							break;
						}
						goto end_IL_008f;
						end_IL_016b:;
					}
					end_IL_008f:;
				}
				catch (OperationCanceledException)
				{
					if (ct.IsCancellationRequested)
					{
						return;
					}
				}
				catch
				{
				}
			}
		}))).ConfigureAwait(continueOnCapturedContext: false);
		ct.ThrowIfCancellationRequested();
		Diag.Log("PrinterNet", "Info", "WSD / mDNS: " + result.Count + " thiết bị quảng bá máy in.");
		return new Dictionary<string, Announce>(result);
	}

	private static void WsdProbe(string localIp, ConcurrentDictionary<string, Announce> result, ConcurrentDictionary<string, Tuple<string, PrinterNetScanLogic.WsdMatch>> endpoints, CancellationToken ct)
	{
		try
		{
			using UdpClient udpClient = new UdpClient(new IPEndPoint(IPAddress.Parse(localIp), 0));
			udpClient.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, IPAddress.Parse(localIp).GetAddressBytes());
			udpClient.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 1);
			byte[] bytes = Encoding.UTF8.GetBytes(PrinterNetScanLogic.BuildWsdProbe(Guid.NewGuid().ToString()));
			IPEndPoint endPoint = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 3702);
			udpClient.Send(bytes, bytes.Length, endPoint);
			ReceiveLoop(udpClient, ct, (byte[] data, IPEndPoint from) =>
			{
				foreach (PrinterNetScanLogic.WsdMatch item in from x in PrinterNetScanLogic.ParseWsdProbeMatches(Encoding.UTF8.GetString(data))
					where x.IsPrinter
					select x)
				{
					string text = from.Address.ToString();
					Announce orAdd = result.GetOrAdd(text, (string _) => new Announce());
					lock (orAdd)
					{
						orAdd.Wsd = true;
						orAdd.AnnouncedPrinter = true;
					}
					endpoints.TryAdd(text, Tuple.Create(text, item));
				}
			});
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			Diag.Log("PrinterNet", "Info", "WSD probe trên " + localIp + " không chạy được: " + Diag.Reason(ex));
		}
	}

	private static void MdnsQuery(string localIp, ConcurrentDictionary<string, Announce> result, CancellationToken ct)
	{
		try
		{
			using UdpClient udpClient = new UdpClient(new IPEndPoint(IPAddress.Parse(localIp), 0));
			udpClient.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, IPAddress.Parse(localIp).GetAddressBytes());
			udpClient.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 255);
			byte[] array = PrinterNetScanLogic.BuildMdnsQuery();
			udpClient.Send(array, array.Length, new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353));
			ReceiveLoop(udpClient, ct, (byte[] data, IPEndPoint from) =>
			{
				PrinterNetScanLogic.MdnsInfo mdnsInfo = PrinterNetScanLogic.ParseMdnsResponse(data);
				if (mdnsInfo.IsResponse && (mdnsInfo.PtrTargets.Any((string t) => t.IndexOf("_ipp._tcp", StringComparison.OrdinalIgnoreCase) >= 0) || mdnsInfo.Txt.Count > 0))
				{
					string text = PrinterNetScanLogic.MdnsPrinterIp(mdnsInfo.IPv4, from.Address.ToString());
					if (text.Length != 0)
					{
						Announce orAdd = result.GetOrAdd(text, (string _) => new Announce());
						lock (orAdd)
						{
							orAdd.Mdns = true;
							orAdd.AnnouncedPrinter = true;
							if (mdnsInfo.Txt.TryGetValue("ty", out var value))
							{
								orAdd.MdnsTy = value;
							}
							if (mdnsInfo.Txt.TryGetValue("usb_MFG", out var value2))
							{
								orAdd.MdnsUsbMfg = value2;
							}
							if (mdnsInfo.Txt.TryGetValue("usb_MDL", out var value3))
							{
								orAdd.MdnsUsbMdl = value3;
							}
							if (mdnsInfo.Txt.TryGetValue("rp", out var value4))
							{
								orAdd.MdnsRp = value4;
							}
						}
					}
				}
			});
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			Diag.Log("PrinterNet", "Info", "mDNS trên " + localIp + " không chạy được: " + Diag.Reason(ex));
		}
	}

	private static void ReceiveLoop(UdpClient udp, CancellationToken ct, Action<byte[], IPEndPoint> handle)
	{
		DateTime dateTime = DateTime.UtcNow.AddMilliseconds(2000.0);
		while (DateTime.UtcNow < dateTime)
		{
			ct.ThrowIfCancellationRequested();
			int receiveTimeout = (int)Math.Max(50.0, Math.Min(250.0, (dateTime - DateTime.UtcNow).TotalMilliseconds));
			udp.Client.ReceiveTimeout = receiveTimeout;
			try
			{
				IPEndPoint remoteEP = new IPEndPoint(IPAddress.Any, 0);
				byte[] array = udp.Receive(ref remoteEP);
				if (array != null && array.Length != 0 && remoteEP.AddressFamily == AddressFamily.InterNetwork)
				{
					try
					{
						handle(array, remoteEP);
					}
					catch
					{
					}
				}
			}
			catch (SocketException)
			{
			}
		}
	}
}
