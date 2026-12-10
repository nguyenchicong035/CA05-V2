using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services;

public sealed class NetRecordBook
{
	public sealed class MergeResult
	{
		public List<NetRecord> Added = new List<NetRecord>();

		public List<NetRecord> NewPrograms = new List<NetRecord>();

		public List<NetRecord> Removed = new List<NetRecord>();

		public bool KnownChanged;
	}

	public const int MaxRows = 5000;

	private readonly Dictionary<string, NetRecord> _map = new Dictionary<string, NetRecord>(StringComparer.Ordinal);

	public readonly List<NetRecord> Records = new List<NetRecord>();

	public readonly HashSet<string> Known;

	public int OpenCount => Enumerable.Count(Records, (NetRecord r) => r.Open);

	public static string MakeKey(string program, string ip, int port)
	{
		return (program ?? "").ToLowerInvariant() + "|" + ip + "|" + port;
	}

	public NetRecordBook(IEnumerable<string> knownPrograms)
	{
		Known = new HashSet<string>(knownPrograms ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
	}

	public MergeResult Merge(IEnumerable<NetSnapItem> snap, DateTime now, bool learning, int maxRows = 5000)
	{
		MergeResult mergeResult = new MergeResult();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (NetSnapItem item in snap ?? Enumerable.Empty<NetSnapItem>())
		{
			string key = item.Key;
			if (!hashSet.Add(key))
			{
				continue;
			}
			if (!_map.TryGetValue(key, out var value))
			{
				value = new NetRecord
				{
					Key = key,
					Program = item.Program,
					ExePath = (item.ExePath ?? ""),
					Ip = item.Ip,
					Port = item.Port,
					Count = item.Count,
					Domain = (item.Domain ?? ""),
					First = now,
					Last = now,
					Open = true,
					Inbound = item.Inbound
				};
				_map[key] = value;
				Records.Add(value);
				mergeResult.Added.Add(value);
				if (!string.IsNullOrWhiteSpace(item.Program) && !item.Program.StartsWith("(", StringComparison.Ordinal) && Known.Add(item.Program))
				{
					mergeResult.KnownChanged = true;
					if (!learning)
					{
						value.NewProgram = true;
						mergeResult.NewPrograms.Add(value);
					}
				}
			}
			else
			{
				if (!value.Open)
				{
					value.Open = true;
					value.Dirty = true;
				}
				if (value.Count != item.Count)
				{
					value.Count = item.Count;
					value.Dirty = true;
				}
				value.Last = now;
				if (string.IsNullOrEmpty(value.Domain) && !string.IsNullOrEmpty(item.Domain))
				{
					value.Domain = item.Domain;
					value.Dirty = true;
				}
				if (string.IsNullOrEmpty(value.ExePath) && !string.IsNullOrEmpty(item.ExePath))
				{
					value.ExePath = item.ExePath;
				}
				if (item.Inbound && !value.Inbound)
				{
					value.Inbound = true;
					value.Dirty = true;
				}
			}
		}
		foreach (NetRecord record in Records)
		{
			if (record.Open && !hashSet.Contains(record.Key))
			{
				record.Open = false;
				record.Dirty = true;
			}
		}
		int num = Records.Count - maxRows;
		if (num > 0)
		{
			foreach (NetRecord item2 in Records.Where((NetRecord x) => !x.Open).Take(num).ToList())
			{
				Records.Remove(item2);
				_map.Remove(item2.Key);
				mergeResult.Removed.Add(item2);
			}
		}
		return mergeResult;
	}

	public void Trust(string program)
	{
		Known.Add(program ?? "");
		foreach (NetRecord record in Records)
		{
			if (string.Equals(record.Program, program, StringComparison.OrdinalIgnoreCase) && record.NewProgram)
			{
				record.NewProgram = false;
				record.Dirty = true;
			}
		}
	}

	public List<NetRecord> Restore(IEnumerable<NetHistoryEntry> past)
	{
		List<NetRecord> list = new List<NetRecord>();
		foreach (NetHistoryEntry item in (past ?? Enumerable.Empty<NetHistoryEntry>()).OrderBy((NetHistoryEntry x) => x.First))
		{
			NetRecord netRecord = new NetRecord
			{
				Program = (item.Program ?? ""),
				ExePath = (item.ExePath ?? ""),
				Ip = (item.Ip ?? ""),
				Port = item.Port,
				Count = item.Count,
				Domain = (item.Domain ?? ""),
				First = item.First,
				Last = item.Last,
				Desc = (item.Desc ?? ""),
				Open = false,
				Inbound = item.Inbound
			};
			netRecord.Key = MakeKey(netRecord.Program, netRecord.Ip, netRecord.Port);
			if (netRecord.Ip.Length != 0 && !_map.ContainsKey(netRecord.Key))
			{
				_map[netRecord.Key] = netRecord;
				Records.Add(netRecord);
				list.Add(netRecord);
			}
		}
		return list;
	}
}
