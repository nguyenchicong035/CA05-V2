using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;

namespace SysInfoWpf.Services;

public sealed class NetScanDetector
{
	public sealed class Alert
	{
		public string Ip = "";

		public SortedSet<int> Ports = new SortedSet<int>();

		public int Hits;

		public DateTime Until;

		public int Sensitive => Enumerable.Count(Ports, SensitivePorts.Contains);

		public string Reason(bool en)
		{
			string value = NetMonitorLogic.FormatPorts(Ports, 8);
			return L(en, $"{Ip} dò {Ports.Count} cổng trên máy này ({value}), {Hits} lần trong 1 phút{((Sensitive > 0) ? $", trong đó {Sensitive} cổng nhạy cảm (điều khiển từ xa, chia sẻ tệp, cơ sở dữ liệu…)" : "")}. Đây là dấu hiệu QUÉT CỔNG / TẤN CÔNG — nên chặn IP này.", $"{Ip} probed {Ports.Count} port(s) on this PC ({value}), {Hits} attempt(s) within a minute{((Sensitive > 0) ? $", {Sensitive} of them sensitive (remote desktop, file sharing, databases…)" : "")}. This looks like a port scan or an attack — block this IP.");
		}
	}

	public static readonly TimeSpan Window = TimeSpan.FromSeconds(60L);

	public static readonly TimeSpan Hold = TimeSpan.FromMinutes(30L);

	public const int SensitiveLimit = 2;

	public const int PortLimit = 4;

	public const int HitLimit = 15;

	public static readonly HashSet<int> SensitivePorts = new HashSet<int>
	{
		21, 22, 23, 25, 135, 136, 137, 138, 139, 445,
		1433, 1434, 1521, 3306, 3389, 4444, 5432, 5900, 5985, 5986,
		6379, 8080, 8443, 9200, 27017
	};

	private readonly Dictionary<string, (string ip, int localPort, DateTime t, bool half)> _seen = new Dictionary<string, (string, int, DateTime, bool)>(StringComparer.Ordinal);

	private readonly Dictionary<string, Alert> _alerts = new Dictionary<string, Alert>(StringComparer.OrdinalIgnoreCase);

	public IReadOnlyList<(IPAddress addr, int bits)> OnLink { get; set; }

	public int Count => _alerts.Count;

	private static string L(bool en, string vi, string e)
	{
		if (!en)
		{
			return vi;
		}
		return e;
	}

	public List<Alert> Observe(IEnumerable<(string ip, int remotePort, int localPort)> inbound, DateTime now)
	{
		return Observe((inbound ?? Enumerable.Empty<(string, int, int)>()).Select(((string ip, int remotePort, int localPort) x) => (ip: x.ip, remotePort: x.remotePort, localPort: x.localPort, true)), now);
	}

	public List<Alert> Observe(IEnumerable<(string ip, int remotePort, int localPort, bool halfOpen)> inbound, DateTime now)
	{
		foreach (var item5 in inbound ?? Enumerable.Empty<(string, int, int, bool)>())
		{
			string item = item5.ip;
			int item2 = item5.remotePort;
			int item3 = item5.localPort;
			bool item4 = item5.halfOpen;
			string text = NetMonitorLogic.Unmap(item);
			if (!string.IsNullOrEmpty(text) && !NetMonitorLogic.IsNoiseIp(text) && !NetMonitorLogic.IsLanIp(text) && !NetMonitorLogic.InOnLinkV6(text, OnLink))
			{
				string key = text + "|" + item2 + "|" + item3;
				if (!_seen.TryGetValue(key, out (string, int, DateTime, bool) value))
				{
					_seen[key] = (text, item3, now, item4);
				}
				else if (item4 && !value.Item4)
				{
					_seen[key] = (value.Item1, value.Item2, value.Item3, true);
				}
			}
		}
		foreach (string item6 in (from kv in _seen
			where now - kv.Value.t > Window
			select kv.Key).ToList())
		{
			_seen.Remove(item6);
		}
		foreach (string item7 in (from kv in _alerts
			where now > kv.Value.Until
			select kv.Key).ToList())
		{
			_alerts.Remove(item7);
		}
		List<Alert> list = new List<Alert>();
		foreach (IGrouping<string, (string, int, DateTime, bool)> item8 in _seen.Values.GroupBy(((string ip, int localPort, DateTime t, bool half) v) => v.ip, StringComparer.OrdinalIgnoreCase))
		{
			SortedSet<int> sortedSet = new SortedSet<int>(item8.Select(((string ip, int localPort, DateTime t, bool half) v) => v.localPort));
			int num = item8.Count(((string ip, int localPort, DateTime t, bool half) v) => v.half);
			if (Enumerable.Count(sortedSet, SensitivePorts.Contains) >= 2 || sortedSet.Count >= 4 || num >= 15)
			{
				if (!_alerts.TryGetValue(item8.Key, out var value2))
				{
					value2 = new Alert
					{
						Ip = item8.Key
					};
					_alerts[item8.Key] = value2;
					list.Add(value2);
				}
				value2.Ports.UnionWith(sortedSet);
				value2.Hits = Math.Max(value2.Hits, num);
				value2.Until = now + Hold;
			}
		}
		return list;
	}

	public Alert Find(string ip)
	{
		if (string.IsNullOrEmpty(ip) || !_alerts.TryGetValue(NetMonitorLogic.Unmap(ip), out var value))
		{
			return null;
		}
		return value;
	}

	public bool IsFlagged(string ip)
	{
		return Find(ip) != null;
	}
}
