using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace SysInfoWpf.Services.Partition;

public static class PagefileReboot
{
	public sealed class State
	{
		public string[] OriginalPagingFiles = new string[0];

		public string[] TemporaryPagingFiles = new string[0];

		public char From;

		public List<PartitionOperation> Queue = new List<PartitionOperation>();

		public DateTime At = DateTime.Now;
	}

	public const string ResumeArg = "--pagefile-resume";

	private const string MmKey = "SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management";

	private const string RunOnceKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce";

	private const string RunOnceName = "CA05PagefileResume";

	private static readonly JsonSerializerOptions Jopt = new JsonSerializerOptions
	{
		IncludeFields = true,
		WriteIndented = true
	};

	public static string StatePath => Path.Combine(FsEditLog.Dir, "PagefileResume.json");

	public static bool Pending => File.Exists(StatePath);

	public static (PartitionOperation Op, NativeDisk.ShrinkAnalysis A)? Detect(IList<PartitionOperation> ops)
	{
		char c = char.ToUpperInvariant(DiskPartitionManagerService.SystemLetter());
		foreach (PartitionOperation op in ops)
		{
			if ((op.Kind == OpKind.Resize || op.Kind == OpKind.Split) && op.NewSize > 0 && op.NewSize < op.OldSize && char.ToUpperInvariant(op.OldLetter) == c && NativeDisk.PagefileOn(c))
			{
				NativeDisk.ShrinkAnalysis shrinkAnalysis = NativeDisk.AnalyzeShrink(c, 4000);
				if (shrinkAnalysis != null && shrinkAnalysis.HardMin > 0 && shrinkAnalysis.HardBlocker.StartsWith("pagefile", StringComparison.Ordinal) && op.NewSize < shrinkAnalysis.HardMin)
				{
					return (op, shrinkAnalysis);
				}
			}
		}
		return null;
	}

	public static char PickTarget(char from, IEnumerable<(char Letter, string Fs, bool Fixed, long Free)> drives)
	{
		return (from d in drives
			where d.Fixed && char.ToUpperInvariant(d.Letter) != char.ToUpperInvariant(@from) && d.Fs == "NTFS" && d.Free >= 4294967296L
			orderby d.Free descending
			select char.ToUpperInvariant(d.Letter)).FirstOrDefault();
	}

	public static string[] TemporaryValue(char target)
	{
		if (target != '\0')
		{
			return new string[1] { target + ":\\pagefile.sys 0 0" };
		}
		return new string[0];
	}

	public static State Load()
	{
		try
		{
			return (File.Exists(StatePath) && FsEditLog.IsTrusted(StatePath)) ? JsonSerializer.Deserialize<State>(File.ReadAllText(StatePath), Jopt) : null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static char Schedule(IList<PartitionOperation> ops, char from, Action<string> log)
	{
		if (!OperatingSystem.IsWindows())
		{
			throw new PlatformNotSupportedException();
		}
		List<(char, string, bool, long)> drives = (from d in DriveInfo.GetDrives().Where((DriveInfo d) =>
			{
				try
				{
					return d.IsReady;
				}
				catch (Exception)
				{
					return false;
				}
			})
			select (d.Name[0], SafeFs(d), d.DriveType == DriveType.Fixed, SafeFree(d))).ToList();
		char c = PickTarget(from, drives);
		string[] array;
		using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management", writable: true))
		{
			if (registryKey == null)
			{
				throw new InvalidOperationException("Không mở được cài đặt bộ nhớ ảo của Windows.");
			}
			array = (registryKey.GetValue("PagingFiles") as string[]) ?? new string[0];
			State state = new State
			{
				OriginalPagingFiles = array,
				TemporaryPagingFiles = TemporaryValue(c),
				From = char.ToUpperInvariant(from),
				Queue = ops.ToList()
			};
			if (FsEditLog.SecureDir() == null)
			{
				throw new UnauthorizedAccessException(LanguageManager.IsEnglish ? "Could not lock the partition state folder to Administrators." : "Không khoá được quyền thư mục trạng thái chia ổ cho Administrators.");
			}
			byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(state, Jopt));
			using (MemoryStream content = new MemoryStream(bytes, writable: false))
			{
				SecureDirs.WriteMac(content, StatePath);
			}
			File.WriteAllBytes(StatePath, bytes);
			try
			{
				registryKey.SetValue("PagingFiles", state.TemporaryPagingFiles, RegistryValueKind.MultiString);
				using RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce");
				registryKey2.SetValue("CA05PagefileResume", "\"" + Environment.ProcessPath + "\" --pagefile-resume", RegistryValueKind.String);
			}
			catch (Exception)
			{
				try
				{
					registryKey.SetValue("PagingFiles", array, RegistryValueKind.MultiString);
				}
				catch (Exception ex2)
				{
					Diag.Silent("PagefileReboot.Catch", ex2);
				}
				try
				{
					File.Delete(StatePath);
				}
				catch (Exception ex3)
				{
					Diag.Silent("PagefileReboot.Catch", ex3);
				}
				throw;
			}
		}
		PartitionLog.Line("PAGEFILE: tạm chuyển pagefile " + from + ": → " + ((c != '\0') ? (c + ":") : "(không dùng)") + " · cũ = " + string.Join(" | ", array) + " · " + ops.Count + " thao tác chờ chạy sau khởi động lại");
		log?.Invoke("✓ Đã đặt pagefile tạm " + ((c != '\0') ? ("sang ổ " + c + ":") : "tắt") + " - khởi động lại để chạy tiếp.");
		return c;
	}

	public static bool MovedAway(State st)
	{
		if (st != null)
		{
			return !InUse(st.From);
		}
		return false;
	}

	private static bool InUse(char letter)
	{
		if (!OperatingSystem.IsWindows())
		{
			return false;
		}
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management");
			string[] array = (registryKey?.GetValue("ExistingPageFiles") as string[]) ?? new string[0];
			for (int i = 0; i < array.Length; i++)
			{
				string text = array[i].Replace("\\??\\", "").Trim();
				if (text.Length > 1 && char.ToUpperInvariant(text[0]) == char.ToUpperInvariant(letter) && text[1] == ':')
				{
					return true;
				}
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("PagefileReboot.Catch", ex);
		}
		return false;
	}

	public static void DeleteStale(char letter, Action<string> log)
	{
		if (InUse(letter))
		{
			return;
		}
		string text = letter + ":\\pagefile.sys";
		try
		{
			if (File.Exists(text))
			{
				File.SetAttributes(text, FileAttributes.Normal);
				File.Delete(text);
				log?.Invoke("✓ Đã xóa pagefile.sys cũ trên " + letter + ":");
			}
		}
		catch (Exception ex)
		{
			log?.Invoke("⚠ Chưa xóa được " + text + ": " + ex.Message);
		}
	}

	public static void Restore(Action<string> log)
	{
		State state = Load();
		if (OperatingSystem.IsWindows())
		{
			try
			{
				if (state != null)
				{
					using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management", writable: true);
					registryKey?.SetValue("PagingFiles", state.OriginalPagingFiles ?? new string[0], RegistryValueKind.MultiString);
				}
			}
			catch (Exception ex)
			{
				log?.Invoke("⚠ Chưa trả lại được cài đặt pagefile: " + ex.Message + " - mở System Properties → Advanced → Performance → Virtual memory để đặt lại.");
				return;
			}
			try
			{
				using RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce", writable: true);
				registryKey2?.DeleteValue("CA05PagefileResume", throwOnMissingValue: false);
			}
			catch (Exception ex2)
			{
				Diag.Silent("PagefileReboot.Catch", ex2);
			}
		}
		try
		{
			File.Delete(StatePath);
			File.Delete(SecureDirs.MacPath(StatePath));
		}
		catch (Exception ex3)
		{
			Diag.Silent("PagefileReboot.Catch", ex3);
		}
		PartitionLog.Line("PAGEFILE: đã trả cài đặt pagefile như cũ");
		log?.Invoke("✓ Đã trả cài đặt pagefile như cũ (có hiệu lực từ lần khởi động lại tới).");
	}

	private static string SafeFs(DriveInfo d)
	{
		try
		{
			return d.DriveFormat;
		}
		catch (Exception)
		{
			return "";
		}
	}

	private static long SafeFree(DriveInfo d)
	{
		try
		{
			return d.AvailableFreeSpace;
		}
		catch (Exception)
		{
			return 0L;
		}
	}
}
