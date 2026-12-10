using System;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace SysInfoWpf.Services.SoftwareCenter.Trust;

public sealed class CatalogFloor
{
	public const long MinCatalogRevision = 359L;

	public long Revision;

	public long CatalogIssuedAt;

	public long FreshnessIssuedAt;

	public bool FreshnessSeen;

	private const string Magic = "CA05CF1";

	public static CatalogFloor Max(CatalogFloor a, CatalogFloor b)
	{
		if (a == null)
		{
			a = new CatalogFloor();
		}
		if (b == null)
		{
			b = new CatalogFloor();
		}
		return new CatalogFloor
		{
			Revision = Math.Max(a.Revision, b.Revision),
			CatalogIssuedAt = Math.Max(a.CatalogIssuedAt, b.CatalogIssuedAt),
			FreshnessIssuedAt = Math.Max(a.FreshnessIssuedAt, b.FreshnessIssuedAt),
			FreshnessSeen = (a.FreshnessSeen || b.FreshnessSeen)
		};
	}

	public bool SameAs(CatalogFloor o)
	{
		if (o != null && o.Revision == Revision && o.CatalogIssuedAt == CatalogIssuedAt && o.FreshnessIssuedAt == FreshnessIssuedAt)
		{
			return o.FreshnessSeen == FreshnessSeen;
		}
		return false;
	}

	public static string Serialize(CatalogFloor f, byte[] key)
	{
		InlineArray5<string> buffer = default;
		buffer[0] = "CA05CF1";
		buffer[1] = f.Revision.ToString(CultureInfo.InvariantCulture);
		buffer[2] = f.CatalogIssuedAt.ToString(CultureInfo.InvariantCulture);
		buffer[3] = f.FreshnessIssuedAt.ToString(CultureInfo.InvariantCulture);
		buffer[4] = (f.FreshnessSeen ? "1" : "0");
		string text = string.Join("|", (ReadOnlySpan<string?>)buffer);
		return text + "|" + Mac(text, key);
	}

	public static CatalogFloor Deserialize(string raw, byte[] key)
	{
		string[] array = (raw ?? "").Trim().Split('|');
		if (array.Length != 6 || array[0] != "CA05CF1")
		{
			return null;
		}
		string body = string.Join("|", array.Take(5));
		if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Mac(body, key)), Encoding.ASCII.GetBytes(array[5])))
		{
			return null;
		}
		if (!long.TryParse(array[1], NumberStyles.None, CultureInfo.InvariantCulture, out var result) || !long.TryParse(array[2], NumberStyles.None, CultureInfo.InvariantCulture, out var result2) || !long.TryParse(array[3], NumberStyles.None, CultureInfo.InvariantCulture, out var result3) || (array[4] != "0" && array[4] != "1"))
		{
			return null;
		}
		return new CatalogFloor
		{
			Revision = result,
			CatalogIssuedAt = result2,
			FreshnessIssuedAt = result3,
			FreshnessSeen = (array[4] == "1")
		};
	}

	private static string Mac(string body, byte[] key)
	{
		using HMACSHA256 hMACSHA = new HMACSHA256(key ?? Array.Empty<byte>());
		return Convert.ToHexString(hMACSHA.ComputeHash(Encoding.ASCII.GetBytes(body))).ToLowerInvariant();
	}
}
