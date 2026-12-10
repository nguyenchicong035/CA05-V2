using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SysInfoWpf.Services;

public static class AppLockService
{
	public const int MinPasswordLength = 6;

	private const int LockAfterFails = 5;

	private const int LockBaseSeconds = 30;

	private const int LockMaxSeconds = 900;

	private sealed class LockState
	{
		public string Salt { get; set; } = "";

		public string Hash { get; set; } = "";

		public string Dev { get; set; } = "";

		public int Fails { get; set; }

		public long LockedUntil { get; set; }

		public bool Disabled { get; set; }
	}

	public enum LockStatus
	{
		Setup,
		OtherDevice,
		Login
	}

	private static string StorePath
	{
		get
		{
			string portableDir = AppPaths.PortableData;
			if (!string.IsNullOrEmpty(portableDir))
			{
				return Path.Combine(portableDir, "applock.json");
			}
			return Path.Combine(AppPaths.Common, "applock.json");
		}
	}

	private static LockState Load()
	{
		try
		{
			string p = StorePath;
			if (!File.Exists(p))
			{
				return new LockState();
			}
			string json = File.ReadAllText(p, Encoding.UTF8);
			return JsonSerializer.Deserialize<LockState>(json) ?? new LockState();
		}
		catch (Exception)
		{
			return new LockState();
		}
	}

	private static void Save(LockState state)
	{
		try
		{
			string p = StorePath;
			string dir = Path.GetDirectoryName(p);
			if (!string.IsNullOrEmpty(dir))
			{
				Directory.CreateDirectory(dir);
			}
			string json = JsonSerializer.Serialize(state);
			File.WriteAllText(p, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		}
		catch (Exception ex)
		{
			Diag.Silent("AppLock.Save", ex);
		}
	}

	private static string CurrentDevice()
	{
		try
		{
			return SharedLicenseService.GetDeviceId().Id ?? "";
		}
		catch (Exception)
		{
			return "";
		}
	}

	private static byte[] HashPassword(string pw, byte[] salt, string devId)
	{
		byte[] material = Encoding.UTF8.GetBytes((pw ?? "") + "\x1f" + (devId ?? ""));
		return Rfc2898DeriveBytes.Pbkdf2(material, salt, 100000, HashAlgorithmName.SHA256, 32);
	}

	public static bool IsLoginRequiredOnStartup()
	{
		LockState d = Load();
		return !d.Disabled;
	}

	public static void SetLoginEnabled(bool enabled)
	{
		LockState d = Load();
		d.Disabled = !enabled;
		Save(d);
	}

	public static bool IsConfigured()
	{
		LockState d = Load();
		return !string.IsNullOrEmpty(d.Hash) && !string.IsNullOrEmpty(d.Salt);
	}

	public static LockStatus GetStatus()
	{
		LockState d = Load();
		if (string.IsNullOrEmpty(d.Hash) || string.IsNullOrEmpty(d.Salt))
		{
			return LockStatus.Setup;
		}
		if (!string.Equals(d.Dev, CurrentDevice(), StringComparison.Ordinal))
		{
			return LockStatus.OtherDevice;
		}
		return LockStatus.Login;
	}

	public static void SetPassword(string pw)
	{
		byte[] salt = RandomNumberGenerator.GetBytes(16);
		string dev = CurrentDevice();
		byte[] hash = HashPassword(pw, salt, dev);
		Save(new LockState
		{
			Salt = Convert.ToHexString(salt).ToLowerInvariant(),
			Hash = Convert.ToHexString(hash).ToLowerInvariant(),
			Dev = dev,
			Fails = 0,
			LockedUntil = 0,
			Disabled = false
		});
	}

	public static int LockedSeconds()
	{
		LockState d = Load();
		long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		long diff = d.LockedUntil - now;
		return (diff > 0) ? (int)Math.Min(int.MaxValue, diff) : 0;
	}

	public static bool Verify(string pw)
	{
		LockState d = Load();
		if (string.IsNullOrEmpty(d.Hash) || string.IsNullOrEmpty(d.Salt))
		{
			return false;
		}
		bool ok = false;
		try
		{
			byte[] salt = Convert.FromHexString(d.Salt);
			byte[] stored = Convert.FromHexString(d.Hash);
			byte[] actual = HashPassword(pw, salt, CurrentDevice());
			ok = stored.Length == actual.Length && CryptographicOperations.FixedTimeEquals(stored, actual);
		}
		catch (Exception)
		{
			ok = false;
		}
		if (ok)
		{
			d.Fails = 0;
			d.LockedUntil = 0;
		}
		else
		{
			d.Fails++;
			if (d.Fails >= LockAfterFails)
			{
				int shift = Math.Min(10, d.Fails - LockAfterFails);
				long wait = Math.Min(LockMaxSeconds, (long)LockBaseSeconds << shift);
				d.LockedUntil = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + wait;
			}
		}
		Save(d);
		return ok;
	}

	public static void Reset()
	{
		try
		{
			if (File.Exists(StorePath))
			{
				File.Delete(StorePath);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("AppLock.Reset", ex);
		}
	}
}
