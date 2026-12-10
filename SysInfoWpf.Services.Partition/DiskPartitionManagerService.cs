using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services.Partition;

public static class DiskPartitionManagerService
{
	private sealed class RawDiskDevice : IBlockDevice, IDisposable
	{
		private readonly SafeFileHandle _h;

		public long Length { get; }

		public bool WriteThrough => true;

		public RawDiskDevice(SafeFileHandle h, long length)
		{
			_h = h;
			Length = length;
		}

		public void Read(long o, byte[] b, int n)
		{
			if (!SetFilePointerEx(_h, o, out var _, 0u) || !ReadFile(_h, b, n, out var read, IntPtr.Zero) || read != n)
			{
				throw new IOException("Lỗi đọc tại byte " + o + " (mã " + Marshal.GetLastWin32Error() + ")");
			}
		}

		public void Write(long o, byte[] b, int n)
		{
			if (!SetFilePointerEx(_h, o, out var _, 0u) || !WriteFile(_h, b, n, out var written, IntPtr.Zero) || written != n)
			{
				throw new IOException("Lỗi ghi tại byte " + o + " (mã " + Marshal.GetLastWin32Error() + ")");
			}
		}

		public void Flush()
		{
			if (!FlushFileBuffers(_h))
			{
				throw new IOException("Lỗi đẩy dữ liệu xuống ổ (mã " + Marshal.GetLastWin32Error() + ")");
			}
		}

		public void Dispose()
		{
		}
	}

	public const string EspGuid = "{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}";

	public const string MsrGuid = "{e3c9e316-0b5c-4db8-817d-f92df00215ae}";

	public const string RecoveryGuid = "{de94bba4-06d1-4d40-a16a-bfd50179d6ac}";

	public const string BasicDataGuid = "{ebd0a0a2-b9e5-4433-87c0-68b6b72699c7}";

	private static bool? _compat;

	private const string PrefKey = "Software\\CA05\\Partition";

	private const uint FSCTL_LOCK_VOLUME = 589848u;

	private const uint FSCTL_DISMOUNT_VOLUME = 589856u;

	public static string LastReadInfo { get; private set; } = "";

	public static bool CompatRead
	{
		get
		{
			bool valueOrDefault = _compat == true;
			if (!_compat.HasValue)
			{
				valueOrDefault = LoadCompat();
				_compat = valueOrDefault;
				return valueOrDefault;
			}
			return valueOrDefault;
		}
		set
		{
			_compat = value;
			SaveCompat(value);
		}
	}

	public static bool NativeWrites
	{
		get
		{
			if (!CompatRead)
			{
				return Environment.GetEnvironmentVariable("HNQA_NATIVE_WRITE") != "0";
			}
			return false;
		}
	}

	public static (int Code, string Out, string Err) RunPs(string script, int timeoutMs = 600000)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		(int, string, string) result = ((Environment.GetEnvironmentVariable("HNQA_PS_SESSION") != "0") ? PsSession.TryRun(script, timeoutMs) : (((int, string, string)?)null)) ?? RunPsProcess(script, timeoutMs);
		string text = ((script.Length > 140) ? (script.Substring(0, 140) + "…") : script);
		PartitionLog.Line("  PS " + stopwatch.ElapsedMilliseconds + " ms · mã " + result.Item1 + " · " + text.Replace("\r", " ").Replace("\n", " ") + ((result.Item1 != 0) ? (" · LỖI: " + result.Item3) : ""));
		return result;
	}

	public static (int Code, string Out, string Err) RunPsProcess(string script, int timeoutMs)
	{
		string s = "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; try { " + script + " } catch { [Console]::Error.WriteLine($_.Exception.Message); exit 3 }";
		using Process process = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(s)))
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8
		});
		Task<string> task = process.StandardOutput.ReadToEndAsync();
		Task<string> task2 = process.StandardError.ReadToEndAsync();
		if (timeoutMs < 0)
		{
			process.WaitForExit();
		}
		else if (!process.WaitForExit(timeoutMs))
		{
			try
			{
				process.Kill();
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskPartitionManagerService.Catch", ex);
			}
			return (Code: -1, Out: "", Err: "Quá thời gian chờ Windows trả lời");
		}
		return (Code: process.ExitCode, Out: task.Result.Trim(), Err: task2.Result.Trim());
	}

	public static (string Id, long Size, int Sector, List<(long Offset, long Size, int Number)> Parts) DiskSnapshot(int disk)
	{
		if (OperatingSystem.IsWindows())
		{
			try
			{
				string text = NativeLayout.Identity(disk);
				(long, int)? tuple = NativeDisk.Geometry(disk);
				byte[] array = NativeDisk.Layout(disk);
				if (text != null && tuple.HasValue && array != null)
				{
					List<(long, long, int)> list = new List<(long, long, int)>();
					for (int i = 0; i < LayoutPatcher.Count(array); i++)
					{
						int num = BitConverter.ToInt32(array, 48 + i * 144 + 24);
						if (LayoutPatcher.Length(array, i) > 0 && num > 0)
						{
							list.Add((LayoutPatcher.Start(array, i), LayoutPatcher.Length(array, i), num));
						}
					}
					return (Id: text, Size: tuple.Value.Item1, Sector: tuple.Value.Item2, Parts: list);
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskPartitionManagerService.Catch", ex);
			}
		}
		return DiskSnapshotPs(disk);
	}

	private static (string Id, long Size, int Sector, List<(long Offset, long Size, int Number)> Parts) DiskSnapshotPs(int disk)
	{
		var (num, text, text2) = RunPs("$d = Get-Disk -Number " + disk + "; $p = @(Get-Partition -DiskNumber " + disk + " -ErrorAction SilentlyContinue | Select-Object Offset,Size,PartitionNumber); @{id=$d.UniqueId; s=$d.Size; l=$d.LogicalSectorSize; parts=$p} | ConvertTo-Json -Depth 3 -Compress", 60000);
		if (num != 0 || text.Length == 0)
		{
			throw new InvalidOperationException("Không đọc lại được ổ " + disk + ": " + text2);
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(text);
		JsonElement rootElement = jsonDocument.RootElement;
		List<(long, long, int)> list = new List<(long, long, int)>();
		foreach (JsonElement item in Arr(rootElement, "parts"))
		{
			list.Add((Long(item, "Offset"), Long(item, "Size"), Int(item, "PartitionNumber")));
		}
		return (Id: Str(rootElement, "id"), Size: Long(rootElement, "s"), Sector: Math.Max(512, Int(rootElement, "l")), Parts: list);
	}

	private static bool LoadCompat()
	{
		if (!OperatingSystem.IsWindows())
		{
			return false;
		}
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\CA05\\Partition");
			return registryKey?.GetValue("CompatRead") is int num && num != 0;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static void SaveCompat(bool on)
	{
		if (!OperatingSystem.IsWindows())
		{
			return;
		}
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\CA05\\Partition");
			registryKey.SetValue("CompatRead", on ? 1 : 0, RegistryValueKind.DWord);
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionManagerService.Catch", ex);
		}
	}

	public static List<DiskLayout> ReadLayout()
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		if (OperatingSystem.IsWindows() && !CompatRead && Environment.GetEnvironmentVariable("HNQA_LAYOUT_PS") != "1")
		{
			try
			{
				Task<List<DiskLayout>> task = Task.Run(() => NativeLayout.Read());
				if (!task.Wait(TimeSpan.FromSeconds(12L)))
				{
					throw new TimeoutException("đọc IOCTL quá 12 s (có thiết bị lưu trữ không phản hồi)");
				}
				List<DiskLayout> result = task.Result;
				LastReadInfo = "IOCTL " + stopwatch.ElapsedMilliseconds + " ms · " + (LanguageManager.IsEnglish ? (result.Count + ((result.Count == 1) ? " drive" : " drives")) : (result.Count + " ổ"));
				PartitionLog.Line("⏱ Đọc bố cục ổ (IOCTL trực tiếp): " + stopwatch.ElapsedMilliseconds + " ms · " + result.Count + " ổ, " + result.Sum((DiskLayout d) => Enumerable.Count(d.Parts, (PartInfo x) => x.Kind != PartKind.Unallocated)) + " phân vùng");
				return result;
			}
			catch (Exception ex)
			{
				Exception ex2 = ((ex is AggregateException { InnerException: not null } ex3) ? ex3.InnerException : ex);
				PartitionLog.Line("⚠ Đọc bố cục bằng IOCTL không đầy đủ / lỗi (" + ex2.Message + ") → dùng PowerShell");
				stopwatch.Restart();
			}
		}
		List<DiskLayout> result2 = ReadLayoutPs();
		LastReadInfo = "PowerShell " + stopwatch.ElapsedMilliseconds + " ms";
		return result2;
	}

	public static List<DiskLayout> ReadLayoutPs()
	{
		var (num, text, text2) = RunPs("$d = @(Get-Disk | Select-Object Number,FriendlyName,Size,PartitionStyle,IsBoot,IsSystem,IsReadOnly,IsOffline,BusType,LogicalSectorSize,UniqueId); $p = @(Get-Partition -ErrorAction SilentlyContinue | Select-Object DiskNumber,PartitionNumber,Offset,Size,DriveLetter,GptType,MbrType,IsSystem,IsBoot,IsHidden,IsActive,AccessPaths); $v = @(Get-Volume -ErrorAction SilentlyContinue | Select-Object DriveLetter,FileSystem,FileSystemLabel,Size,SizeRemaining,Path); @{disks=$d;parts=$p;vols=$v} | ConvertTo-Json -Depth 4 -Compress", 60000);
		if (num != 0 || text.Length == 0)
		{
			throw new InvalidOperationException("Windows không trả về danh sách ổ đĩa: " + ((text2.Length > 0) ? text2 : ("mã " + num)));
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(text);
		JsonElement rootElement = jsonDocument.RootElement;
		List<DiskLayout> list = new List<DiskLayout>();
		foreach (JsonElement item in Arr(rootElement, "disks"))
		{
			DiskLayout diskLayout = new DiskLayout
			{
				Number = Int(item, "Number"),
				Model = Str(item, "FriendlyName"),
				Size = Long(item, "Size"),
				Style = StyleName(item),
				IsBoot = Bool(item, "IsBoot"),
				IsSystem = Bool(item, "IsSystem"),
				IsReadOnly = Bool(item, "IsReadOnly"),
				IsOffline = Bool(item, "IsOffline"),
				BusType = Str(item, "BusType"),
				SectorSize = Math.Max(512, Int(item, "LogicalSectorSize")),
				UniqueId = Str(item, "UniqueId")
			};
			if (OperatingSystem.IsWindows())
			{
				try
				{
					string text3 = NativeLayout.Identity(diskLayout.Number);
					if (!string.IsNullOrEmpty(text3))
					{
						diskLayout.UniqueId = text3;
					}
				}
				catch (Exception ex)
				{
					Diag.Silent("DiskPartitionManagerService.Catch", ex);
				}
			}
			list.Add(diskLayout);
		}
		List<JsonElement> list2 = Arr(rootElement, "vols").ToList();
		foreach (JsonElement p in Arr(rootElement, "parts"))
		{
			DiskLayout diskLayout2 = list.FirstOrDefault((DiskLayout x) => x.Number == Int(p, "DiskNumber"));
			if (diskLayout2 == null)
			{
				continue;
			}
			PartInfo partInfo = new PartInfo
			{
				DiskNumber = diskLayout2.Number,
				PartitionNumber = Int(p, "PartitionNumber"),
				Offset = Long(p, "Offset"),
				Size = Long(p, "Size"),
				Letter = LetterOf(p),
				GptType = Str(p, "GptType").ToLowerInvariant(),
				MbrType = Int(p, "MbrType"),
				IsSystem = Bool(p, "IsSystem"),
				IsBoot = Bool(p, "IsBoot"),
				IsHidden = Bool(p, "IsHidden"),
				IsActive = Bool(p, "IsActive")
			};
			List<string> source = (from x in Arr(p, "AccessPaths")
				select (x.ValueKind != JsonValueKind.String) ? "" : x.GetString()).ToList();
			foreach (JsonElement item2 in list2)
			{
				string vp = Str(item2, "Path");
				if (vp.Length > 0 && source.Any((string a) => string.Equals(a, vp, StringComparison.OrdinalIgnoreCase)))
				{
					partInfo.FileSystem = Str(item2, "FileSystem");
					partInfo.Label = Str(item2, "FileSystemLabel");
					partInfo.VolumePath = vp;
					partInfo.VolumeSize = Long(item2, "Size");
					partInfo.FreeBytes = Long(item2, "SizeRemaining");
					break;
				}
			}
			partInfo.Kind = Classify(partInfo);
			diskLayout2.Parts.Add(partInfo);
		}
		foreach (DiskLayout item3 in list)
		{
			PartInfo partInfo2 = ((item3.Style == "MBR") ? item3.Parts.FirstOrDefault((PartInfo partInfo3) => MbrChain.IsContainerType((byte)partInfo3.MbrType)) : null);
			if (partInfo2 != null)
			{
				item3.ExtOffset = partInfo2.Offset;
				item3.ExtSize = partInfo2.Size;
				item3.Parts.Remove(partInfo2);
				foreach (PartInfo part in item3.Parts)
				{
					if (item3.InExtended(part.Offset, part.Size))
					{
						part.IsLogical = true;
					}
				}
			}
			item3.Unsupported = UnsupportedReason(item3);
			AddGaps(item3);
		}
		return list.OrderBy((DiskLayout x) => x.Number).ToList();
	}

	public static string UnsupportedReason(DiskLayout d)
	{
		string text = (d.BusType ?? "").Trim();
		if (text == "16" || text.Equals("Spaces", StringComparison.OrdinalIgnoreCase) || text.Equals("Storage Spaces", StringComparison.OrdinalIgnoreCase))
		{
			return "Ổ ảo Storage Spaces - hãy quản lý trong Settings → Storage Spaces.";
		}
		if (d.Parts.Any((PartInfo p) => p.GptType == "{5808c8aa-7e8f-42e0-85d2-e1e90434cfb3}" || p.GptType == "{af9b60a0-1431-4f62-bc68-3311714a69ad}" || p.MbrType == 66))
		{
			return "Ổ Dynamic (LDM) - Windows quản lý kiểu khác; không hỗ trợ để tránh hỏng cấu trúc ổ động.";
		}
		if (d.Style == "MBR" && d.Size > 2199023255552L)
		{
			return "Ổ MBR lớn hơn 2 TB - phần vượt 2 TB không dùng được; cần chuyển sang GPT (sao lưu trước).";
		}
		return "";
	}

	public static (long Offset, long Size, string DiskId) CurrentPartition(int disk, int part)
	{
		try
		{
			(long, long)? tuple = NativeDisk.Partition(disk, part);
			if (tuple.HasValue)
			{
				return (Offset: tuple.Value.Item1, Size: tuple.Value.Item2, DiskId: "");
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionManagerService.Catch", ex);
		}
		var (num, text, text2) = RunPs("$p = Get-Partition -DiskNumber " + disk + " -PartitionNumber " + part + "; $d = Get-Disk -Number " + disk + "; @{o=$p.Offset; s=$p.Size; id=$d.UniqueId} | ConvertTo-Json -Compress", 60000);
		if (num != 0 || text.Length == 0)
		{
			throw new InvalidOperationException("Không đọc lại được phân vùng " + part + " ổ " + disk + ": " + text2);
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(text);
		return (Offset: Long(jsonDocument.RootElement, "o"), Size: Long(jsonDocument.RootElement, "s"), DiskId: Str(jsonDocument.RootElement, "id"));
	}

	public static (bool Free, string DiskId) RegionFree(int disk, long offset, long size)
	{
		try
		{
			(string, long, int, List<(long, long, int)>) tuple = DiskSnapshot(disk);
			return (Free: !tuple.Item4.Any(((long Offset, long Size, int Number) p) => p.Offset < offset + size && p.Offset + p.Size > offset), DiskId: tuple.Item1);
		}
		catch (Exception)
		{
			var (num, text, text2) = RunPs("$d = Get-Disk -Number " + disk + "; $p = @(Get-Partition -DiskNumber " + disk + " -ErrorAction SilentlyContinue | Select-Object Offset,Size); @{id=$d.UniqueId; parts=$p} | ConvertTo-Json -Depth 3 -Compress", 60000);
			if (num != 0 || text.Length == 0)
			{
				throw new InvalidOperationException("Không đọc lại được ổ " + disk + ": " + text2);
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(text);
			bool item = true;
			foreach (JsonElement item2 in Arr(jsonDocument.RootElement, "parts"))
			{
				long num2 = Long(item2, "Offset");
				long num3 = Long(item2, "Size");
				if (num2 < offset + size && num2 + num3 > offset)
				{
					item = false;
					break;
				}
			}
			return (Free: item, DiskId: Str(jsonDocument.RootElement, "id"));
		}
	}

	public static PartKind ClassifyPart(PartInfo p)
	{
		return Classify(p);
	}

	private static PartKind Classify(PartInfo p)
	{
		string text = p.GptType ?? "";
		if (text == "{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}" || p.MbrType == 239)
		{
			return PartKind.Esp;
		}
		if (text == "{e3c9e316-0b5c-4db8-817d-f92df00215ae}")
		{
			return PartKind.Msr;
		}
		if (text == "{de94bba4-06d1-4d40-a16a-bfd50179d6ac}" || p.MbrType == 39)
		{
			return PartKind.Recovery;
		}
		if (p.IsBoot && p.Letter != '\0')
		{
			return PartKind.Os;
		}
		if (p.IsSystem || p.IsHidden || (text.Length > 0 && text != "{ebd0a0a2-b9e5-4433-87c0-68b6b72699c7}"))
		{
			return PartKind.OtherSystem;
		}
		if (p.IsBoot)
		{
			return PartKind.Os;
		}
		return PartKind.Data;
	}

	public static void AddGaps(DiskLayout d)
	{
		List<PartInfo> list = (from p in d.Parts
			where p.Kind != PartKind.Unallocated
			orderby p.Offset
			select p).ToList();
		List<PartInfo> all = new List<PartInfo>();
		long num = 1048576L;
		long num2 = PartFmt.AlignDown(d.Size - 1048576);
		foreach (PartInfo item in list)
		{
			if (item.Offset - num >= 16777216)
			{
				AddGap(num, item.Offset);
			}
			all.Add(item);
			num = Math.Max(num, PartFmt.AlignUp(item.End));
		}
		if (num2 - num >= 16777216)
		{
			AddGap(num, num2);
		}
		d.Parts = all;
		void AddGap(long a, long b)
		{
			List<long> list2 = new List<long> { a, b };
			if (d.ExtSize > 0)
			{
				long[] array = new long[2]
				{
					d.ExtOffset,
					d.ExtOffset + d.ExtSize
				};
				foreach (long num3 in array)
				{
					if (num3 > a && num3 < b)
					{
						list2.Add(num3);
					}
				}
			}
			list2.Sort();
			for (int j = 0; j + 1 < list2.Count; j++)
			{
				long num4 = list2[j];
				long num5 = list2[j + 1];
				bool flag = d.ExtSize > 0 && num4 >= d.ExtOffset && num5 <= d.ExtOffset + d.ExtSize;
				if (flag)
				{
					num4 += 1048576;
					if (num5 < d.ExtOffset + d.ExtSize)
					{
						num5 -= 1048576;
					}
				}
				if (num5 - num4 >= 16777216)
				{
					PartInfo partInfo = Gap(d.Number, num4, num5 - num4);
					partInfo.IsLogical = flag;
					all.Add(partInfo);
				}
			}
		}
	}

	private static PartInfo Gap(int disk, long off, long size)
	{
		return new PartInfo
		{
			DiskNumber = disk,
			Offset = PartFmt.AlignUp(off),
			Size = PartFmt.AlignDown(size - (PartFmt.AlignUp(off) - off)),
			Kind = PartKind.Unallocated
		};
	}

	public static (long Min, long Max) SupportedSize(int disk, int part)
	{
		var (num, text, text2) = RunPs("Update-HostStorageCache -ErrorAction SilentlyContinue; Get-PartitionSupportedSize -DiskNumber " + disk + " -PartitionNumber " + part + " | Select-Object SizeMin,SizeMax | ConvertTo-Json -Compress", 120000);
		if (num != 0 || text.Length == 0)
		{
			throw new InvalidOperationException("Windows không tính được kích thước cho phép: " + text2);
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(text);
		return (Min: Long(jsonDocument.RootElement, "SizeMin"), Max: Long(jsonDocument.RootElement, "SizeMax"));
	}

	public static List<char> FreeLetters(IEnumerable<DiskLayout> disks)
	{
		HashSet<char> used = new HashSet<char>(from x in DriveInfo.GetDrives()
			select char.ToUpperInvariant(x.Name[0]));
		foreach (DiskLayout disk in disks)
		{
			foreach (PartInfo part in disk.Parts)
			{
				if (part.Letter != '\0')
				{
					used.Add(part.Letter);
				}
			}
		}
		return (from c in Enumerable.Range(68, 23)
			select (char)c into c
			where !used.Contains(c)
			select c).ToList();
	}

	private static string Q(string s)
	{
		return PsQuoting.Quote(s);
	}

	public static string CleanLabel(string s)
	{
		if (Regex.Replace(s ?? "", "[^\\p{L}\\p{N} _\\-]", "").Trim().Length <= 32)
		{
			return Regex.Replace(s ?? "", "[^\\p{L}\\p{N} _\\-]", "").Trim();
		}
		return Regex.Replace(s ?? "", "[^\\p{L}\\p{N} _\\-]", "").Trim().Substring(0, 32);
	}

	private static void Must((int Code, string Out, string Err) r, string what)
	{
		if (r.Code != 0)
		{
			throw new InvalidOperationException(what + ": " + ((r.Err.Length > 0) ? r.Err : ("mã " + r.Code)));
		}
	}

	public static void ResizeTo(int disk, int part, long size, char letter, Action<string> log)
	{
		(long, long)? tuple = NativeDisk.Partition(disk, part);
		if (!tuple.HasValue || letter == '\0' || !NativeWrites || !OperatingSystem.IsWindows() || ((size <= tuple.Value.Item2 || !NativeDisk.TryExtend(disk, part, letter, size, log ?? ((Action<string>)((string _) =>
		{
		})))) && (size >= tuple.Value.Item2 || !NativeDisk.TryShrink(disk, part, letter, size, log ?? ((Action<string>)((string _) =>
		{
		}))))))
		{
			ResizeTo(disk, part, size);
		}
	}

	public static void ResizeTo(int disk, int part, long size)
	{
		Must(RunPs("Update-HostStorageCache -ErrorAction SilentlyContinue; Resize-Partition -DiskNumber " + disk + " -PartitionNumber " + part + " -Size " + size.ToString(CultureInfo.InvariantCulture), -1), "Windows từ chối thay đổi kích thước");
		if (OperatingSystem.IsWindows())
		{
			(long, long)? tuple = NativeDisk.Partition(disk, part);
			if (tuple.HasValue && Math.Abs(tuple.Value.Item2 - size) > 1048576)
			{
				throw new InvalidOperationException("Windows báo đã đổi kích thước nhưng phân vùng vẫn " + PartFmt.Size(tuple.Value.Item2) + " (cần " + PartFmt.Size(size) + "). Dữ liệu chưa bị thay đổi ở bước này.");
			}
		}
	}

	public static int CreateAt(int disk, long offset, long size, char letter, string label, string fs)
	{
		return CreateAt(disk, offset, size, letter, label, fs, null);
	}

	public static int CreateAt(int disk, long offset, long size, char letter, string label, string fs, Action<string> log, int cluster = 0, int mbrKind = 0)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		offset = PartFmt.AlignUp(offset);
		size = PartFmt.AlignDown(size);
		string text;
		if (fs == "exFAT")
		{
			text = "exFAT";
		}
		else
		{
			text = ((fs == "FAT32") ? "FAT32" : "NTFS");
		}
		if (OperatingSystem.IsWindows())
		{
			long num = NativeDisk.LogicalEbrShift(disk, offset, size, text, mbrKind);
			if (num > 0)
			{
				offset += num;
				size -= num;
				log("  ⓘ Phân vùng mới là logical (MBR) nằm sát phân vùng trước → lùi 1 MB để chừa chỗ EBR");
			}
		}
		if (OperatingSystem.IsWindows() && PartitionAt(disk, offset) > 0)
		{
			throw new InvalidOperationException("Vị trí tạo phân vùng mới đã có phân vùng khác. Chưa thay đổi gì - hãy Đọc lại.");
		}
		if (NativeWrites && OperatingSystem.IsWindows())
		{
			Stopwatch stopwatch = Stopwatch.StartNew();
			int num2 = 0;
			string why = "";
			try
			{
				num2 = NativeDisk.CreatePartition(disk, offset, size, text, out why, exact: false, mbrKind);
			}
			catch (Exception ex)
			{
				why = ex.Message;
			}
			if (num2 > 0)
			{
				log("  ⏱ Tạo phân vùng bằng IOCTL: " + stopwatch.ElapsedMilliseconds + " ms (phân vùng " + num2 + ")");
				try
				{
					string label2 = LabelFor(text, label);
					bool flag = false;
					string text2 = NativeDisk.WaitVolume(disk, offset);
					if (text2 != null && NativeDisk.UnmountLetters(text2) > 0)
					{
						log("  ⓘ Gỡ ký tự Windows tự gắn cho phân vùng mới (gắn lại đúng ký tự sau khi định dạng)");
					}
					if (text2 != null)
					{
						BringVolumeOnline(text2);
					}
					if (text2 != null && (!(text == "FAT32") || size <= 34359738368L))
					{
						KickNewVolume(text2);
					}
					Stopwatch stopwatch2 = Stopwatch.StartNew();
					if (!PartitionWritable(disk, offset, 15000))
					{
						log("  ⚠ Phân vùng mới chưa sẵn sàng sau 15 s");
					}
					else if (stopwatch2.ElapsedMilliseconds > 200)
					{
						log("  ⓘ Chờ phân vùng mới sẵn sàng: " + stopwatch2.ElapsedMilliseconds + " ms");
					}
					if (text == "FAT32" && size > 34359738368L)
					{
						FormatFat32Raw(disk, num2, offset, size, label2, cluster, log);
						flag = true;
						if (text2 == null)
						{
							text2 = NativeDisk.WaitVolume(disk, offset, 4000);
						}
					}
					else
					{
						string text3 = ((text2 == null) ? "Windows chưa tạo volume" : NativeDisk.QuickFormat(text2, text, label2, cluster));
						for (int num3 = 0; num3 < 9; num3++)
						{
							if (text2 == null)
							{
								break;
							}
							if (text3.Length <= 0)
							{
								break;
							}
							if (!NativeDisk.LastFormatInUse)
							{
								break;
							}
							Thread.Sleep(50);
							KickNewVolume(text2);
							text3 = NativeDisk.QuickFormat(text2, text, label2, cluster);
							if (text3.Length == 0)
							{
								log("  ⓘ FormatEx được ở lần thử " + (num3 + 2));
							}
						}
						if (text3.Length > 0 && text2 != null)
						{
							char c = ((letter != '\0') ? letter : FreeLetters(new DiskLayout[0]).FirstOrDefault());
							if (c != '\0' && NativeDisk.MountLetter(text2, c))
							{
								string text4 = NativeDisk.QuickFormat(c + ":\\", text, label2, cluster);
								for (int num4 = 0; num4 < 9; num4++)
								{
									if (text4.Length <= 0)
									{
										break;
									}
									if (!NativeDisk.LastFormatInUse)
									{
										break;
									}
									Thread.Sleep(50);
									KickNewVolume(text2);
									text4 = NativeDisk.QuickFormat(c + ":\\", text, label2, cluster);
									if (text4.Length == 0)
									{
										log("  ⓘ FormatEx được ở lần thử " + (num4 + 2));
									}
								}
								if (text4.Length == 0)
								{
									text3 = "";
									if (letter != 0)
									{
										log("  ⏱ Định dạng nhanh " + text + " (FormatEx qua " + c + ":) + gắn ký tự: " + stopwatch.ElapsedMilliseconds + " ms");
										return num2;
									}
									NativeDisk.UnmountLetter(c);
								}
								else
								{
									NativeDisk.UnmountLetters(text2);
									text3 = text3 + " / qua " + c + ": " + text4;
								}
							}
						}
						if (text3.Length == 0)
						{
							flag = true;
							log("  ⏱ Định dạng nhanh " + text + " (FormatEx): " + stopwatch.ElapsedMilliseconds + " ms");
						}
						else
						{
							log("  ⓘ " + text3 + " → Format-Volume");
						}
					}
					if (flag)
					{
						if (letter == '\0')
						{
							return num2;
						}
						if (text2 != null && NativeDisk.MountLetter(text2, letter))
						{
							log("  ✓ Gắn " + letter + ": (SetVolumeMountPoint) · tổng " + stopwatch.ElapsedMilliseconds + " ms");
							return num2;
						}
					}
					if (!flag)
					{
						RefreshStorageCache();
						FormatPartition(disk, num2, offset, size, text, label, cluster, full: false, log);
					}
					AssignLetter(disk, num2, letter, log);
					return num2;
				}
				catch (Exception ex2)
				{
					ex2.Data["NewPartition"] = num2;
					throw;
				}
			}
			if (why.Length > 0)
			{
				log("  ⓘ Tạo bằng IOCTL không được (" + why + ") → New-Partition");
			}
		}
		RefreshStorageCache();
		(int, string, string) tuple = RunPs("$p = New-Partition -DiskNumber " + disk + " -Offset " + offset.ToString(CultureInfo.InvariantCulture) + " -Size " + size.ToString(CultureInfo.InvariantCulture) + " -Alignment 1048576; Write-Output $p.PartitionNumber", -1);
		int num5 = 0;
		string[] array = tuple.Item2.Split('\n');
		for (int num6 = 0; num6 < array.Length; num6++)
		{
			if (int.TryParse(array[num6].Trim(), out var result))
			{
				num5 = result;
				break;
			}
		}
		if (num5 <= 0)
		{
			num5 = PartitionAt(disk, offset);
		}
		if (num5 <= 0)
		{
			log("  ⚠ New-Partition lỗi (" + ((tuple.Item3.Length > 0) ? tuple.Item3 : ("mã " + tuple.Item1)) + ") → thử bằng diskpart");
			try
			{
				DiskPartScript("select disk " + disk + "\r\ncreate partition primary offset=" + (offset / 1024).ToString(CultureInfo.InvariantCulture) + " size=" + (size / 1048576).ToString(CultureInfo.InvariantCulture) + " noerr\r\nexit\r\n");
			}
			catch (Exception ex3)
			{
				Diag.Silent("DiskPartitionManagerService.Catch", ex3);
			}
			num5 = PartitionAt(disk, offset);
			if (num5 <= 0)
			{
				throw new InvalidOperationException("Windows không tạo được phân vùng mới: " + ((tuple.Item3.Length > 0) ? tuple.Item3 : ("mã " + tuple.Item1)));
			}
			RunPs("Get-Partition -DiskNumber " + disk + " -PartitionNumber " + num5 + " | Where-Object { $_.DriveLetter } | ForEach-Object { Remove-PartitionAccessPath -DiskNumber " + disk + " -PartitionNumber " + num5 + " -AccessPath ($_.DriveLetter + ':\\') }", 60000);
		}
		try
		{
			FormatPartition(disk, num5, offset, size, text, label, cluster, full: false, log);
		}
		catch (Exception ex4)
		{
			ex4.Data["NewPartition"] = num5;
			throw;
		}
		AssignLetter(disk, num5, letter, log);
		return num5;
	}

	public static int PartitionAt(int disk, long offset)
	{
		try
		{
			byte[] array = NativeDisk.Layout(disk);
			if (array != null)
			{
				for (int i = 0; i < LayoutPatcher.Count(array); i++)
				{
					if (LayoutPatcher.Length(array, i) > 0 && LayoutPatcher.Start(array, i) == offset)
					{
						return BitConverter.ToInt32(array, 48 + i * 144 + 24);
					}
				}
				return 0;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionManagerService.Catch", ex);
		}
		try
		{
			var (num, text, _) = RunPs("(Get-Partition -DiskNumber " + disk + " | Where-Object { $_.Offset -eq " + offset.ToString(CultureInfo.InvariantCulture) + " } | Select-Object -First 1).PartitionNumber", 60000);
			if (num == 0 && int.TryParse(text.Trim(), out var result))
			{
				return result;
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("DiskPartitionManagerService.Catch", ex2);
		}
		return 0;
	}

	public static string LabelFor(string fs, string label)
	{
		if (fs == "FAT32" || fs == "FAT")
		{
			return Fat32Format.Label(label);
		}
		string text = CleanLabel(label);
		if (!(fs == "exFAT") || text.Length <= 11)
		{
			return text;
		}
		return text.Substring(0, 11).TrimEnd();
	}

	public static void FormatPartition(int disk, int part, long offset, long size, string fs, string label, int cluster, bool full, Action<string> log)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		string text = LabelFor(fs, label);
		if (fs == "FAT32" && size > 34359738368L)
		{
			FormatFat32Raw(disk, part, offset, size, text, cluster, log);
			return;
		}
		if (!full && NativeWrites && OperatingSystem.IsWindows())
		{
			string text2 = NativeLayout.VolumeAt(disk, offset);
			if (text2 != null && NativeDisk.QuickFormat(text2, fs, text, cluster).Length == 0)
			{
				log("  ✓ Định dạng nhanh " + fs + " (FormatEx)");
				return;
			}
		}
		string text3 = "(Get-Partition -DiskNumber " + disk + " -PartitionNumber " + part + ")";
		string script = "Format-Volume -Partition " + text3 + " -FileSystem " + fs + " -NewFileSystemLabel " + Q(text) + (full ? " -Full" : " -Full:$false") + ((cluster > 0) ? (" -AllocationUnitSize " + cluster) : "") + " -Confirm:$false -Force | Out-Null";
		string text4 = "";
		for (int num = 1; num <= 3; num++)
		{
			(int, string, string) tuple = RunPs(script, -1);
			if (tuple.Item1 == 0)
			{
				return;
			}
			text4 = ((tuple.Item3.Length > 0) ? tuple.Item3 : ("mã " + tuple.Item1));
			log("  ⚠ Định dạng lần " + num + " lỗi: " + text4 + ((num < 3) ? " → thử lại" : ""));
			Thread.Sleep(1500 * num);
			RefreshStorageCache();
		}
		try
		{
			log("  … Định dạng bằng diskpart (format quick)");
			DiskPartScript("select disk " + disk + "\r\nselect partition " + part + "\r\nformat fs=" + fs.ToLowerInvariant() + ((text.Length > 0) ? (" label=\"" + BootJob.Ascii(text.Replace("\"", ""), 32) + "\"") : "") + ((cluster > 0) ? (" unit=" + cluster) : "") + (full ? "" : " quick") + " override\r\nexit\r\n", full ? (-1) : 180000);
		}
		catch (Exception ex)
		{
			throw new InvalidOperationException("Windows không định dạng được phân vùng mới: " + text4 + " / diskpart: " + ex.Message);
		}
	}

	private static void FormatFat32Raw(int disk, int part, long offset, long size, string label, int cluster, Action<string> log)
	{
		(long, int) tuple = DiskInfo(disk);
		(long, long)? tuple2 = NativeDisk.Partition(disk, part);
		if (!tuple2.HasValue || tuple2.Value.Item1 != offset || tuple2.Value.Item2 != size)
		{
			throw new InvalidOperationException("Phân vùng " + part + " không đúng vị trí / kích thước mong đợi - không định dạng FAT32.");
		}
		string text = NativeLayout.VolumeAt(disk, offset) ?? NativeDisk.WaitVolume(disk, offset, 5000);
		if (text != null)
		{
			BringVolumeOnline(text);
		}
		if (!PartitionWritable(disk, offset, 15000))
		{
			log("  ⚠ Phân vùng mới chưa sẵn sàng sau 15 s - vẫn thử định dạng và đọc lại để xác nhận");
		}
		int num = 1;
		while (true)
		{
			string text2 = "";
			List<SafeFileHandle> list = LockPartitionVolumes(disk, part, offset);
			try
			{
				using SafeFileHandle safeFileHandle = CreateFile("\\\\.\\PhysicalDrive" + disk, 3221225472u, 3u, IntPtr.Zero, 3u, 2147483648u, IntPtr.Zero);
				if (safeFileHandle.IsInvalid)
				{
					throw new InvalidOperationException("Không mở được ổ " + disk + " để định dạng (mã " + Marshal.GetLastWin32Error() + ").");
				}
				using RawDiskDevice rawDiskDevice = new RawDiskDevice(safeFileHandle, tuple.Item1);
				try
				{
					Fat32Format.Plan plan = Fat32Format.Format(rawDiskDevice, offset, size, tuple.Item2, label, Fat32Format.NewSerial(), cluster);
					byte[] array = new byte[Math.Max(512, tuple.Item2)];
					rawDiskDevice.Read(offset, array, array.Length);
					if (array[510] == 85 && array[511] == 170 && Encoding.ASCII.GetString(array, 82, 8) == "FAT32   " && BitConverter.ToUInt32(array, 32) == plan.TotalSectors)
					{
						log("  ✓ Định dạng " + plan.Summary + " (Windows không định dạng FAT32 > 32 GB - dùng bộ định dạng của CA05)");
						break;
					}
					text2 = "đọc lại boot sector không khớp";
				}
				catch (IOException ex)
				{
					text2 = ex.Message;
				}
			}
			finally
			{
				foreach (SafeFileHandle item in list)
				{
					item.Dispose();
				}
			}
			if (num >= 3)
			{
				throw new InvalidOperationException("Không ghi được định dạng FAT32 xuống ổ (" + text2 + ") - phân vùng CHƯA được định dạng.");
			}
			log("  ⚠ Định dạng FAT32 lần " + num + " chưa xuống đĩa (" + text2 + ") → chờ ổ sẵn sàng rồi ghi lại");
			Thread.Sleep(1000 * num);
			if (text != null)
			{
				BringVolumeOnline(text);
			}
			PartitionWritable(disk, offset, 10000);
			num++;
		}
		byte[] array2 = NativeDisk.Layout(disk);
		if (array2 != null && BitConverter.ToInt32(array2, 0) == 0 && !NativeDisk.TrySetHidden(disk, part, hide: false, 12))
		{
			RunPs("Set-Partition -DiskNumber " + disk + " -PartitionNumber " + part + " -MbrType 12", -1);
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetFilePointerEx(SafeFileHandle h, long dist, out long newPos, uint method);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool ReadFile(SafeFileHandle h, byte[] b, int n, out int read, nint ov);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool WriteFile(SafeFileHandle h, byte[] b, int n, out int written, nint ov);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool FlushFileBuffers(SafeFileHandle h);

	private static void KickNewVolume(string volumePath)
	{
		try
		{
			using SafeFileHandle safeFileHandle = CreateFile(volumePath.TrimEnd('\\'), 3221225472u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
			if (!safeFileHandle.IsInvalid)
			{
				DeviceIoControl(safeFileHandle, 589856u, IntPtr.Zero, 0, IntPtr.Zero, 0, out var _, IntPtr.Zero);
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionManagerService.Kick", ex);
		}
	}

	public static bool BringVolumeOnline(string volumePath)
	{
		if (string.IsNullOrEmpty(volumePath) || !OperatingSystem.IsWindows())
		{
			return false;
		}
		using SafeFileHandle safeFileHandle = CreateFile(volumePath.TrimEnd('\\'), 3221225472u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
		int ret;
		return !safeFileHandle.IsInvalid && DeviceIoControl(safeFileHandle, 5685256u, IntPtr.Zero, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero);
	}

	public static bool PartitionWritable(int disk, long offset, int timeoutMs)
	{
		if (!OperatingSystem.IsWindows())
		{
			return false;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		byte[] array = new byte[4096];
		while (true)
		{
			using (SafeFileHandle safeFileHandle = CreateFile("\\\\.\\PhysicalDrive" + disk, 3221225472u, 3u, IntPtr.Zero, 3u, 2147483648u, IntPtr.Zero))
			{
				if (!safeFileHandle.IsInvalid && SetFilePointerEx(safeFileHandle, offset, out var newPos, 0u) && ReadFile(safeFileHandle, array, array.Length, out var read, IntPtr.Zero) && read == array.Length && SetFilePointerEx(safeFileHandle, offset, out newPos, 0u) && WriteFile(safeFileHandle, array, array.Length, out var written, IntPtr.Zero) && written == array.Length)
				{
					return true;
				}
			}
			if (stopwatch.ElapsedMilliseconds >= timeoutMs)
			{
				break;
			}
			Thread.Sleep(50);
		}
		return false;
	}

	private static List<SafeFileHandle> LockPartitionVolumes(int disk, int part, long offset = -1L)
	{
		List<SafeFileHandle> list = new List<SafeFileHandle>();
		List<string> list2 = new List<string>();
		if (offset >= 0)
		{
			string text = NativeLayout.VolumeAt(disk, offset);
			if (!string.IsNullOrEmpty(text))
			{
				list2.Add(text);
			}
		}
		int i;
		if (list2.Count == 0)
		{
			var (num, text2, _) = RunPs("(Get-Partition -DiskNumber " + disk + " -PartitionNumber " + part + ").AccessPaths | Where-Object { $_ -like '\\\\?\\Volume*' }", 60000);
			if (num == 0)
			{
				string[] array = text2.Split('\n');
				for (i = 0; i < array.Length; i++)
				{
					string text3 = array[i];
					if (text3.Trim().StartsWith("\\\\?\\Volume", StringComparison.OrdinalIgnoreCase))
					{
						list2.Add(text3.Trim());
					}
				}
			}
		}
		foreach (string item in list2)
		{
			string text4 = item.Trim().TrimEnd('\\');
			if (!text4.StartsWith("\\\\?\\Volume", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			SafeFileHandle safeFileHandle = CreateFile(text4, 3221225472u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
			if (safeFileHandle.IsInvalid)
			{
				safeFileHandle.Dispose();
				continue;
			}
			bool flag = false;
			for (int j = 0; j < 10; j++)
			{
				if (flag)
				{
					break;
				}
				flag = DeviceIoControl(safeFileHandle, 589848u, IntPtr.Zero, 0, IntPtr.Zero, 0, out i, IntPtr.Zero);
				if (!flag)
				{
					Thread.Sleep(200);
				}
			}
			if (!flag)
			{
				DeviceIoControl(safeFileHandle, 589856u, IntPtr.Zero, 0, IntPtr.Zero, 0, out i, IntPtr.Zero);
				flag = DeviceIoControl(safeFileHandle, 589848u, IntPtr.Zero, 0, IntPtr.Zero, 0, out i, IntPtr.Zero);
			}
			if (!flag)
			{
				safeFileHandle.Dispose();
				foreach (SafeFileHandle item2 in list)
				{
					item2.Dispose();
				}
				throw new InvalidOperationException("Phân vùng đang được ứng dụng khác mở (không khóa được) - đóng File Explorer / ứng dụng đang dùng ổ rồi thử lại. Chưa định dạng.");
			}
			DeviceIoControl(safeFileHandle, 589856u, IntPtr.Zero, 0, IntPtr.Zero, 0, out i, IntPtr.Zero);
			list.Add(safeFileHandle);
		}
		return list;
	}

	public static void AssignLetter(int disk, int part, char letter, Action<string> log)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		if (NativeWrites && OperatingSystem.IsWindows())
		{
			(long, long)? tuple = NativeDisk.Partition(disk, part);
			string text = (tuple.HasValue ? NativeLayout.VolumeAt(disk, tuple.Value.Item1) : null);
			if (text != null)
			{
				if ((letter != '\0' && NativeDisk.MountLetter(text, letter)) || letter == '\0')
				{
					return;
				}
				char c = FreeLetters(new DiskLayout[0]).FirstOrDefault();
				if (c != '\0' && NativeDisk.MountLetter(text, c))
				{
					log("  ⓘ Ký tự " + letter + ": đã bận → tự gắn ký tự trống " + c + ":");
					return;
				}
			}
		}
		if (letter != '\0')
		{
			(int, string, string) tuple2 = RunPs("Set-Partition -DiskNumber " + disk + " -PartitionNumber " + part + " -NewDriveLetter " + letter, 60000);
			if (tuple2.Item1 == 0)
			{
				return;
			}
			log("  ⚠ Không gắn được ký tự " + letter + ": (" + tuple2.Item3 + ") → tự gắn ký tự trống khác");
		}
		(int, string, string) tuple3 = RunPs("Add-PartitionAccessPath -DiskNumber " + disk + " -PartitionNumber " + part + " -AssignDriveLetter", 60000);
		if (tuple3.Item1 != 0)
		{
			log("  ⚠ Chưa gắn được ký tự ổ cho phân vùng mới (" + tuple3.Item3 + ") - mở Disk Management / chuột phải → Đổi ký tự ổ để gắn.");
		}
	}

	public static void RemoveLetter(int disk, int part, char letter)
	{
		if (letter != 0 && (!NativeWrites || !OperatingSystem.IsWindows() || !NativeDisk.UnmountLetter(letter)))
		{
			Must(RunPs("Remove-PartitionAccessPath -DiskNumber " + disk + " -PartitionNumber " + part + " -AccessPath '" + letter + ":\\'", 60000), "Windows không gỡ được ký tự ổ " + letter + ":");
		}
	}

	public static int HiddenMbrType(int t, bool hide)
	{
		int[] array = new int[7] { 1, 4, 6, 7, 11, 12, 14 };
		if (hide)
		{
			if (!array.Contains(t))
			{
				if (!array.Contains(t & -17))
				{
					return -1;
				}
				return t;
			}
			return t | 0x10;
		}
		if (!array.Contains(t & -17))
		{
			if (!array.Contains(t))
			{
				return -1;
			}
			return t;
		}
		return t & -17;
	}

	public static void SetHidden(int disk, int part, bool hide, bool mbr, int mbrType)
	{
		if (mbr)
		{
			int num = HiddenMbrType(mbrType, hide);
			if (num < 0)
			{
				throw new InvalidOperationException("Mã loại MBR 0x" + mbrType.ToString("X2") + " không có bản ẩn / hiện tương ứng.");
			}
			if (num != mbrType && (!NativeWrites || !OperatingSystem.IsWindows() || !NativeDisk.TrySetHidden(disk, part, hide, num)))
			{
				SetType(disk, part, "MBR", num.ToString("X2"));
			}
		}
		else if (!NativeWrites || !OperatingSystem.IsWindows() || !NativeDisk.TrySetHidden(disk, part, hide, 0))
		{
			Must(RunPs("Set-Partition -DiskNumber " + disk + " -PartitionNumber " + part + " -IsHidden $" + (hide ? "true" : "false"), 60000), "Windows không " + (hide ? "ẩn" : "hiện") + " được phân vùng");
		}
	}

	public static void SetActive(int disk, int part, bool on)
	{
		if (!NativeWrites || !OperatingSystem.IsWindows() || !NativeDisk.TrySetActive(disk, part, on))
		{
			Must(RunPs("Set-Partition -DiskNumber " + disk + " -PartitionNumber " + part + " -IsActive $" + (on ? "true" : "false"), 60000), "Windows không đổi được cờ Active");
		}
	}

	public static void RefreshStorageCache()
	{
		try
		{
			RunPs("Update-HostStorageCache -ErrorAction SilentlyContinue", 60000);
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionManagerService.Catch", ex);
		}
	}

	public static bool SetHibernate(bool on)
	{
		return BatteryPowerService.SetHibernate(on);
	}

	public static void Remove(int disk, int part)
	{
		if (NativeWrites && OperatingSystem.IsWindows())
		{
			try
			{
				(long, long)? tuple = NativeDisk.Partition(disk, part);
				if (tuple.HasValue)
				{
					string text = NativeLayout.VolumeAt(disk, tuple.Value.Item1);
					if (text != null)
					{
						NativeDisk.UnmountLetters(text);
					}
				}
				if (NativeDisk.DeletePartition(disk, part, out var _))
				{
					return;
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskPartitionManagerService.Catch", ex);
			}
		}
		try
		{
			Must(RunPs("Remove-Partition -DiskNumber " + disk + " -PartitionNumber " + part + " -Confirm:$false", -1), "Windows không xóa được phân vùng");
		}
		catch (Exception ex2)
		{
			try
			{
				DiskPartScript("select disk " + disk + "\r\nselect partition " + part + "\r\ndelete partition override\r\nexit\r\n");
			}
			catch (Exception ex3)
			{
				throw new InvalidOperationException("Windows không cho xóa phân vùng " + part + " (ổ " + disk + ").\n• Remove-Partition: " + ex2.Message + "\n• diskpart override: " + ex3.Message, ex3);
			}
		}
	}

	public static void Format(char letter, string label, string fs, bool full = false, int cluster = 0)
	{
		string text;
		if (fs == "exFAT")
		{
			text = "exFAT";
		}
		else
		{
			text = ((fs == "FAT32") ? "FAT32" : "NTFS");
		}
		string text2 = LabelFor(text, label);
		if (full || !NativeWrites || !OperatingSystem.IsWindows() || (text == "FAT32" && cluster < 0) || NativeDisk.QuickFormat(letter + ":\\", text, text2, cluster).Length != 0)
		{
			string script = "Format-Volume -DriveLetter " + letter + " -FileSystem " + text + " -NewFileSystemLabel " + Q(text2) + (full ? " -Full" : " -Full:$false") + ((cluster > 0) ? (" -AllocationUnitSize " + cluster) : "") + " -Confirm:$false -Force | Out-Null";
			(int, string, string) r = RunPs(script, -1);
			if (r.Item1 != 0)
			{
				Thread.Sleep(2000);
				r = RunPs(script, -1);
			}
			Must(r, "Windows không định dạng được");
		}
	}

	public static void SetType(int disk, int part, string style, string value)
	{
		if (style == "MBR")
		{
			Must(RunPs("Set-Partition -DiskNumber " + disk + " -PartitionNumber " + part + " -MbrType " + int.Parse(value, NumberStyles.HexNumber), -1), "Windows không đổi được mã loại phân vùng");
		}
		else
		{
			Must(RunPs("Set-Partition -DiskNumber " + disk + " -PartitionNumber " + part + " -GptType '" + Regex.Replace(value, "[^0-9a-fA-F{}-]", "") + "'", -1), "Windows không đổi được mã loại phân vùng");
		}
	}

	public static void ConvertToNtfs(char letter, string currentLabel)
	{
		string message = "";
		for (int i = 1; i <= 3; i++)
		{
			string text = currentLabel ?? "";
			try
			{
				text = new DriveInfo(letter + ":").VolumeLabel ?? text;
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskPartitionManagerService.ConvertLabel", ex);
			}
			using (Process process = Process.Start(new ProcessStartInfo("convert.exe", letter + ": /FS:NTFS /X")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardInput = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			}))
			{
				process.StandardInput.WriteLine(text);
				process.StandardInput.Close();
				Task<string> task = process.StandardOutput.ReadToEndAsync();
				Task<string> task2 = process.StandardError.ReadToEndAsync();
				process.WaitForExit();
				InlineArray2<Task> buffer = default;
				buffer[0] = task;
				buffer[1] = task2;
				Task.WaitAll(buffer);
				if (process.ExitCode == 0)
				{
					return;
				}
				message = "convert báo lỗi (mã " + process.ExitCode + "): " + (task.Result + task2.Result).Trim();
			}
			try
			{
				if (new DriveInfo(letter + ":").DriveFormat == "NTFS")
				{
					return;
				}
			}
			catch (Exception ex2)
			{
				Diag.Silent("DiskPartitionManagerService.ConvertCheck", ex2);
			}
			if (i < 3)
			{
				Thread.Sleep(2000);
			}
		}
		throw new InvalidOperationException(message);
	}

	public static void SetLetter(int disk, int part, char letter)
	{
		if (NativeWrites && OperatingSystem.IsWindows() && letter != '\0')
		{
			try
			{
				(long, long)? tuple = NativeDisk.Partition(disk, part);
				string text = (tuple.HasValue ? NativeLayout.VolumeAt(disk, tuple.Value.Item1) : null);
				if (!string.IsNullOrEmpty(text) && !Directory.Exists(char.ToUpperInvariant(letter) + ":\\"))
				{
					List<char> list = NativeDisk.LettersOf(text) ?? new List<char>();
					NativeDisk.UnmountLetters(text);
					if (NativeDisk.MountLetter(text, letter))
					{
						return;
					}
					foreach (char item in list)
					{
						NativeDisk.MountLetter(text, item);
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskPartitionManagerService.Catch", ex);
			}
		}
		Must(RunPs("Set-Partition -DiskNumber " + disk + " -PartitionNumber " + part + " -NewDriveLetter " + letter, -1), "Windows không đổi được ký tự ổ");
	}

	public static void Consolidate(char letter, bool deleteShadows, Action<string> log)
	{
		if (deleteShadows)
		{
			log("  … Xóa bản sao bóng (shadow copy) của ổ " + letter + ": (điểm khôi phục cũ của ổ này)");
			RunProc("vssadmin.exe", "delete shadows /for=" + letter + ": /quiet");
		}
		log("  … Dồn dữ liệu về đầu ổ " + letter + ": (defrag /X) - có thể mất nhiều phút, KHÔNG tắt máy");
		int num = RunProc("defrag.exe", letter + ": /X /U");
		if (num != 0)
		{
			log("  ⚠ Defrag kết thúc mã " + num + " (vẫn tiếp tục kiểm tra lại giới hạn)");
		}
	}

	private static int RunProc(string exe, string args)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		int result = RunProcCore(exe, args);
		PartitionLog.Line("  EXE " + exe + " " + args + " · " + ((double)stopwatch.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s · mã " + result);
		return result;
	}

	private static int RunProcCore(string exe, string args)
	{
		using Process process = Process.Start(new ProcessStartInfo(exe, args)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true
		});
		Task<string> task = process.StandardOutput.ReadToEndAsync();
		Task<string> task2 = process.StandardError.ReadToEndAsync();
		process.WaitForExit();
		InlineArray2<Task> buffer = default;
		buffer[0] = task;
		buffer[1] = task2;
		Task.WaitAll(buffer);
		return process.ExitCode;
	}

	public static bool HasPagefile(char letter)
	{
		return NativeDisk.PagefileOn(letter);
	}

	public static void DiskPartScript(string script, int timeoutMs = 180000)
	{
		string text = Path.Combine(Path.GetTempPath(), "qa98_dp_" + Guid.NewGuid().ToString("N") + ".txt");
		File.WriteAllText(text, script, Encoding.ASCII);
		try
		{
			using Process process = Process.Start(new ProcessStartInfo("diskpart.exe", "/s \"" + text + "\"")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			Task<string> task2 = process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(timeoutMs))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch (Exception)
				{
				}
				throw new TimeoutException("diskpart không trả lời sau " + timeoutMs / 1000 + " giây.");
			}
			InlineArray2<Task> buffer = default;
			buffer[0] = task;
			buffer[1] = task2;
			Task.WaitAll(buffer);
			if (process.ExitCode != 0)
			{
				throw new InvalidOperationException("diskpart báo lỗi: " + task.Result.Trim() + " " + task2.Result.Trim());
			}
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch (Exception ex2)
			{
				Diag.Silent("DiskPartitionManagerService.Catch", ex2);
			}
		}
	}

	public static void DeleteAll(int disk)
	{
		if (NativeWrites && OperatingSystem.IsWindows())
		{
			try
			{
				foreach (var item in from x in PartitionList(disk)
					orderby x.Number descending
					select x)
				{
					Remove(disk, item.Number);
				}
				if (PartitionList(disk).Count == 0)
				{
					return;
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskPartitionManagerService.DeleteAll", ex);
			}
		}
		Must(RunPs("Clear-Disk -Number " + disk + " -RemoveData -RemoveOEM -Confirm:$false", -1), "Windows không xóa được các phân vùng");
	}

	public static void Wipe(int disk)
	{
		DiskPartScript("select disk " + disk + "\r\nclean all\r\n", -1);
	}

	public static void ConvertStyle(int disk, string style)
	{
		DiskPartScript("select disk " + disk + "\r\nconvert " + ((style == "MBR") ? "mbr" : "gpt") + "\r\n");
	}

	public static void InitDisk(int disk, string style)
	{
		Must(RunPs("Initialize-Disk -Number " + disk + " -PartitionStyle " + ((style == "MBR") ? "MBR" : "GPT"), -1), "Windows không khởi tạo được ổ");
	}

	public static List<(long Offset, long Size, int Number)> PartitionList(int disk)
	{
		try
		{
			byte[] array = NativeDisk.Layout(disk);
			if (array != null)
			{
				List<(long, long, int)> list = new List<(long, long, int)>();
				for (int i = 0; i < LayoutPatcher.Count(array); i++)
				{
					int num = BitConverter.ToInt32(array, 48 + i * 144 + 24);
					if (LayoutPatcher.Length(array, i) > 0 && num > 0)
					{
						list.Add((LayoutPatcher.Start(array, i), LayoutPatcher.Length(array, i), num));
					}
				}
				return list;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionManagerService.Catch", ex);
		}
		var (num2, text, text2) = RunPs("@(Get-Partition -DiskNumber " + disk + " -ErrorAction SilentlyContinue | Select-Object Offset,Size,PartitionNumber) | ConvertTo-Json -Compress", 60000);
		if (num2 != 0)
		{
			throw new InvalidOperationException("Không đọc lại được bảng phân vùng ổ " + disk + ": " + text2);
		}
		List<(long, long, int)> list2 = new List<(long, long, int)>();
		if (text.Length == 0)
		{
			return list2;
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(text);
		JsonElement rootElement = jsonDocument.RootElement;
		foreach (JsonElement item in (rootElement.ValueKind == JsonValueKind.Array) ? rootElement.EnumerateArray().ToList() : new List<JsonElement> { rootElement })
		{
			list2.Add((Long(item, "Offset"), Long(item, "Size"), Int(item, "PartitionNumber")));
		}
		return list2;
	}

	public static List<char> LettersOnDisk(int disk)
	{
		if (OperatingSystem.IsWindows())
		{
			List<char> list = NativeLayout.LettersOnDisk(disk);
			if (list.Count > 0)
			{
				return list;
			}
		}
		return (RunPs("@(Get-Partition -DiskNumber " + disk + " -ErrorAction SilentlyContinue | Where-Object { $_.DriveLetter } | ForEach-Object { [string]$_.DriveLetter }) -join ''", 60000).Out ?? "").Where(char.IsLetter).ToList();
	}

	public static (long Size, int Sector) DiskInfo(int disk)
	{
		try
		{
			(long, int)? tuple = NativeDisk.Geometry(disk);
			if (tuple.HasValue)
			{
				return tuple.Value;
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionManagerService.Catch", ex);
		}
		var (num, text, text2) = RunPs("$d = Get-Disk -Number " + disk + "; @{s=$d.Size; l=$d.LogicalSectorSize} | ConvertTo-Json -Compress", 60000);
		if (num != 0 || text.Length == 0)
		{
			throw new InvalidOperationException("Không đọc được ổ " + disk + ": " + text2);
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(text);
		return (Size: Long(jsonDocument.RootElement, "s"), Sector: Math.Max(512, Int(jsonDocument.RootElement, "l")));
	}

	public static string DiskIdFor(int disk, string expected)
	{
		if (OperatingSystem.IsWindows())
		{
			try
			{
				string text = NativeLayout.Identity(disk);
				if (!string.IsNullOrEmpty(text))
				{
					return text;
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskPartitionManagerService.Catch", ex);
			}
		}
		return DiskIdPs(disk);
	}

	public static int ResolveDisk(int disk, string expectedId, Action<string> log = null)
	{
		if (DiskIdentity.Same(expectedId, DiskIdFor(disk, expectedId)))
		{
			return disk;
		}
		int num = FindDiskByIdentity(expectedId);
		if (num < 0 || num == disk)
		{
			return disk;
		}
		log?.Invoke("  ⓘ Windows đã đổi số thứ tự ổ: \"Ổ " + disk + "\" → \"Ổ " + num + "\" (khớp số sê-ri) - dùng đúng ổ vật lý đó");
		PartitionLog.Line("ⓘ Đổi số ổ theo sê-ri: " + disk + " → " + num);
		return num;
	}

	public static int FindDiskByIdentity(string expectedId)
	{
		if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(expectedId))
		{
			return -1;
		}
		List<(int, string)> list = new List<(int, string)>();
		for (int i = 0; i < 64; i++)
		{
			string text = null;
			try
			{
				text = NativeLayout.Identity(i);
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskPartitionManagerService.Catch", ex);
			}
			if (!string.IsNullOrEmpty(text))
			{
				list.Add((i, text));
			}
		}
		return DiskFingerprint.FindDisk(expectedId, list);
	}

	public static string IdSameScheme(int disk, string expected, string snapshotId)
	{
		if (string.IsNullOrWhiteSpace(snapshotId))
		{
			return DiskIdFor(disk, expected);
		}
		return snapshotId;
	}

	public static string DiskId(int disk)
	{
		if (OperatingSystem.IsWindows())
		{
			try
			{
				string text = NativeLayout.Identity(disk);
				if (text != null)
				{
					return text;
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskPartitionManagerService.Catch", ex);
			}
		}
		return DiskIdPs(disk);
	}

	private static string DiskIdPs(int disk)
	{
		(int, string, string) tuple = RunPs("(Get-Disk -Number " + disk + ").UniqueId", 60000);
		if (tuple.Item1 != 0)
		{
			return "";
		}
		return tuple.Item2.Trim();
	}

	public static int Run(string exe, string args, out string output)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		int result = RunCore(exe, args, out output);
		PartitionLog.Line("  EXE " + exe + " " + ((args.Length > 120) ? (args.Substring(0, 120) + "…") : args) + " · " + stopwatch.ElapsedMilliseconds + " ms · mã " + result);
		return result;
	}

	private static int RunCore(string exe, string args, out string output)
	{
		using Process process = Process.Start(new ProcessStartInfo(exe, args)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true
		});
		Task<string> task = process.StandardOutput.ReadToEndAsync();
		Task<string> task2 = process.StandardError.ReadToEndAsync();
		process.WaitForExit();
		output = (task.Result + " " + task2.Result).Trim();
		return process.ExitCode;
	}

	public static int CreateRecovery(int disk, long offset, long size, string style)
	{
		offset = PartFmt.AlignUp(offset);
		size = PartFmt.AlignDown(size);
		(int, string, string) tuple = RunPs(((style == "MBR") ? ("$p = New-Partition -DiskNumber " + disk + " -Offset " + offset.ToString(CultureInfo.InvariantCulture) + " -Size " + size.ToString(CultureInfo.InvariantCulture) + "; ") : ("$p = New-Partition -DiskNumber " + disk + " -Offset " + offset.ToString(CultureInfo.InvariantCulture) + " -Size " + size.ToString(CultureInfo.InvariantCulture) + " -GptType '{de94bba4-06d1-4d40-a16a-bfd50179d6ac}'; ")) + "Format-Volume -Partition $p -FileSystem NTFS -NewFileSystemLabel 'Recovery' -Confirm:$false -Force | Out-Null; Write-Output $p.PartitionNumber", -1);
		if (tuple.Item1 != 0)
		{
			throw new InvalidOperationException("Không tạo được phân vùng Recovery: " + tuple.Item3);
		}
		int result = 0;
		string[] array = tuple.Item2.Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			if (int.TryParse(array[i].Trim(), out var result2))
			{
				result = result2;
			}
		}
		DiskPartScript("select disk " + disk + "\r\nselect partition " + result + "\r\n" + ((style == "MBR") ? "set id=27 override" : "gpt attributes=0x8000000000000001") + "\r\n");
		return result;
	}

	public static (long BinFiles, long BinBytes, int Links) SkippedByFileCopy(string root)
	{
		long num = 0L;
		long num2 = 0L;
		int num3 = 0;
		try
		{
			string path = Path.Combine(root, "$RECYCLE.BIN");
			if (Directory.Exists(path))
			{
				foreach (string item in Directory.EnumerateFiles(path, "*", new EnumerationOptions
				{
					RecurseSubdirectories = true,
					IgnoreInaccessible = true,
					AttributesToSkip = FileAttributes.None
				}))
				{
					string fileName = Path.GetFileName(item);
					if (!fileName.StartsWith("$I", StringComparison.OrdinalIgnoreCase) && !fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
					{
						num++;
						try
						{
							num2 += new FileInfo(item).Length;
						}
						catch (Exception ex)
						{
							Diag.Silent("DiskPartitionManagerService.Bin", ex);
						}
					}
				}
			}
		}
		catch (Exception ex2)
		{
			Diag.Silent("DiskPartitionManagerService.Bin", ex2);
		}
		Stack<string> stack = new Stack<string>();
		stack.Push(root);
		while (stack.Count > 0 && num3 < 10000)
		{
			string path2 = stack.Pop();
			try
			{
				string[] directories = Directory.GetDirectories(path2);
				foreach (string text in directories)
				{
					string fileName2 = Path.GetFileName(text);
					if (!fileName2.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase) && !fileName2.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase))
					{
						if ((File.GetAttributes(text) & FileAttributes.ReparsePoint) != 0)
						{
							num3++;
						}
						else
						{
							stack.Push(text);
						}
					}
				}
				directories = Directory.GetFiles(path2);
				for (int i = 0; i < directories.Length; i++)
				{
					if ((File.GetAttributes(directories[i]) & FileAttributes.ReparsePoint) != 0)
					{
						num3++;
					}
				}
			}
			catch (Exception ex3)
			{
				Diag.Silent("DiskPartitionManagerService.Links", ex3);
			}
		}
		return (BinFiles: num, BinBytes: num2, Links: num3);
	}

	public static (long Files, long Bytes) TreeStats(string root)
	{
		long num = 0L;
		long num2 = 0L;
		Stack<string> stack = new Stack<string>();
		stack.Push(root);
		while (stack.Count > 0)
		{
			string path = stack.Pop();
			try
			{
				string[] directories = Directory.GetDirectories(path);
				foreach (string text in directories)
				{
					string fileName = Path.GetFileName(text);
					if (!fileName.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase) && !fileName.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase) && (File.GetAttributes(text) & FileAttributes.ReparsePoint) == 0)
					{
						stack.Push(text);
					}
				}
				directories = Directory.GetFiles(path);
				foreach (string text2 in directories)
				{
					if ((File.GetAttributes(text2) & FileAttributes.ReparsePoint) == 0)
					{
						num++;
						num2 += new FileInfo(text2).Length;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskPartitionManagerService.Catch", ex);
			}
		}
		return (Files: num, Bytes: num2);
	}

	public static List<string> VerifyTrees(string src, string dst, Action<string> log)
	{
		List<string> list = new List<string>();
		long num = 0L;
		Stack<string> stack = new Stack<string>();
		stack.Push(src);
		while (stack.Count > 0)
		{
			string text = stack.Pop();
			string[] files;
			string[] directories;
			try
			{
				files = Directory.GetFiles(text);
				directories = Directory.GetDirectories(text);
			}
			catch (Exception ex)
			{
				list.Add("Không đọc được thư mục " + text + ": " + ex.Message);
				continue;
			}
			string[] array = directories;
			foreach (string text2 in array)
			{
				string fileName = Path.GetFileName(text2);
				if (!fileName.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase) && !fileName.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase) && (File.GetAttributes(text2) & FileAttributes.ReparsePoint) == 0)
				{
					stack.Push(text2);
				}
			}
			array = files;
			foreach (string text3 in array)
			{
				if ((File.GetAttributes(text3) & FileAttributes.ReparsePoint) != 0)
				{
					continue;
				}
				string text4 = text3.Substring(src.Length).TrimStart('\\');
				string text5 = Path.Combine(dst, text4);
				if (!File.Exists(text5))
				{
					list.Add("Thiếu: " + text4);
					continue;
				}
				FileInfo fileInfo = new FileInfo(text3);
				FileInfo fileInfo2 = new FileInfo(text5);
				if (fileInfo.Length != fileInfo2.Length)
				{
					list.Add("Khác độ dài: " + text4);
					continue;
				}
				if (Math.Abs((fileInfo.LastWriteTimeUtc - fileInfo2.LastWriteTimeUtc).TotalSeconds) > 2.0)
				{
					list.Add("Khác thời điểm sửa: " + text4);
				}
				FileAttributes fileAttributes = FileAttributes.ReadOnly | FileAttributes.Hidden;
				if ((fileInfo.Attributes & fileAttributes) != (fileInfo2.Attributes & fileAttributes))
				{
					list.Add("Khác thuộc tính: " + text4);
				}
				if (Sha(text3) != Sha(text5))
				{
					list.Add("Khác NỘI DUNG (SHA-256): " + text4);
				}
				if (++num % 500 == 0L)
				{
					log("    đã so " + num + " tệp...");
				}
				if (list.Count > 50)
				{
					return list;
				}
			}
		}
		log("    đã so " + num + " tệp (SHA-256 + độ dài + thời điểm + thuộc tính)");
		return list;
	}

	private static string Sha(string path)
	{
		using FileStream inputStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576);
		using SHA256 sHA = SHA256.Create();
		return Convert.ToHexString(sHA.ComputeHash(inputStream));
	}

	public static bool HasFileOver4G(char letter)
	{
		Stack<string> stack = new Stack<string>();
		stack.Push(letter + ":\\");
		while (stack.Count > 0)
		{
			string path = stack.Pop();
			try
			{
				string[] directories = Directory.GetDirectories(path);
				foreach (string text in directories)
				{
					string fileName = Path.GetFileName(text);
					if (!fileName.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase) && !fileName.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase) && (File.GetAttributes(text) & FileAttributes.ReparsePoint) == 0)
					{
						stack.Push(text);
					}
				}
				directories = Directory.GetFiles(path);
				for (int i = 0; i < directories.Length; i++)
				{
					if (new FileInfo(directories[i]).Length >= 4294967296L)
					{
						return true;
					}
				}
			}
			catch (Exception ex)
			{
				Diag.Silent("DiskPartitionManagerService.Catch", ex);
			}
		}
		return false;
	}

	public static long VolumeFree(char letter)
	{
		try
		{
			return new DriveInfo(letter + ":").AvailableFreeSpace;
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionManagerService.Catch", ex);
		}
		if (!long.TryParse(RunPs("(Get-Volume -DriveLetter " + letter + ").SizeRemaining", 60000).Out.Trim(), out var result))
		{
			return -1L;
		}
		return result;
	}

	public static void SetLabel(char letter, string label)
	{
		string text = CleanLabel(label);
		if (!NativeWrites || !OperatingSystem.IsWindows() || !NativeDisk.TrySetLabel(letter, text))
		{
			Must(RunPs("Set-Volume -DriveLetter " + letter + " -NewFileSystemLabel " + Q(text), -1), "Windows không đổi được tên ổ");
		}
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sa, uint disp, uint flags, nint tmpl);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(SafeFileHandle h, uint code, nint inBuf, int inSize, nint outBuf, int outSize, out int ret, nint ov);

	public static void LockAndDismount(char letter)
	{
		using SafeFileHandle safeFileHandle = CreateFile("\\\\.\\" + letter + ":", 3221225472u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
		if (safeFileHandle.IsInvalid)
		{
			throw new InvalidOperationException("Không mở được ổ " + letter + ": (mã " + Marshal.GetLastWin32Error() + ")");
		}
		if (!DeviceIoControl(safeFileHandle, 589848u, IntPtr.Zero, 0, IntPtr.Zero, 0, out var ret, IntPtr.Zero))
		{
			throw new InvalidOperationException("Ổ " + letter + ": đang được chương trình khác dùng (không khóa độc quyền được). Hãy đóng các ứng dụng / cửa sổ đang mở ổ này rồi thử lại. Chưa có gì bị thay đổi.");
		}
		DeviceIoControl(safeFileHandle, 589856u, IntPtr.Zero, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero);
	}

	public static void DismountForDelete(char letter, Action<string> log)
	{
		if (char.ToUpperInvariant(letter) == char.ToUpperInvariant(SystemLetter()))
		{
			throw new InvalidOperationException("Ổ " + letter + ": đang chạy Windows - Windows không thể tự xóa ổ mình đang chạy. Hãy khởi động từ USB cài Windows / USB cứu hộ để xóa.");
		}
		try
		{
			LockAndDismount(letter);
			return;
		}
		catch (InvalidOperationException ex)
		{
			Diag.Silent("DiskPartitionManagerService.Catch", ex);
		}
		using SafeFileHandle safeFileHandle = CreateFile("\\\\.\\" + letter + ":", 3221225472u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
		if (!safeFileHandle.IsInvalid)
		{
			DeviceIoControl(safeFileHandle, 589856u, IntPtr.Zero, 0, IntPtr.Zero, 0, out var _, IntPtr.Zero);
			log?.Invoke("  … Ổ " + letter + ": đang được ứng dụng khác mở - đã tháo gắn cưỡng bức để xóa");
		}
	}

	public static char SystemLetter()
	{
		try
		{
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
			if (folderPath.Length > 0)
			{
				return folderPath[0];
			}
		}
		catch (Exception ex)
		{
			Diag.Silent("DiskPartitionManagerService.Catch", ex);
		}
		return 'C';
	}

	private static IEnumerable<JsonElement> Arr(JsonElement e, string n)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(n, out var value))
		{
			yield break;
		}
		if (value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				yield return item;
			}
		}
		else if (value.ValueKind == JsonValueKind.Object || value.ValueKind == JsonValueKind.String)
		{
			yield return value;
		}
	}

	private static string Str(JsonElement e, string n)
	{
		if (!e.TryGetProperty(n, out var value))
		{
			return "";
		}
		if (value.ValueKind != JsonValueKind.String)
		{
			if (value.ValueKind != JsonValueKind.Number)
			{
				return "";
			}
			return value.GetRawText();
		}
		return value.GetString() ?? "";
	}

	private static long Long(JsonElement e, string n)
	{
		if (!e.TryGetProperty(n, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var value2))
		{
			return 0L;
		}
		return value2;
	}

	private static int Int(JsonElement e, string n)
	{
		return (int)Math.Min(2147483647L, Long(e, n));
	}

	private static bool Bool(JsonElement e, string n)
	{
		if (e.TryGetProperty(n, out var value))
		{
			return value.ValueKind == JsonValueKind.True;
		}
		return false;
	}

	private static char LetterOf(JsonElement p)
	{
		string text = Str(p, "DriveLetter");
		if (text.Length == 0 && p.TryGetProperty("DriveLetter", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var value2) && value2 >= 65 && value2 <= 90)
		{
			return (char)value2;
		}
		if (text.Length <= 0 || !char.IsLetter(text[0]))
		{
			return '\0';
		}
		return char.ToUpperInvariant(text[0]);
	}

	private static string StyleName(JsonElement d)
	{
		string text = Str(d, "PartitionStyle");
		return text switch
		{
			"1" => "MBR", 
			"2" => "GPT", 
			"3" => "RAW", 
			"0" => "?", 
			_ => text, 
		};
	}
}
