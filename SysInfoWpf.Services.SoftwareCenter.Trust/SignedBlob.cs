using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SysInfoWpf.Services.Licensing;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public static class SignedBlob
{
	public enum Error
	{
		None,
		NoKey,
		BadEnvelope,
		BadSignature,
		CryptoFailed
	}

	public static Error Verify(string envelope, LicenseKeyRing ring, int maxPayloadBytes, out byte[] payload, out string kid)
	{
		payload = null;
		kid = null;
		if (ring == null || ring.Count == 0)
		{
			return Error.NoKey;
		}
		envelope = (envelope ?? "").Trim();
		if (envelope.Length > (long)maxPayloadBytes * 4L / 3 + 100)
		{
			return Error.BadEnvelope;
		}
		int num = envelope.LastIndexOf('.');
		if (num <= 0 || num == envelope.Length - 1)
		{
			return Error.BadEnvelope;
		}
		byte[] array;
		byte[] array2;
		try
		{
			array = Convert.FromBase64String(envelope.Substring(0, num));
			array2 = Convert.FromBase64String(envelope.Substring(num + 1));
		}
		catch (FormatException)
		{
			return Error.BadEnvelope;
		}
		if (array2.Length != 64 || array.Length == 0 || array.Length > maxPayloadBytes)
		{
			return Error.BadEnvelope;
		}
		bool flag = false;
		foreach (KeyValuePair<string, string> item in ring.All)
		{
			try
			{
				using ECDsa eCDsa = ECDsa.Create();
				eCDsa.ImportFromPem(item.Value);
				if (eCDsa.VerifyData(array, array2, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
				{
					payload = array;
					kid = item.Key;
					return Error.None;
				}
			}
			catch (CryptographicException)
			{
				flag = true;
			}
			catch (ArgumentException)
			{
				flag = true;
			}
		}
		if (!flag)
		{
			return Error.BadSignature;
		}
		return Error.CryptoFailed;
	}

	public static JsonDocument ParsePayload(byte[] payload, string verifiedKid, string expectedTyp, out string why)
	{
		why = "";
		string json;
		try
		{
			json = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(payload);
		}
		catch (DecoderFallbackException)
		{
			why = "utf-8";
			return null;
		}
		JsonDocument jsonDocument;
		try
		{
			jsonDocument = JsonDocument.Parse(json, new JsonDocumentOptions
			{
				MaxDepth = 32
			});
		}
		catch (JsonException)
		{
			why = "json";
			return null;
		}
		JsonElement rootElement = jsonDocument.RootElement;
		if (rootElement.ValueKind != JsonValueKind.Object || !(Str(rootElement, "alg") == "ES256") || !(Str(rootElement, "kid") == verifiedKid) || (expectedTyp != null && !(Str(rootElement, "typ") == expectedTyp)))
		{
			why = "alg / kid / typ";
			jsonDocument.Dispose();
			return null;
		}
		return jsonDocument;
	}

	public static string Sha256Hex(byte[] data)
	{
		return Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
	}

	internal static string Str(JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return (value.GetString() ?? "").Trim();
	}

	internal static long Num(JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var value2))
		{
			return 0L;
		}
		return value2;
	}

	public static bool IsP256PublicPem(string pem)
	{
		if (string.IsNullOrWhiteSpace(pem) || pem.Contains("PRIVATE KEY", StringComparison.Ordinal))
		{
			return false;
		}
		try
		{
			using ECDsa eCDsa = ECDsa.Create();
			eCDsa.ImportFromPem(pem);
			return eCDsa.KeySize == 256 && ShopLicenseKeys.KidFromPem(pem).Length > 0;
		}
		catch (Exception)
		{
			return false;
		}
	}
}
