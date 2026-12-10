using System;
using System.Collections.Generic;
using System.Text.Json;
using SysInfoWpf.Services.Licensing;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public static class CatalogRootChain
{
	public const string Typ = "qa98_root";

	public const int MaxRootBytes = 65536;

	public const int MaxKeys = 8;

	public static RootChainResult Resolve(IReadOnlyCollection<string> pinnedRootPems, IEnumerable<string> chain, int minVersion = 0)
	{
		RootChainResult rootChainResult = new RootChainResult();
		LicenseKeyRing licenseKeyRing = RingOf(pinnedRootPems);
		if (licenseKeyRing.Count == 0)
		{
			return Fail(rootChainResult, "no pinned root key");
		}
		RootDoc rootDoc = null;
		int num = 0;
		foreach (string item in chain ?? Array.Empty<string>())
		{
			SignedBlob.Error error = SignedBlob.Verify(item, licenseKeyRing, 65536, out var payload, out var kid);
			if (error != SignedBlob.Error.None)
			{
				return Fail(rootChainResult, $"root[{num}] {error}");
			}
			string why;
			using JsonDocument jsonDocument = SignedBlob.ParsePayload(payload, kid, "qa98_root", out why);
			if (jsonDocument == null)
			{
				return Fail(rootChainResult, $"root[{num}] {why}");
			}
			RootDoc rootDoc2 = Parse(jsonDocument.RootElement, out why);
			if (rootDoc2 == null)
			{
				return Fail(rootChainResult, $"root[{num}] {why}");
			}
			if ((rootDoc == null) ? (rootDoc2.Version < 1) : (rootDoc2.Version != rootDoc.Version + 1))
			{
				return Fail(rootChainResult, $"root[{num}] version {rootDoc2.Version}");
			}
			if (rootDoc != null && rootDoc2.IssuedAt < rootDoc.IssuedAt)
			{
				return Fail(rootChainResult, $"root[{num}] issued_at older");
			}
			licenseKeyRing = RingOf(rootDoc2.RootKeyPems);
			rootDoc = rootDoc2;
			num++;
		}
		if (rootDoc == null)
		{
			return Fail(rootChainResult, "empty root chain");
		}
		if (rootDoc.Version < minVersion)
		{
			return Fail(rootChainResult, $"root version {rootDoc.Version} < {minVersion}");
		}
		rootChainResult.Root = rootDoc;
		rootChainResult.CatalogRing = RingOf(rootDoc.CatalogKeyPems);
		if (rootChainResult.CatalogRing.Count == 0)
		{
			return Fail(rootChainResult, "no catalog key");
		}
		return rootChainResult;
	}

	private static RootDoc Parse(JsonElement r, out string why)
	{
		why = "";
		RootDoc rootDoc = new RootDoc
		{
			Version = (int)Math.Min(2147483647L, SignedBlob.Num(r, "version")),
			IssuedAt = SignedBlob.Num(r, "issued_at"),
			Threshold = (int)Math.Min(2147483647L, SignedBlob.Num(r, "threshold")),
			RootKeyPems = Pems(r, "root_keys"),
			CatalogKeyPems = Pems(r, "catalog_keys")
		};
		if (rootDoc.Threshold != 1)
		{
			why = "threshold " + rootDoc.Threshold;
			return null;
		}
		if (rootDoc.IssuedAt <= 0)
		{
			why = "issued_at";
			return null;
		}
		if (rootDoc.RootKeyPems == null || rootDoc.RootKeyPems.Count == 0)
		{
			why = "root_keys";
			return null;
		}
		if (rootDoc.CatalogKeyPems == null || rootDoc.CatalogKeyPems.Count == 0)
		{
			why = "catalog_keys";
			return null;
		}
		return rootDoc;
	}

	private static List<string> Pems(JsonElement r, string name)
	{
		if (!r.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > 8)
		{
			return null;
		}
		List<string> list = new List<string>();
		foreach (JsonElement item in value.EnumerateArray())
		{
			string text = ((item.ValueKind == JsonValueKind.String) ? (item.GetString() ?? "") : "");
			if (!SignedBlob.IsP256PublicPem(text))
			{
				return null;
			}
			list.Add(text);
		}
		return list;
	}

	public static LicenseKeyRing RingOf(IEnumerable<string> pems)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (string item in pems ?? Array.Empty<string>())
		{
			string text = ShopLicenseKeys.KidFromPem(item);
			if (text.Length > 0 && !item.Contains("PRIVATE KEY", StringComparison.Ordinal))
			{
				dictionary[text] = item;
			}
		}
		return new LicenseKeyRing(dictionary);
	}

	private static RootChainResult Fail(RootChainResult r, string why)
	{
		r.Error = why;
		r.Root = null;
		r.CatalogRing = new LicenseKeyRing();
		return r;
	}
}
