using System;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace SysInfoWpf.Services;

public sealed class SharedLicenseInfo
{
	public int Version { get; set; }

	public string DeviceId { get; set; } = "";

	public string Unit { get; set; } = "";

	public string Expires { get; set; } = "";

	public string IssuedAt { get; set; } = "";

	public string KeyId { get; set; } = "";
}

public static class SharedLicenseService
{
	// Khóa công khai Ed25519 dùng chung với bộ cấp key CA05_CapKey (tệp khóa bí mật nằm riêng trên máy tác giả).
	public const string PublicKeyB64 = "uM5SyM9kILJsidQboK9XZfB29OHw0RxEdTCII+JZPoI=";

	public const string KeyPrefix = "CA05-";

	private static readonly object CacheLock = new object();

	private static string _cachedRoot;

	private static (string Id, string Desc)? _cachedDevice;

	private static SharedLicenseInfo _currentInfo;

	private static string _currentDev;

	public static SharedLicenseInfo CurrentInfo => _currentInfo;

	public static string CurrentDeviceId => _currentDev ?? GetDeviceId().Id;

	public static string PrimaryKeyPath => Path.Combine(AppPaths.Common, "license.key");

	public static string PortableConfigKeyPath => Path.Combine(AppContext.BaseDirectory, "config", "license.key");

	public static (string Id, string Desc) GetDeviceId(string root = null)
	{
		string target = string.IsNullOrEmpty(root) ? AppContext.BaseDirectory : root;
		lock (CacheLock)
		{
			if (_cachedDevice.HasValue && string.Equals(_cachedRoot, target, StringComparison.OrdinalIgnoreCase))
			{
				return _cachedDevice.Value;
			}
		}
		(string Id, string Desc) result = ComputeDeviceId(target);
		lock (CacheLock)
		{
			_cachedRoot = target;
			_cachedDevice = result;
		}
		return result;
	}

	private static (string Id, string Desc) ComputeDeviceId(string root)
	{
		try
		{
			StorageInfo info = ReadStorageInfo(root);
			string serial = NormalizeSerial(info.Serial);
			string guid = ReadMachineGuid();
			if (info.BusType == 7 && !string.IsNullOrEmpty(serial))
			{
				string model = string.IsNullOrEmpty(info.Model) ? "không rõ hãng" : info.Model;
				return (FormatCode(Sha256Hex("USB|" + serial), "USB"), "USB: " + model);
			}
			if (info.Ok && info.BusType != 7 && !info.Removable && !string.IsNullOrEmpty(guid))
			{
				return (FormatCode(Sha256Hex("PC|" + guid.ToLowerInvariant()), "PC"), "Máy tính (theo mã thiết bị Windows)");
			}
			string vs = ReadVolumeSerial(root);
			return (FormatCode(Sha256Hex("VOL|" + vs), "VOL"), "Ổ đĩa (serial phân vùng " + (string.IsNullOrEmpty(vs) ? "?" : vs) + ")");
		}
		catch (Exception ex)
		{
			Diag.Silent("SharedLicense.DeviceId", ex);
			string guid = ReadMachineGuid();
			if (!string.IsNullOrEmpty(guid))
			{
				return (FormatCode(Sha256Hex("PC|" + guid.ToLowerInvariant()), "PC"), "Máy tính (theo mã thiết bị Windows)");
			}
			string vs = ReadVolumeSerial(root);
			return (FormatCode(Sha256Hex("VOL|" + vs), "VOL"), "Ổ đĩa");
		}
	}

	private static string FormatCode(string sha256Hex, string prefix)
	{
		string h = sha256Hex.ToUpperInvariant();
		if (h.Length < 12)
		{
			h = h.PadRight(12, '0');
		}
		return prefix + "-" + h.Substring(0, 4) + "-" + h.Substring(4, 4) + "-" + h.Substring(8, 4);
	}

	private static string Sha256Hex(string input)
	{
		byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(input ?? ""));
		return Convert.ToHexString(hash).ToLowerInvariant();
	}

	private static string NormalizeSerial(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		StringBuilder sb = new StringBuilder(s.Length);
		foreach (char ch in s)
		{
			if (!char.IsControl(ch) && !char.IsWhiteSpace(ch))
			{
				sb.Append(char.ToUpperInvariant(ch));
			}
		}
		string cleaned = sb.ToString().Trim('.', '-', '_');
		if (cleaned.Length == 0 || cleaned == "NONE" || cleaned == "NULL" || cleaned == "DEFAULT")
		{
			return "";
		}
		bool allZero = true;
		for (int i = 0; i < cleaned.Length; i++)
		{
			if (cleaned[i] != '0')
			{
				allZero = false;
				break;
			}
		}
		return allZero ? "" : cleaned;
	}

	private static string ReadMachineGuid()
	{
		try
		{
			using RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey key = hklm.OpenSubKey("SOFTWARE\\Microsoft\\Cryptography", writable: false);
			return (key?.GetValue("MachineGuid") as string)?.Trim() ?? "";
		}
		catch (Exception)
		{
			return "";
		}
	}

	private static string ReadVolumeSerial(string root)
	{
		try
		{
			string drive = Path.GetPathRoot(Path.GetFullPath(root));
			if (string.IsNullOrEmpty(drive))
			{
				return "";
			}
			if (!drive.EndsWith("\\", StringComparison.Ordinal))
			{
				drive += "\\";
			}
			if (GetVolumeInformationW(drive, null, 0u, out uint serial, out _, out _, null, 0u))
			{
				return serial.ToString("X8", CultureInfo.InvariantCulture);
			}
		}
		catch (Exception)
		{
		}
		return "";
	}

	private struct StorageInfo
	{
		public bool Ok;

		public int BusType;

		public string Serial;

		public string Model;

		public bool Removable;
	}

	private static StorageInfo ReadStorageInfo(string root)
	{
		StorageInfo res = default;
		try
		{
			string pathRoot = Path.GetPathRoot(Path.GetFullPath(root))?.TrimEnd('\\') ?? "";
			if (pathRoot.Length != 2 || pathRoot[1] != ':')
			{
				return res;
			}
			nint handle = CreateFileW("\\\\.\\" + pathRoot, 0u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
			if (handle == IntPtr.Zero || handle == new nint(-1))
			{
				return res;
			}
			try
			{
				byte[] query = new byte[12];
				byte[] buf = new byte[4096];
				if (!DeviceIoControl(handle, 0x002D1400u, query, 12u, buf, (uint)buf.Length, out uint got, IntPtr.Zero) || got < 32)
				{
					return res;
				}
				bool removable = buf[10] != 0;
				uint vendorOff = BitConverter.ToUInt32(buf, 12);
				uint productOff = BitConverter.ToUInt32(buf, 16);
				uint serialOff = BitConverter.ToUInt32(buf, 24);
				int bus = BitConverter.ToInt32(buf, 28);
				string vendor = ReadAsciiZ(buf, (int)got, vendorOff);
				string product = ReadAsciiZ(buf, (int)got, productOff);
				string serial = ReadAsciiZ(buf, (int)got, serialOff);
				string model = (vendor.Length > 0 && product.Length > 0) ? (vendor + " " + product) : (vendor + product);
				res.Ok = true;
				res.BusType = bus;
				res.Removable = removable;
				res.Serial = serial;
				res.Model = model;
				return res;
			}
			finally
			{
				CloseHandle(handle);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("SharedLicense.StorageInfo", ex);
			return res;
		}
	}

	private static string ReadAsciiZ(byte[] buf, int len, uint off)
	{
		if (off == 0 || off >= (uint)len)
		{
			return "";
		}
		int start = (int)off;
		int end = Array.IndexOf<byte>(buf, 0, start, len - start);
		int count = (end >= 0) ? (end - start) : (len - start);
		return Encoding.ASCII.GetString(buf, start, count).Trim();
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint CreateFileW(string lpFileName, uint dwDesiredAccess, uint dwShareMode, nint lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, nint hTemplateFile);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(nint hDevice, uint dwIoControlCode, byte[] lpInBuffer, uint nInBufferSize, byte[] lpOutBuffer, uint nOutBufferSize, out uint lpBytesReturned, nint lpOverlapped);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool CloseHandle(nint hObject);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool GetVolumeInformationW(string lpRootPathName, StringBuilder lpVolumeNameBuffer, uint nVolumeNameSize, out uint lpVolumeSerialNumber, out uint lpMaximumComponentLength, out uint lpFileSystemFlags, StringBuilder lpFileSystemNameBuffer, uint nFileSystemNameSize);

	private static byte[] FromBase64Url(string s)
	{
		string t = (s ?? "").Trim().Replace('-', '+').Replace('_', '/');
		int mod = t.Length % 4;
		if (mod == 2)
		{
			t += "==";
		}
		else if (mod == 3)
		{
			t += "=";
		}
		else if (mod == 1)
		{
			throw new FormatException("Invalid base64url length");
		}
		return Convert.FromBase64String(t);
	}

	public static (bool Ok, SharedLicenseInfo Info, string Error) VerifyKey(string key, string devId)
	{
		string cleaned = StripWhitespace(key);
		if (!cleaned.StartsWith(KeyPrefix, StringComparison.Ordinal) || !cleaned.Contains('.'))
		{
			return (false, null, "Key không đúng định dạng (phải bắt đầu bằng CA05-...)");
		}
		string rest = cleaned.Substring(KeyPrefix.Length);
		int dot = rest.IndexOf('.');
		if (dot <= 0 || dot >= rest.Length - 1)
		{
			return (false, null, "Key không đúng định dạng");
		}
		string bodyB64 = rest.Substring(0, dot);
		string sigB64 = rest.Substring(dot + 1);
		byte[] payload;
		byte[] sig;
		try
		{
			payload = FromBase64Url(bodyB64);
			sig = FromBase64Url(sigB64);
		}
		catch (Exception)
		{
			return (false, null, "Key không đúng định dạng mã hóa");
		}
		byte[] pubKey = Convert.FromBase64String(PublicKeyB64);
		if (!Ed25519Verify.Verify(pubKey, payload, sig))
		{
			return (false, null, "Key không hợp lệ (sai chữ ký số)");
		}
		SharedLicenseInfo info;
		try
		{
			using JsonDocument doc = JsonDocument.Parse(payload);
			JsonElement root = doc.RootElement;
			info = new SharedLicenseInfo
			{
				Version = root.TryGetProperty("v", out var vEl) && vEl.ValueKind == JsonValueKind.Number ? vEl.GetInt32() : 1,
				DeviceId = root.TryGetProperty("dev", out var dEl) ? (dEl.GetString() ?? "") : "",
				Unit = root.TryGetProperty("unit", out var uEl) ? (uEl.GetString() ?? "") : "",
				Expires = root.TryGetProperty("exp", out var eEl) ? (eEl.GetString() ?? "") : "",
				IssuedAt = root.TryGetProperty("iat", out var iEl) ? (iEl.GetString() ?? "") : "",
				KeyId = root.TryGetProperty("id", out var kEl) ? (kEl.GetString() ?? "") : ""
			};
		}
		catch (Exception)
		{
			return (false, null, "Nội dung key bị hỏng");
		}
		if (!string.Equals(info.DeviceId, devId, StringComparison.Ordinal))
		{
			return (false, null, "Key này cấp cho thiết bị " + info.DeviceId + ", không phải " + devId);
		}
		if (!string.IsNullOrWhiteSpace(info.Expires))
		{
			if (!DateTime.TryParseExact(info.Expires.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime expDate))
			{
				return (false, null, "Key có hạn dùng không hợp lệ");
			}
			if (DateTime.Today > expDate.Date)
			{
				return (false, null, "Key đã hết hạn ngày " + expDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
			}
		}
		return (true, info, "");
	}

	private static string StripWhitespace(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		StringBuilder sb = new StringBuilder(s.Length);
		foreach (char ch in s)
		{
			if (!char.IsWhiteSpace(ch))
			{
				sb.Append(ch);
			}
		}
		return sb.ToString();
	}

	public static string LoadSavedKey()
	{
		string portableDir = AppPaths.PortableData;
		string[] candidates = string.IsNullOrEmpty(portableDir)
			? new string[2] { PortableConfigKeyPath, PrimaryKeyPath }
			: new string[3] { Path.Combine(portableDir, "license.key"), PortableConfigKeyPath, PrimaryKeyPath };
		foreach (string path in candidates)
		{
			try
			{
				if (File.Exists(path))
				{
					string content = StripWhitespace(File.ReadAllText(path, Encoding.UTF8));
					if (content.Length > 0)
					{
						return content;
					}
				}
			}
			catch (Exception)
			{
			}
		}
		return "";
	}

	public static void SaveKey(string key)
	{
		string normalized = StripWhitespace(key) + "\n";
		string primaryDir = Path.GetDirectoryName(PrimaryKeyPath);
		if (!string.IsNullOrEmpty(primaryDir))
		{
			Directory.CreateDirectory(primaryDir);
		}
		File.WriteAllText(PrimaryKeyPath, normalized, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		try
		{
			string portableDir = AppPaths.PortableData;
			if (!string.IsNullOrEmpty(portableDir))
			{
				Directory.CreateDirectory(portableDir);
				File.WriteAllText(Path.Combine(portableDir, "license.key"), normalized, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			}
			string cfgDir = Path.GetDirectoryName(PortableConfigKeyPath);
			if (!string.IsNullOrEmpty(cfgDir) && (!string.IsNullOrEmpty(portableDir) || Directory.Exists(cfgDir)))
			{
				Directory.CreateDirectory(cfgDir);
				File.WriteAllText(PortableConfigKeyPath, normalized, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			}
		}
		catch (Exception)
		{
		}
	}

	public static void SetCurrent(SharedLicenseInfo info, string devId)
	{
		_currentInfo = info;
		_currentDev = devId;
	}

	public static (bool Ok, SharedLicenseInfo Info, string DeviceId, string DeviceDesc, string Reason) Check()
	{
		var (devId, desc) = GetDeviceId();
		string key = LoadSavedKey();
		if (string.IsNullOrEmpty(key))
		{
			return (false, null, devId, desc, "Chưa nhập key bản quyền cho thiết bị này");
		}
		var (ok, info, err) = VerifyKey(key, devId);
		if (ok)
		{
			SetCurrent(info, devId);
			return (true, info, devId, desc, "");
		}
		return (false, null, devId, desc, err);
	}

	public static string Describe(SharedLicenseInfo info)
	{
		if (info == null)
		{
			return "";
		}
		string unit = string.IsNullOrWhiteSpace(info.Unit) ? "Đã kích hoạt" : info.Unit.Trim();
		string han = "vĩnh viễn";
		if (!string.IsNullOrWhiteSpace(info.Expires) && DateTime.TryParseExact(info.Expires.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt))
		{
			han = dt.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
		}
		return unit + " • hạn dùng: " + han;
	}

	private static class Ed25519Verify
	{
		private static readonly BigInteger P = (BigInteger.One << 255) - 19;

		private static readonly BigInteger L = (BigInteger.One << 252) + BigInteger.Parse("27742317777372353535851937790883648493", CultureInfo.InvariantCulture);

		private static readonly BigInteger D = Mod(-BigInteger.Parse("121665", CultureInfo.InvariantCulture) * ModInverse(BigInteger.Parse("121666", CultureInfo.InvariantCulture), P), P);

		private static readonly BigInteger I = BigInteger.ModPow(2, (P - 1) / 4, P);

		private static readonly BigInteger Bx;

		private static readonly BigInteger By;

		static Ed25519Verify()
		{
			By = Mod(4 * ModInverse(5, P), P);
			Bx = RecoverX(By, 0);
		}

		private struct Point
		{
			public BigInteger X;
			public BigInteger Y;
			public BigInteger Z;
			public BigInteger T;
		}

		private static BigInteger Mod(BigInteger x, BigInteger m)
		{
			BigInteger r = x % m;
			return (r < 0) ? (r + m) : r;
		}

		private static BigInteger ModInverse(BigInteger a, BigInteger m)
		{
			return BigInteger.ModPow(Mod(a, m), m - 2, m);
		}

		private static BigInteger RecoverX(BigInteger y, int sign)
		{
			BigInteger y2 = Mod(y * y, P);
			BigInteger x2 = Mod((y2 - 1) * ModInverse(D * y2 + 1, P), P);
			if (x2 == 0)
			{
				if (sign != 0)
				{
					throw new ArgumentException("Invalid point");
				}
				return 0;
			}
			BigInteger x = BigInteger.ModPow(x2, (P + 3) / 8, P);
			if (Mod(x * x - x2, P) != 0)
			{
				x = Mod(x * I, P);
			}
			if (Mod(x * x - x2, P) != 0)
			{
				throw new ArgumentException("No square root");
			}
			if ((int)(x & 1) != sign)
			{
				x = P - x;
			}
			return x;
		}

		private static Point Identity()
		{
			return new Point { X = 0, Y = 1, Z = 1, T = 0 };
		}

		private static Point FromAffine(BigInteger x, BigInteger y)
		{
			return new Point { X = x, Y = y, Z = 1, T = Mod(x * y, P) };
		}

		private static Point DecodePoint(byte[] b)
		{
			if (b == null || b.Length != 32)
			{
				throw new ArgumentException("Invalid point length");
			}
			byte[] copy = (byte[])b.Clone();
			int sign = (copy[31] >> 7) & 1;
			copy[31] &= 0x7F;
			BigInteger y = new BigInteger(copy, isUnsigned: true, isBigEndian: false);
			if (y >= P)
			{
				throw new ArgumentException("Point y out of range");
			}
			BigInteger x = RecoverX(y, sign);
			return FromAffine(x, y);
		}

		private static Point Add(Point p1, Point p2)
		{
			BigInteger a = Mod((p1.Y - p1.X) * (p2.Y - p2.X), P);
			BigInteger b = Mod((p1.Y + p1.X) * (p2.Y + p2.X), P);
			BigInteger c = Mod(2 * p1.T * p2.T * D, P);
			BigInteger d = Mod(2 * p1.Z * p2.Z, P);
			BigInteger e = Mod(b - a, P);
			BigInteger f = Mod(d - c, P);
			BigInteger g = Mod(d + c, P);
			BigInteger h = Mod(b + a, P);
			return new Point
			{
				X = Mod(e * f, P),
				Y = Mod(g * h, P),
				Z = Mod(f * g, P),
				T = Mod(e * h, P)
			};
		}

		private static Point ScalarMult(Point p, BigInteger e)
		{
			Point res = Identity();
			Point cur = p;
			while (e > 0)
			{
				if ((e & 1) != 0)
				{
					res = Add(res, cur);
				}
				cur = Add(cur, cur);
				e >>= 1;
			}
			return res;
		}

		private static byte[] EncodePoint(Point pt)
		{
			BigInteger zi = ModInverse(pt.Z, P);
			BigInteger x = Mod(pt.X * zi, P);
			BigInteger y = Mod(pt.Y * zi, P);
			byte[] b = y.ToByteArray(isUnsigned: true, isBigEndian: false);
			byte[] outB = new byte[32];
			Array.Copy(b, outB, Math.Min(b.Length, 32));
			if ((x & 1) != 0)
			{
				outB[31] |= 0x80;
			}
			return outB;
		}

		public static bool Verify(byte[] publicKey, byte[] message, byte[] signature)
		{
			if (publicKey == null || publicKey.Length != 32 || signature == null || signature.Length != 64 || message == null)
			{
				return false;
			}
			try
			{
				Point a = DecodePoint(publicKey);
				byte[] rBytes = new byte[32];
				byte[] sBytes = new byte[32];
				Array.Copy(signature, 0, rBytes, 0, 32);
				Array.Copy(signature, 32, sBytes, 0, 32);
				Point r = DecodePoint(rBytes);
				BigInteger s = new BigInteger(sBytes, isUnsigned: true, isBigEndian: false);
				if (s >= L)
				{
					return false;
				}
				byte[] hInput = new byte[64 + message.Length];
				Array.Copy(rBytes, 0, hInput, 0, 32);
				Array.Copy(publicKey, 0, hInput, 32, 32);
				Array.Copy(message, 0, hInput, 64, message.Length);
				byte[] hDigest = SHA512.HashData(hInput);
				BigInteger h = Mod(new BigInteger(hDigest, isUnsigned: true, isBigEndian: false), L);
				Point sB = ScalarMult(FromAffine(Bx, By), s);
				Point hA = ScalarMult(a, h);
				Point rhs = Add(r, hA);
				byte[] encL = EncodePoint(sB);
				byte[] encR = EncodePoint(rhs);
				return CryptographicOperations.FixedTimeEquals(encL, encR);
			}
			catch
			{
				return false;
			}
		}
	}
}
