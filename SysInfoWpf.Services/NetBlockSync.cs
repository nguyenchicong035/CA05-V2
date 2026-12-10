using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services;

public static class NetBlockSync
{
	public static (List<string> add, List<string> remove) Diff(IEnumerable<string> saved, IEnumerable<string> firewall)
	{
		HashSet<string> s = new HashSet<string>(saved ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		HashSet<string> f = new HashSet<string>(firewall ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		return (add: s.Where((string k) => !f.Contains(k)).OrderBy((string k) => k, StringComparer.OrdinalIgnoreCase).ToList(), remove: f.Where((string k) => !s.Contains(k)).OrderBy((string k) => k, StringComparer.OrdinalIgnoreCase).ToList());
	}
}
