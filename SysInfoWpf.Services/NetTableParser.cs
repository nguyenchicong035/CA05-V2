using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Net;

namespace SysInfoWpf.Services;

public static class NetTableParser
{
	public struct RawRow
	{
		public int State;

		public string LocalIp;

		public string RemoteIp;

		public int LocalPort;

		public int RemotePort;

		public int Pid;

		public bool V6;
	}

	public const int TcpRowV4 = 24;

	public const int TcpRowV6 = 56;

	public const int TcpListen = 2;

	public const int TcpSynRcvd = 4;

	public const int TcpEstablished = 5;

	private static int Port(ReadOnlySpan<byte> b, int o)
	{
		return (b[o] << 8) | b[o + 1];
	}

	private static int I32(ReadOnlySpan<byte> b, int o)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(b.Slice(o, 4));
	}

	private static uint U32(ReadOnlySpan<byte> b, int o)
	{
		return BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(o, 4));
	}

	private static string V4(ReadOnlySpan<byte> b, int o)
	{
		return new IPAddress(b.Slice(o, 4)).ToString();
	}

	private static string V6(ReadOnlySpan<byte> b, int o, uint scope)
	{
		return new IPAddress(b.Slice(o, 16).ToArray(), scope).ToString();
	}

	private static int Rows(ReadOnlySpan<byte> b, int rowSize)
	{
		if (b.Length < 4)
		{
			return 0;
		}
		long val = U32(b, 0);
		return (int)Math.Max(0L, Math.Min(val, (b.Length - 4) / rowSize));
	}

	public static List<RawRow> ParseTcp(byte[] buf, bool v6)
	{
		List<RawRow> list = new List<RawRow>();
		ReadOnlySpan<byte> b = new ReadOnlySpan<byte>(buf ?? Array.Empty<byte>());
		int num = (v6 ? 56 : 24);
		int num2 = Rows(b, num);
		int num3 = 0;
		int num4 = 4;
		while (num3 < num2)
		{
			if (!v6)
			{
				list.Add(new RawRow
				{
					State = I32(b, num4),
					LocalIp = V4(b, num4 + 4),
					LocalPort = Port(b, num4 + 8),
					RemoteIp = V4(b, num4 + 12),
					RemotePort = Port(b, num4 + 16),
					Pid = I32(b, num4 + 20)
				});
			}
			else
			{
				list.Add(new RawRow
				{
					V6 = true,
					LocalIp = V6(b, num4, U32(b, num4 + 16)),
					LocalPort = Port(b, num4 + 20),
					RemoteIp = V6(b, num4 + 24, U32(b, num4 + 40)),
					RemotePort = Port(b, num4 + 44),
					State = I32(b, num4 + 48),
					Pid = I32(b, num4 + 52)
				});
			}
			num3++;
			num4 += num;
		}
		return list;
	}

	public static List<NetConnection> BuildTcp(IEnumerable<RawRow> rows, int self, Func<int, (string name, string path, string prog)> resolve)
	{
		List<NetConnection> list = new List<NetConnection>();
		HashSet<int> hashSet = new HashSet<int>();
		foreach (RawRow item in rows ?? Enumerable.Empty<RawRow>())
		{
			if (item.State == 2)
			{
				hashSet.Add(item.LocalPort);
			}
			else if (item.Pid != self && item.Pid != 0 && !NetMonitorLogic.IsNoiseIp(item.RemoteIp))
			{
				var (processName, exePath, program) = Resolve(resolve, item.Pid);
				list.Add(new NetConnection
				{
					Pid = item.Pid,
					ProcessName = processName,
					ExePath = exePath,
					Program = program,
					RemoteIp = item.RemoteIp,
					RemotePort = item.RemotePort,
					LocalIp = item.LocalIp,
					LocalPort = item.LocalPort,
					V6 = item.V6,
					State = NetMonitorLogic.TcpStateName(item.State)
				});
			}
		}
		foreach (NetConnection item2 in list)
		{
			item2.Inbound = hashSet.Contains(item2.LocalPort);
		}
		return list;
	}

	public static List<(string ip, int remotePort, int localPort, bool halfOpen)> InboundProbes(IEnumerable<RawRow> rows)
	{
		List<RawRow> source = (rows ?? Enumerable.Empty<RawRow>()).ToList();
		HashSet<int> listen = new HashSet<int>(from r in source
			where r.State == 2
			select r.LocalPort);
		return (from r in source
			where r.State != 2 && listen.Contains(r.LocalPort)
			select (RemoteIp: r.RemoteIp, RemotePort: r.RemotePort, LocalPort: r.LocalPort, r.State == 4)).ToList();
	}

	private static (string, string, string) Resolve(Func<int, (string, string, string)> resolve, int pid)
	{
		(string, string, string) tuple = default;
		try
		{
			if (resolve != null)
			{
				tuple = resolve(pid);
			}
		}
		catch
		{
			tuple = default;
		}
		string text = (LanguageManager.IsEnglish ? "(unknown)" : "(không rõ)");
		string item;
		if (!string.IsNullOrEmpty(tuple.Item1))
		{
			(item, _, _) = tuple;
		}
		else
		{
			item = "(pid " + pid + ")";
		}
		return (item, tuple.Item2 ?? "", string.IsNullOrEmpty(tuple.Item3) ? text : tuple.Item3);
	}

	public static List<NetConnection> Visible(IEnumerable<NetConnection> tcp, IEnumerable<(string ip, int remotePort, int localPort, bool halfOpen)> probes, NetScanDetector scan, DateTime now)
	{
		List<NetConnection> source = (tcp ?? Enumerable.Empty<NetConnection>()).Where((NetConnection c) => c != null).ToList();
		string syn = NetMonitorLogic.TcpStateName(4);
		scan?.Observe(probes ?? (from c in source
			where c.Inbound
			select (RemoteIp: c.RemoteIp, RemotePort: c.RemotePort, LocalPort: c.LocalPort, c.State == syn)), now);
		return source.Where((NetConnection c) => c.State == "Established" || (c.Inbound && scan != null && scan.IsFlagged(c.RemoteIp))).ToList();
	}

	public static List<NetSnapItem> Items(IEnumerable<NetConnection> conns, IDictionary<string, string> dns)
	{
		return (from c in conns ?? Enumerable.Empty<NetConnection>()
			group c by NetRecordBook.MakeKey(c.Program, c.RemoteIp, RowPort(c))).Select((IGrouping<string, NetConnection> g) =>
		{
			NetConnection netConnection = g.First();
			string value;
			return new NetSnapItem
			{
				Program = netConnection.Program,
				ExePath = netConnection.ExePath,
				Ip = netConnection.RemoteIp,
				Count = g.Count(),
				Inbound = netConnection.Inbound,
				Port = RowPort(netConnection),
				Domain = ((dns != null && dns.TryGetValue(netConnection.RemoteIp ?? "", out value)) ? value : "")
			};
		}).ToList();
		static int RowPort(NetConnection c)
		{
			if (!c.Inbound)
			{
				return c.RemotePort;
			}
			return c.LocalPort;
		}
	}
}
