using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services;

public static class VersionPolicy
{
	private sealed class Rec
	{
		public string d { get; set; }

		public string g { get; set; }

		public long q { get; set; }

		public long l { get; set; }

		public long h { get; set; }

		public long f { get; set; }

		public string k { get; set; }

		public string m { get; set; }
	}

	public const string PublicKeyPem = "-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAED9zMVda5iZ4Fhi74elORvVNzfu8l\nzu84gVS/VtzyKXrmX0VFteswMh1+w9UCxI4m1nn+EBFDe5bSyO3nezKIKQ==\n-----END PUBLIC KEY-----";

	public const int DefaultLeaseDays = 180;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static readonly Regex RxVer = new Regex("^\\d+(\\.\\d+){0,3}$", RegexOptions.CultureInvariant);

	public static string KeyFingerprint(string publicKeyPem = "-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAED9zMVda5iZ4Fhi74elORvVNzfu8l\nzu84gVS/VtzyKXrmX0VFteswMh1+w9UCxI4m1nn+EBFDe5bSyO3nezKIKQ==\n-----END PUBLIC KEY-----")
	{
		try
		{
			using ECDsa eCDsa = ECDsa.Create();
			eCDsa.ImportFromPem(publicKeyPem);
			return Convert.ToHexString(SHA256.HashData(eCDsa.ExportSubjectPublicKeyInfo()), 0, 8).ToLowerInvariant();
		}
		catch (Exception)
		{
			return "";
		}
	}

	public static bool Verify(string docB64, string sigB64, string publicKeyPem = "-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAED9zMVda5iZ4Fhi74elORvVNzfu8l\nzu84gVS/VtzyKXrmX0VFteswMh1+w9UCxI4m1nn+EBFDe5bSyO3nezKIKQ==\n-----END PUBLIC KEY-----")
	{
		string error;
		return VerifySignature(docB64, sigB64, out error, publicKeyPem) == VpSigResult.Valid;
	}

	public static VpSigResult VerifySignature(string docB64, string sigB64, out string error, string publicKeyPem = "-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAED9zMVda5iZ4Fhi74elORvVNzfu8l\nzu84gVS/VtzyKXrmX0VFteswMh1+w9UCxI4m1nn+EBFDe5bSyO3nezKIKQ==\n-----END PUBLIC KEY-----")
	{
		error = "";
		if (string.IsNullOrEmpty(docB64) || string.IsNullOrEmpty(sigB64))
		{
			return VpSigResult.Invalid;
		}
		byte[] data;
		byte[] signature;
		try
		{
			data = Convert.FromBase64String(docB64);
			signature = Convert.FromBase64String(sigB64);
		}
		catch (FormatException)
		{
			return VpSigResult.Invalid;
		}
		try
		{
			using ECDsa eCDsa = ECDsa.Create();
			eCDsa.ImportFromPem(publicKeyPem);
			return (!eCDsa.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)) ? VpSigResult.Invalid : VpSigResult.Valid;
		}
		catch (Exception ex2)
		{
			error = ex2.GetType().Name + ": " + ex2.Message;
			return VpSigResult.CannotVerify;
		}
	}

	public static string Describe(VpAcceptResult r, string error = "")
	{
		bool isEnglish = LanguageManager.IsEnglish;
		string text = (string.IsNullOrEmpty(error) ? "" : (" (" + error + ")"));
		switch (r)
		{
		case VpAcceptResult.Accepted:
			if (!isEnglish)
			{
				return "Đã nhận chính sách phiên bản.";
			}
			return "Version policy accepted.";
		case VpAcceptResult.BadSignature:
			if (!isEnglish)
			{
				return "Từ chối chính sách phiên bản: chữ ký sai.";
			}
			return "Version policy rejected: invalid signature.";
		case VpAcceptResult.CannotVerify:
			if (!isEnglish)
			{
				return "Từ chối chính sách phiên bản: máy không kiểm tra được chữ ký (lỗi mã hoá)" + text + ".";
			}
			return "Version policy rejected: this PC could not verify the signature (cryptography error)" + text + ".";
		case VpAcceptResult.BadDocument:
			if (!isEnglish)
			{
				return "Từ chối chính sách phiên bản: dữ liệu sai định dạng.";
			}
			return "Version policy rejected: malformed document.";
		case VpAcceptResult.OlderSeq:
			if (!isEnglish)
			{
				return "Từ chối chính sách phiên bản: cũ hơn bản đang lưu.";
			}
			return "Version policy rejected: older than the one already stored.";
		case VpAcceptResult.Replayed:
			if (!isEnglish)
			{
				return "Từ chối chính sách phiên bản: phát hành trước ngày build bản này (bị phát lại).";
			}
			return "Version policy rejected: issued before this build (replayed).";
		default:
			if (!isEnglish)
			{
				return "Từ chối chính sách phiên bản: chưa có trạng thái trên máy.";
			}
			return "Version policy rejected: no local state.";
		}
	}

	public static VpDoc ParseDoc(string docB64)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(docB64 ?? "")));
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object)
			{
				return null;
			}
			VpDoc vpDoc = new VpDoc
			{
				Seq = Long(rootElement, "seq"),
				Issued = Long(rootElement, "issued"),
				MinVersion = Str(rootElement, "min_version"),
				Message = Str(rootElement, "message"),
				DownloadUrl = Str(rootElement, "download_url"),
				LeaseDays = (int)Math.Max(0L, Math.Min(3650L, Long(rootElement, "lease_days")))
			};
			if (rootElement.TryGetProperty("blocked", out var value) && value.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item in value.EnumerateArray())
				{
					if (item.ValueKind == JsonValueKind.String && CleanPattern(item.GetString()).Length > 0)
					{
						vpDoc.Blocked.Add(CleanPattern(item.GetString()));
					}
				}
			}
			return vpDoc;
		}
		catch (Exception)
		{
			return null;
		}
		static long Long(JsonElement o, string n)
		{
			if (!o.TryGetProperty(n, out var value2) || value2.ValueKind != JsonValueKind.Number || !value2.TryGetInt64(out var value3))
			{
				return 0L;
			}
			return value3;
		}
		static string Str(JsonElement o, string n)
		{
			if (!o.TryGetProperty(n, out var value2) || value2.ValueKind != JsonValueKind.String)
			{
				return "";
			}
			return (value2.GetString() ?? "").Trim();
		}
	}

	public static string CleanPattern(string p)
	{
		p = Regex.Replace((p ?? "").Trim().ToLowerInvariant(), "\\s+", "");
		if (RxVer.IsMatch(p))
		{
			return p;
		}
		if (Regex.IsMatch(p, "^(\\d+\\.){1,3}\\*$"))
		{
			return p;
		}
		if (Regex.Match(p, "^(\\d+(?:\\.\\d+){0,3})-(\\d+(?:\\.\\d+){0,3})$").Success)
		{
			return p;
		}
		if (Regex.IsMatch(p, "^<=?\\d+(\\.\\d+){0,3}$"))
		{
			return p;
		}
		return "";
	}

	public static string NumericPart(string v)
	{
		return Regex.Match(v ?? "", "^\\d+(\\.\\d+){0,3}").Value;
	}

	public static Version Norm(string v)
	{
		List<int> list = (from x in NumericPart(v).Split(new char[1] { '.' }, StringSplitOptions.RemoveEmptyEntries)
			select int.TryParse(x, NumberStyles.Integer, Inv, out var result) ? result : 0).ToList();
		while (list.Count < 4)
		{
			list.Add(0);
		}
		return new Version(list[0], list[1], list[2], list[3]);
	}

	public static bool Match(string pattern, string version)
	{
		string text = CleanPattern(pattern);
		if (text.Length == 0)
		{
			return false;
		}
		Version version2 = Norm(version);
		if (text.EndsWith("*", StringComparison.Ordinal))
		{
			string value = text.TrimEnd('*');
			if (!(NumericPart(version) + ".").StartsWith(value, StringComparison.Ordinal))
			{
				return (version2?.ToString() + ".").StartsWith(value, StringComparison.Ordinal);
			}
			return true;
		}
		if (text.StartsWith("<=", StringComparison.Ordinal))
		{
			return version2 <= Norm(text.Substring(2));
		}
		if (text.StartsWith("<", StringComparison.Ordinal))
		{
			return version2 < Norm(text.Substring(1));
		}
		int num = text.IndexOf('-');
		if (num > 0)
		{
			if (version2 >= Norm(text.Substring(0, num)))
			{
				return version2 <= Norm(text.Substring(num + 1));
			}
			return false;
		}
		return version2 == Norm(text);
	}

	public static bool VersionLocked(VpDoc doc, string version)
	{
		if (doc == null)
		{
			return false;
		}
		if (doc.MinVersion.Length > 0 && RxVer.IsMatch(doc.MinVersion) && Norm(version) < Norm(doc.MinVersion))
		{
			return true;
		}
		return doc.Blocked.Any((string p) => Match(p, version));
	}

	public static VpVerdict Evaluate(VpState st, string version, long nowUnix, int defaultLeaseDays = 180)
	{
		VpDoc vpDoc = st?.Doc;
		if (vpDoc != null && VersionLocked(vpDoc, version))
		{
			return new VpVerdict
			{
				Kind = VpLockKind.Version,
				DownloadUrl = vpDoc.DownloadUrl,
				Title = "Phiên bản " + NumericPart(version) + " đã ngừng sử dụng",
				Reason = ((vpDoc.Message.Length > 0) ? vpDoc.Message : "Phiên bản này đã ngừng hỗ trợ. Vui lòng cập nhật lên phiên bản mới để tiếp tục sử dụng.")
			};
		}
		int num = vpDoc?.LeaseDays ?? defaultLeaseDays;
		if (num <= 0 || st == null)
		{
			return VpVerdict.Open;
		}
		long num2 = Math.Max(nowUnix, st.HighWater);
		long num3 = ((st.LastOk > 0) ? st.LastOk : st.FirstRun);
		if (num3 <= 0)
		{
			return VpVerdict.Open;
		}
		long val = (num2 - num3) / 86400;
		if (num2 - num3 <= (long)num * 86400L)
		{
			return VpVerdict.Open;
		}
		VpVerdict vpVerdict = new VpVerdict();
		vpVerdict.Kind = VpLockKind.Lease;
		vpVerdict.DaysOffline = (int)Math.Min(2147483647L, val);
		vpVerdict.LeaseDays = num;
		vpVerdict.DownloadUrl = vpDoc?.DownloadUrl ?? "";
		vpVerdict.Title = "Cần kết nối Internet để tiếp tục";
		vpVerdict.Reason = "Đã " + val + " ngày phần mềm chưa kết nối được máy chủ (cho phép tối đa " + num + " ngày). Hãy kết nối Internet rồi bấm \"Thử lại\" - chỉ cần kết nối một lần là dùng tiếp được.";
		return vpVerdict;
	}

	public static string Mac(byte[] key, VpState s)
	{
		using HMACSHA256 hMACSHA = new HMACSHA256(key ?? Array.Empty<byte>());
		InlineArray6<string> buffer = default;
		buffer[0] = s.DocB64;
		buffer[1] = s.SigB64;
		buffer[2] = s.Seq.ToString(Inv);
		buffer[3] = s.LastOk.ToString(Inv);
		buffer[4] = s.HighWater.ToString(Inv);
		buffer[5] = s.FirstRun.ToString(Inv);
		string text = string.Join("|", (ReadOnlySpan<string?>)buffer);
		if (!string.IsNullOrEmpty(s.KeyFp))
		{
			text = text + "|" + s.KeyFp;
		}
		return Convert.ToBase64String(hMACSHA.ComputeHash(Encoding.UTF8.GetBytes(text)));
	}

	public static string Serialize(byte[] key, VpState s)
	{
		return JsonSerializer.Serialize(new Rec
		{
			d = s.DocB64,
			g = s.SigB64,
			q = s.Seq,
			l = s.LastOk,
			h = s.HighWater,
			f = s.FirstRun,
			k = (s.KeyFp ?? ""),
			m = Mac(key, s)
		});
	}

	public static VpState Deserialize(byte[] key, string raw, string publicKeyPem = "-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAED9zMVda5iZ4Fhi74elORvVNzfu8l\nzu84gVS/VtzyKXrmX0VFteswMh1+w9UCxI4m1nn+EBFDe5bSyO3nezKIKQ==\n-----END PUBLIC KEY-----", long nowUnix = 0L)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(raw))
			{
				return null;
			}
			Rec rec = JsonSerializer.Deserialize<Rec>(raw);
			if (rec == null)
			{
				return null;
			}
			VpState vpState = new VpState
			{
				DocB64 = (rec.d ?? ""),
				SigB64 = (rec.g ?? ""),
				Seq = rec.q,
				LastOk = rec.l,
				HighWater = rec.h,
				FirstRun = rec.f,
				KeyFp = (rec.k ?? "")
			};
			if (!string.Equals(Mac(key, vpState), rec.m, StringComparison.Ordinal))
			{
				return null;
			}
			string text = KeyFingerprint(publicKeyPem);
			bool flag = vpState.KeyFp.Length > 0 && text.Length > 0 && !string.Equals(vpState.KeyFp, text, StringComparison.Ordinal);
			bool flag2 = false;
			if (vpState.DocB64.Length > 0)
			{
				string error = "";
				VpSigResult vpSigResult = (flag ? VpSigResult.Invalid : VerifySignature(vpState.DocB64, vpState.SigB64, out error, publicKeyPem));
				VpDoc vpDoc = ((vpSigResult == VpSigResult.Valid) ? ParseDoc(vpState.DocB64) : null);
				if (vpDoc != null)
				{
					vpState.Doc = vpDoc;
					vpState.Seq = vpDoc.Seq;
					vpState.KeyFp = text;
				}
				else if (vpSigResult == VpSigResult.CannotVerify)
				{
					flag2 = true;
					vpState.VerifyError = ((error.Length > 0) ? error : "CannotVerify");
				}
				else
				{
					flag = true;
				}
			}
			if (flag)
			{
				long val = ((nowUnix > 0) ? nowUnix : DateTimeOffset.UtcNow.ToUnixTimeSeconds());
				vpState.DocB64 = "";
				vpState.SigB64 = "";
				vpState.Doc = null;
				vpState.Seq = -1L;
				vpState.KeyFp = "";
				vpState.LastOk = Math.Min(vpState.LastOk, val);
				vpState.HighWater = Math.Min(vpState.HighWater, val);
				vpState.DroppedForeignKey = true;
			}
			else if (vpState.Doc == null && !flag2)
			{
				vpState.Seq = -1L;
			}
			return vpState;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static VpState Merge(IEnumerable<VpState> states)
	{
		List<VpState> source = (states ?? Enumerable.Empty<VpState>()).Where((VpState x) => x != null).ToList();
		VpState vpState = new VpState();
		VpState vpState2 = (from x in source
			where x.Doc != null
			orderby x.Seq descending
			select x).FirstOrDefault();
		if (vpState2 != null)
		{
			vpState.DocB64 = vpState2.DocB64;
			vpState.SigB64 = vpState2.SigB64;
			vpState.Seq = vpState2.Seq;
			vpState.Doc = vpState2.Doc;
			vpState.KeyFp = vpState2.KeyFp ?? "";
		}
		else
		{
			VpState vpState3 = (from x in source
				where x.VerifyError.Length > 0 && x.DocB64.Length > 0
				orderby x.Seq descending
				select x).FirstOrDefault();
			if (vpState3 != null)
			{
				vpState.DocB64 = vpState3.DocB64;
				vpState.SigB64 = vpState3.SigB64;
				vpState.Seq = vpState3.Seq;
				vpState.KeyFp = vpState3.KeyFp ?? "";
			}
		}
		vpState.VerifyError = source.Select((VpState x) => x.VerifyError).FirstOrDefault((string e) => e.Length > 0) ?? "";
		vpState.DroppedForeignKey = source.Any((VpState x) => x.DroppedForeignKey);
		vpState.LastOk = source.Select((VpState x) => x.LastOk).DefaultIfEmpty(0L).Max();
		vpState.HighWater = source.Select((VpState x) => x.HighWater).DefaultIfEmpty(0L).Max();
		List<long> list = (from x in source
			select x.FirstRun into x
			where x > 0
			select x).ToList();
		vpState.FirstRun = ((list.Count > 0) ? list.Min() : 0);
		return vpState;
	}

	public static bool Accept(VpState st, string docB64, string sigB64, string publicKeyPem = "-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAED9zMVda5iZ4Fhi74elORvVNzfu8l\nzu84gVS/VtzyKXrmX0VFteswMh1+w9UCxI4m1nn+EBFDe5bSyO3nezKIKQ==\n-----END PUBLIC KEY-----")
	{
		string error;
		return TryAccept(st, docB64, sigB64, out error, publicKeyPem, 0L) == VpAcceptResult.Accepted;
	}

	public static VpAcceptResult TryAccept(VpState st, string docB64, string sigB64, out string error, string publicKeyPem = "-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAED9zMVda5iZ4Fhi74elORvVNzfu8l\nzu84gVS/VtzyKXrmX0VFteswMh1+w9UCxI4m1nn+EBFDe5bSyO3nezKIKQ==\n-----END PUBLIC KEY-----", long minIssued = 0L)
	{
		error = "";
		if (st == null)
		{
			return VpAcceptResult.NoState;
		}
		switch (VerifySignature(docB64, sigB64, out error, publicKeyPem))
		{
		case VpSigResult.CannotVerify:
			return VpAcceptResult.CannotVerify;
		default:
			return VpAcceptResult.BadSignature;
		case VpSigResult.Valid:
		{
			VpDoc vpDoc = ParseDoc(docB64);
			if (vpDoc == null)
			{
				return VpAcceptResult.BadDocument;
			}
			if (minIssued > 0 && vpDoc.Issued < minIssued)
			{
				return VpAcceptResult.Replayed;
			}
			string text = KeyFingerprint(publicKeyPem);
			long num = ((st.Doc == null || string.Equals(st.KeyFp ?? "", text, StringComparison.Ordinal)) ? st.Seq : (-1));
			if (vpDoc.Seq < num)
			{
				return VpAcceptResult.OlderSeq;
			}
			st.DocB64 = docB64;
			st.SigB64 = sigB64;
			st.Seq = vpDoc.Seq;
			st.Doc = vpDoc;
			st.KeyFp = text;
			if (vpDoc.Issued > 0)
			{
				st.LastOk = Math.Max(st.LastOk, vpDoc.Issued);
				st.HighWater = vpDoc.Issued;
			}
			st.VerifyError = "";
			return VpAcceptResult.Accepted;
		}
		}
	}
}
