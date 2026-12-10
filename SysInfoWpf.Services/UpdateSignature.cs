using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SysInfoWpf.Services;

public static class UpdateSignature
{
	private sealed class Signer
	{
		public string Subject;

		public string RootThumbprint;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct WINTRUST_FILE_INFO
	{
		public uint cbStruct;

		public string pcwszFilePath;

		public nint hFile;

		public nint pgKnownSubject;
	}

	private struct WINTRUST_DATA
	{
		public uint cbStruct;

		public nint pPolicyCallbackData;

		public nint pSIPClientData;

		public uint dwUIChoice;

		public uint fdwRevocationChecks;

		public uint dwUnionChoice;

		public nint pFile;

		public uint dwStateAction;

		public nint hWVTStateData;

		public nint pwszURLReference;

		public uint dwProvFlags;

		public uint dwUIContext;

		public nint pSignatureSettings;
	}

	private static readonly object SignerLock = new object();

	private static bool _signerLoaded;

	private static Signer _signer;

	internal const string PinnedPublisherSubject = "";

	private static readonly string[] MicrosoftRootThumbprints = new string[2] { "3B1EFD3A66EA28B16697394703A72CA340A05BD5", "8F43288AD272F3103B6FB1428485EA3014C0BCFE" };

	private static readonly Guid GenericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

	private static Signer CurrentSigner()
	{
		lock (SignerLock)
		{
			if (!_signerLoaded)
			{
				_signer = LoadSigner();
				_signerLoaded = true;
			}
			return _signer;
		}
	}

	private static Signer LoadSigner()
	{
		string processPath = Environment.ProcessPath;
		if (string.IsNullOrEmpty(processPath))
		{
			return new Signer();
		}
		X509Certificate2 x509Certificate;
		try
		{
			x509Certificate = SigningCert(processPath);
		}
		catch (CryptographicException)
		{
			return null;
		}
		catch (Exception ex2)
		{
			Diag.Log("Update", "Warn", "Không đọc được chữ ký số của chính CA05: " + Diag.Reason(ex2), ex2);
			return new Signer();
		}
		using (x509Certificate)
		{
			Signer signer = new Signer
			{
				Subject = x509Certificate.Subject
			};
			try
			{
				using X509Chain x509Chain = NewChain(X509RevocationMode.NoCheck);
				x509Chain.Build(x509Certificate);
				bool flag = x509Chain.ChainElements.Count > 0;
				X509ChainStatus[] chainStatus = x509Chain.ChainStatus;
				foreach (X509ChainStatus x509ChainStatus in chainStatus)
				{
					if ((x509ChainStatus.Status & (X509ChainStatusFlags.UntrustedRoot | X509ChainStatusFlags.PartialChain)) != 0)
					{
						flag = false;
					}
				}
				if (flag)
				{
					signer.RootThumbprint = x509Chain.ChainElements[x509Chain.ChainElements.Count - 1].Certificate.Thumbprint;
				}
			}
			catch (Exception ex3)
			{
				Diag.Silent("UpdateSignature.SelfChain", ex3);
			}
			if (!IsTrustedFile(processPath))
			{
				Diag.Log("Update", "Warn", "Chữ ký số của chính CA05 đang chạy không xác thực được trên máy này - gói cập nhật vẫn bắt buộc cùng nhà phát hành.");
			}
			return signer;
		}
	}

	public static bool IsAllowed(string path, out string reason)
	{
		return AreAllowed(new string[1] { path }, out reason);
	}

	public static bool AreAllowed(IEnumerable<string> files, out string reason)
	{
		reason = "";
		Signer signer = CurrentSigner();
		if (signer == null)
		{
			return AreAllowedSelfUnsigned(files, out reason);
		}
		if (signer.Subject == null)
		{
			reason = "không đọc được chữ ký số của chính CA05 đang chạy";
			return false;
		}
		try
		{
			Dictionary<string, string> chainResult = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			int num = 0;
			foreach (string item in files ?? Array.Empty<string>())
			{
				num++;
				if (!CheckFile(item, signer, Path.GetFileName(item), chainResult, out reason))
				{
					return false;
				}
			}
			if (num == 0)
			{
				reason = "không có file chương trình nào để kiểm tra chữ ký";
				return false;
			}
			return true;
		}
		catch (Exception ex)
		{
			reason = "không kiểm tra được chữ ký: " + ex.Message;
			return false;
		}
	}

	private static bool AreAllowedSelfUnsigned(IEnumerable<string> files, out string reason)
	{
		reason = "";
		int num = 0;
		bool flag = false;
		try
		{
			foreach (string item in files ?? Array.Empty<string>())
			{
				num++;
				string fileName = Path.GetFileName(item);
				if (!IsPeFile(item) && !IsMsiFile(item))
				{
					reason = fileName + " không phải file chương trình (.exe / .dll / .msi)";
					return false;
				}
				if (!TryEmbeddedSubject(item, out var subject))
				{
					flag = true;
					continue;
				}
				if (!IsTrustedFile(item))
				{
					reason = fileName + " có chữ ký số nhưng chữ ký không hợp lệ";
					return false;
				}
				if (MatchesPin(subject))
				{
					continue;
				}
				reason = fileName + " được ký bởi nhà phát hành khác (" + subject + ")";
				return false;
			}
		}
		catch (Exception ex)
		{
			reason = "không kiểm tra được chữ ký: " + ex.Message;
			return false;
		}
		if (num == 0)
		{
			reason = "không có file chương trình nào để kiểm tra chữ ký";
			return false;
		}
		if (flag)
		{
			Diag.Log("Update", "Warn", "CA05 đang chạy CHƯA ký số và gói cập nhật có tệp chưa ký: chỉ được xác thực bằng SHA-256 (chưa có lớp chữ ký nối tiếp).");
		}
		return true;
	}

	private static bool MatchesPin(string subject)
	{
		if ("".Length != 0)
		{
			return string.Equals(subject, "", StringComparison.Ordinal);
		}
		return true;
	}

	private static bool TryEmbeddedSubject(string path, out string subject)
	{
		subject = null;
		try
		{
			using (X509Certificate2 x509Certificate = SigningCert(path))
			{
				subject = x509Certificate.Subject;
			}
			return true;
		}
		catch (CryptographicException)
		{
			return false;
		}
	}

	public static bool AreOtherPackageFilesAllowed(string pkgRoot, string appDir, ICollection<string> ownNames, out string reason)
	{
		reason = "";
		Signer signer = CurrentSigner();
		if (signer != null && signer.Subject == null)
		{
			reason = "không đọc được chữ ký số của chính CA05 đang chạy";
			return false;
		}
		try
		{
			string text = Path.GetFullPath(pkgRoot).TrimEnd('\\') + "\\";
			Dictionary<string, string> chainResult = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (string item in Directory.EnumerateFiles(text, "*", SearchOption.AllDirectories))
			{
				if (!ownNames.Contains(Path.GetFileName(item)) && (IsPeFile(item) || IsMsiFile(item)))
				{
					string text2 = Path.GetFullPath(item).Substring(text.Length);
					if (!string.Equals(text2, "Drivers\\PawnIO_setup.exe", StringComparison.OrdinalIgnoreCase) && !SameFile(item, Path.Combine(appDir, text2)) && !CheckOtherFile(item, text2, signer, chainResult, out reason))
					{
						return false;
					}
				}
			}
			return true;
		}
		catch (Exception ex)
		{
			reason = "không kiểm tra được chữ ký: " + ex.Message;
			return false;
		}
	}

	private static bool CheckOtherFile(string path, string label, Signer mine, Dictionary<string, string> chainResult, out string reason)
	{
		reason = "";
		if (!TryEmbeddedSubject(path, out var subject))
		{
			if (mine == null)
			{
				return true;
			}
			reason = label + " không có chữ ký số";
			return false;
		}
		if (!IsTrustedFile(path))
		{
			reason = label + " có chữ ký số nhưng chữ ký không hợp lệ";
			return false;
		}
		if (IsMicrosoftCert(path, chainResult))
		{
			return true;
		}
		if (mine == null)
		{
			if (!MatchesPin(subject))
			{
				reason = label + " được ký bởi nhà phát hành khác (" + subject + ")";
				return false;
			}
			return true;
		}
		return CheckFile(path, mine, label, chainResult, out reason);
	}

	private static bool IsMicrosoftCert(string path, Dictionary<string, string> cache)
	{
		using X509Certificate2 x509Certificate = SigningCert(path);
		string key = "ms|" + x509Certificate.Thumbprint;
		if (cache.TryGetValue(key, out var value))
		{
			return value.Length == 0;
		}
		bool flag = false;
		using (X509Chain x509Chain = NewChain(X509RevocationMode.NoCheck))
		{
			x509Chain.Build(x509Certificate);
			X509ChainStatusFlags x509ChainStatusFlags = X509ChainStatusFlags.NoError;
			X509ChainStatus[] chainStatus = x509Chain.ChainStatus;
			foreach (X509ChainStatus x509ChainStatus in chainStatus)
			{
				x509ChainStatusFlags |= x509ChainStatus.Status;
			}
			if ((x509ChainStatusFlags & ~X509ChainStatusFlags.NotTimeValid) == 0 && x509Chain.ChainElements.Count > 0)
			{
				flag = Array.IndexOf(MicrosoftRootThumbprints, x509Chain.ChainElements[x509Chain.ChainElements.Count - 1].Certificate.Thumbprint.ToUpperInvariant()) >= 0;
			}
		}
		cache[key] = (flag ? "" : "x");
		return flag;
	}

	internal static bool IsMicrosoftSigned(string path)
	{
		try
		{
			string subject;
			return TryEmbeddedSubject(path, out subject) && IsTrustedFile(path) && IsMicrosoftCert(path, new Dictionary<string, string>());
		}
		catch (Exception ex)
		{
			Diag.Silent("UpdateSignature.IsMicrosoftSigned", ex);
			return false;
		}
	}

	internal static bool IsSignedBy(string path, string organization)
	{
		try
		{
			string subject;
			return TryEmbeddedSubject(path, out subject) && subject.Contains(organization, StringComparison.Ordinal) && IsTrustedFile(path);
		}
		catch (Exception ex)
		{
			Diag.Silent("UpdateSignature.IsSignedBy", ex);
			return false;
		}
	}

	private static bool SameFile(string a, string b)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(b);
			if (!fileInfo.Exists || fileInfo.Length != new FileInfo(a).Length)
			{
				return false;
			}
			using FileStream source = File.OpenRead(a);
			using FileStream source2 = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			return ((ReadOnlySpan<byte>)SHA256.HashData(source).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)SHA256.HashData(source2));
		}
		catch (Exception ex)
		{
			Diag.Silent("UpdateSignature.SameFile", ex);
			return false;
		}
	}

	private static bool CheckFile(string path, Signer mine, string label, Dictionary<string, string> chainResult, out string reason)
	{
		reason = "";
		if (!IsPeFile(path) && !IsMsiFile(path))
		{
			reason = label + " không phải file chương trình (.exe / .dll / .msi)";
			return false;
		}
		if (!IsTrustedFile(path))
		{
			reason = label + " không có chữ ký số hợp lệ";
			return false;
		}
		X509Certificate2 x509Certificate;
		try
		{
			x509Certificate = SigningCert(path);
		}
		catch (Exception ex)
		{
			reason = label + " không đọc được chứng chỉ ký (" + ex.Message + ")";
			return false;
		}
		using (x509Certificate)
		{
			if (!string.Equals(x509Certificate.Subject, mine.Subject, StringComparison.Ordinal))
			{
				reason = label + " được ký bởi nhà phát hành khác (" + x509Certificate.Subject + ")";
				return false;
			}
			if (!chainResult.TryGetValue(x509Certificate.Thumbprint, out var value))
			{
				value = CheckChain(x509Certificate, mine);
				chainResult[x509Certificate.Thumbprint] = value;
			}
			if (value.Length > 0)
			{
				reason = label + ": " + value;
				return false;
			}
		}
		return true;
	}

	private static string CheckChain(X509Certificate2 cert, Signer mine)
	{
		try
		{
			using X509Chain x509Chain = NewChain(X509RevocationMode.Online);
			x509Chain.Build(cert);
			X509ChainStatusFlags x509ChainStatusFlags = X509ChainStatusFlags.NoError;
			X509ChainStatus[] chainStatus = x509Chain.ChainStatus;
			foreach (X509ChainStatus x509ChainStatus in chainStatus)
			{
				x509ChainStatusFlags |= x509ChainStatus.Status;
			}
			if ((x509ChainStatusFlags & X509ChainStatusFlags.Revoked) != 0)
			{
				return "chứng chỉ ký đã bị THU HỒI";
			}
			x509ChainStatusFlags &= ~(X509ChainStatusFlags.NotTimeValid | X509ChainStatusFlags.RevocationStatusUnknown | X509ChainStatusFlags.OfflineRevocation);
			if (x509ChainStatusFlags != X509ChainStatusFlags.NoError)
			{
				return "chuỗi chứng chỉ ký không hợp lệ (" + x509ChainStatusFlags.ToString() + ")";
			}
			if (x509Chain.ChainElements.Count == 0)
			{
				return "không dựng được chuỗi chứng chỉ ký";
			}
			if (mine.RootThumbprint != null && !string.Equals(x509Chain.ChainElements[x509Chain.ChainElements.Count - 1].Certificate.Thumbprint, mine.RootThumbprint, StringComparison.OrdinalIgnoreCase))
			{
				return "chứng chỉ ký thuộc CA gốc khác với bản đang chạy";
			}
			return "";
		}
		catch (Exception ex)
		{
			return "không kiểm tra được chuỗi chứng chỉ ký: " + ex.Message;
		}
	}

	private static X509Chain NewChain(X509RevocationMode mode)
	{
		return new X509Chain
		{
			ChainPolicy = 
			{
				RevocationMode = mode,
				RevocationFlag = X509RevocationFlag.ExcludeRoot,
				UrlRetrievalTimeout = TimeSpan.FromSeconds(5L),
				VerificationFlags = X509VerificationFlags.NoFlag
			}
		};
	}

	private static X509Certificate2 SigningCert(string path)
	{
		using X509Certificate certificate = X509Certificate.CreateFromSignedFile(path);
		return new X509Certificate2(certificate);
	}

	private static bool IsPeFile(string path)
	{
		byte[] array = ReadHeader(path, 2);
		if (array.Length == 2 && array[0] == 77)
		{
			return array[1] == 90;
		}
		return false;
	}

	internal static bool IsMsiFile(string path)
	{
		byte[] array = ReadHeader(path, 8);
		if (array.Length == 8 && array[0] == 208 && array[1] == 207 && array[2] == 17 && array[3] == 224 && array[4] == 161 && array[5] == 177 && array[6] == 26)
		{
			return array[7] == 225;
		}
		return false;
	}

	private static byte[] ReadHeader(string path, int count)
	{
		try
		{
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			byte[] array = new byte[count];
			if (fileStream.ReadAtLeast(array, count, throwOnEndOfStream: false) == count)
			{
				return array;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("UpdateSignature.ReadHeader", ex);
		}
		return Array.Empty<byte>();
	}

	[DllImport("wintrust.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
	private static extern int WinVerifyTrust(nint hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, ref WINTRUST_DATA data);

	public static bool IsTrustedFile(string path)
	{
		WINTRUST_FILE_INFO structure = new WINTRUST_FILE_INFO
		{
			cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(),
			pcwszFilePath = path
		};
		nint num = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_FILE_INFO>());
		try
		{
			Marshal.StructureToPtr(structure, num, fDeleteOld: false);
			WINTRUST_DATA data = new WINTRUST_DATA
			{
				cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(),
				dwUIChoice = 2u,
				fdwRevocationChecks = 0u,
				dwUnionChoice = 1u,
				pFile = num,
				dwStateAction = 0u,
				dwProvFlags = 128u
			};
			return WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, ref data) == 0;
		}
		catch
		{
			return false;
		}
		finally
		{
			Marshal.DestroyStructure<WINTRUST_FILE_INFO>(num);
			Marshal.FreeHGlobal(num);
		}
	}
}
