using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace SysInfoWpf.Services;

public static class SecureDirs
{
	private static readonly SecurityIdentifier AdminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);

	private static readonly SecurityIdentifier SystemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);

	private static readonly SecurityIdentifier TrustedInstallerSid = new SecurityIdentifier("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");

	private static readonly Lazy<SecurityIdentifier> UnsplitAdminUser = new Lazy<SecurityIdentifier>(LoadUnsplitAdminUser);

	private static readonly ConcurrentDictionary<string, bool> Hardened = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

	private const int WriteMask = 1343029590;

	private static byte[] _key;

	private static readonly object KeyGate = new object();

	public static bool IsTrustedSid(SecurityIdentifier sid)
	{
		if (sid != null)
		{
			if (!sid.Equals(AdminsSid) && !sid.Equals(SystemSid) && !sid.Equals(TrustedInstallerSid))
			{
				return sid.Equals(UnsplitAdminUser.Value);
			}
			return true;
		}
		return false;
	}

	public static DirectorySecurity AdminOnlySecurity()
	{
		DirectorySecurity directorySecurity = new DirectorySecurity();
		directorySecurity.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		directorySecurity.SetOwner(AdminsSid);
		SecurityIdentifier[] array = new SecurityIdentifier[2] { AdminsSid, SystemSid };
		foreach (SecurityIdentifier identity in array)
		{
			directorySecurity.AddAccessRule(new FileSystemAccessRule(identity, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
		}
		return directorySecurity;
	}

	public static bool IsTrustedContainer(FileSystemSecurity sec)
	{
		if (sec == null || !IsTrustedSid(sec.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier))
		{
			return false;
		}
		foreach (FileSystemAccessRule accessRule in sec.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
		{
			if (accessRule.AccessControlType == AccessControlType.Allow && (accessRule.PropagationFlags & PropagationFlags.InheritOnly) == 0 && !IsTrustedSid(accessRule.IdentityReference as SecurityIdentifier) && (accessRule.FileSystemRights & (FileSystemRights)0x100D0040) != 0)
			{
				return false;
			}
		}
		return true;
	}

	private static bool IsTrustedContainer(string path)
	{
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(path);
			return directoryInfo.Exists && (directoryInfo.Attributes & FileAttributes.ReparsePoint) == 0 && IsTrustedContainer(directoryInfo.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner));
		}
		catch (Exception ex)
		{
			Diag.Silent("SecureDirs.IsTrustedContainer", ex);
			return false;
		}
	}

	public static bool IsAdminOnly(FileSystemSecurity sec)
	{
		if (sec == null || !IsTrustedSid(sec.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier))
		{
			return false;
		}
		foreach (FileSystemAccessRule accessRule in sec.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
		{
			if (accessRule.AccessControlType == AccessControlType.Allow && !IsTrustedSid(accessRule.IdentityReference as SecurityIdentifier) && (accessRule.FileSystemRights & (FileSystemRights)0x500D0156) != 0)
			{
				return false;
			}
		}
		return true;
	}

	public static bool IsAdminOnlyDir(string path)
	{
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(path);
			return directoryInfo.Exists && (directoryInfo.Attributes & FileAttributes.ReparsePoint) == 0 && IsAdminOnly(directoryInfo.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner));
		}
		catch (Exception ex)
		{
			Diag.Silent("SecureDirs.IsAdminOnlyDir", ex);
			return false;
		}
	}

	public static string Ensure(string name)
	{
		string text = AppPaths.Common;
		if (!Path.IsPathRooted(text))
		{
			text = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\", "ProgramData", "CA05");
		}
		if (!EnsureRoot(text))
		{
			return null;
		}
		return EnsureDir(Path.Combine(text, name), AdminOnlySecurity());
	}

	public static string EnsureDir(string path, DirectorySecurity sec)
	{
		try
		{
			if (!ElevationService.IsElevated)
			{
				return null;
			}
			if (Hardened.ContainsKey(path) && IsAdminOnlyDir(path))
			{
				return path;
			}
			DirectoryInfo directoryInfo = new DirectoryInfo(path);
			if (directoryInfo.Exists)
			{
				if ((directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
				{
					Directory.Delete(path, recursive: false);
				}
				else if (!IsTrustedSid(directoryInfo.GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier))
				{
					Diag.Log("SecureDirs", "Warn", "Thư mục " + path + " do tài khoản khác tạo sẵn - dọn và tạo lại.");
					try
					{
						Directory.Delete(path, recursive: true);
					}
					catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
					{
						Directory.Move(path, path + ".untrusted-" + Guid.NewGuid().ToString("N").Substring(0, 8));
					}
				}
				else
				{
					directoryInfo.SetAccessControl(sec);
					PurgeUntrusted(path);
				}
			}
			if (!Directory.Exists(path))
			{
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				sec.CreateDirectory(path);
			}
			if (!IsAdminOnlyDir(path))
			{
				Diag.Log("SecureDirs", "Warn", "Không khoá được quyền thư mục " + path + " - không dùng.");
				return null;
			}
			Hardened[path] = true;
			return path;
		}
		catch (Exception ex2)
		{
			Diag.Log("SecureDirs", "Warn", "Không chuẩn bị được thư mục an toàn " + path + ": " + Diag.Reason(ex2), ex2);
			return null;
		}
	}

	private static bool EnsureRoot(string root)
	{
		try
		{
			if (!ElevationService.IsElevated)
			{
				return false;
			}
			Directory.CreateDirectory(root);
			if (IsTrustedContainer(root))
			{
				return true;
			}
			DirectoryInfo directoryInfo = new DirectoryInfo(root);
			if ((directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
			{
				Diag.Log("SecureDirs", "Warn", root + " là liên kết - không dùng.");
				return false;
			}
			DirectorySecurity directorySecurity = new DirectorySecurity();
			directorySecurity.SetOwner(AdminsSid);
			directorySecurity.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
			directoryInfo.SetAccessControl(directorySecurity);
			bool flag = IsTrustedContainer(root);
			Diag.Log("SecureDirs", flag ? "Info" : "Warn", (flag ? "Đã sửa quyền " : "Không sửa được quyền ") + root);
			return flag;
		}
		catch (Exception ex)
		{
			Diag.Log("SecureDirs", "Warn", "Không kiểm được quyền " + root + ": " + Diag.Reason(ex), ex);
			return false;
		}
	}

	private static void PurgeUntrusted(string dir)
	{
		foreach (FileSystemInfo item in new DirectoryInfo(dir).EnumerateFileSystemInfos())
		{
			try
			{
				bool flag = (item.Attributes & FileAttributes.Directory) != 0;
				bool flag2 = (item.Attributes & FileAttributes.ReparsePoint) != 0;
				FileSystemSecurity fileSystemSecurity;
				if (flag2)
				{
					fileSystemSecurity = null;
				}
				else
				{
					fileSystemSecurity = (flag ? ((FileSystemSecurity)((DirectoryInfo)item).GetAccessControl(AccessControlSections.Owner)) : ((FileSystemSecurity)((FileInfo)item).GetAccessControl(AccessControlSections.Owner)));
				}
				if (flag2 || !IsTrustedSid(fileSystemSecurity.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier))
				{
					Diag.Log("SecureDirs", "Warn", "Xoá mục lạ trong thư mục được bảo vệ: " + item.FullName);
					if (flag)
					{
						Directory.Delete(item.FullName, !flag2);
						continue;
					}
					File.SetAttributes(item.FullName, FileAttributes.Normal);
					File.Delete(item.FullName);
				}
				else if (flag)
				{
					PurgeUntrusted(item.FullName);
				}
			}
			catch (Exception ex)
			{
				Diag.Log("SecureDirs", "Warn", "Không xoá được mục lạ " + item.FullName + ": " + Diag.Reason(ex), ex);
				throw;
			}
		}
	}

	public static byte[] StateKey()
	{
		lock (KeyGate)
		{
			if (_key != null)
			{
				return _key;
			}
			try
			{
				string text = Ensure("keys");
				if (text == null)
				{
					return null;
				}
				string path = Path.Combine(text, "state.key");
				if (!File.Exists(path))
				{
					byte[] bytes = RandomNumberGenerator.GetBytes(32);
					try
					{
						using FileStream fileStream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
						fileStream.Write(bytes, 0, bytes.Length);
						fileStream.Flush(flushToDisk: true);
					}
					catch (IOException) when (File.Exists(path))
					{
					}
				}
				byte[] array = File.ReadAllBytes(path);
				return (array.Length != 32) ? null : (_key = array);
			}
			catch (Exception ex2)
			{
				Diag.Log("SecureDirs", "Warn", "Không đọc được khoá máy: " + Diag.Reason(ex2), ex2);
				return null;
			}
		}
	}

	public static byte[] DerivedKey(string purpose)
	{
		byte[] array = StateKey();
		if (array != null)
		{
			return HMACSHA256.HashData(array, Encoding.UTF8.GetBytes(purpose));
		}
		return null;
	}

	public static string MacPath(string path)
	{
		return path + ".mac";
	}

	public static string ComputeMac(byte[] key, Stream s)
	{
		return Convert.ToHexString(HMACSHA256.HashData(key, s));
	}

	public static void WriteMac(string contentPath, string forPath, byte[] key = null)
	{
		using FileStream content = new FileStream(contentPath, FileMode.Open, FileAccess.Read, FileShare.Read);
		WriteMac(content, forPath, key);
	}

	public static void WriteMac(Stream content, string forPath, byte[] key = null)
	{
		if (key == null)
		{
			key = StateKey() ?? throw new UnauthorizedAccessException("No machine state key (not elevated?).");
		}
		string s = ComputeMac(key, content);
		using FileStream fileStream = new FileStream(MacPath(forPath), FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
		byte[] bytes = Encoding.ASCII.GetBytes(s);
		fileStream.Write(bytes, 0, bytes.Length);
		fileStream.Flush(flushToDisk: true);
	}

	public static bool VerifyMac(string path, byte[] key = null)
	{
		try
		{
			if (key == null)
			{
				key = StateKey();
			}
			string path2 = MacPath(path);
			if (key == null || !File.Exists(path) || !File.Exists(path2))
			{
				return false;
			}
			byte[] array = Convert.FromHexString(File.ReadAllText(path2, Encoding.ASCII).Trim());
			byte[] array2;
			using (FileStream source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				array2 = HMACSHA256.HashData(key, source);
			}
			return CryptographicOperations.FixedTimeEquals(array, array2);
		}
		catch (Exception ex)
		{
			Diag.Silent("SecureDirs.VerifyMac", ex);
			return false;
		}
	}

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool OpenProcessToken(nint process, uint access, out nint token);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool GetTokenInformation(nint token, int infoClass, out int info, int length, out int returned);

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentProcess();

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint h);

	private static SecurityIdentifier LoadUnsplitAdminUser()
	{
		nint token = IntPtr.Zero;
		try
		{
			if (!ElevationService.IsElevated)
			{
				return null;
			}
			if (!OpenProcessToken(GetCurrentProcess(), 8u, out token))
			{
				return null;
			}
			if (!GetTokenInformation(token, 18, out var info, 4, out var _) || info != 1)
			{
				return null;
			}
			using WindowsIdentity windowsIdentity = WindowsIdentity.GetCurrent();
			return windowsIdentity.User;
		}
		catch (Exception ex)
		{
			Diag.Silent("SecureDirs.TokenElevationType", ex);
			return null;
		}
		finally
		{
			if (token != IntPtr.Zero)
			{
				CloseHandle(token);
			}
		}
	}
}
