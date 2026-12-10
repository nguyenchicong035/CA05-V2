using System.Text;
using System.Text.Json;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services.SoftwareCenter;

public static class SoftwareCatalogTrust
{
	public const int MaxPayloadBytes = 4194304;

	public const long MaxClockSkewSec = 600L;

	public const long MaxValiditySec = 2678400L;

	public static CatalogTrustResult Verify(string envelope, LicenseKeyRing ring, long nowUnix, long minRevision)
	{
		return VerifyCore(envelope, ring, nowUnix, minRevision, allowExpired: false);
	}

	internal static long CachedRevision(string envelope, LicenseKeyRing ring, long nowUnix)
	{
		return VerifyCore(envelope, ring, nowUnix, 0L, allowExpired: true).Catalog?.Revision ?? 0;
	}

	private static CatalogTrustResult VerifyCore(string envelope, LicenseKeyRing ring, long nowUnix, long minRevision, bool allowExpired)
	{
		CatalogTrustResult catalogTrustResult = new CatalogTrustResult();
		byte[] payload;
		string kid;
		switch (SignedBlob.Verify(envelope, ring, 4194304, out payload, out kid))
		{
		case SignedBlob.Error.NoKey:
			return Fail(catalogTrustResult, CatalogTrustError.NoKey, "no pinned catalog key");
		case SignedBlob.Error.BadEnvelope:
			return Fail(catalogTrustResult, CatalogTrustError.BadEnvelope, "envelope format / size");
		case SignedBlob.Error.CryptoFailed:
			return Fail(catalogTrustResult, CatalogTrustError.CryptoFailed, "signature");
		default:
			return Fail(catalogTrustResult, CatalogTrustError.BadSignature, "signature");
		case SignedBlob.Error.None:
		{
			catalogTrustResult.PayloadSha256 = SignedBlob.Sha256Hex(payload);
			string json;
			try
			{
				json = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(payload);
			}
			catch (DecoderFallbackException)
			{
				return Fail(catalogTrustResult, CatalogTrustError.BadPayload, "utf-8");
			}
			try
			{
				using (JsonDocument jsonDocument = JsonDocument.Parse(json))
				{
					JsonElement rootElement = jsonDocument.RootElement;
					if (rootElement.ValueKind != JsonValueKind.Object)
					{
						return Fail(catalogTrustResult, CatalogTrustError.BadPayload, "not object");
					}
					string? obj = ((rootElement.TryGetProperty("alg", out var value) && value.ValueKind == JsonValueKind.String) ? value.GetString() : "");
					string text = ((rootElement.TryGetProperty("kid", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : "");
					if (obj != "ES256")
					{
						return Fail(catalogTrustResult, CatalogTrustError.BadPayload, "alg");
					}
					if (text != kid)
					{
						return Fail(catalogTrustResult, CatalogTrustError.BadPayload, "kid");
					}
					if ((rootElement.TryGetProperty("schema_version", out var value3) || rootElement.TryGetProperty("typ", out value3) || rootElement.TryGetProperty("catalog", out value3)) && (!rootElement.TryGetProperty("typ", out var value4) || value4.ValueKind != JsonValueKind.String || value4.GetString() != "software_catalog" || !rootElement.TryGetProperty("schema_version", out value3) || !rootElement.TryGetProperty("catalog", out var value5) || value5.ValueKind != JsonValueKind.Object || !value5.TryGetProperty("categories", out var value6) || value6.ValueKind != JsonValueKind.Array || !value5.TryGetProperty("packages", out var value7) || value7.ValueKind != JsonValueKind.Array))
					{
						return Fail(catalogTrustResult, CatalogTrustError.BadPayload, "catalog type / structure");
					}
				}
				catalogTrustResult.Catalog = SoftwareCatalogParser.Parse(json, catalogTrustResult.Warnings);
			}
			catch (JsonException)
			{
				return Fail(catalogTrustResult, CatalogTrustError.BadPayload, "json");
			}
			SoftwareCatalog catalog = catalogTrustResult.Catalog;
			if (catalog.Schema < 1 || catalog.Schema > 2)
			{
				return Fail(catalogTrustResult, CatalogTrustError.UnsupportedSchema, "schema " + catalog.Schema);
			}
			if (catalog.Revision <= 0 || catalog.IssuedAt <= 0 || catalog.ExpiresAt <= catalog.IssuedAt)
			{
				return Fail(catalogTrustResult, CatalogTrustError.BadPayload, "revision / time fields");
			}
			if (catalog.IssuedAt > nowUnix + 600)
			{
				return Fail(catalogTrustResult, CatalogTrustError.NotYetValid, "issued_at in the future");
			}
			if (catalog.ExpiresAt - catalog.IssuedAt > 2678400)
			{
				return Fail(catalogTrustResult, CatalogTrustError.ValidityTooLong, "validity too long");
			}
			if (!allowExpired && nowUnix >= catalog.ExpiresAt)
			{
				return Fail(catalogTrustResult, CatalogTrustError.Expired, "expired");
			}
			if (catalog.Revision < minRevision)
			{
				return Fail(catalogTrustResult, CatalogTrustError.Rollback, $"revision {catalog.Revision} < {minRevision}");
			}
			return catalogTrustResult;
		}
		}
	}

	private static CatalogTrustResult Fail(CatalogTrustResult r, CatalogTrustError e, string d)
	{
		r.Error = e;
		r.Detail = d;
		r.Catalog = null;
		return r;
	}
}
