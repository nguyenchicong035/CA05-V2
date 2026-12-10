using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SysInfoWpf.Services.Licensing;
using SysInfoWpf.Services.SoftwareCenter.Trust;

namespace SysInfoWpf.Services.SoftwareCenter.Health;

public static class AvailabilityList
{
	public const string Typ = "software_availability";

	public const int Schema = 1;

	public const int MaxBytes = 262144;

	public const int MaxReason = 64;

	public const int MaxNote = 300;

	public const int MaxId = 128;

	public const long MaxTtlSec = 86400L;

	public const long MaxClockSkewSec = 600L;

	private static readonly HashSet<string> TopFields = new HashSet<string>(StringComparer.Ordinal) { "typ", "alg", "kid", "schema", "catalog_revision", "catalog_sha256", "sequence", "generated_at", "expires_at", "hidden" };

	private static readonly HashSet<string> EntryFields = new HashSet<string>(StringComparer.Ordinal) { "winget_id", "slug", "version", "sha256", "reason", "since", "note" };

	private static readonly Regex HexRe = new Regex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

	public static string Sign(string payloadJson, string privatePem)
	{
		using ECDsa eCDsa = ECDsa.Create();
		eCDsa.ImportFromPem(privatePem);
		if (eCDsa.KeySize != 256)
		{
			throw new ArgumentException("availability key must be ECDSA P-256");
		}
		string text = ShopLicenseKeys.KidFromPem(eCDsa.ExportSubjectPublicKeyInfoPem());
		JsonObject jsonObject = JsonNode.Parse(payloadJson).AsObject();
		jsonObject["alg"] = "ES256";
		jsonObject["kid"] = text;
		byte[] bytes = Encoding.UTF8.GetBytes(jsonObject.ToJsonString());
		byte[] inArray = eCDsa.SignData(bytes, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
		return new JsonObject
		{
			["ok"] = true,
			["alg"] = "ES256",
			["kid"] = text,
			["revision"] = jsonObject["catalog_revision"]?.DeepClone(),
			["etag"] = SignedBlob.Sha256Hex(bytes).Substring(0, 16),
			["envelope"] = Convert.ToBase64String(bytes) + "." + Convert.ToBase64String(inArray)
		}.ToJsonString();
	}

	public static AvailabilityResult Verify(string text, IReadOnlyCollection<string> pinnedPems, AvailabilityContext ctx, long nowUnix, long minSequence)
	{
		AvailabilityResult availabilityResult = new AvailabilityResult();
		if (pinnedPems == null || pinnedPems.Count == 0)
		{
			return Fail(availabilityResult, AvailabilityError.Off, "no availability key pinned");
		}
		if (ctx == null)
		{
			return Fail(availabilityResult, AvailabilityError.CatalogMismatch, "no catalog");
		}
		if (ctx.Disabled)
		{
			return Fail(availabilityResult, AvailabilityError.AdminDisabled, "availability_disabled in signed catalog");
		}
		if (string.IsNullOrWhiteSpace(text) || text.Length > 524288)
		{
			return Fail(availabilityResult, AvailabilityError.BadEnvelope, "size");
		}
		string text2 = text.Trim();
		string hintKid = "";
		if (text2.StartsWith("{", StringComparison.Ordinal))
		{
			try
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(text2);
				if (jsonDocument.RootElement.ValueKind != JsonValueKind.Object)
				{
					return Fail(availabilityResult, AvailabilityError.BadEnvelope, "wrapper");
				}
				text2 = Str(jsonDocument.RootElement, "envelope");
				hintKid = Str(jsonDocument.RootElement, "kid");
			}
			catch (JsonException)
			{
				return Fail(availabilityResult, AvailabilityError.BadEnvelope, "wrapper json");
			}
		}
		if (text2.Length == 0)
		{
			return Fail(availabilityResult, AvailabilityError.BadEnvelope, "no envelope");
		}
		LicenseKeyRing licenseKeyRing = CatalogRootChain.RingOf(pinnedPems);
		byte[] payload;
		string kid;
		switch (SignedBlob.Verify(text2, licenseKeyRing, 262144, out payload, out kid))
		{
		case SignedBlob.Error.BadEnvelope:
			return Fail(availabilityResult, AvailabilityError.BadEnvelope, "envelope format / size");
		default:
			if (hintKid.Length <= 0 || licenseKeyRing.All.Any((KeyValuePair<string, string> kv) => kv.Key == hintKid))
			{
				return Fail(availabilityResult, AvailabilityError.BadSignature, "signature");
			}
			return Fail(availabilityResult, AvailabilityError.UnknownKid, "kid " + hintKid);
		case SignedBlob.Error.None:
		{
			availabilityResult.Kid = kid;
			if (ctx.RevokedKids != null && ctx.RevokedKids.Contains(kid, StringComparer.OrdinalIgnoreCase))
			{
				return Fail(availabilityResult, AvailabilityError.RevokedKid, "kid " + kid + " revoked by catalog");
			}
			AvailabilityDoc availabilityDoc = new AvailabilityDoc();
			try
			{
				using JsonDocument jsonDocument2 = JsonDocument.Parse(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(payload), new JsonDocumentOptions
				{
					MaxDepth = 8
				});
				JsonElement rootElement = jsonDocument2.RootElement;
				if (rootElement.ValueKind != JsonValueKind.Object)
				{
					return Fail(availabilityResult, AvailabilityError.BadPayload, "not object");
				}
				foreach (JsonProperty item in rootElement.EnumerateObject())
				{
					if (!TopFields.Contains(item.Name))
					{
						return Fail(availabilityResult, AvailabilityError.ForbiddenField, "field '" + item.Name + "'");
					}
				}
				if (Str(rootElement, "typ") != "software_availability" || Str(rootElement, "alg") != "ES256" || Str(rootElement, "kid") != kid || Num(rootElement, "schema") != 1)
				{
					return Fail(availabilityResult, AvailabilityError.BadPayload, "typ / alg / kid / schema");
				}
				availabilityDoc.CatalogRevision = Num(rootElement, "catalog_revision");
				availabilityDoc.CatalogSha256 = Str(rootElement, "catalog_sha256").ToLowerInvariant();
				availabilityDoc.Sequence = Num(rootElement, "sequence");
				availabilityDoc.GeneratedAt = Num(rootElement, "generated_at");
				availabilityDoc.ExpiresAt = Num(rootElement, "expires_at");
				if (availabilityDoc.CatalogRevision <= 0 || availabilityDoc.Sequence <= 0 || availabilityDoc.GeneratedAt <= 0 || availabilityDoc.ExpiresAt <= availabilityDoc.GeneratedAt || (availabilityDoc.CatalogSha256.Length > 0 && !HexRe.IsMatch(availabilityDoc.CatalogSha256)))
				{
					return Fail(availabilityResult, AvailabilityError.BadPayload, "fields");
				}
				if (!rootElement.TryGetProperty("hidden", out var value) || value.ValueKind != JsonValueKind.Array)
				{
					return Fail(availabilityResult, AvailabilityError.BadPayload, "hidden");
				}
				foreach (JsonElement item2 in value.EnumerateArray())
				{
					if (item2.ValueKind != JsonValueKind.Object)
					{
						return Fail(availabilityResult, AvailabilityError.BadPayload, "entry");
					}
					foreach (JsonProperty item3 in item2.EnumerateObject())
					{
						if (!EntryFields.Contains(item3.Name))
						{
							return Fail(availabilityResult, AvailabilityError.ForbiddenField, "entry field '" + item3.Name + "'");
						}
						if (item3.Value.ValueKind == JsonValueKind.String && (item3.Value.GetString() ?? "").Contains("://", StringComparison.Ordinal))
						{
							return Fail(availabilityResult, AvailabilityError.ForbiddenField, "url in '" + item3.Name + "'");
						}
					}
					AvailabilityEntry availabilityEntry = new AvailabilityEntry
					{
						WingetId = Str(item2, "winget_id"),
						Slug = Str(item2, "slug"),
						Version = Str(item2, "version"),
						Sha256 = Str(item2, "sha256").ToLowerInvariant(),
						Reason = Str(item2, "reason"),
						Since = Num(item2, "since"),
						Note = Str(item2, "note")
					};
					if ((availabilityEntry.WingetId.Length == 0 && availabilityEntry.Slug.Length == 0) || availabilityEntry.WingetId.Length > 128 || availabilityEntry.Slug.Length > 128 || availabilityEntry.Version.Length == 0 || availabilityEntry.Version.Length > 128 || (availabilityEntry.Sha256.Length > 0 && !HexRe.IsMatch(availabilityEntry.Sha256)) || availabilityEntry.Reason.Length > 64 || availabilityEntry.Note.Length > 300)
					{
						return Fail(availabilityResult, AvailabilityError.BadPayload, "entry key / length");
					}
					availabilityDoc.Hidden.Add(availabilityEntry);
				}
			}
			catch (Exception ex2) when (ex2 is JsonException || ex2 is DecoderFallbackException || ex2 is InvalidOperationException)
			{
				return Fail(availabilityResult, AvailabilityError.BadPayload, "payload json");
			}
			if (availabilityDoc.ExpiresAt - availabilityDoc.GeneratedAt > 86400)
			{
				return Fail(availabilityResult, AvailabilityError.TtlTooLong, "ttl > 24h");
			}
			if (availabilityDoc.GeneratedAt > nowUnix + 600)
			{
				return Fail(availabilityResult, AvailabilityError.NotYetValid, "generated_at in the future");
			}
			if (nowUnix >= availabilityDoc.ExpiresAt)
			{
				return Fail(availabilityResult, AvailabilityError.Expired, "expired");
			}
			if (availabilityDoc.Sequence < minSequence)
			{
				return Fail(availabilityResult, AvailabilityError.Replay, $"sequence {availabilityDoc.Sequence} < {minSequence}");
			}
			if (availabilityDoc.CatalogRevision != ctx.CatalogRevision || (availabilityDoc.CatalogSha256.Length > 0 && !string.Equals(availabilityDoc.CatalogSha256, ctx.CatalogSha256 ?? "", StringComparison.OrdinalIgnoreCase)))
			{
				return Fail(availabilityResult, AvailabilityError.CatalogMismatch, $"catalog revision {availabilityDoc.CatalogRevision} vs {ctx.CatalogRevision} / sha256");
			}
			if ((double)availabilityDoc.Hidden.Count > (double)ctx.PackageCount * 0.25)
			{
				return Fail(availabilityResult, AvailabilityError.TooMany, $"{availabilityDoc.Hidden.Count} hidden > {0.25:P0} of {ctx.PackageCount}");
			}
			availabilityResult.Doc = availabilityDoc;
			return availabilityResult;
		}
		}
	}

	public static (AvailabilityResult Accepted, bool FromFetched, AvailabilityResult FetchedError) Pick(string fetched, string cached, IReadOnlyCollection<string> pinnedPems, AvailabilityContext ctx, long nowUnix, long minSequence)
	{
		AvailabilityResult item = null;
		if (!string.IsNullOrWhiteSpace(fetched))
		{
			AvailabilityResult availabilityResult = Verify(fetched, pinnedPems, ctx, nowUnix, minSequence);
			if (availabilityResult.Ok)
			{
				return (Accepted: availabilityResult, FromFetched: true, FetchedError: null);
			}
			item = availabilityResult;
		}
		if (!string.IsNullOrWhiteSpace(cached) && cached != fetched)
		{
			AvailabilityResult availabilityResult2 = Verify(cached, pinnedPems, ctx, nowUnix, minSequence);
			if (availabilityResult2.Ok)
			{
				return (Accepted: availabilityResult2, FromFetched: false, FetchedError: item);
			}
		}
		return (Accepted: null, FromFetched: false, FetchedError: item);
	}

	public static bool Matches(AvailabilityEntry e, string wingetId, string slug, string version, string sha256)
	{
		if (((e.WingetId.Length > 0 && string.Equals(e.WingetId, wingetId ?? "", StringComparison.OrdinalIgnoreCase)) || (e.Slug.Length > 0 && string.Equals(e.Slug, slug ?? "", StringComparison.OrdinalIgnoreCase))) && string.Equals(e.Version, version ?? "", StringComparison.OrdinalIgnoreCase))
		{
			if (e.Sha256.Length != 0)
			{
				return string.Equals(e.Sha256, sha256 ?? "", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}

	public static AvailabilityEntry Find(AvailabilityDoc doc, (string WingetId, string Slug, string Version, string Sha256) k)
	{
		return doc?.Hidden.FirstOrDefault((AvailabilityEntry e) => Matches(e, k.WingetId, k.Slug, k.Version, k.Sha256));
	}

	public static List<T> Hidden<T>(IEnumerable<T> apps, AvailabilityDoc doc, Func<T, (string WingetId, string Slug, string Version, string Sha256)> key)
	{
		if (doc != null && doc.Hidden.Count != 0 && apps != null)
		{
			return apps.Where((T a) => Find(doc, key(a)) != null).ToList();
		}
		return new List<T>();
	}

	private static AvailabilityResult Fail(AvailabilityResult r, AvailabilityError e, string d)
	{
		r.Error = e;
		r.Detail = d;
		r.Doc = null;
		return r;
	}

	private static string Str(JsonElement e, string n)
	{
		if (!e.TryGetProperty(n, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return (value.GetString() ?? "").Trim();
	}

	private static long Num(JsonElement e, string n)
	{
		if (!e.TryGetProperty(n, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var value2))
		{
			return 0L;
		}
		return value2;
	}
}
