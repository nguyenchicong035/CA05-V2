using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SysInfoWpf.Services;

public static class ApiSigner
{
	public const string TsHeader = "X-HNQA-Ts";

	public const string SigHeader = "X-HNQA-Sig";

	private const string DefaultLocalHmacKey = "HNQA_LAPCHECK_GPU_SPECS_HMAC_2026_V1";

	private static long _offset;

	public static long ClockOffsetSeconds => Interlocked.Read(in _offset);

	public static string StringToSign(string method, string query, long ts, byte[] body)
	{
		string text;
		using (SHA256 sHA = SHA256.Create())
		{
			text = Hex(sHA.ComputeHash(body ?? Array.Empty<byte>()));
		}
		return "HNQA1\n" + (method ?? "GET").ToUpperInvariant() + "\n" + (query ?? "").TrimStart('?') + "\n" + ts.ToString(CultureInfo.InvariantCulture) + "\n" + text;
	}

	public static string Sign(string secret, string method, string query, long ts, byte[] body)
	{
		if (string.IsNullOrEmpty(secret))
		{
			return "";
		}
		using HMACSHA256 hMACSHA = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
		return Hex(hMACSHA.ComputeHash(Encoding.UTF8.GetBytes(StringToSign(method, query, ts, body))));
	}

	public static string SignData(string secret, byte[] data)
	{
		if (string.IsNullOrEmpty(secret) || data == null)
		{
			return "";
		}
		string text;
		using (SHA256 sHA = SHA256.Create())
		{
			text = Hex(sHA.ComputeHash(data));
		}
		using HMACSHA256 hMACSHA = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
		return Hex(hMACSHA.ComputeHash(Encoding.UTF8.GetBytes("HNQA1-DATA\n" + text)));
	}

	public static string SignData(byte[] data, string context = "gpu_specs_v1")
	{
		if (data == null)
		{
			return "";
		}
		return SignData("HNQA_LAPCHECK_GPU_SPECS_HMAC_2026_V1:" + (context ?? "gpu_specs_v1"), data);
	}

	public static bool VerifyDataSignature(string secret, byte[] data, string signatureHex, long ts = 0L, string query = "")
	{
		if (string.IsNullOrEmpty(secret) || data == null || string.IsNullOrWhiteSpace(signatureHex))
		{
			return false;
		}
		string text = signatureHex.Trim().ToLowerInvariant();
		if (text.Length != 64)
		{
			return false;
		}
		if (FixedEqualsAscii(text, SignData(secret, data)))
		{
			return true;
		}
		if (ts > 0)
		{
			if (FixedEqualsAscii(text, Sign(secret, "RESPONSE", query, ts, data)))
			{
				return true;
			}
			if (FixedEqualsAscii(text, Sign(secret, "GET", query, ts, data)))
			{
				return true;
			}
		}
		return false;
	}

	public static bool VerifyDataSignature(byte[] data, string signatureHex, string context = "gpu_specs_v1")
	{
		if (data == null || string.IsNullOrWhiteSpace(signatureHex))
		{
			return false;
		}
		string text = signatureHex.Trim().ToLowerInvariant();
		if (text.Length != 64)
		{
			return false;
		}
		return FixedEqualsAscii(text, SignData(data, context));
	}

	private static bool FixedEqualsAscii(string a, string b)
	{
		if (a == null || b == null || a.Length != b.Length)
		{
			return false;
		}
		byte[] bytes = Encoding.ASCII.GetBytes(a);
		return CryptographicOperations.FixedTimeEquals(right: Encoding.ASCII.GetBytes(b), left: bytes);
	}

	public static long UnixNow()
	{
		return DateTimeOffset.UtcNow.ToUnixTimeSeconds() + Interlocked.Read(in _offset);
	}

	public static bool LearnServerTime(long serverUnix, long localUnix)
	{
		if (serverUnix < 1577836800 || serverUnix > 4000000000u)
		{
			return false;
		}
		long num = serverUnix - localUnix;
		long num2 = ((Math.Abs(num) <= 60) ? 0 : num);
		return Math.Abs(Interlocked.Exchange(ref _offset, num2) - num2) >= 30;
	}

	public static long ServerUnixFrom(string xTime, DateTimeOffset? date)
	{
		if (!string.IsNullOrWhiteSpace(xTime) && long.TryParse(xTime.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return result;
		}
		if (!date.HasValue)
		{
			return 0L;
		}
		return date.Value.ToUnixTimeSeconds();
	}

	public static void ResetClockForTests()
	{
		Interlocked.Exchange(ref _offset, 0L);
	}

	public static string QueryOf(Uri u)
	{
		if (!(u == null))
		{
			return u.Query.TrimStart('?');
		}
		return "";
	}

	private static string Hex(byte[] b)
	{
		StringBuilder stringBuilder = new StringBuilder(b.Length * 2);
		foreach (byte b2 in b)
		{
			stringBuilder.Append(b2.ToString("x2", CultureInfo.InvariantCulture));
		}
		return stringBuilder.ToString();
	}
}
