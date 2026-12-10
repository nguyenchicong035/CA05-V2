using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services;

public sealed class PanelMatch
{
	public IReadOnlyList<PanelSpec> Items { get; set; } = Array.Empty<PanelSpec>();

	public bool Exact { get; set; }

	public int MinNits => (from i in Items
		where i.Nits > 0
		select i.Nits).DefaultIfEmpty(0).Min();

	public int MaxNits => (from i in Items
		where i.Nits > 0
		select i.Nits).DefaultIfEmpty(0).Max();

	public string Models => string.Join(", ", Items.Select((PanelSpec i) => i.Model));

	public int Rejected { get; set; }

	public bool Unique
	{
		get
		{
			if (Items.Count > 0 && Items.Select((PanelSpec i) => i.Nits).Distinct().Count() == 1 && (from i in Items
				select (i.Resolution ?? "").Replace(" ", "").ToLowerInvariant() into v
				where v.Length > 0
				select v).Distinct().Count() <= 1 && (from i in Items
				select (i.PanelType ?? "").Trim().ToUpperInvariant() into v
				where v.Length > 0
				select v).Distinct().Count() <= 1)
			{
				return (from i in Items
					select (i.Gamut ?? "").Trim().ToUpperInvariant() into v
					where v.Length > 0
					select v).Distinct().Count() <= 1;
			}
			return false;
		}
	}

	public string Common(Func<PanelSpec, string> f)
	{
		List<string> list = (from i in Items
			select (f(i) ?? "").Trim() into v
			where v.Length > 0
			select v).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		if (list.Count == 0)
		{
			return "";
		}
		if (list.Count == 1)
		{
			return list[0];
		}
		return string.Join(" / ", from i in Items
			where (f(i) ?? "").Trim().Length > 0
			select (f(i) ?? "").Trim() + " (" + i.Model + ")");
	}
}
