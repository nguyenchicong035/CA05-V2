using System;
using System.Collections.Generic;
using System.Linq;
using SysInfoWpf.Services.SoftwareCenter;
using SysInfoWpf.Services.SoftwareCenter.Install;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services.Phien5;

internal static class HubRound4Logic
{
	public static bool PreferDuplicate(bool newApproved, string newSlug, bool oldApproved, string oldSlug)
	{
		if (newApproved == oldApproved)
		{
			return string.CompareOrdinal(newSlug ?? "", oldSlug ?? "") < 0;
		}
		return newApproved;
	}

	public static bool DefiniteRule(DetectRule rule)
	{
		if (rule != null)
		{
			int year;
			bool v14Family;
			CpuArch arch;
			if ((rule.MsiProductCode ?? "").Trim().Length <= 0)
			{
				return SoftwareDetectLogic.TryParseVcName(rule.DisplayName ?? "", out year, out v14Family, out arch);
			}
			return true;
		}
		return false;
	}

	public static (HubDetectDecision Decision, string Version) Decide(SoftwareDetectResult d, DetectRule rule)
	{
		if (d == null)
		{
			return (Decision: HubDetectDecision.Unknown, Version: "");
		}
		switch (d.State)
		{
		case SoftwareInstallState.Installed:
		case SoftwareInstallState.UpdateAvailable:
		case SoftwareInstallState.NewerThanCatalog:
			return (Decision: HubDetectDecision.Installed, Version: (d.InstalledVersion ?? "").Trim());
		case SoftwareInstallState.NotInstalled:
			if (!DefiniteRule(rule))
			{
				return (Decision: HubDetectDecision.Unknown, Version: "");
			}
			return (Decision: HubDetectDecision.NotInstalled, Version: "");
		default:
			return (Decision: HubDetectDecision.Unknown, Version: "");
		}
	}

	public static string InstalledVersion(HubDetectDecision decision, string detectedVersion, string registryVersion)
	{
		if (decision == HubDetectDecision.NotInstalled)
		{
			return "";
		}
		if (!string.IsNullOrEmpty(detectedVersion))
		{
			return detectedVersion;
		}
		if (!string.IsNullOrEmpty(registryVersion))
		{
			return registryVersion;
		}
		if (decision != HubDetectDecision.Installed)
		{
			return "";
		}
		return "?";
	}

	public static bool NeedsSwap(long shownRev, FreshnessState shownFresh, IEnumerable<FreshnessBlock> shownBlocks, long newRev, FreshnessState newFresh, IEnumerable<FreshnessBlock> newBlocks)
	{
		if (shownRev == newRev && shownFresh == newFresh)
		{
			return BlockSig(shownBlocks) != BlockSig(newBlocks);
		}
		return true;
	}

	private static string BlockSig(IEnumerable<FreshnessBlock> blocks)
	{
		return string.Join("\n", (from b in blocks ?? Enumerable.Empty<FreshnessBlock>()
			where b != null
			select b.Package + "|" + b.Version + "|" + b.MinVersion + "|" + b.MaxVersion).Distinct(StringComparer.Ordinal).OrderBy((string s) => s, StringComparer.Ordinal));
	}

	public static bool CachedUsable(bool trustOk, long expiresAt, long nowUnix)
	{
		if (trustOk)
		{
			return expiresAt > nowUnix;
		}
		return false;
	}

	public static List<T> Reuse<T>(IReadOnlyList<string> newIds, IEnumerable<T> old, Func<T, string> idOf) where T : class
	{
		Dictionary<string, T> dictionary = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
		foreach (T item in old ?? Enumerable.Empty<T>())
		{
			string text = ((item == null) ? null : idOf(item));
			if (!string.IsNullOrEmpty(text) && !dictionary.ContainsKey(text))
			{
				dictionary[text] = item;
			}
		}
		List<T> list = new List<T>(newIds?.Count ?? 0);
		foreach (string item2 in newIds ?? Array.Empty<string>())
		{
			if (!string.IsNullOrEmpty(item2) && dictionary.TryGetValue(item2, out var value))
			{
				list.Add(value);
				dictionary.Remove(item2);
			}
			else
			{
				list.Add(null);
			}
		}
		return list;
	}

	public static HubEmptyKind EmptyKind(string query, string status)
	{
		if ((query ?? "").Trim().Length <= 0)
		{
			if (!(status == "upd"))
			{
				return HubEmptyKind.NoMatch;
			}
			return HubEmptyKind.AllUpToDate;
		}
		return HubEmptyKind.NoResults;
	}

	public static string RunningProbeName(string shownName, string catalogName, IReadOnlyCollection<string> processes)
	{
		if (shownName == null)
		{
			shownName = "";
		}
		if (InstallPreCheck.LooksRunning(shownName, processes))
		{
			return shownName;
		}
		if (!string.IsNullOrWhiteSpace(catalogName) && InstallPreCheck.LooksRunning(catalogName, processes))
		{
			return catalogName;
		}
		return shownName;
	}
}
