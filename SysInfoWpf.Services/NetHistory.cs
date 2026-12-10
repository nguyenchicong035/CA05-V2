using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services;

public static class NetHistory
{
	public const int KeepDays = 30;

	public static List<NetHistoryEntry> ToSave(IEnumerable<NetRecord> records, DateTime now, int keepDays = 30, int maxRows = 5000)
	{
		return (from r in (from r in records ?? Enumerable.Empty<NetRecord>()
				where r.Last >= now.AddDays(-keepDays) && !string.IsNullOrEmpty(r.Ip)
				orderby r.Last descending
				select r).Take(maxRows)
			select new NetHistoryEntry
			{
				Program = r.Program,
				ExePath = r.ExePath,
				Ip = r.Ip,
				Port = r.Port,
				Count = r.Count,
				Domain = r.Domain,
				First = r.First,
				Last = r.Last,
				Desc = (IsTransient(r.Desc) ? "" : r.Desc),
				Inbound = r.Inbound
			}).ToList();
	}

	public static List<NetHistoryEntry> Prune(IEnumerable<NetHistoryEntry> saved, DateTime now, int keepDays = 30)
	{
		return (saved ?? Enumerable.Empty<NetHistoryEntry>()).Where((NetHistoryEntry h) => h != null && h.Last >= now.AddDays(-keepDays)).ToList();
	}

	private static bool IsTransient(string d)
	{
		if (!string.IsNullOrEmpty(d))
		{
			return d.EndsWith("...", StringComparison.Ordinal);
		}
		return true;
	}
}
