using System;
using System.Collections.Generic;
using System.Linq;

namespace SysInfoWpf.Services.Phien5;

internal static class HubCatalogSyncLogic
{
	public static readonly TimeSpan PeriodicEvery = TimeSpan.FromMinutes(5L);

	public static HubSyncDecision Decide(HubSyncTrigger trigger, DateTime nowUtc, DateTime lastAskUtc, TimeSpan recheckEvery, bool busy, bool loading, bool inFlight)
	{
		if (loading | inFlight)
		{
			return HubSyncDecision.None;
		}
		if (trigger != HubSyncTrigger.Force && trigger != HubSyncTrigger.Resume && !(lastAskUtc == default(DateTime)) && !(nowUtc < lastAskUtc) && !(nowUtc - lastAskUtc >= recheckEvery))
		{
			return HubSyncDecision.None;
		}
		if (!busy)
		{
			return HubSyncDecision.Check;
		}
		return HubSyncDecision.Defer;
	}

	public static HubCatalogDiff Diff(long shownRev, IEnumerable<string> shownApps, IEnumerable<string> shownExts, long newRev, IEnumerable<string> newApps, IEnumerable<string> newExts, bool otherChange = false)
	{
		HubCatalogDiff hubCatalogDiff = new HubCatalogDiff
		{
			Changed = ((shownRev != newRev) | otherChange)
		};
		if (!hubCatalogDiff.Changed)
		{
			return hubCatalogDiff;
		}
		(int Added, int Removed) tuple = Count(shownApps, newApps);
		int item = tuple.Added;
		int item2 = tuple.Removed;
		(int Added, int Removed) tuple2 = Count(shownExts, newExts);
		int item3 = tuple2.Added;
		int item4 = tuple2.Removed;
		hubCatalogDiff.AddedApps = item;
		hubCatalogDiff.RemovedApps = item2;
		hubCatalogDiff.AddedExts = item3;
		hubCatalogDiff.RemovedExts = item4;
		return hubCatalogDiff;
	}

	private static HashSet<string> Set(IEnumerable<string> ids)
	{
		return new HashSet<string>(from s in ids ?? Enumerable.Empty<string>()
			where !string.IsNullOrWhiteSpace(s)
			select s.Trim(), StringComparer.OrdinalIgnoreCase);
	}

	private static (int Added, int Removed) Count(IEnumerable<string> oldIds, IEnumerable<string> newIds)
	{
		HashSet<string> o = Set(oldIds);
		HashSet<string> n = Set(newIds);
		return (Added: Enumerable.Count(n, (string x) => !o.Contains(x)), Removed: Enumerable.Count(o, (string x) => !n.Contains(x)));
	}

	public static List<string> Dropped(IEnumerable<string> selectedIds, IEnumerable<string> newIds)
	{
		HashSet<string> n = Set(newIds);
		return (selectedIds ?? Enumerable.Empty<string>()).Where((string s) => !string.IsNullOrWhiteSpace(s) && !n.Contains(s.Trim())).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static string NoticeText(HubCatalogDiff d, bool en)
	{
		if (d == null || !d.Changed)
		{
			return "";
		}
		List<string> list = new List<string>();
		if (d.AddedApps > 0)
		{
			list.Add(L($"+{d.AddedApps} phần mềm", $"+{d.AddedApps} apps"));
		}
		if (d.AddedExts > 0)
		{
			list.Add(L($"+{d.AddedExts} tiện ích", $"+{d.AddedExts} extensions"));
		}
		int num = d.RemovedApps + d.RemovedExts;
		if (num > 0)
		{
			list.Add(L($"bỏ {num} mục", $"{num} removed"));
		}
		if (list.Count != 0)
		{
			return L("Danh mục vừa cập nhật: ", "The catalog was just updated: ") + string.Join(", ", list);
		}
		return L("Danh mục vừa cập nhật", "The catalog was just updated");
		string L(string vi, string e)
		{
			if (!en)
			{
				return vi;
			}
			return e;
		}
	}

	public static string DroppedText(int apps, int exts, bool en)
	{
		int num = Math.Max(0, apps) + Math.Max(0, exts);
		if (num != 0)
		{
			return L($"Đã bỏ chọn {num} mục không còn trong danh mục", $"Deselected {num} items no longer in the catalog");
		}
		return "";
		string L(string vi, string e)
		{
			if (!en)
			{
				return vi;
			}
			return e;
		}
	}

	public static string RefreshTip(DateTime lastAskUtc, bool en)
	{
		if (lastAskUtc == default(DateTime))
		{
			return L("Làm mới danh mục (chưa kiểm lần nào)", "Refresh catalog (not checked yet)");
		}
		string text = lastAskUtc.ToLocalTime().ToString("HH:mm");
		return L("Làm mới danh mục · kiểm gần nhất lúc " + text, "Refresh catalog · last checked at " + text);
		string L(string vi, string e)
		{
			if (!en)
			{
				return vi;
			}
			return e;
		}
	}
}
