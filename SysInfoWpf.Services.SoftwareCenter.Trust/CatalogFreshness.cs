using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using SysInfoWpf.Services.Licensing;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public static class CatalogFreshness
{
	public const string Typ = "catalog_freshness";

	public const int MaxBytes = 262144;

	public const int MaxBlocked = 500;

	public const long DefaultValiditySec = 864000L;

	public const long MaxValiditySec = 1209600L;

	public const string KillSwitchInvalid = "BLOCKED_BY_FRESHNESS";

	private static readonly Regex SlugRe = new Regex("^[a-z0-9][a-z0-9._-]{0,63}$", RegexOptions.CultureInvariant);

	private static readonly Regex HexRe = new Regex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

	public static FreshnessResult Verify(string envelope, LicenseKeyRing ring, long nowUnix, long minRevision, long minIssuedAt)
	{
		FreshnessResult freshnessResult = new FreshnessResult();
		SignedBlob.Error error = SignedBlob.Verify(envelope, ring, 262144, out var payload, out var kid);
		if (error != SignedBlob.Error.None)
		{
			FreshnessResult r = freshnessResult;
			return Fail(r, error switch
			{
				SignedBlob.Error.NoKey => CatalogTrustError.NoKey, 
				SignedBlob.Error.BadEnvelope => CatalogTrustError.BadEnvelope, 
				SignedBlob.Error.CryptoFailed => CatalogTrustError.CryptoFailed, 
				_ => CatalogTrustError.BadSignature, 
			}, "freshness " + error);
		}
		string why;
		using JsonDocument jsonDocument = SignedBlob.ParsePayload(payload, kid, "catalog_freshness", out why);
		if (jsonDocument == null)
		{
			return Fail(freshnessResult, CatalogTrustError.BadPayload, "freshness " + why);
		}
		JsonElement rootElement = jsonDocument.RootElement;
		FreshnessDoc freshnessDoc = new FreshnessDoc
		{
			CatalogRevision = SignedBlob.Num(rootElement, "catalog_revision"),
			IssuedAt = SignedBlob.Num(rootElement, "issued_at"),
			ExpiresAt = SignedBlob.Num(rootElement, "expires_at"),
			CatalogSha256 = SignedBlob.Str(rootElement, "catalog_sha256").ToLowerInvariant()
		};
		if (freshnessDoc.CatalogRevision <= 0 || freshnessDoc.IssuedAt <= 0 || freshnessDoc.ExpiresAt <= freshnessDoc.IssuedAt || !HexRe.IsMatch(freshnessDoc.CatalogSha256))
		{
			return Fail(freshnessResult, CatalogTrustError.BadPayload, "freshness fields");
		}
		if (freshnessDoc.ExpiresAt - freshnessDoc.IssuedAt > 1209600)
		{
			return Fail(freshnessResult, CatalogTrustError.ValidityTooLong, "freshness validity too long");
		}
		if (freshnessDoc.IssuedAt > nowUnix + 600)
		{
			return Fail(freshnessResult, CatalogTrustError.NotYetValid, "freshness issued_at in the future");
		}
		if (rootElement.TryGetProperty("blocked", out var value))
		{
			if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > 500)
			{
				return Fail(freshnessResult, CatalogTrustError.BadPayload, "blocked");
			}
			foreach (JsonElement item in value.EnumerateArray())
			{
				FreshnessBlock freshnessBlock = new FreshnessBlock
				{
					Package = SignedBlob.Str(item, "package"),
					Version = SignedBlob.Str(item, "version"),
					MinVersion = SignedBlob.Str(item, "min_version"),
					MaxVersion = SignedBlob.Str(item, "max_version"),
					ReasonVi = SignedBlob.Str(item, "reason_vi"),
					ReasonEn = SignedBlob.Str(item, "reason_en")
				};
				if (!SlugRe.IsMatch(freshnessBlock.Package))
				{
					return Fail(freshnessResult, CatalogTrustError.BadPayload, "blocked package");
				}
				freshnessDoc.Blocked.Add(freshnessBlock);
			}
		}
		if (freshnessDoc.CatalogRevision < minRevision)
		{
			return Fail(freshnessResult, CatalogTrustError.Rollback, $"freshness revision {freshnessDoc.CatalogRevision} < {minRevision}");
		}
		if (freshnessDoc.IssuedAt < minIssuedAt)
		{
			return Fail(freshnessResult, CatalogTrustError.Rollback, $"freshness issued_at {freshnessDoc.IssuedAt} < {minIssuedAt}");
		}
		freshnessResult.Doc = freshnessDoc;
		return freshnessResult;
	}

	public static int ApplyBlocked(SoftwareCatalog c, IReadOnlyCollection<FreshnessBlock> blocks)
	{
		int num = 0;
		if (c == null || blocks == null || blocks.Count == 0)
		{
			return 0;
		}
		foreach (SoftwarePackage p in c.Packages)
		{
			foreach (SoftwareVersion v in p.Versions)
			{
				if (blocks.Any((FreshnessBlock b) => b.Matches(p.Slug, v.Version)))
				{
					v.Invalid = "BLOCKED_BY_FRESHNESS";
					num++;
				}
			}
		}
		return num;
	}

	public static void FreezeInstalls(SoftwareCatalog c)
	{
		if (c == null)
		{
			return;
		}
		foreach (SoftwarePackage package in c.Packages)
		{
			package.InstallFrozen = true;
			if (SoftwareCenterPlanner.IsAutoAction(package.Action))
			{
				package.Action = PackageAction.OfficialPageOnly;
			}
		}
	}

	private static FreshnessResult Fail(FreshnessResult r, CatalogTrustError e, string d)
	{
		r.Error = e;
		r.Detail = d;
		r.Doc = null;
		return r;
	}
}
