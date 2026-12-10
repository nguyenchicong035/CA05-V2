using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

public static class LinkHealthLogic
{
	public const int BrokenFailsToHide = 3;

	public static readonly TimeSpan BrokenMinGap = TimeSpan.FromHours(6);

	public const int OksToRestore = 2;

	public static readonly TimeSpan RehashEvery = TimeSpan.FromDays(7);

	public static string KeyOf(string wingetId, string slug, string version)
	{
		return (((wingetId ?? "").Length > 0) ? ("w:" + wingetId) : ("s:" + slug)).ToLowerInvariant() + "|" + version;
	}

	public static bool NeedsFullHash(VariantState s, string fingerprint, DateTime nowUtc)
	{
		if (s.HashedUtc.HasValue && !s.Hidden && s.Fingerprint.Length != 0 && fingerprint.Length != 0 && string.Equals(s.Fingerprint, fingerprint, StringComparison.Ordinal))
		{
			return nowUtc - s.HashedUtc.Value >= RehashEvery;
		}
		return true;
	}

	public static bool Step(VariantState s, ProbeOutcome o, DateTime nowUtc, string reason = "", string note = "")
	{
		bool hidden = s.Hidden;
		if (o == ProbeOutcome.Ok)
		{
			s.ConsecutiveFails = 0;
			s.FirstFailUtc = null;
			s.LastFailUtc = null;
			s.LastOkUtc = nowUtc;
			s.ConsecutiveOks++;
			if (s.Hidden && s.ConsecutiveOks >= 2)
			{
				s.Hidden = false;
				s.LastReason = "";
				s.LastNote = "";
			}
			return hidden != s.Hidden;
		}
		s.ConsecutiveOks = 0;
		if (o == ProbeOutcome.Transient)
		{
			return false;
		}
		if (!s.LastFailUtc.HasValue || nowUtc - s.LastFailUtc.Value >= BrokenMinGap)
		{
			s.ConsecutiveFails++;
			s.LastFailUtc = nowUtc;
		}
		DateTime? firstFailUtc = s.FirstFailUtc;
		DateTime valueOrDefault = firstFailUtc.GetValueOrDefault();
		if (!firstFailUtc.HasValue)
		{
			valueOrDefault = nowUtc;
			DateTime? firstFailUtc2 = valueOrDefault;
			s.FirstFailUtc = firstFailUtc2;
		}
		s.LastReason = ((reason.Length > 0) ? reason : o.ToString());
		s.LastNote = note ?? "";
		if (s.ConsecutiveFails >= 3)
		{
			s.Hidden = true;
		}
		return hidden != s.Hidden;
	}

	public static AvailabilityDoc BuildAvailability(IEnumerable<VariantState> states, long catalogRevision, string catalogSha256, long sequence, long nowUnix, long ttlSec = 86400L)
	{
		return new AvailabilityDoc
		{
			CatalogRevision = catalogRevision,
			CatalogSha256 = (catalogSha256 ?? ""),
			Sequence = sequence,
			GeneratedAt = nowUnix,
			ExpiresAt = nowUnix + Math.Min(ttlSec, 86400L),
			Hidden = (from s in states.Where((VariantState s) => s.Hidden && s.Version.Length > 0).OrderBy((VariantState s) => s.Key, StringComparer.Ordinal)
				select new AvailabilityEntry
				{
					WingetId = s.WingetId,
					Slug = s.Slug,
					Version = s.Version,
					Sha256 = (s.Sha256 ?? ""),
					Reason = Short(s.LastReason, 64),
					Since = new DateTimeOffset(DateTime.SpecifyKind(s.FirstFailUtc ?? DateTime.UnixEpoch, DateTimeKind.Utc)).ToUnixTimeSeconds(),
					Note = Short(Regex.Replace(s.LastNote ?? "", "\\S*://\\S*", "[url]"), 300)
				}).ToList()
		};
	}

	private static string Short(string s, int max)
	{
		if ((s ?? "").Length > max)
		{
			return s.Substring(0, max);
		}
		return s ?? "";
	}

	public static HealthList Build(IEnumerable<VariantState> states, long catalogRevision, DateTime nowUtc)
	{
		return new HealthList
		{
			GeneratedUtc = nowUtc,
			CatalogRevision = catalogRevision,
			Hidden = (from s in states.Where((VariantState s) => s.Hidden).OrderBy((VariantState s) => s.Key, StringComparer.Ordinal)
				select new HealthEntry
				{
					WingetId = s.WingetId,
					Slug = s.Slug,
					Version = s.Version,
					Reason = s.LastReason,
					SinceUtc = s.FirstFailUtc.GetValueOrDefault(nowUtc),
					Fails = s.ConsecutiveFails,
					Note = s.LastNote
				}).ToList()
		};
	}
}
