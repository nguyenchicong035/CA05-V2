using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace SysInfoWpf.Services;

public static class StorageToolsService
{
	private sealed class BackgroundScope : IDisposable
	{
		private readonly nint _thread;

		private bool _active;

		public BackgroundScope()
		{
			try
			{
				_thread = GetCurrentThread();
				_active = SetThreadPriority(_thread, 65536);
			}
			catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is InvalidOperationException)
			{
				_active = false;
			}
		}

		public void Dispose()
		{
			if (!_active)
			{
				return;
			}
			_active = false;
			try
			{
				SetThreadPriority(_thread, 131072);
			}
			catch
			{
			}
		}
	}

	public sealed class FolderUsage
	{
		public string Name { get; set; }

		public string Path { get; set; }

		public long Bytes { get; set; }

		public long Files { get; set; }

		public bool Incomplete { get; set; }

		public string Kind { get; set; }

		public double RelativePercent { get; set; }

		public double SharePercent { get; set; }

		public string ShareText
		{
			get
			{
				if (!(SharePercent >= 10.0))
				{
					if (!(SharePercent >= 0.1))
					{
						return "<0,1%";
					}
					return SharePercent.ToString("0.#", CultureInfo.CurrentCulture) + "%";
				}
				return SharePercent.ToString("0", CultureInfo.CurrentCulture) + "%";
			}
		}

		public string IconKey
		{
			get
			{
				if (!(Kind == "File") && !(Kind == "Files"))
				{
					return "disk";
				}
				return "dmi";
			}
		}

		public string Size => FormatBytes(Bytes);
	}

	public sealed class TempPreview
	{
		public int Mode { get; set; }

		public List<string> EligibleFiles { get; } = new List<string>();

		public List<TempCategoryItem> Categories { get; } = new List<TempCategoryItem>();

		public long Bytes { get; set; }

		public bool Incomplete { get; set; }

		public string Root { get; set; }

		public DateTime ScannedAtUtc { get; set; } = DateTime.MaxValue;

		public TimeSpan Duration { get; set; }

		public long SkippedByAgeFiles { get; set; }

		public long SkippedByAgeBytes { get; set; }

		public long SkippedByOptionFiles { get; set; }

		public long SkippedByOptionBytes { get; set; }

		public List<string> SkippedBrowsers { get; } = new List<string>();

		public string LargestFile { get; set; }

		public long LargestBytes { get; set; }

		public DateTime OldestWriteUtc { get; set; } = DateTime.MaxValue;
	}

	[Flags]
	public enum TempScanGroup
	{
		None = 0,
		TempFiles = 1,
		Browser = 2,
		Graphics = 4,
		WindowsCache = 8,
		CrashReports = 0x10,
		WindowsUpdate = 0x20,
		AppCache = 0x40,
		WindowsLogs = 0x80,
		Default = TempFiles | Browser | Graphics | WindowsCache | CrashReports | WindowsUpdate
	}

	public sealed class TempScanOptions
	{
		public TempScanGroup Groups { get; set; } = TempScanGroup.Default;

		public long MinBytes { get; set; }

		public int SkipAccessedWithinHours { get; set; }

		public bool SkipInstallers { get; set; }

		public bool SkipLogs { get; set; }

		public bool SkipRunningBrowsers { get; set; }

		public List<string> ExcludeTerms { get; set; } = new List<string>();
	}

	public sealed class TempCategoryGroup
	{
		public string Category { get; set; }

		public long Files { get; set; }

		public long Bytes { get; set; }

		public List<string> Paths { get; } = new List<string>();

		public string SizeText => FormatBytes(Bytes);
	}

	public enum TempSkipReason
	{
		InUse,
		AccessDenied,
		Gone,
		ChangedSinceScan,
		LinkChanged,
		OutsideScope,
		Other
	}

	public sealed class TempCleanResult
	{
		public int Deleted { get; set; }

		public long Bytes { get; set; }

		public Dictionary<TempSkipReason, int> Skips { get; } = new Dictionary<TempSkipReason, int>();

		public int Skipped => Skips.Values.Sum();

		internal void Skip(TempSkipReason r)
		{
			Skips[r] = ((!Skips.TryGetValue(r, out var value)) ? 1 : (value + 1));
		}
	}

	public sealed class TempCategoryItem
	{
		public string Category { get; set; }

		public string Path { get; set; }

		public int FileCount { get; set; }

		public long Bytes { get; set; }

		public string SizeText => FormatBytes(Bytes);
	}

	public sealed class SpaceNode
	{
		public string Name { get; set; }

		public string FullPath { get; set; }

		public bool IsDirectory { get; set; }

		public bool IsFreeSpace { get; set; }

		public bool IsGroupedSmallFiles { get; set; }

		public long Bytes { get; set; }

		public long FileCount { get; set; }

		public long FolderCount { get; set; }

		public bool Incomplete { get; set; }

		public string Extension { get; set; }

		public DateTime LastWriteUtc { get; set; }

		public SpaceNode Parent { get; set; }

		public List<SpaceNode> Children { get; set; } = new List<SpaceNode>();

		public string SizeText => FormatBytes(Bytes);
	}

	public sealed class ScanStats
	{
		public long ScannedFiles { get; set; }

		public long ScannedFolders { get; set; }

		public long ScannedBytes { get; set; }

		public string CurrentFolder { get; set; }

		public double ElapsedSeconds { get; set; }

		public bool IsFinished { get; set; }

		public long HardLinkDuplicates { get; set; }

		public long HardLinkDuplicateBytes { get; set; }
	}

	public struct DirEntry
	{
		public string Name;

		public FileAttributes Attributes;

		public long Length;

		public DateTime LastWriteUtc;

		public long IdLow;

		public long IdHigh;

		public uint ReparseTag;

		public bool IsDirectory => (Attributes & FileAttributes.Directory) != 0;
	}

	public sealed class FileIdSet
	{
		private readonly HashSet<(long, long)>[] _shards = new HashSet<(long, long)>[64];

		public FileIdSet()
		{
			for (int i = 0; i < _shards.Length; i++)
			{
				_shards[i] = new HashSet<(long, long)>();
			}
		}

		public bool TryAdd(long low, long high)
		{
			if (low == 0L && high == 0L)
			{
				return true;
			}
			HashSet<(long, long)> hashSet = _shards[(uint)((ulong)(low ^ (high * 31)) % 64uL)];
			lock (hashSet)
			{
				return hashSet.Add((low, high));
			}
		}
	}

	public sealed class SpaceScanCanceledException : OperationCanceledException
	{
		public SpaceNode PartialTree { get; }

		public SpaceScanCanceledException(SpaceNode partial, CancellationToken token)
			: base("Đã dừng quét.", token)
		{
			PartialTree = partial;
		}
	}

	private const int ThreadModeBackgroundBegin = 65536;

	private const int ThreadModeBackgroundEnd = 131072;

	private static readonly HashSet<string> InstallerExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		".exe", ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle", ".zip", ".7z", ".rar", ".iso",
		".cab"
	};

	private static readonly HashSet<string> LogExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".log", ".etl", ".evtx", ".dmp", ".mdmp", ".hdmp", ".wer" };

	private const int FileIdExtdDirectoryInfoClass = 19;

	private const int FileIdExtdDirectoryRestartInfoClass = 20;

	private const int FileIdBothDirectoryInfoClass = 10;

	private const int FileIdBothDirectoryRestartInfoClass = 11;

	private const int ErrorNoMoreFiles = 18;

	private const int ErrorInvalidParameter = 87;

	private const int ErrorNotSupported = 50;

	private const int ErrorInvalidFunction = 1;

	private const int ErrorAccessDenied = 5;

	[ThreadStatic]
	private static byte[] _dirBuffer;

	private static readonly HashSet<string> _zaloReceivedFound = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static readonly object _zaloFoundLock = new object();

	private static readonly HashSet<string> _zaloSkipDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"Windows", "$Recycle.Bin", "System Volume Information", "Recovery", "$WinREAgent", "WindowsApps", "node_modules", ".git", "Config.Msi", "MSOCache",
		"PerfLogs", "$SysReset", "Documents and Settings"
	};

	private static readonly (string Brand, string Process)[] BrowserProcesses = new (string, string)[5]
	{
		("Chrome", "chrome"),
		("Edge", "msedge"),
		("Brave", "brave"),
		("Cốc Cốc", "browser"),
		("Firefox", "firefox")
	};

	private const uint DeleteAccess = 65536u;

	private const uint FileReadAttributes = 128u;

	private const uint ShareAll = 7u;

	private const uint OpenExisting = 3u;

	private const uint FlagOpenReparsePoint = 2097152u;

	private const uint FlagBackupSemantics = 33554432u;

	private const int FileBasicInfoClass = 0;

	private const int FileStandardInfoClass = 1;

	private const int FileDispositionInfoClass = 4;

	private const int FileDispositionInfoExClass = 21;

	public static long LastScanHardLinkDuplicates { get; private set; }

	public static long LastScanHardLinkDuplicateBytes { get; private set; }

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentThread();

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetThreadPriority(nint hThread, int nPriority);

	public static IDisposable EnterBackgroundMode()
	{
		return new BackgroundScope();
	}

	public static bool TempOptionSkips(string fullPath, long bytes, DateTime lastAccessUtc, DateTime nowUtc, TempScanOptions o)
	{
		if (o == null)
		{
			return false;
		}
		if (o.MinBytes > 0 && bytes < o.MinBytes)
		{
			return true;
		}
		if (o.SkipAccessedWithinHours > 0 && lastAccessUtc > nowUtc.AddHours(-o.SkipAccessedWithinHours))
		{
			return true;
		}
		string extension = Path.GetExtension(fullPath ?? "");
		if (o.SkipInstallers && InstallerExtensions.Contains(extension))
		{
			return true;
		}
		if (o.SkipLogs && LogExtensions.Contains(extension))
		{
			return true;
		}
		if (o.ExcludeTerms != null)
		{
			return o.ExcludeTerms.Any((string t) => !string.IsNullOrWhiteSpace(t) && (fullPath ?? "").IndexOf(t.Trim(), StringComparison.OrdinalIgnoreCase) >= 0);
		}
		return false;
	}

	public static List<TempCategoryGroup> GroupTempCategories(IEnumerable<TempCategoryItem> items)
	{
		Dictionary<string, TempCategoryGroup> dictionary = new Dictionary<string, TempCategoryGroup>(StringComparer.Ordinal);
		foreach (TempCategoryItem item in items ?? Enumerable.Empty<TempCategoryItem>())
		{
			if (!dictionary.TryGetValue(item.Category ?? "", out var value))
			{
				value = (dictionary[item.Category ?? ""] = new TempCategoryGroup
				{
					Category = (item.Category ?? "")
				});
			}
			value.Files += item.FileCount;
			value.Bytes += item.Bytes;
			value.Paths.Add(item.Path);
		}
		return dictionary.Values.OrderByDescending((TempCategoryGroup g) => g.Bytes).ThenBy((TempCategoryGroup g) => g.Category, StringComparer.Ordinal).ToList();
	}

	public static TempSkipReason ClassifyDeleteError(Exception ex)
	{
		if (!(ex is FileNotFoundException) && !(ex is DirectoryNotFoundException))
		{
			if (!(ex is UnauthorizedAccessException))
			{
				if (ex is IOException ex2)
				{
					switch (ex2.HResult & 0xFFFF)
					{
					case 32:
					case 33:
						return TempSkipReason.InUse;
					case 2:
					case 3:
						return TempSkipReason.Gone;
					case 5:
						return TempSkipReason.AccessDenied;
					default:
						return TempSkipReason.Other;
					}
				}
				return TempSkipReason.Other;
			}
			return TempSkipReason.AccessDenied;
		}
		return TempSkipReason.Gone;
	}

	public static string FormatBytes(long value)
	{
		double num = Math.Max(0L, value);
		string[] array = new string[5] { "B", "KB", "MB", "GB", "TB" };
		int num2 = 0;
		while (num >= 1024.0 && num2 < array.Length - 1)
		{
			num /= 1024.0;
			num2++;
		}
		return num.ToString((num2 == 0) ? "0" : "0.##", CultureInfo.CurrentCulture) + " " + array[num2];
	}

	private static bool IsLink(string path)
	{
		try
		{
			return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
		}
		catch
		{
			return true;
		}
	}

	private static bool IsLinkAttr(FileAttributes attr)
	{
		return (attr & FileAttributes.ReparsePoint) != 0;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern uint GetCompressedFileSizeW(string lpFileName, out uint lpFileSizeHigh);

	public static long SizeOnDisk(FileInfo fi)
	{
		if (fi == null)
		{
			return 0L;
		}
		try
		{
			FileAttributes attributes = fi.Attributes;
			if ((attributes & FileAttributes.ReparsePoint) != 0)
			{
				return Math.Max(0L, fi.Length);
			}
			return SizeOnDisk(fi.FullName, attributes, fi.Length);
		}
		catch (Exception)
		{
			try
			{
				return Math.Max(0L, fi.Length);
			}
			catch (Exception)
			{
				return 0L;
			}
		}
	}

	public static long SizeOnDisk(string fullPath, FileAttributes attr, long length)
	{
		length = Math.Max(0L, length);
		if (!NeedsCompressedSize(attr) || string.IsNullOrEmpty(fullPath))
		{
			return length;
		}
		try
		{
			uint compressedFileSizeW = GetCompressedFileSizeW(ToExtendedPath(fullPath), out var lpFileSizeHigh);
			if (compressedFileSizeW == uint.MaxValue && Marshal.GetLastWin32Error() != 0)
			{
				return length;
			}
			long num = (long)(((ulong)lpFileSizeHigh << 32) | compressedFileSizeW);
			return (num >= 0) ? num : length;
		}
		catch (Exception)
		{
			return length;
		}
	}

	public static bool NeedsCompressedSize(FileAttributes attr)
	{
		return (attr & (FileAttributes.SparseFile | FileAttributes.ReparsePoint | FileAttributes.Compressed)) != 0;
	}

	public static bool IsNameSurrogateTag(uint tag)
	{
		return (tag & 0x20000000) != 0;
	}

	private static string ToExtendedPath(string path)
	{
		if (string.IsNullOrEmpty(path) || path.StartsWith("\\\\?\\", StringComparison.Ordinal) || path.StartsWith("\\\\.\\", StringComparison.Ordinal))
		{
			return path;
		}
		if (path.StartsWith("\\\\", StringComparison.Ordinal))
		{
			return "\\\\?\\UNC\\" + path.Substring(2);
		}
		return "\\\\?\\" + path;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint sa, uint disposition, uint flags, nint template);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetFileInformationByHandleEx(SafeFileHandle h, int infoClass, byte[] buffer, int size);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool GetVolumePathNameW(string fileName, StringBuilder volumePath, int len);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool GetVolumeInformationW(string root, StringBuilder label, int labelLen, out uint serial, out uint maxComp, out uint flags, StringBuilder fs, int fsLen);

	public static bool TryListDirectoryWithIds(string dirPath, List<DirEntry> into, CancellationToken cancellation)
	{
		using SafeFileHandle safeFileHandle = CreateFileW(ToExtendedPath(dirPath), 1u, 7u, IntPtr.Zero, 3u, 33554432u, IntPtr.Zero);
		if (safeFileHandle.IsInvalid)
		{
			int lastWin32Error = Marshal.GetLastWin32Error();
			if (lastWin32Error == 5)
			{
				throw new UnauthorizedAccessException("Không có quyền đọc: " + dirPath);
			}
			throw new IOException("Không mở được thư mục (mã " + lastWin32Error + "): " + dirPath);
		}
		byte[] array = _dirBuffer ?? (_dirBuffer = new byte[65536]);
		bool flag = true;
		bool flag2 = false;
		int lastWin32Error2;
		while (true)
		{
			cancellation.ThrowIfCancellationRequested();
			int infoClass;
			if (flag2)
			{
				infoClass = (flag ? 11 : 10);
			}
			else
			{
				infoClass = (flag ? 20 : 19);
			}
			if (!GetFileInformationByHandleEx(safeFileHandle, infoClass, array, array.Length))
			{
				lastWin32Error2 = Marshal.GetLastWin32Error();
				if (lastWin32Error2 == 18)
				{
					return true;
				}
				if (!flag || (lastWin32Error2 != 87 && lastWin32Error2 != 50 && lastWin32Error2 != 1))
				{
					break;
				}
				if (flag2)
				{
					return false;
				}
				flag2 = true;
			}
			else
			{
				flag = false;
				if (flag2)
				{
					ParseFileIdBothDirInfo(array, into);
				}
				else
				{
					ParseFileIdExtdDirInfo(array, into);
				}
			}
		}
		if (lastWin32Error2 == 5)
		{
			throw new UnauthorizedAccessException("Không có quyền đọc: " + dirPath);
		}
		throw new IOException("Lỗi đọc thư mục (mã " + lastWin32Error2 + "): " + dirPath);
	}

	public static void ParseFileIdExtdDirInfo(byte[] buf, List<DirEntry> into)
	{
		int num;
		for (int i = 0; i >= 0 && i + 88 <= buf.Length; i += num)
		{
			num = BitConverter.ToInt32(buf, i);
			int num2 = BitConverter.ToInt32(buf, i + 60);
			if (num2 > 0 && i + 88 + num2 <= buf.Length)
			{
				string text = Encoding.Unicode.GetString(buf, i + 88, num2);
				if (text != "." && text != "..")
				{
					long num3 = BitConverter.ToInt64(buf, i + 24);
					DateTime lastWriteUtc;
					try
					{
						lastWriteUtc = ((num3 > 0) ? DateTime.FromFileTimeUtc(num3) : DateTime.MinValue);
					}
					catch (ArgumentOutOfRangeException)
					{
						lastWriteUtc = DateTime.MinValue;
					}
					into.Add(new DirEntry
					{
						Name = text,
						Attributes = (FileAttributes)BitConverter.ToInt32(buf, i + 56),
						Length = BitConverter.ToInt64(buf, i + 40),
						LastWriteUtc = lastWriteUtc,
						ReparseTag = BitConverter.ToUInt32(buf, i + 68),
						IdLow = BitConverter.ToInt64(buf, i + 72),
						IdHigh = BitConverter.ToInt64(buf, i + 80)
					});
				}
			}
			if (num <= 0)
			{
				break;
			}
		}
	}

	public static void ParseFileIdBothDirInfo(byte[] buf, List<DirEntry> into)
	{
		int num;
		for (int i = 0; i >= 0 && i + 104 <= buf.Length; i += num)
		{
			num = BitConverter.ToInt32(buf, i);
			int num2 = BitConverter.ToInt32(buf, i + 60);
			if (num2 > 0 && i + 104 + num2 <= buf.Length)
			{
				string text = Encoding.Unicode.GetString(buf, i + 104, num2);
				if (text != "." && text != "..")
				{
					long num3 = BitConverter.ToInt64(buf, i + 24);
					DateTime lastWriteUtc;
					try
					{
						lastWriteUtc = ((num3 > 0) ? DateTime.FromFileTimeUtc(num3) : DateTime.MinValue);
					}
					catch (ArgumentOutOfRangeException)
					{
						lastWriteUtc = DateTime.MinValue;
					}
					FileAttributes fileAttributes = (FileAttributes)BitConverter.ToInt32(buf, i + 56);
					long num4 = BitConverter.ToInt64(buf, i + 96);
					into.Add(new DirEntry
					{
						Name = text,
						Attributes = fileAttributes,
						Length = BitConverter.ToInt64(buf, i + 40),
						LastWriteUtc = lastWriteUtc,
						ReparseTag = (((fileAttributes & FileAttributes.ReparsePoint) != 0) ? BitConverter.ToUInt32(buf, i + 64) : 0u),
						IdLow = ((num4 == -1) ? 0 : num4)
					});
				}
			}
			if (num <= 0)
			{
				break;
			}
		}
	}

	private static bool VolumeSupportsHardLinks(string path)
	{
		try
		{
			StringBuilder stringBuilder = new StringBuilder(1024);
			if (!GetVolumePathNameW(path, stringBuilder, stringBuilder.Capacity))
			{
				return true;
			}
			StringBuilder stringBuilder2 = new StringBuilder(261);
			StringBuilder stringBuilder3 = new StringBuilder(261);
			if (!GetVolumeInformationW(stringBuilder.ToString(), stringBuilder2, stringBuilder2.Capacity, out var _, out var _, out var flags, stringBuilder3, stringBuilder3.Capacity))
			{
				return true;
			}
			return (flags & 0x400000) != 0;
		}
		catch (Exception)
		{
			return true;
		}
	}

	public static FolderUsage Measure(string folder, CancellationToken cancellation, int maxEntries = 500000)
	{
		FolderUsage folderUsage = new FolderUsage
		{
			Name = Path.GetFileName(folder.TrimEnd('\\')),
			Path = folder
		};
		if (string.IsNullOrEmpty(folderUsage.Name))
		{
			folderUsage.Name = folder;
		}
		if (!Directory.Exists(folder) || IsLink(folder))
		{
			folderUsage.Incomplete = true;
			return folderUsage;
		}
		Stack<string> stack = new Stack<string>();
		stack.Push(folder);
		int num = 0;
		while (stack.Count > 0)
		{
			cancellation.ThrowIfCancellationRequested();
			string path = stack.Pop();
			try
			{
				foreach (FileSystemInfo item in new DirectoryInfo(path).EnumerateFileSystemInfos())
				{
					cancellation.ThrowIfCancellationRequested();
					if (++num > maxEntries)
					{
						folderUsage.Incomplete = true;
						return folderUsage;
					}
					if ((num & 0x3FF) == 0)
					{
						Thread.Yield();
					}
					try
					{
						FileAttributes attributes = item.Attributes;
						if (!IsLinkAttr(attributes))
						{
							if ((attributes & FileAttributes.Directory) != 0)
							{
								stack.Push(item.FullName);
							}
							else if (item is FileInfo fileInfo && (attributes & FileAttributes.Offline) == 0 && (attributes & (FileAttributes)0x400000) == 0)
							{
								checked
								{
									folderUsage.Bytes += fileInfo.Length;
								}
								folderUsage.Files++;
							}
						}
					}
					catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is OverflowException)
					{
						folderUsage.Incomplete = true;
					}
				}
			}
			catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException)
			{
				folderUsage.Incomplete = true;
			}
		}
		return folderUsage;
	}

	public static SpaceNode ScanSpaceTree(string rootPath, CancellationToken cancellation, IProgress<string> progress = null, Action<SpaceNode, ScanStats> onLiveSnapshot = null, int maxTotalEntries = 10000000, Func<string> focusPath = null)
	{
		string fullPath = Path.GetFullPath(rootPath);
		if (!Directory.Exists(fullPath))
		{
			throw new DirectoryNotFoundException(fullPath);
		}
		if (IsLink(fullPath))
		{
			throw new IOException("Không quét qua junction hoặc liên kết thư mục.");
		}
		using (EnterBackgroundMode())
		{
			return ScanSpaceTreeCore(fullPath, cancellation, progress, onLiveSnapshot, maxTotalEntries, focusPath);
		}
	}

	private static int ScanWorkers()
	{
		return Math.Max(2, Math.Min(6, Environment.ProcessorCount / 2));
	}

	private static SpaceNode ScanSpaceTreeCore(string full, CancellationToken cancellation, IProgress<string> progress, Action<SpaceNode, ScanStats> onLiveSnapshot, int maxTotalEntries, Func<string> focusPath)
	{
		string text = Path.GetFileName(full.TrimEnd('\\'));
		if (string.IsNullOrEmpty(text))
		{
			text = full;
		}
		SpaceNode rootNode = new SpaceNode
		{
			Name = text,
			FullPath = full,
			IsDirectory = true,
			LastWriteUtc = DateTime.UtcNow
		};
		Stopwatch sw = Stopwatch.StartNew();
		long lastReportMs = 0L;
		long totalFiles = 0L;
		long totalFolders = 0L;
		long totalBytes = 0L;
		int visited = 0;
		int pending = 1;
		int reporting = 0;
		bool truncated = false;
		string lastDir = full;
		object treeLock = new object();
		ConcurrentStack<(SpaceNode node, string dir)> queue = new ConcurrentStack<(SpaceNode, string)>();
		queue.Push((rootNode, full));
		Exception failure = null;
		FileIdSet seenIds = (VolumeSupportsHardLinks(full) ? new FileIdSet() : null);
		int nativeListing = 1;
		long dupLinks = 0L;
		long dupLinkBytes = 0L;
		int num = ScanWorkers();
		List<Thread> list = new List<Thread>();
		for (int i = 0; i < num; i++)
		{
			Thread thread = new Thread(Worker)
			{
				IsBackground = true,
				Name = "CA05.SpaceScan." + i
			};
			list.Add(thread);
			thread.Start();
		}
		foreach (Thread item in list)
		{
			item.Join();
		}
		if (cancellation.IsCancellationRequested)
		{
			FinalizeTree(rootNode, markIncomplete: true);
			throw new SpaceScanCanceledException(rootNode, cancellation);
		}
		if (failure != null)
		{
			throw new IOException("Quét dung lượng lỗi: " + failure.Message, failure);
		}
		FinalizeTree(rootNode, truncated);
		onLiveSnapshot?.Invoke(rootNode, new ScanStats
		{
			ScannedFiles = rootNode.FileCount,
			ScannedFolders = rootNode.FolderCount,
			ScannedBytes = rootNode.Bytes,
			CurrentFolder = full,
			ElapsedSeconds = sw.Elapsed.TotalSeconds,
			IsFinished = true,
			HardLinkDuplicates = Interlocked.Read(in dupLinks),
			HardLinkDuplicateBytes = Interlocked.Read(in dupLinkBytes)
		});
		LastScanHardLinkDuplicates = Interlocked.Read(in dupLinks);
		LastScanHardLinkDuplicateBytes = Interlocked.Read(in dupLinkBytes);
		return rootNode;
		void AddFile(List<SpaceNode> fileList, SpaceNode current, string name, string fullPath, long bytes, DateTime lastWriteUtc)
		{
			Interlocked.Increment(ref totalFiles);
			Interlocked.Add(ref totalBytes, bytes);
			fileList.Add(new SpaceNode
			{
				Name = name,
				FullPath = fullPath,
				IsDirectory = false,
				Bytes = bytes,
				FileCount = 1L,
				Extension = (Path.GetExtension(name) ?? "").ToLowerInvariant(),
				Parent = current,
				LastWriteUtc = lastWriteUtc
			});
		}
		static bool IsCloudOnly(FileAttributes attr)
		{
			if ((attr & FileAttributes.Offline) == 0)
			{
				return (attr & (FileAttributes)0x400000) != 0;
			}
			return true;
		}
		void ProcessDir(SpaceNode current, string dirPath)
		{
			List<(SpaceNode, string)> list2 = new List<(SpaceNode, string)>();
			List<SpaceNode> list3 = new List<SpaceNode>();
			bool flag = false;
			if (Volatile.Read(in nativeListing) == 1)
			{
				List<DirEntry> list4 = new List<DirEntry>();
				try
				{
					flag = TryListDirectoryWithIds(dirPath, list4, cancellation);
					if (!flag && current == rootNode)
					{
						Interlocked.Exchange(ref nativeListing, 0);
					}
				}
				catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
				{
					current.Incomplete = true;
					flag = true;
					list4.Clear();
				}
				if (flag)
				{
					string text2 = (dirPath.EndsWith("\\", StringComparison.Ordinal) ? dirPath : (dirPath + "\\"));
					foreach (DirEntry item2 in list4)
					{
						if (Interlocked.Increment(ref visited) > maxTotalEntries)
						{
							truncated = true;
							current.Incomplete = true;
							break;
						}
						FileAttributes attributes = item2.Attributes;
						string text3 = text2 + item2.Name;
						if (item2.IsDirectory)
						{
							if (!IsLinkAttr(attributes))
							{
								Interlocked.Increment(ref totalFolders);
								list2.Add((new SpaceNode
								{
									Name = item2.Name,
									FullPath = text3,
									IsDirectory = true,
									Parent = current,
									LastWriteUtc = item2.LastWriteUtc
								}, text3));
							}
						}
						else if (((attributes & FileAttributes.ReparsePoint) == 0 || !IsNameSurrogateTag(item2.ReparseTag)) && !IsCloudOnly(attributes))
						{
							if (seenIds != null && !seenIds.TryAdd(item2.IdLow, item2.IdHigh))
							{
								Interlocked.Increment(ref dupLinks);
								Interlocked.Add(ref dupLinkBytes, Math.Max(0L, item2.Length));
							}
							else
							{
								AddFile(list3, current, item2.Name, text3, SizeOnDisk(text3, attributes, item2.Length), item2.LastWriteUtc);
							}
						}
					}
				}
			}
			if (!flag)
			{
				try
				{
					foreach (FileSystemInfo item3 in new DirectoryInfo(dirPath).EnumerateFileSystemInfos())
					{
						cancellation.ThrowIfCancellationRequested();
						if (Interlocked.Increment(ref visited) > maxTotalEntries)
						{
							truncated = true;
							current.Incomplete = true;
							break;
						}
						try
						{
							FileAttributes attributes2 = item3.Attributes;
							if (!IsLinkAttr(attributes2))
							{
								if ((attributes2 & FileAttributes.Directory) != 0 && item3 is DirectoryInfo directoryInfo)
								{
									Interlocked.Increment(ref totalFolders);
									list2.Add((new SpaceNode
									{
										Name = directoryInfo.Name,
										FullPath = directoryInfo.FullName,
										IsDirectory = true,
										Parent = current,
										LastWriteUtc = SafeLastWriteUtc(directoryInfo)
									}, directoryInfo.FullName));
								}
								else if (item3 is FileInfo fileInfo && !IsCloudOnly(attributes2))
								{
									AddFile(list3, current, fileInfo.Name, fileInfo.FullName, SizeOnDisk(fileInfo), SafeLastWriteUtc(fileInfo));
								}
							}
						}
						catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException)
						{
						}
					}
				}
				catch (Exception ex3) when (ex3 is IOException || ex3 is UnauthorizedAccessException)
				{
					current.Incomplete = true;
				}
			}
			list3.Sort((SpaceNode a, SpaceNode b) => b.Bytes.CompareTo(a.Bytes));
			lock (treeLock)
			{
				long num2 = 0L;
				long num3 = 0L;
				foreach (var item4 in list2)
				{
					current.Children.Add(item4.Item1);
				}
				int num4 = Math.Min(list3.Count, 400);
				for (int num5 = 0; num5 < num4; num5++)
				{
					current.Children.Add(list3[num5]);
					num2 += list3[num5].Bytes;
					num3++;
				}
				if (list3.Count > num4)
				{
					long num6 = 0L;
					for (int num7 = num4; num7 < list3.Count; num7++)
					{
						num6 += list3[num7].Bytes;
					}
					long num8 = list3.Count - num4;
					current.Children.Add(new SpaceNode
					{
						Name = $"({num8:N0} tệp nhỏ khác)",
						FullPath = current.FullPath,
						IsDirectory = false,
						IsGroupedSmallFiles = true,
						Bytes = num6,
						FileCount = num8,
						Extension = ".other",
						Parent = current
					});
					num2 += num6;
					num3 += num8;
				}
				for (SpaceNode spaceNode = current; spaceNode != null; spaceNode = spaceNode.Parent)
				{
					spaceNode.Bytes += num2;
					spaceNode.FileCount += num3;
				}
			}
			for (int num9 = list2.Count - 1; num9 >= 0; num9--)
			{
				Interlocked.Increment(ref pending);
				queue.Push((list2[num9].Item1, list2[num9].Item2));
			}
			lastDir = dirPath;
		}
		void Report()
		{
			long elapsedMilliseconds = sw.ElapsedMilliseconds;
			if (elapsedMilliseconds - Interlocked.Read(in lastReportMs) < 900 || Interlocked.CompareExchange(ref reporting, 1, 0) != 0)
			{
				return;
			}
			try
			{
				Interlocked.Exchange(ref lastReportMs, elapsedMilliseconds);
				string text2 = lastDir;
				progress?.Report($"Đang quét: {Interlocked.Read(in totalFiles):N0} tệp • {Interlocked.Read(in totalFolders):N0} thư mục • {FormatBytes(Interlocked.Read(in totalBytes))} ({Path.GetFileName(text2)})");
				if (onLiveSnapshot != null)
				{
					string focusPath2 = null;
					try
					{
						focusPath2 = focusPath?.Invoke();
					}
					catch
					{
					}
					SpaceNode arg;
					lock (treeLock)
					{
						arg = CloneTreeForUiFocused(rootNode, focusPath2);
					}
					onLiveSnapshot(arg, new ScanStats
					{
						ScannedFiles = Interlocked.Read(in totalFiles),
						ScannedFolders = Interlocked.Read(in totalFolders),
						ScannedBytes = Interlocked.Read(in totalBytes),
						CurrentFolder = text2,
						ElapsedSeconds = sw.Elapsed.TotalSeconds,
						IsFinished = false,
						HardLinkDuplicates = Interlocked.Read(in dupLinks),
						HardLinkDuplicateBytes = Interlocked.Read(in dupLinkBytes)
					});
				}
			}
			finally
			{
				Interlocked.Exchange(ref reporting, 0);
			}
		}
		void Worker()
		{
			try
			{
				Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
			}
			catch
			{
			}
			SpinWait spinWait = default;
			while (Volatile.Read(in pending) > 0 && failure == null && !cancellation.IsCancellationRequested)
			{
				if (!queue.TryPop(out (SpaceNode, string) result))
				{
					spinWait.SpinOnce();
					if (spinWait.Count > 30)
					{
						Thread.Sleep(1);
						spinWait.Reset();
					}
				}
				else
				{
					spinWait.Reset();
					try
					{
						ProcessDir(result.Item1, result.Item2);
					}
					catch (OperationCanceledException)
					{
						break;
					}
					catch (Exception ex2)
					{
						failure = ex2;
						break;
					}
					finally
					{
						Interlocked.Decrement(ref pending);
					}
					Report();
				}
			}
		}
	}

	private static void FinalizeTree(SpaceNode root, bool markIncomplete)
	{
		List<SpaceNode> list = new List<SpaceNode>();
		Stack<SpaceNode> stack = new Stack<SpaceNode>();
		stack.Push(root);
		while (stack.Count > 0)
		{
			SpaceNode spaceNode = stack.Pop();
			list.Add(spaceNode);
			foreach (SpaceNode child in spaceNode.Children)
			{
				if (child.IsDirectory)
				{
					stack.Push(child);
				}
			}
		}
		for (int num = list.Count - 1; num >= 0; num--)
		{
			SpaceNode spaceNode2 = list[num];
			long num2 = 0L;
			long num3 = 0L;
			long num4 = 0L;
			foreach (SpaceNode child2 in spaceNode2.Children)
			{
				num2 += child2.Bytes;
				num3 += (child2.IsDirectory ? child2.FileCount : (child2.IsGroupedSmallFiles ? child2.FileCount : 1));
				if (child2.IsDirectory)
				{
					num4 += 1 + child2.FolderCount;
				}
			}
			spaceNode2.Bytes = num2;
			spaceNode2.FileCount = num3;
			spaceNode2.FolderCount = num4;
			spaceNode2.Children.Sort((SpaceNode a, SpaceNode b) => b.Bytes.CompareTo(a.Bytes));
		}
		if (markIncomplete)
		{
			root.Incomplete = true;
		}
	}

	private static DateTime SafeLastWriteUtc(FileSystemInfo fsi)
	{
		try
		{
			return fsi.LastWriteTimeUtc;
		}
		catch
		{
			return DateTime.MinValue;
		}
	}

	public static SpaceNode CloneTreeForUiFocused(SpaceNode root, string focusPath, int rootDepth = 3, int focusDepth = 4, int maxChildren = 28, int nodeBudget = 60000)
	{
		int budget = nodeBudget;
		return CloneFocused(root, null, rootDepth, focusPath, focusDepth, maxChildren, ref budget);
	}

	private static bool IsSameOrAncestorPath(string ancestor, string path)
	{
		if (string.IsNullOrEmpty(ancestor) || string.IsNullOrEmpty(path))
		{
			return false;
		}
		if (!path.StartsWith(ancestor, StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		if (path.Length != ancestor.Length && !ancestor.EndsWith("\\", StringComparison.Ordinal))
		{
			return path[ancestor.Length] == '\\';
		}
		return true;
	}

	private static SpaceNode CloneFocused(SpaceNode src, SpaceNode parentClone, int depthLeft, string focusPath, int focusDepth, int maxChildren, ref int budget)
	{
		SpaceNode spaceNode = CloneTreeForUi(src, 0, parentClone, maxChildren);
		budget--;
		bool flag = src.IsDirectory && IsSameOrAncestorPath(src.FullPath, focusPath);
		if (flag && string.Equals(src.FullPath, focusPath, StringComparison.OrdinalIgnoreCase))
		{
			depthLeft = Math.Max(depthLeft, focusDepth);
			maxChildren = Math.Max(maxChildren, 300);
		}
		if ((depthLeft <= 0 && !flag) || src.Children == null || src.Children.Count == 0)
		{
			return spaceNode;
		}
		List<SpaceNode> list = (from c in src.Children
			where c.Bytes > 0
			orderby c.Bytes descending
			select c).Take(maxChildren).ToList();
		if (flag)
		{
			SpaceNode spaceNode2 = src.Children.FirstOrDefault((SpaceNode c) => c.IsDirectory && IsSameOrAncestorPath(c.FullPath, focusPath));
			if (spaceNode2 != null && !list.Contains(spaceNode2))
			{
				list.Add(spaceNode2);
			}
		}
		foreach (SpaceNode item in list)
		{
			if ((item.IsDirectory && IsSameOrAncestorPath(item.FullPath, focusPath)) || (depthLeft > 0 && budget > 0))
			{
				spaceNode.Children.Add(CloneFocused(item, spaceNode, depthLeft - 1, focusPath, focusDepth, maxChildren, ref budget));
			}
		}
		return spaceNode;
	}

	public static SpaceNode CloneTreeForUi(SpaceNode src, int maxDepth, SpaceNode parentClone = null, int maxChildren = 48)
	{
		if (src == null)
		{
			return null;
		}
		SpaceNode spaceNode = new SpaceNode
		{
			Name = src.Name,
			FullPath = src.FullPath,
			IsDirectory = src.IsDirectory,
			IsFreeSpace = src.IsFreeSpace,
			IsGroupedSmallFiles = src.IsGroupedSmallFiles,
			Bytes = src.Bytes,
			FileCount = src.FileCount,
			FolderCount = src.FolderCount,
			Incomplete = src.Incomplete,
			Extension = src.Extension,
			LastWriteUtc = src.LastWriteUtc,
			Parent = parentClone
		};
		if (maxDepth > 0 && src.Children != null && src.Children.Count > 0)
		{
			foreach (SpaceNode item in (from c in src.Children
				where c.Bytes > 0
				orderby c.Bytes descending
				select c).Take(maxChildren).ToList())
			{
				spaceNode.Children.Add(CloneTreeForUi(item, maxDepth - 1, spaceNode, maxChildren));
			}
		}
		return spaceNode;
	}

	public static List<FolderUsage> ToFolderUsageList(SpaceNode node)
	{
		List<FolderUsage> list = new List<FolderUsage>();
		if (node == null || node.Children == null)
		{
			return list;
		}
		foreach (SpaceNode item in node.Children.Where((SpaceNode c) => !c.IsFreeSpace && c.Bytes > 0))
		{
			list.Add(new FolderUsage
			{
				Name = item.Name,
				Path = item.FullPath,
				Bytes = item.Bytes,
				Files = (item.IsDirectory ? item.FileCount : (item.IsGroupedSmallFiles ? item.FileCount : 1)),
				Incomplete = item.Incomplete,
				Kind = (item.IsDirectory ? "Folder" : "File")
			});
		}
		long num = ((list.Count == 0) ? 0 : list.Max((FolderUsage x) => x.Bytes));
		long num2 = list.Sum((FolderUsage x) => x.Bytes);
		foreach (FolderUsage item2 in list)
		{
			item2.RelativePercent = ((num > 0) ? (100.0 * (double)item2.Bytes / (double)num) : 0.0);
			item2.SharePercent = ((num2 > 0) ? (100.0 * (double)item2.Bytes / (double)num2) : 0.0);
		}
		return list.OrderByDescending((FolderUsage x) => x.Bytes).ToList();
	}

	public static List<FolderUsage> Analyze(string root, CancellationToken cancellation, IProgress<string> progress = null)
	{
		string fullPath = Path.GetFullPath(root);
		if (!Directory.Exists(fullPath))
		{
			throw new DirectoryNotFoundException(fullPath);
		}
		if (IsLink(fullPath))
		{
			throw new IOException("Không quét qua junction hoặc liên kết thư mục.");
		}
		List<FolderUsage> list = new List<FolderUsage>();
		using (EnterBackgroundMode())
		{
			string[] array = Directory.EnumerateDirectories(fullPath).Take(250).ToArray();
			foreach (string text in array)
			{
				cancellation.ThrowIfCancellationRequested();
				progress?.Report("Đang kiểm tra: " + Path.GetFileName(text));
				list.Add(Measure(text, cancellation, 120000));
			}
			long num = 0L;
			long num2 = 0L;
			bool incomplete = false;
			try
			{
				foreach (string item in Directory.EnumerateFiles(fullPath).Take(50000))
				{
					cancellation.ThrowIfCancellationRequested();
					if (!IsLink(item))
					{
						try
						{
							num += new FileInfo(item).Length;
							num2++;
						}
						catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
						{
							incomplete = true;
						}
					}
				}
			}
			catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException)
			{
				incomplete = true;
			}
			if (num2 > 0)
			{
				list.Add(new FolderUsage
				{
					Name = "(Tệp trực tiếp trong thư mục)",
					Path = fullPath,
					Bytes = num,
					Files = num2,
					Incomplete = incomplete,
					Kind = "Files"
				});
			}
			try
			{
				if (Directory.EnumerateDirectories(fullPath).Skip(250).Any())
				{
					list.Add(new FolderUsage
					{
						Name = "(Còn thư mục chưa quét — chọn thư mục nhỏ hơn)",
						Path = fullPath,
						Incomplete = true
					});
				}
			}
			catch (Exception ex3) when (ex3 is IOException || ex3 is UnauthorizedAccessException)
			{
			}
			long num3 = ((list.Count == 0) ? 0 : list.Max((FolderUsage x) => x.Bytes));
			long num4 = list.Sum((FolderUsage x) => x.Bytes);
			foreach (FolderUsage item2 in list)
			{
				item2.RelativePercent = ((num3 > 0) ? (100.0 * (double)item2.Bytes / (double)num3) : 0.0);
				item2.SharePercent = ((num4 > 0) ? (100.0 * (double)item2.Bytes / (double)num4) : 0.0);
			}
			return list.OrderByDescending((FolderUsage x) => x.Bytes).ToList();
		}
	}

	private static string[] ZaloLocations()
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		string folderPath2 = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
		string folderPath3 = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		string folderPath4 = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		List<string> list = new List<string>
		{
			Path.Combine(folderPath2, "Zalo Received Files"),
			Path.Combine(folderPath, "Documents", "Zalo Received Files"),
			Path.Combine(folderPath, "Downloads", "Zalo Received Files"),
			Path.Combine(folderPath, "Desktop", "Zalo Received Files"),
			Path.Combine(folderPath, "Zalo Received Files"),
			Path.Combine(folderPath, "OneDrive", "Documents", "Zalo Received Files"),
			Path.Combine(folderPath, "OneDrive", "Desktop", "Zalo Received Files"),
			Path.Combine(folderPath2, "ZaloPC"),
			Path.Combine(folderPath, "ZaloPC"),
			Path.Combine(folderPath4, "ZaloPC"),
			Path.Combine(folderPath3, "ZaloPC"),
			Path.Combine(folderPath3, "ZaloData"),
			Path.Combine(folderPath4, "ZaloData"),
			Path.Combine(folderPath3, "Programs", "Zalo"),
			Path.Combine(folderPath4, "Zalo"),
			Path.Combine(folderPath3, "Zalo")
		};
		try
		{
			DriveInfo[] drives = DriveInfo.GetDrives();
			foreach (DriveInfo driveInfo in drives)
			{
				if (driveInfo.DriveType == DriveType.Fixed && driveInfo.IsReady)
				{
					string fullName = driveInfo.RootDirectory.FullName;
					list.Add(Path.Combine(fullName, "Zalo Received Files"));
					list.Add(Path.Combine(fullName, "Zalo", "Zalo Received Files"));
					list.Add(Path.Combine(fullName, "Documents", "Zalo Received Files"));
					list.Add(Path.Combine(fullName, "ZaloPC"));
					list.Add(Path.Combine(fullName, "ZaloData"));
					list.Add(Path.Combine(fullName, "Zalo"));
				}
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		return list.Where(Path.IsPathRooted).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
	}

	private static bool LooksLikeZalo(string name)
	{
		if (!string.IsNullOrEmpty(name) && name.StartsWith("Zalo", StringComparison.OrdinalIgnoreCase))
		{
			return name.Length <= 40;
		}
		return false;
	}

	private static IEnumerable<string> ZaloInstallHints()
	{
		List<string> list = new List<string>();
		try
		{
			Process[] processes = Process.GetProcesses();
			foreach (Process process in processes)
			{
				try
				{
					if (!process.ProcessName.StartsWith("Zalo", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					string text = process.MainModule?.FileName;
					string text2 = (string.IsNullOrEmpty(text) ? null : Path.GetDirectoryName(text));
					while (!string.IsNullOrEmpty(text2))
					{
						string fileName = Path.GetFileName(text2.TrimEnd('\\'));
						if (LooksLikeZalo(fileName) && !fileName.StartsWith("Zalo-", StringComparison.OrdinalIgnoreCase))
						{
							list.Add(text2);
							break;
						}
						text2 = Path.GetDirectoryName(text2);
					}
				}
				catch
				{
				}
				finally
				{
					process.Dispose();
				}
			}
		}
		catch
		{
		}
		try
		{
			RegistryKey[] array = new RegistryKey[2]
			{
				Registry.CurrentUser,
				Registry.LocalMachine
			};
			for (int i = 0; i < array.Length; i++)
			{
				using RegistryKey registryKey = array[i].OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall");
				if (registryKey == null)
				{
					continue;
				}
				string[] subKeyNames = registryKey.GetSubKeyNames();
				foreach (string name in subKeyNames)
				{
					try
					{
						using RegistryKey registryKey2 = registryKey.OpenSubKey(name);
						if (registryKey2?.GetValue("DisplayName") is string text3 && text3.IndexOf("Zalo", StringComparison.OrdinalIgnoreCase) >= 0)
						{
							string text4 = (registryKey2.GetValue("InstallLocation") as string) ?? "";
							if (text4.Length > 0)
							{
								list.Add(text4.Trim('"'));
							}
						}
					}
					catch
					{
					}
				}
			}
		}
		catch
		{
		}
		return list;
	}

	private static List<string> DeepFindZaloDirs(CancellationToken cancellation, Action<int, string> report)
	{
		List<string> list = new List<string>();
		List<string> list2 = new List<string>();
		try
		{
			DriveInfo[] drives = DriveInfo.GetDrives();
			foreach (DriveInfo driveInfo in drives)
			{
				if (driveInfo.DriveType == DriveType.Fixed && driveInfo.IsReady)
				{
					list2.Add(driveInfo.RootDirectory.FullName);
				}
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		for (int j = 0; j < list2.Count; j++)
		{
			string text = list2[j];
			int num = 0;
			Queue<(string, int)> queue = new Queue<(string, int)>();
			queue.Enqueue((text, 0));
			while (queue.Count > 0)
			{
				cancellation.ThrowIfCancellationRequested();
				var (path, num2) = queue.Dequeue();
				try
				{
					foreach (DirectoryInfo item in new DirectoryInfo(path).EnumerateDirectories())
					{
						cancellation.ThrowIfCancellationRequested();
						if (++num > 250000)
						{
							queue.Clear();
							break;
						}
						if ((num & 0x3FF) == 0)
						{
							Thread.Yield();
							double num3 = Math.Min(1.0, (double)num / 250000.0);
							int arg = (int)(((double)j + num3) * 60.0 / (double)list2.Count);
							report?.Invoke(arg, "Quét sâu ổ " + text.TrimEnd('\\') + " · " + num.ToString("N0") + " thư mục đã duyệt");
						}
						try
						{
							if (!IsLinkAttr(item.Attributes))
							{
								if (LooksLikeZalo(item.Name))
								{
									list.Add(item.FullName);
								}
								else if (num2 + 1 < 6 && !_zaloSkipDirs.Contains(item.Name))
								{
									queue.Enqueue((item.FullName, num2 + 1));
								}
							}
						}
						catch (Exception ex3) when (ex3 is IOException || ex3 is UnauthorizedAccessException)
						{
						}
					}
				}
				catch (Exception ex4) when (ex4 is IOException || ex4 is UnauthorizedAccessException)
				{
				}
			}
		}
		return list;
	}

	private static FolderUsage MeasureWithChildren(string folder, CancellationToken cancellation, List<FolderUsage> children)
	{
		FolderUsage folderUsage = new FolderUsage
		{
			Name = Path.GetFileName(folder.TrimEnd('\\')),
			Path = folder
		};
		if (string.IsNullOrEmpty(folderUsage.Name))
		{
			folderUsage.Name = folder;
		}
		try
		{
			foreach (FileSystemInfo item in new DirectoryInfo(folder).EnumerateFileSystemInfos())
			{
				cancellation.ThrowIfCancellationRequested();
				try
				{
					FileAttributes attributes = item.Attributes;
					if (IsLinkAttr(attributes))
					{
						continue;
					}
					if ((attributes & FileAttributes.Directory) != 0)
					{
						FolderUsage folderUsage2 = Measure(item.FullName, cancellation, 300000);
						folderUsage2.Name = folderUsage.Name + " › " + item.Name;
						folderUsage2.Kind = "Thư mục con (không tự xóa)";
						folderUsage.Bytes += folderUsage2.Bytes;
						folderUsage.Files += folderUsage2.Files;
						if (folderUsage2.Incomplete)
						{
							folderUsage.Incomplete = true;
						}
						children?.Add(folderUsage2);
					}
					else if (item is FileInfo fileInfo && (attributes & FileAttributes.Offline) == 0 && (attributes & (FileAttributes)0x400000) == 0)
					{
						folderUsage.Bytes += fileInfo.Length;
						folderUsage.Files++;
					}
				}
				catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
				{
					folderUsage.Incomplete = true;
				}
			}
		}
		catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException)
		{
			folderUsage.Incomplete = true;
		}
		return folderUsage;
	}

	public static List<FolderUsage> FindZalo(CancellationToken cancellation, IProgress<string> progress = null, Action<int, string> report = null)
	{
		using (EnterBackgroundMode())
		{
			Rep(2, "Đang tìm Zalo từ tiến trình và danh sách chương trình đã cài...");
			List<string> list = new List<string>(ZaloLocations());
			list.AddRange(ZaloInstallHints());
			List<string> collection = DeepFindZaloDirs(cancellation, Rep);
			list.AddRange(collection);
			List<string> existing = new List<string>();
			foreach (string item in (from x in list.Where((string x) => !string.IsNullOrWhiteSpace(x)).Select((string x) =>
				{
					try
					{
						return Path.GetFullPath(x).TrimEnd('\\');
					}
					catch
					{
						return (string)null;
					}
				})
				where x != null
				select x).Distinct(StringComparer.OrdinalIgnoreCase))
			{
				if (Directory.Exists(item) && !IsLink(item) && Path.GetPathRoot(item)?.TrimEnd('\\') != item)
				{
					existing.Add(item);
				}
			}
			List<string> list2 = existing.Where((string p) => !existing.Any((string o) => !string.Equals(o, p, StringComparison.OrdinalIgnoreCase) && p.StartsWith(o + "\\", StringComparison.OrdinalIgnoreCase) && !string.Equals(Path.GetFileName(p), "Zalo Received Files", StringComparison.OrdinalIgnoreCase))).ToList();
			List<(FolderUsage, List<FolderUsage>)> list3 = new List<(FolderUsage, List<FolderUsage>)>();
			for (int num = 0; num < list2.Count; num++)
			{
				cancellation.ThrowIfCancellationRequested();
				string text = list2[num];
				Rep(60 + (int)(38.0 * (double)num / (double)Math.Max(1, list2.Count)), "Đang tính dung lượng: " + text);
				bool flag = string.Equals(Path.GetFileName(text), "Zalo Received Files", StringComparison.OrdinalIgnoreCase);
				List<FolderUsage> list4 = new List<FolderUsage>();
				FolderUsage folderUsage = (flag ? Measure(text, cancellation) : MeasureWithChildren(text, cancellation, list4));
				folderUsage.Kind = (flag ? "Tệp đã nhận (có thể chọn dọn)" : "Dữ liệu ứng dụng (không tự xóa)");
				list3.Add((folderUsage, (from k in list4
					where k.Bytes >= 31457280
					orderby k.Bytes descending
					select k).Take(4).ToList()));
				if (flag)
				{
					lock (_zaloFoundLock)
					{
						_zaloReceivedFound.Add(text);
					}
				}
			}
			long num2 = ((list3.Count == 0) ? 0 : list3.Max(((FolderUsage Parent, List<FolderUsage> Kids) g) => g.Parent.Bytes));
			List<FolderUsage> list5 = new List<FolderUsage>();
			foreach (var item2 in list3.OrderByDescending(((FolderUsage Parent, List<FolderUsage> Kids) g) => g.Parent.Bytes))
			{
				item2.Item1.RelativePercent = ((num2 > 0) ? (100.0 * (double)item2.Item1.Bytes / (double)num2) : 0.0);
				list5.Add(item2.Item1);
				foreach (FolderUsage item3 in item2.Item2)
				{
					item3.RelativePercent = ((num2 > 0) ? (100.0 * (double)item3.Bytes / (double)num2) : 0.0);
					list5.Add(item3);
				}
			}
			Rep(100, "Hoàn tất quét Zalo");
			return list5;
		}
		void Rep(int pct, string text2)
		{
			report?.Invoke(pct, text2);
			progress?.Report(text2);
		}
	}

	public static long SumTopLevel(IEnumerable<FolderUsage> rows)
	{
		List<FolderUsage> top = rows.Where((FolderUsage r) => r.Kind == null || !r.Kind.StartsWith("Thư mục con", StringComparison.Ordinal)).ToList();
		return top.Where((FolderUsage r) => !Nested(r)).Sum((FolderUsage r) => r.Bytes);
		bool Nested(FolderUsage r)
		{
			if (!string.IsNullOrEmpty(r.Path))
			{
				return top.Any((FolderUsage o) => o != r && !string.IsNullOrEmpty(o.Path) && r.Path.StartsWith(o.Path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
			}
			return false;
		}
	}

	public static bool IsReceivedFiles(string path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return false;
		}
		try
		{
			string full = Path.GetFullPath(path).TrimEnd('\\');
			if (!string.Equals(Path.GetFileName(full), "Zalo Received Files", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			lock (_zaloFoundLock)
			{
				if (_zaloReceivedFound.Contains(full))
				{
					return true;
				}
			}
			return (from p in ZaloLocations()
				where string.Equals(Path.GetFileName(p), "Zalo Received Files", StringComparison.OrdinalIgnoreCase)
				select p).Any((string p) => string.Equals(Path.GetFullPath(p).TrimEnd('\\'), full, StringComparison.OrdinalIgnoreCase));
		}
		catch
		{
			return false;
		}
	}

	private static bool IsOldEnough(int mode, DateTime lastWriteUtc, DateTime lastAccessUtc, DateTime nowUtc)
	{
		switch (mode)
		{
		case 2:
			if (lastWriteUtc < nowUtc.AddDays(-7.0))
			{
				return lastAccessUtc < nowUtc.AddDays(-1.0);
			}
			return false;
		case 4:
			if (lastWriteUtc < nowUtc.AddDays(-30.0))
			{
				return lastAccessUtc < nowUtc.AddDays(-1.0);
			}
			return false;
		case 3:
			return lastWriteUtc < nowUtc.AddDays(-1.0);
		case 0:
			return lastWriteUtc < nowUtc.AddHours(-1.0);
		default:
			return true;
		}
	}

	public static TempPreview PreviewTemp(CancellationToken cancellation, Action<int, string> report = null)
	{
		return PreviewTempByMode(cancellation, 0, report);
	}

	private static bool ProcessRunning(string name)
	{
		try
		{
			Process[] processesByName = Process.GetProcessesByName(name);
			Process[] array = processesByName;
			for (int i = 0; i < array.Length; i++)
			{
				array[i].Dispose();
			}
			return processesByName.Length != 0;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static TempPreview PreviewTempByMode(CancellationToken cancellation, int mode = 0, Action<int, string> report = null, TempScanOptions options = null)
	{
		TempScanOptions opt = options ?? new TempScanOptions();
		Stopwatch stopwatch = Stopwatch.StartNew();
		string fullPath = Path.GetFullPath(Path.GetTempPath());
		TempPreview tempPreview = new TempPreview
		{
			Root = fullPath,
			Mode = mode,
			ScannedAtUtc = DateTime.UtcNow
		};
		if (!Directory.Exists(fullPath) || IsLink(fullPath))
		{
			return tempPreview;
		}
		using (EnterBackgroundMode())
		{
			DateTime utcNow = DateTime.UtcNow;
			string temp = AppPaths.Temp;
			List<(string, string, TempScanGroup)> list = new List<(string, string, TempScanGroup)> { ("Tệp tạm người dùng (%TEMP%)", fullPath, TempScanGroup.TempFiles) };
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
			if (!string.IsNullOrEmpty(folderPath))
			{
				string text = Path.Combine(folderPath, "CrashDumps");
				if (Directory.Exists(text))
				{
					list.Add(("Bản ghi lỗi ứng dụng (CrashDumps)", text, TempScanGroup.CrashReports));
				}
				string text2 = Path.Combine(folderPath, "D3DSCache");
				if (Directory.Exists(text2))
				{
					list.Add(("Bộ nhớ đệm đồ họa (DirectX Shader Cache)", text2, TempScanGroup.Graphics));
				}
				string text3 = Path.Combine(folderPath, "Microsoft", "Windows", "WER");
				if (Directory.Exists(text3))
				{
					list.Add(("Báo cáo lỗi Windows (WER)", text3, TempScanGroup.CrashReports));
				}
			}
			string folderPath2 = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
			if (!string.IsNullOrEmpty(folderPath2))
			{
				string text4 = Path.Combine(folderPath2, "Temp");
				if (Directory.Exists(text4))
				{
					list.Add(("Tệp tạm hệ thống (Windows\\Temp)", text4, TempScanGroup.TempFiles));
				}
			}
			foreach (var item2 in ExtraCleanTargets())
			{
				var (label, dir, item) = item2;
				if (Directory.Exists(dir) && !list.Any(((string Label, string Dir, TempScanGroup Group) t) => string.Equals(t.Label, label, StringComparison.Ordinal) && string.Equals(t.Dir, dir, StringComparison.OrdinalIgnoreCase)))
				{
					list.Add((label, dir, item));
				}
			}
			list = list.Where(((string Label, string Dir, TempScanGroup Group) t) => (opt.Groups & t.Group) != 0).ToList();
			if (opt.SkipRunningBrowsers)
			{
				(string, string)[] browserProcesses = BrowserProcesses;
				for (int num = 0; num < browserProcesses.Length; num++)
				{
					(string, string) tuple2 = browserProcesses[num];
					var (brand, _) = tuple2;
					if (ProcessRunning(tuple2.Item2) && list.RemoveAll(((string Label, string Dir, TempScanGroup Group) t) => t.Group == TempScanGroup.Browser && t.Label.Contains(brand, StringComparison.Ordinal)) > 0)
					{
						tempPreview.SkippedBrowsers.Add(brand);
					}
				}
			}
			int num2 = 0;
			int num3 = 0;
			foreach (var (text5, text6, _) in list)
			{
				report?.Invoke((int)(100.0 * (double)num3 / (double)Math.Max(1, list.Count)), "Đang quét: " + text5);
				num3++;
				if (!Directory.Exists(text6) || IsLink(text6))
				{
					continue;
				}
				int num4 = 0;
				long num5 = 0L;
				Stack<string> stack = new Stack<string>();
				stack.Push(text6);
				while (stack.Count > 0 && num2 <= 400000)
				{
					cancellation.ThrowIfCancellationRequested();
					string path = stack.Pop();
					try
					{
						foreach (FileSystemInfo item3 in new DirectoryInfo(path).EnumerateFileSystemInfos())
						{
							cancellation.ThrowIfCancellationRequested();
							if (++num2 > 400000)
							{
								tempPreview.Incomplete = true;
								break;
							}
							if ((num2 & 0x3FF) == 0)
							{
								Thread.Yield();
								double num6 = Math.Min(0.95, (double)num2 / 120000.0);
								report?.Invoke((int)(100.0 * ((double)(num3 - 1) + num6) / (double)Math.Max(1, list.Count)), "Đang quét: " + text5 + " · " + num2.ToString("N0") + " mục");
							}
							try
							{
								FileAttributes attributes = item3.Attributes;
								if (IsLinkAttr(attributes))
								{
									if ((attributes & FileAttributes.Directory) != 0)
									{
										tempPreview.Incomplete = true;
									}
								}
								else if ((attributes & FileAttributes.Directory) != 0)
								{
									if (!IsUnderDir(item3.FullName, temp))
									{
										stack.Push(item3.FullName);
									}
								}
								else
								{
									if (!(item3 is FileInfo fileInfo) || (attributes & FileAttributes.Offline) != 0 || (attributes & (FileAttributes)0x400000) != 0 || !ExtraFileAllowed(fileInfo.FullName))
									{
										continue;
									}
									long num7 = SizeOnDisk(fileInfo);
									if (!IsOldEnough(mode, fileInfo.LastWriteTimeUtc, fileInfo.LastAccessTimeUtc, utcNow))
									{
										tempPreview.SkippedByAgeFiles++;
										tempPreview.SkippedByAgeBytes += num7;
										continue;
									}
									if (TempOptionSkips(fileInfo.FullName, num7, fileInfo.LastAccessTimeUtc, utcNow, opt))
									{
										tempPreview.SkippedByOptionFiles++;
										tempPreview.SkippedByOptionBytes += num7;
										continue;
									}
									if (num7 > tempPreview.LargestBytes)
									{
										tempPreview.LargestBytes = num7;
										tempPreview.LargestFile = fileInfo.FullName;
									}
									if (fileInfo.LastWriteTimeUtc < tempPreview.OldestWriteUtc)
									{
										tempPreview.OldestWriteUtc = fileInfo.LastWriteTimeUtc;
									}
									tempPreview.EligibleFiles.Add(fileInfo.FullName);
									tempPreview.Bytes += num7;
									num4++;
									num5 += num7;
									continue;
								}
							}
							catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
							{
								tempPreview.Incomplete = true;
							}
						}
					}
					catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException)
					{
						tempPreview.Incomplete = true;
					}
				}
				if (num4 > 0)
				{
					tempPreview.Categories.Add(new TempCategoryItem
					{
						Category = text5,
						Path = text6,
						FileCount = num4,
						Bytes = num5
					});
				}
			}
			report?.Invoke(100, "Hoàn tất quét");
			tempPreview.Duration = stopwatch.Elapsed;
			return tempPreview;
		}
	}

	public static TempPreview FilterCategories(TempPreview p, IEnumerable<string> keepCategoryPaths)
	{
		if (p == null)
		{
			throw new ArgumentNullException("p");
		}
		HashSet<string> keep = new HashSet<string>(keepCategoryPaths ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		TempPreview tempPreview = new TempPreview
		{
			Root = p.Root,
			Mode = p.Mode,
			ScannedAtUtc = p.ScannedAtUtc,
			Incomplete = p.Incomplete
		};
		List<TempCategoryItem> source = p.Categories.OrderByDescending((TempCategoryItem c) => (c.Path ?? "").Length).ToList();
		foreach (string f in p.EligibleFiles)
		{
			TempCategoryItem tempCategoryItem = source.FirstOrDefault((TempCategoryItem c) => IsUnderDir(f, c.Path));
			if (tempCategoryItem != null && keep.Contains(tempCategoryItem.Path))
			{
				tempPreview.EligibleFiles.Add(f);
			}
		}
		foreach (TempCategoryItem item in p.Categories.Where((TempCategoryItem c) => keep.Contains(c.Path)))
		{
			tempPreview.Categories.Add(item);
			tempPreview.Bytes += item.Bytes;
		}
		return tempPreview;
	}

	public static bool IsUnderDir(string path, string dir)
	{
		if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(dir))
		{
			return false;
		}
		try
		{
			string text = Path.GetFullPath(path).TrimEnd('\\') + "\\";
			string value = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
			return text.StartsWith(value, StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	private static IEnumerable<(string Label, string Dir, TempScanGroup Group)> ExtraCleanTargets()
	{
		string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
		string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
		if (!string.IsNullOrEmpty(local))
		{
			yield return (Label: "Bộ nhớ đệm Internet (INetCache)", Dir: Path.Combine(local, "Microsoft\\Windows\\INetCache"), Group: TempScanGroup.WindowsCache);
			yield return (Label: "Ảnh thu nhỏ Explorer (thumbcache)", Dir: Path.Combine(local, "Microsoft\\Windows\\Explorer"), Group: TempScanGroup.WindowsCache);
			(string, string)[] array = new (string, string)[4]
			{
				("NVIDIA", "NVIDIA\\DXCache"),
				("NVIDIA", "NVIDIA\\GLCache"),
				("AMD", "AMD\\DxCache"),
				("AMD", "AMD\\GLCache")
			};
			for (int i = 0; i < array.Length; i++)
			{
				var (text, path) = array[i];
				yield return (Label: "Bộ nhớ đệm shader " + text, Dir: Path.Combine(local, path), Group: TempScanGroup.Graphics);
			}
			string directoryName = Path.GetDirectoryName(local.TrimEnd('\\'));
			if (!string.IsNullOrEmpty(directoryName))
			{
				yield return (Label: "Bộ nhớ đệm shader Intel", Dir: Path.Combine(directoryName, "LocalLow\\Intel\\ShaderCache"), Group: TempScanGroup.Graphics);
			}
			array = new (string, string)[4]
			{
				("Chrome", "Google\\Chrome\\User Data"),
				("Edge", "Microsoft\\Edge\\User Data"),
				("Brave", "BraveSoftware\\Brave-Browser\\User Data"),
				("Cốc Cốc", "CocCoc\\Browser\\User Data")
			};
			for (int i = 0; i < array.Length; i++)
			{
				(string, string) tuple2 = array[i];
				string brand = tuple2.Item1;
				string item = tuple2.Item2;
				string path2 = Path.Combine(local, item);
				if (!Directory.Exists(path2))
				{
					continue;
				}
				IEnumerable<string> enumerable;
				try
				{
					enumerable = Directory.EnumerateDirectories(path2).Where((string d) =>
					{
						string fileName = Path.GetFileName(d);
						return fileName == "Default" || fileName.StartsWith("Profile ", StringComparison.Ordinal);
					}).ToList();
				}
				catch
				{
					continue;
				}
				foreach (string prof in enumerable)
				{
					string[] array2 = new string[3] { "Cache", "Code Cache", "GPUCache" };
					foreach (string text2 in array2)
					{
						yield return (Label: "Bộ nhớ đệm " + brand + " (" + text2 + ")", Dir: Path.Combine(prof, text2), Group: TempScanGroup.Browser);
					}
				}
			}
			foreach (string item2 in FirefoxProfiles(Path.Combine(local, "Mozilla\\Firefox\\Profiles")))
			{
				yield return (Label: "Bộ nhớ đệm Firefox (cache2)", Dir: Path.Combine(item2, "cache2"), Group: TempScanGroup.Browser);
			}
		}
		if (!string.IsNullOrEmpty(roaming))
		{
			(string, string)[] array = new (string, string)[3]
			{
				("Discord", "discord"),
				("VS Code", "Code"),
				("Slack", "Slack")
			};
			for (int i = 0; i < array.Length; i++)
			{
				(string, string) tuple2 = array[i];
				string brand = tuple2.Item1;
				string prof = tuple2.Item2;
				string[] array2 = new string[3] { "Cache", "Code Cache", "GPUCache" };
				foreach (string text3 in array2)
				{
					yield return (Label: "Bộ nhớ đệm " + brand + " (" + text3 + ")", Dir: Path.Combine(roaming, prof, text3), Group: TempScanGroup.AppCache);
				}
			}
		}
		if (!string.IsNullOrEmpty(winDir))
		{
			yield return (Label: "Gói cập nhật Windows đã tải (sẽ tự tải lại nếu cần)", Dir: Path.Combine(winDir, "SoftwareDistribution\\Download"), Group: TempScanGroup.WindowsUpdate);
			yield return (Label: "Bản ghi sự cố hệ thống (Minidump)", Dir: Path.Combine(winDir, "Minidump"), Group: TempScanGroup.CrashReports);
			yield return (Label: "Bộ nhớ đệm Delivery Optimization", Dir: Path.Combine(winDir, "ServiceProfiles\\NetworkService\\AppData\\Local\\Microsoft\\Windows\\DeliveryOptimization\\Cache"), Group: TempScanGroup.WindowsUpdate);
			yield return (Label: "Nhật ký Windows (Logs\\CBS)", Dir: Path.Combine(winDir, "Logs\\CBS"), Group: TempScanGroup.WindowsLogs);
			yield return (Label: "Nhật ký Windows (Logs\\DISM)", Dir: Path.Combine(winDir, "Logs\\DISM"), Group: TempScanGroup.WindowsLogs);
		}
		if (!string.IsNullOrEmpty(common))
		{
			yield return (Label: "Báo cáo lỗi Windows (ProgramData\\WER)", Dir: Path.Combine(common, "Microsoft\\Windows\\WER"), Group: TempScanGroup.CrashReports);
		}
	}

	private static List<string> FirefoxProfiles(string root)
	{
		try
		{
			return Directory.Exists(root) ? Directory.EnumerateDirectories(root).ToList() : new List<string>();
		}
		catch
		{
			return new List<string>();
		}
	}

	private static bool ExtraFileAllowed(string fullPath)
	{
		try
		{
			if (fullPath.IndexOf("\\Microsoft\\Windows\\Explorer\\", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				string fileName = Path.GetFileName(fullPath);
				return fileName.StartsWith("thumbcache_", StringComparison.OrdinalIgnoreCase) && fileName.EndsWith(".db", StringComparison.OrdinalIgnoreCase);
			}
			if (fullPath.IndexOf("\\Windows\\Logs\\", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				string extension = Path.GetExtension(fullPath);
				return extension.Equals(".log", StringComparison.OrdinalIgnoreCase) || extension.Equals(".cab", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static List<string> AllowedCleanRoots()
	{
		List<string> list = new List<string> { Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\') + "\\" };
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		if (!string.IsNullOrEmpty(folderPath))
		{
			string[] array = new string[5] { "CrashDumps", "D3DSCache", "Microsoft\\Windows\\WER", "Microsoft\\Windows\\INetCache", "Microsoft\\Windows\\Explorer" };
			foreach (string path in array)
			{
				try
				{
					list.Add(Path.GetFullPath(Path.Combine(folderPath, path)).TrimEnd('\\') + "\\");
				}
				catch
				{
				}
			}
		}
		string folderPath2 = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
		if (!string.IsNullOrEmpty(folderPath2))
		{
			try
			{
				list.Add(Path.GetFullPath(Path.Combine(folderPath2, "Temp")).TrimEnd('\\') + "\\");
			}
			catch
			{
			}
		}
		foreach (var item2 in ExtraCleanTargets())
		{
			string item = item2.Dir;
			try
			{
				string text = Path.GetFullPath(item).TrimEnd('\\') + "\\";
				if (!list.Contains(text, StringComparer.OrdinalIgnoreCase))
				{
					list.Add(text);
				}
			}
			catch
			{
			}
		}
		return list;
	}

	public static TempCleanResult DeletePreviewedTemp(TempPreview preview, CancellationToken cancellation, Action<int, string> report = null)
	{
		if (preview == null)
		{
			throw new ArgumentNullException("preview");
		}
		string b = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\') + "\\";
		if (!string.Equals(Path.GetFullPath(preview.Root).TrimEnd('\\') + "\\", b, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException("Thư mục Temp đã thay đổi. Hãy quét lại.");
		}
		using (EnterBackgroundMode())
		{
			List<string> source = AllowedCleanRoots();
			string temp = AppPaths.Temp;
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			DateTime utcNow = DateTime.UtcNow;
			TempCleanResult tempCleanResult = new TempCleanResult();
			int num = 0;
			foreach (string eligibleFile in preview.EligibleFiles)
			{
				cancellation.ThrowIfCancellationRequested();
				if ((++num & 0x3F) == 0)
				{
					Thread.Sleep(2);
					report?.Invoke((int)(100.0 * (double)num / (double)Math.Max(1, preview.EligibleFiles.Count)), "Đã xử lý " + num.ToString("N0") + " / " + preview.EligibleFiles.Count.ToString("N0") + " tệp");
				}
				try
				{
					string full = Path.GetFullPath(eligibleFile);
					string text = source.FirstOrDefault((string r) => full.StartsWith(r, StringComparison.OrdinalIgnoreCase));
					if (text == null || !ExtraFileAllowed(full))
					{
						tempCleanResult.Skip(TempSkipReason.OutsideScope);
						continue;
					}
					if (IsUnderDir(full, temp))
					{
						tempCleanResult.Skip(TempSkipReason.OutsideScope);
						continue;
					}
					if (!dictionary.TryGetValue(text, out var value))
					{
						value = (dictionary[text] = ResolveCleanRoot(text));
					}
					if (value == null)
					{
						tempCleanResult.Skip(TempSkipReason.LinkChanged);
						continue;
					}
					TempSkipReason? tempSkipReason = DeleteVerifiedTempFile(full, value + "\\" + full.Substring(text.Length), preview.ScannedAtUtc, preview.Mode, utcNow, out var length);
					if (tempSkipReason.HasValue)
					{
						tempCleanResult.Skip(tempSkipReason.Value);
						continue;
					}
					tempCleanResult.Bytes += length;
					tempCleanResult.Deleted++;
				}
				catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
				{
					tempCleanResult.Skip(ClassifyDeleteError(ex));
				}
			}
			return tempCleanResult;
		}
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern uint GetFinalPathNameByHandleW(SafeFileHandle h, StringBuilder path, uint len, uint flags);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetFileInformationByHandle(SafeFileHandle h, int infoClass, byte[] buffer, int size);

	private static string FinalPath(SafeFileHandle h)
	{
		StringBuilder stringBuilder = new StringBuilder(512);
		uint finalPathNameByHandleW = GetFinalPathNameByHandleW(h, stringBuilder, (uint)stringBuilder.Capacity, 0u);
		if (finalPathNameByHandleW >= stringBuilder.Capacity)
		{
			stringBuilder.Capacity = (int)(finalPathNameByHandleW + 1);
			finalPathNameByHandleW = GetFinalPathNameByHandleW(h, stringBuilder, (uint)stringBuilder.Capacity, 0u);
		}
		if (finalPathNameByHandleW != 0 && finalPathNameByHandleW < stringBuilder.Capacity)
		{
			return stringBuilder.ToString(0, (int)finalPathNameByHandleW).TrimEnd('\\');
		}
		return null;
	}

	private static string ResolveCleanRoot(string root)
	{
		try
		{
			using SafeFileHandle safeFileHandle = CreateFileW(ToExtendedPath(root.TrimEnd('\\')), 128u, 7u, IntPtr.Zero, 3u, 35651584u, IntPtr.Zero);
			if (safeFileHandle.IsInvalid)
			{
				return null;
			}
			byte[] array = new byte[40];
			if (!GetFileInformationByHandleEx(safeFileHandle, 0, array, array.Length))
			{
				return null;
			}
			FileAttributes fileAttributes = (FileAttributes)BitConverter.ToUInt32(array, 32);
			if ((fileAttributes & FileAttributes.ReparsePoint) != 0 || (fileAttributes & FileAttributes.Directory) == 0)
			{
				return null;
			}
			return FinalPath(safeFileHandle);
		}
		catch
		{
			return null;
		}
	}

	public static TempSkipReason ClassifyWin32DeleteError(int code)
	{
		switch (code)
		{
		case 2:
		case 3:
			return TempSkipReason.Gone;
		case 5:
			return TempSkipReason.AccessDenied;
		case 32:
		case 33:
			return TempSkipReason.InUse;
		case 1920:
		case 4390:
			return TempSkipReason.LinkChanged;
		default:
			return TempSkipReason.Other;
		}
	}

	public static bool TempFinalPathMatches(string finalPath, string expectedFinalPath)
	{
		if (!string.IsNullOrEmpty(finalPath) && !string.IsNullOrEmpty(expectedFinalPath))
		{
			return string.Equals(finalPath.TrimEnd('\\'), expectedFinalPath.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static TempSkipReason? DeleteVerifiedTempFile(string full, string expectedFinal, DateTime scannedAtUtc, int mode, DateTime nowUtc, out long length)
	{
		length = 0L;
		using SafeFileHandle safeFileHandle = CreateFileW(ToExtendedPath(full), 65664u, 7u, IntPtr.Zero, 3u, 2097152u, IntPtr.Zero);
		if (safeFileHandle.IsInvalid)
		{
			return ClassifyWin32DeleteError(Marshal.GetLastWin32Error());
		}
		byte[] array = new byte[40];
		byte[] array2 = new byte[24];
		if (!GetFileInformationByHandleEx(safeFileHandle, 0, array, array.Length) || !GetFileInformationByHandleEx(safeFileHandle, 1, array2, array2.Length))
		{
			return ClassifyWin32DeleteError(Marshal.GetLastWin32Error());
		}
		FileAttributes fileAttributes = (FileAttributes)BitConverter.ToUInt32(array, 32);
		if ((fileAttributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
		{
			return TempSkipReason.LinkChanged;
		}
		if (!TempFinalPathMatches(FinalPath(safeFileHandle), ToExtendedPath(expectedFinal)))
		{
			return TempSkipReason.LinkChanged;
		}
		DateTime dateTime = DateTime.FromFileTimeUtc(BitConverter.ToInt64(array, 16));
		DateTime lastAccessUtc = DateTime.FromFileTimeUtc(BitConverter.ToInt64(array, 8));
		if (dateTime > scannedAtUtc || !IsOldEnough(mode, dateTime, lastAccessUtc, nowUtc))
		{
			return TempSkipReason.ChangedSinceScan;
		}
		length = SizeOnDisk(full, fileAttributes, BitConverter.ToInt64(array2, 8));
		if (!SetFileInformationByHandle(safeFileHandle, 21, new byte[4] { 3, 0, 0, 0 }, 4))
		{
			int lastWin32Error = Marshal.GetLastWin32Error();
			if (lastWin32Error != 87 && lastWin32Error != 50 && lastWin32Error != 1)
			{
				return ClassifyWin32DeleteError(lastWin32Error);
			}
			if (!SetFileInformationByHandle(safeFileHandle, 4, new byte[1] { 1 }, 1))
			{
				return ClassifyWin32DeleteError(Marshal.GetLastWin32Error());
			}
		}
		return null;
	}
}
