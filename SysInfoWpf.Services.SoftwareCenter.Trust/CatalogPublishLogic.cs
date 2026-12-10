using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SysInfoWpf.Services.Licensing;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public static class CatalogPublishLogic
{
	public sealed class Request
	{
		public string SourceJson = "";

		public string PreviousEnvelope;

		public long FirstRevision;

		public int Schema = 1;

		public long Now;

		public long CatalogValiditySec = 604800L;

		public long FreshnessValiditySec = 864000L;

		public string BlockedJson;
	}

	public sealed class Plan
	{
		public string Error = "";

		public long Revision;

		public List<string> Diff = new List<string>();

		public List<string> Warnings = new List<string>();

		public string Token = "";
	}

	public sealed class Output
	{
		public long Revision;

		public string CatalogEnvelope = "";

		public string FreshnessEnvelope = "";

		public string CatalogSha256 = "";
	}

	public const long DefaultCatalogValiditySec = 604800L;

	public static readonly string[] AdminFields = new string[2] { "availability_disabled", "availability_revoked_kids" };

	private static readonly string[] Watched = new string[8] { "sha256", "size", "size_bytes", "signer_subject", "signer_thumbprint", "url", "installer_type", "installer_kind" };

	public static Plan MakePlan(Request r)
	{
		Plan plan = new Plan();
		JsonObject jsonObject;
		try
		{
			jsonObject = JsonNode.Parse(r.SourceJson ?? "") as JsonObject;
		}
		catch (JsonException ex)
		{
			plan.Error = "source json: " + ex.Message;
			return plan;
		}
		if (jsonObject == null || !(jsonObject["packages"] is JsonArray) || !(jsonObject["categories"] is JsonArray))
		{
			plan.Error = "source must have categories[] and packages[]";
			return plan;
		}
		if (r.Schema < 1 || r.Schema > 2)
		{
			plan.Error = "schema " + r.Schema;
			return plan;
		}
		JsonElement value = default;
		long num = 0L;
		JsonDocument jsonDocument = null;
		try
		{
			if (!string.IsNullOrWhiteSpace(r.PreviousEnvelope))
			{
				jsonDocument = DecodeUnverified(r.PreviousEnvelope);
				if (jsonDocument == null)
				{
					plan.Error = "previous catalog envelope unreadable";
					return plan;
				}
				JsonElement rootElement = jsonDocument.RootElement;
				num = SignedBlob.Num(rootElement, "revision");
				value = (rootElement.TryGetProperty("catalog", out var value2) ? value2 : rootElement);
				if (num <= 0)
				{
					plan.Error = "previous revision missing";
					return plan;
				}
				plan.Revision = num + 1;
			}
			else
			{
				if (r.FirstRevision <= 0)
				{
					plan.Error = "no previous catalog: FirstRevision required";
					return plan;
				}
				plan.Revision = r.FirstRevision;
			}
			string json = BuildCatalogPayload(jsonObject, r.Schema, plan.Revision, Math.Max(1L, r.Now), Math.Max(2L, r.Now + r.CatalogValiditySec), "0000000000000000");
			List<string> list = new List<string>();
			SoftwareCatalog softwareCatalog = SoftwareCatalogParser.Parse(json, list);
			foreach (string item in list)
			{
				if (item.Contains("forbidden", StringComparison.Ordinal))
				{
					plan.Error = "refused: " + item;
				}
				plan.Warnings.Add(item);
			}
			foreach (SoftwarePackage package in softwareCatalog.Packages)
			{
				foreach (SoftwareVersion version in package.Versions)
				{
					if (version.Invalid.Length > 0)
					{
						plan.Warnings.Add($"{package.Slug} {version.Version} {version.ArchRaw}: {version.Invalid}");
						if (version.Invalid.StartsWith("forbidden", StringComparison.Ordinal))
						{
							plan.Error = $"refused: {package.Slug} {version.Version}: {version.Invalid}";
						}
					}
				}
			}
			if (plan.Error.Length > 0)
			{
				return plan;
			}
			if (r.BlockedJson != null && !(JsonNode.Parse(r.BlockedJson) is JsonArray))
			{
				plan.Error = "blocked must be a JSON array";
				return plan;
			}
			using (JsonDocument jsonDocument2 = JsonDocument.Parse(jsonObject.ToJsonString()))
			{
				plan.Diff = Diff((jsonDocument == null) ? ((JsonElement?)null) : new JsonElement?(value), jsonDocument2.RootElement);
			}
			string[] adminFields = AdminFields;
			foreach (string text in adminFields)
			{
				string text2 = ((jsonDocument != null && jsonDocument.RootElement.TryGetProperty(text, out var value3)) ? value3.GetRawText() : "(none)");
				string text3 = jsonObject[text]?.ToJsonString() ?? "(none)";
				if (text2 != text3)
				{
					plan.Diff.Add($"~ {text}: {text2} -> {text3}");
				}
			}
			plan.Token = Token(plan.Revision, plan.Diff, r.SourceJson, r.BlockedJson);
			return plan;
		}
		catch (JsonException ex2)
		{
			plan.Error = "json: " + ex2.Message;
			return plan;
		}
		finally
		{
			jsonDocument?.Dispose();
		}
	}

	public static Output Sign(Request r, Plan plan, string confirm, ECDsa key)
	{
		if (plan == null || plan.Error.Length > 0)
		{
			throw new InvalidOperationException("plan has errors: " + plan?.Error);
		}
		if (string.IsNullOrEmpty(plan.Token) || !string.Equals((confirm ?? "").Trim(), plan.Token, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException("not confirmed: reviewer must type the confirmation code shown with the diff");
		}
		if (key == null)
		{
			throw new ArgumentNullException("key");
		}
		if (MakePlan(r).Token != plan.Token)
		{
			throw new InvalidOperationException("source changed after review");
		}
		string text = KidOf(key);
		JsonObject src = (JsonObject)JsonNode.Parse(r.SourceJson);
		long now = r.Now;
		string s = BuildCatalogPayload(expires: r.Now + Math.Min(r.CatalogValiditySec, 2678400L), src: src, schema: r.Schema, revision: plan.Revision, issued: now, kid: text);
		byte[] bytes = Encoding.UTF8.GetBytes(s);
		string text2 = SignedBlob.Sha256Hex(bytes);
		JsonObject jsonObject = new JsonObject
		{
			["typ"] = "catalog_freshness",
			["alg"] = "ES256",
			["kid"] = text,
			["catalog_revision"] = plan.Revision,
			["issued_at"] = now,
			["expires_at"] = now + Math.Min(r.FreshnessValiditySec, 1209600L),
			["catalog_sha256"] = text2,
			["blocked"] = ((r.BlockedJson == null) ? new JsonArray() : JsonNode.Parse(r.BlockedJson))
		};
		return new Output
		{
			Revision = plan.Revision,
			CatalogSha256 = text2,
			CatalogEnvelope = SignBytes(bytes, key),
			FreshnessEnvelope = SignBytes(Encoding.UTF8.GetBytes(jsonObject.ToJsonString()), key)
		};
	}

	public static string FreshnessToken(string catalogEnvelope, string blockedJson)
	{
		var (revision, text) = CatalogIdentity(catalogEnvelope);
		return Token(revision, new string[2] { "freshness-only", text }, "", blockedJson);
	}

	public static string SignFreshnessOnly(string catalogEnvelope, string blockedJson, long now, long validitySec, string confirm, ECDsa key)
	{
		if (!string.Equals((confirm ?? "").Trim(), FreshnessToken(catalogEnvelope, blockedJson), StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException("not confirmed: reviewer must type the confirmation code");
		}
		var (num, text) = CatalogIdentity(catalogEnvelope);
		if (num <= 0)
		{
			throw new InvalidOperationException("catalog envelope unreadable");
		}
		if (blockedJson != null && !(JsonNode.Parse(blockedJson) is JsonArray))
		{
			throw new InvalidOperationException("blocked must be a JSON array");
		}
		JsonObject jsonObject = new JsonObject
		{
			["typ"] = "catalog_freshness",
			["alg"] = "ES256",
			["kid"] = KidOf(key),
			["catalog_revision"] = num,
			["issued_at"] = now,
			["expires_at"] = now + Math.Min(validitySec, 1209600L),
			["catalog_sha256"] = text,
			["blocked"] = ((blockedJson == null) ? new JsonArray() : JsonNode.Parse(blockedJson))
		};
		return SignBytes(Encoding.UTF8.GetBytes(jsonObject.ToJsonString()), key);
	}

	public static (long Revision, string Sha256) CatalogIdentity(string catalogEnvelope)
	{
		string text = UnwrapEnvelope(catalogEnvelope);
		int num = text.LastIndexOf('.');
		if (num <= 0)
		{
			return (Revision: 0L, Sha256: "");
		}
		try
		{
			byte[] array = Convert.FromBase64String(text.Substring(0, num));
			using JsonDocument jsonDocument = JsonDocument.Parse(array);
			return (Revision: SignedBlob.Num(jsonDocument.RootElement, "revision"), Sha256: SignedBlob.Sha256Hex(array));
		}
		catch (Exception ex) when (ex is FormatException || ex is JsonException)
		{
			return (Revision: 0L, Sha256: "");
		}
	}

	public static string UnwrapEnvelope(string text)
	{
		string text2 = (text ?? "").Trim();
		if (!text2.StartsWith("{", StringComparison.Ordinal))
		{
			return text2;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(text2);
			return SignedBlob.Str(jsonDocument.RootElement, "envelope");
		}
		catch (JsonException)
		{
			return "";
		}
	}

	public static string SignRoot(int version, long issuedAt, IReadOnlyCollection<string> rootKeyPems, IReadOnlyCollection<string> catalogKeyPems, ECDsa rootKey)
	{
		if (version < 1 || rootKeyPems == null || rootKeyPems.Count == 0 || catalogKeyPems == null || catalogKeyPems.Count == 0)
		{
			throw new ArgumentException("root needs version >= 1, root_keys and catalog_keys");
		}
		if (rootKeyPems.Concat(catalogKeyPems).Any((string p) => !SignedBlob.IsP256PublicPem(p)))
		{
			throw new ArgumentException("every key must be a P-256 PUBLIC key PEM");
		}
		JsonObject jsonObject = new JsonObject
		{
			["typ"] = "qa98_root",
			["alg"] = "ES256",
			["kid"] = KidOf(rootKey),
			["version"] = version,
			["issued_at"] = issuedAt,
			["threshold"] = 1,
			["root_keys"] = new JsonArray(((IEnumerable<string>)rootKeyPems).Select((Func<string, JsonNode>)((string p) => JsonValue.Create(p.Trim()))).ToArray()),
			["catalog_keys"] = new JsonArray(((IEnumerable<string>)catalogKeyPems).Select((Func<string, JsonNode>)((string p) => JsonValue.Create(p.Trim()))).ToArray())
		};
		return SignBytes(Encoding.UTF8.GetBytes(jsonObject.ToJsonString()), rootKey);
	}

	public static string BuildCatalogPayload(JsonObject src, int schema, long revision, long issued, long expires, string kid)
	{
		JsonObject jsonObject = new JsonObject
		{
			["typ"] = "software_catalog",
			["alg"] = "ES256",
			["kid"] = kid,
			["schema_version"] = schema,
			["revision"] = revision,
			["issued_at"] = issued,
			["expires_at"] = expires,
			["requires_freshness"] = true,
			["catalog"] = new JsonObject
			{
				["categories"] = src["categories"].DeepClone(),
				["packages"] = src["packages"].DeepClone()
			}
		};
		string[] adminFields = AdminFields;
		foreach (string propertyName in adminFields)
		{
			if (src[propertyName] != null)
			{
				jsonObject[propertyName] = src[propertyName].DeepClone();
			}
		}
		return jsonObject.ToJsonString();
	}

	public static string SignBytes(byte[] payload, ECDsa key)
	{
		return Convert.ToBase64String(payload) + "." + Convert.ToBase64String(key.SignData(payload, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
	}

	public static string KidOf(ECDsa key)
	{
		return ShopLicenseKeys.KidFromPem(key.ExportSubjectPublicKeyInfoPem());
	}

	public static JsonDocument DecodeUnverified(string envelope)
	{
		try
		{
			string text = UnwrapEnvelope(envelope);
			int num = text.LastIndexOf('.');
			return (num > 0) ? JsonDocument.Parse(Convert.FromBase64String(text.Substring(0, num))) : null;
		}
		catch (Exception ex) when (ex is FormatException || ex is JsonException)
		{
			return null;
		}
	}

	public static string Token(long revision, IEnumerable<string> diff, string source, string blocked)
	{
		string s = revision + "\n" + string.Join("\n", diff) + "\n" + SignedBlob.Sha256Hex(Encoding.UTF8.GetBytes(source ?? "")) + "\n" + blocked;
		return SignedBlob.Sha256Hex(Encoding.UTF8.GetBytes(s)).Substring(0, 8).ToUpperInvariant();
	}

	public static List<string> Diff(JsonElement? prevBody, JsonElement newBody)
	{
		Dictionary<string, JsonElement> dictionary = Versions(prevBody);
		Dictionary<string, JsonElement> dictionary2 = Versions(newBody);
		List<string> list = new List<string>();
		foreach (string item in dictionary2.Keys.Except(dictionary.Keys).OrderBy((string x) => x, StringComparer.Ordinal))
		{
			list.Add($"+ {item}  sha256={Field(dictionary2[item], "sha256")} signer={Field(dictionary2[item], "signer_subject")} size={Size(dictionary2[item])}");
		}
		foreach (string item2 in dictionary.Keys.Except(dictionary2.Keys).OrderBy((string x) => x, StringComparer.Ordinal))
		{
			list.Add("- " + item2);
		}
		foreach (string item3 in dictionary2.Keys.Intersect(dictionary.Keys).OrderBy((string x) => x, StringComparer.Ordinal))
		{
			string[] watched = Watched;
			foreach (string text in watched)
			{
				string text2 = (text.StartsWith("size", StringComparison.Ordinal) ? Size(dictionary[item3]) : Field(dictionary[item3], text));
				string text3 = (text.StartsWith("size", StringComparison.Ordinal) ? Size(dictionary2[item3]) : Field(dictionary2[item3], text));
				if (!(text == "size_bytes") && !(text2 == text3))
				{
					list.Add($"~ {item3}  {text}: {((text2.Length == 0) ? "(none)" : text2)} -> {((text3.Length == 0) ? "(none)" : text3)}");
				}
			}
		}
		return list;
	}

	private static Dictionary<string, JsonElement> Versions(JsonElement? body)
	{
		Dictionary<string, JsonElement> dictionary = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
		if (!body.HasValue || !body.GetValueOrDefault().TryGetProperty("packages", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return dictionary;
		}
		foreach (JsonElement item in value.EnumerateArray())
		{
			string value2 = SignedBlob.Str(item, "slug");
			if (!item.TryGetProperty("versions", out var value3) || value3.ValueKind != JsonValueKind.Array)
			{
				continue;
			}
			foreach (JsonElement item2 in value3.EnumerateArray())
			{
				string text = SignedBlob.Str(item2, "installer_type");
				if (text.Length == 0)
				{
					text = SignedBlob.Str(item2, "installer_kind");
				}
				dictionary[$"{value2}/{SignedBlob.Str(item2, "version")}/{SignedBlob.Str(item2, "arch")}/{text}"] = item2.Clone();
			}
		}
		return dictionary;
	}

	private static string Field(JsonElement v, string f)
	{
		if (!(f == "sha256"))
		{
			return SignedBlob.Str(v, f);
		}
		return SignedBlob.Str(v, f).ToLowerInvariant();
	}

	private static string Size(JsonElement v)
	{
		long num = SignedBlob.Num(v, "size_bytes");
		if (num <= 0)
		{
			num = SignedBlob.Num(v, "size");
		}
		if (num <= 0)
		{
			return "";
		}
		return num.ToString(CultureInfo.InvariantCulture);
	}
}
