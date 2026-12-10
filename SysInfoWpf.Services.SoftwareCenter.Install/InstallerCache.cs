using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SysInfoWpf.Services.SoftwareCenter.Install;

public static class InstallerCache
{
	public sealed class PartialMeta
	{
		public string ETag { get; set; } = "";

		public string LastModified { get; set; } = "";

		public long Length { get; set; }
	}

	public const long DefaultLimitBytes = 10737418240L;

	private static readonly Regex Sha = new Regex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

	private static readonly string[] Exts = new string[3] { ".exe", ".msi", ".zip" };

	private static string Key(string sha256)
	{
		string text = (sha256 ?? "").Trim().ToLowerInvariant();
		if (!Sha.IsMatch(text))
		{
			return null;
		}
		return text;
	}

	public static string PathFor(string root, string sha256, string ext)
	{
		if (!string.IsNullOrEmpty(root))
		{
			string text = Key(sha256);
			if (text != null)
			{
				return Path.Combine(root, text + ext);
			}
		}
		return null;
	}

	public static string PartialFor(string root, string sha256)
	{
		if (!string.IsNullOrEmpty(root))
		{
			string text = Key(sha256);
			if (text != null)
			{
				return Path.Combine(root, "partial", text + ".part");
			}
		}
		return null;
	}

	public static bool TryCopyOut(string cached, string dest)
	{
		try
		{
			if (cached == null || !File.Exists(cached))
			{
				return false;
			}
			File.Copy(cached, dest, overwrite: false);
			File.SetLastWriteTimeUtc(cached, DateTime.UtcNow);
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static void Store(string cached, Stream verified, long limitBytes)
	{
		if (cached == null || verified == null)
		{
			return;
		}
		string text = cached + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(cached));
			long position = verified.Position;
			verified.Position = 0L;
			using (FileStream destination = new FileStream(text, FileMode.CreateNew, FileAccess.Write, FileShare.None))
			{
				verified.CopyTo(destination);
			}
			verified.Position = position;
			File.Move(text, cached, overwrite: true);
			Trim(Path.GetDirectoryName(cached), limitBytes);
		}
		catch (Exception)
		{
			try
			{
				File.Delete(text);
			}
			catch (Exception)
			{
			}
		}
	}

	public static void Delete(string path)
	{
		try
		{
			if (path != null)
			{
				File.Delete(path);
			}
		}
		catch (Exception)
		{
		}
	}

	public static bool Contains(string root, string sha256)
	{
		try
		{
			return Exts.Any((string e) =>
			{
				string text = PathFor(root, sha256, e);
				return text != null && File.Exists(text);
			});
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static bool TryUseShared(string sharedRoot, string sha256, string ext, string dest, bool allowWrite, Func<string, bool> verify, Action<string> log)
	{
		string text = PathFor(sharedRoot, sha256, ext);
		if (text == null || verify == null)
		{
			return false;
		}
		try
		{
			if (!File.Exists(text))
			{
				return false;
			}
			File.Copy(text, dest, overwrite: false);
		}
		catch (Exception ex)
		{
			log?.Invoke("shared cache copy failed: " + ex.GetType().Name);
			return false;
		}
		bool flag;
		try
		{
			flag = verify(dest);
		}
		catch (Exception ex2)
		{
			log?.Invoke("shared cache verify error: " + ex2.GetType().Name);
			flag = false;
		}
		if (flag)
		{
			log?.Invoke("shared cache hit: " + Path.GetFileName(text));
			return true;
		}
		log?.Invoke("shared cache rejected: " + Path.GetFileName(text));
		Delete(dest);
		if (allowWrite)
		{
			Delete(text);
		}
		return false;
	}

	public static void StoreShared(string sharedRoot, bool allowWrite, string sha256, string ext, Stream verified, long limitBytes = 0L)
	{
		if (!allowWrite)
		{
			return;
		}
		string text = PathFor(sharedRoot, sha256, ext);
		if (text == null)
		{
			return;
		}
		if (File.Exists(text))
		{
			try
			{
				File.SetLastWriteTimeUtc(text, DateTime.UtcNow);
				return;
			}
			catch (Exception)
			{
				return;
			}
		}
		Store(text, verified, (limitBytes > 0) ? limitBytes : long.MaxValue);
	}

	public static long SizeOf(string root)
	{
		try
		{
			if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
			{
				return 0L;
			}
			long num = (from f in new DirectoryInfo(root).GetFiles("*", SearchOption.TopDirectoryOnly)
				where Key(Path.GetFileNameWithoutExtension(f.Name)) != null
				select f).Sum((FileInfo f) => f.Length);
			string path = Path.Combine(root, "partial");
			if (Directory.Exists(path))
			{
				num += new DirectoryInfo(path).GetFiles().Sum((FileInfo f) => f.Length);
			}
			return num;
		}
		catch (Exception)
		{
			return 0L;
		}
	}

	public static int Clear(string root)
	{
		return DeleteWhere(root, (FileInfo _) => true);
	}

	public static int PurgeOlderThan(string root, TimeSpan age, DateTime nowUtc)
	{
		return DeleteWhere(root, (FileInfo f) => nowUtc - f.LastWriteTimeUtc > age);
	}

	private static int DeleteWhere(string root, Func<FileInfo, bool> pick)
	{
		int num = 0;
		try
		{
			if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
			{
				return 0;
			}
			foreach (FileInfo item in (from f in new DirectoryInfo(root).GetFiles("*", SearchOption.TopDirectoryOnly)
				where Key(Path.GetFileNameWithoutExtension(f.Name)) != null
				select f).ToList().Where(pick))
			{
				try
				{
					item.Delete();
					num++;
				}
				catch (Exception)
				{
				}
			}
			string text = Path.Combine(root, "partial");
			if (Directory.Exists(text))
			{
				num += DeletePartial(text, pick);
			}
		}
		catch (Exception)
		{
		}
		return num;
	}

	private static bool IsMetaFile(string name)
	{
		return name.IndexOf(".json", StringComparison.OrdinalIgnoreCase) >= 0;
	}

	private static int DeletePartial(string dir, Func<FileInfo, bool> pick)
	{
		int num = 0;
		foreach (IGrouping<string, FileInfo> item in from f in new DirectoryInfo(dir).GetFiles()
			where Key(f.Name.Split('.')[0]) != null
			group f by f.Name.Split('.')[0].ToLowerInvariant())
		{
			foreach (FileInfo item2 in item.Where((FileInfo f) => !IsMetaFile(f.Name) && pick(f)))
			{
				try
				{
					item2.Delete();
					num++;
				}
				catch (Exception)
				{
				}
			}
			if (item.Any((FileInfo f) => !IsMetaFile(f.Name) && File.Exists(f.FullName)))
			{
				continue;
			}
			foreach (FileInfo item3 in item.Where((FileInfo f) => IsMetaFile(f.Name) && pick(f)))
			{
				try
				{
					item3.Delete();
					num++;
				}
				catch (Exception)
				{
				}
			}
		}
		return num;
	}

	public static int Trim(string root, long limitBytes)
	{
		int num = 0;
		try
		{
			if (!Directory.Exists(root))
			{
				return 0;
			}
			List<FileInfo> list = (from f in new DirectoryInfo(root).GetFiles("*", SearchOption.TopDirectoryOnly)
				where Key(Path.GetFileNameWithoutExtension(f.Name)) != null
				orderby f.LastWriteTimeUtc
				select f).ToList();
			long num2 = list.Sum((FileInfo f) => f.Length);
			foreach (FileInfo item in list)
			{
				if (num2 > limitBytes)
				{
					try
					{
						long length = item.Length;
						item.Delete();
						num2 -= length;
						num++;
					}
					catch (Exception)
					{
					}
					continue;
				}
				break;
			}
		}
		catch (Exception)
		{
		}
		return num;
	}

	public static PartialMeta ReadMeta(string part)
	{
		try
		{
			return File.Exists(part + ".json") ? JsonSerializer.Deserialize<PartialMeta>(File.ReadAllText(part + ".json")) : null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static void WriteMeta(string part, PartialMeta m)
	{
		try
		{
			string text = part + ".json.tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(m));
			File.Move(text, part + ".json", overwrite: true);
		}
		catch (Exception)
		{
		}
	}

	public static void DropPartial(string part)
	{
		Delete(part);
		Delete(part + ".json");
	}
}
